# PS2: a leitura de 4 bytes desalinhados no EE (o lwl/lwr)

## A soma lida de um buffer desalinhado não bate com a calculada
- **O fato:** o gcc do EE (`mips64r5900el-ps2-elf-gcc -O2`) junta a leitura de 4 bytes em ordem little-endian
  (`p[0] | p[1] << 8 | p[2] << 16 | p[3] << 24`) num par `lwl`/`lwr` quando o endereço pode estar desalinhado. Os
  registradores do R5900 têm 64 bits (128 com os da MMI). Depois desse par, os 32 bits de cima podem não sair iguais aos de
  um valor de 32 bits feito pela conta (o `mult` da soma FNV deixa o valor estendido pelo sinal). O `bne` compara os 64 bits,
  e aí a soma certa é dada como errada.
- **A prova:** 08/11/2026, gate ps2. O `DIARIOTEST` e o `CADERNOTEST` passaram no gcc do PC e no Play!, mas reprovaram no
  PCSX2 ("volta 0, estragado recusado 0"): o arquivo gravado nunca era lido de volta. O `objdump` do `diario.o` mostrou o
  `lwl a1,3(a2)` e o `lwr a1,0(a2)` seguidos do `bne a1,v1`. Lendo os bytes por um ponteiro `volatile`, o `objdump` fica sem
  nenhum `lwl`/`lwr` e os dois testes passam no PC.
- **Onde:** o `LerU32` de `engines/ps2/modelo3d/src/diario.c` e o `LerU16` de `engines/ps2/modelo3d/src/caderno.c`.
- **A armadilha:** o teste no gcc do PC (x86) não pega, e o Play! também não. Todo leitor de formato que monta um número de
  bytes soltos, num endereço que pode ser ímpar (o fim de um arquivo, um campo depois de um texto), e compara com uma conta
  tem de ler byte a byte por um `const volatile unsigned char *`. Para conferir, rode o `objdump -d` do `.o` e procure
  `lwl`/`lwr`/`ldl`/`ldr`.
- **Fonte:** o assembly que o próprio compilador gerou; os registradores de 64 bits e a extensão de sinal das operações de
  32 bits do MIPS III, de que o R5900 deriva.

## O pacote do libdraw pequeno demais estraga o malloc
- **O fato:** o `draw_setup_environment` escreve perto de 15 qwords; com o `draw_primitive_xyoffset` e o `draw_finish`
  passa de 16. Num `packet_init(16, PACKET_NORMAL)` a escrita sai do bloco e estraga o controle do malloc logo depois
  dele. Na abertura do jogo não aparece (o heap ainda está vazio); chamado no meio dos testes, o malloc seguinte devolve
  NULL mesmo com megabytes livres.
- **A prova:** 08/11/2026, gate ps2. Uma chamada a mais do `IniciarDesenho` antes do `DIALOGOTELA` deu "sem memoria" em
  dezenas de testes seguintes (o diálogo, os créditos, o PACOTE, o vídeo), em todos os desenhos menos o ps2gl. A mesma
  rodada no Play! sem a chamada: 163 ok, 0 falhas; com a chamada e o pacote de 40 qwords: 163 ok, 0 falhas.
- **Onde:** o `IniciarDesenho` de `engines/ps2/modelo3d/src/main.c` (agora `packet_init(40, ...)`). O `imagem.c` usa
  `packet_init(16)` para o `draw_texture_transfer`, que cresce com o tamanho da imagem: ver a DT-454.
- **A armadilha:** o libdraw não confere o tamanho do pacote. Conte os qwords de cada `draw_*` (ou dê folga) e nunca
  confie que "funcionou na abertura": o estrago só aparece no próximo malloc.
- **Fonte:** a medida acima, no emulador; os `draw_*` devolvem o ponteiro do fim sem saber o tamanho do bloco.
