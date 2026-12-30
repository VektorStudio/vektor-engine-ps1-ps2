# Barra de vida (HUD) com 4 estilos e veneno

## O que é

A vida do jogador aparece no canto de baixo à esquerda, num de 4 estilos:

| Estilo | Gênero | Como mostra a vida |
|---|---|---|
| **ECG** (monitor cardíaco) | terror | Linha de batimento. O ritmo é normal com vida alta, acelera com pouca vida, fica lento e com ruído envenenado e vira linha reta morto. A cor segue o estado. |
| **Barra segmentada** | tático | 12 blocos metálicos com degradê, do vermelho ao verde. Num golpe, a moldura pisca e um **rastro** branco (depois vermelho) fica onde a vida estava e drena devagar. Linhas de CRT por cima. |
| **Retrato reativo** | ação | Rosto 32×32 em 4 quadros: normal (75% ou mais), ferido (40 a 74%), crítico (abaixo de 40%) e morto. Treme quando apanha e fica arroxeado envenenado. Embaixo, uma barrinha. |
| **Orbe arcano** | fantasia | Esfera de vidro com moldura gótica dourada. O líquido fica na altura exata da vida, com a faixa da superfície cortada no pixel. Vermelho; pulsa com pouca vida; roxo envenenado. |

**Estados:**

| Estado | Vida | Cor |
|---|---|---|
| bem | 60% ou mais | verde |
| atenção | 30 a 59% | amarelo |
| perigo | abaixo de 30% | vermelho |
| envenenado | (vale mais que a vida) | roxo |
| morto | zero | cinza |

**Escolher o estilo (22/10):** cada jogo usa **um estilo só**.
- No Studio: **Diretor › Game Director › 🗺 Estrutura do jogo → ❤ Barra de vida**, com a foto de cada estilo desenhado no PS1 (as fotos do autoteste `HUDSHOT`). Fica em `hud.json` e vira `src/hud_data.c`.
- No jogo não há troca: a antiga ação "Trocar o estilo da barra de vida" (SELECT) saiu, e o SELECT sozinho ficou livre. Um `controls.json` antigo com a ação ainda abre (ela é ignorada).
- O retrato do Rosto (`assets/textures/hud_rosto.tim`) só vai para o disco e para a VRAM quando o Rosto é o escolhido; com outro estilo o arquivo fica na pasta do projeto, guardado.
- O `HUDTEST` confere as contas dos quatro estilos. O `HUDSHOT` (a foto na tela) mostra os quatro só no MeuJogoPS1, o exemplo da engine (o gate passa `PS1_SELFTEST_HUD_TODOS`); num jogo (Hollow Creek, CasaFechada), nem o teste mostra outra barra: só a escolhida aparece (27/10).

## Veneno

- **Quem envenena:**
  - golpe de inimigo com **"veneno s"** no perfil (painel Perfil do personagem). A **aranha gigante** vem com 6 s;
  - pisar numa **zona de ácido**: 4 s, renovados enquanto estiver dentro.
- **O que faz:** tira **2 de vida por segundo** enquanto durar. Um veneno novo renova para o maior tempo, sem somar.
- **O veneno não mata:** para em 1 de vida. Assim o jogador nunca morre "do nada" depois de fugir.
- Carregar um save ou um jogo novo tiram o veneno.

## Retratos

O jogo procura `assets/textures/hud_rosto.tim`: 128×32 pixels, 4 bits (até 16 cores), com 4 rostos de 32×32 lado a lado (normal, ferido, crítico, morto). Sem esse arquivo, a engine gera **retratos provisórios** em pixel art simples, e eles já estão no projeto. A cor preta pura (0,0,0) com transparência fica transparente.

Quando você mandar os seus retratos, eu converto e troco esse arquivo: os provisórios só são gerados se ele não existir. Sem a TIM no CD, o estilo Rosto desenha um rosto simples de blocos.

## Como funciona

- `projects/MeuJogoPS1/src/health_hud.c` (tipos em `projects/MeuJogoPS1/include/health_hud.h`):
  - `HUDStyleDriver` com um `draw` por estilo, mais `HUD_SetStyle`, `HUD_NextStyle` e `HUD_Init`, que carrega a TIM do CD;
  - `PlayerStatus` guarda só o que é da barra: o rastro (`hp_ghost_q8`, parado 350 ms e depois drena metade da vida cheia por segundo), o piscar, o relógio e o estado. A vida e o veneno vêm de `game_combat.c`, sem segunda cópia.
  - Tudo em inteiros. As primitivas vão para o buffer do quadro com conferência de espaço: se não couber, nada entra pela metade. Ficam em `ot[0]`, na frente da cena.
  - **ECG:** a onda vem de uma tabela de 32 amostras (P, QRS, T), com 52 primitivas.
  - **Barra:** POLY_G4, mais o rastro em TILE, com 13 primitivas.
  - **Retrato:** DR_TPAGE e SPRT 32×32. O UV é calculado pela posição que o alocador de VRAM deu à TIM. São 6 primitivas.
  - **Orbe:** faixas de 2 px com meia largura pela raiz inteira, POLY_G4 claro no centro e escuro na borda, e a faixa da superfície dividida no pixel exato. São 100 primitivas.
- `projects/MeuJogoPS1/src/game_combat.c`: `Combat_PoisonPlayer`, `Combat_PlayerPoisoned`, `Combat_UpdatePoison` e o ácido.
- `src/Ps1Engine.Core/Hud/GameHud.cs`: `hud.json`, o gerador de `hud_data.c` e os retratos provisórios.

## O que mudou em relação ao pedido original

| Pedido | Feito |
|---|---|
| `main.c` e laço próprios | Módulo no laço que já existe (o pedido criaria um segundo jogo) |
| Tipos do Psy-Q (`u_long* ot`, `char** pri_buf`) | Tipos do PSn00bSDK do projeto, com conferência de espaço no buffer |
| Trocar com L1/R1 | L1/R1 já são andar de lado: virou uma ação do mapa de controles (padrão SELECT) |
| Endereços fixos de VRAM (tela em 320,0, HUD em 640,0, paletas na linha 480) | O projeto usa as telas em (0,0)/(0,240). A TIM do retrato é posta pelo alocador de VRAM do projeto, sem posições fixas |
| Molduras e orbe com textura | Desenhados com primitivas (sem arte nova): só o retrato usa textura |
| `PlayerStatus` com a vida | A vida fica em `game_combat.c`; o `PlayerStatus` só guarda o que é da barra |

## Provas

- **Emulador** (`verify.py emulator`):
  - `POISONTEST OK`: 6 s de veneno com vida 50 tiram exatamente 12; com vida 5 param em 1 sem morrer; o ácido envenena 4 s; a mordida da aranha envenena;
  - `HUDTEST OK`: estados, blocos, quadro do retrato, corte do orbe e ritmo do ECG; o rastro parado aos 300 ms e na vida em 1 s; cada estilo desenha sem passar do espaço e, num buffer pequeno demais, não deixa nada pela metade;
  - `HUDSHOT OK`: cada estilo na tela do jogo, lido da VRAM. As imagens ficam em `tools/verify/saida/hud_*.png`:
    - ECG envenenado;
    - barra logo depois de um golpe (rastro);
    - retrato crítico;
    - orbe em perigo.
- `tests/Ps1Engine.Tests/GameHudTests.cs`:
  - `hud_data.c` e o retrato provisório (TIM de 4 bits, 4 rostos diferentes, fundo transparente, até 16 cores);
  - retrato do usuário não é sobrescrito; estilo desconhecido para o build;
  - SELECT troca o estilo e START + SELECT continua indo ao título;
  - veneno no perfil até o C (6000 ms na aranha).

## Limites

- O Studio ainda não mostra uma prévia dos estilos: as imagens do emulador mostram como ficam.
- Retratos provisórios até você enviar os seus.
- Sem som próprio para o veneno (o golpe da aranha já toca o som do ataque).
