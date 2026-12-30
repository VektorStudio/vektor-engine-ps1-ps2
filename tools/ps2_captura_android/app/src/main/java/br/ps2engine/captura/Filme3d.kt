package br.ps2engine.captura

import java.io.BufferedOutputStream
import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.io.RandomAccessFile
import java.nio.ByteBuffer
import java.nio.ByteOrder

/**
 * As 52 feições do rosto do MediaPipe Face Landmarker (Apache-2.0), na ordem fixa do arquivo .PSMOV3D. O Face Landmarker
 * entrega 52 categorias: a "_neutral" e as 51 do padrão do ARKit (a "tongueOut" do ARKit não existe nele). O valor de cada
 * uma é pego pelo **nome** da categoria, nunca pela posição na lista (o erro 5 do código colado: o índice 0 é a
 * "_neutral", não uma piscada). O arquivo leva esta tabela de nomes, e o PC também lê pelo nome.
 */
object Feicoes52 {
    val NOMES = listOf(
        "_neutral", "browDownLeft", "browDownRight", "browInnerUp", "browOuterUpLeft", "browOuterUpRight", "cheekPuff",
        "cheekSquintLeft", "cheekSquintRight", "eyeBlinkLeft", "eyeBlinkRight", "eyeLookDownLeft", "eyeLookDownRight",
        "eyeLookInLeft", "eyeLookInRight", "eyeLookOutLeft", "eyeLookOutRight", "eyeLookUpLeft", "eyeLookUpRight", "eyeSquintLeft",
        "eyeSquintRight", "eyeWideLeft", "eyeWideRight", "jawForward", "jawLeft", "jawOpen", "jawRight", "mouthClose",
        "mouthDimpleLeft", "mouthDimpleRight", "mouthFrownLeft", "mouthFrownRight", "mouthFunnel", "mouthLeft",
        "mouthLowerDownLeft", "mouthLowerDownRight", "mouthPressLeft", "mouthPressRight", "mouthPucker", "mouthRight",
        "mouthRollLower", "mouthRollUpper", "mouthShrugLower", "mouthShrugUpper", "mouthSmileLeft", "mouthSmileRight",
        "mouthStretchLeft", "mouthStretchRight", "mouthUpperUpLeft", "mouthUpperUpRight", "noseSneerLeft", "noseSneerRight",
    )
    private val posicao = NOMES.withIndex().associate { (i, n) -> n to i }

    /**
     * As categorias de um rosto (o nome e o valor, na ordem que vierem) → os 52 valores na ordem de [NOMES]. A categoria
     * que não veio fica NaN (o PC trata como "sem medida", diferente de 0); a que o arquivo não conhece é ignorada.
     */
    fun porNome(categorias: List<Pair<String, Float>>): FloatArray {
        val v = FloatArray(NOMES.size) { Float.NaN }
        for ((nome, valor) in categorias) posicao[nome]?.let { v[it] = valor }
        return v
    }
}

/**
 * O olhar de verdade, pela íris (o erro 6 do código colado deixava o olhar sempre 0): o Face Landmarker dá 478 pontos, e
 * os 10 últimos são as íris (o centro da íris direita da pessoa no 468 e o da esquerda no 473). Para cada olho: a
 * posição da íris entre os cantos (0 = o canto de dentro, 1 = o de fora) e entre as pálpebras (0 = a de cima, 1 = a de
 * baixo), em frações (sem ângulo: o PC converte com o tamanho do olho do personagem). Os índices são os da malha do
 * MediaPipe (os mesmos das ligações FACEMESH_LEFT_EYE/RIGHT_EYE/IRIS dele).
 */
object OlharIris {
    // (íris, canto de dentro, canto de fora, pálpebra de cima, de baixo)
    private val DIREITO = intArrayOf(468, 133, 33, 159, 145)
    private val ESQUERDO = intArrayOf(473, 362, 263, 386, 374)

    /** [h esquerdo, v esquerdo, h direito, v direito]; null sem os pontos das íris. */
    fun de(lm: List<Ponto>): FloatArray? {
        if (lm.size < 478) return null
        fun olho(k: IntArray): Pair<Float, Float> {
            val i = lm[k[0]]; val a = lm[k[1]]; val b = lm[k[2]]; val c = lm[k[3]]; val d = lm[k[4]]
            val ex = b.x - a.x; val ey = b.y - a.y
            val l2 = ex * ex + ey * ey
            val h = if (l2 > 1e-12f) ((i.x - a.x) * ex + (i.y - a.y) * ey) / l2 else Float.NaN
            val alt = d.y - c.y
            val v = if (kotlin.math.abs(alt) > 1e-6f) (i.y - c.y) / alt else Float.NaN
            return h to v
        }
        val (he, ve) = olho(ESQUERDO)
        val (hd, vd) = olho(DIREITO)
        return floatArrayOf(he, ve, hd, vd)
    }
}

/**
 * As duas mãos do Hand Landmarker (21 pontos cada) no lado certo: pelo pulso do corpo (o ponto 0 da mão contra o
 * WRIST_LEFT e o WRIST_RIGHT do Pose, na mesma imagem), não pelo rótulo "Left/Right" do MediaPipe, que supõe a imagem
 * espelhada da câmera frontal e troca os lados na imagem da traseira.
 */
object MaosPeloPulso {
    const val PONTOS = 21

    /**
     * [imagem]: as mãos achadas, os 21 pontos na imagem (0..1); [mundo]: as mesmas, em metros; [pulsoE]/[pulsoD]: os
     * pulsos do corpo na imagem (null sem corpo). Devolve (a esquerda, a direita) em metros.
     */
    fun separar(imagem: List<List<Ponto>>, mundo: List<List<Ponto>>, pulsoE: Ponto?, pulsoD: Ponto?): Pair<List<Ponto>?, List<Ponto>?> {
        if (imagem.isEmpty() || pulsoE == null || pulsoD == null) return null to null
        fun d2(a: Ponto, b: Ponto) = (a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y)
        // a combinação de menor soma das distâncias (duas mãos: a ida ou a troca; uma mão: o pulso mais perto)
        if (imagem.size == 1) return if (d2(imagem[0][0], pulsoE) <= d2(imagem[0][0], pulsoD)) mundo[0] to null else null to mundo[0]
        val direto = d2(imagem[0][0], pulsoE) + d2(imagem[1][0], pulsoD)
        val trocado = d2(imagem[1][0], pulsoE) + d2(imagem[0][0], pulsoD)
        return if (direto <= trocado) mundo[0] to mundo[1] else mundo[1] to mundo[0]
    }
}

/**
 * O relógio mestre: a amostra do áudio gravado em que caiu um quadro da câmera. O AudioRecord dá um par (amostra, hora)
 * pelo getTimestamp no relógio monotônico (o mesmo do System.nanoTime); a amostra do quadro é a desse par mais o tempo
 * passado vezes a taxa **real** do gravador (o A52s grava a 48.000 Hz; não supor 44.100).
 */
object RelogioAudio {
    fun amostra(nanosQuadro: Long, amostraRef: Long, nanosRef: Long, taxa: Int): Long =
        amostraRef + Math.floorDiv((nanosQuadro - nanosRef) * taxa, 1_000_000_000L)
}

/** Um quadro do filme: o relógio (a amostra do áudio e o tempo), o corpo, o rosto, as mãos e a câmera virtual. */
class QuadroFilme(
    val amostra: Long,
    val t: Float,
    val corpo: List<Ponto>? = null,   // os 32 em metros (a origem no quadril)
    val feicoes: FloatArray? = null,  // os 52 de Feicoes52.NOMES
    val olhar: FloatArray? = null,    // OlharIris.de
    val maoE: List<Ponto>? = null,    // 21 em metros
    val maoD: List<Ponto>? = null,
    val camera: FloatArray? = null,   // a pose do celular pelo ARCore: tx, ty, tz, qx, qy, qz, qw (metros, o espaço do ARCore)
    val imagem: List<Ponto>? = null,  // 31/10 (DT-334): os 32 na imagem em pé (x, y de 0 a 1 e a visibilidade)
)

/**
 * O pacote .PSMOV3D de uma tomada do Filme 3D, **little-endian** (como o PC e o PS2 leem; o erro 7 do código colado
 * gravava em big-endian pelo DataOutputStream):
 * - o cabeçalho de 32 bytes: "PM3D", a versão (1), o tamanho do cabeçalho (32), a taxa do áudio, os quadros por segundo
 *   da câmera, o modo da câmera virtual (0 parada, 1 ARCore), os bytes por quadro ([POR_QUADRO]) e 4 livres;
 * - os blocos, cada um com 4 letras, o tamanho (uint32) e os dados, sem enchimento:
 *   "NOME" (os nomes das feições: a quantidade e, para cada um, 1 byte de tamanho e o texto), "TOMA" (o JSON da tomada:
 *   o nome, a lente, a altura do ator), "QUAD" (a quantidade e os quadros de [POR_QUADRO] bytes), "AUDI" (o .wav da
 *   tomada, copiado aos pedaços: nunca inteiro na memória) e "FIM " (vazio).
 * Cada quadro: a amostra (int64), o tempo (float), as partes presentes (bit 0 corpo, 1 rosto, 2 mão esquerda, 3 mão
 * direita, 4 câmera, 5 os pontos na imagem), o corpo (32 × x, y, z, visibilidade), as 52 feições, o olhar (4), as mãos
 * (2 × 21 × x, y, z), a câmera (7) e, desde 31/10 (DT-334), os 32 pontos na imagem em pé (x, y de 0 a 1 e a
 * visibilidade: com a lente, o Studio acha onde o quadril estava na sala); a parte que faltou fica com zeros e o bit
 * apagado. Os pontos na imagem vão no fim do quadro: o leitor antigo pula eles pelos bytes por quadro do cabeçalho.
 */
class GravadorPsmov3d(private val arquivo: File, taxaAudio: Int, fps: Int, modoCamera: Int, tomadaJson: String) {
    companion object {
        const val VERSAO = 1
        const val CABECALHO = 32
        const val POR_QUADRO_ANTIGO = 8 + 4 + 4 + 32 * 16 + 52 * 4 + 4 * 4 + 2 * MaosPeloPulso.PONTOS * 12 + 7 * 4
        const val POR_QUADRO = POR_QUADRO_ANTIGO + Esqueleto32.PONTOS * 12
        const val CAMERA_PARADA = 0
        const val CAMERA_ARCORE = 1
    }

    private val saida = BufferedOutputStream(FileOutputStream(arquivo), 1 shl 16)
    private val inicioQuad: Long
    private var quadros = 0
    private var posicao = 0L
    private val buf = ByteBuffer.allocate(POR_QUADRO).order(ByteOrder.LITTLE_ENDIAN)

    init {
        val c = ByteBuffer.allocate(CABECALHO).order(ByteOrder.LITTLE_ENDIAN)
        c.put("PM3D".toByteArray(Charsets.US_ASCII)).putInt(VERSAO).putInt(CABECALHO).putInt(taxaAudio).putInt(fps).putInt(modoCamera).putInt(POR_QUADRO).putInt(0)
        escrever(c.array())
        val nomes = java.io.ByteArrayOutputStream()
        nomes.write(le32(Feicoes52.NOMES.size))
        for (n in Feicoes52.NOMES) n.toByteArray(Charsets.US_ASCII).let { nomes.write(it.size); nomes.write(it) }
        bloco("NOME", nomes.toByteArray())
        bloco("TOMA", tomadaJson.toByteArray(Charsets.UTF_8))
        inicioQuad = posicao
        escrever("QUAD".toByteArray(Charsets.US_ASCII))
        escrever(le32(0)) // o tamanho e a quantidade são acertados no fechar
        escrever(le32(0))
    }

    private fun le32(v: Int) = byteArrayOf(v.toByte(), (v shr 8).toByte(), (v shr 16).toByte(), (v shr 24).toByte())

    private fun escrever(b: ByteArray) {
        saida.write(b)
        posicao += b.size
    }

    private fun bloco(id: String, dados: ByteArray) {
        escrever(id.toByteArray(Charsets.US_ASCII))
        escrever(le32(dados.size))
        escrever(dados)
    }

    @Synchronized
    fun quadro(q: QuadroFilme) {
        val b = buf
        b.clear()
        var bits = 0
        if (q.corpo?.size == Esqueleto32.PONTOS) bits = bits or 1
        if (q.feicoes?.size == Feicoes52.NOMES.size) bits = bits or 2
        if (q.maoE?.size == MaosPeloPulso.PONTOS) bits = bits or 4
        if (q.maoD?.size == MaosPeloPulso.PONTOS) bits = bits or 8
        if (q.camera?.size == 7) bits = bits or 16
        if (q.imagem?.size == Esqueleto32.PONTOS) bits = bits or 32
        b.putLong(q.amostra).putFloat(q.t).putInt(bits)
        for (i in 0 until Esqueleto32.PONTOS) { val p = if (bits and 1 != 0) q.corpo!![i] else null; b.putFloat(p?.x ?: 0f).putFloat(p?.y ?: 0f).putFloat(p?.z ?: 0f).putFloat(p?.vis ?: 0f) }
        for (i in 0 until 52) b.putFloat(if (bits and 2 != 0) q.feicoes!![i] else 0f)
        for (i in 0 until 4) b.putFloat(q.olhar?.getOrNull(i) ?: 0f)
        for ((bit, mao) in listOf(4 to q.maoE, 8 to q.maoD))
            for (i in 0 until MaosPeloPulso.PONTOS) { val p = if (bits and bit != 0) mao!![i] else null; b.putFloat(p?.x ?: 0f).putFloat(p?.y ?: 0f).putFloat(p?.z ?: 0f) }
        for (i in 0 until 7) b.putFloat(if (bits and 16 != 0) q.camera!![i] else 0f)
        for (i in 0 until Esqueleto32.PONTOS) { val p = if (bits and 32 != 0) q.imagem!![i] else null; b.putFloat(p?.x ?: 0f).putFloat(p?.y ?: 0f).putFloat(p?.vis ?: 0f) }
        escrever(b.array())
        quadros++
    }

    val quantidade: Int get() = quadros

    /** Fecha a tomada: acerta o bloco dos quadros e copia o .wav (aos pedaços de 64 KB) no bloco "AUDI". */
    @Synchronized
    fun fechar(wav: File?) {
        if (wav != null && wav.isFile) {
            escrever("AUDI".toByteArray(Charsets.US_ASCII))
            escrever(le32(wav.length().toInt()))
            FileInputStream(wav).use { e ->
                val pedaco = ByteArray(1 shl 16)
                while (true) {
                    val n = e.read(pedaco)
                    if (n < 0) break
                    saida.write(pedaco, 0, n)
                    posicao += n
                }
            }
        }
        bloco("FIM ", ByteArray(0))
        saida.close()
        RandomAccessFile(arquivo, "rw").use { r ->
            r.seek(inicioQuad + 4)
            r.write(le32(4 + quadros * POR_QUADRO))
            r.write(le32(quadros))
        }
    }
}

/** A leitura do .PSMOV3D (os testes da JVM; o Studio lê com o Psmov3d.cs, do mesmo jeito). */
object LerPsmov3d {
    class Tomada(val versao: Int, val taxa: Int, val fps: Int, val modoCamera: Int, val nomes: List<String>, val tomada: String,
                 val quadros: List<QuadroFilme>, val audio: ByteArray?)

    fun ler(f: File): Tomada {
        val d = ByteBuffer.wrap(f.readBytes()).order(ByteOrder.LITTLE_ENDIAN)
        val magia = ByteArray(4).also { d.get(it) }
        require(String(magia, Charsets.US_ASCII) == "PM3D") { "não é um .PSMOV3D" }
        val versao = d.int
        require(versao == GravadorPsmov3d.VERSAO) { "versão $versao" }
        val cab = d.int; val taxa = d.int; val fps = d.int; val modo = d.int; val porQuadro = d.int
        d.position(cab)
        var nomes = emptyList<String>(); var tomada = ""; val qs = mutableListOf<QuadroFilme>(); var audio: ByteArray? = null
        while (d.remaining() >= 8) {
            val id = String(ByteArray(4).also { d.get(it) }, Charsets.US_ASCII)
            val n = d.int
            val ini = d.position()
            when (id) {
                "NOME" -> nomes = List(d.int) { String(ByteArray(d.get().toInt() and 0xFF).also { b -> d.get(b) }, Charsets.US_ASCII) }
                "TOMA" -> tomada = String(ByteArray(n).also { d.get(it) }, Charsets.UTF_8)
                "QUAD" -> repeat(d.int) { k ->
                    d.position(ini + 4 + k * porQuadro)
                    val am = d.long; val t = d.float; val bits = d.int
                    val corpo = List(32) { Ponto(d.float, d.float, d.float, d.float) }
                    val fe = FloatArray(52) { d.float }
                    val ol = FloatArray(4) { d.float }
                    val me = List(21) { Ponto(d.float, d.float, d.float, 1f) }
                    val md = List(21) { Ponto(d.float, d.float, d.float, 1f) }
                    val cam = FloatArray(7) { d.float }
                    val img = if (porQuadro >= GravadorPsmov3d.POR_QUADRO) List(32) { val x = d.float; val y = d.float; Ponto(x, y, 0f, d.float) } else null
                    qs += QuadroFilme(am, t, corpo.takeIf { bits and 1 != 0 }, fe.takeIf { bits and 2 != 0 }, ol, me.takeIf { bits and 4 != 0 },
                        md.takeIf { bits and 8 != 0 }, cam.takeIf { bits and 16 != 0 }, img.takeIf { bits and 32 != 0 })
                }
                "AUDI" -> audio = ByteArray(n).also { d.get(it) }
                "FIM " -> break
            }
            d.position(ini + n)
        }
        return Tomada(versao, taxa, fps, modo, nomes, tomada, qs, audio)
    }
}
