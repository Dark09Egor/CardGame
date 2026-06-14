@echo off
echo.
echo  ==========================================
echo   Запуск сервера "Угадай карту"
echo  ==========================================
echo.
cd /d "%~dp0Server"
dotnet run
pause
