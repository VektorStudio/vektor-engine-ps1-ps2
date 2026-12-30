# Sons do jogo (biblioteca Music 2000)

## O que foi analisado

A pasta `DocumentaçãoExterna/sounds` tem a **biblioteca de amostras do Music 2000** (Codemasters/Jester, 2000) em **duas cópias idênticas** (`Sample library` e `Music_2000_Sample_library_44k_WAV_RIP/Sample library`), o manual (PDF) e a licença. Cada cópia: **2.888 WAV**, 469 MB, 93 minutos, todos PCM 16 bits 44,1 kHz (2.883 mono, 5 estéreo), de 0,04 s a 7,9 s. Nenhum arquivo corrompido. A análise completa (contagem por família, tipo, uso e estilo) está em [SONS_BIBLIOTECA.md](SONS_BIBLIOTECA.md).

**Como foram separados** (pelo nome da pasta, `família_tipo`):

| Família | Tipos |
|---|---|
| Baixo | acústico, elétrico (notas/riffs), sintetizado |
| Guitarra | acústico, distorcido e elétrico (notas, riffs, wah), efeitos |
| Melodia | acústico, sintetizador forte/suave, ataque curto |
| Órgão, Pad (fundo) | acústico, elétrico, sintetizador forte/suave |
| Percussão | bumbo, caixa, chimbal, pratos, tons, metal, madeira, do mundo, corpo e voz, estranha |
| Voz | rap (10 vozes), canto (12), falada (2) |
| Efeito sonoro | animais, musical/sintético, objetos e natureza |
| Vinil | chiado, scratch, paradas |

**Uso no jogo** (sugerido): efeito do jogo, instrumento (nota), loop/riff de música, voz, ambiente (fundo).

**Gênero:** as amostras **não têm gênero**. No Music 2000, os gêneros (Beat, Drum'n'Bass, House, Rock, Techno, Trance — segundo o manual) pertencem à **biblioteca de riffs**, que não está nesta cópia. O Studio mostra um **estilo sugerido pelo tipo de instrumento** (ex.: baixo sintetizado → eletrônica; guitarra distorcida → rock pesado; percussão estranha e efeitos musicais → terror/suspense) e deixa isso claro na tela. Se você tiver a biblioteca de riffs do Music 2000, ela daria o gênero de verdade.

## Licença (decisão do usuário: biblioteca local)

A licença permite usar os sons em obras criadas por você (jogos inclusive) desde que a mídia ou a embalagem tragam o **logo do Music 2000** e que seja **enviado à Codemasters um aviso** do uso. Ela **não permite** pôr os sons dentro de um produto comercial de criação de música ou vídeo — e o Studio é uma ferramenta de criação. Por isso:

- a biblioteca fica só no seu computador (`DocumentaçãoExterna/` já é ignorada pelo git);
- os sons convertidos (`assets/audio/m_*.vag`) e `src/sound_bank_data.c` ficam fora do git (`.gitignore`);
- o projeto versiona só as **escolhas** (`sounds.json`: caminhos dentro da biblioteca, volume, taxa, duração);
- num computador sem a biblioteca, o jogo compila e roda **sem esses sons** (banco vazio em `src/sound_bank_default.c`).

Ao publicar um jogo com estes sons, cumpra a licença (logo + aviso). A engine não faz isso por você.

## Sons padrão do jogo (15 espaços)

Escolhidos **pelo nome e pela medição** (duração, volume, começo sem silêncio) — eu não consigo ouvir os sons; ouça na aba **🔊 Sons** e troque o que não gostar.

| Espaço | Toca quando | Som padrão | Taxa | Até |
|---|---|---|---|---|
| TIRO | cada disparo (R2 + X) | `sound effect_objects/explosion.wav` | 22050 | 0,7 s |
| PASSO | cada passo (andar 70%, correr 100%) | `percussion_kickdrum/floor hit 1.wav` | 11025 | 0,25 s |
| JDANO | golpe de inimigo no jogador | `percussion_human/aaahh.wav` | 22050 | 1 s |
| JMORTE | vida do jogador a zero | `sound effect_musical/nightmare.wav` | 11025 | 2,5 s |
| IDANO | tiro acerta um inimigo | `percussion_strange/shocked.wav` | 22050 | 0,6 s |
| IMORTE | inimigo sem vida | `percussion_strange/insect death.wav` | 22050 | 1,2 s |
| CAO | bote do cão monstro | `sound effect_musical/horrid.wav` | 22050 | 1 s |
| CORVO | mergulho do corvo | `sound effect_animal/squawk.wav` | 22050 | 0,8 s |
| ARANHA | bote da aranha | `sound effect_animal/reso cricket.wav` | 22050 | 0,8 s |
| ESTRAN | golpe da pessoa estranha | `percussion_human/vocal rev 1.wav` | 22050 | 1 s |
| IATACA | ataque de outro inimigo | `percussion_strange/hard hit.wav` | 22050 | 0,6 s |
| PERIGO | zona de perigo queima (no máximo 1/s) | `percussion_strange/sub zapp.wav` | 22050 | 0,6 s |
| PORTA | jogador entra num portal | `percussion_strange/door.wav` | 22050 | 1,2 s |
| MENUMV | cursor do menu do título | `percussion_human/finger click 1.wav` | 22050 | 0,2 s |
| MENUOK | escolha no menu do título | `percussion_metal/silver tap.wav` | 22050 | 0,5 s |

Os 15 ocupam **85 KB** dos 186 KB da Sound RAM reservados para eles (0x1800 a 0x30000, entre os sons globais e a área de sala).

## Como funciona

- **Studio → aba 🔊 Sons:** a biblioteca (achada sozinha em `DocumentaçãoExterna/sounds` ou escolhida com Procurar..., guardada no `config.ini`), o catálogo com filtro por família, uso e estilo e busca por nome; **Ouvir original**, **Ouvir como no PS1** (o som passa pela mesma conversão do jogo e o VAG é decodificado de volta, com a conta da SPU); os 15 espaços com volume, taxa e duração; **Usar no espaço escolhido**, **Padrão**, **Sem som**; **Salvar e converter**.
- **Conversão** (`src/Ps1Engine.Core/Audio/GameSounds.cs`): lê o WAV, corta na duração do espaço, suaviza os últimos 15 ms (sem estalo), baixa para 22050 ou 11025 Hz com **filtro passa-baixas** (seno janelado; sem ele, as frequências altas virariam chiado), ajusta o pico para −1 dBFS e codifica em VAG. O F5, o `ps1cli assets` e o build fazem isso sozinhos (a variável `PS1_SOUND_LIBRARY` aponta outra pasta para o CLI).
- **No jogo** (`src/sound_bank.c`): lê cada `\ASSETS\AUDIO\M_<ID>.VAG` do CD para a Sound RAM, confere lendo de volta e toca pelo nome (`Sound_Play("TIRO")`) numa voz livre, com a taxa e o volume de cada um.

## Provas

- `tests/Ps1Engine.Tests/GameSoundsTests.cs` (12 testes): classificação das pastas, leitura dos cabeçalhos e relatório, **troca de taxa** (o tom de 1 kHz fica com a mesma amplitude e as mesmas 2.000 passagens por zero; um tom de 15 kHz, que dobraria em 11025 Hz, cai a menos de 5%), corte/fim suave/pico, conversão completa com o C gerado, **VAG decodificado de volta com relação sinal/ruído acima de 20 dB**, sem biblioteca (mantém os convertidos), "sem som", som que não existe (para o build), validação do `sounds.json`.
- `tests/Ps1Engine.Tests/SoundsUiTests.cs`: filtro por família e busca, trocar o som do tiro, prévia do PS1 (22050 Hz, 0,7 s), volume inválido recusado, salvar e converter.
- **Emulador** (`verify.py emulator`, com a biblioteca deste computador): `SOUNDTEST OK sons=15 carregados=15 tocaram ate o fim=15 em 151 quadros` — os 15 VAG lidos do CD, conferidos na Sound RAM, tocados ao mesmo tempo em volume 0 com o pitch certo; o registrador ENDX da SPU (psx-spx: marca o fim da amostra, zerado ao ligar a voz) estava zerado logo depois de ligar e marcado em todos depois da duração do mais longo: cada som tocou inteiro no hardware, do endereço certo, e parou. Também foi conferido que o jogo compila sem o banco gerado.

## Limitações

- Os padrões foram escolhidos sem ouvir: confira na aba Sons.
- Só efeitos curtos (até 8 s) na SPU; música de fundo continua sendo CD-DA (faixas de áudio do disco).
- Sem som 3D (volume e lado pela posição): todos tocam no centro, no volume do espaço.
- Num computador sem a biblioteca, o gate não exige o `SOUNDTEST` (e diz isso no resultado).

## Vozes da SPU: grupos, distância e pan

As 24 vozes da SPU são repartidas em grupos fixos (`spu_audio.h`, `GameSounds.Groups` na Core), para um tipo de som nunca calar outro:

| Grupo | Vozes | Sons |
|---|---|---|
| Interface | 0–1 | menu (MENUMV, MENUOK) |
| Jogador | 2–7 | tiro, passos, dano e morte do jogador, item, porta, perigo |
| Inimigos | 8–15 | ataques, dano e morte dos inimigos |
| Ambiente | 16–21 | sustos (music.json) |
| Cena | 22–23 | sons das cenas (cutscenes) |

- **Prioridade:** com o grupo cheio, o som novo rouba a voz de menor prioridade (no empate, a mais antiga) se for igual ou mais importante; senão não toca. A prioridade é o volume já com a distância: um inimigo longe não cala os de perto.
- **Distância:** os sons dos inimigos e os sustos de área saem de onde estão (`Sound_PlayAt`). O volume é cheio até 2 m, cai em linha reta e some a 24 m; além disso o som nem disputa voz.
- **Pan:** pela direção em relação ao jogador (a frente dele). O ouvido do lado de lá fica com no mínimo 1/4, para não sumir.
- **Voz livre:** a voz é liberada quando o som acaba, pelo registrador ENDX da SPU. O bit só vale um quadro depois de ligar, porque antes ainda mostra o fim do som anterior. Antes disso, as vozes nunca eram liberadas, e depois de 24 sons todo som novo roubava uma voz.

Prova no hardware: **SPUGROUPTEST** (emulador). 10 inimigos perto: só 8 tocam, todos nas vozes 8–15. O menu continua com voz. Um inimigo a 20 m não rouba e a 30 m nem toca. Pan conferido nos registradores de volume da voz (à direita: L 2680, R 10722). A 13 m o volume é a metade. As vozes ficam livres depois do fim.

## Modulação de tom (PMON): vibrato

Com o bit PMON da voz *n* ligado (registradores 1F801D90h/92h), o tom dela varia pela saída da voz *n−1*. A voz 0 não tem modulação.

- **No código:** `SPU_PlayModulated` / `Sound_PlayModulated(som, moduladora)` usam um par de vozes seguidas do grupo. A moduladora toca muda, em volume 0, na voz de antes.
- **Nos sustos:** a opção **Vibrato** (aba Músicas → susto; campo `vibrato` no `music.json`) faz o tom do susto tremer pelo som de inimigo ferido (IDANO). Dá voz de monstro ou sirene sem gastar outro som na Sound RAM.
- **No exemplo:** o MeuJogoPS1 usa no **Sino fantasma** do corredor.

**Prova: PMODTEST (emulador).**
- O par fica no grupo ambiente: som na voz 17, moduladora muda na 16.
- O bit 17 acende no PMON (`20000`) e o 16 não.
- A voz 0 não aceita.
- Desligar apaga o bit.
