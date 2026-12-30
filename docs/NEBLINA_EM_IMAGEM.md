# Neblina em imagem (por sala)

Uma camada de névoa feita de textura, repetida pela tela, semitransparente e andando com o vento. É diferente da neblina da GTE, que escurece pela distância; as duas podem ficar juntas. Cada sala liga a sua.

## Como usar

No **Viewport 3D**, no painel da sala, abaixo de "neblina (m)":

1. Marque **Neblina em imagem**.
2. Escolha a mistura:
   - **meia**: translúcida;
   - **soma**: fumaça clara, ilumina;
   - **subtrai**: sombra que passa;
   - **quarto**: névoa leve.
3. **Vento U, V:** em texels por segundo; a textura tem 64, então 8 texels/s dá uma volta a cada 8 s.
4. **Cor:** 128 = a cor da textura; mais alto clareia.
5. **F5.** O build gera a textura (`assets/textures/tex_nevo.tim`) e o jogo desenha a camada por cima da sala e por baixo do HUD.

O MeuJogoPS1 usa a neblina em imagem na sala 4 (Avenida), em "quarto", com vento 10/3.

## Como funciona

- **A textura** (`FogTexture`, gerada pelo Studio):
  - 64x64 em 4 bits, com ruído suave em 3 oitavas;
  - a grade é periódica, então ela repete sem emenda;
  - a cor 0 é transparente; as outras 15 são tons de cinza com o **bit STP** ligado. No PS1, uma primitiva semitransparente só mistura nos texels com STP.
- **No jogo** (`fog_layer.c`, o módulo do FOGTEST):
  - a "janela de textura" do GPU repete a textura pela tela, com quadros de até 128x128;
  - o UV anda um pouco a cada quadro de vídeo, sem ponto flutuante;
  - a mistura é o código ABR da página de textura.
- **A sala** leva no `world_rooms_data.c`:
  - a posição da textura na VRAM (vinda do plano de texturas do build), a paleta, a mistura, a cor e o vento por quadro;
  - a textura entra na lista da sala e fica sempre carregada, mesmo com carregamento por distância.

## O custo

O GPU pinta a tela inteira mais uma vez, com textura. Pela medida do GPUTEST, isso dá ~36 linhas em 320x240 e o dobro numa tela maior. A **regra de peso** do Studio já soma esse custo na "Placa de vídeo (GPU)" da sala.

## Limites

- A Prévia PS1 do Viewport não mostra a camada; veja no jogo (F5).
- Uma textura de neblina por projeto, a gerada. Cor e vento são por sala.

## Prova

- **FOGROOMTEST (emulador):**
  - a Avenida carrega a textura;
  - a cor 15 da paleta e os 4 primeiros texels lidos da VRAM são os que o Studio gerou;
  - a imagem da sala muda com a camada (616.290 → 758.498 na soma dos pixels).
- **`FogImageTests`:**
  - TIM válida, cor 0 transparente e as outras com STP, fiapos, repetição sem emenda;
  - os campos da sala no C gerado e a textura na lista;
  - a validação;
  - a regra de peso (+30 a 42 linhas);
  - o painel do Studio.
