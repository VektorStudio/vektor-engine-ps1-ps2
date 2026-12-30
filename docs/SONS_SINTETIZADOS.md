# Sons sintetizados e passos no ritmo dos pés

## Sons feitos pelo Studio (sem licença)

O Studio gera sons próprios por síntese (`src/Ps1Engine.Core/Audio/SoundSynth.cs`). Não são amostras de terceiros, então podem ir para o git e funcionam em qualquer computador.

| Som | Como é feito |
|---|---|
| Passo (andar) | "tum" grave curto (seno que desce de 110 para 55 Hz) + raspado do sapato (ruído filtrado de 300 a 3000 Hz) |
| Passo (correr) | "tum" mais seco + raspado mais forte e um segundo raspado |
| Tiro | estalo forte (ruído agudo que cai em 40 ms) + estrondo grave que desce + cauda abafada |
| Pegar item | duas notas (lá e mi), como um sininho |
| Porta, dano, ataque de inimigo, menu (mover e confirmar) | combinações das mesmas partes |

O ruído usa uma semente fixa, então o mesmo som sai igual sempre. Depois da síntese, o som passa pela mesma conversão dos outros: corte, taxa do espaço, pico em −1 dBFS e VAG (ADPCM da SPU).

**No Studio (aba Sons):** os sintetizados aparecem primeiro na lista, na família "Sintetizado (sem licença)". Dá para ouvir o original e a prévia como no PS1, e usar em qualquer espaço.

**Espaços novos:** CORRER (passo de corrida) e ITEM (pegar item). Por padrão, PASSO, CORRER, TIRO e ITEM usam os sintetizados.

**Sem a biblioteca Music 2000:** cada espaço tem um som sintetizado de reserva. Num computador sem a biblioteca e sem o VAG já convertido, o build usa o de reserva, e o jogo não fica mudo.

**Nome no CD:** o ISO do PS1 aceita nomes de até 8 letras. O som de corrida se chama `M_CORRER`, porque `M_CORRIDA` passava do limite e o jogo não achava o arquivo (achado pelo `SOUNDTEST`). Um teste confere isso para todos os espaços.

## Passos no ritmo dos pés

Antes, o jogo tocava o passo em quadros fixos no código (andar 0 e 16, correr 0 e 10). Agora o **Studio acha os quadros de contato na própria animação** (`CharacterBuilder.ContactFrames`):

- em cada quadro, a peça mais baixa do personagem é a que está apoiada;
- quando ela troca (o outro pé passa a ficar mais baixo, por mais de 1 cm), é um passo.

Os quadros vão para o C, no clipe (`CharClip.steps`, até 4). O jogo toca **PASSO** andando e **CORRER** correndo quando o quadro da animação passa por eles. Se a animação for trocada no Studio, o som acompanha.

No jogador de exemplo: andar **0 e 16**, correr **8 e 18**. Na corrida, o código antigo tocava em 0 e 10, fora do pé.

O **tiro** toca no começo do disparo, como antes, junto com o clipe "atirar".

## Provas

- `SoundSynthTests`:
  - cada som tem a duração certa, pico em −1 dBFS, fim em zero e sai igual nas duas vezes;
  - o passo é grave;
  - os nomes no CD têm até 8 letras e todo espaço tem reserva;
  - sem a biblioteca, os 17 espaços ganham som;
  - os quadros de contato do jogador são 0 e 16 / 8 e 18, e vão para o C.
- Emulador:
  - `SOUNDTEST OK`: os 17 sons carregados do CD e tocados até o fim;
  - `STEPTEST OK`: um ciclo de andar e de correr passa por cada quadro de contato exatamente uma vez.
