package br.ps2engine.captura

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** Testes do Bloco 1: Semáforo de qualidade ao vivo + Calibração rápida de T-Pose. */
class SemaforoECalibracaoTest {
    private fun esqueletoImagem(vis: Float = 0.95f, topo: Float = 0.1f, base: Float = 0.9f): List<Ponto> =
        List(Esqueleto32.PONTOS) { i ->
            val y = when (i) {
                26 -> topo
                20, 21, 24, 25 -> base
                else -> (topo + base) / 2f
            }
            Ponto(0.5f, y, 0f, vis)
        }

    /** Esqueleto em metros com braços em T (90°) ou baixos (10°). */
    private fun esqueletoMundo(tPose: Boolean): List<Ponto> = List(Esqueleto32.PONTOS) { i ->
        when (i) {
            0 -> Ponto(0f, 0f, 0f, 1f)       // quadril
            3 -> Ponto(0f, 0.5f, 0f, 1f)     // pescoço
            5 -> Ponto(0.2f, 0.45f, 0f, 1f)  // ombro E
            6 -> if (tPose) Ponto(0.5f, 0.45f, 0f, 1f) else Ponto(0.25f, 0.15f, 0f, 1f) // cotovelo E
            7 -> if (tPose) Ponto(0.8f, 0.45f, 0f, 1f) else Ponto(0.27f, -0.1f, 0f, 1f) // pulso E
            12 -> Ponto(-0.2f, 0.45f, 0f, 1f) // ombro D
            13 -> if (tPose) Ponto(-0.5f, 0.45f, 0f, 1f) else Ponto(-0.25f, 0.15f, 0f, 1f) // cotovelo D
            14 -> if (tPose) Ponto(-0.8f, 0.45f, 0f, 1f) else Ponto(-0.27f, -0.1f, 0f, 1f) // pulso D
            20, 21, 24, 25 -> Ponto(0f, -0.9f, 0f, 1f)
            else -> Ponto(0f, 0.2f, 0f, 1f)
        }
    }

    @Test
    fun semaforoClassificaVerdeAmareloEVermelho() {
        val img = esqueletoImagem()
        val mundo = esqueletoMundo(tPose = true)

        assertEquals(NivelSemaforo.VERMELHO, SemaforoEstudio.avaliar(emptyList(), null, 120f, 150f).nivel)
        assertEquals(NivelSemaforo.VERMELHO, SemaforoEstudio.avaliar(img, mundo, 30f, 150f).nivel)
        assertEquals(NivelSemaforo.VERMELHO, SemaforoEstudio.avaliar(img, mundo, 120f, 10f).nivel)
        assertEquals(NivelSemaforo.AMARELO, SemaforoEstudio.avaliar(esqueletoImagem(topo = 0.0f), mundo, 120f, 150f).nivel)
        assertEquals(NivelSemaforo.AMARELO, SemaforoEstudio.avaliar(img, mundo, 70f, 150f).nivel)
        assertEquals(NivelSemaforo.VERDE, SemaforoEstudio.avaliar(img, mundo, 130f, 180f).nivel)
    }

    @Test
    fun calibracaoTPoseCompletaEmDoisSegundosEExportaJson() {
        val img = esqueletoImagem()
        val baixo = esqueletoMundo(tPose = false)
        val tPose = esqueletoMundo(tPose = true)
        val cal = CalibracaoTPose(segundosAlvo = 2.0f)
        cal.iniciar()
        assertTrue(cal.ativa)

        // Braços baixos: não avança
        val r0 = cal.quadro(0.0f, SemaforoEstudio.avaliar(img, baixo, 130f, 180f), img, baixo)
        assertFalse(r0.third)
        assertEquals(0f, r0.second, 1e-4f)
        assertTrue(r0.first.contains("Abra mais"))

        // T-Pose por 2,1 segundos: conclui
        val sqOk = SemaforoEstudio.avaliar(img, tPose, 130f, 180f)
        assertFalse(cal.quadro(1.0f, sqOk, img, tPose).third)
        assertFalse(cal.quadro(2.0f, sqOk, img, tPose).third)
        val fim = cal.quadro(3.1f, sqOk, img, tPose)
        assertTrue(fim.third)
        assertFalse(cal.ativa)
        assertNotNull(cal.resultado)
        assertEquals(1.6f, cal.resultado!!.larguraBracosM, 0.02f)
        assertEquals(-0.9f, cal.resultado!!.chaoYRelativo, 0.01f)
        val j = cal.resultado!!.paraJson()
        assertEquals(1.6, j.getDouble("largura_bracos_m"), 0.02)
    }
}
