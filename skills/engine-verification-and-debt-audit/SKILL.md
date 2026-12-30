---
name: engine-verification-and-debt-audit
description: Auditoria contínua de código, detecção de bugs de baixo nível/silício, análise estática para MIPS/C/C#, validação de memória/stack, e controle rigoroso de débito técnico para a PS1/PS2 Dual-Target Engine.
---

# SKILL: AUDITORIA DE CÓDIGO, DETECÇÃO DE BUGS E CONTROLE DE DÉBITO TÉCNICO

> **Situação real (DT-35):** a esteira que existe e é executada é `python tools/verify/verify.py` (gates em `GATES.md`:
> dotnet, pytools, runtime, game, iso, assets, antifake, emulator, docs). As camadas abaixo com Cppcheck, análise de pilha
> e métricas de complexidade (CCN/LOC) são **metas não implementadas**; não diga que foram executadas. PS2 está fora do escopo.

Esta skill estabelece o **Protocolo Mandatório de Verificação e Qualidade** para o desenvolvimento da PS1/PS2 Dual-Target Game Engine. Toda implementação de código (C, Assembly MIPS, C# .NET e scripts Python/Blender) deve passar por esta esteira de auditoria antes de ser considerada concluída.

---

## 1. Princípios Constitucionais de Qualidade

1. **Tolerância Zero a Falhas Silenciosas de Silício:** Erros de alinhamento, estouro de stack e deadlocks de DMA não toleram suposições. Se o hardware proíbe, o analisador estático deve barrar na hora da compilação.
2. **Determinismo Numérico Absoluto:** Gameplay e colisões rodam em ponto fixo Q16.16 universal. Qualquer uso acidental de tipos de ponto flutuante (`float`, `double`) na lógica de física do PS1 é considerado uma violação grave e deve abortar a validação.
3. **Alocação Dinâmica Proibida em Tempo de Execução:** É terminantemente proibido o uso de `malloc()`, `free()`, `new` ou coleções dinâmicas redimensionáveis no loop de atualização/renderização dos runtimes de PS1 e PS2. Toda memória deve vir de pools estáticos ou lineares pré-alocados.
4. **Governança de Débito Técnico:** Todo débito técnico introduzido deliberadamente para fins de prototipagem deve ser formalmente registrado no [`PROGRESS.md`](../../PROGRESS.md) com prazo de resolução e impacto arquitetural medido.

---

## 2. As 5 Camadas de Auditoria Automatizada

```
┌────────────────────────────────────────────────────────────────────────┐
│               ESTEIRA DE AUDITORIA CONTÍNUA (5 CAMADAS)                │
└────────────────────────────────────────────────────────────────────────┘
  │
  ├── [CAMADA 1: RUNTIME C & MIPS] ────► GCC Hardened + Cppcheck + Stack/Map Audit
  ├── [CAMADA 2: HOST C# .NET]    ────► Roslyn + NetArchTest + Format + Unit Tests
  ├── [CAMADA 3: ASSETS & BLENDER]────► Headless Mesh, UV, Polycount & Palette Audit
  ├── [CAMADA 4: EMULAÇÃO & CI]   ────► Headless DuckStation (-batch) & PCSX2 (--nogui)
  └── [CAMADA 5: DÉBITO TÉCNICO]  ────► Métricas CCN, LOC, BSS Creep & TDR Index
```

---

### Camada 1: Runtime C & Assembly MIPS (PS1 e PS2)

#### 1.1 Flags Mandatórias do Compilador GCC (MIPS Freestanding)
Todo Makefile ou script de compilação C deve obrigatoriamente aplicar o conjunto de flags de endurecimento (*hardening*):

```make
# Flags de Segurança e Conformidade Estrita para MIPS R3000A / R5900
CFLAGS_COMMON = \
    -std=c99 \
    -Wall \
    -Wextra \
    -Wpedantic \
    -Werror \
    -Wcast-align \
    -Wpadded \
    -Wshadow \
    -Wconversion \
    -Wundef \
    -fno-common \
    -ffunction-sections \
    -fdata-sections \
    -fno-builtin \
    -fstack-usage \
    -Wstack-usage=256
```

* **`-Werror`:** Trata qualquer aviso como erro fatal.
* **`-Wcast-align`:** Alerta casts de ponteiros que violam o alinhamento de 32 bits (causa de *Address Error Exception* no hardware MIPS).
* **`-Wpadded`:** Denuncia preenchimentos automáticos em structs, permitindo reordenar campos para economizar memória crítica.
* **`-Wconversion`:** Evita truncamentos silenciosos de tipos (ex: converter `int32_t` para `int16_t` acidentalmente).
* **`-fstack-usage` & `-Wstack-usage=256`:** Gera relatórios `.su` para cada função e emite erro se um frame de pilha exceder 256 bytes (o stack total do PS1 é restrito e a Scratchpad tem apenas 1024 bytes).

#### 1.2 Análise Estática com Cppcheck
Configuração estrita para código embarcado em C99:

```bash
cppcheck \
    --enable=all \
    --inconclusive \
    --std=c99 \
    --platform=mips32 \
    --suppress=missingIncludeSystem \
    --suppress=unusedFunction \
    --error-exitcode=1 \
    -I runtime/ps1/include \
    -I runtime/common/include \
    runtime/
```

* **Alvos de Detecção:** Desreferência de ponteiro nulo, vazamentos de memória estática, variáveis não inicializadas, *out-of-bounds* em buffers de primitivas (`PRIM_BUFFER`), e operações com comportamento indefinido (*undefined behavior*).

#### 1.3 Auditoria de Memória do Linker (.map)
A compilação do ELF final deve gerar um mapa de memória via `-Wl,-Map,build/game.map`. O script de validação deve extrair e fiscalizar os seguintes limites:

| Plataforma | Seção | Limite Máximo | Alerta de Risco | Ação em caso de estouro |
| :--- | :--- | :--- | :--- | :--- |
| **PS1** | `.text` + `.rodata` | 1.0 MB | > 850 KB | Otimizar inlining e desduplicar strings |
| **PS1** | `.data` + `.bss` | 512 KB | > 400 KB | Reduzir tabelas pré-computadas |
| **PS1** | Stack + Scratchpad | 1024 bytes (D-Cache) | > 768 bytes | Reduzir variáveis locais e structs na stack |
| **PS1** | RAM Total Usada | **2048 KB (2.0 MB)** | > 1800 KB | **FALHA IMEDIATA DE BUILD** |
| **PS2** | `.text` + `.rodata` | 8.0 MB | > 6.0 MB | Habilitar strip e gc-sections |
| **PS2** | RAM Total Usada | **32768 KB (32 MB)** | > 28000 KB | **FALHA IMEDIATA DE BUILD** |
| **PS2** | eDRAM do GS | **4096 KB (4.0 MB)** | > 4000 KB | Reduzir resolução de texturas ativas |

---

### Camada 2: Host C# .NET 8/9 (Tooling e CLI)

#### 2.1 Regras de Compilação Estrita (`Directory.Build.props`)
Todos os projetos .NET da solução `Ps1EngineStudio.sln` devem herdar a seguinte configuração:

```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <AnalysisLevel>latest-recommended</AnalysisLevel>
    <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="SonarAnalyzer.CSharp" Version="9.*" PrivateAssets="all" Condition="$(MSBuildProjectExtension) == '.csproj'" />
  </ItemGroup>
</Project>
```

#### 2.2 Verificação de Estilo e Formatação
Antes de qualquer submissão de código C#:

```powershell
# Verificar se o código está formatado conforme o padrão de estilo
dotnet format --verify-no-changes --severity warn
```

#### 2.3 Regras de Arquitetura Limpa (Anti-Débito)
Testes unitários usando `NetArchTest.Rules` devem garantir que:
* `Ps1Engine.Core` nunca faça referência direta a `Ps1Engine.Studio` ou interfaces de UI.
* Nenhuma classe de domínio de baixo nível dependa de tipos pesados ou de reflexão dinâmica não suportada em AOT.
* Os conversores (`TimTextureCompiler`, `VagAdpcmEncoder`, `VfsPakBuilder`) possuam testes com cobertura mínima de 85% com arquivos de teste reais (fixtures sintéticas).

---

### Camada 3: Ativos e Validação Headless do Blender

O pipeline headless deve invocar um script de validação (`tools/validators/audit_assets.py`) antes de permitir a exportação de qualquer ativo para os formatos binários `.MDL`:

#### 3.1 Checklist de Geometria da Malha
* **Topologia:**
  * [ ] Zero N-gons permitidos (apenas triângulos e quadriláteros planos).
  * [ ] Zero *non-manifold edges* ou vértices isolados (*loose vertices*).
  * [ ] Zero faces com área zero (*degenerate triangles*).
* **Orçamento de Polígonos:**
  * [ ] Personagens dinâmicos: $\le 350$ triângulos por malha.
  * [ ] Projéteis e props pequenos: $\le 80$ triângulos.
  * [ ] Chunks de cenário (por portal/célula PVS): $\le 1200$ triângulos.
* **Mapeamento UV e Texturas:**
  * [ ] Coordenadas UV estritamente no intervalo $[0.0, 1.0]$ (proibido tiling descontrolado fora de página VRAM).
  * [ ] Dimensões de textura potências de 2 ($16 \times 16, 32 \times 32, 64 \times 64, 128 \times 128, 256 \times 256$).
  * [ ] Texturas para PS1 quantizadas estritamente em paletas de 16 cores (4-bit) ou 256 cores (8-bit) BGR555 com CLUT válida.

---

### Camada 4: Emulação e Validação em Lote (Headless Runners)

#### 4.1 Validador de ISO para PS1 (DuckStation CLI)
Execução não supervisionada para validar inicialização da ISO, ausência de crash no boot e saída do console TTY:

```powershell
# Execução em lote via DuckStation
duckstation-cli -batch -fastboot "build/iso/game_ps1.cue"
```
* **Critério de Sucesso:** O processo roda por 300 quadros sem lançar exceções de hardware (Bus Error, Break, Reserved Instruction) e gera o log TTY com `[ENGINE_INIT_OK]`.

#### 4.2 Validador de ISO para PS2 (PCSX2 CLI)
Execução em modo de regressão e captura de erros do EE/VU1:

```powershell
# Execução em lote via PCSX2
pcsx2.exe --cfgpath="tools/ci/pcsx2_cfg" --nogui --batch "build/iso/game_ps2.iso"
```
* **Critério de Sucesso:** Ausência de travamento de DMA VIF1 (stalls na fila de comandos) e sincronismo confirmado do canal SPU2.

---

### Camada 5: Índice e Matriz de Débito Técnico

Para evitar que atalhos e "gambiarras" se acumulem, todo código é submetido aos seguintes limites de débitos técnicos:

#### 5.1 Complexidade Ciclomática (CCN)
* **CCN 1 a 7:** Código limpo e modular (Aprovado).
* **CCN 8 a 10:** Código aceitável para rotinas centrais de rasterização ou despacho (Aprovado com ressalva).
* **CCN 11 a 15:** Alerta amarelo. Exige revisão e decomposição de funções auxiliares.
* **CCN > 15:** **FALHA IMEDIATA.** O código não pode ser comitado nem integrado.

#### 5.2 Limites de Linhas por Função (LOC)
* **C Runtime (PS1/PS2):** Nenhuma função deve exceder **80 linhas de código executável** (excluindo comentários). Loops internos críticos devem ser mantidos pequenos para caber na memória I-Cache de 4 KB do R3000A.
* **C# .NET Host:** Nenhum método deve exceder **50 linhas**. Métodos de parsing ou compilação devem ser decompostos em funções puras.

#### 5.3 Contenção de Estado Global
* No runtime C, é permitido no máximo **1 struct de estado global (`g_engine`)** contendo ponteiros e flags do sistema.
* Quaisquer outras variáveis globais soltas (`static int temp_var;`) fora de funções são categorizadas como débito técnico e devem ser eliminadas.

---

## 3. Scripts de Verificação Integrada

O projeto conta com uma suíte de scripts em `tools/validators/` que pode ser executada localmente ou em CI:

### 3.1 Script Mestre: `tools/validators/audit_all.py`
Executa todas as camadas em sequência e gera um relatório consolidado com código de saída 0 (Sucesso) ou 1 (Falha).

```bash
python tools/validators/audit_all.py --target=ps1 --level=strict
```

### 3.2 Relatório de Débito Técnico Gerado
Ao término, o validador gera a matriz de auditoria:

```json
{
  "timestamp": "2026-10-01T22:15:00Z",
  "status": "PASSED",
  "metrics": {
    "c_warnings_count": 0,
    "max_stack_usage_bytes": 192,
    "max_cyclomatic_complexity": 8,
    "ps1_ram_allocated_kb": 1248,
    "ps1_ram_budget_percent": 60.9,
    "unaligned_access_violations": 0,
    "dynamic_allocations_detected": 0
  },
  "technical_debt": {
    "open_issues_count": 0,
    "debt_ratio_percent": 0.0
  }
}
```

---

## 4. Checklist Obrigatório Pós-Implementação para Agentes de IA

Ao término de qualquer tarefa de código, o agente de IA DEVE executar a seguinte sequência mental e prática:

1. **Compilação sem Avisos:** O código compila com `-Werror` (ou `TreatWarningsAsErrors=true`) sem nenhum aviso residual?
2. **Auditoria de Alinhamento:** Todas as structs binárias transmitidas por DMA ou lidas do disco possuem alinhamento e packing explícito (`__attribute__((packed, aligned(4)))` no C ou `[StructLayout(LayoutKind.Sequential, Pack = 1)]` no C#)?
3. **Auditoria de Stack:** Nenhuma variável array local pesada (ex: `char temp_buffer[1024];`) foi alocada na stack diminuta do PS1?
4. **Ponto Fixo Garantido:** Nenhuma operação de ponto flutuante foi introduzida na lógica de física ou movimentação?
5. **Atualização do `PROGRESS.md`:** O que foi feito está devidamente registrado na tabela de progresso? Se algum bug foi descoberto, foi catalogado na tabela de anomalias com causa raiz e severidade?
6. **Emissão do Relatório de Escopo:** O bloco `### 📋 Relatório de Alterações` foi anexado ao final da resposta conforme mandatório?
