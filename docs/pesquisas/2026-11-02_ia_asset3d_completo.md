# IA local para asset 3D completo (malha + textura + UV + low-poly + rig)

Pesquisa feita em 02/11/2026. Só pesquisa: nada foi instalado, baixado ou mudado.

Máquina considerada: RX 9060 XT (RDNA4, gfx1200) com 16 GB, 32 GB de RAM, Windows 11, ComfyUI portátil AMD 0.43, PyTorch 2.9.1 + ROCm 7.2.1.

---

## 0. A notícia mais importante

**O TRELLIS.2 já vem dentro do ComfyUI desde a versão 0.34.0 (ago/2026). O ComfyUI dele é a 0.43, então os nós já estão lá.** O blog oficial diz que a integração é "sem nvdiffrast, sem nvdiffrec, sem rodas compiladas, sem rebaixar o PyTorch". A parte que limpa e simplifica a malha foi reescrita em PyTorch/SciPy. Ela traz a cadeia que um asset de jogo precisa:

- forma → textura PBR (cor base, rugosidade, metal) → `RemeshMesh` → `DecimateMesh` → `UnwrapMesh` (UV) → `BakeTextureFromVoxel` (assa a textura na UV nova) → `BakeNormalMapFromMesh` / `BakeAmbientOcclusion` → `SaveGLB`.
- Nós do modelo: `Trellis2Conditioning`, `EmptyTrellis2LatentStructure`, `Trellis2ShapeStage`, `Trellis2UpsampleStage`, `Trellis2TextureStage`, `VaeDecodeShapeTrellis`, `VaeDecodeTextureTrellis`.
- Pesos (Comfy-Org/TRELLIS.2, licença MIT): `diffusion_models/trellis_2_bf16.safetensors` **ou** `trellis_2_int8_convrot.safetensors` (menor), `clip_vision/dino_v3_vit_l.safetensors`, `vae/trellis_2_shape_vae_bf16.safetensors`, `vae/trellis_2_texture_vae_bf16.safetensors`. O recorte do fundo usa o BiRefNet (`models/background_removal/`).

Fontes: [blog do ComfyUI, 31/08/2026](https://blog.comfy.org/p/trellis2-and-pixal3d-are-now-native) · [ComfyUI Wiki, 22/08/2026](https://comfyui-wiki.com/en/news/2026-08-22-trellis2-pixal3d-native-comfyui) · [PR #14718](https://github.com/Comfy-Org/ComfyUI/pull/14718) · [Comfy-Org/TRELLIS.2 no HF](https://huggingface.co/Comfy-Org/TRELLIS.2)

**O que isso explica do erro dele no `DecimateMesh` (qem):** há um chamado aberto (28/10/2026) dizendo que, no ROCm, as operações de malha do `comfy-kitchen` (`edge_collapse_checks`, `connected_components`, `mesh_bvh`, `min_cut`, `delaunay3d`) só existem para CUDA. No AMD, o `RemeshMesh` e o `DecimateMesh` caem num caminho lento e pesado em memória (CPU/PyTorch), testado numa RX 9070 XT com ROCm 7.2 e torch 2.9.1+rocm7.2.1. O mesmo chamado conta que um travamento no `RemeshMesh` vinha de **vértices NaN gerados pelo VAE de forma em fp16 no AMD, resolvido com `--fp32-vae`**. Para descobrir onde o erro HIP acontece de verdade, a dica é rodar com `AMD_SERIALIZE_KERNEL=3`, porque o HIP avisa o erro atrasado, numa linha que não é a culpada. Fontes: [comfy-kitchen #1](https://github.com/trafgals/comfy-kitchen/issues/1) · [ComfyUI #14881](https://github.com/Comfy-Org/ComfyUI/issues/14881).

**O que ainda não se sabe:** a VRAM real do TRELLIS.2 nativo numa placa de 16 GB AMD não foi publicada. O repositório oficial pede 24 GB NVIDIA para a versão original. Guias de terceiros falam em cerca de 16 GB na resolução 512³. O guia ROCm do toastmanAu mediu, com o pacote GGUF: Q4 ≈ 6 GB, Q8 ≈ 10 GB, FP8 ≈ 9 GB e BF16 ≈ 16 GB. Por isso o INT8 ConvRot na resolução 512 é o ponto de partida para os 16 GB dele. **Precisa ser medido na máquina.**

---

## 1. Os modelos, um por um

Legenda: F = forma, T = textura, UV = UV própria, PBR = rugosidade/metal, LP = sai low-poly, R = rig.

### 1.1 Imagem → 3D com textura

| Modelo | Entrega | VRAM declarada | Depende de (o que quebra no AMD) | AMD/ROCm | Licença | ComfyUI |
|---|---|---|---|---|---|---|
| **TRELLIS.2** (Microsoft, dez/2025) | F + T + UV + PBR (cor, rugosidade, metal, opacidade); no nativo também normal e AO assados | Original: 24 GB NVIDIA. Nativo INT8/GGUF: cerca de 6–10 GB (terceiros) | Original: flash-attn, nvdiffrast, nvdiffrec, CuMesh, O-Voxel, FlexGEMM (todos CUDA). **Nativo do ComfyUI: nenhum deles** | Nativo: deve rodar, mas as operações de malha são lentas no AMD (acima). Wrappers: [dmonkman/ComfyUI-Trellis2-AMD](https://github.com/dmonkman/ComfyUI-Trellis2-AMD) (Windows, testado numa RX 6800 XT de 16 GB), [BoomerCyb (RX 9070 XT, Windows)](https://github.com/BoomerCyb/ComfyUI-Trellis2-Mesh-Encoder-AMD), [toastmanAu (Linux, 7900 XTX)](https://github.com/toastmanAu/trellis-2-rocm-comfyui) | **MIT** (comercial ok). O nvdiffrast tem licença própria, mas o nativo não o usa | **Nativo** (≥0.34); [visualbruno/ComfyUI-Trellis2](https://github.com/visualbruno/ComfyUI-Trellis2) |
| **Pixal3D** (Tsinghua + Tencent ARC, SIGGRAPH 2026) | Mesma base do TRELLIS.2, mais fiel à vista de entrada | parecida com o TRELLIS.2 | precisa do MoGe; o natten só na variante -T | sem relato | **não confirmada** (o blog não diz) | Nativo |
| **Hunyuan3D 2.1** (Tencent, 13/06/2025) | F + T PBR (Paint), UV pelo xatlas | Forma 10 GB, textura 21 GB, juntos 29 GB | Paint: `custom_rasterizer` e `DifferentiableRenderer` em CUDA | Forma: já roda nele. Paint no Windows AMD: (a) o AMD fechou em **21/10/2026** o [TheRock #9209](https://github.com/ROCm/TheRock/issues/9209) com a receita para compilar o `custom_rasterizer` com HIP no Windows (testada na RX 9070 XT, gfx1201, mas com torch 2.14 + ROCm 10.1, não com a 7.2.1 dele); (b) [mnector/ComfyUI-HY3Dv21-AMD](https://github.com/mnector/ComfyUI-HY3Dv21-AMD) troca o rasterizador por PyTorch puro (0 estrelas, sem prova externa); (c) [hunyuan3d-2.1-intel](https://github.com/thehunterofshadows/hunyuan3d-2.1-intel) com rasterizador em PyTorch, testado só em iGPU, textura de 256 px com 6 vistas ≈ 4,2 GB, e um bug aberto de textura corrompida no ROCm ([ROCm#5981](https://github.com/ROCm/ROCm/issues/5981)). Há também o chamado [#201 do wrapper do kijai](https://github.com/kijai/ComfyUI-Hunyuan3DWrapper/issues) para a RX 9060 XT | **Tencent Hunyuan 3D 2.1 Community**: comercial ok até **1 milhão de usuários ativos por mês**; **não vale na UE, no Reino Unido nem na Coreia do Sul**; proíbe usar as saídas para treinar outra IA; pede identificar o conteúdo gerado em público ([LICENSE](https://huggingface.co/tencent/Hunyuan3D-2.1/blob/main/LICENSE)) | Nativo (só forma); [kijai/ComfyUI-Hunyuan3DWrapper](https://github.com/kijai/ComfyUI-Hunyuan3DWrapper) (forma + paint) |
| **Hunyuan3D-Omni** (25/09/2025) | Só forma, com controle por **pose de esqueleto**, caixa, nuvem de pontos ou voxel | 10 GB | o mesmo da forma 2.1 | a forma é a mesma que já roda | Tencent (como a 2.1; conferir o License.txt) | não achei nó próprio |
| **Hunyuan3D 2.5 / 3.0** | Só no site e na API da Tencent | – | – | – | **fechado** | – |
| **Hunyuan3D-Part** (P3-SAM + X-Part) | Divide a malha em peças | – | CUDA | sem relato | Tencent | – |
| **Stable Fast 3D (SF3D)** (Stability, ago/2024) | F + T + **UV** + material; **remesh "triangle"/"quad" com contagem-alvo de vértices** | ≈ 6 GB | extensões `texture_baker`/`uv_unwrapper` (CUDA, Metal ou CPU) | sem relato de ROCm; o README diz que cai para a CPU sem CUDA (`SF3D_USE_CPU=1`) | **Stability Community License**: comercial grátis abaixo de US$ 1 milhão de receita por ano; acima disso, licença Enterprise. Modelo fechado por pedido no HF | nó próprio no repositório ([README](https://raw.githubusercontent.com/Stability-AI/stable-fast-3d/main/README.md)) |
| **SPAR3D** (Stability, jan/2025) | O mesmo que o SF3D, com nuvem de pontos editável; remesh com alvo de vértices | 10,5 GB (7 GB no modo de pouca VRAM) | igual ao SF3D, mais nuvem de pontos | idem | Stability Community (idem) | nó no repositório ([repo](https://github.com/Stability-AI/stable-point-aware-3d)) |
| **TripoSG / TripoSF** (VAST, 2025) | Só forma (TripoSF é um VAE de alta resolução) | ≥ 8 GB / ≥ 12 GB | CUDA na receita oficial | sem relato | **MIT** ([TripoSG](https://huggingface.co/VAST-AI/TripoSG), [TripoSF](https://huggingface.co/VAST-AI/TripoSF)) | nós da comunidade |
| **Step1X-3D** (StepFun, mai/2025) | F + T (textura em cima do SDXL) | ≈ 24 GB (blog de terceiro, sem número oficial) | CUDA | sem relato | **Apache-2.0**; a textura usa o SDXL (CreativeML Open RAIL++-M, que permite uso comercial com regras de uso) ([HF](https://huggingface.co/stepfun-ai/Step1X-3D)) | não oficial |
| **SAM 3D Objects** (Meta, 19/11/2025) | Forma + textura + posição a partir de uma foto e uma máscara; o exemplo exporta Gaussian splat | não informada | CUDA | sem relato | **SAM License**: libera uso, cópia e obras derivadas, sem limite comercial escrito; proíbe uso militar e engenharia reversa ([LICENSE](https://github.com/facebookresearch/sam-3d-objects/blob/main/LICENSE)) | – |
| **Pandora3D** (Tencent XR, fev/2025) | F + T PBR em várias etapas | não informada | CUDA | sem relato | não confirmada ([paper](https://huggingface.co/papers/2502.14247), código em [Tencent-XR-3DGen](https://github.com/Tencent/Tencent-XR-3DGen)) | – |
| **MV-Adapter** (texturizar uma malha pronta) | Só textura, por texto ou imagem, para uma malha que já existe | 10–16 GB (SDXL), < 10 GB (SD2.1) | CV-CUDA | sem relato | **Apache-2.0** ([repo](https://github.com/huanngzh/MV-Adapter)) | ComfyUI-MVAdapter (só multivista) |
| Meshy, Tripo, Rodin, Hunyuan 3.0 | Asset completo, rig incluso em alguns | nuvem | – | – | **fechados e pagos**, só para comparar | – |

### 1.2 Malha low-poly "de artista" e retopologia

| Modelo | O que faz | Limite | Licença | Nota para o AMD |
|---|---|---|---|---|
| **MeshAnything V2** | Refaz a malha densa em malha de artista | até **1.600 faces**, cerca de 8 GB | **S-Lab 1.0: NÃO comercial** ([LICENSE](https://github.com/buaacyw/MeshAnythingV2/blob/main/LICENSE.txt)) | flash-attn (CUDA). **Fora** |
| **DeepMesh** (ICCV 2025) | Malha de artista, autorregressiva | – | **Apache-2.0** ([repo](https://github.com/zhaorw02/DeepMesh)) | CUDA; sem relato de AMD |
| **FastMesh** (3DV 2026) | Malha de artista a partir de nuvem de pontos | variantes V1K/V4K | arquivo de licença sem nome confirmado ([repo](https://github.com/jhkim0759/FastMesh)) | flash-attn |
| **BPT**, **Mesh Silksong**, **MeshRipple**, **PolyFlow** (CC0, 2026) | Pesquisa recente em malha de artista | – | BPT e Silksong não confirmadas; PolyFlow CC0 | código de pesquisa, CUDA |
| **Remesh do SF3D/SPAR3D** | Retopologia clássica (Botsch-Kobbelt / Instant Meshes) com alvo de vértices | – | junto com o modelo | **roda na CPU**, logo funciona no AMD |
| **`DecimateMesh` + `UnwrapMesh` nativos** | QEM até um número de faces, depois UV nova | – | GPL do ComfyUI | no AMD vai pela CPU/PyTorch (lento, mas funciona; `--fp32-vae` contra NaN) |

Para 300–1000 triângulos de PS1, as IAs de "malha de artista" ainda são código de pesquisa preso ao CUDA. O caminho que funciona hoje é **simplificação clássica (QEM) + UV + assar a textura**, coisa que os nós nativos já fazem.

### 1.3 Rig e esqueleto

| Modelo | Entrega | VRAM | Depende de | Licença | ComfyUI |
|---|---|---|---|---|---|
| **UniRig** (VAST, SIGGRAPH 2025) | Esqueleto + pesos de skin, exporta FBX/GLB | ≥ 8 GB | **spconv** (CUDA), torch_scatter, torch_cluster, flash-attn | **MIT** no código; os checkpoints e dados seguem os termos de cada conjunto ([repo](https://github.com/VAST-AI-Research/UniRig)) | [ComfyUI-UniRig](https://www.runcomfy.com/comfyui-nodes/ComfyUI-UniRig) (tem opção `sdpa` no lugar do flash-attn) |
| **SkinTokens** (sucessor do UniRig) | Pesos de skin | ≈ 4 GB | Blender 4 no PATH | conferir | [ComfyUI-SkinToken](https://github.com/Rizzlord/ComfyUI-SkinToken) |
| **Puppeteer** (ByteDance Seed, NeurIPS 2025) | Esqueleto + skin + animação guiada por vídeo; FBX | não informada | torch 2.1.1 cu118, flash-attn 2.6.3, pytorch3d | **Apache-2.0** ([repo](https://github.com/Seed3D/Puppeteer)) | – |
| **RigAnything** (2025) | Esqueleto sem modelo fixo | – | CUDA | **sem licença publicada** (há pedido aberto no HF) | – |

Nenhum dos três tem relato de rodar no AMD/Windows. O spconv e o pytorch3d são os bloqueios mais duros.

---

## 2. Cabe na RX 9060 XT 16 GB?

| Caminho | Cabe? | Por quê |
|---|---|---|
| **TRELLIS.2 nativo do ComfyUI (INT8, 512³)** | **Com ajustes** | Sem nvdiffrast nem extensões CUDA. INT8/GGUF fica em cerca de 6–10 GB (medição de terceiros). A malha e o assamento são lentos no AMD (CPU) e pedem `--fp32-vae`. Falta medir na máquina dele |
| TRELLIS.2 em BF16 ou em 1024³/1536³ | Não (ou no limite) | BF16 ≈ 16 GB só de modelo; o oficial pede 24 GB |
| Hunyuan3D 2.1 só a forma | **Sim** (já roda) | 10 GB |
| Hunyuan3D 2.1 Paint, receita oficial | **Não** | 21 GB, mais o `custom_rasterizer` CUDA |
| Hunyuan3D 2.1 Paint com rasterizador PyTorch e textura de 256 | Com ajustes (arriscado) | 6 vistas a 256 px ≈ 4,2 GB, mas só foi provado numa iGPU; 320 px já travou a máquina; há o bug de textura corrompida no ROCm e o projeto não tem prova externa |
| Hunyuan3D 2.1 Paint com `custom_rasterizer` compilado em HIP (TheRock #9209) | Com ajustes (trabalhoso) | A receita pede torch 2.14 + ROCm 10.1 (outro ambiente); a textura completa não foi testada de ponta a ponta; mesmo assim, 21 GB não cabem sem reduzir as vistas |
| Hunyuan3D-Omni (forma com pose) | Sim | 10 GB, a mesma forma |
| SF3D / SPAR3D | Com ajustes | 6 / 7–10,5 GB cabem; sem ROCm declarado, então a parte de assar pode cair na CPU; licença com teto de receita |
| TripoSG | Com ajustes | 8 GB, mas o caminho é CUDA e só faz a forma |
| Step1X-3D | Não | ≈ 24 GB e CUDA |
| SAM 3D Objects | Não (por ora) | VRAM não publicada, CUDA, sai em splat |
| MeshAnything V2 | Não | licença não comercial |
| DeepMesh / FastMesh | Não (por ora) | CUDA e flash-attn, sem relato de AMD |
| UniRig / Puppeteer | Não (por ora) | spconv, pytorch3d e flash-attn são CUDA |
| SkinTokens | Talvez | ≈ 4 GB, mas sem relato de AMD |

---

## 3. Como organizar os nós no ComfyUI para o agente rodar por etapas

### 3.1 Como a máquina sobe

Lançar o ComfyUI com `--fp32-vae` (contra o NaN do VAE de forma no AMD) e `--reserve-vram 1.5` (folga para o Windows). Se der erro de memória, usar `--lowvram`, que descarrega para os 32 GB de RAM. Os flags `--disable-smart-memory` e `--disable-pinned-memory` são citados nos chamados do AMD. Para achar a linha que falha: `AMD_SERIALIZE_KERNEL=3`.

### 3.2 Um grafo por etapa, chamado pela API

O agente usa `POST /prompt`, espera em `GET /history/{id}` e, **entre um grafo e outro, chama `POST /free` com `{"unload_models": true, "free_memory": true}`**. Isso solta a VRAM antes da próxima IA. Cada etapa grava o resultado no disco (PNG ou GLB), e a seguinte lê do disco. Assim, se uma etapa falhar, ela é refeita sozinha.

| Grafo | Nós | Sai | Pico de VRAM esperado |
|---|---|---|---|
| **G0. Imagem de origem** | já existe: NanoBanana/FLUX, A-pose, fundo branco (regra 7) | `ref.png` | o do gerador de imagem; depois `/free` |
| **G1. Recorte** | LoadImage → BiRefNet (remover fundo) → SaveImage | `ref_rgba.png` | baixo |
| **G2. Forma + textura (TRELLIS.2)** | LoadImage → `Trellis2Conditioning` (dino_v3) → `EmptyTrellis2LatentStructure` (**512**) → `Trellis2ShapeStage` → `VaeDecodeShapeTrellis` → `Trellis2TextureStage` → `VaeDecodeTextureTrellis` → `SaveGLB` (alta, de reserva) | `alta.glb` + voxel de textura | o maior de todos; INT8; **sem** `Trellis2UpsampleStage` |
| **G3. Malha de PS1** (no mesmo grafo do G2, porque o assamento lê o voxel de textura) | `FillHoles` → `WeldVertices` → `DecimateMesh` (alvo **600–1000 faces**; se o salto direto de cerca de 1M para 1000 estragar a forma, descer em duas etapas, por exemplo 20k e depois 800) → `UnwrapMesh` → `BakeTextureFromVoxel` (**256×256**, ou 128) → `SaveGLB` | `ps1.glb` | modelo pode ser descarregado antes da malha; a malha roda na CPU no AMD |
| **G4. Conferência fora da IA** | script do projeto: conta triângulos, reduz a textura para 4/8 bits com a paleta do jogo e confere a UV | `.tmd`/`.tim` | – |
| **G5. Rig** | **por enquanto fora das IAs**: o esqueleto do MakeHuman (`humano_continuo.py`) ou pesos automáticos clássicos; testar o SkinTokens/UniRig só se aparecer prova de AMD | `.glb` com ossos | – |

Opção B no G2 (se o TRELLIS.2 nativo não couber ou não rodar): Hunyuan3D 2.1 forma (já roda, octree 256, 30 passos) → `DecimateMesh`/`UnwrapMesh` nativos → a textura do jeito de hoje (vistas pintadas + o nó de projeção próprio).

### 3.3 Tamanhos para caber

- TRELLIS.2: **512³** (o 1024³ e o 1536³ só servem para malha densa, que a PS1 não usa) e **INT8 ConvRot**.
- Hunyuan3D forma: octree 256 (384 só se faltar detalhe), em lote de 1.
- Textura: assar já em **256** (ou 128). Pedir 2048 ou 4096 e reduzir depois só gasta VRAM e tempo.
- Para a PS1 bastam a cor base e talvez a AO, misturada na cor. Rugosidade, metal e normal não têm uso no PS1, então podem ser ignorados.

---

## 4. Recomendação

1. **Primeiro teste: o TRELLIS.2 nativo no ComfyUI 0.43 que ele já tem.** Baixar os pesos INT8 da Comfy-Org (MIT), abrir o modelo "Pixal3D & TRELLIS.2: Image to Model", ligar o `--fp32-vae`, rodar a 512³ com uma imagem já aprovada e medir a VRAM, o tempo e se o `DecimateMesh` → `UnwrapMesh` → `BakeTextureFromVoxel` (256) dá um GLB de cerca de 800 faces com a textura certa. É o único caminho que hoje entrega **forma + textura + UV + low-poly** sem nenhuma extensão CUDA, com licença MIT. O risco é a lentidão das operações de malha no AMD e a VRAM ainda não medida em 16 GB.
2. **Se o passo 1 falhar no Decimate:** rodar com `AMD_SERIALIZE_KERNEL=3` para achar a linha; se continuar, fazer a simplificação fora da GPU (no script do projeto) e voltar só para o `UnwrapMesh` + assar.
3. **Plano B, que já funciona:** forma do Hunyuan3D 2.1 + a projeção própria de hoje. Não vale gastar tempo agora no Hunyuan3D-Paint no AMD: são 21 GB, o rasterizador só foi resolvido para outra versão do ROCm e há um bug de textura corrompida em aberto.
4. **Rig:** nenhuma IA de rig aberta tem prova de rodar no AMD/Windows (spconv e pytorch3d). Continuar com o esqueleto do MakeHuman e voltar ao assunto quando o UniRig ou o SkinTokens tiverem relato de ROCm.
5. **Licenças a evitar:** o MeshAnything V2 (não comercial). O Hunyuan3D 2.1/Omni pode, mas só fora da UE, do Reino Unido e da Coreia do Sul e até 1 milhão de usuários por mês, e isso vale também para o jogo vendido lá. O SF3D/SPAR3D pode até US$ 1 milhão de receita por ano. TRELLIS.2, TripoSG, UniRig, Puppeteer, DeepMesh e MV-Adapter: MIT ou Apache, livres.

Pela regra 1 do `CLAUDE.md`, baixar os pesos e montar os grafos é trabalho novo e precisa do aval do usuário antes.
