# Nhom Q: so sanh ban ve .dwg (can BricsCAD, chi lam tren ban sao trong test\work, chua co cap cu/moi that)
param([Parameter(Mandatory = $true)][string]$Exe)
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
"---- con BricsCAD: $(@(Get-Process bricscad -ErrorAction SilentlyContinue).Count)"
