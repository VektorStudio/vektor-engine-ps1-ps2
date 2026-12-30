# O protocolo PRDS v1 (PRDS4, 28/11/2026)

O quadro binário que o console e o PC trocam. O código é um só por lado e os testes conferem os dois com os mesmos
bytes: o console em `engines/ps2/prds/include/prds_protocolo.c` (C puro, sem `malloc`, 3,6 KB de código no EE), o PC em
`tools/prds/protocolo.py`. Prova: `tools/verify/tests/test_prds_protocolo.py` (o C compilado no PC com o gcc).

O protocolo de linhas de texto da Central (`OLA`, `PING`, `LISTA`, `PARTE`, `TELA`, `BATIDA`, a `CENTRAL_PRDS.md`)
continua: ele é a versão 0 e o v1 entra por dentro dele (o PRDS5), sem quebrar o PC antigo.

## 1. O quadro

Tudo em little-endian (a ordem do EE e do PC).

| Byte | Campo | O quê |
|---|---|---|
| 0–3 | magia | `PRDS` |
| 4 | versão | 1 |
| 5 | canal | 0 a 5 (a seção 2) |
| 6 | bandeiras | bit 0 comprimido (PackBits), bit 1 crítico, bit 2 continua (a mensagem segue no próximo quadro) |
| 7 | tipo | o tipo da mensagem dentro do canal |
| 8–11 | sequência | por canal, de quem manda; dá a volta em 2³² |
| 12–15 | tempo | o relógio de quem mandou, em microssegundos (dá a volta em 71,6 min; vale a diferença) |
| 16–17 | tamanho | a carga no fio (até 1400: um pacote UDP de 1472 bytes) |
| 18–19 | original | a carga depois de descomprimida (até 1400) |
| 20–23 | CRC | o CRC-32 do zlib (polinômio 0xEDB88320) dos bytes 0–19 e da carga no fio |
| 24… | carga | |

**A leitura recusa**, nesta ordem: faltam bytes (-1), a magia (-2), a versão (-3), o canal (-6), o tamanho (-4), o CRC
(-5), a compressão que não dá o tamanho original (-7). Num fluxo TCP, o leitor do PC pula até o próximo `PRDS` depois de
um quadro estragado e conta o erro.

**A compressão:** o PackBits (o do TIFF): o byte `h` de 0 a 127 copia os `h+1` bytes seguintes; de 129 a 255 repete o
byte seguinte `257-h` vezes; o 128 não faz nada. Barata no EE (sem tabela, sem memória extra) e boa no que se repete (as
linhas da telemetria, as áreas lisas da tela). O emissor só marca o quadro como comprimido se a carga ficar **menor**;
senão ela vai crua.

## 2. Os canais e as portas

Portas internas do projeto, longe das do ps2link (0x4711 = 18193 TCP e 0x4712 = 18194 UDP, conferidas na fonte no PRDS2).

| Canal | Porta | O quê |
|---|---|---|
| 0 controle | TCP 4750 | o OLA, as capacidades, a batida, os pedidos |
| 1 telemetria | UDP 4751 | as linhas `PRDS:` do jogo e da Central |
| 2 instrumentação | UDP 4752 | o agente do jogo (o PRDS10) |
| 3 captura | UDP 4753 | os quadros da tela (o PRDS12; hoje o monitor vai pela 4750, a `CENTRAL_PRDS.md`) |
| 4 eventos | UDP 4754 | os eventos e as exceções |
| 5 sessão | TCP 4755 | a sincronização e a retomada da sessão |

## 3. Os tipos do controle

| Tipo | Nome | A carga |
|---|---|---|
| 1 | OLA | a versão (u8) e as capacidades (u32) |
| 2 | BATIDA | o número (u32): o outro lado devolve igual (a batida de 2 s e o prazo de 6 s do PRDS3) |
| 3 | CAPS | as capacidades (u32) |
| 4 | RETOMAR | a sessão (u32) e a última sequência vista em cada canal (6 × u32) |
| 5 | LINHA | uma linha de texto (`PRDS:...`) |

## 4. As capacidades

Cada lado manda as suas no OLA; vale o **E** das duas (o que só um lado tem não é usado).

| Bit | Nome |
|---|---|
| 0x01 | telemetria |
| 0x02 | instrumentação |
| 0x04 | captura do GS |
| 0x08 | eventos |
| 0x10 | ler a memória (só leitura; o PRDS9) |
| 0x20 | batida |
| 0x40 | PackBits |
| 0x80 | retomar a sessão |

## 5. A sequência

O receptor guarda, por canal, a próxima esperada e uma janela das 32 últimas. O número esperado conta como novo; um
maior conta os que faltaram como perdidos (o salto); um menor é o repetido (já estava na janela) ou o atrasado (fora de
ordem: deixa de contar como perdido). Os contadores (recebidos, perdidos, repetidos, fora de ordem) vão ao relatório da
sessão.

## 6. A fila limitada e a prioridade

No console, a telemetria nunca segura o quadro do jogo: cada canal tem uma fila de 32 quadros de até 280 bytes, sem
`malloc`. A fila cheia:

- o quadro **crítico** (a bandeira 0x02: as falhas, as exceções, o IOP reiniciado) tira o não crítico mais velho;
- o não crítico novo é **recusado** (o mais velho já está a caminho e é o que conta para o caminho do jogador);
- o crítico com a fila toda crítica é recusado.

A saída manda primeiro o crítico mais velho, depois o mais velho. Os recusados e os descartados são contados e vão ao PC
na linha do estado da rede.

## 7. O controle de fluxo e a reconexão

- **O fluxo:** o UDP não espera; o limite é a fila do console (seção 6). O TCP segura sozinho o ritmo (o monitor já vai
  assim desde o ES18: a rajada de UDP derrubava a conexão no PCSX2).
- **A queda:** a batida (PRDS3). Sem a resposta em 6 s, o console fecha e procura o PC de novo a cada 2 s; o PC fecha a
  conexão muda em 10 s.
- **A retomada:** com a capacidade 0x80, o console manda o RETOMAR com a sessão e as últimas sequências; o PC continua o
  mesmo registro da sessão em vez de abrir outro.

## 8. O estado

| Parte | Classe |
|---|---|
| O quadro, o CRC, o PackBits, a sequência e a fila nos dois lados | SUPPORTED (os testes no PC) |
| O quadro dentro da conexão da Central | o PRDS5 |
| A retomada da sessão | NOT TESTED (o formato está aqui; o uso entra com o gravador de sessões, o PRDS13) |
| No SCPH-90006 | NOT TESTED |
