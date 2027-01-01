<img src="docs/icon.png" width="96" alt="">

# Geisterhand Ultra

**Gib deinem KI-Assistenten einen eigenen, versteckten Windows-Bildschirm. Maus, Tastatur und Spiel bleiben bei dir.**

[English version](README.md) · [geisterhand.tech](https://geisterhand.tech/) · [Änderungsverlauf](CHANGELOG.md) · [Sicherheit](SECURITY.md)

[![Geisterhand Ultra bei Glama – Bewertung von Qualität und Pflege](https://glama.ai/mcp/servers/Boschkoo/geisterhand-ultra/badges/score.svg)](https://glama.ai/mcp/servers/Boschkoo/geisterhand-ultra)

![Du spielst auf deinem Bildschirm, die KI füllt auf ihrem versteckten Bildschirm eine Tabelle aus](docs/demo.gif)

Geisterhand gibt deiner KI einen eigenen, unsichtbaren Windows-Desktop. Dort öffnet sie Programme und Websites, liest Knöpfe und Felder als Text, klickt und tippt. Du spielst oder arbeitest ungestört weiter. Es läuft mit Claude und anderen KI-Anwendungen, die MCP können.

Geisterhand Ultra ist der Nachfolger des [ersten Geisterhand](https://github.com/Boschkoo/geisterhand) und beginnt mit Version 0.14.0. Sie ist schneller, sagt der KI nach jedem Schritt genau, was sich geändert hat, und schützt Passwörter und Zugangsschlüssel von vornherein. Sie ist neu und bisher nur auf einem PC mit Windows 11 getestet. Wenn etwas nicht klappt, [melde es bitte](https://github.com/Boschkoo/geisterhand-ultra/issues).

## Neu in 0.15.0

- **Fragt dich vorher.** Bevor die KI etwas absendet, löscht, kauft oder veröffentlicht, geht auf deinem Bildschirm ein kleines Fenster auf. Erst dein Mausklick gibt den Schritt frei. Es nimmt dir keinen Fokus, und ohne Antwort passiert nichts.
- **Texterkennung.** Fenster, die sich nicht als Text lesen lassen, liest Geisterhand jetzt über ihr Bild, mit der Texterkennung von Windows und ohne dass etwas deinen PC verlässt.
- **Schwierige Programme.** Teilantwort statt nichts, wenn ein Programm zu langsam ist. Offene Dialoge werden genannt. Felder ohne Namen sind über ihre Beschriftung zu finden, alte Auswahlfelder lassen sich stellen.
- **Einfügen und Ziehen.** Lange Texte gehen in einem Stück über die Zwischenablage, deren Inhalt danach wieder deiner ist. Regler und Trennleisten lassen sich ziehen, innerhalb eines Fensters.

## Neu in 0.14.0

- **Nur das Geänderte.** Nach einem Schritt steht in der Antwort, welche Zeilen im Fenster neu, anders oder weg sind, gleich mit Nummern zum Weiterarbeiten. Die KI muss das Fenster nicht noch einmal lesen. `lesen` mit `geaendert=true` liefert dasselbe auf Wunsch.
- **Tabellen als Tabellen.** Große Tabellen stehen beim Lesen als eine einzige Zeile da. Das neue Werkzeug `tabelle` liefert Kopfzeile und Zeilen, auch abschnittsweise.
- **Erwartung prüfen.** Mit `erwarte="Gespeichert"` bestätigt ein Schritt in derselben Antwort, ob das Erwartete eingetreten ist. Wenn nicht, ist das ein klarer Fehler statt einer Annahme.
- **Leerlauf-Bremse.** Bewirkt genau derselbe Schritt mehrmals nacheinander nichts, sagt Geisterhand das und führt ihn beim fünften Mal nicht mehr aus.
- **Hängende Programme.** Reagiert ein Programm nicht, kommt das sofort als Meldung statt nach langem Warten.
- **Schneller.** Gewartet wird nur noch so lange, bis die Wirkung zu sehen ist. Zahlen stehen unten.
- **Grundschutz.** Passwort-Manager und Krypto-Wallets sind von vornherein gesperrt, auch wenn deine Sperrliste leer ist.
- **Schwärzen.** Zugangsschlüssel, private Schlüssel und Kartennummern werden in allem, was die KI liest, durch einen Hinweis ersetzt.
- **Mehr Reichweite.** Rollen geht auch ohne Nummer, mehrfach und per Mausrad, wo ein Programm keine eigene Rollfunktion hat. Eine Taste lässt sich gedrückt halten.

### Gemessen

Derselbe PC, dasselbe Testfenster, je 15 Läufe, Mittelwert in Millisekunden. In der neuen Zeit ist die Meldung, was sich geändert hat, schon enthalten.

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

Nachmessen: `tests\messen.ps1`.

## Herunterladen

[**geisterhand.exe herunterladen**](https://github.com/Boschkoo/geisterhand-ultra/releases/latest/download/geisterhand.exe) (rund 70 MB). Leg sie in einen Ordner deiner Wahl und starte sie. .NET ist mit drin, du musst nichts installieren. Die Datei ist nicht signiert, deshalb kann Windows beim ersten Start warnen. Die Prüfsumme steht daneben in `SHA256.txt`.

## Was es kann

- **Versteckter Bildschirm.** Ein eigener Windows-Desktop mit eigenem Edge-Profil. Von dort kann dir nichts vor die Nase springen.
- **Selbst mitarbeiten.** Zeig den versteckten Bildschirm als Vollbild auf einem deiner Monitore und bediene ihn mit deiner Maus und Tastatur. F11 beendet es.
- **Ein eigener Bildschirm, wenn du willst.** Beim ersten Start wählst du, welcher deiner Monitore Geisterhand gehört. Er zeigt dort den versteckten Bildschirm oder arbeitet offen darauf. Ein Monitor reicht aus, der versteckte Bildschirm ist virtuell.
- **Fenster als Text.** Knöpfe, Felder, Listen und Tabellen kommen über die Windows-Bedienschnittstelle. Bildschirmfotos sind selten nötig.
- **Sagt der KI, was passiert ist.** Nach einem Schritt meldet es neue oder geschlossene Fenster, geänderte Titel und die geänderten Zeilen im Fenster. Bei Fehlern steht dabei, ob der Schritt angekommen sein kann.
- **Vollbild-Schutz.** Solange du in einem Spiel, Film oder einer Präsentation bist, wird bei dir nur nachgesehen. Geöffnet, gedrückt, getippt und gerollt wird dort nichts, denn jedes Programm könnte sich dabei nach vorn holen. Auf dem versteckten Bildschirm geht die Arbeit an Webseiten weiter, auch das Hochladen von Dateien, und auf einem zweiten Monitor kannst du dabei zusehen. Andere Programme warten, denn sie können Windows etwas öffnen lassen, und das ginge bei dir auf.
- **Rückfrage vor heiklen Schritten.** Senden, Löschen, Kaufen, Veröffentlichen und Überweisen brauchen deinen Klick. Du kannst 15 Minuten lang alles erlauben oder mit „Immer für diesen Computer erlauben“ ganz auf die Rückfrage verzichten. Zurück geht es mit dem Haken im Geisterhand-Fenster.
- **Stopp-Schalter.** `Strg + Alt + Pause` hält die KI sofort an, solange das Geisterhand-Fenster läuft.
- **Abbrechen wirkt.** Brichst du in deiner KI-Anwendung ab, hört Geisterhand auf zu warten und lässt die restlichen Schritte weg. Ein einzelner Klick, der schon unterwegs ist, kommt noch an.
- **Sperrliste und Grundschutz.** Programme, die die KI nicht lesen, bedienen oder fotografieren darf. Deine Liste ist am Anfang leer, Passwort-Manager und Krypto-Wallets sind trotzdem gesperrt.
- **Verlauf.** Jeder Schritt steht mit Uhrzeit, Programm und bedientem Element da. Getippter Text wird nur als Länge vermerkt, Gelesenes nur als Menge.

## Bitte vorher lesen

Geisterhand gibt einer KI weitreichenden Zugriff auf deinen PC. Sie erreicht jedes Fenster, das du auch erreichst, außer denen, die gesperrt sind. Mehr dazu in [SECURITY.md](SECURITY.md#deutsch).

- Passwortfelder liest die KI nicht und füllt sie nicht aus. Du meldest dich selbst an.
- Sperrliste und Grundschutz vergleichen Programmnamen und Fenstertitel. Sie schützen vor Versehen, **sind aber keine Abschottung**: Eine KI, die auch Programme starten oder Befehle ausführen kann, hat andere Wege.
- Die Rückfrage richtet sich nach der Aufschrift eines Knopfs oder Menüpunkts. Ein Knopf, der nur ein Bild ist oder „OK“ heißt, fällt nicht darunter, und Enter in einem Chat-Feld auch nicht. Bist du nicht am PC, bleiben solche Schritte liegen; für unbeaufsichtigte Abläufe musst du sie vorher abschalten.
- Das Schwärzen erkennt bekannte Formen von Zugangsschlüsseln und gültige Kartennummern, auch wenn Ablaufdatum oder Prüfnummer dahinter stehen. Ein Passwort, das als gewöhnlicher Text in einem Dokument steht, erkennt es nicht. Für Bilder (`bild`) gilt es nicht. Es verhindert, dass so etwas nebenbei bei der KI landet; eine KI, die es darauf anlegt, hält es nicht auf.
- Meldest du dich auf dem versteckten Bildschirm bei einer Website an, kann auch die KI diese Anmeldung nutzen.
- Sicherheitsabfragen von Windows (Admin-Rechte, Anmeldung) kann die KI nie beantworten.
- **Der Admin-Modus** ist von Haus aus aus und endet nach einer Stunde oder sobald Geisterhand geschlossen wird. Solange er an ist, könnte jedes Programm unter deinem Konto über Geisterhand an Admin-Fenster kommen. Befehlszeilen und die Registrierung bleiben dort gesperrt. Schalte ihn nur so lange ein, wie du ihn brauchst.
- Verlauf und Fehlerberichte bleiben auf deinem PC in `%LOCALAPPDATA%\Geisterhand`. Es wird nichts verschickt: Das Programm enthält keinen Netzwerk-Code. Es fragt zwar schon, ob es in einer späteren Version Fehlerberichte senden darf; bisher wird aber nichts gesendet, auch wenn du zustimmst.

## Bauen

Du brauchst Windows 10 oder 11 (64 Bit) und das [.NET 10 SDK](https://dotnet.microsoft.com/download). Mehr nicht. Geisterhand selbst braucht rund 100 MB Arbeitsspeicher (gemessen auf einem PC mit Windows 11), dazu kommen die Programme, die es öffnet. Auf Windows 10 ist es noch nicht getestet.

```
dotnet publish src\Geisterhand.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o programm
```

`.\bauen.ps1` baut, prüft die neue Datei mit der Testreihe und legt sie in `bau\<Version>` ab. Mit `-Paket` entstehen zusätzlich die Dateien für eine Veröffentlichung: die exe mit .NET darin, das Paket für Claude Desktop (`.mcpb`) und die Prüfsummen. Auf GitHub entsteht die Veröffentlichung von selbst, sobald ein Tag wie `v0.14.0` hochgeladen wird (`.github/workflows/release.yml`).

Unter Linux startet der MCP-Anschluss zwar, aber nur, damit Verzeichnisse seine Werkzeuge auflisten können (dafür ist `tests/linux.runtimeconfig.json` da). Ausführen kann er dort keins; jeder Aufruf antwortet, dass Windows nötig ist.

## Prüfen

`tests\reihe.ps1` bedient zwei eigene Testfenster und zwei Testseiten auf dem versteckten Bildschirm und prüft dabei jedes Werkzeug, die Änderungsmeldungen, Schwärzen, Grundschutz, Rückfrage, Texterkennung und das Verhalten bei Fehlern: 248 Prüfungen in rund sieben Minuten. `tests\vollbild.ps1` prüft auf einem echten Bildschirm, dass kein Schritt dich aus einem Programm im Vollbild holt. Der versteckte Bildschirm muss dafür leer sein.

```
powershell -ExecutionPolicy Bypass -File tests\reihe.ps1 -exe C:\Pfad\zu\geisterhand.exe -version 0.15.0
```

Das Schwärzen hat zusätzlich eine eigene Prüfung, die kein Fenster braucht und bei jedem Bau mitläuft (56 Fälle):

```
dotnet run --project tests\schwarz
```

## Mit deiner KI verbinden

Claude Code:

```
claude mcp add --scope user geisterhand -- "C:\Pfad\zu\geisterhand.exe" mcp
```

Claude Desktop: Trag das mit deinem eigenen Pfad in `%APPDATA%\Claude\claude_desktop_config.json` ein. Beende die App danach ganz und starte sie neu.

```json
{
  "mcpServers": {
    "geisterhand": {
      "command": "C:\\Pfad\\zu\\geisterhand.exe",
      "args": ["mcp"]
    }
  }
}
```

Grok CLI, Codex CLI, Gemini CLI, Cursor und VS Code: siehe [docs/ANBINDUNG.md](docs/ANBINDUNG.md#deutsch). Dort steht auch, welche Schritte geprüft sind. Die KI-Anwendung muss auf deinem PC laufen. Ein Chat, der nur auf einer Website läuft, erreicht Geisterhand nicht.

## Plugin für Claude Code

Das [Geisterhand-Plugin](https://github.com/Boschkoo/geisterhand-plugin) richtet Verbindung und Skill in einem Zug ein. Leg zuerst `geisterhand.exe` ab, dann gib in Claude Code ein:

```
/plugin marketplace add Boschkoo/geisterhand-plugin
/plugin install geisterhand@boschkoo
```

Claude Code fragt dabei, wo `geisterhand.exe` liegt.

## Skill für Claude Code

`skills/geisterhand` ist eine kurze Anleitung, die Claude sagt, wann und wie es Geisterhand benutzt. Den Ordner nach `%USERPROFILE%\.claude\skills\geisterhand` kopieren, oder in einem Projekt nach `.claude\skills\geisterhand`. Der MCP-Anschluss von oben muss zusätzlich eingerichtet sein.

## Befehle

- `geisterhand.exe` öffnet das Fenster mit Stopp-Schalter, Live-Bild, Verlauf und Sperrliste
- `geisterhand.exe vollbild` zeigt den versteckten Bildschirm als Vollbild
- `geisterhand.exe mcp` startet den MCP-Server (`mcp --sprache en` oder `de` legt die Sprache der Werkzeugbeschreibungen fest)
- `geisterhand.exe hilfe` listet alle Werkzeuge

## Bekannte Grenzen

- Spiele und Programme, die nur auf die echte Maus reagieren, lassen sich nicht bedienen.
- Ziehen geht nur innerhalb eines Fensters, nicht zwischen zwei Programmen. Dateien oder Karten per Ziehen und Ablegen zu verschieben geht nicht.
- Die Texterkennung braucht ein Sprachpaket von Windows mit Texterkennung und kann sich bei einzelnen Zeichen irren.
- Programme, die als Administrator laufen, sind nur erreichbar, wenn du den Admin-Modus einschaltest.
- Die Meldung, was sich geändert hat, gibt es für Fenster, die sich in weniger als 0,8 Sekunden lesen lassen. Bei sehr großen Fenstern bleibt es bei neuen Fenstern und Titeln.

## Videos

Vom ursprünglichen Geisterhand, englisch gesprochen: [30 Sekunden](https://github.com/Boschkoo/geisterhand/raw/main/video/geisterhand-short.mp4) · [lange Fassung, 98 Sekunden](https://github.com/Boschkoo/geisterhand/raw/main/video/geisterhand.mp4)

## Woher die Ideen stammen

Geisterhand Ultra hat von 25 offenen Projekten zur Computersteuerung gelernt. Übernommen sind Ideen, kein Quelltext: Alles ist neu geschrieben, passend zum versteckten Bildschirm. Danke an alle, die ihre Arbeit offen zeigen.

- **Melden, was sich geändert hat, und prüfen, ob ein Schritt gewirkt hat:** [trycua/cua](https://github.com/trycua/cua), [vercel-labs/agent-desktop](https://github.com/vercel-labs/agent-desktop), [NVIDIA/NOCA](https://github.com/NVIDIA/NOCA), [mediar-ai/terminator](https://github.com/mediar-ai/terminator), [microsoft/playwright-mcp](https://github.com/microsoft/playwright-mcp), [sbroenne/mcp-windows](https://github.com/sbroenne/mcp-windows), [browser-use/browser-use](https://github.com/browser-use/browser-use)
- **Nicht im Kreis laufen:** [saadkamal/opensky](https://github.com/saadkamal/opensky), [lymvista/DeskDive](https://github.com/lymvista/DeskDive)
- **Tabellen, lange Listen und Programme, die hängen:** [FlaUI/FlaUI](https://github.com/FlaUI/FlaUI), [CursorTouch/Windows-MCP](https://github.com/CursorTouch/Windows-MCP)
- **Mausrad und Tasten ohne die echte Maus:** [AutoHotkey/AutoHotkey](https://github.com/AutoHotkey/AutoHotkey), [walidboulanouar/freefall](https://github.com/walidboulanouar/freefall)
- **Passwort-Manager sperren, Geheimes schwärzen:** [walidboulanouar/freefall](https://github.com/walidboulanouar/freefall), [screenpipe/screenpipe](https://github.com/screenpipe/screenpipe)
- **Rückfrage beim Nutzer, Texterkennung und ältere Programme, dazu Vorgemerktes für später (Excel und Word direkt, gemerkte Abläufe):** [wonderwhy-er/DesktopCommanderMCP](https://github.com/wonderwhy-er/DesktopCommanderMCP), [bytebot-ai/bytebot](https://github.com/bytebot-ai/bytebot), [simular-ai/Agent-S](https://github.com/simular-ai/Agent-S), [microsoft/OmniParser](https://github.com/microsoft/OmniParser), [pywinauto/pywinauto](https://github.com/pywinauto/pywinauto), [microsoft/UFO](https://github.com/microsoft/UFO), [browserbase/stagehand](https://github.com/browserbase/stagehand), [jamesstringer90/appsandbox](https://github.com/jamesstringer90/appsandbox), [bytedance/UI-TARS-desktop](https://github.com/bytedance/UI-TARS-desktop), [anthropics/claude-quickstarts](https://github.com/anthropics/claude-quickstarts), [ChromeDevTools/chrome-devtools-mcp](https://github.com/ChromeDevTools/chrome-devtools-mcp)

## Lizenz

Von [Boschkoo](https://github.com/Boschkoo). [MIT-Lizenz](LICENSE): benutzen, verändern und weitergeben ist erlaubt, solange der Urhebervermerk dabeibleibt.
