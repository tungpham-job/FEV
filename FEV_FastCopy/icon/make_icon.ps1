# app.ico を作る (mockup\FEV_FastCopy_icon.html と同じ図形: 白地・角丸 19%)
# 実行: powershell -STA -ExecutionPolicy Bypass -File make_icon.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$radius = 0.19
$blue = New-Object Windows.Media.SolidColorBrush ([Windows.Media.Color]::FromRgb(1, 92, 225))

# 小さいサイズはピクセルに合わせた座標: s=線の太さ b=後ろの紙 f=前の紙 a=矢の軸 h=矢じり px=ピクセル単位の矢
$hint = @{
  16 = @{ s=2; b=2,6,14,10,2;          f=5,2,14,11,2;             px=@(@(7,6,2,1), @(9,4,1,5), @(10,5,1,3), @(11,6,1,1)) }
  20 = @{ s=2; b=3,7,17,13,3;          f=7,3,17,14,2.5;           px=@(@(9,8,2,1), @(11,5,1,7), @(12,6,1,5), @(13,7,1,3), @(14,8,1,1)) }
  24 = @{ s=2; b=4,8,20,15,3;          f=8,4,20,17,3;             a=10.5,15,11,2; h=14,18,3.8 }
  32 = @{ s=3; b=5.5,10.5,27.5,20.5,4; f=10.5,4.5,26.5,23.5,4;    a=14,20,14,2;   h=19,23.8,4.8 }
}

function Snap($v, $w) { if ($w % 2) { [Math]::Floor($v) + 0.5 } else { [Math]::Floor($v + 0.5) } }

function Spec([int]$n) {
  if ($hint.ContainsKey($n)) { return $hint[$n] }
  # 元画像 (256) の比率
  $k = $n * 0.83 / 207; $ox = $n / 2 - 128 * $k; $oy = $n / 2 - 127.5 * $k
  $boost = if ($n -lt 64) { 1.1 } else { 1.0 }
  $w = [Math]::Max(1, [Math]::Floor(17 * $k * $boost + 0.5))
  @{ s = $w
     b = (Snap ($ox + 49.5*$k) $w), ($oy + 75*$k), (Snap ($oy + 222*$k) $w), ($ox + 161*$k), (22*$k)
     f = (Snap ($ox + 74.5*$k) $w), (Snap ($oy + 32*$k) $w), (Snap ($ox + 206.5*$k) $w), (Snap ($oy + 196*$k) $w), (23*$k)
     a = ($ox + 103*$k), ($ox + 150*$k), ($oy + 121*$k), (19*$k)
     h = ($ox + 150*$k), ($ox + 180*$k), (25*$k) }
}

function Pt($x, $y) { New-Object Windows.Point([double]$x, [double]$y) }
function Box($x, $y, $w, $h) { New-Object Windows.Rect([double]$x, [double]$y, [double]$w, [double]$h) }
function NewPen($brush, $width) {
  $pen = New-Object Windows.Media.Pen($brush, [double]$width)
  $pen.StartLineCap = 'Round'; $pen.EndLineCap = 'Round'; $pen.LineJoin = 'Round'
  $pen
}

function Render([int]$n) {
  $p = Spec $n
  $visual = New-Object Windows.Media.DrawingVisual
  $g = $visual.RenderOpen()

  # 角丸の白い下地と薄い枠
  $r = $n * $radius
  $g.DrawRoundedRectangle([Windows.Media.Brushes]::White, $null, (Box 0 0 $n $n), $r, $r)
  $edge = [Math]::Max(1, $n / 128)
  $border = New-Object Windows.Media.SolidColorBrush ([Windows.Media.Color]::FromArgb(41, 20, 35, 70))
  $inner = [Math]::Max(0, $r - $edge / 2)
  $g.DrawRoundedRectangle($null, (NewPen $border $edge), (Box ($edge/2) ($edge/2) ($n - $edge) ($n - $edge)), $inner, $inner)

  $line = NewPen $blue $p.s
  $b = $p.b
  $back = New-Object Windows.Media.StreamGeometry
  $c = $back.Open()
  $c.BeginFigure((Pt $b[0] $b[1]), $false, $false)
  $c.LineTo((Pt $b[0] ($b[2] - $b[4])), $true, $true)
  $c.ArcTo((Pt ($b[0] + $b[4]) $b[2]), (New-Object Windows.Size([double]$b[4], [double]$b[4])), 0, $false, 'Counterclockwise', $true, $true)
  $c.LineTo((Pt $b[3] $b[2]), $true, $true)
  $c.Close()
  $g.DrawGeometry($null, $line, $back)

  $f = $p.f
  $g.DrawRoundedRectangle($null, $line, (Box $f[0] $f[1] ($f[2] - $f[0]) ($f[3] - $f[1])), $f[4], $f[4])

  if ($p.px) {
    foreach ($q in $p.px) { $g.DrawRectangle($blue, $null, (Box $q[0] $q[1] $q[2] $q[3])) }
  } else {
    $a = $p.a; $h = $p.h
    $g.DrawRectangle($blue, $null, (Box $a[0] ($a[2] - $a[3]/2) ($a[1] - $a[0]) $a[3]))
    $head = New-Object Windows.Media.StreamGeometry
    $c = $head.Open()
    $c.BeginFigure((Pt $h[0] ($a[2] - $h[2])), $true, $true)
    $c.LineTo((Pt $h[1] $a[2]), $true, $true)
    $c.LineTo((Pt $h[0] ($a[2] + $h[2])), $true, $true)
    $c.Close()
    $headPen = if ($n -ge 40) { NewPen $blue ($p.s * 0.4) } else { $null }
    $g.DrawGeometry($blue, $headPen, $head)
  }
  $g.Close()

  $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap($n, $n, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
  $bitmap.Render($visual)
  New-Object Windows.Media.Imaging.FormatConvertedBitmap($bitmap, [Windows.Media.PixelFormats]::Bgra32, $null, 0)
}

# 48 以下は 32bit BMP、64 以上は PNG で格納する
function Entry([int]$n) {
  $image = Render $n
  $stream = New-Object IO.MemoryStream
  if ($n -ge 64) {
    $png = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
    $png.Save($stream)
  } else {
    $stride = $n * 4
    $pixels = New-Object byte[] ($stride * $n)
    $image.CopyPixels($pixels, $stride, 0)
    $w = New-Object IO.BinaryWriter($stream)
    $w.Write([int]40); $w.Write([int]$n); $w.Write([int]($n * 2)); $w.Write([int16]1); $w.Write([int16]32)
    foreach ($i in 1..6) { $w.Write([int]0) }
    for ($y = $n - 1; $y -ge 0; $y--) { $w.Write($pixels, $y * $stride, $stride) }
    $mask = New-Object byte[] ([Math]::Floor(($n + 31) / 32) * 4 * $n)   # 透過はアルファで指定
    $w.Write($mask)
    $w.Flush()
  }
  , $stream.ToArray()
}

$images = foreach ($n in $sizes) { , (Entry $n) }
$file = [IO.File]::Create((Join-Path $PSScriptRoot 'app.ico'))
$out = New-Object IO.BinaryWriter($file)
$out.Write([int16]0); $out.Write([int16]1); $out.Write([int16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
  $dim = [byte]($sizes[$i] % 256)
  $out.Write($dim); $out.Write($dim); $out.Write([byte]0); $out.Write([byte]0)
  $out.Write([int16]1); $out.Write([int16]32); $out.Write([int]$images[$i].Length); $out.Write([int]$offset)
  $offset += $images[$i].Length
}
foreach ($data in $images) { $out.Write([byte[]]$data) }
$out.Close()
"app.ico: $($sizes.Count) cỡ"
