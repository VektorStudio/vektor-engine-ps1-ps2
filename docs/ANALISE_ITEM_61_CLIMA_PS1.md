# Item 61: o clima do PS1 (análise de 24/10/2026)

O usuário colou um "prompt mestre" de **ecossistema climático** (chuva, relâmpago, neve, folhas, neblina em camadas,
poças com reflexo e o som da chuva e do trovão, em 5 blocos) e pediu: verificar, ignorar o que já existe ou conflita, e
implementar o resto (sem pedir aval a cada parte).

## O que vale para o texto inteiro

- `desktop_studio_c/` e `runtime/` (Raylib) só existem no `_arquivado/`: tudo vai no Studio C# e no
  `projects/MeuJogoPS1` (e nos outros jogos pelo `ps1cli atualizar-engine`).
- Cada parte termina com o gate e o custo medido do quadro (a regra do FPS do PS1), não com "compilou".
- Os números do texto que são de física e de hardware estão certos e entram: a caixa toroidal pela máscara de bits, o
  atraso do trovão a 343 m/s (`(metros × 716) >> 12` quadros a 60 por segundo, ≈ 0,175 por metro), o VAG em blocos de
  28 amostras com as flags de laço. Os de orçamento ("60 fps constantes") viram medida no gate.

## Existe / falta / conflita

| # | Item do texto | Na engine hoje | Situação |
|---|---|---|---|
| 1 | Chuva (gotas com rastro, vento, respingo no chão) | Não existe partícula de clima no jogo do PS1 | **Falta** |
| 1 | Neve e folhas ao vento (turbulência em seno, folhas girando) | Não existe | **Falta** |
| 1 | Relâmpago: o clarão | **Já existe** (`screen_fx`: o `relampago` do script e o dos sustos) | Ignorar o clarão |
| 1 | Relâmpago: o raio desenhado (fractal) e a cor da neblina piscando | Não existe | **Falta** (a cor da neblina pelo `Atmosphere_ApplyWithFogColor`; a luz das salas é pronta por vértice, então o "BK" da GTE não ilumina o cenário: a cor da neblina e o clarão fazem esse papel) |
| 1 | O trovão com o atraso pela distância | Não existe | **Falta** |
| 2 | Neblina em camadas que anda com o vento | **Existe uma camada** (a "neblina em imagem", `fog_layer.c`: textura semitransparente andando com o vento, por sala) | **Melhorar:** até 3 camadas, cada uma com a sua velocidade |
| 2 | Poças com reflexo do cenário (redesenhar a sala espelhada dentro da poça) | Não existe | **Conflita com o orçamento:** redesenhar o cenário dentro de cada poça custa outra vez o desenho da sala (hoje 180 a 250 linhas da CPU por quadro, num jogo que já usa ~416 de 526 no pior quadro). Entra a poça sem o cenário: o brilho do céu, as ondas das gotas, o clarão e o **raio** espelhado (são poucas linhas) |
| 3 | O som da chuva em laço (VAG) | **Já existe** o laço da chuva no sintetizador do Studio (`Audio/AmbienteSynth.cs`, item 49j) e o VAG com laço (`ps1cli convert audio --laco`) | Ignorar a síntese; **falta** ligar a chuva da sala ao som em laço |
| 3 | O som do trovão sintetizado | Não existe (há o clarão, não o trovão) | **Falta** (um tipo novo no sintetizador do Studio: o estalo, o ronco grave que cai) |
| 4 | Gotas como `LINE_G2` aditivas, neve como `TILE`, folhas como `POLY_FT4`, o raio como linhas | — | Entra junto com o item 1 (é o desenho das partículas) |
| 5 | Painel "🌧️ Clima" com a prévia no Viewport | O painel Sala do jogo e o Viewport existem | **Falta**: o clima por sala no painel e no `rooms.json`, a prévia das partículas no Viewport, "⚡ relâmpago" e "🔊 ouvir" |

## A ordem (fila, item 61)

1. **61a** As partículas de clima no jogo (`weather.c`): chuva com rastro e respingo, neve e folhas; a caixa toroidal em
   volta da câmera; pool fixo; o clima por sala no `rooms.json` e o comando `clima` do script; o custo medido no gate.
2. **61b** O raio desenhado, a cor da neblina piscando junto com o clarão e o trovão com o atraso pela distância.
3. **61c** O trovão no sintetizador do Studio e a chuva da sala ligada ao laço de chuva.
4. **61d** A neblina em até 3 camadas.
5. **61e** As poças: o brilho, as ondas das gotas, o clarão e o raio espelhado (sem redesenhar o cenário).
6. **61f** O painel 🌧️ Clima no Studio, com a prévia no Viewport.

**Não fazer:** redesenhar o cenário espelhado nas poças (o custo de uma segunda sala por quadro), o `desktop_studio_c`, e
uma segunda síntese da chuva (a do Studio já existe).
