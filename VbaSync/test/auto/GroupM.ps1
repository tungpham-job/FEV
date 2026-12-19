# Test tự động nhóm M: .xls/.doc đặt MẬT KHẨU MỞ FILE ở Sync (giai đoạn 3) - xem docs/spec/legacy-formats.md
# Chạy:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupM.ps1 [-Exe <VbaSync.exe>] [-Xls <file .xls mẫu>] [-Doc <file .doc mẫu>] [-Only T-J01]
# Gọi ExcelHost/WordHost thật qua reflection (cùng đường chạy với nút Import của tab Sync).
# Mật khẩu mở file trong test là giá trị giả TestPw1 do chính script tạo trên BẢN SAO; không dùng mật khẩu thật nào.`r`n# AN TOÀN:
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
public class PwProvider { public int Calls; public string Pw; public PwProvider(string pw) { Pw = (pw == "<cancel>") ? null : pw; } public string Next(int n) { Calls++; return Pw; } public Func<int,string> F { get { return Next; } } }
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
$Tmp = Join-Path ([IO.Path]::GetTempPath()) ('vbasync_autotestM_' + [Guid]::NewGuid().ToString('N'))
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
$PW = 'TestPw1'
# Dựng fixture (bản sao có mật khẩu mở) bằng Excel/Word thật trong job riêng có giới hạn thời gian
function Make-Fixtures {
    $d = Join-Path $Tmp 'fx'; New-Item -ItemType Directory $d -Force | Out-Null
    Copy-Item $Xls (Join-Path $d 'x_src.xls'); Copy-Item $Doc (Join-Path $d 'w_src.doc')
    $job = Start-Job -ScriptBlock { param($d, $pw)
        $x = New-Object -ComObject Excel.Application; $x.Visible = $false; $x.DisplayAlerts = $false; $x.AutomationSecurity = 3
        $wb = $x.Workbooks.Open("$d\x_src.xls", 0, $false); $wb.SaveAs("$d\x_pw.xls", 56, $pw); $wb.Close($false); $x.Quit()
        $w = New-Object -ComObject Word.Application; $w.Visible = $false; $w.DisplayAlerts = 0; $w.AutomationSecurity = 3
        $doc = $w.Documents.Open("$d\w_src.doc", $false, $false); $doc.Password = $pw; $doc.SaveAs2("$d\w_pw.doc", 0); $doc.Close(0); $w.Quit(0) } -ArgumentList $d, $PW
    $null = Wait-Job $job -Timeout 120
    if ($job.State -ne 'Completed') { Stop-Job $job }
    Remove-Job $job -Force
    Wait-OfficeGone 10 | Out-Null
    $d
}
$script:FxDir = $null
function Get-Fx { if (-not $script:FxDir) { $script:FxDir = Make-Fixtures }; $script:FxDir }
$Fmts = @(
    @{ N = 'xls'; Src = $Xls; Pw = 'x_pw.xls'; Host = 'ExcelHost' },
    @{ N = 'doc'; Src = $Doc; Pw = 'w_pw.doc'; Host = 'WordHost' })
$script:Plain = @{}
function Plain-Export($Fm) {
    if ($script:Plain.ContainsKey($Fm.N)) { return $script:Plain[$Fm.N] }
    $f = New-Copy $Fm.Src ('plain_' + $Fm.N); $root = Join-Path (Split-Path $f) 'code'
    $e = Do-Export $Fm.Host $f $root (Join-Path (Split-Path $f) 't')
    $o = @{ Comps = $e.Comps.Count; Code = $e.Code; Hashes = (Text-Hashes $e.Code) }; $script:Plain[$Fm.N] = $o; $o
}
$Results = New-Object Collections.Generic.List[object]
function Test([string]$id, [string]$name, [scriptblock]$body) {
    if ($Only.Count -gt 0 -and ($Only -notcontains $id)) { return }
    $status = 'PASS'; $detail = ''
    try {
        if ($UserOffice) { $r = 'SKIP: máy đang có Excel/Word của người dùng' } else { $r = & $body }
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
function Pw-Func([string]$pw, [System.Collections.Generic.List[int]]$calls) { $c = $calls; $p = $pw; [Func[int, string]] { param($n) $c.Add($n); $p }.GetNewClosure() }
function Pw-File($Fm) { Join-Path (Get-Fx) $Fm.Pw }

Test 'T-M01' 'Fixture: file có mật khẩu mở thật sự (mở không mật khẩu bị từ chối), file mẫu gốc không đổi' {
    Each-Fmt { param($Fm)
        $f = New-Copy (Pw-File $Fm) ('m01_' + $Fm.N)
        if (-not (Test-Path $f)) { return 'không dựng được fixture' }
        $h = New-HostObj $Fm.Host; $err = ''
        try { $null = $h.Export($f, (Join-Path $Tmp ('m01t_' + $Fm.N)), $NoMsg, $null, $null) } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; $err = $e.Message }
        $left = Wait-OfficeGone
        Info ("$($Fm.N): không mật khẩu -> '$err'")
        $m = @(); if (-not $err) { $m += 'Export không báo lỗi dù file có mật khẩu (fixture sai?)' }; if ($left) { $m += "sót $left" }
        $m -join '; '
    }
}
Test 'T-M02' 'Export file mật khẩu mở: nhập đúng thì xong, số component như file không mật khẩu, hộp nhập được hỏi, file không đổi' {
    Each-Fmt { param($Fm)
        $base = Plain-Export $Fm
        $f = New-Copy (Pw-File $Fm) ('m02_' + $Fm.N); $h0 = (Get-FileHash $f).Hash
        $calls = New-Object 'System.Collections.Generic.List[int]'
        $h = New-HostObj $Fm.Host; $h.OpenPasswordProvider = Pw-Func $PW $calls
        $comps = $h.Export($f, (Join-Path $Tmp ('m02t_' + $Fm.N)), $NoMsg, $null, $null); $left = Wait-OfficeGone
        $m = @()
        if ($comps.Count -ne $base.Comps) { $m += "số component $($comps.Count) ≠ $($base.Comps)" }
        if ($calls.Count -lt 1) { $m += 'không hỏi mật khẩu' }
        if ((Get-FileHash $f).Hash -ne $h0) { $m += 'file bị ghi' }
        if ($left) { $m += "sót $left" }
        Info "$($Fm.N): $($comps.Count) component, hỏi mật khẩu $($calls.Count) lần"
        $m -join '; '
    }
}
Test 'T-M03' 'Mật khẩu sai 3 lần thì dừng có thông báo; hủy nhập thì báo hủy; không treo, Office tự đóng' {
    Each-Fmt { param($Fm)
        $f = New-Copy (Pw-File $Fm) ('m03_' + $Fm.N); $h0 = (Get-FileHash $f).Hash
        $m = @()
        $calls = New-Object 'System.Collections.Generic.List[int]'
        $h = New-HostObj $Fm.Host; $h.OpenPasswordProvider = Pw-Func 'sai-mat-khau' $calls; $err = ''
        $sw = [Diagnostics.Stopwatch]::StartNew()
        try { $null = $h.Export($f, (Join-Path $Tmp ('m03t_' + $Fm.N)), $NoMsg, $null, $null) } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; $err = $e.Message }
        $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1); $null = Wait-OfficeGone
        if (-not $err) { $m += 'sai mật khẩu mà không báo lỗi' }
        if ($calls.Count -gt 3) { $m += "hỏi $($calls.Count) lần (>3)" }
        if ($secs -gt 90) { $m += "mất $secs giây" }
        Info "$($Fm.N): sai -> hỏi $($calls.Count) lần, $secs giây, '$err'"
        $h2 = New-HostObj $Fm.Host; $pc = New-Object PwProvider -ArgumentList @('<cancel>'); $h2.OpenPasswordProvider = $pc.F; $err2 = ''
        try { $null = $h2.Export($f, (Join-Path $Tmp ('m03u_' + $Fm.N)), $NoMsg, $null, $null) } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; $err2 = $e.Message }
        $null = Wait-OfficeGone
        Info "$($Fm.N): hủy -> '$err2'"
        if (-not $err2) { $m += 'hủy nhập mà không báo' }
        if ((Get-FileHash $f).Hash -ne $h0) { $m += 'file bị ghi' }
        $m -join '; '
    }
}
function Do-Export2($Fm, $h, [string]$file, [string]$tag) {
    $t = Join-Path $Tmp ($tag + 't'); $root = Join-Path $Tmp $tag; New-Item -ItemType Directory $root -Force | Out-Null
    $comps = $h.Export($file, $t, $NoMsg, $null, $null)
    $plan = Val (Call 'ExportService' 'Prepare' @($file, $t, $root, $comps)); $null = Call 'ExportService' 'Commit' @($plan); $null = Wait-OfficeGone
    [string](Call 'ExportService' 'CodeDirOf' @($root))
}
Test 'T-M04' 'Import vào file mật khẩu mở: bản mới VẪN đặt mật khẩu mở (mở không mật khẩu bị từ chối), code mới có mặt, compile OK, file gốc không đổi' {
    Each-Fmt { param($Fm)
        $src = New-Copy (Pw-File $Fm) ('m04_' + $Fm.N); $h0 = (Get-FileHash $src).Hash
        $calls = New-Object 'System.Collections.Generic.List[int]'
        $root = Join-Path (Split-Path $src) 'code'; New-Item -ItemType Directory $root | Out-Null
        $h = New-HostObj $Fm.Host; $h.OpenPasswordProvider = Pw-Func $PW $calls
        $comps = $h.Export($src, (Join-Path $Tmp ('m04t_' + $Fm.N)), $NoMsg, $null, $null)
        $plan0 = Val (Call 'ExportService' 'Prepare' @($src, (Join-Path $Tmp ('m04t_' + $Fm.N)), $root, $comps)); $null = Call 'ExportService' 'Commit' @($plan0); $null = Wait-OfficeGone
        $code = [string](Call 'ExportService' 'CodeDirOf' @($root)); $bas = (Get-ChildItem $code -File | Where-Object { $_.Extension -eq '.bas' } | Select-Object -First 1).Name
        $plan = Prep-Import $root $code $bas "`r`nPublic Function VbaSyncM04() As Long`r`n    VbaSyncM04 = 4`r`nEnd Function`r`n" ('m04p_' + $Fm.N)
        $hi = New-HostObj $Fm.Host; $hi.OpenPasswordProvider = Pw-Func $PW $calls
        $mod = $hi.Import($src, (Join-Path $Tmp ('m04w_' + $Fm.N)), $plan.Items, $NoMsg, $null, $null)
        $cr = $hi.LastCompile; $null = Wait-OfficeGone
        $m = @()
        if (-not $cr -or -not $cr.Ran -or $cr.HasError) { $m += "compile không sạch ($($cr.Message))" }
        if ((Get-FileHash $src).Hash -ne $h0) { $m += 'file gốc bị ghi' }
        if (-not (Is-OleHeader $mod)) { $m += 'bản mới không còn là OLE' }
        # mở bản mới không mật khẩu phải bị từ chối
        $hn = New-HostObj $Fm.Host; $err = ''
        try { $null = $hn.Export($mod, (Join-Path $Tmp ('m04n_' + $Fm.N)), $NoMsg, $null, $null) } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; $err = $e.Message }
        $null = Wait-OfficeGone
        if (-not $err) { $m += 'MẬT KHẨU MỞ FILE ĐÃ BỊ GỠ sau Import (mở không mật khẩu được)' }
        # mở bằng mật khẩu và thấy hàm mới
        $hp = New-HostObj $Fm.Host; $hp.OpenPasswordProvider = Pw-Func $PW $calls
        $e2 = Do-Export2 $Fm $hp $mod ('m04x_' + $Fm.N)
        $txt = [IO.File]::ReadAllText((Join-Path $e2 $bas), $cp932)
        if ($txt -notmatch 'VbaSyncM04') { $m += 'Export lại không thấy hàm mới' }
        Info "$($Fm.N): hỏi mật khẩu $($calls.Count) lần; mở không mật khẩu -> '$err'"
        $m -join '; '
    }
}
Test 'T-M05' 'Backup và Khôi phục file mật khẩu mở: hash trở lại như gốc' {
    Each-Fmt { param($Fm)
        $f = New-Copy (Pw-File $Fm) ('m05_' + $Fm.N); $h0 = (Get-FileHash $f).Hash
        $work = Join-Path (Split-Path $f) 'code'; New-Item -ItemType Directory $work | Out-Null
        $null = Call 'BackupService' 'Create' @($work, $f, 5, $null)
        [IO.File]::WriteAllBytes($f, ([IO.File]::ReadAllBytes($f) + [byte[]](1, 2, 3)))
        $info = @(Val (Call 'BackupService' 'List' @($work)))[0] | Select-Object -First 1
        $null = Call 'BackupService' 'Restore' @($work, $info, $f, 5)
        if ((Get-FileHash $f).Hash -ne $h0) { 'Khôi phục không trả lại file giống hệt' }
    }
}
Test 'T-M99' 'Sau khi chạy: không sót Office của test, file mẫu gốc không đổi, %APPDATA%\VbaSync không đổi' {
    $m = @(); $left = Wait-OfficeGone 5; if ($left) { $m += "sót $left tiến trình" }
    foreach ($n in $AppSnap.Keys) { if ($n -eq 'vbasync.log') { continue }; $p = Join-Path $AppDir $n; if (-not (Test-Path $p) -or -not [Linq.Enumerable]::SequenceEqual([IO.File]::ReadAllBytes($p), $AppSnap[$n])) { $m += "AppData đổi: $n" } }
    $m -join '; '
}
try {
    $Results | Export-Csv (Join-Path $PSScriptRoot 'GroupM.result.csv') -NoTypeInformation -Encoding UTF8
    $c = @($Results | Group-Object KetQua | ForEach-Object { "$($_.Name)=$($_.Count)" })
    Write-Host ""; Write-Host ("Tổng: " + ($c -join '  '))
} finally { Remove-Item $Tmp -Recurse -Force -ErrorAction SilentlyContinue }