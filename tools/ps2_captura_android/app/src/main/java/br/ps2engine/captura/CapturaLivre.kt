package br.ps2engine.captura

import android.Manifest
import android.content.pm.PackageManager
import android.graphics.Color
import android.graphics.Typeface
import android.media.AudioManager
import android.media.ToneGenerator
import android.net.wifi.WifiManager
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.view.Gravity
import android.view.ViewGroup
import android.view.WindowManager
import android.widget.Button
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import androidx.activity.ComponentActivity
import androidx.camera.view.PreviewView
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/**
 * (05/11/2026) O temporizador antes da foto ou da gravação: 3, 5, 10 ou 12 segundos (o padrão é 3), com o número grande
 * na tela, a voz contando os 3 últimos e um bipe alto a cada segundo. Serve à tela livre e ao Filme 3D.
 */
object Temporizador {
    val OPCOES = intArrayOf(3, 5, 10, 12)

    /** A próxima opção depois de [s] (volta ao começo depois da última). */
    fun proximo(s: Int): Int = OPCOES[(OPCOES.indexOf(s) + 1).mod(OPCOES.size)]

    /** O que a voz fala no segundo [restam] (só os 3 últimos e o começo; o resto é o bipe). */
    fun fala(restam: Int, total: Int): String? = when {
        restam == total -> "Em $total segundos."
        restam in 1..3 -> restam.toString()
        else -> null
    }

    /** Conta de [segundos] até zero e chama [fim]. Devolve como cancelar. */
    fun contar(segundos: Int, numero: TextView, voz: Voz?, fim: () -> Unit): () -> Unit {
        val h = Handler(Looper.getMainLooper())
        val bipe = runCatching { ToneGenerator(AudioManager.STREAM_MUSIC, ToneGenerator.MAX_VOLUME) }.getOrNull()
        var restam = segundos
        var cancelado = false
        val passo = object : Runnable {
            override fun run() {
                if (cancelado) return
                if (restam == 0) {
                    numero.visibility = android.view.View.GONE
                    bipe?.startTone(ToneGenerator.TONE_PROP_BEEP2, 350)
                    h.postDelayed({ bipe?.release() }, 600)
                    fim()
                    return
                }
                numero.visibility = android.view.View.VISIBLE
                numero.text = restam.toString()
                fala(restam, segundos)?.let { voz?.falar(it) } ?: bipe?.startTone(ToneGenerator.TONE_PROP_BEEP, 150)
                restam--
                h.postDelayed(this, 1000)
            }
        }
        h.post(passo)
        return {
            cancelado = true
            numero.visibility = android.view.View.GONE
            bipe?.release()
        }
    }
}

/** (05/11/2026) O fundo da sala, para o PC recortar a pessoa pela cor da parede além do recorte do MediaPipe. */
enum class FundoSala(val codigo: String, val texto: String) {
    NENHUM("", "QUALQUER"), BRANCO("branco", "PAREDE BRANCA"), VERDE("verde", "PAREDE VERDE");

    fun proximo(): FundoSala = entries[(ordinal + 1) % entries.size]
}

/**
 * (05/11/2026) A tela 📷 Fotos e vídeo, nos dois modos (o Modelo 3D e o Filme 3D): a câmera traseira ou a selfie, a foto
 * na maior resolução do sensor ou o vídeo na maior qualidade (4K no A52s), a série de fotos (uma a cada 2 s, para a pessoa
 * girar devagar na frente da câmera parada: o Modelo 3D pelas fotos), o temporizador de 3, 5, 10 ou 12 s antes, e o
 * fundo da sala (a parede branca ou a verde). No Modelo 3D, as fotos saem no formato do jeito 1 sem o ARCore
 * (fotogrametria/fotos e o poses.json), que a fotogrametria do PC lê como lê a webcam; os vídeos ficam em videos/.
 */
class CapturaLivreActivity : ComponentActivity() {
    private enum class Tipo(val texto: String) { FOTO("📷 FOTO"), SERIE("🔁 SÉRIE DE FOTOS"), VIDEO("🎥 VÍDEO") }

    private lateinit var tela: PreviewView
    private lateinit var status: TextView
    private lateinit var numero: TextView
    private lateinit var altura: EditText
    private lateinit var botaoLente: Button
    private lateinit var botaoTipo: Button
    private lateinit var botaoTempo: Button
    private lateinit var botaoFundo: Button
    private lateinit var botaoDisparar: Button
    private var camera: CameraSessao? = null
    private var voz: Voz? = null
    private var envio: Envio? = null
    private val h = Handler(Looper.getMainLooper())
    private lateinit var modo: ModoApp
    private var lente = Lente.TRASEIRA
    private var tipo = Tipo.FOTO
    private var segundos = 3
    private var fundo = FundoSala.NENHUM
    private var pasta: File? = null
    private var fotos = 0
    private var videos = 0
    private var gravando = false
    private var cancelarContagem: (() -> Unit)? = null
    private var serie: Runnable? = null
    private var qualidade = "?"
    private val lista = JSONArray()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        modo = ModoApp.doTipo(intent.getStringExtra(ChecklistActivity.EXTRA_MODO))
        if (modo == ModoApp.FILME_3D) tipo = Tipo.VIDEO
        montarTela()
        voz = VozSistema(this) { ok -> if (ok) runOnUiThread { voz?.falar(textoAbertura()) } }
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED ||
            checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED)
            requestPermissions(arrayOf(Manifest.permission.CAMERA, Manifest.permission.RECORD_AUDIO), 1)
        else ligar()
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) ligar()
    }

    private fun textoAbertura() = if (modo == ModoApp.MODELO_3D)
        "Fotos e vídeo do modelo 3D. Escolha a câmera traseira ou a selfie, a foto, a série ou o vídeo, e o tempo antes. Na série, gire devagar, uma volta inteira."
    else "Vídeo do filme 3D. Escolha a câmera e o tempo antes, e toque em disparar."

    private fun botao(t: String, cor: Int = Color.rgb(49, 50, 68), acao: () -> Unit) = Button(this).apply {
        text = t; textSize = 14f; isAllCaps = false; setTextColor(Color.WHITE); setBackgroundColor(cor)
        setOnClickListener { acao() }
    }

    private fun montarTela() {
        tela = PreviewView(this)
        status = TextView(this).apply { setTextColor(Color.WHITE); setBackgroundColor(0x99000000.toInt()); textSize = 14f; setPadding(20, 12, 20, 12) }
        numero = TextView(this).apply {
            textSize = 160f; setTextColor(Color.WHITE); typeface = Typeface.DEFAULT_BOLD; gravity = Gravity.CENTER
            setShadowLayer(24f, 0f, 0f, Color.BLACK); visibility = android.view.View.GONE
        }
        altura = EditText(this).apply {
            setText("1.75"); hint = "altura da pessoa (m)"; setTextColor(Color.WHITE); setHintTextColor(Color.LTGRAY)
            inputType = android.text.InputType.TYPE_CLASS_NUMBER or android.text.InputType.TYPE_NUMBER_FLAG_DECIMAL
        }
        botaoLente = botao("") { trocarLente() }
        botaoTipo = botao("") { trocarTipo() }
        botaoTempo = botao("") { segundos = Temporizador.proximo(segundos); atualizar() }
        botaoFundo = botao("") { fundo = fundo.proximo(); atualizar(); dizerFundo() }
        botaoDisparar = botao("", Color.rgb(203, 74, 110)) { disparar() }.apply { textSize = 20f; minHeight = 160 }
        val linha1 = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            listOf(botaoLente, botaoTipo).forEach { addView(it, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { setMargins(4, 4, 4, 4) }) }
        }
        val linha2 = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            listOf(botaoTempo, botaoFundo).forEach { addView(it, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { setMargins(4, 4, 4, 4) }) }
        }
        val linha3 = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            addView(botao("📡 MANDAR AO PC", Color.rgb(30, 102, 145)) { mandar() }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { setMargins(4, 4, 4, 4) })
            addView(altura, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 0.7f))
            addView(botao("VOLTAR") { finish() }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 0.6f).apply { setMargins(4, 4, 4, 4) })
        }
        val painel = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(0xCC181825.toInt())
            setPadding(12, 12, 12, 12)
            addView(linha1); addView(linha2)
            addView(botaoDisparar, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { setMargins(4, 8, 4, 8) })
            addView(linha3)
        }
        setContentView(FrameLayout(this).apply {
            addView(tela, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(numero, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
            addView(status, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.TOP))
            addView(painel, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.BOTTOM))
        })
        atualizar()
    }

    private fun atualizar() {
        botaoLente.text = if (lente == Lente.FRONTAL) "🤳 SELFIE" else "📷 TRASEIRA"
        botaoTipo.text = tipo.texto
        botaoTempo.text = "⏱ $segundos s antes"
        botaoFundo.text = "🧱 FUNDO: ${fundo.texto}"
        botaoDisparar.text = when {
            gravando && tipo == Tipo.VIDEO -> "■ PARAR O VÍDEO"
            gravando && tipo == Tipo.SERIE -> "■ PARAR A SÉRIE"
            cancelarContagem != null -> "✖ CANCELAR"
            else -> "● DISPARAR (${tipo.texto.substringAfter(' ').lowercase()})"
        }
        val modoTexto = if (modo == ModoApp.MODELO_3D) "🧍 Modelo 3D" else "🎬 Filme 3D"
        status.text = "$modoTexto · ${if (lente == Lente.FRONTAL) "selfie" else "traseira"} · ${if (tipo == Tipo.VIDEO) "vídeo" else "foto"} $qualidade · $fotos foto(s), $videos vídeo(s)"
    }

    private fun dizerFundo() {
        voz?.falar(when (fundo) {
            FundoSala.BRANCO -> "Parede branca. A pessoa de roupa escura ou colorida, longe da parede, sem sombra nela."
            FundoSala.VERDE -> "Parede verde. Sem roupa verde. A pessoa longe da parede, com luz forte e igual."
            FundoSala.NENHUM -> "Fundo qualquer. O computador recorta a pessoa sozinho."
        })
    }

    private fun ligar() {
        val c = camera ?: CameraSessao(this, this, tela) { it.close() }.also { camera = it }
        qualidade = "…"
        atualizar()
        c.ligarLivre(lente, tipo != Tipo.VIDEO) { q -> qualidade = q; atualizar() }
    }

    private fun trocarLente() {
        if (gravando) return
        lente = if (lente == Lente.TRASEIRA) Lente.FRONTAL else Lente.TRASEIRA
        ligar()
        voz?.falar(if (lente == Lente.FRONTAL) "Selfie." else "Câmera traseira.")
    }

    private fun trocarTipo() {
        if (gravando) return
        val opcoes = if (modo == ModoApp.MODELO_3D) Tipo.entries else listOf(Tipo.VIDEO, Tipo.FOTO)
        tipo = opcoes[(opcoes.indexOf(tipo) + 1) % opcoes.size]
        ligar()
    }

    private fun raiz(): File = pasta ?: File(getExternalFilesDir(null),
        "sessoes/${if (modo == ModoApp.MODELO_3D) "modelo" else "filme"}_livre_" + SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date())).also {
        File(it, "fotogrametria/fotos").mkdirs()
        File(it, "videos").mkdirs()
        pasta = it
    }

    private fun disparar() {
        cancelarContagem?.let { it(); cancelarContagem = null; atualizar(); return }
        if (gravando) return parar()
        cancelarContagem = Temporizador.contar(segundos, numero, voz) {
            cancelarContagem = null
            when (tipo) {
                Tipo.FOTO -> foto()
                Tipo.SERIE -> comecarSerie()
                Tipo.VIDEO -> comecarVideo()
            }
            atualizar()
        }
        atualizar()
    }

    private fun foto(depois: () -> Unit = {}) {
        val c = camera ?: return
        val nome = "f_%03d.jpg".format(fotos)
        val arq = File(raiz(), "fotogrametria/fotos/$nome")
        c.fotografar(arq) { ok ->
            runOnUiThread {
                if (ok) {
                    fotos++
                    val dims = Midia.medir(arq)
                    lista.put(JSONObject().put("arquivo", "fotogrametria/fotos/$nome").put("lente", if (lente == Lente.FRONTAL) "selfie" else "traseira")
                        .put("t", System.currentTimeMillis() / 1000.0).apply { dims?.forEach { (k, v) -> put(k, v) } })
                } else status.text = "✖ A foto falhou."
                atualizar()
                depois()
            }
        }
    }

    private fun comecarSerie() {
        gravando = true
        voz?.falar("Série. Gire devagar.")
        val r = object : Runnable {
            override fun run() {
                if (!gravando) return
                foto { if (gravando) h.postDelayed(this, 2000) }
            }
        }
        serie = r
        h.post(r)
    }

    private fun comecarVideo() {
        val c = camera ?: return
        val arq = File(raiz(), "videos/v_%02d.mp4".format(videos + 1))
        c.gravarComAudio(arq)
        gravando = true
        voz?.falar("Gravando.")
    }

    private fun parar() {
        if (tipo == Tipo.VIDEO) {
            camera?.pararGravacao()
            videos++
            voz?.falar("Vídeo salvo.")
        } else {
            serie?.let { h.removeCallbacks(it) }
            serie = null
            voz?.falar("$fotos fotos.")
        }
        gravando = false
        atualizar()
    }

    /** O poses.json do jeito 1 sem o ARCore (a fotogrametria lê como a webcam): a lente pela foto e a lista das fotos. */
    private fun gravarPoses(r: File) {
        if (fotos == 0) return
        val primeira = lista.optJSONObject(0)
        val w = primeira?.optInt("largura", 0) ?: 0
        val hh = primeira?.optInt("altura", 0) ?: 0
        if (w <= 0 || hh <= 0) return
        val f = camera?.focalEmPixels(w, hh) ?: (maxOf(w, hh) * 0.8f)
        val poses = JSONObject().put("versao", 1).put("jeito", "fotos").put("arcore", false)
            .put("intrinsecos", JSONObject().put("fx", f.toDouble()).put("fy", f.toDouble()).put("cx", w / 2.0).put("cy", hh / 2.0).put("largura", w).put("altura", hh))
            .put("centro", JSONArray(listOf(0, 0, 0))).put("fotos", lista)
        File(r, "fotogrametria/poses.json").writeText(poses.toString(1))
    }

    private fun mandar() {
        if (gravando) parar()
        val r = pasta ?: return run { status.text = "Nada gravado ainda." }
        gravarPoses(r)
        envio?.fechar()
        val man = Manifesto.montar(r, if (modo == ModoApp.MODELO_3D) Manifesto.MODO_VOLTA else Manifesto.MODO_FILME3D, false, Build.MODEL,
            alturaPessoa = altura.text.toString().toFloatOrNull() ?: 1.75f, esqueleto = "", tipo = modo,
            jeito = if (modo == ModoApp.MODELO_3D) Jeito.VOLTA else null, medir = Midia::medir)
            .put("captura_livre", true).put("fundo", fundo.codigo).put("lente", if (lente == Lente.FRONTAL) "selfie" else "traseira")
        val e = Envio(this, r)
        e.abrirManifesto(man)
        envio = e
        val ip = (applicationContext.getSystemService(WIFI_SERVICE) as WifiManager).connectionInfo.ipAddress
        val ipTexto = "%d.%d.%d.%d".format(ip and 0xff, ip shr 8 and 0xff, ip shr 16 and 0xff, ip shr 24 and 0xff)
        status.text = "WI-FI: $ipTexto:${Envio.PORTA} · código ${e.codigo} (digite no Studio) · $fotos foto(s), $videos vídeo(s)"
        voz?.falar("Pronto para mandar. O código está na tela.")
    }

    override fun onDestroy() {
        cancelarContagem?.invoke()
        serie?.let { h.removeCallbacks(it) }
        envio?.fechar()
        camera?.desligar()
        voz?.parar()
        super.onDestroy()
    }
}
