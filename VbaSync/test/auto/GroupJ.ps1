# Test tự động nhóm J: Import/Khôi phục cho .xls và .doc (giai đoạn 2) - xem docs/spec/legacy-formats.md
# Chạy:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupJ.ps1 [-Exe <VbaSync.exe>] [-Xls <file .xls mẫu>] [-Doc <file .doc mẫu>] [-Only T-J01]
# Gọi ExcelHost/WordHost thật qua reflection (cùng đường chạy với nút Import của tab Sync).
# AN TOÀN:
#  - Chỉ dùng BẢN SAO trong thư mục tạm; file mẫu gốc không bao giờ bị mở để ghi.
#  - Máy đang có EXCEL/WINWORD của người dùng thì TOÀN BỘ nhóm SKIP. Chỉ dừng đúng PID do test tạo mà không tự thoát.
#  - Không đổi Trust Center hay bất kỳ cài đặt Office nào. %APPDATA%\VbaSync được kiểm lại ở cuối.
param([string]$Exe = '', [string]$Xls = '', [string]$Doc = '', [string[]]$Only = @())
$ErrorActionPreference = 'Stop'
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot '..\..\src\VbaSync\bin\Debug\net48\VbaSync.exe' }
$Exe = (Resolve-Path $Exe).Path
$samples = Join-Path $PSScriptRoot '..\samples'
if (-not $Xls) { $x = Get-ChildItem $samples -File | Where-Object { $_.Extension -eq '.xls' } | Select-Object -First 1; if ($x) { $Xls = $x.FullName } }
if (-not $Doc) { $Doc = Join-Path $samples '010.doc' }

Add-Type -TypeDefinition @'
using System; using System.Threading;
public class RunHolder { public volatile bool Done; public string Error; public string Result; }
public static class ImpRun {
  public static RunHolder Import(object host, Type cancelType, object cancel, string file, string work, object items) {
    var h = new RunHolder();
    var t = new Thread(() => {
      try {
        cancelType.GetProperty("Current", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).SetValue(null, cancel, null);
        Action<string> prog = s => { };
        var r = host.GetType().GetMethod("Import").Invoke(host, new object[] { file, work, items, prog, null, null });
        h.Result = "OK " + r;
      } catch (Exception e) { var b = e.GetBaseException(); h.Error = b.GetType().Name + ": " + b.Message; }
      finally { h.Done = true; }
    });
    t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
    return h;
  }
}
'@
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
function Pump([int]$ms) { $e = [Diagnostics.Stopwatch]::StartNew(); while ($e.ElapsedMilliseconds -lt $ms) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 } }
$NoMsg = [Action[string]] { param($m) }
$cp932 = [Text.Encoding]::GetEncoding(932)
$Tmp = Join-Path ([IO.Path]::GetTempPath()) ('vbasync_autotestJ_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $Tmp | Out-Null
$AppDir = Val (Call 'AppData' 'get_Dir')
$AppSnap = @{}
Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | ForEach-Object { $AppSnap[$_.Name] = [IO.File]::ReadAllBytes($_.FullName) }
function Office-Pids { @(Get-Process -Name WINWORD, EXCEL -ErrorAction SilentlyContinue | ForEach-Object { $_.Id }) }
$PidsBefore = Office-Pids
$UserOffice = $PidsBefore.Count -gt 0
function New-OfficePids { @(Office-Pids | Where-Object { $PidsBefore -notcontains $_ }) }
function Wait-OfficeGone([int]$secs = 20) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ((New-OfficePids).Count -gt 0 -and $sw.Elapsed.TotalSeconds -lt $secs) { Start-Sleep -Milliseconds 300 }
    $n = @(New-OfficePids); $n | ForEach-Object { Stop-Process -Id $_ -Force -ErrorAction SilentlyContinue }; $n.Count
}
function New-Copy([string]$src, [string]$tag) {
    $d = Join-Path $Tmp $tag; New-Item -ItemType Directory $d -Force | Out-Null
    $f = Join-Path $d (Split-Path $src -Leaf); Copy-Item $src $f; $f
}
function New-HostObj([string]$t) { $ty = Get-T $t; if (-not $ty) { throw "Không thấy kiểu [$t]" }; [Activator]::CreateInstance([Type]$ty) }
function Text-Hashes([string]$d) { $h = @{}; $sha = [Security.Cryptography.SHA256]::Create(); Get-ChildItem $d -File | Where-Object { $_.Extension -in '.bas', '.cls', '.frm' } | ForEach-Object { $tx = ([IO.File]::ReadAllText($_.FullName, $cp932) -replace "`r`n", "`n" -replace '\n{2,}', "`n" -replace '\n+$', ''); $h[$_.Name] = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($tx))) }; $h }
function Is-OleHeader([string]$f) { $b = [IO.File]::ReadAllBytes($f); ($b.Length -gt 8) -and $b[0] -eq 0xD0 -and $b[1] -eq 0xCF -and $b[2] -eq 0x11 -and $b[3] -eq 0xE0 }
# Export file vào thư mục root (như nút Export), trả về @{ Root; Code; Comps }
function Do-Export([string]$hostType, [string]$file, [string]$root, [string]$tmp) {
    New-Item -ItemType Directory $root -Force | Out-Null
    $comps = (New-HostObj $hostType).Export($file, $tmp, $NoMsg, $null, $null)
    $plan = Val (Call 'ExportService' 'Prepare' @($file, $tmp, $root, $comps))
    $null = Call 'ExportService' 'Commit' @($plan)
    $left = Wait-OfficeGone
    @{ Root = $root; Code = [string](Call 'ExportService' 'CodeDirOf' @($root)); Comps = $comps; Left = $left }
}
# Sửa file text trong thư mục code (CP932) rồi dựng kế hoạch Import cho đúng file đó
function Prep-Import([string]$root, [string]$code, [string]$fileName, [string]$append, [string]$tag) {
    $p = Join-Path $code $fileName
    if ($append) { [IO.File]::WriteAllText($p, ([IO.File]::ReadAllText($p, $cp932) + $append), $cp932) }
    $entries = Val (Call 'ExportService' 'LoadEntries' @($root))
    foreach ($e in $entries) { $e.Checked = ($e.Name -eq $fileName) }
    Val (Call 'ImportService' 'Prepare' @($root, $entries, (Join-Path $Tmp $tag)))
}
$Fmts = @(
    @{ N = 'xls'; Src = $Xls; Host = 'ExcelHost'; Prog = 'EXCEL' },
    @{ N = 'doc'; Src = $Doc; Host = 'WordHost'; Prog = 'WINWORD' })
$Results = New-Object Collections.Generic.List[object]
function Test([string]$id, [string]$name, [scriptblock]$body) {
    if ($Only.Count -gt 0 -and ($Only -notcontains $id)) { return }
    $status = 'PASS'; $detail = ''
    try {
        if ($UserOffice) { $r = 'SKIP: máy đang có Excel/Word của người dùng, không chạy để khỏi đụng tới' }
        else { $r = & $body }
        if ($r -is [string] -and $r.StartsWith('SKIP')) { $status = 'SKIP'; $detail = $r.Substring(4).Trim(' :') }
        elseif ($r -is [string] -and $r.Length -gt 0) { $status = 'FAIL'; $detail = $r }
    } catch { $status = 'ERROR'; $detail = $_.Exception.Message + ' @ dòng ' + $_.InvocationInfo.ScriptLineNumber + ': ' + $_.InvocationInfo.Line.Trim() }
    $Results.Add([pscustomobject]@{ Id = $id; Ten = $name; KetQua = $status; ChiTiet = $detail })
    $color = @{ PASS = 'Green'; FAIL = 'Red'; ERROR = 'Magenta'; SKIP = 'Yellow' }[$status]
    Write-Host ("[{0}] {1} {2}" -f $status, $id, $name) -ForegroundColor $color
    if ($detail) { Write-Host ("        " + $detail) -ForegroundColor DarkGray }
}
function Each-Fmt([scriptblock]$body) {
    $msg = @()
    foreach ($Fm in $Fmts) {
        if (-not $Fm.Src -or -not (Test-Path $Fm.Src)) { $msg += "$($Fm.N): SKIP không thấy file mẫu"; continue }
        $r = & $body $Fm
        if ($r) { $msg += "$($Fm.N): $r" }
    }
    $msg -join ' || '
}
$script:Orig = @{}   # N -> @{ File; Hash; Root; Code; Comps; Hashes }
function Get-Base($Fm) {
    if ($script:Orig.ContainsKey($Fm.N)) { return $script:Orig[$Fm.N] }
    $f = New-Copy $Fm.Src ('base_' + $Fm.N); $root = Join-Path (Split-Path $f) 'code'
    $e = Do-Export $Fm.Host $f $root (Join-Path (Split-Path $f) 't')
    $o = @{ File = $f; Hash = (Get-FileHash $f).Hash; Root = $root; Code = $e.Code; Comps = $e.Comps; Hashes = (Text-Hashes $e.Code); Size = (Get-Item $f).Length }
    $script:Orig[$Fm.N] = $o; $o
}
function Copy-Code([string]$root, [string]$tag) { $d = Join-Path $Tmp $tag; New-Item -ItemType Directory $d -Force | Out-Null; Copy-Item (Join-Path $root '*') $d -Recurse -Force -Container; $d }
function Pick([hashtable]$o, [string]$ext) { (Get-ChildItem $o.Code -File | Where-Object { $_.Extension -eq $ext } | Select-Object -First 1).Name }

# ===== T-J01: Import cơ bản, toàn vẹn file nhị phân, chữ Nhật =====
$script:Mod = @{}
Test 'T-J01' 'Import vào bản sao .xls/.doc: đúng định dạng cũ (OLE), compile OK, chỉ module sửa đổi, chữ Nhật còn' {
    Each-Fmt { param($Fm)
        $o = Get-Base $Fm
        $work = Copy-Code $o.Root ('j01_' + $Fm.N)
        $code = [string](Call 'ExportService' 'CodeDirOf' @($work)); $bas = Pick @{ Code = $code } '.bas'
        $mark = "`r`nPublic Function VbaSyncJ01() As String`r`n    ' 日本語テスト 表示`r`n    VbaSyncJ01 = ""J01""`r`nEnd Function`r`n"
        $plan = Prep-Import $work $code $bas $mark ('j01p_' + $Fm.N)
        if ($plan.Problems.Count -gt 0) { return 'Prepare báo lỗi: ' + ($plan.Problems -join ' | ') }
        $h = New-HostObj $Fm.Host; $sw = [Diagnostics.Stopwatch]::StartNew()
        $mod = $h.Import($o.File, (Join-Path $Tmp ('j01w_' + $Fm.N)), $plan.Items, $NoMsg, $null, $null)
        $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1); $cr = $h.LastCompile; $left = Wait-OfficeGone
        $m = @()
        if (-not (Test-Path $mod)) { return 'Import không trả file' }
        if ([IO.Path]::GetExtension($mod).ToLower() -ne ('.' + $Fm.N)) { $m += "đuôi bản import là $([IO.Path]::GetExtension($mod)), phải là .$($Fm.N)" }
        if (-not (Is-OleHeader $mod)) { $m += 'bản import không còn là định dạng OLE cũ (đã bị đổi định dạng?)' }
        if ((Get-FileHash $o.File).Hash -ne $o.Hash) { $m += 'file gốc bị ghi' }
        if (-not $cr -or -not $cr.Ran) { $m += 'compile chưa chạy' } elseif ($cr.HasError) { $m += "compile lỗi: $($cr.Message)" }
        if ($left) { $m += "sót $left tiến trình Office" }
        $e2 = Do-Export $Fm.Host $mod (Join-Path $Tmp ('j01x_' + $Fm.N)) (Join-Path $Tmp ('j01xt_' + $Fm.N))
        $h2 = Text-Hashes $e2.Code
        $txt = [IO.File]::ReadAllText((Join-Path $e2.Code $bas), $cp932)
        if ($txt -notmatch 'VbaSyncJ01') { $m += 'Export lại không thấy hàm mới' }
        if ($txt -notmatch '日本語テスト') { $m += 'chữ Nhật trong comment bị mất hoặc vỡ' }
        $diff = @($o.Hashes.Keys | Where-Object { $_ -ne $bas -and $h2[$_] -ne $o.Hashes[$_] })
        if ($diff.Count) { $m += "module khác bị đổi: $($diff -join ', ')" }
        if ($h2.Count -ne $o.Hashes.Count) { $m += "số component $($h2.Count) ≠ $($o.Hashes.Count)" }
        Info ("$($Fm.N): $secs giây, compile Ran=$($cr.Ran) Err=$($cr.HasError), kích thước $($o.Size) -> $((Get-Item $mod).Length) byte, sửa: $bas")
        $script:Mod[$Fm.N] = @{ File = $mod; Bas = $bas }
        $m -join '; '
    }
}

# ===== T-J02: Compare gốc với bản import (mọi tùy chọn): chỉ module sửa đổi khác =====
Test 'T-J02' 'Compare gốc và bản import (Code, giao diện, nội dung, định dạng, đối tượng): chỉ đúng module sửa đổi khác' {
    Each-Fmt { param($Fm)
        if (-not $script:Mod.ContainsKey($Fm.N)) { return 'SKIP cần T-J01' }
        $o = Get-Base $Fm; $mm = $script:Mod[$Fm.N]
        $opt = (Call 'CompareOptions' 'Defaults' @())[0]
        foreach ($n in 'Layout', 'Values', 'Format', 'Objects', 'DocText', 'DocFormat', 'DocObjects') { $pp = $opt.GetType().GetProperty($n); if ($pp -and $pp.CanWrite) { $pp.SetValue($opt, $true, $null) } }
        $a = New-Copy $o.File ('j02a_' + $Fm.N); $b = New-Copy $mm.File ('j02b_' + $Fm.N)
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $res = Call 'CompareService' 'Run' @($a, $b, $NoMsg, $null, $null, $opt)
        $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1); $left = Wait-OfficeGone
        $diff = @($res | Where-Object { [string]$_.Status -ne 'Same' })
        Info ("$($Fm.N): $($res.Count) mục trong $secs giây; khác: " + (($diff | ForEach-Object { "$($_.Name)=$($_.Status)" }) -join ', '))
        $m = @()
        if ($res.Count -lt 10) { $m += "chỉ $($res.Count) mục, so sánh có vẻ rỗng" }
        $names = @($diff | ForEach-Object { $_.Name })
        if ($names.Count -ne 1 -or $names[0] -ne $mm.Bas) { $m += "kỳ vọng chỉ $($mm.Bas) khác, được: $($names -join ', ')" }
        if ($left) { $m += "sót $left tiến trình Office" }
        $m -join '; '
    }
}

# ===== T-J03: Import UserForm (.frm + .frx) =====
Test 'T-J03' 'Import UserForm: compile OK, chỉ code form đó khác, giao diện .frx không đổi' {
    Each-Fmt { param($Fm)
        $o = Get-Base $Fm
        $work = Copy-Code $o.Root ('j03_' + $Fm.N)
        $code = [string](Call 'ExportService' 'CodeDirOf' @($work)); $frm = Pick @{ Code = $code } '.frm'
        if (-not $frm) { return 'SKIP mẫu không có UserForm' }
        $plan = Prep-Import $work $code $frm "`r`nPublic Sub VbaSyncJ03()`r`n    ' form edit`r`nEnd Sub`r`n" ('j03p_' + $Fm.N)
        if ($plan.Problems.Count -gt 0) { return 'Prepare báo lỗi: ' + ($plan.Problems -join ' | ') }
        $h = New-HostObj $Fm.Host
        $mod = $h.Import($o.File, (Join-Path $Tmp ('j03w_' + $Fm.N)), $plan.Items, $NoMsg, $null, $null)
        $cr = $h.LastCompile; $left = Wait-OfficeGone
        $opt = (Call 'CompareOptions' 'Defaults' @())[0]
        foreach ($n in 'Layout') { $pp = $opt.GetType().GetProperty($n); if ($pp -and $pp.CanWrite) { $pp.SetValue($opt, $true, $null) } }
        $a = New-Copy $o.File ('j03a_' + $Fm.N); $b = New-Copy $mod ('j03b_' + $Fm.N)
        $res = Call 'CompareService' 'Run' @($a, $b, $NoMsg, $null, $null, $opt)
        $left += Wait-OfficeGone
        $diff = @($res | Where-Object { [string]$_.Status -ne 'Same' })
        Info ("$($Fm.N): sửa $frm; khác: " + (($diff | ForEach-Object { "$($_.Name)=$($_.Status)" }) -join ', ') + "; tổng $($res.Count) mục")
        $m = @()
        if (-not $cr -or -not $cr.Ran) { $m += 'compile chưa chạy' } elseif ($cr.HasError) { $m += "compile lỗi: $($cr.Message)" }
        $names = @($diff | ForEach-Object { $_.Name })
        if ($names.Count -ne 1 -or $names[0] -ne $frm) { $m += "kỳ vọng chỉ $frm khác, được: $($names -join ', ')" }
        if ((Get-FileHash $o.File).Hash -ne $o.Hash) { $m += 'file gốc bị ghi' }
        if ($left) { $m += "sót $left tiến trình Office" }
        $m -join '; '
    }
}

# ===== T-J04: lỗi cú pháp =====
Test 'T-J04' 'Import code lỗi cú pháp: compile báo lỗi, file gốc không đổi' {
    Each-Fmt { param($Fm)
        $o = Get-Base $Fm
        $work = Copy-Code $o.Root ('j04_' + $Fm.N)
        $code = [string](Call 'ExportService' 'CodeDirOf' @($work)); $bas = Pick @{ Code = $code } '.bas'
        $plan = Prep-Import $work $code $bas "`r`nPublic Sub Broken(`r`n    x = = 1`r`nEnd Sub`r`n" ('j04p_' + $Fm.N)
        $h = New-HostObj $Fm.Host
        $mod = $h.Import($o.File, (Join-Path $Tmp ('j04w_' + $Fm.N)), $plan.Items, $NoMsg, $null, $null)
        $cr = $h.LastCompile; $left = Wait-OfficeGone
        Info ("$($Fm.N): compile Ran=$($cr.Ran) HasError=$($cr.HasError) $($cr.Message) @ $($cr.Location)")
        $m = @()
        if (-not $cr -or -not $cr.Ran) { $m += 'compile chưa chạy' } elseif (-not $cr.HasError) { $m += 'compile không báo lỗi dù code sai cú pháp' }
        if ((Get-FileHash $o.File).Hash -ne $o.Hash) { $m += 'file gốc bị ghi' }
        if ($left) { $m += "sót $left tiến trình Office" }
        $m -join '; '
    }
}

# ===== T-J05: Hủy giữa chừng =====
Test 'T-J05' 'Hủy Import giữa chừng: file gốc không đổi, Excel/Word tự đóng' {
    Each-Fmt { param($Fm)
        $o = Get-Base $Fm
        $work = Copy-Code $o.Root ('j05_' + $Fm.N)
        $code = [string](Call 'ExportService' 'CodeDirOf' @($work)); $bas = Pick @{ Code = $code } '.bas'
        $plan = Prep-Import $work $code $bas "`r`nPublic Function VbaSyncJ05() As Long`r`n    VbaSyncJ05 = 5`r`nEnd Function`r`n" ('j05p_' + $Fm.N)
        $ct = Get-T 'CancelSource'; $cancel = [Activator]::CreateInstance($ct)
        $hr = [ImpRun]::Import((New-HostObj $Fm.Host), $ct, $cancel, $o.File, (Join-Path $Tmp ('j05w_' + $Fm.N)), $plan.Items)
        Pump 1800; $cancel.Cancel()
        $sw = [Diagnostics.Stopwatch]::StartNew(); while (-not $hr.Done -and $sw.Elapsed.TotalSeconds -lt 60) { Pump 200 }
        $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1); $left = Wait-OfficeGone
        Info ("$($Fm.N): sau khi Hủy $secs giây: Result=$($hr.Result) Error=$($hr.Error)")
        $m = @()
        if (-not $hr.Done) { $m += 'Import không dừng sau Hủy 60 giây' }
        if ((Get-FileHash $o.File).Hash -ne $o.Hash) { $m += 'file gốc bị ghi' }
        if ($left) { $m += "sót $left tiến trình Office (đã dừng bằng PID)" }
        $m -join '; '
    }
}

# ===== T-J06: file đang bị khóa =====
Test 'T-J06' 'File đang bị chương trình khác giữ: Import báo rõ, không mở Office, file không đổi' {
    Each-Fmt { param($Fm)
        $o = Get-Base $Fm
        $f = New-Copy $o.File ('j06_' + $Fm.N); $h0 = (Get-FileHash $f).Hash
        $work = Copy-Code $o.Root ('j06c_' + $Fm.N)
        $code = [string](Call 'ExportService' 'CodeDirOf' @($work)); $bas = Pick @{ Code = $code } '.bas'
        $plan = Prep-Import $work $code $bas "`r`n' x`r`n" ('j06p_' + $Fm.N)
        $fs = New-Object IO.FileStream($f, 'Open', 'Read', 'None'); $err = ''
        try { $null = (New-HostObj $Fm.Host).Import($f, (Join-Path $Tmp ('j06w_' + $Fm.N)), $plan.Items, $NoMsg, $null, $null) }
        catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; $err = $e.Message } finally { $fs.Dispose() }
        $left = @(New-OfficePids).Count
        Info ("$($Fm.N): thông báo: $err")
        $m = @()
        if (-not $err) { $m += 'Import không báo lỗi khi file đang bị giữ' }
        if ($err -and $err -notmatch 'đang được mở') { $m += 'thông báo lạ' }
        if ((Get-FileHash $f).Hash -ne $h0) { $m += 'file bị đổi' }
        if ($left) { $m += "Office khởi động dù file bị khóa ($left)" }
        Wait-OfficeGone | Out-Null
        $m -join '; '
    }
}

# ===== T-J07: backup và khôi phục =====
Test 'T-J07' 'Backup rồi Import rồi Khôi phục: file trở lại giống hệt (hash), có backup an toàn' {
    Each-Fmt { param($Fm)
        $o = Get-Base $Fm
        $f = New-Copy $o.File ('j07_' + $Fm.N); $h0 = (Get-FileHash $f).Hash
        $root = Join-Path (Split-Path $f) 'code'; New-Item -ItemType Directory $root | Out-Null
        $work = Copy-Code $o.Root ('j07c_' + $Fm.N)
        $code = [string](Call 'ExportService' 'CodeDirOf' @($work)); $bas = Pick @{ Code = $code } '.bas'
        $plan = Prep-Import $work $code $bas "`r`nPublic Function VbaSyncJ07() As Long`r`n    VbaSyncJ07 = 7`r`nEnd Function`r`n" ('j07p_' + $Fm.N)
        $bk = Call 'BackupService' 'Create' @($work, $f, 5, $null)
        $mod = (New-HostObj $Fm.Host).Import($f, (Join-Path $Tmp ('j07w_' + $Fm.N)), $plan.Items, $NoMsg, $null, $null); $left = Wait-OfficeGone
        Copy-Item $mod $f -Force     # như ReplaceFileSafely của app
        $changed = ((Get-FileHash $f).Hash -ne $h0)
        $list = Val (Call 'BackupService' 'List' @($work))
        $info = @($list | Select-Object -First 1)[0]
        $safety = Call 'BackupService' 'Restore' @($work, $info, $f, 5)
        $after = Val (Call 'BackupService' 'List' @($work))
        $m = @()
        if (-not $changed) { $m += 'Import không làm đổi file (test vô nghĩa)' }
        if ((Get-FileHash $f).Hash -ne $h0) { $m += 'Khôi phục không trả lại file giống hệt' }
        if (@($after).Count -lt 2) { $m += "không có backup an toàn trước khi khôi phục (còn $(@($after).Count) bản)" }
        if (-not (Is-OleHeader $f)) { $m += 'file sau khôi phục không phải OLE' }
        if ($left) { $m += "sót $left tiến trình Office" }
        Info ("$($Fm.N): backup $(@($list).Count) -> $(@($after).Count) bản; tên backup: $($info.FileName)")
        $m -join '; '
    }
}

# ===== T-J08: Import liên tiếp 5 lần =====
Test 'T-J08' 'Import liên tiếp 5 lần trên cùng file: đủ 5 hàm, compile OK, kích thước ổn định sau lần đầu' {
    Each-Fmt { param($Fm)
        $o = Get-Base $Fm
        $f = New-Copy $o.File ('j08_' + $Fm.N); $size0 = (Get-Item $f).Length
        $work = Copy-Code $o.Root ('j08c_' + $Fm.N)
        $code = [string](Call 'ExportService' 'CodeDirOf' @($work)); $bas = Pick @{ Code = $code } '.bas'
        $m = @(); $sizes = @($size0)
        for ($i = 1; $i -le 5; $i++) {
            $plan = Prep-Import $work $code $bas "`r`nPublic Function VbaSyncJ08_$i() As Long`r`n    VbaSyncJ08_$i = $i`r`nEnd Function`r`n" ("j08p_$($Fm.N)_$i")
            $h = New-HostObj $Fm.Host
            $mod = $h.Import($f, (Join-Path $Tmp "j08w_$($Fm.N)_$i"), $plan.Items, $NoMsg, $null, $null)
            $cr = $h.LastCompile; $null = Wait-OfficeGone
            if (-not $cr -or -not $cr.Ran -or $cr.HasError) { $m += "lần $i compile không sạch"; break }
            Copy-Item $mod $f -Force; $sizes += (Get-Item $f).Length
        }
        $e = Do-Export $Fm.Host $f (Join-Path $Tmp "j08x_$($Fm.N)") (Join-Path $Tmp "j08xt_$($Fm.N)")
        $txt = [IO.File]::ReadAllText((Join-Path $e.Code $bas), $cp932)
        $miss = @(1..5 | Where-Object { $txt -notmatch "VbaSyncJ08_$_\b" })
        if ($miss.Count) { $m += "thiếu hàm lần: $($miss -join ',')" }
        $ratio = [Math]::Round($sizes[-1] / [double]$sizes[1], 3); $first = [Math]::Round($sizes[1] / [double]$size0, 2)
        Info ("$($Fm.N): kích thước qua các lần: $($sizes -join ' -> ') byte; lần Import đầu đổi kích thước x$first (Word/Excel ghi lại cả file), từ lần 1 đến lần 5 x$ratio")
        if ($ratio -gt 1.1) { $m += "file tiếp tục phình qua các lần Import: x$ratio" }
        if (-not (Is-OleHeader $f)) { $m += 'không còn là OLE' }
        if ($e.Comps.Count -ne $o.Comps.Count) { $m += "số component $($e.Comps.Count) ≠ $($o.Comps.Count)" }
        $m -join '; '
    }
}

Test 'T-J99' 'Sau khi chạy: không sót Office của test, file mẫu gốc không đổi, %APPDATA%\VbaSync không đổi' {
    $m = @(); $left = Wait-OfficeGone 5; if ($left) { $m += "sót $left tiến trình" }
    foreach ($n in $AppSnap.Keys) { if ($n -eq 'vbasync.log') { continue }; $p = Join-Path $AppDir $n; if (-not (Test-Path $p) -or -not [Linq.Enumerable]::SequenceEqual([IO.File]::ReadAllBytes($p), $AppSnap[$n])) { $m += "AppData đổi: $n" } }
    $m -join '; '
}

try {
    $Results | Export-Csv (Join-Path $PSScriptRoot 'GroupJ.result.csv') -NoTypeInformation -Encoding UTF8
    $c = @($Results | Group-Object KetQua | ForEach-Object { "$($_.Name)=$($_.Count)" })
    Write-Host ""; Write-Host ("Tổng: " + ($c -join '  '))
} finally {
    if ($env:KEEPTMP) { Set-Content (Join-Path $env:TEMP 'vbasync_keep_J.txt') $Tmp } else { Remove-Item $Tmp -Recurse -Force -ErrorAction SilentlyContinue }
}
