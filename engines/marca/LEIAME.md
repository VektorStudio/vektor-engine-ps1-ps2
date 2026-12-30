# O vídeo da Vektor Engine

`rumble_dex.mp4` toca por último na abertura de todo jogo, depois das logos de quem fez o jogo (07/11/2026, pedido do
usuário). Start ou X pula a abertura inteira e vai direto à tela de "aperte Start".

- **Origem:** o vídeo do usuário (o cavaleiro em pixel art, gerado no Gemini, 1280x720, 10 s, com som), cortado para 4:3,
  com o texto "VEKTOR ENGINE" gravado embaixo na fonte Press Start 2P (OFL, `tools/fonts/pressstart2p`).
- **Conversão:** nada de formato próprio aqui; cada console converte este arquivo no build:
  - **PS1:** o `psxavenc`, em `.STR` para o MDEC, 320x240, 15 quadros por segundo (`Core/Video/GameVideos.cs`). Dá 3,4 MB
    no CD e nada na RAM além do que qualquer vídeo usa.
  - **PS2:** o FFmpeg, em MPEG-2 para o IPU, com o som em Vorbis (`Ps2Projeto.IntroVideo`), emendado depois da intro do
    jogo. Só entra no disco (`ps1cli ps2 iso` e `entrega`): fora dele a intro ficaria dentro do ELF, na RAM o jogo todo.
- **O mestre do PS2 em 16:9 (18/11/2026, pedido do usuário):** `rumble_dex_16x9.mp4` é o vídeo original inteiro
  (1280x720, sem o corte das laterais), com o mesmo letreiro (a faixa escura e a Press Start 2P, pelo FFmpeg do projeto,
  em MPEG-4). O PS2 usa este (`MarcaEngine.ArquivoPs2`) e o reduz mantendo a proporção (640x352 no IPU): numa TV de
  tubo 4:3 aparece inteiro, com faixas pretas em cima e embaixo; numa TV larga (pelo adaptador HDMI), maior. O PS1 fica
  no `rumble_dex.mp4` 4:3, porque o `psxavenc` estica para 320x240 sem guardar a proporção.
- **Desligar num jogo:** a caixa "Disco sem o vídeo da Vektor Engine" da aba ⚙ Projeto do PS2 (`"semMarcaEngine":
  true` no `ps2projeto.json`). O Ponto Morto vai sem ela (18/11).
- **No console de verdade:** no PS2 do usuário (17/11), o vídeo ficou parado no 1º quadro; nos emuladores ele anda. A
  causa ainda não foi achada: a versão de teste com o relatório no pendrive mede os quadros mostrados (a fila).
- **Para trocar o vídeo:** substitua o arquivo. O build de cada jogo converte de novo sozinho.

- **O letreiro VEKTOR ENGINE (22/11/2026):** o nome da engine mudou. O letreiro antigo foi coberto por uma faixa borrada e escurecida (o FFmpeg do projeto: `gblur` e `drawbox` na faixa de baixo) com "VEKTOR ENGINE" escrito por cima na mesma Press Start 2P. Os arquivos continuam com o nome `rumble_dex*.mp4`, que é interno.
- **O PS1 no mesmo formato largo (22/11/2026, pedido do usuário):** o `rumble_dex.mp4` agora é o 16:9 inteiro com as faixas pretas em cima e embaixo, num quadro 4:3 (960x720; `scale=960:540,pad=960:720:0:90`). O PS1 mostra o mesmo enquadramento do PS2; a imagem ocupa 180 das 240 linhas do PS1, o limite do console.
