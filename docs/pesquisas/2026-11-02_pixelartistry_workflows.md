# Os workflows do PixelArtistry (Watertight Meshes): a análise (02/11/2026)

**O que é:** github.com/pixelartistry/PixelArtistry-Watertight-Meshes (94 estrelas, última mudança em 30/09/2026).
- 4 workflows de ComfyUI, mais um instalador `.bat` para Windows.
- **Licença:** o instalador e os workflows são MIT. Os nós que eles baixam são GPL-3.0 ou MIT.
- **Pedido pelo autor:** NVIDIA RTX 20 ou mais nova, PyTorch 2.8 + CUDA 12.8, o pacote ComfyUI-Trellis2 do visualbruno
  (CuMesh e O-Voxel, compilados para CUDA) e o Blender.
- **Lido sem rodar nada:** os arquivos foram baixados para leitura, fora do repositório; o `.bat` não foi executado.

## Os 4 workflows

| Workflow | O que faz | Os nós principais (configuração) |
|---|---|---|
| 01 Imagem → malha fechada | Para impressão 3D | TRELLIS.2 ou Pixal3D: forma subida para 1536 (`Trellis2UpsampleStage`), `MeshReconstructWithQuad` (1536), `WTiVoNativeMeshToMesh` (fechar a malha: 1536, 12 milhões de pontos), `LODTailorTheMeshTrimmer` (reduzir pelo Blender a 6 milhões), `WTiVoFastMergeByDistance`, `MemoryCleaner` entre as etapas |
| 01b A mesma em 2K | Mais detalhe | Forma subida para 2048, 25 milhões de pontos, 24 passos, cfg 6. O Quad Reconstruct fica desligado (com ele a malha passava de 85 milhões de faces) |
| 02 Imagem → asset de jogo | Alta texturizada + baixa assada | O 01 mais a textura: `UnwrapMesh` (1536) e `BakeTextureFromVoxel` (**4096**) na alta; o `LODTailorTheMeshTrimmer` desce para **30 mil** faces; `PaintMesh`; `UnwrapMesh`; `LODTailorBakeForger` (o Blender assa, da alta para a baixa, os mapas de PBR em 4096: cor, normal, AO, rugosidade, metal); `FastMergeByDistance` "TEXTURE_SAFE" |
| 03 A sua malha → asset de jogo | Texturiza uma malha feita por outro meio | `Trellis2MeshEncoder` (codifica a malha pronta para o TRELLIS.2, com o codificador de forma `shape_enc_next_dc_f16c32_fp16`) → a etapa de textura do TRELLIS.2 → o mesmo assado do 02 |

## O que roda na RX 9060 XT (AMD)

| Peça | Roda? | Por quê |
|---|---|---|
| TRELLIS.2 / Pixal3D nativos, `UnwrapMesh`, `BakeTextureFromVoxel`, `PaintMesh` | Sim | Já rodam aqui. O bug do ROCm na textura (`docs/pesquisas/2026-11-02_alternativas_trellis2.md`) também vale para eles |
| `WTiVoNativeMeshToMesh` (fechar a malha) | **Não** | Extensões `.pyd` pré-compiladas para CUDA 12.8 (o corte por grafo é em CUDA) |
| `CuMeshGeometryDecimate`, O-Voxel e CuMesh do visualbruno | **Não** | CUDA |
| `Trellis2MeshEncoder` (o workflow 03) | **Não, por enquanto** | Pede o O-Voxel compilado (CUDA) |
| `LODTailorTheMeshTrimmer` e `LODTailorBakeForger` | **Sim, em tese** | Rodam o Blender em segundo plano (CPU, ou a GPU que o Cycles achar). São GPL-3.0: usar como ferramenta não passa a GPL para os assets, mas copiar o código para o projeto passaria |
| `MeshReconstructWithQuad` | Provável | Usa o pymeshlab (CPU) |
| `WTiVoFastMergeByDistance`, `MemoryCleaner` | Sim | Python puro |
| O instalador `.bat` | **Não rodar** | É feito para NVIDIA; trocaria versões do ComfyUI portátil AMD |

## O que dá para aproveitar

1. **A receita de qualidade da fonte:**
   - a forma subida para 1536 ou 2048 (`Trellis2UpsampleStage`);
   - a textura assada do voxel em 4096 na malha alta;
   - só depois o asset baixo assado a partir dessa alta.

   É o que dá o rosto melhor que vimos no teste de 1024. Aqui depende do conserto do bug do ROCm (a textura na CPU, ou
   a divisão das multiplicações).
2. **Os parâmetros:** a subida para 1536 com 12 passos e cfg 7,5, ou 2048 com 24 passos e cfg 6; o
   `BakeTextureFromVoxel` a 4096; o `UnwrapMesh` pec com resolução 1536.
3. **A ideia do Bake Forger:** assar mais de um mapa da alta para a baixa. Para o PS1 servem a cor e a **oclusão (AO)**,
   esta multiplicada na cor ou posta na cor por vértice, como na época. Normal, rugosidade e metal não servem no PS1.
   Dá para fazer no nosso `assar_blender.py` (o Cycles já assa AO), sem o pacote GPL.
4. **O "TEXTURE_SAFE" do merge:** juntar os vértices iguais sem fundir as costuras da UV. Vale conferir no nosso assado.
5. **Liberar a memória entre as etapas:** já fazemos com o `POST /free`.
6. **O workflow 03 (texturizar uma malha pronta):** é a ideia mais valiosa para o PS1. Daria para fazer a malha
   low-poly limpa à mão, ou pelo nosso redutor, e o TRELLIS.2 pintar a cor direto nela. Aqui ainda não roda (O-Voxel
   CUDA). Fica como pesquisa: ver se o O-Voxel compila para ROCm ou se existe um codificador em PyTorch puro.

**O que não serve:**
- **O objetivo é outro:** os workflows miram assets modernos (30 mil faces e PBR em 4096). O nosso alvo é de 600 a
  1000 triângulos com textura de 128.
- **O fechamento da malha (WTiVo)** já é feito pelo nosso Remesh por voxels no Blender, que roda na CPU.

## O que foi absorvido no nosso pipeline (02/11)

| Ideia deles | Onde ficou no nosso | Estado |
|---|---|---|
| A cadeia numa rodada só: a forma alta, a redução qem, a UV e a textura assada do voxel na baixa (workflow 02) | `tools/asset3d/trellis2.py --qem` (o `DecimateMesh` no modo qem, o `UnwrapMesh`, o `BakeTextureFromVoxel` com a alta de referência) | Escrito; o teste espera a divisão das multiplicações (o qem também sofre com o bug do ROCm) |
| A forma subida para 1536 | `trellis2.py --alta 1536` (12 passos, cfg 7,5, como eles) | Escrito; a textura em 1024+ precisa do conserto do bug (ou do `--tex-cpu`) |
| O assado de AO (Bake Forger) | `assar_blender.py` com a opção `{"ao": 0.6}`: a AO assada da alta e multiplicada na cor | Escrito; falta medir no banco de testes |
| Liberar a memória entre as etapas (Memory Cleaner) | o `POST /free` dos condutores | Já existia |
| O conserto do bug do ROCm (o PR #17405 do ComfyUI, em que o autor também se apoia) | o nó próprio `comfyui_psx_projecao` testa a placa na partida e, se ela errar, divide `F.linear`, `bmm` e `einsum` grandes | Escrito; o teste vem depois da Claire em 1024 |
