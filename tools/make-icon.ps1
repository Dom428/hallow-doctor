# Draws src\hallow.ico (the app icon): a sky-blue heart with a pulse line through it, on the Hallow dark tile. Run once; the .ico is committed.
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
function RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $y, 2 * $r, 2 * $r, 180, 90); $p.AddArc($x + $w - 2 * $r, $y, 2 * $r, 2 * $r, 270, 90)
    $p.AddArc($x + $w - 2 * $r, $y + $h - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc($x, $y + $h - 2 * $r, 2 * $r, 2 * $r, 90, 90); $p.CloseFigure(); $p
}
function Heart([single]$s) {
    # two circles + a point, as one path (unit coordinates scaled by $s)
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddBezier([single]($s * 0.50), [single]($s * 0.84), [single]($s * 0.18), [single]($s * 0.62), [single]($s * 0.10), [single]($s * 0.44), [single]($s * 0.16), [single]($s * 0.32))
    $p.AddBezier([single]($s * 0.16), [single]($s * 0.32), [single]($s * 0.24), [single]($s * 0.16), [single]($s * 0.44), [single]($s * 0.16), [single]($s * 0.50), [single]($s * 0.30))
    $p.AddBezier([single]($s * 0.50), [single]($s * 0.30), [single]($s * 0.56), [single]($s * 0.16), [single]($s * 0.76), [single]($s * 0.16), [single]($s * 0.84), [single]($s * 0.32))
    $p.AddBezier([single]($s * 0.84), [single]($s * 0.32), [single]($s * 0.90), [single]($s * 0.44), [single]($s * 0.82), [single]($s * 0.62), [single]($s * 0.50), [single]($s * 0.84))
    $p.CloseFigure(); $p
}
$pngs = foreach ($s in $sizes) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $w = [single]($s - 1)
    $dark = [Drawing.Color]::FromArgb(0x21, 0x1B, 0x2A)
    $g.FillPath((New-Object Drawing.SolidBrush $dark), (RoundRect 0 0 $w $w ([single]($s * 0.22))))
    $blue = [Drawing.Color]::FromArgb(0x8E, 0xC5, 0xF2)
    $g.FillPath((New-Object Drawing.SolidBrush $blue), (Heart ([single]$s)))
    # the pulse line, dark across the heart
    $pen = New-Object Drawing.Pen $dark, ([single][Math]::Max(1.3, $s * 0.06)); $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    $pts = @(@(0.20, 0.50), @(0.38, 0.50), @(0.45, 0.36), @(0.54, 0.64), @(0.61, 0.50), @(0.80, 0.50)) | ForEach-Object { New-Object Drawing.PointF ([single]($s * $_[0])), ([single]($s * $_[1])) }
    if ($s -ge 20) { $g.DrawLines($pen, [Drawing.PointF[]]$pts) }
    $g.Dispose(); $ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); , $ms.ToArray()
}
$out = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $out
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$off); $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$dest = Join-Path $PSScriptRoot '..\src\hallow.ico'
[IO.File]::WriteAllBytes($dest, $out.ToArray())
"Wrote $dest"
