#!/bin/sh
# Os modelos que vão dentro do APK (app/src/main/assets, fora do git), todos de uso comercial livre:
# - MediaPipe Pose Landmarker (full), Selfie Segmenter e EfficientDet-Lite0 (Apache-2.0), dos endereços oficiais do Google;
# - MediaPipe Face Landmarker (as 52 feições do rosto, 3,6 MB) e Hand Landmarker (21 pontos por mão, 7,5 MB), Apache-2.0,
#   para o modo Filme 3D (item 54b; download autorizado pelo usuário em 17/10/2026);
# - o Vosk pt pequeno (vosk-model-small-pt-0.3, Apache-2.0, 31 MB), do site oficial do Vosk.
# O Google e o Vosk não publicam o SHA-256 destes arquivos: o 1º download grava o SHA em modelos.sha256 (no git) e os
# seguintes conferem contra ele.
set -u
cd "$(dirname "$0")" || exit 1
A=app/src/main/assets
mkdir -p "$A"
touch modelos.sha256
dl() { # arquivo url [pasta]
    D=${3:-$A}
    if [ ! -f "$D/$1" ]; then
        curl -sSfL -o "$D/$1.part" "$2" || { echo "FALHOU $1"; return 1; }
        mv "$D/$1.part" "$D/$1"
    fi
    got=$(sha256sum "$D/$1" | cut -d' ' -f1)
    esperado=$(grep " $1\$" modelos.sha256 | cut -d' ' -f1)
    if [ -z "$esperado" ]; then echo "$got $1" >> modelos.sha256; echo "ok (SHA gravado) $1"
    elif [ "$esperado" = "$got" ]; then echo "ok $1"
    else echo "SHA-256 DIFERENTE $1 ($got)"; rm -f "$D/$1"; return 1; fi
}
G=https://storage.googleapis.com/mediapipe-models
dl pose_landmarker_full.task "$G/pose_landmarker/pose_landmarker_full/float16/latest/pose_landmarker_full.task"
dl selfie_segmenter.tflite "$G/image_segmenter/selfie_segmenter/float16/latest/selfie_segmenter.tflite"
dl efficientdet_lite0.tflite "$G/object_detector/efficientdet_lite0/int8/latest/efficientdet_lite0.tflite"
dl face_landmarker.task "$G/face_landmarker/face_landmarker/float16/latest/face_landmarker.task"
dl hand_landmarker.task "$G/hand_landmarker/hand_landmarker/float16/latest/hand_landmarker.task"
mkdir -p cache
dl vosk-model-small-pt-0.3.zip "https://alphacephei.com/vosk/models/vosk-model-small-pt-0.3.zip" cache
# o Vosk do Android lê o modelo de uma pasta dos assets (StorageService.unpack), com um arquivo uuid
if [ ! -d "$A/model-pt" ]; then
    rm -rf tmp_vosk && mkdir tmp_vosk && unzip -q cache/vosk-model-small-pt-0.3.zip -d tmp_vosk && mv tmp_vosk/vosk-model-small-pt-0.3 "$A/model-pt" && rm -rf tmp_vosk
    echo "vosk-model-small-pt-0.3" > "$A/model-pt/uuid"
fi
# o manual do app (opcional — PDFs privados/comerciais nao ficam neste repositorio)
if [ -f "../../docs/ps2/manuais/Manual_Tecnico_Ecossistema_Captura_3D_PS2.pdf" ]; then
    cp ../../docs/ps2/manuais/Manual_Tecnico_Ecossistema_Captura_3D_PS2.pdf "$A/manual.pdf"
fi
echo FIM
