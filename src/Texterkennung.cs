// Texterkennung für Fenster, die sich nicht als Text lesen lassen (Zeichenflächen, manche alten und selbst gezeichneten Programme).
// Sie nimmt die Texterkennung, die in Windows steckt (Windows.Media.Ocr); nichts verlässt den PC.
// Die Schnittstelle wird direkt angesprochen: Die Zielplattform mit dem Windows-SDK hätte die exe um 25 MB vergrößert.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Geisterhand
{
    static unsafe class Texterkennung
    {
        /// <summary>Ein Stück Text mit seiner Lage in Fensterpunkten.</summary>
        public class Stueck
        {
            public string Text;
            public Rectangle Ort;
            public int X { get { return Ort.X + Ort.Width / 2; } }
            public int Y { get { return Ort.Y + Ort.Height / 2; } }
        }

        class Wort { public string Text; public RectangleF Ort; }

        class Gemerkt { public List<Stueck> Stuecke; public int Breite, Hoehe; }

        static readonly Dictionary<IntPtr, Gemerkt> gemerkt = new Dictionary<IntPtr, Gemerkt>();

        public const string FehltText = "Texterkennung nicht verfügbar: In Windows ist kein Sprachpaket mit Texterkennung eingerichtet.";

        // ---------------------------------------------------------------- Für lesen und klick

        /// <summary>Liest ein Fenster über sein Bild. Antwort: je Stück eine Zeile „x,y "Text"“; die Punkte passen zu klick mit fenster, x und y.</summary>
        public static string Lesen(IntPtr hwnd, string suche, int max)
        {
            if (Win.IsIconic(hwnd)) throw new Exception("Das Fenster ist minimiert, davon gibt es kein Bild. Erst fensteraktion mit aktion=zeigen.");
            var alle = Erkenne(hwnd);
            var l = string.IsNullOrWhiteSpace(suche) ? alle : alle.Where(s => s.Text.IndexOf(suche.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            var sb = new StringBuilder();
            sb.Append("Texterkennung aus dem Bild von \"" + Uia.Kurz(Win.Titel(hwnd), 80) + "\" (einzelne Zeichen können falsch sein). Vorn steht die Mitte des Textes für klick mit fenster, x und y:\n");
            if (l.Count == 0) return sb.Append(alle.Count == 0 ? "Kein Text zu erkennen. Dann hilft nur ein Bild (bild).\n" : "Nichts gefunden.\n").ToString();
            if (max <= 0) max = 250;
            foreach (var s in l.Take(max)) sb.Append(s.X + "," + s.Y + " \"" + Uia.Kurz(s.Text, 200) + "\"\n");
            if (l.Count > max) sb.Append("… " + (l.Count - max) + " weitere Zeilen. Mit suche eingrenzen oder max erhöhen.\n");
            return sb.ToString();
        }

        /// <summary>Steht an diesem Fensterpunkt nach dem letzten Erkennen eine heikle Aufschrift (Senden, Löschen …)? Dann diese, sonst null.</summary>
        public static string HeiklesAm(IntPtr hwnd, int x, int y)
        {
            Gemerkt g;
            lock (gemerkt) if (!gemerkt.TryGetValue(hwnd, out g)) return null;
            RECT r;
            Win.GetWindowRect(hwnd, out r);
            if (r.Right - r.Left != g.Breite || r.Bottom - r.Top != g.Hoehe) return null;
            foreach (var s in g.Stuecke)
            {
                var o = s.Ort;
                o.Inflate(14, 8);                                   // der Knopf ist größer als seine Aufschrift
                if (o.Contains(x, y) && s.Text.Split(' ').Length <= 4 && Rueckfrage.Heikel(s.Text)) return s.Text;
            }
            return null;
        }

        static List<Stueck> Erkenne(IntPtr hwnd)
        {
            using (var bild = Win.Aufnahme(hwnd))
            {
                List<Stueck> l = null;
                Exception fehler = null;
                var f = new Thread(() => { try { l = Zerlege(Laufen(bild)); } catch (Exception x) { fehler = x; } }) { IsBackground = true, Name = "Texterkennung" };
                f.SetApartmentState(ApartmentState.MTA);
                f.Start();
                f.Join();                                           // endet spätestens mit der Frist in Laufen
                if (fehler != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(fehler).Throw();
                lock (gemerkt)
                {
                    foreach (var weg in gemerkt.Keys.Where(k => !Win.IsWindow(k)).ToList()) gemerkt.Remove(weg);
                    gemerkt[hwnd] = new Gemerkt { Stuecke = l, Breite = bild.Width, Hoehe = bild.Height };
                }
                return l;
            }
        }

        /// <summary>
        /// Macht aus den erkannten Zeilen Stücke: Wo eine große Lücke klafft, beginnt etwas Neues (zwei Knöpfe nebeneinander, Spalten einer Tabelle).
        /// Steht in der Zeile etwas zum Schwärzen, bleibt sie ganz: Zerteilt wäre ein Schlüssel oder eine Kartennummer nicht mehr zu erkennen.
        /// </summary>
        static List<Stueck> Zerlege(List<List<Wort>> zeilen)
        {
            var l = new List<Stueck>();
            foreach (var z in zeilen)
            {
                if (z.Count == 0) continue;
                string ganz = string.Join(" ", z.Select(w => w.Text));
                string schwarz = Schwarz.Mach(ganz);
                if (schwarz != ganz) { l.Add(Aus(z, schwarz)); continue; }
                float hoehe = z.Max(w => w.Ort.Height);
                var teil = new List<Wort> { z[0] };
                for (int i = 1; i < z.Count; i++)
                {
                    if (z[i].Ort.Left - z[i - 1].Ort.Right > hoehe * 1.3f) { l.Add(Aus(teil, null)); teil = new List<Wort>(); }
                    teil.Add(z[i]);
                }
                l.Add(Aus(teil, null));
            }
            // Von oben nach unten, in einer Reihe von links nach rechts.
            var sortiert = new List<Stueck>();
            var rest = l.OrderBy(s => s.Y).ToList();
            while (rest.Count > 0)
            {
                int grenze = rest[0].Y + Math.Max(4, rest[0].Ort.Height / 2);
                var reihe = rest.TakeWhile(s => s.Y <= grenze).ToList();
                sortiert.AddRange(reihe.OrderBy(s => s.Ort.Left));
                rest.RemoveRange(0, reihe.Count);
            }
            return sortiert;
        }

        static Stueck Aus(List<Wort> w, string text)
        {
            var o = w[0].Ort;
            foreach (var x in w.Skip(1)) o = RectangleF.Union(o, x.Ort);
            return new Stueck { Text = text ?? string.Join(" ", w.Select(x => x.Text)), Ort = Rectangle.Round(o) };
        }

        // ---------------------------------------------------------------- Windows.Media.Ocr

        [DllImport("combase.dll")] static extern int RoInitialize(int art);
        [DllImport("combase.dll")] static extern void RoUninitialize();
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr klasse, Guid* iid, out IntPtr fabrik);
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int laenge, out IntPtr h);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
        [DllImport("combase.dll")] static extern char* WindowsGetStringRawBuffer(IntPtr h, out int laenge);

        static readonly Guid OcrFabrik = new Guid("5bffa85a-3384-3540-9940-699120d428a8");
        static readonly Guid BildFabrik = new Guid("df0385db-672f-4a9d-806e-c2442f343e86");
        static readonly Guid PufferFabrik = new Guid("71af914d-c10f-484b-bc50-14bc623b3a27");
        static readonly Guid PufferZugriff = new Guid("905a0fef-bc53-11df-8c49-001e4fc686da");
        static readonly Guid AsyncInfo = new Guid("00000036-0000-0000-c000-000000000046");

        const int FristMs = 20000;

        /// <summary>Eine COM-Schnittstelle, die sich selbst wieder freigibt. Nr ist die Stelle der Methode in ihrer Tabelle (die ersten sechs gehören IInspectable).</summary>
        sealed class Com : IDisposable
        {
            public IntPtr P;
            public Com(IntPtr p) { P = p; }
            public void* Nr(int n) { return (*(void***)P)[n]; }
            public bool Leer { get { return P == IntPtr.Zero; } }
            public void Dispose() { if (P != IntPtr.Zero) { Marshal.Release(P); P = IntPtr.Zero; } }

            public Com Als(Guid iid)
            {
                IntPtr r;
                Gut(Marshal.QueryInterface(P, in iid, out r));
                return new Com(r);
            }

            public IntPtr Zeiger(int n) { IntPtr r; Gut(((delegate* unmanaged<IntPtr, IntPtr*, int>)Nr(n))(P, &r)); return r; }
            public Com Teil(int n) { return new Com(Zeiger(n)); }
            public int Zahl(int n) { int r; Gut(((delegate* unmanaged<IntPtr, int*, int>)Nr(n))(P, &r)); return r; }

            public string Text(int n)
            {
                IntPtr h = Zeiger(n);
                if (h == IntPtr.Zero) return "";
                int l;
                char* c = WindowsGetStringRawBuffer(h, out l);
                string s = new string(c, 0, l);
                WindowsDeleteString(h);
                return s;
            }

            /// <summary>Alle Einträge einer Liste (IVectorView): GetAt an Stelle 6, die Anzahl an Stelle 7.</summary>
            public IEnumerable<Com> Liste()
            {
                int n = Zahl(7);
                for (int i = 0; i < n; i++) yield return Bei(i);
            }

            Com Bei(int i) { IntPtr r; Gut(((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Nr(6))(P, (uint)i, &r)); return new Com(r); }
        }

        static void Gut(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

        static Com Fabrik(string klasse, Guid iid)
        {
            IntPtr name, f;
            Gut(WindowsCreateString(klasse, klasse.Length, out name));
            try { Gut(RoGetActivationFactory(name, &iid, out f)); return new Com(f); }
            finally { WindowsDeleteString(name); }
        }

        /// <summary>Die Texterkennung in einer Sprache des Nutzers, sonst in irgendeiner, die es auf diesem PC gibt.</summary>
        static Com Leser(Com fabrik)
        {
            var l = fabrik.Teil(10);                                                              // TryCreateFromUserProfileLanguages
            if (!l.Leer) return l;
            using (var sprachen = fabrik.Teil(7))                                                 // AvailableRecognizerLanguages
                foreach (var s in sprachen.Liste())
                    using (s)
                    {
                        IntPtr r;
                        Gut(((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)fabrik.Nr(9))(fabrik.P, s.P, &r));      // TryCreateFromLanguage
                        if (r != IntPtr.Zero) return new Com(r);
                    }
            throw new Exception(FehltText);
        }

        static List<List<Wort>> Laufen(Bitmap bild)
        {
            int start = RoInitialize(1);
            try
            {
                Com fabrik;
                try { fabrik = Fabrik("Windows.Media.Ocr.OcrEngine", OcrFabrik); }
                catch (Exception x) { throw new Exception("Texterkennung nicht verfügbar: Dieses Windows bringt keine mit (" + x.Message.Trim() + ")."); }
                using (fabrik)
                using (var leser = Leser(fabrik))
                {
                    // Bildschirmschrift ist für die Erkennung klein: Doppelt so groß liest sie deutlich besser.
                    int groesste = fabrik.Zahl(6);
                    double f = (long)bild.Width * bild.Height <= 4500000 ? 2 : 1;
                    f = Math.Min(f, (double)groesste / Math.Max(bild.Width, bild.Height));
                    int b = Math.Max(40, (int)(bild.Width * f)), h = Math.Max(40, (int)(bild.Height * f));
                    using (var gross = new Bitmap(b, h, PixelFormat.Format32bppRgb))
                    {
                        using (var g = Graphics.FromImage(gross))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(bild, new Rectangle(0, 0, (int)(bild.Width * f), (int)(bild.Height * f)), 0, 0, bild.Width, bild.Height, GraphicsUnit.Pixel);
                        }
                        using (var weich = AlsSoftwareBitmap(gross)) return Erkannt(leser, weich, f);
                    }
                }
            }
            finally { if (start >= 0) RoUninitialize(); }
        }

        static Com AlsSoftwareBitmap(Bitmap b)
        {
            int menge = b.Width * b.Height * 4;
            using (var pf = Fabrik("Windows.Storage.Streams.Buffer", PufferFabrik))
            using (var bf = Fabrik("Windows.Graphics.Imaging.SoftwareBitmap", BildFabrik))
            {
                IntPtr roh;
                Gut(((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)pf.Nr(6))(pf.P, (uint)menge, &roh));
                using (var puffer = new Com(roh))
                {
                    Gut(((delegate* unmanaged<IntPtr, uint, int>)puffer.Nr(8))(puffer.P, (uint)menge));      // Length
                    using (var zugriff = puffer.Als(PufferZugriff))
                    {
                        byte* ziel = (byte*)zugriff.Zeiger(3);
                        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                        try { for (int y = 0; y < b.Height; y++) Buffer.MemoryCopy((byte*)d.Scan0 + (long)y * d.Stride, ziel + (long)y * b.Width * 4, b.Width * 4, b.Width * 4); }
                        finally { b.UnlockBits(d); }
                    }
                    IntPtr r;
                    Gut(((delegate* unmanaged<IntPtr, IntPtr, int, int, int, int, IntPtr*, int>)bf.Nr(10))(bf.P, puffer.P, 87, b.Width, b.Height, 2, &r));      // Bgra8, Deckkraft egal
                    return new Com(r);
                }
            }
        }

        static List<List<Wort>> Erkannt(Com leser, Com bild, double f)
        {
            IntPtr op;
            Gut(((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)leser.Nr(6))(leser.P, bild.P, &op));      // RecognizeAsync
            using (var lauf = new Com(op))
            using (var info = lauf.Als(AsyncInfo))
            {
                long bis = Environment.TickCount64 + FristMs;
                int stand;
                while ((stand = info.Zahl(7)) == 0)
                {
                    if (Environment.TickCount64 > bis) throw new TimeoutException("Texterkennung: keine Antwort nach " + FristMs / 1000 + " s.");
                    Program.StoppPruefen();
                    Thread.Sleep(10);
                }
                if (stand != 1) throw new Exception("Die Texterkennung ist fehlgeschlagen (0x" + info.Zahl(8).ToString("X8") + ").");
                var alle = new List<List<Wort>>();
                using (var ergebnis = lauf.Teil(8))
                using (var zeilen = ergebnis.Teil(6))
                    foreach (var z in zeilen.Liste())
                        using (z)
                        using (var woerter = z.Teil(6))
                        {
                            var l = new List<Wort>();
                            foreach (var w in woerter.Liste())
                                using (w)
                                {
                                    RectangleF o;                                                 // vier Kommazahlen, genau wie Windows.Foundation.Rect
                                    Gut(((delegate* unmanaged<IntPtr, RectangleF*, int>)w.Nr(6))(w.P, &o));
                                    l.Add(new Wort { Text = w.Text(7), Ort = new RectangleF((float)(o.X / f), (float)(o.Y / f), (float)(o.Width / f), (float)(o.Height / f)) });
                                }
                            alle.Add(l);
                        }
                try { ((delegate* unmanaged<IntPtr, int>)info.Nr(10))(info.P); } catch { }      // Close
                return alle;
            }
        }
    }
}
