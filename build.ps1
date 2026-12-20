[CmdletBinding()]
param(
    [switch]$Check,
    [switch]$Test,
    [string]$OutputDirectory = $PSScriptRoot
)

$ErrorActionPreference = 'Stop'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (!(Test-Path -LiteralPath $compiler)) { throw "Missing .NET Framework compiler: $compiler" }
$sources = Get-ChildItem -LiteralPath "$PSScriptRoot\src" -File -Filter '*.cs' |
    Sort-Object Name | ForEach-Object FullName
$options = '/nologo','/optimize+','/codepage:65001','/utf8output','/r:Accessibility.dll'
$output = New-Item -ItemType Directory -Force -Path $OutputDirectory
Push-Location -LiteralPath $output.FullName
try {
    New-Item -ItemType Directory -Force -Path .\test-output | Out-Null
    & $compiler @options /target:exe /main:BuildIcon /out:test-output\BuildIcon.exe @sources "$PSScriptRoot\tools\BuildIcon.cs"
    if ($LASTEXITCODE) { throw 'Icon generator build failed' }
    & .\test-output\BuildIcon.exe
    if ($LASTEXITCODE) { throw 'Icon generation failed' }
    & $compiler @options /target:winexe /win32icon:Volty.ico /out:Volty.exe @sources
    if ($LASTEXITCODE) { throw 'Build failed. Close Volty or use -OutputDirectory.' }
    if ($Check -or $Test) {
        & $compiler @options /define:UI_PREVIEW /target:exe /main:Tests /out:test-output\Tests.exe @sources "$PSScriptRoot\tests\Tests.cs"
        if ($LASTEXITCODE) { throw 'Test build failed' }
        Push-Location .\test-output
        try {
            if ($Test) { & .\Tests.exe live ui }
            else { & .\Tests.exe }
            if ($LASTEXITCODE) { throw "Tests failed (exit code $LASTEXITCODE)" }
        } finally { Pop-Location }
    }
} finally { Pop-Location }
