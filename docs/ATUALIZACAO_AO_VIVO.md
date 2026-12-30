# Atualização ao vivo (hot reload)

Mexa na sala no Studio e veja no emulador **sem reiniciar o jogo**: geometria, texturas e scripts de eventos.

## Como usar

1. Na barra do build, clique em **🔴 Ao vivo**. O Studio:
   - salva tudo e compila o jogo no **modo ao vivo** (a primeira vez limpa os objetos);
   - prepara a pasta do PC `projects/<jogo>/build/vivo`;
   - abre o DuckStation com o jogo.
2. Jogue até a sala que quer ajustar.
3. Mude o que quiser no Viewport (paredes, objetos, texturas) ou no `eventos.ps1s`.
4. Aperte **F6** (**↻ Atualizar**). Em ~0,5 s o jogo recarrega a sala atual e os scripts, sem voltar para a tela de início.
5. **⏹ Parar ao vivo** (ou fechar o Studio): a configuração do DuckStation volta como estava, e o próximo F5 compila no modo normal sozinho.

Pela linha de comando, com o mesmo efeito:

```
ps1cli vivo iniciar projects/MeuJogo
ps1cli vivo atualizar projects/MeuJogo --json
ps1cli vivo parar
```

## O que atualiza e o que não

| Atualiza ao vivo | Precisa do F5 (fica no executável) |
|---|---|
| Geometria das salas (TMD), texturas (TIM), qualquer arquivo do CD | Posição das entidades, colisão, portais, luz, câmera, neblina da sala |
| Scripts de eventos (`eventos.ps1s`) | IA dos personagens, controles, roteiro, código C |

Ao recarregar, o jogo continua de onde estava: a posição do jogador, a vida e as flags ficam. Os "quando" que estavam rodando param, porque apontavam para o código antigo.

## Como funciona

**PCDrv:** um recurso do emulador que deixa o jogo ler arquivos de uma pasta do PC.
- Ele só existe no build ao vivo (`PS1_HOTRELOAD`).
- Usa instruções `break`, que o emulador intercepta. Num console de verdade elas travariam, por isso o disco normal não leva nada disso.

**Leitura dos arquivos:** no modo ao vivo, toda leitura de arquivo do CD (`Assets_ReadCdFile`, `Assets_LoadTimToVram`) primeiro procura a mesma pasta na pasta do PC (`ASSETS\MODELS\SALA001.TMD`). Se não está lá, lê do CD.

**O "↻ Atualizar"** (`LiveSession.Update`):
- refaz o mundo e o estágio do CD;
- copia para a pasta do PC **só os arquivos que mudaram**;
- grava o `EVENTOS.BIN` (os scripts compilados);
- aumenta o número de `VIVO.TXT`.

**O jogo** lê o `VIVO.TXT` a cada ~0,5 s. Quando o número muda:
- troca o bytecode dos scripts (`Script_LoadBlob`);
- recarrega a sala atual (`RoomRender_Activate`), que agora pega o TMD e as texturas da pasta do PC.

**Liga o PCDrv só para os jogos desta engine:**
- o Studio escreve a configuração por jogo do DuckStation, `gamesettings/MAINEXE.ini`, que é o nome que o emulador dá aos discos com `MAIN.EXE`;
- as configurações gerais do emulador não são tocadas;
- se você já tinha esse arquivo, ele é guardado e devolvido ao parar.

## Prova

- **Gate `hotreload`** (`python tools/verify/verify.py hotreload`):
  - compila uma cópia limpa do MeuJogoPS1 no modo ao vivo;
  - prepara a pasta do PC com o `ps1cli vivo atualizar` (com um script de teste) e troca a cor 1 da primeira textura da sala, só na pasta do PC;
  - liga o PCDrv só durante o teste.
- **HOTRELOADTEST**, o autoteste do jogo nesse gate, confere:
  - o PCDrv ligado;
  - a textura vinda da pasta do PC (a cor trocada aparece na VRAM);
  - a versão nova percebida (1 → 41);
  - a sala recarregada (656 triângulos);
  - os scripts novos rodando: o sinal 77 liga a flag 27, o que só existe no script de teste.
  - Depois do teste, a pasta `gamesettings` do DuckStation fica como estava.
- **`LiveSessionTests`:**
  - só os arquivos que mudaram vão para a pasta, e a versão sobe;
  - o formato do `EVENTOS.BIN` igual ao que o `script_vm.c` lê;
  - a configuração do emulador guardada e devolvida;
  - os botões do Studio.
