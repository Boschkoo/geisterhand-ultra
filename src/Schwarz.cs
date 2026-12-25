// Schwärzt Geheimnisse in allem, was die KI zu lesen bekommt: Zugangsschlüssel bekannter Dienste, private Schlüssel und Kartennummern.
// Steht so etwas in einem Fenster, sieht die KI nur, dass dort etwas steht, nicht was. Das gilt für jede Antwort eines Werkzeugs und für den Verlauf.
// Bilder lassen sich so nicht prüfen: Was auf einem Foto des Fensters zu lesen ist, bleibt zu lesen.
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Geisterhand
{
    static class Schwarz
    {
        const string Schluessel = "‹Zugangsschlüssel geschwärzt›";
        const string Karte = "‹Kartennummer geschwärzt›";

        // Nur Formen, die eindeutig sind: ein fester Anfang und dahinter eine lange Zeichenfolge. Gewöhnlicher Text passt darauf nicht.
        // Wo der Anfang auch in Wörtern vorkommt (sk-, Bearer, Basic), muss dahinter mindestens eine Ziffer stehen.
        static readonly Regex schluessel = new Regex(
            @"(?<![A-Za-z0-9_\-])(?:" +
            @"sk-(?=[A-Za-z_\-]*[0-9])[A-Za-z0-9_\-]{20,}" +                           // Anthropic, OpenAI, OpenRouter
            @"|gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{40,}" +              // GitHub
            @"|glpat-[A-Za-z0-9_\-]{20,}" +                                            // GitLab
            @"|xox[abposr]-[A-Za-z0-9\-]{10,}" +                                       // Slack
            @"|A(?:KIA|SIA)[0-9A-Z]{16}(?![A-Za-z0-9])" +                              // AWS
            @"|AIza[0-9A-Za-z_\-]{35}" +                                               // Google
            @"|(?:sk|rk)_(?:live|test)_[0-9A-Za-z]{16,}" +                             // Stripe
            @"|hf_[A-Za-z0-9]{30,}" +                                                  // Hugging Face
            @"|npm_[A-Za-z0-9]{36}" +                                                  // npm
            @"|SG\.[A-Za-z0-9_\-]{16,}\.[A-Za-z0-9_\-]{16,}" +                         // SendGrid
            @"|eyJ[A-Za-z0-9_\-]{8,}\.eyJ[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]{8,}" +     // Anmelde-Token (JWT)
            @")", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        static readonly Regex traeger = new Regex(@"\b(Bearer|Basic)\s+(?=[A-Za-z._~+/=\-]*[0-9])[A-Za-z0-9._~+/=\-]{24,}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        static readonly Regex privat = new Regex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?(?:-----END [A-Z ]*PRIVATE KEY-----|\z)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        // Ziffernfolgen ab 13 Ziffern, am Stück oder in Gruppen mit Leerzeichen (auch geschützten) oder Bindestrichen. Ob darin eine Kartennummer
        // steckt, entscheiden Anfang und Prüfziffer. Nicht mitten in einer Zahl beginnen: weder hinter einer Ziffer noch hinter dem Komma einer Kommazahl.
        const string Trenner = @"[ \-\u00A0\u2007\u2009\u202F]";
        static readonly Regex ziffern = new Regex(@"(?<!\d)(?<!\d[.,])\d(?:" + Trenner + @"?\d){12,}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        // Ziffern (mit Trennern) ganz am Ende eines Textes
        static readonly Regex ziffernEnde = new Regex(@"(?:\d" + Trenner + @"?)+\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        static bool an = true;
        static long geprueft = long.MinValue;
        static readonly object schloss = new object();

        /// <summary>Ist das Schwärzen eingeschaltet? Abschalten kann es nur der Nutzer im Geisterhand-Fenster. Lässt sich die Einstellung nicht lesen, bleibt es an.</summary>
        public static bool An
        {
            get
            {
                lock (schloss)
                {
                    long jetzt = Environment.TickCount64;
                    if (geprueft != long.MinValue && jetzt - geprueft < 1000) return an;
                    string s;
                    if (Einstellung.HoleSicher("schwaerzen", out s)) { an = s != "aus"; geprueft = jetzt; }
                    return an;
                }
            }
        }

        public static bool Setze(bool ein)
        {
            bool ok = Einstellung.Setze("schwaerzen", ein ? null : "aus");
            lock (schloss) geprueft = long.MinValue;
            return ok;
        }

        /// <summary>Ersetzt Zugangsschlüssel und Kartennummern im Text durch einen Hinweis, wenn der Nutzer das nicht abgestellt hat.</summary>
        public static string Mach(string text)
        {
            return string.IsNullOrEmpty(text) || text.Length < 13 || !An ? text : Immer(text);
        }

        /// <summary>Wie Mach, aber ohne Rücksicht auf die Einstellung: für Protokoll und Verlauf, wo ein Schlüssel nie etwas zu suchen hat.</summary>
        public static string Immer(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length < 13) return text;
            try
            {
                if (text.IndexOf("PRIVATE KEY", StringComparison.Ordinal) >= 0) text = privat.Replace(text, Schluessel);
                text = schluessel.Replace(text, Schluessel);
                text = traeger.Replace(text, m => m.Groups[1].Value + " " + Schluessel);
                string ganz = text;
                return ziffern.Replace(text, m => Karten(ganz, m));
            }
            // Ließ sich der Text nicht prüfen, geht er nicht ungeprüft weiter.
            catch { return "‹Text zurückgehalten: Die Prüfung auf Zugangsschlüssel ist fehlgeschlagen.›"; }
        }

        /// <summary>
        /// Für Text, der hinten abgeschnitten wurde, bevor er geschwärzt wird: nimmt das letzte, womöglich angeschnittene Stück weg (das letzte Wort
        /// und eine Ziffernfolge am Ende). Sonst bliebe von einem Schlüssel oder einer Kartennummer der Anfang stehen. Vor der Stelle fest bleibt alles.
        /// </summary>
        public static string OhneAngeschnittenes(string s, int fest)
        {
            if (string.IsNullOrEmpty(s)) return s;
            fest = Math.Max(0, Math.Min(fest, s.Length));
            int ende = s.Length, i = ende;
            while (i > fest && !char.IsWhiteSpace(s[i - 1])) i--;
            // Ein Wort, das schon vor der festen Stelle beginnt, ist so lang, dass ein Schlüssel darin auch angeschnitten erkannt wird: Es bleibt.
            if (i > fest || (i > 0 && char.IsWhiteSpace(s[i - 1]))) ende = i;
            int ab = Math.Max(fest, ende - 64);
            if (ende > ab)
            {
                try
                {
                    var m = ziffernEnde.Match(s, ab, ende - ab);
                    if (m.Success) ende = m.Index;
                }
                catch { ende = ab; }
            }
            return ende == s.Length ? s : s.Substring(0, ende);
        }

        static bool Buchstabe(char c) { return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'); }

        /// <summary>
        /// Sucht in einer Ziffernfolge Kartennummern. Die ganze Folge kann eine sein oder ein Teil davon: Hinter einer Kartennummer stehen oft
        /// Ablaufdatum oder Prüfnummer, nur durch ein Leerzeichen getrennt. Ein Teil zählt nur, wenn er wie eine Kartennummer gegliedert ist.
        /// </summary>
        static string Karten(string text, Match m)
        {
            string s = m.Value;
            var ab = new List<int>();
            var lang = new List<int>();
            int gesamt = 0;
            for (int i = 0; i < s.Length;)
            {
                if (s[i] < '0' || s[i] > '9') { i++; continue; }
                int j = i;
                while (j < s.Length && s[j] >= '0' && s[j] <= '9') j++;
                ab.Add(i);
                lang.Add(j - i);
                gesamt += j - i;
                i = j;
            }
            if (gesamt <= 19 && IstKarte(s, 0, s.Length)) return Karte;
            // Eine Kontonummer (IBAN) beginnt mit zwei Buchstaben. In ihr wird nicht nach Teilen gesucht, sonst sähe jede zehnte wie eine Karte aus.
            if (m.Index >= 2 && Buchstabe(text[m.Index - 1]) && Buchstabe(text[m.Index - 2])) return s;
            StringBuilder sb = null;
            int kopiert = 0;
            for (int g = 0; g < ab.Count; g++)
            {
                // Übliche Gliederungen: am Stück, 4-4-4-4 (dahinter vielleicht noch 3), 4-6-5, 4-6-4
                int ende = -1;
                if (lang[g] >= 14 && lang[g] <= 19) ende = g;
                else if (lang[g] == 4 && g + 2 < ab.Count)
                {
                    if (lang[g + 1] == 4 && lang[g + 2] == 4 && g + 3 < ab.Count && lang[g + 3] == 4) ende = g + 3;
                    else if (lang[g + 1] == 6 && (lang[g + 2] == 5 || lang[g + 2] == 4)) ende = g + 2;
                }
                if (ende < 0) continue;
                bool karte = IstKarte(s, ab[g], ab[ende] + lang[ende]);
                if (!karte && ende == g + 3 && g + 4 < ab.Count && lang[g + 4] == 3)
                {
                    ende = g + 4;
                    karte = IstKarte(s, ab[g], ab[ende] + lang[ende]);
                }
                if (!karte) continue;
                if (sb == null) sb = new StringBuilder();
                sb.Append(s, kopiert, ab[g] - kopiert).Append(Karte);
                kopiert = ab[ende] + lang[ende];
                g = ende;
            }
            return sb == null ? s : sb.Append(s, kopiert, s.Length - kopiert).ToString();
        }

        /// <summary>
        /// Kartennummer? Länge und Anfang müssen zu einem der großen Kartennetze passen, und die Prüfziffer muss stimmen.
        /// 13 Ziffern zählen nicht mehr: Solche Karten gibt es nicht mehr, wohl aber Telefonnummern und Artikelnummern dieser Länge.
        /// </summary>
        static bool IstKarte(string s, int von, int bis)
        {
            var z = new int[19];
            int n = 0;
            for (int i = von; i < bis; i++)
            {
                char c = s[i];
                if (c < '0' || c > '9') continue;
                if (n == 19) return false;
                z[n++] = c - '0';
            }
            if (n < 14) return false;
            int zwei = z[0] * 10 + z[1], vier = zwei * 100 + z[2] * 10 + z[3];
            bool netz = (z[0] == 4 && (n == 16 || n == 19))                                         // Visa
                     || (n == 16 && ((zwei >= 51 && zwei <= 55) || (vier >= 2221 && vier <= 2720)))    // Mastercard
                     || (n == 15 && (zwei == 34 || zwei == 37))                                        // American Express
                     || (n == 16 && (vier == 6011 || zwei == 65 || (vier >= 3528 && vier <= 3589)))    // Discover, JCB
                     || (n == 14 && (zwei == 36 || zwei == 38 || (vier >= 3000 && vier <= 3059)));     // Diners Club
            if (!netz) return false;
            int summe = 0;
            for (int i = n - 1, k = 0; i >= 0; i--, k++)
            {
                int d = z[i];
                if (k % 2 == 1) { d *= 2; if (d > 9) d -= 9; }
                summe += d;
            }
            return summe % 10 == 0;
        }
    }
}
