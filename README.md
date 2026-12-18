# OmniTune

Otimizador e limpador do Windows, com painel web de diagnóstico do PC. Tudo local e em português.

- **Limpeza**: temporários, cache de navegadores e de GPU, cache do Windows Update, relatórios de erro e mais, sempre com análise antes.
- **Desempenho**: plano de energia, efeitos visuais, inicialização, serviços e modo jogo, com histórico e desfazer.
- **Disco**: analisador das maiores pastas e arquivos.
- **Diagnóstico web**: painel no navegador e relatório exportável; coletor para PCs sem o OmniTune.

Feito em WPF/.NET Framework 4.8 (C# 5), compila com o `csc` que já vem no Windows: sem instalar nada.

## Como usar

- **Compilar**: rode `build.cmd`. Ele cria o `OmniTune.exe` na mesma pasta.
- **Abrir sem .exe**: rode `Abrir sem exe.cmd` (compila na memória).
- **Simulação**: `OmniTune.exe --simular` mostra o que seria feito, sem apagar nem mudar nada.

As configurações e os registros ficam em `%APPDATA%\OmniTune`.
> Em desenvolvimento. Veja o plano em [`CLAUDE.md`](CLAUDE.md).
