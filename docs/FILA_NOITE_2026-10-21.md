# A fila da noite de 21/10/2026

O usuário foi dormir e pediu: "coloque tudo na fila, não deixe nada escapar". Este arquivo é a fila, na ordem em que é
feita, com a situação de cada item. Quem pegar o trabalho depois (outra conversa) continua daqui.

## Regras pedidas nesta noite

- Tudo em português do Brasil, inclusive o resumo do fim de cada etapa.
- O jogo de PS1 é feito **dentro da engine** (o Studio e o `ps1cli`), não escrito à mão pelo Claude. O que a engine não
  consegue fazer vira uma lista para o usuário escolher se implementa ou não (seção 3).
- Os defeitos achados ficam separados: PS1 e PS2 nunca misturados, cada um com o seu executável e os seus testes.
- Nada é "pronto" sem a saída do gate (`python tools/verify/verify.py <gate>`).

## 1. A frente de usabilidade (aval de 21/10: "pause DT-303/300 e faça a frente A a E, nessa ordem")

| Item | O que é | Situação |
|---|---|---|
| A | 👾 Spawns no mapa 3D de verdade: o mundo que o script monta (o Lua do PC, `Ps2MapaJogo`), os spawns como marcas clicáveis, o 📍 pôr no clique | ✅ Feito e commitado (`5c6b860`: dotnet 811/0, testes .NET do PS2 389/0, docs, auditoria); fotos em `docs/fotos_2026-10-21/` |
| B | "Ir para": escolher a sala, o começo do jogador, uma porta, um spawn ou uma criatura e a vista ir até lá | ✅ Feito na aba 👾 Spawns (teste: a porta cai no meio da tela). Ainda não na 🏠 Cena (ela só mostra o `cena.json`) |
| C | 🎬 Cinemáticas com linha do tempo (o começo e o fim de cada tomada, a prévia) | ✅ Feito (`Ps2CinematicaPrevia` com as contas do `cinematica.c`, conferidas com a cena do CINEMATEST; foto `ps2_cinematicas_linha_do_tempo.png`) |
| D | O defeito do Módulo 3D ao escolher um objeto | ✅ Achado e consertado sem esperar: escolher um **ator** não mostrava nada (só guardava o número). Agora abre o `.glb`; o 👁 abre o jogador; as pastas só de voz dizem que são voz. O teste abre todo ator e todo objeto do Farol. Se o defeito que o usuário viu for outro, falta ele dizer qual |
| E | Botão "📱 Instalar no celular": gerar o APK novo, mostrar onde está, instalar pelo cabo | ✅ Feito (aba 📱 Captura); o APK novo foi gerado em 21/10 05:14 (82 MB, com os testes de unidade do app) |

## 2. O que ficou parado (pedido do usuário)

| Item | Situação |
|---|---|
| DT-303 (o quadro do PS2 em paralelo: o EE monta o seguinte enquanto o GS desenha) | Funciona: no percurso do Farol, 6.168 quadros com o desenho já pronto quando o EE chegou; o EE em ~9,5 ms. 2ª rodada do gate: os 40 fps vieram da DT-300 e 2 quadros de 27 ms do `free` da música (consertados). **3ª rodada: REPROVADA por 2 pontos** da versão do fim da ilha (o farol aceso, o bloom 60): (-10, 10) 57,2 fps e (0, 20) 58,7 fps, cada um com **um** quadro de 33 ms (o EE chega a 14,3 ms ali); a média 60,0 fps, os testes .NET 389/0, o Mesh Depth e o 2D a 60. **Não commitado.** Próximo passo: a mesma rodada do Farol com `SOBREPOR=nao` (o laço em série) para comparar o EE desses 2 pontos antes e depois, e então: a troca de tela no tratador do VSync (a tela pronta vai para a TV no vsync seguinte, sem esperar a montagem do próximo) ou achar o que subiu no EE |
| DT-300 (o skin com o recorte na VU1, a entrada `SkinRecorte`, o autoteste `SKINRECORTEVU`) | `SKINRECORTEVU OK` (igual ao EE, com e sem luz). Mas cortar o personagem inteiro custa caro (um ator de 2.000 triângulos na borda: a VU1 de 12 para 18,6 ms, o Farol a 40 fps): virou a **3ª opção** do `skinNaBorda` (`"vu1recorte"`); o Farol segue no `"vu1"` |
| DT-302 (o jogador do Farol de volta a 4.500 triângulos) | Não começado (depende da DT-303 provada) |

## 3. O jogo de PS1 de 5 minutos, feito na engine

| Passo | Situação |
|---|---|
| Criar o projeto (`projects/FarolDoPs1`, pelo `ps1cli new --modelo casa`): 6 salas, 10 portais (2 trancados), 18 interações, 2 itens, 3 inimigos com IA, 3 cenas, final e créditos | ✅ Feito por um agente desta sessão. Sem C escrito à mão; as salas, o `rooms.json`, o roteiro, as cenas e os créditos saíram de um programa em C# (`projects/FarolDoPs1/autoria/Program.cs`) que chama as mesmas funções do Core que o Studio usa (não vai para o CD); a IA, os eventos e a música, editados direto |
| Jogar no DuckStation e medir o tempo de jogo | ✅ Conferido de novo por esta sessão: `verify.py emulator --project FarolDoPs1` APROVADO (1 PASS, 0 FAIL): FLOWTEST (início → menu → jogo → final na sala 6), ROBOTEST (6 salas, 105 pontos), ITEMTEST, ENEMYTEST, AISCRIPTTEST e CUTSCENETEST OK. Tempo **estimado** (não medido jogando): ~4 min 20 s até o fim, ~5 min com os créditos |
| O que a engine não deixou fazer | Ver `docs/JOGO_FAROL_DO_PS1.md`, seção "O que faltou na engine" (10 itens para o usuário escolher) e as dívidas DT-404 a DT-406 |

## 4. A caça de defeitos em rodadas (PS1 e PS2 separados)

| Rodada | Situação |
|---|---|
| PS1, rodada 1 (sem emulador): `runtime`, `game`, `iso`, `assets`, `antifake`, `pytools`, `pilha`, `material` | ✅ 21/10: 8 PASS, 0 FAIL, 0 SKIP (92 testes das ferramentas; pilha 3368 bytes, folga de 16 KB) |
| PS1, rodada 2 (com o DuckStation): `emulator`, `estrutura`, `hotreload`, `fita`, `depurador` | ✅ 21/10: 5 PASS, 0 FAIL, 0 SKIP (o robô de QA: 4 salas, 70 pontos, 0 falhas, pior 241 de 263 linhas) |
| PS2: o gate `ps2` 3 vezes nesta noite | Achou e consertou: DT-400 (o Studio velho apagava campos), DT-401 (a tabela da VU1 no C#), os 40 fps da DT-300 e os 27 ms do `free` da música. Falta: os 2 quadros de 33 ms do Farol aceso (seção 2) |
| PS2: o gate `ps2` (e o `auditoria`) | Na fila |
| Cada defeito: uma dívida em `DIVIDAS_TECNICAS.md` (faixa DT-400 a DT-449) e, quando der, o conserto com a prova | Na fila |

## 5. O Studio que o usuário abre

- `tools/bin/studio` era de 16/10 (DT-400): publicado de novo em 21/10 08:43 com tudo até o `5c6b860` (e o que está
  pausado da DT-303/300 no disco). Abra pelo mesmo atalho de sempre.
- O jogo `projects/FarolDoPs1` não foi commitado (264 arquivos, 47 MB, com a cópia da engine e os arquivos do CD): fica
  para o usuário decidir.

## 6. Os commits da noite

| Commit | O que entrou | Provas |
|---|---|---|
| `5c6b860` | A frente A–E e a DT-400 a DT-403 | dotnet 811/0; testes .NET do PS2 389/0; docs; auditoria |
| `cc2b762` | DT-404 em parte (JUMPANIMTEST e o prazo do INPUTPLAY, no PS1) | emulator do jogo de referência APROVADO; JUMPANIMTEST OK no FarolDoPs1 com a cena no começo |

**Fora dos commits, no disco:** a DT-303 e a DT-300 (o motor do PS2, as cópias nos 3 projetos de PS2, o `Ps2Recarga`
com 18 entradas, a 3ª opção do `skinNaBorda`, o guia e o mapa) — esperando os 2 pontos do Farol (seção 2); o jogo
`projects/FarolDoPs1` e o `docs/JOGO_FAROL_DO_PS1.md`; esta fila. As pastas `engine_anterior/` dos 3 projetos de PS2
são as cópias de segurança do `atualizar-engine` (podem ser apagadas).

## 7. A manhã de 21/10 (pedido: "continue a DT-303")

- A comparação do Farol com e sem o paralelo (só a rodada do Farol do gate): o EE igual (9,3 ms em média); no Play! o
  desenho acontece dentro do envio, então o paralelo não tem o que ganhar e a ordem nova deixava 2 quadros de 33 ms.
- O padrão voltou ao laço em série; o paralelo ficou como opção (`SOBREPOR=sim`), para medir no console.
- O gate `ps2` com o padrão em série: o Farol a 60 fps nos 101 pontos, nenhum problema na engine; os testes .NET do PS2
  389/0 (rodados de novo depois de 1 falha intermitente no TIM2, DT-407).
- Commit `9bf67dc` (DT-303 e DT-300 como opções, DT-401, os consertos) e o Studio publicado de novo.
