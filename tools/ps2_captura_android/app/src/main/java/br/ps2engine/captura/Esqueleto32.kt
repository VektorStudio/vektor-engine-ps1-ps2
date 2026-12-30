package br.ps2engine.captura

import java.io.ByteArrayOutputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder

/** Um ponto: a posição (metros no "mundo" do MediaPipe, ou 0..1 na imagem) e a visibilidade (0..1). */
data class Ponto(val x: Float, val y: Float, val z: Float, val vis: Float)

/**
 * A árvore de 32 pontos do ecossistema (docs/ps2/ECOSSISTEMA_CAPTURA.md, seção 2.7a), calculada dos 33 do MediaPipe Pose,
 * a mesma conta do Esqueleto32 do Studio (C#). Os pontos que o MediaPipe não dá saem por conta: a pelvis no meio dos
 * quadris, a coluna a 1/3 e 2/3 do caminho até o pescoço, o pescoço no meio dos ombros; cada um com a menor visibilidade.
 */
object Esqueleto32 {
    const val PONTOS = 32

    val NOMES = listOf(
        "PELVIS", "SPINE_NAVAL", "SPINE_CHEST", "NECK", "CLAVICLE_LEFT", "SHOULDER_LEFT", "ELBOW_LEFT", "WRIST_LEFT", "HAND_LEFT",
        "HANDTIP_LEFT", "THUMB_LEFT", "CLAVICLE_RIGHT", "SHOULDER_RIGHT", "ELBOW_RIGHT", "WRIST_RIGHT", "HAND_RIGHT", "HANDTIP_RIGHT",
        "THUMB_RIGHT", "HIP_LEFT", "KNEE_LEFT", "ANKLE_LEFT", "FOOT_LEFT", "HIP_RIGHT", "KNEE_RIGHT", "ANKLE_RIGHT", "FOOT_RIGHT",
        "HEAD", "NOSE", "EYE_LEFT", "EAR_LEFT", "EYE_RIGHT", "EAR_RIGHT",
    )

    /** O pai de cada ponto (-1 = a pelvis, a raiz). */
    val PAI = intArrayOf(-1, 0, 1, 2, 2, 4, 5, 6, 7, 8, 7, 2, 11, 12, 13, 14, 15, 14, 0, 18, 19, 20, 0, 22, 23, 24, 3, 26, 26, 26, 26, 26)

    private fun meio(a: Ponto, b: Ponto) = entre(a, b, 0.5f)
    private fun entre(a: Ponto, b: Ponto, t: Float) =
        Ponto(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t, minOf(a.vis, b.vis))

    /** Os 33 do MediaPipe Pose (na ordem dele) → os 32. */
    fun deMediaPipe(mp: List<Ponto>): List<Ponto> {
        require(mp.size == 33) { "o MediaPipe Pose dá 33 pontos" }
        val pelvis = meio(mp[23], mp[24])
        val pescoco = meio(mp[11], mp[12])
        return listOf(
            pelvis, entre(pelvis, pescoco, 1f / 3f), entre(pelvis, pescoco, 2f / 3f), pescoco,
            entre(pescoco, mp[11], 0.5f), mp[11], mp[13], mp[15], meio(mp[15], mp[19]), mp[19], mp[21],
            entre(pescoco, mp[12], 0.5f), mp[12], mp[14], mp[16], meio(mp[16], mp[20]), mp[20], mp[22],
            mp[23], mp[25], mp[27], mp[31], mp[24], mp[26], mp[28], mp[32],
            meio(mp[7], mp[8]), mp[0], mp[2], mp[7], mp[5], mp[8],
        )
    }
}

/**
 * O arquivo .SKEL32 (a série dos 32 pontos da sessão), little-endian: "SK32", a versão 1, os quadros, os pontos por quadro
 * (32), os quadros por segundo e 12 bytes livres (32 de cabeçalho); depois, por quadro, o tempo (segundos, float) e os
 * 32 pontos (x, y, z, visibilidade: 4 floats cada) = 516 bytes. O Studio lê do mesmo jeito (item 34).
 */
object Skel32 {
    const val CABECALHO = 32
    const val POR_QUADRO = 4 + Esqueleto32.PONTOS * 16

    fun gravar(fps: Int, quadros: List<Pair<Float, List<Ponto>>>): ByteArray {
        val b = ByteBuffer.allocate(CABECALHO + quadros.size * POR_QUADRO).order(ByteOrder.LITTLE_ENDIAN)
        b.put("SK32".toByteArray(Charsets.US_ASCII)).putInt(1).putInt(quadros.size).putInt(Esqueleto32.PONTOS).putInt(fps)
        b.position(CABECALHO)
        for ((t, pts) in quadros) {
            require(pts.size == Esqueleto32.PONTOS)
            b.putFloat(t)
            for (p in pts) b.putFloat(p.x).putFloat(p.y).putFloat(p.z).putFloat(p.vis)
        }
        return b.array()
    }

    fun ler(dados: ByteArray): Pair<Int, List<Pair<Float, List<Ponto>>>> {
        val b = ByteBuffer.wrap(dados).order(ByteOrder.LITTLE_ENDIAN)
        val magia = ByteArray(4).also { b.get(it) }
        require(String(magia, Charsets.US_ASCII) == "SK32" && b.int == 1) { "não é um .SKEL32 da versão 1" }
        val n = b.int
        require(b.int == Esqueleto32.PONTOS)
        val fps = b.int
        b.position(CABECALHO)
        val q = (0 until n).map {
            val t = b.float
            t to List(Esqueleto32.PONTOS) { Ponto(b.float, b.float, b.float, b.float) }
        }
        return fps to q
    }
}

/** Junta pedaços de bytes (o envio monta o manifesto e os arquivos assim). */
fun bytes(vararg partes: ByteArray): ByteArray = ByteArrayOutputStream().also { o -> partes.forEach { o.write(it) } }.toByteArray()
