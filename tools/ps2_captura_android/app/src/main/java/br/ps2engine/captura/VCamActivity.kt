package br.ps2engine.captura

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.opengl.GLES11Ext
import android.opengl.GLES20
import android.opengl.GLSurfaceView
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
import android.widget.LinearLayout
import android.widget.SeekBar
import android.widget.TextView
import androidx.activity.ComponentActivity
import com.google.ar.core.ArCoreApk
import com.google.ar.core.Config
import com.google.ar.core.Session
import com.google.ar.core.TrackingState
import com.google.ar.core.exceptions.UnavailableException
import java.io.File
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.FloatBuffer
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.concurrent.Executors
import javax.microedition.khronos.egl.EGLConfig
import javax.microedition.khronos.opengles.GL10

/** Grade de composição cinematográfica (regra dos terços + mira central). */
private class GradeTercoView(ctx: Context) : View(ctx) {
    private val p = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.argb(110, 255, 255, 255)
        strokeWidth = 2f
    }
    private val mira = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.argb(190, 249, 226, 175)
        strokeWidth = 3f
    }

    override fun onDraw(c: Canvas) {
        val w = width.toFloat()
        val h = height.toFloat()
        c.drawLine(w / 3f, 0f, w / 3f, h, p)
        c.drawLine(2f * w / 3f, 0f, 2f * w / 3f, h, p)
        c.drawLine(0f, h / 3f, w, h / 3f, p)
        c.drawLine(0f, 2f * h / 3f, w, 2f * h / 3f, p)
        val cx = w / 2f; val cy = h / 2f
        c.drawLine(cx - 28f, cy, cx + 28f, cy, mira)
        c.drawLine(cx, cy - 28f, cx, cy + 28f, mira)
    }
}

/**
 * 🎥 **Câmera Virtual de Cinema (VCam — 60 fps)**:
 * Usa o ARCore **sem MediaPipe** (0% de carga de IA, celular frio, resposta ultra rápida) para gravar
 * movimentos de câmera cinematográficos de cutscenes ou transmitir ao vivo via UDP (`VCamFormato.pacoteUdp`).
 */
class VCamActivity : ComponentActivity() {
    private lateinit var gl: GLSurfaceView
    private lateinit var status: TextView
    private lateinit var fovLabel: TextView
    private lateinit var ipPc: EditText
    private lateinit var botaoGravar: Button
    private lateinit var botaoAoVivo: Button
    private lateinit var botaoTrava: Button
    private lateinit var botaoSuav: Button

    private var sessao: Session? = null
    private var pedirInstalacao = true
    private val filtro = FiltroVCam()
    private val fila = Executors.newSingleThreadExecutor()
    private val quadrosGravados = mutableListOf<QuadroVCam>()
    private var pasta: File? = null
    private var tomadas = 0
    private var envio: Envio? = null
    @Volatile private var gravando = false
    @Volatile private var aoVivo = false
    @Volatile private var fovGraus = 50f
    @Volatile private var inicioMs = 0L
    @Volatile private var ultimoRaw = floatArrayOf(0f, 0f, 0f)
    @Volatile private var udpSocket: DatagramSocket? = null
    @Volatile private var udpDestino: InetAddress? = null
    private var fpsCount = 0
    private var tFps = 0L
    @Volatile private var fpsAtual = 0f

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        tFps = SystemClock.elapsedRealtime()
        montarTela()
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(arrayOf(Manifest.permission.CAMERA), 1)
        }
    }

    private fun botao(t: String, cor: Int = Color.rgb(49, 50, 68), txtCor: Int = Color.WHITE, acao: (Button) -> Unit) =
        Estilo.botao(Button(this), cor, txtCor).apply {
            text = t; textSize = 11f; setPadding(14, 12, 14, 12)
            setOnClickListener { acao(this) }
        }

    private fun montarTela() {
        gl = GLSurfaceView(this).apply {
            preserveEGLContextOnPause = true
            setEGLContextClientVersion(2)
            setRenderer(DesenhoVCam())
            renderMode = GLSurfaceView.RENDERMODE_CONTINUOUSLY
        }
        status = TextView(this).apply {
            setTextColor(Color.WHITE)
            setBackgroundColor(0xAA11111B.toInt())
            textSize = 13f
            setPadding(16, 10, 16, 10)
            text = "🎥 VCam (60 fps): iniciando ARCore…"
        }
        fovLabel = TextView(this).apply {
            setTextColor(Estilo.AMARELO)
            textSize = 12f
            text = "FOV: 50°"
        }
        val seekFov = SeekBar(this).apply {
            max = 60 // 25°..85°
            progress = 25
            setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
                override fun onProgressChanged(s: SeekBar?, p: Int, fromUser: Boolean) {
                    fovGraus = 25f + p
                    fovLabel.text = "FOV: ${fovGraus.toInt()}°"
                }
                override fun onStartTrackingTouch(s: SeekBar?) {}
                override fun onStopTrackingTouch(s: SeekBar?) {}
            })
        }
        ipPc = EditText(this).apply {
            setText(Atualizacao.lerIpPc(this@VCamActivity))
            hint = "IP do PC (vazio = rede)"
            setTextColor(Color.WHITE)
            setHintTextColor(Color.LTGRAY)
            textSize = 12f
        }
        botaoGravar = botao("● GRAVAR CÂMERA", Color.rgb(203, 74, 110)) { alternarGravacao() }
        botaoAoVivo = botao("📡 AO VIVO: OFF", Color.rgb(49, 50, 68), Estilo.CIANO) { alternarAoVivo() }
        botaoTrava = botao("🔒 EIXO: Livre") { b ->
            filtro.definirTrava(filtro.trava.proximo())
            b.text = "🔒 EIXO: ${filtro.trava.rotulo}"
        }
        botaoSuav = botao("🎯 SUAVIZ.: 60%") { b ->
            filtro.suavizacao = when {
                filtro.suavizacao < 0.2f -> 0.6f
                filtro.suavizacao < 0.75f -> 0.85f
                else -> 0f
            }
            b.text = "🎯 SUAVIZ.: ${(filtro.suavizacao * 100).toInt()}%"
        }
        val painel = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(0xB8181825.toInt())
            setPadding(16, 12, 16, 14)
            addView(LinearLayout(this@VCamActivity).apply {
                orientation = LinearLayout.HORIZONTAL
                addView(fovLabel, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT))
                addView(seekFov, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
            })
            val row1 = LinearLayout(this@VCamActivity).apply {
                orientation = LinearLayout.HORIZONTAL
                listOf(botaoGravar, botaoAoVivo, botao("📍 ZERAR") { filtro.zerarOrigem(ultimoRaw[0], ultimoRaw[1], ultimoRaw[2]) })
                    .forEach { addView(it, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { setMargins(4, 4, 4, 4) }) }
            }
            val row2 = LinearLayout(this@VCamActivity).apply {
                orientation = LinearLayout.HORIZONTAL
                listOf(botaoTrava, botaoSuav, botao("📤 WI-FI", Estilo.CIANO, Estilo.FUNDO) { mandar() })
                    .forEach { addView(it, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { setMargins(4, 4, 4, 4) }) }
            }
            val row3 = LinearLayout(this@VCamActivity).apply {
                orientation = LinearLayout.HORIZONTAL
                addView(ipPc, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
                addView(botao("VOLTAR") { finish() }, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { setMargins(8, 0, 0, 0) })
            }
            addView(row1); addView(row2); addView(row3)
        }
        setContentView(FrameLayout(this).apply {
            addView(gl, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(GradeTercoView(this@VCamActivity), FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(status, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.TOP))
            addView(painel, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.BOTTOM))
        })
    }

    private fun alternarAoVivo() {
        aoVivo = !aoVivo
        if (aoVivo) {
            val ip = ipPc.text.toString().trim()
            if (ip.isNotEmpty()) Atualizacao.salvarIpPc(this, ip)
            fila.execute {
                runCatching {
                    udpDestino = InetAddress.getByName(ip.ifBlank { "255.255.255.255" })
                    if (udpSocket == null) udpSocket = DatagramSocket().also { it.broadcast = true }
                }
            }
            botaoAoVivo.text = "📡 AO VIVO: ON"
            botaoAoVivo.background = Estilo.arredondado(Color.rgb(30, 140, 90), 28f)
        } else {
            botaoAoVivo.text = "📡 AO VIVO: OFF"
            botaoAoVivo.background = Estilo.arredondado(Color.rgb(49, 50, 68), 28f)
        }
    }

    private fun alternarGravacao() {
        if (!gravando) {
            synchronized(quadrosGravados) { quadrosGravados.clear() }
            inicioMs = SystemClock.elapsedRealtime()
            gravando = true
            botaoGravar.text = "■ PARAR"
        } else {
            gravando = false
            botaoGravar.text = "● GRAVAR CÂMERA"
            val copia = synchronized(quadrosGravados) { quadrosGravados.toList() }
            if (copia.isEmpty()) {
                status.text = "Nenhum quadro rastreado gravado."
                return
            }
            tomadas++
            val nome = "vcam_%02d".format(tomadas)
            fila.execute {
                val raiz = pasta ?: File(getExternalFilesDir(null), "sessoes/vcam_" + SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date())).also {
                    File(it, "camera").mkdirs()
                    pasta = it
                }
                val arq = File(raiz, "camera/$nome.json")
                arq.writeText(VCamFormato.jsonTomada(nome, copia, filtro.suavizacao, filtro.trava).toString(2))
                runOnUiThread { status.text = "✔ Salvo: ${arq.name} (${copia.size} quadros)." }
            }
        }
    }

    private fun mandar() {
        val p = pasta ?: return run { status.text = "Grave uma tomada de câmera primeiro." }
        fila.execute {
            val e = Envio(this, p)
            e.abrirManifesto(Manifesto.montar(p, Manifesto.MODO_FILME3D, false, android.os.Build.MODEL, esqueleto = "", medir = Midia::medir).put("vcam", true))
            envio?.fechar()
            envio = e
            val ipTexto = RedeLocal.ipLocal() ?: "sem Wi-Fi"
            runOnUiThread { status.text = "📤 WI-FI: $ipTexto:${Envio.PORTA} · código ${e.codigo}" }
        }
    }

    override fun onResume() {
        super.onResume()
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) return
        if (sessao == null) {
            try {
                if (ArCoreApk.getInstance().requestInstall(this, pedirInstalacao) == ArCoreApk.InstallStatus.INSTALL_REQUESTED) {
                    pedirInstalacao = false
                    return
                }
                sessao = Session(this).also { s ->
                    s.configure(Config(s).apply {
                        focusMode = Config.FocusMode.AUTO
                        updateMode = Config.UpdateMode.LATEST_CAMERA_IMAGE
                    })
                }
            } catch (e: UnavailableException) {
                status.text = "✖ VCam precisa de ARCore neste celular (${e.javaClass.simpleName})."
                return
            }
        }
        runCatching { sessao?.resume() }
        gl.onResume()
    }

    override fun onPause() {
        super.onPause()
        gl.onPause()
        sessao?.pause()
    }

    override fun onDestroy() {
        envio?.fechar()
        fila.execute { udpSocket?.close(); udpSocket = null }
        fila.shutdown()
        sessao?.close()
        super.onDestroy()
    }

    private inner class DesenhoVCam : GLSurfaceView.Renderer {
        private var textura = 0
        private var programa = 0
        private val quadPos: FloatBuffer = ByteBuffer.allocateDirect(8 * 4).order(ByteOrder.nativeOrder()).asFloatBuffer().apply {
            put(floatArrayOf(-1f, -1f, 1f, -1f, -1f, 1f, 1f, 1f)); position(0)
        }
        private val quadUv: FloatBuffer = ByteBuffer.allocateDirect(8 * 4).order(ByteOrder.nativeOrder()).asFloatBuffer().apply {
            put(floatArrayOf(0f, 1f, 1f, 1f, 0f, 0f, 1f, 0f)); position(0)
        }
        private val uvTransformado: FloatBuffer = ByteBuffer.allocateDirect(8 * 4).order(ByteOrder.nativeOrder()).asFloatBuffer().apply {
            put(floatArrayOf(0f, 1f, 1f, 1f, 0f, 0f, 1f, 0f)); position(0)
        }
        private var uvInicializado = false

        private fun compilar(tipo: Int, src: String): Int = GLES20.glCreateShader(tipo).also {
            GLES20.glShaderSource(it, src)
            GLES20.glCompileShader(it)
        }

        override fun onSurfaceCreated(g: GL10?, c: EGLConfig?) {
            val t = IntArray(1)
            GLES20.glGenTextures(1, t, 0)
            textura = t[0]
            GLES20.glBindTexture(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, textura)
            GLES20.glTexParameteri(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, GLES20.GL_TEXTURE_MIN_FILTER, GLES20.GL_LINEAR)
            GLES20.glTexParameteri(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, GLES20.GL_TEXTURE_MAG_FILTER, GLES20.GL_LINEAR)
            val vs = compilar(GLES20.GL_VERTEX_SHADER, "attribute vec4 aPos; attribute vec2 aUv; varying vec2 vUv; void main(){ gl_Position=aPos; vUv=aUv; }")
            val fs = compilar(GLES20.GL_FRAGMENT_SHADER, "#extension GL_OES_EGL_image_external : require\nprecision mediump float; varying vec2 vUv; uniform samplerExternalOES uTex; void main(){ gl_FragColor=texture2D(uTex, vUv); }")
            programa = GLES20.glCreateProgram().also { GLES20.glAttachShader(it, vs); GLES20.glAttachShader(it, fs); GLES20.glLinkProgram(it) }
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
            val f = runCatching { s.update() }.getOrNull() ?: return
            if (!uvInicializado || f.hasDisplayGeometryChanged()) {
                f.transformDisplayUvCoords(quadUv, uvTransformado)
                uvTransformado.position(0)
                uvInicializado = true
            }
            GLES20.glUseProgram(programa)
            val aPos = GLES20.glGetAttribLocation(programa, "aPos")
            val aUv = GLES20.glGetAttribLocation(programa, "aUv")
            GLES20.glEnableVertexAttribArray(aPos)
            GLES20.glVertexAttribPointer(aPos, 2, GLES20.GL_FLOAT, false, 0, quadPos)
            GLES20.glEnableVertexAttribArray(aUv)
            GLES20.glVertexAttribPointer(aUv, 2, GLES20.GL_FLOAT, false, 0, uvTransformado)
            GLES20.glActiveTexture(GLES20.GL_TEXTURE0)
            GLES20.glBindTexture(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, textura)
            GLES20.glDrawArrays(GLES20.GL_TRIANGLE_STRIP, 0, 4)

            val cam = f.camera
            fpsCount++
            val agora = SystemClock.elapsedRealtime()
            if (agora - tFps >= 500L) {
                fpsAtual = fpsCount * 1000f / (agora - tFps)
                fpsCount = 0; tFps = agora
            }
            if (cam.trackingState != TrackingState.TRACKING) {
                runOnUiThread { status.text = "🎥 VCam ${"%.0f".format(fpsAtual)} fps · procurando chão/paredes…" }
                return
            }
            val p = cam.pose
            ultimoRaw = floatArrayOf(p.tx(), p.ty(), p.tz())
            val tSeg = if (inicioMs > 0L) (agora - inicioMs) / 1000f else agora / 1000f
            val q = filtro.aplicar(tSeg, p.tx(), p.ty(), p.tz(), p.qx(), p.qy(), p.qz(), p.qw(), fovGraus)
            if (gravando) synchronized(quadrosGravados) { quadrosGravados.add(q) }
            if (aoVivo) {
                val bytes = VCamFormato.pacoteUdp(q)
                fila.execute { runCatching { udpSocket?.send(DatagramPacket(bytes, bytes.size, udpDestino, Envio.PORTA_PREVIA)) } }
            }
            if (fpsCount == 1) {
                val rec = if (gravando) "● REC ${synchronized(quadrosGravados) { quadrosGravados.size }}q · " else ""
                runOnUiThread {
                    status.text = "$rec${"%.0f".format(fpsAtual)} fps · X=${"%.2f".format(q.tx)} Y=${"%.2f".format(q.ty)} Z=${"%.2f".format(q.tz)} · ${filtro.trava.rotulo}"
                }
            }
        }
    }
}
