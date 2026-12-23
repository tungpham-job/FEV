# Nhom Q (Preview co hinh): DXF tu tao (khong can CAD), doc, so, ve cua so Preview va hop thoai tuy chon ra anh
param([Parameter(Mandatory = $true)][string]$Exe, [Parameter(Mandatory = $true)][string]$Shot)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$work = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'test\work\pv'
New-Item -ItemType Directory -Force $work | Out-Null

function Get-Pairs { param([object[]]$v) for ($i = 0; $i -lt $v.Count; $i += 2) { $v[$i]; $v[$i + 1] } }
function New-Ent($type, $handle, [object[]]$codes) { @(0, $type, 5, $handle, 8, '0') + $codes }
function Save-Dxf($path, $entities) {
    $blocks = @(0, 'SECTION', 2, 'BLOCKS', 0, 'BLOCK', 2, 'DEV', 10, 0, 20, 0,
        0, 'LWPOLYLINE', 8, '0', 70, 1, 10, -40, 20, -25, 10, 40, 20, -25, 10, 40, 20, 25, 10, -40, 20, 25,
        0, 'CIRCLE', 8, '0', 10, 0, 20, 0, 40, 12, 0, 'ENDBLK', 0, 'ENDSEC')
    $all = $blocks + @(0, 'SECTION', 2, 'ENTITIES') + $entities + @(0, 'ENDSEC', 0, 'EOF')
    [IO.File]::WriteAllLines($path, [string[]]($all | ForEach-Object { "$_" }), (New-Object Text.UTF8Encoding($false)))
}
function New-Dev($handle, $x, $y, $parts, $dev, $type) {
    (New-Ent 'INSERT' $handle @(2, 'DEV', 10, $x, 20, $y)) +
    @(0, 'ATTRIB', 8, '0', 10, ($x - 30), 20, ($y - 50), 40, 14, 1, $parts, 2, 'PARTS') +
    @(0, 'ATTRIB', 8, '0', 10, ($x - 30), 20, ($y - 70), 40, 14, 1, $dev, 2, 'DEVICE') +
    @(0, 'ATTRIB', 8, '0', 10, ($x - 30), 20, ($y - 90), 40, 14, 1, $type, 2, 'TYPE') + @(0, 'SEQEND')
}
$frame = (New-Ent 'LWPOLYLINE' '10' @(70, 1, 10, 0, 20, 0, 10, 1000, 20, 0, 10, 1000, 20, 700, 10, 0, 20, 700)) +
         (New-Ent 'LINE' '11' @(10, 0, 20, 100, 11, 1000, 21, 100)) +
         (New-Ent 'LWPOLYLINE' '12' @(70, 0, 10, 700, 20, 200, 42, 1, 10, 900, 20, 200)) +
         (New-Ent 'TEXT' '13' @(10, 40, 20, 40, 40, 30, 1, '制御盤 外形図'))
$a = $frame + (New-Dev 'A1' 150 500 'ELCB' '101' 'ZE50') + (New-Dev 'A2' 350 500 'CP' '101' 'CPS-5') + (New-Dev 'A3' 550 500 'CP' '102' 'CPS-5') + (New-Ent 'CIRCLE' 'A4' @(10, 800, 20, 450, 40, 30))
$b = $frame + (New-Dev 'A1' 150 500 'ELCB' '101' 'ZE100') + (New-Dev 'A2' 350 380 'CP' '101' 'CPS-5') + (New-Ent 'CIRCLE' 'A4' @(10, 800, 20, 450, 40, 30)) + (New-Dev 'B9' 750 300 'PBS' '201' 'AR22')
Save-Dxf "$work\a.dxf" $a
Save-Dxf "$work\b.dxf" $b

$asm = [Reflection.Assembly]::LoadFrom($Exe)
$any = [Reflection.BindingFlags]'Public,NonPublic,Static,Instance'
$read = $asm.GetType('VbaSync.Core.DxfReader').GetMethod('Read', $any)
$ea = $read.Invoke($null, @("$work\a.dxf"))
$eb = $read.Invoke($null, @("$work\b.dxf"))
$opt = [Activator]::CreateInstance($asm.GetType('VbaSync.Core.DwgOptions'))
$cmpType = $asm.GetType('VbaSync.Core.DwgCompare')
$cmp = $cmpType.GetConstructors($any)[0].Invoke(@($opt))
$item = $cmpType.GetMethod('BuildItem', $any).Invoke($cmp, @('mau.dwg', $ea, $eb))
"{0} | A={1} B={2} | {3}" -f $item.Status, $item.LinesA, $item.LinesB, $item.Note
$data = $item.GetType().GetProperty('Drawing', $any).GetValue($item)
foreach ($d in $data.GetType().GetField('Diffs', $any).GetValue($data)) {
    $t = $d.GetType()
    ($('Kind', 'Subject', 'Part', 'OldText', 'NewText' | ForEach-Object { $t.GetField($_, $any).GetValue($d) })) -join ' | '
}

# "Ve lai": handle moi, doi ca ban ve (100, 50) phai ra Giong
function Move-Dxf($list) {
    $out = @(); $h = 0
    for ($i = 0; $i -lt $list.Count; $i += 2) {
        $c = [int]$list[$i]; $v = $list[$i + 1]
        if ($c -eq 5) { $h++; $v = "F$h" } elseif ($c -eq 10 -or $c -eq 11) { $v = [double]$v + 100 } elseif ($c -eq 20 -or $c -eq 21) { $v = [double]$v + 50 }
        $out += $c; $out += $v
    }
    $out
}
Save-Dxf "$work\c.dxf" (Move-Dxf $a)
$ec = $read.Invoke($null, @("$work\c.dxf"))
$cmp2 = $cmpType.GetConstructors($any)[0].Invoke(@($opt))
$same = $cmpType.GetMethod('BuildItem', $any).Invoke($cmp2, @('ve-lai.dwg', $ea, $ec))
"ve lai: {0} {1}" -f $same.Status, $same.Note

# Cac muc moi (v1.70.0): moi ca so hai DXF nho voi tuy chon mac dinh va tuy chon bat
function Test-Case($name, $x, $y, [hashtable]$set) {
    Save-Dxf "$work\x.dxf" $x; Save-Dxf "$work\y.dxf" $y
    $res = foreach ($on in $false, $true) {
        $o = [Activator]::CreateInstance($asm.GetType('VbaSync.Core.DwgOptions'))
        if ($on) { foreach ($k in $set.Keys) { $o.GetType().GetProperty($k).SetValue($o, $set[$k], $null) } }
        $c = $cmpType.GetConstructors($any)[0].Invoke(@($o))
        $it = $cmpType.GetMethod('BuildItem', $any).Invoke($c, @('t.dwg', $read.Invoke($null, @("$work\x.dxf")), $read.Invoke($null, @("$work\y.dxf"))))
        $dt = $it.GetType().GetProperty('Drawing', $any).GetValue($it)
        $list2 = @($dt.GetType().GetField('Diffs', $any).GetValue($dt))
        "$($it.Status) [" + (($list2 | ForEach-Object { "$($_.GetType().GetField('Kind', $any).GetValue($_)):$($_.GetType().GetField('Part', $any).GetValue($_))" }) -join '; ') + "]"
    }
    "{0}: mac dinh = {1} | bat = {2}" -f $name, $res[0], $res[1]
}
$line = New-Ent 'LINE' '20' @(10, 0, 20, 0, 11, 50, 21, 0)
Test-Case 'mau sac' $line (New-Ent 'LINE' '20' @(62, 1, 10, 0, 20, 0, 11, 50, 21, 0)) @{ Format = $true }
Test-Case 'polyline nguoc chieu' (New-Ent 'LWPOLYLINE' '21' @(70, 0, 10, 0, 20, 0, 42, 0.5, 10, 50, 20, 0, 10, 80, 20, 40)) (New-Ent 'LWPOLYLINE' '21' @(70, 0, 10, 80, 20, 40, 10, 50, 20, 0, 42, -0.5, 10, 0, 20, 0)) @{}
Test-Case 'polyline kin khac diem dau' (New-Ent 'LWPOLYLINE' '22' @(70, 1, 10, 0, 20, 0, 10, 50, 20, 0, 10, 50, 20, 30, 10, 0, 20, 30)) (New-Ent 'LWPOLYLINE' '22' @(70, 1, 10, 50, 20, 30, 10, 50, 20, 0, 10, 0, 20, 0, 10, 0, 20, 30)) @{}
Test-Case 'trung khit' $line ($line + (New-Ent 'LINE' '23' @(10, 0, 20, 0, 11, 50, 21, 0))) @{ SkipDuplicates = $true }
Test-Case 'thuoc tinh DATE' ((New-Ent 'INSERT' '24' @(2, 'DEV', 10, 0, 20, 0)) + @(0, 'ATTRIB', 8, '0', 10, 0, 20, 0, 40, 5, 1, '2025', 2, 'DATE', 0, 'SEQEND')) ((New-Ent 'INSERT' '24' @(2, 'DEV', 10, 0, 20, 0)) + @(0, 'ATTRIB', 8, '0', 10, 0, 20, 0, 40, 5, 1, '2026', 2, 'DATE', 0, 'SEQEND')) @{ SkipAttrs = $true }
Test-Case 'khoang trang (bat = khong bo qua)' (New-Ent 'TEXT' '25' @(10, 0, 20, 0, 40, 10, 1, 'ABC')) (New-Ent 'TEXT' '25' @(10, 0, 20, 0, 40, 10, 1, 'ABC  ')) @{ TrimText = $false }
Test-Case 'TEXT va MTEXT' (New-Ent 'TEXT' '26' @(10, 0, 20, 0, 40, 10, 1, 'ABC')) (New-Ent 'MTEXT' '27' @(10, 0, 20, 10, 40, 10, 71, 1, 1, 'ABC')) @{ TextMText = $true }

$itemType = $asm.GetType('VbaSync.Core.CompareItem')
$list = [Activator]::CreateInstance([Collections.Generic.List[object]].GetGenericTypeDefinition().MakeGenericType($itemType))
$list.Add($item)
function Save-Shot($form, $file) {
    for ($i = 0; $i -lt 10; $i++) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 60 }
    $bmp = New-Object Drawing.Bitmap($form.Width, $form.Height)
    $form.DrawToBitmap($bmp, (New-Object Drawing.Rectangle(0, 0, $form.Width, $form.Height)))
    $bmp.Save((Join-Path $Shot $file)); $bmp.Dispose()
}
# Cua so Compare (v1.71.0): dong ghep dung cap ban ve, chu thich dem khop, nut Preview mo dung cho khac
$ct = $asm.GetType('VbaSync.Forms.CompareForm')
$ctor = $ct.GetConstructors($any) | Where-Object { -not $_.IsStatic -and $_.GetParameters()[2].ParameterType -eq [string] -and $_.GetParameters()[1].ParameterType -eq $itemType }
$c = $ctor.Invoke(@($list, $item, 'C:\x\A\mau.dwg', 'C:\x\B\mau.dwg', $false))
$c.StartPosition = 'Manual'; $c.Location = New-Object Drawing.Point(-3000, -3000)
$c.Show(); Save-Shot $c 'compare.png'
"compare: " + (('_legMod', '_legAdd', '_legDel', '_legMov' | ForEach-Object { $x = $ct.GetField($_, $any).GetValue($c); $x.GetType().GetProperty('Count', $any).GetValue($x, $null) }) -join ' / ') + " (sua / them / xoa / di chuyen) · nut Preview bat: $($ct.GetField('_btnPreview', $any).GetValue($c).Enabled)"
$view = $ct.GetField('_view', $any).GetValue($c)
$rows = @($view.GetType().GetProperty('Rows', $any).GetValue($view, $null))
for ($i = 0; $i -lt $rows.Count; $i++) {
    if ($rows[$i].Kind.ToString() -eq 'Same') { continue }
    $ct.GetMethod('ShowPreview', $any).Invoke($c, @($i))
    for ($k = 0; $k -lt 5; $k++) { [Windows.Forms.Application]::DoEvents() }
    $pv = @([Windows.Forms.Application]::OpenForms | Where-Object { $_.GetType().Name -eq 'DwgPreviewForm' })[0]
    "hang $($i + 1) $($rows[$i].Kind) -> $($pv.Text), dang chon khoi $($pv.GetType().GetField('_cur', $any).GetValue($pv) + 1)"
    if ($i -eq 0) { Save-Shot $pv 'pv_from_compare.png' }
    $pv.Close()
}
$html = $asm.GetType('VbaSync.Forms.ReportFactory').GetMethod('ForCompare', $any).Invoke($null, @($list, 'C:\x\A\mau.dwg', 'C:\x\B\mau.dwg'))
"bao cao HTML: $($html.Length) ky tu, so o di chuyen (mong doi 2): $([regex]::Matches($html, 'class="n mov"').Count)"
$c.Close()

# v1.73.0: mo thang Preview (khong hien cua so Compare)
$c2 = $ctor.Invoke(@($list, $item, 'C:\x\A\mau.dwg', 'C:\x\B\mau.dwg', $false))
$direct = $ct.GetMethod('BuildDirectPreview', $any).Invoke($c2, $null)
"mo thang Preview: $($direct.GetType().Name), dang hien: $($direct.Visible), cua so Compare hien: $($c2.Visible)"
$direct.Dispose(); $c2.Dispose()

$type = $asm.GetType('VbaSync.Forms.DwgPreviewForm')
$f = ($type.GetConstructors($any) | Where-Object { -not $_.IsStatic }).Invoke(@($item, 'C:\x\A\mau.dwg', 'C:\x\B\mau.dwg', 0))
$f.StartPosition = 'Manual'; $f.Location = New-Object Drawing.Point(-3000, -3000)
$f.Show()
Save-Shot $f 'pv_split.png'
$mode = $type.GetField('_mode', $any).GetValue($f)
foreach ($m in 1, 2) {
    $mode.SelectedIndex = $m
    $type.GetMethod('Render', $any).Invoke($f, $null)
    Save-Shot $f "pv_mode$m.png"
}
$f.Close()
$d = $asm.GetType('VbaSync.Forms.DwgOptionsDialog').GetConstructors($any)[0].Invoke(@($opt))
$d.StartPosition = 'Manual'; $d.Location = New-Object Drawing.Point(-3000, -3000)
$d.Show(); Save-Shot $d 'opt.png'; $d.Close()
Remove-Item $work -Recurse -Force
"shots ok"
