---
name: ps1-ps2-engine-dev
description: Diretrizes mandatórias de engenharia de software para o desenvolvimento da PS1/PS2 Dual-Target 3D Engine. Impõe regras estritas de silício para o MIPS R3000A, GTE, PSn00bSDK, Emotion Engine R5900, VU1, Graphics Synthesizer, pipelines C# no Host (.NET 8/9), harness do Blender 4.2 LTS e banimento de ponto flutuante em gameplay.
---

# Skill: PS1/PS2 Dual-Target Engine Development

> **Situação real (DT-35):** só o PS1 está no escopo; as seções de PS2 (EE, VU1, GS, eDRAM) são históricas e o código de PS2
> foi arquivado. O SDK único fica em `sdk/`. O harness do Blender foi testado no Blender 5.0.1. Regras do projeto: `CLAUDE.md`.

Esta skill governa o desenvolvimento de qualquer código em C, C#, Assembly MIPS ou Python destinado à **PS1/PS2 Dual-Target 3D Game Engine**. Todo agente de IA DEVE obedecer rigorosamente às seguintes diretrizes técnicas:

---

## 1. DIRETRIZES MANDATÓRIAS DO PLAYSTATION 1 (MIPS R3000A / GTE / GPU)

1. **PROIBIÇÃO DE PONTO FLUTUANTE EM GAMEPLAY:**
   - **NUNCA** declare variáveis `float` ou `double` e **JAMAIS** inclua `<math.h>` no runtime do PS1.
   - Toda física, colisão e variáveis de mundo operam estritamente em `fix16_t` ($Q16.16$) utilizando as macros de `math_fix.h` (`Fix16_Mul`, `Fix16_Div`, `TO_FIX16`).
   - Matrizes de rotação usam o padrão $Q12$ (escala 4096 = 1.0) compatível com o GTE.

2. **CONFORMIDADE LEGAL COM O PSn00bSDK:**
   - **JAMAIS** inclua cabeçalhos proprietários do Psy-Q (`<libgte.h>`, `<libgpu.h>`, `<sys/types.h>`).
   - Use exclusivamente os headers abertos do **PSn00bSDK**: `<psxgpu.h>`, `<psxgte.h>`, `<psxetc.h>`, `<inline_c.h>`, `<psxspu.h>`, `<psxcd.h>`.

3. **PRIMITIVAS GRÁFICAS E ORDERING TABLE:**
   - O PS1 não possui Z-Buffer. Toda renderização encadeia na **Ordering Table (OT)** de 4096 slots (`ot_buffer`).
   - O buffer de primitivas deve ter no mínimo **128 KB por buffer** (total 256 KB em double buffering). Nunca aloque buffers de 32 KB.
   - Primitivas texturizadas utilizam `POLY_FT4` (quads) ou `POLY_GT3` (triângulos). Sempre calcule os registradores `tpage` e `clut` e mapeie coordenadas UV no intervalo $[0..255]$.
   - Cenários estáticos percorrem árvores BSP em ordem *Back-to-Front*. Entidades dinâmicas usam *Depth Bias* para não cortar o chão.

4. **GOVERNANÇA DE MEMÓRIA (2 MB DE RAM):**
   - Proibido `malloc`/`free` no loop principal. Toda alocação é estática ou linear em arenas resetáveis por fase.
   - Utilize a **Scratchpad SRAM de 1 KB** (`0x1F800000`) para a pilha do frame crítico para evitar *bus stalls* durante transferências do DMA Canal 2.

---

## 2. DIRETRIZES MANDATÓRIAS DO PLAYSTATION 2 (EMOTION ENGINE / VU1 / GS)

1. **DETERMINISMO NUMÉRICO COMPARTILHADO:**
   - A simulação física e o estado das entidades rodam em **Ponto Fixo Q16.16** identicamente ao PS1, garantindo física idêntica nos dois consoles.
   - A CPU R5900 executa operações inteiras de 64 bits em ciclo único (`mult`, `madd`, `dsra`). Ponto flutuante é restrito apenas ao frontend de renderização da VU1.

2. **GESTÃO DA MEMÓRIA eDRAM DE 4 MB DO GS:**
   - **PROIBIDO** renderizar em 32-bit RGBA com Z de 32 bits em $640 \times 448$ (consome 3.45 MB e estoura a eDRAM).
   - O padrão nativo mandatória é **16-bit RGB555 (`PSMCT16`) com Dither de hardware (`DTHE = 1`) + Z-Buffer de 24-bit (`PSMZ24`)**, ocupando $\approx 1.96 \text{ MB}$ e retendo **$2.2 \text{ MB}$ livres para texturas**.

3. **MICROCÓDIGO DA VU1 E DOUBLE BUFFERING:**
   - A micromemória da VU1 opera com **Ping-Pong Double Buffering** via registradores VIF1 `BASE = 64` e `OFFSET = 480` e instrução `XTOP`.
   - Intercale instruções úteis durante a latência de 7 ciclos de `DIV Q` antes de chamar `WAITQ`.
   - Nunca dispare transferências DMA no Canal 1 da EE apontando para a Scratchpad (`0x70000000`). Pacotes DMA normais devem residir na RDRAM.

4. **SUBSISTEMA DE SOM SPU2:**
   - Nunca escreva diretamente em registradores da SPU2 a partir da EE. Delegue o áudio ao IOP via chamadas SIF RPC usando `freesd.irx`, respeitando a janela compulsória de $1/60 \text{ s}$ entre comandos.

---

## 3. DIRETRIZES DE TOOLING NO HOST (.NET 8/9 C#)

1. **ESTRUTURAS BINÁRIAS ESTANCADAS:**
   - Structs que espelham formatos de console devem usar `[StructLayout(LayoutKind.Sequential, Pack = 1)]`.
   - Utilize `Span<byte>` e `ReadOnlySpan<byte>` para parsing binário de alta performance sem alocação desnecessária de heap.

2. **CONTRATOS DE AUTOMAÇÃO DA CLI (`--json`):**
   - Toda operação de linha de comando (`ps1 build`, `ps1 asset convert`, `ps1 blend run`, etc.) deve suportar a flag `--json`.
   - Em caso de erro, forneça diagnósticos com `code`, `file`, `line`, `column`, `message` e o campo **`fix_suggestion`** para autocorreção por agentes de IA.

3. **VIRTUAL FILE SYSTEM (`ASSETS.PAK`):**
   - Todos os arquivos do jogo devem ser empacotados em um único arquivo contíguo alinhado a setores LBA de 2048 bytes (CD-ROM Mode 2 Form 1).
   - Identificadores de assets são calculados via hash FNV-1a de 32 bits de seus caminhos relativos normalizados.

---

## 4. DIRETRIZES DE GERAÇÃO 3D (BLENDER 4.2 LTS HEADLESS)

1. **CONTRATO DE GERAÇÃO:**
   - A IA gera exclusivamente código compatível com o contrato `AssetSceneBuilder` em `blender_harness.py`.
   - Nunca invoque operadores interativos de interface (`bpy.ops.view3d.*`, `context.area`).

2. **SEGREGAÇÃO DE MALHAS:**
   - `builder.visual_bm`: Malha visual renderizada com coordenadas UV e cores de vértice para sombreamento Gouraud.
   - `builder.collision_bm`: Casco de colisão simplificado (máximo 120 triângulos).
   - `builder.portals`: Quads transparentes de passagem entre células para cálculo de PVS offline.
   - `builder.create_rigid_node(bone_name)`: Peças rígidas isoladas indexadas aos ossos para animação.

3. **ORÇAMENTO DE TRIÂNGULOS:**
   - Itens e adereços: Máximo **120 triângulos**.
   - Personagens e chefes: Máximo **600 a 800 triângulos**.
   - Cenário estático visível: Máximo **1.200 a 1.800 triângulos** por sala.
   - Arestas de cenário: Máximo de 384 unidades de mundo (subdivisão adaptativa obrigatória).
