# Jogar dentro do Studio (aba ▶ Jogar)

Jogue e teste o jogo sem sair do Studio. Ideia do "jogar e testar dentro do editor" do PSoXide; código próprio.

## O que a aba faz

| Botão | O que acontece |
|---|---|
| **▶ Jogar** | Grava o que está nos editores, compila no modo ao vivo e abre o DuckStation **dentro da aba** (no Windows). Em outro sistema, ele abre numa janela própria |
| **⏹ Parar** | Fecha o emulador e devolve a configuração dele |
| **↻ Atualizar (F6)** | Manda a sala, as texturas e os scripts para o jogo sem reiniciar (ver [ATUALIZACAO_AO_VIVO.md](ATUALIZACAO_AO_VIVO.md)) |
| **⏺ Gravar partida / ⏹ Parar gravação** | Grava a partida numa fita em `fitas/` (ver [GRAVAR_E_REPETIR.md](GRAVAR_E_REPETIR.md)) |
| **🔁 Repetir sem janela / 📈 Gráfico** | Repete a última fita, confere o estado (REPLAYTEST) e abre o gráfico do custo por quadro |

À direita, **Autotestes ao vivo**: cada linha que o jogo imprime (`PS1ENGINE:...`) aparece em tempo real, com a contagem de testes ✔ OK e ✖ FAIL.

## Como funciona

- **O emulador:** o DuckStation que **você instalou**, aberto com `-nogui`, mostra só a tela do jogo. O Studio acha essa janela pelo processo, tira a borda e a encaixa na aba (`Play/NativeWindows`, API do Windows). O emulador **não é modificado nem distribuído** com o Studio, então a licença dele não é afetada.
- **Ao trocar de aba:** o jogo é desencaixado e escondido, e continua rodando. Ao voltar, é encaixado de novo. Sem isso, o Windows fecharia o emulador junto com a janela da aba.
- **A lista:** vem do log do DuckStation (`duckstation.log`), lido a cada 0,5 s (`EmulatorLog`). O emulador recria o log a cada vez que abre, e a leitura percebe isso.
- **A sessão:** é a mesma do "🔴 Ao vivo", então o F6 e o botão da barra funcionam igual.

## Prova

- **`EmbedEmulatorTests`:** abre o DuckStation de verdade com o disco do MeuJogoPS1 e encaixa a tela do jogo numa janela nativa. Confere que ela virou filha da janela, que o emulador continua rodando e que chegam pelo menos 20 linhas do jogo **depois** do encaixe.
- **`PlayViewModelTests.PlayBuildsOpensTheEmulatorAndTheGameTalksToTheTab`:** dentro do Studio, ▶ Jogar compila, abre o emulador e as linhas do jogo chegam na lista da aba; ⏹ Parar fecha tudo. Leva cerca de 1,5 min.
- **`PlayViewModelTests` (os outros):** com um emulador de mentira, testam:
  - os botões ligando e desligando na hora certa;
  - o F6;
  - os autotestes contados;
  - a gravação parada com e sem fita;
  - a repetição sem fita e com o gráfico;
  - o emulador fechado por fora;
  - a aba na janela.

## Limites

- **Só Windows:** o encaixe usa a API do Windows. Em outro sistema, o jogo abre numa janela própria.
- **Janela do sistema:** a tela do jogo é uma janela à parte, então os menus do Studio não ficam por cima dela.
