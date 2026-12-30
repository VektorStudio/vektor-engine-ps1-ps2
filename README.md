# Vektor Engine (PS1 & PS2) — Código-Fonte & Blueprint para IA

Repositório enxuto (**< 35 MB**) contendo o código-fonte das engines **PS1 e PS2**, a interface **Studio (Avalonia / .NET)**, o runtime C, o SDK clean-room, testes automatizados, documentação técnica em Markdown e o **blueprint** para que qualquer desenvolvedor ou agente de IA (**Claude, Gemini, Codex, etc.**) consiga baixar dependências externas, montar o ambiente e evoluir o projeto.

> **Fora deste repositório por design:**
> - Manuais comerciais em PDF (vendidos separadamente).
> - BIOS da Sony (restrição legal — nunca versionar).
> - Toolchains, emuladores, binários pré-compilados e repositórios de referência de terceiros (listados em [`deps.manifest.json`](deps.manifest.json)).

---

## Estrutura do repositório

```text
.
├── README.md                  # Este guia (humanos e IAs)
├── AGENTS.md                  # Contrato agnóstico de regras para agentes de IA
├── CLAUDE.md / GEMINI.md      # Ponteiros curtos para AGENTS.md
├── deps.manifest.json         # Manifesto de dependências, toolchains e repos de referência
├── scripts/
│   └── bootstrap.ps1          # Verifica ambiente, baixa repos opcionais e restaura .NET
├── Ps1EngineStudio.sln        # Solução .NET (Core + Studio UI + Testes)
├── Directory.Build.props      # Configurações compartilhadas de build .NET
├── Makefile                   # Alvos de build do runtime PS1
├── src/                       # Código-fonte C# (Core + Interface Avalonia PS1/PS2)
├── runtime/                   # Runtime C nativo (PS1)
├── sdk/                       # PSn00bSDK clean-room
├── engines/                   # Engines nativas (marca, nucleo2d, ps1, ps2)
├── tests/                     # Testes automatizados (.NET / xUnit)
├── tools/verify/              # Scripts de verificação (gates)
├── docs/                      # Documentação técnica em Markdown (sem PDFs)
├── skills/                    # Skills auxiliares para agentes
└── _reversa_sdd/              # Especificações SDD em texto
```

---

## Início rápido (humanos ou IA)

1. **Verificar pré-requisitos e restaurar pacotes .NET:**
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\bootstrap.ps1
   ```
2. **Opcional — consultar as toolchains e repositórios de referência PS2** (devem ficar em `engines/ps2/terceiros/referencias/` e `tools/toolchains/`, ignorados pelo Git):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\bootstrap.ps1 -ShowRefs
   ```
3. **Compilar a solução .NET:**
   ```powershell
   dotnet build Ps1EngineStudio.sln -c Release
   ```
4. **Rodar gates de verificação disponíveis:**
   ```powershell
   python tools/verify/verify.py dotnet
   ```

---

## Limites do GitHub (observação importante)

Este pacote foi montado para ficar bem abaixo do limite do GitHub (**~30 MB total**, nenhum arquivo próximo de 50/100 MB). Caso você decida adicionar arquivos maiores futuramente:
- **Git padrão:** limite de **100 MB por arquivo** (aviso a partir de 50 MB).
- **Acima de 100 MB:** use **Git LFS** (até 2 GB por arquivo no plano gratuito, com cota de armazenamento/banda) ou **GitHub Releases** (até 2 GB por anexo, sem inflar o `git clone` — recomendado para executáveis publicados e pacotes de toolchain).

---

## Instruções para Agentes de IA

Ao abrir este repositório em qualquer ferramenta (Claude Code, Gemini / Antigravity, Cursor, Codex, etc.), leia primeiro:
1. [`AGENTS.md`](AGENTS.md)
2. [`ARQUITETURA_DO_PROJETO.md`](ARQUITETURA_DO_PROJETO.md)
3. [`GATES.md`](GATES.md)
4. [`PROGRESS.md`](PROGRESS.md)
5. [`deps.manifest.json`](deps.manifest.json)
