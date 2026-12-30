# Testar o jogo num PS2 de verdade (passo a passo)

**Para quem:** o dono do console. Os emuladores (Play! e PCSX2) já passam no gate `python tools/verify/verify.py ps2`, mas só o console prova o hardware real (DT-94). Este guia explica:
1. o que é preciso;
2. como mandar o jogo pela rede;
3. o que conferir;
4. o que me mandar de volta.

## 0. O jeito mais simples: a ISO de teste (sem rede)

A engine monta uma **ISO de teste limpa**: um projeto novo, criado do modelo, com tudo o que ela sabe fazer:
- a intro em MPEG com som;
- a música MIDI;
- o personagem com esqueleto e textura;
- um script Lua de teste.

Gere a ISO pelo Studio (janela de PS2, aba **📡 Console**, botão "💿 Gerar a ISO de teste do console") ou pelo terminal:

```bash
tools/bin/ps1cli.exe ps2 iso-teste
```

Ela fica em `ISO_TESTE_PS2/TESTE_PS2_ENGINE.iso`.

**Como ela roda no console:** um PS2 sem modificação **não dá boot num DVD-R gravado**. A ISO roda pelo **Open PS2 Loader (OPL)**, um programa caseiro que lê a ISO de um pendrive (pasta `DVD/`), de um HD ou da rede. Para abrir o OPL, o console precisa de um jeito de rodar programas caseiros.

**O seu modelo, SCPH-90001 (slim):**
- os SCPH-9000x com a BIOS 2.30 **não aceitam o FreeMcBoot do jeito comum**;
- o caminho conhecido é o **OpenTuna/FunTuna** (instala o FreeMcBoot no cartão);
- ou o **FreeDVDBoot** (um DVD-R que abre programas caseiros; funciona na maioria dos slim, conforme a versão do leitor de DVD).

Confira o seu console (o "date code" na etiqueta e a versão do leitor) nas páginas da comunidade antes de tentar:
- [consolemods.org: FreeMcBoot](https://consolemods.org/wiki/PS2:FMCB)
- [consolemods.org: FreeDVDBoot](https://consolemods.org/wiki/PS2:FreeDVDBoot)
- [Le Crabe Info: FunTuna nos slim (em francês)](https://lecrabeinfo.net/ps2-installer-freemcboot-sur-playstation-2-slim-avec-funtuna-freedvdboot.html)

Isso mexe no seu console: é por sua conta, e a engine não faz nada disso.

**Com o OPL funcionando:**
1. Copie `TESTE_PS2_ENGINE.iso` para a pasta `DVD/` de um pendrive em FAT32 (ou exFAT, conforme a versão do OPL).
2. Ponha um **cartão de memória na porta 1**.
3. No OPL, abra o jogo da lista USB.
4. A intro toca (com som), depois o mundo aparece com o personagem. No canto de cima da tela aparecem "TESTE DO CONSOLE - VEKTOR ENGINE" e o contador de pulos (X pula).
5. Em uns 6 segundos aparece **na tela** o resultado:
   - `TESTES: n OK  m FAIL  k SKIP` (verde = sem falhas; vermelho = alguma falhou, com os nomes embaixo);
   - "registro salvo: mc0:/PS2ENGINE/REGISTRO.TXT".
6. Para me mandar o registro, abra o **uLaunchELF**, copie `mc0:/PS2ENGINE/REGISTRO.TXT` para o pendrive e me mande o arquivo, junto com uma foto da tela.

**Já provado aqui:** no PCSX2, com a BIOS de um console e **sem o PC** (o mesmo que o console rodando pelo disco), a ISO dá boot pelo `cdrom0:`, mostra o resumo e grava o `REGISTRO.TXT` no cartão. O registro saiu com 27 testes OK e 0 falhas (`Ps2TesteConsoleTests`, no gate `ps2`).

### 0.0b A ISO de teste com os personagens feitos pela IA (o jogador e os atores do Farol)

Os personagens do Farol (o jogador, o fantasma do faroleiro, o cão e a aranha) foram criados pelas IAs locais da engine (a lista
fica no `personagens_ia.json` do Farol; o jogo do Farol em si ainda usa os de antes, DT-130)
(ver [../PRODUCAO_IA.md](../PRODUCAO_IA.md), "Personagem humano por IA"). Para ver os modelos, as texturas e as animações
deles no seu PS2, gere a ISO de teste com eles:

```bash
tools/bin/ps1cli.exe ps2 iso-teste --personagens projects_ps2/OFarolDaIlhaCinza
```

A ISO fica no mesmo lugar (`ISO_TESTE_PS2/TESTE_PS2_ENGINE.iso`) e roda do mesmo jeito (pelo OPL, passos 1 a 6 acima). O
que muda na tela:

1. **O jogador** é o marinheiro de capa amarela (feito pela IA), no lugar do boneco de teste. Ande com o direcional e pule
   com X: ele anda e pula animado. Ao parar, os braços ficam para baixo (a IA o fez de braços abertos; o esqueleto os baixa).
2. **Os atores** aparecem na frente da câmera, andando de um lado para o outro: o cão, a aranha e o fantasma do
   faroleiro. Eles não atacam (no teste eles não enxergam o jogador).
3. Gire a câmera com L1/R1 para ver os personagens de lado e de costas: a frente tem a textura da imagem da IA; os lados e
   as costas, a cor de cada ponto (é o limite da IA de modelagem, que viu só uma vista).
4. No resumo (em uns 6 segundos) e no `REGISTRO.TXT`, procure estas linhas, que provam o personagem e os atores no seu
   console:
   - `PERSIA OK`: o personagem do jogador (cada vértice no lugar que o PC calculou);
   - `SKINVU OK`: o skin do jogador pela VU1 (2 ossos por vértice);
   - `ATORTEST OK` e `ATORJOGO OK`: os atores (o clipe de cada estado, o morrer sem repetir, e um ator desenhado na tela).
5. Teste as chaves do painel com os personagens novos: **Select + Quadrado** (o skin pela VU1 ⇄ pelo processador) e
   **Select + Triângulo** (com textura ⇄ sem textura). O personagem não pode piscar, sumir nem esticar em nenhum dos modos.
   Anote o FPS do canto (tem de ficar perto de 60).

**O que me mandar:** a foto da tela com o resumo, uma foto (ou um vídeo curto) do jogador andando e dos atores, e o
`REGISTRO.TXT`. Se um personagem aparecer esticado, com pedaços voando ou piscando, diga qual e em qual modo do painel.

**Já provado aqui:** no PCSX2 com a BIOS do console, pelo disco e sem o PC
(`Ps2TesteConsoleTests.TestIsoWithTheAiCharactersOfTheLighthouseRunsWithoutThePc`, 17/10/2026): `RESUMO OK 124 ok, 0 falhas, 9 skip`,
`PERSIA OK 13500 vertices, 11 ossos, 8 clipes (com textura)`, `ATORTEST OK 3 ator(es) (cao, aranha, faroleiro)` e `ATORJOGO OK`
(o cão desenhado pela VU1 com o skin). Os atores saem com até 2.000 triângulos e o jogador com 4.500: com tudo em 4.500 a RAM
não coube (ver a DT-129 em [../DIVIDAS_TECNICAS.md](../DIVIDAS_TECNICAS.md)).

### 0.0 A checagem do DMA e da memória no aparelho (item 43h)

A ISO de teste já mede no seu console o que os emuladores não medem direito. No `REGISTRO.TXT` (e no resumo da tela),
procure estas linhas:

- `ESTRESSEDMA OK ...`: muitos pacotes seguidos pelo DMA do GIF e da VIF1, conferidos no fim (se o DMA travasse ou
  perdesse um pacote, ela sairia `FAIL` ou o jogo pararia aqui);
- `DOUTORTEST OK ...`: o validador das cadeias de DMA (o Doutor) recusou as cadeias quebradas de propósito e aceitou as
  certas;
- `DOUTORTEMPO OK ...`: o tempo de cada parte do quadro (o EE, o DMA, a VU1 e o GS) medido pelo relógio do console;
- `MEMMAPA OK ...`: onde o programa termina na RAM, quanto sobra para o heap e a pilha e o maior bloco que o `malloc`
  ainda dá (com o aviso, se ficar menos de 4 MB).

Se alguma dessas sair `FAIL`, ou o console travar antes do resumo, mande a foto da tela e o `REGISTRO.TXT`.

### 0.1 O painel de diagnóstico (só na ISO de teste)

Sem um leitor de cartão no PC, a tela é o jeito de me trazer o que aconteceu. A ISO de teste tem um **painel à direita**,
atualizado a cada 10 quadros. Ele existe **só no jogo de teste**: a engine e os seus jogos não têm nada disto. O código
fica em `tools/ps2_teste_console/diagnostico.c` e entra por remendos na cópia `projects_ps2/TesteConsole`.

| Linha do painel | O que quer dizer |
|---|---|
| `DIAG Q1234 60FPS` | O quadro atual e os quadros por segundo de verdade (o contador do processador) |
| `OK24 FAIL0 SKIP7` | A contagem dos autotestes até agora (verde = sem falhas) |
| `E21.2 TEXTOTEST` (até 5 linhas) | Uma falha: **E** + o número do autoteste (tabela abaixo) + **.** + o 1º número que ele mediu. Copie exatamente como aparece |
| `PERS VU-SKIN TEX` | Como o personagem foi desenhado neste quadro: `VU-SKIN` (o skin pela VU1), `VU` (pela VU1, skin no processador) ou `EE` (todo pelo processador); `TEX` ou `SEM-TEX` |
| `VU1 L42 T1304 EE446` | Lotes da VU1, triângulos pela VU1 e pelo processador |
| `VIVO ok` ou `VIVO E70 E71` | Problemas **agora** (tabela abaixo) |
| `LENTOS 0 TELAS 2` | Quadros que passaram de 2 vsyncs; a engine usa sempre duas telas |
| `SEL+QUA ...` (4 linhas) | O estado das chaves de teste |

**As chaves de teste** (segure **Select** e aperte; enquanto o Select está apertado, os botões não vão para o jogo):

| Botão | O que troca |
|---|---|
| Select + **Quadrado** | o skin do personagem pela VU1 ⇄ pelo processador |
| Select + **Triângulo** | o personagem com textura ⇄ sem textura (fica cinza claro) |
| Select + **Bola** | o personagem pela VU1 ⇄ todo pelo processador |

Cada troca vai também para o registro (`PS2ENGINE:DIAGCHAVE ...`).

A troca Select + X (uma tela ou duas) resolveu o bloco preto no console: era a tela única, que a TV mostrava no
meio do desenho. Desde 2026-10-14 a engine usa sempre duas telas, e essa troca saiu.

**O Doutor (em todos os jogos, não só no de teste):** **L1 + R1 + Select** liga e desliga as **barras do tempo do
quadro**, no alto da tela (100% = a marca branca = 1/60 s): azul = o processador (EE), amarelo = o DMA, roxo = a VU1,
vermelho = o GS. Embaixo, os tempos em milissegundos. Com as barras ligadas, a cor de fundo do GS (BGCOLOR) também muda
a cada etapa (aparece na borda da TV, se ela mostrar). Na ISO de teste as barras começam ligadas. O Doutor também confere
cada cadeia de DMA antes de mandar; se achar um erro, o quadro não vai (o console não trava) e aparece embaixo, em
vermelho, com a contagem:

| Erro do Doutor | O que é |
|---|---|
| `ERR_ALIGN_16` | Uma tag ou os dados do DMA fora do alinhamento de 16 bytes |
| `ERR_CACHE_HAZARD` | Dados com cache mandados sem o FlushCache |
| `ERR_VU1_OVERFLOW` | Um UNPACK que passa da metade do buffer da VU1 ou escreve na área fixa |
| `ERR_VIF` | Um comando VIF que a engine não manda, ou um MSCAL fora do microprograma |
| `ERR_CADEIA` | Uma tag de DMA que a engine não usa, ou a cadeia sem fim |
| `ERR_GS_GUARD_BAND` | Uma matriz com um número que o GS não aguenta |
| `ERR_VRAM_OVERLAP` | Uma textura em cima das telas ou do zbuffer |

**Os códigos dos autotestes (E01 a E39):**

| Código | Autoteste | Código | Autoteste | Código | Autoteste |
|---|---|---|---|---|---|
| E01 | INIT_FAIL | E14 | TEXTEST | E27 | VIDEOTEST |
| E02 | INIT_GS_OK | E15 | TEX4TEST | E28 | VIDEOSOM |
| E03 | VRAMTEST | E16 | TERRENO | E29 | MPEGTEST |
| E04 | MATHTEST | E17 | TERRENOJOGO | E30 | MPEGGRANDE |
| E05 | JOGADORTEST | E18 | SOMLOAD | E31 | INTRO |
| E06 | ANIMTEST | E19 | SOMTEST | E32 | PADTEST |
| E07 | PERSIA | E20 | TEXTOLOAD | E33 | DRAWTEST |
| E08 | RECORTETEST | E21 | TEXTOTEST | E34 | TELATEST |
| E09 | CARTAOTEST | E22 | LUATEST | E35 | VU1TEST |
| E10 | CARTAOPC | E23 | LUAJOGO | E36 | SKINVU |
| E11 | DISCOTEST | E24 | MUSICATEST | E37 | IOPPATCH |
| E12 | PACOTETEST | E25 | MUSICA | E38 | REGISTROMC |
| E13 | MODELTEST | E26 | USBTEST | E39 | RESUMO |
| | | | | E40 | LUZTEST |
| | | | | E41 | FAIXATEST |
| | | | | E42 | FAIXAVU |
| | | | | E43 | PARTICULATEST |
| | | | | E44 | PARTICULATELA |
| | | | | E45 | SOMBRATEST |
| | | | | E46 | SOMBRATELA |
| | | | | E47 | LODTEST |
| | | | | E48 | LODTELA |
| | | | | E49 | OCTREETEST |
| | | | | E50 | LZ4TEST |
| | | | | E51 | TEXGS |
| | | | | E52 | ESTRESSEDMA |
| | | | | E53 | ESTRESSEFLOAT |
| | | | | E54 | ESTRESSEGS |
| | | | | E55 | ESTRESSESIF |
| | | | | E56 | CRASHTEST |
| | | | | E57 | CONTROLETEST |
| | | | | E58 | TELALARGA |
| | | | | E59 | AGUATEST |
| | | | | E60 | AGUATELA |
| | | | | E61 | IKTEST |
| | | | | E62 | IKJOGO |
| | | | | E63 | BLOOMTEST |
| | | | | E64 | NEBLINATEST |
| | | | | E65 | REFLEXOVU |
| | | | | E66 | REFLEXOTELA |
| | | | | E67 | INSPETORVRAM |
| | | | | E68 | RECARGATEST (SKIP pelo disco: só com o ps2link) |
| | | | | E69 | ANELTEST |
| | | | | E70 | MIRATEST |
| | | | | E71 | MIRAJOGO |
| | | | | E72 | UCABTEST |
| | | | | E73 | RWTEST |
| | | | | E74 | RWTELA |
| | | | | E75 | RWTXDTEST |
| | | | | E76 | RWTXDTELA |
| | | | | E77 | RWNATIVO |
| | | | | E78 | RECORTEVU |
| | | | | E79 | RECORTETELA |
| | | | | E80 | FLUXOTEST |
| | | | | E81 | MARCASTEST |
| | | | | E82 | SALATEST |
| | | | | E83 | CAMERATEST |
| | | | | E84 | CAMPOTEST |
| | | | | E85 | ENTIDADETEST |
| | | | | E86 | DIALOGOTEST |
| | | | | E87 | DIALOGOTELA |
| | | | | E88 | RWINSTTEST |
| | | | | E89 | RWALFATEST |
| | | | | E90 | SOMBRAPLANAR |
| | | | | E91 | DECALTEST |
| | | | | E92 | DECALTELA |
| | | | | E93 | PAUSATEST |
| | | | | E94 | PAUSATELA |
| | | | | E95 | SOM3DTEST |
| | | | | E96 | SOM3DJOGO |
| | | | | E97 | CREDITOSTEST |
| | | | | E98 | CREDITOSTELA |
| | | | | E99 | REVERBTEST |
| | | | | E100 | VOZTEST |
| | | | | E101 | VOZDISCO |
| | | | | E102 | SIMDTEST |
| | | | | E103 | SPRITETEST |
| | | | | E104 | SPRITETELA |
| | | | | E105 | CAMADA2DTEST |
| | | | | E106 | CAMADA2DTELA |
| | | | | E107 | MEMMAPA |
| | | | | E108 | INVTEST |
| | | | | E109 | DOFTESTE |
| | | | | E110 | SPAWNTEST |
| | | | | E111 | SALACICLO |
| | | | | E112 | IKRAMPA |
| | | | | E113 | LUAQUADRO |
| | | | | E114 | SPU2CHEIO |
| | | | | E115 | OBJETOTEST |
| | | | | E116 | LUZASSADATEST |
| | | | | E117 | ATORTEST |
| | | | | E118 | ATORJOGO |
| | | | | E119 | CINEMATEST |
| | | | | E120 | CINEJOGO |
| | | | | E121 | MUSICAFAIXA |
| | | | | E122 | AMBTEST |
| | | | | E123 | AMBJOGO |
| | | | | E124 | FITATEST |
| | | | | E125 | FITAGRAVOU |
| | | | | E126 | REPLAYTEST |
| | | | | E127 | MUSICAUDIO |

E999 = um autoteste que não está na lista (a lista passou de 99).

**Os códigos ao vivo:**

| Código | O que o console não conseguiu |
|---|---|
| E70 | O pacote da VU1 deste quadro não coube (parte do desenho ficou de fora) |
| E71 | Algum quadro passou de 2 vsyncs (o jogo ficou lento ou travou um instante) |
| E72 | O controle da porta 1 não está pronto |
| E73 | Nada foi desenhado pela VU1 depois do quadro 120 |

**O que me trazer:** uma foto (ou o texto copiado) do painel e, se algo na tela estiver errado, qual chave de teste fez
o problema sumir. Exemplo: "o bloco preto sumiu com Select + Quadrado".

**O 480p (triângulo + X):** só com o cabo componente (os 3 plugues vermelho, verde e azul do vídeo). Ligue o jogo
segurando △ e × até a imagem aparecer (os primeiros 3 segundos): a TV passa para 480p (a imagem fica mais firme, sem o
tremor das linhas). Com o cabo comum (o amarelo), não segure: a tela ficaria preta. A linha `VIDEOMODO` do registro diz
o modo.

**A vibração (Select + R1):** segurando Select, aperte R1: os 2 motores do DualShock 2 vibram 1 segundo (o grande
forte). A linha `CONTROLE OK` do registro diz se o seu controle ficou no modo DualShock, com a pressão dos botões e com
os motores; se a vibração não vier, mande essa linha.

**A tela de crash (Select + L2 + R2):** segurando Select, aperte L2 e R2 juntos: o jogo faz uma leitura de memória
desalinhada de propósito e a TV tem de mostrar a tela de crash (fundo vermelho escuro, "O JOGO PAROU", a causa 4
ENDERECO NA LEITURA, o BADVADDR 00100003 com "DESALINHADO A 16 BYTES" e os registradores). Depois disso o console
precisa ser desligado. Mande uma foto: ela prova o tratador de exceções no hardware de verdade.

**O que só o console prova:** o hardware real (o GS, o IPU, o SPU2 e o leitor de DVD do seu console) e a velocidade de verdade. O teste pela rede (seções abaixo) traz o registro direto para o PC, mas precisa do ps2link.

## 1. O que você precisa

| Item | Para quê | Observação |
|---|---|---|
| Um PS2 com porta de rede | Receber o jogo pela rede | O **slim** (SCPH-7xxxx em diante) já tem a porta. O **fat** (SCPH-3xxxx/5xxxx) precisa do **adaptador de rede** oficial na traseira |
| Um cabo de rede | Ligar o PS2 ao roteador (o mesmo do PC) | Ou direto no PC, com IP fixo dos dois lados |
| Um jeito de abrir programas caseiros (homebrew) no seu PS2 | Abrir o ps2link | O mais comum é um cartão de memória com o **FreeMcBoot** e o **uLaunchELF** (wLaunchELF). Isso é do seu console e fica por sua conta: a engine não instala nem modifica nada no PS2 |
| Um pendrive em FAT32 | Levar o ps2link para o console | Qualquer um pequeno serve |
| Um cartão de memória com uns 100 KB livres, na porta 1 | O teste do cartão (CARTAOTEST) | O jogo grava e apaga um arquivo de teste e deixa um `PROVA.SAV` de 1 KB na pasta `PS2ENGINE` (pode apagar depois) |
| Opcional: um teclado e um mouse USB | O teste USB (USBTEST) | Ligue antes de mandar o jogo |

## 2. No PC: deixar as ferramentas prontas

Rode na raiz do projeto. Cada comando diz `pronto` ou o que falta:

```bash
tools/bin/ps1cli.exe ps2 status
```

Se faltar o ps2link, compile-o da fonte oficial:

```bash
sh tools/ps2_setup/ps2link.sh
```

**Escolha um IP para o PS2.** Use a mesma rede do PC: se o PC é `192.168.0.15`, um IP livre como `192.168.0.50`. No Windows, `ipconfig` mostra o IP do PC e o gateway.

## 3. Levar o ps2link para o PS2

1. Ligue o pendrive no PC e grave o ps2link com o IP escolhido. No Studio é a aba **📡 Console**, botão "Gravar o ps2link numa pasta". No terminal:

```bash
tools/bin/ps1cli.exe ps2 console preparar E:/PS2LINK --ip 192.168.0.50
```

   Troque `E:` pela letra do pendrive. Isso grava `PS2LINK.ELF` e `IPCONFIG.DAT` (o IP, a máscara e o gateway).
2. Ligue o pendrive no PS2 e ligue o console pelo FreeMcBoot.
3. Abra o **uLaunchELF**, vá em `mass:/PS2LINK/` e abra o `PS2LINK.ELF`.
4. A tela do ps2link aparece com o IP. Deixe o console assim: ele fica esperando o jogo.
5. No PC, confira se o console responde:

```bash
ping 192.168.0.50
```

   Se não responder, veja a seção 8.

## 4. Mandar o jogo e ler os resultados

No Studio é a aba **📡 Console**: ponha o IP e use "Mandar o jogo ao PS2". No terminal:

```bash
tools/bin/ps1cli.exe ps2 console enviar 192.168.0.50 projects_ps2/MeuJogoPS2
```

O comando faz três coisas:
- compila o jogo;
- manda o jogo pela rede;
- mostra as linhas `PS2ENGINE:...` que o console devolve.

No fim ele diz `[PS2 CONSOLE OK]` (chegou ao quadro 300 sem nenhuma falha) ou `[PS2 CONSOLE FALHOU]`. O registro inteiro também fica em `projects_ps2/MeuJogoPS2/build/ps2engine.log`.

**O console ao vivo no Studio (18/11/2026):** com a caixa **"Com o relatório"** marcada (o padrão), o jogo vai na versão
de teste, e o que ele grava volta pelo cabo para a pasta `build` do projeto no PC (o `host:` do ps2link). Embaixo do
registro, o 📡 Console mostra sozinho, a cada segundo:
- **os gráficos do console de verdade:** o FPS de cada resumo de sala (a cada 30 s e ao trocar de sala) contra os 58 da
  regra 5, o pior quadro contra os 20 ms e o tempo do EE na lógica do quadro, com o estado em palavras (✔ dentro, ⚠ perto,
  ✖ passou);
- **a última foto da tela**, no tamanho do jogo: no controle, **L1 + R1 + L2 + R2** tira uma (`build/RELATORIO/FOTO_001.PPM`...).

Assim não precisa mais fotografar a TV com o celular para mostrar o que aconteceu: a foto chega no PC.

Para mandar de novo (o ps2link volta a esperar):

```bash
tools/bin/ps1cli.exe ps2 console reiniciar 192.168.0.50
```

## 5. O que conferir (o jogo testa sozinho; você olha e escuta)

| Linha no registro | O que ela prova no console | Você confere |
|---|---|---|
| `IOPPATCH OK` | A BIOS de verdade carrega os módulos de dentro do jogo | — |
| `VRAMTEST`, `DRAWTEST`, `TELATEST OK` | O GS desenha a cena | A cena na TV: chão xadrez, cubo, personagem e texto |
| `VU1TEST OK` | O microprograma da VU1 desenha (o padrão) | Nada pisca nem some quando a câmera gira (L1/R1) |
| `MPEGTEST OK`, `MPEGGRANDE OK` | O decodificador de vídeo (IPU) e o vídeo de 640x448 | Cores lisas por alguns quadros no começo |
| `VIDEOTEST OK`, `VIDEOSOM OK` | Theora e Vorbis no processador | — |
| `INTRO OK ..., com som` | A intro do projeto | O vídeo **e o som** dele, se o projeto tiver intro |
| `SOMTEST OK` | O SPU2 tocou o som de teste no tempo certo | Um tom curto |
| `MUSICATEST OK`, `MUSICA OK` | O mixer da música | As notas da música (se o projeto tiver uma) |
| `CARTAOTEST OK` | Gravar, ler e apagar no cartão da porta 1 | — |
| `USBTEST OK ...; teclado aberto; 1 mouse(s)` | O USB | Com o teclado e o mouse ligados, as setas e o espaço movem o jogador |
| `PADTEST OK` | O controle | O direcional anda, X pula, L1/R1 giram a câmera |
| `LUATEST OK`, `LUAJOGO OK` | O Lua com a memória fixa | — |
| `PERSIA OK` ou `SKIP` | O personagem importado (se o projeto tiver) | O personagem anda e pula com a animação |
| `FRAME 300` | 5 s de jogo sem travar | — |

## 6. O que me mandar de volta

- **Tudo o que o comando `enviar` escreveu** e o arquivo `projects_ps2/MeuJogoPS2/build/ps2engine.log`.
- **O modelo do console**: fica na etiqueta de baixo, como `SCPH-90001`.
- **Uma foto da TV** com a cena (pode ser do celular) e, se algo soou ou apareceu errado, uma frase dizendo o quê.
- Se der `FALHOU`: a última linha `PS2ENGINE:` que apareceu antes de parar. Ela diz em que ponto o jogo ficou.

## 7. Testar o disco (a ISO) no console

```bash
tools/bin/ps1cli.exe ps2 iso projects_ps2/MeuJogoPS2
```

Isso grava `build/jogo.iso`, e há dois jeitos de rodar:
- **Pelo Open PS2 Loader (OPL)**: copie a ISO para a pasta `DVD/` de um pendrive (ou de um HD interno ou de rede) e abra pelo OPL. Pelo pendrive o vídeo pode engasgar (o USB do PS2 é lento); pelo HD ou pela rede fica melhor.
- **Num DVD-R**: só roda num console que aceite discos gravados. Isso depende do console e fica por sua conta.

O jogo do disco escreve `DISCOTEST OK` e `PACOTETEST OK` no registro. Sem o ps2link, o registro não volta ao PC: confira pela tela.

## 8. Depurar com o GDB (opcional)

O ps2gdb tem licença **só não comercial**: use-o só para achar erros e nunca distribua esse build.

```bash
sh tools/ps2_setup/ps2gdb.sh
```

```bash
tools/bin/ps1cli.exe ps2 console depurar 192.168.0.50 projects_ps2/MeuJogoPS2
```

O jogo para logo depois de começar e o GDB abre no terminal, já ligado ao console. Use `break arquivo.c:linha` para pôr um ponto de parada e `continue` para o jogo seguir.

**No Studio, sem terminal (18/11/2026):** no 📡 Console, a seção **🐞 Depurar no console** faz o mesmo caminho (compila o
build de depuração, manda ao PS2 e espera o jogo parar para o GDB) e liga no console (`IP:12`). Ali dá para:
- ⏸ pausar, ▶ continuar e ⏭ dar um passo;
- 🔍 ler uma variável pelo nome do código (os símbolos do `jogo.elf`) ou um endereço (`0x00100000`): o valor e 64 bytes;
- 🔴 pôr e ⭕ tirar um ponto de parada por função ou endereço (o jogo para ali e o painel avisa);
- 🧮 ver os registradores como o ps2gdb manda (a ordem deles ainda se confere no console, no primeiro teste).

O botão **🐞 GDB no terminal** continua para quem quer os comandos do GDB do ps2dev.

## 9. Quando não funciona

| Sintoma | O que fazer |
|---|---|
| O `ping` não responde | Confira o cabo, a luz da porta de rede do PS2, o IP (mesma rede do PC e livre) e o gateway. No adaptador do fat, confira se ele está bem encaixado |
| "O ps2client terminou sem o jogo responder" | O firewall do Windows pode estar barrando o `ps2client.exe`. Deixe ele passar nas redes privadas. O ps2link usa as portas 18193 (TCP) e 18194 (UDP) |
| O jogo começa e para numa linha | Mande essa última linha (seção 6). Os testes foram feitos para dizer onde parou |
| `CARTAOTEST FAIL sem memory card` | Ponha um cartão de PS2 formatado na porta 1 |
| Sem som | Confira o cabo de áudio e o volume da TV. O `SOMTEST` e o `MUSICA` dizem se o som saiu do jogo |

## A posição da imagem (o menu de Opções)

A opção "Posição X / Y" do menu (`"menu": true`) move a imagem na TV pelo `graph_set_screen` do ps2sdk. O GS não deixa ler
esse ajuste de volta, então o emulador não prova que a imagem andou: confira no console, abrindo Opções e mudando a
posição com as setas para os lados (a imagem inteira tem de andar 2 pixels por aperto).
