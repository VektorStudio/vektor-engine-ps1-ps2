# O depurador do PS1 (servidor MCP)

**Desde:** 2026-10-16.

Um servidor MCP que deixa o modelo (o Claude Code) inspecionar o PS1 emulado enquanto trabalha: a CPU, o COP0, a
memória, a VRAM e os registradores do hardware (GPU, DMA, interrupções, timers, SPU, CD, controle). Quando um jogo se
comporta errado, a ferramenta `diagnosticar` lê tudo, aplica as regras e escreve um relatório com os problemas, o que não
deu para saber e os limites do depurador. O modelo mostra o relatório ao usuário e os dois decidem o que fazer.

- **Código:** `tools/ps1debug/` (Python, só a biblioteca padrão). O servidor fica em `servidor_mcp.py`.
- **Registro no Claude Code:** `.mcp.json` na raiz do projeto (o servidor `ps1-depurador`).
- **Prova:** o gate `python tools/verify/verify.py depurador` (G7e) e os testes de `tools/verify/tests/test_ps1debug.py`
  (no gate `pytools`).

## Como ele lê o hardware

O emulador é o DuckStation, pelo servidor GDB dele (porta 2345). A opção `[Debug] EnableGDBServer = true` fica ligada
no `settings.ini` do DuckStation, por escolha do usuário. O servidor GDB só atende no próprio PC.

O servidor GDB do DuckStation lê os registradores da CPU, a RAM, o scratchpad e a BIOS. Ele pausa, continua, avança uma
instrução e põe breakpoints. **Mas não lê os registradores de E/S** (1F801000h em diante): responde com erro. Para eles,
o depurador usa a técnica de "chamar código" dos depuradores (`injetor.py`):

1. pausa a CPU (e, se ela parou no delay slot de um desvio, anda uma instrução);
2. guarda os registradores, uma área de 1 KB da RAM e o pedaço do scratchpad que vai usar;
3. escreve uma rotina MIPS curta nessa área, aponta o PC para ela, desliga as interrupções e põe um breakpoint no fim;
4. a CPU emulada executa a rotina: são as leituras de verdade que o jogo faria. O resultado sai pelo scratchpad;
5. devolve a RAM, o scratchpad e os registradores como estavam.

A VRAM é lida do mesmo jeito: a rotina pede à GPU a cópia VRAM → CPU (GP0 C0h) e lê o GPUREAD, em pedaços de 512
pixels. A GPU tem de estar livre (GPUSTAT bit 26) e o DMA dela parado. Para garantir isso, use antes
`rodar_ate` com `VSync`.

As portas que se consomem ao serem lidas ficam de fora: o RX do controle, a fila de respostas e de dados do CD, o
GPUREAD e os dados do MDEC. O modo dos timers só é lido quando pedido, porque ler zera os bits "atingiu".

## As ferramentas (36)

| Grupo | Ferramentas |
|---|---|
| Sessão | `sessao_abrir` (abre o DuckStation com o jogo de um projeto), `sessao_ligar` (a um DuckStation já aberto), `sessao_fechar`, `sessao_estado`, `pausar`, `continuar`, `passo` |
| Breakpoints | `breakpoint_por`, `breakpoint_tirar`, `rodar_ate` (até um endereço ou uma função do ELF) |
| CPU | `cpu_registradores`, `cop0` (SR e CAUSE decodificados), `desmontar` (MIPS e GTE, com os nomes do ELF), `pilha` (a cadeia de chamadas provável), `simbolo`, `conferir_executavel` (o ELF é o do jogo que roda?) |
| Memória | `ler_memoria`, `escrever_memoria` (pede confirmar), `scratchpad`, `procurar_memoria` |
| Hardware | `interrupcoes`, `dma`, `timers`, `gpu_status`, `vram_ler` (com a imagem em PNG), `vram_pixel`, `spu_estado`, `spu_vozes`, `cdrom_estado`, `controle_sio`, `memoria_controle`, `ler_porta` |
| Jogo | `tty` (as linhas do jogo), `amostrar_pc` (onde o jogo passa o tempo), `diagnosticar` (o relatório), `relatorios` |

Os bits de cada registrador são decodificados pelo psx-spx (`tools/ps1debug/hardware.py`), a documentação aberta do
hardware. O manual "PlayStation Hardware" da Sony (1998) serviu só para conferir a visão geral.

## O relatório do diagnóstico

O relatório fica em `tools/ps1debug/relatorios/` (fora do git). Ele traz:
- **os problemas**, cada um com a gravidade (erro, aviso ou informação), o porquê (a regra do psx-spx) e o que fazer;
- **o que não deu para saber** naquela sessão;
- **os limites do depurador**, que são as dívidas dele.

As regras de hoje:
- a CPU no tratador de exceções, com o tipo da exceção e o BadVaddr;
- o jogo preso numa só função em 8 amostras, que pode ser uma espera de Sync ou um laço;
- o PC fora do código e a pilha fora da RAM;
- o VBLANK mascarado e as interrupções desligadas;
- o erro de barramento do DMA e os canais ocupados;
- a tela desligada;
- a SPU desligada, no mudo ou com o volume zero;
- o ELF diferente do jogo;
- as linhas FAIL e timeout no TTY.

## Os limites (dívidas)

- O GDB do DuckStation não entrega o EPC. Numa exceção, o PC aponta para o tratador; o RA, o k0/k1 e o BadVaddr ajudam.
- Os registradores de E/S passam pela rotina injetada. Ela usa a CPU emulada por alguns ciclos, com as interrupções
  desligadas.
- Ler a VRAM inteira (1024 x 512) leva cerca de 15 segundos (são 1024 injeções). Um retângulo pequeno leva frações de
  segundo.
- Só o PS1. O PS2 roda no Play! e no PCSX2, que têm outras portas de depuração.

## Exemplo

O gate abre o jogo, espera o TTY dizer onde a fonte foi posta na VRAM (`FONTLOAD OK PIXEL img=832,0`) e confere que a
leitura da VRAM acha o desenho da fonte nesse lugar. Essa é a referência independente da leitura. O resultado de
2026-10-16:
- o ELF confere com a RAM;
- o PC está em `VSync`;
- o GPUSTAT vale `1402000Dh` (320x240, NTSC, tela ligada);
- o VBLANK está pendente e ligado;
- a SPU está ligada, com volume 100%;
- a área da fonte veio com 36 cores e as duas telas com 48;
- o diagnóstico não achou nenhum problema.
