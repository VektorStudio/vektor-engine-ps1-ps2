# Item 51c — A engine do PS2 conferida pelo LESSONS_LEARNED

A fonte é o arquivo LESSONS_LEARNED.md da pasta PS2Docs-main que o usuário baixou (fora do repositório, em
Downloads). É um livro de regras práticas de PS2 tiradas de um jogo de verdade (o GS, o EE, o IOP, o SPU2, o ps2gl, o
recorte, o cartão e a diferença entre emulador e console). **O texto do livro não foi copiado:** cada regra abaixo foi
reescrita com palavras nossas, e a coluna "Cap." diz só o capítulo dele onde ela está. Cada regra foi conferida no
código da engine (`engines/ps2/modelo3d/src/`, o `engines/ps2/modelo3d/Makefile`, o `engines/ps2/modelo3d/linkfile` e o
C# de `src/Ps1Engine.Core/Ps2/`). Quando não achei a coisa no código, está escrito "não achei". Este documento não muda
código nem cria dívida: o que vale a pena fazer está no fim, em "O que falta", para o usuário decidir.

**Os nomes, em poucas palavras:** o **EE** é o processador principal (roda o jogo); o **IOP** é o processador de
entrada e saída (cartão, som, USB, disco), com os seus "módulos" (programas `.irx`); a **VU1** é o processador de contas
de vértice; o **GS** é o chip que pinta a tela, com 4 MB de memória própria (a **VRAM**); o **SPU2** é o chip de som; o
**DMA** é a cópia de memória feita pelo hardware sem o processador; a **CLUT** é a paleta de cores de uma textura; o
**RPC** é o pedido que o EE manda ao IOP; o **ps2gl** é uma biblioteca parecida com o OpenGL (um dos 3 jeitos de
desenhar da engine; o padrão é a VU1 com o microprograma próprio).

**As marcas:** ✅ a engine segue · ⚠ segue em parte (o porquê está escrito) · ❌ não segue ou falta (com o risco) · —
não se aplica (com o motivo).

## 1. GS: a tela, a VRAM, as texturas e a profundidade

| # | A regra (com palavras nossas) | Cap. | Onde a engine trata | Situação |
|---|---|---|---|---|
| 1 | A altura da tela tem de fechar páginas inteiras da VRAM (448 linhas fecham; 480 sobra meia página e invade o vizinho) | 5 | `engines/ps2/modelo3d/src/main.c` (linha 128: `TELA_A 448`; `IniciarGs`, linhas 499-525, reserva com `GRAPH_ALIGN_PAGE`) | ✅ a engine segue |
| 2 | A tela e o zbuffer (a profundidade) são reservados pela geometria de página do formato de cada um; o par de formatos tem de ser conferido | 5 | `engines/ps2/modelo3d/src/main.c` (`IniciarGs`: 32 bits com Z de 32, ou 16 com Z de 16 na tela 16; o `VRAMTEST` confere os endereços) | ✅ a engine segue (os pares usados têm a mesma geometria de página na cor e no Z; a prova no console está na seção 8) |
| 3 | Os registradores da saída de vídeo têm um dono só: não misturar o libgraph com o ps2gl | 5 | `engines/ps2/modelo3d/src/main.c` (todo `graph_set_*` fica dentro de `#ifndef PS2_DESENHO_PS2GL`, linha 1728); `engines/ps2/modelo3d/src/mundo_gl.cpp` (`Gl_Iniciar`, linha 66: só o `SetGsCrt` e as funções do ps2gl) | ✅ a engine segue |
| 4 | No 480p a ampliação horizontal da imagem (o "magH" do registrador DISPLAY) muda; deixar a do 480i deixa a imagem com o dobro da largura no console | 5, 17 | `engines/ps2/modelo3d/src/main.c` (`Video480p`, linhas 535-541: `graph_set_mode` e `graph_set_screen` do libgraph) | ✅ a engine segue (03/12, DT-495): o `Tela480pAcertar` escreve o DISPLAY1 e o DISPLAY2 com a ampliação 2 e 1280 de largura depois do `graph_set_screen`, como o `prds_tela.c` que andou certo no SCPH-90006; falta ver a engine no console |
| 5 | O 480p pode usar a mesma tela de 448 linhas do 480i | 5 | `engines/ps2/modelo3d/src/main.c` (`Video480p`: a mesma tela de 640x448) | ✅ a engine segue |
| 6 | A cor da borda fora da imagem (o registrador BGCOLOR) é escrita de propósito, em 64 bits, no endereço físico, e alguém cuida dela | 5, 17 | `engines/ps2/modelo3d/src/doutor.c` (linha 24: o endereço `0x120000E0`; `Fundo`, linha 263, e `Doutor_Barras`: só muda com as barras do Doutor ligadas e volta a 0 ao desligar) | ✅ a engine segue |
| 7 | O filtro contra o tremor do entrelaçado são os dois circuitos de leitura do GS na mesma tela, uma linha de diferença; só no entrelaçado, e os dois circuitos vão para a tela nova a cada troca | 5 | `engines/ps2/modelo3d/src/main.c` (`MostrarPronta`, linhas 566-570: `graph_set_framebuffer_filtered` a cada troca; no 480p, sem o filtro) | ✅ a engine segue |
| 8 | Mudar a posição da imagem na TV mexe nos dois circuitos (DISPLAY1 e DISPLAY2) juntos, senão a imagem fica dupla com o filtro ligado | 5 | `engines/ps2/modelo3d/src/main.c` (linha 1728: `graph_set_screen` pela opção de posição da tela) | ⚠ segue em parte: a engine usa o libgraph para isso; não conferi se ele mexe nos dois (o código dele não está no repositório) e não há prova no console |
| 9 | Trocar o arranjo da VRAM com o jogo rodando pede um ritual (esvaziar, refazer as vagas, tela preta na troca) | 5 | o `engines/ps2/modelo3d/Makefile` (`TELA ?= 32`: a tela de 16 ou 32 bits é escolhida no build) | — não se aplica: a engine nunca troca o arranjo da VRAM em tempo real |
| 10 | A tela de 640x448 não tem pixel quadrado na TV 4:3; a correção vai na projeção | 6 | `engines/ps2/modelo3d/src/main.c` (`AspectoTela`, linha 487: a proporção vezes 448/640); `engines/ps2/modelo3d/src/mundo.c` (linha 756: `create_view_screen` com essa proporção) | ✅ a engine segue |
| 11 | Na tela larga (16:9) a mesma compressão do 3D tem de valer para o 2D: o HUD e o texto são reancorados pelas bordas | 6 | `engines/ps2/modelo3d/src/fluxo.c` e `engines/ps2/modelo3d/src/main.c` (`Mundo_Aspecto` muda só a projeção 3D) | ❌ não segue: não achei ajuste nenhum para o 2D; na TV 16:9 o texto, as barras e as imagens do HUD ficam ~33% mais largos que o desenhado |
| 12 | O retângulo de "tela cheia" passa um pouco da borda de baixo e deixa o recorte do GS cortar, porque a regra de preenchimento pode perder a última linha | 6 | `engines/ps2/modelo3d/src/sala.c` (`Fade`) e `creditos.c` (`Creditos_Desenhar`, o fundo) | ✅ a engine segue: os dois retângulos de tela cheia passam 1 pixel da borda e o recorte do GS corta (o dos créditos em 03/12, CREDITOSTEST OK); os do bloom são cópias de textura, não tela cheia |
| 13 | Troca de estado custa mais que vértice: agrupar os desenhos pelo estado | 7, 17 | `engines/ps2/modelo3d/src/vu1.c` (`Objeto`, linha 217: um prefixo de estado por lote, e os lotes de um objeto juntos); `engines/ps2/modelo3d/src/texto.h` (o texto inteiro num pacote só) | ✅ a engine segue |
| 14 | Não formatar número com vírgula (`%f`) em texto que sai a cada quadro (a libc do PS2 já travou nisso) | 7 | `engines/ps2/modelo3d/src/fps.c` (linha 61: o FPS na tela só com inteiros); o `%f` só aparece nas linhas dos autotestes, uma vez | ✅ a engine segue |
| 15 | Para desenhar por cima de tudo, pôr o teste de profundidade em "sempre passa", não "desligar" o teste | 8 | `engines/ps2/modelo3d/src/sala.c` (`Fade`: o TEST com "sempre" e depois volta o GEQUAL do jogo) | ✅ a engine segue (no desenho próprio, pela VU1 ou pelo EE) |
| 16 | A mesma regra no ps2gl: o `glDisable(GL_DEPTH_TEST)` não é confiável lá (o ps2gl pode achar que desligou e o GS seguir testando) | 8 | `engines/ps2/modelo3d/src/mundo_gl.cpp` (linhas 281 e 418: o texto e a imagem por cima usam o `glDisable(GL_DEPTH_TEST)`) | ❌ não segue: no desenho pelo ps2gl o texto pode sumir atrás do 3D no console; o certo é o teste ligado com "sempre" e sem gravar a profundidade |
| 17 | Marcas no mesmo plano (decals) não se resolvem empurrando a geometria; a folga se calcula em unidades do zbuffer de verdade | 8, 33 | `engines/ps2/modelo3d/src/decal.h` (linha 17: `DECAL_ACIMA` = 1 cm à frente da superfície) | ⚠ segue em parte: o empurrão de 1 cm funciona com o zbuffer de 32 bits e o "perto" em 1 m; com o zbuffer de 16 bits, de longe, o 1 cm pode virar o mesmo valor de Z e a marca pisca |
| 18 | No GS o alfa 128 é o 1,0 (na textura, na paleta e nas cores fixas); 255 satura | 8, 10, 23 | `src/Ps1Engine.Core/Ps2/Ps2Projeto.cs` (linhas 389-390: a paleta com alfa 0x80); `src/Ps1Engine.Core/Ps2/Ps2Personagem.cs` (as paletas com 0x80); `engines/ps2/modelo3d/src/sala.c` (`Fade`: o alfa limitado a 128) | ✅ a engine segue |
| 19 | O filtro e a repetição de cada textura são escritos de propósito; textura de 1x1 e fonte usam o "mais perto" | 10 | `engines/ps2/modelo3d/src/mundo.c` (o TEX1 sem filtro em cada prefixo, linhas 779 e 1019; o reflexo com filtro e o CLAMP preso, linhas 2299-2326); `engines/ps2/modelo3d/src/mundo_gl.cpp` (o `glTexParameteri` em cada textura) | ✅ a engine segue |
| 20 | Num quadrado de textura (dois triângulos), a diagonal escolhida muda a costura no texto | 8 | `engines/ps2/modelo3d/src/texto.h` (cada letra é um SPRITE do GS) | — não se aplica: o texto usa o retângulo próprio do GS, que não tem diagonal |
| 21 | O tamanho da textura segue o tamanho na tela e o que cabe na VRAM; arte em tamanho de console, não de PC | 10, 12 | `engines/ps2/modelo3d/src/mundo.c` (texturas de 8 a 256 pixels de lado); `src/Ps1Engine.Core/Ps2/Ps2Orcamento.cs` (o orçamento da VRAM da sala) | ✅ a engine segue |
| 22 | Paleta de 256 cores: a ordem CSM1 é arrumada no build, o alfa é 0x80, cada textura tem a paleta dela e a paleta fica numa área de 32 bits de 16x16 | 10, 18 | `src/Ps1Engine.Core/Ps2/Ps2Projeto.cs` (linha 329: a troca dos bits 3 e 4 do índice, a ordem CSM1); `engines/ps2/modelo3d/src/mundo.c` (`CarregarUma`, perto da linha 3352: cada textura com a paleta dela); `engines/ps2/modelo3d/src/anel.c` (linhas 29-30) | ✅ a engine segue |
| 23 | Textura opaca em 16 bits (5551) economiza metade da VRAM | 10 | — | — não se aplica: a engine usa texturas de 4, 8 e 32 bits; o ícone do cartão em 16 bits (`src/Ps1Engine.Core/Ps2/Ps2Icone.cs`) é outro formato, da BIOS |
| 24 | O alfa guardado numa textura precisa estar na escala do GS (0 a 128) quando a biblioteca não converte | 10 | `engines/ps2/modelo3d/src/mundo_gl.cpp` (`Expandir`, linha 54: no ps2gl o alfa 0x80 vira 0xFF) | ⚠ segue em parte: hoje o ps2gl da engine só usa o alfa no teste (passa ou não), sem mistura, então não aparece; se alguém ligar a mistura nesse caminho, o alfa 0xFF dobra a força |
| 25 | Coordenadas de textura (UV) muito grandes tremem no console (o GS perde precisão); manter pequenas ou "enrolar" a parte inteira | 10, 22 | o importador em `src/Ps1Engine.Core/Ps2/Ps2Importar.cs` | ⚠ segue em parte: o terreno e a água não têm textura, então não sofrem; mas não achei limite nem "enrolar" do UV dos modelos importados |
| 26 | Um detalhe pequeno gerado por conta (um ponto num atlas de 16x16) pode não cair em nenhum centro de texel e sumir no console | 10 | `engines/ps2/modelo3d/src/mundo.c` (as texturas de 16x16 das partículas, da sombra e dos decals) | ⚠ não conferido: não achei teste que olhe os centros dos texels dessas texturas |
| 27 | Mipmaps (os níveis menores da textura): o endereço de cada nível vai com a textura, os níveis são refeitos depois de limpar a VRAM, a paleta é contada, o ajuste de distância é logarítmico | 11, 21, 25, 26, 33 | `engines/ps2/modelo3d/src/mundo.c` (linhas 1619 e 2542: `max_level = 0`) | — não se aplica: a engine não usa mipmaps (o preço é o chuvisco das texturas de longe, não uma regra quebrada) |
| 28 | A tela de 16 bits precisa do pontilhado (dither) do GS, ligado pelo ambiente de desenho e só no 16 | 11 | `engines/ps2/modelo3d/src/main.c` (`IniciarDesenho`, linhas 573-590: o pontilhado 4x4 só com a tela 16; nenhum outro código escreve esse registrador) | ✅ a engine segue |
| 29 | O zbuffer de 16 bits é grosso: superfícies próximas brigam | 5 | `engines/ps2/modelo3d/src/mundo.c` (linha 756: o "perto" em 1 m e o "longe" em 2000 m); `docs/ps2/COMO_CRIAR_JOGOS_PS2.md` (seção 23, a tela de 16 bits) | ⚠ segue em parte: o "perto" em 1 m ajuda; não achei aviso, na escolha da tela 16, de que paredes finas e decals podem piscar |
| 30 | Mistura com alfa 0 ainda reescreve a cor na tela de 16 bits (o pontilhado muda 1 degrau); um teste de alfa evita | 33 | `engines/ps2/modelo3d/src/mundo.c` (`PrefixoMancha`, linhas 1011-1023: a sombra e os decals misturam sem o teste de alfa) | ⚠ segue em parte: na tela de 32 bits não muda nada; na de 16, a borda transparente das manchas pode clarear ou escurecer 1 degrau |
| 31 | O anti-serrilhado de borda do GS em modelo opaco vira um contorno escuro | 14, 18 | `engines/ps2/modelo3d/src/mundo.c` (`.antialiasing = DRAW_DISABLE` em todos os desenhos) | ✅ a engine segue (desligado) |
| 32 | Cada TEXFLUSH (limpar o cache de textura do GS) faz o GS esperar: contar antes de culpar o preenchimento | 25 | `engines/ps2/modelo3d/src/anel.c`, `engines/ps2/modelo3d/src/efeitos.c` e `engines/ps2/modelo3d/src/mundo.c` (o TEXFLUSH só depois de subir uma textura) | ✅ a engine segue |
| 33 | A neblina do GS pelo valor F de cada vértice (ligar o FGE, o FOGCOL e escrever o F) e o cuidado de ela ser linear na tela | 19 | `engines/ps2/modelo3d/src/efeitos.h` (linhas 7-11: a neblina é feita por 8 camadas de tela cheia); `engines/ps2/modelo3d/src/mundo.c` (linha 1187: `.fogging = DRAW_DISABLE`) | — não se aplica: a engine não usa a neblina do GS |

## 2. EE, DMA e memória

| # | A regra (com palavras nossas) | Cap. | Onde a engine trata | Situação |
|---|---|---|---|---|
| 34 | O que o DMA vai ler tem de sair do cache para a RAM antes do envio e ficar sem mudar até o DMA terminar | 9, 30 | `engines/ps2/modelo3d/src/vu1.c` (`Vu1_Enviar`, linha 539: o validador e o envio com o FlushCache); `engines/ps2/modelo3d/src/doutor.c` (`Doutor_EsperarQuadro`, linha 304: o quadro termina no GS antes do próximo começar) | ✅ a engine segue (o quadro todo termina antes do próximo: mais seguro, mas sem trabalho em paralelo) |
| 35 | O buffer duplo só é reaproveitado depois que quem o leu terminou | 30 | `engines/ps2/modelo3d/src/vu1.c` (`Vu1_Comecar`, linha 131: 2 pacotes alternados, e a cadeia anterior já acabou) | ✅ a engine segue |
| 36 | O "cursor" do rascunho do quadro é do dono do quadro; um ajudante nunca volta o cursor (apagaria um desenho já enfileirado) | 9, 30 | `engines/ps2/modelo3d/src/vu1.c` (o pacote só é zerado no `Vu1_Comecar`; os ajudantes só acrescentam e conferem a sobra) | ✅ a engine segue (pelo que li; não achei ajudante que volte o cursor) |
| 37 | Todo bloco de dados que vai por DMA começa alinhado a 16 bytes, cada um, não só o primeiro do arquivo | 10, 34 | `src/Ps1Engine.Core/Ps2/Ps2Projeto.cs` (linhas 539-542: cada textura e cada paleta com `aligned(16)`); o `bin2c` do ps2sdk usado no `engines/ps2/modelo3d/Makefile` gera os vetores com `aligned(16)`; `engines/ps2/modelo3d/src/doutor.h` (o erro `ERR_ALIGN_16`) | ✅ a engine segue |
| 38 | O alinhamento é parte do formato do arquivo: o gravador completa com zeros, o leitor confere limites e lê byte a byte o que pode estar desalinhado | 34 | `engines/ps2/modelo3d/src/pacote.h` (o formato do PACOTE.BIN); `engines/ps2/modelo3d/src/pacote.c` (`ALINHAR` e `CABE`, linhas 97-98 e 178-179; `Le32` byte a byte; a soma FNV-1a) | ✅ a engine segue |
| 39 | Conferir o número real de registros de cada pacote GIF e as tags da cadeia de DMA | 32 | `engines/ps2/modelo3d/src/doutor.h` (`Doutor_ValidarCadeia`: as tags, os comandos da VIF, o alinhamento, o cache) | ✅ a engine segue |
| 40 | Geometria temporária grande não vai na pilha (estoura e parece outro erro) | 9 | `engines/ps2/modelo3d/src/mapa.h` (`ARENA_NIVEL`); `engines/ps2/modelo3d/src/mundo.c` (linhas 62-184: os vetores grandes na arena) | ✅ a engine segue |
| 41 | A RAM do EE e a VRAM falham de jeitos diferentes; medir as duas de verdade | 12 | `engines/ps2/modelo3d/linkfile` e `engines/ps2/modelo3d/src/mapa.h` (o mapa dos 32 MB); `engines/ps2/modelo3d/src/main.c` (o `MEMPICO`, linha 435; o `mallinfo`); o `VRAMTEST` e `engines/ps2/modelo3d/src/inspetor.c` | ✅ a engine segue |
| 42 | O tamanho dos buffers de vértices do quadro é contado e conferido, não chutado | 12 | `engines/ps2/modelo3d/src/main.c` (linhas 400-427: `PACOTEPICO`, `PACOTECHEIO`, `VU1CHEIO`) | ✅ a engine segue |
| 43 | A textura fica em dobro (na RAM do EE e na VRAM): saber disso de propósito | 12, 21 | `engines/ps2/modelo3d/src/anel.c` (o anel sobe de novo do EE a cada quadro quando não cabe) | ✅ a engine segue |
| 44 | O que o IOP escreveu na RAM do EE se lê pelo endereço sem cache (o cache pode ter o valor velho) | 16 | `engines/ps2/modelo3d/src/cartao.c` (`mcRead` em `s_buf`, linha 22, alinhado a 64) | ⚠ segue em parte: o buffer está alinhado à linha de cache, mas a engine não invalida o cache nem lê pelo espelho sem cache; fica por conta do libmc (não conferi o código dele) e os emuladores não mostram esse erro |
| 45 | Conta com 1/z perto de zero explode: limitar o tamanho na tela e pegar o NaN pelos bits (o `-ffast-math` apaga o teste comum) | 9, 13 | `engines/ps2/modelo3d/src/vu1.vsm` (linhas 43-44: a metade máxima da partícula; a "blindagem do recorte" no cabeçalho); `engines/ps2/modelo3d/src/doutor.c` (`Doutor_Matriz`, linha 221: o padrão de infinito/NaN); o `engines/ps2/modelo3d/Makefile` não usa `-ffast-math` | ✅ a engine segue |
| 46 | Conferir o tempo do quadro (dt) antes de usar, contra NaN e valores absurdos | 13 | `engines/ps2/modelo3d/src/ritmo.c` (a lógica anda em passo fixo de 60 Hz) | — não se aplica: a lógica não usa dt variável |
| 47 | Armadilhas do compilador: o nome `mips` vira número, o `.incbin` no Windows, a matemática do raylib num lugar só | 4 | o `engines/ps2/modelo3d/Makefile` (os arquivos embutidos vão pelo `bin2c`, sem `.incbin`) | — não se aplica: não há variável chamada `mips`, nem `.incbin`, nem raylib |
| 48 | Uma marca no começo do jogo diz qual versão e de onde rodou | 4, 18 | `engines/ps2/modelo3d/src/main.c` (linha 1857: `BOOT_OK` com a origem do ELF) | ✅ a engine segue |
| 49 | Escrever pacote do GS por tipos válidos da linguagem (não pelo "type punning", que o otimizador pode apagar) | 32 | `engines/ps2/modelo3d/src/vu1.c` e `engines/ps2/modelo3d/src/mundo.c` (os campos `dw` do `qword_t` e as funções do `packet2`) | ✅ a engine segue |

## 3. VU1, recorte e envio

| # | A regra (com palavras nossas) | Cap. | Onde a engine trata | Situação |
|---|---|---|---|---|
| 50 | O GS não recorta: alguém tem de recortar o que cruza o plano da câmera e a borda do GS (senão as coordenadas "dão a volta" e viram lixo) | 9 | `engines/ps2/modelo3d/src/recorte.h` (o recorte do EE: 6 planos, a borda em 0,99); `engines/ps2/modelo3d/src/vu1.vsm` (a entrada `VU1Motor_Recorte`, 5 planos; nas outras, o bit ADC apaga o triângulo como rede de segurança) | ✅ a engine segue |
| 51 | O máximo que o microprograma pode escrever é parte do contrato da entrada: o lote tem de caber no pior caso | 22 | `engines/ps2/modelo3d/src/vu1.h` (linha 41: 15 vértices por lote, pela conta 77 + 22n ≤ 448, com até 6 triângulos saindo de cada um) | ✅ a engine segue |
| 52 | Quando falta espaço, o que ficou de fora é contado e aparece no registro, não some calado | 22 | `engines/ps2/modelo3d/src/main.c` (linhas 411-427: `PACOTECHEIO` e `VU1CHEIO`); `engines/ps2/modelo3d/src/recorte.h` (o campo `faltou`) | ✅ a engine segue |
| 53 | O laço da VU1 não pode girar para sempre (um laço que termina por igualdade trava se a conta não fechar) | 22 | `engines/ps2/modelo3d/src/vu1.c` (linhas 223-224 e 1322-1323: o EE manda sempre 3 ou mais vértices, em múltiplo de 3 no recorte); `engines/ps2/modelo3d/src/vu1.vsm` (o recorte tem a guarda do lote vazio) | ✅ a engine segue (as outras entradas confiam no EE, que nunca manda lote vazio) |
| 54 | Se nada sai, o pacote leva uma GIFTAG com 0 vértices e o fim marcado (é válido) | 13, 22 | `engines/ps2/modelo3d/src/vu1.vsm` (`rec_fim`: o NLOOP recebe a contagem real, mesmo 0, com o EOP) | ✅ a engine segue |
| 55 | O componente w do registrador vf00 vale 1, não 0 | 22 | `engines/ps2/modelo3d/src/vu1.vsm` (o `VF00w` só aparece como "vezes 1" de propósito: o `div Q` e o `maddw`) | ✅ a engine segue |
| 56 | O truque de somar 0x7fff para ligar o bit ADC suja os bits onde fica o F da neblina | 19 | `engines/ps2/modelo3d/src/vu1.vsm` (linhas 182, 250, 342 e nas outras entradas: `iaddiu VI01,VI01,0x7fff`) | ⚠ segue em parte: hoje não faz mal, porque a engine manda XYZ2 e não usa a neblina do GS; se um dia usar o XYZF2, é preciso mascarar |
| 57 | O resultado da divisão (Q) com mais de um uso precisa de espera explícita | 22 | `engines/ps2/modelo3d/src/vu1.vsm` (o `div` seguido do `waitq` antes do `mulq`) | ✅ a engine segue |
| 58 | Os defeitos do VCL (o montador que reorganiza o código da VU): troca de ordem entre ponteiros, flags falsas | 22 | o `engines/ps2/modelo3d/Makefile` (linhas 238-240: o `dvp-as` monta o `vu1.vsm` escrito à mão) | — não se aplica: a engine não usa o VCL |
| 59 | Conferir a imagem final do microprograma: os endereços das entradas e o tamanho | 18, 32 | `engines/ps2/modelo3d/src/vu1.h` (linha 47: a tabela "VUT1" das entradas); `engines/ps2/modelo3d/src/doutor.h` (`DoutorVu1`: o tamanho do programa e o MSCAL fora dele) | ✅ a engine segue |
| 60 | A luz não pode jogar fora o alfa de cada vértice | 20 | `engines/ps2/modelo3d/src/vu1.vsm` (a luz multiplica só o RGB, `.xyz`; o alfa do vértice segue) | ✅ a engine segue |
| 61 | Microprograma novo: a conta conferida fora (no EE ou no PC), um teste isolado com xadrez, cruzando os planos | 22, 29 | `engines/ps2/modelo3d/src/vu1.c` (`Vu1_RecorteRef`, linha 1381, e `Vu1_TesteRecorte`, linha 1438; o `SKINVU`, o `LUZTEST`, o `MORPHVU` comparam com a conta do EE) | ✅ a engine segue |
| 62 | O EE decide o que vale mandar (o que está fora da tela não vai) | 23 | `engines/ps2/modelo3d/src/vu1.vsm` (linhas 18-19: só vai para a VU1 o objeto inteiro na tela); `engines/ps2/modelo3d/src/efeitos.h` (`Efeitos_NeblinaFimW`: além da neblina não desenha) | ✅ a engine segue |
| 63 | O nível de detalhe que economiza tira o material do envio de verdade (sumir com alfa 0 não economiza) | 26 | `engines/ps2/modelo3d/src/mundo.c` (`lod_n`: as versões reduzidas no lugar da inteira; o corte pela neblina) | ✅ a engine segue |
| 64 | Geometria parada é montada uma vez; só as partes que mudam ficam dinâmicas | 27 | `engines/ps2/modelo3d/src/pacote.h` (`PacoteLotes`: os lotes prontos da VU1 dos objetos parados) | ✅ a engine segue |
| 65 | A mesma imagem usada por vários materiais sobe uma vez só | 26 | `engines/ps2/modelo3d/src/mundo.c` (linha 6107: o autoteste confere "a textura subiu uma vez") | ✅ a engine segue |

## 4. IOP: o boot, os módulos e o USB

| # | A regra (com palavras nossas) | Cap. | Onde a engine trata | Situação |
|---|---|---|---|---|
| 66 | No boot sem o ps2link, reiniciar o IOP e esperar ele voltar antes de carregar os módulos que vão na memória do EE (senão um módulo diz que carregou e o serviço dele nunca liga) | 3, 17 | `engines/ps2/modelo3d/src/main.c` (linhas 1851-1856: só o `SifInitRpc` e os remendos; não achei `SifIopReset` nem `SifIopSync`) | ❌ não segue: o IOP fica com o estado de quem abriu o jogo (OPL, uLaunchELF, ps2link). Risco: o som ou o USB não ligarem só no console. Cuidado: o reset muda o que o OPL e o ps2link deixam funcionando, então precisa de um modo para cada um e teste no console |
| 67 | Os remendos do ps2sdk (SBV) vêm antes de qualquer módulo carregado da memória | 3 | `engines/ps2/modelo3d/src/main.c` (linha 1856: `sbv_patch_enable_lmb` e `sbv_patch_disable_prefix_check`; o `IOPPATCH` no registro) | ✅ a engine segue |
| 68 | A ligação a um serviço do IOP não pode travar: pedido sem espera, prazo curto (cada `nopdelay` custa ~17 ms) | 3, 30 | `engines/ps2/modelo3d/src/reverb.c` (linhas 25-32: o `sceSifBindRpc` que espera a resposta e até 100.000 `nopdelay`) | ❌ não segue: se o ps2snd não ligar, o jogo trava ali (o pedido espera para sempre, e o laço sozinho daria ~28 minutos) |
| 69 | O libsd.irx carrega antes do ps2snd.irx | 15 | `engines/ps2/modelo3d/src/som.c` (`Som_Iniciar`, linha 26: o libsd primeiro); `engines/ps2/modelo3d/src/reverb.c` (o ps2snd só depois; `engines/ps2/modelo3d/src/main.c`, linha 2797) | ✅ a engine segue |
| 70 | Conferir o número do módulo e o resultado dele ao carregar | 3 | `engines/ps2/modelo3d/src/som.c` (linhas 30-36: o id e o resultado); `engines/ps2/modelo3d/src/disco.c` (linha 115: só o id) | ⚠ segue em parte: o som, a rede e o USB conferem os dois; a pilha USB de armazenamento olha só o id |
| 71 | Sem o ps2link não há `printf`: deixar rastros que se vejam (cores na tela, registro guardado) | 3 | `engines/ps2/modelo3d/src/main.c` (linha 472: o registro vai para o cartão quando não há PC); `engines/ps2/modelo3d/src/crash.h` (a tela de crash); `engines/ps2/modelo3d/src/doutor.c` (as cores na borda) | ✅ a engine segue |
| 72 | Um vigia pelo VSync que, quando o quadro para, pinta na borda onde o jogo estava e se foi o DMA, a VU1 ou o GS que travou | 20 | `engines/ps2/modelo3d/src/doutor.c` (`Doutor_EsperarQuadro`, linha 304: depois de meio segundo, o `draw_wait_finish` espera para sempre) | ❌ não segue: um travamento da VU1 ou do GS deixa a tela parada sem pista nenhuma; a tela de crash só pega erro da CPU |
| 73 | Quem trata a interrupção do GS atende todas as causas ligadas, senão a próxima nunca chega e o jogo dorme para sempre | 20 | `engines/ps2/modelo3d/src/ritmo.c` (linha 59: só o VSync pelo INTC, que só conta) | — não se aplica: a engine não trata interrupção do GS |
| 74 | USB: a pilha nova (BDM) com o aparelho `mass0:`, esperar a montagem por um tempo limitado e separar "arquivo não existe" de "ainda montando" | 16 | `engines/ps2/modelo3d/src/disco.c` (`Disco_PrepararPasta`, linhas 96-131: carrega bdm, bdmfs_fatfs e usbmass_bd e tenta por até 4 s) | ⚠ segue em parte: a espera é limitada; mas não distingue o arquivo que não existe da montagem atrasada, e não carrega o iomanX nem o fileXio que o livro lista (usa o `open` do newlib) |
| 75 | DVD gravado não roda num PS2 sem modificação (o leitor devolve zeros) | 16 | `docs/ps2/TESTE_NO_CONSOLE.md` (linha 25: a ISO roda pelo OPL) | ✅ a engine segue |
| 76 | Ler arquivo e encher o som longe do laço que desenha | 16 | `engines/ps2/modelo3d/src/voz.h` e `engines/ps2/modelo3d/src/voz.c` (linha 125: a voz lê o disco numa thread própria); `engines/ps2/modelo3d/src/musica.c` (`Musica_Quadro`, linha 859: a música e o ambiente são gerados no laço do quadro, até 4 blocos por quadro) | ⚠ segue em parte: a leitura do disco está fora; a geração da música não. Um quadro muito longo pode faltar som |
| 77 | Módulo próprio do IOP (iopfixup, imports, sem chamadas do EE) | 16 | — | — não se aplica: a engine não tem módulo próprio do IOP |
| 78 | Os registradores do núcleo do SPU2 (mistura e efeito) têm donos combinados entre a música e os efeitos | 16 | `engines/ps2/modelo3d/src/reverb.c` (`ModoLibsd`: o canal de DMA combinado com o audsrv) | ⚠ segue em parte: o audsrv e o ps2snd mexem no mesmo SPU2; o canal de DMA foi combinado, os registradores de mistura não foram conferidos |

## 5. SPU2: os efeitos e a música

| # | A regra (com palavras nossas) | Cap. | Onde a engine trata | Situação |
|---|---|---|---|---|
| 79 | Para mudar a afinação (pitch) e o volume de cada voz ao vivo, usar o libsd/ps2snd direto, não o audsrv | 15 | `engines/ps2/modelo3d/src/som.c` (`Som_Tocar`, linha 137: o audsrv, com volume e lado por canal) | ⚠ segue em parte: volume e lado ao vivo funcionam; a afinação não muda com o jogo rodando (sem efeito de velocidade, sem variação de tom por golpe) |
| 80 | Afinação 0x1000 = 48 kHz; outra taxa pede outra base | 15 | `src/Ps1Engine.Core/Ps2/Ps2Projeto.cs` (linha 611: os efeitos em 22050 Hz) | — não se aplica: o audsrv calcula a afinação pela taxa do arquivo |
| 81 | O codificador ADPCM escolhe o melhor filtro por bloco, segue o histórico entre blocos, evita estouro e molda o ruído | 15 | `src/Ps1Engine.Core/Assets/Audio/VagAdpcmEncoder.cs` (linhas 84-103: o melhor filtro e deslocamento; o histórico igual ao do decodificador) | ⚠ segue em parte: não achei a moldagem do ruído ("noise shaping"); o som pode ter mais chiado que o necessário |
| 82 | As marcas dos blocos: o som de um tiro só marca o fim; o laço marca começo e volta | 15 | `src/Ps1Engine.Core/Assets/Audio/VagAdpcmEncoder.cs` (linha 62: 0x01 no último bloco) | ✅ a engine segue (os laços não usam o SPU2: o ambiente é misturado no EE) |
| 83 | Política de vozes: quem é roubado quando acabam, e vozes reservadas para laços e fluxo | 15 | `engines/ps2/modelo3d/src/som.c` (linha 141: `audsrv_ch_play_adpcm(-1, ...)` deixa o audsrv escolher) | ⚠ segue em parte: o audsrv escolhe o canal; a engine não reserva vozes nem decide qual som é cortado |
| 84 | Cada toque tem identidade própria (o número do canal mais um contador de geração), para um pedido velho não mexer no som novo do mesmo canal | 15 | `engines/ps2/modelo3d/src/som.c` (`Som_Mover3d`, linha 183, e `Som_Quadro3d`, linha 189: confere só o canal e qual som) | ❌ não segue: se o mesmo som tocar de novo no mesmo canal, um pedido antigo do Lua move ou muda o volume do toque novo |
| 85 | Subir um efeito ao SPU2 pelo endereço do IOP, num buffer só, e esperar a cópia terminar | 15 | `engines/ps2/modelo3d/src/som.c` (linha 66: `audsrv_load_adpcm`, com o FlushCache antes) | — não se aplica: quem sobe é o audsrv |
| 86 | O tamanho do pedaço do anel de streaming é um contrato com o arquivo e com a memória | 28 | `engines/ps2/modelo3d/src/voz.h` (`VOZ_PEDACO` e `VOZ_PEDACOS`: o pedaço em blocos inteiros de 16 bytes; o .VAG tem cabeçalho) | ✅ a engine segue |

## 6. Cartão de memória

| # | A regra (com palavras nossas) | Cap. | Onde a engine trata | Situação |
|---|---|---|---|---|
| 87 | Iniciar o cartão (libmc) antes do GL, porque ele reinicia o RPC e atrapalha os arquivos do ps2link | 14 | `engines/ps2/modelo3d/src/main.c` (linha 1876: o `Gl_Iniciar`; linha 1988: o `TesteCartao`, que inicia o cartão, vem depois) | ❌ não segue no desenho pelo ps2gl (nos outros não há GL): risco de o registro pelo ps2link falhar depois do cartão |
| 88 | Usar os módulos comuns do cartão (MCMAN e MCSERV), não os "X" | 14 | `engines/ps2/modelo3d/src/cartao.c` (`Cartao_Iniciar`, linha 45: os comuns; os X só com o multitap, com o motivo escrito) | ✅ a engine segue |
| 89 | Os buffers do cartão vivem até o fim do pedido e ficam alinhados a 64 | 14 | `engines/ps2/modelo3d/src/cartao.c` (linha 22: `s_buf` estático e alinhado; linha 84: o ícone; as variáveis do `P_INFO` estáticas) | ✅ a engine segue |
| 90 | Ler o resultado do cartão com cuidado (0 e -1 servem; -2 é sem formatar; muito negativo é sem cartão) | 14 | `engines/ps2/modelo3d/src/cartao.c` (`Cartao_Livre`, linha 62) | ✅ a engine segue |
| 91 | O save que a BIOS mostra precisa do icon.sys e do modelo .icn, gravados uma vez | 14 | `engines/ps2/modelo3d/src/cartao.c` (`MontarIconSys`, linha 93; o ícone na 1ª gravação da sessão); `src/Ps1Engine.Core/Ps2/Ps2Icone.cs` | ✅ a engine segue |
| 92 | Conferir o ícone 3D no navegador da BIOS de verdade (os eixos e a rotação dele são próprios) | 14 | `src/Ps1Engine.Core/Ps2/Ps2Icone.cs` | ⚠ não achei registro de conferência no navegador de um console de verdade |

## 7. Vídeo

| # | A regra (com palavras nossas) | Cap. | Onde a engine trata | Situação |
|---|---|---|---|---|
| 93 | O livro fala de vídeo só como modo de saída (480i, 480p, posição e filtro: as regras 4 a 9); não tem regra de MPEG, IPU nem Theora | 5 | `engines/ps2/modelo3d/src/mpeg.c` e `engines/ps2/modelo3d/src/video.c` | — não se aplica: não há regra do livro para conferir nesses módulos |

## 8. Emulador × console

| # | A regra (com palavras nossas) | Cap. | Onde a engine trata | Situação |
|---|---|---|---|---|
| 94 | Os modos de vídeo e os registradores da saída só se provam no console (o emulador esconde a ampliação errada e o par cor/Z ruim) | 17 | `tools/verify/ps2.py` (as rodadas no Play! e no PCSX2); `docs/ps2/TESTE_NO_CONSOLE.md` (o guia do console) | ⚠ segue em parte: o guia existe; os gates rodam só nos emuladores e os testes no console ainda esperam o usuário (como a DT-107 em `docs/DIVIDAS_TECNICAS.md`) |
| 95 | A precisão e o filtro das texturas também só se provam no console | 17 | os mesmos | ⚠ segue em parte: pelo mesmo motivo |
| 96 | O boot sozinho (disco, OPL, pendrive) se testa separado do boot pelo ps2link | 3, 17 | `docs/ps2/TESTE_NO_CONSOLE.md` (a ISO pelo OPL e o ps2link em seções separadas) | ⚠ segue em parte: os dois caminhos estão no guia; nenhum gate prova o boot sozinho num console |
| 97 | Cor errada: comparar o desenho por hardware e por software do PCSX2; se os dois erram igual, o defeito está nos dados | 17 | `tools/verify/ps2.py` | ⚠ não achei essa comparação no gate |
| 98 | Antes de caçar um objeto "sumido" no desenho, provar que ele existe naquele quadro | 13, 17 | o robô de QA e a fita (`engines/ps2/modelo3d/src/fita.c`; a seção 5 de `docs/ps2/MAPA_DA_ENGINE_PS2.md`) | ✅ a engine segue |
| 99 | Cada resultado diz o que rodou e o que ficou de fora; compilar não prova o desenho | 29 | `GATES.md` e `tools/verify/ps2.py` (as linhas OK, FAIL e SKIP; o SKIP não aprova) | ✅ a engine segue |

## 9. Outros (organização, medição e diagnóstico)

| # | A regra (com palavras nossas) | Cap. | Onde a engine trata | Situação |
|---|---|---|---|---|
| 100 | A parte do PS2 dá as ferramentas; as regras do jogo ficam fora dela e chegam como parâmetro | 2 | `engines/ps2/modelo3d/src/script.c` (o jogo no Lua chama a tabela `ps2`) | ✅ a engine segue |
| 101 | Cada desenho escreve todo o estado de que precisa no começo e devolve o que mudou | 2 | `engines/ps2/modelo3d/src/mundo.c` (os prefixos com TEX0, TEX1, ALPHA e ZBUF e o "volta" do reflexo, linhas 2299-2326); `engines/ps2/modelo3d/src/sala.c` (o `Fade` devolve o teste de Z) | ✅ a engine segue |
| 102 | Medir separado: o EE montando, a transferência, a VU1 e o GS | 23, 35 | `engines/ps2/modelo3d/src/doutor.c` (`Doutor_EsperarQuadro`, linha 304: os 4 tempos; o `DOUTORTEMPO`) | ✅ a engine segue |
| 103 | Comparar desempenho sempre pelo mesmo caminho na mesma cena | 25, 35 | `GATES.md` (G10, a rodada de percurso com 58 fps ou mais) | ✅ a engine segue |
| 104 | Rodar muitos ciclos de "descarregar e carregar" e medir a memória a cada um | 21, 29 | `engines/ps2/modelo3d/src/sala.c` (o `SALACICLO`, linha 330: o heap e a arena iguais a cada troca de sala) | ✅ a engine segue |
| 105 | O registro custa tempo: guardar curto e formatar longe do quadro | 35 | `engines/ps2/modelo3d/src/main.c` (`Log`, linha 146: cada linha faz `printf` e regrava o arquivo inteiro do registro no `host:`, até 64 KB) | ⚠ segue em parte: as linhas que saem durante o jogo são poucas (a cada 300 quadros), mas cada uma pode custar vários quadros pelo ps2link |
| 106 | O endereço de um crash se lê contra o mesmo ELF, com os nomes das funções | 24 | o `engines/ps2/modelo3d/Makefile` (linha 183: o build normal tira os símbolos com `--strip-all`); `engines/ps2/modelo3d/src/crash.h` (a tela mostra o EPC e o ra) | ⚠ segue em parte: a tela mostra os endereços, mas a cópia com os nomes só existe no build `DEPURAR=1` |
| 107 | Trocar a forma da geometria (lista para faixa) sem trocar os triângulos nem a diagonal | 31 | `engines/ps2/modelo3d/src/faixa.c` (`Faixa_Conferir`: os triângulos da faixa são os mesmos da lista) | ✅ a engine segue |
| 108 | Mundo grande: a origem do desenho é recentrada de uma vez, senão os números perdem precisão | 31 | — | — não se aplica: as salas são pequenas; não achei recentro e não faz falta hoje |

## Contagem

108 regras (ou grupos pequenos de regras) conferidas: **62 ✅**, **25 ⚠**, **7 ❌** e **14 —**.

Os 7 ❌: o HUD na tela larga (11), a profundidade do texto no ps2gl (16), o reset do IOP (66), a ligação ao ps2snd que
pode travar (68), o vigia de travamento (72), a identidade de cada toque de som (84) e o cartão depois do GL no ps2gl
(87).

## O que falta

Os ❌ e os ⚠ que valem a pena, com a dificuldade (P = pequena, M = média, G = grande). Nada disto foi feito: cada item
precisa do debate e do aval do usuário (regra 1 do `CLAUDE.md`).

1. ✅ (conferido 29/11: o `Reverb_Iniciar` já tenta 100.000 vezes e desiste) **A ligação ao ps2snd sem travar** (regra 68, ❌): o pedido sem espera e um prazo de 1 ou 2 s; se não ligar, o
   reverb fica desligado e o registro avisa. **P.**
2. **O reset do IOP no boot sozinho** (regra 66, ❌): o `SifIopReset` e o `SifIopSync` antes dos módulos, só no build
   do disco e do OPL, sem mexer no build do ps2link. Precisa de teste no console (o OPL também mexe no IOP). **M.**
3. ◐ (o `vigia.c` do MJ1 existe só no MeuJogoPS2; falta na engine) **O vigia de travamento** (regra 72, ❌): pelo VSync, depois de uns segundos sem quadro, a cor da borda diz onde o
   jogo parou e se o DMA, a VU1 ou o GS ficou preso. **M.**
4. **O HUD na tela larga** (regra 11, ❌): o texto, as barras e as imagens do 2D comprimidos como o 3D e reancorados
   pelas bordas quando a tela é 16:9. **M.**
5. ✅ (29/11: `Som_Identidade`/`Som_CanalDe`; o `ps2.som3d` devolve o canal com a geração e o `ps2.som_mover` velho não mexe no som novo) **A identidade de cada toque** (regra 84, ❌): o número do canal com um contador de geração no que vai para o Lua.
   **P.**
6. **O ps2gl: profundidade e cartão** (regras 16 e 87, ❌): o texto por cima com o teste em "sempre" em vez do
   `glDisable`; o cartão iniciado antes do `Gl_Iniciar`. **P.**
7. ✅ (AEC3, 27/11) **O registro mais barato** (regra 105, ⚠): acrescentar ao arquivo ou gravar só no fim, em vez de regravar tudo a
   cada linha. **P.**
8. ✅ (o `build/jogo_simbolos.elf` antes do strip) **O ELF com símbolos guardado** (regra 106, ⚠): uma cópia antes do `strip` ao lado do build, para ler o endereço da
   tela de crash. **P.**
9. **O teste de alfa nas manchas na tela de 16 bits** (regra 30, ⚠). **P.**
10. **O decal pela folga em unidades de Z** (regra 17, ⚠) e o aviso da tela de 16 bits (regra 29). **M.**
11. ✅ (29/11: `Ps2Importar.Enrolar`, com o teste) **O UV dos modelos importados** (regra 25, ⚠): tirar a parte inteira comum de cada triângulo no importador. **P.**
12. **A moldagem do ruído no codificador ADPCM** (regra 81, ⚠). **M.**
13. **A música e o ambiente fora do laço do quadro** (regra 76, ⚠): uma thread como a da voz. **M.**
14. ◐ (29/11: o resultado dos 3 módulos do pendrive é conferido; falta separar o arquivo que não existe da montagem) **O USB: separar "arquivo não existe" de "montando"** e conferir o resultado dos módulos (regras 70 e 74, ⚠). **P.**
15. ⏳ (29/11: sem a fonte do libmc aqui; o `mcRead` escreve o começo e o fim fora do alinhamento pela CPU, e invalidar o cache sem conferir apagaria isso) **O cache depois da leitura do cartão** (regra 44, ⚠): conferir o libmc ou invalidar o cache do `s_buf`. **P.**
16. **A política de vozes do SPU2** (regras 79 e 83, ⚠): vozes reservadas e quem é cortado; a afinação ao vivo pede
    trocar o audsrv pelo libsd nos efeitos. **M.**
17. **As provas no console** (regras 4, 8, 92, 94 a 96, ⚠): o 480p, a posição da imagem com o filtro, o ícone na BIOS
    e o boot sozinho. Depende do console do usuário (como a DT-107). **P** de código, o tempo é do usuário.
18. **O PCSX2 por hardware e por software no gate** (regra 97, ⚠). **P.**
19. ◐ (29/11: o retângulo do `Fade` passa 1 pixel da borda) **Pequenos** (regras 12, 24, 26, 56, 78, ⚠): o retângulo de tela cheia passando da borda; o alfa 0x80 também no
    ps2gl; um teste dos centros dos texels das texturas pequenas; a máscara do ADC se um dia vier a neblina do GS; os
    registradores de mistura do SPU2 entre o audsrv e o ps2snd. **P** cada.
