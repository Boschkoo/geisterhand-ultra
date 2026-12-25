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
$fristMs = 240000
$anzahlOk = 0; $anzahlFehler = 0; $datei = $null; $mcp = $null; $lese = $null; $zu = $false; $haengt = $false; $letzteId = 0; $antworten = @{}; $umgebung = @{}
$marke = 'gh-spiel-' + $PID
$antwortDatei = Join-Path $env:TEMP ($marke + '-antwort.txt')
$wache = Join-Path $env:TEMP ($marke + '.txt')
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
        # Hinter dem Spiel wäre Edge ganz verdeckt und zeichnete nicht mehr. Beim Nutzer liegt es auf einem zweiten Bildschirm: Das wird hier so nachgestellt.
        $prozesse += Start-Process -FilePath $pfad -PassThru -ArgumentList ('--user-data-dir="' + $profilOrdner + '"'), '--no-first-run', '--no-default-browser-check', '--disable-features=CalculateNativeWinOcclusion', '--window-size=1000,700', '--new-window', $seite
        $edgeFenster = Echt 'GH Vollbild' 40
        [void](Rufe 'warten' @{ fenster = $edgeFenster; suche = 'Ganz unten'; sekunden = 20 } 25)
    }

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

    # Auf dem versteckten Bildschirm geht derweil alles, und beim Nutzer kommt davon nichts nach vorn.
    Schritt 'versteckt: Programm starten' 'schirm' @{ aktion = 'start'; pfad = (Join-Path $env:SystemRoot 'System32\conhost.exe'); argumente = ('--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $PSScriptRoot 'testfenster.ps1') + '"') } 'gestartet'
    $t = [Diagnostics.Stopwatch]::StartNew()
    do { Start-Sleep -Milliseconds 300; $m = [regex]::Match((Rufe 'schirm' @{ aktion = 'fenster' }).Text, '(?m)^(0x[0-9A-Fa-f]+) \S+ "GH Testfenster') } while (-not $m.Success -and $t.Elapsed.TotalSeconds -lt 25)
    if (-not $m.Success) { throw 'Kein Testfenster auf dem versteckten Bildschirm.' }
    $dort = $m.Groups[1].Value
    [IO.File]::WriteAllText($antwortDatei, 'ja ' + $testFenster)      # das versteckte steht mit Absicht nicht dabei: Dort kommt die Rückfrage wirklich
    Schritt 'versteckt: Knopf' 'druecken' @{ fenster = $dort; name = 'Zaehlen'; typ = 'Button' } '^(?!Aufgeschoben|Fehler)' 'Zaehler: ?1'
    Schritt 'versteckt: Textfeld' 'schreiben' @{ fenster = $dort; name = 'Textfeld'; typ = 'Edit'; text = 'im Spiel' } '^Text gesetzt' 'Textinhalt: ?im Spiel'
    Schritt 'versteckt: Menü' 'menue' @{ fenster = $dort; waehlen = 'Datei > Neu' } '^(?!Aufgeschoben|Fehler)'
    Schritt 'versteckt: Fenster nach vorn' 'fensteraktion' @{ fenster = $dort; aktion = 'vorn' } '^(?!Aufgeschoben)'
    # Die Rückfrage ist das einzige Fenster, das Geisterhand dem Nutzer ins Vollbild stellen darf. Es darf den Fokus nicht nehmen.
    $vor = @(Mitschrift).Count
    $frage = Auftrag 'tools/call' @{ name = 'druecken'; arguments = @{ fenster = $dort; name = 'Loeschen'; typ = 'Button' } }
    $t = [Diagnostics.Stopwatch]::StartNew()
    do { Lies 200; $da = [Gh.Lage]::FindWindowW([IntPtr]::Zero, 'Geisterhand fragt nach') } while ($da -eq [IntPtr]::Zero -and $t.Elapsed.TotalSeconds -lt 10)
    Start-Sleep -Milliseconds 1500
    $neu = @(@(Mitschrift | Select-Object -Skip $vor) -notmatch '^gemeldet ')
    Pruefe 'die Rückfrage geht auf und nimmt den Fokus nicht' ($da -ne [IntPtr]::Zero -and $neu.Count -eq 0) ('offen: ' + ($da -ne [IntPtr]::Zero) + '; ' + ($neu -join '; '))
    Sende @{ jsonrpc = '2.0'; method = 'notifications/cancelled'; params = @{ requestId = $frage; reason = 'Prüfung' } }
    Start-Sleep -Milliseconds 1500
    Schritt 'versteckt: schließen' 'fensteraktion' @{ fenster = $dort; aktion = 'schliessen' } 'Schließen angefordert'

    # Gegenprobe: Merkt die Mitschrift es überhaupt? Ohne Vollbild darf „vorn“ ein Fenster holen, und genau das muss dort stehen.
    [IO.File]::WriteAllText($wache + '.klein', '')
    Start-Sleep -Milliseconds 700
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
    BeendeMcp
    foreach ($p in $prozesse) { try { if (-not $p.HasExited) { [void](& taskkill.exe /PID $p.Id /T /F 2>$null) } } catch { } }
    Start-Sleep -Milliseconds 500
    foreach ($f in $antwortDatei, $wache, ($wache + '.klein'), ($wache + '.ende')) { try { [IO.File]::Delete($f) } catch { } }
    if (Test-Path -LiteralPath $profilOrdner) { try { Remove-Item -LiteralPath $profilOrdner -Recurse -Force } catch { } }
    Schreib ('fertig: ' + $anzahlOk + ' ok, ' + $anzahlFehler + ' Fehler')
    if ($datei -ne $null) { $datei.Dispose() }
}
exit $anzahlFehler
