# Test tự động nhóm A (không cần Office) - xem docs/CHECKLIST_AUTOTEST.md
# Chạy:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupA.ps1 [-Exe <VbaSync.exe>] [-Only T-C03,T-C04]
# Nạp VbaSync.exe bằng reflection, gọi trực tiếp các hàm trong Core. Không mở Excel/Word/BricsCAD, không đụng file thật.
# Ghi chú: test chạm settings.json thật trong %APPDATA%\VbaSync nên sao lưu byte trước và khôi phục sau (try/finally).
# Kết quả: PASS = hành vi đúng; FAIL = lỗi tái hiện được (kỳ vọng với lỗi chưa sửa); SKIP = chưa viết được, ghi lý do.
param(
    [string]$Exe = '',
    [string[]]$Only = @()
)
$ErrorActionPreference = 'Stop'
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem, System.Web.Extensions
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot '..\..\src\VbaSync\bin\Debug\net48\VbaSync.exe' }
$Exe = (Resolve-Path $Exe).Path

Add-Type -TypeDefinition @'
using System; using System.Collections.Concurrent; using System.Reflection; using System.Threading;
public static class Par {
  public static string Threads(MethodInfo m, int threads, int n) {
    var errs = new ConcurrentQueue<string>(); var ts = new Thread[threads];
    for (int i = 0; i < threads; i++) { int id = i;
      ts[i] = new Thread(() => { var r = new Random(id);
        try { for (int k = 0; k < n; k++) m.Invoke(null, new object[] { "Chuỗi thử " + r.Next() + " số " + k }); }
        catch (Exception e) { var b = e.GetBaseException(); errs.Enqueue(b.GetType().Name + ": " + b.Message); } });
      ts[i].IsBackground = true; ts[i].Start(); }
    foreach (var t in ts) t.Join();
    string s; return errs.TryDequeue(out s) ? s : null;
  }
  public static string WithTimeout(MethodInfo m, object[] args, int ms, out object result) {
    object res = null; string err = null;
    var t = new Thread(() => { try { res = m.Invoke(null, args); } catch (Exception e) { var b = e.GetBaseException(); err = b.GetType().Name + ": " + b.Message; } });
    t.IsBackground = true; t.Start();
    if (!t.Join(ms)) { result = null; return "timeout"; }
    result = res; return err == null ? "ok" : "error " + err;
  }
}
'@

$asm = [Reflection.Assembly]::LoadFrom($Exe)
$BF = [Reflection.BindingFlags]'Static,Public,NonPublic'
$IF = [Reflection.BindingFlags]'Instance,Public,NonPublic'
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
function Field([string]$type, [string]$name) { (Get-T $type).GetField($name, $BF) }

$Tmp = Join-Path ([IO.Path]::GetTempPath()) ('vbasync_autotest_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $Tmp | Out-Null
$Utf8 = New-Object Text.UTF8Encoding($false)
$Cp932 = [Text.Encoding]::GetEncoding(932)

# ---------- Dựng file xlsx tối thiểu ----------
function New-Zip([string]$path, [hashtable]$parts) {
    if (Test-Path $path) { Remove-Item $path -Force }
    $fs = [IO.File]::Create($path)
    $z = New-Object IO.Compression.ZipArchive($fs, [IO.Compression.ZipArchiveMode]::Create)
    foreach ($k in $parts.Keys) {
        $e = $z.CreateEntry($k)
        $s = $e.Open(); $b = $Utf8.GetBytes([string]$parts[$k]); $s.Write($b, 0, $b.Length); $s.Dispose()
    }
    $z.Dispose(); $fs.Dispose()
}
function New-Xlsx([string]$path, [string]$sheetData, [string]$numFmts = '', [string]$xfs = '<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>', [string]$extraWb = '') {
    $ns = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'
    $nf = if ($numFmts) { "<numFmts>$numFmts</numFmts>" } else { '' }
    New-Zip $path @{
        '_rels/.rels' = '<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>'
        'xl/workbook.xml' = "<?xml version=`"1.0`"?>$extraWb<workbook xmlns=`"$ns`" xmlns:r=`"http://schemas.openxmlformats.org/officeDocument/2006/relationships`"><sheets><sheet name=`"S1`" sheetId=`"1`" r:id=`"rId1`"/></sheets></workbook>"
        'xl/_rels/workbook.xml.rels' = '<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>'
        'xl/styles.xml' = "<?xml version=`"1.0`"?><styleSheet xmlns=`"$ns`">$nf<fonts count=`"1`"><font><sz val=`"11`"/></font></fonts><fills count=`"1`"><fill><patternFill patternType=`"none`"/></fill></fills><borders count=`"1`"><border/></borders><cellStyleXfs count=`"1`"><xf numFmtId=`"0`" fontId=`"0`" fillId=`"0`" borderId=`"0`"/></cellStyleXfs><cellXfs count=`"9`">$xfs</cellXfs></styleSheet>"
        'xl/worksheets/sheet1.xml' = "<?xml version=`"1.0`"?><worksheet xmlns=`"$ns`"><sheetData>$sheetData</sheetData></worksheet>"
    }
}
function Cells-Text([string]$xlsx) {
    $parts = Val (Call 'XlsxReader' 'Read' @($xlsx))
    $p = $parts | Where-Object { $_.TypeName -eq 'Ô trong sheet' } | Select-Object -First 1
    if ($p) { $p.Text } else { '(không thấy phần Ô; có: ' + ((@($parts) | ForEach-Object { $_.TypeName }) -join ' | ') + ')' }
}
function Run-Compare([string]$a, [string]$b, $opts = $null) {
    if ($null -eq $opts) { $opts = Val (Call 'CompareOptions' 'Defaults'); $opts.Values = $true }
    Val (Call 'CompareService' 'Run' @($a, $b, $null, $null, $null, $opts))
}

# ---------- Khung chạy test ----------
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

# ---------- Sao lưu settings.json thật ----------
$AppDir = Val (Call 'AppData' 'get_Dir')
$Cfg = Join-Path $AppDir 'settings.json'
$CfgBak = if (Test-Path $Cfg) { [IO.File]::ReadAllBytes($Cfg) } else { $null }
$ExistingBackups = @(Get-ChildItem $AppDir -Filter 'settings*' -ErrorAction SilentlyContinue | ForEach-Object { $_.Name })

try {

# ===== T-C03: định dạng số bị nhận nhầm là ngày =====
Test 'T-C03' 'IsDateFormat: 0.00E+00 và General" kg" không phải ngày' {
    $fm = '<numFmt numFmtId="164" formatCode="0.00E+00"/><numFmt numFmtId="165" formatCode="General&quot; kg&quot;"/>'
    $at = 'fontId="0" fillId="0" borderId="0" xfId="0"'; $xf = "<xf numFmtId=`"0`" $at/><xf numFmtId=`"164`" $at/><xf numFmtId=`"165`" $at/>"
    $a = Join-Path $Tmp 'c03a.xlsx'; $b = Join-Path $Tmp 'c03b.xlsx'
    New-Xlsx $a '<row r="1"><c r="A1" s="1"><v>45000.5</v></c><c r="B1" s="2"><v>45000.5</v></c></row>' $fm $xf
    New-Xlsx $b '<row r="1"><c r="A1" s="1"><v>45000.50001</v></c><c r="B1" s="2"><v>45000.50001</v></c></row>' $fm $xf
    $ta = Cells-Text $a
    $msg = @()
    if ($ta -notmatch 'A1 = ') { return "fixture không đọc được: $ta" }
    if ($ta -match '\d{4}/\d\d/\d\d') { $msg += "số bị in như ngày: $($ta.Trim() -replace '\s+',' ')" }
    $item = (Run-Compare $a $b) | Where-Object { $_.Name -like '*Giá trị' } | Select-Object -First 1
    if ($item -and $item.Status.ToString() -eq 'Same') { $msg += 'hai giá trị số khác nhau nhưng báo Giống nhau' }
    $msg -join '; '
}

# ===== T-C04: ký tự "\" không được escape =====
Test 'T-C04' 'Quote: chữ a\nb khác ô có xuống dòng thật' {
    $a = Join-Path $Tmp 'c04a.xlsx'; $b = Join-Path $Tmp 'c04b.xlsx'
    New-Xlsx $a '<row r="1"><c r="A1" t="inlineStr"><is><t>a\nb</t></is></c></row>'
    New-Xlsx $b '<row r="1"><c r="A1" t="inlineStr"><is><t>a&#10;b</t></is></c></row>'
    $ta = Cells-Text $a; $tb = Cells-Text $b
    if ($ta -notmatch 'A1 = ') { return "fixture không đọc được: $ta" }
    if ($ta -eq $tb) { return "hai ô khác nội dung nhưng ra cùng chuỗi: $($ta.Trim())" }
}

# ===== T-C13: tag phiên bản quá lớn =====
Test 'T-C13' 'PickLatest bỏ qua tag có số tràn Integer' {
    $sha = 'a' * 64
    function Rel($tag) { @{ tag_name = $tag; draft = $false; prerelease = $false; body = ''; assets = @(@{ name = 'VbaSync.exe'; browser_download_url = 'https://github.com/x/VbaSync.exe'; size = 100; digest = "sha256:$sha" }) } }
    $json = (New-Object Web.Script.Serialization.JavaScriptSerializer).Serialize(@((Rel 'vbasync-v99999999999.0'), (Rel 'vbasync-v1.2.3')))
    try { $info = Val (Call 'UpdateService' 'PickLatest' @($json)) } catch { return "PickLatest ném $($_.Exception.GetType().Name): $($_.Exception.Message) (mọi lần kiểm tra cập nhật hỏng)" }
    if ($null -eq $info) { return 'trả Nothing, mất bản hợp lệ' }
    if ($info.Tag -ne 'vbasync-v1.2.3') { return "trả tag $($info.Tag)" }
}

# ===== T-C02: ghi file không nguyên tử / hỏng thì mất dữ liệu =====
Test 'T-C02' 'settings.json, manifest, snapshot hỏng: giữ bản hỏng, snapshot cũ còn' {
    $msg = @()
    [IO.File]::WriteAllText($Cfg, '{"Language":"ja","BackupKeep":7,"Back', $Utf8)
    $s = Val (Call 'AppSettings' 'Load')
    if ($null -eq $s) { $msg += 'Load trả Nothing' }
    $kept = @(Get-ChildItem $AppDir -Filter 'settings*' | Where-Object { $_.Name -ne 'settings.json' -and $ExistingBackups -notcontains $_.Name })
    if ($kept.Count -eq 0) { $msg += 'settings.json hỏng không được lưu bản .bak/.corrupt (lần Save sau sẽ mất hết)' }
    $kept | ForEach-Object { Remove-Item $_.FullName -Force }

    $d = Join-Path $Tmp 'c02m'; New-Item -ItemType Directory $d | Out-Null
    [IO.File]::WriteAllText((Join-Path $d '.vbasync.json'), '{"Version":1,"Entries":[{"Name":"A', $Utf8)
    $m = Val (Call 'Manifest' 'Load' @($d))
    if ($null -ne $m) { $msg += 'manifest hỏng nhưng Load vẫn trả đối tượng' }
    if (@(Get-ChildItem $d -Filter '.vbasync*' | Where-Object { $_.Name -ne '.vbasync.json' }).Count -eq 0) { $msg += 'manifest hỏng không được lưu bản .bak/.corrupt' }

    $sd = Join-Path $Tmp 'c02s'; New-Item -ItemType Directory $sd | Out-Null
    $root = Val (Call 'SnapshotStore' 'RootOf' @($sd))
    New-Item -ItemType Directory $root | Out-Null
    [IO.File]::WriteAllText((Join-Path $root 'Old.bas'), 'old', $Utf8)
    $kvT = [Collections.Generic.KeyValuePair[string, byte[]]]
    $arr = [Array]::CreateInstance($kvT, 2)
    $arr.SetValue([Activator]::CreateInstance($kvT, [object[]]@('Good.bas', [byte[]](1, 2))), 0)
    $arr.SetValue([Activator]::CreateInstance($kvT, [object[]]@('Bad?.bas', [byte[]](3))), 1)
    $threw = $false
    try { Call 'SnapshotStore' 'ReplaceAll' @([string]$sd, $arr) | Out-Null } catch { $threw = $true }
    if (-not $threw) { $msg += 'ReplaceAll với tên không hợp lệ không báo lỗi (test không hợp lệ)' }
    if (-not (Test-Path (Join-Path $root 'Old.bas'))) { $msg += 'ReplaceAll lỗi giữa chừng đã xóa snapshot cũ (Old.bas)' }
    $msg -join '; '
}

# ===== T-C11: một trường sai kiểu làm reset toàn bộ cài đặt =====
Test 'T-C11' 'settings.json một trường sai kiểu: các trường hợp lệ còn' {
    [IO.File]::WriteAllText($Cfg, '{"Language":"ja","BackupKeep":"abc"}', $Utf8)
    $s = Val (Call 'AppSettings' 'Load')
    if ($s.Language -ne 'ja') { return "Language=$($s.Language), bị reset về mặc định do một trường sai kiểu" }
}

# ===== T-C01: ký tự ngoài CP932 và hash manifest =====
Test 'T-C01' 'Import ký tự ngoài CP932: Export không ghi đè mất ký tự gốc' {
    $dir = Join-Path $Tmp 'c01'; $code = Val (Call 'ExportService' 'CodeDirOf' @($dir))
    New-Item -ItemType Directory $code -Force | Out-Null
    $emoji = [char]::ConvertFromUtf32(0x1F600)
    [IO.File]::WriteAllText((Join-Path $code 'Mod1.bas'), "Attribute VB_Name = `"Mod1`"`r`nSub A()`r`n' $emoji ①`r`nEnd Sub`r`n", $Utf8)
    $feT = Get-T 'FileEntry'; $en = [Activator]::CreateInstance($feT)
    $feT.GetProperty('Name').SetValue($en, 'Mod1.bas'); $feT.GetProperty('TypeName').SetValue($en, 'Module')
    $feT.GetProperty('Status').SetValue($en, [Enum]::Parse($feT.GetProperty('Status').PropertyType, 'Modified'))
    $list = [Activator]::CreateInstance([Collections.Generic.List`1].MakeGenericType($feT)); $list.Add($en)
    $plan = Val (Call 'ImportService' 'Prepare' @([string]$dir, $list, [string](Join-Path $Tmp 'c01t')))
    $msg = @()
    if ($plan.Lossy.Count -eq 0) { $msg += 'Prepare không đưa file vào Lossy' }
    Call 'ImportService' 'CommitManifest' @($plan) | Out-Null
    $m = Val (Call 'Manifest' 'Load' @($dir))
    $snapPath = Join-Path (Val (Call 'SnapshotStore' 'RootOf' @($dir))) 'Mod1.bas'
    # Excel trả về đúng bản đã import (có "?" thay ký tự ngoài CP932)
    $exp = Join-Path $Tmp 'c01_export.bas'; Copy-Item $snapPath $exp
    $keep = Val (Call 'ExportService' 'KeepLocal' @([string]$dir, 'Mod1.bas', [string]$exp, $m))
    if (-not $keep) { $msg += 'Excel chưa đổi từ lần import nhưng Export vẫn ghi đè file gốc (mất emoji)' }
    # Excel đã đổi thật: phải ghi đè bình thường
    [IO.File]::WriteAllText($exp, "Attribute VB_Name = `"Mod1`"`r`nSub A()`r`nEnd Sub`r`n", $Cp932)
    $keep2 = Val (Call 'ExportService' 'KeepLocal' @([string]$dir, 'Mod1.bas', [string]$exp, $m))
    if ($keep2) { $msg += 'Excel đã đổi nhưng Export lại giữ file cũ (sẽ mất thay đổi từ Excel)' }
    $msg -join '; '
}

# ===== T-H14: giải mã encoding và xuống dòng =====
Test 'T-H14' 'DecodeText/Normalize: UTF-16, UTF-8 BOM, UTF-8 không BOM, CP932, xuống dòng lẫn' {
    $msg = @()
    $dec = { param($bytes) Val (Call 'Normalizer' 'DecodeText' @(, [byte[]]$bytes)) }
    $u16 = (& $dec ([Text.Encoding]::Unicode.GetPreamble() + [Text.Encoding]::Unicode.GetBytes('Sub A()')))
    if ($u16 -ne 'Sub A()') { $msg += "UTF-16LE có BOM giải mã ra rác ($($u16.Length) ký tự, có NUL: $(($u16.IndexOf([char]0) -ge 0)))" }
    $vi = 'Chào bạn Việt Nam ệ'
    if ((& $dec ([Text.Encoding]::UTF8.GetPreamble() + $Utf8.GetBytes($vi))) -ne $vi) { $msg += 'UTF-8 BOM sai' }
    if ((& $dec ($Utf8.GetBytes($vi))) -ne $vi) { $msg += 'UTF-8 không BOM tiếng Việt sai' }
    $jp = '日本語のテスト'
    if ((& $dec ($Cp932.GetBytes($jp))) -ne $jp) { $msg += 'CP932 tiếng Nhật không round-trip' }
    $n = Val (Call 'Normalizer' 'Normalize' @("a`rb`nc`r`nd", $false))
    if ($n -ne "a`r`nb`r`nc`r`nd`r`n") { $msg += "CRLF chuẩn sai: $($n -replace "`r",'\r' -replace "`n",'\n')" }
    $msg -join '; '
}

# ===== T-C12: progress = Nothing =====
Test 'T-C12' 'CompareService.Run với progress=Nothing (đường xlsx)' {
    $a = Join-Path $Tmp 'c12a.xlsx'; $b = Join-Path $Tmp 'c12b.xlsx'
    New-Xlsx $a '<row r="1"><c r="A1" t="inlineStr"><is><t>x</t></is></c></row>'
    New-Xlsx $b '<row r="1"><c r="A1" t="inlineStr"><is><t>y</t></is></c></row>'
    $r = Run-Compare $a $b
    if (@($r).Count -eq 0) { return 'không có kết quả' }
    'SKIP' | Out-Null
}
$Results[$Results.Count - 1] | ForEach-Object { if ($_.Id -eq 'T-C12' -and $_.KetQua -eq 'PASS') { $_.ChiTiet = 'đường xlsx không gọi host nên không chạm ReadSide (CompareService.vb:560); ca Excel/CAD cần host thật, thuộc nhóm C' } }

# ===== T-C14: CountLines =====
Test 'T-C14' 'CompareService.CountLines khớp Normalizer.CountLines' {
    $s = "a`r`nb`r`n"
    $x = Val (Call 'CompareService' 'CountLines' @($s)); $y = Val (Call 'Normalizer' 'CountLines' @($s))
    if ($x -ne $y) { return "CompareService=$x, Normalizer=$y (văn bản 2 dòng)" }
}

# ===== T-C15: ngày Excel =====
Test 'T-C15' 'DateText: serial 59 và 61 (lỗi năm nhuận 1900 của Excel)' {
    $msg = @()
    $d59 = Val (Call 'XlsxReader' 'DateText' @([double]59, $false))
    if ($d59 -ne '1900/02/28') { $msg += "serial 59 ra $d59 (Excel: 1900/02/28)" }
    $d61 = Val (Call 'XlsxReader' 'DateText' @([double]61, $false))
    if ($d61 -ne '1900/03/01') { $msg += "serial 61 ra $d61 (Excel: 1900/03/01)" }
    $msg -join '; '
}

# ===== T-C25: AreEquivalent == (Compare.Hunks = 0) =====
Test 'T-C25' 'AreEquivalent khớp Compare (property test ngẫu nhiên, 400 ca)' {
    $rnd = New-Object Random(12345)
    $pool = @('Sub A()', 'End Sub', '', '  x = 1', 'x = 1', "' ghi chú", 'X = 1', 'If a Then', 'End If', '   ')
    $dT = Get-T 'DiffOptions'; $bad = @()
    for ($i = 0; $i -lt 400; $i++) {
        $mk = { $n = $rnd.Next(0, 7); (1..$n | ForEach-Object { $pool[$rnd.Next($pool.Count)] }) -join "`r`n" }
        $a = & $mk; $b = if ($rnd.Next(3) -eq 0) { $a } else { & $mk }
        $o = [Activator]::CreateInstance($dT)
        $o.IgnoreSpace = [bool]$rnd.Next(2); $o.IgnoreCase = [bool]$rnd.Next(2); $o.IgnoreBlank = [bool]$rnd.Next(2)
        $o.IgnoreComment = [bool]$rnd.Next(2); if ($o.IgnoreComment) { $o.CommentKind = [Enum]::Parse($dT.GetProperty('CommentKind').PropertyType, 'Vba') }
        $eq = Val (Call 'DiffEngine' 'AreEquivalent' @($a, $b, $o))
        $m = (Get-T 'DiffEngine').GetMethods($BF) | Where-Object { $_.Name -eq 'Compare' -and $_.GetParameters().Count -eq 3 } | Select-Object -First 1
        $res = $m.Invoke($null, @($a, $b, $o))
        if ($eq -ne ($res.Hunks.Count -eq 0)) { $bad += "ca $i (AreEquivalent=$eq, Hunks=$($res.Hunks.Count)) A=[$($a -replace "`r`n",'|')] B=[$($b -replace "`r`n",'|')]" }
        if ($bad.Count -ge 3) { break }
    }
    if ($bad.Count) { $bad -join ' ;; ' }
}

# ===== T-C06: hiệu năng diff =====
Test 'T-C06' 'Compare 20.000 dòng lặp xáo trộn <5 s; một dòng 300 KB' {
    $rnd = New-Object Random(7); $sbA = New-Object Text.StringBuilder; $sbB = New-Object Text.StringBuilder
    for ($i = 0; $i -lt 20000; $i++) {
        [void]$sbA.Append($(if ($i % 2) { 'End If' } else { "x$i" })).Append("`r`n")
        [void]$sbB.Append($(if ($rnd.Next(2)) { 'End If' } else { "y$($rnd.Next(20000))" })).Append("`r`n")
    }
    $m = (Get-T 'DiffEngine').GetMethods($BF) | Where-Object { $_.Name -eq 'Compare' -and $_.GetParameters().Count -eq 2 } | Select-Object -First 1
    $msg = @(); $res = $null
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $st = [Par]::WithTimeout($m, [object[]]@([string]$sbA.ToString(), [string]$sbB.ToString()), 30000, [ref]$res)
    $sw.Stop()
    if ($st -ne 'ok') { $msg += "20.000 dòng: $st sau $([int]$sw.Elapsed.TotalSeconds) s" }
    elseif ($sw.Elapsed.TotalSeconds -gt 5) { $msg += "20.000 dòng mất $([math]::Round($sw.Elapsed.TotalSeconds,1)) s (>5 s)" }
    $big = 'a' * 150000; $big2 = 'a' * 149999 + 'b'
    $sw.Restart(); $res2 = $null
    $st = [Par]::WithTimeout($m, [object[]]@([string]$big, [string]$big2), 15000, [ref]$res2)
    $sw.Stop()
    if ($st -ne 'ok') { $msg += "dòng 150.000 ký tự: $st" } elseif ($sw.Elapsed.TotalSeconds -gt 3) { $msg += "dòng dài mất $([math]::Round($sw.Elapsed.TotalSeconds,1)) s" }
    $msg -join '; '
}

# ===== T-C05: entity XML lồng nhau (billion laughs thu nhỏ) =====
Test 'T-C05' 'XlsxReader: DTD với entity lồng nhau không được bung hàng chục MB' {
    $ents = '<!ENTITY e0 "lollollollollol">'
    for ($i = 1; $i -le 6; $i++) { $p = $i - 1; $ents += "<!ENTITY e$i `"" + ("&e$p;" * 10) + '">' }
    $dtd = "<!DOCTYPE workbook [$ents]>"
    $a = Join-Path $Tmp 'c05.xlsx'
    New-Zip $a @{
        '_rels/.rels' = '<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>'
        'xl/workbook.xml' = "<?xml version=`"1.0`"?>$dtd<workbook xmlns=`"http://schemas.openxmlformats.org/spreadsheetml/2006/main`" xmlns:r=`"http://schemas.openxmlformats.org/officeDocument/2006/relationships`"><sheets/><definedNames><definedName name=`"N`">&e6;</definedName></definedNames></workbook>"
    }
    $m = (Get-T 'XlsxReader').GetMethod('Read', $BF); $res = $null
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $st = [Par]::WithTimeout($m, [object[]]@([string]$a), 20000, [ref]$res); $sw.Stop()
    if ($st -ne 'ok') { return "Read: $st" }
    $len = ($res | ForEach-Object { $_.Text.Length } | Measure-Object -Sum).Sum
    if ($len -gt 1000000) { return "entity bị bung ra $([math]::Round($len/1MB,1)) triệu ký tự trong $([math]::Round($sw.Elapsed.TotalSeconds,1)) s (DTD đang được xử lý)" }
}

# ===== T-C18: docx hỏng =====
Test 'T-C18' 'DocxReader: file .docx 0 byte và cụt không ném lỗi thô' {
    $msg = @()
    foreach ($case in @(@('c18a.docx', [byte[]]@()), @('c18b.docx', [byte[]](0x50, 0x4B)))) {
        $p = Join-Path $Tmp $case[0]; [IO.File]::WriteAllBytes($p, $case[1])
        try { Call 'DocxReader' 'Read' @($p, $null) | Out-Null } catch { if ($_.Exception.GetType().Name -ne 'HostException') { $msg += "$($case[0]): ném $($_.Exception.GetType().Name) ($($_.Exception.Message))" } }
    }
    $msg -join '; '
}

# ===== T-C19: tên entry zip dùng "\" =====
Test 'T-C19' 'XlsxReader: entry zip dùng dấu \ vẫn đọc được ô' {
    $a = Join-Path $Tmp 'c19.xlsx'
    New-Zip $a @{
        '_rels\.rels' = '<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>'
        'xl\workbook.xml' = '<?xml version="1.0"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="S1" sheetId="1" r:id="rId1"/></sheets></workbook>'
        'xl\_rels\workbook.xml.rels' = '<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>'
        'xl\worksheets\sheet1.xml' = '<?xml version="1.0"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>hello</t></is></c></row></sheetData></worksheet>'
    }
    $z = [IO.Compression.ZipFile]::OpenRead($a); $names = @($z.Entries | ForEach-Object { $_.FullName }); $z.Dispose()
    if (-not ($names | Where-Object { $_.Contains('\') })) { return 'SKIP: .NET đã đổi "\" thành "/" khi ghi zip, không dựng được fixture' }
    if ((Cells-Text $a) -notmatch 'hello') { return 'không đọc được ô A1 (toàn bộ sheet rơi vào "Phần khác")' }
}

# ===== T-C07: Loc đa luồng =====
Test 'T-C07' 'Loc.T chế độ Nhật: 8 luồng gọi song song không ném lỗi' {
    $s = Val (Call 'AppSettings' 'get_Current'); $old = $s.Language; $s.Language = 'ja'
    try {
        $loc = Get-T 'Loc'; $m = $loc.GetMethod('T', $BF)
        $fJa = $loc.GetField('_ja', $BF); $fLoaded = $loc.GetField('_loaded', $BF); $fPat = $loc.GetField('_patterns', $BF); $fCache = $loc.GetField('_cache', $BF)
        for ($round = 0; $round -lt 15; $round++) {
            $fJa.SetValue($null, $null); $fLoaded.SetValue($null, $false)
            $fPat.GetValue($null).Clear(); $fCache.GetValue($null).Clear()
            $err = [Par]::Threads($m, 8, 1500)
            if ($err) { return "vòng $round : $err" }
        }
        $cache = $fCache.GetValue($null).Count
        if ($cache -gt 50000) { return "cache không giới hạn: $cache mục sau 12.000 chuỗi khác nhau" }
    } finally { $s.Language = $old; (Get-T 'Loc').GetField('_ja', $BF).SetValue($null, $null) }
}

# ===== Chưa viết được =====
Test 'T-C09' '(nhóm B) .frx sửa riêng' { 'SKIP: thuộc nhóm B' }
# ===== T-H17: KillIfSame không dừng tiến trình khác giờ bắt đầu / khác tên =====
Test 'T-H17' 'KillIfSame: sai giờ bắt đầu hoặc sai tên thì không kill, đúng thì kill' {
    $proc = Start-Process powershell -ArgumentList '-NoProfile', '-Command', 'Start-Sleep 60' -WindowStyle Hidden -PassThru   # chỉ dừng tiến trình này, theo PID
    try {
        Start-Sleep -Milliseconds 800
        $started = $proc.StartTime
        $r1 = (Val (Call 'CancelSource' 'KillIfSame' @($proc, 'powershell', $started.AddSeconds(5))))
        $proc.Refresh(); if ($r1 -or $proc.HasExited) { return 'kill dù giờ bắt đầu khác' }
        $r2 = (Val (Call 'CancelSource' 'KillIfSame' @($proc, 'EXCEL', $started)))
        $proc.Refresh(); if ($r2 -or $proc.HasExited) { return 'kill dù tên khác' }
        $r3 = (Val (Call 'CancelSource' 'KillIfSame' @($proc, 'powershell', $started)))
        $proc.WaitForExit(3000) | Out-Null
        if (-not $r3 -or -not $proc.HasExited) { return 'không kill khi đúng tên và giờ bắt đầu' }
    } finally { if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force } }
}
foreach ($x in @(
    @('T-C16', 'Chuỗi nén .frx tiếng Nhật', 'cần dựng file compound (CFB) nhị phân; làm riêng cùng FrxLayout'),
    @('T-C17', 'CFB có FAT vòng', 'cần dựng file compound (CFB) nhị phân'),
    @('T-C20', 'AlignRows hàng khóa rỗng', 'cần định nghĩa hành vi mong muốn (cảnh báo hay không ghép) trước khi viết assert'),
    @('T-C22', 'BackupSummary tên 2 dấu cách', 'chưa xem kiểu BackupMeta; viết cùng nhóm B (Backup)'),
    @('T-C24', 'ReportBuilder song song', 'chưa có chữ ký Build ổn định để gọi; cần đọc thêm'),
    @('T-H22', 'ProgressTracker Feed', 'cần trích chuỗi thật host phát; viết cùng nhóm C')
)) { $id = $x[0]; $nm = $x[1]; $why = $x[2]; Test $id $nm ([scriptblock]::Create("'SKIP: $why'")) }

} finally {
    if ($null -ne $CfgBak) { [IO.File]::WriteAllBytes($Cfg, $CfgBak) } elseif (Test-Path $Cfg) { Remove-Item $Cfg -Force }
    Get-ChildItem $AppDir -Filter 'settings*' -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'settings.json' -and $ExistingBackups -notcontains $_.Name } | Remove-Item -Force
    Remove-Item $Tmp -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ''
$g = $Results | Group-Object KetQua | ForEach-Object { "$($_.Name)=$($_.Count)" }
Write-Host ("Tổng: " + ($g -join '  ')) -ForegroundColor Cyan
$out = Join-Path $PSScriptRoot 'GroupA.result.csv'
$Results | Export-Csv $out -NoTypeInformation -Encoding UTF8
Write-Host "Đã ghi $out"
if (($Results | Where-Object { $_.KetQua -in 'FAIL', 'ERROR' }).Count -gt 0) { exit 1 } else { exit 0 }
