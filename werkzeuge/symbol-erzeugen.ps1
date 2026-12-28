# Erzeugt src\symbol.ico (Programmsymbol). Nur nötig, wenn das Symbol geändert werden soll.
Add-Type -AssemblyName System.Drawing
$ziel = Join-Path $PSScriptRoot "..\src\symbol.ico"
$groessen = 16, 24, 32, 48, 256
$bilder = @()
foreach ($g in $groessen) {
    $bmp = New-Object System.Drawing.Bitmap $g, $g
    $gr = [System.Drawing.Graphics]::FromImage($bmp)
    $gr.SmoothingMode = 'AntiAlias'
    $gr.Clear([System.Drawing.Color]::Transparent)
    $r = [single]($g * 0.06)
    # Festplatte (abgerundetes Rechteck)
    $pfad = New-Object System.Drawing.Drawing2D.GraphicsPath
    $x = $r; $y = $g * 0.18; $w = $g - 2 * $r; $h = $g * 0.70; $k = $g * 0.18
    $pfad.AddArc($x, $y, $k, $k, 180, 90); $pfad.AddArc($x + $w - $k, $y, $k, $k, 270, 90)
    $pfad.AddArc($x + $w - $k, $y + $h - $k, $k, $k, 0, 90); $pfad.AddArc($x, $y + $h - $k, $k, $k, 90, 90)
    $pfad.CloseFigure()
    $gr.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 25, 95, 170))), $pfad)
    # Pfeil nach unten (weiß)
    $weiss = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $m = $g / 2.0
    $gr.FillRectangle($weiss, [single]($m - $g * 0.09), [single]($g * 0.28), [single]($g * 0.18), [single]($g * 0.26))
    $pts = @(
        (New-Object System.Drawing.PointF ([single]($m - $g * 0.24)), ([single]($g * 0.52))),
        (New-Object System.Drawing.PointF ([single]($m + $g * 0.24)), ([single]($g * 0.52))),
        (New-Object System.Drawing.PointF ([single]$m), ([single]($g * 0.78)))
    )
    $gr.FillPolygon($weiss, $pts)
    $gr.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bilder += , @($g, $ms.ToArray())
    $bmp.Dispose()
}
# ICO-Datei mit PNG-Bildern schreiben
$fs = [System.IO.File]::Create($ziel)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$bilder.Count)
$offset = 6 + 16 * $bilder.Count
foreach ($b in $bilder) {
    $g = $b[0]; $daten = $b[1]
    $bw.Write([byte]($(if ($g -ge 256) { 0 } else { $g })))
    $bw.Write([byte]($(if ($g -ge 256) { 0 } else { $g })))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$daten.Length); $bw.Write([UInt32]$offset)
    $offset += $daten.Length
}
foreach ($b in $bilder) { $bw.Write([byte[]]$b[1]) }
$bw.Close()
Write-Host "Symbol geschrieben: $ziel"
