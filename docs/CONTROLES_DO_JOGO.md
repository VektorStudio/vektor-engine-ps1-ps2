# Controles do jogo (aba 🎮 Controles)

## O que é

Uma área do Studio para escolher **qual botão faz cada ação** do jogador e **ver a animação** que o jogo toca, num boneco palito em 3D. As escolhas ficam em `controls.json` (do projeto, versionado) e viram `src/controls_data.c`, a tabela que o jogo lê.

## A tela

- **Controle do PS1 desenhado** (esquerda):
  - clicar num botão aperta; clicar de novo solta. Dá para segurar vários, como R2 + ✕;
  - arrastar um analógico inclina; ao soltar, ele volta ao centro;
  - o botão **ANALOG** acende a luz vermelha (modo analógico), como no DualShock;
  - os botões da ação escolhida ficam com borda amarela.
- **Boneco palito** (meio): faz a animação que o jogo faria com aquele controle (parado, andar, correr, mirar, atirar). As poses são as mesmas do personagem do jogador do projeto (`characters/`). Arraste para girar a vista.
- **Ações** (direita): para cada ação, o botão e, se quiser, um segundo botão (combinação: os dois juntos). O **▶** aperta os botões no controle e mostra a animação. Conflitos (dois comandos no mesmo botão) aparecem em vermelho e impedem salvar. Avisos (ação sem botão, L3/R3) em amarelo.
- **Analógico**:
  - **Usar o analógico no jogo**: marcar ou desmarcar no projeto;
  - zona morta (5 a 60%);
  - função de cada eixo: nada, girar, andar (frente/trás), andar de lado;
  - correr empurrando até o fim (85% ou mais);
  - atirar só enquanto mira.
- **💾 Salvar controles** grava `controls.json` e gera `src/controls_data.c`. O **F5** também faz.

## Ações e botões padrão

| Ação | Padrão | Animação |
|---|---|---|
| Andar para a frente / para trás | ↑ / ↓ | andar |
| Girar para a esquerda / direita | ← / → | parado (gira no lugar) |
| Andar de lado (esquerda / direita) | L1 / R1 | andar |
| Correr (com andar para a frente) | ○ | correr |
| Mirar | R2 | mirar |
| Atirar (mirando) | ✕ | atirar |
| Salvar no memory card | START + △ | — |
| Carregar o save | START + □ | — |
| Voltar ao título | START + SELECT | — |
| Interagir (examinar, pegar, abrir) | QUADRADO | — (ver [INTERACOES_E_ITENS.md](INTERACOES_E_ITENS.md)) |
| Ligar/desligar a lanterna | L2 | — |
| Pular | △ (sozinho; START + △ continua salvando) | a que estiver tocando (ver [PISOS_E_ANDARES.md](PISOS_E_ANDARES.md)) |

Analógico padrão: ligado; esquerdo ↕ anda, esquerdo ↔ gira, direito ↔ anda de lado; zona morta 25%; correr no fim.

## Regras (iguais no Studio e no PS1)

- **Combinação vence:** quando uma ação de dois botões está apertada (ex.: START + △), as ações de um botão só que usam um desses botões não valem naquele quadro.
- **Analógico:** só vale quando o controle está no modo analógico (DualShock com a luz vermelha) **e** o projeto deixa usar. Quem liga é o jogador, no botão ANALOG: o leitor de controle da BIOS que o jogo usa não liga o modo nem a vibração sozinho (isso exigiria um leitor de controle próprio; decisão do usuário: não fazer).
- **Inclinar pela metade anda pela metade:** frente, lado e giro são proporcionais depois da zona morta. Botão e analógico somam e param no máximo.
- **Animação:** mirando (ou atirando) = mirar/atirar, parado no lugar; andando = andar, ou correr se "correr" está ativo e indo para a frente (de costas não corre); senão parado.
- **Menus** (título, créditos, memory card) e o "FIM DE JOGO" usam botões fixos: direcional, ✕ e START.

## Como funciona

- `src/Ps1Engine.Core/Input/GameControls.cs`: ações, botões (bits do `psxpad.h`), `controls.json`, conferência (conflitos, combinações de até 2 botões, botão inexistente, zona morta), a conta `Resolve` e o gerador de `controls_data.c`.
- `projects/MeuJogoPS1/src/input_map.c` (tipos em `projects/MeuJogoPS1/include/input_map.h`): a mesma conta no PS1, uma vez por quadro, para o `main.c` (andar, girar, correr, mirar, atirar, salvar, carregar, voltar ao título).
- `src/Ps1Engine.Core/Scene/StickFigure.cs`: o boneco palito. Cada peça do personagem vira um osso da junta até a ponta da malha; peças presas fora do osso do pai ganham uma ligação (ombros, quadril); a cabeça vira um círculo.
- Studio: `src/Ps1Engine.Studio/MainWindow.Controles.cs`, `src/Ps1Engine.Studio/PadView.cs` e `src/Ps1Engine.Studio/StickFigureView.cs`.

## Provas

- `tests/Ps1Engine.Tests/GameControlsTests.cs`: padrões sem conflito e com a animação certa para cada botão; combinação vence o botão sozinho; conflitos, 3 botões, botão inexistente, repetido, L3, sem botão, zona morta; analógico (todo, metade, zona morta, modo digital, desligado no projeto, soma com o digital, correr no fim); `controls.json` ida e volta, arquivo parcial e inválido (o build para); o C gerado; o boneco palito (cabeça a ~1,65 m, pés no chão, ombros, passos alternando).
- `tests/Ps1Engine.Tests/ControlsUiTests.cs`: clicar em R2 e ✕ no controle desenhado → mirar e atirar; ▶ de correr; analógico (sem ANALOG não anda; com ANALOG anda e corre; desligado no projeto não anda); zona morta inválida recusada; conflito não salva; trocar correr para L2, salvar e conferir o `controls.json` e o C.
- **Emulador** (`verify.py emulator`):
  - `INPUTTEST OK`: cada caso que o Studio calculou (25 com o mapa padrão) dá o mesmo resultado no `input_map.c` do PS1, e sem controle nada é apertado;
  - `INPUTPLAY OK`: o controle simulado passa pelo laço de verdade do jogo. Com os botões de andar + correr do mapa, o jogador corre a 4 m/s para a frente e a animação é "correr". Com o analógico todo para cima (modo analógico), corre do mesmo jeito; com o analógico desligado no projeto, fica parado.

## Limites

- O jogo não liga o modo analógico nem a vibração sozinho (leitor da BIOS).
- No emulador o controle é simulado dentro do jogo (o teste não aperta um controle de verdade). Num PS1 real, o jogador deve apertar ANALOG para usar os direcionais.
- Só o controle 1.
