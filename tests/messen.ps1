# Zeitmessung über MCP (stdio) gegen eine geisterhand.exe. Alles läuft auf dem versteckten Bildschirm, nur "fenster" sieht auch die Fenster des Nutzers.
#   powershell -NoProfile -ExecutionPolicy Bypass -File messen.ps1 -exe C:\...\geisterhand.exe -ergebnis C:\...\zeiten.txt
# Je Zeile: Name, Zahl der Läufe, Mittelwert (Median), langsame Läufe (90 %), schnellster Lauf, jeweils in Millisekunden.
# Der versteckte Bildschirm muss leer sein. Am Ende wird dort aufgeräumt.
# Mit -nur <Muster> werden nur die Messungen gemacht, deren Name auf das Muster passt, z. B. -nur 'lesen|druecken'.
param([string]$exe = '', [string]$ergebnis = '', [int]$runden = 15, [string]$nur = '')

$ErrorActionPreference = 'Stop'
$mcp = $null
$lese = $null
$letzteId = 0
$antworten = @{}
$zeilen = New-Object Collections.Generic.List[string]
$H = ''

function Schreib([string]$t) { try { [Console]::Out.WriteLine($t) } catch { }; $script:zeilen.Add($t) }

function StarteMcp {
    $i = New-Object Diagnostics.ProcessStartInfo
    $i.FileName = $script:exe
    $i.Arguments = 'mcp'
    $i.UseShellExecute = $false
    $i.CreateNoWindow = $true
    $i.RedirectStandardInput = $true
    $i.RedirectStandardOutput = $true
    $i.StandardOutputEncoding = New-Object Text.UTF8Encoding($false)
    $script:mcp = [Diagnostics.Process]::Start($i)
    $script:lese = $null
    $script:antworten = @{}
}

function Sende($nachricht) {
    $b = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $nachricht -Compress -Depth 10) + "`n")
    $s = $script:mcp.StandardInput.BaseStream
    $s.Write($b, 0, $b.Length)
    $s.Flush()
}

function Frage([string]$methode, $angaben, [int]$ms = 60000) {
    $script:letzteId++
    $k = [string]$script:letzteId
    Sende @{ jsonrpc = '2.0'; id = $script:letzteId; method = $methode; params = $angaben }
    $t = [Diagnostics.Stopwatch]::StartNew()
    while (-not $script:antworten.ContainsKey($k) -and $t.ElapsedMilliseconds -lt $ms) {
        if ($script:lese -eq $null) { $script:lese = $script:mcp.StandardOutput.ReadLineAsync() }
        if (-not $script:lese.Wait(200)) { continue }
        $zeile = $script:lese.Result
        $script:lese = $null
        if ($zeile -eq $null) { throw 'geisterhand.exe hat sich beendet.' }
        if ($zeile.Trim().Length -eq 0) { continue }
        $o = ConvertFrom-Json -InputObject $zeile
        if ($o.id -ne $null) { $script:antworten[[string]$o.id] = $o }
    }
    if (-not $script:antworten.ContainsKey($k)) { throw ($methode + ': keine Antwort nach ' + $ms + ' ms.') }
    return $script:antworten[$k]
}

function Rufe([string]$werkzeug, $angaben) {
    $a = Frage 'tools/call' @{ name = $werkzeug; arguments = $angaben }
    $r = @{ Text = ''; Fehler = $true }
    if ($a.error -ne $null) { $r.Text = 'MCP-Fehler: ' + $a.error.message; return $r }
    foreach ($teil in @($a.result.content)) { if ($teil.type -eq 'text') { $r.Text += [string]$teil.text } }
    $r.Fehler = [bool]$a.result.isError
    return $r
}

# Misst einen Aufruf mehrmals. Ein Fehler zählt mit und steht in der Zeile, damit kein schneller Fehler wie ein Erfolg aussieht.
function Miss([string]$name, [int]$n, [scriptblock]$tun) {
    if ($script:nur -ne '' -and $name -notmatch $script:nur) { return }
    $ms = New-Object Collections.Generic.List[double]
    $fehler = 0
    $zeichen = 0
    for ($i = 0; $i -lt $n; $i++) {
        $t = [Diagnostics.Stopwatch]::StartNew()
        $r = & $tun
        $t.Stop()
        $ms.Add($t.Elapsed.TotalMilliseconds)
        if ($r.Fehler) { $fehler++ }
        $zeichen = $r.Text.Length
    }
    $s = @($ms | Sort-Object)
    $median = $s[[int][Math]::Floor(($s.Count - 1) / 2)]
    $p90 = $s[[int][Math]::Floor(($s.Count - 1) * 0.9)]
    $z = '{0,-34} {1,3} Läufe  Mitte {2,6:0}  90% {3,6:0}  best {4,6:0} ms  {5,6} Zeichen' -f $name, $n, $median, $p90, $s[0], $zeichen
    if ($fehler -gt 0) { $z += '  FEHLER: ' + $fehler }
    Schreib $z
}

function Handle([string]$titel, [int]$sek) {
    $t = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        $r = Rufe 'schirm' @{ aktion = 'fenster' }
        $m = [regex]::Match($r.Text, '(?m)^(0x[0-9A-Fa-f]+) \S+ "' + [regex]::Escape($titel))
        if ($m.Success) { return $m.Groups[1].Value }
        if ($t.Elapsed.TotalSeconds -ge $sek) { return '' }
        Start-Sleep -Milliseconds 250
    }
}

function Nummer([string]$fenster, [string]$suche, [string]$typ) {
    $r = Rufe 'lesen' @{ fenster = $fenster; suche = $suche; typ = $typ; alles = $true }
    $m = [regex]::Match($r.Text, '(?m)^\s*(\d+) ' + $typ + ' "' + [regex]::Escape($suche) + '"')
    if ($m.Success) { return [int]$m.Groups[1].Value }
    return 0
}

function BeendeLeerenDienst([string]$v) {
    $c = New-Object IO.Pipes.NamedPipeClientStream('.', ('geisterhand-schirm-' + $v), [IO.Pipes.PipeDirection]::InOut)
    try {
        $c.Connect(300)
        $b = [Text.Encoding]::UTF8.GetBytes('{"w":"ende","p":{}}' + "`n")
        $c.Write($b, 0, $b.Length)
        $c.Flush()
        Start-Sleep -Milliseconds 800
    } catch { } finally { $c.Dispose() }
}

$v = ''
$gestartet = $false
try {
    if ($exe -eq '' -or -not (Test-Path -LiteralPath $exe)) { throw ('Die Angabe -exe fehlt oder stimmt nicht: ' + $exe) }
    $exe = (Resolve-Path -LiteralPath $exe).ProviderPath

    # Anlauf: vom Start des Programms bis zur ersten Antwort, dreimal.
    $anlauf = New-Object Collections.Generic.List[double]
    for ($i = 0; $i -lt 3; $i++) {
        $t = [Diagnostics.Stopwatch]::StartNew()
        StarteMcp
        $a = Frage 'initialize' @{ protocolVersion = '2025-06-18'; capabilities = @{}; clientInfo = @{ name = 'messen'; version = '1' } }
        $t.Stop()
        $anlauf.Add($t.Elapsed.TotalMilliseconds)
        $v = [string]$a.result.serverInfo.version
        if ($i -lt 2) { try { $mcp.StandardInput.Close() } catch { }; [void]$mcp.WaitForExit(5000) }
    }
    $s = @($anlauf | Sort-Object)
    Schreib ('Geisterhand ' + $v + ', ' + (Get-Date -Format 'dd.MM.yyyy HH:mm') + ', ' + (Get-Item -LiteralPath $exe).Length + ' Bytes')
    Schreib ('{0,-34} {1,3} Läufe  Mitte {2,6:0}  90% {3,6:0}  best {4,6:0} ms' -f 'Anlauf bis zur ersten Antwort', 3, $s[1], $s[2], $s[0])
    Sende @{ jsonrpc = '2.0'; method = 'notifications/initialized' }

    $t = [Diagnostics.Stopwatch]::StartNew()
    $l = Frage 'tools/list' @{}
    Schreib ('{0,-34} {1,3} Läufe  Mitte {2,6:0}  ({3} Werkzeuge)' -f 'Werkzeugliste, erster Abruf', 1, $t.Elapsed.TotalMilliseconds, @($l.result.tools).Count)

    $r = Rufe 'schirm' @{ aktion = 'fenster' }
    if ($r.Fehler -or $r.Text -match '(?m)^0x') { throw ('Der versteckte Bildschirm ist nicht leer, die Messung rührt ihn nicht an. ' + $r.Text) }
    BeendeLeerenDienst $v

    $gestartet = $true
    $t = [Diagnostics.Stopwatch]::StartNew()
    $r = Rufe 'schirm' @{
        aktion = 'start'
        pfad = (Join-Path $env:SystemRoot 'System32\conhost.exe')
        argumente = ('--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $PSScriptRoot 'testfenster.ps1') + '"')
    }
    Schreib ('{0,-34} {1,3} Läufe  Mitte {2,6:0}' -f 'Arbeitsprozess und erstes Programm', 1, $t.Elapsed.TotalMilliseconds)
    $H = Handle 'GH Testfenster' 25
    if ($H -eq '') { throw 'Das Testfenster ist nicht aufgegangen.' }

    Miss 'fenster (alle)' $runden { Rufe 'fenster' @{} }
    Miss 'schirm fenster' $runden { Rufe 'schirm' @{ aktion = 'fenster' } }
    Miss 'lesen Testfenster, alles' $runden { Rufe 'lesen' @{ fenster = $H; alles = $true } }
    Miss 'lesen Testfenster über Titel' $runden { Rufe 'lesen' @{ fenster = 'GH Testfenster' } }
    Miss 'lesen mit suche' $runden { Rufe 'lesen' @{ fenster = $H; suche = 'Zaehler'; alles = $true } }
    Miss 'druecken über Name' $runden { Rufe 'druecken' @{ fenster = $H; name = 'Zaehlen'; typ = 'Button' } }
    $nr = Nummer $H 'Zaehlen' 'Button'
    Miss 'druecken über Nummer' $runden { Rufe 'druecken' @{ nr = $nr } }
    Miss 'klick über Name' $runden { Rufe 'klick' @{ fenster = $H; name = 'Zaehlen'; typ = 'Button' } }
    Miss 'Kästchen umschalten' $runden { Rufe 'druecken' @{ fenster = $H; name = 'Kaestchen'; typ = 'CheckBox' } }
    Miss 'schreiben ins Textfeld' $runden { Rufe 'schreiben' @{ fenster = $H; name = 'Textfeld'; typ = 'Edit'; text = 'Messung 12345' } }
    Miss 'tasten ins Textfeld' $runden { Rufe 'tasten' @{ fenster = $H; name = 'Textfeld'; typ = 'Edit'; text = 'abc' } }
    Miss 'text aus dem Textfeld' $runden { Rufe 'text' @{ fenster = $H; name = 'Textfeld'; typ = 'Edit' } }
    Miss 'menue lesen' $runden { Rufe 'menue' @{ fenster = $H } }
    Miss 'bild vom Fenster' 6 { Rufe 'bild' @{ fenster = $H } }
    $schritt = @{ werkzeug = 'druecken'; fenster = $H; name = 'Zaehlen'; typ = 'Button' }
    Miss 'folge mit 5 Schritten' 6 { Rufe 'folge' @{ schritte = @($schritt, $schritt, $schritt, $schritt, $schritt) } }

    $seite = ([Uri](Join-Path $PSScriptRoot 'lang.html')).AbsoluteUri
    $t = [Diagnostics.Stopwatch]::StartNew()
    $r = Rufe 'schirm' @{ aktion = 'edge'; url = $seite }
    Schreib ('{0,-34} {1,3} Läufe  Mitte {2,6:0}' -f 'Edge mit Seite öffnen', 1, $t.Elapsed.TotalMilliseconds)
    $W = Handle 'GH Lange Seite' 20
    if ($W -ne '') {
        $t = [Diagnostics.Stopwatch]::StartNew()
        do { $r = Rufe 'lesen' @{ fenster = $W }; $fertig = $r.Text -match 'Kapitel 8'; if (-not $fertig) { Start-Sleep -Milliseconds 400 } } while (-not $fertig -and $t.Elapsed.TotalSeconds -lt 10)
        Miss 'Webseite lesen (Übersicht)' $runden { Rufe 'lesen' @{ fenster = $W } }
        Miss 'Webseite lesen, max=250' $runden { Rufe 'lesen' @{ fenster = $W; max = 250 } }
        Miss 'Webseite lesen mit suche' $runden { Rufe 'lesen' @{ fenster = $W; suche = 'Kapitel 3' } }
        Miss 'Webseite: Kästchen umschalten' $runden { Rufe 'druecken' @{ fenster = $W; name = 'Zustimmen'; typ = 'CheckBox' } }
        Miss 'Webseite: Feld füllen' $runden { Rufe 'schreiben' @{ fenster = $W; name = 'Vorname'; typ = 'Edit'; text = 'Erika' } }
        Miss 'Webseite: ganzer Text' 6 { Rufe 'text' @{ fenster = $W; name = 'GH Lange Seite'; typ = 'Document'; max = 20000 } }
    }
    else { Schreib 'Edge ist nicht aufgegangen, die Messungen an der Webseite fehlen.' }
}
catch { Schreib ('ABBRUCH: ' + $_.Exception.Message) }
finally {
    try {
        if ($gestartet) {
            [void](Rufe 'schirm' @{ aktion = 'aufraeumen' })
            $r = Rufe 'schirm' @{ aktion = 'fenster' }
            if ($v -and $r.Text -notmatch '(?m)^0x') { BeendeLeerenDienst $v }
        }
    } catch { Schreib ('Aufräumen: ' + $_.Exception.Message) }
    try { $mcp.StandardInput.Close() } catch { }
    try { if (-not $mcp.WaitForExit(5000)) { $mcp.Kill() } } catch { }
    if ($ergebnis -ne '') { [IO.File]::WriteAllLines($ergebnis, $zeilen, (New-Object Text.UTF8Encoding($true))) }
}
