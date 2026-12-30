# Efeitos 2D do Hollow Creek: o que a engine já faz, o que a IA local pode gerar e o que é código

Pesquisa feita em 02/11/2026. Só pesquisa e leitura: nada foi instalado, baixado ou mudado.
Máquina: RX 9060 XT (gfx1200) 16 GB, 32 GB de RAM, Windows 11, ComfyUI portátil AMD 0.43 (PyTorch 2.9.1 + ROCm 7.2.1).
Valem as limitações das pesquisas anteriores (`pesquisa_ia_asset3d_completo.md`, `pesquisa_ia_animacao_rig.md`): no ROCm do
Windows, o que é extensão CUDA (CuPy, TensorRT, flash-attn) não roda; licença com "não comercial" está fora.

---

## 0. Resumo em 5 frases

1. **A maior parte dos efeitos que o jogo pede já existe e é feita por código**, não por imagem: chuva, respingo, poças, raio,
   relâmpago, neblina animada, sangue, faísca, poeira, fogo do corpo, granulação, distorção, rastro, tremor, escurecer e texto
   tremendo. Isso é o certo no PS1: um ponto ou uma linha custa quase nada de VRAM e de tempo.
2. **A IA só vale para efeitos com forma** (fogo de lampião, fumaça grossa, vapor, insetos, corvo, mancha de sangue na parede,
   explosão), e mesmo aí a saída final cabe em 16x16 a 64x64 com 15 cores. Nesse tamanho, um gerador de fogo/fumaça **por código**
   (ruído animado em Python) fica tão bom quanto a IA, já sai em loop perfeito e sem risco de licença.
3. **A IA de vídeo que cabe e tem licença comercial é o Wan 2.2 TI2V-5B (Apache-2.0)**, com a função "primeiro e último quadro"
   para o loop; mas a AMD documenta cores corrompidas desse modelo em placas RDNA4 (contorno: `--lowvram --disable-pinned-memory`).
   Para imagem parada, o **FLUX.2 [klein] 4B (Apache-2.0, ~8 GB)** e o FLUX.1-schnell que já está no disco servem; o RIFE (MIT)
   faz os quadros do meio.
4. **Dois limites da engine pesam mais que a IA:** o jogo aceita **8 atlas de sprite** e o Hollow já usa **7** (chama, corvo, gota,
   lâmpada, moscas, mosquitos, vapor); e o sprite no mundo (`sprite3d.c`) é desenhado **sem mistura** (opaco, com a cor 0 transparente),
   então fogo e faísca em sprite não "somam luz" hoje. As duas coisas são mudança de engine e pedem debate e aval (regra 1).
5. **Primeiro para o Ato 1:** usar o que existe (chuva + poças + raio + neblina + granulação), e só depois discutir (a) a mistura
   aditiva no sprite e (b) juntar várias animações num atlas só.

---

## 1. O que JÁ existe na engine (lido no repositório)

| Módulo | Efeito | Como é feito | Autoteste |
|---|---|---|---|
| `weather.c/.h` | **Chuva** (riscos somados, B+F, até 96), **respingo** no chão, **neve**, **folhas** (triângulos girando), vento | código, caixa toroidal de 4 m em volta da câmera; `"clima"` no `rooms.json`, `clima chuva 80` no script | `WEATHERTEST` |
| `weather.c` | **Raio** (linha quebrada com galho, clarão, neblina piscando, trovão no atraso certo) | código; `raio [metros] [força]` | `BOLTTEST` |
| `weather.c` | **Poças** (brilho do céu, 3 anéis por gota, clarão e raio espelhado; sem refletir o cenário) | código; `"pocas"` no `rooms.json` | `PUDDLETEST` |
| `screen_fx.c/.h` | **Relâmpago** (clarão B+F que apaga), **rastro** (tela anterior a 50 %), **distorção** (faixas de 2 linhas em onda), **granulação de filme** (pontos +/-, tremor de brilho, risco vertical), **escurecer rápido** entre câmeras, **frestas do armário** | código, primitivas na raiz da OT | `RELAMPAGOTEST`, `SCREENFXTEST` |
| `impact.c/.h` | **Sangue**, **faísca** (soma), **poeira** (meio transparente), **respingo de água**, **fogo de corpo queimando**, **brilho do cano** | código, 48 pontos (TILE de 2–3 px) | `FOGOTEST` e o do combate |
| `fog_layer.c/.h` | **Neblina em bitmap animada** (textura 8–128 repetida pela "texture window", UV andando, os 4 modos ABR) | código + uma textura pequena | – |
| `atmosphere.c` | Neblina da GTE (cor por distância), cor do fundo, FOV | GTE de verdade | – |
| Paleta animada (`PALCYCLETEST`) | **Água correndo, fogo, neon** girando cores da CLUT de uma textura da sala | código; só manda poucas cores à VRAM | `PALCYCLETEST` |
| `room_render.c` | Lanterna (cone, sombra), corpo queimando (escurece até o carvão + laranja somado), objeto com **mistura** (DT-421: vidro, fumaça, fogo em malha), reflexo de metal | código | `FLASHTEST`, `FLASHSHADOWTEST` |
| `sprite3d.c/.h` | **Sprite no mundo** (billboard cilíndrico/esférico, animação por fps, 8 direções), até **32 ao mesmo tempo**, **8 atlas**, atlas ≤128 em 8 bits, maior em 4 bits | quadros PNG em `assets/sprites/<nome>/` → `spr_NN.tim` | – |
| Sprites do Hollow | `chama` 7×16x32, `corvo` 5×24x24, `gota` 9×8x32, `lampada` 9×16x16, `moscas` 7×24x24, `mosquitos` 7×16x16, `vapor` 7×24x32 | **feitos por código** em `projects/ValeDoEspinho/ferramentas/texturas_pixel.py` | – |
| `font.c/.h` | Texto: aparecer, máquina de escrever, **piscar**, deslizar, **tremer**, **onda** | código | – |
| `health_hud.c` | Barra de vida com piscar/tremor no golpe, veneno | código | – |
| Scripts (`docs/SCRIPTS.md`) | `relampago`, `distorcer`, `rastro`, `tremer` (trauma da câmera), `escurecer`/`clarear`, `queimar_inimigos`, `virar_sprite`, `clima`, `raio` | – | – |

**O que falta (achado na leitura):**
- Sprite com **mistura** (aditivo para fogo/faísca, meia para fumaça): `sprite3d.c` não chama `setSemiTrans`; só o `impact.c`, o clima
  e o objeto 3D com DT-421 misturam.
- **Luz que pisca**: `docs/LUZES_PONTUAIS.md` diz "As luzes são fixas: não piscam nem se movem". O sprite `lampada` pisca, a luz da sala não.
- **Tela de dano** cheia (vermelho somado/vinheta): não achei; hoje é a barra piscando + `tremer`. (Seria uma cópia do `ScreenFx_Lightning` com cor vermelha: P.)
- **Fumaça** como partícula (só há o sprite `vapor` e a mistura em malha).
- **Folhas caindo** só no clima; não há "milho balançando" como efeito de tela (é malha/vento).
- **Atlas:** 7 de 8 em uso no Hollow. Cada pasta de sprite é um atlas com uma animação só.

---

## 2. IAs que geram quadros de animação (com fontes e datas)

| IA | O que entrega | VRAM | AMD/ROCm Windows, ComfyUI 0.43 | Licença | Serve para efeito de PS1? |
|---|---|---|---|---|---|
| **FLUX.1-schnell** (já no disco, GGUF) | imagem parada; uma "folha" de 4–8 quadros num pedido só (consistência fraca) | ~8–12 GB em GGUF | nativo, já usado na máquina | Apache-2.0 | sim para **quadro-chave** (forma do fogo, mancha de sangue, ícone) |
| **FLUX.2 [klein] 4B** (BFL, 15/01/2026) | imagem e edição por referência (bom para "o mesmo objeto, outro quadro") | ~8 GB (outra fonte diz ~13 GB no Base) | nativo no ComfyUI desde o lançamento; sem relato AMD específico | **Apache-2.0** (os 9B são não comerciais) | sim; é o melhor candidato a gerar quadros parecidos entre si. Não está baixado |
| LoRA de spritesheet: `svntax-dev/pixel_spritesheet_4walk_small_lora_v1` | grade 4x4 de personagem 32x32 andando | – | LoRA comum | Apache-2.0 | personagem, não efeito |
| LoRA `Mystic07/flux-lora-spritesheet` | folhas estilo LPC | – | – | herda o FLUX.2 klein **9B** (não comercial) | **não** |
| LoRA `deAPI-ai/pixelartdotfluxlora` | pixel art | – | – | FLUX.1-dev **não comercial** | **não** |
| **AnimateDiff** (SD 1.5, módulo v3 ~1,6 GB) | 16 quadros (~2 s) | ~6–10 GB | nó AnimateDiff-Evolved é PyTorch puro; sem relato de falha AMD achado | código Apache-2.0; o README é citado como "uso acadêmico" e o checkpoint SD1.5 é OpenRAIL-M: **conferir antes** | fraco: quadros borrados e o loop não fecha sozinho |
| **Wan 2.2 TI2V-5B** (Alibaba, jul/2025) | vídeo curto de texto ou imagem; com **FLF2V** (primeiro e último quadro) dá loop | 8 GB com o offload do ComfyUI; scripts oficiais pedem 24 GB | nativo; **a AMD documenta "visual corruption and abnormal colors" desse modelo em RX 9070 GRE / R9700**; contorno `--lowvram --disable-pinned-memory` | **Apache-2.0** | sim para **fogo, fumaça, vapor, água** de fundo preto; a melhor IA de vídeo para ele |
| **LTX-2.x** (Lightricks, 2026) | vídeo; 22B | 32 GB documentado; 16 GB com GGUF/FP8 e loaders de pouca VRAM | relato de RX 9070 XT: ~5–8 min por clipe de 20 s (LTX 2.3) | **LTX-2 Community**: grátis abaixo de US$ 10 milhões/ano de receita | possível, mas pesado e com teto de receita |
| **HunyuanVideo 1.5** (Tencent, 24/11/2025 no ComfyUI) | vídeo 8,3B | ~14 GB com offload | nativo | Tencent Community: **restrições por região** (os outros Hunyuan excluem UE, Reino Unido, Coreia) | evitar (mesma licença que já pesou no Hunyuan3D) |
| **RIFE** (Practical-RIFE, hzwer) | **quadros do meio** entre dois quadros (2 quadros → 4 → 8) | < 2 GB | no pacote `ComfyUI-Frame-Interpolation` (MIT); o RIFE é PyTorch puro; o pacote usa CuPy só em outros modelos e tem o modo `taichi` para "non-CUDA" (experimental) | **MIT** | sim: suaviza 3–4 quadros-chave da IA ou desenhados. **Não** usar o `ComfyUI-Rife-TensorRT` (CC BY-NC-SA, e TensorRT é NVIDIA) |
| **FILM** (Google, ECCV 2022) | igual ao RIFE, melhor com movimento grande | ~2–4 GB | no mesmo pacote | Apache-2.0 | alternativa ao RIFE |
| **LayerDiffuse** (SDXL/SD1.5) | imagem com **alfa de verdade** (fumaça meio transparente) | ~8 GB | nó ComfyUI-layerdiffuse | repack diz CreativeML OpenRAIL-M; o original não mostra licença: **conferir** | não precisa: no PS1 o efeito vai em **fundo preto + mistura aditiva**, não com alfa |
| **EmberGen** (JangaFX, simulador, não IA) | flipbook de fogo/fumaça de verdade | GPU (Vulkan, roda em AMD) | – | **pago** para exportar | fora (custo) |
| **NanoBanana** (agy em Docker) | imagem; bom para conceito e quadro-chave | nuvem | – | termos do Google (já aceito na regra 6) | quadro-chave e conceito, seguindo `HOLLOW_LINGUAGEM_VISUAL.md` |

Nada de "IA de VFX flipbook" aberta e comercial foi achado: os geradores de flipbook são simuladores (EmberGen, Blender) ou
serviços pagos. **O Blender 5.0 que já está instalado faz fogo e fumaça por simulação (Mantaflow) e renderiza o flipbook em
fundo preto**, com loop por cruzamento dos últimos quadros: é a terceira via, sem IA e sem licença a pagar.

## 3. Texturas animadas e flipbooks em loop

Três jeitos de ter o loop, do mais barato ao mais caro:

1. **Por código (Python + numpy, CPU):** ruído animado que dá a volta (ruído 3D numa trilha circular no tempo, ou a soma de dois ruídos
   com cruzamento). Fogo = ruído subindo × máscara em gota × rampa preta→vermelha→amarela; fumaça = ruído lento × máscara redonda ×
   cinza. **O loop é perfeito por construção.** É o que o `texturas_pixel.py` já faz para os mosquitos e a chama.
2. **Paleta animada (já existe):** pinta-se a textura uma vez com um degradê e a engine gira as cores. Ótimo para fogo de lareira,
   água de calha, luz de TV. Custo quase zero (`PALCYCLETEST`).
3. **IA de vídeo (Wan 2.2 5B FLF2V) ou Blender:** gerar 2–4 s em fundo preto, achar o trecho que mais se parece no começo e no fim
   (diferença de pixels), cortar ali e cruzar os últimos 2–3 quadros com os primeiros. Depois reduzir.

## 4. Como reduzir ao PS1

- **Tamanho:** mosquito/faísca 8–16 px; chama de lampião 16x32; fumaça/vapor 24x32 a 32x32; explosão 48–64 px. Em 320x240, mais que
  64 px de efeito só em close.
- **Quadros:** 4 a 8 (fogo 6–8 a 12–15 fps; fumaça 4–6 a 6–8 fps; inseto 2–4). O RIFE ajuda a ir de 4 para 8 sem desenhar mais.
- **Cores:** efeito somado (fogo, faísca, vapor claro) vai bem em **4 bits (15 cores + a 0 transparente)**: o preto vira "não soma".
  8 bits só se o atlas for ≤128x128 (a regra do `Ps1Sprites.Lado8Bits`).
- **Os 4 modos ABR** (já documentados no `fog_layer.h`): 0 = B/2+F/2 (fumaça, vidro), **1 = B+F (fogo, faísca, raio, vapor
  iluminado)**, 2 = B−F (sombra, sangue escurecendo, mancha), 3 = B+F/4 (névoa leve, poeira). Na primitiva com textura, só misturam os
  texels com o **bit 15 (STP)**; o 0000h é transparente; com B+F, o preto da arte não aparece — por isso fogo em fundo preto.
- **VRAM:** 4 bits = largura × altura / 2 bytes. Ex.: 8 quadros de 32x32 = 4 KB; 8 quadros de 64x64 = 16 KB; mais 32 bytes da CLUT.
  Os 7 atlas do Hollow cabem em poucos KB; a VRAM (724 KB livres para o jogo) não é o gargalo. **O gargalo é o número de atlas (8).**
- **Tempo por quadro:** o orçamento é 526 linhas a 30 fps (263 a 60), medido pelo robô de QA. Cada sprite é 4 pontos na GTE + um
  POLY_FT4; o caro é a **área**: um pixel misturado faz a GPU ler o fundo antes de escrever. Um efeito grande na tela inteira (rastro,
  neblina cheia) pesa; vários sprites pequenos não. **Não vou pôr número de linhas por sprite**: isso tem de ser medido no gate
  (`SCREENFXTEST` já mede o custo de tela cheia; um teste novo mediria N sprites misturados).

## 5. Tabela por efeito

Legenda: **Código** = feito por programa (partícula, primitiva, ruído); **IA** = a arte dos quadros pode vir de IA; dificuldade
P/M/G é do que falta.

| Efeito | Já existe | Arte | IA indicada (se arte) | Falta / Dif. |
|---|---|---|---|---|
| Chuva | sim (`weather.c`) | código | – | nada |
| Respingo / ondas na poça | sim (clima, `IMPACT_RESPINGO`, poças) | código | – | nada |
| Relâmpago / raio | sim (`screen_fx`, `Weather_Bolt`) | código | – | nada |
| Neblina | sim (GTE + `fog_layer`) | código + textura 32–64 de ruído | ruído por código | nada |
| Sangue (gotas) | sim (`impact.c`) | código | – | nada |
| Mancha de sangue na parede/chão | não | **IA** ou pixel art | FLUX.1-schnell / FLUX.2 klein 4B / NanoBanana → pixelar 15 cores, decalque B−F | **P–M** (decalque é objeto plano com mistura, DT-421 já existe) |
| Faísca | sim (`impact.c`) | código | – | nada |
| Poeira | sim (`impact.c`) | código | – | nada |
| Fogo de corpo | sim (`IMPACT_FOGO` + escurecer) | código | – | nada |
| Chama de lampião / vela / fogueira | sprite `chama` (opaco) e paleta animada | **código** (ruído) ou IA | Wan 2.2 5B FLF2V ou Blender Mantaflow; RIFE | **M**: falta a **mistura aditiva no sprite** |
| Fumaça / vapor | sprite `vapor` (opaco); malha com mistura | código ou IA | Wan 2.2 5B / Blender | **M**: mistura B/2+F/2 no sprite; ou partícula nova no `impact.c` (P) |
| Insetos (mosquitos, moscas) | sim (sprites) | código | – | nada |
| Corvo | sim (sprite 5 quadros) | IA ou 3D→sprite | `ps1cli sprite render3d` de um .glb | nada |
| Folhas | sim (clima) | código | – | nada |
| Tiro (clarão do cano) | brilho 2x2 do cano; sem clarão | **código** (TILE/sprite 8–16 px, B+F, 1–2 quadros) | – | **P** |
| Impacto na parede (lasca, buraco) | faísca/poeira | código + decalque | IA para o buraco (16x16) | **P** |
| Explosão | não | IA ou Blender | Wan 2.2 5B / Blender + RIFE | **M** (sprite grande aditivo + `tremer` + `relampago`) |
| Lâmpada piscando | sprite `lampada`; **a luz da sala não pisca** | código | – | **M–G**: a luz é assada (cor pronta); piscar de verdade pede recalcular ou guardar 2 cores por vértice — debater |
| Tela de dano | barra pisca + `tremer` | código | – | **P** (clarão vermelho como o do relâmpago) |
| Transições | escurecer/clarear, corte rápido | código | – | **P** para novas (cortina, chuvisco de TV) |
| Texto tremendo / onda / piscando | sim (`font.c`) | código | – | nada |
| Distorção, rastro, granulação | sim (`screen_fx`) | código | – | nada |
| Água correndo / TV / neon | paleta animada | textura em degradê | IA para a textura base, depois degradê à mão | nada |

## 6. Pipeline proposto (quando houver arte de IA)

| # | Etapa | Onde roda | Ferramenta |
|---|---|---|---|
| 1 | Pedido com o bloco de estilo do `HOLLOW_LINGUAGEM_VISUAL.md`; efeito sozinho, **fundo preto** (aditivo) ou branco (opaco), sem cenário | – | – |
| 2 | Gerar: quadro-chave (FLUX/NanoBanana) **ou** clipe de 2–4 s (Wan 2.2 5B, FLF2V com o mesmo quadro no começo e no fim) **ou** Blender | **GPU** | ComfyUI / Blender |
| 3 | **Liberar a VRAM** (botão "Unload models" / `POST /free` do ComfyUI) antes do próximo modelo | – | – |
| 4 | Quadros do meio, se faltarem (4 → 8) | GPU (pequeno) | RIFE no `ComfyUI-Frame-Interpolation` |
| 5 | **Liberar a VRAM** de novo; daqui para baixo nada usa a GPU | – | – |
| 6 | Recortar (fundo → cor 0), centralizar, mesma âncora em todos os quadros | CPU | `ps1cli sprite recortar` / `encaixar --ancora` |
| 7 | Fazer o loop: achar o par de quadros mais parecido, cortar, cruzar 2–3 quadros | CPU | script Python (numpy) — não existe, P |
| 8 | Reduzir: tamanho final (16–64) **uma vez**, **uma paleta para todos os quadros** (15 cores), sem pontilhado no fogo | CPU | `ps1cli sprite pixelar --cores 15` / `paleta --de` |
| 9 | Prévia ampliada e olhar (o agente confere; o usuário aprova a arte) | CPU | `ps1cli sprite previa` |
| 10 | Montar o atlas no projeto | CPU | `ps1cli sprite projeto` |
| 11 | Build e gate (`verify.py`, a rodada do robô na sala que usa o efeito) e mostrar a saída real | CPU/emulador | skill `gates-e-provas` |

Ao rodar o ComfyUI no AMD: `--lowvram --disable-pinned-memory` (o contorno da AMD para o Wan 2.2 5B), `--reserve-vram 1.5`.

## 7. Recomendação para o Ato 1 (estrada na chuva, milharal, casa escura, lanterna)

1. **Agora, sem código novo:** estrada com `clima chuva 70–90` e vento, `pocas` nos buracos da estrada, `raio` com trovão em pontos
   do roteiro, neblina perto (9 m), granulação baixa, `relampago` + `tremer` nos sustos; mosquitos/moscas no milharal; `gota` nas
   calhas e `vapor` na casa. Tudo já existe e tem autoteste. Falta só pôr nas salas e medir no gate (rodada do robô).
2. **Primeira mudança a debater (M):** **mistura no sprite** (um campo `"mistura": "soma" | "meia" | "subtrai" | "quarto"` no
   `sprite.json`, ligando o STP da TIM no build, como o DT-421 já faz para objetos). Sem isso, a chama do lampião e o vapor ficam
   "recortados" e não brilham no escuro, que é o que mais vende a casa escura com lanterna.
3. **Segunda mudança a debater (M):** **várias animações num atlas** (ou subir o limite de 8), porque o Hollow já usa 7 de 8.
4. **Arte nova, por ordem:** (a) chama de lampião 16x32 × 8 quadros feita **por código** (ruído, loop perfeito) — a IA não ganha nada
   nesse tamanho; (b) clarão do tiro (código, P); (c) tela de dano vermelha (código, P); (d) manchas de sangue/lama como decalque
   (IA de imagem parada, depois pixelar); (e) só então testar o **Wan 2.2 5B** para fumaça da chaminé e explosão, já sabendo do bug de
   cor no RDNA4.
5. **Lâmpada que pisca de verdade (a luz, não o sprite):** fica para debate; a luz é assada e mudar isso mexe no custo da sala.

**O que precisa ser medido antes de prometer:** VRAM e tempo do Wan 2.2 5B e do FLUX.2 klein 4B nesta placa; se o RIFE roda sem CuPy
no ROCm do Windows; o custo em linhas de N sprites misturados (teste novo no gate).

## Fontes

- FLUX.2 [klein] (lançamento 15/01/2026, 4B em Apache-2.0, 9B não comercial, ~8 GB): [wiki BFL](https://github.com/black-forest-labs/flux2/wiki) · [card HF](https://huggingface.co/YuCollection/FLUX.2-klein-4B-bf16/blob/main/README.md)
- LoRAs de spritesheet: [svntax-dev (Apache-2.0)](https://huggingface.co/svntax-dev/pixel_spritesheet_4walk_small_lora_v1/blob/main/README.md) · [Mystic07 (base 9B)](https://huggingface.co/Mystic07/flux-lora-spritesheet) · [deAPI pixelart (FLUX.1-dev NC)](https://huggingface.co/deAPI-ai/pixelartdotfluxlora/blob/main/README.md) · [xocialize klein 4B](https://huggingface.co/xocialize/spritesheet-FLUX.2-klein-4B-lora)
- Wan 2.2 5B: [licença Apache-2.0 e VRAM (issoh)](https://www.issoh.co.jp/md/tech/9955) · [limitações Radeon ROCm 7.2 (cores corrompidas no Wan 2.2 TI2V 5B)](https://rocm.docs.amd.com/projects/radeon-ryzen/en/docs-7.2/docs/limitations/limitationsrad.html) · [ComfyUI no RX 9000 (AMD)](https://rocm.blogs.amd.com/artificial-intelligence/comfyui-radeon-9000/README.html) · [relato RX 9070 XT (Level1Techs)](https://forum.level1techs.com/t/my-experiences-with-comfyui-on-an-rx-9070xt/252735) · [ROCm oficial no ComfyUI Windows](https://blog.comfy.org/p/official-amd-rocm-support-arrives)
- FLF2V / loop: [ComfyUI Wiki FLF2V](https://comfyui-wiki.com/en/models/wan/flf2v) · [Wan 2.2 FLF2V (RunComfy)](https://www.runcomfy.com/comfyui-workflows/wan-2-2-flf2v-first-last-frame-video-generation) · [PainterFLF2V](https://www.runcomfy.com/comfyui-nodes/Comfyui-PainterFLF2V)
- LTX-2: [licença (HF)](https://huggingface.co/Lightricks/LTX-2.3/blob/main/LICENSE) · [ComfyUI LTX-2](https://comfy.org/workflows/model/ltx-2-3/) · [GGUF 2.5](https://huggingface.co/agosh/LTX-2.5-Comfy-GGUF)
- HunyuanVideo 1.5: [docs ComfyUI](https://docs.comfy.org/ja/tutorials/video/hunyuan/hunyuan-video-1-5) · [suporte nativo](https://comfyui.org/en/hunyuanvideo-15-native-support)
- AnimateDiff: [guia 2026](https://www.promptquorum.com/power-local-llm/animatediff-video-generation-guide-2026) · [nó ComfyUI](https://github.com/Nuked88/comfyui-animatediff)
- Interpolação: [ComfyUI-Frame-Interpolation (MIT, backend taichi para não CUDA)](https://github.com/Fannovel16/ComfyUI-Frame-Interpolation) · [RIFE MIT (vast.ai)](https://vast.ai/model/rife) · [Rife-TensorRT CC BY-NC-SA](https://www.comfyonline.app/comfyui-nodes/ComfyUI-Rife-TensorRT) · [FILM (arXiv 2202.04901)](https://arxiv.org/abs/2202.04901v2) · [FILM no ComfyUI Wiki](https://comfyui-wiki.com/en/models/frame-interpolation/frame-interpolation)
- LayerDiffuse: [repo](https://github.com/layerdiffusion/LayerDiffuse) · [repack SDXL (OpenRAIL-M)](https://huggingface.co/Geeknasty/LayerDiffusion-SDXL-Attn-Diff)
- EmberGen (exportar pede licença): [fórum JangaFX](https://forums.jangafx.com/t/save-flipbook-does-not-work-licensing-error-its-resolved-via-customer/248)
- Engine (repositório): `projects/MeuJogoPS1/include/{sprite3d,screen_fx,impact,fog_layer,weather}.h`, `src/sprite3d.c`, `src/impact.c`,
  `src/font.c`, `docs/SCRIPTS.md`, `docs/MANUAL_DE_USO.md` (clima, paleta animada, mistura DT-421), `docs/LUZES_PONTUAIS.md`,
  `.claude/skills/sprites-2d/SKILL.md`, `projects/ValeDoEspinho/assets/sprites/`, `projects/ValeDoEspinho/ferramentas/texturas_pixel.py`.
