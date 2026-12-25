// Was hat sich im Fenster getan? Geisterhand merkt sich, was die KI von einem Fenster zuletzt gesehen hat, und meldet danach nur den Unterschied:
// neue, geänderte und verschwundene Zeilen. So muss die KI nach einem Schritt nicht das ganze Fenster neu lesen.
// Verglichen wird, was lesen zeigt (Art, Name, Wert, Zustand), nicht die Lage im Bild: Rollen allein ist keine Änderung.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Automation;

namespace Geisterhand
{
    /// <summary>Ergebnis eines Vergleichs mit dem gemerkten Stand eines Fensters.</summary>
    class Nachher
    {
        /// <summary>false = es gab nichts zum Vergleichen (Fenster nie gelesen) oder es ließ sich gerade nicht lesen.</summary>
        public bool Geprueft;
        public int Neu, Anders, Weg, Gesamt;
        /// <summary>Die Zeilen für die Antwort. null, wenn sich nichts geändert hat.</summary>
        public string Text;
        /// <summary>Das Element mit der Schreibmarke, kurz beschrieben. null, wenn keins.</summary>
        public string Fokus;
        public int Aenderungen { get { return Neu + Anders + Weg; } }

        public string Zahlen()
        {
            var t = new List<string>();
            if (Neu > 0) t.Add(Neu + " neu");
            if (Anders > 0) t.Add(Anders + " anders");
            if (Weg > 0) t.Add(Weg + " weg");
            return string.Join(", ", t);
        }
    }

    static partial class Uia
    {
        /// <summary>Eine Zeile des gemerkten Stands. Gleiche Zeilen (zwanzig Knöpfe „Löschen“) zählen zusammen.</summary>
        class Posten
        {
            public int Zahl;
            public string Typ, Name, AutoId, Bild;
        }

        /// <summary>Was die KI von einem Fenster zuletzt gesehen hat. Wird nie verändert, nur als Ganzes ersetzt.</summary>
        class Stand
        {
            public Dictionary<string, Posten> Zeilen;
            public int Anzahl;
            public long LeseMs, Wann;
        }

        /// <summary>Eine Zeile, die es im gemerkten Stand nicht gab.</summary>
        class Sicht
        {
            public Elem E;
            public int[] Pfad;
            public string In, Typ;
            public Posten Vorher;
        }

        static readonly Dictionary<IntPtr, Stand> staende = new Dictionary<IntPtr, Stand>();
        struct Spur { public ulong Hash; public long Wann, LeseMs; }
        static readonly Dictionary<IntPtr, Spur> abdruecke = new Dictionary<IntPtr, Spur>();
        // Der zuletzt gelesene Baum eines ganzen Fensters: Ein Vergleich im selben Augenblick muss nicht noch einmal lesen.
        static Elem letzterBaum;
        static IntPtr letztesFenster;
        static long letzterBaumWann, letzterBaumMs;
        const int StaendeHoechstens = 24;

        /// <summary>Woran eine Zeile wiedererkannt wird: alles, was lesen von ihr zeigt, ungekürzt. Sehr lange Texte gehen als Prüfzeichen ein.</summary>
        static string Schluessel(Elem e, string typ)
        {
            var sb = new StringBuilder(typ.Length + Math.Min(e.Name.Length, 300) + 32);
            sb.Append(typ).Append('\u0001');
            if (e.Name.Length > 300) sb.Append(e.Name, 0, 80).Append('#').Append(Pruefzeichen(e.Name)); else sb.Append(e.Name);
            if (e.Name.Length == 0) sb.Append('#').Append(e.AutoId);
            sb.Append('\u0001');
            if (e.Passwort) sb.Append('P');
            else if (e.Stand is double) sb.Append(Zahl((double)e.Stand));
            else if (e.Wert != null)
            {
                if (e.Wert.Length > 300) sb.Append(e.Wert, 0, 80).Append('#').Append(Pruefzeichen(e.Wert)); else sb.Append(e.Wert);
            }
            sb.Append('\u0001');
            if (!e.An) sb.Append('a');
            if (e.Schalter is ToggleState) sb.Append((int)(ToggleState)e.Schalter);
            if (e.Gewaehlt is bool && (bool)e.Gewaehlt) sb.Append('g');
            if (e.Klappe is ExpandCollapseState) sb.Append((ExpandCollapseState)e.Klappe == ExpandCollapseState.Expanded ? 'o' : (ExpandCollapseState)e.Klappe == ExpandCollapseState.Collapsed ? 'z' : '-');
            return sb.ToString();
        }

        /// <summary>Bereiche, deren Name bei einer neuen Zeile dazugesagt wird („in Dialog …“).</summary>
        static bool Bereich(ControlType ct)
        {
            return ct == ControlType.Window || ct == ControlType.Pane || ct == ControlType.Group || ct == ControlType.List || ct == ControlType.Table ||
                   ct == ControlType.DataGrid || ct == ControlType.Tree || ct == ControlType.Tab || ct == ControlType.ToolBar || ct == ControlType.Menu ||
                   ct == ControlType.MenuBar || ct == ControlType.ComboBox || ct == ControlType.DataItem || ct == ControlType.ListItem || ct == ControlType.TreeItem;
        }

        class Durchgang
        {
            /// <summary>Was vom alten Stand noch nicht wiedergefunden ist. null = es wird nur gezählt.</summary>
            public Dictionary<string, int> Rest;
            public Dictionary<string, Posten> Neu = new Dictionary<string, Posten>();
            public List<Sicht> Fremd = new List<Sicht>();
            public int Anzahl, FremdMehr;
            public Elem Fokus;
        }

        /// <summary>
        /// Geht den Baum durch wie lesen mit alles=true und zählt jede Zeile. Was im alten Stand nicht (mehr so oft) vorkommt, ist neu oder geändert;
        /// was dort am Ende übrig bleibt, ist verschwunden.
        /// </summary>
        static void Sammle(Elem e, List<int> pfad, string elternName, string drin, bool wurzel, Durchgang d)
        {
            ControlType ct = e.Ct;
            if (ct == ControlType.ScrollBar || ct == ControlType.Thumb) return;
            string name = e.Name;
            bool zeigen = !wurzel;
            if (zeigen)
            {
                bool leer = name.Length == 0 && string.IsNullOrEmpty(e.Wert);
                if (leer && (ct == ControlType.Pane || ct == ControlType.Group || ct == ControlType.Custom || ct == ControlType.Separator ||
                             ct == ControlType.Image || ct == ControlType.Text || ct == ControlType.ToolBar || ct == ControlType.TitleBar)) zeigen = false;
                if (ct == ControlType.Text && name == elternName) zeigen = false;
            }
            if (e.Fokus && d.Fokus == null && ct != ControlType.Document && ct != ControlType.Pane && ct != ControlType.Window) d.Fokus = e;
            if (zeigen)
            {
                d.Anzahl++;
                string typ = TypName(ct);
                string k = Schluessel(e, typ);
                Posten p;
                if (!d.Neu.TryGetValue(k, out p))
                {
                    var sb = new StringBuilder();
                    Beschreibe(sb, e, typ);
                    d.Neu[k] = p = new Posten { Typ = typ, Name = name, AutoId = e.AutoId, Bild = sb.ToString() };
                }
                p.Zahl++;
                if (d.Rest != null)
                {
                    int alt;
                    if (d.Rest.TryGetValue(k, out alt) && alt > 0) d.Rest[k] = alt - 1;
                    else if (d.Fremd.Count < 3000) d.Fremd.Add(new Sicht { E = e, Pfad = pfad.ToArray(), In = drin, Typ = typ });
                    else d.FremdMehr++;
                }
            }
            string weiter = zeigen && name.Length > 0 ? name : elternName;
            if (zeigen && name.Length > 0 && Bereich(ct)) drin = TypName(ct) + " \"" + Kurz(name, 40) + "\"";
            var kinder = e.Kinder;
            for (int i = 0; i < kinder.Length; i++)
            {
                pfad.Add(i);
                Sammle(kinder[i], pfad, weiter, drin, false, d);
                pfad.RemoveAt(pfad.Count - 1);
            }
        }

        /// <summary>Merkt sich, was die KI von diesem Fenster jetzt gesehen hat. nurWennNeu: Ein vorhandener Stand bleibt (er ist das, was die KI kennt).</summary>
        static void MerkeStand(IntPtr fenster, Elem baum, long leseMs, bool nurWennNeu)
        {
            try
            {
                lock (staende)
                {
                    Stand alt;
                    if (nurWennNeu && staende.TryGetValue(fenster, out alt)) { alt.Wann = Environment.TickCount64; return; }
                }
                var d = new Durchgang();
                Sammle(baum, new List<int>(), null, null, true, d);
                Ablegen(fenster, d, leseMs);
            }
            catch { }
        }

        static void Ablegen(IntPtr fenster, Durchgang d, long leseMs)
        {
            lock (staende)
            {
                staende[fenster] = new Stand { Zeilen = d.Neu, Anzahl = d.Anzahl, LeseMs = leseMs, Wann = Environment.TickCount64 };
                if (staende.Count <= StaendeHoechstens) return;
                foreach (var h in staende.Keys.Where(h => !Win.IsWindow(h)).ToList()) staende.Remove(h);
                while (staende.Count > StaendeHoechstens)
                    staende.Remove(staende.OrderBy(kv => kv.Value.Wann).First().Key);
            }
        }

        /// <summary>Verwirft alles, was von diesem Fenster gemerkt ist (es zeigt jetzt etwas Gesperrtes).</summary>
        public static void Vergiss(IntPtr fenster)
        {
            lock (staende) staende.Remove(fenster);
            lock (abdruecke)
            {
                abdruecke.Remove(fenster);
                if (letztesFenster == fenster) { letzterBaum = null; letztesFenster = IntPtr.Zero; }
            }
        }

        /// <summary>Kennt Geisterhand den Stand dieses Fensters? leseMs = so lange hat das Lesen zuletzt gedauert.</summary>
        public static bool StandDa(IntPtr fenster, out long leseMs)
        {
            lock (staende)
            {
                Stand s;
                bool da = staende.TryGetValue(fenster, out s);
                leseMs = da ? s.LeseMs : 0;
                if (!da) return false;
            }
            lock (abdruecke)
            {
                Spur sp;
                if (abdruecke.TryGetValue(fenster, out sp)) leseMs = sp.LeseMs;
            }
            return true;
        }

        // ---------------------------------------------------------------- Abdruck: Hat sich seit dem letzten Lesen irgendetwas bewegt?

        const ulong AbdruckAb = 14695981039346656037UL;

        static ulong Abdruck(Elem e, ulong h, bool mitMarke = true)
        {
            unchecked
            {
                const ulong mal = 1099511628211UL;
                h = (h ^ (ulong)e.Ct.Id) * mal;
                h = (h ^ (ulong)e.Name.GetHashCode()) * mal;
                if (e.Wert != null) h = (h ^ (ulong)e.Wert.GetHashCode()) * mal;
                if (e.Stand is double) h = (h ^ (ulong)((double)e.Stand).GetHashCode()) * mal;
                int z = (e.An ? 1 : 0) | (e.Verdeckt ? 2 : 0) | (mitMarke && e.Fokus ? 4 : 0) | (e.Gewaehlt is bool && (bool)e.Gewaehlt ? 8 : 0) |
                        (e.Schalter is ToggleState ? 16 << (int)(ToggleState)e.Schalter : 0) | (e.Klappe is ExpandCollapseState ? 256 << (int)(ExpandCollapseState)e.Klappe : 0);
                h = (h ^ (ulong)z) * mal;
                foreach (var k in e.Kinder) h = Abdruck(k, h, mitMarke);
                return (h ^ 0x9E37UL) * mal;
            }
        }

        /// <summary>Nach jedem Lesen eines ganzen Fensters: sein Abdruck, mit Lage im Bild und Schreibmarke. Daran zeigt sich, ob sich etwas getan hat.</summary>
        static void MerkeAbdruck(IntPtr fenster, Elem baum)
        {
            try
            {
                ulong h = Abdruck(baum, AbdruckAb);
                lock (abdruecke)
                {
                    if (abdruecke.Count > 64) abdruecke.Clear();
                    long jetzt = Environment.TickCount64;
                    // Die Lesedauer als gleitendes Mittel: Ein einzelner Ausreißer (das Programm war gerade beschäftigt) soll nichts umstellen.
                    Spur vor;
                    long dauer = abdruecke.TryGetValue(fenster, out vor) ? (vor.LeseMs + bauMs + 1) / 2 : bauMs;
                    abdruecke[fenster] = new Spur { Hash = h, Wann = jetzt, LeseMs = dauer };
                    letzterBaum = baum;
                    letztesFenster = fenster;
                    letzterBaumWann = jetzt;
                    letzterBaumMs = bauMs;
                }
            }
            catch { }
        }

        /// <summary>
        /// Prüfzeichen für alles, was das Fenster gerade zeigt, ohne die Schreibmarke (sie wandert schon durch das Bedienen).
        /// Wurde es seit diesem Zeitpunkt (Environment.TickCount64) schon ganz gelesen, gilt das. false = in dieser Zeit nicht zu lesen.
        /// </summary>
        public static bool Inhalt(IntPtr fenster, int zeitMs, long seit, out ulong inhalt)
        {
            inhalt = 0;
            Elem baum = null;
            lock (abdruecke)
                if (seit > 0 && letztesFenster == fenster && letzterBaum != null && letzterBaumWann - letzterBaumMs >= seit) baum = letzterBaum;
            try
            {
                if (baum == null)
                {
                    var uhr = System.Diagnostics.Stopwatch.StartNew();
                    if (seit > 0) Win.Wach(fenster, (uint)zeitMs, true); else Win.Wach(fenster);      // vor einem Schritt gilt die kurze Frist
                    IntPtr f;
                    baum = HoleBaum(fenster, 0, new List<int>(), (int)Math.Max(500, zeitMs - uhr.ElapsedMilliseconds), 0, out f, out _);
                }
                inhalt = Abdruck(baum, AbdruckAb, false);
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// Liest das Fenster und sagt, ob es anders aussieht als beim Lesen davor. true auch, wenn es sich nicht lesen lässt
        /// (dann lohnt kein Warten darauf). Der gemerkte Stand der KI bleibt unberührt.
        /// </summary>
        public static bool Bewegt(IntPtr fenster, int zeitMs)
        {
            Spur alt, neu;
            bool da;
            lock (abdruecke) da = abdruecke.TryGetValue(fenster, out alt);
            try
            {
                IntPtr f;
                HoleBaum(fenster, 0, new List<int>(), zeitMs, 0, out f, out _);
            }
            catch { return true; }
            lock (abdruecke) if (!abdruecke.TryGetValue(fenster, out neu)) return true;
            return !da || neu.Hash != alt.Hash;
        }

        /// <summary>
        /// Vor einem Schritt: frischt den Abdruck eines schnell lesbaren Fensters auf, wenn er älter als ein Augenblick ist.
        /// Sonst sähe eine Änderung, die schon vor dem Schritt da war (eine Uhr, ein Laufband), wie seine Wirkung aus.
        /// Nur für Fenster, die Geisterhand kennt und die sich in höchstens hoechstensMs lesen lassen.
        /// </summary>
        public static void Frisch(IntPtr fenster, long hoechstensMs)
        {
            if (fenster == IntPtr.Zero) return;
            long ms;
            if (!StandDa(fenster, out ms) || ms > hoechstensMs) return;
            Spur s;
            bool da;
            lock (abdruecke) da = abdruecke.TryGetValue(fenster, out s);
            if (da && Environment.TickCount64 - s.Wann < 150) return;
            try
            {
                IntPtr f;
                HoleBaum(fenster, 0, new List<int>(), 2000, 0, out f, out _);
            }
            catch { }
        }

        // ---------------------------------------------------------------- Vergleich

        /// <summary>Was vom alten Bild einer Zeile übrig bleibt, wenn man weglässt, was im neuen genauso steht (Art und, wenn gleich, der Name).</summary>
        static string Davor(Posten alt, Sicht neu)
        {
            string b = alt.Bild;
            if (alt.Typ == neu.Typ && b.StartsWith(alt.Typ, StringComparison.Ordinal)) b = b.Substring(alt.Typ.Length);
            if (alt.Name.Length > 0 && alt.Name == neu.E.Name)
            {
                string teil = " \"" + Kurz(alt.Name, 110) + "\"";
                if (b.StartsWith(teil, StringComparison.Ordinal)) b = b.Substring(teil.Length);
            }
            b = b.Trim();
            return b.Length == 0 ? "ohne Wert" : b;
        }

        /// <summary>
        /// Vergleicht das Fenster mit dem gemerkten Stand, merkt sich den neuen und beschreibt den Unterschied.
        /// Neue und geänderte Zeilen bekommen Nummern wie bei lesen. hoechstens = so viele Zeilen kommen in den Text.
        /// </summary>
        /// <param name="ebenGelesen">true = wurde das Fenster im selben Augenblick schon gelesen, gilt dieses Lesen.</param>
        public static Nachher Vergleich(IntPtr fenster, int hoechstens, int zeitMs, bool ebenGelesen = false)
        {
            var n = new Nachher();
            Stand alt;
            lock (staende) if (!staende.TryGetValue(fenster, out alt)) return n;
            Elem baum = null;
            long dauer = 0;
            var d = new Durchgang { Rest = new Dictionary<string, int>(alt.Zeilen.Count) };
            foreach (var kv in alt.Zeilen) d.Rest[kv.Key] = kv.Value.Zahl;
            try
            {
                if (ebenGelesen)
                    lock (abdruecke)
                        if (letztesFenster == fenster && letzterBaum != null && Environment.TickCount64 - letzterBaumWann <= 60) { baum = letzterBaum; dauer = letzterBaumMs; }
                if (baum == null)
                {
                    IntPtr f;
                    baum = HoleBaum(fenster, 0, new List<int>(), zeitMs, 0, out f, out _);
                    dauer = bauMs;
                }
                Sammle(baum, new List<int>(), null, null, true, d);
            }
            catch { return n; }
            Ablegen(fenster, d, dauer);
            n.Geprueft = true;
            n.Gesamt = d.Anzahl;
            if (d.Fokus != null) n.Fokus = TypName(d.Fokus.Ct) + " \"" + Kurz(d.Fokus.Name, 60) + "\"" + (d.Fokus.Passwort ? " (Passwortfeld)" : "");

            var weg = new List<Posten>();
            foreach (var kv in d.Rest)
                for (int i = 0; i < kv.Value && weg.Count < 3000; i++) weg.Add(alt.Zeilen[kv.Key]);
            if (d.Fremd.Count == 0 && weg.Count == 0) return n;

            // Geändert statt neu: dieselbe Kennung oder derselbe Name wie eine verschwundene Zeile, und zwar eindeutig.
            Paare(d.Fremd, weg, s => s.E.AutoId.Length > 0 ? s.Typ + "#" + s.E.AutoId : null, p => p.AutoId.Length > 0 ? p.Typ + "#" + p.AutoId : null);
            Paare(d.Fremd, weg, s => s.Vorher == null && s.E.Name.Length > 0 ? s.Typ + "\u0001" + s.E.Name : null, p => p.Name.Length > 0 ? p.Typ + "\u0001" + p.Name : null);
            // Sonst: Ist von einer Art genau eine Zeile gegangen und genau eine gekommen, ist es dieselbe mit neuem Text (ein Zähler, eine Statuszeile).
            Paare(d.Fremd, weg, s => s.Vorher == null ? s.Typ : null, p => p.Typ);

            n.Anders = d.Fremd.Count(s => s.Vorher != null);
            n.Neu = d.Fremd.Count - n.Anders + d.FremdMehr;
            n.Weg = weg.Count;

            var sb = new StringBuilder();
            int gezeigt = 0;
            // Fast alles anders (andere Seite, anderer Dialog): Dann helfen einzelne Zeilen wenig. Gezeigt wird nur, was Überschrift oder bedienbar ist.
            bool anderes = n.Aenderungen > 30 && (d.Fremd.Count + d.FremdMehr) * 5 > d.Anzahl * 3;
            var nummern = new List<int>();
            foreach (var s in d.Fremd)
            {
                if (gezeigt >= hoechstens) break;
                if (anderes && !InUebersicht(s.E)) continue;
                int nr = Refs.Neu(fenster, new List<int>(s.Pfad), Zeichen(s.E));
                nummern.Add(nr);
                sb.Append(s.Vorher != null ? "~ " : "+ ").Append(nr).Append(' ');
                Beschreibe(sb, s.E, s.Typ);
                if (s.E.Verdeckt) sb.Append(" [verdeckt]");
                if (s.Vorher != null) sb.Append(" (vorher ").Append(Davor(s.Vorher, s)).Append(')');
                else if (s.In != null) sb.Append(" (in ").Append(s.In).Append(')');
                sb.Append('\n');
                gezeigt++;
            }
            if (nummern.Count > 0) Merke(baum, nummern, 0);
            foreach (var p in weg)
            {
                if (gezeigt >= hoechstens || anderes) break;
                sb.Append("- ").Append(p.Bild).Append('\n');
                gezeigt++;
            }
            int rest = n.Aenderungen - gezeigt;
            if (anderes) sb.Append("Das Fenster zeigt weitgehend anderen Inhalt (").Append(n.Zahlen()).Append(", jetzt ").Append(d.Anzahl).Append(" Zeilen). Am besten neu lesen.\n");
            else if (rest > 0) sb.Append("… und ").Append(rest).Append(rest == 1 ? " weitere Änderung" : " weitere Änderungen").Append(". lesen zeigt das ganze Fenster.\n");
            n.Text = sb.ToString().TrimEnd('\n');
            return n;
        }

        /// <summary>Ordnet neuen Zeilen die verschwundene zu, die denselben Anker hat, wenn der auf beiden Seiten nur einmal vorkommt.</summary>
        static void Paare(List<Sicht> fremd, List<Posten> weg, Func<Sicht, string> vonNeu, Func<Posten, string> vonAlt)
        {
            if (weg.Count == 0) return;
            var alt = new Dictionary<string, Posten>();
            var doppelt = new HashSet<string>();
            foreach (var p in weg)
            {
                string k = vonAlt(p);
                if (k == null) continue;
                if (alt.ContainsKey(k)) doppelt.Add(k); else alt[k] = p;
            }
            var neu = new Dictionary<string, Sicht>();
            foreach (var s in fremd)
            {
                string k = vonNeu(s);
                if (k == null) continue;
                if (neu.ContainsKey(k)) doppelt.Add(k); else neu[k] = s;
            }
            foreach (var kv in neu)
            {
                Posten p;
                if (doppelt.Contains(kv.Key) || !alt.TryGetValue(kv.Key, out p)) continue;
                kv.Value.Vorher = p;
                weg.Remove(p);
            }
        }

        /// <summary>lesen mit geaendert=true: nur was seit dem letzten Lesen dieses Fensters neu, anders oder weg ist.</summary>
        public static string LesenGeaendert(IntPtr hwnd, int max, int zeitMs)
        {
            long ms;
            if (!StandDa(hwnd, out ms))
                return "Dieses Fenster wurde noch nicht gelesen, deshalb kommt es ganz.\n" + Lesen(hwnd, 0, null, null, false, 250, zeitMs, true);
            var n = Vergleich(hwnd, max <= 0 ? 60 : max, zeitMs);
            if (!n.Geprueft) return "Der Vergleich ging nicht, deshalb kommt das Fenster ganz.\n" + Lesen(hwnd, 0, null, null, false, 250, zeitMs, true);
            var f = Win.Info(hwnd);
            string kopf = "Fenster 0x" + hwnd.ToInt64().ToString("X") + " " + f.Prozess + " \"" + Kurz(f.Titel, 90) + "\"";
            if (n.Aenderungen == 0) return kopf + "\nSeit dem letzten Lesen hat sich nichts geändert (" + n.Gesamt + " Zeilen)." + (n.Fokus != null ? " Schreibmarke in " + n.Fokus + "." : "");
            return kopf + "\nSeit dem letzten Lesen geändert (" + n.Zahlen() + "; jetzt " + n.Gesamt + " Zeilen). + neu, ~ anders, - weg:\n" + n.Text;
        }
    }
}
