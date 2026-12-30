#!/bin/sh
# Compila o app de captura (PS2Scan3D) e roda os testes de unidade, sem internet (o Gradle --offline usa o cache que já
# está em ~/.gradle). Sai o APK de depuração em app/build/outputs/apk/debug/app-debug.apk.
#
# Precisa (já estão nesta máquina, conferido em 17/10/2026):
# - o JDK 21 (o Gradle 8.10.2 não aceita o JDK 25 que o Android Studio traz agora);
# - o Gradle 8.10.2 em tools/android/gradle-8.10.2 do repositório principal (fora do git);
# - o Android SDK (local.properties: sdk.dir) e os modelos em app/src/main/assets (sh baixar_modelos.sh).
set -eu
cd "$(dirname "$0")"
RAIZ=$(git rev-parse --path-format=absolute --git-common-dir 2>/dev/null | sed 's#/.git$##')
[ -n "$RAIZ" ] || RAIZ=$(cd ../.. && pwd)
GRADLE="$RAIZ/tools/android/gradle-8.10.2/bin/gradle"
if [ -z "${JAVA_HOME:-}" ]; then
    for j in "/c/Program Files/Android/openjdk/jdk-21.0.8" "/c/tools/jdk-21.0.12.1+1"; do
        [ -x "$j/bin/java" ] && JAVA_HOME="$j" && break
    done
fi
[ -n "${JAVA_HOME:-}" ] || { echo "FALTA o JDK 21 (defina JAVA_HOME)"; exit 1; }
[ -x "$GRADLE" ] || { echo "FALTA o Gradle 8.10.2 em $GRADLE"; exit 1; }
[ -f local.properties ] || { echo "FALTA o local.properties com sdk.dir=<o Android SDK>"; exit 1; }
[ -f app/src/main/assets/pose_landmarker_full.task ] || { echo "FALTAM os modelos: sh baixar_modelos.sh"; exit 1; }
export JAVA_HOME
"$GRADLE" --offline testDebugUnitTest assembleDebug
echo "APK: $(pwd)/app/build/outputs/apk/debug/app-debug.apk"
