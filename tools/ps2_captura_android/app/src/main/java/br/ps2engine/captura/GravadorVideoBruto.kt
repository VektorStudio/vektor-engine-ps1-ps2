package br.ps2engine.captura

import android.graphics.Bitmap
import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.media.MediaMuxer
import java.io.File
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicBoolean

/** Matemática pura de pacing CFR (tempo real 1.0x): evita vídeo acelerado (4x) quando a câmera entrega menos fps que o encoder. */
object PacingVideoCfr {
    /**
     * Quantos quadros devem ser gravados para cobrir o tempo real decorrido [tSeg] em [fps] fixo.
     * Ex.: se passaram 0.4 s a 15 fps, já deveria haver 6 quadros; se só havia 1, emite cópias até completar (limite seguro).
     */
    fun copiasNecessarias(tSeg: Float, quadrosJaGravados: Int, fps: Int, maxCopiasPorChamada: Int = 15): Int {
        if (fps <= 0 || tSeg < 0f) return 1
        val alvo = (tSeg * fps).toInt() + 1
        return (alvo - quadrosJaGravados).coerceIn(1, maxCopiasPorChamada)
    }
}

/** Conversão pura ARGB → YUV420 (NV12 ou I420) testável na JVM, garantindo compatibilidade entre Snapdragon/Exynos/MediaTek. */
object RgbParaYuv420 {
    fun dimensaoPar(v: Int, maxLado: Int = 720): Int {
        val lim = v.coerceIn(16, maxLado)
        return lim - (lim % 2)
    }

    /** Converte pixels ARGB (`w × h`, dimensões pares) para NV12 (semi-planar UV intercalado) ou I420 (planar U depois V). */
    fun converter(argb: IntArray, w: Int, h: Int, semiPlanar: Boolean): ByteArray {
        val tamY = w * h
        val out = ByteArray(tamY + tamY / 2)
        var uvIdx = tamY
        var uIdx = tamY
        var vIdx = tamY + tamY / 4

        for (j in 0 until h) {
            for (i in 0 until w) {
                val c = argb[j * w + i]
                val r = (c shr 16) and 0xFF
                val g = (c shr 8) and 0xFF
                val b = c and 0xFF
                // BT.601 faixa de vídeo (16..235 / 16..240) — compatível com qualquer decoder MP4/H.264
                val y = ((66 * r + 129 * g + 25 * b + 128) shr 8) + 16
                out[j * w + i] = y.coerceIn(0, 255).toByte()
                if ((j and 1) == 0 && (i and 1) == 0) {
                    val u = ((-38 * r - 74 * g + 112 * b + 128) shr 8) + 128
                    val v = ((112 * r - 94 * g - 18 * b + 128) shr 8) + 128
                    val ub = u.coerceIn(0, 255).toByte()
                    val vb = v.coerceIn(0, 255).toByte()
                    if (semiPlanar) {
                        out[uvIdx++] = ub
                        out[uvIdx++] = vb
                    } else {
                        out[uIdx++] = ub
                        out[vIdx++] = vb
                    }
                }
            }
        }
        return out
    }
}

/**
 * Grava o **vídeo bruto de referência** (`.mp4` H.264) em paralelo com o `.psmov3d`, usando `MediaCodec` + `MediaMuxer`
 * sobre os próprios quadros entregues pelo ARCore ou CameraX — sem abrir uma segunda câmera e sem conflitar com o ARCore!
 * Permite reprocessamento pesado depois no PC (Whisper, RTMPose, WHAM) e replay imediato no celular.
 */
class GravadorVideoBruto(
    val arquivo: File,
    private val largura: Int,
    private val altura: Int,
    private val fps: Int = 15,
    private val bitrate: Int = 2_000_000,
) {
    private val fila = Executors.newSingleThreadExecutor()
    private val ativo = AtomicBoolean(false)
    private var codec: MediaCodec? = null
    private var muxer: MediaMuxer? = null
    private var trackIdx = -1
    private var muxerIniciado = false
    private var semiPlanar = true
    private var ultimoPtsUs = -1L
    private var quadrosEmitidos = 0
    private var inicioNs = 0L
    @Volatile var quadros: Int = 0
        private set

    fun iniciar() {
        arquivo.parentFile?.mkdirs()
        val enc = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_VIDEO_AVC)
        val caps = enc.codecInfo.getCapabilitiesForType(MediaFormat.MIMETYPE_VIDEO_AVC)
        val formatos = caps.colorFormats
        val formatoEscolhido = when {
            MediaCodecInfo.CodecCapabilities.COLOR_FormatYUV420SemiPlanar in formatos -> {
                semiPlanar = true
                MediaCodecInfo.CodecCapabilities.COLOR_FormatYUV420SemiPlanar
            }
            MediaCodecInfo.CodecCapabilities.COLOR_FormatYUV420Planar in formatos -> {
                semiPlanar = false
                MediaCodecInfo.CodecCapabilities.COLOR_FormatYUV420Planar
            }
            else -> {
                semiPlanar = true
                MediaCodecInfo.CodecCapabilities.COLOR_FormatYUV420Flexible
            }
        }
        val fmt = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, largura, altura).apply {
            setInteger(MediaFormat.KEY_COLOR_FORMAT, formatoEscolhido)
            setInteger(MediaFormat.KEY_BIT_RATE, bitrate)
            setInteger(MediaFormat.KEY_FRAME_RATE, fps)
            setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1)
        }
        enc.configure(fmt, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
        enc.start()
        codec = enc
        muxer = MediaMuxer(arquivo.absolutePath, MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4)
        trackIdx = -1
        muxerIniciado = false
        ultimoPtsUs = -1L
        quadrosEmitidos = 0
        inicioNs = 0L
        quadros = 0
        ativo.set(true)
    }

    /**
     * Envia um quadro Bitmap com pacing CFR real (1.0x em qualquer player): se o celular entregou apenas ~7 fps
     * reais enquanto o MP4 é 15 fps, duplica o quadro no intervalo para manter exatamente a duração real da tomada.
     */
    fun quadro(bmp: Bitmap, @Suppress("UNUSED_PARAMETER") tSeg: Float) {
        if (!ativo.get()) return
        val agoraNs = android.os.SystemClock.elapsedRealtimeNanos()
        if (inicioNs == 0L) inicioNs = agoraNs
        val tRealSeg = ((agoraNs - inicioNs) / 1e9f).coerceAtLeast(0f)

        val scaled = if (bmp.width == largura && bmp.height == altura) {
            bmp.copy(Bitmap.Config.ARGB_8888, false)
        } else {
            Bitmap.createScaledBitmap(bmp, largura, altura, true)
        }
        val pixels = IntArray(largura * altura)
        scaled.getPixels(pixels, 0, largura, 0, 0, largura, altura)
        scaled.recycle()

        fila.execute {
            if (!ativo.get()) return@execute
            runCatching {
                val enc = codec ?: return@execute
                val yuv = RgbParaYuv420.converter(pixels, largura, altura, semiPlanar)
                val copias = PacingVideoCfr.copiasNecessarias(tRealSeg, quadrosEmitidos, fps, maxCopiasPorChamada = fps)
                val passoUs = 1_000_000L / fps
                repeat(copias) {
                    val inIdx = enc.dequeueInputBuffer(10_000)
                    if (inIdx >= 0) {
                        val ptsUs = quadrosEmitidos.toLong() * passoUs
                        enc.getInputBuffer(inIdx)?.apply {
                            clear()
                            put(yuv, 0, minOf(yuv.size, remaining()))
                        }
                        enc.queueInputBuffer(inIdx, 0, yuv.size, ptsUs, 0)
                        ultimoPtsUs = ptsUs
                        quadrosEmitidos++
                        quadros = quadrosEmitidos
                    }
                    drenar(enc, fim = false)
                }
            }
        }
    }

    private fun drenar(enc: MediaCodec, fim: Boolean) {
        val info = MediaCodec.BufferInfo()
        val m = muxer ?: return
        while (true) {
            val outIdx = enc.dequeueOutputBuffer(info, if (fim) 10_000 else 0)
            when {
                outIdx == MediaCodec.INFO_TRY_AGAIN_LATER -> if (!fim) break
                outIdx == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED -> {
                    if (!muxerIniciado) {
                        trackIdx = m.addTrack(enc.outputFormat)
                        m.start()
                        muxerIniciado = true
                    }
                }
                outIdx >= 0 -> {
                    val buf = enc.getOutputBuffer(outIdx)
                    if (buf != null && info.size > 0 && muxerIniciado && (info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG) == 0) {
                        buf.position(info.offset)
                        buf.limit(info.offset + info.size)
                        m.writeSampleData(trackIdx, buf, info)
                    }
                    enc.releaseOutputBuffer(outIdx, false)
                    if ((info.flags and MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0) break
                }
            }
        }
    }

    fun fechar() {
        if (!ativo.compareAndSet(true, false)) return
        fila.execute {
            runCatching {
                codec?.let { enc ->
                    val inIdx = enc.dequeueInputBuffer(10_000)
                    if (inIdx >= 0) enc.queueInputBuffer(inIdx, 0, 0, ultimoPtsUs + 33_333L, MediaCodec.BUFFER_FLAG_END_OF_STREAM)
                    drenar(enc, fim = true)
                    enc.stop()
                    enc.release()
                }
            }
            codec = null
            runCatching {
                if (muxerIniciado) muxer?.stop()
                muxer?.release()
            }
            muxer = null
            muxerIniciado = false
        }
        fila.shutdown()
        runCatching { fila.awaitTermination(4, java.util.concurrent.TimeUnit.SECONDS) }
    }
}
