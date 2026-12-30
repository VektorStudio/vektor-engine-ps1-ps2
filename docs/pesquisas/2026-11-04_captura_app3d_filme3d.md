# Estudo: melhorar o app 3D, o Filme 3D e a captura pela webcam (04/11/2026)

Pedido 2 do usuário, item 13 e 15 (os estudos) e a continuação do item 14 (a webcam, já feita). Este estudo junta o que
foi medido hoje com o que as fontes dizem, separando o que é medido do que é publicado. Nada aqui foi instalado além do
MediaPipe da webcam.

## 1. O que já existe

- **App 3D (a captura pelo celular, item 54/57):** o app Android `tools/ps2_captura_android` (MediaPipe no celular,
  ARCore, as 3 voltas e as ~99 fotos) e o pipeline do PC `tools/captura_pc` (COLMAP e OpenMVS para o Modelo 3D exato). O
  teste com uma pessoa de verdade espera o usuário (DT-390 a DT-395).
- **Filme 3D (item 54):** o vídeo do celular vira a animação do personagem no PS1 e no PS2 (`src/Ps1Engine.Core/Filme3d`).
- **Webcam (item 14, feito hoje):** `tools/captura_webcam/webcam_bvh.py` (MediaPipe Pose → .bvh) e o `CapturaPs1` (o .bvh
  → as 11 peças do PS1). **Medido:** 8 s de vídeo 1080p em 8,4 s na CPU (Ryzen 7 5700X), 373 MB de RAM.

## 2. A captura pela webcam: o que melhora

| Melhoria | O que é | Fonte | Licença | Custo | Recomendação |
|---|---|---|---|---|---|
| Filtro 1€ (One Euro) no lugar da média exponencial | Filtro passa-baixa com o corte que sobe com a velocidade: tira o tremido parado sem atrasar o movimento rápido. Os parâmetros: o corte mínimo (começar em 1 Hz) e o beta (começar em 0) | Casiez, Roussel e Vogel, CHI 2012 | Código de referência do autor no GitHub (a licença do repositório: a conferir antes de copiar; a fórmula é curta e pode ser escrita do zero) | P | **Fazer primeiro**: o tremido dos pulsos e dos tornozelos é o defeito visível de hoje |
| Pé travado no chão | Quando o pé quase não anda e está perto do chão, ele fica parado (o "pé que escorrega") | Ideia; o MediaPipe não dá o contato com o chão (a nossa leitura das fontes) | Código próprio | M | Depois do filtro; o PS1 já tem o IK dos pés no jogo (DT-190) e pode reaproveitar a conta |
| Confiança por ponto | Ignorar ou suavizar mais os pontos com pouca visibilidade (o MediaPipe dá a visibilidade de cada ponto) | Pôster da Eurographics de 2026 sobre captura por vídeo: o 1€ com peso pela confiança | — | P | Junto do filtro |
| Uma pessoa só no quadro | Com várias pessoas, o mundo do MediaPipe piora; a profundidade fica ambígua com a pessoa muito perto da câmera | Tutorial sobre os pontos do mundo (fonte única; a conferir) | — | — | Escrever no manual: uma pessoa, de corpo inteiro, a 2 ou 3 m |

**Limite que não se resolve com uma câmera:** a profundidade é a estimativa da rede, não uma medida. Movimentos para a
frente e para trás da câmera saem piores que os de lado. Com 2 ou mais câmeras, o FreeMoCap (já estudado no projeto) é o
caminho.

## 3. O Filme 3D (o vídeo do celular → o movimento)

| Modelo | O que entrega | Licença | Roda aqui? | Recomendação |
|---|---|---|---|---|
| SAM 3D Body INT8 (já baixado, ComfyUI nativo) | O corpo 3D por quadro → BVH | SAM License (comercial sim, proíbe uso militar); o corpo MHR é Apache-2.0 | Não medido (o teste falta) | **Medir primeiro**: os pesos já estão no disco; o retarget para as 11 peças agora existe (`CapturaPs1`) |
| GVHMR (SIGGRAPH Asia 2024) | O movimento no mundo (com a gravidade) de um vídeo de uma câmera | Os pesos: só pesquisa, sem uso comercial (segundo uma cópia no Hugging Face; o LICENSE do repositório oficial não foi lido). Usa o SMPL/SMPL-X, que exige cadastro no Max Planck e não pode ser redistribuído | Não testado | **Fora**: o jogo é comercial, e o SMPL já foi recusado em 02/11 pela licença |
| MediaPipe (o mesmo da webcam) | Os 33 pontos por quadro | Apache-2.0 | **Sim, medido** (seção 1) | Já serve de base; com o filtro 1€, vira o caminho barato do Filme 3D no PC |

## 4. O app 3D (o corpo da pessoa → o modelo)

| Caminho | O que entrega | Licença | Recomendação |
|---|---|---|---|
| A fotogrametria de hoje (COLMAP + OpenMVS, as fotos do app) | A malha exata da pessoa | AGPL no OpenMVS (aceita pelo usuário só nesse uso, item 57) | Manter; falta o teste real (DT-394) |
| LHM (2025, uma imagem → humano animável em segundos) | O corpo com textura, pronto para animar | O código mostra Apache no repositório; a licença dos pesos não foi confirmada, e ele depende do SMPL-X (cadastro no Max Planck) | **A conferir antes de qualquer teste**; se depender do SMPL-X para rodar, fica fora como o GVHMR |
| O corpo base do MakeHuman (feito hoje, `tools/modelos_padrao`) com a pele e a roupa por peça | O corpo limpo para o PS1 e o PS2 | CC0 | O caminho seguro para o modelo do jogo; a foto do app pode dar as medidas (a altura, os ombros) para ajustar o macro do MakeHuman |

## 5. A ordem sugerida (precisa do aval do usuário para cada item novo)

1. O filtro 1€ e a confiança por ponto no `webcam_bvh.py` (P). Mede-se o tremido antes e depois, no mesmo vídeo.
2. Medir o SAM 3D Body com um vídeo de 3 a 5 s (a memória, o tempo e a comparação com o MediaPipe), como a fila do
   `IA_LOCAL_MAPA.md` já pede.
3. O pé travado no chão (M).
4. O app 3D: as medidas da foto para o macro do MakeHuman (M), depois do teste real do app (DT-394).

## Fontes

- [1€ Filter, a página do autor (Casiez)](https://cristal.univ-lille.fr/~casiez/1euro)
- [OneEuroFilter, o código de referência](https://github.com/casiez/OneEuroFilter)
- [O pôster da Eurographics SCA 2026 sobre captura por vídeo](https://eprints.bournemouth.ac.uk/42215/1/VA_SCA2026_Poster.pdf)
- [MediaPipe Pose Landmarker (Python)](https://developers.google.cn/mediapipe/solutions/vision/pose_landmarker/python)
- [Os pontos do mundo e os da imagem no MediaPipe](https://theneuralbase.com/mediapipe/learn/beginner/world-landmarks-vs-image-landmarks/)
- [GVHMR, o repositório oficial](https://github.com/zju3dv/GVHMR) e [a cópia dos pesos no Hugging Face](https://huggingface.co/ryanrudes/gvhmr)
- [LHM, o artigo](https://arxiv.org/abs/2503.10625v1) e [o repositório](https://github.com/pengaq/LHM)
