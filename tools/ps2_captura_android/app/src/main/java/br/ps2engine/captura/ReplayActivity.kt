package br.ps2engine.captura

import android.app.Activity
import android.content.Intent
import android.graphics.Color
import android.net.Uri
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.Button
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.SeekBar
import android.widget.TextView
import android.widget.VideoView
import java.io.File

/**
 * ▶ **Replay instantâneo & corte In/Out** no próprio celular:
 * - Se existir o MP4 de referência (`tomadas/<nome>_ref.mp4`), toca com `VideoView`;
 * - Caso contrário, reproduz o esqueleto 3D em blocos (`BlocosView`) direto do arquivo `.psmov3d`!
 * Permite marcar **[ IN** e **OUT ]** e classificar (**★ Boa / ↻ Repetir / ✖ Descartar**), gravando tudo
 * direto em `tomadas/claquete.json`.
 */
class ReplayActivity : Activity() {
    companion object {
        const val EXTRA_PASTA = "pasta"
        const val EXTRA_NUMERO = "numero"
    }

    private lateinit var video: VideoView
    private lateinit var blocos: BlocosView
    private lateinit var status: TextView
    private lateinit var tempoTxt: TextView
    private lateinit var seek: SeekBar
    private lateinit var btnPlay: Button
    private lateinit var btnModo: Button
    private var temVideo = false

    private val handler = Handler(Looper.getMainLooper())
    private var pastaSessao: File? = null
    private var claquete = GerenciadorClaquete()
    private var numeroTomada = 0
    private var quadros3d: List<QuadroFilme> = emptyList()
    private var usandoVideo = false
    private var tocando = false
    private var duracaoMs = 1000
    private var posMs = 0
    private var inSeg = 0f
    private var outSeg = -1f

    private val tick = object : Runnable {
        override fun run() {
            if (!tocando) return
            if (usandoVideo) {
                posMs = video.currentPosition
                val fimMs = if (outSeg >= 0f) (outSeg * 1000f).toInt() else duracaoMs
                if (posMs >= fimMs) {
                    val iniMs = (inSeg * 1000f).toInt().coerceIn(0, duracaoMs)
                    video.seekTo(iniMs)
                    posMs = iniMs
                }
            } else {
                posMs += 33
                val fimMs = if (outSeg >= 0f) (outSeg * 1000f).toInt() else duracaoMs
                if (posMs >= fimMs) posMs = (inSeg * 1000f).toInt().coerceIn(0, duracaoMs)
                mostrarQuadro3d(posMs / 1000f)
            }
            seek.progress = posMs.coerceIn(0, seek.max)
            atualizarTempo()
            handler.postDelayed(this, 33)
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val pStr = intent.getStringExtra(EXTRA_PASTA) ?: return finish()
        numeroTomada = intent.getIntExtra(EXTRA_NUMERO, 0)
        val pasta = File(pStr)
        pastaSessao = pasta

        val claqArq = File(pasta, "tomadas/claquete.json")
        if (claqArq.isFile) {
            runCatching { claquete = GerenciadorClaquete.deJson(claqArq.readText()) }
        }
        val reg = claquete.tomadas.firstOrNull { it.numero == numeroTomada } ?: return finish()
        inSeg = reg.corteInicioSeg
        outSeg = reg.corteFimSeg

        montarTela(reg)

        val mp4 = if (reg.videoRef.isNotBlank()) File(pasta, reg.videoRef) else null
        temVideo = mp4 != null && mp4.isFile && mp4.length() > 1024
        val psmov = File(pasta, reg.arquivo)

        // Carrega SEMPRE o esqueleto 3D do .psmov3d para permitir alternar na hora entre MP4 e "Só Palitos"
        Thread {
            val lido = runCatching { LerPsmov3d.ler(psmov).quadros }.getOrDefault(emptyList())
            runOnUiThread {
                quadros3d = lido
                if (!temVideo) {
                    val durS = if (lido.size >= 2) (lido.last().t - lido.first().t).coerceAtLeast(0.1f) else reg.duracaoSeg.coerceAtLeast(0.1f)
                    duracaoMs = (durS * 1000f).toInt()
                    seek.max = duracaoMs
                    mostrarQuadro3d(inSeg)
                    atualizarTempo()
                    if (lido.isNotEmpty()) alternarPlay(true)
                    else status.text = "Sem vídeo nem quadros 3D para reproduzir."
                }
            }
        }.start()

        if (temVideo && mp4 != null) {
            usandoVideo = true
            video.visibility = View.VISIBLE
            blocos.visibility = View.GONE
            btnModo.text = "🦴 PALITOS"
            btnModo.visibility = View.VISIBLE
            video.setVideoURI(Uri.fromFile(mp4))
            video.setOnPreparedListener { mp ->
                duracaoMs = mp.duration.coerceAtLeast(100)
                seek.max = duracaoMs
                val iniMs = (inSeg * 1000f).toInt().coerceIn(0, duracaoMs)
                video.seekTo(iniMs)
                mp.isLooping = true
                alternarPlay(true)
            }
        } else {
            usandoVideo = false
            video.visibility = View.GONE
            blocos.visibility = View.VISIBLE
            btnModo.visibility = View.GONE
        }
    }

    private fun botao(t: String, cor: Int = Color.rgb(49, 50, 68), txtCor: Int = Color.WHITE, acao: () -> Unit) =
        Estilo.botao(Button(this), cor, txtCor).apply {
            text = t; textSize = 11f; setPadding(12, 12, 12, 12)
            setOnClickListener { acao() }
        }

    private fun montarTela(reg: RegistroTomada) {
        video = VideoView(this)
        blocos = BlocosView(this)
        status = TextView(this).apply {
            setTextColor(Color.WHITE)
            setBackgroundColor(0xAA11111B.toInt())
            textSize = 13f
            setPadding(16, 10, 16, 10)
            text = "▶ Replay #${"%02d".format(reg.numero)} · ${reg.personagem} / ${reg.acao} (${reg.cena})"
        }
        tempoTxt = TextView(this).apply {
            setTextColor(Estilo.AMARELO)
            textSize = 12f
            gravity = Gravity.CENTER
            setPadding(0, 4, 0, 4)
        }
        seek = SeekBar(this).apply {
            setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
                override fun onProgressChanged(s: SeekBar?, p: Int, fromUser: Boolean) {
                    if (!fromUser) return
                    posMs = p
                    if (usandoVideo) video.seekTo(p) else mostrarQuadro3d(p / 1000f)
                    atualizarTempo()
                }
                override fun onStartTrackingTouch(s: SeekBar?) {}
                override fun onStopTrackingTouch(s: SeekBar?) {}
            })
        }
        btnPlay = botao("⏸ PAUSAR", Estilo.CIANO, Estilo.FUNDO) { alternarPlay(!tocando) }
        btnModo = botao("🦴 PALITOS", Estilo.AMARELO, Estilo.FUNDO) { alternarModoVisual() }
        val rowPlay = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            listOf(
                btnPlay,
                btnModo,
                botao("[ IN") { inSeg = posMs / 1000f; if (outSeg in 0f..inSeg) outSeg = -1f; salvar(); atualizarTempo() },
                botao("OUT ]") { outSeg = posMs / 1000f; if (outSeg < inSeg) inSeg = 0f; salvar(); atualizarTempo() },
                botao("LIMPAR") { inSeg = 0f; outSeg = -1f; salvar(); atualizarTempo() },
            ).forEach { addView(it, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { setMargins(4, 4, 4, 4) }) }
        }
        val rowNotas = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            listOf(
                botao("★ BOA", Color.rgb(30, 120, 72)) { classificar(NotaTomada.BOA) },
                botao("↻ REPETIR", Color.rgb(160, 120, 30)) { classificar(NotaTomada.REPETIR) },
                botao("✖ DESCARTAR", Color.rgb(150, 45, 55)) { classificar(NotaTomada.DESCARTAR) },
                botao("OK") { finish() },
            ).forEach { addView(it, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { setMargins(4, 4, 4, 4) }) }
        }
        val painel = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(0xD8181825.toInt())
            setPadding(12, 8, 12, 14)
            addView(tempoTxt)
            addView(seek)
            addView(rowPlay)
            addView(rowNotas)
        }
        setContentView(FrameLayout(this).apply {
            setBackgroundColor(Color.BLACK)
            addView(video, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT, Gravity.CENTER))
            addView(blocos, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(status, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.TOP))
            addView(painel, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.BOTTOM))
        })
    }

    private fun alternarModoVisual() {
        if (!temVideo) return
        usandoVideo = !usandoVideo
        if (usandoVideo) {
            video.visibility = View.VISIBLE
            blocos.visibility = View.GONE
            btnModo.text = "🦴 PALITOS"
            video.seekTo(posMs)
            if (tocando) video.start()
        } else {
            video.pause()
            video.visibility = View.GONE
            blocos.visibility = View.VISIBLE
            btnModo.text = "🎞 VÍDEO"
            mostrarQuadro3d(posMs / 1000f)
        }
        atualizarTempo()
    }

    private fun mostrarQuadro3d(tSeg: Float) {
        if (quadros3d.isEmpty()) return
        val t0 = quadros3d.first().t
        val alvo = t0 + tSeg
        val q = quadros3d.minByOrNull { kotlin.math.abs(it.t - alvo) } ?: return
        q.corpo?.let { blocos.mostrar(it) }
    }

    private fun alternarPlay(ligar: Boolean) {
        tocando = ligar
        btnPlay.text = if (ligar) "⏸ PAUSAR" else "▶ TOCAR"
        if (ligar) {
            if (usandoVideo) video.start()
            handler.removeCallbacks(tick)
            handler.post(tick)
        } else {
            if (usandoVideo) video.pause()
            handler.removeCallbacks(tick)
        }
    }

    private fun atualizarTempo() {
        val outTxt = if (outSeg >= 0f) "${"%.1f".format(outSeg)}s" else "${"%.1f".format(duracaoMs / 1000f)}s"
        val modo = if (usandoVideo) "MP4" else "3D"
        tempoTxt.text = "$modo · ${"%.1f".format(posMs / 1000f)}s / ${"%.1f".format(duracaoMs / 1000f)}s · Corte: ${"%.1f".format(inSeg)}s → $outTxt"
    }

    private fun salvar() {
        claquete.definirCorte(numeroTomada, inSeg, outSeg)
        pastaSessao?.let { claquete.salvar(it) }
        setResult(RESULT_OK)
    }

    private fun classificar(n: NotaTomada) {
        claquete.classificar(numeroTomada, n)
        pastaSessao?.let { claquete.salvar(it) }
        setResult(RESULT_OK)
        status.text = "${n.icone} Tomada #${"%02d".format(numeroTomada)} marcada como ${n.rotulo}!"
    }

    override fun onPause() {
        super.onPause()
        alternarPlay(false)
    }

    override fun onDestroy() {
        handler.removeCallbacks(tick)
        super.onDestroy()
    }
}
