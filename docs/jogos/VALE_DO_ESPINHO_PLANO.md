# Vale do Espinho (Hollow Creek: The Miller Farmhouse) — o plano do jogo de PS1

Pedido do usuário em 25/10/2026: fazer o jogo do documento `Vale do Espinho - Documento de Design e Biblia Narrativa (3).pdf`
(o texto extraído: [VALE_DO_ESPINHO_GDD.txt](VALE_DO_ESPINHO_GDD.txt)) em 3D, para o PS1, com **permissão total para tudo
dentro do jogo** (sem pedir aval a cada parte), rodando em `/loop` até terminar. No fim: pedir para ele gravar o CD-R e
testar no PS1.

**O projeto:** `projects/ValeDoEspinho` (criado do modelo `casa` do `ps1cli new`). As regras do repositório continuam:
cada etapa termina com o gate (`emulator --project ValeDoEspinho`, a regra do FPS com o percurso) e commit; nada de
inventar valores de hardware; textos do jogo sem acento (a fonte da BIOS).

## Como cada rodada do loop trabalha

1. Ler esta página e achar a 1ª etapa não marcada.
2. Fazer a etapa (ou um pedaço dela que feche com prova), rodar o gate do jogo e commitar (os arquivos do jogo novo
   entram no commit: é o jogo pedido, não um arquivo do usuário).
3. Marcar aqui o que ficou pronto, o número medido e o que foi adaptado.
4. Os agentes agy (Docker) podem fazer partes repetitivas (os textos do roteiro, a revisão), com o prompt completo; o
   resultado é conferido antes de entrar.

## O que o documento pede e como entra na engine

| Do documento | Na engine | Adaptação |
|---|---|---|
| 14 lugares: Z1 estrada, Z2 milharal, C1 corredor, C2 sala, C3 banheiro, C4 despensa, C5 cozinha, C6 escritório, Z3 quintal, Z4 celeiro, S1 escada, S2 câmara, S3 caldeira, S4 rampa | Uma sala por lugar no `rooms.json`, portas entre elas (as da casa sem tela de carregamento onde couber) | O terreno de 120 × 80 m vira as salas Z1–Z4 ligadas por portas; as medidas dos cômodos são as do documento |
| Claire (jogável), Arthur (NPC), Otis (perseguidor), Hannah (corpo) | O jogador, um ator, um inimigo forte, um objeto | Os modelos saem dos personagens prontos/Produção IA, nas alturas do documento |
| Lanterna, pistola 9 mm (36 balas no jogo), kits, chaves, fusível, pé-de-cabra, código 19-74, pasta de Arthur, galão | Itens, interações, portas trancadas por item, o script (`eventos.ps1s`) | O código 19-74 é examinado nos troféus e digitado no gabinete pelo script |
| Otis: 1 tiro no corpo atrasa 4 s, 3 na cabeça derrubam 12 s; o chefe em 3 etapas (válvulas, cabeça, galão) | O inimigo do `combat`/IA e o script | Medido no gate; o que a engine não fizer igual fica escrito aqui |
| Sem HUD, texto em caixas, notas #01–#04, 3 finais, 90 s de fuga | As caixas de texto, as interações, o `game_flow`, o cronômetro do script | As cores das falas por personagem: a fonte da BIOS tem uma cor só (fica o nome antes da fala) |
| Chuva, raio a cada 25 s, neblina a 14 m, poças, milharal | O clima (61), a neblina da sala, as poças | — |

## Etapas

- [x] **E0** O projeto `ValeDoEspinho` (do modelo casa), o título, o `game_flow` (o início, os 3 finais), o build e o gate passando.
- [x] **E1** As 14 salas (o tamanho, o chão, as paredes, as portas e as câmeras de cada uma) e o mundo ligado.
- [x] **E2** Os móveis e os objetos de cada sala (sofá, lareira, mesa, banheira, estantes, freezer, ilha, geladeira, gabinete, troféus, moinho, trator, moedor, caldeira, colunas, válvulas, Ford 78, SUV, espantalho, milho).
- [x] **E3** Os personagens: Claire, Arthur, Otis, Hannah (no celeiro) e Arthur no gancho (S2).
- [x] **E4** Os itens e os puzzles (lanterna, pé-de-cabra + fusível → cozinha, chave de latão → escritório, 19-74 → pistola, chave do porão no moedor, chave da Ford, pasta, munição ×3, kits ×2).
- [x] **E5** O roteiro: os diálogos dos momentos 01–10 e as notas #01–#04 no `eventos.ps1s`, os cortes para tela preta.
- [x] **E6** O Otis: a perseguição nos atos 2 e 3, os tiros (atrasar, derrubar), o chefe da caldeira (as 2 válvulas, a cabeça, o galão) e a fuga de 90 s.
- [x] **EA** (25/10, pedido do usuário: "não quero nada do projeto CasaFechada") A arte e o som próprios do jogo, nada do modelo
  `casa` nem de outro jogo: as texturas pela IA local (`ferramentas/gerar_texturas.py`), as fontes (Nosifer, Courier
  Prime, Silkscreen), os sons de cada vaga pela IA local (o Stable Audio Open) ou pela síntese da engine (as vagas dos
  monstros que não existem aqui ficam sem som), a música pela IA local (o ACE-Step), os ambientes e os sustos de cada
  sala do documento, a abertura (sem os vídeos do modelo), a base dos personagens tirada dos personagens prontos da
  engine (não de uma cena de outro jogo). Os arquivos do modelo saem do projeto.
- [x] **E7** Os 3 finais (A com a pasta e < 60 s, B sem a pasta, C morte/tempo) e os créditos.
- [x] **E8** O clima (chuva, raio a cada 25 s), a neblina, as poças, os sons e a música; o percurso do FPS pelas 14 salas.
- [x] **E9** A revisão final: o jogo do começo ao fim no emulador, o gate completo e a ISO; o pedido ao usuário para gravar o CD-R e testar.

## Registro

(cada rodada escreve aqui o que fez, os números medidos e o que foi adaptado)

### 25/10 — E0 a E4

- **E0:** o projeto do modelo casa, o título "HOLLOW CREEK", a abertura (o condado, outubro de 1997), a lanterna (7 m,
  35°), 30 quadros/s, o final C nas linhas da tela do final. A cena "ABERTURA" (26 s, as falas de Arthur e Claire do
  momento 01, o trovão, o tremor). O FLOWTEST passou a pular a cena que pode ser pulada (como o START), e o gate dá até
  240 s ao roteiro.
- **E1:** as 14 salas com as medidas do documento (`ferramentas/gerar_mundo.py`), 25 portas (a da frente tranca por
  fora: é só uma mensagem), uma câmera por sala, a neblina (4–14 m fora, 3–10 m dentro).
- **E2:** 103 objetos (`ferramentas/dados_salas.py`) e as poças. O quintal é a maior sala: 1.992 triângulos.
- **E3:** o Otis (o "Pessoa estranha" da engine a 1,88 m, a barriga de 0,86 m, a máscara de couro, o avental de sangue;
  192 triângulos; vida 9999, não morre a tiro), em 5 salas, cada um esperando a flag do roteiro (a flag do inimigo é
  nova na engine: o SPAWNTEST prova). Claire (1,64 m, as cores da ficha). Hannah na mesa e Arthur no gancho (caixas).
- **E4:** os itens 1–8 e 10 (a energia), as interações das salas, as portas trancadas (cozinha, escritório, porta dos
  fundos, escotilha, rampa) e o roteiro dos puzzles no `eventos.ps1s`. Na engine: a arma presa a um item e a munição
  contada (`weaponItem`/`ammoItem` no `game_flow.json`; o WEAPONTEST), `dar_item N quantidade`, `curar N`,
  `quando interagir SALA N`, e o build aceita os itens que o script dá.
- **Medido:** o robô de QA passa nas 14 salas (163 pontos, o pior 386 linhas de 526); o pior quadro de jogo 404 linhas;
  a porta sem tela de carregamento: o pior quadro do trabalho 42 linhas.
- **Adaptado:** o código 19-74 é visto nos troféus (uma flag) e o gabinete abre se a Claire viu; os kits curam na hora
  (60 de vida; o inventário 3D com "usar kit" não existe na engine); a arma e a munição não têm tela no Studio ainda (só
  o `game_flow.json`).
- **E5:** o roteiro no `eventos.ps1s`: o milharal (o cheiro, a silhueta do Otis no clarão do raio), a porta da frente que
  bate, a bolsa de Hannah, a emboscada da cozinha (a tela preta, os sons, o Arthur levado: a flag 1 solta o Otis do Ato
  2), a pistola (o susto da porta), Hannah na mesa, a voz na escotilha, a morte do Arthur (a chave da Ford), a entrada
  na caldeira e as notas #01 a #04 (a lareira, a mesa do escritório, o papel do celeiro, a parede do porão).
- **Gate (25/10, 09:40):** `emulator --project ValeDoEspinho` **APROVADO** (310 s): o pior quadro de jogo 411 de 526
  linhas; o robô 162 pontos, 23 interações, 25 portas, 0 falhas, o pior 385; ITEMTEST, VMTEST, TEXFARTEST, FLOWTEST OK.

### 25/10 (tarde) — EA, E7 e E8

- **EA (a arte e o som próprios; o pedido do usuário: "não quero nada do projeto CasaFechada"):**
  - **Texturas:** 12 próprias pela IA local (o FLUX; `ferramentas/gerar_texturas.py`: duas candidatas por textura,
    a escolhida olhando, o miolo da imagem, a emenda nas orgânicas, o tom e a sujeira, 64 x 64 em 8 bits). Saíram as
    22 texturas, as 3 imagens avulsas e a lista do modelo.
  - **Abertura:** a casa dos Miller na tempestade (a IA local e o tratamento: o céu escuro, a chuva riscada, a janela
    acesa, a vinheta), no lugar da cartela da Vektor Engine.
  - **Fontes:** Nosifer (o título), Courier Prime (as mensagens, as notas, os finais), Silkscreen (o menu).
  - **Sons:** 20 efeitos e 4 ambientes pela IA local (o Stable Audio Open; `ferramentas/gerar_sons.py`, com a
    conferência que recusa o som estourado ou mudo); as vagas do cão, do corvo e da aranha sem som; a porta da
    engine, a batida da nossa porta. Sound RAM: 349 de 378 KB.
  - **Músicas:** 8 pela IA local (o ACE-Step; `ferramentas/gerar_musicas.py`, que corta o silêncio do começo e do fim e
    refaz com outra semente a que fica curta), 12 faixas no CD (a música e o ambiente de cada sala).
  - **Sustos:** 10 do documento (o raio a cada 18–32 s fora, os passos pesados na casa, a respiração na despensa,
    o porco, o moedor, as correntes, as gotas).
  - **Base dos personagens:** a Claire e o Otis saem dos personagens prontos da engine (`CharacterPresets`), não
    de uma cena de outro jogo.
  - **Saíram também:** os vídeos, as falas e os objetos de IA do modelo.
  - **Na engine, por causa disto:**
    - o stage do CD tira o que sobrou de um build antigo (29 arquivos iam para o disco);
    - o gerador de efeitos: o ruído do agendador cobrindo de 0 ao máximo (era o RecursionError), o VAE no
      processador (travava na RX 9060 XT) e o pico em 0,95 (o grito estourava);
    - o `instalar_amd.sh` com o `--exclude` certo.
- **E7:** os 3 finais (`otherEndings` no `game_flow.json`; `final N` e `terminar` no script; o ENDINGTEST): A
  "primeira página" (a pasta e menos de 60 s), B "sobrevivente na chuva" (o do roteiro), C "colheita de outubro" (o
  tempo acabou). O texto do final que não cabe na tela rola como os créditos (24 pontos por segundo).
- **E8:** a chuva com vento nas 3 salas de fora (o WEATHERTEST), o raio dos sustos, a neblina (E1), as poças (E2), os
  passos por piso (a madeira, a terra, a pedra, o chão molhado: o piso de cada sala posto no chão). O FPS: o robô de
  QA anda pelas 14 salas, 162 pontos, o pior 386 de 526; o pior quadro de jogo 437.

### 25/10 (fim da tarde) — E9

- **Os controles do documento:** quadrado corre, X examina, círculo a lanterna, R1 mira, R1 + X atira, L2/R2 de lado
  (o mapa do modelo tinha o R2 para mirar e o R1 de lado: a mensagem da pistola dizia o contrário); sem o botão de
  trocar o estilo do HUD (o documento pede o jogo sem HUD). INPUTTEST 27 casos e INPUTPLAY OK.
- **O disco:** `output/game.cue` + `output/game.bin` (142 MB: a faixa de dados e 12 faixas de música). Gates `iso` e
  `material` APROVADOS (ISO9660 válida, o MAIN.EXE certo; nenhuma BIOS nem material da Sony; a área de licença zerada:
  só roda em emulador ou em console desbloqueado).
- **O LEIAME** (`projects/ValeDoEspinho/LEIAME.txt`): como rodar e gravar, os controles, os créditos e o aviso de IA.
- **Gate final:** `emulator --project ValeDoEspinho` APROVADO (pior quadro 437/526; o robô nas 14 salas, 0 falhas).
- **O que fica para o usuário:** gravar o CD-R e testar no console (o teste de verdade, que o emulador não faz).
