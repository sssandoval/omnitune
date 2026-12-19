@echo off
setlocal
cd /d "%~dp0"
title Compilando o OmniTune
rem Usa o compilador de C# que ja vem no Windows (.NET Framework 4). Nao baixa nada.
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Nao encontrei o compilador do .NET Framework 4 neste PC.
  goto falhou
)
for %%I in ("%CSC%") do set "WPF=%%~dpIWPF"
if exist "OmniTune.exe" del /f /q "OmniTune.exe" >nul 2>&1
if exist "OmniTune.exe" (
  echo O OmniTune esta aberto. Feche o programa e rode o build.cmd de novo.
  goto falhou
)
echo Compilando o OmniTune, aguarde...
rem O coletor e a pagina do GitHub saem dos mesmos arquivos do programa
powershell -NoProfile -ExecutionPolicy Bypass -File "coletor\Gerar.ps1"
if errorlevel 1 goto falhou
echo.
"%CSC%" /nologo /target:winexe /optimize+ /warn:4 /codepage:65001 /platform:anycpu /out:"OmniTune.exe" ^
 /win32icon:"res\omnitune.ico" /win32manifest:"res\app.manifest" ^
 /r:"%WPF%\PresentationFramework.dll" /r:"%WPF%\PresentationCore.dll" /r:"%WPF%\WindowsBase.dll" ^
 /r:"%WPF%\UIAutomationTypes.dll" /r:"%WPF%\UIAutomationProvider.dll" ^
 /r:System.Xaml.dll /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.Management.dll /r:System.ServiceProcess.dll /r:System.Windows.Forms.dll /r:System.Xml.dll /r:Microsoft.CSharp.dll ^
 /resource:"res\logo256.png",res/logo256.png ^
 /resource:"web\index.html",web/index.html ^
 /resource:"res\xaml\Estilos.xaml",xaml/Estilos.xaml ^
 /resource:"res\xaml\Principal.xaml",xaml/Principal.xaml ^
 "src\*.cs"
if errorlevel 1 goto falhou
if not exist "OmniTune.exe" goto falhou
echo ==== Pronto! OmniTune.exe criado nesta pasta. ====
if not defined CI if /i not "%~1"=="/q" pause
exit /b 0

:falhou
echo.
echo ==== Nao foi possivel compilar. Veja a mensagem acima. ====
if not defined CI if /i not "%~1"=="/q" pause
exit /b 1
