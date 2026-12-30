# Auditoria de design da janela do PS2 (DS7, 20/11/2026)

O pedido do usuário (20/11): "Você poliu a interface gráfica do ps1, teria como fazer o mesmo com o do ps2? [...] Poderia
fazer a interface melhor do que a do ps1 studio?" e, depois da resposta, "Sim, auditar já". É uma auditoria **só de
leitura**: nenhuma linha do Studio mudou. As correções e as melhorias esperam o aval, pacote por pacote.

A base é o padrão aprovado no DS2 (`designed.md` e `tokens.json`). A auditoria do DS1 (`docs/AUDITORIA_DESIGN_STUDIO.md`)
olhou o Studio inteiro. As correções dela (DS3, DSU1 a DSU8) mexeram quase só na janela do PS1. Esta auditoria olha o que
ficou para trás na do PS2.

## O que foi lido e como

- **O alvo:** os 36 arquivos `src/Ps1Engine.Studio/Views/Ps2*` (cerca de 7.150 linhas): a janela `Ps2Window` (645
  linhas de XAML, 9 etapas), os painéis em XAML (Cena, Cinemáticas, Diretor, Fontes, Modelagem, Modelos, Rede, Sons,
  Spawns) e os painéis e janelas montados em C# (Controles, Hardware, Jogar, Orçamento, Depurador, Console ao vivo,
  Editor de código, Editor de vídeo, Laboratório, Prévia, Material, Editar malha, Grafo de salas).
- **Como:** buscas no código (as cores, os estilos, os tamanhos de fonte, os raios, as classes do `App.axaml`, as abas),
  comparadas com a janela do PS1 depois do DSU8. O contraste de cada papel de cor nos 10 temas já foi calculado no DS1 e
  vale igual aqui, porque as duas janelas usam os mesmos papéis.
- **O limite:** o programa não foi aberto, e não há fotos. As fotos antes e depois entram em cada pacote de correção, como
  no DS3.

## O que a janela do PS2 já tem (fica)

- **As etapas:** as 9 etapas da janela do PS2 foram o modelo da janela nova do PS1 (DSU8).
- **O que chegou com o PS1:**
  - a troca de tema na hora;
  - a busca (Ctrl+K, pelo `Temas/JanelaViva.cs`);
  - o "● não salvo" e o Ctrl+S (DSU2);
  - os nomes simples (DSU4);
  - o orçamento do hardware em gráficos (`Ps2OrcamentoPanel`, DSU7).
- **As cores:** quase todas passam pelo tema, seja pela marcação `{tm:C ...}`, seja pelo `Tema.Pincel` (que segue o
  tema).
- **A fonte de máquina:** sempre pelo recurso `FonteMono` ou pelo `Tema.FonteMono`. A única exceção é 1 `Consolas`.
- **O texto pequeno:** nenhum texto abaixo de 10 (no PS1 havia 76).

## Os achados

| # | O problema | Onde (arquivo:linha) | A correção proposta |
|---|---|---|---|
| P1 | **As etapas ficam em cima, não na coluna da esquerda.** O PS1 liga a coluna sempre (`JanelaViva.Ligar(..., etapasDeLado: true)`); o PS2 chama sem isso e só põe de lado quando o tema pede. As duas janelas ficam diferentes no mesmo tema | `Views/Ps2Window.axaml.cs:21`; `MainWindow.axaml.cs:351` | Passar `etapasDeLado: true` também no PS2 |
| P2 | **Janelas e caixas com a cor escrita direto (`Color.FromRgb`):** ficam escuras nos temas claros, como a Pixel Art e a Capa ficavam antes do DS3 | `Views/Ps2PreviaWindow.cs:47`, `:69`, `:79`, `:93`; `Views/Ps2ModelosPanel.axaml.cs:264`, `:293` | Trocar pelo `Tema.Pincel(...)` (o fundo onde o modelo aparece pode ficar escuro de propósito, marcado) |
| P3 | **O mapa dos Spawns desenhado com cores fixas** (o fundo, a grade, os eixos, os pontos, o texto branco) | `Views/Ps2SpawnsPanel.axaml.cs:137`–`:187` | O fundo, a grade e o texto pelo tema; as cores dos tipos (npc, chefe, inimigo) pelos papéis Verde, Roxo e Vermelho |
| P4 | **Cores fixas nos controles desenhados:** as faixas das Cinemáticas (o `flash` em branco puro e o texto preto por cima) e os contornos da Cena | `Views/Ps2CinematicasPanel.axaml.cs:162`–`:164`, `:238`; `Views/Ps2CenaPanel.axaml.cs:225`–`:231` | São as cores dos papéis do tema clássico escritas à mão: passar pelo `Tema.Cor(...)`. É o I11 do DS1, que ainda está aberto |
| P5 | **O estilo copiado em 10 arquivos:** `TextBlock`, `TextBlock.dica` e `Button.acao` repetidos em cada painel, com 4 espaçamentos de botão (8,4; 10,5; 10,6; 12,6) e a fonte do botão às vezes 12. A `dica` da Rede não tem tamanho (sai maior que as outras) | `Views/Ps2Window.axaml:19`–`:41`, `Ps2CenaPanel.axaml:10`, `Ps2CinematicasPanel.axaml:11`, `Ps2DiretorPanel.axaml:9`, `Ps2FontesPanel.axaml:10`, `Ps2ModelagemPanel.axaml:9`, `Ps2ModelosPanel.axaml:11`, `Ps2RedePanel.axaml:16`, `Ps2SonsPanel.axaml:10`, `Ps2SpawnsPanel.axaml:11` | Uma cópia só no `App.axaml` (o I4 do DS1); o `TabControl.sub > TabItem` da `Ps2Window.axaml:38` já existe igual no `App.axaml:73` e sai |
| P6 | **Os painéis feitos em C# com a própria fábrica de botão e de texto:** 4 funções `Botao`, 2 `Titulo`/`Bloco`, 2 `Cartao`, cada uma com o seu tamanho e o seu espaçamento | `Ps2DepuradorPanel.cs:74`, `Ps2EditorCodigoPanel.cs:334`, `Ps2EditorVideoPanel.cs:462`, `Ps2LaboratorioWindow.cs:97`–`:117`, `Ps2ControlesPanel.cs:271`, `Ps2HardwarePanel.cs:50`, `Ps2ConsoleAoVivoPanel.cs:40` | Uma fábrica comum que usa as classes do `App.axaml` (`acao`, `dica`, `cartao`) |
| P7 | **A Cena do PS2 sem o que a do PS1 ganhou no DSU8:** nenhum `Border.grupo`, `rotulo`, `cartao`, `menu` ou `larga` em nenhuma tela do PS2 (o PS1 tem 9, 12, 9, 5 e 4). A barra da Cena é uma fila de 45 botões em linhas soltas | `Views/Ps2CenaPanel.axaml:36`–`:105` | A barra em grupos com o nome pequeno, os menus ▾ e o painel do objeto em seções, como no PS1 |
| P8 | **O Diretor do PS2 é uma tela só,** com os créditos e o menu lado a lado. O do PS1 virou abas de verdade (DSU6/DSU8 b). O botão "Gravar os créditos" tem a cor escrita nele | `Views/Ps2DiretorPanel.axaml:34`–`:80`, `:53` | As abas Créditos e Menu e pausa (e as que o PS2 tiver depois); o botão pela classe `primario` |
| P9 | **O Mundo tem 9 sub-abas misturadas:** "Sprites" e "Sprites 2D" lado a lado, o "Editor de vídeo" dentro do Mundo, e o 🎬 em três lugares (Cinemáticas, Filme 3D e a etapa Diretor) | `Views/Ps2Window.axaml:343`–`:410`, `:427` | Arrumar em grupos: Cena, Terreno, Spawns e Grafo no Mundo; Cinemáticas, Filme 3D e Editor de vídeo no Diretor; um nome que diga a diferença entre os dois Sprites. Muda onde as coisas ficam: só com o aval |
| P10 | **O "▶ Testar e lançar" com 8 sub-abas,** a "Rede & Jogo Online" com "&" e o Console junto da Vitrine e dos Manuais | `Views/Ps2Window.axaml:555`–`:629` | Separar o que testa (Jogar, Jogar aqui, Hardware, Console) do que entrega (Disco, Vitrine, Rede, Manuais); o nome "Rede e jogo online" |
| P11 | **O tamanho da fonte da etapa escrito em cada aba** (`FontSize="13"` nas 9 etapas) em vez de no estilo | `Views/Ps2Window.axaml:72`, `:185`, `:189`, `:193`, `:343`, `:427`, `:431`, `:520`, `:555` | No estilo `TabControl.lateral > TabItem` do `App.axaml`, o mesmo do PS1 |
| P12 | **Negrito demais:** 67 `Bold` e 4 `SemiBold` (o I9 do DS1) | `Views/Ps2*` | Negrito só nos títulos e no que pede ação |

## As melhorias em pacotes

| Pacote | O quê | Tempo | Risco |
|---|---|---|---|
| **A. Igual ao PS1** | P1 a P6, P11 e P12: as etapas de lado, as cores pelo tema nas janelas e nos desenhos, o estilo num lugar só, a fábrica comum dos painéis em C#. Nada muda de lugar | 4 a 6 h | Baixo: só a aparência. Os testes de interface do PS2 (`tests/Ps2Engine.Tests`, como o `Ps2JanelaVivaTests`) e o gate `dotnet`; fotos antes e depois num tema claro e num escuro |
| **B. A Cena e o Diretor** | P7 e P8: a barra da Cena em grupos com menus, o painel do objeto em seções, o Diretor em abas | 4 a 6 h | Médio: a Cena é a tela mais usada; os botões ficam com os mesmos nomes no código, para os testes acharem |
| **C. A arrumação das abas** | P9 e P10: as sub-abas do Mundo e do Testar e lançar em grupos, cada uma no lugar da etapa | 2 a 4 h | Médio: muda onde as coisas ficam. A busca (Ctrl+K) acha tudo no lugar novo |
| **D. Melhor que o PS1** | Propostas, cada uma com o seu aval (regra 1), descritas abaixo | 1 a 2 dias | Médio. O que der certo volta para o PS1 depois, para as duas janelas seguirem um padrão só |

### O pacote D: as propostas para ir além do PS1

1. **A tela do projeto com o que falta para a ISO:** ao abrir, uma lista curta do que o disco ainda não tem, cada linha
   com o botão que leva à aba certa. Por exemplo: o jogo sem a tabela `PERCURSO` (regra 5), o ID do disco vazio
   (regra 27), um modelo acima do orçamento, a rodada de FPS não feita. Hoje isso só aparece ao compilar.
2. **O caminho guiado do projeto vazio até o disco:** as 9 etapas com um sinal de feito, falta ou aviso ao lado do nome.
   O sinal é calculado do projeto, não marcado à mão.
3. **O console de teste na etapa Testar e lançar:** o estado do SCPH-90006 pela Central PRDS (a rede, o pendrive, o
   último teste e o FPS medido nele), para o "testado no console" da regra 24 estar à vista.
4. **O FPS do último percurso** (regra 5: 58 fps ou mais, sem quadro acima de 20 ms) na barra de baixo, com a data da
   medida, em vez de só no registro.

## O que foi feito (20/11/2026, a limpeza de 2 a 3 h)

O usuário pediu a limpeza em 2 a 3 horas, em vez dos pacotes de dias. Também pediu que a coluna das etapas do PS1 fosse
consertada antes de ir para o PS2: "está feio, mal colocado, minusculo em comparação com a tela maximizada!".

- **A coluna das etapas** foi refeita no estilo `TabControl.lateral` do `App.axaml`, o mesmo nas duas janelas:
  - um painel de 248 px com fundo, a linha que separa do conteúdo e o título "ETAPAS DO JOGO";
  - etapas de 16 px de letra e 50 px de altura;
  - a escolhida com fundo e a barra do destaque.
- **P1:** a janela do PS2 liga a coluna sempre (`Ps2Window.axaml.cs`).
- **P11:** saiu o `FontSize="13"` escrito em cada etapa, nas duas janelas. Ele tapava o estilo.
- **P5:** o `TextBlock.dica`, o `TextBlock.secao` e o `Button.acao` estão agora no `App.axaml`.
  - As cópias da `Ps2Window.axaml` e dos 9 painéis saíram.
  - Cada painel ficou só com o que é dele: os números da Cena e das Cinemáticas, o espaço entre os botões do Diretor, os
    botões largos dos Modelos.
  - O texto comum da janela (`TextBlock:not(.dica):not(.secao)`) não tapa mais a cor da dica.
- **P2 e P3:** passaram a seguir o tema:
  - o fundo e os textos da Prévia;
  - o aviso do esqueleto nos Modelos;
  - o mapa dos Spawns (o fundo, a grade, os eixos, os textos e as cores de cada tipo).

  O fundo da vista 3D e o da textura na Prévia ficam escuros de propósito, com um comentário no código.
- **I7:** o `FontFamily="Consolas"` do campo do ID do disco (GID3) passou a usar o `FonteMono`.
- **Ficam como estão:**
  - P4: as faixas das Cinemáticas e as caixas da Cena são desenhadas sobre fundo escuro, de propósito.
- **Ficam para depois:**
  - P6 a P10 e P12;
  - o pacote D.

## A ordem sugerida

A → B → C, um commit por pacote com o gate e as fotos. Depois o D, proposta por proposta. A pausa do PS2 foi liberada
pelo usuário só para este item (a interface do Studio, não a engine).
