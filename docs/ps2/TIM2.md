# O TIM2 (`.tm2`) no PS2 — item 51b

O TIM2 é o formato de textura que muitos jogos de PS2 usam. Cada arquivo tem uma ou mais imagens; cada imagem guarda os
pixels, a paleta (quando é de 4 ou 8 bits) e os valores dos registradores de textura do GS (o `TEX0`: o formato do pixel,
o tamanho, onde a paleta fica).

## De onde veio o formato

Do projeto OpenKh (licença Apache-2.0): a página "TM2" da wiki deles (a cópia em
`PS2Docs-main/ps2textures.md`, na pasta do usuário) e o leitor `OpenKh.Imaging/Tm2.cs`. O código da engine é próprio:
`src/Ps1Engine.Core/Ps2/Ps2Tim2.cs` (o Studio) e um segundo leitor, independente, em Python: `tools/ps2_gs/tim2.py`.

## O que a engine faz

| Onde | O quê |
|---|---|
| Studio do PS2, aba 🧱 Modelos 3D → 🌫 Sprites 2D | **📥 Importar TIM2**: cada imagem do `.tm2` vira um quadro PNG em `assets/sprites/<nome>/`; **📤 Gravar imagem como TIM2**: uma imagem vira `.tm2` de 8 bits |
| `ps1cli ps2 tm2 info <arquivo.tm2>` | Mostra cada imagem: tamanho, bits, paleta, PSM |
| `ps1cli ps2 tm2 png <arquivo.tm2> <saida.png>` | Grava cada imagem como PNG (a 2ª como `saida_1.png`...) |
| `ps1cli ps2 tm2 de-png <imagem.png> <saida.tm2> [--bits 4\|8\|16\|32]` | Grava o TIM2 |

Lê: 4 e 8 bits (paleta de 16, 24 ou 32 bits, nas ordens CSM1 e linear), 16 bits (A1B5G5R5), 24 e 32 bits; o alinhamento de
128 bytes (formato ≠ 0); vários "pictures" no mesmo arquivo; os dados extras do cabeçalho (guardados para a ida e volta).
Grava: 4, 8 (paleta de 32 bits na ordem CSM1, a que o GS lê direto), 16 e 32 bits, com o `TEX0` preenchido (PSM, TW, TH,
TCC).

## O que foi conferido (e como)

1. **A ordem dos 4 bits e a da paleta:** a documentação não diz. Nos arquivos de exemplo do OpenKh, a imagem do radar
   (512x512, 4 bits) só fica contínua com o 1º pixel nos 4 bits de **baixo** (a soma da diferença entre vizinhos: 108 mil
   contra 153 mil na outra ordem), que é como o GS guarda o PSMT4. A paleta de 256 cores sem o bit 0x80 só fica contínua
   com a troca do CSM1 (os blocos 8..15 e 16..23 de cada 32 cores trocados): 205 mil contra 633 mil.
2. **A ida e volta:** `tests/Ps2Engine.Tests/Ps2Tim2Tests.cs` grava, lê e compara os pixels nas 4 profundidades, e lê e
   grava os mesmos bytes; um arquivo montado à mão byte a byte (sem o gravador) é lido certo.
3. **O leitor independente:** `tools/ps2_gs/tim2.py` lê os arquivos que o Studio gravou
   (`tools/verify/tests/dados_tim2`) e chega aos mesmos pixels (`tools/verify/tests/test_tim2.py`, gate `pytools`).
4. **Arquivos de fora (19/10/2026, uma vez, sem copiar os arquivos para o repositório):** os 4 `.tm2` de exemplo do
   OpenKh (32 bits 480x279, 8 bits 128x128 e 512x272, 4 bits 512x512) lidos pelo Studio e pelo leitor em Python: 0
   pixels diferentes; os 3 primeiros relidos e regravados pelo Studio saem byte a byte iguais ao original (o radar tem o
   tamanho total errado no próprio arquivo, uma falha conhecida do KH2 que o leitor contorna).

## O alfa

No GS o alfa vai de 0 a 0x80 (0x80 = opaco). O Studio grava nessa escala. Ao ler, se nenhum alfa passa de 0x80 a imagem é
tratada como da escala do GS (×2); senão, já é de 0 a 255 (os exemplos do OpenKh são assim).

## O que ficou de fora

As imagens com **mais de um nível de mipmap**: os campos do bloco de mipmap do TIM2 não estão documentados (o OpenKh
também recusa). O Studio recusa com o motivo. Para fazer, é preciso a descrição desse bloco (dívida DT-320).
