# PRDS, Unidade 2: a pesquisa e o inventário do que já existe (18/11/2026)

**O que é:** o levantamento das ferramentas livres do PS2 que o PRDS pode usar (com a licença, a versão e a manutenção)
e do que o projeto **já tem** pronto. O pedido do usuário (18/11): "Não vai criar nada do zero, é apenas pegar
ferramentas que já existem, reagrupar dentro da engine". Esta unidade mostra exatamente o que já existe e o pouco que
falta. Só leitura e pesquisa: nada foi compilado nem mudado.

**As fontes conferidas hoje:** a cópia local da fonte do ps2link (`tools/ps2/fontes/ps2link`, baixada pelo
`tools/ps2_setup/ps2link.sh`), a do ps2gdb (`tools/ps2/fontes/ps2gdb`), o ps2dev instalado (`tools/ps2/ps2dev/ps2dev`) e os
repositórios do GitHub (a API pública e os arquivos crus, lidos em 18/11/2026).

---

## 1. As portas do PS2Link: confirmadas na fonte

A dúvida da Unidade 0: as portas são 4711/4712 em decimal ou em hexadecimal? **São em hexadecimal.**

| Canal | Protocolo | Porta | Sentido | Onde está escrito |
|---|---|---|---|---|
| Os pedidos do `host:` (abrir, ler e gravar arquivos do PC) | TCP | **0x4711 = 18193** | o PC conecta no PS2 | `ps2link/include/hostlink.h` (`PKO_PORT`), `iop/net_fio.c:704` |
| Os comandos (`execee`, `reset`, `poweroff`...) | UDP | **0x4712 = 18194** | PC → PS2 | `hostlink.h` (`PKO_CMD_PORT`), `iop/cmdHandler.c:347` |
| Os logs (o `printf`) | UDP | **18194** | PS2 → PC, em **broadcast** (255.255.255.255) | `ps2sdk/iop/network/udptty/src/udptty.c` (`udp_send`) |
| O PS2NetFS (arquivos do console pela rede) | TCP | **0x4713 = 18195** | PC → PS2 | `ps2sdk/iop/fs/netfs/src/ps2fs.h` (`PS2NETFS_LISTEN_PORT`) |
| O stub do ps2gdb | TCP | **12** | PC → PS2 | `ps2gdb/ee/ps2gdbStub.c` (`GDB_PORT`) |

O `doc/ps2link-protocol.txt` do ps2client diz o mesmo: "Command (UDP) 0x4712 (18194)", "Request (TCP) 0x4711
(18193)", "Log (UDP) 0x4712 (18194)".

**Conclusão:** o intervalo **4750–4755** proposto para o PRDS **não colide** com nada disso (as ferramentas usam 12 e
18193–18195). Ele pode ser reservado na Unidade 4, **se ainda fizer falta** (veja a seção 4: pode ser que não).

---

## 2. As ferramentas livres

| Ferramenta | O que faz | Licença | Manutenção (último commit no GitHub) | No projeto | Compatível com o 9000x |
|---|---|---|---|---|---|
| **PS2SDK** (ps2dev) | O SDK: kernel, IOP, rede (`ps2ip`, `netman`, `smap`), cartão, som, `libdebug` | AFL-2.0 (o `LICENSE` do ps2sdk local) | ativo (17/11/2026) | **instalado**: `tools/ps2/ps2dev/ps2dev` (GCC 15.2.0) | sim: o projeto já roda os IRX nele (17/11) |
| **PS2Link** | O carregador que roda no PS2 e recebe o ELF pela rede; o `host:`; os logs | AFL-2.0 (o `LICENSE` local) | ativo (03/11/2026) | **compilado** por `ps2link.sh`; o pendrive pronto em `tools/bin/pendrive_ps2link/APPS/PS2LINK` (IP 192.0.2.80) | não testado (a U1, passo B) |
| **ps2client** e **fsclient** | O lado do PC do PS2Link e do PS2NetFS: `execee`, `execiop`, `reset`, `poweroff`, `listen`, `dumpmem`, `writemem`, `dumpreg`, `netdump`, `scrdump`, `gsexec`... | BSD (o `doc/license.txt`: "ps2client v3.0.0, Copyright (c) 2005 Naomi Peori", redistribuição com o aviso) | ativo (17/11/2026) | **instalado**: `ps2dev/bin/ps2client.exe` e `fsclient.exe`; usado pelo `Ps2Console.cs` | é do lado do PC |
| **ps2gdb** | O stub do GDB no EE pela rede | **só não comercial** (o `README`: "academic, research and non-commercial purposes only") | ativo (16/11/2026) | **compilado** por `ps2gdb.sh`, fora do git; só no build de depuração (a ISO recusa) | não testado (RD4). Limites do README: só o EE, um contexto só, sem Ctrl-C assíncrono; **o programa não pode chamar `SifIopReset`** |
| **PS2NetFS** | Os arquivos do console (cartão, pendrive) pela rede | AFL-2.0 (parte do ps2sdk) | ativo (o ps2sdk) | **instalado**: `ps2sdk/iop/irx/ps2netfs.irx`; nunca usado | não testado |
| **gsKit** | A biblioteca do GS (tela, texturas, fonte) | AFL-2.0 (o `README`) | ativo (16/09/2026) | **instalado** (`ps2dev/gsKit`), mas a engine **não usa**: ela desenha pelo `libdraw`/`libgraph`/`libpacket` e pela VU1 | sim. O PRDS **não precisa** dele: a leitura do GS já existe (`gs_leitor.c`) |
| **Open PS2 Loader (OPL)** | Abre as ISO e os ELF (a aba Apps) do pendrive, do HD ou da rede (SMB) | AFL-3.0 | ativo (13/10/2026); a última versão marcada é a v1.1.0 (2021), o resto sai em builds contínuos | é o jeito do usuário abrir tudo (regra 24) | **medido**: abre a bancada e as ISO (14–17/11) |

**As licenças para o PRDS:** tudo é AFL ou BSD, que deixa usar e distribuir, **menos o ps2gdb** (só não comercial). O
PRDS segue a regra que já existe: o ps2gdb só no build de depuração, nunca num disco entregue (DT-97).

---

## 3. O que o projeto já tem (não refazer)

### 3.1 No PC (C#, `src/Ps1Engine.Core/Ps2` e o Studio)

| Peça | O que faz | Onde | Estado |
|---|---|---|---|
| `Ps2Console` | Prepara o pendrive do ps2link (o `IPCONFIG.DAT`), manda o ELF (`ps2client execee`), lê as linhas `PS2ENGINE:`, reinicia, liga a depuração | `Ps2Console.cs`; `ps1cli ps2 console preparar\|enviar\|reiniciar\|depurar\|cartao` | commitado; nunca rodou no console |
| O 📡 Console do Studio (RD1–RD3) | A última foto da tela do console; os gráficos do console (FPS por sala contra 58, pior quadro contra 20 ms, o EE); o GDB dentro do Studio (pausar, passo, ler memória, pontos de parada) | `Ps2ConsoleAoVivo.cs`, `Views/Ps2ConsoleAoVivoPanel.cs`, `Views/Ps2DepurarConsolePanel.cs` | **pronto e testado, sem commit** (a sessão do Studio; espera o gate `ps2`, que hoje cai pelo `fisica.c` de outra sessão) |
| O servidor de rede do jogo online | UDP de verdade no PC, os reenvios, quem caiu, o UPnP | `Rede/Ps2RedeServidorUdp.cs`, `Ps2RedeServidor.cs`, `Ps2RedePacote.cs`, `Ps2RedeAnalisador.cs` | commitado (item 50) |
| O montador do relatório | Junta o `RELATORIO/` do pendrive numa página com as fotos | `tools/ps2_relatorio/montar_relatorio.py` | commitado (18/11) |
| O leitor da captura de quadro | Lê o `.bin` da cadeia de DMA de um quadro e separa os comandos | `tools/ps2debug/quadro.py` | commitado (M13) |
| O analisador da bancada | A frota, o laudo, a auditoria de segurança | `tools/bancada/` | commitado |

### 3.2 No console (C, `engines/ps2/modelo3d/src` e `engines/ps2/bancada`)

| Peça | O que faz | Arquivo | Serve à unidade |
|---|---|---|---|
| A pilha de rede do jogo | Carrega `ps2dev9`, `netman`, `smap`, `ps2ip-nm`, `ps2ips` de dentro do ELF; o `REDE.CFG`; o DHCP | `rede.c` (515 linhas) | U3, U5 |
| O pacote UDP do online | 32 bytes fixos com a versão, o tipo, a **sequência**, o **ack** com 16 bits de histórico e o **CRC-32**; o mesmo formato no PC | `rede_pacote.c/.h` ↔ `Ps2RedePacote.cs` | **U4**: já é metade do protocolo PRDS |
| O Doutor | O validador da cadeia de DMA, o tempo do quadro, os erros E70–E73 | `doutor.c` (555 linhas) | U8, U10 |
| O FPS | Os quadros por segundo pelo relógio do EE | `fps.c` | U10 |
| Os contadores do EE | O PCR0/PCR1 do COP0 (ciclos, cache, desvios) | `contadores.c` | U8 |
| A conta das alocações | `malloc` embrulhado: quanto cada quadro aloca | `malloc_conta.c` | U10 |
| O relatório da versão de teste | O registro por sala (FPS, pior quadro, lentos, heap), as fotos 640×448, no `host:` ou no pendrive | `relatorio.c` | U10, U13 |
| A leitura da VRAM do GS | Uma área do GS para a RAM do EE (Local → Host), com prazo em toda espera | `gs_leitor.c` | **U12**: a captura interna começa daqui |
| A captura de um quadro | A cadeia de DMA inteira e a tela num arquivo do `host:` | `captura.c` | U12, U13 |
| A tela de crash | A exceção do EE com os 32 registradores de 128 bits, na TV | `crash.c` | U9 |
| O menu de depuração e o inspetor | O menu na TV; as categorias de objetos | `depurar.c`, `inspetor.c` | U9, U10 |
| As sondas da bancada | O ROMVER, o Mechacon (`sceCdMV`), o modelo (`sceCdRM`), o i.LINK, **a temperatura** (S 0x03/0xEF), a RDRAM, o SPU2, o DEV9, o USB | `engines/ps2/bancada/src/sondas.c`, `sondas_geral.c`, `bancada_console.c` | U1, **U8** |

### 3.3 Na fila (aprovado, não feito)

- **RD4:** o teste do 📡 Console no aparelho, com o usuário. É **o mesmo passo** que a Unidade 3 precisa (o ps2link pelo
  switch). Fazer uma vez só.
- **O kit da Sony comparado** (`docs/pesquisas/2026-11-14_sdk_ps2_sony.md`, seção 3): provar o ps2link e o GDB no
  console (DT-94), o `gprof`, os contadores com rodízio, a linha do tempo do quadro, o leitor assíncrono. Os itens 1, 4
  e 5 dessa lista **são** partes do PRDS (U3, U8, U10): entram por aqui, sem fazer duas vezes.
- **BM7 / DT-466:** a bancada no aparelho. É o passo A do roteiro da U1.

---

## 4. O que o PRDS reaproveita, unidade por unidade

| Unidade | O que já existe | O que falta de verdade | Tamanho revisto |
|---|---|---|---|
| U3 comunicação | ps2link + ps2client + `Ps2Console` + o 📡 Console (os logs ao vivo, o `host:`) | o heartbeat e a volta depois de cair (o `ps2client` já tem o `-t` de prazo; falta a tela dizer "caiu" e religar); a prova no console | **P** (era M) |
| U4 protocolo | o pacote do online (sequência, ack, CRC-32) nos dois lados; os logs do udptty (linhas `PS2ENGINE:`/`RELAT:`) | decidir se o PRDS precisa de portas próprias: **com o ps2link**, tudo já passa pelos canais dele (log UDP 18194 e o `host:` TCP 18193). Portas próprias (4750–4755) só fazem falta **sem o ps2link** (o jogo aberto pelo OPL sozinho, a U11). Proposta: o v1 = os canais do ps2link + os tipos de linha já usados, escritos num documento; as portas próprias ficam para a U11 | **P a M** |
| U5 núcleo | `rede.c`, o carregamento dos IRX, o `Rel_Marco` | notar o IOP reiniciado (o ps2gdb avisa: nada de `SifIopReset` com ele); a lista das capacidades na partida | M |
| U6 aplicativo | **o 📡 Console do Studio já é o aplicativo** (RD1–RD3) | as sessões e o painel em abas dentro dele | P a M |
| U7 análise | o `Ps2RedeAnalisador`, o analisador da bancada, o `montar_relatorio.py` | juntar num motor só, com a classe de cada dado | M |
| U8 hardware | os contadores do EE, o Doutor, as sondas da bancada (a temperatura, o SPU2, a RDRAM) | mandar pela rede o que hoje vai para o arquivo; o SIF e o DMA ao vivo | M |
| U9 depurador | o ps2gdb, o RD3 (o GDB no Studio), a tela de crash | a exceção pela rede (o `netdump` do ps2link já existe) | P |
| U10 agente do jogo | o FPS, o Doutor, o `malloc_conta`, o relatório, o inspetor | as posições XYZ, as colisões, a IA e a animação pela rede (o resto já mede) | M |
| U11 adaptadores | o OPL (medido) | provar o que roda fora de um ELF nosso; o que não der, UNSUPPORTED | M |
| U12 captura | `gs_leitor.c`, `captura.c`, as fotos do relatório | mandar os quadros pela rede (poucos por segundo), medir o custo | M |
| U13 gravador | o relatório, a captura, o `montar_relatorio.py` | gravar a sessão inteira no PC e reproduzir | M |
| U14 validação | os gates `ps2`, `docs`, o PCSX2 | a rodada no console | depende do console |

**A conta do tempo, refeita:** com o reaproveitamento acima, o PRDS sai em **cerca de 6 a 9 sessões** (a estimativa de
antes era 8 a 12). O que dita o ritmo continua sendo o console: cada unidade da 3 em diante só fecha depois de rodar no
SCPH-90006.

---

## 5. Riscos e dívidas achados na pesquisa

- **O gate `ps2` está quebrado por outra sessão** (o `engines/ps2/modelo3d/src/fisica.c`, sem commit, não compila:
  `-Werror=double-promotion`). Tudo da U3 em diante que mexer na engine precisa do gate `ps2`; até a outra sessão corrigir,
  só o gate `docs` e os testes do PC passam limpos. O RD1–RD3 também espera esse gate para o commit.
- **O ps2gdb não aceita `SifIopReset`** no programa (o README de 2024): o IOP zerado derruba a rede do ps2link e o stub.
  A engine chama o `SifIopReset` na **volta ao título** (`VoltarAoTitulo`, `main.c`), que reinicia o ELF. Com o GDB ou o
  PRDS ligados pela rede, a volta ao título corta a conexão. Conferir no RD4 e tratar na U5 (o "IOP reiniciado" da
  Unidade 5 é exatamente isto).
- **Os logs do udptty vão em broadcast** (255.255.255.255:18194). Num switch comum chegam ao PC; numa rede com isolamento
  de clientes (Wi-Fi de visitante) não chegam. O PC precisa estar no mesmo segmento.
- **Os comandos `writemem` e `gsexec` do ps2client escrevem no console.** Pela Unidade 0 (o padrão é só leitura), o PRDS
  não expõe esses dois sem uma confirmação explícita na tela.
- **A licença do ps2gdb** (só não comercial): já tratada (só no build de depuração).

---

## 6. O que esta unidade não fez

- Não compilou nada nem rodou o ps2link (o console é a U3).
- Não conferiu o ID da versão do ps2sdk instalado (o arquivo `ID` do ps2sdk local está vazio); a data do pacote
  `tools/ps2/dl/ps2dev.tar.gz` é 13/10/2026.
