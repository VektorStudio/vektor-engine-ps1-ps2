# O SDK do PS1 (`sdk/`): a licença e as alterações

## A origem

Os arquivos desta pasta vêm do **PSn00bSDK** (a `libpsn00b`, github.com/Lameguy64/PSn00bSDK), de Lameguy64,
spicyjpeg e dos autores do PSXSDK. Eles estão sob a **Mozilla Public License 2.0** (o texto inteiro está em
[LICENSE](LICENSE), baixado de mozilla.org/media/MPL/2.0/index.txt em 22/11/2026). O aviso de autor e de licença de
cada arquivo fica no cabeçalho dele e não pode ser tirado.

Os arquivos foram reorganizados nas pastas `include/` e `src/` deste projeto (o `src/` com o nome da biblioteca de
origem no começo: `psxgpu_`, `psxcd_`, `psxgte_`, `libc_` etc.).

## O que a licença pede a quem distribuir um jogo feito com esta engine

1. **O código destes arquivos fica disponível** a quem recebe o jogo, com as alterações abaixo: um link ou uma pasta
   no próprio disco, avisada no LEIAME ou no manual, de graça ou pelo custo da cópia.
2. **O texto da MPL-2.0 vai junto** (este `LICENSE`) e os cabeçalhos dos arquivos ficam como estão.
3. O resto do jogo (o código da engine escrito no projeto, o código do jogo, a arte, as músicas, a história) é uma
   obra separada: pode ter outra licença ou ficar fechado.

Este aviso explica a licença; não é um parecer jurídico.

## Os arquivos alterados neste projeto (pelo histórico do git, desde 10/10/2026)

As alterações seguem sob a MPL-2.0, como os arquivos originais.

| Arquivo | O que mudou | Commit |
|---|---|---|
| `include/psxapi.h`, `src/psxapi_stdio.s` | Os especificadores de evento do kernel completos, conferidos com o psx-spx (DT-57) | `933f6b8d` |
| `include/psxapi.h`, `include/psxgte.h` | Os protótipos do PCDRV (`PCinit`, `PCopen`, `PCread`...), que estavam sem declaração; no `psxgte.h`, o comentário do `isin`/`icos` corrigido (4096 = 360 graus, não 131072) | `223ed5e4` |
| `src/psxcd_isofs.c` | Os limites nos buffers fixos do leitor da ISO e o índice do `CdOpenDir` (DT-49); o `CdSearchFile` que não trava mais (QH2a) | `147d9905`, `8ab7ccf3` |
| `src/psxspu_common.c` | Sem os `weak` que deixavam trocar o `SpuInit` e o `SpuWrite` (DT-45) | `147d9905` |
| `src/psxgpu_font.c` | O `FntFlush` sem esperar a GPU | `2a56bc73` |
| `src/ps1_kernel_context.s` | O flush do cache espera o canal ocupado, e não o habilitado (P19) | `4d5050f6` |
| `src/libc_string.c`, `src/libc_vsprintf.c`, `src/ps1_libc.c` | As correções da libc da auditoria AU1 (entre elas o sinal do `%d` com largura de espaços, ERR-006) e a revisão da bancada (BC2) | `5c9ab8ba`, `1f685226`, `ebe167ca` |
| `src/ps1_gte_ops.s` | Os códigos do NCLIP, NCT (sf = 0) e DPCT (auditoria AU2) | `1eea2f59` |

Os arquivos `src/psxpress_mdec.c`, `src/psxpress_vlc.c`, `src/psxpress_vlc2.c` e `src/psxpress_vlc_gte.s` (o MDEC
do vídeo FMV) foram trazidos depois, em `3ee298fa`, da mesma `libpsn00b/psxpress`, sem alteração.

**A conferir:** antes de 10/10/2026 o SDK tinha cópias em três lugares (a raiz, o runtime e o jogo), juntadas em
`sdk/` no commit `72dd1420`. Alguma alteração anterior a isso não aparece na tabela; a comparação arquivo por arquivo
com a versão original do PSn00bSDK fecha essa lista.

Mudou um arquivo desta pasta: acrescente a linha nesta tabela no mesmo commit.
