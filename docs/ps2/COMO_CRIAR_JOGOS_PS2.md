# Como criar jogos de PS2 com a engine de PS2

**Atualizado em:** 2026-10-13 (fase 1 + texturas, som, memory card, texto, disco/ISO, jogador, importar RenderWare; depois: desenho pela VU1 e pelo ps2gl, personagem animado, Lua, USB, vídeo Theora e MPEG, música MIDI, cartão de memória no PC, PCSX2, ps2link e `.txd` de PS2). Este guia muda junto com a engine: cada módulo novo entra aqui com o passo a passo e o comando que prova que funciona. O que cada parte faz está em [MODULOS_DA_ENGINE_PS2.md](MODULOS_DA_ENGINE_PS2.md).

> **PS1 e PS2 nunca se misturam.** A engine de PS2 fica em `engines/ps2/`, os projetos de PS2 em `projects_ps2/`, os comandos em `ps1cli ps2 ...` e o gate em `verify.py ps2`. Nada do jogo em C do PS1 (`projects/`, `runtime/`, `sdk/`) entra num jogo de PS2, e vice-versa.

## 1. O que dá para fazer hoje (fase 1)

| Pronto e provado | Como provar |
|---|---|
| Instalar as ferramentas abertas (ps2dev, ps2sdk, gsKit, emulador Play!) com SHA-256 conferido | `sh tools/ps2_setup/instalar.sh` e `ps1cli ps2 status` |
| **No Studio**: a tela inicial (continuar, abrir, novo com os blocos PS1 e PS2) e a janela do projeto de PS2 (seção 19) | `Ps2StudioTests` |
| Criar um projeto de PS2 3D a partir do modelo | `ps1cli ps2 novo <nome>` |
| Criar já com um gênero (terceira pessoa, câmera fixa, primeira pessoa, plataforma) | `ps1cli ps2 novo <nome> --genero terceira` |
| Compilar o jogo (`build/jogo.elf`) | `ps1cli ps2 build projects_ps2/<nome>` |
| Rodar no Play! e ler os autotestes do jogo | `ps1cli ps2 run projects_ps2/<nome>` |
| Tela 640x448 com zbuffer, chão em grade, cubo com Gouraud | autotestes `INIT_GS_OK`, `VRAMTEST`, `DRAWTEST`, `TELATEST` |
| **Recorte**: triângulos que passam da borda ou ficam perto da câmera são cortados (sem riscos nem buracos) | `RECORTETEST OK` |
| **Jogador**: anda com o direcional, pula com X, colide com o cubo e os objetos, sobe em caixas pulando; câmera atrás dele (L1/R1 giram, L2/R2 aproximam) | `JOGADORTEST OK` e os 8 pontos do roteiro iguais à conta do gate |
| **Personagem animado** no lugar da caixa: anda balançando as pernas e os braços, respira parado, dobra as pernas no pulo e vira para onde anda | `ANIMTEST OK` |
| **Personagem importado com esqueleto**: um GLB com skin ou um personagem pronto do Studio, com os clipes parado, andar e pular (seção 20) | `PERSIA OK` |
| **Desenho pela VU1** (microprograma próprio), pelo EE ou pelo **ps2gl**, escolhido no projeto (seção 8) | `VU1TEST OK` e, no gate, a mesma cena nos três |
| **Scripts em Lua 5.4** (seção 9) | `LUATEST OK` e `LUAJOGO OK` |
| **Vídeo de abertura** em MPEG-2 (no IPU, até 640x448) ou Theora (no EE), **com som**, nos três desenhos (seção 10) | `MPEGTEST`, `MPEGGRANDE`, `VIDEOTEST`, `VIDEOSOM` e `INTRO OK ..., com som` |
| **Música MIDI** com instrumentos de SoundFont: filtro, LFOs, moduladores, reverb e chorus; o FluidR3_GM livre como padrão (seção 11) | `MUSICATEST OK` (7 provas) e `MUSICA OK` |
| **Teclado e mouse USB** (seção 12) | `USBTEST OK` |
| **Cartão de memória no PC**: ler e gravar os saves do PCSX2 (seção 13) | `CARTAOPC OK` e `Ps2CartaoTests` |
| **PCSX2** como 2º emulador, com a BIOS do seu console (seção 14) | a rodada do PCSX2 no gate |
| **PS2 de verdade** pela rede, com o ps2link (seção 15 e o passo a passo em [TESTE_NO_CONSOLE.md](TESTE_NO_CONSOLE.md)), e o GDB pelo ps2gdb só para depurar | ainda sem console para provar |
| **`.txd` de PS2** no importador (seção 16) | `RwTxdTests` |
| Objetos da Produção IA dentro do jogo, com a cor de cada face | `MODELTEST OK` e a imagem `ps2tela.ppm` |
| **Texturas** de 8 bits (256 cores) nos objetos, repetindo como no PS1 | `TEXTEST OK` e, no gate, as cores exatas da textura na tela |
| **Som** no SPU2: as falas da Produção IA (o VAG da esteira) tocando no jogo | `SOMLOAD OK` e `SOMTEST OK` (o som toca até o fim no tempo certo) |
| **Memory card**: gravar, ler (com soma de conferência) e apagar um save | `CARTAOTEST OK` |
| **Texto na tela** (HUD, menus, legendas) com fonte livre ou TTF/OTF do projeto, com acentos | `TEXTOLOAD OK` e `TEXTOTEST OK` (os pixels do texto na tela iguais aos do atlas) |
| **Disco**: gerar a ISO que dá boot (`SYSTEM.CNF`) e ler arquivos do disco no jogo | `ps1cli ps2 iso`, `ps1cli ps2 run --disco` e `DISCOTEST OK` |
| **Assets pelo disco**: no disco, os objetos e os sons da Produção IA vão num pacote (`ASSETS/PACOTE.BIN`), fora do ELF | `PACOTETEST OK` e o MODELTEST/TEXTEST/SOMTEST com o que veio do pacote |
| **Importar modelos RenderWare** (`.dff`) com as texturas | `ps1cli ps2 importar` e `RwDffTests` (os 255 `.dff` das pastas de documentação abrem) |
| Esteira de IA com os limites do PS2 (mais faces, textura de 256 cores, voz a 24000 Hz) | `Ps2EngineTests` |
| Prova completa numa cópia limpa | `python tools/verify/verify.py ps2` |

**Ainda não tem** (ver [MODULOS_DA_ENGINE_PS2.md](MODULOS_DA_ENGINE_PS2.md), seção "O que falta"): rampas e escadas, um `.dff` com skin como personagem, o 2D e o teste num PS2 de verdade (o passo a passo para você fazer: [TESTE_NO_CONSOLE.md](TESTE_NO_CONSOLE.md)).

## 2. Instalar (uma vez)

Na raiz do repositório, no Git Bash:

```bash
sh tools/ps2_setup/instalar.sh
```

Ele baixa:

- **ps2dev v2.0.0** (≈ 272 MB) do GitHub oficial do ps2dev: os compiladores do EE e do IOP, o ps2sdk e o gsKit (licença AFL-2.0);
- as **DLLs de 32 bits do MinGW** que esse compilador precisa (repo.msys2.org; cada pacote conferido pelo SHA-256 do índice);
- o emulador **Play! 0.72** (licença BSD) de purei.org. Ele tem BIOS própria, então **não precisa da BIOS de um PS2**.

Tudo fica em `tools/ps2/`, fora do git. Precisa de: `curl`, `tar`, **Python 3.14+** e o **7-Zip**. O make é o mesmo do PS1 (w64devkit).

Confira:

```bash
ps1cli ps2 status
```

Tem de aparecer `[PS2 PRONTO]`.

## 3. Criar o projeto

```bash
ps1cli ps2 novo MeuJogoPS2
```

Cria `projects_ps2/MeuJogoPS2/` a partir de `engines/ps2/modelo3d/`, com a marca `ps2projeto.json`. É essa marca que diz "este projeto é de PS2". O comando nunca sobrescreve um projeto que já existe.

**Os modelos de gênero (MJ11):** `ps1cli ps2 novo MeuJogo --genero terceira|fixa|primeira|plataforma` já sai com uma fase
de exemplo feita dos moldes (o chão de 40 m, duas casas ou a escada de blocos), o `scripts/jogo.lua` do gênero com o
`PERCURSO` e o alvo de 30 fps do jogo de ação no `ps2projeto.json` (o `fps_alvo` do gate e a `queda30`):

| Gênero | A câmera e o controle |
|---|---|
| `terceira` | a câmera que segue, suave e encostando nas paredes; R1 segura a mira (o corpo vira para onde a câmera olha) |
| `fixa` | uma câmera parada no alto de cada zona, como nos jogos de terror |
| `primeira` | a câmera nos olhos (1,6 m); o analógico direito mira |
| `plataforma` | a câmera que segue e a escada de blocos de 0,5 m, que pede o pulo (X) |

A câmera sobre o ombro do kit de ação (KA1 a KA4) ainda não existe: a terceira pessoa usa a câmera que segue. No build
de teste do gênero `primeira`, o TELATEST e o SOM3DJOGO reprovam, porque esses autotestes contam com a câmera atrás do
jogador; o jogo não tem defeito.

O projeto tem:

| Arquivo | Para que serve | Pode editar? |
|---|---|---|
| `src/main.c` | Liga o console (GS, controle), roda os autotestes e o laço de 60 quadros por segundo | Sim |
| `src/mundo.c`, `src/mundo.h` | O mundo: o chão, o cubo, a câmera e o desenho de cada quadro | Sim: é aqui que o jogo nasce |
| `src/modelos_ia.h` | A forma dos objetos da Produção IA no jogo e o limite de vértices | Só junto com o Studio (o limite tem de ser igual ao `Ps2Projeto.MaxVertsModelos`) |
| `src/modelos_ia.c` | **Gerado a cada build** a partir de `assets/ia/` (malhas, S/T, texturas e paletas) | Não (é regravado) |
| `src/som.c`, `src/som.h` | O som no SPU2 (iniciar, carregar, tocar, ver se ainda toca) | Sim |
| `src/sons_ia.c` | **Gerado a cada build**: as falas da Produção IA no formato do `audsrv` | Não (é regravado) |
| `src/cartao.c`, `src/cartao.h` | O memory card (salvar, carregar, apagar, espaço livre) | Sim |
| `src/texto.c`, `src/texto.h` | O texto na tela (`Texto_Desenhar`, `Texto_Largura`) | Sim |
| `src/fonte_ps2.c` | **Gerado a cada build**: o atlas da fonte do projeto | Não (é regravado) |
| `src/jogador.c`, `src/jogador.h` | O jogador: andar, pular, gravidade e colisão com caixas (as regras estão no `jogador.h`) | Sim, mantendo o gate igual |
| `src/pacote.c`, `src/pacote.h` | Os assets: embutidos ou do pacote do disco (`g_Modelos`, `g_Sons`) | Não precisa |
| `src/vazio_ia.c` | As tabelas vazias do build do disco | Não |
| `src/disco.c`, `src/disco.h` | Ler arquivos do disco (`Disco_Ler`, `Disco_Tamanho`, `Disco_NoDisco`) | Sim |
| `src/personagem.c`, `src/personagem.h` | O personagem animado do jogador (as partes, o passo, o pulo) | Sim |
| `src/vu1.vsm`, `src/vu1.c`, `src/vu1.h` | O desenho pela VU1 (o microprograma e os lotes) | Com cuidado: o gate compara com o EE |
| `src/mundo_gl.cpp`, `src/mundo_gl.h` | O desenho pelo ps2gl | Sim |
| `src/script.c`, `src/script.h` | O Lua do jogo e a API `ps2.*` | Sim |
| `src/script_jogo.c` | **Gerado a cada build** a partir de `scripts/jogo.lua` | Não (é regravado) |
| `src/usb.c`, `src/usb.h` | O teclado e o mouse USB | Sim |
| `src/video.c`, `src/tela_video.c`, `src/mpeg.c` e `src/libmpeg/` | O vídeo (Theora no EE, MPEG no IPU com a cópia corrigida do libmpeg) | Sim (o `libmpeg/` com cuidado: é código do ps2sdk, AFL-2.0) |
| `src/video_intro.c` | **Gerado a cada build**: a intro do projeto | Não (é regravado) |
| `src/musica.c`, `src/musica.h` | O sequenciador e o mixer da música | Sim |
| `src/musica_ia.c` | **Gerado a cada build**: a música do projeto (MIDI + SoundFont) | Não (é regravado) |
| `teste/` | Os clipes e a música de teste dos autotestes | Não |
| `scripts/jogo.lua` (opcional) | O script do jogo | Sim: é o seu |
| `assets/video/intro.*`, `assets/musica/` (opcionais) | A intro e a música | Sim |
| `disco/` (opcional) | O que vai para o disco além do jogo, com o mesmo caminho (nomes 8.3) | Sim: é a sua pasta |
| `Makefile` | Como compilar com o ps2dev | Sim, com cuidado |
| `ps2projeto.json` | A marca de PS2 e as escolhas do projeto: `"desenho"` (`vu1`, `ee` ou `ps2gl`), `"video"` (`mpeg` ou `theora`), a fonte, o `"pacoteKb"` (o tamanho do pacote do quadro, abaixo) | Sim |

## 4. Compilar e rodar

```bash
ps1cli ps2 run projects_ps2/MeuJogoPS2
```

Isto:

1. gera o `src/modelos_ia.c`;
2. compila com o ps2dev;
3. abre o Play! com o `build/jogo.elf`;
4. espera o jogo chegar ao quadro 300;
5. mostra os autotestes e fecha o emulador.

Opções:

- `--seconds N`: tempo máximo, em segundos.
- `--until MARCADOR`: espera outra linha do log.
- `--sem-build`: roda o ELF que já existe.
- `--abrir`: deixa o emulador aberto para jogar.
- `--disco`: grava a ISO e dá boot por ela (como num console), em vez de rodar o ELF direto.
- `--emulador pcsx2`: roda no PCSX2 em vez do Play! (seção 14).
- `--json`: saída para outro programa (ou um agente de IA) ler.

Saída esperada (resumida):

```
[PS2 BUILD OK] ...\build\jogo.elf (0 objeto(s) e 0 som(ns) da Produção IA)
  PS2ENGINE:BOOT_OK modelo 3D, ps2sdk
  PS2ENGINE:INIT_GS_OK 640x448 32 bits, zbuffer 32 bits
  PS2ENGINE:VRAMTEST OK tela em 0, zbuffer em 286720, livre a partir de 2293760 bytes de 4194304
  PS2ENGINE:MATHTEST OK ...
  PS2ENGINE:CARTAOTEST OK gravou e leu 1000 bytes iguais (soma FNV), apagou; 8192 KB livres
  PS2ENGINE:TEXTEST SKIP nenhum objeto com textura
  PS2ENGINE:TEXTOLOAD OK fonte de 126 letras na VRAM (256x128, 33792 bytes)
  PS2ENGINE:MODELTEST SKIP o projeto ainda nao tem objetos da Producao IA
  PS2ENGINE:SOMTEST SKIP o projeto ainda nao tem sons da Producao IA
  PS2ENGINE:PADTEST OK porta 0 pronta no quadro 0
  PS2ENGINE:DRAWTEST OK primeiro quadro desenhado (140 triangulos)
  PS2ENGINE:TELATEST OK 29% da tela desenhada, 18 cores (imagem em host:ps2tela.ppm)
  PS2ENGINE:FRAME 300
[PS2 RUN OK] chegou em 'PS2ENGINE:FRAME 300'
```

Uma linha com `FAIL` reprova. O log fica em `Documentos/Play Data Files/vfs/host/ps2engine.log`, e a tela lida pelo próprio jogo em `ps2tela.ppm`, na mesma pasta.

**O Play! fica configurado no Vulkan com a leitura da VRAM ligada.** O `ps1cli` e o gate fazem isso sozinhos no `config.xml` do Play!, sem mexer nas outras opções. O motivo: o renderizador OpenGL do Play! só devolve um quadrado de 32x32 quando o jogo lê a tela, e o `TELATEST` precisa da tela inteira.

No emulador aberto (`--abrir`):
- o direcional anda (em relação à câmera);
- X pula;
- L1/R1 giram a câmera;
- L2/R2 aproximam e afastam.

O controle do Play! é configurado no menu dele.

## 5. Pôr objetos da Produção IA no jogo

1. Na aba 🤖 Criar com IA, a esteira produz o objeto em `assets/ia/<objeto>/`. Num projeto com a marca `ps2projeto.json`, ela usa sozinha os limites do PS2:

   | Tipo | Faces (PS1 → PS2) | Textura (PS1 → PS2) |
   |---|---|---|
   | Item minúsculo | 40 → 300 | 32 → 128 |
   | Item | 80 → 600 | 64 → 128 |
   | Arma | 120 → 1500 | 64 → 128 |
   | Objeto / móvel | 120 → 2000 | 64 → 256 |
   | Porta (a pronta) | a da peça | 128 → 256 |
   | Portão | 80 → 1500 | 128 → 256 |
   | Personagem / monstro | as do esqueleto pronto | 64 → 256 |

   Outras diferenças do PS2:
   - a textura tem 256 cores (8 bits), contra 16 no PS1;
   - a voz é mono a 24000 Hz, contra 11025 Hz no PS1;
   - a IA de modelagem usa resolução 128, contra 96 no PS1.

   A esteira fica na aba **🤖 Criar com IA da janela de PS2** (a mesma tela do Studio do PS1, com os limites acima porque
   o projeto tem a marca `ps2projeto.json`). A prévia mostra a malha; o objeto vai para o jogo pelo build, não por uma cena.
   Pelo Core, a classe `IaOrquestrador` apontando para o projeto de PS2 faz o mesmo (é o que os testes fazem).
2. Rode `ps1cli ps2 run projects_ps2/<jogo>`. O build gera `src/modelos_ia.c` com cada objeto que já tem malha. O personagem entra inteiro, na pose parada, com as cores das peças. Os outros objetos usam a textura deles (a `textura.png` da esteira, em 8 bits), aplicada pela mesma projeção em caixa de 1 m que o PS1 usa. Os objetos ficam em fila na frente do cubo.
3. Confira `MODELTEST OK n objeto(s)` e a imagem `ps2tela.ppm`.

Limites:
- **30.000 vértices somados** (10.000 triângulos) e **64 objetos**: o que passar fica de fora, e o build diz qual;
- **1,8 MB de VRAM** para as texturas (cada uma ocupa `max(lado, 64) x lado` bytes mais 1 KB da paleta): a que não couber deixa o objeto só com as cores, e o build avisa.

A "Montagem" da esteira num projeto de PS2 só confere a malha e avisa que o objeto entra no próximo build (no PS1 ela põe
o objeto na cena do Studio). Para pôr o objeto num lugar fixo da sala, use a aba 🏠 Cena. A "arma na mão" é do PS1: no PS2
a mão vem do personagem com esqueleto (.glb) e a arma da IA entra como objeto.

## 6. Sons, memory card e modelos de fora

**Sons.** As falas da Produção IA que já têm voz (`assets/ia/<objeto>/<fala>.vag`) entram sozinhas no jogo a cada build, em `src/sons_ia.c`.
- O VAG da esteira vira o formato do `audsrv`, o módulo de som aberto do ps2sdk: troca só o cabeçalho, os blocos ADPCM são os mesmos.
- No jogo, `Som_Tocar(indice, volume)` toca um som e `Som_Tocando(canal, indice)` diz se ele ainda está tocando (ver `src/som.h`).
- Limites: 64 sons e 1,5 MB da RAM de som (o SPU2 tem 2 MB).
- O `libsd.irx` e o `audsrv.irx` (do ps2sdk, abertos) vão **dentro do ELF**. O jogo não depende do LIBSD da ROM, que a BIOS própria do Play! não tem.

**Memory card.** `src/cartao.h`:
- `Cartao_Salvar("NOME.SAV", dados, tamanho)` grava;
- `Cartao_Carregar` lê;
- `Cartao_Apagar` apaga;
- `Cartao_Livre` diz o espaço livre.

Os saves ficam em `mc0:/PS2ENGINE/`, com um cabeçalho e uma soma de conferência. Um save corrompido não é carregado. Até 8 KB por save.

**Texto.** O jogo já mostra duas linhas de exemplo (o título no alto e a ajuda do controle embaixo).

Para pôr texto, use `Mundo_Texto(&mundo, linha, x, y, "texto", r, g, b)` (até 8 linhas, cada uma com até 95 letras):
- `x, y` é o canto de cima à esquerda, em pixels da tela de 640x448;
- `r, g, b` multiplicam a cor da fonte: 128 é a cor dela (branco), e 255 deixa mais claro;
- texto vazio apaga a linha;
- os acentos do português funcionam (o texto é UTF-8).

A fonte fica no `ps2projeto.json`:
- `"fonte"` aceita uma das fontes livres de `tools/fonts` (ex.: `"pacote:vt323/VT323-Regular.ttf"`) ou um TTF/OTF do projeto (ex.: `"fonts/minha.ttf"`);
- `"fonteTamanho"` vai de 6 a 40 px; o padrão é Press Start 2P, 16 px.

O build gera `src/fonte_ps2.c` com o atlas.

**Modelos RenderWare (`.dff`).**

```bash
ps1cli ps2 importar caminho/modelo.dff projects_ps2/MeuJogoPS2 --nome Bola --altura 1.5
```

O que o importador faz:
- lê o modelo com um leitor próprio, feito a partir da descrição pública do formato (sem o SDK da RenderWare);
- procura as texturas pelo nome do material, nas pastas `textures/` e ao lado do modelo (PNG, BMP, JPG ou TGA) e, se não achar, dentro dos dicionários `.txd` de PC (Direct3D 8/9) dessas pastas;
- grava tudo como um objeto em `assets/ia/<nome>/`: a malha com a UV do arquivo e as cores dos materiais;
- quando o modelo usa várias texturas, junta todas num atlas de 256 px;
- põe o objeto de pé no chão, na altura pedida.

Depois, `ps1cli ps2 run` já mostra o objeto. O `.txd` de PS2 também é lido (seção 16).

O mesmo comando importa `.glb`, `.gltf`, `.fbx`, `.obj` e `.ply` em um passo (MJ7) e imprime o relatório: os
triângulos (acima de 2.000 é aviso, a malha não é reduzida), a textura em 4 ou 8 bits e a VRAM, os LODs que o `lod.c`
monta, as caixas de colisão (as do MJ5 ou a caixa inteira) e o orçamento do PS2. Com `--previa`, o projeto não é
tocado: um projeto novo em `<TEMP_DIR>\ps2_previa` só com o objeto é compilado e aberto no PCSX2 (no Studio, o botão
🎮 Ver no PCSX2... da aba dos modelos). Ainda não são lidos os modelos "nativos" de console (montados para a VU): para esses, use a versão de PC do `.dff`.

## 7. O disco do jogo (ISO)

```bash
ps1cli ps2 iso projects_ps2/MeuJogoPS2
```

Compila o **build do disco** e grava `build/jogo.iso`, uma ISO9660 com setores de 2048 bytes (a forma de um DVD de PS2).

No build do disco, os objetos e os sons da Produção IA **não** vão compilados dentro do ELF. Eles vão num pacote, `ASSETS/PACOTE.BIN`. O jogo lê o pacote na partida, confere a soma e usa o que veio dele. O ELF fica pequeno, e os assets deixam de ocupar o executável.

O disco tem:
- `SYSTEM.CNF` com `BOOT2 = cdrom0:\JOGO.ELF;1` (o BIOS do console lê e carrega o jogo);
- o `JOGO.ELF`;
- `ASSETS/PACOTE.BIN` (os objetos e os sons);
- `ASSETS/TESTE.BIN` (o arquivo que o DISCOTEST confere);
- tudo da pasta `disco/` do projeto, com o mesmo caminho.

Os nomes seguem o ISO9660 nível 1: até 8 letras, ponto e até 3 letras (A-Z, 0-9 e _); pastas com até 8 letras. Um nome fora disso é recusado com o motivo.

**A ordem dos arquivos no disco (FR5, 21/11/2026).** O `SYSTEM.CNF` e o ELF vêm primeiro. Por padrão, o resto vai pasta
por pasta, em ordem alfabética: o `ASSETS/PACOTE.BIN` já fica logo depois do ELF. Para mudar, o `ps2projeto.json` ganha
a lista `ordemDisco`, do começo do disco para o fim; o `*` vale qualquer trecho:

```json
"ordemDisco": ["ASSETS/PACOTE.BIN", "VIDEO/*", "DADOS/*"]
```

O que a lista não cita vem depois, na ordem de sempre. As pastas e o diretório não mudam: o jogo acha cada arquivo pelo
nome. A ordem pesa num disco gravado, porque o laser anda menos entre leituras seguidas; pelo OPL no pendrive, quase não
pesa. Cada ISO grava o `build/jogo_lba.txt`: o primeiro setor (LBA), os setores, os bytes e o caminho de cada arquivo,
na ordem do disco. Um caminho da lista que não está no disco vira aviso. Uma ISO maior que 4,7 GB (um DVD de uma camada)
é recusada: precisaria de um DVD de camada dupla, que o gravador da engine não monta. Prova: `Ps2IsoOrdemTests`.

No jogo, `Disco_Ler("SONS/PORTA.ADP", buffer, tamanho)` lê o arquivo `disco/SONS/PORTA.ADP` (ver `src/disco.h`). `Disco_NoDisco(argv[0])` diz se o jogo veio do disco.

Para testar como num console: `ps1cli ps2 run projects_ps2/MeuJogoPS2 --disco`.

Gravar a ISO num DVD e jogar num PS2 de verdade depende do console (destravado ou com um carregador de discos de terceiros). Isso não foi testado aqui: a prova é no Play!.

## 8. Escolher quem desenha: VU1, EE ou ps2gl

No `ps2projeto.json`, `"desenho"` escolhe como o 3D é desenhado. Os três dão a mesma cena; o gate prova os três.

| `"desenho"` | O que é | Quando usar |
|---|---|---|
| `"vu1"` (o padrão) | Microprograma **próprio** da VU1 (`src/vu1.vsm`): a VU1 transforma os vértices, divide por w e manda os triângulos ao GS. O EE só monta os lotes. O que cruza a borda da tela ou fica perto da câmera continua no recorte do EE. | Sempre: é o mais rápido e não usa código de terceiros no desenho |
| `"ee"` | Tudo pelo EE (o recorte do `recorte.c`) | Para comparar, ou para depurar o desenho |
| `"ps2gl"` | A biblioteca **ps2gl** (LGPL-2.1), parecida com o OpenGL, que também desenha pela VU1 com os microprogramas dela (`src/mundo_gl.cpp`) | Se você quer escrever o desenho no estilo OpenGL. **Atenção à licença:** quem distribuir o jogo tem de permitir trocar a biblioteca (por exemplo, entregando os objetos `.o` do jogo junto). A intro em MPEG não toca nesse modo (ela vai em Theora) |

Prova: `VU1TEST OK ... triangulos pela VU1` (ou `pelo ps2gl`). No gate, a cena da VU1 sai igual à do EE (só 212 pixels diferentes de 286.720) e a do ps2gl fica parecida (o ps2gl arredonda as bordas de outro jeito; o texto e as texturas saem com as cores exatas).

## 9. Scripts em Lua

O jogo roda um script **Lua 5.4** do projeto: a lógica do jogo sem recompilar o C.

1. Crie `scripts/jogo.lua` no projeto. Ele pode ter `function iniciar()` (uma vez) e `function quadro(n)` (60 vezes por segundo).
2. O build embute o script no jogo (`src/script_jogo.c`, gerado; até 64 KB).

O que o script pode usar (tabela `ps2`; a lista completa está no `src/script.h`):

| Função | O que faz |
|---|---|
| `ps2.log(texto)` | Escreve `PS2ENGINE:LUA texto` no registro |
| `ps2.quadro()` | O número do quadro atual do jogo (60 por segundo): para contar tempo sem guardar o `n` do `quadro(n, botoes)` |
| `ps2.foto(nome)` | Grava a tela do quadro em `host:<nome>.ppm` (no Play!, a pasta vfs/host): para ver o jogo de longe, num teste ou numa fita |
| `ps2.texto(linha, x, y, texto, r, g, b, largura, centro)` | Uma linha do HUD (1 a 6); com `largura` (pixels), o texto quebra em até 3 linhas nessa faixa (22 px entre elas), centralizado com `centro = true`, e ganha a sombra preta (PM6); a linha 0 é o título da engine no alto ("VEKTOR ENGINE - modelo 3D"): o jogo troca ou apaga com `ps2.texto(0, 0, 0, "")` |
| `ps2.jogador()` | Devolve `x, y, z, no_chao` |
| `ps2.teleportar(x, y, z)` | Põe o jogador num lugar |
| `ps2.botao("x")` | `true` se o botão está apertado (`"cima"`, `"triangulo"`, `"l1"`, `"start"`...) |
| `ps2.som(i, volume [, prioridade])` | Toca o som `i` da Produção IA; a prioridade (F33: `"ambiente"`, `"inimigo"`, a padrão, `"jogador"` ou `"interface"`) decide, com as 24 vozes cheias, qual voz o som toma: a de menor prioridade e, nela, a mais baixa, nunca uma de prioridade maior |
| `ps2.video("nome")` | Toca o vídeo `assets/videos/nome.*` no meio do jogo (só no disco; o nome tem de 1 a 8 letras, dígitos ou `_`, e `INTRO` é a intro; Start ou X pulam; a música para e volta na mesma faixa). Toca antes do próximo quadro do script. Devolve `false` se o nome não serve; vídeo que falta no disco sai no registro como `VIDEOLUA FAIL`. O `.m2v` de mais de 4 MB toca em fluxo do disco (um anel de 256 KB lido por uma thread; HE7): o vídeo longo não precisa caber no heap |
| `ps2.tecla(codigo)`, `ps2.mouse()` | O teclado e o mouse USB |
| `ps2.luz_padrao()`, `ps2.luz_neutra()`, `ps2.luz(i, dx, dy, dz, r, g, b)`, `ps2.luz_ambiente(r, g, b)`, `ps2.luz_modo("sh" \| "half_lambert")` | A luz (seção 27) |
| `ps2.particulas(x, y, z, n, r, g, b [, vel, vida, tam])` | Uma explosão de partículas (seção 29) |
| `ps2.particula(x, y, z, vx, vy, vz, vida, tam, r, g, b)` | Uma partícula só, com a velocidade dada (o alfa cai com a vida: a fumaça que se desfaz). Do fumante, 04/11 |
| `ps2.particulas_gravidade(g)` | A gravidade de todas as partículas (9,8 = caem; negativa = sobem, como a fumaça). Vale para todas as da cena |
| `ps2.osso_ponto(i)` | `x, y, z` da junta do osso `i` do jogador no mundo (a ordem do skin do .glb); `nil` se não tem. Ex.: a brasa do cigarro |
| `ps2.vibrar(s_pequeno, forca, s_grande)`, `ps2.pressao("x")`, `ps2.analogico()` | O DualShock 2 (seção 36) |
| `ps2.tela_larga(true/false)` | A imagem em 16:9 ou 4:3 (seção 37) |
| `ps2.agua(x, z, largura, profundidade, nivel [, amplitude, r, g, b])`, `ps2.agua_desligar()` | Um lago com ondas (seção 38) |
| `ps2.agua_foto(x, z, largura, profundidade, nivel, modelo [, azulejo, correnteza_x, correnteza_z, amplitude, r, g, b])` | A água com a textura de um modelo do jogo correndo com a correnteza (RV32, seção 38); devolve `true` ou `false` |
| `ps2.olhar(x, y, z)`, `ps2.olhar_parar()` | A cabeça do personagem vira para um ponto (seção 39) |
| `ps2.morph(alvo, peso)`, `ps2.morph_pesos(tabela)`, `ps2.morphs()` | As formas (morph targets) do personagem: piscar, boca, músculo (seção 60x) |
| `ps2.piscar(ligar [, segundos])`, `ps2.expressao(alvo, peso [, segundos])` | O piscar sozinho e a expressão que entra devagar, por cima das formas e da fala (N22) |
| `ps2.bloom(forca)` | O brilho que vaza dos claros, de 0 (desligado) a 128 (seção 40) |
| `ps2.neblina(comeco, fim [, r, g, b])`, `ps2.neblina_desligar()` | A neblina pela distância (seção 41) |
| `ps2.nevoa(camadas [, r, g, b, alfa, vento_u, vento_v])` | A névoa que anda por cima da tela (N25): até 3 camadas de fiapos com o vento, a de trás mais lenta; `ps2.nevoa(0)` desliga. A cor de 0 a 255, o alfa até 128 (48 sem dizer), o vento em texels por segundo |
| `ps2.reflexo(objeto, forca)` | O reflexo de metal ou vidro num objeto, de 0 (sem) a 128 (seção 42) |
| `ps2.fantasma(modo)` | O fantasma do contra o tempo: `"gravar"` guarda o caminho do jogador (do começo; ~136 s), `"tocar"` mostra o boneco translúcido refazendo o caminho, `"parar"`; devolve as chaves da fita (`"desenhos"`: os quadros em que ele apareceu). O fantasma não colide e usa a pose do jogador; só com o personagem pela VU1 |
| `ps2.fantasma_tv(x, y, z)` | As câmeras de TV do replay: cada chamada põe uma câmera fixa (até 8); tocando a fita (`ps2.fantasma("tocar")`), a mais perto do fantasma olha para ele, com o zoom pela distância (75° até 3 m, 25° de 24 m em diante). Sem argumento, tira todas. Devolve quantas há |
| `ps2.cascas(objeto, n, alt, vento)` | Pelos ou grama no objeto posto (o número de `ps2.objeto`): `n` cascas (0 tira, até 8) até `alt` metros (padrão 0,1) pela normal, `vento` de 0 a 1 balançando as pontas. Só no desenho pela VU1. Devolve `true` se o objeto existe. Cada casca redesenha a malha: use em objetos pequenos (um tapete, um bicho) |
| `ps2.tela_dividida(ligar, x, y, z, alvo_x, alvo_y, alvo_z)` | A tela dividida para 2 jogadores: em cima a câmera do jogo, embaixo a 2ª câmera em (x, y, z) olhando o alvo (chame a cada quadro para ela seguir o 2º jogador). Os objetos vão um nível de detalhe abaixo. Só no desenho pela VU1 (nos outros devolve `false`). Sem argumento, devolve quantas vistas o último quadro desenhou |
| `ps2.luz_mapa(liga)` | Liga ou desliga o lightmap das lâmpadas (seção 42); a sala remonta. Devolve os objetos com o mapa na última montagem |
| `ps2.inspetor_vram(liga)` | Mostra a memória de vídeo na tela (seção 43) |
| `ps2.mira()` | A distância em metros do que está no centro da tela, ou `nil` (seção 45) |
| `ps2.rw_modelo(caminho, x, y, z)`, `ps2.rw_mover(n, x, y, z)`, `ps2.rw_apagar(n)` | Um modelo RenderWare (.dff ou .bsp) no mundo (seção 47) |
| `ps2.rw_texturas(caminho)` | As texturas de um .txd, antes dos modelos (seção 47) |
| `ps2.rw_instancias(n, {x, y, z, yaw, ...})` | O mesmo modelo em muitos lugares (seção 55) |
| `ps2.salvar(texto [, versao])`, `ps2.carregar()`, `ps2.lugar_bom(x, z)`, `ps2.opcoes()` | O jogo salvo no cartão com a versão do jogo, a posição fora das paredes e as opções do menu (seção 49) |
| `ps2.marca(n [, valor])`, `ps2.marcas_salvar()`, `ps2.marcas_zerar()` | As 32.768 marcas do mundo (seção 50) |
| `ps2.ir_para(sala [, x, y, z, yaw])`, `ps2.porta(...)`, `ps2.porta_modelo(obj [, lado, sentido])`, `ps2.sala_atual()`, `ps2.sala_vizinha({objetos} [, sala])` | As salas e as portas (seção 51); a folha que gira (seção 60f); `ps2.sala_vizinha` (HE2) pede os objetos da próxima sala para a leitura em segundo plano, na ordem da tabela (geometria e colisão primeiro), chamado no fim do `entrar_sala`; com a `sala`, a troca para ela sai sem o fade quando tudo já foi lido; devolve quantos entraram na fila (0 fora do modo sala do disco) |
| `ps2.camera_fixa(...)`, `ps2.camera_trilho(...)`, `ps2.camera_limpar()` | As câmeras por zona (seção 52) |
| `ps2.camera_suave(amortecimento, adiante)`, `ps2.camera_parede(ligar)`, `ps2.tremor(quanto)` | A câmera que segue: o amortecimento e o olhar adiante, o braço que encosta na parede, o tremor por "trauma" (seção 60z) |
| `ps2.modo_foto(ligar)` | O modo foto da pausa (Triângulo; seção 60z1) |
| `ps2.entidade(...)`, `ps2.hitbox(...)`, `ps2.acertar(...)`, `ps2.dano(...)` | NPCs, inimigos e chefes (seção 53) |
| `ps2.dialogo(nome, texto [, velocidade [, {opções}]])`, `ps2.dialogo_aberto()`, `ps2.legenda(texto, segundos)`, `ps2.dialogo_retrato("atlas", quadro)` (sem argumentos tira) | Diálogos e legendas (seção 54); no texto (F42), `\c[vermelho]` troca a cor (padrao, vermelho, verde, azul, amarelo, ciano, cinza, laranja), `\p[30]` pausa 30 quadros, `\s[3]` muda a velocidade (1 a 4), `\b[X]` mostra o botão como `[X]`; o ponto e a vírgula seguram um pouco a máquina de escrever, e o X mostra a página inteira (no Lua a barra vai dobrada: `"\\p[30]"`); o retrato de quem fala fica em cima da caixa, à esquerda, nas falas seguintes |
| `ps2.spawn(tipo, x, y, z [, opções])`, `ps2.spawn_info(n)`, `ps2.spawns_limpar()` | Onde e quando os inimigos aparecem (seção 60o) |
| `ps2.objeto(nome, x, y, z [, giro, escala, colide, por_dentro])`, `ps2.objeto_mover`, `ps2.objeto_esconder`, `ps2.objetos_limpar()`, `ps2.modelos()` | Os objetos do projeto onde você quiser (seção 60p); `por_dentro = true` na casca vista por dentro (o túnel, a caverna), para a luz de dentro chegar às paredes dela |
| `ps2.parede(x0, y0, z0, x1, y1, z1)`, `ps2.paredes_limpar()` | Paredes invisíveis: caixas de colisão sem desenho (seção 60p) |
| `ps2.fps()`, `ps2.fps_mostrar(ligar)`, `ps2.girar_camera(giro)` | O FPS: os quadros do último segundo, o pior quadro e o último (em ms); pôr ou tirar o número do canto da tela; virar a câmera de seguir (seção 60y) |
| `ps2.dma_espera([zerar])` | A maior espera de DMA do quadro em microssegundos (P39), para o percurso medir a folga do prazo; `true` zera a conta |
| `ps2.medidor([ligar])` | O medidor por parte do quadro: liga ou desliga a linha na tela e devolve os ms do desenho, do skin, da IA, do Lua e do som (seção 60y) |
| `ps2.raio(x, y, z, dx, dy, dz [, max])` | O raio contra as caixas do mundo: a distância e a normal da face batida (`d, nx, ny, nz`), ou `nil`; para a mira, a linha de visão e o "tem chão na frente" (TJ5b) |
| `ps2.vagas_ataque(perto, longe)` | O diretor de combate: no máximo `perto` inimigos atacando de perto e `longe` à distância ao mesmo tempo; os outros rodeiam o jogador entre 2,5 e 4 m; `0, 0` desliga (E3) |
| `ps2.linha(x1, y1, z1, x2, y2, z2 [, r, g, b])`, `ps2.caixa_linhas(...)`, `ps2.depurar_caixas(ligar)` | O desenho de depuração: uma linha ou uma caixa em arame por um quadro (chame no `quadro()`), por cima do 3D; `depurar_caixas(true)` mostra as caixas de colisão do mundo (TJ5c) |
| `ps2.multidao(ator, n [, {x, z, ...}])`, `ps2.multidao_info()`, `ps2.multidao_promover([m])`, `ps2.multidao_limpar()` | A multidão (U2): até 1.024 NPCs leves do ator andando num laço de pontos (com as faixas do `ps2.ia_faixas`); só os 32 mais perto do jogador (até 30 m) aparecem, com o modelo do ator uma vez só na memória. `multidao_info` devolve os vivos e os desenhados; `multidao_promover` tira o mais perto (até 3 m) e o cria como NPC de verdade (para conversar); `multidao_limpar` apaga todos (a troca de sala não apaga). A conta da memória e do DMA por tipo de NPC (e a multidão medida no último percurso, com `PERCURSO.multidao` no `jogo.lua`): `ps1cli ps2 npcs <projeto>` |
| `ps2.ia_faixas(ligar)` | A IA dos inimigos longe roda menos: todo quadro até 15 m, a cada 4 até 40 m, a cada 16 até 100 m e a cada 64 além (a mesma velocidade); para cenas com muitos inimigos; devolve quantas vezes a IA rodou (U1) |
| `ps2.mallocs()` | As chamadas ao alocador no laço desde o começo (o percurso do gate exige 0; F2) |
| `ps2.degrau([d])` | A altura do degrau que o jogador sobe andando, sem pular, em metros (0 a 0,5; 0 = desligado, o começo; sem número, só lê). Uma escada de degraus de 0,3 m sobe com `ps2.degrau(0.35)`; o degrau é recusado quando o corpo não cabe em cima (um teto baixo) (R3, 10/11) |
| `ps2.velocidade([v])`, `ps2.mirar(ligar [, giro])` | A velocidade do jogador em m/s (0 a 6; 3 = andar, o começo; acima de 3 a mistura leva ao clipe "correr"; sem número, só lê) e a mira que trava o corpo (ligada, o corpo fica virado para onde a câmera olha, ou para o giro dado; andar de lado mistura os clipes "lado esquerdo"/"lado direito") (seção 60z) |
| `ps2.clipe(nome [, repetir [, mascara]])`, `ps2.clipe_parar()`, `ps2.clipe_tocando()` | Um clipe do jogador pelo nome (o "apontar", o "fechar_mao"...) por cima do estado (parado, andar, pulo) até acabar; com `repetir = true`, até `ps2.clipe_parar()`. Devolve false se o jogador não tem o clipe (DT-313). P28: `mascara = "tronco"` toca o clipe só no tronco, nos braços e na cabeça, e as pernas seguem a mistura do estado (andar mirando); `"pernas"`, o contrário; `"todo"` é o padrão (precisa das 2 pernas que o Studio reconhece). Um clipe sem laço cuja raiz anda mais de 10 cm (rolar, um passo, um salto da captura) move o jogador pelo caminho dele (o root motion, com a colisão; o pé apoiado não desliza) |
| `ps2.entidades_longe([metros])` | P28: além dessa distância do jogador (no chão), a entidade não é processada (a IA, o relógio do clipe e o desenho param) até voltar a 2 m para dentro. O padrão é 48 m (o dobro dos 24 m do PS1); 0 desliga. Sem argumento, devolve o limite |
| `ps2.robo_botoes("cima", ...)`, `ps2.robo_conferir(x0, z0)`, `ps2.robo_entidades()`, `ps2.robo_portas()`, `ps2.robo_porta(n)` | O robô de QA (seção 60y): apertar os botões neste quadro como o controle; os bits do jogador contra as caixas desde (x0, z0) (1 atravessou, 2 dentro, 4 caiu); as entidades vivas e quantas estão num lugar ruim; as portas da sala e a caixa, o destino e a marca de cada uma |
| `ps2.luz_assada(x, y, z, r, g, b, alcance [, sombra])`, `ps2.luz_assada_ambiente(r, g, b)`, `ps2.luzes_assadas_limpar()` | A luz pré-calculada das lâmpadas (seção 60q) |
| `ps2.luz_viva(n, x, y, z, r, g, b, alcance [, piscadas, fundo])`, `ps2.lanterna_viva(ligar [, alcance, r, g, b])`, `ps2.luzes_vivas_limpar()`, `ps2.luzes_vivas()` | A luz viva (RV19): a luz `n` (1 ou 2) do setor calculada a cada mudança só nos objetos que ela alcança (`piscadas` por segundo, `fundo` de 0 a 1 = a parte que não pisca; só o `n` apaga); a lanterna do jogador clareando os vértices no cone de 12 a 28 graus; a pintura tem um teto de 3 000 vértices por passo e segue no passo seguinte, em rodízio; `ps2.luzes_vivas()` devolve as acesas, os pedaços e os vértices alcançados, os vértices pintados neste passo e o tempo da pintura em microssegundos. Sem sombra; o cenário parado continua na luz assada |
| `ps2.entidade_ator(n, nome)`, `ps2.hitbox_osso(n, nome, osso, dx, dy, dz, raio [, mult])`, `ps2.atores()` | Inimigos e NPCs animados (seção 60s) |
| `ps2.entidade_filme(n, nome)`, `ps2.entidade_filme_tocando(n)` | Toca na entidade n o filme da aba 🎬 Filme 3D (o ator precisa de `"filmes": true` no `atores.json`, que põe os clipes `f3d_nome` no esqueleto dele); volta ao clipe do estado no fim (DT-330) |
| `"ossos4": true` no `atores.json` | O ator com até 4 ossos por vértice (I2): vai pela entrada Skin4Luz da VU1, com a luz (os outros atores vão sem luz); para roupa e rosto que precisam de mais de 2 ossos. Custa 1 qword a mais por vértice e ~14 FMAC na VU1 |
| `"sons": [{ "clipe": "atacar", "quadro": 9, "som": "sons/golpe", "tom": -100 }]` no `atores.json` | F7: os sons nos quadros dos clipes do ator (o quadro a 30 por segundo, o som da tabela do jogo, o tom extra de -200 a 200 centésimos de semitom), até 4 por clipe e 32 no jogo; tocam no lugar do ator quando a animação passa pelo quadro (com a volta do laço). No PS1, o mesmo vai no perfil do personagem do Studio ("sons do clipe": `clipe quadro SOM [tom]`) |
| `ps2.paleta([k])`, `ps2.entidade_paleta(n, k)` | As variações de cor por faixa do editor de personagem: a do jogador e a de cada ator (seção 62) |

**Gerar o script com IA (Qwen2.5-Coder-14B, no seu PC):** na janela de PS2 do Studio, aba **📜 Lógica (Lua)**, descreva o que o script deve fazer (por exemplo: "conte os pulos e mostre na linha 3; com o quadrado, zere") e use **🤖 Gerar o script**. O que acontece:

1. O modelo **Qwen2.5-Coder-14B-Instruct** (Apache-2.0, ~9 GB, baixado por `tools/ia/baixar_modelos.sh`, com o SHA-256 conferido) roda no llama.cpp do projeto, na placa de vídeo. Ele recebe a API acima e as regras do PS2: sem `io`/`os`, 1 MB de memória, 1/60 s por quadro.
2. O script é conferido no **Lua 5.4.6 de 32 bits do PC** (o mesmo do jogo; `sh tools/ps2_setup/lua_pc.sh`) pelo `tools/ps2_lua/validar.lua`. Ele imita a API do jogo com as mesmas checagens e roda `iniciar()` e 300 quadros com botões simulados, conferindo a memória e o peso de cada quadro.
3. Se der erro, o erro volta ao modelo para ele corrigir (até 3 tentativas).
4. O resultado vai para o editor. Confira, **Salve** e jogue: o jogo confere de novo (`LUAJOGO OK`).

O botão **✔ Conferir no Lua do PC** faz a mesma conferência num script escrito à mão. A geração leva cerca de 20 a 40 s por tentativa na RX 9060 XT.

Prova: `Ps2ScriptIaTests` (o erro volta ao modelo e a correção passa; com o modelo na máquina, o script gerado roda no Play! com `LUAJOGO OK`).

O projeto de exemplo tem um script que mostra a posição do jogador e volta ao começo com o triângulo. Por segurança, o Lua do jogo não tem `io` nem `os`. Um erro no script aparece no registro (`LUAJOGO FAIL ...`) e o script para; o jogo continua. Prova: `LUATEST OK` (o Lua da engine) e `LUAJOGO OK` (o seu script rodou 60 quadros sem erro).

## 10. Vídeo de abertura (intro)

Ponha o vídeo em `assets/video/intro.mp4` (ou `.mkv`, `.mov`, `.avi`, `.webm`, `.mpg`). O build converte com o FFmpeg do projeto (`tools/ffmpeg`) e o jogo toca a intro na partida; **Start ou X pulam**.

Dois formatos, escolhidos no `ps2projeto.json` com `"video"`:

| `"video"` | Como toca | Tamanho máximo |
|---|---|---|
| `"mpeg"` (o padrão) | MPEG-2 decodificado no **IPU**, o decodificador de vídeo do PS2: o EE fica livre | 640x448 |
| `"theora"` | Theora decodificado no **EE** (cerca de 27 ms por quadro de 320x240: dá 30 quadros por segundo) | 320x240 |

- Os dois tocam nos três desenhos (no `"ps2gl"` o quadro do MPEG vira uma textura; o de 640 vai pela metade).
- **O som do vídeo toca**: em Vorbis, decodificado no EE (cerca de 10% do EE por segundo de som). O build converte o som para 24000 Hz em estéreo: no Theora ele vai dentro do `.ogv`; no MPEG, num `.ogg` à parte. Um vídeo sem som fica mudo.
- Um `intro.ogv` (Theora, com ou sem som) ou um `intro.m2v` (MPEG elementar) prontos vão como estão; o som de um `.m2v` pronto é um `intro.ogg` (Vorbis) ao lado dele.
- No build do disco, a intro vai para `VIDEO/INTRO.M2V` (com o som em `VIDEO/INTRO.OGG`) ou `VIDEO/INTRO.OGV`; no build normal, dentro do ELF (até 16 MB com o som).

Prova: `VIDEOTEST OK` (Theora), `VIDEOSOM OK` (o Vorbis do clipe de teste: 440 Hz), `MPEGTEST OK` e `MPEGGRANDE OK` (640x448), com clipes de teste de cores conhecidas, e `INTRO OK n quadros mostrados (...), com som (n amostras)`.

**Abertura em fases** (10/11, o M12 do porte do PS1). Antes da intro, até 6 telas, cada uma com:
- a cor de fundo;
- uma imagem de `assets/telas` no meio, se quiser (no tamanho dela; maior que a tela, encolhe);
- o tempo de aparecer, de ficar e de sumir, em quadros (60 por segundo);
- a curva do aparecer e do sumir: `"suave"` (começa e termina devagar) ou `"linear"`.

Start ou X pulam o resto da abertura; com `"aberturaSemPular": true`, não pulam.

```json
"abertura": [
  { "cor": [0, 0, 0], "imagem": "estudio", "aparecer": 30, "ficar": 120, "sumir": 30, "curva": "suave" },
  { "cor": [20, 20, 30], "aparecer": 20, "ficar": 60, "sumir": 20, "curva": "linear" }
]
```

A imagem é o nome do arquivo em `assets/telas` sem a extensão (`estudio.png`). O IPU a decodifica uma vez só, para a
VRAM, e o fade sai da cor dos vértices, sem gastar o EE. Uma fase errada (uma imagem que não existe, uma curva que não
existe, os tempos fora da faixa) para o build com o motivo. No desenho `"ps2gl"`, a abertura em fases não toca (o
registro diz `ABERTURATEST SKIP`). O som de cada fase ainda não existe; use a intro para o som.

Prova: `ABERTURATEST OK 2 de 2 fases` na rodada do disco do gate. A conta da curva é conferida, e o meio da tela é lido
de volta duas vezes em cada fase: no meio do ficar (a cor do fundo ou a do meio da imagem) e no meio do aparecer (a
mesma cor com o brilho da curva naquele quadro).

## 11. Música (MIDI com instrumentos de SoundFont)

Ponha em `assets/musica/` um arquivo **MIDI** (`.mid`) e, se quiser, um **SoundFont** (`.sf2`). Sem `.sf2` no projeto, a engine usa o **FluidR3_GM** (General MIDI, licença MIT), baixado uma vez por `python tools/ps2_setup/soundfont.py` (148 MB, do pacote oficial do Debian, conferido pelo SHA-256; fica em `tools/soundfonts/`, fora do git). O build lê os dois, separa só as zonas que cobrem as notas e as velocidades que a música toca e gera `src/musica_ia.c`. O jogo toca a música em laço desde a partida.

- O sequenciador e o mixer são da engine (`src/musica.c`), até 24 vozes, com o que o SoundFont 2 tem:
  - o tom de cada nota (nota-raiz, afinação e escala), o laço e o "laço até soltar";
  - os envelopes de volume e de modulação;
  - os dois LFOs (o de modulação e o de vibrato) no tom, no filtro e no volume;
  - o **filtro passa-baixa** ressonante;
  - os **moduladores** (os padrão e os do arquivo): velocidade, volume (CC7), expressão (CC11), pan (CC10), modulação (CC1), sustain (CC64), pressão do canal e o pitch bend com a faixa do RPN 0;
  - a classe exclusiva (o chimbal fechado corta o aberto) e o **reverb** (CC91) e o **chorus** (CC93).
- O canal 10 é a bateria (o banco 128 do SoundFont).
- O som sai a 24000 Hz em estéreo para o SPU2. Custo medido: 16 vozes com o filtro e o reverb gastam cerca de 10 a 12% do EE.
- Até 6 MB de amostras (o resto fica mudo, e o build avisa).
- O **FluidSynth** (da pasta de ferramentas) não roda no PS2: ele precisa do glib, que não existe para o PS2, e sintetiza em `double`, que o EE só faz por software. Por isso a engine tem o seu próprio sintetizador, com a mesma ideia.
- Se usar outro SoundFont, confira a licença dele. O FluidR3 pede o aviso de copyright nos créditos (`tools/soundfonts/COPYRIGHT_FluidR3.txt`).

Prova: `MUSICATEST OK` (7 provas com senos de teste: o tom, o filtro, o vibrato, o pitch bend, a velocidade, o reverb e a classe exclusiva) e `MUSICA OK n eventos...` com a música do projeto.

## 12. Teclado e mouse USB

O jogo carrega a pilha USB do ps2sdk (`usbd`, `ps2kbd`, `ps2mouse`, dentro do ELF). O teclado aperta os mesmos botões do controle:

| Tecla | Botão |
|---|---|
| W A S D ou as setas | direcional |
| Espaço | X (pula) |
| Q / E | L1 / R1 (giram a câmera) |
| Z / C | L2 / R2 |
| Enter / Esc | Start / Select |

O mouse gira a câmera (o movimento para os lados), e os botões dele são R1 e L1. No Lua: `ps2.tecla(codigo_hid)` e `ps2.mouse()`. Prova: `USBTEST OK`. O Play! não emula USB (o teste só prova que a pilha subiu); no PCSX2 da engine, um teclado e um mouse ficam ligados e o teste exige os dois.

## 13. O cartão de memória no PC

O `ps1cli ps2 cartao` lê e grava as imagens de cartão de memória do PS2 (os `.ps2` do PCSX2), com um leitor próprio reescrito do mymc (domínio público):

```bash
ps1cli ps2 cartao pcsx2 listar /PS2ENGINE
```

| Ação | O que faz |
|---|---|
| `formatar` | Cria um cartão novo de 8 MB (`--forcar` para apagar um que já existe) |
| `listar [pasta]` | Mostra os arquivos e o espaço livre |
| `ler <caminho> <saida>` / `gravar <caminho> <arquivo>` | Copia um arquivo do cartão ou para ele |
| `salvar <nome> <dados>` / `carregar <nome> <saida>` | Um save no formato da engine (o mesmo do `Cartao_Salvar`, com a soma conferida), na pasta `/PS2ENGINE` |
| `pasta <caminho>` / `apagar <caminho>` | Cria uma pasta ou apaga |
| `exportar <pasta> <saida.psu>` / `importar <save.psu>` | Saves no formato `.psu` |

`pcsx2` no lugar da imagem é o cartão 1 do PCSX2 da engine. Prova: no gate, o Studio grava um save que o jogo lê pela BIOS de verdade (`CARTAOPC OK`) e lê o save que o jogo deixou (`PROVA.SAV`).

## 14. Testar no PCSX2

```bash
ps1cli ps2 run projects_ps2/MeuJogoPS2 --emulador pcsx2
```

O PCSX2 é o segundo emulador, opcional, e mais fiel ao console que o Play!. Ele **precisa da BIOS de um PS2 de verdade** na pasta de BIOS dele (`Documentos/PCSX2/bios`), tirada do seu próprio console (a engine nunca baixa BIOS). A engine usa uma pasta de dados própria (`tools/ps2/pcsx2_dados`) e não mexe na configuração do seu PCSX2:
- a BIOS americana (scph39001) é a escolhida, se houver (a variável `PS1ENGINE_PCSX2_BIOS` escolhe outra);
- o registro do jogo vem do console do PCSX2, e a tela do TELATEST fica na pasta `build/`;
- o cartão 1 é formatado pela engine quando ainda não está;
- um teclado e um mouse USB ficam ligados.

O gate roda uma rodada no PCSX2 sempre que ele e a BIOS estão presentes. O PCSX2 já achou três erros reais que o Play! escondia (ver o `PROGRESS.md`).

## 15. Jogar num PS2 de verdade (pela rede, com o ps2link)

1. Compile o ps2link (uma vez): `sh tools/ps2_setup/ps2link.sh` (baixa a fonte oficial do ps2dev, licença AFL-2.0).
2. Leve o ps2link ao console:
   - para um pendrive ou para copiar com o uLaunchELF: `ps1cli ps2 console preparar <pasta> --ip 192.168.0.50` (troque pelo IP que o PS2 vai usar na sua rede);
   - ou direto numa imagem de cartão de memória (para quem usa um cartão virtual, como MemCard PRO ou SD2PSX): `ps1cli ps2 console cartao <cartao.ps2> --ip 192.168.0.50` (fica em `/PS2LINK`).
3. No PS2 (com FreeMcBoot ou outro jeito de abrir programas), abra o `PS2LINK.ELF`. O PS2 precisa do adaptador de rede (o modelo fat com o adaptador, ou o slim, que já tem) ligado no mesmo roteador do PC.
4. No PC: `ps1cli ps2 console enviar 192.168.0.50 projects_ps2/MeuJogoPS2`. O jogo é compilado, enviado e roda no console; os autotestes voltam para o PC (o `host:` do jogo é a pasta `build/`).
5. Para mandar outra versão: `ps1cli ps2 console reiniciar 192.168.0.50` e envie de novo.

**O passo a passo completo**, com o que você precisa, o que conferir e o que me mandar de volta, está em [TESTE_NO_CONSOLE.md](TESTE_NO_CONSOLE.md). Para achar erros com o GDB: `sh tools/ps2_setup/ps2gdb.sh` e `ps1cli ps2 console depurar <IP>` (o ps2gdb tem licença só não comercial: só para depurar, nunca no jogo distribuído; o `ps1cli ps2 iso` recusa).

**Isso ainda não foi testado num console aqui** (não há um PS2 ligado a este PC). O que já foi provado: o ps2link compila com o ps2dev da engine, os comandos montam a pasta e o cartão certos, e o envio dá um erro claro quando não há console na rede. Ao testar, guarde o registro: ele diz em que passo parou.

**Para testar o vídeo num console:** com o passo 4 funcionando, ponha uma intro em `assets/video/` e envie de novo. A linha `INTRO OK ... (MPEG no IPU)` e a imagem na TV dizem se o IPU do console deu o mesmo resultado dos emuladores. Se o vídeo travar, mande o registro e diga o modelo do PS2 (SCPH-...).

## 16. Texturas `.txd` de PS2

O importador de RenderWare (`ps1cli ps2 importar`) também lê o **`.txd` de PS2**. As texturas de 8 e de 4 bits desse formato vêm "pré-arrumadas" para a memória do GS; o leitor desfaz a arrumação com o mapa da memória do GS **medido no próprio GS** (uma sonda roda no PCSX2 e no Play!, e os dois deram o mesmo mapa; ver `tools/ps2_gs`). As texturas de 32 bits e as paletas de 16 e 256 cores (na ordem CSM1 do GS) também são lidas. Prova: `RwTxdTests` (os `.txd` de PS2 das pastas de documentação abrem com a imagem certa).

## 17. Provar que está tudo certo

```bash
python tools/verify/verify.py ps2
```

O gate copia `engines/ps2` limpo do git, compila e roda o jogo várias vezes:

1. **o modelo puro** no Play!: os autotestes da base, e os do que o projeto não tem dão SKIP;
2. **o modelo com objetos** (duas pirâmides de teste, uma com textura xadrez de 8 bits, um som de 1 s, um script Lua e uma intro em MPEG): `MODELTEST OK 2`, `TEXTEST OK 1`, `SOMTEST OK`, `LUAJOGO OK`, `INTRO OK 24 quadros (MPEG no IPU)`;
3. **a mesma cena com `DESENHO=ee`**: a tela tem de sair igual à da VU1;
4. **a mesma cena com `DESENHO=ps2gl`** (com a intro em Theora): os mesmos autotestes e a tela parecida;
5. **o disco**: um objeto da Produção IA, uma fala, um script, a intro e a música de teste montados como um projeto de verdade; o `ps1cli ps2 iso` grava a ISO (o gate a abre com um leitor próprio e confere), o Play! dá boot por ela e o jogo tem de dar `DISCOTEST OK`, `PACOTETEST OK`, `INTRO OK 30 quadros (Theora)` e `MUSICA OK`;
6. **o PCSX2** (se ele e a BIOS do console estiverem na máquina): a cena com objetos, com o cartão formatado pela engine e um save gravado pelo Studio, que o jogo tem de ler (`CARTAOPC OK`), e o teclado e o mouse USB ligados.

Em todas, o gate exige os autotestes sem nenhum FAIL (entre eles `RECORTETEST`, `JOGADORTEST`, `ANIMTEST`, `LUATEST`, `MUSICATEST`, `USBTEST`, `VIDEOTEST`, `MPEGTEST`, `VU1TEST`, `TEXTOTEST`, `TELATEST`) e abre as telas lidas da VRAM:
- 640x448, sem ser uma cor só;
- as pirâmides mudam pelo menos 200 pixels e as cores exatas da textura (magenta e ciano) aparecem;
- a VU1 e o EE dão a mesma tela (no máximo 0,5% dos pixels diferentes); o ps2gl, no máximo 5%.

A tela e o registro de cada rodada ficam em `tools/verify/saida/ps2_*`. Sem as ferramentas o gate dá SKIP, e **SKIP não é aprovação**.

## 18. Problemas comuns

| Mensagem | O que fazer |
|---|---|
| `[PS2 INCOMPLETO]` | Rode `sh tools/ps2_setup/instalar.sh` |
| `make all falhou ... error` | Erro de C no seu código. O `-Werror` transforma aviso em erro, de propósito |
| `O caminho tem espaço e o Windows não deu um nome curto` | O make não aceita espaços. Mova o projeto para uma pasta sem espaços ou ligue os nomes curtos (8.3) no disco |
| `não chegou em 'PS2ENGINE:FRAME 300'` | O jogo travou ou demorou. Veja a última linha do log e aumente `--seconds` |
| `PACOTETEST FAIL ...` | O pacote do disco não abriu ou veio errado (a mensagem diz se faltou, se a soma não bate ou se um bloco passa do fim). Gere a ISO de novo (`ps1cli ps2 iso`) |
| O jogo "trava" no Play! quando você clica em outra janela | O Play! pausa quando perde o foco. O `ps1cli` e o gate desligam isso (`ui.pausewhenfocuslost`) |
| `TELATEST FAIL ... 1 cores` | O Play! não está no Vulkan. Feche o Play! e rode de novo (o `ps1cli` acerta o `config.xml`) |
| `SOMTEST FAIL ... nao iniciou` | A mensagem diz o passo: o `libsd.irx` ou o `audsrv.irx` não carregou no IOP, ou o `audsrv` não respondeu |
| `JOGADORTEST FAIL` ou `JOGADOR q=... a referência dá ...` | As regras do `jogador.c` mudaram sem mudar a conta do gate (`tools/verify/ps2.py`), ou o contrário: as duas têm de seguir o `jogador.h` |
| `TEXTOTEST FAIL ... acendeu N pixels; o atlas tem M` | A fonte não saiu pixel a pixel: o texto foi esticado, cortado ou coberto. Confira se outra coisa desenha por cima na faixa de y = 64 |
| `DISCOTEST FAIL` | O jogo veio do disco, mas o arquivo de teste não foi lido inteiro ou veio diferente. Gere a ISO de novo (`ps1cli ps2 iso`) |
| `não é um nome ISO9660 nível 1` | Renomeie o arquivo da pasta `disco/` (até 8 letras, ponto, até 3; sem espaço nem acento) |
| `CARTAOTEST FAIL sem memory card` | No Play!, o memory card da entrada 1 (porta 0 no código) tem de estar ligado (é o padrão dele) |
| `ps2 importar`: `geometria é nativa de console` | O `.dff` foi montado para a VU do PS2 e não tem os vértices no formato aberto. Use a versão PC do modelo |
| `[OPCIONAL] emulador PCSX2 ... sem a BIOS` | Copie a BIOS tirada do seu console para `Documentos/PCSX2/bios` (seção 14) |
| `IOPPATCH SKIP` no Play! | Normal: o Play! tem BIOS própria e não precisa do remendo. No PCSX2 e no console tem de dar `IOPPATCH OK` |
| `LUAJOGO FAIL ...` | Erro no `scripts/jogo.lua`: a mensagem traz a linha |
| `INTRO FAIL ...` ou `O FFmpeg não converteu ...` | Veja se o `tools/ffmpeg` existe e se o vídeo abre num player; ou ponha um `intro.ogv`/`intro.m2v` pronto |
| `Música: ...` no build | O MIDI ou o SoundFont não foi lido (a mensagem diz o motivo) |
| `[PS2 CONSOLE FALHOU] ... está no ps2link e na mesma rede?` | Confira o IP, o cabo e se o PS2 está na tela do ps2link |
| `VU1TEST FAIL o pacote da VIF1 nao coube` | Objetos demais para o pacote de um quadro: diminua os objetos ou aumente o `VU1_PACOTE_QW` no `vu1.c` |

## 19. O projeto de PS2 no Studio

Ao abrir, o Studio mostra a **tela inicial**:
- **Continuar o último projeto**: o último aberto, seja de PS1 ou de PS2.
- **Abrir um projeto...**: escolha a pasta; a plataforma vem do próprio projeto (o `ps2projeto.json` marca o PS2).
- **Novo projeto**: primeiro a plataforma (os blocos **PlayStation 1** e **PlayStation 2**, cada um com a sua engine), depois 3D (o 2D fica apagado até a documentação dele) e o nome. O de PS2 vai para `projects_ps2/<nome>`.

A **janela do projeto de PS2** é separada da do PS1:

As abas seguem a ordem do trabalho, cada uma com as suas sub-abas. No topo ficam sempre o **💾 Salvar**, o **▶ Jogar** e o **❓ Manuais**:

| Aba | Sub-abas | O que faz |
|---|---|---|
| ⚙ Projeto | 🖥 Tela e desenho · 🧍 Jogador e comandos · 💿 Disco, menu e texto · 🔧 Ferramentas | As escolhas do jogo inteiro (o `ps2projeto.json`) |
| 🧱 Modelos 3D | 📦 Modelos · 📐 Criar e otimizar · 🤖 Criar com IA · 📱 Captura | **📦 Modelos**: a lista dos objetos, o modelo escolhido aberto na vista 3D (como o PS2 mostra: a textura do GS, o Y para cima) e as ações. **📥 Importar** (ou arrastar para a janela) aceita `.obj`, `.fbx`, `.gltf`, `.glb`, `.ply` e `.dff`, com as texturas ao lado. Um modelo **com esqueleto** faz o Studio perguntar se ele é o jogador, um ator (inimigo ou NPC animado, em `assets/atores` e no `atores.json`) ou um objeto parado. Nada troca o jogador sem você escolher |
| 🗺 Mundo | 🏠 Cena · 🏔 Terreno · 👾 Spawns · 🎬 Cinemáticas · 🌫 Sprites 2D | Onde as coisas ficam nas salas |
| 🔊 Som | 🎵 Música · 💥 Efeitos e ambiente | O compositor e a música pela IA; os efeitos do sintetizador e da IA e os laços de ambiente |
| 📜 Lógica (Lua) | — | O `scripts/jogo.lua`, com a geração pela IA |
| ▶ Testar e lançar | ▶ Jogar · 💿 Disco, capa e saves · 📡 Console · 📄 Manuais | Compilar e jogar no Play! ou no PCSX2, a fita, a ISO, a capa e os saves, e o PS2 de verdade (ver [TESTE_NO_CONSOLE.md](TESTE_NO_CONSOLE.md)) |

Vídeo (`.mp4`, `.mkv`, `.ogv`, `.m2v`...: vira a intro), `.ogg` (o som de uma intro `.m2v`) e `.mid`/`.sf2` (música) também entram pelo 📥 Importar ou arrastados para a janela.

Com `--project <pasta>` o Studio pula a tela inicial e abre direto a janela da plataforma do projeto.

## 20. O personagem com esqueleto

O personagem do jogador pode ser:
1. **um GLB com skin** em `assets/personagem/` (importe pela aba 🧱 Modelos 3D e escolha "o jogador", ou copie o arquivo para a pasta). O leitor é próprio (glTF 2.0) e lê:
   - os ossos (a hierarquia, a skin e as matrizes de ligação);
   - os pesos de cada vértice;
   - a cor e a textura do material;
   - as animações, com interpolação linear, degrau ou cúbica.
2. **um personagem pronto do Studio** (`"personagem": "Soldado"` no `ps2projeto.json`, ou a escolha na aba Projeto);
3. **o boneco da engine**, se não houver nenhum dos dois.

Como fica no jogo:
- a pose parada vai para **1,70 m**, com os pés no chão e o meio em X = Z = 0;
- o personagem olha para **+Z** (a frente do glTF);
- o jogo usa os clipes **parado**, **andar** e **pular** pelo nome: em português ou em inglês (idle, walk, jump);
- o andar acompanha os passos do jogador (um ciclo a cada 1,1 m) e o pulo começa quando ele sai do chão;
- cada vértice soma **até 2 ossos** (as diretrizes de hardware do projeto); o resto dos pesos é jogado fora e os 2 maiores são ajustados.

Limites: até 4500 triângulos e 128 ossos, uma textura (até 256x256, 255 cores).

**O skin pela VU1:** com até **30 ossos**, a conta de cada vértice (2 ossos com os pesos) é feita pela VU1, e o
processador principal (EE) só calcula as matrizes dos ossos. Isso vale quando o personagem cabe inteiro na tela; perto
da borda, o EE faz o skin e o recorte, como antes. Não há nada para ligar: é automático no desenho `"vu1"`.

Prova: `PERSIA OK` (um vértice do clipe "andar" igual à conta do Studio, a altura de 1,70 m e o clipe que cada estado escolhe),
`SKINVU OK` (um triângulo com 2 ossos de teste passa pela VU1 e a saída, lida da memória dela, é igual à conta do EE) e,
no disco do gate, `VU1TEST OK ...; o personagem com o skin pela VU1`.

## 21. Texturas de 4 bits

Uma textura de **4 bits** (PSMT4, 16 cores) ocupa **metade da memória de vídeo** de uma de 8 bits. A escolha fica na aba
Projeto (**Texturas dos objetos**) ou no `ps2projeto.json`:

| `"texturas"` | O que faz |
|---|---|
| `"auto"` (o padrão) | 4 bits quando a imagem **já tem até 16 cores** (nada muda na tela); senão, 8 bits |
| `"4bits"` | Todas em 16 cores, com o **pontilhado ordenado (Bayer 4x4)**, que troca as faixas de cor por um padrão fino |
| `"8bits"` | Todas em 256 cores |

As cores ficam com o alfa **0x80** (o 1,0 do GS). O personagem com esqueleto continua em 8 bits.

Prova: `TEX4TEST OK` (uma textura de 4 bits é desenhada no canto da tela e lida de volta: todos os 256 pixels com a cor
certa) e o `TEXTEST OK ..., n de 4 bits e m de 8`.

**As texturas por regra (GP5, 16/11/2026):** `python tools/texturas_ps2.py <material> --saida <pasta> --lado 128
--bits 4 --semente 3` faz o chão e as paredes que repetem (terra, cascalho, asfalto, musgo, madeira, ferrugem, concreto,
grama; `--lista`), com a paleta de 16 cores (o PSMT4 desta seção) ou de 256, sem pontilhado, nas cores do jogo
(`--cores "#rrggbb,..."`, do escuro para o claro). Sai a textura, a folha 2 x 2 para ver a emenda e a receita; a
emenda é conferida sozinha (a regra 11). É uma fonte a mais ao lado das IAs: a textura só vai para o disco depois de
aprovada (as regras 6 e 11). Vira TIM2 por `ps1cli ps2 tm2 de-png`. Prova: os testes `test_texturas_ps2.py`.

## 22. Terreno (mapa de altura)

Ponha um **mapa de altura** em `assets/terreno/altura.png`: uma imagem em tons de cinza, **branco = alto**, de
qualquer tamanho. No jogo ele vira uma **grade** no lugar do chão de xadrez:

- `terrenoTamanho` (o padrão é 64): o lado da grade em metros;
- `terrenoAltura` (o padrão é 8): a altura do branco, em metros (o preto fica em 0);
- `terrenoLado` (o padrão é 65): vértices por lado, de 2 a 65 (65 = 64 x 64 células, 8192 triângulos).

Uma imagem `assets/terreno/cor.png` ao lado pinta o terreno; sem ela, a cor vem da altura (grama, terra e pedra). A luz
vem pronta nas cores, como no PS1.

O jogador anda em cima do relevo, e o cubo e os objetos ficam apoiados nele. A grade é dividida em **setores de 8 x 8
células**:
- o setor inteiro na tela vai para a VU1;
- o setor fora da tela não é desenhado;
- o resto vai para o recorte do EE.

**O relevo de uma foto (IA):** em 🗺 Mundo → 🏔 Terreno, **🤖 Relevo de uma foto (IA)...** escolhe uma foto ou um desenho, e o
**Depth-Anything V2 Small** (Apache-2.0, ~99 MB, no processador, ~1 s) grava o `altura.png`. Numa foto de cima, o que
está perto da câmera fica alto; **Inverter** troca. O modelo é baixado por `sh tools/ia/baixar_modelos.sh` (com o
SHA-256 conferido). As versões Base e Large do Depth-Anything V2 têm licença não comercial: só a Small é usada.
**🏔 Mapa de altura...** usa uma imagem sua, sem IA.

**O terreno por regra (GP1, 16/11/2026):** na mesma aba, **🎲 Gerar o terreno por regra** monta o `altura.png` sem
desenhar nem foto, pelos controles do lugar: os **morros** (o tamanho em % da altura e a largura de cada um em metros),
o **vale** no meio, o **barranco** subindo na faixa da borda do mapa, a **estrada** (os pontos `x,z; x,z` em metros;
ela sobe e desce devagar com o terreno, abaulada no meio, com as valetas dos lados) e os **lugares planos**
(`x,z,raio,altura`: a frente das portas, o pátio) e a **inclinação máxima** entre os pontos da grade. A mesma
**semente** dá o mesmo terreno; **🔀 Semente nova** sorteia outro. A imagem que estava fica guardada como
`altura_anterior_<data>.png` e a receita vai para `assets/terreno/gerador.json`. Depois de gerar, a tela mostra a
imagem e o que foi medido na grade do jogo (o desnível e a inclinação máxima). Pelo terminal:
`ps1cli ps2 terreno-gerar [projeto] --semente 7 --morros 0.35 --barranco 0.45 --estrada "-30,-6;0,-2;30,4" --planos "0,0,3,1.6"`.
A inclinação pedida desconta o arredondamento da imagem (256 níveis de cinza): o pedido de 24° saiu 23,7° na grade.
A engine não muda: é o mesmo `altura.png`. Prova (16/11): os testes `Ps2TerrenoGeradorTests` e uma cópia do
MeuJogoPS2 com o terreno gerado no Play! (`TERRENO OK` com 1,60 m no centro, o plano pedido; `TERRENOJOGO OK`; 189
autotestes, 0 falhas).

**A cor do chão por regra (GP6, 20/11/2026):** com **Pintar o chão também** ligado (ou `--cor` no terminal), o gerador
grava a `cor.png` junto com o relevo. Cada ponto pega a cor do que ele é: a pista da estrada, a valeta, a areia da praia,
o fundo debaixo d'água. No resto, a inclinação decide: até 35% da inclinação máxima é grama, a encosta média é terra, a
forte é pedra. Uma variação pequena pela semente tira o chapado. As cores ficam na receita (`gerador.json`, em `cores`:
`grama`, `terra`, `pedra`, `estrada`, `valeta`, `areia`, `fundo` em `#RRGGBB` e a `variacao`). As padrão são só o ponto
de partida: cada jogo põe as cores da filosofia dele (regra 10). A `cor.png` anterior fica guardada como
`cor_anterior_<data>.png`; sem as cores na receita (`--sem-cor`), a `cor.png` não é tocada. A engine não muda: ela já
pintava o terreno pela `cor.png`. Prova: o teste `ACorDoChaoSaiJuntoComORelevo`.

**A estrada desenhada com o clique (GP10, 20/11/2026):** na vista de cima do terreno (a prévia), o clique põe o próximo
ponto da estrada (de meio em meio metro; a linha de cima da imagem é o lado −Z) e o Shift+clique põe um lugar plano de
2,5 m na altura do chão ali. A linha laranja mostra a estrada e os círculos azuis, os planos; **↶ Tirar o último ponto**
e **🧹 Apagar a estrada** corrigem. O texto continua valendo (é ele que vai para a receita).

**As texturas por regra (GP8, 20/11/2026):** no mesmo lugar, **🧱 Texturas por regra** roda o `tools/texturas_ps2.py`
(GP5) pelo Studio: o material (terra, cascalho, asfalto, musgo, madeira, ferrugem, concreto, grama e, desde 20/11, a
**areia** da praia com as ondinhas), o lado (64, 128 ou 256), 16 ou 256 cores, a semente e as cores do jogo (do escuro
para o claro). A folha 2 x 2 aparece na tela para ver a emenda. A textura fica em `assets/texturas_regra` até ser
aprovada (as regras 6 e 11); só depois vai para o jogo.

Prova: `TERRENO OK` (a altura nos vértices e no meio das células igual à da tabela, os setores cobrindo todos os
triângulos) e `TERRENOJOGO OK` (o jogador em pé no terreno, e quantos setores foram pela VU1, pelo EE e ficaram fora da
tela). O gate e a ISO de teste do console levam um morro de teste.

## 23. Tela de 16 bits

No `ps2projeto.json`, `"tela": "16"` (ou **Tela** na aba Projeto) usa a tela e o zbuffer de **16 bits** com o
**pontilhado do GS** ligado. A memória de vídeo livre para texturas passa de ~1,9 MB para ~3,0 MB. As cores ficam com
32 tons por canal; o pontilhado esconde as faixas, como em muitos jogos de PS2. Não vale com o desenho `"ps2gl"` (ele
cuida da tela dele).

Prova: a rodada **"com objetos da IA, tela 16"** do gate: `INIT_GS_OK 640x448 16 bits com pontilhado`, `VRAMTEST OK ...
(tela e zbuffer de 16 bits)`, e o `TEXTOTEST` e o `TEX4TEST` lendo a tela de 16 bits.

## 24. O save no cartão: sem travar e com o ícone 3D da BIOS

- **Sem travar o jogo:** `Cartao_SalvarComecar(nome, dados, tamanho)` começa o save, e `Cartao_Passo()` (uma vez por quadro) anda um passo de cada vez. Ele devolve `CARTAO_OCUPADO` até acabar e depois os bytes gravados, ou um erro. O jogo continua a 60 quadros por segundo enquanto o cartão grava. `Cartao_Salvar` continua existindo para quem pode esperar.
- **O ícone no navegador do cartão:** na 1ª gravação de cada sessão, a pasta `PS2ENGINE` do cartão recebe:
  - o **`icon.sys`**: o nome do jogo em Shift-JIS de largura cheia, a 2ª linha "DADOS SALVOS", o fundo azul e 3 luzes;
  - o **`JOGO.ICN`**: o ícone 3D, que é o personagem do projeto em pé, na pose parada e com a textura dele, ou um cubo colorido se não houver personagem.
- O build gera os dois (`src/icone_ia.c`, pelo `Ps2Icone` do Studio). Também dá para gerar sozinho com `ps1cli ps2 icone [projeto]`.
- **Limite:** o ícone aceita até 600 triângulos. Um personagem maior vira o cubo, com um aviso.
- **O formato** do `.icn` foi lido do exportador de ícones da Sony da pasta 3 (só como referência; o código é nosso). O ícone fica em ponto fixo, com o Y para baixo e 20 unidades de altura.

Prova: `SAVEICONE OK`. O save de 2000 bytes anda junto com o jogo, e depois o jogo lê de volta os mesmos bytes, o `icon.sys` e o `JOGO.ICN`. No PCSX2 com a BIOS de um console, o leitor de cartão do Studio acha os dois arquivos. **Só a sua TV prova o desenho do ícone:** abra o navegador do cartão no PS2 e veja se o personagem aparece em pé.

## 25. Imagens pelo IPU (telas de carregamento e texturas grandes)

Ponha imagens em `assets/telas/` (.png, .jpg ou .bmp). No build, cada uma vira **um quadro MPEG-2**, convertido pelo FFmpeg do projeto, e fica umas 100 vezes menor que a imagem crua: uma tela de 640x448 tem ~10 KB, em vez de 1,1 MB. No jogo, o **IPU** (o decodificador de vídeo do PS2) a descomprime na hora de usar:
- **`carregando.png`** aparece na tela inteira enquanto o jogo monta o mundo;
- no código, `Imagem_Tela` desenha qualquer imagem da tabela na tela;
- `Imagem_Textura` manda a imagem para a VRAM como textura de 32 bits (lados potência de 2; a imagem fica do tamanho original se os lados já forem potência de 2 até 256);
- `Imagem_Rgba` devolve os pixels na RAM.

Uma imagem maior que 640x448 é reduzida para caber, com os lados múltiplos de 16.

Prova: `IMAGEMTEST OK`. A tela de teste (4 cores, 10 KB) é desenhada pelo IPU e lida de volta da VRAM com as 4 cores certas, e a textura de 128x128 é conferida na RAM e enviada para a VRAM. No disco do gate também aparece `TELACARREGANDO OK`.

## 26. Região do disco e versão (SYSTEM.CNF)

Na aba Projeto, **Região do disco e versão** (ou `"regiao"` e `"versao"` no `ps2projeto.json`) escolhe o que vai para o
`SYSTEM.CNF` do disco. A BIOS exige as três chaves, nessa ordem:
- `BOOT2`: o ELF do jogo;
- `VER`: a versão, por exemplo `1.00`;
- `VMODE`: `NTSC` (60 Hz: consoles de final 00, 01, 05, 06, 07, 09 e 10 a 12, como o SCPH-90001) ou `PAL` (50 Hz: finais 02, 03, 04 e 08).

A engine desenha em 640x448 nos dois (decisão de 2026-10-14: só 640x448 NTSC; a maioria dos PAL slim aceita 60 Hz).

Estas regras e as outras que a engine segue vêm do PS2 Developer Wiki, com o resumo de cada página em [PSDEVWIKI_NOTAS.md](PSDEVWIKI_NOTAS.md).

## 27. Luz (3 luzes e a ambiente, na VU1)

Os **objetos da Produção IA** e o **personagem** podem receber luz. A luz de fábrica é **neutra** (as cores e as texturas
ficam exatamente como eram); `ps2.luz_padrao()` no script liga as 3 luzes prontas: uma principal (branca, de cima e do
lado da câmera), uma de preenchimento (azulada, do lado) e uma de contorno (de trás), mais a **ambiente**, que deixa o
lado de costas visível. O chão, o cubo e o terreno ficam com as cores que já têm.

Como funciona, sem mistério:
- o processador principal (EE) junta as 3 luzes e a ambiente numa tabela de 4 colunas (harmônicos esféricos de 1ª
  ordem) uma vez por quadro, e ela vai para o fim da memória da VU1 (1016..1020, depois da paleta de 30 ossos);
- a VU1 ilumina cada vértice pela **normal** dele: 4 contas por vértice, feitas enquanto ela espera a divisão da
  perspectiva (quase de graça);
- as normais são calculadas pela engine quando o jogo carrega (as faces que formam menos de 60 graus ficam lisas; as
  quinas, vivas). Não há nada para gerar no Studio;
- o que vai pelo recorte (perto da borda da tela) e pelo ps2gl leva a mesma conta feita no EE.

No script Lua: `ps2.luz(i, dx, dy, dz, r, g, b)` (i de 1 a 3; a direção de onde a luz vem; a cor com 1,0 = normal; a
direção 0, 0, 0 desliga), `ps2.luz_ambiente(r, g, b)`, `ps2.luz_padrao()` e `ps2.luz_neutra()`. Exemplo de fim de tarde:
`ps2.luz(1, -1, 0.3, 0, 1.0, 0.6, 0.3)` e `ps2.luz_ambiente(0.3, 0.3, 0.4)`. No código C, o mesmo pelo `luz.h`
(`Luz_Direcional` com i de 0 a 2, `Luz_Ambiente`, `Luz_Padrao`, `Luz_Neutra`).

**O modo Half-Lambert (P12, opcional):** `ps2.luz_modo("half_lambert")` troca a conta das direcionais por
`cor * (0,5 * n.d + 0,5)²`, cada luz à parte, mais a ambiente: o lado de trás escurece mais e a forma fica mais marcada
que no SH (o padrão, `ps2.luz_modo("sh")`). Sem argumento, devolve o modo atual. Vale para os objetos e o personagem pela
VU1 e para a conta do EE; o cel-shading, o morph e o recorte da própria VU1 (`RECORTE=vu1`) seguem no SH (DT-479). No C:
`Luz_Modo(LUZ_HALF_LAMBERT)`.

**Uma luz que muda a cada quadro** (um facho que gira, uma lanterna, um relâmpago) pode ser chamada no `quadro(n)`. No
desenho pela VU1, a VU1 ilumina cada vértice, e as cores que o EE calcula só servem aos pedaços que ele mesmo recorta
naquele quadro. Esses pedaços refazem um quarto dos vértices por quadro, em fatias que andam, e o custo fica igual em todo
quadro, sem pico num objeto grande. Antes (2026-10-16), mudar a luz todo quadro
refazia as cores de todos os vértices no EE: no Farol, a ilha caía de 60 para 30 fps. O exemplo é o facho do farol
(`projects_ps2/OFarolDaIlhaCinza/scripts/jogo.lua`, a função `facho`): partículas ao longo da direção, a luz 2 girando e
um clarão no bloom quando o facho passa pelo jogador.

Prova: `LUZTEST OK` (um triângulo pela entrada com luz e um pela com skin e luz: as cores que a VU1 escreveu são iguais à
conta do EE, até 1 por canal).

## 28. Faixas de triângulos (triangle strips)

Na VU1, os objetos da Produção IA e o terreno vão como **faixas de triângulos**: cada vértice novo forma um triângulo
com os 2 anteriores, então uma grade manda ~1,2 vértice por triângulo em vez de 3 (menos dados no DMA, menos contas na
VU1 e menos vértices para o GS). A engine monta as faixas sozinha quando o jogo carrega e só usa a faixa quando ela
fica menor que a lista (um objeto de faces soltas, como a pirâmide de teste, continua em lista). Perto da borda da tela
(o recorte do EE) e no ps2gl, continua a lista. Não há nada para ligar.

Prova: `FAIXATEST OK` (a faixa tem exatamente os mesmos triângulos da lista; no disco do gate, o terreno vai em faixas)
e `FAIXAVU OK` (a mesma grade desenhada pela VU1 como faixa e como lista, lida da tela: os pixels iguais).

## 29. Partículas (faíscas, poeira, fumaça)

No script Lua, `ps2.particulas(x, y, z, quantas, r, g, b, velocidade, vida, tamanho)` solta uma explosão no lugar dado:
as partículas saem para todos os lados (mais para cima), caem com a gravidade e somem aos poucos. Os 3 últimos são
opcionais (padrão: 3 m/s, 1 segundo, 10 cm). Devolve quantas couberam: até **512 vivas** ao mesmo tempo.

Exemplo, faíscas laranja quando o jogador aperta o quadrado:

```lua
if ps2.botao("quadrado") then
  local x, y, z = ps2.jogador()
  ps2.particulas(x, y + 1, z, 40, 1.0, 0.6, 0.2, 4, 0.8, 0.08)
end
```

Como funciona: o processador principal (EE) faz a física; a VU1 transforma cada partícula e manda um **sprite** de 2
cantos para o GS, com a textura de um ponto suave (16x16) misturada pelo alfa. O Z é testado (some atrás das paredes)
mas não é gravado (uma não tapa a outra). No desenho `"ee"`, a mesma conta é feita no EE; no ps2gl, as partículas não
aparecem.

Prova: `PARTICULATEST OK` (a física igual à fórmula; na VU1, os cantos, a cor e o UV iguais à conta do EE, e a partícula
atrás da câmera fora) e `PARTICULATELA OK` (uma partícula desenhada e lida da tela: o meio com a cor cheia, a borda
misturada e o lado de fora intacto).

## 30. Sombra do jogador

Embaixo do jogador aparece uma **sombra suave** no chão. Ela acompanha o chão de verdade: em cima do terreno, das
caixas e dos degraus, cada parte dela fica na altura do chão naquele ponto (3 cm acima). Quando o jogador pula, ela
fica menor (até 40% do tamanho a 4 m de altura), o que ajuda a saber onde ele vai cair. Não há nada para ligar.

Como funciona: é uma grade de 32 triângulos com uma textura preta cujo alfa cai do meio para a borda; o GS escurece o
que já está desenhado (até ~38% no meio). O Z é testado (some atrás das paredes) e não é gravado. Vai pela VU1 quando
cabe na tela e pelo recorte do EE perto da borda. No ps2gl, a sombra não aparece.

Prova: `SOMBRATEST OK` (a grade no chão plano e sobre o cubo) e `SOMBRATELA OK` (desenhada sobre um cinza 100 e lida da
tela: ~38 no meio, entre os dois a meio raio, 100 do lado de fora).

## 31. LOD automático (menos triângulos de longe)

Cada objeto da Produção IA ganha, quando o jogo carrega, até **2 versões mais simples**: a engine junta os vértices que
caem na mesma célula de uma grade (1/16 e 1/6 do tamanho do objeto) e tira os triângulos que somem. A cada quadro, o
tamanho do objeto na tela escolhe a versão: perto (raio de 48 pixels ou mais) a original; no meio (16 a 48) a 1ª
redução; longe, a 2ª. Uma versão só existe se tirar pelo menos 25% dos triângulos; objetos pequenos (poucas faces)
ficam como são. Não há nada para ligar; no ps2gl vale sempre a original.

Prova: `LODTEST OK` (uma grade de 2048 triângulos vira 699 e 102, sem triângulos degenerados e com os cantos a até uma
célula do original) e `LODTELA OK` (o nível pela distância com a câmera de verdade; a grade na versão original e na mais
simples desenhadas lado a lado e lidas da tela, com a mesma área e a mesma cor).

## 32. Colisão por octree (muitas caixas sem pesar)

As caixas que o jogador não atravessa (o cubo, a caixa de cada objeto e, no futuro, as dos cenários) vão para uma
**octree** quando o jogo carrega: o espaço é dividido em 8, e cada pedaço de novo, até sobrar poucas caixas em cada
um. A cada quadro, o jogador só testa as caixas perto dele, em vez de todas. As que ele testa vão para o **scratchpad**
do EE (16 KB de memória rápida dentro do chip, no último 1 KB, fora da área que o vídeo MPEG usa). O resultado é o
mesmo de antes, bit a bit; não há nada para ligar. Cabem até 1024 caixas.

Prova: `OCTREETEST OK` (300 caixas sorteadas e 200 consultas iguais à conta de todas; o scratchpad grava e lê; e 600
passos do jogador num campo de caixas iguais, bit a bit, aos com todas as caixas). O ganho de tempo só aparece com
muitas caixas e precisa ser medido no console (as barras do Doutor, L1 + R1 + Select).

## 33. O pacote do disco (PACOTE.BIN versão 2)

No build do disco (`ps1cli ps2 iso`), os objetos e os sons da Produção IA vão para `ASSETS/PACOTE.BIN`. Desde a versão 2:
- **cada objeto e cada som começa num setor de 2048 bytes** (o tamanho do setor do CD/DVD): o jogo lê cada um sozinho;
- **um diretório** no começo, em ordem pela chave FNV-1a do nome (`modelo/nome` ou `som/nome`): o jogo acha um asset
  pelo nome com uma busca binária;
- **LZ4**: cada entrada vai comprimida quando isso diminui pelo menos 10% (os sons e as malhas repetitivas encolhem);
- **as texturas de 128x128 e 256x256 vão arrumadas para o GS**: os índices já na ordem da memória do GS, então sobem
  como um retângulo de 32 bits (transferências maiores, sem a conversão do GS). No desenho `"ps2gl"` elas vão na ordem
  normal (o ps2gl converte para RGBA).

Os "lotes da VU1 prontos" não vão no pacote: a engine põe cada objeto no lugar dele e monta a luz, as faixas e os LODs
ao carregar; um lote pronto no disco ficaria errado. Os pacotes antigos (versão 1) continuam abrindo.

Prova: `PACOTETEST OK ... versao 2 ...` (no disco do gate: o LZ4, a textura arrumada e tudo achado pelo nome), `LZ4TEST
OK` (um bloco feito à mão e 3 quebrados recusados) e `TEXGS OK` (a textura arrumada desenhada e lida da tela: todos os
pixels da paleta e o xadrez certo).

## 34. Testes de estresse (o limite da engine)

Quatro autotestes forçam a engine no limite a cada início do jogo (e no gate):
- `ESTRESSEDMA`: **150 mil triângulos** em faixas num só "quadro" (5 cadeias da VIF1), com o tempo em milissegundos e
  os triângulos por segundo; não pode faltar pacote, travar a VIF1 nem dar erro no validador do Doutor;
- `ESTRESSEGS`: **30 camadas** de partículas de 256x256 misturadas no mesmo lugar: o meio tem de sair com a cor da
  partícula; o tempo só vale no console (nos emuladores o GS desenha fora do relógio do EE); diz também se há texturas
  arrumadas para o GS;
- `ESTRESSEFLOAT`: vértices com **números extremos** (1e30, w = 1e-35, w = 0, atrás da câmera): a VU1 tem de apagar
  todos (o bit ADC) e o GS tem de responder depois; as matrizes estouradas não chegam à VU1;
- `ESTRESSESIF`: **60 quadros** pedindo som, controle, cartão e disco ao IOP, medindo quanto o EE ficou parado em cada
  pedido; no emulador só falha se travar (mais de 100 ms), e conta os pedidos acima de 0,5 ms para você conferir no
  console (o cartão é síncrono: ele aparece aí).

No console, o painel do jogo de teste mostra os códigos E52 a E55 se algum falhar.

### Quantos NPCs cabem (11/11/2026)

Separe dois mundos: o **lógico** (os dados de cada NPC na RAM principal) e o **desenhado** (a transformação na VU1 e o
desenho no GS). Os números abaixo dizem de onde vêm: medido, documentado ou conta.

**O hardware (documentado):**
- o Emotion Engine a 294,912 MHz (299 MHz nos modelos novos);
- 32 MB de RDRAM em dois canais (3,2 GB/s);
- o GS a 147,456 MHz, com 4 MB de eDRAM;
- a VU1 em paralelo com o EE.

A 60 fps, o quadro tem 16,7 ms (a regra 5 pede 58 fps no percurso).

**Fora da tela, o NPC é só um registro na RAM (conta):** a posição, o giro, o estado, a vida e o nó de navegação cabem
em 32 a 64 bytes; 1.000 deles dão 32 a 64 KB, menos de 0,2% dos 32 MB. Fora da tela, o NPC não gasta nem a VU1 nem o
GS. O limite real é o tempo do EE na lógica (a visão, o caminho, a física), e a Sony diz que as faltas de cache (16 KB
de instrução, 8 KB de dados) são o maior problema de desempenho do EE. A engine põe o que é quente no scratchpad (seção
das regras do PS2, I4).

**Na tela, o limite é o desenho (documentado e medido):**
- **o documento da Sony de 2003**, "Reaching for the Limits of PS2 Performance", mediu jogos comerciais:
  - em média 52 mil polígonos por quadro, de 10 mil a 145 mil;
  - 60% deles rodavam a 25/30 fps ou menos;
  - a VU1 ficava ocupada 56% do tempo (devia chegar perto de 100%).
- **as recomendações do mesmo documento:**
  - a textura com paleta;
  - os vértices em 16 bits;
  - polígonos de uns 32 pixels de largura para o GS;
  - o personagem quase nunca precisa do recorte completo.
- **medido nesta engine (I1, `PERCURSO_CARGA`):** 3 atores animados de 2.000 triângulos mais o jogador a 60 fps; o EE
  gastou cerca de 11,7 ms do quadro. Para saber o limite do seu jogo, meça com o percurso (regra 5); não use número de
  outro jogo.

**As contagens de jogos comerciais** (quantos inimigos o Resident Evil 4, o Metal Gear Solid 3, o Dynasty Warriors ou o
Hitman: Blood Money desenhavam de uma vez) **não têm fonte**. Não há medição nem declaração dos desenvolvedores, só
estimativas de imprensa e de fã, por isso não entram aqui. A pesquisa está em
`docs/pesquisas/2026-11-11_npcs_ps2.md`.

**Como a engine já faz (a arquitetura certa):**
- as entidades moram num conjunto fixo de 64 (`ENT_MAX`, `entidade.c`), criado uma vez: nada de `malloc` e `free` no
  laço do jogo;
- os atores animados são até 8 tipos (`ATORES_MAX`): cada entidade guarda só o número do tipo, e a malha, o esqueleto e
  os clipes ficam uma vez só na memória para todos daquele tipo (o padrão "flyweight").

**O que ainda não faz:** a engine anima toda entidade viva, mesmo fora da tela. Pular a animação de quem não aparece e
atualizar a IA de quem está longe com menos frequência é o próximo passo para muitas entidades; o conceito é o
"simulation level of detail" (Chenney, 2001).

**Para ler mais:**
- [Reaching for the Limits of PS2 Performance (Sony, 2003)](https://retrocdn.net/images/8/81/HowFarHaveWeGot.pdf);
- [Visual Engineering of SSX (EA, GDC 2002)](https://computernewb.com/~lily/files/SSX/talks/gdc2002/GDC_Visual_Engineering_SSX.pdf),
  a skinning toda na VU1 com as matrizes dos ossos em buffer duplo (não confirmado: o PDF não abriu na pesquisa).

## 35. Tela de crash na TV

Se o jogo der um erro de CPU no console (ler um endereço desalinhado, um ponteiro inválido, uma instrução que não
existe...), a TV mostra uma **tela de crash** em vez de travar escuro: o fundo vermelho escuro com a causa do erro, onde
estava a instrução (EPC), o endereço inválido (BadVAddr, com o aviso se ele estava desalinhado a 16 bytes), o ra, o
Status, o ponto da cadeia de DMA da VIF1 e do GIF e os 32 registradores de 128 bits. Fotografe a tela e mande: dá para
achar a linha do código pelo EPC e pelo ra.

O próprio jogo também pode parar com uma mensagem: `Crash_Panico("o que deu errado")` no C. E o Doutor pode parar no 1º
erro de verdade do validador (em vez de só recusar o quadro) com `Doutor_Panico(1)`.

Prova: `CRASHTEST OK` (os tratadores instalados nas causas de erro, e a tela de uma leitura desalinhada de mentira
desenhada e lida de volta). No console: no jogo de teste, **Select + L2 + R2** faz uma leitura desalinhada de propósito.

## 36. DualShock 2: pressão dos botões, analógicos e vibração

A engine coloca o controle no modo DualShock (travado), liga a **pressão** dos 12 botões que têm (o direcional, △ ○ ×
□, L1 R1 L2 R2) e os **2 motores** de vibração, sozinha, nos primeiros quadros. No script Lua:
- `ps2.pressao("x")` devolve de 0 a 255 o quanto o botão está apertado (num controle sem pressão, 255 ou 0);
- `ps2.analogico()` devolve `lx, ly, rx, ry` de -1 a 1 (com uma zona morta no meio);
- `ps2.vibrar(segundos_pequeno, forca_grande, segundos_grande)`: o motor pequeno (só liga e desliga) e o grande (força
  de 0 a 255). Vários pedidos ao mesmo tempo ficam com o mais forte de cada motor.

Exemplo, correr mais quanto mais forte o X, e tremer ao cair:

```lua
local forca = ps2.pressao("x") / 255
if ps2.botao("x") and forca > 0.8 then ps2.vibrar(0.1, 120, 0.2) end
```

A linha `CONTROLE OK` do registro diz o que o controle conseguiu (o modo, a pressão e os motores). Prova:
`CONTROLETEST OK` (a mistura da vibração quadro a quadro e a leitura da pressão com dados de mentira). No console, no jogo
de teste, **Select + R1** vibra 1 segundo.

## 37. Vídeo: 480p e tela larga (16:9)

Na aba Projeto (**Vídeo** e **Tela larga**) ou no `ps2projeto.json` (`"modoVideo"` e `"telaLarga"`):
- **480i** (o padrão): entrelaçado, com o filtro anti-tremor do GS. Como nos jogos de PS2, o jogador que **segurar
  triângulo + X** nos primeiros 3 segundos passa para **480p**;
- **480p desde o começo**: progressivo (a imagem fica mais firme), mas **só aparece pelo cabo componente** (YPbPr: os 3
  plugues vermelho, verde e azul). No cabo comum (o amarelo) a tela fica preta;
- **480i sempre**: sem a troca;
- **tela larga**: automático (segue a opção "16:9" da configuração da BIOS do console), 16:9 sempre ou 4:3 sempre. Em
  16:9 a imagem é apertada na horizontal (0,75) para a TV larga esticar de volta, sem perder nada. No script,
  `ps2.tela_larga(true)` troca durante o jogo (para uma tela de opções).

A tela continua com 640x448 nos dois modos. Prova: `TELALARGA OK` (a escala horizontal do 16:9 é 0,75 da do 4:3, a
vertical igual), `VIDEOMODO OK` e, no gate, a rodada "480p e 16:9" com todos os autotestes que leem a tela.

## 38. Água com ondas

`ps2.agua(x, z, largura, profundidade, nivel, amplitude, r, g, b)` põe um lago retangular com o canto em (x, z), na
altura `nivel` (amplitude e cor opcionais; a cor de 0 a 1). As ondas andam sozinhas. `ps2.agua_desligar()` tira.

Como funciona: a **VU1 monta a água sozinha**. O EE só manda o tamanho da grade, a onda, o tempo e a cor; ela calcula a
altura de cada vértice (a soma de um seno e um cosseno que andam com o tempo) e escurece os vales e clareia as cristas.
Perto da borda da tela (e no desenho `"ee"`), o EE faz a mesma conta e o recorte. No ps2gl, a água não aparece.
A água vai em **blocos de 8 x 8 quadrados**: cada bloco inteiro na tela vai para a VU1 (os vizinhos da mesma fileira
num lote só), o que está fora da tela ou além do fim da neblina não é desenhado, e o bloco que cruza a borda (em geral
o que passa perto da câmera) é dividido em 4, e de novo, até pedaços de 2 x 2: só esses pedaços pequenos vão pelo EE.
Um mar grande custa pouco ao EE por isso (o de 200 m do Farol pesava 10 a 19 ms por quadro quando ia inteiro).

Prova: `AGUATEST OK` (10 vértices feitos na VU1 iguais à conta do EE, e o seno dela a menos de 0,08 do seno de verdade),
`AGUATELA OK` (uma água desenhada e lida da tela: a cor de água e o azul mudando com as ondas) e `AGUABLOCOS OK` (a
água em blocos dá os mesmos vértices da água inteira: as bordas dos blocos batem).

**A água com a foto (RV32, 08/12/2026).** `ps2.agua_foto(x, z, largura, profundidade, nivel, modelo, azulejo,
correnteza_x, correnteza_z, amplitude, r, g, b)` cobre a área com a **textura de um modelo do jogo** (o nome ou o
número; tem de ser de 8 bits e de até 128 x 128) no lugar da cor lisa: a imagem repete a cada `azulejo` metros (4) e
anda com a correnteza (m/s); a `amplitude` é a das ondas (0,25 = as do mar; o padrão aqui é 0,05; 0 = parada) e
`r, g, b` o tom (1 = a cor da textura). Devolve `false` e fica sem água se o modelo não existe ou não tem essa textura.
Usa a malha do mar (a janela de 40 m que acompanha a câmera, em placas de 1,25 m), sem a espuma, os anéis e a física
dele (o jogador não nada). A cor de cada ponto é o tom vezes as **lâmpadas assadas** da sala (refeita quando a janela
anda ou as lâmpadas mudam), mais a **luz viva** (a lanterna) a cada quadro. A textura sobe uma vez para as duas áreas
do mar na VRAM (não gasta VRAM a mais). No ps2gl não aparece. Prova: `AGUAFOTOTEST OK` (o S/T em poucas repetições,
a imagem andando 0,3 de repetição em 2 s a 0,6 m/s e a textura de 8 bits com a paleta lida da tela).

## 39. IK dos pés e "olhar para"

Com um personagem importado que tenha **2 pernas** (o Studio acha a coxa e a canela pelos nomes dos ossos, em português
ou inglês: coxa/thigh/upleg, canela/shin/calf/leg, pé/foot/ankle; os personagens prontos humanos já têm), os pés **não
entram no chão**: em cima de um degrau, de uma rampa do terreno ou da beira de uma caixa, o pé que ficaria dentro sobe
até o chão e o joelho dobra (o IK de 2 ossos, a lei dos cossenos: a coxa e a canela não mudam de tamanho).

Com a **cabeça** reconhecida (head/cabeça), `ps2.olhar(x, y, z)` faz a cabeça virar devagar para o ponto (até 60 graus
para cada lado) e `ps2.olhar_parar()` volta. Personagens de 4 ou 8 pernas não ganham o IK dos pés.

Prova: `IKTEST OK` (o pé chega ao alvo, os ossos ficam do mesmo tamanho, o olhar é amortecido e limitado) e, com o
Soldado, `IKJOGO OK` (com um chão 15 cm acima, os 2 tornozelos sobem até ele; a cabeça vira para um alvo).

## 40. Bloom (o brilho que vaza dos claros)

`ps2.bloom(64)` liga o efeito de brilho clássico do PS2: a tela do quadro é reduzida a 160x112 (o GS faz a média dos
pixels) e volta esticada e borrada por cima, somada. O claro (o céu, uma lâmpada, uma explosão) "vaza" alguns pixels
para os lados, como numa câmera. A força vai de 0 (desligado, o padrão) a 128. Custa duas passadas de tela cheia no GS
(o GS do PS2 tem preenchimento de sobra para isso) e 84 KB da memória de vídeo. No ps2gl não existe.

Prova: `BLOOMTEST OK` (um quadrado branco num fundo preto com o bloom: o branco continua, 5 pixels fora fica claro, 128
pixels fora continua preto).

## 41. Neblina pela distância

`ps2.neblina(10, 40, 0.6, 0.65, 0.7)`: até 10 metros da câmera a imagem fica limpa; dali até 40 metros ela vai sumindo
na cor dada (de 0 a 1); depois de 40, só a neblina. O céu vazio fica com a cor da neblina. `ps2.neblina_desligar()` tira.

Como funciona: depois do 3D, a engine desenha 8 camadas da cor da neblina, uma a cada distância entre o começo e o fim.
O GS só pinta cada camada onde a cena está mais longe que ela (o teste de Z, o mesmo que esconde o que está atrás), e
cada camada mistura um pouco mais de cor. Não precisa ler a memória de profundidade como textura nem mudar os objetos.

Prova: `NEBLINATEST OK` (um retângulo a 2 m sem neblina, outro a 40 m e o fundo com a cor da neblina, lidos da tela).

## 42. Reflexo (metal, vidro, carro)

`ps2.reflexo(1, 64)` dá ao 1º objeto da IA o brilho de algo polido: por cima da cor dele aparece o céu nas partes
viradas para cima, um horizonte claro no meio e o chão escuro nas viradas para baixo, e isso muda quando a câmera gira
(o efeito "cromado" clássico do PS2). A força vai de 0 (sem, o padrão) a 128. Devolve `false` se o objeto não existe.

Como funciona: a VU1 calcula, para cada vértice, onde a normal dele aponta vista da câmera e escolhe o ponto do mapa
de reflexo (um "mapa de esfera" de 64x64 que a engine desenha sozinha). O objeto é desenhado de novo por cima, somando
esse brilho. Custa desenhar o objeto duas vezes.

Limites: só no desenho pela VU1 (o padrão). No `"desenho": "ee"` e no ps2gl o objeto fica sem reflexo, e o mesmo vale
para o objeto que está cortado pela borda da tela (esse vai pelo recorte do EE).

Prova: `REFLEXOVU OK` (o S,T feito na VU1 igual à conta do EE) e `REFLEXOTELA OK` (um quadrado cinza com o reflexo
do céu por cima, lido da tela).

**O lightmap das lâmpadas (F54).** Com a caixa "Luz das lâmpadas em lightmap" da oclusão (⚙ Projeto), a luz das
lâmpadas da 🏠 Cena não vai mais na cor dos vértices: o Studio assa uma textura de luz por objeto (cerca de 0,25 m por
texel, com a sombra das caixas), e o console desenha um 2º passe que escurece ou clareia o objeto por ela. A sombra fica
nítida no meio de um triângulo grande (o chão inteiro num par de triângulos já recebe a sombra da parede). Só a
intensidade vai no mapa: uma lâmpada colorida sai branca nele. Os mapas da sala dividem um atlas de 256 x 256; o que não
couber volta à luz nos vértices (o `LUZPC` diz `fora_do_atlas`). O objeto com o mapa vai sempre com a malha inteira
(sem o nível de detalhe). `ps2.luz_mapa(false)` desliga para comparar (a sala remonta). Só no desenho pela VU1.
Prova: `LUZMAPATEST OK` (um quadrado cinza 100 e o 2º passe com o mapa em 0,5 e 1,5: 50 e 150, lidos da tela).

## 43. Ferramentas de desenvolvimento: inspetor de VRAM e recarga do script

**Inspetor de VRAM** (SELECT + R3, ou `ps2.inspetor_vram(true)`): no alto, à direita, aparece uma grade de 32 x 16
quadradinhos. Cada um é uma página de 8 KB da memória de vídeo (4 MB no total), com a cor do que está nela: azul as
duas telas, roxo o zbuffer, verde as texturas, verde claro as paletas, amarelo a fonte, laranja o bloom, ciano o resto
(imagens do IPU, a sonda) e cinza o livre. Embaixo, uma linha diz quanto está ocupado. Serve para saber se uma textura
nova ainda cabe. Não existe no ps2gl. (O vídeo usa a VRAM só enquanto toca e não aparece na grade.)

**Recarga do script** (só rodando pelo ps2link, com o PC ligado): mude o `scripts/jogo.lua`, rode
`ps1cli ps2 recarregar` (grava na pasta `build`, de onde o jogo foi mandado, o script inteiro do build: o `jogo.lua` e o
que sai dos JSON do projeto, a cena, os spawns e as fichas; os arquivos de `dados/` não recarregam) e aperte L3 + R3 no
controle (os dois analógicos para dentro). O jogo relê o script e chama `iniciar()` de novo, sem reiniciar o PS2. Com `ps1cli ps2 recarregar MeuJogo --vigiar`, o PC olha os scripts e os JSON e manda sozinho a cada mudança: o jogo de
teste confere a marca `recarga.marca` a cada 2 s e recarrega sem o L3 + R3 (F4). Se o
script novo tiver erro de escrita, nada muda e a mensagem aparece na tela e no registro (`RECARGA FALHOU`).

Prova: `INSPETORVRAM OK` (a grade lida da tela) e `RECARGATEST OK` (um script gravado no PC, recarregado, e outro com
erro recusado). Pelo disco, sem o PC, o `RECARGATEST` é SKIP.

**Contadores do EE** (10/11, o F1 da fila do megaprompt). O R5900 tem dois contadores de desempenho no COP0 (o PCR0 e o
PCR1). Nos builds de teste, a engine mede a lógica de cada quadro (do começo do quadro até antes do desenho: o controle, o
script, as entidades, a câmera): os ciclos do EE e as perdas de cache (o evento 6). O registro mostra os do quadro 300 (`CONTADORES no quadro
300`), e o script lê os do último quadro:

```lua
local c = ps2.contadores()   -- { ciclos = ..., cache = ... } (0 fora dos builds de teste)
-- FR5: as médias por quadro do rodízio: c.media_ciclos, c.instrucoes, c.desvios, c.mal_previstos, c.loads, c.stores,
-- c.cache_pcr0, c.cache_pcr1 (0 até fechar a primeira volta de 240 quadros)
```

**O rodízio (FR5, 21/11/2026).** Cada quadro conta um par diferente: os ciclos e as instruções completadas, os desvios
emitidos e os mal previstos, os loads e os stores, e as perdas de cache nos dois contadores. A cada 60 quadros de cada
par saem as médias, e o registro mostra a `CONTRODIZIO` no quadro 300, com as instruções por ciclo (o IPC) da lógica.
O CONTADORESTEST também roda um laço que só erra o cache de dados (1 MB em passos de 64 bytes) e diz qual contador subiu:
no console, isso fecha a DT-456.

**A linha do tempo do quadro (FR5, 21/11/2026).** No quadro 140 dos builds de teste, o Doutor anota a cada 5 µs, enquanto
espera o fim do quadro: o DMA dos canais 1 e 2, a VU1, e o GIF (se está mandando dados, o caminho ativo como número cru
e as quadwords na fila). O resumo sai no `LINHATEMPO` do registro, e as amostras vão para o `host:linha.csv`, para
ver a VU1 parada esperando o GIF, a fila cheia ou o DMA ocioso. A amostragem ocupa o EE, então serve para o desenho, não
para a lógica; o emulador pode não ter o tempo certo do GIF, e o número que vale é o do console.

Os emuladores não contam as perdas de cache (ficam em 0); o PCSX2 conta os ciclos e as instruções, e o Play! pode não
contar nada. Qual cache o evento 6 mede (o de dados ou o de instrução) está na DT-456: só o console de verdade responde.
Prova: `CONTADORESTEST` (o PCCR montado bit a bit; no aparelho que conta, os ciclos de um laço conhecido batem com o
relógio do EE e as instruções completadas com as do laço; o aparelho que não conta dá SKIP).

**Menu de depuração** (09/11, o M13 do porte do PS1). Aperte L1 + L2 + R1 + R2 + Select juntos. Ele só existe nos
builds de teste, os que mostram o FPS; a ISO final, com `FPS=nao`, sai sem ele. Com o menu aberto, o jogo espera, como
na pausa. Para cima e para baixo escolhem, o X faz e o Triângulo fecha.
- **SALA:** esquerda e direita escolhem a sala; o X leva até ela. Entram na lista:
  - as salas que o jogador já viu (com o lugar onde ele chegou);
  - os destinos das portas delas (com a chegada da porta);
  - as que o script registrar.
- **INVENCIVEL:** o ataque das entidades e o dano pendente (veneno e zonas) não chegam ao script.
- **TODOS OS ITENS:** quem sabe quais itens o jogo tem é o script. A engine chama `depurar("itens")`.
- **PULAR A CENA:** acaba a cena cinematográfica que está tocando.
- **GRAVAR RELATO:** grava no diário a sala, o x e o z em cm, e grava o diário no cartão.
- **CAPTURAR O QUADRO:** veja a captura, logo abaixo.

```lua
-- (opcional) o jogo responde às ações do menu; acao: "sala", "invencivel", "itens", "cena", "relato" ou "captura"
function depurar(acao)
  if acao == "itens" then
    for n = 1, 12 do ps2.inventario_adicionar(n, 1) end
  end
end
ps2.depurar_sala("farol", 0, 0, -6, 3.14)          -- uma sala que o jogador ainda não viu, com a chegada
local d = ps2.depurar()                             -- { aberto = bool, invencivel = bool }
if not d.invencivel then vida = vida - dano end     -- o dano que o próprio script tira
```

**Captura de um quadro** (09/11). Pelo menu de depuração ou pelo `ps2.capturar_quadro("nome")`, o próximo quadro grava
dois arquivos no PC (só com o PC ligado):
- a cadeia de DMA inteira em `host:<nome>.bin`;
- a tela pronta em `host:<nome>.ppm`.

Para ler a cadeia:

```bash
python tools/ps2debug/quadro.py quadro.bin
```

Ele diz:
- quantas tags de DMA o quadro mandou;
- quantos vértices subiram para a VU1 e quantas vezes o microprograma rodou (o `MSCAL`, por endereço);
- o que foi direto ao GS: as primitivas e os registradores;
- cada textura usada: o endereço, o formato, o tamanho e a paleta.

Os triângulos que a VU1 monta não passam pela cadeia; o relatório conta só os vértices que subiram. Serve para achar o
quadro que pesa: muitos `UNPACK`, a mesma textura subindo duas vezes, um registrador trocado à toa. Use `--tags` para
listar cada tag e `--json` para gravar o relatório.

Provas:
- `DEPURARTEST OK`: a lógica do menu;
- `DEPURARTELA OK`: na rodada do menu do gate, o combo abre o menu, a faixa do título é lida da tela e o Triângulo fecha;
- `CAPTURACADEIA OK`: uma cadeia montada, gravada e lida de volta;
- `CAPTURATEST OK`: o quadro 140 do jogo gravado e lido de volta pelo jogo. No gate, o `quadro.py` também lê a captura
  da rodada `modelo3d`.

## 44. Muitas texturas: o anel da VRAM

A memória de vídeo do PS2 tem 4 MB, e as telas e o zbuffer já usam a maior parte (veja no inspetor, seção 43). Se
as texturas dos objetos não couberem todas, a engine faz sozinha o "anel": guarda 4 espaços na VRAM e, a cada
quadro, sobe a textura de cada objeto que não coube para um desses espaços logo antes de desenhá-lo (o jeito dos
jogos de PS2 com muitos personagens). Você não precisa fazer nada; o `TEXTEST` diz quantas foram pelo anel.

Custa tempo de transferência a cada quadro (uma textura de 128x128 em 8 bits são 17 KB), então prefira texturas de
4 bits e de 128 ou menos. Só no desenho pela VU1 (o padrão); no `"desenho": "ee"` a textura que não coube fica de
fora. Para testar: `make ANEL=forcado` põe todas as texturas pelo anel.

Prova: `ANELTEST OK` (3 texturas por um anel de 2 espaços, cada quadrado com a cor dele lida da tela).

## 45. A mira: a distância do centro da tela

`local d = ps2.mira()` devolve quantos metros há até o que aparece no meio da tela (a parede, o inimigo, o chão),
ou `nil` se o meio é o céu vazio. Serve para a mira de tiro, o foco de uma câmera, saber se a luz do sol está tapada
(o "lens flare") ou se tem algo na frente. Não faz conta nenhuma no processador: a engine lê a profundidade que o
próprio GS gravou no zbuffer ao desenhar o quadro.

O valor é o do quadro anterior. Na primeira chamada vem `nil`, e a engine passa a ler o centro ao fim de cada quadro
enquanto o jogo continuar chamando (para 1 segundo depois da última chamada). Não funciona no ps2gl nem com a tela de
16 bits (`"tela": 16`), onde devolve sempre `nil`.

Prova: `MIRATEST OK` (um retângulo gravado a 7,5 m e lido de volta) e `MIRAJOGO OK` (o centro lido no jogo).

## 46. Opção avançada: UCAB

`make UCAB=sim` faz a engine escrever os pacotes da VU1 pelo "UCAB", um caminho da memória do PS2 que pula o cache
de dados e junta as escritas de 64 em 64 bytes. É uma opção de quem mede desempenho: o `UCABTEST` mostra quantos
ciclos o mesmo pacote leva com e sem ele no seu console. Desligado por padrão; não muda nada na imagem.

## 47. Modelos RenderWare (.dff e .bsp)

A engine lê os formatos do RenderWare 3.x pela orwf (a biblioteca livre do projeto). Ponha o arquivo na pasta
`disco/RW/` do projeto (vai para o disco em `RW/`) e, no Lua:

```lua
local carro = ps2.rw_modelo("RW/CARRO.DFF", 2, 0, 5)   -- devolve o número do modelo, ou nil e o erro
ps2.rw_mover(carro, 3, 0, 5)
ps2.rw_apagar(carro)
```

O `.dff` (um objeto, com as molduras dele) e o `.bsp` (um cenário inteiro) viram triângulos com a cor dos vértices
(a pré-iluminação) e dos materiais, iluminados pela luz da engine. Pelo ps2link, sem disco, a engine procura o mesmo
caminho no `host:`. Até 16 modelos e 10 mil triângulos cada.

As texturas: carregue o `.txd` antes, com `ps2.rw_texturas("RW/CARRO.TXD")` (devolve quantas subiram e quantas foram
ignoradas). Cada material acha a textura dele pelo nome. Elas sobem em 32 bits, com lado de 8 a 128 (as maiores são
reduzidas). O `.txd` feito para PC (D3D8/D3D9) funciona; o `.txd` nativo de PS2 ainda não (as texturas dele são ignoradas).

O `.dff` "nativo de PS2" (o modelo já montado para o console, como o dos jogos de PS2) também funciona: a engine lê
os pacotes dele e transforma no modelo comum.

Ainda não: as animações do `.anm` e o skin do `.dff` nativo. No ps2gl os modelos não aparecem.

Prova: `RWTEST OK` (um modelo e um cenário gravados e lidos de volta no console), `RWTELA OK` (o modelo na tela),
`RWTXDTEST OK` e `RWTXDTELA OK` (um xadrez de um .txd no modelo, lido da tela) e `RWNATIVO OK` (um cubo nativo de PS2
feito pelo librw lido igual ao original).

### A sala RenderWare pelo Studio (HE16, 22/11/2026)

Em vez de escrever as chamadas à mão, monte a sala em 🗺 Mundo → 🏠 Cena → **🧱 Sala RenderWare**:

1. Escolha a sala na lista (as do `cena.json` e as já montadas) ou escreva o nome dela (o mesmo do `entrar_sala(nome)`).
2. **➕ Adicionar .txd...** e **➕ Adicionar .dff ou .bsp...**: os arquivos ganham um nome 8.3 do disco (`RW/CARRO.DFF`;
   dois arquivos diferentes com o mesmo nome ganham um número no fim).
3. Escolha um modelo: a posição, a sombra no chão e as cópias (x, y, z e o giro em graus; até 64, os mesmos vértices na
   RAM). Na vista de cima, o clique põe uma cópia do modelo escolhido e o Shift + clique muda a posição dele. Com cópias,
   o modelo é desenhado só nelas.
4. **📊 A memória da sala** faz a conta da engine (o `rw.c`): 96 bytes por vértice, 3 vértices por triângulo, na arena de
   4 MB; cada textura no lado da VRAM (de 8 a 128, o buffer com 64 de largura no mínimo) nos 256 KB da sala; e os limites
   de 16 modelos, 10 mil triângulos por modelo, 64 cópias e 64 texturas. O `.dff` nativo de PS2 não é medido (o leitor do
   Studio não lê a geometria nativa); o `.bsp` é medido pelo número de triângulos do cabeçalho do mundo.
5. **💾 Salvar** grava `rw_salas/<sala>.json`, copia os arquivos para `disco/RW/` (vão para a ISO) e refaz o
   `scripts/rw_gerado.lua`.

No `jogo.lua`:

```lua
local rw = require("rw_gerado")

function entrar_sala(nome)
  rw.montar(nome)            -- os .txd e os modelos da sala; true quando a sala tem modelos RenderWare
  -- rw.num["CARRO.DFF"] é o número do modelo (para o ps2.rw_mover e o ps2.rw_apagar); rw.erros, o que a engine recusou
end
```

O `rw.montar` vale dentro do `entrar_sala`: é ali que a engine está no modo de sala (a troca zera a arena e a VRAM da sala
antes de chamar). Pela linha de comando, `ps1cli ps2 rw-sala <projeto> --de rw_salas/<sala>.json` refaz o disco/RW e o
Lua a partir do json. Prova: os testes `RwSalaTests` (o Lua gerado rodado no Lua do PC com um `ps2` de mentira). A sala
montada pelo Studio ainda não passou pelo gate `ps2` no emulador nem pelo console.

## 48. Opção avançada: o recorte na VU1

`make RECORTE=vu1`: os objetos que cruzam o plano bem perto da câmera (uma parede em que você encosta, o chão logo
embaixo) passam a ser cortados pela VU1, sem gastar o processador principal (o EE). O padrão continua o recorte do
EE, que corta também pelas bordas da tela. A imagem sai igual; use a opção quando o jogo estiver pesado no EE.

Prova: `RECORTEVU OK` (a conta da VU1 igual à do EE) e `RECORTETELA OK` (o mesmo chão pelos dois, lido da tela).

## 49. O menu do jogo (título, Começar, Continuar, Opções)

Marque "Menu antes do jogo" no Studio (ou `"menu": true` no `ps2projeto.json`). O jogo passa a abrir assim:

1. o vídeo de abertura (se o projeto tem);
2. o título com "APERTE START" piscando;
3. o menu: NOVO JOGO, CONTINUAR (só aparece quando o cartão tem um jogo salvo) e OPÇÕES;
4. as opções: o volume da música e dos efeitos, a vibração, a tela (a da TV, 16:9 ou 4:3), a posição da imagem na TV
   e o **VÍDEO** (17/11): TV DE TUBO (480i entrelaçado, o padrão) ou TV MODERNA (480p, só pelo cabo componente). A troca
   para o 480p fica em teste: "X MANTÉM O 480P (VOLTA EM 10 S)"; sem o X, ou saindo das opções, volta ao 480i (uma TV
   de tubo no cabo comum fica preta no 480p). Ficam gravadas no cartão e voltam na próxima vez;
5. "CARREGANDO" com a barra, e o jogo.

No script, o jogo fica sabendo pelo começo:

```lua
function novo_jogo()            -- o jogador escolheu COMEÇAR
  fase = 1
end

function continuar(dados)       -- escolheu CONTINUAR: dados é o texto que o ps2.salvar gravou
  fase = tonumber(dados:match("fase=(%d+)")) or 1
end

-- em qualquer momento do jogo:
ps2.salvar("fase=" .. fase)      -- grava no cartão (true se deu certo; se não, false e o motivo, que também aparece na legenda: EF3, 21/11)
local o = ps2.opcoes()           -- o.musica, o.efeitos (0 a 100), o.vibracao, o.tela, o.brilho (-5 a 5),
                                 -- o.dificuldade ("facil", "normal", "dificil"), o.legendas,
                                 -- (09/11) o.idioma (0 = português), o.mono, o.texto ("lento", "normal", "rapido"),
                                 -- o.mira_auto (o script mira), o.bola_confirma, o.pausa_solto
```

As opções do menu (07/11, o porte das opções do PS1): a música, os efeitos, a vibração, a tela, a posição da imagem,
o brilho (a engine aplica sozinha, pelo `ps2.brilho`), a dificuldade e as legendas (o jogo lê e decide o que mudam).
A lista rola quando passa das 7 linhas. O cartão com as opções gravadas antes disso volta às opções padrão.

**O fundo do título e do menu** (17/11, o Ponto Morto): a camada 2D (`ps2.imagem2d`) por cima do mundo, posta no
`iniciar()` e tirada no `novo_jogo()`/`continuar()` (`ps2.camada2d_limpar()`). Uma arte de 640x448 vai em pedaços de
até 256 px (o atlas da camada 2D), cada pedaço uma pasta de `assets/sprites/` com um quadro: o Ponto Morto usa 6
(`titulo_0` a `titulo_5`, 214x224 cada). A música do título é a primeira faixa de `assets/musica/` (toca desde o boot);
o jogo a para com `ps2.musica_parar(3)` quando começa. A tela de carregamento é `assets/telas/carregando.png`.

Prova: `FLUXOTEST OK` e a rodada "menu" do gate (os botões apertados sozinhos passam pelo título, menu, opções e jogo).

## 50. As marcas do mundo (o que já aconteceu)

O jogo tem 32.768 marcas de sim/não (4 KB) para lembrar o que o jogador já fez: a porta que ele destrancou, o item que
pegou, o chefe que derrotou. Dê um número para cada coisa (por exemplo, sala 3 × 100 + porta 2 = 302):

```lua
if not ps2.marca(302) then   -- a porta 2 da sala 3 ainda está trancada
  ...
  ps2.marca(302, true)       -- destrancou
  ps2.marcas_salvar()        -- grava no cartão (junto com o seu ps2.salvar)
end
```

Com o menu ligado, o COMEÇAR zera todas e o CONTINUAR lê as do cartão. Prova: `MARCASTEST OK` (as das bordas, 0 e
32767, gravadas no cartão e lidas de volta).

## 51. Salas e portas

O jogo pode ser dividido em salas (a casa, o corredor, o porão): cada uma é carregada sozinha, e na troca tudo o que a
sala anterior carregou some de uma vez (a memória dela volta para o zero, sem sobrar nada nem bagunçar a memória).

```lua
function novo_jogo()
  ps2.ir_para("sala", 0, 0, 0)               -- a 1ª sala, com o jogador em 0, 0, 0
end

function entrar_sala(nome)                     -- a engine chama na troca (com a tela preta)
  if nome == "sala" then
    ps2.rw_texturas("RW/SALA.TXD")
    ps2.rw_modelo("RW/SALA.BSP", 0, 0, 0)
    -- a porta: a caixa de (4, 0, -1) a (5, 2, 1) leva para o "corredor", com o jogador em (0, 0, 10) virado para 3,14
    ps2.porta(4, 0, -1, 5, 2, 1, "corredor", 0, 0, 10, 3.14)
  elseif nome == "corredor" then
    ps2.rw_modelo("RW/CORREDOR.BSP", 0, 0, 0)
    ps2.porta(-1, 0, 11, 1, 2, 12, "sala", 3, 0, 0, 1.57)
  end
end
```

Quando o jogador entra numa porta, a tela escurece (um terço de segundo), a sala nova é carregada, ele aparece no ponto
de chegada e a tela clareia. Os botões não valem durante a troca. Depois de chegar, as portas só valem quando ele sai de
todas (para não voltar na hora). Use as marcas (seção 50) para lembrar o que já foi feito em cada sala. A memória de
uma sala: 4 MB de RAM para os modelos e 256 KB de VRAM para as texturas. No ps2gl a troca funciona sem o escurecer.

Prova: `SALATEST OK` (duas salas de teste com a porta, a memória e o escuro lido da tela).

## 52. Câmeras por zona (fixa e em trilho)

Sem nada, a câmera segue o jogador por trás (L1/R1 giram, L2/R2 afastam). Para o jeito dos jogos de terror e de
aventura, dê a cada parte da sala uma câmera:

```lua
function entrar_sala(nome)
  -- no corredor (a caixa de -2, 0, 0 a 2, 3, 20), a câmera parada no canto, olhando para o jogador
  ps2.camera_fixa(-2, 0, 0, 2, 3, 20, 1.8, 2.8, 0.2)
  -- no pátio, a câmera anda por um trilho (os pontos x, y, z) acompanhando o jogador
  ps2.camera_trilho(-20, 0, 25, 20, 5, 40, { -15, 6, 22,  0, 7, 20,  15, 6, 22 })
end
```

Quando o jogador passa de uma zona para outra, a câmera desliza até a nova (não pula). Nas zonas, o direcional anda
em relação à câmera (para cima = para longe dela). As câmeras somem na troca de sala; `ps2.camera_limpar()` tira todas.

Prova: `CAMERATEST OK` (a fixa olhando exatamente para o jogador, o trilho no ponto certo e a volta para a que segue).

Sem Lua (MJ8): na 🏠 Cena, em 💡 Lâmpadas e sons de ambiente › Zonas de câmera, o 🎥 Nova zona de câmera põe a caixa e
o ponto (ou os pontos do trilho, separados por `;`). O build escreve o `ps2.camera_fixa` ou o `ps2.camera_trilho` da sala
no `cena_sala`.

### O fundo pré-renderizado (HE17, 22/11/2026)

O cenário de uma câmera fixa pode ser uma imagem feita no PC, com a luz e o detalhe que o console não desenharia em
tempo real, como nos jogos de terror de câmera fixa. O jogador e os atores andam por cima dela e passam atrás da mesa e
da porta, porque o Z da mesma cena vai junto. A conta exata e o formato estão em `docs/ps2/FUNDO_PRE_RENDERIZADO.md`.

1. **No PC**, para cada câmera:
   ```
   ps1cli ps2 fundo projects_ps2/MeuJogo --cena salas/cozinha.blend --camera 3,1.7,4 --alvo 0,1,0 --nome COZ1
   ```
   - O Blender renderiza a sala com a mesma câmera da engine e grava a cena; o `.blend` vai no motor dele, e o `.glb`
     vai no Cycles.
   - O comando grava `disco/FUNDOS/COZ1.FND`, que tem a imagem em 256 cores, o Z e a câmera, e grava a prévia
     `fundos/COZ1_256.png`, fora do disco.
   - **Pela tela:** 🗺 Mundo → 🏠 Cena → 🖼 Fundo pré-renderizado.
     - A imagem: uma sua (PNG ou JPG) ou o render da cena.
     - A câmera: ajustada pela grade do chão.
     - A colisão: retângulo, círculo e faixa desenhados no chão.
     - A profundidade: pelas formas, pelas máscaras à mão ou pela IA calibrada pelo chão.
     - A prévia: o boneco que some atrás do que está na frente.
   - O 💾 Salvar grava `fundos/NOME.fundo.json`, o `.FND` e o `scripts/fundos_gerado.lua`, com o `ps2.fundo` e o
     `ps2.parede` de cada sala. Sem a tela, o mesmo sai por `ps1cli ps2 fundo <projeto> --de fundos/NOME.fundo.json`.
   - `--larga` faz o fundo para a tela 16:9.
   - `ps1cli ps2 fundo --conferir` confere o encaixe da câmera do Blender com a da engine.
2. **No `jogo.lua`**, a zona de cada câmera: à mão, ou pelo módulo que a tela gera:
   ```lua
   function entrar_sala(nome)
     -- com o jogador na caixa de -3, 0, -3 a 3, 3, 2, a câmera é a do COZ1 e o cenário é a imagem dele
     ps2.fundo("FUNDOS/COZ1.FND", -3, 0, -3, 3, 3, 2)
   end

   -- ou, com o que o Studio gerou (o ps2.fundo e o ps2.parede de cada fundo da sala):
   local fundos = require("fundos_gerado")
   function entrar_sala(nome)
     fundos.montar(nome)
   end
   ```
   - A câmera entra cortando, sem deslizar, porque a imagem só vale na pose exata.
   - Na zona do fundo, o chão de xadrez e o cubo de teste da engine não aparecem, e o tremor da câmera fica desligado.
   - A colisão continua a de sempre (`ps2.parede`, os objetos): ela não vem da imagem.
   - Os fundos somem na troca de sala e no `ps2.camera_limpar()`.

**O custo:**
- A imagem ocupa 287 KB da VRAM (só a da câmera atual) e sobe uma vez por troca.
- O Z sobe a cada quadro: 1,1 MB pela VIF1, no lugar da limpeza da tela.
- Cada `.FND` fica na RAM da sala, entre 300 e 900 KB conforme o Z comprime.
- Só funciona no desenho pela VU1, o padrão.

Prova: `FUNDOTEST OK` (um fundo de duas cores, com uma metade a 3 m e a outra a 20 m: um quadrado a 8 m some atrás da
metade perto e aparece na frente da longe; o Z lido de volta é o do arquivo) e os testes `FundoTests` do Core.

**O céu da sala (HE8, 22/11).** Uma sala de céu aberto ganha o céu em volta: 6 imagens quadradas (`frente`, `tras`,
`direita`, `esquerda`, `cima` e `baixo`, em `.png` ou `.jpg`) numa pasta viram um arquivo só:

```
ps1cli ps2 ceu ceus/tarde projects_ps2/MeuJogo --nome TARDE --lado 64
```

```lua
function entrar_sala(nome)
  if nome == "patio" then ps2.ceu("CEU/TARDE.CEU") end
end
```
- Cada imagem é a vista de dentro do cubo: a `frente` é o que o jogador vê ao começar (olhando para -Z), as laterais com
  o alto para cima; a `cima` é vista olhando para cima a partir da frente, e a `baixo` olhando para baixo.
- O céu é desenhado antes de tudo, sem neblina: a sala fica na frente dele. A troca de sala desliga; `ps2.ceu()` também.
- O custo: as 6 faces ficam na VRAM (64 px: 30 KB; 128 px: 102 KB, pedidos uma vez) e o desenho é de 12 triângulos.

Prova: `CEUTEST OK` (um céu de 7 cores desenhado com a câmera virada para a frente, para os lados, para trás, para cima
e para baixo: o meio da tela tem a cor da face certa e a frente não sai espelhada) e os testes `CeuTests` do Core.

**A primeira pessoa (HE18, 22/11).** `ps2.camera_modo("primeira", 1.64)` põe a câmera nos olhos do jogador (a altura
em metros acima dos pés; sem ela, 1,6 m): o analógico esquerdo anda, o direito mira (com aceleração e inércia, até 85
graus para cima e para baixo) e o jogador e a sombra dele não são desenhados. As zonas de câmera fixa, de trilho e de
fundo continuam valendo por cima dela. `ps2.camera_modo("terceira")` volta à câmera de sempre. Prova: `PRIMEIRATEST OK`.

**O capim e as pedrinhas do terreno (GP3, 29/11).** `ps2.detalhe{capim = 48, pedras = 12, raio = 18, inclinacao = 30, semente = 1, cor_capim = {90, 140, 50}, cor_pedra = {128, 122, 115}}` espalha nos setores do terreno a menos de `raio` metros os fios de capim (até 64 por setor, nenhum na encosta acima de `inclinacao` graus) e as pedrinhas (até 16), sempre iguais pela `semente` e assentados no chão. O console gera 1 setor por quadro num cache de 12 e depois só desenha (sem conta por quadro); a troca de sala refaz. `ps2.detalhe()` desliga. Prova: `DETALHETEST OK`.

## 53. NPCs, inimigos e chefes

```lua
function entrar_sala(nome)
  -- um modelo para cada um (ps2.rw_modelo devolve o número) e a entidade que anda com ele
  local velho = ps2.entidade("npc", 3, 0, 2, ps2.rw_modelo("RW/VELHO.DFF", 3, 0, 2))
  local zumbi = ps2.entidade("mob", -4, 0, 8, ps2.rw_modelo("RW/ZUMBI.DFF", -4, 0, 8))
  ps2.patrulha(zumbi, { -4, 8,  4, 8 })                      -- vai e volta entre (x, z) e (x, z)
  ps2.entidade_config(zumbi, { visao = 8, alcance = 1.5, velocidade = 0.05, hp = 30, recarga = 60 })
  ps2.hitbox(zumbi, "corpo", 0, 1, 0, 0.5)                    -- uma esfera 1 m acima dos pés
  local chefe = ps2.entidade("chefe", 0, 0, 15)
  ps2.hitbox(chefe, "corpo", 0, 1.2, 0, 1.0)
  ps2.hitbox(chefe, "cabeca", 0, 2.6, 0.3, 0.4, 3)           -- o ponto fraco: o dano x 3
  -- (09/11) o companheiro: anda com o jogador (desvia das paredes pelo campo), corre quando fica a mais de 6 m,
  -- para a "perto" metros e olha para ele; o jogador não atravessa o corpo dele; fala com o X; não leva dano
  local irma = ps2.entidade("companheiro", 1, 0, 0)
  ps2.entidade_config(irma, { perto = 1.6, velocidade = 0.05 })
end

-- o estado de uma entidade: { x, y, z, yaw, hp, estado, estagio }; estado = "parado", "olhar", "patrulha",
-- "perseguir", "atacar", "dano" ou "morto"
local i = ps2.entidade_info(zumbi)
if i.estado == "morto" then ps2.entidade_apagar(zumbi) end   -- tira da sala (o número fica livre)

function entidade_evento(n, evento, valor)
  if evento == "falar" then ps2.dialogo("Velho", "Cuidado com o porão...")   -- (seção 54)
  elseif evento == "ataque" then vida = vida - 10                            -- o inimigo acertou o jogador
  elseif evento == "morte" then ps2.marca(500 + n, true)
  elseif evento == "estagio" then ps2.som(3)                                 -- o chefe mudou de fase (valor = 2 ou 3)
  end
end

-- o golpe do jogador (uma esfera na frente dele): devolve quem acertou e onde
local alvo, onde = ps2.acertar(x, 1, z + 1, 0.5, 10)
```

O que cada um faz sozinho:
- **NPC**: fica parado; com o jogador perto, vira para ele. Com o X perto dele, o evento "falar".
- **Inimigo (mob)**: patrulha; vendo o jogador, persegue, desviando das paredes; perto, ataca (o evento "ataque" a cada
  recarga); tomando dano, fica atordoado um instante; sem vida, morre (o evento "morte").
- **Chefe**: como o inimigo, com 3 fases pela vida (o evento "estagio" quando cai para 66% e para 33%).

Os inimigos acham o caminho pelo "campo de direções": uma grade de 64x64 sobre 32 m em volta da origem. Para outra
área, `ps2.campo(x0, z0, lado)`. As entidades somem na troca de sala. Prova: `CAMPOTEST OK` e `ENTIDADETEST OK`.

A percepção (o porte do AISENSE do PS1): por padrão o inimigo vê através das paredes (o raio da visão só). Com
`ps2.visao_paredes(true)` a parede entre os olhos dele (1,6 m) e os do jogador tapa a visão (a linha pelas caixas de
colisão do mundo, o mesmo `Mundo_Linha` da câmera); ele segue patrulhando. `ps2.ouvir(x, z, raio)` é um som no ponto (o
tiro, o vaso que caiu): os inimigos a menos de `raio` metros vão até lá (no máximo 10 s), olham em volta e voltam à
patrulha; devolve quantos ouviram.

```lua
ps2.visao_paredes(true)
function atirou(x, z) ps2.ouvir(x, z, 12) end   -- o tiro chama quem está a 12 m
```

Prova: `AISENSETEST OK` (a parede tapa e sem ela o mob persegue; o som atrai o mob perto e não o longe) em todas as
rodadas do gate.

## 54. Diálogos e legendas

```lua
function entidade_evento(n, evento)
  if evento == "falar" then
    ps2.dialogo("Velho", "Você não devia ter vindo. Cuidado com o porão: a porta range e acorda o que dorme lá embaixo.")
    ps2.dialogo("Você", "Eu preciso descer.")          -- as falas seguidas ficam na fila
  end
end

function dialogo_fim(n)                                  -- a fala n fechou (o jogador apertou X no fim dela)
  if n == 2 then ps2.marca(10, true) end
end

ps2.legenda("— Quem está aí?", 2)                        -- uma linha no meio da tela por 2 segundos
```

A caixa aparece embaixo, com o nome de quem fala em amarelo e o texto letra a letra (a velocidade é o 3º valor, em
letras por quadro; o padrão é 1). O texto longo é quebrado em linhas e em páginas sozinho. O X completa a página de
uma vez; com ela completa (o ">"), passa para a próxima.

**As escolhas (EF59, 29/11).** `ps2.dialogo("Velho", "Vai descer?", 1, {"Sim", "Não"})` põe até 4 opções numa caixa menor em cima da do diálogo, depois da última página completa: cima e baixo mudam a marcada (dá a volta) e o X fecha com ela. O `dialogo_fim(n, escolha)` recebe a escolha (1 a 4; 0 na fala sem opções). Prova: `DIALOGOESCOLHA OK`.

**A regra da conversa (o padrão da engine):** enquanto a caixa está aberta, nenhum botão chega ao jogo, ao script nem às
entidades. O jogador fica parado, sem andar nem pular, mesmo com os botões apertados (o X só serve ao diálogo). Depois
que a conversa fecha, andar e pular continuam travados até o jogador soltar esses botões: quem segurava o direcional
durante a fala não sai andando sozinho. Vale também no quadro em que o script abre o diálogo (o `falar` de uma
entidade). O autoteste `DIALOGOPARADO` prova isso com o corpo do jogador.
A legenda é para as falas dubladas e os sons: toque o som com `ps2.som` e mostre a legenda junto. No ps2gl os textos
não aparecem.

Prova: `DIALOGOTEST OK` (a quebra, as páginas, as letras acentuadas, o X, a fila e a legenda) e `DIALOGOTELA OK`.

## 55. Muitas árvores (instancing) e as folhas recortadas (alfa)

```lua
local arvore = ps2.rw_modelo("RW/ARVORE.DFF", 0, 0, 0)
ps2.rw_instancias(arvore, {  4, 0, 10, 0.0,   -6, 0, 14, 1.2,   9, 0, 22, 2.5 })   -- x, y, z, giro de cada uma
```

As cópias usam os mesmos vértices na memória (só a posição muda): dá para pôr dezenas de árvores, pedras ou postes
sem gastar RAM. Até 64 cópias por modelo; `ps2.rw_instancias(arvore, {})` volta a uma só.

As folhas: se a textura do `.txd` tem partes transparentes (o canal alfa), a engine liga sozinha o "teste de alfa"
do GS nessas partes. O que é transparente não é desenhado (nem tapa o que está atrás), sem precisar ordenar as
folhas. Prova: `RWINSTTEST OK` e `RWALFATEST OK` (lidos da tela).

**Espalhar objetos pela sala (GP2, 16/11/2026):** na 🏠 Cena, **🌱 Espalhar objetos pela sala** põe os objetos da
Produção IA em lugares sorteados pela **semente**: a lista dos objetos (repetir um nome aumenta a chance dele), quantos,
a **distância** mínima entre eles, a **inclinação** máxima e a **faixa de altura** do chão, a distância da **estrada**
do terreno gerado, a **escala** e se o jogador **esbarra** ou passa por dentro (o mato). Cada um assenta pelo chão mais
baixo debaixo da base dele (o raio medido na malha): no morro ele enterra um pouco do lado de cima em vez de flutuar no
de baixo, porque o PS2 só gira o objeto em volta do eixo vertical. Nada cobre as portas, os itens (pelo raio de pegar),
os gatilhos, os spawns da sala, os lugares planos do terreno nem os objetos que já estão nela; o
**Ctrl+Z** tira todos de uma vez. São objetos comuns da cena (o `cena.json` e o `ps2.objeto`): a sala leva até **64**
ao todo, e o que não cabe é avisado. As cópias pelo preço de uma (o `rw_instancias` acima) são só dos modelos
RenderWare; dar o mesmo aos objetos da Produção IA seria mudar a engine (fica para depois do piloto de PS2). Desde
20/11 (GP9), os espalhados vão marcados no `cena.json` (`"espalhado": true`; o arquivo antigo continua valendo):
**♻ Refazer os espalhados** tira só eles e espalha de novo com as regras da tela, e **🧹 Tirar os espalhados** só tira;
os postos à mão ficam. Prova: os testes `Ps2EspalharTests`.

**A conferência do assentamento (GP7, 20/11/2026):** a validação da 🏠 Cena e o build avisam o objeto que flutua (mais
de 15 cm acima do chão mais baixo debaixo da base), o que enterra (o chão do centro mais de 30 cm acima da base) e o que
cobre a frente de uma porta, um item, um gatilho ou um spawn. São avisos, não erros: o vaso pode estar na mesa de
propósito. O objeto que não colide (o tapete, a luminária) não é conferido.

## 56. A sombra do formato do modelo (sombra planar)

```lua
local carro = ps2.rw_modelo("RW/CARRO.DFF", 2, 0, 8)
ps2.rw_sombra(carro, true)        -- a sombra com o formato do carro, achatada no chão
ps2.sombra_luz(0.3, -1, 0.2)      -- para onde a luz vai (o y negativo: de cima para baixo)
```

A engine desenha o modelo de novo, achatado no chão embaixo dele, em preto com 50% de transparência. O chão é o
terreno ou o topo da caixa de colisão que estiver embaixo. Se o modelo tem cópias (`ps2.rw_instancias`), cada cópia
ganha a sua sombra.

A sombra é desenhada em 2 passadas e escurece cada ponto do chão uma vez só. Isso vale mesmo onde as partes do modelo
se sobrepõem e onde duas sombras se cruzam.

Limites:

- na tela de 16 bits (`TELA=16`) vai uma passada só, e onde o modelo se sobrepõe a ele mesmo a sombra fica mais escura
  (DT-107);
- ela não se dobra em degraus: o chão é um plano só, na altura embaixo do modelo;
- a luz quase deitada é levantada, para a sombra não esticar até o infinito.

Cada sombra custa o mesmo que desenhar o modelo duas vezes. Por isso, use em poucos modelos: os carros e os
personagens, e não as árvores da floresta. Prova: `SOMBRAPLANAR OK`.

## 57. Marcas no chão e nas paredes (decals)

```lua
-- o tiro acertou a parede virada para -z em (3, 1.2, 8): um buraco escuro de 15 cm
ps2.decal(3, 1.2, 8,   0, 0, -1,   0.15,   0.1, 0.1, 0.1)
-- sangue no chão, girado
ps2.decal(x, 0, z,   0, 1, 0,   0.6,   0.6, 0, 0,   1.3)
ps2.decals_limpar()   -- apaga todas
```

A ordem é: o ponto (x, y, z), a direção para onde a superfície olha (a normal: (0, 1, 0) no chão), o tamanho em
metros, a cor de 0 a 1 e, se quiser, o giro. A marca é uma mancha redonda de borda suave, colada 1 cm à frente da
superfície.

Cabem 64 marcas; a 65ª apaga a mais antiga. Todas somem na troca de sala. Prova: `DECALTEST OK` (a conta) e
`DECALTELA OK` (o vermelho lido da tela).

## 57b. A lanterna do jogador

```lua
ps2.lanterna(true)                                   -- liga: 5 m, cone de 25 graus, luz amarelada, com o facho no ar
ps2.lanterna(true, 7, 30, 0.9, 0.95, 1.0, false)     -- 7 m, 30 graus, luz fria, só a mancha (sem o facho no ar)
ps2.lanterna(false)                                  -- desliga
if ps2.lanterna_ligada() then ... end
local d, x, y, z = ps2.lanterna_bateu()              -- onde o facho bate (nil: em nada até o alcance)
```

A lanterna sai do peito do jogador, 25 cm à frente do corpo, inclinada 12 graus para baixo, e balança com o passo.
Ela é desenhada por cima da cena, em mistura aditiva (o GS soma a luz ao que já está na tela, sem gravar o Z):

- **O facho no ar (o funil):** um cone claro na mão que some até onde a luz bate.
- **A mancha:** onde o facho bate numa parede, num móvel (as caixas de colisão da sala) ou no chão, uma mancha
  redonda virada para a superfície, do tamanho do cone ali, mais forte de perto.

Como no PS1 com o funil, a lanterna não muda a cor dos vértices do cenário. No desenho pelo ps2gl ela não aparece (como
os decals). Custa 48 vértices por quadro, pelo mesmo caminho dos decals. Prova: `LANTERNATEST OK` (a origem, a batida
na parede e no chão, o tamanho do cone e a mancha colada na parede).

**A sombra que a lanterna projeta (N21, 28/11/2026):** o modelo e o ator (o 1º por quadro) que estão dentro do cone,
entre o peito e onde o facho bate, caem achatados na parede ou no chão dessa batida, como pela luz de um ponto (o
perto da lanterna fica grande), escurecendo 50% uma vez por pixel, pelo caminho da sombra planar (o recorte do EE e as
2 passadas). Sem nada para ligar: vale com a lanterna acesa. A regra 29: só o que está no facho faz sombra; o resto do
mapa não muda de caminho. O ator fora da tela não faz sombra (ele é pulado antes). Prova: `LANTERNASOMBRA OK` (a conta
da luz pontual na parede e no chão, o facho separando o que está na frente do que está depois da parede, do lado e
atrás do peito, e a caixa crescida lida da tela).

## 57c. Chuva, neve, poças e relâmpagos

```lua
ps2.clima("chuva", 0.8, 1.5, 0)          -- chuva forte, o vento de 1,5 m/s para +x
ps2.clima("neve", 0.5)                   -- neve média
ps2.clima("nada")                        -- para
ps2.poca(2, 0, 3, 0.8)                   -- uma poça no chão em (2, 0, 3), de 0,8 m: a chuva respinga nela
ps2.pocas_limpar()
local trovao = ps2.som_id("sons/trovao")
ps2.relampago(1.5, trovao)               -- um relâmpago agora; o trovão 1,5 s depois
ps2.relampagos(8, 20, trovao, 90)        -- um sozinho a cada 8 a 20 s (0 desliga)
```

A chuva cai numa caixa de 12 x 10 x 12 m que acompanha o jogador (o que sai de um lado entra do outro), em até 160
riscos finos virados para a câmera; a neve, em flocos que balançam. O relâmpago pisca a tela por 10 quadros (o item 31
da camada 2D fica com ele enquanto pisca) e o trovão vem depois, como o som de longe. No ps2gl não aparece. A chuva
inteira são 960 vértices por quadro pelo recorte do EE: com a regra do FPS (58 fps), confira o percurso com a chuva
ligada. Prova: `CLIMATEST OK` (a caixa, a quantidade, os riscos de lado, os respingos na poça, o clarão e o trovão no
quadro certo).

## 57d. Efeitos de tela: brilho, vinheta, grão, clarão e corte

```lua
ps2.brilho(0.3)                  -- a opção de brilho do jogo: -1 (mais escuro) a 1 (mais claro); ps2.brilho() lê
ps2.vinheta(0.6)                 -- as bordas escurecidas (0 desliga); ps2.vinheta(0.6, 0.4): o escuro começa mais perto do meio (o raio, 0,2 a 1; padrão 0,55)
ps2.grao(0.4)                    -- o grão de filme (0 desliga)
ps2.clarao(1, 0, 0, 0.5, 15)     -- a tela vermelha que some em 15 quadros (o dano); a cor de 0 a 1, o alfa de 0 a 1
ps2.corte(12)                    -- a tela preta que clareia em 12 quadros (a troca de câmera não pula)
ps2.eco(0.3)                     -- o rastro do quadro anterior misturado ao atual (0 desliga, até 0,5; sem argumento devolve a força)
ps2.gradacao("sepia")            -- a gradação de cor: "hospital", "frio", "sepia" ou "nenhuma"; à mão, ps2.gradacao(gr, gg, gb, sr, sg, sb) (o ganho em 128 avos e a soma)
```

São retângulos de tela inteira do GS, por cima do 3D e da neblina, embaixo do texto e do HUD. Com tudo ligado cabem em
388 qwords do pacote do quadro (já reservados). No ps2gl não aparecem. Prova: `TELAFXTEST OK`.

## 57e. Trocar os botões e o controle solto

```lua
ps2.trocar_botao("x", "circulo")   -- o X do controle passa a valer a bola (e a bola, o X); os nomes do ps2.botao
ps2.botoes_padrao()                -- volta tudo
```

A troca vale para o jogo todo (o `ps2.botao`, o menu e a pausa). Se o controle deixar de responder no meio do jogo, a
pausa abre sozinha (o registro diz `CONTROLESOLTO`). Prova: `REMAPTEST OK` e `PADSOLTOTEST OK`.

## 57f. Sustos, caderno, idiomas e o diário de testes

```lua
-- um susto: o som da porta batendo 1,5 s depois de entrar no porão, com o clarão e o tremor, uma vez no jogo (a marca 900)
ps2.susto{ sala = "porao", entrar = 1.5, som = ps2.som_id("sons/porta_bate"), clarao = true, tremor = 0.6, vibrar = true, marca = 900 }
-- outro, quando o jogador passa pela área do corredor (x0, z0, x1, z1 no chão)
ps2.susto{ sala = "corredor", area = {-1, 4, 1, 6}, tremor = 0.4 }
ps2.sustos_limpar()                                  -- apaga todos

ps2.nota(3, "Diário do pai", "Não abra o porão.")   -- true se é nova
for _, n in ipairs(ps2.notas()) do print(n[1], n[2], n[3]) end
ps2.sala_vista("porao")                              -- true se ele já entrou lá
ps2.caderno_mapa(10, 400, 60, 200, 140)              -- o mapa da sala na camada 2D (itens 10 em diante)
ps2.caderno_mapa(10)                                 -- apaga o mapa
ps2.caderno_salvar()  ps2.caderno_carregar()         -- CADERNO.BIN no cartão

local en = ps2.idioma_tabela("English", { ["Novo jogo"] = "New game", ["Não abra o porão."] = "Do not open the basement." })
ps2.idioma(en)                                       -- o texto, as legendas e os diálogos saem em inglês; ps2.idioma(0) volta
ps2.traduzir("Novo jogo")

ps2.diario("morte", 3)                               -- anota no diário de testes ("lento", "morte", "save", "erro")
ps2.diario_gravar()                                  -- DIARIO.BIN no cartão: os últimos 64 eventos
```

Os sustos de cada sala rearmam ao entrar (os sem marca disparam de novo). O caderno marca sozinho cada sala em que o
jogador entra, e o diário anota a troca de sala. A tradução procura pelo texto em português exato; o que não tem
tradução sai em português. Provas: `SCARETEST OK`, `CADERNOTEST OK`, `LANGTEST OK` e `DIARIOTEST OK`.

## 57g. A rota: o jogo andado a pé no gate

```lua
ROTA = {   -- opcional, no jogo.lua: os pontos que o piloto do gate anda a pé em cada sala
  { sala = "ilha", pontos = { {0, -10}, {8, 4}, {12, 20} }, botao = "x", esperar = 2 },
  { sala = "farol", pontos = { {0, 0}, {0, 6} } },
}
```

Depois do percurso e do robô, o gate junta o `teste/rota.lua`: o piloto vai a pé de ponto em ponto (o direcional, com a
câmera de costas para o alvo), aperta o botão do fim da sala e espera, e mede o FPS de cada segundo andado. Sem a
tabela, anda do meio de cada sala do `PERCURSO` até dois cantos e volta. Cada sala vira uma linha `ROTA SALA` e o fim,
`ROTA FIM passos=…`; o gate reprova se o piloto travar ou se algum segundo ficar abaixo de 58 fps (a regra 5).

## 57h. Fôlego, veneno, zonas de perigo, esconder-se e a barra de vida

```lua
ps2.folego(4)                        -- a corrida cheia dura 4 s (0 = sem fôlego); ps2.folego_valor() -> 0..1, pode_correr
ps2.envenenar(5, 10)                 -- 5 de dano por segundo por 10 s; ps2.curar(); ps2.envenenado()
ps2.zona_perigo(-1, 2, 1, 4, 20, "fogo")   -- a caixa no chão que queima (20/s); "acido" ou "eletrico"; ps2.zonas_perigo_limpar()
ps2.esconder(true)                   -- dentro do armário: o inimigo só vê a menos de 1 m; ps2.escondido()

function quadro(n)
  local dano, tipo = ps2.dano_pendente()   -- o veneno e as zonas somados desde a última leitura (zera)
  if dano > 0 then vida = vida - dano end
  ps2.vida_hud("ecg", vida / 100, 40, 400, 200, 24)   -- "barra", "segmentos", "ecg" ou "orbe"
end
```

O fôlego conta sozinho quando o jogador corre (acima da velocidade de andar): com ele no zero, `folego_valor` diz que não
pode correr até voltar a 30% (o jogo baixa a velocidade com `ps2.velocidade`). A barra de vida usa os itens da camada 2D a
partir do 0 (ou do número dado no 7º argumento) até o 30. Provas: `COMBATETEST OK` e `HUDTEST OK`.

## 57i. Impactos, a fala pelos fonemas, a tensão da música e o game over

```lua
ps2.impacto("sangue", x, 1.2, z)        -- "sangue", "faisca", "poeira", "respingo" ou "labareda"; o 5º argumento é a força (0,5 a 3)
ps2.falante(npc)                        -- quem fala (o ps2.falante de sempre)
local s = ps2.fala("Não abra o porão.") -- a boca mexe pelos fonemas do texto (sem áudio); devolve a duração em segundos
ps2.tensao(10)                          -- um inimigo vivo a menos de 10 m já põe a faixa de combate (o ps2.musica_combate); 0 desliga

-- o game over e os finais são do jogo: a tela vermelha que escurece, o texto e o retorno ao menu
ps2.clarao(0.5, 0, 0, 1, 120)
ps2.texto(3, 230, 200, "VOCÊ MORREU", 200, 40, 40)
```

A fala por fonemas cuida só da boca: o som vai pelo `ps2.som`/`ps2.voz` (ou nenhum). A pilha do EE é medida sozinha: o
registro mostra `PILHA usado ... KB de ... KB` no quadro 600. Provas: `IMPACTOTEST OK`, `FONEMASTEST OK` e `PILHATEST OK`.

**A versão do save** (o porte do H4 do PS1, 08/11): o `ps2.salvar(texto, versao)` grava a versão do jogo no cabeçalho do
`SAVE.BIN` (sem ela, 1). O `continuar(dados, versao)` e o `ps2.carregar()` devolvem o texto e essa versão (0 = um save de
antes da versão). O jogo novo converte o que mudou. A posição de um save de outra versão pode ter ficado dentro de uma
parede que mudou de lugar: o `ps2.lugar_bom(x, z)` a empurra para fora das caixas de colisão da sala, pelo lado mais
perto.

```lua
local VERSAO = 3
function salvar_jogo() ps2.salvar(string.format("sala=%s;x=%.2f;z=%.2f", sala, x, z), VERSAO) end
function continuar(dados, versao)
  -- ... ler sala, x e z dos dados ...
  if versao ~= VERSAO then x, z = ps2.lugar_bom(x, z) end   -- o save de antes não começa dentro da parede
end
```

Prova: `SAVEVERTEST OK` (o cabeçalho volta com a versão, o save de antes lê como 0, o ponto dentro da parede sai e o bom
fica).

## 57j. Corpos com física (o ODE): o que cai, quica, rola, tomba e bate

A física de corpos rígidos do ODE, a mesma biblioteca que o AthenaEnv usa, sem nenhuma mudança no código dela (licença
BSD; `sh tools/ps2_setup/ode.sh` compila e instala no ps2dev, uma vez). Até 32 corpos: esfera, caixa (que gira e tomba) e
cápsula de pé (a pessoa, o barril), com massa, gravidade, quique, atrito, o chão (y = 0 mais a altura do terreno), as
caixas de colisão do mundo como paredes e a batida entre eles. O corpo parado dorme e não custa nada até ser empurrado ou
batido; na pausa, todos param. O corpo não se desenha: o jogo põe o modelo na posição dele a cada quadro.

```lua
local lata = ps2.corpo("esfera", 2, 1.5, 0, 0.12, 0.4)     -- forma, x, y, z, tamanho (o raio), massa (kg)
local caixote = ps2.corpo("caixa", 0, 1, 3, {0.6, 0.5, 0.6}, 8) -- a caixa: os lados x, y, z (um número = cubo)
local barril = ps2.corpo("capsula", 1, 1, 1, {0.3, 0.4}, 20)    -- a cápsula de pé: o raio e a altura do meio
ps2.corpo_material(lata, 0.5, 0.3)                          -- quique e atrito, de 0 a 1 (começam em 0,3 e 0,6)
ps2.corpo_empurrar(lata, 3, 1, 0)                           -- soma a velocidade (m/s): o chute
local x, y, z, giro, dormindo = ps2.corpo_posicao(lata)     -- nil se o corpo não existe
ps2.objeto_mover(modelo_da_lata, x, y, z, giro)             -- o desenho segue o corpo
ps2.corpo_colocar(lata, 2, 1.5, 0)                          -- volta ao lugar, parado
ps2.corpo_apagar(lata)
ps2.corpos_limpar()                                         -- na troca de sala
```

Os limites de agora (DT-492): sem colisão por malha; o terreno entra por uma correção depois do passo; o objeto do jogo
só gira em volta do eixo vertical. O corpo rápido não atravessa a parede: quando um corpo anda mais que um quarto do
próprio tamanho num quadro, o passo é dividido em até 4 (20/11; antes, a 8 m/s a bola entrava 13 cm na parede). Prova:
`FISICATEST OK` (a queda que dorme no chão, a parede que não é atravessada a 7,7, 8 e 10 m/s, a caixa que tomba e fica
de face no chão, o freio pelo atrito, o limite de 32, a memória que volta a zero e o custo de 32 corpos batendo num
passo).

## 57k. O som da água

O mar (`ps2.mar`) toca dois sons sozinho, se o jogo os tiver: `sons/espirro` quando o jogador cai na água (mais alto
quanto mais rápido caiu) e `sons/bolhas` quando ele afunda e depois a cada 3 s debaixo d'água. O sintetizador do Studio
faz os dois (sem licença de ninguém):

```
ps1cli ps2 sons projects_ps2/<Jogo> --efeitos espirro,bolhas
```

Sem esses sons, a água fica só com o efeito na tela (o anel e as gotas).

O que mexe na água pelo script (AQ9 e AQ11): `ps2.mar_jogar(x, z, forca)` abre o anel num ponto (a pedra que cai, até
~2000 de força); `ps2.boia(x, y, z [, lado, densidade, entidade])` põe um bloco que boia (a densidade de 0 a 1 é quanto
da altura fica embaixo; com a entidade, ela anda junto) e devolve o número; `ps2.boia_ler(n)` devolve x, y, z e a
inclinação em x e em z; `ps2.boias_limpar()` tira todas.

O custo do mar no EE (FR1, 20/11/2026): medido no Farol, de 4,6 ms para 2,6 ms por quadro. A conta das ondas e das
cores é por ponto da grade (1089), não por vértice (6144); as manchas da espuma fazem a metade horizontal por linha; o
limiar da espuma soma de 4 em 4. O resultado na tela é o mesmo. Nos builds de teste, a linha `PS2ENGINE:MARTEMPO` mostra
o tempo de cada parte a cada 2 s.

## 58. A pausa

Com o menu ligado (`"menu": true`), o Start no meio do jogo pausa:

- tudo para: o script, os inimigos, o jogador e as portas;
- a tela mostra a última imagem do jogo, desfocada e escurecida, com "PAUSA" escrito;
- no meio gira o item que o script escolheu;
- outro Start volta.

```lua
local chave = ps2.rw_modelo("RW/CHAVE.DFF", 0, -100, 0)   -- longe da sala: só aparece na pausa
ps2.pausa_item(chave)
if ps2.pausado() then ... end
ps2.pausa(false)   -- o Start fica para o jogo (sem o menu, já começa assim)
```

A pausa não abre durante o fade da troca de sala nem com um diálogo aberto.

A pausa desenha pouco: o mundo não é desenhado, só a imagem guardada e o item. A imagem guardada é a pequena do bloom,
de 160x112, por isso o fundo sai desfocado. No desenho pelo ps2gl, o jogo só congela, sem a tela da pausa. Prova:
`PAUSATEST OK` (a lógica), `PAUSATELA OK` (o fundo e o item lidos da tela) e, na rodada do menu do gate, o Start do
roteiro pausa e volta. Na pausa, o **Triângulo** abre o modo foto (seção 60z1).

## 59. Som com posição (som 3D)

```lua
local c = ps2.som3d(2, 10, 0, 5)        -- o som 2 tocando no ponto (10, 0, 5); devolve o canal
ps2.som3d(4, x, y, z, 80, 30)           -- volume 80, ouvido até 30 m (o padrão é 20 m)
ps2.som_mover(c, carro_x, 0, carro_z)   -- o som anda junto com o carro
ps2.doppler(true)                       -- o Doppler: o tom sobe quando o som chega e desce quando vai embora (desligado no começo)
```

O volume e o lado (esquerda ou direita) mudam a cada quadro pela câmera:

- até 1 m o volume é cheio, e ele cai até zero no alcance;
- à direita da tela, o som sai na caixa direita; à esquerda, na esquerda;
- na frente ou atrás, sai nas duas.

Prova: `SOM3DTEST OK` (7 casos da conta) e `SOM3DJOGO OK` (no quadro 130, o lado do som igual ao lado da tela onde o
ponto aparece).

## 60a. O eco da sala (reverb)

```lua
function entrar_sala(nome)
  if nome == "igreja" then ps2.reverb("salao", 50)
  elseif nome == "corredor" then ps2.reverb("sala", 30)
  elseif nome == "esgoto" then ps2.reverb("cano", 60) end
end
```

O reverb é o eco da SPU2 (o chip de som do PS2). Ele vale para todos os sons do jogo e para a voz. Os modos são os da
biblioteca de som do ps2sdk: `sala`, `estudio1`, `estudio2`, `estudio3`, `salao`, `espaco`, `eco`, `atraso` e `cano`.
`desligado` tira o eco.

A profundidade vai de 0 a 100 (o padrão é 40). A troca de sala desliga o eco, e cada sala liga o dela no
`entrar_sala()`.

**O eco automático (item 52b).** Se o `entrar_sala()` não chama o `ps2.reverb`, a engine escolhe sozinha pelo tamanho
da sala: mede a caixa que cabe todas as caixas de colisão (as paredes e os objetos que colidem) e liga `estudio1` até
40 m³, `sala` até 150, `estudio2` até 500, `estudio3` até 1.500, `salao` até 6.000 e `espaco` acima disso (as mesmas
faixas do PS1), na profundidade 40. O registro mostra `REVERBSALA <sala>: reverb automatico ...`. Uma sala ao ar livre
(sem teto) pede `ps2.reverb("desligado", 0)` à mão: a escolha à mão sempre vale mais. Prova: `REVERBAUTO OK`.

**O som atrás da parede (item 52b).** A cada quadro, até 4 sons com lugar (`ps2.som3d` e os pontos de ambiente) lançam
um raio da câmera até eles, contra as caixas de colisão da sala. Com uma parede no meio, o som vai para 40% do volume,
aos poucos (sem estalo); nos pontos de ambiente (misturados pelo processador) ele também fica abafado por um filtro.
O chip de som do PS2 não tem filtro por voz, então os `ps2.som3d` só baixam o volume. O som que está dentro de uma
caixa (o zumbido do gerador) não é abafado por ela. Prova: `OCLUSAOSOM OK`, com o custo de cada raio medido (no Play!: 1,2 µs em média, 16 µs no pior; os 4 do quadro, 65 µs).

O eco usa os últimos 96 KB da memória de som. Por isso os sons do jogo cabem em até ~1,9 MB, e o que passar disso não
é carregado. Prova: `REVERBTEST OK`, com o som do teste tocando enquanto o eco liga e desliga (o `SOMTEST` medido
depois prova que o som seguiu).

## 60b. Falas longas do disco (voz em fluxo)

```lua
ps2.voz("VOZ/NARRA01.VAG")     -- a fala toca enquanto o jogo segue; a música abaixa pela metade
if not ps2.voz_tocando() then ... end
ps2.voz_parar()
```

Ponha os `.VAG` (o formato que a Produção IA gera) na pasta `disco/VOZ/` do projeto. Uma fala longa não cabe na
memória de som, então ela não vai inteira para lá. O jogo lê o arquivo do disco aos pedaços de 8 KB, numa thread
separada, e toca pelo mesmo fluxo da música. Prova: `VOZTEST OK` (a conta e a thread) e, no boot pelo disco,
`VOZDISCO OK` (a voz lida do CD igual ao arquivo inteiro).

## 60c. A boca mexendo com a fala (lip-sync)

```lua
ps2.falante(faroleiro)          -- quem mexe a boca (o "falar" de uma entidade já faz isto sozinho)
ps2.falante("jogador")          -- ou o personagem do jogador (DT-180)
ps2.voz("VOZ/FAROL1.VAG")       -- ou ps2.som(ps2.som_id("faroleiro/fala1"))
local abertura, visema = ps2.boca() -- 0 a 1; 0 fechada, 1 aberta (a), 2 estreita (e, i), 3 redonda (o, u)
```

No build, o Studio analisa cada fala (as da Produção IA e os `.VAG` da pasta `disco/`) e grava uma tabela com 15 passos
por segundo: o quanto a boca abre (pelo volume da fala naquele pedaço) e o formato dela (pela frequência que domina o
pedaço). O PS2 só lê a tabela: na voz do disco, pelo número de amostras que já tocaram (a boca anda junto com o som,
mesmo se o disco atrasar); no som da memória, pelos quadros. O osso da mandíbula do ator de quem fala (o osso com
"mandib", "queixo" ou "jaw" no nome; "Mandíbula" com acento também) gira até 18 graus. Um ator sem esse osso não mexe a
boca, mas o `ps2.boca()` funciona do mesmo jeito (para um script ou, mais tarde, os rostos com morph). Prova: `BOCATEST OK`.

**A boca do jogador e dos personagens feitos no Studio (DT-180).** O personagem humano da 🤖 Criar com IA e o que sai do
🧍 Editor de personagem já vêm com o osso "Mandíbula" (os pesos do queixo nele). O jogador mexe a boca com
`ps2.falante("jogador")`: o Studio acha o osso pelo mesmo nome e grava o número dele com o personagem (no ELF e no pacote do
disco). Um `.glb` que já existe ganha a mandíbula sem ser refeito:

```
ps1cli editor mandibula assets/atores/faroleiro.glb --saida assets/atores/faroleiro_boca.glb
```

Isso só acrescenta o osso (filho da cabeça) e passa os vértices do queixo para ele: a malha, a textura e as animações ficam
iguais, e parada a mandíbula anda junto com a cabeça. Os personagens prontos (Humano, Soldado...) continuam sem ela.
Prova: `BOCAJOGO OK` (o jogador falando: a mandíbula gira, a cabeça fica parada).

## 60d. A paleta das texturas (RGB ou CIELAB)

Na aba ⚙ Projeto, em **Paleta das texturas**, há duas opções:

- **RGB** é a de sempre (o `"paleta": "rgb"` do `ps2projeto.json`).
- **CIELAB + Floyd–Steinberg** (`"paleta": "lab"`) escolhe as 16 ou 256 cores pela distância que o olho vê e espalha
  o erro de cada pixel nos vizinhos. O degradê sai sem faixas: o erro visto de longe cai ~40% no teste.

As duas valem para 4 e 8 bits. Uma textura que já cabe (lado potência de 2 e até 256 cores) vai sem mudança, nas duas.

## 60e. O personagem do jogador no pacote

No jogo do disco, o personagem do jogador (malha, ossos e animações) vai no `ASSETS/PACOTE.BIN` como a entrada
`personagem/jogador`, e não mais dentro do ELF. O Studio faz isso sozinho ao gerar o pacote. O ELF continua com uma cópia
pequena só para os testes. No registro, o `PACOTETEST OK` diz quantos vértices e ossos vieram do pacote.

## 60f. A porta trancada

Uma porta pode ficar trancada até o jogador achar a chave. No script da sala, ponha a marca do mundo como último valor:

```lua
ps2.porta(0, 0, 9, 2, 3, 10, "corredor", 1, 0, 1, 0, 120)  -- trancada pela marca 120
```

Enquanto a marca 120 estiver desligada, a porta não abre. `ps2.porta_trancada()` devolve o número da porta uma vez a cada
vez que o jogador encosta nela, para tocar o som da maçaneta ou abrir o diálogo da chave. Quando o jogador pega a chave,
`ps2.marca(120, true)` destranca, e isso vai junto no save (as marcas do cartão).

### A folha da porta que gira e o cadeado (M7, 08/11/2026)

A porta pode ter uma folha de verdade: um objeto que gira 90 graus em volta da dobradiça enquanto a tela escurece na
troca de sala. Ponha o objeto (sem colisão) e, logo depois da porta, ligue os dois:

```lua
local folha = ps2.objeto("porta_madeira", 1, 0, 9.5, 0, 1, false)
ps2.porta(0, 0, 9, 2, 3, 10, "corredor", 1, 0, 1, 0, 120)
ps2.porta_modelo(folha, -1, 1)  -- a dobradiça na ponta do começo do lado comprido; 1 ou -1 = o lado em que abre
```

A dobradiça é achada pela malha (a mesma regra do PS1): a ponta do lado mais comprido, no meio da grossura. Na 🏠 Cena,
escolha o objeto e toque em **🚪 Folha da porta**; as caixas "Dobradiça na outra ponta" e "Abre para o outro lado"
trocam a ponta e o sentido.

O cadeado (o do PS1) é um gatilho de área com o botão: **🔐 Cadeado** põe um na porta escolhida. Dentro da área aparece
"X  USAR"; apertando, ele confere as chaves (os números dos itens, até 4). Faltando uma, mostra a mensagem de faltar
chave; com todas, liga a marca da porta (a porta destranca), some com as chaves se for para gastar e mostra a de aberto.
Qualquer gatilho pode ter o botão: aí ele acontece ao apertar dentro da área (com o aviso "X  EXAMINAR"), e não ao
entrar.

## 60g. Efeitos sonoros sintetizados

Em 🔊 Som → 💥 Efeitos e ambiente, escolha um efeito (passos, tiro, item, porta, dano, pulo, moeda, explosão,
impacto, laser e os do menu) e toque em **➕ Pôr no jogo**. O Studio faz o som sozinho (sem amostra de terceiros, sem
licença) e grava `assets/sons/<nome>.vag` a 22050 Hz. Um `.vag` seu nessa pasta também entra. No script:

```lua
ps2.som(ps2.som_id("sons/pulo"))
```

`ps2.som_id` acha o número de qualquer som pelo nome (também as falas da Produção IA: `"objeto/fala"`).

## 60h. Sprites 2D no mundo (estilo Doom)

Um sprite é um desenho plano que sempre olha para a câmera. Crie uma pasta por sprite em `assets/sprites/<nome>/` com
os quadros em PNG (em ordem de nome; o transparente do PNG recorta o fundo). O `sprite.json` da pasta é opcional:

```json
{ "altura": 1.8, "fps": 8, "modo": "cilindrico" }
```

- `altura`: em metros (a largura segue a proporção do quadro);
- `fps`: quadros por segundo (0 = parado);
- `modo`: `"cilindrico"` (gira só em volta do eixo Y: fica em pé mesmo com a câmera de cima) ou `"esferico"` (de frente
  para a tela).

O Studio junta os quadros num atlas de 8 bits (até 256x256). No script da sala:

```lua
local z = ps2.sprite("zumbi", 2, 0, -5)   -- o pé em x, y, z
ps2.sprite_animar(z, 0, 4, 8)             -- quadros 0 a 3, 8 por segundo
ps2.sprite_mover(z, 2, 0, -4)
ps2.sprite_quadro(z, 2)                   -- para no quadro 2
ps2.sprite_modo(z, "esferico")            -- vira também para cima e para baixo (o padrão é "cilindrico": só gira em Y)
ps2.sprite_frente(z, 90)                  -- para onde ele olha (0 = +Z, 90 = +X): num atlas de 8 direções, a direção desenhada vem daí
ps2.sprite_apagar(z)
```

Um sprite feito de um modelo 3D pelo `ps1cli sprite render3d` (ou pela aba Sprites) traz as 8 direções de cada animação num
atlas só (`"direcoes": 8` no `sprite.json`, DT-340): o jogo escolhe a direção pelo ângulo entre a câmera e a frente do
sprite, como os inimigos do Doom; `ps2.sprite_quadro` e `ps2.sprite_animar` contam os quadros de uma direção.

O sprite usa o teste de profundidade do GS: uma parede na frente esconde ele, e ele esconde o que está atrás. O fundo
transparente não tapa nada. Os sprites somem na troca de sala. Até 8 atlas e 64 sprites ao mesmo tempo. No desenho
ps2gl eles não aparecem.

## 60o. Os spawns (onde e quando os inimigos aparecem)

Na janela de PS2 do Studio, aba **👾 Spawns**: cada ponto tem a sala, o tipo (mob, npc ou chefe), a posição e o giro, e a
regra. Na vista de cima, arraste o ponto para mover; a roda do mouse sobre ele gira 15°.

- **Gatilho:** `entrar` (assim que a sala abre), `perto` (o jogador chegou a tantos metros) ou `onda` (depois que o
  spawn com o nome dado acabou: criou o total e todos morreram).
- **Ao mesmo tempo** (1 a 8) e **total** (0 = sem fim).
- **Renascer:** `sempre` (um morto volta depois da recarga; 60 quadros = 1 s) ou `uma_vez` (quando o último morre, uma
  marca do mundo liga e ele não volta mais, nem depois de salvar e carregar). Sem marca escolhida, o Studio usa as de
  32767 para baixo: não use essas no seu script.

O 💾 grava o `spawns.json`; na compilação ele vira a `function spawns_sala(nome)` no fim do script, que o jogo chama
depois do `entrar_sala`. Com erro (por exemplo, uma onda que depende de um nome que não existe), os spawns não entram
e a compilação avisa. Os limites são os da engine: 32 spawns por sala e 64 entidades; acima de 20 vivas ao mesmo tempo o
registro avisa (pesa no EE e na VU1).

No Lua, direto:

```lua
function entrar_sala(nome)
  if nome == "patio" then
    local guardas = ps2.spawn("mob", 4, 0, 6, { maximo = 2, total = 4, recarga = 180 })
    ps2.spawn("chefe", 0, 0, 12, { gatilho = "onda", depois = guardas, renascer = "uma_vez", total = 1, marca = 120 })
    ps2.spawn("npc", -3, 0, 2, { gatilho = "perto", distancia = 4 })
  end
end
local criados, vivos, acabou = ps2.spawn_info(1)
```

Os spawns são da sala: somem na troca, junto com as entidades. Prova: `SPAWNTEST OK` (E110 no teste do console).

**As fichas (MJ9, sem C novo por jogo).** O `fichas.json` do projeto guarda os inimigos, as armas, os itens e o
controlador do jogador:

```json
{ "inimigos": { "zumbi": { "tipo": "mob", "hp": 7, "visao": 9, "alcance": 1.2, "velocidade": 0.03, "ataque": 50, "ator": "zumbi" } },
  "armas": { "pistola": { "dano": 2, "pente": 12, "municao": "balas" } },
  "itens": { "balas": { "nome": "Balas 9 mm", "max": 60 } },
  "jogador": { "velocidade": 4.5, "folego": 5, "degrau": 0.3 } }
```

- **O inimigo:** o ponto do `spawns.json` com `"ficha": "zumbi"` pega da ficha o que ele deixa em 0 ou vazio.
- **As armas e os itens:** têm os campos que o jogo quiser e chegam ao Lua na tabela `FICHAS`
  (`FICHAS.armas.pistola.dano`).
- **O jogador:** o build liga a velocidade, o fôlego e o degrau no `iniciar()`.

Prova: no PCSX2, o zumbi só pela ficha saiu com 7 de vida e perseguindo.

## 60p. Os objetos onde você quiser

Os objetos do projeto (os importados, os da 🤖 Criar com IA e os do 📐 Criar e otimizar) entram no jogo numa fila de teste na frente do
cubo. Para montar as salas, ponha cada um no lugar pelo Lua:

```lua
function entrar_sala(nome)
  if nome == "sala" then
    ps2.objeto("mesa", 0, 0, 3)                      -- o nome do objeto (assets/ia/mesa) ou o número dele
    for i = 0, 3 do
      ps2.objeto("cadeira", -1.5 + i, 0, 2.2, 3.14)  -- o mesmo modelo quantas vezes quiser, virado 180 graus
    end
    ps2.objeto("tapete", 0, 0.01, 3, 0, 1.5, false)  -- uma vez e meia o tamanho; false = o jogador passa por cima
  end
end
```

- O giro é em radianos, em volta do eixo vertical (0 = olhando para +Z, como o jogador). A escala 1 é o tamanho do
  modelo.
- `ps2.objeto` devolve o número do objeto: `ps2.objeto_mover(n, x, y, z [, giro])`, `ps2.objeto_esconder(n [, esconder])`
- `ps2.soltar_membro(osso)` (F60): o membro do jogador importado (o osso, o mesmo número do `ps2.osso_ponto`, e os que descem dele) some e vira um pedaço que sai da junta e para no chão; `ps2.soltar_membro(-1)` volta o corpo inteiro; devolve os triângulos escondidos (0 = a raiz ou sem personagem importado).
- `ps2.quebrar(n [, vidro])` (F59): o objeto quebra: some do desenho e das caixas e vira 8 cacos na cor média dele, que caem, quicam e param no chão de onde ele estava (o vidro some em 5 s); devolve os cacos. Desenhados com as partículas (no ps2gl não aparecem).
  e `ps2.reflexo(n, força)` usam esse número. `ps2.modelos()` dá a lista dos nomes.
- Quando o primeiro objeto entra, a fila, o chão de xadrez e o cubo do mundo de teste somem (o terreno fica). Na troca de
  sala os objetos somem, como as entidades.
- **Transparência (HE4):** no `objeto.json` do objeto (`assets/ia/<nome>/objeto.json`), `"transparencia": "recorte"`
  faz o pixel com alfa abaixo da metade virar buraco (folhas, grades, cerca de arame) e `"transparencia": "mistura"` mistura
  pelo alfa da imagem (vidro, água parada, fumaça): o objeto vai depois de todo o opaco, do mais longe para o mais perto,
  sem gravar o Z. A textura tem de ser quadrada, com lado potência de 2 até 256 e até 256 cores (senão fica opaca, com aviso).
- A caixa em volta de cada objeto bloqueia o jogador (menos os com `false`). O objeto feito pela **📐 Planta baixa**
  colide parede por parede (o `colisao.json` que a aba grava junto): a sala inteira num objeto só não vira um bloco
  maciço, e o jogador entra pelos vãos das portas.
- **Paredes invisíveis:** `ps2.parede(x0, y0, z0, x1, y1, z1)` põe uma caixa de colisão sem desenho (os cantos em
  qualquer ordem; devolve o número ou `nil`), para fechar a borda do mapa ou o que o modelo não fecha. Até 48 por sala;
  somem na troca de sala, ou com `ps2.paredes_limpar()`. Ex.: `ps2.parede(-40, 0, -40, 40, 5, -39.5)` fecha o sul.
- A textura de cada modelo sobe uma vez, e as cópias usam a mesma.
- O mesmo limite de antes: 64 objetos e 30 mil vértices somados; o que passar fica de fora e o registro avisa.
- Mover é para mudar de lugar, não para animar: cada mudança refaz a luz e os LODs de todos os objetos no quadro
  seguinte. Para o que se mexe o tempo todo, use as entidades.

Prova: `OBJETOTEST OK` (duas cópias, uma girada e dobrada, com o vértice no lugar, a mesma textura, a colisão de uma
só, esconder, mover, limpar e a volta ao mundo de teste) e `PAREDETEST OK` (a parede nas caixas do jogador e na octree,
a sem volume recusada, o limpar da sala e as caixas de um modelo giradas e no lugar).

**Montando vendo (aba 🏠 Cena):** na janela de PS2 do Studio, crie as salas, escolha um objeto do projeto e use
**➕ Pôr na sala**. No viewport: clique para escolher; **G** move, **R** gira, **S** muda o tamanho, **X/Y/Z** prendem
num eixo e **Shift+Tab** liga o encaixe (as paredes se juntam e as guias aparecem). **🚶 Passa / bloqueia** troca a
colisão do selecionado. As portas têm a caixa, o destino, o ponto de chegada e a marca que tranca. O 💾 grava o
`cena.json`; na compilação ele vira a `function cena_sala(nome)` no fim do script, que o jogo chama na troca de sala
**antes** do seu `entrar_sala` (no seu, ponha o que é de lógica: diálogos, música, reverb). O PS2 só gira em volta do
eixo vertical: o giro em outros eixos é avisado e não vai para o jogo.

**O orçamento da sala** fica embaixo, refeito a cada mudança, contra os limites reais da engine: os vértices dos
objetos postos (até 30 mil somados), quantos objetos (64), a RAM deles (~80 bytes por vértice), a VRAM das texturas (do
jogo inteiro: todas sobem no começo; até 1,8 MB), as entidades dos spawns da sala (64; acima de 20 avisa o custo), as
lâmpadas (16) e as portas (16). ⚠ = perto do limite (mais de 80%); ✖ = passou (o que sobrar fica de fora no jogo).
A linha **sobra da VRAM** compara as texturas com o que sobra depois das telas, pela tela do projeto: ~736 KB na de 32
bits e ~2,4 MB na de 16. Passando, nada some: o que não cabe vai pelo anel de texturas (mais lento). A fonte do texto
pega o lugar dela antes das texturas, então o texto nunca fica sem VRAM.

## 60x. O jogo de demonstração (O Farol da Ilha Cinza)

Em `projects_ps2/OFarolDaIlhaCinza` está um jogo pronto, curto (10 a 15 minutos), feito só com o que este guia ensina:
a intro em vídeo, o menu, a cinemática de abertura, a ilha com terreno e água, a casa, o porão com o chefe, o farol, a
cinemática final e os créditos. Leia o `ROTEIRO.md` dele e o `scripts/jogo.lua` (comentado) para ver como as peças se
juntam. Para jogar no Play!:

```bash
ps1cli ps2 run projects_ps2/OFarolDaIlhaCinza
```

Truques que ele usa e que servem para qualquer jogo:

- **Ver uma tela sem estar na TV:** `ps2.foto("nome")` grava a tela daquele quadro em `host:nome.ppm` (no PC).
- **O título da engine no alto:** `ps2.texto(0, 0, 0, "")` apaga; o placar dos autotestes (linhas 4 a 6) também sai
  com `ps2.texto(l, 0, 0, "")`.
- **O HUD some nas cenas:** apague a linha do objetivo e a barra antes de `cinematica_tocar` e ponha de volta no
  `cinematica_fim` (ou no `entrar_sala`, se `ps2.cinematica_tocando()` for falso).
- **A direção ao entrar:** o último número do `ps2.porta` e do `ps2.ir_para` é o giro: 0 olha para −Z e 3,1416 para +Z.
- **A memória:** o registro mostra o heap livre a cada sala (`SALA ... heap livre N KB`). A primeira sala do jogo deve
  ser a maior: o espaço dos objetos dela fica guardado para as outras.

## 60y. O FPS e o percurso (a regra de teste)

Nos builds de teste (o `ps1cli ps2 run`, o gate e a ISO de teste do console) o canto de cima da tela mostra
**FPS 60  17 ms**: os quadros do último segundo e o pior quadro dele, medidos pelo relógio do EE. Verde com 58 ou mais,
amarelo abaixo disso e vermelho abaixo de 45. A ISO final do jogo (`ps1cli ps2 iso`) vai sem ele. No Lua,
`ps2.fps()` devolve os três números e `ps2.fps_mostrar(false)` tira da tela.

**O medidor por parte do quadro** (MJ10): **L1 + R1 + Start** (ou `ps2.medidor(true)` no Lua) põe embaixo da tela a
linha `DES 4.1 SKIN 1.2 IA 0.3 LUA 0.8 SOM 0.1`: o tempo do EE por quadro, em ms, na média de 30 quadros. **DES** é a
montagem do desenho (sem o skin), **SKIN** os ossos e o skin do jogador e dos atores, **IA** as entidades, **LUA** o
`quadro()` do script e **SOM** a música, os sons 3D e o ambiente. O tempo da VU1 e do GS fica nas barras do Doutor
(L1 + R1 + Select). `ps2.medidor()` devolve os cinco números; `ps2.medidor(false)` tira da tela.

**A regra:** todo jogo declara as salas para o teste andar medindo, no `jogo.lua`:

```lua
PERCURSO = {
  marcas = { 6 },                 -- as marcas ligadas antes (ex.: a abertura já vista)
  -- marcas só de uma sala: o percurso liga e recarrega a sala, e o jogo a monta de outro jeito. Ex.: a ilha do Farol
  -- com a luz acesa, para medir o FPS com o facho girando: { sala = "ilha", marcas = { 5 }, x0 = -20, ... }
  { sala = "ilha", x0 = -30, x1 = 30, z0 = -30, z1 = 30, passo = 10, y = 4 },
  { sala = "casa", x0 = 197.6, x1 = 202.4, z0 = -2.4, z1 = 2.4, passo = 2.4, y = 0.5 },
}
```

O gate junta o `engines/ps2/modelo3d/teste/percurso.lua` no fim do script: depois dos autotestes, ele leva o jogador
a cada ponto da grade, vira a câmera para os dois lados e mede. Cada ponto tem de ficar com **58 fps ou mais e nenhum
quadro acima de 20 ms**; um ponto que cai numa porta é pulado (e anotado). Ponha a área de cada sala por dentro das
paredes e escolha marcas que deixem os inimigos na sala (a medida mais pesada).

**Quando o FPS cai**, cada linha do percurso mostra também os tempos do Doutor no ponto (`ee`, `dma`, `vu1`, `gs`, em
microssegundos; no Lua, `ps2.tempos()`). O que passou de 16 667 us é o gargalo. O 5º valor do `ps2.tempos()` (HT5) são
as trocas de textura (TEX0) do último quadro nos lotes da VU1; a linha `PERCURSO_CARGA` mostra o maior. Com o **quadro em paralelo** (DT-303,
o `SOBREPOR=sim` do make, só com a VU1; **o padrão é `nao`**, o laço em série), o EE monta o quadro seguinte enquanto o
DMA, a VU1 e o GS desenham este: o quadro custa o maior dos dois, e não a soma. Ele fica desligado por padrão porque o
Play! do gate desenha dentro do próprio envio: lá não há o que ganhar (o EE do Farol é o mesmo com e sem, 9,3 ms em média)
e a ordem nova do laço deixou 2 quadros de 33 ms no percurso (21/10); o ganho só se mede no console (DT-94). O `ps2.sobrepor([zerar])` devolve o relatório (quantos quadros, quantos já
tinham o desenho pronto quando o EE chegou, a espera do fim e os lugares do código que pararam o quadro antes da hora); o
percurso anota no fim a linha `PERCURSO_SOBREPOR`. Com ele, o `dma`, `vu1` e `gs` contam até o EE chegar ao fim do quadro
(o teto, não a medida):

- **EE alto com a câmera perto de objetos grandes:** ponha `"recorte": "vu1"` no `ps2projeto.json` (o objeto que
  cruza a borda da tela é cortado na VU1, não no EE). No Farol, isso levou a ilha de 16 ms de EE para a folga;
- **EE alto com a câmera colada no jogador ou num ator** (o braço da câmera encurtado pela parede): ponha
  `"skinNaBorda": "vu1"` (aba ⚙ Projeto, **Personagem cortado pela borda da tela**). Sem ele, o personagem com esqueleto
  cuja caixa cruza a borda passa pelo EE (o skin, a luz e o recorte exato: com 4.500 triângulos, mais de 30 ms); com ele, o
  skin fica na VU1 e só somem os triângulos com um vértice atrás da câmera, mais perto que o plano próximo (1 m) ou fora da
  faixa do GS (DT-130; o Farol caiu de 21 fps para 60 nesses pontos). A 3ª opção, **`"skinNaBorda": "vu1recorte"`**
  (DT-300, 21/10; na aba, **VU1 com recorte**), corta esses triângulos na VU1 (a entrada `SkinRecorte`, conferida contra
  o EE pelo `SKINRECORTEVU`) em vez de apagar: a imagem fica certa, mas a VU1 trabalha bem mais (no Farol, um ator de
  2.000 triângulos na borda levou a VU1 de 12 a 18,6 ms, abaixo dos 60 fps), por isso o Farol fica no `"vu1"`. O morph e a
  luz em faixas seguem pelo jeito do `"vu1"`; o registro anota `SKINRECORTE` na 1ª vez. Se ainda faltar, a VU1 é o limite: menos triângulos no
  personagem (o `ps1cli ia rig ... --triangulos 2000` refaz o personagem da IA; o jogador do Farol tem 1.400 e o companheiro, o corpo dos outros jogadores, 300);
- **o que está longe:** a engine já não desenha o que está inteiro além do fim da `ps2.neblina` (lá tudo sai na cor
  dela); por isso, em sala fechada, use uma neblina que termine logo depois das paredes. No Farol, o terreno da ilha
  aparecia atrás das paredes das salas e custava ~15 ms do EE; com o corte, as salas ficaram em 5 a 8 ms;
- **GS alto:** menos camadas de tela cheia (bloom, profundidade de campo) ou texturas menores.

**O pacote do quadro (`"pacoteKb"`, DT-143).** O EE monta cada quadro num pacote, e a engine guarda 2 (um vai para o GS
enquanto o outro é montado). Sem o `"pacoteKb"` cada um tem o pior caso de todos os limites (~5 MB, 10 MB do heap). O
registro mostra quanto o jogo usa: as linhas `PACOTEPICO` (a última é o pico até ali; o gate anda por todas as salas com o
percurso e o robô). Ponha o `"pacoteKb"` no pico com folga (no mínimo 1024; na aba ⚙ Projeto, **Pacote do quadro**) e o
resto do heap fica para o jogo. O Farol usa no máximo ~400 KB e tem `"pacoteKb": 2048`. Um quadro que passar não
estoura a memória: o que não cabe fica de fora da tela e o registro avisa (`PACOTECHEIO`); o gate reprova o Farol se isso
acontecer.

**A cadeia da VU1 (`"pacoteVu1Kb"`, HE12, 21/11).** Com o desenho `vu1`, os lotes de cada objeto vão numa cadeia da VIF1
à parte, também em 2 pacotes. Sem o `"pacoteVu1Kb"` cada um tem 24.000 qwords (375 KB), o bastante para o Farol. Um mapa
com muitos objetos passa disso: o registro avisa `VU1CHEIO` e os lotes que não cabem ficam de fora da tela (o jogo não
trava). As linhas `VU1PICO` mostram o pico; ponha o `"pacoteVu1Kb"` nele com folga (de 375 a 2048). O vagão do porte do
HL2, com 60 objetos e 29 mil vértices, pede 518 KB e usa `"pacoteVu1Kb": 768`. Num mapa grande, ponha também o
`"pacoteKb"`: sem ele os 2 pacotes do mundo levam ~10 MB do heap, e com 60 objetos carregados o heap acaba.

**Mais de 64 objetos (`"modelosMax"`, HE2, 22/11).** O jogo aceita 64 objetos; o `"modelosMax"` sobe isso (de 64 a 512).
Serve ao mapa cortado em pedaços pequenos (cada material em células de alguns metros), que a engine tira da tela um a
um quando estão fora da câmera ou além da neblina. A soma dos vértices de todos os objetos segue em 30 mil. Objetos com
a mesma textura (o mesmo material em várias células) a sobem uma vez só para a VRAM (o `TEXTEST` do registro conta as
repetidas) e, no build normal, a guardam uma vez na RAM; no pacote do disco cada objeto ainda leva a sua cópia. Num lugar pequeno, onde tudo está perto da câmera, cortar demais custa EE (cada objeto a mais).

**Os objetos por sala (`"pacoteSalaKb"` e `"vramSalaKb"`, HE2 etapa 2, 22/11).** Num mapa grande demais para a RAM, o
build do disco pode ler os objetos de cada sala na hora de entrar nela. Com `"pacoteSalaKb": 4096` (de 256 a 12.288),
o jogo lê no começo só o índice do `PACOTE.BIN`, os sons e o personagem; cada `ps2.objeto` do `entrar_sala` lê aquele
objeto do disco para uma região fixa da RAM desse tamanho, e a textura dele sobe para uma região fixa da VRAM de
`"vramSalaKb"` (padrão 512, múltiplo de 32). Na troca de sala as duas regiões voltam ao zero, sem sobra. O limite de 30
mil vértices passa a valer por sala, não pelo jogo inteiro. A linha `PACOTESALA` do registro mostra, a cada sala, os
objetos lidos, a RAM e a VRAM usadas (e o pico) e os lotes prontos aceitos; uma textura sem lugar ou um objeto que não
coube reprova a linha. Medida no porte do HL2: o vagão com 159 objetos usa 3,1 MB de RAM e 600 KB de VRAM. Ponha o
`"pacoteSalaKb"` um pouco acima do maior pico e o `"vramSalaKb"` acima do maior pico da VRAM; a RAM que sobra para o
resto do jogo cai na mesma medida (o `heap livre` da linha `SALA`). Só no desenho vu1 ou ee, e só no build do disco.

**Vários personagens iguais (`"personagensNaTela"`).** Um jogo com várias cópias do mesmo ator juntas (um jogo de luta
com 4 lutadores do mesmo corpo) põe quantas no `"personagensNaTela"` (aba ⚙ Projeto, **Personagens iguais na tela**; 0 = 1).
O pacote nunca fica abaixo do que o jogador e essas cópias de cada tipo de ator pedem passando inteiros pelo recorte do EE;
a linha `PACOTE` do registro mostra a conta (os tipos, as cópias e os vértices).


**O robô de QA (item 52a).** Depois do percurso, o gate junta também o `engines/ps2/modelo3d/teste/robo.lua`: nos
mesmos pontos, o robô anda um quadrado (frente, direita, trás e esquerda, apertando o direcional como o controle) e, a
cada quadro, confere o jogador contra as caixas da sala: **não atravessou** nenhuma, **não ficou dentro** de uma e **não
caiu do mapa** (1 m abaixo do chão). Em cada sala confere também as entidades vivas (nenhuma dentro de uma caixa) e
entra em cada porta destrancada (ela tem de levar para o destino). Qualquer falha reprova o gate. As linhas do robô
ficam em `cache/robo_qa.txt` do projeto, e a aba 🗺 Mundo → 🏠 Cena desenha o **mapa de calor** (o quadro "🤖 Robô de
QA"): verde = 60 fps com folga, amarelo = o EE acima de 80% do quadro, vermelho = um quadro acima de 20 ms ou uma
falha de colisão.
## 60z. A câmera que segue: o amortecimento, o olhar adiante, o braço e o tremor (item 52d)

Não há função nova no Lua: tudo vem do movimento. Prova no gate `ps2`: `MISTURATEST OK` (os pesos certos e somando 1;
andando e parando, os pesos chegam ao clipe puro e misturam no meio; com um peso só, a pose do clipe é a de antes, bit a
bit; meio a meio, a média; em curva inclina até 8 graus para o lado certo e volta a 0) e o `ATORTEST OK` com a troca
suave conferida. Custo: até 3 clipes por quadro em vez de 1 (os ossos, não os vértices); o percurso do Farol mede.
- **Parado, andar e correr:** a velocidade do jogador no espaço do corpo é suavizada, e os pesos saem dela: parado até
  andar (3 m/s), andar até correr (o dobro). O jogador anda a 3 m/s; para correr, o jogo troca a velocidade com
  `ps2.velocidade(v)` (de 0 a 6 m/s; DT-193). Exemplo, correr segurando o quadrado:
  `ps2.velocidade(ps2.botao("quadrado") and 6 or 3)` no `quadro()`. A 4,5 m/s a mistura fica meio andar e meio correr;
  a 6, o correr puro.
- **Os lados e a mira:** `ps2.mirar(true)` trava o corpo virado para onde a câmera olha (ou `ps2.mirar(true, giro)`, para
  um giro fixo em radianos; 0 = +Z); andando para o lado, a mistura vai para os clipes "lado esquerdo" e "lado direito"
  (sem eles, o andar fica com tudo); para trás, o corpo continua de frente para a mira. `ps2.mirar(false)` volta o
  corpo para onde ele anda (DT-193).
- **Quais clipes:** sem escolha, o jogo acha o "correr" pelo nome ("correr" ou "run") e os lados por "lado esquerdo"/
  "left" e "lado direito"/"right". Na aba 🧱 Modelos 3D (🧍 Jogador → Clipes da mistura) dá para escolher o clipe de cada
  um entre os do personagem, ou "nenhum"; a escolha fica no `"mistura"` do `ps2projeto.json` e vai para o jogo no build
  (também no do disco).
- O parado toca no tempo dele; os outros, na mesma fase do passo (os pés não trocam de lado na mistura).
- **A inclinação:** nas curvas o corpo inteiro inclina para dentro, a partir dos pés (θ = velocidade × giro ÷ g, até
  8 graus), e volta a 0 em linha reta. No personagem importado, o IK dos pés vem depois e põe os pés no chão.
- **Os inimigos e NPCs (atores):** na troca de estado (de patrulhar para perseguir, de andar para atacar), o clipe de
  antes some aos poucos em 0,2 s em vez de trocar de uma vez. A cena cinematográfica (`Ent_MudarEstado`) troca na hora.
O personagem do jogador não pula mais de uma pose para outra: os clipes se misturam pela velocidade e pela direção (o
"blend space 2D").
## 60z2. A mistura de animações e a inclinação nas curvas (item 52d)
A câmera solta vai até 12 m do jogador e fica 30 cm acima do chão. Nada do jogo anda no modo foto: ao voltar, o jogador,
o personagem, a câmera do jogo e as entidades estão exatamente como estavam. `ps2.modo_foto(false)` tira o modo foto
(ligado por padrão). Provas no gate `ps2`: `FOTOTEST OK` (a lógica dos botões e os limites da câmera solta) e, na rodada
do menu, o roteiro abre a pausa, entra no modo foto, anda e vira, volta e fecha: `FOTOJOGO OK` (a câmera andou, o HUD
não foi desenhado e o jogo voltou igual, conferido byte a byte).
| Botão | O que faz |
|---|---|
| Direcional | Anda para a frente, para trás e para os lados |
| L1 / R1 | Vira para a esquerda / direita |
| L2 / R2 | Desce / sobe |
| Quadrado / Círculo | Olha para cima / para baixo |
| Triângulo | Volta para a pausa |
| Start | Volta para o jogo |
Na pausa, o **Triângulo** abre o modo foto: o mundo aparece de novo, parado, sem o HUD (os textos, a camada 2D, o
diálogo; o FPS dos builds de teste fica), e a câmera fica solta:
## 60z1. O modo foto (item 52d)
Custo: o braço confere as caixas da sala (até 72) com uma conta por caixa; o tremor e o amortecimento são umas poucas
contas por quadro. Provas no gate `ps2`: `SUAVETEST OK` (o amortecimento desliza e chega, o olhar adiante fica 1,5 m à
frente a 3 m/s com 0,5 s, a troca de sala não desliza, o tremor para no máximo, treme e volta a 0 em 1 s e então a
câmera é exata) e `BRACOTEST OK` (numa sala de 4 paredes, de 5 pontos e em 36 giros, a câmera nunca fica do outro lado
de uma parede nem fora da sala; sem parede no caminho nada muda; desligado nada muda). O Farol liga os três.
- **O amortecimento** (`ps2.camera_suave(a, ...)`, de 0 a 0,95): a câmera corre atrás do jogador em vez de ficar presa
  nele. O número é quanto do caminho fica para o próximo quadro: 0 = presa (como antes), 0,85 = bem macia. O
  enquadramento não muda (a mesma altura, distância e inclinação); só o ponto que ela segue.
- **O olhar adiante** (`ps2.camera_suave(a, segundos)`, até 1,5): a câmera vai à frente do jogador pela velocidade dele
  (no máximo 2,5 m), para mostrar mais do caminho. `ps2.camera_suave()` sem nada desliga os dois.
- Uma troca de sala (um salto de mais de 5 m) não desliza: a câmera vai junto.
- **O braço que encosta na parede** (`ps2.camera_parede(true)`): entre o jogador (1,5 m acima dos pés) e a câmera, a
  primeira caixa do mundo que o braço cruza (as paredes do `ps2.parede`, os objetos que colidem, o cubo) encurta o braço
  na hora, 20 cm antes dela; quando a parede sai do caminho, ele volta a crescer aos poucos (5% por quadro). A câmera
  continua virada para o jogador. O terreno já era tratado (a câmera sobe acima do chão, DT-110).
- **O tremor por "trauma"** (`ps2.tremor(quanto)`, de 0 a 1): cada chamada soma trauma (até 1), que cai sozinho 1 por
  segundo. O tremor é o trauma ao quadrado (os golpes fracos quase não tremem) e mexe o giro, a inclinação, o rolar e a
  altura da câmera em ritmos diferentes. Sem trauma, a câmera é a exata. `ps2.tremor()` sem número só devolve o trauma
  de agora. Use no golpe do inimigo, na explosão, no trovão.
```lua
ps2.camera_suave(0.85, 0.4)   -- amortecimento e olhar adiante
ps2.camera_parede(true)       -- o braço encosta na parede
ps2.tremor(0.6)               -- um golpe: a tela treme e para sozinha
```
A câmera de seguir (a de sempre, atrás do jogador) ganhou quatro coisas. **Todas vêm desligadas**: o jogo que não pede
continua com a câmera de antes, exatamente igual.

## 60w. Gravar e repetir uma partida (a fita)

A fita grava o controle de cada quadro de uma partida e depois repete a mesma partida sozinha, conferindo se o jogo
chegou ao mesmo estado. Serve para achar o que mudou depois de mexer no jogo (a partida repetida chega a outro lugar?)
e para medir o mesmo trecho de novo. É como a fita do PS1.

Na janela do PS2, aba ▶ Jogar:

1. **⏺ Gravar partida (Play!)**: compila o build de gravação e abre o Play!. Jogue a partir do começo; para parar,
   segure **Select + Start por 2 s** (ou o jogo chama `ps2.fita_parar()`, no fim de uma fase, por exemplo). A fita vai
   para `fitas/partida_AAAAMMDD_HHMMSS.fita2` do projeto;
2. **🔁 Repetir a última fita**: compila o build de repetição e roda a fita no Play! sem ninguém: no fim, o
   `REPLAYTEST OK` diz que o jogador, a câmera, a sala e as entidades chegaram iguais ao gravado. Um `FAIL` mostra o
   quadro e os dois resumos.

Pela linha de comando: `ps1cli ps2 fita gravar [projeto]` e `ps1cli ps2 fita repetir [projeto] [--fita arquivo.fita2]`.

O que precisa para a partida repetir igual:

- o mesmo jogo (o mesmo build e o mesmo script) e o começo do jogo (a fita sempre parte do primeiro quadro);
- o `math.random` do Lua já parte da mesma semente nos builds de fita; não use o relógio para sortear;
- o mouse USB não entra na fita (nos builds de fita ele fica parado).

No Lua: `ps2.fita_modo()` dá "gravando", "repetindo" ou nil. A fita aguenta até 2 minutos (7200 quadros); os quadros
iguais seguidos viram uma entrada só. No console, a fita vai para o host: do ps2link.

Prova: `FITATEST OK` (600 quadros de mentira gravados, lidos de volta e repetidos iguais; o arquivo estragado
recusado) em todas as rodadas do gate; e, nas rodadas "fita: gravar" e "fita: repetir", a mesma cena gravada com um
roteiro de botões (anda, pula e gira) e repetida pelo arquivo, com o estado igual no fim (`REPLAYTEST OK`).

### O modo demonstração (10/11, o M12 do porte do PS1)

Uma fita também vira a **demonstração** do jogo, como nos jogos da época: com a tela de título parada, o jogo se joga
sozinho. Só nos jogos com o menu (`"menu": true`).

1. Grave uma partida com **⏺ Gravar partida** (ou `ps1cli ps2 fita gravar`). A fita começa no primeiro quadro do laço,
   que num jogo com o menu é a tela de título: aperte Start e escolha o item do menu como o jogador faria.
2. Copie a fita (`fitas/partida_....fita2`) para `disco/DEMO.BIN` do projeto: ela vai para a raiz do disco.
3. No `ps2projeto.json`, `"demonstracao"` diz quantos segundos parado no título antes de começar (de 5 a 120; 0 desliga;
   o padrão é 20). Sem o `DEMO.BIN` no disco, nada acontece (o registro diz que a demonstração ficou desligada).

Durante a demonstração, qualquer botão do controle (um apertado agora; o que já estava segurado não conta) termina a
demonstração; no fim da fita, também. Aí o jogo **volta ao título reiniciando o programa**: o `LoadExecPS2` do próprio
ELF pelo `cdrom0:`, com o IOP zerado antes e o argumento `titulo`, que pula a abertura e a intro. O reinício é o que
zera tudo o que a demonstração mudou (o script, as salas, as entidades, o inventário). O `math.random` do Lua começa a
demonstração na mesma semente da gravação.

**O que é provado e o que não é:** a rodada "demonstracao pelo disco" do gate grava uma fita de teste em `disco/DEMO.BIN`
(Start, X no menu, o jogo, para a frente) num jogo com `"demonstracao": 5`. No Play!, pelo disco, o título parado 5 s
começa a demonstração, a fita leva até o jogo (`FLUXO JOGO`), o fim da fita reinicia o programa e o segundo boot volta
ao título sem a abertura e a intro (`DEMO voltou ao titulo`); o registro do segundo boot continua o do primeiro.
O reinício pelo `host:` (o ELF rodando do PC, fora do disco) não volta no Play!: a demonstração é do disco. Um jogo com
algo que muda sozinho no título pode sair diferente da gravação, como no PS1. Prova da lógica: `DEMOTEST OK` em todas as
rodadas.

## 60v. Os sons de ambiente (o vento, a chuva, a goteira)

O ambiente é um som em laço que pertence a um lugar da sala: o vento no pátio, a goteira no porão, o zumbido da sala das
máquinas. Ele sobe e desce sozinho conforme o jogador anda, sem estalo.

1. Em 🔊 Som → 💥 Efeitos e ambiente, escolha um laço do sintetizador do Studio (vento, chuva, zumbido elétrico, goteira, fogo, água
   corrente, grilos da noite ou caverna) e use **🌧 Pôr o laço de ambiente**. Ele vira `assets/sons/amb_<nome>.vag` e
   emenda o fim com o começo, sem buraco. Um `.vag` seu na mesma pasta também serve.
2. Na aba 🏠 Cena, abra a sala e use **🌧 Novo som de ambiente**. Há dois tipos:
   - **zona**: uma caixa (o centro X/Z, o chão Y e o tamanho L/A/P). Dentro dela o volume é cheio; fora, ele cai até
     zero na **borda** (em metros). Com um **reverb** (eco, salão, cano...), o eco vale enquanto o jogador está dentro, e
     a sala volta ao reverb dela na saída;
   - **ponto**: um lugar com o **alcance**. O volume e o lado (esquerda/direita) seguem a câmera, como o som 3D.
3. **💾 Salvar o cena.json**: na compilação, cada sala põe os ambientes dela; na troca de sala eles somem.

No Lua, direto:

```lua
local vento = ps2.som_id("sons/amb_vento")
ps2.ambiente(vento, -10, 0, -10, 10, 4, 10, 80, 3)          -- a zona (min, max), o volume e a borda
ps2.ambiente(ps2.som_id("sons/amb_caverna"), 20, 0, 0, 30, 5, 10, 90, 2, "eco")  -- com o eco dentro
local fogo = ps2.ambiente_ponto(ps2.som_id("sons/amb_fogo"), 4, 0, 6, 70, 8)     -- a lareira, até 8 m
ps2.ambiente_apagar(fogo)                                   -- só esse (a lareira apagou)
ps2.ambientes_limpar()
```

Até 16 por sala; os 6 mais altos tocam ao mesmo tempo. O volume dos efeitos das Opções vale para eles. O ambiente não
usa as 24 vozes do SPU2: o `audsrv` não tem como parar uma voz em laço, então ele é misturado no EE, no mesmo fluxo da
música e das falas.

Prova: `AMBTEST OK` (fora da linha: o nível cheio na zona, a metade na metade da borda, nada longe, o reverb da zona e o
da sala de volta, o ponto mais alto do lado dele, o volume das Opções, o limpar) em todas as rodadas do gate, e
`AMBJOGO OK` (uma zona em volta do jogador passando pelo fluxo de verdade) na rodada com sons.

## 60u. As músicas: as faixas e o compositor

Cada `.mid` de `assets/musica` é uma **faixa** do jogo, com o nome do arquivo (`tema.mid` é a faixa `tema`). A primeira
na ordem do nome toca ao ligar; as outras entram pelo Lua, com o fade (a que toca abaixa e a nova sobe):

```lua
ps2.musica("chefe")              -- troca com 1 s de fade e repete no fim
ps2.musica("vitoria", false, 0)  -- sem repetir e sem fade
ps2.musica_parar(2)              -- some em 2 s
print(ps2.musica_atual())        -- o nome da faixa de agora (ou nil)
for i, nome in ipairs(ps2.musica_faixas()) do ps2.log(nome) end
```

Todas as faixas usam os instrumentos do mesmo SoundFont (o `.sf2` de `assets/musica` ou o FluidR3_GM livre), e a soma
das amostras de todas tem de caber em 6 MB. Quando não cabe, o Studio baixa as amostras para 24000 Hz (a taxa em que o
PS2 mistura a música: acima disso ele não toca) e corta as caudas longas para 1,2 s, com um fade no fim. Os laços ficam
no mesmo tom. Se ainda assim passar, o resto fica mudo e a compilação avisa. O compositor usa os instrumentos leves do
FluidR3 (o coro, as cordas e o piano de verdade pesam mais de 3 MB cada).

**O compositor (sem IA).** Em 🔊 Som → 🎵 Música, em **🎼 Compor**, escolha o estilo, o tom, o andamento (0 =
o do estilo), os compassos e a semente, dê o nome da faixa e use **🎼 Compor e gravar**. A mesma semente dá a mesma
música; **🎲 Outra semente** dá outra do mesmo estilo. A música termina no fim exato do último compasso, então o laço
emenda sem buraco.

| Estilo | Como soa |
|---|---|
| terror | lenta, no modo frígio: a caixinha de música sobre o pad arqueado e o contrabaixo, um tambor surdo de vez em quando |
| suspense | em menor: o vibrafone, as cordas em pizzicato repetindo e o bumbo como um coração |
| acao | rápida, em dórico: o lead de sintetizador, a guitarra distorcida, o baixo de sintetizador e a bateria de rock |
| calmo | em maior: a flauta sobre o arpejo da harpa, o baixo acústico e uma bateria leve |
| menu | em menor: um pad e um arpejo de sintetizador, sem bateria |
| chefe | rápida, em menor harmônica: os trombones sobre o coro, a tuba e a bateria pesada |
| vitoria | em maior: a fanfarra de trompetes sobre as cordas, a tuba e a caixa marcial |

Pela linha de comando: `ps1cli ps2 compor chefe [projeto] --estilo chefe --compassos 16 --semente 3`.

Nas 🎬 Cinemáticas, a marca **música** abaixa o volume só durante a cena (ele volta no fim) e, com o nome de uma faixa,
troca para ela. No Lua da cena: `{t = 2, musica = {"chefe", 100}}`.

Ainda não dá para ouvir a música MIDI no PC antes de compilar: ouça no emulador (`ps1cli ps2 run`).

**A música por IA (o ACE-Step 1.5).** Também em 🔊 Som → 🎵 Música, em **🤖 Gerar com a IA**,
escolha o clima (terror, suspense, ação, calmo, menu, chefe, vitória: cada um traz uma descrição em inglês, que você
pode mudar), os segundos, a semente e o nome, e use **🤖 Gerar a música**. Ele roda no processador: uns 3 minutos por
minuto de música. O resultado é áudio de verdade (não MIDI) e vai para `assets/musica/<nome>.ogg`; um `.ogg`, `.wav`,
`.mp3` ou `.flac` seu na mesma pasta também vira uma faixa. No build, o Studio converte cada faixa em áudio para Vorbis
de 24000 Hz, e o PS2 decodifica na hora (uns 1,8 ms do EE por quadro enquanto ela toca). Cada faixa em áudio é
preparada no carregamento do jogo (uns 80 ms e 90 KB de memória cada); depois, trocar de faixa e voltar ao começo do
laço levam menos de 0,2 ms, sem engasgo. A soma das faixas em áudio
cabe em 8 MB (uns 2 minutos por MB). No jogo, ela funciona igual às MIDI: `ps2.musica("nome")`, com o fade.

O ACE-Step é MIT, e o cartão do modelo diz que a música gerada pode ser usada comercialmente. A instalação (uns 12 GB) é
`sh tools/ia_workers/instalar_acestep.sh`; pela linha de comando, `ps1cli ps2 musica-ia trilha [projeto] --clima terror
--segundos 60`.

Prova da faixa em áudio: `MUSICAUDIO OK` (o lá 440 Hz do clipe de teste como faixa: o tom, o laço e o fim) em todas
as rodadas e, no disco, um `.ogg` trocado pelo `ps2.musica`.

Prova: `MUSICAFAIXA OK` (duas faixas fora da linha: a troca pelo nome, o fade que abaixa e a nova que sobe, o volume da
cena pela metade, o parar) em todas as rodadas do gate e, na rodada do disco, a faixa composta pelo `ps1cli ps2 compor`
tocada pelo `ps2.musica` (`MUSICALUA`).

## 60z. A música de combate (automática)

Cada sala pode ter a **faixa de combate**: quando um inimigo começa a perseguir o jogador (ele viu o jogador, está
atacando ou está atordoado pelo golpe), a engine troca para ela com o fade; quando nenhum inimigo persegue por um tempo
(a espera), a faixa de antes volta com o fade. A espera evita a música ir e voltar quando o inimigo perde o jogador de
vista por um instante. Ligue no `entrar_sala` (a troca de sala desliga a da sala de antes):

```lua
function entrar_sala(nome)
  ps2.musica("calma")                      -- a música da sala
  ps2.musica_combate("luta")               -- a de combate (fade de entrada 1 s, de saída 2 s, espera 3 s)
  -- ps2.musica_combate("luta", 0.5, 3, 5) -- os tempos em segundos: entrada, saída e espera
end
-- ps2.musica_combate(nil) desliga; ps2.em_combate() = true enquanto a de combate toca por causa dos inimigos
-- F32: as 3 camadas da mesma faixa (as máscaras dos canais MIDI: calma, tensão, perseguição), troca de 1,5 s, raio de 12 m:
-- ps2.musica_camadas(0x0F, 0x30, 0xC0, 1.5, 12)   -- o inimigo no raio sobe a tensão; perseguindo, a perseguição; nil desliga
```

O monitor de hardware (F12): `ps2.monitor(true [, limite_kb = 1024])` mostra embaixo a folga do heap e da pilha, os
triângulos da VU1 e do EE, as vozes tocando e a RAM dos sons no SPU2; fica vermelho com a folga do heap abaixo do limite.
`ps2.monitor(false)` tira.

Se o script trocar a música no meio do combate (a faixa do chefe, por exemplo), o script manda: a engine não devolve a
de antes nem volta para a de combate até aquele combate acabar. A faixa de antes volta do começo dela.

Prova: `MUSICACOMBATE OK` (as duas faixas de teste no mixer, fora da linha, quadro a quadro: a troca com o fade, a espera
segurando, a volta com o fade, o script que manda, o desligar) em todas as rodadas do gate; a contagem dos inimigos que
perseguem está no `ENTIDADETEST`.

## 60t. As cenas de cinema (cinemáticas)

Uma cena de cinema é uma linha do tempo, em segundos: a câmera vai de um ponto a outro, os personagens falam (com a
legenda e, se tiver, a voz), andam, atacam ou caem, a tela escurece e a música abaixa. Enquanto ela toca, o jogador não
anda, as faixas pretas de cinema aparecem em cima e embaixo e o **Start pula** a cena (o que faltava vale na hora: quem
andava já está no ponto, o estado final e o escuro final).

Na aba **🎬 Cinemáticas**, use **➕ Nova cena** (ela já vem com uma câmera e o fim em 3 s), escolha o tipo da marca e
**➕ Pôr marca**. Cada marca tem o tempo `t` e os campos do tipo dela:

| Marca | O que faz |
|---|---|
| câmera | a câmera em x, y, z olhando para o ponto x, y, z; de uma câmera para a próxima ela desliza suave |
| fala | a legenda "quem: texto" por tantos segundos e a voz do disco (um `.VAG`, como `VOZ/F1.VAG`), se tiver |
| andar | a entidade vai até x, z em tantos segundos, animada (o clipe de andar do ator) e para |
| estado | o estado da entidade (parado, andar, atacar, dano, morto...): o clipe do ator vem junto |
| escuro | a tela escurece até o alfa (128 = preto, 0 = normal) em tantos segundos |
| música | o volume da música durante a cena (0 a 100; volta no fim) e, com o nome de uma faixa, a troca para ela (seção 60u) |
| fim | a cena acaba (sem ela, acaba quando a última coisa termina) |

A entidade é o número dela ou o nome da variável do Lua que guarda o número (o que o `ps2.entidade` devolveu); ela é
lida na hora de tocar. **💾 Salvar** grava o `cinematicas.json`; na compilação ele vira a `cinematica_tocar(nome)` no fim
do script. No jogo:

```lua
velho = ps2.entidade("npc", 2, 0, 4)
ps2.entidade_ator(velho, "humano")

function entrar_sala(sala)
  if sala == "inicio" then cinematica_tocar("abertura") end
end

function cinematica_fim(nome)            -- a engine chama no fim (ou no Start)
  if nome == "abertura" then ps2.camada2d_apagar(29) end  -- a cena acabou no escuro: clareia
end
```

Também dá para montar direto no Lua: `ps2.cinematica("nome", { {t = 0, camera = {0, 2, -6, 0, 1, 0}}, {t = 1, fala =
{"Velho", "Cuidado.", 3}}, {t = 4, fim = true} })`; `ps2.cinematica_tocando()` e `ps2.cinematica_pular()`. Até 64 marcas
por cena; a fala com até 95 bytes ("quem: texto"). A marca `flash = {alfa, segundos}` (item 57, a pista do flash do
Filme 3D) deixa a tela branca no alfa (até 128) e ela volta ao normal em linha reta nos segundos dados. A camada 2D
números 28 (o flash), 29 (o escuro), 30 e 31 (as faixas) são da cena enquanto ela toca. Se a cena acabar escura, o escuro fica (para trocar de sala no preto); apague com
`ps2.camada2d_apagar(29)`.

Prova: `CINEMATEST OK` (a câmera no meio do caminho, a fala, quem anda, o estado na hora certa, o escuro e o Start) em
todas as rodadas do gate; `CINEJOGO OK` (a câmera da cena no quadro de verdade e o jogador parado) onde o script roda; e,
na rodada do disco, a cena do `cinematicas.json` pelo Lua do começo ao fim (`CINELUA`).

## 60s. Inimigos e NPCs animados (atores)

Até aqui só o jogador animava. Os atores são os outros personagens com esqueleto: cada tipo anda, corre, ataca, sente o
golpe e morre animado, e o clipe sai sozinho do estado da entidade (seção 53).

Em 🧱 Modelos 3D → 📦 Modelos, em **👾 Atores animados**, escolha um inimigo pronto do Studio (Cão monstro, Pessoa estranha, Corvo,
Aranha gigante ou o Humano), dê um nome e use **➕ Adicionar**. Isso grava o `atores.json`; um `.glb` com esqueleto
também serve (`{ "nome": "zumbi", "fonte": "assets/atores/zumbi.glb" }`). No jogo:

```lua
local cao = ps2.entidade("mob", 4, 0, 6)
ps2.entidade_ator(cao, "cao")                                -- anda, corre, ataca e morre animado
ps2.hitbox_osso(cao, "cabeca", "Cabeça", 0, 0, 0, 0.25, 2)    -- a hitbox segue o osso (o ponto fraco vale o dobro)
```

**Feito pela IA:** na 🤖 Criar com IA, os tipos **Personagem humano por IA** e **Monstro por IA** criam o personagem inteiro
pelas IAs locais (a vista, a malha, o esqueleto ajustado, as animações) e o botão **👾 Usar como ator** põe o `.glb` no
`atores.json` (ver [../PRODUCAO_IA.md](../PRODUCAO_IA.md), "Personagem humano por IA"). Os atores do Farol foram feitos
assim.

Nos 👾 Spawns, o campo **Ator** faz cada inimigo criado já nascer com o ator (`ator = "cao"` no `ps2.spawn`).

**A altura de cada ator (DT-126).** O jogador tem sempre 1,70 m. Cada ator tem a altura dele, nesta ordem: o `"altura"` do
`atores.json` (`{ "nome": "cao", "fonte": "assets/atores/cao.glb", "altura": 0.9 }`), senão a que o `.glb` traz (o Studio
grava a altura da 🤖 Criar com IA e a do campo **Altura no jogo** do 🧍 Editor de personagem), senão 1,70 m (os `.glb` de fora e
os personagens prontos, como antes). A caixa do ator (a colisão e o desenho) vem do modelo, então cresce e encolhe junto.

| Estado da entidade | Clipe |
|---|---|
| parado, olhar | parado |
| patrulha | andar |
| perseguir | correr (ou andar) |
| atacar | atacar |
| dano | ser atingido |
| morto | morrer (fica no último quadro: o corpo no chão) |

Até 8 tipos de ator. Quem cabe inteiro na tela vai pela VU1 com a paleta dos ossos dele (até 30 ossos); o resto, com
o skin no EE e o recorte. Os atores ainda não recebem a luz da engine nem a luz assada (com a luz neutra, o padrão, a
cor é a mesma). `ps2.atores()` dá a lista dos nomes.

Prova: `ATORTEST OK` (em cada tipo, o vértice que o Studio calculou, o clipe de cada estado e o morrer sem repetir) e
`ATORJOGO OK` (um ator na frente do jogador desenhado no quadro), na rodada do disco do gate, com o cão e a aranha.

## 60r. Ver o objeto como o PS2 mostra (antes de ir para o disco)

Em 🧱 Modelos 3D → 📦 Modelos, clique num objeto: ele abre na vista 3D do meio, com os números embaixo. **🔍 Textura, UV e aprovar...** (ou dois cliques nele) abre a janela completa. A janela mostra o modelo
girando com a textura já convertida do jeito que o build converte (o lado, os 4 ou 8 bits e a paleta escolhidos no
`ps2projeto.json`), a textura ampliada pixel a pixel e os números: triângulos, a RAM do EE, a VRAM da textura e quantos
triângulos os níveis de longe teriam.

- **✔ Aprovar**: fica no jogo.
- **🗑 Tirar do jogo**: o objeto vai para `assets/ia_fora` e o build não leva (aparece na lista com ⛔). Abra de novo e use
  **♻ Trazer de volta** para voltar.
- **🎨 Abrir em UV e pintar**: o objeto da IA chega com a textura de material colada por projeção em caixa (ela estica
  nos lados e apaga as cores do próprio modelo). Este botão abre o modelo em ilhas planas (as faces vizinhas viradas para
  o mesmo lado, sem esticar), arruma as ilhas numa textura e pinta com as cores do próprio modelo (as que o TripoSR tirou
  da imagem, suaves dentro de cada triângulo) e, por cima, o detalhe do material na força escolhida (0 = só as cores do
  modelo, 1 = só o material). **↩ Voltar à textura em caixa** desfaz. Na linha de comando:
  `ps1cli ps2 modelagem uv <objeto> [projeto] [--detalhe 0.35] [--lado 128]`.

## 60q. A luz pré-calculada (lâmpadas pintadas no cenário)

A luz e a sombra das lâmpadas são calculadas uma vez, quando a sala abre (com a tela preta da troca), e ficam
"pintadas" na cor dos vértices dos objetos, como os jogos de PS2 faziam: cantos escuros, a luz amarelada de uma lâmpada,
a sombra de uma estante na parede.

```lua
function entrar_sala(nome)
  if nome == "porao" then
    ps2.luz_neutra()                                  -- sem a luz da engine: fica só a pintada
    ps2.luz_assada_ambiente(0.15, 0.15, 0.2)          -- o escuro do resto da sala
    ps2.luz_assada(0, 2.4, 3, 1, 0.85, 0.6, 5, true)  -- uma lâmpada a 2,4 m, amarelada, alcance de 5 m, com sombra
  end
end
```

Cada vértice recebe a ambiente mais, de cada lâmpada: a cor × (1 − distância/alcance)² × o quanto a face está virada
para ela. Com `true`, a caixa de outro objeto entre o vértice e a lâmpada faz sombra. A cor pode clarear até o dobro
(o "estourado" perto da lâmpada). Até 16 lâmpadas por sala; na troca de sala elas somem. Elas valem nos objetos do
projeto (a fila ou os posicionados); o terreno e o personagem continuam com a luz da engine.

Na aba 🏠 Cena, as lâmpadas ficam na sala (💡 Nova lâmpada) e o viewport mostra a mesma conta do jogo (a prévia pode
ser desligada).

Prova: `LUZASSADATEST OK` (embaixo da lâmpada 0,5; de costas, atrás da parede e longe só a ambiente 0,25; o teto 2,0)
e, no Studio, os mesmos números pela prévia (`Ps2CenaTests`).

**A oclusão de ambiente e o rebote de cor (item 52a).** Com `"oclusao": { "ligada": true }` no `ps2projeto.json`, o
build calcula no PC, para cada objeto de cada sala, o quanto os cantos escurecem (o chão encostado na parede, o pé de
um móvel) e a cor que as superfícies do lado devolvem (a parede vermelha deixa o chão branco perto dela avermelhado).
Para saber onde fica cada objeto, o build roda o `entrar_sala` de cada sala no Lua do PC (`tools/ps2_lua/salas.lua`,
com as marcas desligadas e de novo com as marcas de cada ponto do `PERCURSO`: a ilha do fim com o farol aceso também
ganha a oclusão) e anota cada `ps2.objeto`. O jogo só multiplica as cores dos vértices uma vez, ao montar a sala (antes
das lâmpadas): **custo zero por quadro**. O **terreno** também escurece embaixo e em volta dos objetos (a mesma conta
nos vértices da grade dele, uma tabela por versão de sala no `terreno_ia.c`); como o terreno é um só, o jogo refaz as
cores dele só na troca de sala, quando a versão muda. Os números: `"raio"` (até onde um canto escurece, em metros; 1),
`"raios"` (por vértice; 64), `"forca"` (0 a 1) e `"rebote"` (0 a 1; 0,6). Ficam de fora: o objeto mudado de lugar
depois pelo `ps2.objeto_mover` (o lugar não está na tabela; e o terreno da sala volta às cores de sempre, porque os
objetos achados não são mais os da versão), os atores e o jogador (andam: o fator mudaria a cada quadro) e o que o Lua
põe pelo estado do jogo que o PC não imita (a posição do jogador, o inventário). A 🏠 Cena mostra a mesma conta na
prévia. Prova: `OCLUSAOTEST` e, a cada sala com o terreno escurecido, `OCLUSAOTERRENO OK` (o vértice mais escuro do
terreno com a cor que o PC calculou).

## 60k. Capa e manual

Abra pelo menu **File → 📀 Capa e manual do jogo...** (PS1) ou pelo botão **📀 Capa e manual...** de ▶ Testar e lançar → 💿 Disco, capa e saves (PS2).
Escolha o modelo: a frente (120 x 120 mm) e o verso com as lombadas (151 x 118 mm) da caixa de CD do PS1, a capa inteira
da caixa Amaray do PS2 (273 x 183 mm, com a lombada de 14 mm) ou o manual de cada um (várias páginas). Ponha textos,
imagens e faixas em milímetros; o de baixo da lista fica por cima. **🎨 Gerar a arte** usa a IA de imagem do Studio (o
motor escolhido na Produção IA) com o texto que você escrever. **📤 Exportar** grava em `capas/` o PNG de cada página a
300 dpi e um PDF com todas.

As guias tracejadas mostram as áreas do modelo e não vão para a exportação. As áreas vermelhas são do logo do console e do
selo de classificação: são marcas registradas, e o selo só vale com a classificação de verdade. Preencha só se você tiver o
direito de usar. Confira as medidas com a gráfica antes de imprimir.

## 60n. 🧱 Modelos 3D → 📐 Criar e otimizar

Tudo o que sai desta aba vira um objeto em `assets/ia` (o mesmo caminho dos importados), já reduzido ao limite de faces do
PS2, com a origem e a licença em `assets/ia/<nome>.origem.json`. As atribuições (OpenStreetMap, Copernicus) entram sozinhas
nos créditos (`ps2.creditos_avisos()`) e no `AVISOS.TXT` do disco.

- **🗺 Mapa e cidade.** **🌐 Abrir o openstreetmap.org**: no site, **Exportar** grava o `.osm` da área da tela; depois
  **🏙 Importar o recorte**: os prédios sobem pela altura ou pelos andares (3 m cada) e as ruas viram faixas no chão.
  **📸 Print do mapa**: a janela do Studio sai da frente, a tela é capturada e você ajusta o recorte (arrastar, mover,
  puxar as pontas); a imagem vai para `assets/mapas/`. Um print por vez, à mão: a política do OSM proíbe baixar os
  ladrilhos em massa. O Google Maps/Earth está bloqueado pelos termos de uso.
- **🏔 Relevo (GeoTIFF).** O Copernicus GLO-30 ou o SRTM (uma banda; sem compressão, LZW ou Deflate) vira o terreno do
  projeto: `assets/terreno/altura.png`, com o tamanho e a altura no `ps2projeto.json`.
- **📐 Planta baixa → 3D.** As paredes escuras num fundo claro viram caixas na altura escolhida; os vãos da planta são as
  portas e as janelas. Cada parede também vira uma caixa de colisão (`colisao.json`), e o jogo colide parede por parede.
- **⚙ Otimização.** A memória do objeto (a RAM do EE e a VRAM do GS) e a redução de polígonos pela métrica quádrica (a
  borda fica). Os níveis de LOD o jogo faz sozinho ao carregar (`lod.c`).
- **✏ Editar fora.** Abre o objeto no Blender ou no MeshLab que você instalou; grave por cima do `editar.obj` e toque
  em **↩ Reimportar**.

Pela linha de comando: `ps1cli ps2 modelagem osm|planta|relevo|reduzir ...`. A imagem → 3D já está na aba 🤖 Criar com IA
(o TripoSR). A modelagem procedural e o retargeting precisam de pacotes Python novos e ficam indisponíveis até você
confirmar.

## 60m. A profundidade de campo (o foco)

```lua
ps2.profundidade(5, 30)      -- nítido até 5 m da câmera, borrado aos poucos até 30 m
ps2.profundidade(5, 30, "z") -- o mesmo pelo Z lido como textura (só na tela de 32 bits); devolve "z" ou "camadas"
ps2.profundidade_desligar()
```

O jeito de sempre ("camadas"): a tela vai para uma imagem pequena (borrada) e volta por cima em 8 camadas, uma em cada
distância, como a neblina: o teste de profundidade do GS só deixa a camada pintar onde a cena está mais longe que ela. O
que está perto fica nítido; o que está longe, borrado.

O jeito `"z"` (DT-102): o GS lê a própria memória de profundidade como uma textura de 8 bits (o byte de cima de cada
pixel) e uma paleta diz o quanto aquele pixel borra; depois a imagem borrada vai por cima uma vez só, misturada pixel a
pixel. São 2 passadas de tela cheia em vez de 8 e um degrau por valor do byte (de 5 a 30 m são uns 21, contra os 8 das
camadas). Na tela de 16 bits (`"tela": "16"`) ele não existe (o Z de 16 bits e o alfa de 1 bit) e fica o de camadas.
Desligado por padrão. No desenho ps2gl nenhum dos dois aparece.

## 60x. As formas do personagem (morph)

Um personagem `.glb` com **formas** (o "shape key" do Blender, que o glTF chama de "morph target": piscar, abrir a boca,
inflar) leva até 8 formas para o jogo, pelo nome. O Blender grava os nomes junto (em `extras.targetNames`); sem nome,
elas viram "alvo 0", "alvo 1"...

```lua
for i, nome in ipairs(ps2.morphs()) do ps2.log(i .. " " .. nome) end
ps2.morph("piscar", 1)       -- a forma inteira (0 = desligada); devolve false se o personagem não tem essa forma
ps2.morph(2, 0.5)            -- pelo número (1 = a primeira), pela metade
ps2.morph_pesos({boca_a = 0.8, piscar = 1})  -- todos de uma vez (os que não vierem ficam em 0), bom para a boca a cada quadro
```

Duas formas ficam ligadas de cada vez (as de maior peso). A VU1 soma as duas na posição de cada vértice antes dos ossos
(base + peso x deslocamento), então a forma anda junto com a animação. A luz não muda com a forma (só a posição). Mudar
só o peso a cada quadro (a boca falando) não custa nada a mais: a engine só refaz os deslocamentos quando mudam quais formas
estão entre as 2 de maior peso.

O rosto (N22, 28/11/2026): `ps2.piscar(true)` faz o jogador piscar sozinho com as formas que têm "piscar" ou "blink" no nome (as do ARKit, `eyeBlinkLeft` e `eyeBlinkRight`, piscam juntas), a cada 2 a 6 s (o intervalo sorteado em volta do pedido, 4 de fábrica); a pálpebra desce em 3 quadros, fica 2 e sobe em 4. `ps2.expressao("sorriso", 0.8, 0.5)` leva a forma a 0,8 em meio segundo e a deixa lá (0 = desliga). Os dois vão numa camada própria: vale o maior peso entre o do `ps2.morph` (a fala) e o da camada, então falar não apaga o piscar nem o sorriso. Continuam 2 formas ligadas de cada vez: no piscar com os dois olhos, a boca espera 9 quadros. Prova: o autoteste `ROSTOTEST`.

## 60y. Trocar uma textura ou o microprograma da VU1 sem reiniciar (pela rede)

Com o jogo rodando pelo ps2link (o console na rede, a seção do console), o mesmo L3 + R3 que troca o script também troca:

- **uma textura**: `ps1cli ps2 recarregar MeuJogo --textura "Nome do objeto"` grava a textura de agora desse objeto em
  `build/texN.bin`; o jogo a sobe por cima da mesma área da memória de vídeo (ou, se ela vai pelo anel de texturas, troca
  o que o anel sobe a cada quadro, sem mexer no que já está nele). Só vale com o mesmo tamanho e as mesmas cores (4 ou 8
  bits) da que está no jogo;
- **o microprograma da VU1** (para quem mexe no `src/vu1.vsm`): `ps1cli ps2 recarregar MeuJogo --vu1` monta o arquivo e
  grava `build/vu1.bin`. O começo dele é uma tabela com o lugar de cada parte, então o código pode crescer ou mudar de
  lugar; um arquivo sem a tabela certa é recusado e o de antes continua. A troca só acontece com a VU1 e a VIF1 paradas
  entre dois quadros, e o buffer duplo da VU1 continua na mesma metade.

## 60y2. Mipmaps (F24)

Um objeto visto de longe (o chão, as paredes do fundo) pode ir com `"mipmap": true` no `objeto.json`. No disco, a textura
vai em linhas (não arrumada para o GS) e, ao carregar, a engine faz 3 níveis menores (a média 2x2, na cor mais perto da
paleta), sobe-os para a VRAM e desenha o objeto com o LOD automático do GS (trilinear, o K tirado do tamanho do texel no
modelo). Custa ~1/3 a mais de VRAM na textura; o serrilhado e o "chuvisco" de longe somem. Só no desenho pela VU1. Prova:
o autoteste `MIPTELA`.

## 60z. Objetos parados com os lotes prontos

Um objeto que **não se mexe**, não precisa da luz do jogo (as cores já vêm pintadas) e não precisa de nível de detalhe
pode ir com `"lotePronto": true` no `objeto.json` da pasta dele (`assets/ia/<nome>/`). No disco, o Studio grava os pedaços
que a VU1 lê já prontos no PACOTE.BIN e a engine só põe a matriz e manda. A engine confere cada pedaço ao carregar: se a
luz pré-calculada da sala mudou a cor dele, ele segue pelo caminho de sempre.

Desde 22/11 (HE2), os pedaços vão no **formato menor**: a posição em 16 bits, a cor em 1 byte por canal e o S, T como
antes. São 20 bytes por vértice no lugar de 48 (sem textura, 12). A VIF1 converte a posição na entrada, e a engine põe a
volta da conta na matriz do objeto, então a VU1 recebe o mesmo de antes. O erro fica abaixo de 1/30 mil do tamanho do
objeto (num objeto de 30 m, 1 mm). Se uma cor do objeto passar de 1,99, ele vai no formato de antes. O `LOTEPRONTO` do
registro diz qual formato veio.

## 60l. O inventário e os saves

O inventário padrão guarda até 64 itens: o número (1 a 65535, você escolhe o que cada um é) e a quantidade.

```lua
ps2.inventario_adicionar(1, 3)     -- três do item 1
ps2.inventario_remover(1)          -- tira um (devolve quanto tirou)
local n = ps2.inventario_qtd(1)
for item, qtd in pairs(ps2.inventario()) do ps2.log(item .. "=" .. qtd) end
ps2.inventario_salvar()            -- vai para o INVENT.BIN do cartão
ps2.inventario_carregar()          -- volta do cartão (sem ele, o inventário fica vazio)
ps2.inventario_limpar()            -- esvazia (um jogo novo); o cartão só muda no próximo inventario_salvar()
```

**Combinar itens, o segredo da inspeção e os enigmas (F49 e F50).** A tabela de combinações é do jogo; A + B vale o
mesmo que B + A, e combinar consome as quantidades:

```lua
ps2.receita(1, 1, 2, 1, 3, 1)      -- 1 pólvora + 1 cartucho = 1 bala
ps2.receita(4, 1, 4, 1, 7, 1)      -- 2 ervas iguais = 1 remédio
local saiu = ps2.combinar(2, 1)    -- 3 (a bala) ou 0: sem receita ou sem as quantidades, nada muda
-- na inspeção 3D: o símbolo da caixa (5) fica no giro de 90 graus; de frente (até 11 graus), ela vira a chave (6)
if ps2.revelar(5, 6, 90, 11, giro_do_item) > 0 then ps2.log("achou uma chave") end

-- o cofre: a senha 12-30-7 num mostrador de 40; o 1º número girando para a direita, o 2º para a esquerda...
ps2.cofre({12, 30, 7}, 40)
local ev = ps2.cofre_girar(1)      -- "clique", "acerto" (vibre de leve) ou "erro"
if ps2.cofre_confirmar() then ps2.marca(120, true) end   -- abriu (a marca destranca a porta); false: errou e volta ao começo
-- os tubos: 3x3, a água entra na casa 1 e sai na 9; cada casa com as saídas (1 norte, 2 leste, 4 sul, 8 oeste)
ps2.tubos(3, 3, 1, 9, {2+4, 0, 0, 1+4, 0, 0, 1+2, 2+8, 8})
ps2.tubos_girar(9)                 -- gira a casa 9 em 90 graus
if ps2.tubos_ligado() then ps2.marca(121, true) end
```

Abra pelo menu **File → 💾 Saves do cartão de memória...** (PS1) ou pelo botão **💾 Saves do cartão...** da aba
Conteúdo (PS2), e escolha o cartão do emulador: o `.mcr` do DuckStation (PS1) ou o `.ps2` do PCSX2 (PS2). A lista
mostra cada save com o título e o ícone. **Feche o emulador antes de gravar**: ele guarda o cartão na memória e gravaria o
dele por cima.

- **PS1:** no save do seu jogo dá para mudar a sala, a vida, o tempo e os itens do jogador (os números de 1 a 16). O
  Studio refaz a soma de conferência, então o jogo aceita o save. Save de outro jogo: só ver e apagar.
- **PS2:** dá para mudar o texto que o `ps2.salvar` gravou e o inventário padrão (`número:quantidade`), também com a
  soma refeita. **📤 Exportar .psu** e **📥 Importar .psu** levam um save para o uLaunchELF ou para outro cartão.
- **🗑 Apagar o save** tira o save do cartão.

Antes de mudar qualquer coisa, o Studio guarda uma cópia do cartão (`.bak`) ao lado.

## 60j. O HUD (a camada 2D)

Retângulos, barras e imagens desenhados na tela, por cima do 3D e por baixo dos textos. Cada item tem um número de 0 a
31, que também é a ordem: o 0 é desenhado primeiro, e o número maior fica por cima. As coordenadas são pixels da tela
(640x448, com o 0,0 em cima à esquerda), como as do `ps2.texto`.

```lua
ps2.retangulo(0, 20, 20, 200, 24, 0, 0, 0, 80)       -- uma faixa preta meio transparente (alfa 80 de 128)
ps2.barra(1, 24, 24, 192, 16, vida / 100, 200, 40, 40) -- a barra de vida (o valor de 0 a 1)
ps2.imagem2d(2, "itens", 3, 560, 20, 2)               -- o quadro 3 do atlas "itens" (assets/sprites), em dobro
ps2.camada2d_apagar(2)
ps2.camada2d_limpar()
```

O HUD não some na troca de sala. A imagem usa os mesmos atlas dos sprites (60h). No desenho ps2gl ele não aparece.

## 60i. Receber a captura do celular

No fim da sessão, o app de captura (`tools/ps2_captura_android`) mostra uma linha como
`WI-FI: 192.168.0.20:47321 · código 123456`. Na janela do PS2, aba **📱 Captura**, digite o IP e o código e toque em
**📥 Receber do celular**. O PC e o celular têm de estar na mesma rede; nada vai para a internet.

O Studio baixa a lista de arquivos e cada arquivo, confere o tamanho e o SHA-256 (o que vier diferente não é gravado) e
guarda tudo em `assets/captura/<data e hora>/`. O esqueleto (`skeleton_32joints.skel32`) ganha uma cópia limpa
(`skeleton_32joints_limpo.skel32`): o filtro 1€ tira o tremido e o pé fica travado no chão nos apoios.

Ainda falta o passo seguinte: gerar o personagem a partir da captura. Ele depende do pipeline de IA do PC (item 32 da
fila).

## 60c. Os manuais (PDF)

Na janela do projeto de PS2, a aba **📄 Manuais** lista os PDFs da pasta `docs/ps2/manuais` (por exemplo, o Manual
Técnico do ecossistema de captura). Escolha um e toque em **Abrir no leitor de PDF** (ou dê dois cliques): o arquivo
abre no programa que o Windows usa para PDF. Para pôr outro manual, copie o `.pdf` para essa pasta e toque em
**Atualizar**.

## 60. Os créditos

```lua
ps2.creditos({
  "# Direção", "Fulano de Tal", "",
  "# Música", "Beltrana", "",
  "Obrigado por jogar!",
}, 1)                              -- 1 pixel por quadro (até 8)
function creditos_fim()            -- chamada quando a última linha some
  ps2.ir_para("titulo", 0, 0, 0)
end
```

As linhas sobem por cima de tudo, num fundo preto, centralizadas. A linha que começa com `#` é um título (amarelo) e a
linha vazia é um espaço. Cabem até 96 linhas de 63 letras. `ps2.creditos_ativos()` diz se ainda estão subindo, e
`ps2.creditos_parar()` corta. Prova: `CREDITOSTEST OK` (a conta), `CREDITOSTELA OK` (o título e o nome lidos da tela)
e, na rodada do menu do gate, o `creditos_fim()` chamado.


**Os avisos de terceiros:** o jogo usa bibliotecas de outros (o ps2sdk, o Lua, os codecs da Xiph...), e as licenças
delas pedem o aviso. Ponha no fim dos créditos:

```lua
local linhas = { "# Meu Jogo", "Feito por mim", "" }
for _, l in ipairs(ps2.creditos_avisos()) do linhas[#linhas + 1] = l end
ps2.creditos(linhas)
```

A ISO também leva o `AVISOS.TXT` na raiz (um `disco/AVISOS.TXT` seu vale mais). O desenho ps2gl (LGPL-2.1) não vai para
o disco: para a ISO, use o desenho vu1 ou ee.
## 61. O jogo online (item 50)

O jogo online do PS2 tem três partes: o **servidor no PC** (o `ps1cli ps2 servidor`, ou a aba 🌐 Rede & Jogo Online),
a **rede do PS2** (a placa de rede do console, ligada só quando o jogador escolhe "Jogar online") e o **protocolo** (o
pacote de 32 bytes). O servidor fica no seu PC, na rede de casa: não existe servidor público (decisão de 17/10). Para
jogar de fora de casa, o roteador precisa aceitar o UPnP (o servidor tenta abrir a porta sozinho) e a sua internet não
pode estar atrás de CGNAT (o IP de fora é da operadora; nesse caso, só um servidor público resolveria).

### 61a. Ligar o online no projeto

Em ⚙ Projeto, marque **Jogo online** (o `"online": true` do `ps2projeto.json`). O build põe a placa de rede do ps2sdk
dentro do ELF (os módulos `ps2dev9`, `netman`, `smap`, o TCP/IP `ps2ip-nm` e a ponte `ps2ips`: uns 142 KB a mais) e o
"Jogar online" aparece no menu. Sem marcar, o jogo é o mesmo de sempre e nada da rede pesa na memória.

A rede liga só quando o jogador pede: assim um console sem a placa, ou o Play! (que não tem a placa de rede), não travam.
Se o jogo veio pelo ps2link (o PS2 ligado ao PC por cabo), a rede do ps2link é aproveitada como está: recarregar o
`smap` derrubaria a ligação com o PC.

### 61b. O servidor no PC

```
ps1cli ps2 servidor                 # a porta UDP 27200, até 25 salas em até 10 páginas; Ctrl+C para
ps1cli ps2 servidor --upnp          # e tenta abrir a porta no roteador (fecha no fim)
ps1cli ps2 servidor --porta 27300   # outra porta (o jogo tem de usar a mesma)
ps1cli ps2 servidor --max-salas 10 --paginas 4 --tick 15 --json   # menos salas, 15 trocas por segundo, o registro em JSON
```

Ele mostra os endereços do PC na rede de casa: um deles é o que se digita no jogo (Rede > Servidor). Se o Firewall do
Windows perguntar, permita a rede privada. As salas: de 2 a 4 vagas, com senha de 4 botões (△ ○ ✕ □) opcional; 3 senhas
erradas seguidas bloqueiam aquele jogador naquela sala por 30 s; quando o líder sai ou cai, o próximo que entrou vira o
líder e a partida segue; quem fica 5 s sem mandar nada cai. O servidor guarda o estado de cada jogador e repassa para os
outros da sala; quem está a mais de 60 m recebe só 1 a cada 10 estados (a área de interesse). O servidor guarda os
últimos 500 ms do estado de cada jogador (a compensação de atraso: `Rebobinar`, para conferir um acerto entre jogadores
visto por quem atirou com o atraso dele; o Farol, cooperativo, não usa).

### 61c. O protocolo (para quem quiser entender)

Todo pacote tem 32 bytes: o tipo, quem manda, a sequência, o ack (o que chegou do outro lado), 20 bytes de dados e o
CRC-32. O jogo não chama a rede a cada pacote (cada chamada é uma ida e volta no SIF): os pacotes vão para um bloco fixo
de 64 bytes alinhado e, a cada 3 quadros (20 vezes por segundo), sai um datagrama só com todos e é lido um que chegou; o
servidor junta do mesmo jeito (`--tick`). Numa sala de 4, isso dá uns 0,7 KB/s saindo e 1,9 KB/s chegando (o teto do
pedido é 48 KB/s). O pacote quebrado é jogado fora; os importantes (entrar, pronto, frase) são reenviados até o outro lado
confirmar, e cada um é usado uma vez só. A posição dos outros jogadores chega 20 vezes por segundo e é desenhada um
pouco no passado (150 ms, mais se a rede varia muito), na curva de Hermite entre os retratos (a velocidade de cada
ponto sai do retrato de antes e do de depois): o boneco anda liso mesmo com pacote
perdido ou fora de ordem. Prova: `REDEPACOTE OK` e `REDECAOS OK` (a rede de mentira com perda, atraso, ordem trocada,
repetidos e quebrados; e o perfil do pedido 52: 15 a 80 ms, jitter de 15 ms, 2% de perda e a ordem trocada, com o
pior quadro medido no EE abaixo de 1 ms) e `REDELOTE OK` (a troca juntada: 200 trocas em 600 quadros, os bytes por
segundo, o bloco alinhado) em todas as rodadas do gate; os mesmos bytes e a mesma simulação nos testes do C#.

**O IOP:** os 5 módulos da rede ocupam 184 KB fixos no IOP (o TCP/IP sozinho, 149 KB), abaixo do limite de 384 KB
(`Ps2RedeOrcamento`, conferido no teste do C# e mostrado na aba); o que eles alocam ao rodar o `REDEIOP` mede com a rede
ligada (o maior bloco livre antes e depois). A CPU do IOP não tem como ser medida de dentro do jogo: só estimada (DT-162).
**O cabo:** uma vez por segundo o jogo pergunta ao netman se o cabo está ligado; se sair, o lobby avisa "O CABO DE REDE
SAIU" e a partida acaba sem travar (o `online_lider(-1)` avisa o script).

### 61d. Testar a rede de verdade (o PCSX2 com rede, ou o console)

O Play! não tem a placa de rede. O PCSX2 tem (o DEV9), mas vem desligado. Para ligar: abra o PCSX2, **Configurações >
Rede e HDD > Ethernet**: marque **Ativar**, **Tipo de Ethernet = Sockets**, **Dispositivo = Auto** e **Interceptar
DHCP**; feche o PCSX2. O Studio copia só essa parte para a pasta de testes dele (sem mexer no resto do seu PCSX2), e o
gate `ps2` passa a rodar a rodada **PCSX2 com rede**: o jogo liga a rede pelo DHCP e fala com o servidor do PC
(`REDEIOP OK`). Com a rede desligada no PCSX2, essa rodada dá SKIP, com essa mesma explicação. No console de verdade,
siga [TESTE_NO_CONSOLE.md](TESTE_NO_CONSOLE.md) (o mesmo cabo de rede do ps2link).

### 61e. O lobby (no menu e na pausa)

Com o online ligado no projeto, o menu ganha o **JOGAR ONLINE / MULTIPLAYER** (entre o Continuar e as Opções), e na pausa
o **Select** abre o mesmo lobby. A **música do lobby** (escolhida na aba 🌐 Rede & Jogo Online, ou `ps2.musica_lobby("nome")`)
toca em laço enquanto o lobby está aberto (trocar de página não mexe nela) e troca com o fade para a da sala quando a
partida começa; fechando o lobby, a de antes volta. O **ping** aparece colorido: verde abaixo de 40 ms, amarelo de 40 a
80, vermelho acima. As telas:

- **A rede:** DHCP (o roteador dá o IP) ou o IP fixo, o **servidor** (o IP do PC que o `ps1cli ps2 servidor` mostrou), a
  porta e o seu nome. Cada campo abre o **teclado na tela**: o direcional anda, X escreve, quadrado apaga, Start confirma,
  círculo desiste. Tudo fica no cartão, no `REDE.CFG` (texto, na pasta do jogo): da próxima vez o cursor já está no
  CONECTAR. Desde o RM5 (23/11/2026), as opções que a Sony dava aos jogos de 2002 (o `sceNtgui2`), sem o PPP e o modem:
  no IP fixo, o **DNS** e o **DNS 2** (vazio = nenhum); a **VELOCIDADE** da placa pelo direcional (AUTO, 10, 10 FULL, 100,
  100 FULL: a fixa é para o roteador que não negocia direito); e o **TESTAR A REDE**, que liga a placa e mostra, sem sair
  da tela, o IP recebido e se o DNS respondeu (ou o porquê: sem a placa, sem o cabo, a rede não ligou).
- **As salas:** 3 por página, só as que existem; **L1/R1** trocam a página ("PAGINA 1 DE 9"); X entra; triângulo cria
  (2 a 4 vagas, com ou sem senha); quadrado abre os **filtros** (o padrão mostra só as salas com o líder sozinho; dá
  para ver as com vaga, as cheias, as esperando o Start e as em jogo). A sala com `*` tem senha.
- **A senha:** 4 botões (△ ○ ✕ □); Select apaga. Três senhas erradas seguidas bloqueiam por 30 s.
- **A sala de espera:** os jogadores (o líder e quem está pronto), os personagens dos outros ao lado do seu, em 3D (o
  ator do `ps2.online_ator`); **Start** marca pronto; com todos prontos, o Start do líder começa a partida; **L2** abre
  a roda de frases (esquerda/direita escolhem, X fala; a frase aparece no nome de quem falou). Círculo sai da sala.
- **O item do cartão:** cada jogador mostra, ao lado do nome, um item do save dele (ex.: `[FUSIVEL]` ou `[ITEM 300 x3]`):
  o 1º item do `INVENT.BIN` do cartão, lido sem mexer no inventário do jogo, ou o que o Lua escolher. O número vai junto
  do nome para o servidor, e quem já está na sala recebe o `online_item(quem, n, qtd)`. **Em 3D** (opção da aba 🌐
  Rede & Jogo Online: em texto, que é o padrão; em 3D; ou os dois): o modelo do item aparece na mão do personagem (o osso
  que o jogo der) ou flutuando e girando ao lado dele, na altura da cintura; o seu, ao lado do seu personagem. O jogo diz
  o modelo de cada item: `ps2.online_item_modelo(n, "modelo", "osso da mão", escala)`. Os objetos saem quando a partida
  começa ou o lobby fecha.
- **As falas gravadas da roda:** na aba 🌐 Rede & Jogo Online, **🗣 Gravar as falas da roda** grava as 8 frases pela voz da
  IA deste PC (o Kokoro da Produção IA; escolha a voz) em `disco/VOZ/RODA1.VAG` a `RODA8.VAG` (o mesmo pela linha de
  comando: `ps1cli ps2 falas-roda [projeto] [--voz pm_alex]`). Quando outra pessoa manda a frase n, a voz dela toca em
  fluxo do disco (o `voz.c`, por cima da música). Sem os arquivos, a frase aparece só escrita.
- **A música:** ao abrir o lobby, a dele entra com o fade e não recomeça enquanto ele está aberto; ao começar a partida,
  se a sala não tocar a faixa dela no `entrar_sala`, a do lobby sai com o fade (não entra na partida).

```lua
function iniciar()
  ps2.online_ator("companheiro")      -- o ator (atores.json) dos outros jogadores
end
function online_comecar(semente, eu, lider)  -- a partida começou (a mesma semente para todos)
  ps2.log("online: eu sou o " .. eu .. ", o lider e o " .. lider)
end
function online_frase(quem, n, texto)        -- alguém falou pela roda (a voz gravada já tocou, se o disco tem)
  ps2.legenda(texto, 2)
end
-- a sala de espera (DT-163)
ps2.online_itens({ [1] = "FUSIVEL", [2] = "MANIVELA" }) -- os nomes dos itens do inventário para a tela
ps2.online_item(2, 1)        -- o item que eu mostro (nil = o 1º do save; 0 = nenhum)
ps2.online_falas("VOZ/MINHA") -- outras falas: VOZ/MINHA1.VAG a MINHA8.VAG; ps2.online_falas(false) desliga
ps2.online_item_modo("os_dois")               -- "texto" (o padrão), "3d" ou "os_dois" (a aba também escolhe)
ps2.online_item_modelo(1, "fusivel", nil, 0.6) -- o modelo do item 1 em 3D (nil = sem osso: flutua ao lado)
function online_item(quem, n, qtd)           -- o item do cartão de quem está na sala
  ps2.legenda("Jogador " .. quem .. " trouxe o item " .. n, 3)
end
```

Prova: `LOBBYTEST OK` (o lobby inteiro com um servidor de mentira: o teclado escrevendo o IP, as 25 salas em 9 páginas
com L1/R1, os filtros, a senha errada e a certa, o item do cartão de cada um, a frase, o pronto, o Start do líder, o ping
colorido e o cabo que sai), `FLUXOTEST OK` (o JOGAR ONLINE no menu), `LOBBYMUSICA OK` (a música do lobby num mixer de
mentira: 600 quadros e 9 trocas de página sem recomeçar; a partida com e sem a faixa da sala; a volta pela pausa) e
`FALARODA OK` (o caminho de cada fala) e `ITEM3DTEST OK` (o item em 3D: nada no modo texto; o meu ao meu lado e o do
outro na junta do osso; o texto some no só 3D e volta nos dois; os objetos saem na partida) em todas as rodadas do gate; `FALARODADISCO OK` no Farol (a fala 1 tocada do
disco pela thread, igual ao arquivo lido inteiro).

### 61f. A partida (o cooperativo)

Na partida, cada PS2 roda o mundo dele e manda a posição do jogador 20 vezes por segundo; os outros aparecem como
entidades (o ator escolhido), andando liso, só quando estão na mesma sala do mapa. O que muda o mundo vai por
**eventos** (confiáveis, cada um chega uma vez):

```lua
-- quem matou o monstro avisa; os outros tiram o monstro deles
function entidade_evento(n, ev, v)
  if ev == "morte" then ps2.online_evento(1, n) end
end
function online_evento(quem, tipo, a, b, c, d)
  if tipo == 1 then ps2.entidade_apagar(a) end
end
function online_lider(id) ps2.log(id < 0 and "a partida acabou (o cabo)" or ("o lider agora e o " .. id)) end
local o = ps2.online()   -- nil fora da partida; { id, lider, sala, ping, jogadores = { {id, nome, x, y, z, entidade} } }
ps2.online_sair()        -- volta para o jogo sozinho
ps2.online_lobby()       -- abre o lobby (como o Select na pausa)
```

Quando o líder sai ou cai, o próximo vira o líder e a partida segue (o `online_lider` avisa). Prova: `COOPTEST OK` (o
estado do outro chegando atrasado e fora de ordem vira a entidade remota andando sem saltar, com o clipe certo e sem
mexer na música de combate; o evento chega uma vez; na outra sala do mapa ele some; quando sai, o lugar fica livre).

**O IK dos pés dos outros jogadores (DT-164):** o ator dos remotos com 2 pernas reconhecidas pelo Studio (as mesmas do
jogador: a coxa e a canela pelos nomes dos ossos) põe os pés no chão como o jogador: o pé que ficaria dentro do terreno
ou de uma caixa sobe e o joelho dobra. Só quem aparece na tela paga a conta. O outro jogador encostado na câmera (entre
ela e você) não é desenhado: ele taparia a tela, e recortar o corpo dele custava ~2 ms do quadro. Os outros atores (inimigos, NPCs) ficam sem,
a não ser que o jogo ligue:

```lua
ps2.entidade_ik(n, true)               -- o IK dos pés neste ator (o remoto já vem ligado)
ps2.ragdoll(n, 2, 1, 0)                -- F61: o corpo mole da pose de agora, com um empurrão (m/s); a IA dele para
ps2.ragdoll(n, false)                  -- volta aos clipes (o esqueleto precisa da cabeça, das 2 pernas e das mãos "LeftHand"/"mao_e")
local id = ps2.entidade("remoto", x, y, z)  -- um "outro jogador" sem a rede (uma cena, um teste)
ps2.entidade_mover(id, x, y, z, giro)  -- põe a entidade no lugar
local n, us = ps2.atores_ik()          -- quantos atores passaram pelo IK no último quadro e o tempo do EE (us)
```

A regra do FPS conta com eles: a tabela `PERCURSO` pode pedir `remotos = { n = 3, ator = "faroleiro" }`, e o percurso
anda com 3 remotos de mentira em volta do jogador em cada ponto (o Farol faz assim). Prova: `ATORIK OK` (o chão abaixo:
nada muda; 15 cm acima: os tornozelos no chão e os ossos do mesmo tamanho; o custo por ator) e a linha
`PERCURSO_REMOTOS` do gate.

## 62. O editor de personagem (item 53)

Na janela de PS2, aba **🧱 Modelos 3D → 🧍 Editor de personagem** (a mesma tela existe no Studio do PS1, gravando as peças
rígidas do PS1). Abra um personagem pronto do Studio, um **personagem por IA** da Produção IA (a pasta dele já traz o
`edicao.json`) ou o **✨ Demonstração**. O que dá para fazer:

- **O esqueleto de edição** (53a): o detalhado fica só no Studio. Gente e NPC: mandíbula, pescoço, ombros, braço,
  antebraço, pulso, mão, os 5 dedos de 3 falanges, barriga, peito, quadril, coxa, joelho, canela, tornozelo, pé e dedos do
  pé (58 ossos). O quadrúpede (a coluna e a cauda em 4 partes, as patas em 3 partes e o pé), o monstro (o humano com asas,
  cauda e braços a mais) e o voador (as asas em 3 partes). O bíceps, o tríceps, a barriga e as partes do rosto são
  **regiões** (não ossos). No jogo vai a **redução**: até 30 ossos e 2 pesos por vértice no PS2 (os dedos voltam para a
  mão, as falanges somem, a coluna junta); as peças rígidas no PS1.
- **Tocar numa parte** no Viewport (ou escolher na lista) e escrever o pedido:
  - **🧱 Mudar a malha** (53d): o Qwen escreve uma lista de operações (escalar, alongar, engrossar/afinar, inclinar,
    suavizar, subdividir/reduzir, espelhar, pôr/tirar peça) que o Studio confere e mostra; só o **✔ Aplicar** muda. A
    mudança vale nos vértices da parte pelos pesos, com a borda suavizada; alongar o braço leva o cotovelo junto. Se o
    personagem passar do orçamento (4.500 triângulos o jogador, 2.000 um ator), **✂ Caber** reduz.
  - **🎨 Repintar** (53c): a IA de imagem repinta só a textura da parte (a máscara sai do UV dela); fora da máscara a
    textura fica igual.
- **Os encaixes** (53b): mãos, costas, cintura, cabeça, ombros, pés e orelhas. **📎 Prender** põe um objeto da Produção IA
  no encaixe; arrastar a peça no Viewport até outro encaixe a muda de lugar. No PS2 a peça vira parte da malha, com peso 1
  no osso do encaixe (segue as animações).
- **A aparência** (53f): o cabelo (careca, raspado, curto, longo, rabo, coque, trança, moicano, cacheado; o comprimento, o
  volume e a cor, com mechas) e a barba (por fazer, cheia, cavanhaque, bigode, costeletas) como peças presas à cabeça; as
  sobrancelhas e as rugas pintadas na textura; o rosto, as orelhas (até pontudas) e os olhos pelos controles; **as cores
  por faixa** (pele, olhos, cabelo e pelos, roupa 1, roupa 2).
- **O que acelera** (53e): o histórico com ↶ desfazer, ↷ refazer e o **antes/depois**; ⇄ o outro lado; a biblioteca de
  partes (guardar uma cabeça ou uma arma e pôr em outro); as **variações de NPC** (N moradores diferentes de um só, no
  orçamento); as **expressões** (viram alvos de morph: `ps2.morph_pesos`, seção 60x).

**🎮 Gravar no projeto**: o jogador (`assets/personagem/`) ou um ator (`atores.json`), com a textura em índices e **uma
paleta por variação de cor** (até 8). Trocar a cor é trocar só a CLUT (1 KB de VRAM por variação; a textura e a malha são as
mesmas):

```lua
ps2.paleta()                 -- quantas paletas o jogador tem (0 = só a de sempre)
ps2.paleta(2)                -- o jogador com a variação 2 (0 = a base); devolve false se não existe
local n = ps2.entidade("npc", 0, 0, 4)
ps2.entidade_ator(n, "morador")
ps2.entidade_paleta(n, 1)    -- este morador com a variação 1: a mesma malha, outra roupa
```

Pela linha de comando (o mesmo que a aba): `ps1cli editor demo <pasta>`, `ps1cli editor ops <pasta> --alvo BícepsE --pedido "engrossa"
[--aplicar]`, `ps1cli editor cabelo <pasta> --estilo coque`, `ps1cli editor altura <pasta> --metros 0.9`,
`ps1cli editor ps2 <pasta> <projeto> --ator morador --cores 3` (ver `ps1cli editor` sem nada). O personagem gravado leva a
mandíbula (a boca mexe na fala, seção 60c) e a altura do campo **Altura no jogo** (a do ator no jogo, seção 53). Prova: `PALETATELA OK` (a textura desenhada com a paleta 0 e com a 1, lida da tela: cada pixel é a
mesma entrada nas duas), `PALETAJOGO OK` (o ator desenhado com a variação) e a rodada **editor de personagem (53)** do gate
`ps2` (o herói editado como jogador pelo disco, dois atores com paletas, `MORPHJOGO` com as 2 expressões e o Lua acima).

**O que veio depois (19/10, as DT-230 a DT-236):**

- **As pontas do cabelo recortadas pelo alfa** (DT-230): o cabelo ganha mechas numa textura de 16×16 com as pontas
  transparentes; no PS2 o personagem com essas pontas liga o teste de alfa sozinho (VU1, EE e ps2gl). Prova: `CABELOTELA OK`.
- **Os dedos animados** (DT-236, a caixa **Dedos animados**, ligada por padrão): o punho no "atacar"/"atirar"/"mirar", a mão
  relaxada no resto e os clipes novos `fechar_mao` e `apontar`; o pescoço acompanha metade da cabeça e o ombro 30% do braço.
  No PS2 são 6 ossos a mais (o polegar, o indicador e os 3 de trás juntos: 18 ossos, até 30); no PS1, uma peça por mão com
  os 4 dedos, desligada por padrão (2 peças a mais passam do orçamento da mistura de animações: ligue na caixa ou com
  `--dedos`). Prova: `DEDOSJOGO OK`. Sem os dedos no PS2: `ps1cli editor ps2 ... --sem-dedos`.
- **As paletas no ps2gl** (DT-234): com `"desenho": "ps2gl"` o `ps2.paleta(k)` também troca a cor do jogador (a textura é
  refeita pela CLUT da variação quando ela muda). Os atores no ps2gl seguem sem textura (DT-310).
- **Arrastar o objeto da Produção IA** (DT-235): arraste o objeto da lista de objetos para cima do personagem no Viewport;
  ele cai no encaixe mais perto.
- **O rig fora da pose T** (DT-231): quando a imagem da IA não sai em T (os braços caídos), o esqueleto é ajustado pela
  forma da malha (o pescoço, os ombros e as mãos) e a cabeça não entra mais no peito.
- **No PS1** (o mesmo editor na janela do PS1): o rosto ganha textura com uma célula por expressão (DT-233, a caixa **Rosto
  com textura (PS1)**; trocar de expressão é só mudar o U; na fala a "boca aberta" entra junto da mandíbula; prova:
  `ROSTOTEST OK`), e cada inimigo posto na sala escolhe a variação de cor no perfil, no campo **cor (variação)** (DT-232;
  prova: `INIMIGOCORTEST OK`).

## 63. Jogos de luta: de 2 a 4 lutadores (item 55, o Mesh Depth)

O jogo de exemplo é o `projects_ps2/MeshDepth` (o "Mesh Depth - PvP"): um PvP 2.5D de 2 a 4 lutadores 3D. O combate
(os golpes, os combos, a guarda, a barra) é escrito em Lua pela sessão do Mesh Depth (`combate/`, a especificação em
`combate/ESPEC.md`); a engine dá os lutadores, os botões de cada um, os corpos animados, o 2.5D e a rede.

### 63a. Os lutadores e os botões de cada um

```lua
ps2.lutadores(4)                 -- liga 4 lutadores (0 desliga). Cada um lê o controle dele
ps2.lutador_corpo(1, "iara")     -- o corpo: um ator do atores.json (nil = o corpo do jogador, só para o 1º)
local b = ps2.lutador_botoes(2)  -- os botões do 2º lutador neste quadro
```

Os botões vêm num número só, com os bits do ESPEC do combate: esquerda 1, direita 2, cima 4, baixo 8, quadrado (ATQ)
16, X (PULO) 32, triângulo (HAB) 64, bola (ESP) 128, R1 (GUARDA) 256; e Start 512, Select 1024, L1 2048, L2 4096, R2 8192.
O 1º lutador lê a porta 1 (o mesmo controle do jogador de sempre), o 2º a porta 2. Com o **multitap** (a opção
"Multitap" da aba ⚙ Projeto, o `"multitap": true`), os 4 leem as entradas A, B, C e D da porta 1:

```lua
local tem_multitap, entradas = ps2.lutador_portas()
ps2.lutador_por_botoes(3, b)     -- o script aperta pelo 3º (a IA do jogo): ele deixa de ler o controle
```

Um lutador pode ser **local** (o controle), **remoto** (a rede, 63f) ou do **script**; os três entram do mesmo jeito: "os
botões do lutador N neste quadro". A fita (60w) grava os botões dos 4 em cada quadro e repete igual.

### 63b. O movimento em ponto fixo (o mesmo em todo PS2)

Tudo do lutador é número inteiro: milímetros (`x`, `y`, `z`), milímetros por quadro (a velocidade) e quadros de 60 Hz. Não
há conta com vírgula, então o PCSX2 e o console dão o mesmo resultado (a FPU do EE arredonda diferente da do PC).

```lua
ps2.lutador_fisica(1, true, 50, 67, 3)  -- a física da engine: andar 50 mm/quadro, pulo 67, gravidade 3 (os padrões)
ps2.lutador_fisica(1, false)            -- sem a física da engine: o seu combate põe a posição
local x, y, z = ps2.lutador_pos(1)      -- e ps2.lutador_pos(1, x, y [, z]) põe
ps2.lutador_vel(1, vx, vy)              -- a velocidade; ps2.lutador_empurrar(1, dvx, dvy) soma nela
ps2.lutador_lado(1, -1)                 -- olha para a esquerda (vira na hora, sem misturar o clipe)
local t = ps2.lutador_estado(1)         -- { x, y, z, vx, vy, lado, no_chao, plataforma, hitstop, clipe, quadro, botoes, ... }
local soma = ps2.lutadores_soma()       -- a soma do estado de todos (para comparar 2 PS2 ou a fita)
```

A física da engine: o direcional anda, o X pula (no chão), a gravidade puxa, o chão da arena e as plataformas seguram
(63i), e os limites da arena param. O jogador da engine (a câmera, a sombra, o som) fica sempre onde o 1º lutador está.

### 63c. O combate: o clipe no quadro exato, as hitboxes nos ossos e o hitstop

```lua
ps2.lutador_clipe(1, "atirar", 6)       -- o clipe do ator no quadro 6 (60 Hz), sem mistura; nil = o clipe pelo estado
local nome, q = ps2.lutador_quadro(1)   -- o clipe e o quadro de agora
ps2.lutador_hitbox_osso(1, "mao", "RightHand", 0, 0.1, 0, 0.15)  -- uma esfera presa ao osso (em metros, como 60s)
local x, y, z, raio = ps2.lutador_hitbox(1, "mao")             -- onde ela está agora, em milímetros
local x, y, z, raio = ps2.lutador_hitbox(1, "mao", 0, 0, 1, "atirar", 6)  -- onde ela estaria nesse estado (pés em 0, 0 mm,
                                                                          -- olhando para +x, o clipe no quadro 6), sem mexer no corpo
ps2.lutador_hitstop(2, 6)               -- congela o 2º lutador 6 quadros (a física e o clipe param)
```

O quadro que o script dá é o que aparece naquele quadro; sem o script dar, o clipe anda sozinho.

Com o estado (os 5 números a mais), o `ps2.lutador_hitbox` diz onde a esfera estaria naquele lugar, lado, clipe e quadro:
é o que um combate que é uma função pura do estado dele (o do Mesh Depth, `combate/ESPEC.md`, "O ambiente") pergunta, e dá
a mesma resposta ao refazer quadros. A esfera sai da pose dos ossos em `float`: no mesmo aparelho é sempre igual (a fita
repete), mas o PCSX2 e um PS2 podem arredondar diferente, então a luta pela rede usa a caixa da classe (DT-381).

### 63d. Os dados do jogo (os golpes num arquivo, não no script)

Os dados grandes (os golpes de 16 classes, as hitboxes por quadro) vão num arquivo da pasta `dados/` do projeto, não em
tabelas do Lua: não ocupam os 64 KB do script nem a memória do Lua.

```lua
local bytes = ps2.dados("QUADROS.MDQ")  -- a string com os bytes, ou nil
```

No build normal os arquivos vão dentro do ELF (`src/dados_ia.c`); no disco, na pasta `DADOS/` (e ao lado do ELF pela aba
Apps do OPL, 63g). Prova: `DADOSTEST OK`.

### 63e. Os módulos do script (`require`)

Os outros arquivos `.lua` da pasta `scripts/` são módulos: o Studio junta cada um no começo do script do jogo e o
`require("nome")` devolve o que o módulo devolve (uma vez só). O Mesh Depth usa assim o combate da outra sessão:

```lua
local Q = require("quadros")   -- scripts/quadros.lua
local C = require("combate")   -- scripts/combate.lua
```

### 63f. Medir o custo de um pedaço do script

```lua
local a = ps2.relogio()
C.passo(M, entradas, classes)
ps2.log("o passo levou " .. ps2.us(a, ps2.relogio()) .. " us")
```

No Mesh Depth, medido no EE: o passo do combate com 4 lutadores fica em ~0,1 ms e restaurar o retrato + refazer 8
quadros (o pior caso do rollback do online) em ~2 ms (a linha `MESH CUSTO` do gate).

### 63g. Cair para 30 fps sem tremer (`queda30`)

A opção "Cair para 30 fps fixos" da aba ⚙ Projeto (`"queda30": true`): se 8 dos últimos 60 quadros passam de 13 ms, o
jogo passa a desenhar 1 quadro a cada 2 (30 fps fixos, sem ficar pulando entre 30 e 60) e a lógica continua a 60 por
segundo; com 3 janelas de 60 quadros sem estouro, volta a 60. Prova: `RITMOTEST OK` (a regra) e `RITMO30 OK` (uma carga
de mentira derruba, segura a 30 e volta).

### 63h. Pela aba Apps do OPL (sem gravar disco)

```
ps1cli ps2 opl projects_ps2/MeshDepth
```

Gera `build/opl/APPS/MESH_DEPTH_PVP/` com o `JOGO.ELF`, o `title.cfg` (o nome que o OPL mostra e o ELF que ele abre) e os
mesmos arquivos do disco. Copie a pasta `APPS` para a raiz do pendrive (FAT32): o jogo aparece na aba Apps do OPL e lê os
arquivos da pasta dele (o `mass:`); se o OPL não deixou o driver do pendrive carregado, a engine carrega a pilha USB do
ps2sdk. Prova no emulador: `PASTATEST OK` e `PASTALIDA OK` (a rodada "pela pasta do OPL" do gate). No console, falta
conferir no pendrive de verdade.

### 63h2. A entrega para o console (17/11/2026)

```
ps1cli ps2 entrega projects_ps2/PontoMorto
```

O disco que vai para o PS2 de verdade. O `ps1cli ps2 iso` é o build de **teste**: antes do título ele roda uns 220
autotestes, que desenham direto na tela da TV, leem a VRAM, gravam saves de teste no cartão e estressam o GS e a VU1. No
PS2 do usuário (SCPH-90006, pelo OPL, 16/11) a ISO do Ponto Morto parou no meio deles, com a tela embaralhada na TV. O
`entrega` compila com `ENTREGA=sim` (`PS2_ENTREGA` no `main.c`: os autotestes do boot e do laço ficam de fora; o
cartão, os efeitos, a voz, os sons e o reverb só iniciam) e grava:

- `entrega/OPL/DVD/<ID>.<Nome>.iso`: o ELF de boot com o **ID do jogo** (`Ps2Iso.IdDoJogo`: `H` + 3 letras do nome +
  5 números, como `HPON_559.96`) no `BOOT2` do `SYSTEM.CNF`, sem o `TESTE.BIN`. Com o `JOGO.ELF` no BOOT2, o OPL mostrava
  "JOGO.ELF" como ID; o `H` nunca pega o prefixo (S ou P) de um jogo da Sony, nem a configuração dele no OPL;
- `entrega/OPL/APPS/<NOME>/`: a mesma versão pela aba Apps.

Copie o conteúdo de `entrega/OPL` para a raiz do pendrive. Prova: o teste `DeliveryDiscBootsByTheGameIdAndLeavesTheTestsOut`
e o boot da ISO no PCSX2 sem o `host:` até o menu. No console, a DT-466.

Um PS2 sem modificação **nunca** dá boot num DVD-R/CD-R gravado em casa (o leitor confere a marca dos discos
prensados): para jogo caseiro, o caminho é o OPL.

### 63h3. A versão de teste com o relatório no pendrive (18/11/2026)

```
ps1cli ps2 entrega projects_ps2/PontoMorto --teste
```

A mesma entrega, com o FPS no canto da tela e o relatório (`RELATORIO=sim`, `src/relatorio.c`), só pela aba Apps:
`entrega/OPL/APPS/PONTO_MORTO_TESTE/`, que aparece no OPL como "Ponto Morto (TESTE)". Pela lista de jogos (a ISO), o
pendrive é do OPL e o jogo não grava nele; pela aba Apps, ele grava em `APPS/PONTO_MORTO_TESTE/RELATORIO/`:

- `REGISTRO.TXT`, o registro inteiro, gravado nos marcos do boot (o pacote lido, o mundo na VRAM, a abertura e a
  intro, o laço do jogo: se o console travar no boot, a última linha diz onde), a cada troca de sala e a cada 30 s;
- por sala: os quadros, o FPS médio, o pior quadro em ms, os quadros lentos (acima de 20 ms) e a memória;
- `FOTO_NNN.PPM`, a tela (640x448): 2 s depois de entrar em cada sala, no 1º quadro acima de 40 ms de cada sala e
  quando o jogador aperta **L1 + R1 + L2 + R2** (até 40 fotos; cada uma para o jogo por ~1 s).

No PC, copie a pasta `RELATORIO` do pendrive e rode `python tools/ps2_relatorio/montar_relatorio.py <a pasta>`: sai o
`RELATORIO.html` com até onde o jogo foi, o console, o vídeo (os quadros da intro), a tabela do FPS por sala (em
vermelho o que passou dos 58 fps ou dos 20 ms), as falhas e as fotos. Prova: `RELATORIOTEST OK` (as contas, com 30 s
a 60 fps) e a rodada pela pasta da aba Apps no PCSX2 (o `host:` no lugar do pendrive).

### 63i. A arena e as plataformas de mão única (2.5D)

```lua
ps2.arena(-8000, 8000, 0)                   -- os limites em x e a altura do chão (mm)
local p = ps2.plataforma(-1500, 1500, 1200) -- uma plataforma de x0 a x1 na altura y (mm): passa por baixo, para em cima
ps2.plataformas_limpar()
local y, qual = ps2.chao_em(x, y_antes, y_depois, descendo)  -- o chão para quem caiu de y_antes a y_depois (para o seu combate)
```

Na física da engine (63b), o lutador pula por baixo da plataforma e para em cima dela caindo; **baixo + X** em cima desce
atravessando. O seu combate (sem a física da engine) usa o `ps2.chao_em` no lugar do chão em y = 0: o do Mesh Depth recebe
`{ chao = 0, chao_em = ps2.chao_em, hurt = ... }` no `Combate.novo` (a regra no `combate/ESPEC.md`, "O ambiente") e o teste
dele no PC escreve a mesma regra em Lua; o gate confere a mesma soma (`SOMAPLAT`) no PC e no EE.

```lua
ps2.plano(0)                                -- o 2.5D: todo lutador fica no plano z = 0 (mm) em todo quadro
ps2.camera_luta(true, 6, 24, 1.5, 1.2, 1)   -- a câmera de lado que enquadra todos: distância de 6 a 24 m, 1,5 m de margem,
                                            -- 1,2 m acima do meio, do lado de z menor (-1: do outro lado)
ps2.camera_luta(false)                      -- volta à câmera de antes
local q, fora, px, py = ps2.lutadores_tela()  -- quadros contados, quadros com algum lutador fora da tela, o mais longe do meio
ps2.lutadores_tela(true)                    -- zera a contagem
```

A câmera da luta fica de lado para o plano, no meio dos lutadores, e afasta ou chega pela distância entre eles (os pés e a
cabeça de todos dentro da tela). Prova: `CAMERALUTA OK` (com a tela de verdade do jogo: 2 perto, 2 nas pontas, 4 com 2 no
ar, 4 juntos) e, no Mesh Depth, as linhas `MESH TELA` (nenhum quadro com lutador fora) e `MESH PLANO` (ninguém fora do
plano nem da arena) da rodada do percurso. O golpe no quadro exato: `LUTAPITEST OK` (com o 1º ator do jogo: a ponta do
golpe presa ao osso que mais avança acerta exatamente no quadro 6, bit a bit igual em 2 rodadas; o hitstop segura o
quadro; virar troca na hora; o empurrão anda 440 mm e o atrito para).

### 63j. O visual de anime: a luz em faixas e o contorno

```lua
ps2.cel_faixas(2)                 -- as faixas de luz do jogo todo (2 a 8): com 2, o claro e a sombra
ps2.cel("iara", true)             -- a luz em faixas num ator (o nome do atores.json), num objeto (o nome do modelo) ou no "jogador"
ps2.contorno("iara", 0.02, 0, 0, 0)  -- o contorno preto de 2 cm em volta do ator (até 0,2 m; 0 tira)
```

A luz em faixas é feita na VU1, por entradas próprias do microprograma (as de sempre ficam iguais): a luz de cada vértice
é arredondada para a faixa mais perto antes de colorir. O contorno é o "casco invertido": a malha inflada pela normal, na
cor do contorno, desenhada depois do corpo com o teste de Z e **sem as faces da frente**. O GS não descarta faces; quem
descarta é a engine, triângulo por triângulo: a entrada SkinCasco da VU1 (o produto vetorial na tela e o bit ADC do 3º
vértice, que faz o GS pular o triângulo) e o recorte do EE (`Recorte_Descarte`, pelo lado do triângulo visto da câmera).
As faces de trás do casco ficam escondidas atrás do corpo e só aparecem em volta da silhueta e **na frente de outra parte
do corpo** (as linhas de dentro: um braço na frente do peito). O lado das faces de cada malha é achado sozinho (a ordem
dos vértices contra a normal suave; o `CONTORNOTEST` mostra quantos triângulos concordam). Valem pela VU1 (o ator inteiro
na tela) e pelo recorte do EE (o ator que cruza a borda: a luz em faixas com a mesma conta, `Luz_CoresCel`, e o casco sem
as faces da frente), também nos objetos e no jogador com a luz em faixas. Não dependem mais do alfa da tela: o contorno
sai também na tela de 16 bits (`"tela": "16"`). Só no ps2gl (`"desenho": "ps2gl"`) nada disso existe (o desenho é da
biblioteca) e no desenho só pelo EE (`"desenho": "ee"`) as faixas não existem (o número de faixas é da VU1).

Provas: `CELVU OK` (a luz em 2 e em 3 faixas na VU1 igual à conta do EE), `VU1CASCO OK` (2 triângulos de voltas contrárias
pela entrada do casco: o ADC só no do lado descartado, com f = +1 e -1), `CONTORNOTELA OK` (lido da tela, na de 32 e na de
16 bits: o corpo inteiro, o anel preto em volta com as faces de trás do casco e nenhum anel com as da frente),
`CONTORNOTEST OK` (o casco na espessura pedida, o lado das faces da malha e o descarte do EE igual ao da VU1 em todos os
triângulos, os descartados olhando para a câmera). O orçamento: a

rodada "Mesh Depth: orçamento" do gate põe 4 corpos de 2.000 triângulos com as faixas e o contorno (16.000 triângulos com
skin por quadro) no percurso do FPS.

### 63j-2. A textura que corre (rio, cachoeira, esteira, letreiro)

```lua
ps2.rolar_uv("rio", 0, 0.25)      -- a textura do objeto corre 1/4 de repetição por segundo em T (0, 0 para)
```

O deslocamento é somado ao S, T pela VU1 (o `.w` da escala e do deslocamento do cabeçalho), sem copiar os vértices: vale
também para os lotes prontos do disco. Só no cenário parado (as entradas Tex, TexLuz e TexCel e o recorte do EE); a DT-502
diz o que fica de fora.

### 63k. A luta pela rede (rollback)

Na luta online cada PS2 manda só os botões do lutador dele, um pacote por quadro com 8 quadros seguidos (contra a perda)
e o "recebi até" dele (se os 8 pacotes que levavam um quadro se perderam, os outros mandam de novo a partir dele). O
botão local entra 2 quadros depois; o do outro que ainda não chegou é previsto (o último que chegou); quando ele chega
diferente, a luta volta ao retrato daquele quadro e refaz até agora (o rollback, até 8 quadros). O script guarda os
retratos (o `C.salvar` do combate) e refaz; a engine cuida dos botões, da previsão e do quadro para onde voltar:

```lua
function online_comecar(semente, id, lider)
  ps2.luta_rede(1, n, ps2.luta_meu())      -- n lutadores; o meu é a minha ordem na sala
end
function quadro(n)
  local v = ps2.luta_volta(1)               -- uma previsão errou: volta ao quadro v
  if v then
    C.restaurar(M, fotos[v % 16])
    for f = v, ps2.luta_rodado(1) - 1 do rodar(f) end
  end
  local q = ps2.luta_rodado(1)
  if ps2.luta_pode(1) then
    ps2.luta_local(1, q, ps2.lutador_botoes(1))  -- o meu botão (a porta 1) sai para os outros
    rodar(q); ps2.luta_rodou(1)
  else
    ps2.luta_local(1, q - 1, 0)             -- esperando: o pacote sai de novo
  end
  for f, soma in pairs(somas) do            -- a soma sai quando o quadro fica final (os botões de verdade de todos)
    if ps2.luta_final(1, f) then ps2.luta_soma(1, f, soma); somas[f] = nil end
  end
end
-- rodar(f): fotos[f % 16] = C.salvar(M); o passo com ps2.luta_entradas(1, f); a cada 30 quadros, somas[f] = C.soma(M)
local info = ps2.luta_info(1)               -- previstos, errados, voltas, maior_volta, esperas, conferidas, diferentes...
```

Sem botão de alguém por mais de 8 quadros, a luta espera (o `ps2.luta_pode` diz) e manda o pacote de novo. O servidor só repassa os botões (o
`ps2servidor --tick 60`, 63l). Para testar sem rede, `ps2.luta_teste(perfil)` liga a instância 1 à 2 por uma rede de
mentira (0 a de casa, 1 a ruim, 2 a do pedido 52), `ps2.luta_trocar(q)` entrega o que chegou e `ps2.luta_numeros()` diz os
pacotes mandados, perdidos e estragados. Prova: as linhas `MESH REDELUTA` do Mesh Depth (os 3 perfis, a soma igual nos
2 lados, a volta de no máximo 8 quadros e o pior quadro com a volta). A rede de verdade espera o PCSX2 com rede ou o
console (DT-160).

### 63l. O servidor sozinho (para o Linux)

O servidor do jogo online também sai num programa pequeno, sem o Studio: `src/Ps2Servidor` (o `ps2servidor`), o mesmo do
`ps1cli ps2 servidor`, que roda no Linux (o container Linux). Como compilar e rodar: `src/Ps2Servidor/LEIAME.md`.

## 64. O Filme 3D (itens 54c e 54d)

A aba **🗺 Mundo → 🎬 Filme 3D** (e o `ps1cli filme3d`) põe uma tomada do app de captura (o modo Filme 3D: o corpo, as
mãos, as 52 feições do rosto, a câmera do ARCore e o som) no personagem do projeto (o `.glb` com esqueleto ou um pronto do
Studio). O tempo do filme é o da TV: 29,97 quadros por segundo no NTSC, pelo relógio do áudio da tomada (nunca 60 cravados).

1. **📥 Importar tomada** (o `.psmov3d` que veio do celular) ou **🧪 Tomada de exemplo** (sintética, sem o celular).
2. Preencha a **distância do celular ao ator no começo** (em metros, medida na hora de filmar): o celular não mede a
   profundidade, e sem ela a câmera do celular não entra no jogo.
3. O corte (de/até), as pistas (corpo, rosto, mãos, áudio), a câmera (a do celular, uma fixa ou a do jogo), a âncora (onde
   o ator fica na sala e para onde olha), o filtro 1€, os passos (o som `filme3d/passo.wav`) e a música baixa na fala.
4. Exporte:
   - **🎮 Em tempo real:** a cena `filme_nome` vai para o `cinematicas.json` (a marca `filme = {"nome", x, z, graus}`, o
     escuro, a música baixa nas falas e o fim). No próximo build o jogador ganha o clipe `f3d_nome` (o corpo, os dedos e a
     mandíbula), o `src/filme3d_ia.c` leva a câmera e o rosto e o disco leva `VOZ/F3Dnn.VAG` (o número do filme). No jogo:
     `cinematica_tocar("filme_nome")`. Fora de uma cena: `ps2.filme(nome, x, z, graus)`, `ps2.filme_tocando()` e
     `ps2.filme_parar()`.
   - **📼 Vídeo do console:** o MPEG-2 de 640x448 com o som Ogg Vorbis de 24000 Hz (o formato da intro) em
     `filme3d/saida/`. Para ser a intro, copie para `assets/video/intro.m2v` e `intro.ogg` (tocar no meio do jogo é a DT-331).
   - **🎞 MP4:** H.264 + AAC em `filme3d/saida/` (o enquadramento da lente do celular, se a tomada trouxe a lente).

Os dedos só aparecem no jogo se o personagem tem os ossos (`LeftHandIndex1`... ou `Indicador1E`...); o rosto, se tem a
mandíbula ou alvos de morph com o nome de uma feição (`jawOpen`...) ou de uma expressão do editor (`boca aberta`,
`sorriso`, `bravo`, `surpresa`, `olhos fechados`). A aba avisa o que não vai aparecer.

```bash
ps1cli filme3d exemplo exemplo.psmov3d
ps1cli filme3d importar projects_ps2/MeuJogo exemplo.psmov3d --distancia 2.55
ps1cli filme3d exportar projects_ps2/MeuJogo exemplo --modo jogo
```

Autotestes: `FILME3DTEST` (a conta do console num filme montado na memória) e `FILMEJOGO` (o filme do Studio no jogador de
verdade), na área `TESTE_FILME3D_TEMPO_REAL`; a rodada "filme 3D (54d)" do gate `ps2`.

## 65. Ver o mundo do jogo no Studio (21/10/2026)

A maioria dos jogos de PS2 desta engine monta as salas pelo Lua (o `entrar_sala` do `scripts/jogo.lua`), e não pelo
`cena.json`: era por isso que as abas não mostravam onde cada coisa nasce. Agora o Studio roda o script do jogo no Lua do
PC (sem o emulador; o `tools/ps2_lua/salas.lua --mapa`, a classe `Ps2MapaJogo`) e desenha o que cada sala põe.

- **🗺 Mundo → 👾 Spawns → 🌍 Mapa 3D:** a sala como o jogo monta (o terreno e os objetos), as portas em amarelo
  (`🚪 porta → destino`), o começo do jogador em azul (`🚩`, o `ps2.ir_para` do `novo_jogo`), as criaturas do script
  (`🧍 npc faroleiro (jogo.lua)`; as que só nascem com uma marca ligada dizem qual, como o cão do Farol) e os seus spawns
  (`👾`: vermelho = mob, verde = NPC, roxo = chefe; branco = o escolhido). **Clique numa marca 👾** para escolher o spawn
  na lista. **📍 Pôr no clique do mapa:** ligue e clique no chão; o spawn escolhido vai para lá (sem nenhum escolhido,
  nasce um novo ali). **🎯 Ir para:** a sala inteira, o começo, cada porta, cada spawn e cada criatura; a vista vai até
  lá. **🔄 Ler o mapa do jogo** relê depois de mudar o script. A sub-aba **🗺 Vista de cima** continua (arrastar o ponto,
  a roda gira), agora centrada na sala e com a planta dos objetos em cinza.
- **🗺 Mundo → 🎬 Cinemáticas:** em cima, a **prévia** da cena no mapa da sala (a câmera da cena, as faixas de cinema, a
  legenda de quem fala, o escuro e o flash), com **▶ Tocar**, **⏸ Parar** e **⏮ Começo**; embaixo, a **linha do tempo**:
  uma faixa por tipo de marca, cada marca um bloco do começo ao fim dela, a linha **verde** do começo, a **vermelha** do
  fim (a conta da engine: a marca `fim` ou o fim da última coisa que dura) e a **amarela** do tempo da prévia. Clique numa
  marca para escolher, arraste para mudar o tempo dela (de 0,1 em 0,1 s), clique no vazio para levar a prévia até ali. As
  contas da prévia são as do `cinematica.c` (`Ps2CinematicaPrevia`: a câmera desliza pelo suave `u*u*(3-2u)`).
- **🧱 Modelos 3D → Modelos:** escolher um **ator** na lista (o cão, a aranha, o faroleiro) abre o `.glb` dele na vista 3D,
  com a textura e os números (antes não mostrava nada); **👁 Ver na vista** ao lado de 🧍 Jogador abre o personagem do
  jogador. As pastas da Produção IA que só têm voz (o narrador) dizem que são voz, com as falas.
- **🧱 Modelos 3D → 📱 Captura → 📱 O app no celular:** onde está o APK (`tools/ps2_captura_android/app/build/outputs/apk/
  debug/app-debug.apk`), de quando é e se ficou **DESATUALIZADO** (o código do app mudou depois dele); **🔨 Gerar o APK
  novo** (o Gradle sem internet), **📲 Instalar no celular pelo cabo** (o `adb install -r`, com os passos da Depuração USB)
  e **📂 Abrir a pasta do APK**.

Testes: `Ps2MapaJogoTests`, `Ps2CinematicaPreviaTests` e `Ps2AppCelularTests` (no gate `ps2`).

## 66. O hardware em blocos e as lições de quem já fez um jogo (11/11/2026)

O diagrama de blocos do PS2, tirado do artigo "PS2 Game Development under Linux" (Universidade de Magdeburg, 2004; o
diagrama é de R. Green, "Procedural Rendering on Playstation 2", 2001), com os números arredondados dele e os exatos ao
lado. Nesta engine, tudo se faz no **PC com Windows**: o ps2dev compila no Git Bash, o Play! e o PCSX2 rodam o jogo e
o console recebe o jogo pela rede, pelo ps2link (seção 15). O kit de Linux do artigo (o disco rígido, o Linux no
console) não é usado aqui.

| Bloco | No diagrama | O número exato | Quem usa na engine |
|---|---|---|---|
| EE (a CPU) | 300 MHz, 128 bits SIMD | 294,912 MHz (299 nos modelos novos) | a lógica, o Lua, a montagem dos lotes |
| VU0 e VU1 | as unidades de vetor | a VU1 em paralelo com o EE | a VU1 desenha (`vu1.vsm`, seção 8) |
| Ligação EE → GS (GIF) | 64 bits a 150 MHz | — | os pacotes do quadro (`MUNDO_QWORDS_FIXO`) |
| DMA | 10 canais | — | as cadeias da VIF1 (`ESTRESSEDMA`) |
| IPU | o decodificador de MPEG | — | a intro em MPEG (seção 10) |
| Memória principal | 32 MB, 2 canais de 16 bits a 400 MHz | 3,2 GB/s | o jogo inteiro |
| GS (o vídeo) | 16 pixels em paralelo a 150 MHz | 147,456 MHz | a tela, o Z e as texturas |
| VRAM do GS | 4 MB, barramentos de 1024, 1024 e 512 bits | 4 MB de eDRAM | o `VRAMTEST`, o anel de texturas |
| IOP (o processador de entrada e saída) | 34 MHz, compatível com o PS1 | 36,864 MHz (33,8688 no modo PS1) | o controle, o cartão, o disco, o som |
| Ligação EE ↔ IOP (SIF) | 32 bits a 37,5 MHz | — | cada pedido ao IOP custa tempo do EE (`ESTRESSESIF`) |
| SPU2 (o som) | 48 canais, até 48 kHz | 2 MB de RAM de som | a seção 11 e os sons |
| USB, IEEE-1394, DVD, PCMCIA | as portas | — | o USB (seção 12) e o disco |

**O que o artigo ensina, no nosso jeito (Windows):**
1. **Meça na engine, não acredite em número de outra pilha.**
   - Os autores, com o kit de Linux e o PS2GL ainda em versão alfa, chegaram a 30 mil polígonos a 30 fps (50 mil a 25
     fps). A biblioteca tinha limites próprios: 600 triângulos no modo imediato, 7 listas de desenho, 49 objetos, 147
     texturas.
   - Esses limites eram daquela biblioteca de 2004, não do console nem desta engine. Aqui o `ESTRESSEDMA` manda 150 mil
     triângulos num quadro e o percurso mede o FPS de cada jogo (regra 5).
2. **O triângulo perto da câmera é cortado, nunca apagado.**
   - No PS2GL de então, um vértice fora do volume apagava o polígono inteiro, e o chão perto da câmera sumia. Os autores
     tiveram de subdividir o chão.
   - Aqui o EE corta o que cruza a borda ou o plano próximo (`recorte.c`), e a VU1 só recebe o que está inteiro dentro
     (ou corta ela mesma, com `RECORTE=vu1`). A prova é o `RECORTETEST`.
   - No desenho pelo ps2gl (seção 8), confira o chão perto da câmera na foto do gate.
3. **O relógio do jogo não pode depender do desenho.**
   - Lá, quem mandava no laço era o desenho, e a lógica ficava fora de compasso (quadros desenhados duas vezes, outros
     perdidos). A saída deles foi usar o som como relógio, com um buffer de 512 bytes a 48 kHz, isto é, 10,7 ms.
   - Aqui já é assim: a lógica dá um passo por VSync. Se o desenho cai para 30 fps, a lógica continua dando 2 passos
     por quadro mostrado (o autoteste `RITMO30` prova a queda e a volta para 60). Um módulo novo segue o mesmo: anda
     pelo tempo medido, nunca pelo número de voltas do laço.
4. **O 2D do jogo** (menu, texto, telas) vai na camada 2D da engine, desenhada pelo GS; o PS2GL de então não tinha 2D e
   os autores desenhavam quadrados com textura.
5. **O chão que acompanha a câmera.** Uma ideia do artigo que a engine ainda não tem: um chão mais dividido no centro e
   menos na borda, que anda junto com a câmera em degraus do tamanho da grade da textura (a textura não "escorrega"), com
   uma transparência que some na distância. Serve para áreas abertas sem fim visível.

A pesquisa e o que se conferiu: `docs/pesquisas/2026-11-11_ps2_linux_artigo.md`.

## 67. HTTPS no jogo: TLS 1.3 pelo curl e pelo wolfSSL (RM1 e RM2, 23/11/2026)

O equivalente de hoje ao que a Sony dava aos jogos online de 2002 (a configuração da rede e o SSL do Network Adaptor
Start-Up Disc): o jogo baixa de qualquer servidor HTTPS de verdade, com o certificado conferido. Serve para placar,
notícias, contas, atualização de conteúdo ou falar com um servidor seu na internet.

**Ligar no projeto:** a caixa "HTTPS no jogo" da aba 🌐 Rede & Jogo Online (o `"https": true` do `ps2projeto.json`), 💾
Salvar e compilar. O curl 8.17 e o wolfSSL 5.8.2 entram no jogo (TLS 1.2 e 1.3), com a placa de rede junto: **2,1 MB a mais
de programa** (medido: o programa vai de 5.932 KB a 8.050 KB e o heap de 16.563 KB a 14.445 KB). O wolfSSL é **GPLv3**: um
jogo distribuído com o HTTPS sai sob a GPL (para uso pessoal, sem problema).

**No Lua:**

| Função | O que faz |
|---|---|
| `ps2.rede_ligar()` | liga a placa com o `REDE.CFG` do cartão (o mesmo do lobby) ou o padrão (DHCP), sem abrir o lobby; devolve o nome do estado (`"esperando o IP"`, `"pronta"`, `"sem placa de rede"`, `"sem suporte"`, `"erro"`...) |
| `ps2.rede_estado()` | o nome do estado e a mensagem (o IP, ou o porquê do erro) |
| `ps2.https_pedir(url)` | começa um GET; devolve o número do pedido, ou `nil` e o porquê (sem o HTTPS no projeto, sem lugar livre, URL ruim). Até 4 pedidos ao mesmo tempo |
| `ps2.https_estado(n)` | `"esperando"`, `"andando"`, `"pronto"`, `"erro"` ou `"sem suporte"`; o código HTTP (200, 404...); a mensagem (o erro, ou a versão do TLS e a cifra) |
| `ps2.https_corpo(n)` | o texto da resposta (até 64 KB; o que passar é cortado e a mensagem avisa), ou `nil` se não está pronto |
| `ps2.https_soltar(n)` | libera o lugar do pedido |
| `ps2.ws_abrir(url)` | abre um WebSocket (`ws://` ou `wss://`, RM3) no mesmo espaço dos pedidos; devolve o número ou `nil` e o porquê. O estado pelo `ps2.https_estado(n)`: `"pronto"` é a ligação aberta, `"erro"` inclui a fechada pelo servidor |
| `ps2.ws_mandar(n, texto [, binario])` | manda uma mensagem (texto, ou binária com `true`); `true` se foi |
| `ps2.ws_receber(n)` | a próxima mensagem que chegou (até 8 KB cada; a maior é jogada fora e a mensagem do estado avisa), ou `nil` |
| `ps2.ws_fechar(n)` | fecha a ligação e solta o lugar |
| `ps2.enet_conectar(ip, porta)` | o ENet como cliente (RM4): liga a um servidor ENet 1.3 (`"192.168.0.10"`, só IP); `true`, ou `false` e o porquê |
| `ps2.enet_servir(porta [, jogadores])` | o ENet como servidor, até 4 jogadores (a partida em rede local entre consoles) |
| `ps2.enet_estado()` | `"desligado"`, `"conectando"`, `"conectado"`, `"servindo"`, `"erro"` ou `"sem suporte"`; a mensagem; os jogadores ligados |
| `ps2.enet_mandar(texto [, canal])` | manda a todos (no cliente, ao servidor): o canal 0 é confiável e em ordem (o padrão), o 1 é rápido, sem garantia; até 1 KB |
| `ps2.enet_receber()` | a próxima mensagem: o texto, o canal e o jogador (0..3); ou `nil` |
| `ps2.enet_sair()` | desliga avisando o outro lado |

```lua
function iniciar()
  ps2.rede_ligar()
end
function quadro(n)
  if not PEDIDO and ps2.rede_estado() == "pronta" then
    PEDIDO = ps2.https_pedir("https://example.com/")
  end
  if PEDIDO then
    local e, codigo, msg = ps2.https_estado(PEDIDO)
    if e == "pronto" then
      ps2.log("chegou " .. codigo .. " (" .. msg .. "): " .. #ps2.https_corpo(PEDIDO) .. " bytes")
      ps2.https_soltar(PEDIDO)
      PEDIDO = false
    elseif e == "erro" then
      ps2.log("falhou: " .. msg)
      ps2.https_soltar(PEDIDO)
      PEDIDO = false
    end
  end
end
```

**Como funciona por dentro** (o módulo `https`, no mapa da engine):

- o pedido anda um passo por quadro: o jogo não para esperando a internet;
- antes do primeiro pedido, a hora vem do SNTP (`pool.ntp.org`): o console não guarda a data, e o certificado só é
  conferido com a hora certa. Sem resposta do SNTP, o pedido vira erro, nunca um HTTPS sem conferir;
- as raízes de confiança são as da Mozilla (embutidas), conferidas dez por quadro no primeiro pedido;
- o DNS é do TCP/IP do IOP: na **primeira** vez de cada endereço o quadro espera a resposta do DNS (uma RPC); depois
  fica guardado. Um redirecionamento para **outro** endereço ainda não funciona (o mesmo endereço, sim).

**O WebSocket (RM3)** serve para o lobby e o bate-papo num servidor de hoje (qualquer servidor WebSocket com TLS). A
ligação fica aberta e cada quadro do jogo lê o que chegou, sem esperar; o curl responde sozinho ao ping do servidor.

**O ENet (RM4)** é a entrega confiável sobre UDP que muitos jogos em rede usam (MIT, o ENet 1.3 do ps2dev): canais, a
ordem e o reenvio ficam com ele. Vai em todo jogo com a rede (o `"online"` ou o `"https"`), ao lado do protocolo próprio
da engine (o do lobby, seção 61). O endereço é sempre um IP.

**A prova:** a rodada `https` do gate `ps2` (no Play!, sem rede) roda o `HTTPSTEST`, o `ENETTEST` (o CRC-32, o endereço, o
pacote confiável, o IP inválido recusado), o `WSTEST` (o curl com ws e wss, a
URL e a fila das mensagens) (o curl com o wolfSSL, a URL, a conta
do SNTP e as raízes) e o pedido pelo Lua até o erro "a rede nao esta pronta". O GET de verdade (`HTTPSREDE`) roda no PCSX2
com a rede ligada ou no console (RM6 da fila).

**O teste no console (RM6, 23/11):** num projeto com `"online": true` e `"https": true`, rode
`ps1cli ps2 entrega <projeto> --teste` com `REDE_TESTE=sim` e `REDE_SERVIDOR=<IP do PC>` no ambiente. A entrega continua
sem os autotestes do boot, mas roda só o `REDEIOP` (o DHCP e o OLA com o `ps1cli ps2 servidor` do PC) e o `HTTPSREDE`, e
grava as linhas no `RELATORIO/REGISTRO.TXT` da pasta `APPS/<NOME>_TESTE` do pendrive (a aba Apps do OPL).

## 68. Quem vem do Three.js (TJ1, 28/11/2026)

O que cada peça do Three.js vira no PS2. A cena não é montada a cada quadro como no navegador: a luz parada vem assada
(regra 29), as salas vêm do disco por streaming e o `quadro(n)` do Lua só mexe no que muda. A versão do PS1 está no
`docs/MANUAL_DE_USO.md` (seção 6, "Quem vem do Three.js").

| Three.js | PS2 (esta engine) |
|---|---|
| `Scene`, `Object3D`, `Group` (o grafo de cena) | as salas (a 🏠 Cena e o `cena.json`) com os objetos postos pelo Studio ou pelo Lua: `ps2.objeto`, `ps2.objeto_mover`, `ps2.objeto_esconder`; as entidades (`ps2.entidade`) |
| `PerspectiveCamera` | `ps2.camera_modo` (terceira, primeira), `ps2.camera_fixa` e `ps2.camera_trilho` por zona, `ps2.camera_suave`, `ps2.camera_parede` |
| `AmbientLight`, `DirectionalLight`, `PointLight` | a luz assada (`ps2.luz_assada`, `ps2.luz_assada_ambiente`) para o que não se mexe; `ps2.luz`, `ps2.luz_ambiente` e `ps2.luz_modo` só no personagem e no que se mexe perto da câmera (regra 29) |
| `GLTFLoader` (glTF/GLB) | `ps1cli ps2 importar` (`.glb`, `.gltf`, `.fbx`, `.obj`, `.ply`, `.dff`) e a aba Modelos do Studio |
| `AnimationMixer`, os clipes | o skin da VU1 com a mistura dos estados; `ps2.clipe` (com a máscara do tronco ou das pernas e o root motion) |
| `Material`, `Texture` | as texturas de 4 ou 8 bits na eDRAM de 4 MB (o `anel.c` sobe as que a sala usa) |
| `Raycaster` | `ps2.visao_paredes` e `ps2.ouvir` para a IA; o raio contra a cena no Lua (`ps2.raio`, o TJ5b) ainda está na fila |
| física (cannon-es) | o ODE (TJ5a): `ps2.corpo`, `ps2.corpo_material`, `ps2.corpo_empurrar` (esfera, caixa e cápsula, até 32) |
| `requestAnimationFrame` | `function quadro(n)` do `scripts/jogo.lua`, a 60 fps (regra 5; o jogo de ação a 30 fixos) |
| `Fog` | `ps2.neblina` (e `ps2.neblina_desligar`) |

## 69. O mundo que se mexe: o carro, o trânsito e a IA (o bloco MV, 28/11/2026)

A engine traz só a lógica; os números do carro, do motorista e da cidade são do jogo (não há carro padrão).

**O carro do jogador** (`ps2.veiculo`, o `veiculo.c`). Ele é um corpo rígido em 4 rodas de mola, com o pneu por tabela, o motor com câmbio, o freio de mão e a batida que capota e estraga:

```lua
local carro = ps2.veiculo.criar {
  massa = 1200, comprimento = 4.4, largura = 1.8, altura = 1.4, eixo_frente = 1.2, eixo_tras = 1.4, bitola = 1.5,
  montagem = 0.2, raio_roda = 0.3, mola = 30000, amortecedor = 3000, curso = 0.15, atrito = 1.0, atrito_deslize = 0.7,
  pneu = { 0, 0.35, 0.65, 0.85, 0.97, 1, 0.98, 0.95 },      -- a fração do atrito de 0 a 16 graus de deriva
  torque_max = 200, torque = { 0.6, 0.75, 0.88, 0.97, 1, 0.97, 0.9, 0.8 }, -- de 0 ao rpm_max
  rpm_lenta = 900, rpm_max = 6500, rpm_sobe = 6000, rpm_desce = 2500, marchas = 5,
  relacao = { 3.5, 2.1, 1.4, 1.0, 0.8 }, relacao_re = 3.3, diferencial = 3.9, eficiencia = 0.85,
  freio_max = 20000, freio_frente = 0.6, volante_max = 0.6, arrasto = 0.4, rolamento = 150,
  restituicao = 0.3, dano_limiar = 6000, dano_total = 30000, x = 0, y = 1, z = 0, rumo = 0 }
local yaw = 0
function quadro(n)
  if dirigindo then
    ps2.veiculo.dirigir(carro)                 -- R2 acelera, L2 freia (parado, a ré), R1 freio de mão, o analógico vira
    yaw = ps2.veiculo.camera_yaw(carro, yaw)   -- o yaw da câmera que segue, atrás do carro
    local i = ps2.veiculo.info(carro)          -- x, y, z, rumo, vel, rpm, marcha, dano, tombado, escorregando
    if i.tombado then ps2.veiculo.desvirar(carro) end
  elseif ps2.veiculo.pode_entrar(carro, jx, jz) and ps2.botao("triangulo") then dirigindo = true end
end
```

Os números acima são os do autoteste, não de um carro de verdade. Falta um campo e o `criar` dá erro com o nome dele. O chão é o do terreno da sala. Para sair do carro, `ps2.veiculo.saida(carro)` dá o ponto da porta, no chão.

**O trânsito** (`ps2.transito`, o `transito.c`). As ruas desenhadas viram o arquivo `RUA1`, gravado pelo `Ps2Malha` do Core: as faixas na mão da direita, os cruzamentos, os semáforos e a velocidade de cada rua. Os carros da IA seguem as faixas e guardam a distância do da frente pelo IDM (Treiber, 2000). Eles param no sinal, passam um por vez onde os caminhos se cruzam, desviam de obstáculo, nascem fora da vista e somem longe:

```lua
ps2.transito.malha(dados_rua1)   -- o RUA1 numa string
ps2.transito.params { a_max = 0.73, b = 1.67, T = 1.6, s0 = 2, comprimento = 5, largura = 1.8, fator_min = 0.8 }
ps2.transito.zonas { { x0 = 0, z0 = 0, x1 = 300, z1 = 300, carros = por_hora, pessoas = por_hora } } -- 24 números cada
ps2.transito.passo(jx, jz, olhar_x, olhar_z, hora, 80, 300) -- por quadro: povoa pelo orçamento da zona e anda
for i = 1, 32 do local x, z, rumo, v = ps2.transito.carro(i) --[[ desenhar ]] end
```

Os números do IDM no exemplo são os do artigo; o jogo escolhe os dele. São 32 vagas fixas. O tempo do EE de um passo sai em `ps2.transito.us()`.

**A IA de quem se mexe** (`ps2.ia`, sobre as entidades). `ps2.ia.cone(id, 90)` faz o inimigo só achar o jogador num cone de 90 graus à frente. `ps2.ia.fuga(id, 0.3)` faz ele fugir com 30% da vida. `ps2.ia.ouvir(x, z, raio)` faz quem ouve ir procurar pelo caminho, desviando das paredes. `ps2.ia.estado(id)` diz o estado: `"patrulha"`, `"perseguir"`, `"fugir"`, `"procurar"` e os outros. O inimigo que perde o jogador de vista vai procurar onde o viu pela última vez.

**A prova.** No gate `ps2`, os autotestes `VEICULOTEST`, `VEICULOBATIDA`, `VEICULOENTRA`, `TRANSITOTEST`, `TRANSITOCRUZA`, `TRANSITOORC`, `ENTIA` e `LUAMUNDO`, na área `TESTE_MUNDO_QUE_SE_MEXE`. No PC, `python tools/verify/sim_mundo.py` roda 10 minutos de trânsito na cidade de teste em 3 segundos, e reprova a batida entre IAs e o cruzamento travado. Ainda faltam:
- os pedestres (o MV5, que espera a multidão do U2 entrar no `main`);
- a cidade de teste desenhada no percurso a 58 fps.
