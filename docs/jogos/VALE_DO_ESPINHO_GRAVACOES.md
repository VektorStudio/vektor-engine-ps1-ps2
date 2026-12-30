# Hollow Creek: as gravações do Filme 3D no celular (29/10)

As animações de dano e de morte do Hollow Creek ainda são as da engine (iguais para todo personagem humano). Com o
modo 🎬 Filme 3D do app de captura, cada movimento gravado no celular vira um clipe do personagem no PS1 e troca o
da engine com o mesmo nome. Este é o roteiro de cada gravação.

## O espaço é curto: grave curto

Os clipes ficam no espaço dos personagens, e ele está cheio (78 de 78 KB: a Claire 42 KB e o Otis 36 KB). Cada
segundo de clipe custa cerca de 2,6 KB no Otis (11 peças, 15 poses por segundo) e 2,9 KB na Claire (12 peças). Os
tempos abaixo já são os menores que ainda leem bem. Eu ponho no jogo um por vez, na ordem da tabela, e o gate mede: se
o espaço acabar, os últimos ficam de fora ou ficam mais curtos, e eu aviso.

## A lista (na ordem de prioridade)

| # | Quem | O nome do clipe | Tempo | O que fazer na frente do celular | Onde aparece no jogo |
|---|---|---|---|---|---|
| 1 | Otis | `queimar` | 2 s | De pé no lugar, se debatendo: bate nos braços e no peito como quem apaga fogo, a cabeça jogando para os lados, os joelhos dobrando. Termine na mesma postura em que começou (o jogo repete o clipe enquanto ele queima). | A morte na caldeira (`queimar_inimigos 4`) |
| 2 | Otis | `de joelhos` | 2 s | Os 3 tiros: um tranco para trás, os joelhos cedem e ele cai ajoelhado, as mãos no chão, ofegando. Termine parado de joelhos (o jogo segura a última pose os 12 s). | O chefe derrubado |
| 3 | Otis | `morrer` | 2,5 s | Depois do fogo: ainda de pé, cambaleia, cai de joelhos e tomba para a frente. Termine deitado de bruços, parado. | O fim do Otis |
| 4 | Claire | `morrer` | 2,5 s | Atingida pelo cutelo: leva a mão ao lado do corpo, cai de lado e fica caída. Termine deitada, parada. | O "Fim de jogo" |
| 5 | Otis | `ser atingido tronco` | 0,6 s | Um tranco curto para trás, o peito recuando, e volta. | O tiro no corpo |
| 6 | Otis | `ser atingido cabeca` | 0,6 s | A cabeça joga para trás e para o lado, as mãos sobem até o rosto. | O tiro na cabeça |
| 7 | Otis | `ser atingido perna` | 0,6 s | A perna da frente dobra e ele quase cai, apoiando o peso na outra. | O tiro na perna (ele manca depois) |
| 8 | Otis | `ser atingido braco` | 0,6 s | O braço da frente recua, encolhido junto ao corpo. | O tiro no braço |
| 9 | Claire | `ser atingido` | 0,6 s | O golpe recebido: o corpo encolhe para o lado e volta. | O golpe do Otis |

Os nomes têm de ser exatamente esses, sem acento (`cabeca`, `braco`): é por eles que o jogo acha o clipe. Os itens 5
a 8 só funcionam no Otis porque a engine já sabe onde o tiro pegou; o item 2 precisa que eu troque uma linha da IA do
Otis (`animar "ser atingido"` vira `animar "de joelhos"`), o que faço quando a gravação chegar.

## Como gravar

1. **O lugar:** um cômodo com luz forte e de frente, parede lisa atrás, espaço para cair (um colchonete). Roupa justa e
   de cor diferente da parede.
2. **O celular (o Galaxy A52s):** no tripé ou apoiado e parado, de pé (retrato), a uns 3 m, na altura do peito. O
   corpo inteiro tem de caber no quadro do começo ao fim, inclusive caído. Meça a distância do celular até você (a
   trena): o app pede.
3. **O app:** o modo 🎬 Filme 3D (o roteiro de teste está no [CAPTURA_GUIA.md](../ps2/CAPTURA_GUIA.md), seção 8.1; o
   modo ainda não foi provado no aparelho, a DT-227). Grave cada movimento 3 vezes seguidas na mesma tomada, com 2 s
   parado entre elas: eu escolho a melhor pelo corte.
4. **O ator:** o Otis é pesado e lento (1,88 m, a barriga grande): os movimentos dele são largos e atrasados. A Claire
   é leve e rápida.
5. **Mande as tomadas** (`.psmov3d`) para o PC, numa pasta qualquer, com o nome do movimento (ex.: `otis_queimar.psmov3d`).

## O que eu faço com cada tomada

```bash
ps1cli filme3d importar projects/ValeDoEspinho otis_queimar.psmov3d --personagem Otis --clipe queimar --inicio 1.2 --fim 3.2
```

(Na aba 🎬 Filme 3D do Studio é o mesmo: os campos "Clipe de" e "com o nome".) O `--inicio` e o `--fim` cortam a
melhor das 3 vezes. Depois o build, o gate com o robô e a conta do espaço, e o commit, um clipe de cada vez. A Claire
não precisa do `--personagem` (o vazio é o jogador).
