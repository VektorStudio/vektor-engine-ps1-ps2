# Item 50 — O pedido "6 fases" com o jogo online (2026-10-16): análise antes do aval

Pedido do usuário em 2026-10-16 ("Adicione na fila"). Pela regra 1 do `CLAUDE.md`, nada daqui começa sem o aval
depois desta análise. **O aval veio em 17/10: o que foi feito está no fim ("O que foi feito").** Para cada parte: se já existe, o que é novo, o que não dá (e por quê) e o risco.

## Resumo

| Fase | O que pede | Situação |
|---|---|---|
| 1.1 | Capas (PS1 jewel case, PS2 Amaray) e manuais | **Já existe** quase tudo (40a, 40b). **Não dá:** guardar a tarja oficial da Sony, o logo "PlayStation 2" e o selo da ESRB. São marcas registradas, e o Studio não os distribui (decisão do 48a). **Novo e possível:** o usuário escolhe os arquivos dele para essas áreas (48a, já na fila) e a página de comandos vinda do `controls.json` (48b, já na fila) |
| 1.2 | Save incremental do inventário; ícone 3D animado com a reação ao apagar | **Já existe:** o inventário no cartão do PS2 (40e, `INVENT.BIN` com soma), o ícone 3D e o ícone que reage ao apagar (40d, por 2 arquivos de ícone no `icon.sys`). **Novo e possível:** o inventário no save do PS1 (48c, já na fila). **Bloqueado:** a animação **dentro** do ícone (várias formas no `.icn`) é a DT-108: falta um ícone animado de referência para não chutar o formato |
| 1.3 | O editor de spawns no 3D e o encaixe com guias "estilo Canva" | **Já existe:** os spawns do PS2 (41, a aba 👾 Spawns) e o encaixe com as guias (44). **Novo e possível:** os spawns do PS1 (48d, já na fila) |
| 2 | O jogo online (rede no PS2, lobby no menu, servidor em C#) | **Tudo novo.** Detalhes abaixo |
| 3 | As DTs 101 a 107 e a camada 2D | **Já feito:** a camada 2D (43g), a profundidade de campo por outro caminho (DT-102, parte). **Bloqueado, sem inventar valores:** DT-101 (o TPC da VU1), o morph da DT-102, DT-104 (o leitor do GS), DT-106 (falta um .txd nativo de verdade), DT-107 (só o console responde). **Possível com aval:** DT-103 (a recarga de textura) e DT-105 (o mapa de memória, grande) |
| 4 | Um jogo completo com campanha e online | **Já existe a campanha:** O Farol da Ilha Cinza (48e). O modo online depende da fase 2 |
| 5 | 12 áreas de autotestes `TESTE_<ÁREA>` | **Já existem 12 áreas** (48f). Os nomes pedidos são outros, e 3 dependem da rede (10, 11 e a parte do servidor da 12) |
| 6 | O protocolo de validação final | **Já existe:** `verify.py all`, `ps1cli ps2 iso-teste`, `build/iso/run --json`. Não existe `Ps1EngineStudio.sln` com esse nome: o comando real é o do gate |

## A fase 2 (o online) em detalhe

**O que existe hoje:** nada de rede no jogo. O ps2sdk instalado já traz os módulos do IOP (`netman.irx`,
`smap.irx`, `ps2ip.irx`/`ps2ips.irx`), e o `Ps2Console.cs` já fala com o `ps2link` pelo PC.

**Vale a pena?** É a maior função nova até agora. Dá para fazer com o que está instalado: a pilha lwIP do ps2sdk, UDP,
o pacote fixo de 32 bytes, o envio juntado a cada 3 ou 4 quadros, a interpolação entre 3 retratos e um servidor em C#
(`ps1cli ps2 servidor`). O lobby entra no menu (`fluxo.c`) e na pausa.

**O problema que decide a prova:** o Play! (o emulador do gate) **não emula a placa de rede** do PS2. O PCSX2 emula
(o DEV9), mas precisa configurar o adaptador do PC. Então:
- o protocolo, o pacote de 32 bytes, o CRC, o de-jitter, a perda e a reordenação podem ser provados **sem rede**: uma
  simulação dentro do jogo (loopback) e o servidor em C# com clientes simulados nos testes;
- a pilha de verdade (o IRX, o DHCP, o cabo desligado, o orçamento do IOP) só se prova no PCSX2 com rede ou no
  SCPH-90001 (o mesmo caminho da DT-94).

**Não dá como está escrito:**
- "UPnP / NAT Hole Punching e túnel UDP para todo o Brasil atrás de CGNAT": atrás de CGNAT, o UPnP não abre porta e o
  furo de NAT precisa de um servidor público de encontro. Dá para fazer o servidor no PC com UPnP (quando o roteador
  aceita) e no servidor fixo; "alcançar todo o Brasil atrás de CGNAT" só com um servidor público, que é seu (custo e
  hospedagem são decisão sua);
- "IOP < 25% de CPU" e "< 384 KB": o tamanho dos buffers do lwIP dá para fixar e medir; a CPU do IOP não tem como ser
  medida de dentro do jogo com o que o ps2sdk dá (só estimar).

**Riscos:** a RAM do EE (o jogo de demonstração já está apertado no heap, ver o item 48e); o IOP já carrega o som, o
controle, o USB e o disco; carregar o `smap.irx` quando o `ps2link` já carregou derruba a ligação com o PC (o pedido
já prevê isso). Tamanho: **G** (vários dias de trabalho em partes, cada uma com prova).

## A 2ª versão do pedido (2026-10-16, "coloque na fila")

O usuário mandou de novo o pedido com mais detalhes do online. O que muda:

- **O navegador de salas** (`lobby.c`): até 25 salas em 10 páginas, com L1/R1 trocando de página e "Página 1 de 10".
  ⚠ **Conta a decidir:** 25 salas em exatamente 10 páginas dá 2 ou 3 salas por página (5 páginas com 3 e 5 com 2, ou
  3 por página e as últimas vazias). Proposta: 3 por página, até 10 páginas (30 lugares), mostrando só as que existem.
- **Os filtros:** por padrão, só as salas com o líder sozinho; os botões ao lado mostram as cheias, as em jogo e as
  cheias que esperam o Start. Possível: o servidor manda o estado de cada sala (vazia, esperando, cheia, em jogo).
- **A senha de 4 botões** (△ ○ ✕ □) para sala privada: possível; são 256 combinações (4 posições de 4 botões), o que
  protege de quem entra por engano, não de quem tenta todas. O servidor pode limitar as tentativas.
- **A sala de espera 3D**: os personagens dos jogadores, o item do cartão, a roda de frases (com as falas gravadas,
  `voz.c`) e o "pronto" pelo Start. Possível com o que a engine tem (personagem, diálogo, voz).
- **O servidor com 25 salas, a troca de anfitrião (host migration) e a reconciliação:** como o servidor proposto é
  autoritativo (o estado do jogo mora nele), a "troca de anfitrião" vira trocar o líder da sala quando ele sai, sem
  perder a partida. Possível.

Nada disso muda a conclusão: tudo é função nova da fase 2; a prova da rede de verdade só no PCSX2 com rede ou no
console. Na ordem abaixo, isso entra na 50d (lobby, filtros, senha e sala de espera) e na 50b (as 25 salas e a troca
de líder).

## A 3ª versão do pedido (2026-10-16, "inclua na fila"): o lobby e o som das salas

Repete o lobby da 2ª versão (25 salas, 10 páginas, filtros, senha de 4 botões, ping) e a fase de rede, e acrescenta o
som:

| Pedido | Situação |
|---|---|
| A música do lobby em laço, sem corte ao trocar de página | **Já existe o mecanismo:** as faixas em áudio (42a) tocam em laço e a troca de página não mexe na música. Falta só o lobby (50d) chamar a faixa escolhida |
| A faixa instrumental de cada sala | **Já existe:** `ps2.musica(nome, laço, fade)` no `entrar_sala`, ou a faixa da sala na aba 🏠 Cena; em Vorbis pelo `musica_audio.c` (o `.vag` é para efeitos curtos na SPU2, e o `.xa` é do PS1) |
| O som ambiente em laço | **Já existe:** os sons de ambiente por zona e por ponto (49j, `ambiente.c`) |
| A música de combate que muda quando um inimigo aparece | **Novo e possível:** hoje o jogo troca a faixa pelo Lua (o Farol faz isso com o chefe). A troca automática pede a pergunta "algum inimigo perseguindo na tela?" (o PS1 já tem `Combat_AnyChasing`) e duas faixas com o fade. Pode ser feita **sem rede**, antes do online: proposta 50g |
| A troca suave do lobby para a sala | **Já existe:** a troca de faixa com o fade (`Musica_TocarFaixa` com fade, MUSICAFAIXA no gate) |
| Os autotestes `TESTE_LOBBY_PAGINACAO_25_SALAS`, `TESTE_AUDIO_LOBBY_E_LOOP_SALA` e o do caos da rede | Entram com a 50d (o lobby), a 50g (o som) e a 50a (a rede). O do som pode ser medido no gate (o nível da faixa como o MUSICAFAIXA faz) |
| "Gerar a ISO para validar no console" | Já existe (`ps1cli ps2 iso`); a prova da rede de verdade segue sendo no console ou no PCSX2 com rede |

**Proposta nova:** 50g, a música de combate automática (a engine troca para a faixa de combate da sala quando um
inimigo vê o jogador e volta quando nenhum vê, com o fade), útil mesmo sem o online.

## A ordem proposta (se houver o aval)

1. O que já estava na fila e é pequeno: 48a, 48b, 48c, 48d e 48g.
2. A rede em partes, cada uma com o seu autoteste:
   - 50a: o pacote de 32 bytes, o CRC, a sequência e o ack, e o de-jitter com a interpolação, testados por uma
     simulação de perda, atraso e reordenação dentro do jogo e no C#;
   - 50b: o servidor `ps1cli ps2 servidor` (UDP, salas, área de interesse) e os testes com clientes simulados;
   - 50c: a pilha do IOP no jogo (os IRX, o DHCP ou o IP fixo, reaproveitando o `ps2link`), provada no PCSX2 com rede;
   - 50d: o lobby no menu e na pausa, com o teclado na tela e o `REDE.CFG` no cartão;
   - 50e: a aba "Rede & Jogo Online" no Studio;
   - 50f: o modo cooperativo no O Farol da Ilha Cinza;
   - 50g: a música de combate automática (sem rede; pode vir antes).
3. As áreas de teste 10 e 11 do pedido entram junto da 50a e da 50c.

**Precisa da sua decisão:** (1) o aval para o online (fase 2) e para a ordem acima; (2) se o servidor público fixo
vai existir (onde e quem paga); (3) se o PCSX2 com a rede ligada pode entrar no gate (a configuração do adaptador é no
seu PC).

## O que foi feito (17/10/2026, com o aval)

As decisões do usuário em 17/10: o aval para o online e para a ordem acima; o servidor fica no PC e na rede de casa
(o UPnP quando o roteador aceita), **sem servidor público**; o PCSX2 com rede entra no gate como rodada **opcional**
(sem a rede ligada no PCSX2, SKIP explicado). Cada parte teve o autoteste e o commit dela:

| Parte | O que entrou | Onde | Prova |
|---|---|---|---|
| 50g | A música de combate automática: a faixa de combate da sala entra com o fade quando um inimigo persegue (persegue, ataca ou está atordoado) e a de antes volta depois da espera; o script que troca a música no meio manda | `engines/ps2/modelo3d/src/musica_combate.c`, `Ent_Perseguindo` (`entidade.c`), `ps2.musica_combate`, `ps2.em_combate` | `MUSICACOMBATE` (as duas faixas de teste no mixer, quadro a quadro), o `ENTIDADETEST` |
| 50a | O pacote de 32 bytes (o CRC-32, a sequência, o ack com 16 bits), o canal com os confiáveis reenviados até o ack (cada um entregue uma vez) e o de-jitter com a interpolação entre os retratos (o atraso segue a variação da rede; o relógio do desenho não salta) | `engines/ps2/modelo3d/src/rede_pacote.c` e o mesmo em C# (`src/Ps1Engine.Core/Ps2/Rede/Ps2RedePacote.cs`) | `REDEPACOTE` (o pacote conhecido com os mesmos bytes do C#), `REDECAOS` (rede de casa e rede ruim: perda, atraso, ordem trocada, repetidos e quebrados); `Ps2RedeTests` |
| 50b | O servidor no PC: até 25 salas, a lista em páginas de 3 pelo filtro, a senha (3 erros bloqueiam 30 s), o líder que sai passa a liderança e a partida segue, a área de interesse (longe: 1 a cada 10), 5 s calado cai; o UDP de verdade e o UPnP | `Ps2RedeServidor.cs`, `Ps2RedeServidorUdp.cs`, `Ps2RedeUpnp.cs`, `ps1cli ps2 servidor` | `Ps2RedeServidorTests` (clientes simulados, com 33% de perda, e um pelo UDP do PC), `Ps2RedeUpnpTests` (um roteador de mentira) |
| 50c | A placa de rede pelo ps2sdk instalado: ps2dev9, netman, smap, o TCP/IP ps2ip-nm no IOP e a ponte ps2ips; o DHCP ou o IP fixo; reaproveita a rede do ps2link; só liga quando o jogo pede; os módulos só vão no ELF com `"online": true` | `engines/ps2/modelo3d/src/rede.c`, o `REDE=sim` do Makefile, o `online` do `ps2projeto.json` | `REDECFG`; `REDEIOP` no build REDE_TESTE (no PCSX2 sem a rede: SKIP explicado e o jogo segue); a rodada "PCSX2 com rede" do gate |
| 50d | O lobby: a rede com o teclado na tela e o `REDE.CFG` no cartão, as salas (3 por página, só as que existem, L1/R1), os filtros, a senha de 4 botões, a sala de espera (o pronto pelo Start, o Start do líder, a roda de frases, os outros em 3D), o JOGAR ONLINE no menu e o Select na pausa; a partida (os outros como entidades, os eventos, o líder novo) | `lobby.c`, `online.c`, `fluxo.c`, `ps2.online*` | `LOBBYTEST`, `COOPTEST`, `FLUXOTEST` |
| 50e | A aba 🌐 Rede & Jogo Online (em ▶ Testar e lançar): o online do projeto, o servidor (a porta, o UPnP, os jogadores, as salas, o registro), o REDE.CFG no cartão do PCSX2, a rede do PCSX2 | `Ps2RedeViewModel`, `Ps2RedePanel` | `Ps2RedeStudioTests` |
| 50f | O cooperativo no Farol: o progresso dividido (o fusível, a manivela, os monstros, a porta, o farol aceso), quem entra divide o que tinha, os outros com o corpo do faroleiro, a música do chefe quando o cão persegue | `projects_ps2/OFarolDaIlhaCinza/scripts/jogo.lua` | `Ps2FarolCoopTests` (o roteiro no Lua do PC); o percurso do FPS do Farol com o online ligado |

**O que não está provado (e por quê):** a rede de verdade (o DHCP, o OLA pelo cabo, o custo da RPC) só no PCSX2 com a
rede ligada ou no console (DT-160); o UPnP só contra um roteador de mentira (DT-161); a CPU e a memória do IOP não se
medem de dentro do jogo (DT-162); da sala de espera, faltam o item do cartão de cada jogador e as falas gravadas da roda
(DT-163). Como o servidor é a autoridade das salas e cada PS2 roda o mundo dele, "a troca de anfitrião" é a troca do líder
da sala: a partida segue sem migrar estado.

## As regras do pedido 52 (17/10/2026, a fase 3 do pedido de 7 fases)

O usuário mandou regras a mais para o online (ver `docs/ps2/ANALISE_PEDIDO_52_SETE_FASES.md`); a decisão continua: só o
PC e a rede de casa, sem servidor público. O que entrou:

| Regra | O que foi feito | Prova |
|---|---|---|
| A rede até 384 KB do IOP | Os 5 módulos somam 184 KB fixos (lidos do .iopmod); o que alocam ao rodar, pelo maior bloco livre antes e depois | `Ps2RedePedido52Tests.ARedeCabeNos384KbDoIop`; o `REDEIOP` (com a rede ligada) |
| A CPU do IOP abaixo de 25% | Não tem como medir com o ps2sdk de dentro do jogo: só estimada (DT-162) | — |
| Reaproveitar o ps2link; carregar os IRX pelo disco ou mass:; o cabo desligado | Já era assim (os IRX vão dentro do ELF: valem do disco, do mass: e do host); o cabo, pelo link do netman 1 vez por segundo: o lobby avisa e a partida acaba sem travar | `LOBBYTEST` (o cabo que sai) |
| Nada de sendto/recvfrom soltos; um bloco de 64 bytes; 1 troca a cada 3 ou 4 quadros | O lote (`RedeLote`): um datagrama com todos os pacotes e uma leitura a cada `REDE_ENVIO` (3) quadros; o servidor junta do mesmo jeito (`--tick`) | `REDELOTE` (200 trocas em 600 quadros, o bloco alinhado); `UdpDeVerdadeRecebeEMandaJuntado` |
| 20 Hz até 4 jogadores, 15 Hz de 8 a 16; 16 a 48 KB/s | A sala tem até 4: o jogo troca a 20 Hz; o servidor aceita `--tick 15`. Numa sala de 4: ~0,7 KB/s saindo e ~1,9 KB/s chegando (bem abaixo do teto). Salas de 8 a 16 não existem (o lobby, o RP_SALA e a sala de espera são de 4) | `REDELOTE` |
| Hermite / dead reckoning entre os 3 retratos | A curva de Hermite (a velocidade pelos retratos de antes e de depois) e o andar para a frente pela velocidade quando falta o retrato | `REDECAOS`, `Ps2RedeTests` |
| O IK dos pés nos remotos | **Não feito:** os atores não têm IK (só o jogador); DT-164 | — |
| O pacote de 32 bytes, crc32, o ack com bits, UDP sem espera, sem TCP/HTTP/JSON na partida | Já era assim | `REDEPACOTE` |
| "JOGAR ONLINE / MULTIPLAYER" no menu e na pausa; o ping colorido; o REDE.CFG em mc0:/PS2ENGINE; a música do lobby em laço e o fade para a da sala | O nome no menu, o Select na pausa, o ping verde/amarelo/vermelho, o `ps2.musica_lobby` e a escolha na aba 🌐 Rede & Jogo Online (o build liga no `iniciar`) | `LOBBYTEST`, `FLUXOTEST`, `MusicaDoLobbyVaiParaOIniciarDoScript` |
| `ps1cli ps2 servidor [--porta 27200] [--max-salas 25] [--paginas 10] [--tick 20] [--upnp] [--json]`, área de interesse, compensação de 500 ms, troca de líder | Tudo isso; a porta padrão passou a 27200; o `Rebobinar` guarda 500 ms do estado de cada jogador (para conferir um acerto entre jogadores; o Farol, cooperativo, não usa) | `Ps2RedePedido52Tests`, `Ps2RedeServidorTests` |
| As áreas de teste: a rede/pacote/orçamento, o lobby de 25 salas e 10 páginas com os filtros, o caos da rede (15 a 80 ms, jitter de 15 ms, 2% de perda, reordenação, 60 fps) | `TESTE_REDE_PACOTE_E_ORCAMENTO` (REDEPACOTE, REDELOTE, REDECFG, REDEIOP), `TESTE_LOBBY_25_SALAS` (LOBBYTEST, COOPTEST), `TESTE_REDE_CAOS` (REDECAOS nos 3 perfis; o do pedido com o pior quadro medido no EE abaixo de 1 ms). As áreas antigas não mudaram de nome | o resumo do gate |

## O resto do pedido (19/10/2026, com o aval de 19/10)

O usuário deu o aval para fazer o que faltava das 3 versões do pedido, sem servidor público e sem as marcas da Sony e da
ESRB. A comparação das 3 versões com o código, item por item:

| Pedido | Situação antes | O que foi feito em 19/10 | Prova |
|---|---|---|---|
| O navegador de 25 salas em até 10 páginas, L1/R1, "Página 1 de N" | Feito em 17/10 (3 por página, só as que existem: 25 salas = 9 páginas; o servidor aceita `--paginas`) | — | `LOBBYTEST` |
| Os filtros (o líder sozinho por padrão; cheias, em jogo, esperando o Start) | Feito em 17/10 | — | `LOBBYTEST` |
| A senha de 4 botões (△ ○ ✕ □), 3 erros bloqueiam | Feito em 17/10 | — | `LOBBYTEST`, `Ps2RedeServidorTests` |
| A sala de espera 3D: os personagens, o pronto pelo Start, a roda de frases | Feito em 17/10 | — | `LOBBYTEST` |
| **O item do cartão de cada jogador** (2ª versão) | Faltava (DT-163) | O 1º item do `INVENT.BIN` do save (ou o que o Lua escolher) vai com o nome para a sala; a tela mostra `[NOME]` ou `[ITEM n xQ]`; o Lua recebe `online_item` | `LOBBYTEST`, `Ps2RedeServidorTests` |
| **As falas gravadas da roda** (2ª versão, com o `voz.c`) | Faltava (DT-163) | As 8 frases pela voz da IA local (o Kokoro) em `disco/VOZ/RODA1..8.VAG`, pela aba ou pelo `ps1cli ps2 falas-roda`; a frase que chega toca a voz do disco | `FALARODA`, `FALARODADISCO`, `Ps2RedeSalaEsperaTests` |
| A música do lobby em laço, sem corte ao trocar de página, e o fade para a da sala (3ª versão) | O mecanismo existia; faltava o autoteste `TESTE_AUDIO_LOBBY_E_LOOP_SALA` e a partida numa sala sem faixa seguia com a do lobby | A regra foi para o `online.c` (abrir, fechar, o 1º quadro da partida); na sala sem faixa, a do lobby sai com o fade | `LOBBYMUSICA` (a área `TESTE_AUDIO_LOBBY_E_LOOP_SALA`) |
| A faixa de cada sala, o som ambiente, a música de combate | Feitos (42a, 49j, 50g) | — | `MUSICAFAIXA`, `AMBJOGO`, `MUSICACOMBATE` |
| **O IK dos pés nos jogadores remotos** (o pedido 52) | Faltava (DT-164) | O IK no ator com 2 pernas (o remoto sempre; os outros com `ps2.entidade_ik`); o percurso do FPS do Farol anda com 3 remotos | `ATORIK`, o percurso do gate (`PERCURSO_REMOTOS`) |
| O servidor de 25 salas, a troca do líder, a compensação | Feitos em 17/10 | — | `Ps2RedeServidorTests`, `Ps2RedePedido52Tests` |
| O servidor público, o túnel para "todo o Brasil" | **Não entra** (decisão do usuário: só o PC e a rede de casa) | — | — |
| A tarja da Sony, o logo "PlayStation 2", o selo da ESRB | **Não entra** (marcas registradas) | — | — |
| A rede de verdade (o DHCP, o cabo, o custo da RPC) | Espera a rede do PCSX2 ou o console | — | DT-160, DT-161 |

A **DT-350** (o item do cartão em 3D) foi feita em 20/10 como opção, junto com o texto (`ITEM3DTEST`). A CPU do IOP continua só estimada (DT-162).
