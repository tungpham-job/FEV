# Test tu dong nhom P: dong dinh ten Module / Sub o dau moi khung code cua cua so Compare (v1.66.0) - xem docs/spec/compare.md
# Chay:  powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupP.ps1 [-Exe <VbaSync.exe>] [-Shot <thu muc luu anh>]
# Dung CompareForm that qua reflection, hien ngoai man hinh (-20000), goi truc tiep xu ly chuot cua DiffView; khong dong form (khong ghi CompareBounds).
# AN TOAN: khong mo Office, khong doc file that. settings.json duoc sao luu va khoi phuc o cuoi.
param([string]$Exe = '', [string]$Shot = '')
$ErrorActionPreference = 'Stop'
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot '..\..\src\VbaSync\bin\Debug\net48\VbaSync.exe' }
$Exe = (Resolve-Path $Exe).Path
$null = [Reflection.Assembly]::LoadWithPartialName('System.Windows.Forms')
$null = [Reflection.Assembly]::LoadWithPartialName('System.Drawing')
$asm = [Reflection.Assembly]::LoadFrom($Exe)
function Get-T([string]$n) { $asm.GetTypes() | Where-Object { $_.Name -eq $n } | Select-Object -First 1 }
$INST = [Reflection.BindingFlags]'Instance,Public,NonPublic'
function Fld($o, [string]$n) { $o.GetType().GetField($n, $INST).GetValue($o) }
function Priv($o, [string]$n, [object[]]$a = @()) {
    $m = $o.GetType().GetMethods($INST) | Where-Object { $_.Name -eq $n -and $_.GetParameters().Count -eq $a.Count } | Select-Object -First 1
    if (-not $m) { throw "Khong thay $n" }
    $unw = [object[]]@($a | ForEach-Object { if ($_ -is [psobject]) { $_.psobject.BaseObject } else { $_ } })
    $m.Invoke($o, $unw)
}
function Gf($o, [string]$n) { if ($null -eq $o) { return $null }; $o.GetType().GetField($n, $INST).GetValue($o) }

$settings = Join-Path $env:APPDATA 'VbaSync\settings.json'
$saved = if (Test-Path $settings) { [IO.File]::ReadAllBytes($settings) } else { $null }
$fail = 0
function Check([string]$id, [bool]$ok, [string]$info) {
    $s = if ($ok) { 'PASS' } else { 'FAIL'; $script:fail++ }
    "{0} {1} {2}" -f $s, $id, $info
}
function Mouse([string]$btn, [int]$x, [int]$y) { New-Object Windows.Forms.MouseEventArgs([Windows.Forms.MouseButtons]::$btn, 1, $x, $y, 0) }

# --- van ban thu: UserForm "Frm_Test" ---
$longSig = 'Private Sub Alpha(ByVal pFirstArgument As String, ByVal pSecondArgument As Long, ByVal pThirdArgument As Boolean)'
$a = New-Object Collections.Generic.List[string]
foreach ($l in @('VERSION 5.00', 'Attribute VB_Name = "Frm_Test"', 'Option Explicit', 'Private m_Count As Long', '')) { $a.Add($l) }
$a.Add($longSig)
1..45 | ForEach-Object { $a.Add("    x = $_") }
$a.Add('End Sub'); $a.Add('')
$a.Add('Public Function Beta(ByVal n As Long) As Long')
1..35 | ForEach-Object { $a.Add("    y = $_") }
$a.Add('End Function'); $a.Add('')
$textA = ($a -join "`r`n")
$b = New-Object Collections.Generic.List[string]
foreach ($l in @('VERSION 5.00', 'Attribute VB_Name = "Frm_Test"', 'Option Explicit', 'Private m_Count As Long', '')) { $b.Add($l) }
$b.Add($longSig.Replace('Alpha(', 'AlphaX('))
1..5 | ForEach-Object { $b.Add("    added = $_") }
1..45 | ForEach-Object { $b.Add("    x = $_") }
$b.Add('End Sub'); $b.Add('')
$b.Add('Public Function Beta(ByVal n As Long) As Long')
1..35 | ForEach-Object { $b.Add("    y = $_") }
$b.Add('End Function'); $b.Add('')
$b.Add('Public Function Gamma() As Long')
1..70 | ForEach-Object { $b.Add("    g = $_") }
# dong ket thuc khac hang chu de phep so khop dong khong ghep voi End Function cua Beta ben A
$b.Add('End Function '' ket thuc Gamma'); $b.Add('')
$textB = ($b -join "`r`n")

$form = $null
try {
    $ci = Get-T 'CompareItem'
    $it = [Activator]::CreateInstance($ci)
    $it.Name = 'Frm_Test.frm'; $it.TypeName = 'Module'
    $it.Status = [Enum]::Parse((Get-T 'CmpStatus'), 'Different')
    $it.TextA = $textA; $it.TextB = $textB; $it.LinesA = $a.Count; $it.LinesB = $b.Count
    $list = [Activator]::CreateInstance([Collections.Generic.List``1].MakeGenericType($ci)); $list.Add($it)
    $form = [Activator]::CreateInstance((Get-T 'CompareForm'), @($list, $it, 'C:\nonexistent\A.xlsm', 'C:\nonexistent\B.xlsm', $true))
    $form.StartPosition = 'Manual'; $form.Location = New-Object Drawing.Point(-20000, -20000)
    $form.Show(); [Windows.Forms.Application]::DoEvents()
    $view = Fld $form '_view'
    $vbar = Fld $view '_vbar'
    $rows = $view.Rows
    function RowOf([string]$prefix, [int]$side) {
        for ($i = 0; $i -lt $rows.Count; $i++) {
            $t = if ($side -eq 0) { $rows[$i].OldText } else { $rows[$i].NewText }
            if ($t -and $t.StartsWith($prefix)) { return $i }
        }
        return -1
    }
    function Scroll([int]$row) { $vbar.Value = [Math]::Min($row, $vbar.Maximum - $vbar.LargeChange + 1); [Windows.Forms.Application]::DoEvents() }
    function Sticky([int]$side) { Priv $view 'StickyFor' @($side) }

    $declA = RowOf 'Private Sub Alpha(' 0
    $declB = RowOf 'Private Sub AlphaX(' 1
    $x20 = RowOf '    x = 20' 0

    # T-P01 trung/khac ten: giua ham Alpha, moi ben hien ten rieng
    Scroll $x20
    $sa = Sticky 0; $sb = Sticky 1
    Check 'T-P01' ($sa -and $sb -and (Gf $sa 'HasFn') -and (Gf $sb 'HasFn') -and (Gf $sa 'Text') -like 'Frm_Test › Private Sub Alpha(*' -and (Gf $sb 'Text') -like 'Frm_Test › Private Sub AlphaX(*') ("A='$((Gf $sa 'Text').Substring(0,30))...' B='$((Gf $sb 'Text').Substring(0,31))...'")
    Check 'T-P02' ((Gf $sa 'No') -eq 6 -and (Gf $sb 'No') -eq 6) "so dong khai bao that A=$(Gf $sa 'No') B=$(Gf $sb 'No')"

    # T-P03 dong khai bao la dong dau khung: an
    Scroll $declA
    Check 'T-P03' ($null -eq (Sticky 0)) "top=dong khai bao A: sticky A $(if ($null -eq (Sticky 0)) {'an'} else {'hien'})"

    # T-P04 dau file: an
    Scroll 0
    Check 'T-P04' ($null -eq (Sticky 0) -and $null -eq (Sticky 1)) 'o dau file: khong hien'

    # T-P05 vung khai bao dau module: chi ten Module
    $optRow = RowOf 'Private m_Count' 0
    Scroll $optRow
    $sa = Sticky 0
    Check 'T-P05' ($null -eq $sa) 'vung khai bao: khong hien'

    # T-P06 ham chi co o B: A la dong dem, chi ten Module; B co ten ham
    $g10 = RowOf '    g = 10' 1
    Scroll $g10
    $sa = Sticky 0; $sb = Sticky 1
    Check 'T-P06' ($null -eq $sa -and $sb -and (Gf $sb 'Text') -like '*Function Gamma*') ("A=an B='$((Gf $sb 'Text'))'")

    # T-P07 nut Ve dau ham: A cuon ve dong khai bao cua A, B cuon cung
    Scroll $x20
    $sa = Sticky 0
    $startA = Gf $sa 'StartRow'
    $pw = $view.PaneWidth
    $ok = Priv $view 'StickyMouseDown' @((Mouse 'Left' ($pw - 8) 30))
    [Windows.Forms.Application]::DoEvents()
    Check 'T-P07' ($ok -and $view.TopRow -eq $startA -and $startA -eq $declA) ("bam nut: TopRow=$($view.TopRow) (dong khai bao A=$declA)")
    $sbAfter = Sticky 1
    Check 'T-P08' ($view.TopRow -eq $declA -and ($null -eq (Sticky 0))) "sau khi ve: sticky A an, B theo cung (TopRow chung)"

    # T-P09 ben kia: nut o khung B dua dong khai bao cua B len dau
    Scroll $x20
    $bx = 1 + $pw + 6 + $pw - 8
    $null = Priv $view 'StickyMouseDown' @((Mouse 'Left' $bx 30))
    [Windows.Forms.Application]::DoEvents()
    Check 'T-P09' ($view.TopRow -eq $declB) "nut khung B: TopRow=$($view.TopRow) (dong khai bao B=$declB)"

    # T-P10 boi chon keo chuot ra mep: chu tu cuon ngang, chon het noi dung
    Scroll $x20
    $info = Sticky 0
    $full = Gf $info 'Text'
    $left = Priv $view 'StkTextLeft' @(0)
    $null = Priv $view 'StickyMouseDown' @((Mouse 'Left' ($left + 2) 30))
    for ($i = 0; $i -lt 60; $i++) { $null = Priv $view 'StickyMouseMove' @((Mouse 'Left' ($pw + 40) 30)) }
    $null = Priv $view 'StickyMouseUp'
    $sel = $view.GetSelectedText()
    $scr = (Fld $view '_stkScroll')[0]
    Check 'T-P10' ($sel -eq $full.Substring(0) -or ($sel.Length -ge $full.Length - 1 -and $scr -gt 0)) ("chon: $($sel.Length)/$($full.Length) ky tu, cuon ngang=$scr px")
    Check 'T-P11' ($sel -like '*pThirdArgument As Boolean)') "cuoi noi dung duoc chon: '...$($sel.Substring([Math]::Max(0,$sel.Length-24)))'"

    # T-P12 van dang giu chuot: keo nguoc ve ben trai thi chu cuon lai ve dau
    $null = Priv $view 'StickyMouseDown' @((Mouse 'Left' ($left + 2) 30))
    for ($i = 0; $i -lt 60; $i++) { $null = Priv $view 'StickyMouseMove' @((Mouse 'Left' ($pw + 40) 30)) }
    $scrMid = (Fld $view '_stkScroll')[0]
    for ($i = 0; $i -lt 80; $i++) { $null = Priv $view 'StickyMouseMove' @((Mouse 'Left' 5 30)) }
    $scr2 = (Fld $view '_stkScroll')[0]
    $null = Priv $view 'StickyMouseUp'
    Check 'T-P12' ($scrMid -gt 0 -and $scr2 -eq 0) "keo phai cuon $scrMid px, keo lai trai ve $scr2 px"

    # T-P13 nhap dup chon ca tu (chu da cuon ve 0)
    $nameX = $left + (Priv $view 'TextW' @('Frm_Test › Private Sub Al'))
    $null = Priv $view 'StickyMouseDown' @((Mouse 'Left' $nameX 30)); $null = Priv $view 'StickyMouseUp'
    $null = Priv $view 'StickyDoubleClick' @((Mouse 'Left' $nameX 30))
    $w = $view.GetSelectedText()
    Check 'T-P13' ($w -eq 'Alpha') "nhap dup ten ham: '$w'"
    # chup anh minh hoa (tuy chon)
    if ($Shot) {
        New-Item -ItemType Directory -Force $Shot | Out-Null
        Scroll $x20
        $bm = New-Object Drawing.Bitmap $view.Width, $view.Height
        $view.DrawToBitmap($bm, (New-Object Drawing.Rectangle 0, 0, $view.Width, $view.Height))
        $bm.Save((Join-Path $Shot 'sticky_wide.png')); $bm.Dispose()
        Scroll $g10
        $bm = New-Object Drawing.Bitmap $view.Width, $view.Height
        $view.DrawToBitmap($bm, (New-Object Drawing.Rectangle 0, 0, $view.Width, $view.Height))
        $bm.Save((Join-Path $Shot 'sticky_onlyB.png')); $bm.Dispose()
    }

    # T-P15 dong dau khung (bi dong dinh che) la End Sub: phan thay duoc da het ham thi an
    $endA = RowOf 'End Sub' 0
    Scroll $endA
    Check 'T-P15' ($null -eq (Sticky 0)) 'top=End Sub: dong thay duoc dau tien nam ngoai ham -> an'
    Scroll ($endA - 1)
    Check 'T-P16' ($null -ne (Sticky 0)) 'top=dong truoc End Sub: con thay End Sub -> hien'

    Scroll ($endA + 1)
    Check 'T-P17' ($null -eq (Sticky 0)) 'top=dong trong sau End Sub: an'
    Scroll (RowOf '    x = 1' 0)
    Check 'T-P18' ($null -ne (Sticky 0)) 'top=dong dau than ham: hien'

    # T-P19 ten muc co ky tu khong hop le cho duong dan (vi du <>): khong nem loi, tat dong dinh
    $okName = $true; try { $null = Priv $form 'ApplyScopeOwner' @('[Sheet] Test<NG> · Gia tri','Module','') } catch { $okName = $false }
    Check 'T-P19' ($okName) 'ApplyScopeOwner ten co < >: khong loi'

    # T-P20..22 theo ngon ngu dang chon: .txt chon VBA -> ten file bo duoi, khong nhan; ngon ngu khac -> tat; muc du lieu -> tat
    $lang = Get-T 'CodeLang'
    Scroll $x20
    $null = Priv $form 'ApplyScopeOwner' @('Frm_Test.txt', 'Module', '')
    $view.SetLanguage([Enum]::Parse($lang, 'Vba'))
    $st = Sticky 0
    Check 'T-P20' ($st -and (Gf $st 'Text') -like 'Frm_Test › Private Sub Alpha(*' -and (Fld $view '_scopeKind') -eq '') ("txt + VBA: '$((Gf $st 'Text').Substring(0,28))' kind='$(Fld $view '_scopeKind')'")
    $view.SetLanguage([Enum]::Parse($lang, 'Python'))
    Check 'T-P21' ($null -eq (Sticky 0)) 'txt + Python: tat'
    $view.SetLanguage([Enum]::Parse($lang, 'Vba'))
    $null = Priv $form 'ApplyScopeOwner' @('[Sheet] X · Gia tri', (Get-T 'XlsxReader').GetField('CellsType').GetValue($null), '')
    $dataOff = $null -eq (Sticky 0)
    $null = Priv $form 'ApplyScopeOwner' @('Frm_Test.frm', 'Module', '')
    Check 'T-P22' ($dataOff) 'muc du lieu + VBA: tat'
    # T-P23 so hai file text khac ten ("A.txt ⇄ B - copy.txt"): moi khung dung ten file cua minh (bo duoi), khong lay ten gop
    $null = Priv $form 'ApplyScopeOwner' @(('Init.txt' + ' ' + [char]0x21C4 + ' ' + 'Init - Copy.txt'), 'Module', '')
    Scroll $x20
    $ta = Sticky 0; $tb = Sticky 1
    Check 'T-P23' ($ta -and $tb -and (Gf $ta 'Text') -like 'Init › Private Sub Alpha(*' -and (Gf $tb 'Text') -like 'Init - Copy › Private Sub AlphaX(*') ("A='$((Gf $ta 'Text').Substring(0,12))' B='$((Gf $tb 'Text').Substring(0,19))'")
    $null = Priv $form 'ApplyScopeOwner' @('Frm_Test.frm', 'Module', '')
    # T-P14 file khong phai code VBA: tat dong dinh
    $view.SetScopeOwner('', '')
    Scroll $x20
    Check 'T-P14' ($null -eq (Sticky 0)) 'SetScopeOwner rong: khong hien'
}
finally {
    if ($form) { $form.Dispose() }
    if ($null -ne $saved) { [IO.File]::WriteAllBytes($settings, $saved) }
}
if ($fail -eq 0) { 'TONG: tat ca PASS' } else { "TONG: $fail FAIL"; exit 1 }
