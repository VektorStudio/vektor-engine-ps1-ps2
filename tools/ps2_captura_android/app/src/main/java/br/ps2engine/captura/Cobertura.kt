package br.ps2engine.captura

import kotlin.math.abs
import kotlin.math.atan2
import kotlin.math.hypot
import kotlin.math.roundToInt

/**
 * A cobertura do Modelo 3D pelo jeito 1 (item 57): outra pessoa anda em volta com o celular em 3 alturas, e o app tira
 * as fotos sozinho. Cada altura (a [AlturaVolta]) tem [setores] fatias de 360/[setores] graus em volta da pessoa; uma foto só
 * entra na fatia que ainda falta, com a pessoa no meio da tela, na distância certa e nítida. O ângulo 0 é a primeira foto
 * (a de frente). Andar para a direita (de quem segura o celular, olhando para a pessoa) aumenta o ângulo.
 *
 * Com o ARCore, a posição e a direção do celular vêm da pose ([avaliarPose]); sem ele, o ângulo vem da bússola
 * ([avaliarAngulo]) e a altura é a da volta que a voz pediu. Sem Android aqui: os testes rodam na JVM.
 */
enum class AlturaVolta(val fala: String, val nome: String) {
    MEDIA("Volta na altura do peito: o celular reto, apontado para a pessoa.", "peito"),
    BAIXA("Agora a volta de baixo: agache e segure o celular na altura dos joelhos, apontado para a pessoa.", "joelhos"),
    ALTA("Agora a volta de cima: estique o braço acima da cabeça e aponte o celular para baixo, para a pessoa.", "acima da cabeça"),
}

class Cobertura(val setores: Int = 36, val minimoPorFaixa: Int = 33, val distMin: Float = 1.0f, val distMax: Float = 2.5f,
                val miraMaxGraus: Float = 20f, val nitidezMin: Float = 60f, val intervaloMin: Float = 0.35f) {
    /** A ordem das voltas: a do peito (a mais fácil, que marca o centro), a de baixo e a de cima. */
    val ordem = listOf(AlturaVolta.MEDIA, AlturaVolta.BAIXA, AlturaVolta.ALTA)
    private val feitas = AlturaVolta.entries.associateWith { BooleanArray(setores) }
    private var volta = 0
    private var anguloZero: Float? = null
    private var ultimaFoto = -1e9f

    /** O centro da pessoa (x, z no mundo do ARCore) e a altura do celular na volta do peito (o y da 1ª foto). */
    var centroX = 0f; private set
    var centroZ = 0f; private set
    var alturaPeito = Float.NaN; private set

    val faixaAtual: AlturaVolta? get() = ordem.getOrNull(volta)
    val terminou: Boolean get() = volta >= ordem.size

    fun marcarCentro(x: Float, z: Float) {
        centroX = x
        centroZ = z
    }

    fun feitas(f: AlturaVolta): Int = feitas.getValue(f).count { it }
    fun faltam(f: AlturaVolta): Int = maxOf(0, minimoPorFaixa - feitas(f))
    fun completa(f: AlturaVolta): Boolean = feitas(f) >= minimoPorFaixa
    fun porcentagem(): Int = (100f * AlturaVolta.entries.sumOf { minOf(feitas(it), minimoPorFaixa) } / (minimoPorFaixa * AlturaVolta.entries.size)).roundToInt()

    /** O resultado de um quadro: [foto] = tirar agora (na [faixa] e no [setor]); [aviso] = o que a voz deve pedir;
     * [angulo] = o ângulo exato em volta (graus desde a 1ª foto; o PC acha a frente por ele). */
    data class Avaliacao(val foto: Boolean, val faixa: AlturaVolta?, val setor: Int, val aviso: String?, val angulo: Float = Float.NaN)

    /** O ângulo (0..360) do celular em volta da pessoa, a partir da 1ª foto. */
    private fun relativo(graus: Float): Float {
        val z = anguloZero ?: graus.also { anguloZero = it }
        return ((graus - z) % 360f + 360f) % 360f
    }

    fun setorDe(anguloRel: Float): Int = ((anguloRel / (360f / setores)).toInt()).coerceIn(0, setores - 1)

    /**
     * Com o ARCore: a posição da câmera (x, y, z) e a direção para onde ela olha (o -Z da pose), no mundo, o rastreio e
     * a nitidez da imagem. A faixa é medida pela altura em relação à volta do peito (±35 cm).
     */
    fun avaliarPose(pos: FloatArray, olhar: FloatArray, rastreando: Boolean, nitidez: Float, t: Float): Avaliacao {
        val f = faixaAtual ?: return Avaliacao(false, null, 0, null)
        if (!rastreando) return Avaliacao(false, f, 0, "Mexa o celular devagar até ele achar o chão e as paredes.")
        val dx = pos[0] - centroX
        val dz = pos[2] - centroZ
        val dist = hypot(dx, dz)
        if (dist < distMin) return Avaliacao(false, f, 0, "Afaste-se um pouco da pessoa.")
        if (dist > distMax) return Avaliacao(false, f, 0, "Chegue mais perto da pessoa.")
        // a mira: o ângulo, no chão, entre a direção do celular e a direção da pessoa
        val mira = Math.toDegrees((atan2(olhar[0], olhar[2]) - atan2(-dx, -dz)).toDouble()).toFloat()
        if (abs(((mira + 540f) % 360f) - 180f) > miraMaxGraus) return Avaliacao(false, f, 0, "Aponte para a pessoa: ela tem de ficar no meio da tela.")
        if (alturaPeito.isNaN() && f == AlturaVolta.MEDIA) alturaPeito = pos[1]
        val faixaMedida = when {
            alturaPeito.isNaN() -> AlturaVolta.MEDIA
            pos[1] < alturaPeito - 0.35f -> AlturaVolta.BAIXA
            pos[1] > alturaPeito + 0.35f -> AlturaVolta.ALTA
            else -> AlturaVolta.MEDIA
        }
        if (faixaMedida != f) return Avaliacao(false, f, 0, when (f) {
            AlturaVolta.BAIXA -> "Mais baixo: o celular na altura dos joelhos."
            AlturaVolta.ALTA -> "Mais alto: o braço esticado acima da cabeça."
            AlturaVolta.MEDIA -> "O celular na altura do peito."
        })
        val rel = relativo(Math.toDegrees(atan2(dx, dz).toDouble()).toFloat())
        return decidir(f, setorDe(rel), nitidez, t).copy(angulo = rel)
    }

    /** Sem o ARCore: o ângulo em volta da pessoa pela bússola (já convertido: aumenta andando para a direita). */
    fun avaliarAngulo(anguloGraus: Float, nitidez: Float, t: Float): Avaliacao {
        val f = faixaAtual ?: return Avaliacao(false, null, 0, null)
        val rel = relativo(anguloGraus)
        return decidir(f, setorDe(rel), nitidez, t).copy(angulo = rel)
    }

    private fun decidir(f: AlturaVolta, setor: Int, nitidez: Float, t: Float): Avaliacao {
        if (feitas.getValue(f)[setor]) return Avaliacao(false, f, setor, null)
        if (nitidez < nitidezMin) return Avaliacao(false, f, setor, "Mais devagar: a foto sai tremida.")
        if (t - ultimaFoto < intervaloMin) return Avaliacao(false, f, setor, null)
        return Avaliacao(true, f, setor, null)
    }

    /** A foto da [faixa] no [setor] foi gravada. Devolve a fala quando a volta fechou (a próxima ou o fim). */
    fun marcar(faixa: AlturaVolta, setor: Int, t: Float): String? {
        feitas.getValue(faixa)[setor] = true
        ultimaFoto = t
        if (faixa != faixaAtual || !completa(faixa)) return null
        volta++
        val prox = faixaAtual ?: return "Pronto: as três voltas estão completas. Agora a volta do vídeo, ou toque em terminar."
        return "Volta ${faixa.nome} completa. ${prox.fala}"
    }

    /**
     * O que falta na volta atual, pela fatia vazia mais perto do ângulo [anguloRel]: o lado para onde andar e quantas
     * fotos faltam (a voz repete isso enquanto a pessoa anda).
     */
    fun pedido(anguloRel: Float): String {
        val f = faixaAtual ?: return "Todas as voltas estão completas."
        val vazio = feitas.getValue(f)
        val aqui = setorDe(anguloRel)
        var melhor = 0
        var achou = false
        for (d in 0..setores / 2) {
            if (!vazio[(aqui + d) % setores]) { melhor = d; achou = true; break }
            if (!vazio[((aqui - d) % setores + setores) % setores]) { melhor = -d; achou = true; break }
        }
        if (!achou) return "Volta ${f.nome}: completa."
        val lado = if (melhor >= 0) "direita" else "esquerda"
        return "Continue andando devagar para a $lado. Faltam ${faltam(f)} fotos na volta ${f.nome}."
    }

    /** O ângulo relativo da última posição (para o [pedido] do jeito com o ARCore). */
    fun anguloRelDe(x: Float, z: Float): Float = relativo(Math.toDegrees(atan2(x - centroX, z - centroZ).toDouble()).toFloat())
}
