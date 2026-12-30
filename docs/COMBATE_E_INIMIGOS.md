# Vida, zonas de perigo e inimigos (DT-75)

**Situação:** ✅ implementado (aval do usuário em 10/10/2026: "zonas de perigo e inimigos simples, incluindo cão monstro, pessoas estranhas, pássaros pretos que voam e atacam e outros que forem úteis").

## Análise (antes de implementar)

| Pergunta | Resposta |
|---|---|
| Vale a pena? | Sim. Sem vida e dano, os clipes "ser atingido" e "morrer" do capítulo 5 nunca tocavam no jogo, e um jogo de ação/terror de PS1 precisa de ameaça. |
| Já existia algo? | `GameSavePayload.health` (o save guardava sempre 100), os gatilhos do Game Director (`scene_triggers_data.c`, globais, sem dano) e os personagens animados. Nada de vida, dano ou inimigo. |
| Modificar o que existe ou criar? | Criar um módulo do jogo (`game_combat.c`) e estender o que já existe: sala (`rooms.json`, `world_rooms.h`), personagem (perfil na raiz) e Viewport (painel da sala). Os gatilhos antigos do Game Director ficaram como estão (são globais, não pertencem às salas). |
| Pode quebrar algo? | O cabeçalho canônico `world_rooms.h` ganhou campos no fim de `RoomDefinition` (o gerador regrava tudo junto). O controle do jogador mudou: antes andava 15 m/s pelo eixo Z do mundo; agora anda para onde olha (capítulo 5). |
| Dificuldade e riscos | G. Risco principal: custo de CPU (cada inimigo são 130–300 triângulos) — medido no emulador, ver abaixo. |

## O que o jogo faz agora

- **Vida do jogador:** cheia = vida do perfil do personagem do jogador (100). Um golpe tira vida, toca "ser atingido" (o jogador não anda nem atira enquanto isso) e dá 1 s sem novo golpe. Vida a zero: toca "morrer"; 2,5 s depois aparece **FIM DE JOGO** e START volta ao título (vida cheia de novo). A barra de vida fica no canto de cima (vermelha; laranja abaixo de 30%) com o número.
- **Save:** a vida vai para o cartão (START+TRIÂNGULO) e volta ao carregar (atalho no jogo ou menu do título).
- **Zonas de perigo:** caixas por sala com dano por segundo e tipo (genérico, fogo, ácido, espinhos, elétrico). Os pés do jogador dentro da caixa tiram vida pelo tempo de vídeo (60 Hz NTSC / 50 Hz PAL); a reação "ser atingido" aparece no máximo uma vez por segundo. Se duas zonas se sobrepõem, vale a pior. O **ácido** também envenena por 4 s, e o golpe de inimigos com veneno no perfil (a aranha: 6 s) também: o veneno tira 2 de vida por segundo sem matar (ver [BARRA_DE_VIDA.md](BARRA_DE_VIDA.md)).
- **Inimigos:** personagens com o papel **Inimigo** colocados na cena de uma sala. No jogo cada um:
  - fica parado até ver o jogador (distância de visão);
  - vira para ele (até 360°/s, sem seno nem cosseno: rotação por passos de 3° e raiz quadrada inteira) e persegue — **corre** longe, **anda** perto;
  - no alcance, toca "atacar"; o golpe acerta no **quadro do golpe** se o jogador ainda estiver perto (dá para fugir); depois espera o intervalo;
  - quem **voa** (corvo) fica na altura de voo e desce até a altura do peito do jogador para atacar; morto, cai até o chão;
  - não sai da caixa da sala e não atravessa outro inimigo.
- **Tiro do jogador:** R2 mira, X atira (um tiro por clipe "atirar", 1/3 s). O tiro sai da altura da arma (1,35 m) na direção em que o jogador olha, até 20 m, e acerta o inimigo mais perto na linha (raio do corpo e altura do corpo do perfil). Cada tiro tira 25: o inimigo toca "ser atingido" ou, sem vida, "morrer" e fica no chão.

## Inimigos prontos (Viewport → Adicionar → 🧍 Personagem pronto)

| Inimigo | Peças / triângulos | Vida | Dano | Andar / correr | Visão / alcance | Golpe |
|---|---|---|---|---|---|---|
| **Cão monstro** — quadrúpede de couro vermelho, espinha de osso, olhos amarelos, mandíbula que abre | 12 / 252 | 50 | 15 | 1,6 / 6 m/s | 12 / 1,3 m | bote: agacha e salta mordendo (quadro 8) |
| **Pessoa estranha** — pele pálida esverdeada, olhos vermelhos, cabeça torta, braços estendidos | 11 / 192 | 75 | 20 | 0,8 / 2,2 m/s | 9 / 1,1 m | ergue os braços e golpeia (quadro 9); cai de cara |
| **Corvo** — pássaro preto, asas em duas partes, bico, olhos vermelhos; **voa** a 2,2 m | 7 / 132 | 25 | 8 | 3 / 6,5 m/s | 14 / 0,9 m | mergulho e bicada (quadro 7); um tiro mata |
| **Aranha gigante** — 8 patas articuladas, presas, marca vermelha no abdômen | 19 / 300 | 100 | 18 | 1,2 / 3,5 m/s | 10 / 1,5 m | empina e dá o bote com as presas (quadro 8) |

Cada um tem **parado, andar, correr, atacar, ser atingido e morrer** (no corvo: parado = pairar, andar/correr = voar). Tudo é editável como os outros personagens: peças (Modo Edição, cores), clipes na linha do tempo (I, Alt+I, Espaço) e o **perfil** no painel "Perfil do personagem" (papel, chão/voo, vida, dano, velocidades, visão, alcance, intervalo, quadro do golpe, altura de voo, raio e altura do corpo), com desfazer. Valores fora da faixa são recusados com o motivo.

## Fluxo no Studio

1. Escolha a sala no Viewport (**Sala:**), adicione o inimigo (Shift+A → Personagem pronto) e posicione/gire (G, R): ele começa olhando para a frente dele (+Z da raiz).
2. Zonas de perigo: no painel **Sala do jogo** → "Zonas de perigo" → **＋ Zona** (na caixa do objeto ativo, ex.: um bloco laranja no chão para o jogador ver o fogo), dano por segundo e tipo. As zonas aparecem como caixas vermelhas.
3. F5: o mundo (zonas e inimigos por sala) vai para `world_rooms_data.c` e os modelos dos inimigos para `characters_data.c` — **sem precisar gravar cada inimigo em `characters/`** (o personagem do jogador continua vindo de lá). Até 8 inimigos por sala; o orçamento da sala conta os triângulos deles.

## Provas

- `tests/Ps1Engine.Tests/EnemyPresetTests.cs` (10 testes): perfil e clipes de cada inimigo, exportação, **nenhuma pose atravessa o chão** (todas as chaves de todos os clipes), trote do cão em pares diagonais, bote para a frente com a boca abrindo (medida no espaço da cabeça), asas do corvo subindo e descendo juntas, mergulho com o bico para baixo, aranha com 8 patas abertas que empina, pessoa estranha de braços estendidos que cai de cara.
- `tests/Ps1Engine.Tests/CombatDataTests.cs` (4 testes): zonas validadas no `rooms.json`, zonas e inimigos no C das salas (só o inimigo, com a direção certa), perfil exportado, limite de 8 inimigos, nome com acento igual nos dois arquivos gerados.
- `ViewportWorldUiTests.HazardZonesAreEditedDrawnAndExported` e `ViewportAnimationUiTests.EnemyPresetsAndProfilePanel` (pela interface).
- **Emulador** (`verify.py emulator`): `LIFETEST OK`, `HAZARDTEST OK tirou=20 em 1 s`, `ENEMYTEST OK inimigo=Cão monstro ataque em 168 quadros vida=85 tiros=2` (viu, chegou, atacou; 2 tiros de 25 matam os 50 de vida) e, já jogando, `ENEMYDRAW OK inimigos=2 ... vida do jogador=84` com a imagem `tools/verify/saida/jogo_quadro_240.png` (cão mordendo o jogador, corvo voando ao lado, barra de vida menor).

## Achados no caminho

- **DT-73 (música de CD falhando às vezes) — causa encontrada e corrigida.** O jogo acha o início da faixa pelo `CdlGetTD`, que devolve só minutos e segundos. Quando o disco cresce e o INDEX 01 da faixa deixa de cair num segundo exato, o jogo começava até 74 setores antes, dentro do pregap (INDEX 00, silêncio, tempo relativo contando para baixo) — por isso falhava conforme o tamanho do disco (`lba=225` e `300` passavam; com o executável maior, falhou em todas). Agora o `cdrom_master.py` põe no pregap o que faltar (até 74 setores além dos 150) para o INDEX 01 cair num segundo exato, e o gate `iso` confere isso.
- **Nomes com acento:** o gerador das salas trocava acentos por `_` e o dos personagens gravava UTF-8 escapado: o "Cão monstro" da sala não achava o modelo. Os dois usam agora a mesma rotina (`CText`).
- **Custo (DT-74):** com o cão e o corvo na tela a CPU chega a **271 de 263 linhas** — o jogo cai para 30 quadros por segundo nessa cena (a animação e o andar continuam no tempo certo). O custo por triângulo é o assunto do DT-74.

## Limitações

- Os inimigos seguem a grade de navegação da sala (`nav.c`: células de 0,5 m com os andares das caixas de piso, o campo
  de busca até o jogador), então contornam paredes e pilares e sobem escadas (provas `NAVFLOORTEST`, `NAV3TEST` e, desde
  11/11, `NAVPILARTEST`: em linha reta ele empaca na coluna, pela grade contorna e chega); ficam presos dentro da caixa da sala.
- Não há colisão do jogador com as paredes nem com os inimigos (o jogador atravessa).
- O tiro não é bloqueado por paredes.
- Inimigos mortos não voltam ao sair e entrar na sala (voltam ao começar ou carregar o jogo).
- Memória: as poses já calculadas dos 5 personagens deixam o `MAIN.EXE` com 473 KB (de 2 MB de RAM) — DT-77.
