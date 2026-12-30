# Notas do PS2 Developer Wiki (psdevwiki.com/ps2)

**Lido em 2026-10-14**, pedido do usuário: todas as páginas ligadas à página principal (93). O site bloqueia leitura
automática com a checagem do Cloudflare, então foi lida a cópia pública do Internet Archive de 2026-01-05 (a página do GS,
vazia nessa cópia, foi lida na de 2025). As notas abaixo são resumos próprios, não cópias. Cada página tem uma de três
marcas:
- **ENGINE**: muda ou confirma algo da engine (com o que foi feito);
- **REFERÊNCIA**: útil para testar no console ou para o usuário, sem mudar a engine;
- **FORA**: hardware de conserto, modelos, exploits ou programas sem relação com fazer jogos.

## O console do usuário (SCPH-90001)

- Chassi **R**, placa **GH-071-42**, BIOS **2.30** (a ROM marcada B6150B), região NTSC-U (final 01: NTSC 60 Hz).
- Um chip só, o **CXD2976GB**, com o EE, a RDRAM de 32 MB, o IOP, o SPU2 e a RAM deles. O GS fica separado (CXD2980BGB).
- O IOP é o **Deckard**: um PowerPC 405 que emula o processador do IOP (o MIPS R3000A) e informa a versão 3.0. Os módulos
  IRX da engine rodam nele (provado no console: a ISO de teste rodou pelo OPL).
- A BIOS 2.30 não aceita a atualização pelo cartão, então o FreeMcBoot comum não instala. O FreeDVDBoot está na lista do
  wiki como testado no SCPH-90001. A saída componente/RGB existe (ela só sumiu na BIOS 2.50 das TVs Bravia).

## Páginas

| Página | Marca | Resumo e o que foi feito |
|---|---|---|
| Emotion Engine | ENGINE | 294,912 MHz (é o `TICKS_S` do Doutor); cache de instruções de 16 KB e **cache de dados de 8 KB** (o texto do Gemini dizia 16 KB: Anexo B do documento mestre); scratchpad de 16 KB; 10 canais de DMA; o IPU decodifica MPEG-2 |
| Graphics Synthesizer | ENGINE | 147,456 MHz (metade do EE), 4 MB de memória embutida, 16 pixels por clock sem textura e 8 com; saída de 256x224 até 1920x1080; Z de 16, 24 ou 32 bits. Confere com a engine |
| EE+GS | REFERÊNCIA | O EE e o GS num chip só nos slim de 2004 a 2007; nos SCPH-790xx e 900xx o GS voltou a ser separado |
| IOP / Deckard / Deckard (TLB) | ENGINE | Até o SCPH-700xx o IOP é um R3000A a 36,864 MHz com 2 MB; do SCPH-750xx em diante, o PowerPC com o Deckard. Os ajustes de compatibilidade por jogo (o `PARAM2` do SYSTEM.CNF) não fazem falta para a engine: os módulos dela rodam no Deckard |
| Clocks | ENGINE | Cristal de 18,432 MHz; 393,216 MHz para o EE e a RDRAM; 54 ou 53,9 MHz de clock de vídeo para o GS. Confere |
| DRAM | ENGINE | 32 MB de RDRAM a 3,2 GB/s para o EE; o tamanho é informado pela syscall GetMemorySize (0x7F). A RAM do IOP é de 2 MB (no Deckard, 2 MB emulados) |
| SPU2 | ENGINE | 2 MB de RAM de som; no SCPH-900xx fica dentro do chip principal. Confere com o `audsrv` da engine |
| Memory Map | ENGINE | O 1º MB da RAM é do kernel; o espelho sem cache em `0x20000000`; o acelerado (UCAB) só de `0x30100000` em diante; a VU1 (código em `0x11008000`, dados em `0x1100C000`); os registradores privilegiados do GS em `0x12000000` (o BGCOLOR em `0x120000E0`, o CSR em `0x12001000`); os canais de DMA (VIF1 `0x10009000`, GIF `0x1000A000`, fromSPR `0x1000D000`). **Feito:** o validador do Doutor recusa dados de DMA no 1º MB e no UCAB abaixo de `0x30100000` |
| Interfaces | ENGINE | A prioridade dos 3 caminhos do GIF: PATH1 (VU1, XGKICK) > PATH2 (VIF1, DIRECT) > PATH3 (DMA do GIF). Confere com a ordem da cadeia da engine |
| USB | REFERÊNCIA | Controlador OHCI no IOP, só Full e Low Speed (até ~1,5 MB/s). O IOP trava com pacotes de 63 ou 64 bytes fora do alinhamento de 4 bytes (o USBD tem uma função alinhada). A engine usa os drivers do ps2sdk, que já cuidam disso |
| Device numbers | REFERÊNCIA | Os dispositivos do IOP (DEV1 a DEV9: ROM do DVD, ROM de boot, USB, SPU2, MechaCon, DEV9/SPEED) |
| Syscalls | ENGINE | A lista das syscalls do kernel do EE (SetGsCrt, os tratadores de exceção SetVCommonHandler/SetVTLBRefillHandler, FlushCache, GetMemorySize, MachineType...). Serve para a tela de crash (8.8, na fila) |
| ROM / Bios | ENGINE | Os arquivos da ROM (`rom0:`): os módulos do IOP, o `ROMVER` com a versão, a região e a data, o `XPARAM` dos ajustes do Deckard. O problema do FlushCache (t5/t6) é **só do modo PS1**. **Feito:** o jogo lê o `rom0:ROMVER` e o registra (CONSOLE) |
| SKU Regioning / Languages | ENGINE | O final do modelo diz a região: 00, 01, 05, 06, 07, 09, 10, 11 e 12 são NTSC 60 Hz; 02, 03, 04 e 08 são PAL 50 Hz. **Feito:** o `VMODE` do SYSTEM.CNF segue a região do projeto |
| System.cnf | ENGINE | `BOOT2`, `VER` e `VMODE`, nessa ordem, são obrigatórios; o nome do ELF vira a chave do histórico do console. **Feito:** `VER` e `VMODE` vêm do `ps2projeto.json` |
| ICN Files | ENGINE | O formato do ícone 3D do cartão. **Várias formas e a animação (DT-108, 2026-10-17):** as fontes abertas e a prova no navegador da BIOS em [ICONE_ANIMADO.md](ICONE_ANIMADO.md). Conferido com um ícone real da Sony (`Sys_net.ico` da pasta 1, 33.688 bytes, igual ao nosso cubo): o quadro da animação tem a forma, o número de chaves e as chaves (os "8 bytes desconhecidos" do wiki são a 1ª chave). **Feito:** o `Ps2Icone` agora segue o ícone real (o w da posição e da normal em 0, a cor de 0 a 128 com alfa 128, o bit 15 da textura ligado, ~16 unidades de altura) |
| Memory Card | ENGINE | O sistema de arquivos do cartão (superbloco, clusters de 1 KB, páginas de 512 + 16 de ECC, blocos de reserva, ECC de Hamming). **Conferido:** o formatador do `Ps2Cartao` grava os mesmos valores (teste novo) |
| PSU | REFERÊNCIA | O arquivo de exportação de save (o `Ps2Cartao` já exporta e importa `.psu`) |
| IRX / ERX / PAK / STAR Files | REFERÊNCIA | Os módulos do IOP (IRX, carregados pelo `SifLoadModule`/`SifExecModuleBuffer`, como a engine faz), as bibliotecas do EE (ERX, pouco usadas) e os pacotes de discos de utilidade |
| EELOAD / OSDSYS | REFERÊNCIA | O carregador de ELF da ROM e o menu da BIOS (os parâmetros de linha de comando dele) |
| CDVD Commands / CDVD Drive | REFERÊNCIA | Os comandos do leitor (N e S). A engine lê o disco pelo `cdrom0:` do ps2sdk |
| Games With Alternative Display Modes | ENGINE | O 480p é ligado nos jogos segurando △ + × depois do logo do PS2; só pelo cabo componente (YPbPr); um jogo PAL em progressivo sai em 480p, não 576p. Vai para o item 8.2 da fila (16:9 e 480p) |
| Peripherals | REFERÊNCIA | Os acessórios oficiais (DualShock 2 SCPH-10010, cartão SCPH-10020, cabos componente SCPH-10100/10490, multitap, mouse e teclado USB) |
| Network Adaptor / SPEED / DEV9C / Hard Drive | REFERÊNCIA | Rede e HD. Do SCPH-750xx em diante a rede fica dentro do IOP (Deckard), sem HD interno. O ps2link da engine usa a rede |
| Remote Control | REFERÊNCIA | O controle remoto do DVD (infravermelho SIRCS de 20 bits) |
| SKU Models / Versions / Chassis types / Motherboards | REFERÊNCIA | Os modelos, chassis e placas (o do usuário: SCPH-90001, chassi R, GH-071-42) |
| ConsoleID | REFERÊNCIA | O número de modelo guardado na EEPROM |
| OPL / FreeDVDBoot (+ lista) / FreeMCBoot / PS2 Independence / Vulnerabilities | REFERÊNCIA | Como rodar programas caseiros (já em `TESTE_NO_CONSOLE.md`) |
| Emulators | REFERÊNCIA | PCSX2 e AetherSX2 (a engine usa o Play! e o PCSX2) |
| Power Supply, Thermal, Heatsink, Fan, Thermal sensors, Test points, Pickups, MechaCon (+UART), DSP, RF-Amp, Drivers, SysCon, RTC, A/V out electronics, PSX, CXD9764GP, DVRP, Xfrom, Debugging Station, PlayStation 2 Tool, Sony WEGA, Sony BRAVIA, SCPH-50009, GScube, Arcade Boards, Prototypes, EyeToy, Modchips, Keys, Magic Gate, DNAS, PS1DRV, DVD Player, Utility Disc, HDD Utility Disc, Broadband Navigator, Network discs, PSX Update Disc, PS2 Teams, Applications, Removed | FORA | Conserto, fonte, refrigeração, leitor óptico, versões especiais, segurança, modo PS1 e discos de utilidade. Da página "Removed": o i.LINK, a baia de expansão e o IOP MIPS saíram dos slim |

## Para o usuário decidir (conflitos e limites)

1. **PAL 50 Hz (640x512):** a engine desenha sempre em 640x448 (NTSC). Num console PAL (finais 02, 03, 04, 08) a imagem
   sai com faixas pretas, e o `VMODE = PAL` só avisa a BIOS. Desenhar em 640x512 no PAL muda a tela, o zbuffer e a VRAM.
   Caminhos: (a) deixar NTSC (a maioria dos PAL slim aceita 60 Hz); (b) fazer o modo PAL de verdade (640x512, 50 Hz).
   **Decidido (2026-10-14): (a), só 640x448 NTSC.**
2. **Cache de dados de 8 KB** (o wiki) contra **16 KB** (o texto do Gemini, seção 2.2). O wiki está certo (o R5900 tem 8 KB).
   Nada na engine dependia disso; fica anotado no Anexo B do documento mestre.
3. **480p:** o wiki confirma que precisa do cabo componente. A sua BIOS 2.30 tem a saída componente. Está na fila (8.2).
4. **As marcas do cartão (`card_flags`):** o exemplo do wiki tem `0x52` (com o bit 0x10, "apagado = zeros"); o formatador
   do Studio grava `0x2B` (ECC e blocos ruins, apagado = 0xFF, como as imagens do PCSX2), que a BIOS do console aceitou no
   PCSX2. O resto do superbloco é igual ao do wiki (teste `Ps2PsdevwikiTests`). Só importa para as imagens de cartão do
   PC; um cartão de verdade é formatado pelo próprio PS2. **Mantido o `0x2B`** (a recomendação; o usuário não pediu mudança).
