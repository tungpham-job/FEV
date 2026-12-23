# Nhom Q: so sanh ban ve .dwg (can BricsCAD, chi lam tren ban sao trong test\work, chua co cap cu/moi that)
param([Parameter(Mandatory = $true)][string]$Exe, [string]$Shot)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$work = Join-Path $root 'test\work\dwg'
$samples = Join-Path $root 'test\samples\dwg'
if (Get-Process bricscad -ErrorAction SilentlyContinue) { throw 'BricsCAD dang chay, dong truoc khi test' }
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force "$work\A", "$work\B", "$work\gen" | Out-Null

# A: ban goc; B: 013-D001 sua tren ban cu, 013-E001 "ve lai" (handle moi, doi 100 don vi), 000-P004 giu nguyen
foreach ($n in '013-D001', '013-E001', '000-P004') { Copy-Item "$samples\$n.dwg" "$work\A\$n.dwg" }
Copy-Item "$samples\000-P004.dwg" "$work\B\000-P004.dwg"
Copy-Item "$samples\000-C001.dwg" "$work\B\000-C001.dwg"
Copy-Item "$samples\012-M001.dwg" "$work\A\012-M001.dwg"
Copy-Item "$samples\013-D001.dwg" "$work\gen\d.dwg"
Copy-Item "$samples\013-E001.dwg" "$work\gen\e.dwg"

$app = New-Object -ComObject BricscadApp.AcadApplication
try {
    $doc = $app.Documents.Open("$work\gen\d.dwg")
    $ms = $doc.ModelSpace
    $inserts = @(); for ($i = 0; $i -lt $ms.Count; $i++) { $e = $ms.Item($i); if ($e.ObjectName -eq 'AcDbBlockReference' -and $e.HasAttributes) { $inserts += $e } }
    $p = $inserts[0].InsertionPoint
    $inserts[0].Move([double[]]@($p[0], $p[1], 0), [double[]]@(($p[0] + 25), $p[1], 0))
    $att = @($inserts[1].GetAttributes())[0]; $att.TextString = 'SUA-TEST'
    $inserts[2].Delete()
    $null = $ms.AddText('THEM-TEST', [double[]]@(10, 10, 0), 3.0)
    $doc.SaveAs("$work\B\013-D001.dwg")
    $doc.Close($false)

    $doc = $app.Documents.Open("$work\gen\e.dwg")
    $ms = $doc.ModelSpace
    $old = @(); for ($i = 0; $i -lt $ms.Count; $i++) { $old += $ms.Item($i) }
    foreach ($e in $old) {
        $c = $e.Copy()
        $c.Move([double[]]@(0, 0, 0), [double[]]@(100, 50, 0))
        $e.Delete()
    }
    $doc.SaveAs("$work\B\013-E001.dwg")
    $doc.Close($false)
}
finally {
    $app.Quit()
    [void][Runtime.InteropServices.Marshal]::ReleaseComObject($app)
}
Start-Sleep -Seconds 3

$asm = [Reflection.Assembly]::LoadFrom($Exe)
$svc = $asm.GetType('VbaSync.Core.CompareService')
$run = $svc.GetMethod('Run')
$sw = [Diagnostics.Stopwatch]::StartNew()
$items = $run.Invoke($null, @("$work\A", "$work\B", $null, $null, $null, $null))
"thoi gian: {0:n1}s" -f $sw.Elapsed.TotalSeconds
foreach ($it in $items) { "{0} | {1} | A={2} B={3} | {4}" -f $it.Name, $it.Status, $it.LinesA, $it.LinesB, $it.Note }
foreach ($it in $items | Where-Object { $_.Name -like '013-*' }) {
    "---- $($it.Name)"
    $a = $it.TextA -split "`r`n" | Where-Object { $_ }
    $b = $it.TextB -split "`r`n" | Where-Object { $_ }
    Compare-Object $a $b -CaseSensitive | Select-Object -First 12 | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" }
}
"---- file don"
$one = $run.Invoke($null, @("$work\A\013-D001.dwg", "$work\B\013-D001.dwg", $null, $null, $null, $null))
"{0} | {1}" -f $one[0].Name, $one[0].Status
if ($Shot) {
    # Preview co hinh: ve ra anh ngoai man hinh, ba kieu xem va hop thoai tuy chon
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    [Windows.Forms.Application]::EnableVisualStyles()
    $any = [Reflection.BindingFlags]'Public,NonPublic,Static,Instance'
    $itemType = $asm.GetType('VbaSync.Core.CompareItem')
    $list = [Activator]::CreateInstance([Collections.Generic.List[object]].GetGenericTypeDefinition().MakeGenericType($itemType))
    $start = $null
    foreach ($it in $items) { if ($it.Status.ToString() -ne 'Same') { $list.Add($it); if ($it.Name -eq '013-D001.dwg') { $start = $it } } }
    function Save-Shot($form, $file) {
        for ($i = 0; $i -lt 10; $i++) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 60 }
        $bmp = New-Object Drawing.Bitmap($form.Width, $form.Height)
        $form.DrawToBitmap($bmp, (New-Object Drawing.Rectangle(0, 0, $form.Width, $form.Height)))
        $bmp.Save((Join-Path $Shot $file)); $bmp.Dispose()
    }
    $type = $asm.GetType('VbaSync.Forms.DwgPreviewForm')
    $f = ($type.GetConstructors($any) | Where-Object { -not $_.IsStatic }).Invoke(@($list, $start, "$work\A", "$work\B"))
    $f.StartPosition = 'Manual'; $f.Location = New-Object Drawing.Point(-3000, -3000)
    $f.Show()
    Save-Shot $f 'pv_split.png'
    $mode = $type.GetField('_mode', $any).GetValue($f)
    foreach ($m in 1, 2) {
        $mode.SelectedIndex = $m
        $type.GetMethod('Render', $any).Invoke($f, $null)
        Save-Shot $f "pv_mode$m.png"
    }
    $mode.SelectedIndex = 0
    $type.GetMethod('SelectBlock', $any).Invoke($f, @(2))
    Save-Shot $f 'pv_block3.png'
    $type.GetMethod('GoItem', $any).Invoke($f, @(-2))
    Save-Shot $f 'pv_onlyB.png'
    $f.Close()
    $opt = $asm.GetType('VbaSync.Core.DwgOptions')
    $d = $asm.GetType('VbaSync.Forms.DwgOptionsDialog').GetConstructors($any)[0].Invoke(@([Activator]::CreateInstance($opt)))
    $d.StartPosition = 'Manual'; $d.Location = New-Object Drawing.Point(-3000, -3000)
    $d.Show(); Save-Shot $d 'opt.png'; $d.Close()
    "shots ok"
}
"---- con BricsCAD: $(@(Get-Process bricscad -ErrorAction SilentlyContinue).Count)"
