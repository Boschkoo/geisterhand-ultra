# Changelog

[Deutsch weiter unten](#deutsch)

## 0.14.0 (2026-12-25)

First version of Geisterhand Ultra. It is based on Geisterhand 0.13.6.

### New

- **Change report after every step.** For a window the AI has read before, the answer of `druecken`, `schreiben`, `tasten`, `klick`, `menue` and `folge` lists the lines that are new (`+`), different (`~`, with the state before) or gone (`-`), with numbers that can be used at once. If nothing changed, it says so.
- **`lesen geaendert=true`** returns only what changed since the window was last read.
- **`tabelle`**, a new tool: header row and rows of a table, in portions with `ab` and `max`. Large tables appear in `lesen` as one line instead of hundreds of cells.
- **`erwarte`**, a new parameter for acting tools: the text that should be there after the step (`!text` = should be gone). It is checked in the same answer; if it does not happen, the answer is an error that says the step itself was carried out.
- **Idle brake.** The third identical step in a row without any effect gets a warning, the fifth is refused once.
- **Hung programs** are reported at once (`programm_haengt`) and nothing is sent to them.
- **`rollen`** works with only a window (its largest scrollable area), repeats with `menge`, and turns the mouse wheel by message where a program has no scroll function. **`tasten dauer`** holds a key down.
- **A whole `folge`** for the hidden screen now runs inside its worker process instead of step by step across the pipe.

### Faster

Waiting after a step used to be a fixed 350 ms. Now Geisterhand goes on as soon as the effect is visible, and between the steps of a `folge` as soon as the program answers again. Filling a field in a web page no longer waits a fixed time for the typed text to arrive.

Same PC, same test window, 15 runs each, median in milliseconds:

| Step | 0.13.6 | 0.14.0 |
|---|---:|---:|
| Press a button, target by number | 802 | 591 |
| Press a button, target by name | 1177 | 973 |
| Set the text of a field | 1256 | 1046 |
| Read a menu | 661 | 480 |
| Five steps as one `folge` | 5921 | 3204 |
| Web page: tick a check box | 483 | 261 |
| Web page: fill in a field | 1138 | 712 |

The classic test window takes about 0.4 seconds per read, hence the high numbers in the first rows.

### Safer

- **Built-in protection:** password managers and crypto wallets are blocked from the start, by program name and by window title; the password pages of browsers are not opened. On by default; only the user can switch it off in the Geisterhand window.
- **Redaction:** access keys of well-known services, private keys, bearer tokens and valid card numbers are replaced by a notice in every answer. On by default. Card numbers are also recognised when an expiry date or a security code follows, with non-breaking spaces, and right after a full stop. Account numbers (IBAN), phone numbers and article numbers are left alone.
- **History and log:** what a reading step returns is stored only as a count (also inside a `folge`, for menus, window lists and download lists), change reports not at all, the title of a blocked window neither. Keys are always redacted there, and query strings are cut from addresses of every scheme (also `file://`) and from addresses given without one.
- **Password fields:** shortcuts that write (`umschalt+a`) or paste (`strg+v`) are refused like typed text while the caret is in a password field.
- **Limits:** waiting times given by the AI are capped at 60 seconds. Waiting for an element and typing a long text end when you press the stop switch or cancel.
- **`text` with `max`:** a key or card number cut off at the end of the fetched piece can no longer slip into the answer.
- If the settings cannot be read, every window counts as blocked in window lists too (before, only reading and operating were refused).
- If a step turns the window into something blocked, none of its content is reported and the remembered state is dropped.
- Geisterhand's own window can never be read or operated by the AI, also when the block list is empty.

### Removed

- The repository no longer contains binaries and videos (115 MB in the original). Builds belong in Releases.
- `server.json` (the registry entry of the original) and two unreferenced pictures.
- Two unused declarations in the code. An analysis of the whole source found no other dead code.

### Tests

- `tests\reihe.ps1` grew from 64 to 133 checks: tables, change reports, expectation, idle brake, scrolling, redaction, built-in protection, hung programs, robustness against broken input, history content.
- `tests\schwarz` is new: 56 cases for redaction that need no window and run with every build.
- `tests\messen.ps1` is new and measures the timings above.
- An independent review of the new code reported ten points. Nine are fixed (the entries under "Safer"); the tenth is intended: the local history keeps what the AI asked for, so that you can see what was done.
- A version tag now builds the release on GitHub (`.github/workflows/release.yml`).

---

## Deutsch

## 0.14.0 (25.12.2026)

Erste Version von Geisterhand Ultra. Sie baut auf Geisterhand 0.13.6 auf.

### Neu

- **Änderungsmeldung nach jedem Schritt.** Für ein Fenster, das die KI schon gelesen hat, nennt die Antwort von `druecken`, `schreiben`, `tasten`, `klick`, `menue` und `folge` die Zeilen, die neu (`+`), anders (`~`, mit dem Stand davor) oder weg (`-`) sind, mit Nummern zum Weiterarbeiten. Hat sich nichts geändert, steht auch das da.
- **`lesen geaendert=true`** liefert nur, was sich seit dem letzten Lesen des Fensters geändert hat.
- **`tabelle`**, ein neues Werkzeug: Kopfzeile und Zeilen einer Tabelle, abschnittsweise mit `ab` und `max`. Große Tabellen stehen in `lesen` als eine Zeile statt als Hunderte Zellen.
- **`erwarte`**, eine neue Angabe für handelnde Werkzeuge: der Text, der nach dem Schritt da sein soll (`!Text` = soll weg sein). Geprüft wird in derselben Antwort; tritt es nicht ein, ist die Antwort ein Fehler, der sagt, dass der Schritt selbst ausgeführt wurde.
- **Leerlauf-Bremse.** Der dritte gleiche Schritt in Folge ohne Wirkung bekommt eine Warnung, der fünfte wird einmal abgelehnt.
- **Hängende Programme** werden sofort gemeldet (`programm_haengt`), geschickt wird ihnen nichts.
- **`rollen`** geht nur mit einem Fenster (seine größte rollbare Fläche), mehrfach mit `menge`, und dreht das Mausrad per Nachricht, wo ein Programm keine Rollfunktion hat. **`tasten dauer`** hält eine Taste gedrückt.
- **Eine ganze `folge`** für den versteckten Bildschirm läuft jetzt in dessen Arbeitsprozess statt Schritt für Schritt über die Leitung.

### Schneller

Nach einem Schritt wurde bisher fest 350 ms gewartet. Jetzt geht es weiter, sobald die Wirkung zu sehen ist, und zwischen den Schritten einer `folge`, sobald das Programm wieder antwortet. Das Füllen eines Felds in einer Webseite wartet nicht mehr eine feste Zeit darauf, dass der getippte Text ankommt.

Derselbe PC, dasselbe Testfenster, je 15 Läufe, Mittelwert in Millisekunden:

| Schritt | 0.13.6 | 0.14.0 |
|---|---:|---:|
| Knopf drücken, Ziel über Nummer | 802 | 591 |
| Knopf drücken, Ziel über Name | 1177 | 973 |
| Text in ein Feld setzen | 1256 | 1046 |
| Menü lesen | 661 | 480 |
| Fünf Schritte als Folge | 5921 | 3204 |
| Webseite: Kästchen ankreuzen | 483 | 261 |
| Webseite: Feld füllen | 1138 | 712 |

Das klassische Testfenster braucht rund 0,4 Sekunden je Lesen, daher die hohen Zahlen in den ersten Zeilen.

### Sicherer

- **Grundschutz:** Passwort-Manager und Krypto-Wallets sind von vornherein gesperrt, nach Programmname und nach Fenstertitel; die Passwort-Seiten der Browser werden nicht geöffnet. Von Haus aus an; abschalten kann das nur der Nutzer im Geisterhand-Fenster.
- **Schwärzen:** Zugangsschlüssel bekannter Dienste, private Schlüssel, Anmelde-Kopfzeilen und gültige Kartennummern werden in jeder Antwort durch einen Hinweis ersetzt. Von Haus aus an. Kartennummern werden auch erkannt, wenn Ablaufdatum oder Prüfnummer dahinter stehen, mit geschützten Leerzeichen und direkt hinter einem Punkt. Kontonummern (IBAN), Telefonnummern und Artikelnummern bleiben lesbar.
- **Verlauf und Protokoll:** Was ein lesender Schritt zurückgibt, steht dort nur als Menge (auch in einer `folge`, bei Menüs, Fensterlisten und Download-Listen), Änderungsmeldungen gar nicht, der Titel eines gesperrten Fensters auch nicht. Schlüssel werden dort immer geschwärzt, und der Teil hinter dem Fragezeichen fällt bei Adressen jeder Art weg (auch `file://`), auch wenn sie ohne `https://` angegeben sind.
- **Passwortfelder:** Tastenkürzel, die schreiben (`umschalt+a`) oder einfügen (`strg+v`), werden wie getippter Text abgelehnt, solange die Schreibmarke in einem Passwortfeld steht.
- **Grenzen:** Wartezeiten, die die KI angibt, enden nach höchstens 60 Sekunden. Das Warten auf ein Element und das Tippen eines langen Textes enden, sobald du den Stopp-Schalter drückst oder abbrichst.
- **`text` mit `max`:** Ein Schlüssel oder eine Kartennummer, die am Ende des geholten Stücks angeschnitten ist, kann nicht mehr in die Antwort rutschen.
- Lassen sich die Einstellungen nicht lesen, gilt auch in Fensterlisten jedes Fenster als gesperrt (bisher wurden nur Lesen und Bedienen abgelehnt).
- Macht ein Schritt aus dem Fenster etwas Gesperrtes, wird von seinem Inhalt nichts gemeldet und der gemerkte Stand verworfen.
- Geisterhands eigenes Fenster kann die KI nie lesen oder bedienen, auch nicht bei leerer Sperrliste.

### Entfernt

- Im Repository liegen keine Programmdateien und Videos mehr (im ursprünglichen 115 MB). Gebautes gehört in die Releases.
- `server.json` (der Verzeichnis-Eintrag des ursprünglichen Geisterhand) und zwei Bilder ohne Verweis.
- Zwei ungenutzte Deklarationen im Code. Eine Durchsicht des ganzen Quelltexts fand keinen weiteren toten Code.

### Prüfungen

- `tests\reihe.ps1` ist von 64 auf 133 Prüfungen gewachsen: Tabellen, Änderungsmeldungen, Erwartung, Leerlauf-Bremse, Rollen, Schwärzen, Grundschutz, hängende Programme, Festigkeit gegen kaputte Eingaben, Inhalt des Verlaufs.
- `tests\schwarz` ist neu: 56 Fälle für das Schwärzen, die kein Fenster brauchen und bei jedem Bau mitlaufen.
- `tests\messen.ps1` ist neu und misst die Zeiten oben.
- Eine unabhängige Durchsicht des neuen Codes hat zehn Punkte gemeldet. Neun sind behoben (die Einträge unter „Sicherer“); der zehnte ist gewollt: Der Verlauf auf deinem PC hält fest, wonach die KI gefragt hat, damit du nachsehen kannst, was getan wurde.
- Ein Versions-Tag baut die Veröffentlichung jetzt auf GitHub (`.github/workflows/release.yml`).
