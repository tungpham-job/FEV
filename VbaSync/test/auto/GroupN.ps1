# Test tự động nhóm N: .xls/.doc KHÓA PROJECT VBA ở Sync (giai đoạn 3, không biết mật khẩu: chỉ test các đường không cần mật khẩu đúng) - xem docs/spec/legacy-formats.md
# Chạy:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupN.ps1 [-Exe <VbaSync.exe>] [-Xls <file .xls mẫu>] [-Doc <file .doc mẫu>] [-Only T-J01]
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
if (-not $Doc) { $Doc = Join-Path $samples '009_pass.doc' }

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
$Tmp = Join-Path ([IO.Path]::GetTempPath()) ('vbasync_autotestN_' + [Guid]::NewGuid().ToString('N'))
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
$XlsL = Join-Path $samples ((Get-ChildItem $samples -File | Where-Object { $_.Name -match '_pass\.xls$' } | Select-Object -First 1).Name)
$DocL = Join-Path $samples '009_pass.doc'
$Fmts = @(
    @{ N = 'xls'; Src = $XlsL; Host = 'ExcelHost' },
    @{ N = 'doc'; Src = $DocL; Host = 'WordHost' })
$Results = New-Object Collections.Generic.List[object]
function Test([string]$id, [string]$name, [scriptblock]$body) {
    if ($Only.Count -gt 0 -and ($Only -notcontains $id)) { return }
    $status = 'PASS'; $detail = ''
    try {
        if ($UserOffice) { $r = 'SKIP: máy đang có Excel/Word của người dùng' } else { $r = & $body }
        if ($r -is [string] -and $r.StartsWith('SKIP')) { $status = 'SKIP'; $detail = $r.Substring(4).Trim(' :') }
        elseif ($r -is [string] -and $r.Length -gt 0) { $status = 'FAIL'; $detail = $r }
    } catch { $status = 'ERROR'; $detail = $_.Exception.Message + ' @ dòng ' + $_.InvocationInfo.ScriptLineNumber }
    $Results.Add([pscustomobject]@{ Id = $id; Ten = $name; KetQua = $status; ChiTiet = $detail })
    Write-Host ("[{0}] {1} {2}" -f $status, $id, $name)
    if ($detail) { Write-Host ("        " + $detail) }
}
function Each-Fmt([scriptblock]$body) { $msg = @(); foreach ($Fm in $Fmts) { $r = & $body $Fm; if ($r) { $msg += "$($Fm.N): $r" } }; $msg -join ' || ' }
function Run-Op($Fm, [string]$op, $vbaProv, [string]$tag) {
    $f = New-Copy $Fm.Src $tag; $h0 = (Get-FileHash $f).Hash
    $h = New-HostObj $Fm.Host; $err = ''; $sw = [Diagnostics.Stopwatch]::StartNew()
    try {
        if ($op -eq 'export') { $null = $h.Export($f, (Join-Path $Tmp ($tag + 't')), $NoMsg, $vbaProv, $null) }
        else {
            $root = Join-Path (Split-Path $f) 'code'; New-Item -ItemType Directory $root | Out-Null
            $items = New-Object ('System.Collections.Generic.List[' + (Get-T 'ImportItem').FullName + ']')
            $null = $h.Import($f, (Join-Path $Tmp ($tag + 'w')), $items, $NoMsg, $vbaProv, $null)
        }
    } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; $err = $e.Message }
    $secs = [Math]::Round($sw.Elapsed.TotalSeconds, 1); $left = Wait-OfficeGone
    @{ Err = $err; Secs = $secs; Left = $left; Changed = ((Get-FileHash $f).Hash -ne $h0) }
}
Test 'T-N01' 'Export file khóa VBA không có hộp nhập: báo rõ, không treo, file không đổi' {
    Each-Fmt { param($Fm) $o = Run-Op $Fm 'export' $null ('n01_' + $Fm.N); Info "$($Fm.N): $($o.Secs)s '$($o.Err)'"
        $m = @(); if (-not $o.Err) { $m += 'không báo lỗi' }; if ($o.Secs -gt 90) { $m += "mất $($o.Secs)s" }; if ($o.Changed) { $m += 'file đổi' }; if ($o.Left) { $m += "sót $($o.Left)" }; $m -join '; ' }
}
Test 'T-N02' 'Export, hủy nhập mật khẩu VBA: báo hủy, không treo, Office tự đóng' {
    Each-Fmt { param($Fm) $pc = New-Object PwProvider -ArgumentList @('<cancel>'); $o = Run-Op $Fm 'export' $pc.F ('n02_' + $Fm.N); Info "$($Fm.N): $($o.Secs)s hỏi $($pc.Calls) lần '$($o.Err)'"
        $m = @(); if ($o.Err -notmatch 'hủy') { $m += 'không báo hủy' }; if ($o.Secs -gt 90) { $m += "mất $($o.Secs)s" }; if ($o.Changed) { $m += 'file đổi' }; if ($o.Left) { $m += "sót $($o.Left)" }; $m -join '; ' }
}
Test 'T-N03' 'Export, nhập sai 3 lần (mật khẩu giả): dừng sau đúng 3 lần, báo rõ, không treo' {
    Each-Fmt { param($Fm) $pw = New-Object PwProvider -ArgumentList @('Zq9sai'); $o = Run-Op $Fm 'export' $pw.F ('n03_' + $Fm.N); Info "$($Fm.N): $($o.Secs)s hỏi $($pw.Calls) lần '$($o.Err)'"
        $m = @(); if (-not $o.Err) { $m += 'không báo lỗi' }; if ($pw.Calls -gt 3) { $m += "hỏi $($pw.Calls) lần" }; if ($o.Secs -gt 150) { $m += "mất $($o.Secs)s" }; if ($o.Changed) { $m += 'file đổi' }; if ($o.Left) { $m += "sót $($o.Left)" }; $m -join '; ' }
}
Test 'T-N04' 'Import vào file khóa VBA không có hộp nhập: báo rõ, không ghi file gốc' {
    Each-Fmt { param($Fm) $o = Run-Op $Fm 'import' $null ('n04_' + $Fm.N); Info "$($Fm.N): $($o.Secs)s '$($o.Err)'"
        $m = @(); if (-not $o.Err) { $m += 'không báo lỗi' }; if ($o.Changed) { $m += 'file đổi' }; if ($o.Left) { $m += "sót $($o.Left)" }; $m -join '; ' }
}
Test 'T-N99' 'Không sót Office, AppData không đổi' {
    $m = @(); $left = Wait-OfficeGone 5; if ($left) { $m += "sót $left" }
    foreach ($n in $AppSnap.Keys) { if ($n -eq 'vbasync.log') { continue }; $p = Join-Path $AppDir $n; if (-not (Test-Path $p) -or -not [Linq.Enumerable]::SequenceEqual([IO.File]::ReadAllBytes($p), $AppSnap[$n])) { $m += "AppData đổi: $n" } }
    $m -join '; '
}
try { $Results | Export-Csv (Join-Path $PSScriptRoot 'GroupN.result.csv') -NoTypeInformation -Encoding UTF8; Write-Host ("Tổng: " + (@($Results | Group-Object KetQua | % { "$($_.Name)=$($_.Count)" }) -join '  ')) } finally { Remove-Item $Tmp -Recurse -Force -ErrorAction SilentlyContinue }