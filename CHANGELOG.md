# Changelog

[Deutsch weiter unten](#deutsch)

## 0.15.1 (2027-01-01)

- **Uploads work while you play.** When a web page on the hidden screen asks for a file, the file dialog can now be used in full screen too: the file name field, "Open" and "Cancel". Everything else in the dialog stays locked, and nothing opens on your desktop.
- The browser's own question "Leave site?" on the hidden screen can now be answered while you play. Before, it blocked the window until you left the game.
- Enter in the address bar of the hidden screen no longer opens a new window when you happen to hold Shift in your game. Single keys now get the same protection clicks already had.
- **"Always allow on this computer"** is a new button in the question before sensitive steps. It does the same as the switch in the Geisterhand window, where you can turn the question back on. Steps that go through this way are marked in the history.

## 0.15.0 (2026-12-25)

Stage 2: sees more, asks first.

### New

- **Asks you before sensitive steps.** Before the AI presses something like "Send", "Delete", "Buy" or "Publish", a small window on your screen shows program, window and step, with "Allow", "Allow everything for 15 min" and "Refuse". It takes no focus, listens only to the real mouse and closes after 50 seconds; without your yes nothing happens. What passes without a question while you allow everything is marked in the history. This covers `druecken`, `klick`, `menue`, and in `tasten` the shortcuts `strg+enter` and `umschalt+entf` and Enter or the space bar on such a button (also after a Tab), also on the hidden screen and in admin mode. On by default; the switch is on the block list page of the Geisterhand window.
- **Text recognition.** If a window has no readable elements, `lesen` returns the text recognised in its picture, each piece with a point for `klick`. `texterkennung=true` asks for it directly. It uses the recognition built into Windows; nothing leaves your PC.
- **Pasting.** `tasten` with `einfuegen=true` puts a text in through the clipboard in one piece. Your clipboard is saved first and restored afterwards, unless you copied something yourself in the meantime. If it cannot be saved, nothing is pasted. Programs that watch the clipboard do not get the text in place of the target; if it does not show up in the field, no further key is sent. The text stays out of the clipboard history and the cloud.
- **Dragging** inside a window: `klick` with `nach_x` and `nach_y` or `nach_nr`. If the program starts a drag and drop, Geisterhand cancels, because Windows would drop at the position of your real mouse pointer.

### Fixed

- **Geisterhand no longer takes you out of a full-screen game.** Whether a program comes to the front when it is opened, scrolled or operated is decided by the program itself, and giving the focus back afterwards is too late for a game. So the rule is now the other way round: while you are in full screen, everything on your own desktop is blocked except looking (`fenster`, `lesen`, `text`, `tabelle`, `bild`, `warten`, `downloads`). All other steps are postponed with a clear message. The rule sits in one place that every step passes; a new tool is blocked until it is explicitly allowed. On the hidden screen, work on web pages continues. Other programs can only be read there meanwhile: they can make Windows open a mail address or a Store app, and that can appear on your desktop. For the same reason links that lead out of the browser and Edge's own buttons are postponed. The setting "Keep still while I am in full screen" is gone, because this always applies.
- `starten` puts the new window visibly on the screen you chose, above the full-screen view of the hidden screen, without focus. While you are in full screen it opens nothing on your desktop, because some programs, a running Edge among them, take the focus when they open. If the window is covered nevertheless, the answer says so. `fensteraktion` with `zeigen` does the same for a window that is already open.
- `lesen` and `bild` say when a browser window is completely covered: browsers stop drawing then, and the page can be missing.
- `rollen` in a web page reports the position after the page has come to rest, and says when the whole page scrolled instead of the element you named.
- A click on a link no longer opens a new window when you happen to hold Shift in the program next to it; the gap for this was small, but it existed.

### Better with difficult programs

- If a program does not finish answering in time, `lesen` returns a partial answer instead of nothing. A step in a program that does not respond is refused after two seconds; reading and `warten` are patient and wait until it answers again.
- `warten` with `weg=true` no longer reports "gone" when the program merely did not answer.
- **The idle brake also works on slow computers.** From the second identical step on, the window is read directly before and after it. If even that is not possible in time, the answer says so and the step counts neither as effective nor as ineffective.
- If a window is waiting for a dialog, the error names the dialog and its handle.
- Fields without a name show the text next to them and can be found by it.
- `schreiben` selects the entry in classic drop-down fields and lists the entries if there is no match.
- `rollen` with `menge` stops as soon as the end is reached, and after ten seconds at the latest.
- Old programs without a control pattern: their own default action is used before a click by message.

### Tests

- `tests\reihe.ps1` has 248 checks (133 before), with a second test window for the new features.
- `tests\vollbild.ps1` is new: a full-screen window records every change of the foreground window without gaps while Geisterhand works behind it.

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

## 0.15.1 (01.01.2027)

- **Hochladen geht auch beim Spielen.** Fragt eine Webseite auf dem versteckten Bildschirm nach einer Datei, lässt sich der Dateidialog jetzt auch im Vollbild bedienen: das Feld „Dateiname“, „Öffnen“ und „Abbrechen“. Alles andere im Dialog bleibt gesperrt, und bei dir geht nichts auf.
- Die Frage „Website verlassen?“ des Browsers lässt sich auf dem versteckten Bildschirm jetzt auch beantworten, während du spielst. Vorher blockierte sie das Fenster bis zum Ende des Spiels.
- Enter in der Adresszeile auf dem versteckten Bildschirm öffnet kein neues Fenster mehr, wenn du im Spiel gerade Umschalt hältst. Einzelne Tasten sind jetzt genauso geschützt wie Klicks.
- **„Immer für diesen Computer erlauben“** ist ein neuer Knopf in der Rückfrage vor heiklen Schritten. Er bewirkt dasselbe wie der Haken im Geisterhand-Fenster, und dort schaltest du die Rückfrage auch wieder ein. Schritte, die so durchgehen, sind im Verlauf gekennzeichnet.

## 0.15.0 (25.12.2026)

Stufe 2: sieht mehr, fragt nach.

### Neu

- **Rückfrage vor heiklen Schritten.** Bevor die KI etwas wie „Senden“, „Löschen“, „Kaufen“ oder „Veröffentlichen“ drückt, zeigt ein kleines Fenster auf deinem Bildschirm Programm, Fenster und Schritt, mit „Erlauben“, „15 Minuten alles erlauben“ und „Ablehnen“. Es nimmt keinen Fokus, hört nur auf die echte Maus und schließt sich nach 50 Sekunden; ohne dein Ja passiert nichts. Was ohne Frage durchgeht, solange du alles erlaubst, ist im Verlauf vermerkt. Das gilt für `druecken`, `klick`, `menue` und in `tasten` für `strg+enter`, `umschalt+entf` und Enter oder Leertaste auf einem solchen Knopf (auch nach einem Tabulator), auch auf dem versteckten Bildschirm und im Admin-Modus. Von Haus aus an; der Schalter steht im Geisterhand-Fenster auf der Seite „Sperrliste“.
- **Texterkennung.** Liefert ein Fenster keine lesbaren Elemente, gibt `lesen` den Text zurück, der in seinem Bild zu erkennen ist, je Stück mit einem Punkt für `klick`. Mit `texterkennung=true` geht das auch gezielt. Genutzt wird die Erkennung, die in Windows steckt; nichts verlässt deinen PC.
- **Einfügen.** `tasten` mit `einfuegen=true` setzt einen Text in einem Stück über die Zwischenablage ein. Deren Inhalt wird vorher gesichert und danach zurückgestellt, außer du hast inzwischen selbst etwas kopiert. Lässt er sich nicht sichern, wird nichts eingefügt. Programme, die die Zwischenablage beobachten, bekommen den Text nicht anstelle des Ziels; steht er danach nicht im Feld, wird keine weitere Taste geschickt. Der Text landet nicht im Verlauf der Zwischenablage und nicht in der Cloud.
- **Ziehen** innerhalb eines Fensters: `klick` mit `nach_x` und `nach_y` oder `nach_nr`. Beginnt das Programm dabei „Ziehen und Ablegen“, bricht Geisterhand ab, denn Windows würde dort ablegen, wo dein echter Mauszeiger steht.

### Behoben

- **Geisterhand holt dich nicht mehr aus einem Spiel im Vollbild.** Ob ein Programm beim Öffnen, Rollen oder Bedienen nach vorn kommt, entscheidet es selbst, und den Fokus danach zurückzugeben ist für ein Spiel zu spät. Deshalb gilt die Regel jetzt umgekehrt: Solange du im Vollbild bist, ist auf deinem Bildschirm alles gesperrt außer Nachsehen (`fenster`, `lesen`, `text`, `tabelle`, `bild`, `warten`, `downloads`). Alles andere wird mit klarer Meldung aufgeschoben. Die Regel sitzt an einer Stelle, an der jeder Schritt vorbeimuss; ein neues Werkzeug ist gesperrt, bis es ausdrücklich erlaubt wird. Auf dem versteckten Bildschirm geht die Arbeit an Webseiten weiter. Andere Programme lassen sich dort so lange nur lesen: Sie können Windows eine Mailadresse oder eine Store-App öffnen lassen, und das kann bei dir aufgehen. Aus demselben Grund warten Links, die aus dem Browser hinausführen, und die Knöpfe von Edge selbst. Die Einstellung „Stillhalten, solange ich im Vollbild bin“ entfällt, weil das jetzt immer gilt.
- `starten` legt das neue Fenster sichtbar auf den Bildschirm, den du festgelegt hast, auch über das Vollbild des versteckten Bildschirms, ohne Fokus. Solange du im Vollbild bist, öffnet es bei dir nichts, weil manche Programme, darunter ein schon laufendes Edge, sich beim Öffnen den Fokus nehmen. Bleibt es trotzdem verdeckt, sagt die Antwort das. `fensteraktion` mit `zeigen` macht dasselbe für ein schon offenes Fenster.
- `lesen` und `bild` sagen dazu, wenn ein Browser-Fenster ganz verdeckt ist: Browser zeichnen dann nicht weiter, und die Seite kann fehlen.
- `rollen` meldet in Webseiten den Stand erst, wenn die Seite steht, und sagt, wenn statt des genannten Elements die ganze Seite gerollt hat.
- Ein Klick auf einen Link öffnet kein neues Fenster mehr, wenn du im Programm nebenan gerade Umschalt hältst; die Lücke dafür war klein, aber vorhanden.

### Besser bei schwierigen Programmen

- Wird ein Programm mit der Antwort nicht rechtzeitig fertig, gibt `lesen` eine Teilantwort statt nichts. Ein Schritt in einem Programm, das nicht reagiert, wird nach zwei Sekunden abgelehnt; Lesen und `warten` haben Geduld, bis es wieder antwortet.
- `warten` mit `weg=true` meldet nicht mehr „Verschwunden“, wenn das Programm nur nicht geantwortet hat.
- **Die Leerlauf-Bremse greift auch auf langsamen Rechnern.** Ab dem zweiten gleichen Schritt wird das Fenster direkt davor und danach gelesen. Geht auch das nicht rechtzeitig, steht es in der Antwort, und der Schritt zählt weder als wirksam noch als wirkungslos.
- Wartet ein Fenster auf einen Dialog, nennt der Fehler diesen Dialog mit seinem Handle.
- Felder ohne Namen zeigen den Text daneben und sind über ihn zu finden.
- `schreiben` wählt in klassischen Auswahlfeldern den Eintrag und nennt die Auswahl, wenn keiner passt.
- `rollen` mit `menge` hört auf, sobald das Ende erreicht ist, spätestens nach zehn Sekunden.
- Alte Programme ohne Bedienmuster: Erst kommt ihre eigene Standardaktion, dann erst ein Klick als Nachricht.

### Prüfungen

- `tests\reihe.ps1` hat 248 Prüfungen (vorher 133), dazu ein zweites Testfenster für die neuen Merkmale.
- `tests\vollbild.ps1` ist neu: Ein Fenster im Vollbild schreibt jeden Wechsel im Vordergrund lückenlos mit, während Geisterhand dahinter arbeitet.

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
