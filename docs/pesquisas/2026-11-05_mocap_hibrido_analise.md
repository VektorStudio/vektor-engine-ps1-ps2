# O estúdio híbrido de captura (webcam + celular): o que já existe, o que entra na fila e o que fica de fora

**Data:** 05/11/2026. **Pedido:** um prompt de "estúdio híbrido de MoCap, fotogrametria e rig facial/corporal", colado
pelo usuário. Ele pediu: ignorar o que já existe e permitir o que falta, quando for bom, inovador e melhor do que já tem.

**O critério:** o projeto faz jogos de PS1 e PS2. Um item só entra se melhorar o que chega ao console ou o trabalho de
quem faz o jogo. Os limites medidos na engine:

- **PS1:** personagem de peças rígidas, sem morphs, até 1.500 triângulos (`CharacterBuilder.MaxTriangles`).
- **PS2:** 30 ossos pelo skin da VU1 (`PERS_OSSOS_VU`; acima disso o skin vai pelo EE), 13.500 vértices (4.500
  triângulos), 8 morphs com 2 ativos por vez (`personagem.h:21-24`).

Na GPU do PS1 e no GS do PS2 não existe mapa de normais por pixel, nem sombreamento de pele, nem refração.

## O que já existe (ignorado, como pedido)

| Item do prompt | Onde já está |
|---|---|
| Rosto: Face Landmarker, as 52 feições ARKit, íris, piscar | `Filme3dActivity.kt`, `Filme3d.kt` (`Feicoes52`, `OlharIris`); feição → morph do PS2 em `Filme3dPersonagem.PesoDoMorph`; `jawOpen` → osso da mandíbula (PS1 e PS2) |
| Mãos: 21 pontos, 2 mãos, dedos no rig | `Filme3dActivity.kt` (`HandLandmarker`); `Filme3dPersonagem.cs`; `Personagem_TesteDedos` (PS2) |
| Filtro 1€ (One Euro) | `FiltroUmEuro` (`Captura.cs`), `Filme3dAssar.SemAtraso` (ida e volta, sem atraso) |
| Expressões pela grade de caneta, mandíbula, morphs do PS2 | `grade.py`, `expressoes.py` (DT-136), DT-180 |
| IK (dois ossos, olhar, pé na rampa) | `engines/ps2/modelo3d/src/ik.c`, `ik_rampa.c`; o pé travado no `.SKEL32` limpo |
| Fotogrametria 360° com textura | `tools/captura_pc/fotogrametria.py` (COLMAP + OpenMVS); desde 05/11, o recorte do fundo, o rosto riscado e a webcam |
| Desiluminação simples da textura | `tirar_luz()` em `tools/captura_pc/textura.py` |
| Exportação GLB, BVH (webcam), FBX pelo Blender | `glb.py`, `webcam_bvh.py`, `tools/ps2_personagem/exporta_fbx.py` |
| Esqueleto por cima do vídeo (no celular), pose ao vivo no PS2 | `Blocos.kt` (`LinhasView`), `pose_ao_vivo.bin` (`Ps2PoseAoVivo.cs`) |
| Roupa em peças separadas, mechas rígidas | regra 14; `tools/asset3d/pecas/montar_personagem.py` |
| Profundidade monocular (Depth-Anything V2) | no relevo do terreno do PS2 (`Ps2Relevo.cs`) |

## A fila (o que falta e vale a pena), na ordem

| # | O quê | Por que vale para o PS1/PS2 | Tamanho | Riscos |
|---|---|---|---|---|
| M1 | **Pele escondida sob a roupa sai da malha** (as faces do corpo cobertas pela roupa de cima, achadas por raios da superfície da roupa para dentro) | Ganha triângulos de graça no orçamento (PS1 até 1.500, PS2 até 4.500) e acaba com a pele furando a roupa ao animar | M | A borda da manga e da gola: tirar só o que fica coberto em todas as poses do clipe |
| M2 | **Física secundária ligada** (o Verlet que já existe, `CorrenteVerlet` e `FilmeCorrente_*`, preso a ossos de cabelo, rabo, casaco e acessório) | Hoje está escrito e só roda no autoteste. No PS2 é barato (poucos pontos por corrente); no PS1 vale para uma peça rígida pendurada (brinco, lanterna, corrente) | M | O custo por quadro: medir na rodada de FPS do gate (regra 5) |
| M3 | **A boca pela voz, por fonema, junto com o vídeo** (Whisper, que já está na máquina, dá as palavras com tempo; as palavras viram fonemas do pt-BR e os fonemas viram visemas; onde o vídeo perde a boca, como no P, no B ou no M, vale o áudio) | Diálogos com a boca certa no Hollow e no Farol. Hoje o `LipSync.cs` só mede o volume (4 visemas), e o filme só usa o `jawOpen` | M | O conversor de palavra para fonema em pt-BR é código próprio por regras; conferir com áudio gravado |
| M4 | **Duas câmeras ao vivo: a webcam do PC + o celular** (o celular já manda os 32 pontos por UDP; o PC roda o MediaPipe na webcam; os dois relógios casam por troca de tempo na rede, e as duas câmeras se calibram pelo próprio corpo, os mesmos pontos vistos dos dois lados) | A profundidade de verdade por triangulação, no lugar da estimativa de uma câmera só: o andar, o agachar e o braço para a frente saem certos | G | A calibração pelo corpo precisa de movimento; o atraso da rede Wi-Fi; provar com um vídeo de duas câmeras gravado |
| M5 | **O painel ao vivo no Studio** (o vídeo das duas câmeras com o esqueleto por cima, o personagem mexendo ao lado, os controles de suavização, a zona morta e a amplitude de cada feição) | Ver e calibrar antes de gravar; amplificar a expressão sutil, que no console some (os 8 morphs do PS2) | M | Depende do M4 para as duas câmeras; com uma só, já funciona |
| M6 | **Hair cards** (tiras de cabelo com a textura recortada pelo alfa, geradas por cima das mechas) | Cabelo com volume e ponta fina no PS2 (o recorte pelo alfa do DT-230 já existe) e no PS1 (a cor 0 transparente da textura) | M | O custo de triângulos: poucos cards bem colocados |
| M7 | **Exportar o clipe capturado como BVH e GLB pelo Studio** | Levar a animação capturada ao Blender para ajustar e trazer de volta | P | Nenhum: só gravar o que já se lê |
| M8 | **Twist bone no antebraço (só PS2)** | Acaba com o "pulso de bala embrulhada" ao girar a mão | M | Cabe no limite de 30 ossos? Conferir o esqueleto atual antes |

## O que fica de fora, e por quê

- **Fotometria estéreo pela tela do celular (mapa de normais dos poros):** o PS1 e o PS2 não usam mapa de normais por
  pixel. Assar como sombra na textura daria pouco na resolução do console (128 x 128). Fica a desiluminação que já existe.
- **NeRF e Gaussian Splatting:** não viram malha de console. A fotogrametria que já existe dá a malha.
- **FACS fino** (o orbicular da boca em 8 quadrantes, o prócero, o masseter, a língua em 3D, a oclusão dentária, os mapas
  de ruga): o PS2 tem 8 morphs com 2 ativos, e o PS1 nenhum. As 52 feições do ARKit já chegam e já viram morph pelo nome.
- **Íris com refração, umidade da córnea, carúncula, pupila que reage à luz:** o console não tem esse sombreamento.
- **Coluna em vértebras, patela deslizante, pé em 3 pontos, tremor de mão:** passa dos 30 ossos do PS2 e das peças do PS1.
  O IK de pé que existe basta.
- **Live Link para o Unreal, USD e Alembic:** o destino é o PS1 e o PS2, não o Unreal; o BVH e o GLB (M7) cobrem o Blender.
- **Desiluminação por IA:** a que existe (`tirar_luz`) já serve para a textura reduzida do console; uma IA a mais não
  mudaria o que se vê numa textura de 128 x 128.
- **Kalman:** o 1€ ida e volta (`SemAtraso`) já tira o tremor sem atraso nos clipes gravados.
