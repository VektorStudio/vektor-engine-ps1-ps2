# Prompt 01 — Criar um Jogo PlayStation 1 na Vektor Engine

Copie e adapte o texto abaixo para a sua IA:

> Leia `AGENTS.md`, `AI_CONTEXT.md`, `docs/SCRIPTS.md` e use `examples/demo_ps1/` (ou `examples/demo_ps1_2d/` para 2D) como referência estrutural.
>
> Crie um novo projeto PS1 em `projects/<NOME_DO_JOGO>` com:
> - Tema / gênero: `<descreva seu jogo aqui>`
> - `controls.json`, `game_flow.json`, `hud.json` validados contra `schemas/`
> - `eventos.ps1s` com a lógica inicial de salas, flags e mensagens
> - Respeite todas as restrições do PS1: **sem `float`/`double`** no código C do console (use ponto fixo Q12/Q16.16), **sem `malloc`** no laço do jogo e RAM <= 2 MB.
> - Use apenas fontes livres de `tools/fonts/` e texturas CC0 de `tools/texture_packs/`.
> - Ao final, rode os testes/validações disponíveis e me mostre a saída real.
