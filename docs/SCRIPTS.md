# Scripts do jogo (VM de eventos)

O comportamento das salas (mensagens, sons, flags, itens, telas) pode vir de um arquivo de texto do projeto, **`eventos.ps1s`**, em vez de código C.

O Studio (aba **📜 Scripts**) e o build compilam esse arquivo para **bytecode** (`src/scripts_data.c`). Uma **VM** pequena no jogo (`script_vm.c`) roda o bytecode:
- **fila de eventos:** FIFO, até 16 eventos;
- **linhas cooperativas:** até 4 ao mesmo tempo; cada uma roda até esperar ou acabar;
- **limite por quadro:** no máximo 64 instruções por linha, para um laço errado não travar o jogo.

## A linguagem

Uma linha por comando; `#` começa um comentário; textos vão entre aspas. Cada `quando` começa um evento e vai até o próximo `quando`.

| Evento | Quando acontece |
|---|---|
| `quando inicio` | novo jogo |
| `quando entrar_sala N` | o jogador entra na sala N |
| `quando pegar_item N` | o jogador pega o item N |
| `quando inimigo_morto` | qualquer inimigo morre |
| `quando interagir N` | o jogador usa a interação N da sala (1 = a primeira), em qualquer sala |
| `quando interagir SALA N` | a interação N só da sala SALA (25/10: o quadro de fusíveis do corredor não dispara com a 1ª interação de outra sala) |
| `quando sinal N` | outro script fez `emitir N` |

Sem número, ou com 0, vale para qualquer valor.

| Comando | O que faz |
|---|---|
| `mensagem "linha 1" \| "linha 2"` | caixa de mensagem (até 3 linhas); o script espera ela fechar. No texto (F42): `\c[vermelho]` troca a cor até o fim da linha (padrao, vermelho, verde, azul, amarelo, ciano, cinza, laranja), `\p[300]` pausa 300 ms, `\s[3]` muda a velocidade (1 a 4: 15, 30, 60 ou 120 letras/s), `\b[X]` mostra `[X]`; a vírgula e o ponto seguram o texto um pouco |
| `escolha N "opção 1" \| "opção 2" [\| "opção 3"]` | a caixa com 2 ou 3 opções (cima e baixo trocam, "Interagir" escolhe); a escolha k liga a flag N + k − 1, que o `se_flag` testa |
| `retrato A [Q]` / `retrato nenhum` | o retrato das mensagens seguintes: o quadro Q (0 se faltar) do atlas de sprites A (1 a 8, a ordem do `sprites.json`), em cima da caixa, à esquerda, até mudar |
| `salvar` | o autosave (EF58): grava o jogo no Slot 0 do cartão, como o atalho de salvar (a sala, a posição, a vida, os itens e as flags); no `quando entrar_sala N` é o autosave da sala, no `quando entrar_area` é o ponto de salvar. Espera o fade da sala acabar |
| `som ID` | toca um som da aba Sons, ou um susto |
| `musica N` | troca a música (faixa N; 0 para) |
| `esperar N` | espera N quadros (60 = 1 s) |
| `escurecer N` / `clarear N` | a tela vai ao preto, ou volta, em N quadros |
| `ligar_flag N` / `desligar_flag N` | flags 1 a 255 (vão no save: as 1 a 32 no registro do jogo, as outras no bloco "FLG2"; 30/10). O nascer de um inimigo pela flag (o perfil do personagem) continua de 1 a 32 |
| `se_flag N` / `se_item N` ... `senao` ... `fim` | condição |
| `dar_item N` / `tirar_item N` | itens 1 a 16 |
| `dar_item N Q` | soma Q (1 a 255) à quantidade do item N no inventário e liga o item (25/10: a caixa com 12 balas). Com a munição do `game_flow.json` (`ammoItem`), cada tiro gasta 1 e, sem nenhuma, o tiro não sai (toca o som `VAZIO`, se o jogo tiver); acabando, o `se_item` passa a dizer que não tem |
| `emitir N` | dispara `quando sinal N` |
| `ferir N` | tira N (1 a 255) da vida do jogador na hora (25/10: o tempo da fuga que acaba). Com a vida a zero, o jogador morre e vem o "Fim de jogo" |
| `matar_inimigos` | todos os inimigos vivos da sala morrem (25/10: a explosão da caldeira; o "uma vez só" conta como vencido) |
| `final N` | o texto do final que vale quando o jogador chegar à área do final: 0 = o do roteiro, 1 a 3 = os outros finais (`otherEndings` do `game_flow.json`; 25/10, os 3 finais do Hollow Creek) |
| `terminar` | vai para a tela do final agora (com o texto escolhido pelo `final`), sem a área do final (25/10: o tempo da fuga que acaba) |
| `curar N` | soma N (1 a 255) à vida do jogador, até a vida cheia (25/10: o kit de primeiros socorros) |
| `cena ID` | toca uma cena (cutscene) |
| `teleportar X Z` | põe o jogador em X, Z (metros) |
| `tremer N` | treme a câmera: soma N % de trauma (1 a 100; 100 = o golpe que mata), que cai em 1 s; a força vem do roteiro ("tremor da câmera") |
| `esconder "Nome"` / `mostrar "Nome"` | a entidade (objeto solto) com esse nome no Viewport some ou volta, com a colisão dela; com o número da sala antes do nome (`esconder 3 "Porta"`), a de outra sala; sem ele, a sala onde o jogador está |
| `girar "Nome" graus quadros` | gira a entidade em volta do eixo de pé, aos poucos (`girar "Portão" 90 60`: 90 graus em 1 s); a sala também pode vir antes do nome. A colisão não gira: para abrir passagem, `esconder` a caixa que fecha |
| `apagar_luz N` / `acender_luz N` | a luz pontual N (1 a 4, a ordem do painel da sala) da sala atual; `apagar_luz 3 2` = a luz 2 da sala 3. A luz pronta do cenário é refeita na hora |
| `expressao "nome"` | o rosto do jogador troca para a expressão com esse nome (o rosto com textura do 🧍 Editor de personagem, DT-233); sem o rosto ou sem a expressão, nada muda e o TTY avisa |
| `pele "Personagem" "variação"` | a pele (o corpo com textura) do personagem troca para a variação com esse nome (`corpoVariantes` no perfil: a máscara arrancada, a roupa queimada); `pele "Personagem" ""` volta a original. Uma variação de cada vez no jogo; o jogo novo e o carregar voltam todas. Sem a variação, ou com a pele ainda fora da VRAM (o personagem não está na sala), nada muda e o TTY avisa |
| `queimar_inimigos [segundos]` | os inimigos vivos da sala pegam fogo: se debatem no lugar (o clipe "queimar" do personagem, ou o "ser atingido" de novo e de novo), não atacam, o corpo vai escurecendo até o carvão e as línguas de fogo sobem dele; no fim do tempo (1 a 60 s; 4 se faltar) morrem (o "morrer") e as brasas ficam 3 s. Autoteste: `FOGOTEST` |
| `virar_sprite N graus` | o sprite N da sala (a ordem no `"sprites"` do `rooms.json`, de 1 em diante) passa a olhar para os graus (0 = +Z, 90 = +X): num sprite de 8 direções, a direção desenhada muda (DT-340); sem esse sprite na sala, o TTY avisa |
| `relampago quadros [força]` | o clarão de um relâmpago (item 58): a tela inteira clareia (soma a força, de 1 a 255, 200 se faltar, a cada cor) e apaga em linha reta em `quadros` (1 a 120, a 60 por segundo); junte com um `som` de trovão e um `tremer` |
| `rastro quadros` | o rastro (item 58): a tela anterior desenhada por cima da atual, meio transparente, por `quadros` (1 a 600, a 60 por segundo): o movimento deixa um borrão (tontura, veneno, velocidade). Custa uma cópia da tela inteira na GPU por quadro (o `SCREENFXTEST` mede); no modo de 480 linhas não há tela anterior e ele não faz nada |
| `distorcer quadros [força]` | a distorção (item 58): a tela em faixas de 2 linhas que ondulam para os lados, por `quadros` (1 a 600), de 0 a 2 × força pixels (1 a 16, 4 se faltar): calor, água, delírio. As faixas andam só para a esquerda (lidas à frente do que a GPU escreve); os pontos da borda direita ficam como estavam |
| `parar` | termina este evento |

Exemplo (o do MeuJogoPS1):

```
quando entrar_sala 2          # a primeira vez no corredor: um sino ao longe
  se_flag 1
    parar
  fim
  ligar_flag 1
  esperar 30
  som SINO
```

Erros saem com o número da linha, e com erro o Studio não grava nem o build passa.

**No save:** as flags dos scripts vão no save do cartão de memória (campo `script_flags`, formato versão 2).

**Objetos e luzes (22/10):** o que `esconder`, `girar` e `apagar_luz` mudam vale a partida inteira, mesmo trocando de sala,
mas não vai no save. Para lembrar depois de carregar, ligue uma flag e refaça no `quando entrar_sala`:

```
quando interagir 2            # a alavanca
  ligar_flag 5
  girar "Portão" 90 60
  esconder "Grade do portão"

quando entrar_sala 4          # depois de carregar o jogo, o portão continua aberto
  se_flag 5
    girar "Portão" 90 1
    esconder "Grade do portão"
  fim
```

Só as **entidades** (objetos soltos do Viewport) somem e giram: o cenário é fixo no TMD da sala. O build confere que o
nome existe (na sala dada, ou em alguma sala) e que a sala tem a luz pontual pedida. Até 16 salas mudadas e 8 giros ao
mesmo tempo. O editor de 🧩 Nós tem os blocos "Esconder o objeto", "Mostrar o objeto", "Girar o objeto", "Apagar a luz" e
"Acender a luz".

## Prova

- **VMTEST (emulador):** o sinal 99 liga a flag 30 na hora e a 31 só depois do `esperar 3`. O `se_flag` escolhe o lado certo, e o `emitir 98` encadeia outro `quando`.
- **`ScriptCompilerTests`:** o bytecode, os saltos do `se`/`senao`/`fim`, os erros com linha e o editor do Studio; os
  comandos de objeto e de luz, o número do nome (FNV-1a) e a conferência dos nomes e das luzes no build.
- **SCRIPTOBJTEST (emulador):** o sinal 90 esconde o "Bau" da sala 1 (sai do desenho e a caixa dele deixa a linha
  passar), gira ele 90 graus em 30 quadros (a metade em 15, o exato em 30) e apaga a luz 2 da sala 3 (a sala entra com a
  luz apagada); o sinal 91 mostra e acende de novo (a luz pronta é refeita com a sala ativa).
