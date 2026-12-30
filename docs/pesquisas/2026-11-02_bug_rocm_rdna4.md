# O bug do ROCm nas RDNA4 e as saídas (dá para fugir do ROCm?)

Pesquisa feita em 02/11/2026. Só pesquisa e leitura: nada foi instalado, baixado ou mudado.
Continua `2026-11-02_alternativas_trellis2.md` (seção 1), que achou o bug.

Máquina: RX 9060 XT (gfx1200, RDNA4) 16 GB, 32 GB de RAM, Windows 11, ComfyUI portátil AMD 0.43
(Python 3.12, PyTorch 2.9.1 + ROCm 7.2.1, rodas oficiais da AMD), WSL Ubuntu 26.04.
Contorno de hoje: o nó `PSXDecodeTexturaTrellisCPU` decodifica só a textura na CPU (~393 s no Arthur).

---

## 0. A resposta curta

- **Fugir do ROCm não resolve, ou fica pior.** Todo caminho que usa a placa AMD passa pelas mesmas bibliotecas de
  multiplicação de matriz (rocBLAS/hipBLASLt): o WSL usa o ROCm do Linux (o bug foi achado no Linux), e o ZLUDA traduz
  o cuBLAS para o rocBLAS/hipBLASLt. O DirectML parou no PyTorch 2.3.1 (2024), e o PyTorch não tem mais backend Vulkan.
  Sobra a CPU, que é o contorno que já existe.
- **O conserto certo é dividir as multiplicações grandes** (a ideia do PR #17405 do ComfyUI). Dá para fazer como nó
  próprio, que troca as funções do torch só enquanto o TRELLIS.2 roda, sem mexer no ComfyUI nem no PyTorch. O custo de
  velocidade deve ser pequeno (as fatias continuam grandes o bastante para encher a placa).
- **PyTorch/ROCm mais novo:** já existe o ROCm 10.0 (estável) e o 10.1 (05/10/2026) com PyTorch 2.13/2.14 para
  Windows e a gfx1200, mas **ninguém publicou que o bug sumiu neles**. Vale testar numa pasta separada, nunca trocando
  o portátil que funciona.

---

## 1. O estado do bug

### 1.1 São, na verdade, três defeitos parecidos

| Chamado | O que erra | Onde | Estado (02/11) |
|---|---|---|---|
| [TheRock #8554](https://github.com/ROCm/TheRock/issues/8554) (27/09) | `matmul` alto e fino (`[N,3]@[3,3]`) com N > 524.288; **fp32 e fp64** | RX 9070 XT, Windows, torch 2.9.1+rocm7.2.1 (o mesmo do portátil) | Aberto, em triagem; ganhou o rótulo `gfx120X-all` em 15/10 (a AMD considera a família toda, o que inclui a gfx1200) |
| [TheRock #9270](https://github.com/ROCm/TheRock/issues/9270) (09/08) | `mm`/`addmm`/`bmm`/`F.linear` em fp32 com M > 2^19 linhas; fp16/bf16 certos | R9700, **Linux** (Ubuntu 24.04), torch 2.13.0+rocm7.2 | Aberto, em triagem; sem comentário técnico da AMD |
| [rocm-libraries #13243](https://github.com/ROCm/rocm-libraries/issues/13243) (07/10) | o mesmo no hipBLASLt (N ≥ 2^19..2^20) | R9700, Arch Linux, ROCm 7.2.4 / torch 2.14.1+rocm7.2 | Um colaborador **não reproduziu na nightly**; o autor confirmou. "Se entrou depois da 7.2, provavelmente não foi levado para a 7.2.x" |
| [rocm-libraries #13597](https://github.com/ROCm/rocm-libraries/issues/13597) (14/10) | `rocblas_sgemm` não escreve a coluna 524.288 em diante | R9700, Linux, torch 2.14.0+rocm7.2 | Aberto; passa com `ROCBLAS_USE_HIPBLASLT=0` |
| [TheRock #9552](https://github.com/ROCm/TheRock/issues/9552) (28/10) | `bmm` erra todo lote ≥ 65.536 (e o `einsum` que vira `bmm`); **fp32 e bf16**, só o fp64 acerta | RX 9070 XT, **Windows**, torch 2.9.1+rocm7.2.1 | Aberto, em triagem, sem comentário |
| [rocm-libraries PR #9184](https://github.com/ROCm/rocm-libraries/pull/9184) (08/07) | Conserto do rocBLAS para N grande (limite do grid.y) | gfx1201 | **Não aplicado**: pediram mudanças, rebase pendente desde 30/09 |
| [ComfyUI #17401](https://github.com/Comfy-Org/ComfyUI/issues/17401) / [PR #17405](https://github.com/Comfy-Org/ComfyUI/pull/17405) (28/10) | O efeito no TRELLIS.2/Pixal3D do portátil AMD | RX 9070 XT, Windows, o mesmo portátil | Ambos abertos; o PR só teve revisão automática (CodeRabbit pediu mudanças) |
| [ComfyUI PR #17403](https://github.com/Comfy-Org/ComfyUI/pull/17403) | `--cpu-vae` funcionando nos nós do TRELLIS.2 | – | Aberto |

### 1.2 A causa

Ainda **não confirmada pela AMD**. O que os autores e o PR #9184 apontam: o limite de **65.535/65.536 grupos de
trabalho** numa dimensão do "grid" de lançamento da GPU. O núcleo de multiplicação (gerado pelo Tensile, usado pelo
rocBLAS e pelo hipBLASLt) não divide o trabalho quando passa desse limite; os blocos que sobram **nunca são
executados**, e a memória fica com lixo (ou só o valor do bias, ou NaN). Por isso não há erro: a conta "termina".
- 2^19 = 524.288 linhas ≈ 65.536 × 8 (o tamanho do bloco do núcleo fp32); no `bmm`, cada lote ocupa uma posição do
  grid, daí o corte exato em 65.536 lotes.
- **Não é só o hipBLASLt nem só o rocBLAS**: o #9270 mostra os dois caminhos errando (de jeitos diferentes), e o #8554
  erra até no fp64. Trocar a precisão não é solução geral.

### 1.3 Quais versões têm e quais consertam

| Versão | Bug? |
|---|---|
| ROCm 7.2.0 a 7.2.4 (Linux e Windows), torch 2.9.1 / 2.13 / 2.14 "+rocm7.2" | **Sim** (todos os relatos) |
| Nightly do TheRock de meados de out/2026 (linha 10.x) | O caso do hipBLASLt (#13243) **não reproduziu**. Os casos do `bmm` (#9552) e do rocBLAS (#9184) **não foram testados/consertados** |
| ROCm 10.0 (estável) e 10.1.0 (05/10/2026), torch 2.13 / 2.14 para Windows | **Ninguém publicou teste.** As notas do 10.1 não citam o conserto. Um chamado de 01/11 (rocm-libraries #14819, `gemv` com lote > 65.535) já roda no 10.1 e mostra que a família de bugs "lote > 65.535" ainda aparece lá |

### 1.4 Variáveis de ambiente (relatos de quem testou)

| Variável | Resultado relatado | Serve aqui? |
|---|---|---|
| `TORCH_BLAS_PREFER_HIPBLASLT=0` | **Não muda nada no Windows** (#8554, #9552: a roda do Windows fica presa no backend "Cublaslt"). No Linux troca para o rocBLAS, que erra de outro jeito (#9270) | Não |
| `ROCBLAS_USE_HIPBLASLT=0` (junto com a de cima) | Resolveu o caso do hipBLASLt no **Linux** (#13243, #13597) | Talvez; só um teste de 30 s diz. Não cobre o `bmm` (#9552) nem o caso do rocBLAS do #9270 |
| `DISABLE_ADDMM_HIP_LT` | Ninguém relatou teste com este bug | Duvidoso (só desvia o `addmm` com bias) |
| `PYTORCH_TUNABLEOP_ENABLED=1` | Ninguém relatou; o ComfyUI o sugere só por velocidade. Escolhe núcleos por tempo, não por acerto; pode escolher um que erra | Não usar para isso |
| `HIPBLASLT_*` / `ROCBLAS_LAYER` | `ROCBLAS_LAYER` só registra as chamadas (serve para diagnóstico, não conserta) | Não |
| `MIOPEN_*` | O MIOpen cuida da convolução densa; o TRELLIS.2 nativo faz a convolução esparsa com `torch.matmul` (`flexgemm.py`) | Não |
| `PYTORCH_HIP_ALLOC_CONF=expandable_segments:True` | **Gera NaN** no RDNA4 (pesquisa anterior) | Manter desligado |

Conclusão: **nenhuma variável conserta tudo**; no Windows, praticamente nenhuma tem efeito.

### 1.5 Onde o TRELLIS.2 nativo cai no bug (lido no disco, `<COMFYUI_DIR>\...\ComfyUI\comfy\ldm\trellis2`)

- `flexgemm.py`, linha 161: a convolução esparsa faz `torch.matmul(gathered_flat, weight_T)` em fatias cujo tamanho
  é escolhido **pela memória** (`get_recommended_chunk_mem`), não pelo limite de linhas. Na textura, a fatia passa de
  524 mil linhas.
- `vae.py` e `model.py`: 34 `Linear`/`LayerNorm`, que no ComfyUI chamam `torch.nn.functional.linear` (`comfy/ops.py`).
- `model.py`, linha 753: `torch.bmm` da projeção dos pontos na câmera (lotes > 65.536 em malha grande).
- Fora da pasta: os `einsum` do `DecimateMesh` (QEM) e do `RemeshMesh` (citados no #17401/#17405).

---

## 2. Rodas mais novas

- **Existem rodas oficiais novas para Windows e gfx1200.** O índice estável do TheRock
  (`https://stable.repo.amd.com/rocm/whl-next/`) tem o ROCm 10.0 com torch 2.13; o 10.1.0 (05/10/2026) lista o
  **PyTorch 2.14.0 no Windows, Python 3.11 a 3.14**, e a RX 9060 XT (gfx1200) como suportada. O pacote escolhe a placa
  pelo "extra" `device-gfx1200`. As nightlies ficam em `https://nightly.repo.amd.com/rocm/whl-next/` (as antigas, em
  `rocm.nightlies.amd.com/v2/gfx120X-all/`). A tabela `SUPPORTED_GPUS.md` marca a gfx1200 como testada no Windows.
  [RELEASES](https://github.com/ROCm/TheRock/blob/main/RELEASES.md) ·
  [notas do 10.1](https://rocm.docs.amd.com/en/latest/about/release-notes.html) ·
  [SUPPORTED_GPUS](https://github.com/ROCm/TheRock/blob/main/SUPPORTED_GPUS.md)
- **O próprio README do ComfyUI** já manda instalar, no Windows manual, o `torch[device-all]==2.13.0+rocm10.0.0`
  desse índice (Python 3.13). O **portátil** continua com a 7.2.1 (o chamado ComfyUI #12096 sobre atualizar o
  portátil segue aberto). [README](https://github.com/Comfy-Org/ComfyUI)
- A página de compatibilidade "Radeon" da AMD (Windows e WSL) ainda só lista o ROCm 7.2.1 / torch 2.9.
- **Estabilidade:** as nightlies do Windows têm testes falhando na gfx120X (TheRock #8216, #8217, #8337, #8935).
  Relato no ComfyUI: imagem cinza na RX 9070 XT com as rodas 7.14 e `--enable-dynamic-vram`. O projeto
  [patientx-cfz/comfyui-rocm](https://github.com/patientx-cfz/comfyui-rocm) diz que passou para a nightly "rocm10"
  porque "o estável tem problemas" e usa torch 2.12 como padrão na gfx120X.
- **O que trocar no portátil sem quebrar:** **nada no portátil.** O caminho seguro é uma **segunda instalação**
  (outra pasta com um Python 3.12/3.13 e um `venv`, ou uma cópia do portátil), apontando para os mesmos modelos
  (`extra_model_paths.yaml`), com `pip install --index-url https://stable.repo.amd.com/rocm/whl-next/
  "torch[device-gfx1200]" "torchvision[device-gfx1200]" torchaudio`. Se o teste de 30 s passar e o TRELLIS.2 sair
  limpo, aí se discute trocar. Risco: o portátil traz `comfy-kitchen` e outros pacotes compilados para o torch 2.9.1;
  trocar o torch no `python_embeded` pode quebrá-los. Download grande (vários GB).

---

## 3. Não usar o ROCm

| Caminho | Roda o TRELLIS.2 nativo? | Velocidade | Livra do bug? | Risco |
|---|---|---|---|---|
| **(a) WSL + ROCm do Linux** | Provável (o ComfyUI roda no Linux) | Parecida com o Windows | **Não**: o #9270, o #13243 e o #13597 são do Linux. A AMD só dá suporte oficial no WSL ao **ROCm 7.2.1 / torch 2.9.1**, com Ubuntu 22.04/24.04 (o 26.04 não está na lista), e a RX 9060 XT na lista. [Matriz WSL](https://rocm.docs.amd.com/projects/radeon-ryzen/en/latest/docs/compatibility/compatibilityrad/wsl/wsl_compatibility.html) | Médio: instalar driver/ROCm no WSL, Ubuntu fora da lista, falhas de memória da GPU que podem travar o processo no WSL2 (nota do 10.1). Só ganharia algo com a nightly do Linux, que é o mesmo teste do item 2 com mais trabalho |
| **(b) ZLUDA** | Muito incerto | – | **Não**: o ZLUDA implementa o cuBLAS por cima do rocBLAS/hipBLASLt (`zluda_blas`, `zluda_blaslt`), então herda o bug. O oficial (vosen) ainda trata o PyTorch como trabalho em andamento; para RDNA4 só há um fork experimental de out/2026 validado só na RX 9070 XT. O próprio autor do ComfyUI-Zluda passou a recomendar o `comfyui-rocm` para RDNA4 | Alto |
| **(c) DirectML** (`torch-directml`) | **Não**: última versão 0.2.5 (set/2024), presa ao **PyTorch 2.3.1**; o ComfyUI 0.43 e o TRELLIS.2 nativo pedem torch bem mais novo; muitas operações (índices esparsos, `scatter`, hash) caem para a CPU ou faltam | Mais lento que o ROCm | Sim (não usa rocBLAS), mas não roda | Alto; projeto parado ("não planejado" o suporte ao PyTorch novo) |
| **(d) Vulkan** | **Não existe**: o backend Vulkan do PyTorch "não é mais mantido"; só sobra o do ExecuTorch, que é para inferência de modelo exportado no celular/borda, não para o ComfyUI | – | – | – |
| **(e) CPU** | **Sim** (já roda: `PSXDecodeTexturaTrellisCPU`) | Medido: **~393 s** só a textura; a forma e o resto continuam na placa | **Sim**, resultado certo | Nenhum para a instalação; só o tempo. Se a forma ou o `DecimateMesh` também forem para a CPU, o tempo sobe muito |

**Resposta à pergunta do usuário:** não usar o ROCm **não faz diferença boa**. Os caminhos que ainda usam a placa
(WSL, ZLUDA) passam pelas mesmas bibliotecas com o bug; os que não passam (DirectML, Vulkan) não rodam o TRELLIS.2.
O único que foge do bug é a CPU, que já está em uso.

---

## 4. O conserto pelo código (PR #17405 e o nó próprio)

### 4.1 Como o PR funciona

- Arquivo novo `comfy/gemm_chunk.py`. Na primeira carga de modelo, faz **um teste contra a CPU** (um `linear` com
  524.289 linhas e um `bmm` com 65.537 lotes 4×4; alguns milissegundos, ~50 MB). Se a placa errar, liga a divisão em
  fatias de **65.536**; se acertar (NVIDIA, ROCm consertado), não faz nada.
- **Funções cobertas:** `linear` (o `Linear` do `comfy/ops.py`, achatando a entrada para `[-1, entradas]`), `bmm` e
  `einsum` com lote na frente. **Não cobre** `torch.matmul`/`mm`/`addmm` soltos nem convolução. Pontos alterados:
  `ops.py`, `qem_decimate.py`, `remesh.py`, `trellis2/model.py` (o `bmm`).
- Opção `--rocm-gemm-chunk N` (0 desliga). Avisa quando o VAE solta NaN.
- **Pendências da revisão:** o `fp8_ops.Linear` chama `F.linear` direto e escapa; em várias placas, só a primeira é
  testada. **O `torch.matmul` do `flexgemm.py` (convolução esparsa) não aparece na lista do PR**; o nó de contorno do
  autor (#17401), que é o que ele de fato testou de ponta a ponta, troca também o `torch.matmul`.

### 4.2 Dá para ser um nó próprio, ligado só durante o TRELLIS.2?

**Sim.** O ComfyUI chama `torch.nn.functional.linear`, `torch.bmm`, `torch.matmul` e `torch.einsum` pelo nome do
módulo, na hora da conta; trocar esses atributos por versões em fatias pega todas as chamadas (é o que o nó do autor do
#17401 faz, de forma global). O desenho para este projeto:
- um gerenciador de contexto que troca as 4 funções **na entrada** do nó de decodificação (forma, textura, decimar) e
  **devolve as originais na saída** (`try/finally`), para não mexer no FLUX, no áudio etc.;
- fatias de **65.536** (linhas no `linear`/`matmul` 2D; lotes no `bmm`/`einsum`), escrevendo direto num tensor de
  saída já alocado (sem `torch.cat`, para não dobrar a memória);
- o mesmo teste de 30 s contra a CPU na primeira vez: se a placa acertar (ROCm novo), o nó não divide nada;
- cuidado: o ComfyUI roda os nós numa thread só, então a troca não atinge outra tarefa ao mesmo tempo; o `torch.compile`
  não deve estar ligado nesses nós.
- **Prova** (regra 2 do CLAUDE.md): a mesma imagem a 512 e 1024, comparando a textura da GPU com fatias contra a da
  CPU (`--tex-cpu`): zero NaN, o aviso "invalid value encountered in cast" do `SaveGLB` some, diferença ~1e-6.

### 4.3 O custo de velocidade

- O autor do PR diz "custo zero" quando a placa não tem o bug. Com o bug, **ninguém mediu**. Estimativa: uma fatia de
  65.536 × (V·Ci) já ocupa a placa inteira, então a perda é o lançamento de mais núcleos e a cópia por fatia; deve
  ficar em **poucos por cento** da etapa, muito longe dos ~6,5 min da CPU. A conferir medindo.
- A conta é a mesma, só dividida: o resultado bate com a CPU a ~1e-7 (medido pelo autor do #17401).

---

## 5. A recomendação, em ordem (menor risco primeiro)

1. **Medir antes de tudo (30 s, nada instalado):** no Python do portátil, o teste do #17401 na RX 9060 XT: `mm` com
   524.289 linhas e `bmm` com 65.537 lotes, em fp32 e bf16, contra a CPU. No mesmo script, repetir com
   `ROCBLAS_USE_HIPBLASLT=0` + `TORCH_BLAS_PREFER_HIPBLASLT=0`. Isso confirma o bug na gfx1200 e mostra se a variável
   ajuda no Windows (os relatos dizem que não).
2. **Nó próprio de multiplicação em fatias** (seção 4.2), em `custom_nodes`, ligado só nos nós do TRELLIS.2. Não mexe
   no ComfyUI nem no PyTorch; desligar é tirar o nó. É código novo: **precisa do aval do usuário** (regra 1). Dificuldade
   **P/M**. Se der certo, a textura volta para a placa e a 1024 fica possível; o `PSXDecodeTexturaTrellisCPU` fica
   como prova de referência.
3. **Acompanhar o PR #17405:** se for aceito, atualizar o ComfyUI e aposentar o nó próprio (conferir que ele cobre o
   `torch.matmul` do `flexgemm.py`).
4. **Só depois, e numa pasta separada:** testar o torch 2.13/2.14 do ROCm 10.0/10.1 (`device-gfx1200`) com o mesmo
   teste de 30 s. Se o bug sumir lá e o resto do ComfyUI funcionar, discutir a troca. Download grande; **não** trocar o
   `python_embeded` do portátil.
5. **Não vale a pena:** WSL (mesmo bug, mais trabalho), ZLUDA (herda o bug, experimental), DirectML (parado no torch
   2.3.1), Vulkan (não existe para o PyTorch). A CPU continua como reserva segura.
6. Manter `--fp32-vae` por enquanto (a forma em fp16 dá NaN por outro motivo, ainda não esclarecido) e o
   `expandable_segments` desligado.

## Fontes

- [TheRock #8554](https://github.com/ROCm/TheRock/issues/8554) · [TheRock #9270](https://github.com/ROCm/TheRock/issues/9270) ·
  [TheRock #9552](https://github.com/ROCm/TheRock/issues/9552)
- [rocm-libraries #13243](https://github.com/ROCm/rocm-libraries/issues/13243) ·
  [rocm-libraries #13597](https://github.com/ROCm/rocm-libraries/issues/13597) ·
  [rocm-libraries PR #9184](https://github.com/ROCm/rocm-libraries/pull/9184) ·
  [rocm-libraries #14819](https://github.com/ROCm/rocm-libraries/issues/14819)
- [ComfyUI #17401](https://github.com/Comfy-Org/ComfyUI/issues/17401) · [PR #17405](https://github.com/Comfy-Org/ComfyUI/pull/17405) ·
  [PR #17403](https://github.com/Comfy-Org/ComfyUI/pull/17403) · [#12096](https://github.com/Comfy-Org/ComfyUI/issues/12096) ·
  [README do ComfyUI](https://github.com/Comfy-Org/ComfyUI)
- [TheRock RELEASES](https://github.com/ROCm/TheRock/blob/main/RELEASES.md) · [SUPPORTED_GPUS](https://github.com/ROCm/TheRock/blob/main/SUPPORTED_GPUS.md) ·
  [Notas do ROCm 10.1.0](https://rocm.docs.amd.com/en/latest/about/release-notes.html) ·
  [legacy-rocm-build releases](https://github.com/ROCm/legacy-rocm-build/releases)
- [Matriz Windows](https://rocm.docs.amd.com/projects/radeon-ryzen/en/latest/docs/compatibility/compatibilityrad/windows/windows_compatibility.html) ·
  [Matriz WSL](https://rocm.docs.amd.com/projects/radeon-ryzen/en/latest/docs/compatibility/compatibilityrad/wsl/wsl_compatibility.html)
- Testes falhando nas nightlies Windows: [#8216](https://github.com/ROCm/TheRock/issues/8216) ·
  [#8337](https://github.com/ROCm/TheRock/issues/8337) · [OneTrainer PR #1385 (RX 9060 XT com a nightly)](https://github.com/Nerogar/OneTrainer/pull/1385)
- [patientx-cfz/comfyui-rocm](https://github.com/patientx-cfz/comfyui-rocm) · [ZLUDA](https://github.com/vosen/ZLUDA) ·
  [torch-directml no PyPI](https://pypi.org/project/torch-directml/) ·
  [Vulkan do PyTorch sem manutenção](https://docs.pytorch.org/tutorials/unstable/vulkan_workflow.html)
- [PyTorch #201476 (SDPA fp32 errado na gfx1201: era do build do nixpkgs, as rodas oficiais acertam)](https://github.com/pytorch/pytorch/issues/201476)

## 6. O resultado do teste (02/11, depois da pesquisa)

**A divisão das multiplicações pelo nó próprio (seção 4.2) consertou o bug na placa, sem a CPU.**
- **Testado com:** o Arthur em 512 e a Claire em 1024, com os dois lados do personagem iguais na cor.
- **O que atrasou:** a 1ª versão do nó não fazia efeito. Ela envolvia as classes de um `comfy_extras.nodes_trellis2`
  importado à parte, mas o ComfyUI usa o módulo `nodes_trellis2`, carregado pelo caminho do arquivo. Pegando as
  classes de `nodes.NODE_CLASS_MAPPINGS`, os contadores mostram a divisão entrando nos decodificadores.
- **Os números:** ficam no `docs/IA_LOCAL_MAPA.md`.
