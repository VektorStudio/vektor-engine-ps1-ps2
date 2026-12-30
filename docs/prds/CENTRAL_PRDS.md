# A Central PRDS (ES16, 19/11/2026)

**O que é:** uma ISO de PS2, aberta pelo OPL a partir do pendrive, que serve de ferramenta de teste e de diagnóstico, não
de jogo. Ela liga a rede, faz o ping com o PC, mede o hardware quando você pede e abre jogos (os de dentro do disco e os do
PC, trazidos pelo cabo). Ao abrir um jogo, a Central sai da memória e o jogo fica com o console inteiro. O jogo da
engine, aberto por ela, manda a telemetria (`PRDS:POS`, `PRDS:EVT`) ao PC pela rede.

O pedido do usuário (19/11): *"por isso tudo dentro de uma .iso ... Fazer ping? E medir cada detalhe do hardware, fps,
temperatura, e deixando uma área de seleção de arquivos que estará conectada a rede, para que ali dentro rode um jogo de
ps2 via rede e ele podendo enviar e receber dados de telemetria ... Me faça!"*. O visual pedido: *"estilo aquawave e
ethernetwave"*. Ele aproveita a tela do ps2link do PRDS3, que tem o vidro, as bolhas, as ondas de luz e os raios.

**Nenhum endereço de rede aparece:** nem o IP, nem a máscara, nem o roteador, nem o MAC, em lugar nenhum (na tela, no
registro do console, no registro do PC ou na telemetria). O gate reprova se aparecer.

---

## 1. As peças

| Peça | Onde | O que faz |
|---|---|---|
| A Central | `engines/ps2/prds/central/` (Makefile, `src/central*.c`) | o menu, a rede, as medidas, os jogos |
| A tela | `src/central_tela.c` | o desenho em 640x448 pelo GS: o degradê, os raios, as ondas, as bolhas, o vidro, o anel |
| A rede | `src/central_rede.c` | o lwIP **no EE** (`-lps2ip`, `netman`, `smap.irx`), numa thread própria; o protocolo com o PC (TCP 4750) |
| As medidas | `src/central_medidas.c` | a BIOS, a RAM, a VRAM, o EE, a VU0, as memórias das VU, o DMA da VIF1 e do GIF, a temperatura |
| O lado do PC | `tools/prds/central_pc.py` | responde ao ping, oferece os ELF da pasta `tools/prds/jogos/`, manda o escolhido com o CRC32, grava a telemetria |
| A análise | `tools/prds/telemetria.py` | lê o registro do PC: o FPS da Central, as medidas e o caminho do jogo, sala por sala |
| A montagem | `tools/prds/montar_central.py` | compila a de entrega e grava a pasta do pendrive (a ISO em `DVD/` e o `PRDS/PRDS.CFG`) |
| O gate | `tools/verify/central_prds.py` (`verify.py central`) | as duas rodadas no PCSX2 (seção 5) |
| No jogo da engine | `engines/ps2/modelo3d/src/telemetria.c` (`Telem_RedeArg`, `Telem_RedeQuadro`), duas linhas no `main.c` | com o argumento `PRDS=<PC>:4751`, liga a rede do jogo e manda as mesmas linhas da telemetria ao PC por UDP |

### Por que a rede da Central roda no EE

No ES2 (19/11), a rede do jogo pela ponte do IOP (`ps2ip-nm` + `ps2ips`) entregava os bytes **zerados** no `recvfrom`, no
PCSX2. A Central não usa essa ponte: o lwIP roda no próprio EE (o `libps2ip` do ps2sdk, como o exemplo `tcpip-dhcp` do
ps2sdk), e o netman leva os pacotes do `smap.irx` ao EE. O ping, a lista e os 2,5 MB do jogo chegaram certos (o CRC
conferido). O jogo continua com a rede dele. A telemetria do jogo só **manda** (UDP), e mandar sempre funcionou. O
defeito 1 do ES2, o `fcntl(O_NONBLOCK)` com o valor do newlib, ficou consertado no `rede.c` (o `FIONBIO` com o 1 do lwIP).
O defeito 2, os bytes zerados na recepção do jogo, continua aberto no ES2.

### O protocolo (TCP 4750, linhas de texto)

| A Central manda | O PC responde |
|---|---|
| `OLA CENTRAL <versão>` | `OLA PC <versão>` |
| `PING <seq> <ticks>` | `PONG <seq> <ticks>` |
| `LISTA` | `ARQ <bytes> <nome>` (uma por jogo) e `FIM <n>` |
| `PEGA <nome>` | `DADOS <bytes> <crc32>` e os bytes; ou `ERRO <texto>` |
| `PRDS:CENTRAL ...`, `PRDS:HW ...`, `PRDS:PING ...` | nada (grava no registro) |
| `TELA <número> <largura> <altura> <bytes>` e os bytes | nada (o monitor monta o quadro) |

### O ping preciso (ES17)

São 4 idas e voltas (o pedido do usuário, 19/11: 4 de 4 é 100%). Durante o ping, o `recv` é bloqueante: a thread dorme e o lwIP a acorda no instante em que a resposta
chega, e o tempo é o do relógio do EE (3,4 ns). O lwIP do ps2sdk não aceita o prazo no socket (`SO_RCVTIMEO`), então um
vigia na thread da tela fecha a conexão se a resposta não vier em 2 s. Os dois lados usam o `TCP_NODELAY`, para o
algoritmo de Nagle não segurar as linhas curtas. A tela mostra o mínimo, a média, o máximo e o desvio, e a linha
`PRDS:PING` vai ao PC. No PCSX2 o ping passa de 5 a 17 ms porque o emulador entrega os pacotes no ritmo dele: o número
real é o do console.

**O que não fazer:** esperar com o `DelayThread` abaixo de 1 ms. Ele volta na hora, sem dormir, a thread da rede (de
prioridade mais alta) gira sem parar, e a do lwIP não recebe mais nada (o ping perdeu os 20 no PCSX2, 19/11).

### O monitor (ES18)

O item "Monitor no PC" do menu vem ligado no **normal** e troca com o X: normal, alta, desligado.

| Modo | O tamanho | Por segundo | Por quadro |
|---|---|---|---|
| Normal | 160x112 | 5 | 35 KB |
| Alta | 320x224, o texto pequeno legível | 2,5 | 140 KB |

O GS reduz a tela que a TV mostra **em duas passadas**: desenha a tela como textura, com o filtro bilinear, numa área de
320x224 em 16 bits da VRAM (cada ponto é a média de 2x2 pixels), e essa área numa de 160x112 (de novo 2x2: a média de
4x4 da tela). A redução de uma vez só via 2x2 de cada 4x4 e quebrava as letras. O EE lê só a área do modo escolhido
(0,13 ms no PCSX2) e a manda pela mesma conexão TCP do controle. No PC:

```powershell
python tools/prds/central_pc.py --janela
```

A janela mostra a tela em 640x448. O botão troca entre o **suave** (o padrão: o Lanczos e um leve reforço de contorno,
que só suaviza e realça o que veio, sem IA e sem inventar detalhe) e o **nítido** (cada pixel vira um bloco, exatamente
o que veio). O último quadro vira `monitor_ultimo.png` ao lado do registro, junto com um PNG por tamanho
(`monitor_160x112.png`, `monitor_320x224.png`), sempre nítidos. Durante o ping, a lista e o envio de um arquivo, o monitor espera, para o ping medir a rede sozinha. A 1ª
versão mandava os quadros por UDP (26 pacotes por quadro), e essa rajada derrubava a conexão TCP no PCSX2. Pelo TCP,
o próprio TCP segura o ritmo, e no console só a porta 4750 precisa passar pelo firewall. **Ainda não:** a tela do jogo
da engine (a próxima parte do ES18).

### O PC confirma o monitor

O PC responde a cada quadro com `VISTO <número>`. A Central mostra no alto da tela **"Monitor: o PC está vendo"** (verde,
com uma confirmação nos últimos 3 s) ou **"o PC não confirmou"** (laranja), e o painel do monitor diz até qual quadro o
PC confirmou.

### O disco lido antes de zerar o IOP (o 1º teste no console, 19/11)

Aberta pelo OPL, a ISO é emulada pelos módulos do OPL dentro do IOP, e a Central zera o IOP ao começar (a lição da
bancada). Depois disso, o `cdrom0:` não lê mais a ISO, e o jogo `[disco]` não abriu no SCPH-90006. Agora a Central lê o
disco **antes** de zerar o IOP: guarda na memória o `JOGOS.TXT`, o `PRDS.CFG` e os jogos (até 12 MB). Sem a cópia (o
PCSX2 do gate, com o disco de verdade), lê o jogo do `cdrom0:` na hora de abrir.

### O carregador da memória alta (20/11)

O carregador de ELF do ps2sdk (o elf-loader) põe o código dele em `0x84000` e os argumentos em `0x88000`. Aberta pelo
OPL, essa faixa é do núcleo do OPL: o jogo `[disco]` deixou a TV sem imagem no SCPH-90006, e o `[PC]` dependia do
pendrive, que dentro do OPL é do OPL. Agora a Central não usa o elf-loader nem o pendrive para abrir jogos:

1. o ELF inteiro fica num buffer no alto da memória (de 26 MB a 31 MB; jogo de até 5 MB): o do PC chega pelo cabo em
   blocos de 32 KB, cada um com o CRC conferido, direto para lá; o do disco vem da cópia guardada;
2. a Central confere o buffer inteiro contra o CRC do PC, e o ELF: 32 bits do MIPS, cada segmento entre 1 MB e 26 MB, a
   entrada dentro de um segmento;
3. um trecho em assembly (`src/central_salto.S`, 176 bytes, só com desvios relativos) é copiado para `0x01F00000`; ele
   copia os segmentos para o lugar deles, zera o resto, esvazia os caches e chama o `ExecPS2` da BIOS. Os argumentos
   (`PRDS=`, `CENTRAL=`) vão pelo `SetArg` do ps2sdk, para a área da BIOS. Nada abaixo de 1 MB é tocado.

O PC recebe a linha `PRDS:ABRIR de=pc|disco bytes= segmentos= carregador=alto` logo antes do salto.

### A pasta dos jogos de teste

Os ELF de `tools\prds\jogos\` (na raiz do projeto) aparecem na tela **Jogos** como `[PC]`. Com a Central aberta, ponha um
ELF novo na pasta e aperte **Triângulo** na tela de jogos: a lista é pedida de novo ao PC, sem desligar o console. O
nome: sem espaço, até 8 letras + `.ELF`; o tamanho: até 5 MB.

### A volta ao menu da Central

No jogo da engine aberto pela Central, **SELECT + START seguros por 2 segundos** voltam ao menu dela. A Central passa ao
jogo o próprio caminho (`CENTRAL=cdrom0:\<o ID>;1`), e o jogo, ao ver o combo, carrega a Central de novo pela BIOS
(`LoadExecPS2`), com o argumento `VOLTOU`. Num jogo aberto de outro jeito, o combo não faz nada. Dentro da Central, o
**O** volta ao menu principal. O gate prova a volta: o jogo de dentro do disco volta sozinho no quadro 600.

A telemetria dos jogos vai por UDP na porta 4751, uma linha por pacote. As portas são as da proposta da Unidade 4 e não
ocupam as do ps2link (0x4711 e 0x4712).

---

## 2. As medidas e a classe de cada uma

Elas só rodam quando você aperta X em "Medir o hardware": parada, a Central não mexe no hardware.

| Medida | Como | Classe |
|---|---|---|
| BIOS | `rom0:ROMVER` (14 caracteres) | medido |
| RAM livre | a busca do maior bloco pelo `malloc`, até o `EndOfHeap` (como o Doutor da engine) | medido |
| VRAM usada | o que a Central reservou no GS (as duas telas, a fonte, a área do teste do GIF) | calculado |
| EE | um laço de 2 milhões de contas inteiras e outro de float, cronometrados pelo relógio do EE | medido |
| VU0 | uma soma de vetores pelo COP2 conferida, e 800 mil somas cronometradas | medido |
| Memórias das VU | a memória de dados da VU0 (4 KB) e da VU1 (16 KB) escritas e lidas de volta pelo EE | medido |
| DMA da VIF1 | 16 KB pelo canal 1 com o `UNPACK` para a VU1, conferidos e cronometrados | medido |
| DMA do GIF | uma imagem de 128 KB até a VRAM, cronometrada | medido |
| Temperatura | o comando 0x03/0xEF do Mechacon, a mesma consulta (só leitura) da bancada (`sondas.c`) | medido; "sem sensor" quando o Mechacon não responde |

**Os números do PCSX2 não são os do console:** no emulador, o EE, os DMA e a temperatura (30 graus) são o que o
PCSX2 responde. Só o SCPH-90006 dá os números reais.

---

## 3. Montar o pendrive

1. No PC, na raiz do repositório:

```powershell
python tools/prds/montar_central.py
```

2. Copie o conteúdo de `tools\bin\central_prds\PENDRIVE` para a raiz do pendrive (FAT32): fica `DVD\CENTRAL_PRDS.iso` e
   `PRDS\PRDS.CFG`.
3. Os jogos do PC: ponha os ELF (nome sem espaço, até 8 letras + `.ELF`) em `tools\prds\jogos\`. Um jogo da engine manda
   a telemetria se for compilado com `ENTREGA=sim RELATORIO=sim REDE=sim`, que é o que o `montar_central.py` põe dentro do
   disco.

O `PRDS.CFG` usa o DHCP (o roteador dá o endereço). Se o roteador não der, troque `dhcp=1` por `dhcp=0` e escreva `ip=`,
`mascara=` e `roteador=` no arquivo, com os números da sua rede.

---

## 4. O roteiro no console (SCPH-90006)

Antes: o cabo do PS2 no switch ou no roteador, o mesmo do PC; o firewall do Windows deixando o Python receber na porta
TCP 4750 e na UDP 4751 (o Windows pergunta na primeira vez: aceite "redes privadas").

1. No PC, deixe aberto (a janela mostra a tela do console ao vivo):

```powershell
python tools/prds/central_pc.py --janela
```

2. No PS2: OPL, a lista de jogos do **USB**, **CENTRAL_PRDS**.
3. **A tela:** o fundo azul com as bolhas e as ondas. **Foto 1.** A linha de cima diz "Rede: ..."; espere "conectada ao
   PC" (até uns 20 s). O PC escreve `PC:CONEXAO a Central conectou`.
4. **Rede e ping:** X. Em 2 s aparecem as 20 respostas, os tempos e o desvio. **Foto 2.** Confira se a janela do PC
   mostra a mesma tela (o monitor).
5. **Medir o hardware:** X. **Foto 3** (a temperatura, o EE, a VU, os DMA).
6. **Jogos:** X. Aparecem o MEUJOGO.ELF `[disco]` e os do PC `[PC]`. **Foto 4.**
7. Escolha um `[PC]` e X. A barra mostra o jogo vindo pelo cabo para a memória. Depois, o jogo abre. **Foto 5.** No
   PC, as linhas `PRDS:ABRIR de=pc` e depois `PRDS:POS` chegam.
8. Ande um pouco com o jogador. Depois, segure **SELECT + START por 2 s**: o console volta ao menu da Central
   ("De volta do jogo"). **Foto 6.** Feche o `central_pc.py` com Ctrl+C (ou feche a janela).
9. Mande para mim: as 6 fotos, o arquivo `tools\prds\saida\central_<data>.log` e o `tools\prds\saida\monitor_ultimo.png`.
10. (Opcional) Desligue, abra a Central de novo e escolha o MEUJOGO.ELF `[disco]`: ele abre de dentro da ISO.

**Se travar:** diga em que passo e o que a tela mostrava. Depois de duas falhas seguidas, eu volto à última versão que
funcionou antes de mandar outra (o ES14).

### O que só o console responde

| Pergunta | Por quê |
|---|---|
| A rede pelo lwIP do EE funciona no SCPH-90006? | só foi provada no PCSX2 |
| O carregador da memória alta abre o jogo dentro do OPL? | provado só no PCSX2 (sem o OPL na memória) |
| A volta pelo SELECT + START (a BIOS carregando a Central do `cdrom0:` do OPL) | provada só no PCSX2 |
| O ping de verdade (a média e o desvio) | o do PCSX2 é o ritmo do emulador |
| O custo do monitor e a imagem na janela | a captura custa 0,13 ms no PCSX2 |
| A temperatura | o PCSX2 devolve 30 graus fixos |
| Os números do EE, dos DMA e da VU | os do emulador não valem |

---

## 5. A prova no PC (o gate)

```powershell
python tools/verify/verify.py central
```

1. Compila a de entrega e a de teste (`CENTRAL_TESTE=1`, o roteiro que aperta os botões sozinho), e as duas passam pela
   trava de memória (ES1).
2. Compila o jogo de teste da engine (`ENTREGA=sim RELATORIO=sim REDE=sim`) e monta a ISO de entrega com ele dentro. A
   ISO é relida, e o `SYSTEM.CNF` tem de apontar para o Game ID (a regra 27).
3. **A rodada da rede:** a Central de teste pelo `host:` do PCSX2, com a rede própria da engine (DEV9 em Sockets/Auto, o
   DHCP interceptado, só na pasta de dados do gate) e o `central_pc.py`. Ela passa pela rede, pelo ping de 10, pelas
   medidas (as `PRDS:HW` têm de chegar ao PC), pela lista, pelo jogo do PC trazido e aberto, e o jogo tem de mandar 10 ou
   mais `PRDS:POS` ao PC pela rede.
4. **A rodada do disco:** o boot pela própria ISO (sem o PC), o jogo de dentro do disco aberto e chegando ao
   `INIT_GS_OK`.
5. **Nenhum endereço:** as linhas da Central e do PC não podem ter um IP nem um MAC, e nenhuma linha (nem a do jogo) pode
   ter o endereço do PC.

As fotos da janela ficam em `tools/verify/saida/central/fotos/`.

---

## 6. O que fica de fora (e por quê)

- **Jogo comercial em ISO não abre pela Central:** um disco comercial não é um ELF só, e rodá-lo pela rede é o trabalho
  do OPL pelo SMB. A Central diz isso na tela. Um ELF homebrew de outra pessoa abre, mas sem a telemetria.
- **"Totalmente limitado de acesso ao hardware":** o PS2 não tem como trancar o hardware para um programa. A Central não
  liga nada além da tela, do controle, do leitor (sem esperar disco), do pendrive e da rede, e só mede quando você pede.
  Ao abrir um jogo, ela sai, e ele fica com tudo.
- **A troca full duplex dos jogos antigos de PS2:** é o estudo do usuário. Ajudo quando ele trouxer o material.
- **O ES15 completo** (no jogo: as cargas, os erros, as exceções e o tempo por subsistema) continua na fila. A Central
  já mede o hardware parado (`PRDS:HW`).
