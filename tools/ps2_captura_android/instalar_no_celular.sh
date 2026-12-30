#!/bin/sh
# Instala o APK no celular pelo cabo USB (o sideload do item 35; sem root e sem mexer no sistema do celular).
# Antes, no celular: Configurações > Sobre o telefone > toque 7 vezes em "Número da versão" (liga as opções do
# desenvolvedor) e, em Opções do desenvolvedor, ligue a "Depuração USB". Ligue o cabo e aceite a pergunta do celular.
set -eu
cd "$(dirname "$0")"
ADB="${ADB:-/c/Program Files (x86)/Android/android-sdk/platform-tools/adb.exe}"
APK=app/build/outputs/apk/debug/app-debug.apk
[ -x "$ADB" ] || { echo "FALTA o adb em $ADB"; exit 1; }
[ -f "$APK" ] || { echo "FALTA o APK: sh compilar.sh"; exit 1; }
"$ADB" devices
"$ADB" install -r "$APK"
echo "Instalado. Abra o PS2Scan3D no celular e aceite a câmera, o microfone e os dispositivos por perto."
