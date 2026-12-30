# O mapa das IAs locais (regra 8 do CLAUDE.md)

Cada modelo de IA que o projeto usa ou testa: para que serve, onde está, como roda, a configuração que funciona, quanto
usa da memória da placa e da RAM, o tempo, a qualidade e a licença. **Atualize no mesmo commit** de qualquer mudança:
modelo novo, configuração nova ou medida nova. Um número sem medida fica como "não medido" e nunca é inventado.

## A máquina e as regras de memória

- **Placa e memória:** AMD Radeon RX 9060 XT (RDNA4, gfx1200) com **16 GB** de memória de vídeo. RAM de **32 GB**.
  Windows 11.
- **PyTorch:** 2.9.1 + ROCm 7.2.1, o oficial da AMD. Há duas instalações:
  - a do ComfyUI portátil, em `<COMFYUI_PORTABLE_DIR>`, com o Python dele em `python_embeded`;
  - a do Studio, em `tools/ia/rocm` (`docs/IAS_AMD.md`).
- **Uma IA pesada por vez na placa.** Entre um grafo e outro do ComfyUI, o condutor chama `POST /free` com
  `{"unload_models": true, "free_memory": true}`. Os scripts `tools/asset3d/trellis2.py` e `conduz_comfy.py` medem o
  pico de memória de vídeo de cada rodada (a memória livre no começo menos a menor durante a rodada).
- **ComfyUI no AMD:** liga com `--fp32-vae`. Sem isso, o VAE de forma do TRELLIS.2 em fp16 gera vértices NaN no AMD.
  Para achar a linha que falha de verdade num erro HIP, use `AMD_SERIALIZE_KERNEL=3`.
- **Atenção que economiza memória:** `TORCH_ROCM_AOTRITON_ENABLE_EXPERIMENTAL=1`. No Hunyuan3D pelo Studio, a memória
  caiu de 18,8 GB para 5 GB e o tempo de 51 min para 2 min (`docs/IAS_AMD.md`). **Falta conferir** se o ComfyUI
  portátil liga essa variável sozinho.
- **O bug do ROCm 7.2 nas placas RDNA4 (achado em 02/11):** a multiplicação de matrizes em fp32 com mais de ~524 mil
  linhas devolve números errados, sem erro (ROCm/TheRock #9270 e #9552; ComfyUI #17401).
  - **O que causa:** no TRELLIS.2, metade dos voxels da textura sai NaN, e a cor vira ruído. Acontece na resolução 1024 e
    num personagem largo já na 512 (o Arthur). Deve explicar também o `DecimateMesh` que estraga a malha.
  - **A saída de hoje:** o nó próprio `PSXDecodeTexturaTrellisCPU` decodifica só a textura na CPU, em fp32
    (`trellis2.py --tex-cpu`). Medido no Arthur: a etapa inteira levou 393 s e saiu limpa dos dois lados.
  - **O que não serve:** o `--cpu-vae` do ComfyUI quebra os nós do TRELLIS.2 (o PR #17403 conserta), e diminuir os
    pedaços da convolução esparsa não resolve.
  - **CONSERTADO NA PLACA em 02/11:** o nó próprio `comfyui_psx_projecao` divide as multiplicações grandes (`linear`,
    `bmm`, `einsum`, `matmul`, em pedaços de 262.144 linhas e 32.768 lotes). A divisão só vale dentro dos nós do
    TRELLIS.2 e dos nós de malha.
    - **Como liga:** sozinho. Na partida, o nó testa a placa (hoje ela erra o teste com erro 55,8) e liga a divisão.
      `PSX_GEMM_PEDACO=0` desliga.
    - **A armadilha que impedia de funcionar:** o ComfyUI carrega os nós de `comfy_extras` com o nome do arquivo
      (`nodes_trellis2`). Um `from comfy_extras import ...` cria uma 2ª cópia do módulo, que ele nunca executa. As classes
      têm de vir de `nodes.NODE_CLASS_MAPPINGS`.
    - **Medido:**
      - Arthur em 512: 42 s e 11,6 GB, os dois lados iguais. A divisão entrou 1 vez na forma e 1 na textura.
      - Claire em 1024: 96 s, os dois lados iguais. A divisão entrou 10 vezes na forma e 9 na textura.
      - Contra a origem, o Arthur da placa ficou melhor que o da CPU (silhueta 0,945 contra 0,921; erro de cor 26,5
        contra 27,2).
      - Arthur em 1024: 161 s, os lados iguais, a forma e o rosto limpos, mas a cor varia muito com a semente. Na 43, o
        colete saiu marrom-escuro e a calça preta; na 44, a cor ficou mais perto, mas borrada (erro de cor no rosto
        41,4). Para ele, a 512 ficou melhor; para a Claire, a 1024.
    - **Por isso:** a CPU (`--tex-cpu`) e a imagem com folga em volta não são mais necessárias. A folga não resolvia:
      com 135 e com 160 um lado ainda saía em ruído.
- **Malha no ComfyUI:** as operações de malha (`DecimateMesh` no modo qem, `RemeshMesh`) não têm versão ROCm e caem na
  CPU ou dão erro HIP. Para reduzir com qualidade, use o Blender (`tools/asset3d/reduzir_blender.py`).

## As IAs

### Asset 3D

**Hunyuan3D 2.1, só a forma (ComfyUI nativo)**
- **Para que:** a forma a partir de uma imagem.
- **Onde:** `models/checkpoints/hunyuan_3d_v2.1.safetensors`.
- **Configuração:** semente 12345, 30 passos, cfg 5, octree 256, surface net 0,6 (`conduz_comfy.py forma`).
- **Medido:** pico de 8 GB; 90 a 104 s.
- **Qualidade e limites:** boa silhueta. A malha crua vem com cerca de 10 mil arestas não-manifold, e a mesma semente
  dá formas diferentes no ROCm (salve o .glb aprovado).
- **Licença:** Tencent Hunyuan 2.1. Uso comercial até 1 milhão de usuários por mês. **Não vale na UE, no Reino Unido
  nem na Coreia do Sul.**
- **Estado:** **saiu em 02/11** (o usuário trocou pelo TRELLIS.2: a textura dele não roda na AMD).

**TRELLIS.2 INT8 (ComfyUI nativo)**
- **Para que:** forma e textura (PBR) a partir de uma imagem.
- **Onde:** `models/diffusion_models/trellis_2_int8_convrot.safetensors` (5,25 GB), `clip_vision/dino_v3_vit_l`,
  `vae/trellis_2_shape_vae_bf16` e `vae/trellis_2_texture_vae_bf16`.
- **Configuração:** forma em 512, sem a etapa que sobe para 1536; `DecimateMesh` midpoint, `UnwrapMesh` e
  `BakeTextureFromVoxel` (512) (`tools/asset3d/trellis2.py`).
  - **A imagem tem de vir com o fundo PRETO e recortada no objeto** (o `ImageCropToMask` do modelo oficial). Com o fundo
    branco, ele faz uma placa chata.
- **No Mesh Depth (PS2, 04/11/2026):** os 4 lutadores (`md_<nome>`); a malha vai para 30 mil faces no Blender
  (`projects_ps2/MeshDepth/tools/glb_para_malha_ia.py`) e o rig a reduz a ~2.000 triângulos. A cor dos vértices às
  vezes sai quase toda preta (a Mirela: 93% abaixo de 20): `tools/pintar_pela_frente.py` repinta pela imagem de frente.
  A plataforma de cenário por ele ficou feia depois de reduzida (727 triângulos) e foi trocada por sprite.
- **Medido:**
  - forma + cor (a rodada só, `trellis2.py`): pico de **10,9 a 11,3 GB**; **46 a 90 s**;
  - redução + UV + assado no Blender (`assar_blender.py`, CPU): **~6 s** para 800 triângulos e textura de 512;
  - com o fundo branco saiu uma placa chata; com o fundo preto e o recorte, o personagem inteiro.
- **Qualidade e limites:**
  - **adotado em 02/11:** a Claire saiu inteira (sobretudo, cinto, botões, jeans, botas, cabelo, rosto), perto da versão
    Hunyuan + NanoBanana, sem pintura à parte;
  - o rosto sai menos nítido (os olhos parecem fechados), e o cabelo preto saiu castanho-avermelhado;
  - pontinhos de pele no cabelo, nas emendas da UV (aumentar a margem do assado);
  - a redução do próprio ComfyUI (`DecimateMesh` midpoint) estraga a malha: a redução fica no Blender;
  - no ROCm, uma 2ª rodada não repete a forma: a forma e a cor saem de uma rodada só (`PaintMesh`) e o resto é no
    Blender.
- **No jogo (02/11, aprovados pelo usuário):**
  - a Claire com a forma em 1024 (96 s): 460 triângulos no assado, 620 depois do rig (o corte nas juntas soma ~35%);
  - o Arthur com a forma em 512 (42 s): 320 triângulos no assado, 436 depois do rig;
  - o limite é o orçamento do PS1 (o plano do Ato 1, 5.3):
    - com 800 no assado (1.026 e 1.014 depois do rig), o build de teste estourou a RAM;
    - com 1.026 e 621, quadros lentos em 9 salas e a pilha sem folga;
  - as texturas de 128×128 em 8 bits (`tex_kcla`, `tex_kart`), com 16,5 KB cada;
  - o rig ficou bem melhor que o dos personagens do Hunyuan. A nota (quanto menor, melhor) foi de 145 contra 371,7 na
    Claire, e de 56 contra 348,3 no Arthur. A malha do TRELLIS sai fechada e lisa, e o corte nas juntas fica limpo;
  - a roupa comprida esconde o vão das pernas: a Claire precisa de `rig_iterar.py --virilha 0.46`.
- **Licença:** **MIT**.

**Pixal3D INT8 (ComfyUI nativo, a mesma base do TRELLIS.2), testado em 02/11**
- **Para que:** forma e textura a partir de uma imagem, mais presa à foto: a câmera é estimada pelo MoGe (o campo de
  visão da imagem) e entra no condicionamento.
- **Onde:**
  - `models/diffusion_models/pixal3d_int8_convrot.safetensors` (5,6 GB);
  - `clip_vision/dino_v3_L_naf_fp32` (1,2 GB) e `geometry_estimation/moge_2_vitl_normal_fp16` (632 MB);
  - os VAE do TRELLIS.2.
- **Configuração:** `tools/asset3d/trellis2.py --pixal`, o mesmo grafo do TRELLIS.2 (forma em 512, uma rodada,
  `PaintMesh`), com o `Pixal3DConditioning` no lugar do condicionamento. Imagem de fundo preto e recortada.
- **Medido (Claire, `claire_apose_preto.png`, placa):**
  - pico de **12,1 GB**; **53 s**;
  - o assado é o mesmo (`assar_blender.py`, 800 triângulos, `{"cabeca":5,"gaiola":0.01,"raio":0.02}`).
- **Qualidade contra o TRELLIS.2, na mesma imagem e no mesmo assado:**
  - a medida é o `comparar_modelos.py`, contra a origem, com a textura em 128 e paleta;
  - as notas:

    | Modelo | Silhueta | SSIM corpo | SSIM rosto | Erro de cor corpo | Erro de cor rosto |
    |---|---|---|---|---|---|
    | Pixal3D | 0,908 | 0,884 | 0,892 | **23,8** | 39,4 |
    | TRELLIS.2 | 0,912 | 0,882 | **0,906** | 29,3 | **34,1** |

  - **o que ele acerta:** as cores, com o cabelo preto (no TRELLIS saiu castanho-avermelhado) e o jeans azul (no TRELLIS,
    verde-azulado);
  - **o que ele erra:** listras escuras no sobretudo (nas costas, sobretudo) e uma linha clara de emenda na lateral do
    jeans;
  - **o rosto:** está um pouco pior;
  - **a forma:** é praticamente a mesma.
- **Licença:** **não conferida** (conferir antes de usar num asset do jogo).
- **Estado:** testado e não adotado. Fica como 2ª opção quando a cor do TRELLIS.2 sair errada.

**Pixal3D multivista INT8 (ComfyUI nativo), testado e adotado para personagem em 05/11**
- **Para que:** a forma do personagem a partir de 4 vistas (frente, esquerda, costas, direita: o lado DO personagem, a
  90°). O nó `Pixal3DMultiViewConditioning` (`comfy_extras/nodes_trellis2.py`, fov 20); o modelo oficial
  `3d_pixal3d_multi_views`: cada vista recortada pelo BiRefNet (`RemoveBackground`) e enquadrada a 1/1,1 em fundo preto
  (`ImageCropToMask`).
- **Onde:** `models/diffusion_models/pixal3d_multiview_int8_convrot.safetensors` (5,6 GB) e
  `models/background_removal/birefnet.safetensors` (424 MB, baixado em 05/11 de Comfy-Org/BiRefNet, hash conferido).
- **Configuração:** `tools/asset3d/trellis2.py <frente> <prefixo> --vistas <frente> <esquerda> <costas> <direita>` (as
  imagens em `ComfyUI/input/`), o ComfyUI com `--fp32-vae --disable-pinned-memory --fast-disk`.
- **Medido (05/11, o fumante):** 91 s, pico de 12,0 GB na placa; o Pixal3D comum na vista de frente: 56 s, 12,1 GB.
- **Qualidade:** melhor que o Pixal3D comum na mesma imagem: o volume do corpo certo de lado e de costas, a superfície
  lisa, sem pedaços soltos (o comum: pontos soltos e faixas facetadas). A cor de vértice sai desbotada (o terno oliva
  vira bege) e as faces vêm viradas para lados diferentes: a cor do personagem vem das vistas
  (`tools/asset3d/pecas/assar_pecas.py`), não do Pixal3D. O cabelo em mechas finas quebra na redução com voxel de 6 mm:
  `VOXEL=0.014` no `assar_blender.py`.
- **Licença:** não conferida (a mesma pendência do Pixal3D).

**Projeção própria `comfyui_psx_projecao`**
- **Para que:** as vistas pintadas pelo NanoBanana viram a textura na UV.
- **Onde:** `tools/asset3d/comfyui_psx_projecao`.
- **Configuração:** nitidez 4, tolerância de profundidade 0,01, peso extra da cabeça 20.
- **Medido:** CPU, cerca de 5 s.
- **Qualidade e limites:** prova de ida e volta com erro de 0,01%. Depende da pintura bater com o contorno.
- **Licença:** própria.

**Hunyuan3D 2 mini (Studio)**
- **Removido em 24/11/2026** (o item IA1 da fila, com o sim do usuário): os arquivos saíram de `tools/ia`; o texto abaixo fica como histórico.
- **Para que:** a forma pela Produção IA.
- **Onde:** `tools/ia/modelos/hunyuan3d-2mini` (4 GB).
- **Configuração:** `docs/IAS_AMD.md`.
- **Medido:** 5 GB e 90 a 129 s, com o AOTRITON ligado.
- **Licença:** a mesma da Tencent.

**TripoSR e SF3D (Studio)**
- **Removido em 24/11/2026** (o item IA1 da fila, com o sim do usuário): os arquivos saíram de `tools/ia`; o texto abaixo fica como histórico.
- **Para que:** forma rápida.
- **Onde:** `tools/ia/modelos/triposr` e `tools/ia/sf3d`.
- **Configuração:** `docs/PRODUCAO_IA.md`.
- **Medido:** não medido aqui.
- **Licença:** MIT (TripoSR). SF3D: Stability Community, grátis até US$ 1 milhão de receita por ano.

### Rig e movimento

**rig_ps1.py + rig_iterar.py**
- **Para que:** o rig rígido de 11 peças.
- **Onde:** `tools/asset3d`.
- **Configuração:** cortes nos planos das juntas, braço abaixado por deformação suave, 2 a 4 rodadas.
- **Medido:** CPU com Blender, 10 a 20 s por rodada.
- **Licença:** própria.

**MediaPipe Pose (PoseLandmarker full) — a captura pela webcam (04/11)**
- **Para que:** a webcam ou um vídeo → os 33 pontos do corpo em metros → o .bvh (`tools/captura_webcam/webcam_bvh.py`).
- **Onde:** o pacote `mediapipe` 1.2.2 em `tools/captura_webcam/.venv`; o modelo `tools/ps2_captura_android/app/src/main/assets/pose_landmarker_full.task`.
- **Configuração:** modo VIDEO, um quadro do .bvh a cada 1/30 s do vídeo, suavização 0,5. Ao vivo (05/11): a webcam
  pedida até 1920x1080 em MJPG (a desta máquina, "USB Camera", dá 1920x1080 a 30 quadros por segundo, medido), o
  temporizador e a prévia com os pontos do corpo.
- **Os olhos para a escala do rosto e busto (05/11):** os pontos 2 e 5 da mesma pose, em cada foto do recorte
  (`--olhos-json`), triangulados pela fotogrametria. Medido no teste (câmeras de mentira, 2 px de ruído, os olhos
  chutados nas fotos de costas): 6,30 cm na meia volta (52 vistas) e na volta inteira (41 vistas). Numa foto de perto só
  de cabeça e ombros, a pose ainda acha a pessoa e os dois olhos com visibilidade 1,0. Com uma pessoa de verdade: não medido.
- **Medido (04/11):** 8 s de vídeo 1080p em 8,4 s na CPU (Ryzen 7 5700X, o XNNPACK), pico de 373 MB de RAM; a placa não é usada.
- **Qualidade:** uma câmera só: a profundidade é a estimativa do MediaPipe; os pulsos e os tornozelos tremem (a suavização ajuda).
- **Licença:** Apache-2.0 (o pacote e o modelo).

**MediaPipe Pose com a máscara — o recorte da pessoa e a caixa do rosto do Modelo 3D exato (05/11)**
- **Para que:** a máscara da pessoa em cada foto da fotogrametria (o COLMAP não casa o fundo) e a caixa do rosto para
  apagar os riscos de caneta (`tools/captura_pc/recorte_pessoa.py`, chamado pela `fotogrametria.py`).
- **Onde:** o mesmo `pose_landmarker_full.task` do app, no `tools/captura_webcam/.venv` (o `mediapipe` e o OpenCV).
- **Configuração:** modo IMAGE, 1 pessoa, a máscara de segmentação ligada; a chance acima de 0,5, o maior pedaço e a
  borda alargada em 1,5% da altura da foto; fora de 2% a 92% da foto, a foto vai sem máscara.
- **Medido (05/11):** a Claire em A-pose (1024 x 1024): a figura inteira coberta (100%), IoU 0,74 com a borda alargada,
  ~2 s com o carregamento do modelo; também acerta o corpo sintético dos testes. CPU, a placa não é usada.
- **Licença:** Apache-2.0.

**SAM 3D Body INT8 (ComfyUI nativo)**
- **Para que:** vídeo → corpo 3D → BVH.
- **Onde:** `models/detection/sam_3d_body_dinov3_int8_convrot.safetensors` (2 GB).
- **Configuração:** a definir no teste.
- **Medido:** não medido.
- **Licença:** SAM License (comercial sim; proíbe uso militar). O corpo MHR é Apache-2.0.

**Kimodo SOMA RP v1.2**
- **Removido em 24/11/2026** (o item IA1 da fila, com o sim do usuário): os arquivos saíram de `tools/ia`; o texto abaixo fica como histórico.
- **Para que:** texto → movimento, com poses-chave.
- **Onde:** `tools/ia/modelos/kimodo-soma-rp-v1.2` (1,1 GB).
- **Configuração:** o leitor de texto Llama-3-8B-Instruct roda na CPU.
- **Medido:** não medido (menos de 3 GB na placa, pela documentação).
- **Licença:** NVIDIA Open Model (comercial sim).
- **Falta:** o Llama-3-8B-Instruct precisa de acesso pedido pela conta do usuário no Hugging Face.

### Imagem

**ChatGPT (gerador de imagem do chatgpt.com), regra 15, desde 05/11/2026**
- **Para que:** por enquanto, a única fonte das imagens dos modelos 3D: a origem em pose A e as vistas de textura.
- **Onde:** na nuvem, na conta do usuário, aberta no navegador embutido do Claude Code.
- **Como o agente usa:**
  - o pedido em inglês, numa conversa só, para o ChatGPT manter o personagem entre as vistas;
  - a imagem vem pelo link de download da página (`a.download`): o navegador grava em `Downloads`, às vezes ainda
    como `.tmp` com o tamanho final, e o agente move para o catálogo;
  - o envio direto da página para um servidor local foi bloqueado.
- **Medido (05/11, o fumante):**
  - cerca de 1 min por imagem, em 1024×1536 PNG;
  - a 1ª pose A saiu com as pernas juntas e foi corrigida no 2º pedido;
  - as vistas de costas e de lado mantiveram o personagem e a escala;
  - o lado direito saiu como o espelho do esquerdo.
- **Licença:** os termos da OpenAI (o usuário é dono do que gera).

**NanoBanana (Gemini Image, pelos agy no Docker)**
- **Para que:** as imagens de origem, as pinturas das vistas e os conceitos (regras 6 e 7).
- **Onde:** na nuvem, contas conta1 a conta7.
- **Configuração:** o bloco de estilo de `docs/jogos/HOLLOW_LINGUAGEM_VISUAL.md`, até 3 referências.
- **Medido:** 60 a 90 s por imagem.
- **Licença:** os termos do Google.
- **No Mesh Depth (PS2, 04/11/2026):** as camadas do Bosque das Copas (céu, borda do chão, plataforma, tronco,
  folhagem; peças com fundo magenta, recortadas por `tools/montar_bosque.py`) e as origens dos 4 lutadores (A-pose,
  fundo branco). Lição: o filtro do Google recusou uma lutadora descrita com a idade de menor; pedir "young adult".
  Catálogo: `biblioteca_conceitos/meshdepth/CATALOGO.md`.

**Qwen Image 2.1 INT8 (ComfyUI nativo, desde a 0.37), baixado em 04/11**
- **Para que:** texto -> imagem e edição com até 16 referências (as vistas do personagem para o Pixal3D multivista).
- **Onde:** `diffusion_models/qwen_image_2.1_int8_convrot.safetensors` (7,3 GB), `text_encoders/qwen3vl_8b_int8_convrot`
  (9,4 GB) e `qwen3vl_8b_w4a8` (6,3 GB, o usado), `vae/qwen_image_2.1_vae_bf16` (0,7 GB), `loras/qwen_image_2.1_turbo_lora_avg_rank_178_bf16` (0,9 GB, 8
  passos). Hashes conferidos com o Hugging Face (Comfy-Org/Qwen-Image-2.1). O melhorador de prompt (Qwen3.5 9B) não foi
  baixado: o agente escreve o prompt.
- **Configuração:** `tools/asset3d/qwen_imagem.py` (25 passos, cfg 1, euler/simple; `--turbo` = 8 passos).
- **Medido (04/11, edição 1024 com 2 referências):** a amostragem levou 1 min 51 s (3,3 s por passo), com 6,9 GB do
  modelo na placa. **No VAE, o PC inteiro travou** (reinício forçado; Kernel-Power 41): a RAM estava com ~12 GB livres
  antes (navegador, WSL/Docker e outros apps ocupavam ~19 GB) e os 17 GB de pesos passam pela RAM; o Windows paginou no
  C: (quase cheio) e congelou (eventos 0x800705AD "cotas insuficientes" e leituras do disco paradas por 36 s).
  **A causa no log:** `Enabled pinned memory 13061.0`: o ComfyUI "pina" até 13 GB de RAM (memória que o Windows não
  pagina) para guardar o que tira da placa; com 12 GB livres, travou tudo.
  **Regras:** o ComfyUI liga com `--disable-pinned-memory` para o Qwen; o codificador é o `qwen3vl_8b_w4a8` (6,3 GB,
  em vez de 9,4 GB); o `qwen_imagem.py` recusa rodar com menos de 18 GB de RAM livre (`--ram-minima`).
  **05/11, três tentativas sem pinned (todas paradas por um vigia que mata o ComfyUI abaixo de 4 GB de RAM livre):**
  o processo do ComfyUI chega a ~14 GB de RAM privada mesmo com os modelos na placa (o log diz "Checkpoint files will
  always be loaded safely": lê o arquivo inteiro para a RAM). (1) 2 referências de 1024: 45 s por passo e a RAM caindo:
  a placa transbordou para a RAM do sistema (memória compartilhada do driver). (2) 1 referência: 4 s por passo, mas a
  RAM caiu ~0,4 GB por passo (o codificador ficava com 4,2 GB na placa). (3) `--reserve-vram 4`: o codificador saiu
  da placa, mas a RAM chegou a 4 GB na carga do modelo principal. (A conclusão da hora, "~26 GB livres", estava
  errada: a RAM sumia porque **outra sessão rodava o TripoSR na placa ao mesmo tempo**, 4 a 6 GB; uma IA pesada por vez.)
  **A configuração que funciona (05/11, as 4 vistas do fumante, sem erro):** o ComfyUI com `--disable-pinned-memory
  --reserve-vram 4 --fast-disk` e **sem** `--fp32-vae` (no Qwen ele dobra o VAE; o TRELLIS/Pixal3D precisam dele);
  **1 referência** por pedido (com 2 de 1024 a placa transborda para a RAM: 45 s por passo); o ComfyUI **religado antes
  de cada imagem** (depois de uma, ele guarda os modelos na RAM e o `/free` não devolve). Assim: **~200 s por imagem**
  (2,5 a 4 s por passo, 25 passos), pico de **10,5 a 12,2 GB** na placa, a RAM livre desce a ~2 GB por instantes no VAE
  (sem pinned, pagina e não trava). Começar com ~19 GB livres. O vigia de RAM do agente (mata o ComfyUI abaixo de
  0,7 GB, ignora a leitura 0,0 da partida) ficou no scratchpad; o `qwen_imagem.py` desiste se o ComfyUI cair.
- **Qualidade (05/11):** a vista de frente pela pose A (o fumante) saiu fiel ao desenho, fundo preto, sombreado de 3D. As
  laterais pela frente: o personagem certo, mas os braços saem um para a frente e outro para trás (a pose A de perfil
  não sai); as costas pela ilustração de costas. Prompt em inglês, `<image1>` = a imagem editada.
- **Licença:** **Qwen Research: só pesquisa e avaliação, uso comercial proibido** sem a licença da Alibaba. Não usar
  nos assets de um jogo vendido.

**FLUX.1-schnell Q4 e FLUX.1-Fill Q4 (Studio, sd.cpp)**
- **Para que:** texturas e imagens locais.
- **Onde:** `tools/ia/modelos`.
- **Configuração:** `docs/PRODUCAO_IA.md`.
- **Medido:** não medido aqui.
- **Licença:** schnell Apache-2.0. **Fill-dev: não comercial.**

**SDXL (Juggernaut, RealVis) e SD 1.5**
- **Removido em 24/11/2026** (o item IA1 da fila, com o sim do usuário): os arquivos saíram de `tools/ia`; o texto abaixo fica como histórico.
- **Para que:** imagens locais.
- **Onde:** `tools/ia/modelos`.
- **Configuração:** `docs/PRODUCAO_IA.md`.
- **Medido:** não medido.
- **Licença:** CreativeML OpenRAIL++-M.

**SAM2, Grounding-DINO, Depth-Anything v2, LaMa**
- **Para que:** recorte, detecção, profundidade e preenchimento.
- **Onde:** `tools/ia/modelos`.
- **Configuração:** `docs/PRODUCAO_IA.md`.
- **Medido:** não medido.
- **Licença:** Apache e MIT.
- **Depth-Anything V2 Small no fundo pré-renderizado do PS2 (HE17, 22/11/2026):** o mesmo `depth_anything_v2_small.onnx`,
  pelo `tools/ia_workers/fundo_profundidade.py` (entrada 518 x 518, a saída crua em float32 de 640 x 448, no processador),
  calibrado pelo chão no `Ps2FundoCena.Calibrar` (`docs/ps2/FUNDO_PRE_RENDERIZADO.md`). Medido na sala pintada do teste
  `FundoCenaIaDeVerdadeNaSalaPintada`: o teste inteiro (o Python abrindo, a rede e a calibração) levou cerca de 1 s; o erro médio da calibração 0,023 m (0,4%) em 24.078 amostras
  do chão. A memória não foi medida.

### Áudio e voz

**Stable Audio Open 1.0**
- **Para que:** os efeitos sonoros.
- **Onde:** `tools/ia/modelos/stable-audio-open-1.0` (9,6 GB).
- **Configuração:** `ferramentas/gerar_sons.py` (as 3 correções de 25/10).
- **Medido:** não medido aqui.
- **Licença:** Stability Community.

**ACE-Step**
- **Para que:** a música.
- **Onde:** `tools/ia/acestep`.
- **Configuração:** `ferramentas/gerar_musicas.py`.
- **Medido:** não medido aqui.
- **Licença:** Apache-2.0.

**Kokoro**
- **Para que:** a voz.
- **Onde:** `tools/ia/modelos/kokoro`.
- **Configuração:** `docs/PRODUCAO_IA.md`.
- **Medido:** CPU.
- **Licença:** Apache-2.0.

**WORLD (pyworld) e Praat (parselmouth): o perfil de voz (VZ1, 28/11/2026)**
- **Para que:** o tom e o formante separados por personagem, aplicados em lote; a medida do F0 e do F1/F2.
- **Onde:** `tools/ia/py` (pyworld 0.3.5, praat-parselmouth 0.4.7); `tools/ia_workers/voz_perfil.py`.
- **Configuração:** o perfil por personagem no `lote.json` (`f0_hz` ou `tom_semitons`, `formante`, `cadeia`); `harvest` e `cheaptrick` a 5 ms.
- **Medido:** CPU; a fala de 3,9 s da pf_dora em 1,6 s (o lote inteiro, com as duas medidas); a memória não foi medida. Na vogal sintética de 120 Hz: +5 semitons deram 160,2 Hz (esperado 160,2) com o F1 em 741 (era 733); o formante 1,15 deu F1 845 e F2 1409 (esperado 843 e 1402) com o F0 em 120,0. Na pf_dora: o alvo 150 Hz deu 147,9 Hz e o formante 0,9 deu F1 364 e F2 1400 (esperado 362 e 1422).
- **Licença:** pyworld MIT (o WORLD, BSD modificada); parselmouth GPLv3 (só no PC).

**Pedalboard: as cadeias de voz por tipo (VZ2, 28/11/2026)**
- **Para que:** os efeitos do tipo de voz (rádio, alienígena, monstro, robô, zumbi, criança, idoso) e o corte da faixa antes da taxa do PS2.
- **Onde:** `tools/ia/py` (pedalboard 0.9.26); `tools/ia_workers/voz_perfil.py` (`CADEIAS`).
- **Configuração:** a faixa, o tom e o formante padrão no `CADEIAS`; os efeitos no `_efeitos`; o corte pelo `LadderFilter` HPF24/LPF24 duas vezes; a troca de taxa pelo `resample_poly` do scipy.
- **Medido:** CPU; as 7 cadeias na fala de 3,9 s da pf_dora em 7,4 s (o lote inteiro, com o WORLD e as medidas); a memória não foi medida. No ruído branco, de 99,5% (o rádio) a 99,9% da energia dentro da faixa e menos de 0,03% fora dela.
- **Licença:** GPLv3 (só no PC; o som do jogo não leva código dele).

**Resemblyzer: a semelhança entre as vozes (VZ4, 28/11/2026)**
- **Para que:** a tabela de semelhança entre os personagens e o gate que reprova duas vozes parecidas demais.
- **Onde:** `tools/ia/py` (Resemblyzer 0.1.4 com o modelo de 17 MB dentro do pacote, webrtcvad-wheels 2.0.14, librosa 0.11.0); `tools/ia_workers/voz_semelhanca.py --pasta <vozes>` (uma subpasta por personagem).
- **Configuração:** a impressão do personagem é a média normalizada das falas; o limite 0,86 (`--limite`).
- **Medido:** CPU; no Kokoro, a mesma voz em falas diferentes deu de 0,88 a 0,92 e vozes diferentes de 0,59 a 0,85 (pf_dora × pm_alex até 0,85; pf_dora × pm_santa 0,59 a 0,64); o teste `test_voz_semelhanca` (6 falas geradas e as duas tabelas) em 25 s; a memória não foi medida.
- **Licença:** Resemblyzer Apache 2.0; webrtcvad MIT; librosa ISC.

**OpenVoice v2 no ONNX Runtime: a troca de voz sem treino (VZ5, 28/11/2026)**
- **Para que:** levar uma fala (Kokoro ou gravação) para o timbre de outra voz sem treinar nada.
- **Onde:** o checkpoint do conversor em `tools/ia/modelos/openvoice_v2/converter` (131 MB, SHA-256 `9652c27e…37ab9e`, do `myshell-ai/OpenVoiceV2` no Hugging Face) e os dois ONNX exportados dele pelo `voz_troca.py exportar` (`impressao.onnx` 3,3 MB e `conversor.onnx` 163 MB); o código do OpenVoice (o pacote `MyShell-OpenVoice`, sem as dependências) e o `onnx` 1.23.2 no `tools/ia/py`, só para exportar; `tools/ia_workers/voz_troca.py trocar`.
- **Configuração:** o `tau` 0,3; o espectrograma pelo numpy (igual ao do OpenVoice até 4e-6); o DirectML quando o `onnxruntime-directml` estiver instalado (hoje não está: trocar o pacote mexe no `onnxruntime` do Kokoro), senão o processador. A voz-alvo só do Kokoro (`--alvo-kokoro`) ou de uma pasta com o `CONSENTIMENTO.txt` do dublador.
- **Medido:** CPU; a fala de 3,9 s em 0,68 s e a de 3,7 s em 0,66 s (sem contar as 3 falas de referência do alvo, que o Kokoro gera); o ONNX contra o torch numa fala de outro comprimento: o áudio difere até 4e-5. Pelo VZ4, a pf_dora trocada para o pm_santa ficou a 0,898 do pm_santa (a faixa da mesma voz) e a 0,683 da pf_dora; a memória não foi medida.
- **Licença:** MIT (o código e o checkpoint do OpenVoice v2).
**Pesquisadas no CT4 (28/11), não baixadas:** o Qwen3-TTS (a voz expressiva, Apache-2.0), o Chatterbox Multilingual (MIT) e o Rhubarb Lip Sync (as bocas pela fala, MIT). Memória e tempo: não medido. A pesquisa: `docs/pesquisas/2026-11-28_ias_que_faltam_ct4.md`.

**Whisper small**
- **Para que:** a transcrição.
- **Onde:** `tools/ia/modelos/whisper-small`.
- **Medido:** CPU.
- **Licença:** MIT.

### Texto e código

**Qwen2.5-Coder-14B Q4 e Qwen3-Coder-30B-A3B Q4 (llama.cpp)**
- **24/11/2026:** o Qwen3-Coder-30B saiu (o item IA1); fica o 14B, que o Editor de personagem, o gerador de script Lua do PS2 e a tradução (`ps1cli idioma traduzir`) usam.
- **Para que:** os textos e o código do Studio.
- **Onde:** `tools/ia/modelos`.
- **Configuração:** `docs/IAS_AMD.md`.
- **Medido:** 14B: 21 a 38 s por pedido, tudo na placa. 30B: 63 a 297 s por pedido, com `--n-cpu-moe 4`.
- **Licença:** Apache-2.0.

## As pesquisas (o que testar e o que evitar)

Ficam nas notas da sessão:
- `pesquisa_ia_asset3d_completo.md`: TRELLIS.2 primeiro; Hunyuan-Paint, MeshAnything e Step1X ficam fora.
- `pesquisa_ia_animacao_rig.md`: SAM 3D Body e Kimodo. O AMASS e o SMPL não podem por licença.
- `pesquisa_efeitos_sprites.md`: os efeitos por código. Para testar: FLUX.2 klein 4B, Wan 2.2 5B e RIFE.
- `pesquisa_ia_audio_musica.md`: em andamento.

## A fila de medidas

- [ ] UltraTex (pedido em 06/11): pintar a textura de uma malha pronta a partir de uma imagem (FLUX.2 Klein base 9B + LoRAs).
  **Os nós e os pesos do UltraTex (MIT) instalados; falta o FLUX.2 Klein base 9B.** Memória, tempo e qualidade: não medidos. Cuidados: sem Triton na AMD (`comfy_default`);
  o bug do ROCm 7.2 no RDNA4 só está contornado nos nós do TRELLIS.2; o peso do FLUX tem acesso restrito e licença não comercial.
- [x] TRELLIS.2 com o fundo preto (02/11): a Claire inteira em uma rodada; adotado.
- [x] TRELLIS.2 no Arthur (02/11): 512 na placa, com o bug consertado; no jogo com 436 triângulos.
- [x] TRELLIS.2 num objeto (03/11): a câmera de ombro do Arthur, em 512, 70 s e 12,5 GB de pico na placa; reduzida a
  70 triângulos de cor chapada (a cor da alta por face). Falta: a margem do assado e o rosto com a grade pintada.
- [x] TRELLIS.2 em objetos da sala (03/11): a caixa de correio (50 s, 11,3 GB de pico) e o cadeado com a corrente (42 s,
  12,0 GB), em 512, com `/free` no ComfyUI antes do Blender. A caixa saiu sem o mourão fino (o TRELLIS.2 perde peças
  finas de ~10 cm; o mourão ficou uma caixa da sala). A corrente em laço não desce de 172 triângulos com o voxel de 2%
  (os furos dos elos seguram a redução): com o voxel de 5% fecha os elos e chega a 40. A pistola da Claire (03/11): 82 s,
  12,4 GB; o TRELLIS.2 deixou o cano ao longo do eixo Y do Blender (a imagem de lado), reduzida a 32 com o voxel de 4%.
- [x] Texturas que repetem pelo NanoBanana (03/11, R12): 7 pedidas em paralelo (4 contas por vez, ~10 min no total). Em
  64-128 px, o NanoBanana ganhou do FLUX nas de desenho (tábuas, papel de parede, azulejo, milho) e perdeu nas de chão
  natural (a lama e a estrada saíram com um motivo repetido, como estampa).
- [x] O fumante com as imagens do ChatGPT (05/11):
  - **TRELLIS.2 pela frente:** 96 s e 12,1 GB na placa.
  - **Cor do TRELLIS.2:** vem exatamente 0 no `PaintMesh`. Repetida com `--tex-cpu` (261 s, 8,6 GB), também 0. A CPU
    não se usa mais para rodar as IAs (pedido do usuário).
  - **Pixal3D multivista:** 131 s e 12,0 GB. A cor dele cheia, sem redução, é limpa, mas sem olhos.
  - **Malhas cheias:** 686 mil triângulos no Pixal3D e 1,4 milhão no TRELLIS.2.
  - **O colapso da redução trava na malha crua das duas.** O remesh por voxel de 1,2 cm antes resolve.
- [x] TRELLIS.2 x Pixal3D no fumante (04/11): a mesma imagem (A-pose de anime, fundo preto). TRELLIS.2: 56 s,
  11,4 GB, a cor dos vértices quase toda preta (média 0,002). Pixal3D: 152 s, 12,5 GB, a cor certa (silhueta 0,684,
  erro de cor 50). O ComfyUI caiu (access violation) ao passar de um para o outro; reiniciado, rodou.
- [ ] TRELLIS.2 em mais objetos; a margem do assado; o rosto com a grade da cabeça pintada (se precisar).
- [ ] Ver se o ComfyUI portátil liga o `TORCH_ROCM_AOTRITON_ENABLE_EXPERIMENTAL` e medir o Hunyuan com e sem ele.
- [ ] SAM 3D Body: um vídeo de 3 a 5 s do celular, a memória, o tempo e a comparação com o MediaPipe.
- [ ] Kimodo: depois do acesso ao Llama-3; a memória com o texto na CPU.
- [ ] As IAs de áudio que a pesquisa escolher.
