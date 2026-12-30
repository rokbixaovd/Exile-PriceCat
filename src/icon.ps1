param([string]$IconPath="$PSScriptRoot\app.ico")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$source=[Drawing.Image]::FromFile("$PSScriptRoot\pricecat.png")
$sizes=16,24,32,48,64,128,256
$frames=[Collections.Generic.List[byte[]]]::new()
try {
    foreach($size in $sizes){
        $image=[Drawing.Bitmap]::new($size,$size)
        $graphics=[Drawing.Graphics]::FromImage($image)
        $stream=[IO.MemoryStream]::new()
        try {
            $graphics.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $graphics.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $side=[Math]::Min($size/$source.Width,$size/$source.Height)
            $width=[int]($source.Width*$side)
            $height=[int]($source.Height*$side)
            $graphics.DrawImage($source,[Drawing.Rectangle]::new(($size-$width)/2,($size-$height)/2,$width,$height))
            $image.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
            $frames.Add($stream.ToArray())
        } finally {
            $graphics.Dispose()
            $image.Dispose()
            $stream.Dispose()
        }
    }
} finally {$source.Dispose()}
$writer=[IO.BinaryWriter]::new([IO.File]::Create($IconPath))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$frames.Count)
    $offset=6+16*$frames.Count
    for($i=0;$i -lt $frames.Count;$i++){
        $writer.Write([byte]($sizes[$i]%256))
        $writer.Write([byte]($sizes[$i]%256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]$frames[$i].Length)
        $writer.Write([int]$offset)
        $offset+=$frames[$i].Length
    }
    foreach($frame in $frames){$writer.Write($frame)}
} finally {$writer.Dispose()}
