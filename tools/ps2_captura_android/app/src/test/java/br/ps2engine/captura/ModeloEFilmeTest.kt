package br.ps2engine.captura

import org.json.JSONObject
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.file.Files
import kotlin.math.cos
import kotlin.math.sin

/** O item 57: a tela de escolha (os dois modos e os seus guias), a cobertura do jeito 1, o registro das fotos e o manifesto. */
class ModeloEFilmeTest {
    @Test
    fun cadaModoTemPassoAPassoChecklistEManualProprios() {
        val volta = Guias.de(ModoApp.MODELO_3D, Jeito.VOLTA)
        val tripe = Guias.de(ModoApp.MODELO_3D, Jeito.TRIPE)
        val filme = Guias.de(ModoApp.FILME_3D, null)
        for (g in listOf(volta, tripe, filme)) {
            assertTrue(g.passos.size >= 4)
            assertTrue(g.checklist.size >= 5)
            assertTrue(g.manual.isNotEmpty())
        }
        // os três são diferentes entre si, e o do tripé continua o checklist de antes
        assertEquals(3, setOf(volta.checklist, tripe.checklist, filme.checklist).size)
        assertEquals(CHECKLIST, tripe.checklist)
        // cada um guardado à parte no celular
        assertEquals(3, setOf(Guias.chave(ModoApp.MODELO_3D, Jeito.VOLTA), Guias.chave(ModoApp.MODELO_3D, Jeito.TRIPE), Guias.chave(ModoApp.FILME_3D, null)).size)
        // a fala lê os passos em ordem
        val fala = filme.fala("Filme 3D")
        assertTrue(fala.startsWith("Filme 3D. Passo 1: Quem filma"))
        assertTrue(fala.indexOf("Passo 2") < fala.indexOf("Passo 3"))
        // o Filme 3D diz que o único efeito da linha do tempo é o flash
        assertTrue(filme.manual.any { "só o flash" in it })
        assertEquals(ModoApp.FILME_3D, ModoApp.doTipo("filme3d"))
        assertEquals(ModoApp.MODELO_3D, ModoApp.doTipo(null))
        assertEquals(Jeito.VOLTA, Jeito.doCodigo("volta"))
        assertNull(Jeito.doCodigo("x"))
    }

    private fun naPosicao(c: Cobertura, graus: Double, raio: Float = 1.6f, y: Float = 1.2f): Pair<FloatArray, FloatArray> {
        val a = Math.toRadians(graus)
        val pos = floatArrayOf((raio * sin(a)).toFloat(), y, (raio * cos(a)).toFloat())
        // olhando para o centro
        return pos to floatArrayOf(-pos[0] / raio, 0f, -pos[2] / raio)
    }

    @Test
    fun coberturaFotografaCadaFatiaUmaVezEMudaDeAltura() {
        val c = Cobertura(setores = 36, minimoPorFaixa = 33)
        c.marcarCentro(0f, 0f)
        var t = 0f
        var fotos = 0
        val falas = mutableListOf<String>()
        for ((faixa, y) in listOf(AlturaVolta.MEDIA to 1.2f, AlturaVolta.BAIXA to 0.5f, AlturaVolta.ALTA to 1.8f)) {
            assertEquals(faixa, c.faixaAtual)
            // uma volta inteira, um passo de 5°: cada fatia de 10° entra uma vez só
            for (k in 0 until 72) {
                t += 0.5f
                val (p, o) = naPosicao(c, k * 5.0, y = y)
                val av = c.avaliarPose(p, o, true, 200f, t)
                if (av.foto) {
                    fotos++
                    c.marcar(av.faixa!!, av.setor, t)?.let { falas += it }
                }
                if (c.faixaAtual != faixa) break
            }
        }
        assertTrue(c.terminou)
        assertEquals(99, fotos)
        assertEquals(100, c.porcentagem())
        assertTrue(falas[0].startsWith("Volta peito completa. Agora a volta de baixo"))
        assertTrue(falas.last().startsWith("Pronto: as três voltas"))
    }

    @Test
    fun coberturaRecusaComOMotivo() {
        val c = Cobertura()
        c.marcarCentro(0f, 0f)
        val (p, o) = naPosicao(c, 0.0)
        assertEquals("Mexa o celular devagar até ele achar o chão e as paredes.", c.avaliarPose(p, o, false, 200f, 1f).aviso)
        assertEquals("Afaste-se um pouco da pessoa.", c.avaliarPose(floatArrayOf(0f, 1.2f, 0.6f), o, true, 200f, 1f).aviso)
        assertEquals("Chegue mais perto da pessoa.", c.avaliarPose(floatArrayOf(0f, 1.2f, 3.2f), o, true, 200f, 1f).aviso)
        // apontando 45° para o lado
        assertEquals("Aponte para a pessoa: ela tem de ficar no meio da tela.", c.avaliarPose(p, floatArrayOf(-0.707f, 0f, -0.707f), true, 200f, 1f).aviso)
        assertEquals("Mais devagar: a foto sai tremida.", c.avaliarPose(p, o, true, 10f, 1f).aviso)
        val ok = c.avaliarPose(p, o, true, 200f, 1f)
        assertTrue(ok.foto)
        c.marcar(ok.faixa!!, ok.setor, 1f)
        // a mesma fatia não entra de novo
        assertFalse(c.avaliarPose(p, o, true, 200f, 2f).foto)
        // na volta do peito, o celular baixo demais pede para subir
        val (p2, o2) = naPosicao(c, 40.0, y = 0.6f)
        assertEquals("O celular na altura do peito.", c.avaliarPose(p2, o2, true, 200f, 3f).aviso)
        // o pedido: a fatia vazia mais perto está à direita (o ângulo crescendo)
        assertEquals("Continue andando devagar para a direita. Faltam 32 fotos na volta peito.", c.pedido(5f))
    }

    @Test
    fun coberturaPelaBussolaSemArCore() {
        val c = Cobertura(setores = 12, minimoPorFaixa = 12, intervaloMin = 0f)
        var n = 0
        // três voltas (as 3 alturas), uma foto a cada 10°: só a 1ª de cada fatia de 30° entra
        for (k in 0 until 108) {
            val av = c.avaliarAngulo(100f + (k % 36) * 10f, 200f, k.toFloat())
            if (av.faixa != null) assertEquals((k % 36) * 10f, av.angulo, 1e-3f) // o ângulo exato desde a 1ª foto
            if (av.foto) {
                c.marcar(av.faixa!!, av.setor, k.toFloat())
                n++
            }
        }
        assertEquals(36, n)
        assertTrue(c.terminou)
    }

    @Test
    fun registroDasFotosNoFormatoDoPc() {
        val d = Files.createTempDirectory("volta").toFile()
        val r = RegistroFotos(d)
        r.lente = floatArrayOf(1400f, 1401f, 960f, 540f)
        r.tamanho = intArrayOf(1920, 1080)
        r.tamanhoProf = intArrayOf(160, 90)
        r.centro = floatArrayOf(0.1f, 0.9f, -1.5f)
        r.chaoY = -1.2f
        r.cameraAr = "normal"
        r.travas = false
        r.adicionar(0, AlturaVolta.MEDIA, 0, 0.5f, 150f, floatArrayOf(0f, 0f, 0f, 0f, 0f, 0f, 1f), true)
        r.adicionar(1, AlturaVolta.BAIXA, 3, 9f, 140f, floatArrayOf(1f, -0.6f, -1.4f, 0f, 0.38f, 0f, 0.92f), false, angulo = 37.5f)
        r.gravar()
        val j = JSONObject(File(d, "fotogrametria/poses.json").readText())
        assertEquals("volta", j.getString("jeito"))
        assertTrue(j.getBoolean("arcore"))
        val k = j.getJSONObject("intrinsecos")
        assertEquals(1400.0, k.getDouble("fx"), 1e-3)
        assertEquals(1080, k.getInt("altura"))
        assertEquals(-1.2, j.getDouble("chao_y"), 1e-6)
        assertEquals("normal", j.getString("camera_ar"))
        assertFalse(j.getBoolean("travas"))
        val f = j.getJSONArray("fotos")
        assertEquals(2, f.length())
        assertEquals("fotogrametria/fotos/f_000.jpg", f.getJSONObject(0).getString("arquivo"))
        assertEquals("fotogrametria/prof/f_000.d16", f.getJSONObject(0).getString("profundidade"))
        assertFalse(f.getJSONObject(1).has("profundidade"))
        assertEquals(1, f.getJSONObject(1).getInt("faixa"))
        assertEquals(7, f.getJSONObject(1).getJSONArray("pose").length())
        assertEquals(37.5, f.getJSONObject(1).getDouble("angulo"), 1e-6)
        assertFalse(f.getJSONObject(0).has("angulo"))
        assertTrue(r.foto(3).path.endsWith("f_003.jpg"))
    }

    @Test
    fun d16IgualAoDoPc() {
        // os mesmos bytes do teste do PC (tools/verify/tests/test_captura_fotogrametria.py, D16_OURO)
        val ouro = byteArrayOf(0x44, 0x31, 0x36, 0x00, 2, 0, 0, 0, 1, 0, 0, 0, 0xe8.toByte(), 0x03, 0, 0)
        assertArrayEquals(ouro, D16.bytes(2, 1, shortArrayOf(1000, 0)))
        val (w, h, mm) = D16.ler(ouro)
        assertEquals(2, w)
        assertEquals(1, h)
        assertEquals(1000, mm[0].toInt())
        // a imagem DEPTH16 do ARCore: o passo da linha maior que a largura e os 3 bits de confiança em cima saem
        val b = ByteBuffer.allocate(2 * 8).order(ByteOrder.LITTLE_ENDIAN)
        b.putShort(0, (0xE000 or 1234).toShort())
        b.putShort(8, 2500)
        val lido = D16.deArcore(b, 2, 2, 8)
        assertEquals(1234, lido[0].toInt())
        assertEquals(2500, lido[2].toInt())
    }

    @Test
    fun travasCompensamOIsoDentroDaFaixa() {
        // o automático a 1/60 s e ISO 100: a 1/250 s pede ~4x o ISO
        assertEquals(416, Travas.iso(16_666_666L, 100, 50, 3200))
        assertEquals(3200, Travas.iso(100_000_000L, 800, 50, 3200)) // escuro: preso no máximo do sensor
        assertEquals(200, Travas.iso(0L, 0, 50, 3200))               // sem medida: o padrão
    }

    @Test
    fun nitidezDoPlanoY() {
        val w = 320
        val h = 240
        val liso = ByteArray(w * h) { 100 }
        val xadrez = ByteArray(w * h) { i -> (if (((i % w) / 2 + (i / w) / 2) % 2 == 0) 20 else 230).toByte() }
        assertEquals(0f, NitidezY.de(liso, w, h, w), 1e-3f)
        assertTrue(NitidezY.de(xadrez, w, h, w) > 1000f)
    }

    @Test
    fun manifestoLevaOTipoEOJeito() {
        val d = Files.createTempDirectory("man").toFile()
        File(d, "a.txt").writeText("x")
        val tripe = Manifesto.montar(d, 1, false, "A52s")
        assertEquals("modelo3d", tripe.getString("tipo"))
        assertEquals("tripe", tripe.getString("jeito"))
        val volta = Manifesto.montar(d, Manifesto.MODO_VOLTA, false, "A52s", esqueleto = "")
        assertEquals("modelo3d", volta.getString("tipo"))
        assertEquals("volta", volta.getString("jeito"))
        val filme = Manifesto.montar(d, Manifesto.MODO_FILME3D, false, "A52s", esqueleto = "")
        assertEquals("filme3d", filme.getString("tipo"))
        assertFalse(filme.has("jeito"))
        assertNotNull(filme.getJSONArray("arquivos"))
    }

    @Test
    fun giroTemMaisVistas() {
        // item 57: 6 s por quarto de volta (24 s a volta inteira) para a fotogrametria do tripé ter mais quadros
        assertEquals(24f, listOf(Etapa.ROTACAO_FRENTE, Etapa.ROTACAO_PERFIL_DIR, Etapa.ROTACAO_COSTAS, Etapa.ROTACAO_PERFIL_ESQ).sumOf { it.gravarSegundos.toDouble() }.toFloat(), 1e-6f)
    }
}
