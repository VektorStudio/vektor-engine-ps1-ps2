# Produção IA (aba 🤖)

Uma esteira de produção de assets por IA, **local e sem internet** depois de instalada. Você escreve o objeto ("uma lanterna antiga enferrujada"), e a esteira entrega nome, descrição, falas, ícone, textura, malha 3D e vozes. Tudo já sai **nos limites do PS1**.

## As etapas

| Aba | IA (licença) | Onde roda | Sai |
|---|---|---|---|
| 1 · Ideação | Qwen2.5-1.5B-Instruct (Apache-2.0) pelo llama.cpp (MIT) | processador/placa | nome, descrição, pedido de imagem (inglês), material e até 3 falas, que você pode editar |
| 2 · Imagens | **SD 1.5 + LCM-LoRA** (CreativeML OpenRAIL-M e openrail++; o motor leve, abaixo de 4 GB, o padrão quando está instalado) ou FLUX.1-schnell Q4 (Apache-2.0), pelo stable-diffusion.cpp (MIT, Vulkan) | placa de vídeo (AMD, NVIDIA ou Intel) | imagem do objeto (fundo branco), **ícone 32×32** e **textura 64×64 pixelada, com 16 cores** |
| 3 · Modelagem | TripoSR (MIT) | processador | malha 3D com cor, reduzida para **no máximo 120 faces**, de pé no chão |
| 4 · Áudio | Kokoro-82M (Apache-2.0) pelo kokoro-onnx (MIT) | processador | voz de cada fala em **mono, 11025 Hz**, em WAV e **VAG** do PS1 |
| 5 · Montagem | — | — | a textura entra na biblioteca do projeto (TIM de 4 bits) e o objeto vai para a cena aberta |

- **Rodar:** **▶ Rodar a esteira** faz da etapa 1 à 4 de uma vez. Cada aba também roda a sua etapa sozinha, e dá para refazer só a etapa que não ficou boa.
- **Semente:** com a mesma semente e o mesmo pedido, o resultado é o mesmo.
- **Objetos já criados:** a lista "objetos já criados" abre um objeto antigo para continuar de onde parou.

**O motor de imagem.** A esteira usa o **SD 1.5 com o LCM-LoRA** quando os dois arquivos estão em `tools/ia/modelos`:
o SD 1.5 é o `sd15-q8_0.gguf` (1,76 GB) ou o oficial `v1-5-pruned-emaonly.safetensors` (4,27 GB), e o LoRA fica em
`lora/lcm-lora-sdv1-5.safetensors`. São 4 passos no amostrador LCM, e uma textura de 512×512 sai em ~6,6 s na RX 9060 XT.
Sem esses arquivos, a esteira usa o FLUX.1-schnell, que ocupa mais de 4 GB com o T5. O download confere o SHA-256
publicado: `sh tools/ia_workers/instalar.sh` baixa o Q8_0, e `sh tools/ia_workers/instalar.sh oficial` baixa também o
oficial. A pixelização de cada console vem depois, igual nos dois motores: 16 cores no PS1; 256, ou 16 com 4 bits, no PS2.

**Tempo neste PC (Ryzen 7 5700X, RX 9060 XT):**

| Etapa | Tempo |
|---|---|
| Ideação | ~8 s |
| Cada imagem | ~28 s |
| Malha | ~20 s |
| Vozes | ~3 s |
| **Esteira inteira** | **~1,5 min** |

## Tipos de objeto (cada um no seu tamanho)

O **Tipo**, no alto da aba, decide a medida, o limite de faces, a textura e o jeito de modelar (`IaTipos`):

| Tipo | Medida (padrão) | Faces | Textura | Como é modelado |
|---|---|---|---|---|
| Item minúsculo (chave, moeda) | maior lado 8 cm | até 40 | 32×32 | IA (TripoSR) |
| Item (frasco, livro) | maior lado 30 cm | até 80 | 64×64 | IA |
| Arma | maior lado 50 cm | até 120 | 64×64 | IA; **✋ Pôr na mão**: vai para a mão direita do personagem selecionado (troca a arma do Soldado; nos outros vira a peça "Arma" no antebraço), de pé ao longo do antebraço |
| Objeto / móvel | altura 1 m | até 120 | 64×64 | IA |
| Porta | altura 2,1 m | ~24 | 128×128 | a porta pronta (plana, que abre) com a textura da IA |
| Portão | altura 2,5 m | até 80 | 128×128 | IA |
| Personagem | altura 1,75 m | ~200 nas peças | — | corpo de um personagem pronto (Humano ou Soldado) |
| Monstro | altura 1,2 m | ~200 nas peças | — | corpo de um personagem pronto (Cão monstro, Pessoa estranha, Aranha gigante ou Corvo) |
| Personagem humano por IA (só PS2) | altura 1,75 m | até 4.500 | 256×256 | a malha da IA com o esqueleto ajustado e as animações (ver "Personagem humano por IA") |
| Monstro por IA (só PS2) | altura 0,9 m | até 4.500 | 256×256 | idem, com o esqueleto do cão, da aranha, do corvo ou da pessoa estranha |

- **Medida:** dá para trocar no campo **medida (m)** da Modelagem.
- **Personagem e monstro com animações:** a malha que a IA de modelagem faz é uma peça só e não dá para animar. Por isso o corpo vem do personagem pronto escolhido em **corpo**, com **todas as animações**: parado, andar, correr, mirar, atirar, atacar, ser atingido, morrer e pular. Ele é levado para a altura pedida: as peças, as juntas e as posições das animações mudam juntas (`IaPersonagem.Escalar`). As cores vêm da imagem da IA: cada peça pega a cor da imagem na altura e no lado em que fica no corpo. Os detalhes (olhos, botas, mãos) ficam com a cor do modelo. O monstro já entra com o perfil de inimigo.
- **Textura com mais qualidade na mesma resolução:**
  - a média de cada bloco;
  - um realce leve do contorno, que a redução borra;
  - a paleta de 16 cores por corte na mediana, ajustada por k-médias;
  - **pontilhado** opcional (Bayer 4×4), que imita degradês com 16 cores.
- **Textura de 128 px (só no PS1):** a caixa **textura de 128 px**, ao lado do pontilhado, faz a textura com 128×128 no lugar do lado do tipo (32 ou 64). Serve para paredes, portas e móveis grandes, que a câmera vê de perto. Continua com 16 cores e ocupa 4 vezes a memória de vídeo de uma de 64. Vale na próxima vez que as imagens forem geradas; a ficha (`objeto.json`) guarda a escolha (`Textura128`). O PS2 já usa 128 ou 256 e não mostra a caixa.

### Projeto de PS2: os limites do PS2

Num projeto com a marca `ps2projeto.json` (engine de PS2), a esteira usa sozinha o perfil do PS2 (`IaPerfil.Ps2`):

| | PS1 | PS2 |
|---|---|---|
| Faces máximas | 40 a 120 (personagem: o esqueleto) | 300 (chave), 600 (item), 1500 (arma, portão), 2000 (objeto) |
| Textura | 32 a 128 px, 16 cores | 128 px (itens e armas) ou 256 px (o resto), 256 cores |
| Voz | mono 11025 Hz | mono 24000 Hz |
| Resolução da IA de modelagem | 96 | 128 |

A medida (altura ou maior lado), a dica para a IA de imagem e o jeito de modelar são os mesmos. A **Montagem** na cena do Studio é só do PS1. No PS2, o build gera `src/modelos_ia.c` com os objetos que já têm malha. Ver [ps2/COMO_CRIAR_JOGOS_PS2.md](ps2/COMO_CRIAR_JOGOS_PS2.md).

## Personagem humano por IA (só no PS2)

Os tipos **Personagem humano por IA** e **Monstro por IA** fazem o personagem inteiro pelas IAs locais, sem baixar modelo
pronto: o corpo é a malha que a IA de modelagem fez da imagem (não as peças de um personagem pronto), e mesmo assim ele
anda, corre, pula, ataca e morre. Só aparecem na Produção IA da janela do PS2 (o PS1 não tem skin de vértices).

| Passo | Quem faz | O que sai |
|---|---|---|
| 1. A vista | FLUX.1-schnell (ou o SD 1.5 leve) | Gente: de frente, em **pose T** (os braços abertos). Cão e corvo: **de lado**, olhando para a esquerda (o corpo comprido aparece). Aranha: de frente, na altura dos olhos |
| 2. A malha | TripoSR (grade de 256), ou o Stable Fast 3D quando os pesos dele estão instalados (DT-117) | A malha da vista (~50 mil triângulos) |
| 3. A redução | código próprio (`Otimizacao.Reduzir`, por quádricas) | **até 4.500 triângulos** (o limite do personagem no PS2) |
| 4. A textura | código próprio | **256×256** (8 bits no jogo): a própria vista, projetada nos triângulos que a câmera da vista enxerga (um zbuffer próprio); os lados e as costas ficam com a cor de cada vértice que a IA de modelagem deu. Com o Stable Fast 3D vale o UV e a textura assada dele |
| 5. O esqueleto (rig) | código próprio (`IaRig`) | O esqueleto do personagem pronto escolhido em **corpo** (Humano: 11 ossos; Cão monstro: 12; Aranha gigante: 19; todos abaixo dos 30 da paleta da VU1) ajustado à malha |
| 6. Os pesos | código próprio | Cada vértice vai para o osso mais perto (o volume das peças do personagem pronto); perto de uma junta, divide entre os dois; depois os pesos se espalham pelos vizinhos da malha (uma difusão curta) e ficam **no máximo 2 ossos por vértice** (a regra do PS2) |
| 7. As animações | as do personagem pronto | Todas: parado, andar, correr, mirar, atirar, ser atingido, morrer e pular (gente); parado, andar, correr, atacar, ser atingido, morrer e pular (monstros). O pulo e o morrer não repetem |
| 8. O arquivo | código próprio (`IaGlb`) | `personagem.glb` na pasta do objeto: o jogador (`Ps2Personagem`) e os atores (`atores.json`) leem; o Blender também abre |

**O ajuste do esqueleto.** Na gente, a altura dá a escala; a largura da barriga põe os ombros; a mão (o ponto do braço mais
longe do ombro, na pose T ou A) dá a direção e o tamanho do braço; o centro de cada pé dá a direção e o tamanho da perna.
A diferença entre a pose da malha (os braços abertos) e a do personagem pronto (os braços para baixo) fica na matriz de
ligação: no "parado" os braços descem. Se a malha não parece um corpo de pé (ou nos bichos), o esqueleto do personagem
pronto é esticado pela caixa da malha em X, Y e Z. Os bichos vistos de lado ainda são nivelados (a inclinação que encosta
mais pontos no chão) e alinhados (a direção principal do corpo vira a frente).

**Na aba.** Escolha o tipo, o **corpo** e o **motor**, rode as Imagens e a Modelagem. O texto da Modelagem diz os
triângulos, os ossos, as animações e como o esqueleto foi ajustado. Depois:
- **🎮 Usar como jogador**: o `personagem.glb` vira o `assets/personagem/personagem.glb` do projeto;
- **👾 Usar como ator** (com o nome): vai para `assets/atores/<nome>.glb` e o `atores.json` aponta para ele; um ator com o
  mesmo nome (pronto ou não) é trocado. No Lua: `ps2.entidade_ator(n, "nome")`. O ator sai com **até 2.000 triângulos**
  (o rig é refeito da mesma malha da IA em ~1 s, no `ator.glb` da pasta): cada ator vai no programa e é copiado na RAM ao
  iniciar, e com 3 atores de 4.500 triângulos e o jogador os pacotes do quadro não couberam na RAM (medido no PCSX2).

A prévia mostra a malha parada (o personagem pronto anima na prévia; o personagem por IA anima no jogo e no Blender).

**Pela linha de comando** (as IAs fora do repositório: a variável `PS1_IA_DIR` aponta a pasta `tools/ia`):

```
ps1cli ia objeto jogador projects_ps2/OFarolDaIlhaCinza --nome "Jogador" --imagem "a young sailor in a yellow raincoat" --tipo PersonagemIa --esqueleto Humano --altura 1.75 --semente 11 --etapas imagens,modelagem --jogador
ps1cli ia objeto cao_monstro projects_ps2/OFarolDaIlhaCinza --nome "Cão monstro" --imagem "a rotten monster dog" --tipo MonstroIa --esqueleto "Cão monstro" --semente 21 --etapas imagens,modelagem --ator cao
ps1cli ia rig malha_ia.json imagem.png saida.glb --esqueleto Humano --altura 1.75
```

O `ia rig` refaz só o rig e o .glb de uma malha que a IA de modelagem já fez (segundos). `--triangulos N` (de 100 a 4.500;
o padrão é 4.500) muda o limite da redução: menos triângulos para o jogo que não cabe no FPS (o jogador do Farol tem 2.000).

**Tempo neste PC** (o FLUX e o TripoSR de verdade; `Ps2PersonagemIaTests.RealAIsMakeARiggedHuman` e a geração do Farol):

| Etapa | Tempo |
|---|---|
| A vista (FLUX, 512×512, 4 passos) | ~36 s |
| A malha (TripoSR, grade de 256) + a redução, a textura, o rig e o .glb | ~59 s (o rig e o .glb sozinhos: ~1 s) |
| **Um personagem inteiro** | **~1,5 a 2 min** (os 4 do Farol: 124, 114, 97 e 104 s) |

**Os personagens do Farol** foram feitos assim (`projects_ps2/OFarolDaIlhaCinza/assets/ia/`): `jogador`, `fantasma_faroleiro`,
`cao_monstro` e `aranha_gigante` (o narrador não tem corpo no jogo, só a voz). A lista fica no `personagens_ia.json` do Farol e
eles vão para a ISO de teste do console (`ps1cli ps2 iso-teste --personagens projects_ps2/OFarolDaIlhaCinza`). **No jogo do Farol
desde 20/10 (DT-130):** o jogador refeito com 1.400 triângulos (2.000 até a junção de 20/10, quando o percurso passou a andar com 3 jogadores remotos; os outros jogadores usam o companheiro, o mesmo marinheiro com 300) (a modelagem de novo na mesma vista e o `ps1cli ia rig ...
--triangulos 2000`, em `assets/personagem/personagem.glb`) e os 3 atores de `assets/atores` (até 2.000 cada), com a
mandíbula no jogador e no faroleiro (DT-180) e o `"skinNaBorda": "vu1"` do projeto; o percurso do FPS passa a 60 fps.

**O andar e as mãos dos humanos da IA (20/10, DT-130).** O rig escolhe o giro do antebraço pelo plano da mão medido na malha:
no "parado" a mão fica de lado, com a palma para a coxa (antes descia com a orientação da pose T, aberta para a frente ou para
trás). E os humanos da IA (o esqueleto Humano ou Soldado) andam com clipes de gente (`CharacterPresets.HumanClipsNaturais`): o
joelho dobra no balanço, o quadril desce na pisada, o quadril e os ombros giram ao contrário e o braço balança com o cotovelo;
os mesmos nomes e quadros dos clipes do pronto, que continuam valendo para os prontos do Studio e do PS1.

**O editor de personagem (item 53, feito em 18/10).** O personagem por IA agora passa pelo **esqueleto de edição**
entre o rig e o .glb (`Producao/Editor/EsqueletoEdicao.cs` e `ReducaoConsole.cs`): o detalhado (58 ossos na gente, com os
5 dedos de 3 falanges, o pulso, o pescoço, a mandíbula, o peito e a barriga; o quadrúpede, o monstro e o voador) fica no
Studio, e o .glb leva a redução (os mesmos 11 ossos e os mesmos pesos do rig, conferido nos testes, mais o osso
"Mandíbula" desde 18/10: a boca mexe nas falas, DT-180). A
Modelagem grava também o `edicao.json` da pasta, que a aba **🧍 Editor de personagem** abre. Lá: tocar numa parte e
pedir a mudança da malha (o Qwen escreve uma lista de operações que o Studio confere) ou só da textura dela (o FLUX/SD
repinta com a máscara da parte: `sd-cli -i textura --mask mascara --strength`); os encaixes; o cabelo e a barba como
peças presas à cabeça; as sobrancelhas e as rugas na textura; as cores por faixa da paleta (pele, olhos, cabelo e pelos,
roupa 1, roupa 2: no PS2 uma CLUT por variação, no PS1 a cor da faixa no desenho); as expressões; as variações de NPC; a
biblioteca; o histórico. Ver [ps2/COMO_CRIAR_JOGOS_PS2.md](ps2/COMO_CRIAR_JOGOS_PS2.md) (seção 62) e
[ps2/ANALISE_PEDIDO_53_EDITOR_DE_PERSONAGEM.md](ps2/ANALISE_PEDIDO_53_EDITOR_DE_PERSONAGEM.md) (o que foi feito e o que ficou).

**Limites (o que não ficou bom):**
- a IA de modelagem vê uma vista só: as costas são adivinhadas (a cor dos vértices, sem a textura da vista) e o lado
  escondido de um bicho visto de lado também;
- **a aranha**: vista de frente, o TripoSR não separa as 8 patas na profundidade (de lado ela fica uma forma sem patas
  separadas) e as patas mexem pouco nas animações, porque o esqueleto esticado pela caixa não cai em cima delas. De lado ou
  de 3/4 a IA de imagem a desenha vista de cima, e a malha sai inclinada (DT-127);
- o esqueleto é o do personagem pronto: os dedos, o rosto e a capa não têm ossos próprios (a capa acompanha as coxas);
- no jogo todo ator ficava com 1,70 m de altura, pronto ou não (DT-126). **Resolvido em 18/10:** o .glb grava a altura
  pedida (o `extras.altura`) e o ator fica com ela; o `atores.json` pode trocar (`"altura": 0.9`); o jogador fica em 1,70 m.

## Ver, ouvir e acompanhar

- **Prévia 3D (aba Modelagem):** a malha gerada (ou o personagem inteiro) num Viewport. Arraste para girar e use a roda para aproximar. No personagem, o seletor **Animação** toca cada animação na prévia.
- **Ouvir (aba Áudio):** **▶** em cada fala toca a voz como ela vai para o PS1 (mono, 11025 Hz), pelo tocador do Windows.
- **Cronômetro:** durante a esteira, "⏱ Faltam ~… — etapa (n/4): o que a IA está fazendo — passou …". O tempo restante mistura duas contas (`IaTempos.Restante`):
  - **quanto cada etapa já levou neste computador:** aprendido a cada uso e guardado em `tools/ia/tempos.json`;
  - **o progresso real:** os passos do gerador de imagens, nas barras `s/it`. As barras de carregar o modelo (`MB/s`) só trocam o texto. Os trabalhadores de modelagem e de voz imprimem `PROGRESSO <fração>`.

  No começo pesa o histórico; perto do fim, o progresso. Assim o número não pula quando a IA demora para carregar.

## Onde fica

- **Os assets de cada objeto:** `projects/<jogo>/assets/ia/<objeto>/`:
  - `objeto.json`: a ficha, que liga as etapas;
  - `imagem.png`, `textura_original.png` e `icone.png`;
  - `textura.png` (64×64);
  - `malha_ia.json` (a malha da IA) e `malha.obj` (a low-poly, com cor por vértice);
  - `falaN.wav` e `falaN.vag`.
- **As IAs:** em `tools/ia/`, **fora do git**. São ~19 GB, instalados por `sh tools/ia_workers/instalar.sh`, que confere cada arquivo pelo SHA-256.
- **O nosso código:**
  - `src/Ps1Engine.Core/Producao/`: o orquestrador (`IaOrquestrador`), as ferramentas (`IaFerramentas`) e o pós-processamento (`IaPosProcesso`);
  - `tools/ia_workers/`: os trabalhadores Python da modelagem e da voz;
  - a aba: `Views/IaProducaoPanel` e `IaProducaoViewModel`.

## Como funciona (orquestrador)

- **Cada IA é um processo à parte:** o Studio não carrega nenhuma. Se uma IA falhar ou travar, o Studio continua de pé. Cada chamada tem limite de 10 min e pode ser cancelada.
- **Os limites do PS1 são garantidos pelo nosso código, não pela IA:**
  - a textura é a média de cada bloco, com paleta por corte na mediana;
  - a malha é simplificada (`MeshLod.Simplify`) e, se ainda passar de 120 faces, os menores triângulos saem;
  - o som vira mono e é reamostrado para 11025 Hz (`GameSounds.Resample`) antes de virar VAG.
- **O fundo da imagem:** é recortado por código próprio, preenchendo a partir das bordas o que é quase branco. **Não** usa o rembg, porque o modelo padrão dele (BRIA RMBG-2.0) é de uso não comercial.
- **Quando uma etapa falha:** a mensagem diz o porquê (por exemplo, o erro da placa de vídeo), e a ficha do objeto fica como estava.

## As IAs da placa AMD

O Stable Fast 3D (o 2º motor da Modelagem: UV aberto e textura assada, escolhido em "motor") e o Stable Audio Open (efeitos sonoros, nas abas de som do PS1 e do PS2) rodam no PyTorch da AMD. Ver [IAS_AMD.md](IAS_AMD.md).

## Licenças

Todas as IAs usadas **permitem vender os jogos**. As que foram analisadas e **não** entraram, e por quê:

| IA | Motivo |
|---|---|
| FLUX.1-dev | Não comercial |
| Qwen-Image-2.1 | Licença de pesquisa, não comercial |
| AudioCraft (MusicGen/AudioGen) | Pesos não comerciais |
| AllTalk TTS | AGPL, com o modelo XTTS não comercial e vozes de pessoas reais |
| BRIA RMBG-2.0 (padrão do rembg) | Não comercial |

## Prova

- **`IaProducaoTests`:** com um executor de mentira, que responde no formato de cada IA, os testes provam:
  - a textura 64×64 com até 16 cores e o ícone 32×32;
  - uma malha densa virando no máximo 120 faces, de pé no chão e com a altura pedida;
  - a voz estéreo de 24 kHz virando mono de 11025 Hz e VAG;
  - a esteira inteira, com os arquivos, a ficha e a pasta nova para o nome repetido;
  - os erros claros, a ordem das etapas e o cancelamento;
  - a Montagem: textura de 4 bits na biblioteca e o objeto com ela;
  - a aba no Studio: esteira, refazer a voz e pôr na cena.
- **`IaTiposTests`:**
  - cada tipo na sua medida, no seu limite de faces e com a sua textura (a porta sem a IA de malha);
  - o personagem a 1,6 m com as animações na nova escala e pintado pela imagem, e o monstro (aranha) com o perfil de inimigo;
  - o pontilhado;
  - a arma em pé para a mão;
  - o cronômetro: as barras de passos e de carga, a mistura das contas e o aprendizado dos tempos;
  - na aba: o cronômetro andando, a prévia 3D animando, ▶ tocando a fala e ✋ pondo a arma na mão do personagem.
- **`IaTiposTests.RealAIsMakeAKeyAndACharacter`:** com as IAs de verdade, "Chave Antiga de Ferro" saiu com 30 faces e 8 cm, e "Policial" (uniforme azul, a 1,7 m) com 192 faces nas peças e todas as animações.
- **`Ps2PersonagemIaTests`** (no gate `ps2`): com o executor de mentira (o TripoSR falso entrega um boneco em pose T), o humano sai com 11 ossos ajustados pelas medidas, 8 clipes (o pulo e o morrer sem repetir), no máximo 2 ossos por vértice, a textura 256 da vista e, no "parado", as mãos abaixo dos ombros; o cão pela vista de lado e pela caixa; o Stable Fast 3D com a textura assada; o PS1 recusando o tipo; o ator trocado no `atores.json`. `RealAIsMakeARiggedHuman`: com as IAs de verdade (`PS1_IA_DIR`), a vista em 36,2 s e a malha com o rig em 58,5 s.
- **`Ps2TesteConsoleTests.TestIsoWithTheAiCharactersOfTheLighthouseRunsWithoutThePc`:** a ISO de teste do console com o jogador e os atores do Farol, no PCSX2 com a BIOS do console, pelo disco.
- **`IaProducaoTests.RealAIsProduceAPs1ReadyObject`:** com as IAs de verdade instaladas, a esteira inteira de "uma lanterna antiga enferrujada" deu "Lanterna antiga" com 105 faces, textura de 10 cores e 2 falas com voz, em ~1,5 min.

## Limites

- **Qualidade:** a IA pode errar o objeto. Por isso cada etapa tem "refazer" e a semente pode ser trocada. O que é garantido são os limites do PS1, não a qualidade do objeto.
- **Ideação:** o modelo de texto é pequeno (1,5B). Às vezes o pedido de imagem sai em português, e o FLUX entende pior; dá para corrigir o campo antes das Imagens.
- **Personagem e monstro (os tipos de peças):** o corpo é o do modelo escolhido, e só as cores vêm da IA. A forma exata da imagem (um chapéu, uma cauda) não aparece. No PS2, os tipos **Personagem humano por IA** e **Monstro por IA** usam a malha da própria IA, com o esqueleto ajustado por código próprio (nenhuma IA de rigging foi usada: as que existem não têm licença que permita vender ou pedem NVIDIA).
- **A IA nem sempre acerta o tamanho real:** quem manda é a medida do tipo, ou a que você digitar.
- **Malha:** fica com a cor por face. A textura 64×64 vai junto, aplicada pela projeção em caixa do Viewport.
- **Falas:** ficam em VAG na pasta do objeto. Tocar a fala no jogo, ao examinar o objeto, ainda não está ligado.
