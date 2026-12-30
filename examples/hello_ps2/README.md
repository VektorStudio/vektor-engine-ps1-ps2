# Exemplo mínimo — PlayStation 2 (`hello_ps2`)

Esqueleto mínimo compatível com a estrutura da **Vektor Engine PS2** (`modelo3d` + script Lua 5.4 embutido no build).

## Arquivos incluídos
- `ps2projeto.json` — manifesto do projeto PS2 3D (`modelo3d`, VU1).
- `scripts/jogo.lua` — script Lua 5.4 com `iniciar()` e `quadro(n)` mostrando a posição do jogador no HUD e retornando ao início com Triângulo.

## Como usar
1. Copie esta pasta para `projects_ps2/HelloPs2` (ou abra no **Vektor Studio**).
2. Configure a toolchain PS2 (`ps2dev/ps2sdk`) conforme [`deps.manifest.json`](../../deps.manifest.json).
3. Gere a ISO em modo entrega (`PS2_ENTREGA`) via Studio ou `ps1cli ps2 iso`.
