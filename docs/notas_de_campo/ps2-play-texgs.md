# PS2 no Play!: o desenho pelo GIF some depois da textura arrumada para o GS

## O diálogo e os créditos lidos da tela falham só no Play!, só pelo disco
- **O fato:** no emulador Play!, depois do retângulo com textura do `TEXGS` (a primeira textura do `PACOTE.BIN` v2 que veio
  arrumada para o GS, PSMCT32, numa tela de 16 bits), o desenho que o `DIALOGOTELA` e o `CREDITOSTELA` mandam direto pelo
  GIF (caminho 3, `dma_channel_send_normal`) não aparece na tela lida de volta: o que se lê é a imagem que já estava lá.
  Os testes que desenham pela VU1 (caminho 1) depois disso passam.
- **A prova:** 08/11/2026, a ISO do Farol da Ilha Cinza (a rodada "demo pelo disco" do gate ps2), sempre com os mesmos
  números ("dentro 99, fora 0; 16981 pixels amarelos").
  - No Play!: 182 ok e 2 falhas.
  - Com o `TEXGS` desligado: 183 ok, 0 falhas.
  - Com o `TEXGS` sem mandar o pacote: o diálogo passa.
  - Não muda nada:
    - esperar o FINISH gravando só o bit 2 do CSR;
    - regravar o TEX0 sem paleta no fim do pacote;
    - pôr o z do retângulo em 0.
  - **A mesma ISO no PCSX2:** passa no `TEXGS`, no diálogo e nos créditos (189 ok, 0 falhas).
  - O `draw_rect_textured`, o `draw_pixel_test` e o `draw_texturebuffer` do libdraw escrevem só o PRIM, o RGBAQ, o UV, o
    XYZ2, o TEST e o TEX0 (desmontados com o `objdump`). Nenhum estado do GS explica a falha.
- **Onde:** a ordem dos autotestes no `main.c` de `engines/ps2/modelo3d/src`: o `TEXGS` roda depois do `DIALOGOTELA` e do
  `CREDITOSTELA`. Com essa ordem, a ISO no Play! dá 184 ok, 0 falhas.
- **A armadilha:**
  - Um teste que lê a tela e falha só no Play! pode ser o emulador. Antes de mexer na engine, rode a mesma ISO no
    PCSX2 (`ps1cli ps2 run <projeto> --disco --emulador pcsx2 --until "PS2ENGINE:RESUMO"`).
  - Não ponha um teste de desenho direto pelo GIF logo depois de um desenho com textura arrumada para o GS.
  - A causa exata dentro do Play! não foi achada.
- **Fonte:** as rodadas acima, no Play! e no PCSX2. A falha não foi medida no console de verdade.

## A memória do disco do Farol no limite (09/11/2026)
- **O fato:** a ISO do Farol vai para o Play! com o heap quase no fim. Um `static Entidade guarda[64]` a mais (o
  COMPANHEIROTEST do I5, uns poucos KB) bastou para:
  - o `INTRO` falhar com "sem memoria para VIDEO/INTRO.M2V";
  - o `TEXGS`, o `IMAGEMTEST` e o `ESTRESSEGS` falharem no Play!.
  A mesma ISO no PCSX2 passava no `TEXGS`.
- **A prova:**
  - Sem o I5: 185 ok, 0 falhas.
  - Com o I5 e uma cópia por teste: 182 ok, 4 falhas.
  - Com o I5 e uma cópia só para os autotestes de entidade: 186 ok, 0 falhas.
- **A armadilha:**
  - Antes de culpar o emulador, conte a memória: nada de cópia `static` grande por autoteste. Os testes de entidade
    dividem uma cópia só (`guarda` no `entidade.c`).
  - O `ps1cli ps2 run --disco` espera só 40 s: com o vídeo de abertura tocando, passe `--seconds 120`.

## De novo em 11/11/2026: 12 KB de memória estática bastam
- **O fato:** os testes novos do décimo bloco (o eco, a gradação e o IK no scratchpad) somaram uns 13 KB de vetores `static`
  e a rodada "demo pelo disco" voltou a falhar no `TEXGS`, no `DIALOGOTELA`, no `CREDITOSTELA` e no `CAMADA2DTELA` (o
  Play!, a tela de 16 bits), mesmo com os testes novos desligados.
- **A prova** (a rodada sozinha, numa cópia, com o mesmo código do gate):
  - o código do último commit: 193 ok, 0 falhas;
  - o mesmo código com só `volatile char g_pad_teste[5120]` a mais: 0 falhas; com `[12288]`: as 4 falhas;
  - o mesmo código com só uma função a mais: 0 falhas (o tamanho do código não importa; a memória estática, sim);
  - o código novo com os três pacotes de teste num só e os dados do IK no heap (`memalign` e `free`): 195 ok, 0 falhas.
- **A armadilha:** a regra de cima vale também para pacote de autoteste e vetor de medida: um só `static` dividido entre os
  testes, ou o heap com `free` no fim. A causa exata dentro do Play! continua não achada (o heap tem 14 MB livres).

## De novo em 13/11/2026: 8 KB do cartão (P32)
- **O fato:** o save em duas cópias (P32) pôs um segundo buffer `static` de 8 KB no `cartao.c` (a leitura das cópias).
  Com ele, a rodada "demo pelo disco" do gate ps2 falhou no `TEXGS` (2048 de 2048 pixels fora da paleta), no Play!.
- **A prova** (a rodada sozinha, numa cópia, com o mesmo código do gate):
  - com o buffer `static`: o `TEXGS` falhou;
  - com o buffer no heap (`memalign` no começo do save ou da carga, `free` no fim): 197 ok, 0 falhas.
- **A armadilha:** a mesma regra de cima. Um buffer de trabalho que só vive durante uma operação vai para o heap e é solto
  no fim, nunca para um `static` do módulo.
