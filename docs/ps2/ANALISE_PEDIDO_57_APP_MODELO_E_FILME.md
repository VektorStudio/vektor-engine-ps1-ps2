# Item 57: o app com Modelo 3D e Filme 3D (aval do usuário em 20/10/2026)

A visão do usuário: o **🧍 Modelo 3D** tira fotos e vídeos de todas as posições da pessoa com o celular, para o PC tirar
dela um 3D exato; o **🎬 Filme 3D** grava as falas e os movimentos, e no PC o personagem age do mesmo jeito (a posição no
editor de filme 3D, as falas, os gestos, as expressões, o fundo e os sons), saindo num formato que o PS1 e o PS2 rodam.
Correção dele: na linha do tempo do Filme 3D entra **só o flash**; tremor, filtros, partículas e os outros efeitos ficam
com as engines, no jogo.

Este documento diz o que foi feito, como foi provado, quanto tempo a máquina leva e o que só o celular de verdade prova.

## 1. O que foi feito

### A) A tela de escolha no app

| Antes | Agora |
|---|---|
| A abertura era a sessão do Modelo 3D (o roteiro de 10 etapas), com o botão "🎬 FILME 3D" no meio dos outros | A abertura (`InicioActivity`, `Inicio.kt`) tem dois botões grandes: **🧍 Modelo 3D** e **🎬 Filme 3D** |
| Um checklist e um manual para tudo | Cada modo tem a tela dele (`ModoActivity`) com o **passo a passo** numerado, a **voz** lendo ao abrir (e no botão 🔊), o **checklist** e o **manual** próprios (`Modos.kt`: `Guias.MODELO_VOLTA`, `Guias.MODELO_TRIPE`, `Guias.FILME`); o checklist de cada um fica guardado à parte |
| O manifesto só tinha o "modo" (1, 2, 3) | O manifesto leva o **tipo** (`modelo3d` ou `filme3d`) e o **jeito** do Modelo 3D (`volta` ou `tripe`); o pacote antigo vale pelo modo (3 = Filme 3D) |
| O Studio guardava tudo em `assets/captura` e avisava das tomadas | O Studio **roteia sozinho** (`RotaCaptura.cs`): as tomadas do Filme 3D vão para a aba 🎬 Filme 3D (cada `.psmov3d` vira um filme do `filme3d.json`); o Modelo 3D fica na lista da aba 📱 Captura com os botões 📐 Modelo 3D exato e 🧍 Gerar personagem. Vale pelo Wi-Fi e pelo `.zip` (Quick Share/Bluetooth) |

O Filme 3D ganhou a voz (ao abrir e "tomada gravada" no fim de cada uma; durante a tomada a voz fica calada, senão o
microfone gravaria a fala do app).

### B) O Modelo 3D exato

**No app, os dois jeitos de captura:**

1. **Jeito 1: outra pessoa anda em volta** (`ModeloVoltaActivity.kt`). Com o ARCore, a câmera é **compartilhada**
   (`SharedCamera`): o app monta o pedido do Camera2 com as **travas de fotogrametria** (as mesmas do `Camera.kt`, agora no
   `Travas`: 1/250 s, o ISO compensado pelo que o automático mediu, o branco preso) e o ARCore dá, a cada quadro, a **pose
   da câmera**, a imagem (a maior que o celular entrega para a CPU) e a **profundidade** quando o aparelho tem. A
   **cobertura** (`Cobertura.kt`): 3 voltas (peito, joelhos, acima da cabeça) × 36 fatias de 10°; uma foto só entra na
   fatia que falta, com a pessoa no meio da tela (até 20° de erro na mira), a 1 a 2,5 m e **nítida** (a variância do
   laplaciano do plano Y, `NitidezY`); a voz diz para que lado andar e quantas fotos faltam, e muda de volta sozinha
   (33 fotos por volta = **99 fotos**). No fim, a **volta do vídeo** (o CameraX em 1080p com as travas). Sem o ARCore, a
   câmera comum (as fotos na resolução cheia) e a **bússola** para o ângulo em volta. Tudo vai no pacote:
   `fotogrametria/poses.json` (a lente, o centro da pessoa, a altura do chão pelo plano do ARCore e, por foto, a pose, a
   volta, a fatia e a nitidez), `fotogrametria/fotos/*.jpg`, `fotogrametria/prof/*.d16` e `videos/volta.mp4`.
2. **Jeito 2: o celular no tripé, a pessoa gira** (a tela de antes, `MainActivity`): **mais vistas**, 6 s por quarto de
   volta (antes 4 s), 24 s a volta inteira.

**No PC** (`tools/captura_pc/fotogrametria.py`, `python -m captura_pc exato <sessão> <saída>`):

| Passo | Quem faz | Licença |
|---|---|---|
| As poses das fotos e a nuvem de pontos | **COLMAP 4.2.1** sem CUDA (os pontos SIFT na CPU, todas contra todas até 160 fotos, o mapeador; a lente do ARCore é a medida, a do jeito sem ARCore o COLMAP refina) | BSD-3 |
| A malha densa e a textura | **OpenMVS 2.4.0** pela CPU (`DensifyPointCloud`, `ReconstructMesh`, `TextureMesh`; uma malha exata e uma leve de até 60.000 triângulos com a textura refeita nela) | **AGPL-3.0, só uso local**: não vai com o jogo nem com o Studio distribuído; o jogo leva só a malha que sai dele |
| O ajuste fino | Código próprio: a semelhança (escala, giro, posição; o método de Umeyama, os piores 20% fora) que leva os centros das câmeras do COLMAP aos do ARCore põe a malha **em metros e de pé**; a **profundidade** do ARCore confere a escala (ou dá a escala quando não há poses); sem o ARCore, o "cima" é o eixo do anel das câmeras e a escala é a altura digitada no app. A pessoa é separada da sala pelo cilindro de 0,9 m em volta do centro e acima do chão; ficam os pedaços com 1% ou mais das faces (um braço afastado sai separado) | — |
| Os dois instaladores | `sh tools/fotogrametria_setup/instalar.sh` baixa os dois pacotes oficiais do GitHub, confere o SHA-256 publicado e instala em `tools/fotogrametria/` (fora do git) | — |

**No Studio** (`ModeloExato.cs`): a malha exata fica no projeto em `assets/modelo_exato/<sessão>/` (com o relatório) e
cada console recebe a reduzida pelas **ferramentas que já existem**: `IaHumano.Preparar` (a redução, a textura e o
encaixe do esqueleto da engine pelo `IaRig`), o editor de personagem (`PersonagemEditavel`, salvo ao lado como
`edicao.json` para ajustes no item 53) e o `ConstrucaoConsole`:

- **PS2:** o jogador até 4.500 triângulos, um ator até 2.000, até 30 ossos e 2 pesos por vértice (os botões 🧍 Exato →
  jogador e 🧑 Exato → ator na aba 📱 Captura);
- **PS1:** as peças rígidas do `CharacterBuilder` (até 1.500 triângulos) e o rosto em TIM de 4 bits
  (`ps1cli ps2 modelo-exato <sessão> [projeto] --ps1 <projeto do PS1>`).

A linha de comando faz tudo: `ps1cli ps2 modelo-exato <sessão> [projeto] [--jogador | --ator NOME] [--ps1 PROJETO] [--sem-gerar]`.

### C) O flash no Filme 3D

Conferido antes: a aba, a exportação e a engine (`Filme3dEstudio.cs`, `Filme3dRender.cs`, `filme3d.c`) **não tinham**
nenhum efeito. Feito:

- a **pista do flash** no filme (`Filme3dDef.Flashes`: o momento, quanto tempo some, a força de 0 a 1; até 7 por filme,
  validados) e a pista **Flash** na linha do tempo da aba, com ⚡ Flash aqui / ✖ Tirar o flash; `ps1cli filme3d flash`;
- **no vídeo** (MP4, o STR do PS1 e o MPEG-2 do PS2) e na prévia: o branco pintado em cada quadro (`Filme3dFlash`);
- **no tempo real do PS2:** a marca nova `flash = {alfa, segundos}` da cinemática (`cinematica.c`: o retângulo branco na
  camada 2D 28 que some em linha reta; `script.c` lê a marca); o autoteste `CINEMATEST` mede o branco no console
  (128 → 64 no meio → apagado; com o Start, nada); copiado para o MeuJogoPS2, o Farol e o MeshDepth pelo
  `ps1cli ps2 atualizar-engine --aplicar`;
- **no tempo real do PS1:** o fade "do branco" que a cena já tinha (`cutscene.c` soma o branco e ele some até o fim).
  No PS1 a força não muda nada: o fade do branco é sempre cheio.

### As opções (a permissão do usuário de 20/10 à noite: quando há mais de um caminho bom, os dois, organizados)

| Escolha | As opções | Onde |
|---|---|---|
| O ARCore do jeito 1 | **Compartilhada** (com as travas de exposição e de branco; o padrão) ou **normal** (as poses e a profundidade, sem as travas). Se a compartilhada não abrir no aparelho, o app troca sozinho para a normal e avisa; o `poses.json` diz qual valeu (`camera_ar`, `travas`) e o relatório do PC avisa quando as fotos vieram sem as travas | O botão ARCORE na tela do jeito 1 (guardado no celular) |
| A frente e o cima sem o ARCore | Achado numa rodada do `pytools` (5,95 cm de erro em vez de 0,6): a frente vinha de uma foto só e o cima do conjunto de todas as câmeras; sem as fotos da frente no COLMAP, a malha girava e inclinava (2° medidos). Agora o app grava o **ângulo exato** de cada foto em volta e a **volta** dela; a frente é a média circular de todos os ângulos (em volta do centro do círculo das câmeras) e o cima é a média das normais dos planos de cada volta. Medido: sem 9 fotos da frente (3 por volta), 0,59 cm, igual a com todas | `fotogrametria.py` (`_frente_pelas_fatias`, `_cima_das_cameras`), o `angulo` no `poses.json` |
| O centro da pessoa (DT-392) | **auto** (o que o app marcou; se ele ficar a mais de 30 cm do meio da pessoa na malha, vale o da malha, com aviso), **app** (só o do app) ou **malha** (o meio do anel das câmeras e a coluna de 10 cm mais cheia da malha). Medido: com o centro do app 1 m errado, o auto e o da malha cobrem 99,9% do corpo; só o do app, 2,7% | A caixa "Centro da pessoa" da aba 📱 Captura, `--centro` no `ps1cli ps2 modelo-exato` e no `python -m captura_pc exato` |

## 2. As provas

| O quê | Onde | Resultado |
|---|---|---|
| O app | `sh tools/ps2_captura_android/compilar.sh` (gradle `testDebugUnitTest assembleDebug`) | 38 testes, 0 falhas (10 novos em `ModeloEFilmeTest.kt`: os guias de cada modo, a cobertura com as 3 voltas e os 99 cliques, os motivos de recusa, a bússola, o `poses.json`, o `.d16` igual byte a byte ao do PC, as travas, a nitidez e o manifesto com o tipo) |
| A fotogrametria de verdade | `tools/verify/tests/test_captura_fotogrametria.py` (o `pytools`) | 10 testes. A sessão sintética do jeito 1 (72 fotos de 480×640 em 3 alturas, a pose e a profundidade como o ARCore dá) pelo COLMAP e pelo OpenMVS: 72 de 72 fotos com pose; as câmeras casam com as do "ARCore" em 0,3 cm; a profundidade confere a escala em 1,000; **a malha contra a verdade: 0,56 cm de erro médio, 90% abaixo de 0,76 cm, 99,9% da superfície coberta a menos de 1,5 cm, a altura 1,718 m contra 1,709 m, a largura com os braços 1,239 m contra 1,235 m**. Sem o ARCore (o cima pelas câmeras, a escala pela altura): 0,61 cm de erro médio |
| O Studio do PS2 | `tests/Ps2Engine.Tests` (`Ps2ModeloExatoTests`, `Ps2Filme3dFlashTests`) | o manifesto com o tipo, o pacote do filme indo sozinho para a aba, a malha exata virando o jogador (≤ 4.500) e um ator (≤ 2.000) lidos pelo leitor do jogo, a fotogrametria chamada com os argumentos certos; o flash na conta, na validação, na cinemática, na engine, na aba e pintado no vídeo |
| O PS1 | `tests/Ps1Engine.Tests` (`ModeloExatoPs1Tests`, `Filme3dTests`) | a malha exata nas peças rígidas (≤ 1.500) com o build do PS1 aprovando; o flash como o fade do branco da cena |
| A cadeia inteira com a malha de verdade | `ps1cli ps2 modelo-exato ... --sem-gerar --jogador --ator vizinho --ps1 ...` na malha que a fotogrametria fez das fotos sintéticas | PS2: 4.500 triângulos, 18 ossos, 10 animações; ator: 2.000; PS1: 1.500 triângulos em 12 peças rígidas e o rosto em TIM de 32×32 em 4 bits; 5,6 s |
| Os gates | `python tools/verify/verify.py dotnet ps2 auditoria docs pytools` | ver a seção 5 |

## 3. O tempo na máquina do usuário (Ryzen 7 5700X, 16 threads, 32 GB; a RX 9060 XT não entra: sem CUDA)

| Sessão | COLMAP (pontos + casar + poses) | OpenMVS (nuvem densa + malha + texturas) | Total |
|---|---|---|---|
| 72 fotos de 480×640 (o teste do `pytools`) | 3 + 14 + 13 s | 71 + 4 + 7 + 7 s | **124 s** |
| 99 fotos de 1080×1440 (perto do jeito 1 de verdade: 33 por volta) | 23 + 42 + 26 s | 110 + 11 + 42 + 12 s | **280 s (4 min 40 s)** |

Na sessão grande: 99 de 99 fotos com pose, as câmeras casando com as do "ARCore" em 0,14 cm, a malha exata com 272.700
triângulos, 0,52 cm de erro médio contra a verdade (90% abaixo de 0,77 cm), 100% da superfície coberta, a altura 1,722 m
contra 1,709 m. A parte pesada é a nuvem densa do OpenMVS (a CPU inteira). O OpenCL não entra: o pacote do COLMAP sem CUDA se apresenta
como "without GPU support" (a linha de versão dele) e o OpenMVS 2.4.0 de Windows vem em dois pacotes, o de CPU e o de
CUDA; nenhum dos dois traz um caminho por OpenCL. A máquina dá conta: o limite do Studio é 90 minutos.

## 4. O que só o celular de verdade prova (DT-390 a DT-395, sem marcar como feito)

| Dívida | O que falta |
|---|---|
| **DT-390** | O jeito 1 no Galaxy A52s 5G: a câmera compartilhada do ARCore abre com as travas (1/250 s, o branco preso)? Se não, o app cai sozinho para o ARCore normal (conferir que a troca acontece). Qual a maior imagem que o ARCore entrega para a CPU nele? A cobertura guia bem (a voz, as 3 voltas, as 99 fotos)? |
| **DT-391** | A profundidade do ARCore no A52s (o `acquireDepthImage16Bits`): vem? O PC confere a escala por ela; o tamanho e o formato só se veem no aparelho |
| **DT-392** | O centro da pessoa pela profundidade no meio da imagem (mais 12 cm) e a altura do chão pelo plano do ARCore: conferir numa sessão real (a malha separada da sala). Já tem a opção do centro pela malha (o "auto" troca sozinho), provada na sessão sintética |
| **DT-393** | O jeito sem o ARCore (a bússola e as fotos do CameraX): a bússola de um celular perto de metal erra; medir numa sessão real |
| **DT-394** | A fotogrametria de uma pessoa de verdade (a roupa, o cabelo, a pele lisa casam menos que o sintético): o tempo, as fotos com pose e a malha, medidos com a sessão do usuário |
| **DT-395** | A tela de abertura e as telas dos modos no aparelho (os botões grandes, a voz em português, o checklist e o manual de cada modo) e o roteamento do Studio com um pacote real dos dois tipos |

O roteiro está no guia do app, seção 8.2 ([CAPTURA_GUIA.md](CAPTURA_GUIA.md)).

## 5. As saídas dos gates

Rodados em 20/10/2026 no ramo `claude/loving-williams-3fa2fb` (o `ps2` com a trava dos emuladores):

```
[PASS] dotnet: aprovados=760 falhas=0 ignorados=0 [626.1s]
[PASS] pytools: 86 testes das ferramentas aprovados [316.1s]
[PASS] auditoria: PS2 e PS1: módulos, autotestes, API do Lua, opções do projeto e abas do Studio batem com os mapas [1.8s]
[PASS] docs: todos os caminhos citados existem; as skills do projeto batem com o plugin [0.3s]
[PASS] ps2: modelo3d compila e roda no Play! (...) e roda no PCSX2 com a BIOS do console (...); testes .NET do PS2: aprovados=338 falhas=0 [3487.6s]
        PS2ENGINE:CINEMATEST OK nas 24 rodadas que o rodam, 0 FAIL (o OK inclui a conferência do flash: 128 no começo,
        de 62 a 66 no meio, apagado no fim e nada com o Start; a mensagem do registro é cortada em 255 bytes, os números não aparecem)
        demo: PS2ENGINE:LUA PERCURSO FIM 101 pontos, media 60.0 fps, menor 60.0 fps, pior quadro 16.9 ms
        (a rodada "PCSX2 com rede" dá SKIP: a rede do PCSX2 está desligada por decisão do usuário, DT-160)
sh tools/ps2_captura_android/compilar.sh e gradle testDebugUnitTest --rerun: BUILD SUCCESSFUL, 38 testes, 0 falhas
```

Na 1ª rodada do `dotnet`, junto do `pytools`, o `SpriteFerramentasTests.FramesSavedInTheProjectAreReadBackByTheAtlasOfBothConsoles`
falhou uma vez (passa sozinho e passou na 2ª rodada inteira: 760/0); ele não usa nada deste item.

Depois das opções (o centro e o ARCore) e da correção da frente e do cima sem o ARCore, rodados de novo:

```
[PASS] pytools: 87 testes das ferramentas aprovados [352.7s]
[PASS] docs: todos os caminhos citados existem; as skills do projeto batem com o plugin [0.2s]
[PASS] auditoria: PS2 e PS1: módulos, autotestes, API do Lua, opções do projeto e abas do Studio batem com os mapas [0.2s]
[PASS] dotnet: aprovados=760 falhas=0 ignorados=0 [619.2s]
dotnet test tests/Ps2Engine.Tests (build com -warnaserror): Aprovado: 338, Com falha: 0
sh tools/ps2_captura_android/compilar.sh: BUILD SUCCESSFUL, 38 testes, 0 falhas
```

A engine do PS2 não mudou depois do gate `ps2` aprovado acima (só o C# do Studio e o Python do PC); por isso os testes
.NET do PS2 rodaram pelo `dotnet test`, sem as rodadas dos emuladores.

