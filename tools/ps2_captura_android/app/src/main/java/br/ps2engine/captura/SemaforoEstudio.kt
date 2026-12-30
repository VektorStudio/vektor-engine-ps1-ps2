package br.ps2engine.captura

import org.json.JSONObject

/** Nível do semáforo de qualidade ao vivo do Estúdio Completo. */
enum class NivelSemaforo(val icone: String, val titulo: String) {
    VERDE("🟢", "PRONTO"),
    AMARELO("🟡", "ATENÇÃO"),
    VERMELHO("🔴", "AJUSTAR"),
}

/** Diagnóstico de qualidade de um quadro de análise. */
data class StatusQualidade(
    val nivel: NivelSemaforo,
    val mensagem: String,
    val brilho: Float,
    val nitidez: Float,
    val cabecaEPes: Boolean,
    val confianca: Float,
    val bracoGraus: Float,
)

/** Referência capturada na calibração rápida de T-Pose (salva no JSON `TOMA` das próximas tomadas `.psmov3d`). */
data class ResultadoCalibracao(
    val bracoGraus: Float,
    val larguraBracosM: Float,
    val alturaCorpoImagem: Float,
    val chaoYRelativo: Float,
    val brilhoBase: Float,
) {
    fun paraJson(): JSONObject = JSONObject()
        .put("braco_graus", bracoGraus.toDouble())
        .put("largura_bracos_m", larguraBracosM.toDouble())
        .put("altura_corpo_img", alturaCorpoImagem.toDouble())
        .put("chao_y_rel", chaoYRelativo.toDouble())
        .put("brilho_base", brilhoBase.toDouble())
}

/**
 * Semáforo contínuo de qualidade do Estúdio Completo (reaproveita os critérios de [QualidadeGate] e [Medidor],
 * mas sem travar a gravação: só orienta o ator/diretor antes e durante a tomada).
 */
object SemaforoEstudio {
    fun cabecaEPesVisiveis(img32: List<Ponto>): Boolean {
        if (img32.size != Esqueleto32.PONTOS) return false
        val ys = img32.map { it.y }
        val topo = ys.min()
        val base = ys.max()
        // No Esqueleto32: 26 = cabeça, 20/21 = pé esquerdo, 24/25 = pé direito
        val visCabeca = img32[26].vis
        val visPes = minOf(maxOf(img32[20].vis, img32[21].vis), maxOf(img32[24].vis, img32[25].vis))
        return topo > 0.01f && base < 0.99f && visCabeca > 0.5f && visPes > 0.5f
    }

    fun avaliar(img32: List<Ponto>, mundo: List<Ponto>?, brilho: Float, nitidez: Float): StatusQualidade {
        if (mundo == null || mundo.size != Esqueleto32.PONTOS || img32.size != Esqueleto32.PONTOS) {
            return StatusQualidade(NivelSemaforo.VERMELHO, "Corpo fora do quadro", brilho, nitidez, false, 0f, Float.NaN)
        }
        val cabPes = cabecaEPesVisiveis(img32)
        val confMedia = img32.take(27).map { it.vis }.average().toFloat()
        val braco = Medidor.bracoGraus(mundo)

        return when {
            brilho < 55f -> StatusQualidade(NivelSemaforo.VERMELHO, "Muito escuro — acenda mais luz", brilho, nitidez, cabPes, confMedia, braco)
            brilho > 235f -> StatusQualidade(NivelSemaforo.VERMELHO, "Estourado — reduza a luz direta", brilho, nitidez, cabPes, confMedia, braco)
            nitidez < 35f -> StatusQualidade(NivelSemaforo.VERMELHO, "Imagem muito tremida / sem foco", brilho, nitidez, cabPes, confMedia, braco)
            !cabPes -> StatusQualidade(NivelSemaforo.AMARELO, "Afaste para caber cabeça e pés", brilho, nitidez, false, confMedia, braco)
            confMedia < 0.65f -> StatusQualidade(NivelSemaforo.AMARELO, "Baixa confiança nos pontos", brilho, nitidez, true, confMedia, braco)
            brilho < 85f -> StatusQualidade(NivelSemaforo.AMARELO, "Pouca luz — pode gerar ruído", brilho, nitidez, true, confMedia, braco)
            brilho > 200f -> StatusQualidade(NivelSemaforo.AMARELO, "Luz um pouco forte", brilho, nitidez, true, confMedia, braco)
            nitidez < 90f -> StatusQualidade(NivelSemaforo.AMARELO, "Foco suave — estabilize a câmera", brilho, nitidez, true, confMedia, braco)
            else -> StatusQualidade(NivelSemaforo.VERDE, "Enquadramento, luz e foco ótimos", brilho, nitidez, true, confMedia, braco)
        }
    }
}

/**
 * Calibração rápida de T-Pose (2 s seguidos de braços abertos em 65°..115° e corpo inteiro visível).
 * Grava uma referência estável da envergadura, altura na imagem e chão relativo para o pós-processamento no PC.
 */
class CalibracaoTPose(private val segundosAlvo: Float = 2.0f) {
    private val estabilidade = Estabilidade(segundosAlvo)
    private var inicioSeg = -1f
    private var amostras = 0
    private var somaBraco = 0f
    private var somaEnvergadura = 0f
    private var somaAlturaImg = 0f
    private var somaChaoY = 0f
    private var somaBrilho = 0f

    var ativa: Boolean = false
        private set

    var resultado: ResultadoCalibracao? = null
        private set

    fun iniciar() {
        ativa = true
        resultado = null
        estabilidade.reiniciar()
        inicioSeg = -1f
        limparAcumulador()
    }

    fun cancelar() {
        ativa = false
        estabilidade.reiniciar()
        inicioSeg = -1f
        limparAcumulador()
    }

    private fun limparAcumulador() {
        amostras = 0
        somaBraco = 0f
        somaEnvergadura = 0f
        somaAlturaImg = 0f
        somaChaoY = 0f
        somaBrilho = 0f
    }

    /** Alimenta um quadro; devolve (dica, progresso 0..1, concluiuAgora). */
    fun quadro(tSeg: Float, status: StatusQualidade, img32: List<Ponto>, mundo: List<Ponto>?): Triple<String, Float, Boolean> {
        if (!ativa) return Triple("", 0f, false)
        if (mundo == null || mundo.size != Esqueleto32.PONTOS || img32.size != Esqueleto32.PONTOS) {
            estabilidade.reiniciar(); inicioSeg = -1f; limparAcumulador()
            return Triple("Fique visível de corpo inteiro", 0f, false)
        }
        if (!status.cabecaEPes) {
            estabilidade.reiniciar(); inicioSeg = -1f; limparAcumulador()
            return Triple("Afaste até aparecer cabeça e pés", 0f, false)
        }
        val b = status.bracoGraus
        val tPoseOk = !b.isNaN() && b in 65f..115f
        if (!tPoseOk) {
            estabilidade.reiniciar(); inicioSeg = -1f; limparAcumulador()
            val orient = if (!b.isNaN() && b < 65f) "Abra mais os braços em T" else "Abaixe um pouco os braços em T"
            return Triple("$orient (atual: ${if (b.isNaN()) "—" else "${b.toInt()}°"})", 0f, false)
        }

        if (inicioSeg < 0f) inicioSeg = tSeg
        val ys = img32.map { it.y }
        val altImg = (ys.max() - ys.min()).coerceAtLeast(0.01f)
        // Envergadura pelos pulsos (7 esquerdo, 14 direito) em metros
        val dx = mundo[7].x - mundo[14].x
        val dy = mundo[7].y - mundo[14].y
        val dz = mundo[7].z - mundo[14].z
        val env = kotlin.math.sqrt(dx * dx + dy * dy + dz * dz)
        val chaoY = minOf(mundo[20].y, mundo[21].y, mundo[24].y, mundo[25].y)

        somaBraco += b
        somaEnvergadura += env
        somaAlturaImg += altImg
        somaChaoY += chaoY
        somaBrilho += status.brilho
        amostras++

        val progresso = ((tSeg - inicioSeg) / segundosAlvo).coerceIn(0f, 1f)
        if (estabilidade.quadro(tSeg, true) && amostras > 0) {
            resultado = ResultadoCalibracao(
                bracoGraus = somaBraco / amostras,
                larguraBracosM = somaEnvergadura / amostras,
                alturaCorpoImagem = somaAlturaImg / amostras,
                chaoYRelativo = somaChaoY / amostras,
                brilhoBase = somaBrilho / amostras,
            )
            ativa = false
            return Triple("T-Pose calibrada!", 1f, true)
        }
        return Triple("Segure a T-Pose… ${(progresso * 100).toInt()}%", progresso, false)
    }
}
