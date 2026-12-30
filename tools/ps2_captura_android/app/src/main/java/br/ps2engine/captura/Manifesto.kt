package br.ps2engine.captura

import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.security.MessageDigest
import java.security.SecureRandom

/**
 * O pacote da sessão para o PC (docs/ps2/ECOSSISTEMA_CAPTURA.md, 2.6): o manifesto.json com cada arquivo (o caminho
 * relativo, os bytes e o SHA-256), a marca Ignore_Audio_Gear (o botão 3: o PC apaga o fone e o microfone da malha), o
 * modo (1 isolar, 2 cena), a grade do rosto (o botão 4), o Debug_Wireframe_Skin (o 39h: a grade fica na textura) e a altura
 * da pessoa. O PC baixa o manifesto pelo servidor local, depois cada arquivo, e confere o SHA-256. O "tipo" (o modo
 * escolhido na abertura, item 57) e o "jeito" do Modelo 3D (volta ou tripe) dizem ao Studio para onde mandar o pacote.
 */
object Manifesto {
    /** O modo do Filme 3D (item 54b): as tomadas .PSMOV3D, sem o .SKEL32 da captura (o esqueleto vazio no manifesto). */
    const val MODO_FILME3D = 3

    /** O Modelo 3D pelo jeito 1 (item 57): as fotos em volta com as poses do ARCore, sem o .SKEL32. */
    const val MODO_VOLTA = 4

    fun sha256(f: File): String {
        val md = MessageDigest.getInstance("SHA-256")
        f.inputStream().use { s ->
            val buf = ByteArray(1 shl 16)
            while (true) {
                val n = s.read(buf)
                if (n < 0) break
                md.update(buf, 0, n)
            }
        }
        return md.digest().joinToString("") { "%02x".format(it) }
    }

    /**
     * O manifesto. [medir] dá as medidas de uma foto ou de um vídeo como o celular gravou ("largura", "altura" e, no vídeo,
     * "quadros"): o PC abre cada arquivo e compara, o que pega um arquivo estragado já na gravação, que o SHA-256 não pega
     * (ele só confere a cópia). Os testes da JVM passam um medidor falso; o app passa o do Android ([Midia]).
     */
    fun montar(pasta: File, modo: Int, ignorarAcessorios: Boolean, aparelho: String, debugGrade: Boolean = false, gradeRosto: Boolean = false,
               alturaPessoa: Float = 1.75f, esqueleto: String = "skeleton_32joints.skel32",
               tipo: ModoApp = if (modo == MODO_FILME3D) ModoApp.FILME_3D else ModoApp.MODELO_3D,
               jeito: Jeito? = if (tipo == ModoApp.MODELO_3D) (if (modo == MODO_VOLTA) Jeito.VOLTA else Jeito.TRIPE) else null,
               medir: (File) -> Map<String, Int>? = { null }): JSONObject {
        val arquivos = JSONArray()
        pasta.walkTopDown().filter { it.isFile && it.name != "manifesto.json" }.sortedBy { it.relativeTo(pasta).invariantSeparatorsPath }.forEach { f ->
            val o = JSONObject().put("caminho", f.relativeTo(pasta).invariantSeparatorsPath).put("bytes", f.length()).put("sha256", sha256(f))
            medir(f)?.forEach { (k, v) -> o.put(k, v) }
            arquivos.put(o)
        }
        val o = JSONObject()
            .put("versao", 1)
            .put("app", "PS2Scan3D")
            .put("aparelho", aparelho)
            // o tipo diz ao Studio para onde o pacote vai (item 57): "modelo3d" → a geração do personagem; "filme3d" → a aba 🎬 Filme 3D
            .put("tipo", tipo.tipo)
            .put("modo", modo)
            .put("Ignore_Audio_Gear", ignorarAcessorios)
            .put("Debug_Wireframe_Skin", debugGrade)
            .put("grade_rosto", gradeRosto)
            .put("altura_pessoa", alturaPessoa.toDouble())
            .put("esqueleto", esqueleto)
            .put("arquivos", arquivos)
        if (jeito != null) o.put("jeito", jeito.codigo)
        return o
    }

    /** O código de 6 dígitos que o Studio pede para baixar (o servidor recusa sem ele). */
    fun codigo(rng: java.util.Random = SecureRandom()): String = "%06d".format(rng.nextInt(1_000_000))
}
