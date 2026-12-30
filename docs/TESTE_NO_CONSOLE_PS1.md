# Testar o jogo de PS1 num console de verdade (passo a passo)

**Para quem:** o dono do console. O jogo já passa no gate `python tools/verify/verify.py emulator` (DuckStation), mas só
o console prova o hardware real: o tempo do CD, a GPU de verdade, o controle e o memory card. Nada disto foi testado num
console pela engine ainda: é o primeiro teste.

## 1. O disco pronto

A pasta `DISCO_CONSOLE_PS1/` (na raiz do projeto, fora do git) tem um disco por jogo, cada um com o `game.cue` e o
`game.bin`:

| Pasta | O jogo |
|---|---|
| `DISCO_CONSOLE_PS1/MeuJogoPS1/` | O jogo de referência da engine (todas as salas, inimigos, scripts, música de CD) |
| `DISCO_CONSOLE_PS1/CasaFechada/` | O jogo pronto pequeno (início, menu, duas salas, inimigo, final e créditos) |

Para refazer um disco depois de mudar o jogo: `tools/bin/ps1cli.exe build projects/<Jogo>` (ou ⚡ Compilar no Studio) e
copie o `projects/<Jogo>/output/game.cue` e `game.bin`. O build normal não tem os autotestes de jogabilidade nem o robô
(esses só entram no gate); os autotestes rápidos da abertura rodam (são os que o gate confere) e não mudam o jogo.

**Sem a licença da Sony:** os 16 primeiros setores do disco vão zerados (a engine não tem e não grava o arquivo da Sony).
A tela preta com o logotipo "PS" não aparece. Algumas versões da BIOS do console comparam o logotipo: se o disco não der
boot num console com modchip, anote o modelo (SCPH-xxxx) e me conte: é a primeira coisa a investigar.

## 2. Gravar o CD-R

1. Use **CD-R** (não CD-RW: o leitor do PS1 não lê bem os regraváveis). 80 min ou 74 min, de boa marca.
2. Num programa de gravação que aceite `.cue` (o ImgBurn, gratuito, no Windows): **Gravar imagem no disco**, escolha o
   **`game.cue`** (não o `.bin`: o `.cue` diz o modo do setor, Mode 2/2352).
3. **A velocidade mais baixa** que o gravador deixar (4x a 8x). Os leitores do PS1 leem melhor um disco gravado devagar.
4. Ligue **verificar** ao fim da gravação.

## 3. Rodar no console

### 3a. Num PlayStation 1

Um CD-R só dá boot num PS1 **com modchip**: o disco prensado tem um sinal ("SCEx") que gravador comum nenhum grava, e o
console sem modchip recusa o disco. Isso mexe no seu console: é por sua conta, e a engine não faz nada disso.

### 3b. No seu PS2 slim (SCPH-90001)

O PS2 roda jogos de PS1 pelo hardware de PS1 que ele tem dentro, mas a mesma regra vale: **um CD-R de PS1 só dá boot com
modchip**. Sem modchip, o caminho conhecido é o **POPStarter**: ele roda o jogo de PS1 de um pendrive ou HD pelo emulador
de PS1 da própria Sony que vem nos PS2 (o POPS), aberto pelo Open PS2 Loader. É o mesmo caminho do OPL do guia do PS2
([ps2/TESTE_NO_CONSOLE.md](ps2/TESTE_NO_CONSOLE.md)): primeiro o console precisa rodar programas caseiros (OpenTuna/
FunTuna ou FreeDVDBoot, no SCPH-90001). O `game.bin` vira o `.VCD` do POPStarter por um conversor da comunidade
(cue2pops). Siga a página da comunidade, porque os passos mudam com as versões:
- [consolemods.org: POPStarter](https://consolemods.org/wiki/PS2:POPStarter) (o endereço não foi conferido daqui: o site
  recusa leitura automática; se não abrir, procure "POPStarter" no consolemods.org)

**Atenção:** pelo POPS o jogo roda num emulador (o da Sony, dentro do PS2), não no hardware de PS1. Ele já ajuda (o
controle, o memory card virtual, a velocidade), mas só o CD-R com modchip, num PS1 ou no PS2, prova o hardware de PS1.
Anote qual dos dois caminhos você usou.

## 4. O que conferir (e anotar)

Leve um papel ou grave um vídeo com o celular. Para cada item, anote **OK** ou o que aconteceu:

1. **Boot:** o disco dá boot? Quanto tempo até a primeira imagem?
2. **Abertura e menu:** o logotipo, o vídeo de abertura (se o jogo tiver) e o menu aparecem? O som do vídeo sai?
3. **Controle:** o direcional e os botões respondem no menu e no jogo? (Se tiver, teste um controle analógico também.)
4. **Salas:** ande por todas as salas. A imagem treme, some algum pedaço do cenário, aparece lixo na tela?
5. **Carregar sala:** quanto tempo leva a troca de sala (a tela de carregar)? O jogo trava em alguma porta?
6. **Velocidade:** o jogo parece lento em algum lugar? Em qual sala? (O jogo de referência é feito para 30 quadros por
   segundo.)
7. **Música e sons:** a música de CD toca? Os passos, as portas e os inimigos fazem som?
8. **Inimigos e combate:** eles andam, atacam, morrem? O jogador perde vida?
9. **Memory card:** salve o jogo, desligue o console, ligue de novo e carregue. O save aparece no navegador de memory
   card do console com o ícone?
10. **Final:** dá para chegar ao final e aos créditos?

## 5. O que me mandar de volta

- O modelo do console (a etiqueta embaixo: SCPH-xxxx) e o caminho usado (3a, 3b com modchip ou POPStarter).
- A lista da seção 4.
- As fotos ou o vídeo do que deu errado (a tela mostrando o problema).
- O gravador e a velocidade usados.

Com isso eu registro o resultado no `PROGRESS.md` e abro uma dívida (`docs/DIVIDAS_TECNICAS.md`) para cada problema.
