# O plano de testes do porte do HL2 (22/11/2026)

O pedido do usuário (22/11): "Inclua na fila: Plano Completo de Testes". Este documento é o plano dele adaptado ao que o
porte já decidiu e mediu: o console é o **SCPH-90006** pelo OPL (regra 24), o escopo é o **capítulo 1**
(`d1_trainstation_01` a `06`, `HL2_PROMPT_MESTRE.md`), o FPS é o da regra 3 do porte, e rodar sem problema vem antes
da fidelidade (regra 13 do porte). Os metas de outros capítulos (Ravenholm, Highway 17, a Cidadela) ficam para quando o
escopo crescer. Os itens entram na fila como o bloco **HT** (`docs/FILA_MEGAPROMPT_2026-11-10.md`), depois do beta
(HE18, HE9 mínimo e HE13).

## As metas (KPIs): o gate reprova abaixo delas

| Meta | Valor | De onde | O que mede |
|---|---|---|---|
| FPS médio | **28 ou mais** | a regra 3 do porte (mais que os 27 do plano) | a linha `PERCURSO` do gate `hl2` |
| Pior quadro | **até 50 ms** (20 fps no pior quadro) | a regra 3 do porte (o "mínimo > 20" do plano) | idem |
| RAM livre | **2 MB ou mais** em toda sala | o plano do usuário (novo) | o `heap livre` da linha `SALA` e o `memoria_modulos.py` (HE13) |
| Troca de sala | **até 12 s** no DVD, medido no console | o plano (antes eram 15 s, decisão de 21/11) | o tempo de leitura da linha `PACOTESALA` |
| Travamentos | **0** | o plano | o robô (HT3) e o relatório do OPL |
| Vazamento de memória | **0** | o plano | a RAM de cada sala igual a cada volta (o `SALACICLO`, estendido) |

Hoje a RAM livre reprova: o vagão deixa 114 KB no emulador e 80 KB na entrega. É a primeira coisa do HE13.

## HT1. Os limites do hardware (benchmarks sintéticos)

Uma sala de teste do projeto do porte, sem o mapa, que sobe a carga até o limite e grava o número em que o FPS sai da meta:

- **NPCs:** 16, 32, 64 (o `ENT_MAX` de hoje é 64; 128 só se a medida de 64 deixar folga). Mede o FPS, o tempo do quadro
  e o tempo do EE, da VIF1 e da VU1 (as colunas do `PERCURSO`).
- **Física:** 10, 25 e 32 barris (o ODE da engine vai até 32 corpos), com empurrões; 50 e 100 só depois do HL10, se a
  medida mostrar que cabe. A arma de gravidade entra quando existir.
- **Troca de sala:** a ida e a volta entre duas salas do mapa, lidas do disco, **500 vezes**: nenhuma leitura falha, a
  RAM da sala volta igual, o tempo de cada troca fica anotado.

## HT2. A medida por mapa

Cada mapa do capítulo 1 sai com o FPS médio e o pior quadro por sala, a RAM e a VRAM de cada sala (a linha
`PACOTESALA`), o tempo de cada troca e o pico da cadeia da VU1. O gate `hl2` já faz isso para o mapa convertido pela
esteira; falta o tempo da troca e a tabela por mapa no relatório.

## HT3. O robô de longa duração

O robô anda sozinho pelo mapa, de sala em sala, e registra vazamento de memória, travamento, quadro lento (stutter) e
laço parado (deadlock). No emulador: 1 h, depois 8 h numa noite. As 30, 100 e 500 h do plano não cabem numa sessão; 8 h
seguidas sem nada é a meta, e o console fica com a versão de teste (o relatório no pendrive).

## HT4. Os perfis de jogador

O robô com quatro jeitos de jogar: **casual** (o caminho do roteiro), **speedrunner** (o caminho mais curto pelas portas),
**explorador** (toda sala e todo canto) e **caos** (empilhar objetos, empurrar tudo, entrar e sair das portas sem parar).
O caos com a física e a arma de gravidade vem depois do HL10.

## HT5. O desenho (o renderer): o que já existe e o que falta conferir

| Etapa do plano | Na engine | Estado |
|---|---|---|
| Fora da câmera não vai ao GS | o recorte pela tela e pela neblina (`mundo.h`) | feito |
| Portal (porta fechada não desenha o outro lado) | as áreas do mapa como salas (HE2) | feito; dentro da sala, o HE20 |
| Oclusão simplificada | a visibilidade do próprio mapa (o PVS, HE20) | a fazer |
| LOD por distância | 3 níveis automáticos e os LODs do próprio jogo | feito (os números são os do modelo, não os do plano) |
| Fila de desenho por material | os lotes por material (HE2) | **a conferir:** medir as trocas de textura por quadro e ordenar se precisar |
| A tela no GS | 640x448, Z de 16 bits (o `INIT_GS` do registro) | feito |
| A luz | o lightmap e a luz por vértice (regra 29) | feito |
| As sombras | a sombra achatada debaixo do NPC (`sombra.c`) | feito |

O orçamento de triângulos é o medido (uns 10 mil por quadro a 30 fps), não o do plano.
