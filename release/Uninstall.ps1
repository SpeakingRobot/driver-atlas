$ErrorActionPreference = 'Stop'
# Windows Installer removes app files and shortcuts; local driver history is retained.
Start-Process -FilePath (Join-Path $env:WINDIR 'System32\msiexec.exe') -ArgumentList '/x {C4D0D3A7-76BD-44C2-9DF5-D85353F5A175}' -Wait
