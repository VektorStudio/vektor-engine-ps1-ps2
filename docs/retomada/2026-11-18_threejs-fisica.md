# Retomada: o Three.js, o AthenaEnv, o Tyra e a física do ODE (18/11/2026)

Parada geral a pedido do usuário. A espera do gate `ps2` foi cancelada e o gate não começou. Nada foi commitado sem gate.

## O que está commitado

| Commit | O quê |
|---|---|
| `7cefe2ef` | TJ1–TJ4: a análise do Three.js (`docs/pesquisas/2026-11-17_threejs_engines.md`), a linha no `docs/MAQUINA_E_IAS.md`, o bloco TJ na fila |
| `99e28502` | TJ2: a janela web no Studio (Ferramentas → 🌐 Janela web; `src/Ps1Engine.Studio/Views/NavegadorWindow.cs`, `MainWindow.Navegador.cs`, o WebView2 no `.csproj`); TJ3: as regras na seção 6 do `REGRAS_DO_PS1.md` e do `REGRAS_DO_PS2.md`; TJ6: o Wangun recusado |
| `7b933e5e` | A ordem na fila com o aval do TJ1 e do TJ5 (o texto "depois do piloto" ficou **desatualizado**: ver abaixo) |

## O que está sem commit (nos arquivos, esperando o gate `ps2`)

O TJ5a: a física do ODE na engine do PS2.

- **Novos:** `engines/ps2/modelo3d/src/fisica.c` e `fisica.h` (a ponte entre o ODE e a engine, com o autoteste `FISICATEST`), as mesmas cópias em `projects_ps2/MeuJogoPS2/src/` e `projects_ps2/OFarolDaIlhaCinza/src/`, e `tools/ps2_setup/ode.sh`.
- **Mudados (só as minhas linhas):** `src/main.c`, `src/script.c` e o `Makefile` da engine e das duas demos (o `#include "fisica.h"`, o `FISICATEST` nos dois lugares dos autotestes e na lista, o `Fisica_Passo` depois do `Mundo_Atualizar`, as funções `ps2.corpo*` no Lua, o `build/fisica.o` e o `-lode -lstdc++`).
- **Documentos:** a seção 57j do `docs/ps2/COMO_CRIAR_JOGOS_PS2.md`, a linha `fisica` no `docs/ps2/MAPA_DA_ENGINE_PS2.md`, o `ode.sh` no `docs/ps2/MODULOS_DA_ENGINE_PS2.md`, a DT-492 no `docs/DIVIDAS_TECNICAS.md`, o TJ5a/TJ5c/TJ5d/TJ5e na fila e a atualização da análise.
- Esses arquivos dividem o `main.c`, o `script.c` e o `Makefile` com mudanças de outras sessões: o commit tem de levar só as minhas linhas. As versões prontas (o que está no HEAD mais as minhas linhas) estão em `%TEMP%\claude_fis_blobs\` (com `lista.txt`) e `%TEMP%\claude_FILA5.md`. Se a pasta temporária tiver sido limpa, refazer pelo diff dos trechos acima.
- **Fora do git:** o ODE já está instalado no ps2dev (`tools/ps2/ps2dev/ps2dev/ps2sdk/ports/lib/libode.a` e `include/ode/`) pelo `ode.sh`.

O `corpos.c` (a primeira versão, com código próprio) **saiu**: não está nos arquivos do projeto. Uma cópia guardada está em `%TEMP%\claude_corpos_guardado\`.

## As decisões do usuário (as mais novas valem)

1. "Não é para fazer o piloto de ps2" e "Sim, TJ5 agora": a engine do PS2 foi liberada para o TJ5. O "depois do piloto" do commit `7b933e5e` está superado (a fila tem de ser corrigida no próximo commit).
2. O código pronto do AthenaEnv e do Tyra, "sem recriar do zero", peça por peça. A ordem aprovada ("Sim, nessa ordem"): **TJ5a** a física do ODE (feito, sem gate) → **TJ5c** o recorte fino e o desenho de depuração do Tyra → **TJ5d** o carregamento aos poucos e as sombras do AthenaEnv, se forem melhores que o `anel.c` e o `sombra.c` → **TJ5e** o mapa de blocos 2D do AthenaEnv.
3. TJ1 (a tabela "no Three.js é X, aqui é Y" nos manuais): aprovado, sem pressa. TJ4: parado. TJ5b (`ps2.raio` no Lua): proposto.

## O que falta e o próximo passo exato

1. Com o emulador livre, rodar `python tools/verify/verify.py ps2` e conferir a linha `PS2ENGINE:FISICATEST OK` (a queda que dorme em 0,2 m, a parede, o tombo da caixa, o atrito, o limite de 32, a memória que volta a 0 e o custo de 32 corpos num passo). A espera automática da sessão anterior contava o próprio comando como outro gate e nunca liberou: conferir só os processos `python.exe`.
2. Se passar: rodar o gate `docs` e commitar só os caminhos acima com um `GIT_INDEX_FILE` próprio (as blobs prontas), corrigindo na fila o "depois do piloto" do TJ5. Se reprovar: corrigir o `fisica.c` (nunca o código do ODE).
3. Depois: o TJ5c.
