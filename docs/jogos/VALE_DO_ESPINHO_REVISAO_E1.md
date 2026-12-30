# Hollow Creek: revisão de design (E1, 27/10/2026)

Este documento compara o documento de design ([VALE_DO_ESPINHO_GDD.txt](VALE_DO_ESPINHO_GDD.txt)) com o jogo em
`projects/ValeDoEspinho`. Faz parte da fila profissional ([../ANALISE_FILA_PROFISSIONAL_2026-10-27.md](../ANALISE_FILA_PROFISSIONAL_2026-10-27.md)).

**Como foi feito:**

- **Levantamento:** a conta 1 do Antigravity (Docker) fez a lista inicial, só lendo o código, numa cópia separada do
  repositório.
- **Conferência:** conferi no código os pontos usados aqui:
  - o tamanho das salas em `ferramentas/gerar_mundo.py`;
  - a IA do Otis em `ia/otis.ps1ia`;
  - os kits em `eventos.ps1s`;
  - os controles em `controls.json`.

## Feito nesta rodada

| O que | Por quê | Onde |
|---|---|---|
| **Áreas abertas** (pedido do usuário em 27/10: "nada de caminhos estreitos e retos; aberto, com cercas, mato, campo negro") | A estrada tinha 6 x 30 m e o milharal 2,4 x 28 m, os dois corredores retos; o GDD pede o terreno aberto | `MAPAS_FORA`, `CERCAS`, `CHAO_FAIXAS` em `ferramentas/dados_salas.py`; `area_aberta()` em `gerar_mundo.py`. Mais detalhes abaixo |
| **O Otis e a lanterna** (GDD, seção 8: apagar a lanterna reduz a percepção dele) | A IA dele ouvia a 7 m e não sabia da lanterna | A função nova `lanterna` na linguagem da IA (`ai_vm.c`, `AiCompiler.cs`; a doc em `docs/IA_DOS_PERSONAGENS.md`) e `ia/otis.ps1ia`. Mais detalhes abaixo |

**As áreas abertas:**

- **Estrada (24 x 30 m):** o asfalto no meio, cercas falhadas dos dois lados e o campo de lama com mato e árvores mortas.
- **Milharal (20 x 28 m):** a trilha serpenteia até a clareira do espantalho, e a trilha secundária norte do GDD sai pelo
  oeste.
- **Quintal (24 x 22 m):** mato, árvores mortas e cercas quebradas.
- **Limite das três:** o campo escuro sem textura, que a neblina engole.

**O Otis e a lanterna:**

- **Lanterna acesa:** ele vê a Claire e ouve a 7 m.
- **Lanterna apagada:** só percebe a Claire a 4 m.
- **Lanterna apagada, fora da vista dele e a mais de 8 m:** ele perde a Claire.

## A situação do resto do documento

| Do GDD | Situação | O que falta |
|---|---|---|
| As 14 salas, com as medidas | Feito | — |
| Terreno contínuo de 120 x 80 m em 3 zonas | Parcial | As áreas de fora agora são abertas. As trocas de sala com tela de carregamento continuam (o mundo sem tela de carregamento, item 59, só vale para portas) |
| Câmeras fixas de survival horror | Parcial | A câmera segue o jogador em todas as salas; ângulos fixos só na abertura |
| Pistola: mira R1, tiro R1+X, as 36 balas | Feito | — |
| Pente de 12 balas e recarga | Parcial | A munição é contada uma bala por vez, sem pente nem recarga |
| Tiro na cabeça (cima + R1) | Falta | A engine não mira em partes do corpo. No jogo: 3 tiros seguidos derrubam o Otis |
| Esconder no armário (L1, prender a respiração) | Falta | Recurso novo da engine: entrar no objeto, a câmera nas frestas, as batidas do coração |
| Sem HUD na tela | Diferente de propósito | O usuário escolheu a barra ECG (só ela aparece, 27/10) |
| Inventário 3D e caderno com o mapa (Select) | Falta | Recurso novo da engine |
| O 2º kit no celeiro (Z4) | Diferente | Está na escada do porão (S1) |
| Os puzzles (quadro de fusíveis, banheira, gabinete 19-74, moedor) | Feito | O código 19-74 abre sem digitar os números |
| As válvulas e o galão da caldeira | Parcial | Com o X perto, e não com tiro: a engine não mira em objetos |
| A fuga de 90 s | Parcial | As caixas de texto param o relógio. A sirene da caldeira toca no começo, aos 60 s e aos 30 s (28/10) |
| Os 3 finais | Feito | As capas de jornal saem só como texto |
| Os sons de cada momento (o clique da lanterna, o violino na Hannah, os óculos na cozinha, o V8) | Feito em 28/10 | A porta de ferro, o gancho, os óculos, o violino, a sirene e o V8 pela IA local, como sustos com chance 0 que só o roteiro toca. O clique da lanterna no espaço novo LANTER da aba Sons |
| As cores das falas e o texto tremendo | Falta | A fonte da BIOS escreve numa cor só; as fontes próprias (`fonts.json`) poderiam ter uma cor por personagem |

## O que daria mais medo (as próximas propostas)

Estes itens são recursos novos da engine. Cada um precisa de análise e do aval do usuário (regra 1 do `CLAUDE.md`):

1. **Esconder no armário** (L1, a vista pelas frestas, as batidas do coração). Dificuldade: G.
2. **Os sons que faltam em cada momento** (lista acima), feitos pela IA local. Dificuldade: M, só conteúdo, sem mudar a
   engine.
3. **Ofegar depois de correr muito**, e o Otis ouvindo a Claire ofegante. Dificuldade: M.
4. **O espantalho que balança no raio, e os sacos do porão que balançam com sombra.** Dificuldade: M.
5. **Tiro em parte do corpo e em objetos** (a cabeça do Otis, as válvulas, o galão). Dificuldade: G.
6. **Câmeras fixas por sala**, em ângulos de survival horror (a engine já tem as zonas de câmera do item 59).
   Dificuldade: M.
