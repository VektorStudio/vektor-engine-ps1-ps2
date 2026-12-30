# A Vektor Engine 1.0 (29/11/2026)

O fechamento da Engine 1.0 (o ENG1 da fila). A versão aparece como `E1.0`:

- no PS1, no texto da versão do jogo (`V<roteiro> E1.0 <data> <commit>`, o `versao.h` e o `output/VERSAO.txt`, no
  boot, no save e na tela de erro);
- no PS2, no `JOGO_VERSAO` do Makefile (`E1.0 <commit> <data>`), que vai para o título, para a tela de erro e para a
  linha `PRDS:VERSAO` da telemetria. O `tools/prds/telemetria.py` põe essa linha no começo do relatório.

O número fica num lugar por console: o `GameFlowCodegen.EngineVersao` (Core) e o `ENGINE_VERSAO` do
`engines/ps2/modelo3d/Makefile`. Uma versão nova muda os dois.

A base é a junção de 29/11 (`82aea67e`): os 9 ramos das sessões no `teste/claire-em-codigo`. O estado item a item está
na seção 4 de [FILA_MEGAPROMPT_2026-11-10.md](FILA_MEGAPROMPT_2026-11-10.md).

## O que a 1.0 faz

Tudo provado no PC (os testes do Core e do Studio, os gates do DuckStation e do PCSX2/Play!). "No console" só vale
depois de rodar no SCPH-90006 (regra 24), e isso fica para a 1.1.

**PS1 (PSn00bSDK):** as salas com câmera fixa e de seguir, as portas sem tela de carga, a neblina, a luz assada e as
luzes pontuais, a lanterna, os personagens com skin e as animações, a IA dos inimigos, o combate, o inventário, os
diálogos, as cenas, a música (sequenciada e CD-DA), os sons com reverb, os vídeos STR, o cartão de memória, o
Multi-CD, o disco final e o de análise, 30 fps fixos (regra 16) e o mapa da RAM pelo `.map` no gate (NC1).

**PS2 (ps2sdk, VU1, Lua):** o mundo 3D pela VU1 com o recorte no EE, o terreno em setores, os modelos e os
RenderWare, a luz pintada (regra 29), o céu de 6 faces e o céu vivo (N3: o degradê, as nuvens com o vento, a chuva, a
lua e as estrelas), o capim e as pedrinhas do terreno (GP3), a névoa que anda (N25), a água e o mar, os personagens
com skin, morph e o piscar sozinho (N22), os atores com os sons nos quadros do clipe (F7), as entidades com IA por
faixas e a multidão, a física, o combate, o diálogo com escolhas (EF59), as cinemáticas, a música e o som 3D, o vídeo
MPEG, o cartão de memória com o save versionado, o pacote do disco por sala (EF6, EF7, HE2), a rede, o reset pelo
controle (EF62), o FPS na tela e o percurso medido (regra 5), a tela de erro e a vigia de trava.

**Studio e ferramentas:** o Studio do PS1 e a janela do PS2 (o Diretor em abas, as peças do tema), o editor de
personagem, a linha do tempo de animação (PA2), a arma na mão (PA3), a voz (VZ), o importador de um passo (MJ7), a
montagem de salas na grade e os moldes (MJ8, MJ8b), as fichas dos inimigos (MJ9), o `ps1cli` (os builds, as ISOs com o
Game ID sorteado fora dos seriais oficiais, GID), os gates (`verify.py`, a auditoria do PS2 com a consistência e o
host com ASan e UBSan: AE1 a AE9), os depuradores MCP do PS1 e do PS2 (DBG1) e a central PRDS no PC (bloco F).

## O que fica para a 1.1

**Esperando o console (SCPH-90006):** o PM5 e a parte 2 do RM6 (a rede no console), o FR6 e o EF8 (o jogo inteiro no
console), o RD4, o AS4, o resto do PRDS e todo item marcado "no console"; o FPS do céu vivo e do capim no console e
pelo `PERCURSO` de um jogo com terreno (N3, GP3).

**Esperando o usuário:**
- a DT-438 (a RAM do build de teste do PS1 no limite: o STACKTEST da rodada do editor de personagem reprovou 3 vezes
  com o F7); o F3 e o F7 (os sons nos clipes) ficaram num stash em 03/12 até a alavanca c5 abrir espaço;
- os emojis do DS4 e o olho no DS3 (I5, I6, I8 a I10: a troca em massa no `MainWindow.axaml`);
- o AG5 (o Claude Code logado fora do app);
- os downloads do valgrind (AE6) e do cppcheck e do clang-tidy (AE3);
- o N27 (a demo com apartamento e rua);
- a decisão de criar o item do mundo grande (o P14).

**Parado ou em parte:**
- as metades do PS1 do EF58 (o autosave), do EF59 (as escolhas) e do EF62 (o autoteste do reset), pelo gate do
  DuckStation;
- o retrato na caixa do diálogo (EF59);
- a vigia de trava em andamento (MJ1) e as caixas de colisão em parte (MJ5);
- os robôs longos e os degraus de carga (HT1, HT3 e HT4);
- a prova do bloco CP (CP9).

A queda do CmpE3 para 33 fps depois do título (DT-496) foi fechada: é a conta do `fps.c` depois de um quadro de 550 ms,
não um defeito.

**Fora da engine:** o conteúdo dos jogos (o bloco G), que anda depois da engine. O porte do HL2 (o bloco H) e os itens
HE ficaram cancelados.
