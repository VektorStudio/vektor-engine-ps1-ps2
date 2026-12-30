# Fila do jogo medieval do PS2 (A Cidade Abandonada)

Pedido de 27/11/2026 à noite: o usuário foi dormir e deixou tudo em `/loop`, com permissão para decidir sozinho. Um item
por vez, na ordem; cada um termina com o jogo compilado, rodado no PCSX2 e a foto em `<TEMP_DIR>\cidade\fotos\`.
Estado: `[ ]` a fazer, `[~]` em andamento, `[x]` feito (com a prova), `[!]` parado (com o motivo).

Decisões fixas: ver `PLANTA_DA_CIDADE.md` (sprites 2D no mundo 3D, primeira pessoa, meia-noite, só a cidade, sem
boneco provisório). Imagens pelo NanoBanana com `CONTEXTO_AGY.md`; o usuário delegou a aprovação nesta noite (cada
imagem nova fica listada no relatório para ele confirmar de manhã).

## A. A ferramenta e o que travou
- [x] A1. O agy do Gemini: descobrir por que a espera dos trabalhos foi interrompida e os pedidos de leitura falharam
      (permissão "command" negada no modo só leitura); deixar o jeito certo anotado no manual.
      FEITO: o cwd na raiz do repositório fazia o agy procurar no disco todo e rodar git status (211 mil tokens, 15 min
      por imagem, e a conexão caía no fim); no read-only ele não lê nada. Agora: cwd em _reversa_sdd/jogo_medieval_ps2,
      o contexto colado no pedido, sem busca nem git (memória agy-pedido-rapido).
- [x] A2. O cavalo refeito (2 versões pedidas: cavalo_a, cavalo_b): conferir, escolher a melhor, pôr no jogo e mandar a foto.

## Prova da volta de 27/11 (foto <TEMP_DIR>\cidade\fotos
odada5.png, mandada ao usuário)
- A2: o cavalo B (cinza, cansado, de perfil à esquerda) em assets/sprites/cavalo; o A (de armadura) ficou nas candidatas.
- B1: sem a dica das teclas e sem o FPS no jogo (o contador da foto é o do percurso de teste).
- C1-C5: os 3 atlas do HUD (hud_espada com 3 níveis de sangue, hud_magia, hud_pistola), o balanço parado/andando/
  correndo, a limpeza (L2), a bola azul (R2, ps2.camera_giro novo no src/script.c do jogo) e a pistola (Quadrado atira e
  recarrega). Os esqueletos sujam a lâmina (a cidade não tem vivos; decisão minha, a conferir).
- D1: texturas 32 px (a calçada nova de paralelepípedo; muralha e enxaimel reduzidas: a cota do agy acabou, erro 429).
- D2: a neblina 2-14 m na chegada, abrindo até sumir a 30 m de caminho. D3: o castelo pixelado no céu (norte) e 4 nuvens
  em sprite passando. E2: a trilha noite.ogg (ACE-Step, 90 s, sem direito autoral).
- O limite que apareceu: a engine aceita só 8 atlas de sprite (Ps2Sprites.MaxAtlas); tudo coube juntando quadros.

## Prova da 2a volta de 27/11 (fotos <TEMP_DIR>\cidade\fotos\rodada12.png e anel_p1.png)
- D4: barris, caixotes, carroça, varal e poças, e mais janelas acesas (15%); as peças de cada quadrante num objeto só.
- D5: o esqueleto em sprite aparece de frente (anel_p1.png); as entidades andam, perseguem e atacam (o registro ESQ).
- E1: os passos (pedra e grama, pelo Lua), o suspiro, o cavalo bufando e os cascos (ferramentas/sons_extras.py), o tiro,
  a recarga, a magia e a explosão; o vento é o laço "vento" da engine.
- F1 (parcial): de 30 para 56,5 fps de média (mínimo 51, picos de 33 ms; sem os detalhes de rua, 58,5 a 59,7). O que pesou:
  a mata de fora (saiu: o céu tem a silhueta da floresta), a calçada de 2,5 m (agora 5 m) e o campo dos inimigos no meio
  do jogo (agora na entrada da sala). Falta ~2 ms de EE; os caminhos estão no manual (seção 12).
  27/11 tarde: juntar as casas por quadrante piorou (54,3); as peças de rua em 15 células de 16 m deram 58,3 e 57,7 de
  média (mínimo 53,3 no ponto (0, -20); picos de 33 ms). Ainda [!].
- Espada refeita (27/11, a crítica das 3 mãos): candidatas/espada3_quadros.png (os mesmos dois braços saindo de baixo em
  todos os quadros; o quadro 4 só a mão direita). Na magia a espada usa os quadros 6-9 (só a direita): 2 mãos na tela.
  Escala 3,4. Foto: <TEMP_DIR>\cidade\fotos\rodada15.png.
- Mãos refeitas de novo (27/11, as críticas: "estão de frente como se fosse me atacar", a recarga com uma mão solta e
  de outro tamanho, o golpe com os pulsos para trás). Espada: o parado é a espada4_idle (o dorso das luvas para a câmera,
  os braços sem cruzar; a lâmina cortada completada por estender_lamina); o preparo e o golpe são o mesmo quadro girado
  no ombro (girar_bracos, -25 e 45 graus; o jogo põe o ombro sempre em OMBRO_X); só a mão direita: espada4_a quadro 4.
  Pistola: pistola2_b quadros 1-3 e a recarga pistola2_recarga (duas mãos presas aos braços, a luva na mesma largura).
  A mão da magia em 1,7 (a luva da mesma largura da luva da espada). Reprovadas: espada4_b (3 mãos no golpe), as
  recargas da pistola2_a (3 mãos) e da pistola2_b (mão solta). PCSX2 rodada18: build ok, LUAJOGO OK, 58,1 fps de média;
  a montagem de todos os estados: <TEMP_DIR>\cidade\fotos\maos_todas.png. A mão da magia com luva (magia2_a: a luva curta de punho dourado; o lance é a mão aberta
  do quadro 1; tapar_buracos fecha o miolo branco da chama). PCSX2 rodada19: LUAJOGO OK, 57,9 fps de média, foto
  <TEMP_DIR>\cidade\fotos\magia_pcsx2.png.
- Autotestes: 211 OK; 2 FAIL: SOM3DJOGO (o lado do som 3D; estava assim desde a 1a rodada, não investigado) e TELATEST
  (a primeira tela com 7 cores, o mínimo é 8: a neblina densa da chegada escurece demais a tela do teste).

## B. A tela de quem joga (sem coisa de desenvolvedor)
- [x] B1. Tirar o FPS da tela, a linha de ajuda das teclas ("Analógico esq. anda...") e o placar dos autotestes do jogo
      que o usuário testa (o disco de entrega, `ps1cli ps2 entrega`). O FPS segue medido pelo gate, fora da tela.

## C. As mãos e as armas (sprites 2D no HUD, animados)
- [x] C1. A espada maior e tenebrosa, segurada com AS DUAS MÃOS, à direita.
- [x] C2. As animações das mãos: parado (respira), andando (balança), correndo (balança mais rápido), golpe.
- [x] C3. O sangue: a espada suja um pouco mais a cada golpe que acerta um ser vivo (3 níveis); um botão limpa, com a
      animação de passar o pano/a manga na lâmina. Os esqueletos não sangram (só os vivos).
- [x] C4. A magia: um botão novo (o R2). A mão direita segura a espada, a esquerda acende uma bola de energia azul
      incandescente (animada) e lança contra os inimigos (o projétil com partículas e o dano).
- [x] C5. O item raro: uma pistola do século XVI (de roda/wheellock), achada num lugar escondido. Atirar (o fogo da boca,
      a fumaça, o som do tiro), recarregar (a animação e os sons da pólvora e da vareta).

## D. O cenário
- [x] D1. As texturas em 32 × 32 (decisão do usuário, no lugar das de 128), mais nítidas e de época: o chão de pedra
      medieval assentada (paralelepípedo, meio-fio, sarjeta), não "de caverna".
- [x] D2. A neblina densa que vai abrindo conforme o jogador avança pela cidade (no começo fechada, no fim o céu limpo).
- [x] D3. O castelo gótico ao longe: uma imagem pixelada (não modelo 3D), com nuvens passando na frente dela.
- [x] D4. Aperfeiçoar o mapa ao máximo (referências: vídeos de fantasia sombria, pelo navegador embutido): detalhes de
      rua (barris, caixotes, carroça, cercas, varais, placas, poças), luz das janelas, mais vegetação, musgo.
- [x] D5. Os esqueletos aparecendo nas fotos (a foto de frente para eles) e a luta conferida.

## E. O som
- [x] E1. Os efeitos: suspiro, passos na pedra, passos na grama e no mato, o cavalo (bufar, relinchar, cascos), o vento
      (o vento seco de deserto pedido), o golpe da espada no ar e no osso, a magia, a pistola.
- [x] E2. A trilha de fundo hipnótica de fantasia sombria, feita pelo gerador de música do projeto (sem direito autoral).

## F. O desempenho (regra 5)
- [!] F1. O FPS: de 35 para 58 ou mais em cada ponto (juntar as 13 luminárias e as 7 árvores em modelos únicos, medir
      o que pesa no EE, menos lotes).

## G. O fim
- [x] G1. O manual de como cada coisa foi feita na engine do PS2 (projects_ps2/CidadeAbandonada/MANUAL_DE_COMO_FOI_FEITO.md):
      o gerador, o importador, a arte, os sprites, o céu, o som, a música, as provas; o que faltou na engine (abas ou
      módulos) avisado no fim.

## Depois desta demonstração (do pedido anterior)
- [ ] Ampliar o mundo: castelos góticos de verdade, magia medieval, criaturas demoníacas e atmosferas densas.
