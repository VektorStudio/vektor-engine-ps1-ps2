# Jogo de teste: Farol do PS1

Um jogo curto de terror e aventura (uns 5 minutos) feito **dentro da engine**: só com os arquivos de dados que o
Studio grava e com o `ps1cli`. Nenhuma linha de C foi escrita à mão. O projeto fica em `projects/FarolDoPs1`.

## A história

Ilha Cinza, noite de tempestade. O farol apagou e o faroleiro sumiu. O jogador acorda na casa do faroleiro e precisa
subir até a lanterna do farol e acendê-la de novo. No caminho há um cão monstro na trilha, um corvo no cais e uma
aranha gigante no depósito.

## Roteiro, sala por sala

| # | Sala | O que acontece | Sai para |
|---|---|---|---|
| 1 | **Casa do faroleiro** (8 × 8 m, câmera fixa no canto) | O jogador começa no meio da casa. Ao chegar à porta pela primeira vez, a **cena INICIO** (9 s): a câmera passa pela casa, "ILHA CINZA. LA FORA, A TEMPESTADE NAO PARA HA TRES DIAS.", "O FAROL APAGOU E O FAROLEIRO SUMIU.", "PRECISO ACENDER A LUZ.", um tremor e o som de perigo. Mensagens: o **bilhete** na mesa (a pista: "A CHAVE DO PORTAO FICOU NO CAIS, NA CAIXA DO BARCO"), a cama, o barril de querosene e a caixa de ferramentas. Sustos de som: trovão com relâmpago, caixinha de música, rangido ao examinar a cama | porta norte → 2 |
| 2 | **Trilha das pedras** (4 × 20 m, ao ar livre, neblina de 3 a 11 m, **câmera que segue** o jogador) | Ao entrar, "O VENTO ESTA GELADO. ALGO RONDA A TRILHA...". O **Cão monstro** (IA `ia/cao.ps1ia`) fareja, persegue e foge quando está muito ferido. Placa do cais, poste piscando, sino fantasma no meio da trilha. No fim, a **cena PORTAO** (5 s): o portão do farol tem um cadeado, "O BILHETE FALAVA DO CAIS...". O portão é **trancado** (precisa do item 1) | vão oeste → 3; porta sul → 1; portão norte (trancado) → 4 |
| 3 | **Cais** (10 × 8 m, ao ar livre, câmera que segue) | Ao entrar, o corvo grita e "O CAIS. A CAIXA DO BARCO DEVE ESTAR POR AQUI.". O **Corvo** (IA `ia/corvo.ps1ia`) circula e mergulha. Em cima da caixa do barco está a **CHAVE DO PORTAO** (item 1; a entidade "Chave" some ao pegar; o script toca o som e diz "AGORA O PORTAO DO FAROL VAI ABRIR."). Mensagens: o mar bravo, as redes rasgadas, os barris de peixe. Passos molhados ao acaso | leste → 2 |
| 4 | **Depósito do farol** (6 × 8 m, câmera fixa) | Ao entrar, o som de patas, um tremor e "PATAS NO ESCURO...". A **Aranha gigante** (IA `ia/aranha.ps1ia`) fica de emboscada; se vê o jogador, chega devagar e dá o bote de perto; se ele chega por trás, dá o bote na hora. Na mesa, a **MANIVELA DA LANTERNA** (item 2; a entidade "Manivela" some). Mensagens: o gerador frio, as caixas de lâmpadas quebradas | sul → 2; norte → 5 |
| 5 | **Base do farol** (6 × 6 m, câmera fixa, tocha) | "A BASE DO FAROL. A ESCADA ESTA LOGO ALI.". Mensagens: o diário do faroleiro ("A LUZ AFASTA AS COISAS QUE VEM DA NEBLINA."), as marcas de unhas, a porta da escada com um encaixe. A porta da escada é **trancada** (precisa do item 2: "A PORTA DA ESCADA NAO ABRE.") | norte → 4; porta sul (trancada) → 6 |
| 6 | **Lanterna do farol** (6 × 6 m, câmera fixa) | "A LANTERNA DO FAROL. FALTA SO ENCAIXAR A MANIVELA.". Ao chegar na frente da lanterna (a área do final), a **cena LUZ** (8 s): o jogador anda até a lanterna, "A MANIVELA ENCAIXOU.", "A LUZ VOLTOU A GIRAR!", tremor e a tela vai para o branco. Depois a tela do final (6 s): "O FAROL ACENDEU. A LUZ AFASTOU A NEBLINA E OS BARCOS VAO VOLTAR PARA A ILHA. FIM", e os **créditos** | norte → 5 |

O caminho obrigatório: 1 → 2 → 3 (chave) → 2 → 4 (manivela) → 5 → 6. O build confere sozinho que o final é
alcançável ("dá para chegar ao final?", [INTERACOES_E_ITENS.md](INTERACOES_E_ITENS.md)): a chave está antes do
portão que ela abre e a manivela antes da porta da escada.

## Os arquivos de dados usados

| Arquivo | O que tem |
|---|---|
| `scenes/sala_1..6.ps1scene.json` | As 6 salas, com as peças do Studio: **objetos prontos** (Mesa, Cadeira, Cama, Caixa, Barril, Porta, Poste, Árvore, Cerca), **formas básicas** (Cubo para paredes, Plano para piso e teto, Cilindro para a lanterna), **texturas** (madeira, tijolo, pedra, concreto, metal), as **entidades** que somem (Chave, Manivela), a **câmera** de cada sala e os **personagens prontos** inimigos (Cão monstro, Corvo, Aranha gigante, com o esqueleto, os clipes e o perfil de inimigo) |
| `rooms.json` | As 6 salas (limites, luz da sala e luzes pontuais, neblina em metros, câmera que segue nas salas 2 e 3), as 18 interações (16 mensagens e 2 itens) e os 10 portais (2 trancados, com a mensagem) |
| `game_flow.json` | Título "FAROL DO PS1", posição inicial (0, 0, −2) na sala 1, a área do final na sala 6 e as 7 linhas da tela do final |
| `cutscenes.json` | 3 cenas: INICIO (área na porta da casa, uma vez só), PORTAO (área na trilha, uma vez só), LUZ (antes do final) |
| `eventos.ps1s` | As mensagens da primeira visita de cada sala (flags 2 a 6), o som e a mensagem ao pegar cada item, a flag de inimigo morto. Ficam os eventos dos autotestes VMTEST e TREMERTEST, que vieram do modelo |
| `ia/cao.ps1ia`, `ia/corvo.ps1ia`, `ia/aranha.ps1ia` | A IA dos 3 monstros (as receitas de [IA_DOS_PERSONAGENS.md](IA_DOS_PERSONAGENS.md), com os sons CAO, CORVO e ARANHA) |
| `music.json` | Música e ambiente de cada uma das 6 salas (as faixas que o modelo já tinha) e os sustos movidos para as salas novas |
| `src/credits_data.c` | Gerado pelo gerador de créditos do Game Director (não escrito à mão) |
| `autoria/Program.cs` | O programa que montou as salas, o mundo, o roteiro, as cenas e os créditos. Ele **chama as mesmas funções do Core que o Studio e o modelo "casa" usam** (`Props.Create`, `Primitives`, `CharacterPresets.Create`, `SceneFile.SaveObjects`, `WorldFile.Save`, `GameFlowDef.Save`, `CutscenesFile.Save`, `Ps1CreditsDirectorService`), como o `StarterGames.CreateHouse`. Não é código do jogo: não vai para o CD |

Os arquivos `src/*_data.c` são gerados pelo build. Os `.c` do motor que vieram com o modelo não foram mexidos.

## Como compilar e jogar

```bash
# compilar (assets, EXE e a imagem de CD)
src/Ps1Engine.Cli/bin/Debug/net8.0/ps1cli.exe build projects/FarolDoPs1 --json
# jogar no DuckStation (use a trava dos emuladores, skill gates-e-provas)
src/Ps1Engine.Cli/bin/Debug/net8.0/ps1cli.exe run projects/FarolDoPs1 --json
# todos os autotestes no emulador
python tools/verify/verify.py emulator --project FarolDoPs1
```

Para refazer as salas a partir do programa de autoria (apaga e grava de novo as cenas, o `rooms.json`, o roteiro, as
cenas e os créditos; os `ia/`, o `eventos.ps1s` e o `music.json` são editados à parte):

```bash
dotnet run --project projects/FarolDoPs1/autoria
```

Controles: os do jogo de referência (QUADRADO interage e pega itens; segurar o botão de mirar e X atira).

## Saída real dos comandos

### Build (`ps1cli build projects/FarolDoPs1 --json`)

A primeira tentativa parou com um erro de dados, e foi corrigida no dado:

```
"message": "Mundo: Cenas: cena 'INICIO': som 'TROVAO' não existe (veja a aba Sons)."
```

O trovão é um susto (`music.json`), não um som da aba Sons; a cena passou a usar o som `PERIGO`. O build final (depois dos consertos do emulador, abaixo):

```
success: true, errorCount: 0
exePath: projects/FarolDoPs1/build/MAIN.EXE (344.064 bytes)
cuePath: projects/FarolDoPs1/output/game.cue (game.bin: 157.525.200 bytes)
totalRamUsedBytes: 1.590.220, dynamicHeapAvailableBytes: 425.012, ramOverflow: false
durationMs: 24.352 (o primeiro build, com os assets do zero: 114.261)
```

O peso por sala (a regra de peso do build, vista do jogo pela câmera da sala):

| Sala | Processador (vista do jogo) | Pior caso (a sala inteira na tela) |
|---|---|---|
| 1 Casa | ~145 linhas (173 tri) | ~379 linhas (662 tri) |
| 2 Trilha | ~156 linhas (127 tri + 252 do cão) | ~493 linhas (776 tri) |
| 3 Cais | ~204 linhas (225 tri + 132 do corvo) | ~422 linhas (692 tri) |
| 4 Depósito | ~194 linhas (157 tri + 300 da aranha) | ~426 linhas (638 tri) |
| 5 Base | ~150 linhas (178 tri) | ~350 linhas (610 tri) |
| 6 Lanterna | ~82 linhas (92 tri) | ~245 linhas (422 tri) |

Todas cabem em 60 quadros/s pela câmera da sala (263 linhas). O "pior caso" é o aviso de sempre (a Casa Fechada tem o
mesmo): só vale se a sala inteira estiver na tela de uma vez. Nas salas 2 e 3, com a câmera que segue, isso não é
medido pelo build (ver "O que faltou").

`ps1cli pilha projects/FarolDoPs1`: pior caminho de 3.368 bytes de 431 KB livres.

### Emulador

Rodado com a trava dos emuladores (`ps2_gate_lock`, dono "jogo PS1 FarolDoPs1"; esperou a sessão DT-303 soltar e foi
apagada no fim). Foram 3 rodadas do `python tools/verify/verify.py emulator --project FarolDoPs1`.

**1ª rodada: REPROVADO**, 4 autotestes com FAIL:

```
[FAIL] emulator: jogo: autotestes com FAIL no TTY: AISCRIPTTEST, INPUTPLAY, JUMPANIMTEST, ROBOTEST [289.7s]
PS1ENGINE:ROBO sala=1 x=-2304 z=3840 linhas=245 falhas=1 dentro
PS1ENGINE:ROBO sala=1 x=3379 z=3379 linhas=0 falhas=1 interacao_sem_lugar
PS1ENGINE:ROBO sala=2 x=614 z=19456 linhas=0 falhas=1 spawn_dentro_de_caixa
PS1ENGINE:ROBO sala=3 x=-14182 z=9113 linhas=0 falhas=1 interacao_sem_lugar
PS1ENGINE:ROBO sala=4 x=10957 z=10240 linhas=0 falhas=1 interacao_sem_lugar
PS1ENGINE:ROBOTEST FAIL salas=6 pontos=105 pulados=71 spawns=3 interacoes=18 portas=10 falhas=5 pior=254 linhas (orcamento 263) detector=1
PS1ENGINE:AISCRIPTTEST FAIL Aranha gigante: atacou=0 em 900 quadros, fugiu=1 (de 0 para 0 unidades)
PS1ENGINE:INPUTPLAY FAIL o jogo nao liberou o controle ate o quadro 230 (estado=1 travado=0 reagindo=0)
PS1ENGINE:JUMPANIMTEST FAIL clipe_pular=7 toca=0 volta=1 andam=0/0 voam=0/0
```

O que cada um era e o conserto:

| FAIL | Causa | Conserto (nos dados) |
|---|---|---|
| ROBOTEST (5 falhas) | Erros reais do mapa: o barril colado na parede da casa deixava um vão onde o jogador ficava preso ("dentro"); as áreas de examinar da caixa (sala 1), das redes (sala 3) e do gerador (sala 4) ficavam inteiras embaixo do próprio objeto, sem lugar para o jogador ficar ("interacao_sem_lugar"); o cão nascia dentro da árvore ("spawn_dentro_de_caixa") | Barril para (−3,3; 2,6); as 3 áreas aumentadas; o cão para (−0,6; 19,5) |
| AISCRIPTTEST | A primeira aranha só saía da emboscada a menos de 4 m; o teste a põe a 6 m do jogador e espera um ataque | A aranha ganhou o estado "espreitar": quando vê o jogador a menos de 8 m, chega devagar e dá o bote de perto. Ficou também a regra do bote quando o jogador chega por trás: a 2ª rodada, sem ela, deu `POISONTEST FAIL tirou=12 piso=1 acido=1 mordida=0 (Aranha gigante)` (o teste põe a aranha de costas, a 3 m) |
| INPUTPLAY e JUMPANIMTEST | **Defeito da engine (dos autotestes), não do jogo.** A cena INICIO era de gatilho "Início do jogo" (9 s). Esses dois autotestes começam logo depois do "Novo jogo" e não esperam a cena acabar: o controle fica com a cena até o quadro 540, e o clipe do jogador é o da cena. Nenhum outro projeto usa esse gatilho, por isso nunca apareceu. **Prova:** na 2ª rodada, com a cena trocada só para um gatilho de área, os dois deram `INPUTPLAY OK` e `JUMPANIMTEST OK` | No jogo, a cena INICIO passou a tocar quando o jogador chega à porta da casa pela primeira vez (gatilho de área). O conserto da engine fica para o usuário escolher ("O que faltou", item 1) |

**3ª rodada (a final): APROVADO**

```
[PASS] emulator: FarolDoPs1 e runtime dão boot e desenham no DuckStation (build limpo) [255.0s]
PS1ENGINE:ITEMTEST OK mensagem, item uma vez, porta trancada ate ter o item (botao), dicas EXAMINAR/PEGAR, save dos itens, objeto do item some=SKIP
PS1ENGINE:ROBOTEST OK salas=6 pontos=105 pulados=71 spawns=3 interacoes=18 portas=10 falhas=0 pior=254 linhas (orcamento 263) detector=1
PS1ENGINE:CHARLOADTEST OK 3 salas com inimigos, espaco 70 de 70 KB (todos juntos: 106 KB), 4 leituras do CD
PS1ENGINE:ENEMYTEST OK inimigo=Cão monstro ataque em 176 quadros vida=85 tiros=2
PS1ENGINE:AIVMTEST OK Aranha gigante: 48 quadros iguais ao Studio, 3 de 4 estados visitados, 808 instrucoes
PS1ENGINE:AISCRIPTTEST OK Aranha gigante pelo script: atacou em 216 quadros (de 0 para 0 unidades)
PS1ENGINE:POISONTEST OK 6s tirou=12 piso=1 acido=4000ms mordida=Aranha gigante em 76 quadros
PS1ENGINE:CUTSCENETEST OK INICIO: camera igual ao Studio (dif 3/4096, posicao 2), 9000 ms em 540 quadros, 1 sons, legenda, fade 251, pular, uma vez, save
PS1ENGINE:INPUTPLAY OK
PS1ENGINE:JUMPANIMTEST OK o jogador toca 'pular' no ar e volta no chao; inimigos que andam 0/0 com 'pular', que voam 0/0 sem
PS1ENGINE:FLOWTEST OK inicio -> menu -> jogo -> final (sala 6, 6 s) -> creditos -> inicio
RESULTADO: APROVADO (1 PASS, 0 FAIL, 0 SKIP)
```

Os autotestes que disseram SKIP (o jogo não tem aquilo; **não é aprovação** do que eles testam): PHASETEST (abertura em
fases), FLASHTEST (lanterna), FOGROOMTEST (neblina em imagem), STREAMTEST (carregamento por distância), AOTEST (oclusão),
PORTAPASSA (porta recortada), PALETATEST, INIMIGOCORTEST e ROSTOTEST (editor de personagem), FILMEPS1 (filme 3D),
INTERLACETEST (tela não entrelaçada), LODTEST, e AITEST, DORMETEST e ENEMYDRAW (a sala 1 não tem inimigo). No ITEMTEST,
"objeto do item some=SKIP": o teste só confere a entidade que some na sala 1, e aqui as duas estão nas salas 3 e 4
("O que faltou", item 6).

**`ps1cli run projects/FarolDoPs1 --sem-build --seconds 150 --json`** (o build normal, sem o modo de teste do gate):

```
success: true, emulator.ok: true, framebuffer: 76800 pixels, 2732 desenhados, 6 cores
marcadores: 53 OK, 9 SKIP, 0 FAIL
SKIP: CDDATEST ("disco sem a faixa de tom 9": a faixa de teste só entra no disco do gate), FLASHTEST, FOGROOMTEST,
      STREAMTEST, PORTAPASSA, PALETATEST, INIMIGOCORTEST, ROSTOTEST, FILMEPS1
```

Com o tempo padrão (sem `--seconds`), o `run` parou antes do quadro 240 (`marcadores ausentes: PS1ENGINE:FRAME 240`):
os autotestes do começo passam do tempo padrão. Com 150 s chegou ao fim.

**Observação de desempenho:** no começo do jogo (sala 1, jogador perto da câmera) o quadro custou ~243 linhas de CPU
de 263 (sala 167 + jogador 62 + barra), e o OVERLAYTEST mediu 30,4 quadros/s com o painel de FPS ligado. Cabe, com
pouca folga (a Casa Fechada media 196). O pior ponto do robô em todas as salas foi 254 linhas.

## Tempo de jogo

**Não foi medido jogando:** a fita (`ps1cli fita gravar`) grava a partida de uma pessoa no controle, e não há um robô
que jogue o roteiro inteiro sozinho no PS1 ("O que faltou", item 5). O tempo abaixo é uma **estimativa** pelos números
do próprio jogo: a velocidade do jogador andando (`walkSpeed` 1,4 m/s em `characters/jogador.ps1char.json`; correndo,
4 m/s), as posições dos objetos, a duração das cenas e da tela do final.

**Distâncias andando** (quem joga pela primeira vez e examina tudo):

| Trecho | Metros |
|---|---|
| Casa: do início ao bilhete, à cama, ao barril, à caixa e à porta | ~23 |
| Trilha: da entrada até o vão do cais (passando pelo poste) | ~10 |
| Trilha: ir até o portão antes de ter a chave (cena PORTAO) e voltar ao vão do cais | ~16 |
| Cais: a chave, o mar, as redes, os barris e a saída | ~32 |
| Trilha: do cais ao portão | ~11 |
| Depósito: a manivela, o gerador, as caixas e a saída | ~22 |
| Base: o diário, as marcas e a porta da escada | ~10 |
| Lanterna: o vidro e a lanterna | ~5 |
| **Total** | **~129 m ÷ 1,4 m/s ≈ 92 s** |

**O resto:**

| Parte | Segundos |
|---|---|
| Cenas: INICIO 9 + PORTAO 5 + LUZ 8 | 22 |
| Tela do final | 6 |
| Caixas de mensagem: ~20 das 23 (16 de examinar, 2 de item, 5 de primeira visita), ~4 s cada para ler e fechar | ~80 |
| Lutas: cão (50 de vida, 2 tiros de 25), corvo (25 de vida, 1 tiro, mas voa e mergulha), aranha (100 de vida, 4 tiros, com bote e recuo) | ~40 |
| Portais (9 passagens, com a tela de carregamento de 20 quadros e o fade) | ~14 |
| Esperas dos scripts antes das mensagens (20 a 30 quadros) | ~3 |
| Créditos rolando | ~30 a 40 |

**Soma:** 92 + 22 + 6 + 80 + 40 + 14 + 3 ≈ **257 s (≈ 4 min 20 s) até o FIM**, e **≈ 5 min com os créditos**. Quem só
corre pelo caminho obrigatório (~56 m), sem ler nada e pulando as cenas com START, termina em ~1 a 1,5 min; quem morre
para um monstro e volta pelo "Continuar" passa dos 5 min.

## O que faltou na engine

Nada disto foi implementado (a regra: o jogo é feito pela engine, sem C novo). É a lista para o usuário escolher.

| # | O que é | Por que precisa | Dificuldade | Risco |
|---|---|---|---|---|
| 1 | **Os autotestes INPUTPLAY e JUMPANIMTEST não esperam a cena de "Início do jogo"** (defeito da engine) | Um jogo com cena de abertura (gatilho "Início do jogo") reprova o gate do emulador mesmo estando certo (1ª rodada: `INPUTPLAY FAIL o jogo nao liberou o controle ate o quadro 230`; `JUMPANIMTEST FAIL ... toca=0`). Por isso o Farol toca a cena na porta da casa. Precisaria: no `main.c` do modo de teste, pular a cena de início antes desses dois testes (ou contar os 230 quadros depois dela) | P | Baixo: só o modo de teste (`PS1_SELFTEST_GAMEPLAY`). Rodar o gate `emulator` no MeuJogoPS1, na CasaFechada e no FarolDoPs1 |
| 2 | **A cena não toca os sustos do `music.json`** (trovão, sino...) | O trovão da abertura virou o som `PERIGO`: a trilha de sons da cena só aceita os sons da aba Sons (`sounds.json`) | P/M | Baixo: a validação do Core, o `cutscene_data.c` gerado e o `cutscene.c` |
| 3 | **Script para mudar a sala: acender ou apagar uma luz, mostrar ou esconder uma entidade, girar um objeto** | O clímax "o farol acende" é só legenda, tremor e fade para o branco: a lanterna não acende e o facho não gira. Comandos novos no `eventos.ps1s` (ex.: `luz N ligar`, `mostrar "Lente acesa"`) ou um objeto que gira sozinho | M | Médio: VM de scripts (C e C#), compilador, save (o estado da luz e do objeto), Studio |
| 4 | **Mar e céu nas salas ao ar livre** | O cais e a trilha são salas com muros de pedra; não há água (animada) nem céu | M/G | Médio: custo de GPU da água semitransparente, textura animada na VRAM |
| 5 | **Um robô que jogue o roteiro inteiro no PS1** (como o PERCURSO do PS2) | Medir o tempo de jogo de verdade (aqui é estimativa). A fita precisa de uma pessoa jogando; o ROBOTEST anda pela grade de cada sala, mas não segue o caminho (portais, chave, porta trancada) | M | Baixo para o jogo (só modo de teste); a rota pode sair do "dá para chegar ao final?" que o build já calcula |
| 6 | **O ITEMTEST só confere "o objeto do item some" na sala 1** | A chave e a manivela estão nas salas 3 e 4: `some=SKIP`, a parte de sumir não foi provada no emulador para este jogo | P | Baixo |
| 7 | **AIVMTEST e AISCRIPTTEST só testam o primeiro script de IA** (em ordem alfabética: a aranha) | Os scripts do cão e do corvo não passam pela comparação quadro a quadro com o Studio nem pelo teste na sala; testar todos os do `ia/` | P | Baixo: mais tempo de teste no emulador |
| 8 | **A regra de peso do build não estima as salas com a câmera que segue** | A trilha e o cais usam a câmera de seguir; o build mede só pela câmera fixa da sala e pelo "pior caso" (a sala inteira) | P/M | Baixo: só o aviso do build (C#) |
| 9 | **Uma placa com texto no cenário** | A placa do cais é uma cerca com uma mensagem de examinar. Um objeto pronto "Placa" (melhor ainda, com o texto desenhado) | P (a peça) / M (o texto) | Baixo |
| 10 | **O `ps1cli run` com o tempo padrão não chega ao quadro 240 neste jogo** | Sem `--seconds 150`, deu `marcadores ausentes: PS1ENGINE:FRAME 240`. O tempo padrão poderia crescer com o número de salas e de autotestes | P | Baixo |

O item 1 é um defeito (o gate reprova um jogo correto); o 10 é um incômodo da ferramenta; os outros são funções novas.


## Atualização de 21/10 (a DT-404 concluída)

A cena "A tempestade" voltou a tocar no **Início do jogo**, como foi planejada. Os autotestes que não esperavam a cena
foram consertados na engine (DT-404) e o gate `emulator --project FarolDoPs1` passou com ela no começo.
