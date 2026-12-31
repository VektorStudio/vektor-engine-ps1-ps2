# Avisos de terceiros do pipeline da captura e do app

O código de `tools/captura_pc` e do app `tools/ps2_captura_android` é do projeto. Ele usa (sem copiar o código deles):

| Peça | Licença | Como entra |
|---|---|---|
| NumPy, SciPy | BSD-3-Clause | bibliotecas do Python |
| Pillow | MIT-CMU (HPND) | biblioteca do Python |
| OpenCV (opencv-python-headless) | Apache-2.0 | lê o `.mp4` e o inpaint de Telea, quando está no Python |
| Blender 5.0 | GPL-2.0-or-later | programa de fora (`blender -b -P blender_ao.py`); nada do código dele vai no projeto |
| PyTorch (ROCm da AMD) | BSD-3-Clause | só para as IAs opcionais |
| transformers (Hugging Face) | Apache-2.0 | só para as IAs opcionais |
| Grounding DINO tiny (IDEA-Research) | Apache-2.0 | opcional, com o aval do download (o recorte do fone) |
| SAM 2.1 small (Meta) | Apache-2.0 | opcional, com o aval do download |
| LaMa em ONNX (Carve/LaMa-ONNX, do advimman/lama) | Apache-2.0 (as fotos do treino, Places365, têm termos de pesquisa) | opcional, com o aval do download |
| Whisper (OpenAI) | Apache-2.0 nos pesos do Hugging Face (o código original é MIT) | opcional, com o aval do download |
| Anny (NAVER LABS Europe) | Apache-2.0; as malhas do MakeHuman/MPFB2 e as Face Units são CC0; a topologia "smplx" é não comercial e não é usada | opcional, com o aval do download |
| MediaPipe Tasks (Pose Landmarker, Image Segmenter, Object Detector) | Apache-2.0 | no app (os modelos dentro do APK) |
| Vosk e o vosk-model-small-pt-0.3 | Apache-2.0 | no app |
| CameraX, AndroidX | Apache-2.0 | no app |
| NanoHTTPD | BSD-3-Clause | no app (o envio por HTTP) |
| JNA | Apache-2.0 / LGPL-2.1 (escolhida a Apache-2.0) | no app (o Vosk usa) |

Quem redistribuir um modelo baixado leva junto a licença dele (o arquivo LICENSE que vem com cada um).
