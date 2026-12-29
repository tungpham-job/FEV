# Vẽ lại các cỡ nhỏ (16–48 px) của icon ứng dụng cho khớp điểm ảnh, giữ nguyên ảnh 64 và 256 px của app.ico.
# Thu nhỏ từ ảnh 256 px làm viền và chữ "PDF" rơi vào giữa hai điểm ảnh, thành vệt mờ: ở đây mỗi cỡ được vẽ riêng,
# cạnh thẳng nằm đúng mép điểm ảnh, chữ "PDF" ở cỡ nhỏ dùng chữ vẽ bằng từng điểm ảnh.
# Chạy: powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1   (ghi đè src\PdfUtility\Assets\app.ico)
param([string]$Icon = (Join-Path $PSScriptRoot '..\src\PdfUtility\Assets\app.ico'), [string]$Preview = '')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName PresentationCore

# Màu và kích thước đo từ ảnh 256 px gốc
$blue = [System.Drawing.Color]::FromArgb(255, 31, 78, 140)
$red = [System.Drawing.Color]::FromArgb(255, 198, 40, 40)
$white = [System.Drawing.Color]::White

# Chữ vẽ bằng điểm ảnh: cao 5 (nét 1) và cao 7 (nét 2)
$font5 = @{ P = @('111', '101', '111', '100', '100'); D = @('110', '101', '101', '101', '110'); F = @('111', '100', '110', '100', '100') }
$font7 = @{
    P = @('11110', '11011', '11011', '11110', '11000', '11000', '11000')
    D = @('11110', '11011', '11011', '11011', '11011', '11011', '11110')
    F = @('11111', '11000', '11000', '11110', '11000', '11000', '11000')
}

function New-Frame([int]$n) {
    $s = $n / 256.0
    $left = [Math]::Round(34 * $s); $top = [Math]::Round(10 * $s); $right = [Math]::Round(223 * $s); $bottom = [Math]::Round(247 * $s)
    $line = [Math]::Max(1, [Math]::Round(13 * $s)); $corner = [Math]::Max(3, [Math]::Round(60 * $s))
    $bx0 = [Math]::Round(17 * $s); $bx1 = [Math]::Round(192 * $s); $by0 = [Math]::Round(121 * $s); $by1 = [Math]::Round(200 * $s)
    $font = if ($n -lt 20) { $null } elseif ($n -lt 30) { $font5 } elseif ($n -lt 40) { $font7 } else { 'ttf' }
    $glyphH = if ($font -eq $font5) { 5 } elseif ($font -eq $font7) { 7 } else { 0 }
    # Dải đỏ đủ cao cho chữ, chừa ít nhất 1 điểm ảnh trên và dưới
    if ($glyphH -gt 0 -and ($by1 - $by0) -lt $glyphH + 2) { $by1 = $by0 + $glyphH + 2 }
    $fold = $right - $corner - $top
    $inset = $line * [Math]::Sqrt(2)
    $bmp = New-Object System.Drawing.Bitmap $n, $n, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    # Biến PowerShell không phân biệt hoa thường: đặt tên khác hẳn nhau ($right / $mixR…). Lấy mẫu 4 x 4 trong mỗi điểm ảnh: cạnh thẳng nằm trên mép điểm ảnh nên sắc, chỉ cạnh chéo của góc gấp có khử răng cưa
    for ($y = 0; $y -lt $n; $y++) {
        for ($x = 0; $x -lt $n; $x++) {
            $cb = 0; $cw = 0; $cr = 0
            for ($j = 0; $j -lt 4; $j++) {
                for ($i = 0; $i -lt 4; $i++) {
                    $px = $x + ($i + 0.5) / 4; $py = $y + ($j + 0.5) / 4
                    if ($px -ge $bx0 -and $px -lt $bx1 -and $py -ge $by0 -and $py -lt $by1) { $cr++; continue }
                    $inDoc = $px -ge $left -and $px -lt $right -and $py -ge $top -and $py -lt $bottom -and ($px - $py) -le $fold
                    if (-not $inDoc) { continue }
                    $inInner = $px -ge $left + $line -and $px -lt $right - $line -and $py -ge $top + $line -and $py -lt $bottom - $line -and ($px - $py) -le $fold - $inset
                    if ($inInner) { $cw++ } else { $cb++ }
                }
            }
            $total = $cb + $cw + $cr
            if ($total -eq 0) { continue }
            $mixR = ($cb * $blue.R + $cw * 255 + $cr * $red.R) / $total
            $mixG = ($cb * $blue.G + $cw * 255 + $cr * $red.G) / $total
            $mixB = ($cb * $blue.B + $cw * 255 + $cr * $red.B) / $total
            $bmp.SetPixel($x, $y, [System.Drawing.Color]::FromArgb([int]($total * 255 / 16), [int]$mixR, [int]$mixG, [int]$mixB))
        }
    }
    if ($font -is [hashtable]) {
        $w = $font.P[0].Length; $gap = 1
        $width = 3 * $w + 2 * $gap
        $x0 = $bx0 + [Math]::Floor(($bx1 - $bx0 - $width) / 2); $y0 = $by0 + [Math]::Floor(($by1 - $by0 - $glyphH) / 2)
        $k = 0
        foreach ($ch in 'P', 'D', 'F') {
            for ($j = 0; $j -lt $glyphH; $j++) {
                for ($i = 0; $i -lt $w; $i++) { if ($font[$ch][$j][$i] -eq '1') { $bmp.SetPixel($x0 + $k * ($w + $gap) + $i, $y0 + $j, $white) } }
            }
            $k++
        }
    }
    elseif ($font -eq 'ttf') {
        $gfx = [System.Drawing.Graphics]::FromImage($bmp)
        $gfx.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $em = ($by1 - $by0) * 0.78
        $f = New-Object System.Drawing.Font('Segoe UI', [single]$em, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
        $fmt = New-Object System.Drawing.StringFormat; $fmt.Alignment = 'Center'; $fmt.LineAlignment = 'Center'
        $gfx.DrawString('PDF', $f, [System.Drawing.Brushes]::White, (New-Object System.Drawing.RectangleF($bx0, ($by0 + 0.5), ($bx1 - $bx0), ($by1 - $by0))), $fmt)
        $gfx.Dispose(); $f.Dispose()
    }
    return $bmp
}

function Get-Png([System.Drawing.Bitmap]$bmp) {
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return , $ms.ToArray()
}

# Giữ ảnh lớn của icon cũ
$frames = @{}
$stream = [IO.File]::OpenRead($Icon)
$decoder = [System.Windows.Media.Imaging.BitmapDecoder]::Create($stream, 'PreservePixelFormat', 'OnLoad')
$stream.Close()
foreach ($old in $decoder.Frames) {
    if ($old.PixelWidth -lt 64) { continue }
    $encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($old))
    $ms = New-Object IO.MemoryStream; $encoder.Save($ms)
    $frames[[int]$old.PixelWidth] = $ms.ToArray()
}
# 20, 30, 36, 40: cỡ Windows dùng khi màn hình 125% / 150%, có sẵn thì không phải co giãn
$small = @{}
foreach ($n in 16, 20, 24, 30, 32, 36, 40, 48) { $small[$n] = New-Frame $n; $frames[$n] = Get-Png $small[$n] }

# Ghi file .ico (ảnh PNG bên trong, Windows Vista trở lên đọc được)
$sizes = @($frames.Keys | Sort-Object)
$out = New-Object IO.MemoryStream
$wr = New-Object IO.BinaryWriter $out
$wr.Write([uint16]0); $wr.Write([uint16]1); $wr.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
foreach ($n in $sizes) {
    $data = $frames[$n]
    $dim = if ($n -ge 256) { 0 } else { $n }
    $wr.Write([byte]$dim); $wr.Write([byte]$dim); $wr.Write([byte]0); $wr.Write([byte]0)
    $wr.Write([uint16]1); $wr.Write([uint16]32); $wr.Write([uint32]$data.Length); $wr.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($n in $sizes) { $wr.Write([byte[]]$frames[$n]) }
$wr.Flush()
[IO.File]::WriteAllBytes($Icon, $out.ToArray())
"Đã ghi $Icon : $($sizes -join ', ') px"

# Ảnh xem trước: các cỡ nhỏ phóng to bằng điểm ảnh rõ
if ($Preview) {
    $sheet = New-Object System.Drawing.Bitmap 1500, 420
    $g = [System.Drawing.Graphics]::FromImage($sheet)
    $g.Clear([System.Drawing.Color]::FromArgb(238, 240, 244))
    $g.InterpolationMode = 'NearestNeighbor'; $g.PixelOffsetMode = 'Half'
    $x = 10
    foreach ($n in 16, 20, 24, 30, 32, 36, 40, 48) { $k = [Math]::Floor(300 / $n); $g.DrawImage($small[$n], $x, 10, $n * $k, $n * $k); $x += $n * $k + 14 }
    $x = 10
    foreach ($n in 16, 20, 24, 30, 32, 36, 40, 48) { $g.DrawImage($small[$n], $x, 340, $n, $n); $x += $n + 20 }
    $g.Dispose(); $sheet.Save($Preview); $sheet.Dispose()
}
foreach ($b in $small.Values) { $b.Dispose() }
