# Distribuição Android — App Vektor Captura 3D / ARCore (`.apk`)

Esta pasta documenta o aplicativo Android complementar da **Vektor Engine** (transmissão Wi-Fi local via mDNS `_ps2scan3d._tcp`, captura corporal/facial/mãos com MediaPipe + comandos de voz Vosk PT-BR e atualização OTA via rede local).

> **Por que o `.apk` (`~100 MB`) não fica dentro do Git?**
> Arquivos binários de ~100 MB encostam no limite individual do GitHub e dobram o tamanho do `git clone` para todos. Por isso o código-fonte Kotlin/Gradle fica em [`tools/ps2_captura_android/`](../../tools/ps2_captura_android/) e o `.apk` compilado é publicado nas **GitHub Releases** (limite de 2 GB por anexo).

## Download oficial (pronto para instalar)
- **[GitHub Releases (Latest)](https://github.com/VektorStudio/vektor-engine-ps1-ps2/releases/latest)** — baixe `vektor-captura-android-v1.0.0.apk` e confira o `.sha256`.

## Gerar o `.apk` automaticamente na nuvem (1 clique)
1. Abra **Actions → Build Android APK → Run workflow**.
2. Informe a tag da Release (ex.: `v1.0.0`) ou deixe o padrão para gerar e anexar o `.apk` + `.sha256` automaticamente na Release!

## Compilar localmente do código-fonte
Requisitos: **Java 17**, **Android SDK (API 35)** e **Gradle 8.10+**.

```bash
sh tools/ps2_captura_android/baixar_modelos.sh
cd tools/ps2_captura_android
gradle assembleRelease
# Saída: app/build/outputs/apk/release/app-release.apk
```

## Privacidade e segurança
- Nenhum IP doméstico, DNS pessoal ou credencial fica gravado no `.apk`.
- Toda comunicação e atualização OTA ocorre exclusivamente na rede local do usuário (veja [`SECURITY.md`](../../SECURITY.md)).
