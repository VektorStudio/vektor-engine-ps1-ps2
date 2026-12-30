# Catálogo de Skills para Agentes de IA (Dual-Target Engine)

Este diretório contém os pacotes de **Skills padronizados** com frontmatter YAML (`SKILL.md`) prontos para serem integrados em qualquer agente de IA autônomo (**Claude Code**, **Cursor**, **Aider**, **GitHub Copilot**, **Antigravity**, etc.) para o desenvolvimento e governança do projeto **PS1/PS2 Dual-Target 3D Game Engine**.

---

## 📦 Lista de Skills Disponíveis

| Skill | Arquivo | Finalidade Principal |
| :--- | :--- | :--- |
| **`ps1-ps2-engine-dev`** | [`ps1-ps2-engine-dev/SKILL.md`](./ps1-ps2-engine-dev/SKILL.md) | **Diretrizes Mandatórias da Engine:** Impõe regras de silício (PSn00bSDK, proíbe float em gameplay, buffers de 128 KB, eDRAM 16-bit com dither, microcódigo Ping-Pong na VU1, C# Span/Pack=1 e Blender AssetSceneBuilder). |
| **`spec-driven-development`** | [`spec-driven-development/SKILL.md`](./spec-driven-development/SKILL.md) | **Metodologia SDD (Nove Artigos):** Inversão de poder (especificação governa o código), Library-First, CLI Mandate com `--json`, TDD estrito e testes reais de integração. |
| **`unlazy`** | [`unlazy/SKILL.md`](./unlazy/SKILL.md) | **Disciplina Anti-Preguiça / Completion Discipline:** Cria portões de aceitação (`GATES.md`), decompõe o trabalho na Depth Tree, audita evidências e impede relatórios de conclusão prematura com trabalho pela metade. |
| **`gauntlet-loop`** | [`gauntlet-loop/SKILL.md`](./gauntlet-loop/SKILL.md) | **Loop de Crítica Adversarial:** Divide tarefas em pequenas fatias, dispara um construtor e um crítico rigoroso com contexto limpo, compara às cegas contra uma barra de referência e itera até vencer. |
| **`full-output-enforcement`** | [`full-output-enforcement/SKILL.md`](./full-output-enforcement/SKILL.md) | **Geração Completa de Código:** Bane placeholders (`// ...`, `TODO`), atalhos de código e elipses, forçando saídas exaustivas e arquivos 100% implementados. |
| **`scope-control-audit`** | [`scope-control-audit/SKILL.md`](./scope-control-audit/SKILL.md) | **Controle de Escopo e Auditoria:** Restringe modificações estritamente aos arquivos solicitados, proíbe efeitos colaterais e exige o Relatório de Alterações obrigatório. |
| **`engine-verification-and-debt-audit`** | [`engine-verification-and-debt-audit/SKILL.md`](./engine-verification-and-debt-audit/SKILL.md) | **Auditoria Contínua e Débito Técnico:** Esteira de 5 camadas (GCC hardened, Cppcheck, stack/map analysis, validação de ativos 3D, runners headless de emuladores e métricas de dívida técnica TDR). |

---

## 🚀 Como Instalar e Usar nos Agentes de IA

### 1. No Claude Code (Anthropic CLI)
Copie as pastas das skills para a pasta global de skills do Claude Code ou diretamente no repositório:
* **Global:** `~/.claude/skills/`
* **Por Projeto:** `<pasta-do-projeto>/.claude/skills/`
* **Uso em Chat:** Invoque com `/unlazy`, `/gauntlet-loop` ou mencione a skill no prompt.

### 2. No Cursor / Cursor IDE
Copie as pastas das skills para:
* `<pasta-do-projeto>/.cursor/skills/` ou referencie o conteúdo no arquivo `.cursorrules`.
* Você pode incluir as regras de `ps1-ps2-engine-dev/SKILL.md` diretamente no prompt de sistema do Cursor.

### 3. No Google Antigravity / Gemini CLI
As skills já estão no formato canônico da plataforma:
* **Global:** `%USERPROFILE%\.gemini\config\skills\<nome-da-skill>\SKILL.md`
* **No Projeto:** Ficam visíveis na pasta `skills/` do workspace.

### 4. No Aider ou Chatbots Tradicionais
* Para usar no **Aider**, adicione os arquivos diretamente como contexto de convenção:
  ```bash
  aider --read skills/ps1-ps2-engine-dev/SKILL.md --read skills/full-output-enforcement/SKILL.md
  ```
* Para chatbots web (ChatGPT, Claude.ai, Gemini), copie e cole o conteúdo de `ps1-ps2-engine-dev/SKILL.md` e `full-output-enforcement/SKILL.md` como **Prompt de Sistema** ou instruções iniciais de projeto.
