Add-Type -AssemblyName System.Drawing
$bmp = [Drawing.Bitmap]::new(128,128)
$g = [Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'
$shape = [Drawing.Drawing2D.GraphicsPath]::new()
$shape.AddArc(2,2,52,52,180,90)
$shape.AddArc(74,2,52,52,270,90)
$shape.AddArc(74,74,52,52,0,90)
$shape.AddArc(2,74,52,52,90,90)
$shape.CloseFigure()
$fill = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0,0),[Drawing.Point]::new(128,128),[Drawing.Color]::FromArgb(115,249,216),[Drawing.Color]::FromArgb(36,185,207))
$g.FillPath($fill,$shape)
$pen = [Drawing.Pen]::new([Drawing.Color]::FromArgb(8,29,45),10)
$pen.LineJoin='Round'
$pen.StartCap='Round'
$pen.EndCap='Round'
$g.DrawLines($pen,[Drawing.Point[]]@('19,69','38,69','53,32','74,96','88,58','108,58'))
$icon = [Drawing.Icon]::FromHandle($bmp.GetHicon())
$output=[IO.File]::Create((Join-Path $PSScriptRoot 'Sensorium.ico'))
try { $icon.Save($output) } finally { $output.Dispose();$icon.Dispose();$g.Dispose();$bmp.Dispose();$pen.Dispose();$fill.Dispose();$shape.Dispose() }
