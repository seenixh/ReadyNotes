# Draws the app's icon (Assets\app.ico and Assets\app.png): a gold quill writing a line, with nothing behind it.
# And the one of a note in the menu of the taskbar icon (Assets\page.ico): a written page with a folded corner.
Add-Type -AssemblyName System.Drawing
$assets = Join-Path $PSScriptRoot '..\src\ReadyNotes\Assets'

function Color([int]$r, [int]$g, [int]$b) { [System.Drawing.Color]::FromArgb(255, $r, $g, $b) }
function Fill($g, $path, $color) { $b = New-Object System.Drawing.SolidBrush $color; $g.FillPath($b, $path); $b.Dispose() }

# Strong enough to be seen on white and light enough for a black taskbar. The two halves of the feather differ, so that it has a shape on both.
$light = Color 236 184 72
$dark = Color 171 115 22
$ink = Color 190 134 34

# A shape from its points: M (start), L (straight to), C (curve to) and Z (close), all with spaces between
function New-Shape([string]$text) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $words = $text -split ' '
    $x = 0.0; $y = 0.0; $i = 0
    while ($i -lt $words.Count) {
        $n = $words[($i + 1)..($i + 6)]
        switch ($words[$i]) {
            'M' { $x = [single]$n[0]; $y = [single]$n[1]; $i += 3 }
            'L' { $p.AddLine([single]$x, [single]$y, [single]$n[0], [single]$n[1]); $x = [single]$n[0]; $y = [single]$n[1]; $i += 3 }
            'C' { $p.AddBezier([single]$x, [single]$y, [single]$n[0], [single]$n[1], [single]$n[2], [single]$n[3], [single]$n[4], [single]$n[5]); $x = [single]$n[4]; $y = [single]$n[5]; $i += 7 }
            'Z' { $p.CloseFigure(); $i++ }
            default { throw "What is $($words[$i])?" }
        }
    }
    return , $p
}
function Turn($g, [single]$degrees) {
    $g.TranslateTransform(128, 128); $g.RotateTransform($degrees); $g.TranslateTransform(-128, -128)
}

# Makes what follows larger and puts it where it fills the picture
function Place($g, [single]$by, [single]$x, [single]$y) {
    $g.TranslateTransform($x, $y); $g.ScaleTransform($by, $by)
}

# 48 pixels and more. The halves of the feather leave the shaft free between them: one sees through there.
function Draw-Quill($g) {
    Place $g 1.36 -46 -47
    $pen = New-Object System.Drawing.Pen $ink, 8
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $g.DrawPath($pen, (New-Shape 'M 52 212 C 84 201 104 218 134 209 C 162 200 178 202 200 208'))
    Turn $g 40
    Fill $g (New-Shape 'M 130 14 C 94 42 79 92 90 141 L 101 135 L 97 155 L 124 175 L 128 56 L 132 40 Z') $light
    Fill $g (New-Shape 'M 130 14 C 165 52 175 98 167 131 L 155 127 L 161 147 L 134 172 L 129 52 Z') $dark
    Fill $g (New-Shape 'M 124 181 L 134 181 L 132 206 L 127 229 L 122 206 Z') $light
}

# Below that: a wider feather with fewer parts, and a line on whole pixels so that it doesn't get blurred
function Draw-SmallQuill($g, [int]$size) {
    $px = 256.0 / $size
    if ($size -ge 32) {
        $brush = New-Object System.Drawing.SolidBrush $ink
        $high = [math]::Max(1, [math]::Round(12 / $px)) * $px
        $g.FillRectangle($brush, [single](3 * $px), [single](256 - $high - $px), [single]([math]::Round($size * 0.8) * $px), [single]$high)
        Place $g 1.26 -27 -34
    } else { Place $g 1.34 -44 -43 }
    Turn $g 43
    Fill $g (New-Shape 'M 128 4 C 78 46 72 104 86 160 L 122 184 L 127 60 L 131 40 Z') $light
    Fill $g (New-Shape 'M 128 4 C 178 46 184 104 170 160 L 134 184 L 129 60 Z') $dark
    Fill $g (New-Shape 'M 117 190 L 139 190 L 129 246 Z') $light
}

# Drawn in the pixels of its size, all edges on whole ones: in the menu it is only 16 to 32 pixels large
function Draw-Page($g, [int]$size) {
    $g.ResetTransform()
    $u = $size / 16.0
    function Px([double]$n) { [int][math]::Max(1, [math]::Round($n * $u, [MidpointRounding]::AwayFromZero)) }
    $left = Px 2; $right = $size - $left; $top = Px 1; $bottom = $size - $top
    $edge = Px 0.8; $fold = Px 4; $line = Px 0.8
    $in = $edge * 1.4142 - $edge # how much further the slanted edge has to go in to be as thick as the others
    Fill $g (New-Shape "M $left $top L $($right - $fold) $top L $right $($top + $fold) L $right $bottom L $left $bottom Z") $dark
    Fill $g (New-Shape "M $($left + $edge) $($top + $edge) L $($right - $fold - $in) $($top + $edge) L $($right - $edge) $($top + $fold + $in) L $($right - $edge) $($bottom - $edge) L $($left + $edge) $($bottom - $edge) Z") (Color 255 250 236)
    Fill $g (New-Shape "M $($right - $fold) $top L $right $($top + $fold) L $($right - $fold) $($top + $fold) Z") $light
    # A title and three lines, the last one shorter
    $from = $left + $edge + (Px 1); $wide = $right - $edge - (Px 1) - $from
    $title = New-Object System.Drawing.SolidBrush $ink
    $words = New-Object System.Drawing.SolidBrush (Color 122 100 70)
    $g.SmoothingMode = 'None'
    $g.FillRectangle($title, $from, [int]($top + (Px 3)), [int][math]::Round($wide * 0.45), $line)
    $y = $top + (Px 6)
    foreach ($part in 1, 1, 0.6) {
        $g.FillRectangle($words, $from, [int]$y, [int][math]::Round($wide * $part), $line)
        $y += Px 2
    }
}

function New-IconBitmap([int]$size, [switch]$page) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $s = $size / 256.0
    $g.ScaleTransform($s, $s)
    if ($page) { Draw-Page $g $size } elseif ($size -lt 48) { Draw-SmallQuill $g $size } else { Draw-Quill $g }
    $g.Dispose()
    return , $bmp
}

# Writes the pictures of all sizes into one .ico file
function Save-Icon([string]$name, [int[]]$sizes, [switch]$page) {
    $pngs = @()
    foreach ($size in $sizes) {
        $bmp = New-IconBitmap $size -page:$page
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        if ($size -eq 256 -and -not $page) { $bmp.Save((Join-Path $assets 'app.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
        $bmp.Dispose()
        $pngs += , $ms.ToArray()
    }
    $out = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter $out
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $dim = if ($sizes[$i] -eq 256) { 0 } else { $sizes[$i] }
        $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
        $offset += $pngs[$i].Length
    }
    foreach ($png in $pngs) { $w.Write([byte[]]$png) }
    [System.IO.File]::WriteAllBytes((Join-Path $assets $name), $out.ToArray())
    Write-Host "Wrote $name ($($out.Length) bytes)"
}

New-Item -ItemType Directory -Force $assets | Out-Null
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
Save-Icon 'app.ico' $sizes
Save-Icon 'page.ico' $sizes -page
