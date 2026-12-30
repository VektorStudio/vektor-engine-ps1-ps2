# Jogo de teste: Casa Fechada

Um jogo completo feito com as ferramentas da aplicação e jogado inteiro no emulador. Ele fica em `projects/CasaFechada`.

## O que o jogo tem

1. **Logo da Sony:** a BIOS do PS1 mostra ao ligar.
2. **Tela de início:** "CASA FECHADA", "APERTE START" piscando e "FEITO COM A VEKTOR ENGINE".
3. **Menu:** Novo jogo, Continuar, Opções e Créditos.
4. **Sala de estar** (sala 1), um ambiente fechado de 8 × 8 m:
   - piso de madeira, paredes de tijolo e teto;
   - mesa, duas cadeiras, cama, caixa e barril;
   - uma lâmpada no teto (luz pontual) com a luz de interior quente;
   - a câmera fixa no canto, no estilo Resident Evil;
   - o jogador começa no meio da sala;
   - a porta do corredor está **trancada**: a **chave** está em cima da mesa (QUADRADO pega e ela some), e há mensagens na cama e no barril ([INTERACOES_E_ITENS.md](INTERACOES_E_ITENS.md)).
   - **cena "DICA"**: na primeira vez que o jogador chega à porta trancada, a câmera vira para a chave em cima da mesa ("AQUELA CHAVE EM CIMA DA MESA..."); START pula ([CENAS_E_EDITOR_DE_VIDEO.md](CENAS_E_EDITOR_DE_VIDEO.md)).
5. **Corredor** (sala 2), pela porta: 10 m de concreto, neblina escura de 4 a 12 m, uma "Pessoa estranha" (inimigo) e uma luz vermelha de alarme perto da saída.
6. **Final:** a porta de saída no fim do corredor (área do final). Antes, a **cena "SAIDA"**: o jogador anda até a porta da rua, "A PORTA DA RUA!" e a tela escurece. Depois, com "VOCÊ ESCAPOU DA CASA. A PORTA SE FECHOU ATRÁS DE VOCÊ. FIM" por 5 s.
7. **Créditos** próprios e de volta à tela de início.

## Como foi feito (as ferramentas)

- **Novo projeto com modelo** (ferramenta nova):
  - no Studio, **Novo projeto → Modelo: Casa fechada**;
  - na CLI, `ps1cli new CasaFechada --modelo casa`;
  - o projeto nasce da cópia do jogo de referência (código do jogo, jogador, sons, controles, barra de vida);
  - o modelo (`StarterGames.CreateHouse`, `src/Ps1Engine.Core/Build/StarterGames.cs`) troca o mundo pelas mesmas peças do Studio:
    - **objetos prontos** (mesa, cadeira, cama, caixa, barril, porta);
    - **formas básicas** para piso, teto e paredes;
    - **texturas** (madeira, tijolo, concreto);
    - **luz da sala** e **luzes pontuais**;
    - **salas e portais**, **neblina em metros**;
    - **roteiro** (tela de início, posição inicial, área do final);
    - **créditos** (o mesmo gerador do Game Director);
  - o inimigo é a "Pessoa estranha" do jogo de referência, com o esqueleto e os clipes.
- **Compilar:** `ps1cli build projects/CasaFechada` (o compilador do PS1 de verdade, MAIN.EXE e imagem de CD).
- **Jogar no emulador com todos os autotestes:** `python tools/verify/verify.py emulator --project CasaFechada`.
  - os autotestes que dependem do conteúdo do jogo de referência (a avenida com carregamento por distância, inimigos na primeira sala) dizem SKIP ("não tem isso aqui");
  - todo o resto exige OK, incluindo o `FLOWTEST`, que percorre o roteiro inteiro.
  - fotos de cada tela em `tools/verify/saida/CasaFechada/`.

## O que o jogo de teste revelou e foi corrigido

| Achado | Correção |
|---|---|
| A sala de estar custava **373 linhas** (o quadro, 430: 30 quadros/s), com 915 triângulos descartados. As paredes atrás e ao lado da câmera de canto cruzavam o plano da câmera e eram divididas até 64 pedaços cada, para nada | Antes de dividir, os 3 vértices vão para o espaço da câmera (`RTV0TR` da GTE); inteiro fora de um lado da vista, sai na hora (`outside_view`, `room_render.c`). Sala 373 → **131 linhas**, quadro 430 → **196 de 263** (60 quadros/s), descartados 915 → 60 |
| A lâmpada ilumina a sala toda: 140 triângulos com degradê iam pelo caminho lento | Degradê (POLY_G3/GT3) no laço rápido, com a neblina das 3 cores numa instrução (`DPCT`). A foto da rua de exemplo saiu idêntica |
| O "Novo jogo" começava sempre em (0, 0, 8 m), fixo no código | **Posição inicial do jogador** no roteiro (Game Director, submódulo 6) |
| O gerador de créditos do Core gravava `cdrom:\AUDIO\...` sem escapar a barra invertida: o C não compilava (o Studio escondia trocando as barras) | Texto escapado no gerador. Os créditos também saem sem acento, como a fonte da BIOS escreve |
| `CULLTEST` exigia "de costas, nada na tela", o que só vale para a sala de exemplo | A regra certa: o recorte nunca tira um triângulo visível (de frente e de costas iguais com e sem recorte) e de costas custa menos |
| `POISONTEST` exigia um inimigo venenoso (a aranha do exemplo) | Sem inimigo com veneno, a mordida é pulada com aviso; o resto do veneno continua testado |
| `FOGCULLTEST` exigia menos linhas, mas a medida varia ~10 linhas com a cache de instruções | Exige o que é exato (pedaços recortados e menos triângulos); as linhas ficam como informação. Numa sala sem nada além de 6 m, diz SKIP |

## Prova

- `StarterGamesTests`:
  - a casa nasce consistente: 2 salas, o início dentro da sala 1, o final dentro da sala 2;
  - os portais chegam dentro da outra sala sem cair no portal de volta;
  - a sala é fechada (paredes, piso, teto e câmera) e o inimigo está no corredor;
  - créditos próprios com o caminho escapado; o mundo exporta;
  - a regra de peso da sala com o jogador não passa do quadro;
  - não sobrescreve um projeto que já existe.
- Emulador (`verify.py emulator --project CasaFechada`), aprovado:
  - `ROOMDRAW OK` (174 triângulos na tela);
  - `CULLTEST OK` e `POINTTEST OK` (a lâmpada, conferida com a conta em Python);
  - `FOGCULLTEST OK`, `ENEMYTEST OK`, `POISONTEST OK`;
  - `FLOWTEST OK`: início, menu, jogo, final no corredor, créditos e início;
  - quadro de 196 linhas.
