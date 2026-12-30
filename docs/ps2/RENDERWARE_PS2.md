# O RenderWare de PS2: o .txd nativo (DT-106) e o personagem com esqueleto (DT-109)

Os dois leitores são código próprio, portado do **librw** (MIT, github.com/aap/librw; a cópia do usuário em
`Documents/RW-OpenSpec-ref/librw`). Nada do RenderWare original nem da Sony entra no código. A prova é feita contra
arquivos **gravados e relidos pelo próprio librw** e, como prova extra (só leitura, nada vai para o git), contra os
exemplos do SDK do RenderWare que estão nas pastas de documentação do usuário em `Downloads`.

## Como os arquivos de referência são feitos

```
python tools/ps2_gs/rw_nativo/gera_referencias_rw.py [librw.a já compilado]
```

1. compila o librw na plataforma NULL (só a parte portátil) com o g++ do w64devkit;
2. `tools/ps2_gs/rw_nativo/gera_txd_ps2.cpp` grava 12 `.txd` nativos de PS2 (4 bits com e sem o arranjo, nas versões 3.1
   e 3.6; 8 bits pequenos e grandes; 16 e 32 bits; com e sem mipmaps; um de 1024x512 que não cabe num pacote e sai no
   arranjo antigo) e relê cada um pelo librw: os texels de cada nível viram RGBA;
3. `tools/ps2_gs/rw_nativo/gera_personagem_rw.cpp` monta o personagem de teste
   (`engines/ps2/modelo3d/teste/personagem_teste.glb`) num `.dff` com skin e hierarquia e um `.anm` por clipe, relê pelo
   librw e grava os vértices animados como o renderizador de skin dele faz;
4. tudo vai para `tests/Ps2Engine.Tests/dados/rw_ps2/` (o `esperado.txt` tem o SHA-256 do RGBA de cada nível e os
   vértices) e os 6 `.txd` pequenos, com a soma do nível 0, para `engines/ps2/modelo3d/src/rw_txdps2_teste.c`.

A prova extra (os exemplos do SDK; o librw anima, o Studio compara vértice a vértice):

```
python tools/ps2_gs/rw_nativo/confere_exemplos_rw.py [librw.a] [pasta ...]
```

## DT-106: o .txd nativo de PS2

**No Studio** (`src/Ps1Engine.Core/Ps2/RwTxdPs2.cs`, o importador de `.dff` lê o `.txd` ao lado) e **no jogo**
(`engines/ps2/modelo3d/src/rw_txdps2.c`, chamado pelo `rw.c` no `Rw_TxdDeBuffer`; antes essas texturas eram contadas
como ignoradas). Os dois fazem a mesma coisa:

- **o arranjo dos dados** (o `rasterCreateTexture`): versão 2 do raster = cada nível com os 80 bytes do pacote GIF da
  transferência e os texels na largura mínima da transferência (o `transferMinSize`: 8 texels; 16 nos 8 bits arrumados;
  32 nos 4 bits arrumados; 4 linhas nos dois), a paleta depois, com os 80 bytes dela. Versões 0 e 1 (grandes demais para
  um pacote): sem os cabeçalhos; a 1 com os 8 bits arrumados;
- **o arranjo dos texels** (o `unswizzleRaster`): os 8 bits enviados como 32 bits (sempre, na versão 2) e os 4 bits como
  16 bits (só depois da 3.1); a fórmula do librw foi conferida contra a tabela medida no próprio GS
  (`Ps2GsTabelas.T8`) numa página inteira;
- **a paleta**: 256 cores na ordem CSM1 (os blocos 8..15 e 16..23 trocados), o alfa de 0 a 128;
- **a conferência** (o `calcOffsets` e a conta do `rasterCreateTexture`, só no Studio): o TEX0, o TEX1, os MIPTBP, o
  bloco da paleta e os tamanhos refeitos e comparados com os do arquivo (`RwTexturaPs2.Conferido`). O jogo confere o
  TRXREG do pacote GIF contra o arranjo (se não bater, a textura é recusada, não sai errada).

**Provas:** `RwPs2LibrwTests` (os 12 `.txd`, todos os 31 níveis com o SHA-256 igual ao do librw, os registradores
iguais à conta, as flags pela regra do librw, a fórmula contra a tabela do GS); o autoteste `RWTXDPS2` do jogo (os 6
`.txd` com a soma do nível 0 igual à do librw e o de 8 bits subindo para a VRAM, no Play! e no PCSX2). Extra (só leitura):
o `boo_ps2.txd` (512x512, 8 bits) e os 31 do `dungeon.txd` do SDK 3.1 do usuário saem iguais ao librw.

**Achados no librw (documentados, não copiados):**

1. nos níveis de mipmap mais estreitos que a transferência (ex.: 16x8 de 4 bits, 8x32 de 8 bits) o librw grava com uma
   largura (`swizzleRaster` usa a largura do nível) e lê com outra (`unswizzleRaster` usa a da transferência): o que ele
   grava nesses níveis não volta igual. O Studio e o jogo seguem a leitura (a da transferência, que é o que o GS recebe);
2. a paleta de 256 cores de 16 bits não é desarrumada pelo librw (o `convertPalette` testa `C8888` duas vezes; o
   `convertCSM1_16` existe, com a mesma troca, mas nunca é chamado). O Studio e o jogo aplicam a troca nas duas;
3. o `dungeon.txd` do SDK 3.1 tem o bloco da paleta diferente da conta do librw (o librw para num `assert`); sem o
   `assert`, os texels saem iguais aos nossos. O Studio lê e marca `Conferido = false`.

**Não lido:** as texturas de 24 bits (o librw também não grava) e os mipmaps das versões 0 e 1 (só o nível 0; sem
arquivo de referência). Ver a DT-171.

## DT-109: o personagem RenderWare com esqueleto

`src/Ps1Engine.Core/Ps2/Ps2PersonagemRw.cs` (parte do `Ps2Personagem`): o `.dff` com skin e os `.anm` dele na mesma pasta
viram o personagem do jogo (o mesmo caminho do GLB: a altura do jogo e os 2 ossos de maior peso por vértice). Basta pôr
o `.dff` e os `.anm` em `assets/personagem/` do projeto (o 1º `.glb` ainda tem a preferência). O nome de cada `.anm` é o
nome do clipe (parado, andar, pular...).

- **o skin** (bloco 0x116 da geometria): os 4 ossos e os 4 pesos de cada vértice e a matriz inversa de ligação de cada
  osso (no formato antigo, cada uma depois de 4 bytes 0xDEADDEAD);
- **a hierarquia** (bloco 0x11E no frame do 1º osso): o id e as flags de cada nó; PUSH (2) e POP (1) dão o pai. O osso
  *i* do skin é o nó *i*;
- **o `.anm`** (bloco 0x1B, chaves do tipo 1): tempo, quatérnio, posição e a chave anterior do mesmo osso; as primeiras
  chaves são a 1ª de cada osso. Num instante, o trecho é o que começa na última chave já alcançada (como o `addTime` do
  librw) e o quatérnio é interpolado pelo **slerp do librw** (o do .NET dá outro resultado quando o quatérnio do arquivo
  não tem tamanho exatamente 1, como nos exemplos do SDK);
- **os pedaços**: todos os atomics do arquivo, na ordem; os sem skin seguem o osso do frame deles (ou do pai mais perto);
- os pesos ficam como estão no arquivo (o skin do librw não divide pela soma); no jogo, os 2 maiores somam 255.

**Provas:** `RwPs2LibrwTests` (o `.dff` e os `.anm` do librw: todos os vértices de todos os quadros a menos de 0,0001 do
skin do librw; o mesmo personagem do jogo que o `.glb` de origem, em todos os quadros dos 3 clipes, a menos de 1 mm).
Extra (só leitura, 17/10/2026): os 9 personagens dos exemplos do SDK 3.7 do usuário que o librw anima (burningm, hanim1,
hanim2 base e delta, hanim3, hanim4 com 6 clipes, hanimkey, imshadow, clobsterwalk), 65 milhões de vértices animados,
iguais ao librw (o pior: 0,002 num modelo de 95 unidades).

**Não lido:** as chaves comprimidas (tipo 2; o librw também não lê: recusadas com um aviso claro) e a geometria nativa
de PS2 com skin (o skin já montado para a VU). Ver a DT-170.
