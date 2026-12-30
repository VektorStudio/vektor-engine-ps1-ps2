# Auditoria da engine do PS1: o registro mestre

**Versão do registro:** 4 (16/11/2026: o ERR-006 corrigido; a versão 3 trouxe as cinco primeiras correções do A01; a versão 2 fechou a leitura do A01, a 1 abriu o
registro). **Pedido do usuário:** o "Prompt mestre: auditoria, reconstrução e evolução da
engine PlayStation 1" (16/11), na frente da fila. **Regras do prompt que valem aqui:** só leitura até o usuário aprovar
cada correção; severidade e confiança separadas; nada inventado (registrador, endereço, limite, resultado); PS1 só; um
teste para cada achado; este arquivo é o registro oficial, atualizado no fim de cada bloco, e nenhum achado é apagado
(o refutado vira REJEITADO, com o porquê).

## 1. O estado de partida

| Item | Valor |
|---|---|
| Repositório | `vektor-engine-ps1-ps2` (git), ramo `teste/claire-em-codigo` |
| Commit de partida | `6d3710b9` (16/11/2026 01:40), com mudanças locais não commitadas de outras sessões (a bancada, o fumante e assets de outros jogos) |
| A exportação em blocos | `codigo_fonte_partes/ps1_blocos/` (gerada em 16/11 02:13 do mesmo commit): 335 arquivos em 32 blocos; o mapa em `PS1_00_LEIA_PRIMEIRO.txt` |
| A engine | `engines/ps1` (src e include): a engine única desde o P07 (14/11) |
| Os jogos | `projects/MeuJogoPS1`, `CasaFechada`, `Task_Fools`, `FarolDoPs1` (na engine única); `ValeDoEspinho` (o Hollow) e `MeuJogoPS1_2D` ainda com a cópia própria da engine (a fusão é o resto do P07) |
| O SDK | o fork do PSn00bSDK em `sdk/` (include e src) e o `runtime/` |
| A auditoria anterior | 27 blocos de uma exportação mais antiga (a numeração não bate com a de agora); o registro dela **não está no repositório**: o que existe é o catálogo que o usuário colou na seção 22 do prompt. Cada item do catálogo é tratado como **a revalidar** |

**Cuidado com as duplicatas:** o Hollow e o jogo 2D têm a engine copiada; o `engines/ps1/terceiros/referencias` traz
código de terceiros só de referência (não compilado). A auditoria lê a `engines/ps1` como a engine, e na cópia do Hollow
confere só o que difere dela (uma correção na engine não corrige a cópia, e vice-versa).

## 2. O plano: a auditoria por subsistema, na ordem de prioridade do prompt (seção 29)

A exportação em 32 blocos segue as pastas, não os subsistemas. A auditoria anda pelos subsistemas, lendo os arquivos
direto do repositório (com as linhas certas) e citando o bloco da exportação onde cada arquivo está.

| Bloco da auditoria | Subsistema | Arquivos principais | Prioridade |
|---|---|---|---|
| A01 | Memória, linker, pilha, ABI, libc, setjmp | `ps1_custom.ld`, o startup, `sdk/src/ps1_setjmp.s`, `sdk/include/setjmp.h`, `ps1_libc.c`, `libc_vsprintf.c`, `stack_guard.c` | 1 |
| A02 | Matemática fixa e GTE | `math_fix.h`, `ps1_libgte.c`, `psxgte_isin.c`, `inline_s.inc`, `psxgte.h` | 1 |
| A03 | Os leitores de dados: TMD, TIM, PCHR, o blit | `room_render.c` (`Tmd_Bind*`), `scene_manager.c`, `screen_fx.c`, `character.c` | 1 |
| A04 | As máquinas virtuais | `script_vm.c`, `ai_vm.c` | 1 e 3 |
| A05 | CD, ISO, streaming, assets, discos | `cd_stream.c`, `assets.c`, `discos.c`, `psxcd_*.c` | 2 |
| A06 | FMV, STR, MDEC | `fmv.c`, `filme_q12.c`, o DecDCT do SDK | 2 |
| A07 | SPU, XA, música, vozes | `spu_audio.c`, `music.c`, `sound_bank.c`, `psxspu_common.c`, `cd_audio.c` | 2 |
| A08 | GPU, DMA, OT, pools, fontes, HUD, 2D | `psxgpu_common.c`, `psxgpu_font.c`, `font.c`, `health_hud.c`, `options.c`, `nucleo2d.c` | 2 e 4 |
| A09 | Personagens, animação, colisão, navegação, combate, save | `character.c`, `collision.c`, `nav.c`, `game_combat.c`, `memcard.c` | 3 |
| A10 | Câmera, clima, partículas, efeitos, luz | `camera_follow.c`, `weather.c`, `impact.c`, `room_render.c` (luz e lanterna) | 4 |
| A11 | Ferramentas, Makefiles, pipeline de assets | os Makefiles, os geradores dos jogos (`gerar_musicas.py`, `gerar_sons.py`), o `autor_farol.csproj` | 6 |
| A12 | A qualidade audiovisual pelo emulador | as fotos e o som de cada jogo (regra 20) | 4 |

Cada bloco termina com: o inventário lido, os achados (`PS1-AXX-ERR-NNN`, `-SUS-` para suspeita, `-OPT-` para
otimização), as duplicidades conferidas, os testes propostos e feitos, e este registro atualizado e conferido.

## 3. O que já foi conferido (16/11, só leitura)

| ID | Item do catálogo antigo | Resultado agora | Severidade | Confiança |
|---|---|---|---|---|
| PS1-A01-SUS-001 | Bloco 26 antigo: a ordem do `JumpBuffer` (`sdk/include/setjmp.h`: `ra, sp, fp, s0-s7, gp`) diverge da do assembly (`sdk/src/ps1_setjmp.s`: `s0-s7, gp, sp, fp, ra` nos offsets 0 a 44) | **A divergência existe.** O `setjmp` e o `longjmp` usam a mesma ordem entre si (salvam e restauram certo) e o tamanho bate (12 palavras); só quebra quem ler um campo pelo nome (`buf->ra`) ou passar o buffer à BIOS (`HookEntryInt`, que o comentário do `setjmp.h` diz ser o contrato). Nenhum dos três (`setjmp`, `longjmp`, `HookEntryInt`) é chamado na engine nem nos jogos (só declarados). O `jmp_buf` duplo foi conferido no A01: no `__mips__` o `ps1_libc.h` declara o próprio `int32_t[12]` e **não** inclui o `<setjmp.h>` (só no PC); um arquivo que incluísse o `ps1_libc.h` e o `psxapi.h` juntos teria dois `typedef jmp_buf` e não compilaria, o que hoje não acontece | BAIXO (era CRÍTICO no catálogo); risco latente | PROVÁVEL |
| PS1-A05-ERR-001 | Bloco 18 antigo: `cd_stream.c/CdStream_StartRead` arredonda os setores depois de limitar por `max_bytes` | **Confirmado e corrigido no A05 (seção 3.7).** Os chamadores de hoje passam buffers múltiplos de 2048 (o estouro não acontecia com eles); um arquivo maior que o buffer chegava cortado como se estivesse inteiro | MÉDIO (era ALTO provisório) | CONFIRMADO (teste no PC) |
| PS1-A01-ERR-001 | (novo) O decimal do `vsprintf` do SDK (`sdk/src/libc_vsprintf.c`: `%d`/`%i` na linha 296, `%u` na 386, o `libc_ulltoa` na 177) | A potência de 10 é calculada em `unsigned long` (32 bits) de 10^19 até 10^0; acima de 10^9 ela estoura e sai lixo. **Teste no PC** (a cópia da função, `gcc -m32`): `%u` de 276.447.231 sai certo; de 276.447.232 em diante sai errado (276.447.232 → `100000000000000`; 1.409.999.999 → `500000027763839`; 4.294.967.295 → `10100100000135512063`); `%d` de 2.000.000.000 → `100100000154227712`. O limite 276.447.232 é 10^14 mod 2^32. Os valores pequenos saem certos, o hexadecimal também (`%x` de 0xDEADBEEF → `deadbeef`). Uso: o `%u` aparece 1.287 vezes na engine (o TTY, os relatórios dos gates, o HUD de teste); os contadores (quadros, bytes, ciclos) chegam a esses valores em sessões longas ou em somas. O `sprintf` chama o `vsnprintf` sem limite (`0xffffffff`): com o número errado de até 20 dígitos, um buffer dimensionado para 10 dígitos estoura | MÉDIO | CONFIRMADO (teste no PC) |
| PS1-A01-ERR-002 | (novo) O `%o` do mesmo arquivo (linha 536) | `y = arg >> (x * 3)` com `x` até 21: deslocamento de 63 bits num valor de 32 é comportamento indefinido no C; no teste, `%o` de 8 → `400000000010`. Ninguém usa `%o` na engine nem nos jogos | BAIXO | CONFIRMADO (teste no PC) |
| PS1-A01-ERR-003 | (novo) O `strtoll` do SDK (`sdk/src/libc_string.c:327`) e o `strtol` forte que o chama (linha 420); o `atoi`/`atol` do `ps1_libc.c` cai nele, porque o `strtol` do `ps1_libc.c` é `weak` | **Teste no PC** (a cópia da função): `"05"` e `"010"` na base 10 → 0 e o `str_end` **não é gravado** (fica lixo); `"12a"` → 130 e `"abc"` → 1122 (não confere o dígito contra a base: letra vira dígito na base 10); `"19"` na base 8 → 17; `"0x10"` na base 10 → 0; sem conferência de estouro (`"99999999999999999999"` → 7766279631452241919; `strtol("2147483648")` corta para 32 bits sem aviso); `"  -"` devolve o fim depois do sinal em vez do começo. O `strtoul` e o `strtol` fraco do `ps1_libc.c` estão certos (base, estouro e `endp` conferidos na leitura), mas o `strtol` fraco nunca entra no binário. Nenhum chamador na engine nem nos jogos (o `strtoll` e o `strtol` entram no mapa só porque o link não corta funções soltas: ver PS1-A01-OPT-002) | BAIXO (risco latente) | CONFIRMADO (teste no PC) |
| PS1-A01-ERR-004 | (novo) O `qsort` do `ps1_libc.c` (linha 77) | A pilha de faixas tem 14 entradas; quando ela enche (`top < 13` falso, linhas 99 e 104), a faixa é **descartada em silêncio** e o vetor sai mal ordenado, sem erro. Com o pivô ruim (vetor já ordenado), 14 níveis bastam só para vetores pequenos. Não é chamado na engine nem nos jogos | BAIXO | CONFIRMADO (leitura) |
| PS1-A01-ERR-005 | (novo) O `ps1_safe_vsnprintf` (`ps1_libc.c:550`) | Um `%` no fim do formato cai no `else` final, que copia o `'\0'` e anda o ponteiro para depois do fim da string: a leitura segue por memória fora do formato. Também: `%d` de `INT32_MIN` faz `-v` com estouro (no R3000 sai o número certo, mas é indefinido no C). Os formatos da engine são textos fixos e nenhum termina em `%` (a conferir no A11 com uma busca automática) | BAIXO | CONFIRMADO (leitura) |
| PS1-A01-ERR-006 | (novo, achado pelo teste do AU1) A largura com espaços no número negativo do `vsprintf` (`%12d`, `%3d`) | O sinal sai **antes** dos espaços: `%12d` de -1 → `-          1` (o C dá `          -1`); `%3d` de -1 → `- 1`. A largura com zeros (`%012d`) e o `%+d` saem certos. Só muda a aparência do texto (nada passa do buffer). Uso na engine: a conferir no A08 (o HUD e o TTY), com a busca por `%[0-9]+d` | BAIXO | CONFIRMADO (teste no PC) |
| PS1-A01-SUS-002 | (novo) O `strtok` do SDK (`libc_string.c:301`) | Trata o `delim` como uma **substring** inteira (`strstr`) e não como um conjunto de caracteres, como o C padrão: `strtok("a,b;c", ",;")` não corta. Divergência de contrato, não falha de memória. Não é chamado | BAIXO | CONFIRMADO (leitura) |
| PS1-A01-OPT-001 | Catálogo antigo: "o linker não reserva a pilha" | A pilha começa em `0x801FFFF0` (`crt0.s`) e desce até o fim do `.bss`, sem reserva no `ps1_custom.ld` (o único `ASSERT` de RAM é `_bss_end <= 0x80200000`). **Mas está coberta** por dois lados: o `StackCheck` do Core (o pior caminho do `.su`/`.ci` contra o espaço entre `_bss_end` e o topo) e a marca d'água em tempo de execução (`stack_guard.c`, `STACK_MARK 0x5A5AA5A5`, pintada no `main.c:8118`). A folga medida nos mapas: CasaFechada ~215 KB, Task_Fools ~162 KB, Farol ~181 KB, Vale ~182 KB. Como defeito, o item antigo vira **REJEITADO**; fica a melhoria de um `ASSERT` de pilha mínima no próprio linker (o build falha cedo, sem depender da ferramenta) | MELHORIA | CONFIRMADO |
| PS1-A01-OPT-002 | (novo) `-Wl,--gc-sections` sem `-ffunction-sections -fdata-sections` no CFLAGS | O corte do linker só tira seções inteiras; sem as duas opções cada `.c` é uma seção só, e as funções sem uso entram no binário (o `strtoll`, o `strtol`, o `qsort`, o `strtok` aparecem no `output.map`). A mudança mexe no layout de todo o binário: pede o gate `game` e o do emulador em todos os jogos | MELHORIA | CONFIRMADO |
| PS1-A01-REJ-001 | Catálogo antigo: o `strstr` lê depois do `'\0'` | **REJEITADO.** O `memcmp` do SDK (`libc_string.c:116`) para na primeira diferença, e o `'\0'` do texto difere de qualquer caractere não nulo da agulha; a leitura não passa do fim. O `strstr` também não é chamado (só pelo `strtok`) | — | REJEITADO (leitura) |

### 3.1 O A01: o inventário lido

`sdk/src/crt0.s`; `projects/*/ps1_custom.ld` (o MeuJogoPS1, a CasaFechada, o FarolDoPs1 e o Task_Fools têm o mesmo; o
ValeDoEspinho, o MeuJogoPS1_2D e o `runtime/` têm o seu, a conferir no A11); `sdk/include/setjmp.h`;
`sdk/src/ps1_setjmp.s`; `engines/ps1/include/ps1_libc.h`; `sdk/src/ps1_libc.c` (o `qsort`, o `strtoul`, os dois
`strtol`, o `atoi`, o `memmove`, o `ps1_safe_vsnprintf`); `sdk/src/libc_string.c` (o `memcmp`, o `strstr`, o `strtok`, o
`strtoll`); `sdk/src/libc_vsprintf.c` (todo); `engines/ps1/src/stack_guard.c`; o Makefile do MeuJogoPS1 (as flags e a
lista do SDK); os `build/output.map` dos jogos (o fim do `.bss` e os símbolos ligados).

### 3.2 O A01: os testes

**Feitos (no PC, só leitura da engine; nada foi mudado):** a cópia das funções do SDK compilada com `gcc -m32` (o
`unsigned long` de 32 bits, como no R3000), sem os `#include` da libc do PC. O `vsprintf`: a cópia de
`sdk/src/libc_vsprintf.c` com `-include stddef.h -Dvsnprintf=vsnprintf_sdk`, chamada com os valores da linha
PS1-A01-ERR-001. O `strtoll`: extraído com `sed -n '/^long long strtoll/,/^}/p' sdk/src/libc_string.c` e chamado com as
entradas da linha PS1-A01-ERR-003. As saídas estão copiadas nas linhas.

**Propostos (para entrar no gate `pytools` junto com cada correção, se aprovada):**

1. `vsprintf`: comparar com o `snprintf` do PC os valores 0, 9, 10, 276.447.231, 276.447.232, 999.999.999,
   1.000.000.000, 2.147.483.647, -2.147.483.648, 4.294.967.295 em `%d`, `%u`, `%x`, `%o`, com e sem largura (`%10u`,
   `%-5d`, `%08x`).
2. `strtol`/`atoi`: `"05"`, `"010"`, `"12a"`, `"abc"`, `"0x1F"` (base 0 e 16), `"19"` (base 8), estouro para os dois
   lados, só sinal, só espaço: o valor e o `str_end` contra o do PC.
3. `qsort`: vetores de 1 a 5.000 elementos, já ordenados, ao contrário e iguais, conferindo se saem ordenados.
4. `ps1_safe_vsnprintf`: `%` no fim, `INT32_MIN`, `maxlen` 1, texto maior que o buffer (sempre termina em `'\0'` dentro
   do buffer).
5. O linker: um `ASSERT` de pilha mínima recusa um `.bss` que deixe menos que o mínimo (o build tem de falhar com a
   mensagem certa num teste de fumaça).

### 3.3 O A01: as correções aprovadas (16/11, "As 5 ERR")

| ID | O que mudou | Arquivo |
|---|---|---|
| PS1-A01-ERR-001 | O `%d`, o `%i`, o `%u` e o `libc_ulltoa` tiram os dígitos por divisões sucessivas em 32 bits (`digitos_decimais`); a conta da largura usa o mesmo número de dígitos. O contrato do `libc_ulltoa` (grava no máximo `n`, o `'\0'` se couber, devolve quantos gravou) ficou igual | `sdk/src/libc_vsprintf.c` |
| PS1-A01-ERR-002 | O `%o` anda de 10 a 0 (11 casas octais para 32 bits) | `sdk/src/libc_vsprintf.c` |
| PS1-A01-ERR-003 | O `strtoll` e o `strtol` passam por um leitor só (`le_inteiro`): o dígito conferido contra a base, o prefixo só com dígito válido depois, o valor saturado no limite (o do `long` no `strtol`), o `str_end` sempre gravado. Mantida a escolha do SDK: na base 0, o zero na frente não faz octal (só o `0o`) | `sdk/src/libc_string.c` |
| PS1-A01-ERR-004 | O `qsort` empilha a faixa maior e segue na menor; a pilha de 32 entradas cobre qualquer `n` de 32 bits, e nada é descartado | `sdk/src/ps1_libc.c` |
| PS1-A01-ERR-005 | O `ps1_safe_vsnprintf` para no `%` do fim; o `%d` tira a magnitude em sem sinal (o `INT32_MIN` sem estouro) | `sdk/src/ps1_libc.c` |
| PS1-A01-ERR-006 | (aprovada à parte, 16/11: "Corrigir o ERR-006") O sinal do `%d`/`%i` sai depois dos espaços da largura e antes dos zeros, como no C. O teste ganhou os formatos `%+12d`, `%+012d` e `%-+8d|` e passou a conferir os negativos em todos os formatos: 0 falhas; o SDK do commit anterior (só com as cinco primeiras correções) dá 57 falhas, todas da largura com sinal | `sdk/src/libc_vsprintf.c` |

**A prova:** o teste `tools/verify/tests/test_libc_sdk_ps1.py` (com `dados_libc_sdk/harness.c`) extrai as funções de
verdade do `sdk/src`, compila com o `gcc -m32` e faz 504 conferências: o `vsnprintf` contra o `snprintf` do PC em 18
valores (de 0 a 4.294.967.295, com os dois lados do 276.447.232) e 16 formatos, o `strtoll`/`strtol` em 36 casos com o
valor e o `str_end`, o `qsort` em 45 vetores (até 6.000, ordenados, ao contrário, iguais e em serra), o
`ps1_safe_vsnprintf` em 5 casos (no `%` do fim, o texto e a contagem). **Com o SDK corrigido: 0 falhas. Com o SDK de antes (o do commit `6d3710b9`): 199
falhas**, nas cinco funções. O SDK corrigido compila com `-Werror` nos sete builds que o usam (MeuJogoPS1 pelo gate
`game`; CasaFechada, FarolDoPs1, Task_Fools, ValeDoEspinho, MeuJogoPS1_2D e o `runtime/` pelas três peças).

### 3.4 O A02: a matemática fixa e a GTE (16/11, noite; o aval do usuário: "achar e consertar")

**Inventário lido:** `engines/ps1/include/math_fix.h` (todo); `engines/ps1/include/ps1_libgte.h` (todo);
`engines/ps1/src/ps1_libgte.c` (todo); `sdk/src/psxgte_isin.c`; `sdk/src/psxgte_matrix.c`; `sdk/src/ps1_gte_ops.s`; as
macros da GTE em `sdk/include/inline_c.h` (RTPS, RTPT, NCLIP, NCT, DPCT, AVSZ3, as cargas e os `st*`); o uso de cada
função na engine e nos quatro jogos da engine única; os `output.map` (qual `RotMatrix`, `MulMatrix0` e `CompMatrix`
entram no binário); o código de máquina do `RotTransPers` (a distância entre a carga do vértice e o RTPS).

| ID | O achado | Severidade | Confiança | O que foi feito |
|---|---|---|---|---|
| PS1-A02-ERR-001 | (duplicidade do catálogo: a trigonometria) O `FastSinQ12` do `ps1_libgte.c` estava errado: o polinômio descia `>> 12` onde precisava de `>> 10`; `FastSinQ12(1024)` (90 graus) dava **1344** em vez de 4096, erro de até 2791 de 4096 (teste no PC) | ALTO se usado; o binário nunca o usou | CONFIRMADO (teste no PC e os `output.map`) | Removido, junto com a `RotMatrix` "weak" que o usava |
| PS1-A02-ERR-002 | A `RotMatrix` "weak" do `ps1_libgte.c` montava a ordem Z·Y·X (a do SDK, `psxgte_matrix.c`, é X·Y·Z) e o `MulMatrix0` "weak" somava a translação (o da Sony e o do SDK multiplicam só a rotação). Os sete builds (os quatro jogos, o Hollow, o 2D e o `runtime`) ligam as versões fortes do SDK, que ganham; as "weak" ficavam como armadilha (um build sem o SDK da matriz giraria tudo errado sem aviso) | MÉDIO (latente) | CONFIRMADO (os `output.map`) | Removidas; sem o SDK da matriz o link agora falha |
| PS1-A02-ERR-003 | No console, o `NormalClip(sxy0, sxy1, sxy2)` ignorava os três pontos e fazia o NCLIP com o que tivesse sobrado na GTE do último RTPT | MÉDIO (latente: nenhum chamador hoje) | CONFIRMADO (leitura) | Carrega os três pontos (`gte_ldsxy3`), roda o NCLIP pela macro do SDK e lê o MAC0 |
| PS1-A02-ERR-004 | O `Fix12_Lerp` passava `b - a` (até 65535) para o `Fix12_Mul`, que recebe `fix12_t`: o valor cortava em 16 bits. Com a = -30000, b = 30000 e t = 0,5 saía -31384 em vez de 0 (9 casos errados no teste). O `Fix16_Lerp` tinha o mesmo risco em 32 bits | BAIXO (sem uso hoje) | CONFIRMADO (teste no PC) | A conta em 32 bits (o Fix16 em 64), com saturação |
| PS1-A02-ERR-005 | O `Fix12_Abs(-32768)` e o `Fix16_Abs(INT32_MIN)` voltavam negativos | BAIXO | CONFIRMADO (teste no PC) | Saturam no maior valor |
| PS1-A02-ERR-006 | O `GTE_FLAG_DIV_OVERFLOW` estava no bit 31 do FLAG; o estouro da divisão do RTPS/RTPT é o **bit 17** (o 31 é o resumo dos erros). O `GTE_SafeDivideSZ` da imitação usava `sz < h/2` (a GTE satura quando H >= 2·SZ3: deixava de fora o `sz = h/2`) | BAIXO (só a imitação no PC usa) | CONFIRMADO (a tabela do FLAG da GTE, a mesma dos documentos do hardware do projeto) | O bit 17 mais o `GTE_FLAG_ERROR` (31); a condição `sz * 2 <= h` |
| PS1-A02-ERR-007 | No console, o `RotTrans`, o `NormalColor` e o `NormalColor3` usavam a imitação em C (a matriz e a luz das variáveis do arquivo, que no console ninguém acerta: a rotação ficava a identidade e a luz um cinza fixo de 40), em vez da GTE | MÉDIO (latente: nenhum chamador hoje) | CONFIRMADO (leitura) | Ficam só no PC (no console o cabeçalho os esconde; o uso por engano não compila); no console, a GTE pelo `psxgte.h` |
| PS1-A02-ERR-008 | Os códigos das instruções no `sdk/src/ps1_gte_ops.s` diferiam dos do `inline_c.h` do SDK: NCLIP `0x0060006` (o certo `0x1400006`), NCT `0x0200020` (`0x0D80420`), DPCT `0x02A002A` (`0x0F8002A`). No NCT o bit 19 (sf) ficava em 0: a cor sairia sem o `>> 12` e saturada. O NCLIP e o DPCT davam o mesmo resultado (os bits a mais são ignorados por eles) | MÉDIO para o NCT (sem uso); nulo nos outros | CONFIRMADO (comparação com o `inline_c.h`) | Os três iguais aos do SDK; um teste compara cada `cop2` com a macro |
| PS1-A02-SUS-001 | O `isin`/`icos` do SDK (o seno da engine inteira) erra até **12 unidades de Q12** (0,3%) em toda a volta, medido no PC contra o `sin` em double; os pontos de 0, 90, 180 e 270 graus são exatos e a simetria vale. O `hisin` erra até 13 | MELHORIA | CONFIRMADO (teste no PC) | **Proposta, sem aplicar:** um seno mais preciso (tabela de 1024 entradas, 2 KB, ou o polinômio de 5ª ordem) mudaria de leve a posição de tudo o que gira: decisão do usuário |
| PS1-A02-SUS-002 | O `RotTransPers` grava em `*p` o OTZ (SZ3/4); no da Sony o `*p` é o IR0 (o fator da neblina). Os chamadores que precisam do IR0 (a neblina, `main.c:1447`) já leem o registrador direto | BAIXO | CONFIRMADO (leitura) | Registrado (o `Atmosphere_FogColor`, chamado logo depois do `RotTransPers` em `room_render.c:3112`, usa o IR0 que ficou na GTE, como diz o comentário da linha 3105; o `*p` não é lido) |
| PS1-A02-OPT-001 | O `CompMatrix` (C, nove produtos com `>> 12` cada um e a translação em 64 bits) roda por peça de personagem e por objeto a cada quadro; o SDK tem o `CompMatrixLV` na GTE | MELHORIA | PROVÁVEL (o ganho não foi medido) | **Proposta:** trocar pelo `CompMatrixLV` muda o arredondamento em até 3 unidades de Q12 por elemento (a soma da GTE é feita antes do corte); medir no gate `sala` e pedir o aval |
| PS1-A02-SUS-003 | O `GTE_SetLookAtMatrix` ignora o `roll_q12` e, olhando reto para cima ou para baixo, monta uma matriz nula (o vetor da direita sai zero). Sem chamador | BAIXO | CONFIRMADO (leitura) | Registrado |
| PS1-A02-SUS-004 | O `TO_Q12`, o `Q12_FromInt` e o `Fix16_FromInt` cortam sem aviso fora da faixa (o Q12 de 16 bits vai de -8 a quase 8) | BAIXO | CONFIRMADO (leitura) | Registrado (sem uso do `TO_Q12` nem do `Q12_FromInt`) |

**Duplicidade:** o Hollow (`projects/ValeDoEspinho/src/ps1_libgte.c`) tem a cópia antiga do arquivo, com o
`FastSinQ12`, as "weak" e o `NormalClip` que ignora os argumentos; ela some na fusão do Hollow com a engine única (o
resto do P07). O `ps1_gte_ops.s` corrigido é o do SDK, que o Hollow também usa.

**A prova:** o teste `tools/verify/tests/test_gte_ps1.py` (com `dados_gte_ps1/harness.c`) compila o `math_fix.h`, o
`ps1_libgte.c` e o `psxgte_isin.c` de verdade com o `gcc -m32` e faz 420 conferências (o seno em 16.384 ângulos, os
Lerp, os Abs, o Mul e o Div, o `Fix12_InvSqrt` de 65 a 2^24, o `Dist3_Octagonal`, o Dot e o Cross, 16 produtos de
matrizes no `CompMatrix`, o `NormalClip` e o FLAG); antes das correções: 11 falhas. Confere também o `cop2` de cada
instrução do `ps1_gte_ops.s` contra o `inline_c.h` e que o seno errado e as "weak" não voltem.

### 3.5 O A03: os leitores de dados (TMD, TIM, PCHR) e o blit (16/11, noite)

**Inventário lido:** `engines/ps1/src/room_render.c` (o `Tmd_BindStart`, o `Tmd_BindStep`, o `Tmd_Bind`, o
`chunks_valid`, as leituras de 16 e 32 bits do desenho, a paleta que gira); `engines/ps1/include/room_render.h` (o
`TmdModel`, o `TmdBindJob`); `engines/ps1/src/assets.c` (o `Assets_LoadTimToVram`, o `Assets_ReadCdFile`, os sons VAG);
`engines/ps1/src/scene_manager.c` (o `SceneManager_UploadRoomTexture`, o `SafeLoadImage`/`SafeStoreImage`);
`engines/ps1/src/font.c` (o `Font_Init`); `engines/ps1/src/main.c` (o `SeamlessTimSlice`, a TIM da troca de sala sem
tela de carregamento); `engines/ps1/src/character.c` (o `load_one`, o leitor do PCHR); `engines/ps1/src/screen_fx.c`
(o `blit`, o rastro e a distorção); a lista dos `LoadImage` da engine que leem TIM.

| ID | O achado | Severidade | Confiança | O que foi feito |
|---|---|---|---|---|
| PS1-A03-ERR-001 | O `Tmd_BindStart` somava `base_off + vert_top + nvert * 8` em 32 bits sem limitar antes as contagens: com `nvert = 0x20000000` o `nvert * 8` dava a volta e um TMD estragado passava pela conferência; o desenho e a esfera liam fora do arquivo | ALTO para um disco com arquivo corrompido (o console lê fora da RAM e trava); nulo para os arquivos bons | CONFIRMADO (leitura; o teste novo recusa o arquivo) | Cada contagem limitada ao tamanho do arquivo (`nvert, nnorm <= size/8`, `nprim <= size/4`, cada deslocamento `<= size`) antes das somas |
| PS1-A03-ERR-002 | O desenho lê as primitivas do TMD em meias palavras e palavras ("alinhada em 4"), mas o leitor não conferia o alinhamento da tabela de primitivas (só o dos vértices e o das normais) | MÉDIO (exceção de endereço no R3000 com um arquivo torto) | CONFIRMADO (leitura) | `(base_off + prim_top) & 3` recusa o arquivo |
| PS1-A03-ERR-003 | A esfera do modelo somava `dx*dx + dy*dy + dz*dz` em `int32` (até 3 x 2^30): o estouro com sinal é indefinido no C (o resultado em bits era o certo com o gcc) | BAIXO | CONFIRMADO (leitura) | A soma em sem sinal; o teste confere o raio do modelo do tamanho máximo (56.754) |
| PS1-A03-ERR-004 | O `Tmd_BindStep` lia o `p[1]` e o `p[3]` da primitiva antes de conferir se os 4 bytes do cabeçalho dela cabiam no arquivo | BAIXO (até 3 bytes além do fim) | CONFIRMADO (leitura) | Confere os 4 bytes antes |
| PS1-A03-ERR-005 | (duplicidade do catálogo: a validação do TIM) Quatro leitores de cabeçalho de TIM, cada um do seu jeito: o `Assets_LoadTimToVram` supunha sempre a paleta (uma TIM de 16 bits subia os pixels como paleta e lia além do bloco) e não conferia tamanho nenhum; o `SceneManager_UploadRoomTexture` não conferia o tamanho dos dados nem o múltiplo de 4 do bloco e ignorava a falha da paleta; o `Font_Init` só o tamanho mínimo; o `SeamlessTimSlice` só a palavra `0x10` | MÉDIO (TIM estragada ou de outro modo: lixo na VRAM ou leitura fora do buffer) | CONFIRMADO (leitura) | A conferência única `engines/ps1/include/tim_check.h` (`Tim_Check`: o modo, a paleta obrigatória no 4 e 8 bits, cada bloco dentro do que foi lido, múltiplo de 4, a área dentro da VRAM e os dados dentro do bloco) usada pelos quatro; as 663 TIM do git passam |
| PS1-A03-REJ-001 | Catálogo antigo: "o blit de 16 bits atravessando a TPage" | **REJEITADO no código atual:** o `blit` do `screen_fx.c` corta o retângulo na borda da página (256 texels de 16 bits a partir de `page_x` múltiplo de 64, `u` até 63, `u + cols` até 256) e na linha 256; o autoteste FRAMEFXTEST do gate do emulador confere o rastro e a distorção | — | REJEITADO (leitura) |
| PS1-A03-OK-001 | O leitor do personagem (`PCHR`, `character.c:253`) | Confere a assinatura, a versão, o número de peças e de clipes e a soma do arquivo, lê de novo até 3 vezes, e o espaço é alinhado (`g_CharPool` alinhado em 4, cada personagem em 2048) | — | CONFIRMADO (leitura); nada a mudar |

**Duplicidade:** o Hollow (`projects/ValeDoEspinho/src`) tem as cópias antigas do `room_render.c`, do `assets.c`, do
`scene_manager.c` e do `font.c`; as correções chegam nele na fusão do P07.

**A prova:** o teste `tools/verify/tests/test_leitores_ps1.py` (com `dados_leitores_ps1/harness.c`) extrai o
`Tmd_BindStart`/`Tmd_BindStep`/`Tmd_Bind` do `room_render.c` e compila com o `tim_check.h` no PC: os 72 TMD e as 663 TIM
do git são aceitos, e 7 TMD e 7 TIM estragados de propósito (contagem enorme, deslocamento torto, cortado, fora da VRAM,
sem paleta, 24 bits, fora do alinhamento) são recusados. Confere também que os quatro leitores de TIM usam o
`Tim_Check`.

### 3.6 O A04: as máquinas virtuais (16/11, noite)

**Inventário lido:** `engines/ps1/src/script_vm.c` (todo: o arquivo ao vivo `Script_LoadBlob`, as áreas, a fila, o
`run` com as 35 instruções, o escurecer); `engines/ps1/src/ai_vm.c` (todo); `engines/ps1/include/script_vm.h` e
`ai_vm.h`; o `scripts_data.c` gerado do MeuJogoPS1; o limite de 3 linhas da "mensagem" no `ScriptCompiler.cs`.

| ID | O achado | Severidade | Confiança | O que foi feito |
|---|---|---|---|---|
| PS1-A04-ERR-001 | (duplicidade do catálogo: a VM sem a validação dos operandos) A VM do roteiro só conferia o byte da instrução (`pc < CODE_SIZE`); os argumentos de uma instrução cortada no fim do código eram lidos além dele | MÉDIO no arquivo ao vivo (o roteiro do build sai inteiro do compilador) | CONFIRMADO (teste no PC: o teleporte cortado executava) | A tabela do tamanho de cada instrução (`s_op_len`), conferida antes de ler os argumentos; a "mensagem" confere as linhas |
| PS1-A04-ERR-002 | O índice do texto (`STRINGS[rd16(...)]`) não era conferido: no arquivo ao vivo, um índice fora da tabela dava um ponteiro qualquer (o som, a cena, a expressão, a pele) | MÉDIO no arquivo ao vivo | CONFIRMADO (teste no PC) | `texto(i)`: fora da tabela, o texto vazio; no build a tabela é a do compilador |
| PS1-A04-ERR-003 | `1u << (item - 1)` no dar/somar/tirar item: o item 0 deslocava 0xFFFFFFFF bits e o 33 em diante passava de 31 (indefinido no C; no R3000 o deslocamento usa só 5 bits e marcava outro item) | BAIXO | CONFIRMADO (teste no PC: o item 0 e o 33 ligavam bits) | `item_bit(n)`: só de 1 a 32 |
| PS1-A04-ERR-004 | O `Script_LoadBlob` copiava o arquivo novo por cima do que estava rodando antes de conferir os textos: um arquivo cortado nos textos devolvia 0 com o código anterior já estragado; um texto sem o 0 do fim era aceito | MÉDIO (só a atualização ao vivo do Studio) | CONFIRMADO (teste no PC) | Os textos conferidos no arquivo novo antes da cópia; o texto sem o 0 recusa o arquivo |
| PS1-A04-ERR-005 | A "mensagem" passava o número de linhas do código ao `Interaction_ShowMessage`, que lia o `s_msg` de 3 posições: um número maior lia além dele | BAIXO (o compilador limita a 3) | CONFIRMADO (teste no PC) | No máximo 3 |
| PS1-A04-ERR-006 | A VM da IA também só conferia o byte da instrução: o `push` (4 bytes), o `jz`/`jmp` (2) e os de 1 byte cortados no fim liam além do código | BAIXO (o código da IA sai do compilador) | CONFIRMADO (leitura) | O tamanho dos argumentos conferido; o código válido não muda (a mesma conta do `AiCompiler.Tick` do Studio) |
| PS1-A04-SUS-001 | A fila de eventos do roteiro (16) descarta em silêncio o evento que chega com ela cheia; a linha que não acha vaga (4) avisa no TTY | BAIXO | CONFIRMADO (leitura) | Registrado (mudar o tamanho mexe na RAM: proposta) |
| PS1-A04-OK-001 | A pilha, a divisão e o teto da VM da IA | A pilha não passa do `AI_MAX_STACK` (o `PUSH` e o `POP` conferem), a divisão e o resto por 0 e o `INT32_MIN / -1` dão 0, a soma e a multiplicação em sem sinal, o teto de instruções por quadro (`AI_MAX_OPS`) e o estado fora da tabela volta a 0 | — | CONFIRMADO (leitura) |

**A prova:** o teste `tools/verify/tests/test_vm_ps1.py` (com `dados_vm_ps1/harness.c`) compila o `script_vm.c` (com o
arquivo ao vivo) e o `ai_vm.c` de verdade no PC, com o resto do jogo trocado por funções que anotam: 13 conferências,
0 falhas; com as duas VMs de antes, 6 falhas.

### 3.7 O A05: o CD, o índice do disco, a leitura em segundo plano e a troca de disco (16/11, noite)

**Inventário lido:** `engines/ps1/src/cd_stream.c` (todo: o índice `CDINDEX.BIN`, o `CdStream_StartRead`/`StartReadLBA`,
as retentativas e a tampa do P33, o `CdStream_SafeControl`, a troca de disco `CD_HandleDiscSwap`); `engines/ps1/src/
discos.c` (todo: a troca de disco que o jogo usa); o `CdReadFile`/`ler_setores` do `assets.c`; os chamadores do
`CdStream_StartRead` no `main.c` e no `scene_manager.c` (todos com buffers múltiplos de 2048); o retorno do
`CdControl` e do `CdRead` no `sdk/include/psxcd.h` (1 = aceito, 0 = recusado).

| ID | O achado | Severidade | Confiança | O que foi feito |
|---|---|---|---|---|
| PS1-A05-ERR-001 | (o da seção 3) O tamanho era cortado no `max_bytes` antes do arredondamento para setores: com um buffer fora do múltiplo de 2048 a leitura passava do fim em até 2047 bytes, e um arquivo maior que o buffer chegava cortado como se estivesse inteiro | MÉDIO | CONFIRMADO (teste no PC) | O arquivo que não cabe em setores inteiros é recusado (o estado de erro, o código -2 e a mensagem no TTY), como o `Assets_ReadCdFile` |
| PS1-A05-ERR-002 | O retorno do `CdControl(CdlSetloc)` e do `CdRead` era ignorado (no começo e na retentativa): com o pedido recusado pelo leitor, o estado ia para "lendo" e o `CdReadSync` seguinte podia dizer "pronto" para uma leitura que nem começou (o buffer com o que tinha antes) | MÉDIO | CONFIRMADO (leitura; o `psxcd.h` diz que o 0 é a recusa) | `PedirLeitura`: a recusa conta como a falha de uma tentativa e passa pelas retentativas e pela tampa do P33 |
| PS1-A05-ERR-003 | O `CD_HandleDiscSwap` simulava o sucesso: os passos 2 a 4 devolviam `true` também com o tempo esgotado e o 5 aceitava qualquer disco com o número >= 0 sem achar o `SYSTEM.CNF`. Ninguém chama (a troca do jogo é o `discos.c`) | MÉDIO (latente: o código que simula sucesso é proibido pelo PLANO_DE_CORRECAO, 0.3) | CONFIRMADO (teste no PC: dizia sucesso com a tampa que nunca abre) | O tempo esgotado e o disco sem `SYSTEM.CNF` devolvem `false`; a troca termina em `CD_SWAP_ERROR` |
| PS1-A05-SUS-001 | Duas trocas de disco: a do `cd_stream.c` (sem uso) e a do `discos.c` (a do jogo, com o `DISCO.ID`, a tampa, as 20 tentativas e a mensagem). A primeira é duplicata | MELHORIA | CONFIRMADO (busca) | **Proposta:** tirar o `CD_HandleDiscSwap` e os passos dele (o `cd_stream.h` também os declara); fica para o A11 com o `--gc-sections` |
| PS1-A05-SUS-002 | O `escrever` do `discos.c` escreve o número do disco como um só caractere (`'0' + n`): do disco 10 em diante sairia `:`, `;`... | BAIXO (os jogos têm até 2 discos) | CONFIRMADO (leitura) | Registrado |
| PS1-A05-OK-001 | O `discos.c` | Lê o `DISCO.ID` (até 1 setor, o tamanho conferido), confere a assinatura e o jogo, espera a tampa abrir e fechar, tenta 20 vezes a cada 30 quadros e, com o disco errado, para o motor e pede de novo; o índice do disco novo é relido | — | CONFIRMADO (leitura) |

**Duplicidade:** o Hollow tem a cópia antiga do `cd_stream.c` (com os três defeitos); some na fusão do P07.

**A prova:** o teste `tools/verify/tests/test_cd_ps1.py` (com `dados_cd_ps1/harness.c`) compila o `cd_stream.c` de
verdade no PC com a imitação do leitor que ele traz: a leitura que cabe chega ao fim, os buffers de 65.535 e 4.096
bytes para o arquivo de 65.536 são recusados sem deixar o leitor ocupado, e a troca de disco com a tampa que nunca abre
termina em erro: 8 conferências, 0 falhas; com o `cd_stream.c` de antes, 5 falhas. O autoteste CDSTREAMTEST do gate do
emulador (as falhas, a tampa e a desistência do P33) roda com o caminho novo.

### 3.8 O A06: o vídeo (FMV, STR, MDEC) e o quatérnio do Filme 3D (16/11, noite)

**Inventário lido:** `engines/ps1/src/fmv.c` (todo: o setor do `.STR`, a interrupção do CD, o DMA do MDEC em fatias de
16 pixels, a troca dos buffers, o tempo limite, o autoteste STRTEST); `engines/ps1/src/filme_q12.c` (todo: a raiz, o
Normalizar, o Nlerp, o Slerp, a matriz e o autoteste FILMEQ12). O decodificador do SDK (`psxpress_*.c`, do PSn00bSDK)
não foi lido linha a linha: é código de terceiros e o STRTEST prova o vídeo inteiro contra o original.

| ID | O achado | Severidade | Confiança | O que foi feito |
|---|---|---|---|---|
| PS1-A06-ERR-001 | A largura e a altura do quadro vêm do cabeçalho do `.STR` e não eram limitadas à tela: com a altura maior que 240, a fatia do MDEC (`16 x altura / 2` palavras) passava do `s_slices` (feito para 240 linhas) e escrevia por cima da RAM seguinte; maior que 320, a posição da fatia ficava negativa; 0 dava a fatia vazia | ALTO para um `.STR` estragado ou de outro tamanho (memória escrita por cima); nulo para os vídeos do Studio (320x240) | CONFIRMADO (leitura: `SLICE_WORDS = 16 * 240 / 2` e o `DecDCTout(..., 16 * h / 2)`) | O quadro fora de 1..320 x 1..240 conta como recusado e não é desenhado; um `_Static_assert` confere os 16 pedaços no `bs_data` e outro o quadro numa arena da sala |
| PS1-A06-OK-001 | O resto do `fmv.c` | O pedaço além do 16º não é copiado; o vídeo que volta ao quadro 1 termina; o callback do CD e o do DMA voltam ao que eram; a tabela VLC no scratchpad é marcada (`g_spad_fase`) e devolvida | — | CONFIRMADO (leitura) |
| PS1-A06-OK-002 | O `filme_q12.c` | As contas cabem nos limites que os comentários prometem (o Normalizar reduz cada componente a 32767 antes dos quadrados; o Slerp só depois do Nlerp acima de 0,95, sem divisão por quase zero); o autoteste FILMEQ12 do emulador confere 5 Nlerp, 18 Slerp, a matriz e a raiz contra o Studio | — | CONFIRMADO (leitura e o autoteste) |

**A prova:** o gate do emulador toca o vídeo de abertura (STRTEST: os quadros, nenhum perdido nem recusado, a cor de 4
pontos do último quadro contra o original) e o FILMEQ12; o `test_cd_ps1.py` confere que a proteção do tamanho continua
no `fmv.c`.

### 3.9 O A07: o som (SPU, banco de sons, música e sustos) (16/11, noite)

**Inventário lido:** `engines/ps1/src/spu_audio.c` (a subida das amostras, os grupos de vozes, o roubo de voz com o
KEY_ON adiado do P33, o `ReleaseEnded` pelo ENDX, os três caminhos que ligam uma voz); a subida do `sound_bank.c` e a
dos sons globais no `assets.c` (os dois conferem o espaço reservado antes de subir); os índices do `music.c` (as faixas,
os usos `MUSIC_USE_COUNT`, os sustos `SCARE_MAX`).

| ID | O achado | Severidade | Confiança | O que foi feito |
|---|---|---|---|---|
| PS1-A07-ERR-001 | O `SPU_UploadSample` só conferia o alinhamento de 16 bytes: uma amostra além do fim da RAM de som (512 KB) era mandada ao DMA. Os dois chamadores conferem o espaço deles antes | BAIXO (proteção de último caso) | CONFIRMADO (leitura e o teste no PC) | `spu_addr + tamanho <= 512 KB`, com a conta em 64 bits |
| PS1-A07-ERR-002 | O `SPU_PlaySound` (os sons globais pelo número) não gravava o `start_vbl` da voz (nem a idade, a prioridade e o grupo), ao contrário do `SPU_PlaySample` e do `SPU_PlaySampleIn`: o `ReleaseEnded`, que espera 2 quadros desde o KEY_ON para não ler o ENDX do som antigo (a correção de 14/11 do SPUGROUPTEST), comparava com o quadro do som anterior da voz e podia liberá-la logo depois de ligar (outro som tomava a voz e cortava este); a prioridade e o grupo velhos entravam na escolha da voz a roubar. Também não liberava as vozes já terminadas antes de procurar uma livre | MÉDIO (o som global cortado cedo) | CONFIRMADO (leitura: os três caminhos lado a lado) | O mesmo dos outros caminhos: o `ReleaseEnded` antes, e o quadro do KEY_ON, a idade, a prioridade (o maior volume) e o grupo `SPU_GROUP_ANY` gravados |
| PS1-A07-SUS-001 | O roubo de voz dos sons sem grupo (`StealLowestVolumeVoice`) escolhe entre as 24 vozes, também as dos grupos | BAIXO | CONFIRMADO (leitura) | Registrado (mudar a regra do roubo muda o que se ouve: proposta) |
| PS1-A07-OK-001 | O `music.c` | As tabelas da música e dos sustos são lidas só dentro dos limites (`MUSIC_USE_COUNT`, `SCARE_MAX`, as contagens geradas) | — | CONFIRMADO (leitura) |

**A prova:** o `tools/verify/tests/test_spu_ps1.py` (com `dados_spu_ps1/harness.c`) compila o `spu_audio.c` no PC e
confere a RAM de som (4 conferências) e que os três caminhos que ligam uma voz gravam o quadro do KEY_ON; o gate do
emulador sobe os sons (SFXLOAD) e roda o SPUGROUPTEST com a SPU de verdade.

### 3.10 O A08: a GPU, a OT, os pools de primitivas, as fontes e o HUD (16/11, noite)

**Inventário lido:** os 15 arquivos da engine que chamam o `addPrim` (a conta de cada um, e a leitura das conferências
em `options.c`, `fog_layer.c`, `health_hud.c` (o `alloc` do Painter), `interaction.c`, `sprite3d.c`, `caderno.c`,
`cutscene.c`, `font.c` (o `put_glyph`, o `line_step`, o `Text_DrawStyle`), `character.c` (o `Character_DrawFan`),
`impact.c`, `weather.c` (o `project`, as poças, as ondas, o raio espelhado) e `room_render.c` (o reflexo, a abertura da
porta, o halo da lanterna). O núcleo 2D (`nucleo2d.c`) está só no `MeuJogoPS1_2D`, com a cópia própria da engine: entra
na fusão do P07.

| ID | O achado | Severidade | Confiança | O que foi feito |
|---|---|---|---|---|
| PS1-A08-OK-001 | O espaço no pool antes de cada primitiva | Cada desenho confere o espaço antes de escrever: um a um (`put_glyph`, `mapa_poe`, as poças e as ondas), ou o bloco inteiro de uma vez (o halo: 12 triângulos e o DR_TPAGE; o leque do personagem: 8 e o DR_TPAGE; o brilho da tela: 2 DR_TPAGE e o TILE; a neblina: o `FogLayer_PrimBytes`) | — | CONFIRMADO (leitura) |
| PS1-A08-OK-002 | O índice da OT vindo da GTE | Cada `addPrim(ot + otz, ...)` amostrado confere o `otz` contra 0 (ou 1, 4) e o tamanho da OT antes, e os desvios (`otz - 1`, `otz - 8`) ficam dentro (o reflexo pede `otz > 1`, o brilho do tiro `otz > 8 ? otz - 8 : 1`); o `sprite3d` do P06 recusa o OTZ que sobrou da GTE | — | CONFIRMADO (leitura) |
| PS1-A08-OK-003 | O texto | A linha nunca é 0 (`line_step` devolve 1 no mínimo: sem divisão por zero), no máximo 16 linhas traduzidas, a fonte conferida (`style_ready`), a letra que passa do byte de UV é cortada | — | CONFIRMADO (leitura) |

Nenhuma correção no A08: os defeitos de pool e de OT do catálogo antigo já tinham sido corrigidos (o P06 e as DTs
citadas nos comentários). A prova de que o desenho continua certo é a do gate do emulador de cada bloco (as fotos e os
autotestes de desenho: SPRITE3DTEST, FRAMEFXTEST, HUD, TEXFARTEST).

### 3.11 O A09: o save, a colisão, a navegação e os itens (16/11, noite)

**Inventário lido:** `engines/ps1/src/memcard.c` (as duas cópias com o CRC32 e a sequência do P32, os blocos com o
XOR e o `_Static_assert` de cada tamanho, a `MemCard_PosicaoSegura`); os dois caminhos que aplicam o save no `main.c`
(o carregar rápido e o "Continuar" do menu de título); o `Combat_SetPlayerHealth` (a vida limitada de 1 ao máximo); as
divisões e os deslocamentos de `collision.c` e `nav.c`; os deslocamentos pelo número do item em toda a engine.

| ID | O achado | Severidade | Confiança | O que foi feito |
|---|---|---|---|---|
| PS1-A09-ERR-001 | O "Continuar" do menu de título não conferia a posição do save (só o carregar rápido chamava o `SaveConfereVersao`, o H4): o save de outra versão do jogo, com as salas mudadas, começava dentro de uma parede por esse caminho | MÉDIO (o jogador preso na parede depois de atualizar o jogo) | CONFIRMADO (leitura: os dois caminhos lado a lado) | O `SaveConfereVersao` recebe a sala de quem chama e o menu passa a da sala do save (ou a inicial, se ela não existe mais); a conferência usa só os dados fixos da sala (as caixas e as portas), então vale antes de ela carregar |
| PS1-A09-ERR-002 | `1u << (item - 1)` sem o limite de 32 em seis lugares (a colisão, três vezes; o desenho; a interação que dá o item; a porta trancada no `main.c`): o `item_id` da caixa é de 8 bits (até 255) e acima de 32 o deslocamento é indefinido no C (no R3000 usa só 5 bits e marcaria outro item) | BAIXO (o Studio gera itens de 1 a 32) | CONFIRMADO (leitura) | O limite de 1 a 32 em cada um (a porta usa o `Interaction_Has`, que já confere) |
| PS1-A09-OK-001 | O cartão de memória | Duas cópias por save, o CRC32 de cada uma, a de maior sequência vale, a interrompida avisa o jogador; cada bloco (opções, inventário, inimigos, controles, caderno, versão) com a assinatura, a versão e o XOR, e o tamanho fixo por `_Static_assert` | — | CONFIRMADO (leitura) |
| PS1-A09-OK-002 | O que o save leva para o jogo | A sala que não existe mais cai na primeira; a vida é limitada de 1 ao máximo; os itens e as flags passam por máscaras | — | CONFIRMADO (leitura) |
| PS1-A09-OK-003 | A navegação e a colisão | A grade da navegação começa zerada a cada sala e limitada a `NAV_MAX`; as divisões da colisão têm o divisor conferido (`d == 0` vira 1, o `slab` com `d == 0`); a divisão do terreno depende da grade crescente que o Core confere (`WorldTerrainDef.ValidarRelevo`) | — | CONFIRMADO (leitura) |

**A prova:** o gate do emulador grava e lê o save (os autotestes do cartão, com a cópia estragada do P32 e a posição
corrigida do H4) e anda pelas salas (colisão, portas, itens).

### 3.12 O A10: a câmera, o clima, as partículas, a neblina e a luz (16/11, noite)

**Inventário lido:** as divisões e os restos por variável de `camera_follow.c` (o `len3`, o `norm3`, o braço contra a
parede, a órbita do modo foto), `weather.c` (o raio, as poças, as ondas), `impact.c`, `atmosphere.c` (a conta do
`SetFogNearFar`, o H pelo campo de visão) e os restos por variável de toda a engine (20 lugares: a IA, a colisão, o
combate, o HUD, o desenho, os efeitos, o banco de sons, o menu de depuração).

| ID | O achado | Severidade | Confiança | O que foi feito |
|---|---|---|---|---|
| PS1-A10-ERR-001 | O `ripple_spawn` das poças fazia o resto por `x1 - x0 + 1` sem conferir: com a caixa da poça invertida em uma unidade, o resto era por zero, e o build usa o `-mdivide-breaks` (a divisão por zero trava o console na exceção do break) | BAIXO (o Studio grava a caixa certa) | CONFIRMADO (leitura) | A largura no mínimo 1 |
| PS1-A10-OK-001 | A câmera | O `len3` mede em 1/16 acima de 36.000 unidades por eixo (o quadrado cabe em 32 bits); o `norm3` e a órbita só dividem com o comprimento > 0; o braço contra a parede só com `full > 0` | — | CONFIRMADO (leitura) |
| PS1-A10-OK-002 | A neblina | O `Atmosphere_ComputeFog` recusa a faixa fora da do `SetFogNearFar` da Sony (near > 0, far < 65.536, faixa >= 100, H > 0) antes de dividir, em 64 bits; o H pelo campo de visão recusa o seno <= 0 | — | CONFIRMADO (leitura) |
| PS1-A10-OK-003 | Os outros 19 restos por variável | Divisor constante (o fogo: 2 e 5; o ECG: 20 a 44), conferido antes (`n <= 0 ? 0`, `count + 1`, `span + 1`, `g_WorldRoomCount > 0`) ou só no autoteste | — | CONFIRMADO (leitura) |

**A prova:** o gate do emulador roda o clima (as poças, as ondas e o raio) e a câmera.

### 3.13 O A11: os Makefiles, o linker e o build (16/11, noite)

**Inventário lido:** os Makefiles e os `ps1_custom.ld` dos seis jogos e do `runtime/` (comparados entre si); as flags do
MeuJogoPS1; um build de medida do MeuJogoPS1 com `EXTRA_CFLAGS="-ffunction-sections -fdata-sections"` (feito numa pasta
de build apagada depois; o build normal refeito no fim).

| ID | O achado | Severidade | Confiança | O que foi feito |
|---|---|---|---|---|
| PS1-A11-OK-001 | Os quatro jogos da engine única | O Makefile e o `ps1_custom.ld` do MeuJogoPS1, da CasaFechada, do FarolDoPs1 e do Task_Fools são iguais (o linker com o mesmo hash) | — | CONFIRMADO (comparação) |
| PS1-A11-SUS-001 | (duplicidade) O Hollow e o jogo 2D têm o `ps1_custom.ld` antigo, sem a trava do P20 (`.scratchpad` vazio, porque ela cai em cima da tabela VLC do MDEC), e o Makefile com as fontes próprias (sem a engine única) | MÉDIO (latente: um dado posto no scratchpad estragaria o vídeo) | CONFIRMADO (comparação) | Resolvido na fusão do P07 (os dois passam para a engine única e o linker dela); mexer agora no build deles regravaria os assets |
| PS1-A01-OPT-002 (medido) | `-Wl,--gc-sections` sem `-ffunction-sections -fdata-sections` | **Medido:** com as duas opções o `MAIN.EXE` do MeuJogoPS1 cai de 575.488 para 538.624 bytes (36.864 a menos, 6,4%); o build passa sem aviso | MELHORIA | CONFIRMADO (o build de medida) | **Aplicado em 16/11, com o aval do usuário** ("Aplicar o 36 KB"; depois "Sim, os dois"): `SECOES_CFLAGS = -ffunction-sections -fdata-sections` no Makefile dos quatro jogos (fora do `CFLAGS`, que o Makefile da raiz troca) e as duas opções na bancada e no runtime. Medido: MeuJogoPS1 575.488 -> 538.624, CasaFechada 563.200 -> 526.336, FarolDoPs1 579.584 -> 542.720, Task_Fools 573.440 -> 536.576 (36.864 a menos em cada um), a bancada 167.936 -> 157.696 e o runtime 22.528 -> 16.384, sem aviso; o linker só tira o que ninguém chama (o diário fora do `DIARIO=1`, a troca de disco duplicada, autotestes sem chamada). Gates: game e pilha (209 KB livres), emulator do MeuJogoPS1, CasaFechada e Task_Fools, bancada e runtime aprovados; o FarolDoPs1 reprova só no INPUTPLAY com os mesmos números da DT-484 (72064 de 87380), e o TEXFARTEST dele passou. O Hollow e o 2D recebem na fusão do P07 |
| PS1-A01-OPT-001 (decidido) | A reserva de pilha no linker | Um `ASSERT` de pilha mínima precisaria de um número que o projeto não mediu como regra; a conferência que já existe usa o pior caminho medido (o `StackCheck` do Core pelo `.su`/`.ci`) e a marca d'água no console | — | **Não aplicado** (o número seria inventado; a proteção medida já existe) |

### 3.14 O A12: a imagem e o som pelo emulador (16/11, manhã)

**O que foi visto:** as fotos inteiras da tela (FBFULL) do último gate do emulador do MeuJogoPS1 (07:39, depois da
última mudança de código da auditoria), ampliadas para 960x720 nítidas (regra 20) e conferidas; o som pelos autotestes
de cada bloco (SPUTEST, SPUROUBOTEST, SPUGROUPTEST, SFXLOAD) e o vídeo pelo STRTEST (a cor de 4 pontos a 10/255 do
original).

| ID | O achado | Severidade | Confiança | O que foi feito |
|---|---|---|---|---|
| PS1-A12-OK-001 | A lanterna no corredor (`jogo_tela_lanterna`) | O facho, a parede de tijolo, o chão xadrez, os objetos e o HUD na tela, sem buraco nem triângulo fora do lugar | — | CONFIRMADO (a foto) |
| PS1-A12-SUS-001 | O autoteste da rua com os postes (`jogo_rua_postes`) | O poste da esquerda passa da borda da calçada e o pé dele fica abaixo do chão, no vazio (a regra 19: tudo assenta no relevo) | BAIXO (a cena do autoteste, não a de um jogo) | PROVÁVEL (a foto; a causa não foi procurada) | **Proposta:** conferir no gerador da cena de teste se o poste é posto na calçada; é visual, fica para o usuário decidir |

## 3.15 O resumo da auditoria (16/11/2026)

| Bloco | Achados (ERR) | Corrigidos | Propostas e registrados | Commit |
|---|---|---|---|---|
| A01 libc, pilha, setjmp | 6 | 6 | 2 melhorias (OPT-001 decidido, OPT-002 medido) | `b7f952eb`, `1f685226`, `ebe167ca` |
| A02 matemática e GTE | 8 | 8 | o seno mais preciso, o CompMatrixLV | `1eea2f59` |
| A03 TMD, TIM, PCHR, blit | 5 | 5 | o blit do catálogo rejeitado | `1b74de65` |
| A04 as VMs | 6 | 6 | a fila de eventos | `02d3d10e` |
| A05 CD | 3 (com o da seção 3) | 3 | a troca de disco duplicada | `a391cf61` |
| A06 vídeo | 1 | 1 | — | `91c65d80` |
| A07 som | 2 | 2 | o roubo de voz entre os grupos | `79592fe9` |
| A08 desenho | 0 | — | — | `1434d6ec` |
| A09 save, colisão, itens | 2 | 2 | — | `41b957a6` |
| A10 câmera, clima, neblina | 1 | 1 | — | `1eac43f5` |
| A11 build | 0 | — | o `-ffunction-sections` (36.864 bytes; aplicado em 16/11 com o aval), o Hollow e o 2D sem o P20 | `30d11d5d` e o commit do -ffunction-sections |
| A12 imagem e som | 0 | — | o poste da rua de teste | (este) |

Cada correção de código passou pelo teste novo no PC (os seis `test_*_ps1.py` do gate `pytools`, cada um reprovando o
código de antes), pelo gate `game` e pelo do emulador. **Nada disso foi testado no console** (regra 24: o emulador
prova a lógica, não o aparelho). As duplicatas do Hollow e do jogo 2D recebem as correções na fusão do P07.

## 4. As tabelas que acompanham a auditoria

**Duplicidades** (do catálogo, a conferir arquivo por arquivo): a trigonometria (`FastSinQ12`, `FastCosQ12`, `RotMatrix`);
o XA ativo depois da falha; o blit de 16 bits atravessando a TPage; a VM sem a validação dos operandos; os deslocamentos
com sinal na matemática fixa; a reserva de pilha no linker; a validação do TIM. A cópia do Hollow é tratada como fonte
separada.

**Dependências não verificadas:** (vazio por enquanto)

**Duplicidades conferidas no A01:** a reserva de pilha no linker (vira PS1-A01-OPT-001); o `jmp_buf` duplo (dentro do
PS1-A01-SUS-001); dois `strtol` no SDK (o forte do `libc_string.c` ganha do `weak` do `ps1_libc.c`: dentro do
PS1-A01-ERR-003). Os `sprintf` sem limite na engine são seis (`main.c:8719`, com `char de[12]` e um número de sala, e
cinco em `room_render.c` 3651–3936, as mensagens dos autotestes): hoje cabem, mas dependem do PS1-A01-ERR-001.

**Dependências não verificadas (A01):** a cópia da libc no Hollow e no jogo 2D (se usam o mesmo `sdk/src`, a correção
vale para os dois; a conferir no A11 pelos Makefiles); o `runtime/` com linker próprio.

**Arquivos ainda não analisados:** todos os dos blocos A02 a A12 (o A01 está na seção 3.1).

## 5. Decisões do usuário

- 16/11: a auditoria entra na frente da fila; os itens de antes (o AS3, o AS4, o resto do P07, o P08 e o bloco AG) ficam
  guardados na mesma ordem, para depois.
- Nenhuma correção sem a aprovação do usuário (o prompt, seção 2.3).
- 16/11: "As 5 ERR": aprovadas as correções do PS1-A01-ERR-001 ao ERR-005 (feitas, seção 3.3). As melhorias OPT-001 e
  OPT-002 ficam para o A11; o ERR-006, achado pelo teste novo, espera o aval.
- 16/11: "Corrigir o ERR-006": feito (seção 3.3).
