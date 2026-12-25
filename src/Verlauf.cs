// Der Verlauf: jeder Schritt als eine Zeile (JSON), damit das Fenster ihn verständlich anzeigen kann.
// Dazu die Einstellungen des Nutzers (Fensterlage, Zustimmung zu Fehlerberichten).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;

namespace Geisterhand
{
    static class Verlauf
    {
        public static string Datei { get { return Path.Combine(Program.Ordner, "verlauf.jsonl"); } }

        /// <summary>Woher die Aufträge kommen: "mcp" (KI-Anschluss) oder "cli" (Kommandozeile).</summary>
        public static string Quelle = "cli";

        static readonly object sperre = new object();
        static int zaehler;

        public static void Schreibe(string werkzeug, Dictionary<string, string> p, IntPtr ziel, bool ok, long ms, string ergebnis, string technik, string teil)
        {
            try
            {
                var o = new JsonObject();
                o["t"] = DateTime.Now.ToString("yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture);
                o["w"] = werkzeug;
                var po = new JsonObject();
                foreach (var kv in p)
                {
                    if (kv.Key == "datei" || kv.Key == "werkzeug") continue;
                    string v = kv.Value ?? "";
                    // Inhalte, die getippt oder gesetzt werden, kommen nie in den Verlauf – nur ihre Länge.
                    po[kv.Key] = kv.Key == "text" || kv.Key == "schritte" ? "(" + v.Length + " Zeichen)" : Uia.Kurz(Program.OhneGeheimes(kv.Key, v), 120);
                }
                o["p"] = po;
                if (ziel != IntPtr.Zero && Win.IsWindow(ziel))
                {
                    var f = Win.Info(ziel);
                    // Der Titel eines gesperrten Fensters steht auch hier nicht (warten findet solche Fenster am Programmnamen).
                    bool tabu;
                    try { tabu = Sperre.Gilt(f); } catch { tabu = true; }
                    o["prog"] = f.Prozess ?? "";
                    o["titel"] = tabu ? "‹gesperrt›" : Uia.Kurz(f.Titel, 100);
                    o["kl"] = f.Klasse ?? "";
                }
                o["ok"] = ok;
                o["ms"] = ms;
                string vermerk = Program.Vermerk;
                Program.Vermerk = null;
                o["erg"] = Kurz(werkzeug, ergebnis, ok) + (vermerk != null ? " (" + vermerk + ")" : "");
                if (!string.IsNullOrEmpty(technik)) o["tech"] = technik;
                if (teil != null) o["teil"] = teil;
                o["q"] = Quelle;
                string zeile = o.ToJsonString(Werkzeuge.JsonOpt) + "\n";
                lock (sperre)
                {
                    if (zaehler++ % 200 == 0) Program.Begrenze(Datei, 8000000);
                    for (int versuch = 0; versuch < 4; versuch++)
                    {
                        try { File.AppendAllText(Datei, zeile, new UTF8Encoding(false)); return; }
                        catch (IOException) { Thread.Sleep(15); }
                    }
                }
            }
            catch { }
        }

        static string Schnitt(string s, int max)
        {
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }

        /// <summary>
        /// Nimmt aus einer Antwort die Zeilen heraus, die Fensterinhalt zeigen (was nach einem Schritt neu, anders oder weg ist).
        /// Im Verlauf bleibt nur stehen, wie viel sich geändert hat.
        /// </summary>
        static string OhneInhalt(string e)
        {
            const string kopf = "Im Fenster geändert";
            if (e.IndexOf(kopf, StringComparison.Ordinal) < 0) return e;
            var sb = new StringBuilder();
            bool drin = false;
            foreach (var zeile in e.Replace("\r", "").Split('\n'))
            {
                if (zeile.StartsWith(kopf, StringComparison.Ordinal))
                {
                    int i = zeile.IndexOf(')');
                    sb.Append(i > 0 ? zeile.Substring(0, i + 1) + "." : kopf + ".").Append('\n');
                    drin = true;
                    continue;
                }
                if (drin && (zeile.StartsWith("+ ", StringComparison.Ordinal) || zeile.StartsWith("~ ", StringComparison.Ordinal) || zeile.StartsWith("- ", StringComparison.Ordinal) ||
                             zeile.StartsWith("… und ", StringComparison.Ordinal) || zeile.StartsWith("Das Fenster zeigt weitgehend", StringComparison.Ordinal))) continue;
                drin = false;
                sb.Append(zeile).Append('\n');
            }
            return sb.ToString().TrimEnd('\n');
        }

        /// <summary>Was von einer Antwort in Verlauf und Protokoll stehen darf: was getan wurde, aber kein gelesener Inhalt und kein Schlüssel.</summary>
        public static string Kurz(string werkzeug, string ergebnis, bool ok)
        {
            try { return Schwarz.Immer(Kurzfassung(werkzeug, OhneInhalt(ergebnis ?? ""), ok)); }
            catch { return ok ? "" : "Fehler"; }
        }

        /// <summary>Was vom Ergebnis im Verlauf bleibt: bei gelesenen Inhalten nur die Menge, nie der Inhalt selbst.</summary>
        static string Kurzfassung(string w, string e, bool ok)
        {
            e = e.Replace("\r", "").Trim('\n', ' ');
            string[] z = e.Split('\n');
            if (w == "folge") return FolgeKurz(z);
            if (ok)
                switch (w)
                {
                    case "lesen":
                        if (e.Contains("Nichts gefunden.")) return "Nichts gefunden.";
                        if (e.Contains("keine lesbaren Elemente")) return "Das Fenster liefert keine lesbaren Elemente.";
                        return Math.Max(0, z.Length - 1) + " Zeilen gelesen";
                    case "fenster":
                        return e.StartsWith("Keine Fenster") ? e : z.Length + " Fenster";
                    case "tabelle":
                        return Math.Max(0, z.Length - 1) + " Zeilen gelesen";
                    case "text":
                        return e.Length + " Zeichen gelesen";
                    case "warten":
                        return Schnitt(OhneListen(z), 160);
                }
            return Schnitt(OhneListen(z), 400);
        }

        // Diese Zeilen hängt Geisterhand selbst an eine Antwort an. Sie gehören nicht zu einer Liste davor.
        static readonly string[] Anhang = { "Danach: ", "Im Fenster geändert", "Leerlauf: ", "Ungeprüft: ", "[Art: ", "[Kind: ", "Abgebrochen bei Schritt ", "Abgebrochen nach Schritt " };

        static bool IstAnhang(string zeile)
        {
            foreach (var a in Anhang) if (zeile.StartsWith(a, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>
        /// Listen in einer Antwort (offene Fenster, Menüeinträge, Dateien im Download-Ordner) sind gelesener Inhalt. Es bleibt die Zeile stehen,
        /// die sie ankündigt (sie endet mit einem Doppelpunkt), und dahinter nur die Zahl ihrer Zeilen.
        /// Ausnahme: Was heruntergeladen wurde, ist ein Ergebnis des Schritts und bleibt stehen.
        /// </summary>
        static string OhneListen(string[] z)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < z.Length; i++)
            {
                string zeile = z[i];
                sb.Append(zeile);
                if (zeile.EndsWith(":", StringComparison.Ordinal) && !zeile.StartsWith("Fertig heruntergeladen", StringComparison.Ordinal))
                {
                    int n = 0;
                    while (i + 1 < z.Length && !IstAnhang(z[i + 1])) { i++; n++; }
                    sb.Append(n == 1 ? " (1 Zeile)" : " (" + n + " Zeilen)");
                }
                sb.Append('\n');
            }
            return sb.ToString().TrimEnd('\n');
        }

        // Was diese Werkzeuge zurückgeben, ist gelesener Inhalt. Von ihnen steht in der Zusammenfassung einer Folge nur, dass sie liefen.
        static readonly HashSet<string> Lesend = new HashSet<string> { "lesen", "text", "tabelle", "fenster", "menue", "schirm", "downloads", "bild", "warten" };

        /// <summary>
        /// Eine Folge im Verlauf: je Schritt eine Zeile, bei Schritten, die etwas bedienen, mit dem Anfang ihrer Antwort. Jeder Schritt steht
        /// außerdem einzeln im Verlauf. Es zählen nur Zeilen, die mit der nächsten Schrittnummer und einem Werkzeugnamen beginnen:
        /// Was ein Schritt gelesen hat, sind die Zeilen dazwischen, und die bleiben draußen.
        /// </summary>
        static string FolgeKurz(string[] z)
        {
            var sb = new StringBuilder();
            int naechster = 1;
            foreach (var zeile in z)
            {
                string kurz = null;
                string kopf = naechster + ". ";
                if (zeile.StartsWith(kopf, StringComparison.Ordinal))
                {
                    int doppel = zeile.IndexOf(": ", kopf.Length, StringComparison.Ordinal);
                    string name = doppel >= kopf.Length ? zeile.Substring(kopf.Length, doppel - kopf.Length) : null;
                    if (name != null && (name.Length == 0 || name == "pause" || (name.Length <= 20 && Werkzeuge.Finde(name) != null)))
                    {
                        string rest = zeile.Substring(doppel + 2);
                        bool fehler = rest.StartsWith("Fehler", StringComparison.Ordinal) || rest.StartsWith("Ungewiss", StringComparison.Ordinal) ||
                                      rest.StartsWith("Gesperrt", StringComparison.Ordinal) || rest.StartsWith("unbekanntes Werkzeug", StringComparison.Ordinal);
                        kurz = kopf + name + (Lesend.Contains(name) && !fehler ? "" : ": " + Schnitt(rest, 110));
                        naechster++;
                    }
                }
                else if (zeile.StartsWith("Abgebrochen bei Schritt ", StringComparison.Ordinal) || zeile.StartsWith("Abgebrochen nach Schritt ", StringComparison.Ordinal))
                    kurz = Schnitt(zeile, 140);
                if (kurz == null) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(kurz);
                if (sb.Length > 900) break;
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Kleine Einstellungsdatei im Datenordner. Mehrere Geisterhand-Prozesse lesen und schreiben sie zugleich. Deshalb wird sie nie halb geschrieben
    /// (erst eine neue Datei, dann tauschen), und neben ihr liegt eine Zweitschrift: Ist die Datei kaputt, gelten Sperrliste und alles andere trotzdem weiter.
    /// </summary>
    static class Einstellung
    {
        /// <summary>Test-Fenster (GEISTERHAND_ZWEIT) haben eigene Einstellungen: Über sie lässt sich an den echten nichts ändern.</summary>
        static readonly bool Test = Environment.GetEnvironmentVariable("GEISTERHAND_ZWEIT") == "1";

        static string Datei { get { return Path.Combine(Program.Ordner, Test ? "einstellungen_test.json" : "einstellungen.json"); } }
        static string Zweitschrift { get { return Path.ChangeExtension(Datei, ".sicher.json"); } }

        /// <summary>Liest eine Datei. null = kaputt. Wirft, wenn sie sich gerade nicht öffnen lässt.</summary>
        static JsonObject Lies(string datei)
        {
            string s;
            // FileShare.Delete: Ein anderer Prozess darf die Datei austauschen, während wir lesen.
            using (var fs = new FileStream(datei, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs, Encoding.UTF8)) s = r.ReadToEnd();
            try
            {
                var o = JsonNode.Parse(s) as JsonObject;
                if (o != null) o.ContainsKey("");      // doppelte Namen fallen erst beim Zugriff auf: hier, nicht später
                return o;
            }
            catch (System.Text.Json.JsonException) { return null; }
            catch (ArgumentException) { return null; }
        }

        /// <summary>Der Stand auf der Platte. null = gerade nicht zu klären; dann darf niemand darüberschreiben. Fehlt die Datei, ist nichts eingestellt.</summary>
        static JsonObject Lade()
        {
            for (int versuch = 0; versuch < 6; versuch++)
            {
                if (versuch > 0) Thread.Sleep(15);
                try
                {
                    var o = Lies(Datei);
                    if (o != null) return o;
                    // Kaputt. Ältere Fassungen schrieben die Datei an Ort und Stelle: erst noch einmal hinsehen, dann die Zweitschrift nehmen.
                    if (versuch < 3) continue;
                    try { return Lies(Zweitschrift) ?? new JsonObject(); }
                    catch (FileNotFoundException) { return new JsonObject(); }
                }
                catch (FileNotFoundException) { return new JsonObject(); }
                catch (DirectoryNotFoundException) { return new JsonObject(); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return null;
        }

        public static string Hole(string name)
        {
            string wert;
            return HoleSicher(name, out wert) ? wert : null;
        }

        /// <summary>Wie Hole, sagt aber dazu, ob sich die Datei lesen ließ (sie fehlt = gelesen, nichts eingestellt).</summary>
        public static bool HoleSicher(string name, out string wert)
        {
            wert = null;
            try
            {
                var o = Lade();
                if (o == null) return false;
                var n = o[name];
                if (n != null) wert = Werkzeuge.WertText(n);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Speichert einen Wert (null = löschen). false, wenn das nicht geklappt hat; dann ist alles beim Alten.</summary>
        public static bool Setze(string name, string wert)
        {
            return Setze(new Dictionary<string, string> { { name, wert } });
        }

        /// <summary>Speichert mehrere Werte, die zusammengehören, auf einmal: Kein anderer Prozess sieht einen halben Stand.</summary>
        public static bool Setze(Dictionary<string, string> werte)
        {
            Mutex schloss = null;
            bool drin = false;
            string neu = Datei + "." + Environment.ProcessId + ".neu";
            try
            {
                // Lesen, ändern und schreiben gehört zusammen, sonst löscht ein Prozess, was ein anderer eben gespeichert hat.
                try { schloss = new Mutex(false, "Geisterhand.Einstellungen"); drin = schloss.WaitOne(1500); }
                catch (AbandonedMutexException) { drin = true; }      // der andere Prozess ist mittendrin beendet worden, die Datei selbst ist heil
                catch (UnauthorizedAccessException) { drin = true; }  // gehört einem Prozess mit Admin-Rechten: dann ohne Schloss, der Tausch unten bleibt sicher
                if (!drin) return false;

                var o = Lade();
                if (o == null) return false;
                foreach (var kv in werte) if (kv.Value == null) o.Remove(kv.Key); else o[kv.Key] = kv.Value;
                var daten = new UTF8Encoding(false).GetBytes(o.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
                Directory.CreateDirectory(Program.Ordner);
                if (!Tausche(neu, Datei, daten)) return false;
                Tausche(neu, Zweitschrift, daten);
                return true;
            }
            catch { return false; }
            finally
            {
                try { File.Delete(neu); } catch { }
                if (schloss != null)
                {
                    if (drin) try { schloss.ReleaseMutex(); } catch { }
                    schloss.Dispose();
                }
            }
        }

        static bool Tausche(string neu, string ziel, byte[] daten)
        {
            // Bis auf die Platte schreiben, bevor getauscht wird: Sonst kann nach einem Stromausfall eine leere Datei übrig bleiben.
            using (var fs = new FileStream(neu, FileMode.Create, FileAccess.Write, FileShare.None)) { fs.Write(daten, 0, daten.Length); fs.Flush(true); }
            for (int versuch = 0; versuch < 20; versuch++)
            {
                try { File.Move(neu, ziel, true); return true; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }      // jemand liest die Datei gerade
                Thread.Sleep(20);
            }
            return false;
        }

        /// <summary>Zustimmung zum Senden von Fehlerberichten: "ja", "nein" oder null (noch nicht gefragt).</summary>
        public static string BerichteSenden
        {
            get { return Hole("berichte_senden"); }
            set { Setze("berichte_senden", value); }
        }
    }
}
