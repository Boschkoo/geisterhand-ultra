// Prüft das Schwärzen für sich allein: Was muss weg, was muss bleiben, und wie schnell geht es bei bösartig langem Text.
// Die Beispiele sind die öffentlichen Prüfnummern der Kartennetze und erfundene Schlüssel. Sie werden zusammengesetzt, damit sie so in keiner Datei stehen.
using System;
using System.Diagnostics;
using System.Text;

namespace Geisterhand
{
    /// <summary>Ersatz für die Einstellungsdatei: Hier ist das Schwärzen immer an.</summary>
    static class Einstellung
    {
        public static bool HoleSicher(string name, out string wert) { wert = null; return true; }
        public static bool Setze(string name, string wert) { return true; }
    }

    static class Pruefung
    {
        const string K = "‹Kartennummer geschwärzt›", S = "‹Zugangsschlüssel geschwärzt›";
        static int gut, schlecht;

        static void Gleich(string was, string ein, string soll)
        {
            string ist = Schwarz.Immer(ein);
            if (ist == soll) { gut++; return; }
            schlecht++;
            Console.WriteLine("FEHLER " + was + "\n   Eingabe:  " + ein + "\n   erwartet: " + soll + "\n   bekommen: " + ist);
        }

        static void Bleibt(string was, string ein) { Gleich(was, ein, ein); }

        static void Schnitt(string was, string ein, int fest, string soll)
        {
            string ist = Schwarz.OhneAngeschnittenes(ein, fest);
            if (ist == soll) { gut++; return; }
            schlecht++;
            Console.WriteLine("FEHLER " + was + "\n   Eingabe:  " + ein + "\n   erwartet: [" + soll + "]\n   bekommen: [" + ist + "]");
        }

        static int Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            string visa = "4111 1111 " + "1111 1111", eng = visa.Replace(" ", "");
            string master = "5555 5555 " + "5555 4444", amex = "3782 822463 " + "10005", diners = "3056 930902 " + "5904";
            string discover = "6011 1111 " + "1111 1117", jcb = "3530 1113 " + "3330 0000";

            // Kartennummern in jeder üblichen Schreibweise
            Gleich("Visa in Gruppen", "Karte " + visa + " Ende", "Karte " + K + " Ende");
            Gleich("Visa am Stück", eng, K);
            Gleich("Visa mit Bindestrichen", visa.Replace(' ', '-'), K);
            Gleich("Visa mit geschützten Leerzeichen", visa.Replace(' ', '\u00A0'), K);
            Gleich("Visa mit schmalen Leerzeichen", visa.Replace(' ', '\u202F'), K);
            Gleich("Mastercard", master, K);
            Gleich("American Express", amex, K);
            Gleich("Diners Club", diners, K);
            Gleich("Discover", discover, K);
            Gleich("JCB", jcb, K);
            Gleich("hinter einem Punkt", "Nr." + eng, "Nr." + K);
            Gleich("in Anführungszeichen", "\"" + visa + "\"", "\"" + K + "\"");

            // Dahinter oder davor steht noch etwas, nur durch ein Leerzeichen getrennt
            Gleich("Ablaufdatum dahinter", visa + " 12/27", K + " 12/27");
            Gleich("Prüfnummer dahinter", visa + " 123", K + " 123");
            Gleich("am Stück, Prüfnummer dahinter", eng + " 123", K + " 123");
            Gleich("Zahl davor", "1 " + visa, "1 " + K);
            Gleich("Jahr davor", "2026 " + visa + " 12", "2026 " + K + " 12");
            Gleich("American Express mit Prüfnummer", amex + " 1234", K + " 1234");
            Gleich("zwei Karten hintereinander", visa + " " + master, K + " " + K);
            Gleich("Karte zwischen Zahlen", "77 " + eng + " 88 99", "77 " + K + " 88 99");

            // Was keine Kartennummer ist, bleibt lesbar
            Bleibt("16 Ziffern ohne Kartenanfang", "1234 5678 9012 3456");
            Bleibt("16 Ziffern mit falscher Prüfziffer", "4111 1111 1111 1112");
            Bleibt("13 Ziffern (alte Visa-Länge)", "4222222222222");
            Bleibt("Telefonnummer", "+49 151 23456789");
            Bleibt("Artikelnummer", "4006381333931");
            Bleibt("Kontonummer", "DE89 3704 0044 0532 0130 00");
            Bleibt("Kontonummer, die eine Kartennummer enthält", "DE12 " + visa + " 00");
            Bleibt("Kommazahl", "3,14159265358979");
            Bleibt("Kommazahl mit Kartenziffern", "0," + eng);
            Bleibt("Zahl mit Punkt", "1." + eng);
            Bleibt("sehr lange Ziffernfolge am Stück", eng + eng);
            Bleibt("Datum und Uhrzeit", "2026-12-25 03:45:12 1234567890");
            Bleibt("kurzer Text", "4111 1111");

            // Zugangsschlüssel
            string gh = "gh" + "p_" + new string('a', 20) + "1234567890123456";
            Gleich("GitHub", "Token " + gh + " Ende", "Token " + S + " Ende");
            Gleich("GitHub, feines Token", "github" + "_pat_" + new string('B', 30) + "_" + new string('7', 30), S);
            Gleich("Anthropic und OpenAI", "sk" + "-ant-api03-" + new string('x', 20) + "9", S);
            Gleich("AWS", "AK" + "IA" + "ABCDEFGHIJKLMNOP", S);
            Gleich("Google", "AI" + "za" + new string('c', 35), S);
            Gleich("Stripe", "sk" + "_live_" + new string('d', 24), S);
            Gleich("Slack", "xo" + "xb-1234567890-abcdefghij", S);
            Gleich("Anmelde-Token", "ey" + "Jhbgcioijiuzi1ni" + ".ey" + "Jzdwiioiixmjm0nty3odkw" + ".sflkxwrjsmekkf2qt4fwpm", S);
            Gleich("Kopfzeile Bearer", "Authorization: Bearer " + new string('e', 20) + "12345", "Authorization: Bearer " + S);
            Gleich("privater Schlüssel", "vor -----BEGIN RSA PRIVATE KEY-----\nMIIE\nabcd\n-----END RSA PRIVATE KEY----- nach", "vor " + S + " nach");
            Gleich("privater Schlüssel ohne Ende", "vor -----BEGIN PRIVATE KEY-----\nMIIE\nabcd", "vor " + S);
            Gleich("Schlüssel und Karte", gh + " " + visa, S + " " + K);
            Bleibt("Wort mit sk-", "sk-spinner-fading-circle-container");
            Bleibt("Basic vor einem langen Wort", "Basic Donaudampfschifffahrtsgesellschaften");
            Bleibt("Bearer vor einem langen Wort", "Bearer Rindfleischetikettierungsueberwachung");
            Bleibt("Wort mit AKIA", "ZAKIAABCDEFGHIJKLMNOPQ");

            // Text, der hinten abgeschnitten wurde
            Schnitt("angeschnittene Karte", "abc def 4111 1111 1111 111", 4, "abc def ");
            Schnitt("angeschnittener Schlüssel", "abc def gh" + "p_abc", 4, "abc def ");
            Schnitt("letztes Wort beginnt vor der festen Stelle", "abc defghij", 6, "abc defghij");
            Schnitt("nichts vor der festen Stelle", "12 34 56 78", 6, "12 34 ");
            Schnitt("Ziffern am Ende", "abc 12 34", 0, "abc ");
            Schnitt("leer", "", 0, "");

            // Bösartig langer Text darf das Programm nicht aufhalten
            var uhr = Stopwatch.StartNew();
            var lang = new StringBuilder();
            for (int i = 0; i < 100000; i++) lang.Append("1 ");
            Schwarz.Immer(lang.ToString());
            Schwarz.Immer(new string('1', 400000));
            Schwarz.Immer("sk-" + new string('a', 400000));
            Schwarz.Immer("Bearer " + new string('-', 400000));
            lang.Clear();
            for (int i = 0; i < 60000; i++) lang.Append("eyJa.");
            Schwarz.Immer(lang.ToString());
            lang.Clear();
            for (int i = 0; i < 20000; i++) lang.Append("-----BEGIN PRIVATE KEY----- ");
            Schwarz.Immer(lang.ToString());
            lang.Clear();
            for (int i = 0; i < 50000; i++) lang.Append("4111 ");
            Schwarz.Immer(lang.ToString());
            Schwarz.OhneAngeschnittenes(new string('7', 400000), 100);
            uhr.Stop();
            if (uhr.ElapsedMilliseconds < 3000) gut++;
            else { schlecht++; Console.WriteLine("FEHLER langer Text: " + uhr.ElapsedMilliseconds + " ms"); }

            Console.WriteLine("Schwärzen: " + gut + " ok, " + schlecht + " Fehler (" + uhr.ElapsedMilliseconds + " ms für lange Texte)");
            return schlecht;
        }
    }
}
