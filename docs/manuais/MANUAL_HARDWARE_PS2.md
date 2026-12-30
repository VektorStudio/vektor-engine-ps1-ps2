# Vektor Engine — Manual de Hardware (PlayStation 2)

Este manual detalha **a arquitetura interna do PlayStation 2** sob a ótica prática da **Vektor Engine**: como o Emotion Engine (`EE`), a unidade vetorial `VU1`, o Graphics Synthesizer (`GS`), o `IOP`, a `SPU2` e a `IPU` trabalham juntos, quais são os **números reais medidos pela engine**, como escolher entre as **9 variantes EE** da edição Lite e como monitorar tudo no Studio.

> Todos os números operacionais deste manual são medidos diretamente nos autotestes da Vektor Engine (`VRAMTEST`, `VU1TEST`, `PACOTEPICO`, `LUZTEST`, `ESTRESSEGS`, `ESTRESSESIF`, `MEMMAPA`) no emulador (`Play!` / `PCSX2`) e no console de teste `SCPH-90006`, com referências de hardware baseadas em documentação técnica aberta (ps2dev / Copetti).

![Painel Hardware e VRAM na aba Testar e lançar do Studio PS2](imagens/ps2_hardware_vram.png)

---

## 1. Visão geral da arquitetura do PlayStation 2

O PS2 é uma máquina paralela assimétrica de altíssima largura de banda gráfica (**4 MB de eDRAM embutida no GS**), mas com uma regra implacável: **quem trava o console raramente é o preenchimento de pixels do GS — quase sempre é o EE (CPU) montando pacotes lentos demais, estourando a cadeia de DMA da VU1 ou esperando respostas síncronas do IOP via SIF**.

| Subsistema | Especificação física | Papel na Vektor Engine | Autotestes / Medidores |
|---|---|---|---|
| **EE (CPU MIPS R5900)** | **294,912 MHz**, 64/128-bit, **32 MB** RAM principal | Executa a engine em C, Lua 5.4, física ODE, montagem dos pacotes DMA e áudio Vorbis (`libogg`/`vorbis`) | `MEMMAPA`, `MAPATEST`, `PACOTEPICO` |
| **Scratchpad (EE)** | **16 KB** rápidos em `0x70000000` | Reservado pelo `libmpeg` durante vídeo IPU; use somente salvando/restaurando | `IKSPRTEST` |
| **VU1 (Unidade Vetorial 1)** | **16 KB** microprograma (`vu1_mc.o`) + **16 KB** dados (`1.024 qwords`) | Microprograma próprio de transformação 3D, skinning até 2 ossos, luz SH e recorte; envia ao GS via `XGKICK` (Path 1) | `VU1TEST`, `VU1PICO`, `RECORTETEST`, `LUZTEST` |
| **GS (Graphics Synthesizer)** | **147,46 MHz**, **4 MB eDRAM** (8 px/ciclo c/ textura; 16 sem) | Rasteriza triângulos/sprites em **16 ou 32 bits** (`640x448` 480i/480p), Z-Buffer, dithering e pontes de anel de texturas | `VRAMTEST`, `INSPETORVRAM`, `TEXTEST`, `ESTRESSEGS` |
| **IPU (Image Processing Unit)** | Decodificador MPEG-2 por hardware | Decodifica filmes `.m2v` de abertura/cinemáticas e telas estáticas grandes em 32 bits | `VIDEOTEST`, reserva `1.146.880 B` VRAM |
| **IOP & Barramento SIF** | R3000A **37,5 MHz** (**2 MB** RAM própria) · SIF **32 bits** | Gerencia DualShock 2, Multitap, Memory Card (`8 MB`), CD/DVD (`PACOTE.BIN`), Rede e SPU2 | `ESTRESSESIF`, `MCTEST`, `MULTITAP` |
| **SPU2 (Áudio)** | **2 MB** Sound RAM (**1,5 MB** úteis para efeitos) · **48 vozes** ADPCM (`48 kHz`) | Toca efeitos VAG (`22.050 Hz`), vozes em fluxo, reverberação de sala e áudio 3D com atenuação | `SPU2TEST`, `SPU2CHEIO`, `SOUNDECO` |

---

## 2. O Caminho dos Dados: EE → VIF1 → VU1 → GS (Path 1 vs Path 3)

Para atingir **60 FPS cravados** no PS2, a Vektor Engine separa processamento de apresentação por um duto DMA paralelo:

1. **EE (CPU) prepara o Pacote do Quadro (`PACOTE`):** Grava matrizes, luzes e referências (`REF`) às malhas já residentes na RAM. Graças às referências DMA, um mesmo ator repetido na tela não precisa ter sua malha copiada várias vezes!
2. **VIF1 desempacota em Buffer Duplo (`BASE / OFFSET / TOPS`):** Enquanto a `VU1` transforma um lote na primeira metade dos seus **16 KB** de memória de dados (`512 qwords`), a `VIF1` já preenche a segunda metade sem esperar o processador.
3. **VU1 calcula e dispara `XGKICK` (Caminho 1 / Path 1):** A VU1 aplica matriz MVP, skinning de ossos, iluminação SH (3 luzes + ambiente), corte de plano próximo/borda (quando ligado) e escreve comandos GIF direto para o GS rasterizar.
4. **Caminho 3 (GIF Path 3):** Usado para envio de texturas à eDRAM e camada 2D de fontes, HUD, menus e telas (`imagem2d`).

---

## 3. Memória Principal (32 MB EE RAM) e Orçamento do Pacote

O mapa real de memória medido pelo autoteste `MEMMAPA` (exemplo real do projeto *Ponto Morto* em `REGRAS_DO_PS2.md`) mostra como os **32 MB (`32.768 KB`)** são divididos:

| Segmento na RAM do EE | Ocupação típica medida | Função e boas práticas |
|---|---|---|
| **Código do programa + `.bss`** | até ~`7.792 KB` (`.bss` ~`2.340 KB`) | Biblioteca estática da Vektor Engine escolhida + módulos Lua/C. Atenção: nunca declare vetores `static` grandes desnecessários! |
| **Heap dinâmico** | ~`14.703 KB` | Guarda os **2 pacotes do quadro** (ping-pong DMA), texturas em sistema, buffers de áudio Ogg/VAG e vídeo |
| **Arena do nível** | ~`10.137 KB` | Geometria da sala, atores, colisores e objetos carregados |
| **Pilha (Stack)** | `128 KB` | Pilha de execução C + Lua (`ScriptMax = 64 KB` para o bytecode/texto combinado ao percurso) |

### Regra vital do `pacoteKb` e da cadeia da VU1 (`pacoteVu1Kb`)

Em **⚙ Projeto → 🖥 Tela e desenho**, o campo **Pacote do quadro (KB)**:
- Se ficar em `0` (automático de pior caso), a engine reserva **2 pacotes de ~5 MB (~10,4 MB do heap)**. Em jogos grandes com muitas texturas/vídeo, isso pode estrangular o heap livre!
- **Como ajustar corretamente:** rode o jogo com o percurso no Play!/PCSX2 e leia a linha `PACOTEPICO` e `PACOTE` (mínimo calculado para o jogador + `personagensNaTela` cópias) no registro. Configure `pacoteKb` com folga acima de `PACOTEPICO` (mínimo `1024 KB`, comum `2048 KB`), liberando megabytes no heap para salas, física e streaming IPU. Se um quadro ultrapassar o pacote, ele não trava o console: emite `PACOTECHEIO` no log.
- Da mesma forma, **Cadeia da VU1 (KB)** começa em `375 KB` (24.000 qwords, ajustável até `2048 KB`) e reporta `VU1PICO` / `VU1CHEIO`.
- **Modo Sala do Disco (`pacoteSalaKb` e `vramSalaKb`):** se `0` e `0`, todos os objetos do jogo carregam no boot. Definindo região em RAM (`256–12.288 KB`) e VRAM (`64–2048 KB`, múltiplo de `32`), cada sala lê do `PACOTE.BIN` apenas seus próprios objetos!

---

## 4. Memória de Vídeo do GS (4 MB eDRAM): Tela de 16 bits vs 32 bits

A eDRAM do Graphics Synthesizer tem exatamente **4.194.304 bytes (4 MB)** unificados para: Framebuffer A + Framebuffer B (`double buffer`), Z-Buffer, Paletas CLUT, Texturas residentes, Reserva IPU e Anel temporário de texturas.

> Ao contrário do PS1, o PS2 possui **Z-Buffer em hardware**, **correção de perspectiva nas texturas**, filtragem bilinear e preenchimento massivo de pixels (`8` ou `16` pixels/ciclo a `147,46 MHz`). Em contrapartida, **4 MB de eDRAM é pequeno para texturas de 32 bits** — economizar bits na tela e nas paletas faz toda a diferença!

| Configuração da Tela (`640x448`) | Espaço ocupado por Telas + Z-Buffer | VRAM livre medida para texturas (`VRAMTEST`) | Quando escolher |
|---|---|---|---|
| **32 bits (`PSMCT32`, padrão dev)** | `3.440.640` bytes | **~736 KB (~0,75 MB)** livres | Jogos estilizados com poucas texturas ou usando intensamente o **Anel da VRAM** |
| **16 bits (`PSMCT16`, com dithering GS)** | `1.720.320` bytes | **~2.416 KB (~2,4 MB)** livres | **Recomendado para maioria dos jogos 3D:** mais de **3x mais espaço** para texturas fixas sem estressar o anel DMA |

### Otimizações de VRAM da Vektor Engine

1. **Texturas indexadas (`PSMT4` e `PSMT8`):**
   - Cenários devem usar **PSMT4 (16 cores, 4 bits)** — cabe **o dobro de texturas** em comparação a 8 bits (`46` texturas 4-bit do *Ponto Morto* somaram apenas `601.600 B`, deixando folga até para o buffer do IPU).
   - Personagens e HUD detalhado usam **PSMT8 (256 cores, 8 bits)** com paleta `PSMCT32` e escolha de quantização RGB ou perceptual **CIELAB** (aba *Projeto → Tela e desenho*).
   - **Mipmap não é carregado na VRAM:** texturas distantes usam filtro bilinear + neblina da sala para suavizar serrilhado sem gastar memória.
2. **Anel da VRAM (`VRAM RING`):** Quando a soma das texturas ultrapassa a VRAM livre permanente, a engine sobe dinamicamente as texturas necessárias para aquele quadro por um anel FIFO — funcional, mas consome banda do Path 3. O painel **📊 Hardware e VRAM** avisa com precisão quando o projeto entra no anel.
3. **Reserva temporária de Vídeo IPU / Imagens grandes:** Decodificar uma imagem ou filme `640x448` em 32 bits via **IPU (`mpeg.c`)** reserva temporariamente **`1.146.880` bytes** da eDRAM (`graph_vram_free` FIFO) enquanto toca. Jogos com cutscenes IPU durante gameplay ou transição devem manter ~`1,15 MB` de folga (ou usar tela de 16 bits!).
4. **Modo Vídeo `480i` vs `480p` e `16:9`:** O padrão é **480i entrelaçado** (`640x448`) porque **480p progressivo só funciona em cabo componente (`YPbPr`)** (em cabo AV composto amarelo fica tela preta!). A engine implementa a convenção clássica do PS2: iniciar em 480i permitindo ao jogador segurar **Triângulo + X** no boot para escolher 480p (com timeout de segurança de 10 s voltando a 480i no menu). O modo **16:9** comprime a projeção horizontal em `0,75` (ou via `ps2.tela_larga(true)` no Lua) para a TV widescreen esticar perfeitamente.

---

## 5. Os 3 Caminhos de Desenho e as 9 Variantes Binárias (PS2 Lite)

Na Vektor Engine PS2, cada recurso gráfico tem obrigação de compilar e rodar nos três caminhos (`vu1`, `ee`, `ps2gl`). Na edição **Vektor Engine Lite (PS2)**, os códigos-fonte `.c`/`.vsm` são compilados em **9 bibliotecas estáticas EE pré-construídas** (`lib/ee/*.a`), **4 módulos IOP** (`lib/iop/*.a`) e o microprograma **`lib/vu1/vu1_mc.o`**, todos indexados por SHA-256 em `VektorEngineLite/PS2/lib/variantes.json`:

| Variante ID (`variantes.json`) | Caminho 3D | Tela | Modo | Menu integrado | Rede online | Arquivo `.a` |
|---|---|---|---|---|---|---|
| `vu1_t32_dev` | **VU1** | 32-bit | Dev (autotestes) | Não | Não | `libvektor_ps2_vu1_t32_dev.a` |
| `vu1_t32_disco` | **VU1** | 32-bit | Entrega (sem testes) | Não | Não | `libvektor_ps2_vu1_t32_disco.a` |
| `vu1_t32_menu_dev` | **VU1** | 32-bit | Dev (autotestes) | Sim | Não | `libvektor_ps2_vu1_t32_menu_dev.a` |
| `vu1_t32_menu_disco` | **VU1** | 32-bit | Entrega (sem testes) | Sim | Não | `libvektor_ps2_vu1_t32_menu_disco.a` |
| `vu1_t16_dev` | **VU1** | 16-bit | Dev (autotestes) | Não | Não | `libvektor_ps2_vu1_t16_dev.a` |
| `vu1_t16_disco` | **VU1** | 16-bit | Entrega (sem testes) | Não | Não | `libvektor_ps2_vu1_t16_disco.a` |
| `ee_t32_dev` | **EE** | 32-bit | Dev (autotestes) | Não | Não | `libvektor_ps2_ee_t32_dev.a` |
| `ee_t32_disco` | **EE** | 32-bit | Entrega (sem testes) | Não | Não | `libvektor_ps2_ee_t32_disco.a` |
| `vu1_t32_rede_disco` | **VU1** | 32-bit | Entrega (sem testes) | Não | **Sim** | `libvektor_ps2_vu1_t32_rede_disco.a` |

- **Módulos IOP disponíveis (`lib/iop/`):** `base` (sempre ligado — PAD/MC/SPU2 padrão), `disco` (boot ISO/OPL), `rede` (`ps2ip`/UDP cliente-servidor), `mtap` (`libmtap` + `XSIO2MAN`/`XMTAPMAN`/`XPADMAN` para até 4 controles na porta 1).
- **Por que existem variantes `Dev` e `Disco/Entrega`?** Os ~220 autotestes da engine desenham diagnósticos na TV e travam a fluidez em console real durante gameplay. **Para testar no PS2 real / OPL, gere sempre uma ISO de Entrega (`vu1_*_disco`), nunca o build `dev`!**

### Recorte na VU1 e Skinning na Borda

Em **⚙ Projeto → 🖥 Tela e desenho**:
- **Recorte na borda da tela (`RECORTETEST`):** nunca apague um triângulo inteiro ao cruzar o plano próximo (isso faria o chão perto da câmera desaparecer!). Ligado na VU1, alivia o EE perto de paredes grandes (no *Farol*, caiu de ~20 ms para ~16 ms/quadro).
- **Personagem cortado pela borda (`SkinNaBorda`):** se a câmera encostar no jogador ou ator com skin (~`4.500` triângulos) e o EE tiver que refazer o skinning em software para recortar, o quadro dispara para **>30 ms (~21 fps)**. Mantendo o skin dentro da VU1, o quadro volta a **60 fps cravados**!

---

## 6. Orçamentos de FPS, Iluminação e Multidão de NPCs

### 6.1 Regra de Ouro dos 60 FPS (e exceção de 30 FPS)

- **Padrão da Engine:** **60 FPS** (`>= 58 fps` médios em todo ponto do `PERCURSO` no `jogo.lua`, sem nenhum quadro acima de **20 ms**; testado também a pé via `teste/rota.lua`).
- **Queda controlada para 30 FPS (`queda30: true`):** Se 8 dos últimos 60 quadros passarem de `13 ms`, a engine trava a apresentação a 1 quadro a cada 2 VSyncs (**30 FPS estáveis sem tremedeira**, enquanto a lógica continua a 60 Hz — validado em `RITMO30` e adotado em jogos densos como *Raveltown* e porte *HL2*, onde a meta passa a `>= 28 fps` / `<= 50 ms`).

### 6.2 Iluminação no PS2: Pré-Assada vs VU1 vs Luz Viva

Não existe shader por pixel nem normal map em tempo real no GS. A Vektor Engine usa três estratégias combinadas (`REGRAS_DO_PS2.md` §12):

1. **Luz parada / pré-assada (`ps2.luz_assada` / lightmap no PC):** Pintada previamente nas cores dos vértices e texturas; entra pelos lotes estáticos com custo **zero** por quadro.
2. **Luz SH na VU1 (`LUZTEST` / Half-Lambert optional):** Calculada em hardware na VU1 (3 luzes + ambiente) exclusivamente para o jogador, armas na mão, monstros e objetos dinâmicos próximos da câmera.
3. **Luz Viva (`luz_viva.c`, `ps2.luz_viva`, `ps2.lanterna_viva`):** Até 2 luzes piscantes/emergência por setor + lanterna do jogador pintadas por vértice no EE apenas nos objetos dentro do cone/alcance (`<= 12 m`), limitadas a um **teto de `3.000` vértices por passo (~1,7 ms no EE)** em rodízio automático para nunca derrubar o framerate (`LUZVIVATEST`). Casca interna de túneis deve marcar `por_dentro` no `ps2.objeto`.

### 6.3 Muitos NPCs e Multidão sem `malloc`

Para encher ruas e cenários no PS2 mantendo **59,9 FPS médios**:
- **Um modelo por tipo (`ATORES_MAX`):** Malha, ossos e clipes ficam uma só vez na RAM; cada instância só atualiza sua paleta de ossos.
- **Faixas de distância (`ps2.ia_faixas`):** Entidades até **15 m** rodam IA todo quadro; até **40 m** a cada 4 quadros; até **100 m** a cada 16 quadros; além de 100 m a cada 64 quadros (escalonadas por máscara de bits para distribuir a carga). Com `1.024` entidades espalhadas, os cálculos caíram para `340` execuções/quadro sem perda visual.
- **Multidão leve (`ps2.multidao`):** Até **1.024 NPCs leves** de apenas `32 bytes` cada (`32 KB` fixos em vetor estático); apenas os **32 mais próximos** (<= 30 m) são desenhados como `ENT_MULTIDAO`, e `ps2.multidao_promover` promove um figurante próximo (<= 3 m) para NPC interativo ao conversar. Medido no PCSX2 com `1.024` ativos e `32` desenhados: **59,9 FPS** de média e pior quadro **17,0 ms**!

---

## 7. IOP, SPU2, Console Real (`SCPH-90006`) e Disco OPL

### 7.1 Comunicação EE ↔ IOP (SIF) e Áudio SPU2

- O IOP roda a `37,5 MHz` (ou `440 MHz PPC-IOP` emulando MIPS via DECKARD nos consoles Slim **SCPH-750XX/90006**) e conversa com o EE pelo barramento **SIF de 32 bits**. Evite chamadas síncronas repetidas ao IOP dentro do loop de renderização (`ESTRESSESIF`).
- A **SPU2** oferece **2 MB** de Sound RAM (`1,5 MB` livres para efeitos `.vag` do jogo) e **48 canais** em **48 kHz**. Músicas longas pré-gravadas pela IA (`.ogg` Vorbis decodificado no EE) dividem um orçamento total de **8 MB** em RAM (~2 minutos por MB); composições geradas em `.mid` + SoundFont `.sf2` economizam quase toda essa memória!
- Como a SPU2 não tem filtro passa-baixa individual por voz barato, a engine suporta gerar uma **cópia abafada (< 1 kHz)** na aba *Som → Efeitos e ambiente* para simular oclusão atrás de paredes com `ps2.som3d`.

### 7.2 Laboratório de Hardware PS2 (`🧪 Laboratório`)

Acessível pelo botão **🧪 Laboratório** no topo da janela do PS2, traz **4 calculadoras instantâneas** com a fórmula exibida ao lado de cada resultado (`Ps2LaboratorioWindow`):
1. **VRAM do GS:** Calcula exatamente quantos bytes e porcentagens dos **4 MB** de eDRAM uma textura consome em `PSMCT32`, `PSMCT16`, `PSMT8` ou `PSMT4`.
2. **SPU2 (Som RAM):** Calcula o tamanho em ADPCM VAG nos `1,5 MB` úteis a partir de segundos ou número de amostras + taxa (ex.: `22.050 Hz`).
3. **Vídeo / Buffer IPU:** Calcula os macroblocos e reserva de eDRAM (`640x448` = `1.146.880 B` em 32-bit) para filmes `.m2v` e telas IPU.
4. **Pacote DMA do Quadro:** Estima quantos qwords/KB no pacote DMA e na cadeia VU1 um lote de `N` vértices (com ou sem textura) consome.

![Laboratório do PS2 com calculadoras de VRAM GS, SPU2, Vídeo IPU e Pacote DMA](imagens/ps2_laboratorio.png)

### 7.3 Regras físicas de Disco, ID no `SYSTEM.CNF`, OPL e Console Real

- **ID do Jogo (`BOOT2` no `SYSTEM.CNF`):** Formato `HABC_123.45` (4 letras + `_` + 3 dígitos + `.` + 2 dígitos). O Open PS2 Loader (**OPL**) identifica capa (`ART/<ID>_COV.png`), configurações e Virtual Memory Card exatamente por esse ID!
- **Ordem LBA na ISO (`ordemDisco`):** Em DVD-R gravado, o leitor físico gasta tempo movendo o laser; liste arquivos quentes no topo (`ASSETS/PACOTE.BIN`, `VIDEO/*`). O arquivo `build/jogo_lba.txt` mostra a posição exata de cada setor gravado.
- **Aviso crítico sobre DVD-R vs OPL:** Discos gravados **não dão boot em um PS2 bloqueado de fábrica** sem modchip/FMCB; o caminho oficial de teste em console bloqueado/desbloqueado é copiar a ISO de Entrega para a pasta `DVD/` do pendrive e abrir via **OPL** (ou testar ao vivo pela rede com `ps2link` na aba **📡 Console**).
- **Atenção no console `SCPH-90006` (DECKARD):** Um vídeo IPU que parece andar no emulador pode travar no 1º quadro no console real caso o scratchpad/VBlank não sejam respeitados; **sempre valide a ISO final no aparelho ou com a ISO de Teste + Relatório em pendrive (`mc0:/PS2ENGINE/REGISTRO.TXT` e `RELATORIO/`)!**


---

## 8. Diagnóstico Prático de Desempenho no PS2 (EE vs VU1 vs GS vs SIF)

Quando o `Último teste` no rodapé do Studio PS2 acusar **queda abaixo de 58 FPS** ou **pior quadro > 20 ms**, use o procedimento abaixo para localizar em segundos qual chip causou o gargalo:

### 8.1 Como Ler as Métricas Reais no Log e no Painel Hardware

Ao rodar o percurso no **Play!** ou **PCSX2**, a engine imprime marcadores estruturados no `ps2engine.log`:

| Marcador no Log | O que mede exatamente | Ação recomendada se passar do limite |
|---|---|---|
| **`PACOTEPICO` / `PACOTECHEIO`** | Pico em KB gasto pelos 2 pacotes DMA no heap e alerta se um quadro não coube no `pacoteKb` configurado | Abra **⚙ Projeto → 🖥 Tela e desenho** e aumente **Pacote do quadro (KB)** (ex.: de `1024` para `2048` ou `3072 KB`) |
| **`VU1PICO` / `VU1CHEIO`** | Pico em KB da cadeia enviada para a `VU1` (`vu1_mc.o`) | Aumente **Cadeia da VU1 (KB)** entre `512` e `2048 KB`, ative **Recorte na VU1** ou ligue **LOD** no modelo |
| **`VRAMTEST` / `Anel da VRAM`** | Quanto das texturas fixas passa dos `736 KB` (`32-bit`) ou `2.416 KB` (`16-bit`) | Mude **Tela** para **16 bits**, altere **Texturas dos objetos** para **Automático (4 bits PSMT4)** ou habilite **Modo Sala (RAM/VRAM KB)** |
| **`EE ms` alto (> 14 ms)** | Custo de CPU: scripts Lua pesados, skinning em software no EE, ou excesso de luz viva/física | Ligue **Skin na borda pela VU1**, use `ps2.ia_faixas` nos NPCs, limite `luz_viva` ao teto de `3.000` vértices/passo e mude cenários estáticos para **luz assada** |
| **`SIF` / travadinhas esporádicas** | Chamadas síncronas bloqueantes ao IOP (som, disco, cartão) durante o frame | Pré-carregue sons VAG na cena, evite `ps2.salvar` automático no meio do combate e use a opção **Ordem dos arquivos no disco** |

### 8.2 Comparativo de Custo de Luz e Geometria Medido

Para manter `>= 58 FPS` consistentes em cenários ricos:
1. **Lotes estáticos pré-iluminados (`ps2.luz_assada`):** Custo de iluminação no EE = **`0 ms`**. Toda sala fechada, parede, poste e móvel fixo deve usar luz assada ou cor por vértice do Blender/PC.
2. **Atores dinâmicos com esqueleto (`.glb` até 2 ossos/vértice):** O jogador suporta até **`4.500` triângulos** e atores/monstros até **`2.000` triângulos**. No teste real do *Farol da Ilha Cinza* no Play!, 3 atores de `2.000` triângulos + jogador sustentaram **60 FPS** (`16,8 ms` pior quadro; `11,5 ms` de EE).
3. **Luz Viva (`ps2.luz_viva` + `ps2.lanterna_viva`):** Até 2 luzes piscantes por setor + lanterna (~`1,7 ms` de EE no teto de `3.000` vértices/passo em rodízio).
4. **Regra do Cartão de Memória (`8 MB`) e Vídeo IPU (`1.146.880 B`):** Nunca mantenha duas alocações temporárias IPU misturadas a outros buffers `graph_vram_free`, pois o gerenciador libera em **ordem FIFO estrita** — respeitar isso evita travamento após a introdução em vídeo no console `SCPH-90006`!

### 8.3 Checklist Obrigatório Antes de Gravar o Jogo para OPL / Console Real

1. **Variante de Entrega:** Compile usando `ps1cli ps2 entrega` ou o botão **ISO de Entrega** na aba **💿 Disco, capa e saves** — isso linka uma variante `*_disco.a` sem os ~220 autotestes na tela.
2. **Tela 16 bits + 480i padrão:** Garante máxima VRAM (`2,4 MB` livres) e compatibilidade com TV de tubo AV composto (480p disponível segurando `Triângulo + X`).
3. **ID único no `SYSTEM.CNF`:** Verifique se `IdDoDisco` (`HABC_123.45`) está preenchido e sorteado — o OPL organiza `ART/<ID>_COV.png`, `CFG/` e `VMC/` por este identificador.
4. **Teste em ISO limpa no PCSX2 sem `host:`:** Antes de passar para o pendrive, valide o boot até o menu principal e gameplay inicial sem dependência de pastas do PC (a camada `PACOTE.BIN`).
5. **ISO de Teste com Relatório (`--teste`):** Quando estiver calibrando FPS na TV real, leve também a ISO com relatório e recolha `mc0:/PS2ENGINE/REGISTRO.TXT` e `RELATORIO/` no pendrive para inspecionar gráficos quadro a quadro no PC!


---

## 9. Referência Consolidada de Memória, Taxas e Limites Medidos no PS2

| Grandeza / Área | Valor exato do hardware / engine | Onde ajustar se necessário |
|---|---|---|
| **Clock / CPU EE** | MIPS R5900 `294,912 MHz` (`128-bit` SIMD) | Reduza loops Lua complexos; delegue transformações à `VU1` |
| **RAM EE Total** | `32 MB` (`32.768 KB`) | `MEMMAPA`: Código/BSS (~`7,8 MB`), Heap (~`14,7 MB`), Arena (~`10,1 MB`), Pilha `128 KB` |
| **Teto Script Lua (`jogo.lua`)** | `64 KB` (`Ps2Projeto.ScriptMax`, com percurso) | Separe testes pesados em arquivos externos (`teste/carga.lua`) para não avisar `"vai sem script"` |
| **Pacotes DMA do Quadro** | `2 x pacoteKb` (`min 1024 KB`; `0` = pior caso `~5,2 MB` cada) | **⚙ Projeto → 🖥 Tela e desenho → Pacote do quadro (KB)** |
| **VU1 Código + Dados** | `16 KB` (`vu1_mc.o`) + `16 KB` (`1.024 qwords`, duplo buffer `512`) | **Cadeia da VU1 (KB)** (`375–2048 KB`); vértices em RAM referenciados por `REF` |
| **eDRAM GS Livre Texturas** | `736 KB` (`32 bits`) vs **`2.416 KB` (`16 bits`)** | **⚙ Projeto → 🖥 Tela e desenho → Tela: 16 bits** (`VRAMTEST`) |
| **Buffer Temporário IPU** | `1.146.880 bytes` (`~1,1 MB`) FIFO enquanto toca vídeo | Liberar em ordem FIFO (`graph_vram_free`); priorizar tela `16 bits` em jogos com vídeo |
| **Orçamento Máximo de Cena** | `<= 30.000` vértices visíveis/sala, `<= 64` objetos/sala (`64..512` global) | Ative **LOD** em **🧱 Modelos 3D → 📐 Criar e otimizar** e **Modo Sala (RAM/VRAM KB)** |
| **Jogador / Ator com Ossos** | Jogador `<= 4.500` triângulos / Ator `<= 2.000` (2 ossos/vértice) | Clipes obrigatórios: `parado` (`idle`), `andar` (`walk`), `pular` (`jump`) |
| **SPU2 & Streaming Vorbis** | `2 MB` SPU2 (`1,5 MB` efeitos `.vag` `22.050 Hz`) + `8 MB` RAM `.ogg` | Use compositor `.mid` para trilhas longas sem pesar no orçamento de `8 MB` `.ogg` |
| **Multidão / NPCs Leves** | `1.024` NPCs leves (`32 KB` fixos) + `32` desenhados simultâneos | API `ps2.multidao`, `ps2.multidao_promover`, `ps2.ia_faixas` (`15 / 40 / 100 m`) |

---

## 10. Melhorias RenderWare PS2, Sistemas Universais e Memória GS Ampliada

- **RenderWare PS2 Nativo (`RwDff` + `rw.h` / `rw.c`):**
  - **Modo Sala RenderWare ampliado:** `RW_VRAM_SALA` dobrou para **`512 KB`** (`131.072` palavras) e o lado máximo de textura subiu para **`256×256`** (`RW_TEX_LADO_MAX = 256`). Texturas acima de `128 px` sobem automaticamente em **`PSMT8` + paleta CLUT** para preservar a folga da eDRAM.
  - **Geometria nativa PS2 VIF (`0x50E` + `0x510`):** O leitor `RwDff` do PC e do Studio decodifica fluxos DMA + VIF `UNPACK` (`V3_32`/`V4_32`, UV, cores RGBA e triangle strips com bit `ADC`).
  - **Animações comprimidas HAnim (`.anm` tipo 2):** Chaves comprimidas de 24 bytes (quaternion/posição em float16 customizado + footer `offset`/`scale` de 24 bytes) são decodificadas diretamente pelo importador `Ps2PersonagemRw`.
  - **Efeitos em Runtime (`UVAnim` e `MatFX`):** `ps2.rw_uv_anim(id, u, v)` rola coordenadas UV em cachoeiras/esteiras/portais e `ps2.rw_matfx(id, brilho, r, g, b)` aplica reflexão/especular por modelo a cada quadro.
- **Sistemas Universais de Alto Nível em C + EE (`build/jogo.elf`):**
  - **Ciclo Dia/Noite 24h (`ceu.h`):** Sol, luz ambiente e domo interativo avançando continuamente (`CeuVivo_Ciclo`).
  - **Partículas Flipbook Multi-Quadro (`particulas.h`):** Animação por atlas (`Particulas_Flipbook`) com salto do quadro 0 opaco, mantendo desenho por sprite `VU1`/EE.
  - **Tentáculos Procedurais Morpha (`tentaculo_ps2.h`):** Até `8` cadeias de `20` segmentos em `5` modos físicos (`Sway`, `Lunge`, `Curl`, `Raise`, `Whip`).
  - **7 Tipos de Enigma + UI GS (`enigma.h`):** Cofre, Tubos, Sequência, Quebra-cabeça 8 deslizante, Genius, Senha Texto e Anagrama com suporte a atlas `TIM2`.
  - **Arsenal, Combate Extra, Loja NPC & RPG (`arsenal_rpg_ps2.h`), Física de Level Design (`fisica_mundo_ps2.h`), HUD/Minimapa (`hudvida.h`) e Boot Estilizado (`abertura.h`):** Tudo isolado em buffers estáticos sem `malloc` por quadro.

