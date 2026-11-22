@echo off
REM =========================================================================
REM BACKWARD COMPATIBILITY WRAPPER: autoRoom201-210.bat -> autoRoom01-40.bat
REM The facility has been updated to Block A (Rooms 01 to 40, 82 cameras).
REM =========================================================================
echo [MIGRATION NOTICE] autoRoom201-210.bat has been updated to autoRoom01-40.bat for Block A.
echo Forwarding execution to autoRoom01-40.bat...
echo.
call "%~dp0autoRoom01-40.bat" %*
