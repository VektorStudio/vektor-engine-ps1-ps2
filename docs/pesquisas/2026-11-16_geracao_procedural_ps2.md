# Geração procedural na engine do PS2: a análise (16/11/2026)

Pedido do usuário (16/11): "tem geração procedural dentro da engine do ps2?" e, depois da resposta, "Ponha análise
profunda diante disso para que nada escape e que seja adicionada e colocada dentro do projeto". Esta é a análise da
regra 1 do `CLAUDE.md` (vale a pena, já existe, modificar o que existe, é ruim, quebra o quê, dificuldade e riscos). Nada
foi implementado: os itens entram na fila (bloco **GP**, `docs/FILA_MEGAPROMPT_2026-11-10.md`) esperando o aval.

## 1. A resposta curta

**Não há geração procedural na engine do PS2.** O console não cria terreno, salas, mapas nem vegetação durante o jogo.
Tudo chega pronto: o terreno vem de uma imagem de altura que o Studio transforma em código C, os objetos vêm da Produção
IA e são postos pelo roteiro Lua em lugares escritos à mão. O que existe de "sorteio" é o `math.random` do Lua com
semente (para a partida gravada e o online repetirem igual) e o granulado da tela.

## 2. Os dois tipos de geração procedural

| Tipo | Onde roda | O que dá | O que custa |
|---|---|---|---|
| **No PC, antes do disco** (no Studio) | Python ou C# na máquina do usuário | O terreno, a distribuição de objetos, as texturas e os sons gerados por regra e semente, revistos e retocados pelo usuário, e gravados no disco como qualquer asset | Nada no console: o jogo recebe dados prontos, medidos pelos gates como hoje |
| **No console, durante o jogo** | C no EE do PS2 | A coisa muda a cada partida ou aparece só quando o jogador chega perto (economiza disco e RAM) | CPU e RAM do EE a cada sala; o resultado precisa caber no orçamento de todo jeito, e o gate precisa provar o FPS de algo que muda |

Para jogos de terror pensados à mão (a regra 10: a filosofia e a lore moldam cada sala), o primeiro tipo é o que serve:
ele acelera o trabalho sem tirar o controle de onde fica cada coisa. O segundo só vale para detalhes que não contam a
história (capim, pedrinhas, folhas) ou para um gênero que dependa disso (o roguelike), e só se o usuário quiser.

## 3. O que já existe (não é refeito)

| O quê | Onde | O que faz | Serve para |
|---|---|---|---|
| Terreno por imagem de altura | `src/Ps1Engine.Core/Ps2/Ps2Terreno.cs` → `engines/ps2/modelo3d/src/terreno.c` e `terreno_ia.c` | Lê `assets/terreno/altura.png` (claro = alto) e a `cor.png` (ou a cor pela altura: grama, terra, pedra), monta a grade de até 65 × 65 vértices (64 × 64 células, 8.192 triângulos) em setores de 8 × 8 células com a caixa de cada um; `Terreno_Altura` põe os pés no triângulo desenhado | O G1 grava a mesma `altura.png`: nada muda na engine |
| Relevo por foto | `Ps2Relevo.cs` + `tools/ia_workers/relevo_depth.py` (Depth-Anything V2 Small, Apache-2.0) | Uma foto ou um desenho vira a `altura.png` | Outra fonte da mesma imagem; o G1 é a fonte por regra |
| Opções do terreno | `Ps2ProjetoInfo`: `TerrenoTamanho` (64 m), `TerrenoAltura` (8 m), `TerrenoLado` (65) | O tamanho, a altura máxima e a grade | O G1 usa as mesmas |
| Tufo de folhagem | `src/Ps1Engine.Core/Scene/Folhagem.cs`, `Ps2Modelagem.cs` | Gera a malha de uma moita ou de um volume de folhas (caixa ou esfera) como objeto do projeto | O G2 espalha esses tufos |
| Texturas por ruído | `tools/modelos_proprios.py` (30/10) | Pixel art de 64 × 64 por ruído com semente fixa (casca, pedra, madeira, capim), até 15 cores, para o PS1; rodar de novo dá os mesmos arquivos | O G5 estende para o PS2 |
| Som de ambiente sintetizado | `src/Ps1Engine.Core/Audio/AmbienteSynth.cs` (item 49j) | Vento, chuva, zumbido, goteira, fogo, água, grilos e caverna feitos por ruído filtrado e senos, em laço sem emenda | Já é geração procedural de som; nada a fazer |
| Objetos postos pelo Lua | `script.c`: `ps2.objeto(nome, x, y, z, giro, escala, colide)`, `objeto_mover`, `objeto_esconder`, `objetos_limpar` | Até 64 objetos por sala; somem na troca de sala | O G3 usaria isto no console |
| Instancing | `ps2.rw_instancias(n, {x, y, z, giro, ...})`, `rw.h` | Um modelo desenhado em até 64 lugares com os mesmos vértices na RAM | O G2 e o G3: muitas cópias pelo preço de uma |
| Paredes, spawns, decals, sprites, partículas | `parede` (48), `spawn` (32, até 8 vivas cada), `decal` (64), `sprite` (64), `particulas` (512) | As peças que o Lua já põe na sala | Limites que o G3 e o G4 teriam de respeitar |
| Sorteio com semente | `Script_Semente`, `FITA_SEMENTE`, `Script_OnlineComecar(semente, ...)` | O `math.random` da partida gravada e do online parte da mesma semente, e a partida repete igual | O G3 e o G4 usariam a mesma semente: o sorteio continua repetível |
| Corte por distância e LOD | `entidades_longe`, `lod.c` (3 níveis: 48 e 16 pixels), a neblina corta setores e objetos (`neblina_cortados`) | O longe não custa | Vale para o que o G2 e o G3 espalharem |
| Salas isoladas | `sala.c` | Cada sala carrega sozinha; a arena da RAM e a VRAM voltam ao zero na troca, sem vazamento | O G3 gera e apaga dentro desse ciclo |
| Navegação | `campo.c` (grade 64 × 64, flow field), `octree.c` (até 1.024 caixas) | Os inimigos desviam das paredes; a colisão pede só as caixas perto | O G4 (salas geradas) teria de alimentar os dois |

## 4. Os limites do PS2 que mandam

- **RAM do EE:** 32 MB; o ELF a partir de `0x00100000`, a arena do nível em `0x015F8000`, a pilha em `0x01FE0000`
  (`mapa.h`). Os modelos da Produção IA somam até `MODELOS_MAX_VERTS` = 30.000 vértices, ~80 bytes cada (~2,4 MB), em até
  `MODELOS_MAX` = 64 modelos (`modelos_ia.h`; `Ps2Orcamento.BytesPorVertice` = 80 com margem de 0,8).
- **Terreno:** 65 × 65 vértices no máximo (`TERR_MAX_LADO`), 8.192 triângulos, setores de 8 × 8 células.
- **VRAM do GS:** 4 MB, com a tela, o Z e as texturas fixas; o resto passa pelo anel (`VRAMTEST`).
- **FPS:** 58 fps ou mais em cada ponto do `PERCURSO`, sem quadro acima de 20 ms (regra 5, `GATES.md` G10; regra 17 e
  `docs/ps2/REGRAS_DO_PS2.md`). Todo módulo novo diz o custo dele (vértices por quadro, qwords do pacote, bytes de VRAM)
  no cabeçalho.

## 5. As opções, uma por uma

### G1. O terreno por regra, no Studio (recomendado)

- **O que é:** um gerador da `assets/terreno/altura.png` por ruído com semente (o fBm: várias camadas de ruído suave
  somadas), com os controles do lugar em vez dos números do ruído: os morros longos, o vale, a estrada que sobe e desce
  devagar com o abaulado no meio e as valetas dos lados, o barranco subindo até o limite do mapa, o chão no nível das
  portas, a altura máxima e a inclinação máxima. A prévia aparece antes de gravar; a mesma semente dá o mesmo terreno; o
  usuário pode retocar a imagem depois (ou começar da foto do Depth-Anything e só somar o detalhe).
- **Benefício para o jogo de PS2:** o terreno de céu aberto sai em segundos, com relevo de lugar real, no lugar de
  desenhar a imagem cinza à mão ou depender de uma foto.
- **Já existe:** todo o caminho depois da imagem (`Ps2Terreno`, `terreno.c`). Falta só quem faz a imagem.
- **Modificar o que existe:** sim, é o jeito certo: o gerador grava a mesma `altura.png`; a engine não muda.
- **É ruim?** Não. O risco é o terreno "de computador", genérico; por isso os controles são os da regra 19 (que hoje é
  do PS1, mas serve de modelo) e a imagem pode ser retocada.
- **Quebra o quê:** nada na engine. Um terreno mais acidentado pode pesar mais no `PERCURSO` (mais setores na tela de
  lado), e o gate mede isso como hoje.
- **Dificuldade:** P a M (o ruído e os controles no Core, a prévia e os botões no Studio do PS2, os testes).
- **Riscos:** nenhum de toolchain, download ou hardware.
- **Prova:** o teste do Core (a mesma semente dá a mesma imagem; a inclinação máxima e a altura respeitadas; as portas no
  nível pedido) e o gate `ps2` com o `PERCURSO` passando por cima do terreno gerado.

### G2. Espalhar objetos e vegetação, no Studio (recomendado)

- **O que é:** escolher um ou mais modelos (o tufo da `Folhagem`, a árvore, a pedra, o poste) e uma área, e o Studio
  espalha as cópias por regra: a densidade, a distância mínima entre elas, a faixa de altura e a inclinação máxima do
  terreno onde podem ficar, longe da estrada e das portas, com o giro e a escala variando, e a semente. Cada cópia já
  sai assentada no chão (`Ps2Terreno.Altura`, o mesmo cálculo dos pés). O resultado vira a lista do `rw_instancias` (as
  cópias de um modelo pelo preço de um) na sala, que o usuário pode mexer depois.
- **Benefício:** a mata, o capinzal, o pedregal e o cemitério cheios de coisas, sem pôr uma por uma.
- **Já existe:** a `Folhagem`, o instancing (`rw_instancias`, até 64 por modelo), o LOD e o corte pela neblina.
- **Modificar o que existe:** sim: o resultado é a mesma chamada que o roteiro já faz.
- **É ruim?** Não, desde que o Studio conte o custo antes (o painel "Números da cena nos consoles" do AS2 e o
  `Ps2Orcamento`) e avise quando passar do orçamento.
- **Quebra o quê:** nada que exista. O que pesa é a quantidade: 64 cópias de uma árvore de 500 triângulos são 32.000
  triângulos se todas estiverem na tela; o LOD e a neblina cortam, e o `PERCURSO` mede.
- **Dificuldade:** M.
- **Riscos:** o FPS (medido no gate), a colisão (cada cópia que colide é uma caixa na octree, que tem 1.024).
- **Prova:** o teste do Core (a mesma semente dá as mesmas posições; nenhuma fora das regras de inclinação e altura;
  todas assentadas) e o gate `ps2` com o `PERCURSO`.

### G3. Detalhe gerado na hora, no console (opcional, depois do G2)

- **O que é:** um módulo C pequeno que, quando um setor do terreno entra na distância da neblina, sorteia pela semente da
  sala os detalhes miúdos dele (capim, pedrinhas, folhas no chão) e os desenha por instancing; quando o setor sai, eles
  somem. A mesma semente dá o mesmo resultado (a fita e o online continuam iguais).
- **Benefício:** o chão cheio em mapas grandes sem gravar cada pedrinha no disco e sem a RAM das listas prontas.
- **Já existe:** o instancing, a semente, os setores do terreno e o corte pela neblina. Falta o módulo.
- **Modificar o que existe:** o `terreno.c` e o desenho dos setores ganham o gancho; o resto é novo.
- **É ruim?** Para os jogos de hoje, o ganho é pequeno: o G2 já resolve com listas prontas, e as salas são pequenas
  (64 m). Vale quando vier o mundo grande (o P14, a grade com streaming, que está no bloco Q).
- **Quebra o quê:** pode pesar o EE no quadro em que o setor entra (o sorteio); tem de ser espalhado por vários quadros,
  como o `campo.c` faz (`CAMPO_PASSO`).
- **Dificuldade:** M a G.
- **Riscos:** o FPS na entrada dos setores; o determinismo (o mesmo setor sorteado igual na ida e na volta).
- **Prova:** um autoteste no console (o mesmo setor dá o mesmo detalhe duas vezes; o custo por quadro medido) e o
  `PERCURSO` a 58 fps.

### G4. Salas e masmorras montadas sozinhas (não recomendado agora)

- **O que é:** o jogo monta as salas e os corredores ligando pedaços prontos (o roguelike), diferente a cada partida.
- **Benefício:** só para um gênero que dependa disso.
- **É ruim para os jogos de hoje?** Sim: o Hollow Creek, o Ponto Morto e o Farol são de terror pensados à mão (a regra
  10: a lore e a filosofia decidem cada sala, as notas, os sustos e as câmeras fixas). Sala sorteada não conta a
  história, e o `PERCURSO` (a regra 5) precisa de salas conhecidas para provar o FPS.
- **Quebra o quê:** as câmeras fixas e de trilho, os sustos por sala, o caderno e o mapa (`caderno_mapa`), o save
  (a sala salva teria de guardar a semente), o robô de QA e o `PERCURSO`.
- **Dificuldade:** G.
- **Recomendação:** fica registrado e parado; volta só se um jogo novo for desse gênero, com a decisão do usuário.

### G5. Texturas por regra para o PS2 (recomendado, pequeno)

- **O que é:** levar o `tools/modelos_proprios.py` para as texturas do PS2: 128 ou 256 de lado, 16 ou 256 cores (PSMT4
  ou PSMT8), emendando nas quatro bordas (a regra 11), com a semente: terra, cascalho, asfalto, musgo, madeira, ferrugem.
- **Benefício:** texturas de chão e de parede próprias, sem pacote de terceiros e sem gastar a placa de vídeo.
- **Já existe:** o gerador do PS1 e a conferência da emenda (a regra 11).
- **É ruim?** Não, desde que a textura siga a linguagem visual do jogo (a regra 10) e passe pela aprovação do usuário
  antes do disco (as regras 6 e 11). Ela é uma fonte a mais, ao lado do NanoBanana, do FLUX e do TRELLIS.2.
- **Quebra o quê:** nada.
- **Dificuldade:** P.
- **Prova:** o teste da emenda (a imagem ao lado dela mesma) e a mesma semente dando a mesma imagem.

## 6. O que vale para todas

- **A semente fica gravada:** em cada coisa gerada, a semente e as opções vão para o projeto. Rodar de novo dá o mesmo
  resultado, e o `MAPA_DO_JOGO.md` (a regra 8) diz o que foi gerado, com qual semente e por qual ferramenta.
- **Nada entra no jogo sem passar pelo orçamento e pelo gate:** o painel do AS2, o `Ps2Orcamento` e o `PERCURSO` (58 fps).
- **O gerado é ponto de partida:** o usuário revê e retoca; nada vai ao disco sem a aprovação dele quando é imagem
  (as regras 6 e 11).
- **Código só pelo Claude Code** (a regra 18) e pelas ferramentas de edição (a regra 22).
- **O PS1:** o G1, o G2 e o G5 servem também para o PS1 (o terreno da regra 19, o `WorldTerrainDef.ValidarRelevo`, os
  objetos da sala). Esta análise é do PS2, como foi pedido; a versão do PS1 é outro item, com a análise própria.

## 7. A ordem proposta

1. **G1** (o terreno por regra) e **G5** (as texturas por regra): pequenos, sem risco, sem mexer na engine.
2. **G2** (espalhar objetos): depende do G1 para assentar no relevo.
3. **G3** (o detalhe na hora): só depois do G2 e quando o mundo grande (o P14, no bloco Q) entrar.
4. **G4** (as salas montadas): parado, sem previsão.

## 8. O que falta o usuário decidir

- Quais itens aprova (G1 a G5).
- A posição na fila (a regra 21): hoje o próximo item é o AS4, depois o resto do P07, o P08, o piloto de PS2 e o bloco
  AG. O piloto de PS2 é a prioridade de 14/11 (a engine congelada até ele rodar no console); o G1, o G2 e o G5 são do
  Studio e do Core e não mexem na engine, então não brigam com o congelamento.
- Se o PS1 ganha a mesma coisa depois.
