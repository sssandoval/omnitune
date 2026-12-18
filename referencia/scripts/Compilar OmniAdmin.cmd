@echo off
setlocal
cd /d "%~dp0"
title Compilando o OmniAdmin
rem Usa o compilador de C# que ja vem no Windows (.NET Framework 4). Nao baixa nada.
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Nao encontrei o compilador do .NET Framework 4 neste PC.
  pause
  exit /b 1
)
for %%I in ("%CSC%") do set "FW=%%~dpI"
set "WPF=%FW%WPF"
rem Fecha o OmniAdmin se estiver aberto (senao o exe fica preso)
taskkill /im OmniAdmin.exe /f >nul 2>&1
timeout /t 1 >nul
if exist "OmniAdmin.exe" del /f /q "OmniAdmin.exe" >nul 2>&1
echo Compilando o OmniAdmin, aguarde...
echo.
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /platform:anycpu /out:"OmniAdmin.exe" ^
 /win32icon:"codigo\res\omniadmin.ico" /win32manifest:"codigo\res\app.manifest" ^
 /r:"%WPF%\PresentationFramework.dll" /r:"%WPF%\PresentationCore.dll" /r:"%WPF%\WindowsBase.dll" ^
 /r:"%WPF%\UIAutomationTypes.dll" /r:"%WPF%\UIAutomationProvider.dll" ^
 /r:System.Xaml.dll /r:System.Xml.dll /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll ^
 /r:System.Drawing.dll /r:Microsoft.VisualBasic.dll /r:System.DirectoryServices.dll /r:System.Management.dll /r:System.Security.dll /r:Microsoft.CSharp.dll ^
 /resource:"codigo\res\logo256.png",res/logo256.png ^
 /resource:"codigo\xaml\Estilos.xaml",xaml/Estilos.xaml ^
 /resource:"codigo\xaml\Ilha.xaml",xaml/Ilha.xaml ^
 /resource:"codigo\xaml\PaginaConfig.xaml",xaml/PaginaConfig.xaml ^
 /resource:"codigo\xaml\PaginaDisco.xaml",xaml/PaginaDisco.xaml ^
 /resource:"codigo\xaml\PaginaEmBreve.xaml",xaml/PaginaEmBreve.xaml ^
 /resource:"codigo\xaml\PaginaInicio.xaml",xaml/PaginaInicio.xaml ^
 /resource:"codigo\xaml\PaginaPersonalizacao.xaml",xaml/PaginaPersonalizacao.xaml ^
 /resource:"codigo\xaml\PaginaSessoes.xaml",xaml/PaginaSessoes.xaml ^
 /resource:"codigo\xaml\Principal.xaml",xaml/Principal.xaml ^
 "codigo\src\*.cs"
echo.
if not exist "OmniAdmin.exe" (
  echo ==== Nao foi possivel compilar. Tire um print desta janela e mande para o Claude. ====
  pause
  exit /b 1
)
echo ==== Pronto! OmniAdmin.exe criado nesta pasta. Abrindo... ====
timeout /t 2 >nul
start "" "%~dp0OmniAdmin.exe"
