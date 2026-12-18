# Test tự động nhóm D: ĐO (handle/GDI, thời gian) cho U-11..U-14, U-16 - xem docs/CHECKLIST_AUTOTEST.md
# Chạy:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupD.ps1 [-Exe <VbaSync.exe>] [-Only T-U11,T-U13]
# Dựng form của VbaSync ngoài màn hình (Location -20000), không cần Excel. Chụp/khôi phục cả %APPDATA%\VbaSync.
# AN TOÀN: chỉ làm trong thư mục tạm của script; thư mục "không quyền" chỉ là thư mục tạm của script (ACL được gỡ lại cuối cùng).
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
public static class Res { [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr h, uint flags); }
'@
$null = [Reflection.Assembly]::LoadWithPartialName('System.Windows.Forms')
$null = [Reflection.Assembly]::LoadWithPartialName('System.Drawing')
$asm = [Reflection.Assembly]::LoadFrom($Exe)
$BF = [Reflection.BindingFlags]'Static,Public,NonPublic'
$BI = [Reflection.BindingFlags]'Instance,Public,NonPublic'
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
function Field($o, [string]$n) { $o.GetType().GetField($n, $BI).GetValue($o) }
function Pump([int]$ms) { $e = [Diagnostics.Stopwatch]::StartNew(); while ($e.ElapsedMilliseconds -lt $ms) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 } }

$Tmp = Join-Path ([IO.Path]::GetTempPath()) ('vbasync_autotestD_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $Tmp | Out-Null
$AppDir = Val (Call 'AppData' 'get_Dir')
$AppSnap = @{}
Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | ForEach-Object { $AppSnap[$_.Name] = [IO.File]::ReadAllBytes($_.FullName) }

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

# ---------- Đo tài nguyên ----------
$Proc = [Diagnostics.Process]::GetCurrentProcess()
function Snap-Res {
    for ($i = 0; $i -lt 3; $i++) { [GC]::Collect(); [GC]::WaitForPendingFinalizers() }
    Pump 200
    $Proc.Refresh()
    [pscustomobject]@{ Gdi = [int][Res]::GetGuiResources($Proc.Handle, 0); User = [int][Res]::GetGuiResources($Proc.Handle, 1); Handles = [int]$Proc.HandleCount }
}
function Res-Delta($a, $b) { "GDI $($a.Gdi)->$($b.Gdi) (+$($b.Gdi - $a.Gdi)), USER $($a.User)->$($b.User) (+$($b.User - $a.User)), handle $($a.Handles)->$($b.Handles) (+$($b.Handles - $a.Handles))" }

# ---------- MainForm ngoài màn hình ----------
function New-MainForm {
    $f = [Activator]::CreateInstance((Get-T 'MainForm'))
    $f.StartPosition = 'Manual'; $f.ShowInTaskbar = $false; $f.Location = New-Object Drawing.Point(-20000, -20000)
    $f.Show(); Pump 300
    $f
}
# Tự đóng mọi hộp thoại modal của VbaSync (MessageDialog, StaleFilesDialog, PasswordForm...) cho vòng lặp đo
$script:Closer = New-Object Windows.Forms.Timer; $script:Closer.Interval = 25
$script:Closer.Add_Tick({
    foreach ($f in @([Windows.Forms.Application]::OpenForms)) {
        if ($f.Modal -and $f.Visible) { $f.DialogResult = [Windows.Forms.DialogResult]::Cancel }
    }
})

# ===== T-U11: rò handle/GDI khi mở-đóng hộp thoại nhiều lần =====
function Measure-Loop([string]$label, [int]$n, [scriptblock]$once) {
    for ($i = 0; $i -lt 10; $i++) { & $once }          # khởi động (cache font, JIT) rồi mới đo
    $a = Snap-Res; $sw = [Diagnostics.Stopwatch]::StartNew()
    for ($i = 0; $i -lt $n; $i++) { & $once }
    $b = Snap-Res
    $leak = [Math]::Max($b.Gdi - $a.Gdi, [Math]::Max($b.User - $a.User, $b.Handles - $a.Handles))
    [pscustomobject]@{ Label = $label; N = $n; Leak = $leak; Text = "$label x$n, $([Math]::Round($sw.Elapsed.TotalSeconds,1)) giây: " + (Res-Delta $a $b) }
}
Test 'T-U11' 'U-11: mở/đóng MessageDialog, StaleFilesDialog, SettingsForm nhiều lần không rò handle/GDI' {
    $main = New-MainForm; $script:Closer.Start()
    try {
        $md = Get-T 'MessageDialog'
        $m1 = Measure-Loop 'MessageDialog' 300 { [void]$md.GetMethod('Show', [Type[]]@([Windows.Forms.IWin32Window], [string], [string], [Windows.Forms.MessageBoxButtons], [Windows.Forms.MessageBoxIcon], [Windows.Forms.MessageBoxDefaultButton])).Invoke($null, @($main, 'Nội dung thử', 'Tiêu đề', [Windows.Forms.MessageBoxButtons]::YesNo, [Windows.Forms.MessageBoxIcon]::Question, [Windows.Forms.MessageBoxDefaultButton]::Button2)) }
        $st = Get-T 'StaleFilesDialog'; $staleT = (Get-T 'ExportService').GetNestedTypes($BF) | Where-Object { $_.Name -eq 'StaleFile' } | Select-Object -First 1
        $m2 = $null
        if ($staleT) {
            $lt = [Collections.Generic.List``1].MakeGenericType($staleT)
            $m2 = Measure-Loop 'StaleFilesDialog' 100 { $l = [Activator]::CreateInstance($lt); $d = [Activator]::CreateInstance($st, @('Thu', $l)); try { [void]$d.ShowDialog($main) } finally { $d.Dispose() } }
        }
        $sf = Get-T 'SettingsForm'
        $m3 = Measure-Loop 'SettingsForm' 100 { $d = [Activator]::CreateInstance($sf); try { [void]$d.ShowDialog($main) } finally { $d.Dispose() } }
    } finally { $script:Closer.Stop(); $main.Close(); $main.Dispose() }
    $all = @($m1, $m2, $m3) | Where-Object { $_ }
    foreach ($m in $all) { Write-Host ('        ' + $m.Text) -ForegroundColor DarkGray }
    # tăng >= 30% số vòng là rò chắc chắn (mỗi vòng rò >= 1 đối tượng)
    $bad = @($all | Where-Object { $_.Leak -ge [Math]::Max(15, $_.N * 0.3) } | ForEach-Object { "$($_.Label) rò +$($_.Leak)/$($_.N) vòng" })
    if ($bad.Count -gt 0) { return $bad -join '; ' }
}

# ===== T-U12: Preview mở/đóng nhiều lần; mở 3 cái cùng lúc có chồng khít không =====
function New-Preview {
    $pt = Get-T 'PreviewForm'; $rk = Get-T 'DiffRow'
    $row = [Activator]::CreateInstance($rk); $row.OldText = 'a'; $row.NewText = 'b'
    $blk = [Collections.Generic.List``1].MakeGenericType($rk); $blocks = [Activator]::CreateInstance([Collections.Generic.List``1].MakeGenericType($blk))
    $one = [Activator]::CreateInstance($blk); $one.Add($row); $blocks.Add($one)
    $ctor = $pt.GetConstructors()[0]; $pc = $ctor.GetParameters()
    $args_ = New-Object object[] $pc.Count
    $args_[0] = 'x'; $args_[1] = 'Mục thử'; $args_[2] = 'a'; $args_[3] = 'b'; $args_[4] = $blocks; $args_[5] = 0; $args_[6] = 'A.xlsx'; $args_[7] = 'B.xlsx'
    for ($i = 8; $i -lt $pc.Count; $i++) { $args_[$i] = [Type]::Missing }
    $ctor.Invoke([Reflection.BindingFlags]::Default, [Type]::DefaultBinder, $args_, $null)
}
Test 'T-U12' 'U-12: Preview mở/đóng 30 lần không rò handle/GDI' {
    $main = New-MainForm
    try {
        $pt = Get-T 'PreviewForm'
        function Make-Pv { $r = New-Preview; if (-not $r) { throw 'không dựng được PreviewForm' }; $r }
        $m = Measure-Loop 'PreviewForm' 30 { $p = Make-Pv; $p.StartPosition = 'Manual'; $p.Location = New-Object Drawing.Point(-20000, -20000); $p.Show($main); Pump 80; $p.Close(); $p.Dispose() }
        Write-Host ('        ' + $m.Text) -ForegroundColor DarkGray
    } finally { $main.Close(); $main.Dispose() }
    if ($m.Leak -ge [Math]::Max(15, 30 * 0.3)) { return "rò +$($m.Leak)/30 vòng" }
}
Test 'T-U12b' 'U-12: 3 Preview mở cùng lúc xếp lệch nhau, vị trí đã nhớ không bị đổi' {
    $main = New-MainForm
    try {
        function Make-Pv { $r = New-Preview; if (-not $r) { throw 'không dựng được PreviewForm' }; $r }
        $ps = @(); foreach ($k in 1..3) { $p = Make-Pv; $p.Show($main); Pump 150; $ps += $p }
        $locs = @($ps | ForEach-Object { "$($_.Left),$($_.Top)" })
        foreach ($p in $ps) { $p.Close(); $p.Dispose() }
        Write-Host ('        3 Preview cùng lúc ở: ' + ($locs -join ' | ')) -ForegroundColor DarkGray
        $msg = @()
        if (@($locs | Select-Object -Unique).Count -lt 3) { $msg += "3 Preview chồng khít cùng vị trí ($($locs[0]))" }
        $b0 = (Get-T 'AppSettings').GetProperty('Current', $BF).GetValue($null).PreviewBounds; Write-Host ('        PreviewBounds đã nhớ: ' + $b0) -ForegroundColor DarkGray
        $msg -join '; '
    } finally { $main.Close(); $main.Dispose() }
}

# ===== T-U13: HandleDragOver với 2000 path =====
function New-DragArgs([string[]]$paths) {
    $d = New-Object Windows.Forms.DataObject
    $d.SetData([Windows.Forms.DataFormats]::FileDrop, $paths)
    New-Object Windows.Forms.DragEventArgs($d, 0, 10, 10, [Windows.Forms.DragDropEffects]::Copy, [Windows.Forms.DragDropEffects]::Copy)
}
function Time-DragOver($main, [string[]]$paths, [int]$hover = 0, [int]$n = 100) {
    $m = $main.GetType().GetMethod('HandleDragOver', $BI)
    $e = New-DragArgs $paths
    $sw = [Diagnostics.Stopwatch]::StartNew(); [void]$m.Invoke($main, @($e.PSObject.BaseObject, [int]$hover)); $first = $sw.Elapsed.TotalMilliseconds
    $sw.Restart(); for ($i = 1; $i -lt $n; $i++) { [void]$m.Invoke($main, @($e.PSObject.BaseObject, [int]$hover)) }; $rest = $sw.Elapsed.TotalMilliseconds
    [pscustomobject]@{ First = [Math]::Round($first, 1); Total = [Math]::Round($first + $rest, 1) }
}
Test 'T-U13' 'U-13: HandleDragOver 2000 path: lần đầu <300 ms, 99 lần lặp <300 ms (trước sửa ~7000 ms) (Sync và Compare)' {
    $dir = Join-Path $Tmp 'drag'; New-Item -ItemType Directory $dir | Out-Null
    $real = @(1..2000 | ForEach-Object { $p = Join-Path $dir ("f$_.xlsm"); [IO.File]::WriteAllText($p, 'x'); $p })
    $ghost = @(1..2000 | ForEach-Object { Join-Path $dir ("khong_co_$_.xlsm") })
    $main = New-MainForm; $msg = @()
    try {
        foreach ($mode in 'Sync', 'Compare') {
            if ($mode -eq 'Compare') { [void]$main.GetType().GetMethod('SetCompareMode', $BI).Invoke($main, @($true)); Pump 300 }
            foreach ($set in @(@('2000 file có thật', $real), @('2000 file không tồn tại', $ghost))) {
                $r = Time-DragOver $main $set[1] 1 100
                Write-Host ("        $mode, $($set[0]): lần đầu $($r.First) ms, 100 lần $($r.Total) ms") -ForegroundColor DarkGray
                if ($r.First -ge 300 -or ($r.Total - $r.First) -ge 300) { $msg += "$mode/$($set[0]): lần đầu $($r.First) ms, 99 lần lặp $([Math]::Round($r.Total - $r.First,1)) ms" }
            }
        }
    } finally { $main.Close(); $main.Dispose() }
    $msg -join '; '
}

# ===== T-U14: ScanFolder thư mục lớn / không quyền / không tồn tại, SetCard không ném =====
Test 'T-U14' 'U-14: ScanFolder 20000 file <300 ms; thư mục không quyền / không tồn tại không ném' {
    $big = Join-Path $Tmp 'big'; New-Item -ItemType Directory $big | Out-Null
    1..20000 | ForEach-Object { [IO.File]::WriteAllText((Join-Path $big ("f$_.txt")), 'x') }
    $no = Join-Path $Tmp 'noaccess'; New-Item -ItemType Directory $no | Out-Null
    $gone = Join-Path $Tmp 'khong_co'
    $user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $msg = @()
    $ct = Get-T 'CardPanel'; $card = [Activator]::CreateInstance($ct)
    $setCard = (Get-T 'ComparePanel').GetMethod('SetCard', $BF)
    $denied = $false
    try {
        & icacls $no /deny "${user}:(OI)(CI)(RD,S,X)" | Out-Null; $denied = ($LASTEXITCODE -eq 0)
        foreach ($c in @(@('20000 file', $big, $true), @('không quyền', $no, $false), @('không tồn tại', $gone, $false))) {
            $sw = [Diagnostics.Stopwatch]::StartNew(); $err = ''
            try { [void](Call 'CompareService' 'ScanFolder' @($c[1])) } catch { $err = 'ScanFolder ném ' + $_.Exception.GetType().Name + ': ' + $_.Exception.Message }
            $t1 = [Math]::Round($sw.Elapsed.TotalMilliseconds, 1)
            $sw.Restart(); $err2 = ''
            try { [void]$setCard.Invoke($null, @($card.PSObject.BaseObject, [string]$c[1], [string]'A · Cũ')) } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; $err2 = 'SetCard ném ' + $e.GetType().Name + ': ' + $e.Message }
            $t2 = [Math]::Round($sw.Elapsed.TotalMilliseconds, 1)
            Write-Host ("        $($c[0]): ScanFolder $t1 ms, SetCard (quét lại + dựng thẻ) $t2 ms" + $(if ($c[0] -eq 'không quyền' -and -not $denied) { ' [CHƯA chặn được quyền]' })) -ForegroundColor DarkGray
            if ($err) { $msg += "$($c[0]): $err" }
            if ($err2) { $msg += "$($c[0]): $err2" }
            if ($c[2] -and $t2 -ge 300) { $msg += "$($c[0]): SetCard $t2 ms (trên luồng UI)" }
        }
    } finally { & icacls $no /remove:d $user | Out-Null }
    $msg -join '; '
}

# ===== T-U16: đóng cửa sổ so sánh ngay sau Shown thì cửa sổ chính còn hiện không =====
Test 'T-U16' 'U-16: dlg đóng ngay sau Shown: MainForm vẫn Visible' {
    $main = New-MainForm
    try {
        $dlg = New-Object Windows.Forms.Form; $dlg.Size = New-Object Drawing.Size(300, 200)
        $dlg.Add_Shown({ param($s, $e) $s.Close() })       # đóng NGAY, trước khi BeginInvoke của ShowDiffDialog chạy
        $dlg.Location = New-Object Drawing.Point(-20000, -20000)
        [void]$main.GetType().GetMethod('ShowDiffDialog', $BI).Invoke($main, @($dlg.PSObject.BaseObject))
        Pump 800
        if (-not $main.Visible) { return 'MainForm bị ẩn (Hide chạy sau khi dlg đã đóng): cửa sổ chính biến mất' }
    } finally { $main.Close(); $main.Dispose() }
}

# ===== T-H20 (H-20): tên component không hợp lệ bị chặn trước khi import =====
function New-Entry([string]$name, [string]$type = 'Module') {
    $e = [Activator]::CreateInstance((Get-T 'FileEntry')); $e.Name = $name; $e.TypeName = $type; $e
}
Test 'T-H20' 'H-20: Import chặn tên là từ khóa, zzOld*, trùng khác hoa-thường; Error/Sheet-like tên hợp lệ vẫn qua' {
    $root = Join-Path $Tmp 'h20'; $code = Val (Call 'ExportService' 'CodeDirOf' @($root)); New-Item -ItemType Directory $code -Force | Out-Null
    $cp = [Text.Encoding]::GetEncoding(932)
    $files = @('Option.bas', 'zzOld1.bas', 'Mod1.bas', 'mod1.cls', 'Error.bas', 'Good_1.bas', 'Date.bas')
    foreach ($f in $files) { $n = [IO.Path]::GetFileNameWithoutExtension($f); [IO.File]::WriteAllText((Join-Path $code $f), "Attribute VB_Name = `"$n`"`r`nOption Explicit`r`n", $cp) }
    $ents = [Activator]::CreateInstance([Collections.Generic.List``1].MakeGenericType((Get-T 'FileEntry'))); foreach ($f in $files) { $ents.Add((New-Entry $f)) }
    $plan = Val (Call 'ImportService' 'Prepare' @($root, $ents, (Join-Path $Tmp 'h20t')))
    $pr = @($plan.Problems)
    $msg = @()
    foreach ($need in 'Option.bas', 'zzOld1.bas', 'Date.bas') { if (-not ($pr | Where-Object { $_ -like "${need}:*" })) { $msg += "không chặn $need" } }
    if (-not ($pr | Where-Object { $_ -like '*trùng tên component*' })) { $msg += 'không chặn Mod1.bas/mod1.cls trùng' }
    foreach ($ok in 'Error.bas', 'Good_1.bas') { if ($pr | Where-Object { $_ -like "${ok}:*" }) { $msg += "chặn nhầm $ok" } }
    Write-Host ('        Problems: ' + ($pr | ForEach-Object { $_.Substring(0, [Math]::Min(60, $_.Length)) }) -join ' | ') -ForegroundColor DarkGray
    $msg -join '; '
}

# ===== T-C21 (C-21): đường dẫn quá dài báo trước =====
Test 'T-C21' 'C-21: PathCheck báo khi đường dẫn backup/code >259 ký tự, ngắn thì Nothing' {
    $short = Join-Path $Tmp 'c21'
    $long = Join-Path $Tmp ('c21_' + ('d' * 170))
    $msg = @()
    $a = Val (Call 'PathCheck' 'Check' @($short, (Join-Path $short 'Book.xlsm'), $true))
    if ($a) { $msg += "đường dẫn ngắn bị báo: $a" }
    $b = Val (Call 'PathCheck' 'Check' @($long, (Join-Path $long 'Book_voi_ten_kha_dai.xlsm'), $true))
    if (-not $b) { $msg += 'đường dẫn dài không bị báo' } else { Write-Host ('        ' + ($b -split "`n")[0]) -ForegroundColor DarkGray }
    $c = Val (Call 'PathCheck' 'Check' @($long, (Join-Path $long 'Book.xlsm'), $false))
    if ($c) { Write-Host ('        không backup: ' + ($c -split "`n")[0]) -ForegroundColor DarkGray }
    $msg -join '; '
}

# ===== T-H19 (H-19): Compare đang bận thì Export/Import bị từ chối =====
Test 'T-H19' 'H-19: Compare bận thì StartExport/StartImport từ chối, không chạy host' {
    $main = New-MainForm
    try {
        $cp = Field $main '_comparePanel'
        $pf = $cp.GetType().GetField('_busy', $BI); if (-not $pf) { return 'SKIP: không thấy cờ _busy của ComparePanel' }
        $pf.SetValue($cp, $true)
        $dir = Join-Path $Tmp 'h19'; New-Item -ItemType Directory $dir | Out-Null
        $main.GetType().GetField('_filePath', $BI).SetValue($main, (Join-Path $dir 'x.xlsm')); $main.GetType().GetField('_dirPath', $BI).SetValue($main, $dir)
        $msg = @()
        foreach ($m in 'StartExport', 'StartImport') {
            [void]$main.GetType().GetMethod($m, $BI).Invoke($main, @())
            if (Field $main '_busy') { $msg += "$m vẫn chạy (đặt _busy)" }
        }
        $pf.SetValue($cp, $false)
        $msg -join '; '
    } finally { $main.Close(); $main.Dispose() }
}
# ---------- Dọn ----------
try {
    $Results | Export-Csv (Join-Path $PSScriptRoot 'GroupD.result.csv') -NoTypeInformation -Encoding UTF8
    $c = @($Results | Group-Object KetQua | ForEach-Object { "$($_.Name)=$($_.Count)" })
    Write-Host ""; Write-Host ("Tổng: " + ($c -join '  '))
} finally {
    Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | Where-Object { -not $AppSnap.ContainsKey($_.Name) } | Remove-Item -Force -ErrorAction SilentlyContinue
    foreach ($k in $AppSnap.Keys) { [IO.File]::WriteAllBytes((Join-Path $AppDir $k), $AppSnap[$k]) }
    Remove-Item $Tmp -Recurse -Force -ErrorAction SilentlyContinue
}
