@echo off
rem Abre o OmniTune sem criar .exe (compila na memoria pelo PowerShell). Aceita --simular.
start "" powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File "%~dp0src\Abrir.ps1" %*
