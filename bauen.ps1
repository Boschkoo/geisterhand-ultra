# Baut Geisterhand aus src, prüft die neue exe mit der Testreihe und legt alles in bau\<Version> ab.
#
#   .\bauen.ps1               bauen und prüfen (rund sechs Minuten)
#   .\bauen.ps1 -OhneTests    bauen und nur das Schwärzen prüfen (geht ohne Bildschirm, auch auf einem Bau-Server)
#   .\bauen.ps1 -Paket        zusätzlich die Dateien für eine Veröffentlichung: exe mit .NET darin, .mcpb für Claude Desktop, SHA256.txt, release-text.md
#
# Die Version steht in src\Geisterhand.csproj und muss zu src\Program.cs und mcpb\manifest.json passen.
# Die Prüfungen laufen auf dem versteckten Bildschirm. Er muss dafür leer sein. Rückgabewert: 0 = alles gut, 1 = abgebrochen.
param([switch]$OhneTests, [switch]$Paket)
$ErrorActionPreference = 'Stop'
$dotnet = (Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Path
if (-not $dotnet) { $dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe' }
$shell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$projekt = Join-Path $PSScriptRoot 'src\Geisterhand.csproj'

# Führt ein Programm aus und gibt nur den Rückgabewert zurück. Fehlerausgaben allein brechen nicht ab.
function Starte([string]$programm, [string[]]$angaben, [string]$protokoll) {
    $ErrorActionPreference = 'Continue'
    & $programm @angaben *> $protokoll
    return $LASTEXITCODE
}

function Baue([string]$ziel, [string[]]$zusatz, [string]$protokoll) {
    $exe = Join-Path $ziel 'geisterhand.exe'
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force }      # damit nie eine alte exe geprüft oder verpackt wird
    $angaben = @('publish', $projekt, '-c', 'Release', '-r', 'win-x64', '-p:PublishSingleFile=true', '-p:DebugType=none', '-nologo', '-o', $ziel) + $zusatz
    $code = Starte $dotnet $angaben $protokoll
    if ($code -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
        Get-Content -LiteralPath $protokoll | Where-Object { $_ -match 'error' } | Select-Object -Unique -First 10
        throw "Der Bau ist fehlgeschlagen. Protokoll: $protokoll"
    }
    return $exe
}

try {
    if (-not (Test-Path -LiteralPath $dotnet)) { throw 'Das .NET SDK fehlt: https://dotnet.microsoft.com/download' }
    $version = [regex]::Match([IO.File]::ReadAllText($projekt), '<Version>(\d+\.\d+\.\d+)</Version>').Groups[1].Value
    $imCode = [regex]::Match([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'src\Program.cs')), 'const string Version = "([^"]+)"').Groups[1].Value
    $imPaket = [regex]::Match([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'mcpb\manifest.json')), '"version":\s*"([^"]+)"').Groups[1].Value
    if (-not $version) { throw 'In src\Geisterhand.csproj steht keine Version der Form 1.2.3.' }
    if ($version -ne $imCode -or $version -ne $imPaket) { throw "Die Versionen passen nicht zusammen: Geisterhand.csproj $version, Program.cs $imCode, manifest.json $imPaket." }

    $ordner = Join-Path $PSScriptRoot "bau\$version"
    New-Item -ItemType Directory -Force $ordner | Out-Null
    "baue $version"
    $exe = Baue $ordner @('--self-contained', 'false') (Join-Path $ordner 'bau.txt')

    # Das Schwärzen wird für sich geprüft (tests\schwarz). Das dauert Sekunden und braucht kein Fenster.
    $code = Starte $dotnet @('run', '--project', (Join-Path $PSScriptRoot 'tests\schwarz\Schwarztest.csproj'), '-c', 'Release', '--nologo') (Join-Path $ordner 'schwarz.txt')
    if ($code -ne 0) {
        Get-Content -LiteralPath (Join-Path $ordner 'schwarz.txt') | Select-Object -First 30
        throw "Die Prüfung des Schwärzens ist fehlgeschlagen ($code Fehler). Ergebnis: $(Join-Path $ordner 'schwarz.txt')"
    }
    'Schwärzen geprüft: in Ordnung'

    if (-not $OhneTests) {
        'prüfe mit tests\reihe.ps1 (rund sieben Minuten)'
        $ergebnis = Join-Path $ordner 'reihe.txt'
        if (Test-Path -LiteralPath $ergebnis) { Remove-Item -LiteralPath $ergebnis -Force }
        $code = Starte $shell @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'tests\reihe.ps1'), '-exe', $exe, '-version', $version, '-ergebnis', $ergebnis) (Join-Path $ordner 'ausgabe.txt')
        $zeilen = @()
        if (Test-Path -LiteralPath $ergebnis) { $zeilen = @(Get-Content -LiteralPath $ergebnis -Encoding UTF8) }
        $zeilen | Where-Object { $_ -match '^(FEHLER|ABBRUCH|fertig)' }
        # Beides muss stimmen: Rückgabewert und Schlusszeile. So gilt auch eine abgestürzte Prüfung als Fehler.
        if ($code -ne 0 -or $zeilen.Count -eq 0 -or $zeilen[-1] -notmatch '^fertig: \d+ ok, 0 Fehler$') { throw "Die Prüfung ist fehlgeschlagen. Ergebnis: $ergebnis" }
    }

    # Ohne diesen Nachweis gibt es keine Veröffentlichung: Kein Schritt holt den Nutzer aus einem Vollbild. Belegt den echten Bildschirm für rund zwei Minuten.
    if ($Paket -and -not $OhneTests) {
        'prüfe mit tests\vollbild.ps1 (rund zwei Minuten auf dem ganzen Bildschirm)'
        $ergebnis = Join-Path $ordner 'vollbild.txt'
        if (Test-Path -LiteralPath $ergebnis) { Remove-Item -LiteralPath $ergebnis -Force }
        $code = Starte $shell @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'tests\vollbild.ps1'), '-exe', $exe, '-ergebnis', $ergebnis, '-stoert') (Join-Path $ordner 'ausgabe-vollbild.txt')
        $zeilen = @()
        if (Test-Path -LiteralPath $ergebnis) { $zeilen = @(Get-Content -LiteralPath $ergebnis -Encoding UTF8) }
        $zeilen | Where-Object { $_ -match '^(FEHLER|ABBRUCH|fertig)' }
        if ($code -ne 0 -or $zeilen.Count -eq 0 -or $zeilen[-1] -notmatch '^fertig: \d+ ok, 0 Fehler$') { throw "Die Prüfung im Vollbild ist fehlgeschlagen oder nicht gelaufen (Spiel oder OBS offen?). Ergebnis: $ergebnis" }
    }

    if ($Paket) {
        'baue die Dateien für die Veröffentlichung'
        $ablage = Join-Path $ordner 'paket'
        New-Item -ItemType Directory -Force $ablage | Out-Null
        $gross = Baue $ablage @('--self-contained', 'true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true') (Join-Path $ordner 'bau-paket.txt')
        # Das Paket für Claude Desktop: Beschreibung, Bild und die exe in einem Zip.
        $inhalt = Join-Path $ordner 'mcpb'
        if (Test-Path -LiteralPath $inhalt) { Remove-Item -LiteralPath $inhalt -Recurse -Force }
        New-Item -ItemType Directory -Force (Join-Path $inhalt 'server') | Out-Null
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'mcpb\manifest.json') -Destination $inhalt
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\icon.png') -Destination $inhalt
        Copy-Item -LiteralPath $gross -Destination (Join-Path $inhalt 'server')
        $mcpb = Join-Path $ablage "geisterhand-$version.mcpb"
        if (Test-Path -LiteralPath $mcpb) { Remove-Item -LiteralPath $mcpb -Force }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::CreateFromDirectory($inhalt, $mcpb, [IO.Compression.CompressionLevel]::Optimal, $false)
        Remove-Item -LiteralPath $inhalt -Recurse -Force
        $summen = foreach ($d in $gross, $mcpb) { (Get-FileHash -LiteralPath $d -Algorithm SHA256).Hash.ToLower() + '  ' + (Split-Path $d -Leaf) }
        [IO.File]::WriteAllLines((Join-Path $ablage 'SHA256.txt'), $summen, (New-Object Text.UTF8Encoding($false)))
        # Der Text für die Veröffentlichung: die Abschnitte dieser Version aus CHANGELOG.md, englisch und deutsch.
        $verlauf = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CHANGELOG.md')) -replace "`r", ''
        $teile = @([regex]::Matches($verlauf, '(?ms)^## ' + [regex]::Escape($version) + '\b[^\n]*\n(.*?)(?=^## |\z)') | ForEach-Object { $_.Groups[1].Value.Trim().TrimEnd('-').Trim() })
        if ($teile.Count -eq 0) { throw "In CHANGELOG.md steht kein Abschnitt für $version." }
        [IO.File]::WriteAllText((Join-Path $ablage 'release-text.md'), (($teile -join "`n`n---`n`n") + "`n"), (New-Object Text.UTF8Encoding($false)))
        "Paket: $ablage"
    }
    "fertig: $exe"
}
catch {
    "ABGEBROCHEN: $($_.Exception.Message)"
    exit 1
}
exit 0
