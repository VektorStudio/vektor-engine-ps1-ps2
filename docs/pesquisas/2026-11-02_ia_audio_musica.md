# Pesquisa: IA de áudio e música para o jogo (02/11/2026)

Máquina: RX 9060 XT (gfx1200) 16 GB, 32 GB de RAM, Windows 11, ComfyUI portátil AMD **0.43.0** (PyTorch 2.9.1 + ROCm 7.2.1).
Valem as regras das pesquisas anteriores (`pesquisa_ia_asset3d_completo.md`, `pesquisa_ia_animacao_rig.md`, `pesquisa_efeitos_sprites.md`):
no ROCm do Windows, extensão CUDA (flash-attn obrigatório, xformers, TensorRT, CuPy) não roda; licença "não comercial" está fora;
licença Tencent "Community" exclui UE, Reino Unido e Coreia do Sul. Nada foi baixado nem instalado; só leitura e pesquisa.

---

## 0. O que já existe (conferido no disco)

### No ComfyUI 0.43 dele (nativo, sem nó da comunidade)

Lido em `ComfyUI/comfy/ldm`, `comfy_extras` e nos modelos de grafo do pacote `comfyui_workflow_templates_json` (0.1.126):

| O que há no código | Modelo de grafo pronto | Pesos que o grafo pede (nenhum está baixado) |
|---|---|---|
| `ldm/ace` (ACE-Step 1 e 1.5, `ace_step15.py`), `nodes_ace.py` | `audio_ace_step_1_5_split` / `_split_4b` / `_split_llm` / `_checkpoint`, `audio_ace_step1_5_xl_base` / `_sft` / `_turbo`, `audio_ace_step_1_t2a_instrumentals`, `audio_ace_step_1_m2m_editing` | turbo 2B: `acestep_v1.5_turbo.safetensors` 4,46 GB; XL turbo 4B: `acestep_v1.5_xl_turbo_bf16` 9,29 GB; VAE 0,32 GB; textos `qwen_0.6b_ace15` 1,1 GB e `qwen_4b_ace15` 7,8 GB |
| `ldm/audio` + `vae_sa3.py` (Stable Audio Open 1.0 **e Stable Audio 3**) | `audio_stable_audio_example` (Open 1.0), `audio_stable_audio_3_medium`, `_medium_base` | SA3 Medium 8,59 GB + `t5gemma_b_b_ul2` 1,11 GB + (opcional, só para reescrever o pedido) `qwen3.5_2b` 4,24 GB |
| `ldm/yue2`, `nodes_yue2.py` | `audio_yue2_text2music`, `audio_yue2_music_cover` | `yue2_3b_int8_convrot` 3,69 GB |
| `ldm/minimax_music`, `nodes_minimax_music.py` | `audio_minimax_music_3` | DiT fp16 4,58 GB (ou int8 2,33 GB) + texto int8 8,57 GB + VAE 0,2 GB |
| `ldm/mmaudio/vae` | — (só o VAE do MMAudio está no `sd.py`; o modelo MMAudio não tem nó nativo) | — |
| `nodes_audio.py` | — | Nós de edição: `TrimAudioDuration`, `AudioConcat`, `AudioMerge`, `AudioAdjustVolume`, `AudioEqualizer3Band`, `SplitAudioChannels`/`JoinAudioChannels`, `EmptyAudio`, `LoadAudio`, `SaveAudio`/`SaveAudioAdvanced`, `VAEDecodeAudioTiled` |

Os outros grafos de áudio da lista (`api_elevenlabs_*`, `api_fishaudio_*`, `api_bytedance_seed_audio*`, `api_heygen_*`) são **serviços pagos na nuvem**, não rodam local.
Não há TTS (voz) nativo no ComfyUI 0.43.

### No repositório

| Uso | O que roda hoje | Onde | Estado |
|---|---|---|---|
| Efeitos | Stable Audio Open 1.0 pelo diffusers no `tools/ia/rocm` (placa AMD), **VAE decodificado na CPU** porque a convolução transposta do VAE travava no ROCm do Windows (nota de 25/10 no código) | `tools/ia_workers/stableaudio_efeitos.py`, `projects/ValeDoEspinho/ferramentas/gerar_sons.py` | funciona; WAV 44,1 kHz estéreo → VAG mono 11025 Hz (PS1) |
| Música | ACE-Step 1.5 **turbo 2B, na CPU**, sem o LM (instrumental) | `tools/ia_workers/acestep_musica.py`, `tools/ia/acestep/codigo/checkpoints` (`acestep-v15-turbo`, `acestep-5Hz-lm-1.7B`, VAE), `gerar_musicas.py` (8 faixas do Hollow) | funciona; DT-111 diz "falta só ligar a placa AMD" |
| Corte de silêncio e rampa | `aparar_audio.py` (meio segundo de entrada/saída) | ValeDoEspinho/ferramentas | funciona |
| Voz | Kokoro-82M (Apache-2.0) pelo kokoro-onnx, na CPU, mono 11025 Hz → VAG | Produção IA | funciona |
| Transcrição | Whisper small | `tools/ia/modelos/whisper-small` | funciona |
| Voz dos NPCs | fonema por letra (16 fonemas, 768 bytes de Sound RAM, `Core/Audio/PhonemeVoice.cs`) | engine | funciona, sem IA |
| PS1 | VAG com laço (`ps1cli convert audio --laco`, emenda com rampa de 2 ms), música em CD-DA (FFmpeg) ou XA (8 músicas por arquivo, troca de canal), Sound RAM 512 KB com ~378 KB de área de sons | Studio / build | funciona, com gates (`MUSICTEST`, `SOUNDTEST`, `VagLacoTests`) |

**Conclusão do ponto 0:** o ComfyUI dele **já traz o código** do ACE-Step 1.5 (inclusive o XL), do Stable Audio 3, do YuE2 e do MiniMax Music 3. Ou seja, levar a música para a placa (a DT-111) não precisa de outro ambiente Python: basta baixar os pesos da Comfy-Org e usar o grafo pronto.

---

## 1. Música (pergunta 2)

| Modelo | O que faz | Qualidade relatada | VRAM / tempo | AMD/ROCm Windows | ComfyUI | Licença (código / pesos / dados) |
|---|---|---|---|---|---|---|
| **ACE-Step 1.5 turbo (2B)** — o que o projeto usa | texto (+ letra opcional) → música até minutos; BPM e tom; repaint, cover, edição | boa para instrumental; ótima velocidade (8 passos) | pesos ~4,7 GB; com LM 0,6B cabe em 8–12 GB | sem flash-attn obrigatório ("auto-detectado"); roda no PyTorch puro do ComfyUI | **nativo** (grafos `audio_ace_step_1_5_*`) | **MIT** (código e pesos); o cartão diz dados licenciados/livres e sintéticos (conferir). Música gerada é de quem gerou |
| **ACE-Step 1.5 XL (4B)**, base/SFT/turbo (abr/2026) | o mesmo, com mais qualidade de som | melhor que o 2B, segundo o projeto | ~9 GB de pesos; a tabela oficial põe **12–16 GB = "marginal"** (offload + quantização) e 16–20 GB "com offload para a CPU" | idem; 16 GB é o limite, precisa `--lowvram` | **nativo** (`audio_ace_step1_5_xl_*`) | MIT (segundo a página do ComfyUI; **conferir no cartão**) |
| ACE-Step 2 | — | **não existe** até hoje (não achei lançamento) | — | — | — | — |
| **Stable Audio 3** Small Music (459M) / **Medium (1,4B)** (20–26/05/2026) | texto → música **sem voz**; Small para loops e trechos curtos (até 2 min, roda até na CPU); Medium até 6:20, com inpainting e continuação | **muito bom em drone, ambiente e camadas atmosféricas** (o que o terror pede); fraco em ritmo rápido (drum'n'bass) e em estrutura de canção | Medium 8,6 GB + T5Gemma 1,1 GB; tempo baixo (segundos num M4) | é o mesmo motor do Stable Audio Open que já roda nele; **risco conhecido: o VAE no ROCm** (no Open 1.0 ele travava e o projeto decodifica na CPU) | **nativo** (≥ 0.22; grafo `audio_stable_audio_3_medium`) | **Stability Community License**: comercial grátis abaixo de **US$ 1 milhão/ano** de receita; acima, Enterprise. Dados: **"só dados licenciados"**. Large (2,7B) não tem pesos abertos |
| **YuE2-3B** (09/09/2026) | letra → canção com voz; plano em partitura ABC (melodia e acordes) editável; cover | bom em canção com voz | int8 3,69 GB; relatos de 8–16 GB no int8, 24 GB no bf16 | nativo, PyTorch puro (não provado em AMD) | **nativo** (`audio_yue2_*`) | **CC-BY-NC-4.0: NÃO comercial** → fora |
| **MiniMax Music 3** (pesos abertos 13–14/08/2026) | letra → canção completa | alta (é modelo comercial aberto) | original "requer CUDA", 22 GB com offload, 8 GB com streaming de camadas; no ComfyUI: DiT int8 2,3 GB + texto int8 8,6 GB | nativo no ComfyUI (sem relato AMD) | **nativo** (`audio_minimax_music_3`) | **conflito entre fontes**: "MiniMax-Music3 Community License" (comercial com exibição de marca e teto de US$ 20 milhões) × "CC BY-NC 4.0" em outro texto. **Ler o LICENSE do HF antes de usar** |
| **HeartMuLa-oss-3B** (jan/2026) | texto/letra → canção | boa (artigo arXiv 2601.10547) | ~3B (não medido) | sem relato AMD | nós da comunidade (não nativo) | **Apache-2.0** no repositório e nos pesos desde 20/01/2026; o **HeartTranscriptor** está como CC-BY-NC (não é preciso para gerar) |
| **SongBloom** (2025) | canção a partir de letra + 10 s de referência | boa em voz | — | sem relato AMD | nós da comunidade | **Apache-2.0** (código e pesos, no repositório oficial) |
| **DiffRhythm v1.2** (mai/2025) | letra → canção completa em segundos (1m35 / 4m45) | média | ≥ 8 GB com `--chunked` | sem relato AMD | nós da comunidade | **Apache-2.0** (código e pesos DiT); o DiffRhythm 2 não tem pesos |
| **LeVo / SongGeneration** (Tencent) | canção com voz | boa | — | — | nós da comunidade | licença própria Tencent; o único texto achado diz **"só pesquisa e educação"** → fora até ler o LICENSE |
| **MusicGen / AudioCraft** (Meta) | texto (+ melodia) → música curta | média hoje | baixa (small/medium) | roda em PyTorch | nós da comunidade | código **MIT**, pesos **CC-BY-NC 4.0** → fora |
| Stable Audio Open 1.0 (para música) | até 47 s | fraco para música | já roda | já roda | nativo | Community License (US$ 1 M) |

**Leitura para o jogo:** a trilha do Hollow é **instrumental** (ambiente, drone, tensão, perseguição, menu, créditos). Não precisa de canção com voz, então YuE2, MiniMax, SongBloom e DiffRhythm só serviriam para uma música de créditos cantada. Os dois que importam:
- **ACE-Step 1.5** (o que já se usa): MIT, sem teto de receita, controla BPM e tom (o que facilita o loop por compasso) e tem **repaint** (refazer só a emenda do loop).
- **Stable Audio 3 Medium/Small Music**: melhor em ambiente/drone e treinado só com dados licenciados, mas com o teto de US$ 1 milhão (o mesmo do Open 1.0, que o projeto já aceitou).

---

## 2. Efeitos sonoros (pergunta 3)

**Precisa de outra IA?** Não necessariamente: o modelo de música não faz bem porta, passo e tiro. Mas o Stable Audio (Open 1.0 ou 3 Small SFX) já cobre os efeitos. A IA nova só vale se for melhor e couber na licença.

| Modelo | O que faz | Qualidade | VRAM / tempo | AMD/ROCm | ComfyUI | Licença |
|---|---|---|---|---|---|---|
| **Stable Audio Open 1.0** (já usado) | texto → efeito até 47 s, 44,1 kHz | bom em efeito e ambiente; fraco em voz humana | ~5–6 GB; VAE na CPU (contorno do projeto) | **roda** (medido no projeto, com o contorno) | nativo | Community License (US$ 1 M); dados Creative Commons (Freesound/FMA) |
| **Stable Audio 3 Small SFX** (459M, mai/2026) | texto → efeito, até 2 min | relatado como **forte em efeito, foley e ambiente**, rápido | pequeno; roda **na CPU** | na CPU não depende do ROCm | nativo (grafo oficial no lançamento; no pacote dele só aparece o Medium — o Small precisa do grafo do site) | Community License (US$ 1 M); **dados licenciados** |
| Stable Audio Open Small (2025) | efeito curto, rápido | menor que o 1.0 | pequeno | CPU | nativo (mesmo motor) | Community License |
| **MMAudio** | vídeo (ou texto) → som sincronizado | muito bom em sincronia | ~6 GB | PyTorch | [kijai/ComfyUI-MMAudio](https://github.com/kijai/ComfyUI-MMAudio) | código MIT, **pesos CC-BY-NC 4.0** → fora |
| **HunyuanVideo-Foley** (ago/2025) | vídeo → foley | alto | grande | sem relato | nós da comunidade | Tencent Community: **exclui UE/Reino Unido/Coreia**, teto de usuários → evitar |
| **ThinkSound** | vídeo → som com "raciocínio" | bom | — | — | nós da comunidade | etiqueta Apache-2.0, mas o cartão diz **"Commercial use is NOT permitted"** → fora |
| AudioLDM 2 | texto → som | ultrapassado | ~6 GB | PyTorch | comunidade | pesos **CC-BY-NC-SA 4.0** → fora |
| Tango 2 | texto → som | bom em 2024 | ~6 GB | PyTorch | comunidade | pesos **CC-BY-NC-SA 4.0** (dados AudioCaps) → fora |
| MOSS (Audio/TTSD) | voz e diálogo | — | — | — | — | não confirmado nesta pesquisa |

Vídeo → som (MMAudio, Foley, ThinkSound) também não é o caso do jogo: os sons do PS1 são curtos e disparados por evento, não colados num vídeo. **Para efeitos, o Stable Audio continua sendo a escolha**, e o 3 Small SFX é a melhoria natural.

### Voz, gritos e grunhidos

| Modelo | O que faz | Português? | Sons não verbais | AMD / ComfyUI | Licença |
|---|---|---|---|---|---|
| **Kokoro-82M** (já usado) | TTS leve, na CPU | **sim (pt-BR)** | não | CPU (onnx); nós da comunidade | **Apache-2.0** |
| **Chatterbox / Chatterbox Turbo** (Resemble) | TTS com clonagem e emoção; Turbo com marcas `[laugh] [sigh] [gasp] [cough]` | o Multilingual tem pt | **sim, alguns** (suspiro, ofego, riso) | servidor de terceiros diz rodar em ROCm; nó [ComfyUI_Fill-ChatterBox](https://github.com/filliptm/ComfyUI_Fill-ChatterBox) (sem nota de AMD) | **MIT**; põe marca d'água inaudível (Perth) |
| **Dia 1.6B** (Nari Labs) | diálogo em inglês com marcas `(screams) (groans) (gasps) (inhales) (exhales) (sighs)` | **não** (só inglês) | **sim, o mais completo para grito e grunhido** | PyTorch; nós da comunidade | **Apache-2.0** |
| **Qwen3-TTS** 1.7B (jan/2026), com **VoiceDesign** (voz pela descrição) | TTS em 10 línguas | **sim** | não declarado (emoção e prosódia por texto) | flash-attn é opcional; vários nós: [flybirdxx/ComfyUI-Qwen-TTS](https://www.sourcepulse.org/projects/23232425) (Apache), [1038lab/ComfyUI-QwenTTS](https://github.com/1038lab/ComfyUI-QwenTTS) (GPL-3) | pesos **Apache-2.0** (cartão do HF) |
| Orpheus 3B | TTS emocional (`<laugh> <sigh> <groan>`) | não | sim | PyTorch | código Apache; pesos derivados do **Llama 3.2** (licença Llama: comercial até 700 M usuários, "Built with Llama") |
| StyleTTS 2 | TTS | não (inglês) | não | PyTorch | **MIT** (pede avisar que a voz é sintética) |
| F5-TTS / E2-TTS | clonagem | sim (com finetune) | não | PyTorch | código MIT, **pesos CC-BY-NC** → fora |
| XTTS-v2 (Coqui) | clonagem multilíngue | sim | não | PyTorch | **CPML não comercial**; a Coqui fechou, não há como comprar → fora |
| Fish Speech / S2 | clonagem | sim | — | — | pesos só pesquisa → fora |
| VibeVoice (Microsoft) | diálogo longo | — | — | — | situação dos pesos confusa (retirados/limitados) → não usar sem conferir |

Para **gritos, respiração e grunhidos de monstro**, TTS não é o melhor caminho: o Stable Audio já gera "heavy wheezing breathing", "woman screaming" (o `gerar_sons.py` já faz isso). O Dia é a opção de IA de voz para grunhido humano em inglês, mas o PS1 vai tocar esses sons a 11 kHz, curtos, onde a diferença some.

---

## 3. Tabela: roda na RX 9060 XT 16 GB no ComfyUI? / licença comercial?

| Modelo | Roda? | Por quê | Comercial? |
|---|---|---|---|
| ACE-Step 1.5 turbo 2B (nativo) | **Sim** (falta medir) | PyTorch puro no ComfyUI; ~5 GB + LM 0,6B | **Sim** (MIT) |
| ACE-Step 1.5 XL 4B (nativo) | **Com ajustes** | 9 GB de pesos; a tabela oficial diz "marginal" em 12–16 GB; `--lowvram`, LM na CPU | Sim (MIT, conferir) |
| Stable Audio 3 Medium (nativo) | **Com ajustes** | 8,6 + 1,1 GB cabem; o VAE pode travar no ROCm (como no Open 1.0) → decodificar em blocos (`VAEDecodeAudioTiled`) ou na CPU | **Com limite** (US$ 1 M/ano) |
| Stable Audio 3 Small SFX / Small Music | **Sim** | roda até na CPU | Com limite (US$ 1 M) |
| Stable Audio Open 1.0 | **Sim** (já roda) | VAE na CPU | Com limite (US$ 1 M) |
| YuE2-3B (nativo) | Com ajustes | int8 3,7 GB | **Não** (CC-BY-NC) |
| MiniMax Music 3 (nativo) | Com ajustes | int8 2,3 + 8,6 GB; original pede CUDA | **Conferir** (fontes divergem) |
| HeartMuLa 3B | Com ajustes (sem relato AMD) | nó da comunidade | Sim (Apache) |
| SongBloom / DiffRhythm 1.2 | Com ajustes (sem relato AMD) | nós da comunidade | Sim (Apache) |
| LeVo / SongGeneration | — | — | **Não** (só pesquisa, até prova em contrário) |
| MusicGen | Sim | leve | **Não** (pesos CC-BY-NC) |
| MMAudio | Sim | kijai | **Não** (pesos CC-BY-NC) |
| HunyuanVideo-Foley | Com ajustes | grande | Com limite (sem UE/UK/Coreia) |
| ThinkSound | — | — | **Não** |
| AudioLDM 2 / Tango 2 | Sim | leves | **Não** (CC-BY-NC-SA) |
| Kokoro | Sim (CPU, já roda) | — | **Sim** (Apache) |
| Chatterbox / Turbo | Com ajustes (CPU garantido; ROCm por terceiros) | nó Fill-ChatterBox | **Sim** (MIT, marca d'água) |
| Dia 1.6B | Com ajustes | PyTorch, sem relato AMD | **Sim** (Apache) |
| Qwen3-TTS | Com ajustes | flash-attn opcional (usar `sdpa`) | **Sim** (Apache) |
| Orpheus | Com ajustes | 3B | Com limite (Llama 3.2) |
| F5/E2-TTS, XTTS-v2, Fish | — | — | **Não** |

---

## 4. Pipeline de áudio proposto (pergunta 6)

```
[GPU] ComfyUI (um modelo por vez, cada grafo grava WAV em output/)
   música:  ACE-Step 1.5 turbo (BPM e tom fixos, duração = N compassos + 1 compasso de sobra)
   efeito:  Stable Audio Open 1.0 (ou SA3 Small SFX)  -> 44,1 kHz estéreo
   voz:     Kokoro (CPU, fora do ComfyUI, como hoje)
   POST /free {"unload_models": true, "free_memory": true} entre um tipo e outro
        |
[CPU] Python (soundfile/numpy, o mesmo do aparar_audio.py) + FFmpeg
   1. aparar silêncio (aparar_audio.py)
   2. loop sem clique: cortar no compasso (60/BPM*4*N s), cruzar o último compasso
      com o começo (cross-fade de potência igual, 50–200 ms na música; 2 ms já no VAG),
      ponto de corte num cruzamento por zero; se a emenda soar mal, ACE-Step "repaint"
      só na janela da emenda (volta para a GPU)
   3. normalizar: música em -16 a -18 LUFS (ffmpeg loudnorm, 2 passadas) com pico -1 dBFS;
      efeitos por pico (-1 dBFS), como o stableaudio_efeitos.py já faz (0,95)
   4. filtro passa-baixa antes de reduzir a taxa (evita o chiado do aliasing)
        |
[Studio/ps1cli, já existente]
   música CD-DA: 44,1 kHz 16 bits estéreo (cdrom_master.py)
   música XA:    37,8 kHz ou 18,9 kHz, 4 bits (psxavenc; 8 músicas por arquivo)
   efeito:       VAG mono 11025 Hz (ou 22050 nos importantes), com --laco nos ambientes
   voz:          VAG mono 11025 Hz; NPC segue no fonema (768 bytes)
   conferir Sound RAM (orçamento ~378 KB) no build/certificacao.txt
```

**GPU × CPU:** só a geração vai na GPU. O VAE do Stable Audio (no ROCm do Windows) vai na CPU ou em blocos (`VAEDecodeAudioTiled`). Corte, loop, normalização, troca de taxa e VAG/XA vão na CPU (são as ferramentas que o projeto já tem).

**Liberar a VRAM:** um tipo de modelo por lote (todas as músicas, depois todos os efeitos); entre lotes, `POST /free` no ComfyUI (ou o botão "Unload models"). Lançar com `--reserve-vram 1.5`; para o XL ou o SA3 Medium, `--lowvram` (descarrega para os 32 GB de RAM). Os text encoders grandes (Qwen 4B do ACE-Step, Qwen3.5 2B do reprompt do SA3) são **opcionais**: usar o Qwen 0.6B no ACE-Step e desligar o `use_reprompt` no SA3.

**Cuidado no loop:** a IA não sabe que a música vai repetir. Pedir BPM fixo, sem final ("no ending, no fade out"), e gerar 1 compasso a mais para servir de cauda do cross-fade. A troca de música por tensão (XA, canais) exige as duas variantes com o **mesmo tamanho e BPM**: gerar a calma e a tensa com a mesma semente e o mesmo BPM, ou fazer a tensa por repaint/cover da calma no ACE-Step.

---

## 5. Recomendação (pergunta 7)

1. **Música: ficar com o ACE-Step 1.5, mas passar para o ComfyUI na placa.** É o que já se usa, é MIT (sem teto de receita) e o ComfyUI 0.43 dele já tem o grafo nativo. Primeiro baixar só o **turbo 2B** + VAE + Qwen 0.6B (~6 GB, Comfy-Org) e medir uma faixa de 90 s na placa contra a CPU de hoje. Isso fecha o "falta ligar a placa" da DT-111 sem criar outro ambiente Python. O XL 4B só depois, se o 2B soar pobre (16 GB é o limite dele).
2. **Ambiente/drone: testar o Stable Audio 3 Medium como segundo motor**, só para as faixas de exploração (casa, milharal, porão), que é onde ele é mais forte. Licença igual à que o projeto já aceitou (US$ 1 M). Risco: o VAE no ROCm. Não trocar o ACE-Step: somar.
3. **Efeitos: manter o Stable Audio Open 1.0.** Trocar pelo **Stable Audio 3 Small SFX** só se, ouvindo lado a lado (já reduzidos a 11 kHz VAG), ficar melhor; ele roda até na CPU e foi treinado só com dados licenciados. Não usar MMAudio, ThinkSound, AudioLDM 2 nem Tango 2 (licença).
4. **Voz: manter o Kokoro** (pt-BR, Apache, CPU). Se faltar emoção ou voz desenhada pela descrição, o próximo é o **Qwen3-TTS VoiceDesign** (Apache, fala português). Para grito/grunhido, continuar com o Stable Audio; o Dia (Apache, só inglês) é a opção de IA de voz para isso, se um dia for preciso.
5. **Não baixar:** YuE2 (não comercial), MusicGen, MMAudio, F5-TTS, XTTS, Fish, LeVo (até ler o LICENSE). **MiniMax Music 3**: só depois de ler o LICENSE do HF (as fontes divergem).

Pela regra 1 do CLAUDE.md, qualquer download ou troca acima precisa da análise e do aval do usuário antes.

---

## Fontes

- Stable Audio 3: [Stability AI](https://stability.ai/news-updates/meet-stable-audio-3-the-model-family-built-for-artistic-experimentation-with-open-weight-models) · [análise Dubspot](https://blog.dubspot.com/stable-audio-3-review) · [Music Business Worldwide](https://musicbusinessworldwide.com/stability-ai-launches-new-audio-models-that-can-generate-6-minute-music-tracks) · [ComfyUI Wiki](https://comfyui-wiki.com/en/models/stable-audio)
- ACE-Step 1.5: [XL base no HF](https://huggingface.co/ACE-Step/acestep-v15-xl-base) · [release v0.1.6](https://github.com/ace-step/ACE-Step-1.5/releases/tag/v0.1.6) · [GPU_COMPATIBILITY.md](https://raw.githubusercontent.com/ace-step/ACE-Step-1.5/HEAD/docs/en/GPU_COMPATIBILITY.md) · [ComfyUI XL](https://comfyui.org/zh/ace-step-15-xl-commercial-grade-music) · [travamento do decode (NVIDIA)](https://github.com/ace-step/ACE-Step/issues/415)
- YuE2: [ComfyUI Wiki](https://comfyui-wiki.com/en/models/yue2) · [notícia 11/09](https://comfyui-wiki.com/news/2026-09-11-yue2-3b)
- MiniMax Music 3: [docs ComfyUI](https://docs.comfy.org/tutorials/audio/minimax/minimax-music-3) · [HF MiniMaxAI](https://huggingface.co/MiniMaxAI/MiniMax-Music3) · [mer.vin (diz NC)](https://mer.vin/news/minimax-music-3-is-open-weight-but-not-open-for-business/) · [NYU Shanghai (diz comercial)](https://rits.shanghai.nyu.edu/ai/minimax-opens-music-3-0-weights-no-territorial-carve-out-this-time/)
- HeartMuLa: [heartlib](https://github.com/HeartMuLa/heartlib) · [arXiv 2601.10547](https://arxiv.org/abs/2601.10547)
- SongBloom: [AGI-Research-Lab/SongBloom](https://github.com/AGI-Research-Lab/SongBloom) · DiffRhythm: [ASLP-lab/DiffRhythm](https://github.com/ASLP-lab/DiffRhythm) · LeVo: [tencent/SongGeneration](https://huggingface.co/tencent/SongGeneration) · [texto da licença (espelho)](https://huggingface.co/spaces/tencent/SongGeneration/commit/af26727fc8b989d65b8d072c61ff8455243ccb93)
- MMAudio: [ComfyUI-MMAudio](https://github.com/kijai/ComfyUI-MMAudio) · [cartão CC-BY-NC](https://huggingface.co/AEmotionStudio/mmaudio-models/blob/main/README.md) · HunyuanVideo-Foley: [repo](https://github.com/Tencent-Hunyuan/HunyuanVideo-Foley) · ThinkSound: [cartão](https://huggingface.co/backups/ThinkSound/commit/97c736d7ae83714dc2e2ccf0307f65e7f85d7f0d)
- Stable Audio Open: [artigo](https://arxiv.org/html/2407.14358v2) · [Open Small (espelho)](https://huggingface.co/joeriben/stable-audio-open-small)
- Voz: [Qwen3-TTS VoiceDesign](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign) · [ComfyUI-QwenTTS](https://github.com/1038lab/ComfyUI-QwenTTS) · [ComfyUI_Fill-ChatterBox](https://github.com/filliptm/ComfyUI_Fill-ChatterBox) · [Chatterbox Server com ROCm](https://github.com/BrunBrand/Chatterbox-TTS-Server-mt) · [licenças TTS (PromptQuorum)](https://www.promptquorum.com/power-local-llm/local-tts-voice-cloning-piper-coqui-xtts) · [dograh](https://www.dograh.com/feeds/blog/open-source-ai-voice-generator)
- AMD: [ComfyUI no RX 9000 (AMD)](https://rocm.blogs.amd.com/artificial-intelligence/comfyui-radeon-9000/README.html)
- Licenças de AudioLDM 2 (cvssp/audioldm2), Tango 2 (declare-lab), MusicGen (facebook/musicgen), Dia (nari-labs), Orpheus (canopylabs), F5-TTS e XTTS-v2: pelos cartões dos modelos no HF, conhecidos antes desta pesquisa; **não reabertos hoje** — conferir antes de usar.
