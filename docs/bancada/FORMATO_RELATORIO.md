# Bancada de diagnóstico: o formato dos relatórios (P78, Fase A)

> 13/11/2026. Vale para a bancada do PS2 (`engines/ps2/bancada`, o `BANCADA.ELF`) e, quando ela existir, para a do PS1
> (P76). A base dos componentes e o motor de laudo estão em `dados/bancada/` e no `bancada_laudo.c` (P75).

## O que a bancada mede e o que ela não afirma

- Só sai número medido. O que não foi medido aparece como **"não medido"**, nunca como "sem defeito".
- O laudo **não afirma defeito de componente**. Ele lista onde **medir**, do mais provável ao menos provável, com o
  porquê (os sintomas que pesaram), a fonte (manual com a página, comunidade ou "a confirmar") e o procedimento, que
  sempre começa por medir.
- "Dado errado no disco" só é afirmado com o disco de teste do P81 (o padrão com LBA + CRC por setor). Com um disco
  qualquer, a bancada faz a **dupla leitura com CRC**: lê o mesmo bloco de 64 setores duas vezes, com uma leitura longe
  entre as duas para tirar o bloco do cache do leitor, e compara os CRC32. CRC diferente quer dizer leitura instável.
- A NVM do Mechacon nunca é gravada. O cartão nunca é formatado. Nada fora de `BANCADA/` é criado ou alterado.

## O ID do console

`<FAT|SLIM|PS2>-<modelo>-M<major>.<minor>-<região>-<série>`, só letras, números, `-` e `.`, **no máximo 31 letras**
(o limite do nome de pasta do cartão do PS2). Exemplo: `SLIM-SCPH90001-M6.12-A-1234567`.

| Parte | De onde vem |
|---|---|
| FAT / SLIM | a família confirmada pelo técnico na tela |
| modelo | o `sceCdRM` (só nos CDVDMAN novos); sem resposta: `SEMMODELO` |
| M<major>.<minor> | o Mechacon (`sceCdMV`) |
| região | a 5ª letra do `rom0:ROMVER` |
| série | digitada pelo técnico (a etiqueta embaixo do console), até 8 letras; vazia: `SEMSERIE` |

O prompt pedia o prefixo `PS2-` e o Mechacon com 2 casas. Ele foi tirado para caber nos 31 caracteres.

## Onde fica cada arquivo

O destino é escolhido na tela: **Cartão**, **Pendrive/HD** ou **Os dois**. O padrão é "Os dois" quando a bancada foi
aberta de um aparelho gravável. A pasta grande depende da origem do ELF (o `argv[0]`):

| Aberta por | Pasta grande |
|---|---|
| pendrive (`mass:`) | `mass:/OPL/BANCADA/` se a raiz tiver `OPL/`, `APPS/`, `CFG/`, `DVD/` ou `CD/` (o pendrive do OPL); senão `mass:/BANCADA/` |
| PC (`host:`, o gate) | a mesma regra, na pasta do ELF |
| HD interno, rede, disco, cartão | ainda nenhuma: só o cartão (`docs/DIVIDAS_TECNICAS.md`, DT-BC2) |

```
BANCADA/
  INDICE.CSV                  id;familia;modelo;placa;sessoes;primeira;ultima;estado;ultimo_laudo;relogio_s
  CATALOGO_DE_BANCADA.TXT     (só na pasta grande) o catálogo do P75 com a confiança de cada dado
  icon.sys, BANCADA.ICN       (só no cartão) o título "BANCADA / RELATORIO DO CONSOLE" e o ícone da engine
  CONSOLES/<ID>/
    FICHA.TXT                 identificação, família, placa, série (refeita a cada sessão)
    COMPARATIVO.TXT           cada medida agora × a 1ª sessão × a anterior (melhorou/piorou, em %)
    SESSAO_0001/
      LAUDO.TXT               (os dois destinos)
      MEDIDAS.CSV             (os dois) chave;valor: a base do comparativo
      RELATORIO.TXT, RELATORIO.HTML, LEITOR.CSV, LEITOR_AMOSTRAS.CSV, MEMORIAS.TXT, CONTROLES.CSV   (só na pasta grande)
```

- CSV com `;` e números inteiros (os tempos em microssegundos), para abrir direto no Excel em pt-BR.
- O `LEITOR.CSV` tem uma linha por passada de cada zona (1ª, 2ª e, no Geral, a 3ª), com o tempo, o erro e o CRC32. O
  `LEITOR_AMOSTRAS.CSV` tem as outras leituras da mesma zona: a medida no IOP (`iop`, sem o SIF no meio) e a leitura
  depois da carga (`quente`, no Geral + deriva), cada uma com o erro e se o dado divergiu da 1ª passada. Até 16/11 ele
  era uma cópia do `LEITOR.CSV`.
- O `REFERENCIAS.CSV` (o cálculo de um console marcado como bom) só é gravado com o cálculo medido e igual nas duas
  execuções. A tela de salvar diz se a referência foi gravada em cada destino; também no "salvar de novo".
- O conteúdo é UTF-8 com acentos. Só o título que a BIOS mostra é Shift-JIS sem acentos.
- O `INDICE.CSV` é regravado com segurança, sem apagar nem trocar nome de arquivo. No `host:` do PCSX2, o `rename`
  criou uma pasta e o `remove` deixou o nome travado. A bancada grava a cópia `INDICE.CSV.ANT` com o índice novo e a
  confere; só depois grava e confere o `INDICE.CSV`. Um desligamento no meio deixa um dos dois inteiro. Na leitura, se o
  `.CSV` estiver cortado (sem o cabeçalho ou sem o fim de linha), vale o `.ANT`.
- Se os dois estiverem cortados ou passarem de 128 KB, a bancada **não grava nada naquele destino** e avisa na tela.
  Antes, um índice cortado era tratado como vazio: a numeração voltava a 1 e a `SESSAO_0001` era regravada.
- **As datas do índice:** curtas, `AAAA-MM-DD HH:MM`, sem `;`. A data longa, com o fuso e a hora crua do relógio, fica
  nos .TXT.
- **O número da sessão:** é o maior do índice + 1, e nunca uma `SESSAO_nnnn` que já tenha o `LAUDO.TXT`.
- **"Salvar de novo" (QUADRADO):** regrava na mesma sessão e não soma de novo as durações.
- **A varredura completa do disco (BC10), o modo "Varredura completa do disco" no menu:**
  - **O bloco "VARREDURA COMPLETA DO DISCO" do RELATORIO.TXT:** setores lidos, tempo e velocidade, a lista dos
    ilegíveis em faixas e os blocos lentos.
  - **O `VARREDURA.CSV`:**
    - o mapa do disco em 256 faixas: em cada uma, os blocos, o tempo médio e o máximo, os lentos e os ilegíveis;
    - depois, as faixas de setores ilegíveis.
  - **Ilegível:** o setor que não lê nem relido sozinho.
  - **Lento:** o bloco de 32 setores que leva mais de 4 vezes a mediana dos 31 anteriores.
  - **Parada automática:** depois de 512 setores ilegíveis seguidos.
  - **O que fica de fora:** ela não separa o disco do leitor (isso pede outro disco ou outro console) e não mede o C1/C2
    nem o PI/PO.
- **A ficha do console (BC8), o bloco "CONSOLE" no topo do RELATORIO.TXT:**
  - **Medido no console:** o modelo (`sceCdRM`, por exemplo "SCPH-90006"), a região da BIOS (a letra do ROMVER, pelo
    código do PCSX2), a data da BIOS, o padrão de vídeo (`graph_get_region` do ps2sdk) e, no Checkup geral, a
    frequência do VSync medida.
  - **De tabela, com a fonte:** a série e o lançamento dela (Wikipedia, "PlayStation 2 models") e a região pelo
    sufixo do modelo. Só entram os sufixos confirmados: 00, 01, 02, 04, 06, 10 e 11; o resto sai "sem tabela".
  - **FAT ou Slim:** pela série; sem o modelo, pela família.
  - **O ano:** o de fabricação não fica gravado no console; a data da BIOS é o limite de baixo.
  - **O número de série da etiqueta:** o técnico digita; o ID do i.LINK vem junto.
  - **Na tela:** o Resumo mostra a linha "modelo; tipo; região; vídeo".
- **O modo Rápido (BC9):** não usa mais amostras. Testa as memórias inteiras e lê as 3 zonas do disco com as 3
  passadas, como o Geral. O mapa da superfície, a carga e as provas guiadas continuam só no Geral.
- **O relógio e a bateria (BC7):**
  - **A coluna `relogio_s` do índice:** a hora crua do relógio do Mechacon na sessão, em segundos desde 2000. Fica
    vazia se o relógio não foi lido; as linhas antigas não têm a coluna.
  - **A comparação:** na sessão seguinte, um relógio *antes* dessa hora prova que ele perdeu a hora com o console
    desligado. O laudo aponta a bateria: o BT101 (CR2032) nas FAT, pelos manuais; nos Slim ainda a confirmar.
  - **Onde aparece:** o bloco "RELÓGIO DO CONSOLE" do RELATORIO.TXT, logo depois da identificação, e o resumo na tela.
  - **A NVM:** o `NVM_BACKUP.BIN` vai também para dentro de cada `SESSAO_nnnn`. O analisador do PC compara a NVM de uma
    sessão com a da anterior, para separar a bateria da configuração que não grava.
- **No PS1:** a sessão nova é o maior número já gravado no cartão + 1, mesmo que o técnico tenha apagado uma do meio.
  Quando o índice do cartão enche, as linhas mais antigas saem dele; as sessões continuam no cartão.
- A data vem do relógio do PS2, que guarda o horário do Japão (UTC+9; o ps2sdk, `osd_config.h`). A bancada converte
  para o fuso e o horário de verão configurados na BIOS e mostra também a hora crua do relógio, para conferir.
- Se um destino falhar (sem cartão, pendrive cheio), o outro grava, e a tela diz onde ficou cada parte.

## O PS1 (P78 Fase B)

O cartão do PS1 tem 15 blocos de 8 KB. Cada sessão ocupa 1 bloco, `B?BANCADA-nnnn`, em que `?` é a região da BIOS (A, E
ou I). O índice é o bloco `B?BANCADA-INDICE`, com uma linha por sessão (`sessao;id;familia;placa;estado`).

Cada bloco começa com o cabeçalho "SC" que a BIOS mostra: o título em Shift-JIS e um ícone de 16 × 16. O texto vem a
partir do byte 512, em UTF-8 com acentos: o resumo das medidas e o laudo. Os 4 últimos bytes são o CRC32 do resto. A
sessão é gravada, lida de volta e conferida antes do índice. Um índice estragado (o CRC não confere) é refeito, e as
sessões continuam no cartão. Sem espaço, a bancada avisa e não apaga nada.

O ID do console tem o formato `PS1|PSONE-B<versão da BIOS>-<região>-<série>`.

O disco de teste (`tools/bancada/padrao.py`): o `PADRAO.BIN`, com 200.000 setores no disco de console. Cada setor tem
"PADR", o índice do setor no arquivo, dados e o CRC32. Na dupla leitura, a assinatura dos blocos é FNV-1a, porque o
CRC32 de vários setores que terminam com o próprio CRC é constante.

## O que vai além das ferramentas da época (13/11/2026)

As ferramentas de diagnóstico do PS2 dos anos 2000 rodavam só no console: davam "passou/falhou" na tela, com limites
fixos, sem histórico e sem comparar consoles. A bancada grava as medidas brutas, e o PC faz a análise.

- **Mapa da superfície** (`MAPA_SUPERFICIE.CSV`, no Checkup geral): 128 pontos do centro à borda do disco. Em cada um,
  o tempo da busca até ele e o de uma leitura sequencial de 16 setores logo depois.
- **Relógios** (`RELOGIOS.CSV`): o intervalo entre VSyncs medido pelo contador do EE (média e desvio padrão) e os ciclos
  do EE contados em 10 viradas de segundo do relógio do Mechacon. Os dois cristais são independentes, e a diferença em
  ppm diz o quanto um anda em relação ao outro (incerteza ~10 ppm). No PCSX2 o número reflete a velocidade da emulação.
  Só entram as chaves medidas na sessão: a Rápida não tem as do VSync nem as do SIF. Antes ela gravava 0, e o
  analisador contava esse 0 como medida. O analisador também ignora esses zeros nos relatórios antigos.
- **O leitor medido no IOP** (BC6, 14/11; todos os modos): o módulo próprio `leitor_iop.irx` (fica em
  `engines/ps2/bancada/iop`) lê e busca pelo cdvdman direto no IOP. Ele mede com o relógio do IOP (`GetSystemTime`,
  convertido pelo `SysClock2USec` do próprio IOP), sem a ida e volta pelo SIF no meio. Faz a busca longa ida e volta e
  uma leitura de cada zona (64 setores, depois de uma leitura longe que tira o bloco do buffer do leitor).
  - **A assinatura:** é comparada com a 1ª passada e conta como mais uma releitura.
  - **A resolução:** é a espera entre duas consultas do fim do comando, 20 µs.
  - **No relatório:** a linha "Medido no IOP" na seção do leitor e, no `MEDIDAS.CSV`, as chaves
    `leitor_iop_busca_ida_us` e `leitor_iop_busca_volta_us`. A diferença para os tempos do EE é o custo do caminho
    (o SIF e o EE), não do leitor.
  - **Se o módulo não carregar ou não responder:** sai "não medido" com o id e o retorno, e os tempos ficam só os do EE.
- **A RAM do IOP** (BC18, 14/11; no Rápido e no Geral): a linha "RAM do IOP" das memórias, com os KB testados, os
  livres e a primeira palavra errada. No `MEDIDAS.CSV`, a chave `iop_ram_erros`.
- **O som** (BC17, 14/11; só no Geral, a sonda "Som (SPU2)"):
  - **A memória de som:** a linha "Memória de som (SPU2)", com a faixa testada e os erros. Erro nela marca o sintoma
    `spu_ram_com_erro`. No `MEDIDAS.CSV`, a chave `spu_ram_erros`.
  - **O tom guiado:** a linha "Som (guiado)", com a esquerda e a direita. Um lado mudo com a memória certa aponta para
    a saída de áudio, o cabo ou a TV.
- **O disco de teste do PS2** (DT-469, 14/11): com a `BANCADA_PS2.iso` no leitor, a bancada acha o `PADRAO.BIN` e
  confere cada setor que lê dele, nas zonas do leitor (os 64 setores de cada bloco) e na varredura (todos). Cada setor
  tem "PADR", o índice dele no arquivo e o CRC32. Um setor que lê sem erro mas não bate é **dado errado de verdade**,
  e marca o sintoma do leitor instável. No relatório: a linha "Disco de teste (PADRAO.BIN)" na seção do leitor e na da
  varredura, com o primeiro setor errado. Com um disco qualquer, a bancada só compara as leituras.
- **O mínimo de retentativas** (`trycount 1`): no cdvdman do ps2sdk, o valor vai direto ao comando de leitura do
  Mechacon, e o 1 desliga a primeira recuperação por software do cdvdman. A recuperação com o trycount de 2 a 5 e o
  significado do 0 dentro do Mechacon não estão documentados. Por isso o relatório diz "mínimo de retentativas", e não
  "sem retentativa". Ler sem nenhuma retentativa pediria o comando cru ao Mechacon, que a bancada não usa.
- **Sintomas** (`SINTOMAS.CSV`) e **solução** (`SOLUCAO.CSV`, escrito pelo técnico depois do conserto:
  `componente;resolveu`, o id do componente da base e `sim` ou `nao`).
- **O analisador no PC:**

  ```
  python tools/bancada/analisar.py <pasta BANCADA copiada do pendrive> [outras pastas BANCADA]
  ```

  Grava `ANALISE.HTML`, `ANALISE.json` e `PESOS_SUGERIDOS.CSV`. Faz três coisas:
  1. **A frota:** cada medida contra os consoles da mesma família (mediana, MAD e o z-score robusto; |z| > 3,5 é fora
     do normal). Só julga com 5 consoles ou mais.
  2. **O mapa:** tira a tendência e procura os pontos 25% ou mais lentos, as faixas lentas (3 pontos seguidos) e um
     padrão periódico (a transformada de Fourier do resíduo, com o pico concentrando mais de 30% da energia e passando de
     3% do tempo típico). O padrão periódico sugere disco empenado ou o trilho/engrenagem do carrinho.
  3. **Os pesos:** os consertos registrados atualizam, por Bayes, o peso de cada par sintoma × componente. É só
     sugestão: nada muda na base sem a revisão do usuário.

## A sessão parcial

SELECT na fila cancela as sondas que faltam e grava o que já foi medido. O relatório diz "SESSÃO CANCELADA", e as
sondas que não rodaram aparecem como "cancelada". O índice marca o estado `parcial`.
