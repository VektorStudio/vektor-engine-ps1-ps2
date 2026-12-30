# Abertura do estúdio (Game Director, submódulo 1)

## O que é

A tela que aparece **depois do logo da BIOS** e antes de tudo: o logo de quem fez o jogo e um texto (aviso legal, "apresenta"). Ela aparece, fica e some, com um som ou uma música do CD. Depois vem o **vídeo de abertura**, se houver (ver [VIDEO_FMV.md](VIDEO_FMV.md)), e então a tela de início.

Antes, o submódulo 1 do Game Director gerava um `intro_sequence_data.c` que o jogo não usava. Agora ele grava no **roteiro do jogo** (`game_flow.json`), que o jogo toca.

## A ordem da abertura (07/11/2026)

1. O logo de quem fez o jogo (a imagem e o texto abaixo).
2. As fases da abertura, com os outros patrocinadores.
3. O vídeo de abertura do jogo.
4. **O vídeo da Vektor Engine, sempre por último** (`engines/marca/LEIAME.md`). Ele não precisa de nada no projeto:
   o build converte e põe no disco, em todo jogo dentro do repositório.

**Start ou X em qualquer uma delas pula todas** e vai à tela de "aperte Start" (se o jogo deixa pular a abertura).

O logo (`gerado:logo`) e a cartela (`gerado:cartela`) gerados pelo Studio só tocam nos autotestes, que conferem as cores
deles; no jogo eles não aparecem mais.

**O fundo da tela de título:** `titleImage` no `game_flow.json` (TIM de 16 bits em `assets/splash/`; no Studio, aba de
Fontes e textos, "Imagem da tela de título"). Vazio, o fundo é a imagem da abertura, se for do jogo.

## No Studio (Diretor › Game Director › 🎬 Abertura)

| Campo | O que faz |
|---|---|
| Tipo: **Imagem** | PNG, BMP ou JPG. O Studio reduz para caber em 320x240 e converte numa **TIM de 16 bits** em `assets/splash/`. `gerado:logo` usa o logo da Vektor Engine, feito pelo próprio Studio |
| Tipo: **Vídeo** | O nome de um vídeo da aba Vídeos: vira o vídeo de abertura |
| Áudio | Nenhum, **um som do jogo** (o nome de um espaço da aba Sons, ex.: `MENUOK`) ou **uma faixa de música do CD** (número, de 2 em diante) |
| Quadros | Aparecer, ficar e sumir, em quadros de 1/60 s |
| Texto legal | Até 4 linhas, separadas por `\|`, na fonte da BIOS (sem acento) |
| START pula | START ou X pula a abertura |

**💾 Salvar no roteiro do jogo** confere tudo e recusa o que o jogo não sabe tocar, dizendo o motivo:
- vídeo que não existe;
- faixa que não é um número;
- imagem que não dá para ler.

A opção antiga "Logo 3D (TMD)" saiu, porque o jogo não tem como mostrá-la.

## Como o PS1 mostra

- A imagem é lida do CD (`\ASSETS\SPLASH\NOME.TIM`) para a memória das salas, já que a primeira sala ainda não foi carregada.
- Ela vai **direto para a tela** (`LoadImage`, no meio), sem usar a VRAM das texturas.
- O aparecer e o sumir são um retângulo preto que **subtrai** da tela (modo 2 da GPU), como o fade das cenas.
- O texto vai embaixo, centrado.
- Na TIM, o preto puro leva o bit STP, para não virar transparente.

## Provas

- **`SPLASHTEST OK`** no emulador: no meio do tempo parado, a cor do centro da tela lida da VRAM é igual à do centro da imagem, que o Studio calcula da TIM. Foto em `tools/verify/saida/jogo_tela_estudio.png`.
- **`SplashTests`:**
  - formato da TIM (cabeçalho, 16 bits, preto com STP, limite de 320x240);
  - regras do roteiro;
  - C gerado;
  - `gerado:logo` escrito pelo build;
  - imagem errada recusada;
  - pelo painel: um PNG de 640x480 vira TIM de 320x240 com a cor certa, e texto, faixa e vídeo de abertura vão para o roteiro, com recusas certas.

## Abertura em fases

Depois da abertura do estúdio (e antes do vídeo de abertura), o jogo toca as **fases** do roteiro (`game_flow.json` → `splashPhases`, até 6). Cada fase é uma tela com:
- **cor de fundo** (R G B, 0–255);
- **imagem** opcional (PNG/BMP/JPG convertida para TIM de 16 bits em `assets/splash`, no meio da tela);
- **som** (espaço da aba Sons) e/ou **faixa** de música do CD;
- **aparecer / ficar / sumir** em quadros (60 = 1 s);
- **curva:** linear, ou **suave**, que começa e termina devagar: (1 − cos πt) / 2, pela tabela de cossenos do SDK, em ponto fixo.

START/X pula, como na abertura do estúdio.

**No Studio:** Diretor › Game Director › 🎬 Abertura → **Abertura em fases** (＋ Fase, apagar, ▲▼, e os campos da fase escolhida). Cada mudança válida é gravada na hora.

A abertura é genérica: a arte e o som são do seu projeto. A engine não reproduz a abertura da Sony (diamante e som do boot), que é da BIOS da Sony e aparece sozinha antes, quando o disco tem a licença.

O MeuJogoPS1 tem duas fases: vermelho escuro (suave) e azul escuro (linear).

**Prova: PHASETEST (emulador).**
- No meio de cada fase, a cor média do centro da tela é a esperada.
- A curva suave sai do preto mais devagar que a linear.

## Tela de carregamento

Na troca de sala, a tela escurece e o CD lê a sala nova sem travar o jogo (estado STREAMING do `scene_manager`). Nesse tempo o jogo mostra o **texto de carregamento** com os pontos animados (`CARREGANDO...`) e quantos KB já vieram do CD.

**Como a troca anda (22/10):**
- **O tempo é do relógio do console** (vblanks, 60 por segundo), não de quadros de jogo: a porta abre em ~0,53 s, o escurecer e o clarear levam ~0,27 s cada, num jogo de 60 ou de 30 quadros.
- **O escurecer é de verdade:** um cinza subtraído da tela (o modo 2 do PS1, como o fade das cenas), de nada até o preto.
- **A sala nova é preparada ainda na tela de carregamento** (as texturas, os modelos, a luz pronta, os inimigos e os sprites), aproveitando o modelo que o CD acabou de ler, sem ler de novo; antes isso acontecia no começo do clarear, com a imagem voltando. A leitura começa com a tela já escura (depois que a música do CD sumiu) e, se der erro, é feita de novo (até 3 vezes).
- **O "Novo jogo" e o "Continuar"** do menu passam pela mesma tela de carregamento; a cena de abertura começa quando a sala está pronta. Se a sala já é a que está pronta (a sala inicial depois da abertura, ou a da volta ao menu), nada é lido do CD: só os inimigos e o clarear a partir do preto.
- **A medida:** cada troca escreve no TTY `PS1ENGINE:TRANS de=... para=... porta=.. escurecer=.. carregar=.. clarear=.. total=.. pior_quadro=..` (em vblanks); o gate do emulador mostra as linhas (`TROCA:`) e o `TRANSTEST` passa por uma porta de verdade no laço do jogo.

| Campo do `game_flow.json` | O que faz | Padrão |
|---|---|---|
| `loadingText` | o texto da tela | `CARREGANDO` |
| `loadingMinFrames` | o mínimo na tela, em vblanks (60 por segundo), para não piscar quando a leitura é rápida (0–300); conta junto com a leitura e o preparo da sala | 20 |

**Prova: LOADTEST (emulador).** Lê a sala do CD pelo `cd_stream` desenhando a tela a cada quadro:
- a leitura terminou;
- vieram bytes;
- a tela ficou pelo menos o mínimo de quadros;
- o texto acendeu pixels no meio da tela (lido da VRAM).
