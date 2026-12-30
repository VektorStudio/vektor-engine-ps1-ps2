# A próxima fila: do jogo pronto ao jogo profissional (27/10/2026)

**Situação:** as filas aprovadas foram todas feitas.

- Blocos A (luz assada) e B (texturas): feitos em 26 e 27/10.
- Itens 58 a 61 e os blocos de 23/10: feitos.

O que falta das filas antigas depende de você, ou de um aparelho que só você tem (o celular, o console, a rede de verdade).

Esta é uma proposta nova, para debater (regra 1 do `CLAUDE.md`). **Nada daqui está aprovado:** cada item espera o seu aval. O foco é o PS1, com o Hollow Creek como prova. Tudo vai para a engine, então serve também para os próximos jogos.

**Dificuldade:**

- **P:** horas.
- **M:** um dia.
- **G:** vários dias.

## Bloco C: a sensação de jogar

| Item | O que é | Já existe? | Vale a pena? | Pode quebrar? | Dificuldade e risco |
|---|---|---|---|---|---|
| **C1** Vibração do DualShock | O controle treme no tiro, no golpe recebido, no trovão e nas batidas do coração com o monstro perto | **Não.** Nada de vibração no runtime | **Sim.** É o que mais dá "peso" num terror de PS1. O controle sem motor (o digital) simplesmente não vibra | Não: é opcional e tem um item novo nas Opções | **M.** Preciso conferir se o PSn00bSDK manda os comandos do motor. **Se não mandar, peço a documentação do protocolo do controle analógico (área: controle)** e não invento os bytes |
| **C2** Trocar os botões nas Opções | O jogador escolhe os botões de cada ação | Em parte: o `controls.json` define os botões no build, e a tela de Opções não deixa trocar | **Sim.** É o padrão dos jogos profissionais e ajuda quem joga com outro controle | Pouco: a troca vai para o cartão junto das Opções. O save antigo continua abrindo | **P–M** |
| **C3** Tela de erro | Se o jogo travar no console, aparece uma tela com o lugar do erro (PC, endereço, função) em vez da tela preta | **Não.** No emulador temos o depurador; no console, nada | **Sim, para o seu teste no CD-R.** Uma foto da tela basta para eu achar o erro | Baixo: só entra quando a CPU já deu erro | **M.** A troca do vetor de exceção tem de respeitar o que o PSn00bSDK já põe lá. Provo com um erro forçado no build de teste |

## Bloco D: o som

| Item | O que é | Já existe? | Vale a pena? | Pode quebrar? | Dificuldade e risco |
|---|---|---|---|---|---|
| **D1** Música por camadas de tensão | Três camadas, calma, tensão e perseguição, que entram e saem com fusão pela distância do monstro e pelos sustos | Em parte: a música de perseguição troca de faixa quando o inimigo vê o jogador. Não há o meio-termo nem a fusão por distância | **Muito.** É o que fazia o medo em Silent Hill: o som avisa antes do monstro aparecer | Médio: mexe no `music.c` e no laço da sala. Os jogos sem camadas ficam iguais | **M.** Na SPU são 24 vozes (já medido). Com as camadas, conto as vozes no autoteste |
| **D2** O mesmo volume em tudo | O build mede o volume de cada som e de cada música e acerta as diferenças, com um relatório | Preciso conferir: há normalização no sintetizador, mas não sei se existe uma régua comum entre os sons da IA, as músicas e as vozes | **Sim.** Hoje um susto pode sair baixo e um passo alto | Baixo: só muda o volume dos arquivos | **P** |

## Bloco E: o jogo em si (design e playtest)

| Item | O que é | Já existe? | Vale a pena? | Pode quebrar? | Dificuldade e risco |
|---|---|---|---|---|---|
| **E1** Revisão de design do Hollow Creek | O documento do jogo (GDD) comparado com o jogo, item por item | Não, nesse formato | **O mais importante para "dar medo"** (o seu pedido). Mostra o que o documento pede e o jogo não tem | Não: é uma análise; as correções viram itens com aval | **P** (a análise) |
| **E2** Mapa de calor das partidas | Da fita gravada (`ps1cli fita`), uma imagem de cada sala com onde o jogador morreu, parou ou se perdeu, e o tempo em cada sala | Em parte: a fita grava e repete e faz o gráfico por quadro; não há o mapa da sala | **Sim.** É assim que os estúdios acertam a dificuldade: com partidas de outras pessoas | Não: é uma ferramenta do PC | **M** |
| **E3** Idiomas (português e inglês) | Os textos do jogo numa tabela por idioma, com a escolha nas Opções e no primeiro início | **Não.** Hoje cada texto existe numa língua só | **Sim, se for publicar:** o título já é em inglês (Hollow Creek) | Médio: todos os textos passam a vir da tabela. O autoteste confere que nenhum ficou de fora | **M–G.** A fonte do jogo precisa ter os acentos dos dois idiomas, e isso dá para conferir |

## Bloco F: a produção (entregar como estúdio)

| Item | O que é | Já existe? | Vale a pena? | Pode quebrar? | Dificuldade e risco |
|---|---|---|---|---|---|
| **F1** Versão na tela | O número da versão (por exemplo 1.0.3) e a data do build no canto da tela de início e no LEIAME | **Não** | **Sim.** Quando você testar o CD-R, sabemos qual disco era | Não | **P** |
| **F2** Relatório de entrega | Um comando que roda todos os gates do jogo, refaz os dois discos e grava uma página com o resultado | Em parte: a skill `publicar-jogo` lista a conferência, e cada número sai num gate diferente | **Sim.** É o "certificado" de cada versão. O relatório contém: o FPS por sala, a RAM, a VRAM, a memória de som, o tempo de cada troca de sala, o tamanho do disco e o hash | Não | **M** |
| **F3** Carregamento na velocidade real do CD | Medir as trocas de sala com a leitura e a busca do CD na velocidade do console, não acelerada | Preciso conferir se o gate deixa o DuckStation acelerar o CD | **Sim.** Uma carga que leva 1 s no emulador pode levar 4 s no console | Não | **P** |

## Andamento (27/10)

**Aval:** toda a fila, na ordem sugerida; depois dela, os itens G1 a G10.

| Item | Situação |
|---|---|
| E1 | Feito: a revisão em [jogos/VALE_DO_ESPINHO_REVISAO_E1.md](jogos/VALE_DO_ESPINHO_REVISAO_E1.md); as áreas abertas do Hollow Creek (o pedido do usuário) e o Otis que percebe a lanterna |
| C3 | Feito: `crash.c` e o gate `erro` |
| F1 | Feito: a versão na tela, no TTY e em `output/VERSAO.txt` |
| D1 | Feito: a camada de tensão (o laço TENSAO), `TENSIONTEST` |
| C1 | **Parado: espera a decisão do usuário.** O protocolo está no exemplo do PSn00bSDK (MPL), mas precisa trocar o leitor de controle da BIOS por um próprio (antes recusado, `CONTROLES_DO_JOGO.md`), e esse leitor divide a porta com o cartão de memória |
| D2 | Feito: a régua comum dos sons (RMS com portão, −16 dB, pico até −1 dB) |
| F3 | Feito: o gate força o CD sem aceleração |
| E2 | Feito: o mapa de calor no diário (versão 2) e o `--mapa` do leitor |
| C2 | Feito: o item BOTOES nas Opções e o `REMAPTEST` |
| F2 | Feito: `tools/relatorio_entrega.py` |
| E3 | A fazer |
| G1 a G10 | A fazer, na ordem G3, G4, G5, G1, G2, G7, G6, G9, G8, G10 |

## Ordem sugerida

1. **E1:** primeiro o que falta para dar medo.
2. **C3 e F1:** úteis já no seu teste do CD-R.
3. **D1:** o medo pelo som.
4. **C1:** a vibração.
5. **D2.**
6. **F3.**
7. **E2:** precisa de partidas gravadas.
8. **C2.**
9. **F2.**
10. **E3.**

Cada item com gate e commit, como sempre.

## O que depende de você

1. **Gravar o CD-R do Hollow Creek e testar no PS1.**
   - O arquivo: `projects/ValeDoEspinho/output/game.cue`.
   - Grave na velocidade mais baixa. O console precisa ser desbloqueado.
   - É o único teste que o emulador não substitui. Anote se travou, se o som falhou e se ficou lento, e em que sala.
2. **Dar o aval desta fila:** o que entra, o que sai e em que ordem.
3. **Pôr outras pessoas para jogar.** Duas ou três, gravando a partida (a fita), para o E2 ter dados.
4. **Decisões antigas que continuam com você:**
   - a licença do projeto (o projeto não tem LICENSE);
   - a seção 8 do ecossistema de captura;
   - o pedido de acesso ao SAM 3D Body no Hugging Face (DT-135).
5. **Testes com aparelhos seus (PS2 e captura):**
   - o app no celular (DT-134, DT-227, DT-390);
   - o online pela rede de verdade (DT-160);
   - o PS2 de verdade (DT-94).
