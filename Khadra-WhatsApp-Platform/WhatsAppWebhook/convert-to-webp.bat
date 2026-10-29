@echo off
title Convert PNG to WEBP for WhatsApp Sticker
color 0A

echo ============================================================
echo   Green Concrete — Convert Mascot PNG to WEBP Sticker
echo   WhatsApp requires: .webp / 512x512 px / max 100 KB
echo ============================================================
echo.

set SRC=%~dp0wwwroot\images\mascot.png
set DST=%~dp0wwwroot\images\mascot.webp

:: ── Check source file exists ──────────────────────────────────────────────────
if not exist "%SRC%" (
    echo [ERROR] mascot.png not found at:
    echo         %SRC%
    echo.
    echo  Please copy your mascot image there first, then run this script again.
    pause
    exit /b 1
)

echo Source : %SRC%
echo Output : %DST%
echo.

:: ── Try ffmpeg first (most reliable) ─────────────────────────────────────────
where ffmpeg >nul 2>&1
if %errorlevel% equ 0 (
    echo Using ffmpeg to convert...
    ffmpeg -i "%SRC%" -vf "scale=512:512:force_original_aspect_ratio=decrease,pad=512:512:(ow-iw)/2:(oh-ih)/2:color=0x00000000" -quality 80 "%DST%" -y
    goto :check_result
)

:: ── Try ImageMagick ───────────────────────────────────────────────────────────
where magick >nul 2>&1
if %errorlevel% equ 0 (
    echo Using ImageMagick to convert...
    magick "%SRC%" -resize 512x512 -gravity center -extent 512x512 -background none "%DST%"
    goto :check_result
)

:: ── Fallback: PowerShell method ───────────────────────────────────────────────
echo ffmpeg and ImageMagick not found.
echo Trying PowerShell (basic conversion without resize)...
echo.

powershell -Command ^
    "Add-Type -AssemblyName System.Drawing; ^
     $img = [System.Drawing.Image]::FromFile('%SRC%'); ^
     $bmp = New-Object System.Drawing.Bitmap(512, 512); ^
     $g = [System.Drawing.Graphics]::FromImage($bmp); ^
     $g.InterpolationMode = 'HighQualityBicubic'; ^
     $g.DrawImage($img, 0, 0, 512, 512); ^
     $g.Dispose(); ^
     $bmp.Save('%DST%', [System.Drawing.Imaging.ImageFormat]::Webp); ^
     $img.Dispose(); ^
     $bmp.Dispose(); ^
     Write-Host 'Done.'"

:check_result
if exist "%DST%" (
    color 0A
    echo.
    echo ============================================================
    echo  ✅ SUCCESS! WEBP sticker created:
    echo     %DST%
    echo.
    echo  Next steps:
    echo   1. Restart the API (dotnet run or run.bat)
    echo   2. Update StickerUrl in appsettings.json if ngrok URL changed
    echo ============================================================
) else (
    color 0C
    echo.
    echo ============================================================
    echo  ❌ CONVERSION FAILED.
    echo.
    echo  Manual option (free online):
    echo   1. Go to: https://squoosh.app
    echo   2. Open your mascot.png
    echo   3. Set output to WebP, resize to 512x512
    echo   4. Download and save as mascot.webp
    echo   5. Place in: wwwroot\images\mascot.webp
    echo ============================================================
)
echo.
pause
