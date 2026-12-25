// Sperrliste: Programme, an die die KI nicht herankommt – weder lesen noch bedienen noch fotografieren.
// Dazu der Grundschutz: Passwort-Manager und Krypto-Wallets sind von vornherein gesperrt, auch wenn die Liste des Nutzers leer ist.
// Ein Schutz gegen Versehen und Neugier, keine Sandbox: Wer der KI eine Befehlszeile gibt, gibt ihr auch andere Wege.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Geisterhand
{
    static class Sperre
    {
        static readonly object schloss = new object();
        static string[] liste = new string[0];
        static DateTime geprueft = DateTime.MinValue, versucht = DateTime.MinValue;
        static bool gelesen;                                   // wurde die Liste in diesem Prozess schon einmal wirklich gelesen?

        /// <summary>Die Einträge, einer je Programm. Änderungen gelten in allen laufenden Geisterhand-Prozessen nach spätestens einer Sekunde.</summary>
        public static string[] Liste
        {
            get
            {
                lock (schloss)
                {
                    if ((DateTime.UtcNow - geprueft).TotalMilliseconds < 1000) return liste;
                    // Ließ sie sich noch nie lesen, wird höchstens einmal je Sekunde nachgefasst (sonst wartete jede einzelne Prüfung eine Viertelsekunde).
                    if (!gelesen && (DateTime.UtcNow - versucht).TotalMilliseconds < 1000) return liste;
                    // Lässt sich die Datei gerade nicht lesen (sie wird eben geschrieben), gilt die bisherige Liste weiter. Beim ersten Mal gibt es
                    // noch keine: dann kurz nachfassen, sonst wäre in diesem Augenblick gar nichts gesperrt.
                    for (int versuch = 0; ; versuch++)
                    {
                        string s;
                        if (Einstellung.HoleSicher("gesperrt", out s)) { liste = Zerlege(s); geprueft = DateTime.UtcNow; gelesen = true; break; }
                        if (gelesen || versuch >= 10) break;
                        Thread.Sleep(25);
                    }
                    versucht = DateTime.UtcNow;
                    return liste;
                }
            }
        }

        /// <summary>Hat sich die Liste schon einmal lesen lassen? (Eine fehlende Datei zählt als gelesen: Dann ist nichts gesperrt.)</summary>
        static bool Gelesen { get { lock (schloss) return gelesen; } }

        /// <summary>Die Liste für Prüfungen. Wirft, wenn sie sich noch nie lesen ließ: im Zweifel gesperrt statt offen.</summary>
        static string[] Sicher()
        {
            var l = Liste;
            lock (schloss)
                if (!gelesen) throw new Exception("Gesperrt: Die Einstellungen von Geisterhand lassen sich nicht lesen, deshalb ist unklar, was der Nutzer gesperrt hat. " +
                                                  "Der Nutzer soll im Geisterhand-Fenster unter „Sperrliste“ einmal auf „Speichern“ drücken.");
            return l;
        }

        public static string[] Zerlege(string s)
        {
            return (s ?? "").Split(new[] { '\r', '\n', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(Sauber).Where(x => x.Length > 0)
                            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public static void Setze(string text)
        {
            var neu = Zerlege(text);
            string soll = neu.Length == 0 ? null : string.Join("\n", neu), ist;
            // Nachlesen, ob es wirklich in der Datei steht: Nur dann gilt es auch in den anderen Geisterhand-Prozessen.
            for (int versuch = 0; versuch < 5; versuch++)
            {
                Einstellung.Setze("gesperrt", soll);
                if (Einstellung.HoleSicher("gesperrt", out ist) && ist == soll) break;
                Thread.Sleep(40);
            }
            lock (schloss) geprueft = DateTime.MinValue;       // das Fenster zeigt danach, was gespeichert ist, nicht was gewünscht war
        }

        static string Sauber(string s)
        {
            s = s.Trim().Trim('"');
            return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - 4) : s;
        }

        // ---------------------------------------------------------------- Grundschutz

        // Programme, in denen Passwörter und Schlüssel im Klartext stehen. Programmname, wie Windows ihn führt (ohne .exe).
        static readonly string[] TresorProgramme =
        {
            "1Password", "Bitwarden", "KeePass", "KeePassXC", "KeeWeb", "Dashlane", "LastPass", "NordPass", "Enpass", "RoboForm", "keeperpasswordmanager", "ProtonPass",
            "Exodus", "Electrum", "Ledger Live", "Trezor Suite"
        };

        // Dieselben als Wort im Fenstertitel: So sind auch ihre Seiten und Erweiterungen im Browser gesperrt. Bewusst nur Eigennamen:
        // Ein allgemeines Wort wie „Passwort-Manager“ sperrte sonst auch jeden Artikel darüber.
        static readonly string[] TresorTitel =
        {
            "1Password", "Bitwarden", "KeePass", "KeePassXC", "KeeWeb", "Dashlane", "LastPass", "NordPass", "Enpass", "RoboForm", "Keeper Password Manager", "Proton Pass",
            "Google Passwortmanager", "Google Password Manager", "Anmeldeinformationsverwaltung", "Credential Manager",
            "MetaMask", "Ledger Live", "Trezor Suite", "Electrum", "Phantom Wallet", "Trust Wallet", "Coinbase Wallet", "Rabby Wallet"
        };

        // Die Passwort-Seiten der Browser, an ihrer Adresse erkannt. (Gespeicherte Passwörter zeigen Edge und Chrome ohnehin erst nach einer
        // Windows-Abfrage, und die beantwortet nur der Nutzer.)
        static readonly string[] TresorAdressen =
        {
            "://password-manager", "edge://wallet", "about:logins", "passwords.google.com", "settings/passwords", "settings/autofill/passwords"
        };

        static bool grundschutz = true;
        static long grundGeprueft = long.MinValue;

        /// <summary>
        /// Sind Passwort-Manager und Krypto-Wallets von vornherein gesperrt? Vorgabe: ja. Abschalten kann das nur der Nutzer im Geisterhand-Fenster.
        /// Lässt sich die Einstellung nicht lesen, bleibt der Schutz an.
        /// </summary>
        public static bool Grundschutz
        {
            get
            {
                lock (schloss)
                {
                    long jetzt = Environment.TickCount64;
                    if (grundGeprueft != long.MinValue && jetzt - grundGeprueft < 1000) return grundschutz;
                    string s;
                    if (Einstellung.HoleSicher("grundschutz", out s)) { grundschutz = s != "aus"; grundGeprueft = jetzt; }
                    return grundschutz;
                }
            }
        }

        public static bool SetzeGrundschutz(bool an)
        {
            bool ok = Einstellung.Setze("grundschutz", an ? null : "aus");
            lock (schloss) grundGeprueft = long.MinValue;
            return ok;
        }

        /// <summary>Passwort-Manager oder Krypto-Wallet, als Programm oder als Wort im Titel?</summary>
        static bool Tresor(string prozess, string titel)
        {
            if (!Grundschutz) return false;
            prozess = prozess ?? "";
            foreach (var e in TresorProgramme)
                if (prozess.Equals(e, StringComparison.OrdinalIgnoreCase) || prozess.StartsWith(e + ".", StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var e in TresorTitel)
                if (AlsWort(titel, e)) return true;
            return false;
        }

        /// <summary>Gehört das Fenster zu einem gesperrten Programm, oder steht der Eintrag in seinem Titel (WhatsApp im Browser)?</summary>
        public static bool Gilt(string prozess, string titel)
        {
            if (Tresor(prozess, titel)) return true;
            var l = Liste;
            // Ließ sich die Liste noch nie lesen, ist unklar, was der Nutzer gesperrt hat: Dann gilt jedes Fenster als gesperrt, wie in Pruefe.
            if (!Gelesen) return true;
            if (l.Length == 0) return false;
            prozess = prozess ?? "";
            // Ist etwas gesperrt, ist auch Geisterhands eigenes Fenster tabu: Sonst könnte die KI die Liste selbst leeren.
            if (Selbst(prozess)) return true;
            foreach (var e in l)
            {
                if (prozess.Equals(e, StringComparison.OrdinalIgnoreCase) || prozess.StartsWith(e + ".", StringComparison.OrdinalIgnoreCase)) return true;
                if (AlsWort(titel, e)) return true;
            }
            return false;
        }

        static bool AlsWort(string text, string wort)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = text.IndexOf(wort, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(wort, i + 1, StringComparison.OrdinalIgnoreCase))
            {
                bool links = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
                bool rechts = i + wort.Length >= text.Length || !char.IsLetterOrDigit(text[i + wort.Length]);
                if (links && rechts) return true;
            }
            return false;
        }

        public static bool Gilt(Fenster f) { return Gilt(f.Prozess, f.Titel); }

        static readonly HashSet<string> Abfragen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "consent", "CredentialUIBroker", "LogonUI", "LockApp", "smartscreen" };
        static readonly HashSet<string> Befehlszeilen = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "cmd", "powershell", "powershell_ise", "pwsh", "WindowsTerminal", "OpenConsole", "conhost", "regedit", "bash", "wsl" };

        /// <summary>Über diese Programme ließe sich mit Admin-Rechten jedes andere starten (Neuer Task, Aufgabenplanung, Tools) oder die Windows-Abfrage abschalten.</summary>
        static readonly HashSet<string> NurAnsehen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Taskmgr", "mmc", "msconfig", "UserAccountControlSettings" };

        /// <summary>
        /// Im Admin-Prozess: Der laufende Auftrag bedient etwas (statt nur zu lesen). Geprüft wird in Pruefe, also an dem Fenster, das wirklich
        /// drankommt. So gibt es keine zweite Auslegung der Angaben, die sich austricksen ließe.
        /// </summary>
        public static volatile bool Bedient;

        static readonly string eigenerName = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "geisterhand");

        /// <summary>Geisterhand selbst, auch wenn jemand die exe umbenannt hat.</summary>
        static bool Selbst(string prozess)
        {
            return prozess != null && (prozess.StartsWith("geisterhand", StringComparison.OrdinalIgnoreCase) || prozess.Equals(eigenerName, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Test-Fenster haben die Knöpfe für Rechte nicht. Die Vollbild-Ansicht reicht Eingaben ungeprüft weiter, auch an Passwortfelder:
        /// Sie ist nur für einen Prozess offen, der selbst im Testmodus läuft.
        /// </summary>
        static bool TestFenster(string titel)
        {
            return titel == "Geisterhand (Test)" || (titel == SchirmVollbild.Titel && Environment.GetEnvironmentVariable("GEISTERHAND_ZWEIT") == "1");
        }

        const string Meldung = "Gesperrt: Dieses Programm steht auf der Sperrliste des Nutzers. Geisterhand liest und bedient es nicht. " +
                               "Keinen anderen Weg suchen. Nur der Nutzer kann das im Geisterhand-Fenster unter „Sperrliste“ ändern.";

        const string TresorMeldung = "Gesperrt: Passwort-Manager und Krypto-Wallets liest und bedient Geisterhand von vornherein nicht (Grundschutz). " +
                                     "Keinen anderen Weg suchen. Nur der Nutzer kann das im Geisterhand-Fenster unter „Sperrliste“ ändern.";

        /// <summary>Wirft, wenn das Fenster (oder das Fenster, zu dem es gehört) gesperrt ist.</summary>
        public static void Pruefe(IntPtr h)
        {
            if (h == IntPtr.Zero) return;
            // Der Desktop selbst hat auch ein Handle. Über ihn wären alle Fenster auf einmal zu lesen und zu bedienen, auch die gesperrten.
            if (Win.Klasse(h) == "#32769") throw new Exception("Gesperrt: Der ganze Desktop auf einmal geht nicht. Bitte ein einzelnes Fenster angeben.");
            // Hier gibt der Nutzer Rechte frei: Die KI darf Geisterhands eigenes Fenster nie bedienen.
            IntPtr haupt = Win.GetAncestor(h, 3);
            var eigen = Win.Info(haupt == IntPtr.Zero ? h : haupt);
            if (Selbst(eigen.Prozess) && !TestFenster(eigen.Titel))
                throw new Exception("Gesperrt: Das Geisterhand-Fenster selbst bedient nur der Nutzer.");
            // Abfragen von Windows (Admin-Rechte, Anmeldung) beantwortet immer der Nutzer.
            string prog = Win.Info(h).Prozess;
            if (Abfragen.Contains(prog) || Abfragen.Contains(eigen.Prozess))
                throw new Exception("Gesperrt: Sicherheitsabfragen von Windows beantwortet nur der Nutzer selbst.");
            // Mit Admin-Rechten wäre eine Befehlszeile der Schlüssel zu allem: dort tippt und klickt die KI nicht.
            if (Program.AmAdmin && (Befehlszeilen.Contains(prog) || Befehlszeilen.Contains(eigen.Prozess) || Win.Klasse(h) == "ConsoleWindowClass"))
                throw new Exception("Gesperrt: Befehlszeilen und die Registrierung mit Admin-Rechten bedient nur der Nutzer selbst.");
            if (Program.AmAdmin && Bedient && (NurAnsehen.Contains(prog) || NurAnsehen.Contains(eigen.Prozess)))
                throw new Exception("Gesperrt: Task-Manager, Verwaltungskonsole, Systemkonfiguration und die Einstellung der Windows-Abfrage darf die KI mit Admin-Rechten nur ansehen, nicht bedienen. " +
                                    "Über sie ließen sich beliebige Programme mit Admin-Rechten starten.");
            bool leer = Sicher().Length == 0;
            if (leer && !Grundschutz) return;
            foreach (var x in new[] { h, Win.GetAncestor(h, 2), Win.GetAncestor(h, 3) }.Distinct())
            {
                if (x == IntPtr.Zero) continue;
                var f = Win.Info(x);
                if (Tresor(f.Prozess, f.Titel)) throw new Exception(TresorMeldung);
                if (!leer && Gilt(f)) throw new Exception(Meldung);
            }
        }

        /// <summary>Gehört dieses Fenster (Menü, Klappliste, Dialog) zu einem gesperrten Fenster?</summary>
        public static bool GiltBesitzer(IntPtr h)
        {
            if (Liste.Length == 0 && Gelesen && !Grundschutz) return false;
            IntPtr b = Win.GetAncestor(h, 3);
            return b != IntPtr.Zero && b != h && Gilt(Win.Info(b));
        }

        /// <summary>Wirft, wenn dieses Programm oder diese Adresse nicht gestartet werden darf. argumente: Der Name kann auch dort stehen (cmd /c …, Browser mit Adresse).</summary>
        public static void PruefeStart(string pfad, string argumente = null)
        {
            if (string.IsNullOrWhiteSpace(pfad)) return;
            var l = Sicher();
            if (l.Length == 0 && !Grundschutz) return;
            string n = pfad.Trim().Trim('"');
            try { n = Path.GetFileNameWithoutExtension(n); } catch { }
            if (Tresor(n, pfad) || Tresor(null, argumente)) throw new Exception(TresorMeldung);
            if (Grundschutz)
                foreach (var a in TresorAdressen)
                    if (pfad.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0 || (argumente ?? "").IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0) throw new Exception(TresorMeldung);
            if (l.Length > 0 && (Gilt(n, pfad) || l.Any(e => AlsWort(argumente, e)))) throw new Exception(Meldung);
        }

        /// <summary>Für Listen, die die KI zu sehen bekommt: Titel gesperrter Fenster ausblenden.</summary>
        public static List<Fenster> Verdecke(List<Fenster> l)
        {
            if (Liste.Length > 0 || !Gelesen || Grundschutz) foreach (var f in l) if (Gilt(f)) f.Titel = "‹gesperrt›";
            return l;
        }
    }
}
