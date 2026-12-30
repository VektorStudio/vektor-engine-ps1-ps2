package br.ps2engine.captura

import android.annotation.SuppressLint
import android.content.Context
import android.media.AudioFormat
import android.media.AudioRecord
import android.media.MediaRecorder
import org.json.JSONObject
import org.vosk.LibVosk
import org.vosk.LogLevel
import org.vosk.Model
import org.vosk.Recognizer
import org.vosk.android.RecognitionListener
import org.vosk.android.SpeechService
import org.vosk.android.StorageService

/** Os comandos que o app entende (a gramática do Vosk: só estas frases, o que deixa o reconhecimento firme). */
enum class Comando(val frases: List<String>) {
    INICIAR(listOf("iniciar captura", "iniciar", "pronto")),
    REPETIR(listOf("repetir pose", "repetir")),
    ISOLAR(listOf("modo isolamento")),
    CONTEXTO(listOf("modo contexto")),
    ENCERRAR(listOf("encerrar sessão", "encerrar sessão e compilar pacote", "encerrar")),
    ;

    companion object {
        /** O comando de um texto reconhecido (ou null). */
        fun de(texto: String): Comando? {
            val t = texto.trim().lowercase()
            return entries.firstOrNull { c -> c.frases.any { t == it || t.startsWith(it) } }
        }

        val GRAMATICA: String = (entries.flatMap { it.frases } + "[unk]").joinToString(",", "[", "]") { "\"$it\"" }
    }
}

/**
 * O reconhecimento de voz offline (o Vosk, Apache-2.0, com o modelo pt pequeno dos assets). Dois modos: os comandos (pela
 * gramática) e o ditado livre da etapa 9 (o texto do pedido de assets para o PC; o áudio vai junto no .WAV para o
 * Whisper do PC refazer com mais precisão).
 */
class ComandosVoz(private val ctx: Context, private val aoComando: (Comando) -> Unit, private val aoTexto: (String) -> Unit, private val aoErro: (String) -> Unit) {
    private var modelo: Model? = null
    private var servico: SpeechService? = null

    fun iniciar(pronto: () -> Unit) {
        LibVosk.setLogLevel(LogLevel.WARNINGS)
        StorageService.unpack(ctx, "model-pt", "model", { m ->
            modelo = m
            pronto()
        }, { e -> aoErro("o modelo de voz não abriu: ${e.message}") })
    }

    private fun ouvir(rec: Recognizer, livre: Boolean) {
        servico?.stop()
        servico = SpeechService(rec, 16000f).also {
            it.startListening(object : RecognitionListener {
                override fun onResult(hypothesis: String) {
                    val texto = JSONObject(hypothesis).optString("text")
                    if (texto.isBlank()) return
                    if (livre) aoTexto(texto) else Comando.de(texto)?.let(aoComando)
                    // no ditado, "encerrar sessão" também fecha
                    if (livre) Comando.de(texto)?.takeIf { c -> c == Comando.ENCERRAR }?.let(aoComando)
                }
                override fun onFinalResult(hypothesis: String) = onResult(hypothesis)
                override fun onPartialResult(hypothesis: String) {}
                override fun onError(exception: Exception) = aoErro(exception.message ?: "erro no microfone")
                override fun onTimeout() {}
            })
        }
    }

    fun ouvirComandos() {
        val m = modelo ?: return
        ouvir(Recognizer(m, 16000f, Comando.GRAMATICA), livre = false)
    }

    fun ouvirDitado() {
        val m = modelo ?: return
        ouvir(Recognizer(m, 16000f), livre = true)
    }

    @Volatile private var ditando = false

    /**
     * O ditado da etapa 9: o mesmo microfone vai para o Vosk (o texto aparece na tela e vai no ditado.txt) e para o WAV (o
     * Whisper do PC refaz o texto com mais precisão). Para no "encerrar sessão" ou em [pararDitado].
     */
    @SuppressLint("MissingPermission")
    fun ditarGravando(wav: Wav) {
        val m = modelo ?: return
        servico?.stop()
        ditando = true
        Thread {
            val tam = AudioRecord.getMinBufferSize(16000, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT).coerceAtLeast(3200)
            val rec = AudioRecord(MediaRecorder.AudioSource.VOICE_COMMUNICATION, 16000, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT, tam)
            val r = Recognizer(m, 16000f)
            val buf = ShortArray(tam / 2)
            rec.startRecording()
            while (ditando) {
                val n = rec.read(buf, 0, buf.size)
                if (n <= 0) continue
                wav.escrever(buf, n)
                if (r.acceptWaveForm(buf, n)) {
                    val texto = JSONObject(r.result).optString("text")
                    if (texto.isNotBlank()) {
                        aoTexto(texto)
                        if (Comando.de(texto) == Comando.ENCERRAR) ditando = false
                    }
                }
            }
            rec.stop()
            rec.release()
            r.close()
            wav.fechar()
            aoComando(Comando.ENCERRAR)
        }.start()
    }

    fun pararDitado() {
        ditando = false
    }

    fun parar() {
        servico?.stop()
        servico?.shutdown()
        servico = null
        modelo?.close()
        modelo = null
    }
}
