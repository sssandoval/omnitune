# OmniTune

Otimizador e limpador do Windows, com painel web de diagnóstico do PC. Tudo local e em português.

- **Limpeza**: temporários, cache de navegadores e de GPU, cache do Windows Update, relatórios de erro e mais, sempre com análise antes.
- **Desempenho**: plano de energia, efeitos visuais, inicialização, serviços e modo jogo, com histórico e desfazer.
- **Disco**: maiores pastas e arquivos, e busca de duplicados. O que você escolher vai sempre para a Lixeira.
- **Diagnóstico web**: painel no navegador e relatório exportável; coletor para PCs sem o OmniTune.

Feito em WPF/.NET Framework 4.8 (C# 5), compila com o `csc` que já vem no Windows: sem instalar nada.

## Como usar

- **Baixar pronto**: pegue o `OmniTune.exe` em [Releases](https://github.com/sssandoval/omnitune/releases/latest). Não precisa instalar.
- **Compilar**: rode `build.cmd`. Ele cria o `OmniTune.exe` na mesma pasta.
- **Abrir sem .exe**: rode `Abrir sem exe.cmd` (compila na memória).
- **Simulação**: `OmniTune.exe --simular` mostra o que seria feito, sem apagar nem mudar nada.

## Diagnóstico

- **Com o OmniTune**: Diagnóstico, *Abrir diagnóstico no navegador*. O painel só lê, só funciona neste PC e usa um endereço secreto que muda a cada vez.
- **Sem o OmniTune**: leve o [`coletor/Diagnostico.cmd`](coletor/Diagnostico.cmd) para o outro PC e abra. Ele salva um `.json` ao lado, sem mudar nada.
- **Abrir um relatório**: abra o `docs/index.html` no navegador e escolha o `.json`. Tudo é lido ali mesmo, nada é enviado.

O relatório contém o nome do PC, o do usuário e os programas instalados: confira antes de enviar a alguém.

O `build.cmd` gera o `coletor/Diagnostico.cmd` (a partir de `src/Diagnostico.cs`) e o `docs/index.html` (cópia de `web/index.html`). Não edite os gerados.

As configurações e os registros ficam em `%APPDATA%\OmniTune`.
> Em desenvolvimento. Veja o plano em [`CLAUDE.md`](CLAUDE.md).
