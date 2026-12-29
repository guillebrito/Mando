@echo off
cd /d "%~dp0"
if not exist "Mando.exe" (
    echo No se encontro Mando.exe en esta carpeta.
    echo Ejecuta el siguiente comando en PowerShell para compilar e iniciar Mando Desktop:
    echo   powershell -ExecutionPolicy Bypass -File .\build.ps1 -Run
    pause
    exit /b 1
)
start "" "Mando.exe"
