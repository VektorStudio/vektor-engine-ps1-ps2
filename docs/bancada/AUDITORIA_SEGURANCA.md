# Auditoria de segurança das bancadas (13/11/2026)

A pergunta: o `BANCADA.ELF` do PS2, o disco do PS1 (`bancada.cue`/`.bin`) e a pasta do pendrive podem estragar
("brickar") o console, ou eles só leem e diagnosticam?

**Resposta: só leem e diagnosticam.** Nenhum dos três grava na NVM nem na configuração do console, nenhum formata o
cartão, e nenhum grava fora da pasta `BANCADA/`. Cada registrador de hardware que a bancada usa para um teste volta ao
estado de antes. A prova é automática: `tools/bancada/auditar_seguranca.py` roda dentro do `python tools/verify/verify.py bancada`
e reprova o gate se achar qualquer um dos riscos abaixo.

## O que pode estragar um PS2 ou um PS1 por software, e o que a bancada faz com cada um

| Risco | Como estragaria | O que a bancada faz | Como é conferido |
| --- | --- | --- | --- |
| Gravar a NVM (EEPROM) do Mechacon | Região, modelo, ID e ajustes do leitor errados: o leitor ou o console param | **Só lê** (`sceCdReadNVM`) e guarda o backup `NVM_BACKUP.BIN` no relatório | O ELF ligado não tem `sceCdWriteNVM`, `sceCdWriteConfig`, `sceCdOpenConfig`, `sceCdWI`, `sceCdWM`, `sceCdWriteConsoleID`, `sceCdWriteClock` (lista `PROIBIDAS_PS2`) |
| Comando cru ao Mechacon | Efeito desconhecido | Só **um**, desde 13/11: a consulta da temperatura do PS2Temps (comando S `0x03`, subcomando `0xEF`, só lê o sensor). Nenhum outro (`sceCdApplyNCmd` fora do binário) | O desmontador confere que só a `Bancada_Temperatura` chama o `sceCdApplySCmd`. O código-fonte confere que há uma chamada só, com o `0x03` e o buffer `{0xEF}`. Qualquer outro comando reprova o gate |
| Configuração da BIOS | Idioma, fuso, tela trocados | Só lê o fuso (`configGetTimezone`) | Nenhum `configSet*` no binário. O `SetOsdConfigParam` vem com o ps2sdk, mas só a `PatchIsNeeded` o chama (ao abrir outro app): ela lê o valor, liga um bit, confere e **grava de volta o valor original**, na RAM do kernel, e não na NVM. O desmontador confere que ninguém mais o chama |
| Cartão de memória | Formatar ou apagar blocos perde os saves | Grava só `BANCADA/` (PS2) e os arquivos `B?BANCADA-*` (PS1). O único arquivo apagado é o de teste que a própria sonda criou. Com o cartão cheio, o teste não é feito (nada é apagado para abrir espaço) | `mcFormat`, `mcUnformat`, `mcEraseBlock`, `mcWritePage` fora do ELF; `format`, `_card_write`, `_card_clear`, `_new_card` fora do EXE do PS1; os nomes gravados no PS1 conferidos no código |
| Pendrive ou HD do OPL | Estragar o OPL, os jogos, as configurações | Escreve só em `OPL/BANCADA/` (cria a `OPL/` se faltar). O caminho recusa `..` e `/` no começo | O gate compara o hash de toda a árvore do pendrive falso antes e depois: só `OPL/BANCADA/` muda. A pasta entregue tem só `APPS/BANCADA/` |
| Registradores de hardware | Deixar o GS, o DMA ou a VU num estado ruim | Cada endereço tem o porquê na lista permitida: o CSR do GS (só o aviso de retraço), o BUSDIR e o VIF1_STAT (virados para ler a VRAM e devolvidos), o DMA do canal 1 (para no prazo), o scratchpad e as memórias das VUs (salvos e devolvidos palavra a palavra, com as interrupções desligadas), o espelho sem cache da RAM (só nos blocos do próprio malloc) | Todo literal de endereço no código da bancada **e nos arquivos da engine ligados no mesmo binário** (`texto.c`, `controle.c`, `gs_leitor.c`, `disco.c`, `usb.c`, `quadro.c`, `icone_ia.c`; no PS1, `vibra.c` e o motor do laudo) tem de estar na lista |
| Travar o console | Uma espera sem fim num leitor com defeito | Toda espera do leitor tem prazo (20 s, depois `sceCdBreak`); o retraço espera no máximo 40 ms | A auditoria reprova `sceCdSync(0)`, `CdSync(0, …)`, `CdReadSync(0, …)` e `sceCdDiskReady(0)` no código das bancadas |
| Abrir outro programa | Uma ferramenta de terceiros pode gravar no console | Só pela aba Ferramentas, com dupla confirmação (X e X) e o aviso na tela: "a bancada não controla o que elas fazem" | `LoadELFFromFile` é a única carga de programa, chamada só desse lugar |

## O módulo próprio do IOP (BC6, 14/11)

O `leitor_iop.irx` (fonte em `engines/ps2/bancada/iop`, embutido no `BANCADA.ELF`) mede o leitor no IOP. A auditoria
confere três coisas:
- **O que ele importa:** o `imports.lst` é a lista inteira do que o módulo liga no IOP. Cada função tem de estar na
  lista permitida: ler e buscar no leitor (`sceCdRead`, `sceCdSeek`, `sceCdSync`, `sceCdGetError`, `sceCdBreak`), o
  RPC, as threads, o relógio e a memória do próprio módulo. Um comando cru, uma gravação ou qualquer outra função
  reprova o gate.
- **As esperas:** toda espera tem prazo (20 s; depois, o `sceCdBreak` e mais 2 s). Ele não usa o `sceCdSync(0)`.
- **Os endereços:** ele não usa nenhum endereço de hardware (a mesma conferência dos literais do EE).

## A RAM do IOP e o som (BC18 e BC17, 14/11)

- **A RAM do IOP:** o `leitor_iop.irx` testa a RAM livre do IOP.
  - Ele reserva o maior bloco livre, menos uma folga de 256 KB para os outros módulos.
  - Escreve e confere dois padrões pelo segmento sem cache e devolve o bloco.
  - A parte ocupada por outros módulos não é tocada.
- **A memória de som:** o `som_iop.irx` (pasta `engines/ps2/bancada/iop_som`, sobre o `libsd.irx` do ps2sdk) testa a
  faixa dos sons, de 0x5040 até a área do reverb da engine.
  - Escreve, lê e confere pelo DMA do libsd, com prazo de 2 s em cada transferência.
  - Ele importa só o `sceSdInit`, o `sceSdVoiceTrans` e o `sceSdVoiceTransStatus`, além do RPC, das threads e do
    relógio. A auditoria confere o `imports.lst` dele com uma lista própria.
- **O tom guiado:** quem toca é o `audsrv.irx` do ps2sdk, uma onda quadrada de ~857 Hz por 0,5 s. Nada é gravado no
  console.

## As sondas novas do Geral (BC19 a BC24, 14/11)

- **O cartão inteiro (BC19):** lê todos os arquivos do slot 1 (`mcOpen` só leitura, `mcRead` e `mcClose`). Nada é
  gravado nem apagado.
- **A rede (BC20):** o `netman.irx` e o `smap.irx` do ps2sdk, só com o DEV9 no ar. Ela lê o MAC e o estado do link pelo
  `NetManIoctl`. Nenhuma pilha de rede é carregada, então nenhum pacote sai.
- **O infravermelho (BC21):** o `rmman2.irx` do ps2sdk e o `librm`, só nos SCPH-5x0xx e nos Slim. Só lê a tecla que
  chega.
- **As portas USB (BC22):** a pilha de armazenamento da engine (usbd, bdm, fatfs, usbmass_bd). Só abre e fecha a
  raiz do pendrive.
- **A camada do DVD (BC23):** o `sceCdReadDvdDualInfo` no módulo do IOP (na lista do `imports.lst`), as buscas e uma
  leitura, todos com prazo.
- **A bandeja (BC24):** o `sceCdTrayReq`, o mesmo efeito do botão, só nas FAT e só depois do X do técnico. Cada espera
  tem prazo (10 s para abrir, 10 s para fechar, 20 s para o disco ficar pronto). No gate é pulada.

## O modo de vídeo do PS2 (BC16, 14/11)

A bancada abre sempre no entrelaçado da região do console: 480i no NTSC, 576i no PAL. É o que a TV de tubo mostra pelo
cabo composto.

- **A troca:** L2 + R2 troca para o 480p, que só sai pelo cabo componente e serve ao conversor PS2→HDMI e às TVs que não
  aceitam 480i. A troca funciona em qualquer tela, menos durante as sondas.
- **A confirmação:** o modo novo só fica se o técnico apertar X em 15 s; sem o X, a bancada volta sozinha ao modo
  anterior. Assim uma tela preta nunca prende ninguém.
- **O que ela mexe:** só os registradores de vídeo do próprio libgraph (`graph_set_mode`, `graph_set_screen`), os
  mesmos que o `graph_initialize` já usa. Nada é gravado: no próximo boot, o modo é o entrelaçado de novo.
- **A saída de vídeo do console** (RGB ou componente) é **só lida** da RAM do kernel (`GetOsdConfigParam`). Em RGB, o
  menu avisa que o conversor HDMI pelo componente precisa de "Y Cb/Pb Cr/Pr", ajuste que o técnico muda no menu do
  console. A bancada nunca grava esse ajuste.
- **A margem da TV de tubo:** o texto do topo fica a 26 linhas da borda e o rodapé deixa ~44 linhas embaixo, fora dos
  ~5% que a TV de tubo corta.

## O disco do PS1

- **Arquivos:** só o `BANCADA.EXE`, o `SYSTEM.CNF` (que aponta para ele), o `PADRAO.BIN` (os dados de teste) e o
  `CDINDEX.BIN` (o índice de arquivos que o masterizador da engine grava).
- **O EXE:** começa com o cabeçalho `PS-X EXE`.
- **A gravação no console:** o disco não grava nada no console. Só o cartão recebe o relatório (1 bloco por sessão e
  o índice), e antes de gravar a bancada confere os blocos livres.

## O que o visual novo usa (pedido de 13/11)

- **A fonte do menu:** PT Sans Bold 14 (OFL), proporcional, gerada pelo `Ps2Projeto.GerarFonte` do Studio. Ocupa
  metade da VRAM da fonte antiga e fica dentro da reserva medida pelo alocador, antes das páginas que o teste do GS
  escreve. O TELATEST confere a fonte e a paleta depois de cada gravação.
- **Os painéis, a barra de progresso e a tela de carregamento:** retângulos chapados na tela que está sendo montada.
- **O modelinho 3D:** triângulos chapados, com a conta em C no EE, sem a VU0, sem textura e sem registrador novo.
  Não toca a VU (que a sonda testa), a VRAM testada nem a fonte.

## O visual do PS1 (BC15, 13/11)

- **O texto:** a fonte PT Sans fica na VRAM em x = 960, a faixa das fontes que a sonda da VRAM não testa (ela vai de
  x = 320 a 959).
- **A criancinha 3D:** a conta é em inteiros na CPU, sem a GTE. Ela é desenhada só no quadro (x < 320).
- **O bipe:** um bloco de 16 bytes na RAM do SPU em 0x1010, que toca na voz 23.
- **A sonda do som** (DT-471, 14/11, no Geral): testa a memória do SPU de 0x1040 a 0x7FFC0 por DMA, com prazo de 2 s
  em cada transferência. Ela deixa de fora os 4 KB do começo (as áreas que o SPU escreve sozinho), o bloco do bipe e o
  fim (o reverb do `SpuInit`, desligado). Depois toca o bloco do bipe só na esquerda e só na direita, na voz 22, com a
  pergunta guiada. Nada é gravado no console.

## O menu Ferramentas do PS1 (BC25, 14/11)

O TRIÂNGULO no menu abre a lista dos programas do disco (o `FERRAM.TXT`). Abrir um pede dois X e o aviso na tela:
"programa de terceiros: a bancada não controla o que ele faz". Depois o `LoadExec` da BIOS troca a bancada pelo
programa; para voltar, é preciso reiniciar o console. A bancada não grava nada antes de sair. Os programas de terceiros não
passam por esta auditoria, como no PS2.

## O que ainda não foi provado

- **Nada rodou num console real:** foi tudo no PCSX2 e no DuckStation (DT-466). Para rodar no console:
  - abrir a bancada pela aba Apps do OPL;
  - fazer o Rápido com um disco original;
  - gravar em "Os dois";
  - conferir `OPL/BANCADA/` no PC e o cartão.
- **Os riscos da auditoria valem para estes binários, não para outras ferramentas:** as da aba Ferramentas (PS2Temps,
  HDDChecker e outras) são de terceiros.

## Como rodar

```
python tools/verify/verify.py bancada
python tools/bancada/auditar_seguranca.py --ps2-elf tools/verify/saida/bancada/BANCADA_simbolos.elf \
    --ps1-elf tools/verify/saida/bancada_ps1/BANCADA.ELF --ps1-cue tools/verify/saida/bancada_ps1/bancada.cue \
    --pendrive tools/verify/saida/bancada/PENDRIVE --saida tools/verify/saida/bancada/AUDITORIA.md
```

## A revisão de correção (13/11)

Uma revisão linha a linha das duas bancadas achou 30 problemas: 6 críticos, 8 médios e 16 baixos. Nenhum deles
grava fora do lugar nem estraga o console. Eles davam **medidas ou relatórios errados**. Estão corrigidos, com o gate:

- **C1, o vsnprintf do PS1:** gravava o zero além do fim do buffer ao cortar o texto. Corrigido no SDK e com sentinelas no LAUDOTEST.
- **C2, a sessão do PS1:** regravava uma sessão antiga depois que o técnico apagava uma. Corrigido.
- **C3 e M5, o índice do PS2:** passava de 16 KB, era cortado e zerava a numeração. Agora:
  - o índice tem 128 KB;
  - a data no índice é curta;
  - um índice cortado não é regravado;
  - a sessão nunca cai em cima de uma pasta que já existe.
- **C4 e M8, os tempos do leitor do PS2:** davam a volta no relógio de 14,56 s, e as esperas não tinham prazo.
- **C5, o ps2dev9 carregado de novo:** dava "a baia não respondeu" falso.
- **C6, o 2º controle na vibração:** nunca era configurado, e o laudo culpava a linha dos motores do console. Corrigido nos dois consoles.
- **Os médios:**
  - M1: os analógicos medidos depois da zona morta;
  - M2: o CD de música aceito como disco de teste;
  - M3 e M4: o cartão cheio tratado como defeito ou como ausente;
  - M6: os zeros no RELOGIOS.CSV;
  - M7: o laudo do PS1 cortado sem aviso.
- **Os baixos:** B1 a B13 corrigidos. O B4 foi corrigido em parte: "controle presente" agora exige o controle lido de
  fato, mas a pressão e os motores ainda saem do pedido feito, e não de uma resposta conferida.
- **Ficam como suspeita, anotados na DT-472:**
  - B14: o leitor do GS com o prazo esgotado;
  - B15: a volta do relógio num quadro de mais de 14,5 s;
  - B16: o relógio do PS1 durante as operações lentas do cartão.
