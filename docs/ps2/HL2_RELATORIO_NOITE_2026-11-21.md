# O porte do HL2 para o PS2: o relatório da noite de 21/11/2026

O pedido do usuário: deixar o loop rodando de noite, convertendo a chegada à Cidade 17 para além do vagão e do pátio,
e no fim entregar o que falta para o jogo, as suspeitas e os riscos. Tudo o que está aqui é do **lado do PC** (os
conversores de `tools/hl2`); a engine do PS2 segue pausada desde 18/11 e não compila, então **nada rodou no PS2 ainda**.

## 1. O que ficou pronto nesta noite

- **O porte num comando só** (`tools/hl2/porte.py <mapa>`, pedido do usuário: o "quebra-cabeça" automático). Faz as
  texturas, o mapa com a luz, os props, a colisão, o céu e as falas com as legendas; pula o que já foi feito e grava um
  resumo. Os 5 mapas novos rodaram em ~2,5 minutos no total, sem nenhum erro.
- **A chegada à Cidade 17 inteira, do vagão até o caminho do laboratório do Kleiner:**

| Mapa | Áreas | Triângulos do mapa (com a luz) | Props (LOD 0) | Sólidos de colisão | Falas e sons | Segundos de fala |
|---|---|---|---|---|---|---|
| `d1_trainstation_01` (sem a sala 14) | 13 | 31.352 | 495 (133.806 tri) | 1.809 | 81 | 240,6 |
| `d1_trainstation_02` | 12 | 34.876 | 350 (85.537 tri) | 1.938 | 58 | 259,0 |
| `d1_trainstation_03` | 15 | 27.970 | 289 (61.126 tri) | 1.888 | 91 | 330,9 |
| `d1_trainstation_04` | 10 | 55.707 | 257 (91.384 tri) | 1.398 | 43 | 111,2 |
| `d1_trainstation_05` | 16 | 38.479 | 377 (90.068 tri) | 1.482 | 245 | 888,5 |
| `d1_trainstation_06` | 4 | 22.732 | 247 (91.293 tri) | 1.219 | 33 | 193,1 |

- **As fotos na simulação do PS2** (texturas de até 128 px, 640x448 em 16:9): `05_CONFERENCIA/hl4/estacao_areas_simulacao.png`
  (a alfândega, o saguão, o depósito e o vestiário da 01) e `05_CONFERENCIA/hl4/estacao_02_a_06_simulacao.png` (a
  entrada do jogador em cada mapa). Saem certas: as paredes, as escadas, as portas, os armários e a luz.
- **Antes da noite, no mesmo dia:** a luz por vértice, as texturas em 4 bits com exceções, o vidro, as luminárias, a
  luz dos props, o trem do jogador e o trajeto dele, a colisão, o céu, o esqueleto e as 893 animações dos NPCs, o
  policial andando na malha, as falas e as legendas em pt-BR (a 01), e o vídeo do G-Man em MPEG-2 (detalhes na
  `docs/pesquisas/2026-11-20_port_hl2_ps2.md`, seções 11 a 28).

## 2. O que falta para o jogo

### 2.1 Na engine do PS2 (depois da retomada de 18/11; o bloco HE da fila)

| Item | O que é | Por que o porte precisa |
|---|---|---|
| A retomada | a engine compilar de novo (o `fisica.c` e os arquivos sem commit de outra sessão) | nada do porte roda no PS2 sem isso |
| HL0 | o gate de percurso com o alvo de 30 fps e a saída em `.elf` | a prova de cada mapa |
| HE1 | a cor por vértice do Core até a VU1 | a luz assada e a dos props |
| HE2 | o mapa com muitos materiais (lotes por material) | o vagão tem 84 materiais; o limite hoje é 64 objetos com uma textura |
| HE3 | as texturas por área na VRAM | o pátio pede 828 KB contra ~753 KB livres na tela de 32 bits |
| HE4 | a transparência em ordem | os vidros, as grades, as folhas |
| HE5 | o jogador dentro do trem que anda | o começo do jogo (o trajeto já está gravado) |
| HE6 | a luz dos props chegando à engine | os bancos, os armários |
| HE7 | o vídeo em fluxo do disco | o G-Man (18,6 MB contra ~14,7 MB de heap) |
| HE8 | o céu desenhado | o alto da estação |
| HE9 | a colisão com planos, mais de 1.024 sólidos e sólidos que andam | a 01 tem 1.809 sólidos; o trem leva 76 |
| HL6 | os clipes na paleta de ossos da VU1 | os NPCs andando |
| HL7 | as entidades da cena, as falas em fluxo (`voz.c`), as legendas na tela | a história |
| HL11 | a abertura, o menu e os carregamentos | o fluxo do jogo |

### 2.2 No PC (ainda não decifrado ou não convertido)

- **As cenas coreografadas** (`scenes/*.xcd`): **decifradas em 21/11** (`tools/hl2/cenas_xcd.py`). As 1.837 cenas
  do disco leem até o fim e viram `03_CONVERTIDO/cenas/<cena>.json`, com cada ator, canal e evento (a fala, o olhar,
  o virar, o andar até, o gesto, a sequência, o gatilho) e o começo, o fim e os parâmetros. A duração das falas bate
  com a do som (mediana de 0,001 s). Falta a engine tocar o roteiro (o HL7 na engine).
- **As sequências dos NPCs:** as 156 sequências do policial (as atividades, as misturas, as camadas de mira e os
  parâmetros de pose) não foram decifradas; só as animações cruas. O movimento (o campo +20) e as regras de IK (+28)
  da descrição ficaram de fora.
- **Os outros personagens na malha:** só o policial foi conferido andando. Faltam o cidadão, o Barney, o Kleiner, a
  Alyx e o Breen na TV (os rostos com flex ficam parados: a boca parada é decisão do usuário).
- **A física** (`.phy`, o HL10) e **os nós da IA** (`.ain`): não decifrados.
- **As armas e o jogador:** os modelos de primeira pessoa, o pé-de-cabra, a pistola, o andar e o pulo.
- **O HUD, o menu, as fontes e as telas de carregamento do Xbox** (o HL11): não convertidos.
- **As transições entre os mapas** (`info_landmark`, `trigger_changelevel`): os mapas estão prontos um a um, mas a
  passagem de um para o outro com o jogador no lugar certo ainda não.
- **As legendas em pt-BR dos mapas 02 a 06:** feitas em 21/11 (223 legendas novas, fora do git em
  `03_CONVERTIDO/sons/<mapa>/legendas_ptbr.json`; o `vozes.py` não acha nenhuma fala com legenda sem tradução).

## 3. As suspeitas (a conferir)

1. **Os overlays** (`info_overlay`: os cartazes, as placas, o grafite) **foram resolvidos em 21/11**: o lump 45 lido
   (`Bsp.overlays`), cada um como um quadrado um pouco à frente da face, com a luz dela e a transparência
   (19 na 01, 20 na 02, 51 na 03, 4 na 04, 15 na 05, 12 na 06; os outros caem em faces fora do porte). Os cartazes, as
   contas, as pichações e as placas de perigo ficam em 4 bits, como o resto, por decisão do usuário (o cenário é quase
   apocalíptico; a comparação de 4 e 8 bits em `05_CONFERENCIA/hl4/cartazes_03.png`). Ainda **não são
   exportados os deslocamentos de terreno** (o lump 26).
2. **O bloco branco sem textura** na área 3 da 01: um material sem textura convertida. A 03 tem 26 materiais
   `sem_textura` e a 05 tem 2, mais 1 `xtf_ausente`: podem ser outros blocos brancos.
3. **O mapa 04 tem 55.707 triângulos com a luz**, quase o dobro dos outros: a luz por vértice pode ter cortado demais
   onde há sombra fina. Conferir antes de medir no PS2; a regra 12 permite subir o erro para 24 tons.
4. **O brilho e o ajuste de cor** foram medidos numa foto só (o vagão, de um vídeo do YouTube). Podem não servir para
   o resto da estação; conferir com fotos do Xbox de outras salas.
5. **A UV das entidades de pincel com origem** (as portas, o trem) usa o ponto já somado à origem; a luz usa o ponto do
   modelo. A foto do trem saiu certa, mas uma porta que gira pode mostrar a textura escorregando.
6. **A escala da luz dos props** (1.480) e o eixo z trocado do cubo de luz foram medidos no vagão; os NPCs e os props
   de fora podem precisar de outra conferência.
7. **As fotos das áreas 2 e 3 da 01** saíram escuras: a câmera caiu num `info_target` colado na parede. É da foto, não
   do mapa, mas vale uma foto melhor.
8. **O gate de documentos** passou a reprovar por arquivos sem commit de outra sessão (o P08 do PS1:
   `main_autotestes.h`, `main_data.c`). Os commits do porte não tocam nesses arquivos.

## 4. Os riscos

- **O orçamento do PS2 ainda não foi medido no console.** Os números (triângulos, VRAM, SPU2) estão aqui, mas os 30 fps
  só se provam no percurso do emulador e do console.
- **A memória de som:** as falas da 01 dão ~3 MB em ADPCM, e a 05 tem 888 s de fala (~11 MB). Tudo depende das falas
  em fluxo do disco; só os efeitos curtos cabem na SPU2.
- **Os props:** de 61 mil a 134 mil triângulos no LOD 0 por mapa. Sem o LOD e o recorte por área (a regra 12 e o HE2),
  não cabe a 30 fps.
- **A engine parada:** cada item do bloco HE é trabalho em C, e a fila da retomada vem antes. O porte não anda no PS2
  até lá.
- **O uso pessoal:** nada da Valve vai para o git. Tudo o que foi convertido fica em `<LOCAL_PORT_DIR>`, e as traduções
  também (derivam do texto da Valve).

## 4b. As respostas do usuário e o que mudou (21/11, de manhã)

- **O mapa 04:** os 55.707 triângulos eram da luz, não da geometria (12.142). O limite da luz subiu de 16 para 24 tons
  em todos os mapas (a regra 12 já pedia 24): a 01 ficou com 24.935, a 02 com 27.647, a 03 com 23.014, a 04 com 41.700,
  a 05 com 29.701 e a 06 com 18.336. Com 32 aparecem cunhas de luz nas paredes
  (`05_CONFERENCIA/hl4/mapa04_luz_16_24_32.png`). Para esconder ainda mais, o lightmap fino em duas passadas no GS (sem
  triângulo a mais) fica para a engine, só nas paredes escolhidas.
- **As emendas (a segunda pergunta):** as linhas retas e as cunhas nas paredes vinham de três coisas: o vértice de um
  pedaço pequeno na borda de um grande (a junção em T), a borda entre duas faces da mesma parede (cada uma com o seu
  bloco de luz) e a diagonal do quadrilátero entre cantos muito diferentes. As três foram acertadas em `tools/hl2/luz.py`
  (`cor_continua`, `soldar`, `melhor_diagonal`), sem triângulo a mais. Sem as emendas, o limite subiu para 32: a 01 com
  21.222, a 02 com 23.254, a 03 com 19.814, a 04 com 33.404 (40% a menos que os 55.707 do começo), a 05 com 24.854 e a
  06 com 15.779 (`05_CONFERENCIA/hl4/mapa04_emendas.png`). Os triângulos altos do 04 não são do lugar fechado da
  escada (a área 3, um prédio de 133 m com 9,7 mil): são da área 2, a parte aberta de 300 x 160 m, com 25 mil.
- **Os props:** o que conta é a área que o jogador vê, não o mapa inteiro. Pelo menor LOD do próprio arquivo e sem os
  pequenos de longe, a pior área cai de ~41 mil (a 01, área 10) e ~52 mil (a 06, área 2, com 14 trens parados) antes do
  recorte pela câmera, que tira mais da metade. Os números por mapa estão no `hl2_parametros.json`
  (`qualidade_secundaria.props_secundarios.medido_mapas_21_11`). O que pesa tem LOD pronto: os cabos (1.400 para 420),
  os trens, as treliças. A física dos props não muda (regra 12).
- **As falas:** os 11 MB da 05 são no disco, não na memória. Lidas em fluxo (como o Xbox faz), só o pedaço que está tocando fica na RAM
  (dezenas de KB; o tamanho exato sai na medida do `voz.c` no HL7), com a qualidade de 22 kHz escolhida. Não há o que cortar.

## 5. O próximo passo sugerido

Na retomada: a engine compilando → o HL0 (o gate de 30 fps em `.elf`) → o HE2 e o HE1 (o vagão desenhado com a luz) →
o HE5 (o trem andando) → a primeira foto no emulador. Do lado do PC, enquanto isso: as cenas `.xcd`, os overlays e as
legendas dos mapas 02 a 06.

## 6. A noite (21/11, sessão do porte): o vagão no PS2

**Feito, com o gate e o commit:**

- **O vagão com 60 objetos** (raio de 8 m em volta do jogador; `<LOCAL_PORT_DIR>\2_JOGOS_TESTE\hl2_teste`, fora do git): o
  percurso de 5 pontos a 59,9 fps, o pior quadro com 17 ms, no PCSX2. A luz assada do HL2 aparece nas paredes e no chão.
  A comparação antes e depois do HE1: `05_CONFERENCIA/gate_rapido/2026-11-21_HE1_antes_depois.png`.
- **HE1** (ec7e297b): a cor de cada canto do OBJ chega à VU1 (antes, a média da face). Com a cor por canto, as tiras
  juntam mais vértices: 27.789 viraram 24.198.
- **HE10, o P00, itens 2 a 4** (4b1dfc23; o item 1 é da sessão da engine, 22e3777c): a imagem no lugar depois da troca
  480i/480p, o letreiro da engine só nos builds de teste, o TEX1 do jogador volta ao padrão depois do desenho dele.
- **HE12** (4b1dfc23 e ec7e297b): o `"pacoteVu1Kb"` no `ps2projeto.json` dimensiona a cadeia da VU1 e o registro
  mostra o pico (`VU1PICO`). O vagão pede 518 KB e usa 768. O travamento antigo não se repetiu: o VU1CHEIO já
  degradava sem travar; o provável culpado era a VRAM cheia com a tela de 32 bits.
- **Gate ps2 inteiro:** ele achou uma regressão minha do HE1 (o objeto da IA com textura e sem UV perdeu a cor neutra),
  que foi corrigida e testada antes do commit. As falhas que sobraram já existiam no gate d1d da sessão da engine:
  - o VIDEOTEST (`th_decode_alloc`);
  - o TEXGS e o IMAGEMTEST da demo pelo disco.

**Os achados passados à sessão da engine (na fila dela):**

- **HE11:** 12 a 13 autotestes de tela leem preto em 480p (a leitura de volta da VRAM).
- **HE13:** sem o `"pacoteKb"`, os 2 pacotes do mundo pedem 5.215 KB cada. Com 60 objetos o malloc falha, o jogo segue
  com o pacote nulo e o desenho para (DOUTOR 0x10), sem a tela de erro. No projeto, o `"pacoteKb": 1024` resolveu: o
  pico do heap caiu de 13,4 para 7 MB.

**O que falta para o jogo (na ordem):**

1. HE2: o recorte por área e o limite de modelos e vértices.
2. A colisão do BSP (HE9); hoje os objetos não têm caixa.
3. O trem andando (HE5).
4. As falas em fluxo.
5. O resto da d1_trainstation_01: a alfândega, a sala de interrogatório e a praça.

**Os riscos:**

- **O console:** os 59,9 fps são do PCSX2. No console falta medir (regra 24).
- **O raio de 8 m não é o mapa:** a área aberta do mapa 04 tem 25 mil triângulos; sem o HE2 não cabe.
- **A pasta `C:\d\ps1_toolsss_extraido`:** 909 MB, da outra sessão. Apagar ou não é decisão do usuário.
- **As gravações do xemu:** ficaram para depois.
