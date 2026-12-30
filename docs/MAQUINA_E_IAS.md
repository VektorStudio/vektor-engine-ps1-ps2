# A máquina, as IAs e as pesquisas (regra 9 do CLAUDE.md)

O ponto de partida para usar, atualizar e pesquisar as ferramentas de IA do projeto.
- **Medidas e configuração de cada modelo:** [IA_LOCAL_MAPA.md](IA_LOCAL_MAPA.md).
- **Este arquivo:** a arquitetura da máquina, como ligar cada coisa, os pipelines, as decisões e as pesquisas.

Atualize no mesmo commit de qualquer mudança: programa novo, versão nova, decisão nova ou pesquisa nova.

## 1. A máquina

| Peça | O que é |
|---|---|
| Processador | AMD Ryzen 7 5700X (8 núcleos, 16 linhas) |
| Placa de vídeo | AMD Radeon RX 9060 XT, RDNA4 (gfx1200), **16 GB** |
| RAM | **32 GB** |
| Discos | C: (o sistema e o repositório; **quase cheio**, 95%) e D: (as IAs; ~570 GB livres em 02/11) |
| Sistema | Windows 11 Pro; WSL Ubuntu 26.04 |
| Celular de teste | Galaxy A52s 5G (a captura de movimento, o app Filme 3D) |

## 2. Os programas e como ligar

**ComfyUI portátil AMD:** o motor das IAs de imagem, 3D e áudio.
- **Onde e versão:** `<COMFYUI_PORTABLE_DIR>` (0.43.0; Python 3.12 em `python_embeded`; PyTorch 2.9.1 +
  ROCm 7.2.1).
- **Ligar:**

  ```bash
  cd /d/COMFYUI/ComfyUI_windows_portable && ./python_embeded/python.exe -s ComfyUI/main.py --windows-standalone-build --listen 127.0.0.1 --port 8188 --disable-auto-launch --fp32-vae
  ```

- **Por que `--fp32-vae`:** sem ele, o TRELLIS.2 gera vértices NaN no AMD.
- **Manager e nó próprio:** o ComfyUI Manager (v3.42) e o nó próprio `custom_nodes/comfyui_psx_projecao` (a cópia
  versionada fica em `tools/asset3d/comfyui_psx_projecao`).

**Agentes agy em Docker:** o NanoBanana, para as imagens.
- **Versão:** Docker 29.2.
- **Chamar:**

  ```bash
  "<AGENT_BRIDGE_DIR>\.venv\Scripts\agent-bridge.exe" run --profile contaN --permission auto-edit --cwd "<repo>" --timeout 600 "<pedido>"
  ```

- **Contas:** conta1 a conta7, em rodízio.
- **Cuidado:** nunca usar o "Reset to factory defaults" do Docker Desktop, que apaga as contas.

**Blender:** a redução das malhas, a UV, o assado da textura, o rig e as fotos.
- **Versão e onde:** 5.0.1, em `C:\Program Files\Blender Foundation\Blender 5.0\blender.exe`.
- **Como roda:** sempre `-b --factory-startup`.
- **MCP do Blender (05/11, aval do usuário):**
  - **Para que:** o agente modelar à mão no Blender aberto.
  - **O addon:** `blender_mcp.py`, a versão 1.8 do ahujasid/blender-mcp, MIT.
    - Fica em `%APPDATA%/Blender Foundation/Blender/5.0/scripts/addons` e já vem ativo.
    - O servidor liga sozinho em localhost:9876 quando o Blender abre com a tela.
  - **O servidor MCP:** `uvx blender-mcp` (a 2.0.0), registrado como `blender` em `~/.claude.json`, com
    `DISABLE_TELEMETRY=true`. A telemetria do addon também fica desligada, que é o padrão dele.
  - **Integrações de terceiros:** Meshy, Hyper3D, Poly Haven e Sketchfab ficam desligadas e não se usam.
  - **Para as ferramentas aparecerem:** reiniciar a sessão do Claude Code com o Blender aberto.
- **Skills `blender-skills` (05/11, pedido do usuário):** 95 skills em texto (arjun988/blender-skills, MIT, sem código), em
  `~/.claude/skills`. O `.mcp.json` do repositório não foi usado.

**IAs do Studio:** o Python e o ROCm próprios em `tools/ia` (`docs/IAS_AMD.md`); os modelos em `tools/ia/modelos`
(~80 GB).

**Engine e verificação:** o PSn00bSDK (PS1), o ps2sdk (PS2), o DuckStation e o Play!. A verificação é o
`tools/verify/verify.py` (`GATES.md`).

**As ferramentas de fora da pasta `Downloads/fumble` (10/11/2026, o bloco J da fila):** programas inteiros ou extensões
de outros motores. Nenhum vai para dentro da engine nem do disco do jogo. Ficam na pasta do usuário e servem, se ele
quiser, para fazer arte antes de importar.

| Programa | O que faz | Licença | Serve ao projeto? |
|---|---|---|---|
| Pixelorama | Editor de pixel art | MIT (a do projeto; não veio arquivo na pasta) | Sim, para desenhar sprites e texturas antes do `ps1cli sprite` (a engine já tem a aba Sprites) |
| Material Maker 1.8 | Texturas por nós | MIT (a do projeto; não veio arquivo na pasta) | Sim, para gerar uma textura que repete; ela passa pela regra 11 (a emenda conferida, 64/128 px) |
| JPixel | Editor de pixel art | — (do autor) | Igual ao Pixelorama |
| Tiled 1.12 e Tiled2Unity | Editor de mapas por blocos | GPL (a do projeto; não veio arquivo na pasta) | Para a engine 2D (item 51), se um dia ler o `.tmx`; hoje, não |
| Sceelix 1.0 | Geração de cidades e terreno por nós | do autor | Não por enquanto (a engine tem o `gerar_mundo` dos jogos) |
| Sprytile (addon do Blender) | Modelagem com blocos de textura | MIT (`license.txt` da pasta) | Sim, no Blender, antes de importar |
| PSX Retro Tools (addon do Blender) | Efeitos de PS1 no Blender (bake, wobble, dithering) | Licença do autor: usar sim, redistribuir não | Só no Blender do usuário; não entra no repositório |
| LevelBuddy 1.3 (addon do Blender) | Montar fases com blocos | GPL-3 | Sim, no Blender (os mapas feitos com ele não ficam GPL) |
| BlenderToPixels | Arquivo do Blender que renderiza em pixel art | sem licença formal ("100% for free") | Não para o jogo: a licença do que sai dele não foi achada |
| Armory 2602 | Outro motor de jogo (Blender + Haxe) | zlib (`LICENSE.md` da pasta) | Não (outro motor) |
| Godot Game Tools, Rigodotify | Ferramentas do motor Godot | Rigodotify: MIT (`LICENSE` da pasta); Godot Game Tools: não conferida | Não (outro motor) |
| vdcrpt | Efeito de vídeo corrompido (macOS) | MIT (`LICENSE.txt` da pasta) | Não (só macOS) |
| Forska | Um jogo de 2014 | — | Não (é um jogo, não ferramenta) |
| GlyphGenerator.jar | Gerador de fontes de bitmap | — (sem licença) | Não (a engine tem a dela, `tools/fonts`) |
| `blender script.txt` | Cópia do addon Level Buddy ERF traduzida por máquina (não roda) | GPL-3 | Não |

**As ferramentas da pasta `<LOCAL_ASSETS_DIR>\Tools` (11/11/2026, o S4 do bloco S):** só listadas, nenhuma
foi rodada (são arquivos baixados) e nenhuma entra na engine nem no disco do jogo. O `.bat` e o `.py` de download da raiz da
pasta também não são rodados.

| Programa | Origem | O que faz | Serve ao projeto? |
|---|---|---|---|
| PSX DEVKIT | krakaton.itch.io/psx-devkit | Kit de outro motor para o visual de PS1 | Não (a engine tem o próprio console e as regras de hardware); o Krakaton já foi estudado (links de 12/10) |
| PSX Retro Tools for Blender | fawkek.itch.io/psx-retro-tools | Addon do Blender (o mesmo da tabela da fumble) | Só no Blender do usuário; não entra no repositório |
| PixlyBakery 3D to Pixel | snappyworks.itch.io/pixlybakery | Renderiza um modelo 3D em pixel art | Não para o jogo sem conferir a licença do que sai dele; a engine tem o `ps1cli sprite` |
| Slopmap PSX Map Editor | slopmaster.itch.io/slopmapper | Editor de mapas no estilo PS1 | Não (o Studio e o `gerar_mundo` fazem os mapas) |
| Texture Grub | pitifulrock.itch.io/texture-grub | Prepara texturas (reduzir, paleta) | Não precisa: a engine reduz e põe a paleta (regra 11) |
| Yoink Texture Processor | realduende.itch.io/yoink | Processador de texturas | Igual ao Texture Grub |

## 3. Os pipelines

| O que | Caminho | Workflow salvo | Estado |
|---|---|---|---|
| **Asset 3D** (personagem, objeto, veículo) | Imagem de origem (regra 7; NanoBanana ou FLUX local) → fundo preto e recorte → `tools/asset3d/trellis2.py` (TRELLIS.2: forma e cor, uma rodada) → `tools/asset3d/assar_blender.py` (redução, UV, textura assada) → `rig_iterar.py` (personagem) → `tools/glb_para_ps1.py` | `tools/asset3d/workflows/trellis2_alta_cor.api.json` | **Adotado em 02/11** |
| **Personagem do PS2** (peça por peça, regra 14) | As 4 vistas pelo Qwen Image 2.1 (`tools/asset3d/qwen_imagem.py`, 1 referência por vista) → a forma pelo Pixal3D multivista (`trellis2.py --vistas`) → `assar_blender.py` (`VOXEL=0.014`) → `pecas/uv_atlas.py`, `projetar.py`, `assar_ao.py`, `acabamento.py` (a cabeça) → `pecas/montar_personagem.py` (as peças, o esqueleto, os clipes) → `pecas/assar_pecas.py` (a cor das 4 vistas em todas as peças, uma textura de 256) → `ps1cli ps2 modelagem retarget` (os clipes do CMU) → o teste no PCSX2. O passo a passo: `tools/asset3d/pecas/LEIAME.md` | `workflows/qwen_image_2_1_edicao.api.json`, `pixal3d_multivista_alta_cor.api.json` | **Adotado em 05/11** (o fumante v3 aprovado). O Qwen tem licença só de pesquisa: para um jogo vendido, as vistas por outra IA ou a licença da Alibaba |
| **Asset 3D do PS2 num comando** (o AS1, 16/11) | A malha do TRELLIS.2 (`trellis2.py`) → `python tools/asset3d/compilar.py <fonte.glb> --alvo ps2 --perfil <perfil> --saida <pasta>`: o rig do perfil (`tools/asset3d/perfis_asset.json`; hoje o `projects_ps2/PontoMorto/tools/rigar_trellis.py`) no Blender sem janela, a textura de dentro reduzida para 256 cores sem pontilhado e o relatório (`.relatorio.json` e `.md`) lido do GLB final: os triângulos, os ossos (até 30), os clipes, o lado e as cores da textura. O alvo `ps1` e o `duplo`: a linha abaixo (o AS3). Testes: `tools/verify/tests/test_asset3d_compilar.py` | — | **Adotado em 16/11**: o Tom e o Sineiro refeitos pelo comando iguais aos do jogo (3.494 triângulos, 19 ossos, os mesmos clipes; ~17 s no Blender); achou as texturas com 7.058 e 3.662 cores (o PS2 leva 256) |
| **A saída PS1 da mesma fonte** (o AS3, 16/11) | `python tools/asset3d/compilar.py <fonte.glb> --alvo ps1` (ou `duplo`, os dois consoles) com o bloco `ps1` do perfil: o `assar_blender.py` (a malha reduzida, a UV e a cor assada), o `rig_iterar.py` (o `rig_ps1.py`, as 11 peças rígidas, e o `tools/glb_para_ps1.py`, o `.ps1char.json` e a textura do corpo de 64 ou 128 em 4 ou 8 bits, `--lado` e `--bits`) e o relatório lido do `.ps1char.json` e da TIM (os triângulos até 1.500, as 11 peças, os clipes, o lado e os bits), com as aberturas nas juntas como AVISO acima da nota do `rig_iterar` | — | **Adotado em 16/11**: o Tom do Ponto Morto pela mesma fonte do PS2 (`pm_tom_cor_00001_.glb`) em ~24 s. Com o assado em 800 saíram 967 triângulos e a sala 1 do MeuJogoPS1 passou do orçamento (546 de 526 linhas; o jogador original, 445); com 500 saíram 630, e a sala ficou em 510 (folga 16): os perfis ficaram em 500. As aberturas do Tom (a perna no correr, 16,9 cm; o ombro no mirar, 52 cm: a jaqueta larga) ficam como aviso |
| **Personagem à mão pelo agente** (sem IA de 3D) | As imagens do ChatGPT (regra 15) → as medidas em metros → o plano e as cotas → as peças por anéis no Blender, pelo MCP → o contorno medido → a auditoria (faces escondidas, densidade) → as melhorias → a UV e a textura pintada de 256. O passo a passo: `docs/FLUXO_MODELAGEM_3D_A_MAO.md` | — | **Em teste desde 05/11** (o fumante: 1.599 triângulos, com rig e clipes, rodou no PCSX2); falta o percurso de FPS e a aprovação |
| Asset 3D antigo | Hunyuan3D 2.1 (só a forma) → `reduzir_blender.py` → as vistas pintadas pelo NanoBanana → a projeção própria | `workflows/hunyuan_*.api.json` | **Saiu em 02/11**: o Hunyuan não roda completo na AMD (a textura pede CUDA) e a licença exclui a UE, o Reino Unido e a Coreia do Sul |
| Rig do PS1 | `tools/asset3d/rig_ps1.py` + `rig_iterar.py` + `avaliar_ps1char.py` | — | Em uso |
| Movimento por vídeo | SAM 3D Body (ComfyUI nativo) → BVH → o retarget para as 11 peças (`CapturaPs1`, feito em 04/11) | — | Pesos baixados; falta testar o SAM 3D Body |
| **Movimento pela webcam** | Webcam (até 1080p, o temporizador falado e a prévia com a caixa do que fazer, `webcam_comum.py`, 05/11) ou vídeo → MediaPipe Pose (`PoseLandmarker`, o `pose_landmarker_full.task` do app Android) → `tools/captura_webcam/webcam_bvh.py` (o .bvh de 15 juntas, 30 por segundo) → as 11 peças do PS1 (`CapturaPs1`, o botão 📷 Captura) ou o esqueleto do PS2 (o retarget da aba de modelagem) | — | **Adotado em 04/11** (no vídeo; a webcam de verdade espera o usuário) |
| **Modelo 3D exato** (a pessoa de verdade) | Fotos do celular (jeito 1 ou tripé) ou a webcam (`tools/captura_pc/webcam_modelo.py`, 05/11) → o recorte da pessoa (`recorte_pessoa.py`, MediaPipe) → COLMAP 4.2.1 + OpenMVS 2.4.0 na CPU (`tools/captura_pc/fotogrametria.py`) → os riscos de caneta do rosto apagados das fotos da textura e o espelho da cabeça (`rosto.py`, opcionais) → a malha exata em metros, a referência do personagem (regra 14) | — | Em uso; o recorte, o rosto e a webcam desde 05/11. Desde 16/11, o conferidor do ambiente antes de gravar pela webcam (`tools/captura_pc/conferir_ambiente.py`: a nitidez, a luz, o contraste, o granulado, o fundo, o contraluz, a sombra no rosto, a lâmpada piscando e o enquadramento; os limites de partida em `ambiente_limites.json`, a calibrar com fotos do lugar) |
| Movimento por texto | Kimodo SOMA | — | Pesos baixados; falta o acesso ao Llama-3 |
| Efeitos e sprites | Quase tudo por código na engine; a arte pelo FLUX ou pelo NanoBanana → `ps1cli sprite` | — | Ver a pesquisa |
| Música | ACE-Step 1.5 (hoje na CPU; a ideia é ir para o ComfyUI na placa) | — | Ver a pesquisa |
| Efeitos sonoros | Stable Audio Open 1.0 (`ferramentas/gerar_sons.py`) | — | Em uso |
| Voz | Kokoro (pt-BR) | — | Em uso |
| **O perfil de voz** (o VZ1, 28/11) | A fala bruta (Kokoro ou gravação) em `<bruta>/<personagem>/` → `tools/ia_workers/voz_perfil.py lote --pedido lote.json`: o tom (`f0_hz` ou `tom_semitons`) e o formante separados pelo WORLD (pyworld), a medida pelo Praat (parselmouth); a bruta fica intacta e a pronta sai com o `perfil_aplicado.json` (as medidas antes e depois); com `"cadeia"` (o VZ2), os efeitos do tipo pelo Pedalboard, o corte da faixa e a taxa mínima do PS2 (`voz_perfil.py cadeias` lista) | — | Em uso |
| **A semelhança e a troca de voz** (o VZ4 e o VZ5, 28/11) | `tools/ia_workers/voz_semelhanca.py --pasta <vozes>` (uma subpasta por personagem): a tabela dos pares pelo Resemblyzer e o gate que sai 1 acima de 0,86; `tools/ia_workers/voz_troca.py trocar --origem <fala> --alvo-kokoro <voz>` (ou `--alvo <pasta>` com o `CONSENTIMENTO.txt`): o OpenVoice v2 exportado para ONNX (`exportar`, uma vez) | — | Em uso |

**Os workflows:** todo grafo mandado ao ComfyUI fica salvo em `tools/asset3d/workflows/` (no repositório) e em
`ComfyUI/user/default/workflows/psx/` (para abrir na tela do ComfyUI) pelo `workflows_salvar.py`. Um grafo do formato da
interface vira o da API pelo `tools/asset3d/grafo_ui_para_api.py`.

## 4. As decisões (as mais novas em cima)

- **28/11/2026, a semelhança pelo Resemblyzer e a troca pelo OpenVoice v2 no ONNX (o VZ4 e o VZ5):** o Resemblyzer 0.1.4 (Apache 2.0, o modelo de 17 MB no pacote) no lugar do ECAPA do SpeechBrain, que pede o torchaudio e baixa o modelo à parte; o limite 0,86 veio da medida no Kokoro (a mesma voz 0,88 a 0,92, vozes diferentes 0,59 a 0,85). O conversor do OpenVoice v2 (MIT) exportado do torch para dois ONNX e rodado só com o numpy e o ONNX Runtime (o torch fica só na exportação); o DirectML ficou para quando o `onnxruntime-directml` puder entrar sem mexer no do Kokoro.

- **28/11/2026, as cadeias de voz por tipo pelo Pedalboard (o VZ2):** soldado de rádio, alienígena, monstro, robô, zumbi, criança e idoso no `voz_perfil.py` (pedalboard 0.9.26, no `tools/ia/py`). Cada tipo traz o tom e o formante padrão (o VZ1), os efeitos, o corte da faixa pelo `LadderFilter` de 24 dB/oitava duas vezes (o `HighpassFilter`/`LowpassFilter` do Pedalboard é de 6 dB/oitava, solto demais) e a taxa mínima do PS2: a menor de 8000, 11025, 16000 e 22050 cujo Nyquist cobre o topo (o rádio, o monstro e o zumbi a 8 kHz; o robô e o idoso a 11.025; o alienígena e a criança a 16 kHz).

- **28/11/2026, o perfil de voz pelo WORLD e a medida pelo Praat (o VZ1):** o tom e o formante separados pelo pyworld 0.3.5 (o WORLD: o F0, o envelope e a aperiodicidade à parte; o formante estica só o envelope) em vez do `Change gender` do Praat, que mexe nos dois de uma vez; o Praat (praat-parselmouth 0.4.7) só mede o F0 e o F1/F2. Instalados no `tools/ia/py`. O parselmouth e o Pedalboard são GPLv3: ficam só no PC (ferramenta), o som do jogo não leva código deles.

- **24/11/2026, as IAs sem uso saem do PC (o item IA1, o usuário: "Remova!" e "Sim, com os motores"):** saíram o Qwen3-Coder 30B, o Juggernaut XL, o RealVisXL, o photon, o SD 1.5 oficial, o FLUX fill, o Kimodo e os três motores 3D antigos do Studio (Hunyuan3D 2 mini, TripoSR e SF3D, os modelos e as pastas). O C: foi de 44 GB para 72 GB livres. Ficam o Qwen2.5-Coder 14B (Editor de personagem, script Lua do PS2, tradução), o Whisper, o Grounding DINO e o SAM 2.1 (a captura pela webcam), o FLUX schnell, o Stable Audio, o ACE-Step, o Kokoro e o LaMa. A etapa Modelagem da Produção IA fica sem motor; o caminho do modelo 3D é o TRELLIS.2 no ComfyUI.

- **06/11:**
  - **O UltraTex em avaliação, ainda sem rodar** (pedido do usuário): pinta a textura de uma malha pronta a partir de uma
    imagem. O workflow está salvo em `tools/asset3d/workflows/ultratex_padrao_6vistas_pbr.ui.json` e a cópia de teste, em
    `ultratex_padrao_6vistas_pbr_amd_fumante.ui.json`. Na AMD, a atenção é a `comfy_default`, porque o Triton só roda em
    NVIDIA. Os nós `ComfyUI-UltraTex` estão instalados na versão fixada pelo workflow (8137da5, com `trimesh`, `moderngl`,
    `xatlas` e `glcontext`), com as LoRAs, o decodificador, o VAE e o codificador de texto. Falta o FLUX.2 Klein base 9B, de
    acesso restrito e licença não comercial, que o usuário precisa aceitar e baixar.
- **05/11:**
  - **O blender-mcp instalado** (escolha do usuário): para o fumante modelado à mão, só com o Blender e as referências do
    ChatGPT, sem as IAs de 3D nem o `montar_personagem.py`.
  - **O pipeline do personagem do PS2 aprovado** (pedido do usuário: o fumante sem erro nem bug visual, rig incluso):
    as 4 vistas pelo Qwen Image 2.1, a forma pelo Pixal3D multivista (melhor que o comum: o volume certo de lado e de
    costas, sem pedaços soltos) e as peças do `montar_personagem.py` com a cor das vistas assada por
    `assar_pecas.py` (antes cada peça tinha uma cor chapada e só a cabeça tinha textura: o usuário pediu o estilo da
    imagem). Bugs achados e corrigidos no caminho: o cabelo em cacos (voxel maior), as "asas" nos ombros (o topo da
    manga, `MANGA_T0`/`MANGA_R0`), a gola em ponta na corrida (`GOLA` 1,2) e o pescoço branco (agora com a cor das
    vistas). No PCSX2: 1.503 triângulos, 17 ossos, 158 testes OK e 0 falhas, 60 fps.
  - **O Qwen Image 2.1 na placa** (16 GB, 32 GB de RAM): `--disable-pinned-memory` (o pin de 13 GB travou o PC em
    04/11), o codificador `w4a8`, 1 referência por pedido, `--fast-disk --reserve-vram 4`, sem `--fp32-vae`, o ComfyUI
    religado a cada imagem e **uma IA pesada por vez** (os testes de outra sessão rodando o TripoSR derrubaram 3
    tentativas). As medidas: `docs/IA_LOCAL_MAPA.md`.
  - **As duas webcams do PC iguais ao app do celular** (o usuário cobrou o combinado): o temporizador de 3, 5, 10 ou
    12 s, a contagem falada pela voz pt-BR do Windows (a Microsoft Maria, pelo System.Speech, nada baixado) e os bipes,
    a prévia com a caixa do que fazer (para gravar sem fone), a maior resolução que a webcam aceitar (até 4K no modelo,
    até 1080p no movimento, onde o MediaPipe reduz a imagem para 256 px), a parede branca ou verde no Modelo 3D e a
    duração do movimento à escolha. O volume geral do Windows não é mexido. O rosto e as mãos pela webcam ficam para
    a fila da captura (M1 a M8).
  - **O rosto e busto pela webcam** (sugestão do usuário, aval): a webcam comum dá muito mais detalhe de perto (sentado
    a 70 cm, numa cadeira giratória, volta inteira ou meia volta). A escala sai das pupilas (os pontos 2 e 5 da pose,
    triangulados das fotos com as poses do COLMAP; 6,3 cm de média, ou a medida da pessoa); nada novo foi baixado.
  - **O recorte da pessoa, o rosto riscado e a webcam no Modelo 3D exato** (aval do usuário, "as três"): a máscara da
    pessoa em cada foto pelo mesmo `pose_landmarker_full.task` do app (nada baixado); os riscos de caneta do rosto saem
    das fotos da textura pelo código da grade de caneta do item 36g (`grade.py` e `inpaint.py`); o espelho da cabeça pelo
    plano do meio achado na própria malha; a webcam grava uma sessão do jeito 1 sem o ARCore. O celular continua o
    recomendado para o modelo (a webcam tem pouca resolução e lente pior).
- **04/11:**
  - **Captura pela webcam** (pedido 2, item 14, aval do usuário): o MediaPipe 1.2.2 num ambiente próprio
    (`tools/captura_webcam/.venv`, criado do Python 3.12 do projeto, fora do git), para não mudar as versões das outras
    ferramentas. O modelo `pose_landmarker_full.task` é o mesmo do app Android (Apache 2.0); nada foi baixado além do pip.
  - **Regra 14** (pedido do usuário): modelo 3D peça por peça. A casca única do TRELLIS.2/Pixal3D com a textura
    projetada ficou "colada" e pixelada no console (o fumante); a malha da IA vira régua e só a cabeça é aproveitada
    (`tools/asset3d/pecas/`).
  - **Movimento capturado:** a biblioteca CMU inteira em `<LOCAL_MOCAP_DIR>` (2.548 BVH, 4,2 GB, uso livre) e a
    seleção em `biblioteca/mocap/` (`tools/mocap/bvh_clipe.py` corta o take em clipe). O Mixamo ficou de fora: o
    navegador do app não entra na Adobe (ERR_SSL_VERSION_OR_CIPHER_MISMATCH). Decisão do usuário: só o CMU.
  - **No fumante, o TRELLIS.2 saiu com a cor toda preta** e o **Pixal3D acertou** (a mesma imagem de fundo preto;
    silhueta 0,684 contra 0,007, erro de cor 50 contra 98). A forma usada foi a do Pixal3D.
- **02/11:**
  - A **Claire em 1024** e o **Arthur em 512**, os dois do TRELLIS.2 na placa, entram no jogo. A decisão foi do usuário,
    no fim do teste. O Pixal3D foi testado e não foi adotado; fica como 2ª opção para a cor.
  - O **bug do ROCm 7.2 no RDNA4** foi contornado na placa pelo nó `comfyui_psx_projecao`, que divide as multiplicações
    grandes em fp32 dentro dos nós do TRELLIS.2 (a pesquisa do bug, seção 6). A textura não precisa mais da CPU.
  - O **Hunyuan3D** sai de vez, também dos testes de comparação (a decisão do usuário). Fica só o TRELLIS.2.
  - O **TRELLIS.2** vira o caminho dos assets 3D. A forma, a textura e a UV saem de uma rodada só, com a redução no
    Blender. O Hunyuan3D sai.
  - O **3DCodeVerse** foi apagado: nunca entregou um resultado decente.
  - A **regra 13** (a pedido do usuário): personagens e criaturas sem nenhum acessório e na pose do rig (braços a 35–45°,
    vão entre as pernas até a virilha, roupa curta nas juntas). No NanoBanana, a imagem antiga em A-pose como
    referência prende a pose (ele edita por cima); a pose sai certa com a folha de conceito primeiro e a silhueta
    `biblioteca_conceitos/hollow/referencias/guia_pose_rig.png` por último. Medido no rig (TRELLIS.2, 460 triângulos):
    a Claire de casaco curto foi de nota 145 para 98, sem a opção `--virilha`, e o ombro ao mirar abriu 11,5 cm em vez
    de 21 cm. O Arthur novo piorou (nota 125 a 248 contra 56): o joelho abre de 20 a 44 cm ao correr, e a causa ainda
    não foi achada.
  - Os mapas da regra 8 (o mapa do jogo, o catálogo de imagens, o mapa das IAs) e este arquivo (regra 9).
- **01/11:** o NanoBanana pelos agy para as imagens de origem e de conceito (regra 6); a imagem pensada para o asset 3D
  (regra 7).
- **16/10:** o PyTorch AMD ROCm no Windows, Stable Audio Open, Qwen3-Coder e Stable Fast 3D (`docs/IAS_AMD.md`).

## 5. As pesquisas

Cada uma tem as fontes, as datas e a tabela de "roda na placa?" e "licença comercial?".

| Data | Pesquisa | A conclusão |
|---|---|---|
| 04/11 | [App 3D, Filme 3D e webcam](pesquisas/2026-11-04_captura_app3d_filme3d.md) | O filtro 1€ primeiro na webcam; medir o SAM 3D Body; o GVHMR fica fora (pesos sem uso comercial e o SMPL); o LHM só depois de conferir a licença dos pesos |
| 02/11 | [IA de asset 3D completo](pesquisas/2026-11-02_ia_asset3d_completo.md) | TRELLIS.2 nativo (MIT) primeiro. Hunyuan-Paint, MeshAnything e Step1X ficam fora |
| 02/11 | [Animação e rig](pesquisas/2026-11-02_ia_animacao_rig.md) | SAM 3D Body (vídeo) e Kimodo (texto). AMASS e SMPL não podem por licença. O rig do PS1 não precisa de IA |
| 02/11 | [Efeitos e sprites](pesquisas/2026-11-02_efeitos_sprites.md) | Quase tudo por código na engine. FLUX.2 klein, Wan 2.2 5B e RIFE para testar. Faltam a mistura no sprite e mais atlas |
| 02/11 | [Low-poly de PS1 sem perder qualidade](pesquisas/2026-11-02_lowpoly_ps1_sem_perder.md) | A malha de 640 a 800 está certa; o gargalo é a textura. Rosto com mais área na UV, paleta por k-means, sem o Floyd-Steinberg (o PS1 já faz dithering); medir com o banco de testes (`qualidade_ps1.py`) |
| 02/11 | [Alternativas ao TRELLIS.2](pesquisas/2026-11-02_alternativas_trellis2.md) | Nenhuma IA aberta faz melhor nesta placa. O ruído da textura é o bug do ROCm 7.2 no RDNA4 (multiplicação em fp32 > 524 mil linhas). A saída: a textura na CPU ou a divisão das multiplicações (PR #17405) |
| 02/11 | [Workflows do PixelArtistry](pesquisas/2026-11-02_pixelartistry_workflows.md) | A receita da fonte (forma em 1536/2048, textura assada em 4096, depois a baixa) e o assado de AO servem; o WTiVo, o CuMesh e o codificador de malha são CUDA; o instalador não roda aqui |
| 02/11 | [O bug do ROCm no RDNA4](pesquisas/2026-11-02_bug_rocm_rdna4.md) | Sair do ROCm não ajuda (WSL e ZLUDA herdam o bug; DirectML parado; Vulkan não existe; a CPU funciona, mas lenta). O conserto é dividir linear, bmm, einsum e matmul grandes (nó próprio). O ROCm 10.x para Windows existe, mas sem prova de que corrige |
| 02/11 | [Áudio e música](pesquisas/2026-11-02_ia_audio_musica.md) | ACE-Step 1.5 no ComfyUI na placa. Manter o Stable Audio Open (efeitos) e o Kokoro (voz). Stable Audio 3 como 2º motor de ambiente |
| 11/11 | [Quantos NPCs o PS2 aguenta](pesquisas/2026-11-11_npcs_ps2.md) | As specs batem; as contagens de jogos comerciais (RE4, MGS3, Dynasty Warriors, Hitman) não têm fonte e ficaram fora. O documento da Sony de 2003 dá a média medida (52 mil polígonos por quadro, a VU1 em 56%). Entrou na seção 34 do manual do PS2, com os números medidos na engine |
| 14/11 | [O kit oficial do PS2 (Sony) contra a engine](pesquisas/2026-11-14_sdk_ps2_sony.md) | Os 10 itens do kit (a toolchain EE 3.2, a Runtime Library, o gerador de disco, o ProDG e o Analisador) contra o equivalente livre e o que a engine já tem. Nada da Sony baixado. Coberto: o GCC 15.2 e quase toda a runtime. Na fila depois do P08: o ps2link no console, o gprof, o Doppler pelo ps2snd (fecha a DT-482), os contadores, a linha do tempo do quadro, o leitor assíncrono e a ordem da ISO |
| 14/11 | [O modelo Claude Code Game Studios](pesquisas/2026-11-14_claude_code_game_studios.md) | Modelo MIT de "estúdio" (49 agentes, 78 skills, 18 hooks) para Godot, Unity, Unreal e Web, sem nada do hardware do PS1/PS2. Não instalar no projeto (troca o CLAUDE.md e os hooks); aproveitáveis, com aval: os modelos de design, o conferidor da lore, o playtest, a acessibilidade e o soak test. Falta só o jq, que é opcional |
| 11/11 | [O artigo do jogo de PS2 no kit de Linux](pesquisas/2026-11-11_ps2_linux_artigo.md) | O diagrama de blocos e as lições, traduzidos para o Windows: medir na engine (não nos limites do PS2GL alfa), cortar o triângulo perto da câmera, a lógica pelo VSync. Entrou na seção 66 do manual do PS2 e nas regras do PS2 (1 e 5b) |
| 16/11 | [Geração procedural no PS2](pesquisas/2026-11-16_geracao_procedural_ps2.md) | A engine do PS2 não gera nada no jogo: o terreno vem da imagem de altura (o `Ps2Terreno`, ou a foto pelo Depth-Anything), os objetos do Lua em lugares escritos à mão. Propostos: o terreno por regra no Studio (GP1), espalhar objetos (GP2), o detalhe na hora no console (GP3, depois do P14), as texturas por regra (GP5); as salas sorteadas (GP4) paradas. Esperando o aval |
| 17/11 | [O Three.js nas engines e no Studio](pesquisas/2026-11-17_threejs_engines.md) | No PS1 não dá (sem ponto flutuante, 2 MB, sem interpretador); no PS2 um JavaScript roda (o AthenaEnv, QuickJS), mas o Three.js não tem WebGL lá e repetiria o C que já existe. As ideias (grafo de cena, câmera, glTF, animação) já existem na engine com outro nome. No Studio dá pelo WebView (Avalonia 11.4), mas não vale: desenha melhor que o console. Propostos TJ1 e TJ3 (documentos); TJ2 não recomendado. Esperando o aval |
| 20/11 | [O porte de teste do Half-Life 2 (Xbox) para o PS2](pesquisas/2026-11-20_port_hl2_ps2.md) | A estação (`d1_trainstation_01`: 6.160 faces, 12.500 vértices, 338 materiais) cabe no PS2. O `.xz_` é JCALG1 (não LZX), e o `xzptool` o abre com o hash conferido. A luz do Xbox está no lump 53. As ferramentas já estão na máquina (`<LOCAL_PORT_DIR>\0_FERRAMENTAS`). Decididos: 30 fps fixos (exceção), luz nos vértices com 2 passadas por material, física e esquadrões reduzidos, boca parada. Bloco HL na fila, depois da retomada de 18/11. Prompt corrigido em `docs/ps2/HL2_PROMPT_MESTRE.md` |
| 28/11 | [As IAs que faltam (CT4)](pesquisas/2026-11-28_ias_que_faltam_ct4.md) | Partes: nenhuma aberta com uso comercial e AMD (PartPacker não comercial, Hunyuan3D-Part exclui países; OmniPart, HoloPart e PartCrafter a conferir); a regra 14 segue à mão. Voz: o Qwen3-TTS (Apache-2.0, português, a voz desenhada) o 1º a medir, o Chatterbox o 2º. Rosto: o Rhubarb (MIT, CPU, modo fonético) para o PS1 e o PS2. Nada baixado: a medida espera o sim do usuário |

## 6. Como fazer uma pesquisa nova

1. **Contexto:** leia este arquivo, o [IA_LOCAL_MAPA.md](IA_LOCAL_MAPA.md) e as pesquisas da mesma área.
2. **Para cada modelo, responda:**
   - o que entrega;
   - a VRAM e o tempo publicados;
   - as dependências que quebram na AMD (CUDA, flash-attn, xformers, nvdiffrast, spconv, pytorch3d, bitsandbytes,
     TensorRT);
   - se há relato em ROCm, Windows, DirectML ou CPU;
   - se tem nó no ComfyUI (nativo desde qual versão, ou de terceiros);
   - a **licença do código, dos pesos e dos dados de treino** (o jogo é comercial; a licença que exclui países também
     conta).
3. **Antes de baixar:** confira no disco o que já existe (a pasta `comfy_extras` e os modelos de workflow do ComfyUI).
4. **Onde gravar:** em `docs/pesquisas/<data>_<tema>.md`, com uma linha na tabela da seção 5.
5. **Depois de testar:** a medida vai para o `IA_LOCAL_MAPA.md`, e a decisão para a seção 4.
