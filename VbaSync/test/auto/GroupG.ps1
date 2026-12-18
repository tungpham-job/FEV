# Test tự động nhóm G: BricsCAD thật, các tình huống còn lại - xem docs/CHECKLIST_AUTOTEST.md
#   T-G01 khôi phục backup CAD (UnloadIfLoaded -> Backup.Restore -> Reload)
#   T-G02 project CAD khóa mật khẩu (cần file khóa do người dùng đưa: -LockedDvb <đường dẫn>, không có thì SKIP)
#   T-G03 người dùng mở thêm BricsCAD đúng lúc VbaSync đang đợi BricsCAD khởi động
#   T-G04 Compare hai file .dvb khi BricsCAD đang mở
# Chạy:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupG.ps1 [-Exe <VbaSync.exe>] [-Dvb <file .dvb mẫu>] [-LockedDvb <file .dvb khóa>] [-Only T-G01]
# AN TOÀN: chỉ dùng BẢN SAO trong thư mục tạm; máy đang có bricscad của người dùng thì SKIP cả nhóm; chỉ dừng đúng PID do test tạo.
param(
    [string]$Exe = '',
    [string]$Dvb = '',
    [string]$LockedDvb = '',
    [string[]]$Only = @()
)
$ErrorActionPreference = 'Stop'
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot '..\..\src\VbaSync\bin\Debug\net48\VbaSync.exe' }
$Exe = (Resolve-Path $Exe).Path
if (-not $Dvb) { $Dvb = Join-Path $PSScriptRoot '..\samples\QASProject.dvb' }

Add-Type -TypeDefinition @'
using System; using System.Threading;
public class RunHolder { public volatile bool Done; public string Error; public string Result; }
public static class HostRun {
  public static RunHolder Export(object host, Type cancelType, object cancel, string file, string tmp) {
    var h = new RunHolder();
    var t = new Thread(() => {
      try {
        cancelType.GetProperty("Current", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).SetValue(null, cancel, null);
        Action<string> prog = s => { };
        var r = host.GetType().GetMethod("Export").Invoke(host, new object[] { file, tmp, prog, null, null }) as System.Collections.ICollection;
        h.Result = "OK " + (r == null ? 0 : r.Count);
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
function Pump([int]$ms) { $e = [Diagnostics.Stopwatch]::StartNew(); while ($e.ElapsedMilliseconds -lt $ms) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 } }

$Tmp = Join-Path ([IO.Path]::GetTempPath()) ('vbasync_autotestG_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $Tmp | Out-Null
$AppDir = Val (Call 'AppData' 'get_Dir')
$AppSnap = @{}
Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | ForEach-Object { $AppSnap[$_.Name] = [IO.File]::ReadAllBytes($_.FullName) }
$LogPath = Val (Call 'AppData' 'get_LogPath')
function Log-Since([int]$from) { if (-not (Test-Path $LogPath)) { return @() }; $l = @([IO.File]::ReadAllLines($LogPath)); if ($l.Count -le $from) { return @() }; @($l[$from..($l.Count - 1)]) }
function Log-Count { if (Test-Path $LogPath) { @([IO.File]::ReadAllLines($LogPath)).Count } else { 0 } }
function Cad-Pids { @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^(bricscad|acad)$' } | ForEach-Object { $_.Id }) }
$PidsBefore = Cad-Pids
$UserCad = $PidsBefore.Count -gt 0
function New-Cad { [Activator]::CreateInstance((Get-T 'CadHost')) }
function New-Copy([string]$tag, [string]$name = 'G.dvb') {
    $d = Join-Path $Tmp $tag; New-Item -ItemType Directory $d -Force | Out-Null
    $f = Join-Path $d $name; Copy-Item $Dvb $f; $f
}
function Kill-NewCad { $n = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^(bricscad|acad)$' -and $PidsBefore -notcontains $_.Id }); $n | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }; $n.Count }
$NoMsg = [Action[string]] { param($m) }
$cp932 = [Text.Encoding]::GetEncoding(932)

$Results = New-Object Collections.Generic.List[object]
function Test([string]$id, [string]$name, [scriptblock]$body) {
    if ($Only.Count -gt 0 -and ($Only -notcontains $id)) { return }
    $status = 'PASS'; $detail = ''
    try {
        if ($UserCad) { $r = 'SKIP: máy đang có BricsCAD của người dùng, không chạy để khỏi đụng tới' }
        elseif (-not (Test-Path $Dvb)) { $r = "SKIP: không thấy file mẫu $Dvb" }
        else { $r = & $body }
        if ($r -is [string] -and $r.StartsWith('SKIP')) { $status = 'SKIP'; $detail = $r.Substring(4).Trim(' :') }
        elseif ($r -is [string] -and $r.Length -gt 0) { $status = 'FAIL'; $detail = $r }
    } catch { $status = 'ERROR'; $detail = $_.Exception.Message + ' @ dòng ' + $_.InvocationInfo.ScriptLineNumber + ': ' + $_.InvocationInfo.Line.Trim() }
    $Results.Add([pscustomobject]@{ Id = $id; Ten = $name; KetQua = $status; ChiTiet = $detail })
    $color = @{ PASS = 'Green'; FAIL = 'Red'; ERROR = 'Magenta'; SKIP = 'Yellow' }[$status]
    Write-Host ("[{0}] {1} {2}" -f $status, $id, $name) -ForegroundColor $color
    if ($detail) { Write-Host ("        " + $detail) -ForegroundColor DarkGray }
}
function Info([string]$s) { Write-Host ("        " + $s) -ForegroundColor DarkGray }

# "BricsCAD của người dùng" chạy ở tiến trình riêng, điều khiển COM từ tiến trình PowerShell con (tránh dùng chung RCW với CadHost)
function Cad-Child([string]$code) {
    $c = '$ErrorActionPreference="Stop"; try { $a=[Runtime.InteropServices.Marshal]::GetActiveObject("BricscadApp.AcadApplication"); ' + $code + ' } catch { "ERR:" + $_.Exception.Message }'
    $enc = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($c))
    (& powershell -NoProfile -STA -ExecutionPolicy Bypass -EncodedCommand $enc) -join "`n"
}
function User-Projects { $r = Cad-Child '($a.VBE.VBProjects | ForEach-Object { try { [string]$_.FileName } catch { "" } } | Where-Object { $_ }) -join "|"'; if ($r -like 'ERR:*') { throw $r }; @($r -split '\|' | Where-Object { $_ }) }
function Bricscad-Exe {
    $clsid = (Get-ItemProperty 'HKLM:\SOFTWARE\Classes\BricscadApp.AcadApplication\CLSID').'(default)'
    $cmd = (Get-ItemProperty "HKLM:\SOFTWARE\Classes\WOW6432Node\CLSID\$clsid\LocalServer32" -ErrorAction SilentlyContinue).'(default)'
    if (-not $cmd) { $cmd = (Get-ItemProperty "HKLM:\SOFTWARE\Classes\CLSID\$clsid\LocalServer32").'(default)' }
    ($cmd -replace '\s*/automation\s*$', '' -replace '^"|"$', '').Trim()
}
function Start-UserCad([string]$exe) {
    $proc = Start-Process -FilePath $exe -ArgumentList '/automation' -PassThru
    $proc
}
function Wait-UserCadReady([int]$secs = 60) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $secs) { Start-Sleep -Seconds 2; if ((Cad-Child '"OK"') -eq 'OK') { return $true } }
    $false
}
function Stop-UserCad($proc) {
    try { [void](Cad-Child '$a.Quit(); "OK"') } catch {}
    Start-Sleep -Seconds 3
    if ($proc -and (Get-Process -Id $proc.Id -ErrorAction SilentlyContinue)) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
    # Đợi mọi tiến trình BricsCAD mới (do test tạo) thoát hẳn trước khi sang test sau, tránh test sau gặp BricsCAD đang tắt dở
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ((Cad-Pids | Where-Object { $PidsBefore -notcontains $_ }).Count -gt 0 -and $sw.Elapsed.TotalSeconds -lt 20) { Start-Sleep -Milliseconds 500 }
    Kill-NewCad | Out-Null
    Start-Sleep -Seconds 1
}
function Export-To([string]$file, [string]$outDir, [string]$tmp) {
    $comps = (New-Cad).Export($file, $tmp, $NoMsg, $null, $null)
    $plan = Val (Call 'ExportService' 'Prepare' @($file, $tmp, $outDir, $comps))
    @{ Comps = $comps; Plan = $plan }
}

# ===== T-G01: khôi phục backup file .dvb đang nạp trong BricsCAD =====
Test 'T-G01' 'Khôi phục backup CAD: gỡ project khỏi BricsCAD, ghi đè file, nạp lại; BricsCAD không bị đóng' {
    $bricsExe = Bricscad-Exe; if (-not (Test-Path $bricsExe)) { return "SKIP: không thấy bricscad.exe ($bricsExe)" }
    $dir = Join-Path $Tmp 'g01\code'; New-Item -ItemType Directory $dir -Force | Out-Null
    $f = New-Copy 'g01' 'UserProj.dvb'; $other = New-Copy 'g01o' 'NotLoaded.dvb'
    $orig = (Get-FileHash $f).Hash
    $msg = @()
    # 1. Chưa có BricsCAD nào: không được mở BricsCAD chỉ để gỡ project
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $r0 = Val (Call 'CadHost' 'UnloadIfLoaded' @($f))
    $n0 = (Cad-Pids | Where-Object { $PidsBefore -notcontains $_ }).Count
    Info ("không có BricsCAD: UnloadIfLoaded=$r0 trong $([Math]::Round($sw.Elapsed.TotalSeconds,1)) giây; BricsCAD mới: $n0")
    if ($r0 -ne $false) { $msg += 'chưa có BricsCAD mà UnloadIfLoaded trả True' }
    if ($n0 -gt 0) { $msg += "UnloadIfLoaded mở BricsCAD ($n0 tiến trình)"; Kill-NewCad | Out-Null }
    # 2. Backup bản gốc rồi đổi file thành "trạng thái hiện tại" khác (thêm byte cuối)
    $bk = Val (Call 'BackupService' 'Create' @($dir, $f, 10, $null))
    $fs = [IO.File]::Open($f, 'Append'); $fs.Write([byte[]](1, 2, 3, 4), 0, 4); $fs.Close()
    $cur = (Get-FileHash $f).Hash
    if ($cur -eq $orig) { return 'không tạo được trạng thái hiện tại khác bản backup' }
    $proc = Start-UserCad $bricsExe; $userPid = $proc.Id
    try {
        if (-not (Wait-UserCadReady 60)) { return 'SKIP: BricsCAD tự mở không sẵn sàng sau 60 giây' }
        $ld = Cad-Child ('$a.LoadDVB("' + $f + '"); $a.LoadDVB("' + $other + '"); "OK"'); if ($ld -ne 'OK') { return "SKIP: không nạp được bản sao: $ld" }
        $before = User-Projects
        Info ('BricsCAD (PID ' + $userPid + ') đang nạp: ' + (($before | ForEach-Object { Split-Path $_ -Leaf }) -join ', '))
        # file đang nạp có bị khóa ghi không (để biết vì sao phải gỡ trước)
        $locked = $false; try { $x = [IO.File]::Open($f, 'Open', 'ReadWrite', 'None'); $x.Close() } catch { $locked = $true }
        Info "file đang nạp có bị khóa (không mở độc quyền được): $locked"
        # 3. Project khác (chưa nạp trong BricsCAD) -> không gỡ gì
        $other2 = Join-Path $Tmp 'g01\notloaded2.dvb'; Copy-Item $Dvb $other2
        $r1 = Val (Call 'CadHost' 'UnloadIfLoaded' @($other2))
        if ($r1 -ne $false) { $msg += 'file chưa nạp mà UnloadIfLoaded trả True' }
        if (@(User-Projects).Count -ne $before.Count) { $msg += 'UnloadIfLoaded file chưa nạp làm đổi danh sách project' }
        # 4. Gỡ project đang nạp
        $r2 = Val (Call 'CadHost' 'UnloadIfLoaded' @($f))
        $mid = User-Projects
        Info ('UnloadIfLoaded=' + $r2 + '; sau khi gỡ: ' + (($mid | ForEach-Object { Split-Path $_ -Leaf }) -join ', '))
        if ($r2 -ne $true) { $msg += 'file đang nạp mà UnloadIfLoaded không trả True' }
        if (@($mid | Where-Object { $_ -ieq $f }).Count -ne 0) { $msg += 'project vẫn còn nạp sau UnloadIfLoaded' }
        if (@($mid | Where-Object { $_ -ieq $other }).Count -ne 1) { $msg += 'project khác bị gỡ nhầm' }
        # 5. Ghi đè bằng backup
        $info = (Val (Call 'BackupService' 'List' @($dir)))[0] | Where-Object { -not $_.Summary.IsSafety } | Select-Object -First 1
        if (-not $info) { $info = @((Val (Call 'BackupService' 'List' @($dir)))[0])[0] }
        $safety = $null; $restoreErr = ''
        try { $safety = Val (Call 'BackupService' 'Restore' @($dir, $info, $f, 10)) } catch { $restoreErr = $_.Exception.Message }
        $now = (Get-FileHash $f).Hash
        Info ("Restore: lỗi=[$restoreErr]; file == bản backup gốc: " + ($now -eq $orig) + '; có backup an toàn: ' + ($null -ne $safety))
        if ($restoreErr) { $msg += "Restore lỗi: $restoreErr" }
        elseif ($now -ne $orig) { $msg += 'file sau khôi phục khác bản backup' }
        if (-not $restoreErr -and $null -eq $safety) { $msg += 'không có backup an toàn của trạng thái trước khi khôi phục' }
        # 6. Nạp lại
        Call 'CadHost' 'Reload' @($f) | Out-Null
        $aft = User-Projects
        Info ('sau Reload: ' + (($aft | ForEach-Object { Split-Path $_ -Leaf }) -join ', '))
        if (@($aft | Where-Object { $_ -ieq $f }).Count -ne 1) { $msg += 'sau Reload project không nạp lại' }
        if ($aft.Count -ne $before.Count) { $msg += "số project đổi từ $($before.Count) thành $($aft.Count)" }
        $nc = Cad-Child ('foreach($p in $a.VBE.VBProjects){ try { if([string]$p.FileName -ieq "' + $f + '"){ $p.VBComponents.Count } } catch {} }')
        Info "số component đọc được sau Reload: $nc"
        if ($nc -notmatch '^\d+$' -or [int]$nc -lt 1) { $msg += "project nạp lại nhưng không đọc được component ($nc)" }
        if (-not (Get-Process -Id $userPid -ErrorAction SilentlyContinue)) { $msg += 'BricsCAD đang mở bị đóng' }
    } finally { Stop-UserCad $proc }
    $msg -join '; '
}

# ===== T-G02: project CAD khóa mật khẩu =====
Test 'T-G02' 'Project CAD khóa mật khẩu: Export và Import báo rõ, không treo, không ghi file, không sót project/tiến trình' {
    if (-not $LockedDvb) { return 'SKIP: chưa có file .dvb khóa mật khẩu (truyền -LockedDvb <đường dẫn>; test chỉ chạy trên bản sao)' }
    if (-not (Test-Path $LockedDvb)) { return "SKIP: không thấy $LockedDvb" }
    $d = Join-Path $Tmp 'g02'; New-Item -ItemType Directory $d | Out-Null
    $f = Join-Path $d 'Locked.dvb'; Copy-Item $LockedDvb $f; $h0 = (Get-FileHash $f).Hash
    $msg = @()
    $sw = [Diagnostics.Stopwatch]::StartNew(); $err = ''
    try { [void](New-Cad).Export($f, (Join-Path $d 't'), $NoMsg, $null, $null) } catch { $err = $_.Exception.GetBaseException().Message }
    Start-Sleep -Seconds 3; $left = Kill-NewCad
    Info ("Export: $([Math]::Round($sw.Elapsed.TotalSeconds,1)) giây; lỗi: " + $err.Replace("`r`n", ' '))
    if (-not $err) { $msg += 'Export project khóa mà không báo lỗi' } elseif ($err -notmatch 'khóa') { $msg += 'thông báo Export không nói project bị khóa' }
    if ($left -gt 0) { $msg += "sót $left tiến trình BricsCAD sau Export" }
    $err2 = ''; $sw.Restart()
    try {
        $imp = (Get-T 'ImportItem'); $items = [Activator]::CreateInstance([Collections.Generic.List[int]].GetGenericTypeDefinition().MakeGenericType($imp))
        [void](New-Cad).Import($f, (Join-Path $d 'w'), $items, $NoMsg, $null, $null)
    } catch { $err2 = $_.Exception.GetBaseException().Message }
    Start-Sleep -Seconds 3; $left = Kill-NewCad
    Info ("Import: $([Math]::Round($sw.Elapsed.TotalSeconds,1)) giây; lỗi: " + $err2.Replace("`r`n", ' '))
    if (-not $err2) { $msg += 'Import project khóa mà không báo lỗi' } elseif ($err2 -notmatch 'khóa') { $msg += 'thông báo Import không nói project bị khóa' }
    if ($left -gt 0) { $msg += "sót $left tiến trình BricsCAD sau Import" }
    if ((Get-FileHash $f).Hash -ne $h0) { $msg += 'file .dvb khóa bị đổi' }
    $msg -join '; '
}

# ===== T-G03: người dùng mở thêm BricsCAD khi VbaSync đang đợi BricsCAD của nó khởi động =====
Test 'T-G03' 'Mở BricsCAD mới khi VbaSync đang đợi khởi động: Export xong, không nối nhầm/đóng nhầm BricsCAD của người dùng' {
    $bricsExe = Bricscad-Exe; if (-not (Test-Path $bricsExe)) { return "SKIP: không thấy bricscad.exe ($bricsExe)" }
    $f = New-Copy 'g03' 'VbaSyncProj.dvb'
    $log0 = Log-Count
    $ct = Get-T 'CancelSource'; $cancel = [Activator]::CreateInstance($ct)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $h = [HostRun]::Export((New-Cad), $ct, $cancel, $f, (Join-Path (Split-Path $f) 't'))
    Pump 2500
    $vbaPids = @(Cad-Pids | Where-Object { $PidsBefore -notcontains $_ })
    Info ("sau 2,5 giây VbaSync đã mở BricsCAD PID: " + ($vbaPids -join ',') + '; Export xong chưa: ' + $h.Done)
    $proc = Start-UserCad $bricsExe; $userPid = $proc.Id
    Info "người dùng mở thêm BricsCAD PID $userPid (lúc VbaSync đang đợi)"
    $msg = @()
    try {
        while (-not $h.Done -and $sw.Elapsed.TotalSeconds -lt 150) { Pump 200 }
        $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
        Info ("Export: xong=$($h.Done) sau $secs giây; kết quả: $($h.Result)$($h.Error)")
        if (-not $h.Done) { $msg += 'quá 150 giây Export chưa xong'; $cancel.Cancel(); $null = $cancel.KillRegistered() }
        elseif ($h.Error) { $msg += "Export lỗi: $($h.Error)" }
        Start-Sleep -Seconds 3
        $alive = [bool](Get-Process -Id $userPid -ErrorAction SilentlyContinue)
        Info ("BricsCAD của người dùng (PID $userPid) còn chạy sau Export: $alive; BricsCAD của VbaSync còn: " + (@($vbaPids | Where-Object { Get-Process -Id $_ -ErrorAction SilentlyContinue }).Count))
        if (-not $alive) { $msg += 'BricsCAD người dùng mới mở bị đóng/dừng' }
        else {
            if (-not (Wait-UserCadReady 90)) { $msg += 'BricsCAD người dùng mở sau đó không điều khiển được' }
            else {
                $pj = User-Projects
                Info ('BricsCAD người dùng đang nạp: ' + (($pj | ForEach-Object { Split-Path $_ -Leaf }) -join ', '))
                if (@($pj | Where-Object { $_ -ieq $f }).Count -gt 0) { $msg += 'project của VbaSync bị nạp vào BricsCAD của người dùng và không được gỡ' }
            }
        }
        $lines = @(Log-Since $log0 | Where-Object { $_ -match 'CAD:' })
        $lines | ForEach-Object { Info ('log: ' + $_) }
        if (@($vbaPids | Where-Object { Get-Process -Id $_ -ErrorAction SilentlyContinue }).Count -gt 0) { $msg += 'BricsCAD do VbaSync mở vẫn còn sau Export' }
    } finally { Stop-UserCad $proc }
    $msg -join '; '
}

# ===== T-G03b: người dùng bấm mở BricsCAD trước, VbaSync Export ngay sau đó (BricsCAD của người dùng chưa sẵn sàng điều khiển) =====
Test 'T-G03b' 'BricsCAD của người dùng vừa mở, chưa sẵn sàng: Export không treo, không đóng BricsCAD đó, không để lại project' {
    $bricsExe = Bricscad-Exe; if (-not (Test-Path $bricsExe)) { return "SKIP: không thấy bricscad.exe ($bricsExe)" }
    $f = New-Copy 'g03b' 'VbaSyncProj.dvb'
    $log0 = Log-Count
    $proc = Start-UserCad $bricsExe; $userPid = $proc.Id
    $msg = @()
    try {
        Start-Sleep -Milliseconds 1500
        $sw = [Diagnostics.Stopwatch]::StartNew(); $err = ''; $n = 0
        $ct = Get-T 'CancelSource'; $cancel = [Activator]::CreateInstance($ct)
        $h = [HostRun]::Export((New-Cad), $ct, $cancel, $f, (Join-Path (Split-Path $f) 't'))
        while (-not $h.Done -and $sw.Elapsed.TotalSeconds -lt 150) { Pump 200 }
        $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
        Info ("Export ngay sau khi người dùng mở BricsCAD (PID $userPid): xong=$($h.Done) sau $secs giây; kết quả: $($h.Result)$($h.Error.Replace("`r`n", ' '))")
        if (-not $h.Done) { $msg += 'quá 150 giây Export chưa xong'; $cancel.Cancel(); $null = $cancel.KillRegistered() }
        if (-not (Get-Process -Id $userPid -ErrorAction SilentlyContinue)) { $msg += 'BricsCAD người dùng bị đóng/dừng' }
        else {
            if (-not (Wait-UserCadReady 90)) { $msg += 'BricsCAD người dùng không điều khiển được sau đó' }
            else {
                $pj = User-Projects
                Info ('BricsCAD người dùng đang nạp: ' + (($pj | ForEach-Object { Split-Path $_ -Leaf }) -join ', '))
                if (@($pj | Where-Object { $_ -ieq $f }).Count -gt 0) { $msg += 'project của VbaSync còn nạp trong BricsCAD của người dùng' }
            }
        }
        Log-Since $log0 | Where-Object { $_ -match 'CAD' } | ForEach-Object { Info ('log: ' + $_) }
        $others = @(Cad-Pids | Where-Object { $PidsBefore -notcontains $_ -and $_ -ne $userPid })
        if ($others.Count -gt 0) { $msg += "còn $($others.Count) BricsCAD khác ngoài của người dùng" }
    } finally { Stop-UserCad $proc }
    $msg -join '; '
}

# ===== T-G04: Compare hai file .dvb khi BricsCAD của người dùng đang mở =====
Test 'T-G04' 'Compare hai .dvb khi BricsCAD đang mở: kết quả giống lúc không mở, không đóng BricsCAD, không đổi project đang nạp' {
    $bricsExe = Bricscad-Exe; if (-not (Test-Path $bricsExe)) { return "SKIP: không thấy bricscad.exe ($bricsExe)" }
    $fa = New-Copy 'g04a' 'UserProj.dvb'
    # Bản B = bản A đã Import thêm một hàm (qua CadHost.Import ra bản sao tạm)
    $out = Join-Path $Tmp 'g04\code'; New-Item -ItemType Directory $out -Force | Out-Null
    $r = Export-To $fa $out (Join-Path $Tmp 'g04\t'); $null = Call 'ExportService' 'Commit' @($r.Plan)
    $code = Val (Call 'ExportService' 'CodeDirOf' @($out)); $bas = Get-ChildItem $code -Filter *.bas | Select-Object -First 1
    [IO.File]::WriteAllText($bas.FullName, ([IO.File]::ReadAllText($bas.FullName, $cp932) + "`r`nPublic Function VbaSyncAdded() As Long`r`n    VbaSyncAdded = 42`r`nEnd Function`r`n"), $cp932)
    $entries = Val (Call 'ExportService' 'LoadEntries' @($out)); foreach ($e in $entries) { $e.Checked = ($e.Name -eq $bas.Name) }
    $plan = Val (Call 'ImportService' 'Prepare' @($out, $entries, (Join-Path $Tmp 'g04\p')))
    $mod = (New-Cad).Import($fa, (Join-Path $Tmp 'g04\w'), $plan.Items, $NoMsg, $null, $null)
    Start-Sleep -Seconds 3; Kill-NewCad | Out-Null
    if (-not $mod -or -not (Test-Path $mod)) { return 'không dựng được bản B đã sửa' }
    $fb = Join-Path $Tmp 'g04b\Other.dvb'; New-Item -ItemType Directory (Split-Path $fb) | Out-Null; Copy-Item $mod $fb
    $prov = [Func[string, int, string]] { param($f, $n) $null }
    function Summarize($items) { ($items | Group-Object { $_.Status.ToString() } | Sort-Object Name | ForEach-Object { "$($_.Name)=$($_.Count)" }) -join ' ' }
    $msg = @()
    # a. đường cơ sở: không có BricsCAD của người dùng
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $base = Val (Call 'CompareService' 'Run' @($fa, $fb, $NoMsg, $prov, $null, $null))
    $secsBase = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
    Start-Sleep -Seconds 3; $left0 = Kill-NewCad
    $sumBase = Summarize $base
    Info ("không có BricsCAD người dùng: $secsBase giây; $($base.Count) mục: $sumBase; sót BricsCAD: $left0")
    if ($left0 -gt 0) { $msg += "sót $left0 tiến trình BricsCAD sau Compare cơ sở" }
    $diff = @($base | Where-Object { $_.Status.ToString() -eq 'Different' })
    $diffNames = (@($diff | ForEach-Object { "$($_.Name) [$($_.TypeName)] A=$($_.LinesA) B=$($_.LinesB)" }) -join '; ')
    Info "mục khác nhau: $diffNames"
    foreach ($di in ($diff | Where-Object { $_.Name -ne $bas.Name })) {
        $xa = @($di.TextA -split "`r?`n"); $xb = @($di.TextB -split "`r?`n"); $k = 0
        $ci = 0; $mn = [Math]::Min($di.TextA.Length, $di.TextB.Length); while ($ci -lt $mn -and $di.TextA[$ci] -ceq $di.TextB[$ci]) { $ci++ }
        Info ("  $($di.Name): độ dài $($di.TextA.Length)/$($di.TextB.Length), khác từ ký tự $ci, Note=[$($di.Note)] DisplayA=[$($di.DisplayA)] DisplayB=[$($di.DisplayB)]")
        if ($ci -lt $mn) { Info ('    quanh chỗ khác: A=[' + $di.TextA.Substring([Math]::Max(0, $ci - 20), [Math]::Min(60, $di.TextA.Length - [Math]::Max(0, $ci - 20))).Replace("`r", '\r').Replace("`n", '\n') + '] B=[' + $di.TextB.Substring([Math]::Max(0, $ci - 20), [Math]::Min(60, $di.TextB.Length - [Math]::Max(0, $ci - 20))).Replace("`r", '\r').Replace("`n", '\n') + ']') }
        for ($i = 0; $i -lt [Math]::Min($xa.Count, $xb.Count) -and $k -lt 4; $i++) { if ($xa[$i] -ne $xb[$i]) { Info ("  $($di.Name) dòng $($i + 1): [" + $xa[$i] + '] -> [' + $xb[$i] + ']'); $k++ } }
    }
    if (@($diff | Where-Object { $_.Name -eq $bas.Name }).Count -ne 1) { $msg += "Compare cơ sở: không thấy $($bas.Name) là mục khác nhau" }
    # b. BricsCAD của người dùng đang mở, đang nạp A
    $proc = Start-UserCad $bricsExe; $userPid = $proc.Id
    try {
        if (-not (Wait-UserCadReady 60)) { return 'SKIP: BricsCAD tự mở không sẵn sàng sau 60 giây' }
        $ld = Cad-Child ('$a.LoadDVB("' + $fa + '"); "OK"'); if ($ld -ne 'OK') { return "SKIP: không nạp được bản A: $ld" }
        $before = User-Projects
        Info ('BricsCAD người dùng (PID ' + $userPid + ') đang nạp: ' + (($before | ForEach-Object { Split-Path $_ -Leaf }) -join ', '))
        $sw.Restart(); $err = ''
        try { $res = Val (Call 'CompareService' 'Run' @($fa, $fb, $NoMsg, $prov, $null, $null)) } catch { $err = $_.Exception.Message; $res = @() }
        $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
        $sumRes = Summarize $res
        Info ("Compare khi BricsCAD đang mở: $secs giây; $($res.Count) mục: $sumRes; lỗi: $err")
        if ($err) { $msg += "Compare khi BricsCAD đang mở bị lỗi: $err" }
        elseif ($sumRes -ne $sumBase) { $msg += "kết quả khác lúc không mở BricsCAD ($sumRes ≠ $sumBase)" }
        else {
            $dn2 = (@($res | Where-Object { $_.Status.ToString() -eq 'Different' } | ForEach-Object { $_.Name } | Sort-Object) -join ',')
            $dn1 = (@($diff | ForEach-Object { $_.Name } | Sort-Object) -join ',')
            if ($dn1 -ne $dn2) { $msg += "danh sách mục khác nhau khác lúc không mở BricsCAD ($dn2 ≠ $dn1)" }
        }
        if (-not (Get-Process -Id $userPid -ErrorAction SilentlyContinue)) { $msg += 'BricsCAD đang mở bị đóng sau Compare' }
        else {
            $after = User-Projects
            Info ('sau Compare, BricsCAD đang nạp: ' + (($after | ForEach-Object { Split-Path $_ -Leaf }) -join ', '))
            if (@($after | Where-Object { $_ -ieq $fa }).Count -ne 1) { $msg += 'project A của người dùng không còn nạp sau Compare' }
            if (@($after | Where-Object { $_ -ieq $fb }).Count -ne 0) { $msg += 'project B do VbaSync nạp chưa được gỡ' }
            if ($after.Count -ne $before.Count) { $msg += "số project đổi từ $($before.Count) thành $($after.Count)" }
        }
    } finally { Stop-UserCad $proc }
    $msg -join '; '
}

try {
    $Results | Export-Csv (Join-Path $PSScriptRoot 'GroupG.result.csv') -NoTypeInformation -Encoding UTF8
    $c = @($Results | Group-Object KetQua | ForEach-Object { "$($_.Name)=$($_.Count)" })
    Write-Host ""; Write-Host ("Tổng: " + ($c -join '  '))
    $n = if ($UserCad) { 0 } else { @(Cad-Pids | Where-Object { $PidsBefore -notcontains $_ }).Count }
    if ($n -gt 0) { Write-Host "CẢNH BÁO: còn $n tiến trình BricsCAD mới" -ForegroundColor Red }
} finally {
    Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | Where-Object { -not $AppSnap.ContainsKey($_.Name) } | Remove-Item -Force -ErrorAction SilentlyContinue
    foreach ($k in $AppSnap.Keys) { [IO.File]::WriteAllBytes((Join-Path $AppDir $k), $AppSnap[$k]) }
    Remove-Item $Tmp -Recurse -Force -ErrorAction SilentlyContinue
}
