package br.ps2engine.captura

import java.io.File
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream

/**
 * A sessão num arquivo só (.zip), para mandar pelo Quick Share ou pelo Bluetooth quando o Wi-Fi não serve: o
 * manifesto.json vai dentro (com o SHA-256 e as medidas de cada arquivo) e o Studio, que vigia a pasta onde o Windows
 * grava o que chega, abre e confere tudo do mesmo jeito que pelo Wi-Fi. Os vídeos vão sem compressão (o mp4 já é
 * comprimido); o resto, comprimido.
 */
object Pacote {
    fun zipar(pasta: File, saida: File): File {
        saida.parentFile?.mkdirs()
        ZipOutputStream(saida.outputStream().buffered()).use { z ->
            pasta.walkTopDown().filter { it.isFile }.sortedBy { it.relativeTo(pasta).invariantSeparatorsPath }.forEach { f ->
                val nome = pasta.name + "/" + f.relativeTo(pasta).invariantSeparatorsPath
                val e = ZipEntry(nome)
                if (f.extension.lowercase() in setOf("mp4", "jpg", "jpeg", "png")) {
                    e.method = ZipEntry.STORED
                    e.size = f.length()
                    e.compressedSize = f.length()
                    e.crc = crc(f)
                }
                z.putNextEntry(e)
                f.inputStream().use { it.copyTo(z) }
                z.closeEntry()
            }
        }
        return saida
    }

    private fun crc(f: File): Long {
        val c = java.util.zip.CRC32()
        f.inputStream().use { s ->
            val b = ByteArray(1 shl 16)
            while (true) {
                val n = s.read(b)
                if (n < 0) break
                c.update(b, 0, n)
            }
        }
        return c.value
    }
}

/**
 * O pedaço pedido pelo PC para continuar um download de onde parou (o cabeçalho "Range: bytes=início-[fim]"). Devolve
 * (início, fim) inclusivos dentro do arquivo, ou null se o pedido não serve (aí vai o arquivo inteiro).
 */
object Faixa {
    fun ler(cabecalho: String?, tamanho: Long): Pair<Long, Long>? {
        val m = Regex("""^bytes=(\d+)-(\d*)$""").find(cabecalho?.trim() ?: return null) ?: return null
        val ini = m.groupValues[1].toLongOrNull() ?: return null
        val fim = m.groupValues[2].toLongOrNull()?.coerceAtMost(tamanho - 1) ?: (tamanho - 1)
        return if (ini in 0..fim && fim < tamanho) ini to fim else null
    }
}
