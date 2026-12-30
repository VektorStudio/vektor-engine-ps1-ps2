# O design do Studio

> **Para agentes de IA e quem programa.** Este arquivo é a fonte de verdade de toda a interface do Studio
> (`src/Ps1Engine.Studio`, as janelas do PS1 e do PS2). Leia inteiro antes de criar ou mudar uma tela, um componente,
> um estilo ou um texto da interface. Não invente cor, fonte, tamanho ou padrão fora dele. Os valores para máquina estão
> no `tokens.json`, ao lado. Se uma mudança precisar de algo novo, atualize este arquivo e o `tokens.json` primeiro, e
> depois construa. Vale só para o Studio: o visual dos jogos (salas, personagens, menus no console) segue as regras do
> `CLAUDE.md` e a filosofia de cada jogo.

Versão: 1.0
Atualizado: 2026-11-16
Modo: Fluent 2 com a densidade do Carbon, porque o Studio já roda sobre o `FluentTheme` do Avalonia e é uma ferramenta
densa, de sessões longas, para quem sabe o que está fazendo.

**Estado:** escrito a partir da auditoria (DS1, `docs/AUDITORIA_DESIGN_STUDIO.md`). O código ainda não segue tudo; a
migração é o DS3 da fila (`docs/FILA_MEGAPROMPT_2026-11-10.md`). Até lá, o código novo já segue este arquivo.

## 1. O resumo

- **Produto:** o Studio, a ferramenta de Windows que monta, testa e grava jogos de PS1 e PS2 com as engines deste
  projeto.
- **Tarefa principal:** editar um jogo (salas, objetos, personagens, sons, roteiro) e ver o resultado no emulador.
- **Usuários:** o próprio autor do projeto, em sessões longas, à noite e de dia.
- **Plataformas:** Windows (Avalonia 11); a janela do PS1 e a do PS2.
- **Sensação:** técnica, densa, noturna. **Não:** brinquedo, vazia, genérica.
- **Referências:** Blender e Unity (as ferramentas de 3D e de jogo que o Studio imita nas abas de modelagem e de cena).
- **Marca existente:** manter e evoluir: os 19 papéis de cor e os 10 temas do `Temas/Tema.cs`.
- **Detalhe próprio:** as barras de orçamento do PS1 e do PS2 (linhas do quadro, triângulos, KB de memória), o que
  nenhuma ferramenta genérica tem.

## 2. A marca

### A cor

O Studio não tem uma escala de 50 a 950: tem **19 papéis**, e cada um dos **10 temas** dá uma cor para cada papel. O
tema clássico é a paleta Catppuccin Mocha. A troca de tema é na hora, pelo `Tema.Pincel`.

| Papel | Clássico | Uso |
|---|---|---|
| `Fundo0` | `#11111B` | O fundo mais fundo; também o texto sobre botão colorido |
| `Fundo1` | `#181825` | O fundo das barras e dos painéis laterais |
| `Fundo2` | `#1E1E2E` | O fundo da janela |
| `Sup0` | `#313244` | A superfície: botão comum, campo, cartão |
| `Sup1` | `#45475A` | A superfície acima: passar o mouse, borda forte |
| `Sup2` | `#585B70` | A borda e o separador |
| `Mudo` | `#6C7086` | O desativado e a borda suave. **Nunca texto** |
| `Texto3` | `#A6ADC8` | O texto de apoio (dica, rótulo) |
| `Texto2` | `#BAC2DE` | O texto secundário |
| `Texto` | `#CDD6F4` | O texto principal |
| `Azul` | `#89B4FA` | O destaque do tema: a ação principal, a aba escolhida, o foco |
| `Verde` | `#A6E3A1` | Certo, pronto, salvar |
| `Vermelho` | `#F38BA8` | Erro, apagar |
| `Amarelo` | `#F9E2AF` | Aviso |
| `Laranja` | `#FAB387` | Atenção, orçamento perto do limite |
| `Roxo` | `#CBA6F7` | O PS2 e o que é avançado |
| `Ceu` | `#89DCEB` | Informação |
| `Turquesa` | `#94E2D5` | Som e música |
| `Rosa` | `#F5C2E7` | Títulos de seção |

Os temas: Clássico noturno (o padrão), Branco minimalista, Guiado, Claro suave, Papel antigo, Neon de fliperama, Aurora,
Terminal âmbar, Floresta e Alto contraste. As cores de cada um estão no `tokens.json` (`theme`), e o raio, a fonte e as
abas de lado de cada um em `themeMeta`.

**As regras da cor:**

- Toda cor da interface vem de um papel: no XAML, `{tm:C 313244}`; no C#, `Tema.Pincel(Tema.Sup0)` ou
  `Tema.Pincel("#313244")` com a cor clássica do papel (o jeito que o código já usa). Nada de
  `"#313244"` direto, `Brushes.White` ou `Color.Parse` numa tela: não acompanham o tema.
- O texto de apoio é `Texto3`, não `Mudo`.
- Sobre `Sup1` só vai texto `Texto`; o acento como texto fica sobre `Fundo1`, `Fundo2` ou `Sup0`.
- O texto de um botão colorido (fundo `Verde`, `Azul`...) é `Fundo0`.
- A cor nunca diz sozinha o estado: vai junto com o texto ou o ícone ("Erro: ..." em vermelho, não só o vermelho).
- **A exceção:** o que é desenho e não interface (a vista 3D, o controle desenhado do `PadView`, as cores dos ossos e
  dos eixos) pode ter cor fixa, com o motivo num comentário.

**Os ajustes do DS2 (16/11):** para todos os pares passarem, 22 cores dos temas claros ficaram um pouco mais escuras
(só a luz, o mesmo matiz). O clássico e os temas escuros não mudaram. O `Tema.cs` recebe estes valores no DS3.

| Tema | Papel: antes para depois |
|---|---|
| Branco minimalista | Azul `#2563EB` para `#1F5CE4`; Verde `#15803D` para `#037836`; Laranja `#C2410C` para `#BB3A00`; Ceu `#0E7490` para `#06718D`; Turquesa `#0F766E` para `#07736B` |
| Guiado | Laranja `#C2410C` para `#B93900`; Turquesa `#0F766E` para `#07736B` |
| Claro suave | Texto3 `#5C5F77` para `#555870`; Azul `#1E66F5` para `#004BD9`; Verde `#2F7D1F` para `#166800`; Vermelho `#C8102F` para `#B60020`; Amarelo `#8A5A00` para `#7E4F00`; Laranja `#C84A00` para `#A72900`; Roxo `#7A2BD6` para `#7727D3`; Ceu `#04708F` para `#006180`; Turquesa `#0F7670` para `#00645F`; Rosa `#B5309A` para `#A11687` |
| Papel antigo | Verde `#4F6B1E` para `#476213`; Amarelo `#7A5A00` para `#745400`; Laranja `#A94C10` para `#983D00`; Ceu `#2F6775` para `#27606E`; Turquesa `#2F6F62` para `#226357` |

### A tipografia

| Papel | Família | De onde | Reserva | Por quê |
|---|---|---|---|---|
| Corpo | Segoe UI | A do Windows (o padrão do Avalonia) | `system-ui`, sans-serif | Já é a do Studio; nítida em tamanho pequeno |
| Mono | Consolas | A do Windows | Cascadia Mono, Courier New, monospace | Código, registro e números de orçamento alinhados |

O tema Papel antigo troca o corpo por Georgia; o Terminal âmbar, por Consolas. A fonte mono é **um recurso só**
(`FonteMono`), em vez dos 7 jeitos de escrever "Consolas" de hoje.

| Nome | Tamanho | Altura da linha | Peso | Uso |
|---|---|---|---|---|
| `display` | 28 | 1,15 | Bold | A tela de início |
| `headline` | 16 | 1,25 | Bold | Título de janela e de aba grande |
| `title` | 13 | 1,3 | Bold | Título de grupo (a classe `titulo`) |
| `label` | 11 | 1,3 | SemiBold | Rótulo de campo, botão |
| `body` | 11 | 1,4 | Normal | O texto de quase tudo |
| `caption` | 10 | 1,3 | Normal | Nota miúda, rodapé de painel |

Nada abaixo de 10. O negrito é só para `display`, `headline` e `title`; o resto é normal ou SemiBold.

### Os ícones

Hoje são emojis (181 diferentes). **Fica para o DS4, a decisão do usuário:** manter, ou trocar por um conjunto de
ícones de traço igual, desenhados como caminho no próprio Avalonia (sem pacote novo), no tamanho 16 e na cor do papel.
Até lá, o emoji de cada ação é sempre o mesmo (o 💾 é salvar, o 🗑 é apagar...) e não se criam emojis novos para ações
que já têm um.

### Imagens

As imagens do Studio são as do próprio jogo: fotos da tela (regra 20, nítidas, 3x3), miniaturas de textura e de modelo.
Não há ilustração decorativa.

### Logo e ícone

O executável da raiz é `PS1VektorStudio.exe` e `PS2VektorStudio.exe` (o nome Vektor Engine, 22/11/2026, pedido do usuário); o ícone segue como está. Mudança, só com o usuário.

### A voz

- **Direta, não formal:** "Salvar a sala", não "Efetuar o salvamento".
- **Concreta, não vaga:** "526 linhas de 526", não "orçamento quase cheio".
- **O erro diz o que fazer:** "A sala 3 não tem terreno. Abra a aba Terreno e desenhe o relevo."

Sempre em português do Brasil (regra 12). Botão começa com verbo. Sem travessão nos textos da interface.

## 3. Os valores

- **Espaçamento:** 0, 2, 4, 6, 8, 12, 16, 24, 32. O 2 e o 6 ficam porque o Studio é denso. Dentro de um grupo, no
  máximo a metade do espaço entre grupos.
- **Raio:** `controle` é o raio do tema (clássico 4, Terminal 0, Aurora 12); `painel` é o raio do tema mais 2;
  `janela`, mais 4. No tema reto, os três são 0. Pelo recurso do tema, nunca escrito à mão.
- **Borda:** 1 normal; 1,5 ao passar o mouse; 2 ao clicar. A cor é `Sup2`, e o foco é `Azul`.
- **Profundidade:** por borda e pela troca de superfície (`Fundo2`, `Sup0`, `Sup1`), sem sombra. A janela flutuante
  pode ter uma sombra neutra suave.
- **Movimento:** 100 ms no botão (cresce para 1,025 ao passar o mouse, encolhe para 0,95 ao clicar); 180 ms para o aviso
  flutuante aparecer e 220 ms para sumir. Curto, perto, sem quique.
- **Animações proibidas:** quique, elástico, tremer, tudo entrando com fade ao abrir a aba.
- **Tamanho da janela:** a janela do Studio é de computador: abre com 1340 por 820, e o mínimo é 1024 por 700
  (`MainWindow.axaml`). Toda tela nova cabe no mínimo.

## 4. A navegação

- **A janela do PS1** (`MainWindow`) e **a do PS2** (`Ps2Window`), separadas: nada de misturar as duas.
- **As etapas** (as 7 do PS1 e as 9 do PS2) ficam sempre na coluna da esquerda (`TabControl.lateral` no `App.axaml`):
  um painel de 248 px com o fundo `Fundo1`, a linha `Sup0` que separa do conteúdo e o título "ETAPAS DO JOGO"; cada
  etapa com 16 px de letra e 50 px de altura; a escolhida em `Azul` e SemiBold, com o fundo `Sup0`. As sub-abas ficam em
  cima, menores. As outras janelas com abas seguem o tema (em cima, ou de lado no tema Guiado ou na escolha da Aparência).
- **As janelas à parte** (Aparência, Laboratório, Pixel Art, Capa, Editor de Som, Saves...) abrem por cima e seguem o
  mesmo tema.

## 5. Os componentes

| Componente | Variantes | Estados | Notas |
|---|---|---|---|
| Botão | `acao` (comum, `Sup0` + `Texto`), `primario` (`Azul` + `Fundo0`), `sucesso` (`Verde`), `perigo` (`Vermelho`), `cmd` (de barra, menor) | normal, mouse em cima, clicado, desativado (opacidade 0,45) | Um estilo de cada, no `App.axaml`; nenhuma cor escrita no botão |
| Campo | texto, número, lista | normal, foco (`Azul`), erro (`Vermelho` + texto) | O do Fluent, com o raio `controle` |
| Texto | `titulo`, `secao`, `rotulo`, `dica` | | Um estilo de cada, no `App.axaml` |
| Painel e cartão | `Border` com `Sup0` ou `Fundo1` | | Raio `painel`, borda `Sup2` |
| Barra de orçamento | `Verde` dentro do limite, `Laranja` perto dele, `Vermelho` acima (as faixas ainda não estão no código: o DS3 as define junto com as regras do orçamento de cada console) | | O detalhe próprio do Studio; sempre com o número ao lado ("510 de 526 linhas") |
| Aviso flutuante | certo, aviso, erro | | Some sozinho; o erro fica até ser fechado |
| Registro (log) | | | Fonte mono, `caption` ou `body` |

## 6. As telas principais

| Tela | Para quê | Componentes | Vazio, carregando, erro |
|---|---|---|---|
| Início | Abrir ou criar um projeto | Lista de projetos, botões | Sem projeto: o botão "Criar projeto" no centro |
| Salas e cena | Montar a sala | Vista 3D, lista de objetos, inspetor, orçamento | Sala vazia: a dica de como pôr o primeiro objeto |
| Build e jogar | Compilar e rodar no emulador | Botões, registro, orçamento | O erro do compilador no registro, em vermelho e com a linha |
| Laboratório | As provas do silício | Abas, resultados | Cada prova diz o que mediu |

## 7. A plataforma

- Avalonia 11.0.10 com o `FluentTheme`; o tema escuro ou claro vem do `Tema.Aplicar` (`RequestedThemeVariant`).
- O destaque do Fluent (`SystemAccentColor`) é o `Azul` do tema; o raio do Fluent (`ControlCornerRadius`) é o raio do
  tema.
- As cores ficam no `Temas/Tema.cs`; os estilos comuns, no `App.axaml`.

## 8. A acessibilidade

- **Meta:** WCAG 2.2 AA. Texto com contraste de 4,5 para 1 ou mais; borda e desativado, 3 para 1.
- **A prova:** o `contrast.mjs` da skill `designed` conferiu, em 16/11/2026, os 510 pares do `tokens.json` (51 por
  tema, nos 10 temas): todos passam.
- **O tema Alto contraste** fica para quem precisa ler com mais facilidade.
- **Teclado:** toda ação alcançável pelo teclado, e o foco sempre visível (a borda `Azul`).

## 9. A língua

Português do Brasil (regra 12). Não há direita para a esquerda. O texto em inglês só nos nomes técnicos (GTE, VRAM,
VU1, DMA).

## 10. O que não fazer

- Cor fora dos papéis (ver as regras da cor).
- Texto em `Mudo`; texto abaixo de 10; negrito no corpo do texto.
- Estilo copiado em cada arquivo: o estilo comum mora no `App.axaml`.
- Raio escrito à mão.
- Travessão nos textos da interface; emoji novo para uma ação que já tem o seu.
- Os sinais de "cara de IA": gradiente roxo e azul, vidro em cima do conteúdo, brilho neon, bolhas de enfeite, texto
  vazio ("Desbloqueie o poder de...").
- Misturar o PS1 e o PS2 na mesma tela.

## 11. As mudanças

| Data | Mudança | Por quê |
|---|---|---|
| 2026-11-16 | Criado a partir da auditoria (DS1) e do resumo aprovado pelo usuário | O DS2 da fila; os 22 ajustes de tom nos temas claros para o contraste |
| 2026-11-20 | A coluna das etapas refeita e sempre de lado nas duas janelas; o `dica`, a `secao` e o `acao` no `App.axaml` | O DS7; o usuário achou a coluna do PS1 "feia, mal colocada, minúscula" na tela maximizada |
