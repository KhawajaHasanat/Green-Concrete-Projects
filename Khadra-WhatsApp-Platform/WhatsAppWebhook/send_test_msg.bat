@echo off
echo Testing raw JSON payload against WhatsApp API...
powershell -ExecutionPolicy Bypass -File .\send_test_msg.ps1
pause
