# O artigo "PS2 Game Development under Linux" (11/11/2026)

Fonte: o PDF que o usuário mandou (`Downloads/PS2_game_development_under_Linux.pdf`). O artigo tem 6 páginas e é de
2004, de C. Fackroth, R. Kubitza e outros, do Games Group da Universidade de Magdeburg. Ele conta como foi feito o jogo
"Magnetic Masters" com o kit de Linux do PS2 e a biblioteca PS2GL, ainda em versão alfa. O diagrama de blocos do PS2
vem de R. Green, "Procedural Rendering on Playstation 2" (GDC Europe, 2001).

## O que se aproveitou (pedido do usuário: voltado para o PC com Windows, não para o Linux)

- **O diagrama de blocos.** Os números dele são arredondados (300 MHz, 150 MHz, 34 MHz). Entraram ao lado dos exatos:
  294,912 MHz, 147,456 MHz e 36,864 MHz, conferidos na pesquisa dos NPCs do mesmo dia.
- **As lições, traduzidas para esta engine:**
  - medir na engine, e não usar os limites do PS2GL alfa (30 mil polígonos a 30 fps; 600 no modo imediato; 7 listas de
    desenho; 49 objetos; 147 texturas);
  - cortar o triângulo perto da câmera, e não apagá-lo inteiro (a engine já faz: `recorte.c`, `RECORTE=vu1`,
    `RECORTETEST`);
  - a lógica pelo tempo medido (a engine já faz: um passo por VSync, `RITMO30`);
  - o 2D na camada 2D;
  - a ideia do chão que acompanha a câmera em degraus (não existe na engine).
- **Onde entrou:**
  - o manual do PS2, seção 66;
  - as regras do PS2: a seção 1 (o GS por dentro e o SIF) e a seção 5b (medir aqui, no Windows; o recorte; o relógio).

## O que ficou de fora

Tudo o que é só do kit de Linux: o disco rígido de 40 GB, o RedHat com o KDE, o kernel modificado, o PS2STUFF com os 16
MB reservados, o SAMBA e o SSH, o SDL. No Windows, o equivalente da engine é o ps2dev pelo Git Bash, o Play! e o PCSX2,
e o console pela rede com o ps2link.
