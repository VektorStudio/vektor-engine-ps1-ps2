# Contribuindo com a Vektor Engine (PS1 & PS2)

Obrigado pelo interesse em contribuir com a **Vektor Engine**! Todo o código deste repositório é distribuído sob **[GNU GPL v3.0](LICENSE)** (modelo comunitário / *self-hosted*).

## Como começar
1. Faça um fork e clone o repositório.
2. Rode o script de bootstrap para conferir o ambiente:
   - Windows: `powershell -ExecutionPolicy Bypass -File .\scripts\bootstrap.ps1`
   - Linux/macOS: `./scripts/bootstrap.sh`
3. Compile a solução .NET 8:
   ```bash
   dotnet build Ps1EngineStudio.sln -c Release
   ```

## Regras técnicas obrigatórias
- **PS1 (`runtime/`, `sdk/`, `engines/ps1/`):**
  - Sem `float`/`double` no código de console (use ponto fixo Q12 / Q16.16).
  - Sem `malloc` no laço principal do jogo.
  - Respeite o orçamento de **2 MB de RAM** e **1 MB de VRAM**.
  - SDK clean-room em `sdk/`.
- **PS2 (`engines/ps2/`):**
  - Respeite os limites de VRAM do Graphics Synthesizer (4 MB) e memória EE/IOP.
  - Builds de entrega (`PS2_ENTREGA`) não devem incluir autotestes gráficos de boot que travam consoles físicos e devem gerar ID aleatório (`H<3-letras>_<3-digitos>.<2-digitos>`) no `SYSTEM.CNF`.
- **Provas reais:** nenhum Pull Request deve simular sucesso (`SKIP` não é aprovação). Relate na descrição do PR os comandos executados e seus resultados reais.

## O que NUNCA enviar em um Pull Request
- Manuais comerciais em **PDF** (`*.pdf`).
- **BIOS da Sony** (`bios/`, `*.BIN`, `SCPH*`) ou assets proprietários de terceiros sem licença compatível.
- Binários pré-compilados (`*.exe`, `*.dll`, `*.apk`, `*.iso`, `*.o`, `*.a`, `*.elf`).
- Caminhos absolutos locais (`C:\Users\...`), `local.properties`, IPs reais da sua rede pessoal ou chaves/tokens.

O workflow [`.github/workflows/ci.yml`](.github/workflows/ci.yml) verifica automaticamente higiene de segurança e build `.NET 8` em cada PR.

## Links úteis
- Regras para agentes de IA: [`AGENTS.md`](AGENTS.md)
- Arquitetura: [`ARQUITETURA_DO_PROJETO.md`](ARQUITETURA_DO_PROJETO.md)
- Site oficial e devlogs: [https://vektorstudios.blogspot.com/](https://vektorstudios.blogspot.com/)
