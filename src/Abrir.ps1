# Compila o OmniTune na memória e abre, sem gerar .exe (para quando o antivírus implicar com o arquivo).
# Precisa do Windows PowerShell 5.1: é ele que usa o compilador de C# que já vem no Windows.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$simular = $args -contains '--simular'
try {
    # A simulação não muda nada, então abre sem pedir administrador
    $eu = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not $simular -and -not $eu.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        $exe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
        try { Start-Process -FilePath $exe -Verb RunAs -WindowStyle Hidden -ArgumentList ('-NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File "' + $PSCommandPath + '"') }
        catch [InvalidOperationException] { }   # a pessoa recusou o pedido de administrador
        return
    }
    $wpf = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF'
    $p = New-Object System.CodeDom.Compiler.CompilerParameters
    $p.GenerateInMemory = $true
    foreach ($d in 'PresentationFramework', 'PresentationCore', 'WindowsBase', 'UIAutomationTypes', 'UIAutomationProvider') { [void]$p.ReferencedAssemblies.Add((Join-Path $wpf "$d.dll")) }
    foreach ($d in 'System', 'System.Core', 'System.Xaml', 'System.Web.Extensions', 'System.Management', 'System.ServiceProcess', 'System.Windows.Forms', 'System.Xml', 'Microsoft.CSharp') { [void]$p.ReferencedAssemblies.Add("$d.dll") }
    $op = '/optimize+ /codepage:65001 /resource:"' + $raiz + '\res\logo256.png",res/logo256.png /resource:"' + $raiz + '\web\index.html",web/index.html'
    foreach ($x in Get-ChildItem -LiteralPath "$raiz\res\xaml" -Filter *.xaml) { $op += ' /resource:"' + $x.FullName + '",xaml/' + $x.Name }
    $p.CompilerOptions = $op
    $fontes = [string[]]@(Get-ChildItem -LiteralPath "$raiz\src" -Filter *.cs | ForEach-Object { $_.FullName })
    $r = (New-Object Microsoft.CSharp.CSharpCodeProvider).CompileAssemblyFromFile($p, $fontes)
    if ($r.Errors.HasErrors) { throw (($r.Errors | Where-Object { -not $_.IsWarning } | Select-Object -First 5 | ForEach-Object { $_.ToString() }) -join "`n") }
    [void]$r.CompiledAssembly.GetType('OmniTune.App').GetMethod('Main').Invoke($null, (, [string[]]$args))
}
catch {
    Add-Type -AssemblyName System.Windows.Forms
    [void][Windows.Forms.MessageBox]::Show("Não foi possível abrir o OmniTune.`n`n" + $_.Exception.Message, 'OmniTune', 'OK', 'Error')
    exit 1
}