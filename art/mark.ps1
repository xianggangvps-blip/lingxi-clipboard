# Draw the repository theme at build time. No external images or fonts.
function New-LingxiMark([switch]$Banner) {
    $width=if ($Banner) {1536} else {512}
    $bitmap=[Drawing.Bitmap]::new($width,512)
    $g=[Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode='AntiAlias'
    $base=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,$width,512),[Drawing.Color]::FromArgb(243,249,255),[Drawing.Color]::FromArgb(197,218,255),30.0)
    $g.FillRectangle($base,0,0,$width,512)
    $base.Dispose()
    if ($Banner) {
        $g.TranslateTransform(1170,244)
        $g.ScaleTransform(0.89,0.89)
    }else{$g.TranslateTransform(256,256)}
    $mist=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(105,255,255,255))
    foreach($r in 248,207,153){$g.FillEllipse($mist,(-$r),(-$r),(2*$r),(2*$r))}
    $mist.Dispose()
    foreach($color in '#2853BD','#097771'){
        $pen=[Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml($color),32)
        $pen.StartCap='Round'
        $pen.EndCap='Round'
        $pen.LineJoin='Round'
        $g.DrawArc($pen,-161,-135,322,270,190,134)
        $g.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(52,-75),[Drawing.Point]::new(134,-78),[Drawing.Point]::new(143,-156)))
        $g.RotateTransform(180)
        $pen.Dispose()
    }
    $ink=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#DF8518'))
    $g.FillPolygon($ink,[Drawing.Point[]]@([Drawing.Point]::new(0,-57),[Drawing.Point]::new(16,-16),[Drawing.Point]::new(56,0),[Drawing.Point]::new(16,16),[Drawing.Point]::new(0,57),[Drawing.Point]::new(-16,16),[Drawing.Point]::new(-56,0),[Drawing.Point]::new(-16,-16)))
    $ink.Dispose()
    $g.Dispose()
    return $bitmap
}
