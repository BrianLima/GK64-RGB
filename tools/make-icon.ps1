# Draws src\app.ico: a key cap with a rainbow edge.
Add-Type -AssemblyName System.Drawing
$pngs = foreach ($s in 16,32,48,256) {
    $b = New-Object Drawing.Bitmap $s,$s; $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
    function New-Round($m,$r) { $p = New-Object Drawing.Drawing2D.GraphicsPath; $w=$s-2*$m; $d=2*$r
        $p.AddArc($m,$m,$d,$d,180,90); $p.AddArc($m+$w-$d,$m,$d,$d,270,90); $p.AddArc($m+$w-$d,$m+$w-$d,$d,$d,0,90); $p.AddArc($m,$m+$w-$d,$d,$d,90,90); $p.CloseFigure(); ,$p }
    $br = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.Rectangle 0,0,$s,$s),([Drawing.Color]::Red),([Drawing.Color]::Blue),45
    $cb = New-Object Drawing.Drawing2D.ColorBlend; $cb.Colors = [Drawing.Color[]]('#FF4D6D','#FFB000','#2EE59D','#3DA5FF','#A45CFF' | ForEach-Object { [Drawing.ColorTranslator]::FromHtml($_) }); $cb.Positions = [single[]](0,.25,.5,.75,1)
    $br.InterpolationColors = $cb
    $g.FillPath($br,(New-Round ($s*.03) ($s*.2)))
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml('#1A1C21'))),(New-Round ($s*.2) ($s*.1)))
    $g.Dispose(); $m = New-Object IO.MemoryStream; $b.Save($m,'Png'); ,@{ S=$s; D=$m.ToArray() }
}
$o = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $o
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count); $off = 6 + 16*$pngs.Count
foreach ($p in $pngs) { $w.Write([byte]($p.S % 256)); $w.Write([byte]($p.S % 256)); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$p.D.Length); $w.Write([uint32]$off); $off += $p.D.Length }
foreach ($p in $pngs) { $w.Write([byte[]]$p.D) }
[IO.File]::WriteAllBytes("$PSScriptRoot\..\src\app.ico", $o.ToArray())
