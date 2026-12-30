# Análise de usabilidade do Studio (DS5, 16/11/2026)

O pedido do usuário (16/11): "Poderia fazer uma analise de tudo da interface e do studio e propor melhorias e perguntar
se quero implementar? Me informe quanto tempo levará!". Só leitura: nada do Studio mudou por causa desta análise. A
parte das cores, fontes e contraste está na `docs/AUDITORIA_DESIGN_STUDIO.md` (DS1) e não se repete aqui.

**Como foi feita:** um agente leu o código das duas janelas (`src/Ps1Engine.Studio/MainWindow.axaml` e os
`MainWindow.*.cs`; `Views/Ps2Window.axaml`), as janelas à parte e a busca (`Temas/JanelaViva.cs`). O programa não foi
aberto: o que se diz do layout vem do código. **Conferido à mão no código antes de ir para o usuário:** o apagar sem
perguntar (`MainWindow.Malhas.cs`, `OnContextDeleteAssetClick`: `Directory.Delete(..., true)`), os atalhos que o menu
mostra e não existem (nenhum `KeyBinding` no `MainWindow.axaml`), o campo "Diretório de Destino" que nenhum código lê
(`ModalNewProjectPathBox`) e o texto "8 Passos" do Pipeline (o build tem 5).

## O resumo

1. A janela do PS1 tem **25 abas soltas** no mesmo nível, sem a ordem do trabalho. A do PS2 já segue as etapas
   (Projeto, Modelos, Mundo, Som, Lógica, Testar) e é o modelo.
2. O **Game Director** do PS1 usa botões que escondem e mostram painéis, não abas: a busca (Ctrl+K) acha o que está lá
   dentro, mas não consegue abrir.
3. Há **controles que enganam**: o campo de pasta ignorado, o "Renomear" que só escreve no registro, o painel "Código C"
   com um texto fixo, os controles de Propriedades que não mexem no jogo, o "8 Passos" para 5 passos.
4. **O trabalho fica desprotegido:** apagar pasta, arquivo ou sala não pergunta; fechar sempre diz "alterações não
   salvas", mesmo sem mudança; o Ctrl+S, o Ctrl+N e o Ctrl+O do menu não funcionam.
5. **O que dá identidade** ao Studio (o orçamento de polígonos, a telemetria em linhas, o orçamento da sala) está
   espalhado em três formatos.

## A navegação de hoje

**PS1:** 25 abas principais (Viewport 3D, Jogar, Depurador, Produção IA, Editor de personagem, Sprites, Sons, Vídeos,
Vitrine, Filme 3D, Músicas, Compositor, Editor de vídeo, Fontes e títulos, Scripts, IA, Nós, Controles, Grafo de Salas,
Editor C/C++, Ateliê de Ativos, Visualizador VRAM, Pipeline & ISO Master, Logs & Diagnóstico, Game Director). O Game
Director tem 6 módulos por botão, com sub-painéis; até 4 níveis. Na barra de cima: Salvar, Desfazer, Refazer, o
emulador, 4 botões de Laboratório (a mesma janela) e o Director.

**PS2:** 9 abas por etapa (Projeto, Fontes, Controles, Modelos 3D, Mundo, Diretor, Som, Lógica, Testar e lançar), 2
níveis.

## Os achados

### Navegação

| # | O problema | A melhoria |
|---|---|---|
| N1 | 25 abas soltas no PS1, sem a ordem do trabalho | Agrupar em 7 etapas, como o PS2 |
| N2 | O Game Director feito de botões; a busca não abre o que está lá | Abas de verdade |
| N3 | A mesma função em vários lugares (fontes, vídeo, som, modelo, cartão, hardware) | Um lugar por função |
| N4 | Nomes técnicos ou em inglês ("File", "Edit", "Pipeline & ISO Master", "Salvar Cache", "SNU / SPU") | Nomes simples em português |
| N5 | "IA" e "Produção IA" lado a lado, coisas diferentes | "Comportamento (IA)" e "Criar com IA" |
| N6 | 4 botões de Laboratório que abrem a mesma janela | Um botão; F7 a F10 ficam |
| N7 | No menu Configurações, 3 itens que parecem clicáveis e não fazem nada | Ir para a janela Sobre |

### Os fluxos

| Fluxo | Onde se perde |
|---|---|
| Criar projeto | Dois formulários diferentes (o Início e o File › Novo); o campo de pasta ignorado; sem o último projeto, o Studio cria "MeuJogoPS1" sem avisar |
| Montar sala e pôr objeto | 40 botões em duas linhas na barra do Viewport; o painel da direita com cerca de 12 seções numa rolagem só; sala nova em outra aba (Grafo de Salas) |
| Compilar e jogar | 5 jeitos de rodar; o progresso do build só aparece na aba Pipeline |
| Gravar o disco | O disco final só existe no terminal (`ps1cli`), não no Studio do PS1; no PS2 é direto |

### Retorno e proteção

| # | O problema | A melhoria |
|---|---|---|
| R1 | Apagar pasta ou arquivo no painel Arquivos sem perguntar | Perguntar, dizer o que vai sumir e mandar para a Lixeira |
| R2 | Apagar sala sem perguntar e sem desfazer | Perguntar ou permitir desfazer |
| R3 | "Renomear" que não renomeia | Fazer de verdade ou tirar |
| R4 | Fechar sempre diz "não salvo" | Perguntar só quando houver mudança, como o PS2 |
| R5 | Ctrl+S, Ctrl+N e Ctrl+O do menu não funcionam | Ligar os atalhos nas duas janelas |
| R6 | O "Salvar" grava só o editor de código; o painel Propriedades e a pilha dele não mexem no jogo | Salvar tudo; tirar o painel |
| R7 | O erro do build diz só "falhou no passo 4" | Mostrar a primeira linha do erro e um botão para o registro |
| R8 | O aviso de erro some em 7 s | Ficar até ser fechado (`designed.md`) |
| R9 | O painel "Código C" com um texto fixo, nunca atualizado | Tirar (o Editor C já existe) |

### Peso das telas

| # | O problema | A melhoria |
|---|---|---|
| D1 | 40 botões iguais na barra do Viewport | Três grupos: ferramentas, "Exibir ▾", "Sala ▾" |
| D2 | 9 botões coloridos na barra de cima; nada se destaca | Só "Jogar (F5)" em destaque |
| D3 | O painel da direita com cerca de 12 seções | Seções que abrem e fecham, só as do objeto escolhido |
| D4 | A faixa de 7 gráficos sempre aberta, com "—" sem jogo | Fechar sem jogo, abrir com o emulador |
| D5 | O Ateliê de Ativos repete o Viewport e a aba Sons | Juntar ou tirar |
| D6 | "1. Gerar Pastas & Assets" tenta criar outro projeto; "Baixar / Checar" não baixa nada | Tirar e renomear |

### PS1 e PS2 lado a lado

O mesmo nome, "▶ Jogar", faz coisas diferentes nas duas janelas (no PS1 é jogar dentro do Studio; no PS2 é abrir o
emulador). O Diretor, o Laboratório, a capa, os manuais, o hardware e o aviso de "não salvo" ficam em lugares e com
nomes diferentes.

### O que deixa o Studio lembrável

Uma **régua de orçamento fixa no rodapé das duas janelas** ("510 de 526 linhas", os triângulos, os KB de VRAM e RAM),
verde, laranja e vermelha, sempre no mesmo lugar, mais os nomes das etapas iguais nas duas janelas.

## Os pacotes (um por vez, cada um com o aval)

| Pacote | O que entra | Tempo estimado | Risco |
|---|---|---|---|
| DSU1 Tirar o que engana | R3, R6, R9, D6, N7, o campo de pasta, o "8 Passos", o texto da cena vazia | 2 a 3 h | Baixo |
| DSU2 Proteger o trabalho | R1, R2, R4, R5 | 1 a 2 h | Baixo |
| DSU3 Avisos que dizem o que fazer | R7, R8, o progresso do build no rodapé do PS1, D4 | 2 a 3 h | Baixo |
| DSU4 Nomes simples | N4, N5, N6, o "Jogar" com o mesmo nome nas duas janelas | 1 a 2 h | Médio (os testes que procuram o título das abas) |
| DSU5 Menos peso por tela | D1, D2, D3 | 3 a 4 h | Médio |
| DSU6 O Diretor em abas de verdade | N2 e a parte de vídeo e fontes do N3 | 2 a 3 h | Médio |
| DSU7 A régua de orçamento | um componente só, nas duas janelas | 2 a 3 h | Baixo |
| DSU8 A navegação por etapas no PS1 | a nova árvore, D5 e o resto do N3 | 6 a 10 h | Alto (muitos testes de interface) |

**Total:** de 20 a 30 horas de trabalho, em 8 entregas. Cada uma tem o gate `dotnet`, as fotos de antes e depois e um
commit. A ordem recomendada: DSU1, DSU2, DSU3, DSU4, DSU7, DSU5, DSU6, DSU8. Os quatro primeiros (de 6 a 10 h) tiram a maior parte da
confusão sem mexer na estrutura.

**A navegação proposta para o PS1 (o DSU8), igual à do PS2:**

```
Projeto           (Opções do jogo, Regras do jogo, Ferramentas)
Modelos           (Personagens, Criar com IA, Sprites, Texturas e pixel art)
Mundo             (Cena, Salas, Cenas animadas, Filme 3D)
Som               (Sons, Músicas, Compositor)
Diretor           (Abertura, Menu, Roteiro, Créditos, Cartão, Fontes e títulos, Vídeos, Editor de vídeo)
Lógica            (Scripts, Nós, Comportamento (IA), Controles, Código C)
Testar e lançar   (Jogar aqui, Depurador, Build e disco, Registro, Hardware e VRAM, Vitrine)
```
