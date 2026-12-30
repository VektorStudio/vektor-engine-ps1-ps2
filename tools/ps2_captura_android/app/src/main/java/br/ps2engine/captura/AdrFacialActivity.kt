package br.ps2engine.captura

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.RectF
import android.os.Build
import android.os.Bundle
import android.os.SystemClock
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.WindowManager
import android.widget.Button
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import androidx.activity.ComponentActivity
import androidx.camera.view.PreviewView
import com.google.mediapipe.framework.image.BitmapImageBuilder
import com.google.mediapipe.tasks.core.BaseOptions
import com.google.mediapipe.tasks.vision.core.RunningMode
import com.google.mediapipe.tasks.vision.facelandmarker.FaceLandmarker
import org.json.JSONObject
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicBoolean

/** Guia oval para enquadrar o rosto em close (50 cm) no modo ADR Facial. */
private class GuiaRostoView(ctx: Context) : View(ctx) {
    private val oval = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.argb(180, 245, 194, 231)
        style = Paint.Style.STROKE
        strokeWidth = 5f
    }
    var rostoDetectado: Boolean = false
        set(v) {
            field = v
            oval.color = if (v) Color.argb(220, 120, 240, 150) else Color.argb(180, 245, 194, 231)
            invalidate()
        }

    override fun onDraw(c: Canvas) {
        val w = width.toFloat()
        val h = height.toFloat()
        val rx = w * 0.30f
        val ry = h * 0.24f
        val cx = w / 2f
        val cy = h * 0.43f
        c.drawOval(RectF(cx - rx, cy - ry, cx + rx, cy + ry), oval)
    }
}

/**
 * 🎙 **ADR Facial & Voz em Close (50 cm)**:
 * Modo dedicado estilo estúdio AAA para gravar **só rosto (52 feições + olhar pela íris) + voz WAV**
 * a curta distância (muito mais precisão labial e de expressão do que a 2 metros), sem rodar Pose/Mãos/ARCore.
 * O arquivo `.psmov3d` gerado pode ser mesclado sobre qualquer tomada de corpo no PC (`AdrMescla`).
 */
class AdrFacialActivity : ComponentActivity() {
    private lateinit var telaCamera: PreviewView
    private lateinit var imagem: ImageView
    private lateinit var guia: GuiaRostoView
    private lateinit var status: TextView
    private lateinit var medidores: TextView
    private lateinit var numero: TextView
    private lateinit var botaoGravar: Button
    private lateinit var botaoLente: Button
    private lateinit var botaoTempo: Button

    private var cameraX: CameraSessao? = null
    private var face: FaceLandmarker? = null
    private val fila = Executors.newSingleThreadExecutor()
    private val ocupado = AtomicBoolean(false)
    private var usarSelfie = true
    private var segundos = 3
    private var cancelarContagem: (() -> Unit)? = null
    private var voz: Voz? = null
    private var pasta: File? = null
    private var tomadas = 0
    private var envio: Envio? = null
    @Volatile private var gravador: GravadorPsmov3d? = null
    private var audio: GravadorAudio? = null
    private var wavAtual: File? = null
    @Volatile private var inicioNanos = 0L

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        montarTela()
        voz = VozSistema(this) { ok -> if (ok) runOnUiThread { voz?.falar("Modo ADR Facial. Enquadre o rosto no oval a cerca de cinquenta centímetros.") } }
        face = runCatching {
            FaceLandmarker.createFromOptions(
                this,
                FaceLandmarker.FaceLandmarkerOptions.builder()
                    .setBaseOptions(BaseOptions.builder().setModelAssetPath("face_landmarker.task").build())
                    .setRunningMode(RunningMode.VIDEO)
                    .setNumFaces(1)
                    .setOutputFaceBlendshapes(true)
                    .build(),
            )
        }.onFailure { e -> status.text = "✖ FaceLandmarker indisponível: ${e.message}" }.getOrNull()

        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED ||
            checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(arrayOf(Manifest.permission.CAMERA, Manifest.permission.RECORD_AUDIO), 1)
        } else {
            ligarCamera()
        }
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<String>, grantResults: IntArray) {
        @Suppress("DEPRECATION")
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) ligarCamera()
    }

    private fun botao(t: String, cor: Int = Color.rgb(49, 50, 68), corTexto: Int = Color.WHITE, acao: (Button) -> Unit) =
        Estilo.botao(Button(this), cor, corTexto).apply {
            text = t; textSize = 11f; setPadding(14, 12, 14, 12)
            setOnClickListener { acao(this) }
        }

    private fun montarTela() {
        telaCamera = PreviewView(this)
        imagem = ImageView(this).apply { scaleType = ImageView.ScaleType.FIT_CENTER; visibility = View.GONE }
        guia = GuiaRostoView(this)
        status = TextView(this).apply {
            setTextColor(Color.WHITE)
            setBackgroundColor(0xAA11111B.toInt())
            textSize = 13f
            setPadding(16, 10, 16, 10)
            text = "🎙 ADR Facial: enquadre o rosto no oval (~50 cm)."
        }
        medidores = TextView(this).apply {
            setTextColor(Estilo.ROSA)
            setBackgroundColor(0xAA11111B.toInt())
            textSize = 12f
            setPadding(16, 8, 16, 8)
            text = "Mandíbula: — · Sorriso: — · Piscar: — · Olhar: —"
        }
        numero = TextView(this).apply {
            textSize = 150f; setTextColor(Color.WHITE); typeface = android.graphics.Typeface.DEFAULT_BOLD
            gravity = Gravity.CENTER; setShadowLayer(24f, 0f, 0f, Color.BLACK); visibility = View.GONE
        }
        botaoGravar = botao("● GRAVAR ADR", Color.rgb(203, 74, 110)) { alternarGravacao() }
        botaoTempo = botao("⏱ $segundos s ANTES") { segundos = Temporizador.proximo(segundos); it.text = "⏱ $segundos s ANTES" }
        botaoLente = botao("📷 TRASEIRA") {
            if (gravador != null) return@botao
            usarSelfie = !usarSelfie
            it.text = if (usarSelfie) "📷 TRASEIRA" else "🤳 SELFIE"
            ligarCamera()
        }
        val row1 = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            listOf(botaoGravar, botaoTempo, botaoLente).forEach {
                addView(it, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { setMargins(4, 4, 4, 4) })
            }
        }
        val row2 = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            addView(botao("📤 MANDAR WI-FI", Estilo.CIANO, Estilo.FUNDO) { mandar() },
                LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { setMargins(4, 4, 4, 4) })
            addView(botao("VOLTAR") { finish() },
                LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { setMargins(4, 4, 4, 4) })
        }
        val painel = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(0xC0181825.toInt())
            setPadding(12, 10, 12, 12)
            addView(medidores)
            addView(row1)
            addView(row2)
        }
        setContentView(FrameLayout(this).apply {
            addView(telaCamera, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(imagem, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(guia, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(status, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.TOP))
            addView(numero, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(painel, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.BOTTOM))
        })
    }

    private fun ligarCamera() {
        cameraX?.desligar()
        cameraX = CameraSessao(this, this, telaCamera) { img ->
            if (!ocupado.compareAndSet(false, true)) {
                img.close()
                return@CameraSessao
            }
            val c = cameraX
            val bmp = if (c != null) Analise.preparar(img.toBitmap(), img.cropRect, img.imageInfo.rotationDegrees, c.analiseTamanho.width, c.analiseTamanho.height) else null
            img.close()
            if (bmp == null) ocupado.set(false) else processarQuadro(bmp, System.nanoTime())
        }.also { it.ligar(if (usarSelfie) Lente.FRONTAL else Lente.TRASEIRA) }
    }

    private fun processarQuadro(bmp: Bitmap, nanos: Long) {
        fila.execute {
            try {
                if (inicioNanos == 0L) inicioNanos = nanos
                val tSeg = (nanos - inicioNanos) / 1e9f
                val rr = face?.detectForVideo(BitmapImageBuilder(bmp).build(), nanos / 1_000_000)
                var feicoes: FloatArray? = null
                var olhar: FloatArray? = null
                if (rr != null && rr.faceLandmarks().isNotEmpty()) {
                    olhar = OlharIris.de(rr.faceLandmarks()[0].map { Ponto(it.x(), it.y(), it.z(), 1f) })
                    feicoes = rr.faceBlendshapes().orElse(null)?.firstOrNull()?.let { cats ->
                        Feicoes52.porNome(cats.map { it.categoryName() to it.score() })
                    }
                }
                val g = gravador
                val a = audio
                if (g != null && feicoes != null) {
                    val am = if (a != null && a.temRelogio) a.amostra(nanos) else (tSeg * 48000f).toLong()
                    g.quadro(QuadroFilme(am, tSeg, null, feicoes, olhar, null, null, null, null))
                }
                val f = feicoes
                val o = olhar
                runOnUiThread {
                    guia.rostoDetectado = f != null
                    if (f != null) {
                        fun pct(nome: String): Int {
                            val idx = Feicoes52.NOMES.indexOf(nome)
                            val v = if (idx >= 0 && idx < f.size && f[idx].isFinite()) f[idx] else 0f
                            return (v * 100f).toInt()
                        }
                        val olharTxt = if (o != null) "${"%.2f".format(o[0])}" else "—"
                        medidores.text = "Boca: ${pct("jawOpen")}% · Sorriso: ${(pct("mouthSmileLeft") + pct("mouthSmileRight")) / 2}% · Piscar: ${(pct("eyeBlinkLeft") + pct("eyeBlinkRight")) / 2}% · Olhar: $olharTxt"
                    } else {
                        medidores.text = "Rosto não detectado — aproxime a ~50 cm com boa luz."
                    }
                    if (g != null) {
                        status.text = "● REC ADR #${tomadas} · ${g.quantidade} quadros · ${if (f != null) "rosto ✓" else "rosto —"}"
                    }
                }
            } finally {
                ocupado.set(false)
            }
        }
    }

    private fun alternarGravacao() {
        cancelarContagem?.let {
            it(); cancelarContagem = null; botaoGravar.text = "● GRAVAR ADR"; return
        }
        if (gravador != null) return pararTomada()
        botaoGravar.text = "✖ CANCELAR"
        cancelarContagem = Temporizador.contar(segundos, numero, voz) {
            cancelarContagem = null
            comecarTomada()
        }
    }

    private fun comecarTomada() {
        val raiz = pasta ?: File(getExternalFilesDir(null), "sessoes/adr_" + SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date())).also {
            File(it, "tomadas").mkdirs()
            pasta = it
        }
        tomadas++
        val nome = "adr_%02d".format(tomadas)
        val wav = File(raiz, "tomadas/$nome.wav.tmp")
        var taxa = 48000
        var ga: GravadorAudio? = null
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED) {
            runCatching {
                val a = GravadorAudio(false)
                a.comecar(wav)
                taxa = a.taxa
                ga = a
            }
        }
        val meta = JSONObject()
            .put("nome", nome)
            .put("adr_facial", true)
            .put("aparelho", Build.MODEL)
            .put("lente", if (usarSelfie) "selfie" else "traseira")
        gravador = GravadorPsmov3d(File(raiz, "tomadas/$nome.psmov3d"), taxa, 30, GravadorPsmov3d.CAMERA_PARADA, meta.toString())
        audio = ga
        wavAtual = if (ga != null) wav else null
        inicioNanos = 0L
        botaoGravar.text = "■ PARAR ADR"
        status.text = "● Gravando ADR $nome ($taxa Hz)…"
    }

    private fun pararTomada() {
        val g = gravador ?: return
        gravador = null
        val a = audio; audio = null
        val wav = wavAtual; wavAtual = null
        fila.execute {
            a?.parar()
            val n = g.quantidade
            g.fechar(wav)
            wav?.delete()
            runOnUiThread {
                status.text = "✔ ADR #$tomadas salvo ($n quadros de rosto + voz)."
                voz?.falar("ADR gravado.")
            }
        }
        botaoGravar.text = "● GRAVAR ADR"
    }

    private fun mandar() {
        val p = pasta ?: return run { status.text = "Grave um ADR primeiro." }
        if (gravador != null) pararTomada()
        fila.execute {
            val e = Envio(this, p)
            e.abrirManifesto(Manifesto.montar(p, Manifesto.MODO_FILME3D, false, Build.MODEL, esqueleto = "", medir = Midia::medir).put("adr_facial", true))
            envio?.fechar()
            envio = e
            val ipTexto = RedeLocal.ipLocal() ?: "sem Wi-Fi"
            runOnUiThread { status.text = "📤 WI-FI: $ipTexto:${Envio.PORTA} · código ${e.codigo}" }
        }
    }

    override fun onPause() {
        super.onPause()
        if (gravador != null) pararTomada()
    }

    override fun onDestroy() {
        cancelarContagem?.invoke()
        envio?.fechar()
        cameraX?.desligar()
        fila.shutdown()
        face?.close()
        voz?.parar()
        super.onDestroy()
    }
}
