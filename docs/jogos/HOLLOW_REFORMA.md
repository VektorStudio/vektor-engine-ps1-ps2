# Reforma do Hollow Creek (01/11/2026)

Pedido do usuário em 01/11: consertar tudo o que ele reprovou, em /loop, com os agentes agy, até o jogo ficar 100%
funcional. Um item por vez: gate, prova (números ou foto) e commit. Esta fila é a fonte de verdade do /loop.

## Achado inicial

O `output/game.bin` entregue em 01/11 era o build do gate (`-DPS1_SELFTEST_GAMEPLAY`): no boot rodavam dezenas de
autotestes (o MUSICTEST toca 5 faixas de CD; o POINTSHOT manda a tela inteira pelo TTY). Por isso o jogo demorava
para chegar ao menu.

## Fila (ordem)

| # | Item | Estado |
|---|------|--------|
| R1 | Dois discos: o final (`ps1cli build --final`, `game_final.cue`, sem autotestes) e o de análise (`--teste`, `game_analise.cue`, o diário no cartão com erros, quadros lentos e o tempo de cada carregamento); sons lidos pela ordem do disco. Título: 1450 → 621 quadros | feito (0a0cf077) |
| R2 | Tirar o pulo (`jumpEnabled` no game_flow.json; o Triângulo livre) | feito (0a0cf077) |
| R3 | Corrida 2,6 m/s com 6 s de fôlego (recupera em 8 s, ofega ao cansar); os inimigos com 7 s de fôlego | feito (0a0cf077) |
| R4 | Colisão: todos os objetos, a casa e a porta; a porta encaixada na parede da casa (robô confere: não atravessa) | feito: a sala 15 "Frente da casa" com a casa do harness (versão do jogo, 266 tri) e os objetos de fora batendo pela forma do modelo |
| R5 | Blocos do mapa que somem de perto (recorte errado) + escuridão: longe é preto, só a lanterna e a luz do lugar mostram | feito: o pedaço que cruza o plano da câmera é cortado no plano (near_clip) e o que fica inteiro colado na lente sai sem dividir; o robô contava buracos em 26 de 259 pontos (até 20 pedaços), agora 0 nas salas medidas, e o custo caiu (escritório 613 → 561 no gate rápido). Neblina preta em todas as salas e a luz geral a ~1/3. ROBOTEST 486 de 500; MeuJogoPS1 e CasaFechada aprovados |
| R6 | Lanterna: começa ligada (Círculo liga e desliga); a dica dos botões na 1ª vez na estrada | feito |
| R7 | Menu: fundo de verdade (imagem), o cursor/bloco fora do lugar ao descer, layout | feito (0a0cf077) |
| R8 | Começo: a cena do carro batido (Claire e Arthur no carro), estrada bem mais longa até a fazenda | estrada feita: dois trechos novos (16 "Estrada escura" com o carro da Hannah na valeta, 17 "Porteira da fazenda"), 90 m de estrada em vez de 30, o asfalto seguindo de um trecho para o outro; ROBOTEST 17 salas, pior 485. A cena do carro espera o Arthur (opções do MakeHuman enviadas, R10) |
| R9 | Mapa maior com exploração: chave/itens escondidos que abrem o caminho, em vez de chegar ao objetivo em dois passos | pendente |
| R10 | Arthur (o cinegrafista) junto da Claire: precisa de malha aprovada pelo usuário | feito: a opção F (jaqueta escura) do MakeHuman, escolhida em 01/11; NPC na chegada da estrada (perto do cavalete, virado para a Claire, 3 falas), 293 tri e só os clipes parado e andar (o espaço dos personagens e a pilha). O robô agora conta os NPCs. ROBOTEST 500 de 500 (folga 0: a fileira sul da estrada) |
| R11 | Sons de chuva, passos e trovão realistas (biblioteca CC0 / IA local) | pendente |
| R12 | Texturas melhores (IA local; o agy NÃO, pedido do usuário em 01/11), sem passar do orçamento da VRAM | pendente |
| R13 | Personagens: a Claire humana pelo MakeHuman em malha contínua (`tools/blender/humano_continuo.py`, receita `ferramentas/humanos/claire_humana.json`, 634 tri, rosto pela foto do rosto 3D; aprovada nas fotos em 01/11, mirando e atirando com as duas mãos) e o Otis do pacote enxuto (468 tri, o mesmo visual: os antebraços, o tronco e o quadril reduzidos, a cabeça inteira). As peças retas por fórmula foram reprovadas ("boneca de 1 centavo"). ROBOTEST pior 491 de 500 | feito |
| R14 | Animação da Claire ao andar/girar (conferir clipes e a mistura no jogo) | pendente |
| R16 | Modelos 3D pelo 3DCodeVerse (regra 6 do CLAUDE.md): refazer Claire, Otis, Arthur, carro, casa com a porta e objetos; low-poly PS1, fotos antes do commit | espera a chave Gemini do usuário |
| R17 | (FEITO 01/11: 8 objetos + a cena, fotos enviadas) Teste do harness 3DCodeVerse: a cena do Hollow (estrada com o carro batido, campo com relevo, milharal, cerca, postes, casa dos Miller com a porta, celeiro) feita do zero em lugar separado; fotos lado a lado com a cena atual para o usuário decidir | espera a instalação |
| R15 | Jogo inteiro de ponta a ponta no emulador, release, sem trava; FPS no orçamento | pendente |

R16 e R17 saíram da fila em 02/11: o 3DCodeVerse foi apagado a pedido do usuário. Os modelos agora vêm pelo TRELLIS.2
(regra 7 do CLAUDE.md). O R12 segue a regra 11 de 02/11, que libera o NanoBanana para as texturas de cenário.

## A sequência (pedido do usuário em 02/11: "realize o Ato 1 e ordene as outras, uma após a outra")

Um passo por vez, cada um com gate, prova e commit antes do próximo. O plano do Ato 1 é o
`docs/jogos/HOLLOW_ATO1_PLANO.md`; os itens da reforma que ele já cobre entram nele, e não se repetem depois.

| Ordem | Passo | Cobre |
|---|---|---|
| 1 | Consertar as 3 falhas do gate da montagem do Ato 1: o item da sala 6 que não some (ITEMTEST), a sala 3 com 526 linhas e o ponto de partida do robô dentro de uma caixa na sala 4. Commitar o que está pronto (a Claire e o Arthur do TRELLIS.2, as salas do Ato 1, os mapas das regras 8 a 10) | Ato 1 C1, C2, F1 |
| 2 | M1 e M2: o NPC por flag e o NPC que segue, com os autotestes `NPCFLAGTEST` e `NPCSEGUETEST` | Ato 1 |
| 3 | C3: a câmera de ombro na mão do Arthur | Ato 1 |
| 4 | S1: as salas 1, 16 e 17 (abertura, chave de roda, crachá, caixa de correio, cadeado, porteira), com os objetos delas (O1) | Ato 1, R9 |
| 5 | S2: as salas 2 e 15 (trilha falsa, espantalho, sedã, janela), com os objetos (O1) | Ato 1, R9 |
| 6 | S3: as salas 3, 4, 6 e 7 (fusível, TV, pé-de-cabra, câmera caída, emboscada), com os objetos (O1) | Ato 1, R9 |
| 7 | M3: a abertura com os atores andando, a cena do carro batido | Ato 1, R8 |
| 8 | P1 + R11: os sons dos eventos novos e a chuva, os passos e o trovão realistas | Ato 1, R11 |
| 9 | M4: o piloto da rota, com o tempo medido | Ato 1 |
| 10 | R14: a animação da Claire ao andar e girar (os clipes e a mistura no jogo) | R14 |
| 11 | Acabamento dos personagens: a pistola como asset de verdade, as manchas de pele na calça do Arthur, a fresta no joelho da Claire | — |
| 12 | R12: as texturas de cenário pela regra 11, dentro da VRAM | R12 |
| 13 | A casa vista de trás no quintal (a porta dos fundos na parede, não solta no campo) | Feito em 03/11 (os fundos em placas; o plano do Ato 1, passo 13) |
| 14 | Folga do quadro: DT-440 (o carro com a lanterna), DT-441 (as otimizações da lanterna), DT-435, e a limpeza da DT-442 | Fechado em 03/11 só com o registro (o plano do Ato 1, passo 14): DT-435 já resolvida; DT-440, DT-441 e DT-445 abertas; DT-442 fica (regra 6) |
| 15 | R15 + o relatório do Ato 1 (R1 do plano): o jogo inteiro de ponta a ponta, release, os discos `game_final` e `game_analise` | Feito em 03/11: entrega aprovada; o Ato 1 de ponta a ponta pelo piloto; o resto do jogo e o FPS jogando ficam abertos (o plano do Ato 1, passo 15) |

Fora da sequência (esperam o usuário ou um aparelho): DT-419, DT-420, DT-434, DT-94 e as do celular, do PS2 e do
Filme 3D.

## Espera a decisão do usuário

- **Resolvido em 01/11 (R4), com o aval do usuário ("pode mexer" nas salas de fora):** a sala 15 "Frente da casa"
  entre o milharal e o alpendre, com a casa dos Miller do 3DCodeVerse (trabalhos/casa_miller_jogo: a casca fechada, as
  janelas e a porta preenchendo o vão no plano da fachada; 266 triângulos, a de 1016 custava 650 linhas) e o chão do
  terreiro embaixo dela; a varanda leva ao alpendre. De um campo para o outro a passagem é a porteira aberta, não uma
  porta solta. Os modelos com detalhe de fora (placa, postes, fardos, carroça, lenha, tambores) substituem a caixa lisa
  que era desenhada junto e batem pela colisão automática (a forma do modelo na altura do corpo); a tábua do cavalete e o
  corpo do espantalho batem. O quintal ainda passa de 500 linhas com a lanterna (510) e o escritório ficou em 500
  (sem a garrafa da mesa): os dois pelos personagens (R13, DT-444).
- A porta dos fundos (quintal -> cozinha): **resolvido em 03/11** (passo 13): os fundos da casa na borda sul do quintal, com a
  porta na parede (o usuário pediu seguir sem aprovação; a opção mais simples).
- 01/11: o usuário liberou mexer nas salas de fora feitas pelos agy ("pode mexer"); R8 e R9 seguem na fila.

## Não dá para fazer

- **A logo da Sony:** é marca e dado da Sony (o setor de licença do disco). Não vai no jogo. No console de verdade a
  BIOS já mostra a tela branca da Sony sozinha; no DuckStation aparece com o "inicio rápido" desligado.
