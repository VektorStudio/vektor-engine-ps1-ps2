package br.ps2engine.captura

import java.io.File
import java.io.RandomAccessFile
import java.nio.ByteBuffer
import java.nio.ByteOrder

/**
 * As máscaras do modo 1 (o recorte do MediaPipe em cada quadro de análise gravado), num arquivo .msk por etapa:
 * "MSK1", a largura, a altura e os quadros (uint32, little-endian); por quadro, o tempo (float32), o número de trechos
 * (uint32) e o comprimento de cada trecho (uint32), linha por linha, começando pelo fundo e alternando com a pessoa.
 * O pipeline do PC (tools/captura_pc/mascara.py) lê igual; os dois testes conferem os mesmos bytes.
 */
object Mascara {
    /** Os trechos de uma máscara (começa pelo fundo: se o 1º pixel é da pessoa, o 1º trecho tem 0). */
    fun trechos(m: BooleanArray): IntArray {
        val out = ArrayList<Int>()
        var atual = false
        var n = 0
        for (v in m) {
            if (v == atual) n++ else {
                out += n
                atual = v
                n = 1
            }
        }
        out += n
        return out.toIntArray()
    }

    fun quadro(t: Float, m: BooleanArray): ByteArray {
        val tr = trechos(m)
        val b = ByteBuffer.allocate(8 + 4 * tr.size).order(ByteOrder.LITTLE_ENDIAN)
        b.putFloat(t).putInt(tr.size)
        for (x in tr) b.putInt(x)
        return b.array()
    }

    fun cabecalho(largura: Int, altura: Int, quadros: Int): ByteArray =
        ByteBuffer.allocate(16).order(ByteOrder.LITTLE_ENDIAN).put("MSK1".toByteArray(Charsets.US_ASCII)).putInt(largura).putInt(altura).putInt(quadros).array()

    fun bytes(largura: Int, altura: Int, quadros: List<Pair<Float, BooleanArray>>): ByteArray =
        bytes(cabecalho(largura, altura, quadros.size), *quadros.map { quadro(it.first, it.second) }.toTypedArray())

    /** A máscara da confiança do segmentador (0..1 por pixel): a pessoa onde passa de 0,5. */
    fun deConfianca(c: FloatArray, limiar: Float = 0.5f): BooleanArray = BooleanArray(c.size) { c[it] > limiar }
}

/** Grava os quadros num .msk aos poucos (o número de quadros do cabeçalho é corrigido no fim). */
class GravadorMsk(arquivo: File, private val largura: Int, private val altura: Int) {
    private val raf = RandomAccessFile(arquivo, "rw").also { it.setLength(0); it.write(Mascara.cabecalho(largura, altura, 0)) }
    var quadros = 0
        private set

    @Synchronized
    fun quadro(t: Float, m: BooleanArray) {
        require(m.size == largura * altura) { "a máscara não tem o tamanho do arquivo" }
        raf.write(Mascara.quadro(t, m))
        quadros++
    }

    @Synchronized
    fun fechar() {
        raf.seek(12)
        raf.write(ByteBuffer.allocate(4).order(ByteOrder.LITTLE_ENDIAN).putInt(quadros).array())
        raf.close()
    }
}
