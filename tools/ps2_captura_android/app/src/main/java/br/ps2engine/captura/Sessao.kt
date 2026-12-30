package br.ps2engine.captura

import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.io.RandomAccessFile
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/**
 * A pasta da sessão (o que vai para o PC, docs/ps2/ECOSSISTEMA_CAPTURA.md):
 * - videos/<etapa>.mp4 e mascaras/<etapa>.msk (o recorte do modo 1, a cada quadro de análise gravado);
 * - fotos/rosto_<k>.jpg (o close, uma por expressão), fundo.jpg (a sala vazia do botão 5);
 * - skeleton_32joints.skel32 (os 32 pontos em metros) e skeleton_imagem.skel32 (os mesmos quadros na imagem, 0..1);
 * - tempos.json (o tamanho da imagem de análise, a focal, o começo e o fim de cada vídeo e a hora de cada foto, no relógio
 *   do .SKEL32: é assim que o PC casa cada quadro do vídeo com os pontos dele);
 * - clipes.json (os trechos dos gestos), ditado.wav, ditado.txt, ai_manifest.json (o diretor por voz) e o manifesto.json.
 */
class Sessao(raiz: File) {
    val pasta: File = File(raiz, SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date())).also {
        File(it, "videos").mkdirs(); File(it, "fotos").mkdirs(); File(it, "mascaras").mkdirs()
    }
    private val mundo = mutableListOf<Pair<Float, List<Ponto>>>()
    private val imagem = mutableListOf<Pair<Float, List<Ponto>>>()
    private val ditado = mutableListOf<String>()
    private val videos = JSONArray()
    private val fotos = JSONArray()
    private val clipes = JSONArray()
    private var videoAtual: JSONObject? = null
    private var mascaraAtual: GravadorMsk? = null
    var modo = 1
    var ignorarAcessorios = false
    var debugGrade = false
    var gradeRosto = false
    var alturaPessoa = 1.75f
    var analiseLargura = 360
    var analiseAltura = 640
    var focalPx = 0f

    fun video(e: Etapa) = File(pasta, "videos/${e.name.lowercase()}.mp4")
    fun foto(n: Int) = File(pasta, "fotos/rosto_$n.jpg")
    val fundo: File get() = File(pasta, "fundo.jpg")

    /** Começou a gravar o vídeo da etapa no tempo t (o relógio dos quadros de análise). */
    @Synchronized
    fun comecarVideo(e: Etapa, t: Float) {
        terminarVideo(t)
        val arq = "videos/${e.name.lowercase()}.mp4"
        // a etapa gravada de novo (depois de uma pausa) sobrescreve o vídeo: a entrada antiga sai
        for (i in videos.length() - 1 downTo 0) if (videos.getJSONObject(i).getString("arquivo") == arq) videos.remove(i)
        val msk = if (modo == 1) "mascaras/${e.name.lowercase()}.msk" else null
        val o = JSONObject().put("etapa", e.name).put("arquivo", arq).put("inicio", t.toDouble())
        if (msk != null) {
            o.put("mascaras", msk)
            mascaraAtual = GravadorMsk(File(pasta, msk), analiseLargura, analiseAltura)
        }
        videoAtual = o
    }

    @Synchronized
    fun terminarVideo(t: Float) {
        val v = videoAtual ?: return
        v.put("fim", t.toDouble())
        videos.put(v)
        videoAtual = null
        mascaraAtual?.fechar()
        mascaraAtual = null
    }

    /** Um quadro gravado: os pontos em metros e na imagem, e a máscara do modo 1 (na resolução de análise). */
    @Synchronized
    fun quadro(t: Float, mundo32: List<Ponto>, imagem32: List<Ponto>, mascara: BooleanArray?) {
        if (mundo32.size != Esqueleto32.PONTOS || imagem32.size != Esqueleto32.PONTOS) return
        mundo += t to mundo32
        imagem += t to imagem32
        if (mascara != null && mascara.size == analiseLargura * analiseAltura) mascaraAtual?.quadro(t, mascara)
    }

    @Synchronized
    fun fotoTirada(k: Int, expressao: String, t: Float, largura: Int, altura: Int) {
        fotos.put(JSONObject().put("arquivo", "fotos/rosto_$k.jpg").put("expressao", expressao).put("t", t.toDouble()).put("largura", largura).put("altura", altura))
    }

    @Synchronized
    fun clipe(c: Acao.Clipe) {
        clipes.put(JSONObject().put("nome", c.nome).put("inicio", c.inicio.toDouble()).put("fim", c.fim.toDouble()).put("laco", c.laco).put("velocidade", c.velocidade.toDouble()))
    }

    @Synchronized
    fun texto(t: String) {
        ditado += t
    }

    /** Fecha a sessão: os dois .SKEL32, os tempos, os clipes, o texto do ditado e o ai_manifest.json. */
    @Synchronized
    fun fechar() {
        terminarVideo(mundo.lastOrNull()?.first ?: 0f)
        File(pasta, "skeleton_32joints.skel32").writeBytes(Skel32.gravar(15, mundo))
        File(pasta, "skeleton_imagem.skel32").writeBytes(Skel32.gravar(15, imagem))
        File(pasta, "tempos.json").writeText(tempos().toString(1))
        File(pasta, "clipes.json").writeText(clipes.toString(1))
        File(pasta, "ditado.txt").writeText(ditado.joinToString("\n"))
        File(pasta, "ai_manifest.json").writeText(DiretorVoz.manifesto(ditado).toString(1))
    }

    fun tempos(): JSONObject = JSONObject()
        .put("analise", JSONObject().put("largura", analiseLargura).put("altura", analiseAltura).put("focal_px", focalPx.toDouble()))
        .put("videos", videos)
        .put("fotos", fotos)
}

/** O WAV de 16 bits mono (o ditado para o Whisper do PC refazer o texto com mais precisão). */
class Wav(private val f: File, private val taxa: Int = 16000) {
    private val raf = RandomAccessFile(f, "rw").also { it.setLength(0); it.write(ByteArray(44)) }
    private var bytes = 0

    fun escrever(pcm: ShortArray, n: Int) {
        val b = ByteArray(n * 2)
        for (i in 0 until n) {
            b[2 * i] = (pcm[i].toInt() and 0xFF).toByte()
            b[2 * i + 1] = (pcm[i].toInt() shr 8).toByte()
        }
        raf.write(b)
        bytes += b.size
    }

    fun fechar() {
        fun le32(v: Int) = byteArrayOf(v.toByte(), (v shr 8).toByte(), (v shr 16).toByte(), (v shr 24).toByte())
        fun le16(v: Int) = byteArrayOf(v.toByte(), (v shr 8).toByte())
        raf.seek(0)
        raf.write("RIFF".toByteArray()); raf.write(le32(36 + bytes)); raf.write("WAVEfmt ".toByteArray())
        raf.write(le32(16)); raf.write(le16(1)); raf.write(le16(1)); raf.write(le32(taxa)); raf.write(le32(taxa * 2)); raf.write(le16(2)); raf.write(le16(16))
        raf.write("data".toByteArray()); raf.write(le32(bytes))
        raf.close()
    }
}
