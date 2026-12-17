# Package the original sync symbol into desktop and Android resources.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$root=Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot\mark.ps1"
$source=New-LingxiMark
$bitmaps=@{}
function Resize-Portrait([int]$size){
    if(!$bitmaps.ContainsKey($size)){
        $bitmap=[Drawing.Bitmap]::new($size,$size)
        $g=[Drawing.Graphics]::FromImage($bitmap)
        $g.InterpolationMode='HighQualityBicubic'
        $g.PixelOffsetMode='HighQuality'
        $attr=[Drawing.Imaging.ImageAttributes]::new()
        $attr.SetWrapMode([Drawing.Drawing2D.WrapMode]::TileFlipXY)
        $g.DrawImage($source,[Drawing.Rectangle]::new(0,0,$size,$size),0,0,$source.Width,$source.Height,[Drawing.GraphicsUnit]::Pixel,$attr)
        $attr.Dispose();$g.Dispose()
        $bitmaps[$size]=$bitmap
    }
    $bitmaps[$size]
}
try{
    New-Item -ItemType Directory -Path "$root\res\drawable-nodpi","$root\res\mipmap-xxxhdpi" -Force | Out-Null
    (Resize-Portrait 256).Save("$root\res\mipmap-xxxhdpi\courier.png",[Drawing.Imaging.ImageFormat]::Png)
    $codec=[Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
    $parameters=[Drawing.Imaging.EncoderParameters]::new(1)
    $parameters.Param[0]=[Drawing.Imaging.EncoderParameter]::new([Drawing.Imaging.Encoder]::Quality,[long]94)
    $banner=New-LingxiMark -Banner
    try{$banner.Save("$root\res\drawable-nodpi\portrait.jpg",$codec,$parameters)}finally{$banner.Dispose()}
    $parameters.Dispose()
    $sizes=256,128,96,64,48,32,24,16
    $out=[IO.BinaryWriter]::new([IO.File]::Create("$root\build\icon.ico"))
    try {
        $out.Write([uint16]0);$out.Write([uint16]1);$out.Write([uint16]$sizes.Length)
        $offset=6+16*$sizes.Length
        $bytes=@{}
        foreach($n in $sizes){
            $m=[IO.MemoryStream]::new()
            (Resize-Portrait $n).Save($m,[Drawing.Imaging.ImageFormat]::Png)
            $bytes[$n]=$m.ToArray();$m.Dispose()
            $out.Write([byte]($n%256));$out.Write([byte]($n%256))
            $out.Write([uint16]0);$out.Write([uint16]1);$out.Write([uint16]32)
            $out.Write([int]$bytes[$n].Length);$out.Write([int]$offset)
            $offset+=$bytes[$n].Length
        }
        foreach($n in $sizes){$out.Write([byte[]]$bytes[$n])}
    }finally{$out.Dispose()}
}finally{$source.Dispose();foreach($item in $bitmaps.Values){$item.Dispose()}}
