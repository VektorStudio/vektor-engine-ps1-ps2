# Vektor Engine (PS1 & PS2) — Código-Fonte & Blueprint para IA

[![Licença: GPL v3](https://img.shields.io/badge/Licen%C3%A7a-GPLv3-blue.svg)](LICENSE)
[![Site Oficial](https://img.shields.io/badge/Site%20Oficial-Vektor%20Studios-1f6feb.svg)](https://vektorstudios.blogspot.com/)
[![Apoie via LivePix](https://img.shields.io/badge/Apoie%20o%20Projeto-Pix%20%2F%20LivePix-00b894.svg)](#apoie-o-desenvolvimento-da-engine)

Repositório enxuto (**~75 MB** em disco, bem abaixo do limite de 100 MB por arquivo do GitHub) contendo o código-fonte das engines nativas de **PlayStation 1 e PlayStation 2**, a interface **Studio (Avalonia / .NET)**, o runtime C, o SDK clean-room, 19 pipelines de produção (`tools/`), fontes/texturas livres, projetos de demonstração, app Android complementar, testes automatizados, documentação técnica com diagramas e um **Kit IA completo** (`llms.txt`, `AI_CONTEXT.md`, `schemas/`, `prompts/`, `AGENTS.md`, `.cursorrules`, `copilot-instructions.md`) para que qualquer desenvolvedor ou agente de IA (**Claude, Gemini, Codex, Cursor, Copilot, etc.**) consiga montar o ambiente e evoluir o projeto.

🌐 **Site oficial (notícias, devlogs, downloads e testes em hardware real):** **[https://vektorstudios.blogspot.com/](https://vektorstudios.blogspot.com/)**

<p align="center">
  <img src=".github/assets/showcase_ps1.jpg" alt="PlayStation 1 — projeto rodando na engine" width="46%" />
  &nbsp;
  <img src=".github/assets/showcase_ps2.jpg" alt="PlayStation 2 — projeto rodando na engine" width="46%" />
</p>

> **Fora deste repositório por design:**
> - Manuais comerciais em PDF (vendidos separadamente).
> - BIOS da Sony (restrição legal — nunca versionar).
> - Toolchains, emuladores, binários pré-compilados, APKs e repositórios de referência de terceiros (listados em [`deps.manifest.json`](deps.manifest.json)).

---

## Estrutura do repositório

```text
.
├── README.md                  # Este guia (humanos e IAs)
├── LICENSE                    # Licença GNU GPL v3.0 (modelo comunitário / self-hosted)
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
│   ├── workflows/ci.yml       # CI automático (.NET 8 build + auditoria de segurança)
│   └── assets/                # Imagens oficiais do projeto e QR code de apoio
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
├── Ps1EngineStudio.sln        # Solução .NET (Core + Studio UI + Testes)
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
3. **Compilar a solução .NET:**
   ```powershell
   dotnet build Ps1EngineStudio.sln -c Release
   ```
4. **Rodar gates de verificação disponíveis:**
   ```powershell
   python tools/verify/verify.py dotnet
   ```

---

## Instruções para Agentes de IA

Ao abrir este repositório em qualquer ferramenta (Claude Code, Gemini / Antigravity, Cursor, GitHub Copilot, Codex, etc.), leia primeiro:
1. [`llms.txt`](llms.txt) e [`AI_CONTEXT.md`](AI_CONTEXT.md)
2. [`AGENTS.md`](AGENTS.md)
3. [`ARQUITETURA_DO_PROJETO.md`](ARQUITETURA_DO_PROJETO.md)
4. [`GATES.md`](GATES.md) e [`deps.manifest.json`](deps.manifest.json)
5. [`schemas/`](schemas/) e [`prompts/`](prompts/)

---

## Limites do GitHub (observação importante)

Este pacote foi montado para ficar enxuto (**~75 MB** em disco, nenhum arquivo próximo de 50/100 MB). Caso você adicione arquivos maiores futuramente:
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
