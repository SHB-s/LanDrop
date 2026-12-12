param(
    [string]$OutFile = (Join-Path $PSScriptRoot '..\icon.ico')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$size = 256
$bmp = New-Object System.Drawing.Bitmap($size, $size)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)

# 圆角矩形背景 + 渐变
$radius = 56
$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$d = $radius * 2
$path.AddArc(0, 0, $d, $d, 180, 90)
$path.AddArc($size - $d, 0, $d, $d, 270, 90)
$path.AddArc($size - $d, $size - $d, $d, $d, 0, 90)
$path.AddArc(0, $size - $d, $d, $d, 90, 90)
$path.CloseFigure()

$rect = New-Object System.Drawing.Rectangle(0, 0, $size, $size)
$brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    $rect,
    [System.Drawing.Color]::FromArgb(255, 58, 124, 245),
    [System.Drawing.Color]::FromArgb(255, 27, 79, 192),
    45.0)
$g.FillPath($brush, $path)

# 两个箭头（与安卓图标同一套路径，108 视口放大）
$g.ScaleTransform($size / 108.0, $size / 108.0)

function Add-Polygon {
    param($graphics, $points, $color)
    $pts = @()
    for ($i = 0; $i -lt $points.Count; $i += 2) {
        $pts += New-Object System.Drawing.PointF([float]$points[$i], [float]$points[$i + 1])
    }
    $b = New-Object System.Drawing.SolidBrush($color)
    $graphics.FillPolygon($b, $pts)
    $b.Dispose()
}

# 向上箭头（白）
Add-Polygon $g @(40, 30, 40, 64, 31, 64, 45, 82, 59, 64, 50, 64, 50, 30) ([System.Drawing.Color]::White)
# 向下箭头（浅蓝白）
Add-Polygon $g @(68, 78, 68, 44, 77, 44, 63, 26, 49, 44, 58, 44, 58, 78) ([System.Drawing.Color]::FromArgb(255, 220, 231, 255))

$g.ResetTransform()

# 生成 PNG 字节
$ms = New-Object System.IO.MemoryStream
$bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
$png = $ms.ToArray()

$g.Dispose()
$bmp.Dispose()
$ms.Dispose()

# 组装 ICO（256x256，PNG 压缩条目）
$outPath = [System.IO.Path]::GetFullPath($OutFile)
$fs = [System.IO.File]::Create($outPath)
$writer = New-Object System.IO.BinaryWriter($fs)
$writer.Write([UInt16]0)      # reserved
$writer.Write([UInt16]1)      # type: icon
$writer.Write([UInt16]1)      # count
$writer.Write([Byte]0)        # width 256
$writer.Write([Byte]0)        # height 256
$writer.Write([Byte]0)        # colors
$writer.Write([Byte]0)        # reserved
$writer.Write([UInt16]1)      # planes
$writer.Write([UInt16]32)     # bpp
$writer.Write([UInt32]$png.Length)
$writer.Write([UInt32]22)     # offset
$writer.Write($png)
$writer.Flush()
$writer.Dispose()
$fs.Dispose()

Write-Host "icon written: $outPath ($($png.Length) bytes png)"