# Draws Chowder's icons (a scallop shell) and writes them to src/Chowder/Assets as .ico files.
# Run from anywhere: pwsh tools/make-icons.ps1
# The tray and the app icon at 32px and under use a simpler shell; see "Small glyphs" below.

Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot '..\src\Chowder\Assets'
New-Item -ItemType Directory -Force $out, (Join-Path $PSScriptRoot '..\docs') | Out-Null

# Draws the shell into graphics $g inside the square ($x, $y, $s).
# $Dim draws it at reduced opacity (used for the "paused" tray icon).
function Draw-Shell {
    param($g, [double]$x, [double]$y, [double]$s, [System.Drawing.Color]$Color, [bool]$Dim)

    if ($Dim) { $Color = [System.Drawing.Color]::FromArgb(115, $Color.R, $Color.G, $Color.B) }
    $brush = New-Object System.Drawing.SolidBrush $Color

    $cx = $x + $s * 0.5
    $cy = $y + $s * 0.78          # hinge point
    $r  = $s * 0.56               # fan radius
    $lobes = if ($s -ge 24) { 5 } else { 3 }
    $start = 200.0; $end = 340.0  # the fan spans 140 degrees, opening upwards
    $step = ($end - $start) / ($lobes - 1)
    $lobeR = $r * [Math]::Sin(($step / 2) * [Math]::PI / 180) * 0.86

    # Fan body
    $g.FillPie($brush, [float]($cx - $r * 0.9), [float]($cy - $r * 0.9), [float]($r * 1.8), [float]($r * 1.8),
        [float]($start - 4), [float]($end - $start + 8))

    # Scalloped rim: one round lobe per rib
    for ($i = 0; $i -lt $lobes; $i++) {
        $a = ($start + $i * $step) * [Math]::PI / 180
        $lx = $cx + [Math]::Cos($a) * ($r - $lobeR)
        $ly = $cy + [Math]::Sin($a) * ($r - $lobeR)
        $g.FillEllipse($brush, [float]($lx - $lobeR), [float]($ly - $lobeR), [float]($lobeR * 2), [float]($lobeR * 2))
    }

    # Ears at the hinge
    $ew = $r * 0.5; $eh = $r * 0.18
    $g.FillRectangle($brush, [float]($cx - $ew / 2), [float]($cy - $eh * 0.6), [float]$ew, [float]$eh)

    # Grooves between the lobes, cut back to transparent
    $gap = [Math]::Max(0.9, $s * 0.045)
    $old = $g.CompositingMode
    $g.CompositingMode = 'SourceCopy'
    $cut = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(0, 0, 0, 0)), ([float]$gap)
    for ($i = 0; $i -lt $lobes - 1; $i++) {
        $a = ($start + ($i + 0.5) * $step) * [Math]::PI / 180
        $g.DrawLine($cut,
            [float]($cx + [Math]::Cos($a) * $r * 0.3), [float]($cy + [Math]::Sin($a) * $r * 0.3),
            [float]($cx + [Math]::Cos($a) * $r * 1.2), [float]($cy + [Math]::Sin($a) * $r * 1.2))
    }
    # A thin line separating the ears from the fan
    $g.DrawLine($cut, [float]($cx - $ew / 2), [float]($cy - $eh * 0.62), [float]($cx + $ew / 2), [float]($cy - $eh * 0.62))
    $g.CompositingMode = $old
}

function New-Canvas([int]$Size) {
    $bmp = New-Object System.Drawing.Bitmap $Size, $Size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    return $bmp, $g
}

# --- Small glyphs ---------------------------------------------------------------------------------
# The full-size artwork turns to mush below ~32px: hairline cuts blur away and fine detail merges.
# The tray (and the app icon at 32px and under) uses a simpler glyph instead. Each one is a test of a
# point against the shape in pixel units, so cuts stay a whole pixel wide at every size; coverage is
# sampled 6x6 per pixel, so outer edges are still anti-aliased.

function Get-Coverage([int]$n, [scriptblock]$Inside) {
    $a = New-Object 'double[,]' $n, $n
    $ss = 6
    for ($y = 0; $y -lt $n; $y++) { for ($x = 0; $x -lt $n; $x++) {
        $hit = 0
        for ($j = 0; $j -lt $ss; $j++) { for ($i = 0; $i -lt $ss; $i++) {
            if (& $Inside ($x + ($i + 0.5) / $ss) ($y + ($j + 0.5) / $ss) $n) { $hit++ } } }
        $a[$x, $y] = $hit / ($ss * $ss)
    } }
    , $a
}

function Test-InRoundRect($px, $py, $x, $y, $w, $h, $r) {
    if ($px -lt $x -or $py -lt $y -or $px -gt $x + $w -or $py -gt $y + $h) { return $false }
    $cx = [Math]::Min([Math]::Max($px, $x + $r), $x + $w - $r)
    $cy = [Math]::Min([Math]::Max($py, $y + $r), $y + $h - $r)
    return (($px - $cx) * ($px - $cx) + ($py - $cy) * ($py - $cy)) -le $r * $r
}

# Paints a coverage map into $bmp at ($ox, $oy) in $Color; $Dim matches the full-size glyph's dimming.
function Add-Coverage($bmp, $cov, [int]$ox, [int]$oy, [System.Drawing.Color]$Color, [bool]$Dim) {
    $n = $cov.GetLength(0)
    $alpha = if ($Dim) { 115 } else { $Color.A }
    for ($y = 0; $y -lt $n; $y++) { for ($x = 0; $x -lt $n; $x++) {
        $a = [int][Math]::Round($alpha * $cov[$x, $y]); if ($a -le 0) { continue }
        $under = $bmp.GetPixel($ox + $x, $oy + $y)
        if ($under.A -eq 0) { $bmp.SetPixel($ox + $x, $oy + $y, [System.Drawing.Color]::FromArgb($a, $Color.R, $Color.G, $Color.B)); continue }
        # Over an opaque tile: blend.
        $f = $a / 255.0
        $bmp.SetPixel($ox + $x, $oy + $y, [System.Drawing.Color]::FromArgb($under.A,
            [int]($Color.R * $f + $under.R * (1 - $f)), [int]($Color.G * $f + $under.G * (1 - $f)), [int]($Color.B * $f + $under.B * (1 - $f))))
    } }
}

$script:coverageCache = @{}
function Get-SmallCoverage([int]$n) {
    if (-not $script:coverageCache.ContainsKey($n)) { $script:coverageCache[$n] = Get-Coverage $n ${function:Test-SmallGlyph} }
    , $script:coverageCache[$n]
}

# Small glyph: a taller fan with five ribs at every size, grooves a fixed 1px wide, and a scalloped
# rim. With three ribs and blurred grooves the full-size shell reads as a blob at tray size.
function Test-SmallGlyph($x, $y, $n) {
    $cx = $n / 2; $cy = $n * 0.78
    $R = $n * 0.52
    $dx = $x - $cx; $dy = ($y - $cy) / 1.28
    $ang = [Math]::Atan2($dy, $dx) * 180 / [Math]::PI      # up is -90
    $rr = [Math]::Sqrt($dx * $dx + $dy * $dy)
    # Ears at the hinge, with a 1px line between them and the fan
    $ew = $n * 0.44; $eh = [Math]::Max(2, $n * 0.13); $earTop = $cy - $eh * 0.2
    if ($y -ge $earTop -and $y -le $cy + $eh * 0.9 -and [Math]::Abs($dx) -le $ew / 2) { return $true }
    if ($y -ge $earTop - 1 -and $y -lt $earTop -and [Math]::Abs($dx) -le $ew / 2) { return $false }
    if (($ang -lt -165 -or $ang -gt -15) -and $rr -gt $n * 0.12) { return $false }
    $start = -162.0; $end = -18.0; $ribs = 5; $step = ($end - $start) / $ribs
    $k = [Math]::Min([Math]::Max([Math]::Floor(($ang - $start) / $step), 0), $ribs - 1)
    $off = [Math]::Abs($ang - ($start + ($k + 0.5) * $step)) / ($step / 2)   # 0 mid-rib, 1 at a groove
    if ($rr -gt $R * (0.86 + 0.14 * [Math]::Sqrt([Math]::Max(0, 1 - $off * $off)))) { return $false }
    for ($i = 1; $i -lt $ribs; $i++) {
        $ga = ($start + $i * $step) * [Math]::PI / 180
        if ([Math]::Abs(-[Math]::Sin($ga) * $dx + [Math]::Cos($ga) * $dy) -lt 0.55 -and $rr -gt $n * 0.16) { return $false }
    }
    return $true
}

function New-TrayBitmap([int]$Size, [System.Drawing.Color]$Color, [bool]$Dim) {
    $bmp, $g = New-Canvas $Size
    $g.Dispose()
    Add-Coverage $bmp (Get-SmallCoverage $Size) 0 0 $Color $Dim
    return $bmp
}

function New-AppBitmap([int]$Size) {
    $bmp, $g = New-Canvas $Size
    $s = [double]$Size
    $inset = [Math]::Max(0.5, $s * 0.03)
    $rad = $s * 0.23
    $w = $s - 2 * $inset
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc([float]$inset, [float]$inset, [float]$rad, [float]$rad, 180, 90)
    $path.AddArc([float]($inset + $w - $rad), [float]$inset, [float]$rad, [float]$rad, 270, 90)
    $path.AddArc([float]($inset + $w - $rad), [float]($inset + $w - $rad), [float]$rad, [float]$rad, 0, 90)
    $path.AddArc([float]$inset, [float]($inset + $w - $rad), [float]$rad, [float]$rad, 90, 90)
    $path.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 14, 14, 14))), $path)
    # Hairline edge so the tile still reads on a black taskbar
    $g.DrawPath((New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 58, 58, 58)), ([float][Math]::Max(1, $s / 128))), $path)
    # White shell, drawn on its own layer so the grooves show the tile through
    $fg = [System.Drawing.Color]::FromArgb(255, 245, 245, 245)
    if ($Size -le 32) {
        $g.Dispose()
        $n = [int][Math]::Round($s * 0.7); $o = [int][Math]::Floor(($Size - $n) / 2)
        Add-Coverage $bmp (Get-SmallCoverage $n) $o $o $fg $false
        return $bmp
    }
    $glyph, $gg = New-Canvas $Size
    Draw-Shell $gg ($s * 0.17) ($s * 0.14) ($s * 0.66) $fg $false
    $gg.Dispose()
    $g.DrawImage($glyph, 0, 0)
    $g.Dispose(); return $bmp
}

function Write-Ico([string]$Path, [System.Drawing.Bitmap[]]$Images) {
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
        $b = if ($dim -ge 256) { 0 } else { $dim }
        $w.Write([byte]$b); $w.Write([byte]$b); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([uint16]1); $w.Write([uint16]32)
        $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
        $offset += $pngs[$i].Length
    }
    foreach ($p in $pngs) { $w.Write([byte[]]$p) }
    $w.Close()
}

$white = [System.Drawing.Color]::FromArgb(255, 255, 255, 255)
$black = [System.Drawing.Color]::FromArgb(255, 18, 18, 18)

$traySizes = 16, 20, 24, 32, 40, 48
foreach ($variant in @(@{ Name = 'white'; Color = $white }, @{ Name = 'black'; Color = $black })) {
    foreach ($state in 'on', 'off') {
        $imgs = foreach ($sz in $traySizes) { New-TrayBitmap $sz $variant.Color ($state -eq 'off') }
        Write-Ico (Join-Path $out "tray-$($variant.Name)-$state.ico") $imgs
    }
}

$imgs = foreach ($sz in 16, 24, 32, 48, 64, 128, 256) { New-AppBitmap $sz }
Write-Ico (Join-Path $out 'chowder.ico') $imgs
(New-AppBitmap 256).Save((Join-Path $PSScriptRoot '..\docs\icon.png'))
# Logos for the Microsoft Store package (packaging/store/make-msix.ps1 puts them in the package).
$storeAssets = Join-Path $PSScriptRoot '..\packaging\store\Assets'
New-Item -ItemType Directory -Force $storeAssets | Out-Null
$logos = [ordered]@{ 'StoreLogo.png' = 50; 'StoreLogo.scale-200.png' = 100; 'Square150x150Logo.png' = 150; 'Square150x150Logo.scale-200.png' = 300; 'Square44x44Logo.png' = 44; 'Square44x44Logo.scale-200.png' = 88 }
foreach ($t in 16, 24, 32, 48, 256) { $logos["Square44x44Logo.targetsize-$t.png"] = $t; $logos["Square44x44Logo.targetsize-${t}_altform-unplated.png"] = $t }
foreach ($l in $logos.GetEnumerator()) { (New-AppBitmap $l.Value).Save((Join-Path $storeAssets $l.Key)) }

# Contact sheet for checking the small sizes by eye (dark taskbar left, light taskbar right).
$sheet = New-Object System.Drawing.Bitmap 360, 120
$sg = [System.Drawing.Graphics]::FromImage($sheet)
$sg.Clear([System.Drawing.Color]::FromArgb(255, 32, 32, 32))
$sg.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 238, 238, 238))), 180, 0, 180, 120)
$px = 10
foreach ($sz in 16, 24, 32) {
    $sg.DrawImage((New-TrayBitmap $sz $white $false), $px, 10)
    $sg.DrawImage((New-TrayBitmap $sz $white $true), $px, 60)
    $sg.DrawImage((New-TrayBitmap $sz $black $false), $px + 180, 10)
    $sg.DrawImage((New-TrayBitmap $sz $black $true), $px + 180, 60)
    $px += $sz + 14
}
$sg.DrawImage((New-AppBitmap 48), 120, 60)
$sheet.Save((Join-Path $PSScriptRoot '..\docs\icon-sheet.png'))

Get-ChildItem $out | Select-Object Name, Length
