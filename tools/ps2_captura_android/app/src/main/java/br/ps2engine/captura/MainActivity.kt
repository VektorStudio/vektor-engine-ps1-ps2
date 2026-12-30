package br.ps2engine.captura

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Color
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.net.wifi.WifiManager
import android.os.Build
import android.os.Bundle
import android.os.SystemClock
import android.text.InputType
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.WindowManager
import android.widget.Button
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import androidx.activity.ComponentActivity
import androidx.camera.view.PreviewView
import java.io.File
import kotlin.math.atan2

/**
 * A tela de captura do Modelo 3D pelo jeito 2, o tripé (o Manual Técnico, cap. 2; o item 39b; desde o item 57 ela abre
 * pela tela do modo, não mais na abertura do app): o vídeo com as linhas dos ossos, o avatar em blocos (a tela
 * dividida, só o vídeo ou só o 3D) e os 7 botões:
 * 1 a câmera (traseira, frontal ou a webcam USB pelo OTG) · 2 o modo (1 isolar / 2 cena) · 3 o microfone externo e a marca
 * Ignore_Audio_Gear · 4 a grade do rosto · 5 escanear o ambiente (a sala vazia vira o fundo.jpg) · 6 iniciar a sessão
 * (depois disso, só a voz) · 7 o envio pelo Wi-Fi. Mais: o manual (o PDF do APK), o checklist, o Debug Wireframe Skin e o
 * modo da tela. Os pontos vão ao vivo para o Studio pela rede (a prévia).
 */
class MainActivity : ComponentActivity(), SensorEventListener {
    private lateinit var tela: PreviewView
    private lateinit var linhas: LinhasView
    private lateinit var blocos: BlocosView
    private lateinit var status: TextView
    private lateinit var info: TextView
    private lateinit var altura: EditText
    private lateinit var ipPc: EditText
    private lateinit var camera: CameraSessao
    private lateinit var audio: Audio
    private lateinit var voz: Voz
    private var comandos: ComandosVoz? = null
    private var analise: Analise? = null
    private var sessao: Sessao? = null
    private var envio: Envio? = null
    private val previa = PreviaUdp()
    private val roteiro = Roteiro()
    private var rodando = false
    @Volatile private var gravando = false
    private var modo = 1
    private var grade = false
    private var debugGrade = false
    private var ignorarFone: Boolean? = null // null = automático (ligado quando há fone ou lapela)
    private var modoTela = 0 // 0 dividida, 1 só vídeo, 2 só 3D
    @Volatile private var inclinacao = 0f
    @Volatile private var capturarFundo = false
    @Volatile private var ultimoT = 0f
    private var fundo: Bitmap? = null
    private val inicio = SystemClock.elapsedRealtime()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        montarTela()
        audio = Audio(this) { d -> runOnUiThread { info.text = "MIC: $d" } }
        voz = VozSistema(this)
        val faltam = listOfNotNull(Manifest.permission.CAMERA, Manifest.permission.RECORD_AUDIO,
            if (Build.VERSION.SDK_INT >= 31) Manifest.permission.BLUETOOTH_CONNECT else null)
            .filter { checkSelfPermission(it) != PackageManager.PERMISSION_GRANTED }
        if (faltam.isEmpty()) comecar() else requestPermissions(faltam.toTypedArray(), 1)
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (grantResults.all { it == PackageManager.PERMISSION_GRANTED }) comecar() else status.text = "Sem a câmera e o microfone o app não captura."
    }

    private fun botao(texto: String, acao: (Button) -> Unit): Button = Button(this).apply {
        text = texto
        textSize = 11f
        setOnClickListener { acao(this) }
    }

    private fun textoFone(): String = when (ignorarFone) {
        null -> "3 MIC: AUTO"
        true -> "3 IGNORAR FONE 3D: ON"
        false -> "3 IGNORAR FONE 3D: OFF"
    }

    private fun montarTela() {
        tela = PreviewView(this)
        linhas = LinhasView(this)
        blocos = BlocosView(this)
        status = TextView(this).apply { setTextColor(Color.WHITE); setBackgroundColor(0x88000000.toInt()); textSize = 14f; setPadding(16, 8, 16, 8) }
        info = TextView(this).apply { setTextColor(Color.YELLOW); textSize = 12f; setPadding(16, 4, 16, 4) }
        altura = EditText(this).apply { setText("1.75"); inputType = InputType.TYPE_CLASS_NUMBER or InputType.TYPE_NUMBER_FLAG_DECIMAL; hint = "sua altura (m)"; setTextColor(Color.WHITE) }
        ipPc = EditText(this).apply { hint = "IP do PC (vazio: toda a rede)"; setTextColor(Color.WHITE) }
        val video = FrameLayout(this).apply {
            addView(tela)
            addView(linhas)
        }
        val raiz = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
        raiz.addView(video, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
        raiz.addView(blocos, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
        val botoes = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            addView(botao("1 CAM: TRASEIRA") { b -> trocarLente(b) })
            addView(botao("2 MODO 1: ISOLAR") { b -> modo = 3 - modo; b.text = if (modo == 1) "2 MODO 1: ISOLAR" else "2 MODO 2: CENA" })
            addView(botao(textoFone()) { b ->
                ignorarFone = when (ignorarFone) { null -> true; true -> false; false -> null }
                b.text = textoFone()
                status.text = "Microfone: ${audio.dispositivo}" + if (ignorarAcessorios()) " · o PC apaga o fone e a lapela da malha" else ""
            })
            addView(botao("4 GRADE: OFF") { b -> grade = !grade; b.text = if (grade) "4 GRADE: ON" else "4 GRADE: OFF" })
            addView(botao("5 SCAN AMBIENTE") { escanear() })
            addView(botao("6 INICIAR SESSÃO") { iniciarSessao() })
            addView(botao("7 WI-FI") { abrirEnvio() })
            addView(botao("ZIP: QUICK SHARE / BT") { compartilharZip() })
            addView(botao("MANUAL") { startActivity(Intent(this@MainActivity, ManualActivity::class.java)
                .putExtra(ChecklistActivity.EXTRA_MODO, ModoApp.MODELO_3D.tipo).putExtra(ChecklistActivity.EXTRA_JEITO, Jeito.TRIPE.codigo)) })
            addView(botao("CHECKLIST") { startActivity(Intent(this@MainActivity, ChecklistActivity::class.java)
                .putExtra(ChecklistActivity.EXTRA_MODO, ModoApp.MODELO_3D.tipo).putExtra(ChecklistActivity.EXTRA_JEITO, Jeito.TRIPE.codigo)) })
            addView(botao("DEBUG GRADE: OFF") { b -> debugGrade = !debugGrade; b.text = if (debugGrade) "DEBUG GRADE: ON" else "DEBUG GRADE: OFF" })
            addView(botao("TELA") { trocarTela() })
            addView(altura)
            addView(ipPc)
            addView(botao("PRÉVIA NO PC") { previa.para(ipPc.text.toString()); status.text = "Prévia ao vivo para ${ipPc.text.toString().ifBlank { "toda a rede local" }}." })
            addView(botao("VOLTAR") { finish() })
        }
        val tudo = FrameLayout(this).apply {
            addView(raiz)
            addView(LinearLayout(this@MainActivity).apply {
                orientation = LinearLayout.VERTICAL
                addView(status)
                addView(info)
            }, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.TOP))
            addView(ScrollView(this@MainActivity).apply { addView(botoes) },
                FrameLayout.LayoutParams(360, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.END or Gravity.CENTER_VERTICAL))
        }
        setContentView(tudo)
        status.text = "🧍 Modelo 3D, jeito 2 (tripé): confira o checklist, escaneie o ambiente (5) e inicie a sessão (6)."
    }

    private fun ignorarAcessorios(): Boolean = ignorarFone ?: audio.temExterno

    private fun trocarLente(b: Button) {
        val prox = Lente.entries[(camera.lente.ordinal + 1) % Lente.entries.size]
        camera.ligar(prox, aviso = { msg -> runOnUiThread { status.text = msg; b.text = "1 CAM: ${camera.lente.texto}" } })
        b.text = "1 CAM: ${prox.texto}"
    }

    private fun trocarTela() {
        modoTela = (modoTela + 1) % 3
        (tela.parent as View).visibility = if (modoTela == 2) View.GONE else View.VISIBLE
        blocos.visibility = if (modoTela == 1) View.GONE else View.VISIBLE
    }

    private fun comecar() {
        audio.iniciar()
        previa.para(null) // a prévia ao vivo para toda a rede local até o IP do PC ser digitado
        camera = CameraSessao(this, this, tela) { img ->
            val bmp = Analise.preparar(img.toBitmap(), img.cropRect, img.imageInfo.rotationDegrees, camera.analiseTamanho.width, camera.analiseTamanho.height)
            img.close()
            if (capturarFundo) {
                capturarFundo = false
                guardarFundo(bmp)
            }
            analise?.analisar(bmp, (SystemClock.elapsedRealtime() - inicio) / 1000f)
        }
        analise = Analise(this, { altura.text.toString().toFloatOrNull() ?: 1.75f }, { inclinacao }, { camera.focalPx }, { gravando && modo == 1 }) { q -> runOnUiThread { aoQuadro(q) } }
        camera.ligar(Lente.TRASEIRA)
        comandos = ComandosVoz(this, { c -> runOnUiThread { aoComando(c) } }, { t -> runOnUiThread { sessao?.texto(t); status.text = "Ditado: $t" } },
            { e -> runOnUiThread { status.text = e } }).also { it.iniciar { runOnUiThread { it.ouvirComandos() } } }
        (getSystemService(SENSOR_SERVICE) as SensorManager).let { sm ->
            sm.getDefaultSensor(Sensor.TYPE_GRAVITY)?.let { sm.registerListener(this, it, SensorManager.SENSOR_DELAY_UI) }
        }
    }

    /** A inclinação para a frente/trás do celular em pé (retrato): o ângulo da gravidade no plano Y-Z do aparelho. */
    override fun onSensorChanged(e: SensorEvent) {
        inclinacao = Math.toDegrees(atan2(e.values[2].toDouble(), e.values[1].toDouble())).toFloat()
    }

    override fun onAccuracyChanged(s: Sensor?, a: Int) {}

    private fun aoQuadro(q: Quadro) {
        ultimoT = q.t
        linhas.pontos = q.imagem
        linhas.invalidate()
        if (q.mundo.isNotEmpty()) blocos.mostrar(q.mundo)
        val m = q.medidas
        info.text = "DISTÂNCIA: %.2f m · LENTE: %.2f m · INCL: %.1f° · BRAÇOS: %.0f° · LUZ %.0f · FOCO %.0f · MIC: %s".format(
            m.distanciaMetros, m.alturaCameraMetros, m.inclinacaoGraus, m.bracoGraus, m.brilhoMedio, m.nitidez, audio.dispositivo)
        previa.enviar(q.t, q.mundo)
        if (!rodando) return
        if (gravando) sessao?.quadro(q.t, q.mundo, q.imagem, q.mascara)
        executar(roteiro.quadro(q.t, m))
    }

    private fun executar(acoes: List<Acao>) {
        for (a in acoes) when (a) {
            is Acao.Falar -> { voz.falar(a.texto); status.text = a.texto }
            is Acao.Tocar -> audio.tocar(a.som)
            is Acao.Gravar -> gravar(a.etapa)
            is Acao.Pausar -> { camera.pararGravacao(); gravando = false; sessao?.terminarVideo(ultimoT) }
            is Acao.Concluir -> { camera.pararGravacao(); gravando = false; sessao?.terminarVideo(ultimoT); camera.destravar(); mudouEtapa() }
            is Acao.Foto -> fotografar(a)
            is Acao.Clipe -> sessao?.clipe(a)
        }
    }

    private fun gravar(e: Etapa) {
        val s = sessao ?: return
        camera.travar()
        gravando = true
        if (e != Etapa.CLOSE_FACIAL) {
            s.comecarVideo(e, ultimoT)
            camera.gravar(s.video(e))
        }
    }

    /** Uma foto do close (a expressão que a voz acabou de pedir): o foco, a foto e o som do obturador. */
    private fun fotografar(a: Acao.Foto) {
        val s = sessao ?: return
        val t = ultimoT
        val arq = s.foto(a.indice)
        camera.fotografar(arq) { ok ->
            if (!ok) return@fotografar
            val o = BitmapFactory.Options().apply { inJustDecodeBounds = true }
            BitmapFactory.decodeFile(arq.path, o)
            s.fotoTirada(a.indice, a.expressao, t, o.outWidth, o.outHeight)
            runOnUiThread { audio.tocar(Som.OBTURADOR) }
        }
    }

    /** A câmera de cada etapa: o close tira fotos na resolução cheia; as outras gravam vídeo. O ditado abre o microfone. */
    private fun mudouEtapa() {
        when (roteiro.etapa) {
            Etapa.CLOSE_FACIAL -> camera.ligar(close = true)
            Etapa.MOVIMENTOS_ANIMACAO -> camera.ligar(close = false)
            Etapa.PROMPT_VOZ_ASSETS -> sessao?.let { comandos?.ditarGravando(Wav(File(it.pasta, "ditado.wav"))) }
            else -> {}
        }
    }

    private fun aoComando(c: Comando) {
        when (c) {
            Comando.INICIAR -> if (!rodando) iniciarSessao() else executar(roteiro.comandoAvancar())
            Comando.REPETIR -> executar(roteiro.repetir())
            Comando.ISOLAR -> modo = 1
            Comando.CONTEXTO -> modo = 2
            Comando.ENCERRAR -> if (roteiro.etapa == Etapa.PROMPT_VOZ_ASSETS) {
                comandos?.pararDitado()
                executar(roteiro.comandoAvancar())
                sessao?.fechar()
                comandos?.ouvirComandos()
            }
        }
    }

    /** O botão 5: o próximo quadro da sala vazia vira o fundo (o PC recorta a pessoa por ele no modo 2) e os objetos dela são conferidos. */
    private fun escanear() {
        capturarFundo = true
        status.text = "Escaneando a sala vazia..."
    }

    private fun guardarFundo(bmp: Bitmap) {
        fundo = bmp.copy(Bitmap.Config.ARGB_8888, false)
        val achados = analise?.objetosNaCena(bmp) ?: emptyList()
        runOnUiThread {
            audio.tocar(Som.ETAPA_CONCLUIDA)
            val txt = if (achados.isEmpty()) "Ambiente escaneado, sem objetos no caminho. Vá até a marca A e toque em iniciar (ou diga \"iniciar captura\")."
            else "Atenção: ${achados.joinToString(", ")} na cena. Tire do enquadramento e escaneie de novo."
            status.text = txt
            voz.falar(txt)
        }
    }

    private fun iniciarSessao() {
        if (rodando) return
        if (!ChecklistActivity.completo(this)) voz.falar("O checklist não está completo. Confira antes, se puder.")
        val s = Sessao(File(getExternalFilesDir(null), "sessoes"))
        s.modo = modo
        s.ignorarAcessorios = ignorarAcessorios()
        s.gradeRosto = grade
        s.debugGrade = debugGrade
        s.alturaPessoa = altura.text.toString().toFloatOrNull() ?: 1.75f
        s.analiseLargura = camera.analiseTamanho.width
        s.analiseAltura = camera.analiseTamanho.height
        s.focalPx = camera.focalPx
        fundo?.let { f -> s.fundo.outputStream().use { f.compress(Bitmap.CompressFormat.JPEG, 92, it) } }
        sessao = s
        rodando = true
        executar(roteiro.comecar())
        executar(roteiro.comandoAvancar()) // o ambiente já foi escaneado (botão 5)
    }

    private fun abrirEnvio() {
        val s = sessao ?: return run { status.text = "Nenhuma sessão para mandar." }
        if (roteiro.etapa != Etapa.EMPACOTAMENTO_E_ENVIO) s.fechar()
        envio?.fechar()
        val e = Envio(this, s.pasta)
        e.abrir(s)
        envio = e
        @Suppress("DEPRECATION")
        val ip = (applicationContext.getSystemService(WIFI_SERVICE) as WifiManager).connectionInfo.ipAddress
        val ipTexto = "%d.%d.%d.%d".format(ip and 0xff, ip shr 8 and 0xff, ip shr 16 and 0xff, ip shr 24 and 0xff)
        status.text = "WI-FI: $ipTexto:${Envio.PORTA} · código ${e.codigo} (digite no Studio)"
    }

    /**
     * A sessão num .zip (com o manifesto, o SHA-256 e as medidas de cada arquivo) pelo menu de compartilhar do Android:
     * o Quick Share ou o Bluetooth. No PC, o Studio vigia a pasta onde o Windows grava o que chega e confere tudo.
     */
    private fun compartilharZip() {
        val s = sessao ?: return run { status.text = "Nenhuma sessão para mandar." }
        status.text = "Montando o .zip da sessão..."
        Thread {
            if (roteiro.etapa != Etapa.EMPACOTAMENTO_E_ENVIO) s.fechar()
            File(s.pasta, "manifesto.json").writeText(Manifesto.montar(s.pasta, s.modo, s.ignorarAcessorios, Build.MODEL, s.debugGrade, s.gradeRosto,
                s.alturaPessoa, medir = Midia::medir).toString(2))
            val zip = Pacote.zipar(s.pasta, File(cacheDir, "envio/${s.pasta.name}.zip"))
            val uri = androidx.core.content.FileProvider.getUriForFile(this, "br.ps2engine.captura.arquivos", zip)
            val envio = Intent(Intent.ACTION_SEND).setType("application/zip").putExtra(Intent.EXTRA_STREAM, uri).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            runOnUiThread {
                status.text = "Escolha o Quick Share ou o Bluetooth (${zip.length() / (1024 * 1024)} MB). No PC, o Studio vigia a pasta Downloads."
                startActivity(Intent.createChooser(envio, "Mandar a sessão para o PC"))
            }
        }.start()
    }

    override fun onDestroy() {
        envio?.fechar()
        previa.fechar()
        comandos?.parar()
        analise?.fechar()
        if (::camera.isInitialized) camera.desligar()
        audio.parar()
        voz.parar()
        (getSystemService(SENSOR_SERVICE) as SensorManager).unregisterListener(this)
        super.onDestroy()
    }
}
