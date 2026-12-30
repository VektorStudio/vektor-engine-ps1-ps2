# Hollow Creek: o bloco de contexto dos agentes agy (regras 6 e 10 do CLAUDE.md)

Todo pedido aos agentes agy (Gemini, pelo agent-bridge) para o Hollow Creek leva, **nesta ordem**:
1. o bloco de contexto abaixo, copiado igual;
2. o bloco de estilo de `docs/jogos/HOLLOW_LINGUAGEM_VISUAL.md`, também igual;
3. o pedido em si.

O bloco resume a filosofia e a lore de `projects/ValeDoEspinho/FILOSOFIA_DO_JOGO.md`, para o modelo seguir o mesmo padrão
em imagens, textos e qualquer outra criação. Quando a filosofia mudar, este bloco muda no mesmo commit.

## O bloco de contexto (copiar igual)

```
GAME CONTEXT (follow it in everything you create): "Hollow Creek: The Miller Farmhouse", a 1997 PlayStation 1 survival
horror game. October 1997, Blackwood County, rural Iowa, USA, a stormy night with constant rain, mud and thunder. A TV
reporter, Claire Dawson (26, black chin-length bob with side-swept fringe, beige double-breasted trench coat with belt,
dark jeans, olive-green ankle boots), and her cameraman Arthur (short brown hair and beard, green-and-navy plaid flannel
shirt, tan photographer vest, shoulder video camera) investigate the disappearance of college student Hannah Meyer (22,
long brown hair, burgundy varsity jacket with cream sleeves). Their 1990 hatchback crashes into a ditch on County Road 9
after hitting a spiked chain, and they reach the Miller farm: a decaying two-story white clapboard farmhouse with a
rotten porch, a rusty windmill, a faded red barn and a stone storm cellar. The farm belongs to Otis "The Hog" Miller (54,
huge obese butcher, stitched pig-leather mask, filthy shirt, blood-soaked butcher apron, suspenders, rubber boots; he
never speaks, only grunts). The horror is human and suggested (darkness, sounds, silhouettes in lightning), never
supernatural, never cartoonish, never modern: nothing made after 1997 (no phones, no flat screens, no LEDs). Mood:
dark, wet, human. Palette: desaturated blue-green darkness, wet browns and rust, faded white paint, dark blood red
(#7F1D1D); the only warm light is a yellow-white flashlight cone and small warm windows. Everything must look like real
1997 PS1 low-poly assets with low-resolution pixel textures, consistent with the approved reference images.
```

## Como usar

- **Imagens (regra 6):** o contexto, depois o bloco de estilo e o pedido. Para a imagem de asset (regra 7), o pedido
  acrescenta "this overrides the scene parts of the style block: no night, no rain, no fog, no flashlight, flat even
  lighting".
- **Textos (diálogos, notas, roteiro):** o contexto e o pedido, mais a seção 3 inteira de `FILOSOFIA_DO_JOGO.md`, que
  traz o tom de cada personagem, como se conta e o que nunca acontece. Os textos do jogo saem em português, sem acento,
  em até 3 linhas de ~32 letras.
- **Referências:** sempre que couber, as imagens aprovadas vão junto (`ImagePaths`, até 3).
