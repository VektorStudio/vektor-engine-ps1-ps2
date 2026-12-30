# Jogo de sobrevivência zumbi para PS2: a estrutura (proposta, 27/11/2026)

**Estado:** proposta para o usuário aprovar. Nenhum código escrito. O nome do jogo é provisório (**"Zona Fria"**); o
usuário escolhe o definitivo.

**Duas travas do repositório que valem para este jogo:**

- **A fila ativa (regra 21):** até 30/11/2026 só anda a fila da Engine 1.0. O jogo entra nos **congelados**; começa
  quando o usuário mandar furar a fila ou depois de 30/11.
- **O Reversa (`<USER_HOME>\CLAUDE.md`):** sem `.reversa/reversa-config.json`, o agente só escreve nas pastas do
  Reversa. Por isso esta proposta está em `_reversa_sdd/`. Para criar `projects_ps2/ZonaFria/`, o usuário precisa
  criar o arquivo com `allowLegacyEdits: true` e `allowedPaths` (por exemplo `["projects_ps2/ZonaFria/**",
  "biblioteca_conceitos/zonafria/**"]`).

## 1. A ideia

Sobrevivência zumbi em 3D, câmera de terceira pessoa por cima do ombro, numa cidadezinha americana do interior depois
do surto. A inspiração é o gênero de *Project Zomboid* (saquear, se esconder do barulho, gerenciar a mochila, durar
mais um dia), **reduzido ao essencial e sem copiar nada dele**: sem fome, sede, sono, doenças, construção nem
habilidades. Fica: **armas, munição, kit de primeiros socorros, mapa, itens, inventário e trocar a arma pela da mochila.**

- **O laço do jogo:** recebe a missão → sai do abrigo → atravessa a cidade (barulho atrai zumbis) → saqueia → cumpre o
  objetivo → volta ao abrigo antes de escurecer → salva.
- **Duração:** de 1,5 a 3 horas, em 10 missões (seção 6).
- **Tom:** sério e tenso, nada de herói invencível. A munição é pouca; correr costuma ser melhor que lutar.

## 2. O mapa: reaproveitar a cidade que já existe

O "mapa já feito" é a cidade do **Ponto Morto** (`projects_ps2/PontoMorto`), que já é do usuário e já roda no console:
7 áreas da Apalaches de 1998, peças de `tools/gerar_cenario.py` e `tools/gerar_props.py`, colisão, portas e a luz
assada. O Zona Fria reaproveita **o kit e o desenho das salas**, não a história.

| Sala | Vem de | O que vira no Zona Fria |
|---|---|---|
| `abrigo` | **nova** (kit do Diner) | A casa barricada: o baú, a cama (salvar), o rádio (missões), o mapa na parede |
| `posto` | Ponto Morto `posto` | O posto de gasolina: combustível, a oficina, a saída da cidade (final) |
| `praca` | Ponto Morto `praca` | A praça e a igreja: um bando grande; o sino atrai os zumbis |
| `rua_sul` | Ponto Morto `rua_sul` | A Main Street Sul: lojas para saquear |
| `rua_norte` | Ponto Morto `rua_norte` | A Main Street Norte: casas de madeira |
| `becos` | Ponto Morto `becos` | Os becos: o atalho perigoso |
| `diner` | Ponto Morto `diner` | O Diner por dentro: comida, um sobrevivente |
| `farmacia` | **nova** (kit das lojas) | Kits de primeiros socorros e remédios |
| `delegacia` | **nova** (kit das lojas) | O arsenal: a espingarda e a munição (missão 6) |
| `mercado` | **nova** (kit das lojas) | O mercado grande: o saque maior, a horda dentro |

**Mudanças no mapa que o gênero pede:** as salas de fora ganham `terreno` e relevo (regra 19) e o céu (`ps2.ceu`);
a escuridão do Ponto Morto (10–30 m) abre de dia para 40–60 m (tem de caber no FPS, regra 5); as portas trancadas
do Ponto Morto viram portas que se abrem com a missão. As 3 salas novas seguem as medidas de `MAPA_DO_JOGO.md`
(cada sala longe das outras no mundo: x = 1400, 1600, 1800, 2000).

**A filosofia visual:** pode herdar a do Ponto Morto (a luz de sódio, o chão molhado, a paleta) com o dia nublado
acrescentado. O usuário decide se herda ou se o jogo tem a sua (`FILOSOFIA_DO_JOGO.md` próprio, regra 10).

## 3. O que a engine já faz e o que falta

**Já existe (`engines/ps2/modelo3d/src/script.c`), e o jogo usa direto:**

| Sistema do jogo | Função da engine |
|---|---|
| Zumbis | `ps2.entidade("mob", ...)`, `ps2.entidade_config(n, { visao, alcance, velocidade, hp, recarga })`, `ps2.patrulha` |
| Hordas e reaparecer | `ps2.spawn("mob", x, y, z, { maximo, total, gatilho = "perto"/"onda", renascer })` |
| Tiro na cabeça | `ps2.hitbox(n, "cabeca", ..., mult)` + `ps2.acertar(x, y, z, raio, dano)` + `ps2.mira()` |
| Mirar | `ps2.mirar(true)` (o corpo trava para a mira) |
| Barulho atrai | `ps2.ouvir(x, z, raio)` + `ps2.visao_paredes(true)` |
| Vida e cura | `ps2.dano`, `ps2.curar`, `ps2.vida_hud("ecg", ...)`, `ps2.dano_pendente` |
| Correr e cansar | `ps2.folego(segundos)`, `ps2.folego_valor()` |
| Música de perigo | `ps2.tensao(metros)` + `ps2.musica_combate(faixa)` |
| Inventário (quantidades) | `ps2.inventario_adicionar/remover/qtd`, `ps2.inventario_salvar/carregar` |
| Item girando na pausa | `ps2.pausa_item(n)` |
| Clima | `ps2.clima("chuva"/"neve"/"nada", intensidade, vento)`, `ps2.neblina`, `ps2.relampago` |
| Noite | `ps2.lanterna(...)`, `ps2.luz_ambiente`, `ps2.ceu` |
| Salvar | `ps2.salvar(texto)` / `ps2.carregar()` (até 16 KB no cartão) |
| Mapa e diário | `ps2.caderno_mapa`, `ps2.diario`, `ps2.nota` |
| Esconder | `ps2.esconder`, `ps2.escondido` |

**Falta (cada um passa pelo debate da regra 1 antes):**

| # | O que falta | Onde | Tamanho | Observação |
|---|---|---|---|---|
| F1 | **A arma na mão** (presa ao osso da mão, abaixada/pronta) | engine | M | É o item **PA3** da fila ativa: o jogo depende dele |
| F2 | O clipe de tiro, recarregar e trocar arma | Studio (clipes comuns) | M | Clipes do próprio personagem, sem função nova |
| F3 | A mochila com espaços e o "guardar/pegar arma" | script Lua | M | Por cima do `ps2.inventario` (seção 5) |
| F4 | O tiro: raio da mira até o primeiro acerto | script Lua | P | `ps2.acertar` em passos ao longo da linha da câmera, limitado ao alcance da arma |
| F5 | O ciclo dia/noite em tempo de jogo | script Lua | P | `ps2.relogio` + troca de `luz_ambiente`, `neblina` e céu por faixa de hora |
| F6 | O limite de zumbis vivos | conferir | — | Entidades vão até 64 e spawns até 32; o FPS (58 fps, regra 5) deve limitar a uns 12–16 vivos por sala. Medir no `PERCURSO` |
| F7 | O tamanho do script | ferramenta | P | O script tem 64 KB; usar o `montar_scripts.py` do MeshDepth (fontes comentados → `scripts/` enxuto) |

## 4. Os controles (DualShock 2)

| Botão | Ação |
|---|---|
| Analógico esquerdo | Andar (empurrar tudo = trotar) |
| L3 ou R2 segurado | Correr (gasta fôlego, faz barulho) |
| L1 segurado | Mirar (câmera aproxima, corpo trava) |
| R1 (mirando) | Atirar / golpear |
| Quadrado | Recarregar |
| X | Pegar item, abrir porta, falar |
| Círculo | Agachar (menos barulho, anda devagar) |
| Triângulo | Abrir a mochila |
| Direcional ← → | Trocar entre a arma da mão e a do coldre |
| Direcional ↑ | Usar o kit de primeiros socorros |
| Direcional ↓ | Ligar/desligar a lanterna |
| Select | O mapa |
| Start | A pausa (o item na mão gira na tela) |

## 5. O inventário

**Três lugares, simples:**

1. **A mão:** 1 arma (a que atira).
2. **O coldre / costas:** 1 arma pronta para trocar (←/→, 1 segundo de animação: o jogador fica exposto).
3. **A mochila:** 12 espaços. Munição e consumíveis empilham; cada arma ocupa 1 espaço (a espingarda e o rifle, 2).

**Guardar e pegar arma na mochila:** na tela da mochila, escolher uma arma e apertar X → ela vai para a mão e a da mão
vai para a mochila (se não houver espaço, cai no chão). O jogo **não pausa** com a mochila aberta: abrir no meio dos
zumbis é risco, e esse é o ponto.

**O baú do abrigo:** 40 espaços, só no abrigo. O que não cabe na mochila fica lá.

**Como guardar no script (F3):** uma tabela Lua `mochila = { {id, qtd}, ... }` com 12 posições, `mao` e `coldre`. O
`ps2.inventario` guarda as quantidades totais (para o HUD e a pausa); o save grava as três partes num texto com o
`ps2.salvar` (o formato `número:quantidade` que o manual já cita).

### Os itens

| Id | Item | Tipo | Empilha | Efeito |
|---|---|---|---|---|
| 1 | Taco de beisebol | arma corpo a corpo | — | Dano 25, silencioso, gasta fôlego |
| 2 | Machado | arma corpo a corpo | — | Dano 45, lento, abre portas trancadas |
| 3 | Pistola 9 mm | arma de fogo | — | 15 tiros, dano 35, barulho médio (raio 20 m) |
| 4 | Revólver .38 | arma de fogo | — | 6 tiros, dano 55, barulho médio |
| 5 | Espingarda | arma de fogo (2 espaços) | — | 6 cartuchos, dano 90 em cone curto, barulho alto (35 m) |
| 6 | Rifle de caça | arma de fogo (2 espaços) | — | 5 tiros, dano 120, longe, barulho muito alto (50 m) |
| 10 | Munição 9 mm | munição | 60 | — |
| 11 | Munição .38 | munição | 36 | — |
| 12 | Cartucho calibre 12 | munição | 24 | — |
| 13 | Munição de rifle | munição | 20 | — |
| 20 | Atadura | cura | 5 | +20 de vida, 2 s, para o sangramento |
| 21 | Kit de primeiros socorros | cura | 3 | +70 de vida, 5 s parado |
| 22 | Analgésico | cura | 5 | Tira o tremor da mira por 60 s |
| 30 | Lanterna e pilha | utilidade | 4 | A pilha dura 10 min de jogo |
| 31 | Garrafa vazia | utilidade | 4 | Jogar: faz barulho longe e puxa os zumbis |
| 32 | Mapa de uma área | utilidade | — | Revela a sala no mapa (Select) |
| 40+ | Itens de missão | missão | — | Chave da delegacia, peça do rádio, galão, remédio do sobrevivente |

**Os números são o ponto de partida**, para acertar no teste.

## 6. As missões

Cada missão vem pelo **rádio do abrigo**, fica no diário (`ps2.diario`) e marca o alvo no mapa. As marcas
(`ps2.marca`) guardam o avanço.

| # | Missão | Sala | Objetivo | Recompensa / o que abre |
|---|---|---|---|---|
| 1 | **Primeiro dia** | abrigo → rua_norte | Achar o taco e 3 ataduras nas casas vizinhas | O tutorial: andar, pegar, mochila, golpear |
| 2 | **Silêncio** | rua_sul | Chegar à loja de ferragens agachado sem atrair o bando | O machado |
| 3 | **Remédio** | farmacia | Trazer 2 kits de primeiros socorros | O rádio pede o Diner |
| 4 | **O sobrevivente** | diner | Achar o homem preso e levar o remédio | Ele entrega a pistola e a chave da delegacia |
| 5 | **Mapa da cidade** | becos | Pegar o mapa no carro de polícia batido | Todas as salas no mapa |
| 6 | **O arsenal** | delegacia | Abrir o arsenal e sair com a espingarda | A espingarda e munição |
| 7 | **O sino** | praca | Tocar o sino da igreja para puxar a horda para longe do mercado | O mercado com menos zumbis |
| 8 | **Mantimentos** | mercado | Saquear 5 itens de missão e sair antes da onda | O baú cheio; o rifle |
| 9 | **A noite mais longa** | abrigo | Defender o abrigo por 3 ondas (`gatilho = "onda"`) | O rádio pega o sinal da evacuação |
| 10 | **Saída** | posto | Encher o galão, ligar a caminhonete e sair da cidade | O final e os créditos |

**Morte:** volta ao último save (a cama do abrigo); a mochila volta como estava no save.

## 7. O mundo vivo

- **Dia e noite (F5):** um dia de jogo dura 24 minutos. De dia os zumbis andam devagar e enxergam 12 m; de noite
  correm um pouco mais e enxergam 6 m, mas ouvem de mais longe. A lanterna ajuda e denuncia.
- **O clima:** sorteado por dia: nublado, chuva fraca, chuva forte com relâmpago (a chuva abafa o barulho do jogador,
  `ouvir` com raio menor) ou neblina.
- **O barulho:** cada ação tem um raio (andar 3 m, correr 8 m, golpe 5 m, tiro 20–50 m, garrafa 15 m onde cai). O
  script chama `ps2.ouvir` com esse raio e os zumbis em volta vão até o ponto.
- **Os zumbis:** 3 tipos, só com a configuração (`entidade_config`): o **andarilho** (lento, hp 60), o **corredor**
  (rápido, hp 40, só de noite) e o **pesado** (lento, hp 200, só na delegacia e no mercado). Tiro na cabeça vale 3×.

## 8. Os assets (o usuário e o agente produzem; nada copiado)

Todo asset segue as regras 6, 7, 10, 11, 13, 14 e 15 do `CLAUDE.md`.

| Grupo | Quantos | Como |
|---|---|---|
| O sobrevivente (jogador) | 1, peça por peça | Imagem pelo ChatGPT na pose do rig (regras 13 e 15), modelo no Blender, rig do Claude |
| Os zumbis | 3 corpos + 4 variações de paleta (`ps2.entidade_paleta`) | Igual ao jogador; as roupas rasgadas como peças próprias |
| O sobrevivente do Diner | 1 | Igual ao jogador |
| As armas | 6 | Hard surface no Blender, 300–800 triângulos, textura 64×64 ou 128×128 |
| Os itens do chão | 14 | Props pequenos, 50–300 triângulos |
| As salas novas | 4 | O kit do Ponto Morto + props novos |
| As animações | ~22 clipes | Parado (2), andar, trotar, correr, agachar, mirar (2 armas), atirar (pistola, espingarda, rifle), golpe (2), recarregar (3), trocar arma, curar, levar dano, morrer; zumbi: andar, correr, atacar, morrer |
| O som | ~40 sons + 4 músicas | Passos por chão, tiros, gemidos, chuva, a música de tensão e a do abrigo |

## 9. O projeto no disco (quando o usuário liberar)

```
projects_ps2/ZonaFria/
├── FILOSOFIA_DO_JOGO.md      a lei do jogo (regra 10)
├── MAPA_DO_JOGO.md           as salas, itens, missões e quem gera cada arquivo (regra 8)
├── ps2projeto.json           copiado do PontoMorto e ajustado
├── Makefile, linkfile        do PontoMorto
├── fonte/                    o Lua comentado, escrito à mão
│   ├── jogo.lua              a ligação com a engine, o PERCURSO (regra 5), as salas
│   ├── itens.lua             a tabela da seção 5
│   ├── mochila.lua           mão, coldre, mochila e baú (F3)
│   ├── armas.lua             tiro, recarga, barulho (F4)
│   ├── zumbis.lua            os 3 tipos, os spawns por sala, o barulho
│   ├── missoes.lua           as 10 missões e as marcas
│   ├── mundo.lua             o dia e a noite, o clima (F5)
│   ├── hud.lua               vida, munição, arma na mão, a tela da mochila
│   └── salvar.lua            o texto do save
├── scripts/jogo.lua          GERADO por tools/montar_scripts.py (64 KB, F7)
├── tools/                    gerar_cenario.py e gerar_props.py vindos do PontoMorto
├── assets/                   atores, personagem, sons, musica, telas
└── teste/                    os testes Lua no PC (mochila, missões, dano)
```

## 10. A ordem de trabalho

| Fase | O que | Prova (regra 2) | Tamanho |
|---|---|---|---|
| 0 | O usuário: o nome, a filosofia (herdar ou nova), liberar as pastas no `reversa-config.json`, furar a fila ou esperar 30/11 | — | — |
| 1 | O projeto copiado do PontoMorto com as 7 salas, sem a história; o jogador anda pela cidade | Gate PS2 + FPS no `PERCURSO` | P |
| 2 | A mochila, os itens no chão, pegar, o baú e o save (F3) | Testes Lua no PC + emulador | M |
| 3 | Os zumbis: os 3 tipos, os spawns, o barulho | Gate + FPS com 16 zumbis | M |
| 4 | O combate: corpo a corpo, o tiro, a recarga, a troca (depende do PA3, F1, F2, F4) | Emulador + FPS | G |
| 5 | A cura, a vida no HUD, a morte e voltar ao save | Testes Lua + emulador | P |
| 6 | O dia e a noite, o clima (F5) | FPS na chuva forte de noite | P |
| 7 | As 4 salas novas | Gate + relevo (regra 19) | M |
| 8 | As 10 missões, o diário, o mapa, o final | O percurso inteiro no emulador | G |
| 9 | Os assets definitivos (a seção 8) no lugar dos provisórios | Fotos como o usuário vê (regra 20) | G |
| 10 | A ISO de entrega (regra 27) e o teste no SCPH-90006 | "Testado no console" só depois de rodar nele | P |

As fases 1 a 8 andam com caixas e modelos provisórios; a arte entra na 9 sem travar o jogo.
