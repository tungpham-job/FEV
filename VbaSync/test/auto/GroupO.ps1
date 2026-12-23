# Test tu dong nhom O: o chon vung tim (Moi / Cu / Ca hai) cua thanh Find trong cua so Compare (v1.65.0) - xem docs/spec/compare.md
# Chay:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupO.ps1 [-Exe <VbaSync.exe>]
# Dung CompareForm that qua reflection, hien ngoai man hinh (toa do -20000), khong dong form (de khong ghi CompareBounds).
# AN TOAN: khong mo Office, khong doc file that. settings.json duoc sao luu va khoi phuc o cuoi.
param([string]$Exe = '')
$ErrorActionPreference = 'Stop'
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot '..\..\src\VbaSync\bin\Debug\net48\VbaSync.exe' }
$Exe = (Resolve-Path $Exe).Path
$null = [Reflection.Assembly]::LoadWithPartialName('System.Windows.Forms')
$asm = [Reflection.Assembly]::LoadFrom($Exe)
function Get-T([string]$n) { $asm.GetTypes() | Where-Object { $_.Name -eq $n } | Select-Object -First 1 }
$INST = [Reflection.BindingFlags]'Instance,Public,NonPublic'
function Fld($o, [string]$n) { $o.GetType().GetField($n, $INST).GetValue($o) }

$settings = Join-Path $env:APPDATA 'VbaSync\settings.json'
$saved = if (Test-Path $settings) { [IO.File]::ReadAllBytes($settings) } else { $null }
$res = @(); $fail = 0
function Check([string]$id, [bool]$ok, [string]$info) {
    $s = if ($ok) { 'PASS' } else { 'FAIL'; $script:fail++ }
    "{0} {1} {2}" -f $s, $id, $info
}
$form = $null
try {
    $ci = Get-T 'CompareItem'
    $it = [Activator]::CreateInstance($ci)
    $it.Name = 'M_Test.bas'; $it.TypeName = 'Module'
    $it.Status = [Enum]::Parse((Get-T 'CmpStatus'), 'Different')
    $it.TextA = "Sub A()`r`n    x = PendingPath()`r`n    y = 1`r`nEnd Sub"
    $it.TextB = "Sub A()`r`n    x = PendingPath()`r`n    z = PendingPath()`r`nEnd Sub"
    $it.LinesA = 4; $it.LinesB = 4
    $lt = [Collections.Generic.List[object]]; $listT = [Collections.Generic.List``1].MakeGenericType($ci)
    $list = [Activator]::CreateInstance($listT); $list.Add($it)
    $form = [Activator]::CreateInstance((Get-T 'CompareForm'), @($list, $it, 'C:\nonexistent\A.xlsm', 'C:\nonexistent\B.xlsm', $true))
    $form.StartPosition = 'Manual'; $form.Location = New-Object Drawing.Point(-20000, -20000)
    $form.Show(); [Windows.Forms.Application]::DoEvents()
    $form.GetType().GetMethod('ShowFind', $INST).Invoke($form, @()) | Out-Null
    $cmb = Fld $form '_cmbSide'; $find = Fld $form '_cmbFind'; $view = Fld $form '_view'

    $items = @($cmb.Items | ForEach-Object { "$_" })
    Check 'T-O01' ($items.Count -eq 3 -and $items[0] -eq 'Mới' -and $items[1] -eq 'Cũ' -and $items[2] -eq 'Cả hai') ("muc: " + ($items -join ' | '))
    Check 'T-O02' ($cmb.SelectedIndex -eq 0) "mac dinh index=$($cmb.SelectedIndex) ($($cmb.Text))"

    $find.Text = 'PendingPath'; [Windows.Forms.Application]::DoEvents()
    $hitNew = $view.HitCount
    Check 'T-O03' ($hitNew -eq 2) "Moi: $hitNew ket qua (mong 2, chi ben B)"

    $cmb.SelectedIndex = 1; [Windows.Forms.Application]::DoEvents()
    $hitOld = $view.HitCount
    Check 'T-O04' ($hitOld -eq 1) "Cu: $hitOld ket qua (mong 1, chi ben A)"

    $cmb.SelectedIndex = 2; [Windows.Forms.Application]::DoEvents()
    $hitBoth = $view.HitCount
    $sides = New-Object Collections.Generic.List[int]
    $cb = [Action[int,int,bool]]{ param($row, $side, $cur) $sides.Add($side) }
    $view.ForEachHit($cb)
    Check 'T-O05' ($hitBoth -eq 3 -and ($sides | Where-Object { $_ -eq 0 }).Count -eq 1 -and ($sides | Where-Object { $_ -eq 1 }).Count -eq 2) "Ca hai: $hitBoth ket qua, ben Cu=$(($sides | Where-Object { $_ -eq 0 }).Count) ben Moi=$(($sides | Where-Object { $_ -eq 1 }).Count)"

    $cmb.SelectedIndex = 0; [Windows.Forms.Application]::DoEvents()
    Check 'T-O06' ($view.HitCount -eq 2) "quay lai Moi: $($view.HitCount) ket qua"

    # T-O07 trang thai mac dinh cua may moi (AppSettings moi) == sau Khoi phuc mac dinh (ResetAll): Light + ja, cac gia tri so bang nhau
    $AS = $asm.GetTypes() | Where-Object { $_.Name -eq 'AppSettings' } | Select-Object -First 1
    $fresh = [Activator]::CreateInstance($AS)
    $dirty = [Activator]::CreateInstance($AS)
    $dirty.Theme = 'Dark'; $dirty.Language = 'vi'; $dirty.BackupKeep = 33; $dirty.FontSize = 14.0; $dirty.MainBounds = '1,2,3,4'
    $dirty.ResetAll()
    $diff = @()
    foreach ($pn in 'Theme', 'Language', 'BackupKeep', 'RecentKeep', 'LogKeepDays', 'ContextLines', 'FontName', 'FontSize', 'MainBounds', 'CompareBounds', 'PreviewBounds') {
        if ("$($fresh.$pn)" -ne "$($dirty.$pn)") { $diff += "$pn(moi=$($fresh.$pn), reset=$($dirty.$pn))" }
    }
    Check 'T-O07' ($diff.Count -eq 0 -and $fresh.Language -eq 'ja' -and $fresh.Theme -eq 'Light') ("moi: $($fresh.Theme)/$($fresh.Language); khac nhau: $($diff -join ', ')")
}
finally {
    if ($form) { $form.Dispose() }
    if ($null -ne $saved) { [IO.File]::WriteAllBytes($settings, $saved) }
}
if ($fail -eq 0) { 'TONG: tat ca PASS' } else { "TONG: $fail FAIL"; exit 1 }
