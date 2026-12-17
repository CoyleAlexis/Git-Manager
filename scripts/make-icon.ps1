<#
.SYNOPSIS
  Draws the Git Manager icon and saves it as assets\app.ico (plus a preview PNG if -Preview is given).
.DESCRIPTION
  The icon is a git-branch symbol (two nodes on a line, one branching off) in white on a blue-green
  rounded square. Everything is drawn in code on a 256x256 canvas and scaled down for each size,
  so you can change a colour or shape here and regenerate. Windows PowerShell 5.1 is enough.
#>
param(
    [string] $OutIco = (Join-Path $PSScriptRoot '..\assets\app.ico'),
    [string] $Preview
)
Add-Type -AssemblyName System.Drawing

function New-IconBitmap([int] $size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.ScaleTransform($size / 256.0, $size / 256.0)   # from here on we draw on a 256 x 256 canvas

    # Background: rounded square with a diagonal gradient
    $r = 56
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $r * 2, $r * 2, 180, 90)
    $path.AddArc(256 - $r * 2, 0, $r * 2, $r * 2, 270, 90)
    $path.AddArc(256 - $r * 2, 256 - $r * 2, $r * 2, $r * 2, 0, 90)
    $path.AddArc(0, 256 - $r * 2, $r * 2, $r * 2, 90, 90)
    $path.CloseFigure()
    $top = [System.Drawing.Color]::FromArgb(255, 31, 160, 132)    # green
    $bottom = [System.Drawing.Color]::FromArgb(255, 14, 82, 140)  # blue
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Rectangle(0, 0, 256, 256)), $top, $bottom, 55.0)
    $g.FillPath($bg, $path)

    # The branch glyph, in white
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, 20)
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $g.DrawLine($pen, 84, 64, 84, 192)                                         # the main line
    $g.DrawBezier($pen, 172, 96, 172, 150, 84, 130, 84, 176)                    # the branch curving back into it
    $white = [System.Drawing.Brushes]::White
    $hole = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 22, 120, 138))
    foreach ($p in @(@(84, 64), @(84, 192), @(172, 96))) {                      # three nodes: white ring with a coloured centre
        $g.FillEllipse($white, $p[0] - 32, $p[1] - 32, 64, 64)
        $g.FillEllipse($hole, $p[0] - 15, $p[1] - 15, 30, 30)
    }
    $g.Dispose()
    return $bmp
}

# An .ico file is a small header, one directory entry per image, then the images.
# Windows only reliably accepts PNG for the 256 px image. Smaller sizes use the classic bitmap (DIB) format.
function Get-DibBytes($bmp) {
    $size = $bmp.Width
    $rect = New-Object System.Drawing.Rectangle(0, 0, $size, $size)
    $data = $bmp.LockBits($rect, 'ReadOnly', [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $pixels = New-Object byte[] ($size * $size * 4)                           # B,G,R,A for every pixel
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $pixels, 0, $pixels.Length)
    $bmp.UnlockBits($data)

    $ms = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter($ms)
    $w.Write([uint32]40); $w.Write([int32]$size); $w.Write([int32]($size * 2))  # header; height counts the pixels AND the mask
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]0)
    $maskRow = [int]([math]::Ceiling($size / 32.0) * 4)
    $w.Write([uint32]($size * $size * 4 + $maskRow * $size))
    $w.Write([int32]0); $w.Write([int32]0); $w.Write([uint32]0); $w.Write([uint32]0)
    for ($y = $size - 1; $y -ge 0; $y--) { $w.Write($pixels, $y * $size * 4, $size * 4) }   # bitmaps are stored bottom row first
    $w.Write((New-Object byte[] ($maskRow * $size)))                           # transparency mask: all zero, the alpha channel does the work
    $w.Flush()
    return , $ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$images = foreach ($s in $sizes) {
    $bmp = New-IconBitmap $s
    if ($Preview -and $s -eq 256) { $bmp.Save($Preview, [System.Drawing.Imaging.ImageFormat]::Png) }
    if ($s -ge 256) {
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bytes = $ms.ToArray()
    } else {
        $bytes = Get-DibBytes $bmp
    }
    $bmp.Dispose()
    , $bytes
}
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter($out)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)   # reserved, type 1 = icon, image count
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $bytes = $images[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }                                 # 0 means "256" in this format
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)                                # colour planes, bits per pixel
    $w.Write([uint32]$bytes.Length); $w.Write([uint32]$offset)
    $offset += $bytes.Length
}
foreach ($bytes in $images) { $w.Write($bytes) }
$w.Flush()

New-Item -ItemType Directory (Split-Path $OutIco) -Force | Out-Null
[System.IO.File]::WriteAllBytes($OutIco, $out.ToArray())
Write-Host "Wrote $OutIco ($($sizes -join ', ') px)"

