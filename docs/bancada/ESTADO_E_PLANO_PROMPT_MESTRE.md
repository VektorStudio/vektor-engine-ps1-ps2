# A bancada do PS2 contra o prompt-mestre: o estado de hoje e o plano (16/11/2026)

O usuário trouxe um prompt-mestre da bancada de diagnóstico do PS2 (escrito com o ChatGPT a partir dos 6 blocos de
`codigo_fonte_partes/bancada_ps2_blocos`). Ele mesmo pede, na seção 30, que a primeira tarefa seja só a avaliação do
estado e o plano, sem mexer no código. É o que este documento faz.

**Base:** o código do commit `2f40c148` mais as mudanças ainda não commitadas da revisão de 14/11 (`bancada.c`,
`bancada_relatorio.c`, `sondas.c`, `sondas_geral.c` e `tools/bancada/auditar_seguranca.py`). Cada item tem o arquivo e a
função conferidos. Nada aqui foi compilado nem rodado: é análise estática.

## 1. Resumo

- **O desenho do prompt é o do projeto.** As partes que ele descreve já existem:
  - as 20 sondas, os 5 modos e os 9 estados de sonda;
  - o relatório nos dois destinos e o motor de laudo comum ao PS1;
  - a base em JSON com o gerador, o analisador do PC e a auditoria de segurança;
  - o gate `bancada` no PCSX2.

  O prompt foi escrito a partir do código e o descreve bem.
- **A validação é o ponto fraco, não o código.** Tudo foi provado no PCSX2. No console do usuário (SCPH-90006), a
  bancada abre pela aba Apps do OPL depois das correções de 14/11, mas nenhuma sessão completa foi conferida lá
  (DT-466). O DVD da bancada não dá boot porque a ISO não tem o logo do PS2.
- **Da lista de problemas da seção 19, 5 se confirmam no código de hoje.** São pequenos ou médios; nenhum é falha de
  segurança. Os outros já estão resolvidos ou não são defeito (seção 4).
- **Duas decisões são do usuário, não técnicas** (seção 5):
  - a pasta `OPL/`, que a bancada cria por regra escrita no próprio projeto;
  - a fila: a bancada está congelada pela prioridade do piloto de PS2 de 14/11.

## 2. O que existe

| Parte | O que tem | Onde |
|---|---|---|
| Núcleo | Laço, menus, a fila de sondas com o tempo restante, as telas (menu, escolher, fila, família, placa, série, destino, resultado em 5 abas, Ferramentas), o roteiro do gate | `src/bancada.c`, `src/bancada.h` |
| Ficha do console | Modelo (sceCdRM), série, FAT/Slim, região pelo sufixo e pela letra do ROMVER, data da BIOS, vídeo | `src/bancada_console.c` |
| Sondas (20) | Identificação, controle e vibração, cartão, RDRAM, scratchpad, VU0/VU1/FPU, VRAM do GS, leitor, carga, expansão, SIF e relógios, vídeo guiado, varredura, RAM do IOP, SPU2, cartão inteiro só lido, rede, infravermelho, USB porta a porta, bandeja | `src/sondas.c`, `src/sondas_geral.c` |
| Modos (5) | Rápido, Checkup geral, Geral + deriva térmica, Varredura completa, Escolher | `Bancada_NomeModo` |
| Estados (9) | -, na fila, rodando, feita, pulada, cancelada, ainda não disponível, fora deste modo, não se aplica | `Bancada_NomeEstado` |
| Relatório | `INDICE.CSV` (regravado com a cópia `.ANT`), `FICHA`, `COMPARATIVO`, `LAUDO`, `MEDIDAS.CSV`, `RELATORIO.TXT/HTML`, `LEITOR.CSV`, `VARREDURA.CSV`, o backup só lido da NVM; no cartão e em `BANCADA/` ou `OPL/BANCADA/` | `src/bancada_relatorio.c`, `docs/bancada/FORMATO_RELATORIO.md` |
| IOP | `leitor_iop.irx` (leitura e busca com prazo e `sceCdBreak`, RAM livre do IOP, camadas do DVD) e `som_iop.irx` (memória do SPU2 por DMA com prazo) | `iop/`, `iop_som/` |
| Laudo e base | Famílias, regras de identificação, sintomas, componentes com fonte e confiança; o C é gerado do JSON | `dados/bancada/*.json`, `tools/bancada/gerar_base.py`, `src/bancada_laudo.c` |
| PC | O analisador (frota, z robusto, mapa do disco com Fourier, pesos, NVM comparada), a auditoria de segurança (fonte e ELF), os testes | `tools/bancada/`, `tools/verify/` |
| Gate | Compila do zero (o ELF de console e o do roteiro), monta um pendrive falso do OPL, roda 5 sessões no PCSX2 e confere os arquivos e o hash da árvore | `tools/verify/bancada_ps2.py` |

**Arquivos gerados** (não se editam à mão): `src/bancada_base_dados.c` e `dados/bancada/CATALOGO_DE_BANCADA.TXT`, pelo
`gerar_base.py`; `src/fonte_bancada.c`, pelo Studio.

## 3. Estado de validação

| Nível | O que vale |
|---|---|
| Análise estática | Este documento, o `auditar_seguranca.py` (a fonte e os símbolos do ELF) |
| Testes do PC | `test_bancada_base`, `test_bancada_analisar` |
| Build | O gate compila do zero (`make clean`) os dois ELF e os dois IRX |
| PCSX2 | O gate `bancada` passou nos commits `5c9ab8ba` a `83953a42` (a última vez: BC25/BC27–BC36, 14/11) |
| Revisão de 14/11 | Fechada no BM0 (16/11): o gate `bancada` no PCSX2 aprovou (5 sessões, a auditoria de segurança e o disco do PS1) |
| Console real (SCPH-90006) | Abre pelo OPL depois de duas correções achadas lá: o IOP zerado antes dos módulos e o `sceCdInit(SCECdINoD)`. A sessão completa com o relatório conferido no PC **não foi feita** (DT-466). O teste de 480p (o fantasma) espera o usuário. |
| Disco da bancada | Não dá boot no console: a ISO não tem o logo do PS2 (a ISO com os setores 0–11 de um jogo japonês espera o pendrive) |

O PCSX2 não prova o leitor (os tempos são do emulador), o pendrive (é o `host:`) nem o Mechacon (o emulado responde 6.2
com a BIOS 1.60). Os números do console só existem depois da DT-466.

## 4. A seção 19 conferida no código

| Item do prompt | Situação no código de hoje | Classe |
|---|---|---|
| 19.1 Espera sem prazo no `IniciarIop()` | **Confirmado.** `while (!SifIopReset("", 0)) {}` e `while (!SifIopSync()) {}` sem limite (`bancada.c`, `IniciarIop`). É o padrão dos exemplos do ps2sdk, mas num IOP com defeito a bancada trava antes de mostrar qualquer coisa. Os `padInit`/`mcInit` já foram protegidos (só chamados com o módulo carregado). | Risco: um console com IOP ruim fica sem diagnóstico e sem mensagem |
| 19.1 `TelaConferir()` com 0 páginas | **Em parte.** Devolve `1` com 0 páginas, mas o log já escreve `FAIL` nesse caso, e nenhum chamador usa o retorno. | Baixo: o retorno mente, ninguém lê |
| 19.1 SCPH com letra depois dos 5 dígitos | **Confirmado.** `Bancada_ConsoleFicha` aceita `SCPH-90006X` (para no 1º não dígito e exige 5). Seis dígitos são recusados. Não se sabe se algum console devolve sufixo de letra: conferir no PS2Ident antes de fechar. | Baixo |
| 19.1 Índice de família sem limite em cima | **Confirmado, sem caminho real.** `m->familia` vem da regra da base (o mesmo gerador que faz a tabela) ou do cursor da tela; não há conferência contra `g_BancadaFamiliasN` em `Bancada_ConsoleFicha` nem em `DesenharResultado`. | Baixo: defesa |
| 19.1 Tempo estimado chega a zero antes do fim | **Confirmado.** `RestanteMs` soma 0 para a sonda que passou da estimativa; a tela mostra "Restam cerca de 0 min 00 s" com a sonda ainda rodando. | Médio, de UX: o técnico acha que travou |
| 19.1 Autoteste da ficha com `strcmp` em ponteiro nulo | **Sem caminho real hoje.** O 2º caso (`SCPH-39008`) tem a série 39000 na tabela, então `f.tipo` não é nulo; a 1ª conferência já testa `f.tipo &&`. Quebra só se a tabela mudar. | Baixo: defesa |
| 19.3 A pasta `OPL/` criada fora da área | **Confirmado e é regra escrita.** `Bancada_PastaGrande` escolhe `OPL/BANCADA` se a raiz tiver `OPL/`, `APPS/`, `CFG/`, `DVD/` ou `CD/`, e o `mkdir(s_grande_pai)` cria a `OPL/` que faltar. O `FORMATO_RELATORIO.md` e o `AUDITORIA_SEGURANCA.md` dizem isso. O prompt pede o contrário. | **Decisão do usuário** (seção 5) |
| 19.4 `sceSdInit()` sem conferir o retorno | **Confirmado** (`som_iop.c`, `_start`). | Baixo |
| 19.4 `StartThread()` sem conferir o retorno | **Confirmado** nos dois módulos. O PING depois mostraria a falha (o RPC não responde), com o prazo do lado do EE. | Baixo |
| 19.4 O prazo da DMA do som e o canal depois | **Confirmado.** No prazo estourado, `Transferir` devolve 0 e o teste sai com `ok = -2`, mas a transferência pode continuar e o `s_buf` é reaproveitado na chamada seguinte sem parar o canal. A semântica do `sceSdVoiceTransStatus(0, 0)` está só no comentário: conferir na fonte do libsd. | Médio |
| 19.4 O tamanho do pacote do RPC | **Confirmado:** os dois `Servir` ignoram o `tamanho`. O único cliente é a própria bancada, com struct fixa. | Baixo |
| 19.4 O prazo do CDVD | **Já resolvido:** `Esperar` com prazo, `sceCdBreak` e mais 2 s para o leitor parar (`leitor_iop.c`). | — |
| 19.4 A RAM do IOP | **Já resolvido:** o bloco sempre volta (`FreeSysMemory`); pouca memória dá `ok = 0`, separado de erro. | — |
| 19.5 O build incremental | **Confirmado:** os `.o` não dependem dos `.h`. Não afeta o gate (que faz `make clean`), só o build à mão depois de mudar um cabeçalho. | Baixo |
| 19.6 O teste de pasta criada fora da área | **Confirmado:** o gate compara o hash dos **arquivos**; uma pasta vazia criada fora não aparece. Além disso, o gate já cria a `OPL/BANCADA` antes, então o caminho que cria a `OPL/` nunca roda nele. | Médio: o teste não prova o que diz |
| 19.6 A validação do relatório no analisador | **Em parte:** o `analisar.py` pula a linha que não converte (`ValueError`) sem avisar e não confere a versão nem o fim do relatório. A bancada já grava a versão (`BANCADA_VERSAO`) e a "sessão parcial". | Médio |
| 19.7 A regra do Mechacon "até 4.x" | **Não é defeito:** `mecha_major: 0` é o curinga, usado só para o major de 1 a 4 (`Bancada_FamiliaPs2PorMechacon`). Falta dizer isso no `componentes.schema.json`. | Documentação |
| 19.7 O nome `ps2_fat_v9_v10` sem o GH-029 | **Confirmado:** o nome cita GH-023 e GH-026, e a lista de placas tem o GH-029 (só pelo PS2Ident). | Baixo, texto |

**Fora da seção 19, achados nesta conferência:**
- O controle dos estados cumpre o que o prompt pede: a sonda pulada, cancelada, fora do modo e "não se aplica" têm
  estados próprios e não viram falha.
- O lançador de apps (`AbrirApp`) já pede confirmação (`s_confirmar`).
- O cartão só cria e apaga `/BANCADA/TESTE.TMP` (`mcDelete` em `sondas.c`).
- A temperatura é lida do sensor do Mechacon (`Bancada_Temperatura`, `sondas.c`: a consulta 0x03/0xEF do PS2Temps,
  só leitura, aceita só de 0 a 100 °C) no começo da sessão e antes e depois da carga. Quando o Mechacon não responde, o
  relatório diz "não medida".

## 5. As duas decisões do usuário

1. **A pasta `OPL/`.** Hoje, num pendrive do OPL sem a pasta `OPL/` (só `APPS/` e `CFG/`), a bancada cria a `OPL/` para
   guardar a `OPL/BANCADA/`. O OPL usa essa pasta para as configurações dele; criar uma pasta vazia não estraga nada,
   mas é uma escrita fora de `BANCADA/`. O prompt propõe:
   - usar `OPL/BANCADA/` só se a `OPL/` já existir;
   - senão, gravar em `BANCADA/` na raiz.

   A troca é pequena (`Bancada_PastaGrande` e os dois `mkdir`), mas muda onde o relatório aparece para quem já usa.
2. **A fila.** Em 14/11 o usuário decidiu que o piloto de PS2 vem primeiro e que a bancada fica congelada até ele rodar
   no console. Este plano só começa se o usuário mandar furar a fila. Uma exceção cabe sem furar: fechar a revisão de
   14/11 que já está no disco (gate e commit), para ela não se perder.

## 6. O plano (a ordem da seção 24 do prompt)

Cada passo: as correções pequenas, o gate `bancada` no PCSX2 e o commit. O console no fim de cada etapa que mexe no que
ele prova.

| # | O quê | Tamanho |
|---|---|---|
| BM0 | Fechar a revisão de 14/11 que está no disco (R2, R3, R6, R7, R10, H5, H6, H7, o texto da BIOS "antes da 0170" mostrado para a 0230, o cuidado no laudo do leitor); gate e commit | M |
| BM1 | Segurança: a decisão da pasta `OPL/`; o gate conferir também as **pastas** (não só os arquivos) e rodar uma vez o pendrive sem a `OPL/` | P |
| BM2 | O núcleo: o prazo no `IniciarIop` com a mensagem na tela ("o IOP não respondeu": já é um diagnóstico); o tempo que passou da estimativa ("passou da estimativa, a sonda continua"); o limite do índice de família; o SCPH só com 5 dígitos (depois de conferir o PS2Ident); o retorno do `TelaConferir` | P |
| BM3 | O IOP: o retorno do `sceSdInit` e do `StartThread` no PING; no prazo da DMA do som, parar o canal antes de reaproveitar o buffer (depois de conferir o `sceSdVoiceTransStatus` e a parada na fonte do libsd); o `tamanho` do RPC conferido | P |
| BM4 | O analisador: avisar a linha que não converte, conferir a versão e o fim do relatório, separar "não medido" de zero na frota | M |
| BM5 | A base: o curinga do Mechacon no schema; o nome do `ps2_fat_v9_v10` | P |
| BM6 | O build: as dependências dos `.h` no Makefile (`-MMD` e `-include`) | P |
| BM7 | **A prova no console (DT-466):** o Rápido e o Geral no SCPH-90006 pelo OPL, o relatório conferido no PC, o modo jogo; depois o DVD com o logo | Depende do usuário |
| BM8 | UX/UI da tela da bancada (a seção 12 do prompt) só depois do BM7, com as fotos da TV do usuário (o overscan e o 480i/480p de verdade) | M |

O que o prompt traz e **não entra** sem a análise e o aval (regra 1): a matriz de compatibilidade por família (só faz
sentido com mais consoles), as estatísticas de referência (a frota precisa de 5 consoles por grupo, DT-470), o
histórico de manutenção, a exportação nova.

## 7. O que falta para cada nível

- **Testado em hardware real:** só a abertura pelo OPL e a inicialização. Tudo o mais espera a DT-466.
- **Testado no PCSX2:** as 20 sondas no roteiro do gate, os 5 modos, os relatórios e a árvore do pendrive (com a
  lacuna das pastas do item 19.6).
- **Só análise estática:** os itens BM1 a BM6 deste documento.
