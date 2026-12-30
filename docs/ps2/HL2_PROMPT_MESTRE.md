# O prompt mestre do porte do Half-Life 2 (Xbox) para o PS2

Versão corrigida em 20/11/2026 do `PROMPT_MESTRE_HALF_LIFE_2_PS2.md`, que outro agente fez na pasta do Antigravity. O
que mudou, e por quê, está em `docs/pesquisas/2026-11-20_port_hl2_ps2.md`. A fila é o bloco HL do
`docs/FILA_MEGAPROMPT_2026-11-10.md`. Este arquivo vale junto com o `CLAUDE.md` e o `docs/ps2/REGRAS_DO_PS2.md`; onde
algo divergir, valem eles, salvo a exceção de FPS da seção 3.

## 1. O que é

O porte é um **teste pessoal da engine do PS2**: fazer o Half-Life 2 do Xbox rodar no PS2 com os arquivos originais
convertidos, um mapa por vez, para achar e corrigir os limites da engine. Uso só do usuário: nada é distribuído,
vendido nem posto no git (decisão de 20/11). A skill `publicar-jogo` não se aplica.

O primeiro alvo é a estação de trem (`d1_trainstation_01`, depois a `_02`): a geometria com as texturas, a luz assada,
a colisão, um Metrocop animado e a cena "Pick up the can".

## 2. Onde fica cada coisa

| O quê | Onde | No git? |
|---|---|---|
| Os arquivos originais (o disco do Xbox) | `<LOCAL_DOWNLOADS>` (`GameMedia\maps\*.bsp`, `GameMedia\*.xz_`, `GameMedia\sound`, `LoaderMedia\*.xmv`) | não |
| A extração e a conversão | `<LOCAL_PORT_DIR>\1_EXTRACAO\` (`00_MANIFESTO` a `05_CONFERENCIA`, ver o `LEIA-ME.md` de lá) | não |
| Os testes do miniporte | `<LOCAL_PORT_DIR>\2_JOGOS_TESTE\` (sempre `.elf`: o programa de monitoramento só lê `.elf`) e o projeto do teste ao lado | não |
| As ferramentas de fora | `<LOCAL_PORT_DIR>\0_FERRAMENTAS\` | não |
| O código das ferramentas do porte (Python) | `tools/hl2/` (um módulo por formato, com testes) | sim (sem nada da Valve dentro) |
| O código da engine | `engines/ps2`, `src/Ps1Engine.Core/Ps2` (o que for genérico, como a convenção de eixo e o importador de BSP) | sim |
| A pasta antiga do agente de fora | `<LOCAL_PORT_REF_DIR>\` | só referência; não se escreve nela |

Os assets que já estão no `projects_ps2/MeuJogoPS2/assets/ia` e `assets/sons` (o policial, o banco, os VAG) **nunca**
entram num commit.

## 3. As regras do porte

1. **Nada de imitação.** Nenhum cubo, boneco genérico, texto na tela fingindo personagem ou cena montada para parecer
   que funciona. Todo asset tem a cadeia: o arquivo original → a extração → a conversão → o pacote → a tela. Cada elo
   tem o hash no manifesto (`00_MANIFESTO`).
2. **A convenção de eixo é declarada, nunca escondida.** Cada malha diz o eixo de cima no `objeto.json`
   (`"eixo": "y_cima"` ou `"y_baixo"`, como no Studio do PS1). O Core converte uma vez e de forma explícita, e a ordem
   das faces acompanha a troca. O truque antigo (gravar o Y negativo e inverter as faces no OBJ) fica **proibido**. O
   Source é Z para cima, em polegadas: a conversão para o PS2 (Y para cima, metros, 1 polegada = 0,0254 m) mora num
   lugar só, `tools/hl2/eixos.py`, com teste.
3. **O FPS é 30 fixos (exceção da regra 5, decisão do usuário em 20/11).** `"queda30": true`. O percurso pede 28 fps
   ou mais de média em cada ponto e nenhum quadro acima de 50 ms (3 vblanks). O detalhe está no `REGRAS_DO_PS2.md`,
   seção 2. Vale só para o porte do HL2.
4. **A vibração é em segundos.** Use `ps2.vibrar(0.12, 190, 0.22)` para um golpe. O `Controle_Vibrar` já corta em
   2 segundos (120 quadros).
5. **O código é só do Claude Code** (regra 18). Os agentes agy do Docker não entram no porte, nem para imagem.
   Subagentes do próprio Claude Code podem escrever partes independentes em paralelo (os leitores de cada formato).
6. **Código C, C# e de shader só pelo Edit e pelo Write** (regra 22). O Python das ferramentas também é escrito assim.
7. **A origem do código.**
   - **Pode:** a documentação pública dos formatos e as ferramentas livres usadas no PC (`xzptool`, `vpkeditcli`,
     `sourcepp`, `srctools`, Crowbar, `vgmstream`, `ffmpeg`).
   - **Não pode:** o código do Source SDK, o do vazamento nem o C recompilado do XBE (`hl2-recomp`, `hl2xbe`). Nada
     disso entra na engine nem em `tools/hl2`.
   - O comportamento do jogo é refeito pelo que se vê e pelas entidades do mapa.
8. **Um item por vez, da fila HL**, com o gate e o commit em cada um (regras 21 e 23). Nada é "pronto" sem a saída real
   do gate (regra 2).
9. **O teste sai em `.elf`** em `<LOCAL_PORT_DIR>\2_JOGOS_TESTE\`, com o nome do item (`hl3_estacao.elf`). O disco para o
   console sai pelo `ps1cli ps2 entrega`, com o modo de entrega e o ID aleatório (regra 27), e só quando o item pedir.
10. **As fotos para o usuário** são como ele vê na tela (regra 20).
11. **O porte melhora a engine (regra do usuário, 21/11).** O que faltar na engine do PS2 durante o porte, ou que seria adequado a ela, entra na fila como item do bloco HE (`docs/FILA_MEGAPROMPT_2026-11-10.md`, seção 3), com o que o porte mediu, e é implementado ao longo do percurso do porte, na engine (para todos os jogos) e não só no jogo do porte. Antes de entrar, confere se já existe algo parecido na engine (regra 1 do `CLAUDE.md`).
12. **A qualidade sai das coisas secundárias, nunca da física (regra do usuário, 21/11).** Para caber no PS2 a 30 fps, tira-se o máximo do que é secundário, até onde ainda fica aceitável na foto; cada corte tem o número no `tools/hl2/hl2_parametros.json` (`qualidade_secundaria`) e a medida no mesmo commit:
    - **os polígonos dos props secundários** (cabos, treliças, postes, sinais, cercas, trilhos, trens de longe, lixo): começam no primeiro LOD menor do próprio modelo e vão ao menor longe; só o que o jogador toca ou tem perto (o vagão dele, as armas, os NPCs) fica no LOD 0. Medido no pátio: de 65.922 para 53.909 triângulos de props no primeiro LOD menor, 43.725 no menor de todos;
    - **as sombras:** nenhuma sombra em tempo real nos props nem no cenário (a do lightmap e a do cubo de luz já estão assadas); os NPCs com a sombra achatada da engine (`sombra.c`), que custa um quadrado;
    - **os reflexos e os brilhos:** sem o cubemap ($envmap), sem o mapa de relevo ($bumpmap), sem a textura de detalhe e sem o brilho especular; a água sem reflexo e sem física;
    - **a luz:** por vértice, com o erro de 24 tons no pátio (8.779 triângulos em vez de 11.401 com 16);
    - **as texturas:** as do longe em 64 ou 32 px; as decalques e os overlays pequenos de longe ficam fora;
    - **as partículas e os efeitos:** a metade das partículas do original, sem a distorção de tela;
    - **os NPCs:** a regra de reduzir até caber (`reducao_ate_caber`).
    **A física fica inteira, como no Xbox** (os props físicos, a arma de gravidade, os empurrões): nada é tirado dela. Só a física da água sai, junto com o reflexo dela. Se os 30 fps não fecharem, corta-se antes o que é secundário.
13. **Rodar sem problema vem antes da fidelidade (regra do usuário, 22/11).** "A ideia do port é testar o hardware acima de tudo e desenvolver uma engine"; o jogador quer jogar no PS2 dele "rodando sem bugs, travamentos, problemas", e não se importa tanto com a textura perfeita. A ordem, quando uma coisa briga com a outra:
    1. **não travar e não dar erro** no console (o SCPH-90006 pelo OPL): a memória com folga (o `heap livre` da linha `SALA` nunca perto de zero; a medida do `tools/verify/memoria_modulos.py`), nenhuma leitura do disco sem tratar a falha;
    2. **o FPS da regra 3**;
    3. **o mapa jogável inteiro**, do começo ao fim do capítulo;
    4. **a fidelidade visual** (as texturas, os detalhes, a decoração).

    Por isso **os mapas podem ser cortados e ficar menores**: a esteira (`tools/hl2/esteira.py`) divide a área em salas menores, tira a decoração que não muda o jogo e baixa a textura sempre que a memória ou o FPS pedirem; o caminho do jogador, as portas, os itens e as cenas do roteiro ficam. A física continua pela regra 12; se uma medida mostrar que ela trava ou derruba o FPS abaixo da regra 3 depois de cortado o secundário, a física por distância (inteira perto do jogador, mais lenta no meio, parada longe) entra como item da fila com a medida, e não antes.

## 4. Os formatos (o que se sabe, medido em 20/11)

| Formato | O que é | Quem lê | Observação |
|---|---|---|---|
| `.xz_` | contêiner `xCmp` com blocos JCALG1 (marca `JC`); dentro, o `.xzp` | `xzptool` | conferido pelo tamanho do cabeçalho (434.653.523 bytes) e pelo SHA-1 |
| `.xzp` | o pacote de arquivos do Source do Xbox (`piZx`) | `vpkeditcli` | os arquivos repetidos dentro dele servem de conferência |
| `.bsp` v19 | o mapa | `tools/hl2/bsp.py` (próprio) | medido em 20/11: no Xbox o lump 8 (lightmaps do PC) vem **vazio**; a luz está em **páginas** no lump 51 (256x128, 8 bits, paleta de 256 cores RGBA logo depois, **pixels em ordem de Morton**) com as entradas de 8 bytes no lump 52 (página, x, y, cor média); o **lump 53 é o pacote embutido do mapa em XZP** (`piZx`), não luz. A frente da face é sempre a normal do plano: os vértices giram no sentido horário em volta dela; o campo "lado" não vira a face (medido no HL3, com teste) |
| `.xtf` / `.vtf` | a textura | `sourcepp` (vtfpp), `tools/hl2/texturas.py` | medido em 20/11 nas 4.438 do disco: **todas em ordem linear** (DXT1 2.133, DXT5 1.727, P8 64, BGRA/BGRX 55, UV88 15, A8 6); o swizzle de Morton (`tools/hl2/morton.py`) só vale para as páginas de luz. Provas: a cruz do `debug/debugluxels` e o mapa de normais do gman |
| `.vmt` | o material (a textura de base e as flags) | `srctools` | |
| `.mdl` / `.vvd` / `.xbox.vtx` / `.phy` / `.ani` | o modelo, os vértices, as tiras por LOD, a colisão e a animação | `tools/hl2/mdl.py` (próprio), o Crowbar como conferência (SMD) | os LODs do `.xbox.vtx` são **medidos**, nunca supostos. Decifrado em 20/11 (`tools/hl2/mdl.py`): são as estruturas do VTX do PC compactadas. O cabeçalho, a parte, o modelo e o LOD guardam (contagem no byte de baixo, deslocamento nos 24 bits de cima) num u32. O grupo de tiras tem 19 bytes (u16/u32). A tira marca 0x01 = lista de triângulos. No policial, as contas fecham sem sobra: os 3.522 vértices do corpo e os 218 do acessório somam os 3.740 do `.vvd`; os triângulos por LOD estão no `tools/hl2/hl2_parametros.json`. O policial antigo (2.465 triângulos) foi lido num deslocamento fixo, como tira, sem base |
| `.ain` | os nós de navegação da IA | `tools/hl2/ain.py` (próprio) | a patrulha dos NPCs |
| `.wav` (música) e os sons do pacote | ADPCM do Xbox e PCM | `vgmstream` → WAV → VAG | |
| `.xmv` | o vídeo | `ffmpeg` | vira o vídeo do PS2 que a engine já toca |

**O LOD é parâmetro, não número fixo:** o `tools/hl2/hl2_parametros.json` guarda, por modelo, os triângulos de cada LOD
do `.xbox.vtx` (medidos pelo HL1) e as distâncias de troca. A engine lê esse arquivo. A regra de partida é o LOD 0 até
4 m e o LOD seguinte depois disso. Os números mudam ao longo do porte pelo percurso de FPS, e cada mudança fica no
arquivo, no mesmo commit.

## 5. As decisões de arquitetura

- **A luz assada:** a fonte são as 13 páginas de 256x128 do lump 51 (na estação), já com paleta de 256 cores.
  - padrão (A): a luz nos vértices, lida do lightmap, com as faces grandes subdivididas (`luz_assada.c`);
  - por material (B): duas passadas no GS (textura e depois o lightmap multiplicando), só onde a A perder a sombra que
    importa;
  - as duas são medidas no percurso da estação antes de fechar.
- **A memória:** fica na memória a área do jogador e as vizinhas pelos `areaportal`. O resto vem do disco em segundo
  plano. O longe é o céu 3D do próprio mapa (`sky_camera`) com neblina, e o LOD dos props (o bloco Q).
- **A VRAM:** as texturas de cenário em 128 px e 4 bits (16 cores), com exceções em 8 bits (as que perdem cor, as
  placas, os textos e os rostos); as de personagem em 8 bits; o que fica longe em 64 ou 32 px e 4 bits. Escolha do
  usuário em 20/11 pela folha de 8, 4 e 2 bits; os números em `tools/hl2/hl2_parametros.json` e na pesquisa, seção 11.
  O GS não tem 2 bits: 4 cores ocupam o mesmo que 16. Se as do quadro não couberem, entra o streaming pelo PATH3.
- **As escolhas do usuário para o teste (20/11, à noite; os números em `tools/hl2/hl2_parametros.json`):**
  - só o vagão (área 14) e o pátio (área 10) da `d1_trainstation_01`, para ver se o porte é possível;
  - os `.elf` rodam no emulador e no PS2 dele pelo pendrive (OPL);
  - 480p em 16:9, o filtro bilinear nas texturas e a tela de 32 bits, lisa (~0,75 MB livres para as texturas; se
    faltar, testar o Z de 16; pesquisa, seção 12);
  - a neblina é a do próprio mapa (bege e alaranjada), podendo chegar mais perto; o que fica longe e não se alcança
    vai com textura mínima e malha simples atrás dela;
  - o analógico esquerdo anda, o direito mira, os gatilhos atiram, com mira assistida;
  - os NPCs são tirados até o percurso fechar os 30 fps; a animação deles é reduzida, sem boca e sem expressões;
  - a tela de carregamento como no Xbox, com zonas a mais se a memória pedir;
  - os efeitos e as vozes a 22 kHz (11 ou 16 kHz nos curtos e graves), a música a 44 kHz pelo disco;
  - as vozes originais com a legenda em pt-BR;
  - o menu e o save pequeno no memory card.
- **A luz:** por vértice, lida do lightmap do mapa, com a face subdividida só onde a luz muda (o lightmap fino em duas
  passadas fica para as superfícies escolhidas, depois da retomada, se as fotos pedirem).
- **A física:** própria (o `fisica.c`), sem Havok, **inteira como no Xbox** (decisão do usuário em 21/11, que troca a
  de 20/11): as formas do `.phy`, os props físicos e a arma de gravidade completos. Só a água fica sem física e sem
  reflexo. O que pesar no percurso é cortado das coisas secundárias (regra 12), não da física.
- **A IA:** o pool de NPCs (bloco U); no máximo 3 ou 4 inimigos ao mesmo tempo por encontro; uma máquina de estados
  pelos nós `.ain`.
- **O rosto:** a boca parada, só o áudio (decisão de 20/11). O queixo pelo volume (`boca.c`) fica como opção.
- **As entidades:** só um subconjunto do I/O do Source: `trigger_once`/`trigger_multiple`, `logic_relay`, `func_door`,
  `ambient_generic`, `scripted_sequence` simples e `info_player_start`. Uma entidade fora da lista é anotada no
  relatório da conversão, nunca ignorada calada.
- **O escopo (decisão do usuário, 21/11):** o capítulo 1 inteiro, isto é, Point Insertion e A Red Letter Day, os
  mapas `d1_trainstation_01` a `06`, da estação até o teleporte do laboratório do Kleiner. Os canais (Route Kanal) e
  o resto do jogo ficam fora até uma decisão nova.
- **A mídia (21/11):** as duas. O pendrive pelo OPL serve para os testes do dia a dia; o DVD-R, gravado no Lite-On do
  usuário, é a versão de entrega. As falas e os vídeos lidos do disco são medidos nos dois. O USB 1.1 (~1 MB/s) é o
  pior caso, e o que engasgar nele é anotado, não escondido.
- **A passagem entre os mapas (21/11):** o carregamento curto como no Xbox, com a tela de LOADING e a barra (HL11). Nada
  de carregar em fluxo enquanto o jogador anda.
- **O HUD (21/11):** igual ao do Xbox: as fontes e os números do HL2 convertidos, no mesmo lugar da tela, ajustados para
  480p 16:9 (HL15).
- **As TVs e os telões do Breen (21/11):** um laço de vídeo curto do Breen, de 64 a 128 px, tocado como textura na
  tela só quando ela está à vista; a fala vai pelo som. Nada de câmera ao vivo desenhando a cena duas vezes. A imagem
  vem de uma gravação do usuário no xemu (uma TV da estação com o Breen falando, 20 a 40 s): o agente recorta a tela,
  reduz e faz o laço. Os materiais dessas telas já saem marcados `tela_de_video` pelo `mapa.py`.
- **Os corpos (21/11):** o ragdoll de 6 a 10 peças pela física do ODE (tronco, cabeça, braços, pernas; o EF53). Quando o
  corpo assenta no chão, ele **vira estático**: sai da física e não reage a tiro, a golpe nem ao jogador passando por
  cima. Assim o corpo parado não custa processamento. É a exceção do usuário à física inteira: vale só para o corpo
  morto já parado.
- **O save (21/11):** o automático nos pontos do Xbox (os autosaves dos mapas) e o manual pelo menu de pausa, no mesmo
  arquivo pequeno do cartão de memória.
- **A língua (21/11):** os menus, as opções e o HUD em pt-BR, com as legendas em pt-BR; as vozes seguem em inglês.
- **A dificuldade (21/11):** as três do Xbox (fácil, normal, difícil), com os mesmos números de dano e de mira,
  escolhidas no menu.
- **A música (21/11):** as faixas do Xbox em estéreo a 44,1 kHz, lidas do disco enquanto tocam (fora da SPU2).
- **Os efeitos (21/11):** 22 kHz; os sons curtos a 11 ou 16 kHz, na SPU2; os laços longos de ambiente lidos do disco.
- **Os inimigos da fuga pelos telhados (21/11):**
  - Os mesmos do Xbox, **em ondas**: só alguns vivos por vez, e os outros entram quando um sai de cena.
  - O máximo começa em 4. A engine **mede se cabem mais de 4** no percurso de 30 fps (HL6 e HL10). Para caber, cada
    inimigo a mais fica reduzido ao essencial: as falas do Combine, andar, se mover, mirar, atirar, se esconder e jogar
    coisas longe (granada, empurrar objeto). As outras animações e camadas saem, e vale a ordem de redução do
    `hl2_parametros.json` (`reducao_ate_caber`).
  - Se nem assim couber, fica em 4, sem cortar os inimigos do encontro: as ondas mantêm o encontro do Xbox, só mais
    espaçado. O número medido entra em `npcs.maximo_visiveis` no mesmo commit.
- **Os botões (21/11):** baseados no Xbox, levados ao DualShock 2 e modernizados para qualquer um (até um adolescente)
  pegar de primeira, e **configuráveis no menu de opções** (gravados no save). O padrão de fábrica proposto:

  | Botão | Ação |
  |---|---|
  | analógico esquerdo / L3 | andar / correr |
  | analógico direito / R3 | mirar / agachar (alterna) |
  | R1 / L1 | atirar / segundo tiro |
  | X / círculo | pular / agachar segurando |
  | quadrado | usar e pegar (a lata, a porta, o botão) |
  | triângulo | trocar a arma (a última) |
  | R2 / L2 | recarregar / lanterna |
  | direcional | escolher a arma |
  | START / SELECT | pausa (salvar, opções) / as legendas ligadas ou não |

- **Os scanners (21/11):** iguais aos do Xbox (voando, seguindo o jogador, com o flash que ofusca), com o custo medido
  no percurso. Se passarem do normal, a IA deles fica só em seguir e fotografar, os sons ficam, e sai qualquer animação
  que pese.
- **O teleporte do Kleiner (21/11):** simplificado, com os efeitos reduzidos para não pesar: o anel de luz e as faíscas
  em sprites somados, a tela piscando por cor, sem a distorção de tela.
- **Os olhos (21/11):** piscam de vez em quando e seguem o jogador (o "olhar" das cenas `.xcd`); a boca segue parada.
- **Os cidadãos parados (21/11):** os que só ficam parados ou sentados viram figurantes leves, com uma animação simples
  em laço, sem IA e com menos ossos. Os que falam ou andam com o jogador ficam inteiros.
- **As fotos de referência (21/11):** o usuário tira no xemu umas 5 fotos de lugares diferentes (a plataforma, o
  saguão, o pátio, a escada dos apartamentos, o laboratório), junto com a gravação do Breen, para conferir a cor e o
  brilho fora do vagão.
- **A ordem do lado do PC (21/11):** primeiro os personagens (HL14), enquanto a outra sessão faz a engine.
- **O campo de visão (21/11):** 70° na horizontal (desenha menos que o do Xbox, ~85° em 16:9, e ajuda os 30 fps). A
  comparação está em `05_CONFERENCIA/hl4/campo_de_visao_70.png`.
- **O carregamento (21/11):** até ~15 s no DVD. Os testes vão em duas etapas: primeiro no pendrive pelo OPL, para ver
  se funciona (ali pode demorar mais); com tudo certo, o DVD-R, onde o tempo é medido.
- **Os saves (21/11):** 3 espaços de save manual e o automático, no mesmo arquivo pequeno.
- **As legendas (21/11):** ligadas, no tamanho médio, só com as falas (sem os sons entre colchetes como [Alarme]); as
  opções deixam desligar, mudar o tamanho e ligar os sons.
- **O fim do capítulo (21/11):** ao sair pelos trilhos para os canais, os créditos do porte (a Valve e o porte
  pessoal), a tela de fim do capítulo 1, o save e a volta ao menu.

## 6. Como acelerar

1. **Um comando só:** `python tools/hl2/porte.py <mapa>` faz tudo, do `.xz_` ao `.elf`. Cada etapa guarda o resultado
   e só refaz o que mudou (pelo hash).
2. **Conferir no PC antes do emulador:** a cena convertida abre no Blender (pelo MCP) e numa folha de comparação (o
   original ao lado do convertido, em `05_CONFERENCIA`). O emulador fica para o que só ele prova.
3. **Os leitores em paralelo,** por subagentes do Claude Code, cada um com o seu teste.
4. **O escopo:** a estação primeiro; a física e o combate, depois de ela rodar no console.

## 7. O prompt para começar uma sessão nova do porte

```text
Você trabalha no porte de teste do Half-Life 2 (Xbox) para a engine do PS2 do repositório "vektor-engine-ps1-ps2".
Leia primeiro: CLAUDE.md, docs/ps2/REGRAS_DO_PS2.md, docs/ps2/HL2_PROMPT_MESTRE.md (este) e o bloco HL da
docs/FILA_MEGAPROMPT_2026-11-10.md (a seção 3 e a tabela de estado da seção 4). Responda em português do Brasil.

1. Uso pessoal: nada da Valve vai para o git nem sai da máquina. A extração e os testes ficam em <LOCAL_PORT_DIR>.
2. Nada de imitação: todo asset vem dos arquivos originais, com o hash no manifesto.
3. O eixo é declarado no objeto.json e convertido num lugar só (tools/hl2/eixos.py); nada de Y negativo à mão.
4. 30 fps fixos (queda30), a exceção do HL2 na seção 2 do REGRAS_DO_PS2.md.
5. ps2.vibrar em segundos (0.12, 190, 0.22).
6. Código só pelo Claude Code, pelo Edit e pelo Write; nada dos agy; nada do Source SDK, do vazamento nem do recompilado.
7. Um item da fila HL por vez, com o gate e o commit; o teste sai em .elf em <LOCAL_PORT_DIR>\2_JOGOS_TESTE.
```
