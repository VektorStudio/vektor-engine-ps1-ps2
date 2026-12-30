package br.ps2engine.captura

import android.graphics.Bitmap
import android.graphics.Color
import kotlin.math.sqrt

/**
 * As contas de imagem do gating, sem o Android gráfico (o teste roda na JVM com um vetor de luminância):
 * a média do brilho (o Y) e a nitidez (a variância do laplaciano 3x3) numa grade reduzida.
 */
object Medidor {
    /** O Y (0..255) de uma grade de largura x altura (de um Bitmap, pela amostragem dos pixels). */
    fun luminancia(bmp: Bitmap, largura: Int = 160, altura: Int = 120): FloatArray {
        val y = FloatArray(largura * altura)
        for (j in 0 until altura) for (i in 0 until largura) {
            val c = bmp.getPixel(i * bmp.width / largura, j * bmp.height / altura)
            y[j * largura + i] = 0.299f * Color.red(c) + 0.587f * Color.green(c) + 0.114f * Color.blue(c)
        }
        return y
    }

    fun media(y: FloatArray): Float = y.sum() / y.size

    /** A variância do laplaciano (o foco: imagem tremida tem pouca borda). */
    fun nitidez(y: FloatArray, largura: Int, altura: Int): Float {
        var s = 0.0
        var s2 = 0.0
        var n = 0
        for (j in 1 until altura - 1) for (i in 1 until largura - 1) {
            val k = j * largura + i
            val l = (y[k - 1] + y[k + 1] + y[k - largura] + y[k + largura] - 4 * y[k]).toDouble()
            s += l
            s2 += l * l
            n++
        }
        val m = s / n
        return (s2 / n - m * m).toFloat()
    }

    /** O tremor: o desvio médio dos pontos em uma janela de quadros, sobre a altura do corpo. */
    class Tremor(private val janela: Int = 10) {
        private val historico = ArrayDeque<List<Ponto>>()

        fun medir(pts: List<Ponto>, alturaCorpo: Float): Float {
            historico.addLast(pts)
            if (historico.size > janela) historico.removeFirst()
            if (historico.size < 3 || alturaCorpo <= 0f) return 0f
            var soma = 0.0
            for (k in pts.indices) {
                val mx = historico.sumOf { it[k].x.toDouble() } / historico.size
                val my = historico.sumOf { it[k].y.toDouble() } / historico.size
                soma += sqrt(historico.sumOf { (it[k].x - mx) * (it[k].x - mx) + (it[k].y - my) * (it[k].y - my) } / historico.size)
            }
            return (soma / pts.size / alturaCorpo).toFloat()
        }
    }

    /** A distância da pessoa pela altura dela (metros, digitada no app) e o tamanho no quadro (pixels), com a focal em pixels. */
    fun distancia(alturaPessoa: Float, alturaPx: Float, focalPx: Float): Float = if (alturaPx <= 0f || focalPx <= 0f) 0f else alturaPessoa * focalPx / alturaPx

    /**
     * A altura da lente do celular (o 36k: ela não sai do giroscópio). Com o celular reto, a distância vertical da lente
     * aos pés é a distância da pessoa vezes (o pé na imagem - o meio da imagem) / a focal; como a distância é a altura da
     * pessoa vezes a focal / a altura dela em pixels, a focal some: altura da pessoa × (pés - meio) / altura em pixels.
     */
    fun alturaCamera(alturaPessoa: Float, pesPx: Float, meioPx: Float, alturaPx: Float): Float =
        if (alturaPx <= 0f) Float.NaN else alturaPessoa * (pesPx - meioPx) / alturaPx

    /** O ângulo (graus) entre o braço (ombro → cotovelo) e o tronco para baixo (pescoço → pelvis), a média dos dois. */
    fun bracoGraus(p: List<Ponto>): Float {
        if (p.size != Esqueleto32.PONTOS) return Float.NaN
        fun ang(o: Int, c: Int): Double {
            val ax = (p[c].x - p[o].x).toDouble(); val ay = (p[c].y - p[o].y).toDouble(); val az = (p[c].z - p[o].z).toDouble()
            val bx = (p[0].x - p[3].x).toDouble(); val by = (p[0].y - p[3].y).toDouble(); val bz = (p[0].z - p[3].z).toDouble()
            val n = sqrt(ax * ax + ay * ay + az * az) * sqrt(bx * bx + by * by + bz * bz)
            return if (n < 1e-9) Double.NaN else Math.toDegrees(kotlin.math.acos(((ax * bx + ay * by + az * bz) / n).coerceIn(-1.0, 1.0)))
        }
        return ((ang(5, 6) + ang(12, 13)) / 2).toFloat()
    }
}
