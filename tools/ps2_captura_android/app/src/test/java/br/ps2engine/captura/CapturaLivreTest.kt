package br.ps2engine.captura

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test
import java.io.File
import java.nio.file.Files

/** (05/11/2026) O temporizador, o fundo da sala e o manifesto da captura livre (as fotos e o vídeo, na traseira ou na selfie). */
class CapturaLivreTest {
    @Test
    fun temporizadorPassaPelas4OpcoesComPadrao3() {
        assertEquals(listOf(3, 5, 10, 12), Temporizador.OPCOES.toList())
        assertEquals(5, Temporizador.proximo(3))
        assertEquals(10, Temporizador.proximo(5))
        assertEquals(12, Temporizador.proximo(10))
        assertEquals(3, Temporizador.proximo(12)) // volta ao começo
        assertEquals(3, Temporizador.proximo(7)) // um valor de fora vai para o primeiro
    }

    @Test
    fun aVozFalaOTotalEOs3Ultimos() {
        assertEquals("Em 10 segundos.", Temporizador.fala(10, 10))
        assertNull(Temporizador.fala(9, 10)) // no meio, só o bipe
        assertNull(Temporizador.fala(4, 10))
        assertEquals("3", Temporizador.fala(3, 10))
        assertEquals("1", Temporizador.fala(1, 10))
        assertEquals("Em 3 segundos.", Temporizador.fala(3, 3)) // com 3 s, o começo fala o total
    }

    @Test
    fun fundoDaSalaGiraNasTresOpcoes() {
        assertEquals(FundoSala.BRANCO, FundoSala.NENHUM.proximo())
        assertEquals(FundoSala.VERDE, FundoSala.BRANCO.proximo())
        assertEquals(FundoSala.NENHUM, FundoSala.VERDE.proximo())
        assertEquals("verde", FundoSala.VERDE.codigo)
    }

    @Test
    fun manifestoDaCapturaLivreDoModelo3dLevaAsFotosEOFundo() {
        val d = Files.createTempDirectory("livre").toFile()
        File(d, "fotogrametria/fotos").mkdirs()
        File(d, "fotogrametria/fotos/f_000.jpg").writeBytes(ByteArray(10) { it.toByte() })
        File(d, "videos").mkdirs()
        File(d, "videos/v_01.mp4").writeBytes(ByteArray(20))
        val m = Manifesto.montar(d, Manifesto.MODO_VOLTA, false, "teste", alturaPessoa = 1.62f, esqueleto = "", tipo = ModoApp.MODELO_3D, jeito = Jeito.VOLTA)
            .put("captura_livre", true).put("fundo", FundoSala.VERDE.codigo)
        assertEquals("modelo3d", m.getString("tipo"))
        assertEquals("verde", m.getString("fundo"))
        val caminhos = (0 until m.getJSONArray("arquivos").length()).map { m.getJSONArray("arquivos").getJSONObject(it).getString("caminho") }
        assertEquals(listOf("fotogrametria/fotos/f_000.jpg", "videos/v_01.mp4"), caminhos)
        d.deleteRecursively()
    }
}
