# O Three.js nas engines do PS1 e do PS2 e no Studio (17/11/2026)

O pedido do usuário: "ThreeJS verificar se é possível adaptar a biblioteca 3D para ambas as engines, com novas regras
diante de melhoramento e adaptada aos requisitos do hardware de cada engine ps1 e ps2 [...] e se é possível rodar o
threejs dentro de ambas as engines, sem haver necessidade de sair da engine e ir para algo externo."

Só análise (regra 1 do `CLAUDE.md`): nada foi implementado. Estado: **analisado, esperando o aval** (bloco TJ da fila).

## Resumo

| Pergunta | Resposta |
|---|---|
| Rodar o Three.js de verdade no jogo do PS1 | **Não dá.** |
| Rodar o Three.js de verdade no jogo do PS2 | **Na prática, não.** Um interpretador de JavaScript roda no PS2 (o AthenaEnv prova), mas o Three.js não tem com que desenhar lá, e seria mais lento e mais pesado que o C que já existe |
| Trazer as ideias do Three.js para as engines em C | **Quase tudo já existe** com outro nome. O que sobra é uma tabela de equivalência (TJ1) |
| Three.js no Studio | **Dá, com custo**: exige subir o Avalonia de 11.0.10 para 11.4 e o WebView2. **Não vale mais** que o Viewport atual, porque o Three.js não desenha como o console (TJ2, não recomendado) |

## 1. Rodar o Three.js dentro do jogo

**O que o Three.js exige.** Ele é uma biblioteca de JavaScript que desenha pelo WebGL ou pelo WebGPU de um navegador
(os renderizadores `WebGLRenderer` e `WebGPURenderer`, numa `<canvas>` do DOM; fonte: a documentação em threejs.org).
Sem esse contexto de desenho, ele só monta a cena na memória: não tem renderizador que fale com a GPU de um console.
As contas dele são em números do JavaScript (ponto flutuante de 64 bits) e em `Float32Array`.

**O PS1** (`docs/ps1/REGRAS_DO_PS1.md`, seção 1): R3000A sem unidade de ponto flutuante, 2 MB de RAM para tudo, a GTE em
ponto fixo, a GPU que só recebe primitivas 2D já projetadas. Faltariam as três coisas:
- **um interpretador de JavaScript**: não achei nenhum para o PS1. O menor que achei com número publicado, o Duktape,
  compila em cerca de 160 KB num ARM e roda "muito mínimo" com 32 KB de RAM (fonte: wiki.duktape.org, "How to run on
  bare metal"); no MIPS do PS1 **não medido**;
- **o próprio Three.js** carregado e interpretado: o código-fonte dele sozinho já disputa os 2 MB com o jogo inteiro
  (tamanho em bytecode **não medido**);
- **toda conta em ponto flutuante emulada por software** (o JavaScript não tem inteiro de ponto fixo), contra a GTE que a
  engine usa hoje (`engines/ps1/src/ps1_libgte.c`, `engines/ps1/include/math_fix.h`).

Conclusão: **impossível** dentro do orçamento do PS1, sem precisar medir.

**O PS2** (`docs/ps2/REGRAS_DO_PS2.md`, seção 1): EE com 32 MB, FPU só de 32 bits, VU1 e GS. Aqui um interpretador roda:
o **AthenaEnv** (MIT, já guardado como referência em `engines/ps2/terceiros/referencias/AthenaEnv-main/`) usa o
**QuickJS** modificado no PS2, com o seu próprio desenho 3D pela VU1 e o carregador de glTF `cgltf`. O próprio README
dele diz que acrescentou o número de 32 bits com o sufixo `f` (`15.0f`) porque o PS2 "só processa floats de 32 bits na
FPU": ou seja, o JavaScript comum (64 bits) roda em ponto flutuante emulado no EE. Mas:
- **o Three.js não rodaria nem assim**: o AthenaEnv não tem WebGL; seria preciso escrever um renderizador do Three.js que
  gerasse os pacotes do GS e da VU1, e isso é refazer o `mundo.c`/`vu1.c` dentro do JavaScript;
- **o custo**: o QuickJS mais o Three.js mais o heap do coletor de lixo, tirados dos 32 MB, e o quadro passando pelo
  interpretador. O AthenaEnv não publica o uso de RAM nem a velocidade no PS2: **não medido**. A única comparação achada
  entre QuickJS e Duktape é de um comentário (Frida 14.0: o QuickJS um pouco mais rápido e com cerca de um quinto da
  memória do Duktape), sem medida no PS2;
- **a regra 2 do PS2** (60 fps, nunca abaixo de 58) com o coletor de lixo parando o quadro é um risco que só uma medida
  diria; não há essa medida.

Conclusão: **possível em tese, sem sentido na prática**. O caminho de "JavaScript no PS2" já existe pronto (o AthenaEnv),
e ele não é o Three.js; o nosso jogo do PS2 já tem a linguagem de roteiro (Lua 5.4) dentro da engine.

## 2. As ideias do Three.js "aos moldes de cada console"

O que o Three.js organiza bem, e o que o projeto já tem para o mesmo papel:

| Ideia do Three.js | PS1 (C, PSn00bSDK) | PS2 (C, ps2sdk, Lua) | Studio / Core (C#) |
|---|---|---|---|
| Grafo de cena (`Scene`, `Object3D`, pai e filho) | `scene_manager.c`, `room_render.c` | `mundo.c`, `ator.c` | `src/Ps1Engine.Core/Scene/` |
| Câmera (`PerspectiveCamera`) | `camera_follow.c` | `camera.c` | `Viewport3DControl.cs` |
| Materiais e luzes | luz assada e N·L no `room_render.c`; sem material "PBR" (o PS1 não tem) | `luz.c`, `luz_assada.c` (3 luzes + ambiente) | `Core/Luz/LuzAssadaPrevia.cs` |
| Carregador glTF (`GLTFLoader`) | não carrega no console: o Studio converte para `.TMD`/`.CHR` | não carrega no console: o Studio converte (`modelos_ia.c`, `atores_ia.c`) | `Core/Scene/GltfReader.cs`, `Producao/IaGlb.cs`, `Ps2/Ps2Fbx.cs` |
| Animação (`AnimationMixer`, clipes) | `character.c`, `cutscene.c` (11 peças rígidas) | `ator.c` (clipes por estado, skin pela VU1) | `PreviaEsqueletoControl.cs` |

O que **não** se traz: o carregamento de glTF no console (o formato é texto + JSON + float; os consoles recebem o
formato pronto, convertido no PC, o que é o certo para 2 MB e 32 MB), a matemática em ponto flutuante no PS1, os
materiais PBR e os shaders (o PS1 não tem; o PS2 não tem shader moderno, `REGRAS_DO_PS2.md` seção 9).

O que **sobra** de útil: a **forma das APIs** como referência para quem vem do Three.js (TJ1): uma tabela "no Three.js
é X, aqui é Y" no manual de cada engine. Não muda código.

## 3. O Three.js no Studio

- **Dá?** O controle oficial `Avalonia.Controls.WebView` (o `NativeWebView`) virou MIT na versão 11.4.0 e usa o WebView2
  do Edge no Windows (fonte: nuget.org, pacote Avalonia.Controls.WebView; docs.avaloniaui.net). O Studio está no
  **Avalonia 11.0.10** (`src/Ps1Engine.Studio/*.csproj`): seria preciso subir a versão do Studio inteiro, e o controle é
  nativo por cima da janela (o problema do "airspace": menus e painéis do Avalonia não ficam por cima dele). Fica dentro
  do Studio, sem programa à parte, mas depende do WebView2 instalado no Windows.
- **Vale mais que o Viewport?** **Não.** O `src/Ps1Engine.Studio/Viewport3DControl.cs` (2.375 linhas) já é a prévia do
  console: o modo "Final Render" faz a conta do jogo do PS1 (a "Prévia PS1"), além do arame, sólido, normais e matcap. O
  Three.js desenha com a GPU do PC (textura corrigida pela perspectiva, cor de 24 bits, ponto flutuante): mostraria um
  resultado **mais bonito que o console**, e enganaria (regra 2 do `CLAUDE.md`). Para imitar o PS1 nele seria preciso
  escrever shaders próprios (o tremor dos vértices, a textura afim, os 15 bits, o dithering) que repetiriam o que o
  Viewport já faz em C#. O PS2 já tem a prévia própria (`Views/Ps2PreviaWindow.cs`, `Core/Ps2/Ps2Previa.cs`).
- **Quebra o quê?** A subida do Avalonia (11.0 → 11.4) toca todas as janelas, temas e testes de interface do Studio,
  no meio do bloco DS/DSU.

## 4. As regras novas

Se o usuário aprovar o TJ3, entram estas linhas:

- `docs/ps1/REGRAS_DO_PS1.md`, seção 6 (o que nunca entra): "Interpretador de JavaScript ou biblioteca 3D de navegador
  (Three.js e afins) no jogo: o PS1 não tem ponto flutuante nem RAM para isso. As ideias entram em C, em ponto fixo e
  pela GTE; os modelos chegam convertidos pelo Studio."
- `docs/ps2/REGRAS_DO_PS2.md`, seção 6: "O jogo não roda Three.js nem um segundo interpretador ao lado do Lua. JavaScript
  no PS2 só como projeto à parte (o AthenaEnv), nunca dentro do `engines/ps2/modelo3d`. Os modelos chegam convertidos
  pelo Studio, não em glTF lido no console."
- Nas duas: "A prévia do Studio mostra o que o console mostra: nada de renderizador do PC (Three.js, WebGL) como prova
  de como fica no console."

## 5. Os itens propostos (fila, bloco TJ)

| # | O quê | Vale? | Quebra | Tamanho | Riscos |
|---|---|---|---|---|---|
| TJ1 | A tabela de equivalência Three.js → engine (a da seção 2) no `docs/MANUAL_DE_USO.md` e no manual do PS2 | Sim, barato: ajuda quem vem da web | Nada (só documento) | P | Nenhum |
| TJ2 | Prévia pelo Three.js no Studio (WebView) | **Não recomendado**: repete o Viewport e engana sobre o console | Subida do Avalonia em todo o Studio | G | WebView2 no Windows; airspace; testes de interface |
| TJ3 | As regras da seção 4 nos dois `REGRAS_DO_*.md` | Sim: fecha a porta para essa ideia voltar | Nada | P | Nenhum (a engine do PS2 está congelada, mas é só documento) |
| TJ4 | Medir o AthenaEnv (QuickJS) no PS2 (RAM no início e por quadro) só para registro | Só se o usuário quiser o número; não muda a decisão | Nada na engine (fora dela) | M | Compilar o AthenaEnv; o PS2 congelado até o piloto |

## Atualização do mesmo dia: a janela web feita (TJ2) e as regras (TJ3)

O usuário esclareceu que o TJ2 é uma página dentro do Studio, sem abrir navegador de fora, e mandou fazer pelo caminho
que mexe menos. Feito: `src/Ps1Engine.Studio/Views/NavegadorWindow.cs` (Ferramentas → 🌐 Janela web), o WebView2 do
Windows (o pacote `Microsoft.Web.WebView2` 1.0.3179.45; o runtime 157 já estava no Windows) encaixado pelo
`NativeControlHost` do Avalonia 11.0.10, o mesmo jeito do DuckStation na aba Jogar. Teste: a página de exemplos do
Three.js abriu dentro do Studio, e o exemplo de animação com esqueleto desenhou pelo WebGL a cerca de 165 fps.

**Subir o Avalonia para a 11.4 seria melhor?** Não, para isso: o resultado seria o mesmo (o controle da 11.4 também usa o
WebView2 no Windows), e a subida toca todas as janelas, os temas e os testes de interface. Ela só valeria por outros
motivos, numa decisão à parte.

O AthenaEnv e o Tyra (os dois MIT pelo README; sem o arquivo de licença na cópia, `docs/ARQUIVOS_DE_TERCEIROS.md`)
estão só como cópias de estudo em `engines/ps2/terceiros/referencias/`: nenhuma linha na engine. A comparação peça por
peça é o TJ5.

## TJ5: o AthenaEnv e o Tyra contra a engine do PS2 (17/11, o aval do usuário: "Sim, TJ5 agora")

O usuário quer dentro da engine tudo o que os dois têm de bom em lógica e física, reescrito no nosso código (não os
projetos separados). Os dois são engines inteiras (cada uma com o seu `main`, o seu desenho pela VU1 e a sua memória),
então entra função por função. A comparação, pelo código guardado em `engines/ps2/terceiros/referencias/`:

| O que eles têm | De quem | A nossa engine | Decisão |
|---|---|---|---|
| Física de corpos rígidos (a biblioteca ODE, 2.050 linhas de ligação no `ath_ode.c`) | AthenaEnv | Só a colisão do jogador e das entidades com as caixas, as partículas e os impactos; nada de objeto solto que cai e rola | **Entra (TJ5a)**: o próprio ODE, sem mudança, e uma ponte pequena |
| O raio contra a cena (`physics/ray.cpp`) | Tyra | `Mundo_Raio` (`mundo.c`), já usado pela lanterna e pelo som atrás da parede, mas sem a função no Lua | **Entra (TJ5b)**, pequeno: `ps2.raio` para o roteiro (a mira, a visão do inimigo, o "tem parede ali?") |
| O recorte pela câmera (a malha inteira ou só as partes visíveis) e o recorte de triângulos na VU1 e no EE | Tyra | O recorte do EE (`recorte.c`), o corte pela neblina, a octree, os LODs, o desenho pela VU1 | Já existe |
| As contas pela VU0 | Tyra | `simd.c` | Já existe |
| O grafo de cena, o desenho em lotes e o carregador aos poucos | AthenaEnv | `mundo.c`, `ator.c`, `anel.c` | Já existe |
| As sombras projetadas | AthenaEnv | `sombra.c` | Já existe |
| O mapa de blocos 2D pela VU1 | AthenaEnv | `camada2d.c` e a engine 2D (item 51) | Já existe para o que os jogos usam |
| O vídeo MPEG, a rede, o teclado e o mouse USB | AthenaEnv | `mpeg.c`, `rede.c`, `-lkbd -lmouse` | Já existe |
| O carregador de glTF e OBJ no console | os dois | O Studio converte no PC | Não (mais pesado no console) |
| O JavaScript e o compilador de JavaScript para o R5900 | AthenaEnv | O Lua 5.4 | Não (regra 6 do `REGRAS_DO_PS2.md`) |

**A virada do mesmo dia:** o usuário pediu o código pronto deles, "sem recriar do zero", para evitar bugs de reescrita.
Os dois não entram inteiros (três `main`, três desenhos pela VU1 e três donos da memória no mesmo ELF quebrariam a
engine), mas o código pronto entra peça por peça. A ordem aprovada ("Sim, nessa ordem"): TJ5a a física do ODE, TJ5c o
recorte fino e a depuração do Tyra, TJ5d o carregamento e as sombras do AthenaEnv se forem melhores, TJ5e o mapa de
blocos 2D. O `corpos.c` próprio (que tinha passado no teste do PC) saiu.

**TJ5a feito:** o ODE 0.5 do `ps2sdk-ports` compilado sem mudar uma linha pelo `tools/ps2_setup/ode.sh` (licença BSD;
261 KB de código sem a colisão por malha, que pede o OPCODE de licença a conferir, DT-492; com ela seriam mais 302 KB),
instalado no ps2dev como o Lua, e a ponte `engines/ps2/modelo3d/src/fisica.c` (o mundo, as caixas da sala como paredes,
o contato, o dormir, a conta da memória e o autoteste `FISICATEST`), com o Lua `ps2.corpo*`. Os números do PS2 saem do
gate `ps2`.

## O Wangun (TJ6) e o Three.js como modelador

**O Wangun** (`Downloads/wangun-master`, trazido pelo usuário): um jogo de plataforma de navegador, inacabado, em
TypeScript (cerca de 480 linhas no núcleo e no ambiente), com o Three.js 0.145, o cannon-es (física), o Tween.js e o
Vite. Traz um gerente de cena, uma ilha, o capim por shader na GPU com instâncias, moedas e dois modelos `.fbx` e dois
`.glb` de origem não dita. **Não tem arquivo de licença**: sem ele, nada pode ser copiado. Para as engines não traz nada
novo: o PS1 e o PS2 não rodam shader de GPU (o capim deles já existe por outro caminho, a vegetação do bloco M), e o
gerente de cena e a física já existem em C. Não entra no projeto; pode ser aberto na janela web do Studio só para ver, se
for compilado com o Node e o Vite (programa de fora; não vale para isso).

**O Three.js serve para modelar e editar os modelos?** Pouco. Ele desenha e anima; o editor dele (threejs.org/editor)
importa um `.glb`, move, gira, escala, troca o material e exporta, mas não edita a malha (sem extrudar, sem cortar
arestas, sem desdobrar a UV, sem pintar os pesos). Para modelar peça por peça (regra 14), o Blender (com o MCP) e as
ferramentas estilo Blender do Studio já fazem muito mais. O valor dele no Studio é ver um `.glb` com a qualidade do PC
(e as páginas de exemplo e a documentação), pela janela web, sem programa de fora.

## O que falta (regra 3)

- O uso de RAM e o tempo do QuickJS no PS2 e o tamanho do Three.js em bytecode: **não medidos** (seria o TJ4).
- Não procurei a fundo um interpretador de JavaScript para o PS1; não mudaria a conclusão (o Three.js sozinho não cabe).

## Fontes

- Three.js, documentação dos renderizadores: https://threejs.org/docs/
- AthenaEnv (QuickJS no PS2, MIT): https://github.com/DanielSant0s/AthenaEnv e a cópia em
  `engines/ps2/terceiros/referencias/AthenaEnv-main/AthenaEnv-main/README.md` (seções "Features" e "Float32")
- Duktape em bare metal: https://wiki.duktape.org/howtobaremetal ; baixa memória:
  https://github.com/svaarala/duktape/blob/master/doc/low-memory.rst
- QuickJS: https://bellard.org/quickjs/ ; o comentário do Frida 14.0: https://brianlovin.com/hn/31966374
- Avalonia WebView (MIT desde a 11.4.0, WebView2 no Windows): https://www.nuget.org/packages/Avalonia.Controls.WebView/
  e https://docs.avaloniaui.net/controls/web/nativewebview
