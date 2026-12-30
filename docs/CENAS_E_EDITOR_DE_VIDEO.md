# Cenas (cutscenes) e o editor de vídeo do Studio

> Para montar um **vídeo gravado** (FMV) com arquivos de vídeo, imagem, GIF, som e legendas, veja o [editor de vídeo multitrilha](EDITOR_DE_VIDEO.md). Este documento é o das cenas feitas com o motor.

## O que é

Uma **cena** é um trecho em que o jogo toma o controle: a câmera anda por pontos-chave, o jogador segue uma trilha (posição, giro e animação), aparecem legendas, tocam sons e a tela pode escurecer ou clarear (fade). Tudo é feito com o próprio motor (os polígonos da sala), sem vídeo gravado. Por isso cabe no PS1: a cena custa o mesmo que o jogo normal.

As cenas ficam em `cutscenes.json` no projeto. O build gera `src/cutscene_data.c`, e o jogo toca com `src/cutscene.c`.

## Quando a cena começa

| Gatilho | Quando toca |
|---|---|
| **Jogador entra na área** | O jogador pisa na caixa marcada, na sala da cena |
| **Início do jogo** | Logo depois do "Novo jogo" (precisa ser na 1ª sala) |
| **Antes do final** | O jogador chega à área do final: a cena toca, e só depois vem a tela do final (precisa ser na sala do final) |

As opções da cena:
- **Uma vez só:** a cena não volta; quais já foram vistas fica no save (bits 16 a 31 das flags, junto com os itens nos bits 0 a 15).
- **START pula:** START ou X leva ao fim da cena.
- **Faixas de cinema:** barras pretas em cima e embaixo.

Enquanto a cena toca:
- o controle não mexe no jogador;
- os inimigos esperam;
- a barra de vida some;
- portais e áreas não disparam.

## Limites (pensados para o PS1)

| Item | Limite |
|---|---|
| Cenas por jogo | 16 (cabem nos 16 bits do save) |
| Pontos-chave por trilha | 32 |
| Legendas | 16 (1 ou 2 linhas de até 34 letras; fonte da BIOS, sem acento) |
| Sons | 16 (os espaços da aba Sons) |
| Fades | 8 |
| Tremores | 16 (força de 1 a 100 % do trauma) |
| Duração | 0,5 a 120 s |
| Posições | até 31 m do centro da sala (os vértices da sala são 16 bits) |

## O editor (Viewport 3D → 🎞 Cenas)

O botão **🎞 Cenas (cutscenes)**, na barra de exibição do Viewport, abre o editor embaixo da vista 3D, como num editor de vídeo.

**Cenas:** escolher na lista, **➕ Nova cena** (na sala aberta, com a câmera na vista atual), duplicar e apagar.

**Transporte:**
- ⏮ começo e ⏭ fim (Home / End);
- ◀|  e |▶: ponto-chave anterior / seguinte (Shift+← / Shift+→);
- ◀ e ▶: um quadro de 1/60 s (← / →);
- ▶ Tocar / ⏸ Pausar (Espaço) e ⏹ parar;
- 🔁 Repetir e a velocidade (0,25x a 2x);
- código de tempo e quadro.

**Linha do tempo:** régua, agulha vermelha e 6 trilhas (🎥 Câmera, 🚶 Jogador, 💬 Legendas, 🔊 Sons, 🌓 Fades, 📳 Tremor).
- Clicar ou arrastar na régua move a agulha.
- Clicar num item seleciona; Ctrl/Shift acrescenta.
- Arrastar no vazio seleciona por caixa.
- Arrastar um item o move; arrastar a ponta de uma legenda ou fade apara.
- Esc durante o arrasto desfaz o arrasto.
- **Encaixe** (🧲): gruda na agulha, nas bordas dos outros itens e nos quadros de 1/60 s.
- Rodinha rola; Ctrl+rodinha dá zoom; ↔ mostra a cena inteira.
- Duplo clique num lugar vazio de uma trilha acrescenta um item ali.

**Acrescentar na agulha:**
- **🎥 Câmera = vista atual (K):** ande e gire a vista do Viewport como quiser e aperte; o ponto-chave grava essa vista.
- **🚶 Jogador aqui:** grava os pés do jogador no centro da vista.
- **💬 Legenda**, **🔊 Som**, **📳 Tremor** e **🌓 Fade**.

**Editar:**
- ✂ **cortar na agulha** (S): a legenda vira duas; na trilha de câmera ou jogador, cria um ponto-chave com a pose daquele instante;
- duplicar (Ctrl+D), copiar (Ctrl+C), recortar (Ctrl+X), colar na agulha (Ctrl+V);
- apagar (Del), selecionar tudo (Ctrl+A);
- desfazer / refazer (Ctrl+Z / Ctrl+Y, até 200 passos).

**Inspetor** (à direita), com o que estiver selecionado:
- **a cena** (nada selecionado): nome curto, nome, sala, gatilho, área (ou **📦 Área = objeto ativo**), uma vez, START pula, faixas e duração;
- **ponto-chave da câmera:** tempo, posição, giro, inclinação, suave, e **Usar a vista atual**;
- **ponto-chave do jogador:** tempo, posição dos pés, giro, animação até o próximo (parado, andar, correr, mirar, atirar) e suave;
- **legenda:** começo, fim, quem fala e as 2 linhas;
- **som:** tempo, qual som e **▶ Ouvir** (o VAG do projeto, como no PS1);
- **fade:** começo, fim e tipo (do preto, para o preto, do branco, para o branco);
- **tremor:** tempo e força (1 a 100 % do trauma; 100 = o golpe que mata).

**✔ Aplicar** (ou Enter) grava os campos. Se algo estiver fora das regras, o editor recusa e diz o motivo.

**🎬 Prévia no Viewport:** o Viewport abre a sala da cena e olha pela câmera dela no instante da agulha, com o campo de visão do jogo. Mostra a tela do PS1 (4:3) com as faixas, a legenda, o fade e o jogador (caixa verde com a animação). Tocando, os sons tocam ao passar.

**💾 Salvar cenas** grava o `cutscenes.json`. O build (F5) também grava antes, se as cenas estiverem certas.

## Como o PS1 faz as contas

O jogo usa só inteiros:
- **tempo:** em milissegundos, contado pelos vblanks, com o resto guardado para não atrasar em PAL;
- **fração do trecho:** em Q12; "suave" é o smoothstep (3f² − 2f³);
- **giro:** pelo caminho mais curto, com a fração já em 131072 = 360 graus.

A vista da câmera é a mesma conta da câmera da sala no Studio (`M = RotX(inclinação) · RotY(giro)`, `T = −M · posição`) e vai para o desenho pela `RoomRender_SetViewOverride`.

**Seno:** o `hisin` do PSn00bSDK é um polinômio que erra até 13/4096 (cerca de 0,2 grau). Com a câmera a 20 m, isso daria ~6 cm de diferença. O `cutscene.c` usa uma tabela de um quarto de volta (257 valores, 514 bytes) com interpolação, que erra menos de 1/4096.

**Fade:** um retângulo semitransparente na tela toda. Subtrair (modo 2 da GPU) escurece e somar (modo 1) clareia, com o modo vindo de um `DR_TPAGE`.

**Legenda:** a fonte da BIOS, na linha 20 do texto.

**Tremor (DT-192):** cada chave da trilha 📳 Tremor vira `{ ms, q12 }` (a força em trauma Q12, 4096 = 1,0) no
`cutscene_data.c`. Quando o tempo da cena passa do instante dela, o `cutscene.c` soma o trauma e o jogo põe no mesmo
tremor dos golpes (`Shake_Add`): a vista treme por cima da câmera da cena e o tremor some em 1 s. A força do roteiro
("📳 Tremor da câmera": desligado, fraco, normal, forte) vale também aqui. Pular a cena não treme. O `cutscenes.json`
antigo, sem a trilha, abre com ela vazia. Os scripts fazem o mesmo com `tremer N` ([SCRIPTS.md](SCRIPTS.md)).

## Provas

- **`CutscenesTests`** (8 testes):
  - regras;
  - contas (interpolação, giro pelo caminho curto, fades);
  - C gerado (unidades e ângulos);
  - editor: mover com encaixe, aparar, cortar, duplicar, copiar e colar, apagar, limites do PS1, duração, desfazer e refazer;
  - build com o mundo (recusa "antes do final" fora da sala do final);
  - pela interface: a linha do tempo acha o item e a ponta, a prévia olha pela câmera da cena e mostra legenda e jogador, a câmera pela vista volta igual, o inspetor aplica e recusa, tocar anda pelo relógio e toca os sons, salvar grava.
- **Emulador:**
  - `CUTSCENETEST OK`: a vista no PS1 bate com a do Studio em 3 instantes (diferença de 1 a 5/4096 na rotação; até 5 unidades na posição). Tocada quadro a quadro, a cena dura o tempo exato (4500 ms = 270 quadros), toca todos os sons, mostra a legenda e o fade chega ao fim. START pula, "uma vez só" não volta, e as cenas vistas vão e voltam no save.
  - `FLOWTEST`: a cena "antes do final" toca inteira antes da tela do final, com foto no meio em `tools/verify/saida/jogo_tela_cena.png`.

## Exemplos

- **Mansão (jogo de referência), sala 4:** "SAIDA". A câmera acompanha o jogador andando pela avenida, legenda, som de porta e fade para o preto; depois vem o final.
- **Casa Fechada:**
  - "DICA": na porta trancada, a câmera vira para a chave em cima da mesa ("AQUELA CHAVE EM CIMA DA MESA...");
  - "SAIDA": o jogador anda até a porta da rua e a tela escurece.

## O que não é

**Vídeo gravado (FMV/STR, decodificado pelo MDEC)** é outra coisa. Precisa de um codificador externo (ex.: `psxavenc`), que teria de ser baixado, e da leitura em fluxo do CD com o MDEC no jogo. Está pendente (DT-79), aguardando autorização para baixar a ferramenta.
