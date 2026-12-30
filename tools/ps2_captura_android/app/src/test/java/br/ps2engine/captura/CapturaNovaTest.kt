package br.ps2engine.captura

import org.json.JSONArray
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.file.Files

/** Os itens de 17/10 (36h a 36l, 39b a 39i): os gestos, a lente e os braços, as máscaras, o diretor por voz, a sessão. */
class CapturaNovaTest {
    private val bom = Medidas(0.78f, true, 140f, 300f, 0.95f, 0.002f, 0.3f, 2.3f, false)

    private fun hex(b: ByteArray) = b.joinToString("") { "%02x".format(it) }

    @Test
    fun pausaNoGestoRecomecaOGesto() {
        val r = Roteiro()
        r.comandoAvancar()
        var t = 0f
        while (r.etapa != Etapa.MOVIMENTOS_ANIMACAO) {
            val m = if (r.etapa == Etapa.CLOSE_FACIAL) bom.copy(distanciaMetros = 0.65f, cabecaEPesNoQuadro = false, alturaCorpo = 1f) else bom
            r.quadro(t, m)
            t += 1f / 15f
        }
        val g = bom.copy(distanciaMetros = 2.45f)
        val acoes = mutableListOf<Acao>()
        repeat(15 * 6) { acoes += r.quadro(t, g); t += 1f / 15f } // 1,5 s de espera + 4,5 s: o parado acabou, o andar começou
        acoes += r.quadro(t, g.copy(brilhoMedio = 30f)) // reprovou no meio do andar
        t += 1f / 15f
        repeat(15 * 10) { acoes += r.quadro(t, g); t += 1f / 15f }
        val clipes = acoes.filterIsInstance<Acao.Clipe>()
        assertEquals(listOf("parado", "andar", "acenar"), clipes.map { it.nome })
        assertEquals(4f, clipes[1].fim - clipes[1].inicio, 0.15f) // o andar gravado inteiro depois da pausa
    }

    @Test
    fun gateDaTPoseConfereBracosEAlturaDaLente() {
        val t = bom.copy(alturaCameraMetros = 1.2f, bracoGraus = 90f)
        assertTrue(QualidadeGate.avaliar(t, Limites.T_POSE).ok)
        assertEquals("O celular está baixo. Suba o tripé até a altura do peito.", QualidadeGate.avaliar(t.copy(alturaCameraMetros = 0.9f), Limites.T_POSE).motivo)
        assertEquals("Abra mais os braços.", QualidadeGate.avaliar(t.copy(bracoGraus = 40f), Limites.T_POSE).motivo)
        assertEquals("Baixe um pouco os braços.", QualidadeGate.avaliar(t.copy(bracoGraus = 60f), Limites.GIRO).motivo)
        assertTrue(QualidadeGate.avaliar(t.copy(bracoGraus = 40f), Limites.GIRO).ok)
    }

    @Test
    fun alturaDaLenteEAnguloDosBracos() {
        // a pessoa de 1,75 m ocupa 500 px; os pés 180 px abaixo do meio da imagem: a lente a 1,75 × 180 / 500 = 0,63 m
        assertEquals(0.63f, Medidor.alturaCamera(1.75f, 500f, 320f, 500f), 1e-4f)
        val p = MutableList(32) { Ponto(0f, 0f, 0f, 1f) }
        p[3] = Ponto(0f, 1.4f, 0f, 1f)
        p[0] = Ponto(0f, 0.9f, 0f, 1f)
        val a = Math.toRadians(40.0)
        p[5] = Ponto(0.2f, 1.4f, 0f, 1f)
        p[6] = Ponto(0.2f + 0.3f * kotlin.math.sin(a).toFloat(), 1.4f - 0.3f * kotlin.math.cos(a).toFloat(), 0f, 1f)
        p[12] = Ponto(-0.2f, 1.4f, 0f, 1f)
        p[13] = Ponto(-0.5f, 1.4f, 0f, 1f) // o direito em T (90°)
        assertEquals(65f, Medidor.bracoGraus(p), 0.1f)
    }

    @Test
    fun mascaraTemOsMesmosBytesDoPc() {
        // os mesmos bytes do teste do PC (tools/verify/tests/test_captura_pc.py): 4x2, t = 0,5, a pessoa nos pixels 1, 2 e 5
        val m = BooleanArray(8).also { it[1] = true; it[2] = true; it[5] = true }
        val ouro = "4d534b31" + "04000000" + "02000000" + "01000000" + "0000003f" + "05000000" + "01000000" + "02000000" + "02000000" + "01000000" + "02000000"
        assertEquals(ouro, hex(Mascara.bytes(4, 2, listOf(0.5f to m))))
        assertEquals(listOf(0, 9), Mascara.trechos(BooleanArray(9) { true }).toList())
        val f = Files.createTempFile("m", ".msk").toFile()
        val g = GravadorMsk(f, 4, 2)
        g.quadro(0.5f, m)
        g.fechar()
        assertEquals(ouro, hex(f.readBytes()))
        f.delete()
    }

    @Test
    fun numerosPorExtenso() {
        assertEquals("ia gere 400 poligonos", DiretorVoz.algarismos("IA, gere quatrocentos polígonos"))
        assertEquals("110 bpm loop de 45 segundos", DiretorVoz.algarismos("cento e dez BPM, loop de quarenta e cinco segundos"))
        assertEquals("de uma espada com 2500 faces", DiretorVoz.algarismos("de uma espada com dois mil e quinhentos faces"))
        assertEquals("21", DiretorVoz.algarismos("vinte e um"))
        // o jeito do Whisper (achado no teste com o Whisper small do PC): algarismos com "e" e o "x" colado
        assertEquals("em 256 x 256 aplicada", DiretorVoz.algarismos("em 250 e 6x250 e 6 aplicada"))
        assertEquals(256, DiretorVoz.pedidos("IA gere textura de armadura em 250 e 6x250 e 6 aplicada sobre o meu tronco")[0].numeros["lado"])
    }

    @Test
    fun diretorPorVozMontaOAiManifest() {
        val m = DiretorVoz.manifesto(listOf(
            "IA, gere asset 3D de uma espada medieval low-poly com quatrocentos polígonos e acoplamento no nó quinze",
            "IA, gere música tema de suspense industrial em cento e dez BPM, loop de quarenta e cinco segundos",
            "IA, gere som de passos metálicos e som de impacto grave",
            "IA, gere textura de armadura desgastada em 256 por 256 aplicada sobre o meu tronco",
            "encerrar sessão e compilar pacote",
        ))
        assertTrue(m.getBoolean("encerrar"))
        val p = m.getJSONArray("pedidos")
        assertEquals(5, p.length())
        val obj = p.getJSONObject(0)
        assertEquals("objeto3d", obj.getString("tipo"))
        assertEquals(400, obj.getInt("poligonos"))
        assertEquals(15, obj.getInt("no"))
        assertTrue(obj.getString("descricao"), obj.getString("descricao").startsWith("espada medieval"))
        val mus = p.getJSONObject(1)
        assertEquals("musica", mus.getString("tipo"))
        assertEquals(110, mus.getInt("bpm"))
        assertEquals(45, mus.getInt("segundos"))
        assertEquals("som", p.getJSONObject(2).getString("tipo"))
        assertEquals("passos metalicos", p.getJSONObject(2).getString("descricao"))
        assertEquals("impacto grave", p.getJSONObject(3).getString("descricao"))
        val tex = p.getJSONObject(4)
        assertEquals("textura", tex.getString("tipo"))
        assertEquals(256, tex.getInt("lado"))
        assertEquals("tronco", tex.getString("parte"))
        assertEquals(2, tex.getInt("no"))
    }

    @Test
    fun sessaoGravaTemposClipesESkel32DaImagem() {
        val raiz = Files.createTempDirectory("raiz").toFile()
        val s = Sessao(raiz)
        s.analiseLargura = 4
        s.analiseAltura = 2
        s.focalPx = 554f
        s.comecarVideo(Etapa.ROTACAO_FRENTE, 10f)
        val pts = List(32) { Ponto(it * 0.01f, 0f, 0f, 1f) }
        s.quadro(10.1f, pts, pts, BooleanArray(8) { it > 3 })
        s.quadro(10.2f, pts, pts, BooleanArray(8))
        s.comecarVideo(Etapa.ROTACAO_FRENTE, 11f) // gravada de novo depois de uma pausa: a entrada antiga sai
        s.quadro(11.1f, pts, pts, BooleanArray(8))
        s.terminarVideo(12f)
        s.fotoTirada(0, "neutro", 13f, 4000, 3000)
        s.clipe(Acao.Clipe("andar", 20f, 24f, true, 1f))
        s.texto("IA, gere som de trovão")
        s.fechar()
        val tempos = JSONObject(File(s.pasta, "tempos.json").readText())
        assertEquals(554.0, tempos.getJSONObject("analise").getDouble("focal_px"), 1e-6)
        val v = tempos.getJSONArray("videos")
        assertEquals(1, v.length())
        assertEquals(11.0, v.getJSONObject(0).getDouble("inicio"), 1e-6)
        assertEquals(12.0, v.getJSONObject(0).getDouble("fim"), 1e-6)
        assertEquals("mascaras/rotacao_frente.msk", v.getJSONObject(0).getString("mascaras"))
        assertEquals("neutro", tempos.getJSONArray("fotos").getJSONObject(0).getString("expressao"))
        assertEquals("andar", JSONArray(File(s.pasta, "clipes.json").readText()).getJSONObject(0).getString("nome"))
        assertEquals(3, Skel32.ler(File(s.pasta, "skeleton_imagem.skel32").readBytes()).second.size)
        val msk = File(s.pasta, "mascaras/rotacao_frente.msk").readBytes()
        assertEquals(1, ByteBuffer.wrap(msk, 12, 4).order(ByteOrder.LITTLE_ENDIAN).int) // só o quadro da 2ª gravação
        assertEquals("som", JSONObject(File(s.pasta, "ai_manifest.json").readText()).getJSONArray("pedidos").getJSONObject(0).getString("tipo"))
        val man = Manifesto.montar(s.pasta, 1, true, "teste", debugGrade = true, gradeRosto = true, alturaPessoa = 1.62f)
        assertTrue(man.getBoolean("Debug_Wireframe_Skin"))
        assertEquals(1.62, man.getDouble("altura_pessoa"), 1e-6)
        raiz.deleteRecursively()
    }

    @Test
    fun pacoteDaPreviaAoVivo() {
        val j = JSONObject(String(Previa.pacote(1.5f, List(32) { Ponto(it.toFloat(), 0f, 0f, 1f) }), Charsets.UTF_8))
        assertEquals(1.5, j.getDouble("t"), 1e-6)
        assertEquals(32, j.getJSONArray("p").length())
        assertEquals(31.0, j.getJSONArray("p").getJSONArray(31).getDouble(0), 1e-6)
    }

    @Test
    fun checklistTemOsSeteItensDoManual() {
        assertEquals(7, CHECKLIST.size)
        assertTrue(CHECKLIST[2].contains("1,15 m e 1,25 m"))
    }
}
