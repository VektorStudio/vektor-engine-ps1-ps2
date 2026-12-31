<div align="center">

<img src=".github/assets/vektor_logo.png" alt="Vektor Engine Logo" width="150" />

# Vektor Engine

**Um editor e ecossistema moderno para criar jogos reais de PlayStation 1 e PlayStation 2.**

<p>
  <a href="https://github.com/VektorStudio/vektor-engine-ps1-ps2/actions/workflows/ci.yml"><img src="https://github.com/VektorStudio/vektor-engine-ps1-ps2/actions/workflows/ci.yml/badge.svg" alt="CI Build & Security Hygiene" /></a>
  <a href="https://github.com/VektorStudio/vektor-engine-ps1-ps2/releases/latest"><img src="https://img.shields.io/github/v/release/VektorStudio/vektor-engine-ps1-ps2?label=Linux%20.deb&color=2ea44f&style=flat-square" alt="Linux .deb Release" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0--or--later-2ea44f?style=flat-square" alt="License GPL-3.0-or-later" /></a>
  <img src="https://img.shields.io/badge/C%23%20%2F%20.NET-8.0-1f6feb?style=flat-square" alt=".NET 8.0" />
  <img src="https://img.shields.io/badge/C99%20%2B%20VU1%20%2B%20Lua-5.4-00599C?style=flat-square" alt="C99 + VU1 + Lua 5.4" />
  <img src="https://img.shields.io/badge/platform-Windows%20%7C%20Linux-2188ff?style=flat-square" alt="Platform Windows | Linux" />
  <img src="https://img.shields.io/badge/target-PlayStation%201%20%26%202-6f42c1?style=flat-square" alt="Target PlayStation 1 & 2" />
  <a href="https://vektorstudios.blogspot.com/"><img src="https://img.shields.io/badge/website-live-2ea44f?style=flat-square" alt="Website Live" /></a>
</p>

<p>
  <a href="https://livepix.gg/vektorstudios"><img src="https://img.shields.io/badge/%E2%99%A1%20SPONSOR-LIVEPIX-e91e8c?style=for-the-badge" alt="Sponsor LivePix" /></a>
  &nbsp;
  <a href="https://discord.gg/S6GFtdA4Z"><img src="https://img.shields.io/badge/JOIN-DISCORD-5865F2?style=for-the-badge&logo=discord&logoColor=white" alt="Join Vektor Studios Discord" /></a>
  &nbsp;
  <a href="https://github.com/VektorStudio/vektor-engine-ps1-ps2/releases/latest"><img src="https://img.shields.io/badge/DOWNLOAD-LINUX%20.DEB%20%2B%20APK%20(v1.0.0)-2ea44f?style=for-the-badge" alt="Download Linux .deb e Android APK" /></a>
  &nbsp;
  <a href="https://vektorstudios.blogspot.com/"><img src="https://img.shields.io/badge/SITE%20OFICIAL-VEKTOR%20STUDIOS-1f6feb?style=for-the-badge" alt="Site Oficial Vektor Studios" /></a>
</p>

<p>
  <a href="https://vektorstudios.blogspot.com/">Site</a> ·
  <a href="https://discord.gg/S6GFtdA4Z">Discord</a> ·
  <a href="#viewport-3d-em-a%C3%A7%C3%A3o">Viewport 3D</a> ·
  <a href="#interface-gr%C3%A1fica-abas-e-op%C3%A7%C3%B5es">Interface &amp; Abas</a> ·
  <a href="#qualidades-e-capacidade-real-da-engine">Qualidades</a> ·
  <a href="#requisitos-de-hardware-pc--notebook">Requisitos</a> ·
  <a href="#programas-necess%C3%A1rios-depend%C3%AAncias-e-origem">Dependências</a> ·
  <a href="#apoie-o-desenvolvimento-da-engine">Apoie</a>
</p>

</div>

---

A **Vektor Engine** traz um fluxo de trabalho moderno de editor visual de cenas, malhas, materiais e scripts para o desenvolvimento homebrew real de **PlayStation 1** e **PlayStation 2**. Construa níveis visualmente no **Viewport 3D**, edite vértices/arestas/faces, pinte texturas direto na malha dentro das paletas reais do console, escreva gameplay em **Lua 5.4** ou **nós visuais (`.ps1s`)**, faça prévia instantânea e exporte discos/ISOs prontos para emulador e hardware original.

Sem montar pacotes de renderização à mão. Sem dezenas de utilitários retrô desconectados. Uma única base aberta unindo **Studio Desktop (Avalonia / .NET 8)**, **runtimes nativos em C99 / VU1**, **SDK clean-room**, **19 pipelines de conversão**, **app Android de captura via Wi-Fi** e um **Kit IA completo** pronto para Claude, Gemini, Cursor e GitHub Copilot.

> [!TIP]
> Se a ideia de criar jogos reais de PlayStation 1 e PlayStation 2 com um editor moderno e código aberto ressoa com você, considere deixar uma ⭐ **estrela** neste repositório. Isso ajuda mais desenvolvedores independentes a descobrirem a Vektor Engine.

---

## Viewport 3D em Ação

O **Viewport 3D** embutido no Studio permite montar cenas, editar geometria no estilo Blender (`Tab`, `G/R/S`, `E`, `F`, `I`, `Ctrl+B`, `Ctrl+R`, `M`), inspecionar o orçamento exato de **RAM/VRAM**, visualizar texturas quantizadas como o **PS1 (15-bit + Dithering)** e o **PS2 (GS 4/8 bits + CLUT)** realmente exibem, e pintar diretamente sobre a malha 3D sincronizada com a UV 2D:

<p align="center">
  <img src=".github/assets/viewport3d_demo.gif" alt="Demonstração animada do Viewport 3D da Vektor Engine (PS1 e PS2)" width="96%" />
</p>

| Modo no Viewport 3D | O que faz na prática |
|---|---|
| **Prévia fiel de hardware (PS1 & PS2)** | Simula 240 linhas, cor 15-bit com *dithering* (PS1), ordem de desenho sem *backfaces*, texturas GS 4/8-bit com paleta real e redução quádrica de LODs (PS2). |
| **Edição de malha integrada** | Modos **Vértice (1)**, **Aresta (2)** e **Face (3)** com `Inset (I)`, `Chanfro (Ctrl+B)`, `Corte em laço (Ctrl+R)`, `Extrudar (E)`, `Mesclar (M)`, `Snap (V)` e `Ctrl+Z`. |
| **Pintura direta na malha 3D + UV 2D** | Pincel, borracha, linha, conta-gotas e balde pintando direto sobre o modelo 3D dentro da paleta real de **256 cores** do console (com índice transparente nativo). |
| **Inspeção de orçamento em tempo real** | Exibe contagem de triângulos, vértices, KB na RAM do EE / PS1 e bytes exatos ocupados na VRAM do Graphics Synthesizer (ex.: `256×256, 8 bits = 66.560 bytes`). |

---

## Interface Gráfica, Abas e Opções

Tour animado pelas principais abas do **Vektor Studio** (Mundo & Cena 3D, Terreno Procedural, Lógica Lua 5.4 + IA Local, Editor Visual de Nós PS1 e Mapa Real da VRAM 1024×512):

<p align="center">
  <img src=".github/assets/studio_tabs_demo.gif" alt="Tour pelas abas e opções do Vektor Studio (PS1 e PS2)" width="96%" />
</p>

### Galeria da Interface (clique nas imagens para ampliar)

<table>
  <tr>
    <td align="center" width="50%">
      <a href=".github/assets/ui/ui_ps1_viewport.png"><img src=".github/assets/ui/ui_ps1_viewport.png" alt="Viewport 3D PS1" /></a><br/>
      <strong>Viewport 3D PS1</strong> — Dithering 15-bit, Wireframe, Canais PBR, Luz Assada e Cena
    </td>
    <td align="center" width="50%">
      <a href=".github/assets/ui/ui_ps2_mundo.png"><img src=".github/assets/ui/ui_ps2_mundo.png" alt="Aba Mundo e Cena 3D PS2" /></a><br/>
      <strong>Mundo &amp; Cena 3D (PS2)</strong> — Salas, Neblina, Lanterna, Objetos, 4 Vistas e RenderWare
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <a href=".github/assets/ui/ui_ps2_editar_malha.png"><img src=".github/assets/ui/ui_ps2_editar_malha.png" alt="Editor de Malha 3D no Viewport" /></a><br/>
      <strong>Editor de Malha 3D</strong> — Vértice, Aresta, Face, Inset, Chanfro e Loop Cut no Viewport
    </td>
    <td align="center" width="50%">
      <a href=".github/assets/ui/ui_ps2_previa_gs.png"><img src=".github/assets/ui/ui_ps2_previa_gs.png" alt="Prévia GS 8-bit e LODs PS2" /></a><br/>
      <strong>Prévia GS &amp; LODs (PS2)</strong> — Textura 8-bit real, redução quádrica e orçamento RAM/VRAM
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <a href=".github/assets/ui/ui_ps1_pintura_malha.png"><img src=".github/assets/ui/ui_ps1_pintura_malha.png" alt="Pintura 3D direta na malha com paleta PS1" /></a><br/>
      <strong>Pintura 3D + Paleta 256 Cores</strong> — Pinte direto no modelo com visualização UV 2D ao vivo
    </td>
    <td align="center" width="50%">
      <a href=".github/assets/ui/ui_ps2_terreno.png"><img src=".github/assets/ui/ui_ps2_terreno.png" alt="Gerador Procedural de Terreno PS2" /></a><br/>
      <strong>Gerador Procedural de Terreno (PS2)</strong> — Mapa de altura, morros, estradas e relevo
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <a href=".github/assets/ui/ui_ps2_lua.png"><img src=".github/assets/ui/ui_ps2_lua.png" alt="Editor de Lógica Lua 5.4 com IA Local" /></a><br/>
      <strong>Lógica Lua 5.4 + IA Local (PS2)</strong> — Editor embutido com validação de script no PC
    </td>
    <td align="center" width="50%">
      <a href=".github/assets/ui/ui_ps1_nos.png"><img src=".github/assets/ui/ui_ps1_nos.png" alt="Editor Visual de Nós PS1" /></a><br/>
      <strong>Editor Visual de Nós (PS1)</strong> — Fluxo de eventos compilado para a VM <code>eventos.ps1s</code>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <a href=".github/assets/ui/ui_ps1_vram.png"><img src=".github/assets/ui/ui_ps1_vram.png" alt="Mapa Real da VRAM 1024x512 do PS1" /></a><br/>
      <strong>Mapa Real da VRAM 1024×512 (PS1)</strong> — Layout exato de Framebuffers, TIMs e CLUTs
    </td>
    <td align="center" width="50%">
      <a href=".github/assets/ui/ui_ps2_material_gs.png"><img src=".github/assets/ui/ui_ps2_material_gs.png" alt="Inspeção de Material GS PS2" /></a><br/>
      <strong>Material GS (PS2)</strong> — Conferência exata de 8-bit/CLUT e bytes reais na VRAM
    </td>
  </tr>
</table>

### Rodando em PlayStation 1 e PlayStation 2 reais

<p align="center">
  <img src=".github/assets/showcase_ps1.jpg" alt="PlayStation 1 — projeto rodando na engine" width="46%" />
  &nbsp;
  <img src=".github/assets/showcase_ps2.jpg" alt="PlayStation 2 — projeto rodando na engine" width="46%" />
</p>

---

## Qualidades e Capacidade Real da Engine

### Por que usar a Vektor Engine?
- **Fidelidade real ao silício:** pensada desde o primeiro dia para rodar em **PlayStation 1** (2 MB RAM, 1 MB VRAM, ponto fixo Q12/Q16.16, zero `float`/`malloc` no loop) e **PlayStation 2** (32 MB EE RAM, 4 MB GS VRAM, VU1 e modo entrega `PS2_ENTREGA` sem travamentos em console físico).
- **Tudo integrado em um só Studio:** Viewport 3D interativo, editor de malha estilo Blender, pintura direta na malha dentro da paleta de 256 cores, editor visual de nós (`.ps1s`), editor Lua 5.4, gerador procedural de terreno e mapa real da VRAM 1024×512.
- **Multiplataforma de verdade:** roda nativamente em **Windows** e **Linux** (incluindo empacotamento nativo Debian/Ubuntu `.deb` `amd64`), além do app complementar **Android** com transmissão Wi-Fi local (mDNS) e atualização OTA verificada por SHA-256.
- **Funciona 100% manual ou assistida por IA:** você não precisa de GPU cara nem de IA para criar jogos — o modo manual é completo, e o **Kit IA** (`llms.txt`, `AI_CONTEXT.md`, `schemas/`, `prompts/`, `AGENTS.md`, `.cursorrules`, `copilot-instructions.md`) permite acelerar o trabalho com Claude, Gemini, Cursor, Copilot ou modelos locais.
- **100% Código Aberto (GPL v3.0) e *Self-Hosted*:** sem assinaturas, sem *lock-in*, sem telemetria invasiva e sem exposição de dados da sua rede local.

| Pilar | Recursos reais presentes no código-fonte |
|---|---|
| **Engine PS1 (`runtime/`, `sdk/`, `engines/ps1/`)** | C99 puro em ponto fixo **Q12/Q16.16** (zero `float`/`double`, zero `malloc` no loop), orçamento **2 MB RAM / 1 MB VRAM**, SDK clean-room (`PSn00bSDK`), VM de eventos `.ps1s`, mapas VRAM 1024×512, multi-disco, áudio SPU/XA e vídeo MDEC `.STR`. |
| **Engine PS2 (`engines/ps2/`)** | C99 + **VU1** + **Lua 5.4** embutido, renderização 3D/2D (`modelo3d`/`modelo2d`), importação `.glb`/`.fbx`/`.gltf`/`.obj`/`.dff` (RenderWare com skin/animação), rede LAN/ENet/lobby, vídeo MPEG-2 IPU e empacotamento de ISO em modo entrega (`PS2_ENTREGA`). |
| **Vektor Studio (`src/`)** | Desktop multiplataforma em **C# / .NET 8 + Avalonia 11**, Viewport 3D interativo, editor de malha, pintura 3D, editor visual de nós, editor Lua, gerador de terreno, depurador de VRAM, CLI (`ps1cli`) e servidor dedicado Linux/Windows (`Ps2Servidor`). |
| **App Android (`tools/ps2_captura_android/`)** | Aplicativo Kotlin/Gradle complementar para captura 3D/ARCore, transmissão Wi-Fi local (mDNS `_ps2scan3d._tcp`) e atualização OTA com conferência SHA-256. |
| **Pipelines & Kit IA (`tools/`, `schemas/`, `prompts/`)** | 19 pipelines de conversão/auditoria, fontes OFL, 498 texturas CC0, 5 projetos de exemplo/demo, `llms.txt`, `AI_CONTEXT.md`, JSON Schemas e auto-descoberta para Claude, Gemini, Cursor e Copilot. |

> **Fora deste repositório por design:** manuais comerciais em PDF (vendidos separadamente), BIOS da Sony (restrição legal), toolchains binárias, emuladores, APKs compilados e repositórios de referência de terceiros (listados em [`deps.manifest.json`](deps.manifest.json)).

---

## Requisitos de Hardware (PC / Notebook)

A **Vektor Engine** foi projetada para rodar bem até em notebooks modestos no modo manual, escalando para máquinas com GPU dedicada caso você queira usar emulação PS2 pesada ou modelos de IA locais (totalmente opcionais).

| Perfil | Mínimo (Studio + Código + PS1 + Build PS2) | Recomendado (Viewport 3D fluido + Emulação PS2) | Opcional — Produção com IA Local (3D / Texturas / LLM) |
|---|---|---|---|
| **Sistema Operacional** | Windows 10/11 (64-bit) ou Linux Debian / Ubuntu / Mint (`amd64`) | Windows 10/11 (64-bit) ou Linux `amd64` atualizado | Windows 10/11 (64-bit) ou Linux `amd64` com drivers CUDA/ROCm |
| **Processador (CPU)** | Dual-Core / Quad-Core 64-bit (Intel i3 / Ryzen 3 ou equivalente) | Quad-Core / Hexa-Core (Intel i5 / Ryzen 5 ou superior) | 8+ núcleos (Intel i7 / Ryzen 7 ou superior) |
| **Memória RAM** | **8 GB** *(mínimo 4 GB apenas para CLI / edição leve)* | **16 GB** | **16 GB a 32 GB** |
| **Placa de Vídeo (GPU)** | Integrada com OpenGL 3.3+ (Intel UHD / AMD Vega / similar) | Dedicada ou integrada moderna com **4+ GB VRAM** (OpenGL 4.5 / Vulkan 1.2) | Dedicada **NVIDIA (CUDA)** ou **AMD (ROCm/Vulkan)** com **8 GB a 16 GB VRAM** |
| **Armazenamento** | **2 GB livres** (código + Studio + toolchains básicas) | **10 GB livres em SSD** (projetos, builds e emuladores) | **20 GB a 40 GB livres em SSD** (pesos de modelos de IA locais) |
| **Software Base** | `.NET 8 SDK`, `Python 3.10+`, `Git` | + `DuckStation` (PS1), `Play!` ou `PCSX2` (PS2), `Blender` (opcional) | + `ComfyUI` / runtimes de IA configurados sob demanda |

> **Nota:** o uso de IA local é **100% opcional**. Todo o editor visual, o Viewport 3D, a programação em C/Lua/nós e a geração de discos/ISOs para PS1 e PS2 funcionam normalmente sem placa de vídeo dedicada.

---

## Programas Necessários, Dependências e Origem

Todas as dependências, links oficiais, checksums SHA-256, licenças e notas de origem estão detalhadas em **[`DEPENDENCIAS_E_CREDITOS.md`](DEPENDENCIAS_E_CREDITOS.md)** e estruturadas para leitura automática por IAs em **[`deps.manifest.json`](deps.manifest.json)**.

### Resumo dos programas e downloads oficiais
| Categoria | Programas / Pacotes | Links Oficiais |
|---|---|---|
| **Base (obrigatório)** | `.NET 8 SDK`, `Python 3.10+`, `Git` | [.NET 8](https://dotnet.microsoft.com/download/dotnet/8.0) · [Python](https://www.python.org/downloads/) · [Git](https://git-scm.com/downloads) |
| **Compilação & Mídia** | `GNU Make + GCC`, `FFmpeg`, `Lua 5.4.6` | [w64devkit (Win)](https://github.com/skeeto/w64devkit) · [FFmpeg](https://ffmpeg.org/download.html) · [Lua 5.4.6](https://www.lua.org/ftp/lua-5.4.6.tar.gz) |
| **Toolchains Consoles** | `PSn00bSDK` + `psxavenc` (PS1) · `ps2dev/ps2sdk` + `ps2sdk-ports` (PS2) | [PSn00bSDK](https://github.com/Lameguy64/PSn00bSDK) · [psxavenc](https://github.com/WonderfulToolchain/psxavenc/releases) · [ps2dev](https://github.com/ps2dev/ps2dev/releases) · [ps2sdk-ports](https://github.com/ps2dev/ps2sdk-ports) |
| **Emuladores** | `DuckStation` (PS1) · `Play!` (PS2 HLE) · `PCSX2` (PS2) | [DuckStation](https://github.com/stenzek/duckstation/releases) · [Play!](https://purei.org/downloads.php) · [PCSX2](https://pcsx2.net/downloads/) |
| **Áudio & Assets Livres** | `FluidR3_GM` SoundFont (MIT, Debian), fontes OFL (`tools/fonts/`), texturas CC0 (`tools/texture_packs/`) | [FluidR3_GM (Debian)](https://deb.debian.org/debian/pool/main/f/fluid-soundfont/fluid-soundfont-gm_3.1-6_all.deb) (`python tools/ps2_setup/soundfont.py`) |
| **Bibliotecas .NET (NuGet)** | `Avalonia 11.0.10`, `AvaloniaEdit 11.0.6`, `SkiaSharp 2.88.7`, `CommunityToolkit.Mvvm 8.4.2`, `WebView2`, `xUnit` | Restauradas automaticamente via `dotnet restore Ps1EngineStudio.sln` ([NuGet.org](https://www.nuget.org/)) |
| **App Android (Captura Wi-Fi)** | APK pronto em [Releases (`v1.0.0`)](https://github.com/VektorStudio/vektor-engine-ps1-ps2/releases/latest) · Modelos MediaPipe + Vosk PT-BR (Apache-2.0) | [Android Studio](https://developer.android.com/studio) · `sh tools/ps2_captura_android/baixar_modelos.sh` |
| **Módulos IA (100% opcionais)** | `llama.cpp`, `stable-diffusion.cpp`, `Qwen2.5/3`, `FLUX.1-schnell`, `SD 1.5`, `Kokoro`, `Depth-Anything V2 Small`, `LaMa`, `TripoSR`, `ACE-Step 1.5` | Catálogo completo com links e licenças em [`DEPENDENCIAS_E_CREDITOS.md`](DEPENDENCIAS_E_CREDITOS.md) e `src/Ps1Engine.Core/Producao/ia_*_catalogo.json` |
| **Referências PS2 (opcional)** | `AthenaEnv`, `OpenKh`, `ps2-tim2-tool`, `ps2sdk-ports`, `tyra` | Clonadas sob demanda com `bootstrap.ps1 -CloneRefs` ou `bootstrap.sh --clone-refs` |
| **Instaladores Prontos** | `.deb` Linux `amd64` (PS1 Lite + PS2 Lite) + APK Android (`v1.0.0`) | **[GitHub Releases (Latest)](https://github.com/VektorStudio/vektor-engine-ps1-ps2/releases/latest)** |

---

## Roadmap — O que pode e será melhorado

Este é um projeto vivo e em evolução contínua. Entre os pontos que podem e serão aprimorados ao longo do tempo pela comunidade e pelos mantenedores:

- **Performance e microprogramas no hardware real:** evolução do pipeline VU1 no PS2 (incluindo skinning de 4 ossos com iluminação dentro do limite da memória VU), melhorias contínuas no MDEC/IPU e validação cada vez mais ampla em consoles físicos (PS1 e PS2 via OPL/CD/DVD).
- **Viewport 3D e fluxo artístico:** atalhos e ferramentas extras de modelagem/UV, pré-visualização de shaders/efeitos de hardware (neblina, iluminação dinâmica e partículas) e integração ainda mais fluida com Blender e formatos RenderWare.
- **Mais exemplos jogáveis e kits de gênero:** novos projetos de referência completos (terror clássico, plataforma, corrida, RPG e 2D retrô) com documentação passo a passo.
- **Distribuição pronta para usuários finais:** publicação regular de instaladores prontos via **GitHub Releases** (`.deb` para Debian/Ubuntu/Mint, pacotes Windows e `.apk` do app Android de captura).
- **Qualidade, testes e acessibilidade:** ampliação dos testes automatizados no Linux/Windows CI, traduções completas da interface (`pt-BR`, `en-US`, `es-ES`) e guias acessíveis para iniciantes em desenvolvimento retrô.

---

## Sugestões, Correções e Apoio da Comunidade

Este projeto é **aberto a sugestões, correções de bugs, melhorias de código, ideias de recursos e testes** em emuladores ou consoles reais!

- Encontrou um bug ou tem uma ideia? Abra uma [**Issue**](../../issues/new/choose) usando nossos templates prontos.
- Quer corrigir algo, melhorar a compatibilidade ou adicionar um recurso? Envie um **Pull Request** seguindo o [`CONTRIBUTING.md`](CONTRIBUTING.md).
- Quer conversar, tirar dúvidas ou compartilhar seus jogos feitos na engine? Participe nas [**Discussions**](../../discussions).

**Apoio de qualquer forma é válido e faz diferença:** testar em um PS1/PS2 real, relatar um erro, melhorar a documentação, traduzir textos, deixar uma ⭐ estrela, divulgar para outros desenvolvedores ou contribuir financeiramente!

---

## Estrutura do repositório

```text
.
├── README.md                  # Este guia (humanos e IAs)
├── LICENSE                    # Licença GNU GPL v3.0 (modelo comunitário / self-hosted)
├── DEPENDENCIAS_E_CREDITOS.md # Catálogo completo de programas, links oficiais, licenças e origem
├── CONTRIBUTING.md            # Guia de contribuição e regras técnicas
├── SECURITY.md                # Política de segurança e privacidade de rede local
├── .gitattributes             # Padronização de finais de linha (LF/CRLF)
├── llms.txt                   # Ponto de entrada padrão para LLMs
├── AI_CONTEXT.md              # Mapa técnico de módulos, APIs e comandos para IAs
├── AGENTS.md                  # Contrato agnóstico de regras para agentes de IA
├── CLAUDE.md / GEMINI.md      # Ponteiros curtos para AGENTS.md
├── .cursorrules               # Auto-descoberta de regras para Cursor / Windsurf
├── deps.manifest.json         # Manifesto de dependências, toolchains e repos oficiais
├── schemas/                   # JSON Schemas formais (ps2projeto, controls, game_flow, config)
├── prompts/                   # Receitas prontas de prompt para criar jogos/telas com IA
├── .github/
│   ├── FUNDING.yml            # Botão oficial de apoio no GitHub
│   ├── copilot-instructions.md# Instruções automáticas para GitHub Copilot
│   ├── ISSUE_TEMPLATE/        # Templates estruturados de Bug e Feature
│   ├── workflows/             # CI (.NET 8 + segurança), Build Linux .deb e Build Android APK
│   └── assets/                # Logo, GIFs do Viewport 3D, capturas da UI e QR code
├── releases/
│   ├── linux-deb/             # Guia, checksums e build dos pacotes .deb (Debian/Ubuntu/Mint)
│   └── android/               # Guia, build e distribuição do app Android (.apk)
├── scripts/
│   ├── bootstrap.ps1          # Bootstrap Windows (com -CloneRefs opcional)
│   └── bootstrap.sh           # Bootstrap Linux/macOS (com --clone-refs opcional)
├── docker/linux-ci/           # Container Docker Linux para builds e testes
├── examples/
│   ├── hello_ps1/             # Esqueleto mínimo de projeto PlayStation 1
│   ├── hello_ps2/             # Esqueleto mínimo de projeto PlayStation 2 (Lua 5.4)
│   ├── demo_ps1/              # Projeto real de referência PS1 3D (código e JSONs)
│   ├── demo_ps1_2d/           # Projeto real de referência PS1 2D
│   └── demo_ps2/              # Projeto real de referência PS2 3D (Lua + fontes C)
├── Ps1EngineStudio.sln        # Solução .NET 8 (Core + Studio UI + CLI + Servidor + Testes)
├── Directory.Build.props      # Configurações compartilhadas de build .NET
├── Makefile                   # Alvos de build do runtime PS1
├── src/                       # Código-fonte C# (Core + Interface Avalonia PS1/PS2)
├── runtime/                   # Runtime C nativo (PS1)
├── sdk/                       # PSn00bSDK clean-room
├── engines/                   # Engines nativas (marca, nucleo2d, ps1, ps2)
├── tests/                     # Testes automatizados (.NET / xUnit)
├── tools/
│   ├── verify/                # Scripts de verificação (gates)
│   ├── ps2_captura_android/   # Código-fonte Kotlin/Gradle do app Android (sem modelos/APK)
│   ├── fonts/                 # Fontes livres (OFL) prontas para uso nos jogos
│   ├── texture_packs/         # Texturas livres (CC0) prontas para uso
│   ├── modelos_padrao/        # Modelos 3D base
│   └── asset3d/, ps2_gs/, ... # 19 pipelines de conversão, depuração e automação PS1/PS2
├── dados/                     # Catálogo e schemas da bancada
├── cd/                        # Assets mínimos de smoke-test PS1
├── docs/                      # Documentação técnica em Markdown + diagramas PNG (sem PDFs)
├── skills/                    # Skills auxiliares para agentes
└── _reversa_sdd/              # Especificações SDD em texto
```

---

## Início rápido (humanos ou IA)

1. **Verificar pré-requisitos e restaurar pacotes .NET:**
   - Windows:
     ```powershell
     powershell -ExecutionPolicy Bypass -File .\scripts\bootstrap.ps1
     ```
   - Linux / macOS:
     ```bash
     ./scripts/bootstrap.sh
     ```
2. **Opcional — baixar os repositórios open-source de referência PS2** (clonagem `--depth 1` em `engines/ps2/terceiros/referencias/`, ignorada pelo Git):
   - Windows: `powershell -ExecutionPolicy Bypass -File .\scripts\bootstrap.ps1 -CloneRefs`
   - Linux / macOS: `./scripts/bootstrap.sh --clone-refs`
3. **Compilar a solução .NET 8:**
   ```powershell
   dotnet build Ps1EngineStudio.sln -c Release
   ```
4. **Rodar gates de verificação disponíveis:**
   ```powershell
   python tools/verify/verify.py dotnet
   ```
5. **Empacotar instaladores Linux (`.deb`) e Android (`.apk`):**
   - **Linux Debian/Ubuntu (`.deb`):** veja [`releases/linux-deb/README.md`](releases/linux-deb/README.md) ou rode `./tools/lite/build_deb_linux.sh todas 1.0.0 ./dist/deb` (ou **Actions → Build Linux Debian (.deb) → Run workflow**).
   - **Android (`.apk`):** veja [`releases/android/README.md`](releases/android/README.md) ou rode **Actions → Build Android APK → Run workflow** (compila e anexa o `.apk` automaticamente na Release `v1.0.0`!).

---

## Instruções para Agentes de IA

Ao abrir este repositório em qualquer ferramenta (Claude Code, Gemini / Antigravity, Cursor, GitHub Copilot, Codex, etc.), leia primeiro:
1. [`llms.txt`](llms.txt) e [`AI_CONTEXT.md`](AI_CONTEXT.md)
2. [`AGENTS.md`](AGENTS.md)
3. [`ARQUITETURA_DO_PROJETO.md`](ARQUITETURA_DO_PROJETO.md)
4. [`GATES.md`](GATES.md) e [`deps.manifest.json`](deps.manifest.json)
5. [`schemas/`](schemas/) e [`prompts/`](prompts/)

---

## Para quem pretende pagar por IA para criar jogos

Se você pretende usar planos pagos de IA (Claude, Gemini, GPT/Codex, etc.) junto com esta engine para criar jogos de PS1 ou PS2, leve estas orientações reais em consideração antes de começar:

### As 5 dicas mais importantes
1. **Planeje antes de programar.** Um mapa bem definido facilita o trabalho da IA.
2. **Use referências visuais.** Imagens ajudam a obter resultados mais próximos do desejado.
3. **Crie os objetos separadamente.** Isso facilita ajustes e melhorias.
4. **Capriche nos pequenos detalhes.** Texturas, iluminação e imperfeições aumentam o realismo.
5. **Não aceite a primeira versão.** O resultado apresentado foi alcançado após muitas correções.

### ⚠️ Limitações
- O desenvolvimento pode consumir muitos tokens de IA.
- Os custos dependem das ferramentas e do tamanho do projeto.
- Gráficos muito avançados podem prejudicar o desempenho no PS1/PS2, então é necessário um cálculo de orçamento de hardware como prévia.
- Mesmo utilizando IA, é necessário acompanhar e corrigir o trabalho de forma constante.

---

## Limites do GitHub (observação importante)

Este pacote foi montado para manter todos os arquivos leves e bem abaixo do limite individual de 100 MB do GitHub (**nenhum arquivo próximo de 50 MB**). Caso você adicione arquivos maiores futuramente:
- **Git padrão:** limite de **100 MB por arquivo** (aviso a partir de 50 MB).
- **Acima de 100 MB:** use **Git LFS** (até 2 GB por arquivo no plano gratuito) ou **GitHub Releases** (até 2 GB por anexo, sem inflar o `git clone` — recomendado para executáveis publicados, APKs e pacotes de toolchain).

---

## Licença — GNU GPL v3.0 (Comunitária / Self-Hosted)

Este projeto é distribuído sob a **[GNU General Public License v3.0 (GPL-3.0-or-later)](LICENSE)** — a mesma licença de código aberto comunitário e *self-hosted* utilizada por projetos como o **GLPI Comunitário**.

Em resumo, o que esta licença garante e exige:
- **Uso livre e *self-hosted*:** você pode baixar, compilar, estudar, usar localmente ou hospedar sua própria instância/servidores sem taxas de licença.
- **Modificação e evolução pela comunidade:** qualquer pessoa ou equipe pode adaptar, corrigir bugs e criar melhorias em cima das engines de PS1 e PS2.
- **Copyleft forte (reciprocidade):** se você redistribuir versões modificadas ou softwares derivados deste código-fonte, deve disponibilizar o código-fonte das alterações **sob a mesma licença GPL v3.0**, preservando os avisos de direitos autorais e de licença.
- **Sem garantia:** o software é fornecido "como está" (*as is*), sem garantias expressas ou implícitas.
- **Exceções de terceiros e materiais privados:** componentes de terceiros mantêm suas respectivas licenças originais; manuais comerciais em PDF vendidos separadamente e arquivos proprietários de console (como BIOS) não fazem parte deste repositório.

Consulte o texto integral no arquivo [`LICENSE`](LICENSE).

---

## Site Oficial, Downloads e Testes

Acompanhe novidades, devlogs, downloads de builds de teste e demonstrações rodando em PlayStation 1 e PlayStation 2 reais:

- 🌐 **Site oficial Vektor Studios:** [https://vektorstudios.blogspot.com/](https://vektorstudios.blogspot.com/)

---

## Apoie o desenvolvimento da engine

Desenvolver engines próprias para **PlayStation 1** e **PlayStation 2** — lidando com hardware real, gravação de mídias, testes em console físico, otimizações de memória/GPU/VU e ferramentas abertas para a comunidade — exige centenas de horas de engenharia e testes.

No momento **estou desempregado**, e até aqui todo este trabalho saiu do meu próprio tempo e do meu bolso. Disponibilizei este código-fonte aberto sob GPL v3.0 para que a comunidade, desenvolvedores indie e ferramentas de IA possam construir, estudar e criar jogos novos para PS1 e PS2.

Se este projeto te ajudou, te inspirou ou você quer ver a **Vektor Engine** continuar evoluindo com novas atualizações e jogos testados no hardware original, **qualquer contribuição faz uma diferença enorme** — ajuda a manter meus custos básicos, comprar materiais de teste e dedicar mais tempo ao desenvolvimento das engines.

<p align="center">
  <a href="https://livepix.gg/vektorstudios">
    <img src=".github/assets/pix_livepix.png" alt="QR Code Pix — LivePix Vektor Studios" width="240" />
  </a>
</p>

<p align="center">
  <strong><a href="https://livepix.gg/vektorstudios">💚 Fazer um apoio via Pix (LivePix: livepix.gg/vektorstudios) →</a></strong>
</p>

1. Aponte a câmera do celular para o QR code acima ou acesse **[https://livepix.gg/vektorstudios](https://livepix.gg/vektorstudios)**.
2. Escolha qualquer valor (toda ajuda conta!) e, se quiser, deixe uma mensagem.
3. Confirme o Pix no aplicativo do seu banco.

Muito obrigado a todos que apoiam, testam, compartilham e contribuem com o projeto!

---

## Entre na Comunidade Vektor Studios (Discord)

Quer acompanhar de perto o desenvolvimento das engines de **PlayStation 1** e **PlayStation 2**, tirar dúvidas sobre instalação, compartilhar seus projetos, testar novas builds em emuladores ou consoles reais e trocar ideias sobre produção de jogos retrô?

Faça parte da comunidade oficial da **Vektor Studios** no Discord! Seja você programador, artista 3D/2D, compositor, testador de hardware real, entusiasta de IA ou alguém começando agora a criar seu primeiro jogo de PS1/PS2, você é muito bem-vindo por lá.

<p align="center">
  <a href="https://discord.gg/S6GFtdA4Z">
    <img src="https://img.shields.io/badge/ENTRAR%20NA%20COMUNIDADE-DISCORD%20VEKTOR%20STUDIOS-5865F2?style=for-the-badge&logo=discord&logoColor=white" alt="Entrar no Discord da Comunidade Vektor Studios" />
  </a>
</p>

<p align="center">
  <strong>👉 <a href="https://discord.gg/S6GFtdA4Z">https://discord.gg/S6GFtdA4Z</a></strong>
</p>
