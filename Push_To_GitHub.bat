@echo off
chcp 65001 >nul
title Push Green Concrete Monorepo to GitHub
color 0B

echo ================================================================================
echo   PUSH GREEN CONCRETE MONOREPO TO GITHUB
echo   Repository: https://github.com/KhawajaHasanat/Green-Concrete-Projects.git
echo ================================================================================
echo.

cd /d "%~dp0"

echo [1/3] Checking Git Status...
git status -s

echo.
echo [2/3] Verifying Remote...
git remote -v

echo.
echo [3/3] Pushing to GitHub (main branch)...
echo If prompted, click 'Sign in with your browser' or enter your GitHub Personal Access Token.
echo.

git push -u origin main

echo.
if %ERRORLEVEL% equ 0 (
    echo ================================================================================
    echo   SUCCESS! All Green Concrete projects have been pushed to GitHub!
    echo   View online: https://github.com/KhawajaHasanat/Green-Concrete-Projects
    echo ================================================================================
) else (
    echo ================================================================================
    echo   Push encountered an issue (Exit Code: %ERRORLEVEL%).
    echo   Please verify your GitHub credentials or Personal Access Token.
    echo ================================================================================
)
echo.
pause
