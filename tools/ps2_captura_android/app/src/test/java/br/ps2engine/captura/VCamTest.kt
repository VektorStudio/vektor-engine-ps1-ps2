package br.ps2engine.captura

import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/** Testes do Bloco 3: Câmera Virtual (VCam 60 fps) — origem, trava de eixo, suavização e exportação. */
class VCamTest {
    @Test
    fun zerarOrigemETravasDeEixoFuncionam() {
        val f = FiltroVCam().apply { suavizacao = 0f }
        f.zerarOrigem(1f, 2f, 3f)
        val q0 = f.aplicar(0f, 1f, 2f, 3f, 0f, 0f, 0f, 1f, 50f)
        assertEquals(0f, q0.tx, 1e-4f)
        assertEquals(0f, q0.ty, 1e-4f)
        assertEquals(0f, q0.tz, 1e-4f)

        f.definirTrava(TravaEixoVCam.TRILHO_X)
        val q1 = f.aplicar(0.1f, 2.5f, 9f, -4f, 0f, 0f, 0f, 1f, 50f)
        assertEquals(1.5f, q1.tx, 1e-4f) // X livre
        assertEquals(0f, q1.ty, 1e-4f)   // Y travado
        assertEquals(0f, q1.tz, 1e-4f)   // Z travado

        f.definirTrava(TravaEixoVCam.ESTATICO)
        val q2 = f.aplicar(0.2f, 9f, 9f, 9f, 0f, 0.707f, 0f, 0.707f, 35f)
        assertEquals(1.5f, q2.tx, 1e-4f)
        assertEquals(0f, q2.ty, 1e-4f)
        assertEquals(35f, q2.fovGraus, 1e-4f)
    }

    @Test
    fun suavizacaoEFormatoJsonUdp() {
        val f = FiltroVCam().apply { suavizacao = 0.5f }
        f.aplicar(0f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 50f)
        val q = f.aplicar(0.016f, 2f, 0f, 0f, 0f, 0f, 0f, -1f, 60f) // sinal invertido deve manter mesmo hemisfério
        assertEquals(1.0f, q.tx, 1e-3f)
        assertEquals(1.0f, kotlin.math.abs(q.qw), 1e-3f)

        val udp = JSONObject(String(VCamFormato.pacoteUdp(q), Charsets.UTF_8))
        assertEquals(1, udp.getInt("vcam"))
        assertEquals(7, udp.getJSONArray("cam").length())
        assertEquals(60.0, udp.getDouble("fov"), 0.01)

        val tomada = VCamFormato.jsonTomada("vcam_01", listOf(q), 0.5f, TravaEixoVCam.LIVRE)
        assertEquals("vcam", tomada.getString("tipo"))
        assertEquals(1, tomada.getJSONArray("quadros").length())
        assertTrue(tomada.getJSONArray("colunas").length() == 9)
    }
}
