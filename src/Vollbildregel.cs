// Die eine Regel für das Vollbild des Nutzers: Bei ihm wird dann nur nachgesehen, sonst nichts.
//
// Umgekehrt gebaut als früher. Bis 0.14.0 und im ersten Stand von 0.15.0 hatte jede heikle Stelle ihren eigenen Schutz, und jede vergessene Stelle
// war ein Loch: erst das Rollen, dann starten. Hier ist alles verboten, was nicht ausdrücklich in ErlaubtBeimNutzer steht. Ein neues Werkzeug ist
// also gesperrt, bis jemand es bewusst einträgt. Jeder Schritt kommt hier vorbei (Werkzeuge.Tue), auch jeder Schritt einer folge.
//
// Warum nicht „machen und den Fokus zurückgeben“: Ein Spiel im Vollbild ist nach einem Augenblick im Hintergrund schon minimiert.
// Warum nicht „machen, aber ohne Fokus“: Ob ein Programm nach vorn kommt, entscheidet es selbst. Von außen lässt sich das nicht sicher verhindern.
// Sicher ist nur ein anderer Windows-Schreibtisch, und das ist der versteckte Bildschirm. Dort geht alles weiter.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Geisterhand
{
    static class Vollbildregel
    {
        /// <summary>Nur nachsehen. Jeder Eintrag muss außerdem NurLesen sein, und tests\reihe.ps1 hält dieselbe Liste noch einmal fest.</summary>
        static readonly HashSet<string> ErlaubtBeimNutzer = new HashSet<string> { "fenster", "lesen", "text", "tabelle", "bild", "warten", "downloads" };

        /// <summary>Was schirm tut, spielt sich auf dem versteckten Bildschirm ab. Nicht dabei: anmelden, das öffnet Edge beim Nutzer.</summary>
        static readonly HashSet<string> ErlaubtAmSchirm = new HashSet<string> { "edge", "start", "fenster", "bild", "aufraeumen", "aufräumen", "stop", "" };

        /// <summary>Wirft „Aufgeschoben“, wenn der Nutzer im Vollbild ist und dieser Schritt mehr tut als nachsehen.</summary>
        public static void Pruefe(Werkzeug w, Dictionary<string, string> p)
        {
            if (Program.AmSchirm || w.Name == "folge") return;      // der andere Schreibtisch; eine Folge wird Schritt für Schritt geprüft
            string aktion = null;
            if (w.Name == "schirm")
            {
                p.TryGetValue("aktion", out aktion);
                aktion = (aktion ?? "").ToLowerInvariant();
                if (ErlaubtAmSchirm.Contains(aktion) && aktion != "start") return;
            }
            else if (w.NurLesen && ErlaubtBeimNutzer.Contains(w.Name)) return;
            string voll = Win.Vollbild();
            if (voll == null) return;
            if (aktion == "start")
            {
                string pfad, ordner;
                p.TryGetValue("pfad", out pfad);
                p.TryGetValue("ordner", out ordner);
                string warum = LandetBeimNutzer(pfad, ordner);
                if (warum == null) return;
                throw new Exception(Anfang(voll) + "Dieses Programm ginge bei ihm auf statt auf dem versteckten Bildschirm (" + warum + "), deshalb startet es jetzt nicht. " +
                                    "Ein anderes Programm nehmen oder später erneut versuchen, wenn das Vollbild beendet ist.");
            }
            throw new Exception(Anfang(voll) + "So lange wird bei ihm nur nachgesehen; " + w.Name + (aktion == null ? "" : " aktion=" + aktion) + " wurde nicht ausgeführt. " +
                                "Sofort geht es auf dem versteckten Bildschirm: schirm aktion=edge url=... oder aktion=start pfad=..." +
                                (AnsichtOffen() ? " Der Nutzer sieht ihn gerade auf einem seiner Bildschirme, dort kann er zuschauen. " : " ") +
                                "Sonst später erneut versuchen, wenn das Vollbild beendet ist.");
        }

        static string Anfang(string voll) { return "Aufgeschoben (Vollbild-Schutz): Der Nutzer ist gerade im Vollbild (" + voll + "). "; }

        static bool AnsichtOffen()
        {
            try { return Win.Liste().Any(f => f.Titel == SchirmVollbild.Titel && f.Prozess == "geisterhand" && !f.Mini); } catch { return false; }
        }

        /// <summary>
        /// Manche Programme starten nicht dort, wo man sie startet: Sie reichen den Auftrag an einen laufenden Prozess oder an Windows weiter, und das
        /// Fenster geht beim Nutzer auf. Gibt den Grund zurück, null = nichts spricht dafür.
        /// </summary>
        static string LandetBeimNutzer(string pfad, string ordner)
        {
            if (string.IsNullOrWhiteSpace(pfad)) return null;      // das meldet schirm selbst
            string voll;
            if (Konsole.Ist(pfad, ordner, out voll)) return null;      // läuft in einem eigenen Textfenster auf dem versteckten Bildschirm
            string datei = Path.GetFileName((voll ?? pfad.Trim().Trim('"')).Trim());
            string name = Path.GetFileNameWithoutExtension(datei).ToLowerInvariant();
            if (name == "conhost") return null;
            if (name == "explorer" || name == "control" || name == "calc" || name == "wt") return "es gehört zu Windows und meldet sich immer dort";
            if ((voll ?? pfad).IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) >= 0 || StoreApp(name + ".exe")) return "es ist eine App aus dem Microsoft Store";
            foreach (var f in Win.Liste())
                if (string.Equals(f.Prozess, name, StringComparison.OrdinalIgnoreCase) && name != "geisterhand") return "es läuft bei ihm schon";
            return null;
        }

        /// <summary>Leitet Windows den Start dieser exe an eine Store-App um? So ist es beim Editor von Windows 11.</summary>
        static bool StoreApp(string exe)
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\" + exe))
                {
                    if (k == null) return false;
                    foreach (var n in k.GetSubKeyNames())
                        using (var u = k.OpenSubKey(n)) if (u != null && u.GetValue("AppExecutionAliasRedirect") is int i && i == 1) return true;
                }
            }
            catch { }
            return false;
        }
    }
}
