package br.ps2engine.captura

import android.app.Activity
import android.app.AlertDialog
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.Settings
import android.text.InputType
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ProgressBar
import android.widget.TextView
import androidx.core.content.FileProvider
import org.json.JSONObject
import java.io.File
import java.io.FileOutputStream
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.HttpURLConnection
import java.net.Inet4Address
import java.net.InetAddress
import java.net.NetworkInterface
import java.net.URL
import java.security.MessageDigest

/**
 * Descobre o IPv4 local real do celular (Wi-Fi ou roteador/hotspot) sem depender de APIs
 * depreciadas do WifiManager, funcionando de forma confiável do Android 8 ao Android 15.
 */
object RedeLocal {
    fun ipLocal(): String? {
        runCatching {
            val interfaces = NetworkInterface.getNetworkInterfaces() ?: return null
            var alternativo: String? = null
            for (iface in interfaces) {
                if (!iface.isUp || iface.isLoopback) continue
                for (addr in iface.inetAddresses) {
                    if (addr is Inet4Address && !addr.isLoopbackAddress) {
                        val ip = addr.hostAddress ?: continue
                        if (iface.name.startsWith("wlan", ignoreCase = true)) return ip
                        if (alternativo == null) alternativo = ip
                    }
                }
            }
            return alternativo
        }
        return null
    }
}

/** Dados de uma atualização publicada pelo Studio no PC via rede local. */
data class InfoAtualizacao(
    val versionCode: Int,
    val versionName: String,
    val bytes: Long,
    val sha256: String,
    val notas: String,
    val apkUrl: String,
)

/**
 * Verificação e atualização OTA do app direto pelo PC via Wi-Fi:
 * - descoberta automática do Studio na rede local por UDP (porta [PORTA_DESCOBERTA], mensagem "PS2STUDIO_DISCOVER");
 * - consulta `GET http://<ip>:<porta>/atualizacao.json`;
 * - download de `http://<ip>:<porta>/app.apk` com conferência de SHA-256;
 * - instalação via FileProvider (o Android pede uma única vez permissão de "instalar apps desconhecidos").
 */
object Atualizacao {
    const val PORTA_SERVIDOR = 47323
    const val PORTA_DESCOBERTA = 47324
    const val MSG_DESCOBERTA = "PS2STUDIO_DISCOVER"
    private const val PREFS = "ps2scan3d_prefs"
    private const val CHAVE_IP_PC = "ultimo_ip_pc"

    fun salvarIpPc(ctx: Context, ip: String) {
        ctx.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().putString(CHAVE_IP_PC, ip.trim()).apply()
    }

    fun lerIpPc(ctx: Context): String = ctx.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString(CHAVE_IP_PC, "") ?: ""

    fun versaoLocal(ctx: Context): Pair<Int, String> = runCatching {
        val pi = ctx.packageManager.getPackageInfo(ctx.packageName, 0)
        val code = if (Build.VERSION.SDK_INT >= 28) pi.longVersionCode.toInt() else @Suppress("DEPRECATION") pi.versionCode
        code to (pi.versionName ?: "?")
    }.getOrDefault(1 to "?")

    /** Interpreta o JSON de `/atualizacao.json` (puro/testável na JVM). */
    fun lerInfo(json: String, baseUrl: String): InfoAtualizacao? = runCatching {
        val o = JSONObject(json)
        val code = o.getInt("versionCode")
        val nome = o.optString("versionName", code.toString())
        val bytes = o.optLong("bytes", 0L)
        val sha = o.optString("sha256", "").lowercase()
        val notas = o.optString("notas", "")
        val caminho = o.optString("arquivo", "/app.apk").ifBlank { "/app.apk" }
        val base = baseUrl.trimEnd('/')
        val url = if (caminho.startsWith("http://") || caminho.startsWith("https://")) caminho else base + (if (caminho.startsWith("/")) caminho else "/$caminho")
        InfoAtualizacao(code, nome, bytes, sha, notas, url)
    }.getOrNull()

    fun temAtualizacao(localVersionCode: Int, info: InfoAtualizacao): Boolean = info.versionCode > localVersionCode

    /** Interpreta a resposta UDP do Studio: "PS2STUDIO_OK <porta> <versionCode> <versionName>". */
    fun lerRespostaDescoberta(texto: String): Int? {
        val p = texto.trim().split(' ')
        if (p.size < 2 || p[0] != "PS2STUDIO_OK") return null
        return p[1].toIntOrNull()?.takeIf { it in 1..65535 }
    }

    /** Procura o Studio na rede local por broadcast UDP; devolve (ip, portaHttp) ou null. */
    fun descobrirPc(timeoutMs: Int = 1800): Pair<String, Int>? {
        var socket: DatagramSocket? = null
        return try {
            socket = DatagramSocket().apply {
                broadcast = true
                soTimeout = timeoutMs
            }
            val dados = MSG_DESCOBERTA.toByteArray(Charsets.UTF_8)
            socket.send(DatagramPacket(dados, dados.size, InetAddress.getByName("255.255.255.255"), PORTA_DESCOBERTA))
            val buf = ByteArray(256)
            val resp = DatagramPacket(buf, buf.size)
            socket.receive(resp)
            val texto = String(resp.data, 0, resp.length, Charsets.UTF_8)
            val porta = lerRespostaDescoberta(texto) ?: return null
            val ip = resp.address.hostAddress ?: return null
            ip to porta
        } catch (_: Exception) {
            null
        } finally {
            socket?.close()
        }
    }

    fun consultar(ipOuHost: String, porta: Int = PORTA_SERVIDOR): InfoAtualizacao {
        val limpo = ipOuHost.trim().removePrefix("http://").removePrefix("https://").trimEnd('/')
        val base = if (limpo.contains(':')) "http://$limpo" else "http://$limpo:$porta"
        val conn = (URL("$base/atualizacao.json").openConnection() as HttpURLConnection).apply {
            connectTimeout = 4000
            readTimeout = 5000
            requestMethod = "GET"
        }
        try {
            val code = conn.responseCode
            if (code != 200) throw IllegalStateException("PC respondeu HTTP $code")
            val json = conn.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
            return lerInfo(json, base) ?: throw IllegalStateException("Resposta de atualização inválida")
        } finally {
            conn.disconnect()
        }
    }

    fun baixarEValidar(url: String, destino: File, sha256Esperado: String, progresso: (Int) -> Unit) {
        destino.parentFile?.mkdirs()
        val tmp = File(destino.parentFile, destino.name + ".tmp")
        val conn = (URL(url).openConnection() as HttpURLConnection).apply {
            connectTimeout = 5000
            readTimeout = 30000
            requestMethod = "GET"
        }
        val md = MessageDigest.getInstance("SHA-256")
        try {
            val code = conn.responseCode
            if (code != 200) throw IllegalStateException("Download falhou (HTTP $code)")
            val total = conn.contentLengthLong
            var lidoTotal = 0L
            var ultimoPct = -1
            conn.inputStream.use { ent ->
                FileOutputStream(tmp).use { sai ->
                    val buf = ByteArray(1 shl 15)
                    while (true) {
                        val n = ent.read(buf)
                        if (n <= 0) break
                        sai.write(buf, 0, n)
                        md.update(buf, 0, n)
                        lidoTotal += n
                        if (total > 0) {
                            val pct = ((lidoTotal * 100) / total).toInt().coerceIn(0, 100)
                            if (pct != ultimoPct) {
                                ultimoPct = pct
                                progresso(pct)
                            }
                        }
                    }
                }
            }
        } catch (e: Exception) {
            tmp.delete()
            throw e
        } finally {
            conn.disconnect()
        }
        val shaReal = md.digest().joinToString("") { "%02x".format(it) }
        if (sha256Esperado.isNotBlank() && !shaReal.equals(sha256Esperado, ignoreCase = true)) {
            tmp.delete()
            throw IllegalStateException("SHA-256 diferente (esperado ${sha256Esperado.take(10)}…, veio ${shaReal.take(10)}…)")
        }
        if (destino.exists()) destino.delete()
        if (!tmp.renameTo(destino)) throw IllegalStateException("Não foi possível salvar o APK baixado")
    }

    fun instalarApk(activity: Activity, apk: File): String? {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O && !activity.packageManager.canRequestPackageInstalls()) {
            val i = Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:${activity.packageName}"))
            activity.startActivity(i)
            return "Permita \"Instalar apps desconhecidos\" para o PS2Scan3D e toque em Instalar novamente."
        }
        val uri = FileProvider.getUriForFile(activity, "br.ps2engine.captura.arquivos", apk)
        val i = Intent(Intent.ACTION_VIEW).apply {
            setDataAndType(uri, "application/vnd.android.package-archive")
            addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
        }
        activity.startActivity(i)
        return null
    }

    /** Abre o diálogo completo de verificação e atualização OTA via Wi-Fi (PC → Celular). */
    fun mostrarDialogo(activity: Activity) {
        val (localCode, localName) = versaoLocal(activity)
        val inputIp = EditText(activity).apply {
            hint = "IP do PC (vazio = buscar automático na rede)"
            setText(lerIpPc(activity))
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_URI
        }
        val msg = TextView(activity).apply {
            text = "Versão instalada: v$localName (build $localCode).\n\nNo Studio do PC, ligue \"Enviar atualização via Wi-Fi\" e toque em Verificar."
            setPadding(0, 12, 0, 12)
        }
        val barra = ProgressBar(activity, null, android.R.attr.progressBarStyleHorizontal).apply {
            max = 100
            progress = 0
            visibility = android.view.View.GONE
        }
        val layout = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(48, 24, 48, 12)
            addView(inputIp)
            addView(msg)
            addView(barra)
        }

        val dlg = AlertDialog.Builder(activity)
            .setTitle("🔄 Atualizações via Wi-Fi (PC → App)")
            .setView(layout)
            .setPositiveButton("Verificar no PC", null)
            .setNeutralButton("Buscar automático", null)
            .setNegativeButton("Fechar", null)
            .create()

        var infoEncontrada: InfoAtualizacao? = null
        var apkPronto: File? = null

        fun rodarConsulta(autoBuscar: Boolean) {
            msg.text = if (autoBuscar) "🔎 Procurando o Studio do PC na rede Wi-Fi…" else "⏳ Consultando o PC…"
            dlg.getButton(AlertDialog.BUTTON_POSITIVE).isEnabled = false
            dlg.getButton(AlertDialog.BUTTON_NEUTRAL).isEnabled = false
            Thread {
                val res = runCatching {
                    val ipInformado = inputIp.text.toString().trim()
                    val (ip, porta) = if (autoBuscar || ipInformado.isBlank()) {
                        descobrirPc() ?: throw IllegalStateException("Não achei o PC na rede. Confira se o Studio está com \"Enviar atualização via Wi-Fi\" ligado (e o Firewall do Windows liberado na porta $PORTA_SERVIDOR/$PORTA_DESCOBERTA), ou digite o IP do PC.")
                    } else {
                        ipInformado to PORTA_SERVIDOR
                    }
                    val info = consultar(ip, porta)
                    ip to info
                }
                activity.runOnUiThread {
                    if (activity.isFinishing || activity.isDestroyed) return@runOnUiThread
                    dlg.getButton(AlertDialog.BUTTON_POSITIVE).isEnabled = true
                    dlg.getButton(AlertDialog.BUTTON_NEUTRAL).isEnabled = true
                    res.onSuccess { (ip, info) ->
                        salvarIpPc(activity, ip)
                        inputIp.setText(ip)
                        infoEncontrada = info
                        val mb = if (info.bytes > 0) " (${"%.1f".format(info.bytes / 1048576.0)} MB)" else ""
                        val statusVersao = if (temAtualizacao(localCode, info)) "✨ Nova versão disponível!" else "✔ Mesmo ou mais antigo que o instalado (você ainda pode reinstalar)."
                        msg.text = "$statusVersao\n\nInstalada: v$localName (build $localCode)\nNo PC: v${info.versionName} (build ${info.versionCode})$mb\n${if (info.notas.isNotBlank()) "Notas: ${info.notas}" else ""}"
                        val bp = dlg.getButton(AlertDialog.BUTTON_POSITIVE)
                        bp.text = "Baixar e instalar"
                        bp.setOnClickListener {
                            val alvoInfo = infoEncontrada ?: return@setOnClickListener
                            val pronta = apkPronto
                            if (pronta != null && pronta.isFile) {
                                instalarApk(activity, pronta)?.let { msg.text = it }
                                return@setOnClickListener
                            }
                            bp.isEnabled = false
                            barra.visibility = android.view.View.VISIBLE
                            barra.progress = 0
                            msg.text = "⬇ Baixando v${alvoInfo.versionName}…"
                            Thread {
                                val arq = File(activity.cacheDir, "atualizacao/ps2scan3d_v${alvoInfo.versionCode}.apk")
                                val dl = runCatching {
                                    baixarEValidar(alvoInfo.apkUrl, arq, alvoInfo.sha256) { pct ->
                                        activity.runOnUiThread { barra.progress = pct; msg.text = "⬇ Baixando v${alvoInfo.versionName}… $pct%" }
                                    }
                                }
                                activity.runOnUiThread {
                                    if (activity.isFinishing || activity.isDestroyed) return@runOnUiThread
                                    bp.isEnabled = true
                                    dl.onSuccess {
                                        apkPronto = arq
                                        msg.text = "✔ Download concluído e SHA-256 conferido! Abrindo instalador…"
                                        bp.text = "Instalar agora"
                                        instalarApk(activity, arq)?.let { msg.text = it }
                                    }.onFailure { e ->
                                        msg.text = "✖ Falha ao baixar: ${e.message}"
                                    }
                                }
                            }.start()
                        }
                    }.onFailure { e ->
                        msg.text = "✖ ${e.message}"
                    }
                }
            }.start()
        }

        dlg.setOnShowListener {
            dlg.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener { rodarConsulta(autoBuscar = false) }
            dlg.getButton(AlertDialog.BUTTON_NEUTRAL).setOnClickListener { rodarConsulta(autoBuscar = true) }
        }
        dlg.show()
    }
}
