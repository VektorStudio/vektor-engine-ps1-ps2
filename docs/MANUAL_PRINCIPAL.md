# Manual principal da engine (PS1 e PS2)

Este é o manual mestre da **Vektor Engine**: apresenta a arquitetura das edições **Alpha** e **Lite (PS1 e PS2)**, o comparativo técnico completo entre o **PlayStation 1** e o **PlayStation 2**, a esteira unificada de produção de jogos do zero ao disco final, os módulos opcionais de IA multi-hardware (CPU, Vulkan, CUDA e ROCm + download customizado Hugging Face), o atualizador seguro com rollback e os comandos de verificação.

> Este documento gera `docs/ps2/manuais/Manual_Principal_PS1_e_PS2.pdf` pelo comando `ps1cli manual pdf` ou pela aba **📄 Manuais** (acompanhado dos Apêndices A e B), e funciona em conjunto com os **4 manuais ilustrados aprofundados** em HD:
> - **PlayStation 1 — Hardware:** `docs/manuais/MANUAL_HARDWARE_PS1.md` (`Manual_Hardware_PS1.pdf`)
> - **PlayStation 1 — Uso da Engine:** `docs/manuais/MANUAL_USO_PS1.md` (`Manual_Uso_PS1.pdf`)
> - **PlayStation 2 — Hardware:** `docs/manuais/MANUAL_HARDWARE_PS2.md` (`Manual_Hardware_PS2.pdf`)
> - **PlayStation 2 — Uso da Engine:** `docs/manuais/MANUAL_USO_PS2.md` (`Manual_Uso_PS2.pdf`)

---

## 1. Estrutura da Vektor Engine (Alpha vs Vektor Engine Lite)

| Camada / Pasta | Onde mora | O que faz |
|---|---|---|
| **Studio & Core** | `src/Ps1Engine.Studio/`, `src/Ps1Engine.Core/` | Interfaces gráficas (PS1, PS2, Editor 2D, Produção IA, Laboratórios, Gerenciador de Módulos IA, Atualizador Seguro) |
| **Entradas Alpha** | `src/Ps1Engine.EntradaPs1/`, `Ps1Engine.EntradaPs2/` | `PS1VektorStudio.exe` e `PS2VektorStudio.exe` integrados ao código-fonte completo da engine |
| **Entradas Lite** | `src/Ps1Engine.EntradaPs1Lite/`, `Ps1Engine.EntradaPs2Lite/` | `PS1VektorStudioLite.exe` e `PS2VektorStudioLite.exe` independentes (`VektorEngineLite/`) |
| **SDK binário PS1 Lite** | `VektorEngineLite/PS1/{lib,include,bin,templates,docs}` | `libvektor_ps1.a`, `libvektor_ps1_final.a`, cabeçalhos públicos, `elf2exe.exe`, `cdrom_master.py`, `templates/starter/` |
| **SDK binário PS2 Lite** | `VektorEngineLite/PS2/{lib,include,templates,tools,docs}` | `vu1_mc.o`, 4 libs IOP (`base`, `disco`, `rede`, `mtap`), **9 variantes EE** em `lib/variantes.json`, `lua.exe` + `validar.lua`, `templates/starter/` |
| **Pacotes Autocontidos** | `VektorEngineLite/Distribuicao/{PS1,PS2}/` | Publicações `win-x64` `PublishSingleFile` sem `.pdb`/`.xml`, sem fontes `.c/.s/.vsm` da engine e sem pesos IA embutidos |
| **Linha de comando (`CLI`)** | `src/Ps1Engine.Cli/` | `ps1cli`: criação de projetos, compilação, geração de ISO, TIM2, composição musical, NPCs, atualização e PDFs |
| **Empacotamento & Auditoria** | `tools/lite/empacotar_lite.ps1`, `auditar_lite.py` | Publica distribuições Lite, gera `lite-manifesto.json` + `workers-manifesto.json` e audita SHA-256 e conformidade |
| **Gates & Testes** | `tools/verify/verify.py`, `tests/{Ps1,Ps2}Engine.Tests` | Provas automatizadas em emulador (`DuckStation`, `Play!`, `PCSX2`), rotas de FPS, auditoria de silício e testes Avalonia |

![Janela do Studio PS1 em modo Viewport 3D e Inspetor de Modelos com Prévia PS1](manuais/imagens/ps1_viewport_principal.png)

---

## 2. Comparativo Direto: Hardware do PlayStation 1 vs PlayStation 2

Compreender a diferença física entre os dois consoles evita portar práticas erradas de um para o outro:

| Recurso | PlayStation 1 (PSX) | PlayStation 2 (PS2) |
|---|---|---|
| **CPU Principal** | MIPS R3000A **33,8688 MHz** (32-bit, **sem FPU**) | Emotion Engine MIPS R5900 **294,912 MHz** (64/128-bit + FPU) |
| **Unidade Geométrica** | **GTE (`Cop2`)**: inteiros **Q12 (`4096 = 1.0`)**, sem float | **VU1** (microprograma `vu1_mc.o`, **16 KB** código + **16 KB** dados, buffer duplo) |
| **RAM Principal** | **2 MB** (`2048 KB`, arena de sala `256 KB`, zero `malloc` no loop) | **32 MB** (heap + arena + 2 pacotes do quadro configuráveis em `pacoteKb`) |
| **Scratchpad** | **1 KB** em `0x1F800000` (usado na subdivisão afim) | **16 KB** em `0x70000000` (reservado durante vídeo IPU pelo `libmpeg`) |
| **Memória de Vídeo** | **1 MB VRAM** (`1024x512` 16-bit), **sem Z-Buffer** | **4 MB eDRAM** no GS (**147,46 MHz**), **com Z-Buffer** e filtro bilinear |
| **Resolução & Cores** | `320x240` (double-buffer), `4/8/15-bit` (`TIM` + `CLUT`) | `640x448` (`480i` / `480p` componente / `16:9`), Tela `16` ou `32 bits`, `PSMT4`/`PSMT8` |
| **Ordenação 3D & Textura** | **Ordering Table (`4096` slots)** + **textura afim** (subdividida) | **Z-Buffer hardware** + **perspectiva corrigida** + Anel dinâmico da VRAM |
| **Som & Voz** | **SPU 512 KB**, **24 vozes VAG**, música por **CD-DA / CD-XA** | **SPU2 2 MB** (**1,5 MB** úteis), **48 vozes** `48 kHz`, música `.mid`/`.ogg` |
| **Vídeo** | **MDEC (`.STR`)** por hardware a partir do CD 2x (`300 KB/s`) | **IPU (`.m2v` MPEG-2)** por hardware (reserva `1.146.880 B` de VRAM enquanto toca) |
| **Meta de FPS & Queda** | **30 FPS** fixos (`526` linhas NTSC; tolera >= `26` fps) ou `60` | **60 FPS** (`>= 58` fps, pior quadro `<= 20` ms) ou modo opcional `queda30` |
| **Lógica do Jogo** | Nós visuais, Scripts de eventos e **C Q12** | **Lua 5.4** (`jogo.lua` com API `ps2.*`), Nós visuais e hooks C |
| **Disco & Saves** | CD-ROM `.bin/.cue` (`Mode 2 Form 1`) + Memory Card **15 blocos (8 KB)** | DVD/CD `.iso` (`PACOTE.BIN`, ID `HABC_123.45` OPL) + Memory Card **8 MB** c/ ícone 3D |

![Janela do Studio PS2 na aba Projeto -> Ferramentas com diagnóstico de build e perfil de hardware IA](manuais/imagens/ps2_projeto_ferramentas.png)

---

## 3. A Esteira Unificada de Criação de Jogos

Tanto no **PS1 Studio** quanto no **PS2 Studio**, as abas da barra lateral esquerda seguem o mesmo fluxo natural de produção de um jogo:

1. **⚙ Projeto:** Criação a partir de templates limpos ou demonstrativos, auditoria de BIOS (PS1) ou checklist de prontidão (PS2), escolha de resolução/tela/variante (`16/32 bits`, `VU1/EE`), ID do disco, regras do jogo e detecção de hardware/IA.
2. **🧱 Modelos (3D & 2D):**
   - **PS1:** Rigs rígidos de **11 peças** no *Editor de personagem*, pixel art `16/256` cores com verificação de emenda, Ateliê `.TMD/.TOD/.TIM`, sprites 2D e produção assistida por IA.
   - **PS2:** Importação `.glb`/`.obj`/RenderWare `.dff`, otimizador com LOD e triangle strips, animação por ossos, captura 3D física via app Android **PS2Scan3D**, webcam `360°`, fotogrametria **COLMAP/OpenMVS**, **FreeMoCap** e pose ao vivo no console.
3. **🗺 Mundo:** Montagem de salas, portas (inclusive portas trancadas e transições sem loading), câmeras fixas ou em trilho, iluminação pré-assada/AO, neblina, terreno procedural/relevo IA, texturas sem costura por semente, grafo de salas e sprites no mundo (`TIM`/`TIM2`).
4. **🔊 Som:** Composição MIDI integrada sem custo de streaming, gravação por microfone, sintetizador nativo de efeitos `.vag`, geração opcional com **ACE-Step 1.5** (música) e **Stable Audio Open** (efeitos), além de laços de ambiente e cópia abafada atrás de paredes no PS2.
5. **🎬 Diretor:** Tela título, menu (*Começar / Continuar / Opções*), abertura com vídeo e vinheta, créditos, ícone de save no Memory Card, cutscenes/Filme 3D e capa para impressão ou OPL (`ART/<ID>_COV.png`).
6. **🧠 Lógica (C/Lua/Nós):** Programação visual por **Nós** (nos dois consoles!), eventos/comportamento IA, remapeamento de controles (**Multitap 4 controles** no PS2) e edição direta em **C Q12** (PS1) ou **Lua 5.4 `ps2.*`** (PS2, conferido offline com `lua.exe`).
7. **▶ Testar e lançar:** Compilação em 1 clique (**F5** no PS1 / **▶ Jogar** no PS2), acompanhamento ao vivo de orçamento (**CPU / GPU / SPU / RAM / VRAM / FPS**), testes determinísticos por gravação de fita (`REPLAYTEST`), envio direto ao **PS2 real pela rede (`ps2link` + troca ao vivo `L3+R3`)** e geração da imagem final de entrega (`.bin/.cue` no PS1 e `.iso` no PS2).

> **Jogos 2D nos dois consoles:** O núcleo em inteiros `engines/nucleo2d` roda idêntico nos dois consoles pelo Editor 2D (até `32` sprites, `16` atlas no PS1 e `24` no PS2, `160` objetos e `4` camadas), explicado passo a passo no **Apêndice A** deste documento.

![Painel Hardware e VRAM do Studio PS2 exibindo limites de 4 MB do GS e gasto do projeto](manuais/imagens/ps2_hardware_vram.png)

---

## 4. Módulos Opcionais de IA Multi-Hardware (CPU / Vulkan / CUDA / ROCm)

Na edição **Lite**, **nenhum modelo ou runtime pesado vem embutido** — o Studio abre instantaneamente mesmo sem IA e tudo pode ser baixado sob demanda para `%LOCALAPPDATA%\VektorEngineLite\tools\ia` (ou `VEKTOR_IA_DIR`):

1. **Detecção e troca rápida (`IaHardwareDetector`):** Acesse **Editar → ⚙ Configurações → 🤖 IAs & Hardware** (PS1) ou **⚙ Projeto → 🔧 Ferramentas** (PS2) e selecione:
   - **`Automático (recomendado)`:** Escolhe NVIDIA CUDA → AMD ROCm → GPU Vulkan → Só CPU conforme o computador atual.
   - **`Só CPU (Notebook leve)`:** Ideal para trabalhar em viagem sem GPU dedicada — força `-ngl 0` na execução de modelos GGUF e disponibiliza `env.python-gpu-cpu-312`.
   - **`GPU Vulkan` / `NVIDIA CUDA` (`env.python-cuda-312`) / `AMD ROCm` (`env.python-rocm-312`):** Força aceleração dedicada na placa escolhida.
2. **Os 7 módulos do Gerenciador (`IaModulosWindow`):** Ideação/Texto (`Qwen2.5 1.5B`), Imagens/Capa (`FLUX.1` / `SD 1.5`), Voz (`Kokoro 82M`), Modelagem 3D (`TripoSR`), Música (`ACE-Step 1.5`), Efeitos (`Stable Audio Open 1.0`) e Código (`Qwen2.5-Coder 14B` ou **`3B Q4`** leve de ~`1,93 GiB` para notebook).
3. **Download Customizado Hugging Face (`IaModelosUsuario`) e Transporte Offline (`IaPacoteOffline`):** Na **Seção 5** do gerenciador, pesquise qualquer repositório no Hugging Face, escolha o arquivo `.gguf`/`.safetensors`, baixe com retomada (e `HF_TOKEN` opcional) e ative para **Texto/Ideação** ou **Código**. Todos os downloads passam por checagem SHA-256, verificam espaço livre em disco, geram snapshot de rollback em `.vektor-rollback/` e podem ser exportados/importados via pendrive com **📤 Exportar / 📥 Importar IAs (`vektor-ia-pacote.json`)**.
4. **Diagnóstico, Suporte 2D Lite e Releases Versionadas:** Tanto o Studio PS1 (`Ajuda → 📖 Manuais / 🛡 Diagnóstico & Integridade Lite...`) quanto o PS2 (`⚙ Projeto → 🔧 Ferramentas`) trazem verificação instantânea de SHA-256 e toolchain, SDKs binários **2D Lite** (`libvektor_ps1_2d.a` e `libvektor_ps2_2d.a` + `templates/starter_2d/`), além de empacotamento `.zip` pronto com `SHA256SUMS.txt` e `lite-versao.json`.

![Gerenciador unificado de módulos opcionais de IA e perfis de compatibilidade](manuais/imagens/ia_modulos_gerenciador.png)

![Seção 5 do Gerenciador com busca direta e download de modelos no Hugging Face](manuais/imagens/ia_modulos_custom_hf.png)

---

## 5. Atualizador Seguro, Empacotamento e Linha de Comando

- **Atualização segura de projetos (`AtualizarEngine`):** Ao abrir um projeto antigo no PS1 ou PS2, clique primeiro em **🔍 Visualizar / Ver o que muda** e depois em **⬆ Aplicar atualização**. Somente arquivos seguros de build/SDK (`Makefile`, `ps1_custom.ld`, `linkfile`) são atualizados após validar plataforma e `codigo/API_VERSAO`. Cópias exatas ficam em `engine_anterior/<data>/rollback-manifesto.json` para desfazer com **↩ Restaurar versão anterior**, preservando intactos `assets/`, `scripts/`, `codigo/` e `*_data.c`/`*_ia.c`.

| Comando CLI (`ps1cli`) / Script | O que executa |
|---|---|
| `ps1cli new <nome>` / `ps1cli build <pasta>` / `ps1cli run <pasta>` | Cria, compila e executa projeto PS1 |
| `ps1cli ps2 novo <nome>` / `build` / `entrega [--teste]` / `run` | Cria, compila e gera ISO de teste/entrega PS2 |
| `ps1cli atualizar-engine <proj>` / `ps1cli ps2 atualizar-engine <proj>` | Planeja/aplica atualização segura de build via terminal |
| `ps1cli manual pdf [saida.pdf]` | Regenera este PDF principal (c/ Apêndices A e B) e todos os 4 manuais separados PS1/PS2 |
| `powershell -ExecutionPolicy Bypass -File tools/lite/empacotar_lite.ps1` | Gera pacotes Lite (`PS1/`, `PS2/`, `Distribuicao/PS1/`, `Distribuicao/PS2/`) com manifestos SHA-256 |
| `python tools/lite/auditar_lite.py` | Audita integridade SHA-256 e ausência de fontes proprietários, pesos IA e `.pdb`/`.xml` |
| `python tools/verify/verify.py <gate>` | Roda provas reais (`dotnet`, `emulator`, `ps2`, `auditoria`, `docs`, `rota`) |

## Apêndices

O **Apêndice A** documenta o núcleo e Editor **2D** compartilhado pelos dois consoles (`docs/ENGINE_2D.md`), e o **Apêndice B** documenta o formato binário nativo **TIM2 (`.tm2`)** de texturas do PlayStation 2 (`docs/ps2/TIM2.md`).


---

## 6. Resolução Rápida de Problemas Comuns (PS1 e PS2)

| Problema | Console | Diagnóstico e Solução Direta |
|---|---|---|
| **Compiler / `ps2dev` não encontrado ao clicar Jogar** | PS1 / PS2 | No PS1, abra **▶ Testar e lançar → 📀 Compilar e gravar o disco → 🔎 Conferir as ferramentas**. No PS2, abra **⚙ Projeto → 🔧 Ferramentas** e verifique se `PS2DEV` aponta para `%LOCALAPPDATA%\VektorEngineLite\tools\ps2\ps2dev\ps2dev`. |
| **IA travou ou tentou usar GPU em notebook sem VRAM** | PS1 / PS2 | Abra **🤖 IAs & Hardware** (PS1: *Configurações*; PS2: *Projeto → Ferramentas*), selecione **Só CPU (Notebook leve)** (`-ngl 0`) e baixe o modelo leve **Qwen2.5 Coder 3B Q4** (~`1,93 GiB`) ou qualquer GGUF menor pela **Seção 5 (Hugging Face)**. |
| **Texto / jogo corta ou falha no console físico mas funciona no emulador** | PS2 | Certifique-se de ter compilado **ISO de Entrega** (`ps1cli ps2 entrega`, sem autotestes `dev`), com **Tela 16 bits** quando houver vídeo IPU e sem leitura de arquivos fora de `PACOTE.BIN` (`host:` só existe no modo teste/ps2link). |
| **Projeto antigo não compila após atualizar o Studio** | PS1 / PS2 | Rode o atualizador seguro na aba **🔄 Atualizar a engine** (PS1) ou **🔧 Ferramentas** (PS2): visualize o plano, aplique a atualização segura de `Makefile`/`linkfile` e, se necessário, reverta pelo backup automático em `engine_anterior/`. |


---

## 7. Roteiro Expresso: O Que Fazer Primeiro em Cada Console

Se você acabou de baixar a **Vektor Engine (Alpha ou Lite)** e quer validar todo o fluxo na prática em menos de 15 minutos:

1. **Escolha a plataforma e baixe só o que precisar:**
   - Abra `PS1VektorStudioLite.exe` ou `PS2VektorStudioLite.exe`. Você **não precisa** baixar modelos de IA pesados para criar, editar, programar e compilar ISOs jogáveis!
   - Caso queira usar IA em notebook de viagem, acesse **🤖 IAs & Hardware**, selecione **`Só CPU (Notebook leve)`**, abra **Gerenciar módulos** e baixe apenas o `Qwen2.5 Coder 3B Q4` (~`1,93 GiB`) ou busque outro `.gguf` menor direto na **Seção 5 (Hugging Face)**.
2. **Valide o kit de compilação logo no passo 1:**
   - **No PS1:** `▶ Testar e lançar → 📀 Compilar e gravar o disco → 🔎 Conferir as ferramentas`.
   - **No PS2:** `⚙ Projeto → 🔧 Ferramentas` (verifique `PS2DEV`, `make`, `Play!`/`PCSX2` e `lua.exe`).
3. **Crie a partir de um template funcional e rode o primeiro build imediatamente:**
   - Crie o jogo pelo modal **Novo projeto**, compile/jogue **antes mesmo de modificar o projeto** (`F5` no PS1 / `▶ Jogar` no PS2) para ter 100% de certeza de que o executável e o emulador sobem limpos no seu computador.
4. **Leia o manual dedicado da sua plataforma antes de escalar o jogo:**
   - Consulte `Manual_Hardware_PS1.pdf` + `Manual_Uso_PS1.pdf` para PS1 (`Q12`, `OT`, `VRAM 1 MB`, `11` peças rígidas, `.bin/.cue`).
   - Consulte `Manual_Hardware_PS2.pdf` + `Manual_Uso_PS2.pdf` para PS2 (`VU1`, `Tela 16 bits`, `PACOTEPICO`, `Lua ps2.*`, `OPL`/`ps2link`).


---

## 8. Glossário de Formatos Nativos e Arquivos de Projeto

| Formato / Arquivo | Console | O que guarda e onde é manipulado no Studio |
|---|---|---|
| **`.TMD` (`Magic 0x41`)** | PS1 | Malha 3D nativa em ponto fixo gerada a partir de `.OBJ`/`.GLB` (**🧱 Modelos → 🎨 Ateliê de Ativos**) |
| **`.TOD` (`Magic 0x50`)** | PS1 | Animação hierárquica por quadros/quatérnios para as 11 peças do personagem PS1 |
| **`.TIM` (`4 / 8 / 15 bpp`)** | PS1 | Textura nativa + tabela de paleta `CLUT` pronta para carregamento direto na VRAM (`📺 Mapa da VRAM`) |
| **`.VAG`** | PS1 / PS2 | Amostra de áudio ADPCM comprimida (16 bytes por 28 amostras) tocada pela SPU/SPU2 |
| **`.STR` / `.M2V`** | PS1 / PS2 | Vídeo FMV decodificado em hardware (`MDEC` no PS1; `IPU MPEG-2` no PS2) |
| **`.TM2` (TIM2)** | PS2 | Textura nativa de PlayStation 2 com paleta `PSMCT32` ordenada para o GS (**🌫 Sprites no mundo**, Apêndice B) |
| **`.GLB` / `.DFF` (RenderWare)** | PS2 | Modelos 3D com esqueleto (até 2 ossos/vértice) e cenários convertidos pelo Studio para `PACOTE.BIN` |
| **`.MCR` / `.PS2` (`8 KB` / `8 MB`)** | PS1 / PS2 | Imagens de Memory Card gerenciadas na aba **💾 Saves do cartão** / **💾 Cartão de memória** |
| **`game.bin` + `.cue` / `.iso`** | PS1 / PS2 | Imagens finais bootáveis (`Mode 2 Form 1` 2352 B no PS1; DVD/CD ISO9660 com `SYSTEM.CNF` e `PACOTE.BIN` no PS2) |
| **`config.ini` / `ps2projeto.json` / `game_flow.json`** | Ambos | Configurações globais do Studio (inclui perfil IA/hardware), manifesto do projeto PS2 e regras/fluxo do jogo PS1 |
