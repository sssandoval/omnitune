<# : Limpeza do PC - arquivos temporarios e cache dos navegadores
@echo off
chcp 65001 >nul
net session >nul 2>&1
if errorlevel 1 (
  echo Pedindo permissao de administrador...
  powershell -NoProfile -Command "Start-Process -Verb RunAs -FilePath '%~f0'"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -Command "$s = Get-Content -LiteralPath '%~f0' -Raw -Encoding UTF8; Invoke-Expression $s"
exit /b
#>

# ===================================================================== LIMPEZA DO PC
# Apaga arquivos temporários e o cache dos navegadores. NÃO apaga senhas, histórico,
# favoritos, cookies nem logins dos navegadores: só a pasta de cache (arquivos baixados
# para abrir páginas mais rápido, que o navegador baixa de novo quando precisar).
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$ErrorActionPreference = 'SilentlyContinue'
$Host.UI.RawUI.WindowTitle = 'Limpeza do PC'

function Tamanho($pastas) {
    $t = 0
    foreach ($p in $pastas) { if (Test-Path -LiteralPath $p) { $t += (Get-ChildItem -LiteralPath $p -Recurse -Force -File | Measure-Object -Property Length -Sum).Sum } }
    return [double]$t
}
function Legivel([double]$b) {
    if ($b -ge 1GB) { return '{0:N2} GB' -f ($b / 1GB) }
    if ($b -ge 1MB) { return '{0:N1} MB' -f ($b / 1MB) }
    return '{0:N0} KB' -f ($b / 1KB)
}
function Limpar($pastas) {
    foreach ($p in $pastas) {
        if (Test-Path -LiteralPath $p) {
            Get-ChildItem -LiteralPath $p -Force | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}
function Livre { return [double](Get-PSDrive -Name ($env:SystemDrive.TrimEnd(':'))).Free }

Write-Host ''
Write-Host '  ==============================================' -ForegroundColor Cyan
Write-Host '    LIMPEZA DO PC' -ForegroundColor Cyan
Write-Host '    Arquivos temporários e cache dos navegadores' -ForegroundColor Cyan
Write-Host '  ==============================================' -ForegroundColor Cyan
Write-Host ''

# ---- perfis de usuário do PC
$perfis = Get-ChildItem -LiteralPath "$env:SystemDrive\Users" -Directory -Force |
    Where-Object { $_.Name -notin @('Public', 'Default', 'Default User', 'All Users') -and (Test-Path -LiteralPath (Join-Path $_.FullName 'AppData')) }

# ---- navegadores abertos (o cache em uso não pode ser apagado)
$procs = @{ 'chrome' = 'Google Chrome'; 'msedge' = 'Microsoft Edge'; 'firefox' = 'Firefox'; 'brave' = 'Brave'; 'opera' = 'Opera'; 'vivaldi' = 'Vivaldi' }
$abertos = @(Get-Process -Name @($procs.Keys) | Select-Object -ExpandProperty ProcessName -Unique)
if ($abertos.Count -gt 0) {
    Write-Host ('  Navegadores abertos: ' + (($abertos | ForEach-Object { $procs[$_] }) -join ', ')) -ForegroundColor Yellow
    Write-Host '  Para limpar o cache, eles precisam estar fechados.' -ForegroundColor Yellow
    $r = Read-Host '  Fechar agora? Abas abertas podem ser perdidas (s/N)'
    if ($r -match '^[sS]') {
        Get-Process -Name $abertos | Stop-Process -Force
        Start-Sleep -Seconds 2
        Write-Host '  Navegadores fechados.' -ForegroundColor Green
    } else {
        Write-Host '  Ok, o cache que estiver em uso vai ficar.' -ForegroundColor DarkGray
    }
    Write-Host ''
}
$lixeira = (Read-Host '  Esvaziar também a Lixeira? (s/N)') -match '^[sS]'
Write-Host ''

# ---- o que limpar
$alvos = [ordered]@{}
$alvos['Temporários do Windows'] = @("$env:windir\Temp")
$alvos['Temporários dos usuários'] = @($perfis | ForEach-Object { Join-Path $_.FullName 'AppData\Local\Temp' })
$alvos['Cache da internet do Windows'] = @($perfis | ForEach-Object { Join-Path $_.FullName 'AppData\Local\Microsoft\Windows\INetCache' })

$cache = @()
foreach ($u in $perfis) {
    $la = Join-Path $u.FullName 'AppData\Local'; $ra = Join-Path $u.FullName 'AppData\Roaming'
    # navegadores baseados no Chromium: cada perfil (Default, Profile 1...) tem as suas pastas de cache
    foreach ($ud in @("$la\Google\Chrome\User Data", "$la\Microsoft\Edge\User Data", "$la\BraveSoftware\Brave-Browser\User Data", "$la\Vivaldi\User Data")) {
        if (Test-Path -LiteralPath $ud) {
            foreach ($pf in Get-ChildItem -LiteralPath $ud -Directory -Force) {
                foreach ($c in @('Cache', 'Code Cache', 'GPUCache', 'Service Worker\CacheStorage', 'Service Worker\ScriptCache')) {
                    $x = Join-Path $pf.FullName $c; if (Test-Path -LiteralPath $x) { $cache += $x }
                }
            }
            foreach ($c in @('ShaderCache', 'GrShaderCache')) { $x = Join-Path $ud $c; if (Test-Path -LiteralPath $x) { $cache += $x } }
        }
    }
    foreach ($op in @("$la\Opera Software\Opera Stable", "$la\Opera Software\Opera GX Stable", "$ra\Opera Software\Opera Stable", "$ra\Opera Software\Opera GX Stable")) {
        foreach ($c in @('Cache', 'Code Cache', 'GPUCache')) { $x = Join-Path $op $c; if (Test-Path -LiteralPath $x) { $cache += $x } }
    }
    # Firefox: só a pasta cache2 de cada perfil
    foreach ($ff in @("$la\Mozilla\Firefox\Profiles", "$ra\Mozilla\Firefox\Profiles")) {
        if (Test-Path -LiteralPath $ff) {
            foreach ($pf in Get-ChildItem -LiteralPath $ff -Directory -Force) {
                foreach ($c in @('cache2', 'startupCache')) { $x = Join-Path $pf.FullName $c; if (Test-Path -LiteralPath $x) { $cache += $x } }
            }
        }
    }
}
$alvos['Cache dos navegadores'] = $cache

# ---- limpeza
$antesDisco = Livre
$total = 0
foreach ($nome in $alvos.Keys) {
    $pastas = @($alvos[$nome])
    Write-Host ('  ' + $nome.PadRight(32)) -NoNewline
    if ($pastas.Count -eq 0) { Write-Host 'nada encontrado' -ForegroundColor DarkGray; continue }
    $antes = Tamanho $pastas
    Limpar $pastas
    $depois = Tamanho $pastas
    $lib = [math]::Max(0, $antes - $depois); $total += $lib
    $resto = if ($depois -gt 1MB) { '   (' + (Legivel $depois) + ' em uso, ficou)' } else { '' }
    Write-Host ((Legivel $lib) + ' liberados' + $resto) -ForegroundColor Green
}
if ($lixeira) {
    Write-Host ('  ' + 'Lixeira'.PadRight(32)) -NoNewline
    Clear-RecycleBin -Force -ErrorAction SilentlyContinue
    Write-Host 'esvaziada' -ForegroundColor Green
}

# ---- resumo
$ganho = [math]::Max(0, (Livre) - $antesDisco)
Write-Host ''
Write-Host '  ----------------------------------------------' -ForegroundColor Cyan
Write-Host ('  Total liberado: ' + (Legivel ([math]::Max($total, $ganho)))) -ForegroundColor Cyan
Write-Host ('  Espaço livre no ' + $env:SystemDrive + ' agora: ' + (Legivel (Livre))) -ForegroundColor Cyan
Write-Host '  ----------------------------------------------' -ForegroundColor Cyan
Write-Host ''
Write-Host '  Arquivos em uso por programas abertos ficam: isso é normal.' -ForegroundColor DarkGray
Write-Host ''
Read-Host '  Pressione Enter para fechar'
