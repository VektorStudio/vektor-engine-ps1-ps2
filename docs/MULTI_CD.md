# O jogo em mais de um disco (Multi-CD)

**Desde:** 2026-10-17 (DT-119, decisão do usuário: "faça tudo").

Um jogo de PS1 que não cabe num CD (uns 650 MB, ou 74 minutos de faixas) pode ir em 2, 3 ou 4 discos. No Studio, cada
sala diz em que disco fica; o build grava um disco por vez; o jogo, ao precisar de uma sala de outro disco, mostra
**"INSIRA O DISCO N"** e espera o jogador trocar.

## Como usar

1. Aba **🗺 Cenários**, painel da sala: campo **disco (Multi-CD)**, de 1 a 4. O padrão é o disco 1 (o `rooms.json` só
   ganha o campo `"disco"` nas salas dos outros discos). Os discos vão de 1 em diante sem pular (um disco sem sala é erro
   do build).
2. Compile (F5 ou `ps1cli build`). Com salas em mais de um disco, o build grava, além do `output/game.bin` de sempre:
   - `output/game_disco1.bin` + `.cue`, `output/game_disco2.bin` + `.cue`, ...;
   - `output/game.m3u`, a lista dos discos, que o DuckStation abre como um jogo só.
3. O botão **💿 Multi-CD: os discos** (aba ⚡ Build) mostra as salas de cada disco e os discos gravados.
4. Para jogar no DuckStation: abra o `output/game.m3u`; a troca de disco é pelo menu do DuckStation (em inglês:
   *System → Change Disc*), que faz o papel de abrir a tampa, trocar e fechar.

Pela linha de comando, depois de um `make all` (o que o gate faz): `ps1cli discos <projeto>`.

## O que vai em cada disco

- O `MAIN.EXE` e o `SYSTEM.CNF` vão em todos (os dados das salas ficam dentro do EXE; qualquer disco dá o boot).
- Os arquivos de uma sala (o TMD do cenário, as células do carregamento por distância, as entidades e os LODs delas e as
  texturas da sala) vão só nos discos que têm uma sala que os usa. Um arquivo que duas salas de discos diferentes usam vai
  nos dois.
- O resto do `cd/` (personagens, sons, fontes, capas, vídeos) e as faixas de música (CD-DA) vão em todos.
- Na raiz de cada disco, o `DISCO.ID`: `PS1DISCO`, a identidade do jogo (8 letras: FNV-1a do título do `rooms.json`), o
  número do disco e o total, uma coisa por linha (`CdRom.Ps1MultiDisco.ConteudoDoId`).

O `output/game.bin` de sempre (o do `make iso`) continua com **tudo** e sem o `DISCO.ID`: o jogo o trata como disco único
e nunca pede troca. Serve para testar o jogo inteiro sem trocar de disco.

## Como o jogo troca de disco (`projects/MeuJogoPS1/src/discos.c`)

As fontes: o psx-spx, seção "CDROM - Status Commands" (`DocumentaçãoExterna/psx-spx/cdromdrive.md`), e o `psxcd.h` do
PSn00bSDK (`sdk/include/psxcd.h`).

1. No começo, o jogo lê o `DISCO.ID` do disco que está no leitor (`Discos_Init`).
2. Antes de entrar numa sala (porta, jogo novo, continuar do save, sala do final), `GarantirDiscoDaSala` confere o disco
   dela. Se for outro, `TrocarDeDisco`:
   - para o disco (`CdlStop`; o psx-spx: alguns jogos mandam o Stop antes de trocar) e para a música do CD;
   - manda `CdlNop` a cada quadro até o bit 4 do status (**ShellOpen**, `CdlStatShellOpen`) aparecer: a tampa abriu;
   - manda `CdlNop` até o bit sumir: pelo psx-spx, o Nop limpa o bit quando a tampa já está fechada ("the game can then
     send Nop commands, looping until bit 4 is cleared to detect when the new disc has been inserted");
   - lê o `DISCO.ID` do disco novo (o psxcd volta a ler o sistema de arquivos sozinho depois que a tampa abre; o disco pode
     estar girando ainda, então tenta a cada meio segundo, até 20 vezes);
   - só segue com a identidade do jogo **e** o número pedidos. Outro disco deste jogo, um disco de outro jogo ou um disco
     sem o `DISCO.ID` mostra **"DISCO ERRADO: INSIRA O DISCO N"**, para o disco de novo e espera outra troca.
3. Na tela, enquanto espera: "INSIRA O DISCO N", "TROQUE O DISCO E FECHE A TAMPA" e "LENDO O DISCO".

## A prova

- `tests/Ps1Engine.Tests/MultiDiscoTests.cs` (gate `dotnet`): o formato do `DISCO.ID`, o plano (de 1 a 4, sem pular), o
  `rooms.json`, os arquivos de cada sala, o C gerado (`g_WorldRoomDisc`, `g_WorldDiscCount`, `g_WorldDiscGameId`) e a
  gravação de verdade de dois discos pelo `tools/cdrom_master.py` (cada imagem tem o próprio `DISCO.ID` e só o arquivo da
  sala dela).
- Gate `emulator`, rodada **multi-CD**: uma cópia do jogo de exemplo com a última sala no disco 2, os discos gravados pelo
  `ps1cli discos` e um boot por disco no DuckStation. O `DISCTEST` de cada disco: o `DISCO.ID` certo; no disco 1 o arquivo
  da sala do disco 2 não existe e no disco 2 o da sala do disco 1 não existe; ao pedir o outro disco, o motor para (o bit
  do motor some do status), a frase aparece na tela (lida da VRAM) e o jogo **não segue** por 300 quadros sem a tampa
  abrir.
- **O que não foi provado no emulador:** a troca em si (a tampa abrindo e fechando com o outro disco). O DuckStation
  instalado não troca de disco sem alguém usar o menu: a opção dele de trocar sozinho (`[CDROM] AutoDiscChange`) só vale
  para os jogos que estão na base de dados dele, e ele não tem opção de linha de comando para trocar o disco. Ver a
  **DT-150** em [DIVIDAS_TECNICAS.md](DIVIDAS_TECNICAS.md).
