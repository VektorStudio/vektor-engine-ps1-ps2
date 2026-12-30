# Os parâmetros do jogo (22/11/2026, bloco CP da fila)

O pedido do usuário: duas abas de parâmetros no Studio, uma **por sala/arena/mapa** e outra **do jogo inteiro**
(global), em tabela editável, gravadas no disco do jogo e mudáveis sem recompilar. Aqui fica a lista de tudo o que dá
para parametrizar, agrupada. É a lista de partida do bloco CP (`docs/FILA_MEGAPROMPT_2026-11-10.md`, seção 3); nada
dela está implementado como tabela ainda.

## Como ler

- **Onde:** `S` = vale por sala (a sala sobrepõe o global), `G` = só global, `S/G` = o global é o padrão e a sala pode
  trocar.
- **Hoje:** o que já existe, conferido em 22/11 nos arquivos citados. "Constante" = número fixo no código C (muda só
  recompilando). "Lua" = existe como chamada no `jogo.lua` do PS2, não numa tabela. "—" = não existe.
- **PS1:** todo número vira ponto fixo no disco (1 m = 1024 unidades, ângulo em 4096 por volta, tempo em quadros de
  30 fps ou em ms inteiros). Nada de `float` no console.
- **PS2:** `float` normal; a tabela é lida do disco/pacote.
- As faixas (mínimo e máximo) de cada número entram na tabela no CP1; o Studio recusa o valor fora da faixa.

## 1. Física

| Parâmetro | Onde | Hoje (PS1) | Hoje (PS2) |
|---|---|---|---|
| Gravidade | S/G | constante (`GRAVITY` em `collision.h`) | — (partículas: `ps2.particulas_gravidade`) |
| Velocidade máxima de queda | S/G | constante | — |
| Atrito do chão (por tipo de superfície) | S | `surface` no `rooms.json` (o tipo, para som/passo) | `ps2.corpo_material` (por corpo) |
| Quique (restituição) | S/G | — | `ps2.corpo_material` (por corpo) |
| Massa dos corpos (por tipo de objeto) | G | — | corpos do `fisica.c` (por chamada) |
| Empuxo e arrasto na água | S | — | `ps2.agua`, `ps2.boia` (por chamada) |
| Vento (direção, força, rajada) | S | — | `ps2.clima` (vento x/z) |
| Altura máxima do degrau | S/G | constante | Lua (`ps2.degrau`) |
| Inclinação máxima que se sobe | S/G | constante (regra 19: 24°) | — |
| Empurrão das colisões, raio da cápsula do jogador | G | constante | — |
| Iterações da física por quadro | G | — | constante |
| Dano de queda (altura e quanto) | S/G | — | — |

## 2. Jogador

| Parâmetro | Onde | Hoje (PS1) | Hoje (PS2) |
|---|---|---|---|
| Velocidade de andar, correr, agachado, de costas | S/G | constante | Lua (`ps2.velocidade`) |
| Aceleração e freada (inércia) | G | constante | — |
| Velocidade de giro (tanque e analógico) | G | constante | — |
| Pulo (altura, controle no ar) | S/G | — | — |
| Vida máxima, vida inicial, regeneração | G | constante | Lua (`ps2.vida_hud`, `ps2.curar`) |
| Fôlego (duração da corrida, volta) | G | — | Lua (`ps2.folego`) |
| Veneno (dano por segundo, duração) | G | — | Lua (`ps2.envenenar`) |
| Tempo de invencibilidade depois do golpe | G | constante | — |
| Empurrão ao levar golpe, tempo atordoado | G | constante | — |
| Mancar com pouca vida (abaixo de quanto, quanto mais lento) | G | — | — |
| Lanterna: alcance, abertura, bateria | S/G | `flashlightEnabled` no `game_flow.json` (liga/desliga); alcance constante | Lua (`ps2.lanterna`) |

## 3. Câmera

| Parâmetro | Onde | Hoje (PS1) | Hoje (PS2) |
|---|---|---|---|
| Modo (fixa, trilho, atrás, alta 3/4) | S | por sala no Studio | Lua (`ps2.camera_modo`, `camera_fixa`, `camera_trilho`) |
| Distância, altura, campo de visão | S/G | constante/Studio | Lua |
| Suavidade (atraso ao seguir) | S/G | constante | Lua (`ps2.camera_suave`) |
| Desvio da parede | G | — | Lua (`ps2.camera_parede`) |
| Tremor (força, duração) | G | — | Lua (`ps2.tremor`) |
| Plano de corte perto e longe | S | `fogFar` limita | — |

## 4. Controles

| Parâmetro | Onde | Hoje (PS1) | Hoje (PS2) |
|---|---|---|---|
| Botões de cada ação | G | `controls.json` (`bindings`) | Lua (`ps2.trocar_botao`, `botoes_padrao`) |
| Analógico ligado, zona morta, curva | G | `controls.json` (`analog`) | Lua (`ps2.analogico`) |
| Atirar só mirando | G | `controls.json` (`fireNeedsAim`) | — |
| Inverter o eixo, sensibilidade da mira | G | — | — |
| Vibração (liga, força) | G | — | Lua (`ps2.vibrar`) |
| Tanque ou relativo à câmera | G | constante | — |

## 5. IA (o comum a todo inimigo, NPC e adversário)

| Parâmetro | Onde | Hoje (PS1) | Hoje (PS2) |
|---|---|---|---|
| Distância da visão, ângulo do cone, ver no escuro | S/G | programa `.ps1ia` por personagem | Lua (`ps2.entidade_config`: `visao`; `ps2.visao_paredes`) |
| Audição (raio por tipo de som: passo, correr, tiro, porta) | S/G | `.ps1ia` | Lua (`ps2.ouvir`) |
| Tempo de reação (ver → agir) | G | `.ps1ia` | — |
| Quanto tempo lembra do jogador, raio da busca | G | `.ps1ia` | — |
| Agressividade, coragem (quando foge), vida para fugir | G | `.ps1ia` | — |
| Distância de ataque, de perseguição, de desistir | S/G | `.ps1ia` | Lua (`alcance`) |
| Velocidade de patrulha e de perseguição | G | `.ps1ia` | Lua (`velocidade`) |
| Rota da patrulha | S | `.ps1ia` / sala | Lua (`ps2.patrulha`) |
| Ritmo da IA pela distância (LOD da lógica) | G | constante (`game_combat.c`) | constante (U1 na fila) |
| Quantos atacam ao mesmo tempo | S/G | — | — |
| Espalhar e cercar (grupo) | G | — | — |

## 6. Inimigos, NPCs e adversários (por tipo)

Cada tipo (o cão, o zumbi lento, o chefe, o NPC que segue, o adversário de luta) é uma linha com: vida, dano de cada
golpe, recarga entre golpes, velocidade, raio da colisão, hitboxes, o perfil da IA (seção 5), o que deixa ao morrer
(item, chance), o som de cada estado, o clipe de cada estado, se nasce de novo (tempo) e a música de combate.

| Onde | Hoje (PS1) | Hoje (PS2) |
|---|---|---|
| G (o tipo); S (quantos, onde, nascer de novo) | personagens no Studio + `.ps1ia`; vida/dano espalhados em constantes e no Core | Lua (`ps2.entidade`, `entidade_config` com `hp`/`recarga`, `ps2.hitbox`, `ps2.spawn`) |

## 7. Veículos (por tipo; o bloco MV e o KC1)

Massa, centro de massa, potência do motor, marchas e relações, velocidade máxima, aceleração, freio, freio de mão,
direção (ângulo, velocidade de girar), mola e amortecedor de cada roda, atrito do pneu por superfície, derrapagem,
resistência a capotar, dano pela batida, consumo. **Onde:** G (o tipo); S (o atrito da pista, o limite de velocidade da
rua). **Hoje:** — nos dois (o EF54 e o MV1 estão na fila).

## 8. Combate e dano

| Parâmetro | Onde | Hoje |
|---|---|---|
| Multiplicador por parte do corpo (cabeça, tronco, pernas) | G | PS2: `ps2.hitbox(..., mult)`; PS1: — |
| Crítico (chance, multiplicador) | G | — |
| Defesa, bloqueio, contra-ataque (janelas em quadros) | G | — (o parry do Mesh Depth é do jogo) |
| Atordoar, derrubar (limiares) | G | — |
| Fogo amigo | G | — |
| Dano do ambiente (fogo, queda, água funda) | S | PS1: `hazards` no `rooms.json`; PS2: Lua (`ps2.zona_perigo`) |

## 9. Armas e projéteis (por arma)

Dano, cadência, munição por pente, recarga, alcance, espalhamento, recuo, velocidade do projétil, gravidade do
projétil, ricochete, perfuração, o som e o clarão do tiro, o tempo de mirar. **Onde:** G. **Hoje:** PS1: o bloco V
(física de tiro) na fila, números em constantes; PS2: — (por chamada no jogo).

## 10. Itens e inventário

Espaços do inventário, quanto cada item empilha, cura de cada item, munição de cada caixa, o que cada chave abre, itens
que nascem de novo, peso. **Onde:** G (o item); S (onde está, quantos). **Hoje:** PS1: itens no Studio e no roteiro;
PS2: Lua (`ps2.inventario_*`).

## 11. Som

| Parâmetro | Onde | Hoje (PS1) | Hoje (PS2) |
|---|---|---|---|
| Volume da música, dos efeitos, das vozes | G (o jogador muda nas Opções) | Opções (volumes) | Lua (`ps2.opcoes`) |
| Mono ou estéreo | G | Opções (mono) | — |
| Eco da sala (tipo, força) | S | `reverbMode`, `reverbManual` no `rooms.json` | Lua (`ps2.reverb`, `ps2.eco`) |
| Som ambiente da sala | S | `ambientSfxId` | Lua (`ps2.ambiente`, `ambiente_ponto`) |
| Música da sala | S | `cddaTrack` | Lua (`ps2.musica`) |
| Distância em que o som some, curva da queda | S/G | constante | constante (`som3d.c`) |
| Abafado atrás da parede | G | constante (DT-181) | — |
| Tensão da música (limiares) | G | constante (D1) | Lua (`ps2.tensao`) |
| Volume dos passos por superfície | S | constante | — |

## 12. Luz e neblina

| Parâmetro | Onde | Hoje (PS1) | Hoje (PS2) |
|---|---|---|---|
| Neblina perto e longe, cor | S | `fogNear`, `fogFar`, `fogImage` | Lua (`ps2.neblina`) |
| Luz da sala (ambiente, direção, cor) | S | `light`, `luzExtraMax` | Lua (`ps2.luz`, `luz_ambiente`, `luz_assada`) |
| Atmosfera (o pacote pronto) | S | `atmosphere` | — |
| Brilho, gama | G (Opções) | Opções (brilho) | Lua (`ps2.brilho`, `gradacao`) |
| Grão, vinheta, bloom | S/G | — | Lua (`ps2.grao`, `vinheta`, `bloom`) |

## 13. Clima e tempo do dia

Chuva, neve, nada; intensidade; vento; relâmpago (frequência); poças; a hora do dia, a velocidade do relógio do jogo,
a cor do céu por hora. **Onde:** S (o clima da sala) e G (o relógio). **Hoje:** PS1: o item 61 (clima) por sala no
Studio; PS2: Lua (`ps2.clima`, `ps2.relampagos`, `ps2.poca`, `ps2.ceu`). Relógio do jogo: — nos dois (e nunca o do
console, regra 24).

## 14. População (trânsito e pedestres; o bloco MV)

Carros e pessoas por zona e por hora, raio em que nascem e somem, velocidade por rua, tempo do semáforo, reação ao
perigo, densidade máxima pelo orçamento. **Onde:** S (a zona) e G (os limites). **Hoje:** — (MV3 a MV7 na fila;
`personagensNaTela` no `ps2projeto.json` do Mesh Depth é o limite de quem se desenha).

## 15. Dificuldade

Multiplicador do dano levado e do dado, da vida dos inimigos, da munição e das curas achadas, da visão/audição da IA,
dos saves permitidos. **Onde:** G, com uma coluna por nível (fácil, normal, difícil). **Hoje:** PS1: a opção existe
(`OPT_ITEM_DIFICULDADE` em `options.h`), os efeitos estão no código; PS2: —.

## 16. Save

Onde se salva (ponto fixo ou qualquer lugar), quantas vagas, salvar automático na troca de sala, gastar item para
salvar. **Onde:** G e S (a sala que tem o ponto). **Hoje:** PS1: o cartão de memória (`memcard.c`) e o ponto pelo
roteiro; PS2: Lua (`ps2.salvar`).

## 17. Interface e HUD

O estilo da barra de vida (um só por jogo), o que aparece na tela, a fonte, o idioma, legendas (liga, tamanho), o mapa
da pausa, o tempo da mensagem. **Onde:** G. **Hoje:** PS1: `hud.json` (`style`), `fonts.json`, `traducao_en.json`;
PS2: `fonte`, `fonteTamanho`, `menu` no `ps2projeto.json` e Lua (`ps2.idioma`, `ps2.legenda`).

## 18. Desempenho

| Parâmetro | Onde | Hoje (PS1) | Hoje (PS2) |
|---|---|---|---|
| FPS alvo | G | `framesPerSecond` no `game_flow.json` (regra 16) | 60 (regra 5); `queda30` no `ps2projeto.json` |
| Distância de desenho, distância da textura | S | `fogFar`, `texFar` | `recorte` |
| Raio de carga das salas vizinhas | S | `loadRadius` | `pacoteSalaKb`, `vramSalaKb` (HE2) |
| Níveis de detalhe (LOD) e distâncias | S/G | constante | constante |
| Quantos personagens na tela | S/G | constante | `personagensNaTela` |
| Orçamento do quadro (linhas, ms do EE), RAM da sala | S/G | `estimatedRamBytes` por sala; `orcamento_medido.json` | `modelosMax` |
| Oclusão | S | — | `oclusao` |
| Terreno (tamanho, lado, altura) | S | `terreno` (regra 19) | `terrenoTamanho`, `terrenoLado`, `terrenoAltura` |

## 19. Depuração (só nos builds de teste)

FPS na tela, caixas de colisão, cone da visão da IA, raio da audição, a rota da patrulha, o grafo das ruas, os
contadores de RAM e de VRAM, câmera livre, invencível, pular sala. **Onde:** G. **Hoje:** PS1: o FPS e o gate de sala;
PS2: Lua (`ps2.fps_mostrar`, `ps2.depurar`, `ps2.contadores`, `ps2.inspetor_vram`).

## O que já existe e o que falta, em resumo

- **Já tabelado (arquivos do projeto):** a sala do PS1 (`rooms.json`: neblina, luz, eco, música, som ambiente, raio de
  carga, superfície, perigos, terreno), o fluxo (`game_flow.json`), os controles (`controls.json`), o HUD e as fontes,
  e o `ps2projeto.json` (vídeo, recorte, oclusão, terreno, limites de memória).
- **Existe, mas espalhado:** no PS2 quase tudo é chamada no `jogo.lua` (não tabela); no PS1 a IA está nos programas
  `.ps1ia` e a física e o jogador em constantes do C.
- **Falta:** a tabela global e a de sala com todos os grupos acima, as faixas, a sobreposição sala → global, as duas
  abas e a leitura no boot e na troca de sala nas duas engines (CP1 a CP3).
