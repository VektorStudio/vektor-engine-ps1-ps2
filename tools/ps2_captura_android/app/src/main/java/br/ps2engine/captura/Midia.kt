package br.ps2engine.captura

import android.graphics.BitmapFactory
import android.media.MediaMetadataRetriever
import android.os.Build
import java.io.File

/** As medidas de uma foto ou de um vídeo como o celular gravou (o manifesto leva; o PC compara ao abrir). */
object Midia {
    fun medir(f: File): Map<String, Int>? = when (f.extension.lowercase()) {
        "jpg", "jpeg", "png" -> {
            val o = BitmapFactory.Options().apply { inJustDecodeBounds = true }
            BitmapFactory.decodeFile(f.path, o)
            if (o.outWidth > 0) mapOf("largura" to o.outWidth, "altura" to o.outHeight) else null
        }
        "mp4" -> runCatching {
            val r = MediaMetadataRetriever()
            try {
                r.setDataSource(f.path)
                val w = r.extractMetadata(MediaMetadataRetriever.METADATA_KEY_VIDEO_WIDTH)?.toIntOrNull() ?: 0
                val h = r.extractMetadata(MediaMetadataRetriever.METADATA_KEY_VIDEO_HEIGHT)?.toIntOrNull() ?: 0
                val rot = r.extractMetadata(MediaMetadataRetriever.METADATA_KEY_VIDEO_ROTATION)?.toIntOrNull() ?: 0
                val q = if (Build.VERSION.SDK_INT >= 28) r.extractMetadata(MediaMetadataRetriever.METADATA_KEY_VIDEO_FRAME_COUNT)?.toIntOrNull() else null
                // a largura e a altura como o vídeo é exibido (a rotação do arquivo aplicada)
                val (lw, lh) = if (rot == 90 || rot == 270) h to w else w to h
                buildMap {
                    put("largura", lw)
                    put("altura", lh)
                    if (q != null && q > 0) put("quadros", q)
                }
            } finally {
                r.release()
            }
        }.getOrNull()
        else -> null
    }
}
