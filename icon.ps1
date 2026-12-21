Add-Type -AssemblyName System.Drawing
$stream = [IO.File]::Create((Join-Path $PSScriptRoot 'work\App.ico'))
$writer = New-Object IO.BinaryWriter($stream)
function IconColor([string]$hex) { return [Drawing.ColorTranslator]::FromHtml($hex) }
# One curled petal, repeated around the central star. Coordinates are in a 64-unit square.
function PaintMark([Drawing.Graphics]$g,[int]$size) {
    $petal=[Drawing.Drawing2D.GraphicsPath]::new()
    $petal.AddBezier(25.1,26.2,24.1,17.8,27.3,8.3,33.8,8.3)
    $petal.AddBezier(33.8,8.3,38.4,8.3,43.4,10.5,46.2,13.3)
    $petal.AddBezier(46.2,13.3,47.8,14.9,47.3,15.8,45.2,16)
    $petal.AddBezier(45.2,16,39.2,16.5,34.1,19.5,30.1,24.8)
    $petal.AddBezier(30.1,24.8,28.2,27.3,25.4,28.7,25.1,26.2)
    $petal.CloseFigure()
    $light=@('#28E2C9','#27CCFA','#4E9FFF','#9372FF','#7179FF','#22BCF6')
    $shade=@('#00879E','#0068CE','#2927C7','#4D24C1','#1342D9','#0056D8')
    $scale=if($size -le 24){1.31}else{1.235}
    $g.TranslateTransform(32,32)
    $g.ScaleTransform($scale,$scale)
    $g.TranslateTransform(-32,-32)
    for($i=0;$i -lt 6;$i++) {
        $g.TranslateTransform(32,32)
        $g.RotateTransform($(if($i -eq 0){-10}else{60}))
        $g.TranslateTransform(-32,-32)
        $brush=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(34,6),[Drawing.Point]::new(25,31),(IconColor $light[$i]),(IconColor $shade[$i]))
        $g.FillPath($brush,$petal)
        $brush.Dispose()
    }
    $petal.Dispose()
}
try {
    $sizes=@(16,20,24,32,40,48,64,96,128,256)
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Length)
    $offset=6+16*$sizes.Length
    $images=@()
    foreach($size in $sizes) {
        $hi=[Drawing.Bitmap]::new(1024,1024)
        $canvas=[Drawing.Graphics]::FromImage($hi)
        $canvas.SmoothingMode='AntiAlias'
        $canvas.ScaleTransform(16,16)
        PaintMark $canvas $size
        $canvas.Dispose()
        $bmp=[Drawing.Bitmap]::new($size,$size)
        $g=[Drawing.Graphics]::FromImage($bmp)
        $g.InterpolationMode='HighQualityBicubic'
        $g.PixelOffsetMode='HighQuality'
        $g.DrawImage($hi,0,0,$size,$size)
        $g.Dispose()
        $hi.Dispose()
        $memory=[IO.MemoryStream]::new()
        $bmp.Save($memory,[Drawing.Imaging.ImageFormat]::Png)
        $images+=,($memory.ToArray())
        if($size -eq 256) { [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'work\App.png'),$memory.ToArray()) }
        $writer.Write([byte]($size%256))
        $writer.Write([byte]($size%256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]$memory.Length)
        $writer.Write([int]$offset)
        $offset+=$memory.Length
        $memory.Dispose()
        $bmp.Dispose()
    }
    foreach($image in $images) { $writer.Write([byte[]]$image) }
} finally { $writer.Dispose() }
