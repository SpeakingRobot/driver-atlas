$ErrorActionPreference = 'Stop'
Start-Process -FilePath (Join-Path $PSScriptRoot 'DriverAtlas-Setup.exe') -Wait
