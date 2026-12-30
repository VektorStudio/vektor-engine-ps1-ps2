# Automação do DuckStation (tarefa T5.1)

Método testado em 2026-10-09 com o **DuckStation 0.1-12070-g4122fed9a** e o BIOS SCPH-1001.

## 1. Linha de comando (confirmada com `-help`)

```
duckstation-qt-x64-ReleaseLTCG.exe -batch -fastboot -nogui -- <arquivo.cue>
```

| Opção | Efeito |
|---|---|
| `-batch` | Encerra o emulador quando a emulação para |
| `-fastboot` | Pula a animação do BIOS (o BIOS continua lendo o `SYSTEM.CNF` do disco e carregando o EXE) |
| `-nogui` | Não mostra a janela principal; só a janela do jogo |
| `--` | Tudo depois é o nome do arquivo (necessário porque o caminho tem espaços) |

Também existe `-exe <arquivo>`, que carrega um PS-X EXE direto sem disco. **Não usamos**, porque queremos provar que a imagem de CD dá boot.

## 2. Saída TTY do jogo

A configuração do usuário (`%LOCALAPPDATA%\DuckStation\settings.ini`) já tem:

```
[BIOS]
TTYLogging = true
[Logging]
LogToFile = true
LogLevel = Info
```

Com isso, tudo o que o jogo imprime com `printf` (função A(3Fh) da BIOS) aparece em `%LOCALAPPDATA%\DuckStation\duckstation.log` com o prefixo `I/TTY:`. A esteira **não altera** essas configurações; se elas não estiverem assim, o `verify.py emulator` devolve SKIP (que não aprova) explicando o motivo.

## 3. Marcadores impressos pelo jogo (`projects/MeuJogoPS1/src/main.c`)

| Marcador | Quando |
|---|---|
| `PS1ENGINE:INIT_BEGIN` … `PS1ENGINE:INIT_SCENE_MEMCARD_OK` | Etapas do `Ps1_InitSystem` (localizam travamentos) |
| `PS1ENGINE:BOOT_OK` | Início do laço principal |
| `PS1ENGINE:FB_PROBE frame=120 pixels=N desenhados=M` | No quadro 120, o jogo lê de volta da VRAM (`StoreImage`) o buffer recém-desenhado e conta os pixels diferentes da cor de fundo |
| `PS1ENGINE:FB_COLOR bgr555=0xXXXX pixels=N` | Histograma das cores encontradas pela sonda |
| `PS1ENGINE:FRAME N` | A cada 60 quadros |

A sonda de framebuffer substitui a captura de tela: ela não depende da janela do emulador estar visível e não registra nada da área de trabalho do usuário.

## 4. Saída real registrada

```
I/TTY: BOOTSTRAP LOADER Type C Ver 2.1   03-JUL-1994
I/TTY: setup file    : cdrom:SYSTEM.CNF;1
I/TTY: BOOT =	cdrom:\MAIN.EXE;1
I/TTY: EXEC:PC0(8001d840)  T_ADDR(80010000)  T_SIZE(00010800)
I/TTY: PS1ENGINE:INIT_BEGIN
I/TTY: PS1ENGINE:INIT_GPU_GTE_PAD_OK
W(ExecuteCommand): Incorrect parameters for command 0x02 (Setloc), expecting 3-3 got 1
I/TTY: PS1ENGINE:INIT_ASSETS_OK
I/TTY: PS1ENGINE:INIT_SPU_OK
W(BeginCommand): Cancelling pending command 0x0A (Init) for new command 0x0E (Setmode)
I/TTY: PS1ENGINE:INIT_CD_OK
I/TTY: PS1ENGINE:INIT_SCENE_MEMCARD_OK
I/TTY: PS1ENGINE:BOOT_OK
I/TTY: PS1ENGINE:FB_PROBE frame=120 pixels=76800 desenhados=76800
I/TTY: PS1ENGINE:FB_COLOR bgr555=0x1042 pixels=69058      <- fundo do menu (POLY_F4 em tela cheia)
I/TTY: PS1ENGINE:FB_COLOR bgr555=0x7FFF pixels=1775       <- texto (fonte da BIOS)
I/TTY: PS1ENGINE:FB_COLOR bgr555=0x0821 pixels=1494
I/TTY: PS1ENGINE:FB_COLOR bgr555=0x3CE4 pixels=4372       <- barra de seleção do menu
I/TTY: PS1ENGINE:FB_COLOR bgr555=0x1C62 pixels=101
I/TTY: PS1ENGINE:FRAME 180
```

Os avisos `W(...)` do DuckStation sobre `Setloc` e comandos cancelados são do driver de CD do jogo (bug R-09, fase F9).

## 5. Uso pela esteira

```
python tools/verify/verify.py emulator [--cue <cue>] [--seconds 25] [--marker TEXTO ...]
```

PASS somente se todos os marcadores aparecerem num log gravado durante esta execução **e** a sonda mostrar pixels desenhados em pelo menos 2 cores. Timeout = FAIL. O processo do emulador é sempre encerrado.
