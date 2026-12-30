# Fontes e títulos

Aba **🔤 Fontes e títulos** do Studio, arquivo `fonts.json` do projeto, código do jogo `src/font.c` e `include/font.h`,
gerado `src/font_data.c` e `include/font_data.h`, atlas `assets/fonts/<ID>.tim`.

## O que dá para fazer

- **Fontes** (até 8 por jogo). Use uma das 15 fontes livres do pacote `tools/fonts` ou importe um TTF/OTF, que é
  copiado para a pasta `fonts/` do projeto. Para cada fonte você escolhe:
  - tamanho, de 6 a 40 px;
  - negrito;
  - borda suave (desligada = pixel puro);
  - contorno de 0 a 2 px e a cor dele.
- **Estilos** (até 24). Cada estilo tem:
  - a fonte (ou a fonte da BIOS);
  - a cor, ou um degradê de cima para baixo;
  - sombra com cor;
  - alinhamento (esquerda, centro, direita);
  - espaço entre letras (−2 a 8) e entre linhas (−4 a 16);
  - escala inteira de 1 a 4 (pixel grande);
  - um efeito no tempo e a velocidade dele.

  **Modelos prontos** aplicam vários campos de uma vez: terror, retrô, elegante, neon, terminal, alerta e gelo.
- **Efeitos**:

  | Efeito | O que faz | Padrão (velocidade 0) |
  |---|---|---|
  | Aparecer | sobe do escuro até a cor | 600 ms |
  | Máquina de escrever | uma letra por vez; segue de uma linha para a outra | 20 letras/s |
  | Piscar | aceso e apagado | 500 ms |
  | Deslizar | sobe 24 px até o lugar | 400 ms |
  | Tremer | cada letra treme 1 px, muda a cada 60 ms | — |
  | Onda | cada letra sobe e desce até 3 px, em passos de 40 ms | — |

- **Usos**: o estilo de cada texto do jogo. Uso sem estilo continua na fonte da BIOS, como antes.

  | Uso | Onde | Posição no jogo |
  |---|---|---|
  | Título | tela de início | centrado na linha 8 da BIOS (y = 84) |
  | "Aperte START" | tela de início | linha 15 (y = 140). Sem efeito: pisca como antes; com efeito: o efeito do estilo |
  | Rodapé | tela de início | linha 23 (y = 204) |
  | Mensagens | caixa do Interagir | topo y = 174, dentro da caixa (168 a 232) |
  | Dica do botão | "QUADRADO: PEGAR" | centrada em y = 212 |
  | Legendas | cenas | quem fala e as linhas, topo y = 176 |
  | Tela do final | final | as linhas com uma em branco entre elas, no meio da tela |
  | Abertura do estúdio | texto legal | topo y = 184; escurece junto com o fade |

  O x vem do alinhamento do estilo: esquerda 24, centro 160, direita 296.
- **Prévia**: desenha com a mesma conta do jogo (`FontAtlas.Draw` = `Text_DrawStyle`), nas mesmas posições, com o efeito
  andando no tempo. A fonte da BIOS aparece em cinza, imitada pela Press Start 2P de 8 px. Ela não vem no projeto: a
  posição e o tamanho estão certos, mas a forma das letras é outra.
- **Acentos**: os textos vão para o C em UTF-8, com acento. As fontes do `fonts.json` desenham `À..ÿ`, `°ºª«»` e o
  ASCII; letra que a fonte não tem sai como `?`. A fonte da BIOS não tem acento: o `Text_Ascii` do jogo tira os
  acentos com a mesma tabela do Studio (`GameFlowDef.ForBiosFont`), e o teste
  `GameAsciiTableMatchesTheStudioBiosText` confere as 64 letras.

## Como o PS1 desenha

- Cada fonte vira um **atlas de 4 bits** (16 cores) de até 256×256:
  - índice 0 = transparente;
  - 1 = contorno;
  - 2 a 15 = do contorno ao branco.

  Toda cor visível tem o bit STP: o preto do contorno não fica transparente.
- O `AssetCdStager` põe os atlas na VRAM **depois das texturas** (`VramAllocator.Allocate(texturas, fontes)`). As
  texturas ficam no mesmo lugar com ou sem fontes, porque os TMD das salas já saem com a página e a paleta delas.
  O teste `BuildWritesTimsCodeAndKeepsTexturesInPlace` confere isso.
- Cada letra é um `POLY_GT4`. A cor dos cantos multiplica a textura (128 = a cor do atlas), por isso a mesma fonte
  sai em qualquer cor e com degradê. A sombra é a mesma letra deslocada (1 px vezes a escala), na cor da sombra.
- `Font_Init` carrega os atlas do CD para a VRAM antes da abertura e da 1ª sala, e usa a memória da sala nesse
  momento.
- Custo: uma letra = 52 bytes de primitiva (104 com sombra). As fontes do exemplo ocupam:

  | Fonte | Tamanho | VRAM |
  |---|---|---|
  | PIXEL | 8 px | 7,5 KB |
  | TERROR | 28 px | 26,4 KB |
  | TERMINAL | 16 px | 8,8 KB |

  O tempo do quadro do exemplo não mudou: 241 de 263 linhas no quadro 240.

## Prova

- `FontsTests`:
  - o atlas tem acentos e gera uma TIM válida;
  - medidas, cor, degradê, alinhamento e efeitos seguem as regras do jogo;
  - as telas põem cada uso no lugar certo;
  - o build mantém as texturas no lugar;
  - a tabela de acentos é igual à do jogo.
- `FontsUiTests`: a aba acrescenta fontes; renomear uma fonte ou um estilo leva junto os estilos e os usos; a cor pelo
  campo funciona; nome inválido não grava; a foto da aba sai em `fontes_aba.png`.
- Emulador, `FONTTEST OK`: o estilo de conferência (o 1º com fonte própria, sem degradê e sem efeito) desenha "Ação"
  sem dithering, e o jogo lê a tela de volta. Ele confere:
  - a largura (`Text_Measure`) igual à do Studio;
  - as 4 letras desenhadas;
  - os **mesmos pixels acesos** que a prévia (forma exata);
  - a cor com até 1 degrau de 5 bits por canal em cada pixel.

  O renderizador do DuckStation arredonda "textura × cor"; a prévia trunca, como a conta do PS1 em software. Na
  primeira medida, todos os 100 pixels bateram, com o verde 1 degrau acima.
- `FONTLOAD OK` mostra onde cada atlas ficou na VRAM.

## Limites conhecidos

- As fotos automáticas do emulador são reduzidas (1 pixel a cada 4), então não mostram as letras. A prova da forma é
  o FONTTEST pixel a pixel.
- O limite de letras das mensagens e legendas ainda é contado em colunas da BIOS (36). Uma fonte mais larga pode
  passar da caixa: confira na prévia (tela "Mensagem" ou "Legenda").
- Licença: as fontes do pacote são SIL Open Font License (podem ir dentro do jogo; não podem ser vendidas sozinhas;
  o `OFL.txt` está ao lado de cada uma). Uma fonte importada é responsabilidade de quem importa.
