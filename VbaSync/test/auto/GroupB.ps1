# Test tự động nhóm B (Backup / Import / Restore, không cần Office) - xem docs/CHECKLIST_AUTOTEST.md
# Chạy:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupB.ps1 [-Exe <VbaSync.exe>] [-Only T-H03,T-H04]
# Nạp VbaSync.exe bằng reflection, gọi BackupService / ImportService / SnapshotStore trên thư mục tạm. Không mở Excel/Word/BricsCAD.
# Chỉ ghi vào thư mục tạm; settings.json thật được sao lưu byte và khôi phục (try/finally).
# PASS = hành vi đúng; FAIL = lỗi tái hiện được; SKIP = cần host/UI thật, ghi lý do.
param(
    [string]$Exe = '',
    [string[]]$Only = @()
)
$ErrorActionPreference = 'Stop'
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot '..\..\src\VbaSync\bin\Debug\net48\VbaSync.exe' }
$Exe = (Resolve-Path $Exe).Path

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

$Tmp = Join-Path ([IO.Path]::GetTempPath()) ('vbasync_autotestB_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $Tmp | Out-Null
$Utf8 = New-Object Text.UTF8Encoding($false)
$script:n = 0

function New-Case {
    # thư mục code mới + file VBA giả; trả về @{Dir; File}
    $script:n++
    $d = Join-Path $Tmp ("case$($script:n)"); New-Item -ItemType Directory -Path $d | Out-Null
    $f = Join-Path $d 'Book.xlsm'
    [IO.File]::WriteAllBytes($f, $Utf8.GetBytes('v0'))
    @{ Dir = $d; File = $f }
}
function Set-Bytes([string]$p, [string]$text) { [IO.File]::WriteAllBytes($p, $Utf8.GetBytes($text)) }
function Backup-Folders([string]$dir) {
    $root = Join-Path $dir '.vbasync_backup'
    if (Test-Path $root) { @(Get-ChildItem $root -Directory) } else { @() }
}
function Backup-Contents([string]$dir) {
    @(Backup-Folders $dir | ForEach-Object { $f = Get-ChildItem $_.FullName -File | Where-Object { $_.Name -notin 'summary.txt', '.vbasync.json' } | Select-Object -First 1; if ($f) { $Utf8.GetString([IO.File]::ReadAllBytes($f.FullName)) } })
}
function New-Backup($c, [string]$content, [int]$keep = 3, $meta = $null) {
    Set-Bytes $c.File $content
    Start-Sleep -Milliseconds 1100   # tên thư mục theo giây: tách giây thật để thứ tự không bị lệch do bù giây
    Val (Call 'BackupService' 'Create' @($c.Dir, $c.File, $keep, $meta))
}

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

$AppDir = Val (Call 'AppData' 'get_Dir')
$Cfg = Join-Path $AppDir 'settings.json'
$CfgBak = if (Test-Path $Cfg) { [IO.File]::ReadAllBytes($Cfg) } else { $null }

try {

# ===== T-H03: backup tốt cũ bị Prune thay bằng bản sao y hệt file hiện tại =====
Test 'T-H03' 'Create lặp lại cùng nội dung không đẩy mất backup khác nội dung' {
    $c = New-Case
    foreach ($t in 'A', 'B', 'C') { $null = New-Backup $c $t 3 }
    # mô phỏng 3 lần import lỗi sớm: MainForm vẫn tạo backup của file không đổi
    1..3 | ForEach-Object { Start-Sleep -Milliseconds 1100; $null = Val (Call 'BackupService' 'Create' @($c.Dir, $c.File, 3, $null)) }
    $left = (Backup-Contents $c.Dir) | Sort-Object
    $lost = @('A', 'B') | Where-Object { $left -notcontains $_ }
    if ($lost) { "còn $($left.Count) backup: $($left -join ',') ; mất bản: $($lost -join ',') (Prune xóa theo tuổi, không loại bản trùng nội dung). Mức Core; thứ tự tạo backup trong MainForm.StartImport chưa chạy thật" }
}

# ===== T-H04: backup an toàn trước Khôi phục bị Prune của lần tạo sau xóa =====
Test 'T-H04' 'Backup an toàn (Restore) còn sau khi Create thêm keep+1 lần' {
    $c = New-Case
    $null = New-Backup $c 'A' 3
    $infos = Val (Call 'BackupService' 'List' @($c.Dir))
    Set-Bytes $c.File 'trạng thái hiện tại cần giữ'
    $safety = Val (Call 'BackupService' 'Restore' @($c.Dir, $infos[0], $c.File, 3))
    if (-not $safety -or -not (Test-Path $safety)) { return 'Restore không trả đường dẫn backup an toàn' }
    1..4 | ForEach-Object { $null = New-Backup $c "import $_" 3 }
    if (-not (Test-Path $safety)) { 'backup an toàn bị Prune xóa sau 4 lần Create (keep=3); mất cách hoàn tác Khôi phục' }
}

# ===== T-H05: Create không nguyên tử =====
Test 'T-H05' 'Create lỗi giữa chừng không để thư mục backup dở' {
    $c = New-Case
    $mp = Join-Path $c.Dir '.vbasync.json'; Set-Bytes $mp '{"Version":1,"Entries":[]}'
    $lock = [IO.File]::Open($mp, 'Open', 'Read', 'None')   # File.Copy manifest (lần copy thứ 2) sẽ ném IOException
    $thrown = $false
    try { $null = Call 'BackupService' 'Create' @($c.Dir, $c.File, 3, $null) } catch { $thrown = $true } finally { $lock.Dispose() }
    if (-not $thrown) { return 'không tiêm được lỗi (Create không ném)' }
    $dirs = Backup-Folders $c.Dir
    $lst = Val (Call 'BackupService' 'List' @($c.Dir)); $listed = $lst.Count
    if ($dirs.Count -gt 0 -or $listed -gt 0) { "còn $($dirs.Count) thư mục dở, List liệt kê $listed bản (chỉ có file VBA, thiếu manifest/snapshot) - Restore bản này vẫn ghi đè file" }
}

# ===== T-H05b: Create liên tiếp trong cùng giây =====
Test 'T-H05b' 'Create 3 lần trong cùng giây (keep=1): bản mới nhất còn lại' {
    $c = New-Case
    foreach ($t in 'X', 'Y', 'Z') { Set-Bytes $c.File $t; $null = Val (Call 'BackupService' 'Create' @($c.Dir, $c.File, 1, $null)) }
    $left = @(Backup-Contents $c.Dir)
    if ($left.Count -ne 1 -or $left[0] -ne 'Z') { "còn: $($left -join ',') (kỳ vọng Z). Tên thư mục bù giây bị dùng lại sau Prune nên bản mới có tên cũ hơn và bị xóa ngay" }
}

# ===== T-H06: Restore lỗi giữa chừng =====
Test 'T-H06' 'Restore lỗi ở bước manifest: file, manifest, snapshot đổi cùng nhau hoặc không đổi' {
    $c = New-Case
    $mp = Join-Path $c.Dir '.vbasync.json'
    Set-Bytes $mp '{"Version":1,"Entries":[],"ExportedAt":"cũ"}'
    $null = New-Backup $c 'file cũ' 3
    $infos = Val (Call 'BackupService' 'List' @($c.Dir))
    Set-Bytes $c.File 'file mới'; Set-Bytes $mp '{"Version":1,"Entries":[],"ExportedAt":"mới"}'
    $h0 = (Get-FileHash $c.File).Hash; $m0 = (Get-FileHash $mp).Hash
    $lock = [IO.File]::Open($mp, 'Open', 'Read', 'Read')   # đọc được, không ghi đè được
    $thrown = $false
    try { $null = Call 'BackupService' 'Restore' @($c.Dir, $infos[0], $c.File, 10) } catch { $thrown = $true } finally { $lock.Dispose() }
    if (-not $thrown) { return 'không tiêm được lỗi (Restore không ném)' }
    $fileChanged = (Get-FileHash $c.File).Hash -ne $h0
    $manChanged = (Get-FileHash $mp).Hash -ne $m0
    if ($fileChanged -ne $manChanged) { "file VBA đổi=$fileChanged nhưng manifest đổi=${manChanged}: trạng thái lệch (thư mục code không khớp file VBA); đã có thêm $((Backup-Folders $c.Dir).Count - 1) backup an toàn" }
}

Test 'T-H06b' 'Restore khi file VBA đang bị khóa: dừng ngay, không tạo backup thừa' {
    $c = New-Case
    $null = New-Backup $c 'x' 5
    $infos = Val (Call 'BackupService' 'List' @($c.Dir))
    $before = (Backup-Folders $c.Dir).Count
    $lock = [IO.File]::Open($c.File, 'Open', 'ReadWrite', 'None')
    $thrown = $false
    try { $null = Call 'BackupService' 'Restore' @($c.Dir, $infos[0], $c.File, 5) } catch { $thrown = $true } finally { $lock.Dispose() }
    if (-not $thrown) { return 'Restore không ném khi file bị khóa' }
    $after = (Backup-Folders $c.Dir).Count
    if ($after -ne $before) { "tạo thêm $($after - $before) backup dù Restore thất bại" }
}

# ===== T-H08: ReplaceFileSafely (private trong MainForm) =====
function Invoke-Replace([string]$src, [string]$dst) {
    $m = (Get-T 'MainForm').GetMethods($BF) | Where-Object { $_.Name -eq 'ReplaceFileSafely' } | Select-Object -First 1
    if (-not $m) { throw 'không thấy MainForm.ReplaceFileSafely' }
    try { $m.Invoke($null, @($src, $dst)); return $null } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; return $e }
}
Test 'T-H08' 'ReplaceFileSafely: file gốc bị khóa hoặc ReadOnly thì giữ nguyên, tmp bị dọn' {
    $msg = @()
    foreach ($mode in 'khóa', 'ReadOnly') {
        $c = New-Case
        $src = Join-Path $c.Dir 'src.bin'; Set-Bytes $src 'bản đã import'
        $dst = $c.File; Set-Bytes $dst 'file gốc'
        $h0 = (Get-FileHash $dst).Hash
        $lock = $null
        if ($mode -eq 'khóa') { $lock = [IO.File]::Open($dst, 'Open', 'ReadWrite', 'None') } else { (Get-Item $dst).IsReadOnly = $true }
        try { $err = Invoke-Replace $src $dst } finally { if ($lock) { $lock.Dispose() }; (Get-Item $dst).IsReadOnly = $false }
        if ($null -eq $err) { $msg += "$mode`: không ném lỗi" }
        if ((Get-FileHash $dst).Hash -ne $h0) { $msg += "$mode`: file gốc bị đổi" }
        if (Test-Path ($dst + '.vbasync_tmp')) { $msg += "$mode`: còn file .vbasync_tmp" }
    }
    $msg -join '; '
}

# ===== T-H12: manifest sau Import tính từ file hiện tại trên đĩa =====
Test 'T-H12' 'CommitManifest ghi hash của nội dung đã import, không phải nội dung sửa sau đó' {
    $c = New-Case
    $codeDir = Val (Call 'ExportService' 'CodeDirOf' @($c.Dir))
    New-Item -ItemType Directory -Path $codeDir -Force | Out-Null
    $p = Join-Path $codeDir 'Mod1.bas'
    Set-Bytes $p "Attribute VB_Name = `"Mod1`"`r`nSub A()`r`nEnd Sub`r`n"
    $h1 = Val (Call 'Normalizer' 'HashText' @((Val (Call 'Normalizer' 'ReadNormalized' @($p)))))
    $feT = Get-T 'FileEntry'
    $en = [Activator]::CreateInstance($feT); $en.Name = 'Mod1.bas'; $en.TypeName = 'Module'; $en.Status = [Enum]::Parse((Get-T 'FileStatus'), 'Modified'); $en.Checked = $true
    $list = [Activator]::CreateInstance([Collections.Generic.List`1].MakeGenericType($feT)); $list.Add($en)
    $plan = Val (Call 'ImportService' 'Prepare' @($c.Dir, $list, (Join-Path $c.Dir 'tmp')))
    Set-Bytes $p "Attribute VB_Name = `"Mod1`"`r`nSub A()`r`n  ' người dùng sửa trong lúc import`r`nEnd Sub`r`n"
    $null = Call 'ImportService' 'CommitManifest' @($plan)
    $m = Val (Call 'Manifest' 'Load' @($c.Dir))
    $e = $m.Find('Mod1.bas')
    if (-not $e) { return 'manifest không có entry' }
    if ($e.Sha256 -ne $h1) { 'manifest ghi hash của file đã sửa sau Prepare => file mới sửa hiện là "Không đổi" dù chưa vào VBA' }
}

# ===== SKIP: cần host/UI thật =====
foreach ($x in @(
    @('T-H07', 'File gốc đổi giữa chừng', 'FinishImport là hàm instance của MainForm; cần host chạy chậm hoặc dựng form, làm ở nhóm C/D'),
    @('T-H09', 'Fixture ReadOnly', 'kiểm tra nằm ở ExcelHost/WordHost (mở Excel thật); làm ở nhóm C'),
    @('T-H13', 'Khóa manifest khi import', 'thông báo nằm ở MainForm.FinishImport (UI); làm ở nhóm D'),
    @('T-H16', 'File stale + .frx sửa', 'chưa đọc xong luồng StaleFile/LoadEntries, viết ở lượt sau'),
    @('T-C09', 'Đổi 1 byte .frx', 'cần chốt hành vi mong muốn của LoadEntries với .frx'),
    @('T-H20', 'Tên component Error/Sheet1/module1', 'cần Excel thật để biết tên nào bị từ chối (chưa kiểm chứng), làm ở nhóm C'),
    @('T-C21', 'Đường dẫn dài + tên Nhật', 'cần host thật để rollback có ý nghĩa; làm ở nhóm C')
)) { $id = $x[0]; $nm = $x[1]; $why = $x[2]; Test $id $nm ([scriptblock]::Create("'SKIP: $why'")) }

} finally {
    if ($null -ne $CfgBak) { [IO.File]::WriteAllBytes($Cfg, $CfgBak) } elseif (Test-Path $Cfg) { Remove-Item $Cfg -Force }
    Remove-Item $Tmp -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ''
$g = $Results | Group-Object KetQua | ForEach-Object { "$($_.Name)=$($_.Count)" }
Write-Host ("Tổng: " + ($g -join '  ')) -ForegroundColor Cyan
$out = Join-Path $PSScriptRoot 'GroupB.result.csv'
$Results | Export-Csv $out -NoTypeInformation -Encoding UTF8
Write-Host "Đã ghi $out"
if (($Results | Where-Object { $_.KetQua -in 'FAIL', 'ERROR' }).Count -gt 0) { exit 1 } else { exit 0 }
