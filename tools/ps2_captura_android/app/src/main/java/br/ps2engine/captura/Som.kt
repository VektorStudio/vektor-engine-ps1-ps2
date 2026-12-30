package br.ps2engine.captura

import kotlin.math.PI
import kotlin.math.exp
import kotlin.math.sin

/**
 * Os sons de aviso (o Manual Técnico, cap. 7), gerados em PCM de 16 bits mono a [TAXA] Hz (o AudioTrack toca; nada de
 * arquivo de som no APK):
 * 1. APROVADO: dois bipes curtos de 880 Hz (o gate aprovou, a gravação começou);
 * 2. METRONOMO: um clique suave (o pulso de 60 BPM do giro: o app toca um por segundo);
 * 3. ALERTA_GRAVE: 220 Hz por 0,8 s (algo reprovou, a gravação pausou);
 * 4. OBTURADOR: três cliques curtos (a foto do rosto foi tirada);
 * 5. ESCUTA_IA: o acorde maior subindo (dó, mi, sol) — o microfone está aberto para o ditado;
 * e ETAPA_CONCLUIDA (o acorde de 3 notas, mais curto) entre as etapas.
 */
enum class Som { APROVADO, METRONOMO, ALERTA_GRAVE, OBTURADOR, ESCUTA_IA, ETAPA_CONCLUIDA }

object Sons {
    const val TAXA = 22050

    private fun tom(freq: Double, segundos: Double, volume: Double = 0.9): ShortArray { // (05/11) mais alto: ouvir de longe
        val n = (segundos * TAXA).toInt()
        return ShortArray(n) { i ->
            // a borda de 5 ms em rampa: sem estalo no começo e no fim
            val borda = minOf(1.0, minOf(i, n - 1 - i) / (0.005 * TAXA))
            (sin(2 * PI * freq * i / TAXA) * volume * borda * Short.MAX_VALUE).toInt().toShort()
        }
    }

    private fun silencio(segundos: Double) = ShortArray((segundos * TAXA).toInt())

    private fun clique(volume: Double): ShortArray {
        val n = (0.012 * TAXA).toInt()
        return ShortArray(n) { i -> (sin(2 * PI * 2000.0 * i / TAXA) * exp(-i / (0.002 * TAXA)) * volume * Short.MAX_VALUE).toInt().toShort() }
    }

    private fun juntar(vararg p: ShortArray): ShortArray {
        val o = ShortArray(p.sumOf { it.size })
        var k = 0
        for (a in p) {
            a.copyInto(o, k)
            k += a.size
        }
        return o
    }

    fun gerar(s: Som): ShortArray = when (s) {
        Som.APROVADO -> juntar(tom(880.0, 0.08), silencio(0.06), tom(880.0, 0.08))
        Som.METRONOMO -> clique(0.35)
        Som.ALERTA_GRAVE -> tom(220.0, 0.8, 0.6)
        Som.OBTURADOR -> juntar(clique(0.7), silencio(0.05), clique(0.7), silencio(0.05), clique(0.7))
        Som.ESCUTA_IA -> juntar(tom(523.25, 0.15), tom(659.25, 0.15), tom(783.99, 0.3))
        Som.ETAPA_CONCLUIDA -> juntar(tom(523.25, 0.08), tom(659.25, 0.08), tom(783.99, 0.16))
    }

    /** A frequência dominante de um pedaço, pelos cruzamentos do zero (o teste confere os tons). */
    fun frequencia(pcm: ShortArray, de: Int, ate: Int): Double {
        var cruz = 0
        for (i in de + 1 until ate) if ((pcm[i - 1] < 0) != (pcm[i] < 0)) cruz++
        return cruz / 2.0 / ((ate - de).toDouble() / TAXA)
    }
}
