# AI_CONTEXT.md — Mapa Técnico para Agentes de IA

Use este mapa para navegar no código-fonte da **Vektor Engine (PS1 & PS2)** sem perder tempo procurando onde cada subsistema vive.

---

## 1. Subsistemas e pontos de entrada

| Subsistema | Caminho | Linguagem / Stack | Ponto de entrada / arquivos-chave |
|---|---|---|---|
| **Core compartilhado (PS1 + PS2)** | `src/Ps1Engine.Core/` | C# / .NET 8 | `Common/EngineConfig.cs`, `Ps2/Ps2Ferramentas.cs`, `Ps2/Ps2Console.cs`, `Ps2/Rede/`, `Ps2/Captura/`, `Producao/` |
| **Interface Desktop (Studio)** | `src/Ps1Engine.Studio/` | C# / Avalonia 11 | `MainWindow.axaml`, `Views/Ps2Window.axaml`, `ViewModels/Ps2ProjetoViewModel.cs`, `Idiomas/`, `tokens.json` |
| **CLI (`ps1cli`)** | `src/Ps1Engine.Cli/` | C# / .NET 8 | `Program.cs`, `ProgramPs2.cs`, `ProgramPs2Console.cs` |
| **Servidor de rede PS2 (Linux/Win)** | `src/Ps2Servidor/` | C# / .NET 8 | `Program.cs`, `LEIAME.md` |
| **Runtime C nativo (PS1)** | `runtime/` e `engines/ps1/` | C99 (MIPS R3000A) | `engines/ps1/src/main.c`, `room_render.c`, `cutscene.c` |
| **SDK clean-room PS1** | `sdk/` | C99 (PSn00bSDK clean-room) | `sdk/include/`, `sdk/src/` |
| **Engine nativa PS2 3D/2D** | `engines/ps2/` | C99 + VU1 + Lua 5.4 | `modelo3d/src/mundo.c`, `script.h`, `script.c`, `rede.c`, `lobby.c`, `modelo2d/`, `bancada/`, `prds/` |
| **Núcleo 2D compartilhado** | `engines/nucleo2d/` | C99 | `engines/nucleo2d/` |
| **App Android (captura + OTA)** | `tools/ps2_captura_android/` | Kotlin / Gradle | `app/src/main/java/br/ps2engine/captura/` (`Inicio.kt`, `EstudioCompletoActivity.kt`, `Envio.kt`, `Atualizacao.kt`) |
| **Pipelines e conversores** | `tools/` | Python 3 / Shell | `tools/verify/verify.py`, `tools/asset3d/`, `tools/ps2_gs/`, `tools/ps2_lua/`, `tools/ps2_personagem/`, `tools/ps1debug/`, `tools/ps2debug/`, `tools/lite/`, `tools/bancada/` |
| **Container Linux de build** | `docker/linux-ci/` | Docker / Bash | `Dockerfile`, `docker-compose.yml`, `entrada.sh` |
| **Testes automatizados** | `tests/` e `tools/verify/tests/` | xUnit (.NET 8) + pytest | `tests/Ps1Engine.Tests/`, `tests/Ps2Engine.Tests/`, `tools/verify/tests/` |

---

## 2. Contratos de projeto (use `schemas/` para validar)
- **PS1 (`examples/hello_ps1/`, `examples/demo_ps1/`):**
  - Scripts de evento em `eventos.ps1s` (VM da engine — veja `docs/SCRIPTS.md`).
  - JSONs: `controls.json`, `game_flow.json`, `hud.json`, `rooms.json`, `fonts.json`, `music.json`, `sounds.json`, `cutscenes.json`.
- **PS2 (`examples/hello_ps2/`, `examples/demo_ps2/`):**
  - Manifesto `ps2projeto.json` (`plataforma`, `tipo`, `nome`, `modelo`, `fonte`, `desenho`, `video`).
  - Script embutido `scripts/jogo.lua` (Lua 5.4 com callbacks `iniciar()` e `quadro(n)` e módulo global `ps2.*` definido em `engines/ps2/modelo3d/src/script.h`).

---

## 3. Comandos essenciais de verificação
```bash
# Compilar solução .NET 8 (Core + Studio + CLI + Servidor + Testes)
dotnet build Ps1EngineStudio.sln -c Release

# Rodar testes .NET
dotnet test Ps1EngineStudio.sln -c Release --no-build

# Verificar gates Python
python tools/verify/verify.py dotnet
python -m py_compile tools/verify/*.py

# Bootstrap de ambiente e clone opcional de referências PS2
# Windows: powershell -ExecutionPolicy Bypass -File .\scripts\bootstrap.ps1 -CloneRefs
# Linux:   ./scripts/bootstrap.sh --clone-refs
```

---

## 4. Restrições rígidas de hardware e segurança
- **PS1:** zero `float`/`double`, zero `malloc` no loop do jogo, RAM ≤ 2 MB, VRAM ≤ 1 MB.
- **PS2:** respeitar VRAM GS (4 MB) e memória EE/IOP; ISOs de entrega (`PS2_ENTREGA`) devem desativar autotestes gráficos de boot e gerar ID aleatório (`H<3-letras>_<3-digitos>.<2-digitos>`) no `SYSTEM.CNF`.
- **Segurança/CI:** `.github/workflows/ci.yml` bloqueia `.pdf`, `bios/`, `*.BIN`/`SCPH*`, `.exe`/`.dll`/`.apk`, `local.properties`, caminhos absolutos de usuário e padrões de chaves/tokens.
