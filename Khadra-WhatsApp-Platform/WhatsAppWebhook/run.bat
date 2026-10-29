@echo off
echo ================================================
echo   Green Concrete - WhatsApp API
echo ================================================
echo.
echo Starting API on http://localhost:5050 ...
echo Swagger UI: http://localhost:5050/swagger
echo.
echo Press CTRL+C to stop the server.
echo.
dotnet run --project "%~dp0WhatsAppWebhook.csproj"
pause
