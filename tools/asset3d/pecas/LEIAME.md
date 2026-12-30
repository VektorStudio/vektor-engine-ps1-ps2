# tools/asset3d/pecas — o personagem do PS2 peça por peça (regra 14)

O caminho aprovado em 05/11/2026 com o fumante v3 (`projects_ps2/OFumante`): 1.503 triângulos, 17 ossos, uma textura de
256, sem erro nem bug visual no PCSX2. Vale para o personagem de qualquer jogo de PS2 do projeto. As medidas e as
configurações de cada IA: `docs/IA_LOCAL_MAPA.md`; o pipeline e as decisões: `docs/MAQUINA_E_IAS.md`.

**Antes de ligar o ComfyUI:** uma IA pesada por vez na placa (nada de outra sessão rodando TripoSR, TRELLIS etc.) e
~19 GB de RAM livre. Sempre com `--disable-pinned-memory` (o pin de 13 GB travou o PC em 04/11).

1. **A imagem de origem** (regras 7 e 13): o personagem em pose A, de frente, e uma ilustração de costas.
2. **As 4 vistas** pelo Qwen Image 2.1 (`tools/asset3d/qwen_imagem.py`), uma por pedido, **1 referência** cada:
   - ComfyUI: `--disable-pinned-memory --reserve-vram 4 --fast-disk` (sem `--fp32-vae`); religar antes de cada imagem.
   - frente: `<image1>` = a pose A; esquerda e direita: `<image1>` = a frente já gerada; costas: `<image1>` = a de costas.
   - O prompt (em inglês) pede: o mesmo personagem, a vista exata (o lado DO personagem: "esquerda" = ele olha para a
     esquerda da imagem), corpo inteiro com 90% da altura, pés visíveis, **fundo preto puro**, sem chão nem sombra,
     sombreado suave de 3D, luz de estúdio. Exemplo: o do fumante em `docs/IA_LOCAL_MAPA.md` (Qwen).
   - Conferir: o mesmo personagem nas 4, a mesma escala. Nas laterais o braço sai à frente/atrás: tudo bem (as
     laterais não pintam os braços).
   - **Licença:** o Qwen Image 2.1 é só para pesquisa. Num jogo vendido, as vistas por outra IA ou com a licença da Alibaba.
3. **A forma** pelo Pixal3D multivista: copiar as vistas para `ComfyUI/input/psx/` e
   `python tools/asset3d/trellis2.py psx/<frente>.png <prefixo> --vistas psx/<frente>.png psx/<esquerda>.png psx/<costas>.png psx/<direita>.png`
   (ComfyUI com `--fp32-vae --disable-pinned-memory --fast-disk`). Sai `output/3d/<prefixo>_cor_00001_.glb`.
4. **A malha baixa da cabeça:** `VOXEL=0.014 blender -b --factory-startup --python tools/asset3d/assar_blender.py -- <alta>.glb <baixa>.glb 2000`
   (o voxel padrão, 6 mm, quebra o cabelo em mechas finas em cacos).
5. **A UV e a textura da cabeça:** `blender -b --factory-startup --python uv_atlas.py -- <baixa.glb> <atlas.glb> <atlas.npz>`;
   as vistas de frente e de costas em **fundo branco** (trocar o preto conectado à borda por branco; o cabelo e os
   sapatos escuros ficam) e `python projetar.py <atlas.npz> <frente_branco> <costas_branco> <tex512.png> 512`; depois
   `assar_ao.py` e `acabamento.py <tex512> <ao> <final512> <tex256>`.
6. **O personagem:** `ALVO_CABECA=285 MANGA_T0=0.10 MANGA_R0=0.55 OMBRO_TOPO=0.0 blender -b --factory-startup --python montar_personagem.py -- <atlas.glb> <tex256.png> <saida.glb> <alta.glb>`.
   A malha alta é só a régua: o script mede o corpo e monta calça, sapatos, camiseta, paletó aberto, lapelas, mangas e
   pescoço como peças; da IA fica só a cabeça. Também: as mãos com dedos, as mechas, o cigarro, o osso `brasa`, os pesos
   (no máximo 2 ossos) e os clipes `andar`, `corrida`, `parar`, `pular` e `parado`. As opções (variáveis de ambiente):
   - `ALVO_CABECA` (300): os triângulos da cabeça; baixar se o total passar de **1.600** (o limite do jogador).
   - `MANGA_T0` (-0,10) e `MANGA_R0` (1): onde e com que largura a manga começa; 0,10 e 0,55 tiram as "asas" que
     subiam nos ombros com o braço descido.
   - `GOLA` (1,2): a boca da gola, vezes o pescoço; 1,7 virava uma ponta atrás do pescoço na corrida.
   - `OMBRO_TOPO` e `OMBRO_MAX`: os pesos e a largura do ombro do paletó (os testes de 05/11; os padrões não mudam nada).
7. **A cor das vistas nas peças:** `VISTAS="<frente_branco>;<esquerda_branco>;<costas_branco>;<direita_branco>" blender -b <saida>.blend --python assar_pecas.py -- <alta.glb> <final.glb> 512 2.0`.
   Pinta a malha alta pelas 4 vistas (cada ponto pela vista que o vê de frente, sem nada na frente; o contorno preto
   do desenho fica de fora), assa essa cor em todas as peças numa UV comum com a cabeça (a cabeça 2x mais densa) e
   preenche o que o raio não acha (o punho) pelo ponto pintado mais perto. As mãos ficam com a cor chapada da pele
   tirada das vistas. Sai `<final>.glb`, `.blend`, `_tex512.png` e `_tex256.png` (a do PS2).
8. **O movimento:** copiar o `.glb` e `ps1cli ps2 modelagem retarget <final.glb> biblioteca/mocap/cmu/clipes/<clipe>.bvh --nome <clipe>`
   para `andar`, `corrida`, `parar` e `pular` (`biblioteca/mocap/LEIAME.md`). O `parado` é o do script.
9. **A prova:** as prévias no Blender pelo `render_anim.py` (`LUZ=1`, `ZOOM`, `CAMZ`, `ALVO=<osso>`, `REPOUSO=1`), de
   perto em cada clipe (ombros, gola, punhos, pescoço); depois o `.glb` em `assets/personagem/` e
   `ps1cli ps2 run projects_ps2/<jogo> --emulador pcsx2 --seconds 180 --until "PS2ENGINE:FRAME 960"` com a trava do
   gate (`%TEMP%/ps2_gate_lock`) e o `DEMO = true` do `jogo.lua` só durante o teste (as fotos `build/f_*.ppm`; o "RUN
   FALHOU" do `--until` é o falso negativo conhecido: o log só marca até o quadro 300). Aprovado = 0 falhas nos testes,
   60 fps e nenhum defeito nas fotos.

**A cor das peças:** o conversor do PS2 lê a cor do material como sRGB (como a textura); o `srgb()` do script passa o
valor do desenho direto (no linear, o verde do terno virava quase preto no console).

`aplicar_engine.py <src>` reaplica as mudanças da engine do fumante (o filtro bilinear do jogador e as funções Lua da
fumaça) num `src` de PS2 (já aplicadas no `engines/ps2/modelo3d` em 04/11).
