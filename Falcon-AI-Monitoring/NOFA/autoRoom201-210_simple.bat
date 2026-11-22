@echo off
REM =========================================================================
REM BACKWARD COMPATIBILITY WRAPPER: autoRoom201-210_simple.bat -> autoRoom01-40_simple.bat
REM The facility has been updated to Block A (Rooms 01 to 40, 82 cameras).
REM =========================================================================
echo [MIGRATION NOTICE] Forwarding to autoRoom01-40_simple.bat...
call "%~dp0autoRoom01-40_simple.bat" %*
