@echo off
title WhatsApp API Launcher
color 0A

echo ============================================================
echo    Green Concrete - WhatsApp Webhook API
echo ============================================================
echo.
echo  [1] API      --  http://localhost:5050
echo  [2] Swagger  --  http://localhost:5050/swagger
echo  [3] ngrok    --  Will print the public HTTPS URL below
echo ============================================================
echo.

:: Check dotnet is installed
where dotnet >nul 2>&1
if %errorlevel% neq 0 (
    echo [ERROR] .NET SDK not found. Install from https://dotnet.microsoft.com/download
    pause
    exit /b 1
)

:: Check ngrok is installed
where ngrok >nul 2>&1
if %errorlevel% neq 0 (
    echo [WARNING] ngrok not found in PATH. Skipping tunnel...
    echo           Install from https://ngrok.com/download
    echo.
    echo Starting API only...
    dotnet run --project "%~dp0WhatsAppWebhook.csproj"
    pause
    exit /b 0
)

:: Start ngrok in a separate window
echo Starting ngrok tunnel on port 5050...
start "ngrok tunnel" cmd /k "ngrok http 5050"

:: Small delay to let ngrok initialize
timeout /t 2 /nobreak >nul

:: Start the API
echo Starting WhatsApp API...
echo.
dotnet run --project "%~dp0WhatsAppWebhook.csproj"

pause
