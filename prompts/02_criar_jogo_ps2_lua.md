# Prompt 02 — Criar um Jogo PlayStation 2 3D com Lua 5.4

Copie e adapte o texto abaixo para a sua IA:

> Leia `AGENTS.md`, `AI_CONTEXT.md`, `engines/ps2/modelo3d/src/script.h` e use `examples/demo_ps2/` como referência.
>
> Crie um novo projeto PS2 3D em `projects_ps2/<NOME_DO_JOGO>` com:
> - `ps2projeto.json` válido segundo `schemas/ps2projeto.schema.json`
> - `scripts/jogo.lua` implementando `iniciar()` e `quadro(n)` usando somente funções reais expostas em `engines/ps2/modelo3d/src/script.h` (não invente APIs)
> - Objetivo de gameplay: `<descreva a mecânica desejada>`
> - Respeite os limites de VRAM do GS (4 MB) e memória EE/IOP.
> - Ao final, valide a sintaxe dos JSONs e do Lua e informe os comandos exatos para gerar a ISO em modo entrega.
