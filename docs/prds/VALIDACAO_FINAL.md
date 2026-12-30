# A validação do PRDS (PRDS14, 28/11/2026): a versão candidata

O estado real de cada parte, contra o critério final do prompt (`PROMPT_PRDS_ORGANIZADO.md`, a Unidade 14). O PCSX2
prova a lógica; **nada aqui foi rodado no SCPH-90006 nesta rodada** (a regra 24: "testado no console" só depois de
rodar nele).

## 1. As provas

| Prova | O que cobre | Resultado (28/11) |
|---|---|---|
| `test_prds_protocolo.py` (12) | o protocolo v1 no C do console e no Python do PC, os mesmos bytes | OK |
| `test_central_pc_batida.py` (3), `test_central_pc_quadros.py` (4) | a batida e a volta, as capacidades, os quadros v1, a leitura da memória, os tempos, a captura | OK |
| `test_prds_analise.py` (6) | o motor de análise, passo a passo | OK |
| `test_prds_agente.py` (3) | o agente do jogo e o jogo de demonstração (gcc) | OK |
| `test_prds_adaptadores.py` (2) | a declaração dos ambientes | OK |
| `test_prds_sessoes.py` (4) | gravar, reproduzir, comparar e exportar | OK |
| `test_prds_carga.py` (2) | a carga (5000 quadros v1 e 100 do monitor de uma vez, um estragado no meio) e a estabilidade (30 conexões que caem) | OK |
| `test_prds_seguranca.py` (4) | a auditoria do código (seção 3) | OK |
| `Ps2CentralPrdsTests` (5, .NET) | a aba do Studio | OK |
| o gate `central` (PCSX2) | a Central de entrega e a de teste, a ISO, a rede, a batida e a volta, os quadros v1, o IOP, o hardware, a memória, a captura, o jogo do PC com a telemetria, o boot pela ISO | a seção 4 |

## 2. O critério final

| Critério | Estado |
|---|---|
| O PS2 fala com o Windows | SUPPORTED no PCSX2 (o gate); no SCPH-90006, o ps2link sim (18/11), a Central NOT TESTED |
| O Windows interpreta | SUPPORTED: o `analise.py`, o `telemetria.py`, a aba do Studio |
| Funciona fora dos jogos nos ambientes comprovados | PARTIAL: a Central pelo OPL; a BIOS UNSUPPORTED com o motivo (`ADAPTADORES.md`) |
| O agente do jogo dá o diagnóstico fundo | EXPERIMENTAL: o SDK e a demonstração no PC; falta ligar na engine |
| A captura funciona como medida | EXPERIMENTAL: a tela da Central medida no PCSX2; o som UNSUPPORTED |
| As sessões gravam, reproduzem e analisam | SUPPORTED no PC |
| Os adaptadores declaram certo as capacidades | SUPPORTED (o teste) |
| Tudo validado no console físico | **não**: espera o usuário |
| A documentação diz o estado real | os documentos de `docs/prds/` e a seção 4 da fila |

## 3. A segurança

- O padrão é só leitura. A única leitura que o PC pede é a da memória: até 4 KB, só na RAM do EE depois do núcleo (1 a
  32 MB) e no scratchpad, cada uma no registro. Não existe comando de escrita.
- A ROM, a NVM e os IDs do console: nenhum código do PRDS grava; o único comando S cru do Mechacon é a consulta da
  temperatura (0x03/0xEF).
- O arquivo que vem do PC vai só para o buffer alto da Central, com o CRC de cada bloco e do todo conferido, e o ELF é
  conferido antes do salto (os segmentos entre 1 MB e 26 MB).
- Nenhum endereço de rede aparece na tela, no registro ou na telemetria (o gate reprova).
- O que não se prova no código: o firewall do Windows (o usuário libera as portas 4750 TCP e 4751 UDP só nas redes
  privadas); a Central não autentica o PC: na rede de casa, quem responde na 4750 é o PC (a limitação está aqui).

## 4. O gate `central` no PCSX2

A rodada de 28/11 (commit 79177d32): **TUDO CERTO**. Os números são do emulador, não do console.

- A Central de entrega com 546 KB e a de teste com 548 KB. A trava de memória com 20 MB de folga. A ISO com o Game ID aleatório e o boot pela ISO abrindo o jogo do disco.
- **A batida e a volta (PRDS3):** o PC derrubou a 1ª conexão e a Central conectou de novo (volta 1).
- **O núcleo (PRDS5):** 37 quadros v1, nenhum perdido, nenhum erro. As capacidades em comum são 75.
- **O IOP:** 29 módulos, os da rede no lugar; a conferência levou 0,93 ms.
- **O hardware (PRDS8):**
  - o IOP com 1420 KB livres num bloco;
  - o SIF a 137 µs por chamada;
  - o GS na revisão 0x1B;
  - a temperatura em 30 °C e o Mechacon na versão 6.2;
  - a SPU2 indisponível, porque a Central não carrega o módulo de som.
- **A memória (PRDS9):** 64 bytes lidos em 0x00100000 com o CRC conferido; o pedido em 0x00000000 recusado.
- **A captura (PRDS12):**
  - 160x112: 4,5 quadros por segundo, 170 KB/s;
  - 320x224: 1,3 quadro por segundo, 220 KB/s;
  - o custo de cada captura: 0,08 ms (o pior, 0,15 ms).
- **O jogo pela rede:** 82 blocos de 32 KB, nenhum errado, em 2,5 s.
- **O ping:** 4 de 4, média de 11 ms.
- **A análise:** o `telemetria.py` leu o registro do PC.
- **Duas correções na rodada (os commits 9cfdc1eb e 79177d32):** a leitura agora sai logo depois do OLA e um pedido por vez. A Central guarda um pedido só, e o 2º apagava o 1º.

## 5. O que espera o usuário

O roteiro da `CENTRAL_PRDS.md` no SCPH-90006 (a rede, o ping, as medidas, o monitor, o jogo do PC, a volta), com o
cabo puxado uma vez com a Central aberta (a batida e a volta), e o "Ler a memória" na aba do Studio.
