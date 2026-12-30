# Viewport 3D do Studio

**Objetivo (aprovado em 10/10/2026):** um editor de cenas e malhas para jogos de PS1, com os atalhos e o jeito de usar do Blender, mas mais simples, mostrando só o que o console consegue usar e ligado ao resto da engine (salas, entidades, build e emulador). Feito **um capítulo por vez**.

| Capítulo | Conteúdo | Situação |
|---|---|---|
| 1 | Corrigir o viewport e ter um viewport de verdade: abrir arquivos 3D, navegar como no Blender, prévia do PS1, limites do TMD, conversão com eixo e escala | ✅ Concluído |
| 2 | Edição de objetos: cena com vários objetos, seleção, mover/girar/escalar (G/R/S + eixo), duplicar, apagar, desfazer/refazer | ✅ Concluído |
| 3 | Ligação com a engine: cena por sala, objetos → entidades do jogo, limites e portais da sala no viewport, atmosfera na prévia, F5 até o emulador; orçamento medido no emulador | ✅ Concluído |
| 4 | Edição de malha básica: vértices/faces, cor por face, orçamento de polígonos | ✅ Concluído |
| 5 | Personagens e animação: modelos prontos de baixa contagem de polígonos (peças rígidas por osso, como a maioria dos jogos de PS1), animações andar, correr, mirar, atirar, ser atingido e morrer, editáveis no viewport com linha do tempo; exportação para C e reprodução pela GTE com teste no emulador | ✅ Concluído |

Fonte dos atalhos e do comportamento: o código-fonte do Blender na documentação do projeto (`DocumentaçãoExterna/cod fonte 3`): `scripts/presets/keyconfig/keymap_data/blender_default.py` (atalhos), `source/blender/editors/space_view3d/view3d_navigate_*.cc` (órbita "turntable" de 0,4°/pixel, zoom de 1,2 por clique), `release/datafiles/userdef/userdef_default_theme.c` (cores) e `scripts/addons_core/io_scene_fbx/` (estrutura do FBX e tabela de eixos).

---

## Capítulo 1 — o que havia de errado

| # | Problema | Causa |
|---|---|---|
| 1 | O modelo aparecia numa miniatura de 168×80 pixels | Não existia viewport: só um desenho estático |
| 2 | PLY, FBX e glTF falhavam sempre, apesar de oferecidos na janela de abrir | O importador só lia OBJ e TMD |
| 3 | Modelos grandes não apareciam ("malha inválida") | A prévia passava pela conversão para TMD (limite de ±32 m) |
| 4 | Os controles de órbita não giravam o modelo | Só moviam o desenho do gizmo |
| 5 | Quadro "Prévia da malha ativa" sempre vazio; gizmo cobria o botão de compilar | Prévia nunca recebia a malha; erro de layout |
| 6 | Presets de câmera ("Hall Principal", "Corredor L"...) e câmera seguidora só escreviam no log | Fachada: não mudavam nada |
| 7 | Abrir um `.c` pela árvore mostrava o Grafo de Salas | Aba escolhida por número fixo (1 em vez de 2) |
| 8 | **Modelos importados ficavam de cabeça para baixo no jogo** | O conversor copiava as coordenadas sem converter os eixos (Blender/OBJ/glTF: Y ou Z para cima; PS1: Y para baixo) |
| 9 | Botão "DPCS" só trocava a cor de fundo do cartão | Fachada |

## Capítulo 1 — o que foi feito

**Leitura de arquivos** (`src/Ps1Engine.Core/Scene/`):

| Formato | Leitor | Detalhes |
|---|---|---|
| OBJ | `ObjSceneReader.cs` | Objetos separados (`o`), cor do material (`Kd` do `.mtl`), cor por vértice, índices negativos |
| glTF 2.0 / GLB | `GltfReader.cs` | Hierarquia de nós com transformações, índices 8/16/32 bits, triângulos/strip/fan, COLOR_0 e cor do material (convertida de linear para sRGB) |
| FBX binário 7.x | `FbxReader.cs` | Implementação própria a partir da estrutura documentada no importador do Blender: eixos do arquivo (tabela do Blender), unidade em centímetros, hierarquia, ordem de rotação, pré/pós-rotação, pivôs, transformação geométrica, cor do material por polígono. FBX em texto (antigo) não é lido |
| PLY | `PlyReader.cs` | ASCII, binário little e big endian, cor por vértice |
| TMD | `ModelLoader.cs` | Lê as primitivas F3/F4 lisas (as que a engine gera) |

Tudo sai em **metros nos eixos do PS1** (X direita, Y para baixo, Z afastando da câmera). Arquivos com Y para cima viram (x, −y, −z); com Z para cima, (x, −z, y) — rotações, sem espelhar.
`ModelReport.cs` confere os limites do TMD (coordenadas int16 com 1 m = 1024 → ±31,99 m; até 65535 vértices/faces) e sugere a escala.
`MeshImporter.ToTmd` (Studio e `ps1cli convert mesh`) passou a usar estes leitores: aceita os 5 formatos, converte os eixos e grava a cor de cada face.

**Viewport** (`src/Ps1Engine.Studio/Viewport3DControl.cs` + `src/Ps1Engine.Studio/MainWindow.Viewport.cs`):
- câmera orbital (`src/Ps1Engine.Core/Scene/OrbitCamera.cs`), perspectiva e ortográfica;
- grade do chão adaptativa, eixos coloridos, gizmo de eixos com aviso "Y para baixo (PS1)";
- modos Sólido, Arame, Sólido + arame e **Prévia PS1** (vértices presos à grade de 320×240 e faces de costas ocultas, como no console);
- arrastar e soltar arquivos no viewport;
- painel lateral: informações do modelo, limites do PS1, eixo do arquivo, escala (com "Usar sugerida") e "Compilar para TMD".

**Controles (iguais ao Blender, com alternativas para quem não tem botão do meio ou teclado numérico):**

| Ação | Blender | Também |
|---|---|---|
| Girar a vista | botão do meio | arrastar com o botão esquerdo |
| Mover a vista | Shift + botão do meio | Shift + arrastar |
| Zoom | roda, Ctrl + botão do meio | `+` / `−` |
| Enquadrar tudo | Home | botão "Enquadrar" |
| Enquadrar selecionados | ponto do numérico | `.` |
| Frente / direita / topo | numérico 1 / 3 / 7 (Ctrl = oposto) | 1 / 3 / 7 da fileira de cima, botões |
| Perspectiva ↔ ortográfica | numérico 5 | 5, botão |

**Removido (fachadas):** presets de câmera e câmera seguidora que só escreviam no log, sliders de órbita que não giravam nada, mini-monitor, botão DPCS. A câmera de jogo volta de verdade no capítulo 3, como objeto da cena exportado para o jogo.

## Provas do capítulo 1

- `tests/Ps1Engine.Tests/ModelLoaderTests.cs`: arquivos **exportados pelo Blender 5.0.1** (em `tests/Ps1Engine.Tests/Data/Modelos/`): o mesmo cubo deslocado em OBJ, GLB e PLY cai no mesmo lugar nos eixos do PS1; faces continuam para fora; cor do material; objetos separados; Suzanne inteira; PLY ASCII e big endian; cena com hierarquia, rotação e escala em FBX com três configurações (padrão, Z para cima, escala 2) igual vértice a vértice ao GLB; modelo grande com escala sugerida; TMD gerado com Y para cima negativo.
- `tests/Ps1Engine.Tests/OrbitCameraTests.cs`: vistas, sensibilidade e zoom do Blender, enquadramento, raio do mouse.
- `tests/Ps1Engine.Tests/Viewport3DTests.cs`: o Studio aberto sem janela (Avalonia.Headless): abre os arquivos do Blender e desenha; botão do meio + arrasto gira 40° em 100 pixels; Shift move; roda aproxima 1,2×; teclas 1/3/7/5/Home; botões de exibição; compilar para TMD; modelo grande; arquivo quebrado não fecha o modelo aberto; `.c` abre no Editor.
- `python tools/verify/verify.py all`: 9 PASS.

## Capítulo 2 — edição de objetos

**Core** (`src/Ps1Engine.Core/Scene/`, testável sem interface):
- `SceneDocument.cs`: objetos com posição (m), rotação (graus, ordem X→Y→Z), escala, pai opcional e "oculto"; seleção com objeto ativo; desfazer/refazer por instantâneos (64 passos); duplicar (nomes `.001` como o Blender, malha compartilhada), apagar (filhos ficam soltos sem sair do lugar), ocultar/mostrar, definir/remover pai mantendo a posição no mundo; escolha com o mouse (raio contra triângulos, Möller–Trumbore); malhas com as transformações aplicadas para exportar.
- `TransformSession.cs`: G/R/S interativos como no Blender — trava de eixo (X/Y/Z) e de plano (Shift+X/Y/Z), número digitado, Ctrl encaixa (0,1 m; **5°, o padrão do Blender**, conferido em `versioning_420.cc`; escala 0,1), Ctrl+Shift encaixe fino; o mover travado num eixo usa a interseção exata do raio do mouse com a linha do eixo (como o Blender), sem erro de perspectiva.
- `Primitives.cs`: cubo, plano, cilindro, esfera e cone de baixa contagem de polígonos, fechados e com as faces para fora.
- `SceneFile.cs`: arquivo de cena `scenes/<nome>.ps1scene.json` (texto), com as malhas embutidas e compartilhadas uma vez só.

**Viewport e janela** (`src/Ps1Engine.Studio/Viewport3DControl.cs`, `src/Ps1Engine.Studio/MainWindow.Viewport.cs`):
- clique seleciona, Shift+clique soma, clique no vazio limpa; contorno laranja nos selecionados e ponto de origem;
- ferramentas Selecionar / Mover / Girar / Escalar com **gizmo arrastável** (setas, anéis e alças por eixo);
- atalhos do Modo Objeto do Blender (conferidos no keymap dele): G, R, S, X/Y/Z, Shift+X/Y/Z, números, Enter/Espaço/clique confirma, Esc/botão direito cancela, Shift+D, X/Delete, A, Alt+A, Ctrl+I, H, Shift+H, Alt+H, Shift+A, Ctrl+P, Alt+P, F2, Ctrl+Z, Ctrl+Shift+Z;
- lista de objetos com a hierarquia (pai e filhos recuados), sincronizada com a seleção;
- painel do objeto ativo: nome, posição, rotação e escala editáveis (Enter aplica e vai para o histórico; valor inválido é recusado);
- barra: importar, adicionar (menu), nova/abrir/salvar cena, desfazer/refazer, ferramentas, duplicar, apagar; os botões "Desfazer/Refazer" do topo da janela agem na cena quando a aba do viewport está aberta;
- "Compilar para TMD" exporta os selecionados (ou a cena inteira) com posição, rotação e escala aplicadas.

**Defeitos encontrados no caminho:** **DT-68** — os botões "Desfazer/Refazer" do topo testavam `SelectedIndex == 1` (o Grafo de Salas) para decidir se desfaziam o código do Editor: no Editor eles nunca desfaziam o código. Durante o desenvolvimento os testes pegaram também: travamento da lista de objetos ao clicar num item (a lista era refeita dentro do próprio evento), "R Y 90" dando 89,98° (perda de precisão do `asin` perto de 90°) e o arrasto da seta do gizmo errando 15% em perspectiva — todos corrigidos antes do commit.

**Provas:** `tests/Ps1Engine.Tests/SceneEditingTests.cs` (23 testes do Core) e `tests/Ps1Engine.Tests/ViewportEditingUiTests.cs` (9 testes pela interface: cliques, teclas e arrasto do gizmo no Studio sem janela, com imagens). `verify.py all`: 9 PASS, 186 testes .NET.

**Diferença consciente em relação ao Blender:** os eixos são os do PS1 (Y vertical, crescendo para baixo), porque é o que vai para o jogo; no Blender o vertical é Z. O gizmo e o painel mostram "Y (baixo)" para não confundir. Apertar o mesmo eixo duas vezes destrava (no Blender alterna para o eixo local; eixo local ainda não existe aqui).

## Capítulo 3 — ligação com o jogo

**Ideia:** cada sala do jogo é uma cena do Viewport. O arquivo `rooms.json` do projeto é a **fonte única** do mundo (salas, limites, atmosfera, áudio e portais); o Grafo de Salas e o Viewport editam o mesmo arquivo, e o build (F5 no Studio ou `ps1cli assets`) gera o jogo a partir dele.

**Core** (`src/Ps1Engine.Core/World/`, `src/Ps1Engine.Core/Scene/`):
- `WorldFile.cs`: o `rooms.json` (salas com limites em metros, cena, atmosfera, reverb, faixa de CD, som ambiente; portais com a área de disparo e o ponto de chegada em metros). Validado na leitura.
- `WorldBuilder.cs`: para cada sala lê `scenes/sala_<id>.ps1scene.json` e gera:
  - o **cenário** num TMD só (`assets/models/salaNNN.tmd`), com as transformações aplicadas;
  - as **entidades** com um TMD por malha (compartilhado) e a matriz de mundo pronta para a GTE (Q12, vetor-coluna; escala até ~8×);
  - a **câmera** da sala como matriz de vista (inversa da câmera, sem escala);
  - o **orçamento**: triângulos da sala contra o buffer de primitivas do jogo (128 KB / 20 bytes = 6553 por quadro); acima disso o build **para** com o motivo;
  - por fim `src/world_rooms_data.c` e `include/world_rooms.h` (`WorldRoomsCodegen`), com câmera, entidades e portais em unidades do jogo (1 m = 1024).
- `ObjectKind` em cada objeto da cena: **Cenário** (vai no TMD da sala), **Entidade** (objeto do jogo) ou **Câmera do jogo**.
- `MeshSubdivision.cs`: divide triângulos grandes (bissecção pela aresta mais longa, sem frestas em T, mantendo cor e orientação). Ver "Polígonos grandes" abaixo.

**Jogo** (`projects/MeuJogoPS1/`):
- `src/room_render.c` (novo): ao entrar na sala lê do CD o TMD da sala e os das entidades (sem `malloc`), valida o TMD e desenha: RTPT, NCLIP (faces de costas fora), AVSZ3 na Ordering Table, luz fixa (a mesma da Prévia PS1) e a neblina da sala pela GTE (DPCS). As entidades usam `CompMatrix(vista, mundo)`.
- `src/main.c`: desenha a sala pela câmera dela; o jogador também passa pela vista da sala; a primeira sala é a primeira do mundo (antes era sempre a 0).

**Studio** (`MainWindow.Mundo.cs`, `Viewport3DControl.cs`):
- seletor **Sala:** na barra do Viewport — escolher uma sala abre a cena dela; trocar de sala, trocar de projeto ou apertar F5 grava a cena antes;
- caixas desenhadas na cena: **limites da sala** (verde), **área de cada portal** (laranja, com o nome da sala de destino) e a **chegada** de quem vem de outra sala (azul, com a altura do jogador);
- painel **Sala do jogo**: limites em metros, "Limites = cenário da cena", atmosfera, portais (área e chegada em metros) e "Área do portal = objeto ativo" (ponha um cubo na porta e clique); orçamento da sala como o jogo vai ver;
- **Papel no jogo** do objeto ativo (Cenário / Entidade / Câmera), com desfazer;
- **Adicionar → 🎥 Câmera do jogo** cria a câmera no ponto de vista atual; **🎥 Olhar por ela** (no grupo Câmera do jogo) olha pela câmera da sala com o campo de visão do jogo (tela de 240 linhas, distância de projeção H da atmosfera);
- **Prévia PS1** com a sala: fundo na cor da atmosfera, a mesma luz do jogo e a neblina calculada pelas mesmas contas da GTE (`Ps1GteDepthQueuing`, fator IR0 do 3º vértice como o DPCS);
- F5 (passo 2) grava `rooms.json` e roda o `WorldBuilder`; problema na sala (orçamento, escala, cena ilegível) **para o build** com o motivo no log.

**Polígonos grandes (DT-72).** A GPU do PS1 **não desenha** polígonos com vértices a mais de 1023 pixels na horizontal ou 511 na vertical, e a GTE satura as coordenadas de tela em −1024..+1023 (psx-spx). No primeiro teste, o piso de 2 triângulos de 8 × 14 m saía torto e a parede esquerda sumia. A solução é a dos jogos da época, em duas partes:
1. na exportação, `MeshSubdivision` divide o que tiver aresta acima de **4 m** (com 2 m a sala de exemplo ia para 1672 triângulos e a CPU gastava 591 linhas por quadro, mais de 2 quadros);
2. no jogo, `room_render.c` lê o FLAG da GTE depois do RTPT (bits 13, 14 e 17: SY/SX saturados, divisão saturada) e o tamanho na tela; o triângulo que estoura é dividido em 4 na hora (pontos médios), até 3 níveis, e só o que ainda estoura é descartado (contado em `RoomRender_RejectedTriangles`). Triângulo inteiro atrás da câmera (SZ = 0) não é dividido. Na sala de exemplo, pela câmera dela: 298 triângulos na tela de 462 e 181 pedaços descartados, sem buracos visíveis na imagem do quadro 240.

**Defeitos encontrados no caminho:**
- **DT-69:** o mundo nunca chegava ao jogo como geometria — o grafo gerava só caixas de limites, o jogo desenhava apenas o cubo do jogador e o F5 regravava `world_rooms_data.c` a partir do grafo enquanto o build regravaria a partir de outra fonte. Agora há uma fonte só (`rooms.json`) e um gerador só (`WorldBuilder`).
- **DT-70:** os portais nunca disparavam — a posição do jogador (fix16, metros × 65536) era comparada com as caixas em unidades do mundo (metros × 1024). Corrigido com a conversão `>> 6`; o autoteste `PORTALTEST` prova.
- **DT-71:** o cubo do jogador usava `Q12_ONE` (4096) como "1,0": num mundo em que 1 m = 1024, era um cubo de 8 m que cobria a câmera. Agora tem 0,5 × 1,5 × 0,5 m, em pé no chão.
- **DT-72:** polígonos grandes deformados ou sumindo perto da câmera (acima).

**Provas:**
- `tests/Ps1Engine.Tests/WorldBuilderTests.cs` (10 testes): conversão para a matriz da GTE conferida contra System.Numerics, escala acima de 8× recusada, vista da câmera, **sinal do NCLIP** das faces da frente dos primitivos (negativo, como o jogo espera), sala completa com TMD/câmera/entidade/portal em unidades, orçamento estourado para o build, projeto sem `rooms.json`.
- `tests/Ps1Engine.Tests/MeshSubdivisionTests.cs` (5 testes): arestas curtas e área mantida, orientação mantida, malha fechada continua fechada sem frestas em T.
- `tests/Ps1Engine.Tests/ViewportWorldUiTests.cs` (5 testes pela interface): salas vindas do `rooms.json`, cada sala abre a própria cena, caixas de limites/portal/chegada, edição de limites e portal gravando no `rooms.json` (valor inválido recusado), gravação automática ao trocar de sala, papel do objeto com desfazer, câmera do jogo e "ver pela câmera", passo do F5 gerando `world_rooms_data.c` com uma entidade nova.
- **Emulador** (`verify.py emulator`): `ROOMTEST OK` (TMD da sala e das entidades lidos do CD e validados, câmera presente), `PORTALTEST OK` (jogador dentro da área do portal muda para a sala 2), `ROOMDRAW OK` (quadro 240, já em jogo: triângulos da sala na tela) e a imagem `tools/verify/saida/jogo_quadro_240.png`, remontada da tela do emulador (80×60 pontos lidos da VRAM).

## Capítulo 4 — edição de malha (Modo Edição)

**Tab** no objeto ativo entra no Modo Edição, como no Blender (câmeras do jogo não têm malha para editar). A malha do PS1 aqui é de **triângulos lisos com uma cor por face** — exatamente o que o TMD da engine guarda e o jogo desenha.

**Atalhos** (conferidos em `km_edit_mesh` do keymap do Blender, `DocumentaçãoExterna/cod fonte 3`):

| Tecla | O que faz |
|---|---|
| Tab | entra/sai do Modo Edição |
| 1 / 3 | escolher vértices / faces (a seleção é convertida ao trocar, como no Blender) |
| clique, Shift+clique | escolhe / soma ou tira (só o que está visível: vértice escondido atrás de uma face não é pego) |
| A, Alt+A, Ctrl+I | tudo, nada, inverter |
| B | caixa de seleção (arraste; Ctrl ao soltar tira da seleção; Esc ou botão direito cancela). Também funciona no Modo Objeto |
| L, Ctrl+L | escolhe o que está ligado ao elemento sob o mouse / à seleção |
| G, R, S | mover, girar, escalar os vértices escolhidos, com X/Y/Z, Shift+X/Y/Z, número digitado e Ctrl para encaixar — as mesmas regras do Modo Objeto |
| E | extrudar: as faces escolhidas ganham paredes e já saem andando **na direção da normal** (digite a distância) |
| F | criar face com 3 ou 4 vértices escolhidos, de frente para a vista |
| M | mesclar os vértices escolhidos no centro deles |
| X / Delete | apagar (modo vértice: os vértices e as faces que os usam; modo face: as faces) |
| Shift+D | duplicar as faces escolhidas e mover |
| Alt+N | virar as faces (o PS1 só desenha a frente) |
| Ctrl+Z / Ctrl+Shift+Z | desfazer / refazer (cada operação é um passo) |

No painel **Editar malha**: os mesmos comandos em botões, **Subdividir** (cada face escolhida vira 4; as vizinhas são ajustadas, sem fresta em T), **Simetrizar X/Z** (a metade +X ou +Z vai espelhada para o outro lado, soldada no meio), **UV automática** (cada lado da peça vira uma ilha de UV, sem sobrepor), uma **paleta de cores** e um campo "R G B" para pintar as faces escolhidas, e a **conferência para o PS1**: triângulos degenerados (área zero — o NCLIP não decide o lado), vértices soltos (não vão para o jogo), limites do TMD (±32 m) e, dentro de uma sala, quanto a sala usa do orçamento de triângulos por quadro.

**Como funciona por dentro** (`src/Ps1Engine.Core/Scene/MeshEditing.cs`):
- `MeshEditState`: modo e seleção (índices de vértices e faces) do objeto em edição.
- `MeshOps`: as operações; cada uma recebe uma **cópia** da malha e devolve a nova. Com isso o desfazer é exato e a malha compartilhada por cópias de um objeto (Shift+D no Modo Objeto) **só muda no objeto editado**.
- `MeshPick`: vértice mais perto na tela (até 12 px), face sob o mouse (raio contra triângulo) e caixa, sempre só o que está visível.
- `MeshTransformSession`: o G/R/S dos vértices. A matemática do mouse, das travas e do número digitado saiu do `TransformSession` para uma base comum (`TransformSessionBase`), a mesma nos dois modos.
- A orientação segue a do motor (normal = (v1−v0)×(v2−v0), para fora): extrudar, criar face e subdividir mantêm a malha fechada e coerente, que é o que o NCLIP do jogo precisa.

**Diferenças conscientes em relação ao Blender:** M mescla direto no centro (o Blender abre um menu com 5 opções); Alt+N vira as faces direto (o Blender abre o menu de normais); não há seleção de arestas (tecla 2) nem corte em laço (Ctrl+R), faca (K), chanfro e "inset" — ver limitações.

**Provas:**
- `tests/Ps1Engine.Tests/MeshEditingTests.cs` (15 testes do Core): troca de modo, G com número e desfazer exato, cancelar sem tocar a malha, cópia que não muda, girar/escalar no centro, extrudar o topo do cubo e subir 1 m na normal (malha fechada, volume 12 m³, faces para fora), apagar face e tampar com F de frente para a vista, apagar vértice, mesclar, subdividir sem fresta, duplicar + ligados, virar + pintar + desfazer, operação sem seleção não entra no histórico, clique e caixa só no que está visível, conferência de degenerados.
- `tests/Ps1Engine.Tests/ViewportMeshUiTests.cs` (4 testes pela interface, com teclado e mouse): Tab, clique e Shift+clique em vértices, `G Y -1 Enter`, Ctrl+Z; modo face, clique nas faces de cima, `E 1 Enter`, cor pela paleta e **o TMD compilado com os 20 triângulos, as 2 faces vermelhas e o topo a 2 m**; B caixa (só os 4 vértices da frente), X, F, Alt+N, Ctrl+Z; editar uma cópia não muda a outra; câmera não entra no Modo Edição.

## Capítulo 5 — personagens e animação

**Técnica:** personagens de **peças rígidas** presas em juntas, como a maioria dos jogos de PS1: cada peça (quadril, tronco, cabeça, braços, antebraços, coxas, canelas, arma) é uma malha que gira inteira, sem deformar vértices. Na cena, o personagem é um objeto **raiz** vazio (nos pés: é o ponto que o jogo posiciona) com as peças como filhos; a raiz guarda os **clipes**. Eixos do PS1: o personagem olha para **+Z** (a frente do jogo), a direita dele é +X, os pés ficam em Y = 0.

**Personagens prontos** (Adicionar → 🧍 Personagem pronto): **Soldado** (12 peças, 204 triângulos, com arma na mão direita) e **Humano** (11 peças, 192 triângulos). Os dois vêm com 7 clipes a 30 quadros por segundo:

| Clipe | Quadros | Laço | O que faz |
|---|---|---|---|
| parado | 60 | sim | respira (tronco, cabeça e braços) |
| andar | 32 | sim | passos alternados, braço oposto à perna, quadril sobe e desce |
| correr | 20 | sim | passada longa, joelho bem dobrado, cotovelos a 80°, tronco inclinado |
| mirar | 30 | sim | braço direito esticado para a frente com a arma, o esquerdo apoiando |
| atirar | 10 | não | a mira com o coice da arma |
| ser atingido | 14 | não | tronco e cabeça jogados para trás, braços abertos, um passo para trás |
| morrer | 45 | não | joelhos cedem, cai de costas e fica deitado no chão |

**Linha do tempo** (embaixo do viewport, aparece quando o objeto ativo é de um personagem): clipe, nome, duração, laço, ＋ clipe (com a pose atual), apagar clipe, ⏮ ◀ ▶ ⏭, ▶ Tocar, a barra de quadros, ◆ Chave, ◇ Apagar chave e 💾 Salvar personagem no projeto. Atalhos do Blender (conferidos no keymap dele): **I** insere chave (posição e rotação das peças escolhidas; só a raiz escolhida = todas), **Alt+I** apaga, **Espaço** toca/para, **←/→** quadro a quadro, **Shift+←/→** início/fim. Para animar: escolha o quadro, gire as peças com R (ou o gizmo) e aperte I. Entre as chaves, a posição é linear e a rotação é esférica (quatérnio), sem os saltos dos ângulos. Renomear uma peça renomeia a trilha dela; tudo tem desfazer.

**Para o jogo** (`src/Ps1Engine.Core/World/CharacterBuilder.cs`): 💾 grava o personagem em `characters/<nome>.ps1char.json` (o mesmo formato das cenas) e gera `src/characters_data.c`. O F5 grava de novo os personagens da cena que já têm arquivo e gera o C; o `ps1cli assets` e o build também geram. No C:
- a malha de cada peça vai **dentro do executável** (não lê do CD);
- cada clipe vai **já calculado**: por quadro, a `MATRIX` de cada peça no espaço do personagem. O PS1 só escolhe o quadro e compõe com a matriz do personagem e da câmera (`CompMatrix`): nenhum seno, cosseno ou hierarquia por quadro. Custo: ~80 KB de RAM para os 7 clipes do Soldado (de 2 MB);
- `src/character.c` (novo): achar personagem e clipe, tocar, avançar pelo **tempo** (`VSync(-1)` conta os quadros de vídeo; 60 por segundo em NTSC e 50 em PAL, por `GetVideoMode()`), então a animação não fica lenta se o jogo cair para 30 quadros por segundo; clipe sem laço para na última pose;
- as peças são desenhadas pela mesma rotina da sala (`RoomRender_DrawTris`: NCLIP, OT, luz, neblina, divisão perto da câmera).

**No jogo:** o personagem chamado **Jogador** (ou o primeiro de `characters/`) substitui o bloco do jogador. Controles: ←/→ giram, ↑/↓ andam **para onde ele olha** (controle "tanque", como Resident Evil), L1/R1 de lado, **Círculo** corre, **R2** mira (parado) e **X** atira enquanto mira. Andar a 1,4 m/s e correr a 4 m/s.

**Defeitos encontrados no caminho:**
- **DT-76:** o jogador andava 0,25 m por quadro (15 m/s) e sempre no eixo Z do mundo, não para onde estava virado; com um personagem andando isso ficava evidente. Agora a frente vem da própria matriz da GTE e a velocidade é por segundo.
- **Custo da sala (DT-74):** com o personagem a CPU chegou a 262 de 263 linhas. Duas correções sem mudar a imagem: a luz passa a ser calculada só para os triângulos de frente, levando a direção da luz para o espaço do modelo uma vez por peça; e os triângulos inteiramente fora da tela não são mais divididos perto da câmera (eram os 181 "descartados"). Resultado: **160 linhas** com sala e personagem.

**Provas:**
- `tests/Ps1Engine.Tests/CharacterAnimationTests.cs` (9 testes): interpolação (45° no meio de 0° e 90°, laço da última para a primeira chave, sem laço para no fim), chaves trocadas/apagadas/cortadas, Soldado em pé no chão (1,6–1,85 m) olhando para +Z, **o sentido de cada animação** (no andar, pé esquerdo à frente no quadro 0 e o direito no 16; na mira, a arma à frente na altura do ombro; no morrer, deitado de costas sem atravessar o chão), **as poses exportadas batem com o editor** (vértice pela matriz da GTE contra o Core, diferença menor que 2,5 unidades de 1/1024 m), o C gerado (com o personagem e sem nenhum) e a proteção de arquivo escrito à mão, renomear peça renomeia a trilha, desfazer, arquivo de cena com os clipes.
- `tests/Ps1Engine.Tests/ViewportAnimationUiTests.cs` (3 testes pela interface): adicionar o Soldado, clipes na lista, →, Shift+→, Shift+←, a pose do quadro nas peças, Espaço toca e para, morrer até o fim; I insere a chave só na peça escolhida, Alt+I apaga, Ctrl+Z desfaz, clipe novo e campos; gravar o personagem no projeto e o passo do F5 regravando-o, e o personagem fora do TMD da sala.
- **Emulador:** `CHARTEST OK nome=Jogador pecas=12 clipes=7 tri=204` (cada clipe toca exatamente a duração dele: o de laço volta ao quadro 0, o sem laço para no último) e `CHARDRAW OK clipe=andar` (o jogador andando na tela no quadro 240, na imagem `tools/verify/saida/jogo_quadro_240.png`).

## Capítulo 6 — tela em 4 vistas (04/11/2026)

**Ctrl+Alt+Q** (o "Toggle Quad View" do Blender, conferido no keymap) ou **▦ 4 vistas** na barra: Topo (cima, esquerda), a vista livre (cima, direita), Frente (baixo, esquerda) e Direita (baixo, direita), como no Blender. A lógica fica em `src/Ps1Engine.Studio/QuatroVistas.cs` e serve ao Viewport do PS1 (`MainWindow.QuatroVistas.cs`) e às abas 🏠 Cena e Modelos do PS2.

- As vistas fixas são `Viewport3DControl` com `GiroTravado` (arrastar e o botão do meio movem a vista em vez de girar) e câmera ortográfica.
- A cena é a mesma (`SceneDocument`): a seleção, o Modo Edição e o desfazer são um só para as quatro.
- A vista livre liga as fixas como espelhos (`LigarEspelho`): a cada desenho dela, as fixas copiam a cena, a sombra, o canal, o aramado, as texturas, a luz assada, os eixos do PS2, as marcas e a ferramenta, e redesenham só se algo mudou. A Prévia PS1 fica só na livre.

**Provas:** `tests/Ps1Engine.Tests/ViewportQuatroVistasUiTests.cs` (pela interface: as 3 vistas ortográficas na mesma cena, escolher e mover com G X 2 na vista de Frente, Ctrl+Z nela, arrastar na de Topo move sem girar, a livre continua girando, Ctrl+Alt+Q volta) e `tests/Ps2Engine.Tests/Ps2QuatroVistasTests.cs` (as abas Cena e Modelos do PS2: eixos do PS2, a troca de sala chega às fixas, a textura do modelo).

## Capítulo 7 — pose: IK, grupos, espelho e gravar na origem (04/11/2026)

A linha **Pose** da linha do tempo (aparece com um personagem ativo). A conta fica em `src/Ps1Engine.Core/Scene/CharacterPose.cs`; a tela em `MainWindow.Pose.cs`.

- **🦾 IK**: ligado, arrastar o braço, o antebraço, a coxa ou a canela leva a mão (ou o pé) até o mouse, no plano da tela. É o IK de dois ossos pela lei dos cossenos (o mesmo do `ik.c` do PS2 e do IK dos pés do PS1): a junta de cima não sai do lugar, os comprimentos não mudam, o cotovelo continua do lado em que já estava dobrado; com o membro quase reto, o joelho dobra para a frente e o cotovelo para trás. Longe demais, o membro estica na direção do mouse. O arraste inteiro é um passo só do Ctrl+Z; **I** grava a chave. No console não custa nada: vira chave como as outras.
- **Grupo**: cabeça e tronco, braço esquerdo, braço direito, perna esquerda, perna direita (as coleções de ossos do Blender), achados pela hierarquia e não pelo nome. Escolher um grupo seleciona as peças dele.
- **Copiar pose (Ctrl+C)**, **Colar (Ctrl+V)** e **Colar espelhado (Ctrl+Shift+V)**, os atalhos do Blender: a pose das peças escolhidas (ou de todas) vai para o mesmo personagem ou para outro com as mesmas peças; espelhada, o lado esquerdo vai para o direito (nomes terminados em E/D, Esquerdo/Direito, L/R, Left/Right, _l/_r) e a peça do meio espelha nela mesma. Com isso o ciclo de andar se faz pela metade.
- **📂 Abrir personagem...** abre um `.ps1char.json` de qualquer pasta com tudo (textura, perfil, colisão; o menu antigo perdia a textura) e **💾 Gravar na origem** grava de volta no mesmo arquivo. No Hollow Creek a Claire é `projects/ValeDoEspinho/ferramentas/claire_trellis.ps1char.json` (o `gerar_mundo.py` copia dele para o `characters/jogador.ps1char.json`): abra e grave esse.

**Provas:** `tests/Ps1Engine.Tests/CharacterPoseTests.cs` (os grupos e as cadeias do Soldado, do Humano e da Claire; o IK leva a ponta ao alvo sem mudar o ombro nem os comprimentos em todos os membros da Claire; o joelho dobra para a frente e não vira; longe demais estica; os nomes do outro lado; colar espelhado na Claire) e `tests/Ps1Engine.Tests/ViewportPoseUiTests.cs` (pela interface: escolher o grupo, ligar o IK e arrastar o antebraço até a mão chegar ao ponto, Ctrl+Z desfaz o arraste inteiro, Ctrl+C e Ctrl+Shift+V deixam as mãos em espelho; abrir de fora do `characters/` e gravar na origem com a textura).

**No PS2 (04/11):** a pose, o IK e a folha de chaves servem também ao personagem do PS2, sem mudar o C. Grave o personagem (💾 Gravar na origem, ou o salvar normal) como `assets/personagem/<nome>.ps1char.json` no projeto do PS2: sem um `.glb` nem um `.dff` na pasta, ele é o personagem do jogo. Cada peça vira um osso de peso 1 (como os personagens prontos do Studio) e cada clipe chega ao jogo quadro a quadro, com as chaves e a suavização. As cores das faces vão junto; a textura das peças não (o personagem do PS2 de peças sai com a cor). A conta fica em `Ps2Personagem.Fonte` e `DoStudio`; a prova em `tests/Ps2Engine.Tests/Ps2PersonagemStudioTests.cs` (o `.ps1char.json` do Soldado igual ao personagem pronto, e uma chave Suave chega ao PS2 com a curva 3t² − 2t³).

## Capítulo 8 — folha de chaves, suavização, ciclo espelhado e fantasma (04/11/2026)

A linha **Chaves** da linha do tempo. A conta fica em `src/Ps1Engine.Core/Scene/ClipEditing.cs` e no `KeyEase` de `Animation.cs`; a tela em `DopeSheetControl.cs` e `MainWindow.FolhaDeChaves.cs`. A linha do tempo inteira rola (no máximo 240 px de altura) para não esmagar o Viewport.

- **📊 Folha de chaves** (o Dope Sheet do Blender; desligada de começo): uma linha por peça e a linha **Resumo** no alto, um losango por chave. Clique escolhe (Shift soma; no Resumo, todas as chaves do quadro), arrastar move as escolhidas de quadro em quadro (uma chave que cai em cima de outra da mesma peça a substitui), clique no vazio leva ao quadro. Com o foco nela: **A** todas, **Alt+A** nenhuma, **X** ou **Delete** apaga, **Ctrl+C** copia e **Ctrl+V** cola a partir do quadro atual (no mesmo clipe ou em outro). Tudo com Ctrl+Z.
- **Suavização** de cada trecho (da chave escolhida até a próxima): Linear, Suave (3t² − 2t³), Entrada (t²), Saída (1 − (1 − t)²) e Constante (segura a pose). A cor do losango diz qual. No console não custa nada: o `.CHR` guarda a pose de cada quadro já calculada. No arquivo `.ps1char.json` vai o campo `eases` só quando alguma chave não é linear (os arquivos antigos abrem iguais).
- **🪞 Ciclo espelhado** (o andar pela metade): as chaves da primeira metade do clipe vão para a segunda com o lado trocado (a perna esquerda vira a direita; a peça do meio espelha nela mesma). O clipe fica em laço. Precisa de duração par.
- **👻 Fantasma** (onion skin): em arame, a pose da chave de antes (vermelho) e da de depois (verde).

**Provas:** `tests/Ps1Engine.Tests/ClipEditingTests.cs` (os valores de cada suavização no meio do trecho, o trecho do laço, mover com o limite e a substituição, apagar, copiar e colar com o fim do clipe, o ciclo espelhado com os sinais e o arquivo de ida e volta) e `tests/Ps1Engine.Tests/ViewportFolhaDeChavesUiTests.cs` (pela interface: a folha desligada de começo e o Viewport com espaço, clicar no Resumo, arrastar a chave do 10 para o 14 e Ctrl+Z, a suavização Constante segurando a pose, Ctrl+C, Ctrl+V e X na folha, o fantasma no Viewport e o ciclo espelhado).

## Capítulo 9 — editor de UV (04/11/2026)

A UV na mão, numa janela grande, no PS1 e no PS2. A conta fica em `src/Ps1Engine.Core/Scene/UvEditing.cs`; a tela em `src/Ps1Engine.Studio/UvEditorControl.cs` e `src/Ps1Engine.Studio/UvEditorWindow.cs`.

- **Onde abre:** no PS1, **✏ Editor de UV...** na seção UV do Inspetor de Modelos (as faces escolhidas no Modo Edição, ou todas). No PS2, **✏ Editar a UV...** na janela da prévia do objeto (🔍 Textura, UV e aprovar). O objeto precisa ter UV: antes, a **UV automática** (PS1) ou o **🎨 Abrir em UV e pintar** (PS2).
- **A tela:** à esquerda a textura do objeto com a UV (cinza), as **costuras** em vermelho (a aresta que, na face vizinha, está em outro lugar da UV, e a borda) e os pontos (amarelo = escolhidos); à direita o modelo em 3D com a textura como fica. Embaixo: faces, ilhas, costuras, quantos cantos estão fora do meio do texel e os bytes do PS1 do ponto escolhido (ou da caixa).
- **Escolher:** clique num ponto (leva junto os cantos do mesmo vértice no mesmo lugar; Shift soma ou tira), arraste no vazio para a caixa, duplo clique numa face (ou **L** com o mouse em cima) para a ilha, **A** tudo, **Alt+A** nada. A roda aproxima no mouse, o botão do meio arrasta a vista, **Home** volta.
- **Mudar:** arrastar um ponto escolhido move todos (com **Arrastar de texel em texel** ligado, anda um texel por vez); **↻ Girar** no ângulo da caixa (90° sai exato); **⤢ Escalar** pelo fator; **⇋/⇵ Espelhar** U ou V, em volta do centro dos escolhidos; **▦ Encaixar no pixel** põe cada canto no meio do texel (o byte que o PS1 grava fica exato e a textura não anda meio texel); **🧵 Costurar** junta os cantos do mesmo vértice que estão separados (vão para o meio deles; sem nada escolhido, a malha toda). **Ctrl+Z**/**Ctrl+Y** desfazem e refazem dentro da janela.
- **✔ Aplicar:** no PS1 troca a malha do objeto (um passo de Ctrl+Z na cena); no PS2 grava o modelo do objeto (`modelo.json`, com a UV e a cor de cada face; o `malha.obj` fica como a malha original) e a prévia recarrega. O editor só muda a UV: uma malha com outro número de triângulos não é gravada.

**Provas:** `tests/Ps1Engine.Tests/UvEditingTests.cs` (os pontos, as ilhas e as costuras de um quadrado inteiro e separado, mover, girar 90° sem resto e 45°, escalar, espelhar, o encaixe com o byte 16 numa textura de 64 e as bordas, e costurar na média), `tests/Ps1Engine.Tests/UvEditorUiTests.cs` (pela interface do PS1: o clique escolhe o ponto sem mover, o arraste de 10 texels anda 10/256, Ctrl+Z e Ctrl+Y, a ilha girada troca largura por altura, o encaixe, e o Aplicar com o Ctrl+Z da cena) e `tests/Ps2Engine.Tests/Ps2UvEditorTests.cs` (a prévia abre o editor, o Aplicar grava o `modelo.json`, o S,T do PS2 sai com a UV nova, e a malha de outro tamanho não é gravada).

## Capítulo 10 — pintura de textura na malha (04/11/2026)

O pincel direto no modelo 3D, no PS1 e no PS2. A conta fica em `src/Ps1Engine.Core/Textures/PinturaNaMalha.cs` (e o balde, o conta-gotas e o desfazer no `PixelArt`); a tela em `src/Ps1Engine.Studio/PinturaMalhaWindow.cs`, com o gancho `Pincel` do `Viewport3DControl`.

- **Onde abre:** no PS1, **🖌 Pintar na malha...** na seção UV do Inspetor (o objeto precisa ter UV e uma textura da biblioteca). No PS2, **🖌 Pintar na malha...** na janela da prévia do objeto (precisa de UV e textura: o 🎨 Abrir em UV e pintar).
- **Como pinta:** o raio do mouse acha a face mais perto e a UV naquele ponto (a face sem UV tapa as de trás); a UV vira o texel (o mesmo arredondamento do byte do PS1). **🖌 Pincel (B)**: um disco de N texels (0 = um texel) na cor escolhida; arrastando, o traço liga os pontos (se pular para longe na textura, de uma ilha para outra, não liga). **💧 Conta-gotas (I)**: pega a cor do ponto. **🪣 Balde (F)**: enche a área da mesma cor na textura. O botão do meio gira a vista e a roda aproxima; um clique fora do modelo também gira.
- **A paleta:** a da textura (16 ou 256 cores; a cor 0 é a transparente do PS1). A textura em 2D ao lado mostra o resultado. **Ctrl+Z**/**Ctrl+Y** desfazem e refazem cada traço inteiro.
- **💾 Gravar:** no PS1 grava a TIM da biblioteca (todos os objetos com essa textura mudam). No PS2 grava o PNG do objeto no tamanho da textura do GS: só os pixels pintados mudam de cor; os outros ficam com a cor de 32 bits de antes (sem cair para os 15 bits da paleta). Na primeira vez a textura de antes fica em `textura_antes_pintura.png`.

**Provas:** `tests/Ps1Engine.Tests/PinturaNaMalhaTests.cs` (a UV no ponto em cada triângulo e com o objeto deslocado, a face sem UV que tapa, o texel dentro da textura, o disco de raio 0, 1 e 2 e na borda, o traço reto e na diagonal, e o gravar que só muda o pixel pintado), `tests/Ps1Engine.Tests/PinturaMalhaUiTests.cs` (pela interface do PS1: o clique no peito pinta o texel debaixo do mouse, o arraste faz o traço e o Ctrl+Z desfaz o traço inteiro, o conta-gotas, o balde, o clique fora do modelo que não pinta e o Gravar na TIM) e `tests/Ps2Engine.Tests/Ps2UvEditorTests.cs` (no PS2: o PNG gravado muda só o texel pintado e guarda a textura de antes).

## Capítulo 11 — folhagem (04/11/2026)

O gerador de folhagem, no PS1 e no PS2: um volume cheio de tufos de cartões cruzados (planos com a textura da folha, a parte transparente recortando o desenho). A conta fica em `src/Ps1Engine.Core/Scene/Folhagem.cs`; a tela em `src/Ps1Engine.Studio/FolhagemWindow.cs`.

- **Onde abre:** no PS1, **➕ Adicionar → 🌿 Folhagem...** no Viewport. No PS2, **🌿 Folhagem...** na aba 🏠 Cena, embaixo dos objetos do projeto.
- **As opções:** o volume (**Caixa**, ou **Esfera**, a moita: os tufos dentro do círculo, mais baixos na borda), a largura e a profundidade, quantos tufos (até 200), a altura e a largura do cartão, os planos por tufo (2 = em X, 3 = em estrela), **Dois lados** (o PS1 não desenha a face de costas; dois lados dobra os triângulos), a variação do tamanho e a semente (🎲 troca a disposição; a mesma semente dá a mesma folhagem). A prévia 3D e a conta dos triângulos mudam na hora.
- **PS1:** **✔ Pôr na cena** põe a malha inteira como **cenário** no chão, embaixo do alvo da câmera, **atravessável** (o jogador passa pelo mato) e com a textura escolhida da biblioteca. Ela entra no TMD único da sala: não custa nada por quadro além dos triângulos. **Sprites virados** (padrão 3) põe também alguns tufos como sprites da sala aberta, no atlas escolhido da aba 🎭 Sprites: eles olham sempre para a câmera (os sprites do `rooms.json`, até 32 por sala; se não couberem, nada é posto e a janela diz quantos cabem). **Ctrl+Z** tira a malha.
- **PS2:** a engine não muda. **✔ Pôr na cena** grava **um tufo** como objeto do projeto (`assets/ia/folhagem/`, com a textura da folha copiada como `textura.png`; a segunda vira "Folhagem 2"...) e o põe na sala aberta uma vez por tufo, cada um com a posição, o giro em volta do eixo vertical e o tamanho dele, sem colidir. Cada tufo conta como um objeto da sala (até 64, contando os outros). Os cartões cruzados parecem cheios de qualquer lado. Grave a cena para ir ao jogo. A textura vem do `textura.png` de outro objeto do projeto ou de **Abrir imagem...**.
- **O que não faz:** no PS2, os tufos não giram para a câmera a cada quadro (isso pediria mudar o C da engine e passar de novo a rodada de FPS; ficou de fora por decisão do usuário em 04/11). No PS2 a parte transparente do PNG **não recorta**: a conversão da textura dos objetos põe o alfa de todas as cores como opaco (achado no item 7; DT-446). Por isso, no PS2, use uma folha num PNG sem fundo transparente, com a cor do fundo pensada para a cena.

**Provas:** `tests/Ps1Engine.Tests/FolhagemTests.cs` (a caixa cheia com os triângulos da conta, os pés no volume e as folhas do chão para cima, a UV inteira em pé, um lado e três planos, o limite de 200, a mesma semente, a esfera dentro do círculo e mais baixa na borda, o espaçamento, o tufo do PS2 e os tufos virados), `tests/Ps1Engine.Tests/FolhagemUiTests.cs` (pela interface do PS1: a malha como cenário atravessável com a textura, os 3 sprites virados na sala no pé dos tufos e gravados no `rooms.json`, o limite de 32 sprites e o desfazer) e `tests/Ps2Engine.Tests/Ps2FolhagemTests.cs` (no PS2: o tufo gravado com a textura, a malha com a UV que o PS2 lê, os 18 tufos no `cena.json` com a posição, o tamanho e o giro de cada um e sem colidir, o segundo nome e o limite de 64 objetos).

## Capítulo 12 — o material do console (04/11/2026)

O equivalente à aba Shading do Blender, mas só com o que o console faz. O PS1 não tem shader, e esta engine do PS2 desenha os objetos com uma textura de paleta: não há nós de material para montar. A janela junta o que já existia espalhado pelo painel do objeto e mostra quanto cada escolha custa. A conta fica em `src/Ps1Engine.Core/Scene/MaterialConsole.cs`.

- **PS1, o botão 🎨 Material... no painel Textura do Viewport** (`src/Ps1Engine.Studio/MaterialWindow.cs`): a textura da biblioteca e a repetição em metros, a mistura (opaco, meio a meio, soma, subtrai, um quarto), o decalque (só no cenário) e o reflexo de metal (só nas entidades), com a prévia do objeto sozinho na Prévia PS1. Cada mudança vai para os objetos selecionados, com desfazer.
- **O resumo do PS1:** os bytes de VRAM da textura com a paleta (4 bits: largura × altura / 2 + 32; 8 bits: largura × altura + 512), se a paleta tem a cor transparente (o recorte), a variante e a faixa, o aviso de que a mistura faz a GPU ler o fundo, e os triângulos desenhados (o reflexo desenha a malha duas vezes).
- **PS2, o botão 🎨 Material... na aba 🏠 Cena** (`src/Ps1Engine.Studio/Views/Ps2MaterialWindow.cs`), para o objeto escolhido na lista: a textura como o build a converte para o GS (pela mesma `Ps2Projeto.TexturaDoObjeto`: o lado, 4 ou 8 bits, as cores da paleta e os bytes de VRAM da `Ps2Textura.BytesVram`), os triângulos, a prévia do modelo e **🖼 Trocar a textura...**, que grava o PNG escolhido como a `textura.png` do objeto. O runtime em C não muda.
- **O que não faz:** no PS2 a parte transparente do PNG não recorta (DT-446): o painel avisa quantos pixels transparentes a textura tem. Os nós de shader do Blender não entram (nenhum dos dois consoles tem shader programável nesta engine).

## Capítulo 13 — a modelagem extra do Modo Edição (04/11/2026)

O que faltava do Modo Edição do Blender para modelar low-poly. As contas ficam em `src/Ps1Engine.Core/Scene/ModelagemExtra.cs`; as teclas e o desenho no `Viewport3DControl`, os botões no painel Editar malha (PS1) e na janela ✏ Editar a malha da prévia do objeto (PS2, `src/Ps1Engine.Studio/Views/Ps2EditarMalhaWindow.cs`), com as mesmas teclas.

- **Aresta (tecla 2):** o clique escolhe a aresta mais perto (até 8 pixels), guardada como os 2 vértices dela; Shift alterna. G/R/S movem as arestas escolhidas. As arestas escolhidas aparecem em laranja.
- **Inset (I):** as faces escolhidas encolhem para o centro da região (25% do caminho; no PS2 o campo ao lado muda) e ganham uma moldura em volta. Uma malha fechada inteira não tem borda e não faz inset.
- **Chanfro (Ctrl+B):** cada aresta escolhida entre duas faces que fazem quina vira uma face estreita na largura do campo ao lado (0,1 m por padrão). As faces da ponta são refeitas em leque para a malha continuar fechada. Duas arestas escolhidas no mesmo canto: o chanfro pede uma de cada vez (o canto de três arestas do Blender não está feito).
- **Corte em laço (Ctrl+R):** a partir de uma aresta escolhida, anda pelos quadrados (dois triângulos que dividem a diagonal, o lado mais comprido) e corta o anel inteiro no meio. Os vértices novos ficam escolhidos para mover com G. Para numa borda, num triângulo sem par ou quando o anel fecha.
- **Separar (P):** as faces escolhidas viram um objeto novo no mesmo lugar, com o mesmo papel, textura e material, num passo só de desfazer. No PS2, o Gravar põe cada parte separada como objeto novo do projeto, com uma cópia da textura.
- **Ocultar (H, Shift+H, Alt+H):** esconde as faces escolhidas (ou as outras) só no Modo Edição; não aparecem, não se escolhem e o "escolher tudo" as pula. Uma operação que muda o número de faces mostra tudo de novo.
- **O que não faz:** os triângulos refeitos (a moldura do inset, a face do chanfro, os quadrados do laço) perdem a UV própria e voltam à projeção automática; os que só mudam de lugar a mantêm. O chanfro de um segmento só (sem arredondar).

## Capítulo 14 — perfis de modelo 3D e o esqueleto nomeado (04/11/2026)

O orçamento de cada tipo de modelo por console e a tabela de nomes dos ossos. As contas ficam em `src/Ps1Engine.Core/Scene/PerfisModelo3D.cs` e `src/Ps1Engine.Core/Scene/EsqueletoNomeado.cs`; a janela em `src/Ps1Engine.Studio/PerfilModeloWindow.cs`, aberta pelo **📏 Perfil...** do painel Textura (PS1) e da prévia do objeto (PS2).

- **Os perfis:** herói, NPC, inimigo, objeto, acessório e cenário, em cada console. Só há número onde houve medida num jogo do projeto, e a janela mostra de onde ele saiu. PS1, no Hollow Creek: herói 640 triângulos (a Claire), NPC 420 (o Arthur: com 621 as salas ficaram lentas, com 800 estourou a RAM do build de teste), inimigo 468 (o Otis), acessório 70 (a câmera de ombro); as texturas de personagem e de cenário de perto em 128×128 de 8 bits. PS2, no Farol: herói 1.400 (DT-302, a rodada de percurso), NPC 300, inimigo ou ator 2.000 (medido na RAM do PCSX2). O resto fica como "não medido".
- **Conferir e reduzir:** a janela confere a malha e a textura do objeto contra o perfil escolhido. **✂ Reduzir para o perfil** leva a malha aos triângulos dele pelo QEM do Studio: no PS1 é um passo de Ctrl+Z na cena; no PS2 grava o modelo do objeto.
- **O esqueleto nomeado:** as 11 peças do PS1 (Quadril, Tronco, Cabeça, BraçoE/D, AntebraçoE/D, CoxaE/D, CanelaE/D) com o pai e os nomes do Blender (`hips`, `spine`, `head`, `upper_arm.L`, `forearm.L`, `thigh.L`, `shin.L`...) e do Mixamo. Qualquer osso (Mixamo, Blender, BVH, o do PS2) cai na peça certa pelo papel e pelo lado, com o mesmo reconhecedor do retarget do PS2 (`Retarget.Papel`, que passou a ler também o `LowArm` dos BVH). Mão, pé, ombro e pescoço vão junto da peça que os carrega; os dedos ficam de fora.

## Limitações conhecidas (capítulo 5)

- **Ser atingido** e **morrer** estão prontos, tocam no editor e passam no autoteste do PS1, mas o jogo ainda não tem vida, dano nem inimigos que os disparem (DT-75).
- Personagens colocados numa sala ficam fora do TMD da sala; o jogo usa os de `characters/` (hoje só o jogador). Pôr outros personagens (inimigos) nas salas precisa de comportamento (IA), que não existe ainda.
- A escala de uma peça vale para a malha dela, mas não para as peças filhas (não use escala diferente de 1 numa peça que tenha filhos).
- Sem mistura entre clipes (a troca é imediata, como em muitos jogos de PS1) e sem curvas de interpolação além da linear/esférica.

## Limitações conhecidas (capítulo 4)

- Sem seleção de arestas, corte em laço, faca, chanfro e "inset" (dá para fazer o mesmo com subdividir, extrudar, criar face e mesclar).
- Sem ocultar partes no Modo Edição (H) nem separar em outro objeto (P).
- O teste de "está visível" dos pontos é desligado acima de 4.000 triângulos (fica lento); aí todos os pontos aparecem.

## Limitações conhecidas (capítulo 3)

- O orçamento confere o **buffer** de primitivas, não o **tempo de CPU**. A sala de exemplo (462 triângulos, 298 na tela) usa 194 das 263 linhas do quadro; salas bem maiores podem passar de um quadro antes de encher o buffer (pendência DT-74).
- Paredes muito finas (caixas de 0,2 m) mostram pontinhos por ordem de profundidade na Prévia PS1 e no PS1 (é o mesmo princípio da Ordering Table). Paredes de um lado só (um plano) evitam isso. No modo de edição não acontece (z-buffer).
- O desenho do jogo é de triângulos lisos (cor por face); texturas na sala ficam para depois do capítulo 4.

## Limitações conhecidas (capítulo 1)

- Acima de 40.000 triângulos o viewport mostra só parte e avisa.

## Velocidade do desenho (item 6 do pedido do usuário)

**Antes:** cada triângulo era uma forma vetorial do Avalonia (preenchimento + contorno), recalculada a cada quadro numa linha só do processador. Para o algoritmo do pintor não errar a ordem, os polígonos eram divididos em pedaços de 1 m: a sala de exemplo virava **18.808** formas e levava **163 ms por quadro** (6 quadros por segundo) para girar a vista. Além disso, a cada movimento do mouse os 13 botões da barra recebiam cores novas e, ao mover um objeto, os painéis (lista, propriedades, orçamento da sala) eram recalculados a cada movimento.

**Agora** (`src/Ps1Engine.Studio/SoftRaster.cs`):
- **Rasterizador próprio:** os triângulos são preenchidos direto numa imagem, em faixas da tela **em paralelo (todos os núcleos do processador)**, e a imagem vai para a placa de vídeo do PC (Avalonia/Skia) como um bitmap.
- **Modo de edição:** z-buffer (o mais perto vence, sem dividir polígonos), recorte no plano próximo (um piso que passa por trás da câmera continua aparecendo), arame com profundidade e transparência, na resolução real da tela (inclusive em telas com escala).
- **Prévia PS1** (os gráficos do hardware do PS1):
  - imagem de **240 linhas** ampliada sem suavizar;
  - vértices em **pixels inteiros** (o "tremido");
  - **cor de 15 bits**;
  - **ordem do pintor sem z-buffer** (Ordering Table), com os mesmos erros de ordem do console;
  - polígonos divididos com a **mesma aresta de 4 m** com que o WorldBuilder exporta a sala (antes 1 m: mais trabalho que o jogo e uma imagem diferente da dele);
  - faces de costas e as que cruzam a câmera descartadas, como no PS1.
- **Botões da barra:** só trocam de cor quando o estado muda.
- **Painéis durante um arraste (G/R/S, gizmo):** atualizam uma vez por quadro, depois do desenho; fora do arraste, na hora.

**Medido** (`tests/Ps1Engine.Tests/ViewportSpeedTests.cs`, sala 1 com os inimigos, girando a câmera, nesta máquina sem GPU no teste):

| | Antes | Depois |
|---|---|---|
| Triângulos desenhados (modo sólido) | 18.808 | 518 |
| Janela inteira por quadro (modo sólido) | 163 ms | ~17–20 ms (quase tudo é o resto da janela desenhado sem GPU no teste) |
| **Só o viewport** por quadro (sólido / Prévia PS1) | — | **~2 ms / ~2 ms** |
| Aviso de mudança da cena | — | ~1,5 ms |

O teste falha se o viewport passar de 33 ms por quadro (30 quadros por segundo).

### Segunda rodada (relato do usuário: zoom lento, "panos brancos" ao girar)

| Problema | Causa | Correção | Prova |
|---|---|---|---|
| Zoom + mover lento | As linhas da grade e as caixas **tracejadas** (limites, portais, perigo) perto da câmera viravam linhas de milhares de pixels; o tracejado gerava milhares de traços fora da tela a cada quadro | Toda linha é cortada na borda da tela antes de desenhar (Liang–Barsky) | Quadro inteiro com zoom extremo: de até 96 ms para 14–39 ms (o resto é a janela sem GPU no teste); só o viewport ~2–6 ms |
| Manchas que mudam de lugar (no Studio de verdade) | O compositor do Avalonia desenha numa linha própria; o viewport escrevia sempre na mesma imagem enquanto ele ainda lia o quadro anterior | Cada quadro entrega a sua cópia dos pixels (`src/Ps1Engine.Studio/RasterDrawOperation.cs`, Skia), devolvida quando o compositor termina | — (o teste desenha de forma síncrona) |
| Fatias pintadas erradas perto da câmera | Vértices quase colados na câmera davam coordenadas de milhões de pixels e a conta em float perdia precisão | Recorte do polígono numa margem em volta da imagem (guard band) e preparação das arestas em precisão dupla, relativa ao canto | `ViewportRayCheckTests`: 57.973 pixels em 12 poses (de fora, de dentro, colado na parede, zoom extremo, girando) iguais a um raio exato, 0 errados |
| Panos na **Prévia PS1** | As faces de costas eram decididas pela direção central da câmera, não pela posição do olho (o NCLIP do PS1): perto das bordas da tela, as faces de **fora** das paredes passavam e eram pintadas por cima da face de dentro | Teste pelo olho (equivalente ao NCLIP) | Prévia pela câmera do jogo contra o raio exato: **37%** dos pixels errados antes, **0,01%** depois (1 pixel: a cauda do cão atravessa a parede de verdade) |
| Objeto pequeno sobre o piso coberto pelo piso (no jogo e na prévia) | A Ordering Table ordena pela profundidade **média**: um triângulo de piso de 4 m fica "na frente" do bloco de fogo e do baú em cima dele | Como nos jogos de PS1: faces do cenário voltadas para cima, até 30 cm de altura, vão para o fim da OT (o chão por trás de tudo; o mais alto depois). Em `room_render.c` (`RR_FLOOR_NY`, `RR_FLOOR_MAX_H`) e igual na prévia | Mesmo teste de raio; no emulador o fogo aparece inteiro no quadro 240; custo +3 linhas (114 de 263) |

A **Prévia PS1 começa ligada** (pedido do usuário: o viewport mostra como o PS1 desenha); o botão continua alternando.

### Regra de peso do PS1 (padrão)

`src/Ps1Engine.Core/World/Ps1Budget.cs`. O painel da sala lista as regras com ✔/⚠/✖ e o que fazer; o canto do viewport mostra o resumo:

| Regra | O que mede | Limite |
|---|---|---|
| **Processador (vista do jogo)** | Triângulos que a câmera do jogo vê (mesma projeção da GTE, NCLIP e tela 320×240) e os personagens, pelo custo **medido no jogo** (`PERFPARTS` no emulador) | 263 linhas = 60 quadros/s; verde só até 237 (folga de 10%) |
| Pior caso | A sala inteira na tela | Idem |
| Buffer de primitivas | Triângulos da sala + personagens | 6553 por quadro |
| Personagens | Triângulos de cada um e quantos inimigos | 1500 cada, 8 inimigos (amarelo acima de 4) |
| Memória principal | Fim do BSS no `build/output.map` | 2 MB (amarelo acima de 75%) |
| Texturas | Imagem + paleta das TIM do projeto | Área da VRAM fora das telas |
| Sons | VAG do banco | Área da Sound RAM do banco |

**Calibração:** na sala 1 a regra conta 474 triângulos (o jogo carregou 474), vê ~150 pela câmera (o jogo desenhou 167) e estima ~261 linhas. O jogo mediu **277** linhas, ou seja, está acima de 60 quadros/s nesta cena, e a regra mostra ⚠ (`Ps1BudgetTests`). É estimativa: a medida de verdade é o `PERF` do emulador. `tests/Ps1Engine.Tests/SoftRasterTests.cs` confere:
- o z-buffer em qualquer ordem e o pintor (a ordem vence);
- cobertura exata (um quadrado de 10×10 = 100 pixels, sem fresta na diagonal);
- arame escondido atrás de face e misturado com transparência;
- a cor de 15 bits.
- A grade é desenhada por baixo de tudo (um objeto abaixo do chão aparece por cima da grade).
- Texturas e UV ainda não são mostradas nem convertidas (o TMD gerado é liso, com cor por face).
- TMD de jogos comerciais com primitivas texturizadas/Gouraud: só as primitivas lisas aparecem (as outras são contadas e avisadas).

## Inspetor de Modelos

Painel à esquerda do Viewport (`MainWindow.Inspetor.cs`); muda só a vista (`Viewport3DControl.Channel`, `WireColor`, `SingleSided`).

| Opção | O que faz |
|---|---|
| Cores do WIREFRAME | Cor do aramado dos objetos não escolhidos (o escolhido/ativo mantém a cor de destaque) |
| Lado único | Descarta as faces de costas na edição, pelo lado do olho (como o NCLIP do PS1) |
| Final Render | A Prévia PS1 (`Ps1Preview`) |
| Cor Base | Cor da face ou textura, sem luz |
| Metalidade / Rugosidade / Especular F0 | Valor de `SceneObject.Material` (`PreviewMaterial`, 0..1) em cinza |
| Matcap | Argila com luz fixa na vista + brilho de borda, pelas normais suaves por vértice |
| Wireframe | Sólido ↔ Sólido + arame |
| Normais de vértice | Normal suave (soma das faces que tocam a mesma posição) como cor: X→R, cima→G, Z→B |

`PreviewMaterial` é salvo no `.ps1scene.json` (o padrão não é gravado) e tem desfazer (`SceneDocument.SetMaterial`). O PS1 não tem PBR: nem o TMD nem o C do jogo levam esses valores. Teste: `InspectorTests`.
