param([string]$Exe, [string]$Folder)
$ErrorActionPreference = 'Stop'
$name = 'FuruToolLauncher-Setup.exe'
$doc = [ordered]@{
    version = (Get-Item $Exe).VersionInfo.ProductVersion
    file    = $name
    sha256  = (Get-FileHash (Join-Path $Folder $name) -Algorithm SHA256).Hash
}
[IO.File]::WriteAllText((Join-Path (Resolve-Path $Folder) 'version.json'), ($doc | ConvertTo-Json))