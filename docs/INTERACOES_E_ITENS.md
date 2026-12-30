# Interações: mensagens, itens e portas trancadas

O básico de um jogo de aventura no PS1 (Resident Evil, Silent Hill): examinar coisas, pegar uma chave e abrir a porta trancada.

## No jogo

- **Interagir** é uma ação nova do mapa de controles: **QUADRADO** no padrão (Controles: o X atira só mirando, então fica livre; dá para trocar no editor).
- Dentro da área de uma **mensagem**, Interagir mostra até 3 linhas numa caixa escura embaixo da tela. Enquanto ela está aberta o jogo espera: o jogador não anda e os inimigos param. Interagir fecha.
- Dentro da área de um **item**, Interagir pega o item, uma vez só, e mostra "VOCÊ PEGOU: CHAVE DA PORTA". A **entidade** ligada a ele (a chave em cima da mesa) **some** da sala.
- Um **portal trancado** ("precisa do item nº") só leva o jogador se ele tem o item. Sem ele, aparece a mensagem de trancada a cada chegada à porta, sem repetir enquanto o jogador fica parado nela.
- Os itens vão no **save** do memory card (os `flags` do save, que existiam e não eram usados). Novo jogo começa sem itens; Continuar traz os do cartão.

Código: `projects/<jogo>/src/interaction.c` (`interaction.h`). As áreas vêm do `rooms.json` pelo gerador (`world_rooms_data.c`: `RoomInteraction`, `PortalDefinition.requires_item`/`locked_text`, `RoomEntity.item_id`).

## No Studio (painel "Sala do jogo" do Viewport)

- **Interações:**
  - **＋ Mensagem** e **＋ Item** criam a área na caixa do objeto ativo, com 30 cm de folga para o jogador alcançar, ou no centro da vista;
  - no item, se o objeto ativo é uma **entidade**, ela vira o objeto que some;
  - campos: área, texto (até 3 linhas; no item, a 1ª é o nome dele), número do item e "some" (o nome da entidade). **Aplicar** grava; o inválido é recusado com o motivo (número repetido, cenário no lugar de entidade, linha longa demais);
  - **Área = objeto** e **Some = objeto** pegam do objeto ativo;
  - as áreas aparecem no Viewport: azul para mensagem, amarelo para item.
- **Portal:** "trancado: item nº" (0 = aberta) e "mensagem trancada".

## O painel 🎯 Ação do objeto (07/11/2026)

O jeito direto de criar tudo isto: clicar no modelo e escolher a ação (`docs/MANUAL_DE_USO.md`). Ele acrescenta:

- **Estilo por mensagem:** `Estilo` na interação vira `RoomInteraction.style` (`Text_DrawIndex` no `font.c`).
- **Cadeado:** `InteractionKind.Cadeado` (4). `AcoesObjeto.GerarScript` escreve a lógica com `se_item`, `tirar_item`, `dar_item`, `ligar_flag` e `cena`, depois do texto do `eventos.ps1s`. O número em `Libera` é o item escondido que a porta pede.
- **Modelo da porta:** `WorldPortalDef.PortaObjeto` e `PortaGraus` viram `door_hash` e `door_degrees`. O `main.c` gira a entidade durante os 32 vblanks da porta, em volta da origem dela, e não gira de novo na volta.

- **Travessia (o gancho):** `InteractionKind.Travessia` (5). `Interaction_TakeTravessia` entrega a área ao `main.c`, que para a física e leva o jogador por `Travessia_Ponto` (reta mais o arco). Em outra sala, ao chegar usa a mesma carga do menu (`StartLoadAt`). `Impact_DrawCabo` desenha o cabo na mesma sala.

## Regras (o build confere)

- Até 8 interações por sala; até 3 linhas de até 34 letras (a fonte da BIOS, sem acento).
- Itens com número de 1 a 16, **único no jogo**.
- O objeto que some precisa ser uma **entidade**: o cenário é assado no TMD da sala e não some.
- A porta trancada precisa pedir um item que existe.
- **Dá para chegar ao final?** A partir da primeira sala, o build anda pelos portais abertos, pega os itens das salas alcançadas e abre as portas cujo item já tem. Se a sala do final não for alcançada (por exemplo, a chave está atrás da porta que ela mesma abre), o build para com o motivo.

## Exemplos

- **Mansão** (sala 1): a mensagem "UM BAÚ VELHO. ESTÁ FECHADO." no baú.
- **Casa Fechada**: a porta do corredor está trancada ("A PORTA ESTÁ TRANCADA."); a **chave da porta** está em cima da mesa e some quando é pega; há mensagens na cama e no barril.

## Provas

- Emulador, `ITEMTEST`, numa sala de teste montada pelo próprio teste, independente do conteúdo:
  - a mensagem abre e fecha, e fora da área nada acontece;
  - o item é pego uma vez só;
  - a porta trancada não leva e avisa uma vez por chegada; com o item, leva;
  - os itens vão e voltam pelo save;
  - na sala do jogo, a entidade do item some (na Casa Fechada: `some=OK`).
- `InteractionsTests`:
  - a ação Interagir no QUADRADO sem conflito;
  - a validação;
  - o C gerado: a mensagem, o item, a porta trancada sem acento e a entidade do baú com o item 2;
  - a recusa de porta com item inexistente, de item repetido e de cenário como objeto;
  - "dá para chegar ao final" (porta aberta, chave antes da porta, chave atrás da porta).
- `InteractionsUiTests`: o painel na sala 1 (a mensagem do exemplo, o item no baú, a recusa do piso, a porta trancada, a exportação e apagar).
- `StarterGamesTests`: a chave da Casa Fechada é uma entidade e abre a porta do corredor.
