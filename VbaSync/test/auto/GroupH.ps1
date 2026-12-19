# Test tự động nhóm H: Word thật (.docm/.doc), chỉ trên BẢN SAO - xem docs/CHECKLIST_AUTOTEST.md
# Chạy:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupH.ps1 [-Exe <VbaSync.exe>] [-Docm <file .docm mẫu>] [-Doc <file .doc mẫu>] [-LockedDoc <file Word có project VBA khóa>] [-Only T-H01]
# Gọi WordHost thật qua reflection; Word do WordHost tự khởi động (ẩn) rồi tự đóng.
# AN TOÀN:
#  - Chỉ dùng BẢN SAO của file mẫu (mặc định test\samples\010.docm, 010.doc) trong thư mục tạm.
#  - Nếu máy đang có tiến trình WINWORD (của người dùng) thì TOÀN BỘ nhóm bị SKIP.
#  - Chỉ dừng đúng PID WINWORD do test tạo mà không tự thoát. Không đổi Trust Center hay bất kỳ cài đặt Office nào.
param(
    [string]$Exe = '',
    [string]$Docm = '',
    [string]$Doc = '',
    [string]$LockedDoc = '',
    [string]$PwOpenDoc = '',
    [string[]]$Only = @()
)
$ErrorActionPreference = 'Stop'
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot '..\..\src\VbaSync\bin\Debug\net48\VbaSync.exe' }
$Exe = (Resolve-Path $Exe).Path
if (-not $Docm) { $Docm = Join-Path $PSScriptRoot '..\samples\010.docm' }
if (-not $LockedDoc) { $LockedDoc = Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'test\samples\009_pass.doc' }
if (-not $Doc) { $Doc = Join-Path $PSScriptRoot '..\samples\010.doc' }

Add-Type -TypeDefinition @'
using System; using System.Threading;
public class PwProvider { public int Calls; public string Pw; public PwProvider(string pw) { Pw = (pw == "<cancel>") ? null : pw; } public string Next(int n) { Calls++; return Pw; } public Func<int,string> F { get { return Next; } } }
public class RunHolder { public volatile bool Done; public string Error; public string Result; public volatile string LastProgress; }
public static class HostRun {
  public static RunHolder ExportPw(object host, Type cancelType, object cancel, string file, string tmp, Func<int,string> provider) {
    var h = new RunHolder();
    var t = new Thread(() => {
      try {
        cancelType.GetProperty("Current", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).SetValue(null, cancel, null);
        Action<string> prog = s => { h.LastProgress = s; };
        var r = host.GetType().GetMethod("Export").Invoke(host, new object[] { file, tmp, prog, provider, null }) as System.Collections.ICollection;
        h.Result = "OK " + (r == null ? 0 : r.Count);
      } catch (Exception e) { var b = e.GetBaseException(); h.Error = b.GetType().Name + ": " + b.Message; }
      finally { h.Done = true; }
    });
    t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
    return h;
  }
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
function Info([string]$s) { Write-Host ("        " + $s) -ForegroundColor DarkGray }

$Tmp = Join-Path ([IO.Path]::GetTempPath()) ('vbasync_autotestH_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $Tmp | Out-Null
$AppDir = Val (Call 'AppData' 'get_Dir')
$AppSnap = @{}
Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | ForEach-Object { $AppSnap[$_.Name] = [IO.File]::ReadAllBytes($_.FullName) }
function Word-Pids { @(Get-Process -Name WINWORD -ErrorAction SilentlyContinue | ForEach-Object { $_.Id }) }
$PidsBefore = Word-Pids
$UserWord = $PidsBefore.Count -gt 0
function New-Word { [Activator]::CreateInstance((Get-T 'WordHost')) }
function New-Copy([string]$src, [string]$tag, [string]$name = '') {
    $d = Join-Path $Tmp $tag; New-Item -ItemType Directory $d -Force | Out-Null
    if (-not $name) { $name = Split-Path $src -Leaf }
    $f = Join-Path $d $name; Copy-Item $src $f; $f
}
function New-WordPids { @(Word-Pids | Where-Object { $PidsBefore -notcontains $_ }) }
function Kill-NewWord { $n = @(New-WordPids); $n | ForEach-Object { Stop-Process -Id $_ -Force -ErrorAction SilentlyContinue }; $n.Count }
function Wait-WordGone([int]$secs = 15) { $sw = [Diagnostics.Stopwatch]::StartNew(); while ((New-WordPids).Count -gt 0 -and $sw.Elapsed.TotalSeconds -lt $secs) { Start-Sleep -Milliseconds 300 }; Kill-NewWord }
$NoMsg = [Action[string]] { param($m) }
function Dir-Hashes([string]$d) { $h = @{}; Get-ChildItem $d -File -Recurse | ForEach-Object { $h[$_.Name] = (Get-FileHash $_.FullName).Hash }; $h }
$cp932 = [Text.Encoding]::GetEncoding(932)

$Results = New-Object Collections.Generic.List[object]
function Test([string]$id, [string]$name, [scriptblock]$body) {
    if ($Only.Count -gt 0 -and ($Only -notcontains $id)) { return }
    $status = 'PASS'; $detail = ''
    try {
        if ($UserWord) { $r = 'SKIP: máy đang có Word của người dùng, không chạy để khỏi đụng tới' }
        elseif (-not (Test-Path $Docm)) { $r = "SKIP: không thấy file mẫu $Docm" }
        else { $r = & $body }
        if ($r -is [string] -and $r.StartsWith('SKIP')) { $status = 'SKIP'; $detail = $r.Substring(4).Trim(' :') }
        elseif ($r -is [string] -and $r.Length -gt 0) { $status = 'FAIL'; $detail = $r }
    } catch { $status = 'ERROR'; $detail = $_.Exception.Message + ' @ dòng ' + $_.InvocationInfo.ScriptLineNumber + ': ' + $_.InvocationInfo.Line.Trim() }
    $Results.Add([pscustomobject]@{ Id = $id; Ten = $name; KetQua = $status; ChiTiet = $detail })
    $color = @{ PASS = 'Green'; FAIL = 'Red'; ERROR = 'Magenta'; SKIP = 'Yellow' }[$status]
    Write-Host ("[{0}] {1} {2}" -f $status, $id, $name) -ForegroundColor $color
    if ($detail) { Write-Host ("        " + $detail) -ForegroundColor DarkGray }
}
function Export-To([string]$file, [string]$outDir, [string]$tmp, $host_ = $null) {
    if (-not $host_) { $host_ = New-Word }
    $comps = $host_.Export($file, $tmp, $NoMsg, $null, $null)
    $plan = Val (Call 'ExportService' 'Prepare' @($file, $tmp, $outDir, $comps))
    @{ Comps = $comps; Plan = $plan }
}
function Prep-Import([string]$root, [string]$codeDir, [string]$basName, [string]$append, [string]$tag) {
    $bas = Join-Path $codeDir $basName
    [IO.File]::WriteAllText($bas, ([IO.File]::ReadAllText($bas, $cp932) + $append), $cp932)
    $entries = Val (Call 'ExportService' 'LoadEntries' @($root))
    foreach ($e in $entries) { $e.Checked = ($e.Name -eq $basName) }
    Val (Call 'ImportService' 'Prepare' @($root, $entries, (Join-Path $Tmp $tag)))
}

# ===== T-H01: Export .docm bản sao =====
$script:ExpDir = $null; $script:ExpFile = $null; $script:ExpComps = $null
Test 'T-H01' 'Export bản sao .docm: có component, file text, Word tự đóng, file gốc không đổi' {
    $f = New-Copy $Docm 'h01'; $h0 = (Get-FileHash $f).Hash
    $out = Join-Path (Split-Path $f) 'code'; New-Item -ItemType Directory $out | Out-Null
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $r = Export-To $f $out (Join-Path (Split-Path $f) 't')
    $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
    $null = Call 'ExportService' 'Commit' @($r.Plan)
    $left = Wait-WordGone
    $code = Val (Call 'ExportService' 'CodeDirOf' @($out))
    $files = @(Get-ChildItem $code -File | Where-Object { $_.Extension -in '.bas', '.cls', '.frm' })
    $types = ($r.Comps | Group-Object { $_.TypeName } | ForEach-Object { "$($_.Name)=$($_.Count)" }) -join ' '
    Info ("$secs giây, $($r.Comps.Count) component ($types), $($files.Count) file text: " + (($r.Comps | ForEach-Object { $_.MainFile }) -join ', '))
    $script:ExpDir = $out; $script:ExpFile = $f; $script:ExpComps = $r.Comps
    $msg = @()
    if ($r.Comps.Count -eq 0) { $msg += 'không có component' }
    if ($files.Count -ne $r.Comps.Count) { $msg += "số file text $($files.Count) ≠ số component $($r.Comps.Count)" }
    if ((Get-FileHash $f).Hash -ne $h0) { $msg += 'file gốc (bản sao) bị đổi sau Export' }
    if ($left -gt 0) { $msg += "sót $left tiến trình WINWORD (đã dừng bằng PID)" }
    $msg -join '; '
}

# ===== T-H02: Export hai lần =====
Test 'T-H02' 'Export hai lần liên tiếp: file text giống nhau, không báo ghi đè' {
    if (-not $script:ExpDir) { return 'SKIP: cần T-H01 chạy trước' }
    $out2 = Join-Path (Split-Path $script:ExpFile) 'code2'; New-Item -ItemType Directory $out2 | Out-Null
    $r2 = Export-To $script:ExpFile $out2 (Join-Path (Split-Path $script:ExpFile) 't2')
    $null = Call 'ExportService' 'Commit' @($r2.Plan)
    $left = Wait-WordGone
    $cd1 = [string](Call 'ExportService' 'CodeDirOf' @($script:ExpDir)); $cd2 = [string](Call 'ExportService' 'CodeDirOf' @($out2)); $a = Dir-Hashes $cd1; $b = Dir-Hashes $cd2; if ($a.Count -eq 0) { return 'FAIL: thư mục Export lần 1 rỗng, so sánh vô nghĩa' }
    $diff = @($a.Keys | Where-Object { $_ -notlike '*.frx' -and $b[$_] -ne $a[$_] })
    $r3 = Val (Call 'ExportService' 'Prepare' @($script:ExpFile, (Join-Path (Split-Path $script:ExpFile) 't2'), $script:ExpDir, $r2.Comps))
    Info ("file giống nhau (không tính .frx): " + ($diff.Count -eq 0) + "; Overwrites khi export đè: $($r3.Overwrites.Count)")
    $msg = @()
    if ($diff.Count -gt 0) { $msg += "khác nhau: $($diff -join ', ')" }
    if ($a.Count -ne $b.Count) { $msg += "số file $($a.Count) ≠ $($b.Count)" }
    if ($left -gt 0) { $msg += "sót $left tiến trình WINWORD" }
    $msg -join '; '
}

# ===== T-H03: Import vào bản sao tạm =====
$script:ImpMod = $null
Test 'T-H03' 'Import: file gốc không bị ghi, bản sao tạm có code mới, compile chạy không lỗi' {
    if (-not $script:ExpDir) { return 'SKIP: cần T-H01 chạy trước' }
    $d = Join-Path $Tmp 'h03'; New-Item -ItemType Directory $d | Out-Null
    Copy-Item (Join-Path $script:ExpDir '*') $d -Recurse -Force
    $code = Val (Call 'ExportService' 'CodeDirOf' @($d))
    $bas = Get-ChildItem $code -Filter *.bas | Select-Object -First 1
    if (-not $bas) { return 'SKIP: file mẫu không có module .bas' }
    $plan = Prep-Import $d $code $bas.Name "`r`nPublic Function VbaSyncAdded() As Long`r`n    VbaSyncAdded = 42`r`nEnd Function`r`n" 'h03p'
    if ($plan.Problems.Count -gt 0) { return 'Prepare báo lỗi: ' + ($plan.Problems -join ' | ') }
    $h0 = (Get-FileHash $script:ExpFile).Hash
    $w = New-Word; $sw = [Diagnostics.Stopwatch]::StartNew()
    $modified = $w.Import($script:ExpFile, (Join-Path $Tmp 'h03w'), $plan.Items, $NoMsg, $null, $null)
    $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1); $cr = $w.LastCompile
    $left = Wait-WordGone
    $msg = @()
    if (-not $modified -or -not (Test-Path $modified)) { return 'Import không trả bản sao đã import' }
    if ($modified -eq $script:ExpFile) { $msg += 'Import trả lại chính file gốc' }
    if ((Get-FileHash $script:ExpFile).Hash -ne $h0) { $msg += 'file gốc bị ghi trong lúc Import' }
    if ((Get-FileHash $modified).Hash -eq $h0) { $msg += 'bản sao tạm không khác gốc' }
    $compile = if ($cr) { "Ran=$($cr.Ran) HasError=$($cr.HasError) $($cr.Message)$($cr.Note)" } else { 'không có' }
    Info "$secs giây; compile: $compile"
    if (-not $cr -or -not $cr.Ran) { $msg += "compile chưa chạy ($compile)" } elseif ($cr.HasError) { $msg += "compile báo lỗi: $($cr.Message)" }
    $o2 = Join-Path $Tmp 'h03out'; New-Item -ItemType Directory $o2 | Out-Null
    $r = Export-To $modified $o2 (Join-Path $Tmp 'h03t'); $null = Call 'ExportService' 'Commit' @($r.Plan)
    $left += Wait-WordGone
    $t2 = [IO.File]::ReadAllText((Join-Path (Val (Call 'ExportService' 'CodeDirOf' @($o2))) $bas.Name), $cp932)
    if ($t2 -notmatch 'VbaSyncAdded = 42') { $msg += 'Export lại từ bản sao đã import không thấy hàm mới' }
    if ($left -gt 0) { $msg += "sót $left tiến trình WINWORD" }
    $msg -join '; '
}

# ===== T-H04: code sai cú pháp =====
Test 'T-H04' 'Import code sai cú pháp: compile báo lỗi, hộp thoại lỗi bị đóng, không treo, Word tự đóng' {
    if (-not $script:ExpDir) { return 'SKIP: cần T-H01 chạy trước' }
    $d = Join-Path $Tmp 'h04'; New-Item -ItemType Directory $d | Out-Null
    Copy-Item (Join-Path $script:ExpDir '*') $d -Recurse -Force
    $code = Val (Call 'ExportService' 'CodeDirOf' @($d)); $bas = Get-ChildItem $code -Filter *.bas | Select-Object -First 1
    if (-not $bas) { return 'SKIP: file mẫu không có module .bas' }
    $plan = Prep-Import $d $code $bas.Name "`r`nPublic Sub VbaSyncBroken()`r`n    Dim x As`r`n    x = = 1`r`nEnd Sub`r`n" 'h04p'
    $w = New-Word; $sw = [Diagnostics.Stopwatch]::StartNew(); $err = ''
    try { [void]$w.Import($script:ExpFile, (Join-Path $Tmp 'h04w'), $plan.Items, $NoMsg, $null, $null) } catch { $err = $_.Exception.GetBaseException().Message }
    $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1); $cr = $w.LastCompile
    $left = Wait-WordGone
    $compile = if ($cr) { "Ran=$($cr.Ran) HasError=$($cr.HasError) Message=[$($cr.Message)] Location=[$($cr.Location)]" } else { 'không có LastCompile' }
    Info "$secs giây; $compile; lỗi Import: $err"
    $msg = @()
    if ($secs -gt 90) { $msg += "mất $secs giây" }
    if (-not $cr -or -not $cr.Ran) { $msg += "compile không chạy ($compile $err)" } elseif (-not $cr.HasError) { $msg += 'code sai cú pháp mà compile không báo lỗi' }
    if ($left -gt 0) { $msg += "sót $left tiến trình WINWORD" }
    $msg -join '; '
}

# ===== T-H05: Hủy khi Word đang khởi động / đang mở file =====
Test 'T-H05' 'Hủy khi Word đang khởi động: dừng nhanh, không sót WINWORD' {
    $f = New-Copy $Docm 'h05'
    $ct = Get-T 'CancelSource'; $cancel = [Activator]::CreateInstance($ct)
    $h = [HostRun]::Export((New-Word), $ct, $cancel, $f, (Join-Path (Split-Path $f) 't'))
    Pump 800
    $started = (New-WordPids).Count
    $cancel.Cancel(); $sw = [Diagnostics.Stopwatch]::StartNew()
    Pump 3000
    $killed = if (-not $h.Done) { $cancel.KillRegistered() } else { 0 }
    while (-not $h.Done -and $sw.Elapsed.TotalSeconds -lt 25) { Pump 100 }
    $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
    $left = Wait-WordGone
    Info "WINWORD đã khởi động lúc hủy: $started; KillRegistered=$killed; dừng sau $secs giây; kết quả: $($h.Error)$($h.Result)"
    $msg = @()
    if (-not $h.Done) { $msg += 'quá 25 giây vẫn chưa dừng' }
    if ($left -gt 0) { $msg += "sót $left tiến trình WINWORD" }
    $msg -join '; '
}

# ===== T-H06: Word "của người dùng" đang mở (do test tự mở, tiến trình riêng) =====
Test 'T-H06' 'Word đang mở sẵn: file đang mở ở đó bị chặn rõ ràng, file khác Export được, Word đó không bị đóng' {
    $a = New-Copy $Docm 'h06a' 'UserOpen.docm'; $b = New-Copy $Docm 'h06b' 'Other.docm'
    $uw = New-Object -ComObject Word.Application
    $msg = @()
    try {
        $uw.Visible = $false; $uw.DisplayAlerts = 0; $uw.AutomationSecurity = 3
        $userPids = @(New-WordPids); $userPid = if ($userPids.Count -eq 1) { $userPids[0] } else { 0 }
        $d = $uw.Documents.Open($a)
        Info "Word giả làm của người dùng (PID $userPid) đang mở $($uw.Documents.Count) tài liệu"
        # a. Export đúng file đang mở ở Word đó
        $err = ''
        try { [void](New-Word).Export($a, (Join-Path (Split-Path $a) 't'), $NoMsg, $null, $null) } catch { $err = $_.Exception.GetBaseException().Message }
        Info ('Export file đang mở: ' + $err)
        if (-not $err) { $msg += 'Export file đang mở ở Word khác mà không báo lỗi' } elseif ($err -notmatch 'đang được mở') { $msg += 'thông báo không nói file đang được mở ở chương trình khác' }
        # b. Export file khác trong lúc Word đó đang chạy
        $out = Join-Path (Split-Path $b) 'code'; New-Item -ItemType Directory $out | Out-Null
        $r = Export-To $b $out (Join-Path (Split-Path $b) 't')
        Start-Sleep -Seconds 3
        Info "Export file khác: $($r.Comps.Count) component"
        if ($r.Comps.Count -eq 0) { $msg += 'Export file khác không ra component' }
        $alive = $false; try { $alive = ($uw.Documents.Count -eq 1) } catch { $alive = $false }
        if (-not $alive) { $msg += 'Word đang mở bị đóng hoặc đổi số tài liệu sau Export' }
        if ($userPid -gt 0 -and -not (Get-Process -Id $userPid -ErrorAction SilentlyContinue)) { $msg += 'tiến trình Word đang mở không còn' }
        # c. Import code sai cú pháp trong lúc Word đó đang chạy (DialogWatcher chỉ được đóng hộp thoại của Word do VbaSync mở)
        if ($msg.Count -eq 0) {
            $null = Call 'ExportService' 'Commit' @($r.Plan)
            $code = Val (Call 'ExportService' 'CodeDirOf' @($out)); $bas = Get-ChildItem $code -Filter *.bas | Select-Object -First 1
            if ($bas) {
                $plan = Prep-Import $out $code $bas.Name "`r`nPublic Sub VbaSyncBroken()`r`n    x = = 1`r`nEnd Sub`r`n" 'h06p'
                $w = New-Word; $err2 = ''
                try { [void]$w.Import($b, (Join-Path $Tmp 'h06w'), $plan.Items, $NoMsg, $null, $null) } catch { $err2 = $_.Exception.GetBaseException().Message }
                $cr = $w.LastCompile
                Info "Import khi Word đang mở: compile Ran=$($cr.Ran) HasError=$($cr.HasError) $err2"
                if (-not $cr -or -not $cr.Ran -or -not $cr.HasError) { $msg += "compile không phát hiện lỗi khi Word đang mở sẵn ($err2)" }
                Start-Sleep -Seconds 3
                $alive2 = $false; try { $alive2 = ($uw.Documents.Count -eq 1) } catch { $alive2 = $false }
                if (-not $alive2) { $msg += 'Word đang mở bị đóng hoặc đổi số tài liệu sau Import' }
            }
        }
    } finally {
        try { $uw.Documents.Close([ref]0) } catch {}
        try { $uw.Quit([ref]0) } catch {}
        try { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($uw) } catch {}
        Start-Sleep -Seconds 1; [void](Wait-WordGone 15)
    }
    $msg -join '; '
}

# ===== T-H07: .doc: Export và ConvertToTemp =====
Test 'T-H07' 'File .doc: Export được, ConvertToTemp ra .docx tạm, file gốc không đổi' {
    if (-not (Test-Path $Doc)) { return "SKIP: không thấy $Doc" }
    $f = New-Copy $Doc 'h07'; $h0 = (Get-FileHash $f).Hash
    $msg = @()
    $out = Join-Path (Split-Path $f) 'code'; New-Item -ItemType Directory $out | Out-Null
    $err = ''; $n = 0
    try { $r = Export-To $f $out (Join-Path (Split-Path $f) 't'); $n = $r.Comps.Count } catch { $err = $_.Exception.GetBaseException().Message }
    $l1 = Wait-WordGone
    Info "Export .doc: $n component; lỗi: $err"
    if ($err) { $msg += "Export .doc lỗi: $err" } elseif ($n -eq 0) { $msg += 'Export .doc không ra component' }
    $sw = [Diagnostics.Stopwatch]::StartNew(); $err2 = ''; $conv = $null
    try { $conv = (New-Word).ConvertToTemp($f, (Join-Path (Split-Path $f) 'conv'), $NoMsg) } catch { $err2 = $_.Exception.GetBaseException().Message }
    $l2 = Wait-WordGone
    Info ("ConvertToTemp: $([Math]::Round($sw.Elapsed.TotalSeconds,1)) giây; $conv; lỗi: $err2")
    if ($err2) { $msg += "ConvertToTemp lỗi: $err2" } elseif (-not $conv -or -not (Test-Path $conv)) { $msg += 'không có file .docx tạm' }
    else {
        $fs = [IO.File]::OpenRead($conv); $sig = New-Object byte[] 2; [void]$fs.Read($sig, 0, 2); $fs.Close()
        if ($sig[0] -ne 0x50 -or $sig[1] -ne 0x4B) { $msg += 'file tạm không phải gói ZIP (.docx)' }
    }
    if ((Get-FileHash $f).Hash -ne $h0) { $msg += 'file .doc gốc bị đổi' }
    if (($l1 + $l2) -gt 0) { $msg += "sót WINWORD ($($l1 + $l2))" }
    $msg -join '; '
}

# ===== T-H08: file Word đặt mật khẩu MỞ FILE =====
# Chưa dựng được fixture bằng script (SaveAs2 có Password trong chính script bị treo trước khi gọi WordHost), nên cần file có sẵn.
Test 'T-H08' 'File đặt mật khẩu mở: sai 3 lần thì dừng, hủy thì báo hủy, không treo' {
    if (-not $PwOpenDoc) { return 'SKIP: chưa có file Word đặt mật khẩu MỞ FILE (truyền -PwOpenDoc <đường dẫn>)' }
    if (-not (Test-Path $PwOpenDoc)) { return "SKIP: không thấy $PwOpenDoc" }
    $f = New-Copy $PwOpenDoc 'h08' ('PwOpen' + [IO.Path]::GetExtension($PwOpenDoc)); $h0 = (Get-FileHash $f).Hash; $msg = @()
    $calls = New-Object Collections.Generic.List[int]
    $w = New-Word; $w.OpenPasswordProvider = [Func[int, string]] { param($n) $calls.Add($n); 'sai-mat-khau' }
    $sw = [Diagnostics.Stopwatch]::StartNew(); $e3 = ''
    try { [void]$w.Export($f, (Join-Path $Tmp 'h08c'), $NoMsg, $null, $null) } catch { $e3 = $_.Exception.GetBaseException().Message }
    [void](Wait-WordGone)
    Info ("sai 3 lần: $([Math]::Round($sw.Elapsed.TotalSeconds,1)) giây; hỏi $($calls.Count) lần; lỗi: " + $e3.Replace("`r`n", ' '))
    if ($calls.Count -ne 3) { $msg += "hỏi $($calls.Count) lần thay vì 3" }
    if ($e3 -notmatch '3 lần') { $msg += 'thông báo không nói sai 3 lần' }
    $w = New-Word; $w.OpenPasswordProvider = [Func[int, string]] { param($n) $null }
    $e4 = ''; try { [void]$w.Export($f, (Join-Path $Tmp 'h08d'), $NoMsg, $null, $null) } catch { $e4 = $_.Exception.GetBaseException().Message }
    [void](Wait-WordGone)
    if ($e4 -notmatch 'hủy') { $msg += "hủy nhập mật khẩu: thông báo không đúng ($e4)" }
    if ((Get-FileHash $f).Hash -ne $h0) { $msg += 'file bị đổi' }
    $msg -join '; '
}

# ===== T-H09: project VBA khóa mật khẩu (mặc định test\samples\009_pass.doc; không biết mật khẩu đúng nên chỉ thử mật khẩu sai / hủy) =====
function Run-ExportPw([string]$file, [string]$tmp, [Func[int, string]]$provider, [int]$deadline) {
    $ct = Get-T 'CancelSource'; $cancel = [Activator]::CreateInstance($ct)
    $h = [HostRun]::ExportPw((New-Word), $ct, $cancel, $file, $tmp, $provider)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while (-not $h.Done -and $sw.Elapsed.TotalSeconds -lt $deadline) { Pump 200 }
    $stuck = -not $h.Done
    $last = $h.LastProgress
    if ($stuck) { $cancel.Cancel(); Pump 2500; if (-not $h.Done) { $null = $cancel.KillRegistered() }; $z = [Diagnostics.Stopwatch]::StartNew(); while (-not $h.Done -and $z.Elapsed.TotalSeconds -lt 15) { Pump 100 } }
    @{ H = $h; Secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1); Stuck = $stuck; Last = $last }
}
Test 'T-H09' 'Project VBA Word khóa mật khẩu: không có hộp nhập thì báo rõ; mật khẩu sai 3 lần thì dừng; hủy thì báo hủy; không treo' {
    if (-not (Test-Path $LockedDoc)) { return "SKIP: không thấy $LockedDoc" }
    $f = New-Copy $LockedDoc 'h09' ('Locked' + [IO.Path]::GetExtension($LockedDoc)); $h0 = (Get-FileHash $f).Hash
    $msg = @()
    # a. Export không có hộp nhập mật khẩu
    $err = ''; $sw = [Diagnostics.Stopwatch]::StartNew()
    try { [void](New-Word).Export($f, (Join-Path (Split-Path $f) 't'), $NoMsg, $null, $null) } catch { $err = $_.Exception.GetBaseException().Message }
    $l = Wait-WordGone
    Info ("a. Export không có hộp nhập: $([Math]::Round($sw.Elapsed.TotalSeconds,1)) giây; " + $err.Replace("`r`n", ' '))
    if (-not $err) { $msg += 'project khóa mà Export không báo lỗi' } elseif ($err -notmatch 'khóa') { $msg += 'thông báo Export không nói project bị khóa' }
    if ($l -gt 0) { $msg += "sót $l WINWORD sau (a)" }
    # b. Import không có hộp nhập mật khẩu
    $err = ''; $sw.Restart()
    try {
        $imp = (Get-T 'ImportItem'); $items = [Activator]::CreateInstance([Collections.Generic.List[int]].GetGenericTypeDefinition().MakeGenericType($imp))
        [void](New-Word).Import($f, (Join-Path $Tmp 'h09w'), $items, $NoMsg, $null, $null)
    } catch { $err = $_.Exception.GetBaseException().Message }
    $l = Wait-WordGone
    Info ("b. Import không có hộp nhập: $([Math]::Round($sw.Elapsed.TotalSeconds,1)) giây; " + $err.Replace("`r`n", ' '))
    if (-not $err) { $msg += 'project khóa mà Import không báo lỗi' } elseif ($err -notmatch 'khóa') { $msg += 'thông báo Import không nói project bị khóa' }
    if ($l -gt 0) { $msg += "sót $l WINWORD sau (b)" }
    # c. Người dùng bấm Hủy ở hộp nhập mật khẩu
    $pc = New-Object PwProvider -ArgumentList @('<cancel>')
    $r = Run-ExportPw $f (Join-Path $Tmp 'h09c') $pc.F 60
    $l = Wait-WordGone
    Info ("c. Hủy nhập: $($r.Secs) giây; kết quả: $($r.H.Result)$($r.H.Error); tiến độ cuối: $($r.Last)")
    if ($r.Stuck) { $msg += "(c) treo, tiến độ cuối: $($r.Last)" } elseif ($r.H.Error -notmatch 'hủy') { $msg += "(c) thông báo không nói đã hủy: $($r.H.Error)" }
    if ($l -gt 0) { $msg += "sót $l WINWORD sau (c)" }
    # d. Mật khẩu sai 3 lần (gõ vào hộp thoại của VBE ẩn; VbeUnlocker chỉ gõ khi cửa sổ đúng là foreground)
    $pd = New-Object PwProvider -ArgumentList @('Zq9dummy')
    $r = Run-ExportPw $f (Join-Path $Tmp 'h09d') $pd.F 120
    $l = Wait-WordGone
    Info ("d. Sai mật khẩu: $($r.Secs) giây; hỏi $($pd.Calls) lần; kết quả: $($r.H.Result)$($r.H.Error); tiến độ cuối: $($r.Last)")
    if ($r.Stuck) { $msg += "(d) treo sau $($r.Secs) giây, tiến độ cuối: $($r.Last)" }
    else {
        if ($r.H.Result) { $msg += '(d) mật khẩu sai mà Export thành công' }
        elseif ($r.H.Error -notmatch '3 lần|điều khiển được hộp thoại') { $msg += "(d) thông báo lạ: $($r.H.Error)" }
    }
    if ($l -gt 0) { $msg += "sót $l WINWORD sau (d)" }
    if ((Get-FileHash $f).Hash -ne $h0) { $msg += 'file bị đổi' }
    $msg -join '; '
}

try {
    $Results | Export-Csv (Join-Path $PSScriptRoot 'GroupH.result.csv') -NoTypeInformation -Encoding UTF8
    $c = @($Results | Group-Object KetQua | ForEach-Object { "$($_.Name)=$($_.Count)" })
    Write-Host ""; Write-Host ("Tổng: " + ($c -join '  '))
    $n = if ($UserWord) { 0 } else { @(New-WordPids).Count }
    if ($n -gt 0) { Write-Host "CẢNH BÁO: còn $n tiến trình WINWORD mới" -ForegroundColor Red }
} finally {
    Get-ChildItem $AppDir -File -ErrorAction SilentlyContinue | Where-Object { -not $AppSnap.ContainsKey($_.Name) } | Remove-Item -Force -ErrorAction SilentlyContinue
    foreach ($k in $AppSnap.Keys) { [IO.File]::WriteAllBytes((Join-Path $AppDir $k), $AppSnap[$k]) }
    Remove-Item $Tmp -Recurse -Force -ErrorAction SilentlyContinue
}
