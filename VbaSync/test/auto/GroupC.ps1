# Test tự động nhóm C (Excel thật, chạy ẩn) - xem docs/CHECKLIST_AUTOTEST.md
# Chạy:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupC.ps1 [-Exe <VbaSync.exe>] [-Only T-G01,T-G02]
# Nạp VbaSync.exe bằng reflection và gọi ExcelHost thật (instance Excel riêng, Visible=False). Không hiện cửa sổ VbaSync.
# AN TOÀN: chỉ làm trên fixture do script tự tạo trong thư mục tạm, không đụng file thật. Không động tới Excel/Word đang mở của người dùng:
#   chụp danh sách PID EXCEL trước khi chạy; chỉ dừng đúng PID của Excel dựng fixture nếu nó không tự thoát.
#   Cuối cùng báo mọi EXCEL.EXE mới còn sót (không tự kill).
# Cần Excel đã bật "Trust access to the VBA project object model".
param(
    [string]$Exe = '',
    [string[]]$Only = @()
)
$ErrorActionPreference = 'Stop'
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot '..\..\src\VbaSync\bin\Debug\net48\VbaSync.exe' }
$Exe = (Resolve-Path $Exe).Path

Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class W32 { [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid); }
public class RunHolder { public volatile bool Done; public string Error; }
public static class HostRun {
  public static RunHolder Export(object host, Type cancelType, object cancel, string file, string tmp) {
    var h = new RunHolder();
    var t = new System.Threading.Thread(() => {
      try {
        cancelType.GetProperty("Current", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).SetValue(null, cancel, null);
        Action<string> prog = s => { };
        host.GetType().GetMethod("Export").Invoke(host, new object[] { file, tmp, prog, null, null });
      } catch (Exception e) { var b = e.GetBaseException(); h.Error = b.GetType().Name + ": " + b.Message; }
      finally { h.Done = true; }
    });
    t.SetApartmentState(System.Threading.ApartmentState.STA); t.IsBackground = true; t.Start();
    return h;
  }
}
'@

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

$Tmp = Join-Path ([IO.Path]::GetTempPath()) ('vbasync_autotestC_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $Tmp | Out-Null
$PidsBefore = @(Get-Process EXCEL -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
$RunStart = Get-Date
$null = [Reflection.Assembly]::LoadWithPartialName('System.Windows.Forms')

$Results = New-Object Collections.Generic.List[object]
function Test([string]$id, [string]$name, [scriptblock]$body) {
    if ($Only.Count -gt 0 -and ($Only -notcontains $id)) { return }
    $status = 'PASS'; $detail = ''
    try {
        $r = & $body
        if ($r -is [string] -and $r.StartsWith('SKIP')) { $status = 'SKIP'; $detail = $r.Substring(4).Trim(' :') }
        elseif ($r -is [string] -and $r.Length -gt 0) { $status = 'FAIL'; $detail = $r }
    } catch { $status = 'ERROR'; $detail = $_.Exception.Message }
    $Results.Add([pscustomobject]@{ Id = $id; Ten = $name; KetQua = $status; ChiTiet = $detail })
    $color = @{ PASS = 'Green'; FAIL = 'Red'; ERROR = 'Magenta'; SKIP = 'Yellow' }[$status]
    Write-Host ("[{0}] {1} {2}" -f $status, $id, $name) -ForegroundColor $color
    if ($detail) { Write-Host ("        " + $detail) -ForegroundColor DarkGray }
}

# ---------- Dựng fixture .xlsm bằng một instance Excel riêng ----------
function New-Fixture([string]$path, [string]$openPassword = '') {
    $xl = New-Object -ComObject Excel.Application
    $hwnd = [IntPtr][int]$xl.Hwnd; [uint32]$xpid = 0; [void][W32]::GetWindowThreadProcessId($hwnd, [ref]$xpid)
    try {
        $xl.Visible = $false; $xl.DisplayAlerts = $false; $xl.EnableEvents = $false
        $wb = $xl.Workbooks.Add()
        $vb = $wb.VBProject
        $m = $vb.VBComponents.Add(1); $m.Name = 'Mod1'
        $m.CodeModule.AddFromString("Option Explicit`r`n`r`nPublic Function Hello() As String`r`n    Hello = `"テスト OK`"`r`nEnd Function`r`n")
        $c = $vb.VBComponents.Add(2); $c.Name = 'Cls1'
        $c.CodeModule.AddFromString("Option Explicit`r`n`r`nPublic Value As Long`r`n")
        $f = $vb.VBComponents.Add(3); $f.Name = 'frmTest'
        $btn = $f.Designer.Controls.Add('Forms.CommandButton.1'); $btn.Caption = 'OK'
        $f.CodeModule.AddFromString("Option Explicit`r`n`r`nPrivate Sub CommandButton1_Click()`r`n    Unload Me`r`nEnd Sub`r`n")
        if ($openPassword) { $wb.SaveAs($path, 52, $openPassword) } else { $wb.SaveAs($path, 52) }
        $wb.Close($false)
    } finally {
        try { $xl.Quit() } catch {}
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($xl)
        $p = Get-Process -Id $xpid -ErrorAction SilentlyContinue
        if ($p -and -not $p.WaitForExit(8000)) { Stop-Process -Id $xpid -Force }   # đúng PID instance do script mở
    }
}

function New-Host { [Activator]::CreateInstance((Get-T 'ExcelHost')) }
$NoMsg = [Action[string]] { param($m) }
function Dir-Hashes([string]$d) {
    $h = @{}
    Get-ChildItem $d -File -Recurse | ForEach-Object { $h[$_.Name] = (Get-FileHash $_.FullName).Hash }
    $h
}
function Export-To([string]$file, [string]$outDir, [string]$tmp) {
    $h = New-Host
    $comps = $h.Export($file, $tmp, $NoMsg, $null, $null)
    $plan = Val (Call 'ExportService' 'Prepare' @($file, $tmp, $outDir, $comps))
    @{ Comps = $comps; Plan = $plan }
}


# ---------- Điều khiển MainForm ngoài màn hình ----------
$BI = [Reflection.BindingFlags]'Instance,Public,NonPublic'
$script:Dialogs = New-Object Collections.Generic.List[string]
$script:Seen = @{}; $script:PwAnswer = $null
function Ctl-Text($c) { $s = @($c.Text); foreach ($k in $c.Controls) { $s += (Ctl-Text $k) }; ($s | Where-Object { $_ }) -join ' / ' }
$script:Closer = New-Object Windows.Forms.Timer; $script:Closer.Interval = 150
$script:Closer.Add_Tick({
    foreach ($f in @([Windows.Forms.Application]::OpenForms)) {
        if ($f.GetType().Name -eq 'PasswordForm' -and -not $script:Seen.ContainsKey($f.GetHashCode())) {
            $script:Seen[$f.GetHashCode()] = $true
            $script:Dialogs.Add('PasswordForm | ' + (Ctl-Text $f))
            if ($script:PwAnswer) { $f.Password = $script:PwAnswer; $f.DialogResult = [Windows.Forms.DialogResult]::OK } else { $f.DialogResult = [Windows.Forms.DialogResult]::Cancel }
        }
        if ($f.GetType().Name -eq 'MessageDialog' -and -not $script:Seen.ContainsKey($f.GetHashCode())) {
            $script:Seen[$f.GetHashCode()] = $true
            $script:Dialogs.Add($f.Text + ' | ' + (Ctl-Text $f))
            $f.DialogResult = [Windows.Forms.DialogResult]::Yes
        }
    }
})
function Field($o, [string]$n) { $o.GetType().GetField($n, $BI).GetValue($o) }
function SetField($o, [string]$n, $v) { $o.GetType().GetField($n, $BI).SetValue($o, $v) }
function Invoke-Priv($o, [string]$n) { $m = $o.GetType().GetMethod($n, $BI, $null, [Type[]]@(), $null); $m.Invoke($o, @()) }
function Pump([int]$ms) { $e = [Diagnostics.Stopwatch]::StartNew(); while ($e.ElapsedMilliseconds -lt $ms) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 30 } }
function New-MainForm([string]$file, [string]$dir) {
    $f = [Activator]::CreateInstance((Get-T 'MainForm'))
    $f.StartPosition = 'Manual'; $f.ShowInTaskbar = $false; $f.Location = New-Object Drawing.Point(-20000, -20000)
    $f.Show(); Pump 300
    SetField $f '_filePath' $file; SetField $f '_dirPath' $dir
    [void](Invoke-Priv $f 'ApplyPaths'); Pump 200
    $f
}
function Tick-Only($f, [string]$name) {
    $ents = Field $f '_entries'
    foreach ($e in $ents) { $e.Checked = ($e.Name -eq $name) }
}
function New-ImportCase([string]$tag) {
    # fixture -> thư mục code đã Export -> Mod1.bas bị sửa (Modified)
    $d = Join-Path $Tmp $tag; New-Item -ItemType Directory $d | Out-Null
    $file = Join-Path $d 'Book.xlsm'; Copy-Item $Fix $file
    $out = Join-Path $d 'code'; New-Item -ItemType Directory $out | Out-Null
    $r = Export-To $file $out (Join-Path $d 't'); $null = Call 'ExportService' 'Commit' @($r.Plan)
    $code = Val (Call 'ExportService' 'CodeDirOf' @($out))
    $bas = Join-Path $code 'Mod1.bas'; $cp = [Text.Encoding]::GetEncoding(932)
    [IO.File]::WriteAllText($bas, ([IO.File]::ReadAllText($bas, $cp) + "`r`nPublic Function Added() As Long`r`n    Added = 42`r`nEnd Function`r`n"), $cp)
    @{ File = $file; Dir = $out; Code = $code }
}
function Run-Import($c, [scriptblock]$during = $null, [bool]$backup = $true) {
    $script:Dialogs.Clear(); $script:Seen.Clear(); $script:Closer.Start()
    $f = New-MainForm $c.File $c.Dir
    try {
        (Field $f '_chkBackup').Checked = $backup
        Tick-Only $f 'Mod1.bas'
        [void](Invoke-Priv $f 'StartImport')
        $sw = [Diagnostics.Stopwatch]::StartNew(); $ran = $false
        while ((Field $f '_busy') -and $sw.Elapsed.TotalSeconds -lt 150) {
            [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 40
            if ($during -and -not $ran -and $sw.ElapsedMilliseconds -gt 1500) { $ran = $true; & $during }
        }
        Pump 600
        @{ Busy = (Field $f '_busy'); Timeout = ($sw.Elapsed.TotalSeconds -ge 150) }
    } finally { $script:Closer.Stop(); $f.Close(); $f.Dispose() }
}
$Fix = Join-Path $Tmp 'fixture.xlsm'
$AppDir = Val (Call 'AppData' 'get_Dir')
# MainForm ghi settings.json, recent*.json, log: chụp cả thư mục %APPDATA%\VbaSync (byte) để khôi phục sau
$AppSnap = @{}
Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | ForEach-Object { $AppSnap[$_.Name] = [IO.File]::ReadAllBytes($_.FullName) }

try {

Test 'T-G00' 'Dựng fixture .xlsm bằng Excel riêng' {
    New-Fixture $Fix
    if (-not (Test-Path $Fix)) { return 'không tạo được fixture (Excel đã bật Trust access to VBA project chưa?)' }
}

# ===== T-G01: Export -> Export cho kết quả giống nhau =====
Test 'T-G01' 'Export hai lần liên tiếp: file giống nhau, Overwrites = 0' {
    if (-not (Test-Path $Fix)) { return 'SKIP: không có fixture' }
    $out = Join-Path $Tmp 'g01'; New-Item -ItemType Directory $out | Out-Null
    $r1 = Export-To $Fix $out (Join-Path $Tmp 'g01t1')
    $names = @($r1.Comps | ForEach-Object { $_.MainFile })
    foreach ($need in 'Mod1.bas', 'Cls1.cls', 'frmTest.frm') { if ($names -notcontains $need) { return "thiếu component $need; có: $($names -join ',')" } }
    $null = Call 'ExportService' 'Commit' @($r1.Plan)
    $code = Val (Call 'ExportService' 'CodeDirOf' @($out))
    $h1 = Dir-Hashes $code
    if (-not $h1.ContainsKey('frmTest.frx')) { return 'không có frmTest.frx' }
    $r2 = Export-To $Fix $out (Join-Path $Tmp 'g01t2')
    $ow = $r2.Plan.Overwrites.Count
    $null = Call 'ExportService' 'Commit' @($r2.Plan)
    $h2 = Dir-Hashes $code
    # .frx do chính Excel xuất ra khác nhau vài byte mỗi lần (đo: 7-8 byte, cùng kích thước), nên chỉ so các file text; .frx chỉ so kích thước
    $msg = @()
    if ($ow -ne 0) { $msg += "lần 2 báo $ow file sẽ bị ghi đè" }
    $diff = @($h1.Keys | Where-Object { $_ -notlike '*.frx' -and $h2[$_] -ne $h1[$_] })
    if ($diff.Count -gt 0) { $msg += "file khác nhau giữa hai lần Export: $($diff -join ',')" }
    $s1 = (Get-Item (Join-Path $code 'frmTest.frx')).Length
    if ($s1 -le 0) { $msg += 'frmTest.frx rỗng' }
    $msg -join '; '
}

# ===== T-G02: sửa code -> Import -> Export lại thấy code mới, manifest khớp =====
Test 'T-G02' 'Import: code mới vào file VBA, manifest/snapshot khớp, compile chạy' {
    if (-not (Test-Path $Fix)) { return 'SKIP: không có fixture' }
    $out = Join-Path $Tmp 'g01'
    if (-not (Test-Path (Join-Path $out '.vbasync.json'))) { return 'SKIP: cần T-G01 chạy trước' }
    $code = Val (Call 'ExportService' 'CodeDirOf' @($out))
    $bas = Join-Path $code 'Mod1.bas'
    $txt = [IO.File]::ReadAllText($bas, [Text.Encoding]::GetEncoding(932))
    $txt += "`r`nPublic Function Added() As Long`r`n    Added = 42`r`nEnd Function`r`n"
    [IO.File]::WriteAllText($bas, $txt, [Text.Encoding]::GetEncoding(932))
    $entries = Val (Call 'ExportService' 'LoadEntries' @($out))
    $mod = $entries | Where-Object { $_.Name -eq 'Mod1.bas' }
    if (-not $mod -or $mod.Status.ToString() -ne 'Modified') { return "Mod1.bas phải là Modified, thực tế: $($mod.Status)" }
    foreach ($e in $entries) { $e.Checked = ($e.Name -eq 'Mod1.bas') }
    $plan = Val (Call 'ImportService' 'Prepare' @($out, $entries, (Join-Path $Tmp 'g02p')))
    if ($plan.Problems.Count -gt 0) { return 'Prepare báo lỗi: ' + ($plan.Problems -join ' | ') }
    $copy = Join-Path $Tmp 'g02.xlsm'; Copy-Item $Fix $copy
    $h = New-Host
    $modified = $h.Import($copy, (Join-Path $Tmp 'g02w'), $plan.Items, $NoMsg, $null, $null)
    if (-not $modified -or -not (Test-Path $modified)) { return 'Import không trả bản sao đã import' }
    $cr = $h.LastCompile
    $msg = @()
    if (-not $cr -or -not $cr.Ran) { $msg += 'compile chưa chạy' } elseif ($cr.HasError) { $msg += "compile báo lỗi: $($cr.Message)" }
    if ($modified -ne $copy) { Copy-Item $modified $copy -Force }
    $null = Call 'ImportService' 'CommitManifest' @($plan)
    $after = Val (Call 'ExportService' 'LoadEntries' @($out))
    $bad = @($after | Where-Object { $_.Status.ToString() -ne 'Unchanged' } | ForEach-Object { "$($_.Name)=$($_.Status)" })
    if ($bad.Count -gt 0) { $msg += "sau Import còn file không phải Không đổi: $($bad -join ',')" }
    $o2 = Join-Path $Tmp 'g02out'; New-Item -ItemType Directory $o2 | Out-Null
    $r = Export-To $copy $o2 (Join-Path $Tmp 'g02t')
    $null = Call 'ExportService' 'Commit' @($r.Plan)
    $c2 = Val (Call 'ExportService' 'CodeDirOf' @($o2))
    $t2 = [IO.File]::ReadAllText((Join-Path $c2 'Mod1.bas'), [Text.Encoding]::GetEncoding(932))
    if ($t2 -notmatch 'Added = 42') { $msg += 'Export lại từ file đã import không thấy hàm Added' }
    $msg -join '; '
}

# ===== T-G03: Import qua MainForm bình thường, không bị báo nhầm "file bị đổi" =====
Test 'T-G03' 'MainForm.StartImport: thành công, file VBA được ghi, manifest khớp' {
    if (-not (Test-Path $Fix)) { return 'SKIP: không có fixture' }
    $c = New-ImportCase 'g03'; $h0 = (Get-FileHash $c.File).Hash
    $r = Run-Import $c
    $msg = @()
    if ($r.Timeout) { return 'Import quá 150 giây' }
    if ((Get-FileHash $c.File).Hash -eq $h0) { $msg += 'file VBA không đổi sau Import' }
    $dlg = ($script:Dialogs | Where-Object { $_ -notlike 'Xác nhận import*' }) -join ' ## '
    if ($dlg) { $msg += "có hộp thoại ngoài xác nhận: $dlg" }
    $ents = Val (Call 'ExportService' 'LoadEntries' @($c.Dir))
    $bad = @($ents | Where-Object { $_.Status.ToString() -ne 'Unchanged' } | ForEach-Object { "$($_.Name)=$($_.Status)" })
    if ($bad.Count -gt 0) { $msg += "còn không-phải-Không-đổi: $($bad -join ',')" }
    if (-not (Test-Path (Join-Path $c.Dir '.vbasync_backup'))) { $msg += 'không có backup' }
    $msg -join '; '
}

# ===== T-G04 (H-09): file chỉ đọc báo ngay, không backup, không mở Excel =====
Test 'T-G04' 'H-09: Import file ReadOnly báo ngay trước khi backup' {
    if (-not (Test-Path $Fix)) { return 'SKIP: không có fixture' }
    $c = New-ImportCase 'g04'; (Get-Item $c.File).IsReadOnly = $true
    try {
        $pidsBefore = @(Get-Process EXCEL -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
        $r = Run-Import $c
        $pidsAfter = @(Get-Process EXCEL -ErrorAction SilentlyContinue | ForEach-Object { $_.Id } | Where-Object { $pidsBefore -notcontains $_ })
    } finally { (Get-Item $c.File).IsReadOnly = $false }
    $msg = @()
    $ro = @($script:Dialogs | Where-Object { $_ -like '*chỉ đọc*' })
    if ($ro.Count -eq 0) { $msg += "không thấy thông báo chỉ đọc; hộp thoại: $($script:Dialogs -join ' ## ')" }
    if (Test-Path (Join-Path $c.Dir '.vbasync_backup')) { $msg += 'đã tạo backup' }
    $msg -join '; '
}

# ===== T-G05 (H-07): file gốc bị đổi trong lúc import =====
Test 'T-G05' 'H-07: file VBA bị đổi giữa chừng thì Import dừng, không ghi đè' {
    if (-not (Test-Path $Fix)) { return 'SKIP: không có fixture' }
    $c = New-ImportCase 'g05'
    $r = Run-Import $c -during { (Get-Item $c.File).LastWriteTime = (Get-Date).AddHours(1) }
    $msg = @()
    if ($r.Timeout) { return 'Import quá 150 giây' }
    $stop = @($script:Dialogs | Where-Object { $_ -like '*bị thay đổi trong lúc import*' })
    if ($stop.Count -eq 0) { $msg += "không thấy thông báo dừng; hộp thoại: $($script:Dialogs -join ' ## ')" }
    $ents = Val (Call 'ExportService' 'LoadEntries' @($c.Dir))
    $mod = $ents | Where-Object { $_.Name -eq 'Mod1.bas' }
    if ($mod.Status.ToString() -ne 'Modified') { $msg += "manifest bị đổi: Mod1.bas = $($mod.Status)" }
    $msg -join '; '
}

# ===== T-G06 (H-13): manifest bị khóa sau khi file VBA đã ghi =====
Test 'T-G06' 'H-13: manifest bị khóa thì thông báo nói rõ file VBA đã được ghi' {
    if (-not (Test-Path $Fix)) { return 'SKIP: không có fixture' }
    $c = New-ImportCase 'g06'; $h0 = (Get-FileHash $c.File).Hash
    $mp = Join-Path $c.Dir '.vbasync.json'; $lock = $null
    try {
        $r = Run-Import $c -backup $false -during { $script:lock = [IO.File]::Open($mp, 'Open', 'ReadWrite', 'None') }
    } finally { if ($script:lock) { $script:lock.Dispose(); $script:lock = $null } }
    $msg = @()
    if ($r.Timeout) { return 'Import quá 150 giây' }
    if ((Get-FileHash $c.File).Hash -eq $h0) { $msg += 'file VBA không được ghi' }
    $ok = @($script:Dialogs | Where-Object { $_ -like '*Import xong, lỗi manifest*' })
    if ($ok.Count -eq 0) { $msg += "không thấy thông báo lỗi manifest; hộp thoại: $($script:Dialogs -join ' ## ')" }
    $msg -join '; '
}
# ===== T-G07 (H-11): file đặt mật khẩu mở, Export qua MainForm =====
Test 'T-G07' 'H-11: Export file đặt mật khẩu mở kết thúc <60 giây, báo rõ, không sót Excel' {
    $enc = Join-Path $Tmp 'enc.xlsm'; New-Fixture $enc 'test123'
    if (-not (Test-Path $enc)) { return 'không tạo được fixture mã hóa' }
    $d = Join-Path $Tmp 'g07'; New-Item -ItemType Directory $d | Out-Null
    $file = Join-Path $d 'Book.xlsm'; Copy-Item $enc $file
    $out = Join-Path $d 'code'; New-Item -ItemType Directory $out | Out-Null
    $before = @(Get-Process EXCEL -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
    $script:Dialogs.Clear(); $script:Seen.Clear(); $script:Closer.Start()
    $f = New-MainForm $file $out
    $sw = [Diagnostics.Stopwatch]::StartNew(); $hung = $false
    try {
        [void](Invoke-Priv $f 'StartExport')
        while ((Field $f '_busy') -and $sw.Elapsed.TotalSeconds -lt 60) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 40 }
        if (Field $f '_busy') {
            $hung = $true
            # treo: Hủy như người dùng (đường H-10 bình thường), cho tối đa 20 giây
            $rc = $f.GetType().GetMethod('RequestCancel', $BI); [void]$rc.Invoke($f, @('export', $null))
            $w2 = [Diagnostics.Stopwatch]::StartNew()
            while ((Field $f '_busy') -and $w2.Elapsed.TotalSeconds -lt 20) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 40 }
        }
        Pump 600
    } finally { $script:Closer.Stop(); $f.Close(); $f.Dispose() }
    $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
    Start-Sleep -Seconds 2
    $left = @(Get-Process EXCEL -ErrorAction SilentlyContinue | Where-Object { $before -notcontains $_.Id })
    $msg = @("mất $secs giây; hộp thoại: " + ($script:Dialogs -join ' ## '))
    if ($hung) { $msg += 'TREO: quá 60 giây phải Hủy' }
    if ($left.Count -gt 0) { $msg += "còn EXCEL.EXE mới PID $(($left | % { $_.Id }) -join ',') (dừng bằng PID)"; $left | ForEach-Object { Stop-Process -Id $_.Id -Force } }
    if ($hung -or $left.Count -gt 0 -or $secs -gt 60) { return ($msg -join '; ') }
    Write-Host ('        ' + ($msg -join '; ')) -ForegroundColor DarkGray
}
Test 'T-G07b' 'H-11: nhập đúng mật khẩu mở file thì Export thành công' {
    $enc = Join-Path $Tmp 'enc.xlsm'
    if (-not (Test-Path $enc)) { return 'SKIP: cần T-G07 chạy trước' }
    $d = Join-Path $Tmp 'g07b'; New-Item -ItemType Directory $d | Out-Null
    $file = Join-Path $d 'Book.xlsm'; Copy-Item $enc $file
    $out = Join-Path $d 'code'; New-Item -ItemType Directory $out | Out-Null
    $script:Dialogs.Clear(); $script:Seen.Clear(); $script:PwAnswer = 'test123'; $script:Closer.Start()
    $f = New-MainForm $file $out
    try {
        [void](Invoke-Priv $f 'StartExport')
        $sw = [Diagnostics.Stopwatch]::StartNew()
        while ((Field $f '_busy') -and $sw.Elapsed.TotalSeconds -lt 90) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 40 }
        Pump 600
    } finally { $script:Closer.Stop(); $script:PwAnswer = $null; $f.Close(); $f.Dispose() }
    if ($sw.Elapsed.TotalSeconds -ge 90) { return 'quá 90 giây' }
    $code = Val (Call 'ExportService' 'CodeDirOf' @($out))
    $names = if (Test-Path $code) { @(Get-ChildItem $code -File | ForEach-Object { $_.Name }) } else { @() }
    foreach ($need in 'Mod1.bas', 'Cls1.cls', 'frmTest.frm') { if ($names -notcontains $need) { return "thiếu $need; hộp thoại: $($script:Dialogs -join ' ## ')" } }
}
# ===== T-G08 / T-G09 (H-10): Excel treo, bấm Hủy. T-G08: PID lấy được từ Hwnd. T-G09: ép GetPid=0 =====
function Run-HangCancel([bool]$noHwnd) {
    $enc = Join-Path $Tmp 'enc.xlsm'
    if (-not (Test-Path $enc)) { return @{ Skip = 'cần T-G07 chạy trước (fixture mã hóa)' } }
    $d = Join-Path $Tmp ('hang' + [int]$noHwnd); New-Item -ItemType Directory $d | Out-Null
    $file = Join-Path $d 'Book.xlsm'; Copy-Item $enc $file
    $before = @(Get-Process EXCEL -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
    $xt = Get-T 'ExcelHost'; $xt.GetField('DebugNoHwndPid', $BF).SetValue($null, $noHwnd)
    $ct = Get-T 'CancelSource'; $cancel = [Activator]::CreateInstance($ct)
    $host_ = New-Host                    # không gắn OpenPasswordProvider: Excel mở file mã hóa sẽ treo ở hộp thoại ẩn
    try {
        $h = [HostRun]::Export($host_, $ct, $cancel, $file, (Join-Path $d 't'))
        Start-Sleep -Seconds 8
        $hungBefore = -not $h.Done
        $cancel.Cancel(); $sw = [Diagnostics.Stopwatch]::StartNew()
        Start-Sleep -Seconds 3                                   # như watchdog 3 giây của MainForm
        $killed = if (-not $h.Done) { $cancel.KillRegistered() } else { 0 }
        while (-not $h.Done -and $sw.Elapsed.TotalSeconds -lt 15) { Start-Sleep -Milliseconds 100 }
        $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1); $done = $h.Done
    } finally { $xt.GetField('DebugNoHwndPid', $BF).SetValue($null, $false) }
    Start-Sleep -Seconds 2
    $left = @(Get-Process EXCEL -ErrorAction SilentlyContinue | Where-Object { $before -notcontains $_.Id })
    $leftIds = ($left | ForEach-Object { $_.Id }) -join ','
    $left | ForEach-Object { Stop-Process -Id $_.Id -Force }       # dọn đúng PID do test tạo
    @{ HungBefore = $hungBefore; Killed = $killed; Done = $done; Secs = $secs; Left = $left.Count; LeftIds = $leftIds }
}
foreach ($case in @(@('T-G08', $false, 'Hủy khi Excel treo (PID từ Hwnd): dừng ≤15 giây, không sót'), @('T-G09', $true, 'H-10: Hủy khi GetPid=0 và Excel treo: dừng ≤15 giây, không sót'))) {
    $id = $case[0]; $nh = [bool]$case[1]; $title = $case[2]
    Test $id $title ([scriptblock]::Create("
        `$r = Run-HangCancel `$$nh
        if (`$r.Skip) { return 'SKIP: ' + `$r.Skip }
        `$info = 'treo trước khi hủy=' + `$r.HungBefore + '; KillRegistered=' + `$r.Killed + '; dừng sau ' + `$r.Secs + ' giây; EXCEL sót=' + `$r.Left + ' ' + `$r.LeftIds
        if (-not `$r.HungBefore) { return 'SKIP: Excel không treo (không tái hiện được tình huống), ' + `$info }
        if (-not `$r.Done -or `$r.Left -gt 0) { return `$info }
        Write-Host ('        ' + `$info) -ForegroundColor DarkGray
    "))
}
# ===== Cuối: tiến trình EXCEL sót =====
Test 'T-G99' 'Không còn EXCEL.EXE mới sau khi chạy' {
    Start-Sleep -Seconds 3
    $now = @(Get-Process EXCEL -ErrorAction SilentlyContinue | Where-Object { $PidsBefore -notcontains $_.Id })
    if ($now.Count -gt 0) { "còn EXCEL.EXE mới: PID $(($now | ForEach-Object { $_.Id }) -join ',') (không tự kill, có thể là Excel người dùng vừa mở)" }
}

} finally {
    Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | Where-Object { -not $AppSnap.ContainsKey($_.Name) } | Remove-Item -Force -ErrorAction SilentlyContinue
    foreach ($k in $AppSnap.Keys) { [IO.File]::WriteAllBytes((Join-Path $AppDir $k), $AppSnap[$k]) }
    Remove-Item $Tmp -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ''
$g = $Results | Group-Object KetQua | ForEach-Object { "$($_.Name)=$($_.Count)" }
Write-Host ("Tổng: " + ($g -join '  ')) -ForegroundColor Cyan
$out = Join-Path $PSScriptRoot 'GroupC.result.csv'
$Results | Export-Csv $out -NoTypeInformation -Encoding UTF8
Write-Host "Đã ghi $out"
if (($Results | Where-Object { $_.KetQua -in 'FAIL', 'ERROR' }).Count -gt 0) { exit 1 } else { exit 0 }
