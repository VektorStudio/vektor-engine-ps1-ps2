# Item 55 — O que o Mesh Depth - PvP pede à engine de PS2 (E1 a E9), 2026-10-18

Pedido da sessão do Mesh Depth (container gc-dev no servidor Linux), com a decisão do usuário de 18/10: o jogo é um projeto da
engine, em `projects_ps2/MeshDepth`. O texto completo está no compartilhamento do servidor Linux
(`GRANDCHASE/mesh-depth/docs/PEDIDO_ENGINE.md`). Pela regra 1 do `CLAUDE.md`, isto é a análise; nada começa sem o aval do
usuário aqui. O jogo: PvP 2.5D de 2 a 4 lutadores 3D, 60 fps fixos, visual de anime, local (multitap) e online.

## Resumo

| # | Pedido | Já existe? | Vale a pena? | Quebra algo? | Tamanho e risco |
|---|---|---|---|---|---|
| E1 | Cel-shading (luz em faixas) e contorno por casco invertido | **Não.** A luz é a de 3 direcionais + ambiente na VU1 (`luz.c`, `vu1.vsm`) e a luz assada | Sim: é o visual do jogo, e serve a qualquer jogo de anime | Não, se for opção por objeto e por ator (desligada, a tela fica igual: o gate compara) | **M.** Faixas: quantizar a intensidade na VU1 (entrada nova no microprograma) ou rampa 1D por textura. Contorno: a malha de novo, inflada pela normal, só as faces de trás, cor sólida: **dobra os triângulos** do lutador. Risco: o orçamento (ver a pergunta 1) |
| E2 | Modo 2.5D: o lutador preso a um plano, plataformas atravessáveis, câmera lateral que enquadra todos | **Em parte:** as câmeras por zona e em trilho (`camera.c`), a colisão por caixas e octree | Sim | Não, se for um modo do projeto | **M.** O plano (z fixo ou trilho), a plataforma de mão única (passa por baixo, desce com baixo + X) e a câmera que enquadra (zoom pela distância, com limites) |
| E3 | 2 a 4 lutadores com o mesmo corpo, locais (multitap) ou remotos, todos pelos "botões do lutador N neste quadro" | **Não.** A engine tem um `jogador` (`jogador.c`) e o resto são entidades; o remoto do online (`ENT_REMOTO`) anda pela posição interpolada. **Não há suporte a multitap** no `controle.c` | Sim, é a base do jogo | **Sim, mexe no coração:** o jogador vira um vetor de lutadores (o `mundo.c` usa o jogador em vários lugares, a câmera, a sombra, o IK, a pose ao vivo). Feito com o 1º lutador igual ao jogador de hoje, o resto da engine segue igual | **G.** O multitap pelo `libmtap` do ps2sdk (o PCSX2 emula; o Play! precisa conferir); a prova com 4 controles depende do emulador ou do console |
| E4 | API de combate no Lua: clipe num quadro exato, hitbox/hurtbox por osso por lutador, empurrão e velocidade pelo Lua, hitstop, virar sem misturar o clipe | **Em parte:** `ps2.hitbox_osso` já existe para os atores; a mistura de clipes (52d) e a troca suave existem | Sim | Não (funções novas) | **M.** Depende do E3 |
| E5 | Queda segura para 30 fps fixos (8 de 60 quadros acima de 13 ms; volta depois de 3 janelas limpas), a lógica a 60 Hz | **Não.** Há o FPS na tela (`fps.c`) e o percurso que reprova abaixo de 58 | Sim (e serve a todo jogo da engine) | Não, se for opção | **P.** A referência do usuário (`mesh-depth/prototipos/base_60fps/src/frame.h`) pode ser trazida, porque é do mesmo dono |
| E6 | O ELF pela aba Apps do OPL, os dados no `mass:` (USB) ou `hdd:` | **Em parte:** o boot pelo disco (`cdrom0:`), o `host:` e o caso do `usbd.irx` com id 29. **A engine não lê do `mass:`** hoje | Sim | Não | **P/M.** Achar a pasta do ELF pelo `argv[0]`, ler o `PACOTE.BIN` de lá, o `title.cfg`. Prova final só no console |
| E7 | Determinismo: os mesmos botões dão o mesmo estado | **Em parte:** a fita grava os botões e o `REPLAYTEST` repete e confere o estado no fim | Sim (a base do E8) | Não | **M.** O movimento do jogador é em `float`: num mesmo modelo de PS2 o resultado é igual, mas o PCSX2 e o console podem arredondar diferente (a FPU do EE não é IEEE completa). Para a luta online entre PCSX2 e console, o movimento e o combate devem ir em ponto fixo (o plano da sessão do Mesh Depth já põe o combate em inteiros no Lua) |
| E8 | Rede de luta por botões a 60 Hz, 2 quadros de atraso e rollback de até 8 quadros | **Não.** O online (item 50) manda a posição a 20/15 Hz com interpolação: serve para o cooperativo, **não** para luta | Sim, para o modo online | Não (um modo novo do `rede.c`) | **G, o mais arriscado.** O rollback refaz até 8 quadros da lógica num quadro só. Ver a pergunta 2 |
| E9 | O servidor C# da engine num container Linux do servidor Linux, como servidor fixo | **Em parte:** o servidor existe (`ps1cli ps2 servidor`), mas dentro do `ps1cli`, que carrega o Core inteiro (o SkiaSharp e outras partes pensadas para o Windows) | Sim | Não | **M.** Separar o servidor num projeto .NET pequeno, sem as dependências do Studio, que rode no Linux; a retransmissão dos botões (relay) do E8. O usuário decidiu em 17/10 "servidor só no PC e na rede local"; o servidor Linux é a rede local dele, então não conflita |

## As perguntas da sessão do Mesh Depth

1. **4 lutadores de ~2.000 triângulos (4.000 com o contorno) a 58 fps pela VU1?** Não dá para prometer sem medir. O que se
   sabe: o personagem de 4.500 triângulos com o skin pela VU1 roda no Farol a 60 fps, mas o Farol com 3 atores de 2.000 já
   apertou a RAM e o FPS (DT-130, DT-202). 16.000 triângulos com skin por quadro é bem mais do que o Farol desenha. Proposta:
   medir no começo do E1/E3 (o percurso com 4 lutadores) e, se não couber, o contorno só nos lutadores (não no cenário), o
   casco reduzido (o LOD do contorno com metade dos triângulos) ou o contorno desligado com 4 lutadores.
2. **O rollback de 8 quadros cabe no EE? O Lua pode ser copiado rápido?** Copiar a arena inteira do Lua (1 MB) a cada quadro
   para 8 retratos são 8 MB de RAM e ~1 MB copiado por quadro: caro. Refazer 8 quadros de lógica com o Lua num quadro só
   também é caro. Proposta: o estado da luta numa estrutura compacta em C (as posições em ponto fixo, os estados, os quadros
   de cada clipe, a vida e as barras: poucos KB por lutador), com o Lua só lendo os dados de quadro e decidindo; o retrato
   do rollback copia só essa estrutura. Medir o custo de refazer 8 quadros antes de fixar o limite (talvez 6).
3. **64 KB de script e 1 MB de memória para 16 classes?** Os dados de quadro (golpes, hitboxes por quadro) devem ir num
   arquivo do pacote (binário, lido pelo Lua ou pela parte em C), não como tabelas Lua: assim não ocupam a memória do Lua nem
   o tamanho do script.
4. **Onde está a "passagem de contexto"?** Em `docs/PASSAGEM_DE_CONTEXTO.md` do repositório da engine, nesta máquina. Só a
   pasta `docs/ps2` foi copiada para o servidor Linux (com a autorização do usuário).

## A ordem proposta (se houver o aval)

E5 (pequeno, útil a todos) → E6 (rodar pelo OPL) → E3 + E7 (os lutadores pelos botões, em ponto fixo, com a fita) → E4
(a API de combate) → E2 (o 2.5D) → E1 (o visual, com a medição do orçamento) → E9 (o servidor no Linux) → E8 (a rede de
luta com rollback, por último, porque depende de tudo). Cada item com o autoteste no gate `ps2` e a regra do FPS.
