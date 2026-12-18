# OmniTune — instruções para o Claude

Otimizador e limpador do Windows para o **PC pessoal** do Lucas, com uma **versão web de diagnóstico**.
Programa irmão do **OmniAdmin** (ferramenta de suporte de TI dele): mesma base técnica, mesma identidade visual,
mas **100% local** — sem rede corporativa, sem AD, sem GLPI.

Inspiração: o *WinUtil* do Chris Titus Tech ("ctt tools"), com interface moderna e tudo em português.

---

## 1. Como trabalhar comigo

- **Fale sempre em português do Brasil** (conversa, interface, comentários no código, commits).
- **Entregue pronto**: compile, rode e confira antes de dizer que terminou. Se algo não deu para testar, diga exatamente o quê.
- **Cada alteração vai para o GitHub** (`https://github.com/sssandoval/omnitune`, branch `main`), com a versão aumentada.
- **Releases só quando eu pedir** ("sobe para as releases"). Alterações comuns vão só para o código.
- **Versões**: `1.0`, `1.0.1`, `1.0.2`... cada alteração soma no último número; cada release pedida sobe para `1.1`, `1.2`...
  A versão fica numa constante (`App.Versao`) e aparece na interface.
- **Nunca rode limpeza ou otimização de verdade no meu PC sem eu confirmar.** Para testar, use o modo simulação
  (`OmniTune.exe --simular`), que faz a análise e mostra o que *faria*, sem apagar nem mudar nada.
- Antes de algo que eu não consigo desfazer, pare e pergunte.

### PC onde vou usar e testar
i5-11400F, 16 GB DDR4, placa-mãe H510, **Radeon RX 6400 (AMD)**, monitor 1080p **165 Hz**, uso para jogos.
Então: os caches de shader da **AMD** são prioridade, a animação da interface deve acompanhar a taxa do monitor
(o OmniAdmin já faz isso, ver `Programa.cs`), e o modo jogo é um recurso importante.

---

## 2. Regras técnicas (obrigatórias)

- **WPF + C#**, **.NET Framework 4.8** (já vem no Windows). Nada de .NET 6/8, NuGet, npm ou instalador.
- **C# 5**: compila com o `csc.exe` do próprio Windows
  (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`), que só entende C# 5. Então **não use**:
  `?.`, `??=`, `$"..."` (interpolação), `nameof`, expressões `=>` em propriedades/métodos, `out var`, tuplas `(a, b)`,
  `using static`, inicializadores de propriedade automática, pattern matching, `switch` com padrões, funções locais.
  Use `string.Format`/concatenação, `Tuple.Create`, `if (x != null)`.
- **Um `.exe` só**: XAML, ícones e a página web vão como recursos embutidos (`/resource:`), como no OmniAdmin.
- **Administrador**: `res/app.manifest` com `requireAdministrator` (limpeza do Windows e ajustes precisam).
- **Compilação**: `build.cmd` (adaptado de `referencia/scripts/Compilar OmniAdmin.cmd`) e
  `Abrir sem exe.cmd` (roda direto do código, para quando o antivírus implicar com o .exe).
- Interface **toda em português**, textos curtos e claros, sem jargão. Ícones: fonte *Segoe Fluent Icons* / *Segoe MDL2 Assets*.
- Toda operação demorada roda **fora da thread da interface**, com barra de progresso e botão de cancelar.

---

## 3. Reaproveitar o OmniAdmin

O OmniAdmin está no repositório **privado** `sssandoval/OmniAdmin`. Se eu der acesso, consulte; senão, use o que está em
`referencia/` (cópia só das partes genéricas, **não compila sozinha** — é para ler e adaptar).

> ⚠️ **Este repositório é PÚBLICO.** Nunca copie para cá nada do trabalho: endereços internos, GLPI, AD, nomes de PCs
> ou usuários, caminhos do hospital, scripts de cadastro (Pixeon, Guardião etc.), chaves de API.

| Arquivo em `referencia/` | O que aproveitar |
|---|---|
| `omniadmin/Kit.cs` | Componentes da interface: cartões, botões com ícone, campos, interruptores, linhas, rótulos, diálogos. **Base de toda a UI.** |
| `omniadmin/Tema.cs` | Temas prontos, claro/escuro automático, fundo acrílico ou sólido, cor de destaque. |
| `omniadmin/Base.cs` | `App` (versão, pasta de dados, log), `Config` (JSON em `%APPDATA%`), `Ui`, `Dialogo`, `Tarefa.Rodar` (tarefa em segundo plano + volta na UI), início com o Windows. **Tire tudo que for GLPI/AD/voz/chat.** |
| `omniadmin/Programa.cs` | `Main`, taxa do monitor (`TaxaDoMonitor`) para animações fluidas em 144/165 Hz, tratamento de erros. |
| `omniadmin/PaginaOtimizar.cs` | Página de otimização que já existe (ponto de partida dos ajustes de desempenho). |
| `omniadmin/PaginaDisco.cs` + `Scanner.cs` | **Analisador de espaço em disco** (maiores pastas e arquivos, ordenar por maior/menor). Já foi portado do OmniTune antigo. |
| `omniadmin/AcoesTrechos.cs` | Informações do PC via WMI (`Info`), liberar RAM (`EmptyWorkingSet` + cache em espera), processos, serviços, programas instalados e a **classe `Limpeza`** (apaga conteúdo de pasta pulando arquivos em uso, sem seguir junções, com log). No OmniTune, só o PC local. |
| `omniadmin/Visual.cs` | Avatares e papel de parede (opcional, só se for útil). |
| `scripts/Compilar OmniAdmin.cmd` | Como compilar com o `csc` do Windows, referências do WPF e recursos embutidos. |
| `scripts/Limpeza do PC.cmd` | Script que já uso: temporários + cache de navegadores de todos os perfis, sem tocar em senhas/histórico/cookies. Bom mapa de caminhos. |
| `scripts/app.manifest` | Manifesto (DPI, Windows 10/11). Trocar para `requireAdministrator`. |

---

## 4. Estrutura do projeto

```
CLAUDE.md
README.md
build.cmd                 compila o OmniTune.exe
Abrir sem exe.cmd         roda sem gerar .exe
src/                      código C# (WPF)
res/                      app.manifest, ícone, XAML
web/                      painel web de diagnóstico (HTML/CSS/JS puro, um arquivo só se possível)
docs/                     visualizador de relatórios para o GitHub Pages (cópia do web/ em modo "abrir relatório")
coletor/Diagnostico.cmd   coletor de diagnóstico para PCs SEM o OmniTune (gera o mesmo JSON)
referencia/               código do OmniAdmin para consulta (não compila; não entra no build)
.github/workflows/        build e release
```

---

## 5. Funcionalidades (por fase)

Faça uma fase de cada vez, me mostrando o resultado antes de passar para a próxima.

### Fase 0 — Base
- Janela principal com **menu lateral** (Início, Limpeza, Desempenho, Inicialização, Jogos, Disco, Reparos, Diagnóstico, Histórico, Ajustes).
- Tema e visual do OmniAdmin (`Kit`, `Tema`), animações na taxa do monitor.
- `Config` em `%APPDATA%\OmniTune\config.json`; log em `%APPDATA%\OmniTune\logs`.
- Flag `--simular`.
- `build.cmd` funcionando + workflow do GitHub Actions (`windows-latest`, roda `build.cmd`) que, quando o commit
  tiver `[release]`, cria a release com o `OmniTune.exe` e um `.zip` do código.

### Fase 1 — Início e Limpeza
**Início**: resumo do PC (Windows e build, CPU, RAM, GPU, discos com espaço livre, tempo ligado), uso de CPU/RAM ao vivo,
nota de "saúde" simples e atalhos: *Limpeza rápida*, *Liberar RAM*, *Modo jogo*.

**Limpeza** — sempre em 3 passos: **Analisar → revisar (caixas marcáveis com o tamanho de cada item) → Limpar**.
Mostra quanto liberou por item e no total. Arquivos em uso são pulados e contados.

| Item | Caminhos / como | Padrão |
|---|---|---|
| Temporários do usuário e do Windows | `%TEMP%`, `C:\Windows\Temp`, Temp de todos os perfis | marcado |
| Cache dos navegadores | Chrome, Edge, Brave, Vivaldi, Opera/GX: `Cache`, `Code Cache`, `GPUCache`, `Service Worker\CacheStorage` e `ScriptCache` de cada perfil; `ShaderCache`/`GrShaderCache`; Firefox: `cache2`, `startupCache`. **Nunca** cookies, histórico, senhas, favoritos, extensões. | marcado |
| Cache de shader da GPU | `%LOCALAPPDATA%\D3DSCache`; AMD: `%LOCALAPPDATA%\AMD\DxCache`, `DxcCache`, `GLCache`, `VkCache`; NVIDIA: `NVIDIA\DXCache`, `GLCache`, `%LOCALAPPDATA%Low\NVIDIA\PerDriverVersion\DXCache` | marcado (avisar que o 1º carregamento de jogos fica mais lento) |
| Cache do Windows Update | `C:\Windows\SoftwareDistribution\Download` (parar `wuauserv` e `bits` antes, religar depois) | marcado |
| Otimização de entrega | `C:\Windows\SoftwareDistribution\DeliveryOptimization` ou `Delete-DeliveryOptimizationCache` | marcado |
| Relatórios de erro e dumps | `C:\ProgramData\Microsoft\Windows\WER\ReportArchive` e `ReportQueue`, `%LOCALAPPDATA%\CrashDumps`, `C:\Windows\Minidump`, `C:\Windows\MEMORY.DMP` | marcado |
| Miniaturas e ícones | `%LOCALAPPDATA%\Microsoft\Windows\Explorer\thumbcache_*.db` e `iconcache_*.db` (reiniciar o Explorer) | desmarcado |
| Logs antigos | `C:\Windows\Logs\CBS\*.log` antigos, `C:\Windows\Temp\*.log`, `C:\Windows\Panther` só arquivos `.log` | desmarcado |
| Prefetch | `C:\Windows\Prefetch` | desmarcado (explicar que o Windows recria e pode deixar a 1ª abertura mais lenta) |
| Lixeira | `Clear-RecycleBin` / `SHEmptyRecycleBin` | desmarcado |
| Limpeza de componentes do Windows | `DISM /Online /Cleanup-Image /StartComponentCleanup` (demora, mostra progresso) | desmarcado |
| Windows.old / instalação anterior | só se existir; avisar que **impede voltar** para a versão anterior | desmarcado, pedir confirmação extra |

- **Limpeza agendada** (opcional): tarefa no Agendador do Windows que roda os itens "seguros" toda semana.
- **Arquivos grandes e duplicados** (depois): lista dos maiores arquivos e busca de duplicados por tamanho + hash,
  sempre mandando para a Lixeira, nunca apagando direto.

### Fase 2 — Desempenho, Inicialização e Jogos
**Regra de ouro dos ajustes**: cada ajuste
1. mostra **o que faz, o ganho esperado e o risco** em linguagem simples;
2. **guarda o valor anterior** antes de mudar (em `%APPDATA%\OmniTune\historico.json`);
3. tem **Desfazer** individual, e existe um **Desfazer tudo**;
4. cria um **ponto de restauração** antes do primeiro ajuste da sessão (`Checkpoint-Computer` / WMI `SystemRestore`),
   avisando se a Proteção do Sistema estiver desligada.

**Confira cada chave e comando na versão do Windows do PC (10 ou 11) antes de aplicar.** Se não tiver certeza, não aplique.

Ajustes previstos (todos opcionais, com predefinições *Recomendado* e *Máximo desempenho*):
- **Plano de energia**: Alto desempenho / Desempenho máximo (`powercfg -duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61`), voltando ao anterior no Desfazer.
- **Efeitos visuais** para desempenho (mantendo fonte suavizada e miniaturas).
- **Modo de Jogo do Windows** ligado; **gravação em segundo plano do Xbox Game Bar** desligada.
- **Agendamento de GPU acelerado por hardware (HAGS)**: mostrar o estado e permitir ligar, avisando que precisa reiniciar.
- **Apps em segundo plano** e **telemetria** (serviço `DiagTrack` em manual, nível mínimo permitido pela edição).
- **Serviços**: lista **conservadora** que pode ir para *Manual* (nunca *Desativado* por padrão): `DiagTrack`, `dmwappushservice`,
  `MapsBroker`, `RetailDemo`, `Fax`. Tudo com o tipo anterior guardado. **Não mexer** em serviços do Xbox (ele joga),
  Windows Update, Defender, áudio, rede, impressão.
- **Hibernação** (libera o `hiberfil.sys`; avisar que desliga a Inicialização rápida).
- **Liberar RAM** agora (do OmniAdmin).
- **Não fazer** por padrão: "tweaks milagrosos" de rede (TCP, Nagle), desligar Defender, desligar Windows Update,
  remover apps do sistema, editar `bcdedit`. Se um dia entrar algo assim, só com explicação e opt-in explícito.

**Inicialização**: lista do que abre com o Windows (chaves `Run` do usuário e da máquina, pasta Inicializar, tarefas de logon),
com editor, impacto estimado e **ativar/desativar como o Gerenciador de Tarefas faz** (`...\Explorer\StartupApproved\Run`,
primeiro byte `0x02` = ativado, `0x03` = desativado), sem apagar a entrada.

**Modo jogo** (botão no Início e atalho de teclado): ao ativar → plano Desempenho máximo, libera RAM, fecha uma lista de
programas que **eu escolho** (ex.: navegador, Discord, atualizadores), opcionalmente pausa a indexação. Ao desativar → volta tudo como estava.

### Fase 3 — Reparos e manutenção
Botões com explicação e saída ao vivo: `sfc /scannow`, `DISM /Online /Cleanup-Image /RestoreHealth`,
reparo de rede (limpar DNS, renovar IP, reset de Winsock — avisar que pede reinício), reiniciar o Explorer,
limpar fila de impressão, verificar disco (`chkdsk` agendado), restaurar ícones e miniaturas.

### Fase 4 — Diagnóstico web
Objetivo: ver a saúde do PC num **painel no navegador** e gerar um **relatório** que dá para abrir em qualquer lugar.

**4.1 Servidor local dentro do OmniTune.exe**
- `HttpListener` em `http://localhost:<porta>/` (só localhost, nunca na rede), com um token aleatório na URL.
- Botão "Abrir diagnóstico no navegador" no OmniTune.
- API em JSON:
  `/api/resumo`, `/api/sistema`, `/api/desempenho` (CPU/RAM/disco ao vivo), `/api/discos`, `/api/saude-discos`,
  `/api/processos`, `/api/inicializacao`, `/api/programas`, `/api/servicos`, `/api/drivers`, `/api/eventos`,
  `/api/rede`, `/api/seguranca`, `/api/atualizacoes`, `/api/bateria`, `/api/relatorio` (tudo junto).
- **Somente leitura**: o painel web não apaga nem muda nada. Ações ficam no app.

**4.2 O que o diagnóstico verifica** (com um veredito simples por item: ok / atenção / problema e o que fazer):
- Sistema: Windows, build, ativação, tempo ligado, último desligamento inesperado.
- Hardware: CPU, RAM (pentes, velocidade, uso), GPU e versão do driver, placa-mãe, BIOS.
- **Discos**: espaço livre, saúde (`MSFT_PhysicalDisk` em `root\Microsoft\Windows\Storage`: `HealthStatus`, `MediaType`;
  previsão de falha `MSStorageDriver_FailurePredictStatus`), SSD x HD.
- **Erros recentes** (Visualizador de Eventos, últimos 7 dias): telas azuis / BugCheck, `Kernel-Power 41`
  (desligamento inesperado), WHEA (hardware), falhas de disco e de driver.
- **Drivers com problema**: `Win32_PnPEntity` com `ConfigManagerErrorCode <> 0`.
- Inicialização pesada, programas que mais usam CPU/RAM agora.
- **Segurança**: antivírus ativo e atualizado (`root\SecurityCenter2`), firewall, últimas atualizações do Windows.
- **Rede**: adaptadores, IP, gateway, DNS, ping ao gateway e a um DNS público, velocidade do link.
- Temperatura: só se der para ler com confiança (`MSAcpi_ThermalZoneTemperature` costuma falhar); se não der, dizer que não está disponível.
- Bateria (notebook): capacidade atual x de fábrica (`powercfg /batteryreport`).

**4.3 Painel web (`web/`)**
- HTML + CSS + JavaScript puros, sem build e sem biblioteca externa (funciona offline), embutido no .exe.
- Visual alinhado ao OmniAdmin/OmniTune (mesmas cores e cara), claro/escuro, responsivo.
- Seções: Resumo com nota de saúde → cada área com cartões, gráficos simples (SVG/canvas próprios) e a lista do que fazer.
- Botões: **Exportar relatório (HTML único)** e **Exportar JSON**.

**4.4 Relatório e coletor para outros PCs**
- `coletor/Diagnostico.cmd`: um arquivo só (PowerShell embutido, como `referencia/scripts/Limpeza do PC.cmd`), que coleta
  o **mesmo JSON** do `/api/relatorio` em PCs **sem** o OmniTune e salva ao lado. Somente leitura.
- `docs/`: o mesmo painel em modo "abrir relatório", publicado no **GitHub Pages**. A pessoa abre o site e escolhe o JSON;
  **tudo é lido no navegador**, nada é enviado para servidor nenhum.
- Avisar no relatório que ele contém nome do PC e do usuário.

---

## 6. Padrões de qualidade

- **Segurança antes de tudo**: só apagar dentro dos caminhos listados; nunca seguir junções/links; nunca apagar a pasta raiz,
  só o conteúdo; nunca tocar em `Documents`, `Desktop`, `Downloads`, `Pictures`, dados de jogos ou saves.
- Mensagens de erro em português, dizendo o que aconteceu e o que fazer.
- Tudo que muda o sistema entra no **Histórico** (o que, quando, valor anterior, botão Desfazer).
- Testes: para cada função de limpeza, um teste no modo `--simular` que lista os caminhos e tamanhos; para cada ajuste,
  ler o estado atual corretamente antes de mudar.
- Código organizado por área (`Limpeza.cs`, `Ajustes.cs`, `Inicializacao.cs`, `ModoJogo.cs`, `Diagnostico.cs`,
  `ServidorWeb.cs`...), comentários curtos em português explicando o *porquê*.

## 7. Definição de pronto (para cada entrega)
1. Compila com `build.cmd` (C# 5) sem erros.
2. Rodei e conferi na interface; testei a parte que mexe no sistema em `--simular` (e de verdade só com meu ok).
3. Versão aumentada e commit enviado para o GitHub.
4. Me disse em poucas linhas o que mudou, onde fica e o que não deu para testar.
