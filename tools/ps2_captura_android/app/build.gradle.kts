plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

android {
    namespace = "br.ps2engine.captura"
    compileSdk = 35
    buildToolsVersion = "36.0.0" // a que já está instalada no SDK do usuário

    defaultConfig {
        applicationId = "br.ps2engine.captura"
        minSdk = 26
        targetSdk = 35
        versionCode = 10
        versionName = "1.9"
        // arm64-v8a (celulares modernos como A52s 5G) + armeabi-v7a (celulares Android 32 bits mais antigos/simples)
        ndk { abiFilters += listOf("arm64-v8a", "armeabi-v7a") }
    }

    buildTypes {
        release {
            isMinifyEnabled = false
            signingConfig = signingConfigs.getByName("debug")
        }
    }
    lint {
        checkReleaseBuilds = false
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions {
        jvmTarget = "17"
    }
    // os modelos (MediaPipe .task, Vosk) vão sem compressão: o leitor deles mapeia o arquivo
    androidResources {
        noCompress += listOf("task", "tflite")
    }
}

dependencies {
    implementation("org.jetbrains.kotlinx:kotlinx-coroutines-android:1.9.0")
    // a câmera (CameraX, Apache-2.0) com o acesso ao Camera2 para as travas de exposição, branco e foco
    implementation("androidx.camera:camera-core:1.4.1")
    implementation("androidx.camera:camera-camera2:1.4.1")
    implementation("androidx.camera:camera-lifecycle:1.4.1")
    implementation("androidx.camera:camera-view:1.4.1")
    implementation("androidx.camera:camera-video:1.4.1")
    implementation("androidx.activity:activity-ktx:1.9.3")
    // o esqueleto, o recorte e os objetos (MediaPipe Tasks, Apache-2.0)
    implementation("com.google.mediapipe:tasks-vision:0.10.20")
    // a câmera virtual do Filme 3D (item 54b): o ARCore (Apache-2.0); a 1.56.0 é de 31/08/2026
    implementation("com.google.ar:core:1.56.0")
    // os comandos de voz offline (Vosk, Apache-2.0)
    implementation("com.alphacephei:vosk-android:0.3.47@aar")
    implementation("net.java.dev.jna:jna:5.13.0@aar")
    // o servidor HTTP local do envio (NanoHTTPD, BSD-3)
    implementation("org.nanohttpd:nanohttpd:2.3.1")
    testImplementation("junit:junit:4.13.2")
    testImplementation("org.json:json:20240303") // o org.json do Android nos testes da JVM
}
