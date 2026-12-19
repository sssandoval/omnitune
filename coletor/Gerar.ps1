# Monta o coletor\Diagnostico.cmd com o src\Diagnostico.cs dentro, e copia o painel web para docs\ (GitHub Pages).
# Assim o OmniTune e o coletor geram sempre o mesmo JSON. O build.cmd chama este arquivo; não edite os gerados à mão.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$utf8 = New-Object Text.UTF8Encoding $false

function Gravar($arquivo, $texto) {
    # Só grava se mudou, para o Git não ver alteração à toa
    if ((Test-Path -LiteralPath $arquivo) -and [IO.File]::ReadAllText($arquivo) -ceq $texto) { return }
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $arquivo))
    [IO.File]::WriteAllText($arquivo, $texto, $utf8)
}

$modelo = [IO.File]::ReadAllText("$PSScriptRoot\modelo.ps1.txt") -replace "`r`n", "`n"
$codigo = [IO.File]::ReadAllText("$raiz\src\Diagnostico.cs") -replace "`r`n", "`n"
if ($codigo -match "(?m)^'@") { throw "O Diagnostico.cs tem uma linha começando com '@, que fecharia o texto do coletor." }
if (-not $modelo.Contains('%%CODIGO%%')) { throw 'O modelo do coletor não tem o lugar do código.' }
Gravar "$raiz\coletor\Diagnostico.cmd" ($modelo.Replace('%%CODIGO%%', $codigo.TrimEnd()) -replace "`n", "`r`n")
Gravar "$raiz\docs\index.html" ([IO.File]::ReadAllText("$raiz\web\index.html") -replace "`r`n", "`n")
