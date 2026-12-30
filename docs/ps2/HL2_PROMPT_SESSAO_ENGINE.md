# O prompt da sessão da engine do PS2 para o porte do HL2 (21/11/2026)

O usuário pediu, em 21/11, um prompt para mandar a outra sessão. Ela implementa na engine do PS2 o que o porte do HL2
precisa e ainda não existe; cada item serve também para os outros jogos da engine. O prompt vai abaixo, inteiro, para
copiar e colar.

Revisão de 21/11, pela outra sessão. Ela conferiu as afirmações no código e pediu seis ajustes, todos feitos:
- a primeira ISO com o HE3 (ou o pátio menor) e o HL11;
- os passos numerados como P0 a P12;
- o analógico (EF47);
- o `git status` das demos antes de copiar;
- a regra 17 e o gate `auditoria`;
- a regra 26;
- a proibição de distribuir.

Com os ajustes, a revisão aprovou o prompt. O porte não conflita com a fila EF e fecha seis itens dela.

---

Você vai implementar na engine do PS2 (`engines/ps2/modelo3d`) o bloco HE da fila (`docs/FILA_MEGAPROMPT_2026-11-10.md`,
seção 3: HE1 a HE9, mais o HL0, o HL6, o HL7 e o HL11 na parte da engine). Esses itens servem para o porte de teste do
Half-Life 2 do Xbox e, ao mesmo tempo, aperfeiçoam a engine para todos os jogos. O lado do PC já está pronto: os
conversores em `tools/hl2` e os arquivos convertidos em `<LOCAL_PORT_DIR>`.

## Antes de começar (obrigatório)

1. Leia o `CLAUDE.md` da raiz inteiro (as regras 1 a 27; em especial a 12, pt-BR; a 17, `docs/ps2/REGRAS_DO_PS2.md`; a
   18, código só pelo Claude Code; a 21, a fila; a 22, código C só por Edit/Write; a 26, os executáveis; e a 27, a ISO).
   Depois leia o `docs/ps2/HL2_PROMPT_MESTRE.md` (as regras do porte, em especial a 11, "o porte melhora a engine", e a
   12, a qualidade sai do que é secundário e a física fica inteira), o `docs/ps2/HL2_RELATORIO_NOITE_2026-11-21.md` (o
   estado e as suspeitas) e as linhas HL e HE da fila (seção 3 e o estado na seção 4).
2. **Uso pessoal, sem distribuir:** nada da Valve entra no git (texturas, sons, modelos, mapas, legendas, vídeos). O
   projeto de teste, os `.elf` e as ISOs ficam em `<LOCAL_PORT_DIR>\2_JOGOS_TESTE` e **não saem da máquina do usuário**:
   nada de publicar, mandar, enviar a serviço externo nem montar vídeo vitrine com eles. No git entram só o código da
   engine, as ferramentas e os testes com dados sintéticos.
3. **Não use os agentes agy do Docker** para nada deste trabalho (pedido do usuário).
4. **Outra sessão trabalha nos conversores do PC** (`tools/hl2`). Não mexa neles sem combinar; se precisar de um
   formato novo, anote o pedido na fila. O índice do git é compartilhado: faça o commit sempre pelos caminhos
   (`git commit -- caminhos`).
5. **Comece só com a engine sem mudanças pendentes:** rode `git status --short engines/ps2 projects_ps2`. Se o
   `main.c`, o `mundo.c` ou o `controle.c` da engine ainda aparecerem modificados, eles são da sessão do porte (o
   filtro do jogador, a vibração e o vídeo 480i/480p, esperando o gate `ps2` de 21/11). Espere o commit deles; não os
   misture com os seus.
6. **Toda mudança em `engines/ps2/modelo3d/src`** é copiada para `projects_ps2/MeuJogoPS2/src` e
   `projects_ps2/OFarolDaIlhaCinza/src`, e passa no gate `python tools/verify/verify.py ps2` antes do commit. `SKIP` não
   é aprovação. Mostre a saída real.
   - **Antes de copiar,** confira o `git status` das demos. Em 21/11 o `camera.c`, o `camera.h` e o `controle.c` do
     MeuJogoPS2 e vários arquivos do MeshDepth estavam modificados por outra sessão. Copiar por cima apaga esse
     trabalho.
   - **Num arquivo com trabalho de outro:** passe só a sua mudança com o Edit, no lugar de copiar o arquivo inteiro.
     Lembre que o `git commit -- caminhos` leva o arquivo inteiro, com a mudança do outro junto. Se não der para
     separar, pare e pergunte ao usuário.
7. **A regra 17 por escrito:** cada função ou módulo novo sai completo, com o autoteste, a linha no mapa
   (`docs/ps2/MAPA_DA_ENGINE_PS2.md`), a função `ps2.*` do Lua no guia (`docs/ps2/COMO_CRIAR_JOGOS_PS2.md`) e o
   Makefile das demos. O gate `python tools/verify/verify.py auditoria` reprova o que faltar (a situação da DT-493, que já
   reprova por diferenças de outras sessões: não piore, e anote as suas). Rode a auditoria a cada item.
8. **A regra 26:** o HE1 e o HE2 mudam o Core (`src/`). Toda mudança em `src/` termina com
   `python tools/atualizar_executaveis.py` (ou o `--conferir`), e o relatório diz a data dos executáveis.

## O alvo de quadros do porte

30 fps fixos (exceção dada pelo usuário em 20/11). O gate já lê do `ps2projeto.json` o
`"fps_alvo": {"media": 28, "quadro_maximo_ms": 50, "motivo": "..."}` (`tools/verify/ps2.py`, `alvo_de_fps`; feito no
HL0). Os outros jogos seguem nos 58 fps da regra 5.

## O que já existe do lado do PC (os formatos de entrada)

Pasta-base: `<LOCAL_PORT_DIR>\1_EXTRACAO\03_CONVERTIDO`.

- **O mapa:** `mapas/<mapa>/area_<áreas>[_<cena>]/mapa.obj` e `mapa.mtl`. Usa Y para cima e metros, com a cor por vértice
  (`v x y z r g b`, em que r g b é o byte do GS / 255: 0,5 é a luz neutra e 1,0 é o dobro). Os grupos `g`/`usemtl` vão
  por material, e o `map_d` marca o material transparente (vidro, grade, cartaz). Para o primeiro teste, use a cena do
  vagão: `mapas/d1_trainstation_01/area_10_trem_2_na_estacao/` (12.276 triângulos de mapa).
- **Os props:** `props.obj`/`props.mtl` na mesma pasta, com a cor por vértice já acesa pelo cubo de luz da folha.
- **As texturas:** `texturas/<nome>.png`, a reduzir na conversão para 128 px e 4 bits (16 cores). Exceções em 8 bits estão no
  `tools/hl2/hl2_parametros.json` (`texturas.excecoes_8_bits`). A tela é de 32 bits (escolha do usuário), e isso deixa
  ~753 KB de VRAM livres.
- **A colisão:** `mapas/<mapa>/colisao_<áreas>.json`, com os sólidos do BSP em caixas e convexos com planos, cada um com o
  dono (o mundo ou a entidade, como as portas e o trem). Leia o `tools/hl2/colisao.py` para o formato.
- **O céu:** `mapas/<mapa>/ceu/` tem as 6 faces em 64 px e 256 cores e o `ceu.obj` com 12 triângulos.
- **O trem do começo:** `mapas/d1_trainstation_01/trajeto_intro_train_2.json` traz os 15 `path_track`, o yaw, os
  OnPass e os filhos presos com o deslocamento.
- **As falas e os sons:** `sons/<mapa>/falas_<mapa>.json` (o `.wav` 22.050 Hz mono, a música 44,1 kHz estéreo, a
  legenda em inglês e a `pt`) e `legendas_ptbr.json`.
- **Os vídeos:** `video/gman_abertura_q2.m2v` (MPEG-2 640x448, 60 s, 18,6 MB) e o som `.ogg`. A abertura da Valve (o
  `valve_leader.xmv` do `LoaderMedia` do disco do Xbox, 17,6 s) ainda precisa ser convertida para MPEG-2 da mesma forma.
- **Os NPCs:** o esqueleto e os clipes por `tools/hl2/mdl.py`, `animacao.py` e `skin.py` (no máximo 32 ossos e 2 ossos
  por vértice, e os dedos juntos na mão).

## Os itens, na ordem (cada um com o gate e o commit; a prova de cada um está na tabela da fila)

Os números da lista abaixo são os passos desta sessão (P00 e P0 a P12), não os números dos itens HE ou HL da fila. Cada passo
diz qual item da fila ele fecha.

00. **P00, as 4 correções da engine (o HE10 da fila).** Achadas num teste do Antigravity (19 e 20/11). O código de lá
   foi descartado em 21/11 (regra 18); escreva do zero, sem abrir a cópia guardada fora do git:
   1. **A vibração do controle (`controle.c`):** o pedido de parar zera toda a vibração, e cada disparo dura no máximo
      2 s (120 quadros). O controle nunca fica vibrando sem parar, como aconteceu ao levar dano.
   2. **A troca de modo de vídeo (`main.c`):** a posição da imagem na TV é ajustada depois da troca entre 480i e 480p
      no menu, não antes. Confira também a abertura e o fechamento dos blocos `#ifdef` em volta das funções de vídeo.
   3. **O texto da engine (`main.c`):** o letreiro "VEKTOR ENGINE - modelo 3D" e a dica dos botões só nos builds de
      teste; no jogo entregue, só os textos do jogo.
   4. **O filtro do jogador (`mundo.c`):** a textura do jogador com o filtro bilinear, para não ficar quadriculada de
      perto, e o resto do mundo de volta ao desenho normal depois dele.

   A prova: o autoteste da vibração parando, a foto do jogador de perto com e sem o filtro, e o gate `ps2`.
0. **P0, o jogador pelo analógico (o EF47 da `docs/FILA_ESSENCIAIS_2026-11-21.md`).** O HL2 é um jogo de tiro em
   primeira pessoa e precisa dos dois analógicos. Hoje o jogador da engine só anda pelo direcional. O esquerdo anda,
   com aceleração e inércia, e o direito mira (a câmera), com a zona morta, a sensibilidade e a ajuda de mira escolhida
   pelo usuário (`hl2_parametros.json`, `controle`). A prova: o percurso andando pelo analógico e o teste da curva da
   zona morta.
1. **HE1, a cor por vértice do Core até a VU1.** O `Ps2Importar` tira hoje a média dos 3 cantos (`MeshTriangle` tem
   uma cor por triângulo); a engine em C já guarda uma cor por vértice (`mundo.h`). A prova: o teste do Core com um
   triângulo de três cores e a foto do degradê no emulador.
2. **HE2, o mapa com muitos materiais.** Lotes por material, cada um com a sua textura, no lugar do limite de 64
   objetos por sala com uma textura cada (`Ps2Cena.ObjetosPorSala`). O vagão tem 84 materiais e o pátio 169. Os
   triângulos de um mesmo material vão em tiras para a VU1. A prova: o vagão e o pátio desenhados no emulador, mais o
   percurso.
3. **HE3, as texturas por área na VRAM** (a DT-488). Hoje a engine sobe as texturas do jogo inteiro no boot; o pátio
   pede 828 KB contra ~753 KB livres. A troca é por área ou portal. A prova: o `INSPETORVRAM` trocando de área sem
   estourar.
4. **HE4, a transparência em ordem.** O que leva `map_d` é desenhado depois do opaco, de trás para a frente, com a
   mistura do GS; o recorte (`$alphatest`) vai pelo teste de alfa. A prova: a foto do vidro do vagão com a estação atrás.
5. **HE6, a luz dos props chegando à engine.** Ela já vem na cor por vértice do `props.obj`; depende do HE1. A prova: a
   foto dos bancos do vagão ao lado da do Xbox.
6. **HE8, o céu.** Um cubo centrado na câmera, sem Z e sem neblina, desenhado antes do resto. A prova: a foto pela
   janela e pelo teto.
7. **HE9, a colisão do BSP.** Os sólidos convexos por planos (hoje a octree só guarda caixas), mais de 1.024 sólidos
   (`OCT_MAX_CAIXAS`; o pátio pede 1.297) e os sólidos que andam com o trem (76 no `intro_train_2`). A prova: o jogador
   andando no pátio sem atravessar parede, subindo a escada e dentro do trem andando.
8. **HE5, o jogador dentro do trem que anda.** O `func_tracktrain` segue os `path_track` do `trajeto_intro_train_2.json`
   e leva o jogador e a câmera junto. A prova: o `.elf` do vagão andando até o pátio.
9. **HE7, o vídeo em fluxo do disco.** Hoje o `mpeg.c` guarda o `.m2v` inteiro na memória (heap de ~14,7 MB). A
   leitura passa a ser por uma thread de leitura, como no `voz.c`. A prova: o vídeo de 60 s do G-Man tocando inteiro
   no emulador e no console.
10. **HL6 (engine), os clipes na paleta de ossos da VU1.** O policial anda com o clipe de 15 poses por segundo. A
    prova: as fotos dos clipes e o percurso com a carga.
11. **HL7 (engine), a cena.** As entidades do subconjunto (`trigger`, `logic_relay`, `func_door`, `ambient_generic`,
    `scripted_sequence` simples), as falas lidas do disco enquanto tocam (`voz.c`), os efeitos na SPU2 e as legendas em
    pt-BR na tela. A boca fica parada (decisão do usuário).
12. **HL11 (engine), o fluxo do jogo como no Xbox.** As intros da Valve, o menu com as opções e o "jogar" sobre uma
    imagem parada, a abertura do G-Man em vídeo, e o carregamento com a caixa "POINT INSERTION" e a barra laranja com a
    porcentagem.

## A primeira entrega pedida pelo usuário (a ISO de teste)

Ela precisa destes passos no gate:
- P0 (o analógico, EF47);
- P1 (HE1), P2 (HE2), P3 (HE3), P4 (HE4), P5 (HE6), P6 (HE8) e P7 (HE9);
- P9 (HE7, o vídeo do disco);
- P12 (HL11, a intro, o menu, as opções e o carregamento).

Então monte o projeto de teste em `<LOCAL_PORT_DIR>\2_JOGOS_TESTE\hl2_teste` com:
- a intro da Valve;
- o menu e as opções;
- o vídeo do G-Man;
- um pedaço pequeno do mapa montado: o vagão parado na plataforma e um trecho do pátio, andável e com colisão.

**A VRAM:** o vagão com o pátio inteiro pede 828 KB de textura, contra ~753 KB livres na tela de 32 bits. Com o HE3
(P3), a troca por área resolve. Se o P3 não fechar a tempo, o trecho do pátio fica menor, até caber, e o
`INSPETORVRAM` mostra o número. Nunca suba a ISO estourando a VRAM.

Use o `fps_alvo` do porte. Gere a ISO no modo entrega (regra 27: `entrega: true` e o ID aleatório no `SYSTEM.CNF`), a ISO
e o `.elf` de teste na mesma pasta. Rode o percurso de 30 fps e mande as fotos como o usuário vê a tela (regra 20).
Diga ao usuário a pasta da ISO e o que falta para o console (regra 24: emulador é prova de lógica, não do aparelho).

## O que não fazer

- Não simular sucesso nem pular gate (`PLANO_DE_CORRECAO.md`, seção 0.3).
- Não cortar a física para ganhar quadro (a regra 12 do porte). A física pode ser cortada só na água.
- Não inventar valores de registrador ou de formato. O que faltar vai para `docs/DIVIDAS_TECNICAS.md` com a
  documentação pedida, separada por área (regra 3).
- Ao fim de cada item, atualize a linha dele na seção 4 da fila no mesmo commit (o gate `docs` cobra) e, no fim do
  bloco, entregue o relatório da regra 23.
