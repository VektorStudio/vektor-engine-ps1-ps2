# As regras da engine do PS2

Escritas em 07/11/2026, no porte completo da engine do PS1 para a do PS2. Valem para todo código em `engines/ps2`,
`projects_ps2`, nas classes `Ps2*` do `Ps1Engine.Core` e nas telas do PS2 do Studio, junto com as regras do `CLAUDE.md`
(a 2, nada é pronto sem prova; a 5, o FPS do PS2). A skill `testar-ps2` roda tudo o que prova estas regras.

## 1. O hardware manda

| Peça | Limite | Quem confere |
|---|---|---|
| EE (a CPU) | 32 MB de RAM; o pacote do quadro reserva a parte fixa (`MUNDO_QWORDS_FIXO`) | o `doutor.c`, o `PACOTEPICO` do percurso |
| GS (o vídeo) | 4 MB de VRAM: a tela, o Z e as texturas fixas; o resto passa pelo anel | o `VRAMTEST`, o `Ps2Orcamento` |
| SPU2 (o som) | 2 MB de RAM de som (1,5 MB para os sons do jogo) | o `SPU2CHEIO`, o `SonsBytesMax` |
| VU1 | o microprograma (`vu1.vsm`) e os 16 KB de memória de dados | o `VU1TEST`, os `ESTRESSE*` |
| O IOP do console de teste (16/11) | o SCPH-90006 é da série 9000x, depois do SCPH-750XX: o IOP é o PPC-IOP (PowerPC a 440 MHz, 4 MB) rodando o código MIPS pelo DECKARD, com o tempo aproximado (Copetti). O que roda no IOP (o som, o cartão, o disco, o SIF) pode medir diferente no console e no emulador | a bancada e o teste no console (a regra 24, DT-466) |
| A tela | 640x448 (480i), 480p e 16:9 pela opção | o `TELATEST`, o `VIDEOMODO` |
| GS por dentro (11/11; corrigido em 16/11 pelo RG6) | 8 pixels por ciclo com textura e 16 sem, a ~147,46 MHz (Copetti); a eDRAM com barramentos de 1024 bits (ler e escrever) e 512 (textura): o preenchimento é barato, o gargalo costuma ser o EE e a montagem dos pacotes | o `ESTRESSEGS`, o percurso |
| EE ↔ IOP (SIF) | 32 bits; o IOP (36,864 MHz segundo o ps2dev, 37,5 MHz segundo o Copetti: as fontes divergem, não medido) cuida do controle, do cartão, do disco e da SPU2 (48 vozes a 48 kHz): cada pedido ao IOP para o EE | o `ESTRESSESIF` |

Um módulo novo diz o custo dele (vértices por quadro, qwords do pacote, bytes de VRAM) no comentário do cabeçalho e,
se usa o pacote do quadro, soma a reserva na parte fixa (como o `TELAFX_QWORDS`).

## 2. O FPS: 60, nunca abaixo de 58

- Todo jogo declara o `PERCURSO` no `jogo.lua`; a rodada de percurso do gate pede 58 fps ou mais em cada ponto e nenhum
  quadro acima de 20 ms (a regra 5).
- A rota (`teste/rota.lua`) anda o jogo a pé e reprova o segundo andado abaixo de 58 fps.
- **A exceção do porte do Half-Life 2 (20/11, decisão do usuário):** o porte de teste do HL2
  (`docs/ps2/HL2_PROMPT_MESTRE.md`) roda a **30 fps fixos** (`"queda30": true`), porque a 60 as quedas no mapa, na
  movimentação e nas ações não teriam como ser evitadas. O percurso dele pede 28 fps ou mais de média em cada ponto e
  nenhum quadro acima de 50 ms (3 vblanks). Vale só para esse porte. Até o gate aprender o alvo de 30 (o item HL0 da
  fila), o percurso do HL2 é medido e mostrado, mas não aprova pelo gate.
- **A exceção do Raveltown (08/12, decisão do usuário: "registre exceção"):** o jogo de ação e terror em terceira
  pessoa `projects_ps2/Raveltown` roda a **30 fps fixos** (`"queda30": true`, 2 VSyncs por quadro). O percurso dele pede
  28 fps ou mais de média em cada ponto e nenhum quadro acima de 50 ms (o `fps_alvo` do `ps2projeto.json`, que o gate
  lê pelo `alvo_de_fps`: MJ12). Vale só para esse jogo; os outros seguem os 58 fps.
- O que pesa (a chuva, os efeitos de tela, muitos inimigos) liga pelo script e é medido com o percurso ligado.
- (I5, 11/11) A carga de personagens com skin: o jogo pode declarar `PERCURSO.carga = { n, ator }` e o gate mede, depois do
  percurso, n atores com skin em volta do jogador (`teste/carga.lua`, a linha `PERCURSO_CARGA` com o FPS e os tempos do EE,
  do DMA, da VU1 e do GS). Medido no Farol (Play!): 3 faroleiros de 2.000 triângulos e o jogador a 60 fps, pior quadro
  16,8 ms, o EE com 11,5 ms (o gargalo, se houver, é o EE e não a VU1).
- (I5) O script do jogo vai com no máximo 64 KB (`Ps2Projeto.ScriptMax`) somado ao que o gate junta (o percurso tem
  ~9,2 KB; o Mesh Depth fica a menos de 1 KB do limite): um teste novo do gate que não serve a todos os jogos fica num
  arquivo à parte (como o `teste/carga.lua`), e o gate reprova com a causa quando o build avisa "vai sem script".
- (I5) Nada de `static` grande em autoteste (o pacote de teste, o vetor de medida): a ISO do Farol no Play! perde o
  `TEXGS` e o texto com 12 KB a mais (`docs/notas_de_campo/ps2-play-texgs.md`). Um pacote dividido ou o heap com `free`.
- (I5) O scratchpad (0x70000000) não é memória livre: o libmpeg guarda o estado dele ali entre os vídeos. Quem usa a área
  guarda e devolve. O IK passar para o scratchpad não ganhou nada medido nos emuladores (0 a 3%, `IKSPRTEST`): fica na RAM
  até a medida no console dizer outra coisa.

## 3. Os três caminhos de desenho

O desenho pela VU1 é o do jogo; o pelo EE e o ps2gl também compilam e rodam no gate. Tudo o que é desenhado tem de
compilar nos três (`make`, `make DESENHO=ee`, `make DESENHO=ps2gl`). O que não aparece num deles diz isso no
documento e no autoteste (`SKIP` com o motivo), nunca some calado.

## 4. Cada módulo vem completo

Um módulo novo de `engines/ps2/modelo3d/src` só entra com tudo isto, no mesmo commit:

1. o `.c` e o `.h` com o cabeçalho que explica o módulo, o prefixo nas funções e nada de `malloc` no laço;
2. o autoteste `PS2ENGINE:X OK|FAIL` (a conta conferida de verdade, nunca um "OK" fixo), numa área `TESTE_*` do `main.c`
   e exigido pelo `tools/verify/ps2.py`;
3. a linha no `docs/ps2/MAPA_DA_ENGINE_PS2.md` e as funções `ps2.*` no `docs/ps2/COMO_CRIAR_JOGOS_PS2.md` (o gate
   `auditoria` cobra);
4. o objeto no `Makefile` da engine (os projetos recebem pelo "Atualizar engine");
5. a compilação nos três caminhos de desenho e o gate `ps2`.

O módulo que os agentes agy escrevem é conferido igual: compilado no PC com as mesmas opções (`-Wall -Wextra -Werror
-Wdouble-promotion -fsingle-precision-constant`), o autoteste rodado, o código lido antes de ligar.

## 5. A interface do PS2 responde

- Todo botão faz algo ou diz por que não fez (nada de `return` calado).
- O que demora (o Lua do PC, o build, o manual, a IA) roda fora da thread da interface, com o `Ocupado` num
  `try/finally` e a mensagem do erro no status.
- Quem grava o conteúdo avisa pelo `Ps2Conteudo`; quem mostra, ouve.
- A combinação de opções que o build recusaria é avisada na hora em que é escolhida.
- Teste do PS2 só em `tests/Ps2Engine.Tests`; nada do PS2 nos testes nem na janela do PS1.

## 5b. Medir aqui, no Windows (11/11/2026)

- O desenvolvimento é no PC com Windows: o ps2dev pelo Git Bash, o Play! e o PCSX2, e o console pelo ps2link. Número
  de desempenho só vale medido assim, nesta engine (o percurso, os `ESTRESSE*`, o gate `ps2`). Número de outra pilha
  (o kit de Linux e o PS2GL alfa de 2004, outros jogos) é referência, nunca meta nem limite (manual, seção 66).
- Todo caminho de desenho corta o triângulo que cruza o plano próximo ou a borda; nunca o apaga inteiro (o chão perto
  da câmera não some). O `RECORTETEST` prova no desenho pela VU1 e pelo EE; no ps2gl, o chão perto da câmera é
  conferido na foto do gate.
- A lógica anda pelo tempo medido (um passo por VSync, o `RITMO30`), nunca pelo número de voltas do laço do desenho.

## 6. O que nunca entra

Código, BIOS ou material da Sony (gate `material`); sucesso simulado ou `catch` genérico vazio (gate `antifake`); a
API do Lua em inglês (os nomes são em português, como `ps2.lanterna`, `ps2.clima`).

O Three.js ou um segundo interpretador ao lado do Lua no jogo (17/11/2026, o TJ3): o PS2 não tem WebGL, e o JavaScript
roda em ponto flutuante de 64 bits emulado no EE. JavaScript no PS2 só como projeto à parte (o AthenaEnv), nunca dentro do
`engines/ps2/modelo3d`. Os modelos chegam convertidos pelo Studio, não em glTF lido no console. A prova de como o jogo
fica é a prévia do PS2 no Studio ou o emulador, nunca um renderizador do PC. A análise:
`docs/pesquisas/2026-11-17_threejs_engines.md`.

## 7. Muitos NPCs (11/11/2026, o bloco U da fila)

O caminho dos dados no PS2: o EE (com o scratchpad de 16 KB dentro) monta os pacotes; o DMA leva da RAM (32 MB) para a
VIF1, que desempacota na memória da VU1 (16 KB, 1.024 qwords); a VU1 transforma e manda ao GS pelo caminho 1 (XGKICK);
o caminho 3 (GIF) leva ao GS o que não passa pela VU1 (o 2D, as texturas).

- **A lógica e o desenho separados.** O NPC fora da tela é só o registro leve (os dados quentes: a posição, o estado, a
  vida, o nó do caminho), num vetor fixo criado uma vez; os dados de desenho (a matriz, o clipe) só existem para os
  visíveis. Nada de `malloc` e `free` no laço do jogo (as entidades: `ENT_MAX`; a multidão: o U2).
- **Um modelo por tipo, não por NPC.** A malha, o esqueleto e os clipes ficam uma vez só na memória (os atores,
  `ATORES_MAX`). A malha vai à VU1 por referência (REF, sem cópia) a cada instância; só a paleta de ossos muda.
  Guardar a malha dentro da VU1 só serve para malha pequena: em 512 qwords cabem uns 170 a 250 vértices.
- **A IA por faixas de distância (o U1):** a distância ao quadrado no plano XZ (nunca a raiz no laço), as faixas com
  a frequência de cada uma e a divisão por máscara de bits entre os quadros ((n & máscara) == (quadro & máscara)), para
  o custo ser o mesmo em todo quadro; o passo da lógica é multiplicado pelos quadros pulados. Quem está na tela e
  agressivo roda todo quadro. A animação de quem não aparece não anda.
- **O scratchpad (0x70000000):** não é memória livre (o libmpeg guarda o estado dele ali, I5). Quem usa a área guarda e
  devolve, e só fica se a medida no percurso mostrar ganho (o IK: 0 a 3%, ficou na RAM).
- **O DMA da VU1:** o buffer duplo (BASE/OFFSET, o TOPS) deixa a VU1 transformar um lote enquanto a VIF1 enche o
  outro. Os vértices em 16 bits (UNPACK V4-16) cortam pela metade o tráfego da posição (o U3, se a medida mostrar
  ganho).
- **A prova:** todo jogo com muitos NPCs declara a carga no `PERCURSO` (a regra 5, 58 fps), com os NPCs em todas as
  faixas; a conta da memória e do DMA por tipo de NPC sai no `ps1cli ps2 npcs` (o U4). Os números de outros jogos não
  são meta (a seção 5b).
- **O que a engine tem (28/11/2026, medido no PCSX2):**
  - **As faixas (U1, `ps2.ia_faixas`):** até 15 m todo quadro, a cada 4 até 40 m, a cada 16 até 100 m, a cada 64
    além. Com 1.024 entidades espalhadas, a IA caiu de 1.024 para 340 rodadas por quadro, com a mesma distância
    andada (2,60 m no teste).
  - **A multidão (U2, `ps2.multidao`):** até 1.024 NPCs leves de 32 bytes num vetor fixo (32 KB, a lista de livres,
    sem `malloc`); só os 32 mais perto, até 30 m, viram entidade desenhada (o tipo `ENT_MULTIDAO`, sem IA nem dano).
    Com os 1.024 vivos e os 32 desenhados, o percurso deu 59,9 fps de média e o pior quadro de 17,0 ms.
  - **Conversar com um da multidão:** `ps2.multidao_promover` troca o NPC leve mais perto (até 3 m) por um NPC de
    verdade. A troca de sala não apaga a multidão: `ps2.multidao_limpar`.

## 8. A memória: a eDRAM do GS e a RAM do EE (16/11/2026, o RG2 da fila)

Os números desta seção são **medidos** nesta engine (o autoteste entre parênteses); os do Compêndio Mestre do usuário
(as metas de triângulos e de textura por asset) são ponto de partida de produção, nunca limite (a seção 5b).

**A eDRAM (4 MB) é uma só:** as duas telas, o Z, as texturas, as paletas (CLUT) e as reservas temporárias saem dela. A
conta é a do `VRAMTEST` e do `INSPETORVRAM`, nunca um exemplo de fora:

| Tela | O que sobra para as texturas (medido) |
|---|---|
| 16 bits (`"tela": "16"`, a dos jogos) | livre a partir de 1.720.320 de 4.194.304 bytes (`VRAMTEST`, tela 16) |
| 32 bits | livre a partir de 3.440.640 bytes: ~0,75 MB para as texturas (`VRAMTEST`, modelo3d) |

- **A imagem e o vídeo do IPU** (640 x 448 em 32 bits) reservam 1.146.880 bytes da eDRAM enquanto tocam (`mpeg.c`): o
  jogo que usa a imagem ou o vídeo deixa esse espaço livre. No Ponto Morto (15/11) as 46 texturas do cenário em 4 bits
  somam 601.600 bytes (`TEXTEST`), dentro do orçamento de ~700 KB que deixa a imagem do IPU caber.
- **Hoje a engine sobe as texturas de todos os objetos do jogo no boot**, não as da sala (DT-488): o orçamento de VRAM
  é o do jogo inteiro, até a DT-488 virar a carga por sala.
- **O cenário vai em PSMT4 (16 cores) e o personagem em PSMT8 (256)**, com a paleta em PSMCT32; a tela em PSMCT16 ou 32;
  a partícula e a imagem do IPU em PSMCT32. O PSMCT24 não é usado. **Mipmap não é usado** (a engine não sobe mipmap):
  a textura longe fica com o filtro e a neblina.
- **Uma alocação temporária devolve na ordem certa:** o `graph_vram_free` do ps2sdk libera "em ordem FIFO" (o
  `graph_vram.h`); a engine reserva e devolve a área do IPU sem outra alocação no meio (`mpeg.c`, `tela_video.c`).

**A RAM do EE (32 MB) tem o seu orçamento à parte** (`MEMMAPA` e `MAPATEST`; o Ponto Morto em 15/11): o programa até
7.792 KB (o bss com 2.340 KB), o heap com 14.703 KB, a arena do nível com 10.137 KB e a pilha com 128 KB.

- **Os 2 pacotes do quadro saem do heap.** O `pacoteKb` do `ps2projeto.json` dá o tamanho; 0 é o pior caso de todos os
  limites (5.215 KB por pacote: 10,4 MB do heap). Com personagens com skin, o mínimo vem do `PACOTE` ("o mínimo dos
  personagens": 1.810 KB no Ponto Morto). O jogo escolhe o `pacoteKb` pelo `PACOTEPICO` medido no percurso e no robô,
  com folga sobre esse mínimo, e confere o heap livre de cada sala (a linha `SALA ... heap livre`).
- **O que já se viu (15/11):** com o pior caso, o Ponto Morto ficou sem heap (os objetos posicionados, o vídeo e a imagem
  falharam: 640 KB livres); com 2048 tudo passa menos o `ESTRESSEGS` (DT-486, DT-489).
- **O registro (`LOG_MAX`) é de 96 KB** desde 16/11 (o Farol chegou a 66 KB com o percurso, o robô e a rota): teste novo
  que escreve muitas linhas soma ao registro do Farol; perto do fim, a rota perde o `ROTA FIM`.

## 9. A aparência: sem shader moderno (16/11/2026, o RG2)

- **Sem PBR, sem normal map:** a cor de cada vértice sai da cor base da textura, da cor por vértice e da luz da engine (a
  luz SH com 3 luzes e o ambiente na VU1, o `LUZTEST`; o Half-Lambert opcional, o `LUZHLTEST`; a luz assada,
  `ps2.luz_assada`). O que um material moderno faria com camadas vai pré-combinado na textura e na cor por vértice (o RG5).
- **O LOD:** `lod.c` reduz a malha por células (`Lod_Reduzir`), provado no `LODTEST` e no `LODTELA`. As faixas do
  compêndio (LOD1 ~60-75%, LOD2 ~30-45% dos triângulos) são ponto de partida; a troca de nível é medida no percurso.
- **A prova da aparência é a foto do jogo** (a regra 20: a tela como o usuário vê), não a prévia do Blender.

## 10. O acabamento do ambiente (16/11/2026, o RG5, pelo apêndice C do Compêndio Mestre)

O apêndice C do compêndio (a edição ampliada) pede o ambiente "usado" e de época, sem shader moderno. Cada regra diz o
que a engine já tem (o arquivo) ou fica como **a fazer**.

| Regra | No PS2 |
|---|---|
| As camadas do material (cor base, detalhe, trim, decal, cor por vértice, oclusão, luz) vão **pré-combinadas** na textura e na cor por vértice | a luz assada (`ps2.luz_assada`) e a cor por vértice das peças; a oclusão do Farol vem do PC (as linhas `OCLUSAO`) |
| Trim sheets: as UVs em faixas de escala certa num atlas de bordas, frisos e molduras | **a fazer** (é técnica de asset: o AS1 confere a escala da UV; a densidade de 32 pixels por metro é a regra 2 do `projects_ps2/PontoMorto/REGRAS_DE_TEXTURA.md`) |
| Decals: manchas, rachaduras, cartazes sem modelo novo | `decal.c` (`ps2.decal`, até 64 marcas, a mais antiga dá lugar) |
| Texto de placa e letreiro pela tipografia, nunca o texto que a IA desenha | a fonte do jogo (`texto.c`); a placa pedida à IA vem sem letras e o texto entra depois pela fonte |
| As faixas de distância pelo tamanho na tela, ligadas ao LOD | `lod.c` (`LODTEST`, `LODTELA`); a faixa pelo tamanho na tela ainda é por distância: **a fazer** |
| A neblina esconde a troca de LOD e o fim do mapa | `ps2.neblina` (a cor e o começo por sala); no Ponto Morto a escuridão faz esse papel (a filosofia, sem névoa) |
| A sombra de contato barata | `sombra.c` (a mancha embaixo do jogador, dobrando nos degraus) e `ps2.sombra_luz` |
| Reflexo, vidro e água falsos, com poucas camadas transparentes sobrepostas | `reflexo.c` (`ps2.reflexo`), as poças (`ps2.poca`) e o clima (`clima.c`) |
| O céu e o horizonte: nunca um vazio preto sem querer | **a fazer** no PS2 (o PS1 tem o degradê com estrelas); no Ponto Morto o preto é a escolha da filosofia |
| As regras de verdade da textura: emenda testada lado a lado, nada de normal map, sem sombra forte na cor base quando a luz é dinâmica, olhar no tamanho do console, alfa e paleta conferidos, a mestra e a do jogo separadas | o `conferir_texturas.py` do Ponto Morto e o `assets/fonte/` (a mestra) |

## 11. O disco no console e o jogo que o jogador vê (17/11/2026, o teste do Ponto Morto no SCPH-90006)

O primeiro teste de um jogo da engine no console do usuário (pelo OPL) mostrou erros que o emulador escondia e erros
de jogo que nenhum gate media. Cada um virou regra, para não voltar no próximo jogo.

**O disco**

| Regra | Como |
|---|---|
| O disco que vai para o console é sempre o da **entrega**, nunca o de teste | `ps1cli ps2 entrega` (`ENTREGA=sim`: sem os ~220 autotestes, que desenham na tela da TV e travaram o console no meio) |
| O disco tem um **ID de jogo** no BOOT2 | `Ps2Iso.IdDoJogo` (`H` + 3 letras + 5 números); o OPL usa o ID na arte (`ART/<ID>_COV.png`), na configuração e no nome |
| Antes de entregar, o boot da ISO de entrega no PCSX2 **sem o host:** até o menu, com a foto da janela | a skill `publicar-jogo` |
| DVD-R gravado não dá boot num PS2 sem modificação, com jogo nenhum | dizer ao usuário; o caminho é o OPL pelo pendrive |

**O título, o menu e o carregamento**

| Regra | Como |
|---|---|
| O título e o menu têm **arte própria** por cima de tudo; nunca o mundo de teste atrás do texto | a camada 2D (`ps2.imagem2d`, a arte em pedaços de até 256 px), tirada no `novo_jogo()` |
| O título tem **música própria**; o ambiente de uma sala não toca no menu | a 1ª faixa de `assets/musica/` (o compositor: `ps1cli ps2 compor`) |
| O jogo tem **tela de carregamento** | `assets/telas/carregando.png` (o boot) e o "CARREGANDO" do menu |
| O menu tem o **vídeo**: TV de tubo (480i) ou moderna (480p), com a volta sozinha ao 480i em 10 s | `fluxo.c` (`FLUXOTEST`) |
| Todo **vídeo** do jogo (a intro, a marca da engine, as cenas) é conferido **no console**, não só no emulador: os quadros mostrados iguais aos do arquivo | no SCPH-90006 a marca ficou parada no 1º quadro e no emulador andava (a versão de teste com o relatório no pendrive mede) |
| O vídeo vai na **proporção do original** (o 16:9 inteiro, com faixas numa TV 4:3), nunca cortado sem o usuário pedir | o mestre 16:9 do PS2 (`engines/marca/LEIAME.md`); a marca se desliga por jogo (`"semMarcaEngine"`) |

**O jogo (a lista que o agente confere antes de entregar; cada item sem resposta vira dívida)**

| Regra | Por quê (o que o usuário viu) |
|---|---|
| O mapa é **fechado**: ruas com casas dos dois lados, becos, esquinas que tapam a vista; nada de campo aberto | o mapa aberto derrubou o FPS e travou; o que não se vê não é desenhado (as salas pequenas, a oclusão) |
| **Nenhuma borda vazia**: todo fim de chão encosta em algo do lugar (casa, cerca, muro, mata, barranco) e, atrás, o céu e a silhueta dos morros, nunca o preto liso | 18/11: o chão de grama da praça acabava no vazio preto |
| A **versão de teste** vai junto da final: `ps1cli ps2 entrega --teste` (aba Apps), com o relatório no pendrive | o usuário traz o `RELATORIO/` e o `montar_relatorio.py` mostra até onde o jogo foi, o FPS por sala e as fotos |
| O chão **nunca é reto e liso** de ponta a ponta: relevo, meio-fio, pedra, buraco, desnível | "nada que perturbe a ordem reta e plana" (a regra 19 do PS1, agora também no PS2) |
| A **escala e a colisão do tamanho do modelo**: poste, árvore e casa com a medida real, a caixa de colisão colada no modelo | os postes e as árvores maiores que o modelo |
| A calçada vai **até a casa**, sem buraco nem faixa sem textura entre as peças | o "abismo" entre a calçada e a casa |
| O jogador **anda, corre e pula** com animação de corpo inteiro | o Tom só andava e o pulo era travado |
| A **barra de vida** básica em todo jogo com dano | `ps2.vida_hud` (a engine tem; o jogo tem de ligar) |
| O personagem tem **rosto e peças** (a regra 14), nada de boneco rígido | o Tom "sem rosto, sem nada" |
| O monstro **apoia no chão de verdade** (as mãos e os pés pelo IK no chão, sem atravessar) e as animações dele são revistas | as mãos do Sineiro atravessavam o chão |
| O terror **se ouve**: grunhidos, respiração, passos, estalos do monstro, além do ambiente | "não tem sons, grunhidos ou coisas de terror" |
| Texturas e objetos **com cara própria** (a filosofia do jogo), sem repetição visível no chão | as casas, o hidrante e o chão da 1ª sala genéricos e repetidos |

## 12. A luz é pintada, não calculada (22/11/2026, a regra 29 do CLAUDE.md)

O usuário, no porte do HL2: a iluminação, como a lanterna ou as lâmpadas, é um efeito de textura nos objetos em volta, e não uma luz emulada de verdade, para economizar o hardware.

| Luz | Como entra | Onde já existe |
|---|---|---|
| **Parada** (lâmpada, sol, teto, fogo fixo) | pintada antes: no PC (o lightmap, a oclusão) ou uma vez ao montar a sala, na cor dos vértices e na textura | o lightmap do HL2 vira a cor dos vértices (`tools/hl2/mapa.py`); a luz assada (`ps2.luz_assada`, `LuzAssada_Pintar`); os lotes prontos não passam pela luz do jogo |
| **Que se mexe** (lanterna, clarão do tiro, farol) | uma textura de mancha de luz projetada só nos objetos perto e dentro do facho; o resto do mapa segue pelos lotes prontos | a fazer: a lanterna projetada (HE19 da fila) |
| **Calculada de verdade** | só no personagem, nas armas na mão e no que se mexe perto da câmera | a luz SH de 3 luzes na VU1 (`LUZTEST`) |

**A prova:** o FPS da seção 2 e o EE por quadro no percurso, com a lanterna ligada e desligada. Nenhum objeto do mapa sai do caminho pronto só porque a lanterna passou nele.

**A exceção aprovada (08/12/2026, o usuário: "meio-termo", RV19 da fila): a luz viva** (`luz_viva.c`, `ps2.luz_viva`, `ps2.lanterna_viva`). O cenário continua pintado; só 2 luzes por setor (a emergência que pisca, a lâmpada que falha, o fogo) e a lanterna do jogador são calculadas por vértice no EE, e só nos objetos cuja caixa está dentro do alcance da luz (até 12 m; na lanterna, dentro do cone dela). A pintura tem um teto de 3 000 vértices por passo (perto de 1,7 ms do EE no Play!): o que passa dele é pintado no passo seguinte, em rodízio, e atrasa 1 ou 2 quadros. A casca vista por dentro (o túnel) é posta com `por_dentro` no `ps2.objeto`, senão nenhuma luz de dentro chega às paredes dela. O objeto alcançado sai da faixa, do LOD e do lote pronto enquanto a luz está nele e volta quando ela sai. Sem sombra (a luz atravessa a parede até o alcance). A água com a foto (`ps2.agua_foto`, RV32) soma a mesma luz viva nos pontos da malha dela (até 1 089 por quadro, só com a janela dentro do alcance; fora do teto dos 3 000). O especular do molhado fica para depois da medida no console. A prova: o FPS do passeio com as linhas `RAVELTOWN LUZVIVA` (pedaços e vértices pintados) e o autoteste `LUZVIVATEST`.
