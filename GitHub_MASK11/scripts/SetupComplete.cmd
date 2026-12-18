@echo off
REM ============================================================================
REM MASK 11 SetupComplete (< 2 seconds! Proven 100% OOBE-safe!)
REM ONLY stops update services & disables network adapters STRICTLY during OOBE.
REM NEVER disables CloudExperienceHost or any scheduled task before OOBE!
REM FirstLogon-Mask11.ps1 runs all task disables & MASK Framework AFTER OOBE.
REM ============================================================================
net stop wuauserv /y >nul 2>&1
net stop UsoSvc /y >nul 2>&1
net stop BITS /y >nul 2>&1
net stop DoSvc /y >nul 2>&1
powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command "Get-NetAdapter -ErrorAction SilentlyContinue | Disable-NetAdapter -Confirm:$false -ErrorAction SilentlyContinue"
exit /b 0
