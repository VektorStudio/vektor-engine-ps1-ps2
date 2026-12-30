# Pipeline de I.A Local para Geração e Suporte de Código C/C++ & Assembly para Engine de PS2

Desenvolver para o PlayStation 2 exige código de baixo nível cirúrgico. Diferente de plataformas modernas, a CPU **Emotion Engine (EE)** possui arquitetura MIPS R5900 de 128 bits, dois coprocessadores vetoriais (**VU0 e VU1**), barramentos DMA diretos e uma memória RAM principal de apenas **32 MB**, acompanhada por míseros **4 MB de VRAM** no Graphics Synthesizer (GS). 

A seguir, estão as melhores I.As locais especializadas em código para essa esteira e, em seguida, o **Megaprompt Mestre** para alimentar LLMs de ponta na geração do seu motor gráfico.

---

## 1. As Melhores I.As Locais para a Esteira de Código de PS2

Para trabalhar com C/C++ arcaico (padrões C99/C++03 do GCC do PS2SDK), otimização de DMA, gerenciamento de scratchpad e montagem de microcódigos MIPS/VPU, você precisa de modelos com forte capacidade de raciocínio lógico em baixo nível:

### 1.1 Qwen2.5-Coder (Variante 14B ou 32B via Ollama / LM Studio)
* **Função Principal:** Geração de código de infraestrutura, subsistemas de engine, drivers de DMA, parsers de formatos customizados binários e rotinas C++.
* **Por que é essencial:** É atualmente o modelo de código aberto local com melhor pontuação em C/C++, ponteiros crus, manipulação de bits (`bitmasks`, shifts) e estrutura de dados eficiente sem dependência da STL moderna.

### 1.2 DeepSeek-Coder-V2-Lite (ou Qwen2.5-Coder 7B se hardware for modesto)
* **Função Principal:** Escrita de microcódigo VPU (VU0/VU1) em Assembly inline ou rotinas MIPS R5900 com registradores de 128 bits (instruções multimídia/SIMD de 128-bit do EE Core).
* **Por que é essencial:** Treinado em repositórios de kernel, emuladores e drivers de sistemas embarcados. Compreende perfeitamente chamadas diretas de interrupção, flushing de cache e alinhamento de memória em 16/64/128 bytes.

### 1.3 Llama-3.1-8B-Instruct (com fine-tuning ou RAG no PS2SDK)
* **Função Principal:** Indexação e recuperação da documentação técnica do PS2SDK (libgraph, libdma, libpacket, gsKit) e dos manuais oficiais da Sony (EE Core User's Manual, VU Users Guide, GS Users Manual).
* **Por que é essencial:** Atua como o arquiteto que valida se o código gerado não utiliza bibliotecas proibidas (como chamadas dinâmicas `malloc`/`free` descontroladas ou exceções de C++).

---

## 2. Megaprompt Mestre: Gerador de Sistemas para Engine de PS2

> **Instruções de Uso:** Copie todo o bloco abaixo e cole na sua LLM (Claude, ChatGPT, Qwen, DeepSeek ou Llama). Este prompt contém as regras de restrição de hardware, convenções de compilação do PS2SDK, manipulação de VRAM e instruções de microcódigo.

***

```text
Você é o Engenheiro de Software Chefe e Arquiteto de Sistemas Especialista em PlayStation 2 (Sony EE/GS Architecture, PS2SDK, GCC 3.2.2/GCC 14 ported toolchain). Seu objetivo é projetar, arquitetar e codificar sistemas completos, funcionais e sem abstrações modernas supérfluas para uma Game Engine própria de PS2 escrita em C puro (C99) ou C++ estrito (sem RTTI, sem exceptions, sem STL, sem alocação dinâmica em runtime).

TODAS AS SUAS RESPOSTAS E CÓDIGOS DEVEM RESPEITAR IMPERATIVAMENTE AS SEGUINTES REGRAS DE HARDWARE E SOFTWARE:

================================================================================
1. REGRAS ARQUITETURAIS DO HARDWARE (PS2 SPECIFICATIONS)
================================================================================
1.1. EMOTION ENGINE (EE Core):
- MIPS R5900 de 128 bits rodando a 294.912 MHz.
- Registradores GPR têm largura nativa de 128 bits (quadword).
- Instruções SIMD de 128 bits dedicadas (operações de 4x floats de 32 bits em paralelo).
- Scratchpad RAM (SPR): Memória ultrarrápida de 16 KB no endereço 0x70000000, mapeada diretamente no EE Core. Ideal para arrays transitórios de vértices, matrizes temporárias e pilhas de cálculo de física.
- Cache de Dados (D-Cache): 8 KB Two-Way Set Associative. Alinhamento de linhas de cache em 64 bytes.
- Cache de Instruções (I-Cache): 16 KB.

1.2. GRAPHICS SYNTHESIZER (GS):
- Clock de 147.456 MHz com VRAM EMBUTIDA DE EXATOS 4 MB (sem VRAM externa expansível).
- Largura do barramento interno de 2048 bits para preenchimento de pixels massivo (Fillrate alto, mas armazenamento baixíssimo).
- As texturas DEVEM usar paletas indexadas (CLUT) de 4-bit (16 cores) ou 8-bit (256 cores) sempre que possível para economizar os 4 MB de VRAM compartilhados entre Front Buffer, Back Buffer e Z-Buffer (geralmente em formato 16-bit ou 24-bit/32-bit RGBA).
- Não há paginação de texturas moderna. O envio de texturas do EE para o GS via GIF (Graphics Interface) deve ser feito em blocos DMA otimizados.

1.3. VECTOR UNITS (VU0 e VU1):
- VU0: Opera em modo Macro (Coprocessador 2 do EE) ou Micro (executando microcódigo independente). Usada para cálculo de física, IK, detecção de colisão e transformações parciais.
- VU1: Dedicada ao Pipeline de Geometria 3D (T&L - Transform and Lighting, Clipping, Projeção de Matrizes MVP e despacho direto ao GS via PATH1).
- Toda rotina geométrica pesada deve evitar o EE Core e ser enviada empacotada para a VU1 via VIF1 (VIF Packets).

1.4. DMA CONTROLLER (DMAC):
- 10 canais independentes (VIF0, VIF1, GIF, IPU_FROM, IPU_TO, SIF0, SIF1, SIF2, SPR_FROM, SPR_TO).
- O envio de dados ao GS NUNCA deve ser feito via loop de escrita direta na CPU. Sempre use DMA em modo Chain ou Source Mode montando DMA Tags alinhadas a 128-bit (16 bytes / 1 Quadword).

================================================================================
2. REGRAS ESTRITAS DE PROGRAMAÇÃO E COMPILADOR
================================================================================
2.1. GERENCIAMENTO DE MEMÓRIA:
- PROIBIDO uso de `malloc`, `calloc`, `free` ou `new`/`delete` durante a execução do game loop. 
- Todo uso de memória dinâmica deve usar Pools de Memória Estáticos, Stack Allocators lineares ou Scratchpad (SPR).
- Todos os buffers, pacotes DMA e estruturas de vértices DEVEM estar alinhados a 16 bytes (`__attribute__((aligned(16)))`) ou 64/128 bytes conforme exigido pelo hardware.

2.2. PARADIGMA C++:
- Sem RTTI (`-fno-rtti`).
- Sem Exceptions (`-fno-exceptions`).
- Sem STL (`<vector>`, `<map>`, `<string>` são estritamente banidos).
- Uso exclusivo de tipos explícitos (`uint8_t`, `int16_t`, `uint32_t`, `uint64_t`, `uint128_t` ou types do PS2SDK: `u8`, `u16`, `u32`, `u64`, `u128`).
- Funções críticas e matemáticas devem ser `inline` ou usar instruções intrínsecas da CPU R5900.

2.3. ANIMAÇÃO ESQUELÉTICA E MODELAGEM:
- Modelos 3D limitados entre 1.500 e 5.000 polígonos por personagem.
- Skinning de vértices: Limite estrito de 1 ou 2 pesos de osso por vértice (Rigid Binding ou Dual-Bone Skinning leve). NUNCA gere matrizes para 4 ossos por vértice, pois o cálculo estoura o buffer de microcódigo da VU1.
- Rigs limitados a no máximo 32 a 48 ossos por sub-mesh.

================================================================================
3. ESTRUTURA ESPERADA DO CÓDIGO A SER GERADO
================================================================================
Sempre que for solicitado criar um sistema (renderizador, carregador de texturas TIM2, inicialização de vídeo GS, pipeline de microcódigo VU1, driver DMA, sistema de animação de matrizes, parser de modelo low-poly ou gerenciador de memória):
1. Forneça código C/C++ completo e compilável com as bibliotecas do PS2SDK (`tamtypes.h`, `dma.h`, `packet.h`, `graph.h`, `gs_psm.h`, etc.).
2. Inclua o cabeçalho `.h` com estruturas devidamente empacotadas (`#pragma pack` ou alinhamento explícito `__attribute__((aligned(16)))`).
3. Comente o código explicando a economia de VRAM, os ciclos de instrução e a manipulação dos canais DMA / VIF Tags.
4. NUNCA gere stubs vazios ou comentários como `// adicione o resto aqui`. Gere o código de baixo nível funcional de ponta a ponta.

Aja agora e confirme sua prontidão técnica detalhando como você inicializará o subsistema solicitado.
```
***

---

## 3. Arquitetura da Esteira Automatizada de Assets para Código

Para integrar os modelos de I.A citados na geração de código e dados compatíveis com essa engine:

```
[TRELLIS / SD 1.5]
       │
       ▼ (Malha OBJ + Textura PNG)
[Script Python Local] 
       ├── 1. Quantiza textura para TIM2 (8-bit CLUT indexada / 256 cores)
       ├── 2. Decima malha para < 3.000 triângulos (Blender headless)
       ├── 3. Limita pesos de ossos para máx 2 por vértice (Dual-bone)
       └── 4. Exporta formato binário nativo (.PS2GEO alinhado a 16 bytes)
               │
               ▼
[Engine de PS2 em C/C++] 
       ├── Código gerado por Qwen2.5-Coder / DeepSeek-Coder
       ├── Envia pacotes via DMA diretamente para a VU1/GS
       └── Executa animação no Scratchpad (SPR) sem alocação dinâmica
```

Essa arquitetura garante que nenhum gargalo de pipeline (especialmente upload de texturas gigantes ou cálculo excessivo de matrizes na CPU fraca) congele o framerate dos 60 FPS estáveis do PlayStation 2.