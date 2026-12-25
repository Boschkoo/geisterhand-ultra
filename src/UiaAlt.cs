// Umgang mit Programmen, die es Geisterhand schwer machen: hängende (Teilantwort statt nichts), alte (Standardaktion, klassische Auswahlfelder,
// Felder ohne Namen) und solche, die gerade auf einen Dialog warten.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using Accessibility;

namespace Geisterhand
{
    static partial class Uia
    {
        // ---------------------------------------------------------------- Teilantwort

        const int TeilBudgetMs = 8000, TeilJeMs = 1500;

        /// <summary>
        /// Zweiter Anlauf, wenn ein Fenster nicht rechtzeitig fertig wurde: Ebene für Ebene, jedes Stück mit eigener kurzer Frist. Ein Teil, der
        /// nicht antwortet, bleibt als Zeile stehen (Stumm), damit die übrigen ihren Platz und ihre Nummern behalten. null = auch so kam nichts.
        /// </summary>
        static Elem BaueTeilweise(AutomationElement start, CacheRequest ebene, out int offen)
        {
            offen = 0;
            var uhr = Stopwatch.StartNew();
            var mitFenster = ebene.Clone();
            mitFenster.Add(AutomationElement.NativeWindowHandleProperty);
            var einzeln = mitFenster.Clone();
            einzeln.TreeScope = TreeScope.Element;
            Func<AutomationElement, CacheRequest, int, AutomationElement> hole = (e, was, ms) =>
            {
                long rest = TeilBudgetMs - uhr.ElapsedMilliseconds;
                if (rest <= 50) return null;
                try { return MitZeit(() => e.GetUpdatedCache(was), (int)Math.Min(ms, rest), "Teil lesen"); } catch { return null; }
            };
            Func<AutomationElement, IntPtr> fenster = e => { var h = Angabe(e, AutomationElement.NativeWindowHandleProperty); return h is int ? (IntPtr)(int)h : IntPtr.Zero; };

            var kopf = hole(start, einzeln, 4000);
            if (kopf == null) return null;
            var wurzel = AusCache(kopf, false);
            var schlange = new Queue<Tuple<AutomationElement, Elem, IntPtr>>();
            schlange.Enqueue(Tuple.Create(start, wurzel, fenster(kopf)));
            while (schlange.Count > 0)
            {
                var s = schlange.Dequeue();
                var kinder = new List<Elem>();
                var stumm = StummeTeile(s.Item3);
                if (stumm.Count > 0)
                {
                    // Fragt man nach allen Teilen auf einmal, wartet Windows auch auf das hängende. Also Teilfenster für Teilfenster.
                    foreach (var h in Teilfensterliste(s.Item3))
                    {
                        AutomationElement da = null;
                        if (!stumm.Contains(h) && uhr.ElapsedMilliseconds < TeilBudgetMs - 50)
                        {
                            int frist = KlassischesFeld(h) ? 500 : TeilJeMs;
                            var k = MitZeitOderNull(() => AutomationElement.FromHandle(h), frist);
                            if (k != null) da = hole(k, einzeln, frist);
                        }
                        if (da == null && !stumm.Contains(h))
                        {
                            var feld = FeldDirekt(h);
                            if (feld != null) { kinder.Add(feld); continue; }
                        }
                        if (da == null) { kinder.Add(new Elem { Ct = ControlType.Pane, Name = Win.Titel(h), Stumm = true }); offen++; continue; }
                        var e = AusCache(da, false);
                        kinder.Add(e);
                        // Steckt nichts Weiteres darin, wird auch nicht danach gefragt: Die Bedienschnittstelle bliebe dabei leicht am hängenden Teil daneben stecken.
                        if (GetWindow(h, 5) == IntPtr.Zero && (Einfach.Contains(e.Ct) || Leer(h))) continue;
                        schlange.Enqueue(Tuple.Create(da, e, h));
                    }
                }
                else
                {
                    var da = hole(s.Item1, mitFenster, TeilJeMs);
                    if (da == null) { s.Item2.Stumm = true; offen++; continue; }
                    foreach (AutomationElement k in da.CachedChildren)
                    {
                        var e = AusCache(k, false);
                        kinder.Add(e);
                        schlange.Enqueue(Tuple.Create(k, e, fenster(k)));
                    }
                }
                if (kinder.Count > 0) s.Item2.Kinder = kinder.ToArray();
            }
            return wurzel.Kinder.Length == 0 ? null : wurzel;
        }

        static readonly HashSet<ControlType> Einfach = new HashSet<ControlType> { ControlType.Text, ControlType.Button, ControlType.CheckBox, ControlType.RadioButton, ControlType.Edit, ControlType.Image, ControlType.ProgressBar };

        /// <summary>Ein gewöhnliches Eingabefeld von Windows, auch in der Fassung von Windows Forms.</summary>
        static bool KlassischesFeld(IntPtr h)
        {
            string k = Win.Klasse(h);
            return k.Equals("Edit", StringComparison.OrdinalIgnoreCase) || k.IndexOf(".EDIT.", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Ein Eingabefeld ohne die Bedienschnittstelle gelesen. Hat ein Feld keinen eigenen Namen, sucht Windows ihn beim Fenster davor, und ist das
        /// gerade das hängende Teil, kommt nie eine Antwort, obwohl das Feld selbst antwortet. null = kein solches Feld, oder es antwortet auch so nicht.
        /// </summary>
        static Elem FeldDirekt(IntPtr h)
        {
            if (!KlassischesFeld(h)) return null;
            var e = new Elem { Ct = ControlType.Edit, Id = new[] { 42, (int)h }, An = IsWindowEnabled(h) };
            IntPtr n, r, zeichen;
            // Wie überall: Lässt sich nicht feststellen, ob es ein Passwortfeld ist, wird der Inhalt nicht gelesen.
            e.Passwort = Win.PasswortStil(h) || Win.SendeNachricht(h, 0x00D2, IntPtr.Zero, IntPtr.Zero, 2, 500, out zeichen) == IntPtr.Zero || zeichen != IntPtr.Zero;      // EM_GETPASSWORDCHAR
            if (Win.SendeNachricht(h, 0x000E, IntPtr.Zero, IntPtr.Zero, 2, 500, out n) == IntPtr.Zero) return null;      // WM_GETTEXTLENGTH
            if (!e.Passwort)
            {
                int max = (int)Math.Min((long)n, 100000) + 1;
                var sb = new StringBuilder(max);
                if (HoleText(h, 0x000D, (IntPtr)max, sb, 2, 500, out r) == IntPtr.Zero) return null;      // WM_GETTEXT
                e.Wert = sb.ToString();
            }
            RECT ort;
            if (Win.GetWindowRect(h, out ort) && ort.Right > ort.Left && ort.Bottom > ort.Top) e.Ort = new System.Windows.Rect(ort.Left, ort.Top, ort.Right - ort.Left, ort.Bottom - ort.Top);
            return e;
        }

        /// <summary>Sagt dieses Teilfenster selbst (über die ältere Schnittstelle, die nur das Fenster fragt), dass es keine Unterteile hat?</summary>
        static bool Leer(IntPtr h)
        {
            var n = MitZeitOderNull<object>(() =>
            {
                var iid = new Guid("618736e0-3c3d-11cf-810c-00aa00389b71");
                object o;
                if (AccessibleObjectFromWindow(h, 0xFFFFFFFC, ref iid, out o) != 0) return null;      // OBJID_CLIENT
                var a = o as IAccessible;
                return a == null ? null : (object)a.accChildCount;
            }, 1000);
            return n is int && (int)n == 0;
        }

        static T MitZeitOderNull<T>(Func<T> f, int ms) where T : class
        {
            try { return MitZeit(f, ms, "Teil lesen"); } catch { return null; }
        }

        static List<IntPtr> Teilfensterliste(IntPtr h)
        {
            var l = new List<IntPtr>();
            if (h == IntPtr.Zero) return l;
            for (IntPtr k = GetWindow(h, 5); k != IntPtr.Zero && l.Count < 2000; k = GetWindow(k, 2)) if (Win.IsWindowVisible(k)) l.Add(k);      // GW_CHILD, GW_HWNDNEXT
            return l;
        }

        /// <summary>Steckt irgendwo in diesem Fenster ein Teil, das gerade nicht antwortet? Gefragt wird je Programmfaden nur einmal.</summary>
        static bool HatStummeTeile(IntPtr h)
        {
            uint p;
            var gefragt = new HashSet<uint> { Win.GetWindowThreadProcessId(h, out p) };
            var offen = new Queue<IntPtr>();
            offen.Enqueue(h);
            for (int n = 0; offen.Count > 0 && n < 3000; n++)
                foreach (var k in Teilfensterliste(offen.Dequeue()))
                {
                    if (gefragt.Add(Win.GetWindowThreadProcessId(k, out p)) && !Win.Antwortet(k, 1500) && Win.IsWindow(k)) return true;
                    offen.Enqueue(k);
                }
            return false;
        }

        // Je Fenster: Ließ es sich trotz eines stummen Teils ganz lesen? Dann kostet die Nachfrage nur Zeit und entfällt.
        class Stumm { public bool Egal; public long Wann; }
        static readonly Dictionary<IntPtr, Stumm> stumme = new Dictionary<IntPtr, Stumm>();

        static bool StummEgal(IntPtr h)
        {
            Stumm s;
            lock (stumme) return stumme.TryGetValue(h, out s) && s.Egal;
        }

        /// <summary>Hat ein stummes Teil das Lesen eben erst aufgehalten, wird es eine Minute lang nicht noch einmal versucht.</summary>
        static bool StummUnbekannt(IntPtr h)
        {
            Stumm s;
            lock (stumme) return !stumme.TryGetValue(h, out s) || Environment.TickCount64 - s.Wann > 60000;
        }

        static void MerkeStumm(IntPtr h, bool? egal)
        {
            lock (stumme)
            {
                if (stumme.Count > 64) stumme.Clear();
                if (egal == null) stumme.Remove(h); else stumme[h] = new Stumm { Egal = egal.Value, Wann = Environment.TickCount64 };
            }
        }

        /// <summary>Teilfenster, die in einem anderen Programmfaden leben als das Fenster darum und gerade nicht antworten.</summary>
        static HashSet<IntPtr> StummeTeile(IntPtr h)
        {
            var l = new HashSet<IntPtr>();
            if (h == IntPtr.Zero) return l;
            uint p;
            uint eigen = Win.GetWindowThreadProcessId(h, out p);
            var faeden = new Dictionary<uint, bool>();
            foreach (var k in Teilfensterliste(h))
            {
                uint f = Win.GetWindowThreadProcessId(k, out p);
                if (f == eigen) continue;
                bool da;
                if (!faeden.TryGetValue(f, out da)) faeden[f] = da = Win.Antwortet(k, 400);
                if (!da) l.Add(k);
            }
            return l;
        }

        /// <summary>Liefert das Fenster außerhalb von Titelleiste und Menüzeile irgendetwas, das eine KI lesen oder bedienen könnte?</summary>
        static bool Lesbares(Elem e, bool wurzel = true)
        {
            var t = e.Ct;
            if (!wurzel)
            {
                if (t == ControlType.TitleBar || t == ControlType.MenuBar || t == ControlType.ScrollBar || t == ControlType.Thumb) return false;
                bool huelle = t == ControlType.Pane || t == ControlType.Window || t == ControlType.Group || t == ControlType.Custom || t == ControlType.Image || t == ControlType.Separator || t == ControlType.ToolBar;
                if (e.Passwort || !string.IsNullOrEmpty(e.Wert)) return true;
                if (!huelle && (e.Name.Length > 0 || t == ControlType.Edit || t == ControlType.ComboBox || t == ControlType.Document)) return true;
            }
            foreach (var k in e.Kinder) if (Lesbares(k, false)) return true;
            return false;
        }

        // ---------------------------------------------------------------- Beschriftung namenloser Felder

        static bool Namenlos(Elem e)
        {
            return e.Name.Length == 0 && !e.Verdeckt && !e.Ort.IsEmpty &&
                   (e.Ct == ControlType.Edit || e.Ct == ControlType.ComboBox || e.Ct == ControlType.Slider || e.Ct == ControlType.Spinner);
        }

        static void Sammle(Elem e, List<Elem> felder, List<Elem> texte)
        {
            if (Namenlos(e)) { felder.Add(e); return; }      // was in einem Feld steckt, beschriftet es nicht
            if (e.Ct == ControlType.Text && e.Name.Length > 0 && e.Name.Length <= 80 && !e.Verdeckt && !e.Ort.IsEmpty) texte.Add(e);
            if (e.Ct == ControlType.Button || e.Ct == ControlType.ListItem || e.Ct == ControlType.DataItem || e.Ct == ControlType.TreeItem || e.Ct == ControlType.MenuItem || e.Ct == ControlType.TabItem || e.Ct == ControlType.Hyperlink) return;
            foreach (var k in e.Kinder) Sammle(k, felder, texte);
        }

        /// <summary>
        /// Felder ohne Namen bekommen den Text, der daneben oder darüber steht. (Hat ein Programm die Beschriftung selbst angegeben, meldet Windows sie
        /// schon als Namen.) Der Name bleibt leer, das Schild steht für sich: Es ist geraten und gehört nicht zur Kennung des Elements.
        /// </summary>
        static void Beschrifte(Elem baum)
        {
            var felder = new List<Elem>();
            var texte = new List<Elem>();
            Sammle(baum, felder, texte);
            if (felder.Count == 0 || texte.Count == 0 || felder.Count > 200 || texte.Count > 3000) return;
            var paare = new List<Tuple<double, Elem, Elem>>();
            foreach (var f in felder)
                foreach (var t in texte)
                {
                    var a = f.Ort; var b = t.Ort;
                    double mitte = b.Top + b.Height / 2, weit = -1;
                    double links = a.Left - b.Right, oben = a.Top - b.Bottom;
                    if (links > -4 && links <= 220 && mitte >= a.Top - 2 && mitte <= Math.Min(a.Bottom, a.Top + 40) + 2) weit = Math.Max(0, links);
                    else if (oben > -4 && oben <= 30 && b.Left <= a.Left + 30 && b.Right > a.Left) weit = 20 + Math.Max(0, oben) * 2 + Math.Abs(a.Left - b.Left) / 4;
                    if (weit < 0) continue;
                    // Liegt ein anderes Feld dazwischen, gehört der Text zu jenem.
                    if (links > 0 && felder.Any(x => x != f && x.Ort.Left >= b.Right - 4 && x.Ort.Right <= a.Left + 4 && x.Ort.Top < mitte && x.Ort.Bottom > mitte)) continue;
                    paare.Add(Tuple.Create(weit, f, t));
                }
            var vergeben = new HashSet<Elem>();
            foreach (var p in paare.OrderBy(x => x.Item1))
            {
                if (p.Item2.Schild != null || vergeben.Contains(p.Item3)) continue;
                string s = p.Item3.Name.Trim().TrimEnd(':', '*', ' ');
                if (s.Length == 0) continue;
                p.Item2.Schild = s;
                vergeben.Add(p.Item3);
            }
        }

        // ---------------------------------------------------------------- Standardaktion alter Programme

        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h, uint teil, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object o);

        /// <summary>
        /// Programme aus der Zeit vor der heutigen Bedienschnittstelle nennen zu ihren Teilen eine „Standardaktion“ (drücken, öffnen). Sie wird ausgelöst,
        /// wenn an dieser Stelle wirklich das Element mit diesem Namen liegt. null = gibt es hier nicht.
        /// </summary>
        static string Standardaktion(IntPtr teil, POINT s, string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            IAccessible ziel = null;
            object kind = 0;
            string aktion = null;
            try
            {
                MitZeit<object>(() =>
                {
                    var iid = new Guid("618736e0-3c3d-11cf-810c-00aa00389b71");
                    object o;
                    if (AccessibleObjectFromWindow(teil, 0xFFFFFFFC, ref iid, out o) != 0) return null;      // OBJID_CLIENT
                    var a = o as IAccessible;
                    for (int i = 0; i < 12 && a != null; i++)
                    {
                        object k = 0;
                        object treffer = a.accHitTest(s.X, s.Y);
                        var tiefer = treffer as IAccessible;
                        if (tiefer != null) { a = tiefer; continue; }
                        if (treffer is int) k = treffer; else return null;
                        string n = null, w = null;
                        try { n = a.get_accName(k); } catch { }
                        try { w = a.get_accDefaultAction(k); } catch { }
                        if (!string.IsNullOrEmpty(w) && string.Equals((n ?? "").Trim(), name.Trim(), StringComparison.Ordinal)) { ziel = a; kind = k; aktion = w; }
                        return null;
                    }
                    return null;
                }, 2500, "Standardaktion suchen");
            }
            catch { return null; }
            if (ziel == null) return null;
            bool fertig = Wirk(() => ziel.accDoDefaultAction(kind), 2500);
            return "Standardaktion „" + Kurz(aktion, 40) + "“ ausgelöst." + (fertig ? "" : NochOffen);
        }

        // ---------------------------------------------------------------- Klassische Auswahlfelder

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
        static extern IntPtr HoleText(IntPtr h, uint msg, IntPtr w, StringBuilder l, uint flags, uint ms, out IntPtr r);

        static int Frage(IntPtr h, uint msg, int w)
        {
            IntPtr r;
            if (Win.SendeNachricht(h, msg, (IntPtr)w, IntPtr.Zero, 2, 2000, out r) == IntPtr.Zero) return -1;
            return (int)r.ToInt64();
        }

        /// <summary>Wählt in einem klassischen Auswahlfeld den Eintrag, der so heißt oder als einziger so anfängt. null = kein solches Feld, oder es nimmt auch freien Text an.</summary>
        static string WaehleEintrag(AutomationElement e, IntPtr hwnd, string wer, string text)
        {
            var c = e.Current;
            var h = (IntPtr)c.NativeWindowHandle;
            if (c.ControlType != ControlType.ComboBox || h == IntPtr.Zero) return null;
            string k = Win.Klasse(h).ToUpperInvariant();
            if (!k.Contains("COMBOBOX") || k.Contains("COMBOBOXEX")) return null;
            int stil = Win.GetWindowLongW(h, -16);
            bool nurListe = (stil & 3) == 3;                                                               // CBS_DROPDOWNLIST
            // Zeichnet das Programm die Einträge selbst und führt keine Texte dazu (CBS_OWNERDRAW… ohne CBS_HASSTRINGS), liefert Windows statt des Texts
            // nur eine Zahl des Programms. Dann ist hier nichts zu vergleichen: der gewöhnliche Weg.
            if ((stil & 0x30) != 0 && (stil & 0x200) == 0) return null;
            int anzahl = Frage(h, 0x0146, 0);                                                              // CB_GETCOUNT
            if (anzahl <= 0) return null;
            var alle = new List<string>();
            for (int i = 0; i < Math.Min(anzahl, 2000); i++)
            {
                int l = Frage(h, 0x0149, i);                                                               // CB_GETLBTEXTLEN
                if (l < 0 || l > 4000) return null;
                var sb = new StringBuilder(l + 2);
                IntPtr r;
                if (HoleText(h, 0x0148, (IntPtr)i, sb, 2, 2000, out r) == IntPtr.Zero) return null;        // CB_GETLBTEXT
                alle.Add(sb.ToString());
            }
            string soll = text.Trim();
            int nr = alle.FindIndex(x => x.Trim() == soll);
            if (nr < 0) nr = alle.FindIndex(x => string.Equals(x.Trim(), soll, StringComparison.OrdinalIgnoreCase));
            if (nr < 0 && nurListe && soll.Length > 0)
            {
                var an = Enumerable.Range(0, alle.Count).Where(i => alle[i].Trim().StartsWith(soll, StringComparison.OrdinalIgnoreCase)).ToList();
                if (an.Count == 1) nr = an[0];
            }
            if (nr < 0)
            {
                if (!nurListe) return null;                                                                // hier darf auch etwas Eigenes stehen
                throw new Exception(wer + " hat keinen Eintrag \"" + Kurz(text, 60) + "\". Zur Auswahl stehen: " + string.Join(", ", alle.Take(25).Select(x => "\"" + Kurz(x, 40) + "\"")) + (alle.Count > 25 ? " und " + (alle.Count - 25) + " weitere" : "") + ".");
            }
            Win.Schutz(hwnd, "Einen Eintrag in " + wer + " zu wählen");
            Program.Unterwegs = true;
            Frage(h, 0x014E, nr);                                                                          // CB_SETCURSEL
            // Das Setzen allein erfährt das Programm nicht: die Meldungen nachreichen, die eine Auswahl von Hand auslöst.
            IntPtr eltern = Win.GetParent(h);
            int id = Win.GetDlgCtrlID(h) & 0xFFFF;
            if (eltern != IntPtr.Zero)
                foreach (int was in new[] { 9, 1 }) Win.PostMessageW(eltern, 0x0111, (IntPtr)((was << 16) | id), h);      // CBN_SELENDOK, CBN_SELCHANGE
            Win.Antwortet(h, 1500);
            int ist = Frage(h, 0x0147, 0);                                                                 // CB_GETCURSEL
            if (ist == nr) return wer + " auf \"" + Kurz(alle[nr], 60) + "\" gestellt.";
            return wer + " verstellt. Achtung: Dort steht jetzt " + (ist >= 0 && ist < alle.Count ? "\"" + Kurz(alle[ist], 60) + "\"" : "nichts") + " statt \"" + Kurz(alle[nr], 60) + "\". Mit lesen prüfen.";
        }

        // ---------------------------------------------------------------- Offene Dialoge

        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint was);
        [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint faden, Win.EnumWindowsProc cb, IntPtr l);

        /// <summary>Der Dialog, auf dessen Antwort dieses Fenster gerade wartet, oder 0. Solange er offen ist, nimmt das Fenster nichts an.</summary>
        static IntPtr OffenerDialog(IntPtr fenster)
        {
            IntPtr haupt = Win.GetAncestor(fenster, 2);
            if (haupt == IntPtr.Zero) haupt = fenster;
            if (!Win.IsWindow(haupt) || IsWindowEnabled(haupt)) return IntPtr.Zero;
            IntPtr d = GetWindow(haupt, 6);                                                                // GW_ENABLEDPOPUP
            if (d != IntPtr.Zero && d != haupt && Win.IsWindowVisible(d) && IsWindowEnabled(d)) return d;
            // Ein Dialog ohne Besitzer: Er gehört zum selben Programmfaden und ist dessen einziges Fenster, das noch etwas annimmt.
            uint pid;
            uint faden = Win.GetWindowThreadProcessId(haupt, out pid);
            IntPtr da = IntPtr.Zero;
            EnumThreadWindows(faden, (h, l) =>
            {
                if (h == haupt || !Win.IsWindowVisible(h) || !IsWindowEnabled(h) || Win.GetWindowTextLengthW(h) == 0) return true;
                da = h;
                return false;
            }, IntPtr.Zero);
            return da;
        }

        static string DialogName(IntPtr d)
        {
            var f = Win.Info(d);
            return (Sperre.Gilt(f) || string.IsNullOrEmpty(f.Titel) ? "ohne Titel" : "\"" + Kurz(f.Titel, 80).Replace('"', '\'') + "\"") + " (0x" + d.ToInt64().ToString("X") + ")";
        }

        /// <summary>Wirft, wenn das Fenster auf einen Dialog wartet: Ein Klick oder Text ginge ins Leere.</summary>
        public static void OhneDialog(IntPtr fenster)
        {
            IntPtr d = OffenerDialog(fenster);
            if (d == IntPtr.Zero) return;
            throw new Exception("Offener Dialog: Das Fenster \"" + Kurz(Win.Titel(Win.GetAncestor(fenster, 2)), 60).Replace('"', '\'') + "\" nimmt nichts an, solange davor der Dialog " + DialogName(d) + " wartet. Es wurde nichts ausgeführt.");
        }
    }
}
