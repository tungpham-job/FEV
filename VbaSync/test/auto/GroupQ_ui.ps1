# Nhom Q (giao dien): dung dong ket qua ban ve gia (khong can CAD), ve cua so so sanh ra anh va tao bao cao HTML
param([Parameter(Mandatory = $true)][string]$Exe, [Parameter(Mandatory = $true)][string]$Out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()
$asm = [Reflection.Assembly]::LoadFrom($Exe)
$any = [Reflection.BindingFlags]'Public,NonPublic,Static,Instance'
$itemType = $asm.GetType('VbaSync.Core.CompareItem')
$item = [Activator]::CreateInstance($itemType)
function Set-Member($name, $value) {
    $m = $itemType.GetMember($name, $any)[0]
    if ($m -is [Reflection.FieldInfo]) { $m.SetValue($item, $value) } else { $m.SetValue($item, $value, $null) }
}
Set-Member 'Name' '013-D001.dwg'
Set-Member 'TypeName' 'Bản vẽ CAD'
Set-Member 'TextA' "[Block] X · lớp 0 | PARTS=ELCB`r`n[Chữ] · lớp 0 | Chữ=CU`r`n"
Set-Member 'TextB' "[Block] X · lớp 0 | PARTS=ELCB-2`r`n[Chữ] · lớp 0 | Chữ=CU`r`n"
Set-Member 'LinesA' 2
Set-Member 'LinesB' 2
Set-Member 'Note' 'Sửa 1, thêm 0, xóa 0 · ghép theo: 2 handle'
$list = [Activator]::CreateInstance([Collections.Generic.List[object]].GetGenericTypeDefinition().MakeGenericType($itemType))
$list.Add($item)
$form = $asm.GetType('VbaSync.Forms.CompareForm').GetConstructors() | Where-Object { $_.GetParameters().Count -eq 5 -and $_.GetParameters()[2].Name -eq 'fileA' }
$f = $form.Invoke(@($list, $item, 'C:\x\A\013-D001.dwg', 'C:\x\B\013-D001.dwg', $false))
$f.StartPosition = 'Manual'; $f.Location = New-Object Drawing.Point(-3000, -3000); $f.ShowInTaskbar = $false
$f.Show()
for ($i = 0; $i -lt 20; $i++) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 100 }
$bmp = New-Object Drawing.Bitmap($f.Width, $f.Height)
$f.DrawToBitmap($bmp, (New-Object Drawing.Rectangle(0, 0, $f.Width, $f.Height)))
$bmp.Save($Out)
$f.Close()
$rf = $asm.GetTypes() | Where-Object { $_.Name -eq 'ReportFactory' }
$m = $rf.GetMethod('ForCompare', $any)
$a = New-Object object[] ($m.GetParameters().Count)
$a[0] = $list; $a[1] = 'C:\x\A\013-D001.dwg'; $a[2] = 'C:\x\B\013-D001.dwg'
$html = $m.Invoke($null, $a)
"html length: $($html.Length); co PARTS=ELCB-2: $($html -match 'ELCB-2')"
