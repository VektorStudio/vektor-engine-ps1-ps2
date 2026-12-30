package br.ps2engine.captura

import android.app.Activity
import android.app.AlertDialog
import android.content.Context
import android.graphics.Color
import android.view.Gravity
import android.widget.ArrayAdapter
import android.widget.Button
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.Spinner
import android.widget.TextView
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.text.Normalizer

/** Classificação rápida da tomada (como na folha de continuidade de um estúdio AAA). */
enum class NotaTomada(val codigo: String, val icone: String, val rotulo: String) {
    PENDENTE("pendente", "⚪", "Pendente"),
    BOA("boa", "★", "Boa"),
    REPETIR("repetir", "↻", "Repetir"),
    DESCARTAR("descartar", "✖", "Descartar");

    companion object {
        fun doCodigo(c: String?): NotaTomada = entries.firstOrNull { it.codigo == c } ?: PENDENTE
    }
}

/** Dados da claquete digital atual (personagem, cena e ação). */
data class DadosClaquete(
    val personagem: String = "ator",
    val cena: String = "cena_01",
    val acao: String = "dialogo",
) {
    fun resumo(): String = "$personagem · $cena · $acao"

    fun paraJson(): JSONObject = JSONObject()
        .put("personagem", personagem)
        .put("cena", cena)
        .put("acao", acao)
}

/** Uma tomada registrada na sessão com metadados de claquete e nota do diretor. */
data class RegistroTomada(
    val numero: Int,
    val arquivo: String,
    val personagem: String,
    val cena: String,
    val acao: String,
    val quadros: Int,
    val duracaoSeg: Float,
    var nota: NotaTomada = NotaTomada.PENDENTE,
    var observacao: String = "",
    var videoRef: String = "",
    var corteInicioSeg: Float = 0f,
    var corteFimSeg: Float = -1f,
) {
    fun paraJson(): JSONObject = JSONObject()
        .put("numero", numero)
        .put("arquivo", arquivo)
        .put("personagem", personagem)
        .put("cena", cena)
        .put("acao", acao)
        .put("quadros", quadros)
        .put("duracao_s", duracaoSeg.toDouble())
        .put("nota", nota.codigo)
        .put("observacao", observacao)
        .put("video_ref", videoRef)
        .put("in_s", corteInicioSeg.toDouble())
        .put("out_s", corteFimSeg.toDouble())
}

/**
 * Gerenciador da claquete digital (Slate & Takes) da sessão.
 * Grava `tomadas/claquete.json` dentro da pasta da sessão para o PC organizar automaticamente as tomadas
 * e exportar apenas as aprovadas (ex.: para `.bvh` / Filme 3D / PS1 / PS2).
 */
class GerenciadorClaquete {
    var atual: DadosClaquete = DadosClaquete()
    private val _tomadas = mutableListOf<RegistroTomada>()
    val tomadas: List<RegistroTomada> get() = _tomadas.toList()

    fun nomeBase(numero: Int, d: DadosClaquete = atual): String =
        "tomada_%02d_%s_%s".format(numero, slug(d.personagem, "ator"), slug(d.acao, "acao"))

    fun registrar(numero: Int, arquivo: String, d: DadosClaquete, quadros: Int, duracaoSeg: Float, videoRef: String = ""): RegistroTomada {
        val reg = RegistroTomada(numero, arquivo, d.personagem, d.cena, d.acao, quadros, duracaoSeg, videoRef = videoRef)
        _tomadas.add(reg)
        return reg
    }

    fun classificar(numero: Int, nota: NotaTomada) {
        _tomadas.firstOrNull { it.numero == numero }?.nota = nota
    }

    fun definirCorte(numero: Int, inicioSeg: Float, fimSeg: Float) {
        val reg = _tomadas.firstOrNull { it.numero == numero } ?: return
        val ini = inicioSeg.coerceAtLeast(0f)
        val fim = if (fimSeg >= 0f) fimSeg.coerceAtLeast(ini) else -1f
        reg.corteInicioSeg = ini
        reg.corteFimSeg = fim
    }

    fun observar(numero: Int, texto: String) {
        _tomadas.firstOrNull { it.numero == numero }?.observacao = texto.trim()
    }

    fun resumoContagem(): String {
        val total = _tomadas.size
        if (total == 0) return "0"
        val boas = _tomadas.count { it.nota == NotaTomada.BOA }
        return if (boas > 0) "$total · ${boas}★" else "$total"
    }

    fun paraJson(): JSONObject {
        val arr = JSONArray()
        _tomadas.forEach { arr.put(it.paraJson()) }
        return JSONObject()
            .put("versao", 1)
            .put("atual", atual.paraJson())
            .put("tomadas", arr)
    }

    fun salvar(pastaSessao: File): File {
        val arq = File(pastaSessao, "tomadas/claquete.json")
        arq.parentFile?.mkdirs()
        arq.writeText(paraJson().toString(2))
        return arq
    }

    companion object {
        val ACOES_COMUNS = listOf("parado", "andar", "correr", "pular", "ataque", "defesa", "dano", "morte", "dialogo", "gesto", "custom")
        private const val PREFS = "ps2scan3d_prefs"

        /** Normaliza texto em slug seguro para nome de arquivo (a-z, 0-9, _). */
        fun slug(texto: String, padrao: String): String {
            val semAcento = Normalizer.normalize(texto.trim(), Normalizer.Form.NFD)
                .replace(Regex("\\p{InCombiningDiacriticalMarks}+"), "")
            val limpo = semAcento.lowercase().replace(Regex("[^a-z0-9]+"), "_").trim('_').take(18)
            return limpo.ifEmpty { padrao }
        }

        fun deJson(json: String): GerenciadorClaquete {
            val g = GerenciadorClaquete()
            val o = JSONObject(json)
            o.optJSONObject("atual")?.let { a ->
                g.atual = DadosClaquete(
                    a.optString("personagem", "ator"),
                    a.optString("cena", "cena_01"),
                    a.optString("acao", "dialogo"),
                )
            }
            val arr = o.optJSONArray("tomadas") ?: JSONArray()
            for (i in 0 until arr.length()) {
                val t = arr.getJSONObject(i)
                g._tomadas.add(
                    RegistroTomada(
                        numero = t.getInt("numero"),
                        arquivo = t.optString("arquivo", ""),
                        personagem = t.optString("personagem", "ator"),
                        cena = t.optString("cena", "cena_01"),
                        acao = t.optString("acao", "dialogo"),
                        quadros = t.optInt("quadros", 0),
                        duracaoSeg = t.optDouble("duracao_s", 0.0).toFloat(),
                        nota = NotaTomada.doCodigo(t.optString("nota", "pendente")),
                        observacao = t.optString("observacao", ""),
                        videoRef = t.optString("video_ref", ""),
                        corteInicioSeg = t.optDouble("in_s", 0.0).toFloat(),
                        corteFimSeg = t.optDouble("out_s", -1.0).toFloat(),
                    )
                )
            }
            return g
        }

        fun carregarPreferencia(ctx: Context): DadosClaquete {
            val p = ctx.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
            return DadosClaquete(
                personagem = p.getString("claquete_personagem", "ator") ?: "ator",
                cena = p.getString("claquete_cena", "cena_01") ?: "cena_01",
                acao = p.getString("claquete_acao", "dialogo") ?: "dialogo",
            )
        }

        fun salvarPreferencia(ctx: Context, d: DadosClaquete) {
            ctx.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit()
                .putString("claquete_personagem", d.personagem)
                .putString("claquete_cena", d.cena)
                .putString("claquete_acao", d.acao)
                .apply()
        }

        /** Abre o editor de claquete (Personagem, Cena e Ação). */
        fun mostrarDialogoClaquete(activity: Activity, atual: DadosClaquete, aoSalvar: (DadosClaquete) -> Unit) {
            val campoPers = EditText(activity).apply { hint = "Personagem (ex.: heroi)"; setText(atual.personagem) }
            val campoCena = EditText(activity).apply { hint = "Cena (ex.: cena_01)"; setText(atual.cena) }
            val campoAcao = EditText(activity).apply { hint = "Ação customizada (ex.: espada_combo)"; setText(atual.acao) }
            val spinner = Spinner(activity).apply {
                adapter = ArrayAdapter(activity, android.R.layout.simple_spinner_dropdown_item, ACOES_COMUNS)
                val idx = ACOES_COMUNS.indexOf(atual.acao.lowercase())
                if (idx >= 0) setSelection(idx)
                onItemSelectedListener = object : android.widget.AdapterView.OnItemSelectedListener {
                    var iniciou = false
                    override fun onItemSelected(p: android.widget.AdapterView<*>?, v: android.view.View?, pos: Int, id: Long) {
                        if (!iniciou) { iniciou = true; return }
                        val sel = ACOES_COMUNS[pos]
                        if (sel != "custom") campoAcao.setText(sel)
                    }
                    override fun onNothingSelected(p: android.widget.AdapterView<*>?) {}
                }
            }
            val col = LinearLayout(activity).apply {
                orientation = LinearLayout.VERTICAL
                setPadding(48, 24, 48, 8)
                addView(TextView(activity).apply { text = "Personagem:"; textSize = 13f })
                addView(campoPers)
                addView(TextView(activity).apply { text = "Cena / Plano:"; textSize = 13f; setPadding(0, 12, 0, 0) })
                addView(campoCena)
                addView(TextView(activity).apply { text = "Atalho de ação:"; textSize = 13f; setPadding(0, 12, 0, 0) })
                addView(spinner)
                addView(TextView(activity).apply { text = "Nome da ação:"; textSize = 13f; setPadding(0, 12, 0, 0) })
                addView(campoAcao)
            }
            AlertDialog.Builder(activity)
                .setTitle("🎬 Claquete Digital (Slate)")
                .setView(col)
                .setPositiveButton("Salvar") { _, _ ->
                    val novo = DadosClaquete(
                        personagem = campoPers.text.toString().trim().ifEmpty { "ator" },
                        cena = campoCena.text.toString().trim().ifEmpty { "cena_01" },
                        acao = campoAcao.text.toString().trim().ifEmpty { "dialogo" },
                    )
                    salvarPreferencia(activity, novo)
                    aoSalvar(novo)
                }
                .setNegativeButton("Cancelar", null)
                .show()
        }

        /** Abre a lista de tomadas gravadas para classificar (★ Boa / ↻ Repetir / ✖ Descartar), anotar observações e abrir replay/corte. */
        fun mostrarListaTomadas(
            activity: Activity,
            g: GerenciadorClaquete,
            pasta: File?,
            aoAlterar: () -> Unit,
            aoReplay: ((RegistroTomada) -> Unit)? = null,
        ) {
            val col = LinearLayout(activity).apply {
                orientation = LinearLayout.VERTICAL
                setPadding(32, 16, 32, 16)
            }
            if (g.tomadas.isEmpty()) {
                col.addView(TextView(activity).apply { text = "Nenhuma tomada gravada ainda nesta sessão."; textSize = 15f })
            } else {
                for (reg in g.tomadas.asReversed()) {
                    val cartao = LinearLayout(activity).apply {
                        orientation = LinearLayout.VERTICAL
                        setBackgroundColor(Color.rgb(35, 35, 52))
                        setPadding(20, 16, 20, 16)
                        layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply {
                            setMargins(0, 8, 0, 8)
                        }
                    }
                    val corteTxt = if (reg.corteInicioSeg > 0f || reg.corteFimSeg >= 0f) {
                        val fimS = if (reg.corteFimSeg >= 0f) "${"%.1f".format(reg.corteFimSeg)}s" else "fim"
                        " · corte ${"%.1f".format(reg.corteInicioSeg)}s–$fimS"
                    } else ""
                    val titulo = TextView(activity).apply {
                        text = "${reg.nota.icone} #${"%02d".format(reg.numero)} · ${reg.personagem} / ${reg.acao} (${reg.cena})\n${reg.quadros} quadros · ${"%.1f".format(reg.duracaoSeg)} s · ${reg.nota.rotulo}$corteTxt"
                        setTextColor(Color.WHITE)
                        textSize = 14f
                    }
                    val obs = EditText(activity).apply {
                        hint = "Nota do diretor (opcional)"
                        setText(reg.observacao)
                        setTextColor(Color.WHITE)
                        setHintTextColor(Color.LTGRAY)
                        textSize = 12f
                    }
                    val linha = LinearLayout(activity).apply {
                        orientation = LinearLayout.HORIZONTAL
                        gravity = Gravity.CENTER
                    }
                    fun btnNota(n: NotaTomada) = Button(activity).apply {
                        text = "${n.icone} ${n.rotulo}"
                        textSize = 11f
                        setOnClickListener {
                            g.classificar(reg.numero, n)
                            g.observar(reg.numero, obs.text.toString())
                            pasta?.let { g.salvar(it) }
                            titulo.text = "${reg.nota.icone} #${"%02d".format(reg.numero)} · ${reg.personagem} / ${reg.acao} (${reg.cena})\n${reg.quadros} quadros · ${"%.1f".format(reg.duracaoSeg)} s · ${reg.nota.rotulo}"
                            aoAlterar()
                        }
                        layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
                    }
                    linha.addView(btnNota(NotaTomada.BOA))
                    linha.addView(btnNota(NotaTomada.REPETIR))
                    linha.addView(btnNota(NotaTomada.DESCARTAR))
                    cartao.addView(titulo)
                    cartao.addView(obs)
                    cartao.addView(linha)
                    if (aoReplay != null && pasta != null) {
                        cartao.addView(Button(activity).apply {
                            text = "▶ REPLAY / CORTE IN-OUT"
                            textSize = 11f
                            setOnClickListener { aoReplay(reg) }
                        })
                    }
                    col.addView(cartao)
                }
            }
            AlertDialog.Builder(activity)
                .setTitle("📋 Tomadas da sessão (${g.resumoContagem()})")
                .setView(ScrollView(activity).apply { addView(col) })
                .setPositiveButton("Fechar") { _, _ -> aoAlterar() }
                .show()
        }
    }
}
