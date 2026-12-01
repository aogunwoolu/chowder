# Draws Chowder's icons (a bowl) and writes them to src/Chowder/Assets as .ico files.
# Run from anywhere: pwsh tools/make-icons.ps1

Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot '..\src\Chowder\Assets'
New-Item -ItemType Directory -Force $out | Out-Null

function New-BowlBitmap {
    param([int]$Size, [System.Drawing.Color]$Bowl, [System.Drawing.Color]$Rim, [bool]$Outline, [System.Drawing.Color]$Steam)

    $bmp = New-Object System.Drawing.Bitmap $Size, $Size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = [double]$Size
    $stroke = [Math]::Max(1.5, $s * 0.085)
    $rimY = $s * 0.47

    # Bowl: the bottom half of an ellipse hanging from the rim.
    $bowlRect = New-Object System.Drawing.RectangleF ([float]($s * 0.17)), ([float]($rimY - $s * 0.33)), ([float]($s * 0.66)), ([float]($s * 0.66))
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($bowlRect, 0, 180)
    $path.CloseFigure()
    if ($Outline) {
        $pen = New-Object System.Drawing.Pen $Bowl, ([float]$stroke)
        $pen.LineJoin = 'Round'
        $g.DrawPath($pen, $path)
    } else {
        $g.FillPath((New-Object System.Drawing.SolidBrush $Bowl), $path)
    }

    # Rim, a little wider than the bowl.
    $rimPen = New-Object System.Drawing.Pen $Rim, ([float]$stroke)
    $rimPen.StartCap = 'Round'; $rimPen.EndCap = 'Round'
    $g.DrawLine($rimPen, [float]($s * 0.1), [float]$rimY, [float]($s * 0.9), [float]$rimY)

    # Steam, only where there's room for it to read.
    if ($Size -ge 32 -and $Steam.A -gt 0) {
        $steamPen = New-Object System.Drawing.Pen $Steam, ([float]($stroke * 0.8))
        $steamPen.StartCap = 'Round'; $steamPen.EndCap = 'Round'
        foreach ($x in 0.4, 0.6) {
            $cx = $s * $x
            $g.DrawBezier($steamPen,
                [float]$cx, [float]($s * 0.36),
                [float]($cx - $s * 0.06), [float]($s * 0.28),
                [float]($cx + $s * 0.06), [float]($s * 0.22),
                [float]$cx, [float]($s * 0.12))
        }
    }

    $g.Dispose()
    return $bmp
}

function Write-Ico {
    param([string]$Path, [System.Drawing.Bitmap[]]$Images)
    $pngs = foreach ($img in $Images) {
        $ms = New-Object System.IO.MemoryStream
        $img.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        , $ms.ToArray()
    }
    $fs = [System.IO.File]::Create($Path)
    $w = New-Object System.IO.BinaryWriter $fs
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$Images.Count)
    $offset = 6 + 16 * $Images.Count
    for ($i = 0; $i -lt $Images.Count; $i++) {
        $dim = $Images[$i].Width
        $w.Write([byte]($(if ($dim -ge 256) { 0 } else { $dim })))
        $w.Write([byte]($(if ($dim -ge 256) { 0 } else { $dim })))
        $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([uint16]1); $w.Write([uint16]32)
        $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
        $offset += $pngs[$i].Length
    }
    foreach ($p in $pngs) { $w.Write([byte[]]$p) }
    $w.Close()
}

$none = [System.Drawing.Color]::FromArgb(0, 0, 0, 0)
$traySizes = 16, 20, 24, 32, 40, 48

foreach ($variant in @(
    @{ Name = 'white'; Color = [System.Drawing.Color]::FromArgb(255, 255, 255, 255) },
    @{ Name = 'black'; Color = [System.Drawing.Color]::FromArgb(255, 26, 26, 26) })) {
    foreach ($state in 'on', 'off') {
        $imgs = foreach ($sz in $traySizes) { New-BowlBitmap -Size $sz -Bowl $variant.Color -Rim $variant.Color -Outline ($state -eq 'off') -Steam $none }
        Write-Ico -Path (Join-Path $out "tray-$($variant.Name)-$state.ico") -Images $imgs
    }
}

# App icon: a warm bowl with a darker rim and a little steam.
$bowl  = [System.Drawing.Color]::FromArgb(255, 233, 196, 140)
$rim   = [System.Drawing.Color]::FromArgb(255, 176, 120, 60)
$steam = [System.Drawing.Color]::FromArgb(255, 150, 150, 150)
$imgs = foreach ($sz in 16, 24, 32, 48, 64, 128, 256) { New-BowlBitmap -Size $sz -Bowl $bowl -Rim $rim -Outline $false -Steam $steam }
Write-Ico -Path (Join-Path $out 'chowder.ico') -Images $imgs

# A PNG preview for the README.
(New-BowlBitmap -Size 256 -Bowl $bowl -Rim $rim -Outline $false -Steam $steam).Save((Join-Path $PSScriptRoot '..\docs\icon.png'))

Get-ChildItem $out | Select-Object Name, Length
