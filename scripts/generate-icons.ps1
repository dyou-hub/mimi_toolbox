$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName System.Drawing
$iconRoot = Join-Path $taskRoot 'assets/icons'
function RoundRect($x,$y,$w,$h,$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x,$y,$r,$r,180,90); $p.AddArc(($x+$w-$r),$y,$r,$r,270,90)
    $p.AddArc(($x+$w-$r),($y+$h-$r),$r,$r,0,90); $p.AddArc($x,($y+$h-$r),$r,$r,90,90); $p.CloseFigure(); return ,$p
}
$designs = @{
    'toolbox' = @('#252233','#baacf0')
    'neardesk' = @('#182b38','#72c8ef')
    'disk-monitor' = @('#1a302b','#8bd2ad')
    'cooler' = @('#18293d','#70baff')
}
foreach ($name in $designs.Keys) {
    $bitmap = New-Object Drawing.Bitmap 256,256
    $g = [Drawing.Graphics]::FromImage($bitmap); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $brush = New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml($designs[$name][0]))
    $pen = New-Object Drawing.Pen ([Drawing.ColorTranslator]::FromHtml($designs[$name][1])),12
    $pen.LineJoin = 'Round'; $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $background = RoundRect 8 8 240 240 108; $g.FillPath($brush,$background); $background.Dispose()
    if ($name -eq 'toolbox') {
        $g.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(100,88),[Drawing.Point]::new(100,65),[Drawing.Point]::new(156,65),[Drawing.Point]::new(156,88)))
        $shape = RoundRect 53 88 150 111 42; $g.DrawPath($pen,$shape); $shape.Dispose()
        $g.DrawBezier($pen,54,126,95,163,161,163,202,126); $g.DrawLine($pen,128,135,128,165)
    } elseif ($name -eq 'neardesk') {
        foreach ($box in @(@(43,57),@(95,111))) { $shape = RoundRect $box[0] $box[1] 117 90 26; $g.DrawPath($pen,$shape); $shape.Dispose() }
        $g.DrawLine($pen,69,110,94,85); $g.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(69,85),[Drawing.Point]::new(94,85),[Drawing.Point]::new(94,110)))
        $g.DrawLine($pen,186,155,161,180); $g.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(161,155),[Drawing.Point]::new(161,180),[Drawing.Point]::new(186,180)))
    } elseif ($name -eq 'disk-monitor') {
        $shape = RoundRect 51 51 154 154 56; $g.DrawPath($pen,$shape); $shape.Dispose()
        $g.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(67,137),[Drawing.Point]::new(96,137),[Drawing.Point]::new(113,100),[Drawing.Point]::new(140,166),[Drawing.Point]::new(158,130),[Drawing.Point]::new(189,130)))
        $g.DrawEllipse($pen,80,72,4,4)
    } else {
        $g.DrawEllipse($pen,46,46,164,164); $g.DrawEllipse($pen,114,114,28,28)
        $g.DrawBezier($pen,115,110,70,99,80,57,123,66); $g.DrawBezier($pen,123,66,146,70,142,91,132,110)
        $g.DrawBezier($pen,145,117,178,84,209,112,179,146); $g.DrawBezier($pen,179,146,163,164,146,150,135,131)
        $g.DrawBezier($pen,124,146,136,191,96,203,84,160); $g.DrawBezier($pen,84,160,78,137,98,130,119,131)
    }
    $g.Dispose(); $pen.Dispose(); $brush.Dispose()
    $bitmap.Save((Join-Path $iconRoot "$name.png"),[Drawing.Imaging.ImageFormat]::Png)
    $frames = @()
    foreach ($size in @(16,24,32,48,64,128,256)) {
        $small = New-Object Drawing.Bitmap $size,$size; $sg = [Drawing.Graphics]::FromImage($small); $sg.InterpolationMode = 'HighQualityBicubic'; $sg.DrawImage($bitmap,0,0,$size,$size); $sg.Dispose()
        $memory = New-Object IO.MemoryStream; $small.Save($memory,[Drawing.Imaging.ImageFormat]::Png); $frames += ,@{ Size=$size; Bytes=$memory.ToArray() }; $small.Dispose(); $memory.Dispose()
    }
    $stream = [IO.File]::Create((Join-Path $iconRoot "$name.ico")); $writer = New-Object IO.BinaryWriter $stream
    $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$frames.Count);$offset=6+16*$frames.Count
    foreach ($frame in $frames) { $dimension=if($frame.Size -eq 256){0}else{$frame.Size};$writer.Write([byte]$dimension);$writer.Write([byte]$dimension);$writer.Write([byte]0);$writer.Write([byte]0);$writer.Write([uint16]1);$writer.Write([uint16]32);$writer.Write([uint32]$frame.Bytes.Length);$writer.Write([uint32]$offset);$offset+=$frame.Bytes.Length }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame.Bytes) };$writer.Dispose();$bitmap.Dispose()
}
Copy-Item -LiteralPath "$iconRoot/cooler.ico" -Destination "$taskRoot/tools/blackshark-cooler/src/assets/app.ico" -Force
Copy-Item -LiteralPath "$iconRoot/cooler.png" -Destination "$taskRoot/tools/blackshark-cooler/src/assets/app.png" -Force
Write-Host "Generated four SVG-matched PNG/ICO icon families: $iconRoot"
