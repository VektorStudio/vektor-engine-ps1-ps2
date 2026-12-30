package br.ps2engine.captura

/** O que um quadro de análise mediu (a câmera, o giroscópio e o esqueleto). */
data class Medidas(
    val alturaCorpo: Float,       // a altura da caixa dos pontos sobre a altura do quadro (0..1)
    val cabecaEPesNoQuadro: Boolean,
    val brilhoMedio: Float,       // a média do Y (0..255)
    val nitidez: Float,           // a variância do laplaciano na região da pessoa
    val confiancaMinima: Float,   // a menor visibilidade dos pontos que a etapa pede
    val tremor: Float,            // o desvio dos pontos em 10 quadros, sobre a altura do corpo
    val inclinacaoGraus: Float,   // a inclinação do celular (pitch) pelo giroscópio/acelerômetro
    val distanciaMetros: Float,   // a distância estimada (pela altura da pessoa digitada e o tamanho dela no quadro)
    val objetoPerto: Boolean,     // um objeto (cadeira, mesa, outra pessoa) a menos de 1,20 m
    val alturaCameraMetros: Float = Float.NaN, // a altura da lente (pela altura da pessoa e onde os pés ficam no quadro)
    val bracoGraus: Float = Float.NaN,         // o ângulo dos braços com o tronco (a média dos dois)
)

/** Os limites de uma etapa (valores iniciais do Manual Técnico, cap. 4 e 6; ajustáveis). */
data class Limites(
    val alturaMin: Float = 0.70f, val alturaMax: Float = 0.85f,
    val brilhoMin: Float = 90f, val brilhoMax: Float = 190f,
    val nitidezMin: Float = 120f,
    val confiancaMin: Float = 0.85f,
    val tremorMax: Float = 0.01f,
    val inclinacaoMax: Float = 1.5f,
    val distanciaMin: Float = 2.10f, val distanciaMax: Float = 2.50f,
    val exigeCorpoInteiro: Boolean = true,
    val cameraMin: Float = Float.NaN, val cameraMax: Float = Float.NaN,   // NaN = a etapa não confere
    val bracoMin: Float = Float.NaN, val bracoMax: Float = Float.NaN,
) {
    companion object {
        /** O close do rosto (Marca B, 0,60 a 0,75 m): o rosto ocupa o quadro, sem a regra do corpo inteiro. */
        val ROSTO = Limites(alturaMin = 0f, alturaMax = 1f, distanciaMin = 0.60f, distanciaMax = 0.75f, inclinacaoMax = 3f, exigeCorpoInteiro = false)
        /** Os gestos (2,30 a 2,60 m, um passo atrás para os braços abertos caberem). */
        val GESTOS = Limites(distanciaMin = 2.30f, distanciaMax = 2.60f)
        /** A T-pose (cap. 4 e o 36k): os braços abertos (75° a 105°) e a lente do celular a 1,15–1,25 m do chão. */
        val T_POSE = Limites(bracoMin = 75f, bracoMax = 105f, cameraMin = 1.15f, cameraMax = 1.25f)
        /** O giro (cap. 8): os braços a 35°–45° do tronco, para a IA separar o braço do tórax. */
        val GIRO = Limites(bracoMin = 35f, bracoMax = 45f)
    }
}

/** O resultado: ok, ou o primeiro motivo de reprovação (o que a voz fala). */
data class Veredito(val ok: Boolean, val motivo: String = "")

/**
 * O quality gating (docs/ps2/ECOSSISTEMA_CAPTURA.md, 2.3 e 2.9c): cada quadro de análise é aprovado ou reprovado pelo
 * primeiro critério que falha, na ordem em que o usuário consegue corrigir (sair da frente de um objeto, ajustar o celular,
 * a distância, a luz, ficar parado). A etapa só avança com o aprovado por 1,5 s seguidos ([Estabilidade]).
 */
object QualidadeGate {
    fun avaliar(m: Medidas, l: Limites): Veredito = when {
        m.objetoPerto -> Veredito(false, "Há um objeto perto de você. Tire do enquadramento.")
        m.inclinacaoGraus > l.inclinacaoMax || m.inclinacaoGraus < -l.inclinacaoMax -> Veredito(false, "O celular está inclinado. Deixe o tripé reto.")
        !l.cameraMin.isNaN() && !m.alturaCameraMetros.isNaN() && m.alturaCameraMetros < l.cameraMin -> Veredito(false, "O celular está baixo. Suba o tripé até a altura do peito.")
        !l.cameraMax.isNaN() && !m.alturaCameraMetros.isNaN() && m.alturaCameraMetros > l.cameraMax -> Veredito(false, "O celular está alto. Desça o tripé até a altura do peito.")
        l.exigeCorpoInteiro && !m.cabecaEPesNoQuadro -> Veredito(false, "A cabeça ou os pés estão fora do quadro.")
        m.distanciaMetros < l.distanciaMin -> Veredito(false, "Afaste-se um pouco.")
        m.distanciaMetros > l.distanciaMax -> Veredito(false, "Chegue mais perto.")
        l.exigeCorpoInteiro && m.alturaCorpo < l.alturaMin -> Veredito(false, "Chegue mais perto.")
        l.exigeCorpoInteiro && m.alturaCorpo > l.alturaMax -> Veredito(false, "Afaste-se um pouco.")
        !l.bracoMin.isNaN() && !m.bracoGraus.isNaN() && m.bracoGraus < l.bracoMin -> Veredito(false, "Abra mais os braços.")
        !l.bracoMax.isNaN() && !m.bracoGraus.isNaN() && m.bracoGraus > l.bracoMax -> Veredito(false, "Baixe um pouco os braços.")
        m.brilhoMedio < l.brilhoMin -> Veredito(false, "Está escuro. Acenda mais uma luz.")
        m.brilhoMedio > l.brilhoMax -> Veredito(false, "A luz está forte demais.")
        m.nitidez < l.nitidezMin -> Veredito(false, "A imagem está tremida. Fique parado.")
        m.confiancaMinima < l.confiancaMin -> Veredito(false, "Não estou vendo todos os pontos do corpo.")
        m.tremor > l.tremorMax -> Veredito(false, "Fique parado.")
        else -> Veredito(true)
    }
}

/** Conta o tempo aprovado em seguida: 1,5 s sem nenhuma reprovação. */
class Estabilidade(private val segundos: Float = 1.5f) {
    private var desde = -1f

    /** Um quadro no tempo t (segundos); devolve true quando já está aprovado há [segundos]. */
    fun quadro(t: Float, ok: Boolean): Boolean {
        if (!ok) {
            desde = -1f
            return false
        }
        if (desde < 0) desde = t
        return t - desde >= segundos
    }

    fun reiniciar() {
        desde = -1f
    }
}
