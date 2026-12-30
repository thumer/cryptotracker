@echo off
rem Baut den Cryptotracker und startet ihn mit den Daten aus .lokal. Er ist nur auf diesem Rechner erreichbar.
setlocal
chcp 65001 >nul
title Cryptotracker
cd /d "%~dp0"
set "ADRESSE=http://localhost:5390"

curl -s -o nul --max-time 2 %ADRESSE%/api/import
if not errorlevel 1 (
  echo Der Cryptotracker läuft schon.
  start "" %ADRESSE%
  exit /b 0
)
if not exist ".lokal\daten.json" (
  echo Im Ordner .lokal fehlen die Daten. Bitte zuerst das Übernahmewerkzeug laufen lassen.
  goto Fehler
)

echo Der Cryptotracker wird vorbereitet. Das dauert beim ersten Mal etwas länger.
if not exist "src\CryptoTracker.Web\node_modules" call npm --prefix src/CryptoTracker.Web ci --no-fund --no-audit || goto Fehler
call npm --prefix src/CryptoTracker.Web run build --silent >nul || goto Fehler
dotnet publish src/CryptoTracker.Api -c Release -o .programm -v q --nologo || goto Fehler

rem Ohne Anmeldung und nur für diesen Rechner; im Netz läuft der Cryptotracker mit Datenbank und Anmeldung.
set "ASPNETCORE_ENVIRONMENT=Development"
set "App__Mode=Lokal"
set "Daten__Ordner=%~dp0.lokal"
set "ASPNETCORE_URLS=%ADRESSE%"
cd .programm
start "" /b cmd /c "curl -s -o nul --retry 60 --retry-delay 1 --retry-connrefused %ADRESSE%/api/import && start "" %ADRESSE%"
echo.
echo Der Cryptotracker läuft unter %ADRESSE%
echo Dieses Fenster offen lassen. Zum Beenden schließen.
.\CryptoTracker.Api.exe
if errorlevel 1 goto Fehler
exit /b 0

:Fehler
echo.
echo Das hat nicht geklappt. Was darüber steht, sagt meistens, woran es liegt.
pause
exit /b 1
