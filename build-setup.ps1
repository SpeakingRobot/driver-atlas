$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1')
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$releaseDir = Join-Path $PSScriptRoot 'release'
$buildDir = Join-Path $PSScriptRoot 'setup\build'
New-Item -ItemType Directory -Path $buildDir -Force | Out-Null
$builder = Join-Path $buildDir 'BuildMsi.exe'
& $compiler /nologo /target:exe /optimize+ ('/out:' + $builder) (Join-Path $PSScriptRoot 'setup\BuildMsi.cs')
if ($LASTEXITCODE -ne 0) { throw 'Could not compile MSI builder.' }
$cabinet = Join-Path $buildDir 'payload.cab'
$directive = Join-Path $buildDir 'payload.ddf'
$cabLines = @('.OPTION EXPLICIT','.Set CabinetNameTemplate=payload.cab',('.Set DiskDirectoryTemplate="' + $buildDir + '"'),'.Set Cabinet=on','.Set Compress=on','.Set CompressionType=MSZIP',('"' + (Join-Path $releaseDir 'DriverAtlas.exe') + '" DriverAtlas.exe'),('"' + (Join-Path $releaseDir 'README.txt') + '" README.txt'))
$cabLines | Set-Content -LiteralPath $directive -Encoding ascii
& (Join-Path $env:WINDIR 'System32\makecab.exe') /f $directive
if ($LASTEXITCODE -ne 0) { throw 'Could not build installer cabinet.' }
$package = Join-Path $releaseDir 'DriverAtlas-1.1.1.msi'
& $builder $package $cabinet (Join-Path $releaseDir 'DriverAtlas.exe') (Join-Path $releaseDir 'README.txt') (Join-Path $PSScriptRoot 'assets\DriverAtlas.ico')
if ($LASTEXITCODE -ne 0) { throw 'Could not author Windows Installer package.' }
$references = @('System.dll','System.Core.dll','System.Xaml.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$references += @('PresentationCore.dll','PresentationFramework.dll','WindowsBase.dll') | ForEach-Object { '/reference:' + (Join-Path $framework ('WPF\' + $_)) }
& $compiler /nologo /target:winexe /optimize+ ('/out:' + (Join-Path $releaseDir 'DriverAtlas-Setup.exe')) ('/win32icon:' + (Join-Path $PSScriptRoot 'assets\DriverAtlas.ico')) ('/win32manifest:' + (Join-Path $PSScriptRoot 'src\app.manifest')) ('/resource:' + $package + ',DriverAtlas.Setup.msi') ('/resource:' + (Join-Path $PSScriptRoot 'assets\DriverAtlas.ico') + ',DriverAtlas.Logo.ico') ('/resource:' + (Join-Path $PSScriptRoot 'assets\DriverAtlasLogo.png') + ',DriverAtlas.Logo.png') $references (Join-Path $PSScriptRoot 'setup\Setup.cs')
if ($LASTEXITCODE -ne 0) { throw 'Could not compile setup wizard.' }
Get-Item -LiteralPath $package,(Join-Path $releaseDir 'DriverAtlas-Setup.exe') | Select-Object Name,Length
