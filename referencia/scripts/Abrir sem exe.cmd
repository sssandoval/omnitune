@echo off
rem Abre o OmniAdmin sem criar .exe (compila na memoria pelo PowerShell)
start "" powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File "%~dp0codigo\Abrir.ps1"
