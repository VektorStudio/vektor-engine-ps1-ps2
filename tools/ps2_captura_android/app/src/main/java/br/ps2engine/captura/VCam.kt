package br.ps2engine.captura

import org.json.JSONArray
import org.json.JSONObject
import kotlin.math.round
import kotlin.math.sqrt

/** Travas de eixo estilo dolly / slider / grua / tripé para a Câmera Virtual (VCam). */
enum class TravaEixoVCam(val codigo: String, val rotulo: String) {
    LIVRE("livre", "Livre"),
    TRILHO_X("trilho_x", "Trilho X"),
    GRUA_Y("grua_y", "Grua Y"),
    DOLLY_Z("dolly_z", "Dolly Z"),
    ESTATICO("estatico", "Tripé (fixa)");

    fun proximo(): TravaEixoVCam = entries[(ordinal + 1) % entries.size]
}

/** Um quadro da Câmera Virtual (posição relativa à origem em metros, quatérnio e FOV vertical em graus). */
data class QuadroVCam(
    val t: Float,
    val tx: Float,
    val ty: Float,
    val tz: Float,
    val qx: Float,
    val qy: Float,
    val qz: Float,
    val qw: Float,
    val fovGraus: Float,
) {
    fun paraJsonArray(): JSONArray = JSONArray()
        .put(r3(t)).put(r3(tx)).put(r3(ty)).put(r3(tz))
        .put(r4(qx)).put(r4(qy)).put(r4(qz)).put(r4(qw))
        .put(r2(fovGraus))

    private fun r2(v: Float) = round(v * 100f) / 100f
    private fun r3(v: Float) = round(v * 1000f) / 1000f
    private fun r4(v: Float) = round(v * 10000f) / 10000f
}

/**
 * Processamento puro da Câmera Virtual (testável na JVM):
 * - origem relativa (`zerarOrigem`),
 * - trava de eixo (`TravaEixoVCam`: slider X, grua Y, dolly Z ou tripé fixo),
 * - suavização exponencial de posição e rotação (nlerp com correção de hemisfério do quatérnio).
 */
class FiltroVCam {
    var trava: TravaEixoVCam = TravaEixoVCam.LIVRE
        private set
    var suavizacao: Float = 0.6f // 0 = bruto, 0.6 = gimbal, 0.85 = grua pesada

    private var origemPos = floatArrayOf(0f, 0f, 0f)
    private var ancoraTrava = floatArrayOf(0f, 0f, 0f)
    private var temEstado = false
    private var sPos = floatArrayOf(0f, 0f, 0f)
    private var sQuat = floatArrayOf(0f, 0f, 0f, 1f)

    fun zerarOrigem(tx: Float, ty: Float, tz: Float) {
        origemPos = floatArrayOf(tx, ty, tz)
        ancoraTrava = floatArrayOf(0f, 0f, 0f)
        temEstado = false
    }

    fun definirTrava(nova: TravaEixoVCam) {
        trava = nova
        ancoraTrava = floatArrayOf(sPos[0], sPos[1], sPos[2])
    }

    fun aplicar(t: Float, tx: Float, ty: Float, tz: Float, qx: Float, qy: Float, qz: Float, qw: Float, fovGraus: Float): QuadroVCam {
        var rx = tx - origemPos[0]
        var ry = ty - origemPos[1]
        var rz = tz - origemPos[2]

        when (trava) {
            TravaEixoVCam.LIVRE -> {}
            TravaEixoVCam.TRILHO_X -> { ry = ancoraTrava[1]; rz = ancoraTrava[2] }
            TravaEixoVCam.GRUA_Y -> { rx = ancoraTrava[0]; rz = ancoraTrava[2] }
            TravaEixoVCam.DOLLY_Z -> { rx = ancoraTrava[0]; ry = ancoraTrava[1] }
            TravaEixoVCam.ESTATICO -> { rx = ancoraTrava[0]; ry = ancoraTrava[1]; rz = ancoraTrava[2] }
        }

        val alpha = (1f - suavizacao.coerceIn(0f, 0.95f))
        if (!temEstado) {
            sPos = floatArrayOf(rx, ry, rz)
            sQuat = normalizarQuat(qx, qy, qz, qw)
            temEstado = true
        } else {
            sPos[0] += (rx - sPos[0]) * alpha
            sPos[1] += (ry - sPos[1]) * alpha
            sPos[2] += (rz - sPos[2]) * alpha

            var nqx = qx; var nqy = qy; var nqz = qz; var nqw = qw
            val dot = sQuat[0] * nqx + sQuat[1] * nqy + sQuat[2] * nqz + sQuat[3] * nqw
            if (dot < 0f) {
                nqx = -nqx; nqy = -nqy; nqz = -nqz; nqw = -nqw
            }
            sQuat = normalizarQuat(
                sQuat[0] + (nqx - sQuat[0]) * alpha,
                sQuat[1] + (nqy - sQuat[1]) * alpha,
                sQuat[2] + (nqz - sQuat[2]) * alpha,
                sQuat[3] + (nqw - sQuat[3]) * alpha,
            )
        }
        return QuadroVCam(t, sPos[0], sPos[1], sPos[2], sQuat[0], sQuat[1], sQuat[2], sQuat[3], fovGraus)
    }

    private fun normalizarQuat(x: Float, y: Float, z: Float, w: Float): FloatArray {
        val n = sqrt(x * x + y * y + z * z + w * w)
        return if (n > 1e-6f) floatArrayOf(x / n, y / n, z / n, w / n) else floatArrayOf(0f, 0f, 0f, 1f)
    }
}

/** Serialização JSON da tomada de câmera virtual e pacote UDP leve ao vivo. */
object VCamFormato {
    fun pacoteUdp(q: QuadroVCam): ByteArray = buildString(128) {
        fun n(v: Float) = append(if (v.isFinite()) round(v * 1000f) / 1000f else 0f)
        append("{\"vcam\":1,\"t\":"); n(q.t)
        append(",\"cam\":["); n(q.tx); append(','); n(q.ty); append(','); n(q.tz)
        append(','); n(q.qx); append(','); n(q.qy); append(','); n(q.qz); append(','); n(q.qw)
        append("],\"fov\":"); n(q.fovGraus); append('}')
    }.toByteArray(Charsets.UTF_8)

    fun jsonTomada(nome: String, quadros: List<QuadroVCam>, suavizacao: Float, trava: TravaEixoVCam): JSONObject {
        val arr = JSONArray()
        quadros.forEach { arr.put(it.paraJsonArray()) }
        return JSONObject()
            .put("versao", 1)
            .put("tipo", "vcam")
            .put("nome", nome)
            .put("suavizacao", suavizacao.toDouble())
            .put("trava_eixo", trava.codigo)
            .put("colunas", JSONArray(listOf("t", "tx", "ty", "tz", "qx", "qy", "qz", "qw", "fov")))
            .put("quadros", arr)
    }
}
