# Relatório do loop autônomo (10/10/2026, madrugada)

**Pedido:** "Tudo o que você achar interessante de ser adicionado ao RAG adicione [...] vá fazer todos os capítulos que faltam, e implementar tudo e corrigir tudo que surgir [...] e ao final gerará um relatório específico somente sobre o que foi implementado nesse loop."

**Escopo deste relatório:** só o que foi feito **depois** da sua mensagem (commits `43897ae` a `80557ed` e o deste relatório). O Capítulo 1 (leitura e triagem dos documentos, commit `4a62a53`) veio antes e não está aqui.

**Resultado final:** `python tools/verify/verify.py all` → **9 PASS, 0 FAIL, 0 SKIP**. Testes .NET: **113** (eram 100; 13 novos). Testes Python das ferramentas: **16** (eram 12). Autotestes novos no emulador: **8** (`SFXLOAD`, `SFXTEST`, `CDDATEST`, `MCDIR`, `ATMOTEST`, `RASTERTEST`, `UNALIGNTEST`, `FOGTEST`). Studio e CLI republicados em `tools/bin` e testados (CLI: toolchain OK; Studio abriu e ficou de pé).

---

## 1. Commits do loop

| Commit | Capítulo | Conteúdo |
|---|---|---|
| `43897ae` | RAG | psx-spx baixado e indexado; docs, headers do SDK e do jogo no índice |
| `59935ed` | 2 (parte 1) | DT-51, DT-52, DT-56, DT-58, DT-59, DT-60 |
| `7219994` | 2 | DT-53 (neblina da GTE no formato real) |
| `933f6b8` | 2 | DT-54, DT-55 (música de CD), faixas de áudio no masterizador, DT-57 (kernel) |
| `07c1c29` | 4 | Licença do CD (área de sistema) |
| `223ed5e` | 5 | Análise dos prompts e implementação dos itens comprovados (DT-61 incluso) |
| `80557ed` | 3 | Material didático no Studio, guia passo a passo, documentação técnica completa, docs atualizados |

## 2. O que foi implementado, por capítulo

### RAG (busca na documentação)
- `tools/docsearch/docsearch.py` passou a indexar o **psx-spx** (31 arquivos `.md` baixados para `DocumentaçãoExterna/psx-spx/`, fora do git), os documentos do projeto e os headers do SDK e do jogo. Índice final: **2.954 documentos, 56.122 trechos** (reindexado no fim com os documentos novos deste loop).

### Capítulo 2 — correções vindas da documentação externa
| ID | O que mudou | Prova |
|---|---|---|
| DT-51 | Título do save com a tabela ASCII→Shift-JIS oficial da Sony; fora do ASCII só os caracteres permitidos pelo TRC | Teste com os 95 caracteres ASCII |
| DT-52 | Sound RAM alocada e enviada em blocos de 64 bytes (unidade do DMA) | `SFXLOAD OK` |
| DT-56 | Máscaras `SPU_VOICE_*` falsas removidas | Build `-Werror` |
| **DT-58** (bug achado) | Os efeitos sonoros **nunca eram carregados**: o jogo tocava Sound RAM vazia. Novo carregador lê o VAG do CD, confere cabeçalho e tamanho, envia e relê para comparar | `SFXLOAD OK \ASSETS\AUDIO\DOOR_OPE.VAG;1 22050 Hz` |
| **DT-59** (bug achado) | O pitch recebia o valor cru: um som de 22 kHz tocava no dobro da velocidade. Agora `pitch = taxa × velocidade / 44100` | `SFXTEST OK voz=0 pitch=2048` |
| **DT-60** (bug achado no teste) | A configuração da voz ia para o canal errado (máscara no lugar do número) | `SFXTEST` só passou depois |
| DT-53 | Neblina da GTE (Core e Studio) no formato real dos registradores; teste da saturação quando SZ < H/2; aviso no painel | Testes de referência |
| DT-54 | Música: `CdlGetTD` → `CdlSetloc` → `CdlPlay` **sem** o parâmetro de faixa (ignorado logo após ligar e não suportado por alguns emuladores); erro claro se a faixa não existe | `CDDATEST OK faixa=2 ... avancou=38` |
| DT-55 | A música da sala **repete** no fim (`CdlModeAP` + callback de `CdlDataEnd`) | `CDDATEST OK ... repetiu_em=80 quadros` |
| — | `cdrom_master.py --audio-track` (faixas Red Book: pregap 2 s, mínimo 4 s); `make iso` usa `music/*.wav`; `verify` valida as faixas | 2 testes novos |
| DT-57 | SDK: as 19 constantes `EvSp*` oficiais e as funções `cd`, `firstfile`, `nextfile`, `erase`, `undelete` (declaradas, mas **sem implementação**: dariam erro de link) | `MCDIR OK arquivos=1 save_listado=1 erase=1` |

### Capítulo 4 — licença do CD
- `cdrom_master.py --system-area`: grava nos setores 0–15 o `LICENSEx.DAT` **do próprio usuário** (formatos 16×2352, 16×2336 ou 16×2048, reconhecidos pelos bytes; cabeçalho/EDC/ECC refeitos; exige o texto de licença no setor 4 e informa a região). Sem o arquivo: área zerada no layout do psx-spx (setores 12–15 agora em Form 2).
- `make iso` pega `license/LICENSE*.DAT` sozinho (vale para Studio e CLI); `license/` e `LICENSE*.DAT` no `.gitignore`. **Nenhum dado da Sony entra no repositório.**
- Prova: 4 testes com área de sistema sintética; `make -n iso` repassa o arquivo; boot no emulador com o layout novo.

### Capítulo 5 — prompts colados
Análise item a item em [ANALISE_PROMPTS.md](ANALISE_PROMPTS.md). Implementado:
- **Atmosfera pela GTE real** (`projects/MeuJogoPS1/src/atmosphere.c`): presets Limpo / Silent Hill / Resident Evil / MGS com DQA/DQB pelo `SetFogNearFar` da Sony, H pelo FOV (sem float), cor distante e cor de fundo; aplicada ao entrar na sala e nas cores do cubo e da porta via `DPCS`. Campo `atmosphere` na sala (aproveitando um byte de preenchimento, sem mudar o tamanho da struct), gerador do Core, botões no Grafo de Salas do Studio e tabela C# conferida contra a C por teste. Prova: `ATMOTEST OK ... ir0_perto=0 ir0_longe=4096 longe=170,175,185` e a esteira recalcula DQA/DQB em Python.
- **DT-61** (bug achado): a "neblina" que existia no jogo era uma imitação em CPU com modelo errado e sem uso; removida.
- **Profiler de raster** (`ps1_profiler.h`): lê o Timer 1 (Hblank) sem reconfigurar (reconfigurar quebraria o `VSync`, como o prompt pedia). Prova: `RASTERTEST OK 10 quadros = 2630 linhas`; o jogo agora informa `PERF cpu=17 linhas` (6,5% do quadro).
- **Acesso desalinhado** (`ps1_opt.h`): LWL/LWR/SWL/SWR gerados pelo GCC (conferido no disassembly). Prova: `UNALIGNTEST OK`.
- **PCDRV:** protótipos que faltavam em `psxapi.h` (compilam com `-Werror`).
- **Regras de VAG** do psx-spx no validador do Core e no gate `assets` (a regra "SPU-01" dos prompts proibia a flag 01h, válida; foi corrigida em vez de copiada). 5 testes.
- **Neblina em bitmap** (`fog_layer.c`): camada semitransparente com ABR, texture window e UV scroll. Prova: `FOGTEST OK abr0=7 abr1=15 abr2=5 abr3=11 opaca=5,5,10,0` — desenho fora da tela lido da VRAM, batendo com as fórmulas do psx-spx; isso também confirma a tabela de STP dos prompts.
- Comentário errado no SDK corrigido: `isin` usa 4096 = 360° (o 131072 é do `hisin`).

### Capítulo 3 — material didático e documentação
- As **17 abas dos inspetores** (F7–F10) ganharam a caixa "📘 Material didático": o que ensinam, que a conta roda no PC e onde está a implementação real com o autoteste correspondente.
- [GUIA_PASSO_A_PASSO.md](GUIA_PASSO_A_PASSO.md): tutorial para usuário comum (instalação, projeto, ativos, salas, música, código, F5, save, verificação, CD real e licença, problemas comuns).
- [DOCUMENTACAO_TECNICA_COMPLETA.md](DOCUMENTACAO_TECNICA_COMPLETA.md): capa, sumário, 6 partes, 24 capítulos e 3 apêndices (hardware, cada módulo com o que faz/onde/para quê/por quê, formatos, layout do disco, verificação, limites, glossário, endereços de E/S).
- Manual, arquitetura, `PROGRESS.md`, `GATES.md` e dívidas atualizados.

## 3. Inconsistências encontradas e como foram decididas

| Inconsistência | Decisão |
|---|---|
| Prompts mandam editar `desktop_studio_c/` e criar módulos no `runtime/` | Não existem / é só demo: tudo foi para o Studio C#, o Core e o jogo |
| Fórmula de neblina do prompt (ignora H e near, DQB "1.19.12") | Rejeitada; usada a da Sony |
| ACK do DICR do prompt (`| 0x81000000`) limparia também o canal 0 | Rejeitado; o SDK já faz certo |
| Regra SPU-01 proíbe a flag 01h | Corrigida pela regra do psx-spx |
| Prompt pede reconfigurar o Timer 1 | Só leitura (o `VSync` depende dele) |
| Presets de atmosfera com valores diferentes entre dois prompts | Usada a versão mais recente |
| Enum de mistura do prompt com numeração diferente do ABR | Enum segue o hardware |
| `CdlGetTD` aponta o INDEX 01 e só tem precisão de 1 s | O "fim de faixa" desconta o pregap; a repetição usa o `CdlDataEnd`, que não depende disso |
| Doc da análise dizia que a suíte FMV não existia | Corrigido: orçamento, linha do tempo e barra de títulos já existem no Core (Director, não auditado) |

## 4. Dependências

| Dependência | Situação |
|---|---|
| GCC MIPS 12.3, make, Python 3, .NET 8, DuckStation + BIOS | Todas presentes e usadas nos gates |
| DuckStation com TTY e log em arquivo | Necessário para o gate `emulator` (já configurado) |
| DuckStation com **PCDrv** ligado | Necessário só para comprovar as funções PCDRV (está desligado; não alterei sua configuração) |
| Arquivo `LICENSEx.DAT` da Sony | Opcional; só de licenciados. Não incluído (direitos da Sony) |
| psx-spx (download) | Baixado para `DocumentaçãoExterna/` (fora do git) |

## 5. Possíveis erros, riscos e o que não foi comprovado

- **Música na última faixa do disco:** a repetição no fim do disco não foi comprovada no DuckStation (no primeiro teste, com uma faixa só, não repetiu). A esteira testa a troca de faixa (caso normal). Recomendação: não deixar a música que repete como última faixa, ou testar no console.
- **CD-DA e leitura de assets disputam o mesmo leitor:** carregar algo do CD interrompe a música (a sala chama o fade de novo). É limitação do hardware, documentada.
- **H do FOV pelo seno inteiro:** 415 em vez de 416,8 (0,4%). Irrelevante para a imagem.
- **Atmosfera na sala de exemplo:** ficou "Limpo" para manter a imagem de referência do gate (FB_PROBE idêntico). Os outros presets foram testados pelo `ATMOTEST`, mas não "vistos" numa sala.
- **Neblina em bitmap:** pronta e testada, mas ainda não ligada a nenhuma sala (falta textura e campo).
- **Caixas didáticas:** compiladas e o Studio abre, mas não conferi visualmente cada aba (não tiro print da sua área de trabalho); o texto é estático.
- **PCDRV e licença em console real:** não executados (dependem de configuração do emulador e de hardware).
- **Áudio audível:** os testes leem registradores, memória e posição do leitor; ninguém "ouviu" o som.

## 6. O que fica para você decidir (funções novas, regra do `CLAUDE.md`)

Hot reload de texturas/malhas por PCDRV; lanterna (luz pontual, custo de CPU por vértice); encoder STR real; inspetor de cache de textura na VRAM; preview de rasterização no Studio; neblina em bitmap por sala (com textura). Detalhes em [ANALISE_PROMPTS.md](ANALISE_PROMPTS.md), seção 9.
