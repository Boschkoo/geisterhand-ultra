// Was hat sich nach einem Schritt geändert? Für die KI in wenigen Zeilen: neues Fenster, geschlossenes Fenster, neuer Titel, Feld mit der Schreibmarke,
// und – wenn sie das Fenster schon gelesen hat – welche Zeilen darin neu, anders oder weg sind. So muss sie nicht nach jedem Klick blind neu lesen.
// Gewartet wird nur so lange wie nötig: Sobald die Wirkung zu sehen ist, geht es weiter. Zeigt sich nichts, bleibt es bei der bisherigen Geduld.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace Geisterhand
{
    /// <summary>Was ein Schritt bewirkt hat. Ungeprueft ist ein eigener Zustand: Er ist weder ein Beleg für noch gegen eine Wirkung.</summary>
    enum Wirkstand { Ungeprueft, Nichts, Bewirkt }

    class Lage
    {
        Dictionary<IntPtr, string> fenster;

        /// <summary>Nach Danach: Es hat sich sichtbar etwas getan (Fenster, Titel oder Inhalt).</summary>
        public bool Wirkung;
        /// <summary>Nach Danach: Der Inhalt des Fensters wurde verglichen. Nur dann besagt „keine Wirkung“ etwas.</summary>
        public bool Verglichen;
        /// <summary>Nach Danach: Hat der Schritt etwas bewirkt? Daran zählt die Leerlauf-Bremse.</summary>
        public Wirkstand Stand = Wirkstand.Ungeprueft;

        // Kommt derselbe Schritt noch einmal, wird sein Fenster direkt davor und danach ganz gelesen, gleich wie lange das dauert.
        const int WiederholungMs = 5000;
        bool wiederholt, vorabDa;
        IntPtr vorabFenster;
        ulong vorabInhalt;

        /// <summary>Länger als das wartet Danach nie darauf, dass sich etwas zeigt.</summary>
        const int Hoechstens = 350;
        /// <summary>
        /// Bis zu dieser Lesedauer wird der Inhalt eines Fensters nach einem Schritt verglichen. Das kostet einmal Lesen, erspart der KI aber meist
        /// ein eigenes lesen samt Hin- und Rückweg. Darüber dauerte jeder Schritt zu lange.
        /// </summary>
        const int VergleichBis = 800;
        /// <summary>Bis zu dieser Lesedauer wird mehrmals nachgesehen, ob sich schon etwas getan hat.</summary>
        const int Flink = 120;

        static List<Fenster> Hole()
        {
            // Auf dem versteckten Bildschirm zählt nur, was dort liegt; beim Nutzer nur, was bei ihm liegt.
            return Program.AmSchirm ? Win.Liste() : Win.ListeHier();
        }

        public static Lage Vorher()
        {
            try { return new Lage { fenster = Hole().ToDictionary(f => f.H, f => f.Titel) }; } catch { return null; }
        }

        /// <summary>
        /// Vor einem Schritt, der schon einmal lief, ohne dass eine Wirkung bekannt ist: merkt sich, was das Fenster unmittelbar davor zeigt.
        /// Der gemerkte Stand der KI taugt dafür nicht: Darin fehlte noch, was sich seit dem letzten Vergleich ohne diesen Schritt geändert hat.
        /// </summary>
        public void VorWiederholung(IntPtr ziel)
        {
            wiederholt = true;
            if (ziel == IntPtr.Zero) return;
            try
            {
                vorabFenster = Haupt(ziel);
                Sperre.Pruefe(vorabFenster);
                vorabDa = Uia.Inhalt(vorabFenster, WiederholungMs, 0, out vorabInhalt);
                fenster = Hole().ToDictionary(f => f.H, f => f.Titel);      // was während des Lesens aufging, war nicht dieser Schritt
            }
            catch { vorabDa = false; }
        }

        static IntPtr Haupt(IntPtr ziel)
        {
            IntPtr haupt = Win.GetAncestor(ziel, 2);
            return haupt == IntPtr.Zero ? ziel : haupt;
        }

        /// <summary>Fenster, die seit Vorher dazugekommen sind und zum bedienten Programm gehören.</summary>
        List<Fenster> Neue(List<Fenster> jetzt, IntPtr haupt, uint pid)
        {
            var l = new List<Fenster>();
            foreach (var f in jetzt)
            {
                if (fenster.ContainsKey(f.H)) continue;
                // Beim Nutzer können nebenher eigene Fenster aufgehen: dort nur melden, was zum bedienten Programm gehört.
                if (!Program.AmSchirm && f.Pid != pid && Win.GetAncestor(f.H, 3) != haupt) continue;
                l.Add(f);
            }
            return l;
        }

        /// <summary>Wartet, bis sich etwas zeigt, und beschreibt es. null, wenn es nichts zu sagen gibt.</summary>
        public string Danach(IntPtr ziel, string werkzeug)
        {
            if (ziel == IntPtr.Zero) return null;
            long beginn = Environment.TickCount64;
            try
            {
                uint pid;
                Win.GetWindowThreadProcessId(ziel, out pid);
                IntPtr haupt = Haupt(ziel);
                var teile = new List<string>();
                var uhr = Stopwatch.StartNew();
                bool web = Win.HatBrowser(haupt);
                long leseMs = 0;
                // Verglichen wird nur, wenn die KI das Fenster kennt und es sich zügig lesen lässt.
                bool vergleichen = werkzeug != "fensteraktion" && Uia.StandDa(haupt, out leseMs) && leseMs < VergleichBis;
                bool flink = vergleichen && leseMs <= Flink;
                Nachher n = null;
                int ruhig = 0;
                long blick = 45, blickEnde = 0;
                bool bewegt = false, gesehen = false;
                // Neue Fenster, geschlossenes Fenster, neuer Titel: Das kostet fast nichts und wird deshalb laufend nachgesehen.
                Action fenstersicht = () =>
                {
                    teile.Clear();
                    var jetzt = Hole();
                    foreach (var f in Sperre.Verdecke(Neue(jetzt, haupt, pid)))
                        teile.Add("neues Fenster 0x" + f.H.ToInt64().ToString("X") + " " + f.Prozess + " \"" + Uia.Kurz(f.Titel, 80) + "\"");
                    string alt;
                    var hier = jetzt.FirstOrDefault(f => f.H == haupt);
                    if (fenster.TryGetValue(haupt, out alt))
                    {
                        if (hier == null && !Win.IsWindow(haupt)) teile.Add("das Fenster ist zu");
                        else if (hier != null && hier.Titel != alt) teile.Add("Titel jetzt \"" + (Sperre.Gilt(hier) ? "‹gesperrt›" : Uia.Kurz(hier.Titel, 80)) + "\"");
                    }
                };
                while (true)
                {
                    fenstersicht();
                    long ms = uhr.ElapsedMilliseconds;
                    if (teile.Count > 0 || ms >= Hoechstens || gesehen) break;
                    if (flink)
                    {
                        // Schnell lesbare Fenster: immer wieder kurz nachsehen. Hat sich etwas bewegt und steht es beim nächsten Blick still,
                        // ist die Wirkung da. Bewegt es sich weiter (eine Seite baut sich auf), bleibt es bei der vollen Geduld.
                        if (ms >= blick)
                        {
                            if (Uia.Bewegt(haupt, 2000)) bewegt = true;
                            else if (bewegt) { gesehen = true; continue; }
                            blick = uhr.ElapsedMilliseconds + 40;
                        }
                    }
                    else if (vergleichen && n == null)
                    {
                        // Langsam lesbare Fenster: einmal vergleichen, sobald das Programm den Schritt abgearbeitet hat (es antwortet wieder zügig).
                        ruhig = web || Win.Antwortet(haupt, 60) ? ruhig + 1 : 0;
                        if ((ruhig >= 3 && ms >= 40) || ms >= 150)
                        {
                            n = Uia.Vergleich(haupt, 12, 2000);
                            blickEnde = uhr.ElapsedMilliseconds;
                            if (!n.Geprueft) vergleichen = false;
                            else if (n.Aenderungen > 0) { fenstersicht(); break; }      // während des Lesens kann ein Fenster aufgegangen sein
                        }
                    }
                    Thread.Sleep(15);
                }
                Wirkung = teile.Count > 0;
                bool da = Win.IsWindow(haupt);
                // Zeigt das Fenster jetzt etwas Gesperrtes (der Schritt hat eine Seite von der Sperrliste oder einen Passwort-Manager geöffnet),
                // kommt von seinem Inhalt nichts zur KI, auch später nicht als „weg“: Es wird nicht mehr gelesen, der gemerkte Stand verworfen.
                bool tabu = false;
                if (da) { try { tabu = Sperre.Gilt(Win.Info(haupt)); } catch { tabu = true; } }
                if (tabu)
                {
                    Uia.Vergiss(haupt);
                    Wirkung = true;
                    Stand = Wirkstand.Bewirkt;
                    return (teile.Count == 0 ? "Danach: " : "Danach: " + string.Join("; ", teile.Take(5)) + ". ") + "Das Fenster zeigt jetzt etwas Gesperrtes, sein Inhalt wird nicht gelesen.";
                }
                // Zeigte der erste Blick nichts, zählt der Stand am Ende der Wartezeit. Hat schon der erste Blick fast so lange gedauert
                // (ein Fenster, das sich langsam lesen lässt), gilt er: Ein zweiter verdoppelte nur die Wartezeit.
                if (vergleichen && da && (n == null || (n.Aenderungen == 0 && blickEnde < 250))) n = Uia.Vergleich(haupt, 12, 2000, true);
                if (n != null && !n.Geprueft) n = null;
                // Bei einer Wiederholung entscheidet allein der Blick unmittelbar davor und danach. Reicht die Zeit dafür nicht, bleibt es offen.
                bool nachgesehen = false, gleich = false, dasselbe = wiederholt && vorabDa && vorabFenster == haupt;
                if (dasselbe && da)
                {
                    ulong jetzt;
                    nachgesehen = Uia.Inhalt(haupt, WiederholungMs, beginn, out jetzt);
                    gleich = nachgesehen && jetzt == vorabInhalt;
                    if (nachgesehen && n == null)
                    {
                        n = Uia.Vergleich(haupt, 12, 2000, true);      // schon gelesen: Dann erfährt die KI auch, was sich geändert hat
                        if (!n.Geprueft) n = null;
                    }
                }
                Stand = Wirkung ? Wirkstand.Bewirkt
                      : nachgesehen ? (gleich ? Wirkstand.Nichts : Wirkstand.Bewirkt)
                      : n == null ? Wirkstand.Ungeprueft
                      : n.Aenderungen == 0 ? Wirkstand.Nichts
                      : wiederholt ? Wirkstand.Ungeprueft : Wirkstand.Bewirkt;      // eine Änderung, die auch älter sein kann, belegt bei einer Wiederholung nichts
                if (da && werkzeug != "fensteraktion" && werkzeug != "rollen")
                {
                    // Wurde das Fenster eben gelesen, steht das Feld mit der Schreibmarke schon fest.
                    string m = n != null ? n.Fokus : Uia.Marke(haupt, 500);
                    if (m != null) teile.Add("Schreibmarke in " + m);
                }
                string kopf = teile.Count == 0 ? null : "Danach: " + string.Join("; ", teile.Take(5)) + ".";
                string inhalt = null;
                if (n != null)
                {
                    Verglichen = true;
                    if (n.Aenderungen > 0)
                    {
                        Wirkung = true;
                        inhalt = "Im Fenster geändert seit dem letzten Lesen (" + n.Zahlen() + "). + neu, ~ anders, - weg:\n" + n.Text;
                    }
                    else if (werkzeug != "rollen") inhalt = "Im Fenster hat sich nichts Lesbares geändert.";
                }
                if (kopf == null) return inhalt;
                return inhalt == null ? kopf : kopf + "\n" + inhalt;
            }
            catch { return null; }
        }

        /// <summary>
        /// Zwischen zwei Schritten einer Folge: dem Programm Zeit geben, den Schritt zu verarbeiten, aber keine Millisekunde mehr als nötig.
        /// Klassische Programme: bis sie wieder zügig antworten. Webseiten: bis sich der Inhalt bewegt hat, höchstens so lange wie bisher.
        /// </summary>
        public static void Zwischen(IntPtr ziel)
        {
            if (ziel == IntPtr.Zero) return;
            try
            {
                IntPtr haupt = Haupt(ziel);
                if (!Win.IsWindow(haupt)) return;
                var uhr = Stopwatch.StartNew();
                if (!Win.HatBrowser(haupt))
                {
                    int ruhig = 0;
                    while (uhr.ElapsedMilliseconds < 300 && Win.IsWindow(haupt))
                    {
                        ruhig = Win.Antwortet(haupt, 60) ? ruhig + 1 : 0;
                        if (ruhig >= 3 && uhr.ElapsedMilliseconds >= 25) return;
                        Thread.Sleep(10);
                    }
                    return;
                }
                long leseMs;
                if (!Uia.StandDa(haupt, out leseMs) || leseMs > Flink) { Thread.Sleep(Hoechstens); return; }
                Thread.Sleep(40);
                bool bewegt = false;
                while (uhr.ElapsedMilliseconds < Hoechstens)
                {
                    // Erst wenn sich etwas getan hat und es danach still steht, ist der Schritt verarbeitet.
                    if (Uia.Bewegt(haupt, 2000)) bewegt = true;
                    else if (bewegt) return;
                    Thread.Sleep(40);
                }
            }
            catch { }
        }

        /// <summary>
        /// Vor einem Schritt ohne Namenssuche: der Stand eines schnell lesbaren Fensters, kurz bevor der Schritt läuft.
        /// Nur daran lässt sich danach sagen, ob sich durch den Schritt etwas bewegt hat. (Mit name liest die Suche das Fenster ohnehin.)
        /// </summary>
        public static void Frisch(IntPtr ziel)
        {
            if (ziel == IntPtr.Zero) return;
            try
            {
                IntPtr haupt = Haupt(ziel);
                Sperre.Pruefe(haupt);      // ein gesperrtes Fenster wird auch dafür nicht gelesen
                Uia.Frisch(haupt, Flink);
            }
            catch { }
        }

        // ---------------------------------------------------------------- Erwartung

        /// <summary>Steht der Text gerade in einem Fenstertitel, im bedienten Fenster oder in einem Fenster, das seit Vorher aufgegangen ist?</summary>
        public bool Steht(IntPtr ziel, string text)
        {
            var alle = Hole();
            foreach (var f in alle)
                if (!Sperre.Gilt(f) && f.Titel != null && f.Titel.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            var orte = new List<IntPtr>();
            IntPtr haupt = ziel == IntPtr.Zero ? IntPtr.Zero : Haupt(ziel);
            uint pid = 0;
            if (haupt != IntPtr.Zero && Win.IsWindow(haupt)) { orte.Add(haupt); Win.GetWindowThreadProcessId(haupt, out pid); }
            foreach (var f in Neue(alle, haupt, pid)) if (orte.Count < 4 && f.H != haupt) orte.Add(f.H);
            foreach (var h in orte)
            {
                try
                {
                    Sperre.Pruefe(h);
                    if (Uia.Zaehle(h, text, null, 3000) > 0) return true;
                }
                catch { }
            }
            return false;
        }

        /// <summary>
        /// Prüft die Erwartung eines Schritts: Der Text soll danach da sein (oder, wenn weg, verschwunden). Wartet bis zu sekunden darauf.
        /// vorher = so war es schon vor dem Schritt. erfuellt = false heißt: Der Schritt lief, aber das Erwartete ist nicht eingetreten.
        /// </summary>
        public string Erwarte(IntPtr ziel, string text, bool weg, bool vorher, int sekunden, out bool erfuellt)
        {
            string was = "\"" + Uia.Kurz(text, 60) + "\"";
            var uhr = Stopwatch.StartNew();
            bool jetzt;
            int pause = 40;
            while (true)
            {
                Program.StoppPruefen();
                jetzt = Steht(ziel, text);
                if (jetzt != weg || uhr.Elapsed.TotalSeconds >= sekunden) break;
                Thread.Sleep(pause);
                if (pause < 250) pause += 40;
            }
            string dauer = uhr.Elapsed.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture) + " s";
            erfuellt = jetzt != weg;
            if (!erfuellt)
                return Werkzeuge.ErwartungOffen + " " + was + (weg ? " ist nach " + dauer + " immer noch da." : " ist nach " + dauer + " nicht erschienen.") +
                       " Der Schritt selbst wurde ausgeführt.";
            // Stand es schon vorher so da, beweist es nichts.
            if (vorher != weg)
                return "Erwartung: " + was + (weg ? " war schon vor dem Schritt nicht da." : " stand schon vor dem Schritt da.") + " Ob der Schritt gewirkt hat, zeigt das nicht.";
            return "Erwartung erfüllt: " + was + (weg ? " ist weg." : " ist da.");
        }
    }
}
