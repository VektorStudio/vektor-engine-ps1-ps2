package br.ps2engine.captura

import android.content.Context
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import fi.iki.elonen.NanoHTTPD
import java.io.File
import java.io.FileInputStream
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress

/**
 * O envio para o PC (docs/ps2/ECOSSISTEMA_CAPTURA.md, 2.6 e o pedido 3, 36l), só na rede local:
 * - o servidor HTTP (NanoHTTPD, BSD-3) na porta [PORTA], que só responde com o código de 6 dígitos que a tela mostra:
 *   GET /manifesto.json?codigo=..., GET /arquivo?codigo=...&caminho=... (o PC confere o SHA-256 de cada um);
 * - o anúncio pelo mDNS (o NsdManager: "_ps2scan3d._tcp"), para o Studio achar o celular sozinho;
 * - a prévia ao vivo fica no [PreviaUdp] (liga junto com a câmera).
 */
class Envio(private val ctx: Context, private val pasta: File) {
    companion object {
        const val PORTA = 47321
        const val PORTA_PREVIA = 47322
        const val SERVICO = "_ps2scan3d._tcp"
    }

    val codigo: String = Manifesto.codigo()
    private var servidor: NanoHTTPD? = null
    private var nsd: NsdManager.RegistrationListener? = null

    /** Grava o manifesto e liga o servidor e o anúncio. */
    fun abrir(s: Sessao) = abrirManifesto(Manifesto.montar(pasta, s.modo, s.ignorarAcessorios, android.os.Build.MODEL, s.debugGrade, s.gradeRosto, s.alturaPessoa,
        medir = Midia::medir))

    /** O mesmo, com um manifesto já montado (o Filme 3D monta o dele: as tomadas, sem o .SKEL32). */
    fun abrirManifesto(manifesto: org.json.JSONObject) {
        File(pasta, "manifesto.json").writeText(manifesto.toString(2))
        val raiz = pasta.canonicalFile
        servidor = object : NanoHTTPD(PORTA) {
            override fun serve(s: IHTTPSession): Response {
                if (s.parameters["codigo"]?.firstOrNull() != codigo) return newFixedLengthResponse(Response.Status.FORBIDDEN, MIME_PLAINTEXT, "codigo errado")
                return when (s.uri) {
                    "/manifesto.json" -> newFixedLengthResponse(Response.Status.OK, "application/json", File(raiz, "manifesto.json").readText())
                    "/arquivo" -> {
                        val f = File(raiz, s.parameters["caminho"]?.firstOrNull() ?: "").canonicalFile
                        // só arquivos de dentro da sessão
                        if (!f.path.startsWith(raiz.path + File.separator) || !f.isFile) newFixedLengthResponse(Response.Status.NOT_FOUND, MIME_PLAINTEXT, "nao existe")
                        else {
                            // o PC continua de onde parou (o cabeçalho Range): só o pedaço que falta
                            val faixa = Faixa.ler(s.headers["range"], f.length())
                            if (faixa == null) newFixedLengthResponse(Response.Status.OK, "application/octet-stream", FileInputStream(f), f.length())
                                .also { it.addHeader("Accept-Ranges", "bytes") }
                            else {
                                val (ini, fim) = faixa
                                val ent = FileInputStream(f).also { var p = 0L; while (p < ini) p += it.skip(ini - p) }
                                newFixedLengthResponse(Response.Status.PARTIAL_CONTENT, "application/octet-stream", ent, fim - ini + 1).also {
                                    it.addHeader("Accept-Ranges", "bytes")
                                    it.addHeader("Content-Range", "bytes $ini-$fim/${f.length()}")
                                }
                            }
                        }
                    }
                    else -> newFixedLengthResponse(Response.Status.NOT_FOUND, MIME_PLAINTEXT, "")
                }
            }
        }.also { it.start(NanoHTTPD.SOCKET_READ_TIMEOUT, false) }
        val info = NsdServiceInfo().apply {
            serviceName = "PS2Scan3D-" + android.os.Build.MODEL
            serviceType = SERVICO
            port = PORTA
        }
        val l = object : NsdManager.RegistrationListener {
            override fun onServiceRegistered(i: NsdServiceInfo) {}
            override fun onRegistrationFailed(i: NsdServiceInfo, e: Int) {}
            override fun onServiceUnregistered(i: NsdServiceInfo) {}
            override fun onUnregistrationFailed(i: NsdServiceInfo, e: Int) {}
        }
        (ctx.getSystemService(Context.NSD_SERVICE) as NsdManager).registerService(info, NsdManager.PROTOCOL_DNS_SD, l)
        nsd = l
    }

    fun fechar() {
        servidor?.stop()
        servidor = null
        nsd?.let { runCatching { (ctx.getSystemService(Context.NSD_SERVICE) as NsdManager).unregisterService(it) } }
        nsd = null
    }
}

/**
 * A prévia ao vivo (o 36l): os 32 pontos de cada quadro de análise por UDP para o Studio (a porta [Envio.PORTA_PREVIA]),
 * sem esperar resposta, desde que a câmera liga. Sem o IP do PC, vai para o endereço de difusão da rede local
 * (255.255.255.255): o Studio que estiver escutando recebe sem configurar nada.
 */
class PreviaUdp {
    private var udp: DatagramSocket? = null
    @Volatile private var pc: InetAddress? = null
    private val fila = java.util.concurrent.Executors.newSingleThreadExecutor()

    fun para(ip: String?) {
        fila.execute {
            runCatching {
                pc = InetAddress.getByName(if (ip.isNullOrBlank()) "255.255.255.255" else ip.trim())
                if (udp == null) udp = DatagramSocket().also { it.broadcast = true }
            }
        }
    }

    fun enviar(t: Float, pts: List<Ponto>) {
        if (pts.size != Esqueleto32.PONTOS) return
        val json = Previa.pacote(t, pts)
        fila.execute { runCatching { udp?.send(DatagramPacket(json, json.size, pc, Envio.PORTA_PREVIA)) } }
    }

    /** Envia o quadro completo ao vivo (corpo + mãos + rosto + olhar + câmera + quadril + estado de gravação). */
    fun enviarCompleto(
        t: Float,
        pts: List<Ponto>,
        maoE: List<Ponto>? = null,
        maoD: List<Ponto>? = null,
        feicoes: FloatArray? = null,
        olhar: FloatArray? = null,
        camera: FloatArray? = null,
        quadril: FloatArray? = null,
        gravando: Boolean = false,
        cameraId: String? = null,
        timestampMs: Long = 0L,
    ) {
        if (pts.size != Esqueleto32.PONTOS) return
        val json = Previa.pacoteCompleto(t, pts, maoE, maoD, feicoes, olhar, camera, quadril, gravando, cameraId, timestampMs)
        fila.execute { runCatching { udp?.send(DatagramPacket(json, json.size, pc, Envio.PORTA_PREVIA)) } }
    }

    fun fechar() {
        fila.execute { udp?.close(); udp = null }
        fila.shutdown()
    }
}

/**
 * O pacote da prévia ao vivo (UDP) em UTF-8:
 * - básico (retrocompatível): {"t": segundos, "p": [[x, y, z, visibilidade] × 32]}
 * - completo (campos opcionais): adiciona "me" (21×3), "md" (21×3), "f" (52), "o" (4), "cam" (7), "q" (3), "grav" (bool).
 */
object Previa {
    private fun StringBuilder.num(v: Float): StringBuilder {
        val x = if (v.isFinite()) kotlin.math.round(v * 1000f) / 1000f else 0f
        return append(if (x == -0f) 0f else x)
    }

    fun pacote(t: Float, pts: List<Ponto>): ByteArray = buildString {
        append("{\"t\":").append(t).append(",\"p\":[")
        pts.forEachIndexed { i, p -> if (i > 0) append(','); append('[').append(p.x).append(',').append(p.y).append(',').append(p.z).append(',').append(p.vis).append(']') }
        append("]}")
    }.toByteArray(Charsets.UTF_8)

    fun pacoteCompleto(
        t: Float,
        pts: List<Ponto>,
        maoE: List<Ponto>? = null,
        maoD: List<Ponto>? = null,
        feicoes: FloatArray? = null,
        olhar: FloatArray? = null,
        camera: FloatArray? = null,
        quadril: FloatArray? = null,
        gravando: Boolean = false,
        cameraId: String? = null,
        timestampMs: Long = 0L,
    ): ByteArray = buildString(2048) {
        append("{\"t\":").num(t).append(",\"p\":[")
        pts.forEachIndexed { i, p ->
            if (i > 0) append(',')
            append('[').num(p.x).append(',').num(p.y).append(',').num(p.z).append(',').num(p.vis).append(']')
        }
        append(']')
        fun mao(chave: String, m: List<Ponto>?) {
            if (m == null || m.size != MaosPeloPulso.PONTOS) return
            append(",\"").append(chave).append("\":[")
            m.forEachIndexed { i, p ->
                if (i > 0) append(',')
                append('[').num(p.x).append(',').num(p.y).append(',').num(p.z).append(']')
            }
            append(']')
        }
        mao("me", maoE)
        mao("md", maoD)
        if (feicoes != null && feicoes.size == Feicoes52.NOMES.size) {
            append(",\"f\":[")
            feicoes.forEachIndexed { i, v -> if (i > 0) append(','); num(v) }
            append(']')
        }
        if (olhar != null && olhar.size == 4) {
            append(",\"o\":[")
            olhar.forEachIndexed { i, v -> if (i > 0) append(','); num(v) }
            append(']')
        }
        if (camera != null && camera.size == 7) {
            append(",\"cam\":[")
            camera.forEachIndexed { i, v -> if (i > 0) append(','); num(v) }
            append(']')
        }
        if (quadril != null && quadril.size == 3) {
            append(",\"q\":[")
            quadril.forEachIndexed { i, v -> if (i > 0) append(','); num(v) }
            append(']')
        }
        if (gravando) append(",\"grav\":true")
        if (!cameraId.isNullOrBlank()) append(",\"id\":\"").append(cameraId.replace("\"", "")).append('"')
        if (timestampMs > 0L) append(",\"ts\":").append(timestampMs)
        append('}')
    }.toByteArray(Charsets.UTF_8)
}
