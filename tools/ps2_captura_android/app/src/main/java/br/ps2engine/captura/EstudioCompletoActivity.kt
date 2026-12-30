package br.ps2engine.captura

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.Color
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraManager
import android.opengl.GLES11Ext
import android.opengl.GLES20
import android.opengl.GLSurfaceView
import android.os.Build
import android.os.Bundle
import android.os.SystemClock
import android.view.Gravity
import android.view.Surface
import android.view.View
import android.view.ViewGroup
import android.view.WindowManager
import android.widget.Button
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import androidx.activity.ComponentActivity
import androidx.camera.view.PreviewView
import com.google.ar.core.ArCoreApk
import com.google.ar.core.Config
import com.google.ar.core.Session
import com.google.ar.core.TrackingState
import com.google.ar.core.exceptions.NotYetAvailableException
import com.google.ar.core.exceptions.UnavailableException
import org.json.JSONObject
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicBoolean
import javax.microedition.khronos.egl.EGLConfig
import javax.microedition.khronos.opengles.GL10

/**
 * 🎛 **Estúdio Completo** (bloco unificado): reúne em uma única tela tudo o que o app captura e envia:
 * - Corpo (32 pontos MediaPipe), mãos (21×2), rosto (52 feições + olhar pela íris) — cada um ligável/desligável;
 * - Câmera traseira com ARCore (trajetória da câmera virtual) OU selfie/traseira via CameraX (fallback automático em
 *   celulares sem ARCore);
 * - Áudio WAV sincronizado no relógio dos quadros (48 kHz com fallback 44.1/16 kHz);
 * - Fotos de referência na mesma sessão (`fotos/`);
 * - Gravação de várias tomadas em `.PSMOV3D` (compatível com Studio, PS2 `filme3d.c` e PS1 `cutscene.c`);
 * - Transmissão **ao vivo** expandida via UDP (porta 47322): corpo + mãos + rosto + olhar + câmera + quadril + estado;
 * - Avatar 3D em blocos (`BlocosView`) alternável: só vídeo / dividido / só 3D;
 * - Envio Wi-Fi (HTTP + mDNS) e compartilhamento `.zip` (Quick Share / Bluetooth);
 * - Verificação e atualização OTA direto do PC via Wi-Fi.
 */
class EstudioCompletoActivity : ComponentActivity() {
    private lateinit var gl: GLSurfaceView
    private lateinit var telaCameraX: PreviewView
    private var cameraX: CameraSessao? = null
    private lateinit var imagem: ImageView
    private lateinit var linhas: LinhasView
    private lateinit var blocos: BlocosView
    private lateinit var areaVideo: FrameLayout
    private lateinit var status: TextView
    private lateinit var semaforo: TextView
    private lateinit var numero: TextView
    private lateinit var altura: EditText
    private lateinit var ipPc: EditText
    private lateinit var botaoGravar: Button
    private lateinit var botaoCalibrar: Button
    private lateinit var botaoClaquete: Button
    private lateinit var botaoTomadas: Button
    private lateinit var botaoAoVivo: Button
    private lateinit var botaoCamId: Button
    private lateinit var botaoLente: Button
    private lateinit var botaoTempo: Button
    private lateinit var botaoMaos: Button
    private lateinit var botaoRosto: Button
    private lateinit var botaoAudio: Button
    private lateinit var botaoVideoRef: Button
    private lateinit var botaoTela: Button

    private var sessao: Session? = null
    private var pedirInstalacao = true
    private var analise: AnaliseFilme? = null
    private val fila = Executors.newSingleThreadExecutor()
    private val ocupado = AtomicBoolean(false)
    private val previa = PreviaUdp()
    private var pasta: File? = null
    private var tomadas = 0
    private var fotos = 0
    @Volatile private var gravador: GravadorPsmov3d? = null
    @Volatile private var gravadorVideo: GravadorVideoBruto? = null
    private var audio: GravadorAudio? = null
    private var wavTomada: File? = null
    private var envio: Envio? = null
    private var rotacao = 90
    private var relogioBoottime = false
    @Volatile private var inicioNanos = 0L
    @Volatile private var lente: JSONObject? = null
    @Volatile private var ultimoBmp: Bitmap? = null
    private var voz: Voz? = null

    // Opções unificadas do Estúdio Completo
    private var usarSelfie = false
    private var segundos = 3
    private var cancelarContagem: (() -> Unit)? = null
    @Volatile private var aoVivo = false
    @Volatile private var usarMaos = true
    @Volatile private var usarRosto = true
    @Volatile private var usarAudio = true
    @Volatile private var usarVideoRef = true
    private var modoTela = 0 // 0 só vídeo, 1 dividido vídeo+3D, 2 só 3D
    private var pacotesAoVivo = 0
    private var camNumero = 1
    private val camIdAtual: String get() = "cam$camNumero"
    private var quadrosFps = 0
    private var tFps = 0L
    @Volatile private var fpsAtual = 0f
    // Bloco 1: Semáforo de qualidade + Calibração rápida T-Pose
    private val calibracao = CalibracaoTPose(2.0f)
    @Volatile private var calibracaoSalva: ResultadoCalibracao? = null
    private var contadorQualidade = 0
    private var ultimoBrilho = 128f
    private var ultimaNitidez = 150f
    // Bloco 2: Claquete digital (Slate & Takes)
    private val claquete = GerenciadorClaquete()
    private var claqueteDaTomadaAtual: DadosClaquete = DadosClaquete()
    private var nomeTomadaAtual: String = ""
    private var arquivoTomadaAtual: String = ""
    private var videoRefTomadaAtual: String = ""
    private var inicioTomadaMs: Long = 0L

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        claquete.atual = GerenciadorClaquete.carregarPreferencia(this)
        camNumero = getSharedPreferences("ps2scan3d_prefs", MODE_PRIVATE).getInt("multi_cam_num", 1).coerceIn(1, 4)
        montarTela()
        botaoCamId.text = "📹 CAM: $camNumero"
        tFps = SystemClock.elapsedRealtime()
        voz = VozSistema(this) { ok ->
            if (ok) runOnUiThread { voz?.falar("Estúdio Completo. Corpo, mãos, rosto, áudio, câmera e transmissão ao vivo em uma tela só.") }
        }
        analise = try {
            AnaliseFilme(this).also { a ->
                if (a.avisos.isNotEmpty()) status.text = "⚠ ${a.avisos.joinToString(" · ")}"
            }
        } catch (e: Exception) {
            status.text = "⚠ MediaPipe indisponível (${e.message}): fotos/áudio ainda funcionam."
            null
        }
        val faltam = listOfNotNull(
            Manifest.permission.CAMERA,
            Manifest.permission.RECORD_AUDIO,
            if (Build.VERSION.SDK_INT >= 31) Manifest.permission.BLUETOOTH_CONNECT else null,
        ).filter { checkSelfPermission(it) != PackageManager.PERMISSION_GRANTED }
        if (faltam.isNotEmpty()) requestPermissions(faltam.toTypedArray(), 1)
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) {
            if (usarSelfie) ligarSemArCore(Lente.FRONTAL) else abrirArCore()
        } else {
            status.text = "Sem permissão de câmera o Estúdio Completo não captura."
        }
    }

    private fun botao(texto: String, cor: Int = Color.rgb(49, 50, 68), corTexto: Int = Color.WHITE, acao: (Button) -> Unit) =
        Estilo.botao(Button(this), cor, corTexto).apply {
            text = texto
            textSize = 11f
            setPadding(16, 12, 16, 12)
            setOnClickListener { acao(this) }
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply {
                setMargins(0, 4, 0, 4)
            }
        }

    private fun montarTela() {
        gl = GLSurfaceView(this).apply {
            preserveEGLContextOnPause = true
            setEGLContextClientVersion(2)
            setRenderer(Desenho())
            renderMode = GLSurfaceView.RENDERMODE_CONTINUOUSLY
        }
        telaCameraX = PreviewView(this)
        imagem = ImageView(this).apply { scaleType = ImageView.ScaleType.FIT_CENTER; setBackgroundColor(Color.BLACK) }
        linhas = LinhasView(this)
        blocos = BlocosView(this).apply { visibility = View.GONE }
        status = TextView(this).apply {
            setTextColor(Color.WHITE)
            setBackgroundColor(0xAA11111B.toInt())
            textSize = 13f
            setPadding(16, 10, 16, 10)
        }
        semaforo = TextView(this).apply {
            setTextColor(Color.WHITE)
            textSize = 12f
            typeface = android.graphics.Typeface.DEFAULT_BOLD
            setPadding(18, 8, 18, 8)
            background = Estilo.arredondado(Color.rgb(60, 60, 80), 20f)
            text = "🟡 Aguardando câmera…"
        }
        numero = TextView(this).apply {
            textSize = 150f
            setTextColor(Color.WHITE)
            typeface = android.graphics.Typeface.DEFAULT_BOLD
            gravity = Gravity.CENTER
            setShadowLayer(24f, 0f, 0f, Color.BLACK)
            visibility = View.GONE
        }
        altura = EditText(this).apply {
            setText("1.75")
            hint = "altura (m)"
            setTextColor(Color.WHITE)
            setHintTextColor(Color.LTGRAY)
            textSize = 12f
            inputType = android.text.InputType.TYPE_CLASS_NUMBER or android.text.InputType.TYPE_NUMBER_FLAG_DECIMAL
        }
        ipPc = EditText(this).apply {
            setText(Atualizacao.lerIpPc(this@EstudioCompletoActivity))
            hint = "IP do PC (vazio = rede)"
            setTextColor(Color.WHITE)
            setHintTextColor(Color.LTGRAY)
            textSize = 12f
        }

        botaoGravar = botao("● GRAVAR TOMADA", Color.rgb(203, 74, 110), Color.WHITE) { alternarGravacao() }
        botaoCalibrar = botao("🎯 CALIBRAR T-POSE", Color.rgb(90, 70, 140), Color.WHITE) { alternarCalibracao() }
        botaoClaquete = botao("🎬 CLAQUETE") {
            GerenciadorClaquete.mostrarDialogoClaquete(this, claquete.atual) { novo ->
                claquete.atual = novo
                pasta?.let { claquete.salvar(it) }
                status.text = "🎬 Claquete: ${novo.resumo()}"
            }
        }
        botaoTomadas = botao("📋 TOMADAS (0)") {
            GerenciadorClaquete.mostrarListaTomadas(this, claquete, pasta,
                aoAlterar = { atualizarBotaoTomadas() },
                aoReplay = { reg ->
                    pasta?.let { p ->
                        startActivity(Intent(this, ReplayActivity::class.java)
                            .putExtra(ReplayActivity.EXTRA_PASTA, p.absolutePath)
                            .putExtra(ReplayActivity.EXTRA_NUMERO, reg.numero))
                    }
                })
        }
        botaoAoVivo = botao("📡 AO VIVO: OFF", Color.rgb(49, 50, 68), Estilo.CIANO) { alternarAoVivo() }
        botaoCamId = botao("📹 CAM: 1") {
            camNumero = (camNumero % 4) + 1
            getSharedPreferences("ps2scan3d_prefs", MODE_PRIVATE).edit().putInt("multi_cam_num", camNumero).apply()
            it.text = "📹 CAM: $camNumero"
            status.text = "📹 Identificador multi-câmera definido como $camIdAtual."
        }
        botaoTempo = botao("⏱ $segundos s ANTES") { segundos = Temporizador.proximo(segundos); it.text = "⏱ $segundos s ANTES" }
        botaoLente = botao("🤳 SELFIE") { trocarLente() }
        botaoMaos = botao("✋ MÃOS: ON", Color.rgb(30, 80, 60)) { usarMaos = !usarMaos; it.text = if (usarMaos) "✋ MÃOS: ON" else "✋ MÃOS: OFF" }
        botaoRosto = botao("😊 ROSTO: ON", Color.rgb(30, 80, 60)) { usarRosto = !usarRosto; it.text = if (usarRosto) "😊 ROSTO: ON" else "😊 ROSTO: OFF" }
        botaoAudio = botao("🎙 ÁUDIO: ON", Color.rgb(30, 80, 60)) {
            if (gravador != null) return@botao
            usarAudio = !usarAudio
            it.text = if (usarAudio) "🎙 ÁUDIO: ON" else "🎙 ÁUDIO: OFF"
        }
        botaoVideoRef = botao("🎞 VÍDEO: ON", Color.rgb(30, 80, 60)) {
            if (gravador != null) return@botao
            usarVideoRef = !usarVideoRef
            it.text = if (usarVideoRef) "🎞 VÍDEO: ON" else "🎞 VÍDEO: OFF"
        }
        botaoTela = botao("🧩 TELA: VÍDEO") { alternarTela() }

        val painel = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(0xB3181825.toInt())
            setPadding(10, 10, 10, 10)
            addView(botaoGravar)
            addView(botaoCalibrar)
            addView(botaoClaquete)
            addView(botaoTomadas)
            addView(botaoAoVivo)
            addView(botaoCamId)
            addView(botao("📷 FOTO RÁPIDA", Estilo.AMARELO, Estilo.FUNDO) { tirarFotoRapida() })
            addView(botaoTempo)
            addView(botaoLente)
            addView(botaoMaos)
            addView(botaoRosto)
            addView(botaoAudio)
            addView(botaoVideoRef)
            addView(botaoTela)
            addView(ipPc)
            addView(altura)
            addView(botao("📤 MANDAR WI-FI", Estilo.CIANO, Estilo.FUNDO) { mandar() })
            addView(botao("📦 ZIP / SHARE") { compartilharZip() })
            addView(botao("🎥 VCAM 60 FPS") { startActivity(Intent(this@EstudioCompletoActivity, VCamActivity::class.java)) })
            addView(botao("▶ REPLAY ÚLTIMA") {
                val p = pasta
                val ult = claquete.tomadas.lastOrNull()
                if (p == null || ult == null) status.text = "Grave uma tomada primeiro."
                else startActivity(Intent(this@EstudioCompletoActivity, ReplayActivity::class.java)
                    .putExtra(ReplayActivity.EXTRA_PASTA, p.absolutePath)
                    .putExtra(ReplayActivity.EXTRA_NUMERO, ult.numero))
            })
            addView(botao("🎙 ADR ROSTO (CLOSE)") { startActivity(Intent(this@EstudioCompletoActivity, AdrFacialActivity::class.java)) })
            addView(botao("🔄 ATUALIZAR APP") { Atualizacao.mostrarDialogo(this@EstudioCompletoActivity) })
            addView(botao("CHECKLIST") {
                startActivity(Intent(this@EstudioCompletoActivity, ChecklistActivity::class.java)
                    .putExtra(ChecklistActivity.EXTRA_MODO, ModoApp.ESTUDIO_COMPLETO.tipo))
            })
            addView(botao("MANUAL") {
                startActivity(Intent(this@EstudioCompletoActivity, ManualActivity::class.java)
                    .putExtra(ChecklistActivity.EXTRA_MODO, ModoApp.ESTUDIO_COMPLETO.tipo))
            })
            addView(botao("VOLTAR") { finish() })
        }

        areaVideo = FrameLayout(this).apply {
            addView(gl, FrameLayout.LayoutParams(2, 2))
            addView(telaCameraX, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(imagem, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(linhas, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        }
        val pilha = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            addView(areaVideo, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
            addView(blocos, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
        }
        val barraTopo = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            addView(status)
            addView(semaforo, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply {
                setMargins(12, 8, 12, 0)
            })
        }
        val tudo = FrameLayout(this).apply {
            addView(pilha, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(barraTopo, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.TOP))
            addView(numero, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(ScrollView(this@EstudioCompletoActivity).apply { addView(painel) },
                FrameLayout.LayoutParams(350, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.END or Gravity.BOTTOM))
        }
        setContentView(tudo)
        status.text = "🎛 Estúdio Completo pronto: corpo + mãos + rosto + áudio + câmera + ao vivo."
    }

    private fun alternarTela() {
        modoTela = (modoTela + 1) % 3
        when (modoTela) {
            0 -> { areaVideo.visibility = View.VISIBLE; blocos.visibility = View.GONE; botaoTela.text = "🧩 TELA: VÍDEO" }
            1 -> { areaVideo.visibility = View.VISIBLE; blocos.visibility = View.VISIBLE; botaoTela.text = "🧩 TELA: DIVIDIDA" }
            2 -> { areaVideo.visibility = View.GONE; blocos.visibility = View.VISIBLE; botaoTela.text = "🧩 TELA: SÓ 3D" }
        }
    }

    private fun alternarAoVivo() {
        aoVivo = !aoVivo
        if (aoVivo) {
            val ip = ipPc.text.toString().trim()
            if (ip.isNotEmpty()) Atualizacao.salvarIpPc(this, ip)
            previa.para(ip.ifBlank { null })
            pacotesAoVivo = 0
            botaoAoVivo.text = "📡 AO VIVO: ON"
            botaoAoVivo.background = Estilo.arredondado(Color.rgb(30, 140, 90), 28f)
            botaoAoVivo.setTextColor(Color.WHITE)
            status.text = "📡 Transmitindo ao vivo para ${ip.ifBlank { "toda a rede local (255.255.255.255)" }}:${Envio.PORTA_PREVIA}"
        } else {
            botaoAoVivo.text = "📡 AO VIVO: OFF"
            botaoAoVivo.background = Estilo.arredondado(Color.rgb(49, 50, 68), 28f)
            botaoAoVivo.setTextColor(Estilo.CIANO)
            status.text = "Transmissão ao vivo pausada."
        }
    }

    override fun onResume() {
        super.onResume()
        // Recarrega notas/cortes feitos no ReplayActivity
        pasta?.let { p ->
            val arq = File(p, "tomadas/claquete.json")
            if (arq.isFile) runCatching {
                val atualizada = GerenciadorClaquete.deJson(arq.readText())
                atualizada.tomadas.forEach { t ->
                    claquete.classificar(t.numero, t.nota)
                    claquete.definirCorte(t.numero, t.corteInicioSeg, t.corteFimSeg)
                }
                atualizarBotaoTomadas()
            }
        }
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) return
        if (usarSelfie) {
            ligarSemArCore(Lente.FRONTAL)
            return
        }
        abrirArCore()
    }

    private fun trocarLente() {
        if (gravador != null || cancelarContagem != null) return
        usarSelfie = !usarSelfie
        cameraX?.desligar()
        cameraX = null
        if (usarSelfie) {
            sessao?.pause()
            sessao?.close()
            sessao = null
            ligarSemArCore(Lente.FRONTAL)
            botaoLente.text = "📷 TRASEIRA"
            status.text = "🤳 Selfie (CameraX): câmera fixa, corpo inteiro a ~2 m."
        } else {
            botaoLente.text = "🤳 SELFIE"
            status.text = "📷 Traseira (ARCore): com trajetória da câmera."
            abrirArCore()
        }
    }

    private fun abrirArCore() {
        if (sessao == null) {
            try {
                when (ArCoreApk.getInstance().requestInstall(this, pedirInstalacao)) {
                    ArCoreApk.InstallStatus.INSTALL_REQUESTED -> {
                        pedirInstalacao = false
                        return
                    }
                    else -> {}
                }
                sessao = Session(this).also { s ->
                    s.configure(Config(s).apply {
                        focusMode = Config.FocusMode.AUTO
                        updateMode = Config.UpdateMode.LATEST_CAMERA_IMAGE
                    })
                    val cm = getSystemService(CAMERA_SERVICE) as CameraManager
                    val c = cm.getCameraCharacteristics(s.cameraConfig.cameraId)
                    rotacao = c.get(CameraCharacteristics.SENSOR_ORIENTATION) ?: 90
                    relogioBoottime = c.get(CameraCharacteristics.SENSOR_INFO_TIMESTAMP_SOURCE) == CameraCharacteristics.SENSOR_INFO_TIMESTAMP_SOURCE_REALTIME
                }
            } catch (e: UnavailableException) {
                status.text = "Sem ARCore neste celular (${e.javaClass.simpleName}): usando CameraX."
                ligarSemArCore()
            }
        }
        try {
            sessao?.resume()
        } catch (e: Exception) {
            status.text = "ARCore não abriu: ${e.message}. Usando CameraX."
            sessao = null
            ligarSemArCore()
        }
        gl.onResume()
    }

    private fun ligarSemArCore(qual: Lente = Lente.TRASEIRA) {
        if (cameraX != null) return
        relogioBoottime = false
        cameraX = CameraSessao(this, this, telaCameraX) { img ->
            if (!ocupado.compareAndSet(false, true)) {
                img.close()
                return@CameraSessao
            }
            val c = cameraX
            val bmp = if (c != null) Analise.preparar(img.toBitmap(), img.cropRect, img.imageInfo.rotationDegrees, c.analiseTamanho.width, c.analiseTamanho.height) else null
            img.close()
            if (bmp == null) ocupado.set(false) else analisarDepois(bmp, System.nanoTime(), null)
        }.also { it.ligar(qual) }
    }

    private fun garantirPasta(): File = pasta ?: File(
        getExternalFilesDir(null),
        "sessoes/estudio_" + SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date()),
    ).also {
        File(it, "tomadas").mkdirs()
        File(it, "fotos").mkdirs()
        pasta = it
    }

    private fun tirarFotoRapida() {
        val bmp = ultimoBmp ?: return run { status.text = "Aguarde a imagem da câmera abrir." }
        val copia = bmp.copy(Bitmap.Config.ARGB_8888, false)
        fila.execute {
            val raiz = garantirPasta()
            fotos++
            val arq = File(raiz, "fotos/ref_%03d.jpg".format(fotos))
            arq.outputStream().use { copia.compress(Bitmap.CompressFormat.JPEG, 95, it) }
            copia.recycle()
            runOnUiThread {
                status.text = "📷 Foto salva: ${arq.name} ($fotos foto(s) na sessão)."
                voz?.falar("Foto salva.")
            }
        }
    }

    private fun alternarCalibracao() {
        if (calibracao.ativa) {
            calibracao.cancelar()
            botaoCalibrar.text = "🎯 CALIBRAR T-POSE"
            semaforo.text = "🟡 Calibração cancelada."
            return
        }
        calibracao.iniciar()
        botaoCalibrar.text = "✖ CANCELAR T-POSE"
        voz?.falar("Fique de corpo inteiro e abra os braços em T por dois segundos.")
    }

    private fun alternarGravacao() {
        cancelarContagem?.let {
            it()
            cancelarContagem = null
            botaoGravar.text = "● GRAVAR TOMADA"
            return
        }
        if (gravador != null) return pararTomada()
        botaoGravar.text = "✖ CANCELAR"
        cancelarContagem = Temporizador.contar(segundos, numero, voz) {
            cancelarContagem = null
            comecarTomada()
        }
    }

    private fun atualizarBotaoTomadas() {
        botaoTomadas.text = "📋 TOMADAS (${claquete.resumoContagem()})"
    }

    private fun comecarTomada() {
        val raiz = garantirPasta()
        tomadas++
        val snap = claquete.atual
        val nome = claquete.nomeBase(tomadas, snap)
        val relArq = "tomadas/$nome.psmov3d"
        val relVideo = "tomadas/${nome}_ref.mp4"
        claqueteDaTomadaAtual = snap
        nomeTomadaAtual = nome
        arquivoTomadaAtual = relArq
        inicioTomadaMs = SystemClock.elapsedRealtime()
        var taxaAudio = 48000
        var wav: File? = null
        var gravAudio: GravadorAudio? = null
        if (usarAudio && checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED) {
            val w = File(raiz, "tomadas/$nome.wav.tmp")
            runCatching {
                val a = GravadorAudio(relogioBoottime)
                a.comecar(w)
                taxaAudio = a.taxa
                gravAudio = a
                wav = w
            }.onFailure { e ->
                status.text = "⚠ Áudio indisponível (${e.message}): gravando só movimento."
            }
        }
        val toma = JSONObject()
            .put("nome", nome)
            .put("estudio_completo", true)
            .put("claquete", snap.paraJson())
            .put("aparelho", Build.MODEL)
            .put("altura_ator_m", (altura.text.toString().toFloatOrNull() ?: 1.75f).toDouble())
            .put("rotacao_graus", rotacao)
            .put("relogio", if (relogioBoottime) "boottime" else "monotonico")
            .put("camera", if (sessao != null) "arcore" else "parada")
        var gv: GravadorVideoBruto? = null
        if (usarVideoRef) {
            val baseBmp = ultimoBmp
            val w = RgbParaYuv420.dimensaoPar(baseBmp?.width ?: 480, 640)
            val h = RgbParaYuv420.dimensaoPar(baseBmp?.height ?: 640, 640)
            runCatching {
                GravadorVideoBruto(File(raiz, relVideo), w, h, fps = 15).also {
                    it.iniciar()
                    gv = it
                    toma.put("video_ref", relVideo)
                }
            }
        }
        calibracaoSalva?.let { toma.put("calibracao", it.paraJson()) }
        lente?.let { toma.put("lente", it) }
        videoRefTomadaAtual = if (gv != null) relVideo else ""
        gravadorVideo = gv
        gravador = GravadorPsmov3d(
            File(raiz, relArq),
            taxaAudio,
            30,
            if (sessao != null) GravadorPsmov3d.CAMERA_ARCORE else GravadorPsmov3d.CAMERA_PARADA,
            toma.toString(),
        )
        audio = gravAudio
        wavTomada = wav
        inicioNanos = 0L
        botaoGravar.text = "■ PARAR #$tomadas"
        status.text = "● Gravando [${snap.resumo()}] (${if (gravAudio != null) "$taxaAudio Hz" else "sem áudio"})…"
    }

    private fun pararTomada() {
        val g = gravador ?: return
        gravador = null
        val gv = gravadorVideo
        gravadorVideo = null
        val a = audio
        audio = null
        val wav = wavTomada
        wavTomada = null
        val numTomada = tomadas
        val relArq = arquivoTomadaAtual
        val vidRef = videoRefTomadaAtual
        val snap = claqueteDaTomadaAtual
        val durSeg = ((SystemClock.elapsedRealtime() - inicioTomadaMs) / 1000f).coerceAtLeast(0f)
        val raiz = pasta
        fila.execute {
            a?.parar()
            gv?.fechar()
            val n = g.quantidade
            g.fechar(wav)
            wav?.delete()
            claquete.registrar(numTomada, relArq, snap, n, durSeg, vidRef)
            raiz?.let { claquete.salvar(it) }
            runOnUiThread {
                atualizarBotaoTomadas()
                status.text = "✔ #$numTomada (${snap.acao}) salva: $n q (${"%.1f".format(durSeg)} s). Classifique em 📋 TOMADAS."
                voz?.falar("Tomada $numTomada gravada.")
            }
        }
        botaoGravar.text = "● GRAVAR TOMADA"
    }

    private fun montarManifesto(raiz: File): JSONObject = Manifesto.montar(
        raiz,
        Manifesto.MODO_FILME3D,
        false,
        Build.MODEL,
        alturaPessoa = altura.text.toString().toFloatOrNull() ?: 1.75f,
        medir = Midia::medir,
        esqueleto = "",
        tipo = ModoApp.FILME_3D,
    ).put("estudio_completo", true)

    private fun mandar() {
        val p = pasta ?: return run { status.text = "Nada gravado ainda nesta sessão." }
        if (gravador != null) pararTomada()
        fila.execute {
            claquete.salvar(p)
            val e = Envio(this, p)
            e.abrirManifesto(montarManifesto(p))
            envio?.fechar()
            envio = e
            val ipTexto = RedeLocal.ipLocal() ?: "sem Wi-Fi"
            runOnUiThread {
                status.text = "📤 WI-FI: $ipTexto:${Envio.PORTA} · código ${e.codigo} (digite no Studio)"
                voz?.falar("Pronto para mandar ao PC. O código está na tela.")
            }
        }
    }

    private fun compartilharZip() {
        val p = pasta ?: return run { status.text = "Nada gravado ainda nesta sessão." }
        if (gravador != null) pararTomada()
        status.text = "Montando o .zip da sessão…"
        fila.execute {
            claquete.salvar(p)
            File(p, "manifesto.json").writeText(montarManifesto(p).toString(2))
            val zip = Pacote.zipar(p, File(cacheDir, "envio/${p.name}.zip"))
            val uri = androidx.core.content.FileProvider.getUriForFile(this, "br.ps2engine.captura.arquivos", zip)
            val ir = Intent(Intent.ACTION_SEND).setType("application/zip").putExtra(Intent.EXTRA_STREAM, uri).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            runOnUiThread {
                status.text = "Compartilhe via Quick Share ou Bluetooth (${zip.length() / 1048576} MB)."
                startActivity(Intent.createChooser(ir, "Mandar sessão do Estúdio Completo"))
            }
        }
    }

    private fun quadroArCore(s: Session) {
        val f = s.update()
        val cam = f.camera
        val pose = if (cam.trackingState == TrackingState.TRACKING) cam.pose.let { floatArrayOf(it.tx(), it.ty(), it.tz(), it.qx(), it.qy(), it.qz(), it.qw()) } else null
        if (lente == null) cam.imageIntrinsics.let { k ->
            val fo = k.focalLength; val pp = k.principalPoint; val dim = k.imageDimensions
            lente = JSONObject()
                .put("fx", fo[0].toDouble()).put("fy", fo[1].toDouble())
                .put("cx", pp[0].toDouble()).put("cy", pp[1].toDouble())
                .put("largura", dim[0]).put("altura", dim[1])
                .put("distorcao", "nao informada pelo ARCore (k = 0)")
        }
        if (!ocupado.compareAndSet(false, true)) return
        val nanos = if (relogioBoottime) f.timestamp else System.nanoTime()
        val bmp = try {
            f.acquireCameraImage().use { img -> Analise.girar(Filme3dActivity.yuvParaBitmap(img), rotacao) }
        } catch (_: NotYetAvailableException) {
            ocupado.set(false)
            return
        }
        analisarDepois(bmp, nanos, pose)
    }

    private fun analisarDepois(bmp: Bitmap, nanos: Long, pose: FloatArray?) {
        fila.execute {
            try {
                ultimoBmp = bmp
                if (inicioNanos == 0L) inicioNanos = nanos
                val tSeg = (nanos - inicioNanos) / 1e9f
                val r = analise?.analisar(bmp, nanos / 1_000_000, usarRosto = usarRosto, usarMaos = usarMaos)
                // Mede brilho e nitidez a cada 3 quadros para manter FPS alto no celular
                if (contadorQualidade++ % 3 == 0) {
                    val y = Medidor.luminancia(bmp, 96, 72)
                    ultimoBrilho = Medidor.media(y)
                    ultimaNitidez = Medidor.nitidez(y, 96, 72)
                }
                val sq = SemaforoEstudio.avaliar(r?.imagem32 ?: emptyList(), r?.corpo, ultimoBrilho, ultimaNitidez)
                val calInfo = if (calibracao.ativa) calibracao.quadro(tSeg, sq, r?.imagem32 ?: emptyList(), r?.corpo) else null
                if (calInfo?.third == true) {
                    calibracaoSalva = calibracao.resultado
                }
                val g = gravador
                val gv = gravadorVideo
                val a = audio
                if (g != null && gv != null) {
                    gv.quadro(bmp, tSeg)
                }
                if (r != null && g != null) {
                    val amostra = if (a != null && a.temRelogio) a.amostra(nanos) else (tSeg * 48000f).toLong()
                    g.quadro(QuadroFilme(amostra, tSeg, r.corpo, r.feicoes, r.olhar, r.maoE, r.maoD, pose,
                        r.imagem32.takeIf { it.size == Esqueleto32.PONTOS }))
                }
                if (r?.corpo != null && aoVivo) {
                    val quadril = pose?.let { floatArrayOf(it[0], it[1], it[2]) }
                    previa.enviarCompleto(tSeg, r.corpo, r.maoE, r.maoD, r.feicoes, r.olhar, pose, quadril, g != null, camIdAtual, System.currentTimeMillis())
                    pacotesAoVivo++
                }
                quadrosFps++
                val agoraMs = SystemClock.elapsedRealtime()
                if (agoraMs - tFps >= 1000L) {
                    fpsAtual = quadrosFps * 1000f / (agoraMs - tFps)
                    quadrosFps = 0
                    tFps = agoraMs
                }
                runOnUiThread {
                    imagem.setImageBitmap(bmp)
                    if (r != null) {
                        linhas.pontos = r.imagem32
                        linhas.invalidate()
                        if (r.corpo != null && modoTela != 0) blocos.mostrar(r.corpo)
                    }
                    val rec = if (g != null) "● ${g.quantidade}q · " else ""
                    val live = if (aoVivo) " · 📡$pacotesAoVivo" else ""
                    val camStr = if (pose != null) "AR✓" else if (sessao != null) "AR…" else "fixa"
                    status.text = "${rec}${"%.0f".format(fpsAtual)}fps · corpo ${if (r?.corpo != null) "✓" else "—"} · " +
                        "mãos ${listOfNotNull(r?.maoE, r?.maoD).size} · rosto ${if (r?.feicoes != null) "✓" else "—"} · $camStr$live · t=$tomadas f=$fotos"
                    if (calInfo != null) {
                        if (calInfo.third) {
                            botaoCalibrar.text = "🎯 RECALIBRAR T-POSE"
                            semaforo.background = Estilo.arredondado(Color.rgb(26, 120, 72), 20f)
                            val env = calibracaoSalva?.larguraBracosM ?: 0f
                            semaforo.text = "🟢 T-Pose calibrada! (envergadura ${"%.2f".format(env)} m)"
                            voz?.falar("Calibrado.")
                        } else {
                            semaforo.background = Estilo.arredondado(Color.rgb(90, 70, 140), 20f)
                            semaforo.text = "🎯 ${calInfo.first}"
                        }
                    } else {
                        val corSem = when (sq.nivel) {
                            NivelSemaforo.VERDE -> Color.rgb(26, 120, 72)
                            NivelSemaforo.AMARELO -> Color.rgb(170, 125, 24)
                            NivelSemaforo.VERMELHO -> Color.rgb(170, 46, 56)
                        }
                        val calTag = if (calibracaoSalva != null) " · T✓" else ""
                        semaforo.background = Estilo.arredondado(corSem, 20f)
                        semaforo.text = "${sq.nivel.icone} ${sq.nivel.titulo}: ${sq.mensagem}$calTag"
                    }
                }
            } finally {
                ocupado.set(false)
            }
        }
    }

    private inner class Desenho : GLSurfaceView.Renderer {
        private var textura = 0

        override fun onSurfaceCreated(g: GL10?, c: EGLConfig?) {
            val t = IntArray(1)
            GLES20.glGenTextures(1, t, 0)
            textura = t[0]
            GLES20.glBindTexture(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, textura)
            GLES20.glTexParameteri(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, GLES20.GL_TEXTURE_MIN_FILTER, GLES20.GL_LINEAR)
            GLES20.glTexParameteri(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, GLES20.GL_TEXTURE_MAG_FILTER, GLES20.GL_LINEAR)
        }

        override fun onSurfaceChanged(g: GL10?, w: Int, h: Int) {
            GLES20.glViewport(0, 0, w, h)
            @Suppress("DEPRECATION")
            sessao?.setDisplayGeometry(windowManager.defaultDisplay?.rotation ?: Surface.ROTATION_0, w, h)
        }

        override fun onDrawFrame(g: GL10?) {
            GLES20.glClear(GLES20.GL_COLOR_BUFFER_BIT)
            val s = sessao ?: return
            s.setCameraTextureName(textura)
            runCatching { quadroArCore(s) }.onFailure { e -> runOnUiThread { status.text = "ARCore: ${e.message}" } }
        }
    }

    override fun onPause() {
        super.onPause()
        if (gravador != null) pararTomada()
        gl.onPause()
        sessao?.pause()
    }

    override fun onDestroy() {
        cancelarContagem?.invoke()
        envio?.fechar()
        previa.fechar()
        cameraX?.desligar()
        fila.shutdown()
        analise?.fechar()
        sessao?.close()
        voz?.parar()
        super.onDestroy()
    }
}
