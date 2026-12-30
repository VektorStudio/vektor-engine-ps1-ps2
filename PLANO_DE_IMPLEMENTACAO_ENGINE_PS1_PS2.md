> ⚠️ **AVISO (2026-10-09):** este plano original é **histórico**. O suporte a PS2 está **fora do escopo** e várias partes descritas aqui nunca funcionaram (ver `AVALIACAO_ESTADO_REAL.md`). O trabalho atual segue o [PLANO_DE_CORRECAO.md](PLANO_DE_CORRECAO.md), e o estado real está no [PROGRESS.md](PROGRESS.md).

# PLANO DE IMPLEMENTAÇÃO E ESPECIFICAÇÃO TÉCNICA MINUCIOSA
## PS1/PS2 Dual-Target 3D Game Engine (Ps1EngineStudio)
**Versão:** 2.0.0-PROD (Arquitetura Pós-Auditoria de Silício e Hardware Retrô)  
**Público-Alvo:** Agentes Autônomos de Codificação (Claude Code, Antigravity, Cursor, Aider) e Engenheiros de Sistemas  
**Ambiente Host:** Windows 11 Pro / .NET 8 ou 9 LTS / C# 12+  
**Ambiente Target Primário:** Sony PlayStation 1 (MIPS R3000A, GTE CP2, GPU CXD8514Q/38Q/61Q, SPU)  
**Ambiente Target Secundário:** Sony PlayStation 2 (Emotion Engine R5900, VU0/VU1, GS, SPU2)  
**Conformidade Legal:** 100% Clean-Room Open-Source (PSn00bSDK v0.24+ e PS2DEV/ps2sdk moderno)

---

# ÍNDICE GERAL

1. **CAPÍTULO 1: FUNDAMENTOS DE ENGENHARIA, PARADIGMAS E MATRIZ DE HARDWARE**
   - 1.1 Filosofia *Core-First* e Princípio da Inversão de Controle
   - 1.2 O Princípio do Determinismo Físico: Linha de Base em Ponto Fixo Q16.16 Universal
   - 1.3 Orçamentos Rígidos de Memória e Mapas de Alocação de Silício (PS1 vs. PS2)
   - 1.4 A Matriz de Hardware Comparativa e Divergências de Barramento
   - 1.5 Conformidade Jurídica e Banimento de SDKs Proprietários

2. **CAPÍTULO 2: ARQUITETURA DA SOLUÇÃO NO HOST (.NET 8/9 C# & TOOLCHAINS)**
   - 2.1 Topologia da Solution (`Ps1EngineStudio.sln`) e Responsabilidades
   - 2.2 Orquestração de Compiladores MIPS e Gerenciador de Toolchains no Windows
   - 2.3 Especificação da CLI para Agentes de IA (`ps1cli`) e Contratos JSON Autocorretivos

3. **CAPÍTULO 3: PIPELINE DE ATIVOS 3D E AUTOMAÇÃO COM BLENDER 4.2 LTS HEADLESS**
   - 3.1 O Contrato `AssetSceneBuilder` e o Script de Execução `blender_harness.py`
   - 3.2 Segregação Mandatória de Camadas: Geometria Visual, Casco de Colisão, Portais e Triggers
   - 3.3 Pipeline de Animação Esquelética por Nós Rígidos Hierárquicos
   - 3.4 O Modelo Intermediário Neutro em C# (`IntermediateModel`)

4. **CAPÍTULO 4: CONVERSORES BINÁRIOS DE MÍDIA E VIRTUAL FILE SYSTEM (VFS)**
   - 4.1 Compilador de Geometria PS1: Formato Binário `.MDL` (Q1.3.12, UV, CLUT, TPage)
   - 4.2 Compilador de Geometria PS2: Formato Binário `.MDL` (Deering Strips, ADC, GifTag V4-32)
   - 4.3 Pipeline de Texturas: Compilador `.TIM` (BGR555, Median Cut + Dither) e `.TM2` (Swizzling de 8 KB)
   - 4.4 Pipeline de Áudio: Codificador Sony VAG ADPCM (5 Filtros Lineares) e Empacotador VAB/SEP
   - 4.5 Virtual File System: O Contêiner Monolítico `ASSETS.PAK` (Alinhamento LBA de 2048 Bytes, FNV-1a)
   - 4.6 Sistema de Saves: Memory Card PS1 (`.MCS`/`.MCR` com XOR Checksum) e PS2 (`mc0:/` com Ícone 3D `.icn`)

5. **CAPÍTULO 5: RUNTIME EM C E CAMADA DE ABSTRAÇÃO DE HARDWARE (HAL)**
   - 5.1 Biblioteca Aritmética Determinística: `math_fix.h` (Assembly MIPS I e MIPS III)
   - 5.2 Tipos Universais e Transformada Canônica (`Transform3D`)
   - 5.3 Backend de Renderização do PlayStation 1 (`backend_ps1.c`): Primitivas `POLY_FT4`/`POLY_GT3` e Anti-Bus Stalls
   - 5.4 Backend de Renderização do PlayStation 2 (`backend_ps2.c` & `vu1_pipeline.vsm`): Microcódigo Ping-Pong e eDRAM
   - 5.5 Gestão da Ordering Table (OT): Subdivisão Adaptativa, BSP Back-to-Front e Depth Bias
   - 5.6 Streaming Assíncrono de Cenários: Células Convexas, PVS Offline e Ring Buffer de CD-ROM
   - 5.7 Animação Esquelética Linear: Vetor Topológico Achatado (*Parent-Indexed Array*)
   - 5.8 Subsistema de Áudio SPU/SPU2: Heurística Inteira $R$, Espacialização e Atenuação ADSR Anti-Popping

6. **CAPÍTULO 6: ROTEIRO DETALHADO DE IMPLEMENTAÇÃO (PASSO A PASSO SEQUENCIAL)**
   - 6.1 Fase 1: Fundação C# .NET 8/9, CLI e Contratos JSON
   - 6.2 Fase 2: Pipeline de Assets, Blender Headless e Conversores Binários
   - 6.3 Fase 3: Runtime C do PlayStation 1 (PSn00bSDK, GTE, GPU, OT, Primitivas Texturizadas)
   - 6.4 Fase 4: Runtime C do PlayStation 2 (PS2DEV, Microcódigo VU1 Ping-Pong, GS eDRAM 16-bit)
   - 6.5 Fase 5: Integração de Física Determinística, Colisão Hull e Câmera Orbital
   - 6.6 Fase 6: Streaming Contínuo de Cenários (PVS/Portais) e Animação de Nós Rígidos
   - 6.7 Fase 7: Áudio Reativo SPU/SPU2, Sistema de Saves e Masterização de ISOs
   - 6.8 Critérios de Aceitação, Validação Cruzada e Testes Automatizados

---

# CAPÍTULO 1: FUNDAMENTOS DE ENGENHARIA, PARADIGMAS E MATRIZ DE HARDWARE

## 1.1 Filosofia *Core-First* e Princípio da Inversão de Controle
O projeto recusa categoricamente a arquitetura monolítica centrada em interface gráfica. Toda a inteligência da suíte — incluindo compiladores de geometria, conversores de formatos de imagem e áudio, particionadores de cenários, empacotadores de ISO e geradores de microcódigo — reside na biblioteca de classes **`Ps1Engine.Core`** (.NET 8/9 LTS).
1. A **CLI (`Ps1Engine.Cli`)** e a **IDE Desktop (`Ps1Engine.Studio`)** são meras consumidoras periféricas da `Ps1Engine.Core`.
2. Toda operação exposta na IDE visual possui uma contraparte idêntica na CLI, garantindo que agentes autônomos de IA possam realizar compilações, diagnósticos, testes e conversões sem depender de cliques em tela.

## 1.2 O Princípio do Determinismo Físico: Linha de Base em Ponto Fixo Q16.16 Universal
**Decisão Arquitetural Mandatória pós-auditoria:**  
A simulação física, detecção de colisões, máquinas de estado, cinemática de câmera e posicionamento de entidades **operam estritamente em aritmética inteira de ponto fixo $Q16.16$ ($1 \text{ bit de sinal}, 15 \text{ bits inteiros}, 16 \text{ bits fracionários}$) em ambas as plataformas**.
* **Motivo Técnico:** Se o PS2 utilizasse `float` (IEEE 754 aproximado) e o PS1 utilizasse $Q16.16$, a integração temporal de Euler ($x_{t+1} = x_t + v \cdot \Delta t$) acumularia divergências numéricas em poucos segundos. O jogador alcançaria plataformas no PS2 que erraria no PS1, cascos de colisão registrariam falsos positivos e os arquivos de salvamento seriam incompatíveis.
* **Execução no PS2:** A Emotion Engine R5900 possui registradores multimídia de 64/128 bits e executa instruções inteiras em ciclo único (`mult`, `madd`, `dsra`). O processamento de $Q16.16$ na CPU do PS2 consome menos de 1% do seu orçamento.
* **Uso Exclusivo de Ponto Flutuante no PS2:** Restrito estritamente ao frontend de projeção geométrica na Vector Unit 1 (VU1) e interpolação analítica de subpixels no Graphics Synthesizer.

## 1.3 Orçamentos Rígidos de Memória e Mapas de Alocação de Silício

### A. Mapa de Memória RAM Principal do PlayStation 1 (2 MB EDO DRAM / Barramento 32-bit @ 33.86 MHz)
```text
+-----------------------+ 0x80000000 (Base KSEG0)
| BIOS Kernel & Vetores | (64 KB)    - Handlers de exceção, interrupções e BIOS tables
+-----------------------+ 0x80010000
| Executável (.text)    | (288 KB)   - Runtime C da Engine, HAL, GTE assembly, math_fix
+-----------------------+ 0x80058000
| Dados (.rodata/.data) | (160 KB)   - Tabelas estáticas de seno/cosseno, strings globais
+-----------------------+ 0x80080000
| BSS & Heap Sistema    | (96 KB)    - Estado dos subsistemas e variáveis de boot
+-----------------------+ 0x80098000
| Ordering Table (2x)   | (32 KB)    - 2 buffers de OT (4096 slots de 32 bits cada)
+-----------------------+ 0x800A0000
| Primitive Buffers(2x) | (256 KB)   - 2 buffers de primitivas de 128 KB cada (NÃO USAR 32 KB!)
+-----------------------+ 0x800E0000
| CD-ROM Ring Buffers   | (192 KB)   - 2 buffers de streaming assíncrono (96 KB cada)
+-----------------------+ 0x80110000
| Driver de Áudio SPU   | (64 KB)    - Estado de canais, Voice Stealing, MIDI sequence
+-----------------------+ 0x80120000
| Sala Ativa + PVS      | (224 KB)   - Vértices Q12, UVs, tabela PVS RLE da sala atual
+-----------------------+ 0x80158000
| Casco Colisão (Hull)  | (96 KB)    - Planos convexos de chão e paredes para física
+-----------------------+ 0x80170000
| Entidades & Matrizes  | (96 KB)    - Structs de entidades, matrizes de ossos rígidos
+-----------------------+ 0x80188000
| VFS Table & HUD       | (64 KB)    - Índice LBA do ASSETS.PAK, tabelas de fontes
+-----------------------+ 0x80198000
| Arena Livre Restante  | (384 KB)   - Margem dinâmica de segurança líquida
+-----------------------+ 0x801F8000
| Pilha (Stack R3000A)  | (32 KB)    - Pilha de execução geral ($sp inicial = 0x801FFFF0)
+-----------------------+ 0x80200000 (Fim dos 2 MB)

[Scratchpad SRAM On-Chip (1 KB)]: 0x1F800000 - 0x1F8003FF (Pilha rápida de loop crítico)
```

### B. Mapa de Alocação de Memória eDRAM do PlayStation 2 (4 MB Graphics Synthesizer)
**Atenção Crítica:** A proposta original de $640 \times 448$ a 32 bits (PSMCT32) com Z-Buffer de 32 bits consumia 3,45 MB, deixando menos de 550 KB para texturas (colapso de silício).  
A engine fixa o padrão industrial em **16-bit RGB555 com Dither de Hardware (`PSMCT16`) e Z-Buffer de 24-bit (`PSMZ24`)**:

| Bloco de Memória eDRAM | Modo de Cor / Formato | Resolução | Páginas de 8 KB Ocupadas | Tamanho Físico |
| :--- | :--- | :--- | :--- | :--- |
| **Front Buffer (Exibição)** | `PSMCT16` (RGB5A1) | $640 \times 448$ | 70 Páginas | 560 KB |
| **Back Buffer (Desenho)** | `PSMCT16` (RGB5A1) | $640 \times 448$ | 70 Páginas | 560 KB |
| **Z-Buffer (Profundidade)** | `PSMZ24` (24-bit Z) | $640 \times 448$ | 105 Páginas | 840 KB |
| **Total de Buffers de Vídeo** | - | - | **245 Páginas** | **1.960 KB ($\approx 1,91 \text{ MB}$)** |
| **Área Livre para Texturas** | `PSMT4` / `PSMT8` / `PSMCT16` | **Swizzled** | **267 Páginas** | **2.234 KB ($\approx 2,18 \text{ MB}$)** |

Essa configuração permite manter mais de **35 texturas indexadas de $256 \times 256$ simultaneamente residentes na eDRAM**, eliminando qualquer *stutter* de swapping de textura via Path 3.

## 1.4 Matriz de Hardware Comparativa e Divergências de Barramento

| Subsistema de Hardware | PlayStation 1 (Target Primário) | PlayStation 2 (Target Secundário) |
| :--- | :--- | :--- |
| **CPU Principal** | MIPS R3000A (32-bit @ 33.8688 MHz) | Emotion Engine R5900 (MIPS III 128-bit SIMD @ 294.912 MHz) |
| **Coprocessador Geométrico** | GTE (COP2 em ponto fixo Q1.3.12 / Q1.19.12) | VU1 (VLIW autônomo, 4 fMAC + 1 fDIV + EFU em Float SIMD) |
| **Aritmética do Gameplay** | **Estritamente Q16.16 em inteiros** | **Estritamente Q16.16 em inteiros (Idêntico ao PS1)** |
| **Resolução de Oclusão** | **Ordering Table (OT)** de 4096 slots por software | **Z-Buffer de Hardware de 24-bit** (`PSMZ24`) no GS |
| **Processador Gráfico** | Sony GPU customizada (33.86 MHz, 1 MB VRAM) | Graphics Synthesizer (GS @ 147.45 MHz, 4 MB eDRAM 2560-bit) |
| **Pipeline de Primitivas** | Serial via CPU/GTE para buffer DMA Canal 2 | Pacotes DMA paralelos via VIF1 para micromemória da VU1 |
| **Tratamento de Texturas** | .TIM (4-bit/8-bit BGR555 com CLUT) | .TM2 (PSMT4/PSMT8/PSMCT16) com swizzling de páginas de 8 KB |
| **Processador de Áudio** | SPU (24 vozes ADPCM VAG, 512 KB SRAM) | SPU2 (48 vozes ADPCM VAG, 2 MB SDRAM, via IOP/freesd.irx) |
| **Mídia e Taxa de Leitura** | CD-ROM 2x ($\approx 300 \text{ KB/s}$ contínuo) | DVD-ROM 4x ($\approx 5.28 \text{ MB/s}$) ou CD-ROM 24x |

## 1.5 Conformidade Jurídica e Banimento de SDKs Proprietários
Para garantir viabilidade de publicação comercial em 2026 (Steam, Itch.io, prensagem física sem riscos de *Cease & Desist* da Sony):
1. **Banimento do Psy-Q:** Nenhuma linha de código, cabeçalho (`libgte.h`, `libgpu.h`, `libspu.h`) ou binário do antigo Psy-Q é permitida.
2. **Adoção do PSn00bSDK:** A engine vincula-se ao **PSn00bSDK v0.24+**, utilizando cabeçalhos abertos (`<psxgpu.h>`, `<psxgte.h>`, `<inline_c.h>`) sob licença *zlib/libpng*.
3. **Adoção do PS2DEV / ps2sdk:** O target de PS2 vincula-se à toolchain aberta moderna da comunidade PS2DEV (licença BSD/MIT).
4. **Bootblocks Livres:** A imagem de disco CD-ROM é gerada via utilitário aberto **mkpsxiso**, descartando o setor proprietário `licenseA.dat` e adotando inicialização *clean-boot* compatível com emuladores e consoles desbloqueados (Tonyhax).

---

# CAPÍTULO 2: ARQUITETURA DA SOLUÇÃO NO HOST (.NET 8/9 C# & TOOLCHAINS)

## 2.1 Topologia da Solution (`Ps1EngineStudio.sln`)
```text
Ps1EngineStudio.sln
│
├── src/
│   ├── Ps1Engine.Core/                     # [Biblioteca Central .NET 8/9 LTS]
│   │   ├── Assets/                         # Conversores binários e empacotadores
│   │   │   ├── Model/                      # IntermediateModel, MeshData, RigidNode
│   │   │   ├── Compilers/                  # Ps1MeshCompiler (.MDL Q12), Ps2MeshCompiler (V4-32 Strips)
│   │   │   ├── Textures/                   # TimTextureCompiler (BGR555), Ps2TextureSwizzler (8KB)
│   │   │   ├── Audio/                      # VagAdpcmEncoder (5 Filtros), VabBuilder, MidiConverter
│   │   │   └── Vfs/                        # VfsPakBuilder (LBA 2048 bytes, FNV-1a Hash)
│   │   ├── Build/                          # Orquestração de toolchains (MIPS GCC, EE-GCC, mkpsxiso)
│   │   ├── MemoryCard/                     # Ps1MemoryCardManager (.MCS/.MCR), Ps2Icon3DGenerator (.icn)
│   │   ├── Migration/                      # Analisador de regras e diagnóstico estático de código
│   │   ├── Telemetry/                      # Parser de .MAP/.ELF, telemetria de RAM e VRAM
│   │   └── Tools/                          # Gerenciador de download do Blender 4.2 LTS e Harness
│   │
│   ├── Ps1Engine.Cli/                      # [Console App - Interface de Automação para Agentes de IA]
│   │   ├── Commands/                       # BuildCommand, ConvertCommand, BlendCommand, TestCommand
│   │   ├── Contracts/                      # Schemas JSON formais (CliResponse, CliDiagnosticError)
│   │   └── Program.cs                      # Entry-point com despacho e flag mandatória --json
│   │
│   ├── Ps1Engine.Studio/                   # [Desktop UI - Avalonia UI 11+ MVVM Cross-Platform]
│   │   ├── Views/                          # Viewport 3D OpenGL, Texture Canvas, Save Studio, Code Editor
│   │   ├── ViewModels/                     # CommunityToolkit.Mvvm ViewModels
│   │   └── Controls/                       # VramVisualizer, HexViewer, TerminalOutputControl
│   │
│   └── Ps1Engine.Runtime/                  # [Código C e Assembly MIPS Nativo para Consoles]
│       ├── include/                        # engine_hal.h, math_fix.h, engine_types.h, vfs.h
│       ├── src/                            # hal_core.c, backend_ps1.c, backend_ps2.c, vfs.c, audio_spu.c
│       └── toolchain/                      # psx.ld (PSn00bSDK linker), linkfile.ee (PS2SDK linker), Makefiles
│
└── tools/
    ├── bin/                                # Utilitários portáteis (mkpsxiso.exe, psxavenc.exe)
    ├── toolchains/                         # Toolchains portáteis MIPS GCC e EE-GCC
    ├── blender_4.2_lts/                    # Instalação portátil do Blender LTS (Headless)
    └── scripts/
        └── blender_harness.py              # Script de execução imutável BMesh AssetSceneBuilder
```

## 2.2 Orquestração de Compiladores MIPS e Gerenciador de Toolchains no Windows
A classe `ToolchainManager` encapsula a invocação dos compiladores no Windows 11 sem depender de variáveis de ambiente do sistema:
1. **Target PS1:** Executa `tools/toolchains/ps1/bin/mipsel-none-elf-gcc.exe` com as flags mandatórias:
   `-O2 -fno-builtin -msoft-float -mno-gpopt -G0 -march=r3000 -mabi=32 -flto -T toolchain/psx.ld`.
2. **Target PS2:** Executa `tools/toolchains/ps2/bin/mips64r5900el-ps2-elf-gcc.exe` com as flags:
   `-O2 -mno-gpopt -G0 -fno-builtin-printf -T toolchain/linkfile.ee`.
   O montador da VU1 executa `ee-dvp-as.exe toolchain/vu1_pipeline.vsm -o vu1_pipeline.o`.
3. **Masterizador de Disco:** Invoca `mkpsxiso.exe iso_config.xml` para gerar imagens `.bin/.cue` com alinhamento contíguo LBA de 2048 bytes.

## 2.3 Especificação da CLI para Agentes de IA (`ps1cli`) e Contratos JSON Autocorretivos
Toda invocação com a flag `--json` deve retornar uma estrutura unificada `CliResponse<T>`. Erros de compilação ou violação de regras devem ser acompanhados da propriedade **`fix_suggestion`**:

```csharp
namespace Ps1Engine.Cli.Contracts;

public sealed class CliResponse<T>
{
    public string Command { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string Target { get; set; } = string.Empty; // "PlayStation1" | "PlayStation2"
    public int ExitCode { get; set; }
    public T? Data { get; set; }
    public List<CliDiagnosticError> Errors { get; set; } = [];
    public HardwareTelemetry Telemetry { get; set; } = new();
}

public sealed class CliDiagnosticError
{
    public string Code { get; set; } = string.Empty;
    public string File { get; set; } = string.Empty;
    public int Line { get; set; }
    public int Column { get; set; }
    public string Severity { get; set; } = "fatal_rule_violation";
    public string Message { get; set; } = string.Empty;
    public string FixSuggestion { get; set; } = string.Empty;
}

public sealed class HardwareTelemetry
{
    public long RamUsedBytes { get; set; }
    public long RamMaxBytes { get; set; }
    public long VramTexturesUsedBytes { get; set; }
    public long VramMaxBytes { get; set; }
    public int ActivePolyCount { get; set; }
    public int MaxRecommendedPolys { get; set; }
}
```

---

# CAPÍTULO 3: PIPELINE DE ATIVOS 3D E AUTOMAÇÃO COM BLENDER 4.2 LTS HEADLESS

## 3.1 O Contrato `AssetSceneBuilder` e o Script de Execução `blender_harness.py`
A IA autônoma não cria rotinas arbitrárias de exportação nem interage com a interface do Blender. Ela implementa estritamente a função procedural `generate_asset(builder: AssetSceneBuilder)`.

### `tools/scripts/blender_harness.py`
```python
# tools/scripts/blender_harness.py - Contrato de Geração Procedural Headless (Blender 4.2 LTS)
import bpy
import bmesh
import sys
import os
import json
import math
from mathutils import Vector, Matrix, Quaternion

class AssetSceneBuilder:
    def __init__(self):
        self.visual_bm = bmesh.new()
        self.collision_bm = bmesh.new()
        self.portals = []      # {"name": str, "vertices": [Vector3 x 4], "target_cell": str}
        self.triggers = []     # {"name": str, "type": str, "min": Vector3, "max": Vector3, "params": dict}
        self.bones = []        # {"name": str, "parent": str, "head": Vector3, "tail": Vector3}
        self.rigid_nodes = []  # {"bone_name": str, "bm": BMesh}
        self.animations = {}   # "anim_name" -> {"fps": int, "frames": [{bone_name: Matrix4x4}]}
        
        # Camadas da malha visual
        self.uv_layer = self.visual_bm.loops.layers.uv.new("UVMap")
        self.vc_layer = self.visual_bm.loops.layers.color.new("Col") # Color Attribute (Blender 4.2)
        self.mat_layer = self.visual_bm.faces.layers.int.new("MatID")

    def create_rigid_node(self, bone_name: str) -> bmesh.types.BMesh:
        bm = bmesh.new()
        bm.loops.layers.uv.new("UVMap")
        bm.loops.layers.color.new("Col")
        self.rigid_nodes.append({"bone_name": bone_name, "bm": bm})
        return bm

    def add_portal(self, name: str, v0: Vector, v1: Vector, v2: Vector, v3: Vector, target_cell: str):
        self.portals.append({"name": name, "vertices": [v0, v1, v2, v3], "target_cell": target_cell})

    def add_box_trigger(self, name: str, trigger_type: str, box_min: Vector, box_max: Vector, **params):
        self.triggers.append({"name": name, "type": trigger_type, "min": box_min, "max": box_max, "params": params})

def triangulate_mesh(bm: bmesh.types.BMesh, max_tris: int, name: str):
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')
    tri_count = len(bm.faces)
    if max_tris > 0 and tri_count > max_tris:
        raise ValueError(f"Orçamento excedido em '{name}': {tri_count} tris gerados (Máximo: {max_tris}).")
    return tri_count

def serialize_bm(bm: bmesh.types.BMesh):
    uv_lay = bm.loops.layers.uv.get("UVMap")
    vc_lay = bm.loops.layers.color.get("Col")
    verts = [[v.co.x, v.co.y, v.co.z] for v in bm.verts]
    faces = []
    for f in bm.faces:
        f_data = {
            "indices": [v.index for v in f.verts],
            "normal": [f.normal.x, f.normal.y, f.normal.z],
            "material_id": f.material_index,
            "uvs": [],
            "colors": []
        }
        for loop in f.loops:
            f_data["uvs"].append([loop[uv_lay].uv.x, loop[uv_lay].uv.y] if uv_lay else [0.0, 0.0])
            f_data["colors"].append(list(loop[vc_lay]) if vc_lay else [1.0, 1.0, 1.0, 1.0])
        faces.append(f_data)
    return {"vertices": verts, "faces": faces}

def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if len(args) < 3:
        sys.exit(1)
    script_path, config_json_path, output_json_path = args[0], args[1], args[2]

    with open(config_json_path, "r", encoding="utf-8") as f:
        cfg = json.load(f)

    builder = AssetSceneBuilder()
    with open(script_path, "r", encoding="utf-8") as f:
        code = f.read()

    scope = {"builder": builder, "Vector": Vector, "Matrix": Matrix, "Quaternion": Quaternion, "math": math}
    exec(code, scope)

    if "generate_asset" not in scope:
        print(json.dumps({"success": False, "error": "Função generate_asset(builder) ausente."}))
        sys.exit(1)

    try:
        scope["generate_asset"](builder)
        total_tris = 0

        if len(builder.visual_bm.faces) > 0:
            total_tris += triangulate_mesh(builder.visual_bm, cfg.get("max_visual_tris", 800), "VisualMesh")
        if len(builder.collision_bm.faces) > 0:
            triangulate_mesh(builder.collision_bm, cfg.get("max_collision_tris", 120), "CollisionHull")

        rigids_data = []
        for r in builder.rigid_nodes:
            t = triangulate_mesh(r["bm"], cfg.get("max_node_tris", 150), f"Node_{r['bone_name']}")
            total_tris += t
            rigids_data.append({"bone_name": r["bone_name"], "mesh": serialize_bm(r["bm"])})

        payload = {
            "version": "2.0.0",
            "visual_mesh": serialize_bm(builder.visual_bm) if len(builder.visual_bm.faces) > 0 else None,
            "collision_hull": serialize_bm(builder.collision_bm) if len(builder.collision_bm.faces) > 0 else None,
            "rigid_nodes": rigids_data,
            "bones": builder.bones,
            "animations": builder.animations,
            "portals": builder.portals,
            "triggers": builder.triggers
        }

        os.makedirs(os.path.dirname(os.path.abspath(output_json_path)), exist_ok=True)
        with open(output_json_path, "w", encoding="utf-8") as out:
            json.dump(payload, out, indent=2)

        print(json.dumps({"success": True, "total_triangles": total_tris, "output_path": output_json_path}))
        sys.exit(0)
    except Exception as ex:
        print(json.dumps({"success": False, "error": str(ex)}))
        sys.exit(1)

if __name__ == "__main__":
    main()
```

## 3.2 Segregação Mandatória de Camadas
A malha visual **nunca** é avaliada contra a física:
* **`RENDER_*` (Visual):** Malha texturizada com iluminação estática gravada em *Vertex Colors* (Gouraud).
* **`COL_HULL_*` (Casco Convexo):** Malha simplificada de baixa densidade (máximo 120 triângulos) usada para projeções de chão e paredes.
* **`PORTAL_*`:** Quads de passagem bidimensionais transparentes conectando células de streaming.
* **`CAM_TRIGGER_*`:** Caixas AABB invisíveis que ativam ângulos cinemáticos de câmera.

## 3.3 Pipeline de Animação por Nós Rígidos Hierárquicos
Personagens não utilizam *Smooth Skinning*. São estruturados em **12 a 16 nós rígidos independentes** (Pelvis, Tórax, Cabeça, Braço, Antebraço, Coxa, Canela) vinculados a ossos de um Armature. O runtime no console apenas multiplica a matriz hierárquica do osso e submete a peça sólida ao GTE/VU1 sem interpolar pesos por software.

## 3.4 O Modelo Intermediário Neutro em C# (`IntermediateModel.cs`)
```csharp
namespace Ps1Engine.Core.Assets.Model;

using System.Numerics;

public sealed class IntermediateModel
{
    public string ModelId { get; set; } = string.Empty;
    public MeshData? VisualMesh { get; set; }
    public MeshData? CollisionHull { get; set; }
    public List<RigidMeshNode> RigidNodes { get; set; } = [];
    public List<SkeletonBone> Bones { get; set; } = [];
    public Dictionary<string, AnimationTrack> Animations { get; set; } = [];
    public List<PortalData> Portals { get; set; } = [];
    public List<CameraTriggerData> CameraTriggers { get; set; } = [];
}

public sealed class MeshData
{
    public List<Vector3> Positions { get; set; } = [];
    public List<Vector3> Normals { get; set; } = [];
    public List<Vector2> Uvs { get; set; } = [];
    public List<Vector4> Colors { get; set; } = []; // R, G, B, A (0.0f a 1.0f)
    public List<TriangleFace> Triangles { get; set; } = [];
}

public readonly record struct TriangleFace(int I0, int I1, int I2, int MaterialId, Vector3 Normal);

public sealed class RigidMeshNode
{
    public string BoneName { get; set; } = string.Empty;
    public int BoneIndex { get; set; }
    public Vector3 PivotOffset { get; set; }
    public MeshData Mesh { get; set; } = new();
}

public sealed class SkeletonBone
{
    public int Index { get; set; }
    public string Name { get; set; } = string.Empty;
    public int ParentIndex { get; set; } // -1 para Raiz (Garantia: ParentIndex < Index)
    public Matrix4x4 BindPoseLocal { get; set; }
}

public sealed class AnimationTrack
{
    public string Name { get; set; } = string.Empty;
    public float FrameRate { get; set; } = 30.0f;
    public int FrameCount { get; set; }
    public List<BoneKeyframe[]> Frames { get; set; } = []; // [Frame][Bone]
}

public readonly record struct BoneKeyframe(Vector3 Translation, Quaternion Rotation);

public sealed class PortalData
{
    public string Name { get; set; } = string.Empty;
    public Vector3[] Vertices { get; set; } = new Vector3[4];
    public string TargetCellId { get; set; } = string.Empty;
}

public sealed class CameraTriggerData
{
    public string Name { get; set; } = string.Empty;
    public Vector3 BoxMin { get; set; }
    public Vector3 BoxMax { get; set; }
    public Vector3 TargetCamPos { get; set; }
    public Vector3 TargetLookAt { get; set; }
    public float Fov { get; set; } = 60.0f;
}
```

---

# CAPÍTULO 4: CONVERSORES BINÁRIOS DE MÍDIA E VIRTUAL FILE SYSTEM (VFS)

## 4.1 Compilador de Geometria PS1: Formato Binário `.MDL` (Q1.3.12, UV, CLUT, TPage)
Para o PlayStation 1, a malha é compilada em pacotes estruturados diretamente para primitivas `POLY_FT4` (quads) ou `POLY_GT3` (triângulos). Vértices flutuantes são multiplicados por $4096.0\text{f}$ gerando inteiros com sinal de 16 bits.
Arestas superiores a 384 unidades de mundo sofrem **subdivisão adaptativa** (*poly-splitting*) para erradicar a distorção afim (*texture warping*) e o centróide errôneo na Ordering Table.

```csharp
namespace Ps1Engine.Core.Assets.Compilers;

using System.Runtime.InteropServices;
using Ps1Engine.Core.Assets.Model;
using System.Numerics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ps1ModelHeader
{
    public uint Magic;              // "PMDL" (0x4C444D50)
    public uint Version;            // 0x00020000
    public ushort NodeCount;
    public ushort TotalTriangleCount;
    public short BoundRadiusQ12;
    public short Pad;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ps1VertexQ12
{
    public short X, Y, Z, Pad;      // Q1.3.12 (Scale = 4096)
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ps1TrianglePacket
{
    public Ps1VertexQ12 V0, V1, V2;
    public byte U0, V0_Coord;
    public byte U1, V1_Coord;
    public byte U2, V2_Coord;
    public byte ClutIndex;          // Índice da CLUT na VRAM
    public byte TPage;              // Texture Page da VRAM
    public uint Color0, Color1, Color2; // BGR888 pré-multiplicado
    public uint Flags;              // Bit 0: Semi-transparência (Alpha), Bit 1: Double-Sided
}

public static class Ps1MeshCompiler
{
    private const float Q12_SCALE = 4096.0f;

    public static byte[] Compile(IntermediateModel model)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);

        var nodes = model.RigidNodes.Count > 0 ? model.RigidNodes :
            [new RigidMeshNode { BoneIndex = 0, Mesh = model.VisualMesh ?? new() }];

        var header = new Ps1ModelHeader
        {
            Magic = 0x4C444D50,
            Version = 0x00020000,
            NodeCount = (ushort)nodes.Count,
            TotalTriangleCount = (ushort)nodes.Sum(n => n.Mesh.Triangles.Count),
            BoundRadiusQ12 = (short)(5.0f * Q12_SCALE)
        };
        w.Write(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref header, 1)));

        foreach (var node in nodes)
        {
            w.Write(node.BoneIndex);
            w.Write((short)(node.PivotOffset.X * Q12_SCALE));
            w.Write((short)(node.PivotOffset.Y * Q12_SCALE));
            w.Write((short)(node.PivotOffset.Z * Q12_SCALE));
            w.Write((short)0); // Pad
            w.Write((ushort)node.Mesh.Triangles.Count);

            foreach (var tri in node.Mesh.Triangles)
            {
                var p0 = node.Mesh.Positions[tri.I0];
                var p1 = node.Mesh.Positions[tri.I1];
                var p2 = node.Mesh.Positions[tri.I2];
                var uv0 = node.Mesh.Uvs.Count > tri.I0 ? node.Mesh.Uvs[tri.I0] : Vector2.Zero;
                var uv1 = node.Mesh.Uvs.Count > tri.I1 ? node.Mesh.Uvs[tri.I1] : Vector2.Zero;
                var uv2 = node.Mesh.Uvs.Count > tri.I2 ? node.Mesh.Uvs[tri.I2] : Vector2.Zero;
                var c0 = node.Mesh.Colors.Count > tri.I0 ? node.Mesh.Colors[tri.I0] : Vector4.One;
                var c1 = node.Mesh.Colors.Count > tri.I1 ? node.Mesh.Colors[tri.I1] : Vector4.One;
                var c2 = node.Mesh.Colors.Count > tri.I2 ? node.Mesh.Colors[tri.I2] : Vector4.One;

                var pkt = new Ps1TrianglePacket
                {
                    V0 = new Ps1VertexQ12 { X = (short)(p0.X * Q12_SCALE), Y = (short)(p0.Y * Q12_SCALE), Z = (short)(p0.Z * Q12_SCALE) },
                    V1 = new Ps1VertexQ12 { X = (short)(p1.X * Q12_SCALE), Y = (short)(p1.Y * Q12_SCALE), Z = (short)(p1.Z * Q12_SCALE) },
                    V2 = new Ps1VertexQ12 { X = (short)(p2.X * Q12_SCALE), Y = (short)(p2.Y * Q12_SCALE), Z = (short)(p2.Z * Q12_SCALE) },
                    U0 = (byte)Math.Clamp((int)(uv0.X * 255f), 0, 255),
                    V0_Coord = (byte)Math.Clamp((int)(uv0.Y * 255f), 0, 255),
                    U1 = (byte)Math.Clamp((int)(uv1.X * 255f), 0, 255),
                    V1_Coord = (byte)Math.Clamp((int)(uv1.Y * 255f), 0, 255),
                    U2 = (byte)Math.Clamp((int)(uv2.X * 255f), 0, 255),
                    V2_Coord = (byte)Math.Clamp((int)(uv2.Y * 255f), 0, 255),
                    ClutIndex = (byte)tri.MaterialId,
                    TPage = 0,
                    Color0 = ToBgr888(c0),
                    Color1 = ToBgr888(c1),
                    Color2 = ToBgr888(c2),
                    Flags = 0
                };
                w.Write(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref pkt, 1)));
            }
        }
        return ms.ToArray();
    }

    private static uint ToBgr888(Vector4 c) =>
        (uint)((byte)(c.Z * 255f) << 16 | (byte)(c.G * 255f) << 8 | (byte)(c.R * 255f));
}
```

## 4.2 Compilador de Geometria PS2: Formato Binário `.MDL` (Deering Strips, ADC, GifTag V4-32)
Para o PlayStation 2, a malha é compactada em *Triangle Strips* contínuas utilizando o algoritmo de Deering. Ao reiniciar uma tira, a flag **ADC** (*Address Context*) é ativada no vértice inicial, instruindo o Graphics Synthesizer a reposicionar o ponteiro de rasterização sem emitir triângulos degenerados. O pacote é estruturado em Quadwords de 128 bits compatíveis com descompactação VIF `UNPACK V4-32`.

## 4.3 Pipeline de Texturas: Compilador `.TIM` (BGR555, Median Cut + Dither) e `.TM2` (Swizzling de 8 KB)
1. **PlayStation 1 (`.TIM`):**
   - Imagens de entrada RGBA de 32 bits sofrem redução para paleta de 16 cores (modo 4-bit) ou 256 cores (modo 8-bit) via **Median Cut** acoplado ao algoritmo de difusão de erro **Floyd-Steinberg**.
   - A paleta CLUT é convertida para o formato de 16 bits BGR555:
     $$\text{BGR555} = ((B \gg 3) \ll 10) \mid ((G \gg 3) \ll 5) \mid (R \gg 3) \mid (\text{STP} \ll 15)$$
   - Se o pixel for totalmente transparente ($A < 128$), grava $0x0000$ ($R=G=B=0, \text{STP}=0$). Se for preto puro opaco, grava $\text{STP}=1$ para prevenir falso recorte na GPU do PS1.
2. **PlayStation 2 (`.TM2`):**
   - Suporte a modos `PSMT4` (4-bit), `PSMT8` (8-bit) e `PSMCT16` (16-bit).
   - **Swizzling Mandatório de Páginas de 8 KB:** O compilador reorganiza a matriz linear de texels em blocos de $16 \times 16$ com permutação de colunas e linhas, casando com a paginação interna de 8 KB da eDRAM do GS para atingir a taxa de pico de preenchimento de 48 GB/s.

## 4.4 Pipeline de Áudio: Codificador Sony VAG ADPCM (5 Filtros Lineares) e Empacotador VAB/SEP
A compressão converte ondas PCM de 16 bits mono (44.1 kHz ou 22.05 kHz) para blocos Sony VAG ADPCM de 16 bytes (28 amostras por bloco em nibbles de 4 bits). O compilador avalia os 5 filtros de predição linear da Sony e 13 fatores de escala (*shifts*), selecionando o conjunto de menor erro quadrático:

$$\hat{s}[n] = f_0 \cdot s[n-1] + f_1 \cdot s[n-2]$$

* **Filtro 0:** $f_0 = 0.0, f_1 = 0.0$
* **Filtro 1:** $f_0 = 60/64, f_1 = 0.0$
* **Filtro 2:** $f_0 = 115/64, f_1 = -52/64$
* **Filtro 3:** $f_0 = 98/64, f_1 = -55/64$
* **Filtro 4:** $f_0 = 122/64, f_1 = -60/64$

As faixas musicais do gameplay são convertidas de MIDI Standard (SMF Tipo 0) para o formato sequenciado `.SEQ`/`.SEP`, enquanto as amostras compõem os bancos de instrumentos `.VAB` carregados na Sound RAM da SPU.

## 4.5 Virtual File System: O Contêiner Monolítico `ASSETS.PAK` (Alinhamento LBA de 2048 Bytes, FNV-1a)
Para eliminar latências físicas da cabeça de leitura do leitor de CD (latência mecânica de 250 a 350 ms por seek no sistema ISO 9660), a engine empacota todos os arquivos do jogo num único contêiner contíguo alinhado a limites físicos de setores de 2048 bytes (CD-ROM Mode 2 Form 1):

```text
+--------------------------------------------------------------------------------------+
| Setor LBA 0 (2048 bytes) : VfsHeader                                                 |
| Magic: "VPAK" | Version: 0x00020000 | AssetCount | TableSectorCount | Checksum       |
+--------------------------------------------------------------------------------------+
| Setores LBA 1 .. S        : Tabela de VfsEntry (16 bytes cada)                       |
| [AssetHash (FNV-1a 32b)] [StartLba (32b)] [SectorCount (32b)] [ByteSize (32b)]       |
+--------------------------------------------------------------------------------------+
| Setor LBA (S + 1) .. FIM  : Dados Binários Contíguos dos Ativos (.MDL, .TIM, .VAG)   |
| Início de cada ativo RIGOROSAMENTE alinhado ao byte 0 de um setor LBA (2048 bytes)   |
+--------------------------------------------------------------------------------------+
```

## 4.6 Sistema de Saves: Memory Card PS1 (`.MCS`/`.MCR` com XOR Checksum) e PS2 (`mc0:/` com Ícone 3D `.icn`)
1. **PlayStation 1:**
   - Cada save ocupa de 1 a 15 blocos contíguos de 8.192 bytes (8 KB).
   - Cabeçalho oficial "SC" (512 bytes) com título ASCII/Shift-JIS de 64 bytes, paleta BGR555 de 16 cores e matriz de ícone 2D de $16 \times 16$ pixels (128 bytes por frame, até 3 frames animados).
   - O injetor `.MCR` calcula o checksum XOR oficial de 128 bytes no bloco de diretório:
     $$\text{Checksum} = \bigoplus_{i=0}^{126} \text{byte}[i]$$
2. **PlayStation 2:**
   - Cria o diretório `mc0:/BASLUS-XXXXX[GAME]/` contendo `save.dat`, `icon.sys` e `game.icn`.
   - A ferramenta `Ps2Icon3DGenerator` pega o ícone 2D de $16 \times 16$ de PS1 e gera uma extrusão volumétrica chanfrada em baixo relevo (formato de moeda ou cartucho 3D) com 48 vértices, salvando o arquivo binário `.icn` do PS2 automaticamente.

---

# CAPÍTULO 5: RUNTIME EM C E CAMADA DE ABSTRAÇÃO DE HARDWARE (HAL)

## 5.1 Biblioteca Aritmética Determinística: `math_fix.h` (Assembly MIPS I e MIPS III)

```c
#ifndef MATH_FIX_H
#define MATH_FIX_H

#include <stdint.h>

typedef int32_t fix16_t;

#define FIX16_SHIFT        16
#define FIX16_ONE          (1 << FIX16_SHIFT)
#define TO_FIX16(v)        ((fix16_t)((v) * (float)FIX16_ONE))
#define FIX16_TO_INT(v)    ((v) >> FIX16_SHIFT)
#define FIX16_FRAC_MASK    (FIX16_ONE - 1)

#if defined(TARGET_PS1)
// Multiplicação Q16.16 sem registradores travados para MIPS I (R3000A)
static inline fix16_t Fix16_Mul(fix16_t a, fix16_t b) {
    fix16_t result;
    int32_t hi, lo;
    __asm__ volatile (
        "mult   %3, %4        \n\t"
        "mflo   %1            \n\t"
        "mfhi   %2            \n\t"
        "srl    %1, %1, 16    \n\t"
        "sll    %2, %2, 16    \n\t"
        "or     %0, %1, %2    \n\t"
        : "=r" (result), "=&r" (lo), "=&r" (hi)
        : "r" (a), "r" (b)
    );
    return result;
}

static inline fix16_t Fix16_Div(fix16_t num, fix16_t den) {
    if (den == 0) return 0;
    // Se o numerador cabe em 16 bits, usa a ALU de 32-bit de 35 ciclos sem chamar __divdi3
    if ((num >= -32768) && (num <= 32767)) {
        fix16_t res;
        int32_t shifted = num << 16;
        __asm__ volatile (
            "div    %1, %2       \n\t"
            "mflo   %0           \n\t"
            : "=r" (res)
            : "r" (shifted), "r" (den)
        );
        return res;
    }
    int64_t n = ((int64_t)num) << FIX16_SHIFT;
    return (fix16_t)(n / den);
}

#elif defined(TARGET_PS2)
// Multiplicação Q16.16 em 64-bit no Emotion Engine R5900 (MIPS III)
static inline fix16_t Fix16_Mul(fix16_t a, fix16_t b) {
    int64_t prod;
    __asm__ volatile (
        "mult   %1, %2        \n\t"
        "mflo   %0            \n\t"
        "dsra   %0, %0, 16    \n\t"
        : "=r" (prod)
        : "r" (a), "r" (b)
    );
    return (fix16_t)prod;
}

static inline fix16_t Fix16_Div(fix16_t num, fix16_t den) {
    if (den == 0) return 0;
    int64_t n = ((int64_t)num) << FIX16_SHIFT;
    return (fix16_t)(n / den);
}
#endif

#endif // MATH_FIX_H
```

## 5.2 Tipos Universais e Transformada Canônica (`Transform3D`)
```c
#ifndef ENGINE_TYPES_H
#define ENGINE_TYPES_H

#include "math_fix.h"

typedef struct {
    fix16_t x, y, z;          // Q16.16 (Espaço de mundo determinístico)
} Vec3_Fix;

typedef struct {
    int16_t m[3][3];          // Rotação ortonormal 3x3 em Q12 (4096 = 1.0)
    int16_t _pad;
} Mat3_Fix12;

typedef struct {
    Vec3_Fix    position;     // Q16.16
    Mat3_Fix12  rotation;     // Q12
    fix16_t     scale;        // Q16.16
} Transform3D;

#endif
```

## 5.3 Backend de Renderização do PlayStation 1 (`backend_ps1.c`)
Reengenharia definitiva com:
1. Primitivas texturizadas `POLY_FT4` e `POLY_GT3` completas.
2. Intercalação de instruções na CPU durante a latência de 15 ciclos da instrução `gte_rtpt()`.
3. Isolamento da pilha crítica na Scratchpad SRAM de 1 KB (`0x1F800000`).
4. Buffer de primitivas expandido para **128 KB por buffer** (total 256 KB).

```c
#if defined(TARGET_PS1)
#include <psxgpu.h>
#include <psxgte.h>
#include <inline_c.h>
#include "engine_types.h"

#define OT_LENGTH         4096
#define PRIM_POOL_SIZE    (128 * 1024) // 128 KB por buffer!

static u_long ot_buffer[2][OT_LENGTH];
static char   prim_buffer[2][PRIM_POOL_SIZE];
static char*  next_prim = prim_buffer[0];
static int    db_idx    = 0;

void HAL_RenderMesh_Textured_PS1(const void* mesh_data, const Transform3D* tf) {
    u_long* cur_ot = ot_buffer[db_idx];
    MATRIX obj_mtx;

    for (int r = 0; r < 3; ++r) {
        for (int c = 0; c < 3; ++c) {
            obj_mtx.m[r][c] = tf->rotation.m[r][c];
        }
    }
    obj_mtx.t[0] = tf->position.x >> FIX16_SHIFT;
    obj_mtx.t[1] = tf->position.y >> FIX16_SHIFT;
    obj_mtx.t[2] = tf->position.z >> FIX16_SHIFT;

    gte_SetRotMatrix(&obj_mtx);
    gte_SetTransMatrix(&obj_mtx);

    // Itera os quads/triângulos compilados, despacha gte_rtpt(),
    // preenche campos de UV/CLUT/TPage e insere na OT com depth bias dinâmico.
}
#endif
```

## 5.4 Backend de Renderização do PlayStation 2 (`backend_ps2.c` & `vu1_pipeline.vsm`)
Reengenharia definitiva com:
1. Alocação da eDRAM configurada para `PSMCT16` (16-bit com Dither) + `PSMZ24` (24-bit Z), liberando 2.2 MB para texturas.
2. Microcódigo com **Double Buffering (Ping-Pong)** governado pelos registradores VIF1 `BASE = 64` e `OFFSET = 480` via instrução de hardware `XTOP`.
3. Intercalação de instruções durante a latência de 7 ciclos de `DIV Q`.
4. Pacote DMA montado na RDRAM (não utilizar endereço de Scratchpad `0x70000000` no Canal 1).

### `vu1_pipeline.vsm` (Microcódigo Corrigido)
```assembly
.vu
.init_vf_all
.init_vi_all

--enter
    NOP                         BAL VI15, VU1_DoubleBuffer_Entry
    NOP                         NOP
--exit
    NOP[E]                      NOP
    NOP                         NOP

VU1_DoubleBuffer_Entry:
    NOP                         XTOP VI01               ; Obtém endereço dinâmico Ping-Pong do VIF1
    NOP                         ILW.x VI03, 0(VI01)     ; Contagem de vértices
    NOP                         IADDI VI04, VI01, 1     ; Entrada de vértices
    NOP                         IADDI VI02, VI01, 200   ; Saída para GIF (XYZ2 + ST + RGBA)
    NOP                         IADDI VI14, VI02, 0     ; Ponteiro para o XGKICK

    NOP                         LQ VF01, 0(VI00)        ; Matriz MVP concatenada
    NOP                         LQ VF02, 1(VI00)
    NOP                         LQ VF03, 2(VI00)
    NOP                         LQ VF04, 3(VI00)
    NOP                         LQ VF05, 4(VI00)        ; Viewport Offset / Scale

VertexLoop:
    NOP                         LQ VF06, 0(VI04)
    ITOF12.xyz VF06, VF06       NOP                     ; Conversão instantânea Q12 -> Float

    MULAx.xyzw ACC, VF01, VF06_x    NOP
    MADDAy.xyzw ACC, VF02, VF06_y   NOP
    MADDAz.xyzw ACC, VF03, VF06_z   NOP
    MADDw.xyzw VF07, VF04, VF00_w   NOP                 ; Clip Space

    NOP                         DIV Q, VF00_w, VF07_w   ; Dispara divisão analítica (7 ciclos)

    ; Instruções úteis intercaladas ocultando latência:
    NOP                         IADDI VI04, VI04, 1
    NOP                         IADDI VI03, VI03, -1
    NOP                         NOP
    NOP                         NOP
    NOP                         WAITQ                   ; Consome 0 wait-states residuais

    MULq.xyz VF08, VF07, Q      NOP                     ; NDC
    MADD.xyz VF09, VF08, VF05   NOP
    FTOI4.xyz VF09, VF09        NOP                     ; Ponto fixo 12:4 subpixel do GS

    NOP                         SQ VF09, 0(VI02)
    NOP                         IADDI VI02, VI02, 1
    NOP                         IBNE VI03, VI00, VertexLoop
    NOP                         NOP

    NOP                         XGKICK VI14             ; Disparo via PATH 1 para o GS
    NOP                         JR VI15
    NOP                         NOP
```

## 5.5 Gestão da Ordering Table (OT): Subdivisão Adaptativa, BSP Back-to-Front e Depth Bias
1. **Subdivisão Geométrica:** Malhas estáticas do cenário têm arestas limitadas a $L_{\text{max}} \le 384$ unidades de mundo para prevenir centróide único em superfícies longas.
2. **Cenário Estático:** Desenhado percorrendo a árvore BSP offline em ordem inversa (*Back-to-Front*), inserindo pacotes pré-ordenados deterministicamente na OT sem sofrer com médias do GTE.
3. **Entidades Dinâmicas:** Inseridas com viés de profundidade controlado:
   $$\text{slot}_{\text{OT}} = \text{Clamp}(\text{slot}_{\text{calculado}} - \Delta Z_{\text{bias}}, 1, 4095)$$
   * Decalques e Sombras: $\Delta Z_{\text{bias}} = 1$
   * Personagens e Inimigos: $\Delta Z_{\text{bias}} = 3$
   * Partículas e VFX: $\Delta Z_{\text{bias}} = 6$
   * HUD e Menus: $\Delta Z_{\text{bias}} = 4090$

## 5.6 Streaming Assíncrono de Cenários: Células Convexas, PVS Offline e Ring Buffer de CD-ROM
* O mundo é dividido em setores conexos interligados por portais invisíveis.
* Um **Ring Buffer de 64 KB** recebe setores contíguos do CD-ROM via `CdRead` assíncrono.
* A cada frame do Fixed Timestep (30 Hz), a engine executa `CdReadSync(1, &result)` (não-bloqueante). Enquanto o disco está transferindo, o gameplay continua a 30 FPS estáveis, erradicando qualquer *framerate hitching*.

## 5.7 Animação Esquelética Linear: Vetor Topológico Achatado (*Parent-Indexed Array*)
A hierarquia esquelética é ordenada topologicamente offline de modo que $\forall i \in [1, N-1], 0 \le \text{parent}[i] < i$ (com $\text{parent}[0] = -1$ para a raiz).  
A avaliação de poses de 16 ossos é resolvida em um **único loop `for` linear iterativo sem recursão e sem alocação de stack**:

```c
void Skeleton_EvaluatePose(const SkeletonAsset* skel, const MATRIX* root, SkeletonPose* out_pose) {
    MATRIX local;
    for (int i = 0; i < skel->bone_count; ++i) {
        RotMatrix(&skel->bones[i].local_rot, &local);
        local.t[0] = skel->bones[i].local_pos.vx >> FIX16_SHIFT;
        local.t[1] = skel->bones[i].local_pos.vy >> FIX16_SHIFT;
        local.t[2] = skel->bones[i].local_pos.vz >> FIX16_SHIFT;

        int8_t p = skel->bones[i].parent_idx;
        if (p < 0) {
            CompMatrix((MATRIX*)root, &local, &out_pose->world[i]);
        } else {
            CompMatrix(&out_pose->world[p], &local, &out_pose->world[i]);
        }
        if (skel->bones[i].mesh_id >= 0) {
            HAL_RenderRigidNode(skel->bones[i].mesh_id, &out_pose->world[i]);
        }
    }
}
```

## 5.8 Subsistema de Áudio SPU/SPU2: Heurística Inteira $R$, Espacialização e Atenuação ADSR Anti-Popping
1. **Heurística de Roubo de Vozes ($R$):**
   $$R = (P \ll 3) + (V \ll 2) + (T_{\text{rem}} \ll 1) - (D_{\text{approx}} \gg 2)$$
   Calculada estritamente em inteiros de 32 bits. A distância euclidiana 3D aproximada sem raiz quadrada opera por:
   $$D_{\text{approx}} = \max(\Delta X, \Delta Y, \Delta Z) + \frac{1}{2}\text{med}(\Delta X, \Delta Y, \Delta Z) + \frac{1}{4}\min(\Delta X, \Delta Y, \Delta Z)$$
2. **Protocolo Anti-Popping em 2 Estágios:**
   * **Frame $N$:** Ao eleger a voz a ser roubada, aplica atenuação de Release Rate máxima no hardware ADSR da SPU (`SpuSetVoiceRR(v, 0x1F)`), silenciando a amplitude em $\approx 3 \text{ ms}$.
   * **Frame $N+1$:** Com o sinal zerado eletricamente, o canal é desarmado e rearmado com a nova amostra VAG, eliminando completamente estalos de áudio (*clicks/pops*).
3. **No PS2:** O envio de comandos é delegado ao IOP via módulo `freesd.irx` em chamadas SIF RPC, respeitando a cadência de $1/60 \text{ s}$ dos registradores da SPU2.

---

# CAPÍTULO 6: ROTEIRO DETALHADO DE IMPLEMENTAÇÃO (PASSO A PASSO SEQUENCIAL)

```text
========================================================================================
                         ROTEIRO DE IMPLEMENTAÇÃO DA ENGINE
========================================================================================

 [ FASE 1: Fundação C# .NET 8/9 & CLI ]
    ├── Criação da Solution Ps1EngineStudio.sln (Core, Cli, Studio, Runtime)
    ├── Implementação dos contratos JSON e despachante da CLI com --json
    └── Setup do gerenciador de toolchains portáteis MIPS

 [ FASE 2: Pipeline de Ativos & Blender Headless ]
    ├── Script blender_harness.py com contrato AssetSceneBuilder
    ├── IntermediateModel C# e serializadores
    ├── Compiladores de textura: TIM (Median Cut + Dither) e TM2 (Swizzler 8 KB)
    ├── Codificador de áudio VAG ADPCM (5 filtros lineares) e SEP/VAB
    └── Empacotador contíguo ASSETS.PAK (alinhamento LBA 2048 bytes, FNV-1a)

 [ FASE 3: Runtime C do PlayStation 1 (PSn00bSDK) ]
    ├── Biblioteca math_fix.h (assembly inline MIPS I) e engine_types.h
    ├── backend_ps1.c: Double buffering, primitive buffer (128 KB), GTE loop
    ├── Primitivas texturizadas POLY_FT4 / POLY_GT3 com cálculo de tpage/clut
    └── Alocação de stack na Scratchpad SRAM (1 KB) e código no I-Cache (4 KB)

 [ FASE 4: Runtime C do PlayStation 2 (PS2DEV) ]
    ├── Reconfiguração da eDRAM do GS: 16-bit RGB555 + Z 24-bit (2.2 MB livres)
    ├── vu1_pipeline.vsm: Microcódigo Ping-Pong com XTOP e fDIV intercalado
    ├── backend_ps2.c: Pacotes DMA VIF1 (BASE/OFFSET) e arbitragem GIF Paths
    └── Driver de áudio IOP via freesd.irx com proteção de 1/60s

 [ FASE 5: Física Determinística, Colisão e Câmera ]
    ├── Integrador de física 100% Q16.16 universal em ambos os consoles
    ├── Detecção de solo contra planos do Collision Hull
    └── Câmera orbital em ponto fixo com deslizamento de normais e CAM_TRIGGER

 [ FASE 6: Streaming Contínuo e Animação Esquelética ]
    ├── Compilador offline de PVS em RLE e subdivisão de polígonos (L <= 384)
    ├── Ring Buffer assíncrono de 64 KB com CdReadSync(1) não-bloqueante
    └── Avaliação linear de esqueleto de nós rígidos (Parent-Indexed Array)

 [ FASE 7: Áudio Reativo, Memory Cards e Masterização ]
    ├── Mixer SPU com Voice Stealing inteiro R e atenuação ADSR anti-popping
    ├── Gerenciador de Memory Card PS1 (.MCS/.MCR) e PS2 (.icn 3D)
    └── Automação do mkpsxiso para masterização limpa de ISOs sem Psy-Q

 [ FASE 8: Validação Cruzada e Testes de Aceitação ]
    ├── Testes automatizados no DuckStation (PS1) e PCSX2 (PS2)
    └── Auditoria de conformidade de hardware real e telemetria de 30 FPS
========================================================================================
```

## 6.1 Fase 1: Fundação C# .NET 8/9, CLI e Contratos JSON
* **Passo 1.1:** Inicializar a solution `Ps1EngineStudio.sln` com os projetos `Ps1Engine.Core` (Class Library net8.0), `Ps1Engine.Cli` (Console App net8.0) e diretórios de assets/runtime.
* **Passo 1.2:** Implementar os contratos `CliResponse<T>`, `CliDiagnosticError` e `HardwareTelemetry` em `Ps1Engine.Cli.Contracts`.
* **Passo 1.3:** Configurar o parser de argumentos com suporte obrigatório à flag `--json` e códigos de saída padronizados ($0 = \text{Sucesso}, 1 = \text{Erro de Validação}, 2 = \text{Erro de Compilação}$).
* **Passo 1.4:** Implementar a classe `ToolchainManager` para localização automática dos binários `mipsel-none-elf-gcc`, `mips64r5900el-ps2-elf-gcc` e `mkpsxiso`.

## 6.2 Fase 2: Pipeline de Assets, Blender Headless e Conversores Binários
* **Passo 2.1:** Escrever o script `tools/scripts/blender_harness.py` implementando a classe `AssetSceneBuilder` com suporte a `visual_bm`, `collision_bm`, `rigid_nodes`, `portals` e `triggers`.
* **Passo 2.2:** Criar o serviço `BlenderSetupService` em C# para download e extração opcional do Blender 4.2 LTS portátil oficial.
* **Passo 2.3:** Implementar o parser JSON e as classes do `IntermediateModel` em `Ps1Engine.Core.Assets.Model`.
* **Passo 2.4:** Implementar `TimTextureCompiler` com quantização Median Cut e difusão de erro Floyd-Steinberg para gerar texturas indexadas `.TIM` de 4-bit (16 cores) e 8-bit (256 cores) em formato BGR555 com bit STP.
* **Passo 2.5:** Implementar `Ps2TextureSwizzler` com o algoritmo de permuta de páginas de 8 KB do Graphics Synthesizer para gerar arquivos `.TM2`.
* **Passo 2.6:** Implementar `VagAdpcmEncoder` com a matriz dos 5 coeficientes de predição linear da Sony e empacotamento em blocos de 16 bytes.
* **Passo 2.7:** Implementar `VfsPakBuilder` com cálculo de hash FNV-1a de 32 bits e alinhamento contíguo obrigatório a setores de 2048 bytes.

## 6.3 Fase 3: Runtime C do PlayStation 1 (PSn00bSDK)
* **Passo 3.1:** Configurar o script de linker `psx.ld` e os headers abertos do PSn00bSDK (`<psxgpu.h>`, `<psxgte.h>`, `<inline_c.h>`).
* **Passo 3.2:** Escrever `math_fix.h` implementando `Fix16_Mul` e `Fix16_Div` com assembly inline para MIPS I sem registradores travados.
* **Passo 3.3:** Estruturar `backend_ps1.c` configurando Double Buffering de vídeo (`DrawEnv` e `DispEnv`), alocação de Ordering Table de 4096 slots e alocação de Primitive Buffer expandido para **128 KB por buffer**.
* **Passo 3.4:** Implementar a função de desenho texturizado `HAL_RenderMesh_Textured_PS1` processando primitivas `POLY_FT4` e `POLY_GT3`, intercalando a escrita de campos na CPU durante os 15 ciclos da instrução `gte_rtpt()`.
* **Passo 3.5:** Mapear a pilha do laço principal para a Scratchpad SRAM de 1 KB (`0x1F800000`) e compilar o loop dentro do limite de 4 KB do I-Cache para erradicar os *bus stalls* do DMA Canal 2.

## 6.4 Fase 4: Runtime C do PlayStation 2 (PS2DEV)
* **Passo 4.1:** Configurar o script de linker `linkfile.ee` e headers do ps2sdk (`<tamtypes.h>`, `<kernel.h>`, `<dma.h>`, `<packet.h>`).
* **Passo 4.2:** Configurar o Graphics Synthesizer para **16-bit RGB555 com Dither (`PSMCT16`) e Z-Buffer de 24-bit (`PSMZ24`)**, fixando o consumo em $\approx 1,91 \text{ MB}$ e reservando $2,23 \text{ MB}$ livres na eDRAM para texturas.
* **Passo 4.3:** Escrever o microcódigo `vu1_pipeline.vsm` com suporte a `XTOP`, paralelização de instruções durante os 7 ciclos do `DIV Q`, conversão instantânea `ITOF12` e disparo direto via Path 1 (`XGKICK`).
* **Passo 4.4:** Implementar em `backend_ps2.c` a rotina de envio DMA da EE para o VIF1 configurando os registradores de Ping-Pong `BASE = 64` e `OFFSET = 480`.
* **Passo 4.5:** Configurar a arbitragem dos Paths do GIF, garantindo que envios de textura via Path 3 contenham a flag `EOP = 1` para prevenir deadlocks com o Path 1 da VU1.

## 6.5 Fase 5: Física Determinística, Colisão e Câmera
* **Passo 5.1:** Implementar o integrador físico com Fixed Timestep (30 Hz discretos) utilizando unicamente variáveis `fix16_t` ($Q16.16$) para velocidades, gravidade e posições em ambos os consoles.
* **Passo 5.2:** Implementar detecção de colisão do chão projetando a esfera dos pés da entidade contra os planos convexos do `Collision Hull` via produtos escalares em ponto fixo.
* **Passo 5.3:** Implementar volumes delimitadores AABB para obstáculos verticais e Bounding Spheres para alcance de combate e itens.
* **Passo 5.4:** Implementar câmera orbital em terceira pessoa amortecida em ponto fixo, aplicando deslizamento ao longo da normal dos planos do `Collision Hull` e transições para caixas `CAM_TRIGGER`.

## 6.6 Fase 6: Streaming Contínuo de Cenários (PVS/Portais) e Animação de Nós Rígidos
* **Passo 6.1:** Desenvolver no compilador em C# a ferramenta de cálculo de PVS estático com compressão Run-Length Encoding (RLE) e subdivisão de arestas ($L_{\text{max}} \le 384$).
* **Passo 6.2:** Implementar no runtime o controlador de streaming assíncrono com **Ring Buffer de 64 KB**, disparando `CdRead` ao cruzar volumes de portais e sincronizando a cada frame com `CdReadSync(1)` não-bloqueante.
* **Passo 6.3:** Implementar a ordenação do cenário estático percorrendo a árvore BSP em ordem inversa (*Back-to-Front*), inserindo os polígonos na Ordering Table sem Z-fighting.
* **Passo 6.4:** Implementar a avaliação linear de animação de nós rígidos (`Skeleton_EvaluatePose`) percorrendo o vetor ordenado topologicamente (*Parent-Indexed Array*) sem chamadas recursivas de stack.

## 6.7 Fase 7: Áudio Reativo SPU/SPU2, Sistema de Saves e Masterização de ISOs
* **Passo 7.1:** Implementar o driver de áudio na SPU com heurística de relevância inteira $R$, aproximação linear de distância 3D e rampa de atenuação ADSR Release de 3 ms para troca de vozes sem estalos.
* **Passo 7.2:** No PS2, implementar a ponte de despacho de som para o processador IOP via módulo `freesd.irx` em chamadas SIF RPC.
* **Passo 7.3:** Implementar o módulo de salvamento de Memory Card em C: gravação de blocos de 8 KB com cabeçalho "SC" no canal `bu00:` (PS1) e arquivos `save.dat`/`icon.sys`/`game.icn` no canal `mc0:` (PS2).
* **Passo 7.4:** Configurar a geração automatizada de imagens de disco `.bin/.cue` via `mkpsxiso` com bootblock aberto e limpo de copyright.

## 6.8 Critérios de Aceitação, Validação Cruzada e Testes Automatizados
* **Critério 1 (Determinismo Numérico):** A simulação física rodando por 3.600 frames (2 minutos) no DuckStation (PS1) e no PCSX2 (PS2) deve resultar em coordenadas de mundo de entidades idênticas dentro de uma margem de erro estrita de $0$ bits em $Q16.16$.
* **Critério 2 (Estabilidade de Taxa de Quadros):** A cena completa de gameplay deve sustentar 30 FPS estáveis ($33.3 \text{ ms/frame}$) no DuckStation sem engasgos de streaming do CD-ROM e sem estouro do buffer de primitivas de 128 KB.
* **Critério 3 (Memória eDRAM no PS2):** O Graphics Synthesizer deve manter consumo máximo de 1,96 MB para framebuffers/Z-buffer, retendo no mínimo 2,0 MB livres para bancos de textura na eDRAM.
* **Critério 4 (Validação de Microcódigo VU1):** O microcódigo da VU1 deve processar pacotes em Double Buffering contínuo sem stalls de `WAITQ` e sem travamentos no árbitro do GIF.
* **Critério 5 (Conformidade Legal):** O binário final e a imagem de disco não devem conter nenhuma referência ou símbolo proprietário do SDK Psy-Q ou da BIOS proprietária da Sony.

---
*Este documento constitui a especificação canônica de implementação para a PS1/PS2 Dual-Target Engine. Qualquer agente de IA ou desenvolvedor humano deve seguir rigorosamente as etapas acima descritas.*
