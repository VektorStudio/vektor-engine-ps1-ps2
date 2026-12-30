# Vektor Engine — Manual de Hardware (PlayStation 1)

Este manual explica **como o PlayStation 1 funciona por dentro**, quais são os limites físicos de cada chip (CPU, GTE, GPU, VRAM, SPU, CD-ROM e Memory Card), **por que a Vektor Engine exige formatos e orçamentos específicos** para o seu jogo rodar liso a 30 ou 60 FPS no console real e **onde medir cada recurso dentro do Studio**.

> Todos os números técnicos citados neste manual vêm das especificações abertas do console (psx-spx) e dos autotestes reais executados pela Vektor Engine em emulador (`DuckStation`) e console (`SCPH-90006` no modo PS1). O que não foi medido aparece explicitado como regra ou referência externa.

![Especificações físicas do hardware PS1 na aba Hardware PS1 da engine](imagens/ps1_config_hardware_ps1.png)

---

## 1. Visão geral da arquitetura MIPS R3000A

O PlayStation 1 não é um PC pequeno nem possui acelerador gráfico moderno programável (shaders, Z-Buffer ou ponto flutuante em hardware). Tudo no jogo — desde a movimentação do jogador até a transformação de vértices 3D — obedece à cooperação entre cinco blocos principais ligados ao barramento central:

| Componente | Frequência / Capacidade | Função principal no jogo | Quem valida na engine |
|---|---|---|---|
| **CPU MIPS R3000A** | **33,8688 MHz** (32-bit RISC, **sem FPU**) | Lógica do jogo, física Q12, IA, carregamento, envio de primitivas na OT | `ps1_profiler.h` (Timer 1 em Hblank), `RASTERTEST` |
| **Memória Cache & Scratchpad** | **4 KB** I-Cache + **1 KB** Scratchpad (`0x1F800000`) | Cache rápido para variáveis críticas e pilha da subdivisão afim | `SPAD_SUBDIV_INICIO`, `PERFTEST` |
| **GTE (Coprocessador 2)** | Vetores e matrizes em **ponto fixo Q12** (`4096 = 1.0`) | Transformação 3D, projeção em tela, luz por vértice e neblina (`DPCS`) | `ATMOTEST`, `FOGCOLORTEST`, `CHARTEST` |
| **RAM Principal** | **2048 KB (2 MB)** (`0x80010000`, teto útil ~`1984 KB`) | Código `MAIN.EXE`, variáveis globais, tabela OT e arena da sala (`256 KB`) | `ARENATEST`, mapa `.map` do linker |
| **GPU & VRAM** | **1024 x 512** em 16-bit (**1 MB VRAM**, sem Z-Buffer) | Desenho de triângulos/quads/sprites via Ordering Table (`4096` slots) | `ROOMDRAW`, `AFFINETEST`, `TEXLOAD` |
| **SPU (Áudio)** | **512 KB RAM** de som, **24 canais** ADPCM VAG (`11–44,1 kHz`) | Efeitos sonoros residentes (`0x1800` a `0x60000`) e eco de sala no topo | `SPUTEST`, `SOUNDROOFTEST` |
| **CD-ROM 2x & Cartão** | **300 KB/s** (2048 B úteis / 2352 B Mode 2 Form 1) + MC 15 blocos | Leitura de salas, streaming CD-XA/STR, música CD-DA e saves de **8 KB** | `CDTEST`, `TRANSTEST` |

---

## 2. CPU R3000A, Ponto Fixo Q12 e Memória RAM (2 MB)

### 2.1 Proibição de `float` / `double` e ponto fixo Q12

A CPU **R3000A** não tem Unidade de Ponto Flutuante (FPU). Se um código C usar `float` ou `double`, o compilador `mipsel-none-elf-gcc` injeta rotinas lentas em software (`soft-float`), multiplicando o custo de CPU por dezenas de vezes e causando quedas imediatas de FPS.

Na Vektor Engine, toda posição, velocidade, seno/cosseno, rotação, física e escala usa **aritmética inteira em ponto fixo Q12** (onde `4096` representa `1,0` metro ou `1,0` unidade escalar; `2048` representa `0,5`, etc.). O Studio converte automaticamente coordenadas em metros (por exemplo, posição `1.50` m vira `6144` em Q12) na exportação dos arquivos `*_data.c`.

> Regra de ouro: nunca use `float`, `double`, `sinf` ou `sqrtf` no código C do PS1 (`Código C/C++`). Use os tipos e helpers Q12 da engine (`q12_t`, tabelas trigonométricas e os cálculos do Laboratório F7).

### 2.2 Os 2 MB de RAM e o limite da Arena (Zero Malloc)

Diferente de computadores modernos, o PS1 não tem memória virtual nem sistema operacional para recolher memória fragmentada:

1. **Teto físico de 2048 KB:** O executável `MAIN.EXE`, todas as tabelas globais, buffers de áudio/vídeo e o kernel compartilham os mesmos **2 MB** (`0x80000000`–`0x80200000`, com código do jogo a partir de `0x80010000` e teto seguro da engine em `1984 KB`).
2. **Proibição de `malloc`/`calloc`/`free` no laço de jogo:** Alocações dinâmicas em tempo real fragmentam a RAM e podem corromper o Kernel. O motor reserva antecipadamente:
   - **Double buffer da Ordering Table (OT):** `4096` slots com buffer estático de primitivas (~`128 KB` por quadro).
   - **Arena de Sala:** `256 KB` (`Ps1Budget.ArenaBytes`) dedicados para carregar malhas, luz e entidades da sala ativa sem vazamentos ao trocar de cômodo.
3. **Scratchpad SRAM (1 KB em `0x1F800000`):** Memória ultrarrápida ligada direto ao núcleo da CPU (1 ciclo de acesso). A Vektor Engine utiliza o Scratchpad para pilhas temporárias de cálculo e para a subdivisão de polígonos grandes (`SPAD_SUBDIV_INICIO`).

---

## 3. GTE (Coprocessador 2) — O motor geométrico do PS1

O **Geometry Transformation Engine (GTE)** opera acoplado à CPU R3000A como coprocessador `Cop2`, realizando multiplicação de matrizes `3x3`, translação vetorial, projeção em perspectiva e cálculo de iluminação em poucos ciclos de clock:

- **Transformação e Projeção:** Converte vértices locais de objetos e salas (inteiros Q12/Q0) para coordenadas 2D de tela `(x, y)` e profundidade `z` média usada para inserir o polígono na Ordering Table.
- **Rotação de personagens e portas:** Ângulos de Euler convertidos em quatérnios Q12 e matrizes `3x3` para animar as peças rígidas sem deformar vértices na CPU.
- **Iluminação por vértice (Gouraud) + Luz Assada / AO:** A GTE calcula até 3 luzes direcionais combinadas à cor ambiente e à cor por vértice pré-assada (`AOTEST`) gerada pelo Studio durante a etapa **🗺 Mundo → 🌄 Ambientação**.
- **Neblina por profundidade (`DPCS`):** Calcula o fator de interpolação `fog` entre a cor original do polígono e a cor da neblina da sala conforme a distância `z` até a câmera (`ATMOTEST` e `FOGCOLORTEST`).

---

## 4. GPU e VRAM (1 MB, sem Z-Buffer e textura afim)

A GPU do PS1 não calcula 3D nem profundidade por pixel: ela apenas rasteriza primitivas 2D (triângulos, quadriláteros, linhas e sprites) já projetadas pela GTE.

![Capacidades nativas da arquitetura PS1 no Studio](imagens/ps1_sobre_capacidades.png)

### 4.1 Organização da VRAM (`1024 x 512` em 16 bits BGR555)

Toda a memória de vídeo ocupa uma única grade bidimensional de `1024 x 512` pixels de 16 bits (**1.048.576 bytes = 1 MB**):

1. **Dois framebuffers (`320 x 240` cada, double-buffering):** Ocupam `320` pixels de largura por `480` linhas de altura (`(0,0)` e `(0,240)`). Enquanto a GPU exibe uma tela na TV, o jogo desenha o próximo quadro na outra. Ao ligar o modo **480i** ou resoluções maiores horizontais (como `512` ou `640` px), o espaço sobrante para texturas diminui proporcionalmente.
2. **Páginas de textura (`256 x 256`):** O restante da largura (`x = 320..1023`) guarda **páginas de textura (`tpage`)** em formatos:
   - **TIM 4 bits (16 cores):** Ocupa **4x menos VRAM** que 15 bits (cada pixel tem 4 bits de largura física na página de 256 px). Ideal para pisos, paredes, portas e móveis.
   - **TIM 8 bits (256 cores):** Ocupa metade da VRAM de 15 bits, mantendo gradientes ricos para personagens, faces e objetos de destaque.
   - **TIM 15 bits (BGR555 direto):** Sem paleta (1 pixel = 2 bytes na VRAM). Reservado para telas cheias de título/capa, imagens de fundo ou efeitos pontuais.
3. **CLUTs (Paletas de cores):** Ficam armazenadas como pequenas linhas de `16 x 1` (4-bit) ou `256 x 1` (8-bit) pixels na própria VRAM, geralmente nas bordas inferiores abaixo da tela ou em colunas livres. Uma mesma textura 4-bit pode ser desenhada com várias CLUTs diferentes para criar variações de inimigos ou alternar iluminação/relâmpago (`paleta animada`).

### 4.2 Sem Z-Buffer: Ordering Table (OT)

Como a GPU não testa profundidade pixel a pixel (`Z-Buffer` inexiste), ela desenha na ordem em que recebe os comandos da CPU (**Pintor reverso**):

- O jogo preenche uma lista encadeada chamada **Ordering Table (OT)** de `4096` posições (do mais distante no fundo até o mais próximo da câmera).
- Se dois polígonos grandes se cruzam ou um piso é muito comprido na frente da câmera, o centro geométrico (`OTZ`) pode ordenar errado.
- **Como evitar erros de ordenação no Studio:** divida pisos/paredes extensos em blocos menores ou ajuste a subdivisão no **Viewport 3D**; confira sempre no **DuckStation** ou na **Prévia PS1**.

### 4.3 Distorção Afim de Texturas e Subdivisão pela Aresta

A GPU do PS1 interpola coordenadas UV linearmente em tela 2D sem divisão pela profundidade `1/Z` (mapeamento afim). Em polígonos grandes vistos bem de perto, a textura parece "entortar" ou "nadar".

- A Vektor Engine combate isso com **subdivisão dinâmica pela aresta** em `room_render.c` usando o Scratchpad (`SPAD_SUBDIV_INICIO`), quebrando triângulos/quads próximos em pedaços menores automaticamente (`TJUNCTEST` e `AFFINETEST`).
- **Boa prática de modelagem:** evite triângulos gigantes em pisos/paredes próximos do jogador; use malhas quadriculadas regulares e texturas de `64 x 64` ou `128 x 128` pixels.

### 4.4 Dithering 15-bit

A GPU renderiza em espaço de cor **BGR555 (5 bits por canal = 32 níveis)** sobre uma matriz de pontilhado **4x4 Bayer (`dithering`)** quando iluminada por Gouraud, suavizando gradientes de sombra para evitar faixas bruscas na TV de tubo. Textos e HUD são desenhados sem dithering (`FONTTEST`) para preservar nitidez absoluta de leitura.

### 4.5 Decals, Fundo Pré-Renderizado, Lanterna em Entidades e Sombra de Contato

A camada gráfica do PS1 completa todos os recursos de pipeline sem alocação dinâmica nem ponto flutuante (`-D__NO_FLOAT__`):

- **Decals Q12 (`decal.h` / `decal.c`):** Ring buffer de até `48` marcas (`DECAL_MAX`) orientadas pela normal da superfície com deslocamento `DECAL_OFFSET_U = 16` para evitar Z-fighting, transformadas pela GTE como `POLY_F4` (opacos ou semitransparentes em `ABR 2`, `B - F`), validadas por `DECALTEST`.
- **Fundo pré-renderizado geral (`fundo_pre.h` / `fundo_pre.c`):** Plano `320 x 240` para salas de câmera fixa em duas tiras contínuas na VRAM (`256 + 64` px) desenhadas no slot mais distante da OT, combinado a até `16` máscaras de profundidade de primeiro plano (`SPRT` + `DR_TPAGE`), validado por `FUNDOPRETEST`.
- **Lanterna em entidades (`room_render.c`, `DT-440`):** Objetos e móveis móveis dentro do cone e alcance da lanterna recebem sombreamento aditivo por vértice na passagem regular (`draw_prims` com `POLY_G3`/`POLY_G4`), preservando intacto o caminho rápido sem luz (`draw_prims_fast`) dentro do cache de instruções de `4 KB`, validado por `ENTFLASHTEST`.
- **Sombra de contato genérica (`Character_DrawShadow` / `RoomRender_DrawContactShadow`):** Disco projetado no plano do piso (`ABR 2` subtrativo) ativo para jogador, inimigos e objetos/entidades dinâmicos sem estourar o pool de primitivas.

![Limitações críticas de silício do PS1 exibidas no Studio](imagens/ps1_sobre_limitacoes.png)

---

## 5. Orçamento do Quadro, FPS e Limites de Cena

### 5.1 Linhas de varredura e meta de FPS

| Parâmetro | Padrão NTSC (60 Hz / 30 FPS) | Explicação técnica |
|---|---|---|
| **Orçamento a 60 FPS** | **263 linhas** por quadro (~16,67 ms) | Meta usada por jogos leves ou 2D puro (`RASTERTEST`) |
| **Orçamento a 30 FPS** | **526 linhas** por quadro (~33,33 ms) | Alvo padrão 3D configurado em `game_flow.json` (`framesPerSecond: 30`) |
| **Queda máxima tolerada** | Média >= **26 fps** / s | Máximo de **8 quadros lentos em cada 26**; abaixo de 26 FPS é reprovado pelo robô de QA |
| **Polígonos por quadro** | **1.500 a 3.000 quads/triângulos** | Inclui sala + portas + jogador + monstros + sombras; estourar derruba o ritmo |
| **Neblina em imagem (`fog_layer.c`)** | **~54 linhas de GPU por camada** | Medido em `FOGLAYERSTEST`; camadas extras sobrepostas têm custo alto de preenchimento |
| **Rig do Personagem PS1** | **11 peças rígidas** (~15 poses/s) | Animado por quatérnios e matrizes na GTE, sem skinning de vértices (`CHARTEST`) |
| **Relevo em mapa externo** | Desnível >= **1,5 m**, rampa <= **24°** | Validado por `WorldTerrainDef.ValidarRelevo` (nenhuma sala externa totalmente plana) |

### 5.2 Acompanhando o orçamento no Studio (`📺 Mapa da VRAM` e `▶ Jogar`)

Na aba **▶ Testar e lançar → ▶ Jogar**, a faixa inferior exibe **7 medidores em tempo real** conectados ao emulador:

1. **CPU (linhas por quadro):** Mostra quantas linhas de varredura a lógica e a GTE consumiram (teto `263` ou `526`).
2. **GPU (triângulos):** Total rasterizado no quadro visível.
3. **SPU (som):** Canais ADPCM ativos nos 24 canais da DMA4.
4. **RAM (2 MB):** Ocupação do `MAIN.EXE`, dados estáticos e arena de `256 KB`.
5. **VRAM (`1024x512`):** Uso das páginas de textura e paletas.
6. **DRAM / Scratchpad Fast:** Pico de uso do buffer rápido de `1 KB`.
7. **FPS:** Taxa real medida quadro a quadro.

Na sub-aba **▶ Testar e lançar → 📺 Mapa da VRAM**, o Studio desenha visualmente todo o plano `1024 x 512` da VRAM, permitindo inspecionar **onde cada framebuffer, página de textura TIM (`4/8/15 bpp`) e paleta CLUT está alocada** antes mesmo de gravar o CD.

![Mapa interativo da VRAM 1024x512 e alocação de texturas/CLUTs na aba Testar](imagens/ps1_mapa_vram.png)

---

## 6. SPU (Áudio 512 KB, 24 vozes ADPCM VAG) e CD-ROM 2x

### 6.1 Memória de Som (SPU) e reverberação

- A SPU possui **512 KB** de RAM própria e **24 canais de áudio** independentes tocando amostras comprimidas no formato **Sony VAG (ADPCM 4:1)** — cada bloco possui 16 bytes cobrindo 28 amostras PCM.
- Na Vektor Engine, os efeitos sonoros carregados em memória ocupam a faixa `0x1800` a `0x60000` (`GameSounds.SpuStart` / `SpuEnd`), reservando o topo da Sound RAM para o buffer de **eco / reverberação de hardware (`SOUNDROOFTEST`)** configurável por sala.
- Mantenha efeitos curtos em **11.025 Hz ou 22.050 Hz mono**: ocupa metade da SPU RAM e quase não perde clareza na TV.

### 6.2 CD-ROM 2x, Otimização de Carregamento, CD-XA, CD-DA, STR e Multi-CD

O leitor trabalha em **2x (300 KB/s reais)** com setores **Mode 2 Form 1** (2048 bytes de dados + correção EDC/ECC dentro dos 2352 bytes brutos do `.bin`):

- **Música contínua:** não desperdiça SPU RAM — usa faixas de áudio **CD-DA** (áudio de CD padrão reproduzido direto pelo hardware do leitor) ou fluxo **CD-XA ADPCM intercalado**.
- **Vídeos FMV (`.STR` / MDEC):** o chip **MDEC** decodifica macroblocos comprimidos em hardware lidos em fluxo contínuo do disco. Cuidado: durante vídeo FMV em tela cheia ou carregamento pesado de sala, o cabeçote do CD está ocupado (`CDTEST` e `TRANSTEST` validam os tempos sem travar o som).
- **Trava síncrona 2x + Índice `CDINDEX.BIN` + Ordenação Física por LBA:** logo em `CdStream_Init()`, a engine envia `CdControlB(CdlSetmode, &CdlModeSpeed)` antes mesmo de carregar o `CDINDEX.BIN` (`CDX1`, hashes FNV-1a). O `WorldRoomsCodegen.DiscOrder` gera `build/cd_order.txt` gravando na borda interna do CD os arquivos críticos de abertura (`SYSTEM.CNF`, `MAIN.EXE`, `CDINDEX.BIN`, `PARAM.BIN`, `PLAYER.CHR`, fontes/splash) seguidos pelas salas agrupadas em BFS (`TMD`, strip `PreBg` padrão/zonas de câmera, texturas TIM, entidades LOD e células) para minimizar buscas mecânicas do canhão ótico.
- **Cache de Residência de Texturas na VRAM (64 slots) & Pipeline Duplo DMA (`assets.c`):** `Assets_LoadTimToVram` e `Assets_LoadTimsBatch` mantêm cache de 64 entradas indexadas por hash do caminho com evicção automática por interseção exata de retângulo (`RECT` da textura e da CLUT), evitando leituras repetidas ao CD entre salas compartilhadas (ex.: `48` cache hits economizados já na inicialização dos testes!). No carregamento em lote de texturas ≤ `64 KB`, `s_asset_file_buf` (`128 KB`) opera em **ping-pong `2×64 KB`**, sobrepondo DMA Canal 3 do CD (`CdRead`) com o upload da GPU (`LoadImage`)!
- **Tela de Boot `VEKTOR 32 Open System BIOS` (`bios_boot.c`):** desenha o emblema prismático 3D apenas com primitivas `POLY_G3`/`POLY_G4`/`POLY_F4` diretamente sobre os buffers de tela sem ler arquivos extras do CD, mantendo feedback visual vivo em todas as etapas de inicialização (`PS1ENGINE:BIOSBOOT OK`) sem usar nomes ou logotipos da Sony.
- **Ordem no disco (`SYSTEM.CNF`) e Multi-CD:** o `cdrom_master.py` / `mkpsxiso` monta `game.bin` e `game.cue`. Jogos extensos suportam divisão de salas por disco (`game_disco1.bin`, `game_disco2.bin` + `game.m3u`), mantendo em cada ISO apenas o conteúdo das salas daquele disco.

---

## 7. Laboratórios de Silício (F7–F10) e Console Real

Para ensinar e depurar contas de hardware no PC **exatamente na escala do silício**, o Studio oferece 4 laboratórios integrados acessíveis pelo menu superior **Ferramentas → 🧪 Laboratório** ou pelas teclas **F7 a F10**:

| Atalho | Laboratório | O que calcula e inspeciona no PC |
|---|---|---|
| **F7** | **Física & Manifolds** | Colisões Esfera×Esfera, AABB, Caixa×Esfera, CCD anti-tunneling, Quatérnios Q12, matriz GTE `3x3` e mapa de registradores PS1 |
| **F8** | **Fog & VAB SPU** | Curva da tabela `DPCS` da neblina GTE, mapeamento da Sound RAM (`512 KB`), taxas ADPCM, canais DMA e estrutura do cartão de memória |
| **F9** | **CD-XA & STR** | Cálculo de setores 2352 B, taxa de transferência `300 KB/s`, bandas de streaming CD-XA e largura de banda MDEC / cache I-Cache (`4 KB`) |
| **F10** | **Controles & PAL/NTSC** | Protocolo serial de controle (`Digital`, `DualShock`), resolução/VSync NTSC (`60 Hz` / `263` linhas) vs PAL (`50 Hz` / `313` linhas) e seeks de CD |

![Laboratório de Silício F7 mostrando cálculo em ponto fixo Q12 para colisões](imagens/ps1_laboratorio_f7.png)

### Atenção ao testar PS1 em um PS2 SCPH-90006

Ao rodar seu jogo de PS1 em um **PS2 Slim SCPH-90006** (modo PS1), lembre-se da nota técnica documentada no projeto (`REGRAS_DO_PS1.md`): a partir da série 750xx/9000x, a Sony substituiu o MIPS R3000A do IOP pelo **PPC-IOP (DECKARD)** emulando o PS1 em software. Portanto, medições de ciclo de CPU no `SCPH-90006` podem divergir levemente de um PS1 original (o Studio e a bancada detectam o modo `ps2_modo_ps1`). Use sempre o orçamento de **263/526 linhas** e os gates automatizados:

- **`verify.py emulator` (G7):** roda o jogo compilado no `DuckStation` validando `RASTERTEST`, `ARENATEST`, `TEXLOAD`, `AFFINETEST`, `TJUNCTEST`, `SPUTEST`, `CDTEST`, `ATMOTEST`, `CHARTEST` e o robô de QA.
- **`verify.py rota` (G7r):** percorre a rota completa do jogo garantindo que nenhum segundo caia abaixo de `26` FPS.


---

## 8. Como Calcular e Evitar Estouros na Prática (Checklist de Campo)

Quando um projeto no PlayStation 1 cai abaixo de **26 FPS**, apresenta texturas "nadando", some polígonos ou trava na troca de sala, a causa quase sempre está em um dos cinco gargalos abaixo:

### 8.1 Tabela Rápida de Diagnóstico e Solução no Studio

| Sintoma observado no DuckStation / TV | Peça sobrecarregada | Onde checar no Studio | Como resolver sem quebrar a arte |
|---|---|---|---|
| **FPS cai abaixo de 26 ao olhar para o pátio** | GPU + CPU (Excesso de quads/linhas) | `▶ Jogar` → medidores `CPU` e `GPU` | Quebre o campo de visão com portas/corredores, reduza camadas de neblina em imagem (~`54` linhas/camada) ou ative **Lado único** no Viewport 3D |
| **Textura do piso/parede distorce ou "nada" de perto** | Rasterização afim da GPU | Inspetor → **Prévia PS1** / `AFFINETEST` | Evite triângulos/quads compridos gigantes perto da câmera; divida o piso/parede em blocos quadrados regulares (`2x2 m`) no Viewport |
| **Objetos somem ou piscam na frente uns dos outros** | Ordenação da OT (`4096` slots) | `VP` → Prévia PS1 | Quebre malhas enormes que cruzam o jogador, ajuste o pivô ou cheque com **Conferir a sala** se não há paredes sobrepostas |
| **Erro de falta de VRAM ou paleta trocada** | VRAM `1024x512` (`1 MB`) | `▶ Testar e lançar → 📺 Mapa da VRAM` | Converta texturas do cenário para **TIM 4 bits (16 cores)** em `64x64` ou `128x128` e reserve `8 bits` apenas para rosto/personagem |
| **Som trava ou corta música ao abrir porta** | CD-ROM `2x` (`300 KB/s`) / SPU | `F8` e `F9` no Laboratório / `TRANSTEST` | Reduza efeitos frequentes para `11.025–22.050 Hz` mono na SPU (`0x1800–0x60000`) e use **Porta sem tela de carregamento** com pré-carga leve |
| **Jogo congela ou cai FPS ao girar o personagem** | R3000A em soft-float (`float`) | `🧠 Lógica → 📝 Editor C/C++` | Remova qualquer variável `float`/`double` do código C; troque por ponto fixo **Q12** (`4096 = 1.0`) e tabelas trigonométricas |

### 8.2 Aritmética Q12 na Prática (`4096 = 1,0`)

Como a CPU R3000A não tem FPU, multiplicar dois números Q12 exige um deslocamento de 12 bits à direita após o produto de 32/64 bits:

```c
/* Exemplo real da convenção de ponto fixo da engine (4096 = 1.0 metro) */
#define Q12_UM 4096
#define Q12_MUL(a, b) ((int)(((long long)(a) * (b)) >> 12))

/* Velocidade 2,5 m/s a 30 FPS: 2,5 * 4096 = 10240; passo por frame ~ 341 */
int vel_q12 = (5 * Q12_UM) / 2;
int passo_frame_q12 = vel_q12 / 30;
int dist_esq = Q12_MUL(passo_frame_q12, fator_frente_q12);
```

> Lembrete do eixo vertical no PS1: a tela e a GTE trabalham com **`+Y` apontando para baixo**. Objetos acima do chão possuem `Y` negativo em metros/Q12, o que também aparece destacado no cabeçalho dos campos do **Viewport 3D** (`Y (baixo)`).

### 8.3 Exemplo de Fluxo de Memória de uma Sala Típica

Em uma cena interna padrão (sala de terror `10x10 m` com 1 jogador + 2 inimigos + portas):
- **RAM fixa (`MAIN.EXE` + tabelas + 2× OT `128 KB`):** ~`900–1.200 KB` residentes dentro do teto de `1984 KB`.
- **Arena da sala ativa:** `256 KB` reaproveitados a cada transição (`ARENATEST`) — garantindo que um jogo com 40 salas não multiplique o uso de RAM se organizado em cômodos ou em **Multi-CD** (`game_disco1.bin`, `game_disco2.bin` via `game.m3u`).
- **VRAM:** `0..319 x 0..479` reservados para os dois framebuffers `320x240`; `320..1023` livres em páginas de `256x256` (~`7` páginas em largura x `2` linhas) comportam dezenas de texturas `128x128` em `4 bits` (`64x128` px físicos na VRAM!) + CLUTs em faixas livres.


---

## 9. Referência Rápida de Endereços, Orçamentos e Ponteiros do Silício PS1

| Grandeza / Área | Valor exato do hardware / engine | Observação para produção |
|---|---|---|
| **Base da RAM Principal** | `0x80000000` (Kernel: primeiros `64 KB`; jogo: `0x80010000`) | Total físico `2.097.152 B` (`2048 KB`), teto seguro `1984 KB` (`Ps1Budget.RamBytesTotal`) |
| **Arena de Sala Ativa** | `256 KB` (`262.144 B`, `Ps1Budget.ArenaBytes`) | Descarregada e reaproveitada a cada mudança de cômodo (`ARENATEST`) |
| **Ordering Table (OT)** | `4.096` slots x `2` buffers (`~128 KB` primitive pool) | Profundidade máxima `OTZ` de ordenação do mais distante ao mais próximo |
| **Scratchpad SRAM** | `0x1F800000` (`1.024 B = 1 KB`) | Guarda pilha da subdivisão afim (`SPAD_SUBDIV_INICIO`) e estados críticos |
| **VRAM (GPU)** | `1024 x 512` (`16-bit BGR555` = `1.048.576 B`) | Double buffer `320x240` em `(0..319, 0..479)`; `SkyOot` `(960, 0)`, Poeira `8×32` `(960, 64)`, BIOS `Font` `(960, 256)`, Fundos Pré-Render `y >= 256` |
| **Cache de Residência VRAM + DMA Ping-Pong** | `64` slots + buffer duplo `2×36 KB` (`72 KB`) | Evita reler TIMs já residentes (`VRAMCACHE OK`, interseção exata de `RECT`) e sobrepõe leitura CD DMA3 com `LoadImage` GPU |
| **Fontes sem Dithering** | `FONTTEST` (`BGR555` sem matriz Bayer `4x4`) | Mantém tipografia de menus, diálogos e HUD perfeitamente legível |
| **SPU RAM útil de efeitos** | `0x1800` até `0x60000` (`~386 KB` úteis de `512 KB`) | Topo da RAM reservado ao buffer de reverberação / eco da sala (`SOUNDROOFTEST`) |
| **Blocos ADPCM VAG** | `16` bytes = `28` amostras PCM (`3,5:1`–`4:1` real) | Preferir `11.025` ou `22.050 Hz` mono em todos os SFX repetitivos |
| **Memory Card PS1** | `128 KB` (`15` slots x `8 KB` úteis) | Cada save da engine ocupa `1` bloco (`8 KB`) com ícone `16x16` + título Shift-JIS |
| **Setor CD-ROM 2x** | `2.352 B` brutos / `2.048 B` úteis (`Mode 2 Form 1`) | Taxa nominal `300 KB/s` (`150` setores/segundo a `2x`) |

---

## 10. Subsistemas Universais da Engine & Orçamento de Memória (`COLD_OBJS -Os`)

Para entregar suporte amplo a múltiplos gêneros sem estourar os **2 MB** de RAM principal nem introduzir ponto flutuante em runtime, todos os subsistemas universais operam exclusivamente em inteiros e ponto fixo **Q12** (`int32_t`), com alocação estática e compilação fria (`-Os` em `COLD_OBJS`):

| Módulo C (`engines/ps1/src/`) | Responsabilidade no hardware | Dados gerados pelo Studio | Orçamento / Observação |
|---|---|---|---|
| **`arsenal.c` / `arsenal.h`** | Catálogo de até `16` armas (espadas, pistolas, rifles, lanças, arcos), munição por item, troca em tempo real e hitbox corpo-a-corpo | `src/arsenal_data.c` (símbolos `weak`) | `0` alocações dinâmicas; autoteste `ARSENALTEST` |
| **`combate_extra.c` / `combate_extra.h`** | Bloqueio (`guard`), esquiva (`dash` com i-frames), travar mira (`lock-on`), até `16` projéteis e barra/fases de Chefe multi-estágio | Triggers via VM (`chefe`, combate ativo) | Integrado a `Combat_ApplyDirectDamage`; `COMBATEXTRATEST` |
| **`rpg_loja.c` / `rpg_loja.h`** | XP, nível, ouro, inventário visual (`OP_ABRIR_INV`), loja NPC (`OP_ABRIR_LOJA`) e batalha por turnos (`OP_BATALHA_TURNO`) | `src/arsenal_data.c` + tabela de lojas/inimigos | Primitivas 2D direto na OT ativa; `RPGLOJATEST` |
| **`fisica_mundo.c` / `fisica_mundo.h`** | Caixas empurráveis (`CAIXA_MAX=8`) com placa de pressão, plataformas móveis (`PLAT_MAX=8`), escadas (`ESCADA_MAX=8`) e volumes de água/O2 (`AGUA_MAX=4`) | `src/fisica_mundo_data.c` (`g_RoomFisicaObjs`, carregado por sala em `Fisica_CarregarDaSala`) | Zero alocação por sala; `FISICAMUNDOTEST` |
| **`coop2p.c` / `coop2p.h`** | Tela/câmera para 2 jogadores (Co-op ou Versus via `OP_COOP2P`) usando **`CharModel` 3D animado** (`Character_Init`, `Character_Play`, `Character_Advance`, `Character_DrawShadow`, `Character_Draw`) e leitura direta do segundo controle (`s_pad_buff[1]`) | Modelos carregados via `characters_data.c` / CD | Fallback seguro se só houver 1 controle conectado; `COOP2PTEST` |
| **`health_hud.c` + `font.c`** | Barra de vida, estamina/mágica, relógio/dia, **minimapa em tempo real**, textos de enigma em GPU (`Font_DrawUiText`) e layout customizável | `HudLayoutConfig` (`hud_data.c`) | Renderização em 15 bits BGR555 sem dithering; `MINIMAPTEST` |
| **`motor2d.c` / `motor2d.h`** | **Motor 2D nativo PS1**: grade `48×15` de tiles `16×16` (sólido, plataforma passável, perigo, moeda, meta), parallax de 3 camadas (`POLY_G4`), física Q8 com coyote time e engine de luta 2D (Hurtbox/Hitbox/Pushbox, 3 golpes, combo, bloqueio, timer e KO) | `src/motor2d_data.c` (`g_Motor2DMap`, `g_Motor2DMoves[3]`), acionado pelo opcode `OP_MODO_2D = 48` | Pausando o mundo 3D sem descarregar a sala; `MOTOR2DTEST` |

