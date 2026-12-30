# IA local para animação e rig de personagem (PS1/PS2)

Pesquisa feita em 02/11/2026. Só pesquisa: nada foi instalado, baixado ou mudado.

Máquina: RX 9060 XT (RDNA4, gfx1200) 16 GB, 32 GB de RAM, Windows 11, ComfyUI portátil AMD 0.43, PyTorch 2.9.1 + ROCm 7.2.1, Blender 5.0, WSL Ubuntu.
Contexto anterior: `pesquisa_ia_asset3d_completo.md` (TRELLIS.2 nativo; UniRig/Puppeteer presos ao CUDA; operações de malha do ComfyUI caem na CPU no ROCm).

---

## 0. As três notícias que mudam a conta

1. **A licença é o filtro mais duro, mais que a placa.** Quase todo modelo de pesquisa de movimento (MDM, MoMask, T2M-GPT, MotionGPT, MotionLCM, CondMDI) foi treinado no HumanML3D, que é feito do **AMASS**. A licença do AMASS é "pesquisa científica não comercial" e proíbe usar o conjunto para treinar redes "para uso comercial de qualquer tipo". Os de vídeo (WHAM, GVHMR, TRAM, 4DHumans, SMPLer-X) dependem do corpo **SMPL/SMPL-X**, cuja licença proíbe "produzir artefatos para fins comerciais" (a licença comercial é vendida pela Meshcapade, hoje da Epic; um dos valores visíveis é € 41.400/ano). O código ser MIT não resolve: os pesos e o corpo SMPL continuam não comerciais. Fontes: [licença AMASS](https://amass.is.tue.mpg.de/license.html) · [licença SMPL-X](https://smpl-x.is.tue.mpg.de/modellicense.html) · [licenças SMPL na Meshcapade](https://meshcapade.notion.site/The-SMPL-Model-Licenses-2144560e54388085af5eff111fcdf266).
2. **Há três caminhos com licença comercial e sem CUDA obrigatório:**
   - **Kimodo** (NVIDIA, 16/03/2026; v1.2 em 15/10/2026): texto → movimento **com quadros-chave, posições de mão/pé e trajetória**. Código Apache-2.0; pesos SOMA na **NVIDIA Open Model License** ("Models are commercially usable"); treinado em captura própria licenciada (Bones Rigplay), não no AMASS. Exporta BVH (esqueleto SOMA de 77 juntas). Pede só "PyTorch ≥ 2.0". Fontes: [repo](https://github.com/nv-tlabs/kimodo) · [instalação](https://research.nvidia.com/labs/sil/projects/kimodo/docs/getting_started/installation.html) · [NVIDIA Open Model License](https://www.nvidia.com/en-us/agreements/enterprise-software/nvidia-open-model-license/).
   - **SAM 3D Body** (Meta, 19/11/2025) **nativo no ComfyUI desde 23/08/2026** (PR #14370, "dependency free"): vídeo → corpo 3D quadro a quadro, com suavização temporal e **exportação BVH testada no Blender**. Usa o corpo **MHR (Apache-2.0)**, não o SMPL. Código e pesos na SAM License (uso comercial permitido; proíbe uso militar). Pesos bf16 e **INT8 ConvRot**, como o TRELLIS.2. Fontes: [notícia ComfyUI Wiki](https://comfyui-wiki.com/en/news/2026-08-23-sam-3d-body-native-comfyui) · [PR #14370](https://github.com/Comfy-Org/ComfyUI/pull/14370) · [repo Meta](https://github.com/facebookresearch/sam-3d-body) · [MHR Apache-2.0](https://github.com/facebookresearch/MHR).
   - **HY-Motion 1.0** (Tencent, 30/12/2025): texto → movimento de 1 bilhão de parâmetros (e Lite de 0,46 B). Licença própria comercial, **mas não vale na UE, no Reino Unido nem na Coreia do Sul**, pede licença acima de 1 milhão de usuários/mês e proíbe usar as saídas para treinar outra IA. Fontes: [HF](https://huggingface.co/tencent/HY-Motion-1.0) · [LICENSE](https://huggingface.co/tencent/HY-Motion-1.0/blob/main/LICENSE.txt).
3. **O PS1 dele não precisa de IA de rig.** Com 11 peças rígidas, "pesos" não existem: cada triângulo pertence a um osso, que é o que o `tools/asset3d/rig_ps1.py` já faz. A IA de rig só faria sentido para o skin do PS2, e nenhuma das abertas tem prova no AMD.

---

## 1. Texto → movimento

| Modelo | O que faz | VRAM | O que quebra no AMD | Relato AMD/Win/CPU | Licença (comercial?) | ComfyUI / Blender |
|---|---|---|---|---|---|---|
| **Kimodo** (NVIDIA, mar–out/2026) | Texto + restrições (pose-chave em quadros, mão/pé, caminho 2D, waypoints). Esqueletos SOMA 77, Unitree G1, SMPL-X | ≈ 17 GB tudo na GPU; **< 3 GB com `TEXT_ENCODER_DEVICE=cpu`**; codificador quantizado NF4 ≈ 5 GB, int8 ≈ 8 GB | Só PyTorch ≥ 2.0 declarado. O NF4 usa bitsandbytes (fraco no ROCm/Windows): melhor pôr o texto na CPU. Módulo C++ `motion_correction` opcional. FBX pelo `fbxsdkpy` (Autodesk, sem redistribuição) | Nenhum relato de AMD. Desenvolvido e testado em Linux | Código Apache-2.0; **pesos SOMA: NVIDIA Open Model (comercial sim)**; pesos SMPL-X: NVIDIA R&D (não). O codificador é o **Llama-3-8B-Instruct** (licença Llama 3, comercial até 700 M usuários; acesso por pedido no HF) | [ComfyUI-Kimodo](https://github.com/jtydhr88/ComfyUI-Kimodo) (Apache; BVH só SOMA; FBX para Mixamo) · [blender-kimodo-motion](https://github.com/Xingxun7777/blender-kimodo-motion) (MIT, Blender 5.0.1+, mas o instalador usa PyTorch **cu128** = NVIDIA) |
| **HY-Motion 1.0 / Lite** (Tencent, 30/12/2025) | Texto → movimento no esqueleto SMPL-H de 22 juntas (sem mãos). Treinado em 3.000 h (vídeo processado com GVHMR + ~500 h de captura + animação de jogo) | Oficial: 26 GB (Lite 24 GB). No nó do ComfyUI: ≈ 8 GB (Lite ≈ 4 GB) + codificador Qwen3-8B (16 GB cheio; 4–5 GB em GGUF Q4/AWQ; pode ir para a CPU) | Não pede flash-attn nem pytorch3d no README. AWQ e bnb-4bit são caminhos CUDA; usar GGUF ou CPU. FBX pede `fbxsdkpy` | Nenhum relato de AMD | **Tencent HY-Motion 1.0 Community**: comercial sim, **fora da UE/Reino Unido/Coreia do Sul**, até 1 M usuários/mês, sem treinar outra IA com as saídas | [ComfyUI-HY-Motion1](https://github.com/jtydhr88/ComfyUI-HY-Motion1) (GLB, NPZ, FBX; retarget só para Mixamo) · [ComfyUI-HyMotion](https://www.runcomfy.com/comfyui-nodes/ComfyUI-HyMotion) |
| **MotionBricks** (NVIDIA, SIGGRAPH 2026) | Movimento em tempo real (30 Hz) entre 4 poses recentes e até 4 poses-alvo; é mais "motor de jogo" que gerador de clipe | não informada (testado numa RTX 4090) | **TensorRT (NVIDIA)**; há ONNX, sem guia | não | Código Apache; modelo NVIDIA Open Model (comercial sim); clipes de exemplo só para avaliação | – ([repo](https://github.com/NVlabs/motionbricks)) |
| **MoMask** (CVPR 2024) | Texto → movimento (tokens mascarados), bom resultado no HumanML3D | baixa (≈ poucos GB) | pytorch3d, SMPL | sem relato | Código MIT, **mas** pesos treinados no HumanML3D/AMASS e corpo SMPL → **não comercial na prática** ([repo](https://github.com/EricGuo5513/momask-codes)) | – |
| **MDM**, **MotionDiffuse**, **ReMoDiffuse**, **MotionGPT**, **T2M-GPT** (2022–2023) | Clássicos de pesquisa | baixa | SMPL, pytorch3d em partes | sem relato | Códigos MIT/Apache; **mesmo problema AMASS/SMPL** | [ComfyUI-MotionDiff](https://github.com/Fannovel16/ComfyUI-MotionDiff) — **arquivado em 17/03/2025** |
| **MotionLCM / V2** (ECCV 2024; V2 em 12/12/2024) | Texto → movimento em ~30 ms, com ControlNet de movimento | baixa | SMPL | sem relato | **"Non-commercial Scientific Research"** ([repo](https://github.com/Dai-Wenxun/MotionLCM)) | – |
| **Motion Anything** (arXiv mar/2025) | Texto/música → movimento | – | – | – | **sem código publicado achado** (o repo "motion-anything" no GitHub é outra coisa, animação web) | – |
| **MotionGPT3**, **OpenT2M/MonoFrill** (mar/2026) | Pesquisa recente | – | – | – | licença e pesos não confirmados | – |
| Fechados (só para citar): DeepMotion SayMotion, QuickMagic, Cinevva | Nuvem | – | – | – | pagos | – |

**Leitura:** para jogo comercial, só **Kimodo (SOMA)** e **HY-Motion** passam na licença. O Kimodo tem a vantagem extra de aceitar **poses-chave**, o que serve para loops e transições (seção 5).

---

## 2. Vídeo → movimento (captura por uma câmera)

| Modelo | O que faz | VRAM | O que quebra no AMD | Relato AMD | Licença | ComfyUI / Blender |
|---|---|---|---|---|---|---|
| **SAM 3D Body** (Meta, 19/11/2025; nativo no ComfyUI 23/08/2026) | Corpo + pés + mãos por quadro, corpo MHR; suavização temporal; rastreio SAM3.1 para várias pessoas; rosto por blendshapes do MediaPipe; câmera pelo MoGe. **GLB e BVH** | não publicada; há INT8 ConvRot; reduzir `batch_size` se ficar lento | **nenhuma** (implementação nativa só PyTorch) | sem relato de AMD; relatos de corpo deslizando, pessoa "partida em dois" e figura parada na origem (usar `camera_translation` absoluto) | SAM License (comercial sim, sem uso militar) + **MHR Apache-2.0** | **Nativo** (`SAM3DBody_Loader/Predict/Smooth/Render/FaceExpression`) |
| **GVHMR** (SIGGRAPH Asia 2024 / TPAMI 2026) | Vídeo → SMPL/SMPL-X no mundo (gravidade certa), melhor que WHAM nos testes | não informada | ViTPose, DPVO (desligado por padrão desde 08/03/2025), SMPL | sem relato | **Só educação/pesquisa sem fins lucrativos** ([LICENSE](https://raw.githubusercontent.com/zju3dv/GVHMR/main/LICENSE)) | [ComfyUI-MotionCapture](https://github.com/PozzettiAndrea/ComfyUI-MotionCapture) (GPL-3.0, exporta BVH; sem nota de AMD) |
| **WHAM** (CVPR 2024) | Vídeo → SMPL no mundo | ≈ médio | DPVO (CUDA), SMPL | sem relato (blog japonês: instalar no Windows/CUDA já foi difícil) | Código **MIT**, mas SMPL + pesos de dados não comerciais | – |
| **TRAM** (ECCV 2024) | Vídeo → SMPL com câmera por SLAM | alto | **DROID-SLAM (CUDA)**, SMPL | sem relato | Código **MIT**, mas SMPL | – |
| **4DHumans / HMR2** (2023) | Malha SMPL por quadro + rastreio | médio | detectron2, pytorch3d, SMPL | sem relato | Código MIT; SMPL não comercial | dentro do ComfyUI-MotionDiff (arquivado) |
| **SMPLer-X** (2023) | Corpo inteiro SMPL-X | médio-alto | mmcv, SMPL-X | sem relato | S-Lab (não comercial) + SMPL-X | – |
| **MotionBERT** (2023) | Ergue esqueleto 2D para 3D | baixa | pouco (PyTorch) | sem relato | Apache-2.0 (os pesos usam Human3.6M, de licença acadêmica: conferir) | – |
| **FreeMoCap** | Várias câmeras, triangulação; o projeto já tem a ponte | CPU | – | roda na CPU | **AGPL** (há licença comercial à parte). Usar só como ferramenta separada, sem embutir o código na engine | addon Blender próprio |
| **MediaPipe Pose** (o que o projeto já usa) | 33 pontos 3D em metros, origem no quadril; filtro de tremor embutido | CPU/celular | nenhuma | roda em qualquer lugar | **Apache-2.0** | – |

**Comparando com o MediaPipe:** não achei estudo que meça MediaPipe contra WHAM/GVHMR no mesmo teste. O que se sabe: o MediaPipe dá pontos, não rotações, treme (recomendam filtro Butterworth 6–10 Hz ou One Euro) e tem relato de corpo inclinado nos "world landmarks". O SAM 3D Body dá **rotações de um corpo com ossos**, mãos e pés, e já sai em BVH, com licença comercial. Para 11 ossos a 15 poses/s, o ganho real dele é a **torção dos membros e o tronco**, que o MediaPipe só deduz. Fontes: [MediaPipe Pose](https://github.com/google-ai-edge/mediapipe/blob/master/docs/solutions/pose.md) · [WHAM](https://arxiv.org/pdf/2312.07531) · [OnlineHMR (tabela com WHAM e GVHMR), mar/2026](https://arxiv.org/pdf/2603.17355).

---

## 3. Rig automático (esqueleto + pesos)

| Modelo | Entrega | VRAM | O que quebra no AMD | Licença | Nota |
|---|---|---|---|---|---|
| **UniRig** (VAST, 2025) | esqueleto + pesos | ≥ 8 GB | spconv, torch_scatter/cluster, flash-attn | MIT | sem relato de AMD (pesquisa anterior) |
| **Puppeteer** (ByteDance, 2025) | esqueleto + pesos + animação guiada por vídeo | – | torch 2.1.1 cu118, flash-attn, pytorch3d | Apache-2.0 | sem relato de AMD |
| **MagicArticulate** (ByteDance, CVPR 2025) | **só esqueleto** (autorregressivo) | **4,6 GB**, 1–2 s | torch cu118, flash-attn 2.6.3 | Apache-2.0 ([repo](https://github.com/Seed3D/MagicArticulate)) | trocar flash-attn por SDPA é possível em teoria, não provado |
| **Make-It-Animatable** (CVPR 2025) | esqueleto humanoide + pesos, aceita pose qualquer | não informada | `requirements.txt` não mostrado; FBX2glTF; Blender para treino | **MIT** ([repo](https://github.com/jasongzy/Make-It-Animatable)) | treinado com personagens Mixamo; candidato a testar no PS2 se as dependências forem só PyTorch (não confirmado) |
| **RigNet** (2020) | esqueleto + pesos | – | torch-geometric (CUDA) | GPL-3.0 | antigo, inferior aos novos |
| **RigAnything** (2025) | esqueleto | – | CUDA | **sem licença publicada** | não usar |
| **SkinTokens** | pesos | ≈ 4 GB | Blender 4 no PATH | conferir | sem relato AMD |
| **Rigify** (Blender) | esqueleto de controle + pesos automáticos (calor) | CPU | – | GPL (a saída é sua) | já está no Blender 5.0 |
| **AccuRIG / ActorCore** (Reallusion) | rig automático | – | – | **fechado, grátis**; conferir a EULA para uso da saída | só citar |

**Esqueletos e licença:** SMPL/SMPL-X/SMPL-H = não comercial sem pagar. **MHR** (Meta) = Apache-2.0. **SOMA** (NVIDIA, do Kimodo) = vem com os pesos NVIDIA Open Model. **MakeHuman** (que o projeto já usa) = a saída do MakeHuman é CC0. Mixamo = os personagens/animações têm termos da Adobe; não servem de base para distribuir esqueleto próprio.

**Conclusão para o projeto:**
- **PS1 (11 peças rígidas):** não precisa de IA. O `rig_ps1.py` corta a malha em A-pose por osso; o que falta é só animação.
- **PS2 (skin VU1):** o caminho seguro continua sendo o esqueleto do MakeHuman + pesos automáticos do Blender (calor) ou a transferência de pesos do corpo do MakeHuman para a roupa (`Data Transfer` do Blender). IA de rig só depois de alguém provar UniRig/Make-It-Animatable no ROCm.

---

## 4. Retarget e limpeza (BVH/SMPL/SOMA/MHR → 11 ossos)

- **Script próprio (recomendado):** para 11 ossos, o retarget é uma tabela de 11 linhas. Ler o BVH, calcular a rotação **global** de cada osso de origem, achar a diferença para a pose de descanso (A-pose do personagem) e gravar a rotação **local** no osso de destino. Juntar ossos (ex.: SOMA tem coluna em vários segmentos → somar no "tronco"; mãos e dedos descartados). Raiz: só a altura e o avanço, ou "no lugar" (in-place) para o jogo mover. Tudo em Python/numpy na CPU, sem IA, e encaixa no conversor que o projeto já usa para o MediaPipe.
- **Blender 5.0:** importador BVH nativo; restrição "Copy Rotation" por osso + "Bake Action" faz o mesmo à mão.
- **Rokoko Retargeting addon:** grátis, na plataforma de extensões do Blender, mas pede conta Rokoko e o mapeamento é manual a cada clipe; atrasa nas versões novas do Blender. Fontes: [guia Rokoko](https://rokoko.com/insights/ace-retargeting-in-blender-with-this-simple-workflow-i-the-ultimate-retargeting-guide) · [guia 2026 de addons](https://mocaponline.com/blogs/mocap-news/blender-animation-addons-guide).
- **Limpeza:** filtro One Euro ou Butterworth (6–10 Hz) nas rotações (em quaternion, com slerp); travar o pé quando ele tocar o chão (o Kimodo já devolve "foot contacts" no NPZ); fechar o loop igualando a primeira e a última pose.

---

## 5. Interpolação, transições e loops (in-betweening)

| Opção | Licença | Serve? |
|---|---|---|
| **Kimodo com poses-chave** (`constraints_json`: pose do corpo inteiro em quadros escolhidos) | comercial sim | **Sim**: dá a pose inicial e final iguais para um loop, ou a última pose de um clipe e a primeira do outro para uma transição |
| **MotionBricks** | comercial sim | feito para isso, mas preso ao TensorRT (NVIDIA) |
| **CondMDI** (2024) | código não confirmado; treinado no HumanML3D → não comercial | não |
| **RMI / LaFAN1** (Ubisoft) | o LaFAN1 é **CC BY-NC-ND** (não comercial) | não |
| **Interpolação clássica (slerp)** | sua | **Sim, e basta para o PS1**: a 15 poses/s, o próprio console já interpola entre poses; uma transição curta (4–6 poses) por slerp com curva suave resolve |

---

## 6. Roda na RX 9060 XT 16 GB?

| Ferramenta | Roda? | Por quê |
|---|---|---|
| **SAM 3D Body (nativo ComfyUI)** | **Sim, provável** (medir) | só PyTorch, INT8 disponível; falta medir VRAM e conferir se a versão 0.43 dele já traz os nós |
| **Kimodo (SOMA)** | **Com ajustes** | PyTorch puro; codificador Llama-3-8B **na CPU** (< 3 GB na GPU; precisa de ~16 GB de RAM em bf16, cabe nos 32 GB); sem bitsandbytes; sem relato AMD; Linux é o testado → tentar no Windows, e no WSL se travar |
| **HY-Motion Lite / 1.0 (nó ComfyUI)** | **Com ajustes** | 4–8 GB + Qwen3-8B em GGUF Q4 (~5 GB) ou na CPU; sem relato AMD; licença com recorte de território |
| MotionBricks | Não | TensorRT |
| MoMask, MDM, T2M-GPT, MotionGPT, MotionLCM | Rodariam (são leves), **mas não servem** | licença AMASS/SMPL não comercial |
| GVHMR, WHAM, TRAM, 4DHumans, SMPLer-X | Não (por licença) / difícil (DPVO, DROID-SLAM, pytorch3d) | SMPL não comercial; GVHMR só pesquisa |
| MediaPipe Pose | **Sim (CPU)** | já roda no projeto |
| FreeMoCap | Sim (CPU) | AGPL: só como programa separado |
| UniRig, Puppeteer | Não (por ora) | spconv, flash-attn, pytorch3d |
| MagicArticulate | Talvez | 4,6 GB, mas flash-attn e torch cu118 |
| Make-It-Animatable | Não confirmado | dependências não publicadas na página |
| Blender (BVH, Rigify, pesos, retarget, pano) | **Sim (CPU)** | já instalado |

---

## 7. Pipeline local proposto

### 7.1 Etapas

```
A) GRAVAÇÃO (celular)                      B) TEXTO
   vídeo 30 fps, corpo inteiro                prompt curto (< 30 palavras), 1–5 s
        |                                         |
   [GPU] ComfyUI: SAM3DBody_Predict          [GPU+CPU] Kimodo SOMA (texto na CPU)
         + SAM3DBody_Smooth -> BVH (MHR)          + poses-chave (loop/transição) -> BVH SOMA
   (alternativa sem GPU: MediaPipe, o atual)  (alternativa: HY-Motion Lite fora da UE)
        |                                         |
        +-------------------+---------------------+
                            |
   POST /free {"unload_models":true,"free_memory":true}   <- solta a VRAM
                            |
   [CPU] retarget próprio: BVH -> 11 ossos (tabela de mapeamento, pose de descanso A-pose)
   [CPU] limpeza: One Euro/Butterworth, pé travado, raiz in-place, loop fechado
   [CPU] reamostragem: 30 fps -> 15 poses/s (PS1) | 30 ou 60 (PS2)
                            |
        +-------------------+-------------------+
        |                                       |
   PS1: clipe rígido (conversor atual)      PS2: retarget para o esqueleto do MakeHuman
        -> .CHR/.SKEL32, conta bytes            (mais ossos) -> skin VU1
        |                                       |
   [CPU] Blender: conferir no personagem; gate do projeto
```

### 7.2 GPU, CPU e WSL

- **GPU:** só a etapa de IA (SAM 3D Body ou Kimodo/HY-Motion), **uma por vez**, cada uma num grafo/processo próprio que grava o BVH no disco. Entre uma e outra, `POST /free` no ComfyUI; se o Kimodo rodar fora do ComfyUI, rodar como processo separado que termina (a VRAM volta ao fechar).
- **CPU:** codificador de texto (Llama-3-8B ou Qwen3-8B), retarget, filtros, reamostragem, Blender. O MediaPipe atual fica como alternativa sem GPU.
- **WSL:** só se o Kimodo não instalar no Windows (ele foi testado em Linux). Não há prova de ROCm da RX 9060 XT dentro do WSL nesta pesquisa: tratar o WSL como caminho de CPU.
- **Flags do ComfyUI (da pesquisa anterior):** `--reserve-vram 1.5`; se faltar memória, `--lowvram`; `AMD_SERIALIZE_KERNEL=3` para achar a linha que falha.

### 7.3 Caber nos 78 KB (PS1)

A ~2,6 KB por segundo de clipe (15 poses/s, 11 ossos), 78 KB dão **no máximo ~30 s de clipe no total**, se todo o espaço fosse só de animação. Exemplo de orçamento por personagem principal, com clipes curtos em loop:

| Clipe | Duração | Tamanho |
|---|---|---|
| parado (loop) | 2,0 s | 5,2 KB |
| andar (1 ciclo) | 1,0 s | 2,6 KB |
| correr (1 ciclo) | 0,8 s | 2,1 KB |
| ataque/ação | 1,0 s | 2,6 KB |
| levar dano | 0,5 s | 1,3 KB |
| morrer | 1,5 s | 3,9 KB |
| **total** | **6,8 s** | **≈ 17,7 KB** |

Com isso cabem ~4 personagens assim nos 78 KB (se as malhas não estiverem nessa mesma conta; se estiverem, descontar antes). Para economizar: ciclos de andar/correr com **um** ciclo só; inimigos menores com 3–4 clipes; reaproveitar o mesmo clipe entre personagens do mesmo tamanho (os 11 ossos são iguais); transições pela interpolação do próprio console, não por clipe extra. A IA não muda esse tamanho: o custo é por segundo, então o trabalho é **cortar o clipe no ciclo certo**.

**PS2:** sem esse limite apertado; reamostrar a 30 poses/s e usar mais ossos (os do MakeHuman), mantendo o mesmo retarget com outra tabela.

### 7.4 Pano e cabelo

Não há IA local madura para isso. No PS1 não existe pano (peças rígidas): o casaco ou cabelo vira parte da peça do tronco/cabeça. No PS2, simular no Blender (Cloth/física de ossos) e **assar** em 1–3 ossos extras por saia/cabelo, que entram no clipe como ossos comuns.

---

## 8. Recomendação: o que testar primeiro

1. **SAM 3D Body nativo no ComfyUI** (primeiro, por ser o mais barato): conferir se os nós já existem na 0.43 dele, baixar o checkpoint **INT8** da Comfy-Org, rodar um vídeo do celular de 3–5 s (andar, uma pessoa só), exportar o BVH, medir VRAM e tempo e comparar com o clipe que o MediaPipe atual gera do mesmo vídeo. Licença comercial (SAM License + MHR Apache), sem SMPL, sem extensão CUDA.
2. **Retarget próprio BVH → 11 ossos** (script de CPU), que serve para os dois caminhos (vídeo e texto). Sem ele, nenhuma IA vira clipe do PS1.
3. **Kimodo SOMA** com o codificador na CPU, para clipes de texto e loops com pose-chave. Se não instalar no Windows, tentar no WSL. Pedir acesso ao Llama-3-8B no HF.
4. **HY-Motion Lite** só como plano B de texto, e só se o jogo não for vendido na UE, no Reino Unido e na Coreia do Sul (uma venda mundial inclui esses países, então na prática **evitar**).
5. **Não testar:** MoMask/MDM/MotionLCM/GVHMR/WHAM/TRAM (licença), MotionBricks (TensorRT), UniRig/Puppeteer (CUDA). IA de rig: nenhuma por ora; o PS1 não precisa e o PS2 segue com o MakeHuman.

Pela regra 1 do `CLAUDE.md`, baixar pesos e montar esses grafos é trabalho novo e precisa do aval do usuário. A VRAM do SAM 3D Body e do Kimodo no AMD **não foi publicada por ninguém**: tem de ser medida na máquina dele.

### Pontos não confirmados nesta pesquisa
- VRAM do SAM 3D Body; se a 0.43 do ComfyUI dele já tem os nós (o PR é de 23/08/2026, depois da 0.34).
- Qualquer relato de Kimodo ou HY-Motion em placa AMD.
- As dependências exatas do Make-It-Animatable e a licença do CondMDI.
- A licença da AccuRIG para a saída.
- Se usar saída de modelo treinado com dados do GVHMR (caso do HY-Motion) traz algum risco: a licença da Tencent cobre as saídas, mas vale registrar.
