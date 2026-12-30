package br.ps2engine.captura

import org.json.JSONArray
import org.json.JSONObject
import java.text.Normalizer

/** Um pedido para a IA do PC, tirado da fala. */
data class PedidoIa(
    val tipo: String,                 // "objeto3d", "musica", "som" ou "textura"
    val descricao: String,            // o que gerar, nas palavras da pessoa
    val numeros: Map<String, Int>,    // poligonos, no (o ponto da árvore de 32), bpm, segundos, lado
    val parte: String? = null,        // onde aplicar a textura ou prender o objeto (tronco, mão direita...)
    val fala: String,
)

/**
 * O diretor por voz (o Manual Técnico, cap. 10; o item 39g): o que a pessoa dita depois do acorde (o som 5) vira o
 * ai_manifest.json, que o Studio usa para mandar cada pedido para a IA certa (o objeto 3D pela Produção IA, a textura pelo
 * FLUX, o som pela esteira dos efeitos, a música pela de música). "Encerrar sessão e compilar pacote" fecha a sessão.
 *
 * O Vosk escreve os números por extenso ("quatrocentos polígonos"); o Whisper do PC escreve com algarismos. Os dois
 * jeitos são lidos.
 */
object DiretorVoz {
    private val UNIDADES = mapOf(
        "zero" to 0, "um" to 1, "uma" to 1, "dois" to 2, "duas" to 2, "tres" to 3, "quatro" to 4, "cinco" to 5, "seis" to 6,
        "sete" to 7, "oito" to 8, "nove" to 9, "dez" to 10, "onze" to 11, "doze" to 12, "treze" to 13, "catorze" to 14,
        "quatorze" to 14, "quinze" to 15, "dezesseis" to 16, "dezessete" to 17, "dezoito" to 18, "dezenove" to 19,
        "vinte" to 20, "trinta" to 30, "quarenta" to 40, "cinquenta" to 50, "sessenta" to 60, "setenta" to 70, "oitenta" to 80,
        "noventa" to 90, "cem" to 100, "cento" to 100, "duzentos" to 200, "duzentas" to 200, "trezentos" to 300,
        "quatrocentos" to 400, "quinhentos" to 500, "seiscentos" to 600, "setecentos" to 700, "oitocentos" to 800,
        "novecentos" to 900,
    )

    /** O texto em minúsculas, sem acentos e sem pontuação. */
    fun simples(t: String): String = Normalizer.normalize(t.lowercase(), Normalizer.Form.NFD)
        .replace(Regex("\\p{M}"), "").replace(Regex("[^a-z0-9 x]"), " ")
        .replace(Regex("(\\d)x(\\d)"), "$1 x $2") // "256x256" e "6x250" (o Whisper) viram "256 x 256"
        .replace(Regex("\\s+"), " ").trim()

    /** Troca os números por extenso pelos algarismos ("cento e dez" → "110", "dois mil" → "2000"). */
    fun algarismos(texto: String): String {
        val p = simples(texto).split(" ")
        val out = ArrayList<String>()
        var i = 0
        while (i < p.size) {
            if (p[i].all { it.isDigit() } && p[i].isNotEmpty()) {
                // o Whisper mistura: "250 e 6" é 256
                var total = p[i].toInt()
                var j = i + 1
                while (j + 1 < p.size && p[j] == "e" && (p[j + 1].all { it.isDigit() } || p[j + 1] in UNIDADES)) {
                    val parte = p[j + 1].toIntOrNull() ?: UNIDADES.getValue(p[j + 1])
                    if (parte >= total) break
                    total += parte
                    j += 2
                }
                out += total.toString()
                i = j
                continue
            }
            // "um" e "uma" sozinhos são o artigo ("de uma espada"), não o número
            val comeca = (p[i] in UNIDADES && p[i] != "um" && p[i] != "uma") || (p[i] == "mil" && out.isEmpty())
            if (comeca) {
                var total = 0
                var grupo = 0
                var j = i
                var leu = false
                while (j < p.size) {
                    val w = p[j]
                    when {
                        w in UNIDADES -> { grupo += UNIDADES.getValue(w); leu = true; j++ }
                        w == "mil" -> { total += (if (grupo == 0) 1 else grupo) * 1000; grupo = 0; leu = true; j++ }
                        w == "e" && leu && j + 1 < p.size && (p[j + 1] in UNIDADES) -> j++
                        else -> break
                    }
                }
                out += (total + grupo).toString()
                i = j
            } else {
                out += p[i]
                i++
            }
        }
        return out.joinToString(" ")
    }

    private val PARTES = listOf(
        "mao direita" to 15, "mao esquerda" to 8, "cabeca" to 26, "tronco" to 2, "peito" to 2, "costas" to 1, "cintura" to 0,
        "pe direito" to 25, "pe esquerdo" to 21, "braco direito" to 13, "braco esquerdo" to 6,
    )

    private fun numero(t: String, padrao: Regex): Int? = padrao.find(t)?.groupValues?.get(1)?.toIntOrNull()

    /** Uma frase (um resultado do reconhecimento) → os pedidos dela (uma frase pode pedir dois sons). */
    fun pedidos(fala: String): List<PedidoIa> {
        val t = algarismos(fala).removePrefix("ia ").removePrefix("i a ").trim()
        if (t.isEmpty() || encerra(fala)) return emptyList()
        val tipo = when {
            Regex("\\b(musica|trilha|tema)\\b").containsMatchIn(t) -> "musica"
            Regex("\\b(textura|imagem|estampa)\\b").containsMatchIn(t) -> "textura"
            Regex("\\b(asset 3d|asset|objeto|modelo|malha|3d)\\b").containsMatchIn(t) -> "objeto3d"
            Regex("\\b(som|sons|efeito|efeitos|barulho)\\b").containsMatchIn(t) -> "som"
            else -> return emptyList()
        }
        val n = LinkedHashMap<String, Int>()
        numero(t, Regex("(\\d+) (poligonos|triangulos|faces)"))?.let { n["poligonos"] = it }
        numero(t, Regex("(\\d+) bpm"))?.let { n["bpm"] = it }
        numero(t, Regex("(\\d+) (segundos|s)\\b"))?.let { n["segundos"] = it }
        numero(t, Regex("(\\d+) ?(x|por) ?\\d+"))?.let { n["lado"] = it }
        numero(t, Regex("\\bno (\\d+)\\b"))?.let { if (it in 0..31) n["no"] = it }
        val parte = PARTES.firstOrNull { t.contains(it.first) }
        if (parte != null && "no" !in n) n["no"] = parte.second
        if (tipo == "som") {
            // "som de passos metálicos e som de impacto grave": um pedido por som
            val sons = t.split(Regex("\\be som de\\b|\\be sons de\\b")).map { it.trim() }.filter { it.isNotEmpty() }
            if (sons.size > 1) return sons.map { PedidoIa("som", descricao(it), n, parte?.first, fala) }
        }
        return listOf(PedidoIa(tipo, descricao(t), n, parte?.first, fala))
    }

    /** O que gerar: a frase sem o começo do comando ("gere asset 3d de uma", "gere som de"). */
    fun descricao(t: String): String = t
        .replace(Regex("^(ia )?(gere|gerar|crie|criar|faca|fazer|quero)(\\s+(um|uma|o|a)\\b)?\\s*"), "")
        .replace(Regex("^(asset 3d|objeto 3d|modelo 3d|asset|objeto|modelo|musica tema|musica|trilha|textura|imagem|som|sons|efeito)\\b(\\s+(de|do|da)\\b)?(\\s+(um|uma)\\b)?\\s*"), "")
        .trim()

    fun encerra(fala: String): Boolean = simples(fala).contains("encerrar sessao")

    /** O ai_manifest.json de todas as falas do ditado. */
    fun manifesto(falas: List<String>): JSONObject {
        val arr = JSONArray()
        var fim = false
        for (f in falas) {
            if (encerra(f)) fim = true
            for (p in pedidos(f)) {
                val o = JSONObject().put("tipo", p.tipo).put("descricao", p.descricao).put("fala", p.fala)
                for ((k, v) in p.numeros) o.put(k, v)
                p.parte?.let { o.put("parte", it) }
                arr.put(o)
            }
        }
        return JSONObject().put("versao", 1).put("pedidos", arr).put("encerrar", fim)
    }
}
