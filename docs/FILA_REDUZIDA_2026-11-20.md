# A fila reduzida (20/11/2026, o bloco FR)

O pedido do usuário (20/11): "Teria como analisar novamente tudo o que vai ser implementado e o que será feito, e reduzir
ele para ser mais objetivo e fazer as mesmas funções só que de maneira reduzida de tempo pela metade?". Depois: "Sim, faça
a reconferência e reescreva a fila reduzida e otimizada!".

A base: os 9 itens da fila de 18/11 (`docs/RETOMADA_2026-11-18.md`, seção 5.1) e o que sobrou dos levantamentos de 20/11
(`docs/STUDIO_LACUNAS_PS1.md`, `docs/ps2/STUDIO_LACUNAS_PS2.md`). Antes: **~48 a 77 h**. Depois: **~23 a 33 h** de
trabalho, ~19 a 27 h de relógio com o bloco FR3 em paralelo.

## 1. O que a reconferência achou (20/11, no git e nos documentos)

| Item de 18/11 | O que a fila dizia | O que está no git | O que muda |
|---|---|---|---|
| 1. A física do PS2 (TJ5a) | "feito ... este commit" | **Sem commit:** `fisica.c`, `fisica.h`, `tools/ps2_setup/ode.sh` fora do git; as ligações no `main.c`, `script.c`, `mundo.c`, `controle.c` e no `Makefile` sem commit. Compila, mas o `FISICATEST` reprova ("parede: x maximo 4.933") | A linha da fila foi corrigida. Vai no bloco FR1. Os blocos de física do Studio (DS11 j) só funcionam no jogo com esta ponte |
| 2. O DS3 I7 e o RD1–RD3 | sem commit | Feito em 20/11 (`aab204c4`) | Sai da fila |
| 3. A revisão pelos agy | espera o sim | Nada começado | FR7: só o preparo; roda de noite |
| 4. GP6 a GP11 | a fazer | Nada começado; o GP11 (o terreno por regra no PS1) cobre a lacuna "o terreno do PS1 sem editor" de 20/11 | FR2: um bloco só, com um gate de cada console |
| 5. O resto da água | aprovado | A tela da praia foi feita em 20/11 (o campo no gerador). Falta o FPS do Farol com as ondas (o gate não rodava por causa da física), a foto do PS2, o som do espirro e das bolhas, a areia ondulada | O FPS e a foto vão no FR1 (o mesmo gate da física); a areia vai no FR2 (é textura por regra); os sons vão no FR1 |
| 6. AS4 (ChatGPT) | precisa do usuário | Nada começado | FR6, com o usuário |
| 7. O resto do P07 e o P08 | guardado | O P07 está pela metade: `engines/ps1/src` existe (51 arquivos) e MeuJogoPS1, CasaFechada, FarolDoPs1 e Task_Fools já usam a engine única. Falta o Hollow (a fusão grande: 17 arquivos próprios, ~1.650 linhas no `room_render.c`), o passo do Studio (o modelo do projeto e o `AtualizarEngine`) e a `nucleo2d` única. O P08 (o `main.c` em `main_data.c` e um laço pequeno) não começou | FR4: o passo do Studio e o P08. **Corte:** a fusão do Hollow sai da fila reduzida (o Hollow segue com a cópia dele, que funciona), até o usuário pedir |
| 8. O kit oficial do PS2 (S1–S9) | depois | Nada começado; o S1 é o teste no console (o mesmo do RD4) | FR5: só o que ajuda o teste no console (S4, S5, S7, S8). **Corte:** S2 (gprof), S3 (Doppler), S6 (o leitor assíncrono, que é o F25) e S9 ficam para depois |
| 9. O bloco AG e o megaprompt | depois | — | Fora da conta (não estimado) |

## 2. As regras do método (o que corta o tempo)

1. **Um gate por bloco, não por item.** O gate `ps2` leva ~1 h: o FR1 e o FR2 rodam um cada um, no fim. Se reprovar, o
   motivo é procurado dentro do bloco.
2. **Em paralelo o que não se toca:** o FR3 (as telas do Studio, só C# do Studio e do Core) pode rodar numa sessão à
   parte enquanto esta faz o FR1 e o FR2 (a engine). Cada sessão commita só os seus caminhos.
3. **Reconferir no começo de cada bloco** (5 a 10 min no git e na fila): o que já existe sai.
4. **O que depende do usuário e do console fica junto** (FR6), numa sessão marcada com ele.

## 3. A fila reduzida, na ordem

| # | Bloco | O que entra | Prova | Horas |
|---|---|---|---|---|
| FR1 | A física e a água do PS2 | Achar por que o `FISICATEST` reprova na parede e corrigir; o commit do TJ5a (a ponte, o `ode.sh`, as ligações); com o mesmo gate, o FPS do `PERCURSO` do Farol com as ondas (58 fps; se cair, cortar a conta das cores longe da câmera), a foto do PS2 de frente para o mar ao lado do `sea.gif`, o som do espirro e das bolhas | Um gate `ps2` | 3 a 5 |
| FR2 | O terreno por regra nos dois consoles | GP6 (a cor do terreno), GP7 (conferir o assentamento no build), GP8 (o botão das texturas por regra no Studio do PS2), GP9 (marcar os espalhados), GP10 (desenhar a estrada clicando na vista de cima), GP11 (o terreno por regra no PS1, com a regra 19, que dá o editor do terreno que faltava), a areia ondulada da praia | Um gate `ps2` e um `sala` | 5 a 7 |
| FR3 | As telas que faltam no Studio (em paralelo) | PS1: o sprite completo, o estilo da lanterna, os blocos de nós (13 comandos, as áreas, a sala no interagir e a quantidade no dar item, 6 ações da IA), as ferramentas do `ps1cli` com botão (a tradução do jogo, o alinhador, a paleta da sala, as regras clássicas, a prova de que o jogo termina, as animações). PS2: o HUD 2D, a paleta das entidades, o lip-sync, o Filme 3D no jogo, o sprite em tempo real, o inventário, girar a câmera e pôr a entidade | Um gate `dotnet` e os testes de cada tela | 4 a 6 |
| FR4 | A engine única do PS1 (sem o Hollow) | O passo do Studio do P07 (o modelo copia só a parte do jogo; o `AtualizarEngine` migra com backup; o teste que falha com uma cópia da engine em `projects/*/src`) e o P08 (o `main.c` em `main_data.c` e o laço pequeno) | O gate `emulator` de cada jogo e a foto da sala antes e depois | 4 a 6 |
| FR5 | O kit do PS2, o mínimo para o console | S4 (os contadores do EE trocando de evento a cada quadro, a DT-456), S5 (a linha do tempo do quadro no Doutor e em CSV), S7 (a ordem dos arquivos na ISO, o `build/jogo_lba.txt`, o aviso dos 4,7 GB), S8 (o ps2tek nas referências) | Um gate `ps2` | 4 a 6 |
| FR6 | Com o usuário (uma sessão marcada) | O AS4 no ChatGPT; no SCPH-90006: a ISO do Ponto Morto, a depuração pela rede (RD4 = S1), a bancada (DT-466) e a sessão de 72 min da Central (SDK1) | O que o console mostrar | ~3 (do lado de cá) |
| FR7 | A revisão pelos agy (de noite) | Só o preparo; espera o sim do usuário e o download do cppcheck | O relatório de manhã | 0,5 |
| | **Total** | | | **~23 a 33 h** |

## 4. O que saiu da fila reduzida (fica guardado, nada se perde)

- A fusão do Hollow na engine única (o passo 3 do P07) e a `nucleo2d` única (o passo 5).
- S2 (o gprof), S3 (o Doppler ao vivo), S6 (o leitor assíncrono, igual ao F25) e S9 (o stub de GDB próprio).
- O mar visto de baixo (o AQ, debaixo d'água).
- Os blocos de nós da luta (`script_luta.c`) e o `rw_*`.
- O bloco AG, o resto do megaprompt e os 99 itens abertos do PS2 (a seção 5.2 da retomada de 18/11): cada um com o aval.
