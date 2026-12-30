package br.ps2engine.captura

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test
import java.io.File
import java.nio.file.Files
import java.util.zip.ZipFile

/** As melhorias da recepção (17/10): as medidas no manifesto, o .zip do Quick Share e do Bluetooth, o continuar de onde parou. */
class RecepcaoTest {
    @Test
    fun manifestoLevaAsMedidasDeCadaFoto() {
        val dir = Files.createTempDirectory("s").toFile()
        File(dir, "fotos").mkdirs()
        File(dir, "fotos/rosto_0.jpg").writeBytes(ByteArray(10))
        File(dir, "tempos.json").writeText("{}")
        val m = Manifesto.montar(dir, 1, false, "t") { f -> if (f.extension == "jpg") mapOf("largura" to 4000, "altura" to 3000) else null }
        val a = m.getJSONArray("arquivos")
        assertEquals(4000, a.getJSONObject(0).getInt("largura"))
        assertEquals(false, a.getJSONObject(1).has("largura"))
        dir.deleteRecursively()
    }

    @Test
    fun zipLevaTudoComOManifesto() {
        val dir = Files.createTempDirectory("sessao").toFile()
        File(dir, "videos").mkdirs()
        File(dir, "videos/rotacao_frente.mp4").writeBytes(ByteArray(5000) { it.toByte() })
        File(dir, "manifesto.json").writeText("{\"versao\":1}")
        val zip = Pacote.zipar(dir, File(dir.parentFile, dir.name + ".zip"))
        ZipFile(zip).use { z ->
            val nomes = z.entries().toList().map { it.name }.sorted()
            assertEquals(listOf("${dir.name}/manifesto.json", "${dir.name}/videos/rotacao_frente.mp4"), nomes)
            val v = z.getEntry("${dir.name}/videos/rotacao_frente.mp4")
            assertEquals(java.util.zip.ZipEntry.STORED, v.method) // o vídeo vai sem comprimir de novo
            assertEquals(5000, z.getInputStream(v).readBytes().size)
        }
        zip.delete()
        dir.deleteRecursively()
    }

    @Test
    fun faixaDoContinuarDeOndeParou() {
        assertEquals(100L to 999L, Faixa.ler("bytes=100-", 1000))
        assertEquals(0L to 9L, Faixa.ler("bytes=0-9", 1000))
        assertEquals(990L to 999L, Faixa.ler("bytes=990-5000", 1000))
        assertNull(Faixa.ler("bytes=1000-", 1000))
        assertNull(Faixa.ler("bytes=-500", 1000))
        assertNull(Faixa.ler(null, 1000))
    }
}
