# Exemplo mínimo — PlayStation 1 (`hello_ps1`)

Esqueleto mínimo compatível com a estrutura da **Vektor Engine PS1** (sem assets proprietários nem BIOS).

## Arquivos incluídos
- `eventos.ps1s` — script da VM de eventos do PS1 (`quando entrar_sala`, `ligar_flag`, `mensagem`).
- `controls.json` — mapeamento padrão do controle PS1.
- `game_flow.json` — fluxo básico de telas (título → jogo).
- `hud.json` — configuração mínima de HUD.

## Como usar
1. Copie esta pasta para `projects/HelloPs1` (ou abra no **Vektor Studio**).
2. Configure a toolchain PS1 (`mipsel-none-elf-gcc`) conforme [`deps.manifest.json`](../../deps.manifest.json).
3. Compile via Studio ou CLI (`ps1cli`).
