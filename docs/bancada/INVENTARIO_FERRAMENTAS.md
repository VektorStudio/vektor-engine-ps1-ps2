# As ferramentas de diagnóstico entregues: o inventário (13/11/2026)

**De onde:** `<LOCAL_DOCS_REPO>\.reversa\yarouze\03_ferramentas_ps2\`. Tudo foi lido
como dado; nada foi executado.

**O tamanho:** as 22 pastas somam ~6,7 GB, e 6,5 GB disso é o pacote `ps2homebrewroms`: carregadores, emuladores,
players, jogos e utilitários.

**As ferramentas de diagnóstico:** estão na pasta `ps2homebrewroms/diagnostic tools`. Também entram aqui as de HD, as de
cartão, as do leitor (`firmware tools/optical disc drive`) e as pastas soltas.

**A decisão do usuário (13/11):** a bancada é para uso pessoal, então código GPL e código sem licença declarada podem
entrar. Só entra o que **lê** o hardware.

## O inventário

| Ferramenta | Código | Licença | O que mede | Grava no console? | O que a bancada não tinha | Decisão |
|---|---|---|---|---|---|---|
| **PS2 RDRAM Test** (krat0s) | `main.c`, ~4 KB | nenhuma declarada | A RDRAM com o padrão do `rom0:TESTMODE` da fábrica: valores pseudoaleatórios num endereçamento embaralhado, e o resultado **por canal (A e B) e por faixa de 4 MB** | Não (só a RAM livre) | **O canal e a faixa de cada erro.** A bancada usava só o March C-, sem dizer qual chip | **Entra** (BC11): um 2º teste da RDRAM, com a tabela A/B × 8 faixas |
| **PS2Temps** (e o mod do AKuHAK) | `main.c`, 1,4 e 2,7 KB | nenhuma declarada (o comando vem da libxcdvd do PS2Ident, do SP193) | **A temperatura** pelo Mechacon: o comando S `0x03` com o subcomando `0xEF`, que só consulta | Não | **A temperatura**, que estava pendente na DT-463 | **Entra** (BC11): na Identificação e antes e depois da carga do Geral + deriva (a deriva térmica de verdade). O comando S só passa pela auditoria nesta consulta |
| **PS2 RW Speed** | 35 arquivos; o `cdvdman` é do OPL | AFL-3.0 (OPL) | A velocidade de leitura e gravação do USB, do HD, da rede e do SD | Grava um arquivo de teste no aparelho | A velocidade do USB e do pendrive | **Depois** (BC12): o teste de velocidade do pendrive, dentro de `BANCADA/` |
| **SIO Communications Tester** | `main.c`, 1 KB | nenhuma declarada | O eco da porta serial do EE | Não | — | **Não entra:** pede um cabo serial soldado na placa, e a bancada não usa a serial |
| **PadTest** | só o ELF (199 KB) | — | O controle | Não | — | **Abre pela aba Ferramentas** (sem código). A bancada já mede o controle (eixos crus, pressão, motores, vibração guiada) |
| **HDDChecker** v0.964 (SP193) | 74 arquivos (libapa e libpfs) | a da fonte é OFL; a do código está no pacote | O HD interno: SMART e a varredura da superfície | **Sim, nas opções de zerar e corrigir** | O HD | **Depois, e só a leitura** (o SMART e a varredura). O SCPH-90006 do usuário não tem HD |
| **HDD HW Test** | só o ELF | — | O HD | ? | — | Abre pela aba Ferramentas |
| **MechaVersion**, **PS2 DVD Version Test** | só o ELF | — | A versão do Mechacon e do DVD | Não | A bancada já lê as duas | Não entra |
| **TESTMODE Launcher**, **VTSPS2-TESTMODE** | 1 fonte | — | Abrem o `rom0:TESTMODE` da Sony | Não | O teste da RDRAM do TESTMODE | Já coberto pelo PS2 RDRAM Test |
| **MechaDump** v1.03 | sim | — | Copia o firmware do Mechacon | **SIM: instala uma porta dos fundos no Mechacon.** O próprio leia-me diz: "pode brickar o PS2" | — | **NUNCA** |
| **mecha-pwn** | só o ELF | — | Altera o Mechacon | **SIM** | — | **NUNCA** |
| **Lens Changer** v1.0 e v1.2 | só o ELF | — | Troca o ajuste da lente na NVM | **SIM, a NVM** | — | **NUNCA** |
| **MC Formatter**, **MC Killer**, **Memory Card Annihilator**, **Mass Format Utility** | quase todos só o ELF | — | Formatam ou apagam o cartão e o pendrive | **SIM** | — | **NUNCA** |
| **DMS HDD Format**, **HDDemolisher** | só o ELF | — | Formatam ou apagam o HD | **SIM** | — | **NUNCA** |

## O PS1 (`.reversa/yarouze/04_ferramentas_ps1`)

A mesma regra do PS2 vale aqui: a bancada é de uso pessoal, então GPL e código sem licença podem entrar; só entra o que
lê o hardware; o que grava nunca entra; o que não tem código fica de fora (não há aba Ferramentas no PS1, porque o
programa abre de um CD).

| Ferramenta | Código | Licença | O que mede | Grava? | Decisão |
|---|---|---|---|---|---|
| **240p Test Suite PS1** (o disco e a versão para emulador) | só o `240P.EXE` (o código não veio no material) | GPL (o projeto original) | O vídeo: barras de cor, grade, PLUGE, nitidez, overscan, o atraso da TV e a sincronia do som | Não | **Os padrões entram reescritos** (BC13): são padrões de vídeo comuns (barras, grade, PLUGE, overscan), desenhados pela própria bancada do PS1 no vídeo guiado, sem copiar o EXE. A bancada já tem as barras e a grade |
| **gdb** | 1.575 arquivos | GPL (COPYING) | Depurador do PC | — | Não entra: não é diagnóstico do console (o projeto já tem o depurador do PS1 pelo DuckStation) |

Nas outras pastas do material de PS1 (os jogos Net Yaroze) há só nomes parecidos com "diag" e "test" (`DIAG_LEF.TIM` é uma
imagem de jogo; `FTPTEST` é um jogo); nenhuma ferramenta de diagnóstico.

## O que entra na bancada, em ordem

1. **BC11, já em andamento:**
   - o teste da RDRAM do TESTMODE, com o canal (A/B) e a faixa de 4 MB de cada erro;
   - a temperatura do Mechacon: na ficha, e antes e depois da carga do Geral + deriva.
2. **BC12:** a velocidade do pendrive (leitura e gravação de um arquivo de teste em `BANCADA/`, como o RW Speed).
3. **BC13 (PS1):** os padrões de vídeo do 240p Test Suite no vídeo guiado da bancada do PS1 (PLUGE, overscan e nitidez,
   além das barras e da grade).
4. **Depois, se houver HD:** o SMART e a varredura de leitura do HDDChecker.
5. **No fim:** a revisão completa de todo o código da bancada e das ferramentas juntadas (erros, bugs, inconsistências,
   o que falta e as dívidas), pedida pelo usuário em 13/11.

O que não tem código continua abrindo pela aba Ferramentas da bancada.
