# O que existe no código do PS2 e não tem tela no Studio (DS11, 20/11/2026)

O pedido do usuário (20/11): "Tem coisas que foram implementadas dentro do código fonte, mas não foram colocadas
dentro do studio da engine do ps2?"

Resposta: sim. O levantamento foi feito por busca no código, só lendo:
- a API Lua `ps2.*` do `engines/ps2/modelo3d/src/script.c` e do `script_luta.c`;
- as classes de `src/Ps1Engine.Core/Ps2`;
- os comandos do `ps1cli ps2`;
- os campos do `ps2projeto.json` e as opções do `Makefile`.

Cada item foi procurado pelo nome nas telas do Studio (`Views/Ps2*`, `ViewModels/Ps2*` e os painéis que a janela do PS2
usa). O Studio não foi aberto para isto. A primeira linha da tabela foi conferida à mão.

## A falha mais séria (conferida)

- **Corrigido em 20/11 (DS11 a):** o 💿 Gerar a ISO do Studio passou a fazer a ISO de entrega, pelo mesmo código do `ps1cli ps2 entrega` (`src/Ps1Engine.Core/Ps2/Ps2Entrega.cs`). Prova: `tests/Ps2Engine.Tests/Ps2EntregaStudioTests.cs`.
- **Como estava:** o 💿 Gerar a ISO do Studio não fazia a ISO de entrega. O `ps1cli ps2 entrega` fazia.
  - O Studio chama `Ps2Projeto.Compilar(..., disco: true)` sem `entrega: true` (`ViewModels/Ps2ProjetoViewModel.cs`,
    `CompilarAqui`).
  - A regra 27 manda toda ISO de PS2 sair com `ENTREGA=sim`, porque os autotestes do boot travam a VRAM no SCPH-90006.
  - Uma ISO gerada pelo Studio e gravada para o console fica, então, fora da regra.

## Existe no código e não tem tela

| Item | Onde | O que faz | Falta |
|---|---|---|---|
| A ISO de entrega e a pasta do OPL (`DVD/<ID>.<Nome>.iso`, `APPS/`, a versão de teste) | `Core/Ps2/Ps2Opl.cs`, `ps1cli ps2 entrega`/`opl` | O disco pronto para o pendrive, sem os autotestes | Total (ver acima) |
| A abertura em fases (`abertura`, `aberturaSemPular`) | `Core/Ps2/Ps2Abertura.cs`, `Ps2Projeto.cs` | Até 6 telas antes da intro | **Feito em 20/11 (DS11 b)**: 🎬 Diretor → 🎞 Abertura e telas |
| A demonstração (`demonstracao`, segundos) | `Ps2Projeto.cs` (`DEMO_SEGUNDOS`) | O tempo parado no menu até a demonstração | **Feito em 20/11 (DS11 b)**, com o aviso da fita disco/DEMO.BIN e do menu |
| As imagens de `assets/telas` (tela cheia, carregando) | `Core/Ps2/Ps2Imagens.cs` | As imagens do jogo pela IPU | **Feito em 20/11 (DS11 b)**: 📥 Pôr imagem e o tamanho no jogo de cada uma |
| A oclusão de ambiente (`oclusao`) | `Ps2Projeto.cs` | Escurece os cantos na luz do build | **Feito em 20/11 (DS11 c)**: ⚙ Projeto → 🎛 Build avançado |
| O terreno: `terrenoLado`, `terrenoTamanho`, `terrenoAltura`, a praia do gerador | `Ps2Projeto.cs`, `Ps2TerrenoGerador.cs` | O tamanho, a altura e a faixa de praia | **Feito em 20/11 (DS11 c e i)**: o lado, a altura e os vértices no 🎛 Build avançado; a praia no gerador do 🏔 Terreno |
| O PCSX2 com multitap ou rede | `Core/Ps2/Ps2Pcsx2.cs` | Testar 4 controles e o online no emulador | **Feito em 20/11 (DS11 d)**: as caixas 🎮 4 controles e 🌐 Com a rede no ▶ Jogar (valem também para o 🕹 Jogar aqui; começam como o projeto) |
| A ISO de teste com os personagens de outro projeto | `ps1cli ps2 iso-teste` | Leva o jogador e os atores de um projeto | **Feito em 20/11 (DS11 i)**: a lista de projetos ao lado do 💿 Gerar a ISO de teste, no 📡 Console |
| O cartão: formatar, ler e gravar arquivo, ícone | `ps1cli ps2 cartao ...` | Mexe na imagem `.ps2` | **Feito em 20/11 (DS11 e)**: ▶ Testar e lançar → 💾 Cartão de memória (formatar, abrir o do PCSX2, andar nas pastas, pôr e tirar arquivo, criar e apagar com a pergunta, pôr o ps2link). Os ícones de teste do DT-108 ficam no ps1cli (são da prova do gate) |
| O analisador de rede (perda, atraso, banda) | `Core/Ps2/Rede/Ps2RedeAnalisador.cs` | Simula a rede ruim | **Feito em 20/11 (DS11 d)**: 📶 Analisador de rede na 🌐 Rede (os perfis do REDECAOS, o relatório a cada segundo e o CSV) |
| A análise da pilha | `ps1cli pilha --ps2` | Confere se a pilha cabe | **Feito em 20/11 (DS11 i)**: 📚 A pilha do jogo, na aba 📊 Hardware e VRAM |
| As opções `LUZ`, `SOBREPOR`, `ANEL`, `UCAB` do Makefile | `engines/ps2/modelo3d/Makefile` | Half-Lambert, quadro em paralelo, anel de texturas, UCAB | **Feito em 20/11 (DS11 c)**: o `luz`, o `sobrepor` e o `ucab` no `ps2projeto.json` e no 🎛 Build avançado (o make só recebe quando o projeto pede); o `ANEL=forcado` fica fora: existe só para o gate provar o caminho |
| O idioma e a tradução | `script.c` (`idioma_tabela`) | A tabela de tradução do jogo | **Feito em 20/11 (DS11 f)**: 📜 Lógica → 🌐 Idiomas (o `idiomas.json`; o build põe o `ps2.idioma_tabela` no começo do jogo; a engine não mudou). A imitação do Lua do PC (`tools/ps2_lua/validar.lua`) recebia o `idioma_tabela` errado e foi corrigida |
| O console: o cartão e o reiniciar pela rede | `ps1cli ps2 console cartao/reiniciar` | Pelo ps2link | **Feito em 20/11 (DS11 e)**: o 🔄 Reiniciar o console no 📡 Console e o ps2link no cartão pelo 💾 Cartão de memória (o reiniciar ainda não foi provado num console) |
| A conversão do TIM2 (`info`, `png`) | `ps1cli ps2 tm2` | Ler e converter | **Feito em 20/11 (DS11 i)**: 🔍 Ver um TIM2 e 🖼 TIM2 para PNG, no 🗺 Mundo → 🌫 Sprites no mundo |

## A API Lua que só se usa escrevendo o `jogo.lua`

**O que o Studio já gera:**
- a Cena: salas, portas, itens, gatilhos, neblina, lanterna, música, lâmpadas e ambiente;
- os Nós: texto, som, efeitos, diálogo, vibrar e teleportar;
- o Diretor: os créditos;
- as Cinemáticas;
- os Spawns e os Atores;
- os Sprites.

**O que só existe no texto do `jogo.lua`:**
- a câmera do jogo: fixa, trilho, suave, tremor, modo foto;
- a física: `corpo_*`, impacto;
- a água, o mar e as boias;
- o clima e os efeitos de tela: clima, relâmpago, poça, grão, vinheta, gradação, clarão, profundidade, reflexo, decal,
  sombra;
- o terror e a sobrevivência: susto, tensão, fôlego, veneno, diário, caderno;
- o combate e a IA: hitbox, dano, mira, IK, ouvir, visão;
- o morph e o `rw_*` dos modelos;
- o item na pausa;
- o online (`online_*`);
- as cerca de 45 funções de luta do `script_luta.c`.

Nem tudo isto precisa de tela: muita coisa é roteiro e fica bem no `jogo.lua`. A proposta é dar tela ao que é ajuste
de projeto, ou seja, um número ou uma escolha que vale para o jogo inteiro. O resto pode virar blocos no editor de nós,
com o aval do usuário, item por item.

## A ordem proposta

1. A ISO do Studio em modo entrega (a regra 27), com o ID e a pasta do OPL. É uma correção de regra, pequena.
2. A abertura, a demonstração e as imagens de `assets/telas` no 🎬 Diretor.
3. As opções do build (oclusão, LUZ, SOBREPOR, ANEL, UCAB) e o terreno no ⚙ Projeto.
4. O PCSX2 com multitap e rede no ▶ Jogar; o analisador de rede na 🌐 Rede.
5. O cartão e o console pela rede, completos.
6. O idioma do PS2.
7. Os blocos de nós da câmera, do clima, do terror e do combate, um grupo por vez.
   - **Câmera e clima: feito em 20/11 (DS11 g).** 22 blocos no editor de nós (📜 Lógica → 🧩 Nós): a câmera fixa e em trilho por zona, tirar as câmeras, a câmera suave, a parede, o tremor, o modo foto, o clima, o relâmpago e os relâmpagos sozinhos, a poça, tirar as poças, o grão, a vinheta, o brilho, o eco, a gradação, o corte, o clarão e a profundidade de campo. Cada um escreve a chamada que a engine já tem, com os argumentos do `script.c`; a engine não mudou. A imitação do Lua do PC (`tools/ps2_lua/validar.lua`) estava diferente da engine na `poca`, no `brilho`, no `camera_fixa` e no `camera_trilho` e não tinha o `eco`, a `gradacao` e a `profundidade`: acertada.
   - **Terror e combate: feito em 20/11 (DS11 h).** 17 blocos: o susto ao entrar e o susto na área, tirar os sustos, a música de combate perto do inimigo, o fôlego da corrida, envenenar e curar, achar uma nota do caderno, as paredes que tapam a visão dos inimigos, o barulho que eles ouvem, a mira que trava o corpo, o ponto de acerto da entidade, o dano na entidade, o golpe do jogador numa área e os pés no chão da entidade (IK). Também funções que a engine já tinha; a engine não mudou. A imitação do Lua do PC aceitava qualquer coisa no susto, no fôlego, no hitbox, no dano e no acertar e não tinha o mirar e o entidade_ik: acertada.
   - **O que tinha ficado de fora: feito em 20/11 (DS11 i).** O reflexo do objeto, a marca colada na superfície (decal) e tirar as marcas, a direção da luz das sombras e anotar no diário de testes (a imitação do Lua do PC acertada na sombra da luz, no decal e no diário).
   - **A física e o mar: feito em 20/11 (DS11 j).** 13 blocos: o corpo com física (caixa, esfera ou cápsula; o número fica numa variável), empurrar, o material (quique e atrito), pôr no lugar, tirar um e tirar todos, o impacto (sangue, faísca, poeira, respingo, labareda), o lago com ondas e tirar a água, o mar (com a correnteza e o tom), o anel na água e as boias. Funções que a engine já tinha (fisica.c pelo ODE, agua.c); a imitação do Lua do PC não tinha nenhuma delas e ganhou todas pelo script.c.
   - **O morph, a pausa e o online: feito em 20/11 (DS11 k).** 14 blocos (o morph do personagem; o Start pausa e o objeto que gira na pausa; abrir a sala de espera e sair; mandar um evento; mostrar e esconder o item; o modelo 3D do item; as vozes da sala de espera) e 6 eventos (a partida começou, chegou o evento de um tipo ou qualquer um, um jogador mostrou um item, o líder mudou, um jogador falou), com os argumentos que a engine passa. A imitação do Lua do PC não tinha o morph nem o resto do online, nem o `online_item_modo` que a própria aba 🌐 Rede põe no jogo: acertada.
   - Fica só pelo texto do `jogo.lua`: o `rw_*` dos modelos do RenderWare e as funções de luta do `script_luta.c`.

## O que escapou no primeiro levantamento (DS12, 20/11/2026)

Achado no levantamento do PS1 e do PS2 de 20/11 (`docs/STUDIO_LACUNAS_PS1.md`). Nenhuma destas funções aparece no Core
nem no Studio (conferido à mão: o `retangulo`, a `barra` e o `imagem2d`):
- o HUD 2D: `retangulo`, `barra`, `imagem2d`, `camada2d_apagar`, `camada2d_limpar`;
- a paleta do jogador e da entidade (`paleta`, `entidade_paleta`): o editor de personagem cria as variações, mas nada
  escolhe qual vai em cada entidade;
- o lip-sync: `falante`, `boca`;
- o Filme 3D tocado no jogo e o clipe por cima do estado (`filme`, `clipe`);
- mexer no sprite durante o jogo (`sprite_animar`, `_mover`, `_quadro`, `_modo`, `_frente`, `_apagar`);
- o inventário: abrir, limpar, salvar e carregar (só o `inventario_adicionar` é gerado);
- `lugar_bom`, `girar_camera`, `entidades_longe`, `entidade_mover`.

**Feito em 20/11 (FR3):** viraram blocos no editor de nós do PS2 (`CatalogoNos`, com os argumentos do `script.c`): o HUD 2D
(retângulo, barra, imagem de um atlas, apagar uma camada ou todas), a paleta do jogador e a da entidade, quem mexe a
boca (a entidade, o jogador ou ninguém), o Filme 3D tocado no jogador e o parar, o clipe por cima (uma vez ou repetindo;
todo, tronco ou pernas) e o parar, os sprites durante o jogo (quadro, animar, mover, modo, frente, apagar), o inventário
(tirar, esvaziar, gravar e ler do cartão), girar a câmera, a distância das entidades e pôr a entidade no lugar. O
validador do Lua do PC (`tools/ps2_lua/validar.lua`) ganhou as funções que faltavam. Prova: `Ps2NosTests` (todos os
blocos no validador e a ida e volta; `OsBlocosNovosDoFr3ValemNoLuaEVoltamDoTexto`). Ficam fora dos blocos: o `ps2.boca()`
e o `ps2.lugar_bom()`, que só devolvem valores (vão nas expressões); o inventário não tem um "abrir" na API (a tela é a
da pausa).

