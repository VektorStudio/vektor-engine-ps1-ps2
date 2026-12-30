package br.ps2engine.captura

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayOutputStream
import java.io.DataOutputStream
import java.io.File
import java.nio.file.Files

/**
 * O modo Filme 3D (item 54b): as feições pelo nome, o olhar pela íris, as mãos pelo pulso, o relógio do áudio, o YUV e o
 * pacote .PSMOV3D. Cada teste também confere que a versão errada do código colado no pedido reprovaria.
 */
class Filme3dTest {
    @Test
    fun feicoesPeloNomeNaoPeloIndice() {
        assertEquals(52, Feicoes52.NOMES.size)
        assertEquals(52, Feicoes52.NOMES.toSet().size)
        // o MediaPipe manda a lista com a "_neutral" no 0; aqui, embaralhada de propósito
        val vindas = Feicoes52.NOMES.mapIndexed { i, n -> n to i / 100f }.shuffled(java.util.Random(54))
        val v = Feicoes52.porNome(vindas)
        assertEquals(0.25f, v[Feicoes52.NOMES.indexOf("jawOpen")], 0f)
        assertEquals(0.09f, v[Feicoes52.NOMES.indexOf("eyeBlinkLeft")], 0f)
        // a versão errada (o código colado: o índice 25 é o jawOpen, os 0 e 1 são as piscadas) pega outra feição
        assertNotEquals(0.25f, vindas[25].second)
        assertEquals("_neutral", Feicoes52.NOMES[0])
        // a que não veio fica NaN (sem medida), a desconhecida é ignorada
        val parcial = Feicoes52.porNome(listOf("jawOpen" to 0.7f, "tongueOut" to 1f))
        assertEquals(0.7f, parcial[25], 0f)
        assertTrue(parcial[1].isNaN())
    }

    @Test
    fun olharPelaIris() {
        val lm = MutableList(478) { Ponto(0.5f, 0.5f, 0f, 1f) }
        // o olho esquerdo da pessoa: o canto de dentro (362) em x = 0,55, o de fora (263) em 0,65, as pálpebras em y 0,40 e 0,44
        lm[362] = Ponto(0.55f, 0.42f, 0f, 1f); lm[263] = Ponto(0.65f, 0.42f, 0f, 1f); lm[386] = Ponto(0.60f, 0.40f, 0f, 1f); lm[374] = Ponto(0.60f, 0.44f, 0f, 1f)
        lm[473] = Ponto(0.6375f, 0.41f, 0f, 1f) // a íris quase no canto de fora, um pouco para cima
        lm[133] = Ponto(0.45f, 0.42f, 0f, 1f); lm[33] = Ponto(0.35f, 0.42f, 0f, 1f); lm[159] = Ponto(0.40f, 0.40f, 0f, 1f); lm[145] = Ponto(0.40f, 0.44f, 0f, 1f)
        lm[468] = Ponto(0.40f, 0.42f, 0f, 1f) // a direita no meio
        val o = OlharIris.de(lm)!!
        assertEquals(0.875f, o[0], 1e-4f)
        assertEquals(0.25f, o[1], 1e-4f)
        assertEquals(0.5f, o[2], 1e-4f)
        assertEquals(0.5f, o[3], 1e-4f)
        // sem as íris (a malha de 468 pontos) não inventa: null (a versão colada devolvia 0, "olhando para a frente")
        assertNull(OlharIris.de(lm.take(468)))
    }

    @Test
    fun maosPeloPulsoNaoPeloRotulo() {
        fun mao(x: Float) = List(21) { Ponto(x, 0.5f + it * 0.001f, 0f, 1f) }
        val esquerdaNaImagem = mao(0.7f) // a mão esquerda da pessoa, que de frente para a câmera traseira fica à direita da imagem
        val direitaNaImagem = mao(0.3f)
        val pulsoE = Ponto(0.69f, 0.5f, 0f, 1f)
        val pulsoD = Ponto(0.31f, 0.5f, 0f, 1f)
        val mundoA = List(21) { Ponto(1f, 0f, 0f, 1f) }
        val mundoB = List(21) { Ponto(2f, 0f, 0f, 1f) }
        // o MediaPipe mandou a direita primeiro (com o rótulo trocado pela imagem não espelhada): o lado sai pelo pulso
        val (e, d) = MaosPeloPulso.separar(listOf(direitaNaImagem, esquerdaNaImagem), listOf(mundoA, mundoB), pulsoE, pulsoD)
        assertEquals(2f, e!![0].x, 0f)
        assertEquals(1f, d!![0].x, 0f)
        // uma mão só: o pulso mais perto
        val (e1, d1) = MaosPeloPulso.separar(listOf(esquerdaNaImagem), listOf(mundoB), pulsoE, pulsoD)
        assertEquals(2f, e1!![0].x, 0f)
        assertNull(d1)
    }

    @Test
    fun relogioPelaTaxaReal() {
        // uma hora depois do par (amostra, hora) do AudioRecord, a 48.000 Hz
        val ref = 1_000L
        val agora = 3_600_000_000_000L
        assertEquals(ref + 3600L * 48000, RelogioAudio.amostra(agora + 5_000_000L, ref, 5_000_000L, 48000))
        // a versão errada (44.100 num gravador de 48.000): 31.320.000 amostras de diferença na hora
        assertEquals(3600L * (48000 - 44100), RelogioAudio.amostra(agora, 0, 0, 48000) - RelogioAudio.amostra(agora, 0, 0, 44100))
        // antes do par: para trás, sem arredondar para cima
        assertEquals(-48L, RelogioAudio.amostra(0, 0, 1_000_000L, 48000))
    }

    @Test
    fun yuvPelaFormulaDoJpeg() {
        // 2x2: um cinza (Y 128, sem cor) e um vermelho puro (Y 76, Cb 85, Cr 255 do JPEG)
        val cinza = Yuv.paraArgb(byteArrayOf(128.toByte(), 128.toByte(), 128.toByte(), 128.toByte()), byteArrayOf(128.toByte()), byteArrayOf(128.toByte()), 2, 2, 2, 1, 1)
        assertEquals(0xFF808080.toInt(), cinza[0])
        val vermelho = Yuv.paraArgb(ByteArray(4) { 76 }, byteArrayOf(85), byteArrayOf(255.toByte()), 2, 2, 2, 1, 1)
        val r = vermelho[3] shr 16 and 0xFF; val g = vermelho[3] shr 8 and 0xFF; val b = vermelho[3] and 0xFF
        assertTrue("r=$r g=$g b=$b", r >= 253 && g <= 2 && b <= 2)
    }

    @Test
    fun psmov3dLittleEndianComVersaoEOAudioAosPedacos() {
        val dir = Files.createTempDirectory("filme").toFile()
        val f = File(dir, "tomada_01.psmov3d")
        val wav = gravarWav(File(dir, "a.wav"), 48000, 150_000) // 3,1 s: maior que um pedaço de 64 KB
        exemplo(f, wav)
        val bytes = f.readBytes()
        // o cabeçalho em little-endian: a versão 1 é 01 00 00 00
        assertEquals("PM3D", String(bytes, 0, 4, Charsets.US_ASCII))
        assertArrayEquals(byteArrayOf(1, 0, 0, 0), bytes.copyOfRange(4, 8))
        // a versão errada (o DataOutputStream do código colado) grava 00 00 00 01: o PC leria a versão 16.777.216
        val errado = ByteArrayOutputStream().also { DataOutputStream(it).writeInt(1) }.toByteArray()
        assertArrayEquals(byteArrayOf(0, 0, 0, 1), errado)
        val t = LerPsmov3d.ler(f)
        assertEquals(48000, t.taxa)
        assertEquals(GravadorPsmov3d.CAMERA_ARCORE, t.modoCamera)
        assertEquals(Feicoes52.NOMES, t.nomes)
        assertEquals(3, t.quadros.size)
        assertEquals(1601L, t.quadros[1].amostra)
        assertEquals(0.4f, t.quadros[1].feicoes!![25], 0f)
        assertNull(t.quadros[2].maoD)
        assertEquals(1.5f, t.quadros[0].camera!![1], 0f)
        // 31/10 (DT-334): os pontos na imagem no fim do quadro (x, y e a visibilidade); o 3º quadro vem sem eles
        assertEquals(GravadorPsmov3d.POR_QUADRO_ANTIGO + 32 * 12, GravadorPsmov3d.POR_QUADRO)
        assertEquals(0.31f, t.quadros[1].imagem!![1].y, 1e-6f)
        assertEquals(0.8f, t.quadros[0].imagem!![31].vis, 0f)
        assertNull(t.quadros[2].imagem)
        assertArrayEquals(wav.readBytes(), t.audio)
        dir.deleteRecursively()
    }

    /**
     * O arquivo de exemplo que o Studio lê no teste dele (tests/Ps2Engine.Tests/Data/filme3d_exemplo.psmov3d): o gravador
     * tem de dar exatamente os mesmos bytes (com GERAR_EXEMPLO=1 o teste grava o arquivo de novo).
     */
    @Test
    fun exemploParaOStudioIgualAoGravador() {
        val dir = Files.createTempDirectory("ex").toFile()
        val f = File(dir, "filme3d_exemplo.psmov3d")
        exemplo(f, gravarWav(File(dir, "a.wav"), 48000, 4800))
        val alvo = File("../../../tests/Ps2Engine.Tests/Data/filme3d_exemplo.psmov3d")
        if (System.getenv("GERAR_EXEMPLO") == "1") f.copyTo(alvo, overwrite = true)
        assertTrue("falta ${alvo.canonicalPath}", alvo.isFile)
        assertArrayEquals(alvo.readBytes(), f.readBytes())
        dir.deleteRecursively()
    }

    private fun gravarWav(f: File, taxa: Int, amostras: Int): File {
        val w = Wav(f, taxa)
        val pcm = ShortArray(amostras) { (kotlin.math.sin(it * 0.05) * 8000).toInt().toShort() }
        w.escrever(pcm, pcm.size)
        w.fechar()
        return f
    }

    /** 3 quadros: o 1º com tudo, o 2º sem a câmera, o 3º sem a mão direita e sem os pontos na imagem. */
    private fun exemplo(f: File, wav: File) {
        val g = GravadorPsmov3d(f, 48000, 30, GravadorPsmov3d.CAMERA_ARCORE, "{\"nome\":\"tomada_01\",\"altura_ator_m\":1.7}")
        val corpo = List(32) { Ponto(it * 0.01f, 1f + it * 0.02f, 0.1f, 0.9f) }
        val mao = List(21) { Ponto(0.001f * it, 0.002f * it, 0f, 1f) }
        val img = List(32) { Ponto(0.5f + it * 0.001f, 0.3f + it * 0.01f, 0f, 0.8f) }
        for (k in 0 until 3) {
            val fe = FloatArray(52) { if (it == Feicoes52.NOMES.indexOf("jawOpen")) 0.2f * (k + 1) else 0f }
            g.quadro(QuadroFilme(k * 1600L + 1, k / 30f, corpo, fe, floatArrayOf(0.5f, 0.5f, 0.4f, 0.6f), mao, if (k == 2) null else mao,
                if (k == 1) null else floatArrayOf(0.1f, 1.5f, -2f, 0f, 0f, 0f, 1f), if (k == 2) null else img))
        }
        g.fechar(wav)
    }
}
