param([switch]$ContinueExistingTestInstall)
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class AtlasInstallerTestNative {
    [DllImport("msi.dll", CharSet=CharSet.Unicode)] public static extern int MsiQueryProductState(string product);
    [DllImport("msi.dll", CharSet=CharSet.Unicode)] public static extern uint MsiGetProductInfo(string product, string property, StringBuilder value, ref uint length);
}
'@
$projectDir = Split-Path -Parent $PSScriptRoot
$setupPath = Join-Path $projectDir 'release\DriverAtlas-Setup.exe'
$product = '{C4D0D3A7-76BD-44C2-9DF5-D85353F5A175}'
$registration = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\' + $product
$installDir = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Programs\DriverAtlas'))
$installedExe = Join-Path $installDir 'DriverAtlas.exe'
$reportPath = Join-Path $PSScriptRoot 'installer-test.txt'
$lines = [Collections.Generic.List[string]]::new()
function Assert-Test($condition, [string]$label) {
    if (-not $condition) { throw ('FAILED: ' + $label) }
    $lines.Add('PASS: ' + $label)
}
function Run-Setup {
    $process = Start-Process -FilePath $setupPath -ArgumentList '--quiet' -WindowStyle Hidden -Wait -PassThru
    Assert-Test ($process.ExitCode -in @(0,3010)) ('Setup executable completed with code ' + $process.ExitCode)
}
function Product-Info([string]$name) {
    $buffer = [Text.StringBuilder]::new(2048)
    [uint32]$length = 2048
    $result = [AtlasInstallerTestNative]::MsiGetProductInfo($product,$name,$buffer,[ref]$length)
    if ($result -ne 0) { throw ('MSI product query failed for ' + $name + ': ' + $result) }
    $buffer.ToString()
}
$sentinel = $null
try {
    if ([AtlasInstallerTestNative]::MsiQueryProductState($product) -eq 5 -and -not $ContinueExistingTestInstall) { throw 'The test product is already installed. Refusing an uninstall cycle without ContinueExistingTestInstall.' }
    if (Get-Process -Name DriverAtlas -ErrorAction SilentlyContinue) { throw 'Close Driver Atlas before running installer lifecycle tests.' }
    Run-Setup
    Assert-Test (Test-Path -LiteralPath $installedExe) 'App executable installed at the per-user Programs location'
    $sourceHash = (Get-FileHash -LiteralPath (Join-Path $projectDir 'release\DriverAtlas.exe')).Hash
    Assert-Test ((Get-FileHash -LiteralPath $installedExe).Hash -eq $sourceHash) 'Installed executable matches the release binary byte for byte'
    Assert-Test ([AtlasInstallerTestNative]::MsiQueryProductState($product) -eq 5 -and (Product-Info 'ProductName') -eq 'Driver Atlas' -and (Product-Info 'VersionString') -eq '1.1.1') 'Registered as a native MSI app with the correct name and version'
    Assert-Test ((Product-Info 'InstallLocation').TrimEnd('\') -eq $installDir) 'Windows stores the correct installation location'
    $shell = New-Object -ComObject WScript.Shell
    $shortcuts = @((Join-Path ([Environment]::GetFolderPath('Desktop')) 'Driver Atlas.lnk'),(Join-Path ([Environment]::GetFolderPath('Programs')) 'Driver Atlas.lnk'))
    foreach ($shortcut in $shortcuts) {
        Assert-Test (Test-Path -LiteralPath $shortcut) ('Shortcut created: ' + [IO.Path]::GetFileName([IO.Path]::GetDirectoryName($shortcut)))
        Assert-Test ($shell.CreateShortcut($shortcut).TargetPath -eq $installedExe) 'Shortcut points to the installed executable'
    }
    $testPath = Join-Path $PSScriptRoot 'installed-self-test.txt'
    $process = Start-Process -FilePath $installedExe -ArgumentList ('--self-test --output "' + $testPath + '"') -WindowStyle Hidden -Wait -PassThru
    Assert-Test ($process.ExitCode -eq 0) 'All update workflow tests pass from the installed executable'
    Run-Setup
    Assert-Test ((Get-FileHash -LiteralPath $installedExe).Hash -eq $sourceHash) 'Running setup again repairs the existing installation'
    $historyDir = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'DriverAtlas\history'))
    New-Item -ItemType Directory -Path $historyDir -Force | Out-Null
    $sentinel = Join-Path $historyDir ('installer-preserve-test-' + [guid]::NewGuid().ToString('N') + '.txt')
    Set-Content -LiteralPath $sentinel -Value 'History preservation test'
    $arguments = '/x ' + $product + ' /qn /norestart /l*v "' + (Join-Path $PSScriptRoot 'uninstall-test.log') + '"'
    $process = Start-Process -FilePath (Join-Path $env:WINDIR 'System32\msiexec.exe') -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    Assert-Test ($process.ExitCode -in @(0,3010)) 'Windows Installer uninstall completed successfully'
    Assert-Test (-not (Test-Path -LiteralPath $installedExe)) 'Uninstall removes the installed app executable'
    Assert-Test ([AtlasInstallerTestNative]::MsiQueryProductState($product) -eq -1) 'Uninstall removes the Windows Installer product registration'
    foreach ($shortcut in $shortcuts) { Assert-Test (-not (Test-Path -LiteralPath $shortcut)) 'Uninstall removes its shortcut' }
    Assert-Test (Test-Path -LiteralPath $sentinel) 'Uninstall preserves local driver history'
    Run-Setup
    Assert-Test (Test-Path -LiteralPath $installedExe) 'Final installation leaves Driver Atlas installed and ready to use'
    Assert-Test ((Get-FileHash -LiteralPath $installedExe).Hash -eq $sourceHash) 'Final installed executable matches the tested release'
    $lines.Add('Lifecycle verified: install, registration, shortcuts, installed tests, repair, uninstall, preserved history, reinstall.')
} catch {
    $lines.Add($_.Exception.ToString())
    throw
} finally {
    $lines | Set-Content -LiteralPath $reportPath
    if ($sentinel -and (Test-Path -LiteralPath $sentinel)) {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($sentinel)) -ne $historyDir) { throw 'Unexpected sentinel cleanup path.' }
        Remove-Item -LiteralPath $sentinel
    }
}
Get-Content -LiteralPath $reportPath
