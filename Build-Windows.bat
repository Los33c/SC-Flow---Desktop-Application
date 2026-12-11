@echo off
setlocal
cd /d "%~dp0"
title Build SC Flow for Windows

where dotnet >nul 2>nul
if errorlevel 1 (
    echo The .NET 11 SDK is needed to build SC Flow: https://dotnet.microsoft.com/download
    set "RESULT=1"
    goto done
)

if not exist "Dist\SCFlow.exe" goto build
2>nul (>>"Dist\SCFlow.exe" call ) && goto build
echo SC Flow is running from Dist. Close it (tray icon, then exit) and try again.
set "RESULT=1"
goto done

:build
dotnet build "WindowsBuild\src\SCFlow.App\SCFlow.App.csproj" -c Release --nologo
if errorlevel 1 goto built
taskkill /f /im SCFlow.Widgets.exe >nul 2>nul
dotnet build "WindowsBuild\src\SCFlow.Widgets\SCFlow.Widgets.csproj" -c Release --nologo
:built
set "RESULT=%errorlevel%"
echo.
if "%RESULT%"=="0" (
    echo Done: "%~dp0Dist\SCFlow.exe"
) else (
    echo Build failed. See the errors above.
)

:done
echo.
if /i not "%~1"=="nopause" pause
exit /b %RESULT%
