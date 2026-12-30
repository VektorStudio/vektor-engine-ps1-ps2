package br.ps2engine.captura

/**
 * Os 10 estados da sessão (o pedido 3, 36k; o Manual Técnico, cap. 8 a 12). O giro tem mais vistas desde o item 57 (o
 * Modelo 3D exato pela fotogrametria do PC): 6 s por quarto de volta (antes 4 s), 24 s a volta inteira.
 */
enum class Etapa(val fala: String, val limites: Limites?, val gravarSegundos: Float) {
    SETUP_AMBIENTE("Toque em escanear o ambiente com a sala vazia, depois vá até a marca A.", null, 0f),
    CALIBRACAO_T_POSE("Fique na marca A em T, braços abertos, olhando para a câmera.", Limites.T_POSE, 3f),
    ROTACAO_FRENTE("Fique de frente, braços a quarenta graus do corpo. Comece a girar bem devagar para a direita, no ritmo do metrônomo.", Limites.GIRO, 6f),
    ROTACAO_PERFIL_DIR("Continue girando devagar. Agora o ombro direito para a câmera.", Limites.GIRO, 6f),
    ROTACAO_COSTAS("Continue girando devagar. Agora de costas, coluna reta.", Limites.GIRO, 6f),
    ROTACAO_PERFIL_ESQ("Continue girando devagar. Agora o ombro esquerdo para a câmera.", Limites.GIRO, 6f),
    CLOSE_FACIAL("Rotação concluída. Dê dois passos à frente até a marca B.", Limites.ROSTO, 8f),
    MOVIMENTOS_ANIMACAO("Volte um passo atrás da marca A.", Limites.GESTOS, 10f),
    PROMPT_VOZ_ASSETS("Depois do acorde, diga o que a inteligência artificial deve criar. Diga encerrar sessão quando terminar.", null, 0f),
    EMPACOTAMENTO_E_ENVIO("Sessão encerrada. Toque em Wi-Fi para mandar o pacote para o computador.", null, 0f),
}

/** As 4 expressões do close (cap. 8): uma foto a cada 2 s, cada uma com a fala dela. */
val EXPRESSOES = listOf(
    "neutro" to "Rosto neutro.",
    "sorriso" to "Agora um sorriso largo.",
    "boca_aberta" to "Agora a boca aberta, como na letra A.",
    "franzido" to "Agora as sobrancelhas franzidas.",
)

/** Um clipe de gesto (cap. 9): o nome que o Studio reconhece, a duração, se repete e a velocidade em que é feito. */
data class Gesto(val nome: String, val fala: String, val segundos: Float, val laco: Boolean, val velocidade: Float = 1f)

/** Os gestos da etapa de movimentos: o parado (90 quadros a 30 por segundo, em laço), o andar e a saudação a 70%. */
val GESTOS = listOf(
    Gesto("parado", "Fique parado, respirando normalmente, por três segundos.", 3f, true),
    Gesto("andar", "Agora caminhe no lugar, sem cruzar as pernas.", 4f, true),
    Gesto("acenar", "Agora faça uma saudação com a mão, devagar, mais ou menos a setenta por cento da velocidade.", 3f, false, 0.7f),
)

/** O que o roteiro manda o app fazer (a voz, os sons, gravar, parar). */
sealed class Acao {
    data class Falar(val texto: String) : Acao()
    data class Tocar(val som: Som) : Acao()
    data class Gravar(val etapa: Etapa) : Acao()
    data class Pausar(val motivo: String) : Acao()
    data class Concluir(val etapa: Etapa) : Acao()
    /** A foto k do close (a expressão dela). */
    data class Foto(val indice: Int, val expressao: String) : Acao()
    /** Um clipe de gesto terminou: o trecho [inicio, fim] do relógio do .SKEL32. */
    data class Clipe(val nome: String, val inicio: Float, val fim: Float, val laco: Boolean, val velocidade: Float) : Acao()
}

/**
 * A máquina de estados da sessão (sem a câmera nem o áudio: eles entram pelas [Acao]). Cada etapa com limites só começa a
 * gravar depois de 1,5 s aprovados (o som 1 e "gravando"); uma reprovação durante a gravação pausa (o som 3 e o motivo) e
 * espera de novo os 1,5 s; terminado o tempo da etapa, o acorde (o som 4) e a fala da próxima. No giro, o metrônomo bate uma
 * vez por segundo (60 BPM). O close tira as 4 fotos com a fala de cada expressão; os movimentos gravam os 3 gestos, cada um
 * com a fala dele e a marca do clipe (uma pausa recomeça o gesto). O ambiente e o ditado avançam por comando
 * ([comandoAvancar]: o botão ou "pronto"/"encerrar sessão" pela voz).
 */
class Roteiro {
    var etapa = Etapa.SETUP_AMBIENTE
        private set
    private val estavel = Estabilidade()
    private var gravando = false
    private var gravado = 0f
    private var ultimo = -1f
    private var ultimoMotivo = ""
    private var batida = 0
    private var fotos = 0
    private var gesto = 0
    private var inicioGesto = 0f    // o tempo gravado em que o gesto atual começou
    private var inicioGestoT = -1f  // o relógio do .SKEL32 no começo dele

    fun comecar(): List<Acao> = listOf(Acao.Falar(etapa.fala))

    /** O botão (ou a voz) para as etapas sem gating: o ambiente escaneado, o ditado encerrado. */
    fun comandoAvancar(): List<Acao> = if (etapa.limites == null && etapa != Etapa.EMPACOTAMENTO_E_ENVIO) proxima() else emptyList()

    /** "Repetir pose": a etapa atual de novo, do começo. */
    fun repetir(): List<Acao> {
        zerar()
        return listOf(Acao.Falar(etapa.fala))
    }

    private fun zerar() {
        gravando = false
        gravado = 0f
        batida = 0
        fotos = 0
        gesto = 0
        inicioGesto = 0f
        inicioGestoT = -1f
        estavel.reiniciar()
    }

    /** Um quadro de análise no tempo t (segundos) com as medidas dele. */
    fun quadro(t: Float, m: Medidas): List<Acao> {
        val lim = etapa.limites ?: return emptyList()
        val dt = if (ultimo < 0) 0f else t - ultimo
        ultimo = t
        val v = QualidadeGate.avaliar(m, lim)
        val acoes = mutableListOf<Acao>()
        if (gravando) {
            if (!v.ok) {
                gravando = false
                estavel.reiniciar()
                if (etapa == Etapa.MOVIMENTOS_ANIMACAO) gravado = inicioGesto // o gesto recomeça inteiro
                inicioGestoT = -1f
                acoes += Acao.Tocar(Som.ALERTA_GRAVE)
                acoes += Acao.Pausar(v.motivo)
                acoes += Acao.Falar(v.motivo)
                ultimoMotivo = v.motivo
                return acoes
            }
            if (inicioGestoT < 0) inicioGestoT = t
            gravado += dt
            when (etapa) {
                Etapa.ROTACAO_FRENTE, Etapa.ROTACAO_PERFIL_DIR, Etapa.ROTACAO_COSTAS, Etapa.ROTACAO_PERFIL_ESQ ->
                    // uma batida por segundo; a do fim da etapa não toca (no lugar dela vem o acorde)
                    while (gravado >= batida && batida < etapa.gravarSegundos - 1e-3f) { acoes += Acao.Tocar(Som.METRONOMO); batida++ }
                Etapa.CLOSE_FACIAL ->
                    while (fotos < EXPRESSOES.size && gravado >= fotos * 2f) {
                        acoes += Acao.Falar(EXPRESSOES[fotos].second)
                        acoes += Acao.Foto(fotos, EXPRESSOES[fotos].first)
                        fotos++
                    }
                Etapa.MOVIMENTOS_ANIMACAO -> acoes += gestos(t)
                else -> {}
            }
            if (gravado >= etapa.gravarSegundos - 1e-3f) {
                acoes += Acao.Concluir(etapa)
                acoes += proxima()
            }
            return acoes
        }
        if (!v.ok) {
            // a voz não repete o mesmo motivo a cada quadro
            if (v.motivo != ultimoMotivo) {
                acoes += Acao.Falar(v.motivo)
                ultimoMotivo = v.motivo
            }
            estavel.quadro(t, false)
            return acoes
        }
        if (estavel.quadro(t, true)) {
            gravando = true
            ultimoMotivo = ""
            inicioGestoT = t
            acoes += Acao.Tocar(Som.APROVADO)
            acoes += Acao.Gravar(etapa)
            if (etapa == Etapa.MOVIMENTOS_ANIMACAO) acoes += Acao.Falar(GESTOS[gesto].fala)
        }
        return acoes
    }

    /** Os gestos: no fim de cada um, a marca do clipe e a fala do próximo. */
    private fun gestos(t: Float): List<Acao> {
        val a = mutableListOf<Acao>()
        if (gesto >= GESTOS.size) return a
        val g = GESTOS[gesto]
        // a folga de 1 ms: a soma dos intervalos dos quadros tem o erro do float
        if (gravado - inicioGesto >= g.segundos - 1e-3f) {
            a += Acao.Clipe(g.nome, inicioGestoT, t, g.laco, g.velocidade)
            gesto++
            inicioGesto = gravado
            inicioGestoT = t
            if (gesto < GESTOS.size) a += Acao.Falar(GESTOS[gesto].fala)
        }
        return a
    }

    private fun proxima(): List<Acao> {
        val todas = Etapa.entries
        etapa = todas[minOf(etapa.ordinal + 1, todas.size - 1)]
        zerar()
        ultimo = -1f
        return listOf(Acao.Tocar(if (etapa == Etapa.PROMPT_VOZ_ASSETS) Som.ESCUTA_IA else Som.ETAPA_CONCLUIDA), Acao.Falar(etapa.fala))
    }
}
