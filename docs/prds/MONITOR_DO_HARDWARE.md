# O monitor do hardware (PRDS8, 28/11/2026)

O que a Central PRDS mede quando você aperta X em "Medir o hardware" (um passo por quadro, a barra andando), cada parte
sozinha, com a classe que vai na linha `PRDS:HW` ao PC. O código: `engines/ps2/prds/central/src/central_medidas.c`; a
leitura no PC: `tools/prds/analise.py` (PRDS7) e a aba 📡 Console do Studio (PRDS6). As medidas de antes (o ES15/ES16)
estão na seção 2 da `CENTRAL_PRDS.md`; este documento junta tudo por módulo.

| Módulo | O que se mede | Como | Classe |
|---|---|---|---|
| EE | as contas inteiras e de float por segundo | dois laços cronometrados pelo relógio do EE | medido |
| VU0 / VU1 | a conta da VU0 conferida; as memórias de dados escritas e lidas | o COP2; a escrita e a leitura pelo EE | medido |
| DMA | o canal 1 (VIF1, 16 KB para a VU1) e o canal 2 (GIF, 128 KB para o GS) | cronometrados | medido |
| Memória do EE | onde o programa acaba e o maior bloco que o `malloc` dá | o fim do ELF e a busca pelo `malloc` | medido |
| IOP | o maior bloco livre da RAM do IOP (2 MB) | a busca binária pelo `SifAllocIopHeap`, de 4 em 4 KB, devolvendo na hora | medido |
| SIF | o tempo médio de uma chamada EE→IOP | as mesmas chamadas da busca do IOP (cerca de 15) | medido |
| GS | a revisão e o id | o registrador CSR (0x12001000, bits 16–31), só leitura | medido |
| GS (VRAM) | o que a Central reservou | as contas da tela | calculado |
| IOP (módulos) | quantos módulos e se os da rede ainda estão lá | a lista do `smod` (PRDS5, a linha `PRDS:IOP`) | medido |
| Mechacon | a versão e a temperatura | os comandos 0x03/0x00 e 0x03/0xEF, só leitura (os da bancada) | medido, ou indisponível sem resposta |
| SPU2 | nada | ler a SPU2 pede um módulo de som no IOP (o libsd ou o audsrv), que a Central não carrega parada | indisponível |

**O custo:** as medidas só rodam quando pedidas; parada, a Central não mexe no hardware. A busca do IOP faz cerca de 15
chamadas pelo SIF (no PCSX2, o tempo de cada uma é o do emulador).

**O que só o SCPH-90006 responde:** todos os números acima. No PCSX2, o EE, os DMA, o SIF e a temperatura (30 graus
fixos) são o que o emulador devolve. **Espera o usuário:** o "Medir o hardware" no console, com o `central_pc.py` aberto.
