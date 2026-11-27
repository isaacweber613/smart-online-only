$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$assetsDir = Join-Path $root 'assets'
$docsDir = Join-Path $root 'docs'
New-Item -ItemType Directory -Path $assetsDir -Force | Out-Null
New-Item -ItemType Directory -Path $docsDir -Force | Out-Null

function New-AppBitmap([int]$size) {
  $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
  $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $g.Clear([System.Drawing.Color]::Transparent)

  # Rounded square background with clean gradient
  $pad = [float]($size * 0.06)
  $w = [float]($size - $pad * 2)
  $r = [float]($size * 0.24)
  $path = New-Object System.Drawing.Drawing2D.GraphicsPath
  $path.AddArc($pad, $pad, $r * 2, $r * 2, 180, 90)
  $path.AddArc($pad + $w - $r * 2, $pad, $r * 2, $r * 2, 270, 90)
  $path.AddArc($pad + $w - $r * 2, $pad + $w - $r * 2, $r * 2, $r * 2, 0, 90)
  $path.AddArc($pad, $pad + $w - $r * 2, $r * 2, $r * 2, 90, 90)
  $path.CloseFigure()

  $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    (New-Object System.Drawing.PointF(0, 0)),
    (New-Object System.Drawing.PointF($size, $size)),
    [System.Drawing.Color]::FromArgb(255, 37, 99, 235),
    [System.Drawing.Color]::FromArgb(255, 14, 165, 233)
  )
  $g.FillPath($bgBrush, $path)

  # Clean white cloud shape
  $white = [System.Drawing.Brushes]::White
  $s = [float]$size
  $g.FillEllipse($white, [float]($s * 0.20), [float]($s * 0.44), [float]($s * 0.26), [float]($s * 0.26))
  $g.FillEllipse($white, [float]($s * 0.34), [float]($s * 0.30), [float]($s * 0.34), [float]($s * 0.34))
  $g.FillEllipse($white, [float]($s * 0.54), [float]($s * 0.42), [float]($s * 0.26), [float]($s * 0.28))
  $g.FillRectangle($white, [float]($s * 0.32), [float]($s * 0.50), [float]($s * 0.36), [float]($s * 0.20))

  # Crisp upward offload arrow cut inside cloud (accent blue)
  $arrowPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 29, 78, 216), [math]::Max(1.8, $s * 0.065))
  $arrowPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
  $arrowPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
  $arrowPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
  $cx = [float]($s * 0.50)
  $g.DrawLine($arrowPen, $cx, [float]($s * 0.65), $cx, [float]($s * 0.45))
  $g.DrawLine($arrowPen, [float]($s * 0.41), [float]($s * 0.53), $cx, [float]($s * 0.44))
  $g.DrawLine($arrowPen, [float]($s * 0.59), [float]($s * 0.53), $cx, [float]($s * 0.44))

  $arrowPen.Dispose()
  $bgBrush.Dispose()
  $path.Dispose()
  $g.Dispose()
  return $bmp
}

# Save 256px PNG for web/readme
$png256 = New-AppBitmap 256
$png256.Save((Join-Path $assetsDir 'icon-256.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$png256.Save((Join-Path $docsDir 'icon.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$png256.Dispose()

# Build multi-size PNG-embedded ICO (16, 32, 48, 256)
$sizes = @(16, 32, 48, 256)
$pngStreams = @()
foreach ($sz in $sizes) {
  $b = New-AppBitmap $sz
  $ms = New-Object System.IO.MemoryStream
  $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
  $pngStreams += ,$ms.ToArray()
  $ms.Dispose()
  $b.Dispose()
}

$icoPath = Join-Path $assetsDir 'app.ico'
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
# ICONDIR header
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$sizes.Count)

$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
  $sz = $sizes[$i]
  $bytes = $pngStreams[$i]
  $dim = if ($sz -eq 256) { 0 } else { $sz }
  $bw.Write([byte]$dim)
  $bw.Write([byte]$dim)
  $bw.Write([byte]0)
  $bw.Write([byte]0)
  $bw.Write([uint16]1)
  $bw.Write([uint16]32)
  $bw.Write([uint32]$bytes.Length)
  $bw.Write([uint32]$offset)
  $offset += $bytes.Length
}
foreach ($bytes in $pngStreams) {
  $bw.Write($bytes)
}
$bw.Flush()
$bw.Close()
$fs.Close()

Write-Output "Generated icon: $icoPath"
