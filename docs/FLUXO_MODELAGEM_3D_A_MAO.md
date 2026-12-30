# Modelagem 3D à mão pelo agente — os passos seguidos (05/11/2026)

O registro de como o agente (Claude) construiu sozinho o fumante no Blender, pelo MCP, sem IA de 3D, sem o
`montar_personagem.py` e sem biblioteca de assets. Serve de base para o fluxo de trabalho que o usuário quer criar depois.
Por enquanto é o registro de **um** asset; o que é recomendação ainda não testada está marcado.

**O resultado:** 1.599 triângulos, 10 peças, 17 ossos, 5 clipes, uma textura de 256. Contorno igual ao do desenho em 92,9% (frente)
e 91,7% (lado). Rodou no PCSX2 numa cópia do jogo (`projects_ps2/CmpFumanteMao`): 158 testes passaram, 0 falhas. **O percurso de FPS
da regra 5 ainda não rodou, e o modelo ainda não entrou no O Fumante.**

**Os arquivos:** `biblioteca_conceitos/fumante/chatgpt/modelos/a_mao/`
- `modelo_fumante.py`: as peças, ponto a ponto, a UV, a sobreposição e o acabamento;
- `regioes.py`: as áreas da textura;
- `textura_fumante.py`: a pintura da textura;
- `contorno.py`: a medida do contorno contra as imagens;
- `fotos_fumante.py` e `folha_fotos.py`: as fotos do Blender;
- `refazer.py`: refaz tudo no Blender aberto, com a conferência, as fotos, o `.blend` e o `.glb`;
- `assar_mapas.py`: o mapa de posição de cada pixel da roupa e a oclusão;
- `rig_fumante.py`: o esqueleto, os pesos, as poses de teste, o clipe parado e a exportação;
- `fumante_mao.blend`, `fumante_mao.glb`, `fumante_mao_jogo.glb` (com os clipes do CMU), `fumante_mao_tex256.png`, `fotos_v1.png` a `fotos_v5.png` e `fotos_v12.png`; de perto: `rosto_v12.png`, `mao_v12.png` e `cigarro_v12.png`.

## O fluxo em uma linha

Referências → medir → plano e cotas → cena → blocos de baixo para cima → medir o contorno → auditoria → melhorias →
UV e textura → conferência final → fotos e registro → (depois) rig → (depois) console.

## Passo a passo

### 1. Preparar

1. **Ligar o Blender com a tela** antes de tudo. O servidor do addon `blender-mcp` liga sozinho em localhost:9876
   (`docs/MAQUINA_E_IAS.md`). Conferir com `get_addon_status` e `get_scene_info`.
2. **Conferir as imagens de referência** (regras 7, 13 e 15): frente, costas, um lado; a pose A com vão nos braços e até a
   virilha; fundo branco; sem acessório. A que falhar é pedida de novo: a 1ª imagem do fumante voltou com as pernas juntas.
3. **Fixar a convenção:** 1,70 m, pés em z=0, olhando para -Y, a esquerda do personagem em +X.

### 2. Medir, não chutar

4. **Medir a silhueta em metros**, por altura: um script percorre as linhas da imagem e imprime os trechos ocupados
   (de frente dá a largura; de lado dá a profundidade). A escala sai de 1,70 m ÷ a altura em pixels.
5. **Ampliar o que tem detalhe** (rosto, mão, gola) e anotar a posição de cada marca: olhos, queixo, ponta do nariz,
   notch da lapela, botão, punho, ponta dos dedos.

### 3. Planejar

6. **Escrever o plano antes de modelar:** o limite (no fumante: 1.600 triângulos e textura de 256), a lista de peças com a
   cota de triângulos de cada uma e a ordem. Exemplo: `biblioteca_conceitos/fumante/chatgpt/PLANO_MODELO_A_MAO.md`.
7. **Decidir quando fazer o rig.** No fumante: **depois da malha aprovada.** Os pesos feitos antes mudam a cada ajuste. O que
   o rig precisa entra já na modelagem: a pose A e os anéis nas juntas.

### 4. Montar a cena

8. Limpar a cena de exemplo e pôr as referências como imagens de fundo (`empty` do tipo imagem), na escala medida e visíveis
   só de frente. Uma coleção só para as peças.

### 5. Modelar por blocos, de baixo para cima

9. **Uma peça por vez, cada uma um objeto** (regra 14): sapatos, calça, camiseta, paletó, mangas, pescoço, cabeça, cabelo,
   mãos, acessório. Depois de cada grupo, olhar com `look`.
10. **Construir por anéis.** Membros e tronco são anéis de pontos ligados em faces de 4 lados. Dá topologia limpa desde o
    início, e os pontos vêm das medidas do passo 4.
11. **Espelhar o que é simétrico:** modelar a metade +X e espelhar, colando os pontos em x=0. O cabelo não é simétrico:
    cada mecha é colocada à mão.
12. **Pôr anéis nas juntas:** três em volta do joelho e do cotovelo, para dobrar sem amassar; linhas na cintura para o
    tronco curvar; anéis no pescoço e no punho.
13. **Roupa por cima de roupa:** a peça de cima fica fora da de baixo, com a borda visível.
14. **Orientar as faces para fora** a cada peça (ilha por ilha, em relação ao interior da peça) e conferir com as faces de
    trás escondidas (`use_backface_culling`): buraco na tela é face virada.

### 6. Medir o contorno

15. **Comparar com as imagens por número.** `contorno.py` desenha os triângulos sobre cada imagem e dá a sobreposição (IoU),
    com cinza = os dois, vermelho = só o modelo e azul = só o desenho. O mapa mostra exatamente o que corrigir.
16. **Quando as vistas discordam, a de frente manda.** A imagem de costas abre as pernas mais que a de frente: por isso o
    contorno de costas fica em 84,6%, e isso não é defeito do modelo.

### 7. Auditar antes de melhorar

17. **Faces escondidas:** de cada face saem raios em 300 direções; se nenhum escapa, ela nunca aparece.
18. **Densidade de pixels** de cada peça (pixels por metro), para ver onde a textura sobra ou falta.
19. **Saúde da malha:** faces com mais de 4 lados, pontos soltos, arestas abertas (`get_scene_info` com `topology`).

### 8. Melhorar (as decisões técnicas)

**Topologia e junção de malhas**
- **Juntar** o que se move junto e é visto como uma coisa só. A mão era palma + dedos encostados e parecia montada: virou uma
  malha contínua, com cada dedo nascendo das arestas da palma e o polegar nascendo de uma face do lado.
- **Soldar** quando a fresta aparece. A gola de trás estava solta e o pescoço aparecia: os pontos dela agora são os da linha
  de cima do paletó.
- **Não juntar** o que precisa continuar separado (regra 14): manga e paletó, roupa e corpo, cabelo e cabeça.
- **Mais de 4 lados só onde não dobra:** o fumante ficou com 4 na tampa dos sapatos e 2 no canto da barra do paletó.

**Chanfros em arestas rígidas**
- **Chanfro de verdade custa triângulos:** cada aresta chanfrada vira uma faixa. Com 1.600 triângulos, não dá para usar em tudo.
- **A borda inclinada não custa nada:** a tampa da lapela e da aba do bolso é 2 mm menor que a base, e a lateral inclinada
  faz o papel do chanfro.
- **O canto cortado custa pouco:** o canto de baixo da frente do paletó ganhou um único ponto, e ficou arredondado como no
  desenho.
- **Normais antes de geometria:** pano e pele com faces lisas; sola, mechas e bordas saltadas com faces retas. A quina fica
  nítida sem triângulo a mais.

**Sobreposição**
- **Tirar o que nunca aparece:** a auditoria tirou 42 triângulos da cabeça (sob o cabelo) e 18 da camiseta (sob o paletó).
- **Guardar folga onde as peças se movem:** só sai a face cujas vizinhas também estão escondidas. Sem isso, a raiz de uma
  mecha foi cortada e a ponta ficou solta no ar (visto na foto `fotos_v2.png`). Por isso o cabelo usa folga; a cabeça, que
  se move junto com o cabelo, não precisa.
- **Manter a sobreposição nas juntas:** o ombro da manga entra no paletó, o pescoço entra na gola e o sapato entra na barra da
  calça, para nada abrir ao animar.
- **Atenção:** a câmera pressuposta não fica muito abaixo do personagem. Com a câmera baixa, refazer a conta.

**Booleanas**
- **No fumante: nenhuma.** Corte booleano numa malha de poucos triângulos gera faces finas e muitos lados, estraga os anéis e
  a UV. Roupa em cima de roupa se faz com peças sobrepostas.
- **Quando usaria (recomendação, ainda não testada neste projeto):** em objeto duro, como a janela de um carro, a porta de uma
  casa ou um encaixe.
- **Como (recomendação):** cortar numa cópia, aplicar a booleana, colar pontos repetidos, dissolver o que sobra, refazer as
  faces em 3 e 4 lados, conferir a contagem e refazer a UV da região.

**UV e textura**
- **Uma ilha contínua por peça de pano:** o paletó vai da frente aberta até o meio das costas, sem corte no lado.
- **Costura onde não se vê:** a da manga fica embaixo do braço.
- **Espelhar a UV** do que é simétrico: as duas metades usam os mesmos pixels.
- **Densidade por importância:** rosto 430 px/m, pano ~170 a 228, mão 145, sapato e camiseta (quase pretos) ~100 a 120. A mão
  chegou a ter 389, gastos em cor lisa.
- **Folga de 2 px entre áreas:** o filtro bilinear puxa a cor vizinha.
- **Células chapadas** para o que é uma cor só: o contorno, o forro, a pele.
- **A borda saltada usa a célula de contorno preto:** dá a linha do desenho de anime na própria malha.
- **Cor limpa pintada** nas cores da imagem; da imagem só vem o rosto. Pintado no dobro de resolução e reduzido.
- **O que está na malha sai da pintura:** o traço do queixo do desenho virava um risco dentro do rosto.

### 9. Conferência final

20. Triângulos por peça e no total; contorno nas 3 vistas; faces de trás escondidas sem buraco; nenhum UV fora de 0 a 1.
21. Olhar de perto o rosto, a gola, a mão, o punho e as costas.

### 10. Fotos e registro

22. Fotos do próprio Blender (corpo em 4 ângulos, rosto em 4, tronco, mão), **sem sombra** nas luzes: a sombra da foto riscava
    o pescoço e parecia defeito da malha.
23. Salvar o `.blend`, o `.glb` e a textura; atualizar o catálogo e o mapa do jogo (regra 8).

### 11. Ainda não feito neste asset

24. **O percurso de FPS** (regra 5) e a troca do modelo no O Fumante, que depende da aprovação do usuário.

### 12. Rosto, pescoço e mão natural (a 2ª rodada, com as skills `blender-skills`)

Instaladas em `~/.claude/skills` (95 skills em texto, MIT, sem código): as usadas foram `character-artist`, `retopology`,
`uv-workflow`, `texture-workflow` e `qa-review`. Elas orientam; as medidas continuam vindo das imagens.

**O rosto**
- **Linhas que seguem o rosto, não anéis retos.** A cabeça de anéis horizontais termina num queixo reto. A nova é uma grade do
  meio do rosto até a nuca, e a última linha é a mandíbula, que sobe do queixo até a orelha.
- **Medir o perfil por altura:** onde a pele começa em cada z dá a testa, a ponte (8,3 cm), a ponta do nariz (10,7 cm), o lábio,
  o queixo. O rosto antigo estava 1,5 cm à frente.
- **O nariz faz parte da grade**, não é uma cunha colada. A órbita do olho fica um pouco funda.
- **Uma linha embaixo do queixo com a cor de sombra e faces retas:** dá a borda nítida da mandíbula.
- **Pintura e malha não podem repetir a mesma coisa:** o traço do queixo e o cabelo em volta do rosto saem da imagem, senão
  esticam nas laterais e viram riscos. Só fica o miolo: olhos, nariz, boca.

**O pescoço**
- **Anéis oblíquos:** mais baixos na frente que atrás, como a gola e a mandíbula; o pescoço inclina para a frente e alarga na
  base.
- **Pintado à mão:** a sombra do queixo em V, o tendão e as clavículas. Recortar da imagem deixou manchas.

**A roupa em volta do pescoço**
- **Face lisa ou reta por etiqueta, não por área:** escolher por área deixou manchas de tom no paletó. A escolha agora fica
  guardada em cada face (`marcar_retas`).
- **O contorno preto só na borda de fora.** As bordas de dentro da gola, encostadas no pescoço, ficam na cor do terno: eram
  duas barras pretas.
- **Uma só cor de pele**, tirada da mediana da imagem, em todas as peças.

**A mão**
- **O que faz parecer humana:**
  - 3 articulações em cada dedo, dobrando de leve para a palma;
  - os dedos afinam, mas sem virar agulha;
  - os dedos um pouco abertos, com folga entre eles;
  - os nós em curva e o médio mais comprido;
  - a palma arqueada com a base do polegar;
  - o polegar do lado da palma;
  - unhas, dobras e tendões pintados, com áreas separadas para as costas e a palma.
- **O punho entra na manga seguindo o eixo dela**, não o da mão: senão fura o pano.

### 13. A textura da roupa

**Desenhar por cima do desenho:** cada pixel da roupa sabe onde cai no corpo (`assar_mapas.py`) e lê ali o desenho.
- **Vem do desenho:** só o traço fino e o tom do pano.
- **Não vem:** o fundo, a pele e o preto da camiseta viram a cor limpa do terno.
- **Não se copia o contorno de fora do desenho:** a borda da malha já é o contorno, e copiá-lo deixa linhas tortas na lateral.
- **Oclusão assada:** só na roupa, multiplicando a cor. Na lapela e na aba, ela escurecia demais e saiu.

### 14. O rig

**A decisão:** o rig veio depois da malha, e achou defeitos que a pose A não mostra.
- **Juntas nos anéis da modelagem:** o esqueleto é medido, não automático.
- **Pesos por peça, com gradiente:** nada de pesos automáticos, que erravam na casca da IA. Cada peça tem uma regra: o cotovelo e o joelho
  variam ao longo dos 3 anéis; a cabeça e o cabelo são 100% do osso da cabeça.
- **Testes:** braços abaixados, pose extrema (braço para cima, joelho dobrado), agachado, e os clipes de verdade.
- **O clipe parado:** para o cigarro chegar à boca, a mão é posta primeiro e o braço é calculado de trás para a frente (2 ossos). O
  filtro fica a 3,6 mm dos lábios.

### 15. A mão, o que o usuário cobrou

Avaliar a mão ao lado do rosto, não sozinha:
- **Tamanho:** 13 cm de comprimento, contra 15 cm do queixo à linha do cabelo.
- **Largura:** 45% do comprimento. O desenho faz a mão fina demais, e copiá-lo deixou a mão com aspecto de garfo.
- **Cor:** um tom quente e uniforme. Tendões, manchas e rosa fortes deram aparência de cadáver; traço forte demais deu aparência de ossos.
- **Áreas próprias na textura:** costas e palma.

### 16. O cabelo, o que o usuário cobrou

**O que não funcionou:** mechas soltas por cima de uma touca (capacete com cacos) e mechas saindo de um redemoinho (alcachofra, topete).

**O que funcionou:**
- **Uma calota lisa e redonda**, sem nada saindo do topo.
- **Cada mecha é um relevo dela:** nasce afundada na superfície, levanta aos poucos, desce pelo meridiano e fecha em ponta. Assim não há degrau.
- **As bordas afundam alguns milímetros:** a calota é facetada, e encostar na conta exata deixa frestas de luz.
- **A ponta nunca fica por dentro da calota:** senão a borda da calota vira uma aba por cima da franja.
- **Textura:** preto liso, um brilho quase nulo no meio e o traço escuro só nas bordas. Riscos claros parecem erro.
- **Conferir de perto, sem o cabelo:** o que parecia um risco de mecha na bochecha era uma fresta entre o pescoço e a mandíbula.

### 17. O queixo, a orelha, os joelhos e a gola, o que o usuário cobrou

**Olhar de lado:** o queixo e a orelha só mostram o erro no perfil, e a frente não basta.
- **O queixo:** o plano de baixo nunca desce abaixo da ponta do queixo. Mais baixo que a ponta, vira uma cunha.
- **A linha da mandíbula, medida no desenho de lado:** o perfil do meio do rosto estava certo; o erro estava na mandíbula, 1,6 cm à frente da linha do desenho nos lados. A diferença virava um plano largo e escuro embaixo do rosto. Com a mandíbula na linha medida, esse plano vira só uma beirada.
- **A ponta do queixo:** é arredondada, não em bico. Ponto a ponto, comparando com o desenho na mesma escala: o ponto mais à frente fica acima do fundo (1,482 m), e o fundo fica recuado e quase reto (1,4735 m), com o próximo ponto a 1,1 cm do meio. Fechar em V reto deixou a ponta com cara de seta. Os pontos do maxilar não mudaram.
- **A cor do rosto e a do pescoço:** a textura era igual nos dois, mas no Blender o rosto recebe menos luz, e o pescoço ficava 12% mais claro. No console quase não há queda de luz: acertar só a foto deixou o pescoço 15% mais escuro no jogo. A conta é feita nas duas pontas, com os números do console e da foto: o rosto ganhou 2%, o pescoço perdeu 3% e a sombra ficou só logo abaixo da mandíbula, menos alaranjada.
- **A orelha:** é uma placa com contorno e uma borda que a liga ao crânio. Encostada na cabeça, a calota do cabelo a cobria e parecia que ela não existia. O cabelo abre por cima, e as mechas do lado vão para trás dela.
- **Os joelhos:** o quadril desce e o joelho sai de um cálculo de 2 ossos, com o pé fixo no chão. Girar a coxa solta o pé. Com o quadril 4 mm mais baixo, o joelho dobra cerca de 21 graus.

**O vão visto pelo avesso:** a peça é pintada só do lado de fora (a face de trás não é desenhada), então uma placa solta deixa o fundo aparecer por trás dela.
- **A lapela:** o peito vem até a lapela, em vez de tapar o vão com peças. Um passo a mais e o peito corta o traço da lapela; a conferência tem de olhar a frente e o perfil juntos.
- **A borda da gola:** a base da borda de trás desce até dentro do paletó e fecha a folga sem triângulo a mais.
- **O forro:** fica por dentro da gola, de um verde escuro. Preto, ele parecia uma peça solta atrás do pescoço.
- **O pescoço:** a largura vem do desenho de frente (3,5 cm de meia-largura perto da mandíbula). Alargado para fechar o vão, ele ficou grosso; quem fecha o vão é o forro.
- **Traço único num lado só:** o tendão do pescoço e a costura larga das costas pareciam manchas. Saiu o primeiro, e a segunda virou um traço fino.

**O orçamento:** a mão precisou de 80 triângulos a mais. Saíram de onde quase não aparece: uma seção de cada sapato, a tampa do
ombro (um leque no lugar de um anel), a barra interna de trás do paletó e 3 mechas sobrepostas.

## O que deu errado (e a lição)

| O que | A lição |
|---|---|
| O MCP não apareceu depois do 1º reinício | Os servidores são lidos quando a sessão abre; o Blender precisa estar aberto e o MCP, registrado antes |
| A borda de cima do paletó deixou uma fenda no ombro | Grade aberta em volta do ombro precisa de faces fechando a linha de cima |
| O cabelo virou capacete | Mecha fina na superfície não muda o contorno: a raiz entra na touca, o meio fica levantado e a mecha é larga |
| O crânio aparecia no alto do cabelo | Conferir a altura da peça de dentro contra a de fora |
| O polegar saiu longe da mão | Medir a ponta na imagem antes de modelar, não supor a anatomia |
| A mecha ficou solta depois de tirar as escondidas | Tirar face escondida sempre com folga, exceto em peças que se movem juntas |
| O patch da textura falhou pela metade e o cabelo saiu com a pintura velha | Conferir a saída de cada passo antes de olhar a foto |
| O PCSX2 rodou um modelo anterior aos últimos ajustes | Só contar a rodada feita com o arquivo final |
| Estreitar o pescoço abriu um vão junto à gola | Depois de mudar uma peça, conferir o que ela escondia, de frente e em 3/4 |
| A ponta da tampa da manga furou o paletó no ombro | Conferir de perto depois de cada troca de orçamento |
| O heredoc do Bash quebrou com aspas | Scripts longos vão para um arquivo; o Bash só o executa |
| O cubo de exemplo do Blender virou a régua do corpo (no teste anterior) | Limpar a cena de exemplo primeiro |

## O que falta decidir para virar um fluxo

- Generalizar as ferramentas (`Malha`, `loft`, `criar`, `tirar_escondidas`, `contorno.py`) em `tools/`, separadas do fumante.
- Testar o fluxo em um asset diferente: criatura, veículo ou objeto. Só assim os critérios de booleana e chanfro saem da
  recomendação para a prática.
- A cota de triângulos por tipo de asset, no PS1 e no PS2.
