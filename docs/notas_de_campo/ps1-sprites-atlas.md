# PS1: o atlas dos sprites 2D

## Acima de 128 de lado, o atlas vai em 4 bits
- **O fato:** a página de textura da GPU do PS1 tem 64 palavras de largura, que são 128 texels de 8 bits ou 256 de 4 bits.
  Por isso o atlas de sprites de até 128x128 vai numa TIM de 8 bits (255 cores mais a transparente) e o maior vai em 4 bits
  (15 cores mais a transparente), com o aviso no build.
- **A prova:** `tests/Ps1Engine.Tests/Ps1SpritesTests.cs` (gate `dotnet`); o build de um projeto com um sprite de 3 quadros
  de 32x32 gerou `spr_00.tim` e a linha `{ "gato", "\ASSETS\TEXTURES\SPR_00.TIM;1", 3, ... }` no `sprites_data.c`
  (2026-10-18, item 56b).
- **Onde:** `src/Ps1Engine.Core/Sprites/Ps1Sprites.cs` (`Lado8Bits`, `Gerar`), `src/Ps1Engine.Core/Sprites/SpriteAtlas.cs`.
- **A armadilha:** uma arte com muitas cores num atlas grande perde cor na conversão para 4 bits. Pixele antes com
  `ps1cli sprite pixelar --cores 15` e olhe a prévia.
- **Fonte:** o formato TIM e o modo de textura de 4/8 bits como o PSn00bSDK usa (`sdk/`).

## A cor 0x0000 é a transparente
- **O fato:** na TIM, o texel cuja cor da CLUT é 0x0000 não é desenhado; o atlas põe a transparente na cor 0 e as opacas
  nas outras (alfa abaixo de 128 vira transparente).
- **A prova:** `tests/Ps1Engine.Tests/SpriteAtlasTests.cs` (`LowAlphaBecomesTransparentAndBigFramesAreRefused`).
- **Onde:** `SpriteAtlas.Montar` e `SpriteAtlas.Indexar`.
- **A armadilha:** um preto opaco de verdade não pode virar 0x0000: o conversor liga nele o bit STP (0x8000), que o
  deixa visível (`TimTextureCompiler.ConvertToBgr555`).
