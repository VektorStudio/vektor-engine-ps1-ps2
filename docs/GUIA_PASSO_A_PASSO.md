# Guia passo a passo: seu primeiro jogo de PlayStation 1

**Para quem é:** qualquer pessoa que queira montar um jogo de PS1 com a Vektor Engine, mesmo sem conhecer o hardware. Os detalhes técnicos estão em [DOCUMENTACAO_TECNICA_COMPLETA.md](DOCUMENTACAO_TECNICA_COMPLETA.md); os comandos de referência, no [MANUAL_DE_USO.md](MANUAL_DE_USO.md).

**O que você vai ter no fim:** um disco (`game.bin` + `game.cue`) que dá boot no emulador DuckStation, com uma sala 3D, efeitos sonoros, música de CD, neblina e save no memory card.

> **Regra de ouro da engine:** nada é "pronto" sem prova. Toda vez que este guia diz "funciona", existe um teste automático que confirma (seção 9).

---

## Passo 1 — Instalar as ferramentas (uma vez só)

| Ferramenta | Para que serve |
|---|---|
| GCC MIPS (`mipsel-none-elf-gcc` 12.3) | Traduz o código C para o processador do PS1 (MIPS R3000A) |
| `make` (w64devkit) | Executa a receita de compilação (`Makefile`) |
| Python 3 | Grava a imagem do CD e roda os testes |
| .NET SDK 8 | Roda o Studio e a ferramenta de linha de comando |
| DuckStation + uma BIOS de PS1 | Emulador onde o jogo roda (a BIOS é sua; a engine não fornece) |

Para conferir se está tudo certo, abra um terminal na pasta do projeto e rode:

```bash
tools/bin/ps1cli.exe toolchain
```

Precisa aparecer `OK` em cada linha. Se algo faltar, a seção 1 do [MANUAL_DE_USO.md](MANUAL_DE_USO.md) diz onde instalar.

## Passo 2 — Abrir o Studio e criar o projeto

1. Abra o `ps1engine.exe` (na raiz da pasta). O Studio abre no jogo de exemplo `projects/MeuJogoPS1`.
2. Para começar um jogo seu: menu **Arquivo → ✨ Novo projeto PS1...** e escolha um nome. O Studio copia o jogo de exemplo (que já passa em todos os testes) para `projects/<SeuJogo>/`. Assim você começa de algo que funciona e vai trocando as partes.
3. Para voltar a um projeto: **Arquivo → 📁 Abrir projeto...**

O que tem dentro de um projeto:

| Pasta | O que guardar ali |
|---|---|
| `src/` e `include/` | Código C do jogo |
| `assets/textures`, `assets/models`, `assets/audio` | Imagens (TIM), modelos 3D (TMD) e sons (VAG) |
| `music/` | Músicas do CD (WAV), uma por faixa |
| `license/` | (opcional) o arquivo de licença da Sony, se você for licenciado |
| `cd/` | Conteúdo final do disco (gerado; não edite à mão) |
| `output/` | A imagem de CD pronta (`game.bin` + `game.cue`) |

## Passo 3 — Preparar imagens, modelos e sons

O PS1 não lê PNG, OBJ nem WAV. Converta pela aba **🎨 Ateliê de Ativos** (botões **Converter Imagem para .TIM**, **📂 Importar Malha 3D**, **📂 Importar Áudio**) ou pela linha de comando:

```bash
tools/bin/ps1cli.exe convert texture parede.bmp projects/MeuJogoPS1/assets/textures/parede.tim --bpp 4
```

```bash
tools/bin/ps1cli.exe convert mesh sala.obj projects/MeuJogoPS1/assets/models/sala.tmd --scale 1024
```

```bash
tools/bin/ps1cli.exe convert audio porta.wav projects/MeuJogoPS1/assets/audio/porta.vag
```

Dicas de quem já apanhou do hardware:
- **Texturas pequenas:** a memória de vídeo inteira tem 1 MB e é dividida com a tela. Prefira 4 bits (16 cores) e tamanhos como 64x64 ou 128x128.
- **Modelos:** `--scale 1024` quer dizer "1 metro = 1024 unidades", a escala do jogo.
- **Sons curtos:** a memória de som tem 512 KB no total. Um som de porta a 22 kHz cabe em poucos KB.

Na hora do build, a engine valida cada arquivo e copia para o CD com nomes de 8 letras (ex.: `room_mansion.tmd` vira `ROOM_MAN.TMD`). Um arquivo quebrado **para** o build com a mensagem do problema, em vez de gerar um disco ruim.

## Passo 4 — Montar as salas

Abra a aba **🗺 Grafo de Salas**:
1. **➕ Nova Sala** cria uma sala; arraste para organizar.
2. Ligue duas salas para criar uma porta (portal) entre elas.
3. Com a sala selecionada, escolha:
   - **Ambiente Reverb SPU** (Off, Room, Studio, Hall, Space): o eco do som naquela sala;
   - **Atmosfera da sala**: *Limpo*, *Silent Hill* (neblina clara e densa, campo de visão fechado), *Res. Evil* (escuridão quase total) ou *MGS* (galpão azulado). A neblina é calculada pelo próprio chip de geometria do PS1, sem custo extra de processamento;
   - a **faixa de música** da sala (número da faixa do CD; ver passo 5).

Ao compilar, o Studio grava tudo em `src/world_rooms_data.c`, que o jogo lê.

## Passo 5 — Música de CD

O PS1 toca música direto do disco, como um CD de áudio (sem gastar a memória de som):
1. Coloque arquivos **WAV PCM 16 bits, 44.100 Hz** (mono ou estéreo) em `projects/<SeuJogo>/music/`.
2. Eles viram faixas na **ordem alfabética**: o primeiro é a **faixa 2** (a faixa 1 é a de dados do jogo). Use nomes como `01_tema.wav`, `02_mansao.wav`.
3. Na sala, ponha o número da faixa no campo de música. Ao entrar na sala, a música começa com *fade* e **repete sozinha** quando acaba.

Cada faixa recebe 2 segundos de silêncio antes (exigência do padrão de CD de áudio) e tem no mínimo 4 segundos. Outra taxa de amostragem dá erro (não há conversão automática).

## Passo 6 — Programar o comportamento (opcional)

A aba **📝 Editor C/C++** abre os arquivos de `src/`. O ponto de partida é `src/main.c` (laço principal: lê o controle, move o jogador, desenha). Regras do hardware que o compilador cobra:
- **Nada de `float` ou `double`:** o PS1 não tem unidade de ponto flutuante. Use números em ponto fixo (ex.: 4096 = 1,0).
- **Sem `malloc` no meio do jogo:** reserve a memória no começo.
- Qualquer aviso do compilador vira erro (`-Werror`): é proposital.

## Passo 7 — Compilar e testar (F5)

Clique **▶ Jogar (F5)** (o botão verde no canto de cima, à direita). O Studio:
1. salva os arquivos abertos;
2. gera os dados das salas;
3. valida os assets e monta a pasta `cd/`;
4. compila o código (o log mostra a saída real do compilador; um erro aponta arquivo e linha);
5. grava a imagem de CD (`output/game.bin` + `game.cue`) com as faixas de música;
6. abre o jogo no DuckStation.

Para ver só a imagem de CD, use **💿 3. Masterizar ISO (2352B)** na aba **📀 Compilar e gravar o disco**.

## Passo 8 — Save no memory card

O jogo de exemplo já grava e lê o progresso pela BIOS do console (dispositivo `bu00:`), com título em japonês do jeito que a Sony exige. Os atalhos de teste estão em `src/main.c` (START + △ grava, START + □ carrega). O nome do arquivo segue a regra da Sony (`BASLUS-00000...`): troque pelo código do seu jogo nos exportadores do **🎬 Game Director**.

## Passo 9 — Ter certeza de que está tudo certo

Rode a esteira completa:

```bash
python tools/verify/verify.py all
```

Ela compila tudo do zero numa cópia limpa, grava o CD, liga o jogo no DuckStation e confere o que o próprio jogo relata. Exemplos do que aparece no fim:

| Linha | O que prova |
|---|---|
| `CDTEST OK` | O jogo lê arquivos do CD |
| `SFXLOAD OK` / `SFXTEST OK` | O som foi para a memória de som e toca na velocidade certa |
| `CDDATEST OK ... repetiu_em=79 quadros` | A música do CD toca e repete no fim da faixa |
| `ATMOTEST OK` | A neblina do chip de geometria está configurada e mistura as cores certo |
| `FOGTEST OK` | As regras de transparência da GPU funcionam como documentado |
| `MCTEST OK` / `MCDIR OK` | O save foi gravado, relido e listado no cartão |
| `RASTERTEST OK` / `PERF cpu=17 linhas` | Quanto do tempo de cada quadro (263 linhas) o jogo usa |

`SKIP` quer dizer "faltou uma ferramenta" e **não conta como aprovado**.

## Passo 10 — Gravar em CD de verdade (avançado)

- **Emulador:** o `game.cue` abre direto no DuckStation.
- **Passo a passo do teste no console** (gravar o CD-R, PS1 com modchip ou o PS2 slim, o que conferir e o que mandar de volta): [TESTE_NO_CONSOLE_PS1.md](TESTE_NO_CONSOLE_PS1.md).
- **Console real com CD-R:** além do disco, o PS1 confere um sinal gravado na fábrica que gravadores comuns não reproduzem; por isso CD-R só dá boot em console **com modchip**.
- **Licença:** se você é desenvolvedor licenciado pela Sony, coloque o seu `LICENSEA.DAT`/`LICENSEE.DAT`/`LICENSEJ.DAT` em `projects/<SeuJogo>/license/`. O `make iso` grava o conteúdo nos 16 primeiros setores do disco (tela preta com o logotipo "PS" no boot). A pasta é ignorada pelo git: o arquivo nunca vai para o repositório. Sem ele, o disco funciona no emulador e em console com modchip, só sem a tela de licença.

---

## Problemas comuns

| Sintoma | Causa provável | O que fazer |
|---|---|---|
| Build para com `error: ... float` | Uso de número com vírgula | Troque por ponto fixo |
| "arquivo ausente ou não é VAG" no log do jogo | Som listado na tabela mas não está em `assets/audio` | Converta o WAV (passo 3) |
| `CDDA faixa N ausente no disco` | A sala pede uma faixa que não existe | Confira `music/` e a ordem alfabética |
| Música não repete na última faixa | Limitação ainda não comprovada no emulador (fim do disco) | Deixe a música de sala que repete fora da última faixa |
| Neblina "estoura" perto da câmera | `near` menor que metade da distância da tela | Use os presets prontos (eles respeitam o limite) |
| `verify.py emulator` dá SKIP | Log do DuckStation desligado | Siga `docs/EMULADOR_AUTOMACAO.md` |
