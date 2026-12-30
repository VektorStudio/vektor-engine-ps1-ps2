# Manual de uso da Vektor Engine

**Nome (22/11/2026):** a engine de PS1 e de PS2 se chama **Vektor Engine** (antes, de 07/11 a 22/11, Rumble Dex Engine; no começo, PS1 Engine Studio). A troca foi só no que aparece, a pedido do usuário: o Studio, os executáveis da raiz (`PS1VektorStudio.exe` e `PS2VektorStudio.exe`), os jogos, o vídeo da marca e os documentos. Os nomes internos continuam: as pastas e os projetos `Ps1Engine.*`, o `ps1cli`, os marcadores `PS1ENGINE:`/`PS2ENGINE:` que os gates leem e os comentários do código gerado.

**Versão:** 1.0 (a Engine 1.0: o que ela faz e o que fica para a 1.1 em [ENGINE_1_0.md](ENGINE_1_0.md)) · **Atualizado em:** 2026-11-29
Cada seção diz a data em que a função entrou; a prova de cada uma está na linha de estado dela na fila. O que **não** está implementado está listado na seção 7.
**Primeira vez?** Comece pelo [GUIA_PASSO_A_PASSO.md](GUIA_PASSO_A_PASSO.md). Detalhes de hardware e de cada módulo: [DOCUMENTACAO_TECNICA_COMPLETA.md](DOCUMENTACAO_TECNICA_COMPLETA.md).

---

## 1. Instalação (Windows)

| Ferramenta | Usada para | Como conferir |
|---|---|---|
| GCC MIPS `mipsel-none-elf-gcc` 12.3 | Compilar o código do PS1 | `mipsel-none-elf-gcc --version` |
| `make` (w64devkit, em `C:\w64devkit\bin`) | Rodar os Makefiles | `make --version` |
| Python 3 | Masterizar o CD (`tools/cdrom_master.py`) e a esteira | `python --version` |
| .NET SDK 8 | Studio, CLI e testes | `dotnet --list-sdks` |
| DuckStation + BIOS SCPH-1001 | Rodar o jogo | Abrir o DuckStation uma vez e configurar a BIOS |

O GCC MIPS pode ficar em qualquer pasta. Os scripts de ambiente procuram, nesta ordem: a variável `PS1_GCC_BIN`, `tools/toolchains/ps1/bin`, o PATH e `%USERPROFILE%\Downloads\gcc-mipsel-none-elf-12.3.0-windows\bin`.

Para preparar o terminal (só na sessão atual; o PATH do sistema não é alterado):

```powershell
. .\tools\env.ps1
```

No Git Bash: `source tools/env.sh`.

Para conferir tudo de uma vez:

```bash
tools/bin/ps1cli.exe toolchain
```

Saída esperada: `OK` para `mipsel-none-elf-gcc`, `make`, `python` e `elf2exe`.

## 2. Abrir o Studio

```bash
ps1engine.exe
```

Abre o Studio Avalonia na **tela inicial**: continuar o último projeto (de PS1 ou de PS2), abrir uma pasta ou criar um projeto novo (primeiro o bloco **PlayStation 1** ou **PlayStation 2**, cada um com a sua engine, depois 3D; o 2D fica apagado até a documentação dele). Com `--project <pasta>` o Studio abre direto na janela da plataforma do projeto. Na janela do PS1, o título mostra a versão e o log mostra o caminho do projeto ativo. No fim da tela inicial (no PS1 e no PS2) fica o **📱 app no celular** (o PS2Scan3D da captura, do Modelo 3D e do Filme 3D): onde está o APK e se está em dia com o código do app, **🔨 Gerar o APK novo**, **📲 Instalar no celular pelo cabo** (o `adb install`; no celular, uma vez, a Depuração USB ligada nas Opções do desenvolvedor) e **📂 Abrir a pasta do APK**; os mesmos da aba 📱 Captura do PS2 e do alto da aba 🎬 Filme 3D da janela do PS1 (`Views/AppCelularPainel.cs`, 04 e 05/11/2026).

**Um executável por console (21/10/2026):** na mesma pasta `tools/bin/studio` ficam também o
**`PS1VektorStudio.exe`** e o **`PS2VektorStudio.exe`**. São o mesmo Studio, cada um com a tela inicial só do console
dele: o "Continuar" abre o último projeto daquele console, a lista mostra só os projetos dele e o "Novo projeto" já
começa nele. Cada um é um programa à parte: fechar um não fecha o outro. O `Ps1Engine.Studio.exe` continua com os dois.

**Na pasta raiz (22/10/2026):** o `PS1VektorStudio.exe` e o `PS2VektorStudio.exe` também ficam na raiz do projeto, cada um
um arquivo só (as bibliotecas vão dentro dele; precisa do .NET 8 instalado, como os outros), **pré-compilado**
(ReadyToRun: abre o projeto em ~2,2 s em vez de ~3,4 s, e a tela inicial em ~0,6 s). Ficam fora do git. Para
refazer depois de mudar o Studio (troque `EntradaPs1` por `EntradaPs2` para o outro):

```bash
dotnet publish src/Ps1Engine.EntradaPs1 -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:ValidateExecutableReferencesMatchSelfContained=false -p:PublishReadyToRun=true -o publicar_ps1
```

e copie o `.exe` de `publicar_ps1` para a raiz.

**Sempre atualizados (regra 26, 18/11/2026):** não precisa mais fazer isso à mão. No fim de cada turno do Claude Code, o
gancho do projeto (`.claude/settings.json`) roda o atualizador, que refaz o `PS1VektorStudio.exe` e o `PS2VektorStudio.exe`
da raiz, o Studio de `tools/bin/studio` e o `ps1cli` de `tools/bin` quando o código está mais novo que eles (pode estar
com o Studio aberto: o velho vira `.antigo` e o novo entra no lugar; feche e abra de novo para ver). O registro de cada
rodada fica em `tools/bin/atualizar_executaveis.log`. Para conferir ou refazer na hora:

```bash
python tools/atualizar_executaveis.py --conferir
```

```bash
python tools/atualizar_executaveis.py
```

### No Studio

| Ação | O que acontece de verdade |
|---|---|
| **F5 (▶ Jogar)** | 1) grava os arquivos modificados do editor; 2) gera os dados do grafo de salas; 3) valida os assets e copia para o CD; 4) compila (`make all iso`) mostrando a saída do GCC no log; 5) abre a imagem no DuckStation. Para no primeiro erro e mostra a mensagem real |
| **Ctrl+S / Salvar** | Grava os arquivos alterados no editor de código |
| **Salvar Como** | Copia o projeto para outra pasta (sem `build/`, `output/` e `.tmp/`) |
| **Compilar** (editor) | Lints rápidos no arquivo aberto e build real |
| **📝 Editor C/C++** | O editor de código é o AvaloniaEdit (22/10): abre o `main.c` inteiro sem travar, com os números de linha; Ctrl+Z/Ctrl+Y desfazem por arquivo; a conferência das regras de silício (float, alinhamento do DMA, malloc) roda quando você para de digitar |
| **Auditoria** | Roda `tools/verify/verify.py antifake assets` e mostra o resultado |
| **Verificar dependências** | Executa cada ferramenta e lista o que existe ou falta (não baixa nada) |
| **Telemetria** | Sem o jogo aberto: a RAM e o scratchpad do último build (lidos do `output.map`). Com o jogo aberto (▶ Jogar, 🔴 Ao vivo ou o botão do emulador): o que o jogo manda pelo TTY a cada 60 quadros: **CPU** em linhas de 263 (a dica mostra cada parte: sala, jogador, inimigos, barra), **GPU** os triângulos desenhados de quantos a sala tem, **RAM** a pilha, **FPS** o medido (os quadros do jogo pelo relógio do PC; vale com o emulador a 100%) e o que o custo do quadro (a CPU e a sobra da GPU) permite. A GPU em linhas é quanto ela ainda desenha depois que a CPU acaba ("GPU folgada" quando 0: a CPU é que pesa); SPU e VRAM o jogo não manda. Precisa do TTY no log do DuckStation (`[BIOS] TTYLogging` e `[Logging] LogToFile`, os mesmos do gate) |

## 3. Compilar e rodar pela linha de comando

Compilar o jogo de exemplo e gerar a imagem de CD:

```bash
ps1engine.exe build
```

Isso equivale a `make -C projects/MeuJogoPS1 all iso` e gera `projects/MeuJogoPS1/output/game.bin` e `game.cue`.

Abrir no DuckStation:

```bash
ps1engine.exe run
```

Build pela CLI, com assets preparados e validação do EXE e da ISO:

```bash
tools/bin/ps1cli.exe build projects/MeuJogoPS1
```

## 4. Assets

Coloque os arquivos-fonte em `projects/MeuJogoPS1/assets/` e converta com a CLI:

```bash
tools/bin/ps1cli.exe convert texture minha_textura.bmp projects/MeuJogoPS1/assets/textures/parede.tim --bpp 4
```

```bash
tools/bin/ps1cli.exe convert audio porta.wav projects/MeuJogoPS1/assets/audio/porta.vag
```

```bash
tools/bin/ps1cli.exe convert mesh sala.obj projects/MeuJogoPS1/assets/models/sala.tmd --scale 1024
```

| Entrada aceita | Saída |
|---|---|
| BMP 24/32 bits, até 1024x512 | TIM 4 ou 8 bpp (paleta por *median cut*) |
| WAV PCM 16 bits, mono ou estéreo | VAG (ADPCM do SPU) |
| OBJ, glTF/GLB, FBX binário, PLY | TMD (triângulos lisos com normal e cor por face, eixos convertidos para o PS1: Y para baixo); `--scale` = unidades por metro (padrão 1024, a escala do runtime) |

Para preparar o CD:

```bash
tools/bin/ps1cli.exe assets projects/MeuJogoPS1
```

### Viewport 3D (abrir e conferir modelos)

Na aba **🎮 Viewport 3D**: **📂 Importar modelo...** (ou arraste o arquivo para o viewport); cada malha vira um objeto da cena. **➕ Adicionar** (Shift+A) cria cubo, plano, cilindro, esfera ou cone. Edição como no Modo Objeto do Blender: clique seleciona, G/R/S movem/giram/escalam (X/Y/Z travam o eixo, um número dá o valor exato, Ctrl encaixa, Enter confirma, Esc cancela), Shift+D duplica, X apaga, Ctrl+P define pai, Ctrl+Z desfaz; ou use as ferramentas Mover/Girar/Escalar e arraste o gizmo. O painel da direita lista os objetos e mostra/edita posição, rotação e escala do ativo. **💾 Salvar cena** grava em `scenes/` do projeto. Lê **OBJ** (com cores do `.mtl`), **glTF/GLB**, **FBX binário**, **PLY** e **TMD**, já convertidos para os eixos do PS1. Navegação igual à do Blender: botão do meio (ou arrastar com o esquerdo) gira, Shift + arrastar move, roda dá zoom, Home enquadra, 1/3/7 = frente/direita/topo, 5 = perspectiva/ortográfica. O painel também mostra os limites do TMD (±32 m com 1 m = 1024) e a escala sugerida; **⚡ Compilar para TMD** exporta os selecionados (ou a cena) com as transformações aplicadas para `assets/models/`. Detalhes em [VIEWPORT_3D.md](VIEWPORT_3D.md).

**Tela em 4 vistas (04/11):** **▦ 4 vistas** (ou **Ctrl+Alt+Q**, o atalho do Blender) divide o Viewport em quatro: **Topo** em cima à esquerda, a vista livre de sempre em cima à direita, **Frente** embaixo à esquerda e **Direita** embaixo à direita. As três vistas fixas são ortográficas e não giram (arrastar move a vista, a roda aproxima, Home enquadra). Todas mexem na mesma cena: clicar escolhe, G/R/S, o Modo Edição (Tab) e o Ctrl+Z valem em qualquer uma. A sombra, o aramado e as texturas seguem a vista livre; a Prévia PS1 fica só nela. As abas 🏠 Cena e Modelos da janela do PS2 têm o mesmo botão.

**Pose: IK, grupos e espelho (04/11):** com um personagem na linha do tempo aparece a linha **Pose**. **🦾 IK**: arraste o braço, o antebraço, a coxa ou a canela e a mão (ou o pé) vai até o mouse; **I** grava a chave e Ctrl+Z desfaz o arraste inteiro. **Grupo** escolhe um membro inteiro (cabeça e tronco, braços, pernas). **Ctrl+C** copia a pose, **Ctrl+V** cola e **Ctrl+Shift+V** cola espelhada (o braço esquerdo no direito; o andar se faz pela metade). **📂 Abrir personagem...** abre um `.ps1char.json` de qualquer pasta com a textura, e **💾 Gravar na origem** grava de volta nele. No Hollow Creek, abra `projects/ValeDoEspinho/ferramentas/claire_trellis.ps1char.json` (é dele que o `gerar_mundo.py` faz o `characters/jogador.ps1char.json`). Detalhes em `docs/VIEWPORT_3D.md`, capítulo 7.

**Folha de chaves (04/11):** na linha **Chaves**, **📊 Folha de chaves** mostra uma linha por peça com um losango por chave: clique escolhe, arrastar move, **X** apaga, **Ctrl+C**/**Ctrl+V** copia e cola no quadro atual. **Suavização** muda como o movimento vai de uma chave até a próxima (Linear, Suave, Entrada, Saída, Constante). **🪞 Ciclo espelhado** faz o andar pela metade (a primeira metade vira a segunda com o lado trocado) e **👻 Fantasma** mostra em arame a pose da chave de antes e da de depois. Detalhes em `docs/VIEWPORT_3D.md`, capítulo 8.

**Pose e chaves no PS2 (04/11):** grave o personagem feito no Viewport como `assets/personagem/<nome>.ps1char.json` no projeto do PS2 (sem um `.glb` na pasta) e ele vira o personagem do jogo, com as animações e a suavização das chaves. Vai com as cores das faces, sem a textura. Detalhes em `docs/VIEWPORT_3D.md`, capítulo 7.

**Perfis de modelo 3D (04/11):** **📏 Perfil...** (painel Textura no PS1, prévia do objeto no PS2) mostra o orçamento do tipo do objeto (herói, NPC, inimigo, objeto, acessório, cenário) medido nos jogos do projeto, confere o objeto e o **✂ Reduzir para o perfil** corta os triângulos que passam. Embaixo, as 11 peças do PS1 com os nomes do Blender e do Mixamo. Detalhes em `docs/VIEWPORT_3D.md`, capítulo 14.

**Texturas padrão (04/11):** o pacote **Padrão do Studio** no **📦 Texturas CC0...** do painel Textura (PS1) e a lista **Textura padrão do Studio** no 🎨 Material do PS2: pele clara, média e escura, tecido, jeans, couro, madeira, metal escovado, pedra, terra, grama, tijolo, concreto e ferrugem, em 64 ou 128 px com 16 ou 256 cores. São feitas por código próprio (`src/Ps1Engine.Core/Textures/TexturasPadrao.cs`, ruído que repete na borda), sem imagem de ninguém e sem IA, e emendam nas quatro bordas. Gere de novo com `ps1cli texturas gerar-padrao` (`tools/texture_packs/padrao`). Num jogo, a textura só vai para o disco se você escolher, e tem de combinar com a filosofia dele.

**Modelos padrão (04/11):** os corpos base em `tools/modelos_padrao/`: o MakeHuman (CC0) sem roupa e sem cabelo, homem (`corpo_m_*`) e mulher (`corpo_f_*`), em 3 níveis, com o esqueleto de 53 ossos e os pesos. Os triângulos de verdade: 210, 414 e 868 no homem; 214, 432 e 856 na mulher (os nomes dizem o alvo: 300, 600, 1200; a redução simétrica do Blender fica abaixo). No PS2, um deles em `assets/personagem/` é o personagem do jogo; no PS1 vai pelo `tools/glb_para_ps1.py` (as 11 peças). Para gerar de novo: `blender -b -P tools/blender/corpo_base.py -- <0 mulher..1 homem> 300,600,1200 tools/modelos_padrao <prefixo>`. Roupas e cabelo são peças à parte (regra 14) e ainda não foram feitos (DT-447). A forma dos corpos espera a sua aprovação.

**Captura de movimento pela webcam (04/11; a duração, o temporizador e a prévia desde 05/11):** com um personagem escolhido, **📷 Captura** na linha do tempo grava pela webcam ou abre um `.bvh`/`.glb`, e o movimento vira um clipe novo do personagem (as 11 peças do PS1; Ctrl+Z desfaz). Pela linha de comando, de um vídeo: `tools/captura_webcam/.venv/Scripts/python.exe tools/captura_webcam/webcam_bvh.py --entrada video.mp4 --saida andar.bvh`. No PS2, o `.bvh` entra pelo **🦴 Passar animação** da aba de modelagem. O ambiente da captura se cria uma vez com `tools/ia/python312/python.exe -m venv tools/captura_webcam/.venv` e `tools/captura_webcam/.venv/Scripts/python.exe -m pip install mediapipe`. Uma câmera só vê um lado do corpo: os movimentos de frente para a câmera saem melhores. No menu do 📷 Captura escolha a **⏲ duração** (5, 10, 20, 30 ou 60 s) e o **⏱ temporizador** (3, 5, 10 ou 12 s). Ao gravar abre a **prévia** da webcam com a **caixa do que fazer** no canto, em letras grandes, para seguir sem fone e de longe: **PREPARE-SE** (com o número da contagem no meio), **FAÇA O MOVIMENTO** (com os pontos do corpo por cima e um aviso se o corpo sair da imagem) e **PRONTO! Pode parar**. A contagem também é falada pela voz pt-BR do Windows, com bipes. Esc para a gravação. No PS2, o mesmo fica na aba 🧱 Modelagem 3D: **🎥 Gravar pela webcam → clipe**, ao lado do 🦴 Passar animação, com a duração e o temporizador; o `.bvh` fica em `assets/captura_webcam/` e vai para o personagem escolhido com o nome do clipe.

**Editor de UV (04/11):** **✏ Editor de UV...** na seção UV do Inspetor (PS1) ou **✏ Editar a UV...** na prévia do objeto (PS2) abre a UV numa janela grande, com o modelo em 3D ao lado. Clique escolhe um ponto, a caixa escolhe vários, duplo clique escolhe a ilha; arraste para mover (de texel em texel), e use **Girar**, **Escalar**, **Espelhar**, **▦ Encaixar no pixel** (o byte do PS1 exato) e **🧵 Costurar** (junta as arestas separadas, que aparecem em vermelho). **✔ Aplicar** manda a UV para o objeto. Detalhes em `docs/VIEWPORT_3D.md`, capítulo 9.

**Pintar na malha (04/11):** **🖌 Pintar na malha...** na seção UV do Inspetor (PS1) ou na prévia do objeto (PS2) abre o modelo com a textura e um pincel: clique ou arraste no modelo para pintar na cor da paleta, **💧 Conta-gotas** pega a cor de um ponto e **🪣 Balde** enche uma área da mesma cor. **Ctrl+Z** desfaz o traço. **💾 Gravar** troca a TIM da biblioteca (PS1) ou o PNG do objeto (PS2). Detalhes em `docs/VIEWPORT_3D.md`, capítulo 10.

**Folhagem (04/11):** **➕ Adicionar → 🌿 Folhagem...** (PS1) ou **🌿 Folhagem...** na aba 🏠 Cena (PS2) enche um volume (caixa ou moita) de tufos de cartões cruzados com a textura da folha. Escolha quantos tufos, o tamanho, os planos e a semente; a prévia mostra os triângulos. No PS1 a malha vai para o cenário da sala (o jogador passa por ela) e alguns tufos viram sprites que olham para a câmera. No PS2 um tufo vira objeto do projeto e é repetido na sala, com giro e tamanho variados. No PS2 a parte transparente do PNG não recorta (DT-446): use uma folha sem fundo transparente. Detalhes em `docs/VIEWPORT_3D.md`, capítulo 11.

**Material do console (04/11):** **🎨 Material...** no painel Textura do Viewport (PS1) ou na aba 🏠 Cena com um objeto escolhido (PS2) junta numa janela o material que o console faz e mostra o custo. No PS1: textura, repetição, mistura, decalque e reflexo, com a VRAM da textura e os triângulos desenhados. No PS2: a textura como o build a converte (lado, bits, cores, VRAM) e o botão para trocar a imagem. Detalhes em `docs/VIEWPORT_3D.md`, capítulo 12.

**Modelagem extra (04/11):** no Modo Edição (Tab), a tecla **2** escolhe arestas; **I** faz o inset das faces, **Ctrl+B** chanfra a aresta, **Ctrl+R** corta um laço em volta, **P** separa as faces num objeto novo e **H** esconde faces (Alt+H mostra). No PS1 os botões ficam no painel Editar malha; no PS2, em **✏ Editar a malha...** na prévia do objeto, com o Gravar que grava o modelo. Detalhes em `docs/VIEWPORT_3D.md`, capítulo 13.

**Prefabs (30/10):** **📦 Salvar prefab** guarda os objetos escolhidos (a malha, a textura, a colisão, o papel no jogo, a mistura, os filhos) em `prefabs/NOME.prefab.json` do projeto, com o nome do objeto ativo; **📦 Inserir prefab...** põe uma cópia no ponto para onde a câmera olha, em qualquer sala ou cena (Ctrl+Z desfaz). A cópia posta é solta: mudar o prefab depois não muda as já postas. Junto: o **Shift+D** passou a copiar todos os campos (antes a cópia perdia a colisão, o terreno, o material, o reflexo, a mistura e o decalque).

**Biblioteca de modelos da engine (30/10):** os modelos de pacotes de artista e os próprios da engine ficam em `biblioteca/pacotes/<pacote>/` (fora do git, como os samplers): cada modelo é um prefab já cortado para o PS1, em pé na origem, com a textura em `texturas/`, o `LICENCA.txt` do pacote e o `pacote.json` ("Comercial": pode ir num jogo vendido; "Credito": o que vai no LEIAME). **📚 Biblioteca...** no Viewport põe um modelo no ponto para onde a câmera olha; a textura vira TIM do projeto em 64 px e 16 cores (2 KB da VRAM) e o crédito vai para `creditos_biblioteca.json`. Um pacote sem licença comercial conferida é recusado. Pelo terminal:

```
ps1cli biblioteca importar <arquivo|pasta> --pacote NOME [--triangulos 400] [--altura M] [--licenca LICENCA.txt] [--comercial sim|nao] [--credito "..."]
ps1cli biblioteca listar
ps1cli biblioteca previa <pacote|pacote/nome> folha.png
ps1cli biblioteca por <projeto> lista.json
```

O importador lê GLB, glTF, OBJ e FBX (o FBX passa pelo conversor para GLB; a textura que o FBX cita e não veio junto é achada pelo nome no pacote, `<modelo>_<material>_Albedo.png`). Os modelos próprios (árvores, arbustos, capim, pedras, toras, fogueira, muro, cerca e cruz) saem do `tools/modelos_proprios.py`, com a malha e a textura feitas por código: usam-se no lugar dos pacotes baixados sem licença. As músicas dos pacotes ficam na biblioteca da aba Músicas (`DocumentaçãoExterna/sounds/Agrupados`). No Hollow Creek, o `ferramentas/ambientacao.py` (chamado pelo `gerar_mundo.py`) põe os objetos de cada sala pelo orçamento dela (o robô de QA e a sombra da lanterna mostram o custo). O lugar "fixo:x,z,giro" da receita põe um objeto num ponto da história (os carros, 31/10): ele assenta na média do chão embaixo das rodas, inclina de frente para trás pela rampa e vem antes do resto da sala, que desvia dele. Os carros são do pacote `GGBotCars` (PSX Style Cars de GGBotNet, CC0), cortados para 180 a 220 triângulos.

### Inspetor de Modelos (painel à esquerda do Viewport)

O painel **▼ Inspetor de Modelos** (clique no título para recolher) muda só o que o Viewport mostra, nunca o jogo:
- **WIREFRAME**: a cor do aramado dos objetos não escolhidos (⊘ = a padrão; preto, cinza, vermelho, azul, verde, amarelo) e **Lado único** (esconde as faces de costas também na edição, como o console faz).
- **RENDERIZAÇÃO → Final Render**: liga/desliga a Prévia PS1 (o que o console mostra).
- **CANAIS DE MATERIAL**: **Cor Base** (cor/textura sem luz) e **Metalidade**, **Rugosidade**, **Especular F0** (o valor em cinza). Os controles deslizantes mudam o material de prévia dos objetos escolhidos (com desfazer; salvo na cena). **O PS1 não tem PBR**: esses três valores são só para conferir o modelo no Studio e a exportação nunca os leva.
- **GEOMETRIA**: **Matcap** (esfera de argila pela normal: mostra a forma sem depender da luz), **Wireframe** (arame por cima) e **Normais de vértice** (a direção de cada vértice como cor: X vermelho, para cima verde, Z azul; mostra faces viradas e quinas duras).
- **Overdraw (GPU)** (30/10, na GEOMETRIA): quantas vezes a GPU do PS1 pinta cada pixel da vista. Ela não tem z-buffer: tudo o que está de frente é pintado, mesmo o que fica atrás de uma parede. Azul 1 camada, verde 2, amarelo 3, laranja 4, vermelho 5 a 7, branco 8 ou mais; as faces de costas não contam (o NCLIP do console). No alto do Viewport: a média de camadas, a parte da tela coberta, o pior pixel e quanto da tela tem 4 ou mais. Muito vermelho é taxa de preenchimento gasta à toa: junte paredes de trás, apague faces que nunca aparecem ou divida a sala.

Clicar de novo num canal volta à vista padrão.

**UV DA FACE** (no mesmo painel): a textura do objeto com a UV dele; no Modo Edição (Tab, 3), clique numa face para ver a UV de cada canto (fração, bytes do PS1 e setor) e as regras de textura. **➕ Humanoide de teste UV** põe um boneco em pose T com a textura xadrez numerada (256×256, 16 cores). Regras, UV própria e a tabela de coordenadas em [UV_E_TEXTURAS.md](UV_E_TEXTURAS.md).

### Editar a malha (Modo Edição)

No Viewport, clique no objeto e aperte **Tab** (ou **✏ Editar malha**). **1** escolhe vértices, **3** escolhe faces; clique (Shift soma), **B** para caixa, **A** tudo. Depois: **G/R/S** mexem nos escolhidos (X/Y/Z travam o eixo, um número dá o valor exato), **E** extruda (puxa as faces para fora), **F** cria face com 3 ou 4 vértices, **M** junta vértices, **X** apaga, **Alt+N** vira as faces, **Subdividir** no painel. **Simetrizar X** (ou **Z**): modele
só a metade do lado +X e ela vai espelhada para o outro lado, soldada no meio; as faces que atravessam o meio são
cortadas nele (fica o lado +X, com a UV na proporção). **UV automática**: as faces escolhidas (ou todas) ganham UV, cada lado da
peça uma ilha, arrumadas sem sobrepor e na mesma escala; depois é só pôr a textura. A cor é por face: escolha as faces e clique numa cor da paleta (ou digite "R G B" e **Pintar**). O painel avisa se a malha tem algo que o PS1 não desenha bem. **Tab** volta ao Modo Objeto; Ctrl+Z desfaz cada passo. Lista completa em [VIEWPORT_3D.md](VIEWPORT_3D.md).

### Personagens e animação

No Viewport: **Adicionar → 🧍 Personagem pronto → Soldado** (ou Humano). Ele já vem com **parado, andar, correr, mirar, atirar, ser atingido e morrer**. Clique numa peça e a **linha do tempo** aparece embaixo do viewport: escolha o clipe, **Espaço** toca, **←/→** passam quadro a quadro. Para mudar uma animação: vá ao quadro, gire a peça (R ou o gizmo) e aperte **I** (chave); **Alt+I** apaga a chave. **＋ Clipe** cria uma animação nova a partir da pose atual. Dê o nome **Jogador** ao personagem (F2 na raiz) e clique **💾 Salvar personagem no projeto**: no jogo, ele vira o jogador (↑/↓ andam para onde ele olha, ←/→ giram, Círculo corre, R2 mira, X atira). O F5 grava de novo os personagens que já foram salvos.

**A mistura das animações (item 52d):** no jogo, o jogador não pula de uma pose para outra: parado, andar e correr se
misturam pela velocidade (a troca leva uns 0,3 s), e nas curvas correndo o corpo inteiro inclina para dentro (até 8 graus)
e volta reto. Se o personagem tiver os clipes **"lado esquerdo"** e **"lado direito"** (crie com esses nomes na linha do
tempo), andar de lado mistura com eles; sem eles, anda de frente como antes. Não há o que ligar: vale para todo
personagem do jogador que tem "parado" e "andar".

### Vida, zonas de perigo e inimigos

No jogo, a barra de vida fica no alto à esquerda. **Zonas de perigo:** no painel **Sala do jogo** do Viewport, **＋ Zona** cria uma área que tira vida por segundo (fogo, ácido, espinhos, elétrico) — ponha um bloco colorido no chão para o jogador ver o perigo e use **Área da zona = objeto ativo**. **Inimigos:** **Adicionar → 🧍 Personagem pronto → Cão monstro / Pessoa estranha / Corvo / Aranha gigante** na cena da sala; o painel **Perfil do personagem** ajusta vida, dano, velocidades, visão, alcance e voo. No jogo: R2 mira, X atira; com a vida a zero aparece **FIM DE JOGO** (START volta ao título). Detalhes em [COMBATE_E_INIMIGOS.md](COMBATE_E_INIMIGOS.md).

**Spawns (quantos e quando os inimigos aparecem):** no mesmo painel, os campos em amarelo valem para o inimigo posto
numa sala:

- **ao mesmo tempo**: quantos deste vivos juntos (1 a 8);
- **no total**: quantos nascem enquanto o jogador está na sala (0 = sem fim; o padrão 1 é o de sempre);
- **nasce quando o jogador chega perto** e **perto m**: em vez de nascer ao entrar, nasce quando o jogador chega a
  essa distância;
- **espera s**: o tempo entre um nascer e o próximo (o que morre dá lugar a outro depois da espera);
- **uma vez só**: vencidos todos os do total, não voltam mais, nem depois de carregar o save (o cartão guarda; até 64
  no jogo inteiro).

A sala aceita até 8 inimigos vivos ao mesmo tempo (somando os de cada spawn) e avisa acima de 6, que pesam no
processador do PS1. Prova: `SPAWNTEST OK` no gate do emulador.

### Salas do jogo no Viewport 3D

O mundo do jogo fica em `rooms.json` (salas e portais); o **🗺 Grafo de Salas** e o Viewport editam o mesmo arquivo.

1. No Grafo de Salas, crie as salas e ligue-as (cada ligação é um portal).
2. No Viewport, escolha a sala em **Sala:** — a cena dela (`scenes/sala_<id>.ps1scene.json`) abre. Monte o cenário com formas (Shift+A) ou modelos importados.
3. Em **Papel no jogo**, marque o que é **Cenário** (vai no modelo da sala), **Entidade** (objeto do jogo, como um baú) ou **Câmera do jogo**. Para criar a câmera: posicione a vista e use **Adicionar → 🎥 Câmera do jogo**. **🎥 Olhar por ela** (no grupo Câmera do jogo) mostra a sala como o PS1 vai mostrar (Prévia PS1 com a luz e a neblina da sala).
4. No painel **Sala do jogo**: limites da sala em metros (ou **Limites = cenário da cena**), atmosfera e portais. Para o portal, ponha um cubo na porta, selecione-o e clique **Área do portal = objeto ativo**; **chegada** é onde o jogador aparece na outra sala. As caixas verdes, laranja e azuis no viewport mostram tudo isso.
5. Aperte **F5**: a cena é gravada, o mundo é gerado (modelo de cada sala, entidades, câmera, portais) e o jogo abre no emulador. Se a sala passar do orçamento do PS1, o build para e o log diz o motivo.

Pela linha de comando, `ps1cli assets projects/MeuJogoPS1` faz o mesmo passo de geração do mundo.

### Objetos prontos

**Adicionar (Shift+A) → 🏠 Objetos prontos** traz paredes (inteira, com porta, com janela), porta, escada, casa pequena, caixa, barril, mesa, cadeira, cama, poste, árvore e cerca, leves e sem textura; eles entram no chão embaixo do alvo da câmera. Ponha textura pelo painel Textura. Lista com medidas e triângulos em [OBJETOS_PRONTOS.md](OBJETOS_PRONTOS.md).

### Painel 🎯 Ação do objeto (07/11/2026)

Clique num modelo no **Viewport 3D** e, na barra de botões, em **🎯 Ação do objeto**. Escolha o que ele faz quando o jogador chega perto e aperta o botão de interagir, e clique em **✔ Pôr no modelo**:

- **💬 Mostrar mensagem:** até 3 linhas ("A PORTA ESTÁ TRANCADA", "NÃO POSSO ME DISTRAIR"). A fonte, a cor, o tamanho (escala) e o efeito vêm do **estilo** escolhido; **🔤 Criar ou editar estilos** abre a aba Fontes e títulos.
- **🔑 Pegar item:** o nome e o número. O modelo vira entidade e some quando é pego.
- **🚪 Abrir porta:** a sala de destino, onde o jogador chega, o item que tranca (0 = aberta) e a mensagem de trancada. Com **O modelo gira ao abrir**, é o seu modelo que abre. **📍 Pôr a origem na dobradiça** faz ele girar pela borda em vez de pelo meio. A sala nova é lida do CD durante a abertura e a tela de carregamento, sem parar o jogo.
- **🔒 Cadeado com chaves:** de 1 a 4 números de item. Com todas, ele libera a porta escolhida, mostra sua mensagem e pode gastar as chaves, ligar a flag de um puzzle e tocar uma **cena de perto** (o id de uma cutscene). Sem todas, mostra a mensagem de chave faltando.

- **🪝 Gancho:** o jogador aperta o botão perto do modelo e voa até o destino, nesta sala ou em outra. Serve para gancho, tirolesa ou salto longo. O **arco** é quanto o voo sobe no meio e **quadros** é a duração (60 = 1 s). Para marcar o destino, clique no modelo de chegada, use **📍 Usar o pé do modelo selecionado**, clique de novo no modelo de saída e em **✔ Pôr no modelo**. Na mesma sala, um cabo liga o jogador ao destino durante o voo. A pose vem dos clipes **mirar** e **pular** do personagem, e um som chamado `GANCHO` toca se o projeto tiver. Para outra sala, o jogador sobe o arco e a sala nova entra com a tela de carregamento. O voo não testa colisão no caminho: confira se a linha até o destino está livre. Se o ponto de chegada não tiver chão, o jogador cai. Morrer, entrar numa cena ou trocar de sala no ar encerra o voo.

**O botão:** o padrão de interagir é QUADRADO. No fim do painel dá para trocar por X; quem já usava esse botão (o tiro, no padrão) fica com o antigo.

**Puzzle:** o cadeado liga uma flag, e o `eventos.ps1s` reage com `se_flag N`. Toda interação também responde a `quando interagir SALA N`. O painel não cria o puzzle em si.

**Porta de volta:** o painel cria só a ida. Para voltar, faça o mesmo no modelo da outra sala.

Um projeto antigo precisa do **Atualizar engine** para o modelo da porta girar e o estilo da mensagem valer. Sem isso, a porta continua abrindo com a animação antiga.

### Painel 🌄 Ambientação da sala (07/11/2026)

Na aba **Viewport 3D**, escolha a sala e clique em **🌄 Ambientação**, na barra de botões. O painel abre ao lado do Viewport, que mostra o resultado na hora, sem abrir o jogo.

- **Pôr e tirar:** marque ou desmarque neblina própria, cor da neblina, clima e neblina em imagem. Digite o número exato ou use as setas.
- **Luz, eco e som:** luz da sala, luz ambiente, eco à mão ou pelo tamanho da sala, som ambiente e faixa do CD. Os botões tiram as poças ou as luzes pontuais.
- **Receitas:** aplique uma pronta (Limpo, Neblina densa, Escuro, Galpão, Chuva, Neve, Folhas no vento) ou guarde a sua, que fica em `assets/ambientacao`.
- **Copiar:** traz a ambientação de outra sala. As poças e as luzes pontuais da sala aberta ficam, porque são lugares dela.
- **Objetos:** a lista mostra o que está na sala. **✖ Tirar** remove o objeto (Ctrl+Z desfaz) ou o sprite; **➕ Pôr objeto** abre a biblioteca.

Valor fora do que a engine aceita não entra: a mensagem diz o limite e a sala fica como estava.

### Mover objetos com o mouse (montar a ambientação)

No Viewport, **clique num objeto e arraste**: ele anda pelo chão seguindo o mouse (o Y não muda). **Alt + arrastar** sobe ou desce. **Ctrl** durante o arrasto encaixa de 0,1 em 0,1 m. Soltar confirma, **Ctrl+Z** desfaz. Arrastar com um objeto já selecionado entre vários move a seleção toda. Clique sem arrastar só seleciona, e arrastar no vazio gira a câmera, como antes. Para girar ou escalar: R e S, ou as ferramentas da barra com o gizmo.

**Encaixe e guias** (ligado por padrão; **Shift+Tab** liga e desliga): ao mover um objeto (arrastando ou com G), a caixa
dele a até **15 cm** de outra parede ou bloco junta as faces sem fresta e solta assim que você passa dessa distância. Sem
face perto, ele se alinha pelo centro e pelas bordas com os outros objetos (em X e Z), pelo centro da sala e pelo lugar
simétrico de outro objeto em relação ao centro da sala. As guias aparecem tracejadas: amarelas quando estão perto e
verdes quando o alinhamento está exato, com um bipe curto. No PS1 só entram objetos girados em múltiplos de 90° (numa
diagonal a textura esticaria no hardware). O **Ctrl** continua encaixando na grade (e desliga o encaixe pelas caixas
enquanto está apertado).

### Neblina em metros

No painel **Sala do jogo**, o campo **neblina (m): início fim** (ex.: `2 9`) define onde a neblina começa e fecha; `0 0` usa a da atmosfera. O jogo não desenha o que fica inteiro além da neblina. Detalhes em [NEBLINA_E_CARREGAMENTO.md](NEBLINA_E_CARREGAMENTO.md).

### Colisão, portas e terreno

O jogo calcula a colisão sozinho: paredes, mesas, móveis e itens bloqueiam, e o vão das portas fica aberto. **🧱 Colisão** (barra do Viewport) mostra as caixas. No painel do objeto, **Colisão no jogo** (automática, sólido, atravessável) e **Terreno do piso** (som dos passos); no painel da sala, o terreno padrão do piso. No jogo, perto de algo aparece "QUADRADO: PEGAR / EXAMINAR / ABRIR"; as portas abrem com esse botão. Na aba Sons, **tom** e **variação** ajustam cada som. Ver [COLISAO_E_TERRENO.md](COLISAO_E_TERRENO.md).

### Músicas, ambientes e sustos

Na aba **🎵 Músicas**:

1. **Biblioteca** (à esquerda): os arquivos de `DocumentaçãoExterna/sounds/Agrupados` separados por título, ordem, gênero, estilo, tipo, modo e onde aplicar. Use os filtros e o **▶ Ouvir**. Depois: **➕ Música do jogo** (ou duplo clique), **➕ Ambiente da sala** ou **➕ Susto** (escolha a sala ao lado).
2. **🎼 Músicas do jogo**: título, gênero, estilo, modo, volume, corte, entradas e saídas suaves, loop e se aparece na sala de som.
3. **📍 Onde toca**: tela de início, menu, final, créditos, fim de jogo, abertura e **perseguição** (música que entra quando um inimigo vê o jogador).
4. **🏠 Salas**: a música e o ambiente em loop de cada sala.
5. **😱 Sustos**: sons curtos sem inimigo, em tempo aleatório, ao pisar numa área ou depois de entrar; chance, uma vez só e relâmpago.

O build converte com o FFmpeg (as músicas viram faixas do CD). No jogo, o menu ganha a **SALA DE SOM**. Ver [MUSICAS_E_SUSTOS.md](MUSICAS_E_SUSTOS.md).

**A camada de tensão (D1, 27/10):** o espaço **Tensão (laço da música)** da aba 🔊 Sons (o padrão é o laço `ambiente:tensao`, um acorde grave e dissonante que pulsa como uma respiração) toca por cima da música da sala. O volume dele segue o inimigo vivo mais perto: entra a 14 m e chega ao máximo a 3 m, mudando devagar (cerca de 1 s de 0 a 100). Quando a perseguição começa, a música de perseguição manda e a camada desce. Sem o som, nada muda. Autoteste: `TENSIONTEST`.

**O mesmo volume em tudo (D2, 27/10):** no build, cada som da SPU (os efeitos, os passos, os sustos e os laços) é medido pelo volume que se ouve (o RMS das partes que soam; o silêncio não conta) e vai para −16 dB, o mesmo número das músicas (−16 LUFS), sem o pico passar de −1 dB. O log do build mostra o que mudou em cada som (`Sons (régua): ...`). O volume de cada espaço na aba 🔊 Sons continua valendo por cima.

### Compor a música (aba 🎼 Compositor)

Para fazer a música do jogo sem programa de fora (22/10):
- **💡 Compor a ideia**: uma música pronta do estilo escolhido (terror, suspense, ação, calmo, menu, chefe, vitória) com os
  compassos de cima, para começar e mexer; outra **semente** dá outra ideia. Ou **➕ Nova** (melodia, baixo e bateria vazios),
  ou **📥 Abrir um MIDI**.
- **Faixas** (até 8): o instrumento de cada uma vem do SoundFont livre FluidR3_GM (os 128 do General MIDI e a 🥁 bateria,
  que toca no canal 10), o volume, o pan e o mudo.
- **O piano-roll**: cada coluna é uma semicolcheia (as linhas azuis são os compassos de 4/4). Clique no vazio põe uma nota
  da duração e da força escolhidas; clique numa nota da faixa (ou o botão direito) tira. As notas das outras faixas aparecem
  apagadas, por baixo.
- **Andamento** (40 a 220 BPM), **compassos** e **Repete no jogo (laço)**: com o laço, o som é gravado emendado (o rabo do
  fim soa por cima do começo, como no jogo repetindo).
- **▶ Ouvir** toca a música no sintetizador do Studio: a mesma conta do sintetizador do PS2 (`musica.c`), passada para o PC.
- **💾 Salvar** grava `compositor/<nome>.ps1mus.json` e o MIDI ao lado.
- **🎮 Pôr no jogo** grava `audio/musicas/<nome>.wav` (44,1 kHz, 16 bits, estéreo) e a faixa no `music.json` (o id é o nome
  em maiúsculas, até 8 letras). Depois escolha onde ela toca na aba 🎵 Músicas; o próximo build (F5) faz a faixa de CD.

O SoundFont é baixado uma vez (`python tools/ps2_setup/soundfont.py`, a licença MIT dele está em `tools/soundfonts`); sem
ele dá para compor, mas não ouvir nem pôr no jogo.

### Editor de vídeo (vídeos gravados com faixas)

Na aba **🎞 Editor de vídeo**:

1. Clique em **➕ Nova** e importe vídeos, imagens, GIFs e sons (**📂 Importar mídia**). Duplo clique num arquivo da lista põe o arquivo na agulha.
2. Na linha do tempo, arraste os pedaços para mover, puxe as pontas para aparar, **S** divide e **Delete** apaga. No inspetor ficam o volume, as entradas e saídas suaves e o encaixe na tela.
3. **💬 Legenda** e **🔤 Título** escrevem com os estilos da aba Fontes e títulos. **📄 Legendas .srt** importa um arquivo de legendas.
4. A prévia mostra o quadro do vídeo final; **▶ Tocar** (Espaço) toca com o som. O painel **Regras do vídeo no PS1** mostra o espaço no CD e o que não pode.
5. **🎬 Gerar vídeo do jogo** põe a edição na aba Vídeos e converte para `.STR`. Depois escolha onde o vídeo toca (abertura ou cena).

Precisa do FFmpeg em `tools/ffmpeg` e do psxavenc em `tools/psxavenc`. Ver [EDITOR_DE_VIDEO.md](EDITOR_DE_VIDEO.md).

### Fontes e títulos

Na aba **🔤 Fontes e títulos**:

1. **Fontes**: escolha uma fonte livre do pacote e clique em **Acrescentar**, ou **Importar TTF/OTF**. Ajuste o tamanho, o negrito, a borda suave e o contorno. Embaixo aparecem o tamanho do atlas e quanto ele ocupa da VRAM.
2. **Estilos**: escolha a fonte, a cor ou o degradê, a sombra, o alinhamento, os espaços, a escala e o efeito. Um **Modelo pronto** aplica vários campos de uma vez.
3. **Onde cada estilo aparece**: título, "aperte START", rodapé, mensagens, dica do botão, legendas, tela do final e abertura. O que ficar em "fonte da BIOS" continua como antes.
4. **Os textos de cada tela** (24/10): na prévia, escolha a **Tela** e escreva os textos ali mesmo. Na tela de início: o título, o texto que pisca e o rodapé; na tela do final: as linhas (separadas por `|`); na abertura do estúdio: o texto legal. Enter ou sair do campo grava no roteiro do jogo (o mesmo do 🎬 Diretor › Game Director › 🧭 Roteiro) e a prévia muda na hora. A mensagem, a dica e a legenda vêm das salas e das cenas.

A **prévia** mostra a tela escolhida como o PS1 desenha, com o efeito andando. Tudo é gravado na hora no `fonts.json`, e o build gera as fontes do jogo. Os textos agora podem ter acento: as fontes novas desenham o acento, e a fonte da BIOS recebe o texto sem acento. Ver [FONTES_E_TITULOS.md](FONTES_E_TITULOS.md).

### Abertura do estúdio

No **Diretor › Game Director › 🎬 Abertura**, escolha uma imagem pelo **📂 Escolher...** (PNG/BMP/JPG; ou escreva `gerado:logo`; o monitor ao lado mostra a imagem e o **▶ Play** simula o aparecer/ficar/sumir) ou, com "Vídeo", um dos vídeos da aba 🎬 Vídeos (o **📂 Escolher...** lista os vídeos de lá; o vídeo se vê na aba Vídeos e toca no jogo, não neste monitor), o texto legal (linhas separadas por `|`), o som ou a faixa de música, os quadros de aparecer/ficar/sumir e se START pula; **💾 Salvar no roteiro do jogo**. O jogo mostra depois do logo da BIOS. Ver [ABERTURA_DO_ESTUDIO.md](ABERTURA_DO_ESTUDIO.md).

### Vídeos (FMV)

**O vídeo da Vektor Engine (07/11/2026):** todo jogo toca, por último na abertura, o vídeo de `engines/marca/`
(o cavaleiro com o nome). Ele não aparece na aba de vídeos: o build do PS1 o converte pelo psxavenc e o do PS2 o emenda
na intro do disco (ISO). Start ou X pula a abertura inteira e vai à tela de título. A imagem de fundo do título fica no
campo "Imagem da tela de título" (aba de fontes e textos). Detalhes em `docs/ABERTURA_DO_ESTUDIO.md`.

Na aba **🎬 Vídeos (FMV)**, **📂 Importar vídeo...** traz um MP4/AVI/MKV/MOV para o projeto e **📼 Vídeo gerado** cria a abertura da Vektor Engine. Escolha o tamanho, os quadros por segundo e o som, e o **Vídeo de abertura** (toca depois do logo da BIOS). O build converte com o psxavenc e põe no CD. No editor de cenas, o campo **Vídeo (FMV)** faz uma cena tocar o vídeo. Ver [VIDEO_FMV.md](VIDEO_FMV.md).

### Cenas (cutscenes): o editor de vídeo

No Viewport, **🎞 Cenas** (no grupo A sala no jogo) abre a linha do tempo embaixo da vista 3D. **➕ Nova cena** cria uma cena na sala aberta. Ande com a vista do Viewport e aperte **🎥 Câmera = vista atual (K)** em cada instante da agulha para fazer o caminho da câmera. **🚶 Jogador aqui** marca por onde o jogador anda, e **💬 Legenda**, **🔊 Som**, **📳 Tremor** (um trovão, uma explosão), **🔉 Música** (o volume da música em % na agulha: baixe para uma fala e ponha 100 depois; no fim da cena ela volta sozinha) e **🌓 Fade** completam a cena. A prévia treme como o jogo. Arraste os itens na linha do tempo para mover, puxe as pontas para aparar, e use S para cortar, Ctrl+D para duplicar, Ctrl+C/V para copiar e colar e Ctrl+Z para desfazer. **Espaço** toca. Ligue **🎬 Prévia no Viewport** para ver pela câmera da cena, como no PS1. No inspetor, escolha quando a cena começa (área, início do jogo ou antes do final). **💾 Salvar cenas** grava. Ver [CENAS_E_EDITOR_DE_VIDEO.md](CENAS_E_EDITOR_DE_VIDEO.md).

**Legendas com cor e tremor (G7, 27/10):** no inspetor da cena, **Cor de cada personagem** (`OTIS=#C04040; CLAIRE=#E0E0A0`) pinta as falas de cada um em todas as cenas (no `cutscenes.json`, `"speakerColors"`). Numa legenda, **Cor** troca a cor só daquela fala e **Texto treme** faz as letras tremerem (o grito, o medo). Vale com a fonte própria do uso "Legenda" (aba Fontes); com a fonte da BIOS a legenda sai branca, sem tremor. Autoteste: `CUTTEXTTEST`.

**Partículas de impacto (G6, 27/10):** sem configurar nada: o tiro que acerta um inimigo espirra sangue na altura da mira, o golpe no jogador espirra sangue no peito dele, o passo na terra levanta poeira e o passo na água ou no chão molhado (o terreno do piso, aba Colisão) respinga. São até 32 pontos na sala (TILEs de 2 ou 3 pixels, na profundidade certa), que caem com a gravidade e somem em menos de 1 s; trocar de sala apaga as que sobraram. Pelo C: `Impact_Spawn(IMPACT_SANGUE | IMPACT_FAISCA | IMPACT_POEIRA | IMPACT_RESPINGO, x, y, z)`. Autoteste: `IMPACTTEST`.

**Esconder no armário (G8, 27/10):** no painel da sala, em Interações, **＋ Esconder** põe um esconderijo na caixa do objeto ativo (o armário). Jogando, "Interagir" ali entra e o próximo sai. Dentro, o jogador fica parado, os inimigos perdem o rastro e ficam vigiando, nenhum golpe pega, a tela fica preta com 3 frestas na altura dos olhos e o coração bate (no som `CORAC` do banco (o espaço "Coração (escondido)" da aba Sons, H1) e na vibração), mais rápido com o inimigo perto. Com um inimigo a menos de 3 m não dá para entrar ("NAO DA TEMPO: ELE ESTA VENDO"). O som `ARMAR` (o espaço "Armário (entrar/sair)") toca ao entrar e sair. Autoteste: `HIDETEST`.

**O caderno (G9, 27/10):** jogando, um toque no **SELECT** (sem L1/L2/R1/R2, que são os atalhos de depuração) abre o caderno e o jogo espera: a 1ª página mostra as salas visitadas (quantas de quantas e os nomes) e as outras, uma nota cada (as mensagens "examinar" que o jogador leu, com a sala). Esquerda/direita folheiam; X, círculo ou SELECT fecham. Vai no save (o bloco `CADR` do cartão); um save de outra versão do jogo, com notas que não existem mais, começa o caderno vazio. Autoteste: `CADERNOTEST`.

**O controle desconectado (30/10, a regra da Sony):** se o controle sai da porta 1 no meio do jogo (depois de ter estado ligado), meio segundo depois o jogo pausa (inimigos, tempo, scripts) e mostra "CONTROLE DESCONECTADO / CONECTE O CONTROLE NA PORTA 1" (em inglês com o idioma trocado); ligado de novo, segue de onde parou. Autoteste `PADSOLTOTEST`. Junto, o caderno passou a ser desenhado em todo disco (antes, só no disco de teste: no disco normal o SELECT pausava sem mostrar nada).

**A tampa do CD aberta no meio (30/10, a regra da Sony):** a leitura de um arquivo do CD que falha (a tampa aberta durante a leitura, um setor ruim) não segue mais com o buffer quebrado: ela confere a tampa pelo `CdlNop` (o bit ShellOpen), espera fechar, volta o motor a girar e lê de novo, até 8 vezes; se não ler, devolve erro (o TTY diz `PS1ENGINE:CD ERRO`). Autoteste `CDRETRYTEST` (2 falhas forçadas: lê na 3ª com os mesmos bytes; 8 falhas: desiste). Abrir a tampa de verdade só se prova no console; no gate, só as falhas forçadas. A troca de disco (Multi-CD) continua pela tela própria (`discos.c`).

**O mapa da sala (30/10):** a 1ª página do caderno é o mapa da sala onde o jogador está, feito na hora do que a sala já tem (nenhum dado novo, nenhuma textura): o piso pelos limites da sala, as paredes e os móveis pelas caixas de colisão (as dos itens já pegos e as das entidades que um script escondeu somem), as portas em verde (vermelho = trancada, sem o item que ela pede) e a seta amarela do jogador. O norte do mapa é o +Z da sala. As salas visitadas passaram para a 2ª página, e as notas vêm depois. Autoteste `MAPATEST`.

**Mira na cabeça e em objetos (G10, 27/10):** mirando com a frente apertada, a mira sobe para a cabeça (1,66 m): o tiro que pega a cabeça tira o dobro (um bicho baixo, como o cão, fica sem levar esse tiro). Em Interações, **＋ Alvo** põe um alvo do tiro (a válvula, o galão): só o tiro pega, e ele leva o tiro antes de um inimigo que esteja atrás. O tiro solta faíscas no ponto e dispara o evento `quando interagir SALA N` dos scripts (o N é o número da interação na sala): o designer escreve o que acontece (a válvula fecha, o galão explode e fere o chefe). Autoteste: `AIMTEST`.

**A mira sem retícula por parte do corpo (Bloco 1, 29/10):** com o R1, três posturas: a frente sobe a mira para a cabeça (1,66 m), o neutro fica no peito (1,35 m) e o trás desce para as pernas (0,6 m); o tronco do personagem inclina 25 graus junto (com a cabeça, os braços e a arma). O tiro passa pelas esferas das peças do inimigo na pose daquele quadro (o centro e o raio de cada peça, das malhas do personagem) e a peça cujo centro fica mais perto da linha dá a zona: **cabeça** 2,5x o dano e interrompe o golpe; **tronco** 1x; **braço** 0,7x e interrompe; **perna** 0,8x e o inimigo manca por 4 s (metade da velocidade). As zonas vêm do nome das peças (Cabeça, Tronco, Quadril, Braço, Antebraço, Arma, Coxa, Canela, Pé); um bicho sem esses nomes fica com a regra de antes, pela altura. Sem nada na tela: quando a linha do tiro passa pela cabeça de um inimigo, um brilho de 2x2 pixels aparece na ponta da arma e o motor pequeno do controle dá um pulso curto; e a cabeça do personagem vira para o inimigo que está dentro de 15 graus da frente. Ao levantar a arma toca o espaço de som **Engatilhar** (aba 🔊 Sons; o padrão é o ferrolho sintetizado). Autoteste: `ZONETEST` (e o `ENEMYTEST` soma o dano da zona de cada tiro).

**As ações sincronizadas (Bloco 2, 29/10):** o jogador e um inimigo numa ação só, num relógio só. O inimigo fica preso na distância e no ângulo da ação (chega lá em 4 quadros, sem pulo) e a **âncora** corrige pela peça de verdade: no agarrão, a mão do inimigo no peito do jogador; na finalização e na execução, o tronco dele na frente da arma. **Finalização:** o tiro de perto (até 1,4 m, à frente) num inimigo atordoado (levando um tiro ou mancando da perna) vira um golpe de 4 tiros de uma vez. **Execução furtiva:** o mesmo nas costas de um inimigo que não viu o jogador. **Agarrão** e **arremesso:** pelas ações `agarrar` e `arremessar` da IA do personagem (`docs/IA_DOS_PERSONAGENS.md`); o jogador escapa apertando X ou correr sem parar antes do golpe (no quadro 90, 1,5 s), senão leva o dobro (o triplo no arremesso). Enquanto dura, o jogador não anda nem mira e fica de frente para o inimigo. Ainda sem animações em par: o inimigo usa "atacar", "ser atingido" e "morrer" e o jogador "ser atingido" e "atirar". Autoteste: `SYNCTEST`.

**Os NPCs e a voz por fonema (Bloco 3, 29/10):** um personagem **Neutro** posto numa cena vira NPC quando o perfil dele tem `"npc": true` (o painel do Studio vem no Bloco 5; por enquanto o perfil na cena). Os campos: `npcZonaLargura` e `npcZonaFundo` (a caixa em metros, em volta de onde ele está, onde anda devagar a 0,5 m/s com o clipe "andar", parando 2 a 5 s em cada ponto sorteado; 0 x 0 = parado no lugar com o clipe "parado"), `npcTimbre` (0 homem grave, 1 mulher aguda, 2 idoso trêmulo, 3 monstro gutural, 4 rádio) e `npcFala` (até 3 linhas de 95 bytes). Até 4 NPCs por sala; o modelo fica sempre na memória, como o do jogador. A menos de 2,5 m a cabeça dele vira para o jogador (até 70 graus para cada lado). Com **Interagir** a menos de 1,4 m e de frente, ele vira para o jogador e fala: a mensagem aparece letra a letra e cada letra toca o **fonema** dela (as vogais com acento, o "ch", o "lh", o "c" e o "g" antes de e/i; o h é mudo), no tom do timbre, com a **pergunta** subindo no fim (+320 no pitch nas 6 letras antes do "?"), a **exclamação** mais alta e com o ataque seco, e a **vírgula** e o **ponto** segurando o texto (160 e 320 ms) com a voz calada; a mandíbula do NPC (a peça "Mandíbula", como no lip-sync) abre pela vogal. O banco de fonemas é o espaço de som **FONEMA** (opcional; 16 fonemas de 84 amostras, 768 bytes de Sound RAM, sintetizados no build: `Core/Audio/PhonemeVoice.cs`). Sem ele, a fala aparece igual, sem som. O NPC não empurra o jogador (sem colisão). Autotestes: `VOZTEST` e `NPCTEST`. **O NPC é sólido (30/10):** o jogador não atravessa o corpo dele (o raio é o `hit_radius` do perfil, ou 30 cm) e, com o jogador encostado, o NPC que anda para e espera. Autoteste: `NPCSOLIDOTEST`.

**Os comportamentos dos inimigos (Bloco 4, 29/10):** a IA dos personagens (`docs/IA_DOS_PERSONAGENS.md`) ganhou os sensores `ouviu` (o tiro a 15 m, os passos correndo a 6 m e andando a 2,5 m), `de_costas`, `alerta` (um aliado avisou há menos de 10 s), `aliados` e `cobertura`, e as ações `alertar`, `atirar` (o tiro de longe: 90% de chance de perto até 30% no fim da visão), `ir_para_cobertura` (para trás da caixa sólida de pé mais perto, do outro lado do jogador) e `perseguir_entre_salas` (o perseguidor entra pela mesma porta 3 s depois do jogador). O guia traz os cinco prontos: o bando que foge, o caçador que avisa, o emboscador, o armado e o perseguidor. Onde e quando aparecem continua no perfil do inimigo (ao entrar, pela proximidade, pela flag de um script). A IA em fatias de tempo já existia (item 41d: o inimigo longe pensa a cada 2 ou 4 quadros e o fora da câmera dorme). Fora por enquanto: nascer quebrando a janela com partículas e pelo duto do teto (pedem modelo e animação próprios). Autoteste: `AISENSETEST`.

### A porta que recorta a parede

Ponha uma **Porta** (Adicionar → Construção → Porta) e arraste-a até uma parede reta (girada só de 90 em 90 graus). Ao
soltar, o Studio tira da parede o vão do tamanho da porta (com os batentes e a verga), deixa a porta no vão sem colisão e
faz do portal desta sala para a outra o portal do vão: o escolhido no painel da sala ou, sem nenhum, um novo para a
primeira outra sala (acerte a chegada no painel). A colisão e a grade de navegação saem da parede nova sozinhas. Um
**Ctrl+Z** volta a parede, a porta e o portal. A parede precisa sobrar 5 cm de cada lado e em cima; uma porta longe do
chão vira janela (com peitoril). No PS2 é igual, na aba 🗺 Mundo → 🏠 Cena: a parede cortada vira um modelo novo (só
aquele objeto usa) com as caixas de colisão sem o vão, e a sala ganha a porta para a sala do campo "destino". O
**Ctrl+Z** do PS2 também tira a pasta do modelo novo (`assets/ia/<pasta>_portaN`) para a lixeira do projeto
(`assets/ia_fora`, que o build não lê), se nenhuma sala nem script usa o modelo; se alguém usa (ou o `cena.json` gravado
ainda usa), ela fica, e o próximo **💾 Salvar** confere de novo. O **Ctrl+Y** traz a mesma pasta de volta. Pela linha
de comando: `ps1cli porta cortar` (PS1) e `ps1cli ps2 porta cortar` (PS2).

### Interações, itens e portas trancadas

No painel **Sala do jogo**, em **Interações**, **＋ Mensagem** e **＋ Item** criam áreas onde o jogador aperta **Interagir** (QUADRADO) para ler um texto ou pegar um item (a entidade ligada ao item some). **A regra da conversa:** com a mensagem na tela, o jogador fica parado (sem andar, pular, correr, mirar nem atirar, mesmo com os botões apertados) e, depois que ela fecha, continua travado até soltar os botões e o analógico (autoteste `TALKTEST`). No portal, **trancado: item nº** faz a porta só abrir com o item. O build avisa se o final não pode ser alcançado. Ver [INTERACOES_E_ITENS.md](INTERACOES_E_ITENS.md).

### Peso por categoria

A regra de peso mostra, em **Peso por categoria**, o maior modelo de cada tipo contra o limite (jogador e inimigo 300 triângulos, objeto do cenário 300, objeto solto 120); importar um modelo acima do limite avisa na barra de status. Ver [PESO_POR_CATEGORIA.md](PESO_POR_CATEGORIA.md).

### Novo projeto com modelo (jogo pronto)

Em **Novo projeto**, escolha o **Modelo**: a cópia do jogo de exemplo, ou **Casa fechada** (um jogo pronto: início, menu, duas salas, inimigo, final e créditos), para começar a editar. Pela linha de comando: `ps1cli new <nome> --modelo casa`, depois `ps1cli build projects/<nome>`; para jogar com os autotestes: `python tools/verify/verify.py emulator --project <nome>`. Ver [JOGO_CASA_FECHADA.md](JOGO_CASA_FECHADA.md).

### Roteiro do jogo (início, final, créditos)

No **Diretor › Game Director › 🗺 Estrutura do jogo**, veja para onde cada botão do menu leva, escolha a **sala inicial** e a posição do Novo jogo e confira os mapas (salas, cenas, portas) com os problemas marcados; **🎮 Abrir no Viewport** abre a sala. O **Continuar** fica apagado no jogo quando não há save no cartão. Ver [ESTRUTURA_DO_JOGO.md](ESTRUTURA_DO_JOGO.md). Na mesma aba, **⚙ Tela de Opções do jogo** escolhe os itens da tela de Opções do jogo (brilho, volumes, mono, dificuldade, velocidade do texto, mira automática, cartão) e os valores iniciais; ver [OPCOES_DO_JOGO.md](OPCOES_DO_JOGO.md).

No **Diretor › Game Director › 🧭 Roteiro**, escreva o título, o texto que pisca ("APERTE START") e o rodapé da tela de início, escolha a sala e a área do final e as linhas da tela do final; a prévia mostra como fica na fonte da BIOS. No Viewport, **🏁 Área do final = objeto ativo** marca o final pela caixa de um objeto. O jogo começa na tela de início, e quem entra na área do final vê o final e os créditos. Detalhes em [ROTEIRO_DO_JOGO.md](ROTEIRO_DO_JOGO.md).

**Versão do jogo (F1):** no mesmo submódulo, o campo **Versão do jogo** (`"version"` no `game_flow.json`, ex.: `1.0.3`). O build junta a data e o commit do git (`V1.0.3 2026-10-27 5c2eaf7`) e grava em `include/versao.h` e em `output/VERSAO.txt`, ao lado do disco. O jogo mostra a versão no pé da tela de início e diz no TTY (`PS1ENGINE:VERSAO`); o gate do emulador confere que é a mesma do build. Suba o número a cada disco que for para o console: com a foto da tela de início, sabemos qual disco foi testado.

**Quadros por segundo (22/10):** na mesma aba, **⏱ Quadros por segundo** declara se o jogo é de 60 ou de 30 (o `framesPerSecond` do `game_flow.json`). O gate do emulador confere com isso: o robô de QA reprova o ponto em que a sala, o jogador, os inimigos à vista e a barra passam de 263 linhas (60) ou 526 (30), e mostra o pior quadro da partida de teste.

**Tremor da câmera (item 52d):** na mesma aba **🗺 Estrutura do jogo**, a caixa **📳 Tremor da câmera** escolhe a
força: desligado, fraco, normal (o padrão) ou forte. Cada golpe no jogador faz a imagem tremer um pouco e o tremor some
em 1 s; a câmera fixa da sala não sai do lugar. Grava no `game_flow.json` na hora. O roteiro também treme a câmera: o comando
`tremer N` nos scripts (1 a 100 % de trauma, [SCRIPTS.md](SCRIPTS.md)) e a trilha **📳 Tremor** das cenas (DT-192).

### Carregar até (mapas grandes)

No painel **Sala do jogo**, o campo **carregar até (m)** faz o jogo carregar só o cenário (e as texturas) perto do jogador, em células; use pelo menos a distância da neblina. A regra de peso mostra se as células cabem na memória. Uma sala vai até 32 m do centro; mapas maiores são salas ligadas por portais. Detalhes em [NEBLINA_E_CARREGAMENTO.md](NEBLINA_E_CARREGAMENTO.md).

### Luzes pontuais (postes)

No painel **Sala do jogo**, em **Luzes pontuais**, escolha o tipo (poste, lâmpada, tocha, neon, alarme) e clique **+ no alvo**; ajuste posição, alcance e cor da luz escolhida na lista. Até 4 por sala. A rua de exemplo (sala 3) tem 3 postes. Detalhes e custo no PS1 em [LUZES_PONTUAIS.md](LUZES_PONTUAIS.md).

### Luz da sala

No painel **Sala do jogo**, em **Luz da sala**, escolha uma predefinição (dia neutro, interior quente, noite azulada, caverna escura, meio-dia, terror vermelho) ou ajuste: de onde vem a luz (giro e altura em graus), a cor da luz e a luz ambiente (R G B em %). A Prévia PS1 mostra como fica no jogo. O jogo também deixa de desenhar o que está fora da câmera (objetos do cenário, entidades e personagens). Detalhes em [LUZ_E_RECORTE.md](LUZ_E_RECORTE.md).

### Texturas

No Viewport, selecione paredes, piso ou objetos e escolha a textura em **Textura (selecionados)**; **repetir a cada (m)** diz o tamanho de cada repetição (2 m com textura de 64 px é o comum). **Importar imagem...** transforma um PNG/BMP/JPG em textura do projeto (16 cores, ou 256). O projeto já vem com 8 texturas de exemplo (tijolo, madeira, pedra, ladrilho, concreto, metal, grama, terra). **📦 Texturas CC0...** traz mais 171 livres (Protótipo, Papel PSX, Estradas da Kenney, Arbustos), uma por vez ou o pacote inteiro. Na Prévia PS1 a textura aparece como no console. Detalhes em [TEXTURAS.md](TEXTURAS.md).

**🖌 Pixel art** (o botão do painel de textura, ou Arquivo → 🖌 Pixel art, ou a etapa Modelos › 🖌 Pixel art): desenhar uma textura sem programa de fora. Abre
a textura do objeto escolhido, ou uma nova (de 8 a 256 pixels de lado, largura múltipla de 4, 16 ou 256 cores).
- Ferramentas: lápis, borracha (a cor 0, transparente), balde, conta-gotas, linha, retângulo e retângulo cheio. O botão
  direito pega a cor de qualquer pixel.
- A cor: vermelho, verde e azul de 0 a 31 (os 32 tons por canal que o PS1 guarda) e "transparente". Mudar uma cor da
  paleta muda todos os pixels dela; "Trocar a cor do conta-gotas" troca uma cor por outra na imagem inteira.
- Ctrl+Z / Ctrl+Y desfazem e refazem; ⇆ e ⇅ espelham; "Emenda no meio" anda meia textura para retocar a emenda de quando
  ela repete. A prévia da direita mostra a textura repetida 3 × 3.
- "Importar imagem" reduz uma imagem do PC às cores do PS1 para retocar aqui.
- 💾 Salvar (Ctrl+S) grava `assets/textures/tex_NOME.tim` com a paleta exatamente como está (o "Importar imagem" de cima
  escolhe as cores sozinho; aqui não) e põe a textura nos objetos escolhidos.

### Peso no PS1 (regra padrão)

Com uma sala aberta no Viewport, o canto de cima à direita mostra **PS1 ✔/⚠/✖** e o painel **Sala do jogo** lista cada regra (processador pela vista do jogo, pior caso, buffer, personagens, memória, texturas e sons) com o limite e o que fazer. O custo do processador vem de medições do jogo no emulador. A **Prévia PS1** (como o console desenha: 240 linhas, cor de 15 bits, ordem do PS1) começa ligada; o botão alterna para a vista de edição.

### Pisos, escadas e andares (peças)

Em **Adicionar → 🏠 Objetos prontos → Peças (pisos)** há bloco, plataforma, laje de andar, rampa e escada até o andar. Elas nascem com a colisão **Piso**: no jogo, o jogador sobe degraus de até 35 cm, cai ao sair de cima, **pula** (△, ação "Pular" na aba 🎮 Controles, com a animação "pular") e anda até o 3º nível; os inimigos sobem a escada atrás dele. **🧭 Navegação** mostra os andares, e **↻ Animações do modelo** (ou `ps1cli animacoes`) dá aos personagens antigos as animações novas. Qualquer objeto pode virar piso pelo campo Colisão. Ver [PISOS_E_ANDARES.md](PISOS_E_ANDARES.md).

### Criar com IA (aba 🤖)

Uma esteira local de assets por IA: você escreve o objeto e recebe nome, descrição, falas, ícone 32×32, textura 64×64 de 16 cores, malha de até 120 faces e vozes em VAG mono, tudo em `assets/ia/<objeto>/`. **📦 Pôr na cena** monta o objeto no Viewport. Todas as IAs permitem vender os jogos. Instalação: `sh tools/ia_workers/instalar.sh`. Ver [PRODUCAO_IA.md](PRODUCAO_IA.md). Na placa AMD (`sh tools/ia_workers/instalar_amd.sh`): o motor **Stable Fast 3D** na Modelagem (o modelo com o UV e a textura encaixada) e o **🤖 Gerar efeito** na aba 🔊 Sons (e em 🔊 Som → 💥 Efeitos e ambiente no PS2), pela descrição do som em inglês; nos créditos, "Powered by Stability AI". Ver [IAS_AMD.md](IAS_AMD.md).

**A sua foto (item 60).** **📸 Foto → 3D** (Ctrl+G, no alto da aba) escolhe uma foto (PNG, JPG ou BMP: o objeto inteiro, de frente, sobre um fundo liso, ou um PNG com o fundo transparente) e põe o objeto direto na cena aberta, no tipo escolhido. O nome é o pedido escrito (ou o nome do arquivo); a IA de texto não roda. A malha é a da IA de modelagem (o motor da aba 3 · Modelagem); se ela não está instalada, sai o **rascunho pela silhueta**: o contorno da foto inflado, alto no meio e fino na borda, frente e verso, com a foto como textura. O registro mostra os triângulos e a VRAM da textura. Passo a passo: **📷 Usar a minha foto...** (aba 2 · Imagens) põe a foto no lugar das imagens geradas e **✂ Sem IA (rascunho)** (aba 3 · Modelagem) faz a malha pela silhueta. O rascunho não adivinha a profundidade: um objeto achatado ou visto de frente sai bem, um objeto fundo sai achatado. A malha de todos os modelos (IA, foto e LOD) é reduzida pelo QEM, que guarda melhor a forma com poucos triângulos. A luz do cenário pode sair **suavizada** (item 60d): no `rooms.json`, `"suavizacao": { "ligada": true, "angulo": 55 }`; as faces que se encontram com até esse ângulo dividem a luz no canto (um objeto redondo fica liso), e as quinas mais fechadas (uma parede com o chão) continuam vivas. Custa só na entrada da sala, nada no quadro. Um objeto pode ganhar o **reflexo de metal** (item 60e): no painel do objeto no Viewport, a barra "Reflexo de metal no jogo" (só nas entidades). No jogo, o objeto é desenhado outra vez com uma textura de reflexo somada (céu claro em cima, uma faixa no horizonte, chão escuro embaixo), que corre pela superfície conforme a câmera, como os carros do Gran Turismo; a textura `tex_refl.tim` é gerada sozinha. Custa os triângulos do objeto mais uma vez por quadro. A **mistura** (DT-421): no mesmo painel, **Mistura no jogo** deixa o objeto semitransparente: *meio a meio* para vidro e água, *soma* para fogo e luz, *subtrai* para sombra, *um quarto* para névoa leve. Com textura, o build liga sozinho o bit de semitransparência dela na cópia do CD (o arquivo da biblioteca não muda). A placa de vídeo lê o fundo de cada pixel misturado, então custa mais tempo de desenho.

### Editor de personagem (aba 🧍)

Abra um personagem (um pronto do Studio, um personagem por IA da Produção IA ou o ✨ Demonstração), toque numa parte no
Viewport (ou escolha na lista: os ossos de edição, com os dedos, e as regiões como o bíceps e o nariz) e escreva o pedido:
**🧱 Mudar a malha** (a lista de operações aparece antes; só o ✔ Aplicar muda) ou **🎨 Repintar** (só a textura da parte).
Ao lado: os encaixes (prender um objeto da Produção IA na mão, nas costas, na cabeça...; arrastar a peça no Viewport muda
de encaixe), o cabelo, a barba, as sobrancelhas, o rosto, a idade, as cores por faixa (pele, olhos, cabelo, roupa 1 e 2),
as expressões, as variações de NPC e a biblioteca de partes; ↶/↷ e "Ver o antes". **Altura no jogo (m)** muda o
personagem inteiro (no PS2 é a altura do ator no jogo; o jogador fica sempre em 1,70 m). O personagem gravado já leva o
osso da mandíbula, que mexe a boca nas falas (`ps2.falante`); um `.glb` antigo ganha a mandíbula com
`ps1cli editor mandibula arquivo.glb`. **🎮 Gravar no projeto**: no Studio do PS1
vai para `characters/` (as peças rígidas, até 1.500 triângulos, com as variações de cor que cada inimigo usa); na janela de
PS2, o jogador ou um ator (com uma paleta por variação). Pela linha de comando: `ps1cli editor` (ver
[ps2/COMO_CRIAR_JOGOS_PS2.md](ps2/COMO_CRIAR_JOGOS_PS2.md), seção 62). O que ficou para depois: as DT-230 a DT-236.

**Personagens com textura no PS1 (27/10).** O personagem do PS1 agora pode ter **o corpo inteiro com textura** (`corpoTextura` no perfil: uma TIM da biblioteca, 4 ou 8 bits, até 128x128). Em cada peça, os triângulos com textura vêm primeiro e o console desenha os outros lisos (as peças presas, como a arma, e o rosto, por último). Custa cerca do dobro de um triângulo liso na GPU, e o robô do gate mede. Autoteste no console: `PELETEST` (a TIM na VRAM, lida de volta, e as peças com textura).

**Variações da pele (29/10).** No perfil, `corpoVariantes` liga um nome a uma imagem PNG do tamanho da textura do corpo, por exemplo `"corpoVariantes": { "sem_mascara": "assets/skins/mots_sem_mascara.png" }`. Pinte só o que muda e deixe o resto transparente: o build leva a imagem para a paleta da pele (a cor mais perto) e guarda só o retângulo que muda, com área par (até 2048 palavras de 16 bits; maior que isso, o build avisa). O remendo e o original do mesmo retângulo vão no executável (o dobro do retângulo: o rosto do Otis, 12 x 45, custa 2 KB). No roteiro, `pele "Otis" "sem_mascara"` copia o retângulo para a VRAM na hora, sem ler o CD, e `pele "Otis" ""` volta a original. Uma variação vale de cada vez no jogo inteiro, e o jogo novo, o carregar e a volta do fim de jogo começam com as peles originais (para manter a troca depois de um save, repita o `pele` no `quando entrar_sala`). Autoteste: `PELEVARTEST` (a soma da pele lida da VRAM com a variação e de volta).

**O app do celular: fotos e vídeo pela traseira ou pela selfie, o temporizador, a voz alta e o fundo (05/11).** Na tela de cada
modo (🧍 Modelo 3D e 🎬 Filme 3D), o botão **📷 FOTOS E VÍDEO (TRASEIRA OU SELFIE)** abre a captura livre: a câmera traseira
ou a selfie; a foto na maior resolução do sensor (modo de qualidade máxima, JPEG em 100), a **série** (uma foto a cada 2 s,
você girando devagar na frente do celular parado: o Modelo 3D pelas fotos) ou o vídeo na maior qualidade (4K no A52s, nas
duas câmeras); o **temporizador** de 3, 5, 10 ou 12 segundos (o padrão é 3) com o número grande, a voz e um bipe; e o
**fundo da sala**: a parede branca ou a verde (o PC recorta a pessoa pela cor da parede, com a borda bem mais justa). O
📡 MANDAR AO PC funciona como nos outros modos. A gravação do Filme 3D também tem o temporizador e a troca para a selfie
(a câmera da frente, parada, sem a trajetória do ARCore). A voz e os bipes saem pelo alto-falante grande, com o volume de
mídia no máximo enquanto o app fala (com fone, pelo fone). No Studio, as fotos livres do Modelo 3D vão para o 📐 Modelo
3D exato; os vídeos livres, para a 📷 Captura (vídeo → clipe) ou para o `webcam_modelo.py --video`.

**O conferidor do ambiente da webcam (16/11).** Antes do temporizador, a prévia da webcam do Modelo 3D exato mostra se o
lugar está bom para a malha, item por item: a pessoa na imagem, a nitidez, o brilho, as partes estouradas e pretas, o
contraste, o granulado, o fundo (liso ou cheio de coisas), o contraluz, a sombra num lado do rosto, a lâmpada piscando e o
enquadramento (o corpo inteiro sem cortar a cabeça e os pés, ou o rosto grande no busto). O que não está verde aparece
com a dica do que fazer; **Enter** segue (o resultado fica no manifesto da sessão) e **Esc** cancela. Sozinho:
`python tools/captura_pc/conferir_ambiente.py webcam` (ou `foto <imagem>`). Os limites que vêm no projeto são de partida,
não medidos na sua webcam: para calibrar, tire umas fotos boas e umas ruins no seu lugar e rode
`conferir_ambiente.py calibrar --bom <pasta> --ruim <pasta> --gravar`, ou tire as fotos pela própria janela:
`conferir_ambiente.py coletar --gravar` (**B** foto boa, **R** foto ruim, cada uma depois de 5 s de contagem e do bipe;
**Enter** calibra). As fotos boas precisam ter a pessoa na imagem, e as fotos ficam fora do projeto
(`%LOCALAPPDATA%\PS1Engine\calibracao_webcam`). A câmera que não filma (só preta ou com a imagem parada, como a câmera
virtual do OBS com o OBS fechado, que mostra o logo) é pulada sozinha para a próxima, com o aviso. O fundo sai do modelo de qualquer jeito (o recorte
da pessoa e o corte de 0,9 m em volta dela); o conferidor avisa quando o fundo vai atrapalhar esse recorte.

**O fundo do vídeo do Filme 3D (05/11).** Na aba 🎬 Filme 3D (PS1 e PS2), a linha **Fundo do vídeo** troca o que fica atrás do
personagem nos vídeos (o STR do PS1, o MPEG do PS2 e o MP4): o **céu** de sempre, **uma cor** (em #RRGGBB), **uma imagem**
(🖼 Escolher a imagem...: outro ambiente, outro lugar, a foto de uma sala do jogo; a imagem de fora do projeto é copiada
para `filme3d/fundos`) ou o **verde de recorte** (sem o chão, para juntar com outro vídeo depois); o **chão quadriculado**
liga e desliga; a **neblina** cobre o que está longe com a cor dela (de "perto" a "longe", em metros; o fundo fica com 35%
dela), para a atmosfera. A prévia mostra o fundo escolhido. Em tempo real no console, o fundo é a sala do jogo.

**O Filme 3D como clipe de qualquer personagem (29/10).** Na aba 🎬 Filme 3D, os campos **Clipe de** (vazio = o jogador; ou o nome de um personagem de `characters/` ou de um inimigo ou NPC das salas, como o Otis) e **com o nome** (vazio = `f3d_nome`; ou o nome do clipe) fazem do filme só o clipe daquele personagem, sem cena nem câmera (não precisa da distância do celular). Um nome que o personagem já tem troca o clipe da engine no mesmo lugar: `morrer`, `ser atingido`, `queimar` (o fogo do `queimar_inimigos` usa sozinho), `de joelhos` (pela IA, `animar "de joelhos"`) e `ser atingido cabeca`, `ser atingido tronco`, `ser atingido braco` e `ser atingido perna` (o tiro naquela parte do corpo toca o clipe dela; sem ele, o `ser atingido` de sempre). Pela linha de comando: `ps1cli filme3d importar <projeto> <tomada> --personagem Otis --clipe queimar --inicio 1 --fim 3`. Cada segundo de clipe custa ~2,6 KB no espaço dos personagens (11 peças a 15 poses por segundo): grave curto. Autoteste: `ZONACLIPTEST` (o clipe pela parte do corpo, e o de sempre sem ele). O roteiro das gravações do Hollow Creek: [jogos/VALE_DO_ESPINHO_GRAVACOES.md](jogos/VALE_DO_ESPINHO_GRAVACOES.md).

**O fundo, o rosto riscado e a webcam no Modelo 3D exato (05/11).** Na aba 📱 Captura do PS2, embaixo do 📐 Modelo 3D exato:
**Recortar o fundo** (ligado: a máscara da pessoa em cada foto, pelo MediaPipe, e a fotogrametria só casa os pontos do corpo);
**Rosto riscado** (riscos finos de caneta, como o pincel cirúrgico, num lado do rosto ou nos dois, dão à fotogrametria os
pontos que a pele lisa não tem; depois eles saem das fotos que pintam a malha, só dentro da caixa do rosto) e
**Espelhar a forma do rosto** (o lado riscado da pessoa, a esquerda dela ou a direita: a forma desse lado vai para o outro
lado da cabeça; o rosto real não é perfeitamente simétrico, e o espelho apaga essa diferença). O **📷 Webcam → sessão**
grava a pessoa girando devagar na frente da webcam parada, uma volta inteira, com os braços um pouco abertos (os
segundos e a altura da pessoa ao lado; a altura dá a escala, porque a webcam não tem o ARCore), e a sessão nova fica
escolhida na lista para o 📐 Modelo 3D exato. Como no app do celular (05/11): o **⏱ temporizador** (3, 5, 10 ou
12 s), a **parede atrás da pessoa** (branca ou verde: o recorte usa a cor dela e a borda sai justa) e a **abertura da
webcam** em graus (o ângulo de visão; 60 a 78° é o comum). A webcam abre na maior resolução que aceitar (até 4K) e mostra
a prévia com a **caixa do que fazer**: **PREPARE-SE** com a contagem, **GIRE DEVAGAR** com o quarto da volta em que você
deve estar (de frente → de lado → de costas → do outro lado → de frente) e o tempo que falta, e **PRONTO! Pode parar**.
A contagem também é falada, com bipes; Esc cancela. A webcam dá menos precisão que o celular.
**O rosto e busto pela webcam (05/11).** Em **o que gravar**, escolha **Rosto e busto**: a webcam comum tem pouca resolução,
e de corpo inteiro (a 2,5 m) o rosto fica com 80 a 100 pixels; sentado a uns 70 cm, numa cadeira giratória, ele passa de
500. Sente com a cabeça e os ombros dentro da imagem, olhe reto e deixe a cabeça parada: quem gira é a cadeira. A **volta
inteira** (40 s) pega a nuca e o cabelo; a **meia volta** (20 s) começa de lado, passa pela frente e vai até o outro lado
(basta com o Espelhar a forma do rosto). A escala sai da **distância entre as pupilas** (6,3 cm é a média; medida com
uma régua no espelho, fica exata), que a fotogrametria acha nos olhos das fotos de frente; sem olhos suficientes, a escala
fica aproximada e o aviso diz. O busto é a referência da cabeça (regra 14): o corpo vem do celular. Pela linha de comando:
`ps1cli ps2 modelo-exato <sessão> [projeto] [--sem-recorte] [--rosto-riscado] [--espelhar-rosto esquerdo|direito]`
e, para gravar pela webcam antes: `--webcam 0 --segundos 25 --altura 1.75 [--temporizador 3] [--fundo branco|verde]
[--abertura 60] [--sem-voz] [--sem-previa] [--busto [--meia-volta] [--pupilas 6.3]]` (ou `--video gravacao.mp4`). A malha exata é a
referência do personagem (regra 14): a forma, as proporções e a pele do rosto; o modelo do jogo é montado por cima.

**O esqueleto do Modelo 3D e do FreeMoCap no PS1 (31/10).** O botão **📥 Importar tomada** da aba 🎬 Filme 3D também aceita o `.skel32`: o esqueleto que o app grava no Modelo 3D (o jeito tripé; use o `_limpo.skel32`, que já tem o pé travado no chão) e o que a ponte do FreeMoCap traz de várias câmeras (`tools/captura_pc/freemocap.py`). Ele entra como uma tomada só com o corpo (rosto, mãos, áudio e câmera desligados) e segue o mesmo caminho do filme: o corte, o filtro 1€, o retarget nas peças e o clipe no `.CHR`. Com **com o nome** igual a um clipe que repete (`andar`, `correr`, `parado`), o clipe capturado também repete: o salto do fim para o começo é espalhado pelos últimos 0,3 s, e os passos (o som do pé) saem das pernas. Grave uma passada inteira e corte de um apoio do pé até o mesmo apoio de novo. Pela linha de comando: `ps1cli filme3d importar <projeto> sessao/skeleton_32joints_limpo.skel32 --clipe andar --fim 1.0`. A altura do ator vem do `manifesto.json` da sessão, se estiver ao lado. Para experimentar sem o celular, `ps1cli filme3d exemplo andar.skel32 --segundos 1` grava um andar sintético. Autoteste no gate do Filme 3D: `CAPTURAPS1` (o andar do jogador com laço, os passos e a emenda sem pulo, conferidos no console).

**A análise do movimento (31/10).** Na aba 🎬 Filme 3D, abra **📈 Análise do movimento** embaixo da prévia: o esqueleto do quadro escolhido de frente e de lado, com o caminho dos tornozelos no corte inteiro (a esquerda do ator em azul, a direita em vermelho), e os gráficos do joelho, do quadril e do cotovelo no tempo, com as faixas do pé no chão embaixo. O texto embaixo dá os números: os passos por minuto, a dobra máxima de cada joelho e a diferença entre eles (o mancar), a ida e volta do quadril, o tempo de cada pé no chão, o tremor que sobrou e os quadros sem o corpo. Use para ver se a tomada presta antes de pôr no jogo: um joelho que dobra muito mais de um lado, um pé que nunca encosta no chão ou muito tremor pedem outra gravação. Os ângulos são os da tomada depois do filtro 1€ (o que vai ao console); o filtro mexe até uns 2° neles. Com o ator parado no lugar, o pé de apoio parece ir para trás, como numa esteira: o "arrastando" só vale com o ator andando de verdade. Pela linha de comando: `ps1cli filme3d analise <projeto> <filme>`.

**O ator anda (31/10, DT-334).** O app novo grava, junto do corpo, os 32 pontos na imagem; com a lente do ARCore, o Studio acha onde o quadril do ator estava em cada quadro. Com a caixa **O ator anda** ligada (o padrão), o personagem anda pela sala no filme com cena do PS1 e do PS2 (sai da âncora e vai para onde o ator foi), e a **distância do celular ao ator** sai medida (o campo pode ficar em 0). A análise do movimento passa a medir também o pé de apoio arrastando. Na tomada antiga (sem os pontos) ou sem o ARCore, o ator fica na âncora, com o aviso. O clipe de personagem (com o nome do clipe ou de outro personagem) fica sempre no lugar: o jogo é que anda com ele. A escala vem do esqueleto do MediaPipe (uma pessoa média): um ator bem mais alto ou mais baixo sai um pouco mais perto ou mais longe, mas o andar fica na proporção certa. Para experimentar: `ps1cli filme3d exemplo anda.psmov3d --anda 1.0` (o ator anda 1 m). A prova no console fica nos gates do Filme 3D (o `FILMEPS1` do PS1 e o `FILMEJOGO` do PS2 mostram quantos cm o corpo andou).

O **personagem por IA** também vai para o PS1: `ps1cli ia objeto <pasta> projects/<Jogo> --tipo PersonagemIa --altura 1.64 --etapas imagens,modelagem` (a modelagem pelo Hunyuan3D-2mini; o Stable Fast 3D pede a licença no Hugging Face), depois `ps1cli editor criar <edicao> --ia projects/<Jogo>/assets/ia/<pasta>` e `ps1cli editor ps1 <edicao> projects/<Jogo> --nome Jogador --triangulos 600 --retrato rosto.png`. A textura da IA projetada de frente cobre também as costas e os lados (a mesma vista atravessando o corpo).

Com `--retrato`, a cabeça vira uma **cabeça limpa**: um elipsoide do tamanho e no lugar da cabeça da IA, com o retrato na frente (o rosto parado, 64x64 em 8 bits) e a cor do cabelo atrás. Sem ela, o rosto vinha das cores dos triângulos da IA, que a redução amassava. O retrato é uma imagem do rosto de frente, do alto da testa ao queixo, enchendo o quadro (o FLUX da Produção IA faz).

**Dicas para a imagem do corpo:** os braços afastados do corpo (pose T ou A; com as mãos na barriga, os braços saem grudados) e o fundo branco liso. O FLUX nem sempre obedece: gere várias sementes (`ps1cli ia imagem`) e escolha. A Modelagem recorta o fundo pelo branco ligado à borda. No Hollow Creek, `projects/ValeDoEspinho/ferramentas/personagens_ia.py` monta a Claire (com a pistola presa na mão) e o Otis (com a máscara de couro de porco como retrato).

#### Humanos pelo MakeHuman (28/10, o jeito recomendado)

Os personagens humanos saem do **MakeHuman** (o add-on MPFB2 do Blender; tudo o que ele exporta é CC0, então pode ir em qualquer jogo e ser o padrão da engine) e viram personagens de **peças rígidas**, como nos jogos de PS1 (Resident Evil, Silent Hill): cada osso é um bloco de 4 a 6 lados, com as faces retas, medido no corpo vestido do MakeHuman; a mão é um bloco só; o rosto é uma **imagem parada** (uma foto de frente tirada no Blender) na frente reta da cabeça; a roupa e o cabelo são assados numa textura de 128x128. Sai com uns 280 triângulos, o que cabe no orçamento do robô do gate com o jogador e um inimigo na tela.

1. Precisa do Blender 5 com o MPFB2 (`blender -b --online-mode -c extension install -s --enable mpfb`) e do pacote de assets do MakeHuman (`makehuman_system_assets_cc0.zip`, descompactado na pasta de dados do MPFB2: `%APPDATA%/Blender Foundation/Blender/5.0/extensions/.user/blender_org/mpfb/data`).
2. Uma receita JSON por personagem (veja `projects/ValeDoEspinho/ferramentas/humanos/claire.json`): `macro` (gender 0 = mulher a 1 = homem, age, muscle, weight, height, proportions: de 0 a 1), `pele` (pasta em `skins/`), `cabelo` (`hair/`), `sobrancelha` (`eyebrows/`), `roupas` (pastas em `clothes/`).
3. `blender -b -P tools/blender/humano_mpfb.py -- receita.json saida.glb` monta, mede as peças, assa a textura e o rosto e grava o `.glb` (com o esqueleto, na pose de braços e pernas retos).
4. `python tools/glb_para_ps1.py saida.glb <esqueleto_base.ps1char.json> <projeto> --nome Jogador --altura 1.64 [--largura 1.15] --textura nome` passa para o esqueleto e as animações do jogo (os clipes do esqueleto base), grava o `.ps1char.json` e as texturas `tex_<nome>.tim` (o corpo) e `tex_<nom>r.tim` (o rosto). O mesmo conversor serve para um `.glb` de artista com esqueleto (pacotes de personagens de PS1): cada triângulo vai para a peça do osso dono.

No Hollow Creek, `projects/ValeDoEspinho/ferramentas/personagens_humanos.py` faz a Claire e o Otis assim (os `.glb` ficam em `assets/humanos`).

### Engine de PS2 (separada do PS1)

Jogos de PS2 ficam em `projects_ps2/` e usam a engine de `engines/ps2/`, sem nada do PS1. No Studio, um projeto de PS2 abre na **janela de PS2** (projeto, conteúdo, script Lua, jogar no Play!/PCSX2, ISO e console de verdade; ver [ps2/COMO_CRIAR_JOGOS_PS2.md](ps2/COMO_CRIAR_JOGOS_PS2.md), seção 19); pela linha de comando é o `ps1cli ps2`.

1. Instale as ferramentas (uma vez): `sh tools/ps2_setup/instalar.sh`.
2. Crie o projeto: `ps1cli ps2 novo MeuJogoPS2`.
3. Compile e rode no emulador Play!: `ps1cli ps2 run projects_ps2/MeuJogoPS2`.

A esteira de IA usa os limites do PS2 num projeto de PS2. Passo a passo em [ps2/COMO_CRIAR_JOGOS_PS2.md](ps2/COMO_CRIAR_JOGOS_PS2.md); o que cada módulo faz em [ps2/MODULOS_DA_ENGINE_PS2.md](ps2/MODULOS_DA_ENGINE_PS2.md).

O que entrou no PS2 até a junção de 29/11 (o roteiro Lua de cada um no [ps2/COMO_CRIAR_JOGOS_PS2.md](ps2/COMO_CRIAR_JOGOS_PS2.md)):
- o céu vivo: `ps2.ceu{zenite, horizonte, nuvens, cobertura, vento, noite}` (o degradê, as nuvens com o vento, a chuva, a lua e as estrelas; N3);
- o capim e as pedrinhas do terreno: `ps2.detalhe{capim, pedras, raio, inclinacao, semente}` (GP3);
- o diálogo com escolhas: `ps2.dialogo(nome, texto, vel, {opções})`, e o `dialogo_fim(n, escolha)` recebe a escolhida (EF59);
- os sons nos quadros do clipe dos atores (o `"sons"` do `atores.json`; F7) e o piscar sozinho do personagem (N22);
- a versão `E1.0` no título, na tela de erro e na linha `PRDS:VERSAO` (ENG1).

### Jogar dentro do Studio (aba ▶ Jogar)

A aba **▶ Jogar** compila e abre o jogo **dentro do Studio** (o DuckStation encaixado, no Windows), com o F6 ao vivo, a gravação e a repetição de partidas e os autotestes do jogo aparecendo em tempo real. Ver [JOGAR_NO_STUDIO.md](JOGAR_NO_STUDIO.md) e [GRAVAR_E_REPETIR.md](GRAVAR_E_REPETIR.md).

**O orçamento do hardware (16/11/2026):** embaixo do jogo ficam 7 gráficos pequenos: CPU, GPU, SPU, RAM, VRAM, scratchpad
e FPS. Cada um mostra a linha das últimas medidas que o jogo manda, o limite tracejado (a CPU contra as linhas do fps do
projeto, 526 a 30 fps; o FPS contra o mínimo de 26 da regra dos 30 fps) e, em cima, o estado em palavras: ✔ dentro, ⚠ perto
do limite, ✖ passou. Com o jogo fechado, mostram o que existe de verdade: o último build (RAM e scratchpad) e a sala aberta no
Viewport (polígonos); o que não tem medida diz por quê. A barra de status, embaixo da janela, resume o orçamento em uma
linha; o clique nela abre estes gráficos.

### Atualização ao vivo (🔴 Ao vivo e F6)

O botão **🔴 Ao vivo**, na barra do build, abre o jogo no DuckStation num modo de desenvolvimento. Depois, a cada mudança na sala, nas texturas ou no `eventos.ps1s`, aperte **F6**: o jogo recarrega a sala atual sem reiniciar. **⏹ Parar ao vivo** devolve tudo ao normal. Ver [ATUALIZACAO_AO_VIVO.md](ATUALIZACAO_AO_VIVO.md).

### Criar jogos com IA pela linha de comando

Os comandos para um agente de IA criar e testar jogos:
- `ps1cli describe --json`: o que a engine aceita;
- `ps1cli run --json`: roda no DuckStation e devolve os autotestes.

Junto vêm as receitas C. Ver [IA_CRIANDO_JOGOS.md](IA_CRIANDO_JOGOS.md).

### Neblina em imagem (por sala)

No painel da sala do Viewport, **Neblina em imagem** liga uma camada de névoa que anda com o vento por cima da sala. Escolha a mistura (meia, soma, subtrai ou quarto), o vento e a cor. O build gera a textura sozinho. Ver [NEBLINA_EM_IMAGEM.md](NEBLINA_EM_IMAGEM.md). **Em camadas (item 61):** no `rooms.json`, dentro de `fogImage`, a lista `"camadas"` põe até 2 camadas a mais com a mesma textura, cada uma com a sua mistura, cor e vento (ex.: `"camadas": [ { "blend": "Quarto", "color": [100, 100, 110], "speedU": 4, "speedV": 1 } ]`): a de trás devagar e a da frente mais rápida dão fundo à névoa. Cada camada pinta a tela inteira de novo: medido, **~54 linhas da placa de vídeo por camada** (3 camadas ≈ 30% do quadro a 30 fps); a regra de peso da sala soma uma tela por camada. Autoteste: `FOGLAYERSTEST` (o vento de cada camada e o custo crescendo na proporção das camadas).

### Lanterna do jogador

No **Roteiro do jogo**, a seção "Lanterna do jogador" liga a lanterna e define se começa acesa, o alcance, a abertura do cone e a cor. No jogo, o **L2** acende e apaga (aba Controles).

A luz custa processador (~0,26 linha por triângulo na tela), e a regra de peso já soma esse custo. Ver [LANTERNA.md](LANTERNA.md).

### IA dos personagens (aba 🧠 Comportamento (IA))

Cada monstro ou personagem pode ter a IA escrita num script (`ia/<nome>.ps1ia`): uma máquina de estados (vigiar, perseguir, atacar, fugir...) com contas de distância, ângulo, visão, vida e tempo.
- **📄 Modelo** escreve a IA de sempre para você editar.
- **💾 Salvar e compilar** mostra os erros com a linha.
- **O simulador** mostra o estado e a decisão a cada quadro, com a mesma VM do PS1.

Sem script, o personagem usa a IA de sempre. Linguagem, análise e exemplos: [IA_DOS_PERSONAGENS.md](IA_DOS_PERSONAGENS.md).

### Girar objetos por graus

No painel de propriedades do Viewport, a linha **"Girar seleção"** vale para **todos os objetos selecionados** (paredes, garrafas, móveis, personagens):
- escolha o eixo (Y = em pé, gira como uma porta);
- na caixa de 0 a 360°, digite o ângulo: todos ficam nele;
- as setas da caixa e os botões **−1° / +1°** giram 1° a cada clique; **−90° / +90°** giram um quarto de volta.

Cada objeto gira em volta do próprio centro. Um filho cujo pai também está selecionado gira junto com o pai, nunca duas vezes. Ctrl+Z desfaz.

### Personagens lidos do CD

O jogador e os inimigos não ficam dentro do executável:
- **Na partida:** o jogo lê o jogador do CD.
- **Ao entrar numa sala:** lê só os inimigos dela.
- **Memória:** o espaço tem o tamanho do maior grupo de inimigos de uma sala; o build calcula isso sozinho.

Ver [PERSONAGENS_NO_CD.md](PERSONAGENS_NO_CD.md).

### Resolução da tela

No seletor **"Tela 320x240"**, ao lado do Compilar, escolha:
- **larguras:** 256, 320, 368, 512 ou 640;
- **entrelaçado:** 512x480 ou 640x480.

O próximo build ajusta:
- a câmera (a mesma proporção na TV);
- a interface (escala junto);
- a VRAM (as texturas começam depois da tela).

Telas maiores custam mais pixels por quadro e deixam menos VRAM. Ver [RESOLUCAO.md](RESOLUCAO.md).

### Scripts de eventos (aba 📜 Scripts)

Escreva o comportamento das salas no `eventos.ps1s`:
- **eventos:** `quando entrar_sala 2`, `quando pegar_item 1`, `quando interagir 3`...;
- **comandos:** `mensagem`, `som`, `esperar`, `ligar_flag`, `se_flag ... fim`, `dar_item`, `escurecer`...

O Studio compila ao salvar e mostra os erros com a linha; o jogo roda numa VM de bytecode com fila de eventos. Ver [SCRIPTS.md](SCRIPTS.md).

### Scripts por nós (aba 🧩 Nós; no PS2, 📜 Lógica → 🧩 Nós)

O mesmo script, montado com caixas ligadas em vez de texto (item 52c). Escolha o script no alto (no PS1: os eventos ou a IA
de um personagem; no PS2: o `scripts/jogo.lua`), escolha um nó na lista da esquerda e aperte **➕ Pôr o nó**: com um nó
escolhido, o novo entra logo depois dele. Ligue arrastando da bolinha de saída (**depois**; no "se", também **sim** e
**não**) até outro nó; soltar no vazio desliga. Os valores do nó escolhido ficam à esquerda; à direita, o texto que sai.
**⚙ Gerar, conferir e gravar** passa o texto pelo compilador do PS1 (ou pelo Lua do PC, no PS2) e só grava se estiver certo.
O grafo fica ao lado do texto (`eventos.nos.json`, `ia/<nome>.nos.json`, `scripts/jogo.nos.json`) e o texto continua
editável nas abas de sempre: se você mudar o texto à mão, o editor avisa e oferece **📥 Ler o texto para os nós**, que
troca o grafo pelo texto (o mesmo botão aparece quando já existe um texto e ainda não há grafo). Cada linha que um nó
escreve igual vira aquele nó (um comentário no fim da linha fica guardado no nó); o resto — comentários soltos, linhas
escritas de outro jeito, um `for` ou uma função do Lua — vira um nó **Texto livre**, que guarda as linhas como estão e as
devolve iguais. Gerar de novo dá as mesmas linhas (o recuo e as linhas em branco ficam os do editor). Se preferir jogar
fora o que mudou no texto, marque **substituir** e gere por cima. Os nós são só o que a linguagem já tem: nada muda no
console. Pela linha de comando: `ps1cli nos gerar <arquivo.nos.json>` e `ps1cli nos ler <eventos.ps1s | ia/<nome>.ps1ia |
scripts/jogo.lua>`.

### Painel de depuração no jogo

Jogando (no emulador ou no console), aperte **SELECT + L1 + R1** juntos para ligar e desligar o painel no canto da tela:

```
FPS 30.2 TRI 183 PRIM 12KB
OBJ 3/5 CEL 4 VOZ 2/24
RAM 1406KB CPU 236 GPU 12/263
```

30/10: no canto esquerdo, a **barra do tempo do quadro**: verde = a CPU, amarelo = a GPU do último quadro, de baixo para cima; a altura inteira são 2 quadros de vídeo (30 fps). A marca branca é 1 quadro (60 fps); a vermelha, o orçamento do jogo (o `linhas_quadro` do `certificacao.json`). Barra acima da vermelha = o quadro passou do orçamento. Autoteste `PERFBARTEST`.

O que cada valor quer dizer:
- **FPS:** quadros por segundo medidos.
- **TRI:** triângulos da sala desenhados.
- **PRIM:** buffer de primitivas usado.
- **OBJ:** objetos visíveis/total, depois do recorte pela câmera.
- **CEL:** células carregadas.
- **VOZ:** vozes da SPU tocando.
- **RAM:** RAM fixa (fim do `.bss`).
- **CPU / GPU:** custo do quadro em linhas de varredura (263 = um quadro NTSC).

Prova no emulador: OVERLAYTEST.

### LOD, IA por distância e passo fixo

Sem configuração:
- As entidades com 24 triângulos ou mais ganham LOD1–3 (50/25/10%), trocados por distância (8/16/28 m).
- Os inimigos longe pensam a cada 2 ou 4 quadros.
- O jogador anda em passos fixos de um quadro de vídeo.

Detalhes e provas em [LOD_IA_FISICA.md](LOD_IA_FISICA.md).

### Certificação do build (perfis)

Todo build grava `build/certificacao.txt` com todas as auditorias numa tabela (salas, objetos, texturas, RAM, VRAM, Sound RAM, disco). O seletor ao lado do **⚡ Compilar (F5)** (ou `ps1cli build ... --perfil`) escolhe o que acontece quando algo passa do limite: **Desenvolvimento** avisa, **Certificação** reprova o build, **Distribuição** nem compila. Orçamentos por objeto e por subsistema vão no `certificacao.json` do projeto. Detalhes em [CERTIFICACAO.md](CERTIFICACAO.md).

### Controles do jogo (aba 🎮 Controles)

Clique nos botões do controle desenhado para apertar e soltar (vários juntos, como R2 + ✕) e arraste os analógicos; o boneco palito faz a animação que o jogo faria. À direita, escolha o botão (ou combinação de dois) de cada ação; o ▶ mostra a ação no boneco. Em **Analógico**, marque ou desmarque o uso no jogo, a zona morta e a função de cada eixo. **💾 Salvar controles** (ou o F5) grava `controls.json` e gera `src/controls_data.c`. O jogador liga o analógico no botão ANALOG do controle. Detalhes em [CONTROLES_DO_JOGO.md](CONTROLES_DO_JOGO.md).

### Barra de vida e veneno

No **Diretor › Game Director › 🗺 Estrutura do jogo**, em **❤ Barra de vida**, escolha o estilo do jogo: ECG (terror), barra segmentada (tático), retrato (ação) ou orbe (fantasia); a foto mostra o estilo desenhado no PS1. O jogo usa só esse (não há troca durante a partida), e o retrato do Rosto só vai para o disco quando ele é o escolhido. Para um inimigo envenenar, ponha os segundos em **veneno s** no painel Perfil do personagem (a aranha já vem com 6 s); zonas de ácido também envenenam. Detalhes em [BARRA_DE_VIDA.md](BARRA_DE_VIDA.md).

### Sons do jogo (aba 🔊 Sons)

A biblioteca de sons (Music 2000) fica em `DocumentaçãoExterna/sounds` (ou escolha a pasta com **Procurar...**). A aba mostra as 2.888 amostras separadas por família, tipo, uso no jogo e estilo sugerido, com busca. O jogo já vem com 15 sons padrão (tiro, passo, jogador ferido/morto, inimigo ferido/morto, ataque de cada inimigo, zona de perigo, porta, menu). Para trocar: escolha o espaço à direita, a amostra à esquerda, **Ouvir como no PS1**, **Usar no espaço escolhido**, ajuste volume/taxa/duração e **💾 Salvar e converter** (o F5 também converte). Os sons convertidos ficam só no seu computador (licença do Music 2000: ao publicar, ponha o logo do Music 2000 e avise a Codemasters). Detalhes em [SONS_DO_JOGO.md](SONS_DO_JOGO.md).

O sintetizador do Studio (categoria **Sintetizado**, sem amostra de terceiros e sem licença) também tem pulo, moeda, explosão, impacto e laser, além dos passos por piso, do tiro, do item, da porta, do dano e dos sons do menu.

### Samplers clássicos (E-mu, Fairlight, Roland)

**🎙 Editor de som** (o botão ao lado de "Procurar..." na aba 🔊 Sons, ou Arquivo → 🎙 Editor de som, ou a etapa Som › 🎙 Editor de som), 22/10: fazer um som
sem programa de fora.
- **🎙 Gravar / ⏹ Parar** grava do microfone do Windows (11025, 22050 ou 44100 Hz, mono); "Juntar no fim do som" grava
  mais um pedaço depois do que já tem. **📂 Abrir um WAV** ou um dos **sons do projeto** também servem.
- Arraste na onda para escolher um trecho (as linhas são os segundos). Sem trecho, as ferramentas valem para o som
  inteiro: **✂ Ficar só com o trecho**, **🗑 Apagar o trecho**, **🔇 Silêncio**, **📈 Normalizar**, **◢ Entrar suave**,
  **◣ Sair suave**, **⇄ Ao contrário**, **🔊 Volume** (× o número) e **🎚 Mudar o tom** (semitons, no som inteiro, como uma
  fita mais rápida ou mais lenta). Ctrl+Z / Ctrl+Y desfazem e refazem.
- **▶ Ouvir como no PS1** passa pela mesma conversão do jogo (o VAG na taxa escolhida) e mostra quanto ocupa na Sound RAM.
- **💾 Salvar** grava `sons_ia/<nome>.wav`; na aba 🔊 Sons ele aparece em "Sons do projeto" como `ia:<nome>.wav`, para
  escolher num espaço de som (o build faz o VAG na taxa do espaço).

`ps1cli samplers organizar` move as bibliotecas de samplers de `DocumentaçãoExterna/sounds/samples` para `biblioteca/samplers/` (por categoria, fora do git; `ps1cli samplers desfazer` volta tudo). Elas aparecem na aba **🔊 Sons** como "Sampler: &lt;categoria&gt;" para escolher em qualquer espaço de som. Detalhes em [SAMPLERS.md](SAMPLERS.md).

### Música de CD (CD-DA)

Coloque WAV PCM 16 bits 44.100 Hz (mono ou estéreo) em `projects/<Jogo>/music/`. O `make iso` grava cada um como faixa de áudio, em ordem alfabética, a partir da **faixa 2** (pregap de 2 s, mínimo de 4 s). O campo de música de cada sala é o número da faixa; a música repete sozinha no fim. Direto pelo masterizador:

```bash
python tools/cdrom_master.py --cd-dir cd --out-bin output/game.bin --out-cue output/game.cue --audio-track music/01_tema.wav
```

### Sprites 2D no mundo (estilo Doom)

Um sprite é um desenho plano que sempre olha para a câmera. Crie `assets/sprites/<nome>/` com os quadros em PNG (em
ordem de nome; o transparente recorta o fundo) e, se quiser, um `sprite.json` com `{ "altura": 1.8, "fps": 8, "modo":
"cilindrico" }` (ou `"esferico"`, de frente para a tela). No build, o Studio monta o atlas como
`assets/textures/spr_NN.tim` (8 bits até 128x128; maior que isso, 4 bits, porque a página de textura da GPU só tem 128
texels de 8 bits) e o põe na VRAM com as outras texturas.

Para pôr um sprite numa sala, use o `"sprites"` da sala no `rooms.json` (o pé em metros, no mesmo sistema do ponto de
chegada dos portais):

```json
"sprites": [ { "atlas": "zumbi", "pos": [1.0, 0.0, -2.5], "altura": 0, "quadro": 0, "fps": -1 } ]
```

`altura` 0 usa a do atlas; `fps` -1 usa a do atlas, 0 deixa parado no quadro. O PS1 não tem Z-buffer: o sprite entra na
tabela de ordenação pela mesma profundidade das paredes, então fica atrás do que está na frente dele. Até 8 atlas e 32
sprites por sala.

**🎭 A aba Sprites (22/10)** faz tudo isso no Studio, sem a linha de comando e sem programa de fora:
- à esquerda, os sprites do projeto e o **➕ Novo sprite**;
- **🖌 Quadro vazio para desenhar** abre um quadro transparente do tamanho escolhido no editor de pixel art (o mesmo das
  texturas, com a paleta do PS1); **🖌 Desenhar este quadro** (ou dois cliques no quadro) retoca um que já existe;
- **📥 Imagens do PC** recorta o fundo liso e encaixa ou pixela cada imagem no tamanho do quadro (15 cores cabem na
  paleta de 4 bits); **🧩 Fatiar uma folha** corta uma folha de sprites em quadros;
- ◀ ▶ mudam a ordem, **✨ Animar este quadro** faz ele virar 4 quadros (sobe, amassa ou pisca), **🗑** tira;
- à direita, a animação rodando na velocidade do `sprite.json`, o tamanho do atlas e as cores que ele terá no PS1, a
  altura, os quadros por segundo e o modo (💾 Salvar o sprite.json);
- **📍 Pôr o sprite nesta sala**: a sala do jogo e o ponto do pé em metros; vai para o `"sprites"` da sala no
  `rooms.json` (e **🗑 Tirar da sala**). O próximo build (F5) leva para o jogo.

**🧊 De um modelo 3D (.glb)...** faz o sprite de um modelo com esqueleto, sem Blender: o Studio desenha cada animação
em 8 direções (ou 2, de lado, desligando "8 direções") com o tamanho, as cores e os quadros por animação da aba. Desde
23/10 (DT-340) cada animação vira **uma pasta só** (`<nome>_<animação>`) com as direções juntas e o `"direcoes": 8` (ou 2)
no `sprite.json`: o jogo (PS1 e PS2) escolhe sozinho a direção pelo ângulo entre a câmera e a frente do sprite, como os
inimigos do Doom (d0 = a câmera na frente dele, d2 = no lado +X, d4 = atrás). Uma animação em 8 direções gasta 1 atlas,
não 8. Pela linha de comando é `ps1cli sprite render3d` (com `--blender` usa o Blender, se quiser a luz dele; com
`--separar`, uma pasta por direção, como antes). No PS2, `ps2.sprite_frente(n, graus)` vira o sprite (0 = olhando para
+Z, 90 = para +X); no PS1, o `"frente"` (graus) de cada sprite no `rooms.json` e o comando `virar_sprite N graus` do `eventos.ps1s` (o sprite N da sala, na ordem do `rooms.json`).

**Preparar a arte (item 56b).** O `ps1cli sprite` transforma uma arte (da Produção IA ou desenhada) nos quadros dessa
pasta: `recortar` tira o fundo liso, `pixelar --tamanho 32x32 --cores 15 --contorno` faz pixel art numa paleta que cabe na
CLUT de 4 bits, `encaixar` escala sem borrar, `animar` faz uma animação simples de um quadro, `folha`/`fatiar` juntam e
separam folhas de sprites, `emendar` faz a textura repetir sem costura e `previa` mostra ampliado. Tudo de uma vez:

```bash
ps1cli sprite projeto projects/MeuJogoPS1 zumbi a.png b.png c.png --tamanho 32x48 --cores 15 --contorno --fps 6
```

Os mesmos quadros servem para o PS2 (`projects_ps2/<Jogo>/assets/sprites/<nome>/`). A lista completa: `ps1cli sprite`.

### Vídeo vitrine do jogo (item 56e)

Para mostrar o jogo em vídeo: abra-o no emulador, grave a janela com
`ps1cli vitrine gravar gravacao1.mp4 --janela "<título da janela>" --segundos 20` (só no Windows; grava a imagem, sem o som
do jogo), escreva o roteiro com `ps1cli vitrine modelo vitrine.json` (os trechos com o corte e o título, a música, os
créditos e a marca no canto), confira com `ps1cli vitrine conferir vitrine.json` e monte com
`ps1cli vitrine montar vitrine.json vitrine.mp4` (H.264 e AAC, pronto para postar).

**No Studio (23/10):** a aba **📣 Vitrine** faz o mesmo sem a linha de comando. Escreva o título da janela do emulador e
aperte **🎥 Gravar o jogo** (ou **➕ Adicionar vídeo...**), ajuste o corte e o título de cada trecho, escolha a música, escreva
os créditos e a marca, **✔ Conferir** e **🎬 Montar o MP4**. O roteiro fica em `vitrine/vitrine.json` e o vídeo em
`vitrine/vitrine.mp4`, na pasta do projeto. Gravar o CD pelo Studio não existe: o gravador do Windows não monta a faixa de
dados do PS1 (DT-419); grave o `game.cue` com o ImgBurn ([TESTE_NO_CONSOLE_PS1.md](TESTE_NO_CONSOLE_PS1.md)).

### Câmeras fixas por sala (estilo Resident Evil, 23/10)

Uma sala pode ter várias **câmeras do jogo**. A primeira é a do começo da sala. Para as outras, escolha a câmera na
cena, olhe para o lugar do chão onde ela deve valer e aperte **🎯 Gatilho** (ao lado de **🎥 Olhar por ela** (no grupo Câmera do jogo)): a
câmera ganha um gatilho de 3 x 3 m no chão (a caixa roxa no Viewport; o número fica no `.ps1scene.json` da sala, em
`gatilho`, e pode ser ajustado à mão). No jogo, com o jogador dentro de um gatilho, a sala é vista pela câmera dele; fora
de todos, fica a última. Dois gatilhos sobrepostos não ficam trocando: a câmera atual vale até o jogador sair do gatilho
dela. **🎥 Olhar por ela** (no grupo Câmera do jogo) mostra o enquadramento da câmera escolhida (sem escolha, a primeira). Autoteste:
`CAMZONETEST`.

**Tamanho do gatilho e a troca (G2, 27/10):** ao lado do 🎯, o **📐** troca o tamanho do gatilho da câmera escolhida (2, 3, 4, 6 ou 8 m, no mesmo centro). Na aba **🗺 Estrutura do jogo**, **🎬 Troca entre as câmeras da sala** escolhe o **corte seco** (o clássico, o padrão) ou o **escurecer rápido**: a tela some no preto e volta em 10 quadros (1/6 s). No `game_flow.json`: `"cameraCut": 0` ou `1`. Autoteste: `CAMCUTTEST`.

### Sombras do jogador, dos monstros e da lanterna (23/10)

O jogador e os monstros têm uma sombra redonda no chão, embaixo dos pés, como nos jogos do PS1: ela escurece o chão (o
modo de subtrair da GPU), fica no chão mesmo no pulo e no monstro que voa, e custa um leque de 8 triângulos por personagem.
A lanterna também faz sombra: uma parede, um móvel ou uma porta no caminho do facho (as caixas de colisão da sala) tapa a
luz dela; a superfície não tapa a si mesma. A conta só olha as caixas que caem dentro do cone, a cada quadro, e o
autoteste mede o custo (o desenho da sala com a lanterna, com e sem a sombra). Os postes iluminam sem sombra.
Autoteste: `SHADOWBLOBTEST` e `FLASHSHADOWTEST`.

### Paleta animada e relâmpago (item 58, 23/10)

**Paleta animada:** no painel **Sala do jogo**, o campo **Paleta animada** faz cores da paleta de uma textura da sala
girarem no jogo, sem mudar a textura: água correndo, fogo, letreiro de neon. Escreva `textura 1ª_cor cores quadros`,
separando várias com `;`. Ex.: `agua 1 8 4` = na textura `tex_agua`, as cores 1 a 8 andam um passo a cada 4 quadros (15
passos por segundo). Até 8 por sala; as cores em número par, até 64, e dentro da paleta (16 cores numa textura de 4 bits,
256 numa de 8). A textura tem de ser usada pela sala (o build confere). Pinte a textura com as cores da faixa em degradê
(o editor de faixas de paleta da Produção ajuda): girar o degradê dá o movimento. Custa poucas cores mandadas à VRAM por
passo. Autoteste: `PALCYCLETEST`.

**A densidade da textura (P1, 30/10):** a textura de um objeto é projetada no mundo em quadrados do tamanho da repetição, então num objeto fino ela pode virar uma risca (o poste de 22 cm com 16 texels a cada 2 m mostra ~1,8 texel de largura) e cada linha da repetição que cruza o objeto corta a face em pedaços. O build avisa, objeto por objeto (um aviso por nome, com quantos iguais), nos dois casos: **"vira uma risca"** (mais da metade da área com menos de 3 texels no lado estreito) e **"corta o objeto em N lascas finas"** (12 ou mais pedaços com menos de 3 texels: triângulos a mais que não mostram a textura). Cortar uma parede grande nos quadrados da repetição é o normal e não avisa. O que fazer: deixar o objeto liso (a cor média), diminuir a repetição (mais texels por metro), engrossar o objeto ou alinhá-lo aos múltiplos da repetição. É só aviso: o autor decide.

**Textura até:** no painel **Sala do jogo**, o campo **textura até (m)** faz o cenário com textura além dessa distância
da câmera ser desenhado liso, na cor média da textura (a luz e a neblina continuam valendo). A GPU desenha um triângulo
liso mais rápido que um com textura, e longe, perto da neblina, o detalhe da textura já some. Use um pouco antes do fim
da neblina (de 2 a 60 m; 0 = sempre com textura). Autoteste: `TEXFARTEST`.

**Relâmpago:** o comando `relampago quadros [força]` do `eventos.ps1s` clareia a tela inteira e apaga em linha reta
(ex.: `relampago 20 220`). Junte com um `som` de trovão e um `tremer`. Autoteste: `RELAMPAGOTEST`.

**Clima (item 61):** cada sala pode ter chuva, neve ou folhas em volta da câmera. No `rooms.json`, na sala: `"clima": { "tipo": "chuva", "intensidade": 60, "ventoX": 2, "ventoZ": 0 }` (tipo `chuva`, `neve` ou `folhas`; intensidade de 0 a 100, que dá até 96 partículas; vento em metros por segundo, de -20 a 20). A chuva é feita de riscos somados à tela e respinga no chão; a neve são pontos brancos que balançam; as folhas giram no vento. As partículas acompanham a câmera (uma caixa de 4 m, 2 m à frente da câmera, que "dá a volta"), então nunca acabam. No `eventos.ps1s`, `clima chuva 80`, `clima neve` (a intensidade da sala) ou `clima nenhum` troca o clima na hora; na próxima sala, volta o da sala. Autoteste: `WEATHERTEST` (o vento, a caixa, o respingo e o custo de cada tipo com as 96 partículas). O **raio** (item 61b): `raio [metros] [força]` (padrão 800 m e 220) clareia a tela, desenha o raio do alto da tela até o horizonte, pisca a cor da neblina e, depois do tempo do som chegar (343 m/s: `metros × 0,175` quadros), toca o **trovão**. O som do trovão e o da chuva estão na aba 🔊 Sons: **Trovão** (sintetizado pelo Studio) e **Chuva (laço)** (o laço de chuva do sintetizador de ambiente, que repete sem parar enquanto a sala tem chuva e para quando o clima muda). Autoteste: `BOLTTEST` (o atraso, o trovão no quadro certo e uma vez só, o raio que some e a neblina que volta). As **poças** (item 61e): no `rooms.json`, na sala, `"pocas": [ [x0, z0, x1, z1] ]` (até 4 retângulos no chão, em metros). A poça brilha com o céu, faz ondas quando chove e acende com o raio, mostrando o raio espelhado. O cenário não é refletido (desenhar a sala de novo dentro da poça custaria o quadro inteiro outra vez). Autoteste: `PUDDLETEST`. **No Studio** (item 61f): no painel **Sala do jogo** do Viewport, o campo **🌧️ Clima** (`chuva 60 2 0`: tipo, intensidade, vento X e Z; vazio = sem clima), o botão **🔊 Trovão** (ouvir o trovão) e o campo **Poças** (`-1 2 1 4; ...`). O Viewport mostra as poças em azul-claro, rentes ao chão, e o clima animado: as gotas caem, os flocos balançam e as folhas giram, no vento da sala, nas velocidades do jogo.

**Rastro e distorção:** `rastro quadros` desenha a tela anterior por cima da atual, meio transparente (o movimento
deixa borrão: tontura, veneno); `distorcer quadros [força]` faz a tela ondular em faixas (calor, água). Os dois custam uma
cópia da tela inteira na GPU por quadro: use por pouco tempo, num susto ou numa cena, e veja o custo no `SCREENFXTEST`.

### Porta sem tela de carregamento (item 59, 24/10)

No 🗺 Grafo de Salas, o **Tipo de Transição Portal** tem a opção **3: Sem tela de carregamento**. A sala do outro lado
aparece pela abertura da porta, e o jogador passa andando, sem apertar nada e sem escurecer a tela. Para funcionar:

- a porta de volta, na outra sala, também é **3**, com a caixa no mesmo lugar (o Studio alinha as duas salas pelas caixas
  das portas);
- as duas salas são inteiras (**carregar até** = 0);
- a caixa da porta é fina no sentido de quem passa (a abertura fica de pé no meio desse lado).

A sala do outro lado é lida do CD junto com a de cá, na tela de carregamento de quando você entra; ao passar, nada é lido.
Desenhar a outra sala pela abertura custa quase o de uma segunda sala quando a porta ocupa boa parte da tela (no gate,
uma abertura de 2 × 2 m a 3 m da câmera: ~100 linhas). Funciona melhor com a câmera que segue o jogador (a câmera fixa da
sala troca de vista ao passar). Autoteste: `SEAMLESSTEST`.

Uma sala pode ter **mais de uma** porta sem tela de carregamento: a abertura mostra a sala da porta **mais perto** do
jogador. Chegar perto de outra lê a sala dela em segundo plano (o jogo segue rodando: o modelo, as texturas aos poucos e
a luz aos poucos); enquanto isso, essa abertura fica vazia. Uma porta comum aberta nesse meio espera a leitura acabar
(a troca usa a mesma leitura do CD). Autoteste: `SEAMLESS2TEST`.

Quando a sala de lá não deve ser desenhada, a abertura mostra o **fundo da abertura**: um quadro em degradê na cor média
da sala de lá (a das texturas dela), escurecido pela neblina, um polígono só. Isso acontece enquanto ela está sendo lida,
quando a abertura está além do fim da neblina e quando o quadro anterior passou de 90% do orçamento do alvo de FPS (o
jogo troca a sala pelo fundo para não engasgar). No gate: a sala pela abertura ~100 linhas, o fundo 1 linha. Autoteste:
`SEAMLESS3TEST`. (O fundo é a cor média, não uma foto da sala: a foto pronta pediria o Studio renderizar cada sala vista
da porta.)

No 🎮 Viewport, a porta sem tela de carregamento ganha a **moldura verde** da abertura (por onde a outra sala aparece) e **a sala do outro lado aparece de verdade**, no lugar em que o jogo a mostra (só para ver: não dá para escolher nem mexer nela), e o painel da porta mostra o **medidor**: quanto o jogo leva para ler a sala de lá (o modelo dela mais a procura no disco medida no gate, ~1,5 s) contra quanto o jogador leva correndo da chegada mais perto até a porta. Com ⚠, a leitura demora mais: a abertura mostra o fundo até a sala chegar.

### Modo demonstração (item 58, 23/10)

Com a tela de início parada (o tempo da aba **🏁 Estrutura do jogo**, **🎞 Demonstração**; 20 s por padrão), o jogo se
joga sozinho com uma fita gravada: no ▶ Jogar, **⏺ Gravar partida** a partir da tela de início e depois **🎞 Usar como
demonstração** (a fita vai para `cd/DEMO.BIN`, até 60 s). Qualquer botão volta à tela de início. Detalhes em
[GRAVAR_E_REPETIR.md](GRAVAR_E_REPETIR.md). Autoteste: `DEMOTEST` (gate `fita`).

### Índice do disco (23/10)

O `make iso` (o `tools/cdrom_master.py`) grava na raiz do disco o `CDINDEX.BIN`, com a posição e o tamanho de cada
arquivo. O jogo lê esse índice uma vez, no começo, e daí em diante a sala nova, os personagens, a música XA e o vídeo vão
direto para a posição no disco, sem procurar o nome no diretório (no jogo de exemplo, a tela parada da troca de sala caiu
pela metade). Nada muda para quem faz o jogo: o arquivo é feito sozinho em todo build. Autoteste: `CDINDEXTEST`.

### Caminho dos inimigos até um ponto (23/10)

Além do caminho até o jogador, o jogo acha o caminho até um ponto qualquer da sala (`Nav_DirectionTo` no `nav.c`): uma
porta, um ponto de patrulha, o lugar de uma cena. É a mesma busca da grade (0,5 m, os andares e as escadas), num segundo
campo que só é refeito quando o alvo muda; quem vai para o mesmo ponto usa o mesmo campo. Autoteste: `NAVTOTEST`.

### Colisão: vão estreito e objeto girado (23/10)

O jogador (51 cm de largura) não passa mais por um vão mais estreito que ele: antes, entre uma parede e um móvel a 41 cm,
os dois empurrões da colisão brigavam e ele acabava dentro da parede (DT-414, o robô de QA achou na CasaFechada); agora
ele fica onde estava. O mesmo vale para os inimigos. E o modo **Sólido** de um objeto girado (uma mesa na diagonal) usa o
contorno dele visto de cima (o envelope convexo) em vez da caixa reta inteira, que ficava larga demais.

### Conferência do C antes de compilar (23/10)

O **F5** confere o código C do jogo antes do `make` e para com a linha e a coluna do problema: `float`, `double`,
`atof`/`strtod`/`strtof` e `%f` no `printf` (o processador do PS1 não tem conta de ponto flutuante; use ponto fixo), e
um buffer de bytes entregue ao DMA (`LoadImage`, `StoreImage`, `CdRead`, `CdReadFile`, `SpuWrite`...) sem o alinhamento de
4 bytes (declare com `PS1_ALIGNED4`).

### Medidor de polígonos (23/10)

No canto da sala no Viewport e no Game Director, o medidor mostra quantos polígonos a sala tem com os objetos e os
personagens: verde até 2500, âmbar de 2500 a 3000 e vermelho acima de 3000 (o Studio dá o aviso sonoro ao passar para o
vermelho). A mesma conta entra na regra de peso da sala ("Polígonos").

### Som em laço (VAG, 23/10)

`ps1cli convert audio som.wav som.vag --laco <início> <fim>` (em amostras) faz o som repetir: o SPU repete do bloco de 28
amostras do início até o do fim (os pontos vão para o múltiplo de 28 mais perto) e a emenda recebe uma rampa de 2 ms (sem
estalo). Sem `--laco`, o som tocado uma vez ganha a rampa de 2 ms na entrada e na saída.

### Depurador (aba 🐞, 23/10)

Com o jogo aberto no DuckStation (o servidor GDB ligado na porta 2345), a aba **🐞 Depurador** conecta, mostra os
registradores com o nome da função do `MAIN.ELF`, lê a memória (por endereço ou nome), põe e tira pontos de parada (por
endereço ou nome), pausa, continua e anda uma instrução.

### Capa e manual do jogo

Abra pelo menu **Arquivo → 📀 Capa e manual do jogo...** ou a etapa Diretor › 📀 Capa e manual (PS1) ou pelo botão **📀 Capa e manual...** de ▶ Testar e lançar → 💿 Disco, capa e saves (PS2).
Escolha o modelo: a frente (120 x 120 mm) e o verso com as lombadas (151 x 118 mm) da caixa de CD do PS1, a capa inteira
da caixa Amaray do PS2 (273 x 183 mm, com a lombada de 14 mm) ou o manual de cada um (várias páginas). Ponha textos,
imagens e faixas em milímetros; o de baixo da lista fica por cima. **🎨 Gerar a arte** usa a IA de imagem do Studio (o
motor escolhido na Produção IA) com o texto que você escrever. **📤 Exportar** grava em `capas/` o PNG de cada página a
300 dpi e um PDF com todas.

As guias tracejadas mostram as áreas do modelo e não vão para a exportação. As áreas vermelhas são do logo do console e do
selo de classificação: são marcas registradas, e o selo só vale com a classificação de verdade. Preencha só se você tiver o
direito de usar. Confira as medidas com a gráfica antes de imprimir.

### Saves do cartão de memória

Abra pelo menu **Arquivo → 💾 Saves do cartão de memória...** ou a etapa Diretor › 💾 Saves do cartão (PS1) ou pelo botão **💾 Saves do cartão...** da aba
Conteúdo (PS2), e escolha o cartão do emulador: o `.mcr` do DuckStation (PS1) ou o `.ps2` do PCSX2 (PS2). A lista
mostra cada save com o título e o ícone. **Feche o emulador antes de gravar**: ele guarda o cartão na memória e gravaria o
dele por cima.

- **PS1:** no save do seu jogo dá para mudar a sala, a vida, o tempo e os itens do jogador (os números de 1 a 16). O
  Studio refaz a soma de conferência, então o jogo aceita o save. Save de outro jogo: só ver e apagar.
- **PS2:** dá para mudar o texto que o `ps2.salvar` gravou e o inventário padrão (`número:quantidade`), também com a
  soma refeita. **📤 Exportar .psu** e **📥 Importar .psu** levam um save para o uLaunchELF ou para outro cartão.
- **🗑 Apagar o save** tira o save do cartão.

Antes de mudar qualquer coisa, o Studio guarda uma cópia do cartão (`.bak`) ao lado.

### Disco final e disco de análise (PS1, 25/10 e 01/11)

Para o console há dois discos, e nenhum deles é o `game.cue` do gate (aquele roda os autotestes da engine na partida
e demora quase um minuto para chegar ao título):

- **O disco final:** `ps1cli build projects/<Jogo> --final` grava `output/game_final.cue` + `game_final.bin`. É o jogo
  que vai para o jogador, sem os autotestes (`make FINAL=1`, `PS1_FINAL`).
- **O disco de análise:** `ps1cli build projects/<Jogo> --teste` grava `output/game_analise.cue` + `game_analise.bin`.
  É o mesmo jogo final com o diário no cartão, descrito abaixo (`make DIARIO=1`).

### O diário do disco de análise

No console de verdade não há TTY para ler os erros. O disco de teste anota o que der errado num arquivo próprio do
cartão da porta 1 (`<código do save>DIARIO`, 1 bloco, título "DIARIO DE TESTE"), e o leitor do PC transforma em relatório.

1. `ps1cli build projects/<Jogo> --teste` grava `output/game_analise.cue` + `game_analise.bin` (os outros discos não mudam).
2. Grave o disco de teste num CD-R (velocidade baixa), jogue com o cartão na porta 1 (precisa de 1 bloco livre).
3. O diário é gravado em cada troca de sala (com a tela preta) e no final. Continua de uma vez para a outra (sessões).
4. Leve o cartão (o SD do MemCard PRO / SD2PSX) ao PC e rode:
   `python tools/diario_cartao.py <cartao.mcd> --projeto projects/<Jogo> --saida relatorio.txt`
   (aceita o cartão cru de 128 KB e o `.gme` do DexDrive).

O que entra: o quadro acima do orçamento de CPU, o jogador fora dos limites da sala (atravessou parede) ou caindo pelo
chão, a pilha quase cheia, a troca de sala demorada (mais de 5 s), as mortes, o final, as linhas do TTY com FAIL,
timeout, ERRO ou "falhou", e por sala as visitas, os quadros e o pior quadro. Os eventos guardam os 128 mais novos e as
linhas, as 44 mais novas. O gate `emulator` prova a gravação e a leitura (DIARIOTEST, com o cartão lido pelo mesmo leitor).

**O mapa de calor (E2, 27/10):** a versão 2 do diário guarda, em cada sala, uma grade de 8 x 8 casas com o tempo que o jogador passou em cada uma (+1 a cada 30 quadros) e o lugar de cada morte. Com `--mapa mapa.html`, o leitor escreve a página com o mapa de cada sala vista de cima (o norte em cima; mais forte = mais tempo) e um x vermelho onde o jogador morreu. Assim se vê onde as pessoas se perdem, param ou morrem. O diário antigo (versão 1) ainda é lido, sem o mapa. O DIARIOTEST confere o mapa e a morte, e o gate grava `tools/verify/saida/mapa_de_calor_teste.html`.

**A tela de erro (C3, 27/10):** se o jogo travar no console por um erro da CPU (endereço ruim, barramento, instrução inválida, divisão por zero), aparece uma tela vermelha com a causa, o PC (o lugar do erro), o endereço ruim, o RA, o SP e a versão do jogo. Tire uma foto dela e mande: com o PC e o `build/MAIN.ELF` dá para achar a linha. As interrupções e as chamadas ao sistema continuam indo para a BIOS (o VSync, o CD, a SPU e o cartão não mudam). O gate `erro` provoca um erro de propósito numa cópia do MeuJogoPS1 e confere a tela lida de volta da VRAM.

**Trocar os botões (C2, 27/10):** nas Opções, o item **BOTOES** abre a lista das ações (correr, mirar, atirar, examinar, lanterna, pular). Escolha a ação, aperte X e depois o botão novo (os da frente e os de cima); quem já tinha esse botão fica com o antigo. **PADRAO DO JOGO** volta ao mapa do projeto. A troca vai para o cartão num bloco próprio, depois dos outros (o save antigo continua abrindo, com os botões do projeto). Ligue o item no Game Director (Estrutura do jogo, Opções: **Trocar os botões**). Autoteste: `REMAPTEST`.

**O relatório de entrega (F2, 27/10):** `python tools/relatorio_entrega.py projects/<Jogo>` compila o disco de teste e o final, roda os gates `iso` (o disco do jogo), `material` e `emulator --project <Jogo>` (espera a trava dos emuladores) e escreve `output/ENTREGA.html` e `ENTREGA.txt` ao lado do disco: a versão, o tamanho e o SHA-256 dos dois `.bin`, cada gate, o pior quadro do robô por sala, as trocas de sala (com o CD na velocidade do console), a RAM, a Sound RAM e os triângulos de cada sala. Só diz APROVADA com todos os gates passando. O log do build fica em `output/BUILD.log` (o `--sem-build` lê o do último build; sem ele, o relatório diz o que falta em vez de sair com partes vazias), o plano da Sound RAM (H1) entra junto e, sem nenhuma troca de sala medida, o relatório diz por quê (H0, 27/10).

**A ficha da versão (P3, 30/10):** cada entrega APROVADA grava a ficha dela em `versoes/<versão>.json` no projeto: a versão e o commit, o pior quadro do robô por sala, os triângulos por sala, a RAM do programa, a Sound RAM, o tamanho do disco e o pior quadro do jogo (a folga dos orçamentos do P4). A entrega seguinte compara com a ficha anterior: cada número que piorou mais de 2% sai como **PIOROU** (no `ENTREGA.txt` e numa tabela do `ENTREGA.html`), e vêm junto os commits desde a versão anterior (`git log`). A entrega reprovada não vira ficha (não serve de referência). Guarde a pasta `versoes/` no git: é o histórico do jogo.

**A origem e a licença de cada asset (P5, 30/10):** o `origem.json` na pasta do projeto diz de onde vem cada arquivo que vai para o disco (os sons, as texturas, as capas, a abertura, as fontes, os personagens, os modelos, os sprites e as músicas), com regras de padrões de arquivo: `"origem": "ia"` (o `modelo` e a `licenca` dele), `"pacote"` (o `autor`, a `obra`, a `url` e a `licenca`), `"codigo"` (feito por código no projeto ou pela engine) ou `"fonte"` (fonte de letra). A primeira regra que casa vale. `python tools/origem_assets.py projects/<Jogo> --creditos` (ou o gate `origem --project <Jogo>`) confere tudo: o arquivo sem origem reprova; as **sobras** (marcadas "SOBRA" no `como`: vão para o disco sem uso) e as licenças **A CONFERIR** aparecem para você resolver; e escreve `output/CREDITOS.txt` com as obras de terceiros (o autor e a licença, como a CC BY pede), o aviso de IA (cada modelo, a licença e quantos arquivos) e o que foi feito por código. O relatório de entrega roda esse gate. Modelo: `projects/ValeDoEspinho/origem.json`.

**O plano da Sound RAM (H1, 27/10):** o PS1 tem 512 KB de memória de som. O eco (reverb) usa uma área no topo, e o tamanho dela depende do modo: Studio Small precisa de 8 KB, Echo e Delay de 96 KB. Antes o banco de sons parava sempre em 0x60000 (378 KB), o espaço do pior eco. Agora o build olha o eco de cada sala (o escolhido à mão ou o automático pelo volume) e dá aos sons tudo o que o maior deles não usa, menos 4 KB para a área de sala (no Hollow Creek, todo em Studio Small: 494 KB, 116 KB a mais). O log do build mostra o teto, o que sobra e os 8 maiores sons (`Sons (plano H1)`), onde diminuir primeiro. No console, o jogo põe a área de sala logo depois do banco e recusa um eco que apagaria som; o autoteste `SOUNDROOFTEST` confere o teto, a área de sala e o eco de todas as salas. Com o espaço novo entraram os espaços **Coração (escondido)** (`CORAC`) e **Armário (entrar/sair)** (`ARMAR`) do esconderijo (G8), sintetizados pela engine e opcionais (saem se a memória encher). O id de um espaço tem até 6 letras: vira o nome `M_<ID>.VAG` no CD (8 letras no ISO 9660).

**O mapa da RAM (H6, 27/10):** o build lê o mapa do linker (`build/output.map`) e escreve no log as linhas `RAM (mapa H6)`: até onde o programa vai nos 2 MB (os primeiros 64 KB são do kernel da BIOS), quanto é código, constantes, dados e zerados (os buffers e as tabelas), o que sobra no topo para a pilha, o pior caminho da pilha (a análise do `StackCheck`) e os maiores arquivos e variáveis (as variáveis pelo `mipsel-none-elf-nm` ao lado do GCC). A tabela inteira, arquivo por arquivo, fica em `build/ram_mapa.txt`, e o relatório de entrega mostra o resumo.

**A versão no save (H4, 27/10):** cada save leva também um bloco `VERS` (depois do caderno, com checksum próprio): a versão do jogo (a de F1) e uma assinatura das salas (os limites, as portas e as caixas de colisão). Os saves já tinham os blocos com versão e checksum, que os deixam valendo quando a engine muda. O que faltava era o jogo atualizado: uma sala que mudou de forma podia deixar o jogador dentro de uma parede. Ao carregar, o jogo confere a posição: fora dos limites da sala ou dentro de uma caixa, ela volta para a chegada de uma porta que leva àquela sala (ou para o meio dela, empurrado para fora das caixas). O TTY diz `PS1ENGINE:SAVEVERSAO igual|outra|antigo`. Autoteste: `SAVEVERTEST`.

**A prova de que o jogo pode ser terminado (H8, 27/10):** `ps1cli prova projects/<Jogo>` (e o log de todo build) anda por todos os estados que o jogador pode alcançar: a sala, as flags e os itens que algum script lê. Para isso roda o próprio bytecode do `eventos.ps1s` (o mesmo do console), com as portas trancadas, as interações (examinar, pegar, esconder, o tiro nos alvos com a arma do `game_flow.json`), os sinais das IAs (`emitir` nos `ia/*.ps1ia`) e o tempo (um `esperar` que ainda muda algo deixa o jogador agir no meio). Diz quais finais dá para alcançar e procura os becos sem saída: a jogada que deixa o jogo sem como terminar (um item gasto antes da hora, uma porta que fecha para sempre), com o caminho até ela. O Hollow Creek passa: os 3 finais, nenhum beco, cerca de 73 mil estados. Fica de fora o andar dentro da sala (a colisão), a munição e a vida: isso é com o robô do gate.

**A captura de um quadro, o "RenderDoc do PS1" (H7, 27/10):** `python tools/ps1debug/quadro.py projects/<Jogo> --quadro 90` compila uma cópia com `-DPS1_CAPTURA_QUADRO=90` (e o roteiro de teste, que leva o jogo do menu à partida), roda no DuckStation e lê do TTY todos os pacotes da ordering table do quadro 90 da partida, na ordem em que a GPU desenha (`captura.c`). Em `build/quadro/` saem o `quadro.html` (uma barra anda primitiva por primitiva: o comando, a cor, a textura, a transparência, os pixels e o custo de cada uma), a sobreposição (quantas vezes cada pixel foi pintado), as primitivas mais caras e o `quadro.json`. A textura não vem na captura (as primitivas aparecem na cor delas). O custo é a conta da engine medida no DuckStation (linhas de vídeo por pixel liso e com textura). Fora desse build, nada disso existe no jogo.

**A troca de sala mais rápida (H2, 27/10):** a sala nova começa a ser lida do CD quando o jogador toca a porta, durante a animação da porta e o escurecer (antes, só com a tela já preta). A música do CD para na hora em que o jogador toca a porta e volta na sala nova. Medido com o CD no tempo do console: no Hollow Creek, a troca da estrada para o milharal caiu de 272 para 123 vblanks (de 4,5 para 2,05 s); no jogo de referência, de 206 para 125. A compressão dos arquivos no CD não foi feita: ganharia ~4% (DT-433).

**O gate rápido (H5, 27/10):** `python tools/verify/verify.py rapido --project <Jogo>` roda o mesmo roteiro do gate `emulator` (a cópia limpa, os autotestes, o robô), só o jogo, com a CPU no Recompilador, a emulação sem limite de velocidade e o CD acelerado. Serve para o dia a dia. **Não substitui o gate `emulator`**: o pior quadro, o robô e as trocas de sala não ficam no tempo do console, e o commit continua pedindo o gate completo.

**O gate rápido por sala (31/10):** `python tools/verify/verify.py sala --project <Jogo> --sala <id>` mede uma sala só, enquanto você monta ela. O jogo é compilado com `-DPS1_SELFTEST_SALA=<id>`: pula a abertura, o menu e os outros autotestes, carrega a sala e passa o robô de QA nela, com a CPU no tempo do console. Se o roteiro tem lanterna, cada ponto é medido duas vezes: sem ela e com ela acesa na mão. Na sala com a câmera que segue (`cameraSeguir`), a vista é a do jogo: a câmera atrás do jogador, virado para os 4 lados, e vale o lado mais caro; na sala de câmera fixa, a lanterna aponta para onde ela olha. A saída mostra o pior ponto (em metros) e os 5 mais caros, com as partes do quadro (`cenario=` CPU/GPU do cenário, `pers=` CPU/GPU do jogador e da barra, as etapas da lanterna e o cenário sem a sombra dela), e reprova o ponto acima do orçamento (`quadro_lento`). A cópia do jogo fica em `%TEMP%/ps1sala/<Jogo>` entre as rodadas, então só o que mudou é recompilado: cerca de 3 min na primeira vez e 1 min e meio nas seguintes (o gate inteiro leva ~8). **Mede, não aprova**: o commit continua pedindo o gate `emulator`.

**Português e inglês (E3, 27/10):** o jogo é escrito em português; para ter o inglês, rode um build e depois `ps1cli idioma iniciar projects/<Jogo>`: ele cria o `traducao_en.json` com os textos que o jogo mostra (o roteiro, as salas, os scripts, as cenas, o menu, os créditos e as músicas), na ordem do jogo. `ps1cli idioma traduzir projects/<Jogo>` pede à IA de texto local (o Qwen3-Coder 30B do `tools/ia`, ou o Qwen2.5 1.5B) o inglês do que falta, em lotes de linhas seguidas, mantendo a quebra em linhas de até 34 letras. Confira e corrija o arquivo à mão se quiser (cada item tem o `pt` e o `en`). No build, a tabela (`src/lang_data.c`) junta os textos traduzidos e os da engine (as Opções e a troca de botões já vêm em inglês), e o jogo ganha o item **IDIOMA** nas Opções (PORTUGUES / ENGLISH; a escolha vai para o cartão). Sem o arquivo, o jogo fica só em português e o item não aparece. Um texto sem tradução sai em português. Autoteste: `LANGTEST`.

**Menu de depuração e relato de bug (G3 e G4, 27/10):** só no disco de teste (`ps1cli build projects/<Jogo> --teste`). Jogando, aperte **L1 + L2 + R1 + R2 + SELECT** juntos: o jogo pausa e abre o menu, com **SALA** (esquerda/direita escolhe, X vai para ela), **INVENCIVEL**, **TODOS OS ITENS**, **PULAR A CENA**, **GRAVAR RELATO (CARTAO)** e **FECHAR**. O relato grava no diário do cartão um evento com a sala, a posição do jogador e a versão do jogo; quem testa aperta isso na hora do problema e depois o `tools/diario_cartao.py` lista cada relato. O disco final não tem o menu. Autoteste: `DEBUGMENUTEST`.

**Granulação de filme (G5, 27/10):** `"granulacao": 0 a 100` no `game_flow.json` (0 = desligada, o padrão): pontos claros e escuros espalhados a cada quadro, um leve tremor de brilho e um risco vertical de vez em quando, por cima da cena. Custa até 48 pontos (TILEs de 1 e 2 pixels) por quadro. O Hollow Creek usa 35. Autoteste: `GRAINTEST`.

**Vibração do DualShock (C1, 27/10):** o item **VIBRACAO** nas Opções (desligado por padrão; a escolha vai para o cartão). Ligado, o jogo passa a ler o controle 1 ele mesmo pela porta serial, no VBlank (pelo protocolo público do psx-spx: o 43h entra na configuração, o 4Dh destrava os motores, o 42h lê e manda a força), e o controle treme no tiro, no golpe recebido (mais forte na morte), no trovão e, com a tensão alta (o inimigo perto), numa batida de coração. Controle sem motor (o digital) só não treme. Desligado, nada muda: o leitor da BIOS lê como sempre. Pelo C: `Vibra_Pulso(forca 0-255, ms, pequeno)`. Autoteste: `VIBRATEST` (no emulador, o controle é o analógico do DuckStation); o tremor de verdade só se sente no console ou com um controle com vibração no PC.

**Música adaptativa (G1, 27/10):** na aba Músicas, cada sala tem a **Variante tensa** (no `music.json`, `"tenseMusic"` da sala): com o inimigo perto (a tensão de 0 a 100 do D1 chega a 60) o jogo troca a música da sala por ela e, quando a tensão cai a 25, volta (a folga evita ficar trocando na borda). A variante leva o mesmo ambiente da sala. No formato **XA** as duas ficam no mesmo arquivo, em canais diferentes, e a troca é só o filtro do canal: na hora, sem procurar no disco, no mesmo ponto do tempo. Componha as duas com o mesmo tamanho e andamento (a mesma música com mais instrumentos, por exemplo). Em CD-DA a troca funciona, mas recomeça a faixa. Se o projeto tiver mais de 8 músicas e a variante cair em outro arquivo XA, o build avisa. Autoteste: `MUSICLAYERTEST` (a sala 1 do MeuJogoPS1 usa a perseguição como variante).

### Texturas: dithering, paleta da sala e variantes (B1–B3, 26/10)

- **Dithering:** a conversão para 16 ou 256 cores espalha o erro (Floyd–Steinberg), então o degradê da foto ou da IA não
  vira degraus. `ps1cli convert texture in.bmp out.tim --bpp 8 --dither fs|ordenado|nenhum` (fs é o padrão).
- **Paleta da sala:** as texturas de um grupo dividem uma paleta só (as cores "conversam" e a VRAM guarda uma paleta
  em vez de uma por textura; só cabem 32 paletas de 8 bits na faixa abaixo da tela, as que sobram vão para o fundo das
  páginas de textura). `ps1cli texturas paleta-sala projects/<Jogo> casa tex1 tex2 tex3 [--cores 16|256]` cria o
  grupo (fica em `assets/textures/paletas.json`); sem nomes, refaz todos. O original de cada textura fica em
  `assets/textures/originais/` e o grupo é sempre refeito a partir dele.
- **Variantes de paleta:** a mesma imagem com outras cores (escuro, sujo, mofo, sangue, molhado, queimado, palido),
  custando só mais uma linha de paleta. `ps1cli texturas variantes projects/<Jogo> pare sujo sangue` (fica em
  `assets/textures/variantes.json`); no objeto da cena, `"Texture": {"Name": "pare", "TileMeters": 1, "Variante": 2}`
  usa a 2ª (sangue). 0 é a original.

### Faixas de acabamento e relevo pintado (B4/B6, 26/10)

- **Faixas de acabamento (trim sheet):** uma textura só com tiras horizontais (rodapé, batente, moldura, cano) que o
  cenário inteiro reaproveita. `ps1cli texturas faixas projects/<Jogo> acab rodape.png:16 batente.png:32 [--largura 128]`
  monta a folha das imagens (cada uma vira uma tira da altura pedida) e grava as faixas em `assets/textures/faixas.json`.
  No objeto, `"Texture": {"Name": "acab", "TileMeters": 1, "Faixa": 2}` (ou o campo **Faixa de acabamento** do
  inspetor): a tira repete ao longo do lado mais comprido de cada face e estica no outro (o rodapé e a verga correm na
  horizontal, o montante do batente na vertical). Não há atlas separado: no PS1 cada primitiva já leva a página e a
  paleta, e a paleta comum já vem da paleta da sala.
- **Sem nada saltado da parede:** o PS1 não tem z-buffer, e uma tira 2 cm à frente da parede some atrás dela em alguns
  ângulos. Por isso, faça o rodapé como uma placa **no plano** da parede, com a parede começando acima dele. O batente
  vai no plano da frente da porta. O Hollow Creek faz assim (`ferramentas/gerar_mundo.py`, `SALAS_COM_RODAPE`).
- **Relevo pintado:** a luz e a sombra do relevo pintadas dentro da textura (o claro do desenho vira alto; a luz vem de
  cima à esquerda). Num grupo de paleta: `ps1cli texturas paleta-sala ... --relevo 0.35` (fica no `paletas.json`);
  numa textura solta: `ps1cli texturas relevo projects/<Jogo> pare --forca 0.4`. Sempre a partir do original.
- **Tamanho:** a biblioteca aceita até 256x256; para o que o jogador vê de perto, 128x128 dá o dobro de nitidez (64
  texels por metro numa repetição de 2 m) por ~16 KB de VRAM em 8 bits.

### Decalques: manchas, sangue, sujeira, cartazes (B5, 26/10)

Um decalque é uma placa (um plano) com a textura da mancha, encostada até 6 cm da parede e paralela a ela, marcada na
cena com `"decalque": 1` (recorte: a mancha por cima, o transparente mostra a parede) ou `2` (multiplicar: a parede
vezes a cor da mancha; o branco não muda, o escuro escurece). O PS1 não tem z-buffer, então um plano colado na parede
"piscaria". Por isso o PC **assa** o decalque: recorta a parede embaixo da placa e põe ali uma textura nova (gerada em
`assets/textures/tex_z001.tim`, `z002`...) com a parede e a mancha já juntas. No console é uma textura como as outras:
sem custo de mistura e sem piscar. Custa a VRAM da textura nova (até 64x64 em 8 bits, ~4,5 KB). Os decalques não
colidem. No Hollow Creek eles ficam no `ferramentas/dados_salas.py` (DECALQUES) e as manchas no `gerar_texturas.py`.

### Luz assada (A1/A2, 26/10)

No `rooms.json`: `"luzAssada": {"ligada": true, "raios": 128, "rebatimentos": 2}`. Na exportação o PC calcula a luz de
cada canto do cenário: o ambiente com a sombra de contato, o sol e as lâmpadas **com sombra**, e a luz que rebate de
uma parede para a outra (a parede vermelha tinge o chão). O console usa a cor pronta. A lâmpada com `"ligavel": true`
fica fora do cálculo e continua acesa pelo console (o script pode apagar); as outras ficam fixas. Os triângulos de luz
quase igual saem lisos (mais baratos). O relatório do build mostra, por sala, os triângulos, os lisos e a luz média.

- **Subdivisão pela luz (A3):** onde a luz muda depressa (a borda da sombra, o halo da lâmpada) o PC corta os
  triângulos, porque a luz por vértice só desenha sombra onde há vértice. Opções em `luzAssada`: `subdividir` (true),
  `tolerancia` (0,10), `arestaMin` (0,25 m), `niveis` (2) e `extraMax` (20: no máximo 20% de triângulos a mais por sala).
- **Luz dos personagens (A4):** a cada 1 m, a 1 m do chão, o PC grava quanta luz chega de todos os lados (as paredes
  iluminadas clareiam, a parede de tijolo avermelha) e quanto do sol passa. O personagem e os objetos pegam a luz do
  lugar onde estão: escurecem no canto, clareiam perto da lâmpada.
- **No Studio (A5):** o botão **💡 Luz assada** da barra do Viewport calcula a luz assada da sala aberta (a mesma conta
  do build, em segundo plano) e mostra na Prévia PS1; clique de novo para voltar à luz de sempre. O inspetor do objeto
  tem **Decalque** (não, recorte, multiplicar) e **Variante de paleta** (as do `variantes.json`), com desfazer.
- **Pelo terminal:** `ps1cli luz projects/<Jogo> ligar|desligar [--raios N] [--rebatimentos N] [--extra N]` muda só o
  `luzAssada` do `rooms.json` e refaz o mundo, mostrando o relatório de cada sala.
- **Dica de arte:** a luz assada mostra a luz de verdade. Sala sem lâmpada fica escura (o "sol" não atravessa o
  telhado). Ponha uma lâmpada fixa por sala onde a cena pede uma poça de luz e deixe no escuro as salas do medo.

### Atmosfera da sala

No **🗺 Grafo de Salas** (ou no painel **Sala do jogo** do Viewport), com a sala selecionada: **Limpo**, **Silent Hill**, **Res. Evil** ou **MGS**. Define a neblina da GTE (início e fim), a cor distante/de fundo e o campo de visão; o jogo aplica ao entrar na sala (`atmosphere.c`).

**Cor livre da neblina (23/10):** no painel **Sala do jogo**, marque **Cor livre da neblina** e ajuste **R**, **G** e **B** (de 0 a 255; o quadradinho mostra a cor). A cor troca a da atmosfera na neblina e no fundo da tela só daquela sala; a distância e o campo de visão continuam os da atmosfera e do campo **neblina (m)**. A Prévia PS1 do Viewport já mostra a cor. Desmarcar volta à cor da atmosfera. No `rooms.json` fica `"fogColor": [r, g, b]`; o gate prova com o `FOGCOLORTEST`.

### BIOS

O card da BIOS (painel do projeto) identifica a BIOS pelo conteúdo: Sony (versão, data e região), OpenBIOS (livre, vem com a engine) ou arquivo vazio. Escolha outra no seletor; **🦆 Usar no DuckStation** a põe no emulador. A tela da Sony só aparece com BIOS da Sony e licença da mesma região. Ver [BIOS.md](BIOS.md).

### Licença do disco (opcional)

Desenvolvedores licenciados: coloque o seu `LICENSEA.DAT`, `LICENSEE.DAT` ou `LICENSEJ.DAT` em `projects/<Jogo>/license/` (pasta ignorada pelo git). O `make iso` passa `--system-area` ao masterizador, que grava os 16 setores da área de sistema (formatos aceitos: 16×2352, 16×2336 ou 16×2048 bytes) e informa a região. Sem o arquivo, a área fica zerada: o disco roda no emulador e em console com modchip, sem a tela de licença.

### Jogo em mais de um disco (Multi-CD)

No painel da sala (aba 🗺 Cenários), o campo **disco (Multi-CD)** diz em que disco a sala fica (1 a 4). Com salas em mais
de um disco, o build grava `output/game_disco1.bin`, `game_disco2.bin`... e o `output/game.m3u` (abra este no
DuckStation). O jogo mostra "INSIRA O DISCO N" ao passar por uma porta para uma sala de outro disco e só segue com o disco
certo. O botão **💿 Multi-CD: os discos** (aba ⚡ Build) mostra as salas de cada disco. O `output/game.bin` de sempre tem
tudo e não pede troca. Detalhes e a prova: [MULTI_CD.md](MULTI_CD.md).

### Atualizar a engine de um projeto antigo

Um projeto leva uma cópia do código da engine, feita quando foi criado; os projetos antigos não recebem sozinhos os
módulos novos. No Studio do PS1: ⚙ Configurações → **🔄 Atualizar a engine**; no do PS2: ⚙ Projeto → 🔧 Ferramentas.
Primeiro **🔍 Ver o que muda** (a lista dos arquivos novos e trocados); depois **⬆ Atualizar a engine do projeto**. Os
arquivos que o build gera (os dados do projeto, como o `world_rooms_data.c` e os `*_ia.c`), os scripts e os assets ficam
como estão, nada é apagado, e os arquivos trocados ficam guardados em `engine_anterior/<data>/` dentro do projeto. Pela
linha de comando: `ps1cli atualizar-engine projects/CasaFechada` (só mostra) e o mesmo com `--aplicar`; no PS2,
`ps1cli ps2 atualizar-engine <projeto>`. Compile depois para conferir.

### Preparar o CD

Esse comando valida cada asset e copia para `cd/ASSETS/TEXTURES|MODELS|AUDIO/` com nome 8.3 (ex.: `room_mansion.tmd` → `ROOM_MAN.TMD`). Também gera `include/assets_cd_paths.h` com macros dos caminhos no CD, para usar com `CdSearchFile`, por exemplo `CD_ASSET_TEXTURES_TEST_PAT`. Um asset inválido interrompe o processo com a mensagem do problema. O `build` executa este passo automaticamente.

## 5. Verificação (antes de considerar algo pronto)

```bash
python tools/verify/verify.py all
```

| Gate | O que prova |
|---|---|
| `dotnet` | Build .NET sem avisos e todos os testes passando |
| `runtime`, `game` | Build do zero numa cópia limpa; EXE válido; imagem de CD válida |
| `iso` | ISO9660 do PlayStation com BOOT válido e EDC correto |
| `assets` | Todos os TIM/TMD/VAG válidos |
| `antifake` | Nenhum padrão de sucesso simulado no código |
| `pytools` | Testes das ferramentas Python (masterizador: dados, faixas de áudio, área de sistema) |
| `emulator` | Jogo e runtime dão boot no DuckStation, desenham (lido da VRAM) e o jogo passa nos autotestes de CD, textura, Sound RAM, reverb, sons, música de CD, neblina da GTE, raster, acesso desalinhado, neblina em bitmap e memory card (lista em `GATES.md`) |
| `docs` | Todo caminho citado na arquitetura existe |
| `rapido` | (H5) o roteiro do `emulator` mais depressa, para o dia a dia: não vale como o gate `emulator` |
| `sala` | (31/10) mede uma sala só (`--sala <id>`), com e sem a lanterna, no tempo do console: mede, não aprova |

`SKIP` significa "ferramenta ausente" e **não conta como aprovação**. O gate do emulador lê o log do DuckStation; ele exige `[BIOS] TTYLogging = true` e `[Logging] LogToFile = true` nas configurações do DuckStation (ver `docs/EMULADOR_AUTOMACAO.md`).

### Regras de gráficos clássicos e analisador de rede (07/11/2026)

- `ps1cli regras <projeto> [--estrito]` confere o jogo de PS1 ou PS2 e os assets: imagem pré-pixelada, borda semitransparente de sprite, o teto clássico da resolução e as regras que o jogo declara no `regras_classicas.json`. `--json` antes do comando dá a saída em JSON.
- `ps1cli regras limites <largura> <altura>` mostra o teto de uma resolução. `ps1cli regras reduzir <img.png> [saida.png]` desfaz a ampliação de uma imagem pré-pixelada.
- No PS1, os avisos e erros também aparecem na certificação do build.
- `ps1cli ps2 analisador [--perfil casa|ruim|pedido52] [--perda %] [--banda KB/s] [--csv arq]` fica entre o jogo de PS2 e o servidor: conta o tráfego e simula uma rede ruim.

Os detalhes e a comparação com as fontes estão em [REGRAS_GRAFICOS_CLASSICOS.md](REGRAS_GRAFICOS_CLASSICOS.md).

## 6. Usar com IA (CLI com `--json`)

Todos os comandos do `ps1cli` aceitam `--json` e devolvem um objeto com `success`, `exitCode`, `data` e `errors` (cada erro com `code`, `file`, `line`, `column`, `message` e `fixSuggestion`). O código de saída é diferente de 0 em qualquer falha. Um agente pode, por exemplo:

1. `ps1cli toolchain --json`: conferir o ambiente;
2. editar `projects/<Jogo>/src/*.c`;
3. `ps1cli convert ... --json` e `ps1cli assets <projeto> --json`;
4. `ps1cli build <projeto> --json`: ler os erros estruturados do GCC e corrigir;
5. `python tools/verify/verify.py emulator --cue projects/<Jogo>/output/game.cue --marker PS1ENGINE:BOOT_OK`: confirmar que o jogo roda, lendo os marcadores TTY que o próprio jogo imprime com `printf`.

A ampliação da CLI para criar jogos com IA está planejada na fase F12 do `PLANO_DE_CORRECAO.md`.

**O plugin do Claude Code (item 56a).** As skills da engine (`jogo-ps1`, `jogo-ps2`, `gates-e-provas`,
`formatos-ida-e-volta`, `publicar-jogo`, `notas-de-campo`, `sprites-2d`, `video-vitrine`) ficam em
`claude/plugin-engine-ps/skills/` e já valem para o Claude Code aberto neste repositório (a cópia em `.claude/skills/`,
feita por `python tools/claude/sincronizar_skills.py`; o gate `docs` confere que as duas batem). Para usar em outra pasta,
instale o plugin: no Claude Code, `/plugin marketplace add <repositório>/claude` e `/plugin install engine-ps1-ps2`. As
notas de campo do hardware ficam em `docs/notas_de_campo/` (item 56d).

### Quem vem do Three.js (TJ1, 28/11/2026)

O que cada peça do Three.js vira aqui. O console não tem a cena montada a cada quadro no navegador: o que dá para
calcular no PC sai pronto no disco (regra 31). A versão do PS2 está em [ps2/COMO_CRIAR_JOGOS_PS2.md](ps2/COMO_CRIAR_JOGOS_PS2.md), seção 68.

| Three.js | PS1 (esta engine) |
|---|---|
| `Scene`, `Object3D`, `Group` (o grafo de cena) | as salas do `rooms.json` com os objetos de cada uma (aba 🏠 Cena); uma sala carregada por vez, a troca pelas portas |
| `PerspectiveCamera` | a câmera de cada sala (fixa, trilho, atrás, alta 3/4), escolhida no Studio |
| `AmbientLight`, `DirectionalLight`, `PointLight` | a luz da sala no `rooms.json` (calculada nos vértices), a lanterna e a neblina |
| `GLTFLoader` (glTF/GLB) | a importação do Studio (OBJ, glTF/GLB, FBX, PLY) para o TMD, e `tools/glb_para_ps1.py` |
| `AnimationMixer`, os clipes | o personagem de peças rígidas com as animações do Studio (andar, correr, pular, atacar) |
| `Material`, `Texture` | a TIM de 4 ou 8 bits, até 256×256, na VRAM de 1 MB |
| `Raycaster` | a colisão por caixas da sala (`collision.c`) e a navegação (`nav.c`) |
| física (cannon-es) | só a gravidade, o degrau e o pulo do jogador (os parâmetros do CP1) |
| `requestAnimationFrame` | o laço do jogo a 30 fps fixos (regra 16); o jogo reage pelo roteiro (`eventos.ps1s`) e pela IA (`.ps1ia`) |
| `Fog` | a neblina da sala (e a neblina em camadas) |

## 7. Não implementado

A lista do que fica para a 1.1 (o que espera o console ou o usuário) está em [ENGINE_1_0.md](ENGINE_1_0.md).

PS2 testado num console de verdade (falta o console do usuário: [ps2/TESTE_NO_CONSOLE.md](ps2/TESTE_NO_CONSOLE.md));
a SPU e a VRAM na telemetria ao vivo; download automático
da toolchain; a introdução exportada pelo "Game Director" não é usada pelo jogo; HMD completo (o personagem do PS1 é de
peças rígidas); a troca de disco pela tampa no DuckStation (Multi-CD, DT-150: precisa do menu do emulador).

Já existem (revisto em 2026-10-22): o 2D (Editor 2D, item 51), o vídeo STR (aba 🎬 Vídeos, `STRTEST`), o Multi-CD (seção
"Jogo em mais de um disco") e o fim certo da última faixa do disco (DT-81).
