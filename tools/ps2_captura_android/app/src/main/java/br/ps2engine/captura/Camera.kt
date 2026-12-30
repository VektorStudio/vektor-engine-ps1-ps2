package br.ps2engine.captura

import android.annotation.SuppressLint
import android.content.Context
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraCaptureSession
import android.hardware.camera2.CaptureRequest
import android.hardware.camera2.CaptureResult
import android.hardware.camera2.TotalCaptureResult
import android.util.Range
import android.util.Rational
import android.util.Size
import android.view.Surface
import androidx.camera.camera2.interop.Camera2CameraControl
import androidx.camera.camera2.interop.Camera2CameraInfo
import androidx.camera.camera2.interop.Camera2Interop
import androidx.camera.camera2.interop.CaptureRequestOptions
import androidx.camera.camera2.interop.ExperimentalCamera2Interop
import androidx.camera.core.Camera
import androidx.camera.core.CameraSelector
import androidx.camera.core.ExperimentalLensFacing
import androidx.camera.core.FocusMeteringAction
import androidx.camera.core.ImageAnalysis
import androidx.camera.core.ImageCapture
import androidx.camera.core.ImageCaptureException
import androidx.camera.core.ImageProxy
import androidx.camera.core.Preview
import androidx.camera.core.UseCaseGroup
import androidx.camera.core.ViewPort
import androidx.camera.core.resolutionselector.AspectRatioStrategy
import androidx.camera.core.resolutionselector.ResolutionSelector
import androidx.camera.core.resolutionselector.ResolutionStrategy
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.video.FileOutputOptions
import androidx.camera.video.Quality
import androidx.camera.video.QualitySelector
import androidx.camera.video.Recorder
import androidx.camera.video.Recording
import androidx.camera.video.VideoCapture
import androidx.camera.video.VideoRecordEvent
import androidx.camera.view.PreviewView
import androidx.core.content.ContextCompat
import androidx.lifecycle.LifecycleOwner
import java.io.File
import java.util.concurrent.Executors

/**
 * A câmera da sessão (o pedido 3, 1.2 e 36h; o Manual Técnico, cap. 2 e 4), pelo CameraX com o Camera2 por baixo:
 * - o vídeo de corpo inteiro em 1080p (o sensor no modo de binning) e a análise numa imagem pequena (360x640, em retrato)
 *   para o MediaPipe; as fotos do rosto na maior resolução do sensor (o close na Marca B). Os três passam pelo mesmo
 *   ViewPort de 9:16: o vídeo, a análise e a foto têm o mesmo recorte, e o PC casa os pontos da análise com os pixels
 *   do vídeo pela mesma conta (0..1 na largura e na altura);
 * - a lente: a traseira, a frontal ou uma webcam USB pelo OTG (LENS_FACING_EXTERNAL; o botão 1);
 * - as travas de fotogrametria ao entrar na pose: a exposição presa em 1/250 s (o ISO compensado pelo que o automático
 *   tinha medido, para a imagem não escurecer, dentro da faixa do sensor) e o branco preso (CONTROL_AWB_LOCK), para a pele
 *   ter o mesmo tom na frente, nos perfis e nas costas; o foco contínuo, e um toque de foco antes de cada foto.
 */
enum class Lente(val texto: String) { TRASEIRA("TRASEIRA"), FRONTAL("FRONTAL"), USB("USB (OTG)") }

@OptIn(ExperimentalCamera2Interop::class, ExperimentalLensFacing::class)
class CameraSessao(private val ctx: Context, private val dono: LifecycleOwner, private val tela: PreviewView, private val analisar: (ImageProxy) -> Unit) {
    private var provedor: ProcessCameraProvider? = null
    private var camera: Camera? = null
    private var gravacao: Recording? = null
    private val exec = Executors.newSingleThreadExecutor()
    private var video: VideoCapture<Recorder>? = null
    private var foto: ImageCapture? = null
    @Volatile private var exposicaoNs = 0L
    @Volatile private var iso = 0
    var lente = Lente.TRASEIRA
        private set
    var travada = false
        private set

    /** A distância focal em pixels da imagem de análise (para a distância da pessoa) e o tamanho dela. */
    var focalPx = 0f
        private set
    val analiseTamanho = Size(360, 640) // em retrato, 9:16

    /** Liga a câmera; devolve pelo [aviso] quando a lente pedida não existe (a webcam USB desligada: fica a traseira). */
    fun ligar(lente: Lente = this.lente, close: Boolean = false, aviso: (String) -> Unit = {}) {
        this.lente = lente
        val f = ProcessCameraProvider.getInstance(ctx)
        f.addListener({
            val p = f.get()
            provedor = p
            p.unbindAll()
            travada = false
            val pb = Preview.Builder()
            // lê o tempo de exposição e o ISO que o automático escolheu (a base da trava)
            Camera2Interop.Extender(pb).setSessionCaptureCallback(object : CameraCaptureSession.CaptureCallback() {
                override fun onCaptureCompleted(s: CameraCaptureSession, r: CaptureRequest, t: TotalCaptureResult) {
                    t.get(CaptureResult.SENSOR_EXPOSURE_TIME)?.let { exposicaoNs = it }
                    t.get(CaptureResult.SENSOR_SENSITIVITY)?.let { iso = it }
                }
            })
            val prev = pb.build().also { it.surfaceProvider = tela.surfaceProvider }
            val ana = ImageAnalysis.Builder()
                .setResolutionSelector(ResolutionSelector.Builder()
                    .setAspectRatioStrategy(AspectRatioStrategy.RATIO_16_9_FALLBACK_AUTO_STRATEGY)
                    .setResolutionStrategy(ResolutionStrategy(Size(640, 360), ResolutionStrategy.FALLBACK_RULE_CLOSEST_HIGHER_THEN_LOWER)).build())
                .setBackpressureStrategy(ImageAnalysis.STRATEGY_KEEP_ONLY_LATEST)
                .setOutputImageFormat(ImageAnalysis.OUTPUT_IMAGE_FORMAT_RGBA_8888)
                .build().also { it.setAnalyzer(exec, analisar) }
            var sel = when (lente) {
                Lente.TRASEIRA -> CameraSelector.DEFAULT_BACK_CAMERA
                Lente.FRONTAL -> CameraSelector.DEFAULT_FRONT_CAMERA
                Lente.USB -> CameraSelector.Builder().requireLensFacing(CameraSelector.LENS_FACING_EXTERNAL).build()
            }
            if (!p.hasCamera(sel)) {
                aviso("A câmera ${lente.texto} não foi achada. Fica a traseira.")
                this.lente = Lente.TRASEIRA
                sel = CameraSelector.DEFAULT_BACK_CAMERA
            }
            // o mesmo recorte de 9:16 (em retrato) para todos: o vídeo, a análise e a foto
            val vp = ViewPort.Builder(Rational(9, 16), Surface.ROTATION_0).build()
            fun grupo(vararg u: androidx.camera.core.UseCase) = UseCaseGroup.Builder().setViewPort(vp).apply { u.forEach { addUseCase(it) } }.build()
            camera = if (close) {
                // o close do rosto: a foto na maior resolução do sensor
                val fc = ImageCapture.Builder().setCaptureMode(ImageCapture.CAPTURE_MODE_MAXIMIZE_QUALITY)
                    .setResolutionSelector(ResolutionSelector.Builder().setResolutionStrategy(ResolutionStrategy.HIGHEST_AVAILABLE_STRATEGY).build()).build()
                foto = fc
                video = null
                p.bindToLifecycle(dono, sel, grupo(prev, ana, fc))
            } else {
                // (05/11/2026) o vídeo na qualidade máxima que o aparelho der junto com a análise (4K no A52s; senão a maior)
                val vc = VideoCapture.withOutput(Recorder.Builder().setQualitySelector(QUALIDADE_MAXIMA).build())
                video = vc
                foto = null
                p.bindToLifecycle(dono, sel, grupo(prev, ana, vc))
            }
            camera?.let { calcularFocal(it) }
        }, ContextCompat.getMainExecutor(ctx))
    }

    private fun calcularFocal(c: Camera) {
        val info = Camera2CameraInfo.from(c.cameraInfo)
        val focal = info.getCameraCharacteristic(CameraCharacteristics.LENS_INFO_AVAILABLE_FOCAL_LENGTHS)?.firstOrNull() ?: return
        val sensor = info.getCameraCharacteristic(CameraCharacteristics.SENSOR_INFO_PHYSICAL_SIZE) ?: return
        // em retrato, a altura da imagem de análise corresponde ao lado maior do sensor
        focalPx = focal / maxOf(sensor.width, sensor.height) * analiseTamanho.height
    }

    /** As travas de fotogrametria (ao entrar na pose validada). */
    fun travar() {
        val c = camera ?: return
        val info = Camera2CameraInfo.from(c.cameraInfo)
        val faixaIso: Range<Int> = info.getCameraCharacteristic(CameraCharacteristics.SENSOR_INFO_SENSITIVITY_RANGE) ?: Range(100, 1600)
        // a conta das travas é a mesma do jeito 1 do Modelo 3D (o ARCore com a câmera compartilhada): o [Travas]
        val novoIso = Travas.iso(exposicaoNs, iso, faixaIso.lower, faixaIso.upper)
        Camera2CameraControl.from(c.cameraControl).captureRequestOptions = CaptureRequestOptions.Builder()
            .setCaptureRequestOption(CaptureRequest.CONTROL_AE_MODE, CaptureRequest.CONTROL_AE_MODE_OFF)
            .setCaptureRequestOption(CaptureRequest.SENSOR_EXPOSURE_TIME, Travas.EXPOSICAO_NS)
            .setCaptureRequestOption(CaptureRequest.SENSOR_SENSITIVITY, novoIso)
            .setCaptureRequestOption(CaptureRequest.CONTROL_AWB_LOCK, true)
            .setCaptureRequestOption(CaptureRequest.CONTROL_AF_MODE, CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_PICTURE)
            .build()
        travada = true
    }

    fun destravar() {
        val c = camera ?: return
        Camera2CameraControl.from(c.cameraControl).captureRequestOptions = CaptureRequestOptions.Builder().build()
        travada = false
    }

    @SuppressLint("MissingPermission")
    fun gravar(arquivo: File) {
        val vc = video ?: return
        gravacao?.stop()
        gravacao = vc.output.prepareRecording(ctx, FileOutputOptions.Builder(arquivo).build()).start(ContextCompat.getMainExecutor(ctx)) { e: VideoRecordEvent -> }
    }

    fun pararGravacao() {
        gravacao?.stop()
        gravacao = null
    }

    /** O foco no meio da tela e a foto (as fotos do rosto). */
    fun fotografar(arquivo: File, pronto: (Boolean) -> Unit) {
        val c = camera ?: return pronto(false)
        val fc = foto ?: return pronto(false)
        val ponto = tela.meteringPointFactory.createPoint(tela.width / 2f, tela.height / 2f)
        c.cameraControl.startFocusAndMetering(FocusMeteringAction.Builder(ponto, FocusMeteringAction.FLAG_AF).build()).addListener({
            fc.takePicture(ImageCapture.OutputFileOptions.Builder(arquivo).build(), exec, object : ImageCapture.OnImageSavedCallback {
                override fun onImageSaved(r: ImageCapture.OutputFileResults) = pronto(true)
                override fun onError(e: ImageCaptureException) = pronto(false)
            })
        }, ContextCompat.getMainExecutor(ctx))
    }

    fun desligar() {
        pararGravacao()
        provedor?.unbindAll()
        exec.shutdown()
    }

    /** O tamanho da foto ou do vídeo ligado agora (para a tela dizer a qualidade). */
    var tamanhoSaida: Size? = null
        private set

    /**
     * (05/11/2026) A captura livre (a tela 📷 Fotos e vídeo): só a prévia e a saída, sem a análise, para a câmera dar o
     * máximo. [foto] = a foto na maior resolução do sensor, no modo de qualidade máxima e o JPEG em 100; senão o vídeo na
     * maior qualidade (4K no A52s, nas duas câmeras), com o áudio. A lente: a traseira ou a frontal (a selfie).
     */
    fun ligarLivre(lente: Lente, foto: Boolean, pronto: (String) -> Unit = {}) {
        this.lente = lente
        val f = ProcessCameraProvider.getInstance(ctx)
        f.addListener({
            val p = f.get()
            provedor = p
            p.unbindAll()
            travada = false
            val prev = Preview.Builder().build().also { it.surfaceProvider = tela.surfaceProvider }
            var sel = if (lente == Lente.FRONTAL) CameraSelector.DEFAULT_FRONT_CAMERA else CameraSelector.DEFAULT_BACK_CAMERA
            if (!p.hasCamera(sel)) sel = CameraSelector.DEFAULT_BACK_CAMERA
            camera = if (foto) {
                val fc = ImageCapture.Builder().setCaptureMode(ImageCapture.CAPTURE_MODE_MAXIMIZE_QUALITY).setJpegQuality(100)
                    .setResolutionSelector(ResolutionSelector.Builder().setResolutionStrategy(ResolutionStrategy.HIGHEST_AVAILABLE_STRATEGY).build()).build()
                this.foto = fc
                video = null
                p.bindToLifecycle(dono, sel, prev, fc).also { tamanhoSaida = fc.resolutionInfo?.resolution }
            } else {
                val vc = VideoCapture.withOutput(Recorder.Builder().setQualitySelector(QUALIDADE_MAXIMA).build())
                video = vc
                this.foto = null
                p.bindToLifecycle(dono, sel, prev, vc).also { tamanhoSaida = null } // o Recorder escolhe a maior da lista (4K, 1080p, 720p)
            }
            camera?.let { calcularFocal(it) }
            val t = tamanhoSaida
            pronto(if (t != null) "${t.width}x${t.height}" else if (foto) "máxima" else "4K (ou a maior do aparelho)")
        }, ContextCompat.getMainExecutor(ctx))
    }

    /** O vídeo com o áudio do microfone (a captura livre). */
    @SuppressLint("MissingPermission")
    fun gravarComAudio(arquivo: File) {
        val vc = video ?: return
        gravacao?.stop()
        gravacao = vc.output.prepareRecording(ctx, FileOutputOptions.Builder(arquivo).build()).withAudioEnabled()
            .start(ContextCompat.getMainExecutor(ctx)) { e: VideoRecordEvent -> }
    }

    /** A lente do sensor (a distância focal e o tamanho do sensor) em pixels de uma foto de [largura] x [altura]. */
    fun focalEmPixels(largura: Int, altura: Int): Float? {
        val c = camera ?: return null
        val info = Camera2CameraInfo.from(c.cameraInfo)
        val focal = info.getCameraCharacteristic(CameraCharacteristics.LENS_INFO_AVAILABLE_FOCAL_LENGTHS)?.firstOrNull() ?: return null
        val sensor = info.getCameraCharacteristic(CameraCharacteristics.SENSOR_INFO_PHYSICAL_SIZE) ?: return null
        return focal / maxOf(sensor.width, sensor.height) * maxOf(largura, altura)
    }

    companion object {
        /** A maior qualidade de vídeo, descendo se o aparelho não tiver: 4K, depois 1080p, depois 720p. */
        val QUALIDADE_MAXIMA: QualitySelector = QualitySelector.fromOrderedList(listOf(Quality.UHD, Quality.FHD, Quality.HD),
            androidx.camera.video.FallbackStrategy.lowerQualityOrHigherThan(Quality.HD))
    }
}
