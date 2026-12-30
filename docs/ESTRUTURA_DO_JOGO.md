# Estrutura do jogo (Game Director, submódulo 3)

É onde você vê e organiza **o caminho do jogo**: o que cada botão do menu faz, onde o Novo jogo começa e quais mapas (salas) existem e como se ligam.

Abra **🎬 Diretor › Game Director › 🗺 Estrutura do jogo**.

## O que a aba mostra

| Parte | O que é | De onde vem |
|---|---|---|
| **▶ Novo jogo começa em** | A sala inicial (escolha na lista) e a posição em metros. Grava na hora | `game_flow.json` (`startRoom`, `startPosition`) |
| **📺 Menu de título → para onde leva** | Cada botão do menu e o destino dele no jogo | `src/title_menu_data.c`, gerado pelo submódulo 2 |
| **🧱 Mapas do projeto** | As salas, a cena de cada uma, para onde as portas levam e as marcas ▶ inicial, 🏁 final, ✖ sem cena, ⚠ sem caminho. O botão **🎮 Abrir no Viewport** abre a sala para editar | O Grafo de Salas, que vai para o `rooms.json` |
| **Problemas e avisos** | Embaixo, em vermelho e amarelo | A análise |

**Problemas:**
- sala inicial ou sala do final que não existem;
- porta para uma sala que não existe;
- sala sem o arquivo de cena;
- menu sem "Novo jogo";
- projeto sem salas.

**Avisos:**
- sala a que nenhuma porta leva a partir da sala inicial;
- final numa sala sem caminho (o jogo não termina).

Para criar salas e portas, use a aba **🗺 Grafo de Salas**. Para mudar os botões do menu, use o **submódulo 2**. A Estrutura lê os dois; aperte **↻ Atualizar** depois de mudar algo neles.

## Para onde cada botão do menu leva

| Botão | No jogo |
|---|---|
| Novo jogo | A sala inicial do roteiro, na posição escolhida. Sem sala inicial escolhida, a primeira do `rooms.json` |
| Continuar | O save do cartão (porta 1): sala, posição, vida e itens. **Sem save, o botão fica apagado** (aparece entre parênteses): o cursor pula por cima e apertar não faz nada |
| Opções | A tela de Opções: brilho, volumes, som, dificuldade, texto, mira e cartão. Os itens e os valores iniciais são escolhidos nesta aba, em **⚙ Tela de Opções do jogo**. Ver [OPCOES_DO_JOGO.md](OPCOES_DO_JOGO.md) |
| Créditos | Os créditos e depois volta ao menu |
| Sair | Volta à tela de início (o jogo não desliga o PS1). Antes virava "Novo jogo" |
| Sala de som | As músicas do `music.json` |

O cartão é lido **uma vez** ao entrar no menu: a BIOS trava alguns quadros nessa leitura. O "Continuar" usa esse save, sem ler de novo.

## O que saiu

Antes este submódulo se chamava "Cenários & Triggers" e era uma fachada:
- duas salas inventadas, com arquivos que não existiam;
- presets de mentira;
- um "orçamento de RAM" fixo;
- volumes "AABB" exportados para um arquivo que valia **para o jogo inteiro**. O jogo achava um desses gatilhos em qualquer sala e só o ignorava.

Tudo isso saiu: a tela, o Core antigo dos gatilhos e o arquivo de gatilhos do jogo. As portas, áreas e interações de verdade, por sala, continuam no Grafo de Salas e no Viewport.

## Prova

- **Gate `estrutura`** (`python tools/verify/verify.py estrutura`): numa cópia limpa do MeuJogoPS1, a sala inicial vira a **2ª sala**, e o build de teste roda no DuckStation.
  - **STARTROOMTEST:** o Novo jogo tem de começar na sala 2, e não na 1ª da lista.
  - **MENUTEST:** com o cartão da porta 2 vazio, o Continuar tem de ficar apagado, o cursor tem de pular por cima e apertar não pode mudar nada.
  - No gate `emulator` (sala inicial padrão), os dois autotestes também têm de dar OK.
- **`GameStructureTests`:**
  - o menu lido do C gerado (inclusive com aspas no nome);
  - a sala inicial igual à que o jogo escolhe;
  - portas quebradas, cenas que faltam e salas sem caminho;
  - o view model sem janela: mostrar não grava, e um valor recusado volta;
  - a aba de verdade: clicar no submódulo, escolher a sala inicial (grava, e a caixa continua mostrando a sala), mudar a posição, abrir a sala no Viewport, e o submódulo 2 abrindo o menu do projeto.
