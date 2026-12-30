package br.ps2engine.captura

import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** Testes do Estúdio Completo, pacote ao vivo expandido e verificação/descoberta de atualizações OTA. */
class EstudioCompletoEAtualizacaoTest {
    @Test
    fun pacoteCompletoMantemCompatibilidadeEAdicionaCamposOpcionais() {
        val pts = List(32) { Ponto(it * 0.01f, 1.0f + it * 0.01f, -0.2f, 0.9f) }
        val basico = JSONObject(String(Previa.pacote(1.5f, pts), Charsets.UTF_8))
        assertEquals(32, basico.getJSONArray("p").length())
        assertFalse(basico.has("me"))
        assertFalse(basico.has("f"))

        val mao = List(21) { Ponto(it * 0.001f, 0.002f, -0.003f, 1f) }
        val feicoes = FloatArray(52) { if (it == 25) 0.75f else 0.0f }
        val olhar = floatArrayOf(0.5f, 0.4f, 0.6f, 0.5f)
        val cam = floatArrayOf(0.1f, 1.2f, -2.0f, 0f, 0f, 0f, 1f)
        val quadril = floatArrayOf(0.1f, 1.2f, -2.0f)
        val bytes = Previa.pacoteCompleto(2.5f, pts, mao, mao, feicoes, olhar, cam, quadril, gravando = true, cameraId = "cam2", timestampMs = 1700000000000L)
        assertTrue("pacote compacto esperado (< 3500 bytes), veio ${bytes.size}", bytes.size < 3500)
        val j = JSONObject(String(bytes, Charsets.UTF_8))
        assertEquals(32, j.getJSONArray("p").length())
        assertEquals(21, j.getJSONArray("me").length())
        assertEquals(21, j.getJSONArray("md").length())
        assertEquals(52, j.getJSONArray("f").length())
        assertEquals(0.75, j.getJSONArray("f").getDouble(25), 0.002)
        assertEquals(4, j.getJSONArray("o").length())
        assertEquals(7, j.getJSONArray("cam").length())
        assertEquals(3, j.getJSONArray("q").length())
        assertTrue(j.getBoolean("grav"))
        assertEquals("cam2", j.getString("id"))
        assertEquals(1700000000000L, j.getLong("ts"))
    }

    @Test
    fun atualizacaoLeJsonDescobertaEComparaVersoes() {
        val json = """{"versionCode":3,"versionName":"1.2","bytes":123456,"sha256":"ABCDEF","arquivo":"/app.apk","notas":"melhorias"}"""
        val info = Atualizacao.lerInfo(json, "http://192.168.0.10:47323/")
        assertNotNull(info)
        assertEquals(3, info!!.versionCode)
        assertEquals("1.2", info.versionName)
        assertEquals("abcdef", info.sha256)
        assertEquals("http://192.168.0.10:47323/app.apk", info.apkUrl)
        assertTrue(Atualizacao.temAtualizacao(2, info))
        assertFalse(Atualizacao.temAtualizacao(3, info))
        assertFalse(Atualizacao.temAtualizacao(4, info))
        assertNull(Atualizacao.lerInfo("lixo", "http://192.168.0.10:47323"))

        assertEquals(47323, Atualizacao.lerRespostaDescoberta("PS2STUDIO_OK 47323 2 1.1"))
        assertNull(Atualizacao.lerRespostaDescoberta("OUTRA_COISA 123"))
    }

    @Test
    fun modoEstudioCompletoTemGuiaEChecklistProprios() {
        assertEquals(ModoApp.ESTUDIO_COMPLETO, ModoApp.doTipo("estudio_completo"))
        val g = Guias.de(ModoApp.ESTUDIO_COMPLETO, null)
        assertTrue(g.passos.size >= 4)
        assertTrue(g.checklist.size >= 4)
        assertTrue(g.manual.isNotEmpty())
        assertEquals("checklist_estudio", Guias.chave(ModoApp.ESTUDIO_COMPLETO, null))
    }
}
