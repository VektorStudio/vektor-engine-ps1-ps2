# Auditoria de design do Studio (DS1, 16/11/2026)

O pedido do usuário (16/11): "começar a auditoria", depois de carregar a skill `designed` (a pasta `designed-main`,
licença MIT, instalada em `~/.claude/skills/designed`). É o passo `/designed audit` da skill: **só leitura**. Nenhuma
linha do Studio mudou. A gravação do `designed.md` e do `tokens.json` (DS2) e a troca dos valores soltos no código (DS3)
esperam o aval do usuário.

## O que foi lido e como

- **O alvo:** `src/Ps1Engine.Studio` (Avalonia 11.0.10 com o `FluentTheme`): 215 arquivos `.axaml` e `.cs`, fora `bin`,
  `bin2`, `obj` e `Play`. São 33 arquivos `.axaml` (7.826 linhas); só o `MainWindow.axaml` tem 3.133.
- **O script da skill (`drift.mjs`) não serve aqui:** ele só lê CSS, JS, Swift, Kotlin e Dart, e não abre `.cs` nem
  `.axaml`. O inventário foi feito por dois scripts próprios, de leitura, guardados fora do projeto (a pasta temporária
  da sessão): um conta as cores (`{tm:C ...}`, `"#..."`, `Tema.Papel`, `Brushes.X`, `Color.FromRgb`), os tamanhos de
  fonte, as margens, os raios, as famílias, os pesos e os emojis; o outro calcula o contraste dos pares reais em cada
  tema com a mesma troca de cor do `Temas/Tema.cs` (o papel exato, o papel mais perto até a distância 70, o preto e o
  branco puros ficam como estão).
- **O limite da contagem:** cores montadas em tempo de execução (uma conta, uma cor lida de arquivo) não aparecem. O par
  fundo e texto só é contado quando os dois estão na mesma linha; o texto que herda a cor do pai foi testado sobre o
  `Fundo2` e o `Fundo1`, os fundos da janela.

## O resumo em números

| Medida | Valor |
|---|---|
| Usos de cor | 3.389, de 101 cores distintas |
| Pelos 19 papéis do tema | 3.227 (95,2%) |
| Perto de um papel (seguem o tema pela aproximação) | 87 (2,6%), 52 cores |
| Fixas (não mudam com o tema) | 75 (2,2%), 30 cores; 37 delas são o branco e o preto puros |
| Tamanhos de fonte distintos | 17 (de 8 a 28); o 11 tem 1.060 usos |
| Combinações de margem e espaçamento interno | 144 |
| Raios de canto escritos à mão | 11 valores, 509 usos (251 em `Border`) |
| Peso da fonte | `Bold` 447 vezes, `SemiBold` 5 |
| Emojis nos textos | 181 distintos, em 2.173 linhas |
| Botões | 755; 416 com a cor de fundo escrita no próprio botão |

## O que já está bom (fica)

- **O sistema de temas** (`Temas/Tema.cs`, 07/11): 19 papéis de cor (o clássico é a paleta Catppuccin Mocha), 10
  temas, a troca na hora sem reabrir nada, a marcação `{tm:C 313244}` no XAML, o raio e a fonte por tema e a conta de
  contraste WCAG (`Tema.Contraste`). 95% das cores já passam por ele. É a base do `tokens.json`; não é refeito.
- **Os estilos com classe:** `Button.acao` (257 botões), `TextBlock.dica` (180), `titulo`, `rotulo`, `secao`, `cmd`.
- **A interface que responde** (`App.axaml`, a "interface viva" de 07/11): o botão cresce ao passar o mouse, encolhe ao
  clicar e mantém a cor; a aba escolhida fica marcada com o destaque do tema.

## As inconsistências

| # | O problema | Onde (arquivo:linha) | A correção proposta |
|---|---|---|---|
| I1 | Janelas com a cor escrita direto (`"#313244"`), fora do tema: ficam escuras nos temas claros | `Views/PixelArtWindow.axaml` (10), `Views/CapaWindow.axaml` (8); o 1 do `Views/LaboratorioWindow.axaml:403` era falso alarme (é o texto que mostra o código da cor da neblina) | Trocar por `{tm:C ...}`. **Feito no DS3 (16/11)**, menos o fundo onde a arte aparece, que fica escuro de propósito |
| I2 | Texto branco fixo sobre o `Sup1`: no tema claro fica 1,5 para 1, quase invisível | `MainWindow.axaml:2859`, `:2866`, `:2873` (os "Procurar..."), `Views/LaboratorioWindow.axaml:810` | O texto pelo papel `Texto`. **Feito no DS3 (16/11)** |
| I3 | Linhas de enfeite em branco translúcido (`15FFFFFF`): somem nos temas claros | `MainWindow.axaml:1394`, `:1757`, `:2256` | A cor `Sup2` do tema, com a mesma transparência. **Feito no DS3 (16/11)** |
| I4 | O estilo `Button.acao` copiado em 18 arquivos, com 6 espaçamentos internos (8,4; 8,5; 10,4; 10,5; 10,6; 12,6) e a fonte em 11, 12 ou a padrão; o `TextBlock.dica` também em 18 cópias (a do `Ps2RedePanel` sem o tamanho) | `Views/*.axaml` | Uma cópia só no `App.axaml` |
| I5 | 416 dos 755 botões com a cor de fundo escrita no botão em vez de uma classe (`acao`, `primario`, `perigo`) | quase todos no `MainWindow.axaml` | Classes de botão por papel |
| I6 | O raio do tema (`ControlCornerRadius`: 0 no Terminal, 12 na Aurora) só chega aos controles do Fluent; 251 `Border` têm o raio escrito à mão (4, 6, 8, 3...) e não mudam | `MainWindow.axaml`, `Views/*.axaml` | O raio pelo recurso do tema |
| I7 | A fonte de máquina escrita de 7 jeitos (`Consolas`; `Consolas, monospace`; `Consolas,monospace`; `Consolas, Courier New`...) | 63 lugares | Um recurso `FonteMono` |
| I8 | 17 tamanhos de fonte; os avulsos 9.0, 10.5, 11.5, 15, 17, 22 e 24; texto de 8 e 9 (76 usos), pequeno para ler (12 deles na cor `Mudo`, a pior combinação) | `MainWindow.axaml` e painéis | Uma escala de 6 tamanhos: 10, 11, 13, 16, 20, 28 |
| I9 | `Bold` 447 vezes e `SemiBold` 5: quando quase tudo é negrito, nada se destaca | todos | Negrito só nos títulos e no que pede ação; `SemiBold` nos rótulos |
| I10 | 144 combinações de margem; valores fora de uma grade de 2 (1, 3, 5, 7) | `MainWindow.axaml` | A escala 2, 4, 6, 8, 12, 16, 24 (o 2 e o 6 ficam, porque o Studio é denso) |
| I11 | Cores com nome nos controles desenhados à mão, que não seguem o tema (`Brushes.White`, `Gray`, `Red`, `LimeGreen`, `Gold`) | `CutsceneTimelineControl.cs`, `DopeSheetControl.cs`, `PadView.cs`, `Views/Ps2CinematicasPanel.axaml.cs`, `Views/NosGrafoControl.cs` | Conferir um por um: no `Viewport3DControl` (27 cores) e no `PadView` (as cores dos botões do controle) a cor fixa pode ser de propósito |

## O contraste (norma WCAG, nível AA: 4,5 para 1 no texto normal)

O texto do Studio é de 10 a 12, então vale o 4,5 para 1 (o 3 para 1 só vale do 18,7 em negrito para cima).

| Tema | Pares abaixo de 4,5 | Os piores (o texto sobre o fundo, a razão, quantos lugares) |
|---|---|---|
| Clássico noturno (o padrão) | 12 | `Mudo` sobre `Fundo2`: **3,36** em 84 textos (o mais usado); `Mudo` sobre `Fundo1` 3,59; `Vermelho` sobre `Sup1` 3,94; `Azul` sobre `Sup1` 4,33 |
| Claro suave (latte) | 58 | o texto do botão verde 3,90 (44 botões) e do azul 3,71 (20); `Azul` sobre `Sup0` 3,18 (12); o branco fixo 1,82 |
| Papel antigo | 41 | `Laranja` sobre `Sup1` 2,98; o branco fixo 1,89; `Mudo` 3,83 |
| Branco minimalista | 33 | o branco fixo 1,47; `Verde` sobre `Sup1` 3,40; `Azul` sobre `Sup0` 4,17 (12) |
| Guiado | 32 | o branco fixo 1,56; `Laranja` sobre `Sup1` 3,32 |
| Floresta, Terminal, Aurora, Neon, Alto contraste | 9 a 11 | quase só o `Vermelho` sobre `Sup1` (de 3,61 a 4,39) e as linhas de enfeite |

O que resolve a maior parte: (1) o `Mudo` só em texto de apoio grande, ou clareado no clássico até 4,5; (2) o I2 e o
I3; (3) nos temas claros, o `Azul`, o `Verde` e o `Laranja` um pouco mais escuros quando são texto ou fundo de botão.
A conta de cada par é a do `Tema.Contraste`.

## A "cara de IA" (a lista da skill)

Dos sinais da lista da skill, o Studio tem **um**: **emojis no lugar de ícones**. São 181 emojis em 2.173 linhas
(✖ 553, ✔ 264, ⚠ 117, 💾 81, ➕ 58, 🎬 45, 🗑 45...), nos botões, nas abas e nas mensagens do registro. A cor e o tamanho
deles dependem da fonte de emojis do Windows e não seguem o tema. A troca seria por um conjunto de ícones de traço igual
(desenhados como caminhos no próprio Avalonia, sem pacote novo).

**Isto é decisão do usuário**, não defeito: os emojis ajudam a achar o botão de olho, e a troca mexe em quase toda tela.
Os outros sinais da lista (gradiente roxo, vidro, brilho neon, o mesmo raio em tudo, texto vazio) não aparecem; o tema
Neon tem cores fortes, mas é escolha do usuário na janela Aparência.

## O resumo do produto (rascunho tirado do código; os campos com "?" esperam o usuário)

```
Produto: o Studio, a ferramenta de Windows que monta, testa e grava jogos de PS1 e PS2 com as engines deste projeto.
Tarefa principal: editar um jogo (salas, objetos, personagens, sons, roteiro) e ver o resultado no emulador.
Usuários: ? (hoje, o próprio usuário; o Studio vai ser usado por outras pessoas?)
Plataformas: Windows (Avalonia); a janela do PS1 e a do PS2.
Sensação: técnica, densa, noturna / não: brinquedo, vazia, genérica (? confirmar)
Referências: ? (Blender e Unity aparecem nas ferramentas; há outra que você goste?)
Marca existente: manter e evoluir (os 19 papéis e os 10 temas)
Conteúdo: nomes de sala e de arquivo longos, números de orçamento (linhas, triângulos, KB), registros em texto
Restrições: português do Brasil; tema escuro como padrão; 10 temas escolhíveis; telas densas
Modo proposto: Fluent 2 (a base do Avalonia já é o FluentTheme) com a densidade do Carbon (dados densos, sessões
longas, quem usa sabe o que faz)
Detalhe próprio: ? (proposta: as barras de orçamento do PS1/PS2, que já são a cara do Studio)
```

## O que vem depois (cada passo com o aval)

| # | O passo | O que muda |
|---|---|---|
| DS2 | Com o "sim" ao resumo: gravar o `designed.md` e o `tokens.json` na raiz, a partir dos 19 papéis e da escala proposta | Dois arquivos novos; a skill também acrescenta a seção "Design system" no `CLAUDE.md` e no `AGENTS.md` (só com o aval, porque o `CLAUDE.md` tem as regras 14 a 24 sem commit) |
| DS3 | A migração, arquivo por arquivo, começando pelo I2, I3 e I1 (o que fica ilegível nos temas claros), depois o I4 e o I5 | O código do Studio, com os testes de interface (`Avalonia.Headless`) e o gate; função nova passa pela análise da regra 1 |
| DS4 | Os emojis: manter, ou trocar por ícones | Só se o usuário decidir trocar |
