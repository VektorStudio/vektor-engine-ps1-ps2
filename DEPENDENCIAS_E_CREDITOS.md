# Dependências, Programas Necessários, Origem e Créditos — Vektor Engine (PS1 & PS2)

Este documento cataloga **todas as dependências, programas, toolchains, emuladores, bibliotecas, assets livres e módulos opcionais** usados pela **Vektor Engine (PS1 & PS2)**, com **links oficiais de download**, **notas de origem** e **licenças**.

> **Nenhum binário proprietário da Sony (BIOS), nenhum manual comercial em PDF e nenhum peso gigante de IA é empacotado neste repositório Git.** Todos os itens pesados ou opcionais têm seu link oficial e forma de instalação descritos abaixo (e em formato estruturado para IAs em [`deps.manifest.json`](deps.manifest.json)).

---

## 1. Programas Necessários no Sistema (Windows / Linux / macOS)

| Programa | Obrigatório para | Origem / Download Oficial | Licença |
|---|---|---|---|
| **.NET 8 SDK** (`8.0+`) | Compilar `Ps1EngineStudio.sln` (Studio Avalonia, Core, CLI, `Ps2Servidor`, Testes) | https://dotnet.microsoft.com/download/dotnet/8.0 | MIT |
| **Python 3** (`3.10+`) | Scripts de pipeline (`tools/`), `tools/verify/verify.py`, conversores e empacotamento | https://www.python.org/downloads/ | PSF |
| **Git** | Clonar o repositório e repositórios de referência (`bootstrap.ps1 -CloneRefs` / `bootstrap.sh --clone-refs`) | https://git-scm.com/downloads | GPL-2.0 |
| **GNU Make + GCC** | Compilar runtime/jogos PS1/PS2 e `lua_pc` (`w64devkit` no Windows / `build-essential` no Linux) | Windows: https://github.com/skeeto/w64devkit · Linux: `apt install build-essential make` | GPL / MIT |
| **FFmpeg** | Conversão de vídeo MPEG-2 (PS2 IPU), `.STR` (PS1 MDEC) e áudio WAV/OGG | https://ffmpeg.org/download.html (Linux: `apt install ffmpeg`) | LGPL / GPL |
| **Lua 5.4.6** | Validação de scripts Lua 5.4 do PS2 no PC (`tools/ps2_setup/lua_pc.sh`) | https://www.lua.org/ftp/lua-5.4.6.tar.gz *(SHA-256: `7d5ea1b9cb6aa0b59ca3dde1c6adcb57ef83a1ba8e5432c0ecd06bf439b3ad88`)* | MIT |
| **Blender** *(opcional)* | Edição avançada / exportação de malhas `.glb`/`.fbx` | https://www.blender.org/download/ | GPL-2.0+ |
| **Android SDK / Gradle 8.10+** *(opcional)* | Compilar o app Android complementar (`tools/ps2_captura_android/`) | https://developer.android.com/studio · https://gradle.org/releases/ | Apache-2.0 |
| **Docker** *(opcional)* | Ambiente containerizado Linux em `docker/linux-ci/` | https://www.docker.com/ | Apache-2.0 |

---

## 2. Toolchains e SDKs dos Consoles (PS1 e PS2)

| Componente | Console | Onde instalar (fora do Git) | Origem Oficial | Licença |
|---|---|---|---|---|
| **PSn00bSDK + `mipsel-none-elf-gcc`** | PlayStation 1 | `tools/toolchains/ps1` *(headers/fontes base clean-room já estão em `sdk/`)* | https://github.com/Lameguy64/PSn00bSDK | MPL-2.0 |
| **psxavenc** *(vídeo `.STR` / áudio `.XA`)* | PlayStation 1 | `tools/bin/` ou no `PATH` | https://github.com/WonderfulToolchain/psxavenc/releases | MIT / BSD |
| **ps2dev / ps2sdk** (`ee-gcc`, `iop-gcc`, `dvp-as`) | PlayStation 2 | `tools/ps2/ps2dev` (ou container `ps2dev/ps2dev`) | https://github.com/ps2dev/ps2dev/releases | AFL-2.0 / BSD |
| **ps2sdk-ports** *(Lua 5.4, zlib, libpng, etc. PS2)* | PlayStation 2 | Incluso nas releases do `ps2dev` ou clonado via `bootstrap` | https://github.com/ps2dev/ps2sdk-ports | MIT / AFL-2.0 / BSD |

---

## 3. Emuladores Suportados (para testes no PC)

| Emulador | Console | Origem Oficial | Nota sobre BIOS |
|---|---|---|---|
| **DuckStation** | PlayStation 1 | https://github.com/stenzek/duckstation/releases | Exige BIOS própria do usuário (`bios/SCPH1001.BIN`) ou OpenBIOS livre — **nunca versionar BIOS da Sony**. |
| **Play!** | PlayStation 2 | https://purei.org/downloads.php | Possui BIOS HLE própria (não exige dump de BIOS). |
| **PCSX2** | PlayStation 2 | https://pcsx2.net/downloads/ | Exige dump de BIOS própria do console do usuário (nunca versionar). |

---

## 4. Pacotes NuGet (.NET 8 — restaurados automaticamente por `dotnet restore`)

Origem: [NuGet.org](https://www.nuget.org/)

| Pacote | Versão | Uso no Projeto | Licença |
|---|---|---|---|
| `Avalonia` / `Avalonia.Desktop` / `Avalonia.Themes.Fluent` | `11.0.10` | Interface gráfica multiplataforma (Vektor Studio) | MIT |
| `Avalonia.AvaloniaEdit` | `11.0.6` | Editor de código embutido (Lua 5.4, C, `.ps1s`) | MIT |
| `Avalonia.Headless.XUnit` | `11.0.10` | Testes automatizados de interface sem janela física | MIT |
| `SkiaSharp` & `SkiaSharp.NativeAssets.Linux` | `2.88.7` | Renderização 2D, atlas de fontes, Viewport e prévias de textura | MIT |
| `CommunityToolkit.Mvvm` | `8.4.2` | Padrão MVVM nos ViewModels do Studio | MIT |
| `Microsoft.Web.WebView2` | `1.0.3179.45` | Painéis web internos opcionais no Windows | BSD / WebView2 SDK |
| `System.Windows.Extensions` | `10.0.12` | Extensões de sistema no Windows | MIT |
| `Microsoft.NET.Test.Sdk` (`17.8.0`), `xunit` (`2.6.2`), `xunit.runner.visualstudio` (`2.5.4`) | — | Execução da suíte xUnit (`tests/`) | MIT / Apache-2.0 |

---

## 5. Dependências do Pacote Debian / Ubuntu (`.deb` `amd64`)

Os instaladores oficiais em **[Releases](https://github.com/VektorStudio/vektor-engine-ps1-ps2/releases/latest)** (`vektor-engine-ps1-lite_*_amd64.deb` e `vektor-engine-ps2-lite_*_amd64.deb`) declaram:
- **Obrigatórias (`Depends`):** `libc6`, `libgcc-s1 | libgcc1`, `libstdc++6`, `libx11-6`, `libice6`, `libsm6`, `libfontconfig1`, `zlib1g`, `libssl3 | libssl1.1`, `xdg-utils`.
- **Recomendadas (`Recommends` / `vektor-*-lite-setup`):** `libicu*`, `fonts-noto-color-emoji`, `pipewire-audio-client-libraries | pulseaudio-utils | alsa-utils`, `zenity | kdialog`, `make`, `python3`, `python3-venv`, `python3-pip`, `ffmpeg`, `curl`, `unzip`, `git`, `adb`, `blender`, `pkexec`, `lua5.4` (PS2).

---

## 6. Áudio, SoundFont, Fontes, Texturas e Bibliotecas Embutidas

| Componente | Onde fica | Origem Oficial / Autoria | Licença |
|---|---|---|---|
| **FluidR3_GM SoundFont** (`FluidR3_GM.sf2`, ~141 MB) | Baixado fora do Git por `python tools/ps2_setup/soundfont.py` (ou `apt install fluid-soundfont-gm`) | Frank Wen · Pacote oficial Debian: https://deb.debian.org/debian/pool/main/f/fluid-soundfont/fluid-soundfont-gm_3.1-6_all.deb *(SHA-256: `9965fbcc6acee17d6f72b685d28c7f968ec64eba14645445b476d5c6cc2eee4c`)* | MIT |
| **Fontes tipográficas** (ex.: *Press Start 2P*) | `tools/fonts/` (incluídas no repo) | Google Fonts / fontes abertas (cada pasta mantém seu arquivo `OFL.txt` / licença original) | SIL OFL 1.1 |
| **Tiny Texture Packs e Texturas Base** | `tools/texture_packs/` (incluídas no repo) | Screaming Brain Studios & packs CC0 (veja `LICENCA.txt` em cada pasta) | CC0 1.0 |
| **libmpeg (PS2 IPU)** | `engines/ps2/modelo3d/src/libmpeg/` | Eugene Plotnikov (PS2SDK / SMS) | AFL-2.0 / BSD |
| **Bundle de certificados raiz** | `engines/ps2/modelo3d/src/raizes_mozilla.pem` | Mozilla NSS CA Certificate Store (https://curl.se/docs/caextract.html) | MPL-2.0 |
| **Vídeos de marca Vektor Engine** | `engines/marca/rumble_dex*.mp4` | Material autoral Vektor Studios (pode ser desativado por projeto com `"semMarcaEngine": true`) | GPL-3.0-or-later |

---

## 7. App Android Complementar (`tools/ps2_captura_android/`) — Modelos Baixados sob Demanda

O APK pronto está publicado em **[Releases (`v1.0.0`)](https://github.com/VektorStudio/vektor-engine-ps1-ps2/releases/latest)**. Para compilar do código-fonte, rode `sh tools/ps2_captura_android/baixar_modelos.sh` (confere SHA-256 em `modelos.sha256`):

| Modelo | Finalidade | Origem Oficial | Licença |
|---|---|---|---|
| **MediaPipe Pose Landmarker (full)** | Captura de esqueleto corporal | https://storage.googleapis.com/mediapipe-models/pose_landmarker/pose_landmarker_full/float16/latest/pose_landmarker_full.task | Apache-2.0 |
| **MediaPipe Face Landmarker** | 52 blendshapes faciais (modo Filme 3D) | https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/latest/face_landmarker.task | Apache-2.0 |
| **MediaPipe Hand Landmarker** | 21 pontos por mão | https://storage.googleapis.com/mediapipe-models/hand_landmarker/hand_landmarker/float16/latest/hand_landmarker.task | Apache-2.0 |
| **MediaPipe Selfie Segmenter** | Recorte de silhueta | https://storage.googleapis.com/mediapipe-models/image_segmenter/selfie_segmenter/float16/latest/selfie_segmenter.tflite | Apache-2.0 |
| **MediaPipe EfficientDet-Lite0** | Detecção de objeto | https://storage.googleapis.com/mediapipe-models/object_detector/efficientdet_lite0/int8/latest/efficientdet_lite0.tflite | Apache-2.0 |
| **Vosk PT-BR Small (`0.3`)** | Comandos de voz offline em português | https://alphacephei.com/vosk/models/vosk-model-small-pt-0.3.zip | Apache-2.0 |

---

## 8. Módulos e Modelos Opcionais de IA Local (Baixados sob Demanda pelo Usuário)

Nenhum peso de IA acompanha o repositório. Todos são **100% opcionais** e gerenciados pelo catálogo em `src/Ps1Engine.Core/Producao/ia_*_catalogo.json`:

| Módulo / Modelo | Finalidade | Origem Oficial | Licença / Observação |
|---|---|---|---|
| **llama.cpp** (`b11580`) | Runtime local de LLMs GGUF (CPU/Vulkan) | https://github.com/ggml-org/llama.cpp | MIT |
| **stable-diffusion.cpp** | Runtime local de geração de imagem (Vulkan) | https://github.com/leejet/stable-diffusion.cpp | MIT |
| **Qwen2.5 1.5B Instruct GGUF** | Ideação e assistência textual | https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF | Apache-2.0 |
| **Qwen2.5-Coder 14B GGUF** | Geração local de scripts Lua / C | https://huggingface.co/Qwen/Qwen2.5-Coder-14B-Instruct-GGUF | Apache-2.0 |
| **Qwen3-Coder 30B A3B GGUF** | Geração avançada de código (MoE) | https://huggingface.co/unsloth/Qwen3-Coder-30B-A3B-Instruct-GGUF | Apache-2.0 |
| **FLUX.1-schnell GGUF + T5/CLIP/VAE** | Artes e capas em alta fidelidade | https://huggingface.co/city96/FLUX.1-schnell-gguf | Apache-2.0 |
| **Stable Diffusion 1.5 + LCM-LoRA** | Texturas e artes leves | https://huggingface.co/second-state/stable-diffusion-v1-5-GGUF | OpenRAIL-M / OpenRAIL++ |
| **Kokoro 82M (`kokoro-onnx`)** | Síntese local de falas | https://github.com/thewh1teagle/kokoro-onnx | Apache-2.0 / MIT |
| **Depth-Anything V2 Small (ONNX)** | Mapa de profundidade / relevo de terreno | https://huggingface.co/onnx-community/depth-anything-v2-small | Apache-2.0 *(somente variante Small)* |
| **LaMa-ONNX** | Inpainting / preenchimento de fundo | https://huggingface.co/Carve/LaMa-ONNX | Apache-2.0 |
| **TripoSR** | Malha 3D a partir de imagem | https://github.com/VAST-AI-Research/TripoSR · https://huggingface.co/stabilityai/TripoSR | MIT |
| **ACE-Step 1.5** | Música instrumental por IA | https://github.com/ace-step/ACE-Step-1.5 | MIT |
| **PyTorch (CPU / CUDA / AMD ROCm)** | Runtime Python para workers 3D/áudio | https://download.pytorch.org/whl/cpu · https://repo.radeon.com/rocm/windows/rocm-rel-7.2.1 | BSD / ROCm |
| **Stable Fast 3D / Stable Audio Open** *(opcional AMD)* | 3D com UV / efeitos sonoros | Hugging Face (Stability AI — exige aceite e `HF_TOKEN`) | Stability AI Community License |
| **Hunyuan3D-2mini** *(opcional AMD)* | Malha 3D de alta definição | https://huggingface.co/tencent/Hunyuan3D-2mini | Tencent Hunyuan Community License *(com restrição territorial UE/UK/KR)* |

---

## 9. Repositórios Open-Source de Referência PS2 (Clonagem Opcional)

Clonados automaticamente (shallow `--depth 1`) via `scripts/bootstrap.ps1 -CloneRefs` ou `./scripts/bootstrap.sh --clone-refs`:

| Repositório | Destino Local (ignorado no Git) | URL Oficial | Finalidade |
|---|---|---|---|
| **AthenaEnv** | `engines/ps2/terceiros/referencias/AthenaEnv-main` | https://github.com/DanielSant0s/AthenaEnv | Referência de engine/script PS2 |
| **OpenKh** | `engines/ps2/terceiros/referencias/OpenKh-master` | https://github.com/OpenKh/OpenKh | Referência de formatos/docs PS2 |
| **ps2-tim2-tool** | `engines/ps2/terceiros/referencias/ps2-tim2-tool-main` | https://github.com/PS2HomeDeveloper/ps2-tim2-tool | Referência de conversão TIM2 |
| **ps2sdk-ports** | `engines/ps2/terceiros/referencias/ps2sdk-ports-master` | https://github.com/ps2dev/ps2sdk-ports | Bibliotecas auxiliares PS2SDK |
| **tyra** | `engines/ps2/terceiros/referencias/tyra-master` | https://github.com/h4570/tyra | Engine PS2 open-source de referência |

---

## 10. Referências Técnicas de Hardware (Documentação Pública)
- **PSX-SPX (nocash PlayStation Specifications):** https://problemkaputt.de/psx-spx.htm e https://psx-spx.consoledev.net/
- **PS2DEV Community Documentation:** https://ps2dev.github.io/
