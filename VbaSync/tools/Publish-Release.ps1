# Build + phát hành VbaSync lên GitHub Releases (một nút).
# Chạy bằng publish_release.bat. Tham số -Headless/-NoBuild chỉ để kiểm thử (đọc token từ biến VBASYNC_RELEASE_TOKEN).
param([switch]$Headless, [switch]$NoBuild)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$Repo = 'tungpham-job/FEV'
$TagPrefix = 'vbasync-v'
$Branch = 'main'
$Root = Split-Path $PSScriptRoot -Parent
$ReleaseDir = Join-Path $Root 'release'
$TokenFile = Join-Path $env:APPDATA 'VbaSyncRelease\token.dat'

# Chỉ để kiểm thử: VBASYNC_RELEASE_API chỉ nhận http://127.0.0.1...
function Get-ApiBase {
    $o = $env:VBASYNC_RELEASE_API
    if ($o -and $o.StartsWith('http://127.0.0.1')) { return $o.TrimEnd('/') }
    return 'https://api.github.com'
}

function Get-Version {
    $m = [regex]::Match([IO.File]::ReadAllText((Join-Path $Root 'src\VbaSync\VbaSync.vbproj')), '<Version>(\d+\.\d+\.\d+)</Version>')
    if (-not $m.Success) { throw 'Không đọc được <Version> trong VbaSync.vbproj' }
    return $m.Groups[1].Value
}

# Ghi chú lấy từ dòng "- vX.Y.Z ..." trong docs/spec/CHANGELOG.md (bỏ phần "vX.Y.Z "); không có thì ghi chung
function Get-Notes($ver) {
    $f = Join-Path $Root 'docs\spec\CHANGELOG.md'
    if (Test-Path $f) {
        foreach ($l in [IO.File]::ReadAllLines($f, [Text.Encoding]::UTF8)) {
            if ($l -match ('^- v' + [regex]::Escape($ver) + '\s+(.*)$')) { return $Matches[1] }
        }
    }
    return "VbaSync $ver"
}

function Get-ErrText($err) {
    $t = $err.Exception.Message
    if ($err.ErrorDetails -and $err.ErrorDetails.Message) { $t += ' | ' + $err.ErrorDetails.Message }
    return $t
}

function Invoke-Gh($method, $url, $token, $body = $null) {
    $h = @{ 'User-Agent' = 'VbaSync-Release'; 'Accept' = 'application/vnd.github+json' }
    if ($token) { $h['Authorization'] = 'Bearer ' + $token }
    if ($url.StartsWith('/')) { $url = (Get-ApiBase) + $url }
    $p = @{ Method = $method; Uri = $url; Headers = $h; UseBasicParsing = $true }
    if ($null -ne $body) { $p.Body = [Text.Encoding]::UTF8.GetBytes(($body | ConvertTo-Json -Depth 5 -Compress)); $p.ContentType = 'application/json; charset=utf-8' }
    return Invoke-RestMethod @p
}

# True = tag chưa có release; False = đã có; $null = không xác định được
function Test-TagFree($tag) {
    try { Invoke-Gh 'GET' "/repos/$Repo/releases/tags/$tag" $null | Out-Null; return $false }
    catch {
        if ($_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq 404) { return $true }
        return $null
    }
}

function Get-Token {
    if ($env:VBASYNC_RELEASE_TOKEN) { return $env:VBASYNC_RELEASE_TOKEN }
    if (-not (Test-Path $TokenFile)) { return $null }
    try {
        $sec = ConvertTo-SecureString (Get-Content $TokenFile -Raw).Trim()
        $b = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($sec)
        try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($b) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($b) }
    } catch { return $null }
}

function Save-Token($plain) {
    $dir = Split-Path $TokenFile
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory $dir | Out-Null }
    (ConvertTo-SecureString $plain -AsPlainText -Force | ConvertFrom-SecureString) | Set-Content $TokenFile -Encoding ascii
}

# Chạy build_release.bat (không dừng, không mở Explorer); $pump để giao diện không bị đơ
function Invoke-Build($pump) {
    $out = Join-Path $env:TEMP 'vbasync_build.txt'
    $p = Start-Process cmd -ArgumentList ('/c "' + (Join-Path $Root 'build_release.bat') + '" nopause') -WorkingDirectory $Root -WindowStyle Hidden -PassThru -RedirectStandardOutput $out
    while (-not $p.HasExited) { if ($pump) { & $pump }; Start-Sleep -Milliseconds 150 }
    $tail = ''
    if (Test-Path $out) { $tail = ((Get-Content $out -Tail 8) -join "`n") }
    return [pscustomobject]@{ Code = $p.ExitCode; Tail = $tail }
}

# Kiểm tra file release trước khi đăng: trả về danh sách lỗi (rỗng = đạt)
function Test-Artifacts($ver) {
    $errs = @()
    $exe = Join-Path $ReleaseDir 'VbaSync.exe'; $sha = Join-Path $ReleaseDir 'VbaSync.exe.sha256'
    if (-not (Test-Path $exe)) { return @('Thiếu release\VbaSync.exe') }
    if (-not (Test-Path $sha)) { return @('Thiếu release\VbaSync.exe.sha256') }
    $fv = (Get-Item $exe).VersionInfo.FileVersion
    $v = $null
    if (-not [version]::TryParse($fv, [ref]$v) -or ('{0}.{1}.{2}' -f $v.Major, $v.Minor, [Math]::Max($v.Build, 0)) -ne $ver) { $errs += "FileVersion của exe ($fv) không khớp phiên bản $ver" }
    $want = ((Get-Content $sha -Raw) -split '\s+')[0].Trim().ToLower()
    $got = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLower()
    if ($want -ne $got) { $errs += 'SHA-256 trong file .sha256 không khớp VbaSync.exe' }
    return $errs
}

# Đăng: tạo bản nháp, tải 2 file, xác nhận, rồi mới công khai (tag chỉ được tạo khi công khai). Lỗi thì xóa bản nháp.
# $log là scriptblock nhận một dòng chữ. Trả về địa chỉ trang Release.
function Publish-Release($token, $ver, $title, $notes, $log) {
    $tag = $TagPrefix + $ver
    $id = $null
    try {
        & $log "Tạo bản nháp Release $tag"
        $rel = Invoke-Gh 'POST' "/repos/$Repo/releases" $token @{ tag_name = $tag; target_commitish = $Branch; name = $title; body = $notes; draft = $true; prerelease = $false }
        $id = $rel.id
        $upBase = ([string]$rel.upload_url) -replace '\{.*$', ''
        foreach ($name in 'VbaSync.exe', 'VbaSync.exe.sha256') {
            $f = Join-Path $ReleaseDir $name
            & $log ("Tải lên $name ({0:N0} byte)" -f (Get-Item $f).Length)
            $h = @{ 'User-Agent' = 'VbaSync-Release'; 'Accept' = 'application/vnd.github+json'; 'Authorization' = 'Bearer ' + $token }
            Invoke-RestMethod -Method Post -Uri ($upBase + '?name=' + $name) -Headers $h -InFile $f -ContentType 'application/octet-stream' -UseBasicParsing | Out-Null
        }
        & $log 'Kiểm tra file đã tải lên'
        $chk = Invoke-Gh 'GET' "/repos/$Repo/releases/$id" $token
        foreach ($name in 'VbaSync.exe', 'VbaSync.exe.sha256') {
            $a = @($chk.assets | Where-Object { $_.name -eq $name })
            $len = (Get-Item (Join-Path $ReleaseDir $name)).Length
            if ($a.Count -ne 1 -or [long]$a[0].size -ne $len) { throw "GitHub báo file $name thiếu hoặc sai kích thước" }
            if ($name -eq 'VbaSync.exe' -and $a[0].digest -and $a[0].digest -ne ('sha256:' + (Get-FileHash (Join-Path $ReleaseDir $name) -Algorithm SHA256).Hash.ToLower())) { throw 'SHA-256 do GitHub tính không khớp file gốc' }
        }
        & $log 'Công khai Release'
        $pub = Invoke-Gh 'PATCH' "/repos/$Repo/releases/$id" $token @{ draft = $false; prerelease = $false }
        $id = $null
        return [string]$pub.html_url
    } catch {
        $msg = Get-ErrText $_
        if ($id) {
            try { Invoke-Gh 'DELETE' "/repos/$Repo/releases/$id" $token | Out-Null; & $log 'Đã xóa bản nháp Release do lỗi' } catch { & $log ('Không xóa được bản nháp: ' + (Get-ErrText $_)) }
        }
        throw $msg
    }
}

# ===== Chạy không giao diện (kiểm thử) =====
if ($Headless) {
    $ver = Get-Version
    if (-not $NoBuild) {
        $r = Invoke-Build $null
        if ($r.Code -ne 0) { throw "Build lỗi: $($r.Tail)" }
    }
    $errs = Test-Artifacts $ver
    if ($errs.Count) { throw ($errs -join '; ') }
    $url = Publish-Release (Get-Token) $ver "VbaSync $ver" (Get-Notes $ver) { param($m) Write-Output $m }
    Write-Output "URL: $url"
    return
}

# ===== Giao diện =====
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()

$ver = Get-Version
$tag = $TagPrefix + $ver
$font = New-Object Drawing.Font('Segoe UI', 9.75)

$form = New-Object Windows.Forms.Form
$form.Text = 'VbaSync Release'; $form.Font = $font; $form.ClientSize = New-Object Drawing.Size(560, 470)
$form.StartPosition = 'CenterScreen'; $form.FormBorderStyle = 'FixedDialog'; $form.MaximizeBox = $false

function New-Lbl($text, $x, $y, $bold = $false) {
    $l = New-Object Windows.Forms.Label; $l.Text = $text; $l.AutoSize = $true; $l.Location = New-Object Drawing.Point($x, $y)
    if ($bold) { $l.Font = New-Object Drawing.Font('Segoe UI', 11.5, [Drawing.FontStyle]::Bold) }
    $form.Controls.Add($l); return $l
}
New-Lbl 'Sẽ phát hành' 18 14 | Out-Null
New-Lbl "VbaSync $ver  →  tag $tag" 18 34 $true | Out-Null
New-Lbl 'Ghi chú (từ docs/spec/CHANGELOG.md, sửa được)' 18 68 | Out-Null
$txtNotes = New-Object Windows.Forms.TextBox
$txtNotes.Multiline = $true; $txtNotes.ScrollBars = 'Vertical'; $txtNotes.Location = New-Object Drawing.Point(18, 90); $txtNotes.Size = New-Object Drawing.Size(524, 86)
$txtNotes.Text = Get-Notes $ver
$form.Controls.Add($txtNotes)
New-Lbl 'Kiểm tra và tiến độ' 18 186 | Out-Null
$txtLog = New-Object Windows.Forms.TextBox
$txtLog.Multiline = $true; $txtLog.ReadOnly = $true; $txtLog.ScrollBars = 'Vertical'; $txtLog.Location = New-Object Drawing.Point(18, 208); $txtLog.Size = New-Object Drawing.Size(524, 170)
$txtLog.BackColor = [Drawing.Color]::White
$form.Controls.Add($txtLog)

$btnGo = New-Object Windows.Forms.Button
$btnGo.Text = 'Build + Phát hành'; $btnGo.Size = New-Object Drawing.Size(170, 34); $btnGo.Location = New-Object Drawing.Point(372, 424)
$form.Controls.Add($btnGo)
$lnkToken = New-Object Windows.Forms.LinkLabel
$lnkToken.Text = 'Đổi token GitHub'; $lnkToken.AutoSize = $true; $lnkToken.Location = New-Object Drawing.Point(18, 432)
$form.Controls.Add($lnkToken)
$lnkOpen = New-Object Windows.Forms.LinkLabel
$lnkOpen.AutoSize = $true; $lnkOpen.Location = New-Object Drawing.Point(18, 392); $lnkOpen.Visible = $false
$form.Controls.Add($lnkOpen)

function Log($m) { $txtLog.AppendText($m + "`r`n"); [Windows.Forms.Application]::DoEvents() }
$pump = { [Windows.Forms.Application]::DoEvents() }

function Ask-Token {
    $d = New-Object Windows.Forms.Form
    $d.Text = 'GitHub token'; $d.Font = $font; $d.ClientSize = New-Object Drawing.Size(460, 150); $d.StartPosition = 'CenterParent'; $d.FormBorderStyle = 'FixedDialog'; $d.MaximizeBox = $false; $d.MinimizeBox = $false
    $l = New-Object Windows.Forms.Label; $l.Text = "Dán token cá nhân của bạn (fine-grained, chỉ repo $Repo, quyền Contents: Read and write)."; $l.Location = New-Object Drawing.Point(14, 12); $l.Size = New-Object Drawing.Size(432, 40); $d.Controls.Add($l)
    $t = New-Object Windows.Forms.TextBox; $t.UseSystemPasswordChar = $true; $t.Location = New-Object Drawing.Point(14, 58); $t.Size = New-Object Drawing.Size(432, 26); $d.Controls.Add($t)
    $ok = New-Object Windows.Forms.Button; $ok.Text = 'Lưu'; $ok.DialogResult = 'OK'; $ok.Location = New-Object Drawing.Point(266, 100); $ok.Size = New-Object Drawing.Size(84, 32); $d.Controls.Add($ok)
    $ca = New-Object Windows.Forms.Button; $ca.Text = 'Hủy'; $ca.DialogResult = 'Cancel'; $ca.Location = New-Object Drawing.Point(362, 100); $ca.Size = New-Object Drawing.Size(84, 32); $d.Controls.Add($ca)
    $d.AcceptButton = $ok; $d.CancelButton = $ca
    if ($d.ShowDialog($form) -eq 'OK' -and $t.Text.Trim()) { Save-Token $t.Text.Trim(); return $true }
    return $false
}

function Show-PreChecks {
    $txtLog.Clear()
    Log "Phiên bản trong VbaSync.vbproj: $ver"
    $free = Test-TagFree $tag
    if ($free -eq $true) { Log "✔ Tag $tag chưa có Release trên GitHub" }
    elseif ($free -eq $false) { Log "✘ Tag $tag ĐÃ có Release. Hãy nâng <Version> trong VbaSync.vbproj rồi mở lại công cụ." }
    else { Log '⚠ Không kiểm tra được tag trên GitHub (mất mạng?)' }
    if (Get-Process -Name VbaSync -ErrorAction SilentlyContinue) { Log '⚠ VbaSync đang chạy: hãy đóng trước khi bấm Build + Phát hành' }
    if (Get-Token) { Log '✔ Đã có token GitHub (lưu mã hóa)' } else { Log '⚠ Chưa có token: sẽ hỏi khi bấm Phát hành' }
    $script:tagFree = $free
}

$lnkToken.Add_LinkClicked({ if (Ask-Token) { Show-PreChecks } })
$lnkOpen.Add_LinkClicked({ Start-Process $lnkOpen.Tag })

$btnGo.Add_Click({
    if ($script:tagFree -eq $false) { [Windows.Forms.MessageBox]::Show($form, "Tag $tag đã có Release trên GitHub. Hãy nâng phiên bản trước.", 'VbaSync Release', 'OK', 'Warning') | Out-Null; return }
    if (Get-Process -Name VbaSync -ErrorAction SilentlyContinue) { [Windows.Forms.MessageBox]::Show($form, 'VbaSync đang chạy. Hãy đóng VbaSync rồi bấm lại.', 'VbaSync Release', 'OK', 'Warning') | Out-Null; return }
    if (-not (Get-Token)) { if (-not (Ask-Token)) { return } }
    $notes = $txtNotes.Text.Trim()
    $q = "Build VbaSync $ver rồi tạo Release $tag tại $Repo kèm 2 file (VbaSync.exe, VbaSync.exe.sha256)?`n`nRelease được công khai ngay trên GitHub. Tag gắn vào commit mới nhất của nhánh $Branch trên GitHub, hãy chắc bạn đã đẩy (push) mã lên."
    if ([Windows.Forms.MessageBox]::Show($form, $q, 'VbaSync Release', 'YesNo', 'Question', 'Button2') -ne 'Yes') { return }
    $btnGo.Enabled = $false; $lnkToken.Enabled = $false; $lnkOpen.Visible = $false
    $form.Cursor = 'WaitCursor'
    try {
        Log ''; Log 'Đang build Release...'
        $r = Invoke-Build $pump
        if ($r.Code -ne 0) { Log ('✘ Build lỗi:' + "`r`n" + ($r.Tail -replace "`n", "`r`n")); return }
        Log '✔ Build xong'
        $errs = Test-Artifacts $ver
        if ($errs.Count) { foreach ($e in $errs) { Log "✘ $e" }; return }
        Log '✔ FileVersion và SHA-256 của file khớp'
        $url = Publish-Release (Get-Token) $ver "VbaSync $ver" $notes { param($m) Log $m }
        Log "✔ Đã phát hành: $url"
        $lnkOpen.Text = $url; $lnkOpen.Tag = $url; $lnkOpen.Visible = $true
    } catch {
        Log ('✘ Lỗi: ' + $_.Exception.Message)
    } finally {
        $form.Cursor = 'Default'; $btnGo.Enabled = $true; $lnkToken.Enabled = $true
    }
})

$script:tagFree = $null
$form.Add_Shown({ Show-PreChecks })
[void]$form.ShowDialog()
