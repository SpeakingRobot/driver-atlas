@echo off
setlocal
start "Driver Atlas Setup" "%~dp0DriverAtlas-Setup.exe"
if errorlevel 1 pause
