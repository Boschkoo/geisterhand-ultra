// Jede Fehlermeldung an die KI endet mit derselben Zeile: Art des Fehlers, ob der Schritt angekommen sein kann, und was jetzt sinnvoll ist.
// So muss die KI nicht raten und wiederholt nichts blind.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Geisterhand
{
    static class Fehlerhilfe
    {
        class Regel
        {
            public string Art, De, En;
            public string[] Worte;
            /// <summary>Bei dieser Art ist der Schritt selbst angekommen; nur das Ergebnis ist nicht das erwartete.</summary>
            public bool Da;
        }

        // Die erste passende Regel gilt: das Besondere steht vor dem Allgemeinen.
        static readonly Regel[] Regeln =
        {
            new Regel { Art = "erwartung_offen", Da = true, Worte = new[] { Werkzeuge.ErwartungOffen },
                        De = "Den Schritt nicht einfach wiederholen: Er ist ausgeführt. Mit lesen nachsehen, was stattdessen geschehen ist (Fehlermeldung, Rückfrage, noch am Laden), und darauf reagieren.",
                        En = "Do not simply repeat the step: it was carried out. Use lesen to see what happened instead (error message, prompt, still loading) and react to that." },
            R("nutzer_abgelehnt", "Der Nutzer will diesen Schritt nicht. Nicht umgehen und nicht auf anderem Weg versuchen. Ihm sagen, was ansteht, und auf seine Anweisung warten.", "The user does not want this step. Do not work around it or try another way. Tell them what is pending and wait for their instruction.", "Vom Nutzer abgelehnt"),
            R("rueckfrage_offen", "Nicht umgehen und nicht wiederholen, solange der Nutzer nicht da ist. Ihm sagen, welcher Schritt auf seine Freigabe wartet, und ihn um Antwort bitten. Danach denselben Schritt noch einmal schicken.", "Do not work around it, and do not repeat it while the user is away. Tell them which step is waiting for their approval and ask for an answer. Then send the same step again.", "Rückfrage ohne Antwort"),
            R("leerlauf", "Nicht noch einmal schicken. Mit lesen oder bild prüfen, ob das Ziel stimmt und was der Schritt bewirken sollte, dann einen anderen Weg nehmen (etwa klick statt druecken). Führt nichts weiter, dem Nutzer Bescheid sagen.", "Do not send it again. Use lesen or bild to check that the target is right and what the step should do, then try another way (for example klick instead of druecken). If nothing helps, tell the user.", "Leerlauf:"),
            R("angehalten", "Aufhören und den Nutzer fragen.", "Stop and ask the user.", "angehalten"),
            R("programm_haengt", "Einige Sekunden warten und denselben Schritt noch einmal versuchen. Bleibt es dabei, dem Nutzer Bescheid sagen. Das Programm nicht selbst beenden, Ungespeichertes ginge verloren.", "Wait a few seconds and try the same step again. If it stays that way, tell the user. Do not end the program yourself, unsaved work would be lost.", "Das Programm reagiert nicht"),
            R("dialog_offen", "Zuerst den genannten Dialog bearbeiten: sein Handle (0x…) als fenster nehmen, mit lesen ansehen und beantworten. Danach denselben Schritt wiederholen.", "Deal with the named dialog first: use its handle (0x…) as fenster, look at it with lesen and answer it. Then repeat the same step.", "Offener Dialog"),
            R("texterkennung_fehlt", "Mit bild ansehen, was im Fenster steht. Dem Nutzer sagen, dass sich die Texterkennung in Windows nachrüsten lässt: Einstellungen, Zeit und Sprache, Sprache und Region, bei der Sprache unter Optionen „Optische Zeichenerkennung“.", "Use bild to see what is in the window. Tell the user that text recognition can be added in Windows: Settings, Time & language, Language & region, options of the language, “Optical character recognition”.", "Texterkennung nicht verfügbar"),
            R("eintrag_fehlt", "Einen der genannten Einträge genau so als text angeben.", "Give one of the listed entries as text, exactly as shown.", "hat keinen Eintrag"),
            R("zwischenablage", "Den Text ohne einfuegen tippen (tasten mit text) oder schreiben nehmen.", "Type the text without einfuegen (tasten with text) or use schreiben.", "Zwischenablage nicht zu sichern", "Zwischenablage belegt", "Nicht eingefügt:"),
            R("ziehen_geht_nicht", "Einen Weg ohne Ziehen nehmen: Menü, Ausschneiden und Einfügen, Verschieben-Dialog. Gibt es keinen, den Nutzer bitten.", "Use a way without dragging: menu, cut and paste, a move dialog. If there is none, ask the user.", "Dieses Ziehen geht nicht", "Ziehen geht nur in Programmen"),
            R("gesperrt", "Nicht umgehen. Dem Nutzer sagen, dass das Programm gesperrt ist (seine Sperrliste oder der Grundschutz für Passwort-Manager und Wallets).", "Do not work around it. Tell the user the program is blocked (their block list or the built-in protection for password managers and wallets).", "Gesperrt:"),
            R("nur_nutzer", "Nicht umgehen. Den Nutzer bitten, das selbst zu tun.", "Do not work around it. Ask the user to do this themselves.", "Nur der Nutzer", "Passwortfeld", "Schreibmarke gerade in einem Passwort"),
            R("admin_noetig", "Den Nutzer bitten, im Geisterhand-Fenster unter „Rechte“ den Admin-Modus einzuschalten. Danach denselben Schritt wiederholen.", "Ask the user to switch on admin mode under “Permissions” in the Geisterhand window. Then repeat the same step.", "Administrator"),
            R("vollbild", "Mit Schritten weitermachen, die nur lesen, oder auf dem versteckten Bildschirm mit Webseiten arbeiten. Diesen Schritt später nachholen.", "Continue with steps that only read, or work with web pages on the hidden screen. Do this step later.", "Vollbild-Schutz"),
            R("nummer_veraltet", "Das Fenster neu lesen und die neue Nummer nehmen, oder fenster + name angeben.", "Read the window again and use the new number, or give fenster + name.", "passt nicht mehr", "kenne ich nicht", "Element gibt es nicht mehr"),
            R("mehrdeutig", "Eines der genannten Handles (0x…) als fenster angeben.", "Give one of the listed handles (0x…) as fenster.", "Mehrere Fenster passen"),
            R("fenster_fehlt", "Mit fenster die Liste holen. Startet das Programm noch: warten mit titel. Läuft es nicht: starten oder schirm aktion=start.", "Get the list with fenster. If the program is still starting: warten with titel. If it is not running: starten or schirm aktion=start.", "Kein Fenster gefunden", "gibt es nicht (mehr)", "gibt es nicht mehr", "keinen versteckten Bildschirm"),
            R("element_fehlt", "Mit lesen und suche nachsehen, wie das Element heißt. Lädt die Seite noch: warten mit fenster + suche. Vielleicht verdeckt es ein Dialog.", "Check the element's name with lesen and suche. If the page is still loading: warten with fenster + suche. A dialog may be covering it.", "Kein Element mit dem Namen"),
            R("deaktiviert", "Das Element ist ausgegraut. Erst nachsehen, was vorher ausgefüllt oder angekreuzt werden muss.", "The element is greyed out. First check what has to be filled in or ticked.", "deaktiviert"),
            R("download_laeuft", "Mit downloads aktion=warten weiter warten.", "Keep waiting with downloads aktion=warten.", "Download läuft noch"),
            R("download_fehlt", "Im Browser nachsehen: Fragt er nach dem Speicherort, warnt er vor der Datei oder wurde der Knopf nicht ausgelöst?", "Check the browser: does it ask where to save, warn about the file, or was the button not triggered?", "Kein Download"),
            R("zeit_abgelaufen", "Mit lesen nachsehen, was gerade zu sehen ist. Lädt noch etwas: mit mehr sekunden noch einmal warten. Höchstens zweimal, dann anders vorgehen.", "Check with lesen what is visible now. If something is still loading, wait again with more sekunden. At most twice, then try another way.", "Zeit abgelaufen", "nicht geantwortet"),
            R("datei_fehlt", "Pfad prüfen. Bei Programmen den vollen Pfad angeben.", "Check the path. Give the full path for programs.", "nicht gefunden", "kann die angegebene Datei nicht finden", "cannot find the file"),
            R("falsche_angabe", "Die Angaben des Werkzeugs berichtigen und noch einmal aufrufen.", "Correct the tool's parameters and call it again.", "Es fehlt", "muss eine Zahl sein", "Unbekannt", "unbekanntes Werkzeug", "keine gültige Liste", "braucht entweder", "geht nur")
        };

        static Regel R(string art, string de, string en, params string[] worte) { return new Regel { Art = art, De = de, En = en, Worte = worte }; }

        static readonly System.Text.RegularExpressions.Regex inAnfuehrung = new System.Text.RegularExpressions.Regex("\"[^\"]*\"");

        /// <summary>Hängt die Hilfszeile an eine Fehlermeldung an (einmal, auch wenn sie durch mehrere Hände geht).</summary>
        public static string Ergaenze(string text, bool vielleichtAngekommen)
        {
            text = (text ?? "").TrimEnd('\n', ' ');
            if (text.Contains("\n[Art: ") || text.Contains("\n[Kind: ")) return text;
            bool en = Sprache.Englisch;
            // Nur die Meldung selbst zählt, nicht die Namen darin und nicht die Fensterliste darunter: Sonst hieße „Kein Fenster gefunden“
            // plötzlich „Admin nötig“, bloß weil gerade ein Fenster „Administrator: PowerShell“ offen ist.
            string kern = inAnfuehrung.Replace(text.Split('\n')[0], "\"\"");
            bool offen = vielleichtAngekommen || kern.IndexOf("Ungewiss:", StringComparison.Ordinal) >= 0;
            var r = Regeln.FirstOrDefault(x => x.Worte.Any(w => kern.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0));
            string art = offen ? "ungewiss" : r != null ? r.Art : "unbekannt";
            bool da = !offen && r != null && r.Da;
            string weiter = offen ? (en ? "Do not repeat. First check with lesen or fenster what happened." : "Nicht wiederholen. Erst mit lesen oder fenster nachsehen, was passiert ist.")
                          : r != null ? (en ? r.En : r.De)
                          : (en ? "Look at the window with lesen and try another way. If the same error comes twice, tell the user." : "Das Fenster mit lesen ansehen und einen anderen Weg nehmen. Kommt derselbe Fehler zweimal, dem Nutzer Bescheid sagen.");
            return text + (en ? "\n[Kind: " + art + " | Arrived: " + (offen ? "maybe" : da ? "yes" : "no") + " | Next: " + weiter + "]"
                              : "\n[Art: " + art + " | Angekommen: " + (offen ? "vielleicht" : da ? "ja" : "nein") + " | Weiter: " + weiter + "]");
        }

        /// <summary>
        /// Die Hilfszeile gehört ans Ende der Meldung: Dort sucht die KI sie. Kam nach ihr noch etwas dazu (was sich im Fenster getan hat), rückt sie wieder nach hinten.
        /// </summary>
        public static string AnsEnde(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var zeilen = text.TrimEnd('\n').Split('\n').ToList();
            int i = zeilen.FindLastIndex(z => (z.StartsWith("[Art: ", StringComparison.Ordinal) || z.StartsWith("[Kind: ", StringComparison.Ordinal)) && z.EndsWith("]", StringComparison.Ordinal));
            if (i < 0 || i == zeilen.Count - 1) return text;
            string hilfe = zeilen[i];
            zeilen.RemoveAt(i);
            zeilen.Add(hilfe);
            return string.Join("\n", zeilen);
        }

        /// <summary>Die Namen, die dem gesuchten am nächsten kommen – damit die KI einen Tippfehler oder eine andere Sprache sofort erkennt.</summary>
        public static string Aehnlich(string gesucht, IEnumerable<string> namen, int hoechstens)
        {
            var worte = (gesucht ?? "").ToLowerInvariant().Split(new[] { ' ', '-', ',', '.', ':', '…' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 2).ToArray();
            var l = namen.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => Uia.Kurz(n, 50)).Distinct()
                         .Select((n, i) => new { n, i, p = worte.Count(w => n.ToLowerInvariant().Contains(w)) * 10 + (Nah(n, gesucht) ? 5 : 0) })
                         .OrderByDescending(x => x.p).ThenBy(x => x.i).Take(hoechstens).Select(x => "\"" + x.n + "\"").ToList();
            return l.Count == 0 ? "" : string.Join(", ", l);
        }

        static bool Nah(string a, string b)
        {
            a = (a ?? "").ToLowerInvariant(); b = (b ?? "").ToLowerInvariant();
            if (Math.Abs(a.Length - b.Length) > 2 || a.Length > 40) return false;
            var v = Enumerable.Range(0, b.Length + 1).ToArray();
            for (int i = 1; i <= a.Length; i++)
            {
                int links = v[0]; v[0] = i;
                for (int j = 1; j <= b.Length; j++) { int alt = v[j]; v[j] = Math.Min(Math.Min(v[j] + 1, v[j - 1] + 1), links + (a[i - 1] == b[j - 1] ? 0 : 1)); links = alt; }
            }
            return v[b.Length] <= 2;
        }
    }
}
