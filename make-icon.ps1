Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'

$bmp = New-Object System.Drawing.Bitmap(64, 64, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$g.Clear([System.Drawing.Color]::Transparent)

# 圆角方块
$pad = 2.0
$r = 16.0
$w = 64.0 - 2 * $pad
$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$path.AddArc($pad, $pad, $r, $r, 180, 90)
$path.AddArc(64 - $pad - $r, $pad, $r, $r, 270, 90)
$path.AddArc(64 - $pad - $r, 64 - $pad - $r, $r, $r, 0, 90)
$path.AddArc($pad, 64 - $pad - $r, $r, $r, 90, 90)
$path.CloseFigure()

$rectf = New-Object System.Drawing.RectangleF(0, 0, 64, 64)
$brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    $rectf,
    [System.Drawing.Color]::FromArgb(255, 84, 128, 236),
    [System.Drawing.Color]::FromArgb(255, 126, 90, 240),
    45)
$g.FillPath($brush, $path)

# 音符
$font = New-Object System.Drawing.Font('Segoe UI Symbol', 34, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$sf = New-Object System.Drawing.StringFormat
$sf.Alignment = [System.Drawing.StringAlignment]::Center
$sf.LineAlignment = [System.Drawing.StringAlignment]::Center
$g.DrawString([string][char]0x266A, $font, [System.Drawing.Brushes]::White, (New-Object System.Drawing.RectangleF(0, -1, 64, 66)), $sf)

$g.Dispose()

$hIcon = $bmp.GetHicon()
$icon = [System.Drawing.Icon]::FromHandle($hIcon)
$fs = [System.IO.File]::Create($args[0])
$icon.Save($fs)
$fs.Close()
$icon.Dispose()
$bmp.Dispose()

Write-Output "icon generated: $($args[0])"
