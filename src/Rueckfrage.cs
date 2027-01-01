// Rückfrage beim Nutzer: Bevor die KI etwas absendet, löscht, kauft oder veröffentlicht, fragt ihn ein kleines Fenster auf seinem Bildschirm.
// Das Fenster gehört einem eigenen Prozess („geisterhand.exe rueckfrage …“) auf dem sichtbaren Schreibtisch, auch wenn der Schritt selbst
// auf dem versteckten Bildschirm oder im Admin-Dienst läuft. Die Antwort ist der Rückgabewert dieses Prozesses. Es zählt nur die echte Maus.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace Geisterhand
{
    static class Rueckfrage
    {
        /// <summary>
        /// So lange steht das Fenster da. Viele KI-Anwendungen geben ein Werkzeug nach 60 Sekunden auf; die Antwort muss vorher zurück sein,
        /// sonst liefe der Schritt nach einem späten Ja noch los, obwohl die KI ihn schon abgeschrieben hat.
        /// </summary>
        public const int FristMs = 50000;

        const int Erlaubt = 21, Eine15 = 22, Abgelehnt = 23, Abgelaufen = 24, Dauerhaft = 25;
        const int FreiMinuten = 15, MerkeAblehnungMs = 120000;

        // ---------------------------------------------------------------- Welche Schritte sind heikel?

        // Als ganze Wörter, Umlaute aufgelöst (löschen = loeschen).
        static readonly HashSet<string> Immer = new HashSet<string>
        {
            "senden", "absenden", "abschicken", "versenden", "verschicken", "send", "submit",
            "loeschen", "entfernen", "delete", "remove",
            "kaufen", "bestellen", "bezahlen", "buy", "purchase", "checkout",
            "veroeffentlichen", "publish", "ueberweisen"
        };

        // Mehrdeutig („Blog post“, „Sort order“, „Posten einfügen“): Sie zählen nur, wenn sie den Schritt benennen, also allein, vorn oder hinten stehen.
        static readonly HashSet<string> Vorn = new HashSet<string> { "post", "order", "pay", "transfer" };
        static readonly HashSet<string> Hinten = new HashSet<string> { "posten", "order", "pay", "transfer" };
        static readonly HashSet<string> KeinSchrittDanach = new HashSet<string> { "by", "history", "historie", "details", "status", "number", "id", "date", "summary", "list", "office", "code", "type", "settings", "options" };
        static readonly HashSet<string> KeinSchrittDavor = new HashSet<string> { "sort", "in", "my", "your", "tab", "reading", "alphabetical", "ascending", "descending", "last", "previous", "next", "view", "z", "the" };
        static readonly HashSet<string> Verneint = new HashSet<string> { "nicht", "nie", "kein", "keine", "ohne", "not", "never", "without", "dont" };

        static readonly HashSet<string> Knoepfe = new HashSet<string> { "Button", "SplitButton", "MenuItem" };
        // Hier ist der Name oft bloß Inhalt (eine Datei „delete“, ein Satz mit „senden“): nur kurze Aufschriften zählen.
        static readonly HashSet<string> Beschriftet = new HashSet<string> { "Hyperlink", "Text", "Image", "Custom", "Group", "Pane" };

        static List<string> Woerter(string s)
        {
            var l = new List<string>();
            var w = new StringBuilder();
            foreach (char roh in (s ?? "").Normalize(NormalizationForm.FormC).ToLowerInvariant().Replace("'", "").Replace("’", ""))
            {
                if (roh == '\u00AD' || roh == '\u200B' || roh == '&') continue;      // weiche Trennung und Zugriffstaste („Lö&schen“) teilen kein Wort
                if (roh == 'ä') w.Append("ae");
                else if (roh == 'ö') w.Append("oe");
                else if (roh == 'ü') w.Append("ue");
                else if (roh == 'ß') w.Append("ss");
                else if (char.IsLetterOrDigit(roh)) w.Append(roh);
                else if (w.Length > 0) { l.Add(w.ToString()); w.Clear(); }
            }
            if (w.Length > 0) l.Add(w.ToString());
            return l;
        }

        /// <summary>Benennt diese Aufschrift etwas, das sich nicht zurücknehmen lässt: senden, löschen, kaufen, veröffentlichen, überweisen?</summary>
        public static bool Heikel(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            // Das Tastenkürzel hinter dem Tabulator und eine Zahl in Klammern gehören nicht zum Namen: „Löschen\tEntf“, „Senden (3)“.
            var w = Woerter(name.Split('\t')[0]);
            while (w.Count > 1 && w[w.Count - 1].All(char.IsDigit)) w.RemoveAt(w.Count - 1);
            for (int i = 0; i < w.Count; i++)
                if ((w[i] == "undo" || w[i] == "rueckgaengig") && (i == 0 || !Verneint.Contains(w[i - 1]))) return false;      // „Löschen rückgängig machen“
            for (int i = 0; i < w.Count; i++)
            {
                if (i > 0 && Verneint.Contains(w[i - 1])) continue;                                                             // „Nicht senden“
                if (Immer.Contains(w[i])) return true;
                bool vorn = i == 0 && Vorn.Contains(w[i]) && (w.Count == 1 || !KeinSchrittDanach.Contains(w[1]));
                bool hinten = i == w.Count - 1 && Hinten.Contains(w[i]) && (i == 0 || !KeinSchrittDavor.Contains(w[i - 1]));
                if (vorn || hinten) return true;
            }
            return false;
        }

        /// <summary>Dasselbe für ein Element: Bei Knöpfen und Menüpunkten zählt jeder Name, bei Links und Texten nur eine kurze Aufschrift, bei Feldern und Listeneinträgen keiner.</summary>
        public static bool Heikel(string name, ControlType art)
        {
            string a = art == null ? "" : art.ProgrammaticName.Replace("ControlType.", "");
            if (Knoepfe.Contains(a)) return Heikel(name);
            return Beschriftet.Contains(a) && Woerter(name).Count <= 4 && Heikel(name);
        }

        /// <summary>Folgen, die in vielen Programmen sofort absenden (strg+enter) oder endgültig löschen (umschalt+entf). null = keine dabei.</summary>
        public static string HeikleTaste(string tasten)
        {
            foreach (var t in (tasten ?? "").ToLowerInvariant().Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var teile = t.Split('+').Select(x => x.Trim()).ToArray();
                string letzte = teile[teile.Length - 1];
                bool strg = false, um = false;
                for (int i = 0; i < teile.Length - 1; i++)
                {
                    if (teile[i] == "strg" || teile[i] == "ctrl" || teile[i] == "steuerung") strg = true;
                    if (teile[i] == "umschalt" || teile[i] == "shift") um = true;
                }
                if (strg && (letzte == "enter" || letzte == "eingabe" || letzte == "return")) return t;
                if (um && (letzte == "entf" || letzte == "delete" || letzte == "del")) return t;
            }
            return null;
        }

        /// <summary>Drückt eine dieser Tasten den Knopf, auf dem die Schreibmarke steht?</summary>
        public static bool DruecktKnopf(string tasten)
        {
            return (tasten ?? "").ToLowerInvariant().Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(t => t == "enter" || t == "eingabe" || t == "return" || t == "leer" || t == "leertaste" || t == "space");
        }

        // ---------------------------------------------------------------- Einstellung

        /// <summary>Wird der Nutzer gefragt? Vorgabe: ja. Abschalten kann das nur er im Geisterhand-Fenster. Lässt sich die Einstellung nicht lesen, wird gefragt.</summary>
        public static bool An
        {
            get { string s; return !Einstellung.HoleSicher("rueckfrage", out s) || s != "aus"; }
        }

        /// <summary>Die Testreihe beantwortet die Fragen selbst. Damit sieht Geisterhand auch dann nach, wenn der Nutzer dauerhaft erlaubt hat.</summary>
        public static bool InPruefung => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GEISTERHAND_RUECKFRAGE_TEST"));

        public static bool Setze(bool an)
        {
            return Einstellung.Setze(new Dictionary<string, string> { { "rueckfrage", an ? null : "aus" }, { "rueckfrage_frei_bis", null } });
        }

        /// <summary>Bis wann der Nutzer alles erlaubt hat (Ortszeit), oder null. Ein Zeitpunkt, der weiter weg liegt als 15 Minuten, stammt nicht von hier und gilt nicht.</summary>
        public static DateTime? FreiBis
        {
            get
            {
                string s;
                DateTime t;
                if (!Einstellung.HoleSicher("rueckfrage_frei_bis", out s) || s == null) return null;
                if (!DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) return null;
                var jetzt = DateTime.UtcNow;
                return t > jetzt && t <= jetzt.AddMinutes(FreiMinuten) ? t.ToLocalTime() : (DateTime?)null;
            }
        }

        // ---------------------------------------------------------------- Fragen

        static readonly Dictionary<string, long> abgelehnt = new Dictionary<string, long>();

        /// <summary>
        /// Fragt den Nutzer, wenn der Schritt heikel ist, und wirft, wenn er ablehnt oder nicht antwortet. art: druecken, klicken, menue, taste.
        /// true = er wurde gefragt (dann kann seitdem Zeit vergangen sein).
        /// </summary>
        public static bool Frage(IntPtr fenster, string art, string name)
        {
            IntPtr haupt = Win.GetAncestor(fenster, 2);
            if (haupt == IntPtr.Zero) haupt = fenster;
            string titel = Sauber(Win.Titel(haupt), 90), prog = Sauber(Win.Info(haupt).Prozess, 40);
            name = Sauber(name, 160);
            string probe = Probe(haupt, titel);
            if (probe == null && !An)
            {
                Program.Vermerk = "ohne Rückfrage, dauerhaft erlaubt";      // auch das soll er im Verlauf nachsehen können
                Program.Log("Rückfrage " + art + " entfällt: dauerhaft erlaubt");
                return false;
            }
            DateTime? frei = probe == "frei" ? DateTime.Now.AddMinutes(1) : probe == null ? FreiBis : null;
            if (frei != null)
            {
                // Der Nutzer soll nachsehen können, was während seiner Freigabe ohne Frage durchging.
                Program.Vermerk = "ohne Rückfrage, Freigabe bis " + frei.Value.ToString("HH:mm", CultureInfo.InvariantCulture);
                Program.Log("Rückfrage " + art + " entfällt: " + Program.Vermerk);
                return false;
            }

            string schritt = prog + "\u0001" + art + "\u0001" + name;
            string wo = " in \"" + (titel.Length > 0 ? titel : prog).Replace('"', '\'') + "\"", was = "\"" + name.Replace('"', '\'') + "\"" + wo;
            lock (abgelehnt)
            {
                long wann;
                if (probe == null && abgelehnt.TryGetValue(schritt, out wann) && Environment.TickCount64 - wann < MerkeAblehnungMs)
                    throw new Exception("Vom Nutzer abgelehnt (gerade eben, deshalb wurde er nicht noch einmal gefragt): " + was + ". Es wurde nichts ausgeführt.");
            }
            int code = probe != null ? (probe == "ja" ? Erlaubt : probe == "nein" ? Abgelehnt : Abgelaufen) : Zeige(prog, titel, art, name);
            Program.Log("Rückfrage " + art + " " + was + " → " + (code == Erlaubt ? "erlaubt" : code == Eine15 ? "15 Minuten alles erlaubt" : code == Dauerhaft ? "für diesen Computer immer erlaubt" : code == Abgelehnt ? "abgelehnt" : "ohne Antwort"));
            if (code == Eine15)
            {
                // Das schreibt der fragende Prozess und nie das Fenster: Ein von Hand gestartetes Fenster gibt damit nichts frei.
                Einstellung.Setze("rueckfrage_frei_bis", DateTime.UtcNow.AddMinutes(FreiMinuten).AddSeconds(-1).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
                return true;
            }
            if (code == Dauerhaft)
            {
                // Dasselbe wie der Haken im Geisterhand-Fenster, dort lässt es sich zurücknehmen. Misslingt das Speichern, gilt das Ja für diesen Schritt.
                if (!Setze(false)) Program.Log("Die Dauer-Erlaubnis ließ sich nicht speichern");
                return true;
            }
            if (code == Erlaubt) return true;
            if (code == Abgelehnt)
            {
                lock (abgelehnt) abgelehnt[schritt] = Environment.TickCount64;
                throw new Exception("Vom Nutzer abgelehnt: " + was + ". Es wurde nichts ausgeführt.");
            }
            throw new Exception("Rückfrage ohne Antwort: Der Nutzer wurde gefragt, ob " + was + " sein darf, und hat nicht geantwortet. Es wurde nichts ausgeführt.");
        }

        /// <summary>
        /// Nur für die Testreihe: Die Antwort steht in einer Datei, deren Pfad der Prozess schon beim Start mitbekommen haben muss, und sie gilt
        /// allein für Fenster, deren Titel mit „GH “ beginnt und deren Handle die Testreihe hinter die Antwort geschrieben hat. Nie im Admin-Dienst.
        /// Ein Werkzeug, das diese Umgebung setzt, gibt es nicht.
        /// </summary>
        static string Probe(IntPtr fenster, string titel)
        {
            string datei = Environment.GetEnvironmentVariable("GEISTERHAND_RUECKFRAGE_TEST");
            if (string.IsNullOrEmpty(datei) || Program.AmAdmin || !titel.StartsWith("GH ", StringComparison.Ordinal)) return null;
            try
            {
                var t = File.ReadAllText(datei).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                return t.Skip(1).Contains("0x" + fenster.ToInt64().ToString("X")) ? t[0].ToLowerInvariant() : null;
            }
            catch { return null; }
        }

        static string Sauber(string s, int laenge)
        {
            var sb = new StringBuilder();
            foreach (char c in s ?? "")
            {
                var k = char.GetUnicodeCategory(c);
                if (k == UnicodeCategory.Format) continue;                            // unsichtbare Zeichen, auch solche, die die Schreibrichtung umdrehen
                bool leer = char.IsWhiteSpace(c) || k == UnicodeCategory.Control;
                if (leer && (sb.Length == 0 || sb[sb.Length - 1] == ' ')) continue;
                sb.Append(leer ? ' ' : c);
            }
            string t = sb.ToString().Trim();
            return t.Length <= laenge ? t : t.Substring(0, laenge - 1).TrimEnd() + "…";
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetExitCodeProcess(IntPtr h, out int code);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool TerminateProcess(IntPtr h, uint code);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        static int Zeige(string prog, string titel, string art, string name)
        {
            var o = new JsonObject { ["p"] = prog, ["f"] = titel, ["a"] = art, ["n"] = name };
            string daten = Convert.ToBase64String(Encoding.UTF8.GetBytes(o.ToJsonString()));
            IntPtr griff;
            try { griff = Schirm.StarteSichtbar("rueckfrage " + daten); }
            catch (Exception x) { Program.Log("Rückfrage ließ sich nicht zeigen: " + x.Message); return Abgelaufen; }
            try
            {
                var bis = Environment.TickCount64 + FristMs + 6000;
                while (Environment.TickCount64 < bis)
                {
                    if (WaitForSingleObject(griff, 100) == 0)
                    {
                        int code;
                        return GetExitCodeProcess(griff, out code) ? code : Abgelaufen;
                    }
                    Program.StoppPruefen();
                }
                return Abgelaufen;
            }
            finally
            {
                if (WaitForSingleObject(griff, 0) != 0) TerminateProcess(griff, Abgelaufen);      // angehalten oder hängen geblieben: Das Fenster soll nicht stehen bleiben
                CloseHandle(griff);
            }
        }

        // ---------------------------------------------------------------- Das Fenster

        /// <summary>geisterhand.exe rueckfrage &lt;Base64&gt;: zeigt das Fenster und gibt die Antwort als Rückgabewert.</summary>
        public static int Lauf(string daten)
        {
            JsonObject o;
            try { o = (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(daten ?? ""))); }
            catch { return Abgelaufen; }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var f = new Frage_(Sauber((string)o["p"], 40), Sauber((string)o["f"], 90), (string)o["a"] ?? "", Sauber((string)o["n"], 160)))
            {
                Application.Run(f);
                return f.Antwort;
            }
        }

        public const string Titel = "Geisterhand fragt nach";

        /// <summary>Ein Knopf, der nur auf die echte Maus hört: Er nimmt keine Tastatur an und bietet der Bedienschnittstelle nichts zum Drücken.</summary>
        class Mausknopf : Control
        {
            readonly bool haupt;
            bool drueber, unten;
            public float F = 1f;
            public Func<bool> Bereit;
            public event Action Gedrueckt;

            [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
            [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
            [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
            [DllImport("user32.dll")] static extern int GetSystemMetrics(int n);
            [StructLayout(LayoutKind.Sequential)] struct INPUT_MESSAGE_SOURCE { public int Geraet, Herkunft; }
            [DllImport("user32.dll")] static extern bool GetCurrentInputMessageSource(out INPUT_MESSAGE_SOURCE q);

            public Mausknopf(string text, bool haupt)
            {
                Text = text;
                this.haupt = haupt;
                SetStyle(ControlStyles.Selectable, false);
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                TabStop = false;
                Cursor = Cursors.Hand;
                AccessibleRole = AccessibleRole.StaticText;
            }

            /// <summary>Steht der echte Mauszeiger auf diesem Knopf, und liegt kein anderes Fenster darüber?</summary>
            bool ZeigerHier()
            {
                POINT p;
                return GetCursorPos(out p) && WindowFromPoint(p) == Handle;
            }

            /// <summary>
            /// Ist die Maustaste wirklich unten? Eine geschickte Fensternachricht ändert daran nichts. Arbeitet der Nutzer gerade in einem Programm mit
            /// Admin-Rechten, gibt Windows über die Taste keine Auskunft; dann zählt, dass die laufende Nachricht nachweislich von einem Gerät kommt.
            /// </summary>
            static bool TasteEcht()
            {
                if ((GetAsyncKeyState(GetSystemMetrics(23) != 0 ? 2 : 1) & 0x8000) != 0) return true;      // SM_SWAPBUTTON: Links und rechts können getauscht sein
                try { INPUT_MESSAGE_SOURCE q; return GetCurrentInputMessageSource(out q) && q.Herkunft == 1; } catch { return false; }      // IMO_HARDWARE
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                unten = e.Button == MouseButtons.Left && Bereit != null && Bereit() && ZeigerHier() && TasteEcht();
                Invalidate();
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                bool war = unten;
                unten = false;
                Invalidate();
                if (war && e.Button == MouseButtons.Left && ZeigerHier() && Gedrueckt != null) Gedrueckt();
            }

            protected override void OnMouseEnter(EventArgs e) { drueber = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { drueber = false; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                Zeichner.Fein(g);
                Color grund = haupt ? (unten ? Color.FromArgb(0x3E, 0x31, 0xA8) : drueber ? Color.FromArgb(0x4B, 0x3C, 0xC6) : Stil.Geist)
                                    : (unten ? Stil.Linie : drueber ? Stil.Nebel : Stil.Papier);
                using (var b = new SolidBrush(grund)) g.FillRectangle(b, ClientRectangle);
                if (!haupt) using (var st = new Pen(Stil.Linie, Math.Max(1f, F))) g.DrawRectangle(st, F / 2, F / 2, Width - F, Height - F);
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                using (var s = new Font("Segoe UI", 13f * F, haupt ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
                using (var b = new SolidBrush(haupt ? Color.White : Stil.Tinte)) g.DrawString(Text, s, b, new RectangleF(0, 0, Width, Height), sf);
            }
        }

        class Frage_ : Form
        {
            public int Antwort = Abgelaufen;
            readonly string prog, fenster, schritt;
            readonly Mausknopf ja, viertel, nein, immer;
            readonly System.Windows.Forms.Timer uhr = new System.Windows.Forms.Timer { Interval = 250 };
            readonly long ab = Environment.TickCount64;
            float f = 1f;

            public Frage_(string prog, string fenster, string art, string name)
            {
                this.prog = prog; this.fenster = fenster;
                schritt = (art == "taste" ? Sprache.T("Taste drücken: ") : art == "menue" ? Sprache.T("Menüpunkt wählen: ") : art == "klicken" ? Sprache.T("Anklicken: ") : Sprache.T("Knopf drücken: ")) + "„" + name + "“";
                Text = Titel;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                ShowInTaskbar = false;
                TopMost = true;
                DoubleBuffered = true;
                BackColor = Stil.Papier;
                ja = new Mausknopf(Sprache.T("Erlauben"), true);
                viertel = new Mausknopf(Sprache.T("15 Minuten alles erlauben"), false);
                nein = new Mausknopf(Sprache.T("Ablehnen"), false);
                immer = new Mausknopf(Sprache.T("Immer für diesen Computer erlauben"), false);
                ja.Gedrueckt += () => Schluss(Erlaubt);
                viertel.Gedrueckt += () => Schluss(Eine15);
                nein.Gedrueckt += () => Schluss(Abgelehnt);
                immer.Gedrueckt += () => Schluss(Dauerhaft);
                foreach (var k in new[] { ja, viertel, nein, immer })
                {
                    // Geht das Fenster gerade dort auf, wo der Nutzer ohnehin klickt (im Spiel, in einem Programm), zählt dieser Klick nicht.
                    k.Bereit = () => Environment.TickCount64 - ab > 1200;
                    Controls.Add(k);
                }
                var platz = Platz();
                Location = new Point(platz.Right - 60, platz.Bottom - 60);      // erst auf den richtigen Bildschirm, damit dessen Vergrößerung gilt
                uhr.Tick += (o, a) =>
                {
                    if (Environment.TickCount64 - ab > FristMs || Program.Pause) Schluss(Abgelaufen);
                    else Invalidate();
                };
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    var p = base.CreateParams;
                    p.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008;      // WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW, WS_EX_TOPMOST
                    p.ClassStyle |= 0x00020000;                             // CS_DROPSHADOW
                    return p;
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; }      // WM_MOUSEACTIVATE → MA_NOACTIVATE: Auch der Klick nimmt dem Nutzer nicht den Fokus
                base.WndProc(ref m);
            }

            void Schluss(int antwort)
            {
                uhr.Stop();
                Antwort = antwort;
                Close();
            }

            /// <summary>Der Bildschirm, der Geisterhand gehört. Sonst der Hauptbildschirm, und wenn dort ein Vollbild läuft, lieber einer daneben.</summary>
            static Rectangle Platz()
            {
                Screen m = null;
                try { m = Monitore.Gewaehlt(); } catch { }
                if (m == null)
                {
                    m = Screen.PrimaryScreen;
                    try
                    {
                        if (Win.Vollbild() != null)
                        {
                            RECT r;
                            Win.GetWindowRect(Win.GetForegroundWindow(), out r);
                            var spiel = Screen.FromRectangle(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom));
                            m = Screen.AllScreens.FirstOrDefault(x => x.DeviceName != spiel.DeviceName) ?? m;
                        }
                    }
                    catch { }
                }
                return m.WorkingArea;
            }

            protected override void OnLoad(EventArgs e)
            {
                base.OnLoad(e);
                f = DeviceDpi / 96f;
                int breite = (int)(440 * f), rand = (int)(18 * f), kh = (int)(34 * f);
                float h;
                using (var g = CreateGraphics()) h = Male(g, breite, false);
                int y = (int)h, x = rand, l = (int)(8 * f);
                Size = new Size(breite, y + 2 * kh + l + rand);
                int frei = breite - 2 * rand - 2 * l;
                int b1 = (int)(frei * 0.26), b2 = (int)(frei * 0.48);
                foreach (var k in new[] { ja, viertel, nein, immer }) k.F = f;
                ja.SetBounds(x, y, b1, kh);
                viertel.SetBounds(x + b1 + l, y, b2, kh);
                nein.SetBounds(x + b1 + b2 + 2 * l, y, frei - b1 - b2, kh);
                immer.SetBounds(x, y + kh + l, breite - 2 * rand, kh);
                var p = Platz();
                // Fragen mehrere Sitzungen zugleich, stehen die Fenster übereinander statt aufeinander.
                int davor = 0;
                for (IntPtr w = IntPtr.Zero; davor < 6 && (w = FindWindowExW(IntPtr.Zero, w, null, Titel)) != IntPtr.Zero;) if (w != Handle && Win.IsWindowVisible(w)) davor++;
                int abstand = (int)(16 * f);
                Location = new Point(p.Right - Width - abstand, Math.Max(p.Top + abstand, p.Bottom - (davor + 1) * (Height + abstand)));
                uhr.Start();
            }

            [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr eltern, IntPtr nach, string klasse, string titel);

            float Male(Graphics g, int breite, bool malen)
            {
                Zeichner.Fein(g);
                float rand = 18 * f, x = rand, y = 16 * f, geist = 26 * f, b = breite - 2 * rand;
                if (malen) Zeichner.Geist(g, x, y, geist, Stil.Geist, Color.White);
                using (var kopf = new Font("Segoe UI", 17f * f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var fett = new Font("Segoe UI", 14.5f * f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var klein = new Font("Segoe UI", 13f * f, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    y += Math.Max(geist * 1.12f, Zeichner.Absatz(g, Sprache.T("Darf die KI das tun?"), kopf, Stil.Tinte, x + geist + 10 * f, y + 1 * f, b - geist - 10 * f, malen)) + 12 * f;
                    y += Zeichner.Absatz(g, schritt, fett, Stil.Tinte, x, y, b, malen) + 6 * f;
                    y += Zeichner.Absatz(g, Sprache.T("Programm: ") + prog, klein, Stil.Blass, x, y, b, malen) + 2 * f;
                    if (fenster.Length > 0) y += Zeichner.Absatz(g, Sprache.T("Fenster: ") + fenster, klein, Stil.Blass, x, y, b, malen) + 2 * f;
                    long rest = Math.Max(0, (FristMs - (Environment.TickCount64 - ab) + 999) / 1000);
                    y += 6 * f;
                    y += Zeichner.Absatz(g, Sprache.T("Ohne Antwort passiert nichts. Noch ") + rest + " s", klein, Stil.Blass, x, y, b, malen) + 12 * f;
                }
                return y;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Male(e.Graphics, Width, true);
                using (var st = new Pen(Stil.Geist, 2 * f)) e.Graphics.DrawRectangle(st, f, f, Width - 2 * f, Height - 2 * f);
            }
        }
    }
}
