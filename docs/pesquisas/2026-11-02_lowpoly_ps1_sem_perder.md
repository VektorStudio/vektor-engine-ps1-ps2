# Low-poly de PS1 sem perder qualidade: como a época fazia e o que mudar no nosso fluxo

Pesquisa feita em 02/11/2026. Só pesquisa, leitura do código e escrita: nada foi instalado, baixado ou mudado.
Contexto lido: `docs/MAQUINA_E_IAS.md`, `docs/IA_LOCAL_MAPA.md`, `docs/pesquisas/2026-11-02_*.md`,
`projects/ValeDoEspinho/FILOSOFIA_DO_JOGO.md` e `tools/glb_para_ps1.py` (função `tim8` e o trecho da textura, linhas ~35 e ~373–390).

**Aviso sobre as fontes.** Quase não existe documento oficial dos estúdios de 1995–2000 sobre modelagem de personagem. O que há
são: a documentação do hardware (psx-spx, PSn00bSDK), o blog do Andy Gavin (Crash), números repetidos pela imprensa
(Lara, Cloud, Crash) e lembranças de artistas em fóruns (Polycount). Abaixo, cada afirmação diz de onde vem e quanto dá para
confiar. Números que só aparecem em fórum estão marcados como **(fórum)**. Os fóruns do Polycount bloquearam a leitura direta
(HTTP 403); citei o que os buscadores mostraram deles.

---

## 0. Resumo em 6 frases

1. **Os jogos de PS1 não reduziam um modelo alto: o artista desenhava a malha baixa vértice por vértice e pintava a textura já
   no tamanho final**, pensando em quantos pixels cada parte ocuparia na tela. É por isso que um rosto de 16×16 lia bem: os olhos
   eram 2 pixels escuros postos de propósito, não o resto de uma foto encolhida.
2. **O nosso fluxo faz o contrário em quase todos os passos** (foto → malha de 1 milhão → decimação automática → Smart UV de
   ilhas iguais → assado em 512 → Lanczos para 128 → median cut com Floyd-Steinberg), e cada passo tira um pouco de nitidez.
   Somados, o rosto vira borrão.
3. **O maior ganho barato está na UV e na redução da textura**, não na malha: dar ao rosto e ao peito uma fatia grande da
   textura (UV por importância e espelhada), e trocar o "Lanczos + Floyd-Steinberg" por uma redução que preserva borda
   (Kopf 2013 ou "moda por bloco") seguida de paleta em espaço Lab **sem** dithering de erro.
4. **O próprio PS1 já faz dithering ordenado 4×4** nos polígonos com Gouraud ou modulação (psx-spx); pôr Floyd-Steinberg na
   textura por cima cria um chiado que "ferve" com o mapeamento afim. Para textura de personagem, sem dithering (ou ordenado
   leve) é o mais fiel.
5. **O rosto deve ser feito no tamanho final**: um retrato desenhado/limpo a 32×32 ou 64×64 dentro da célula de 128, com
   contraste exagerado (olhos, sobrancelha, boca e sombra do nariz), e não uma foto reduzida.
6. **Dá para medir a perda**: renderizar o modelo alto e o modelo PS1 no mesmo enquadramento, a 320×240, e calcular SSIM e
   LPIPS por região (rosto, tronco, pernas) com máscaras tiradas dos materiais; a meta é que cada mudança do fluxo suba o
   número do rosto.

---

## 1. Como a era PS1 (1995–2000) construía personagens e cenários

### 1.1 O hardware que mandava (fonte confiável: psx-spx)

- **Página de textura de 256×256 texels**; 4 bits (16 cores, CLUT de 16×1), 8 bits (256 cores, CLUT de 256×1) ou 15 bits
  diretos. Na VRAM uma página de 4 bits ocupa 32 KB, a de 8 bits 64 KB, a de 15 bits 128 KB. As CLUTs ficam em X múltiplo
  de 16. ([psx-spx, GPU](https://psx-spx.consoledev.net/graphicsprocessingunitgpu/); [PSn00bSDK docs, cap. 1.3](https://www.breck-mckye.com/psnoobsdk-docs/chapter1/3-textures.html))
- **Dithering ordenado 4×4 em hardware**, ligado no bit 9 do GP0(E1h). A matriz de deslocamentos é
  `-4 +0 -3 +1 / +2 -2 +3 -1 / -3 +1 -4 +0 / +3 -1 +2 -2`, somada ao valor de 8 bits antes de cortar para 5 bits. Os
  polígonos **só recebem dithering se usam Gouraud ou modulação de cor**; retângulos (sprites) nunca. ([psx-spx](https://psx-spx.consoledev.net/graphicsprocessingunitgpu/))
  Um detalhe do nocash no psxdev: com Gouraud **e** textura, os 3 bits baixos do sombreamento são descartados, então cada 8
  níveis de luz caem no mesmo padrão. ([psxdev, "Dithering Differences?"](https://www.psxdev.net/forum/viewtopic.php?p=3383))
- **Sem z-buffer, sem subpixel, mapeamento afim** (a textura entorta em triângulo grande perto da câmera). ([Pikuma](https://pikuma.com/blog/how-to-make-ps1-graphics))
- Consequência prática: o artista da época **evitava triângulo grande com textura detalhada** perto da câmera, e o detalhe ia
  na textura (não na geometria) porque a luz era só por vértice.

### 1.2 Contagem de triângulos (os números públicos)

| Jogo | Personagem | Número | Confiança |
|---|---|---|---|
| Crash Bandicoot (1996) | Crash | 512 polígonos; textura só nas manchas das costas e nos cadarços, o resto cor por vértice | Wikipedia citando a Naughty Dog; um post do Polycount fala em 732 triângulos **(fórum)** ([Wikipedia](https://en.wikipedia.org/wiki/Crash_Bandicoot_(character))) |
| Tomb Raider (1996) | Lara | 230, 250 ou "540" polígonos conforme a fonte | as fontes discordam ([Wikipedia](https://en.wikipedia.org/wiki/Lara_Croft); [Shortlist](https://www.shortlist.com/entertainment/20-things-you-didnt-know-about-lara-croft/100797)) |
| Final Fantasy VII (1997) | Cloud (batalha) | ~900 polígonos | blog oficial da PlayStation ([PS Blog](https://blog.playstation.com/?p=390251)) |
| Vagrant Story (2000) | média | ~500 triângulos por personagem | Wikipedia ([Wikipedia](https://en.wikipedia.org/wiki/Vagrant_Story)) |
| Metal Gear Solid (1998) | Snake | ~600 triângulos | **(fórum, sem fonte)** ([itch.io 32-bit jam](https://itch.io/jam/32-bit-jam/topic/981913/texture-resolution-polygon-count)) |
| Final Fantasy VIII (1999) | Rinoa | textura de 128×128 | David Colson, análise de modelo extraído ([blog](https://www.david-colson.com/2021/11/30/ps1-style-renderer.html)) |

Não achei número confiável de Resident Evil 1–3, Silent Hill, Parasite Eve, Dino Crisis, Syphon Filter, MediEvil nem Spyro.
O que dá para dizer: personagem jogável de PS1 ficava **entre ~250 e ~1000 triângulos**, e os nossos ~640–800 já estão na
faixa certa. **A malha não é o gargalo; a textura é.**

### 1.3 Modelar direto no baixo e pintar no tamanho final

- Não há registro de estúdio de PS1 "reduzindo" um modelo alto: as ferramentas da época (Softimage, 3D Studio, PowerAnimator
  no Crash, segundo o blog do Gavin) eram usadas para **modelar o baixo direto**, com plugins da Sony para exportar.
  Artistas lembram no Polycount que a textura era feita em Photoshop ou, muitas vezes, em programas de bitmap
  (Deluxe Paint, Animator Pro) **(fórum)** ([Polycount, "workflow and tools used during the Playstation era"](https://polycount.com/discussion/180178/what-was-the-modeling-texturing-workflow-and-tools-used-during-the-playstation-era)).
- A textura era **mistura de foto, pintura à mão e efeito**, não foto pura colada **(fórum)** (mesmo tópico); e a luz/sombra
  vinha **pintada na textura**, porque o console só tinha luz por vértice ([David Colson](https://www.david-colson.com/2021/11/30/ps1-style-renderer.html)).
  Há quem diga no Pixel Joint que nenhum jogo 3D de PS1 tinha textura "pixelada à mão" no sentido estrito
  ([Pixel Joint](https://pixeljoint.com/forum/forum_posts.asp?TID=9087&PID=119497)) — a verdade é o meio-termo: pintura e
  foto **retocadas pixel a pixel no tamanho final**.
- **Densidade de texel:** o FAQ de arte retrô do Polycount lista 128×128 como "o máximo comum" por modelo e 256×256 como teto
  absoluto **(fórum)** ([Polycount Retro 3D Art FAQ](https://polycount.com/discussion/226167/retro-3d-art-faq-everything-you-need-to-know-to-create-ps1-n64-dreamcast-etc-3d-art)).
  Um personagem de PS1 vivia com **uma textura de 128×128 ou um pedaço de página de 256**, e o espaço era repartido **por
  importância visual**, não por área de superfície: rosto e tronco grandes; braço, perna, sola e costas pequenos.

### 1.4 UV espelhada, rosto com mais área, várias CLUTs

Não achei entrevista que descreva isso jogo a jogo; é prática conhecida de quem extrai modelos (The Models Resource,
[Vagrant Story](https://models.spriters-resource.com/playstation/vagrantstory/)) e de artistas da época **(fórum)**:

- **Espelhar** braço esquerdo/direito, perna esquerda/direita e as duas metades do rosto e do tronco na mesma área da
  textura: dobra a resolução de graça. O preço é a simetria (um logotipo ou uma cicatriz fica nos dois lados); a solução era
  deixar a parte assimétrica numa ilha só dela.
- **Rosto com área própria** (às vezes uma textura/CLUT só para a cabeça, para trocar expressão ou piscada mudando a UV ou a
  CLUT). Silent Hill e MGS são lembrados por rostos legíveis com pouquíssimos texels porque os traços eram **desenhados**,
  com olho e boca de 1–2 pixels de alto contraste.
- **Trocar CLUT para variar roupa ou inimigo** (o mesmo índice de cor, outra paleta) e para piscar/efeitos (ex.: dano em
  vermelho). Custa 32 bytes por paleta de 4 bits. No PS1 o 4 bits (16 cores) era o padrão para economizar VRAM; 8 bits para
  o que precisava de degradê (pele, rosto).
- **4 bits × 8 bits:** com 16 cores por peça e várias CLUTs (uma para a pele, uma para a roupa) consegue-se mais fidelidade
  que 256 cores divididas pelo corpo inteiro, porque cada parte tem a paleta ajustada a ela.

### 1.5 Cor por vértice e Gouraud

- Crash: quase tudo é cor por vértice, textura só em detalhes ([Wikipedia](https://en.wikipedia.org/wiki/Crash_Bandicoot_(character))).
  FF VII também usa muito polígono só com cor (Gouraud) nos personagens de campo.
- Uso típico: a textura leva o **desenho** (botões, costura, rosto) e a cor de vértice leva a **sombra grande** (oclusão
  embaixo do queixo, entre as pernas, axila) e a luz do ambiente. Isso deixa a textura mais "chapada" e, portanto, mais fácil
  de reduzir e de paletizar.

### 1.6 Peças rígidas e as juntas

- Muitos jogos dividiam o corpo em **peças presas 100% a um osso** (FF VII é o exemplo citado) **(fórum)**
  ([Polycount, "How did artists rig/animate PS1 era characters?"](https://polycount.com/discussion/182247/how-did-artists-rig-animate-ps1-era-characters)).
  Colson resume: muitos jogos usavam **skinning fixo** (cada vértice em um osso só) em vez de pesos misturados, por
  desempenho ([David Colson](https://www.david-colson.com/2021/11/30/ps1-style-renderer.html)).
- Esse "skinning fixo" é o meio-termo importante: **a malha é contínua** (os vértices da junta são compartilhados ou
  duplicados e colados), mas cada vértice segue **um** osso. Na dobra, os triângulos da junta esticam, sem buraco. Jogos mais
  tardios (fim do ciclo) já faziam isso no corpo; FF VII usava peças soltas.
- Truques das peças soltas (observáveis em modelos extraídos, sem documento oficial): **sobrepor** o fim de uma peça dentro da
  outra (o braço entra no ombro), **bolinha/esfera ou "tampa" na junta** (cotovelo e joelho com uma peça arredondada que
  esconde o vão em qualquer ângulo), **roupa larga que cobre** (manga, gola, barra do casaco, luva por cima do pulso) e
  **limitar o ângulo** da animação para a junta nunca abrir de frente para a câmera.
- Não achei fonte técnica sobre o que exatamente Silent Hill e MGS faziam nas juntas; o port PC por descompilação do Silent
  Hill ([silent-hill-decomp](https://github.com/SlickAmogus/silent-hill-decomp)) é o lugar para conferir, se um dia
  precisarmos.

---

## 2. Como os desenvolvedores modernos "PSX-style" fazem

Não achei entrevista técnica do Signalis (rose-engine), da Puppet Combo nem do Haunted PS1 sobre o fluxo dos personagens. O
que aparece em tutoriais, devlogs e ferramentas:

- **Modelam o baixo direto** (box modeling) ou fazem **retopologia manual** em cima de um esculpido, e pintam a textura em
  Aseprite/Photoshop no tamanho final; o "estilo Signalis" é descrito como "low-poly com textura feita à mão"
  ([itch.io](https://itch.io/post/9733103); [devlog Turnpike North, "Creating Characters"](https://leafthief.itch.io/turnpike-north/devlog/212151/creating-characters)).
- Quem parte do alto usa o fluxo clássico de jogo: **retopologia → UV → assado do alto para o baixo → pintar por cima**
  ([tese Theseus, fluxo low-poly com textura pintada](https://www.theseus.fi/handle/10024/156811)). O assado é só a base; o
  detalhe que lê na tela (olho, boca, costura, botão) é **repintado** no tamanho final.
- Ferramentas Blender do nicho: o "PSX Retro Tools" assa todos os materiais numa textura baixa mantendo a UV
  ([Gumroad](https://fawkek.gumroad.com/l/psx-retro-tools)); tutoriais mandam "reduzir a textura até o nível de pixel
  desejado" ([Tripo blog](https://www.tripo3d.ai/blog/collect/creating-low-poly-character-in-ps--style--a-step-by-step-tutorial-ojiwrie21ua)).
- Tamanhos usados por indies: 64×64 a 256×256 por personagem; pacotes de textura com **paleta própria de 256 cores comum a
  todo o jogo** para tudo combinar ([Cluly, PS1 Horror Texture Pack](https://cluly.itch.io/ps1-horror-texture-pack-silent-interiors)).

Lição para nós: **ninguém sério tira o personagem final direto de um assado automático.** Mesmo os remasters e demakes
retocam o rosto e as marcas à mão (ou, no nosso caso, por uma etapa dedicada) no tamanho final.

---

## 3. Técnicas automáticas para reduzir sem perder

### 3.1 Redução da malha

- **QEM com atributos** (Garland & Heckbert, IEEE Visualization 1998): a decimação por colapso de aresta que mede o erro
  também na cor e na UV, não só na forma ([PDF](https://mgarland.org/files/papers/quadric2.pdf)). O Decimate (Collapse) do
  Blender é um QEM, mas **não pesa a cor** e só respeita costuras de UV se a opção "Symmetry"/"Triangulate" e o grupo de
  vértices forem usados; o grupo de vértices com fator permite **proteger o rosto e as mãos** (reduzem menos).
- **meshoptimizer** (MIT, Python via `meshoptimizer`/gltfpack): `simplifyWithAttributes` respeita as costuras de atributo por
  padrão, tem trava de borda e trava por vértice ("Protect") ([commit LockBorder](https://github.com/zeux/meshoptimizer/commit/66040c7d7595490620d92f9a757e03354a1e206c);
  [gltf-transform SimplifyOptions](https://gltf-transform.dev/modules/functions/interfaces/SimplifyOptions)). Serve para
  reduzir **depois** de ter a UV boa, sem estragá-la.
- **Instant Meshes** (BSD, segundo o pacote `pyinstantmeshes`) e **QuadriFlow** (já dentro do Blender) fazem retopologia em
  quads alinhados às feições ([PyPI](https://pypi.org/project/pyinstantmeshes/)); bons para a base, mas a 700 triângulos o
  resultado ainda precisa de laços colocados à mão nos olhos/boca/juntas. Quad Remesher é pago.
- Para o PS1 a ordem certa é: **silhueta e juntas primeiro** (os laços de cotovelo/joelho/ombro precisam existir para o
  rig), depois o resto. Remesh por voxel + Decimate (o que fazemos) perde as juntas e a simetria; a pesquisa anterior
  (`2026-11-02_ia_asset3d_completo.md`, seção 1.2) já discute retopologia.

### 3.2 UV pensada para o PS1

- **Simétrica e espelhada:** cortar o modelo no meio (X=0), desdobrar só a metade e espelhar. No Blender: modificador
  Mirror com "Mirror U" antes de aplicar, ou desdobrar a metade e copiar as UVs para a outra metade. Ganho: 2× texels em
  tudo que é simétrico.
- **Por importância (densidade de texel variável):** o Smart UV Project dá a mesma densidade para tudo, então a cabeça (área
  pequena) recebe pouquíssimos pixels. O certo é escalar as ilhas antes de empacotar: rosto ×3–4, tronco ×1,5, mãos ×1,
  pernas ×0,7, sola/topo da cabeça/interior ×0,3. No Blender 4.x/5.x o "Pack Islands" respeita a escala das ilhas se
  "Scale" estiver desligado/"Average Islands Scale" não for aplicado depois; dá para fazer por script com `bmesh`.
- **Margem em pixels do tamanho final:** se a textura final é 128, a margem precisa ser ≥1–2 px **em 128** (≥4–8 px em 512),
  senão a redução mistura cor de ilhas vizinhas e aparece "costura colorida".
- **Ilhas grandes e retas** (frente do tronco, costas, rosto) leem melhor que dezenas de ilhas pequenas: cada borda de ilha
  vira serrilhado ao reduzir.

### 3.3 Assado do alto para o baixo

- Blender, Cycles, **Bake → Diffuse (só Color) → Selected to Active**, com **Cage** ou **Extrusion**: os raios saem da malha
  baixa e procuram a alta; com gaiola os erros nas juntas e dedos caem muito ([manual antigo do Cycles Bake](https://wiki.blender.jp/Doc:2.6/Manual/Render/Cycles/Bake)).
  Para cor por vértice do TRELLIS, o material da malha alta precisa ler o atributo de cor ("Color Attribute") ligado ao Base
  Color.
- **Assar também AO** e decidir: AO grande vai para a **cor de vértice** do PS1 (Gouraud, nº 1.5 acima); AO fino (dobra de
  roupa) pode ir multiplicado na textura com força baixa.
- **Assar direto no tamanho final ou em 4× o final** (512 para 128): acima disso é desperdício, porque a redução vai jogar fora.

### 3.4 O que fazer antes e durante a redução da textura

O nosso código hoje: `img.resize((128,128), Image.LANCZOS)` e depois `quantize(256, MEDIANCUT, dither=FLOYDSTEINBERG)`.
Problemas e alternativas:

1. **Lanczos borra e cria "halo"** (anel claro/escuro em borda forte). Alternativas, da mais simples à melhor:
   - **Área (box) + nitidez leve** (unsharp mask raio 0,5–1 px no tamanho final): menos halo que Lanczos.
   - **Moda/mediana por bloco** (cada pixel de 128 recebe a cor mais frequente do bloco 4×4 do 512): mantém traço fino e cor
     chapada; é o que ferramentas de "pixel art de verdade" fazem (o `unfake`, MIT, detecta a grade e reduz por moda/mediana:
     [PyPI unfake](https://pypi.org/project/unfake/); [artigo do autor](https://dev.to/jenissimo/how-to-tame-your-ai-pixel-art-3pk5)).
   - **Kopf, Shamir & Peers 2013, "Content-adaptive image downscaling"** (SIGGRAPH Asia, ACM TOG 32(6) 173): núcleos que se
     adaptam às bordas; mais nítido que Lanczos, sem anel, e os autores mostram que funciona para gerar pixel art. Há
     pseudocódigo público para implementar em Python/NumPy ([projeto](https://www.johanneskopf.de/publications/downscaling);
     [pseudocódigo](https://johanneskopf.de/publications/downscaling/paper/pseudocode.pdf)).
2. **Pré-processar no tamanho grande:** reduzir ruído da textura do TRELLIS (filtro bilateral/mediana) e **"posterizar" a
   pele e o pano em poucos tons** antes de reduzir. O ruído de alta frequência vira mancha a 128.
3. **Paleta:** median cut em RGB não é o melhor para pele e sombras escuras. Melhor: **k-means em espaço Lab (ou OKLab)**,
   com peso maior para os pixels do rosto; ou paleta **por região** (CLUT da pele, CLUT da roupa). Octree é rápido mas pior.
   Lembrar do 15 bits: a paleta final vira RGB555, então quantizar já pensando nos 32 níveis por canal.
4. **Dithering:** o PS1 já aplica o ordenado 4×4 nos polígonos com Gouraud/modulação (seção 1.1). **Floyd-Steinberg na
   textura** espalha pontos soltos que, com o mapeamento afim e a textura balançando, viram "chiado". Recomendo **sem
   dithering** na textura do personagem (com 256 cores sobra cor) ou, se faltar cor num degradê, **ordenado 4×4 leve** (que
   combina com o do hardware). Floyd-Steinberg só para imagem parada (capa, tela de título).
5. **IA local que converte imagem em pixel art fiel:** o Retro Diffusion tem extensão local para Aseprite (paga, licença no
   pacote, ainda por conferir) e o site usa modelos diferentes que não são distribuídos ([itch.io](https://astropulse.itch.io/retrodiffusion/comments?before=41)).
   Ferramentas abertas de **limpeza** (não geração): `unfake` (MIT) e PixelRefiner (MIT, navegador) ([GitHub](https://github.com/HappyOnigiri/PixelRefiner)).
   A DeAI PixelKit traz o RMBG-2.0, que é não comercial: fora. Não achei IA de "foto → pixel art" com pesos abertos e licença
   comercial clara que seja melhor que um bom algoritmo (Kopf/moda + paleta Lab) para textura de 128.

### 3.5 Medir a perda

- **Render das duas versões no mesmo enquadramento** (Blender, câmera fixa: frente, 3/4, perfil; e um plano "de jogo" a 3 m),
  **a 320×240**, sem filtro (Closest) na versão PS1 e com a textura já paletizada.
- Métricas por região, com máscaras tiradas do material/ilha (rosto, tronco, braços, pernas):
  - **SSIM** (scikit-image, BSD) — estrutura;
  - **LPIPS** (BSD-2, rede pequena; roda na CPU sem problema) — o quanto parece igual para o olho;
  - **ΔE médio em Lab** — o quanto a cor mudou (paleta).
- Comparar contra a referência certa: o **render do modelo alto reduzido a 320×240** (o que o PS1 poderia mostrar no melhor
  caso), não o render alto em 4K. Assim o número mede só o que o nosso fluxo perde.
- Guardar a tabela por personagem e por mudança; uma mudança só entra se o rosto melhorar sem piorar o corpo.

---

## 4. Como esconder as costuras das peças rígidas (resumo prático)

1. **Skinning fixo (1 osso por vértice) com a malha contínua** em vez de 11 peças soltas: no PS1 cabe (é só transformar cada
   vértice pela matriz do seu osso; a GTE faz isso), e a junta estica em vez de abrir. É a solução de "fim de geração" e a
   que mais melhora o visual. **Exige mudança no runtime e no formato .CHR** → é função nova, precisa de debate e aval
   (regra 1 do CLAUDE.md). Se já existir no runtime algo parecido (o .SKEL32 da captura, memória "Captura A, B e C"), vale
   conferir antes.
2. Sem mudar o runtime: **sobreposição** (a peça filha entra 1–2 cm na mãe), **tampa** (um anel/esfera de 6–8 triângulos no
   cotovelo/joelho com a cor da roupa), **roupa que cobre a junta** (manga e barra de casaco no modelo, o que combina com
   1997 e com a chuva) e **limite de ângulo** nas animações.
3. Na textura: pintar a **mesma cor chapada** nos dois lados da junta (sem detalhe atravessando o corte), para a costura não
   chamar o olho.

---

## 5. O que aplicar no NOSSO fluxo (priorizado)

Legenda: dificuldade P/M/G; "função nova" = precisa de debate e aval antes (regra 1).

| # | O quê | Onde | Dif. | Ganho esperado |
|---|---|---|---|---|
| 1 | **Medir antes de mudar:** script de render alto × PS1 a 320×240, SSIM/LPIPS/ΔE por região (rosto, tronco, membros) | Blender headless + Python | M | Sem isso, toda melhoria é palpite. Base de comparação para os itens abaixo. **Função nova** |
| 2 | **Trocar a redução da textura:** Lanczos → área+nitidez ou moda por bloco 4×4 (depois, Kopf 2013); e **tirar o Floyd-Steinberg** (sem dithering ou ordenado 4×4) | `tools/glb_para_ps1.py`, `tim8` e as linhas ~379/388 | P | Alto no rosto e nas bordas da roupa; sem halo nem chiado. Muda a saída de todos os personagens: rodar o gate |
| 3 | **Paleta melhor:** k-means em Lab/OKLab com peso no rosto, já em RGB555; opção de CLUT separada pele × roupa (dois materiais de 4 ou 8 bits) | `tim8` | P–M | Médio-alto na pele e nos tons escuros (o jogo é escuro: é onde o median cut mais erra) |
| 4 | **UV por importância + espelhada** no Blender: cortar em X=0, espelhar, escalar ilhas (rosto ×3–4, tronco ×1,5, pernas ×0,7, partes escondidas ×0,3), margem ≥2 px no tamanho final, ilhas grandes | script Blender (bmesh) no passo do Smart UV | M | O maior ganho de nitidez: 2× por espelho e 3–4× no rosto, sem custo no PS1 |
| 5 | **Assado com gaiola e só no 4× do final** (512 para 128), AO assado separado e levado para a **cor de vértice** (Gouraud) | script Blender | M | Textura mais chapada (reduz e paletiza melhor) e sombra que não borra |
| 6 | **Rosto no tamanho final:** gerar/limpar o retrato a 32–64 px (olhos, sobrancelha, boca com contraste exagerado, sombra do nariz), pela IA de imagem já liberada (regra 6) + limpeza por moda/paleta, e aprovação do usuário; o `--retrato` já existe no conversor | NanoBanana/FLUX + `--retrato` | M | O rosto passa a "ler" como o de MGS/Silent Hill em vez de borrão |
| 7 | **Decimação que protege o que importa:** Decimate com grupo de vértices (rosto, mãos, juntas) ou meshoptimizer `simplifyWithAttributes` depois da UV; laços garantidos nas juntas do rig | script Blender / Python | M | Silhueta e juntas melhores; dobra sem quebrar |
| 8 | **Juntas sem costura sem mexer no runtime:** sobreposição + tampas + roupa cobrindo | Blender (rig) | P–M | Visual das juntas melhora já |
| 9 | **Skinning fixo (1 osso por vértice) no runtime do PS1** | runtime C + .CHR + conversor | G | O maior salto nas juntas; **função nova**, risco de quebrar personagens existentes e o orçamento da GTE; precisa de debate |
| 10 | **Biblioteca de CLUTs por personagem** (trocar roupa/estado por paleta) | conversor + runtime | M | Variedade barata; **função nova** se o runtime não trocar CLUT hoje |

Ordem sugerida: **1 → 2 → 3 → 4 → 6 → 5 → 7 → 8**, medindo depois de cada uma; 9 e 10 só com aval.

**Riscos:** itens 2–4 mudam a aparência de todos os personagens já convertidos (Claire, Otis, Arthur) — reconverter e
reaprovar com o usuário. Kopf 2013 é mais lento (segundos por textura em NumPy; aceitável). LPIPS precisa do PyTorch (já
existe na máquina) e baixa pesos pequenos (precisa de autorização para baixar). Nada aqui depende de CUDA.

---

## 6. Fontes

- psx-spx, GPU (texture page, CLUT, dithering): https://psx-spx.consoledev.net/graphicsprocessingunitgpu/
- PSn00bSDK docs, cap. 1.3 Textures, TPages and CLUTs: https://www.breck-mckye.com/psnoobsdk-docs/chapter1/3-textures.html
- psxdev, "Dithering Differences?" (nocash): https://www.psxdev.net/forum/viewtopic.php?p=3383
- Pikuma, How PlayStation Graphics & Visual Artefacts Work: https://pikuma.com/blog/how-to-make-ps1-graphics
- David Colson, Building a PS1 style retro 3D renderer (nov/2021): https://www.david-colson.com/2021/11/30/ps1-style-renderer.html
- Wikipedia, Crash Bandicoot (character): https://en.wikipedia.org/wiki/Crash_Bandicoot_(character)
- Blog do Andy Gavin (Crash, PowerAnimator): https://all-things-andy-gavin.com/tag/poweranimator/
- Wikipedia, Lara Croft: https://en.wikipedia.org/wiki/Lara_Croft ; Shortlist: https://www.shortlist.com/entertainment/20-things-you-didnt-know-about-lara-croft/100797
- PlayStation Blog, FF VII Rebirth, evolução dos polígonos: https://blog.playstation.com/?p=390251
- Wikipedia, Vagrant Story: https://en.wikipedia.org/wiki/Vagrant_Story ; The Models Resource: https://models.spriters-resource.com/playstation/vagrantstory/
- Polycount (fórum): Retro 3D Art FAQ https://polycount.com/discussion/226167 ; How did artists rig/animate PS1 era characters https://polycount.com/discussion/182247 ; Workflow and tools of the Playstation era https://polycount.com/discussion/180178 ; MGS1 Case Study https://polycount.com/discussion/139243
- itch.io 32-bit jam, texture resolution / polygon count: https://itch.io/jam/32-bit-jam/topic/981913/texture-resolution-polygon-count
- Pixel Joint, Playstation One quality textures: https://pixeljoint.com/forum/forum_posts.asp?TID=9087&PID=119497
- Silent Hill decomp: https://github.com/SlickAmogus/silent-hill-decomp
- Turnpike North devlog, Creating Characters: https://leafthief.itch.io/turnpike-north/devlog/212151/creating-characters
- Theseus (tese), pipeline low-poly com textura pintada: https://www.theseus.fi/handle/10024/156811
- PSX Retro Tools (Blender): https://fawkek.gumroad.com/l/psx-retro-tools
- Cluly, PS1 Horror Texture Pack: https://cluly.itch.io/ps1-horror-texture-pack-silent-interiors
- Garland & Heckbert 1998: https://mgarland.org/files/papers/quadric2.pdf
- meshoptimizer: https://github.com/zeux/meshoptimizer/commit/66040c7d7595490620d92f9a757e03354a1e206c ; gltf-transform: https://gltf-transform.dev/modules/functions/interfaces/SimplifyOptions
- Instant Meshes (pyinstantmeshes): https://pypi.org/project/pyinstantmeshes/
- Blender/Cycles Bake (cage, extrusion): https://wiki.blender.jp/Doc:2.6/Manual/Render/Cycles/Bake
- Kopf, Shamir & Peers 2013: https://www.johanneskopf.de/publications/downscaling ; pseudocódigo: https://johanneskopf.de/publications/downscaling/paper/pseudocode.pdf
- unfake (MIT): https://pypi.org/project/unfake/ ; artigo do autor: https://dev.to/jenissimo/how-to-tame-your-ai-pixel-art-3pk5
- PixelRefiner (MIT): https://github.com/HappyOnigiri/PixelRefiner
- Retro Diffusion (comentários do autor sobre licença e modelo local): https://astropulse.itch.io/retrodiffusion/comments?before=41
