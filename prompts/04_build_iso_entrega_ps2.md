# Prompt 04 — Validar e Empacotar ISO PS2 em Modo Entrega

Copie e adapte o texto abaixo para a sua IA:

> Leia `AGENTS.md`, `AI_CONTEXT.md` e `GATES.md`.
>
> Revise o projeto PS2 em `projects_ps2/<NOME_DO_JOGO>` e verifique:
> 1. Se o build usa o modo entrega (`PS2_ENTREGA`), sem autotestes gráficos de boot que possam travar o Graphics Synthesizer em console físico.
> 2. Se o `SYSTEM.CNF` e o executável raiz usam ID único aleatório no formato `H<3-letras>_<3-digitos>.<2-digitos>`.
> 3. Se os orçamentos de memória, texturas e geometria cabem nos limites do PS2 real.
> 4. Rode as verificações disponíveis (`dotnet test` / `python tools/verify/verify.py`) e apresente a saída real.
