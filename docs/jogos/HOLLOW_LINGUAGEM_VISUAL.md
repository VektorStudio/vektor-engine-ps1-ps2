# Hollow Creek: a linguagem visual (regras 6 e 7 do CLAUDE.md)

Toda imagem do NanoBanana (pelos agy do Docker) e todo asset 3D novo (TRELLIS.2 no ComfyUI, desde 02/11; antes o Hunyuan3D) seguem esta
página. O pedido de imagem leva sempre o **bloco de estilo** abaixo, sem mudar uma palavra, mais a descrição da cena.
As imagens aprovadas pelo usuário entram na lista de referências e passam a ir junto como referência de estilo.

## O mundo

Condado de Blackwood, Iowa, outubro de 1997, de noite. A fazenda dos Miller: estrada de terra, valeta, campo aberto
com mato alto, milharal, cerca de arame e mourões de madeira, postes de luz tortos, a casa de fazenda de madeira de
dois andares (tinta branca descascada, varanda coberta), o celeiro vermelho escuro, o quintal com tambores de óleo
e o sedã do Otis. Chuva fina o tempo todo, poças, neblina baixa. Nada de cidade, nada moderno, nada depois de 1997.

## O bloco de estilo (copiar igual em todo pedido)

```
Concept art for a 1997 PlayStation 1 survival horror game, rendered as an in-engine PS1 screenshot: low-poly
geometry with flat faces and hard edges, affine-warped low-resolution textures (64x64 to 128x128) with visible
pixels and 15-bit color banding, slight ordered dithering, no anti-aliasing, 320x240 framing. Night, light rain,
low dark fog that swallows everything beyond about 9 meters. Palette: desaturated blue-green darkness, wet browns
and rust, faded white paint; the only warm light is a yellow-white flashlight cone (255,236,190) and small warm
windows. No modern objects, no text, no logos, no people unless asked.
```

## Regras de forma (as mesmas para os modelos 3D)

- Low-poly de verdade: um objeto pequeno até ~150 triângulos, um móvel até ~300, um carro até ~220, a casa inteira
  até ~1200; personagens com as partes do corpo rígidas e retas (pedido do usuário, 01/11).
- Silhuetas simples e legíveis de longe; o detalhe vai na textura, não na geometria.
- As peças encaixam: porta dentro do vão da parede, telhado apoiado nas paredes, nada flutuando (o harness mede).
- A escala é real (metros): porta 2,0 x 0,9 m, pé-direito 2,6 m, mourão 1,3 m, carro hatch 3,8 m.

## Imagens para asset 3D (regra 7 do CLAUDE.md, 02/11)

Imagem que vai virar modelo é desenhada para a forma, a malha, a UV, a textura e o rig, não para impressionar.
O pedido leva o bloco de estilo igual e, logo depois, a frase que tira a parte de cena: "this overrides the scene
parts of the style block: no night, no rain, no fog, no flashlight, flat even lighting".

- **Personagem ou criatura (imagem de origem, regra 13):** uma figura, corpo inteiro da cabeça à sola, de frente e
  simétrica; braços retos de 35° a 45° do tronco, com vão de uma mão até a axila; pés um pouco além da largura dos
  ombros, com o fundo branco aparecendo entre as coxas até a virilha; mãos abertas, dedos juntos, palmas para as
  coxas, vazias; nenhum acessório no corpo nem nas mãos (chapéu, óculos, joia, relógio, bolsa, alça, cinto com
  bolsos, coldre, câmera, arma, lanterna viram assets à parte); roupa justa e curta nas juntas (casaco comprido que
  esconde a virilha não entra: fica até o quadril ou vira asset à parte, com a decisão do usuário); expressão
  neutra; fundo branco #FFFFFF, sem chão e sem sombra; luz chapada de frente. Quadrúpede: de lado ou 3/4, as quatro
  pernas retas e afastadas, cauda reta, sem arreio. A 02/11 (o rig da Claire e do Arthur) mostrou o custo de errar:
  pernas encostadas e o sobretudo na virilha puseram o quadril no lugar errado, e a axila colada abriu 21 cm no
  ombro ao mirar.

  O trecho do pedido (em inglês, depois do bloco de estilo):
  ```
  RIG POSE (mandatory, this image becomes a rigged 3D model): ONE figure, FRONT VIEW, full body head to soles,
  centered, symmetric, standing straight, head straight, neutral face, mouth closed. Both arms straight and spread
  40 degrees away from the torso, with a clear gap (wider than a hand) between each arm and the torso all the way up
  to the armpit. Hands open and flat, fingers together and straight, palms facing the thighs, EMPTY. Feet a little
  wider than shoulder width, pointing forward, legs straight, with white background clearly visible between the
  thighs all the way up to the crotch. NO accessories anywhere: no hat, no glasses, no jewelry, no watch, no gloves,
  no scarf, no bag, no strap, no belt pouch, no holster, no camera, no weapon, no flashlight, nothing held, nothing
  hanging. Tight clothing at the joints; nothing covers the neck, shoulders, armpits, elbows, wrists, crotch or knees.
  Plain pure white background (#FFFFFF), no floor, no ground shadow, flat even front lighting.
  ```
- **Item, objeto, móvel, veículo, construção:** sozinho e inteiro no quadro, sem nada na frente e sem cenário,
  de frente ou em 3/4 conforme o que mostrar melhor a forma; portas, tampas e rodas na posição de uso;
  fundo branco liso, luz chapada, sem neblina nem noite.
- **Folha de pintura (as vistas que viram textura):** a grade 2x2 de vistas-guia saída do nó
  `PSXVistasGuia` (frente | 90° / 180° | 270°), pintada por cima sem mover o contorno, cor chapada (albedo:
  sem sombra, sem brilho, sem direção de luz), mesmos tons nas quatro vistas, fundo branco. Referências:
  a grade, a imagem de origem aprovada e a folha de conceito. O contorno é medido (IoU ≥ 0,85 em cada quadro,
  e maior que o do espelho) antes de projetar; a vista torta é pedida de novo.

## Referências aprovadas

- `biblioteca_conceitos/hollow/referencias/estilo_provisorio_estrada.png` — **provisória** (01/11), até o usuário aprovar
  ou trocar: o primeiro teste do NanoBanana (a estrada, o hatch na valeta, o milharal e a fazenda). Vai como referência
  de estilo (`ImagePaths`) em todo pedido do lote 1.

O agy do Docker gera com a ferramenta `generate_image` (família Gemini Image) e aceita até 3 imagens de referência
(`ImagePaths`, caminho absoluto dentro do contêiner, `/work/...`). Testado em 01/11 na conta1.
