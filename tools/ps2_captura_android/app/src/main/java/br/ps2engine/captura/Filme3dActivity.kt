package br.ps2engine.captura

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.Color
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraManager
import android.media.AudioFormat
import android.media.AudioRecord
import android.media.AudioTimestamp
import android.media.Image
import android.media.MediaRecorder
import android.net.wifi.WifiManager
import android.opengl.GLES11Ext
import android.opengl.GLES20
import android.opengl.GLSurfaceView
import android.os.Build
import android.os.Bundle
import android.view.Gravity
import android.view.Surface
import android.view.ViewGroup
import android.view.WindowManager
import android.widget.Button
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import androidx.activity.ComponentActivity
import androidx.camera.view.PreviewView
import com.google.ar.core.ArCoreApk
import com.google.ar.core.Config
import com.google.ar.core.Session
import com.google.ar.core.TrackingState
import com.google.ar.core.exceptions.NotYetAvailableException
import com.google.ar.core.exceptions.UnavailableException
import com.google.mediapipe.framework.image.BitmapImageBuilder
import com.google.mediapipe.tasks.core.BaseOptions
import com.google.mediapipe.tasks.vision.core.RunningMode
import com.google.mediapipe.tasks.vision.facelandmarker.FaceLandmarker
import com.google.mediapipe.tasks.vision.handlandmarker.HandLandmarker
import com.google.mediapipe.tasks.vision.poselandmarker.PoseLandmarker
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
 * A análise de um quadro do Filme 3D: o corpo (Pose Landmarker), o rosto (Face Landmarker, as 52 feições pelo nome e o
 * olhar pela íris) e as mãos (Hand Landmarker, 21 pontos cada), os três na **mesma imagem** e no mesmo tempo.
 */
class AnaliseFilme(ctx: Context) {
    private fun base(m: String) = BaseOptions.builder().setModelAssetPath(m).build()
    val avisos = mutableListOf<String>()
    private val pose: PoseLandmarker? = runCatching {
        PoseLandmarker.createFromOptions(ctx, PoseLandmarker.PoseLandmarkerOptions.builder()
            .setBaseOptions(base("pose_landmarker_full.task")).setRunningMode(RunningMode.VIDEO).setNumPoses(1).build())
    }.onFailure { avisos += "Pose indisponível: ${it.message}" }.getOrNull()
    private val rosto: FaceLandmarker? = runCatching {
        FaceLandmarker.createFromOptions(ctx, FaceLandmarker.FaceLandmarkerOptions.builder()
            .setBaseOptions(base("face_landmarker.task")).setRunningMode(RunningMode.VIDEO).setNumFaces(1).setOutputFaceBlendshapes(true).build())
    }.onFailure { avisos += "Rosto indisponível: ${it.message}" }.getOrNull()
    private val maos: HandLandmarker? = runCatching {
        HandLandmarker.createFromOptions(ctx, HandLandmarker.HandLandmarkerOptions.builder()
            .setBaseOptions(base("hand_landmarker.task")).setRunningMode(RunningMode.VIDEO).setNumHands(2).build())
    }.onFailure { avisos += "Mãos indisponíveis: ${it.message}" }.getOrNull()

    /** O que a prévia mostra e o que vai para o arquivo. */
    class Resultado(val imagem32: List<Ponto>, val corpo: List<Ponto>?, val feicoes: FloatArray?, val olhar: FloatArray?, val maoE: List<Ponto>?, val maoD: List<Ponto>?)

    fun analisar(bmp: Bitmap, tMs: Long, usarRosto: Boolean = true, usarMaos: Boolean = true): Resultado {
        val mp = BitmapImageBuilder(bmp).build()
        val rp = pose?.detectForVideo(mp, tMs)
        val rr = if (usarRosto) rosto?.detectForVideo(mp, tMs) else null
        val rm = if (usarMaos) maos?.detectForVideo(mp, tMs) else null
        var img32 = emptyList<Ponto>()
        var corpo: List<Ponto>? = null
        if (rp != null && rp.landmarks().isNotEmpty()) {
            img32 = Esqueleto32.deMediaPipe(rp.landmarks()[0].map { Ponto(it.x(), it.y(), it.z(), it.visibility().orElse(0f)) })
            // o mesmo eixo da captura (Y para cima, +Z para a frente)
            corpo = Esqueleto32.deMediaPipe(rp.worldLandmarks()[0].map { Ponto(it.x(), -it.y(), -it.z(), it.visibility().orElse(0f)) })
        }
        var feicoes: FloatArray? = null
        var olhar: FloatArray? = null
        if (rr != null && rr.faceLandmarks().isNotEmpty()) {
            olhar = OlharIris.de(rr.faceLandmarks()[0].map { Ponto(it.x(), it.y(), it.z(), 1f) })
            feicoes = rr.faceBlendshapes().orElse(null)?.firstOrNull()?.let { cats -> Feicoes52.porNome(cats.map { it.categoryName() to it.score() }) }
        }
        val imgMaos = rm?.landmarks()?.map { m -> m.map { Ponto(it.x(), it.y(), it.z(), 1f) } } ?: emptyList()
        val mundoMaos = rm?.worldLandmarks()?.map { m -> m.map { Ponto(it.x(), -it.y(), -it.z(), 1f) } } ?: emptyList()
        val (e, d) = MaosPeloPulso.separar(imgMaos, mundoMaos, img32.getOrNull(7), img32.getOrNull(14))
        return Resultado(img32, corpo, feicoes, olhar, e, d)
    }

    fun fechar() {
        pose?.close()
        rosto?.close()
        maos?.close()
    }
}

/**
 * O gravador do áudio da tomada: o microfone a 48.000 Hz (o A52s grava nessa taxa; a taxa que vale é a que o AudioRecord
 * aceitou), direto para o .wav aos pedaços, e o par (amostra, hora) do getTimestamp para o relógio dos quadros.
 */
class GravadorAudio(private val boottime: Boolean) {
    private var rec: AudioRecord? = null
    private var wav: Wav? = null
    private val rodando = AtomicBoolean(false)
    private var thread: Thread? = null
    @Volatile var taxa = 48000
        private set
    @Volatile private var refAmostra = 0L
    @Volatile private var refNanos = 0L
    @Volatile var temRelogio = false
        private set

    @android.annotation.SuppressLint("MissingPermission") // a tela só chega aqui com a permissão do microfone
    fun comecar(arquivo: File) {
        // 48 kHz (A52s) com fallback para 44.1 kHz / 16 kHz em outros celulares Android
        var r: AudioRecord? = null
        for (hz in intArrayOf(48000, 44100, 16000)) {
            val min = AudioRecord.getMinBufferSize(hz, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT)
            if (min <= 0) continue
            val cand = runCatching {
                AudioRecord(MediaRecorder.AudioSource.CAMCORDER, hz, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT, maxOf(min, hz))
            }.getOrNull()
            if (cand != null && cand.state == AudioRecord.STATE_INITIALIZED) {
                r = cand
                break
            }
            cand?.release()
        }
        val grav = r ?: throw IllegalStateException("Microfone indisponível neste aparelho (48/44.1/16 kHz).")
        taxa = grav.sampleRate
        val w = Wav(arquivo, taxa)
        rec = grav
        wav = w
        temRelogio = false
        rodando.set(true)
        grav.startRecording()
        thread = Thread {
            val pcm = ShortArray(maxOf(1024, taxa / 10))
            val ts = AudioTimestamp()
            val base = if (boottime) AudioTimestamp.TIMEBASE_BOOTTIME else AudioTimestamp.TIMEBASE_MONOTONIC
            while (rodando.get()) {
                val n = grav.read(pcm, 0, pcm.size)
                if (n > 0) w.escrever(pcm, n)
                if (grav.getTimestamp(ts, base) == AudioRecord.SUCCESS) {
                    refNanos = ts.nanoTime
                    refAmostra = ts.framePosition
                    temRelogio = true
                }
            }
            runCatching { grav.stop() }
            grav.release()
            w.fechar()
        }.apply { name = "audio-filme3d"; start() }
    }

    /** A amostra do áudio em que caiu a hora dada (no mesmo relógio do getTimestamp). */
    fun amostra(nanos: Long): Long = RelogioAudio.amostra(nanos, refAmostra, refNanos, taxa)

    /** Para e espera o .wav ser fechado (o cabeçalho com o tamanho certo). */
    fun parar() {
        rodando.set(false)
        thread?.join(3000)
    }
}

/**
 * O modo "Filme 3D" do app (item 54b): várias tomadas seguidas, cada uma num .PSMOV3D com o corpo, o rosto, as mãos, a
 * câmera virtual e o áudio no mesmo relógio. Quem filma segura o celular apontado para o ator: a câmera **traseira** dá
 * ao mesmo tempo a trajetória (o ARCore: o Galaxy A52s 5G está na lista dos certificados), o corpo, as mãos e o rosto (o
 * MediaPipe na imagem que o ARCore entrega). Sem o ARCore (celular fora da lista), a tomada grava com a câmera parada.
 * A prévia: a imagem da análise com as linhas dos ossos, e o que foi achado em cada quadro.
 */
class Filme3dActivity : ComponentActivity() {
    private lateinit var gl: GLSurfaceView
    private lateinit var telaCameraX: PreviewView
    private var cameraX: CameraSessao? = null
    private lateinit var imagem: ImageView
    private lateinit var linhas: LinhasView
    private lateinit var status: TextView
    private lateinit var altura: EditText
    private lateinit var botaoGravar: Button
    private var sessao: Session? = null
    private var pedirInstalacao = true
    private var analise: AnaliseFilme? = null
    private val fila = Executors.newSingleThreadExecutor()
    private val ocupado = AtomicBoolean(false)
    private val previa = PreviaUdp()
    private var pasta: File? = null
    private var tomadas = 0
    @Volatile private var gravador: GravadorPsmov3d? = null
    private var audio: GravadorAudio? = null
    private var wavTomada: File? = null
    private var envio: Envio? = null
    private var rotacao = 90
    private var relogioBoottime = false
    @Volatile private var inicioNanos = 0L
    @Volatile private var lente: JSONObject? = null
    private var voz: Voz? = null
    // (05/11/2026) a selfie (a câmera da frente pelo CameraX, a câmera virtual parada) e o temporizador antes da tomada
    private var usarSelfie = false
    private var segundos = 3
    private var cancelarContagem: (() -> Unit)? = null
    private lateinit var numero: TextView
    private lateinit var botaoLente: Button
    private lateinit var botaoTempo: Button

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        montarTela()
        voz = VozSistema(this) { ok -> if (ok) runOnUiThread { voz?.falar("Filme 3D. Aponte a câmera traseira para o ator, a uns dois metros, e toque em gravar tomada.") } }
        analise = try {
            AnaliseFilme(this).also { a ->
                if (a.avisos.isNotEmpty()) status.text = "⚠ ${a.avisos.joinToString(" · ")}"
            }
        } catch (e: Exception) {
            status.text = "⚠ Análise MediaPipe indisponível (${e.message}): gravando áudio/vídeo."
            null
        }
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED ||
            checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED)
            requestPermissions(arrayOf(Manifest.permission.CAMERA, Manifest.permission.RECORD_AUDIO), 1)
    }

    private fun botao(texto: String, acao: (Button) -> Unit) = Button(this).apply { text = texto; textSize = 12f; setOnClickListener { acao(this) } }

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
        status = TextView(this).apply { setTextColor(Color.WHITE); setBackgroundColor(0x88000000.toInt()); textSize = 14f; setPadding(16, 8, 16, 8) }
        altura = EditText(this).apply { setText("1.75"); hint = "altura do ator (m)"; setTextColor(Color.WHITE); inputType = android.text.InputType.TYPE_CLASS_NUMBER or android.text.InputType.TYPE_NUMBER_FLAG_DECIMAL }
        botaoGravar = botao("● GRAVAR TOMADA") { alternarGravacao() }
        botaoLente = botao("🤳 USAR A SELFIE") { trocarLente() }
        botaoTempo = botao("⏱ 3 s ANTES") { segundos = Temporizador.proximo(segundos); it.text = "⏱ $segundos s ANTES" }
        numero = TextView(this).apply {
            textSize = 160f; setTextColor(Color.WHITE); typeface = android.graphics.Typeface.DEFAULT_BOLD; gravity = Gravity.CENTER
            setShadowLayer(24f, 0f, 0f, Color.BLACK); visibility = android.view.View.GONE
        }
        val botoes = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            addView(botaoGravar)
            addView(botaoTempo)
            addView(botaoLente)
            addView(botao("WI-FI: MANDAR AO PC") { mandar() })
            addView(botao("PRÉVIA NO PC") { previa.para(null); status.text = "Prévia ao vivo para toda a rede local." })
            addView(altura)
            addView(botao("VOLTAR") { finish() })
        }
        // a imagem da análise ocupa a tela; o GLSurfaceView do ARCore fica num canto mínimo (ele só precisa existir)
        val tudo = FrameLayout(this).apply {
            addView(gl, FrameLayout.LayoutParams(2, 2))
            addView(telaCameraX, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(imagem, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(linhas, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(status, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.TOP))
            addView(numero, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(botoes, FrameLayout.LayoutParams(380, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.END or Gravity.BOTTOM))
        }
        setContentView(tudo)
        status.text = "🎬 Filme 3D: aponte a câmera traseira para o ator e grave as tomadas."
    }

    override fun onResume() {
        super.onResume()
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) return
        if (usarSelfie) {
            ligarSemArCore(Lente.FRONTAL)
            return
        }
        abrirArCore()
    }

    /** (05/11/2026) Troca entre a traseira (com o ARCore: a trajetória da câmera) e a selfie (o CameraX, a câmera parada). */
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
            botaoLente.text = "📷 USAR A TRASEIRA"
            status.text = "🤳 Selfie: a câmera da frente, parada (sem a trajetória do ARCore). Fique a uns 2 metros, de corpo inteiro."
            voz?.falar("Selfie. Fique a uns dois metros, de corpo inteiro.")
        } else {
            botaoLente.text = "🤳 USAR A SELFIE"
            status.text = "📷 Câmera traseira com o ARCore."
            voz?.falar("Câmera traseira.")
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
                    prepararRelogioERotacao(s)
                }
            } catch (e: UnavailableException) {
                status.text = "Sem o ARCore neste celular (${e.javaClass.simpleName}): a câmera virtual fica parada. Se o seu aparelho for certificado para ARCore: atualize o \"Google Play Services para AR\"."
                ligarSemArCore()
            }
        }
        try {
            sessao?.resume()
        } catch (e: Exception) {
            status.text = "A câmera do ARCore não abriu: ${e.message}"
            sessao = null
        }
        gl.onResume()
    }

    /** A rotação da imagem (o sensor fica deitado) e o relógio do sensor da câmera (o boottime casa com o do áudio). */
    private fun prepararRelogioERotacao(s: Session) {
        val cm = getSystemService(CAMERA_SERVICE) as CameraManager
        val c = cm.getCameraCharacteristics(s.cameraConfig.cameraId)
        rotacao = c.get(CameraCharacteristics.SENSOR_ORIENTATION) ?: 90
        relogioBoottime = c.get(CameraCharacteristics.SENSOR_INFO_TIMESTAMP_SOURCE) == CameraCharacteristics.SENSOR_INFO_TIMESTAMP_SOURCE_REALTIME
    }

    /** Sem o ARCore: a câmera traseira pelo CameraX (a da captura), a câmera virtual parada e o relógio monotônico. */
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

    override fun onPause() {
        super.onPause()
        if (gravador != null) pararTomada()
        gl.onPause()
        sessao?.pause()
    }

    override fun onDestroy() {
        envio?.fechar()
        previa.fechar()
        cameraX?.desligar()
        fila.shutdown()
        analise?.fechar()
        sessao?.close()
        voz?.parar()
        super.onDestroy()
    }

    private fun alternarGravacao() {
        // (05/11/2026) o temporizador: 3, 5, 10 ou 12 s com o número na tela e a voz; tocar de novo cancela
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

    private fun comecarTomada() {
        val raiz = pasta ?: File(getExternalFilesDir(null), "sessoes/filme_" + SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date())).also {
            File(it, "tomadas").mkdirs()
            pasta = it
        }
        tomadas++
        val nome = "tomada_%02d".format(tomadas)
        val wav = File(raiz, "tomadas/$nome.wav.tmp")
        val a = GravadorAudio(relogioBoottime)
        a.comecar(wav)
        val toma = JSONObject().put("nome", nome).put("aparelho", Build.MODEL).put("altura_ator_m", (altura.text.toString().toFloatOrNull() ?: 1.75f).toDouble())
            .put("rotacao_graus", rotacao).put("relogio", if (relogioBoottime) "boottime" else "monotonico").put("camera", if (sessao != null) "arcore" else "parada")
        lente?.let { toma.put("lente", it) }
        gravador = GravadorPsmov3d(File(raiz, "tomadas/$nome.psmov3d"), a.taxa, 30,
            if (sessao != null) GravadorPsmov3d.CAMERA_ARCORE else GravadorPsmov3d.CAMERA_PARADA, toma.toString())
        audio = a
        wavTomada = wav
        inicioNanos = 0L
        botaoGravar.text = "■ PARAR $nome"
        status.text = "Gravando $nome (${a.taxa} Hz)." // sem a voz aqui: o microfone da tomada gravaria a fala do app
    }

    private fun pararTomada() {
        val g = gravador ?: return
        gravador = null
        val a = audio
        audio = null
        val wav = wavTomada
        // o áudio fecha na thread dele (o parar espera); a tomada copia o .wav depois, aos pedaços
        fila.execute {
            a?.parar()
            val n = g.quantidade
            g.fechar(wav)
            wav?.delete()
            runOnUiThread {
                status.text = "Tomada $tomadas gravada: $n quadros. Grave outra ou mande ao PC."
                voz?.falar("Tomada $tomadas gravada.")
            }
        }
        botaoGravar.text = "● GRAVAR TOMADA"
    }

    private fun mandar() {
        val p = pasta ?: return run { status.text = "Nenhuma tomada para mandar." }
        if (gravador != null) pararTomada()
        fila.execute {
            val e = Envio(this, p)
            e.abrirManifesto(Manifesto.montar(p, Manifesto.MODO_FILME3D, false, Build.MODEL, alturaPessoa = altura.text.toString().toFloatOrNull() ?: 1.75f,
                medir = Midia::medir, esqueleto = ""))
            envio?.fechar()
            envio = e
            @Suppress("DEPRECATION")
            val ip = (applicationContext.getSystemService(WIFI_SERVICE) as WifiManager).connectionInfo.ipAddress
            val ipTexto = "%d.%d.%d.%d".format(ip and 0xff, ip shr 8 and 0xff, ip shr 16 and 0xff, ip shr 24 and 0xff)
            runOnUiThread { status.text = "WI-FI: $ipTexto:${Envio.PORTA} · código ${e.codigo} (digite no Studio)" }
        }
    }

    /** Um quadro do ARCore (na thread do OpenGL): a pose da câmera e, se a análise estiver livre, a imagem para ela. */
    private fun quadroArCore(s: Session) {
        val f = s.update()
        val cam = f.camera
        val pose = if (cam.trackingState == TrackingState.TRACKING) cam.pose.let { floatArrayOf(it.tx(), it.ty(), it.tz(), it.qx(), it.qy(), it.qz(), it.qw()) } else null
        if (lente == null) cam.imageIntrinsics.let { k ->
            val fo = k.focalLength; val pp = k.principalPoint; val dim = k.imageDimensions
            lente = JSONObject().put("fx", fo[0].toDouble()).put("fy", fo[1].toDouble()).put("cx", pp[0].toDouble()).put("cy", pp[1].toDouble())
                .put("largura", dim[0]).put("altura", dim[1]).put("distorcao", "nao informada pelo ARCore (k = 0)")
        }
        if (!ocupado.compareAndSet(false, true)) return
        val nanos = if (relogioBoottime) f.timestamp else System.nanoTime()
        val bmp = try {
            f.acquireCameraImage().use { img -> Analise.girar(yuvParaBitmap(img), rotacao) }
        } catch (e: NotYetAvailableException) {
            ocupado.set(false)
            return
        }
        analisarDepois(bmp, nanos, pose)
    }

    private fun analisarDepois(bmp: Bitmap, nanos: Long, pose: FloatArray?) {
        fila.execute {
            try {
                if (inicioNanos == 0L) inicioNanos = nanos
                val r = analise?.analisar(bmp, nanos / 1_000_000) ?: return@execute
                val g = gravador
                val a = audio
                if (g != null && a != null && a.temRelogio)
                    g.quadro(QuadroFilme(a.amostra(nanos), (nanos - inicioNanos) / 1e9f, r.corpo, r.feicoes, r.olhar, r.maoE, r.maoD, pose,
                        r.imagem32.takeIf { it.size == Esqueleto32.PONTOS }))
                r.corpo?.let { previa.enviar((nanos - inicioNanos) / 1e9f, it) }
                runOnUiThread {
                    imagem.setImageBitmap(bmp)
                    linhas.pontos = r.imagem32
                    linhas.invalidate()
                    if (gravador == null || g != null) status.text = (if (g != null) "● ${g.quantidade} quadros · " else "") +
                        "corpo ${if (r.corpo != null) "✓" else "—"} · rosto ${if (r.feicoes != null) "✓" else "—"} · mãos ${listOfNotNull(r.maoE, r.maoD).size} · câmera ${if (pose != null) "rastreando" else if (sessao != null) "procurando" else "parada"}"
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

    companion object {
        /** A imagem YUV_420_888 da câmera do ARCore → Bitmap (pela [Yuv.paraArgb]). */
        fun yuvParaBitmap(img: Image): Bitmap {
            val w = img.width; val h = img.height
            val py = img.planes[0]; val pu = img.planes[1]; val pv = img.planes[2]
            fun bytes(p: Image.Plane) = ByteArray(p.buffer.remaining()).also { p.buffer.get(it) }
            val argb = Yuv.paraArgb(bytes(py), bytes(pu), bytes(pv), w, h, py.rowStride, pu.rowStride, pu.pixelStride)
            return Bitmap.createBitmap(argb, w, h, Bitmap.Config.ARGB_8888)
        }
    }
}

/** A conversão de YUV 4:2:0 (os planos do Android) para ARGB, pela fórmula do JPEG/JFIF (ITU-T T.871), a faixa cheia. */
object Yuv {
    fun paraArgb(y: ByteArray, u: ByteArray, v: ByteArray, w: Int, h: Int, linhaY: Int, linhaUv: Int, passoUv: Int): IntArray {
        val o = IntArray(w * h)
        for (j in 0 until h) {
            for (i in 0 until w) {
                val yy = (y[j * linhaY + i].toInt() and 0xFF).toFloat()
                val k = (j / 2) * linhaUv + (i / 2) * passoUv
                val cb = (u[k].toInt() and 0xFF) - 128f
                val cr = (v[k].toInt() and 0xFF) - 128f
                val r = (yy + 1.402f * cr).toInt().coerceIn(0, 255)
                val g = (yy - 0.344136f * cb - 0.714136f * cr).toInt().coerceIn(0, 255)
                val b = (yy + 1.772f * cb).toInt().coerceIn(0, 255)
                o[j * w + i] = (0xFF shl 24) or (r shl 16) or (g shl 8) or b
            }
        }
        return o
    }

    /** A mesma conversão, um pixel a cada [passo] (a prévia na tela, sem pagar a imagem inteira a cada quadro). */
    fun paraArgbReduzido(y: ByteArray, u: ByteArray, v: ByteArray, w: Int, h: Int, linhaY: Int, linhaUv: Int, passoUv: Int, passo: Int): IntArray {
        val rw = w / passo
        val rh = h / passo
        val o = IntArray(rw * rh)
        for (jj in 0 until rh) {
            val j = jj * passo
            for (ii in 0 until rw) {
                val i = ii * passo
                val yy = (y[j * linhaY + i].toInt() and 0xFF).toFloat()
                val k = (j / 2) * linhaUv + (i / 2) * passoUv
                val cb = (u[k].toInt() and 0xFF) - 128f
                val cr = (v[k].toInt() and 0xFF) - 128f
                val r = (yy + 1.402f * cr).toInt().coerceIn(0, 255)
                val g = (yy - 0.344136f * cb - 0.714136f * cr).toInt().coerceIn(0, 255)
                val b = (yy + 1.772f * cb).toInt().coerceIn(0, 255)
                o[jj * rw + ii] = (0xFF shl 24) or (r shl 16) or (g shl 8) or b
            }
        }
        return o
    }
}
