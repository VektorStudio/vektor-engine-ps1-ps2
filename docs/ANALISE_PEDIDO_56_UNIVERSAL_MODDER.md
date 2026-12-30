# Item 56: o "universal-modder" (2026-10-18), análise

Pedido do usuário: "Coloque na fila e implemente dentro da engine do ps1 e ps2 em um módulo separado e aplique somente as
skills do claude, editores e a claude e plugins claude", sobre a pasta `Downloads\universal-modder-main`.

## O que é a pasta

Um kit (licença MIT, © 2026 Rehan e colaboradores) para **modificar jogos de PC que já existem** (Terraria, Minecraft,
Skyrim, Unity, Unreal...) com um agente de IA. Tem 678 arquivos, 32 MB:

- 12 skills (`.claude/skills/`, repetidas em `.agents/skills/` para outros agentes);
- o plugin do Claude Code (`.claude-plugin/plugin.json` e `marketplace.json`), os 3 agentes (`agents/`) e um gancho
  `SessionStart` que põe o `bin/um` no PATH;
- o programa `um` em Python (sprites, render 3D pelo Blender, vídeo, automação de janelas do Windows, a base de notas);
- as configurações para o Codex, o Cursor, o OpenCode e o VS Code, e o MCP da fal.ai (nuvem paga, com chave);
- `knowledge/` (notas de como outros jogos de PC foram modificados) e `examples/` (mods prontos de jogos de PC).

Ele **não** tem nada para criar jogos de PS1 ou PS2. A parte de console (`retro-decomp.md`) fala de decompilar jogos
comerciais e de hacks de ROM, que não é o que esta engine faz.

## "Só o do Claude": o que fica e o que sai

| Parte | Decisão | Por quê |
|---|---|---|
| Skills do Claude e o formato de plugin do Claude Code | **Fica** (como modelo) | É o pedido. As skills viram skills da engine, em português, apontando para o `ps1cli` e o `verify.py` |
| `.agents/`, `.codex*`, `.cursor*`, `plugins/opencode`, `.vscode/mcp.json` | Sai | Não são do Claude |
| MCP e skill da fal.ai (`fal-assets`, `um fal`) | Sai | Nuvem paga com chave de API; a engine usa as IAs locais (Produção IA). O usuário já recusou modelos fora dessa regra |
| `mod-any-game`, `port-a-mod`, `mashup-mods`, `game-recon`, `knowledge/`, `examples/` | Sai | Servem para modificar jogos de PC de terceiros, não para criar jogos de PS1/PS2 |
| `game-research-websearch` | Sai | Pesquisa genérica na web; o Claude já faz isso |
| O gancho `SessionStart` que mexe no PATH | Sai | Muda o ambiente de toda sessão; a engine não precisa do `um` |
| `um win` (dirigir janelas de jogos de PC) | Sai | A engine já testa pelo emulador: os autotestes, a fita e o depurador MCP do PS1 (DuckStation) |

## O que já existe na engine (não repetir)

- Paleta e dithering para TIM: `src/Ps1Engine.Core/Assets/Textures/TimTextureCompiler.cs` (`QuantizeAndDither`).
- Sprites do PS1 e do PS2 a partir das pastas: `src/Ps1Engine.Core/Sprites/Ps1Sprites.cs`,
  `src/Ps1Engine.Core/Ps2/Ps2Sprites.cs`, `SpriteAtlas.cs`; a engine 2D do item 51 (51d/51e).
- Material da Sony e BIOS fora do repositório: o gate `material`. Testes no emulador: os gates `emulator` e `ps2` e a fita.
- Vídeo: `src/Ps1Engine.Core/Video/Editing/EditRenderer.cs` (FFmpeg) e a aba de vídeo.
- Personagens e objetos 3D pelas IAs locais (Produção IA, Hunyuan3D, TripoSR, Stable Fast 3D).

## A proposta: o módulo "Claude da engine" (56a–56e)

Um plugin do Claude Code **só desta engine**, em pasta própria (`claude/plugin-engine-ps/`: `.claude-plugin/plugin.json`,
`skills/`), também carregado como skills do projeto, para que qualquer Claude (no PC, no container Linux ou no modo
remoto) saiba trabalhar na engine do jeito das regras do `CLAUDE.md`. Código novo só onde a engine não tem.

| Parte | O que é | Base no universal-modder | Código novo? | Tamanho |
|---|---|---|---|---|
| **56a** | O plugin e 5 skills de texto: `jogo-ps1`, `jogo-ps2` (criar, compilar, testar, ISO pelo `ps1cli`), `gates-e-provas` (nada é pronto sem gate, o lock do emulador, nunca misturar PS1 e PS2), `formatos-ida-e-volta` (TMD, TIM, TIM2, VAG: provar um formato lendo de volta o que se gravou), `publicar-jogo` (antes de soltar a ISO: gate `material`, créditos, aviso de IA, sem BIOS) | `reverse-engineering` (prova de ida e volta), `publish-mod`, a estrutura das skills | Não (texto + o `plugin.json`) | P |
| **56b** | `ps1cli sprite`: recortar o fundo, aparar, encaixar no quadro sem borrar, pixelar numa paleta de 16 ou 256 cores (reusa o `QuantizeAndDither`), contorno, folha e fatiamento de sprites, prévia ampliada; saída direto em TIM (PS1) e na textura do PS2, para a engine 2D do item 51 | `um/sprite.py` (MIT: reescrito em C#, com o crédito) | Sim, C# em `Ps1Engine.Core/Sprites/` + testes | M |
| **56c** | `ps1cli sprite render3d`: um modelo .glb da engine vira sprites em 8 direções (ou 2, de lado) pelo Blender do PC, com as animações, para os inimigos 2D tipo Doom e para a engine 2D | `um/render3d.py` | Sim (script do Blender + o comando) | M |
| **56d** | Notas de campo locais (`docs/notas_de_campo/`): o que se aprendeu do hardware do PS1 e do PS2 (versão, prova, armadilha), com a skill que manda ler antes e escrever depois. Sem envio para fora | `share-field-notes` (sem o envio ao repositório público) | Não (texto) | P |
| **56e** | O vídeo vitrine do jogo: gravar o emulador, escolher os trechos e montar com títulos e música pelo `EditRenderer` que já existe | `showcase-video`, `um/video.py` | Pouco (reusa o FFmpeg) | M |

Sugestão de ordem: 56a → 56b → 56d → 56c → 56e.

## Riscos e o que pode quebrar

- **Nada do motor do console muda**: é ferramenta do PC e texto. O 56b/56c só gera TIM e texturas pelos conversores que
  já existem, então os gates `assets`, `game` e `ps2` continuam valendo.
- As skills mandam nos próximos agentes: elas **não podem** contradizer o `CLAUDE.md` (debater antes, gate com saída real,
  não inventar valores). Escrevo citando as regras, sem regra nova.
- O 56c depende do Blender instalado (fica no PC; no container Linux dá SKIP, como o teste de oclusão).
- Download: nenhum. A licença MIT pede manter o aviso de copyright onde o código for adaptado.
- Não copio o `knowledge/`, os `examples/` nem o MCP da fal.

## A decisão do usuário (2026-10-18) e o que foi feito

Aval de **56a, 56b, 56d e 56e**, com o módulo como plugin e também como skills do projeto. O **56c** ficou de fora.

- 56a: `claude/plugin-engine-ps/` (`.claude-plugin/plugin.json`, `skills/`), o `claude/.claude-plugin/marketplace.json` e a
  cópia em `.claude/skills/` por `tools/claude/sincronizar_skills.py` (o gate `docs` reprova se as duas diferem). Além das 5
  skills da proposta, entraram as das partes aprovadas: `notas-de-campo`, `sprites-2d` e `video-vitrine`.
- 56b: `src/Ps1Engine.Core/Sprites/SpriteFerramentas.cs` e `src/Ps1Engine.Cli/ProgramSprite.cs`; testes em
  `tests/Ps1Engine.Tests/SpriteFerramentasTests.cs`. Prova: um projeto de PS1 e um de PS2 com o mesmo sprite de 3 quadros
  feito pelo `ps1cli sprite projeto` compilaram, com o atlas no `sprites_data.c` (PS1, `spr_00.tim`) e no `sprites_ia.c` (PS2).
- 56d: `docs/notas_de_campo/` (o modelo e a primeira nota, o atlas dos sprites do PS1).
- 56e: `src/Ps1Engine.Core/Video/Vitrine.cs` e `src/Ps1Engine.Cli/ProgramVitrine.cs`; testes em
  `tests/Ps1Engine.Tests/VitrineTests.cs` (a montagem de verdade pelo FFmpeg do projeto). O som do jogo não é gravado (o
  gdigrab só pega a imagem); a gravação é só no Windows.

## O 56c (aval de 2026-10-19)

- `ps1cli sprite render3d <modelo.glb> <projeto> <nome>`: o Blender do PC (sem janela, `tools/sprites/render3d_blender.py`)
  desenha o modelo com as **animações do próprio .glb** (os clipes `parado`, `andar`... do jogo; o `um/render3d.py` inventa
  o movimento), em 8 direções (`--direcoes 8`, de 45 em 45 graus) ou 2 de lado (`--direcoes 2`: `direita` e `esquerda`),
  numa escala e num eixo só para todos os quadros. O C# (`src/Ps1Engine.Core/Sprites/SpriteRender3d.cs`) reduz cada
  quadro pela média (o Blender desenha 4 vezes maior), deixa o alfa duro, põe **uma paleta só** em todos os quadros
  (`--cores 15` cabe na CLUT de 4 bits do PS1) e grava uma pasta de sprite comum por animação e direção:
  `assets/sprites/<nome>_<animação>_d0` (de frente) ... `_d7`, ou `_direita`/`_esquerda`, mais o `<nome>_render3d.json`. A
  altura do sprite no jogo sai da escala do Blender.
- Provas: `tests/Ps1Engine.Tests/SpriteRender3dTests.cs` (a montagem com PNG feitos no teste: a escala única, a paleta única,
  uma pasta por animação e direção; e o caminho inteiro com o Blender 5.0 do PC e o personagem de teste da engine, os 3
  clipes em 2 direções, com o atlas montado). À mão: o jogador do Farol (`andar` e `parado` em 8 direções, 32x48, 15 cores)
  em 13 s.
- O que **não** foi feito (função nova, precisa de aval): o jogo escolher sozinho a direção pelo ângulo da câmera, e caber
  mais de 8 pastas (cada pasta é um atlas e o PS1 e o PS2 aceitam até 8 por jogo; uma animação em 8 direções já usa os 8).
  Fica como **DT-340**. O comando avisa quando o projeto passa de 8.
- A skill `sprites-2d` ganhou a seção do `render3d` (e a cópia em `.claude/skills/`).
