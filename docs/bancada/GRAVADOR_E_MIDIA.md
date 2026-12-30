# O gravador e a mídia do usuário (14/11/2026)

## O aparelho

- **O que o Windows diz:** `Slimtype DVD A DS8A8SH USB Device`, firmware `KC2D`, letra `E:`. A caixa é genérica ("External DVD optical disk driver"), sem marca nem modelo; o gravador de dentro é um **Lite-On DS-8A8SH** (Slimtype é a marca de leitores finos da Lite-On), ligado ao USB por uma placa ponte.
- **Formato:** leitor fino de bandeja (o de notebook), para CD e DVD de 12 cm.
- **Velocidades de gravação** (de uma listagem de loja; a Lite-On não publica mais a ficha deste modelo):

  | Mídia | Velocidade máxima |
  |---|---|
  | CD-R | 24x |
  | CD-RW | 24x |
  | DVD-R e DVD+R | 8x |
  | DVD-RW | 6x |
  | DVD+R DL e DVD-R DL (camada dupla) | 6x |
  | DVD-RAM | 5x |

- **Manual:** a Lite-On não tem manual de usuário para esse leitor (é peça OEM para montar em notebook e caixa externa); a caixa só traz o "ligar e usar" e os cuidados (longe de ímã, deitado numa mesa reta, sem aperto). A ficha técnica oficial não está mais no site. O que vale são as velocidades acima e o que o próprio programa de gravar mostra com o disco dentro.
- **O que não foi medido:** a velocidade mínima de gravação aceita para os seus CD-R (leitores finos costumam não descer muito em CD-R) e a lista de modos de escrita (o Windows não respondeu pelo IMAPI). O ImgBurn mostra os dois com o disco dentro: a lista "Write Speed" e o "Supported Write Modes".

## A mídia: CD-R Smartbuy

- O usuário grava em CD-R Smartbuy.
- A marca na capa não diz quem fabricou o disco: as marcas compram de fábricas diferentes (CMC, Ritek, Taiyo Yuden, Verbatim/MKM) e trocam de fábrica entre os lotes. Quem decide a qualidade é a fábrica do lote.
- **Conferir cada lote:** no ImgBurn, com o disco virgem dentro, o painel da direita mostra o "ATIP" (o fabricante real do CD-R). Anotar aqui o fabricante de cada lote.

| Lote | ATIP (fabricante real) | Resultado na bancada do PS1 |
|---|---|---|
| (a preencher) | não medido | não medido |

## O que dá para fazer com ele

### PS1 em CD-R: adequado

- **Gravar:** sim. Ele grava as imagens de PS1 (`.cue/.bin`, dados em modo 2 e faixas de áudio) em disco inteiro (DAO), que é o que o PS1 precisa.
- **O que manda no resultado:** não é o gravador. São três coisas:
  1. **o disco:** a fábrica do lote (o ATIP);
  2. **a velocidade:** quanto mais baixa, melhor a marca no disco; a mais baixa que ele oferecer;
  3. **o leitor do console:** um laser cansado lê bem o disco prensado e falha no CD-R, que reflete menos luz.
- **Para o console abrir o CD-R:** o PS1 (e o PS2 no modo PS1) só dá boot por CD-R com desbloqueio: um chip, o truque da troca de disco, ou, no PS2, um carregador de PS1 pelo FMCB. Sem isso, o gravador não resolve.
- **Jogos com proteção LibCrypt** (alguns jogos europeus): a proteção fica no subcanal do disco. A imagem precisa vir já corrigida, ou com o arquivo `.sbi` e um gravador que escreva o subcanal; o modo de escrita do subcanal deste leitor não foi medido.

### PS2 em DVD: o gravador serve, o console é que não abre

- **Gravar:** sim. DVD-R de camada simples a 4x é o melhor caminho para o PS2 (o leitor do Slim lê o DVD-R melhor que o DVD+R e muito melhor que o de camada dupla).
- **O console do usuário (SCPH-90006) não abre DVD gravado sozinho.** Precisa de um destes:
  - **um chip** no console;
  - **o FMCB (ou o PS2BBL) com o ESR:** o disco gravado é marcado como DVD de vídeo pelo ESR e aberto pelo menu do FMCB; a família 9000x precisa da versão do FMCB certa para a data da BIOS (a bancada do PS2 mede a ROMVER);
  - **o MechaPwn:** muda o controlador do leitor para aceitar disco gravado. A regra da bancada proíbe a bancada de fazer isso (ela nunca grava na NVM nem no controlador do leitor); é decisão do usuário, por conta própria, e o erro pode inutilizar o leitor.
- **O caminho que o usuário já usa é melhor para este console:** o OPL pelo pendrive. Não gasta o leitor do PS2, não depende da mídia e não precisa de desbloqueio para os ELF.

## Quanto dá certo

Não há como dar uma porcentagem honesta sem medir. Os números de fórum mudam com cada lote de disco e cada console. O que dá para dizer:

| O quê | Chance | Do que depende |
|---|---|---|
| Gravar o CD-R de PS1 sem erro no PC | alta | o lote do disco; a verificação do ImgBurn diz na hora |
| O CD-R gravado ler no console | média a alta | o laser do console, o lote do disco, a velocidade |
| O console dar boot no CD-R | nenhuma sem desbloqueio | chip, troca de disco ou carregador pelo FMCB |
| Gravar o DVD-R de PS2 sem erro | alta | o lote do disco |
| O SCPH-90006 abrir o DVD-R | nenhuma sem desbloqueio | chip, FMCB+ESR ou MechaPwn |

**A medida de verdade:** a bancada do PS1. O disco dela traz o `PADRAO.BIN` (cada setor marcado com o próprio número e um CRC32), e o teste do leitor conta, no console, os setores lidos com erro e os que vieram com o dado errado nas três zonas do disco. Gravado num CD-R Smartbuy, o relatório diz quanto daquele disco o leitor do console lê certo. Esse número vai para a tabela dos lotes acima.

## Fontes

- Velocidades do DS-8A8SH: listagem da Newegg (https://www.newegg.com/p/N82E16827106371), a única que cita o modelo.
- Mídia e velocidade para PS2: fórum do ImgBurn (https://forum.imgburn.com/topic/2160-backing-up-ps2-discs, https://forum.imgburn.com/topic/7591-dvds-will-not-play-in-playstation-2).
- O aparelho: lido do Windows em 14/11/2026 (Win32_CDROMDrive).
