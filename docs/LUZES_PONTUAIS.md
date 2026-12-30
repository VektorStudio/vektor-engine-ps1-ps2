# Luzes pontuais (postes, lâmpadas, tochas)

Cada sala pode ter **até 4 luzes pontuais** além da luz geral (direção + ambiente, ver [LUZ_E_RECORTE.md](LUZ_E_RECORTE.md)). Uma luz pontual tem posição (metros), alcance (0,5 a 16 m) e cor (R G B em %). Ela ilumina as faces viradas para ela, mais forte perto e sumindo suavemente até o alcance.

## No Studio

Painel **Sala do jogo → Luzes pontuais**:
- escolha o tipo (Poste amarela, Lâmpada branca, Tocha laranja, Neon azul, Alarme vermelha) e clique **+ no alvo**: a luz entra 2 m acima do ponto para onde a câmera olha;
- escolha uma luz na lista para ajustar **posição**, **alcance** e **cor**; valores fora da faixa são recusados;
- **Remover** tira a luz escolhida;
- cada luz aparece no Viewport como uma caixinha amarela com o nome; ligue a **Prévia PS1** para ver a luz como no jogo.

Trocar a predefinição da luz geral não apaga as luzes pontuais. Tudo é gravado no `rooms.json` (`light.points`).

## Como o PS1 calcula (sem travar o console)

O processador do PS1 (R3000A, 33 MHz) não tem ponto flutuante, e cada divisão ou raiz quadrada custa caro. Por isso:

1. **Sem raiz e sem divisão por ponto.** A distância fica ao quadrado: `t = d²/r²` com o `1/r²` calculado uma vez por sala (`inv = 2²⁸ / (r² >> 10)`), e a força é `(1 − t)²` em Q12. Fora do alcance (por eixo ou por `d² ≥ r²`) ou com a face de costas para a luz (`n · (luz − ponto) ≤ 0`), a luz não soma nada.
2. **Luz pronta ao entrar na sala.** O cenário e as luzes da sala não se mexem, então a cor de cada vértice do cenário (luz geral + postes) é calculada uma vez, no carregamento, e guardada na arena da sala (12 bytes por triângulo). No quadro, o jogo só copia a cor. Isso também tirou do quadro a conta da luz geral.
3. **Degradê só onde precisa.** Onde as 3 cores do triângulo são iguais (longe dos postes), ele sai liso (`POLY_F3`/`POLY_FT3`). Perto de um poste, sai com degradê (`POLY_G3`/`POLY_GT3`): a GPU interpola as cores e a poça de luz aparece mesmo em triângulos grandes de chão. A neblina escurece as 3 cores numa instrução só da GTE (`DPCT`).
4. **Modelos inteiros** (entidades, personagens): os postes valem pela posição do modelo, uma conta por modelo, somada na luz ambiente dele.
5. **Cache de instruções.** As partes raras (dividir triângulo colado na câmera, montar o degradê) ficam em funções separadas, para o código que roda em todo triângulo caber nos 4 KB da cache do R3000A.

A conta é a mesma em três lugares: `room_render.c` (jogo), `PointLightMath` (`src/Ps1Engine.Core/World/PointLight.cs`, Prévia PS1 e testes) e `check_pointtest` (`tools/verify/emulator.py`, refeita em Python).

## A rua de exemplo (sala 3)

`projects/MeuJogoPS1/scenes/sala_3.ps1scene.json`: rua de **10 m** de asfalto (6 m de largura) com calçadas, **3 postes de 2 m** de haste com luminária, e uma luz pontual em cada poste (logo abaixo da luminária, alcance de 5 m, amarela), na luz geral "Noite azulada". Do fim do Corredor (sala 2) um portal leva à rua.

Medido no emulador (sala desenhada pela câmera dela, 139 triângulos): **57 linhas do quadro com os postes** (66 triângulos com degradê), contra **94 sem os postes** e com a luz geral calculada a cada quadro, como era antes. Com o laço rápido ([VELOCIDADE_DO_DESENHO.md](VELOCIDADE_DO_DESENHO.md)), a luz pronta saiu mais barata que a conta de antes.

## Provas

- `tests/Ps1Engine.Tests/PointLightTests.cs`:
  - a conta inteira contra `(1 − d²/r²)²` em números reais (erro < 1%);
  - sem estouro nos limites (16 m, 31 m);
  - face de costas e fora do alcance não somam;
  - limite de 4 luzes e faixas recusadas;
  - a rua: asfalto de 10 m, hastes de 2 m, a luz em cima de cada haste, exportação para o jogo.
- O painel no Studio: lista da rua, adicionar no alvo, o 5º recusado, campos, remover, a predefinição geral não apaga os postes, e a Prévia PS1 mais clara com os postes.
- Emulador, `POINTTEST`:
  - a cor em 4 pontos por poste (embaixo, a 1,5 m, face de costas, fora do alcance), comparada pelo `verify.py` com a conta em Python a partir do `rooms.json`;
  - mesmos triângulos com e sem postes, com degradê na tela, e as linhas com postes não podem passar das sem postes;
  - a foto da rua em `tools/verify/saida/jogo_rua_postes.png`.

## Limites

- No máximo 4 luzes pontuais por sala.
- As luzes são fixas: não piscam nem se movem. Uma luz que muda (lanterna, explosão) precisaria recalcular a cor pronta e não está feita.
- Sem espaço na arena para a luz pronta, o jogo avisa no TTY e volta a calcular a cada quadro, liso e pelo centro do triângulo.
- Não há sombras: a luz atravessa paredes, como na maioria dos jogos de PS1.
