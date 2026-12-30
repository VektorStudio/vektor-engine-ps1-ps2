# Retomada: a sessão do design do Studio (18/11/2026, parada geral)

Sessão: "skills designed" (a interface do Studio, os blocos DS/DSU, a regra 26 e a depuração pela rede do PS2).
Parou às 05h50 de 18/11, a pedido do usuário. Nenhum gate, build ou emulador desta sessão ficou rodando.

## O que estava fazendo

Dois trabalhos prontos e testados, esperando só o gate do `ps2` para o commit:

1. **DS3 parte 3 (o I7):** a fonte de código num recurso só (`FonteMono` no `App.axaml` e `Tema.FonteMono` no código), no
   lugar de 12 jeitos de escrever "Consolas" em 63 lugares. Só aparência; nenhuma função nova.
2. **RD1 a RD3, a depuração pela rede do PS2** (o usuário: "Sim os 4"), no 📡 Console da janela do PS2, sem mexer na engine:
   - RD1: a última foto da tela do console (a FOTO_*.PPM que a versão de teste grava no `host:` = `build/RELATORIO`);
   - RD2: os gráficos do console de verdade (FPS por sala, pior quadro, EE), lidos das linhas RELAT:FPS e CONTADORES;
   - RD3: o GDB dentro do Studio (ligar, pausar, continuar, um passo, ler memória por nome ou endereço, pontos de parada),
     pelo stub do ps2gdb em IP:12 e o `GdbRemoto`; o botão antigo virou "🐞 GDB no terminal".
   - RD4 (o teste no console com o usuário) ainda não começou.

## Commits desta sessão (todos no ramo `teste/claire-em-codigo`)

| Commit | O quê |
|---|---|
| `f7ff6b8e`, `c5ab64ca`, `edc768f6`, `ce0cc986`, `1c070e2b` | DSU8 a, b, c, d, e (a janela do PS1 em 7 etapas, o Game Director em abas, a Cena em grupos, o orçamento em gráficos, a barra de cima e os menus em português, a revisão das 35 sub-abas) |
| `1ca38d85` | DS3 parte 2, DSU3, DSU4 e DSU5 (abas largas) |
| `42ad6ba0` | DSU7: o orçamento do PS2 em gráficos |
| `3bcd4d8a` | Regra 26: `tools/atualizar_executaveis.py` e o gancho Stop no `.claude/settings.json` |

## Arquivos sem commit (todos meus, salvo o aviso)

- **DS3 I7:** `src/Ps1Engine.Studio/App.axaml`, `Temas/Tema.cs`, os 13 `.cs` com `Tema.FonteMono` (MainWindow.Cenas/Editor/Musicas,
  PerfilModeloWindow, UvEditorWindow, Views/AppCelularPainel, NosPanel, Ps2ControlesPanel, Ps2DepuradorPanel,
  Ps2EditorCodigoPanel, Ps2JogarPanel, RegrasDoJogoWindow) e os `.axaml` com `{StaticResource FonteMono}` (MainWindow e
  Views/*); `tests/Ps1Engine.Tests/TextoLegivelTests.cs` (o teste `AFonteDeMaquinaEUmaSo`).
- **RD1 a RD3:** `src/Ps1Engine.Core/Ps2/Ps2ConsoleAoVivo.cs` (novo), `Ps2Console.cs` (o `IniciarDepuracao` e o `Fechar`),
  `src/Ps1Engine.Studio/Views/Ps2ConsoleAoVivoPanel.cs` e `Ps2DepurarConsolePanel.cs` (novos), `Views/Ps2Window.axaml`
  (a aba `AbaConsole` com rolagem, a caixa "Com o relatório", o `ConsoleAoVivoHost`; também tem o I7),
  `Views/Ps2Window.Portados.cs`, `ViewModels/Ps2ProjetoViewModel.cs` (o `ConsoleRelatorio`, o `LigarDepuracaoNoConsole`,
  o `FecharDepuracao`); `tests/Ps2Engine.Tests/Ps2ConsoleAoVivoTests.cs` e `Ps2DepurarConsoleTests.cs` (novos);
  `docs/ps2/TESTE_NO_CONSOLE.md`.
- **Fila e mapa:** `docs/FILA_MEGAPROMPT_2026-11-10.md` (a linha do DS3 parte 3; os itens RD1 a RD4 na seção 3 e o estado
  na seção 4) e `docs/ps2/MAPA_DA_ENGINE_PS2.md` (a linha do 📡 Console). **Cuidado:** os dois têm linhas de outras sessões
  sem commit (na fila, o AQ9 e o AQ12 do mar; no mapa, a linha do `fisica`). No commit, entrar só com as minhas linhas
  (montar o índice a partir do HEAD, como foi feito nos commits anteriores).
- **`CLAUDE.md`:** a regra 26 escrita no fim. Fica sem commit de propósito: o arquivo tem as regras 14 a 24 do usuário,
  que nunca foram commitadas; commitar é decisão dele.
- `tools/bin/pendrive_ps2link/APPS/PS2LINK/` (fora do git): o ps2link com o IP 192.0.2.80 (máscara 255.255.255.0, gateway
  192.0.2.1, a rede do PC) e o `title.cfg`, pronto para o pendrive.

## Os gates

- DS3 I7 sozinho (04h55): dotnet 1284/1284; ps2: 572/580, com as 8 falhas de outras sessões (7 pelo `fisica.c` da sessão do
  Three.js, que não compila: `-Werror=double-promotion` nas linhas 344 e 359; 1 pelo `relatorio.c` que faltava nas demos,
  já corrigido pela sessão do Ponto Morto em `ac76c8a7`); docs ok.
- DS3 I7 + RD (05h20): dotnet 1283/1284 (o `SpriteRender3dTests...RenderedByBlender` caiu e passa sozinho: o Blender estava
  ocupado); a rodada do `ps2` não chegou a terminar (uma parou cedo, a outra parei agora na parada geral).
- Testes do RD rodados à parte: `Ps2ConsoleAoVivoTests` (3), `Ps2DepurarConsoleTests` (2) e os do Ps2Studio: 14 de 14.

## O próximo passo exato

1. Rodar `python tools/verify/verify.py dotnet ps2 docs`. Se o `fisica.c` ainda não compilar, os testes que compilam a
   engine caem por ele: conferir que as falhas são só essas e que os testes do RD e do Studio passam.
2. Um commit só com o DS3 I7 e o RD1 a RD3 (os dois mexem no `Ps2Window.axaml`), pelos caminhos acima; a fila e o mapa do
   PS2 com só as minhas linhas no índice.
3. Rodar `python tools/atualizar_executaveis.py` (regra 26) e dizer ao usuário a data dos executáveis.
4. Depois: o RD4 com o usuário no console.

## O que espera o usuário

- **RD4, o teste no console:** copiar `tools/bin/pendrive_ps2link/APPS/PS2LINK` para a pasta `APPS` do pendrive, ligar o
  cabo do PS2 no switch (que vai ao roteador 192.0.2.1), abrir "PS2LINK (depurar pela rede)" pela aba Apps do OPL e avisar.
- **DS4:** manter os emojis dos botões ou trocar por ícones de traço.
- **A captura de vídeo e de som do nosso jogo pelo cabo** (poucos quadros por segundo e o som da engine): o usuário
  perguntou; foi explicado que é possível no nosso jogo, mexe na engine (congelada até o piloto) e pede a análise da regra 1
  antes. Não entrou na fila ainda.
- **Commitar o `CLAUDE.md`** (as regras 14 a 26), se ele quiser.
- **O `fisica.c` da sessão do Three.js**, que quebra o gate do `ps2`: decidir quem corrige.
- Depois do design: o resto do DS3 (I4, I5, I6, I8, I9, I10) e do DSU5, e a fila guardada (seção 3b da fila: P07, P08, o
  piloto de PS2, o bloco AG).
