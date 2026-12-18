# Test tự động nhóm E: H-01 (gõ mật khẩu project VBA khi mất focus), H-02 (DialogWatcher không đóng hộp thoại có sẵn) - xem docs/CHECKLIST_AUTOTEST.md
# Chạy:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupE.ps1 [-Exe <VbaSync.exe>] [-Locked <file .xlsm project VBA bị khóa>] [-Only T-K01]
# AN TOÀN:
#  - Chỉ dùng BẢN SAO của file khóa (mặc định test\samples\FEV案件管理システム.xlsm) trong thư mục tạm; mật khẩu thử là chuỗi giả "Zq9dummy" (sai), KHÔNG dùng mật khẩu thật.
#  - Có hiện một cửa sổ nhỏ "VbaSync-canary" của script (cửa sổ này giả làm "ứng dụng của người dùng" bị giành focus). Đừng gõ phím trong lúc chạy.
#  - Chỉ dừng đúng PID Excel do chính test tạo (nếu không tự thoát); không đụng Excel/Word/BricsCAD của người dùng.
param(
    [string]$Exe = '',
    [string]$Locked = '',
    [string[]]$Only = @()
)
$ErrorActionPreference = 'Stop'
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot '..\..\src\VbaSync\bin\Debug\net48\VbaSync.exe' }
$Exe = (Resolve-Path $Exe).Path
if (-not $Locked) { $Locked = Join-Path $PSScriptRoot '..\samples\FEV案件管理システム.xlsm' }

Add-Type -ReferencedAssemblies System.Windows.Forms -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Threading; using System.Windows.Forms;
public static class Fg {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  public static bool Steal(IntPtr target) {
    IntPtr fg = GetForegroundWindow(); uint p; uint fgT = GetWindowThreadProcessId(fg, out p); uint me = GetCurrentThreadId();
    bool at = fgT != me && AttachThreadInput(me, fgT, true);
    bool ok = SetForegroundWindow(target);
    if (at) AttachThreadInput(me, fgT, false);
    return GetForegroundWindow() == target;
  }
}
public class RunHolder { public volatile bool Done; public string Error; public int Attempts; public string Result; }
public static class HostRun {
  public static RunHolder Export(object host, Type cancelType, object cancel, string file, string tmp, string pw) {
    var h = new RunHolder();
    var t = new Thread(() => {
      try {
        cancelType.GetProperty("Current", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).SetValue(null, cancel, null);
        Action<string> prog = s => { };
        Func<int, string> prov = a => { h.Attempts = a; return pw; };
        Func<List<string>, bool> conf = l => false;
        host.GetType().GetMethod("Export").Invoke(host, new object[] { file, tmp, prog, prov, conf });
        h.Result = "OK";
      } catch (Exception e) { var b = e.GetBaseException(); h.Error = b.GetType().Name + ": " + b.Message; }
      finally { h.Done = true; }
    });
    t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
    return h;
  }
  // Hộp thoại MessageBox (#32770) của chính tiến trình này, chạy trên luồng riêng
  public static Thread Box(string text, string title) {
    var t = new Thread(() => { MessageBox.Show(text, title); }); t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start(); return t;
  }
}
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
function Pump([int]$ms) { $e = [Diagnostics.Stopwatch]::StartNew(); while ($e.ElapsedMilliseconds -lt $ms) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 } }

$Tmp = Join-Path ([IO.Path]::GetTempPath()) ('vbasync_autotestE_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $Tmp | Out-Null
$AppDir = Val (Call 'AppData' 'get_Dir')
$AppSnap = @{}
Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | ForEach-Object { $AppSnap[$_.Name] = [IO.File]::ReadAllBytes($_.FullName) }
$PidsBefore = @(Get-Process EXCEL -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })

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

# ===== T-K01 (H-02): DialogWatcher không đóng hộp thoại có sẵn, vẫn đóng hộp thoại mới =====
Test 'T-K01' 'H-02: DialogWatcher bỏ qua hộp thoại có sẵn của tiến trình, chỉ đóng hộp thoại mới' {
    $nw = Get-T 'NativeWin'; $dw = (Get-T 'VbeCompiler').GetNestedTypes($BI -bor $BF) | Where-Object { $_.Name -eq 'DialogWatcher' } | Select-Object -First 1
    $myPid = $PID
    $old = [HostRun]::Box('Hộp thoại CỦA NGƯỜI DÙNG (có sẵn)', 'VbaSync-test-old'); Start-Sleep -Milliseconds 700
    $watcher = [Activator]::CreateInstance($dw, $BI, $null, @([int]$myPid), $null)
    $new = $null; $msg = @()
    try {
        Start-Sleep -Milliseconds 300
        $new = [HostRun]::Box('Hộp thoại mới (lỗi compile giả)', 'VbaSync-test-new')
        $closedNew = $new.Join(4000)
        $oldAlive = $old.IsAlive
        $text = $dw.GetField('Text', $BI -bor [Reflection.BindingFlags]::Public).GetValue($watcher)
        if (-not $oldAlive) { $msg += 'hộp thoại có sẵn bị đóng' }
        if (-not $closedNew) { $msg += 'hộp thoại mới không bị đóng (watcher không hoạt động)' }
        if ($text -and $text -like '*CỦA NGƯỜI DÙNG*') { $msg += 'watcher đã đọc chữ của hộp thoại có sẵn' }
        Write-Host ("        có sẵn còn sống=$oldAlive; mới đã đóng=$closedNew; Text watcher='$text'") -ForegroundColor DarkGray
    } finally {
        $watcher.Dispose()
        # dọn: đóng hộp thoại có sẵn của chính test
        foreach ($d in @(Val (Call 'NativeWin' 'Dialogs' @([int]$myPid)))[0]) { [void](Call 'NativeWin' 'CloseWindow' @($d)) }
        [void]$old.Join(3000)
    }
    $msg -join '; '
}

# ===== Chuẩn bị file khóa =====
function Get-LockedCopy([string]$tag) {
    if (-not (Test-Path $Locked)) { return $null }
    $d = Join-Path $Tmp $tag; New-Item -ItemType Directory $d | Out-Null
    $f = Join-Path $d 'Locked.xlsm'; Copy-Item $Locked $f; $f
}
function New-Host { [Activator]::CreateInstance((Get-T 'ExcelHost')) }
function Kill-NewExcel { $n = @(Get-Process EXCEL -ErrorAction SilentlyContinue | Where-Object { $PidsBefore -notcontains $_.Id }); $n | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }; $n.Count }

# ===== T-K02: Export file khóa với mật khẩu SAI: kết thúc rõ ràng, không sót Excel =====
Test 'T-K02' 'Export file khóa project, mật khẩu sai: hỏi tối đa 3 lần, báo lỗi rõ, không sót EXCEL, ≤120 giây' {
    $f = Get-LockedCopy 'k02'; if (-not $f) { return "SKIP: không thấy file khóa $Locked" }
    $ct = Get-T 'CancelSource'; $cancel = [Activator]::CreateInstance($ct)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $h = [HostRun]::Export((New-Host), $ct, $cancel, $f, (Join-Path $Tmp 'k02t'), 'Zq9dummy')
    while (-not $h.Done -and $sw.Elapsed.TotalSeconds -lt 120) { Pump 100 }
    $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
    if (-not $h.Done) { $cancel.Cancel(); Start-Sleep 3; $cancel.KillRegistered() | Out-Null; Pump 3000 }
    Start-Sleep -Seconds 2; $left = Kill-NewExcel
    Write-Host ("        $secs giây; số lần hỏi mật khẩu=$($h.Attempts); kết quả: $($h.Error)$($h.Result)") -ForegroundColor DarkGray
    $msg = @()
    if (-not $h.Done) { $msg += 'quá 120 giây' }
    if ($h.Result -eq 'OK') { $msg += 'Export thành công với mật khẩu giả (không thể)' }
    if ($h.Attempts -gt 3) { $msg += "hỏi $($h.Attempts) lần" }
    if ($left -gt 0) { $msg += "sót $left EXCEL.EXE (đã dừng bằng PID)" }
    $msg -join '; '
}

# ===== T-K03 (H-01): có cửa sổ khác giành focus liên tục trong lúc gõ mật khẩu: không ký tự nào lọt sang cửa sổ đó =====
Test 'T-K03' 'H-01: cửa sổ khác giành focus lúc mở khóa: không ký tự/Enter nào lọt sang cửa sổ đó' {
    $f = Get-LockedCopy 'k03'; if (-not $f) { return "SKIP: không thấy file khóa $Locked" }
    $canary = New-Object Windows.Forms.Form
    $canary.Text = 'VbaSync-canary (cửa sổ thử, đừng gõ phím)'; $canary.Size = New-Object Drawing.Size(420, 140); $canary.StartPosition = 'Manual'
    $canary.Location = New-Object Drawing.Point(40, 40); $canary.TopMost = $false
    $tb = New-Object Windows.Forms.TextBox; $tb.Multiline = $true; $tb.Dock = 'Fill'; $canary.Controls.Add($tb)
    $canary.Show(); Pump 300
    $steals = 0; $stolenWhileDlg = 0; $dlgSeen = 0
    $ct = Get-T 'CancelSource'; $cancel = [Activator]::CreateInstance($ct)
    try {
        $h = [HostRun]::Export((New-Host), $ct, $cancel, $f, (Join-Path $Tmp 'k03t'), 'Zq9dummy')
        $sw = [Diagnostics.Stopwatch]::StartNew()
        while (-not $h.Done -and $sw.Elapsed.TotalSeconds -lt 150) {
            # có hộp thoại mật khẩu của một Excel mới (không phải Excel của người dùng) thì cướp focus
            foreach ($p in @(Get-Process EXCEL -ErrorAction SilentlyContinue | Where-Object { $PidsBefore -notcontains $_.Id })) {
                $dlg = Val (Call 'NativeWin' 'FindDialogWith' @([int]$p.Id, 5470))
                if ($dlg[0] -ne [IntPtr]::Zero) {
                    $dlgSeen++
                    if ([Fg]::Steal($canary.Handle)) { $stolenWhileDlg++ }
                    $steals++
                    $tb.Focus() | Out-Null
                }
            }
            Pump 20
        }
        $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
        if (-not $h.Done) { $cancel.Cancel(); Start-Sleep 3; $cancel.KillRegistered() | Out-Null; Pump 3000 }
        Pump 500
        $leak = $tb.Text
    } finally { $canary.Close(); $canary.Dispose() }
    Start-Sleep -Seconds 2; $left = Kill-NewExcel
    Write-Host ("        $secs giây; thấy hộp thoại $dlgSeen lần, cướp focus được $stolenWhileDlg lần; hỏi mật khẩu $($h.Attempts) lần; kết quả: $($h.Error)$($h.Result); ký tự lọt vào cửa sổ thử: $($leak.Length)") -ForegroundColor DarkGray
    $msg = @()
    if ($stolenWhileDlg -eq 0) { return "SKIP: không cướp được focus lần nào (dlg thấy $dlgSeen lần), không kết luận được. $($h.Error)" }
    if ($leak.Length -gt 0) { $msg += "$($leak.Length) ký tự lọt sang cửa sổ khác: '$($leak -replace "`r", '\r' -replace "`n", '\n')'" }
    if ($left -gt 0) { $msg += "sót $left EXCEL.EXE (đã dừng bằng PID)" }
    $msg -join '; '
}

# ===== T-K04: đối chứng cho T-K03: cửa sổ thử có bắt được phím không, và TypeText có chặn khi cửa sổ đích không phải foreground =====
Test 'T-K04' 'Đối chứng: TypeText có kiểm foreground chặn đúng; không kiểm thì phím lọt vào cửa sổ foreground (chứng tỏ cửa sổ thử bắt được)' {
    $canary = New-Object Windows.Forms.Form; $canary.Size = New-Object Drawing.Size(420, 140); $canary.StartPosition = 'Manual'; $canary.Location = New-Object Drawing.Point(40, 40)
    $tb = New-Object Windows.Forms.TextBox; $tb.Multiline = $true; $tb.Dock = 'Fill'; $canary.Controls.Add($tb)
    $other = New-Object Windows.Forms.Form; $other.Size = New-Object Drawing.Size(200, 100); $other.StartPosition = 'Manual'; $other.Location = New-Object Drawing.Point(500, 40)
    $canary.Show(); $other.Show(); Pump 300
    $msg = @()
    try {
        if (-not [Fg]::Steal($canary.Handle)) { return 'SKIP: không đưa được cửa sổ thử lên foreground' }
        $tb.Focus() | Out-Null; Pump 200
        # 1) đích là cửa sổ KHÁC (không phải foreground): phải từ chối và không gõ gì
        $r1 = Val (Call 'NativeWin' 'TypeText' @('abc', $other.Handle)); Pump 300
        if ($r1[0]) { $msg += 'TypeText báo đã gõ dù đích không phải foreground' }
        if ($tb.Text.Length -gt 0) { $msg += "ký tự lọt vào cửa sổ foreground: '$($tb.Text)'" }
        # 2) đích đúng là foreground: gõ được
        $r2 = Val (Call 'NativeWin' 'TypeText' @('abc', $canary.Handle)); Pump 400
        if (-not $r2[0] -or $tb.Text -ne 'abc') { $msg += "gõ vào đúng cửa sổ foreground không ra 'abc' (ra '$($tb.Text)')" }
        Write-Host ("        đích khác: gõ=$($r1[0]); đích foreground: gõ=$($r2[0]), cửa sổ thử nhận '$($tb.Text)'") -ForegroundColor DarkGray
    } finally { $canary.Close(); $other.Close(); $canary.Dispose(); $other.Dispose() }
    $msg -join '; '
}
# ===== T-K99 =====
Test 'T-K99' 'Không còn EXCEL.EXE mới sau khi chạy' {
    Start-Sleep -Seconds 1
    $n = @(Get-Process EXCEL -ErrorAction SilentlyContinue | Where-Object { $PidsBefore -notcontains $_.Id })
    if ($n.Count -gt 0) { "còn EXCEL PID: $(($n | ForEach-Object { $_.Id }) -join ',')" }
}

try {
    $Results | Export-Csv (Join-Path $PSScriptRoot 'GroupE.result.csv') -NoTypeInformation -Encoding UTF8
    $c = @($Results | Group-Object KetQua | ForEach-Object { "$($_.Name)=$($_.Count)" })
    Write-Host ""; Write-Host ("Tổng: " + ($c -join '  '))
} finally {
    Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | Where-Object { -not $AppSnap.ContainsKey($_.Name) } | Remove-Item -Force -ErrorAction SilentlyContinue
    foreach ($k in $AppSnap.Keys) { [IO.File]::WriteAllBytes((Join-Path $AppDir $k), $AppSnap[$k]) }
    Remove-Item $Tmp -Recurse -Force -ErrorAction SilentlyContinue
}
