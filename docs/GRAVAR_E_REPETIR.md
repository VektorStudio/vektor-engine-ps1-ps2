# Gravar e repetir uma partida

Grave você jogando e depois repita a mesma partida **sem janela**, quantas vezes quiser:
- para achar engasgos (o gráfico mostra o custo de cada quadro);
- para conferir que uma mudança no jogo não mudou o resultado.

Ideia do *playtest-profiling* do PSoXide (GPL; aqui só a ideia, código próprio: `tape.c`, `TapeSession`, `vblank_chart.py`).

## Como usar

| Passo | No Studio (aba ▶ Jogar) | Pela linha de comando |
|---|---|---|
| 1. Gravar | **⏺ Gravar partida**: o DuckStation abre com o build de gravação. Jogue a partir da tela de início | `ps1cli fita gravar projects/MeuJogo` |
| 2. Parar | **⏹ Parar gravação**: a fita vai para `fitas/partida_AAAAMMDD_HHMMSS.fita` | `ps1cli fita parar projects/MeuJogo` |
| 3. Repetir | **🔁 Repetir sem janela**: confere o estado e abre o gráfico | `ps1cli fita repetir projects/MeuJogo [--fita arquivo] --json` |

O gráfico fica em `build/fita_grafico.html`:
- barras por parte do quadro (sala, jogador, inimigos, barra e o resto) e a GPU como linha;
- as linhas de **263** (1 VSync, 60 quadros/s) e **526** (30 quadros/s);
- o resumo: média, p50, p95, máximo e quadros acima de cada limite.

## Como a repetição sai igual

- **O que a fita guarda:** em cada volta do laço do jogo, os 8 bytes do controle e **quantos VSyncs passaram**.
- **O tempo:** na repetição, o jogo usa os VSyncs gravados, e não os medidos. Como o andar, a física e as animações andam por VSync, a lógica fica idêntica.
- **O ponto de partida:** a fita começa no primeiro quadro do laço, a tela de início. Nos builds de fita a abertura **não pode ser pulada**, então ela dura sempre o mesmo.
- **A conferência:** no fim da gravação, o jogo guarda na fita um resumo do estado: o quadro, a sala, a posição, o ângulo, a vida, a tela e os itens. Na repetição, no mesmo quadro, o resumo tem de ser **igual**. Se for, o jogo imprime `REPLAYTEST OK`; senão, `REPLAYTEST FAIL` com os dois valores.
- **Para parar:** o Studio escreve `parar` em `FITA.TXT` na pasta do PC (PCDrv, como na atualização ao vivo); o jogo confere a cada 30 quadros. Desde o P2 (30/10) a fita não enche: os trechos vão para o PC aos pedaços de 512 (6 KB de RAM, só no build de gravação).

## A fita 2 e a partida inteira (P2, 30/10)

- **A fita 2 (`PS1FITA2`):** o controle igual por vários quadros vira um trecho só (12 bytes com quantos quadros ele vale). A gravação escreve na pasta do PC aos pedaços de 512 trechos, então **não tem mais o limite de 100 s**: grave a partida inteira. A fita antiga (`PS1FITA1`) continua lendo do mesmo jeito.
- **A repetição pelo PC:** o build de repetição liga o PCDrv e lê a fita da pasta do PC aos pedaços (a partida inteira, de qualquer tamanho). Sem o PCDrv, ela lê do CD inteira (até 512 trechos: 6 KB de RAM).
- **A partida completa no gate:** grave uma vez a partida inteira do jogo, da tela de início até a tela do final (o ⏺ Gravar partida, jogando até o fim), e salve a fita como `fitas/partida_completa.fita` no projeto. O gate `partida --project <Jogo>` repete a fita inteira e confere três coisas: o jogo **chega à tela do final** (`PARTIDA final`), **no mesmo estado** da gravação (`REPLAYTEST OK`), e o **p95 de cada sala** fica no orçamento (o `linhas_quadro` do `certificacao.json`, P4, ou o do alvo de FPS). Sem a fita do jogo, o gate prova só a fita em pedaços (grava 7000 quadros no jogo de exemplo e repete do PC) e diz SKIP: SKIP não é aprovação.
- **Grave de novo** quando o roteiro, as salas ou a física mudarem (a repetição diverge e o `REPLAYTEST` acusa): a fita é a partida de referência do jogo.

## Limites

- **Só no emulador:** a gravação e a repetição usam o PCDrv (só no DuckStation), e os builds de fita não vão para um disco de verdade.
- **Tela de início:** a fita sempre começa nela. Não dá para gravar a partir do meio do jogo.
- **Divergência:** se o CD demorar diferente entre a gravação e a repetição (por exemplo, por outro emulador ou outra configuração), o estado pode divergir. O REPLAYTEST avisa.

## Modo demonstração (item 58, 23/10)

Uma fita também vira a **demonstração** do jogo, como nos jogos da época: com a tela de início parada, o jogo se joga
sozinho.

1. Grave uma partida com **⏺ Gravar partida** começando na tela de início (a demonstração toca a fita desde o primeiro
   quadro, então ela tem de apertar START e escolher "Novo jogo" como você fez). Até 60 s (3600 quadros).
2. Clique **🎞 Usar como demonstração** no ▶ Jogar: a última fita vai para `cd/DEMO.BIN`, e o próximo build a leva.
3. Na aba **🏁 Estrutura do jogo**, **🎞 Demonstração** escolhe quanto tempo parado na tela de início (10, 20, 30 ou 60 s;
   "Desligada" desliga). O padrão é 20 s; sem `DEMO.BIN` no disco, nada acontece.

Durante a demonstração, qualquer botão do controle volta para a tela de início; no fim da fita, também. O jogo volta ao
estado do começo (a tela de início, o jogador no lugar do boot) antes de tocar.

**O que é provado e o que não é:** o gate `fita` prova que o build normal lê o `DEMO.BIN` do disco e, tocando desde o
primeiro quadro, chega ao mesmo estado da gravação (`DEMOTEST`). A demonstração que começa depois de um tempo parado na
tela de início passa pela volta ao estado do começo, e um jogo com algo que muda sozinho na tela de início (um sorteio que
anda, uma música que muda o tempo) pode sair diferente da gravação: o jogo de exemplo não tem isso.

## Prova

- **Gate `fita`:** numa cópia limpa, o build de gravação roda no DuckStation (a esteira de testes joga) e grava a fita no quadro 600. A fita vai para o CD do build de repetição, que tem de dar **REPLAYTEST OK**, e o gráfico é gerado em `tools/verify/saida/fita_grafico.html`.
- **`TapeSessionTests`:** o cabeçalho (o mesmo do `tape.h`), a fita mais nova, o "parar" com um jogo de mentira, e nada de fita inventada quando o jogo não responde.
- **`test_vblank_chart.py`:** a leitura das linhas, o resumo e o HTML.
