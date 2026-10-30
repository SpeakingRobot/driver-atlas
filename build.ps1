$ErrorActionPreference = 'Stop'
$project = $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'The Windows .NET Framework 4.8 compiler was not found.' }
$destination = Join-Path $project 'release'
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$references = @('System.dll','System.Core.dll','Microsoft.CSharp.dll','System.Management.dll','System.Web.Extensions.dll','System.Xaml.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$references += @('PresentationCore.dll','PresentationFramework.dll','WindowsBase.dll') | ForEach-Object { '/reference:' + (Join-Path $framework ('WPF\' + $_)) }
$sources = Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' | ForEach-Object FullName
$brandBuilder = Join-Path $project 'setup\build\BuildBranding.exe'
New-Item -ItemType Directory -Path (Split-Path -Parent $brandBuilder) -Force | Out-Null
& $compiler /nologo /target:exe ('/out:' + $brandBuilder) $references (Join-Path $project 'setup\BuildBranding.cs')
if ($LASTEXITCODE -ne 0) { throw 'Could not compile the branding asset builder.' }
& $brandBuilder (Join-Path $project 'assets')
if ($LASTEXITCODE -ne 0) { throw 'Could not generate branding assets.' }
$arguments = @('/nologo','/target:winexe','/platform:anycpu','/optimize+','/warn:4',('/out:' + (Join-Path $destination 'DriverAtlas.exe')),('/win32manifest:' + (Join-Path $project 'src\app.manifest')),('/win32icon:' + (Join-Path $project 'assets\DriverAtlas.ico')),('/resource:' + (Join-Path $project 'assets\DriverAtlas.ico') + ',DriverAtlas.Logo.ico'),('/resource:' + (Join-Path $project 'assets\DriverAtlasLogo.png') + ',DriverAtlas.Logo.png'),('/resource:' + (Join-Path $project 'src\MainWindow.xaml') + ',DriverAtlas.MainWindow.xaml')) + $references + $sources
& $compiler $arguments
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE" }
Write-Host ('Built ' + (Join-Path $destination 'DriverAtlas.exe'))
