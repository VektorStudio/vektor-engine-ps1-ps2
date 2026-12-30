# Resolução da tela

O jogo pode rodar em qualquer resolução que o GPU do PS1 tem. Ela é escolhida no seletor **"Tela ..."** ao lado do Compilar, no Studio, ou no `game_flow.json` (`screenWidth`, `screenHeight`).

| Tela | Como fica |
|---|---|
| 256x240 | mais grossa; a fonte da BIOS tem 30 colunas (textos do roteiro até 28 letras) |
| **320x240** | a padrão |
| 368x240 | um pouco mais fina |
| 512x240 | fina na horizontal; o GPU pinta 60% a mais de pixels |
| 640x240 | a mais fina na horizontal; o dobro de pixels |
| 512x480 e 640x480 | **entrelaçada**, com um framebuffer só |

O build gera `include/screen_config.h` (`SCREEN_W`, `SCREEN_H`, `SCREEN_INTERLACED`, área da fonte da BIOS), e o jogo se ajusta.

## O que muda por dentro

- **Câmera:**
  - a projeção da GTE (H/Z) é a mesma nas duas direções;
  - numa tela mais larga, a matriz da câmera estica a linha X (e a Y, em 480) antes de ir para a GTE, em `Screen_SetGteMatrix` (`include/screen.h`);
  - o campo de visão e a proporção 4:3 na TV continuam iguais;
  - o recorte por esfera da CPU não muda; o recorte de triângulos escala a borda junto.
- **Interface:**
  - HUD, menus, caixas e fades foram desenhados em 320x240 e escalam para a tela de verdade;
  - a fonte da BIOS fica numa área de 36 colunas, centrada;
  - em 480 linhas, o texto de baixo (mensagens, legendas) e o do meio (carregamento, títulos) pulam as linhas a mais (`Text_BiosPad`).
- **VRAM:**
  - as texturas começam na primeira página de 64 depois da tela, nunca antes de x = 320 (o vídeo FMV usa 320x240):
    - 320 ou 256: x = 320;
    - 368: x = 384;
    - 512: x = 512;
    - 640: x = 640;
  - tela mais larga = menos espaço para texturas; o build avisa se não cabe;
  - as paletas ficam nas linhas 480–511, à esquerda das texturas.
- **Entrelaçado (480):**
  - dois framebuffers de 640x480 não cabem na VRAM; por isso é um só;
  - o GPU desenha só as linhas do campo que não está na tela (o `dfe` do DRAWENV = 0);
  - o fundo vira um `TILE` do tamanho da tela, porque o preenchimento normal apagaria os dois campos e a tela piscaria.

## Custos (medidos no DuckStation)

- **Proporção:** em 512 e 640, a mesma sala aparece igual à de 320 (a foto do quadro 240 é a mesma cena).
- **Velocidade:** o GPU pinta mais pixels. Na CasaFechada em 640x480, o painel mostrou ~25 quadros/s.
- **Regra de peso:** o painel da sala tem a regra **"Placa de vídeo (GPU)"**, que calcula quanto tempo o GPU leva para pintar o cenário na resolução escolhida (DT-80). A CPU monta um quadro enquanto o GPU pinta o anterior, então o quadro leva o maior dos dois.

| Tela | GPU medido (sala 1 da CasaFechada) | Conta do Studio |
|---|---|---|
| 256x240 | 56 linhas | 58 |
| 320x240 | 63 | 65 |
| 368x240 | 68 | 71 |
| 512x240 | 84 | 87 |
| 640x240 | 99 | 102 |
| 512x480 | 141 | 146 |
| 640x480 | 170 | 176 |

Como foi medido e calculado:
- **Custo por pixel:** saiu de outro teste, pintar 4 telas inteiras. Liso: 0,00023 linha por pixel; com textura de 4 bits, o dobro.
- **A conta do Studio:** soma a área que cada triângulo visível cobre na tela e multiplica por esse custo.
- **Entrelaçado:** o DuckStation cobrou a tela inteira, não só o campo que muda.
- **Em outra sala:** a sala 1 do MeuJogoPS1, que não entrou na calibração, mediu 53 linhas e a conta deu 63, ou seja, erra **para cima**, uns 19%. O Studio enxerga 213 triângulos onde o jogo desenhou 189. O teste exige que a regra nunca diga menos do que o jogo gasta.

**Limites:**
- é o tempo do **emulador**, não do console;
- a limpeza da tela e os personagens ainda não entram (só o cenário).
- **Movimento no entrelaçado:** com menos de 60 quadros/s, os dois campos mostram momentos diferentes, e o movimento rápido fica "penteado". Use 480 em telas calmas (menus, cenas paradas) ou num jogo leve.

## Prova

O DuckStation rodou a CasaFechada em 256, 368, 512, 640x480, e os autotestes passaram:
- ROOMDRAW, CULLTEST, TEXDRAW, LOADTEST, OVERLAYTEST...;
- **INTERLACETEST** em 640x480: os dois campos estão acesos e as linhas vizinhas (uma de cada campo) são 93% iguais, ou seja, a mesma cena.

O MeuJogoPS1 continua em 320x240 no gate; lá o INTERLACETEST diz SKIP.

Testes .NET: `ScreenModeTests` (larguras, entrelaçado só com 512/640, VRAM depois da tela, `screen_config.h`, limite de letras em 256 e o seletor do Studio).
