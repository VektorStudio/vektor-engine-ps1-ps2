# Item 60: foto para 3D do PS1 (análise de 23/10/2026)

O usuário colou em 23/10 um "prompt mestre" de um ateliê **foto → modelo 3D do PS1** (4 blocos) e pediu para avaliar,
conferir os conflitos e, sem conflito, pôr na fila e implementar um por vez, sem pedir aval a cada parte.

## O que vale para o texto inteiro

- O texto pede `desktop_studio_c/` (C99 + Raylib) e `runtime/`: só existem no `_arquivado/`, que não se usa. Tudo vai no
  **Studio C#** (a aba 🤖 Criar com IA e o Viewport) e no `projects/MeuJogoPS1` (passando aos outros jogos pelo
  `ps1cli atualizar-engine`). "100% dentro da engine" continua valendo: dentro do Studio.
- O texto manda parar a cada bloco "compilado". Aqui cada parte termina com o gate e os números (regra 2).
- **Os números de triângulos do texto não entram** (12–30 por prédio a 60 fps etc.): o motor já tem os limites por
  categoria **medidos** no emulador (`World/AssetCategories.cs`, `Ps1Budget`). O alvo de 60/30 fps também já existe
  (`game_flow.json`, `framesPerSecond`).

## Existe / falta / conflita

| Bloco | Item do texto | Na engine hoje | Situação |
|---|---|---|---|
| 1 | Foto → malha 3D | A 🤖 Criar com IA já faz imagem → 3D com **TripoSR** ou **Stable Fast 3D** (`Producao/IaFerramentas.cs`, `IaPersonagem`, `IaGlb`), a partir da imagem que a IA gera do texto | **Falta só a entrada "minha foto"** (pular a geração da imagem) e um **caminho sem IA** |
| 1 | Reconstrução analítica (silhueta + profundidade pela luminância) | Não existe | **Falta.** A profundidade pela luminância erra muito com foto comum (sombra vira buraco); o mais firme é **inflar a silhueta** pela distância à borda (o formato de travesseiro), com a frente e o verso. Fica como o caminho sem IA, avisado como rascunho |
| 1 | Decimação QEM | A redução de hoje é por **grade de vértices** (`Scene/MeshLod.cs`, `IaPosProcesso.LowPoly`) | **Melhorar:** a QEM (as quádricas de Garland-Heckbert) guarda a forma bem melhor com poucos triângulos; entra como o redutor do LowPoly e do LOD, com o alvo pelos limites medidos |
| 1 | Triângulos em quads (`POLY_GT4`) | O jogo só desenha triângulos (o laço do cenário e o do personagem) | **Conflita / não vale:** a GPU do PS1 desenha um quad como dois triângulos; o ganho seria só na lista da OT, e o laço do cenário, a divisão perto da câmera, a correção da textura e o recorte teriam de aprender quads. Não fazer |
| 1 | Normais suaves com ângulo (auto-smooth) | A luz do cenário é pronta por triângulo (uma normal por face no TMD); os personagens têm a cor nos vértices | **Falta**, e pede o jogo: o TMD com normal por vértice e a luz pronta calculada por vértice (degradê). Entra com o ângulo de corte (55° por padrão) |
| 1 | Chanfro de luz pintado nas quinas | Não existe | Junto com o auto-smooth, como opção (clareia a borda da textura nas quinas vivas) |
| 2 | Baixar e rodar a IA local | **Já existe:** a Produção IA instala e roda o TripoSR e o Stable Fast 3D com o progresso, e funciona sem IA nas etapas que não precisam dela | Nada a fazer além da entrada "minha foto" |
| 3 | Textura TIM 4/8 bits por categoria, transparência | O `TimTextureCompiler` e o `IaPosProcesso.Pixelate` já fazem 4/8 bits; a cor 0 é a transparente | **Melhorar:** a quantização é "a cor mais próxima de uma paleta"; o **median-cut** escolhe uma paleta melhor para a foto. O tamanho da textura por categoria entra junto |
| 3 | Reflexo de metal falso (carro) | Não existe | **Falta:** a UV de uma textura de reflexo pela normal do vértice girada pela câmera (como no Gran Turismo), no desenho das entidades marcadas como metal. Precisa das normais por vértice (o auto-smooth) |
| 3 | Gravar o TMD/TIM e atualizar `assets.h`/`assets.c` à mão | O build já põe os modelos e as texturas do projeto no disco e no plano da VRAM | **Conflita:** escrever `assets.c` à mão quebraria o build; o modelo vai para a cena e o build faz o resto, como hoje |
| 4 | Painel "📸 Foto → 3D PS1" com Ctrl+G | A aba 🤖 Criar com IA e o Viewport existem | **Falta o painel**, dentro da Produção IA: a foto, a máscara, a categoria, 60/30 fps, o ângulo da suavização, 4/8 bits, e "Gerar e mandar ao Viewport" com a contagem e a VRAM |

## A análise da regra 1 (o que entra)

- **Vale?** Sim: hoje o modelo vem de um texto; com a foto, a pessoa usa o que tem (um objeto, um carro, um desenho). O
  redutor QEM e o auto-smooth melhoram **todos** os modelos do jogo, não só os da foto.
- **Já existe?** A IA de imagem → 3D, o instalador, o LowPoly, o TIM de 4/8 bits, os limites por categoria e o Viewport.
- **Quebra?** O QEM troca o redutor: os modelos novos saem diferentes (melhores), os já gerados ficam como estão. O
  auto-smooth muda o TMD só dos modelos que o pedirem (os de hoje continuam com uma normal por face). O reflexo é por
  entidade marcada.
- **Dificuldade:** G no total. **Riscos:** a reconstrução sem IA é fraca por natureza (rascunho); o auto-smooth e o
  reflexo mexem no desenho (custo medido no gate, a regra do FPS).

## A ordem (fila, item 60)

1. **60a** O redutor **QEM** no LowPoly e no LOD, com o alvo pelos limites medidos da categoria e do FPS do jogo.
2. **60b** A **entrada "minha foto"** na Produção IA (pula a imagem gerada) e o **caminho sem IA** (a silhueta inflada,
   frente e verso, a foto projetada como textura), avisado como rascunho.
3. **60c** A **paleta median-cut** para o TIM de 4/8 bits e o tamanho da textura pela categoria. **Já existia** (conferido em 24/10): o `IaPosProcesso.Pixelate` faz a paleta por corte na mediana ajustada por k-médias, e o lado da textura já vem do tipo (`IaTipoRegra.TexturaLado`). A linha da tabela acima estava errada; nada a fazer.
4. **60d** O **auto-smooth** com o ângulo de corte: o TMD com normal por vértice e a luz pronta por vértice no jogo
   (com o autoteste e o custo medido).
5. **60e** O **reflexo de metal** falso nas entidades marcadas (depende do 60d).
6. **60f** O **painel 📸 Foto → 3D PS1** na Produção IA (Ctrl+G), com a prévia no Viewport, a contagem e a VRAM.

**Não fazer:** os quads (`POLY_GT4`), o `assets.c` escrito à mão, o `desktop_studio_c` e os números de triângulos do texto.
