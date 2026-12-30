# Opções do jogo (menu → Opções)

No jogo, o botão **Opções** do menu abre uma tela onde o jogador ajusta o jogo.

Você decide no Studio **quais itens aparecem** e **com que valores o jogo começa**: **🎬 Diretor › Game Director › 🗺 Estrutura do jogo → ⚙ Tela de Opções do jogo**. Grava no `game_flow.json` (`optionsScreen`).

## Os itens

| Item | O que faz no PS1 | Valores |
|---|---|---|
| Brilho | Um retângulo da tela inteira, semitransparente, que **soma** (mais claro) ou **subtrai** (mais escuro) 8 por passo em cada cor, com a mistura da própria GPU. Vale em todas as telas | -4 a 4 (0 = sem mudança e sem custo) |
| Volume da música | O volume do CD na SPU (registradores 1F801DB0h e DB2h). Vale para CD-DA e para XA | 0 a 10 |
| Volume dos efeitos | O volume de cada voz da SPU quando o som toca | 0 a 10 |
| Som (estéreo/mono) | Mono: cada voz com o mesmo volume nos dois lados (a média). O CD é misturado pelo `CdMix`: cada lado recebe metade dos dois | Estéreo, Mono |
| Dificuldade | Multiplica o dano que o jogador recebe (inimigos e zonas de perigo) | Fácil (½), Normal, Difícil (2x) |
| Velocidade do texto | As mensagens (interações e scripts) aparecem letra a letra. Com o texto aparecendo, o primeiro "Interagir" mostra tudo e o segundo fecha | Lenta (15 letras/s), Normal (30), Rápida (60), Na hora |
| Mira automática | Ao **começar** a mirar, o jogador vira para o inimigo vivo mais perto, dentro do alcance do tiro e a até 60° de cada lado | Ligada, Desligada |
| Cartão de memória | Abre a tela de salvar e carregar; ao sair dela, volta para as Opções | — |
| Resolução | Troca a largura da tela **no jogo**, entre as que você libera em **Larguras que o jogador pode escolher** (só com a tela de 240 linhas; a do roteiro sempre vem). A troca refaz os ambientes de vídeo, o centro da GTE e a área da fonte da BIOS (`Screen_ApplyWidth`). Só aparece se houver mais de uma largura | 256, 320, 368, 512, 640 (x240) |

**Controles na tela de Opções:**
- **Cima/baixo** escolhe o item; **esquerda/direita** muda o valor, que vale na hora.
- **X** no "Cartão de memória" abre a tela do cartão; nos outros itens, muda o valor.
- **Triângulo** (ou "VOLTAR") volta ao menu.

## Onde as opções ficam guardadas

As opções vão para o cartão **junto com o save**, num bloco próprio ("OPTS", com conferência) logo depois dos dados do jogo:
- **Ao gravar o jogo**, as opções do momento vão junto.
- **Ao sair das Opções** com algo mudado, se o cartão já tem um save, as opções são regravadas nele.
- **Ao entrar no menu**, o jogo lê o cartão; se o save tem opções, elas voltam.
- **Sem save no cartão**, as opções valem até desligar (a tela avisa).
- **Saves de antes das opções** continuam valendo; só não trazem opções.

## Resolução: o que muda por dentro

- Sem larguras liberadas, `SCREEN_W` continua um número fixo e nada muda: o jogo não paga nada.
- Com larguras liberadas, o Studio gera `SCREEN_W` como a variável `g_ScreenW` e reserva a VRAM das telas para a **maior**. As texturas começam depois dela (`SCREEN_W_MAX`; com 640, em x = 640): **sobra menos VRAM para texturas**.
- Na tela de 320x240, a conta da câmera continua sem custo extra.
- A regra de peso usa a maior largura (o pior caso da GPU).

## Custo

| Item | Custo |
|---|---|
| Brilho ≠ 0 | **26 linhas de varredura** por quadro na tela de 320x240, de 263. Medido no emulador: o OPTIONSTEST desenha o retângulo da tela inteira e conta as linhas até a GPU terminar. Numa tela maior, cresce com o número de pixels (640x240: ~52). A regra de peso (GPU) soma esse custo quando o item "Brilho" aparece ou o brilho inicial não é 0 |
| Volumes, mono, dificuldade, mira | Uma conta quando o som toca, quando o jogador leva dano ou quando começa a mirar |
| Velocidade do texto | A mensagem aberta é cortada a cada quadro (até 4 linhas) |

**Limite:** o texto da fonte da BIOS (`FntPrint`) é desenhado depois da tela e **não** escurece nem clareia com o brilho.

## Prova

- **OPTIONSTEST** (gate `emulator`), no hardware do DuckStation:
  - **música 3/10:** o volume do CD lido de volta da SPU é exatamente 3/10 do pedido (4915/2457);
  - **efeitos 5/10 em mono:** um som à direita (2745/10980 em estéreo) fica com os dois lados iguais, metade da média (3431/3431);
  - **brilho:** um quadrado cinza na VRAM vira 14 (−2) e 18 (+2) pela GPU;
  - **dificuldade:** 10 de dano viram 20 no difícil e 5 no fácil;
  - **texto:** 100 ms a 30 letras/s mostram 3 letras; o 1º "Interagir" completa e o 2º fecha;
  - **mira:** olhando 40° para o lado de um inimigo, vira para ele; de costas, não;
  - **tela:** os itens do roteiro e "VOLTAR"; o cartão vai e volta; "VOLTAR" sai.
- **OPTSAVETEST** (gate `emulator`): as opções gravadas com o save voltam iguais do cartão.
- **RESTEST** (gate `estrutura`, com 640 liberado): no meio do jogo a tela troca para 640x240. O teste confere a GPU no modo 640 (o registro de status lido de volta), os ambientes com 640 e a tela pintada até x=636. A foto fica em `tools/verify/saida/jogo_tela_resolucao.png`.
- **`GameStructureTests`:**
  - bits dos itens iguais aos do `options.h`;
  - C gerado e validação;
  - custo na regra de peso;
  - a seção da aba gravando no `game_flow.json`.
