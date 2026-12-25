// Einfügen über die Zwischenablage: Der Inhalt des Nutzers wird gesichert, der Text der KI für einen Augenblick hineingelegt und danach alles zurückgestellt.
// Ein Werkzeug, das die Zwischenablage liest, gibt es mit Absicht nicht: Der gesicherte Inhalt verlässt diese Datei nie.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Geisterhand
{
    sealed class Zwischenablage : IDisposable
    {
        const uint UnicodeText = 13, Dib = 8, DibV5 = 17, Dateien = 15, EnhMeta = 14;
        const int SicherHoechstens = 32 * 1024 * 1024;

        [DllImport("user32.dll", SetLastError = true)] static extern bool OpenClipboard(IntPtr h);
        [DllImport("user32.dll", SetLastError = true)] static extern bool CloseClipboard();
        [DllImport("user32.dll", SetLastError = true)] static extern bool EmptyClipboard();
        [DllImport("user32.dll", SetLastError = true)] static extern uint EnumClipboardFormats(uint nach);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr GetClipboardData(uint f);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetClipboardData(uint f, IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")] static extern IntPtr GetOpenClipboardWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormatW(string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClipboardFormatNameW(uint f, StringBuilder s, int n);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr GlobalAlloc(uint art, UIntPtr n);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr h);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CopyEnhMetaFileW(IntPtr h, string datei);
        [DllImport("gdi32.dll")] static extern bool DeleteEnhMetaFile(IntPtr h);

        class Stueck { public uint F; public byte[] Daten; public IntPtr Meta; }

        /// <summary>Wer den Text geholt hat. Fremd: nicht nachweislich das Zielprogramm. Danach liegt er offen da, und wer ihn noch holt, ist nicht mehr zu sehen.</summary>
        public enum Abholer { Niemand, Fremd, Ziel }

        /// <summary>
        /// Das Fenster, dem der Text gehört, solange er in der Zwischenablage liegt. Er wird erst übergeben, wenn ihn jemand abholt: So ist bekannt,
        /// wann das Programm ihn hat, und zurückgestellt wird nicht zu früh. Sonst fügte es den Inhalt des Nutzers ein.
        /// </summary>
        class Halter : NativeWindow
        {
            public volatile string Text;                // null = erledigt: Es wird nichts mehr übergeben
            public volatile Abholer Wer;
            /// <summary>Erst ab hier wird übergeben. Wer vorher fragt, beobachtet nur die Zwischenablage: Der Auftrag zum Einfügen ist noch gar nicht heraus.</summary>
            public volatile bool Los;
            public volatile HashSet<uint> Ziel = new HashSet<uint>();
            readonly HashSet<uint> beobachter = new HashSet<uint>();

            void Uebergib()
            {
                // Wer hat sie gerade offen? Nicht jedes Programm nennt dabei ein Fenster (0 = unbekannt).
                uint pid = 0;
                IntPtr wer = GetOpenClipboardWindow();
                if (wer != IntPtr.Zero) Win.GetWindowThreadProcessId(wer, out pid);
                bool ziel = pid != 0 && Ziel.Contains(pid);
                if (!Los) { if (!ziel) beobachter.Add(pid); return; }      // Ohne Übergabe fragt Windows beim nächsten Mal wieder hier nach.
                if (!ziel && beobachter.Contains(pid)) return;
                Lege(UnicodeText, Bytes(Text));
                Wer = ziel ? Abholer.Ziel : Abholer.Fremd;
            }

            protected override void WndProc(ref Message m)
            {
                if ((m.Msg == 0x0305 || m.Msg == 0x0306) && Text == null) return;
                if (m.Msg == 0x0305) { if ((uint)m.WParam.ToInt64() == UnicodeText) Uebergib(); return; }      // WM_RENDERFORMAT
                if (m.Msg == 0x0306)                                                                                                                     // WM_RENDERALLFORMATS
                {
                    if (OpenClipboard(Handle)) { try { if (GetClipboardOwner() == Handle) Lege(UnicodeText, Bytes(Text)); } finally { CloseClipboard(); } }
                    return;
                }
                base.WndProc(ref m);
            }
        }

        readonly Thread faden;
        readonly ManualResetEventSlim liegt = new ManualResetEventSlim(), schluss = new ManualResetEventSlim();
        readonly Halter halter = new Halter();
        volatile Exception fehler;
        volatile bool zurueck;

        /// <summary>Sichert den Inhalt des Nutzers und legt den Text hinein. Wirft, wenn sich der Inhalt nicht sichern lässt; dann bleibt er unberührt.</summary>
        public Zwischenablage(string text)
        {
            halter.Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
            faden = new Thread(Lauf) { IsBackground = true, Name = "Zwischenablage" };
            faden.SetApartmentState(ApartmentState.STA);
            faden.Start();
            liegt.Wait();
            if (fehler != null) { faden.Join(); throw fehler; }
        }

        /// <summary>
        /// Gibt den Text frei, unmittelbar vor dem Auftrag zum Einfügen. Vorher bekommen ihn eine Weile alle nicht, die ihn sofort haben wollen:
        /// So verraten sich Programme, die die Zwischenablage beobachten und die Schutz-Formate nicht beachten (Fernzugriff, virtuelle Maschinen).
        /// </summary>
        public void Freigeben(HashSet<uint> ziel)
        {
            halter.Ziel = ziel;
            Thread.Sleep(150);
            Program.StoppPruefen();
            halter.Los = true;
        }

        /// <summary>Wer hat den Text abgeholt? Wartet höchstens so lange.</summary>
        public Abholer Abgeholt(int ms)
        {
            long bis = Environment.TickCount64 + ms;
            while (halter.Wer == Abholer.Niemand && Environment.TickCount64 < bis) { Program.StoppPruefen(); Thread.Sleep(10); }
            return halter.Wer;
        }

        /// <summary>Stellt den Inhalt des Nutzers zurück, außer er hat inzwischen selbst etwas kopiert. false = es ging nicht.</summary>
        public bool Zurueck()
        {
            schluss.Set();
            faden.Join();
            return zurueck;
        }

        public void Dispose() { Zurueck(); }

        void Lauf()
        {
            Mutex allein = null;
            bool drin = false;
            List<Stueck> alt = null;
            try
            {
                // Zwei Sitzungen zugleich würden sich gegenseitig den gesicherten Inhalt überschreiben.
                try { allein = new Mutex(false, "Geisterhand.Zwischenablage"); drin = allein.WaitOne(8000); }
                catch (AbandonedMutexException) { drin = true; }
                catch (UnauthorizedAccessException) { drin = true; }
                if (!drin) throw new Exception("Zwischenablage belegt: Geisterhand fügt gerade an anderer Stelle etwas ein. Es wurde nichts ausgeführt.");
                halter.CreateHandle(new CreateParams { Parent = (IntPtr)(-3) });      // HWND_MESSAGE: ein Fenster nur für Nachrichten
                IntPtr besitzer = GetClipboardOwner();
                if (besitzer != IntPtr.Zero && !Win.Antwortet(besitzer, 1000)) throw Nicht("das Programm, aus dem er stammt, antwortet nicht");
                Oeffne();
                try
                {
                    alt = Sichere();
                    if (!EmptyClipboard()) throw Nicht("Windows gibt sie nicht frei");
                    Schuetze();
                    SetClipboardData(UnicodeText, IntPtr.Zero);      // wird erst beim Abholen übergeben
                }
                finally { CloseClipboard(); }
            }
            catch (Exception x)
            {
                fehler = x;
                Raeume(alt);
                Ende(allein, drin);
                liegt.Set();
                return;
            }
            liegt.Set();
            while (!schluss.IsSet) { Application.DoEvents(); schluss.Wait(5); }
            try
            {
                Oeffne();
                try
                {
                    // Gehört sie nicht mehr uns, hat der Nutzer inzwischen selbst etwas kopiert: Das bleibt.
                    if (GetClipboardOwner() == halter.Handle)
                    {
                        EmptyClipboard();
                        foreach (var s in alt)
                            if (s.Meta != IntPtr.Zero) { if (SetClipboardData(s.F, s.Meta) != IntPtr.Zero) s.Meta = IntPtr.Zero; }
                            else Lege(s.F, s.Daten);
                        // Der Inhalt steht schon im Verlauf der Zwischenablage: kein zweites Mal aufnehmen.
                        if (alt.Count > 0) Schuetze(alt);
                    }
                    else Program.Log("Zwischenablage: inzwischen von einem anderen Programm belegt, deshalb nicht zurückgestellt");
                    zurueck = true;
                }
                finally { CloseClipboard(); }
            }
            catch (Exception x) { Program.Log("Zwischenablage nicht zurückgestellt: " + x.Message); }
            halter.Text = null;      // sonst legt Windows beim Schließen des Fensters den eingefügten Text noch einmal hinein
            Raeume(alt);
            Ende(allein, drin);
        }

        void Ende(Mutex m, bool drin)
        {
            try { if (halter.Handle != IntPtr.Zero) halter.DestroyHandle(); } catch { }
            if (m != null) { if (drin) try { m.ReleaseMutex(); } catch { } m.Dispose(); }
        }

        static void Raeume(List<Stueck> l)
        {
            if (l != null) foreach (var s in l) if (s.Meta != IntPtr.Zero) { DeleteEnhMetaFile(s.Meta); s.Meta = IntPtr.Zero; }
        }

        static Exception Nicht(string grund)
        {
            return new Exception("Zwischenablage nicht zu sichern: " + grund + ". Damit der Inhalt des Nutzers nicht verloren geht, wurde nichts eingefügt.");
        }

        void Oeffne()
        {
            for (int i = 0; i < 40; i++)
            {
                if (OpenClipboard(halter.Handle)) return;
                Application.DoEvents();
                Thread.Sleep(25);
            }
            throw Nicht("ein anderes Programm hält sie gerade fest");
        }

        static readonly string[] Schutz = { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard", "Clipboard Viewer Ignore" };

        /// <summary>Sagt Windows und Zwischenablage-Programmen, dass dieser Inhalt nicht in den Verlauf und nicht in die Cloud gehört (jeweils 0).</summary>
        static void Schuetze(List<Stueck> schon = null)
        {
            foreach (var n in Schutz)
            {
                uint f = RegisterClipboardFormatW(n);
                if (f != 0 && (schon == null || !schon.Any(s => s.F == f))) Lege(f, new byte[4]);
            }
        }

        static byte[] Bytes(string s) { return Encoding.Unicode.GetBytes(s + "\0"); }

        static void Lege(uint f, byte[] daten)
        {
            IntPtr h = GlobalAlloc(2, (UIntPtr)(uint)Math.Max(1, daten.Length));      // GMEM_MOVEABLE
            if (h == IntPtr.Zero) return;
            IntPtr p = GlobalLock(h);
            if (p != IntPtr.Zero) { Marshal.Copy(daten, 0, p, daten.Length); GlobalUnlock(h); }
            if (p == IntPtr.Zero || SetClipboardData(f, h) == IntPtr.Zero) GlobalFree(h);      // sonst gehört der Speicher jetzt Windows
        }

        static List<Stueck> Sichere()
        {
            var l = new List<Stueck>();
            var formate = new List<uint>();
            for (uint f = EnumClipboardFormats(0); f != 0; f = EnumClipboardFormats(f)) formate.Add(f);
            long summe = 0;
            foreach (uint f in formate)
            {
                // Diese Fassungen stellt Windows aus den anderen selbst wieder her: Bild und Farben aus dem DIB, die alte Metadatei aus der neuen, alte Textarten aus Unicode.
                if ((f == 2 || f == 9) && (formate.Contains(Dib) || formate.Contains(DibV5))) continue;
                if (f == 3 && formate.Contains(EnhMeta)) continue;
                if ((f == 1 || f == 7) && formate.Contains(UnicodeText)) continue;
                var name = new StringBuilder(200);
                if (f >= 0xC000) GetClipboardFormatNameW(f, name, name.Capacity);
                string n = name.ToString();
                if (n == "DataObject" || n == "Ole Private Data") continue;      // Verweise auf das laufende Programm, ohne es wertlos
                if (f == EnhMeta)
                {
                    IntPtr kopie = CopyEnhMetaFileW(GetClipboardData(f), null);
                    if (kopie == IntPtr.Zero) { Raeume(l); throw Nicht("sie enthält eine Zeichnung, die sich nicht kopieren lässt"); }
                    l.Add(new Stueck { F = f, Meta = kopie });
                    continue;
                }
                if (f == 2 || f == 3 || f == 9 || (f >= 0x80 && f <= 0x8E) || (f >= 0x200 && f <= 0x3FF)) { Raeume(l); throw Nicht("sie enthält etwas, das nur das andere Programm kennt"); }
                IntPtr h = GetClipboardData(f);
                if (h == IntPtr.Zero)
                {
                    if (Schutz.Contains(n)) { l.Add(new Stueck { F = f, Daten = new byte[4] }); continue; }
                    if (n == "FileContents" && formate.Contains(Dateien)) continue;      // die Dateien selbst stehen mit ihrem Pfad drin
                    Raeume(l);
                    throw Nicht("ein Teil davon" + (n.Length > 0 ? " (" + n + ")" : "") + " lässt sich nicht auslesen");
                }
                long g = (long)GlobalSize(h).ToUInt64();
                summe += g;
                if (summe > SicherHoechstens) { Raeume(l); throw Nicht("sie ist zu groß (über " + SicherHoechstens / 1024 / 1024 + " MB)"); }
                var b = new byte[g];
                IntPtr p = GlobalLock(h);
                if (p == IntPtr.Zero && g > 0) { Raeume(l); throw Nicht("ein Teil davon lässt sich nicht auslesen"); }
                if (g > 0) Marshal.Copy(p, b, 0, b.Length);
                GlobalUnlock(h);
                l.Add(new Stueck { F = f, Daten = b });
            }
            return l;
        }
    }
}
