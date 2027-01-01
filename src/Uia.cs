// Lesen und Bedienen über die Windows-Schnittstelle "UI Automation":
// Fenster kommen als Textliste (Knöpfe, Felder, Beschriftungen) statt als Bild, bedient wird ohne Mauszeiger.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace Geisterhand
{
    static partial class Uia
    {
        // ---------------------------------------------------------------- Hilfen

        static T MitZeit<T>(Func<T> f, int ms, string was)
        {
            var t = Task.Run(f);
            bool fertig;
            try { fertig = t.Wait(ms); }
            catch (AggregateException ae) { ExceptionDispatchInfo.Capture(ae.InnerException ?? ae).Throw(); throw; }
            if (!fertig) throw new TimeoutException(was + ": keine Antwort nach " + (ms / 1000.0).ToString("0.#") + " s.");
            return t.Result;
        }

        /// <summary>Führt etwas aus und wartet höchstens ms. false = läuft noch (z. B. weil ein Dialog aufging).</summary>
        static bool Mach(Action a, int ms)
        {
            var t = Task.Run(a);
            try { return t.Wait(ms); }
            catch (AggregateException ae) { ExceptionDispatchInfo.Capture(ae.InnerException ?? ae).Throw(); throw; }
        }

        /// <summary>
        /// Schickt eine Bedienung los. Ab hier gilt: Scheitert der Schritt noch, ist offen, ob er beim Programm angekommen ist.
        /// Er wird dann als „ungewiss“ gemeldet statt als Fehler, damit ihn niemand blind wiederholt und etwas doppelt auslöst.
        /// Sagt das Programm dagegen sofort klar ab (Zustand passt nicht, Element deaktiviert), ist nichts angekommen: Das bleibt ein Fehler.
        /// </summary>
        static bool Wirk(Action a, int ms)
        {
            bool schonWas = Program.Unterwegs;
            Program.Unterwegs = true;
            try { return Mach(a, ms); }
            catch (Exception x) when (x is InvalidOperationException || x is ElementNotEnabledException || x is ArgumentException)
            {
                Program.Unterwegs = schonWas;
                throw;
            }
        }

        static Exception KeineAntwort(string wer, int ms)
        {
            return new TimeoutException(wer + ": Das Programm hat nach " + (ms / 1000.0).ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',') + " s noch nicht geantwortet.");
        }

        /// <summary>Zusatz, wenn ein Programm den Schritt angenommen, aber noch nicht bestätigt hat (üblich, wenn dabei ein Fenster aufgeht).</summary>
        const string NochOffen = " Das Programm antwortet noch nicht, meist ist dabei ein Fenster aufgegangen. Nicht wiederholen, sondern erst mit fenster nachsehen.";

        static string Zahl(double d)
        {
            return d.ToString("0.###", CultureInfo.InvariantCulture);
        }

        /// <summary>0 = kein Passwortfeld, 1 = Passwortfeld, 2 = ließ sich nicht feststellen (wird wie ein Passwortfeld behandelt).</summary>
        static int Passwort(AutomationElement e)
        {
            try
            {
                var c = e.Current;
                if (c.IsPassword) return 1;
                int h = c.NativeWindowHandle;
                if (h != 0 && Win.PasswortStil((IntPtr)h)) return 1;
                return 0;
            }
            catch (ElementNotAvailableException) { throw; }
            catch { return 2; }
        }

        /// <summary>Im Zweifel geschützt: Passwortfelder und Felder, bei denen sich das nicht klären lässt, werden nicht angefasst.</summary>
        static void PasswortSperre(AutomationElement e, string meldung)
        {
            int pw = Passwort(e);
            if (pw == 1) throw new Exception(meldung);
            if (pw == 2) throw new Exception("Ob das ein Passwortfeld ist, ließ sich nicht feststellen. Im Zweifel fasse ich das Feld nicht an.");
        }

        /// <summary>
        /// Browser-Fenster geben getippte Zeichen an das Feld weiter, in dem die Schreibmarke steht – das kann ein anderes sein als das Ziel.
        /// Steht sie in einem Passwortfeld, wird nicht getippt. Lässt sich das nicht prüfen, ebenfalls nicht.
        /// </summary>
        static void KeinPasswortFokus(IntPtr top)
        {
            bool drin;
            try
            {
                drin = MitZeit(() =>
                {
                    var wurzel = AutomationElement.FromHandle(top);
                    var bed = new AndCondition(
                        new PropertyCondition(AutomationElement.HasKeyboardFocusProperty, true),
                        new PropertyCondition(AutomationElement.IsPasswordProperty, true));
                    return wurzel.FindFirst(TreeScope.Descendants, bed) != null;
                }, 5000, "Passwort-Prüfung");
            }
            catch (Exception)
            {
                throw new Exception("Ich konnte nicht prüfen, ob die Schreibmarke gerade in einem Passwortfeld steht. Im Zweifel tippe ich nicht. " +
                                    "Ausweg: das gewünschte Eingabefeld mit nr angeben.");
            }
            if (drin) throw new Exception("Die Schreibmarke steht in einem Passwortfeld. Dort tippe ich nicht.");
        }

        public static string TypName(ControlType ct)
        {
            if (ct == null) return "?";
            string n = ct.ProgrammaticName ?? "?";
            int i = n.IndexOf('.');
            return i >= 0 ? n.Substring(i + 1) : n;
        }

        public static string Kurz(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r\n", " ⏎ ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ').Trim();
            if (s.Length <= max) return s;
            // Vor dem Kürzen schwärzen: Von einem Zugangsschlüssel, der über die Schnittstelle reicht, bliebe sonst der Anfang lesbar.
            s = Schwarz.Mach(s);
            if (s.Length <= max) return s;
            if (max > 0 && char.IsHighSurrogate(s[max - 1])) max--;      // kein halbes Emoji
            return s.Substring(0, max) + "…";
        }

        static bool Enthaelt(string text, string teil)
        {
            return !string.IsNullOrEmpty(text) && text.IndexOf(teil, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Prüfzeichen eines Elements: merkt, wenn an derselben Stelle inzwischen etwas anderes sitzt.</summary>
        static string Fp(ControlType ct, string autoId, string name)
        {
            string kern = string.IsNullOrEmpty(autoId) ? (name ?? "") : autoId;
            if (kern.Length > 60) kern = kern.Substring(0, 60);
            string s = (ct == null ? 0 : ct.Id) + "|" + kern;
            return Pruefzeichen(s);
        }

        static string Pruefzeichen(string s)
        {
            ulong h = 14695981039346656037;
            foreach (char c in s) { h ^= c; h *= 1099511628211; }
            return h.ToString("x");
        }

        static string Zeichen(Elem e) { return e.F ?? (e.F = Fp(e.Ct, e.AutoId, e.Name)); }

        // Woran ein Element wiedererkannt wird: an seinem Prüfzeichen (Art und Name), an der Kennung, die ihm das Programm gibt (RuntimeId),
        // und an seiner Umgebung. Die Kennung allein genügt nicht: Lange Listen verwenden ihre Zeilen wieder, dann steht im selben Knopf „Löschen“
        // plötzlich eine andere Rechnung daneben. Die Umgebung allein genügt nicht, wenn zwei Zeilen gleich aussehen.

        const int ZeileHoechstens = 80;      // so viele Namen darf eine Zeile haben; was größer ist, ist keine Zeile, sondern ein Bereich

        static bool IstZeile(ControlType ct) { return ct == ControlType.ListItem || ct == ControlType.DataItem; }

        /// <summary>Die Elemente vom Start bis zum Ziel. null, wenn es den Weg nicht gibt.</summary>
        static Elem[] Kette(Elem start, int[] weg)
        {
            var k = new Elem[weg.Length + 1];
            k[0] = start;
            for (int i = 0; i < weg.Length; i++)
            {
                if (weg[i] >= k[i].Kinder.Length) return null;
                k[i + 1] = k[i].Kinder[weg[i]];
            }
            return k;
        }

        /// <summary>Alle Namen eines Teilbaums der Reihe nach, höchstens so viele, wie frei angibt.</summary>
        static void Namen(Elem e, List<string> aus, int hoechstens)
        {
            if (aus.Count >= hoechstens) return;
            if (e.Name.Length > 0) aus.Add(e.Name);
            foreach (var k in e.Kinder) { if (aus.Count >= hoechstens) return; Namen(k, aus, hoechstens); }
        }

        static bool PasstAlsZeile(Elem e)
        {
            var l = new List<string>();
            Namen(e, l, ZeileHoechstens + 1);
            return l.Count <= ZeileHoechstens;
        }

        static bool Hat(Elem e, string fp)
        {
            if (Zeichen(e) == fp) return true;
            foreach (var k in e.Kinder) if (Hat(k, fp)) return true;
            return false;
        }

        /// <summary>
        /// Prüfzeichen der Umgebung. kette = die Eltern von oben nach unten und zuletzt das Element selbst, stelle = sein Platz unter den Geschwistern.
        /// hoehe = so viele Ebenen darüber liegt die Zeile; nachbarn = auch die Geschwister davor und danach, jeweils bis zum nächsten gleichen Element.
        /// </summary>
        static string Merkmal(Elem[] kette, int stelle, string fp, int hoehe, bool nachbarn)
        {
            int n = kette.Length - 1;
            var sb = new StringBuilder();
            if (nachbarn && n > 0)
            {
                var g = kette[n - 1].Kinder;
                for (int schritt = -1; schritt <= 1; schritt += 2)
                {
                    var l = new List<string>();
                    for (int i = stelle + schritt; i >= 0 && i < g.Length && l.Count < 8 && !Hat(g[i], fp); i += schritt) Namen(g[i], l, 8);
                    foreach (var s in l) sb.Append(s).Append('\n');
                    sb.Append('\r');
                }
            }
            if (hoehe > n) sb.Append("zu flach");
            else if (hoehe > 0) sb.Append(ZeilenText(kette[n - hoehe]));
            return Pruefzeichen(sb.ToString());
        }

        static string ZeilenText(Elem zeile)
        {
            var l = new List<string>();
            Namen(zeile, l, 200);
            return string.Concat(l.Select(s => s + "\n"));
        }

        static bool HatText(Elem e)
        {
            return (e.Ct == ControlType.Text && e.Name.Length > 0) || e.Kinder.Any(HatText);
        }

        static int[] NamenZahlen(Elem zeile)
        {
            var l = new List<string>();
            Namen(zeile, l, 200);
            return l.Select(s => { uint h = 2166136261; foreach (char c in s) { h ^= c; h *= 16777619; } return unchecked((int)h); }).Distinct().ToArray();
        }

        static string IdText(int[] id) { return id == null || id.Length == 0 ? "" : string.Join(".", id); }

        static string IdVon(AutomationElement e)
        {
            try { return IdText(e.GetRuntimeId()); }
            catch (ElementNotAvailableException) { throw; }
            catch { return ""; }
        }

        class Fund
        {
            public int[] Pfad;
            public string Um, Id;
            public Elem[] Kette;
            public AutomationElement E;
            public AutomationElement Vater;
            public IntPtr Teilfenster;               // das innerste Fenster, in dem das Element steckt (Null = nur das Hauptfenster)
        }

        static void SucheFp(Elem e, List<int> pfad, List<Elem> kette, Refs.Eintrag r, List<Fund> funde)
        {
            kette.Add(e);
            if (Zeichen(e) == r.Fp && pfad.Count > 0)
            {
                var k = kette.ToArray();
                funde.Add(new Fund { Pfad = pfad.ToArray(), Kette = k, Id = IdText(e.Id), Um = Merkmal(k, pfad[pfad.Count - 1], r.Fp, r.Hoehe, r.Nachbarn) });
            }
            for (int i = 0; i < e.Kinder.Length; i++)
            {
                pfad.Add(i);
                SucheFp(e.Kinder[i], pfad, kette, r, funde);
                pfad.RemoveAt(pfad.Count - 1);
            }
            kette.RemoveAt(kette.Count - 1);
        }

        static void SammleStellen(Elem e, List<int> pfad, HashSet<string> gesucht, Dictionary<string, List<int[]>> stellen)
        {
            string f = Zeichen(e);
            if (gesucht.Contains(f))
            {
                List<int[]> l;
                if (!stellen.TryGetValue(f, out l)) stellen[f] = l = new List<int[]>();
                l.Add(pfad.ToArray());
            }
            for (int i = 0; i < e.Kinder.Length; i++)
            {
                pfad.Add(i);
                SammleStellen(e.Kinder[i], pfad, gesucht, stellen);
                pfad.RemoveAt(pfad.Count - 1);
            }
        }

        static int Gemeinsam(int[] a, int[] b)
        {
            int i = 0;
            while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
            return i;
        }

        /// <summary>Merkt sich zu jeder neuen Nummer, woran das Element später wiederzuerkennen ist. unter = Nummer, ab der gelesen wurde (0 = ganzes Fenster), vater = das Element darüber.</summary>
        static void Merke(Elem baum, List<int> nummern, int unter, AutomationElement vater = null)
        {
            if (nummern.Count == 0) return;
            var u = unter > 0 ? Refs.Hole(unter) : null;
            int vorn = u == null ? 0 : u.Pfad.Length;
            var stellen = new Dictionary<string, List<int[]>>();
            SammleStellen(baum, new List<int>(), new HashSet<string>(nummern.Select(n => Refs.Hole(n).Fp)), stellen);
            var zaehler = new Dictionary<string, Dictionary<string, int>>();
            // Nur die Knopfspalte einer Zeile gelesen („Bearbeiten“, „Löschen“)? Wovon die Zeile handelt, steht dann daneben, also eine Ebene höher.
            string daneben = null;
            if (u != null && u.Fest && u.Nachbarn && !HatText(baum) && vater != null)
            {
                try
                {
                    var v = MitZeit(() => Baue(vater, LeseAnfrage(), EbeneAnfrage(), 0, new int[1]), 5000, "Zeile lesen");
                    if (PasstAlsZeile(v)) daneben = Pruefzeichen(ZeilenText(v));
                }
                catch { }
            }
            foreach (int nr in nummern)
            {
                var r = Refs.Hole(nr);
                int[] weg = r.Pfad.Skip(vorn).ToArray();
                int l = weg.Length;
                var kette = Kette(baum, weg);
                List<int[]> alle;
                if (kette == null || !stellen.TryGetValue(r.Fp, out alle)) continue;
                r.Id = IdText(kette[l].Id);
                r.Teil = u != null;
                if (l == 0)
                {
                    // Der Anfang des Teilbaums ist das Element von unter selbst: Von ihm ist schon alles bekannt.
                    if (u != null) { r.Um = u.Um; r.Hoehe = u.Hoehe; r.Nachbarn = u.Nachbarn; r.Gleiche = u.Gleiche; r.Doppelt = u.Doppelt; r.Fest = u.Fest; r.Teil = u.Teil; r.Namen = u.Namen; }
                    continue;
                }
                r.Gleiche = alle.Count;
                bool mehrere = alle.Count > 1;
                int einzeln = 0;                     // ab dieser Tiefe umschließt ein Elternteil nur noch dieses eine der gleichen Elemente
                foreach (var a in alle)
                {
                    int g = Gemeinsam(a, weg);
                    if (g < l || a.Length != l) einzeln = Math.Max(einzeln, g + 1);
                }
                int zeile = -1;
                for (int t = u != null ? 0 : 1; t < l && zeile < 0; t++) if (IstZeile(kette[t].Ct) && PasstAlsZeile(kette[t])) zeile = t;
                r.Fest = mehrere || zeile >= 0;
                if (zeile < 0 && u != null && u.Fest && u.Hoehe > 0 && !u.Nachbarn)
                {
                    // Gelesen wurde ein Stück innerhalb einer Zeile: Dann gehört auch dieses Element zu ihr.
                    r.Um = u.Um; r.Hoehe = l + u.Hoehe; r.Nachbarn = false; r.Doppelt = mehrere; r.Fest = true;
                    continue;
                }
                if (zeile < 0 && daneben != null)
                {
                    r.Um = daneben; r.Hoehe = l + 1; r.Nachbarn = false; r.Doppelt = mehrere; r.Fest = true;
                    continue;
                }
                if (r.Fest && !mehrere && u == null) r.Namen = NamenZahlen(kette[zeile]);
                if (zeile < 0)
                    for (int t = Math.Max(einzeln, u != null ? 0 : 1); t < l && zeile < 0; t++) if (PasstAlsZeile(kette[t])) zeile = t;
                r.Hoehe = zeile >= 0 ? l - zeile : 0;
                r.Nachbarn = zeile < 0 || zeile < einzeln;
                r.Um = Merkmal(kette, weg[l - 1], r.Fp, r.Hoehe, r.Nachbarn);
                if (!mehrere) continue;
                string art = r.Fp + "|" + r.Hoehe + "|" + r.Nachbarn;
                Dictionary<string, int> z;
                if (!zaehler.TryGetValue(art, out z))
                {
                    zaehler[art] = z = new Dictionary<string, int>();
                    foreach (var a in alle)
                    {
                        if (a.Length == 0) continue;
                        string m = Merkmal(Kette(baum, a), a[a.Length - 1], r.Fp, r.Hoehe, r.Nachbarn);
                        int n;
                        z.TryGetValue(m, out n);
                        z[m] = n + 1;
                    }
                }
                int gleich;
                r.Doppelt = z.TryGetValue(r.Um, out gleich) && gleich > 1;
            }
        }

        static CacheRequest LeseAnfrage()
        {
            var cr = new CacheRequest();
            cr.TreeScope = TreeScope.Subtree;
            cr.AutomationElementMode = AutomationElementMode.None;
            cr.TreeFilter = Automation.ControlViewCondition;
            cr.Add(AutomationElement.NameProperty);
            cr.Add(AutomationElement.ControlTypeProperty);
            cr.Add(AutomationElement.AutomationIdProperty);
            cr.Add(AutomationElement.IsEnabledProperty);
            cr.Add(AutomationElement.IsOffscreenProperty);
            cr.Add(AutomationElement.IsPasswordProperty);
            cr.Add(AutomationElement.LocalizedControlTypeProperty);
            cr.Add(AutomationElement.HasKeyboardFocusProperty);
            cr.Add(AutomationElement.HeadingLevelProperty);
            cr.Add(AutomationElement.BoundingRectangleProperty);      // für die Beschriftung namenloser Felder
            cr.Add(ValuePattern.ValueProperty);
            cr.Add(TogglePattern.ToggleStateProperty);
            cr.Add(SelectionItemPattern.IsSelectedProperty);
            cr.Add(ExpandCollapsePattern.ExpandCollapseStateProperty);
            cr.Add(RangeValuePattern.ValueProperty);
            cr.Add(RangeValuePattern.MinimumProperty);
            cr.Add(RangeValuePattern.MaximumProperty);
            return cr;
        }

        static CacheRequest KinderAnfrage()
        {
            var cr = new CacheRequest();
            cr.TreeScope = TreeScope.Element | TreeScope.Children;
            cr.AutomationElementMode = AutomationElementMode.Full;
            cr.TreeFilter = Automation.ControlViewCondition;
            cr.Add(AutomationElement.ControlTypeProperty);
            cr.Add(AutomationElement.NativeWindowHandleProperty);
            return cr;
        }

        // ---------------------------------------------------------------- Nummer -> Element

        static string Veraltet(int nr)
        {
            return "Die Nummer " + nr + " passt nicht mehr, das Fenster hat sich verändert. Bitte neu lesen.";
        }

        /// <summary>Sucht das Element zu einer Nummer wieder auf (über den gemerkten Weg) und prüft, ob es noch dasselbe ist.</summary>
        public static AutomationElement Loese(int nr, out IntPtr hwnd)
        {
            AutomationElement vater;
            return Loese(nr, out hwnd, out vater);
        }

        /// <param name="geduldMs">Mehr als 0 = es wird nur gelesen: So lange darf das Programm beschäftigt sein. Sonst gilt die kurze Frist für Schritte.</param>
        static AutomationElement Loese(int nr, out IntPtr hwnd, out AutomationElement vater, int geduldMs = 0)
        {
            if (nr <= 0) throw new Exception("Es fehlt die Angabe nr (Nummer aus der Ausgabe von lesen).");
            var r = Refs.Hole(nr);
            var h = (IntPtr)r.Hwnd;
            hwnd = h;
            if (!Win.IsWindow(h)) throw new Exception("Das Fenster zu Nummer " + nr + " gibt es nicht mehr.");
            Sperre.Pruefe(h);
            Program.Ziel = h;
            if (geduldMs > 0) Win.Wach(h, (uint)geduldMs, true); else Win.Wach(h);
            var f = MitZeit(() => Finden(h, nr, r), 9000, "Element suchen");
            // Im Fenster kann ein Teil eines anderen Programms stecken: Auch für den gilt die Sperrliste.
            if (f.Teilfenster != IntPtr.Zero && f.Teilfenster != h) Sperre.Pruefe(f.Teilfenster);
            // Erst hier merken, nicht im Hintergrund-Ablauf: Der kann nach einer Zeitüberschreitung noch weiterlaufen.
            if (f.Pfad != null)
            {
                r.Pfad = f.Pfad;
                r.Um = f.Um;
                r.Id = f.Id;
                if (r.Namen != null) r.Namen = NamenZahlen(f.Kette[f.Kette.Length - 1 - r.Hoehe]);
            }
            vater = f.Vater;
            return f.E;
        }

        /// <summary>
        /// Der schnelle Weg: Am alten Platz steht noch dasselbe Element (gleiche Kennung) und, wo es darauf ankommt, in derselben Zeile.
        /// Dafür wird nur der Weg dorthin und diese eine Zeile gelesen. Erst wenn das nicht passt, kommt das ganze Fenster dran.
        /// Genommen wird nur, was nachweislich dasselbe ist, nie ein bloß gleich aussehender Nachbar. Pfad = null: Es hat sich nichts geändert.
        /// </summary>
        static Fund Finden(IntPtr h, int nr, Refs.Eintrag r)
        {
            var wurzel = AutomationElement.FromHandle(h);
            if (r.Pfad.Length == 0) return new Fund { E = wurzel };      // das Fenster selbst, auch wenn sein Titel inzwischen anders lautet
            var weg = new List<AutomationElement>();
            var da = Gehe(wurzel, r.Pfad, r.Fp, weg);
            if (da != null && r.Id.Length > 0 && IdVon(da) == r.Id && ((!r.Fest && !r.Teil) || UmStimmt(weg, r))) return new Fund { E = da, Vater = weg[weg.Count - 2], Teilfenster = Teilfenster(weg) };

            var baum = Baue(wurzel, LeseAnfrage(), EbeneAnfrage(), 0, new int[1]);
            var funde = new List<Fund>();
            SucheFp(baum, new List<int>(), new List<Elem>(), r, funde);
            var f = Waehle(funde, r);
            if (f == null) throw new Exception(Veraltet(nr));
            weg.Clear();
            f.E = Gehe(wurzel, f.Pfad, r.Fp, weg);
            if (f.E == null || (f.Id.Length > 0 && IdVon(f.E) != f.Id)) throw new Exception(Veraltet(nr));      // hat sich zwischen Lesen und Hingehen noch einmal verschoben
            f.Teilfenster = Teilfenster(weg);
            f.Vater = weg[weg.Count - 2];
            return f;
        }

        static IntPtr Teilfenster(List<AutomationElement> weg)
        {
            for (int i = weg.Count - 1; i > 0; i--)
            {
                int t = weg[i].Cached.NativeWindowHandle;
                if (t != 0) return (IntPtr)t;
            }
            return IntPtr.Zero;
        }

        /// <summary>Welcher der gleich beschrifteten Funde ist das gemeinte Element? null, wenn es sich nicht sicher sagen lässt.</summary>
        static Fund Waehle(List<Fund> funde, Refs.Eintrag r)
        {
            if (r.Id.Length > 0)
            {
                var selbe = funde.Where(x => x.Id == r.Id).ToList();
                if (selbe.Count == 1)
                {
                    var s = selbe[0];
                    if (s.Um == r.Um || (!r.Fest && (!r.Teil || funde.Count == 1))) return s;
                    // Das einzige seiner Art, und in seiner Zeile ist nur etwas dazugekommen oder weggefallen (Untermenü auf oder zu):
                    // dieselbe Zeile. Steht dort dagegen anderer Text, wurde sie für etwas anderes wiederverwendet.
                    if (r.Namen != null && funde.Count == 1 && s.Kette.Length > r.Hoehe)
                    {
                        var jetzt = NamenZahlen(s.Kette[s.Kette.Length - 1 - r.Hoehe]);
                        if (r.Namen.All(jetzt.Contains) || jetzt.All(r.Namen.Contains)) return s;
                    }
                }
            }
            // Neu aufgebaut (Kennung weg) oder in einer anderen Zeile gelandet: Dann zählt die Umgebung, und die muss eindeutig sein.
            var gleich = funde.Where(x => x.Um == r.Um).ToList();
            if (gleich.Count == 1 && !r.Doppelt && (!r.Teil || r.Hoehe > 0 || funde.Count == 1)) return gleich[0];
            // Feste Kennung des Programmierers (AutomationId), beim Lesen wie jetzt nur einmal vorhanden.
            if (funde.Count == 1 && !r.Fest && funde[0].Kette[funde[0].Kette.Length - 1].AutoId.Length > 0) return funde[0];
            // Programme ohne Kennungen: Ist nichts dazugekommen und nichts verschwunden, gilt der alte Platz.
            if (r.Id.Length == 0 && !r.Teil && funde.Count == r.Gleiche) return (r.Fest ? gleich : funde).FirstOrDefault(x => x.Pfad.SequenceEqual(r.Pfad));
            return null;
        }

        /// <summary>Steht das Element noch in derselben Umgebung wie beim Lesen? Liest nur die Zeile, nicht das Fenster.</summary>
        static bool UmStimmt(List<AutomationElement> weg, Refs.Eintrag r)
        {
            int hoch = Math.Max(r.Hoehe, r.Nachbarn ? 1 : 0);
            if (hoch == 0 || hoch >= weg.Count) return false;
            try
            {
                var rest = r.Pfad.Skip(r.Pfad.Length - hoch).ToArray();
                var kette = Kette(Baue(weg[weg.Count - 1 - hoch], LeseAnfrage(), EbeneAnfrage(), 0, new int[1]), rest);
                return kette != null && Zeichen(kette[hoch]) == r.Fp && IdText(kette[hoch].Id) == r.Id && Merkmal(kette, rest[hoch - 1], r.Fp, r.Hoehe, r.Nachbarn) == r.Um;
            }
            catch { return false; }      // dann entscheidet der Blick auf das ganze Fenster
        }

        /// <summary>Geht den gemerkten Weg und sammelt die Stationen (das Fenster zuerst). null, wenn dort nichts oder etwas anderes steht.</summary>
        static AutomationElement Gehe(AutomationElement e, int[] pfad, string fp, List<AutomationElement> weg)
        {
            var cr = KinderAnfrage();
            weg.Add(e);
            try
            {
                foreach (int i in pfad)
                {
                    var k = e.GetUpdatedCache(cr).CachedChildren;
                    if (i >= k.Count) return null;
                    e = k[i];
                    weg.Add(e);
                }
                var c = e.Current;
                return Fp(c.ControlType, c.AutomationId ?? "", (c.Name ?? "").Trim()) == fp ? e : null;
            }
            catch (ElementNotAvailableException) { return null; }      // unterwegs verschwunden: Dann hilft nur der Blick auf das ganze Fenster
        }

        // ---------------------------------------------------------------- Lesen

        class Gang
        {
            public StringBuilder Sb = new StringBuilder();
            public int Zeilen, Mehr, Anzahl, Treffer;
            public IntPtr Hwnd;
            public string Filter, Typ;
            public bool Alles, NurZaehlen;
            public int Max;
            public List<int> Neue = new List<int>();

            /// <summary>Lange Seite: nur Überschriften und Bedienbares zeigen, Fließtext nur zählen.</summary>
            public bool Uebersicht;
            public int Weggelassen;
        }

        /// <summary>Ein Element eines Fensters, fertig ausgelesen.</summary>
        class Elem
        {
            public ControlType Ct;
            public string Name = "", AutoId = "", Wert;
            public bool An = true, Verdeckt, Passwort, Fokus, Ueberschrift;
            public bool Kopf;                       // Kopfzelle einer Tabelle (Spalten- oder Zeilenkopf)
            public object Schalter, Gewaehlt, Klappe;
            public object Stand, Von, Bis;          // Schieberegler und andere Zahlen-Regler
            public Elem[] Kinder = Keine;
            public int[] Id;                        // RuntimeId
            public System.Windows.Rect Ort = System.Windows.Rect.Empty;
            public string Schild;                   // bei namenlosen Feldern: der Text daneben oder darüber
            public bool Stumm;                      // antwortete beim Lesen nicht: Was darin steckt, fehlt
            public string F;                        // Prüfzeichen, erst bei Bedarf berechnet
            public static readonly Elem[] Keine = new Elem[0];
        }

        /// <summary>
        /// Eine einzelne Angabe zu einem Element, null wenn das Programm sie verweigert. Manche gewöhnlichen Windows-Fenster melden für ein einzelnes
        /// Element statt eines Wertes einen Fehler. Daran darf nicht das Lesen des ganzen Fensters scheitern.
        /// </summary>
        static object Angabe(AutomationElement e, AutomationProperty was)
        {
            try { return e.GetCachedPropertyValue(was, true); } catch (InvalidOperationException) { return null; }
        }

        static Elem AusCache(AutomationElement e, bool mitKindern)
        {
            var c = e.Cached;
            var k = new Elem();
            try { k.Ct = c.ControlType ?? ControlType.Custom; } catch (InvalidOperationException) { k.Ct = ControlType.Custom; }
            try { k.Name = (c.Name ?? "").Trim(); } catch (InvalidOperationException) { k.Name = ""; }
            try { k.AutoId = c.AutomationId ?? ""; } catch (InvalidOperationException) { k.AutoId = ""; }
            try { k.Verdeckt = c.IsOffscreen; } catch { }
            // Im Zweifel geschützt: Lässt sich nicht feststellen, ob es ein Passwortfeld ist, wird der Inhalt nicht gelesen.
            try { k.Passwort = c.IsPassword; } catch { k.Passwort = true; }
            try { k.An = c.IsEnabled; } catch { }
            try
            {
                string art = c.LocalizedControlType ?? "";
                // „Spaltenüberschrift“ ist der Kopf einer Tabelle, keine Überschrift im Text.
                k.Kopf = k.Ct == ControlType.HeaderItem || Enthaelt(art, "header") || Enthaelt(art, "spalten") || Enthaelt(art, "zeilenüberschrift") || Enthaelt(art, "zeilenkopf");
                k.Ueberschrift = !k.Kopf && (Enthaelt(art, "heading") || Enthaelt(art, "berschrift"));
            }
            catch { }
            // Der Name der Art hängt von der Anzeigesprache ab, die Überschriften-Ebene nicht.
            try { object ebene = e.GetCachedPropertyValue(AutomationElement.HeadingLevelProperty, true); if (ebene is Enum && Convert.ToInt32(ebene) > 0) k.Ueberschrift = true; } catch { }
            try { k.Id = e.GetCachedPropertyValue(AutomationElement.RuntimeIdProperty, true) as int[]; } catch { }
            try { k.Fokus = c.HasKeyboardFocus; } catch { }
            try { k.Ort = c.BoundingRectangle; } catch { }
            object v = Angabe(e, ValuePattern.ValueProperty);
            if (v is string && !k.Passwort) k.Wert = (string)v;
            k.Schalter = Angabe(e, TogglePattern.ToggleStateProperty);
            k.Gewaehlt = Angabe(e, SelectionItemPattern.IsSelectedProperty);
            k.Klappe = Angabe(e, ExpandCollapsePattern.ExpandCollapseStateProperty);
            k.Stand = Angabe(e, RangeValuePattern.ValueProperty);
            k.Von = Angabe(e, RangeValuePattern.MinimumProperty);
            k.Bis = Angabe(e, RangeValuePattern.MaximumProperty);
            if (mitKindern)
            {
                var ch = e.CachedChildren;
                if (ch.Count > 0)
                {
                    k.Kinder = new Elem[ch.Count];
                    for (int i = 0; i < ch.Count; i++) k.Kinder[i] = AusCache(ch[i], true);
                }
            }
            return k;
        }

        static CacheRequest EbeneAnfrage()
        {
            var cr = LeseAnfrage();
            cr.TreeScope = TreeScope.Element | TreeScope.Children;
            cr.AutomationElementMode = AutomationElementMode.Full;
            return cr;
        }

        /// <summary>
        /// Liest einen Teilbaum. Normal in einem Rutsch. Manche Programme (z. B. Fenster mit eingebettetem Browser)
        /// bringen das Sammel-Lesen zum Stolpern – dann geht es an dieser Stelle Ebene für Ebene weiter.
        /// </summary>
        static Elem Baue(AutomationElement start, CacheRequest ganz, CacheRequest ebene, int tiefe, int[] umwege)
        {
            try { return AusCache(start.GetUpdatedCache(ganz), true); }
            catch (ElementNotAvailableException) { throw; }
            catch (Exception)
            {
                if (tiefe > 60 || ++umwege[0] > 400) throw;
            }
            var eb = start.GetUpdatedCache(ebene);
            var k = AusCache(eb, false);
            var ch = eb.CachedChildren;
            if (ch.Count > 0)
            {
                k.Kinder = new Elem[ch.Count];
                for (int i = 0; i < ch.Count; i++)
                {
                    try { k.Kinder[i] = Baue(ch[i], ganz, ebene, tiefe + 1, umwege); }
                    catch { k.Kinder[i] = AusCache(ch[i], false); }
                }
            }
            return k;
        }

        static bool LeeresDokument(Elem e)
        {
            if (e.Ct == ControlType.Document && e.Kinder.Length == 0) return true;
            for (int i = 0; i < e.Kinder.Length; i++) if (LeeresDokument(e.Kinder[i])) return true;
            return false;
        }

        /// <summary>Fenster, bei denen schon einmal auf eingebettete Seiten (Rahmen) gewartet wurde.</summary>
        static readonly HashSet<IntPtr> gewartet = new HashSet<IntPtr>();

        /// <summary>So lange hat das letzte Lesen eines Fensters gedauert (ohne Wartezeiten). Danach richtet sich, ob nach einem Schritt verglichen wird.</summary>
        static long bauMs;

        static Elem BaueGemessen(AutomationElement start, CacheRequest ganz, CacheRequest ebene, int zeitMs)
        {
            var uhr = System.Diagnostics.Stopwatch.StartNew();
            var baum = MitZeit(() => Baue(start, ganz, ebene, 0, new int[1]), zeitMs, "Fenster lesen");
            Beschrifte(baum);
            bauMs = uhr.ElapsedMilliseconds;
            return baum;
        }

        /// <param name="geduld">So oft wird je 0,35 s gewartet, falls eine Webseite noch leer ist.</param>
        static Elem HoleBaum(IntPtr hwnd, int unter, List<int> basis, int zeitMs, int geduld, out IntPtr fenster, out AutomationElement vater)
        {
            int offen;
            return HoleBaum(hwnd, unter, basis, zeitMs, geduld, out fenster, out vater, false, out offen);
        }

        /// <param name="teilweise">Wird das Fenster nicht rechtzeitig fertig, kommt das, was sich lesen ließ. offen = so viele Teile fehlen (0 = alles da).</param>
        static Elem HoleBaum(IntPtr hwnd, int unter, List<int> basis, int zeitMs, int geduld, out IntPtr fenster, out AutomationElement vater, bool teilweise, out int offen)
        {
            offen = 0;
            vater = null;
            AutomationElement start;
            fenster = hwnd;
            var gewartetMs = System.Diagnostics.Stopwatch.StartNew();
            if (unter > 0)
            {
                start = Loese(unter, out fenster, out vater, Math.Max(2000, zeitMs));
                basis.AddRange(Refs.Hole(unter).Pfad);
            }
            else
            {
                var h = hwnd;
                Win.Wach(h, (uint)Math.Max(2000, zeitMs), true);      // beim Start oder einer großen Datei ist ein Programm auch einmal länger beschäftigt
                start = MitZeit(() => AutomationElement.FromHandle(h), 5000, "Fenster öffnen");
            }
            if (gewartetMs.ElapsedMilliseconds > 500) zeitMs = (int)Math.Max(1500, zeitMs - gewartetMs.ElapsedMilliseconds);      // die Frist gilt für beides zusammen
            var ganz = LeseAnfrage();
            var ebene = EbeneAnfrage();
            Elem baum = null;
            // Hängt ein eingebettetes Teil, käme der ganze Baum nie zustande: gleich einzeln lesen, statt erst die volle Zeit abzuwarten.
            if (teilweise && unter <= 0 && !StummEgal(hwnd) && HatStummeTeile(hwnd))
            {
                // Manches Teil antwortet nie und stört trotzdem nicht. Das zeigt nur der Versuch, einmal je Fenster und mit kurzer Frist.
                if (StummUnbekannt(hwnd))
                    try { baum = BaueGemessen(start, ganz, ebene, Math.Min(zeitMs, 3000)); MerkeStumm(hwnd, true); }
                    catch (TimeoutException) { Program.StoppPruefen(); MerkeStumm(hwnd, false); }
                if (baum == null)
                {
                    baum = BaueTeilweise(start, ebene, out offen);
                    if (baum != null && offen > 0) { Beschrifte(baum); return baum; }
                    offen = 0;      // es antwortet wieder: ganz gewöhnlich lesen
                    baum = null;
                }
            }
            try { if (baum == null) baum = BaueGemessen(start, ganz, ebene, zeitMs); }
            catch (TimeoutException) when (teilweise)
            {
                Program.StoppPruefen();
                if (unter <= 0) MerkeStumm(hwnd, null);      // vielleicht hängt jetzt doch ein Teil: beim nächsten Mal wieder nachfragen
                baum = BaueTeilweise(start, ebene, out offen);
                if (baum == null) throw;
                offen = Math.Max(1, offen);
                Beschrifte(baum);
                return baum;      // kein ganzes Bild des Fensters: Daran wird später nichts verglichen
            }
            // Browser bauen die lesbare Fassung einer Seite erst beim ersten Zugriff auf. Ist die Seite noch leer, kurz warten und neu lesen,
            // sonst sieht die KI nur die Leisten des Browsers und hält die Seite für unlesbar. Gilt auch für eingebettete Browser (WebView2).
            bool? leer = SeiteLeer(baum);
            if (leer == true && !Win.IsIconic(fenster) && Win.HatBrowser(fenster))
                for (int i = 0; i < geduld && leer == true; i++)
                {
                    Thread.Sleep(350);
                    baum = BaueGemessen(start, ganz, ebene, zeitMs);
                    leer = SeiteLeer(baum);
                }
            else if (leer == false && Win.IstChromium(fenster) && !gewartet.Contains(fenster))
            {
                // Rahmen in der Seite kommen nach. Nur beim ersten Mal warten: Leere Werbe-Rahmen bleiben für immer leer.
                gewartet.Add(fenster);
                if (LeeresDokument(baum))
                {
                    Thread.Sleep(1000);
                    baum = BaueGemessen(start, ganz, ebene, zeitMs);
                }
            }
            if (unter <= 0) MerkeAbdruck(fenster, baum);
            return baum;
        }

        /// <summary>Fensterinhalt als Textliste. Jede Zeile: Nummer, Art, "Name", Wert und Zustand.</summary>
        const int UebersichtAb = 120;

        public static string Lesen(IntPtr hwnd, int unter, string filter, string typ, bool alles, int max, int zeitMs, bool kurzBeiLangem = false)
        {
            var basis = new List<int>();
            IntPtr fenster;
            AutomationElement vater;
            int offen;
            var baum = HoleBaum(hwnd, unter, basis, zeitMs, 6, out fenster, out vater, true, out offen);
            // Ein ganz gelesenes Fenster ist das, was die KI kennt: Danach zählt nur noch, was sich ändert. Eine Suche zeigt nur einen Teil
            // und ersetzt den gemerkten Stand deshalb nicht.
            if (unter <= 0 && offen == 0) MerkeStand(fenster, baum, bauMs, !string.IsNullOrEmpty(filter) || !string.IsNullOrEmpty(typ));
            bool mini = Win.IsIconic(fenster);
            var g = new Gang { Hwnd = fenster, Filter = string.IsNullOrEmpty(filter) ? null : filter, Typ = string.IsNullOrEmpty(typ) ? null : typ, Alles = alles || mini, Max = max <= 0 ? 250 : max };
            if (kurzBeiLangem && unter <= 0 && g.Filter == null && g.Typ == null && !alles && SeiteLeer(baum) == false)
            {
                // Erst nur zählen, damit für die lange Fassung keine Nummern verbraucht werden.
                var probe = new Gang { Hwnd = fenster, Alles = mini, Max = int.MaxValue, NurZaehlen = true };
                Geh(baum, basis, 0, null, probe, true);
                if (probe.Treffer > UebersichtAb) g = new Gang { Hwnd = fenster, Alles = mini, Max = UebersichtAb, Uebersicht = true };
            }
            Geh(baum, basis, 0, null, g, true);
            Merke(baum, g.Neue, unter, vater);

            var f = Win.Info(fenster);
            var kopf = "Fenster 0x" + fenster.ToInt64().ToString("X") + " " + f.Prozess + " \"" + Kurz(f.Titel, 90) + "\"" + (mini ? " [minimiert]" : "") + (f.Vorn ? " [vorn]" : "");
            IntPtr dialog = unter > 0 ? IntPtr.Zero : OffenerDialog(fenster);
            if (dialog != IntPtr.Zero) kopf += "\nHinweis: Davor wartet der Dialog " + DialogName(dialog) + ". Bis er beantwortet ist, nimmt dieses Fenster nichts an.";
            if (offen > 0) kopf += "\nTeilantwort: Das Programm antwortet nicht vollständig. " + (offen == 1 ? "Ein Teil fehlt" : offen + " Teile fehlen") + " (unten mit [antwortet nicht]). Später noch einmal lesen oder mit unter=<Nummer> eingrenzen.";
            // Ein ganz verdeckter Browser zeichnet nicht: Dann fehlt die Seite, obwohl sie geladen ist. Gesagt wird es nur, wenn sie wirklich fehlt.
            if (unter <= 0 && !mini && SeiteLeer(baum) != false)
            {
                string zu = Verdeckung.Ungezeichnet(fenster);
                if (zu != null) kopf += "\n" + zu;
            }
            // Nur Rahmen, kein Inhalt (Zeichenfläche, selbst gemalte Oberfläche): Dann liest die Texterkennung das Bild des Fensters.
            if (unter <= 0 && g.Filter == null && g.Typ == null && offen == 0 && !mini && !Lesbares(baum))
            {
                string erkannt;
                try { erkannt = Texterkennung.Lesen(fenster, null, max); }
                catch (Exception x) { Program.StoppPruefen(); erkannt = x.Message + " Dann hilft nur ein Bild (bild)."; }
                return kopf + "\n" + g.Sb + "Das Fenster liefert keine lesbaren Elemente.\n" + erkannt;
            }
            if (g.Zeilen == 0)
                return kopf + "\n" + (g.Filter != null || g.Typ != null ? "Nichts gefunden." : "Das Fenster liefert keine lesbaren Elemente. Dann hilft nur ein Bild (bild).");
            string fuss = g.Mehr > 0 ? "… " + g.Mehr + " weitere Zeilen. Eingrenzen mit unter=<Nummer> oder suche=<Text>, oder max erhöhen.\n" : "";
            if (g.Uebersicht) fuss = "… Übersicht einer langen Seite: " + g.Weggelassen + " Textzeilen" + (g.Mehr > 0 ? " und " + g.Mehr + " weitere Bedienelemente" : "") + " weggelassen. Mit suche, typ oder unter=<Nummer> gezielt lesen; max=250 zeigt alles der Reihe nach, text am Document den reinen Seitentext.\n";
            return kopf + "\n" + g.Sb + fuss;
        }

        /// <summary>true = es gibt eine Webseite, aber noch ohne Inhalt; false = mit Inhalt; null = keine Webseite gefunden.</summary>
        static bool? SeiteLeer(Elem e)
        {
            if (e.Ct == ControlType.Document) return e.Kinder.Length == 0;
            bool? r = null;
            foreach (var k in e.Kinder)
            {
                var x = SeiteLeer(k);
                if (x == false) return false;
                if (x == true) r = true;
            }
            return r;
        }

        /// <summary>Zählt Treffer, ohne Nummern zu vergeben (für warten).</summary>
        public static int Zaehle(IntPtr hwnd, string filter, string typ, int zeitMs)
        {
            var basis = new List<int>();
            IntPtr fenster;
            var baum = HoleBaum(hwnd, 0, basis, zeitMs, 3, out fenster, out _);
            var g = new Gang { Hwnd = fenster, Filter = string.IsNullOrEmpty(filter) ? null : filter, Typ = string.IsNullOrEmpty(typ) ? null : typ, Alles = true, Max = int.MaxValue, NurZaehlen = true };
            Geh(baum, basis, 0, null, g, true);
            return g.Treffer;
        }

        /// <summary>Das Element mit dem Tastaturfokus in diesem Fenster. null, wenn keins oder nicht schnell genug gefunden.</summary>
        static AutomationElement FokusElement(IntPtr top, int zeitMs)
        {
            try
            {
                // Klassische Fenster: Windows weiß selbst, welches Teilfenster die Tastatur hat. Das ganze Fenster abzusuchen dauert dort am längsten
                // und bringt nichts Neues. Hat in diesem Fenster gar nichts den Fokus, gibt es auch keine Schreibmarke.
                bool bekannt;
                IntPtr teil = Win.FokusIn(top, out bekannt);
                bool web = Win.IstChromium(top) || (teil != IntPtr.Zero && Win.IstChromium(teil));
                if (bekannt && !web && teil == IntPtr.Zero) return null;
                return MitZeit(() =>
                {
                    var bed = new PropertyCondition(AutomationElement.HasKeyboardFocusProperty, true);
                    AutomationElement e;
                    if (bekannt && !web && teil != top)
                    {
                        e = AutomationElement.FromHandle(teil);
                        var art = e.Current.ControlType;
                        if (art == ControlType.Pane || art == ControlType.Window || art == ControlType.Document || art == ControlType.Custom)
                            e = e.FindFirst(TreeScope.Descendants, bed) ?? e;      // ein Rahmen, in dem das eigentliche Feld steckt
                    }
                    else e = AutomationElement.FromHandle(top).FindFirst(TreeScope.Descendants, bed);
                    return e;
                }, zeitMs, "Schreibmarke suchen");
            }
            catch { return null; }
        }

        /// <summary>Das Element mit dem Tastaturfokus in diesem Fenster, kurz beschrieben. null, wenn keins oder nicht schnell genug gefunden.</summary>
        public static string Marke(IntPtr top, int zeitMs)
        {
            var e = FokusElement(top, zeitMs);
            if (e == null) return null;
            try
            {
                return MitZeit(() =>
                {
                    var c = e.Current;
                    if (c.ControlType == ControlType.Document || c.ControlType == ControlType.Pane || c.ControlType == ControlType.Window) return null;
                    return TypName(c.ControlType) + " \"" + Kurz(c.Name, 60) + "\"" + (c.IsPassword ? " (Passwortfeld)" : "");
                }, zeitMs, "Schreibmarke lesen");
            }
            catch { return null; }
        }

        /// <summary>Gehört das in die Übersicht einer langen Seite? Überschriften, Felder, Knöpfe, Links – kein Fließtext.</summary>
        static bool InUebersicht(Elem e)
        {
            var t = e.Ct;
            if (e.Ueberschrift || e.Fokus) return e.Name.Length > 0;
            if (e.Gewaehlt is bool || e.Klappe is ExpandCollapseState) return true;      // wählbare Zeilen (Postfach, Tabelle) und alles zum Aufklappen
            if (t == ControlType.Hyperlink || t == ControlType.Button) return e.Name.Length > 0;
            return t == ControlType.Edit || t == ControlType.ComboBox || t == ControlType.CheckBox || t == ControlType.RadioButton || t == ControlType.Document ||
                   t == ControlType.TabItem || t == ControlType.MenuItem || t == ControlType.Slider || t == ControlType.Spinner || t == ControlType.Window;
        }

        /// <summary>Art, Name, Wert und Zustand eines Elements, so wie lesen sie zeigt (ohne Nummer und ohne die Lage im Bild).</summary>
        static void Beschreibe(StringBuilder sb, Elem e, string typ)
        {
            sb.Append(typ);
            if (e.Name.Length > 0) sb.Append(" \"").Append(Kurz(e.Name, 110)).Append('"');
            else if (e.AutoId.Length > 0) sb.Append(" #").Append(Kurz(e.AutoId, 40));
            if (e.Schild != null) sb.Append(" (bei \"").Append(Kurz(e.Schild, 60)).Append("\")");
            if (e.Ueberschrift) sb.Append(" (Überschrift)");
            if (e.Passwort) sb.Append(" =‹Passwort›");
            else if (e.Stand is double)
            {
                sb.Append(" =").Append(Zahl((double)e.Stand));
                if (e.Von is double && e.Bis is double) sb.Append(" (").Append(Zahl((double)e.Von)).Append(" bis ").Append(Zahl((double)e.Bis)).Append(')');
            }
            else if (!string.IsNullOrEmpty(e.Wert) && e.Wert != e.Name) sb.Append(" =\"").Append(Kurz(e.Wert, 110)).Append('"');

            if (!e.An) sb.Append(" [aus]");
            if (e.Schalter is ToggleState) sb.Append((ToggleState)e.Schalter == ToggleState.On ? " [x]" : (ToggleState)e.Schalter == ToggleState.Off ? " [ ]" : " [-]");
            if (e.Gewaehlt is bool && (bool)e.Gewaehlt) sb.Append(" [gewählt]");
            if (e.Klappe is ExpandCollapseState)
            {
                var es = (ExpandCollapseState)e.Klappe;
                if (es == ExpandCollapseState.Expanded) sb.Append(" [offen]");
                else if (es == ExpandCollapseState.Collapsed) sb.Append(" [zu]");
            }
        }

        static void Geh(Elem e, List<int> pfad, int tiefe, string elternName, Gang g, bool wurzel)
        {
            g.Anzahl++;
            ControlType ct = e.Ct;
            if (ct == ControlType.ScrollBar || ct == ControlType.Thumb) return;      // Rollbalken sind nur Lärm

            string typ = TypName(ct);
            string name = e.Name, autoId = e.AutoId, wert = e.Wert;
            bool verdeckt = e.Verdeckt;

            bool zeigen;
            bool sucht = g.Filter != null || g.Typ != null;
            if (sucht)
            {
                zeigen = (g.Filter == null || Enthaelt(name, g.Filter) || Enthaelt(wert, g.Filter) || Enthaelt(autoId, g.Filter) || Enthaelt(e.Schild, g.Filter))
                         && (g.Typ == null || Enthaelt(typ, g.Typ));
            }
            else
            {
                zeigen = wurzel || g.Alles || !verdeckt;
                if (zeigen && !wurzel)
                {
                    bool leer = name.Length == 0 && string.IsNullOrEmpty(wert);
                    if (leer && (ct == ControlType.Pane || ct == ControlType.Group || ct == ControlType.Custom || ct == ControlType.Separator ||
                                 ct == ControlType.Image || ct == ControlType.Text || ct == ControlType.ToolBar || ct == ControlType.TitleBar)) zeigen = false;
                    if (ct == ControlType.Text && name == elternName) zeigen = false;     // doppelte Beschriftung
                }
            }

            // Tabellen: Die Zeile sagt, wie groß sie ist. Große kommen hier nur als diese eine Zeile, ihr Inhalt über das Werkzeug tabelle.
            Raster raster = !sucht && !wurzel && (ct == ControlType.Table || ct == ControlType.DataGrid || ct == ControlType.List) ? AlsRaster(e) : null;

            // In der Übersicht einer langen Seite bleibt eine Tabelle als Zeile stehen: Ihr Text fällt dort weg, aber die KI soll wissen, dass es sie gibt.
            if (zeigen && g.Uebersicht && !wurzel && raster == null && !InUebersicht(e)) { zeigen = false; if (name.Length > 0) g.Weggelassen++; }
            bool zugeklappt = raster != null && zeigen && !g.Alles && raster.Gross;

            if (zeigen)
            {
                g.Treffer++;
                if (g.NurZaehlen) { }
                else if (g.Zeilen >= g.Max) g.Mehr++;
                else
                {
                    g.Zeilen++;
                    int nr = Refs.Neu(g.Hwnd, pfad, Zeichen(e));
                    g.Neue.Add(nr);
                    var sb = g.Sb;
                    if (!sucht) sb.Append(' ', Math.Min(tiefe, 14));
                    sb.Append(nr).Append(' ');
                    Beschreibe(sb, e, typ);
                    if (raster != null)
                    {
                        sb.Append(" [Tabelle: ").Append(raster.Zeilen.Count).Append(raster.Zeilen.Count == 1 ? " Zeile, " : " Zeilen, ").Append(raster.Spalten).Append(raster.Spalten == 1 ? " Spalte" : " Spalten");
                        if (zugeklappt || g.Uebersicht) sb.Append("; Inhalt mit tabelle nr=").Append(nr);
                        sb.Append(']');
                    }
                    if (e.Stumm) sb.Append(" [antwortet nicht]");
                    if (e.Fokus) sb.Append(" [Fokus]");
                    if (verdeckt && !wurzel) sb.Append(" [verdeckt]");
                    sb.Append('\n');
                }
            }
            if (zugeklappt) return;

            string weiter = zeigen && name.Length > 0 ? name : elternName;
            int naechsteTiefe = zeigen && !sucht ? tiefe + 1 : tiefe;
            var kinder = e.Kinder;
            for (int i = 0; i < kinder.Length; i++)
            {
                pfad.Add(i);
                Geh(kinder[i], pfad, naechsteTiefe, weiter, g, false);
                pfad.RemoveAt(pfad.Count - 1);
            }
        }

        // ---------------------------------------------------------------- Element nach Namen finden

        class Kandidat
        {
            public int[] Pfad;
            public ControlType Ct;
            public string AutoId, Name;
            public int Punkte;
        }

        /// <summary>Sucht ein Element nach Name (und Art) und gibt seine Nummer zurück. Wartet bis zu warteMs, falls es noch nicht da ist.</summary>
        public static int FindeNr(IntPtr hwnd, string name, string typ, int warteMs)
        {
            if (string.IsNullOrEmpty(name)) throw new Exception("Es fehlt die Angabe name.");
            if (string.IsNullOrEmpty(typ)) typ = null;
            var ende = DateTime.UtcNow.AddMilliseconds(Math.Max(0, Math.Min(warteMs, 60000)));
            while (true)
            {
                Program.StoppPruefen();      // auch das Warten auf ein Element endet, sobald der Nutzer anhält oder die KI-Anwendung abbricht
                var basis = new List<int>();
                IntPtr fenster;
                Win.Wach(hwnd);      // gesucht wird für einen Schritt: Da gilt die kurze Frist
                var baum = HoleBaum(hwnd, 0, basis, 10000, 3, out fenster, out _);
                MerkeStand(fenster, baum, bauMs, true);      // der Stand vor dem Schritt, falls das Fenster noch nie gelesen wurde
                Kandidat best = null;
                Suche(baum, basis, name, typ, ref best);
                if (best != null)
                {
                    int gleiche = 0;
                    ZaehleGleiche(baum, best, ref gleiche);
                    if (gleiche > 1) Program.Notiz = "Achtung: " + gleiche + " Elemente heißen \"" + Kurz(best.Name, 40) + "\", genommen wurde das erste. Für ein bestimmtes die Nummer aus lesen nehmen.";
                    int nr = Refs.Neu(fenster, new List<int>(best.Pfad), Fp(best.Ct, best.AutoId, best.Name));
                    Merke(baum, new List<int> { nr }, 0);
                    return nr;
                }
                if (DateTime.UtcNow >= ende)
                {
                    OhneDialog(fenster);         // wartet das Fenster auf einen Dialog, ist das Gesuchte wahrscheinlich dort
                    var namen = new List<string>();
                    SammleNamen(baum, namen);
                    string da = Fehlerhilfe.Aehnlich(name, namen, 12);
                    throw new Exception("Kein Element mit dem Namen \"" + name + "\"" + (typ != null ? " und der Art " + typ : "") + " gefunden." + (da.Length > 0 ? " Zu sehen sind zum Beispiel: " + da + "." : ""));
                }
                Thread.Sleep(150);
            }
        }

        static void ZaehleGleiche(Elem e, Kandidat k, ref int n)
        {
            if (e.Ct == k.Ct && !e.Verdeckt && e.An && e.Name == k.Name && e.Name.Length > 0) n++;
            foreach (var x in e.Kinder) ZaehleGleiche(x, k, ref n);
        }

        /// <summary>Namen der bedienbaren, sichtbaren Elemente – für die Fehlermeldung, wenn der gesuchte Name nicht dabei ist.</summary>
        static void SammleNamen(Elem e, List<string> namen)
        {
            if (namen.Count > 400) return;
            if (e.Name.Length > 0 && !e.Verdeckt && e.Ct != ControlType.Text && e.Ct != ControlType.Image && e.Ct != ControlType.Window && e.Ct != ControlType.Pane && e.Ct != ControlType.Group) namen.Add(e.Name);
            else if (e.Schild != null) namen.Add(e.Schild);
            foreach (var k in e.Kinder) SammleNamen(k, namen);
        }

        static void Suche(Elem e, List<int> pfad, string name, string typ, ref Kandidat best)
        {
            ControlType ct = e.Ct;
            if (ct == ControlType.ScrollBar || ct == ControlType.Thumb) return;
            string n = e.Name, id = e.AutoId;
            int punkte = 0;
            if (typ == null || Enthaelt(TypName(ct), typ))
            {
                if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) punkte = 8;
                else if (string.Equals(id, name, StringComparison.OrdinalIgnoreCase)) punkte = 7;
                else if (n.StartsWith(name, StringComparison.OrdinalIgnoreCase)) punkte = 4;
                else if (Enthaelt(n, name)) punkte = 2;
                // Ein namenloses Feld heißt wie der Text daneben. „Vorname:“ meint dabei dasselbe wie „Vorname“. Es zählt vor diesem Text selbst.
                else if (e.Schild != null && string.Equals(e.Schild, name.Trim().TrimEnd(':', '*', ' '), StringComparison.OrdinalIgnoreCase)) punkte = 8;
                else if (e.Schild != null && Enthaelt(e.Schild, name)) punkte = 2;
            }
            if (punkte > 0)
            {
                if (e.An) punkte++;
                if (!e.Verdeckt) punkte++;
                if (ct != ControlType.Text && ct != ControlType.Image) punkte++;      // lieber das bedienbare Element als seine Beschriftung
                if (best == null || punkte > best.Punkte) best = new Kandidat { Pfad = pfad.ToArray(), Ct = ct, AutoId = id, Name = n, Punkte = punkte };
            }
            for (int i = 0; i < e.Kinder.Length; i++)
            {
                pfad.Add(i);
                Suche(e.Kinder[i], pfad, name, typ, ref best);
                pfad.RemoveAt(pfad.Count - 1);
            }
        }

        // ---------------------------------------------------------------- Bedienen

        static string Wer(AutomationElement.AutomationElementInformation c)
        {
            return TypName(c.ControlType) + " \"" + Kurz(c.Name, 60) + "\"";
        }

        /// <summary>Heikler Schritt (senden, löschen, kaufen …)? Dann entscheidet der Nutzer. Wirft, wenn er ablehnt oder nicht antwortet.</summary>
        static void FrageVorher(AutomationElement e, IntPtr hwnd, string art, AutomationElement.AutomationElementInformation c)
        {
            Vollbildregel.PruefeElement(e);
            if (!Rueckfrage.Heikel(c.Name, c.ControlType)) return;
            object p;
            if (c.ControlType == ControlType.MenuItem && e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out p))
                try { if (((ExpandCollapsePattern)p).Current.ExpandCollapseState != ExpandCollapseState.LeafNode) return; } catch { }      // „Senden an“ klappt nur ein Untermenü auf
            // Würde der Schritt gleich danach aufgeschoben, braucht der Nutzer gar nicht erst gefragt zu werden.
            if (!Win.IstChromium(hwnd) && !Win.IstChromium(NaechstesHandle(e, hwnd))) Win.Schutz(hwnd, Wer(c) + " zu drücken");
            string name = c.Name;
            if (!Rueckfrage.Frage(hwnd, art, name)) return;
            // Bis zur Antwort kann fast eine Minute vergangen sein. Erlaubt ist genau dieses Element, nicht das, was jetzt an seiner Stelle steht.
            string jetzt = null;
            bool an = false;
            try { var n = e.Current; jetzt = n.Name; an = n.IsEnabled; } catch { }
            if (jetzt != name) throw new Exception("Das Element gibt es nicht mehr, während der Rückfrage hat sich das Fenster geändert. Es wurde nichts ausgeführt.");
            if (!an) throw new Exception(TypName(c.ControlType) + " \"" + Kurz(name, 60) + "\" ist inzwischen deaktiviert.");
        }

        /// <summary>Das Element an diesem Punkt. null, wenn ein anderes Fenster darüberliegt oder es sich nicht klären lässt.</summary>
        static AutomationElement AmPunkt(IntPtr hwnd, POINT s)
        {
            IntPtr haupt = Win.GetAncestor(hwnd, 2);
            if (haupt == IntPtr.Zero) haupt = hwnd;
            try
            {
                return MitZeit(() =>
                {
                    var e = AutomationElement.FromPoint(new System.Windows.Point(s.X, s.Y));
                    return Win.GetAncestor(NaechstesHandle(e, IntPtr.Zero), 2) == haupt ? e : null;
                }, 2500, "Punkt ansehen");
            }
            catch { return null; }
        }

        /// <summary>Was an diesem Punkt des Fensters liegt, wenn es einen heiklen Schritt auslösen würde. null = nichts Heikles oder nicht zu klären.</summary>
        static string HeiklesAmPunkt(IntPtr hwnd, POINT s)
        {
            IntPtr haupt = Win.GetAncestor(hwnd, 2);
            if (haupt == IntPtr.Zero) haupt = hwnd;
            try
            {
                return MitZeit(() =>
                {
                    var w = TreeWalker.ControlViewWalker;
                    var e = AutomationElement.FromPoint(new System.Windows.Point(s.X, s.Y));
                    IntPtr da = Win.GetAncestor(NaechstesHandle(e, IntPtr.Zero), 2);
                    if (da == haupt)
                    {
                        // Der Punkt trifft oft nur den Text oder das Bild im Knopf: Der Knopf selbst liegt ein, zwei Stufen darüber.
                        for (int i = 0; i < 4 && e != null; i++, e = w.GetParent(e))
                            if (Rueckfrage.Heikel(e.Current.Name, e.Current.ControlType)) return e.Current.Name;
                        return null;
                    }
                    // Ein anderes Fenster liegt darüber. Geklickt wird trotzdem in dieses: also seine Knöpfe durchgehen.
                    var an = new CacheRequest { TreeScope = TreeScope.Element, AutomationElementMode = AutomationElementMode.None };
                    an.Add(AutomationElement.NameProperty); an.Add(AutomationElement.ControlTypeProperty); an.Add(AutomationElement.BoundingRectangleProperty);
                    using (an.Activate())
                        foreach (AutomationElement k in AutomationElement.FromHandle(haupt).FindAll(TreeScope.Descendants, new OrCondition(
                                     new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.SplitButton),
                                     new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Hyperlink))))
                            if (k.Cached.BoundingRectangle.Contains(s.X, s.Y) && Rueckfrage.Heikel(k.Cached.Name, k.Cached.ControlType)) return k.Cached.Name;
                    return null;
                }, 2500, "Punkt ansehen");
            }
            catch { return null; }
        }

        public static string Druecken(int nr, string aktion)
        {
            IntPtr hwnd;
            var e = Loese(nr, out hwnd);
            OhneDialog(hwnd);
            var c = e.Current;
            if (!c.IsEnabled) throw new Exception(Wer(c) + " ist deaktiviert.");
            string wer = Wer(c);
            aktion = (aktion ?? "").ToLowerInvariant();
            object p;

            // Klassische Menüleisten lassen sich auf dem versteckten Bildschirm nicht aufklappen (dort gibt es keinen Vordergrund).
            // Der Menüpunkt wird stattdessen direkt ausgelöst; bei einem Untermenü kommen dessen Einträge als Text zurück.
            if (Program.AmSchirm && c.ControlType == ControlType.MenuItem && !string.IsNullOrEmpty(c.Name) && aktion != "waehlen" && aktion != "wählen")
            {
                string direkt = Win.MenueDirekt(hwnd, c.Name);
                if (direkt != null) return direkt;
            }

            if (aktion == "waehlen" || aktion == "wählen")
            {
                if (!e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p)) throw new Exception(wer + " lässt sich nicht auswählen.");
                if (KlickLeise(e, hwnd, c)) return wer + " angeklickt, um es auszuwählen.";
                Win.Schutz(hwnd, wer + " auszuwählen");
                var sp = (SelectionItemPattern)p;
                bool da = Wirk(() => sp.Select(), 3000);
                if (da) MeldeListenwahl(e, hwnd);
                return wer + " ausgewählt." + (da ? "" : NochOffen);
            }
            if (aktion == "aufklappen" || aktion == "zuklappen")
            {
                if (!e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out p)) throw new Exception(wer + " lässt sich nicht auf- oder zuklappen.");
                var ep = (ExpandCollapsePattern)p;
                bool auf = aktion == "aufklappen";
                if (Win.Geschuetzt(hwnd) && ep.Current.ExpandCollapseState == (auf ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed)) return wer + (auf ? " ist schon aufgeklappt." : " ist schon zugeklappt.");
                if (KlickLeise(e, hwnd, c)) return wer + " angeklickt, um es " + (auf ? "aufzuklappen." : "zuzuklappen.");
                Win.Schutz(hwnd, wer + " auf- oder zuzuklappen");
                bool da = Wirk(() => { if (auf) ep.Expand(); else ep.Collapse(); }, 3000);
                return wer + (auf ? " aufgeklappt." : " zugeklappt.") + (da ? "" : NochOffen);
            }

            FrageVorher(e, hwnd, "druecken", c);
            c = e.Current;

            // Browser-Fenster (Chromium) holen sich beim Betätigen über die Bedienschnittstelle selbst nach vorn.
            // Ein Klick als Fensternachricht tut dasselbe, ohne dem Nutzer den Fokus zu nehmen.
            if (Win.IstChromium(NaechstesHandle(e, hwnd)) && !Win.IsIconic(hwnd))
            {
                try
                {
                    if (c.IsOffscreen && Win.Geschuetzt(hwnd)) { if (RadZu(e, hwnd)) c = e.Current; }
                    else if (c.IsOffscreen && e.TryGetCurrentPattern(ScrollItemPattern.Pattern, out p))
                    {
                        var sip = (ScrollItemPattern)p;
                        Mach(() => sip.ScrollIntoView(), 2000);
                        Thread.Sleep(200);
                        c = e.Current;
                    }
                    var rc = c.BoundingRectangle;
                    if (!c.IsOffscreen && !rc.IsEmpty && rc.Width > 1 && rc.Height > 1)
                    {
                        Win.KlickPost(hwnd, new POINT { X = (int)(rc.X + rc.Width / 2), Y = (int)(rc.Y + rc.Height / 2) }, false, false);
                        return wer + " angeklickt.";
                    }
                }
                catch (ElementNotAvailableException) { throw; }
                catch { }
            }

            // Klassische Windows-Knöpfe (z. B. im Dateifenster): der Klick wird dem Fenster als Nachricht gemeldet.
            // Das braucht keinen Fokus – anders als das Betätigen über die Bedienschnittstelle, das das Fenster aktiviert.
            IntPtr eigen = (IntPtr)c.NativeWindowHandle;
            if (eigen != IntPtr.Zero && c.ControlType == ControlType.Button && Win.Klasse(eigen).IndexOf("BUTTON", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                IntPtr eltern = Win.GetParent(eigen);
                int id = Win.GetDlgCtrlID(eigen);
                if (eltern != IntPtr.Zero)
                {
                    Win.Schutz(hwnd, wer + " zu drücken");      // im Vollbild noch nicht nachgewiesen fokusfrei, deshalb dort aufgeschoben
                    Program.Unterwegs = true;
                    Win.PostMessageW(eltern, 0x0111, (IntPtr)(id & 0xFFFF), eigen);      // WM_COMMAND, BN_CLICKED
                    return wer + " gedrückt.";
                }
            }

            // Klassische Häkchen und Auswahlpunkte: Klick als Nachricht ans Feld selbst; kommt er nicht an, Zustand setzen und dem Fenster melden.
            if (eigen != IntPtr.Zero && (c.ControlType == ControlType.CheckBox || c.ControlType == ControlType.RadioButton) &&
                Win.Klasse(eigen).IndexOf("BUTTON", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Win.Schutz(hwnd, wer + " umzuschalten");
                // Der Stand kommt zuerst von der Bedienschnittstelle: Sie stimmt auch bei selbst gezeichneten Kästchen,
                // die auf die Frage an das Feld (BM_GETCHECK) immer „aus“ antworten.
                object tpo;
                TogglePattern tgl = e.TryGetCurrentPattern(TogglePattern.Pattern, out tpo) ? (TogglePattern)tpo : null;
                Func<long> lies = () =>
                {
                    if (tgl != null) { try { return tgl.Current.ToggleState == ToggleState.On ? 1 : 0; } catch { } }
                    IntPtr erg;
                    Win.SendeNachricht(eigen, 0x00F0, IntPtr.Zero, IntPtr.Zero, 2, 1500, out erg);       // BM_GETCHECK
                    return erg.ToInt64();
                };
                long vorher = lies(), jetzt = vorher;
                Program.Unterwegs = true;
                Win.PostMessageW(eigen, 0x00F5, IntPtr.Zero, IntPtr.Zero);                               // BM_CLICK
                for (int i = 0; i < 10 && jetzt == vorher; i++)
                {
                    Thread.Sleep(60);
                    jetzt = lies();
                }
                if (jetzt == vorher && !(c.ControlType == ControlType.RadioButton && vorher == 1))
                {
                    long neu = c.ControlType == ControlType.RadioButton ? 1 : (vorher == 1 ? 0 : 1);
                    IntPtr erg2;
                    Win.SendeNachricht(eigen, 0x00F1, (IntPtr)neu, IntPtr.Zero, 2, 1500, out erg2);      // BM_SETCHECK
                    IntPtr eltern = Win.GetParent(eigen);
                    if (eltern != IntPtr.Zero) Win.PostMessageW(eltern, 0x0111, (IntPtr)(Win.GetDlgCtrlID(eigen) & 0xFFFF), eigen);
                    for (int i = 0; i < 5; i++)
                    {
                        jetzt = lies();
                        if (jetzt != vorher) break;
                        Thread.Sleep(60);
                    }
                }
                return wer + " umgeschaltet. Jetzt: " + (jetzt == 1 ? "an." : "aus.");
            }

            // Alles Weitere läuft über die Windows-Bedienschnittstelle und kann das Zielfenster nach vorn holen: nicht im Vollbild.
            Win.Schutz(hwnd, wer + " zu betätigen");

            if (e.TryGetCurrentPattern(InvokePattern.Pattern, out p))
            {
                var ip = (InvokePattern)p;
                try
                {
                    bool fertig = Wirk(() => ip.Invoke(), 2500);
                    return wer + " gedrückt." + (fertig ? "" : NochOffen);
                }
                catch (InvalidOperationException x) when (!(x is ElementNotEnabledException) && !Win.IstChromium(NaechstesHandle(e, hwnd)))
                {
                    // Bei Teilen alter Programme bietet Windows das Drücken an und lehnt es dann ab. Ihre eigene Standardaktion geht trotzdem.
                    var rk = c.BoundingRectangle;
                    string selbst = rk.IsEmpty || rk.Width <= 0 ? null : Standardaktion(NaechstesHandle(e, hwnd), new POINT { X = (int)(rk.X + rk.Width / 2), Y = (int)(rk.Y + rk.Height / 2) }, c.Name);
                    if (selbst == null) throw;
                    return wer + " gedrückt. " + selbst;
                }
            }
            if (e.TryGetCurrentPattern(TogglePattern.Pattern, out p))
            {
                var tp = (TogglePattern)p;
                if (!Wirk(() => tp.Toggle(), 2500)) throw KeineAntwort(wer, 2500);      // nicht nachlesen: das Programm hängt, der Stand ist offen
                string st = "";
                try { st = tp.Current.ToggleState == ToggleState.On ? " Jetzt: an." : " Jetzt: aus."; } catch { }
                return wer + " umgeschaltet." + st;
            }
            if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p))
            {
                var sp = (SelectionItemPattern)p;
                bool da = Wirk(() => sp.Select(), 2500);
                if (da) MeldeListenwahl(e, hwnd);
                return wer + " ausgewählt." + (da ? "" : NochOffen);
            }
            if (e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out p))
            {
                var ep = (ExpandCollapsePattern)p;
                bool offen = ep.Current.ExpandCollapseState == ExpandCollapseState.Expanded;
                bool da = Wirk(() => { if (offen) ep.Collapse(); else ep.Expand(); }, 2500);
                return wer + (offen ? " zugeklappt." : " aufgeklappt.") + (da ? "" : NochOffen);
            }
            var r = c.BoundingRectangle;
            if (r.IsEmpty || r.Width <= 0) throw new Exception(wer + " hat keine Bedienmöglichkeit und keine Fläche.");
            var pt = new POINT { X = (int)(r.X + r.Width / 2), Y = (int)(r.Y + r.Height / 2) };
            string standard = Standardaktion(NaechstesHandle(e, hwnd), pt, c.Name);
            if (standard != null) return wer + " gedrückt. " + standard;
            return wer + " hat kein eigenes Bedienmuster. " + Win.KlickPost(hwnd, pt, false, false) + ".";
        }

        /// <summary>
        /// Im Vollbild des Nutzers und nur in Browser-Fenstern: ein Klick als Nachricht statt der Bedienschnittstelle, denn über die holt sich Chromium
        /// selbst nach vorn. false = hier nicht nötig oder nicht möglich.
        /// </summary>
        static bool KlickLeise(AutomationElement e, IntPtr hwnd, AutomationElement.AutomationElementInformation c)
        {
            if (Win.IsIconic(hwnd) || !Win.IstChromium(NaechstesHandle(e, hwnd)) || !Win.Geschuetzt(hwnd)) return false;
            if (c.IsOffscreen && !RadZu(e, hwnd)) return false;
            FrageVorher(e, hwnd, "druecken", c);
            c = e.Current;
            var r = c.BoundingRectangle;
            if (c.IsOffscreen || r.IsEmpty || r.Width <= 1 || r.Height <= 1) return false;
            Win.KlickPost(hwnd, new POINT { X = (int)(r.X + r.Width / 2), Y = (int)(r.Y + r.Height / 2) }, false, false);
            return true;
        }

        static string Wert(ValuePattern vp)
        {
            try { return vp.Current.Value ?? ""; } catch { return null; }
        }

        static bool Gleich(string ist, string soll)
        {
            if (ist == null) return false;
            return ist.Replace("\r\n", "\n").TrimEnd('\n', '\r', ' ') == soll.Replace("\r\n", "\n").TrimEnd('\n', '\r', ' ');
        }

        /// <summary>Wartet kurz, bis im Feld der gewünschte Text steht.</summary>
        static bool Steht(ValuePattern vp, string soll)
        {
            for (int i = 0; i < 7; i++)
            {
                Thread.Sleep(70);
                string ist = Wert(vp);
                if (ist == null) return false;
                if (Gleich(ist, soll)) return true;
            }
            return false;
        }

        public static string Schreiben(int nr, string text)
        {
            if (text == null) throw new Exception("Es fehlt die Angabe text.");
            IntPtr hwnd;
            var e = Loese(nr, out hwnd);
            OhneDialog(hwnd);
            var c = e.Current;
            PasswortSperre(e, "Passwortfelder fülle ich nicht aus.");
            if (!c.IsEnabled) throw new Exception(Wer(c) + " ist deaktiviert.");
            string wer = Wer(c);
            string gewaehlt = WaehleEintrag(e, hwnd, wer, text);
            if (gewaehlt != null) return gewaehlt;
            ValuePattern vp = null;
            object p;
            // Schieberegler, Drehfelder und andere Zahlen-Regler: Der Wert wird direkt gestellt.
            if (e.TryGetCurrentPattern(RangeValuePattern.Pattern, out p))
            {
                string gestellt = Regler((RangeValuePattern)p, (IntPtr)c.NativeWindowHandle, c.ControlType, hwnd, wer, text);
                if (gestellt != null) return gestellt;
            }
            if (e.TryGetCurrentPattern(ValuePattern.Pattern, out p))
            {
                vp = (ValuePattern)p;
                if (vp.Current.IsReadOnly) vp = null;
            }
            IntPtr teil = NaechstesHandle(e, hwnd);

            // Felder in Webseiten: tippen statt setzen. Das Setzen holt das Browser-Fenster nach vorn,
            // und viele Seiten (Chat-Eingaben) übernehmen gesetzten Text gar nicht.
            if (vp != null && Win.IstChromium(teil) && text.IndexOf('\n') < 0 && text.Length <= 2000)
            {
                string alt = Wert(vp);
                if (alt != null && alt.Length <= 400 && alt.IndexOf('\n') < 0)
                {
                    // Altes löschen und Neues tippen in einem Zug. Fertig ist es, sobald das Feld den neuen Text zeigt: Länger wird nicht gewartet.
                    string loeschen = alt.Length > 0 ? "ende" + string.Concat(Enumerable.Repeat(" backspace", alt.Count(z => !char.IsLowSurrogate(z)))) : null;
                    var feld = vp;
                    TastenAn(e, teil, hwnd, text, loeschen, 0, true, () => Gleich(Wert(feld), text));
                    if (Steht(vp, text)) return "Text getippt in " + wer + " (" + text.Length + " Zeichen).";
                    string jetzt = Wert(vp);
                    if (jetzt != null && text.Length > 0 && jetzt.StartsWith(text, StringComparison.OrdinalIgnoreCase))
                        return "Text getippt in " + wer + " (" + text.Length + " Zeichen). Das Feld hat ihn selbst ergänzt zu " + jetzt.Length + " Zeichen.";
                    // Der zweite Weg (setzen) holt den Browser nach vorn. Im Vollbild bleibt es beim Getippten, und die Antwort sagt, wie es steht.
                    if (Win.Geschuetzt(hwnd))
                        return "Text getippt in " + wer + " (" + text.Length + " Zeichen). Achtung: " + (jetzt == null ? "Das Feld lässt sich nicht zurücklesen." : "Im Feld steht jetzt etwas anderes als gewünscht (" + jetzt.Length + " statt " + text.Length + " Zeichen). Mit text nachlesen.");
                }
            }

            string setzen = "Text in " + wer + " zu setzen" + (Win.IstChromium(teil) ? " (in Browsern geht stattdessen tasten mit einfuegen=true)" : "");

            // Klassische Windows-Eingabefelder (z. B. „Dateiname“ im Dateifenster): Text als Fensternachricht setzen. Braucht keinen Fokus.
            IntPtr feldH = (IntPtr)c.NativeWindowHandle;
            if (feldH != IntPtr.Zero && Win.Klasse(feldH).IndexOf("EDIT", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                IntPtr erg0;
                Program.Unterwegs = true;
                Win.SendMessageTimeoutW(feldH, 0x000C, IntPtr.Zero, text, 2, 4000, out erg0);
                Thread.Sleep(60);
                bool passt = vp != null ? Gleich(Wert(vp), text) : Win.GetWindowTextLengthW(feldH) == text.Length;
                if (passt) return "Text gesetzt in " + wer + " (" + text.Length + " Zeichen).";
            }

            // Ab hier läuft es über die Bedienschnittstelle und kann das Fenster nach vorn holen: nicht im Vollbild.
            Win.Schutz(hwnd, setzen);
            if (vp != null)
            {
                var feld = vp;
                bool schonWas = Program.Unterwegs;
                if (!Wirk(() => feld.SetValue(text), 4000)) throw KeineAntwort(wer, 4000);      // nicht nachlesen: das Programm hängt, der Stand ist offen
                if (Steht(vp, text)) return "Text gesetzt in " + wer + " (" + text.Length + " Zeichen).";
                string ist = Wert(vp);
                if (ist == null) return "Text gesetzt in " + wer + " (" + text.Length + " Zeichen). Das Feld lässt sich nicht zurücklesen.";
                if (ist.Length == 0 && text.Length > 0)
                {
                    if (!schonWas) Program.Unterwegs = false;      // nachgelesen: hier ist sicher nichts angekommen, also ein klarer Fehler
                    throw new Exception(wer + " hat den Text nicht übernommen, das Feld ist leer geblieben. Versuch: das Feld erst mit druecken anwählen, dann tasten mit text.");
                }
                return "Text gesetzt in " + wer + ". Achtung: Im Feld steht jetzt etwas anderes als gewünscht (" + ist.Length + " statt " + text.Length + " Zeichen). Mit text nachlesen.";
            }
            IntPtr eh = (IntPtr)c.NativeWindowHandle;
            if (eh != IntPtr.Zero && (c.ControlType == ControlType.Edit || c.ControlType == ControlType.Document))
            {
                IntPtr erg;
                Program.Unterwegs = true;
                Win.SendMessageTimeoutW(eh, 0x000C, IntPtr.Zero, text, 2, 4000, out erg);
                return "Text per Fensternachricht gesetzt in " + wer + " (" + text.Length + " Zeichen).";
            }
            throw new Exception(wer + " nimmt Text nicht direkt an. Versuch: tasten mit nr und text.");
        }

        /// <summary>
        /// Klassische Listen wählen auf diesem Weg zwar den Eintrag aus, sagen ihrem Programm aber nichts davon: Es zeigt dann weiter das Alte an.
        /// Deshalb die Meldung nachreichen, die ein Mausklick ausgelöst hätte.
        /// </summary>
        static void MeldeListenwahl(AutomationElement e, IntPtr hwnd)
        {
            IntPtr h = NaechstesHandle(e, hwnd);
            string k = Win.Klasse(h);
            if (!k.StartsWith("ListBox", StringComparison.OrdinalIgnoreCase) && k.IndexOf(".LISTBOX.", StringComparison.OrdinalIgnoreCase) < 0) return;
            IntPtr eltern = Win.GetParent(h);
            if (eltern != IntPtr.Zero) Win.PostMessageW(eltern, 0x0111, (IntPtr)((1 << 16) | (Win.GetDlgCtrlID(h) & 0xFFFF)), h);      // WM_COMMAND, LBN_SELCHANGE
        }

        /// <summary>Dasselbe für klassische Schieberegler.</summary>
        static void MeldeRegler(IntPtr h, double soll)
        {
            if (h == IntPtr.Zero || Win.Klasse(h).IndexOf("msctls_trackbar32", StringComparison.OrdinalIgnoreCase) < 0) return;
            IntPtr eltern = Win.GetParent(h);
            if (eltern == IntPtr.Zero) return;
            uint roll = (Win.GetWindowLongW(h, -16) & 2) != 0 ? 0x0115u : 0x0114u;                                                     // TBS_VERT: WM_VSCROLL, sonst WM_HSCROLL
            Win.PostMessageW(eltern, roll, (IntPtr)((((int)soll & 0xFFFF) << 16) | 4), h);
            Win.PostMessageW(eltern, roll, (IntPtr)8, h);
        }

        /// <summary>Stellt einen Zahlen-Regler. null = der Text ist keine Zahl und das Element nimmt auch Text an (dann geht es dort weiter).</summary>
        static string Regler(RangeValuePattern rp, IntPtr regler, ControlType ct, IntPtr hwnd, string wer, string text)
        {
            double soll;
            if (!double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out soll))
            {
                if (ct == ControlType.Edit || ct == ControlType.Document || ct == ControlType.ComboBox) return null;
                throw new Exception(wer + " ist ein Regler und nimmt nur eine Zahl an.");
            }
            var st = rp.Current;
            if (st.IsReadOnly) throw new Exception(wer + " ist nur eine Anzeige und lässt sich nicht verstellen.");
            double von = st.Minimum, bis = st.Maximum;
            if (soll < von || soll > bis) throw new Exception(wer + " reicht nur von " + Zahl(von) + " bis " + Zahl(bis) + ".");
            Win.Schutz(hwnd, wer + " zu verstellen");
            if (!Wirk(() => rp.SetValue(soll), 3000)) throw KeineAntwort(wer, 3000);
            if (ct == ControlType.Slider) MeldeRegler(regler, soll);
            Thread.Sleep(80);
            double ist;
            try { ist = MitZeit(() => rp.Current.Value, 2000, "Regler nachlesen"); }
            catch { return wer + " auf " + Zahl(soll) + " gestellt. Der Stand lässt sich nicht zurücklesen."; }
            if (Math.Abs(ist - soll) < 0.0005) return wer + " auf " + Zahl(ist) + " gestellt.";
            return wer + " verstellt. Achtung: Er steht jetzt auf " + Zahl(ist) + " statt " + Zahl(soll) + " (manche Regler rasten in Stufen). Mit lesen prüfen.";
        }

        public static string Text(int nr, int max)
        {
            IntPtr hwnd;
            var e = Loese(nr, out hwnd, out _, 12000);
            var c = e.Current;
            int pw = Passwort(e);
            if (pw == 1) return "‹Passwort – wird nicht gelesen›";
            if (pw == 2) return "‹nicht gelesen: Ob das ein Passwortfeld ist, ließ sich nicht feststellen›";
            if (max <= 0) max = 4000;
            object p;
            if (e.TryGetCurrentPattern(TextPattern.Pattern, out p))
            {
                var tp = (TextPattern)p;
                // Etwas mehr holen und erst nach dem Schwärzen kürzen: Sonst bliebe von einem Schlüssel am Ende der Anfang stehen.
                string roh = MitZeit(() => tp.DocumentRange.GetText(max + 200), 6000, "Text lesen") ?? "";
                // Geht der Text noch weiter, kann auch das geholte Stück mitten in einem Schlüssel enden. Dieses Ende fällt vorher weg:
                // Wird davor etwas geschwärzt, wird der Text kürzer, und das angeschnittene Stück rutschte sonst in die Antwort.
                if (roh.Length >= max + 200) roh = Schwarz.OhneAngeschnittenes(roh, max);
                string t = Schwarz.Mach(roh);
                return t.Length > max ? t.Substring(0, max) : t;
            }
            if (e.TryGetCurrentPattern(ValuePattern.Pattern, out p))
            {
                string t = Schwarz.Mach(((ValuePattern)p).Current.Value ?? "");
                return t.Length > max ? t.Substring(0, max) + "…" : t;
            }
            return c.Name ?? "";
        }

        static IntPtr NaechstesHandle(AutomationElement e, IntPtr top)
        {
            var w = TreeWalker.ControlViewWalker;
            for (int n = 0; n < 60 && e != null; n++)
            {
                int h = 0;
                try { h = e.Current.NativeWindowHandle; } catch { }
                if (h != 0) return (IntPtr)h;
                try { e = w.GetParent(e); } catch { break; }
            }
            return top;
        }

        /// <summary>Fügt Text über die Zwischenablage ein, an der Schreibmarke dieses Fensterteils. Danach ist ihr Inhalt wieder der des Nutzers.</summary>
        static string FuegeEin(AutomationElement e, IntPtr ziel, IntPtr top, string text)
        {
            bool feld = !Win.IstChromium(ziel) && Win.Klasse(ziel).IndexOf("EDIT", StringComparison.OrdinalIgnoreCase) >= 0;
            // Nachgesehen wird im Feld selbst. Ohne nr ist das jenes, das in diesem Fenster gerade die Tastatur hat.
            var pruef = e ?? FokusElement(top, 1000);
            // Eine Webseite als Ganzes meldet als Wert ihre Adresse: Darin erscheint der Text nie.
            try { if (pruef != null && pruef.Current.ControlType == ControlType.Document && Win.HatBrowser(top)) pruef = null; } catch { pruef = null; }
            string vorher = FeldWert(pruef, feld);
            bool? gesehen = null;
            var wer = Zwischenablage.Abholer.Niemand;
            using (var z = new Zwischenablage(text))
            {
                try
                {
                    z.Freigeben(Win.Prozesse(top, ziel));
                    if (feld)
                    {
                        IntPtr r;
                        Program.Unterwegs = true;
                        Win.SendeNachricht(ziel, 0x0302, IntPtr.Zero, IntPtr.Zero, 2, 4000, out r);      // WM_PASTE
                    }
                    else TastenAn(e, ziel, top, null, "strg+v");
                    wer = z.Abgeholt(3000);
                    if (wer != Zwischenablage.Abholer.Niemand)
                    {
                        Win.Antwortet(ziel, 2000);
                        gesehen = WarteAufText(pruef, feld, text, vorher, wer == Zwischenablage.Abholer.Ziel ? 500 : 2000);      // erst zurückstellen, wenn der Text im Feld steht
                    }
                }
                finally
                {
                    if (!z.Zurueck()) Program.Notiz = "Achtung: Der frühere Inhalt der Zwischenablage ließ sich nicht zurückstellen. Dem Nutzer sagen, dass er ihn neu kopieren muss.";
                }
                if (wer == Zwischenablage.Abholer.Niemand)
                {
                    if (Win.Antwortet(ziel, 1500)) Program.Unterwegs = false;      // hängt es, kann das Einfügen noch kommen: Dann bleibt es bei „ungewiss“
                    throw new Exception("Nicht eingefügt: Das Programm hat den Text nicht aus der Zwischenablage geholt. Steht die Schreibmarke in einem Feld? Sonst ohne einfuegen tippen.");
                }
            }
            // Ab hier ist der Inhalt des Nutzers zurück. War das Ziel langsamer, hat es womöglich den eingefügt: Dann darf keine Taste und kein weiterer Schritt
            // folgen, der ihn abschickt. Deshalb ein Fehler („ungewiss“) statt einer Erfolgsmeldung mit Nachsatz.
            if (gesehen == false || (gesehen == null && wer == Zwischenablage.Abholer.Fremd))
            {
                Program.Unterwegs = true;
                throw new Exception(gesehen == false ? "Der Text ist im Feld nicht zu sehen, obwohl er abgeholt wurde. Weitere Tasten wurden nicht geschickt."
                                                     : "Den Text hat ein anderes Programm abgeholt, das die Zwischenablage beobachtet. Ob er auch im Feld steht, ließ sich nicht prüfen. Weitere Tasten wurden nicht geschickt.");
            }
            return "Eingefügt an Fensterteil \"" + Win.Klasse(ziel) + "\": " + text.Length + " Zeichen über die Zwischenablage." +
                   (gesehen == true ? "" : " Das Programm hat den Text abgeholt; ob er im Feld steht, ließ sich nicht prüfen.");
        }

        /// <summary>Der Inhalt eines Felds, null wenn es keinen meldet. Klassische mehrzeilige Felder haben keinen Wert, sondern nur einen Text.</summary>
        static string FeldWert(AutomationElement e, bool klassisch)
        {
            const int Hoechstens = 200000;
            if (e == null) return null;
            try
            {
                return MitZeit(() =>
                {
                    object p;
                    if (e.TryGetCurrentPattern(ValuePattern.Pattern, out p)) return Wert((ValuePattern)p);
                    if (!klassisch || !e.TryGetCurrentPattern(TextPattern.Pattern, out p)) return null;
                    string t = ((TextPattern)p).DocumentRange.GetText(Hoechstens) ?? "";
                    return t.Length < Hoechstens ? t : null;      // abgeschnitten ließe sich nicht sagen, ob der Text dahinter steht
                }, 1000, "Feld lesen");
            }
            catch { return null; }
        }

        /// <summary>
        /// Wartet, bis der eingefügte Text im Feld steht. Den Text kann auch ein anderes Programm abgeholt haben, das die Zwischenablage beobachtet;
        /// käme ihr alter Inhalt dann schon zurück, fügte das Ziel den ein. false = nach zwei Sekunden noch nicht zu sehen, null = nicht zu prüfen.
        /// </summary>
        /// <param name="blindMs">So lange bekommt das Programm Zeit, wenn es nichts zu sehen gibt.</param>
        static bool? WarteAufText(AutomationElement e, bool klassisch, string text, string vorher, int blindMs)
        {
            Func<string, string> kern = t => new string((t ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray());
            string soll = kern(text);
            var uhr = System.Diagnostics.Stopwatch.StartNew();
            if (vorher == null || soll.Length == 0)      // kein bekanntes Feld, oder nur Leerzeichen
            {
                while (uhr.ElapsedMilliseconds < blindMs) { Program.StoppPruefen(); Thread.Sleep(40); }
                return null;
            }
            // Stand der Text schon vorher darin, muss er einmal öfter zu sehen sein. Ersetzt er sich selbst, bleibt es offen.
            string alt = kern(vorher);
            int schon = Vorkommen(alt, soll);
            string ist = null;
            while (uhr.ElapsedMilliseconds < 2000)
            {
                Program.StoppPruefen();
                ist = FeldWert(e, klassisch);
                if (ist != null && Vorkommen(kern(ist), soll) > schon) return true;
                Thread.Sleep(40);
            }
            if (ist == null || (schon > 0 && ist == vorher)) return null;
            return ist != null && ist != vorher;      // das Feld hat den Text angenommen, zeigt ihn aber anders (gekürzt, umgeformt)
        }

        static int Vorkommen(string t, string teil)
        {
            int n = 0;
            for (int i = t.IndexOf(teil, StringComparison.Ordinal); i >= 0; i = t.IndexOf(teil, i + teil.Length, StringComparison.Ordinal)) n++;
            return n;
        }

        public static string Tasten(int nr, IntPtr fenster, string text, string taste, int dauer = 0, bool einfuegen = false)
        {
            if (einfuegen && (string.IsNullOrEmpty(text) || dauer > 0)) throw new Exception("Es fehlt text: einfuegen geht nur zusammen mit text und ohne dauer.");
            if (string.IsNullOrEmpty(text) && string.IsNullOrEmpty(taste)) throw new Exception("Es fehlt text oder taste.");
            bool zeichen = false;      // gehaltene Buchstaben und Ziffern schreiben: Dann gilt derselbe Schutz wie für Text
            if (dauer > 0)
            {
                taste = (taste ?? "").Trim();
                if (!string.IsNullOrEmpty(text) || taste.Length == 0 || taste.IndexOfAny(new[] { ' ', ',', '+' }) >= 0)
                    throw new Exception("Es fehlt eine einzelne Taste: dauer geht nur mit genau einer Taste in taste, ohne text und ohne Kürzel.");
                dauer = Math.Min(dauer, 10000);
                zeichen = taste.Length == 1;
            }
            IntPtr ziel = fenster, top = fenster;
            AutomationElement e = null;
            if (nr > 0)
            {
                e = Loese(nr, out top);
                PasswortSperre(e, "In Passwortfelder tippe ich nicht.");
                ziel = NaechstesHandle(e, top);
            }
            if (ziel == IntPtr.Zero) throw new Exception("Es fehlt nr oder fenster.");
            // Nur ein Fenster angegeben: Die Tasten gehen dorthin, wo ein echter Tastendruck in diesem Fenster landen würde.
            if (nr <= 0) Win.Wach(ziel);
            OhneDialog(top);
            if (nr <= 0 && !Win.IstChromium(ziel))
                ziel = Win.TastenZiel(ziel);
            // Browser, Firefox, WPF, Qt und viele andere verteilen Zeichen selbst: Sie landen dort, wo die Schreibmarke steht, nicht unbedingt im
            // angegebenen Element. Deshalb nachsehen, dass das kein Passwortfeld ist. Nur ein klassisches Windows-Feld bekommt seine Zeichen sicher selbst.
            // Dasselbe gilt für Kürzel, die schreiben: umschalt+a tippt ein Zeichen, strg+v fügt die Zwischenablage ein.
            if (!string.IsNullOrEmpty(text) || zeichen || Win.TasteSchreibt(taste))
            {
                bool feld;
                if (Win.IstChromium(ziel))
                {
                    feld = false;
                    try { feld = e != null && e.Current.ControlType == ControlType.Edit; } catch (ElementNotAvailableException) { throw; } catch { }
                }
                else
                {
                    if (Win.PasswortStil(ziel)) throw new Exception("Die Schreibmarke steht in einem Passwortfeld. Dort tippe ich nicht.");
                    feld = Win.Klasse(ziel).IndexOf("EDIT", StringComparison.OrdinalIgnoreCase) >= 0;
                }
                if (!feld) KeinPasswortFokus(top);
            }
            if (!Win.IstChromium(ziel) && Win.TasteOeffnet(taste)) Win.Schutz(top, "Die Taste " + taste.Trim() + " in diesem Programm");      // kann ein Fenster öffnen, das sich nach vorn holt
            string erlaubt = FrageTaste(e, ziel, top, taste);
            if (einfuegen)
            {
                string getan = FuegeEin(e, ziel, top, text);
                return string.IsNullOrEmpty(taste) ? getan : getan + " " + TastenAn(e, ziel, top, null, taste, vorDruck: davor => FrageFokus(e, ziel, top, davor ?? "der eingefügte Text", ref erlaubt));
            }
            return TastenAn(e, ziel, top, text, taste, dauer, vorDruck: davor => FrageFokus(e, ziel, top, davor, ref erlaubt));
        }

        /// <summary>strg+enter sendet, umschalt+entf löscht endgültig, und enter auf einem Knopf drückt ihn: Bei heiklen Folgen entscheidet der Nutzer.
        /// Zurück kommt der Name des Knopfs, zu dem er gerade ja gesagt hat.</summary>
        static string FrageTaste(AutomationElement e, IntPtr ziel, IntPtr top, string taste)
        {
            string heikel = Rueckfrage.HeikleTaste(taste);
            if (heikel != null) Rueckfrage.Frage(top, "taste", heikel);
            if (!Rueckfrage.DruecktKnopf(taste)) return null;
            string knopf = null;
            if (e != null) { try { var c = e.Current; if (Rueckfrage.Heikel(c.Name, c.ControlType)) knopf = c.Name; } catch { } }
            else if (Win.Klasse(ziel).IndexOf("BUTTON", StringComparison.OrdinalIgnoreCase) >= 0 && Rueckfrage.Heikel(Win.Titel(ziel))) knopf = Win.Titel(ziel);
            if (knopf != null) Rueckfrage.Frage(top, "druecken", knopf);
            return knopf;
        }

        /// <summary>
        /// Unmittelbar vor enter oder der Leertaste: Steht die Schreibmarke jetzt auf einem heiklen Knopf? In Browsern, WPF und Electron geht die Taste dorthin,
        /// wo sie steht, und nach einem Tabulator ist das ein anderes Element als das angegebene.
        /// </summary>
        /// <param name="davor">Was von diesem Schritt schon angekommen ist, sonst null.</param>
        /// <param name="erlaubt">Zu diesem Knopf hat der Nutzer eben ja gesagt. Gilt für einen Druck.</param>
        static void FrageFokus(AutomationElement e, IntPtr ziel, IntPtr top, string davor, ref string erlaubt)
        {
            if (Program.AmSchirm && Win.Vollbild() != null)
            {
                if (davor != null) { Win.Antwortet(ziel, 1000); Thread.Sleep(120); }
                Vollbildregel.PruefeElement(FokusElement(top, 2000));
            }
            if (!Rueckfrage.An && !Rueckfrage.InPruefung) return;
            bool web = Win.IstChromium(ziel);
            if (!web)
            {
                // Ein klassisches Teilfenster bekommt die Taste selbst, gleich wo die Schreibmarke steht: Das hat FrageTaste schon geprüft.
                bool bekannt;
                IntPtr da = Win.FokusIn(top, out bekannt);
                if (bekannt && da != ziel) return;
            }
            // Erst den Tabulator ankommen lassen, sonst steht die Schreibmarke noch auf dem alten Element.
            if (davor != null) { Win.Antwortet(ziel, 1000); Thread.Sleep(web ? 120 : 30); }
            while (true)
            {
                AutomationElement f = null;
                try { if (e != null && e.Current.HasKeyboardFocus) f = e; } catch { }
                if (f == null) f = FokusElement(top, 1000);
                string knopf = null;
                if (f != null) try { knopf = MitZeit(() => { var c = f.Current; return Rueckfrage.Heikel(c.Name, c.ControlType) ? c.Name : null; }, 1000, "Schreibmarke lesen"); } catch { }
                if (knopf == null || knopf == erlaubt) break;
                try { if (!Rueckfrage.Frage(top, "druecken", knopf)) break; }
                catch (Exception x) when (davor != null)
                {
                    Program.Unterwegs = false;      // Diese Taste ging nicht hinaus, und das ist es, worauf es ankommt.
                    throw new Exception(x.Message.Replace("Es wurde nichts ausgeführt.", "Diese Taste und alle danach wurden nicht geschickt, " + davor + " schon."));
                }
                erlaubt = knopf;      // Seit der Frage kann Zeit vergangen sein: noch einmal nachsehen, ob die Schreibmarke noch dort steht.
            }
            erlaubt = null;
        }

        /// <summary>
        /// Schickt Zeichen und Tasten als Fensternachrichten. Browser-Fenster (Chromium: Edge, Chrome, WebView2, Electron)
        /// nehmen sie nur an, wenn sie sich für aktiv halten – das wird ihnen für den Moment vorgespielt,
        /// ohne dass das Fenster wirklich nach vorn kommt.
        /// </summary>
        /// <param name="tastenZuerst">Erst die Tasten, dann der Text (zum Ersetzen: erst löschen, dann tippen).</param>
        /// <param name="fertig">Sagt, ob schon alles angekommen ist. Dann endet das Nachwarten sofort.</param>
        static string TastenAn(AutomationElement e, IntPtr ziel, IntPtr top, string text, string taste, int dauer = 0, bool tastenZuerst = false, Func<bool> fertig = null, Action<string> vorDruck = null)
        {
            IntPtr schein = IntPtr.Zero;
            if (Win.IstChromium(ziel))
            {
                ziel = Win.ChromiumFenster(ziel);
                IntPtr vorn = Win.GetForegroundWindow();
                if (vorn != ziel && vorn != top) { schein = ziel; Win.ScheinAktiv(schein, true); Thread.Sleep(80); }
                if (e != null)
                {
                    // Steht die Schreibmarke noch nicht im Feld, setzt ein Klick (ebenfalls nur als Nachricht) sie hinein.
                    try
                    {
                        var c = e.Current;
                        if (c.ControlType == ControlType.Edit && !c.HasKeyboardFocus)
                        {
                            var r = c.BoundingRectangle;
                            if (!r.IsEmpty && r.Width > 0)
                            {
                                Win.KlickPost(top, new POINT { X = (int)(r.X + r.Width / 2), Y = (int)(r.Y + r.Height / 2) }, false, false);
                                Thread.Sleep(160);
                            }
                        }
                    }
                    catch { }
                }
            }
            try
            {
                if (dauer <= 0) return Schicke(ziel, text, taste, schein != IntPtr.Zero, tastenZuerst, fertig, vorDruck);
                if (vorDruck != null && Rueckfrage.DruecktKnopf(taste)) vorDruck(null);
                var uhr = System.Diagnostics.Stopwatch.StartNew();
                int n = Win.TasteHalten(ziel, taste, dauer);
                if (schein != IntPtr.Zero) Thread.Sleep(150);
                return "Taste " + taste + " " + uhr.ElapsedMilliseconds + " ms gehalten an Fensterteil \"" + Win.Klasse(ziel) + "\" (" + n + " Wiederholungen)." +
                       (Program.SollEnden ? " Vorzeitig losgelassen, weil angehalten wurde." : "");
            }
            finally { if (schein != IntPtr.Zero && Win.GetForegroundWindow() != schein) Win.ScheinAktiv(schein, false); }
        }

        static string Schicke(IntPtr ziel, string text, string taste, bool nachwarten, bool tastenZuerst = false, Func<bool> fertig = null, Action<string> vorDruck = null)
        {
            int n = 0, k = 0;
            bool umbruch = false;
            Action zeichen = () =>
            {
                if (string.IsNullOrEmpty(text)) return;
                foreach (char ch in text)
                {
                    if (ch == '\r') continue;
                    // Ein Zeilenumbruch ist auch ein Enter. Nach dem ersten steht fest, dass hier geschrieben und nicht gedrückt wird.
                    if (ch == '\n' && !umbruch) { umbruch = true; if (vorDruck != null) vorDruck(n == 0 ? null : "der Text davor"); }
                    if (ch == '\n') Win.TastePost(ziel, "enter"); else Win.ZeichenPost(ziel, ch);
                    n++;
                    // Langer Text: zwischendurch Luft lassen und nachsehen, ob angehalten oder abgebrochen wurde.
                    if (n % 40 == 0) { Thread.Sleep(15); Program.StoppPruefen(); }
                }
            };
            Action tasten = () =>
            {
                if (string.IsNullOrEmpty(taste)) return;
                foreach (var t in taste.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (vorDruck != null && Rueckfrage.DruecktKnopf(t)) vorDruck(k > 0 ? "die " + (k == 1 ? "Taste" : k + " Tasten") + " davor" : n > 0 ? "der Text davor" : null);
                    Win.TastePost(ziel, t);
                    k++;
                    Thread.Sleep(k % 25 == 0 ? 30 : 6);
                    if (k % 25 == 0) Program.StoppPruefen();
                }
            };
            if (tastenZuerst) { tasten(); zeichen(); } else { zeichen(); tasten(); }
            if (nachwarten)
            {
                // Erst abarbeiten lassen, dann den Schein-Fokus nehmen. Zeigt das Feld schon, was es soll, ist alles abgearbeitet.
                int ms = 150 + Math.Min((n + k) * 4, 800);
                if (fertig == null) Thread.Sleep(ms);
                else
                {
                    var uhr = System.Diagnostics.Stopwatch.StartNew();
                    Thread.Sleep(30);
                    while (uhr.ElapsedMilliseconds < ms)
                    {
                        bool da = false;
                        try { da = fertig(); } catch { }
                        if (da) break;
                        Thread.Sleep(25);
                    }
                }
            }
            return "Geschickt an Fensterteil \"" + Win.Klasse(ziel) + "\": " + n + " Zeichen, " + k + " Tasten.";
        }

        /// <summary>Zieht von einem Element oder Punkt zu einem anderen im selben Fenster.</summary>
        public static string Ziehen(int nr, IntPtr fenster, int x, int y, int nachNr, int nachX, int nachY)
        {
            if (nr <= 0 && fenster == IntPtr.Zero) throw new Exception("Es fehlt nr oder fenster mit x und y.");
            Func<int, POINT> mitte = n =>
            {
                IntPtr da;
                var r = Loese(n, out da).Current.BoundingRectangle;
                if (r.IsEmpty || r.Width <= 0) throw new Exception("Das Element hat keine Fläche (vielleicht verdeckt, dann erst rollen).");
                if (fenster != IntPtr.Zero && Win.GetAncestor(da, 2) != Win.GetAncestor(fenster, 2)) throw new Exception("Ziehen geht nur innerhalb eines Fensters: nr und nach_nr gehören zu verschiedenen.");
                fenster = da;
                return new POINT { X = (int)(r.X + r.Width / 2), Y = (int)(r.Y + r.Height / 2) };
            };
            POINT von = nr > 0 ? mitte(nr) : new POINT(), nach = nachNr > 0 ? mitte(nachNr) : new POINT();
            Win.Wach(fenster);
            OhneDialog(fenster);
            RECT wr;
            Win.GetWindowRect(fenster, out wr);
            if (nr <= 0) von = new POINT { X = wr.Left + x, Y = wr.Top + y };
            if (nachNr <= 0) nach = new POINT { X = wr.Left + nachX, Y = wr.Top + nachY };
            return Win.ZiehPost(fenster, von, nach) + ".";
        }

        public static string Klick(int nr, IntPtr fenster, int x, int y, bool doppelt, bool rechts)
        {
            POINT s;
            if (nr > 0)
            {
                var e = Loese(nr, out fenster);
                OhneDialog(fenster);
                var c = e.Current;
                var r = c.BoundingRectangle;
                if (r.IsEmpty || r.Width <= 0) throw new Exception("Das Element hat keine Fläche (vielleicht verdeckt, dann erst rollen).");
                // Zeilen in Listen und Bäumen reichen oft über die ganze Breite, anklickbar ist aber nur der Name vorn:
                // dann zählt die Mitte des ersten Teils (des Namens) statt die Mitte der Zeile.
                var ct = c.ControlType;
                if ((ct == ControlType.DataItem || ct == ControlType.ListItem || ct == ControlType.TreeItem) && !Win.IstChromium(NaechstesHandle(e, fenster)))
                {
                    try
                    {
                        var erstes = TreeWalker.ControlViewWalker.GetFirstChild(e);
                        if (erstes != null)
                        {
                            var kr = erstes.Current.BoundingRectangle;
                            if (!kr.IsEmpty && kr.Width > 1 && kr.Height > 1 && kr.Left >= r.Left - 1 && kr.Right <= r.Right + 1) r = kr;
                        }
                    }
                    catch (ElementNotAvailableException) { throw; }
                    catch { }
                }
                s = new POINT { X = (int)(r.X + r.Width / 2), Y = (int)(r.Y + r.Height / 2) };
                if (rechts) Vollbildregel.PruefeElement(e);
                else FrageVorher(e, fenster, "klicken", c);
            }
            else
            {
                if (fenster == IntPtr.Zero) throw new Exception("Es fehlt nr oder fenster mit x und y.");
                Win.Wach(fenster);
                OhneDialog(fenster);
                RECT wr;
                Win.GetWindowRect(fenster, out wr);
                s = new POINT { X = wr.Left + x, Y = wr.Top + y };
                if (Program.AmSchirm && Win.Vollbild() != null) Vollbildregel.PruefeElement(AmPunkt(fenster, s));
                string was = rechts ? null : HeiklesAmPunkt(fenster, s) ?? Texterkennung.HeiklesAm(fenster, x, y);
                if (was != null) Rueckfrage.Frage(fenster, "klicken", was);
            }
            return Win.KlickPost(fenster, s, doppelt, rechts) + ".";
        }

        /// <summary>Die nächste rollbare Fläche: das Element selbst oder eine, in der es liegt. null, wenn es keine gibt.</summary>
        static ScrollPattern Rollbar(AutomationElement e, bool quer, out AutomationElement wo)
        {
            var w = TreeWalker.ControlViewWalker;
            object p;
            wo = e;
            for (int n = 0; n < 60 && wo != null; n++, wo = w.GetParent(wo))
                if (wo.TryGetCurrentPattern(ScrollPattern.Pattern, out p) && (quer ? ((ScrollPattern)p).Current.HorizontallyScrollable : ((ScrollPattern)p).Current.VerticallyScrollable)) return (ScrollPattern)p;
            return null;
        }

        static double RollStand(ScrollPattern sp, bool quer) { return quer ? sp.Current.HorizontalScrollPercent : sp.Current.VerticalScrollPercent; }

        /// <summary>
        /// Der Stand, nachdem die Ansicht zur Ruhe gekommen ist. Hat sie sich nach einer guten halben Sekunde nicht gerührt, tut sie es nicht mehr.
        /// Edge meldet beim Rollen erst einen winzigen Zwischenstand und gut 500 ms später den endgültigen: So lange muss Ruhe sein.
        /// </summary>
        static double StandRuhig(ScrollPattern sp, bool quer, double vorher)
        {
            var uhr = System.Diagnostics.Stopwatch.StartNew();
            double letzter = RollStand(sp, quer);
            long seit = 0;
            while (uhr.ElapsedMilliseconds < 3000)
            {
                Thread.Sleep(50);
                double hier = RollStand(sp, quer);
                if (Math.Abs(hier - letzter) >= 0.01) seit = uhr.ElapsedMilliseconds;
                letzter = hier;
                if (uhr.ElapsedMilliseconds - seit >= 650) break;
            }
            return letzter;
        }

        /// <summary>Gemeint war eine Fläche in der Seite (Karte, Zeichenfläche), gerollt hat aber die ganze Seite: Das gehört in die Antwort.</summary>
        static string GanzeSeite(AutomationElement e, AutomationElement wo, int nr)
        {
            if (nr <= 0 || e == null || wo == null) return "";
            var c = e.Current;
            if (wo.Current.ControlType != ControlType.Document || !(c.ControlType == ControlType.Group || c.ControlType == ControlType.Pane || c.ControlType == ControlType.Custom || c.ControlType == ControlType.Image)) return "";
            return " Gerollt wurde die ganze Seite: " + Wer(c) + " hat keine eigene Rollfläche. Das Mausrad genau dort dreht rollen mit fenster, x und y.";
        }

        /// <summary>
        /// Holt ein Element nur mit dem Mausrad ins Bild, als Fensternachricht. Das nimmt niemandem den Fokus.
        /// false = nicht gelungen (keine rollbare Fläche, seitlich verschoben, oder die Ansicht folgt nicht).
        /// </summary>
        static bool RadZu(AutomationElement e, IntPtr hwnd)
        {
            try
            {
                RECT fr;
                AutomationElement wo;
                Win.GetWindowRect(hwnd, out fr);
                var bild = new System.Windows.Rect(fr.Left, fr.Top, Math.Max(0, fr.Right - fr.Left), Math.Max(0, fr.Bottom - fr.Top));
                if (Rollbar(e, false, out wo) != null) bild.Intersect(wo.Current.BoundingRectangle);
                if (bild.IsEmpty || bild.Width < 20 || bild.Height < 20) return false;
                bool amRand = true;      // Erst nahe am linken Rand: In der Mitte liegt oft eine Karte oder Liste, die das Mausrad für sich nimmt.
                var uhr = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 40 && uhr.ElapsedMilliseconds < 10000; i++)
                {
                    Program.StoppPruefen();
                    var c = e.Current;
                    var b = c.BoundingRectangle;
                    if (b.IsEmpty) return false;
                    double mitte = b.Y + b.Height / 2, links = b.X + b.Width / 2;
                    if (links < bild.Left || links > bild.Right) return false;
                    if (!c.IsOffscreen && mitte > bild.Top + 4 && mitte < bild.Bottom - 4) return true;
                    bool runter = mitte > bild.Top + bild.Height / 2;
                    int rasten = (int)Math.Max(1, Math.Min(8, Math.Abs(mitte - (bild.Top + bild.Height / 2)) / 120));      // eine Raste sind rund 100 Punkte
                    Win.RadPost(hwnd, new POINT { X = (int)(bild.Left + (amRand ? Math.Max(8, bild.Width * 0.03) : bild.Width / 2)), Y = (int)(bild.Top + bild.Height / 2) }, runter ? -rasten : rasten, false);
                    bool bewegt = false;
                    double letzte = b.Y;
                    for (int ruhig = 0, k = 0; k < 16 && ruhig < 2; k++)      // warten, bis die Seite wieder steht
                    {
                        Thread.Sleep(40);
                        double hier = e.Current.BoundingRectangle.Y;
                        if (Math.Abs(hier - b.Y) > 0.5) { bewegt = true; ruhig = Math.Abs(hier - letzte) < 0.5 ? ruhig + 1 : 0; }
                        letzte = hier;
                    }
                    if (bewegt) continue;
                    if (!amRand) return false;
                    amRand = false;
                }
            }
            catch (ElementNotAvailableException) { throw; }
            catch (Exception) { Program.StoppPruefen(); }
            return false;
        }

        /// <summary>
        /// Rollt ein Element ins Bild (ohne richtung) oder die Ansicht weiter. Erst über die Rollfunktion des Programms (Liste, Seite);
        /// bietet es keine, über das Mausrad als Fensternachricht an der Stelle des Elements oder am angegebenen Punkt.
        /// </summary>
        /// <summary>Die größte sichtbare Fläche im Fenster, die sich in dieser Richtung rollen lässt. null, wenn das Programm keine nennt.</summary>
        static AutomationElement Rollflaeche(IntPtr hwnd, bool quer)
        {
            try
            {
                var wurzel = MitZeit(() => AutomationElement.FromHandle(hwnd), 3000, "Fenster öffnen");
                var bedingung = new PropertyCondition(quer ? ScrollPattern.HorizontallyScrollableProperty : ScrollPattern.VerticallyScrollableProperty, true);
                return MitZeit(() =>
                {
                    AutomationElement beste = null;
                    double flaeche = 0;
                    foreach (AutomationElement a in wurzel.FindAll(TreeScope.Element | TreeScope.Descendants, bedingung))
                    {
                        try
                        {
                            var b = a.Current.BoundingRectangle;
                            if (b.IsEmpty || a.Current.IsOffscreen) continue;
                            if (b.Width * b.Height > flaeche) { flaeche = b.Width * b.Height; beste = a; }
                        }
                        catch { }
                    }
                    return beste;
                }, 3000, "Rollbares suchen");
            }
            catch { return null; }
        }

        public static string Rollen(int nr, IntPtr fenster, string richtung, int menge, bool punkt, int x, int y)
        {
            IntPtr hwnd = fenster;
            AutomationElement e = null;
            if (nr > 0) e = Loese(nr, out hwnd);
            else
            {
                if (fenster == IntPtr.Zero) throw new Exception("Es fehlt das Ziel: nr, oder fenster + name, oder fenster allein (dann mit richtung).");
                if (string.IsNullOrEmpty(richtung)) throw new Exception("Es fehlt die Angabe richtung: Ohne sie braucht rollen ein Element (nr oder fenster + name), das ins Bild soll.");
                Win.Wach(fenster);
                Program.Ziel = fenster;
            }
            // Die Rollfunktion der Bedienschnittstelle holt manche Fenster nach vorn, Edge zum Beispiel. Ist der Nutzer im Vollbild, bleibt es beim Mausrad.
            bool leise = Win.Geschuetzt(hwnd);
            object p;
            if (string.IsNullOrEmpty(richtung))
            {
                if (leise)
                {
                    if (RadZu(e, hwnd)) return "Ins Bild gerollt (mit dem Mausrad).";
                    Win.Schutz(hwnd, "Dieses Element auf anderem Weg als mit dem Mausrad ins Bild zu rollen");
                }
                if (e.TryGetCurrentPattern(ScrollItemPattern.Pattern, out p))
                {
                    var sip = (ScrollItemPattern)p;
                    return Mach(() => sip.ScrollIntoView(), 3000) ? "Ins Bild gerollt." : "Ins Bild rollen angefordert, das Programm antwortet noch nicht.";
                }
                throw new Exception("Dieses Element kann sich nicht selbst ins Bild rollen. Mit richtung=runter oder hoch auf einer Liste oder Seite versuchen.");
            }
            string r = richtung.Trim().ToLowerInvariant();
            bool quer = r == "links" || r == "rechts" || r == "left" || r == "right";
            bool weiter = r == "runter" || r == "rechts" || r == "down" || r == "right" || r == "unten";
            if (!quer && !weiter && r != "hoch" && r != "up" && r != "rauf" && r != "oben") throw new Exception("Unbekannte richtung. Möglich: runter, hoch, links, rechts.");
            string wort = quer ? (weiter ? "rechts" : "links") : (weiter ? "runter" : "hoch");
            menge = Math.Max(1, Math.Min(menge, 20));

            // Nur das Fenster angegeben: Gemeint ist seine größte rollbare Fläche, also die Seite im Browser oder die Liste im Explorer.
            bool ganz = e == null && !punkt;
            if (ganz) e = Rollflaeche(hwnd, quer);

            // Der genaue Weg: die Rollfunktion der Liste oder Seite, in der das Element liegt. Sie sagt auch, wo die Ansicht danach steht.
            AutomationElement el = null;
            ScrollPattern sp = null;
            if (!punkt) sp = Rollbar(e, quer, out el);
            if (sp != null && !leise)
            {
                bool web = Win.IstChromium(NaechstesHandle(el, hwnd));      // Browser rollen weich und melden ihren Stand erst danach. Sofort nachgesehen, steht dort noch der alte.
                double vorher = RollStand(sp, quer);
                var betrag = weiter ? ScrollAmount.LargeIncrement : ScrollAmount.LargeDecrement;
                var uhr = System.Diagnostics.Stopwatch.StartNew();
                int gerollt = 0;
                while (gerollt < menge)
                {
                    if (!Mach(() => { if (quer) sp.ScrollHorizontal(betrag); else sp.ScrollVertical(betrag); }, 3000))
                        return "Rollen angefordert (" + wort + "), das Programm antwortet noch nicht.";
                    gerollt++;
                    if (gerollt == menge || uhr.ElapsedMilliseconds > 10000) break;      // ein langsames Programm soll den Schritt nicht minutenlang aufhalten
                    Thread.Sleep(40);
                    double hier = RollStand(sp, quer);
                    if (weiter ? hier >= 99.99 : hier >= 0 && hier <= 0.01) { gerollt = menge; break; }      // am Ende angekommen
                }
                double jetzt = web ? StandRuhig(sp, quer, vorher) : RollStand(sp, quer);
                if (Math.Abs(jetzt - vorher) < 0.01)
                {
                    Program.OhneWirkung = true;
                    return "Nicht gerollt (" + wort + "): Die Ansicht steht schon am " + (weiter ? "Ende" : "Anfang") + ", Stand " + jetzt.ToString("0") + " %.";
                }
                return "Gerollt (" + wort + "), Stand " + jetzt.ToString("0") + " %." + GanzeSeite(e, el, nr) + (gerollt < menge ? " Das Programm ist langsam: erst " + gerollt + " von " + menge + " Seiten. Für den Rest noch einmal rollen." : "");
            }

            // Sonst das Mausrad: als Nachricht an die Stelle, über der die echte Maus stehen müsste.
            POINT s, rand = default(POINT);
            bool amRand = false;
            if (e != null)
            {
                var b = e.Current.BoundingRectangle;
                if (b.IsEmpty || b.Width <= 0) throw new Exception("Hier lässt sich nichts rollen: Das Element liegt in keiner rollbaren Liste und hat keine sichtbare Fläche für das Mausrad.");
                // Ein großes Element reicht oft über das Fenster hinaus: Es zählt die Mitte des Teils, der darin liegt.
                RECT fr;
                Win.GetWindowRect(hwnd, out fr);
                b.Intersect(new System.Windows.Rect(fr.Left, fr.Top, Math.Max(0, fr.Right - fr.Left), Math.Max(0, fr.Bottom - fr.Top)));
                if (b.IsEmpty || b.Width < 1 || b.Height < 1) throw new Exception("Hier lässt sich nichts rollen: Das Element liegt gerade nicht im sichtbaren Teil des Fensters. Erst rollen ohne richtung, das holt es ins Bild.");
                s = new POINT { X = (int)(b.X + b.Width / 2), Y = (int)(b.Y + b.Height / 2) };
                amRand = ganz && sp != null && Win.IstChromium(NaechstesHandle(el, hwnd));
                rand = new POINT { X = (int)(b.X + Math.Min(b.Width / 2, Math.Max(8, b.Width * 0.03))), Y = s.Y };
            }
            else
            {
                RECT wr;
                Win.GetWindowRect(hwnd, out wr);
                s = punkt ? new POINT { X = wr.Left + x, Y = wr.Top + y } : new POINT { X = (wr.Left + wr.Right) / 2, Y = (wr.Top + wr.Bottom) / 2 };
            }
            int rasten = menge * 3;
            double davor = sp != null ? RollStand(sp, quer) : 0;
            if (amRand)
            {
                // Gemeint ist die ganze Seite. In ihrer Mitte liegt oft eine Karte oder eine eigene Liste, die das Rad für sich nähme: erst am Rand drehen.
                Win.RadPost(hwnd, rand, (quer ? weiter : !weiter) ? rasten : -rasten, quer);
                double da = StandRuhig(sp, quer, davor);
                if (Math.Abs(da - davor) >= 0.01) return "Gerollt (" + wort + ") mit dem Mausrad, " + rasten + " Rasten, Stand " + da.ToString("0") + " %.";
                if (weiter ? da >= 99.99 : da <= 0.01)
                {
                    Program.OhneWirkung = true;
                    return "Nicht gerollt (" + wort + "): Die Ansicht steht schon am " + (weiter ? "Ende" : "Anfang") + ", Stand " + da.ToString("0") + " %.";
                }
            }
            string teil = Win.RadPost(hwnd, s, (quer ? weiter : !weiter) ? rasten : -rasten, quer);
            if (sp != null)
            {
                double danach = StandRuhig(sp, quer, davor);
                if (Math.Abs(danach - davor) >= 0.01) return "Gerollt (" + wort + ") mit dem Mausrad, " + rasten + " Rasten, Stand " + danach.ToString("0") + " %.";
            }
            return "Mausrad gedreht (" + wort + ", " + rasten + " Rasten) an Fensterteil \"" + teil + "\". Ob die Ansicht folgt, zeigt lesen oder bild.";
        }
    }
}
