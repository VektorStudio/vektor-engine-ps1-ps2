# Velocidade do desenho no PS1 (DT-74)

## O problema

O quadro de teste (sala 1 + jogador + cão + corvo + barra de vida) custava **360 das 263 linhas** de um quadro. O jogo caía para 30 quadros por segundo.

## A medida (PERFTEST)

O autoteste `PERFTEST` mede no emulador o cenário da sala 1 (548 primitivas, câmera da sala) por etapas, em linhas do quadro:

| Etapa | Linhas |
|---|---|
| Só ler os índices dos vértices | 6 |
| + levar os vértices à GTE e projetar (RTPT) | 51 |
| + descartar os de costas (NCLIP) | 48 |
| + profundidade (AVSZ3) e a primitiva na Ordering Table | 58 |
| + neblina (DPCS) | 68 |
| **Desenho completo do jogo (antes)** | **196** |

O trabalho de verdade (GTE e OT) era 68 linhas; o resto, quase 130, era o código em volta. O R3000A **não tem cache de dados**: cada campo do contexto de desenho, cada parâmetro passado e cada cópia de cor é uma leitura ou escrita na RAM, vários ciclos cada.

## A correção

- **Laço rápido do cenário** (`draw_prims_fast`, `room_render.c`): com a luz pronta da sala (ver [LUZES_PONTUAIS.md](LUZES_PONTUAIS.md)), o triângulo comum passa inteiro dentro do laço, com tudo em registradores: projeta, descarta os de costas e os fora da tela, calcula a profundidade, põe o chão por trás, e a cor pronta passa pela neblina na própria GTE (`DPCS`), que grava a cor direto na primitiva.
- **Laço rápido dos personagens** (`RoomRender_DrawTris`): o mesmo, com a luz pela normal calculada ali mesmo (a conta do `ctx_light`).
- Os casos raros continuam no caminho completo, que faz a mesma conta:
  - triângulo colado na câmera, que precisa ser dividido;
  - triângulo grande demais para a GPU;
  - degradê perto de um poste.

## Resultado (emulador, mesmo quadro)

| Parte | Antes | Depois |
|---|---|---|
| Sala 1 (183 triângulos na tela) | 200 linhas | **102** |
| Jogador | 58 | **39** |
| Inimigos (cão e corvo) | 117 | **79** |
| Rua com postes (sala 3) | 91 | **57** |
| **Quadro inteiro** | **360** | **229 de 263** (60 quadros/s) |

A imagem do jogo no quadro 240 e a foto da rua saíram **iguais byte a byte** às de antes; muda só o traço animado da barra ECG, porque o jogo agora roda mais quadros no mesmo tempo.

A regra de peso do Studio (`Ps1Budget`) foi recalibrada com esses números: 102/183 linhas por triângulo da sala (liso ou com textura) e (39 + 79)/588 por triângulo de personagem. O teste `Ps1BudgetTests` confere a estimativa contra as 229 linhas medidas.
