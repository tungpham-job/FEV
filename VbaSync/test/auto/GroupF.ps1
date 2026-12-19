# Test tự động nhóm F: BricsCAD thật (.dvb), chỉ trên BẢN SAO - xem docs/CHECKLIST_AUTOTEST.md
# Chạy:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupF.ps1 [-Exe <VbaSync.exe>] [-Dvb <file .dvb mẫu>] [-Only T-F01]
# Gọi CadHost thật qua reflection; BricsCAD do CadHost tự khởi động ở chế độ /automation (không dựng cửa sổ chính) rồi tự đóng.
# AN TOÀN:
#  - Chỉ dùng BẢN SAO của file mẫu (mặc định test\samples\QASProject.dvb) trong thư mục tạm. KHÔNG bao giờ dùng file .dvb thật của người dùng.
#  - Nếu máy đang có tiến trình bricscad (của người dùng) thì TOÀN BỘ nhóm bị SKIP, không đụng tới.
#  - Chỉ dừng đúng PID bricscad do test tạo mà không tự thoát.
param(
    [string]$Exe = '',
    [string]$Dvb = '',
    [string[]]$Only = @()
)
$ErrorActionPreference = 'Stop'
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot '..\..\src\VbaSync\bin\Debug\net48\VbaSync.exe' }
$Exe = (Resolve-Path $Exe).Path
if (-not $Dvb) { $Dvb = Join-Path $PSScriptRoot '..\samples\QASProject.dvb' }

Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Threading;
public class RunHolder { public volatile bool Done; public string Error; public string Result; }
public static class HostRun {
  public static RunHolder Export(object host, Type cancelType, object cancel, string file, string tmp) {
    var h = new RunHolder();
    var t = new Thread(() => {
      try {
        cancelType.GetProperty("Current", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).SetValue(null, cancel, null);
        Action<string> prog = s => { };
        host.GetType().GetMethod("Export").Invoke(host, new object[] { file, tmp, prog, null, null });
        h.Result = "OK";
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

$Tmp = Join-Path ([IO.Path]::GetTempPath()) ('vbasync_autotestF_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $Tmp | Out-Null
$AppDir = Val (Call 'AppData' 'get_Dir')
$AppSnap = @{}
Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | ForEach-Object { $AppSnap[$_.Name] = [IO.File]::ReadAllBytes($_.FullName) }
function Cad-Pids { @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^(bricscad|acad)$' } | ForEach-Object { $_.Id }) }
$PidsBefore = Cad-Pids
$UserCad = $PidsBefore.Count -gt 0
function New-Cad { [Activator]::CreateInstance((Get-T 'CadHost')) }
function New-Copy([string]$tag, [string]$name = 'F.dvb') {
    $d = Join-Path $Tmp $tag; New-Item -ItemType Directory $d | Out-Null
    $f = Join-Path $d $name; Copy-Item $Dvb $f; $f
}
function Kill-NewCad { $n = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^(bricscad|acad)$' -and $PidsBefore -notcontains $_.Id }); $n | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }; $n.Count }
$NoMsg = [Action[string]] { param($m) }
function Dir-Hashes([string]$d) { $h = @{}; Get-ChildItem $d -File -Recurse | ForEach-Object { $h[$_.Name] = (Get-FileHash $_.FullName).Hash }; $h }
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
function Export-To([string]$file, [string]$outDir, [string]$tmp) {
    $comps = (New-Cad).Export($file, $tmp, $NoMsg, $null, $null)
    $plan = Val (Call 'ExportService' 'Prepare' @($file, $tmp, $outDir, $comps))
    @{ Comps = $comps; Plan = $plan }
}

# ===== T-F01: Export .dvb bản sao =====
$script:ExpDir = $null; $script:ExpFile = $null
Test 'T-F01' 'Export bản sao .dvb: có component, file text, BricsCAD tự đóng' {
    $f = New-Copy 'f01'; $h0 = (Get-FileHash $f).Hash
    $out = Join-Path (Split-Path $f) 'code'; New-Item -ItemType Directory $out | Out-Null
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $r = Export-To $f $out (Join-Path (Split-Path $f) 't')
    $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
    $null = Call 'ExportService' 'Commit' @($r.Plan)
    Start-Sleep -Seconds 3; $left = Kill-NewCad
    $code = Val (Call 'ExportService' 'CodeDirOf' @($out))
    $files = @(Get-ChildItem $code -File | Where-Object { $_.Extension -in '.bas', '.cls', '.frm' })
    $types = ($r.Comps | Group-Object { $_.TypeName } | ForEach-Object { "$($_.Name)=$($_.Count)" }) -join ' '
    Write-Host ("        $secs giây, $($r.Comps.Count) component ($types), $($files.Count) file text") -ForegroundColor DarkGray
    $script:ExpDir = $out; $script:ExpFile = $f
    $msg = @()
    if ($r.Comps.Count -eq 0) { $msg += 'không có component' }
    if ($files.Count -ne $r.Comps.Count) { $msg += "số file text $($files.Count) ≠ số component $($r.Comps.Count)" }
    if ((Get-FileHash $f).Hash -ne $h0) { $msg += 'file .dvb gốc (bản sao) bị đổi sau Export' }
    if ($left -gt 0) { $msg += "sót $left tiến trình BricsCAD (đã dừng bằng PID)" }
    $msg -join '; '
}

# ===== T-F02: Export hai lần liên tiếp =====
Test 'T-F02' 'Export hai lần liên tiếp: file text giống nhau, không báo ghi đè' {
    if (-not $script:ExpDir) { return 'SKIP: cần T-F01 chạy trước' }
    $out2 = Join-Path (Split-Path $script:ExpFile) 'code2'; New-Item -ItemType Directory $out2 | Out-Null
    $r2 = Export-To $script:ExpFile $out2 (Join-Path (Split-Path $script:ExpFile) 't2')
    $null = Call 'ExportService' 'Commit' @($r2.Plan)
    Start-Sleep -Seconds 3; $left = Kill-NewCad
    $cd1 = [string](Call 'ExportService' 'CodeDirOf' @($script:ExpDir)); $cd2 = [string](Call 'ExportService' 'CodeDirOf' @($out2)); $a = Dir-Hashes $cd1; $b = Dir-Hashes $cd2; if ($a.Count -eq 0) { return 'FAIL: thư mục Export lần 1 rỗng, so sánh vô nghĩa' }
    $diff = @($a.Keys | Where-Object { $_ -notlike '*.frx' -and $b[$_] -ne $a[$_] })
    $msg = @()
    if ($diff.Count -gt 0) { $msg += "khác nhau: $($diff -join ', ')" }
    if ($a.Count -ne $b.Count) { $msg += "số file $($a.Count) ≠ $($b.Count)" }
    $r3 = Val (Call 'ExportService' 'Prepare' @($script:ExpFile, (Join-Path (Split-Path $script:ExpFile) 't2'), $script:ExpDir, $r2.Comps))
    Write-Host ("        file giống nhau (không tính .frx): " + ($diff.Count -eq 0) + "; Overwrites khi export đè lên thư mục cũ: $($r3.Overwrites.Count)") -ForegroundColor DarkGray
    if ($left -gt 0) { $msg += "sót $left tiến trình BricsCAD (đã dừng bằng PID)" }
    $msg -join '; '
}

# ===== T-F03: Import vào bản sao tạm, file gốc không đổi, Export lại thấy code mới =====
Test 'T-F03' 'Import: file .dvb gốc không bị ghi, bản sao tạm có code mới, compile chạy' {
    if (-not $script:ExpDir) { return 'SKIP: cần T-F01 chạy trước' }
    $code = Val (Call 'ExportService' 'CodeDirOf' @($script:ExpDir))
    $bas = Get-ChildItem $code -Filter *.bas | Select-Object -First 1
    if (-not $bas) { return 'SKIP: dự án mẫu không có module .bas' }
    $txt = [IO.File]::ReadAllText($bas.FullName, $cp932) + "`r`nPublic Function VbaSyncAdded() As Long`r`n    VbaSyncAdded = 42`r`nEnd Function`r`n"
    [IO.File]::WriteAllText($bas.FullName, $txt, $cp932)
    $entries = Val (Call 'ExportService' 'LoadEntries' @($script:ExpDir))
    foreach ($e in $entries) { $e.Checked = ($e.Name -eq $bas.Name) }
    $plan = Val (Call 'ImportService' 'Prepare' @($script:ExpDir, $entries, (Join-Path $Tmp 'f03p')))
    if ($plan.Problems.Count -gt 0) { return 'Prepare báo lỗi: ' + ($plan.Problems -join ' | ') }
    $h0 = (Get-FileHash $script:ExpFile).Hash
    $host_ = New-Cad; $sw = [Diagnostics.Stopwatch]::StartNew()
    $modified = $host_.Import($script:ExpFile, (Join-Path $Tmp 'f03w'), $plan.Items, $NoMsg, $null, $null)
    $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1); $cr = $host_.LastCompile
    Start-Sleep -Seconds 3; $left = Kill-NewCad
    $msg = @()
    if (-not $modified -or -not (Test-Path $modified)) { return 'Import không trả bản sao đã import' }
    if ($modified -eq $script:ExpFile) { $msg += 'Import trả lại chính file gốc (phải là bản sao tạm)' }
    if ((Get-FileHash $script:ExpFile).Hash -ne $h0) { $msg += 'file .dvb gốc bị ghi trong lúc Import' }
    if ((Get-FileHash $modified).Hash -eq $h0) { $msg += 'bản sao tạm không khác gốc (code mới chưa lưu)' }
    $compile = if ($cr) { "Ran=$($cr.Ran) HasError=$($cr.HasError) $($cr.Message)$($cr.Note)" } else { 'không có' }
    Write-Host ("        $secs giây; compile: $compile") -ForegroundColor DarkGray
    if (-not $cr -or -not $cr.Ran) { $msg += "compile chưa chạy ($compile)" } elseif ($cr.HasError) { $msg += "compile báo lỗi: $($cr.Message)" }
    $o2 = Join-Path $Tmp 'f03out'; New-Item -ItemType Directory $o2 | Out-Null
    $r = Export-To $modified $o2 (Join-Path $Tmp 'f03t'); $null = Call 'ExportService' 'Commit' @($r.Plan)
    Start-Sleep -Seconds 3; $left += Kill-NewCad
    $c2 = Val (Call 'ExportService' 'CodeDirOf' @($o2))
    $t2 = [IO.File]::ReadAllText((Join-Path $c2 $bas.Name), $cp932)
    if ($t2 -notmatch 'VbaSyncAdded = 42') { $msg += 'Export lại từ bản sao đã import không thấy hàm mới' }
    if ($left -gt 0) { $msg += "sót $left tiến trình BricsCAD (đã dừng bằng PID)" }
    $msg -join '; '
}

# ===== T-F04: lỗi compile do code sai cú pháp được phát hiện và hộp thoại lỗi bị đóng (DialogWatcher, H-02 trên BricsCAD thật) =====
Test 'T-F04' 'Import code sai cú pháp: compile báo lỗi, không treo vì hộp thoại lỗi, BricsCAD tự đóng' {
    if (-not $script:ExpDir) { return 'SKIP: cần T-F01 chạy trước' }
    $d = Join-Path $Tmp 'f04'; New-Item -ItemType Directory $d | Out-Null
    Copy-Item (Join-Path $script:ExpDir '*') $d -Recurse -Force
    $code = Val (Call 'ExportService' 'CodeDirOf' @($d))
    $bas = Get-ChildItem $code -Filter *.bas | Select-Object -First 1
    $txt = [IO.File]::ReadAllText($bas.FullName, $cp932) + "`r`nPublic Sub VbaSyncBroken()`r`n    Dim x As`r`n    x = = 1`r`nEnd Sub`r`n"
    [IO.File]::WriteAllText($bas.FullName, $txt, $cp932)
    $entries = Val (Call 'ExportService' 'LoadEntries' @($d))
    foreach ($e in $entries) { $e.Checked = ($e.Name -eq $bas.Name) }
    $plan = Val (Call 'ImportService' 'Prepare' @($d, $entries, (Join-Path $Tmp 'f04p')))
    $host_ = New-Cad; $sw = [Diagnostics.Stopwatch]::StartNew(); $err = ''
    try { [void]$host_.Import($script:ExpFile, (Join-Path $Tmp 'f04w'), $plan.Items, $NoMsg, $null, $null) } catch { $err = $_.Exception.GetBaseException().Message }
    $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1); $cr = $host_.LastCompile
    Start-Sleep -Seconds 3; $left = Kill-NewCad
    $compile = if ($cr) { "Ran=$($cr.Ran) HasError=$($cr.HasError) Message=[$($cr.Message)] Location=[$($cr.Location)]" } else { 'không có LastCompile' }
    Write-Host ("        $secs giây; $compile; lỗi Import: $err") -ForegroundColor DarkGray
    $msg = @()
    if ($secs -gt 90) { $msg += "mất $secs giây" }
    if (-not $cr -or -not $cr.Ran) { $msg += "compile không chạy ($compile $err)" } elseif (-not $cr.HasError) { $msg += 'code sai cú pháp mà compile không báo lỗi' }
    if ($left -gt 0) { $msg += "sót $left tiến trình BricsCAD (đã dừng bằng PID)" }
    $msg -join '; '
}

# ===== T-F05: Hủy lúc BricsCAD đang khởi động =====
Test 'T-F05' 'Hủy khi BricsCAD đang khởi động: dừng ≤25 giây, không sót tiến trình BricsCAD' {
    $f = New-Copy 'f05'
    $ct = Get-T 'CancelSource'; $cancel = [Activator]::CreateInstance($ct)
    $h = [HostRun]::Export((New-Cad), $ct, $cancel, $f, (Join-Path (Split-Path $f) 't'))
    Pump 3500
    $started = (Cad-Pids | Where-Object { $PidsBefore -notcontains $_ }).Count
    $cancel.Cancel(); $sw = [Diagnostics.Stopwatch]::StartNew()
    Pump 3000
    $killed = if (-not $h.Done) { $cancel.KillRegistered() } else { 0 }
    while (-not $h.Done -and $sw.Elapsed.TotalSeconds -lt 25) { Pump 100 }
    $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
    Start-Sleep -Seconds 4; $left = Kill-NewCad
    Write-Host ("        BricsCAD đã khởi động lúc hủy: $started tiến trình; KillRegistered=$killed; dừng sau $secs giây; kết quả: $($h.Error)$($h.Result)") -ForegroundColor DarkGray
    $msg = @()
    if (-not $h.Done) { $msg += 'quá 25 giây vẫn chưa dừng' }
    if ($left -gt 0) { $msg += "sót $left tiến trình BricsCAD (đã dừng bằng PID)" }
    $msg -join '; '
}

# ===== T-F06: BricsCAD "của người dùng" (do test tự mở ở tiến trình riêng) đang chạy với project khác: Export/Import không đóng nó, không gỡ project của nó =====
# Phần "người dùng" (nạp project, đọc danh sách project, thoát) chạy trong tiến trình PowerShell con để COM không dùng chung RCW với CadHost trong tiến trình này
function Cad-Child([string]$code) {
    $c = '$ErrorActionPreference="Stop"; try { $a=[Runtime.InteropServices.Marshal]::GetActiveObject("BricscadApp.AcadApplication"); ' + $code + ' } catch { "ERR:" + $_.Exception.Message }'
    $enc = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($c))
    (& powershell -NoProfile -STA -ExecutionPolicy Bypass -EncodedCommand $enc) -join "`n"
}
function User-Projects { $r = Cad-Child '($a.VBE.VBProjects | ForEach-Object { try { [string]$_.FileName } catch { "" } } | Where-Object { $_ }) -join "|"'; if ($r -like 'ERR:*') { throw $r }; @($r -split '\|' | Where-Object { $_ }) }
Test 'T-F06' 'BricsCAD đang mở sẵn: Export/Import không đóng BricsCAD, không gỡ project đang mở, chỉ gỡ project do VbaSync nạp' {
    $a = New-Copy 'f06a' 'UserProj.dvb'; $b = New-Copy 'f06b' 'VbaSyncProj.dvb'
    $clsid = (Get-ItemProperty 'HKLM:\SOFTWARE\Classes\BricscadApp.AcadApplication\CLSID').'(default)'
    $cmd = (Get-ItemProperty "HKLM:\SOFTWARE\Classes\WOW6432Node\CLSID\$clsid\LocalServer32" -ErrorAction SilentlyContinue).'(default)'
    if (-not $cmd) { $cmd = (Get-ItemProperty "HKLM:\SOFTWARE\Classes\CLSID\$clsid\LocalServer32").'(default)' }
    $bricsExe = ($cmd -replace '\s*/automation\s*$', '' -replace '^"|"$', '').Trim()
    if (-not (Test-Path $bricsExe)) { return "SKIP: không thấy bricscad.exe ($bricsExe)" }
    $proc = Start-Process -FilePath $bricsExe -ArgumentList '/automation' -PassThru
    $userPid = $proc.Id; $msg = @()
    try {
        $sw = [Diagnostics.Stopwatch]::StartNew(); $ready = $false
        while ($sw.Elapsed.TotalSeconds -lt 45 -and -not $ready) { Start-Sleep -Seconds 2; $r = Cad-Child '"OK"'; $ready = ($r -eq 'OK') }
        if (-not $ready) { return 'SKIP: BricsCAD tự mở không sẵn sàng sau 45 giây' }
        $load = Cad-Child ('$a.LoadDVB("' + $a + '"); "OK"'); if ($load -ne 'OK') { return "SKIP: không nạp được bản sao: $load" }
        $before = User-Projects
        Write-Host ("        BricsCAD giả làm của người dùng (PID $userPid) đang nạp: " + (($before | ForEach-Object { Split-Path $_ -Leaf }) -join ', ')) -ForegroundColor DarkGray
        # Export bản sao thứ hai trong lúc BricsCAD đang chạy
        $out = Join-Path (Split-Path $b) 'code'; New-Item -ItemType Directory $out | Out-Null
        $r = Export-To $b $out (Join-Path (Split-Path $b) 't')
        if ($r.Comps.Count -eq 0) { $msg += 'Export không ra component' }
        Start-Sleep -Seconds 2
        if (-not (Get-Process -Id $userPid -ErrorAction SilentlyContinue)) { $msg += 'BricsCAD đang mở bị đóng sau Export' }
        else {
            $after = User-Projects
            Write-Host ('        sau Export, BricsCAD đang nạp: ' + (($after | ForEach-Object { Split-Path $_ -Leaf }) -join ', ')) -ForegroundColor DarkGray
            if (@($after | Where-Object { $_ -ieq $a }).Count -ne 1) { $msg += 'project của "người dùng" không còn nạp sau Export' }
            if (@($after | Where-Object { $_ -ieq $b }).Count -ne 0) { $msg += 'project do VbaSync nạp chưa được gỡ sau Export' }
            if ($after.Count -ne $before.Count) { $msg += "số project đổi từ $($before.Count) thành $($after.Count)" }
        }
        # Import code sai cú pháp (cần DialogWatcher) trong lúc BricsCAD đang chạy
        if ($msg.Count -eq 0) {
            $null = Call 'ExportService' 'Commit' @($r.Plan)
            $code = Val (Call 'ExportService' 'CodeDirOf' @($out)); $bas = Get-ChildItem $code -Filter *.bas | Select-Object -First 1
            [IO.File]::WriteAllText($bas.FullName, ([IO.File]::ReadAllText($bas.FullName, $cp932) + "`r`nPublic Sub VbaSyncBroken()`r`n    x = = 1`r`nEnd Sub`r`n"), $cp932)
            $entries = Val (Call 'ExportService' 'LoadEntries' @($out)); foreach ($e in $entries) { $e.Checked = ($e.Name -eq $bas.Name) }
            $plan = Val (Call 'ImportService' 'Prepare' @($out, $entries, (Join-Path $Tmp 'f06p')))
            $h = New-Cad; $err = ''
            try { [void]$h.Import($b, (Join-Path $Tmp 'f06w'), $plan.Items, $NoMsg, $null, $null) } catch { $err = $_.Exception.GetBaseException().Message }
            $cr = $h.LastCompile
            Write-Host ("        Import khi BricsCAD đang mở: compile Ran=$($cr.Ran) HasError=$($cr.HasError) $err") -ForegroundColor DarkGray
            if (-not $cr -or -not $cr.Ran -or -not $cr.HasError) { $msg += "compile không phát hiện lỗi khi BricsCAD đang mở sẵn ($err)" }
            if (-not (Get-Process -Id $userPid -ErrorAction SilentlyContinue)) { $msg += 'BricsCAD đang mở bị đóng sau Import' }
            else {
                $after = User-Projects
                Write-Host ('        sau Import, BricsCAD đang nạp: ' + (($after | ForEach-Object { Split-Path $_ -Leaf }) -join ', ')) -ForegroundColor DarkGray
                if ($after.Count -ne $before.Count -or @($after | Where-Object { $_ -ieq $a }).Count -ne 1) { $msg += 'danh sách project của BricsCAD đang mở bị đổi sau Import' }
            }
        }
    } finally {
        try { [void](Cad-Child '$a.Quit(); "OK"') } catch {}
        Start-Sleep -Seconds 3
        if (Get-Process -Id $userPid -ErrorAction SilentlyContinue) { Stop-Process -Id $userPid -Force -ErrorAction SilentlyContinue }
        Kill-NewCad | Out-Null
    }
    $msg -join '; '
}
try {
    $Results | Export-Csv (Join-Path $PSScriptRoot 'GroupF.result.csv') -NoTypeInformation -Encoding UTF8
    $c = @($Results | Group-Object KetQua | ForEach-Object { "$($_.Name)=$($_.Count)" })
    Write-Host ""; Write-Host ("Tổng: " + ($c -join '  '))
    $n = if ($UserCad) { 0 } else { @(Cad-Pids | Where-Object { $PidsBefore -notcontains $_ }).Count }
    if ($n -gt 0) { Write-Host "CẢNH BÁO: còn $n tiến trình BricsCAD mới" -ForegroundColor Red }
} finally {
    Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | Where-Object { -not $AppSnap.ContainsKey($_.Name) } | Remove-Item -Force -ErrorAction SilentlyContinue
    foreach ($k in $AppSnap.Keys) { [IO.File]::WriteAllBytes((Join-Path $AppDir $k), $AppSnap[$k]) }
    Remove-Item $Tmp -Recurse -Force -ErrorAction SilentlyContinue
}
