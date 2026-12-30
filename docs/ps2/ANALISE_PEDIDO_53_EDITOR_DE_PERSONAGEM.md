# Item 53 — O editor de personagem por partes e por conversa (2026-10-17)

Pedido do usuário em 2026-10-17: pôr objetos no personagem no viewport; tocar numa parte do modelo e abrir uma conversa
em que um pedido escrito muda **só aquela parte** (a malha ou a textura), mantendo o resto; e um esqueleto padrão
detalhado para editar humanos, NPCs, monstros e animais (cabeça, pescoço, ombros, braços com tríceps, bíceps, antebraço,
pulso, mão e dedos, barriga, coxas, pernas, pés e dedos dos pés). **O esqueleto detalhado é só para editar no Studio**:
o que vai para o console é reduzido aos limites de cada engine. O usuário pediu para levar ao PS1 o que fizer sentido e
para expandir onde ajudar. A meta dele: fazer um jogo em 5 a 10 meses ou menos.

## O que já existe

- **A arma na mão** no Studio do PS1 (`PutWeaponInHand`) e, no PS2, a arma que vem com o personagem `.glb`.
- **Os personagens de peças rígidas** do PS1 (`CharacterPresets`: Tronco, Cabeça, braços, coxas e canelas, com as
  animações prontas) e **o personagem com esqueleto** do PS2 (`Ps2Personagem`: até 30 ossos, 2 por vértice, ~4.500
  triângulos).
- **As IAs locais:** o FLUX (imagens), o TripoSR e o Stable Fast 3D (malhas, este esperando os pesos, DT-117) e o Qwen (texto).
- **Em andamento:** o rigging automático dos humanos feitos pela IA (sessão dos humanos); o morph pela VU1 (DT-102).

## O que entra (53a a 53e)

| Parte | O que é | Como fica nos consoles |
|---|---|---|
| **53a** O esqueleto padrão de edição | Um esqueleto detalhado com nomes fixos em português, em 4 famílias: **humano/NPC** (cabeça, mandíbula, pescoço, ombros, braço, antebraço, pulso, mão, os 5 dedos com 3 falanges, peito, barriga, quadril, coxas, joelho, canela, tornozelo, pé, dedos do pé), **quadrúpede** (coluna em 4 partes, pescoço, cabeça, mandíbula, as 4 patas com 3 partes e o pé, cauda em 4 partes), **monstro** (o humano com braços, asas e caudas a mais, ligados por encaixes) e **voador** (asas em 3 partes). O tríceps, o bíceps, a barriga e outras massas são **regiões de edição** presas ao osso (para o "engrossar o bíceps"), não ossos | **Redução automática** no build: PS2 → até 30 ossos e 2 pesos por vértice (os dedos viram a mão, as falanges somem, a coluna junta); PS1 → as peças rígidas (cada vértice vai para a peça de maior peso). O orçamento de cada console é conferido antes de gravar |
| **53b** Os encaixes (sockets) | Pontos com nome no esqueleto (mão D/E, costas, cintura, cabeça, ombros, pés) e arrastar um objeto do viewport (ou um objeto da Produção IA) para o encaixe; o objeto segue o osso nas animações | PS1: generaliza a arma na mão (cada encaixe vira a peça do osso). PS2: o objeto preso ao osso no ator/personagem |
| **53c** A conversa da textura | Tocar numa parte, escrever o pedido ("camisa rasgada", "cicatriz no rosto") e a IA de imagem repinta **só a região da textura daquela parte** (a máscara sai do UV dos vértices da parte), com o resto da textura intacto | A textura sai já nos limites (PS1: 4/8 bits; PS2: 4/8 bits, até 256×256) |
| **53d** A conversa da malha | O mesmo, mas na forma: o Qwen transforma o pedido em operações conferidas (escalar, alongar, engrossar ou afinar, inclinar, suavizar, subdividir ou reduzir, espelhar, pôr uma peça da biblioteca ou gerada pela IA, tirar uma peça), aplicadas só nos vértices da região pelos pesos do esqueleto de edição, com a borda suavizada | Depois de cada mudança, o orçamento do console é refeito: se passar, a malha é reduzida ou a mudança é recusada com o motivo |
| **53e** O que acelera o trabalho (as expansões) | O histórico com desfazer e o antes/depois de cada conversa; espelhar a mudança para o outro lado; a biblioteca de partes (guardar uma cabeça ou uma arma e reusar); **as variações de NPC** (gerar N moradores diferentes de um só, trocando as proporções, as cores e os acessórios, dentro do orçamento); as expressões do rosto pela conversa (com o morph da DT-102 no PS2 e a troca de UV/mandíbula no PS1, ligadas ao lip-sync do 52b) | Tudo no Studio; o console recebe o resultado reduzido |

### 53f — A aparência (pedido do usuário, 2026-10-17: "cabelos, rosto, orelhas, cor de pele, cor dos olhos, sobrancelhas, barba, cavanhaque, etc.")

| O quê | Como se edita no Studio | Como vai ao console |
|---|---|---|
| **Cabelo** (estilo: careca, curto, raspado, longo, rabo, coque, trança, moicano, cacheado; o comprimento, o volume e a cor, com mechas) | Uma peça própria presa à cabeça (casca de poucos polígonos com a textura de mechas), escolhida numa lista ou pedida pela conversa (53d) e gerada pela IA quando não existe | PS2: casca com textura de 4/8 bits e alfa (as pontas recortadas); PS1: casca com textura de 4 bits. Conta no orçamento do personagem |
| **Rosto** (o formato: redondo, quadrado, fino; a testa, as maçãs, o nariz, a boca e os lábios, o queixo, a mandíbula; a idade e as rugas) | Regiões de edição do rosto com controles deslizantes e pela conversa | Fica na malha e na textura (sem custo de osso); no PS2 as expressões vão pelo morph (DT-102) |
| **Orelhas** (tamanho, formato, pontudas para elfo/monstro, brinco pelo encaixe) | Região de edição presa à cabeça + encaixe da orelha | Na malha |
| **Cor da pele** (tons de uma paleta ampla e livre) | Troca de tom preservando a luz e a sombra da textura | **Pela paleta (CLUT):** as cores da pele ficam numa faixa própria da paleta, e trocar o tom é trocar só essas entradas, sem refazer a textura nem gastar VRAM a mais (nos dois consoles) |
| **Olhos** (a cor da íris, o tamanho, o formato, o branco, os cílios) | Região própria da textura do rosto, com a cor pela paleta | Faixa própria da paleta (a troca da cor custa só a paleta); o olhar segue o "olhar para" do PS2 |
| **Sobrancelhas** (grossura, formato, cor) e **pelos do rosto** (barba cheia, barba por fazer, cavanhaque, bigode, costeletas) | Camadas pintadas na textura do rosto; a barba longa pode ser uma peça como o cabelo | Na textura (camada achatada) ou peça com alfa; a cor pela paleta, junto do cabelo |
| **Marcas** (cicatrizes, tatuagens, sardas, pintas, maquiagem, sujeira, sangue) | Camadas na textura, pela conversa da textura (53c) | Na textura |
| **Roupas e acessórios** (camisa, calça, botas, luvas, chapéu, óculos, máscara, mochila) | Camadas da textura ou peças pelos encaixes (53b) | Textura ou peça, dentro do orçamento |

Com a paleta separada por faixas (pele, olhos, cabelo e pelos, roupa 1, roupa 2), as **variações de NPC** do 53e trocam
as cores de graça: o mesmo modelo e a mesma textura com várias paletas viram moradores diferentes, no PS1 e no PS2.

## O que não entra (ou vem depois)

- O esqueleto detalhado **não vai** para o console (pedido do usuário e os limites: 30 ossos no PS2, peças rígidas no PS1).
- A IA não "inventa" malha nova dentro da parte sem prova: a mudança estrutural é sempre uma lista de operações que o
  Studio conhece e mostra antes de aplicar. Peça nova grande (um braço a mais, um capacete) vem da Produção IA como
  objeto e entra pelo encaixe.

## Ordem e dependência

O 53 começa **depois** da sessão dos humanos feitos pela IA (o rigging automático é a base do 53a), em cima do ramo
dela, para não haver duas sessões mexendo no mesmo personagem. A ordem: 53a → 53b → 53c → 53d → 53e. Cada parte com os
testes do C# (o resultado conferido por uma conta à parte), os testes de janela e, no fim, o personagem editado rodando
no emulador de cada console (o PS2 com a regra do FPS).

## O que foi feito (2026-10-18)

Tudo de 53a a 53f, nas duas janelas (a aba **🧍 Editor de personagem**: no PS2 em 🧱 Modelos 3D; no PS1 ao lado da 🤖
Produção IA) e pela linha de comando (`ps1cli editor`). A regra fica em `src/Ps1Engine.Core/Producao/Editor/`. Como usar:
[COMO_CRIAR_JOGOS_PS2.md](COMO_CRIAR_JOGOS_PS2.md), seção 62.

| Parte | O que ficou | Onde |
|---|---|---|
| 53a | O esqueleto de edição: o humano com 58 ossos (os 5 dedos de 3 falanges nas duas mãos, pulso, pescoço, mandíbula, ombros, peito, barriga, joelho, tornozelo, pé, dedos do pé), o quadrúpede (27: a coluna e a cauda em 4, as patas em 3 e o pé), o monstro (o humano com asas, cauda e braços a mais) e o voador (as asas em 3); 34 regiões na gente (bíceps, tríceps, barriga, peitoral, costas, glúteo, panturrilha e o rosto: testa, nariz, boca, queixo, maxilar, maçãs, olhos, sobrancelhas, orelhas; o rosto medido pela caixa da cabeça). Ele nasce do rig do `IaRig` e da malha; os pesos de edição repartem o peso de cada osso do console entre os ossos de edição dele, então a redução de volta dá **exatamente** os pesos do rig (conferido contra o `IaRig.Fazer` rodado à parte). O personagem por IA já passa por ele (o `IaHumano` e a Modelagem gravam o `edicao.json`). A redução: PS2 até 30 ossos e 2 pesos (os extras escolhidos seguem o pai nas animações); PS1 as peças rígidas (cada triângulo na peça de maior peso, a mandíbula como peça para o lip-sync) | `EsqueletoEdicao.cs`, `ReducaoConsole.cs`, `ConstrucaoConsole.cs` |
| 53b | Os encaixes (mãos, ombros, pés, orelhas, cintura, costas, cabeça; nos bichos, cabeça, costas, pescoço e cauda). Prender um objeto da Produção IA; arrastar a peça no Viewport até outro encaixe muda de lugar. No PS2 a peça entra na malha com peso 1 no osso do encaixe (a espada acompanha a mão em todos os quadros do andar: conferido); no PS1 entra na peça do osso do encaixe (o `PutWeaponInHand` generalizado, sem peça a mais: o orçamento da mistura de animações do BLENDTEST; o escudo fica no encaixe pela pose do rig, conferido) | `Encaixes.cs` |
| 53c | A repintura só da parte: a máscara pelo S,T dos triângulos da parte (alargada 2 texels e suavizada), o pedido traduzido para o inglês pelo Qwen, o `sd-cli` com `-i`, `--mask` e `--strength` (o FLUX ou o SD 1.5) e a colagem: fora da máscara os texels ficam **idênticos** (conferido texel a texel) | `ConversaEditor.cs` |
| 53d | A conversa da malha: um intérprete próprio das frases comuns em português (engrossar, afinar, alongar, encurtar, maior, menor, inclinar, suavizar, subdividir, reduzir, os dois lados; "um pouco"/"muito") e, quando ele não entende, o Qwen (o Coder 14B quando instalado) com a resposta presa a um esquema JSON. As 11 operações são conferidas (a operação, a parte, a faixa do valor, o eixo, a peça) e mostradas antes de aplicar; nos vértices da parte pelos pesos, com a borda suavizada; alongar o braço leva o cotovelo do rig; subdividir e reduzir não abrem buraco; o orçamento do destino é conferido (e o "✂ Caber" reduz) | `MalhaOps.cs`, `ConversaEditor.cs` |
| 53e | O histórico (desfazer, refazer e o antes/depois), o outro lado, a biblioteca de partes (`assets/biblioteca_partes/*.peca.json`; guardar uma parte do corpo ou uma peça e pôr em outro), as variações de NPC (as proporções, as cores e os acessórios, no orçamento, iguais com a mesma semente) e as expressões (boca aberta, sorriso, bravo, surpresa, olhos fechados; viram alvos de morph do .glb que o leitor do PS2 entende: `ps2.morph_pesos`; no PS1 a boca mexe pela peça da mandíbula) | `Acelerar.cs` |
| 53f | O cabelo (9 estilos, o comprimento, o volume e a cor, com mechas) e a barba (por fazer, cheia, cavanhaque, bigode, costeletas) como peças presas à cabeça; as sobrancelhas e as rugas pintadas na textura (os texels pintados passam para a faixa do cabelo); o rosto e as orelhas pelos controles; e a **paleta por faixas** (pele 0-47, olhos 48-63, cabelo 64-111, roupa 1 112-159, roupa 2 160-207, o resto 208-254 e o branco 255). As peças ganham um pedaço livre da textura, então também trocam de cor pela paleta. Os prontos do Studio ganham as cores assadas numa textura de 64 | `Aparencia.cs`, `PaletaFaixas.cs`, `EditorDemo.cs` |

**No console.** PS2: o .glb leva a textura em índices e uma CLUT por variação (`extras.paleta_faixas`); o jogo guarda uma CLUT
de 1 KB por variação na VRAM e troca só o TEX0 (`ps2.paleta(k)` no jogador; `ps2.entidade_paleta(n, k)` em cada ator, cada um
com a sua); autotestes `PALETATELA` (a textura desenhada com as paletas 0 e 1, lida da tela: cada pixel é a mesma entrada
nas duas) e `PALETAJOGO`. PS1: o personagem do PS1 é de cor por triângulo (sem textura), então a "paleta" é a cor de cada
faixa trocada no desenho (o `pad` do triângulo é a faixa; cada inimigo do mesmo modelo nasce com uma variação); autoteste
`PALETATEST` (a mesma conta inteira do Studio). As rodadas próprias dos gates: **editor de personagem (53)** no `ps2` (o
herói editado como jogador pelo disco, com 4 paletas, e 2 atores) e no `emulator` (o herói editado como o Jogador do
MeuJogoPS1: `CHARTEST` com as peças e os triângulos certos, `CHARDRAW`, `LIPSYNCTEST`, `PALETATEST`).

**A prova com as IAs de verdade (18/10, neste PC).** Um pescador feito pela Produção IA (FLUX + TripoSR, ~70 s) abriu no
editor. O Qwen2.5-1.5B errou o pedido "engrossa os dois bíceps um pouco" (respondeu "alongar 200%") e não traduziu o pedido
de imagem: daí o intérprete próprio (que acerta esse pedido sem IA) e o Coder 14B por padrão quando instalado (ele acertou
"deixa como o braço de um lutador de boxe": engrossar o braço, alongar 10%, afinar o antebraço e o pulso, os dois lados, em
~46 s, e traduziu "suéter vermelho rasgado" para "red sweater with a tear on the chest"). O FLUX repintou só a máscara em
~34 s. Achado: nesse pescador o rig caiu no ajuste pela caixa (os braços da imagem não ficaram em T) e vários vértices da
cabeça ficaram com o peso do tronco; a parte "Peito" pegou a cabeça. O editor avisa quando o rig foi pela caixa (DT-231).

**O que ficou para depois** (as dívidas DT-230 a DT-236 em [../DIVIDAS_TECNICAS.md](../DIVIDAS_TECNICAS.md)): as pontas do
cabelo recortadas pelo alfa no PS2 (DT-230); os pesos do rig pela caixa (DT-231, do `IaRig`); a escolha da variação de cor de
cada inimigo no PS1 pelo Studio (hoje em roda, DT-232); as expressões do PS1 além da mandíbula (pede o personagem do PS1 com
textura, DT-233); as paletas no desenho pelo ps2gl (DT-234); o arrastar de um objeto da Produção IA direto para o Viewport do
editor (hoje pela lista; arrastar a peça entre encaixes funciona, DT-235); e as animações dos ossos de edição (os dedos não
têm clipes: os prontos não animam dedos, DT-236).

**A RAM do Farol (a DT-130).** O que o 53 acrescenta à engine do PS2, medido com o `mips64r5900el-ps2-elf-size` (o
`modelo3d` do master `979b866` contra este ramo): +4,8 KB de código e +2,6 KB de dados fixos (~7,4 KB). A tabela do TEX0 de
cada paleta é alocada só quando o personagem tem paletas, então um jogo sem elas (o Farol) não paga a VRAM nem essa tabela.
A rodada do Farol no gate `ps2` já reprovava no master antes do 53 (o registro do gate da pasta principal, 18/10 00:57: o
jogo para depois do primeiro quadro e o vídeo pelo disco fica sem memória, com o heap em 15.906 KB): é a DT-130/DT-143, que
tem sessão própria.

## As dívidas do 53 resolvidas (2026-10-19)

Com a decisão do usuário de 19/10 ("faça tanto na engine do PS2, de acordo com as limitações do hardware, quanto na engine do
PS1 e suas limitações"), as DT-230 a DT-236 foram feitas (o detalhe e as provas em [../DIVIDAS_TECNICAS.md](../DIVIDAS_TECNICAS.md)):

| Dívida | PS2 | PS1 |
|---|---|---|
| DT-230 as pontas do cabelo | mechas com as pontas no alfa 0 da paleta (entrada 254) e o teste de alfa no desenho do jogador e dos atores (`CABELOTELA`) | o cabelo segue de cor por triângulo |
| DT-231 o rig pela caixa | o ajuste "pela forma" (pescoço, ombros, mãos fora da pose T) e a cabeça cortada no pescoço | (o mesmo rig é a base do PS1) |
| DT-232 a cor de cada inimigo | — | o campo "cor (variação)" no perfil do inimigo, o `RoomEnemy.palette` (`INIMIGOCORTEST`) |
| DT-233 o rosto com textura | (o PS2 usa o morph) | a TIM de 4 bits com uma célula de 32×32 por expressão, o `POLY_FT3` e a troca do U (`ROSTOTEST`) |
| DT-234 as paletas no ps2gl | a textura do jogador refeita pela CLUT da variação (`PALETATELA` no ps2gl) | — |
| DT-235 arrastar para o Viewport | a lista de objetos arrasta para o encaixe mais perto (as duas janelas) | (a mesma tela) |
| DT-236 os dedos e os ossos de edição | 6 ossos de dedo (18 ossos), os clipes `fechar_mao` e `apontar`, o pescoço e o ombro acompanhando (`DEDOSJOGO`) | uma peça por mão com os 4 dedos (14 peças), desligada por padrão (o orçamento da mistura de animações do `BLENDTEST`) |

As novas: DT-310 (os atores no ps2gl sem textura), DT-311 (os nomes das texturas no CD com 8 letras), DT-312 (a expressão
pelo roteiro do PS1) e DT-313 (o clipe do jogador pelo nome no Lua).

