# Músicas, ambientes, música dinâmica e sustos

Arquivos:
- Studio: aba **🎵 Músicas**, que grava o `music.json` do projeto.
- Arquivos copiados para o projeto: `audio/musicas`, `audio/ambientes` e `audio/sustos` (versionados, com licença do
  usuário).
- Faixas do CD geradas pelo build: `music/NN_<id>.wav`, fora do git.
- Código do jogo: `src/music.c` e `include/music.h`; o build gera `src/music_data.c`.
- Core: `src/Ps1Engine.Core/Audio/MusicLibrary.cs`, `GameMusic.cs` e `MusicAssets.cs`.

## A biblioteca

A pasta padrão é `DocumentaçãoExterna/sounds/Agrupados`; outra pasta pode ser apontada pela variável
`PS1_MUSIC_LIBRARY`. São 444 arquivos (1,1 GB). Cada um é separado por **título, ordem, pacote, gênero, estilo, tipo,
modo no jogo e onde aplicar**, pelo nome do pacote e do arquivo e pela duração (medida com o ffprobe e guardada num
cache).

| Pacote | Tipo | Gênero / estilo | Onde aplicar |
|---|---|---|---|
| Analog terror (22) | Música | Terror. Estilos: drone, tensão, experimental, urbano noturno, subterrâneo, downtempo, vinheta VHS, synth retrô, melancólica | Menu, abertura, perseguição, exploração por tipo de sala, final e créditos |
| Fear Vol1 Bad Omens (loop) | Música | Terror, loop de tensão | Perseguição ou sala de perigo |
| Soundscapes Vol. 1 e 2 (48) | Ambiente | Industrial, elétrico, natureza/insetos, noturno, sobrenatural, atmosférico | Ambiente em loop por tipo de sala; os sobrenaturais também servem de susto |
| 99Sounds Rain And Thunder (64) | Ambiente e efeito | Chuva (esgoto, rua, trânsito, guarda-chuva, janela), tempestade ao longe, trovão forte | Chuva em loop; trovão como susto com relâmpago |
| Electro Drums, Retro Drum Machines | Batida | Eletrônica, eletrônica anos 80 | Instrumento para compor; FX eletrônico como susto |
| Factory Vol. 1 | Instrumento, batida e efeito | Industrial | Golpes e efeitos de fábrica como susto |
| VBR MP3 (Music 2000) | Música, batida e instrumento | Aulas, riffs (Industrial, Big-Beat, RNB), loops de bateria e amostras | Seguir a licença do Music 2000 |

**A separação é uma sugestão:** o Studio não ouve os arquivos. Ouça na aba (**▶ Ouvir** toca os primeiros 45 s) e
troque gênero, estilo e modo da música do jogo.

## O que vai para o jogo

- **Músicas:** cada uma vira uma **faixa de áudio do CD** (CD-DA, 44,1 kHz estéreo). O leitor toca sozinho, sem
  gastar a memória de som. O build:
  1. converte com o FFmpeg;
  2. iguala a altura (`loudnorm`) e aplica o volume, o corte (começo e duração) e as entradas e saídas suaves;
  3. numera as faixas (a 1ª de áudio é a 2): primeiro as telas, depois as salas, depois as que só estão na sala de som.

  Cada minuto ocupa ~10 MB do CD. Uma faixa tem no mínimo 4 s.
- **Onde toca:**
  - tela de início, menu (sem música própria, continua a de início);
  - tela do final, créditos (sem música própria, continua a do final);
  - fim de jogo (morte), abertura do estúdio;
  - **perseguição**.
- **Volume por sala:** cada sala tem o volume da música (0 a 200%). O jogo muda o volume do CD na hora: a mesma
  faixa serve salas com volumes diferentes (no exemplo: corredor apertado 80%, avenida aberta 120%).
- **Salas:** cada sala tem uma música e um **ambiente em loop**. O build mistura o ambiente dentro da faixa da sala
  (`amix`); uma faixa por combinação, e salas com a mesma combinação dividem a faixa. Uma sala só com ambiente vira
  uma faixa de ambiente. Sem `music.json`, vale o campo antigo "faixa do CD" da sala.
- **Música dinâmica:** quando um inimigo da sala persegue ou ataca o jogador (`Combat_AnyChasing`), a música de
  perseguição entra com fade cruzado. Depois de N segundos (5, por padrão) sem perseguição, volta a da sala.
- **Sustos** (suspense sem inimigo): um som curto na memória de som (SPU), cortado e na taxa escolhida. Cada susto
  tem:

  | Campo | Opções |
  |---|---|
  | Sala | uma sala, ou todas |
  | Quando toca | aleatório (entre X e Y s na sala), ao pisar numa área (caixa em metros), um tempo depois de entrar, ou **ao examinar**: Interagir apertado dentro da área. O Studio copia a área de um objeto examinável da sala (baú, cama...) com o alcance do braço (0,55 m, o `INTERACT_REACH` do jogo) |
  | Chance | em % |
  | Outros | "uma vez só", volume e **relâmpago** (a tela soma branco e apaga em ~0,3 s) |

  O sorteio é um LCG de 32 bits igual no jogo e no Studio (`ScareSim`).
- **Sala de som:** item **SALA DE SOM** no menu de título (ação nova `TITLE_MENU_ACTION_SOUND_TEST`). Lista as faixas
  com título e duração; **X** toca, **START** para, **TRIÂNGULO** volta.
  - **Capa** de 96x96 à direita da lista: uma imagem do projeto (cortada no quadrado) ou a capa **gerada** (degradê na
    cor do modo, linhas de TV, o número da faixa grande e o título). Fica em `\ASSETS\COVERS\CAPA<NN>.TIM`.
  - O jogo lê todas as capas de uma vez ao entrar, na arena livre (cada leitura do CD para o CD-DA, então lê uma vez
    só e a música volta), e copia direto para a tela.
  - O título inteiro sai embaixo, com o estilo das legendas (fonts.json), com o efeito do estilo.

## Formato: CD-DA ou XA

Escolha em **📍 Onde toca → Formato no CD** (o `music.json` guarda `"format"`).

| | CD-DA | XA |
|---|---|---|
| Qualidade | 44,1 kHz estéreo 16 bits (de CD) | 37,8 kHz estéreo ADPCM de 4 bits |
| Espaço | ~10 MB por minuto de cada música | ~2,5 MB por minuto, mas os 8 canais de um arquivo têm o tamanho da mais longa |
| Trocar de música | procura a faixa no disco (fade cruzado de ~0,5 s) | no mesmo arquivo: só o filtro (`CdlSetfilter`), na hora e no mesmo ponto do tempo |
| Exemplo (8 músicas) | 103 MB | 45 MB (`\ASSETS\XA\MUS1.XA`) |

Como o XA é montado (`XaMusic`):
1. Cada música vira XA pelo psxavenc (`-t xa -f 37800 -c 2 -F 1 -C k`). Ele grava só os setores de áudio, em
   sequência: 18,75 por segundo.
2. O build intercala até 8 músicas num arquivo: o setor `j×8+k` é o setor `j` da música do canal `k`.
3. Em velocidade dupla o leitor lê 150 setores por segundo. Com `CdlModeRT|CdlModeSF` e o filtro no canal `k`, o
   próprio leitor toca só aquela música (1 setor a cada 8).
4. A marca de fim de arquivo sai de todos os setores; o jogo recomeça o arquivo pelo tempo.

O jogo de referência (MeuJogoPS1) usa XA; a CasaFechada usa CD-DA. Assim os dois formatos são testados no
emulador.

## Memória de som

A área do banco de sons passou de 186 KB para **378 KB** (0x1800 a 0x60000), usando a "zona de sala", que estava
quase sem uso. A zona de sala agora fica entre 0x60000 e 0x66FFF. Antes ela ia até 0x6FFFF e cruzava o reverb Echo/Delay,
que começa em 0x67FC0. Os 33 sons do jogo usam ~130 KB, e os 5 sustos do exemplo ~120 KB.

O jogo lê cada som de uma vez num buffer de 64 KB: um susto pode ter até ~10 s a 11025 Hz, ~5 s a 22050 Hz ou ~2,5 s
a 44100 Hz. O Studio avisa se passar disso.

## Exemplo (MeuJogoPS1)

8 músicas do Analog terror (~103 MB no CD):

| Onde | Música |
|---|---|
| Início e menu | "Menu Downtempo" |
| Abertura | "Vanity VHS Intro" |
| Perseguição | "Shifting Creatures" |
| Final e créditos | "Remember That Horror Synth" |
| Fim de jogo | "Dusty Tension Loop 1" |

| Sala | Música | Ambiente |
|---|---|---|
| Hall | "Nasty Drone Ambience" | relógio |
| Corredor | "Decayed Liminal Entities" | respiração noturna |
| Rua e avenida | "Dead City Ambience" | chuva na rua |

Sustos:
- trovões com relâmpago na rua e na avenida;
- sino fantasma no meio do corredor (área, uma vez);
- caixinha de música no hall (ao entrar, chance de 60%);
- rangido ao examinar o baú do hall (uma vez);
- passos molhados no corredor.

A **CasaFechada** usa a mesma base com 2 salas (relógio na sala de estar, trovão com relâmpago, sino, caixinha, passos).

## Prova

- **MusicTests:**
  - a classificação (Analog terror, Fear, chuva, trovão, soundscapes, Music 2000, baterias);
  - o catálogo real (444 arquivos, 23 músicas de terror) gera `musicas_catalogo.csv`;
  - a numeração das faixas sem repetir;
  - a validação (referências quebradas, susto grande demais para os 64 KB);
  - os sustos (área só ao entrar, uma vez só, aleatório, por entrada);
  - o C gerado;
  - o build com o FFmpeg: 44,1 kHz estéreo, mínimo de 4 s, não converte de novo sem mudança, apaga só as faixas que
    ele mesmo fez, e um WAV posto à mão fica;
  - nomes de arquivo sem acento e o susto cortado.
- **MusicUiTests:** abrir a aba não regrava nada; a biblioteca lida; acrescentar música, ambiente e susto; onde toca;
  tirar uma música tira os usos dela.
- **Emulador:**
  - `MUSICTEST OK`, que muda conforme o formato:
    - em **CD-DA**, cada faixa no TOC do disco tem os setores que o Studio calculou (mais o pregap da seguinte), e a
      1ª toca, confirmada pelo subcanal Q;
    - em **XA**, o arquivo no disco tem os setores calculados; a 1ª música toca e o leitor está dentro do arquivo
      lendo setores de áudio XA (`CdlGetlocL`: arquivo 1, bit de áudio); a troca para outra música do mesmo arquivo
      **não volta ao começo** (a posição continua andando).
  - `MUSICRESUME OK` (nos dois formatos): uma leitura de arquivo para a música e ela é retomada sozinha. O avanço da
    posição bate com o tempo que passou (150 setores/s no XA, 75 no CD-DA), com até 1 s de folga. A retomada parte
    da **posição real do leitor** guardada quando a leitura começou (não do instante em que a música foi pedida: o
    leitor pode levar ~1,4 s procurando a faixa; esse erro apareceu no teste do CD-DA, 220 setores para 113, e foi
    corrigido). Medidas: XA 203 setores para 227; CD-DA (CasaFechada) 107 para 113.
  - `SCARETEST OK`: o mesmo roteiro do Studio (semente 777, com Interagir a cada 2 s na área) dá as mesmas contagens,
    e cada susto está no banco.
  - `COVERTEST OK`: a capa de conferência lida do CD, conferida no cabeçalho, copiada para a tela e lida de volta: o
    centro igual ao do Studio. As capas de todas as faixas são lidas como a sala de som lê (8 de 8).
  - `CDDATEST OK`: os tons de teste da esteira agora vêm depois das músicas (`music/90_`, `91_`).
  - `SOUNDTEST OK`: 38 sons, com os sustos, carregados e tocados até o fim.
  - No jogo de teste, a música de perseguição entra (`PS1ENGINE:MUSIC perseguicao`). O tempo do quadro 240 não mudou
    (241 de 263 linhas).

## Limites conhecidos

- **A música para enquanto o jogo lê o CD** (troca de sala, carregamento por distância, capas), nos dois formatos: o
  leitor só faz uma coisa por vez. Ela volta sozinha **do ponto onde estaria**, meio segundo depois da última leitura
  (MUSICRESUME). Correção de uma afirmação anterior: o XA **não** toca junto com a leitura de outros arquivos; as
  vantagens dele são o tamanho e a troca instantânea entre as músicas do mesmo arquivo.
- XA intercalado tem as músicas do mesmo arquivo do tamanho da mais longa: as mais curtas repetem dentro dele (as com
  loop) ou ficam em silêncio. Músicas de tamanhos muito diferentes no mesmo grupo gastam espaço.
- As faixas convertidas não vão no git. Sem o FFmpeg (`tools/ffmpeg`), o build avisa e o jogo sai sem aquelas músicas.
- A separação da biblioteca é pelo nome e pela duração (o Studio não ouve).
- O teste automático não ouve o som: confere tamanho, posição no disco, sorteio e banco. Ouvir é com você.
