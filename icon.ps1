Add-Type -AssemblyName System.Drawing
$stream = [IO.File]::Create((Join-Path $PSScriptRoot 'work\App.ico'))
$writer = New-Object IO.BinaryWriter($stream)
try {
  $sizes = @(16,24,32,48,64,128,256)
  $writer.Write([uint16]0)
  $writer.Write([uint16]1)
  $writer.Write([uint16]$sizes.Length)
  $offset=6+16*$sizes.Length
  $images = @()
  foreach ($size in $sizes) {
    $bmp=[Drawing.Bitmap]::new($size,$size)
    $g=[Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode='AntiAlias'
    $g.ScaleTransform(($size/64.0),($size/64.0))
    $shape=[Drawing.Drawing2D.GraphicsPath]::new()
    $shape.AddArc(1,1,30,30,180,90)
    $shape.AddArc(33,1,30,30,270,90)
    $shape.AddArc(33,33,30,30,0,90)
    $shape.AddArc(1,33,30,30,90,90)
    $shape.CloseFigure()
    $brush=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0,0),[Drawing.Point]::new(64,64),[Drawing.Color]::FromArgb(107,147,255),[Drawing.Color]::FromArgb(56,68,225))
    $g.FillPath($brush,$shape)
    $pen=[Drawing.Pen]::new([Drawing.Color]::FromArgb(255,255,255),5)
    $pen.StartCap='Round'
    $pen.EndCap='Round'
    $g.DrawLine($pen,19,29,32,16)
    $g.DrawLine($pen,32,16,45,29)
    $g.DrawLine($pen,32,16,32,39)
    $g.DrawLine($pen,19,48,45,48)
    $memory=[IO.MemoryStream]::new()
    $bmp.Save($memory,[Drawing.Imaging.ImageFormat]::Png)
    $images+=,($memory.ToArray())
    $writer.Write([byte]($size%256))
    $writer.Write([byte]($size%256))
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([int]$memory.Length)
    $writer.Write([int]$offset)
    $offset+=$memory.Length
    $pen.Dispose()
    $g.Dispose()
    $brush.Dispose()
    $shape.Dispose()
    $memory.Dispose()
    $bmp.Dispose()
  }
  foreach ($image in $images) { $writer.Write([byte[]]$image) }
} finally { $writer.Dispose() }

