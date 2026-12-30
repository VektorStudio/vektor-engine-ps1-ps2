# Alternativas ao TRELLIS.2 e o ruído/NaN da textura no AMD

Pesquisa feita em 02/11/2026. Só pesquisa: nada foi instalado, baixado ou mudado.

Máquina: RX 9060 XT (RDNA4, gfx1200) 16 GB, 32 GB de RAM, Ryzen 7 5700X, Windows 11, ComfyUI portátil AMD 0.43
(PyTorch 2.9.1 + ROCm 7.2.1), WSL Ubuntu. O jogo é comercial.

Pergunta: existe outra IA aberta que rode nesta placa e entregue, como o TRELLIS.2, o asset inteiro a partir de uma
imagem (forma + textura de todos os lados + UV, de preferência malha limpa e rig)? E o ruído/NaN da textura tem conserto?

---

## 0. Resumo em uma frase

**Não há outra IA aberta que entregue "tudo" e rode melhor nesta placa do que o TRELLIS.2.** E o defeito da textura
**não é do TRELLIS.2**: é um bug conhecido do ROCm 7.2 nas placas RDNA4 (multiplicação de matriz grande que devolve
números errados sem avisar). Ele tem conserto documentado (dividir as contas em pedaços), já proposto no próprio ComfyUI.

---

## 1. O defeito: por que metade dos voxels sai com ruído/NaN

### 1.1 A causa (com fontes)

- **ROCm/TheRock #9270** (aberto em 09/08/2026, ainda em triagem): no RDNA4 (testado na gfx1201), com ROCm 7.2.1,
  a multiplicação de matriz em **fp32** (`F.linear`, `mm`, `addmm`, `bmm`) com **mais de 2^19 = 524.288 linhas**
  devolve lixo, **sem erro nenhum**. Vale para o rocBLAS e para o hipBLASLt (trocar `TORCH_BLAS_PREFER_HIPBLASLT`
  não resolve). Em fp16 e bf16 a mesma conta deu certo até 1,68 milhão de linhas. O autor achou o bug **portando o
  TRELLIS.2**: na resolução 1024, o decodificador do VAE esparso faz LayerNorm + Linear em fp32 sobre ~1,68 milhão de
  linhas, e quase tudo sai só com o valor do "bias". [Fonte](https://github.com/ROCm/ROCm/issues/6595) (transferido para o TheRock).
- **ROCm/TheRock #9552** (28/10/2026, aberto): no Windows, na gfx1201, `torch.bmm` erra **todo lote a partir do
  índice 65.536**, em fp32 **e** bf16 (só o fp64 acerta). O `einsum` que vira `bmm` erra igual.
  [Fonte](https://github.com/ROCm/TheRock/issues/9552)
- **ROCm/rocm-libraries #13243** (07/10/2026): o mesmo erro do fp32 no hipBLASLt. Um colaborador da AMD diz que **não
  acontece mais nas versões noturnas (nightly)**, mas que a correção **provavelmente não foi levada para a 7.2.x**.
  [Fonte](https://github.com/ROCm/rocm-libraries/issues/13243)
- **ComfyUI #17401** (28/10/2026, aberto): o mesmo bug no **ComfyUI portátil AMD com torch 2.9.1+rocm7.2.1** (a versão
  dele), numa RX 9070 XT de 16 GB, com `--fp32-vae`. Sintomas medidos no modelo Pixal3D/TRELLIS.2: **~85 % dos voxels
  da textura NaN ou cinza** no `VaeDecodeTextureTrellis`, aviso "invalid value encountered in cast" no `SaveGLB`,
  ~1.000 faces em lasca no VAE de forma a 1536 e o `DecimateMesh` (QEM) perdendo pedaços da malha (as quádricas depois
  do vértice 65.536 saem erradas). [Fonte](https://github.com/Comfy-Org/ComfyUI/issues/17401)

**Por que bate com o que ele viu:** na 1024 o decodificador da textura passa de 524 mil linhas; num personagem largo,
até a 512 passa do limite depois que o VAE sobe a resolução. As linhas abaixo do limite saem certas e as de cima saem
lixo, por isso "metade" dos voxels. O `flexgemm.py` nativo (convolução esparsa em PyTorch puro) usa justamente essas
multiplicações grandes.

Observação: os relatos são da gfx1201 (RX 9070 XT / R9700). A RX 9060 XT é a gfx1200, da mesma família RDNA4 e com as
mesmas bibliotecas; nenhum relato a exclui, e o sintoma é o mesmo. **Precisa ser confirmado na máquina** com o teste
de 30 s descrito no #17401 (um `mm` com 2^19+1 linhas e um `bmm` com 65.537 lotes, comparados com a CPU).

**Ironia do `--fp32-vae`:** ele foi ligado para tirar o NaN do VAE de forma em fp16, mas é ele que joga o VAE de
textura para o fp32, que é a precisão afetada pelo bug das linhas. Em bf16 a conta de linhas acerta (o `bmm` não).
Rodar só o VAE de textura em bf16 é uma **hipótese a testar**, não uma solução confirmada.

### 1.2 Outros bugs do AMD que também estragam textura

- **`expandable_segments:True`** em `PYTORCH_HIP_ALLOC_CONF`/`PYTORCH_CUDA_ALLOC_CONF` gera **NaN silencioso** no
  RDNA4 (teste A/B do autor do porte gfx1201). Não usar. [Fonte](https://github.com/bioritmovideo/trellis2-rocm-gfx1201) ·
  [toastmanAu](https://github.com/toastmanAu/trellis-2-rocm-comfyui)
- **`grid_sample_3d` do FlexGEMM** (a extensão compilada, não a do ComfyUI nativo) devolve resultado errado no AMD; o
  autor trocou pelo `F.grid_sample` denso com normalização (sem ela saía moiré). [Fonte, 18/03/2026](https://lloyd.io/ai-on-alien-tech)
- **BiRefNet em fp16** dá máscara toda zerada no RDNA4; forçar fp32 (porte gfx1201).

### 1.3 Os consertos, do mais seguro ao mais trabalhoso

| # | Conserto | O que faz | Estado | Risco |
|---|---|---|---|---|
| 1 | **PR #17405 do ComfyUI** ("Fix wrong results from large GEMMs on ROCm", 28/10/2026) | Cria `comfy/gemm_chunk.py`: mede uma vez, na partida, se a placa erra (compara com a CPU) e, só se errar, divide `Linear`, `bmm` e `einsum` em pedaços; mexe em `ops.py`, `trellis2/model.py`, `qem_decimate.py`, `remesh.py`; flag `--rocm-gemm-chunk N` (0 desliga); avisa quando o VAE solta NaN | **Aberto, sem revisão humana.** O autor diz que com o nó de contorno equivalente a saída ficou limpa: sem voxel NaN, sem lascas, Decimate inteiro, erro ~1e-7 contra a CPU | Baixo: o pedaço usa a mesma conta. Aplicar à mão seria mexer no ComfyUI (pede aval) |
| 2 | Nó de contorno do autor do #17401 | Mesma ideia, como nó próprio, pedaços de ≤ 65.536 | Verificado pelo autor no workflow inteiro | Baixo; o código do nó não foi publicado como repositório à parte (só descrito no chamado) |
| 3 | Patch "row-chunk" do porte gfx1201 | Divide em blocos de ≤ 262.144 linhas no fim do decodificador e no renderizador | Testado no Linux (R9700, ROCm 7.2.1): 512, 1024 e 1024_cascade funcionando, pico de 3,4 GB | É para o wrapper original, não para o nativo; serve de referência |
| 4 | `--cpu-vae` | Decodifica o VAE na CPU (fp32 correto) | **Hoje não funciona** nos nós do TRELLIS.2: eles mandam a entrada para a GPU (ComfyUI #17400). O **PR #17403** (aberto) corrige usando `vae.device` | Lento, mas é a prova de referência; precisa do PR |
| 5 | PyTorch/ROCm mais novo | O hipBLASLt das versões noturnas não erra mais (#13243) | Sem roda estável para Windows com a correção; o #9552 (bmm) segue aberto | Alto: trocar o PyTorch do portátil pode quebrar o resto |
| 6 | Ficar em 512 e objetos estreitos (o de hoje) | Fica abaixo do limite | Funciona por sorte do tamanho | Não resolve personagem largo |

Fontes: [#17400](https://github.com/Comfy-Org/ComfyUI/issues/17400) · [PR #17403](https://github.com/Comfy-Org/ComfyUI/pull/17403) ·
[PR #17405](https://github.com/Comfy-Org/ComfyUI/pull/17405) · [#17401](https://github.com/Comfy-Org/ComfyUI/issues/17401).

### 1.4 Os forks AMD do TRELLIS.2 (o que mudaram)

| Fork | O que muda | Testado em | Ruído/NaN da textura | Licença |
|---|---|---|---|---|
| [dmonkman/ComfyUI-Trellis2-AMD](https://github.com/dmonkman/ComfyUI-Trellis2-AMD) (26/08/2026) | Wrapper do visualbruno com rodas ROCm 10.0 de cumesh, flex_gemm, o_voxel e nvdiffrast; atenção AuleAttention no lugar da flash | RX 6800 XT (gfx1030), Windows 11 / Ubuntu 24.04, PyTorch 2.13 + ROCm 10.0 | Não fala | arquivo LICENSE (base MIT) |
| [BoomerCyb/…-Mesh-Encoder-AMD](https://github.com/BoomerCyb/ComfyUI-Trellis2-Mesh-Encoder-AMD) (03/10/2026) | Só o **codificador de malha** (O-Voxel em HIP); a geração fica de fora | RX 9070 XT | Não fala | MIT |
| [toastmanAu/trellis-2-rocm-comfyui](https://github.com/toastmanAu/trellis-2-rocm-comfyui) (16/09/2026) | Guia + patches de instalação; nvdiffrast pelo OpenGL; aviso do `expandable_segments` | 7900 XTX, Ubuntu 22.04, ROCm 7.2.2; relato RDNA4 em ROCm 7.2.1 | Cita o bug do fp32 > 2^19 e aponta o patch do gfx1201 | MIT |
| [bioritmovideo/trellis2-rocm-gfx1201](https://github.com/bioritmovideo/trellis2-rocm-gfx1201) | **O único que trata o defeito:** GEMM em pedaços, atenção SDPA, BiRefNet fp32 | R9700 (gfx1201), Ubuntu 24.04, torch 2.13+rocm7.2 | **Sim, resolve** (1024 só funciona com o patch) | MIT |
| [DrBearJew/trellis2-convrot-rocm](https://github.com/DrBearJew/trellis2-convrot-rocm) | INT8 ConvRot com núcleos Triton, rasterizador UV seguro, pré-redução de malha ≥ 2^20 | 7900 XTX (RDNA3), PyTorch 2.14 + ROCm 7.15 | Não fala (RDNA3 não tem o bug) | MIT + partes GPL-3.0 e **AGPL-3.0** (ComfyUI-INT8-Fast-ROCM) |
| [paladx2105/ComfyUI-Trellis2-AMD](https://github.com/paladx2105/ComfyUI-Trellis2-AMD/releases/tag/ComfyUI), [WakeUpMorty (instalador Windows)](https://github.com/WakeUpMorty/Trellis2-Rocm-Windows-Installer), [steelxt](https://github.com/steelxt/comfyui-trellis2-gguf-rocm)/[egore](https://github.com/egore/comfyui-trellis2-gguf-rocm) (GGUF) | Variações de instalação ROCm | RX 6700 XT, RDNA3 | Não falam | MIT na maioria |

Conclusão dos forks: quase todos foram testados em RDNA2/RDNA3, que **não têm** o bug. Para RDNA4 só o patch do
gfx1201 ataca a causa, e o PR #17405 traz a mesma ideia para o TRELLIS.2 **nativo**, que é o que o projeto usa. Trocar
para um wrapper não resolve sozinho e ainda pede compilar extensões.

---

## 2. As alternativas, uma por uma

Legenda: F = forma, T = textura, T360 = textura de todos os lados, UV, PBR, R = rig.

### 2.1 Imagem → asset texturizado

| Modelo | Entrega | VRAM | O que quebra no AMD | Relato AMD / ComfyUI | Licença (código / pesos) |
|---|---|---|---|---|---|
| **TRELLIS.2** (Microsoft, dez/2025) | F + T360 + UV + PBR; no nativo também remesh, decimar, UV e assar | medido aqui: 10,9–11,3 GB (INT8, 512) | Nativo: nada de CUDA; **sofre o bug do GEMM** (seção 1) | Nativo desde o ComfyUI 0.34; já roda nesta máquina | **MIT / MIT** |
| **Pixal3D** (Tsinghua + Tencent ARC, SIGGRAPH 2026) | Igual ao TRELLIS.2 (é construído sobre ele), mais fiel à imagem; **versão multivista** (até 4 fotos) | parecida; terceiros falam em ~24 GB no original | Original: **natten 0.21** (CUDA) e utils3d; flash-attn opcional (SDPA). Nativo do ComfyUI: sem natten | Nativo no ComfyUI; **o #17401 foi reproduzido justamente no modelo Pixal3D multivista** → mesmo bug, mesmo conserto | **MIT** desde mai/2026 (antes era licença própria restritiva); componentes de terceiros com termos próprios ([README](https://huggingface.co/TencentARC/Pixal3D/blob/main/README.md), [notícia](https://startupfortune.com/pixal3d-goes-mit-open-source-for-3d-asset-creation/)) |
| **TRELLIS (1)** (Microsoft, dez/2024) | F + T (gaussianas assadas na UV) | ~16 GB NVIDIA | spconv, xformers/flash-attn, kaolin, nvdiffrast, diff-gaussian-rasterization | **Nenhum porte AMD confirmado** | MIT / MIT. Pior que o 2 em tudo |
| **Stable Fast 3D (SF3D)** (Stability, ago/2024) | F + T + **UV** + material, remesh com alvo de vértices | ~6 GB | `texture_baker`/`uv_unwrapper` (CUDA ou CPU) | **Já roda nesta máquina** (instalado em 16/10, extensões compiladas para a CPU; `docs/IAS_AMD.md`) | Stability Community: grátis até **US$ 1 mi/ano** de receita |
| **SPAR3D** (Stability, jan/2025) | Igual ao SF3D + nuvem de pontos editável (costas melhores que o SF3D) | 7–10,5 GB | as mesmas extensões + difusão de pontos | sem relato AMD; deve se comportar como o SF3D | Stability Community (idem) |
| **TripoSG** (VAST, 2025) + **MV-Adapter** | Forma (MIT) + textura por multivista SDXL e projeção na UV | 8 GB + ~14 GB | MV-Adapter pede **CV-CUDA** e **nvdiffrast** para a textura | sem relato AMD; ComfyUI-3D-Pack (CUDA) | TripoSG MIT; MV-Adapter Apache-2.0; base SDXL (OpenRAIL++, comercial com regras) ([MV-Adapter](https://github.com/huanngzh/MV-Adapter)) |
| **Step1X-3D** (StepFun, mai/2025) | F + T (multivista SDXL) | ~24 GB | CUDA, nvdiffrast | sem relato | Apache-2.0 (+ SDXL) |
| **Direct3D-S2** (DreamTech, mai/2025) | **Só forma** | 10 GB (512) / 24 GB (1024) | **torchsparse** (CUDA) | sem relato | MIT ([repo](https://github.com/DreamTechAI/Direct3D-S2)) |
| **Sparc3D** (2025) | Forma de alta resolução | – | – | – | Não achei código/pesos abertos (só artigo e serviço comercial) |
| **SAM 3D Objects** (Meta, nov/2025) | F + T, sai em gaussian splat | não informada | CUDA | só nós de terceiros | SAM License (sem teto comercial, proíbe uso militar) |
| **Unique3D** (NeurIPS 2024) | F + T por 4 vistas e reconstrução | ~12–16 GB | pytorch3d, nvdiffrast, onnxruntime-gpu | ComfyUI-3D-Pack (CUDA) | código MIT ([repo](https://github.com/AiuniAI/Unique3D)); pesos: conferir |
| **InstantMesh** (2024) | F + T (Zero123++ → FlexiCubes) | ~16 GB | nvdiffrast | 3D-Pack (CUDA) | Apache-2.0 (fonte secundária; conferir) |
| **CRM** (2024) | F + T (6 vistas → malha) | ~10 GB | nvdiffrast | 3D-Pack (CUDA) | MIT (conferir) |
| **LGM** (2024) | Gaussianas → malha, baixa resolução | ~10 GB | diff-gaussian-rasterization, nvdiffrast | 3D-Pack (CUDA) | MIT (conferir) |
| **Wonder3D / Era3D** (2023–24) | Multivista + normal → malha | 10–16 GB | CUDA, nvdiffrast / xformers | 3D-Pack (CUDA) | Wonder3D: o repo diz MIT, agregadores dizem AGPL; Era3D: Apache (fonte secundária). **Conferir** |

Todos os de 2024 (Unique3D, InstantMesh, CRM, LGM, Wonder3D, Era3D) ficam bem abaixo do TRELLIS.2 em qualidade e
dependem do nvdiffrast (CUDA). Não valem o porte.

### 2.2 Texturizadores (pintam uma malha que já existe)

| Modelo | O que faz | Bloqueio no AMD | Licença |
|---|---|---|---|
| **MV-Adapter** | Multivista SDXL/SD2.1 → projeção na UV | CV-CUDA + nvdiffrast | Apache-2.0 |
| **UniTEX** (CVPR 2026) | Textura em espaço 3D funcional ("Large Texturing Model") | código de pesquisa CUDA | Apache-2.0 no repo YixunLiang (o artigo aponta HKUST-SAIL; **conferir** o canônico) ([repo](https://github.com/YixunLiang/UniTEX)) |
| **NaTex** (Tencent, nov/2025) | Difusão de cor nativa em 3D (mesma ideia do VAE de textura do TRELLIS.2) | CUDA | não achei licença |
| **Paint3D** (CVPR 2024) | Textura sem luz assada, em UV | **pytorch3d** | Apache-2.0; os dados têm licença própria ([LICENSE](https://github.com/OpenTexture/Paint3D/blob/main/LICENSE)) |
| **SyncMVD**, **TEXGen**, **MaterialAnything** | Multivista sincronizado / textura em UV / material PBR | pytorch3d, nvdiffrast, CUDA | **não confirmadas** (MaterialAnything é da Tencent: risco de licença com país excluído) |
| Hunyuan3D-Paint | – | custom_rasterizer | **descartado pelo usuário** |

Nenhum texturizador aberto tem relato de rodar no AMD. O único caminho de textura que já roda nesta máquina, fora o
TRELLIS.2, é a **projeção própria** (`comfyui_psx_projecao`) das vistas pintadas pelo NanoBanana.

### 2.3 Personagem em A-pose, peças e rig

| Modelo | Entrega | Bloqueio | Licença | Observação |
|---|---|---|---|---|
| **CharacterGen** (SIGGRAPH 2024) | Imagem → vistas em A-pose → malha texturizada | CUDA (Python 3.9) | código Apache-2.0; pesos sem licença escrita | Treinado em personagens **VRoid (anime)**; estilo não combina com o Hollow ([repo](https://github.com/zjp-shadow/CharacterGen)) |
| **StdGEN** (CVPR 2025) | Imagem → A-pose → corpo, roupa e cabelo separados | xformers + torch cu118 | código Apache-2.0; o README diz que os pesos são **"para pesquisa"** | Também anime/VRoid; sem rig ([repo](https://github.com/hyz317/StdGEN)) |
| **AniGen** (VAST, SIGGRAPH 2026) | Imagem → **malha com esqueleto e pesos de skin** (`mesh.glb` riggado) | spconv, pytorch3d, nvdiffrast; **≥ 18 GB NVIDIA** | código MIT, mas `extensions/CUBVH` é **não comercial** (só no treino); pesos sem licença escrita | O mais próximo de "tudo + rig", mas não cabe nos 16 GB nem roda no AMD hoje ([repo](https://github.com/VAST-AI-Research/AniGen)) |
| **Make-It-Animatable** (CVPR 2025) | Rig + skin em < 1 s para humanoide pronto | CUDA | não confirmada | só rig |
| **PartCrafter** (2025) | Forma dividida em peças (sobre o TripoSG) | CUDA, ≥ 8 GB | código MIT (espelho); pesos: conferir | sem textura |
| UniRig / Puppeteer / SkinTokens | Rig | spconv / pytorch3d | ver a pesquisa de rig | já avaliados em `2026-11-02_ia_animacao_rig.md` |

O rig do PS1 (11 peças rígidas) continua melhor no `rig_ps1.py` do projeto: nenhuma IA de rig aberta roda no AMD.

---

## 3. A tabela pedida

| Modelo | Roda na RX 9060 XT? | Entrega tudo? (forma + textura 360 + UV + malha limpa + rig) | Licença comercial? |
|---|---|---|---|
| **TRELLIS.2 nativo** | **Sim** (já roda); textura certa só abaixo do limite do bug, **com o conserto do GEMM deve rodar na 1024** | Forma + T360 + UV + PBR + redução; **sem rig** | **Sim (MIT)** |
| **Pixal3D nativo** | Sim, com o mesmo bug e o mesmo conserto | Igual ao TRELLIS.2; aceita **várias vistas** | Sim (MIT desde mai/2026) |
| Forks AMD do TRELLIS.2 | Talvez (compilar extensões; testados em RDNA2/3) | Igual ao TRELLIS.2 | Sim (MIT; o DrBearJew tem parte AGPL) |
| TRELLIS (1) | Não (spconv, kaolin, nvdiffrast) | Forma + T + UV | Sim (MIT) |
| SF3D | **Sim** (já instalado, assado na CPU) | Forma + T + UV + remesh; costas fracas; sem rig | Sim até US$ 1 mi/ano |
| SPAR3D | Provável (mesmas extensões do SF3D), não testado | Igual ao SF3D, costas melhores | Sim até US$ 1 mi/ano |
| TripoSG + MV-Adapter | Só a forma, talvez; a textura não (CV-CUDA, nvdiffrast) | Sim, se rodasse | Sim (MIT + Apache + OpenRAIL++) |
| Step1X-3D | Não (24 GB, CUDA) | Forma + T | Sim (Apache + OpenRAIL++) |
| Direct3D-S2 / Sparc3D / PartCrafter | Não (torchsparse/CUDA) / sem código / CUDA | Só forma | MIT / – / MIT |
| UniTEX, NaTex, Paint3D, SyncMVD, TEXGen, MaterialAnything | Não (CUDA, pytorch3d, nvdiffrast) | Só textura | Apache / ? / Apache / ? / ? / ? |
| Unique3D, InstantMesh, CRM, LGM, Wonder3D, Era3D | Não (nvdiffrast etc.) | Forma + T, qualidade de 2024 | Em geral MIT/Apache (conferir pesos) |
| CharacterGen / StdGEN | Não (CUDA, xformers) | A-pose + T; sem rig; estilo anime | Código Apache; pesos sem licença clara / "pesquisa" |
| AniGen | Não (18 GB NVIDIA, spconv) | Forma + **rig** + skin | MIT com parte não comercial (treino) |
| SAM 3D Objects | Não (CUDA, splat) | Forma + T em splat | SAM License |
| Hunyuan3D 2.1 | Só a forma | – | Exclui UE, Reino Unido e Coreia (**descartado**) |

---

## 4. Recomendação

1. **Ficar no TRELLIS.2 nativo e consertar a causa, não trocar de IA.** Nenhuma alternativa aberta entrega forma +
   textura 360 + UV com qualidade parecida e roda nesta placa. As que chegam perto (Pixal3D, forks AMD) usam o mesmo
   VAE e têm o mesmo bug.
2. **Primeiro passo (pequeno, sem baixar nada):** rodar o teste de 30 s do #17401 na RX 9060 XT (`mm` com 524.289
   linhas e `bmm` com 65.537 lotes em fp32 e bf16, comparados com a CPU). Se errar, a causa está provada para a gfx1200.
   Conferir também se `expandable_segments` não está ligado no ambiente.
3. **Conserto:** aplicar a ideia do **PR #17405** (dividir as multiplicações grandes; só liga se o teste falhar). Dá
   para fazer de duas formas: (a) esperar o merge e atualizar o ComfyUI; (b) um nó próprio em
   `custom_nodes` que troca `F.linear`/`bmm`/`einsum` por versões em pedaços (como o nó do autor do #17401), sem mexer
   no código do ComfyUI. A prova é a mesma imagem a 1024 sair sem NaN (o aviso do `SaveGLB` some) e sem lascas.
   Isso também deve consertar o `DecimateMesh` que "estraga a malha" (quádricas depois do vértice 65.536).
4. **Prova de referência:** com o PR #17403 (`--cpu-vae` funcionando nos nós do TRELLIS.2), decodificar a textura na
   CPU e comparar com a GPU consertada.
5. **Não trocar o PyTorch do portátil agora:** a correção do hipBLASLt só está nas versões noturnas e o bug do `bmm`
   no Windows segue aberto.
6. **Para as costas e o rosto:** testar o **Pixal3D multivista** (nativo, MIT) com as vistas frente/lado/costas que
   o NanoBanana já faz pela regra 6, depois do conserto do item 3.
7. **Reserva:** o SF3D já instalado (forma + UV + textura, licença até US$ 1 mi/ano) para objetos simples se o
   TRELLIS.2 falhar. **Rig:** continua o `rig_ps1.py`; o AniGen é o único "tudo + rig" aberto e não cabe nem roda aqui.

Pela regra 1 do `CLAUDE.md`, o teste do item 2 é só medição, mas o nó/patch do item 3 é código novo e precisa do aval.

---

## 5. Se fosse uma RTX 5060 Ti 16 GB

Pergunta do usuário (02/11/2026): quais destas IAs rodariam se a placa fosse uma NVIDIA GeForce RTX 5060 Ti de 16 GB
(Blackwell, sm_120, CUDA 12.8+), no Windows 11 ou no WSL? Só pesquisa: nenhuma placa foi testada.

### 5.1 O que muda numa Blackwell de consumo (sm_120)

- **PyTorch:** só tem núcleos para sm_120 a partir do **2.7 com cu128**. Com roda cu126 ou mais antiga dá "no kernel
  image is available". Todo repositório que fixa torch 2.1–2.5 / cu118–cu124 precisa ser atualizado antes.
  [Fonte](https://localaimaster.com/blog/no-kernel-image-available-rtx-50) · [guia sm120](https://huggingface.co/datasets/witcheer/sm120-field-guide)
- **xformers:** já sai com rodas sm_120 (o instalador abaixo usa a 0.0.35). É o substituto de praxe da flash-attn.
  [Fonte](https://github.com/Creepybits/trellis2-blackwell-wsl)
- **flash-attn:** não há roda oficial para sm_120. Há rodas da comunidade (2.8.3 para Windows, CUDA 12.9, testada numa
  5070 Ti) ou compilação de horas. [Fonte](https://huggingface.co/White2Hand/flash-attention-v2.8.3-blackwell-windows)
- **spconv:** a roda oficial 2.3.8 (cu126) não traz núcleo sm_120. Roda pelo JIT do driver, com ~12 s de espera na
  primeira vez. Há rodas da comunidade cu128/cu130 com sm_120. [Fonte](https://github.com/fafraob/spconv-wheels)
- **nvdiffrast, pytorch3d, torchsparse, CuMesh, FlexGEMM, custom_rasterizer:** compilam com CUDA 12.8+ e
  `TORCH_CUDA_ARCH_LIST=12.0`. Há rodas da comunidade do nvdiffrast para sm_120 (feitas para a RTX PRO 6000). No
  Windows é mais trabalhoso (MSVC); **o WSL é o caminho mais testado**.
  [Fonte](https://huggingface.co/PixWizardry/AI_Trellis2-WHLs-RTX-PRO-6000)
- **O bug do GEMM da seção 1 não existe na NVIDIA:** ele é do rocBLAS/hipBLASLt.
- **Atenção à licença do nvdiffrast.** É a "Nvidia Source Code License (1-Way Commercial)": a seção 3.3 diz que o
  trabalho "only may be used or intended for use non-commercially", com exceção só para a própria NVIDIA. Ter uma
  placa NVIDIA **não muda isso**. Todo pipeline que usa o nvdiffrast para gerar o asset do jogo fica com **risco de
  licença** no uso comercial: TRELLIS.2 original, TRELLIS 1, MV-Adapter/TripoSG, Step1X, CRM, InstantMesh e Unique3D.
  O TRELLIS.2 **nativo** do ComfyUI não usa o nvdiffrast. [LICENSE](https://github.com/NVlabs/nvdiffrast/blob/main/LICENSE.txt)
- **Desempenho:** a 5060 Ti 16 GB e a RX 9060 XT 16 GB são da mesma faixa. A diferença real não está na força bruta:
  - na NVIDIA tudo fica na GPU (as operações de malha do `comfy-kitchen` só têm versão CUDA; no AMD caem para a CPU);
  - as extensões compiladas funcionam.

  Não há medida publicada do TRELLIS.2 numa 5060 Ti; os tempos abaixo são estimativas.

### 5.2 A tabela: RX 9060 XT × RTX 5060 Ti

Legenda: **Sim** = roda como está; **Ajustes** = roda trocando rodas, backend de atenção, resolução ou divisão em
etapas; **Não** = não roda ou não cabe em 16 GB.

| IA | RX 9060 XT (hoje) | RTX 5060 Ti 16 GB | Por quê (na 5060 Ti) | Tempo/qualidade esperados na 5060 Ti | Licença comercial? |
|---|---|---|---|---|---|
| **TRELLIS.2 nativo (ComfyUI)** | Sim, com o bug do GEMM acima de ~524 mil linhas | **Sim** | Sem extensões; as operações de malha do `comfy-kitchen` na GPU; sem o bug | 512 e 1024 com textura limpa; malha e UV mais rápidas que no AMD (hoje na CPU) | **Sim (MIT)** |
| **TRELLIS.2 original** (flash-attn, nvdiffrast, nvdiffrec, CuMesh, FlexGEMM, O-Voxel) | Só pelos forks, compilando | **Ajustes** | Pede 24 GB; numa 5090 o pico foi ~10 GB com `TRELLIS_LOW_VRAM=1`; flash-attn → `ATTN_BACKEND=xformers`; as extensões compilam com C++20 no WSL ([instalador](https://github.com/Creepybits/trellis2-blackwell-wsl)) | ~1 min por geração numa 5090; na 5060 Ti mais lento e no limite em 1024 | Modelo MIT, mas **nvdiffrast/nvdiffrec não comerciais** → risco |
| **Pixal3D** | Nativo: sim (mesmo bug) | Nativo: **Sim**; original: Ajustes | O original pede o natten compilado para 12.0 | Como o TRELLIS.2; a entrada multivista ajuda as costas | Sim (MIT) |
| TRELLIS (1) | Não | **Ajustes** | spconv cu128 da comunidade, xformers, kaolin e nvdiffrast compilados; ~16 GB, no limite | Pior que o 2 | MIT, mas nvdiffrast não comercial → risco |
| **SF3D / SPAR3D** | Sim (assado na CPU) | **Sim** | Extensões em CUDA; 6 / 7–10,5 GB | Segundos por objeto; costas fracas | Até US$ 1 mi/ano |
| **Hunyuan3D 2.1 Paint** | Não (custom_rasterizer) | **Ajustes** | A textura oficial pede 21 GB → separar forma e pintura em etapas e baixar o número/tamanho das vistas; o custom_rasterizer compila para sm_120 | Textura boa; sem relato numa placa de 16 GB | **Não serve:** exclui UE, Reino Unido e Coreia do Sul; teto de 1 mi de usuários (já descartado pelo usuário) |
| **TripoSG + MV-Adapter** | Só a forma, talvez | **Ajustes** | TripoSG 8 GB; MV-Adapter SDXL ~14 GB → rodar em etapas; o CV-CUDA tem roda para Linux (→ WSL); nvdiffrast | Forma boa; textura multivista boa | TripoSG MIT, MV-Adapter Apache, SDXL OpenRAIL++; **nvdiffrast não comercial** → risco |
| Step1X-3D | Não | **Não** (ou no limite) | ~24 GB declarados; textura SDXL + nvdiffrast | – | Apache + OpenRAIL++; nvdiffrast não comercial |
| Direct3D-S2 | Não | **Ajustes** (512) / Não (1024) | torchsparse compilado para 12.0; 10 GB a 512 e 24 GB a 1024 (o próprio repositório desaconselha a 512) | Só forma | MIT |
| UniTEX | Não | **Ajustes** (incerto) | Código de pesquisa CUDA; VRAM não publicada | Só textura | Apache (conferir o repositório canônico) |
| Paint3D | Não | **Ajustes** | pytorch3d + torch antigo → atualizar e compilar | Textura em UV sem luz; qualidade de 2024 | Código Apache; os dados têm licença própria |
| CharacterGen | Não | **Ajustes** | torch antigo (Python 3.9) → atualizar | A-pose, estilo anime/VRoid | Código Apache; pesos sem licença clara |
| StdGEN | Não | **Ajustes** | torch 2.1 cu118 + xformers 0.0.22 → atualizar para cu128 e um xformers novo | Corpo, roupa e cabelo separados; estilo anime | Código Apache; pesos "para pesquisa" → **não** |
| **UniRig** | Não (spconv) | **Ajustes** | spconv cu128 da comunidade; flash-attn → `sdpa`; ≥ 8 GB | Esqueleto + skin em segundos | Código MIT; os checkpoints seguem os termos dos dados de treino → conferir |
| Puppeteer | Não | **Ajustes** (trabalhoso) | Fixa torch 2.1.1 cu118, flash-attn 2.6.3 e pytorch3d → refazer o ambiente | Rig + animação guiada por vídeo | Apache-2.0 |
| AniGen | Não | **Não** (ou no limite) | Pede ≥ 18 GB NVIDIA; spconv, pytorch3d, nvdiffrast | Malha + rig | MIT com parte não comercial (treino); pesos sem licença escrita; nvdiffrast não comercial |
| WHAM / GVHMR | Não | **Ajustes** | pytorch3d (e, no WHAM, o DPVO/lietorch) compilados para 12.0 | Movimento de vídeo bom | **Não:** dependem do SMPL/SMPL-X, que não é comercial (ver `2026-11-02_ia_animacao_rig.md`) |
| MoMask | Não testado | **Sim** (com torch novo) | Modelo pequeno, sem extensões difíceis | Movimento por texto | Código MIT, mas treinado no HumanML3D (AMASS, não comercial) → **não** |
| Wan 2.2 5B | Provável pelo ComfyUI (não medido) | **Sim** | Um teste numa 5060 Ti 16 GB: pico ~15,5 GB, ~9 min por geração ([relato de 23/10/2026](https://tech-insider.org/?p=44797)); o ComfyUI descarrega o excesso para a RAM | ~9 min por clipe curto (relato único) | Apache-2.0 |
| RIFE | Sim | **Sim** | PyTorch puro e leve | Rápido | MIT |
| SAM 3D Objects | Não | **Ajustes** | CUDA; VRAM não publicada; sai em splat | – | SAM License |

### 5.3 O que mudaria no pipeline do projeto

1. **O caminho continuaria o mesmo:** TRELLIS.2 nativo → `assar_blender.py` → `rig_ps1.py` → `glb_para_ps1.py`. Os
   ganhos seriam estes:
   - a textura a 1024 e os personagens largos sairiam limpos, sem o patch do GEMM;
   - `DecimateMesh`, `RemeshMesh` e `UnwrapMesh` rodariam na GPU (hoje caem na CPU);
   - provavelmente não precisaria do `--fp32-vae` nem do cuidado com o `expandable_segments`.
2. **Abriria caminhos novos, quase todos com problema de licença:**
   - Hunyuan3D-Paint: exclui países;
   - MV-Adapter, Step1X e o TRELLIS.2 original: nvdiffrast não comercial;
   - StdGEN: pesos só para pesquisa;
   - WHAM, GVHMR e MoMask: SMPL e AMASS.

   Os que ficam livres e passariam a rodar:
   - o **UniRig** (rig por IA; a licença dos checkpoints ainda precisa ser conferida);
   - o **Puppeteer** (Apache, trabalhoso);
   - o **Direct3D-S2** a 512;
   - o **Paint3D**.
3. **Trocar a placa custaria reinstalar o ambiente:**
   - o ComfyUI portátil na versão NVIDIA (torch cu128/cu130);
   - o Python de `tools/ia`, refeito com CUDA no lugar do ROCm (`docs/IAS_AMD.md`);
   - as extensões do SF3D, recompiladas para a GPU;
   - os scripts que hoje forçam a CPU ou o fp32 por causa do AMD, revistos.

   O WSL é o lugar mais seguro para o que precisa compilar (spconv, pytorch3d, nvdiffrast).
4. **O que não mudaria:**
   - o rig do PS1 (11 peças) continua melhor no `rig_ps1.py`;
   - a imagem de origem segue a regra 7;
   - a redução para o PS1 continua no Blender;
   - 16 GB continuam sendo o limite: AniGen, Step1X e o Hunyuan-Paint completo não cabem do jeito oficial.
5. **Conclusão:** a 5060 Ti deixaria o TRELLIS.2 sem o defeito e mais rápido na malha, e liberaria o UniRig. Não
   traria uma IA "faz tudo" melhor com licença comercial limpa. **Na RX 9060 XT, o conserto do GEMM (seção 1.3) deve
   trazer a maior parte desse ganho sem trocar de placa.**
