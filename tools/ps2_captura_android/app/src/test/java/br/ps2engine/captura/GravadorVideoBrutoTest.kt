package br.ps2engine.captura

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/** Testes do Bloco 5: conversão RGB → YUV420 (NV12/I420) usada pelo gravador MP4 de referência. */
class GravadorVideoBrutoTest {
    @Test
    fun dimensaoParDelimitaEMantemParidade() {
        assertEquals(640, RgbParaYuv420.dimensaoPar(1081, 640))
        assertEquals(480, RgbParaYuv420.dimensaoPar(481, 640))
        assertEquals(16, RgbParaYuv420.dimensaoPar(5, 640))
    }

    @Test
    fun converteCinzaEVermelhoEmNv12EI420() {
        val cinza = IntArray(4 * 4) { 0xFF808080.toInt() }
        val nv12 = RgbParaYuv420.converter(cinza, 4, 4, semiPlanar = true)
        assertEquals(4 * 4 * 3 / 2, nv12.size)
        val yCinza = nv12[0].toInt() and 0xFF
        val uCinza = nv12[16].toInt() and 0xFF
        val vCinza = nv12[17].toInt() and 0xFF
        assertTrue("Y=$yCinza", yCinza in 120..132)
        assertTrue("U=$uCinza V=$vCinza", uCinza in 125..131 && vCinza in 125..131)

        val vermelho = IntArray(4 * 4) { 0xFFFF0000.toInt() }
        val i420 = RgbParaYuv420.converter(vermelho, 4, 4, semiPlanar = false)
        assertEquals(4 * 4 * 3 / 2, i420.size)
        val uRed = i420[16].toInt() and 0xFF
        val vRed = i420[20].toInt() and 0xFF
        assertTrue("V vermelho alto esperado: V=$vRed U=$uRed", vRed > 200 && uRed < 110)
    }

    @Test
    fun pacingCfrMantemVelocidadeReal1x() {
        // Se passaram 0.4 s a 15 fps, o vídeo deve ter 7 quadros (1..7); se só havia 1, emite 6 cópias.
        assertEquals(6, PacingVideoCfr.copiasNecessarias(0.4f, quadrosJaGravados = 1, fps = 15))
        // Se está em dia (0.0 s, 0 gravados), emite exatamente 1 quadro.
        assertEquals(1, PacingVideoCfr.copiasNecessarias(0.0f, quadrosJaGravados = 0, fps = 15))
        // Limite de segurança por chamada
        assertEquals(15, PacingVideoCfr.copiasNecessarias(5.0f, quadrosJaGravados = 0, fps = 15))
    }
}
