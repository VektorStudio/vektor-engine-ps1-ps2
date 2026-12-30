# Relatório: dependências, documentação externa e implementação

**Pedido (2026-10-10):** 1) baixar dependências; 2) ler a documentação de `DocumentaçãoExterna/`; 3) implementar o que
faltava, ligado a toda a estrutura; 4) não implementar o que for incerto ou incompleto; 5) usar a internet como apoio.
Um capítulo por etapa, cada um com testes.

---

## Capítulo 1 — Dependências

### O que foi baixado
| Item | Origem | Para quê |
|---|---|---|
| `Avalonia.Headless.XUnit` 11.0.10 (+ `Avalonia.Headless` como dependência) | NuGet | Abrir o Studio sem janela real e clicar nos controles por automação (DT-32) |

### O que já estava instalado e foi conferido
| Item | Versão | Como foi conferido |
|---|---|---|
| GCC MIPS (`mipsel-none-elf-gcc`), make, python, elf2exe | 12.3.0 / 4.4.1 / 3.14.4 | `ps1cli toolchain --json` → `ready: true` |
| .NET SDK | 8.0 | `dotnet restore` da solução: "todos os projetos estão atualizados" |
| Blender | 5.0.1 | `blender --version` e gate `pytools` |
| `pdftotext` (poppler) | 4.00 | `pdftotext -v` — usado para ler os PDFs no capítulo 2 (o `pypdf` **não** foi baixado: não era necessário) |
| DuckStation | instalado | gate `emulator` |

### Alterações
- `tests/Ps1Engine.Tests/Ps1Engine.Tests.csproj`: pacote `Avalonia.Headless.XUnit` e referência ao projeto do Studio.
- `tests/Ps1Engine.Tests/StudioHeadlessTests.cs` (novo): abre o `MainWindow` numa **pasta temporária** com uma cópia do jogo.
  O Studio grava log e `config.ini` na pasta atual e restaura o último projeto; o teste troca a pasta atual e não chama
  `ProjectContext.Initialize` (que voltaria para o repositório real). Conferido: `config.ini` e `logs/` do repositório não mudaram.
- `.gitignore`: `DocumentaçãoExterna/` (961 MB, 15.065 arquivos, material da Sony com direitos autorais).

### Erro encontrado e corrigido durante o capítulo
- Um `git add -A` colocou os 15 mil arquivos da documentação na área de preparação do git (antes de existir a regra no
  `.gitignore`). Foi revertido **antes de qualquer commit**; os objetos órfãos foram removidos com `git prune`
  (`.git` voltou a 3 MB) e a integridade do histórico foi conferida com `git fsck --full` (sem erros).

### Testes
`verify.py dotnet pytools antifake` → **3 PASS** (91 testes .NET, 10 testes Python).

---

## Capítulo 2 — Leitura da documentação externa

### Inventário (15.065 arquivos, 961 MB)
| Tipo | Quantidade | Como foi tratado |
|---|---|---|
| `*__reverso.txt` (executáveis/bibliotecas "desmontados") | 751 | **Inutilizáveis**: são bibliotecas MIPS desmontadas como se fossem x86 (instruções sem sentido). Nenhuma informação foi tirada deles |
| `blocos_chunks/` (4 arquivos de 5 MB) | 4 | Texto já extraído de ~150 PDFs, inclusive o **Technical Reference CD da Sony (1998)**: Filefrmt, Hardware, Libref, Libovr, notas técnicas, BBS de suporte, checklist técnico (TRC) |
| PDFs soltos (41) | 41 | Os técnicos estão também nos blocos; os demais são manuais de serviço (eletrônica), MIPS, álgebra linear, colisão |
| `cod fonte/`, `cod fonte 3/`, `zip/` | ~12.000 | Cabeçalhos e exemplos do PsyQ (Runtime Library 4.4/4.7) convertidos em texto. Consultados por busca (ex.: `LIBSPU.H`) |
| `PSn00bSDK-master/` | 340 | SDK livre (MPL) de onde vem o `sdk/` do projeto: **comparado arquivo a arquivo** |
| `libresprite/`, `FONT/`, `opm/`, `PA/` etc. | ~1.800 | Fora do assunto (editor de imagem, fontes, utilitários) |

Ler 700 MB palavra por palavra não é viável; o método foi: inventário completo → classificação → leitura **integral** das seções que tocam o projeto e as pendências, e busca textual no restante.

### Lido integralmente e conferido contra o projeto
| Documento (seção) | Resultado |
|---|---|
| Filefrmt — STR (1-3 a 1-8) | ❌ **Erro no Core:** `Ps1StrSectorHeader` exige "magic" 0x6001; o oficial é **StSTATUS = 0x0160**. O campo no offset 12 é o tamanho do quadro **em palavras**, não "bytes de payload"; o número do quadro começa em 1; largura e altura (offsets 16 e 18) eram ignoradas. StTYPE 0x8001 \| canal<<10 estava certo |
| Filefrmt — TMD (2-24 a 2-34) | ✅ Cabeçalho 0x41, FIXP, offsets relativos à tabela de objetos, pacotes F3/F4 (olen/ilen/flag/mode), normais Q12: tudo igual ao `TmdWriter`/`TmdMesh` |
| Filefrmt — TIM (3-3 a 3-7) | ✅ ID 0x10, flag CF (CLUT), `bnum` incluindo os 4 bytes, regra STP/preto transparente: igual ao `TimTextureCompiler` |
| Filefrmt — VAG / VAB (4-5 a 4-7) | ✅ Cabeçalho VAG de 48 bytes; tabela de offsets do VAB com tamanho >> 3 |
| Filefrmt — HMD (2-49 em diante, ~9.500 linhas) | 📄 Documentação **completa**: o bloqueio do DT-37 por falta de documento acabou. Implementar é trabalho grande (dezenas de tipos de primitiva, coordenadas hierárquicas, animação) e depende da decisão de escopo → **não implementado** (regra 4) |
| `LIBSPU.H` (PsyQ 4.4) | ✅ Numeração oficial dos modos de reverb: OFF 0, ROOM 1, STUDIO_A 2, STUDIO_B 3, STUDIO_C 4, HALL 5, SPACE 6, ECHO 7, DELAY 8, PIPE 9 |
| BBS de suporte SCEA (cita a pág. 638 do Reference Guide 3.0) | ✅ **Tamanhos oficiais da área de reverb**: ROOM 9920, STUDIO_A 8000, STUDIO_B 18496, STUDIO_C 28640, HALL 44512, SPACE 63168, ECHO 98368, DELAY 98368, PIPE 15360. ❌ **As duas tabelas do projeto estavam erradas** (DT-46) |
| Libref — SpuReserveReverbWorkArea / SpuClearReverbWorkArea | Regras: área sempre no topo da RAM da SPU; limpar antes de ligar; desligar antes de liberar. ❌ O jogo fixava a área em 0x70000–0x7FFFF (64 KB): ECHO e DELAY (98.368 B) não cabem e o início correto é `0x80000 − tamanho` |
| Internet: psx-spx (texto bruto do GitHub, `curl`) | ✅ Valores dos 32 registradores de cada preset. Conferidos: os tamanhos batem 1:1 com a Sony e todo endereço de buffer × 8 cabe no tamanho documentado (ex.: Hall 15BAh×8 = ADD0h < ADE0h) |
| Nota técnica nº 31 (memory card) | ✅ Ordem `InitPAD → StartPAD → InitCARD(1) → StartCARD` = a do jogo |
| TRC 1.3, seção 12 (memory card) | ❌ Nome do arquivo não pode ter `?` nem `*` (curingas) — o validador aceitava. ❌ Título: **ASCII proibido**; caracteres que o Shift-JIS não tem (ç, ã, é) virariam `?` ASCII. ✅ Até 32 caracteres, 28 bytes nulos após o título, nome = código (12) + até 8 livres |
| PSn00bSDK-master × `sdk/` do projeto | ❌ **Causa raiz do DT-45:** no original, `SpuInit`, `SpuWrite` e `SpuIsTransferCompleted` **não** são `weak`; a cópia do projeto ganhou `__attribute__((weak))`, o que deixou o módulo falso substituí-las em silêncio. ❌ **DT-49:** `psxcd_isofs.c` trocou `malloc` por buffers estáticos **sem conferir tamanho** (tabela de caminhos > 4 KB e diretórios > 4 KB estouram) e `CdOpenDir` usa índices diferentes para o slot e o buffer (dois diretórios abertos podem dividir memória). As demais diferenças são ajustes para `-Werror` e a correção do DT-40 |
| Hardware (Sony) | Reverb só em alto nível (sem registradores) — nada a corrigir |
| Filefrmt — XA (1-28) | Só remete à especificação CD-ROM XA (Philips); a intercalação já foi validada pela teoria no bloco 15 |

### Limitação registrada (não implementável)
- **Dados de licença do disco:** o `tools/cdrom_master.py` não grava os setores de licença; o DuckStation não exige, mas um console real sim (e ainda precisa de desbloqueio para CD-R). A documentação da pasta não especifica esses dados e o conteúdo oficial é material da Sony → fora do escopo.

### O que vai para o Capítulo 3 (certo e completo)
1. DT-14: reverb real no jogo (presets oficiais, área no topo, limpeza, autoteste no emulador).
2. DT-46: tabelas de tamanho de reverb do Core corrigidas e unificadas.
3. Causa raiz do DT-45: tirar os `weak` do SDK (como no original).
4. DT-49: limites nos buffers estáticos do leitor de ISO e correção do índice do `CdOpenDir`.
5. STR: cabeçalho de setor conforme o Filefrmt (Core e painel do Studio, DT-47).
6. Memory card: rejeitar `?`/`*` no nome; título sem nenhum caractere ASCII.

---

## Capítulo 3 — Implementação

Cada item foi feito, testado e só então seguiu-se para o próximo. Commits: `147d990` (parte 1) e `e55ff8a` (parte 2).

### 3.1 Causa raiz do DT-45 (som que não chegava à SPU)
- **Erro:** `sdk/src/psxspu_common.c` tinha `__attribute__((weak))` em `SpuInit`, `SpuWrite` e `SpuIsTransferCompleted`, o que **não existe no PSn00bSDK original**. Isso deixou um módulo falso substituí-las em silêncio.
- **Retirado:** os três `weak`; o arquivo ficou idêntico ao original.
- **Teste:** numa cópia temporária do jogo, um módulo que redefine `SpuInit` agora dá `multiple definition of 'SpuInit'` no linker (antes passava calado).

### 3.2 DT-49 (leitor de ISO do SDK)
- **Bugs:** `sdk/src/psxcd_isofs.c` trocou `malloc` por buffers estáticos sem conferir tamanho: tabela de caminhos > 4 KB e diretório > 4 KB estouravam; em `CdOpenDir` o diretório usava o slot *k* e o buffer *k+1*, e o `memcpy` não respeitava o buffer de 2 KB.
- **Adicionado:** conferência de tamanho nos três pontos (erro `CdlIsoReadError` e mensagem no TTY em vez de corromper memória) e o mesmo índice para slot e buffer.
- **Teste:** gates `game` e `emulator` (`CDTEST OK`, `TEXLOAD OK`: o leitor continua lendo o disco).

### 3.3 DT-14 (reverb) e DT-50 (numeração dos modos) — jogo
- **Erros:** `SpuSetReverbModeType` era vazia (o reverb nunca era configurado); a área ficava fixa em 0x70000–0x7FFFF (64 KB), mas Echo e Delay precisam de 98.368 bytes e a área deve começar em `0x80000 − tamanho`; nenhuma voz tinha o reverb ligado; o enum do jogo (HALL=4, SPACE=5, ECHO=6) não batia com o que o Studio grava no grafo de salas (numeração oficial HALL=5, SPACE=6, ECHO=7): uma sala "Hall" tocaria como "Space".
- **Adicionado** (`projects/MeuJogoPS1/src/spu_audio.c`, `include/spu_audio.h`):
  - tabelas `s_ReverbSize` (Sony) e `s_ReverbRegs` (10 modos × 32 registradores);
  - `SPU_SetReverb` real: desliga → confere espaço → grava os 32 registradores (1F801DC0h..FEh) → endereço da área (1F801DA2h) → **zera a área por DMA** → volume do reverb → liga para as 24 vozes → liga o reverb (SPUCNT bit 7);
  - `SPU_GetReverbWorkAreaStart` e `SPU_GetReverbPreset`; o alocador de sala nunca invade a área ativa;
  - enum na numeração oficial (ganhou STUDIO_LARGE, DELAY e PIPE).
- **Retirado:** stubs `SpuSetReverbModeType`/`SpuReserveReverbWorkArea`/`SpuSetReverbDepth`, `ConvertReverbMode`, defines locais `SPU_REV_MODE_*` e o tipo `SpuReverbDepth`.
- **Decisão documentada:** a área é arredondada para cima em blocos de 2 KB, porque o DMA arredonda tamanhos que não são múltiplos de 64 bytes e escreveria além de 0x7FFFF. Área maior que a mínima é válida.
- **Teste no emulador (gate G7):** `PS1ENGINE:REVERBTEST OK mode=5 start=0x75000`. Suja o topo da RAM, liga o Hall e lê do hardware os 32 registradores, o endereço e o bit de ligado, além de conferir a área zerada.

### 3.4 DT-46 (tabelas de tamanho do Core)
- **Erros:** `Ps1VabSoundBank` (Hall = 28 KB) e `Ps1ControllerPalSubsystem` (Space Echo = B0C0h, Echo = 7E00h, Hall = 5F40h…) tinham tabelas inventadas e diferentes entre si. O Studio mostrava "Room (16 KB)", "Hall (28 KB)" e "Work Area 64 KB".
- **Adicionado:** `src/Ps1Engine.Core/Audio/SpuReverbPresets.cs` (fonte única); as duas classes passaram a usá-la; os rótulos do Studio mostram os tamanhos oficiais.
- **Testes (`SpuReverbPresetsTests`):**
  - tamanhos iguais aos da Sony;
  - todo endereço de buffer cabe na área (verificação cruzada entre as duas fontes);
  - área no topo e arredondada;
  - as duas classes antigas dão o mesmo resultado;
  - **a tabela em C do jogo é idêntica à do Core**, lida do `spu_audio.c`.
- O teste antigo `Block4SiliconTests` foi atualizado para os valores reais.

### 3.5 DT-47 (STR)
- **Erros:** o Core esperava "magic" 0x6001 (o oficial é **0x0160**), tratava o tamanho do quadro como bytes (são **palavras**) e ignorava largura e altura; o painel do Studio gerava o setor nesse formato errado e chamava o canal de vídeo de "canal de áudio".
- **Adicionado:** `Ps1StrSectorHeader` com os campos do Filefrmt, validação (status, tipo, offset < total, quadro ≥ 1), `ToBytes()` e `Mdec(...)`; o painel usa o Core.
- **Testes:**
  - `Block3SiliconTests.StrSectorHeaderFollowsTheSonyFileFormatsManual`: bytes montados à mão pela figura do manual, mais três casos inválidos, incluindo o 0x6001 antigo;
  - `StudioHeadlessTests.StrPanelBuildsAHeaderInTheOfficialFormat`: **clica no botão do painel por automação** (DT-32).

### 3.6 Memory card segundo o TRC da Sony
- **Inconsistências:** o nome aceitava `?` e `*` (curingas da BIOS); no título, caracteres sem Shift-JIS (ç, ã, €) viravam `?` **ASCII**, que o TRC proíbe.
- **Adicionado:** rejeição de `?`/`*`; remoção de acentos antes da conversão; troca de qualquer caractere sem representação, ou de 1 byte, por "？" de largura total.
- **Testes:** `TitleNeverContainsSingleByteCharactersAsTheTrcRequires` e `WildcardsAreRejectedInFileNames`.

### Resultado final
`verify.py all` → **9 PASS, 0 FAIL, 0 SKIP** (100 testes .NET, 10 testes Python, jogo e runtime no DuckStation com `CDTEST`, `TEXLOAD`, `SPUTEST`, `REVERBTEST` e `MCTEST` OK, sem nenhum timeout do SDK).

---

## Capítulo 4 — Resumo dos achados

| Tipo | Item | Situação |
|---|---|---|
| Bug grave | Reverb nunca aplicado no PS1 (DT-14) | ✅ Corrigido e provado no emulador |
| Bug | Salas "Hall" tocariam como "Space" (numeração de modos, DT-50) | ✅ Corrigido |
| Bug | Área de reverb fixa em 64 KB (Echo/Delay não cabiam) | ✅ Corrigido |
| Bug (causa raiz) | `weak` acrescentado ao SDK permitiu o som falso do DT-45 | ✅ Corrigido; o linker agora barra |
| Bug | Estouros de buffer possíveis no leitor de ISO e slot errado no `CdOpenDir` (DT-49) | ✅ Corrigido |
| Inconsistência | Duas tabelas de reverb inventadas no Core e rótulos errados no Studio (DT-46) | ✅ Tabela única, conferida com o jogo |
| Inconsistência | Cabeçalho STR fora do formato oficial (DT-47) | ✅ Corrigido |
| Inconsistência | Regras de nome/título do memory card do TRC | ✅ Corrigido |
| Erro do processo | `git add` da documentação (961 MB) | ✅ Revertido antes do commit; pasta ignorada |
| Não implementado (regra 4) | HMD: documento completo encontrado, mas é trabalho grande e depende do escopo | 💬 Para discutir |
| Não implementado | Dados de licença do disco para console real: não especificados na pasta e são material da Sony | Limitação registrada |
| Para discutir | Painéis de simulação do Studio (STR/DMA) como material didático ou remoção | 💬 |
