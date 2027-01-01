// Die eine Regel für das Vollbild des Nutzers: Bei ihm wird dann nur nachgesehen, sonst nichts.
//
// Umgekehrt gebaut als früher. Bis 0.14.0 und im ersten Stand von 0.15.0 hatte jede heikle Stelle ihren eigenen Schutz, und jede vergessene Stelle
// war ein Loch: erst das Rollen, dann starten. Hier ist alles verboten, was nicht ausdrücklich in ErlaubtBeimNutzer steht. Ein neues Werkzeug ist
// also gesperrt, bis jemand es bewusst einträgt. Jeder Schritt kommt hier vorbei (Werkzeuge.Tue), auch jeder Schritt einer folge.
//
// Warum nicht „machen und den Fokus zurückgeben“: Ein Spiel im Vollbild ist nach einem Augenblick im Hintergrund schon minimiert.
// Warum nicht „machen, aber ohne Fokus“: Ob ein Programm nach vorn kommt, entscheidet es selbst. Von außen lässt sich das nicht sicher verhindern.
// Sicher ist nur ein anderer Windows-Schreibtisch, und das ist der versteckte Bildschirm. Fensternachrichten kommen von dort nicht zum Nutzer (gemessen).
// Eine Lücke kann auch er haben: Bittet ein Programm Windows, eine Mailadresse oder eine Store-App zu öffnen, geht das womöglich beim Nutzer auf.
// Ein Ordner blieb beim Messen auf dem versteckten Bildschirm (25.12.2026), Mail und Store-Apps sind nicht gemessen.
// Deshalb gilt die Umkehr dort ebenso: Im Vollbild ist nur der eigene Edge erlaubt, und darin nur, was in der Webseite bleibt.
// Seit 0.15.1 gehört der Dateidialog einer Webseite dazu (Hochladen), aber nur Dateiname, Öffnen und Abbrechen,
// und Edges Frage „Website verlassen?“, denn ohne Antwort nimmt das Fenster nichts mehr an.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace Geisterhand
{
    static class Vollbildregel
    {
        /// <summary>Nur nachsehen. Jeder Eintrag muss außerdem NurLesen sein, und tests\reihe.ps1 hält dieselbe Liste noch einmal fest.</summary>
        static readonly HashSet<string> ErlaubtBeimNutzer = new HashSet<string> { "fenster", "lesen", "text", "tabelle", "bild", "warten", "downloads" };

        /// <summary>
        /// Was schirm tut, spielt sich auf dem versteckten Bildschirm ab. Nicht dabei: anmelden, das öffnet Edge beim Nutzer, und start. Ein fremdes
        /// Programm kann schon beim Öffnen etwas an ein Programm beim Nutzer weiterreichen, und welches das tut, sieht man ihm nicht an.
        /// </summary>
        static readonly HashSet<string> ErlaubtAmSchirm = new HashSet<string> { "edge", "fenster", "bild", "aufraeumen", "aufräumen", "stop", "" };

        /// <summary>
        /// Auf dem versteckten Bildschirm bedient Geisterhand so lange nur den eigenen Edge. Grund: Mailadressen und Apps aus dem Microsoft Store
        /// öffnet nicht das Programm, in dem gedrückt wurde, sondern Windows, womöglich beim Nutzer. Ein Knopf in einem beliebigen Programm kann so etwas
        /// auslösen, ohne dass man es ihm ansieht. Im Browser sieht man es: an der Adresse des Links und daran, ob ein Knopf zur Seite gehört.
        /// </summary>
        static readonly HashSet<string> ErlaubtImEdge = new HashSet<string> { "druecken", "schreiben", "tasten", "klick", "rollen", "fensteraktion" };

        /// <summary>Wirft „Aufgeschoben“, wenn der Nutzer im Vollbild ist und dieser Schritt mehr tut als nachsehen.</summary>
        public static void Pruefe(Werkzeug w, Dictionary<string, string> p)
        {
            if (w.Name == "folge") return;      // wird Schritt für Schritt geprüft
            string aktion = null;
            if (w.Name == "schirm")
            {
                p.TryGetValue("aktion", out aktion);
                aktion = (aktion ?? "").ToLowerInvariant();
                if (ErlaubtAmSchirm.Contains(aktion)) return;
            }
            else if (w.NurLesen && ErlaubtBeimNutzer.Contains(w.Name)) return;
            string voll = Win.Vollbild();
            if (voll == null) return;
            if (Program.AmSchirm)
            {
                if (ErlaubtImEdge.Contains(w.Name))
                {
                    IntPtr ziel = Werkzeuge.ZielOderFehler(p);
                    if (EigenerEdge(ziel)) return;
                    if (ErlaubtImDateidialog.Contains(w.Name) && Dateidialog(ziel)) return;      // was darin gedrückt wird, prüft PruefeElement
                }
                throw new Exception(Anfang(voll) + "So lange bediene ich auf dem versteckten Bildschirm nur Webseiten im eigenen Edge; " + w.Name + " wurde nicht ausgeführt. " +
                                    "Andere Programme können Windows etwas öffnen lassen, und das ginge beim Nutzer auf. Lesen geht weiter. " + Spaeter);
            }
            throw new Exception(Anfang(voll) + "So lange wird bei ihm nur nachgesehen; " + w.Name + (aktion == null ? "" : " aktion=" + aktion) + " wurde nicht ausgeführt. " +
                                "Webseiten gehen sofort auf dem versteckten Bildschirm: schirm aktion=edge url=..." +
                                (AnsichtOffen() ? " Der Nutzer sieht ihn gerade auf einem seiner Bildschirme, dort kann er zuschauen. " : " ") + Spaeter);
        }

        const string Spaeter = "Sonst später erneut versuchen, wenn das Vollbild beendet ist.";

        static string Anfang(string voll) { return "Aufgeschoben (Vollbild-Schutz): Der Nutzer ist gerade im Vollbild (" + voll + "). "; }

        static bool AnsichtOffen()
        {
            try { return Win.Liste().Any(f => f.Titel == SchirmVollbild.Titel && f.Prozess == "geisterhand" && !f.Mini); } catch { return false; }
        }

        /// <summary>
        /// Der Dialog „Öffnen“, mit dem eine Webseite nach einer Datei fragt. Ohne ihn lässt sich nichts hochladen, solange der Nutzer spielt. Er liegt wie
        /// sein Edge auf dem versteckten Bildschirm. Kein klick: Ein Rechtsklick auf eine Datei bietet „Öffnen“ an, und das könnte beim Nutzer aufgehen.
        /// </summary>
        static readonly HashSet<string> ErlaubtImDateidialog = new HashSet<string> { "druecken", "schreiben", "tasten" };

        const int FeldDateiname = 1148;      // dieselbe Nummer in jedem Öffnen-Dialog von Windows; „Speichern unter“ hat sie nicht

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr dialog, int nummer);

        static bool Dateidialog(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            h = Win.GetAncestor(h, 2);
            if (Win.Klasse(h) != "#32770" || GetDlgItem(h, FeldDateiname) == IntPtr.Zero) return false;
            uint pid;
            Win.GetWindowThreadProcessId(h, out pid);
            return string.Equals(Win.ProzessName(pid), "msedge", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Im Dateidialog gehen nur das Feld „Dateiname“ und die Knöpfe „Öffnen“ und „Abbrechen“. Dateiliste, Menüs und Adressfeld bleiben gesperrt.</summary>
        static bool ImDateidialogErlaubt(AutomationElement e)
        {
            var c = e.Current;
            if (c.ControlType == ControlType.Edit) return c.AutomationId == "1148";
            return (c.ControlType == ControlType.Button || c.ControlType == ControlType.SplitButton) && (c.AutomationId == "1" || c.AutomationId == "2");
        }

        /// <summary>Edges eigene Frage vor dem Verlassen oder Neuladen einer Seite mit Eingaben, deutsch und englisch. „App öffnen?“ gehört nicht dazu.</summary>
        static readonly HashSet<string> Seitenfrage = new HashSet<string> { "Website verlassen?", "Website neu laden?", "Leave site?", "Reload site?" };

        /// <summary>Ein Browserfenster von Edge. Andere Dialoge von Windows, die Edge öffnet (Speichern unter), gehören nicht dazu: Darin lassen sich Ordner öffnen.</summary>
        static bool EigenerEdge(IntPtr h)
        {
            if (h == IntPtr.Zero || !Win.IstChromium(h)) return false;
            uint pid;
            Win.GetWindowThreadProcessId(h, out pid);
            return string.Equals(Win.ProzessName(pid), "msedge", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Direkt vor einem Druck, Klick oder enter auf dem versteckten Bildschirm: Bleibt das in der Webseite? Wirft, wenn der Nutzer im Vollbild ist und
        /// der Link woandershin zeigt als ins Web (mailto:, ms-settings: …) oder das Element zu Edge selbst gehört (Nachfrage „App öffnen?“, „Ordner öffnen“).
        /// Außerhalb der Seite sind nur die Adresszeile und die Reiter erlaubt. Lässt es sich nicht klären, bleibt der Schritt aus.
        /// </summary>
        public static void PruefeElement(AutomationElement e)
        {
            if (!Program.AmSchirm) return;
            string voll = Win.Vollbild();
            if (voll == null) return;
            string warum;
            try { warum = e == null ? "Es ließ sich nicht feststellen, worauf der Schritt trifft" : Verlaesst(e); }
            catch { warum = "Es ließ sich nicht feststellen, worauf der Schritt trifft"; }
            if (warum != null)
                throw new Exception(Anfang(voll) + warum + ", und das könnte bei ihm etwas öffnen. Es wurde nicht ausgelöst. Etwas anderes auf der Seite geht weiter. " + Spaeter);
        }

        static string Verlaesst(AutomationElement e)
        {
            var w = TreeWalker.ControlViewWalker;
            bool seite = false, reiter = false;
            string adresse = null;
            var art = e.Current.ControlType;
            var x = e;
            for (int i = 0; x != null; i++, x = w.GetParent(x))
            {
                if (i > 200) return "Es ließ sich nicht feststellen, worauf der Schritt trifft";
                var ct = x.Current.ControlType;
                if (x.Current.ClassName == "#32770" && Dateidialog((IntPtr)x.Current.NativeWindowHandle))
                    return ImDateidialogErlaubt(e) ? null : "Im Dateidialog gehen gerade nur das Feld „Dateiname“ und die Knöpfe „Öffnen“ und „Abbrechen“";
                if (ct == ControlType.TabItem) reiter = true;
                if (ct == ControlType.Window && art == ControlType.Button && Seitenfrage.Contains(x.Current.Name)) return null;      // beide Knöpfe bleiben im Browser
                if (ct != ControlType.Hyperlink && ct != ControlType.Document && !(i == 0 && ct == ControlType.Edit)) continue;
                object p;
                string wert = x.TryGetCurrentPattern(ValuePattern.Pattern, out p) ? (((ValuePattern)p).Current.Value ?? "").Trim() : "";
                string schema = Schema(wert);
                if (ct == ControlType.Document)
                {
                    if (schema != null && !Web.Contains(schema)) return "Das gehört zu Edge selbst und nicht zu einer Webseite";      // auch „Downloads“ ist innen eine Seite
                    if (schema != null) seite = true;
                }
                else if (ct == ControlType.Hyperlink && schema != null && !Web.Contains(schema) && schema != "javascript") return "Dieser Link (" + schema + ":) führt aus dem Browser hinaus";
                // Nur in der Adresszeile ist der Inhalt eine Adresse. In einem Feld der Seite darf „Betreff: …“ stehen.
                else if (ct == ControlType.Edit) adresse = schema;
            }
            if (seite) return null;
            if (art == ControlType.Edit) return adresse == null || Web.Contains(adresse) ? null : "Diese Adresse (" + adresse + ":) führt aus dem Browser hinaus";
            return reiter ? null : "Das gehört zu Edge selbst und nicht zu einer Webseite";
        }

        static readonly HashSet<string> Web = new HashSet<string> { "http", "https", "file", "about", "data", "blob" };

        /// <summary>Der Teil vor dem Doppelpunkt, klein geschrieben. null = keiner, auch bei „localhost:8080“ und „example.com:443“.</summary>
        static string Schema(string adresse)
        {
            var m = Regex.Match(adresse, @"^([A-Za-z][A-Za-z0-9+.\-]*):(?!\d+(/|$))");
            return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
        }
    }
}
