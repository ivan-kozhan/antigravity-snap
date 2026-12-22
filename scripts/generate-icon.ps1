# Generate multi-resolution assets\logo.ico matching assets\logo.svg using .NET GDI+
param(
    [string]$OutPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'assets\logo.ico')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-LogoBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = $size / 128.0

    # Rounded square background (#0EA5E9 -> #2563EB)
    $x = 12 * $s; $y = 12 * $s; $w = 104 * $s; $h = 104 * $s; $r = 24 * $s
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()

    $rect = New-Object System.Drawing.RectangleF($x, $y, $w, $h)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 14, 165, 233),
        [System.Drawing.Color]::FromArgb(255, 37, 99, 235),
        45.0
    )
    $g.FillPath($brush, $path)
    $brush.Dispose()
    $path.Dispose()

    # Dashed inner crop box
    $dashPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(217, 255, 255, 255), [Math]::Max(1.0, 4.0 * $s))
    $dashPen.DashPattern = [single[]]@(2.0, 1.5)
    $g.DrawRectangle($dashPen, [single](34 * $s), [single](34 * $s), [single](60 * $s), [single](60 * $s))
    $dashPen.Dispose()

    # Four corner brackets
    $bPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, [Math]::Max(1.4, 6.0 * $s))
    $bPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $bPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $bPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawLines($bPen, [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF((28 * $s), (46 * $s))),
        (New-Object System.Drawing.PointF((28 * $s), (28 * $s))),
        (New-Object System.Drawing.PointF((46 * $s), (28 * $s)))
    ))
    $g.DrawLines($bPen, [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF((82 * $s), (28 * $s))),
        (New-Object System.Drawing.PointF((100 * $s), (28 * $s))),
        (New-Object System.Drawing.PointF((100 * $s), (46 * $s)))
    ))
    $g.DrawLines($bPen, [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF((28 * $s), (82 * $s))),
        (New-Object System.Drawing.PointF((28 * $s), (100 * $s))),
        (New-Object System.Drawing.PointF((46 * $s), (100 * $s)))
    ))
    $g.DrawLines($bPen, [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF((82 * $s), (100 * $s))),
        (New-Object System.Drawing.PointF((100 * $s), (100 * $s))),
        (New-Object System.Drawing.PointF((100 * $s), (82 * $s)))
    ))
    $bPen.Dispose()

    # Center dot + crosshair ticks
    $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $g.FillEllipse($dotBrush, [single](57 * $s), [single](57 * $s), [single](14 * $s), [single](14 * $s))
    $dotBrush.Dispose()

    if ($size -ge 32) {
        $cPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, [Math]::Max(1.2, 4.0 * $s))
        $cPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $cPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $g.DrawLine($cPen, [single](64 * $s), [single](49 * $s), [single](64 * $s), [single](55 * $s))
        $g.DrawLine($cPen, [single](64 * $s), [single](73 * $s), [single](64 * $s), [single](79 * $s))
        $g.DrawLine($cPen, [single](49 * $s), [single](64 * $s), [single](55 * $s), [single](64 * $s))
        $g.DrawLine($cPen, [single](73 * $s), [single](64 * $s), [single](79 * $s), [single](64 * $s))
        $cPen.Dispose()
    }

    $g.Dispose()
    return $bmp
}

$sizes = @(16, 32, 48, 256)
$pngBuffers = @()
foreach ($sz in $sizes) {
    $bmp = New-LogoBitmap $sz
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBuffers += ,($ms.ToArray())
    $ms.Dispose()
    $bmp.Dispose()
}

$outDir = Split-Path -Parent $OutPath
if ($outDir -and -not (Test-Path $outDir)) { New-Item -ItemType Directory -Force -Path $outDir | Out-Null }

$fs = [System.IO.File]::Open($OutPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
$bw = New-Object System.IO.BinaryWriter($fs)
# ICONDIR header
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$sizes.Count)

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $dim = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
    $len = $pngBuffers[$i].Length
    $bw.Write($dim)         # width
    $bw.Write($dim)         # height
    $bw.Write([byte]0)      # color count
    $bw.Write([byte]0)      # reserved
    $bw.Write([uint16]1)    # planes
    $bw.Write([uint16]32)   # bpp
    $bw.Write([uint32]$len) # bytes in res
    $bw.Write([uint32]$offset)
    $offset += $len
}
foreach ($buf in $pngBuffers) {
    $bw.Write($buf)
}
$bw.Flush()
$bw.Dispose()
$fs.Dispose()
Write-Host "Generated icon: $OutPath" -ForegroundColor Green
