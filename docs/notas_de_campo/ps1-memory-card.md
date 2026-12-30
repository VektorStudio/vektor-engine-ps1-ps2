# PS1: memory card pela BIOS com o PSn00bSDK

## O cartão só responde com o kernel no controle das interrupções
- **O fato:** o PSn00bSDK pendura o tratador de interrupções dele no kernel (`HookEntryInt`, no `RestartCallback` de
  `sdk/src/psxetc_interrupts.c`) e manda a BIOS não confirmar o VBlank nem os timers (`ChangeClearPAD(0)`,
  `ChangeClearRCnt(n, 0)`). O driver de cartão da BIOS (as funções de arquivo em `bu00:`, `_card_info`, `_card_load`)
  fica sem o que precisa: com a CPU no tempo do console, o `_card_info` devolve o evento de "sem resposta" e o `open`
  falha (criar devolve -1, ler o arquivo que existe dá "não achado").
- **A prova:** 23/10/2026, DT-423. No DuckStation em modo Interpretador (a CPU fiel), o `MCTEST` dava
  `save=-4 load=-3 passo=2 bios=-1` e o diagnóstico `_card_info` dava o evento de timeout; no modo Recompiler sem o cache
  de instruções simulado (a CPU mais rápida que o console) passava. Com o `StopCallback` em volta de cada operação de
  cartão, o `MCTEST` passa no Interpretador (`OK run=3`).
- **Onde:** `MemCard_BiosBegin`/`MemCard_BiosEnd` em `projects/MeuJogoPS1/src/memcard.c` (o gravar, o ler e o `_bu_init`
  já usam; o teste do diretório no `main.c` também); `BiosComeca`/`BiosTermina` no `projects/MeuJogoPS1_2D/src/tela2d_ps1.c`.
- **A armadilha:** os gates rodam com `RecompilerICache = false`, e aí o cartão parece funcionar. Toda chamada nova de
  cartão (`open`/`read`/`write`/`firstfile`/`erase` em `bu00:`) tem de ficar entre o `Begin` e o `End`. Durante elas o
  VSync do SDK, o CD e os callbacks param: não chamar `VSync()` lá dentro, e terminar a GPU antes (o `Begin` faz o
  `DrawSync`).
- **Tentativas que não resolveram:** iniciar o cartão antes do `StartPAD`; iniciar antes do SPU e do CD; o `_bu_init`
  fora da seção crítica e depois de 4 VSyncs; deixar a IRQ 7 sem confirmar no tratador do SDK (o jogo trava).
- **Fonte:** o código do `psxetc_interrupts.c` do SDK do projeto e as descrições das funções B(4Ah), B(4Bh), A(70h),
  B(19h) e B(5Bh) do psx-spx (com as minhas palavras).
