param([switch]$Test, [switch]$Preview, [switch]$UseLocalLogs)
$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path "$fx\csc.exe")) { $fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$src = Join-Path $PSScriptRoot 'src'
$dist = Join-Path $PSScriptRoot 'dist'
[void](New-Item -ItemType Directory -Force -Path $dist)
$flags = @('/nologo','/platform:anycpu','/optimize+','/codepage:65001','/warnaserror+',
    '/reference:System.Web.Extensions.dll','/reference:System.Xaml.dll',
    "/reference:$fx\WPF\WindowsBase.dll","/reference:$fx\WPF\PresentationCore.dll",
    "/reference:$fx\WPF\PresentationFramework.dll","/resource:$src\Main.xaml,Main.xaml")
& "$fx\csc.exe" @flags /target:winexe "/win32icon:$src\TokenSum.ico" "/out:$dist\TokenSumV2.exe" "$src\Usage.cs" "$src\Analysis.cs" "$src\Main.cs"
if ($LASTEXITCODE) { throw 'Build failed' }
Write-Output "$dist\TokenSumV2.exe"
if ($Test -or $Preview) {
    $check = Join-Path $env:TEMP ("TokenSumChecks-" + [guid]::NewGuid().ToString("N") + ".exe")
    try {
        & "$fx\csc.exe" @flags /target:exe /main:Check "/out:$check" "$src\Usage.cs" "$src\Analysis.cs" "$src\Main.cs" "$PSScriptRoot\tests\Check.cs" "$PSScriptRoot\tests\Preview.cs"
        if ($LASTEXITCODE) { throw 'Test build failed' }
        # Keep personal usage summaries out of test logs unless explicitly requested.
        $homeDir = "$check.empty"
        if ($UseLocalLogs) {
            $homeDir = if ($env:CODEX_HOME) { $env:CODEX_HOME } else { Join-Path $HOME '.codex' }
        }
        $checkArgs = @($homeDir)
        if ($Preview) { $checkArgs += (Join-Path $dist 'dashboard.png') }
        & $check @checkArgs
        if ($LASTEXITCODE) { throw 'Checks failed' }
    } finally {
        if (Test-Path -LiteralPath $check) { Remove-Item -LiteralPath $check }
    }
}
