# GitHub Copilot Instructions — Vektor Engine (PS1 & PS2)

Siga sempre o contrato de [`AGENTS.md`](../AGENTS.md) e o mapa técnico de [`AI_CONTEXT.md`](../AI_CONTEXT.md).

## Diretrizes rápidas
- **Stack:** .NET 8 (`TreatWarningsAsErrors=true`, `Nullable=enable`), Avalonia 11, C99 (PS1 MIPS R3000A e PS2 EE/VU1), Lua 5.4, Python 3 e Kotlin (app Android em `tools/ps2_captura_android/`).
- **PS1:** proibido `float`/`double` e `malloc` no loop do jogo; respeitar 2 MB de RAM.
- **PS2:** respeitar 4 MB de VRAM do GS e modo entrega (`PS2_ENTREGA`) com ID aleatório no `SYSTEM.CNF`.
- **Segurança:** nunca gerar caminhos absolutos pessoais (`<USER_HOME>`), IPs de LAN real, credenciais, BIOS ou arquivos `.pdf`/`.exe`/`.dll`/`.apk`.
- **Validação:** rodar `dotnet build Ps1EngineStudio.sln -c Release` e os testes correspondentes antes de concluir alterações.
