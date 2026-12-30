# tools/asset3d — o asset 3D pelo Hunyuan3D e pelo NanoBanana (regras 6 e 7 do CLAUDE.md)

O fluxo que transforma uma imagem num modelo low-poly texturizado para o PS1, na placa AMD (RX 9060 XT, ROCm), sem CUDA.
Quem conduz é o agente: o ComfyUI pela API e o NanoBanana pelos agy do Docker (agent-bridge). O plano de uso no Hollow
Creek está em `docs/jogos/HOLLOW_ATO1_PLANO.md`, seção 5.2.

## Onde roda

- **ComfyUI portátil AMD:** `<COMFYUI_PORTABLE_DIR>`. O Python fica em `python_embeded`, e o modelo
  `hunyuan_3d_v2.1.safetensors` em `models/checkpoints`. Iniciar:
  `python_embeded/python.exe -s ComfyUI/main.py --windows-standalone-build --listen 127.0.0.1 --port 8188 --disable-auto-launch`
- **Nó próprio `comfyui_psx_projecao`:** a cópia de referência fica aqui. Para instalar, copie a pasta para
  `ComfyUI/custom_nodes/` e reinicie o ComfyUI.
- **Blender 5.0:** `C:\Program Files\Blender Foundation\Blender 5.0\blender.exe`, em segundo plano.

## O caminho atual (02/11): TRELLIS.2

1. **A imagem de origem** (regra 7: A-pose, mãos vazias, fundo branco), pelo NanoBanana ou pelo FLUX local. Depois, o
   fundo vira **preto** e a figura é recortada, num quadrado de 1024 (o TRELLIS.2 lê o fundo branco como parte do
   objeto). Copie para `ComfyUI/input/`.
2. **A forma e a cor**, numa rodada só: `python_embeded/python.exe tools/asset3d/trellis2.py <imagem> <prefixo>`. Sai
   `output/3d/<prefixo>_cor_*.glb`, a malha alta com a cor do voxel nos vértices. Medido: ~46 a 90 s e ~11 GB de pico.
   O workflow fica salvo em `workflows/trellis2_alta_cor.api.json`.
3. **A malha de PS1, a UV e a textura:**
   `blender -b --factory-startup --python tools/asset3d/assar_blender.py -- <alta_cor.glb> <saida.glb> 800 512`. O Remesh
   e o Decimate simétrico, o Smart UV e a cor assada no Cycles na CPU; ~6 s.
4. **Personagem:** `python tools/asset3d/rig_iterar.py <saida.glb> <base.json> <pasta> --nome ... --altura ...
   --textura ...` (o rig de 11 peças e a conversão para o PS1).

O caminho abaixo (Hunyuan3D + vistas pintadas pelo NanoBanana + projeção) ficou como histórico e alternativa: o
Hunyuan3D saiu em 02/11 (a textura dele pede CUDA, e a licença exclui a UE, o Reino Unido e a Coreia do Sul).

## O comando único (16/11, o AS1)

```
python tools/asset3d/compilar.py <malha_do_trellis.glb> --alvo ps2 --perfil pontomorto_tom --saida <pasta> --nome tom
python tools/asset3d/compilar.py --relatorio <asset.glb> --perfil pontomorto_tom
python tools/asset3d/compilar.py --perfis
```

Roda o rig do perfil (`perfis_asset.json`) no Blender, reduz a textura de dentro do GLB para 256 cores sem pontilhado e
escreve o relatório lido do arquivo final (os triângulos, os ossos, os clipes, a textura), com cada limite aprovado ou
reprovado.

O alvo `ps1` (o AS3, 16/11) sai da mesma fonte: `--alvo ps1` (ou `duplo`, o PS2 e o PS1) com o bloco `ps1` do
perfil (o esqueleto base, a altura, os triângulos do assado, a textura de 64 ou 128 em 4 ou 8 bits). Roda o
`assar_blender.py`, o `rig_iterar.py` (o `rig_ps1.py` e o `tools/glb_para_ps1.py`) e escreve o relatório lido do
`.ps1char.json` e da TIM, na pasta `<saida>/<nome>_ps1/` com a folha das poses; a abertura nas juntas acima da nota
do `rig_iterar` sai como AVISO (olhar a folha), não reprova.

## As etapas do caminho antigo (Hunyuan3D)

| # | O que | Como |
|---|---|---|
| 1 | Imagem de origem (A-pose, mãos vazias, fundo branco: regra 7) | NanoBanana pelo agy, com o bloco de estilo de `docs/jogos/HOLLOW_LINGUAGEM_VISUAL.md`; copiar para `ComfyUI/input/` |
| 2 | Forma | `python conduz_comfy.py forma <imagem> 0 <prefixo>`: `output/3d/<prefixo>_crua.glb` (~90 s, 8 GB de VRAM) |
| 3 | Malha low-poly fechada | `blender -b --factory-startup --python reduzir_blender.py -- <crua.glb> <saida.glb> <triângulos>`: Remesh por voxels de 6 mm (a malha do VoxelToMesh vem com milhares de arestas não-manifold) e Decimate Collapse simétrico em X. Conferir com `diag_malha.py` (0 bordas abertas, 0 não-manifold) |
| 4 | UV e vistas-guia | Copiar a malha para `ComfyUI/input/3d/` e rodar `python conduz_comfy.py malha_guia 3d/<malha.glb> 0 <prefixo>`: a grade 2×2 do corpo e a da cabeça em `output/psx/` |
| 5 | Pintura | NanoBanana pinta por cima de cada grade (a grade, a imagem de origem e a folha de conceito como referências). Conferir: `python conferir_contorno.py <guia.png> <pintada.png>` (IoU ≥ 0,85 por quadro e maior que o do espelho) |
| 6 | Projeção | `python conduz_comfy.py malha_textura 3d/<malha.glb> 0 <prefixo> <grade_pintada> 512 [<grade_cabeca_pintada>]`: a textura (512, para conferir) e o .glb texturizado |
| 7 | Fotos | `blender -b --factory-startup --python fotos_glb.py -- <in.glb> <out.png> [textura] [cabeca]`: 4 vistas ortográficas numa folha só |
| 8 | Rig e PS1 | Personagem: `rig_ps1.py` (o esqueleto rígido de 11 peças da engine) e depois `tools/glb_para_ps1.py` |

## O nó comfyui_psx_projecao

- **`PSXVistasGuia`:** câmeras ortográficas em volta do eixo Y (frente em +Z). Saídas: as vistas cinza, as silhuetas,
  a grade 2×2 e o `camera_json`. O `foco` "cabeca" enquadra só os 15% de cima da altura.
- **`PSXProjetarVistas`:** projeta as vistas pintadas na UV. O z-buffer roda em numpy, na CPU. O peso de cada vista é
  cos^nitidez × visível × pintado (sem o fundo e sem 3 px da borda). As vistas de perto (`vistas_extra`) pesam
  `peso_extra` vezes mais, e o peso cai a zero nos 15% da borda do quadro, para não deixar costura. Os texels que
  nenhuma câmera vê são preenchidos pela vizinhança.
- **`PSXCarregarArquivo3D`:** carrega um .glb salvo em `input/`. No ROCm, a mesma semente não repete a mesma forma, por
  isso a forma aprovada é sempre salva e carregada dali.
- **Prova:** `python_embeded/python.exe tools/asset3d/prova_projecao.py`, também no gate `pytools`
  (`test_asset3d_projecao.py`). As vistas pintadas com a cor igual à posição 3D têm de voltar com erro médio < 0,02.

## Cuidados conhecidos (AMD)

- O `DecimateMesh` no modo qem dá erro HIP (`torch.linalg.solve`). Por isso a redução é feita no Blender.
- O `DynamicCombo` vai achatado na API: `"placement_mode": "midpoint"`, e as subentradas como `"campo.sub": valor`.
- A textura do Hunyuan3D-Paint não roda, porque o rasterizador dela exige CUDA. É por isso que este fluxo usa a pintura
  pelo NanoBanana e a projeção própria.
- **Defeito de cor vindo da pintura:** é corrigido na grade antes de projetar, recolorindo a área. Exemplo de 02/11: o V
  da camisa estampado no pescoço da Claire.
