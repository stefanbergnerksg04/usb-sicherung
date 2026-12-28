# Automatischer Test der Sicherung mit Testordnern und einem Test-Laufwerk (subst) statt der echten USB-Platte.
# Arbeitet nur im eigenen Testordner unter %TEMP%\usb-sicherung-test und nutzt eigene Test-Einstellungen,
# die echten Einstellungen der App bleiben unberührt.
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot '..\ausgabe\USB-Sicherung.exe' | Resolve-Path
$test = Join-Path $env:TEMP 'usb-sicherung-test'
$konfig = Join-Path $test 'konfig'
$quelle1 = Join-Path $test 'quellen\Dokumente'
$quelle2 = Join-Path $test 'quellen\Bilder Ä'
$zielOrdner = Join-Path $test 'ziel-platte'
$script:fehler = 0

function Pruefe($bedingung, $text) {
    if ($bedingung) { Write-Host "  OK      $text" -ForegroundColor Green }
    else { Write-Host "  FEHLER  $text" -ForegroundColor Red; $script:fehler++ }
}
function Sichern {
    $p = Start-Process $exe -ArgumentList '/sichern', '/konfig', "`"$konfig`"" -Wait -PassThru
    return $p.ExitCode
}
function FreierBuchstabe {
    $belegt = (Get-PSDrive -PSProvider FileSystem).Name
    foreach ($b in 'Z','Y','X','W','V','U','T') { if ($belegt -notcontains $b) { return $b } }
    throw 'Kein freier Laufwerksbuchstabe.'
}
function Einstellungen([string[]]$ordner) {
    $xml = '<?xml version="1.0"?><Einstellungen xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema"><Quellordner>'
    foreach ($o in $ordner) { $xml += '<string>' + [Security.SecurityElement]::Escape($o) + '</string>' }
    $xml += '</Quellordner><ArchivTage>30</ArchivTage></Einstellungen>'
    New-Item -ItemType Directory -Force $konfig | Out-Null
    [IO.File]::WriteAllText((Join-Path $konfig 'einstellungen.xml'), $xml)
}

# ---------- Vorbereitung
if (Test-Path $test) { cmd /c rmdir /s /q "`"$test`"" }
New-Item -ItemType Directory -Force $quelle1, $quelle2, $zielOrdner, "$quelle1\Unterordner\Tiefer", "$quelle1\Alt" | Out-Null
Set-Content "$quelle1\brief.txt" 'Version 1' -Encoding UTF8
Set-Content "$quelle1\Übung für Größe.txt" 'Umlaute' -Encoding UTF8
Set-Content "$quelle1\Unterordner\Tiefer\liste.csv" 'a;b;c' -Encoding UTF8
Set-Content "$quelle1\Alt\weg.txt" 'wird gelöscht' -Encoding UTF8
Set-Content "$quelle1\schreibgeschuetzt.txt" 'nur lesen' -Encoding UTF8
Set-ItemProperty "$quelle1\schreibgeschuetzt.txt" -Name IsReadOnly -Value $true
Set-Content "$quelle1\versteckt.txt" 'versteckt' -Encoding UTF8
(Get-Item "$quelle1\versteckt.txt").Attributes = 'Hidden'
[IO.File]::WriteAllBytes("$quelle2\foto.jpg", (New-Object byte[] (3MB)))
cmd /c mklink /J "`"$quelle1\Schleife`"" "`"$quelle1`"" | Out-Null   # Abzweigung, darf nicht verfolgt werden

$lw = FreierBuchstabe
subst "${lw}:" "$zielOrdner"
Write-Host "Test-Laufwerk ${lw}: -> $zielOrdner"
$basis = "${lw}:\USB-Sicherung\$env:COMPUTERNAME"
$q1 = "$basis\Aktuell\" + ($quelle1.Substring(0,1) + $quelle1.Substring(2))
try {
    Einstellungen @($quelle1, $quelle2)

    Write-Host "`n1) Platte einrichten"
    $p = Start-Process $exe -ArgumentList '/einrichten', "${lw}:", '/konfig', "`"$konfig`"" -Wait -PassThru
    Pruefe ($p.ExitCode -eq 0) 'Einrichten meldet Erfolg'
    Pruefe (Test-Path "${lw}:\USB-Sicherung\ziel.kennung") 'Kennungsdatei liegt auf der Platte'
    Pruefe ((Get-Content "$konfig\einstellungen.xml" -Raw) -match '<ZielKennung>[0-9a-f-]{36}</ZielKennung>') 'Kennung in den Einstellungen gespeichert'

    Write-Host "`n2) Erste Sicherung"
    Pruefe ((Sichern) -eq 0) 'Sicherung erfolgreich (Rückgabewert 0)'
    Pruefe ((Get-Content "$q1\brief.txt") -eq 'Version 1') 'brief.txt gesichert'
    Pruefe (Test-Path "$q1\Übung für Größe.txt") 'Datei mit Umlauten gesichert'
    Pruefe (Test-Path "$q1\Unterordner\Tiefer\liste.csv") 'Unterordner gesichert'
    Pruefe (Test-Path "$q1\schreibgeschuetzt.txt") 'Schreibgeschützte Datei gesichert'
    Pruefe (Test-Path -LiteralPath "$q1\versteckt.txt") 'Versteckte Datei gesichert'
    Pruefe (-not (Test-Path "$q1\Schleife")) 'Abzweigung (Schleife) nicht verfolgt'
    $q2 = "$basis\Aktuell\" + ($quelle2.Substring(0,1) + $quelle2.Substring(2))
    Pruefe ((Get-Item "$q2\foto.jpg").Length -eq 3MB) 'Ordner mit Umlaut und Leerzeichen, 3-MB-Datei vollständig'
    Pruefe (Test-Path "$basis\protokoll.txt") 'Protokoll auf der Platte angelegt'

    Write-Host "`n3) Zweite Sicherung ohne Änderungen"
    Pruefe ((Sichern) -eq 0) 'Sicherung erfolgreich'
    $letzte = (Get-Content "$konfig\protokoll.txt" | Select-String 'Sicherung beendet' | Select-Object -Last 1).Line
    Pruefe ($letzte -match ' 0 kopiert') "Nichts erneut kopiert ($($letzte -replace '^.*beendet: ',''))"

    Write-Host "`n4) Ändern, Löschen, Neu"
    Start-Sleep -Seconds 3
    Set-Content "$quelle1\brief.txt" 'Version 2' -Encoding UTF8
    Remove-Item "$quelle1\Alt" -Recurse
    Remove-Item "$quelle1\Übung für Größe.txt"
    Set-Content "$quelle1\neu.txt" 'neu' -Encoding UTF8
    New-Item -ItemType Directory "$basis\Archiv\2020-01-01_000000" -Force | Out-Null   # uraltes Archiv
    Set-Content "$basis\Archiv\2020-01-01_000000\alt.txt" 'alt'
    Pruefe ((Sichern) -eq 0) 'Sicherung erfolgreich'
    Pruefe ((Get-Content "$q1\brief.txt") -eq 'Version 2') 'Neue Fassung von brief.txt in "Aktuell"'
    Pruefe (Test-Path "$q1\neu.txt") 'Neue Datei gesichert'
    Pruefe (-not (Test-Path "$q1\Alt")) 'Gelöschter Ordner nicht mehr in "Aktuell"'
    Pruefe (-not (Test-Path "$q1\Übung für Größe.txt")) 'Gelöschte Datei nicht mehr in "Aktuell"'
    $archiv = Get-ChildItem "$basis\Archiv" -Directory | Where-Object Name -ne '2020-01-01_000000' | Select-Object -Last 1
    $a1 = Join-Path $archiv.FullName ($quelle1.Substring(0,1) + $quelle1.Substring(2))
    Pruefe ((Get-Content "$a1\brief.txt") -eq 'Version 1') 'Alte Fassung von brief.txt im Archiv'
    Pruefe (Test-Path "$a1\Alt\weg.txt") 'Gelöschter Ordner im Archiv'
    Pruefe (Test-Path "$a1\Übung für Größe.txt") 'Gelöschte Datei im Archiv'
    Pruefe (-not (Test-Path "$basis\Archiv\2020-01-01_000000")) 'Archiv älter als 30 Tage entfernt'
    Pruefe (-not (Get-ChildItem $basis -Recurse -Filter '*.usbsicherung-tmp')) 'Keine halben Hilfsdateien liegen geblieben'

    Write-Host "`n5) Quellordner fehlt"
    Einstellungen @($quelle1, $quelle2, (Join-Path $test 'gibt-es-nicht'))
    # Kennung wieder eintragen
    $p = Start-Process $exe -ArgumentList '/einrichten', "${lw}:", '/konfig', "`"$konfig`"" -Wait -PassThru
    Pruefe ((Sichern) -eq 1) 'Meldet Fehler (Rückgabewert 1)'
    Pruefe ((Get-Content "$konfig\protokoll.txt" -Raw) -match 'Quellordner nicht gefunden') 'Fehlender Ordner steht im Protokoll'
    Pruefe ((Get-Content "$q1\brief.txt") -eq 'Version 2') 'Übrige Ordner trotzdem gesichert'

    Write-Host "`n6) Platte fehlt"
    Einstellungen @($quelle1, $quelle2)
    $p = Start-Process $exe -ArgumentList '/einrichten', "${lw}:", '/konfig', "`"$konfig`"" -Wait -PassThru
    subst "${lw}:" /d
    Pruefe ((Sichern) -eq 2) 'Meldet "Platte fehlt" (Rückgabewert 2)'
    Pruefe ((Get-Content "$konfig\protokoll.txt" -Raw) -match 'nicht gefunden – Sicherung ausgelassen') 'Steht im Protokoll'

    Write-Host "`n7) Platte kommt mit anderem Laufwerksbuchstaben wieder"
    $lw2 = FreierBuchstabe
    if ($lw2 -eq $lw) { $belegtVon = $lw; subst "${lw}:" "$env:TEMP"; $lw2 = FreierBuchstabe; subst "${belegtVon}:" /d }
    subst "${lw2}:" "$zielOrdner"
    Set-Content "$quelle1\brief.txt" 'Version 3' -Encoding UTF8
    Pruefe ((Sichern) -eq 0) "Platte unter ${lw2}: erkannt und gesichert"
    Pruefe ((Get-Content "${lw2}:\USB-Sicherung\$env:COMPUTERNAME\Aktuell\$($quelle1.Substring(0,1) + $quelle1.Substring(2))\brief.txt") -eq 'Version 3') 'Neuer Stand auf der Platte'
    subst "${lw2}:" /d
}
finally {
    foreach ($b in 'Z','Y','X','W','V','U','T') {
        $s = subst | Where-Object { $_ -like "${b}:\*usb-sicherung-test*" }
        if ($s) { subst "${b}:" /d }
    }
    Set-ItemProperty "$quelle1\schreibgeschuetzt.txt" -Name IsReadOnly -Value $false -ErrorAction SilentlyContinue
}

Write-Host ""
if ($script:fehler -eq 0) { Write-Host "Alle Prüfungen bestanden." -ForegroundColor Green; exit 0 }
else { Write-Host "$($script:fehler) Prüfung(en) fehlgeschlagen. Protokoll: $konfig\protokoll.txt" -ForegroundColor Red; exit 1 }
