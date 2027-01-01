# Testreihe über MCP (stdio) gegen eine geisterhand.exe. Alles läuft auf dem versteckten Bildschirm.
# Start ohne Konsolenfenster:
#   conhost.exe --headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File reihe.ps1 -exe C:\...\geisterhand.exe -version 0.13.0 -ergebnis C:\...\ergebnis.txt
# -version ist die Version, die sich über MCP melden muss (Program.Version). Rückgabewert: Zahl der Fehler.
#
# Was testfenster.ps1 bereitstellen muss (Titel "GH Testfenster"):
#   Knöpfe: Zaehlen, Gesperrter Knopf (aus), Dialog oeffnen (Fenster "GH Dialog ..." mit Knopf "Dialog schliessen"), Titel aendern ("GH Testfenster 2")
#   Felder: Textfeld, Kennwort (Inhalt "streng-geheim"), Kaestchen, Auswahlfeld (Rot, Gruen, Blau), Regler (0 bis 100), Liste (Eintrag 01 bis 40), Baum (Wurzel > Blatt 1, Blatt 2)
#   Menüleiste: Datei > Neu, Speichern, Drucken (aus); Ansicht > Zoom > Gross, Klein.  Rechtsklick auf "Rechtsklickfeld": Kopieren, Einfuegen
#   Kasten "Zeilen": "Zeile A" bis "Zeile E" mit je einem Knopf "Loeschen"; dazu "Zeile einfuegen" (oben) und "Zeile C entfernen"
#   Liste ohne Namen: "Posten 1" bis "Posten 3" mit je einem Knopf "Weg"; dazu "Posten einfuegen" (oben) und "Nur Posten 3 lassen"
#   Standzeilen "Wort: Wert": Zaehler, Textinhalt, Passwortlaenge, Haken (an/aus), Gewaehlt, Listenwahl, Baumwahl, Reglerstand, Menuewahl,
#   Kontextwahl, Letzte Zeile, Letzter Posten, Treffer (zählt jeden Knopf in den beiden Listen), Tabellenwahl, Still, Spaet, Rad
#   Ab 0.14: Liste "Tabelle" mit den Spalten Name, Groesse, Datum und 20 Zeilen ("Datei 01" ...); "Stiller Knopf" (zählt, zeigt aber nichts) und
#   "Still zeigen"; "Spaeter aendern" (setzt nach 1,5 s "Spaet: da"); "Haenger" (das Fenster reagiert 9 s nicht); "Tresor oeffnen" und
#   "Tresor schliessen" (Fenster "GH KeePass Probe"); Fläche "Radfeld" (zählt die Rasten des Mausrads in "Rad")
# testfenster2.ps1 (Titel "GH Stufe 2") gehört zu den Prüfungen ab 0.15: Rückfrage, Texterkennung, Teilantwort, Dialoge, alte Teile, Einfügen, Ziehen.
#
# vollbild.ps1 prüft auf dem echten Bildschirm, dass kein Schritt den Nutzer aus einem Spiel holt. Das geht hier nicht: Der versteckte kennt keinen Vordergrund.
#
# Die Rückfrage vor heiklen Schritten beantwortet hier eine Datei (GEISTERHAND_RUECKFRAGE_TEST), sonst ginge bei jedem Lauf ein Fenster beim Nutzer auf.
# Das gilt nur für Fenster, deren Titel mit "GH " beginnt.
#
# Nicht geprüft wird der Stopp-Schalter: Seine Datei gilt für jede Geisterhand auf diesem PC, auch für eine, mit der gerade jemand arbeitet.
# Die Prüfungen setzen die Vorgaben voraus: Grundschutz und Schwärzen sind an.
# -nur lässt einzelne Gruppen laufen, zum Beispiel -nur PruefeRueckfrage,PruefeZiehen (das ersetzt die ganze Reihe nicht).
param([string]$exe = '', [string]$version = '', [string]$ergebnis = '', [string]$nur = '')

$ErrorActionPreference = 'Stop'
$uhr = [Diagnostics.Stopwatch]::StartNew()
$fristMs = 600000              # danach nur noch aufräumen, damit die ganze Reihe unter 620 s bleibt
$beginn = Get-Date
$anzahlOk = 0
$anzahlFehler = 0
$datei = $null
$mcp = $null
$lese = $null
$zu = $false
$haengt = $false
$letzteId = 0
$antworten = @{}
$abgebrochen = @()
$gestartet = $false
$H = ''
$H2 = ''
$antwortDatei = Join-Path $env:TEMP ('gh-rueckfrage-' + $PID + '.txt')
$antwort = 'ja'
$erlaubt = @()                 # nur für diese Fenster gilt die Antwort: Handle trägt jedes ein, das es findet
$marke = 'geheim' + [Guid]::NewGuid().ToString('N').Substring(0, 10)      # steht als ?token=… in einer Adresse und darf in keinem Protokoll landen

# ---------------------------------------------------------------- Ausgabe

function Schreib([string]$t) {
    try { [Console]::Out.WriteLine($t) } catch { }
    if ($script:datei -ne $null) { $script:datei.WriteLine($t) }
}

function Kurz([string]$t) {
    $t = ($t -replace '\s*\r?\n\s*', ' / ').Trim()
    if ($t.Length -gt 600) { $t = $t.Substring(0, 600) + '...' }
    return $t
}

function Pruefe([string]$name, [bool]$gut, [string]$antwort) {
    if ($gut) { $script:anzahlOk++; Schreib ('ok ' + $name) }
    else { $script:anzahlFehler++; Schreib ('FEHLER ' + $name + ' :: ' + (Kurz $antwort)) }
}

# ---------------------------------------------------------------- MCP

function StarteMcp {
    $i = New-Object Diagnostics.ProcessStartInfo
    $i.FileName = $script:exe
    $i.Arguments = 'mcp'
    $i.UseShellExecute = $false
    $i.CreateNoWindow = $true
    $i.RedirectStandardInput = $true
    $i.RedirectStandardOutput = $true
    $i.StandardOutputEncoding = New-Object Text.UTF8Encoding($false)
    $i.EnvironmentVariables['GEISTERHAND_RUECKFRAGE_TEST'] = $script:antwortDatei
    foreach ($k in @($script:umgebung.Keys)) { $i.EnvironmentVariables[$k] = $script:umgebung[$k] }
    $script:mcp = [Diagnostics.Process]::Start($i)
    $script:lese = $null
    $script:zu = $false
    $script:haengt = $false
    $script:antworten = @{}
}

# Zusätzliche Umgebungsvariablen für den nächsten Anschluss.
$umgebung = @{}

function BeendeMcp {
    if ($script:mcp -eq $null) { return }
    try { $script:mcp.StandardInput.Close() } catch { }
    try { if (-not $script:mcp.WaitForExit(5000)) { $script:mcp.Kill() } } catch { }
    $script:mcp = $null
}

function Sende($nachricht) {
    # Rohe Bytes: Der StreamWriter von Windows PowerShell nähme die Zeichentabelle der Konsole statt UTF-8.
    $b = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $nachricht -Compress -Depth 10) + "`n")
    $s = $script:mcp.StandardInput.BaseStream
    $s.Write($b, 0, $b.Length)
    $s.Flush()
}

function Auftrag([string]$methode, $angaben) {
    $script:letzteId++
    Sende @{ jsonrpc = '2.0'; id = $script:letzteId; method = $methode; params = $angaben }
    return $script:letzteId
}

# Nimmt höchstens eine Zeile an und legt sie unter ihrer Nummer ab. Antworten dürfen in beliebiger Reihenfolge kommen.
function Lies([int]$ms) {
    if ($script:zu) { return }
    if ($script:lese -eq $null) { $script:lese = $script:mcp.StandardOutput.ReadLineAsync() }
    $da = $false
    try { $da = $script:lese.Wait([Math]::Max(0, $ms)) } catch { $script:zu = $true; return }
    if (-not $da) { return }
    $zeile = $script:lese.Result
    $script:lese = $null
    if ($zeile -eq $null) { $script:zu = $true; return }
    if ($zeile.Trim().Length -eq 0) { return }
    $o = ConvertFrom-Json -InputObject $zeile
    if ($o.id -ne $null) { $script:antworten[[string]$o.id] = $o }
}

function Warte([int]$id, [int]$ms) {
    $t = [Diagnostics.Stopwatch]::StartNew()
    $k = [string]$id
    while (-not $script:antworten.ContainsKey($k) -and -not $script:zu -and $t.ElapsedMilliseconds -lt $ms) {
        Lies ([int][Math]::Min(200, $ms - $t.ElapsedMilliseconds))
    }
    if ($script:antworten.ContainsKey($k)) { return $script:antworten[$k] }
    return $null
}

function Rufe([string]$werkzeug, $angaben, [int]$sek = 20) {
    $ms = [int][Math]::Min($sek * 1000, $script:fristMs - $script:uhr.ElapsedMilliseconds)
    if ($ms -le 0) { throw 'Die Zeit für die Reihe ist um.' }
    $id = Auftrag 'tools/call' @{ name = $werkzeug; arguments = $angaben }
    $a = Warte $id $ms
    if ($a -eq $null) {
        $script:haengt = $true
        if ($script:zu) { throw ($werkzeug + ': geisterhand.exe hat sich beendet.') }
        throw ($werkzeug + ': keine Antwort nach ' + $ms + ' ms.')
    }
    $r = @{ Text = ''; Fehler = $true; Bild = $false }
    if ($a.error -ne $null) { $r.Text = 'MCP-Fehler: ' + $a.error.message; return $r }
    foreach ($teil in @($a.result.content)) {
        if ($teil.type -eq 'text') { $r.Text += [string]$teil.text }
        if ($teil.type -eq 'image') { $r.Bild = ([string]$teil.data).Length -gt 2000 }
    }
    $r.Fehler = [bool]$a.result.isError
    # Den Stopp-Schalter drückt nur der Nutzer. Dann ist auch für die Testreihe Schluss.
    if ($r.Fehler -and $r.Text -match '\[(Art|Kind): angehalten') { throw 'Der Nutzer hat Geisterhand angehalten.' }
    return $r
}

# ---------------------------------------------------------------- Testfenster

# Was der Nutzer auf eine Rückfrage antworten würde: ja, nein, zeit (keine Antwort) oder frei (er hat gerade alles erlaubt).
function Antwort([string]$was) {
    $script:antwort = $was
    [IO.File]::WriteAllText($script:antwortDatei, ($was + ' ' + ($script:erlaubt -join ' ')))
}

function Handle([string]$titel, [int]$sek) {
    $t = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        $r = Rufe 'schirm' @{ aktion = 'fenster' }
        $m = [regex]::Match($r.Text, '(?m)^(0x[0-9A-Fa-f]+) \S+ "' + [regex]::Escape($titel))
        if ($m.Success) {
            if ($script:erlaubt -notcontains $m.Groups[1].Value) { $script:erlaubt += $m.Groups[1].Value; Antwort $script:antwort }
            return $m.Groups[1].Value
        }
        if ($t.Elapsed.TotalSeconds -ge $sek) { return '' }
        Start-Sleep -Milliseconds 250
    }
}

function Stand([string]$wort) {
    $r = Rufe 'lesen' @{ fenster = $script:H; suche = ($wort + ':'); alles = $true }
    $m = [regex]::Match($r.Text, '"' + [regex]::Escape($wort) + ': ?([^"\r\n]*)"')
    if ($m.Success) { return $m.Groups[1].Value }
    return '(nicht gefunden) ' + $r.Text
}

function WarteStand([string]$wort, [string]$soll) {
    $t = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        $ist = Stand $wort
        if ($ist -eq $soll -or $t.ElapsedMilliseconds -gt 2500) { return $ist }
        Start-Sleep -Milliseconds 100
    }
}

# Der Schritt muss ohne Fehler durchgehen, und das Testfenster muss ihn bemerkt haben.
function PruefeStand([string]$name, $r, [string]$wort, [string]$soll) {
    $ist = WarteStand $wort $soll
    Pruefe $name ((-not $r.Fehler) -and $ist -eq $soll) ($wort + ' ist "' + $ist + '" statt "' + $soll + '"; ' + $r.Text)
}

function Ziel([string]$name, [string]$typ, $weitere) {
    $a = @{ fenster = $script:H; name = $name; typ = $typ }
    if ($weitere -ne $null) { foreach ($k in $weitere.Keys) { $a[$k] = $weitere[$k] } }
    return $a
}

function Nummern([string]$knopf) {
    $r = Rufe 'lesen' @{ fenster = $script:H; suche = $knopf; typ = 'Button'; alles = $true }
    return @([regex]::Matches($r.Text, '(?m)^\s*(\d+) Button "' + [regex]::Escape($knopf) + '"') | ForEach-Object { [int]$_.Groups[1].Value })
}

# Drückt eine Nummer und sagt, welche Zeile das Testfenster gemeldet hat: ihr Name, "veraltet" oder "nichts".
function Druecke([int]$nr, [string]$wort) {
    $vorher = Stand 'Treffer'
    $r = Rufe 'druecken' @{ nr = $nr }
    $t = [Diagnostics.Stopwatch]::StartNew()
    # Auch nach einer Fehlermeldung kurz nachsehen: Es könnte trotzdem ein Knopf getroffen worden sein.
    $hoechstens = 2500
    if ($r.Fehler) { $hoechstens = 300 }
    $jetzt = $vorher
    while ($jetzt -eq $vorher -and $t.ElapsedMilliseconds -lt $hoechstens) { Start-Sleep -Milliseconds 100; $jetzt = Stand 'Treffer' }
    $wer = 'nichts'
    if ($jetzt -ne $vorher) { $wer = Stand $wort }
    elseif ($r.Text -match '\[(Art|Kind): nummer_veraltet') { $wer = 'veraltet' }
    return @{ Wer = $wer; Text = 'getroffen: ' + $wer + '; ' + $r.Text }
}

# ---------------------------------------------------------------- Abbruch und ping

function PruefeAbbruch([string]$wo, $angaben) {
    $id = Auftrag 'tools/call' @{ name = 'warten'; arguments = $angaben }
    $t = [Diagnostics.Stopwatch]::StartNew()
    while ($t.ElapsedMilliseconds -lt 1000) { Lies 100 }
    $frueh = $script:antworten.ContainsKey([string]$id)
    Pruefe ('warten läuft (' + $wo + ')') (-not $frueh) 'warten hat schon vor dem Abbruch geantwortet'

    $t = [Diagnostics.Stopwatch]::StartNew()
    $p = Warte (Auftrag 'ping' @{}) 5000
    $ms = $t.ElapsedMilliseconds
    Pruefe ('ping während warten sofort beantwortet (' + $wo + ')') ($p -ne $null -and $p.error -eq $null -and $ms -lt 500) ('nach ' + $ms + ' ms')

    # Auf den abgebrochenen Auftrag kommt keine Antwort. Wann er zu Ende ist, zeigt der nächste: Aufträge laufen nacheinander.
    $script:abgebrochen += $id
    $t = [Diagnostics.Stopwatch]::StartNew()
    Sende @{ jsonrpc = '2.0'; method = 'notifications/cancelled'; params = @{ requestId = $id; reason = 'Testreihe' } }
    $n = Warte (Auftrag 'tools/list' @{}) 8000
    $ms = $t.ElapsedMilliseconds
    Pruefe ('Abbruch beendet warten in unter 2 s (' + $wo + ')') ($n -ne $null -and $ms -lt 2000) ('nach ' + $ms + ' ms')
    if ($n -eq $null) { $script:haengt = $true; throw 'Nach dem Abbruch kommt nichts mehr.' }

    $r = Rufe 'warten' @{ fenster = $script:H; suche = 'Zaehlen'; typ = 'Button'; sekunden = 5 }
    Pruefe ('nächster Auftrag läuft normal (' + $wo + ')') ((-not $r.Fehler) -and $r.Text -match '^Da nach') $r.Text
}

# ---------------------------------------------------------------- Vorbereitung

# Ein leerer Arbeitsprozess von einer anderen exe mit derselben Version würde sonst die Aufträge annehmen, und die Reihe prüfte altes Programm.
function BeendeLeerenDienst([string]$v) {
    # Mehrmals versuchen, bis der Prozess wirklich weg ist.
    for ($n = 0; $n -lt 5; $n++) {
        $da = @(Get-CimInstance Win32_Process -Filter "Name LIKE 'geisterhand%'" | Where-Object { $_.CommandLine -match ('schirmdienst ' + [regex]::Escape($v) + '\s*$') })
        if ($da.Count -eq 0) { return }
        $c = New-Object IO.Pipes.NamedPipeClientStream('.', ('geisterhand-schirm-' + $v), [IO.Pipes.PipeDirection]::InOut)
        try {
            $c.Connect(1500)
            $b = [Text.Encoding]::UTF8.GetBytes('{"w":"ende","p":{}}' + "`n")
            $c.Write($b, 0, $b.Length)
            $c.Flush()
            [void](New-Object IO.StreamReader($c)).ReadLine()      # erst wenn die Antwort gelesen ist, beendet er sich
            Start-Sleep -Milliseconds 500
        } catch { } finally { $c.Dispose() }
    }
}

function PruefeGrundlagen {
    $a = Warte (Auftrag 'initialize' @{ protocolVersion = '2025-06-18'; capabilities = @{}; clientInfo = @{ name = 'testreihe'; version = '1' } }) 20000
    if ($a -eq $null) { $script:haengt = $true; throw 'initialize: keine Antwort.' }
    Sende @{ jsonrpc = '2.0'; method = 'notifications/initialized' }
    $v = [string]$a.result.serverInfo.version
    if ($script:version -ne '') { Pruefe ('Version ' + $script:version) ($v -eq $script:version) ('gemeldet wird ' + $v) }

    $a = Warte (Auftrag 'tools/list' @{}) 10000
    $script:werkzeuge = @($a.result.tools)
    $da = @($a.result.tools | ForEach-Object { $_.name })
    $fehlt = @('fenster', 'lesen', 'druecken', 'schreiben', 'text', 'tabelle', 'tasten', 'klick', 'rollen', 'bild', 'starten', 'schirm', 'warten', 'downloads', 'menue', 'fensteraktion', 'folge' | Where-Object { $da -notcontains $_ })
    Pruefe 'Werkzeugliste vollständig' ($fehlt.Count -eq 0) ('es fehlen: ' + ($fehlt -join ', '))

    # Liegt dort schon etwas, arbeitet vielleicht gerade jemand damit. Das Aufräumen am Ende würde es schließen.
    $r = Rufe 'schirm' @{ aktion = 'fenster' }
    if ($r.Fehler -or $r.Text -match '(?m)^0x') { throw ('Der versteckte Bildschirm ist nicht leer, die Reihe rührt ihn nicht an. ' + $r.Text) }
    BeendeLeerenDienst $v
    return $v
}

function StarteTestfenster([string]$v) {
    $skript = Join-Path $PSScriptRoot 'testfenster.ps1'
    if (-not (Test-Path -LiteralPath $skript)) { throw ('Es fehlt ' + $skript) }
    $script:gestartet = $true
    $r = Rufe 'schirm' @{
        aktion = 'start'
        pfad = (Join-Path $env:SystemRoot 'System32\conhost.exe')
        argumente = ('--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + $skript + '"')
    } 25
    $script:H = Handle 'GH Testfenster' 20
    Pruefe 'Testfenster liegt auf dem versteckten Bildschirm' ($script:H -ne '') $r.Text
    if ($script:H -eq '') { throw 'Ohne Testfenster geht es nicht weiter.' }

    $dienste = @(Get-CimInstance Win32_Process -Filter ("Name='" + (Split-Path $script:exe -Leaf) + "'") |
        Where-Object { $_.CommandLine -match 'schirmdienst' -and $_.CommandLine -match ([regex]::Escape($v) + '\s*$') } | ForEach-Object { $_.ExecutablePath })
    Pruefe 'Arbeitsprozess gehört zur geprüften exe' ($dienste -contains $script:exe) ('es läuft: ' + ($dienste -join '; '))
    # Das offene Geisterhand-Fenster derselben Version startet den Arbeitsprozess selbst. Der kennt die Antwortdatei nicht: Jede Rückfrage ginge beim Nutzer auf.
    if (-not ($dienste -contains $script:exe)) { throw 'Es läuft schon ein Geisterhand-Fenster mit derselben Version. Erst schließen, dann die Reihe starten.' }
}

# ---------------------------------------------------------------- Prüfungen

function PruefeElemente {
    $r = Rufe 'lesen' @{ fenster = $script:H; alles = $true }
    $fehlt = @('Button "Zaehlen"', 'Edit', 'CheckBox "Kaestchen"', 'ComboBox', 'ListItem "Eintrag 01"', 'TreeItem "Wurzel"', 'Slider', 'MenuItem "Datei"', 'Button "Loeschen"' |
        Where-Object { -not $r.Text.Contains($_) })
    Pruefe 'lesen zeigt alle Arten von Elementen' ($fehlt.Count -eq 0) ('es fehlen: ' + ($fehlt -join ', ') + '; ' + $r.Text)
    Pruefe 'deaktivierter Knopf ist als [aus] zu sehen' ($r.Text -match 'Button "Gesperrter Knopf" \[aus\]') $r.Text

    $r = Rufe 'druecken' (Ziel 'Zaehlen' 'Button' $null)
    PruefeStand 'Knopf drücken' $r 'Zaehler' '1'
    $r = Rufe 'klick' (Ziel 'Zaehlen' 'Button' $null)
    PruefeStand 'Knopf per Klick' $r 'Zaehler' '2'
    $r = Rufe 'druecken' (Ziel 'Gesperrter Knopf' 'Button' $null)
    $ist = Stand 'Zaehler'
    Pruefe 'deaktivierter Knopf wird abgelehnt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): deaktiviert' -and $ist -eq '2') ('Zaehler ' + $ist + '; ' + $r.Text)

    $r = Rufe 'schreiben' (Ziel 'Textfeld' 'Edit' @{ text = 'Grüße, 5 €' })
    PruefeStand 'Textfeld füllen' $r 'Textinhalt' 'Grüße, 5 €'
    $r = Rufe 'text' (Ziel 'Textfeld' 'Edit' $null)
    Pruefe 'Textfeld auslesen' ((-not $r.Fehler) -and $r.Text.StartsWith('Grüße, 5 €')) $r.Text
    $r = Rufe 'schreiben' (Ziel 'Textfeld' 'Edit' @{ text = '' })
    $r = Rufe 'tasten' (Ziel 'Textfeld' 'Edit' @{ text = 'getippt' })
    PruefeStand 'ins Textfeld tippen' $r 'Textinhalt' 'getippt'

    $r = Rufe 'druecken' (Ziel 'Kaestchen' 'CheckBox' $null)
    PruefeStand 'Kästchen ankreuzen' $r 'Haken' 'an'
    $r = Rufe 'druecken' (Ziel 'Kaestchen' 'CheckBox' $null)
    PruefeStand 'Kästchen wieder leeren' $r 'Haken' 'aus'

    # Welcher Weg bei einem Auswahlfeld geht, hängt vom Programm ab. Einer davon muss gehen.
    $r = Rufe 'schreiben' (Ziel 'Auswahlfeld' 'ComboBox' @{ text = 'Gruen' })
    $weg = 'schreiben'
    $wege = $r.Text
    if ((WarteStand 'Gewaehlt' 'Gruen') -ne 'Gruen') {
        $weg = 'aufklappen und wählen'
        $r = Rufe 'folge' @{ schritte = @((@{ werkzeug = 'druecken' } + (Ziel 'Auswahlfeld' 'ComboBox' @{ aktion = 'aufklappen' })), (@{ werkzeug = 'druecken' } + (Ziel 'Gruen' 'ListItem' @{ aktion = 'waehlen' }))) }
        $wege += ' | ' + $r.Text
    }
    if ((WarteStand 'Gewaehlt' 'Gruen') -ne 'Gruen') {
        $weg = 'Pfeiltaste'
        $r = Rufe 'tasten' (Ziel 'Auswahlfeld' 'ComboBox' @{ taste = 'runter' })
        $wege += ' | ' + $r.Text
    }
    $ist = WarteStand 'Gewaehlt' 'Gruen'
    Pruefe ('Auswahlfeld stellen (' + $weg + ')') ($ist -eq 'Gruen') ('Gewaehlt ist ' + $ist + '; ' + $wege)

    $r = Rufe 'druecken' (Ziel 'Eintrag 03' 'ListItem' @{ aktion = 'waehlen' })
    PruefeStand 'Listeneintrag wählen' $r 'Listenwahl' 'Eintrag 03'
    $r = Rufe 'rollen' (Ziel 'Eintrag 03' 'ListItem' @{ richtung = 'runter' })
    Pruefe 'Liste rollen' ((-not $r.Fehler) -and $r.Text -match '^Gerollt') $r.Text

    $r = Rufe 'druecken' (Ziel 'Wurzel' 'TreeItem' @{ aktion = 'aufklappen' })
    $l = Rufe 'lesen' @{ fenster = $script:H; typ = 'TreeItem'; alles = $true }
    Pruefe 'Baum aufklappen' ((-not $r.Fehler) -and $l.Text -match 'TreeItem "Wurzel".*\[offen\]') ($r.Text + '; ' + $l.Text)
    $r = Rufe 'druecken' (Ziel 'Blatt 2' 'TreeItem' @{ aktion = 'waehlen' })
    PruefeStand 'Blatt im Baum wählen' $r 'Baumwahl' 'Blatt 2'

    $r = Rufe 'schreiben' (Ziel 'Regler' 'Slider' @{ text = '70' })
    PruefeStand 'Regler stellen' $r 'Reglerstand' '70'

    $r = Rufe 'bild' @{ fenster = $script:H }
    Pruefe 'Bild vom Fenster' ((-not $r.Fehler) -and $r.Bild) $r.Text
}

function PruefePasswort {
    $r = Rufe 'lesen' @{ fenster = $script:H; alles = $true }
    Pruefe 'Passwort ist beim Lesen verdeckt' ($r.Text.Contains('=‹Passwort›') -and -not $r.Text.Contains('streng-geheim')) $r.Text
    $r = Rufe 'text' (Ziel 'Kennwort' 'Edit' $null)
    Pruefe 'text gibt das Passwort nicht heraus' ($r.Text.Contains('Passwort') -and -not $r.Text.Contains('streng-geheim')) $r.Text
    $r = Rufe 'schreiben' (Ziel 'Kennwort' 'Edit' @{ text = 'x' })
    Pruefe 'schreiben ins Passwortfeld gesperrt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): nur_nutzer') $r.Text
    $r = Rufe 'tasten' (Ziel 'Kennwort' 'Edit' @{ text = 'x' })
    Pruefe 'tasten ins Passwortfeld gesperrt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): nur_nutzer') $r.Text
    # Steht die Schreibmarke im Passwortfeld, gehen auch Tastenkürzel nicht hinein, die schreiben (umschalt+a) oder einfügen (strg+v).
    [void](Rufe 'klick' (Ziel 'Kennwort' 'Edit' $null))
    Start-Sleep -Milliseconds 250
    $r = Rufe 'tasten' @{ fenster = $script:H; taste = 'umschalt+a' }
    Pruefe 'schreibende Tastenkürzel gehen nicht ins Passwortfeld' ($r.Fehler -and $r.Text -match 'Passwortfeld') $r.Text
    $r = Rufe 'tasten' @{ fenster = $script:H; taste = 'strg+v' }
    Pruefe 'einfügen geht nicht ins Passwortfeld' ($r.Fehler -and $r.Text -match 'Passwortfeld') $r.Text
    [void](Rufe 'klick' (Ziel 'Textfeld' 'Edit' $null))
    Start-Sleep -Milliseconds 300
    $ist = Stand 'Passwortlaenge'
    Pruefe 'Passwortfeld ist unverändert' ($ist -eq '13') ('Passwortlaenge ' + $ist)
}

function PruefeMenues {
    $r = Rufe 'menue' @{ fenster = $script:H }
    Pruefe 'Menüleiste lesen' ((-not $r.Fehler) -and $r.Text -match 'Speichern' -and $r.Text -match 'Drucken \[aus\]' -and $r.Text -match 'Gross') $r.Text
    $r = Rufe 'menue' @{ fenster = $script:H; waehlen = 'Datei > Speichern' }
    PruefeStand 'Menüpunkt wählen' $r 'Menuewahl' 'Speichern'
    $r = Rufe 'menue' @{ fenster = $script:H; waehlen = 'Ansicht > Zoom > Gross' }
    PruefeStand 'Menüpunkt im Untermenü wählen' $r 'Menuewahl' 'Gross'
    $r = Rufe 'menue' @{ fenster = $script:H; waehlen = 'Datei > Drucken' }
    Pruefe 'deaktivierter Menüpunkt wird abgelehnt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): deaktiviert') $r.Text

    $k = Rufe 'klick' (Ziel 'Rechtsklickfeld' 'Text' @{ rechts = $true })
    $t = [Diagnostics.Stopwatch]::StartNew()
    do { Start-Sleep -Milliseconds 150; $r = Rufe 'menue' @{ fenster = $script:H } } while ($r.Text -notmatch 'Offenes Aufklappmen' -and $t.ElapsedMilliseconds -lt 2500)
    $offen = $r.Text -match 'Offenes Aufklappmen'
    Pruefe 'Rechtsklick-Menü geht auf' ($offen -and $r.Text -match 'Einfuegen') ($k.Text + '; ' + $r.Text)
    if ($offen) {
        $r = Rufe 'menue' @{ fenster = $script:H; waehlen = 'Einfuegen' }
        PruefeStand 'Eintrag im Rechtsklick-Menü wählen' $r 'Kontextwahl' 'Einfuegen'
        # Bliebe das Menü offen, liefen alle weiteren Schritte ins Leere.
        $r = Rufe 'menue' @{ fenster = $script:H }
        if ($r.Text -match 'Offenes Aufklappmen') { [void](Rufe 'tasten' @{ fenster = $script:H; taste = 'esc' }) }
    }
}

function PruefeDanach {
    $r = Rufe 'druecken' (Ziel 'Dialog oeffnen' 'Button' $null)
    Pruefe 'Danach: meldet das neue Fenster' ($r.Text -match 'Danach: .*neues Fenster 0x[0-9A-F]+ \S+ "GH Dialog') $r.Text
    $d = Handle 'GH Dialog' 3
    Pruefe 'Dialog ist da' ($d -ne '') $r.Text
    if ($d -ne '') {
        $r = Rufe 'druecken' @{ fenster = $d; name = 'Dialog schliessen'; typ = 'Button' }
        Pruefe 'Danach: meldet das geschlossene Fenster' ($r.Text -match 'Danach: .*das Fenster ist zu') $r.Text
    }
    $r = Rufe 'druecken' (Ziel 'Titel aendern' 'Button' $null)
    Pruefe 'Danach: meldet den neuen Titel' ($r.Text -match 'Danach: .*Titel jetzt "GH Testfenster 2"') $r.Text
}

function PruefeNummern {
    $n = @(Nummern 'Loeschen')
    Pruefe 'fünf gleichnamige Knöpfe gelesen' ($n.Count -eq 5) ('gefunden: ' + $n.Count)
    if ($n.Count -eq 5) {
        $e = Druecke $n[2] 'Letzte Zeile'
        Pruefe 'Nummer trifft ihre Zeile (C)' ($e.Wer -eq 'Zeile C') $e.Text
        $r = Rufe 'druecken' (Ziel 'Zeile einfuegen' 'Button' $null)
        $neu = @(Nummern 'Loeschen')
        Pruefe 'neue Zeile ist da' ($neu.Count -eq 6) ('Knöpfe: ' + $neu.Count + '; ' + $r.Text)
        foreach ($i in 0, 2, 4) {
            $soll = 'Zeile ' + 'ABCDE'[$i]
            $e = Druecke $n[$i] 'Letzte Zeile'
            Pruefe ('nach dem Einfügen trifft die alte Nummer weiter ' + $soll) ($e.Wer -eq $soll) $e.Text
        }
        $l = Rufe 'lesen' @{ fenster = $script:H; suche = 'Zeile C'; typ = 'Text'; alles = $true }
        $m = [regex]::Match($l.Text, '(?m)^\s*(\d+) Text "Zeile C"')
        $r = Rufe 'druecken' (Ziel 'Zeile C entfernen' 'Button' $null)
        Start-Sleep -Milliseconds 300
        $e = Druecke $n[2] 'Letzte Zeile'
        Pruefe 'Knopf einer gelöschten Zeile wird als nummer_veraltet gemeldet' ($e.Wer -eq 'veraltet') $e.Text
        if ($m.Success) { $r = Rufe 'text' @{ nr = [int]$m.Groups[1].Value } } else { $r = $l }
        Pruefe 'gelöschtes einmaliges Element wird als nummer_veraltet gemeldet' ($m.Success -and $r.Fehler -and $r.Text -match '\[(Art|Kind): nummer_veraltet') $r.Text
    }

    # Liste ohne Namen, wie in vielen Webseiten: Hier hilft nur die Zeile selbst beim Wiederfinden.
    $n = @(Nummern 'Weg')
    Pruefe 'drei Knöpfe in der Liste ohne Namen gelesen' ($n.Count -eq 3) ('gefunden: ' + $n.Count)
    if ($n.Count -eq 3) {
        [void](Rufe 'druecken' (Ziel 'Posten einfuegen' 'Button' $null))
        Start-Sleep -Milliseconds 300
        $e = Druecke $n[1] 'Letzter Posten'
        Pruefe 'Liste ohne Namen: nach dem Einfügen nie eine falsche Zeile' ($e.Wer -eq 'Posten 2' -or $e.Wer -eq 'veraltet') $e.Text
        Pruefe 'Liste ohne Namen: alte Nummer trifft weiter dieselbe Zeile' ($e.Wer -eq 'Posten 2') $e.Text
        # Bleibt von mehreren gleichen Knöpfen nur einer übrig, ist er trotzdem nicht der gemeinte.
        $n = @(Nummern 'Weg')
        [void](Rufe 'druecken' (Ziel 'Nur Posten 3 lassen' 'Button' $null))
        Start-Sleep -Milliseconds 300
        $e = Druecke $n[1] 'Letzter Posten'
        Pruefe 'alte Nummer trifft nicht den letzten übrig gebliebenen Knopf' ($e.Wer -eq 'veraltet') $e.Text
    }
}

function PruefeSeite {
    $seite = ([Uri](Join-Path $PSScriptRoot 'lang.html')).AbsoluteUri
    $r = Rufe 'schirm' @{ aktion = 'edge'; url = $seite } 35
    $w = ''
    if (-not $r.Fehler) { $w = Handle 'GH Lange Seite' 12 }
    Pruefe 'lange Seite geht in Edge auf' ($w -ne '') $r.Text
    if ($w -eq '') { return }

    $t = [Diagnostics.Stopwatch]::StartNew()
    do { $r = Rufe 'lesen' @{ fenster = $w } 25; $fertig = $r.Text -match 'Kapitel 8'; if (-not $fertig) { Start-Sleep -Milliseconds 400 } } while (-not $fertig -and $t.Elapsed.TotalSeconds -lt 8)
    $u = $r.Text
    Pruefe 'lange Seite kommt als Übersicht' ($u -match 'Übersicht einer langen Seite' -and $u -notmatch 'Absatz \d') $u
    $k = [regex]::Matches($u, '"Kapitel \d" \(Überschrift\)').Count
    $v = [regex]::Matches($u, 'Hyperlink "Verweis \d"').Count
    Pruefe 'Übersicht enthält alle Überschriften und Links' ($k -eq 8 -and $v -eq 8) ('Überschriften ' + $k + ', Links ' + $v + '; ' + $u)
    $fehlt = @('Edit "Vorname"', 'CheckBox "Zustimmen"', 'ComboBox "Farbe"', 'Button "Absenden"' | Where-Object { -not $u.Contains($_) })
    Pruefe 'Übersicht enthält alle Felder' ($fehlt.Count -eq 0) ('es fehlen: ' + ($fehlt -join ', '))

    $r = Rufe 'lesen' @{ fenster = $w; max = 250 } 25
    $fehlt = @(1..152 | Where-Object { -not $r.Text.Contains('"Absatz ' + $_.ToString('000')) })
    Pruefe 'mit max=250 kommt die Seite vollständig' ($fehlt.Count -eq 0 -and $r.Text -notmatch 'weitere Zeilen') ('es fehlen ' + $fehlt.Count + ' Absätze: ' + ($fehlt -join ','))

    # Felder in Webseiten werden getippt: erst in ein leeres Feld, dann über den alten Inhalt hinweg.
    $r = Rufe 'schreiben' @{ fenster = $w; name = 'Vorname'; typ = 'Edit'; text = 'Erika' }
    $t = Rufe 'text' @{ fenster = $w; name = 'Vorname'; typ = 'Edit' }
    Pruefe 'Webseite: Feld füllen' ((-not $r.Fehler) -and $t.Text -eq 'Erika') ($r.Text + ' | ' + $t.Text)
    $r = Rufe 'schreiben' @{ fenster = $w; name = 'Vorname'; typ = 'Edit'; text = 'Jürgen Groß, 5 €' }
    $t = Rufe 'text' @{ fenster = $w; name = 'Vorname'; typ = 'Edit' }
    Pruefe 'Webseite: Feld überschreiben, mit Umlauten' ((-not $r.Fehler) -and $t.Text -eq 'Jürgen Groß, 5 €') ($r.Text + ' | ' + $t.Text)
    $r = Rufe 'schreiben' @{ fenster = $w; name = 'Ort'; typ = 'Edit'; text = 'Köln'; erwarte = 'Köln' }
    $t = Rufe 'text' @{ fenster = $w; name = 'Vorname'; typ = 'Edit' }
    Pruefe 'Webseite: zweites Feld füllen lässt das erste, wie es ist' ((-not $r.Fehler) -and $r.Text -match 'Erwartung erfüllt' -and $t.Text -eq 'Jürgen Groß, 5 €') ($r.Text + ' | ' + $t.Text)
    $r = Rufe 'druecken' @{ fenster = $w; name = 'Zustimmen'; typ = 'CheckBox' }
    Pruefe 'Webseite: Kästchen ankreuzen meldet die Änderung' ((-not $r.Fehler) -and $r.Text -match 'Im Fenster geändert' -and $r.Text -match '(?m)^~ \d+ CheckBox "Zustimmen" \[x\]') $r.Text

    $vorher = Abdruck
    [void](Rufe 'schreiben' @{ fenster = $w; name = 'Ort'; typ = 'Edit'; text = '' })
    $r = Rufe 'tasten' @{ fenster = $w; name = 'Ort'; typ = 'Edit'; text = 'Eingefügt: ä €'; einfuegen = $true }
    $t = Rufe 'text' @{ fenster = $w; name = 'Ort'; typ = 'Edit' }
    if ($r.Fehler -and $r.Text -match 'nicht zu sichern') { Pruefe 'Webseite: nicht zu sichernder Inhalt wird nicht angetastet' ((Abdruck) -eq $vorher) $r.Text }
    else { Pruefe 'Webseite: Einfügen über die Zwischenablage' ((-not $r.Fehler) -and $t.Text -eq 'Eingefügt: ä €' -and (Abdruck) -eq $vorher) ($r.Text + ' | ' + $t.Text + ' | Arten vorher ' + ($vorher -split '#')[0] + ', danach ' + ((Abdruck) -split '#')[0]) }
    Antwort 'nein'
    try {
        foreach ($werkzeug in 'druecken', 'klick') {
            $r = Rufe $werkzeug @{ fenster = $w; name = 'Absenden'; typ = 'Button' }
            Pruefe ('Webseite: der Knopf Absenden fragt vorher (' + $werkzeug + ')') ($r.Fehler -and $r.Text -match '\[(Art|Kind): nutzer_abgelehnt') $r.Text
        }
        # Vom Feld Ort aus: Kästchen, Auswahlfeld, Knopf. Angegeben ist das Feld, gedrückt würde der Knopf.
        $r = Rufe 'tasten' @{ fenster = $w; name = 'Ort'; typ = 'Edit'; taste = 'tab tab tab enter' }
        Pruefe 'Webseite: Enter fragt auch, wenn erst der Tabulator auf den Knopf führt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): nutzer_abgelehnt' -and $r.Text -match '3 Tasten davor') $r.Text
        $r = Rufe 'tasten' @{ fenster = $w; taste = 'leer' }
        Pruefe 'Webseite: auch ohne nr zählt der Knopf mit der Schreibmarke' ($r.Fehler -and $r.Text -match '\[(Art|Kind): nutzer_abgelehnt') $r.Text
        $r = Rufe 'tasten' @{ fenster = $w; name = 'Ort'; typ = 'Edit'; taste = 'ende enter' }
        Pruefe 'Webseite: Enter in einem Feld geht ohne Frage' (-not $r.Fehler) $r.Text
    }
    finally { Antwort 'ja' }
}

# ---------------------------------------------------------------- Festigkeit

function PruefeFestigkeit {
    # Kaputte Nachrichten dürfen den Anschluss nicht stören.
    foreach ($roh in '[]', '5', 'kein json {{', '') {
        $b = [Text.Encoding]::UTF8.GetBytes($roh + "`n")
        $s = $script:mcp.StandardInput.BaseStream
        $s.Write($b, 0, $b.Length)
        $s.Flush()
    }
    $p = Warte (Auftrag 'ping' @{}) 5000
    Pruefe 'übersteht kaputte Nachrichten' ($p -ne $null -and $p.error -eq $null) 'keine Antwort auf ping'
    $a = Warte (Auftrag 'quatsch' @{}) 5000
    Pruefe 'unbekannte Methode wird als Fehler gemeldet' ($a -ne $null -and $a.error -ne $null -and $a.error.code -eq -32601) ''
    $r = Rufe 'gibtsnicht' @{}
    Pruefe 'unbekanntes Werkzeug wird abgelehnt' $r.Fehler $r.Text
    $r = Rufe 'lesen' @{ fenster = '0xZZ' }
    Pruefe 'falsches Fenster ist ein Fehler, die Hilfszeile steht am Ende' ($r.Fehler -and $r.Text.TrimEnd() -match '(?s)\n\[(Art|Kind): [^\n]*\]$') $r.Text
    $r = Rufe 'druecken' @{ nr = 999999 }
    Pruefe 'falsche Nummer ist ein Fehler' $r.Fehler $r.Text
    $r = Rufe 'schirm' @{ aktion = 'start'; pfad = 'C:\gibt\es\nicht-4711.exe' }
    Pruefe 'fehlendes Programm wird als datei_fehlt gemeldet' ($r.Fehler -and $r.Text -match '\[(Art|Kind): datei_fehlt') $r.Text
    $r = Rufe 'klick' (Ziel 'Zaehlen' 'Button' @{ right = $true })
    Pruefe 'unbekannte Angabe wird abgelehnt statt übergangen' ($r.Fehler -and $r.Text -match '\[(Art|Kind): falsche_angabe') $r.Text
    # Geisterhands eigenes Fenster liest und bedient nur der Nutzer. Nur lesen: So ändert die Prüfung dort nichts, falls es doch ginge.
    $f = Rufe 'fenster' @{ filter = 'geisterhand' }
    $m = [regex]::Match($f.Text, '(?mi)^(0x[0-9A-F]+) geisterhand "Geisterhand')
    if ($m.Success) {
        $r = Rufe 'lesen' @{ fenster = $m.Groups[1].Value }
        Pruefe 'Geisterhands eigenes Fenster bleibt tabu' ($r.Fehler -and $r.Text -match '\[(Art|Kind): gesperrt') $r.Text
    }
}

# ---------------------------------------------------------------- Neu ab 0.14

function PruefeTabelle {
    $r = Rufe 'lesen' @{ fenster = $script:H }
    $m = [regex]::Match($r.Text, '(?m)^\s*\d+ \S+ "Tabelle" \[Tabelle: (\d+) Zeilen, (\d+) Spalten; Inhalt mit tabelle nr=\d+\]')
    Pruefe 'lesen zeigt die große Tabelle als eine Zeile' ($m.Success -and $m.Groups[1].Value -eq '20' -and $m.Groups[2].Value -eq '3' -and $r.Text -notmatch 'Datei 07') $r.Text
    $r = Rufe 'tabelle' @{ fenster = $script:H; name = 'Tabelle' }
    Pruefe 'tabelle liefert Kopfzeile und Zeilen' ((-not $r.Fehler) -and $r.Text -match '20 Zeilen, 3 Spalten' -and $r.Text -match 'Nr \| Name \| Groesse \| Datum' -and $r.Text -match '(?m)^\d+ \| Datei 01 \| 10 KB \| 2026-01-01') $r.Text
    $r = Rufe 'tabelle' @{ fenster = $script:H; name = 'Tabelle'; ab = 11; max = 5 }
    Pruefe 'tabelle liest ab einer Zeile weiter' ((-not $r.Fehler) -and $r.Text -match 'gezeigt 11 bis 15' -and $r.Text -match 'Datei 11' -and $r.Text -match 'Datei 15' -and $r.Text -notmatch 'Datei 16' -and $r.Text -notmatch 'Datei 10' -and $r.Text -match 'ab=16') $r.Text
    # Die Nummer vorn gehört zur Zeile: Damit lässt sie sich wählen.
    $z = [regex]::Match($r.Text, '(?m)^(\d+) \| Datei 12 ')
    if ($z.Success) {
        $d = Rufe 'druecken' @{ nr = [int]$z.Groups[1].Value; aktion = 'waehlen' }
        PruefeStand 'Zeile der Tabelle über ihre Nummer wählen' $d 'Tabellenwahl' 'Datei 12'
    }
    else { Pruefe 'Zeile der Tabelle über ihre Nummer wählen' $false $r.Text }
    $r = Rufe 'tabelle' (Ziel 'Zaehlen' 'Button' $null)
    Pruefe 'tabelle ohne Tabelle ist ein Fehler' $r.Fehler $r.Text
}

function PruefeAenderungen {
    # Erst das ganze Fenster lesen: Ab da meldet jeder Schritt, was sich geändert hat.
    [void](Rufe 'lesen' @{ fenster = $script:H })
    $soll = [string]([int](Stand 'Zaehler') + 1)
    $r = Rufe 'druecken' (Ziel 'Zaehlen' 'Button' $null)
    Pruefe 'nach dem Schritt kommt, was sich geändert hat' ((-not $r.Fehler) -and $r.Text -match 'Im Fenster geändert seit dem letzten Lesen \(1 anders\)' -and $r.Text -match ('(?m)^~ \d+ Text "Zaehler: ' + $soll + '" \(vorher ')) $r.Text
    $n = Rufe 'lesen' @{ fenster = $script:H; geaendert = $true }
    Pruefe 'lesen geaendert meldet danach nichts mehr' ((-not $n.Fehler) -and $n.Text -match 'Seit dem letzten Lesen hat sich nichts geändert') $n.Text
    # Eine Wirkung, die erst nach anderthalb Sekunden kommt, steht nicht in der Antwort des Schritts, aber im nächsten lesen geaendert.
    $r = Rufe 'druecken' (Ziel 'Spaeter aendern' 'Button' $null)
    Pruefe 'ohne sichtbare Wirkung steht das in der Antwort' ((-not $r.Fehler) -and $r.Text -match 'Im Fenster hat sich nichts Lesbares geändert') $r.Text
    Start-Sleep -Milliseconds 1900
    $n = Rufe 'lesen' @{ fenster = $script:H; geaendert = $true }
    Pruefe 'lesen geaendert zeigt die späte Änderung' ((-not $n.Fehler) -and $n.Text -match 'Seit dem letzten Lesen geändert' -and $n.Text -match '(?m)^[~+] \d+ Text "Spaet: da"') $n.Text
    $r = Rufe 'lesen' @{ fenster = $script:H; geaendert = $true; suche = 'x' }
    Pruefe 'geaendert zusammen mit suche wird abgelehnt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): falsche_angabe') $r.Text
}

function PruefeErwartung {
    $r = Rufe 'druecken' (Ziel 'Kaestchen' 'CheckBox' @{ erwarte = 'Haken: an' })
    Pruefe 'erwarte: erfüllt' ((-not $r.Fehler) -and $r.Text -match 'Erwartung erfüllt: "Haken: an" ist da') $r.Text
    $r = Rufe 'druecken' (Ziel 'Kaestchen' 'CheckBox' @{ erwarte = '!Haken: an' })
    Pruefe 'erwarte mit !: erfüllt, wenn der Text verschwindet' ((-not $r.Fehler) -and $r.Text -match 'Erwartung erfüllt: "Haken: an" ist weg') $r.Text
    $vor = [int](Stand 'Zaehler')
    $r = Rufe 'druecken' (Ziel 'Zaehlen' 'Button' @{ erwarte = 'GH gibt es nicht 4711'; erwartezeit = 1 })
    $ist = WarteStand 'Zaehler' ([string]($vor + 1))
    Pruefe 'erwarte: bleibt es aus, ist das ein Fehler, und der Schritt gilt als ausgeführt' ($r.Fehler -and $r.Text.StartsWith('Erwartung nicht erfüllt:') -and $r.Text -match '\[(Art|Kind): erwartung_offen' -and $r.Text -match '(Angekommen: ja|Arrived: yes)' -and $ist -eq [string]($vor + 1)) ('Zaehler ' + $ist + '; ' + $r.Text)
    $r = Rufe 'druecken' (Ziel 'Zaehlen' 'Button' @{ erwarte = 'Zaehler' })
    Pruefe 'erwarte: stand der Text schon da, sagt die Antwort das' ((-not $r.Fehler) -and $r.Text -match 'stand schon vor dem Schritt da') $r.Text
    $vor = [int](WarteStand 'Zaehler' ([string]($vor + 2)))
    $r = Rufe 'folge' @{ schritte = @((@{ werkzeug = 'druecken'; erwarte = 'GH gibt es nicht 4711'; erwartezeit = 1 } + (Ziel 'Zaehlen' 'Button' $null)), (@{ werkzeug = 'druecken' } + (Ziel 'Zaehlen' 'Button' $null))) }
    Start-Sleep -Milliseconds 300
    $ist = Stand 'Zaehler'
    Pruefe 'folge bricht ab, wenn das Erwartete ausbleibt, und nennt den Schritt als ausgeführt' ($r.Fehler -and $r.Text -match 'Abgebrochen nach Schritt 1 von 2\. Schritt 1 ist ausgeführt' -and $ist -eq [string]($vor + 1)) ('Zaehler ' + $ist + '; ' + $r.Text)
    $r = Rufe 'folge' @{ schritte = @((@{ werkzeug = 'druecken' } + (Ziel 'Zaehlen' 'Button' $null)), (@{ werkzeug = 'druecken' } + (Ziel 'GH gibt es nicht 4711' 'Button' $null)), (@{ werkzeug = 'druecken' } + (Ziel 'Zaehlen' 'Button' $null))) } 30
    Start-Sleep -Milliseconds 300
    $ist2 = Stand 'Zaehler'
    Pruefe 'folge bricht beim Fehler ab und nennt die erledigten Schritte' ($r.Fehler -and $r.Text -match 'Abgebrochen bei Schritt 2 von 3\. Schritt 1 ist schon ausgeführt' -and $ist2 -eq [string]([int]$ist + 1)) ('Zaehler ' + $ist2 + '; ' + $r.Text)
}

function PruefeLeerlauf {
    [void](Rufe 'druecken' (Ziel 'Still zeigen' 'Button' $null))
    $vor = [int](WarteStand 'Still' '0')
    $texte = @()
    $zeiten = @()
    # Braucht das Lesen auf diesem Rechner über 0,8 s, wird der erste Druck nicht verglichen und zählt nicht mit. Dann ist einer mehr nötig.
    foreach ($i in 1..6) {
        $t = [Diagnostics.Stopwatch]::StartNew()
        $r = Rufe 'druecken' (Ziel 'Stiller Knopf' 'Button' $null)
        $texte += $r.Text
        $zeiten += [string]$t.ElapsedMilliseconds
        if ($r.Fehler) { break }
    }
    # Erst nach den Schritten messen: Ein Lesen davor oder dazwischen änderte, womit Geisterhand vergleicht.
    $t = [Diagnostics.Stopwatch]::StartNew()
    [void](Rufe 'lesen' @{ fenster = $script:H; max = 1 })
    $alle = ' || Lesen danach: ' + $t.ElapsedMilliseconds + ' ms'
    foreach ($i in 0..($texte.Count - 1)) {
        $was = if ($texte[$i] -match '\[(Art|Kind): leerlauf') { 'nicht ausgeführt' } elseif ($texte[$i] -match 'nichts Lesbares geändert') { 'verglichen, nichts geändert' }
               elseif ($texte[$i] -match 'Im Fenster geändert[^\n]*\n([^\n]{0,80})') { 'verglichen, geändert: ' + $Matches[1] } else { 'NICHT VERGLICHEN' }
        if ($texte[$i] -match 'jetzt (\d+)-mal') { $was += ', Zähler ' + $Matches[1] }
        $alle += ' || Druck ' + ($i + 1) + ' (' + $zeiten[$i] + ' ms): ' + $was
    }
    $g = @($texte | Where-Object { $_ -match 'nichts Lesbares geändert' })
    $erster = if ($texte[0] -match 'nichts Lesbares geändert') { 0 } else { 1 }
    Pruefe 'Leerlauf: die ersten beiden geprüften Male ohne Warnung' ($texte[0] -notmatch 'Leerlauf' -and $g.Count -ge 2 -and $g[0] -notmatch 'Leerlauf' -and $g[1] -notmatch 'Leerlauf') $alle
    Pruefe 'Leerlauf: Warnung ab dem dritten Mal' ($g.Count -eq 4 -and $g[2] -match 'Leerlauf: Genau dieser Schritt hat jetzt 3-mal' -and $g[3] -match 'jetzt 4-mal') $alle
    Pruefe 'Leerlauf: nach vier Malen ohne Wirkung wird er nicht mehr ausgeführt' ($texte.Count -eq 5 + $erster -and $r.Fehler -and $r.Text -match '\[(Art|Kind): leerlauf') $alle
    [void](Rufe 'druecken' (Ziel 'Still zeigen' 'Button' $null))
    $soll = [string]($vor + 4 + $erster)
    $ist = WarteStand 'Still' $soll
    Pruefe 'Leerlauf: ausgeführt wurden genau die Schritte davor' ($ist -eq $soll) ('Still ist ' + $ist + ' statt ' + $soll)
}

function PruefeRollenTasten {
    $r = Rufe 'rollen' (Ziel 'Eintrag 03' 'ListItem' @{ richtung = 'runter'; menge = 9 })
    $r2 = Rufe 'rollen' (Ziel 'Eintrag 03' 'ListItem' @{ richtung = 'runter' })
    Pruefe 'rollen meldet, wenn die Ansicht schon am Ende steht' ((-not $r2.Fehler) -and $r2.Text -match '^Nicht gerollt \(runter\): Die Ansicht steht schon am Ende') ($r.Text + ' | ' + $r2.Text)
    $r = Rufe 'rollen' (Ziel 'Eintrag 03' 'ListItem' @{ richtung = 'hoch'; menge = 9 })
    Pruefe 'rollen mit menge rollt mehrere Seiten' ((-not $r.Fehler) -and $r.Text -match '^Gerollt \(hoch\), Stand 0 %') $r.Text
    $r = Rufe 'rollen' @{ fenster = $script:H; name = 'Tabelle'; richtung = 'rechts' }
    Pruefe 'rollen nach rechts' ((-not $r.Fehler) -and $r.Text -match '^Gerollt \(rechts\)') $r.Text
    $r = Rufe 'rollen' @{ fenster = $script:H; name = 'Radfeld'; richtung = 'runter'; menge = 2 }
    $ist = WarteStand 'Rad' '-6'
    Pruefe 'rollen dreht das Mausrad, wo es keine Rollfunktion gibt' ((-not $r.Fehler) -and $r.Text -match '^Mausrad gedreht \(runter, 6 Rasten\)' -and $ist -eq '-6') ('Rad ist ' + $ist + '; ' + $r.Text)
    $r = Rufe 'rollen' @{ fenster = $script:H; richtung = 'runter' }
    Pruefe 'rollen nur mit Fenster nimmt die größte rollbare Fläche' ((-not $r.Fehler) -and $r.Text -match '^(Gerollt|Nicht gerollt) \(runter\)') $r.Text
    [void](Rufe 'druecken' (Ziel 'Eintrag 03' 'ListItem' @{ aktion = 'waehlen' }))
    $r = Rufe 'tasten' @{ fenster = $script:H; name = 'Liste'; typ = 'List'; taste = 'runter'; dauer = 600 }
    Start-Sleep -Milliseconds 250
    $ist = Stand 'Listenwahl'
    $nr = 0
    if ($ist -match 'Eintrag (\d+)') { $nr = [int]$Matches[1] }
    Pruefe 'tasten mit dauer hält die Taste gedrückt' ((-not $r.Fehler) -and $r.Text -match 'gehalten' -and $nr -ge 6) ('Listenwahl ' + $ist + '; ' + $r.Text)
    $r = Rufe 'tasten' @{ fenster = $script:H; name = 'Liste'; typ = 'List'; taste = 'runter runter'; dauer = 300 }
    Pruefe 'tasten mit dauer nimmt nur eine einzelne Taste' ($r.Fehler -and $r.Text -match '\[(Art|Kind): falsche_angabe') $r.Text
}

function PruefeSchutz {
    # Sieht aus wie ein Zugangsschlüssel und wie eine Kartennummer, ist aber keins von beiden (Prüfnummer der Kartennetze).
    # Zusammengesetzt, damit beides so in keiner Datei steht.
    $geheim = 'gh' + 'p_' + ('Ab3' * 12)
    $karte = '4111 1111 ' + '1111 1111'
    [void](Rufe 'schreiben' (Ziel 'Textfeld' 'Edit' @{ text = ('Token ' + $geheim + ' Karte ' + $karte + ' Nummer 1234 5678 9012 3456') }))
    $r = Rufe 'text' (Ziel 'Textfeld' 'Edit' $null)
    Pruefe 'Zugangsschlüssel werden geschwärzt' ((-not $r.Fehler) -and $r.Text -match 'Zugangsschlüssel geschwärzt' -and -not $r.Text.Contains($geheim)) $r.Text
    Pruefe 'Kartennummern werden geschwärzt, andere Ziffernfolgen nicht' ($r.Text -match 'Kartennummer geschwärzt' -and -not $r.Text.Contains($karte) -and $r.Text.Contains('1234 5678 9012 3456')) $r.Text
    $l = Rufe 'lesen' @{ fenster = $script:H; suche = 'Token'; alles = $true }
    Pruefe 'auch lesen zeigt Schlüssel und Kartennummer nicht' ((-not $l.Fehler) -and $l.Text -match 'geschwärzt' -and -not $l.Text.Contains($geheim) -and -not $l.Text.Contains($karte)) $l.Text
    # Anmelde-Kopfzeilen werden geschwärzt, gewöhnliche Wörter mit ähnlichem Anfang nicht.
    $kopf = 'Authorization: Bearer ' + ('abc123def456' * 3)
    [void](Rufe 'schreiben' (Ziel 'Textfeld' 'Edit' @{ text = $kopf }))
    $r = Rufe 'text' (Ziel 'Textfeld' 'Edit' $null)
    Pruefe 'Anmelde-Kopfzeilen werden geschwärzt' ((-not $r.Fehler) -and $r.Text -match 'Bearer ‹Zugangsschlüssel geschwärzt›' -and -not $r.Text.Contains('abc123def456')) $r.Text
    $harmlos = 'sk-spinner-fading-circle-container Basic Donaudampfschifffahrtsgesellschaften 2026-12-25 12345678'
    [void](Rufe 'schreiben' (Ziel 'Textfeld' 'Edit' @{ text = $harmlos }))
    $r = Rufe 'text' (Ziel 'Textfeld' 'Edit' $null)
    Pruefe 'gewöhnlicher Text wird nicht geschwärzt' ((-not $r.Fehler) -and $r.Text.Contains($harmlos)) $r.Text
    # Hinter einer Kartennummer stehen oft Ablaufdatum oder Prüfnummer. Auch dann wird sie geschwärzt, ebenso mit geschützten Leerzeichen.
    $fest = $karte.Replace(' ', [string][char]0xA0)
    $eng = $karte.Replace(' ', '')
    [void](Rufe 'schreiben' (Ziel 'Textfeld' 'Edit' @{ text = ('A ' + $karte + ' 12/27 B ' + $fest + ' 123 C Nr.' + $eng + ' D') }))
    $r = Rufe 'text' (Ziel 'Textfeld' 'Edit' $null)
    $zahl = ([regex]::Matches($r.Text, 'Kartennummer geschwärzt')).Count
    Pruefe 'Kartennummern werden auch mit Ablaufdatum, Prüfnummer und geschützten Leerzeichen geschwärzt' ((-not $r.Fehler) -and $zahl -eq 3 -and $r.Text -notmatch '4111' -and $r.Text.Contains('12/27') -and $r.Text.Contains(' 123 C')) $r.Text
    # Kontonummern, Telefonnummern und Artikelnummern sind keine Kartennummern.
    $andere = 'IBAN DE12 ' + $karte + ' 00 Telefon +49 151 23456789 Artikel 4006381333931 Alt 4222222222222'
    [void](Rufe 'schreiben' (Ziel 'Textfeld' 'Edit' @{ text = $andere }))
    $r = Rufe 'text' (Ziel 'Textfeld' 'Edit' $null)
    Pruefe 'Kontonummern, Telefonnummern und Artikelnummern bleiben lesbar' ((-not $r.Fehler) -and $r.Text.Contains($andere)) $r.Text
    # Endet das gelesene Stück mitten in einer Kartennummer, kommt auch ihr Anfang nicht zurück (davor wird ein langer Schlüssel geschwärzt).
    $lang = '-----BEGIN PRIVATE KEY----- ' + ('A1b2' * 100) + ' -----END PRIVATE KEY----- Mitte ' + $karte
    [void](Rufe 'schreiben' (Ziel 'Textfeld' 'Edit' @{ text = $lang }))
    $r = Rufe 'text' (Ziel 'Textfeld' 'Edit' @{ max = ($lang.Length - 201) })
    Pruefe 'ein angeschnittenes Ende gibt keine halbe Kartennummer preis' ((-not $r.Fehler) -and $r.Text -match 'Zugangsschlüssel geschwärzt' -and $r.Text -match 'Mitte' -and $r.Text -notmatch '4111') $r.Text
    [void](Rufe 'schreiben' (Ziel 'Textfeld' 'Edit' @{ text = '' }))

    # Grundschutz: Die Passwort-Seiten der Browser und Passwort-Manager werden gar nicht erst geöffnet.
    $r = Rufe 'schirm' @{ aktion = 'edge'; url = 'chrome://password-manager/passwords' }
    Pruefe 'Grundschutz: die Passwort-Seite des Browsers wird nicht geöffnet' ($r.Fehler -and $r.Text -match 'Grundschutz' -and $r.Text -match '\[(Art|Kind): gesperrt') $r.Text
    $r = Rufe 'schirm' @{ aktion = 'start'; pfad = 'C:\Program Files\KeePass Password Safe 2\KeePass.exe' }
    Pruefe 'Grundschutz: ein Passwort-Manager wird nicht gestartet' ($r.Fehler -and $r.Text -match 'Grundschutz') $r.Text

    # Grundschutz: Ein Fenster, das dem Titel nach ein Passwort-Manager ist, bleibt zu, auch ohne Eintrag in der Sperrliste.
    $r = Rufe 'druecken' (Ziel 'Tresor oeffnen' 'Button' $null)
    $m = [regex]::Match($r.Text, 'neues Fenster (0x[0-9A-F]+) \S+ "‹gesperrt›"')
    Pruefe 'Grundschutz: der Titel eines Passwort-Managers wird nicht gezeigt' ($m.Success -and $r.Text -notmatch 'KeePass') $r.Text
    if ($m.Success) {
        $t = Rufe 'lesen' @{ fenster = $m.Groups[1].Value }
        Pruefe 'Grundschutz: ein Passwort-Manager wird nicht gelesen' ($t.Fehler -and $t.Text -match 'Grundschutz' -and $t.Text -match '\[(Art|Kind): gesperrt' -and $t.Text -notmatch '4711') $t.Text
        $t = Rufe 'bild' @{ fenster = $m.Groups[1].Value }
        Pruefe 'Grundschutz: kein Bild von einem Passwort-Manager' ($t.Fehler -and -not $t.Bild) $t.Text
    }
    $t = Rufe 'lesen' @{ fenster = 'GH KeePass' }
    Pruefe 'Grundschutz: auch über den Titel kommt die KI nicht heran' ($t.Fehler -and $t.Text -notmatch '4711') $t.Text
    [void](Rufe 'druecken' (Ziel 'Tresor schliessen' 'Button' $null))

    # Wird das bediente Fenster selbst zu etwas Gesperrtem, kommt von seinem Inhalt nichts mehr, auch nicht als Änderung.
    [void](Rufe 'lesen' @{ fenster = $script:H })
    $r = Rufe 'druecken' (Ziel 'Titel Tresor' 'Button' $null)
    Pruefe 'Grundschutz: wird das Fenster zum Passwort-Manager, kommt kein Inhalt mehr' ((-not $r.Fehler) -and $r.Text -match 'Titel jetzt "‹gesperrt›"' -and $r.Text -match 'etwas Gesperrtes' -and $r.Text -notmatch 'KeePass' -and $r.Text -notmatch 'Still: ' -and $r.Text -notmatch 'Im Fenster geändert') $r.Text
    $t = Rufe 'lesen' @{ fenster = $script:H }
    Pruefe 'Grundschutz: das Fenster bleibt zu, solange der Titel so lautet' ($t.Fehler -and $t.Text -match '\[(Art|Kind): gesperrt') $t.Text
    Start-Sleep -Milliseconds 2900
    $t = Rufe 'lesen' @{ fenster = $script:H; geaendert = $true }
    Pruefe 'Grundschutz: danach ist es wieder lesbar, ohne Reste von vorher' ((-not $t.Fehler) -and $t.Text -match 'noch nicht gelesen' -and $t.Text -notmatch '(?m)^- ') $t.Text
}

function PruefeTabellenseite {
    $seite = ([Uri](Join-Path $PSScriptRoot 'tabelle.html')).AbsoluteUri + '?token=' + $script:marke
    $r = Rufe 'schirm' @{ aktion = 'edge'; url = $seite } 35
    $w = ''
    if (-not $r.Fehler) { $w = Handle 'GH Tabellenseite' 12 }
    Pruefe 'Tabellenseite geht in Edge auf' ($w -ne '') $r.Text
    if ($w -eq '') { return }
    $t = [Diagnostics.Stopwatch]::StartNew()
    do { $r = Rufe 'lesen' @{ fenster = $w } 25; $fertig = $r.Text -match 'Zeile 3 versenden'; if (-not $fertig) { Start-Sleep -Milliseconds 400 } } while (-not $fertig -and $t.Elapsed.TotalSeconds -lt 8)
    Pruefe 'Webseite: große Tabelle steht als eine Zeile da' ($r.Text -match '"Bestellungen" \[Tabelle: 18 Zeilen, 4 Spalten; Inhalt mit tabelle nr=\d+\]' -and $r.Text -notmatch 'Kunde 07') $r.Text
    $r = Rufe 'tabelle' @{ fenster = $w }
    Pruefe 'Webseite: tabelle liefert Kopfzeile und Zeilen' ((-not $r.Fehler) -and $r.Text -match 'Nr \| Nummer \| Kunde \| Betrag \| Status' -and $r.Text -match '(?m)^\d+ \| B-003 \| Kunde 03 \| 30,00 € \| offen' -and $r.Text -match 'B-018') $r.Text
    $r = Rufe 'druecken' @{ fenster = $w; name = 'Zeile 3 versenden'; typ = 'Button'; erwarte = 'versandt' }
    Pruefe 'Webseite: der Schritt meldet die geänderte Zelle' ((-not $r.Fehler) -and $r.Text -match 'Im Fenster geändert seit dem letzten Lesen' -and $r.Text -match '(?m)^[~+] \d+ \S+ "versandt"' -and $r.Text -match 'Erwartung erfüllt') $r.Text
    $r = Rufe 'tabelle' @{ fenster = $w; ab = 3; max = 1 }
    Pruefe 'Webseite: die Tabelle zeigt den neuen Stand' ((-not $r.Fehler) -and $r.Text -match 'B-003 \| Kunde 03 \| 30,00 € \| versandt') $r.Text
}

# Nimmt vom Ende eines Eintrags genau die beiden Zeilen weg, die Geisterhand selbst an eine Antwort hängt: wo die Schreibmarke steht, und wie viel sich
# geändert hat. Die zweite darf nur Zahlen enthalten, und nach ihnen darf nichts mehr kommen: Jede weitere Zeile und jedes weitere Wort bleibt stehen und fällt auf.
function OhneMeldung([string]$t) {
    $t = $t -creplace '\nIm Fenster geändert seit dem letzten Lesen \(\d+ (neu|anders|weg)(, \d+ (anders|weg)){0,2}\)\.\z', ''
    $t -creplace '\nDanach: Schreibmarke in \w+ "[^"\n]{0,61}"( \(Passwortfeld\))?\.\z', ''
}

# Schlüssel in Adressen (…?token=…) gehören weder ins Protokoll noch in den Verlauf.
function PruefeProtokoll {
    $ordner = Join-Path $env:LOCALAPPDATA 'Geisterhand'
    # Was eine Folge liest, gehört so wenig in den Verlauf wie das, was ein einzelner Schritt liest.
    $merk = 'Lesestoff ' + $script:marke
    [void](Rufe 'schreiben' (Ziel 'Textfeld' 'Edit' @{ text = $merk }))
    $r = Rufe 'folge' @{ schritte = @((@{ werkzeug = 'text' } + (Ziel 'Textfeld' 'Edit' $null)), @{ werkzeug = 'lesen'; fenster = $script:H; suche = 'Lesestoff'; alles = $true }, @{ werkzeug = 'menue'; fenster = $script:H }, @{ werkzeug = 'schirm'; aktion = 'fenster' }) }
    Pruefe 'eine Folge kann lesen' ((-not $r.Fehler) -and ([regex]::Matches($r.Text, [regex]::Escape($merk))).Count -ge 2 -and $r.Text -match '(?m)^4\. schirm: ') $r.Text
    [void](Rufe 'schreiben' (Ziel 'Textfeld' 'Edit' @{ text = '' }))
    $funde = 0
    foreach ($d in 'protokoll.log', 'verlauf.jsonl', 'verlauf_alt.jsonl') {
        $pfad = Join-Path $ordner $d
        if (Test-Path -LiteralPath $pfad) { $funde += @(Get-Content -LiteralPath $pfad -Tail 1500 -Encoding UTF8 | Select-String -SimpleMatch $script:marke).Count }
    }
    Pruefe 'Schlüssel aus Adressen stehen nicht im Protokoll' ($funde -eq 0) ('Fundstellen: ' + $funde)

    # Der Verlauf hält fest, was getan wurde, nicht was im Fenster stand: keine Zeile mit „neu, anders, weg“ aus diesem Lauf.
    $seit = $script:beginn.ToString('yyyy-MM-ddTHH:mm:ss')
    $inhalt = 0
    $geprueft = 0
    $stellen = ''
    # Ist die Datei voll, beginnt Geisterhand mitten im Lauf eine neue: Dann steht der Anfang in verlauf_alt.jsonl.
    foreach ($pfad in (Join-Path $ordner 'verlauf_alt.jsonl'), (Join-Path $ordner 'verlauf.jsonl')) {
        if (-not (Test-Path -LiteralPath $pfad)) { continue }
        foreach ($z in (Get-Content -LiteralPath $pfad -Tail 1500 -Encoding UTF8)) {
            try { $o = ConvertFrom-Json -InputObject $z } catch { continue }
            if ([string]::CompareOrdinal([string]$o.t, $seit) -lt 0) { continue }
            $geprueft++
            $davor = $inhalt
            $erg = [string]$o.erg
            $kern = OhneMeldung $erg
            if ($erg -match '\(vorher |(?m)^[~+] \d+ ') { $inhalt++ }
            # Lesende Schritte stehen nur mit ihrer Menge da: Menüs und Fensterlisten in einer Zeile, in Folgen nur der Name des Schritts.
            elseif ($o.ok -and [string]$o.w -eq 'menue' -and -not $o.p.waehlen -and $kern -match "`n") { $inhalt++ }
            elseif ($o.ok -and [string]$o.w -eq 'schirm' -and [string]$o.p.aktion -eq 'fenster' -and $kern -match "`n") { $inhalt++ }
            elseif ([string]$o.w -eq 'folge' -and $erg -match '(?m)^\d+\. (lesen|text|tabelle|fenster|menue|schirm|bild|downloads): (?!Fehler|Ungewiss|Gesperrt)') { $inhalt++ }
            elseif ([string]$o.w -eq 'folge' -and @($erg -split "`n" | Where-Object { $_ -notmatch '^(\d+\. \w*(: .*)?|Abgebrochen (bei|nach) Schritt .*)$' }).Count -gt 0) { $inhalt++ }
            # Welche Stelle es ist, steht nur auf dem Bau-Server im Ergebnis: Auf einem echten PC könnten es Einträge einer anderen Sitzung sein.
            if ($inhalt -gt $davor -and $env:CI -eq 'true') { $stellen += ' || ' + $o.w + ' ok=' + $o.ok + ': ' + $erg }
        }
    }
    Pruefe 'im Verlauf steht kein Fensterinhalt' ($geprueft -gt 50 -and $inhalt -eq 0) ('geprüfte Einträge: ' + $geprueft + ', mit Inhalt: ' + $inhalt + $stellen)
}

# ---------------------------------------------------------------- Ab 0.15: zweites Testfenster

function Stand2([string]$wort) {
    $r = Rufe 'lesen' @{ fenster = $script:H2; suche = ($wort + ':'); alles = $true }
    $m = [regex]::Match($r.Text, '"' + [regex]::Escape($wort) + ': ?([^"\r\n]*)"')
    if ($m.Success) { return $m.Groups[1].Value }
    return '(nicht gefunden) ' + $r.Text
}

function WarteStand2([string]$wort, [string]$soll) {
    $t = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        $ist = Stand2 $wort
        if ($ist -eq $soll -or $t.ElapsedMilliseconds -gt 2500) { return $ist }
        Start-Sleep -Milliseconds 100
    }
}

function PruefeStand2([string]$name, $r, [string]$wort, [string]$soll) {
    $ist = WarteStand2 $wort $soll
    Pruefe $name ((-not $r.Fehler) -and $ist -eq $soll) ($wort + ' ist "' + $ist + '" statt "' + $soll + '"; ' + $r.Text)
}

function Ziel2([string]$name, $weitere) {
    $a = @{ fenster = $script:H2; name = $name }
    if ($weitere -ne $null) { foreach ($k in $weitere.Keys) { $a[$k] = $weitere[$k] } }
    return $a
}

function StarteZweites {
    $skript = Join-Path $PSScriptRoot 'testfenster2.ps1'
    $r = Rufe 'schirm' @{ aktion = 'start'; pfad = (Join-Path $env:SystemRoot 'System32\conhost.exe'); argumente = ('--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + $skript + '"') } 25
    $script:H2 = Handle 'GH Stufe 2' 25
    Pruefe 'zweites Testfenster liegt auf dem versteckten Bildschirm' ($script:H2 -ne '') $r.Text
}

function PruefeRueckfrage {
    try {
        Antwort 'nein'
        $r = Rufe 'druecken' (Ziel2 'Loeschen' $null)
        $ist = Stand2 'Geklickt'
        Pruefe 'Rückfrage: abgelehnt heißt, der Knopf wird nicht gedrückt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): nutzer_abgelehnt \| (Angekommen: nein|Arrived: no)' -and $ist -eq '') ('Geklickt ist "' + $ist + '"; ' + $r.Text)
        $r = Rufe 'klick' (Ziel2 'Loeschen' $null)
        Pruefe 'Rückfrage: auch klick mit Name fragt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): nutzer_abgelehnt' -and (Stand2 'Geklickt') -eq '') $r.Text
        $r = Rufe 'klick' @{ fenster = $script:H2; x = 80; y = 75 }
        Pruefe 'Rückfrage: auch klick auf den bloßen Punkt fragt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): nutzer_abgelehnt' -and (Stand2 'Geklickt') -eq '') $r.Text
        $r = Rufe 'menue' @{ fenster = $script:H2; waehlen = 'Datei > Alles loeschen' }
        Pruefe 'Rückfrage: ein heikler Menüpunkt fragt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): nutzer_abgelehnt' -and (Stand2 'Menue') -eq '') $r.Text
        foreach ($t in 'strg+enter', 'Shift+Delete', 'tab umschalt+entf') {
            $r = Rufe 'tasten' (Ziel2 'Mehrzeilig' @{ taste = $t })
            Pruefe ('Rückfrage: tasten mit ' + $t + ' fragt') ($r.Fehler -and $r.Text -match '\[(Art|Kind): nutzer_abgelehnt') $r.Text
        }
        $r = Rufe 'tasten' (Ziel2 'Loeschen' @{ taste = 'enter' })
        Pruefe 'Rückfrage: Enter auf einem heiklen Knopf fragt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): nutzer_abgelehnt') $r.Text
        $r = Rufe 'druecken' (Ziel2 'Harmlos' $null)
        PruefeStand2 'Rückfrage: ein harmloser Knopf geht ohne Frage' $r 'Geklickt' 'Harmlos'
        $r = Rufe 'menue' @{ fenster = $script:H2; waehlen = 'Datei > Neu' }
        PruefeStand2 'Rückfrage: ein harmloser Menüpunkt geht ohne Frage' $r 'Menue' 'Neu'
        Antwort 'zeit'
        $r = Rufe 'druecken' (Ziel2 'Loeschen' $null)
        Pruefe 'Rückfrage: ohne Antwort passiert nichts' ($r.Fehler -and $r.Text -match '\[(Art|Kind): rueckfrage_offen' -and (Stand2 'Geklickt') -eq 'Harmlos') $r.Text
    }
    finally { Antwort 'ja' }
    $r = Rufe 'druecken' (Ziel2 'Loeschen' $null)
    PruefeStand2 'Rückfrage: nach dem Erlauben wird gedrückt' $r 'Geklickt' 'Loeschen'

    # Während einer Freigabe geht alles ohne Frage durch. Dann muss es wenigstens im Verlauf stehen.
    [void](Rufe 'druecken' (Ziel2 'Harmlos' $null))
    Antwort 'frei'
    try { $r = Rufe 'druecken' (Ziel2 'Loeschen' $null) } finally { Antwort 'ja' }
    PruefeStand2 'Freigabe: der heikle Schritt geht ohne Frage' $r 'Geklickt' 'Loeschen'
    $pfad = Join-Path (Join-Path $env:LOCALAPPDATA 'Geisterhand') 'verlauf.jsonl'
    $zeilen = @(Get-Content -LiteralPath $pfad -Tail 40 -Encoding UTF8 | Where-Object { $_ -match 'Loeschen' -and $_ -match '"druecken"' })
    $letzte = if ($zeilen.Count -gt 0) { $zeilen[$zeilen.Count - 1] } else { '' }
    Pruefe 'Freigabe: im Verlauf steht, dass nicht gefragt wurde' ($letzte -match 'ohne Rückfrage, Freigabe bis \d\d:\d\d') $letzte

    # Das echte Fenster, hier auf dem versteckten Bildschirm: Die KI darf es weder lesen noch beantworten, und geschickte Nachrichten zählen nicht.
    $daten = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('{"p":"probe","f":"GH Probe","a":"druecken","n":"Senden"}'))
    $r = Rufe 'schirm' @{ aktion = 'start'; pfad = $script:exe; argumente = ('rueckfrage ' + $daten) }
    $w = Handle 'Geisterhand fragt nach' 10
    Pruefe 'Rückfrage-Fenster geht auf' ($w -ne '') $r.Text
    if ($w -eq '') { return }
    foreach ($v in @{ w = 'lesen'; a = @{ fenster = $w } }, @{ w = 'klick'; a = @{ fenster = $w; x = 60; y = 170 } }, @{ w = 'tasten'; a = @{ fenster = $w; taste = 'enter' } }, @{ w = 'bild'; a = @{ fenster = $w } }) {
        $r = Rufe $v.w $v.a
        Pruefe ('Rückfrage-Fenster ist für die KI gesperrt (' + $v.w + ')') ($r.Fehler -and $r.Text -match '\[(Art|Kind): gesperrt') $r.Text
    }
    Start-Sleep -Milliseconds 1500
    $r = Rufe 'druecken' (Ziel2 'Rueckfrage antippen' $null)
    $teile = WarteStand2 'Tippen' '4'      # vier Knöpfe: Erlauben, 15 Minuten, Ablehnen, Immer
    Start-Sleep -Milliseconds 300
    $r = Rufe 'schirm' @{ aktion = 'fenster' }
    Pruefe 'Rückfrage-Fenster: geschickte Klicks und Tasten beantworten es nicht' ($teile -eq '4' -and $r.Text -match 'Geisterhand fragt nach') ('Teile: ' + $teile + '; ' + $r.Text)
    Get-CimInstance Win32_Process -Filter ("Name='" + (Split-Path $script:exe -Leaf) + "'") | Where-Object { $_.CommandLine -match ' rueckfrage ' -and $_.ExecutablePath -eq $script:exe } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
}

function PruefeTexterkennung {
    $r = Rufe 'druecken' (Ziel2 'Malfenster oeffnen' $null)
    $w = Handle 'GH Malfenster' 8
    Pruefe 'Malfenster geht auf' ($w -ne '') $r.Text
    if ($w -eq '') { return }
    $r = Rufe 'lesen' @{ fenster = $w }
    if ($r.Text -match 'Texterkennung nicht verf') { Pruefe 'Texterkennung fehlt auf diesem PC und wird so gemeldet' ($r.Text -match 'Sprachpaket') $r.Text; return }
    Pruefe 'lesen erkennt den Text eines selbst gemalten Fensters' ((-not $r.Fehler) -and $r.Text -match 'keine lesbaren Elemente' -and $r.Text -match '(?m)^\d+,\d+ "Rechnung Nummer 2741 vom Dezember"') $r.Text
    Pruefe 'Texterkennung liest auch kleine Schrift' ($r.Text -match 'Der Betrag wird am Freitag gebucht') $r.Text
    # Windows erkennt die Zeile mit dem Schlüssel nur in gut der Hälfte der Aufnahmen (gemessen 01.01.2027: 36 von 60). Fehlt sie, ist nichts zu schwärzen:
    # noch einmal lesen, bis sie da war. Sichtbar sein darf der Schlüssel in keiner einzigen Lesung.
    $z = $r; $offen = $false; $gesehen = $false
    for ($i = 0; $i -lt 12; $i++) {
        if ($z.Text -match 'Ab3Ab3') { $offen = $true }
        if ($z.Text -match 'geschwärzt') { $gesehen = $true }
        if ($offen -or $gesehen) { break }
        $z = Rufe 'lesen' @{ fenster = $w }
    }
    Pruefe 'Texterkennung schwärzt Zugangsschlüssel' ($gesehen -and -not $offen) $z.Text
    $weiter = [regex]::Match($r.Text, '(?m)^(\d+),(\d+) "Weiter"')
    $ab = [regex]::Match($r.Text, '(?m)^(\d+),(\d+) "Absenden"')
    Pruefe 'Texterkennung trennt, was weit auseinander steht' ($weiter.Success -and $ab.Success) $r.Text
    if ($weiter.Success -and $ab.Success) {
        Antwort 'nein'
        $k = Rufe 'klick' @{ fenster = $w; x = [int]$ab.Groups[1].Value; y = [int]$ab.Groups[2].Value }
        Antwort 'ja'
        Pruefe 'Rückfrage: auch bei erkanntem Text' ($k.Fehler -and $k.Text -match '\[(Art|Kind): nutzer_abgelehnt') $k.Text
        $k = Rufe 'klick' @{ fenster = $w; x = [int]$weiter.Groups[1].Value; y = [int]$weiter.Groups[2].Value }
        Pruefe 'klick trifft den Punkt aus der Texterkennung' ((Handle 'GH Malfenster Weiter getroffen' 3) -ne '') $k.Text
    }
    $r = Rufe 'lesen' @{ fenster = $script:H2; texterkennung = $true; suche = 'vorname' }
    Pruefe 'lesen mit texterkennung=true und suche' ((-not $r.Fehler) -and $r.Text -match '(?m)^\d+,\d+ "Vorname:?"' -and $r.Text -notmatch 'Wohnort') $r.Text
    $r = Rufe 'lesen' @{ fenster = $script:H2; texterkennung = $true; typ = 'Button' }
    Pruefe 'texterkennung verträgt sich nicht mit typ' ($r.Fehler -and $r.Text -match '\[(Art|Kind): falsche_angabe') $r.Text
    [void](Rufe 'fensteraktion' @{ fenster = $w; aktion = 'schliessen' })
}

function PruefeAlteTeile {
    $r = Rufe 'lesen' @{ fenster = $script:H2 }
    Pruefe 'namenlose Felder zeigen den Text daneben und darüber' ($r.Text -match 'Edit[^\r\n]*\((bei) "Vorname"\)' -and $r.Text -match 'Edit[^\r\n]*\((bei) "Wohnort"\)') $r.Text
    $r = Rufe 'schreiben' (Ziel2 'Vorname' @{ text = 'Ada' })
    PruefeStand2 'ein namenloses Feld ist über seine Beschriftung zu finden' $r 'Feld1' 'Ada'
    $r = Rufe 'schreiben' (Ziel2 'Wohnort' @{ text = 'Ulm' })
    PruefeStand2 'auch mit der Beschriftung darüber' $r 'Feld2' 'Ulm'
    $r = Rufe 'druecken' (Ziel2 'Altes Teil' $null)
    PruefeStand2 'ein altes Teil ohne Bedienmuster: Standardaktion statt Klick' $r 'Alt' 'Standardaktion'
    $r = Rufe 'schreiben' (Ziel 'Auswahlfeld' 'ComboBox' @{ text = 'Blau' })
    PruefeStand 'schreiben wählt in einem Auswahlfeld den Eintrag' $r 'Gewaehlt' 'Blau'
    $r = Rufe 'schreiben' (Ziel 'Auswahlfeld' 'ComboBox' @{ text = 'gru' })
    PruefeStand 'schreiben findet den Eintrag auch am eindeutigen Anfang' $r 'Gewaehlt' 'Gruen'
    $r = Rufe 'schreiben' (Ziel 'Auswahlfeld' 'ComboBox' @{ text = 'Lila' })
    Pruefe 'ein Eintrag, den es nicht gibt, wird mit der Auswahl gemeldet' ($r.Fehler -and $r.Text -match '\[(Art|Kind): eintrag_fehlt' -and $r.Text -match '"Rot", "Gruen", "Blau"' -and (Stand 'Gewaehlt') -eq 'Gruen') $r.Text
}

# Ein Fenster, dessen Lesen länger dauert, als Geisterhand beim ersten Mal vergleicht: Die Leerlauf-Bremse muss trotzdem greifen, und sie darf nichts behaupten.
# „Offen“ heißt nicht „sichtbar“: zeigen legt ein verdecktes Fenster ohne Fokus über die anderen.
function PruefeObenauf {
    $oben = { ([regex]::Matches((Rufe 'schirm' @{ aktion = 'fenster' }).Text, '(?m)^(0x[0-9A-Fa-f]+) \S+ "GH ') | Select-Object -First 1).Groups[1].Value }
    [void](Rufe 'fensteraktion' @{ fenster = $script:H; aktion = 'zeigen' })
    $r = Rufe 'fensteraktion' @{ fenster = $script:H2; aktion = 'zeigen' }
    $ist = & $oben
    Pruefe 'zeigen legt ein Fenster über das andere' ((-not $r.Fehler) -and $r.Text -notmatch 'verdeckt' -and $ist -eq $script:H2) ('oben liegt ' + $ist + ' statt ' + $script:H2 + '; ' + $r.Text)
    $r = Rufe 'fensteraktion' @{ fenster = $script:H; aktion = 'zeigen' }
    $ist = & $oben
    Pruefe 'zeigen holt auch das verdeckte wieder nach oben' ((-not $r.Fehler) -and $r.Text -notmatch 'verdeckt' -and $ist -eq $script:H) ('oben liegt ' + $ist + ' statt ' + $script:H + '; ' + $r.Text)
}

function PruefeTraege {
    $r = Rufe 'druecken' (Ziel2 'Traeges Fenster' $null)
    $w = Handle 'GH Traege' 8
    Pruefe 'träges Fenster geht auf' ($w -ne '') $r.Text
    if ($w -eq '') { return }
    $t = [Diagnostics.Stopwatch]::StartNew()
    $r = Rufe 'lesen' @{ fenster = $w }
    $ms = $t.ElapsedMilliseconds
    $nr = [int][regex]::Match($r.Text, '(?m)^\s*(\d+) Button "Ohne Wirkung"').Groups[1].Value
    Pruefe 'das träge Fenster braucht zum Lesen über eine Sekunde' ($nr -gt 0 -and $ms -gt 1000) ('nach ' + $ms + ' ms; ' + $r.Text)
    $texte = @()
    $alle = 'Lesen ' + $ms + ' ms'
    foreach ($i in 1..6) {
        $t = [Diagnostics.Stopwatch]::StartNew()
        $r = Rufe 'druecken' @{ nr = $nr } 30
        $texte += $r.Text
        $alle += ' || Druck ' + $i + ' (' + $t.ElapsedMilliseconds + ' ms): ' + ($r.Text -split '\n' | Select-Object -Last 1)
    }
    Pruefe 'träge: der erste Schritt wird nicht verglichen und sagt nichts dazu' ($texte[0] -notmatch 'nichts Lesbares geändert' -and $texte[0] -notmatch 'Ungeprüft|Leerlauf') $alle
    Pruefe 'träge: ein Schritt mit nr wird nach dem ausgelassenen Vergleich beim zweiten Mal geprüft' ($texte[1] -match 'nichts Lesbares geändert' -and $texte[1] -notmatch 'Ungeprüft|Leerlauf') $alle
    Pruefe 'träge: gezählt wird nur, was geprüft ist' ($texte[2] -notmatch 'Leerlauf' -and $texte[3] -match 'Leerlauf: Genau dieser Schritt hat jetzt 3-mal' -and $texte[4] -match 'jetzt 4-mal') $alle
    Pruefe 'träge: danach greift die Sperre' ($r.Fehler -and $r.Text -match '\[(Art|Kind): leerlauf') $alle
    $ist = WarteStand2 'Traege' '5'
    Pruefe 'träge: ausgeführt wurden genau fünf Schritte' ($ist -eq '5') ('Traege ist ' + $ist)
    # Ein Schritt mit Wirkung zählt nie, so oft er auch kommt.
    $texte = @()
    foreach ($i in 1..4) { $r = Rufe 'druecken' @{ fenster = $w; name = 'Mit Wirkung' } 30; $texte += $r.Text }
    Pruefe 'träge: ein Schritt, der jedes Mal wirkt, gilt nie als Leerlauf' (($texte -join ' ') -notmatch 'Leerlauf|Ungeprüft|Fehler' -and $r.Text -match 'Wirkung: 4') ($texte -join ' || ')
    [void](Rufe 'fensteraktion' @{ fenster = $w; aktion = 'schliessen' })

    # Noch langsamer: Auch die fünf Sekunden für eine Wiederholung reichen nicht. Dann bleibt es offen und zählt nicht als „nichts bewirkt“.
    $r = Rufe 'druecken' (Ziel2 'Sehr traeges Fenster' $null)
    $w = Handle 'GH Sehr traege' 8
    Pruefe 'sehr träges Fenster geht auf' ($w -ne '') $r.Text
    if ($w -eq '') { return }
    $texte = @()
    $alle = ''
    foreach ($i in 1..3) {
        $t = [Diagnostics.Stopwatch]::StartNew()
        $r = Rufe 'klick' @{ fenster = $w; x = 80; y = 65 } 40
        $texte += $r.Text
        $alle += ' || Klick ' + $i + ' (' + $t.ElapsedMilliseconds + ' ms): ' + $r.Text
    }
    Pruefe 'sehr träge: was sich nicht prüfen ließ, steht erst bei der Wiederholung in der Antwort' ($texte[0] -notmatch 'Ungeprüft' -and $texte[1] -match 'Ungeprüft: Ob dieser Schritt etwas bewirkt hat' -and $texte[1] -notmatch 'lief jetzt') $alle
    Pruefe 'sehr träge: ungeprüft gilt nicht als Leerlauf, ab dem dritten Mal mit Hinweis' ($texte[2] -match 'Genau dieser Schritt lief jetzt 3-mal' -and ($texte -join ' ') -notmatch 'Leerlauf|nichts Lesbares geändert') $alle
    $ist = WarteStand2 'Traege' '3'
    Pruefe 'sehr träge: die Schritte sind trotzdem angekommen' ($ist -eq '3') ('Traege ist ' + $ist)
    [void](Rufe 'fensteraktion' @{ fenster = $w; aktion = 'schliessen' })
}

# Ein Programm, das gerade startet oder eine große Datei lädt, nimmt einige Sekunden lang nichts an. Wer nur liest, wartet das ab; ein Schritt kommt früh mit einem Fehler zurück.
function PruefeBeschaeftigt {
    $vorher = Stand2 'Geklickt'
    foreach ($v in 'lesen', 'warten', 'weg', 'druecken') {
        [void](Rufe 'druecken' (Ziel2 'Kurz beschaeftigt' $null))
        Start-Sleep -Milliseconds 1700
        $t = [Diagnostics.Stopwatch]::StartNew()
        if ($v -eq 'lesen') {
            $r = Rufe 'lesen' @{ fenster = $script:H2 }
            Pruefe 'lesen wartet ab, bis ein beschäftigtes Programm wieder antwortet' ((-not $r.Fehler) -and $r.Text -match 'Button "Harmlos"' -and $t.ElapsedMilliseconds -gt 1000) ('nach ' + $t.ElapsedMilliseconds + ' ms; ' + $r.Text)
        }
        elseif ($v -eq 'warten') {
            $r = Rufe 'warten' @{ fenster = $script:H2; suche = 'Harmlos'; sekunden = 15 }
            Pruefe 'warten gibt bei einem beschäftigten Programm nicht vor seiner Zeit auf' ((-not $r.Fehler) -and $r.Text -match '^Da nach' -and $t.ElapsedMilliseconds -gt 1000) ('nach ' + $t.ElapsedMilliseconds + ' ms; ' + $r.Text)
        }
        elseif ($v -eq 'weg') {
            $r = Rufe 'warten' @{ fenster = $script:H2; suche = 'Harmlos'; weg = $true; sekunden = 1 }
            Pruefe 'warten mit weg hält ein beschäftigtes Programm nicht für verschwunden' ($r.Fehler -and $r.Text -match '^Zeit abgelaufen') ('nach ' + $t.ElapsedMilliseconds + ' ms; ' + $r.Text)
        }
        else {
            $r = Rufe 'druecken' (Ziel2 'Harmlos' $null)
            $ms = $t.ElapsedMilliseconds
            Start-Sleep -Milliseconds 3500
            $ist = Stand2 'Geklickt'
            Pruefe 'ein Schritt wartet nicht so lange und wird nicht ausgeführt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): programm_haengt' -and $ms -lt 3500 -and $ist -eq $vorher) ('nach ' + $ms + ' ms, Geklickt ist "' + $ist + '"; ' + $r.Text)
        }
    }
}

function PruefeDialoge {
    $r = Rufe 'druecken' (Ziel2 'Modal oeffnen' $null)
    $d = Handle 'GH Frage offen' 5
    Pruefe 'Dialog geht auf' ($d -ne '') $r.Text
    if ($d -eq '') { return }
    $vorher = Stand2 'Geklickt'
    foreach ($v in @{ w = 'druecken'; a = (Ziel2 'Harmlos' $null) }, @{ w = 'schreiben'; a = (Ziel2 'Mehrzeilig' @{ text = 'x' }) }, @{ w = 'tasten'; a = (Ziel2 'Mehrzeilig' @{ text = 'x' }) },
                   @{ w = 'klick'; a = @{ fenster = $script:H2; x = 200; y = 75 } }, @{ w = 'menue'; a = @{ fenster = $script:H2; waehlen = 'Datei > Neu' } }) {
        $r = Rufe $v.w $v.a
        Pruefe ('offener Dialog wird genannt (' + $v.w + ')') ($r.Fehler -and $r.Text -match '\[(Art|Kind): dialog_offen' -and $r.Text.Contains('GH Frage offen') -and $r.Text.Contains($d)) $r.Text
    }
    $r = Rufe 'lesen' @{ fenster = $script:H2 }
    Pruefe 'lesen weist auf den offenen Dialog hin' ((-not $r.Fehler) -and $r.Text -match 'wartet der Dialog "GH Frage offen"') $r.Text
    $r = Rufe 'druecken' (Ziel2 'Fertig' @{ wartezeit = 0 })
    Pruefe 'ein Element des Dialogs im falschen Fenster gesucht: der Dialog wird genannt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): dialog_offen') $r.Text
    [void](Rufe 'druecken' @{ fenster = $d; name = 'Fertig' })
    Start-Sleep -Milliseconds 300
    $r = Rufe 'druecken' (Ziel2 'Harmlos' $null)
    PruefeStand2 'nach dem Dialog geht es weiter' $r 'Geklickt' 'Harmlos'
}

# Was der Nutzer in der Zwischenablage hat, wird hier nur verglichen, nie gezeigt oder verändert.
function Abdruck {
    Add-Type -AssemblyName System.Windows.Forms
    for ($i = 0; $i -lt 20; $i++) {
        try {
            $o = [Windows.Forms.Clipboard]::GetDataObject()
            if ($o -eq $null) { return 'leer' }
            $f = @($o.GetFormats($false) | Where-Object { $_ -notmatch '^(ExcludeClipboardContentFromMonitorProcessing|CanIncludeInClipboardHistory|CanUploadToCloudClipboard|Clipboard Viewer Ignore|DataObject|Ole Private Data|FileContents)$' } | Sort-Object)
            # Diese Textarten ergänzt Windows selbst; ob sie in der Aufzählung stehen, hängt nur davon ab, wer den Text abgelegt hat.
            if ($f -contains 'UnicodeText') { $f = @($f | Where-Object { $_ -notmatch '^(Text|OEMText|Locale)$' }) }
            $h = [string][Windows.Forms.Clipboard]::GetText()
            return ($f -join ',') + '#' + $h.Length + '#' + $h.GetHashCode()
        } catch { Start-Sleep -Milliseconds 50 }
    }
    return 'nicht lesbar'
}

function PruefeEinfuegen {
    $vorher = Abdruck
    [void](Rufe 'schreiben' (Ziel2 'Mehrzeilig' @{ text = '' }))
    $r = Rufe 'tasten' (Ziel2 'Mehrzeilig' @{ text = "Zeile eins`nZeile zwei, äöü €"; einfuegen = $true })
    if ($r.Fehler -and $r.Text -match 'nicht zu sichern') { Pruefe 'Einfügen: nicht zu sichernder Inhalt wird nicht angetastet' ((Abdruck) -eq $vorher) $r.Text; return }
    PruefeStand2 'Einfügen über die Zwischenablage' $r 'Feld3' 'Zeile eins|Zeile zwei, äöü €'
    Pruefe 'die Zwischenablage ist danach wie vorher' ((Abdruck) -eq $vorher) ('Der Inhalt ist ein anderer. Arten vorher: ' + ($vorher -split '#')[0] + '; danach: ' + ((Abdruck) -split '#')[0])
    $r = Rufe 'tasten' @{ fenster = $script:H; name = 'Kennwort'; typ = 'Edit'; text = 'x'; einfuegen = $true }
    Pruefe 'Einfügen in ein Passwortfeld wird abgelehnt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): nur_nutzer') $r.Text
    $r = Rufe 'tasten' (Ziel2 'Harmlos' @{ text = 'x'; einfuegen = $true })
    Pruefe 'Einfügen, wo es kein Feld gibt, wird gemeldet' ($r.Fehler -and $r.Text -match '\[(Art|Kind): zwischenablage' -and (Abdruck) -eq $vorher) $r.Text
    $r = Rufe 'tasten' (Ziel2 'Mehrzeilig' @{ taste = 'enter'; einfuegen = $true })
    Pruefe 'einfuegen braucht text' ($r.Fehler -and $r.Text -match '\[(Art|Kind): falsche_angabe') $r.Text

    # Ohne nr: Nachgesehen wird in dem Feld, das im Fenster die Tastatur hat.
    [void](Rufe 'schreiben' (Ziel2 'Mehrzeilig' @{ text = '' }))
    [void](Rufe 'klick' (Ziel2 'Mehrzeilig' $null))
    $r = Rufe 'tasten' @{ fenster = $script:H2; text = 'ohne Nummer'; einfuegen = $true; taste = 'enter' }
    PruefeStand2 'Einfügen ohne nr, danach die Taste' $r 'Feld3' 'ohne Nummer|'
    Pruefe 'Einfügen ohne nr wird im Feld nachgeprüft' ((-not $r.Fehler) -and $r.Text -match '^Eingefügt' -and $r.Text -notmatch 'nicht prüfen') $r.Text

    # Ein fremdes Programm schnappt sich alles, was in die Zwischenablage kommt. Es darf Geisterhand nicht vorgaukeln, das Ziel hätte den Text schon.
    $merk = Join-Path $env:TEMP ('gh-beobachter-' + $PID + '.txt')
    $i = New-Object Diagnostics.ProcessStartInfo 'powershell.exe', ('-NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $PSScriptRoot 'beobachter.ps1') + '" -datei "' + $merk + '"')
    $i.UseShellExecute = $false
    $i.CreateNoWindow = $true
    $b = [Diagnostics.Process]::Start($i)
    try {
        $t = [Diagnostics.Stopwatch]::StartNew()
        while (-not (Test-Path -LiteralPath $merk) -and $t.Elapsed.TotalSeconds -lt 20) { Start-Sleep -Milliseconds 100 }
        $davor = Abdruck
        [void](Rufe 'schreiben' (Ziel2 'Mehrzeilig' @{ text = '' }))
        $r = Rufe 'tasten' (Ziel2 'Mehrzeilig' @{ text = 'GH-Beobachtet eins'; einfuegen = $true })
        PruefeStand2 'Einfügen, während ein anderes Programm die Zwischenablage beobachtet' $r 'Feld3' 'GH-Beobachtet eins'
        Start-Sleep -Milliseconds 300
        $sah = if (Test-Path -LiteralPath $merk) { [IO.File]::ReadAllText($merk) } else { '' }
        Pruefe 'wer den Text schon vor dem Einfügen haben will, bekommt ihn nie' ($sah -match '^bereit (leer|gesehen)' -and $sah -notmatch 'leer .*gesehen') ('Der Beobachter bekam: ' + $sah)
        Pruefe 'die Zwischenablage ist auch dann danach wie vorher' ((Abdruck) -eq $davor) 'Der Inhalt ist ein anderer.'
    }
    finally {
        [IO.File]::WriteAllText($merk + '.ende', '')
        if (-not $b.WaitForExit(3000)) { $b.Kill() }
        foreach ($d in $merk, ($merk + '.ende')) { try { [IO.File]::Delete($d) } catch { } }
    }
}

function PruefeZiehen {
    $l = Rufe 'lesen' @{ fenster = $script:H2; texterkennung = $true; suche = 'Vorname' }
    $r = Rufe 'klick' (Ziel2 'Zugfeld' @{ nach_x = 60; nach_y = 420 })
    $ist = Stand2 'Zug'
    Pruefe 'Ziehen kommt mit gedrückter Taste an' ((-not $r.Fehler) -and $r.Text -match '^Gezogen' -and $ist -match '^150,60 nach -?\d+,\d+ gezogen$') ('Zug ist "' + $ist + '"; ' + $r.Text)
    $r = Rufe 'klick' (Ziel2 'Ablegefeld' @{ nach_x = 60; nach_y = 420 })
    $ist = WarteStand2 'Ablage' 'Ergebnis None'
    Pruefe 'Ziehen und Ablegen wird erkannt und abgebrochen, ohne etwas abzulegen' ($r.Fehler -and $r.Text -match '\[(Art|Kind): ziehen_geht_nicht' -and $ist -eq 'Ergebnis None') ('Ablage ist "' + $ist + '"; ' + $r.Text)
    $r = Rufe 'klick' (Ziel2 'Zugfeld' @{ nach_x = 60 })
    Pruefe 'Ziehen braucht beide Zielangaben' ($r.Fehler -and $r.Text -match '\[(Art|Kind): falsche_angabe') $r.Text
}

# Zuletzt am zweiten Fenster: Danach steckt darin ein Teil, das nicht mehr antwortet.
function PruefeTeilantwort {
    [void](Rufe 'druecken' (Ziel2 'Teil haengt' $null))
    Start-Sleep -Milliseconds 1500
    $t = [Diagnostics.Stopwatch]::StartNew()
    $r = Rufe 'lesen' @{ fenster = $script:H2; zeit = 3 } 30
    Pruefe 'hängt nur ein Teil des Fensters, kommt der Rest als Teilantwort' ((-not $r.Fehler) -and $r.Text -match 'Teilantwort' -and $r.Text -match '\[antwortet nicht\]' -and $r.Text -match '(?m)Button "Harmlos"\s*$' -and $r.Text -match 'Ein Teil fehlt' -and @($r.Text -split "`n" | Where-Object { $_ -match '\bEdit\b' }).Count -ge 3) ('nach ' + $t.ElapsedMilliseconds + ' ms; ' + $r.Text)
}

# Ganz am Ende: Danach reagiert das Testfenster einige Sekunden lang nicht.
function PruefeHaenger {
    [void](Rufe 'druecken' (Ziel 'Haenger' 'Button' $null))
    # Windows selbst merkt es erst nach fünf Sekunden. Ein Schritt kommt schon vorher zurück, ohne dass etwas ausgeführt wird.
    Start-Sleep -Milliseconds 500
    $t = [Diagnostics.Stopwatch]::StartNew()
    $r = Rufe 'druecken' (Ziel 'Zaehlen' 'Button' @{ wartezeit = 1 })
    $ms = $t.ElapsedMilliseconds
    Pruefe 'ein Schritt in einem Programm, das gerade nicht antwortet, wird nach zwei Sekunden gemeldet' ($r.Fehler -and $r.Text -match '\[(Art|Kind): programm_haengt' -and $ms -lt 3500) ('nach ' + $ms + ' ms; ' + $r.Text)
    Start-Sleep -Milliseconds ([int][Math]::Max(0, 5700 - $ms))
    $t = [Diagnostics.Stopwatch]::StartNew()
    $r = Rufe 'lesen' @{ fenster = $script:H }
    $ms = $t.ElapsedMilliseconds
    Pruefe 'ein Programm, das nicht reagiert, wird sofort gemeldet' ($r.Fehler -and $r.Text -match '\[(Art|Kind): programm_haengt' -and $ms -lt 1500) ('nach ' + $ms + ' ms; ' + $r.Text)
    $r = Rufe 'druecken' (Ziel 'Zaehlen' 'Button' @{ wartezeit = 1 })
    Pruefe 'in einem hängenden Programm wird nichts ausgeführt' ($r.Fehler -and $r.Text -match '\[(Art|Kind): programm_haengt') $r.Text
}

# Die Regel fürs Vollbild: Beim Nutzer wird nur nachgesehen. Gefragt wird jedes Werkzeug, das Geisterhand anbietet, mit jeder seiner Aktionen.
# Kommt ein neues dazu, das hier nicht steht, muss es gesperrt sein. Ein eigener Anschluss glaubt dafür, der Nutzer sei im Vollbild.
# Fenster und Programme in den Aufträgen gibt es nicht, und mit GEISTERHAND_PROBE startet nichts: Auch wenn die Regel versagt, geht beim Nutzer nichts auf.
function PruefeVollbildregel {
    $nachsehen = 'fenster', 'lesen', 'text', 'tabelle', 'bild', 'warten', 'downloads'
    $auf = 'Aufgeschoben \(Vollbild-Schutz\)|^Postponed'
    $keins = 'GH gibt es nicht 4711'
    $werte = @{ fenster = $keins; name = 'x'; text = 'x'; taste = 'a'; waehlen = 'x > y'; richtung = 'runter'; pfad = 'C:\GH gibt es nicht\gh.exe'; titel = $keins; sekunden = 1; aktion = 'liste'; x = 1; y = 1 }
    $alt = $script:mcp, $script:lese, $script:antworten, $script:zu, $script:haengt
    $script:umgebung = @{ GEISTERHAND_VOLLBILD_TEST = '1'; GEISTERHAND_PROBE = '1' }
    try {
        StarteMcp
        if ((Warte (Auftrag 'initialize' @{ protocolVersion = '2025-06-18'; capabilities = @{}; clientInfo = @{ name = 'testreihe'; version = '1' } }) 20000) -eq $null) { throw 'initialize: keine Antwort.' }
        Sende @{ jsonrpc = '2.0'; method = 'notifications/initialized' }
        foreach ($w in $script:werkzeuge) {
            if ('folge', 'schirm' -contains $w.name) { continue }
            $gibt = @($w.inputSchema.properties.PSObject.Properties | ForEach-Object { $_.Name })
            $a = @{}
            foreach ($k in $werte.Keys) { if ($gibt -contains $k) { $a[$k] = $werte[$k] } }
            $aktionen = @($null)
            if ($gibt -contains 'aktion' -and $w.inputSchema.properties.aktion.enum) { $aktionen = @($w.inputSchema.properties.aktion.enum) }
            $falsch = @()
            foreach ($aktion in $aktionen) {
                if ($aktion -ne $null) { $a['aktion'] = $aktion }
                $r = Rufe $w.name $a
                $zu = [bool]($r.Fehler -and $r.Text -match $auf)
                if ($zu -eq ($nachsehen -contains $w.name)) { $falsch += ($aktion + ' -> ' + (Kurz $r.Text)) }
            }
            if ($nachsehen -contains $w.name) { Pruefe ('im Vollbild erlaubt: ' + $w.name) ($falsch.Count -eq 0) ($falsch -join ' // ') }
            else { Pruefe ('im Vollbild gesperrt: ' + $w.name + $(if ($aktionen.Count -gt 1) { ', alle ' + $aktionen.Count + ' Aktionen' })) ($falsch.Count -eq 0) ($falsch -join ' // ') }
        }
        $r = Rufe 'starten' @{ pfad = $werte.pfad; vorn = $true }
        Pruefe 'im Vollbild gesperrt: starten mit vorn' ($r.Fehler -and $r.Text -match $auf) $r.Text
        $r = Rufe 'folge' @{ schritte = @(@{ werkzeug = 'fenster'; filter = $keins }, @{ werkzeug = 'starten'; pfad = $werte.pfad }) }
        Pruefe 'im Vollbild gilt die Regel für jeden Schritt einer Folge' ($r.Fehler -and $r.Text -match '(?s)^1\. fenster: .*2\. starten: .*Aufgeschoben') $r.Text
        $r = Rufe 'schirm' @{ aktion = 'anmelden'; url = 'https://example.com' }
        Pruefe 'im Vollbild gesperrt: schirm anmelden' ($r.Fehler -and $r.Text -match $auf) $r.Text
        $r = Rufe 'fenster' @{ filter = $keins }
        Pruefe 'fenster nennt die Regel' ($r.Text -match 'nur nachgesehen') $r.Text
        # Auf dem versteckten Bildschirm geht nur der eigene Edge: Andere Programme können Windows etwas öffnen lassen, und das ginge beim Nutzer auf.
        # (aufraeumen wird nicht gerufen: Es schlösse die Testfenster.)
        $r = Rufe 'schirm' @{ aktion = 'start'; pfad = 'cmd.exe' }
        Pruefe 'im Vollbild gesperrt: ein Programm auf dem versteckten Bildschirm starten' ($r.Fehler -and $r.Text -match $auf) $r.Text
        $falsch = @()
        foreach ($a in @('druecken', (Ziel 'Zaehlen' 'Button' $null)), @('klick', (Ziel 'Zaehlen' 'Button' $null)), @('schreiben', (Ziel 'Textfeld' 'Edit' @{ text = 'x' })), @('tasten', @{ fenster = $script:H; taste = 'f2' }),
                       @('menue', @{ fenster = $script:H; waehlen = 'Datei > Neu' }), @('rollen', @{ fenster = $script:H; richtung = 'runter' }), @('fensteraktion', @{ fenster = $script:H; aktion = 'vorn' })) {
            $r = Rufe $a[0] $a[1]
            if (-not ($r.Fehler -and $r.Text -match $auf)) { $falsch += ($a[0] + ' -> ' + (Kurz $r.Text)) }
        }
        Pruefe 'im Vollbild gesperrt: fremdes Programm auf dem versteckten Bildschirm bedienen' ($falsch.Count -eq 0) ($falsch -join ' // ')
        $r = Rufe 'lesen' @{ fenster = $script:H }
        Pruefe 'im Vollbild erlaubt: fremdes Programm auf dem versteckten Bildschirm lesen' (-not $r.Fehler) $r.Text
    }
    finally {
        BeendeMcp
        $script:umgebung = @{}
    }
    # Die Webseite. Ohne GEISTERHAND_PROBE, sonst ginge Edge nicht auf. Er liegt auf dem versteckten Bildschirm.
    $script:umgebung = @{ GEISTERHAND_VOLLBILD_TEST = '1' }
    try {
        StarteMcp
        if ((Warte (Auftrag 'initialize' @{ protocolVersion = '2025-06-18'; capabilities = @{}; clientInfo = @{ name = 'testreihe'; version = '1' } }) 20000) -eq $null) { throw 'initialize: keine Antwort.' }
        Sende @{ jsonrpc = '2.0'; method = 'notifications/initialized' }
        $r = Rufe 'schirm' @{ aktion = 'edge'; url = ([Uri](Join-Path $PSScriptRoot 'verweise.html')).AbsoluteUri } 35
        $w = Handle 'GH Verweise' 12
        Pruefe 'im Vollbild erlaubt: Webseite auf dem versteckten Bildschirm öffnen' ($w -ne '') $r.Text
        if ($w -eq '') { return }
        [void](Rufe 'warten' @{ fenster = $w; suche = 'Betreff'; sekunden = 15 } 20)
        $r = Rufe 'druecken' @{ fenster = $w; name = 'Zähle hoch'; typ = 'Button'; erwarte = 'Gezählt: 1' }
        Pruefe 'im Vollbild erlaubt: Knopf einer Webseite' (-not $r.Fehler) $r.Text
        $r = Rufe 'druecken' @{ fenster = $w; name = 'Verweis im Web'; typ = 'Hyperlink'; erwarte = 'Ziel: erreicht' }
        Pruefe 'im Vollbild erlaubt: Link, der im Web bleibt' (-not $r.Fehler) $r.Text
        $r = Rufe 'schreiben' @{ fenster = $w; name = 'Betreff'; typ = 'Edit'; text = 'Antwort: ja' }
        Pruefe 'im Vollbild erlaubt: Feld einer Webseite' (-not $r.Fehler) $r.Text
        $r = Rufe 'tasten' @{ fenster = $w; name = 'Betreff'; typ = 'Edit'; taste = 'enter' }
        Pruefe 'im Vollbild erlaubt: enter in einem Feld der Seite' (-not $r.Fehler) $r.Text
        $fremd = @{ fenster = $w; name = 'Fremder Verweis'; typ = 'Hyperlink' }
        $r = Rufe 'druecken' $fremd
        Pruefe 'im Vollbild gesperrt: Link aus dem Browser hinaus, gedrückt' ($r.Fehler -and $r.Text -match $auf) $r.Text
        $r = Rufe 'klick' $fremd
        Pruefe 'im Vollbild gesperrt: Link aus dem Browser hinaus, angeklickt' ($r.Fehler -and $r.Text -match $auf) $r.Text
        # Über die Tastatur: Vom Feld führt umschalt+tab erst zum einen, dann zum fremden Link.
        $r = Rufe 'tasten' @{ fenster = $w; name = 'Betreff'; typ = 'Edit'; taste = 'umschalt+tab umschalt+tab enter' }
        Pruefe 'im Vollbild gesperrt: Link aus dem Browser hinaus, mit enter' ($r.Fehler -and $r.Text -match $auf -and $r.Text -match 'gh-gibt-es-nicht') $r.Text
        # Was zu Edge selbst gehört: Hinter solchen Knöpfen stecken „App öffnen?“ und „Ordner öffnen“.
        $r = Rufe 'lesen' @{ fenster = $w; typ = 'Button'; alles = $true }
        $m = [regex]::Match($r.Text, '(?m)^\s*\[?(\d+)\]?[^\n]*Button "(Einstellungen und mehr|Settings and more|Aktualisieren|Refresh)')
        if ($m.Success) { $r = Rufe 'druecken' @{ nr = [int]$m.Groups[1].Value } }
        Pruefe 'im Vollbild gesperrt: Knopf, der zu Edge selbst gehört' ($m.Success -and $r.Fehler -and $r.Text -match $auf) $r.Text
        [void](Rufe 'fensteraktion' @{ fenster = $w; aktion = 'schliessen' })
        $script:umgebung = @{}
    }
    finally {
        BeendeMcp
        $script:umgebung = @{}
        $script:mcp, $script:lese, $script:antworten, $script:zu, $script:haengt = $alt
    }
}

# ---------------------------------------------------------------- Ablauf

try {
    if ($ergebnis -ne '') { $datei = New-Object IO.StreamWriter($ergebnis, $false, (New-Object Text.UTF8Encoding($true))); $datei.AutoFlush = $true }
    if ($exe -eq '' -or -not (Test-Path -LiteralPath $exe)) { throw ('Die Angabe -exe fehlt oder stimmt nicht: ' + $exe) }
    $exe = (Resolve-Path -LiteralPath $exe).ProviderPath
    StarteMcp
    $v = PruefeGrundlagen
    StarteTestfenster $v
    # Jede Gruppe für sich: Stolpert eine, laufen die anderen trotzdem. Hängt Geisterhand, ist Schluss.
    foreach ($gruppe in 'PruefeVollbildregel', 'PruefeFestigkeit', 'PruefeElemente', 'PruefePasswort', 'PruefeMenues', 'PruefeTabelle', 'PruefeAenderungen', 'PruefeErwartung', 'PruefeLeerlauf',
                        'PruefeRollenTasten', 'PruefeSchutz', 'PruefeDanach', 'PruefeNummern', 'PruefeSeite', 'PruefeTabellenseite', 'PruefeProtokoll',
                        'StarteZweites', 'PruefeRueckfrage', 'PruefeTexterkennung', 'PruefeAlteTeile', 'PruefeObenauf', 'PruefeTraege', 'PruefeBeschaeftigt', 'PruefeDialoge', 'PruefeEinfuegen', 'PruefeZiehen', 'PruefeTeilantwort') {
        if ($nur -ne '' -and $gruppe -ne 'StarteZweites' -and ($nur -split ',') -notcontains $gruppe) { continue }
        try { & $gruppe } catch { Pruefe $gruppe $false $_.Exception.Message; if ($haengt -or $zu -or $_.Exception.Message -match 'angehalten') { throw 'Reihe vorzeitig beendet.' } }
    }
    if ($nur -eq '') {
        PruefeAbbruch 'normal' @{ titel = 'GH gibt es nicht 4711'; sekunden = 60 }
        PruefeAbbruch 'versteckter Bildschirm' @{ fenster = $H; suche = 'GH gibt es nicht 4711'; sekunden = 60 }
        $t = [Diagnostics.Stopwatch]::StartNew()
        while ($t.ElapsedMilliseconds -lt 1000) { Lies 100 }
        $doch = @($abgebrochen | Where-Object { $antworten.ContainsKey([string]$_) })
        Pruefe 'keine Antwort auf abgebrochene Aufträge' ($doch.Count -eq 0) ('Antwort kam auf: ' + ($doch -join ', '))
    }
    if ($nur -eq '' -or ($nur -split ',') -contains 'PruefeHaenger') { try { PruefeHaenger } catch { Pruefe 'PruefeHaenger' $false $_.Exception.Message } }
}
catch { Pruefe 'Ablauf' $false $_.Exception.Message }
finally {
    try {
        if ($gestartet) {
            $fristMs = $uhr.ElapsedMilliseconds + 14000
            # Hängt der bisherige Anschluss, räumt ein frischer auf.
            if ($haengt -or $zu -or $mcp -eq $null) { BeendeMcp; StarteMcp }
            [void](Rufe 'schirm' @{ aktion = 'aufraeumen' } 10)
            $r = Rufe 'schirm' @{ aktion = 'fenster' } 4
            Pruefe 'aufgeräumt' ((-not $r.Fehler) -and $r.Text -notmatch '(?m)^0x') $r.Text
            # aufraeumen beendet den Arbeitsprozess nur, wenn noch ein Fenster da war. Bliebe er liegen, wäre die exe gesperrt.
            if ($v -and $r.Text -notmatch '(?m)^0x') { BeendeLeerenDienst $v }
        }
    }
    catch { Pruefe 'aufgeräumt' $false $_.Exception.Message }
    $sauber = $false
    if ($mcp -ne $null) { try { $mcp.StandardInput.Close(); $sauber = $mcp.WaitForExit(5000) } catch { } }
    Pruefe 'geisterhand.exe beendet sich, wenn die Verbindung endet' $sauber ''
    BeendeMcp
    $s = [int]$uhr.Elapsed.TotalSeconds
    try { [IO.File]::Delete($antwortDatei) } catch { }
    Pruefe ('Reihe unter 620 s (' + $s + ' s)') ($s -lt 620) ''
    if ($nur -ne '') { Schreib ('Nur ein Teil der Reihe: ' + $nur) }
    Schreib ('fertig: ' + $anzahlOk + ' ok, ' + $anzahlFehler + ' Fehler')
    if ($datei -ne $null) { $datei.Dispose() }
}
exit $anzahlFehler
