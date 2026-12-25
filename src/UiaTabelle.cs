// Tabellen als Tabellen: Zeilen und Spalten statt einer Zeile je Zelle.
// Erkannt wird eine Tabelle an ihrem Aufbau im gelesenen Baum (Zeilen mit Zellen), nicht an einer Auskunft des Programms: Das geht in einem Zug
// und gilt für Webseiten, Datei-Listen und klassische Tabellen gleich.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Automation;

namespace Geisterhand
{
    static partial class Uia
    {
        class Raster
        {
            public Elem Tabelle;
            public List<string> Kopf = new List<string>();
            public List<Elem> Zeilen = new List<Elem>();
            /// <summary>Weg von der Tabelle zu jeder Zeile (eine oder zwei Ebenen).</summary>
            public List<int[]> Wege = new List<int[]>();
            public int Spalten;
            /// <summary>Viele gleichförmige Zeilen: Dann zeigt lesen nur die Größe, den Inhalt liefert tabelle.</summary>
            public bool Gross;
        }

        /// <summary>Ab so vielen Zeilen zeigt lesen eine Tabelle nur noch als eine Zeile.</summary>
        const int TabelleZuAb = 15;

        static bool ZeilenArt(ControlType ct)
        {
            return ct == ControlType.DataItem || ct == ControlType.ListItem || ct == ControlType.Custom || ct == ControlType.TreeItem;
        }

        static List<Elem> Zellen(Elem zeile)
        {
            var l = new List<Elem>(zeile.Kinder.Length);
            foreach (var k in zeile.Kinder) if (k.Ct != ControlType.ScrollBar && k.Ct != ControlType.Thumb) l.Add(k);
            return l;
        }

        static int NamenZahl(Elem e, int hoechstens)
        {
            var l = new List<string>();
            Namen(e, l, hoechstens);
            return l.Count;
        }

        /// <summary>Der Text einer Zelle: ihr Wert, sonst ihr Name, sonst was in ihr steht.</summary>
        static string ZellText(Elem c)
        {
            if (c.Passwort) return "‹Passwort›";
            string t = !string.IsNullOrEmpty(c.Wert) ? c.Wert : c.Name;
            if (string.IsNullOrEmpty(t))
            {
                var l = new List<string>();
                Namen(c, l, 4);
                t = string.Join(" ", l);
            }
            if (c.Schalter is ToggleState) t = ((ToggleState)c.Schalter == ToggleState.On ? "[x]" : "[ ]") + (t.Length > 0 ? " " + t : "");
            return Kurz(t, 80).Replace('|', '¦');
        }

        /// <summary>Ist dieses Element eine Tabelle? null, wenn nicht: eine einfache Liste ohne Spalten ist keine.</summary>
        static Raster AlsRaster(Elem e)
        {
            var ct = e.Ct;
            if (ct != ControlType.Table && ct != ControlType.DataGrid && ct != ControlType.List) return null;
            var r = new Raster { Tabelle = e };
            for (int i = 0; i < e.Kinder.Length; i++)
            {
                var k = e.Kinder[i];
                if (k.Ct == ControlType.Header)
                {
                    foreach (var h in Zellen(k)) r.Kopf.Add(ZellText(h));
                    continue;
                }
                if (k.Ct == ControlType.Group && k.Kinder.Length > 0 && k.Kinder.All(x => ZeilenArt(x.Ct)))
                {
                    // Zeilengruppe: Kopf und Rumpf einer Webtabelle oder die Gruppen einer Liste.
                    for (int j = 0; j < k.Kinder.Length; j++)
                        if (k.Kinder[j].Kinder.Length > 0) { r.Zeilen.Add(k.Kinder[j]); r.Wege.Add(new[] { i, j }); }
                    continue;
                }
                if (ZeilenArt(k.Ct) && k.Kinder.Length > 0) { r.Zeilen.Add(k); r.Wege.Add(new[] { i }); }
            }
            if (r.Zeilen.Count == 0) return null;
            // Die Spaltenzahl ist die, die die meisten Zeilen haben.
            var zahlen = r.Zeilen.Select(z => Zellen(z).Count).ToList();
            r.Spalten = zahlen.GroupBy(x => x).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).First().Key;
            if (ct == ControlType.List && r.Spalten < 2) return null;
            // Die erste Zeile ist der Kopf, wenn sie nur aus Kopfzellen besteht.
            if (r.Kopf.Count == 0)
            {
                var erste = Zellen(r.Zeilen[0]);
                if (erste.Count > 0 && erste.All(z => z.Kopf))
                {
                    r.Kopf.AddRange(erste.Select(ZellText));
                    r.Zeilen.RemoveAt(0);
                    r.Wege.RemoveAt(0);
                    if (r.Zeilen.Count == 0) return null;
                }
            }
            int passend = zahlen.Count(x => x == r.Spalten);
            r.Gross = r.Zeilen.Count >= TabelleZuAb && r.Spalten >= 2 && passend * 5 >= zahlen.Count * 4 &&
                      NamenZahl(e, r.Zeilen.Count * r.Spalten * 3 + 2) <= r.Zeilen.Count * r.Spalten * 3;      // Zellen voller Bedienelemente sind ein Seitenraster, keine Daten
            return r;
        }

        class RasterFund { public Raster R; public int[] Pfad; }

        static void SucheRaster(Elem e, List<int> pfad, List<RasterFund> funde)
        {
            if (funde.Count >= 12) return;
            var r = AlsRaster(e);
            if (r != null) { funde.Add(new RasterFund { R = r, Pfad = pfad.ToArray() }); return; }      // Tabellen in Tabellen bleiben Teil der äußeren
            for (int i = 0; i < e.Kinder.Length; i++)
            {
                pfad.Add(i);
                SucheRaster(e.Kinder[i], pfad, funde);
                pfad.RemoveAt(pfad.Count - 1);
            }
        }

        /// <summary>
        /// Eine Tabelle als Tabelle: je Zeile die Nummer der Zeile (zum Bedienen) und ihre Zellen.
        /// unter = Nummer der Tabelle oder eines Bereichs, in dem sie liegt; sonst wird die erste Tabelle des Fensters genommen.
        /// </summary>
        public static string Tabelle(IntPtr hwnd, int unter, int ab, int max, int zeitMs)
        {
            var basis = new List<int>();
            IntPtr fenster;
            AutomationElement vater;
            var baum = HoleBaum(hwnd, unter, basis, zeitMs, 6, out fenster, out vater);
            if (unter <= 0) MerkeStand(fenster, baum, bauMs, true);
            var funde = new List<RasterFund>();
            SucheRaster(baum, new List<int>(), funde);
            if (funde.Count == 0)
                throw new Exception(unter > 0 ? "Unter dieser Nummer liegt keine Tabelle. Die Nummer der Tabelle selbst angeben (in lesen steht dort [Tabelle: …]), oder nur fenster: dann kommt die erste Tabelle des Fensters."
                                              : "In diesem Fenster ist keine Tabelle zu finden. Mit lesen nachsehen, wie der Inhalt aufgebaut ist.");
            var f = funde[0];
            var r = f.R;
            if (ab < 1) ab = 1;
            if (max <= 0) max = 50;
            max = Math.Min(max, 500);
            int ende = Math.Min(r.Zeilen.Count, ab - 1 + max);

            var sb = new StringBuilder();
            var kopfZeile = new StringBuilder();
            Beschreibe(kopfZeile, r.Tabelle, "Tabelle");
            sb.Append(kopfZeile).Append(" im Fenster 0x").Append(fenster.ToInt64().ToString("X")).Append(": ")
              .Append(r.Zeilen.Count).Append(r.Zeilen.Count == 1 ? " Zeile, " : " Zeilen, ").Append(r.Spalten).Append(r.Spalten == 1 ? " Spalte" : " Spalten");
            if (ab > r.Zeilen.Count) return sb.Append(". Ab Zeile ").Append(ab).Append(" gibt es nichts mehr.").ToString();
            if (ab > 1 || ende < r.Zeilen.Count) sb.Append(", gezeigt ").Append(ab).Append(" bis ").Append(ende);
            sb.Append(".\n");

            sb.Append("Nr");
            for (int s = 0; s < Math.Max(r.Spalten, r.Kopf.Count); s++)
                sb.Append(" | ").Append(s < r.Kopf.Count && r.Kopf[s].Length > 0 ? r.Kopf[s] : "Spalte " + (s + 1));
            sb.Append('\n');

            var nummern = new List<int>();
            for (int i = ab - 1; i < ende; i++)
            {
                var weg = new List<int>(basis);
                weg.AddRange(f.Pfad);
                weg.AddRange(r.Wege[i]);
                int nr = Refs.Neu(fenster, weg, Zeichen(r.Zeilen[i]));
                nummern.Add(nr);
                sb.Append(nr);
                foreach (var z in Zellen(r.Zeilen[i])) sb.Append(" | ").Append(ZellText(z));
                if (r.Zeilen[i].Gewaehlt is bool && (bool)r.Zeilen[i].Gewaehlt) sb.Append(" [gewählt]");
                sb.Append('\n');
            }
            Merke(baum, nummern, unter, vater);
            if (ende < r.Zeilen.Count) sb.Append("… ").Append(r.Zeilen.Count - ende).Append(" weitere Zeilen: mit ab=").Append(ende + 1).Append(" weiterlesen.\n");
            sb.Append("Die Nummer vorn steht für die ganze Zeile (druecken, klick). Einzelne Zellen: lesen unter=<Nummer der Zeile>.");
            if (funde.Count > 1) sb.Append("\nIm Fenster gibt es ").Append(funde.Count).Append(" Tabellen, das ist die erste. Für eine andere ihre Nummer aus lesen angeben.");
            sb.Append(Geladen(fenster, basis, f, r));
            return sb.ToString();
        }

        /// <summary>
        /// Lange Listen laden nur die Zeilen, die gerade zu sehen sind. Sagt das Programm, wie viele es insgesamt sind, steht das dabei.
        /// </summary>
        static string Geladen(IntPtr fenster, List<int> basis, RasterFund f, Raster r)
        {
            try
            {
                var weg = new List<int>(basis);
                weg.AddRange(f.Pfad);
                int zeilen = MitZeit(() =>
                {
                    var stationen = new List<AutomationElement>();
                    var el = Gehe(AutomationElement.FromHandle(fenster), weg.ToArray(), Zeichen(r.Tabelle), stationen);
                    object p;
                    if (el == null || !el.TryGetCurrentPattern(GridPattern.Pattern, out p)) return -1;
                    return ((GridPattern)p).Current.RowCount;
                }, 1500, "Tabellengröße");
                int da = r.Zeilen.Count + (r.Kopf.Count > 0 ? 1 : 0);
                if (zeilen > da + 1)
                    return "\nDas Programm nennt " + zeilen + " Zeilen, geladen sind erst " + r.Zeilen.Count + ". Weitere kommen mit rollen richtung=runter.";
            }
            catch { }
            return "";
        }
    }
}
