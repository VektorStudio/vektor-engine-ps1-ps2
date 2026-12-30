# A auditoria da engine do PS2 (o bloco AE da fila)

O script `tools/verify/auditoria_ps2.py` roda sozinho no PC, sem emulador e sem gastar tokens (cerca de 1 min e 15 s):

```
python tools/verify/auditoria_ps2.py
```

O relatório inteiro sai em `<TEMP_DIR>\auditoria_ps2\<data>\` (o `relatorio.md`, o `relatorio.json` com todos os achados e o `inventario.json`, arquivo por arquivo).
Depois de corrigir o que é real (o AEC da fila), `--gravar-base` aceita o resto, e as rodadas seguintes só mostram o que é novo; o script sai com 1 quando aparece um crítico novo.
O teste `tools/verify/tests/test_auditoria_ps2.py` prova que ele acha os erros plantados de propósito (vazamento, função sem uso, `#define` sem uso, arquivo fora do build, pilha grande).

**A 2ª parte (28/11):** o AE6, o AE7 e o AE8 estão feitos (as seções abaixo).

**O AE3 está parado:** o cppcheck e o clang-tidy não estão na máquina. No WSL, o `apt` pede a senha, e baixá-los pede o sim do usuário. Para liberar, o usuário roda `wsl sudo apt install cppcheck clang-tidy valgrind` (o Ubuntu oferece o cppcheck 2.19, o clang-tidy 21.1 e o valgrind 3.26). O valgrind serve ao AE6.

**Ainda não confere:** o microcódigo da VU, o Lua e o assembly. Os críticos abaixo são o que o compilador acusou: cada um é conferido no código antes de corrigir (pode haver alarme falso).

## A 1ª rodada (24/11/2026)

2087 arquivos, 681061 linhas no inventário. Achados: 485 (485 novos desde a base).

## Por gravidade

| Gravidade | Todos | Novos |
|---|---|---|
| critico | 31 | 31 |
| alto | 23 | 23 |
| medio | 185 | 185 |
| baixo | 231 | 231 |
| info | 15 | 15 |

## Por regra (as 25 mais frequentes)

| Regra | Quantos |
|---|---|
| AE4 pode-ser-static | 173 |
| AE4 sem-uso | 114 |
| AE2 -Wcast-align | 45 |
| AE2 -Wunused-function | 23 |
| AE2 -Wanalyzer-out-of-bounds | 18 |
| AE2 -Wshadow | 17 |
| AE4 define-sem-uso | 17 |
| AE2 -Wnull-dereference | 16 |
| AE5 buffer-grande | 15 |
| AE2 -Wanalyzer-null-dereference | 11 |
| AE2 -Wunused-variable | 8 |
| AE2 -Wanalyzer-use-of-uninitialized-value | 5 |
| AE5 pilha-grande | 5 |
| AE2 -Wdouble-promotion | 4 |
| AE2 -Wanalyzer-overlapping-buffers | 3 |
| AE2 -Wduplicated-branches | 3 |
| AE2 -Wanalyzer-undefined-behavior-ptrdiff | 2 |
| AE2 -Wvla | 2 |
| AE2 -Wanalyzer-malloc-leak | 1 |
| AE2 -Wstrict-aliasing | 1 |
| AE2 -Wstack-usage= | 1 |
| AE4 arquivo-fora-do-build | 1 |

## O inventário (AE1): nenhuma linha de fora

| Cobertura | Arquivos | Linhas |
|---|---|---|
| C/C++: compilado (AE2), AE4 e AE5 | 149 | 72759 |
| VU, Lua e assembly: não coberto na versão enxuta (fica para a 2ª parte) | 8 | 3112 |
| de fora (terceiros e a cópia do libmpeg): fora da análise | 1776 | 596034 |
| gerado pelo Studio: só nas referências do AE4 | 21 | 388 |
| header: pelo .c que o inclui (AE2) e o AE4 | 133 | 8768 |

## A memória fixa (AE5), contra os 32 MB

| Projeto › módulo | Tamanho | Dos 32 MB |
|---|---|---|
| modelo3d | 13.30 MB | 41.6% |
| modelo3d › mundo e desenho | 8630 KB | 26.34% |
| modelo3d › motor (main e o resto) | 2202 KB | 6.72% |
| modelo3d › Lua e roteiro | 1338 KB | 4.08% |
| modelo3d › física, IA e entidades | 343 KB | 1.05% |
| modelo3d › pacote e disco | 334 KB | 1.02% |
| modelo3d › outros | 218 KB | 0.67% |
| modelo3d › som e música | 182 KB | 0.56% |
| modelo3d › RenderWare | 175 KB | 0.53% |
| modelo3d › rede e USB | 121 KB | 0.37% |
| modelo3d › vídeo | 43 KB | 0.13% |
| modelo3d › tabelas do projeto (_ia) | 34 KB | 0.10% |
| bancada | 1.65 MB | 5.1% |
| bancada › outros | 1668 KB | 5.09% |
| bancada › motor (main e o resto) | 20 KB | 0.06% |
| bancada_iop | 0.00 MB | 0.0% |
| bancada_iop › outros | 2 KB | 0.01% |
| bancada_iop › som e música | 1 KB | 0.00% |
| modelo2d | 0.66 MB | 2.1% |
| modelo2d › Lua e roteiro | 516 KB | 1.57% |
| modelo2d › motor (main e o resto) | 116 KB | 0.35% |
| modelo2d › outros | 43 KB | 0.13% |
| modelo2d › pacote e disco | 1 KB | 0.00% |
| prds | 0.59 MB | 1.8% |
| prds › outros | 601 KB | 1.83% |

## A triagem do AEC (24/11/2026)

Cada crítico foi conferido no código. **4 eram defeitos de verdade (corrigidos)**; os outros são alarmes falsos do
`-fanalyzer`, aceitos na lista de base (`tools/verify/auditoria_ps2_base.json`).

| Achado | Veredito | O que foi feito ou por quê |
|---|---|---|
| `persia_carga.c` vazamento do `cl` | **real** | a tabela dos clipes era reservada antes de conferir as partes; um arquivo ruim vazava. Agora é reservada só no fim. (O aviso que sobra é o `g_PersIa` global, que guarda a tabela: não é vazamento.) |
| `orwf_core.c:423 e 474` ponteiro nulo | **real** | o `ext` da arena não era conferido; com a arena cheia, o jogo travava. Agora devolve NULL. |
| `particulas.c` `memcpy` sobreposto | **real (em parte)** | quando a última partícula morria, ela era copiada sobre ela mesma. Agora sai antes. O aviso que sobra (linhas diferentes da mesma tabela) é falso. |
| `personagem.c:766` `r` sem valor | **real** | o retorno do `RaizEm` era ignorado; agora, se falhar, o root motion para. |
| `bancada.c:491` vetor de tamanho variável (alto) | **real** | o `const int SEG` virou `enum`. |
| `lutador.c:77–94` estouro | falso | todo `Zerar` recebe um índice abaixo do `LUT_MAX` (4). |
| `octree.c:50` estouro | falso | o `sub` tem `n` lugares e recebe no máximo `n`. |
| `ambiente.c:199`, `rede_pacote.c:303`, `sprite3d.c:242` sem valor | falso | o índice só vai até o que já foi escrito, ou o laço preenche o vetor inteiro. |
| `contadores.c:156` sem valor | falso (de propósito) | o autoteste do cache lê a memória só para errar o cache. |
| `doutor.c:618`, `mapa.c:13` diferença de ponteiros | falso | são os símbolos do ligador (`_end`, `_fbss`, a arena), feitos para isso. |
| `fisica.c:387` leitura antes do início | falso | a matriz do ODE tem os 12 números. |
| Os altos que sobram | aceitos | autotestes (`entidade.c`, `nucleo2d_teste.c`, a pilha de 16 KB do `pilha.c` e do `simd.c`, que é o teste da pilha), o `main.c:4474` (`float*` sobre uma tabela de `float`) e o `script2d.c:84`. O `-Wdouble-promotion` do `prds` era do script (o Makefile dele desliga esse aviso). |

## AE6 (28/11/2026): os módulos sem hardware no PC, com o ASan e o UBSan

`tools/verify/auditoria_ps2_host.py`, que a auditoria roda (ela pula o AE6 com `--sem-host`), usa o gcc 15.2 do WSL. Cada `.c` é compilado no PC com o `-fsanitize=address,undefined`. O ps2sdk só entra pelo `tests/host_c/stub_ps2/tamtypes.h` (os tipos), e o scratchpad do EE vira memória comum.
Cada `int X_Teste(char *msg, int max)` dos `.h` desses módulos roda sozinho, ligado só ao que usa (`--gc-sections`). O que chama o hardware não liga e fica no emulador.
O teste `tools/verify/tests/test_auditoria_ps2_host.py` planta 5 erros de propósito, e todos aparecem:
- o estouro do vetor (crítico, na linha certa);
- o `1 << 40`;
- os 77 bytes sem `free`;
- o teste que falha;
- o teste que pede o hardware.

| Projeto | Módulos que compilam no PC | Autotestes |
|---|---|---|
| modelo3d | 45 de 123 (o resto pede o `math3d.h` 31, o `draw.h` 16, o `kernel.h` 13, o `libpad.h` 6...) | 32: 23 OK, 4 SKIP (compilados sem a rede e sem o HTTPS), 5 pedem o hardware; **nenhum detector acusou** |
| bancada | 2 de 8 | 1 OK |
| modelo2d | 4 de 10 | 1 OK |
| prds | 0 de 5 (todos pedem o `kernel.h`) | — |

A 1ª rodada não achou nenhum defeito. O único alarme foi o `Octree_Teste`, que grava no scratchpad (0x70000000, memória do console): no PC, o endereço agora é mapeado antes do `main`.
**O valgrind ficou de fora.** Não está no WSL, e o `apt install` pede a senha do usuário (`sudo apt install valgrind`). O ASan cobre o mesmo (a memória, o uso depois do `free`, o vazamento) e é mais rápido.

## AE8 (28/11/2026): a consistência C x C# e .h x .c

`tools/verify/auditoria_ps2_consistencia.py` roda na auditoria, em segundos. Confere três coisas:
- **As constantes.** O C# que cita um arquivo da engine (`rede_pacote.c`, `savever.h`...) é comparado com os `#define` e os `enum` desse arquivo. O nome é comparado sem o prefixo do módulo (`REDE_CONFIAVEIS` = `Confiaveis`, `RE_SEM_SALA` = `SemSala`). Um `#define` é comparado com uma `const` e um `enum` com um `enum`, com os dois valores inteiros ou os dois com fração.
- **As marcas dos formatos.** Uma marca que o C# do PS2 grava (`"PS2P"u8`) tem de aparecer no C.
- **O `.h` e o `.c`.** O `.c` tem de incluir o próprio `.h` (direto, ou por um `.h` que já o inclui), e cada função de um `.h` tem de ter corpo em algum `.c`, `.cpp` ou `.S`.

O teste `tools/verify/tests/test_auditoria_ps2_consistencia.py` planta 4 erros de propósito, e todos aparecem: a constante diferente, o enum diferente, a marca sem leitor e o `.c` sem o próprio `.h` com uma função sem corpo.

| O quê | Conferido | Resultado |
|---|---|---|
| C x C#: as constantes | 262 pares de arquivos | 60 iguais, **nenhuma diferente** |
| C x C#: as marcas dos formatos | 14 que o C# do PS2 grava | todas têm leitor no C |
| .h x .c | todos os `.c` e os protótipos dos `.h` | nenhum `.c` sem o próprio `.h`, nenhuma função declarada sem corpo |

Os alarmes falsos, conferidos um a um:
- `PM3D` e `SK32` são as tomadas do app de captura, que só o PC lê (ficam na lista `DO_PC`).
- `RW_FOLGA` × `Folga = 0.01`, `ANEL_MARGEM` × `Margem = 0.8`, `LR_ATRASO` × `Atraso = 9` e `EV_ESTAGIO` × `Estagio = 1`: o nome é igual, mas o sentido é outro, e o tipo e o valor certos batem em outro arquivo.
- O `bancada_base_dados.c` não inclui o próprio `.h` direto: ele o inclui pelo `bancada_laudo.h`.

## AE7 (28/11/2026): as linhas que nunca rodam no percurso do gate (gcov no EE)

`python tools/verify/cobertura_ps2.py` mede a cobertura no próprio EE, num build `COBERTURA=sim` do modelo3d:
1. O build usa o `--coverage -fprofile-info-section=gcov_info` do GCC 15.2 e o `-lgcov`. É proibido junto com o `ENTREGA=sim`.
2. Ele roda no Play!, como a rodada `modelo3d` do gate, até o `RESUMO` dos autotestes.
3. Depois do `RESUMO`, o `cobertura.c` grava os contadores em `host:cobertura.bin`, no formato de fluxo do GCC (`__gcov_info_to_gcda`).
4. No PC, o `gcov-tool merge-stream` do WSL, que é o mesmo GCC 15.2, desfaz o fluxo em `.gcda`, e o `gcov -j` conta cada linha e cada função.
5. Saem o `cobertura.md` (por arquivo, do menos coberto para o mais) e o `cobertura.json`, em `<TEMP_DIR>\cobertura_ps2\`.

A prova: o próprio `Cobertura_Gravar` e o `main` aparecem rodando, os 120 arquivos instrumentados voltam e o RESUMO deu 195 OK e 0 falhas.

**A 1ª medida, só com o percurso da rodada `modelo3d`:** 121 arquivos; rodaram 22.737 de 33.538 linhas (67,8%) e 1.341 de 2.244 funções. **903 funções nunca rodaram.**

Os menos cobertos, quase todos por motivo conhecido:
- `orwf_anim.c` e `script_luta.c`: 0%. Só rodam na luta e no RenderWare, que têm rodadas próprias.
- `abertura.c` e `tela_video.c`: 0%. Rodam nas rodadas da abertura e do vídeo.
- `luta_rede.c`: 1%.
- `pacote.c`: 5%. O pacote do disco é provado na rodada `disco`.
- `ator.c`: 5%.
- `script.c`: 5%. Rodam 102 de 2.070 linhas: o Lua do jogo de teste chama pouco da API `ps2.*`. **Este é o buraco maior.**
- `terreno.c`: 8%.
- `https.c` e `enet_jogo.c`: só no build com a rede.
- `som.c`: 25%. Só o autoteste roda; nenhum som toca de verdade no percurso.

As outras rodadas do gate (disco, editor, filme, luta, rede, 2D) ainda não entram na soma. Medir cada uma e somar é o próximo passo, e fica na fila.

## Os críticos e os altos da 1ª rodada (antes do AEC)

- **critico** `engines/ps2/modelo3d/src/ambiente.c:199` AE2 `-Wanalyzer-use-of-uninitialized-value`: use of uninitialized value 'esc[k]' [CWE-457] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/contadores.c:156` AE2 `-Wanalyzer-use-of-uninitialized-value`: use of uninitialized value '*<unknown>' [CWE-457] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/doutor.c:618` AE2 `-Wanalyzer-undefined-behavior-ptrdiff`: undefined behavior when subtracting pointers [CWE-469] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/fisica.c:387` AE2 `-Wanalyzer-out-of-bounds`: buffer under-read [CWE-127] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:77` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:78` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:80` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:81` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:82` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:83` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:84` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:85` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:86` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:87` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:88` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:89` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:90` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:91` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:93` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/lutador.c:94` AE2 `-Wanalyzer-out-of-bounds`: buffer overflow [CWE-787] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/mapa.c:13` AE2 `-Wanalyzer-undefined-behavior-ptrdiff`: undefined behavior when subtracting pointers [CWE-469] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/octree.c:50` AE2 `-Wanalyzer-out-of-bounds`: heap-based buffer overflow [CWE-122] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/orwf_core.c:423` AE2 `-Wanalyzer-null-dereference`: dereference of NULL 'c' [CWE-476] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/orwf_core.c:474` AE2 `-Wanalyzer-null-dereference`: dereference of NULL 'c' [CWE-476] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/particulas.c:67` AE2 `-Wanalyzer-overlapping-buffers`: overlapping buffers passed as arguments to 'memcpy' (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/particulas.c:68` AE2 `-Wanalyzer-overlapping-buffers`: overlapping buffers passed as arguments to 'memcpy' (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/particulas.c:72` AE2 `-Wanalyzer-overlapping-buffers`: overlapping buffers passed as arguments to 'memcpy' (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/persia_carga.c:65` AE2 `-Wanalyzer-malloc-leak`: leak of 'cl' [CWE-401] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/personagem.c:766` AE2 `-Wanalyzer-use-of-uninitialized-value`: use of uninitialized value 'r[0]' [CWE-457] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/rede_pacote.c:303` AE2 `-Wanalyzer-use-of-uninitialized-value`: use of uninitialized value 'out[1]' [CWE-457] (modelo3d:vu1)
- **critico** `engines/ps2/modelo3d/src/sprite3d.c:242` AE2 `-Wanalyzer-use-of-uninitialized-value`: use of uninitialized value 'h[3]' [CWE-457] (modelo3d:vu1)
- **alto** `engines/ps2/bancada/src/bancada.c:491` AE2 `-Wvla`: ISO C90 forbids array 'px' whose size cannot be evaluated (bancada:testes, bancada:vu1)
- **alto** `engines/ps2/bancada/src/bancada.c:491` AE2 `-Wvla`: ISO C90 forbids array 'py' whose size cannot be evaluated (bancada:testes, bancada:vu1)
- **alto** `engines/ps2/modelo2d/src/nucleo2d_teste.c:140` AE2 `-Wanalyzer-null-dereference`: dereference of NULL '0' [CWE-476] (modelo2d:vu1)
- **alto** `engines/ps2/modelo2d/src/nucleo2d_teste.c:158` AE2 `-Wanalyzer-null-dereference`: dereference of NULL '0' [CWE-476] (modelo2d:vu1)
- **alto** `engines/ps2/modelo2d/src/nucleo2d_teste.c:178` AE2 `-Wanalyzer-null-dereference`: dereference of NULL '0' [CWE-476] (modelo2d:vu1)
- **alto** `engines/ps2/modelo2d/src/nucleo2d_teste.c:181` AE2 `-Wanalyzer-null-dereference`: dereference of NULL '0' [CWE-476] (modelo2d:vu1)
- **alto** `engines/ps2/modelo2d/src/nucleo2d_teste.c:188` AE2 `-Wanalyzer-null-dereference`: dereference of NULL '0' [CWE-476] (modelo2d:vu1)
- **alto** `engines/ps2/modelo2d/src/nucleo2d_teste.c:201` AE2 `-Wanalyzer-null-dereference`: dereference of NULL '0' [CWE-476] (modelo2d:vu1)
- **alto** `engines/ps2/modelo2d/src/nucleo2d_teste.c:208` AE2 `-Wanalyzer-null-dereference`: dereference of NULL '0' [CWE-476] (modelo2d:vu1)
- **alto** `engines/ps2/modelo2d/src/nucleo2d_teste.c:226` AE2 `-Wanalyzer-null-dereference`: dereference of NULL '0' [CWE-476] (modelo2d:vu1)
- **alto** `engines/ps2/modelo2d/src/nucleo2d_teste.c:268` AE2 `-Wanalyzer-null-dereference`: dereference of NULL '0' [CWE-476] (modelo2d:vu1)
- **alto** `engines/ps2/modelo2d/src/script2d.c:84` AE2 `-Wnull-dereference`: potential null pointer dereference (modelo2d:vu1)
- **alto** `engines/ps2/modelo3d/src/entidade.c:656` AE2 `-Wnull-dereference`: potential null pointer dereference (modelo3d:ee, modelo3d:entrega, modelo3d:testes, modelo3d:vu1)
- **alto** `engines/ps2/modelo3d/src/entidade.c:659` AE2 `-Wnull-dereference`: potential null pointer dereference (modelo3d:ee, modelo3d:entrega, modelo3d:testes, modelo3d:vu1)
- **alto** `engines/ps2/modelo3d/src/entidade.c:666` AE2 `-Wnull-dereference`: potential null pointer dereference (modelo3d:ee, modelo3d:entrega, modelo3d:testes, modelo3d:vu1)
- **alto** `engines/ps2/modelo3d/src/main.c:4474` AE2 `-Wstrict-aliasing`: dereferencing type-punned pointer might break strict-aliasing rules (modelo3d:ee, modelo3d:entrega, modelo3d:testes, modelo3d:vu1)
- **alto** `engines/ps2/modelo3d/src/pilha.c:40` AE5 `pilha-grande`: Gastar.constprop.isra usa 16384 bytes de pilha
- **alto** `engines/ps2/modelo3d/src/simd.c:126` AE2 `-Wstack-usage=`: stack usage is 16512 bytes (modelo3d:ee, modelo3d:entrega, modelo3d:testes, modelo3d:vu1)
- **alto** `engines/ps2/modelo3d/src/simd.c:126` AE5 `pilha-grande`: Simd_Teste usa 16512 bytes de pilha
- **alto** `engines/ps2/prds/central/src/central.c:632` AE2 `-Wdouble-promotion`: implicit conversion from 'float' to 'double' to match other operand of binary expression (prds:vu1)
- **alto** `engines/ps2/prds/central/src/central.c:775` AE2 `-Wdouble-promotion`: implicit conversion from 'float' to 'double' to match other operand of binary expression (prds:vu1)
- **alto** `engines/ps2/prds/central/src/central.c:795` AE2 `-Wdouble-promotion`: implicit conversion from 'float' to 'double' to match other operand of binary expression (prds:vu1)
- **alto** `engines/ps2/prds/central/src/central.c:796` AE2 `-Wdouble-promotion`: implicit conversion from 'float' to 'double' to match other operand of binary expression (prds:vu1)
