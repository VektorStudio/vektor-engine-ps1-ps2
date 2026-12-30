package br.ps2engine.captura

import android.app.Activity
import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import android.view.Gravity
import android.view.ViewGroup
import android.graphics.drawable.GradientDrawable
import android.widget.Button
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView

/**
 * (05/11/2026) As cores e os cantos do app: o azul-escuro do fundo, os cartões, os botões arredondados com a cor do modo.
 */
object Estilo {
    val FUNDO = Color.rgb(17, 17, 27)
    val CARTAO = Color.rgb(30, 30, 46)
    val CIANO = Color.rgb(137, 220, 235)
    val ROSA = Color.rgb(245, 194, 231)
    val AMARELO = Color.rgb(249, 226, 175)

    fun arredondado(cor: Int, raio: Float = 36f, borda: Int? = null) = GradientDrawable().apply {
        setColor(cor)
        cornerRadius = raio
        borda?.let { setStroke(4, it) }
    }

    fun degrade() = GradientDrawable(GradientDrawable.Orientation.TOP_BOTTOM, intArrayOf(Color.rgb(24, 24, 48), FUNDO))

    /** Um botão arredondado na cor dada. */
    fun botao(b: Button, cor: Int, texto: Int = FUNDO): Button = b.apply {
        background = arredondado(cor, 28f)
        setTextColor(texto)
        isAllCaps = false
        setPadding(24, 20, 24, 20)
    }
}

/**
 * A abertura do app (item 57): dois cartões grandes, 🧍 Modelo 3D e 🎬 Filme 3D, cada um com a arte dele (05/11/2026,
 * as imagens dos agy) e o botão. Cada um abre a tela do modo ([ModoActivity]) com o passo a passo, a voz, o checklist e
 * o manual dele.
 */
class InicioActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val col = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            gravity = Gravity.CENTER_HORIZONTAL
            setPadding(40, 56, 40, 56)
        }
        col.addView(ImageView(this).apply {
            setImageResource(R.mipmap.ic_launcher_round)
            adjustViewBounds = true
        }, LinearLayout.LayoutParams(220, 220))
        col.addView(TextView(this).apply {
            text = "PS2Scan3D"
            textSize = 30f
            typeface = android.graphics.Typeface.DEFAULT_BOLD
            gravity = Gravity.CENTER
            setTextColor(Estilo.CIANO)
            setPadding(0, 16, 0, 0)
        })
        col.addView(TextView(this).apply {
            text = "O que você vai capturar hoje?"
            textSize = 18f
            gravity = Gravity.CENTER
            setTextColor(Color.rgb(205, 214, 244))
            setPadding(0, 4, 0, 32)
        })
        fun cartao(modo: ModoApp, arte: Int, cor: Int, sub: String) = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = Estilo.arredondado(Estilo.CARTAO, 40f, cor)
            setPadding(20, 20, 20, 24)
            val abrir = { startActivity(Intent(this@InicioActivity, ModoActivity::class.java).putExtra(ChecklistActivity.EXTRA_MODO, modo.tipo)) }
            addView(ImageView(this@InicioActivity).apply {
                setImageResource(arte)
                adjustViewBounds = true
                scaleType = ImageView.ScaleType.FIT_CENTER
                background = Estilo.arredondado(Color.BLACK, 28f)
                clipToOutline = true
                setOnClickListener { abrir() }
            }, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))
            addView(Estilo.botao(Button(this@InicioActivity), cor).apply {
                text = "${modo.titulo}\n$sub"
                textSize = 19f
                setOnClickListener { abrir() }
            }, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { setMargins(0, 18, 0, 0) })
        }
        val lp = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { setMargins(0, 16, 0, 24) }
        // Novo bloco unificado: captura de movimentos, animações, rosto, mãos, áudio, câmera e ao vivo em um só lugar
        val cartaoEstudio = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = Estilo.arredondado(Estilo.CARTAO, 40f, Estilo.AMARELO)
            setPadding(24, 24, 24, 24)
            val abrirEstudio = { startActivity(Intent(this@InicioActivity, EstudioCompletoActivity::class.java)) }
            addView(TextView(this@InicioActivity).apply {
                text = "🎛 Estúdio Completo (Tudo em Um)"
                textSize = 21f
                typeface = android.graphics.Typeface.DEFAULT_BOLD
                setTextColor(Estilo.AMARELO)
                gravity = Gravity.CENTER
                setOnClickListener { abrirEstudio() }
            })
            addView(TextView(this@InicioActivity).apply {
                text = "Corpo (32 pts) · mãos (21×2) · rosto (52 feições + íris) · câmera ARCore · áudio · fotos · gravação .PSMOV3D · transmissão ao vivo pro PC"
                textSize = 14f
                setTextColor(Color.rgb(205, 214, 244))
                gravity = Gravity.CENTER
                setPadding(0, 10, 0, 16)
                setOnClickListener { abrirEstudio() }
            })
            addView(Estilo.botao(Button(this@InicioActivity), Estilo.AMARELO).apply {
                text = "▶ ABRIR ESTÚDIO COMPLETO"
                textSize = 18f
                setOnClickListener { abrirEstudio() }
            }, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))
        }
        col.addView(cartaoEstudio, lp)
        // Atalho direto para a Câmera Virtual de Cinema (VCam 60 fps, ARCore sem IA)
        col.addView(Estilo.botao(Button(this), Estilo.CARTAO, Estilo.AMARELO).apply {
            text = "🎥 Câmera Virtual (VCam 60 fps)\nARCore sem IA · slider X/Y/Z · suavização · ao vivo"
            textSize = 15f
            background = Estilo.arredondado(Estilo.CARTAO, 28f, Estilo.AMARELO)
            setOnClickListener { startActivity(Intent(this@InicioActivity, VCamActivity::class.java)) }
        }, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { setMargins(0, 0, 0, 20) })
        // Atalho direto para o modo ADR Facial & Voz em Close (50 cm)
        col.addView(Estilo.botao(Button(this), Estilo.CARTAO, Estilo.ROSA).apply {
            text = "🎙 ADR Facial & Voz (Close 50 cm)\nSó rosto (52 feições + íris) + áudio para mesclar no PC"
            textSize = 15f
            background = Estilo.arredondado(Estilo.CARTAO, 28f, Estilo.ROSA)
            setOnClickListener { startActivity(Intent(this@InicioActivity, AdrFacialActivity::class.java)) }
        }, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { setMargins(0, 0, 0, 20) })
        col.addView(cartao(ModoApp.MODELO_3D, R.drawable.cartao_modelo3d, Estilo.CIANO, "fotos e vídeo de todos os lados: um 3D exato da pessoa"), lp)
        col.addView(cartao(ModoApp.FILME_3D, R.drawable.cartao_filme3d, Estilo.ROSA, "falas e movimentos: o personagem age igual no PC"), lp)
        // Verificação de atualizações direto do PC via Wi-Fi
        val (vCode, vName) = Atualizacao.versaoLocal(this)
        col.addView(Estilo.botao(Button(this), Estilo.CARTAO, Estilo.CIANO).apply {
            text = "🔄 Verificar atualizações (PC via Wi-Fi)\nversão instalada: v$vName (build $vCode)"
            textSize = 15f
            background = Estilo.arredondado(Estilo.CARTAO, 28f, Estilo.CIANO)
            setOnClickListener { Atualizacao.mostrarDialogo(this@InicioActivity) }
        }, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { setMargins(0, 8, 0, 24) })
        setContentView(ScrollView(this).apply { background = Estilo.degrade(); addView(col) })
    }
}

/**
 * A tela de um modo: o passo a passo numerado (a voz lê ao abrir), os botões de começar (no Modelo 3D, um por jeito), o
 * checklist e o manual daquele modo.
 */
class ModoActivity : Activity() {
    private var voz: Voz? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val modo = ModoApp.doTipo(intent.getStringExtra(ChecklistActivity.EXTRA_MODO))
        val col = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(32, 32, 32, 32)
        }
        fun texto(t: String, tam: Float = 15f, cor: Int = Color.WHITE) = TextView(this).apply { text = t; textSize = tam; setTextColor(cor); setPadding(0, 8, 0, 8) }
        val corModo = if (modo == ModoApp.MODELO_3D) Estilo.CIANO else Estilo.ROSA
        // os botões de começar e o das fotos na cor do modo; os outros no cinza-azulado do cartão
        fun botao(t: String, acao: () -> Unit): Button {
            val destaque = t.startsWith("▶") || t.startsWith("📷")
            return Estilo.botao(Button(this), if (destaque) corModo else Estilo.CARTAO, if (destaque) Estilo.FUNDO else Color.WHITE).apply {
                text = t; textSize = 16f; setOnClickListener { acao() }
                layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { setMargins(0, 8, 0, 8) }
            }
        }
        fun abrir(c: Class<*>, jeito: Jeito?) = startActivity(Intent(this, c).putExtra(ChecklistActivity.EXTRA_MODO, modo.tipo)
            .putExtra(ChecklistActivity.EXTRA_JEITO, jeito?.codigo))
        col.addView(texto(modo.titulo, 26f, corModo).apply { typeface = android.graphics.Typeface.DEFAULT_BOLD })
        val jeitos = if (modo == ModoApp.MODELO_3D) listOf(Jeito.VOLTA, Jeito.TRIPE, Jeito.OBJETO) else listOf(null)
        for (j in jeitos) {
            val g = Guias.de(modo, j)
            if (j != null) col.addView(texto(j.titulo, 18f, Color.YELLOW))
            g.passos.forEachIndexed { i, p -> col.addView(texto("${i + 1}. $p")) }
            col.addView(botao(if (j == null) "▶ COMEÇAR A GRAVAR" else "▶ COMEÇAR (${j.titulo.substringBefore(':')})") {
                when (j) {
                    null -> abrir(Filme3dActivity::class.java, null)
                    Jeito.VOLTA, Jeito.OBJETO -> abrir(ModeloVoltaActivity::class.java, j)
                    Jeito.TRIPE -> abrir(MainActivity::class.java, j)
                }
            })
            col.addView(botao("CHECKLIST") { abrir(ChecklistActivity::class.java, j) })
            col.addView(botao("MANUAL") { abrir(ManualActivity::class.java, j) })
            col.addView(botao("🔊 OUVIR O PASSO A PASSO") { voz?.falar(g.fala(modo.titulo + (if (j != null) ", ${j.titulo}" else ""))) })
        }
        // (05/11/2026) as fotos e o vídeo livres, nos dois modos: a traseira ou a selfie, na qualidade máxima, com o temporizador
        col.addView(texto("📷 Fotos e vídeo livres", 18f, Color.YELLOW))
        col.addView(texto(if (modo == ModoApp.MODELO_3D) "A câmera traseira ou a selfie, a foto na resolução máxima, a série (você gira na frente do celular parado) ou o vídeo em 4K, com 3, 5, 10 ou 12 segundos antes."
            else "O vídeo em 4K pela traseira ou pela selfie, com 3, 5, 10 ou 12 segundos antes."))
        col.addView(botao("📷 FOTOS E VÍDEO (TRASEIRA OU SELFIE)") { abrir(CapturaLivreActivity::class.java, null) })
        col.addView(botao("VOLTAR") { finish() })
        setContentView(ScrollView(this).apply { background = Estilo.degrade(); addView(col) })
        // a voz lê o passo a passo do modo ao abrir (no Modelo 3D, o do jeito 1, o primeiro da tela)
        voz = VozSistema(this) { pronta -> if (pronta) runOnUiThread { voz?.falar(Guias.de(modo, jeitos.first()).fala(modo.titulo)) } }
    }

    override fun onDestroy() {
        voz?.parar()
        super.onDestroy()
    }
}
