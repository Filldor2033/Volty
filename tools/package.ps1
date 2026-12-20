[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$work = Join-Path $root 'release\build'
& (Join-Path $root 'build.ps1') -Check -OutputDirectory $work
$exe = Join-Path $work 'Volty.exe'
$version = [Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString(3)
$dest = Join-Path $root "release\v$version"
New-Item -ItemType Directory -Force -Path $dest | Out-Null
$asset = Join-Path $dest 'Volty.exe'
Copy-Item -LiteralPath $exe -Destination $asset -Force
$hash = (Get-FileHash -LiteralPath $asset -Algorithm SHA256).Hash
if ($hash -ne (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash) {
    throw 'Release copy verification failed'
}
Write-Output "Volty $version - $asset"
Write-Output "SHA256 $hash"
