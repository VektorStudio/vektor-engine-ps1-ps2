package br.ps2engine.captura

import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.nio.ByteBuffer
import java.nio.ByteOrder

/**
 * O que o jeito 1 do Modelo 3D grava para a fotogrametria do PC (item 57; o tools/captura_pc/fotogrametria.py lê):
 * - fotogrametria/fotos/f_000.jpg... (a imagem da câmera como o sensor lê, sem girar: a pose e a lente valem para ela);
 * - fotogrametria/prof/f_000.d16 (a profundidade do ARCore, quando o celular dá);
 * - fotogrametria/poses.json: a lente (fx, fy, cx, cy da imagem gravada), o centro da pessoa, a altura do chão e, por
 *   foto, a faixa, o setor, a hora, a nitidez e a pose do ARCore (tx, ty, tz, qx, qy, qz, qw: a câmera no mundo, olhando
 *   para -Z, o Y para cima).
 * Sem Android aqui (os testes da JVM conferem o formato).
 */
class RegistroFotos(val pasta: File) {
    private val fotos = JSONArray()
    var lente: FloatArray? = null       // fx, fy, cx, cy
    var tamanho: IntArray? = null       // largura, altura da foto gravada
    var tamanhoProf: IntArray? = null
    var centro = floatArrayOf(0f, 0f, 0f)
    var chaoY: Float? = null
    var arcore = true
    /** O jeito do ARCore (item 57): "compartilhada" (com as travas) ou "normal" (sem as travas); vazio sem o ARCore. */
    var cameraAr = ""
    /** As travas de fotogrametria valeram (a exposição e o branco presos)? */
    var travas = true
    val quantidade: Int get() = fotos.length()

    init {
        File(pasta, "fotogrametria/fotos").mkdirs()
        File(pasta, "fotogrametria/prof").mkdirs()
    }

    fun foto(n: Int) = File(pasta, "fotogrametria/fotos/f_%03d.jpg".format(n))
    fun prof(n: Int) = File(pasta, "fotogrametria/prof/f_%03d.d16".format(n))

    @Synchronized
    fun adicionar(n: Int, faixa: AlturaVolta, setor: Int, t: Float, nitidez: Float, pose: FloatArray?, comProf: Boolean, azimute: Float? = null,
                  angulo: Float = Float.NaN) {
        val o = JSONObject().put("arquivo", "fotogrametria/fotos/f_%03d.jpg".format(n)).put("faixa", faixa.ordinal).put("volta", faixa.name.lowercase())
            .put("setor", setor).put("t", t.toDouble()).put("nitidez", nitidez.toDouble())
        if (pose != null) o.put("pose", JSONArray(pose.map { it.toDouble() }))
        if (comProf) o.put("profundidade", "fotogrametria/prof/f_%03d.d16".format(n))
        if (azimute != null) o.put("azimute", azimute.toDouble())
        if (!angulo.isNaN()) o.put("angulo", angulo.toDouble())
        fotos.put(o)
    }

    @Synchronized
    fun json(): JSONObject {
        val k = lente ?: floatArrayOf(0f, 0f, 0f, 0f)
        val tam = tamanho ?: intArrayOf(0, 0)
        val o = JSONObject().put("versao", 1).put("jeito", Jeito.VOLTA.codigo).put("arcore", arcore)
            .put("intrinsecos", JSONObject().put("fx", k[0].toDouble()).put("fy", k[1].toDouble()).put("cx", k[2].toDouble()).put("cy", k[3].toDouble())
                .put("largura", tam[0]).put("altura", tam[1]))
            .put("centro", JSONArray(centro.map { it.toDouble() }))
            .put("travas", travas)
            .put("fotos", fotos)
        if (cameraAr.isNotEmpty()) o.put("camera_ar", cameraAr)
        chaoY?.let { o.put("chao_y", it.toDouble()) }
        tamanhoProf?.let { o.put("profundidade", JSONObject().put("largura", it[0]).put("altura", it[1]).put("unidade", "mm")) }
        return o
    }

    fun gravar() {
        File(pasta, "fotogrametria/poses.json").writeText(json().toString(1))
    }
}

/** O .d16: "D16\0", a largura e a altura (int32 little-endian) e os milímetros (uint16 little-endian; 0 = sem medida). */
object D16 {
    fun bytes(largura: Int, altura: Int, mm: ShortArray): ByteArray {
        require(mm.size == largura * altura) { "a profundidade tem ${mm.size} valores, e não $largura x $altura" }
        val b = ByteBuffer.allocate(12 + 2 * mm.size).order(ByteOrder.LITTLE_ENDIAN)
        b.put('D'.code.toByte()).put('1'.code.toByte()).put('6'.code.toByte()).put(0)
        b.putInt(largura).putInt(altura)
        for (v in mm) b.putShort(v)
        return b.array()
    }

    /** A imagem DEPTH16 do ARCore (o plano 0, com o passo da linha) em milímetros: os 13 bits de baixo de cada valor. */
    fun deArcore(plano: ByteBuffer, largura: Int, altura: Int, passoLinha: Int): ShortArray {
        val o = ShortArray(largura * altura)
        val b = plano.duplicate().order(ByteOrder.LITTLE_ENDIAN)
        for (j in 0 until altura) for (i in 0 until largura) {
            val v = b.getShort(j * passoLinha + i * 2).toInt() and 0xFFFF
            o[j * largura + i] = (v and 0x1FFF).toShort()
        }
        return o
    }

    fun ler(d: ByteArray): Triple<Int, Int, ShortArray> {
        require(d.size >= 12 && d[0] == 'D'.code.toByte() && d[1] == '1'.code.toByte() && d[2] == '6'.code.toByte() && d[3] == 0.toByte()) { "não é um .d16" }
        val b = ByteBuffer.wrap(d).order(ByteOrder.LITTLE_ENDIAN)
        val w = b.getInt(4)
        val h = b.getInt(8)
        require(d.size == 12 + 2 * w * h) { "o .d16 está cortado" }
        b.position(12)
        return Triple(w, h, ShortArray(w * h) { b.short })
    }
}

/**
 * As travas de fotogrametria (as mesmas do Camera.kt): a exposição presa em 1/250 s com o ISO compensado pelo que o
 * automático tinha medido, dentro da faixa do sensor, para a imagem não escurecer nem clarear de uma foto para outra.
 */
object Travas {
    const val EXPOSICAO_NS = 4_000_000L // 1/250 s

    fun iso(exposicaoMedidaNs: Long, isoMedido: Int, isoMin: Int, isoMax: Int): Int {
        val base = if (exposicaoMedidaNs > 0) exposicaoMedidaNs else EXPOSICAO_NS
        return ((if (isoMedido > 0) isoMedido else 200) * base.toDouble() / EXPOSICAO_NS).toInt().coerceIn(isoMin, isoMax)
    }
}

/** A nitidez do plano Y da câmera (a variância do laplaciano numa grade de 160 x 120, a mesma conta do [Medidor]). */
object NitidezY {
    fun de(y: ByteArray, largura: Int, altura: Int, passoLinha: Int): Float {
        val gw = 160
        val gh = 120
        val g = FloatArray(gw * gh)
        for (j in 0 until gh) for (i in 0 until gw)
            g[j * gw + i] = (y[(j * altura / gh) * passoLinha + i * largura / gw].toInt() and 0xFF).toFloat()
        return Medidor.nitidez(g, gw, gh)
    }
}
