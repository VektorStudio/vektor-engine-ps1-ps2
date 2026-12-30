# A Cidade Abandonada: o bloco de contexto dos agentes agy (regras 6 e 10)

Todo pedido de imagem aos agy para este jogo leva, nesta ordem: o bloco abaixo, copiado igual, e depois o pedido. Quando
a filosofia do jogo for aprovada, este bloco passa a resumi-la, e muda no mesmo commit que ela.

```
GAME CONTEXT (follow it in everything you create): "A Cidade Abandonada", a dark fantasy medieval action game for the
PlayStation 2, played in first person. At midnight a lone armored warrior rides into a walled medieval town that is
completely abandoned: narrow cobblestone alleys, half-timbered houses with steep roofs, a tavern, a blacksmith, an
alchemist tower, Roman-style thermal baths with steam, a gothic church on a hill and a cemetery where skeletons rise.
Iron street lanterns with warm amber flames, green trees, fireflies, low mist. No living people. Mood: silent, lonely,
eerie, melancholic, never cartoonish, never modern, nothing gory. Art style: hand-painted PIXEL ART like 16-bit dark
fantasy games, rich dithering, visible chunky pixels, strong value contrast. Palette at night: deep indigo and violet
sky (#1b1733, #2c2350, #4a3a6b), cold moonlight blue (#6f86b8), dark wet stone (#3b3a40, #55535a), warm lantern amber
(#ffb347, #d9822b), dark timber (#3a2618), roof red-brown (#4a2e24), moss green (#2f5a2a), firefly yellow-green
(#d6f26b), magic cyan (#5ad1e6). Everything must read as authentic PS2-era low-resolution pixel textures.
```

## Como usar

- **Textura que repete (regra 11):** o pedido diz "seamless tileable square texture, tiles on all 4 edges, top-down
  straight view, no perspective, no shadows from outside, no text, no border". Ela vai para 128 × 128 com 8 bits.
- **Imagem de asset (regra 7):** o pedido acrescenta "this overrides the scene parts of the context: a single object,
  centered, plain white background, flat even lighting, no shadow, no effects".
- **Sprite do HUD (as mãos):** fundo branco liso, a figura inteira, para recortar depois.
