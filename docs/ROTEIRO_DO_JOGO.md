# Roteiro do jogo (do início ao fim)

O jogo agora tem um começo e um fim de verdade:

1. **Logo da Sony.** Ao ligar, a **BIOS do PS1** mostra a logo da Sony e a do PlayStation antes de qualquer jogo, no console e no emulador com BIOS. O jogo não desenha a marca da Sony: isso seria usar a marca de outra empresa, e a logo verdadeira já aparece pela BIOS.
2. **Tela de início:** fundo preto, o título do jogo, o texto que pisca ("APERTE START") e um rodapé. START ou X vai ao menu.
3. **Menu** (Game Director, submódulo 2): Novo jogo começa na primeira sala, na **posição inicial** do roteiro.
4. **Jogo:** o jogador que entra na **área do final** (uma caixa numa sala) termina o jogo.
5. **Tela do final:** as linhas de texto no meio da tela por alguns segundos (START pula).
6. **Créditos** (submódulo 4). No fim deles, o jogo zera (vida cheia, inimigos vivos) e volta à **tela de início**. Os créditos abertos pelo menu voltam ao menu.

A morte do jogador continua com "FIM DE JOGO" e volta ao menu.

## No Studio

- **Diretor › Game Director › 🧭 Roteiro:**
  - campos: título, texto que pisca, rodapé, posição inicial do jogador, sala do final, área do final (mínimo e máximo em metros), segundos do final e as linhas do final;
  - **Salvar roteiro** grava `game_flow.json` no projeto; o que for inválido é recusado com o motivo, e os campos ficam como a pessoa digitou, para corrigir;
  - a **prévia** mostra como a fonte da BIOS escreve: 36 colunas e sem acento ("MANSÃO" vira "MANSAO").
- **Viewport → painel da sala → 🏁 Área do final = objeto ativo:** clique num objeto (ex.: um cubo na porta de saída) e o final passa a ser a caixa dele, nesta sala, com os pés no chão. A área do final aparece no Viewport como uma caixa verde "Final do jogo".
- O build gera `include/game_flow.h` e `src/game_flow_data.c` junto com as salas (`WorldBuilder`), então a CLI e o F5 já levam o roteiro para o jogo.

## Regras

- Textos: até 34 letras, porque a fonte da BIOS tem 36 colunas na tela.
- Até 12 linhas no final, que fica de 2 a 30 segundos.
- A sala do final precisa existir no `rooms.json`; a área precisa do mínimo menor que o máximo e de ficar até 31 m do centro da sala.
- Sem sala do final (`endingRoom: 0`), o jogo não termina, como antes.

## O exemplo (Mansão)

| Campo | Valor |
|---|---|
| Título | "MANSAO (EXEMPLO)" |
| Rodapé | "VEKTOR ENGINE 2026" |
| Final | no fim da avenida (sala 4, de z 18 a 20 m) |
| Texto do final | "VOCE ATRAVESSOU A NEBLINA / E SAIU DA CIDADE. / FIM" |
| Duração do final | 4 s |

## Prova (emulador, `FLOWTEST`)

O jogo compilado para a esteira percorre o roteiro inteiro sem controle:

1. no quadro 60 confere que começou na tela de início (foto) e aperta START;
2. no quadro 120 está no menu (foto) e, no 150, o roteiro de testes de sempre escolhe Novo jogo;
3. depois das conferências do jogo (quadro 240, INPUTPLAY, HUDSHOT), leva o jogador para a área do final;
4. a tela do final aparece (foto), dura os 4 s e passa aos créditos (foto); na esteira eles correm 8 vezes mais rápido;
5. volta à tela de início (foto) e escreve `FLOWTEST OK`.

As fotos ficam em `tools/verify/saida/jogo_tela_inicio.png`, `jogo_tela_menu.png`, `jogo_tela_final.png`, `jogo_tela_creditos.png` e `jogo_tela_volta.png`. São uma cópia reduzida da tela (80×60), por isso as letras aparecem como pontos. O roteiro inteiro leva perto de 60 s no emulador, e a esteira dá 90 s ao jogo.

Testes: `GameFlowTests` (sem acento, validação, o C gerado, a geração junto com as salas e a recusa de uma sala que não existe) e `GameFlowUiTests` (o submódulo 6, a prévia, a recusa de 1 s sem perder o que foi digitado, e a área do final pelo baú da sala 1 no Viewport).
