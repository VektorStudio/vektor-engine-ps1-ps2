package br.ps2engine.captura

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Matrix
import android.util.Log
import com.google.mediapipe.framework.image.BitmapImageBuilder
import com.google.mediapipe.tasks.core.BaseOptions
import com.google.mediapipe.tasks.vision.core.RunningMode
import com.google.mediapipe.tasks.vision.imagesegmenter.ImageSegmenter
import com.google.mediapipe.tasks.vision.objectdetector.ObjectDetector
import com.google.mediapipe.tasks.vision.poselandmarker.PoseLandmarker
import com.google.mediapipe.tasks.vision.poselandmarker.PoseLandmarkerResult

/** O resultado de um quadro analisado. */
data class Quadro(
    val t: Float,
    val imagem: List<Ponto>,      // os 32 pontos na imagem (0..1)
    val mundo: List<Ponto>,       // os 32 em metros (a origem no quadril)
    val medidas: Medidas,
    val mascara: BooleanArray? = null, // o recorte da pessoa (o modo 1), na resolução da imagem de análise
)

/**
 * A análise de cada quadro da câmera (o pedido 3, 1.4 e 1.6), com o MediaPipe (Apache-2.0) do APK:
 * - o Pose Landmarker (33 pontos, na imagem e em metros) → os 32 da árvore ([Esqueleto32]);
 * - o Object Detector (EfficientDet-Lite0) a cada 10 quadros: um objeto que polui a cena (cadeira, sofá, mesa, mochila, TV,
 *   outra pessoa) a menos de 1,20 m da pessoa, pela escala do corpo;
 * - o Image Segmenter (selfie_segmenter) quando [segmentar] diz que sim (o modo 1 gravando): a máscara da pessoa;
 * - as medidas do gate: o brilho, a nitidez, a confiança, o tremor, a inclinação (do giroscópio), a distância, a altura
 *   da lente (pela altura da pessoa e os pés no quadro) e o ângulo dos braços.
 */
class Analise(ctx: Context, private val alturaPessoa: () -> Float, private val inclinacao: () -> Float, private val focalPx: () -> Float,
              private val segmentar: () -> Boolean, private val aoQuadro: (Quadro) -> Unit) {
    /** O modelo do Pose Landmarker: o "lite" se ele estiver nos assets do APK (DT-137: talvez 30 análises por segundo em
     * vez de ~15; a medida no aparelho ainda falta), senão o "full" de sempre. */
    val modeloPose: String = modeloPose(ctx.assets.list("")?.toList() ?: emptyList())
    private val taxa = Taxa()
    private val pose: PoseLandmarker = PoseLandmarker.createFromOptions(ctx, PoseLandmarker.PoseLandmarkerOptions.builder()
        .setBaseOptions(BaseOptions.builder().setModelAssetPath(modeloPose).build())
        .setRunningMode(RunningMode.VIDEO).setNumPoses(2).build())
    private val objetos: ObjectDetector = ObjectDetector.createFromOptions(ctx, ObjectDetector.ObjectDetectorOptions.builder()
        .setBaseOptions(BaseOptions.builder().setModelAssetPath("efficientdet_lite0.tflite").build())
        .setRunningMode(RunningMode.IMAGE).setScoreThreshold(0.4f).build())
    private val recorte: ImageSegmenter = ImageSegmenter.createFromOptions(ctx, ImageSegmenter.ImageSegmenterOptions.builder()
        .setBaseOptions(BaseOptions.builder().setModelAssetPath("selfie_segmenter.tflite").build())
        .setRunningMode(RunningMode.IMAGE).setOutputConfidenceMasks(true).setOutputCategoryMask(false).build())
    private val tremor = Medidor.Tremor()
    private var n = 0
    private var objetoPerto = false
    private val intrusos = setOf("chair", "couch", "dining table", "backpack", "tv", "bed", "suitcase")

    /** Um quadro (a imagem já em retrato) no tempo t (segundos). */
    fun analisar(bmp: Bitmap, t: Float) {
        // DT-137: a taxa de análise de verdade no logcat (adb logcat -s PS2Scan3D), a cada 2 s
        taxa.quadro(t)?.let { Log.i("PS2Scan3D", "analise: %.1f quadros/s (%s)".format(it, modeloPose)) }
        val mp = BitmapImageBuilder(bmp).build()
        val r: PoseLandmarkerResult = pose.detectForVideo(mp, (t * 1000).toLong())
        val y = Medidor.luminancia(bmp)
        val brilho = Medidor.media(y)
        val nitidez = Medidor.nitidez(y, 160, 120)
        val pessoas = r.landmarks().size
        if (pessoas == 0) {
            aoQuadro(Quadro(t, emptyList(), emptyList(), Medidas(0f, false, brilho, nitidez, 0f, 1f, inclinacao(), 0f, false)))
            return
        }
        val img33 = r.landmarks()[0].map { Ponto(it.x(), it.y(), it.z(), it.visibility().orElse(0f)) }
        val mundo33 = r.worldLandmarks()[0].map { Ponto(it.x(), -it.y(), -it.z(), it.visibility().orElse(0f)) }
        val img = Esqueleto32.deMediaPipe(img33)
        val mundo = Esqueleto32.deMediaPipe(mundo33)
        val ys = img33.map { it.y }
        val topo = ys.min()
        val base = ys.max()
        val alturaRel = base - topo
        val cabecaEPes = topo > 0.01f && base < 0.99f && img33[0].vis > 0.5f && minOf(img33[31].vis, img33[32].vis) > 0.5f
        // os objetos, a cada 10 quadros (o detector é mais pesado); uma 2ª pessoa também conta
        if (n++ % 10 == 0) {
            val det = objetos.detect(mp)
            val cx = (img33[23].x + img33[24].x) / 2f
            val mPorUnidade = alturaPessoa() / maxOf(alturaRel, 0.05f) // metros por largura de imagem (a mesma escala nos dois eixos, aproximada)
            objetoPerto = pessoas > 1 || det.detections().any { d ->
                val cat = d.categories().firstOrNull()?.categoryName() ?: ""
                val bx = (d.boundingBox().centerX() / bmp.width)
                cat in intrusos && kotlin.math.abs(bx - cx) * mPorUnidade * (bmp.width.toFloat() / bmp.height) < 1.2f
            }
        }
        val conf = img33.minOf { it.vis }
        // os pés (31, 32) e o meio da imagem: a altura da lente; o ângulo dos braços pelos pontos em metros
        val pesPx = maxOf(img33[31].y, img33[32].y, img33[29].y, img33[30].y) * bmp.height
        val m = Medidas(
            alturaCorpo = alturaRel, cabecaEPesNoQuadro = cabecaEPes, brilhoMedio = brilho, nitidez = nitidez, confiancaMinima = conf,
            tremor = tremor.medir(img, alturaRel), inclinacaoGraus = inclinacao(),
            distanciaMetros = Medidor.distancia(alturaPessoa(), alturaRel * bmp.height, focalPx()), objetoPerto = objetoPerto,
            alturaCameraMetros = Medidor.alturaCamera(alturaPessoa(), pesPx, bmp.height / 2f, alturaRel * bmp.height),
            bracoGraus = Medidor.bracoGraus(mundo),
        )
        aoQuadro(Quadro(t, img, mundo, m, if (segmentar()) mascara(mp) else null))
    }

    private val nomesPt = mapOf("chair" to "cadeira", "couch" to "sofá", "dining table" to "mesa", "backpack" to "mochila", "tv" to "televisão",
        "bed" to "cama", "suitcase" to "mala", "person" to "uma pessoa")

    /** O botão 5 (a sala vazia): os objetos que poluem a cena (e uma pessoa que não devia estar lá). */
    fun objetosNaCena(bmp: Bitmap): List<String> = objetos.detect(BitmapImageBuilder(bmp).build()).detections()
        .mapNotNull { it.categories().firstOrNull()?.categoryName() }
        .filter { it in intrusos || it == "person" }
        .map { nomesPt[it] ?: it }
        .distinct()

    /** A máscara da pessoa (a confiança do segmentador acima de 0,5), na resolução da imagem. */
    private fun mascara(mp: com.google.mediapipe.framework.image.MPImage): BooleanArray? {
        val r = recorte.segment(mp)
        val c = r.confidenceMasks().orElse(null)?.firstOrNull() ?: return null
        // os floats da máscara na ordem de bytes do próprio aparelho
        val buf = com.google.mediapipe.framework.image.ByteBufferExtractor.extract(c).order(java.nio.ByteOrder.nativeOrder()).asFloatBuffer()
        val v = FloatArray(buf.remaining())
        buf.get(v)
        // o selfie_segmenter dá uma máscara só: a confiança de ser a pessoa
        return Mascara.deConfianca(v)
    }

    fun fechar() {
        recorte.close()
        pose.close()
        objetos.close()
    }

    companion object {
        const val POSE_FULL = "pose_landmarker_full.task"
        const val POSE_LITE = "pose_landmarker_lite.task"

        /** O lite quando o arquivo dele está nos assets; senão o full (o único que o baixar_modelos.sh traz hoje). */
        fun modeloPose(assets: List<String>): String = if (POSE_LITE in assets) POSE_LITE else POSE_FULL

        /** A imagem da câmera em retrato (a rotação que o CameraX informa). */
        fun girar(bmp: Bitmap, graus: Int): Bitmap = if (graus == 0) bmp else Bitmap.createBitmap(bmp, 0, 0, bmp.width, bmp.height, Matrix().apply { postRotate(graus.toFloat()) }, true)

        /**
         * O quadro da análise como o PC vai ver: o recorte do ViewPort (o mesmo do vídeo e das fotos), em retrato e no
         * tamanho fixo da análise (as máscaras .msk e os pontos ficam nessa grade).
         */
        fun preparar(full: Bitmap, recorte: android.graphics.Rect, graus: Int, largura: Int, altura: Int): Bitmap {
            val r = android.graphics.Rect(recorte).apply { intersect(0, 0, full.width, full.height) }
            val c = if (r.width() > 0 && r.height() > 0 && (r.width() != full.width || r.height() != full.height)) Bitmap.createBitmap(full, r.left, r.top, r.width(), r.height()) else full
            val g = girar(c, graus)
            return if (g.width == largura && g.height == altura) g else Bitmap.createScaledBitmap(g, largura, altura, true)
        }
    }
}

/** A taxa de quadros analisados (DT-137): conta os quadros e, a cada [janela] segundos do relógio da análise, devolve
 * quantos por segundo passaram (null entre uma medida e outra). */
class Taxa(private val janela: Float = 2f) {
    private var inicio = -1f
    private var n = 0

    fun quadro(t: Float): Float? {
        if (inicio < 0f || t < inicio) {
            inicio = t
            n = 0
            return null
        }
        n++
        val dt = t - inicio
        if (dt < janela) return null
        val r = n / dt
        inicio = t
        n = 0
        return r
    }
}
