# Holt Geisterhand den Nutzer aus dem Spiel? Diese Prüfung läuft auf dem echten Bildschirm: Ein Fenster „GH Spiel“ füllt ihn ganz und schreibt jeden
# Wechsel im Vordergrund mit (spiel.ps1), während Geisterhand die Fenster dahinter bedient. Kommt auch nur für einen Augenblick eines nach vorn, ist das ein Fehler.
#
# Sie nimmt den Bildschirm für etwa zwei Minuten ganz in Beschlag. Deshalb läuft sie nur mit -stoert und nie, solange jemand im Vollbild ist oder OBS läuft.
# Edge gehört nur mit -edge dazu: Es öffnet sich sichtbar mit einem eigenen leeren Profil. Gedacht für GitHub.
#   powershell -NoProfile -ExecutionPolicy Bypass -File vollbild.ps1 -exe C:\...\geisterhand.exe -ergebnis C:\...\vollbild.txt -stoert [-edge]
param([string]$exe = '', [string]$ergebnis = '', [switch]$stoert, [switch]$edge)

$ErrorActionPreference = 'Stop'
if (-not $stoert) { 'Diese Prüfung nimmt den ganzen Bildschirm. Nur mit -stoert, wenn gerade niemand am PC sitzt.'; exit 1 }
Add-Type -Namespace Gh -Name Lage -MemberDefinition '[DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int stand); [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(IntPtr klasse, string titel);'
$stand = 0
[void][Gh.Lage]::SHQueryUserNotificationState([ref]$stand)      # 2 = Programm im Vollbild, 3 = Spiel, 4 = Vorführung
if ((2, 3, 4 -contains $stand) -or (Get-Process -Name obs64 -ErrorAction SilentlyContinue)) { 'Es läuft ein Programm im Vollbild oder OBS. Nichts gestartet.'; exit 1 }

$uhr = [Diagnostics.Stopwatch]::StartNew()
$fristMs = 330000
$anzahlOk = 0; $anzahlFehler = 0; $datei = $null; $mcp = $null; $lese = $null; $zu = $false; $haengt = $false; $letzteId = 0; $antworten = @{}; $umgebung = @{}
$marke = 'gh-spiel-' + $PID
$antwortDatei = Join-Path $env:TEMP ($marke + '-antwort.txt')
$wache = Join-Path $env:TEMP ($marke + '.txt')
$probeOrdner = Join-Path $env:TEMP ($marke + '-ordner')
$dort = ''; $dortFenster = ''; $offen = [IntPtr]::Zero
$profilOrdner = Join-Path $env:TEMP ($marke + '-edge')
$prozesse = @()

# Die Verbindung zu geisterhand.exe ist dieselbe wie in reihe.ps1: Die Funktionen kommen von dort.
$baum = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'reihe.ps1'), [ref]$null, [ref]$null)
foreach ($f in $baum.FindAll({ param($a) $a -is [Management.Automation.Language.FunctionDefinitionAst] }, $false)) {
    if ('Schreib', 'Kurz', 'Pruefe', 'StarteMcp', 'BeendeMcp', 'Sende', 'Auftrag', 'Lies', 'Warte', 'Rufe' -contains $f.Name) { . ([ScriptBlock]::Create($f.Extent.Text)) }
}

function StarteSkript([string]$name, [string]$weitere) {
    $i = New-Object Diagnostics.ProcessStartInfo 'powershell.exe', ('-NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $PSScriptRoot $name) + '" ' + $weitere)
    $i.UseShellExecute = $false
    $i.CreateNoWindow = $true
    $script:prozesse += [Diagnostics.Process]::Start($i)
}

# Das Fenster mit diesem Titel auf dem versteckten Bildschirm.
function Dort([string]$titel, [int]$sek) {
    $t = [Diagnostics.Stopwatch]::StartNew()
    do {
        $m = [regex]::Match((Rufe 'schirm' @{ aktion = 'fenster' }).Text, '(?m)^(0x[0-9A-Fa-f]+) \S+ "' + [regex]::Escape($titel))
        if ($m.Success) { return $m.Groups[1].Value }
        Start-Sleep -Milliseconds 300
    } while ($t.Elapsed.TotalSeconds -lt $sek)
    throw ('Auf dem versteckten Bildschirm fehlt: ' + $titel + '; da ist: ' + ((Rufe 'schirm' @{ aktion = 'fenster' }).Text -replace '\s*[\r\n]+\s*', ' / '))
}

function Echt([string]$titel, [int]$sek) {
    $t = [Diagnostics.Stopwatch]::StartNew()
    while ($t.Elapsed.TotalSeconds -lt $sek) {
        $r = Rufe 'fenster' @{ filter = $titel }
        $m = [regex]::Match($r.Text, '(?m)^(0x[0-9A-Fa-f]+) \S+ "' + [regex]::Escape($titel))
        if ($m.Success) { return $m.Groups[1].Value }
        Start-Sleep -Milliseconds 250
    }
    throw ('Kein Fenster "' + $titel + '".')
}

function Mitschrift {
    if (-not (Test-Path -LiteralPath $script:wache)) { return @() }
    $s = New-Object IO.FileStream($script:wache, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    try { return @((New-Object IO.StreamReader($s, [Text.Encoding]::UTF8)).ReadToEnd() -split "`n" | Where-Object { $_ -ne '' }) } finally { $s.Dispose() }
}

# Ein Schritt: Die Antwort muss passen, und in der ganzen Zeit darf kein anderes Fenster nach vorn gekommen sein.
function Schritt([string]$name, [string]$werkzeug, $angaben, [string]$muster, [string]$danach = '') {
    $vor = @(Mitschrift).Count
    $r = Rufe $werkzeug $angaben 30
    Start-Sleep -Milliseconds 700
    $gut = $r.Text -match $muster
    $sagt = $r.Text
    if ($danach -ne '') {
        $l = Rufe 'lesen' @{ fenster = $angaben.fenster; suche = ($danach -split ':')[0] + ':'; alles = $true }
        $gut = $gut -and $l.Text -match $danach
        $sagt += ' // ' + $l.Text
    }
    $neu = @(Mitschrift | Select-Object -Skip $vor)
    $nurGemeldet = @($neu -match '^gemeldet ')
    if ($nurGemeldet.Count -gt 0) { Schreib ('Nur gemeldet, das Spiel blieb vorn (' + $name + '): ' + ($nurGemeldet -join '; ')) }
    $neu = @($neu -notmatch '^gemeldet ')
    Pruefe ($name) $gut $sagt
    Pruefe ($name + ': nichts kommt nach vorn') ($neu.Count -eq 0) (($neu -join '; ') + ' :: ' + $r.Text)
}

try {
    if ($ergebnis -ne '') { $datei = New-Object IO.StreamWriter($ergebnis, $false, (New-Object Text.UTF8Encoding($true))); $datei.AutoFlush = $true }
    if ($exe -eq '' -or -not (Test-Path -LiteralPath $exe)) { throw ('Die Angabe -exe fehlt oder stimmt nicht: ' + $exe) }
    $exe = (Resolve-Path -LiteralPath $exe).ProviderPath
    StarteMcp
    if ((Warte (Auftrag 'initialize' @{ protocolVersion = '2025-06-18'; capabilities = @{}; clientInfo = @{ name = 'vollbild'; version = '1' } }) 20000) -eq $null) { throw 'initialize: keine Antwort.' }
    Sende @{ jsonrpc = '2.0'; method = 'notifications/initialized' }

    StarteSkript 'testfenster.ps1' ''
    $testFenster = Echt 'GH Testfenster' 25
    [IO.File]::WriteAllText($antwortDatei, 'ja ' + $testFenster)
    if ($edge) {
        $pfad = @("${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe", "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe") | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        $seite = ([Uri](Join-Path $PSScriptRoot 'vollbild.html')).AbsoluteUri
        # Ohne Erweiterungen: Auf manchem PC richten sie sich in jedem neuen Profil selbst ein und öffnen Begrüßungsseiten vor der Testseite.
        # Hinter dem Spiel wäre Edge ganz verdeckt und zeichnete nicht mehr. Beim Nutzer liegt es auf einem zweiten Bildschirm: Das wird hier so nachgestellt.
        $prozesse += Start-Process -FilePath $pfad -PassThru -ArgumentList ('--user-data-dir="' + $profilOrdner + '"'), '--no-first-run', '--no-default-browser-check', '--disable-extensions', '--disable-features=CalculateNativeWinOcclusion', '--window-size=1000,700', '--new-window', $seite
        $edgeFenster = Echt 'GH Vollbild' 40
        [void](Rufe 'warten' @{ fenster = $edgeFenster; suche = 'Ganz unten'; sekunden = 20 } 25)
    }

    # Vor dem Vollbild: ein fremdes Programm auf dem versteckten Bildschirm und eins, das auf Zuruf einen Ordner öffnet.
    $conhost = Join-Path $env:SystemRoot 'System32\conhost.exe'
    $r = Rufe 'schirm' @{ aktion = 'start'; pfad = $conhost; argumente = ('--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $PSScriptRoot 'testfenster.ps1') + '"') }
    $dortFenster = Dort 'GH Testfenster' 25
    [void][IO.Directory]::CreateDirectory($probeOrdner)
    $befehl = 'for ($i = 0; $i -lt 1200 -and -not (Test-Path -LiteralPath ''' + $wache + '.ordner''); $i++) { Start-Sleep -Milliseconds 200 }; if ($i -lt 1200) { Start-Process -FilePath ''' + $probeOrdner + ''' }'
    $r = Rufe 'schirm' @{ aktion = 'start'; pfad = $conhost; argumente = ('--headless powershell.exe -NoProfile -EncodedCommand ' + [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($befehl))) }

    StarteSkript 'spiel.ps1' ('-datei "' + $wache + '"')
    $t = [Diagnostics.Stopwatch]::StartNew()
    while (@(Mitschrift) -notcontains 'bereit' -and $t.Elapsed.TotalSeconds -lt 20) { Start-Sleep -Milliseconds 200 }
    if (@(Mitschrift) -notcontains 'bereit') { throw 'Das Spiel kam nicht nach vorn.' }
    Start-Sleep -Milliseconds 500
    $r = Rufe 'fenster' @{ filter = 'GH' }
    Pruefe 'das Vollbild wird erkannt' ($r.Text -match 'Der Nutzer ist im Vollbild') $r.Text

    $auf = '^Aufgeschoben \(Vollbild-Schutz\)|^Postponed'
    # Nachsehen geht.
    Schritt 'lesen' 'lesen' @{ fenster = $testFenster } 'Zaehlen'
    Schritt 'text' 'text' @{ fenster = $testFenster; name = 'Textfeld'; typ = 'Edit' } '^(?!Aufgeschoben|Fehler)'
    Schritt 'bild' 'bild' @{ fenster = $testFenster } '^(?!Aufgeschoben|Fehler)'
    Schritt 'warten' 'warten' @{ fenster = $testFenster; suche = 'Zaehlen'; sekunden = 3 } '^(?!Aufgeschoben|Fehler)'

    # Alles andere wird aufgeschoben, und im Fenster ändert sich nichts.
    Schritt 'Mausrad' 'rollen' @{ fenster = $testFenster; name = 'Eintrag 05'; typ = 'ListItem'; richtung = 'runter' } $auf
    Schritt 'Textfeld' 'schreiben' @{ fenster = $testFenster; name = 'Textfeld'; typ = 'Edit'; text = 'im Spiel' } $auf
    Schritt 'Tippen' 'tasten' @{ fenster = $testFenster; name = 'Textfeld'; typ = 'Edit'; text = 'X' } $auf
    Schritt 'Einfügen' 'tasten' @{ fenster = $testFenster; name = 'Textfeld'; typ = 'Edit'; text = 'X'; einfuegen = $true } $auf
    Schritt 'Eingabetaste' 'tasten' @{ fenster = $testFenster; taste = 'enter' } $auf
    Schritt 'Knopf' 'druecken' @{ fenster = $testFenster; name = 'Zaehlen'; typ = 'Button' } $auf 'Zaehler: ?0'
    Schritt 'Klick' 'klick' @{ fenster = $testFenster; name = 'Zaehlen'; typ = 'Button' } $auf 'Zaehler: ?0'
    Schritt 'Regler' 'schreiben' @{ fenster = $testFenster; name = 'Regler'; typ = 'Slider'; text = '40' } $auf
    Schritt 'Menü' 'menue' @{ fenster = $testFenster; waehlen = 'Datei > Neu' } $auf
    foreach ($a in 'zeigen', 'minimieren', 'hinten', 'verschieben', 'groesse', 'vorn', 'schliessen') { Schritt ('Fenster ' + $a) 'fensteraktion' @{ fenster = $testFenster; aktion = $a } $auf }
    # Ob ein Programm beim Öffnen den Fokus nimmt, entscheidet es selbst. Deshalb darf gar nichts aufgehen, auch nicht aus einem schon laufenden Edge.
    $vorherOffen = (Rufe 'fenster' @{}).Text -replace '(?s)^Der Nutzer[^\n]*\n', ''
    Schritt 'starten' 'starten' @{ pfad = 'notepad.exe' } $auf
    Schritt 'starten mit vorn' 'starten' @{ pfad = 'notepad.exe'; vorn = $true } $auf
    Schritt 'Webseite öffnen' 'starten' @{ pfad = 'https://example.com' } $auf
    Schritt 'Edge mit neuem Fenster' 'starten' @{ pfad = 'msedge.exe'; argumente = '--new-window about:blank' } $auf
    Schritt 'Anmeldefenster' 'schirm' @{ aktion = 'anmelden'; url = 'https://example.com' } $auf
    Schritt 'Folge' 'folge' @{ schritte = @(@{ werkzeug = 'lesen'; fenster = $testFenster }, @{ werkzeug = 'starten'; pfad = 'notepad.exe' }) } 'Aufgeschoben|Postponed'
    if ($edge) {
        # Edge läuft schon beim Nutzer: So kam er am 25.12.2026 aus dem Spiel.
        Schritt 'Edge läuft schon: neues Fenster' 'starten' @{ pfad = $pfad; argumente = ('--user-data-dir="' + $profilOrdner + '" --new-window about:blank') } $auf
        Schritt 'Edge: rollen' 'rollen' @{ fenster = $edgeFenster; richtung = 'runter' } $auf
        Schritt 'Edge: Knopf' 'druecken' @{ fenster = $edgeFenster; name = 'Ganz unten'; typ = 'Button' } $auf
        Schritt 'Edge: Link' 'druecken' @{ fenster = $edgeFenster; name = 'Zur zweiten Seite'; typ = 'Hyperlink' } $auf
        Schritt 'Edge: Feld' 'schreiben' @{ fenster = $edgeFenster; name = 'Ort'; typ = 'Edit'; text = 'Bremen' } $auf
        Schritt 'Edge: lesen' 'lesen' @{ fenster = $edgeFenster; suche = 'Ganz unten'; alles = $true } 'Ganz unten'
    }
    Start-Sleep -Milliseconds 2000
    $jetztOffen = (Rufe 'fenster' @{}).Text -replace '(?s)^Der Nutzer[^\n]*\n', ''
    Pruefe 'nach allem Aufgeschobenen ist kein Fenster dazugekommen oder verschwunden' ($jetztOffen -eq $vorherOffen) ($vorherOffen + ' // jetzt: ' + $jetztOffen)

    # Auf dem versteckten Bildschirm geht die Arbeit an Webseiten weiter, und beim Nutzer kommt davon nichts nach vorn.
    # Andere Programme bleiben dort stehen: Lassen sie Windows etwas öffnen, geht es beim Nutzer auf.
    Schritt 'versteckt: Programm starten' 'schirm' @{ aktion = 'start'; pfad = 'cmd.exe' } $auf
    Schritt 'versteckt: Knopf in einem Programm' 'druecken' @{ fenster = $dortFenster; name = 'Zaehlen'; typ = 'Button' } $auf 'Zaehler: ?0'
    Schritt 'versteckt: Menü in einem Programm' 'menue' @{ fenster = $dortFenster; waehlen = 'Datei > Neu' } $auf
    Schritt 'versteckt: Programm lesen' 'lesen' @{ fenster = $dortFenster } 'Zaehlen'
    Schritt 'versteckt: Webseite öffnen' 'schirm' @{ aktion = 'edge'; url = ([Uri](Join-Path $PSScriptRoot 'verweise.html')).AbsoluteUri } 'Edge auf dem versteckten Bildschirm'
    $dort = Dort 'GH Verweise' 25
    [void](Rufe 'warten' @{ fenster = $dort; suche = 'Betreff'; sekunden = 15 } 20)
    [IO.File]::WriteAllText($antwortDatei, 'ja ' + $testFenster)      # das versteckte steht mit Absicht nicht dabei: Dort kommt die Rückfrage wirklich
    Schritt 'versteckt: Knopf der Seite' 'druecken' @{ fenster = $dort; name = 'Zähle hoch'; typ = 'Button' } '^(?!Aufgeschoben|Fehler)' 'Gezählt: 1'
    Schritt 'versteckt: Feld der Seite' 'schreiben' @{ fenster = $dort; name = 'Betreff'; typ = 'Edit'; text = 'im Spiel' } '^(?!Aufgeschoben|Fehler)'
    Schritt 'versteckt: Link aus dem Browser hinaus' 'druecken' @{ fenster = $dort; name = 'Fremder Verweis'; typ = 'Hyperlink' } $auf
    Schritt 'versteckt: derselbe Link angeklickt' 'klick' @{ fenster = $dort; name = 'Fremder Verweis'; typ = 'Hyperlink' } $auf
    # Die Aufschriften von Windows und Edge, deutsch und englisch: Auf GitHub läuft ein englisches Windows.
    if ((Get-UICulture).TwoLetterISOLanguageName -eq 'de') { $wort = @{ oeffnen = 'Öffnen'; organisieren = 'Organisieren'; dateiname = 'Dateiname:'; adresse = 'Adress- und Suchleiste'; frage = 'Website verlassen?'; verlassen = 'Verlassen' } }
    else { $wort = @{ oeffnen = 'Open'; organisieren = 'Organize'; dateiname = 'File name:'; adresse = 'Address and search bar'; frage = 'Leave site?'; verlassen = 'Leave' } }
    # Hochladen: Der Dateidialog der Seite liegt auf dem versteckten Bildschirm. Darin gehen Dateiname, Öffnen und Abbrechen, sonst nichts.
    Schritt 'versteckt: Dateidialog öffnen' 'druecken' @{ fenster = $dort; name = 'Anlage'; typ = 'Button' } '^(?!Aufgeschoben|Fehler)'
    $dialog = Dort $wort.oeffnen 20
    Schritt 'versteckt: Dateidialog, andere Knöpfe' 'druecken' @{ fenster = $dialog; name = $wort.organisieren } $auf
    Schritt 'versteckt: Dateidialog, klicken' 'klick' @{ fenster = $dialog; x = 400; y = 200; rechts = $true } $auf
    Schritt 'versteckt: Dateidialog, Dateiname' 'schreiben' @{ fenster = $dialog; name = $wort.dateiname; typ = 'Edit'; text = (Join-Path $PSScriptRoot 'tabelle.html') } '^(?!Aufgeschoben|Fehler)'
    Schritt 'versteckt: Dateidialog, bestätigen' 'tasten' @{ fenster = $dialog; name = $wort.dateiname; typ = 'Edit'; taste = 'enter' } '^(?!Aufgeschoben|Fehler)'
    $r = Rufe 'warten' @{ fenster = $dort; suche = 'Datei: tabelle.html'; sekunden = 10 } 15
    Pruefe 'versteckt: die Datei ist auf der Seite angekommen' (-not $r.Fehler) $r.Text
    # Die Rückfrage ist das einzige Fenster, das Geisterhand dem Nutzer ins Vollbild stellen darf. Es darf den Fokus nicht nehmen.
    # Hat der Nutzer dauerhaft erlaubt, muss derselbe Schritt ohne Frage durchgehen. Das Fenster wird dann einzeln gezeigt, mit demselben Startzustand (4).
    $immer = $false
    try { $immer = ([IO.File]::ReadAllText((Join-Path $env:LOCALAPPDATA 'Geisterhand\einstellungen.json')) | ConvertFrom-Json).rueckfrage -eq 'aus' } catch { }
    if ($immer) { Schritt 'versteckt: dauerhaft erlaubt, Löschen geht ohne Frage' 'druecken' @{ fenster = $dort; name = 'Löschen'; typ = 'Button' } 'gelöscht' }
    $vor = @(Mitschrift).Count
    $frage = $null
    if ($immer) {
        $daten = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('{"p":"probe","f":"GH Probe","a":"druecken","n":"Senden"}'))
        [void](New-Object -ComObject WScript.Shell).Run('"' + $exe + '" rueckfrage ' + $daten, 4, $false)
    }
    else { $frage = Auftrag 'tools/call' @{ name = 'druecken'; arguments = @{ fenster = $dort; name = 'Löschen'; typ = 'Button' } } }
    $t = [Diagnostics.Stopwatch]::StartNew()
    do { Lies 200; $da = [Gh.Lage]::FindWindowW([IntPtr]::Zero, 'Geisterhand fragt nach') } while ($da -eq [IntPtr]::Zero -and $t.Elapsed.TotalSeconds -lt 10)
    Start-Sleep -Milliseconds 1500
    $neu = @(@(Mitschrift | Select-Object -Skip $vor) -notmatch '^gemeldet ')
    Pruefe 'die Rückfrage geht auf und nimmt den Fokus nicht' ($da -ne [IntPtr]::Zero -and $neu.Count -eq 0) ('offen: ' + ($da -ne [IntPtr]::Zero) + '; ' + ($neu -join '; '))
    if ($immer) { Get-CimInstance Win32_Process -Filter ("Name='" + (Split-Path $exe -Leaf) + "'") | Where-Object { $_.CommandLine -match ' rueckfrage ' -and $_.ExecutablePath -eq $exe } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force } }
    else { Sende @{ jsonrpc = '2.0'; method = 'notifications/cancelled'; params = @{ requestId = $frage; reason = 'Prüfung' } } }
    Start-Sleep -Milliseconds 1500
    # Edges eigene Frage beim Verlassen einer Seite mit Eingaben: Ohne Antwort nimmt das Fenster nichts mehr an.
    Schritt 'versteckt: Entwurf beginnen' 'tasten' @{ fenster = $dort; name = 'Entwurf'; typ = 'Edit'; text = 'halb fertig' } '^(?!Aufgeschoben|Fehler)'
    Schritt 'versteckt: andere Adresse' 'schreiben' @{ fenster = $dort; name = $wort.adresse; typ = 'Edit'; text = 'about:blank' } '^(?!Aufgeschoben|Fehler)'
    Schritt 'versteckt: Adresse aufrufen' 'tasten' @{ fenster = $dort; name = $wort.adresse; typ = 'Edit'; taste = 'enter' } '^(?!Aufgeschoben|Fehler)'
    $frageDort = Dort $wort.frage 10
    Schritt 'versteckt: Website verlassen' 'druecken' @{ fenster = $frageDort; name = $wort.verlassen; typ = 'Button' } '^(?!Aufgeschoben|Fehler)'
    Schritt 'versteckt: schließen' 'fensteraktion' @{ fenster = $dort; aktion = 'schliessen' } 'Schließen angefordert'

    # Wie nötig ist die Sperre für andere Programme? Eins auf dem versteckten Bildschirm bittet jetzt Windows, einen Ordner zu öffnen, an Geisterhand vorbei.
    # Das ist eine Messung, keine Prüfung: Was Windows damit macht, liegt nicht in unserer Hand.
    $vor = @(Mitschrift).Count
    [IO.File]::WriteAllText($wache + '.ordner', '')
    Start-Sleep -Milliseconds 5000
    $offen = [Gh.Lage]::FindWindowW([IntPtr]::Zero, (Split-Path $probeOrdner -Leaf))
    if ($offen -eq [IntPtr]::Zero) { $offen = [Gh.Lage]::FindWindowW([IntPtr]::Zero, (Split-Path $probeOrdner -Leaf) + ' - Explorer') }
    if ($offen -eq [IntPtr]::Zero) { $offen = [Gh.Lage]::FindWindowW([IntPtr]::Zero, (Split-Path $probeOrdner -Leaf) + ' – Datei-Explorer') }
    $ordnerDort = [regex]::Match((Rufe 'schirm' @{ aktion = 'fenster' }).Text, '(?m)^(0x[0-9A-Fa-f]+) \S+ "' + [regex]::Escape((Split-Path $probeOrdner -Leaf)))
    Schreib ('Messung, Ordner vom versteckten Bildschirm aus geöffnet: beim Nutzer aufgegangen: ' + ($offen -ne [IntPtr]::Zero) + ', auf dem versteckten: ' + $ordnerDort.Success + '; Wechsel: ' + (Kurz (@(Mitschrift | Select-Object -Skip $vor) -join '; ')))

    # Gegenprobe: Merkt die Mitschrift es überhaupt? Ohne Vollbild darf „vorn“ ein Fenster holen, und genau das muss dort stehen.
    [IO.File]::WriteAllText($wache + '.klein', '')
    Start-Sleep -Milliseconds 700
    if ($ordnerDort.Success) { [void](Rufe 'fensteraktion' @{ fenster = $ordnerDort.Groups[1].Value; aktion = 'schliessen' }) }
    if ($offen -ne [IntPtr]::Zero) { [void](Rufe 'fensteraktion' @{ fenster = ('0x' + $offen.ToInt64().ToString('X')); aktion = 'schliessen' }) }
    if ($edge) {
        $vor = @(Mitschrift).Count
        $r = Rufe 'rollen' @{ fenster = $edgeFenster; richtung = 'runter' }
        Start-Sleep -Milliseconds 700
        Schreib ('Zum Vergleich, ohne Vollbild gerollt: ' + (Kurz ((@(Mitschrift | Select-Object -Skip $vor) -join '; ') + ' :: ' + $r.Text)))
    }
    if ($edge) {
        $vor = @(Mitschrift).Count
        $r = Rufe 'starten' @{ pfad = $pfad; argumente = ('--user-data-dir="' + $profilOrdner + '" --new-window about:blank') } 30
        Schreib ('Zum Vergleich, ohne Vollbild ein neues Edge-Fenster: ' + (Kurz ((@(Mitschrift | Select-Object -Skip $vor) -join '; ') + ' :: ' + $r.Text)))
    }
    $vor = @(Mitschrift).Count
    $r = Rufe 'fensteraktion' @{ fenster = $testFenster; aktion = 'vorn' }
    Start-Sleep -Milliseconds 700
    Pruefe 'Gegenprobe: ein Fenster, das nach vorn kommt, steht in der Mitschrift' (@(@(Mitschrift | Select-Object -Skip $vor) -match '^vorn .*GH Testfenster').Count -gt 0) (((Mitschrift) -join '; ') + ' :: ' + $r.Text)
}
catch { Pruefe 'Ablauf' $false $_.Exception.Message }
finally {
    [IO.File]::WriteAllText($wache + '.ende', '')
    Start-Sleep -Milliseconds 500
    foreach ($h in $dort, $dortFenster) { if ($h -ne '') { try { [void](Rufe 'fensteraktion' @{ fenster = $h; aktion = 'schliessen' }) } catch { } } }
    BeendeMcp
    foreach ($p in $prozesse) { try { if (-not $p.HasExited) { [void](& taskkill.exe /PID $p.Id /T /F 2>$null) } } catch { } }
    Start-Sleep -Milliseconds 500
    foreach ($f in $antwortDatei, $wache, ($wache + '.klein'), ($wache + '.ende'), ($wache + '.ordner')) { try { [IO.File]::Delete($f) } catch { } }
    if (Test-Path -LiteralPath $probeOrdner) { try { [IO.Directory]::Delete($probeOrdner) } catch { } }
    if (Test-Path -LiteralPath $profilOrdner) { try { Remove-Item -LiteralPath $profilOrdner -Recurse -Force } catch { } }
    Schreib ('fertig: ' + $anzahlOk + ' ok, ' + $anzahlFehler + ' Fehler')
    if ($datei -ne $null) { $datei.Dispose() }
}
exit $anzahlFehler
