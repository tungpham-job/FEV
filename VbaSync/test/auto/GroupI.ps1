# Test tự động nhóm I: Sync nhận .xls / .doc (giai đoạn 1: chỉ Export) - xem docs/spec/legacy-formats.md
# Chạy:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupI.ps1 [-Exe <VbaSync.exe>] [-Xls <file .xls mẫu>] [-Doc <file .doc mẫu>] [-Only T-I01]
# AN TOÀN: chỉ dùng BẢN SAO trong thư mục tạm; máy đang có EXCEL/WINWORD của người dùng thì các test cần Office bị SKIP;
#          chỉ dừng đúng PID do test tạo mà không tự thoát; không đổi cài đặt Office.
param([string]$Exe = '', [string]$Xls = '', [string]$Doc = '', [string[]]$Only = @())
$ErrorActionPreference = 'Stop'
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot '..\..\src\VbaSync\bin\Debug\net48\VbaSync.exe' }
$Exe = (Resolve-Path $Exe).Path
$samples = Join-Path $PSScriptRoot '..\samples'
if (-not $Xls) { $x = Get-ChildItem $samples -File | Where-Object { $_.Extension -eq '.xls' } | Select-Object -First 1; if ($x) { $Xls = $x.FullName } }
if (-not $Doc) { $Doc = Join-Path $samples '010.doc' }
$Docm = Join-Path $samples '010.docm'
$null = [Reflection.Assembly]::LoadWithPartialName('System.Windows.Forms')
$asm = [Reflection.Assembly]::LoadFrom($Exe)
$BF = [Reflection.BindingFlags]'Static,Public,NonPublic'
function Get-T([string]$name) { $asm.GetTypes() | Where-Object { $_.Name -eq $name } | Select-Object -First 1 }
function Call([string]$type, [string]$method, [object[]]$a = @()) {
    $t = Get-T $type
    $m = $t.GetMethods($BF) | Where-Object { $_.Name -eq $method -and $_.GetParameters().Count -eq $a.Count } | Select-Object -First 1
    if (-not $m) { throw "Không thấy $type.$method ($($a.Count) tham số)" }
    $b = New-Object object[] $a.Count
    for ($i = 0; $i -lt $a.Count; $i++) { $v = $a[$i]; if ($v -is [psobject]) { $v = $v.PSObject.BaseObject }; $b[$i] = $v }
    try { return , $m.Invoke($null, $b) } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; throw $e }
}
function Val($r) { , $r }
function Info([string]$s) { Write-Host ("        " + $s) -ForegroundColor DarkGray }
$NoMsg = [Action[string]] { param($m) }
$Tmp = Join-Path ([IO.Path]::GetTempPath()) ('vbasync_autotestI_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $Tmp | Out-Null
$AppDir = Val (Call 'AppData' 'get_Dir')
$AppSnap = @{}
Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | ForEach-Object { $AppSnap[$_.Name] = [IO.File]::ReadAllBytes($_.FullName) }
function Office-Pids { @(Get-Process -Name WINWORD, EXCEL -ErrorAction SilentlyContinue | ForEach-Object { $_.Id }) }
$PidsBefore = Office-Pids
$UserOffice = $PidsBefore.Count -gt 0
function New-OfficePids { @(Office-Pids | Where-Object { $PidsBefore -notcontains $_ }) }
function Wait-OfficeGone([int]$secs = 15) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ((New-OfficePids).Count -gt 0 -and $sw.Elapsed.TotalSeconds -lt $secs) { Start-Sleep -Milliseconds 300 }
    $n = @(New-OfficePids); $n | ForEach-Object { Stop-Process -Id $_ -Force -ErrorAction SilentlyContinue }; $n.Count
}
function New-Copy([string]$src, [string]$tag, [string]$name = '') {
    $d = Join-Path $Tmp $tag; New-Item -ItemType Directory $d -Force | Out-Null
    if (-not $name) { $name = Split-Path $src -Leaf }
    $f = Join-Path $d $name; Copy-Item $src $f; $f
}
function Dir-Hashes([string]$d) { $h = @{}; Get-ChildItem $d -File -Recurse | ForEach-Object { $h[$_.Name] = (Get-FileHash $_.FullName).Hash }; $h }
function Export-To([object]$host_, [string]$file, [string]$outDir, [string]$tmp) {
    $comps = $host_.Export($file, $tmp, $NoMsg, $null, $null)
    $plan = Val (Call 'ExportService' 'Prepare' @($file, $tmp, $outDir, $comps))
    $null = Call 'ExportService' 'Commit' @($plan)
    $comps
}
$Results = New-Object Collections.Generic.List[object]
function Test([string]$id, [string]$name, [bool]$needOffice, [scriptblock]$body) {
    if ($Only.Count -gt 0 -and ($Only -notcontains $id)) { return }
    $status = 'PASS'; $detail = ''
    try {
        if ($needOffice -and $UserOffice) { $r = 'SKIP: máy đang có Excel/Word của người dùng, không chạy để khỏi đụng tới' }
        else { $r = & $body }
        if ($r -is [string] -and $r.StartsWith('SKIP')) { $status = 'SKIP'; $detail = $r.Substring(4).Trim(' :') }
        elseif ($r -is [string] -and $r.Length -gt 0) { $status = 'FAIL'; $detail = $r }
    } catch { $status = 'ERROR'; $detail = $_.Exception.Message + ' @ dòng ' + $_.InvocationInfo.ScriptLineNumber + ': ' + $_.InvocationInfo.Line.Trim() }
    $Results.Add([pscustomobject]@{ Id = $id; Ten = $name; KetQua = $status; ChiTiet = $detail })
    $color = @{ PASS = 'Green'; FAIL = 'Red'; ERROR = 'Magenta'; SKIP = 'Yellow' }[$status]
    Write-Host ("[{0}] {1} {2}" -f $status, $id, $name) -ForegroundColor $color
    if ($detail) { Write-Host ("        " + $detail) -ForegroundColor DarkGray }
}
function Sync-Accept([string]$path) {
    $p = Val (Call 'DropPlanner' 'ForSync' @(, [string[]]@($path)))
    [bool]$p.Accept
}

# ===== T-I01: cổng kéo thả Sync =====
Test 'T-I01' 'Cổng kéo thả Sync: nhận .xls/.doc/.docm/.xlsm, từ chối .docx/.xlsx/file tạm ~$' $false {
    $msg = @()
    $mk = { param($name) $f = Join-Path $Tmp $name; [IO.File]::WriteAllBytes($f, [byte[]](1, 2, 3)); $f }
    foreach ($n in 'a.xls', 'a.doc', 'a.docm', 'a.dotm', 'a.xlsm', 'a.xlam') { if (-not (Sync-Accept (& $mk $n))) { $msg += "$n phải được nhận" } }
    foreach ($n in 'a.docx', 'a.dotx', 'a.xlsx', '~$a.xls', '~$a.doc', 'a.txt') { if (Sync-Accept (& $mk $n)) { $msg += "$n phải bị từ chối" } }
    $msg -join '; '
}

# ===== T-I02/T-I03: Export .xls và .doc =====
$script:Done = @{}
foreach ($case in @(
    @{ Id = 'T-I02'; Ext = '.xls'; Src = $Xls; Prog = 'EXCEL'; HostType = 'ExcelHost'; Min = 5 },
    @{ Id = 'T-I03'; Ext = '.doc'; Src = $Doc; Prog = 'WINWORD'; HostType = 'WordHost'; Min = 5 })) {
    $c = $case
    Test $c.Id ("Export bản sao $($c.Ext): đủ component, hai lần giống nhau, file gốc không đổi, Office tự đóng") $true {
        if (-not $c.Src -or -not (Test-Path $c.Src)) { return "SKIP: không thấy file mẫu $($c.Ext)" }
        $f = New-Copy $c.Src ($c.Id) ; $h0 = (Get-FileHash $f).Hash
        $dir = Split-Path $f
        $o1 = Join-Path $dir 'code1'; $o2 = Join-Path $dir 'code2'; New-Item -ItemType Directory $o1, $o2 | Out-Null
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $comps = Export-To ([Activator]::CreateInstance((Get-T $c.HostType))) $f $o1 (Join-Path $dir 't1')
        $secs1 = [Math]::Round($sw.Elapsed.TotalSeconds, 1); $left1 = Wait-OfficeGone
        $null = Export-To ([Activator]::CreateInstance((Get-T $c.HostType))) $f $o2 (Join-Path $dir 't2')
        $left2 = Wait-OfficeGone
        $cd1 = [string](Call 'ExportService' 'CodeDirOf' @($o1)); $cd2 = [string](Call 'ExportService' 'CodeDirOf' @($o2)); $a = Dir-Hashes $cd1; $b = Dir-Hashes $cd2
        $diff = @($a.Keys | Where-Object { $_ -notlike '*.frx' -and $b[$_] -ne $a[$_] })
        $text = @($a.Keys | Where-Object { $_ -match '\.(bas|cls|frm)$' })
        $types = ($comps | Group-Object { $_.TypeName } | ForEach-Object { "$($_.Name)=$($_.Count)" }) -join ' '
        Info ("$secs1 giây, $($comps.Count) component ($types), $($text.Count) file text; hai lần khác nhau: $($diff.Count)")
        $frm = @($a.Keys | Where-Object { $_ -like '*.frm' }); $frxMissing = @($frm | Where-Object { -not $a.ContainsKey(($_ -replace '\.frm$', '.frx')) })
        $nonAscii = @($a.Keys | Where-Object { $_ -match '[^\x00-\x7F]' })
        if ($nonAscii.Count) { Info ("tên chữ Nhật/không ASCII: " + ($nonAscii -join ', ')) }
        $msg = @()
        if ($comps.Count -lt $c.Min) { $msg += "chỉ $($comps.Count) component" }
        if ($text.Count -ne $comps.Count) { $msg += "số file text $($text.Count) ≠ số component $($comps.Count)" }
        if ($diff.Count) { $msg += "hai lần Export khác nhau: $($diff -join ', ')" }
        if ($frxMissing.Count) { $msg += "thiếu .frx: $($frxMissing -join ', ')" }
        if ((Get-FileHash $f).Hash -ne $h0) { $msg += 'file gốc (bản sao) bị đổi sau Export' }
        $extra = @(Get-ChildItem $dir -Recurse -File | Where-Object { $_.Extension -in '.xlsm', '.docm', '.xlsx', '.docx' })
        if ($extra.Count) { $msg += "sinh file ngoài ý muốn: $(($extra | ForEach-Object Name) -join ', ')" }
        if ($left1 + $left2 -gt 0) { $msg += "sót $($left1 + $left2) tiến trình Office (đã dừng bằng PID)" }
        $script:Done[$c.Id] = $f
        $msg -join '; '
    }.GetNewClosure()
}

# ===== T-I04: Export .docm/.xlsm vẫn chạy (hồi quy) =====
Test 'T-I04' 'Hồi quy: Export .docm vẫn đạt' $true {
    if (-not (Test-Path $Docm)) { return 'SKIP: không thấy 010.docm' }
    $f = New-Copy $Docm 'i04'; $dir = Split-Path $f; $o = Join-Path $dir 'code'; New-Item -ItemType Directory $o | Out-Null
    $comps = Export-To ([Activator]::CreateInstance((Get-T 'WordHost'))) $f $o (Join-Path $dir 't')
    $left = Wait-OfficeGone
    Info "$($comps.Count) component"
    $msg = @(); if ($comps.Count -ne 14) { $msg += "kỳ vọng 14 component, được $($comps.Count)" }; if ($left) { $msg += "sót $left tiến trình" }
    $msg -join '; '
}

# ===== T-I05: chuỗi Nhật có đủ =====
Test 'T-I05' 'Loc: chuỗi mới có bản dịch Nhật' $false {
    $ls = Get-T 'Loc'; $msg = @()
    foreach ($k in 'Chỉ nhận .xlsm · .xlam · .xls · .docm · .dotm · .doc · .dvb', 'File Excel có VBA (.xlsm, .xlam, .xls)', 'File Word có VBA (.docm, .dotm, .doc)', 'Lưu ý: file .xls/.doc sẽ được Excel/Word lưu lại toàn bộ, kích thước file có thể thay đổi (file .doc có thể lớn hơn). Nội dung và định dạng không đổi.') {
        $found = $false
        foreach ($m in $ls.GetMethods($BF)) { if ($m.Name -eq 'Has' -and $m.GetParameters().Count -eq 1) { $found = [bool]$m.Invoke($null, @($k)); break } }
        if (-not $found) { $src = Get-Content (Join-Path $PSScriptRoot '..\..\src\VbaSync\Core\Loc.vb') -Raw -Encoding UTF8; if ($src.Contains('Add("' + $k + '"')) { $found = $true } }
        if (-not $found) { $msg += "thiếu: $k" }
    }
    $msg -join '; '
}

# ===== kiểm tra sau khi chạy =====
Test 'T-I99' 'Sau khi chạy: không sót Office của test, %APPDATA%\VbaSync không đổi' $false {
    $msg = @(); $left = Wait-OfficeGone 5; if ($left) { $msg += "sót $left tiến trình" }
    foreach ($n in $AppSnap.Keys) { if ($n -eq 'vbasync.log') { continue }; $p = Join-Path $AppDir $n; if (-not (Test-Path $p) -or -not [Linq.Enumerable]::SequenceEqual([IO.File]::ReadAllBytes($p), $AppSnap[$n])) { $msg += "AppData đổi: $n" } }
    $msg -join '; '
}

$csv = Join-Path $PSScriptRoot 'GroupI.result.csv'
$Results | Export-Csv $csv -NoTypeInformation -Encoding UTF8
Write-Host ''
Write-Host ("Tổng: PASS={0} FAIL={1} ERROR={2} SKIP={3}" -f @($Results | Where-Object KetQua -eq 'PASS').Count, @($Results | Where-Object KetQua -eq 'FAIL').Count, @($Results | Where-Object KetQua -eq 'ERROR').Count, @($Results | Where-Object KetQua -eq 'SKIP').Count)
Remove-Item $Tmp -Recurse -Force -ErrorAction SilentlyContinue
