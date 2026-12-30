package br.ps2engine.captura

import android.Manifest
import android.annotation.SuppressLint
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Color
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.hardware.camera2.CameraCaptureSession
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraDevice
import android.hardware.camera2.CameraManager
import android.hardware.camera2.CaptureRequest
import android.hardware.camera2.CaptureResult
import android.hardware.camera2.TotalCaptureResult
import android.media.Image
import android.net.wifi.WifiManager
import android.opengl.GLES11Ext
import android.opengl.GLES20
import android.opengl.GLSurfaceView
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.HandlerThread
import android.os.SystemClock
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
import com.google.ar.core.CameraConfig
import com.google.ar.core.CameraConfigFilter
import com.google.ar.core.Config
import com.google.ar.core.Plane
import com.google.ar.core.Session
import com.google.ar.core.SharedCamera
import com.google.ar.core.TrackingState
import com.google.ar.core.exceptions.NotYetAvailableException
import com.google.ar.core.exceptions.UnavailableException
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.EnumSet
import java.util.Locale
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicBoolean
import javax.microedition.khronos.egl.EGLConfig
import javax.microedition.khronos.opengles.GL10

/**
 * O Modelo 3D pelo jeito 1 (item 57): outra pessoa anda em volta da pessoa parada, em 3 alturas, e o app tira ~100 fotos
 * sozinho, guiado pela [Cobertura] (a voz diz para que lado andar e quantas fotos faltam). Com o ARCore, a câmera é
 * compartilhada ([SharedCamera]): o app monta o pedido do Camera2 com as travas de fotogrametria ([Travas]: 1/250 s, o ISO
 * compensado e o branco preso) e o ARCore dá, em cada quadro, a pose da câmera, a imagem (a maior que o celular dá para a
 * CPU) e a profundidade. Sem o ARCore, a câmera comum (o [CameraSessao], com as mesmas travas e as fotos na resolução
 * cheia) e a bússola para o ângulo em volta. No fim, a volta do vídeo (o CameraX, 1080p, travado) e o pacote para o PC.
 * Dois jeitos de usar o ARCore (o botão ARCORE, guardado no celular): a câmera compartilhada (com as travas) ou a sessão
 * normal do ARCore (as poses e a profundidade, sem as travas: o celular escolhe a exposição). Se a compartilhada não abrir
 * no aparelho, o app troca sozinho para a normal e avisa; o poses.json diz qual valeu.
 */
class ModeloVoltaActivity : ComponentActivity(), SensorEventListener {
    private lateinit var gl: GLSurfaceView
    private lateinit var telaCameraX: PreviewView
    private lateinit var imagem: ImageView
    private lateinit var status: TextView
    private lateinit var info: TextView
    private lateinit var altura: EditText
    private lateinit var botaoComecar: Button
    private lateinit var voz: Voz
    private lateinit var audio: Audio
    private val cobertura = Cobertura()
    private val pasta: File by lazy { File(getExternalFilesDir(null), "sessoes/modelo_" + SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date())) }
    private val jeitoCaptura: Jeito by lazy { Jeito.doCodigo(intent.getStringExtra(ChecklistActivity.EXTRA_JEITO)) ?: Jeito.VOLTA }
    private val modoObjeto: Boolean get() = jeitoCaptura == Jeito.OBJETO
    private lateinit var registro: RegistroFotos
    private val fila = Executors.newSingleThreadExecutor()
    private val ocupado = AtomicBoolean(false)
    @Volatile private var capturando = false
    @Volatile private var marcarCentro = false
    private var envio: Envio? = null
    private val inicio = SystemClock.elapsedRealtime()
    private var ultimaFala = ""
    private var ultimaFalaT = 0f

    // o ARCore com a câmera compartilhada
    private var sessao: Session? = null
    private var compartilhada: SharedCamera? = null
    private var pedirInstalacao = true
    private var arAtivo = false
    private var cameraId = ""
    private var dispositivo: CameraDevice? = null
    private var captura: CameraCaptureSession? = null
    private var linha: HandlerThread? = null
    private var handler: Handler? = null
    @Volatile private var exposicaoNs = 0L
    @Volatile private var iso = 0
    private var travado = false
    private var comProf = false
    private lateinit var botaoArCore: Button
    private val prefs by lazy { getSharedPreferences("modelo_volta", MODE_PRIVATE) }
    private var usarCompartilhada: Boolean
        get() = prefs.getBoolean("compartilhada", true)
        set(v) = prefs.edit().putBoolean("compartilhada", v).apply()
    private val normal: Boolean get() = sessao != null && compartilhada == null

    // sem o ARCore: a câmera comum e a bússola
    private var cameraX: CameraSessao? = null
    @Volatile private var azimute = Float.NaN
    @Volatile private var nitidezX = 0f

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        registro = RegistroFotos(pasta)
        montarTela()
        voz = VozSistema(this) { ok ->
            if (ok) runOnUiThread {
                val msg = if (modoObjeto) "Objeto 3D. Deixe o objeto no meio da tela e toque em começar."
                else AlturaVolta.MEDIA.fala + " A pessoa no meio da tela, de frente. Toque em começar."
                falar(msg, 0f)
            }
        }
        audio = Audio(this) {}
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED)
            requestPermissions(arrayOf(Manifest.permission.CAMERA, Manifest.permission.RECORD_AUDIO), 1)
        (getSystemService(SENSOR_SERVICE) as SensorManager).let { sm ->
            sm.getDefaultSensor(Sensor.TYPE_ROTATION_VECTOR)?.let { sm.registerListener(this, it, SensorManager.SENSOR_DELAY_UI) }
        }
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
        status = TextView(this).apply { setTextColor(Color.WHITE); setBackgroundColor(0x88000000.toInt()); textSize = 15f; setPadding(16, 8, 16, 8) }
        info = TextView(this).apply { setTextColor(Color.YELLOW); textSize = 12f; setPadding(16, 4, 16, 4) }
        altura = EditText(this).apply {
            setText(if (modoObjeto) "0.50" else "1.75")
            hint = if (modoObjeto) "tamanho do objeto (m)" else "altura da pessoa (m)"
            setTextColor(Color.WHITE)
            inputType = android.text.InputType.TYPE_CLASS_NUMBER or android.text.InputType.TYPE_NUMBER_FLAG_DECIMAL
        }
        botaoComecar = botao("▶ COMEÇAR (de frente)") { comecar() }
        botaoArCore = botao(textoArCore()) { trocarArCore() }
        val botoes = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            addView(botaoComecar)
            addView(botaoArCore)
            addView(botao("🎥 VOLTA DO VÍDEO") { voltaDoVideo(it) })
            addView(botao("✔ TERMINAR E MANDAR") { terminar() })
            addView(botao("ZIP: QUICK SHARE / BT") { compartilharZip() })
            addView(altura)
            addView(botao("VOLTAR") { finish() })
        }
        val tudo = FrameLayout(this).apply {
            addView(gl, FrameLayout.LayoutParams(2, 2))
            addView(telaCameraX, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(imagem, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(LinearLayout(this@ModeloVoltaActivity).apply {
                orientation = LinearLayout.VERTICAL
                addView(status)
                addView(info)
            }, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.TOP))
            addView(botoes, FrameLayout.LayoutParams(380, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.END or Gravity.BOTTOM))
        }
        setContentView(tudo)
        status.text = if (modoObjeto) "📦 Objeto / Prop 3D: posicione o objeto no centro e ande em volta."
        else "🧍 Modelo 3D, jeito 1: a pessoa parada em pose A no meio da sala."
    }

    private fun tempo() = (SystemClock.elapsedRealtime() - inicio) / 1000f

    /** A voz, sem repetir a mesma frase seguida (só depois de 6 s). */
    private fun falar(t: String, agora: Float) {
        status.text = t
        if (t == ultimaFala && agora - ultimaFalaT < 6f) return
        ultimaFala = t
        ultimaFalaT = agora
        voz.falar(t)
    }

    // ------------------------------------------------------------------ o ARCore com a câmera compartilhada (ou o normal)

    private fun textoArCore() = if (usarCompartilhada) "ARCORE: COMPARTILHADA (TRAVAS)" else "ARCORE: NORMAL (SEM TRAVAS)"

    /** O botão ARCORE (antes de começar): troca o jeito e abre a câmera de novo. */
    private fun trocarArCore() {
        if (capturando) return run { status.text = "Troque o jeito do ARCore antes de começar." }
        usarCompartilhada = !usarCompartilhada
        reabrirArCore()
    }

    private fun reabrirArCore() {
        gl.onPause()
        fecharCamera()
        sessao?.close()
        sessao = null
        compartilhada = null
        botaoArCore.text = textoArCore()
        onResume()
    }

    /** A compartilhada falhou no aparelho: a sessão normal do ARCore (as poses e a profundidade, sem as travas). */
    private fun caiuCompartilhada(motivo: String) = runOnUiThread {
        if (!usarCompartilhada || capturando) return@runOnUiThread
        usarCompartilhada = false
        status.text = "A câmera compartilhada não abriu ($motivo): fica o ARCore normal, sem as travas."
        reabrirArCore()
    }

    override fun onResume() {
        super.onResume()
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) return
        if (sessao == null && cameraX == null) {
            try {
                if (ArCoreApk.getInstance().requestInstall(this, pedirInstalacao) == ArCoreApk.InstallStatus.INSTALL_REQUESTED) {
                    pedirInstalacao = false
                    return
                }
                val s = if (usarCompartilhada) Session(this, EnumSet.of(Session.Feature.SHARED_CAMERA)) else Session(this)
                // a maior imagem que o celular dá para a CPU (as fotos da fotogrametria saem dela)
                val cfgs = s.getSupportedCameraConfigs(CameraConfigFilter(s).setFacingDirection(CameraConfig.FacingDirection.BACK))
                cfgs.maxByOrNull { it.imageSize.width * it.imageSize.height }?.let { s.cameraConfig = it }
                comProf = s.isDepthModeSupported(Config.DepthMode.AUTOMATIC)
                s.configure(Config(s).apply {
                    focusMode = Config.FocusMode.AUTO
                    updateMode = Config.UpdateMode.LATEST_CAMERA_IMAGE
                    planeFindingMode = Config.PlaneFindingMode.HORIZONTAL
                    depthMode = if (comProf) Config.DepthMode.AUTOMATIC else Config.DepthMode.DISABLED
                })
                sessao = s
                compartilhada = if (usarCompartilhada) s.sharedCamera else null
                cameraId = s.cameraConfig.cameraId
                registro.cameraAr = if (usarCompartilhada) "compartilhada" else "normal"
                val t = s.cameraConfig.imageSize
                info.text = "ARCore ${registro.cameraAr}: fotos de ${t.width}x${t.height}" + if (comProf) " · com a profundidade" else " · sem a profundidade"
            } catch (e: UnavailableException) {
                status.text = "Sem o ARCore (${e.javaClass.simpleName}): o app guia pela bússola e o PC usa a sua altura para a escala."
                registro.arcore = false
                ligarSemArCore()
                return
            }
        }
        if (compartilhada != null) abrirCamera()
        else if (sessao != null && !arAtivo) runCatching { sessao?.resume(); arAtivo = true }.onFailure { e -> status.text = "O ARCore não começou: ${e.message}" }
        gl.onResume()
    }

    @SuppressLint("MissingPermission")
    private fun abrirCamera() {
        val sc = compartilhada ?: return
        if (dispositivo != null) return
        val lt = HandlerThread("camera-modelo").also { it.start() }
        linha = lt
        val h = Handler(lt.looper)
        handler = h
        val cm = getSystemService(CAMERA_SERVICE) as CameraManager
        val cb = sc.createARDeviceStateCallback(object : CameraDevice.StateCallback() {
            override fun onOpened(d: CameraDevice) {
                dispositivo = d
                val superficies = sc.arCoreSurfaces
                d.createCaptureSession(superficies, sc.createARSessionStateCallback(object : CameraCaptureSession.StateCallback() {
                    override fun onConfigured(c: CameraCaptureSession) {
                        captura = c
                        pedir(capturando) // de volta de uma pausa no meio da captura: travado de novo
                    }

                    override fun onActive(c: CameraCaptureSession) {
                        if (!arAtivo) runCatching { sessao?.resume(); arAtivo = true }.onFailure { e -> caiuCompartilhada(e.message ?: "o ARCore não começou") }
                    }

                    override fun onConfigureFailed(c: CameraCaptureSession) = caiuCompartilhada("a sessão da câmera")
                }, h), h)
            }

            override fun onDisconnected(d: CameraDevice) = d.close()
            override fun onError(d: CameraDevice, e: Int) {
                d.close()
                dispositivo = null
                caiuCompartilhada("erro $e")
            }
        }, h)
        cm.openCamera(cameraId, cb, h)
    }

    /** O pedido repetido da câmera: o automático (lendo a exposição e o ISO) ou com as travas de fotogrametria. */
    private fun pedir(travar: Boolean) {
        val d = dispositivo ?: return
        val c = captura ?: return
        val sc = compartilhada ?: return
        val r = d.createCaptureRequest(CameraDevice.TEMPLATE_RECORD)
        sc.arCoreSurfaces.forEach { r.addTarget(it) }
        if (travar) {
            val car = (getSystemService(CAMERA_SERVICE) as CameraManager).getCameraCharacteristics(cameraId)
            val faixa = car.get(CameraCharacteristics.SENSOR_INFO_SENSITIVITY_RANGE)
            r.set(CaptureRequest.CONTROL_AE_MODE, CaptureRequest.CONTROL_AE_MODE_OFF)
            r.set(CaptureRequest.SENSOR_EXPOSURE_TIME, Travas.EXPOSICAO_NS)
            r.set(CaptureRequest.SENSOR_SENSITIVITY, Travas.iso(exposicaoNs, iso, faixa?.lower ?: 100, faixa?.upper ?: 1600))
            r.set(CaptureRequest.CONTROL_AWB_LOCK, true)
        }
        r.set(CaptureRequest.CONTROL_AF_MODE, CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_VIDEO)
        c.setRepeatingRequest(r.build(), object : CameraCaptureSession.CaptureCallback() {
            override fun onCaptureCompleted(s: CameraCaptureSession, q: CaptureRequest, t: TotalCaptureResult) {
                if (travado) return
                t.get(CaptureResult.SENSOR_EXPOSURE_TIME)?.let { exposicaoNs = it }
                t.get(CaptureResult.SENSOR_SENSITIVITY)?.let { iso = it }
            }
        }, handler)
        travado = travar
    }

    private fun fecharCamera() {
        runCatching { sessao?.pause() }
        arAtivo = false
        captura?.close()
        captura = null
        dispositivo?.close()
        dispositivo = null
        linha?.quitSafely()
        linha = null
    }

    override fun onPause() {
        super.onPause()
        gl.onPause()
        fecharCamera()
    }

    override fun onDestroy() {
        envio?.fechar()
        cameraX?.desligar()
        fila.shutdown()
        sessao?.close()
        voz.parar()
        (getSystemService(SENSOR_SERVICE) as SensorManager).unregisterListener(this)
        super.onDestroy()
    }

    private fun comecar() {
        if (capturando) return
        capturando = true
        marcarCentro = true
        // a compartilhada trava a exposição e o branco; a normal deixa o ARCore escolher (o PC iguala o ganho das fotos)
        if (compartilhada != null) pedir(true) else if (sessao == null) cameraX?.travar()
        registro.travas = compartilhada != null || cameraX != null
        botaoComecar.text = "● CAPTURANDO"
        falar("Travado. Primeira foto de frente. Agora ande devagar para a sua direita, sempre com a pessoa no meio da tela.", tempo())
    }

    /** Um quadro do ARCore (na thread do OpenGL): a pose, a imagem para a prévia e, quando a fatia falta, a foto. */
    private fun quadroArCore(s: Session) {
        if (!arAtivo) return
        val f = s.update()
        val cam = f.camera
        val rastreando = cam.trackingState == TrackingState.TRACKING
        val p = cam.pose
        val pos = floatArrayOf(p.tx(), p.ty(), p.tz())
        val olhar = p.zAxis.let { z -> floatArrayOf(-z[0], -z[1], -z[2]) } // a câmera olha para -Z
        if (registro.lente == null) cam.imageIntrinsics.let { k ->
            registro.lente = floatArrayOf(k.focalLength[0], k.focalLength[1], k.principalPoint[0], k.principalPoint[1])
            registro.tamanho = intArrayOf(k.imageDimensions[0], k.imageDimensions[1])
        }
        if (!ocupado.compareAndSet(false, true)) return
        val img: Image = try {
            f.acquireCameraImage()
        } catch (e: NotYetAvailableException) {
            ocupado.set(false)
            return
        }
        val w = img.width
        val h = img.height
        val planos = img.planes.map { pl -> ByteArray(pl.buffer.remaining()).also { pl.buffer.get(it) } }
        val passoY = img.planes[0].rowStride
        val passoUv = img.planes[1].rowStride
        val pixUv = img.planes[1].pixelStride
        img.close()
        val t = tempo()
        if (capturando && marcarCentro && rastreando) {
            // o centro da pessoa: a profundidade no meio da imagem (mais uns 12 cm até o meio do corpo); sem a
            // profundidade, 1,5 m à frente (a distância que o passo a passo pede)
            val dist = if (comProf) runCatching {
                f.acquireDepthImage16Bits().use { d ->
                    val mm = D16.deArcore(d.planes[0].buffer, d.width, d.height, d.planes[0].rowStride)[d.height / 2 * d.width + d.width / 2].toInt()
                    if (mm in 300..4000) mm / 1000f + 0.12f else null
                }
            }.getOrNull() else null
            val k = dist ?: 1.5f
            val c = floatArrayOf(pos[0] + olhar[0] * k, pos[1] + olhar[1] * k, pos[2] + olhar[2] * k)
            cobertura.marcarCentro(c[0], c[2])
            registro.centro = c
            marcarCentro = false
        }
        val nit = NitidezY.de(planos[0], w, h, passoY)
        val av = if (capturando && !marcarCentro) cobertura.avaliarPose(pos, olhar, rastreando, nit, t) else null
        var prof: Triple<Int, Int, ShortArray>? = null
        if (av?.foto == true && comProf) prof = runCatching {
            f.acquireDepthImage16Bits().use { d -> Triple(d.width, d.height, D16.deArcore(d.planes[0].buffer, d.width, d.height, d.planes[0].rowStride)) }
        }.getOrNull()
        val poseFoto = floatArrayOf(p.tx(), p.ty(), p.tz(), p.qx(), p.qy(), p.qz(), p.qw())
        val chao = if (av?.foto == true) s.getAllTrackables(Plane::class.java)
            .filter { it.trackingState == TrackingState.TRACKING && it.type == Plane.Type.HORIZONTAL_UPWARD_FACING }
            .minOfOrNull { it.centerPose.ty() } else null
        fila.execute {
            try {
                // a prévia: a imagem reduzida (um pixel a cada 4)
                val prev = Bitmap.createBitmap(Yuv.paraArgbReduzido(planos[0], planos[1], planos[2], w, h, passoY, passoUv, pixUv, 4), w / 4, h / 4, Bitmap.Config.ARGB_8888)
                if (av?.foto == true && av.faixa != null) {
                    val n = registro.quantidade
                    val bmp = Bitmap.createBitmap(Yuv.paraArgb(planos[0], planos[1], planos[2], w, h, passoY, passoUv, pixUv), w, h, Bitmap.Config.ARGB_8888)
                    registro.foto(n).outputStream().use { bmp.compress(Bitmap.CompressFormat.JPEG, 95, it) }
                    prof?.let { (pw, ph, mm) -> registro.prof(n).writeBytes(D16.bytes(pw, ph, mm)); registro.tamanhoProf = intArrayOf(pw, ph) }
                    if (chao != null) registro.chaoY = chao
                    registro.adicionar(n, av.faixa, av.setor, t, nit, poseFoto, prof != null, angulo = av.angulo)
                    val fala = cobertura.marcar(av.faixa, av.setor, t)
                    runOnUiThread {
                        audio.tocar(Som.OBTURADOR)
                        if (fala != null) falar(fala, t)
                    }
                }
                runOnUiThread {
                    imagem.setImageBitmap(prev)
                    imagem.rotation = 90f // a imagem da CPU vem deitada (o sensor); a foto gravada fica como o sensor lê
                    info.text = "FOTOS ${registro.quantidade} · COBERTURA ${cobertura.porcentagem()}% · " +
                        AlturaVolta.entries.joinToString(" · ") { "${it.nome} ${cobertura.feitas(it)}/${cobertura.minimoPorFaixa}" } +
                        " · NITIDEZ %.0f".format(nit) + if (!rastreando) " · PROCURANDO" else ""
                    if (capturando && !marcarCentro && !cobertura.terminou) {
                        val aviso = av?.aviso ?: cobertura.pedido(cobertura.anguloRelDe(pos[0], pos[2]))
                        falar(aviso, t)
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

    // ------------------------------------------------------------------ sem o ARCore: a câmera comum e a bússola

    private fun ligarSemArCore() {
        if (cameraX != null) return
        cameraX = CameraSessao(this, this, telaCameraX) { img ->
            val c = cameraX
            if (c != null) {
                val bmp = Analise.preparar(img.toBitmap(), img.cropRect, img.imageInfo.rotationDegrees, c.analiseTamanho.width, c.analiseTamanho.height)
                nitidezX = Medidor.nitidez(Medidor.luminancia(bmp), 160, 120)
            }
            img.close()
            runOnUiThread { quadroSemArCore() }
        }.also { it.ligar(Lente.TRASEIRA, close = true) }
        imagem.visibility = android.view.View.GONE
    }

    /** A bússola: o azimute para onde a câmera traseira olha (graus, 0..360, aumentando para a direita de quem vira). */
    override fun onSensorChanged(e: SensorEvent) {
        if (e.sensor.type != Sensor.TYPE_ROTATION_VECTOR) return
        val r = FloatArray(9)
        SensorManager.getRotationMatrixFromVector(r, e.values)
        // a câmera traseira olha para o -Z do aparelho: a direção dela no mundo (leste, norte) é a 3ª coluna com o sinal trocado
        val leste = -r[2]
        val norte = -r[5]
        azimute = ((Math.toDegrees(Math.atan2(leste.toDouble(), norte.toDouble())).toFloat()) + 360f) % 360f
    }

    override fun onAccuracyChanged(s: Sensor?, a: Int) {}

    private fun quadroSemArCore() {
        val c = cameraX ?: return
        val t = tempo()
        val az = azimute
        if (!capturando || az.isNaN() || cobertura.terminou) return
        // andar para a direita em volta da pessoa faz a câmera virar para a esquerda: o ângulo em volta é o oposto do azimute
        val av = cobertura.avaliarAngulo(360f - az, nitidezX, t)
        info.text = "FOTOS ${registro.quantidade} · COBERTURA ${cobertura.porcentagem()}% · BÚSSOLA %.0f° · NITIDEZ %.0f".format(az, nitidezX)
        if (!av.foto || av.faixa == null || !ocupado.compareAndSet(false, true)) {
            av.aviso?.let { falar(it, t) } ?: falar(cobertura.pedido((360f - az + 360f) % 360f), t)
            return
        }
        val n = registro.quantidade
        val arq = registro.foto(n)
        val nit = nitidezX
        c.fotografar(arq) { ok ->
            if (ok) {
                val o = BitmapFactory.Options().apply { inJustDecodeBounds = true }
                BitmapFactory.decodeFile(arq.path, o)
                if (registro.tamanho == null) {
                    registro.tamanho = intArrayOf(o.outWidth, o.outHeight)
                    // a lente aproximada pela focal da análise (o PC refina): na foto, na proporção do lado maior
                    val k = c.focalPx * maxOf(o.outWidth, o.outHeight) / c.analiseTamanho.height
                    registro.lente = floatArrayOf(k, k, o.outWidth / 2f, o.outHeight / 2f)
                }
                registro.adicionar(n, av.faixa, av.setor, t, nit, null, false, az, av.angulo)
                val fala = cobertura.marcar(av.faixa, av.setor, t)
                runOnUiThread {
                    audio.tocar(Som.OBTURADOR)
                    if (fala != null) falar(fala, t)
                }
            }
            ocupado.set(false)
        }
    }

    // ------------------------------------------------------------------ a volta do vídeo e o pacote

    private var gravandoVideo = false

    /** A volta do vídeo (mais vistas para o PC): o ARCore solta a câmera e o CameraX grava 1080p com as travas. */
    private fun voltaDoVideo(b: Button) {
        if (!gravandoVideo) {
            capturando = false
            gl.onPause()
            fecharCamera()
            sessao?.close()
            sessao = null
            imagem.visibility = android.view.View.GONE
            File(pasta, "videos").mkdirs()
            val cx = cameraX ?: CameraSessao(this, this, telaCameraX) { it.close() }.also { cameraX = it }
            cx.ligar(Lente.TRASEIRA, close = false)
            telaCameraX.postDelayed({
                cx.travar()
                cx.gravar(File(pasta, "videos/volta.mp4"))
            }, 1500)
            gravandoVideo = true
            b.text = "■ PARAR O VÍDEO"
            falar("Gravando a volta do vídeo. Uma volta inteira na altura do peito, devagar.", tempo())
        } else {
            cameraX?.pararGravacao()
            gravandoVideo = false
            b.text = "🎥 VOLTA DO VÍDEO"
            falar("Vídeo gravado. Toque em terminar e mandar.", tempo())
        }
    }

    private fun fechar() {
        if (gravandoVideo) cameraX?.pararGravacao()
        gravandoVideo = false
        capturando = false
        registro.gravar()
    }

    private fun manifesto() = Manifesto.montar(pasta, Manifesto.MODO_VOLTA, false, Build.MODEL,
        alturaPessoa = altura.text.toString().toFloatOrNull() ?: (if (modoObjeto) 0.50f else 1.75f),
        medir = Midia::medir, esqueleto = "", tipo = ModoApp.MODELO_3D, jeito = jeitoCaptura)

    private fun terminar() {
        if (registro.quantidade == 0) return run { status.text = "Nenhuma foto ainda." }
        fechar()
        fila.execute {
            val e = Envio(this, pasta)
            e.abrirManifesto(manifesto())
            envio?.fechar()
            envio = e
            @Suppress("DEPRECATION")
            val ip = (applicationContext.getSystemService(WIFI_SERVICE) as WifiManager).connectionInfo.ipAddress
            val ipTexto = "%d.%d.%d.%d".format(ip and 0xff, ip shr 8 and 0xff, ip shr 16 and 0xff, ip shr 24 and 0xff)
            runOnUiThread {
                status.text = "WI-FI: $ipTexto:${Envio.PORTA} · código ${e.codigo} (digite no Studio) · ${registro.quantidade} fotos, cobertura ${cobertura.porcentagem()}%"
                voz.falar("Pronto para mandar. ${registro.quantidade} fotos. Digite o código no Studio.")
            }
        }
    }

    private fun compartilharZip() {
        if (registro.quantidade == 0) return run { status.text = "Nenhuma foto ainda." }
        fechar()
        status.text = "Montando o .zip..."
        fila.execute {
            File(pasta, "manifesto.json").writeText(manifesto().toString(2))
            val zip = Pacote.zipar(pasta, File(cacheDir, "envio/${pasta.name}.zip"))
            val uri = androidx.core.content.FileProvider.getUriForFile(this, "br.ps2engine.captura.arquivos", zip)
            val ir = Intent(Intent.ACTION_SEND).setType("application/zip").putExtra(Intent.EXTRA_STREAM, uri).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            runOnUiThread { startActivity(Intent.createChooser(ir, "Mandar o Modelo 3D para o PC")) }
        }
    }
}
