param([switch] $Test, [switch] $DesktopTest, [switch] $ReleaseSmoke, [string] $LocalSkin)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $compiler)) { throw 'Windows .NET Framework C# compiler not found.' }
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$sources = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter *.cs | Sort-Object Name | Select-Object -ExpandProperty FullName)
$common = @('/nologo', '/codepage:65001', '/platform:anycpu', '/optimize+', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll')
& $compiler @common /target:winexe "/out:$dist/NaiwaType.exe" @sources
if ($LASTEXITCODE) { throw 'NaiwaType build failed.' }
if ($Test -or $DesktopTest -or $ReleaseSmoke -or $LocalSkin) {
    $scratch = Join-Path $env:TEMP ('NaiwaType-test-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $scratch | Out-Null
    $testExe = Join-Path $scratch 'Tests.exe'
    & $compiler @common /target:exe /main:NaiwaType.Tests "/out:$testExe" @sources (Join-Path $root 'tests/Tests.cs')
    if ($LASTEXITCODE) { throw 'Test build failed.' }
    if ($DesktopTest) {
        $probeExe = Join-Path $scratch 'NaiwaType-Probe.exe'
        & $compiler @common /target:winexe /define:PROBE "/out:$probeExe" @sources
        if ($LASTEXITCODE) { throw 'Probe build failed.' }
        $probeArgs = @('--desktop', $probeExe, $scratch)
        if ($LocalSkin) { $probeArgs += (Resolve-Path $LocalSkin).Path }
        & $testExe @probeArgs
        Write-Host "Desktop test evidence: $scratch"
    } elseif ($ReleaseSmoke) {
        & $testExe --release (Join-Path $dist 'NaiwaType.exe') $scratch
    } elseif ($LocalSkin) {
        & $testExe --local (Resolve-Path $LocalSkin).Path $scratch
        Write-Host "Local skin review: $scratch"
    } else {
        & $testExe
    }
    if ($LASTEXITCODE) { throw 'NaiwaType tests failed.' }
}
