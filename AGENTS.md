# AGENTS.md — Contrato Agnóstico para Agentes de IA

Este arquivo define as regras universais para qualquer agente de IA (Claude, Gemini, Codex, Cursor, etc.) operando neste repositório. `CLAUDE.md` e `GEMINI.md` apenas apontam para cá.

## 1. Regras de Ouro
1. **Função nova só após análise e aval do usuário.** Antes de implementar algo novo, explique: se vale a pena, o que já existe parecido, se é melhor estender o existente, impacto/riscos e dificuldade (P/M/G).
2. **Nada é "pronto" sem prova.** Rode o comando de verificação real (`dotnet build`, testes filtrados ou `python tools/verify/verify.py <gate>`) e relate a saída real. `SKIP` não é aprovação.
3. **Não invente hardware ou formatos.** Se faltar SDK, BIOS, toolchain ou documentação, avise explicitamente e liste o que falta.
4. **Idioma padrão:** português do Brasil em explicações e relatórios.

## 2. Regras Técnicas por Console
- **PS1 (`runtime/`, `sdk/`, `engines/ps1/`):** sem `float`/`double` no código do console (ponto fixo Q12/Q16.16), sem `malloc` no laço do jogo, RAM <= 2 MB, SDK clean-room em `sdk/`.
- **PS2 (`engines/ps2/`):** respeitar limites de VRAM do GS e memória EE/IOP; builds de entrega devem evitar autotestes gráficos de boot que travam o GS em hardware real e gerar ID aleatório (`H<3-letras>_<3-digitos>.<2-digitos>`) no `SYSTEM.CNF`.

## 3. Segurança Legal e Comercial
- **NUNCA** versionar BIOS da Sony (`bios/`, `*.BIN`, `SCPH*`).
- **NUNCA** versionar PDFs comerciais (`*.pdf`), executáveis/DLLs pré-compilados ou dumps gigantes.
- **NUNCA** commitar tokens, credenciais ou caminhos absolutos pessoais (`<USER_HOME>`).

## 4. Fontes de Verdade
Consulte nesta ordem:
1. `ARQUITETURA_DO_PROJETO.md`
2. `GATES.md`
3. `PROGRESS.md`
4. `deps.manifest.json`
5. `docs/` (somente Markdown)

## 5. Como reconstruir o ambiente
- Execute `scripts/bootstrap.ps1` para checar pré-requisitos (.NET SDK, Python 3, Git) e restaurar pacotes.
- Use `scripts/bootstrap.ps1 -ShowRefs` para listar as toolchains e os repositórios open-source de referência esperados em `engines/ps2/terceiros/referencias/`.
- Para arquivos ou pacotes maiores que 100 MB, nunca use Git padrão — use **Git LFS** ou **GitHub Releases**.
