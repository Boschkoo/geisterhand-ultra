# Security

[Deutsch weiter unten](#deutsch)

Geisterhand gives an AI assistant wide access to a Windows PC. This page says what protects you, what does not, and how to report a problem.

## What protects you

- **Password fields** are never read and never filled in.
- **Windows security prompts** (administrator rights, sign-in) are never answered.
- **Built-in protection** (on by default): password managers and crypto wallets are blocked from the start. They are recognised by program name and by window title, so their pages and browser extensions are covered too. The password pages of browsers are not opened.
- **Redaction** (on by default): access keys of well-known services, private keys, bearer tokens and valid card numbers (also when an expiry date or a security code follows) are replaced by a notice in everything the assistant reads.
- **Block list:** programs you name can be neither read nor operated nor captured.
- **Geisterhand's own window** can never be read or operated by the assistant. That is where the block list, the built-in protection, redaction and admin mode are switched.
- **Question before sensitive steps** (on by default): before sending, deleting, buying, publishing or transferring, a window on your screen asks you. It accepts only clicks of the real mouse, the assistant can neither read nor operate it, and without an answer nothing happens.
- **Clipboard:** there is no tool that reads it. When a text is pasted, your content is saved and restored.
- **Stop switch:** `Ctrl + Alt + Pause` stops the assistant at once.
- **Admin mode** is off by default, needs the Windows prompt, and ends after an hour. Command lines and the registry editor stay blocked in it.
- **Nothing is sent.** The program contains no network code. History and log stay in `%LOCALAPPDATA%\Geisterhand`. Typed text is stored only as a length, what was read only as a count, the title of a blocked window not at all; access keys are redacted, and addresses are cut after `?` and `#`.
- The connections between Geisterhand's processes (named pipes) are limited to your own Windows account.

## What does not

- **It is not a sandbox.** An assistant that can also run commands or start programs has other ways to reach your data, including the settings file in `%LOCALAPPDATA%\Geisterhand`.
- The block list and the built-in protection compare names and titles. A program that shows neither is not recognised. A page that merely has a blocked name in its title is blocked as well.
- The question goes by the label of a button, link or menu item, in German and English. A button that is only a picture or says "OK" is not covered, nor is Enter in a chat field, nor a click on a point in a window whose content Geisterhand cannot read. Before Enter or the space bar, Geisterhand looks at the element that has the keyboard focus at that moment, also after a Tab. If a program does not say which element that is, or if Enter in a field triggers the default button of a form, there is no question. While you allow everything for 15 minutes, nothing is asked; the history then notes "ohne Rückfrage, Freigabe bis" (without asking, allowed until) at each such step. It protects against accidents, not against an assistant with other ways to act.
- For its own test suite, Geisterhand can take the answer to this question from a file. That works only if the environment variable `GEISTERHAND_RUECKFRAGE_TEST` was set when Geisterhand was started, only for windows whose title begins with "GH " and whose handle is listed in that file, and never in admin mode. No tool can set it. Whoever can start Geisterhand with their own environment could also switch the question off in the settings file.
- Redaction recognises known formats. A password written as ordinary text in a note is not recognised. Pictures (`bild`) are not redacted. It keeps such data from reaching the assistant in passing; it does not stop an assistant that is determined to get it.
- The history is there so that you can see what was done. It therefore keeps the names of the elements that were operated, window titles, and what the assistant asked for (search words, the arguments of a started program).
- After you sign in to a website on the hidden screen, the assistant can use that session.
- Text in windows and on web pages can contain instructions aimed at the AI. Geisterhand tells the AI to treat such text as content, but it cannot enforce that.

## Reporting a problem

Please open an [issue](https://github.com/Boschkoo/geisterhand-ultra/issues) that only says you found a security problem, without the details. You will then get a private way to send them.

---

## Deutsch

Geisterhand gibt einem KI-Assistenten weitreichenden Zugriff auf einen Windows-PC. Hier steht, was dich schützt, was nicht, und wie du ein Problem meldest.

## Was dich schützt

- **Passwortfelder** werden nie gelesen und nie ausgefüllt.
- **Sicherheitsabfragen von Windows** (Admin-Rechte, Anmeldung) werden nie beantwortet.
- **Grundschutz** (von Haus aus an): Passwort-Manager und Krypto-Wallets sind von vornherein gesperrt. Erkannt werden sie am Programmnamen und am Fenstertitel, also auch ihre Seiten und Erweiterungen im Browser. Die Passwort-Seiten der Browser werden nicht geöffnet.
- **Schwärzen** (von Haus aus an): Zugangsschlüssel bekannter Dienste, private Schlüssel, Anmelde-Kopfzeilen und gültige Kartennummern (auch wenn Ablaufdatum oder Prüfnummer dahinter stehen) werden in allem, was die KI liest, durch einen Hinweis ersetzt.
- **Sperrliste:** Programme, die du nennst, werden weder gelesen noch bedient noch fotografiert.
- **Geisterhands eigenes Fenster** kann die KI nie lesen oder bedienen. Dort werden Sperrliste, Grundschutz, Schwärzen und Admin-Modus geschaltet.
- **Rückfrage vor heiklen Schritten** (von Haus aus an): Vor dem Senden, Löschen, Kaufen, Veröffentlichen und Überweisen fragt dich ein Fenster auf deinem Bildschirm. Es nimmt nur Klicks der echten Maus an, die KI kann es weder lesen noch bedienen, und ohne Antwort passiert nichts.
- **Zwischenablage:** Es gibt kein Werkzeug, das sie liest. Wird ein Text eingefügt, wird dein Inhalt gesichert und zurückgestellt.
- **Stopp-Schalter:** `Strg + Alt + Pause` hält die KI sofort an.
- **Der Admin-Modus** ist von Haus aus aus, braucht die Windows-Abfrage und endet nach einer Stunde. Befehlszeilen und die Registrierung bleiben darin gesperrt.
- **Es wird nichts verschickt.** Das Programm enthält keinen Netzwerk-Code. Verlauf und Protokoll bleiben in `%LOCALAPPDATA%\Geisterhand`. Getippter Text wird nur als Länge gespeichert, Gelesenes nur als Menge, der Titel eines gesperrten Fensters gar nicht; Zugangsschlüssel werden geschwärzt, und Adressen enden vor `?` und `#`.
- Die Verbindungen zwischen den Geisterhand-Prozessen sind auf dein eigenes Windows-Konto beschränkt.

## Was nicht

- **Es ist keine Abschottung.** Eine KI, die auch Befehle ausführen oder Programme starten kann, hat andere Wege zu deinen Daten, auch zur Einstellungsdatei in `%LOCALAPPDATA%\Geisterhand`.
- Sperrliste und Grundschutz vergleichen Namen und Titel. Ein Programm, das beides nicht zeigt, wird nicht erkannt. Eine Seite, die nur einen gesperrten Namen im Titel trägt, ist ebenfalls gesperrt.
- Die Rückfrage richtet sich nach der Aufschrift eines Knopfs, Links oder Menüpunkts, auf Deutsch und Englisch. Ein Knopf, der nur ein Bild ist oder „OK“ heißt, fällt nicht darunter, ebenso wenig Enter in einem Chat-Feld oder ein Klick auf einen Punkt in einem Fenster, dessen Inhalt Geisterhand nicht lesen kann. Vor Enter und der Leertaste sieht Geisterhand nach, welches Element in diesem Augenblick die Tastatur hat, auch nach einem Tabulator. Sagt ein Programm das nicht, oder löst Enter in einem Feld den Standardknopf eines Formulars aus, kommt keine Frage. Solange du für 15 Minuten alles erlaubst, wird nicht gefragt; im Verlauf steht dann bei jedem solchen Schritt „ohne Rückfrage, Freigabe bis“. Sie schützt vor Versehen, nicht vor einer KI, die andere Wege hat.
- Für die eigene Testreihe kann Geisterhand die Antwort auf diese Frage aus einer Datei nehmen. Das geht nur, wenn beim Start von Geisterhand die Umgebungsvariable `GEISTERHAND_RUECKFRAGE_TEST` gesetzt war, nur für Fenster, deren Titel mit „GH “ beginnt und deren Handle in dieser Datei steht, und nie im Admin-Modus. Kein Werkzeug kann sie setzen. Wer Geisterhand mit eigener Umgebung starten kann, könnte die Rückfrage auch in der Einstellungsdatei abschalten.
- Das Schwärzen erkennt bekannte Formen. Ein Passwort, das als gewöhnlicher Text in einer Notiz steht, erkennt es nicht. Bilder (`bild`) werden nicht geschwärzt. Es verhindert, dass so etwas nebenbei bei der KI landet; eine KI, die es darauf anlegt, hält es nicht auf.
- Der Verlauf ist dafür da, dass du nachsehen kannst, was getan wurde. Deshalb stehen dort die Namen der bedienten Elemente, Fenstertitel und das, wonach die KI gefragt hat (Suchwörter, die Angaben beim Start eines Programms).
- Meldest du dich auf dem versteckten Bildschirm bei einer Website an, kann die KI diese Anmeldung nutzen.
- Text in Fenstern und auf Webseiten kann Anweisungen an die KI enthalten. Geisterhand sagt der KI, dass solcher Text Inhalt ist, erzwingen kann es das nicht.

## Ein Problem melden

Bitte lege ein [Issue](https://github.com/Boschkoo/geisterhand-ultra/issues) an, in dem nur steht, dass du ein Sicherheitsproblem gefunden hast, ohne die Einzelheiten. Du bekommst dann einen vertraulichen Weg, sie zu schicken.
