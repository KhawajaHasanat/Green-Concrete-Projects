@echo off
title Green Concrete CRM — Complete Startup
echo ====================================================================
echo Starting Green Concrete CRM (API + Web + Telephony Daemon)
echo ====================================================================

start "CRM API" cmd /k "dotnet run --project CRM.Api --launch-profile https"
timeout /t 3 /nobreak >nul

start "Telephony Micro-Daemon" cmd /k "python CRM.Web\Modules\Telephony\telephony_daemon.py"
timeout /t 2 /nobreak >nul

start "CRM Web Portal" cmd /k "dotnet run --project CRM.Web --launch-profile https"

echo All services launched!
