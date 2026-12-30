package br.ps2engine.captura

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.nio.file.Files

/** A lógica do app sem o Android (o gate do app: gradlew testDebugUnitTest). */
class NucleoTest {
    private val bom = Medidas(0.78f, true, 140f, 300f, 0.95f, 0.002f, 0.3f, 2.3f, false)

    @Test
    fun mediaPipeVira32Pontos() {
        val mp = MutableList(33) { Ponto(it.toFloat(), 2f * it, 0f, 0.9f) }
        mp[23] = Ponto(-0.1f, 1f, 0f, 0.8f)
        mp[24] = Ponto(0.1f, 1f, 0f, 0.95f)
        mp[11] = Ponto(-0.2f, 1.6f, 0f, 0.9f)
        mp[12] = Ponto(0.2f, 1.6f, 0f, 0.9f)
        val e = Esqueleto32.deMediaPipe(mp)
        assertEquals(32, e.size)
        assertEquals(Ponto(0f, 1f, 0f, 0.8f), e[0])
        assertEquals(1.2f, e[1].y, 1e-4f)
        assertEquals(1.6f, e[3].y, 1e-4f)
        assertEquals(mp[0], e[27])
        assertEquals(32, Esqueleto32.PAI.size)
    }

    @Test
    fun skel32IdaEVolta() {
        val q = List(5) { f -> f / 30f to List(32) { Ponto(it * 0.1f, f.toFloat(), -it * 0.01f, 0.5f) } }
        val d = Skel32.gravar(30, q)
        assertEquals(Skel32.CABECALHO + 5 * Skel32.POR_QUADRO, d.size)
        val (fps, lidos) = Skel32.ler(d)
        assertEquals(30, fps)
        assertEquals(q, lidos)
    }

    @Test
    fun gateReprovaPeloPrimeiroMotivo() {
        assertTrue(QualidadeGate.avaliar(bom, Limites()).ok)
        assertEquals("Há um objeto perto de você. Tire do enquadramento.", QualidadeGate.avaliar(bom.copy(objetoPerto = true), Limites()).motivo)
        assertEquals("Chegue mais perto.", QualidadeGate.avaliar(bom.copy(distanciaMetros = 2.8f), Limites()).motivo)
        assertEquals("Está escuro. Acenda mais uma luz.", QualidadeGate.avaliar(bom.copy(brilhoMedio = 60f), Limites()).motivo)
        assertFalse(QualidadeGate.avaliar(bom.copy(confiancaMinima = 0.7f), Limites()).ok)
        assertFalse(QualidadeGate.avaliar(bom.copy(inclinacaoGraus = 2f), Limites()).ok)
        // o rosto: perto e sem a regra do corpo inteiro
        assertTrue(QualidadeGate.avaliar(bom.copy(distanciaMetros = 0.65f, cabecaEPesNoQuadro = false, alturaCorpo = 1f), Limites.ROSTO).ok)
    }

    @Test
    fun estabilidadePedeUmSegundoEMeioSeguidos() {
        val e = Estabilidade()
        assertFalse(e.quadro(0f, true))
        assertFalse(e.quadro(1.0f, true))
        assertFalse(e.quadro(1.2f, false)) // reprovou: zera
        assertFalse(e.quadro(1.3f, true))
        assertFalse(e.quadro(2.7f, true))
        assertTrue(e.quadro(2.8f, true))
    }

    @Test
    fun roteiroPassaPelasDezEtapas() {
        val r = Roteiro()
        assertTrue(r.comecar().first() is Acao.Falar)
        r.comandoAvancar() // o ambiente escaneado
        assertEquals(Etapa.CALIBRACAO_T_POSE, r.etapa)
        var t = 0f
        val acoes = mutableListOf<Acao>()
        // as etapas com gating: aprovado sempre, a 15 quadros por segundo
        while (r.etapa.limites != null && t < 200f) {
            val m = when (r.etapa) {
                Etapa.CLOSE_FACIAL -> bom.copy(distanciaMetros = 0.65f, cabecaEPesNoQuadro = false, alturaCorpo = 1f)
                Etapa.MOVIMENTOS_ANIMACAO -> bom.copy(distanciaMetros = 2.45f)
                else -> bom
            }
            acoes += r.quadro(t, m)
            t += 1f / 15f
        }
        assertEquals(Etapa.PROMPT_VOZ_ASSETS, r.etapa)
        // o metrônomo a 60 BPM: uma batida por segundo de giro (4 etapas de 6 s desde o item 57: nos segundos 0 a 5)
        assertEquals(4 * 6, acoes.count { it is Acao.Tocar && it.som == Som.METRONOMO })
        // as 4 fotos do close, cada uma com a fala da expressão
        assertEquals(EXPRESSOES.map { it.first }, acoes.filterIsInstance<Acao.Foto>().map { it.expressao })
        assertTrue(acoes.contains(Acao.Falar("Agora um sorriso largo.")))
        // os 3 gestos com as marcas dos clipes (o parado e o andar em laço, a saudação a 70%)
        val clipes = acoes.filterIsInstance<Acao.Clipe>()
        assertEquals(listOf("parado", "andar", "acenar"), clipes.map { it.nome })
        assertEquals(3f, clipes[0].fim - clipes[0].inicio, 0.1f)
        assertEquals(4f, clipes[1].fim - clipes[1].inicio, 0.1f)
        assertEquals(0.7f, clipes[2].velocidade, 1e-6f)
        assertFalse(clipes[2].laco)
        assertTrue(acoes.contains(Acao.Tocar(Som.ESCUTA_IA)))
        assertEquals(7, acoes.count { it is Acao.Concluir }) // da T-pose aos gestos
        r.comandoAvancar() // "encerrar sessão"
        assertEquals(Etapa.EMPACOTAMENTO_E_ENVIO, r.etapa)
    }

    @Test
    fun reprovarDuranteAGravacaoPausaComOTomGrave() {
        val r = Roteiro()
        r.comandoAvancar()
        var t = 0f
        repeat(30) { r.quadro(t, bom); t += 1f / 15f } // aprovado: gravando
        val a = r.quadro(t, bom.copy(brilhoMedio = 40f))
        assertTrue(a.contains(Acao.Tocar(Som.ALERTA_GRAVE)))
        assertTrue(a.any { it is Acao.Pausar })
        assertEquals(Etapa.CALIBRACAO_T_POSE, r.etapa)
    }

    @Test
    fun osSonsTemOsTonsDoManual() {
        val ap = Sons.gerar(Som.APROVADO)
        assertEquals(880.0, Sons.frequencia(ap, 200, 1500), 25.0)
        val grave = Sons.gerar(Som.ALERTA_GRAVE)
        assertEquals(0.8, grave.size.toDouble() / Sons.TAXA, 0.01)
        assertEquals(220.0, Sons.frequencia(grave, 1000, grave.size - 1000), 6.0)
        // o acorde da escuta sobe: dó, mi, sol
        val ac = Sons.gerar(Som.ESCUTA_IA)
        val q = (0.15 * Sons.TAXA).toInt()
        val f1 = Sons.frequencia(ac, 200, q - 200)
        val f2 = Sons.frequencia(ac, q + 200, 2 * q - 200)
        val f3 = Sons.frequencia(ac, 2 * q + 200, ac.size - 200)
        assertTrue(f1 < f2 && f2 < f3)
        assertEquals(523.25, f1, 15.0)
    }

    @Test
    fun manifestoComOSha256DeCadaArquivo() {
        val dir = Files.createTempDirectory("sessao").toFile()
        File(dir, "videos").mkdirs()
        File(dir, "videos/frente.mp4").writeBytes(ByteArray(1000) { it.toByte() })
        File(dir, "skeleton_32joints.skel32").writeText("abc")
        val m = Manifesto.montar(dir, 1, true, "teste")
        val a = m.getJSONArray("arquivos")
        assertEquals(2, a.length())
        assertEquals("skeleton_32joints.skel32", a.getJSONObject(0).getString("caminho"))
        assertEquals("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", a.getJSONObject(0).getString("sha256")) // SHA-256("abc")
        assertEquals("videos/frente.mp4", a.getJSONObject(1).getString("caminho"))
        assertTrue(m.getBoolean("Ignore_Audio_Gear"))
        assertEquals(6, Manifesto.codigo().length)
        dir.deleteRecursively()
    }

    @Test
    fun modeloDaPoseETaxaDaAnalise() {
        // DT-137: o lite só quando o arquivo está nos assets
        assertEquals(Analise.POSE_FULL, Analise.modeloPose(listOf("pose_landmarker_full.task", "selfie_segmenter.tflite")))
        assertEquals(Analise.POSE_LITE, Analise.modeloPose(listOf("pose_landmarker_full.task", "pose_landmarker_lite.task")))
        // 15 quadros por segundo durante 2 s: a 1ª medida dá 15
        val taxa = Taxa(2f)
        val medidas = (0..40).mapNotNull { taxa.quadro(10f + it / 15f) }
        assertEquals(1, medidas.size)
        assertEquals(15f, medidas[0], 0.01f)
    }
}
