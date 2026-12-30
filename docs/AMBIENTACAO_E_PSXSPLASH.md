# psxsplash, Unity e o painel de ambientação (07/11/2026)

O pedido foi editar os cenários dentro da própria engine, usando o Unity da versão dos links se desse. Aqui está o que foi conferido, por que o Unity não entra e o que foi feito.

**Fontes:** o código e a documentação de [psxsplash](https://github.com/psxsplash/psxsplash), [SplashEdit](https://github.com/psxsplash/splashedit), [SplashEdit NG](https://github.com/psxsplash/splashedit-ng) e [docs](https://github.com/psxsplash/docs), lidos em 07/11/2026. O vídeo do YouTube não foi assistido: a análise vem do código. As licenças são MIT, menos `docs` e o site, que não declaram licença no GitHub.

## 1. Dá para usar o Unity dentro da engine?

**Não dentro da aba.**

| Pergunta | Resposta | De onde vem |
|---|---|---|
| Qual Unity o SplashEdit pede? | 6000.0 ou mais novo, com URP | `splashedit/README.md`, `package.json` |
| Ele está nesta máquina? | Sim: `6000.0.74f1` e `6000.4.5f1` | `C:\Program Files\Unity\Hub\Editor` |
| O Editor do Unity entra numa aba do Studio? | Não: é um programa fechado, em janela própria | |
| O SplashEdit gera o que a nossa engine lê? | Não: gera `splashpack` para o runtime dele (psyqo e Lua). A nossa engine lê `rooms.json`, cenas, TMD e TIM | `psxsplash/src/splashpack.cpp` |
| O SplashEdit ainda evolui? | Não: está congelado na 2.4.0 | Descrição do repositório |
| O editor novo depende do Unity? | Não: é o SplashEdit NG, em C++ com SDL3 e Dear ImGui, um programa à parte | `splashedit-ng/README.md` |

Dá para abrir o Unity por fora, mas o jogo feito nele roda no runtime do psxsplash, não na nossa engine, e não aproveitaria as salas, os personagens nem os gates que já existem.

## 2. O que foi feito: o painel 🌄 Ambientação

Fica na aba **Viewport 3D**, ao lado da prévia, sem abrir o jogo. O passo a passo está no `docs/MANUAL_DE_USO.md`. Não copia código do psxsplash.

- **Código:** `src/Ps1Engine.Core/World/Ambientacao.cs`, `src/Ps1Engine.Studio/Views/AmbientacaoPanel.cs` e `src/Ps1Engine.Studio/MainWindow.Ambientacao.cs`.
- **Precisão:** cada valor passa pelas validações que a engine já usa (`WorldRoomDef.ValidateFog`, `ValidateFogColor`, `ValidatePocas`, `WorldWeatherDef.Validate`, `WorldLightDef.Validate`).
- **No console:** nada muda no runtime. O painel edita os campos do `rooms.json` que o jogo já lê.
- **Valores das receitas:** são escolhas de estilo, não números de hardware.
- **Testes:** `AmbientacaoTests` e `AmbientacaoUiTests` (a janela real, sem tela e sem emulador).
- **Ainda não testado:** uma sala editada no painel rodando no emulador ou no console.

## 3. Comparação com a engine de PS1

| Recurso do psxsplash | Na engine | Decisão |
|---|---|---|
| Neblina, cor de fundo, densidade | Sim, com início e fim em metros (`Ps1AtmospherePresets`, `ValidateFog`) | Agora no painel |
| Luz assada por vértice | Sim (`LuzAssada`) | Já existe |
| Luzes em tempo real: 16 por cena, 4 por malha | 4 por sala (`WorldLightDef.MaxPoints`) | Já existe. Mudar o número pede medir o custo |
| Sombra redonda por objeto (até 32, com tamanho e escuridão) | Só em personagem (`character.c`) | **Candidata:** pede runtime e prova no emulador |
| Aparecer aos poucos na distância (*edge fade*) | Neblina e `TexFar`, não igual | **Candidata:** pede runtime e medida |
| Medidores de VRAM, SPU e RAM ao editar | Sim (`RefreshRoomBudget`, painel inferior) | Já existe |
| Pico real de OT e de primitivas em Play | Parcial: telemetria ao vivo | **Candidata** |
| Áreas proibidas da VRAM | Não | **Candidata**, só se um jogo precisar |
| Salas e portais | Sim (`rooms.json`) | Já existe |
| Streaming de mundo | Sim (carregamento por raio, item 59) | Já existe |
| Navegação, UI, cutscenes, animação, memory card | Sim | Já existe |
| Lua no console, com editor de blocos | Não no PS1: nós e scripts compilados (`ScriptCompiler`, `GrafoNos`) | **Fora:** a VM de Lua divide os 2 MB de RAM com o jogo (`docs/reference/memory.md` deles). O custo não foi medido aqui |
| Multiplayer serial | Não | **Fora:** sem pedido |
| Ligar e desligar partes do runtime no build (`features.hh`) | Não | **Candidata** para economizar RAM |
| Editor próprio, fora do Unity | Sim: o Studio | Já existe |

## 4. O que o código deles confirma sobre os prompts colados

- **`SplashPack` não precisa de palpite:** o cabeçalho está em `psxsplash/src/splashpack.cpp` (`SPLASHPACKFileHeader`, com a marca `SP`, a versão e as contagens), e os tamanhos por versão em `splashpackversion.hh`.
- **Lua:** vem do `psyqo-lua`. O `Makefile` tem a opção `NOPARSER=1`, que usa bytecode e tira o analisador do runtime, com economia que eles estimam em cerca de 25 KB.
- **O Unity é o caminho antigo:** o "Unity" do vídeo e do Hackaday é o editor legado. O caminho atual é o SplashEdit NG.
- **Limites documentados por eles:** 24 telas de UI, 256 elementos de UI, 16 cutscenes por cena, 8 animações ao mesmo tempo, 31 salas e 16 luzes em tempo real.

**Não foi feito, de propósito:** o relatório de 10.000 palavras com formatos "hipotéticos" e o projeto de exemplo *Operation Polar Shadow*. Os formatos estão no código, e o pedido final foi o módulo dentro da engine.
