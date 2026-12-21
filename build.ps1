param([switch]$Test)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $sources = 'Hid.cs','Batteries.cs','Artwork.cs','Settings.cs','WindowButton.cs','Tray.cs','Indicator.cs','Popup.cs'
    $options = '/nologo','/optimize+','/codepage:65001','/utf8output','/r:Accessibility.dll'
    & $compiler @options /target:winexe /win32icon:Battery.ico /out:Volty.exe @sources
    if ($LASTEXITCODE) { throw 'Build failed' }
    if ($Test) {
        New-Item -ItemType Directory -Force -Path .\test-output | Out-Null
        & $compiler @options /define:UI_PREVIEW /target:exe /main:Tests /out:test-output\Tests.exe @sources Tests.cs
        if ($LASTEXITCODE) { throw 'Test build failed' }
        Push-Location .\test-output
        try {
            & .\Tests.exe live ui
            if ($LASTEXITCODE) { throw 'Tests failed' }
        } finally { Pop-Location }
    }
} finally {
    Pop-Location
}
