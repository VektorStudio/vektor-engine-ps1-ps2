package br.ps2engine.captura

import android.content.Context
import android.media.AudioAttributes
import android.media.AudioDeviceCallback
import android.media.AudioDeviceInfo
import android.media.AudioFormat
import android.media.AudioManager
import android.media.AudioTrack
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.speech.tts.TextToSpeech
import java.util.Locale

/** A voz que fala os comandos: o TTS do sistema hoje; trocável (o usuário decide entre ele e o Piper). */
interface Voz {
    fun falar(texto: String)
    fun parar()
}

class VozSistema(ctx: Context, private val aoFicarPronta: (Boolean) -> Unit = {}) : Voz {
    private val app = ctx.applicationContext
    private var pronta = false
    private val tts: TextToSpeech = TextToSpeech(ctx) { st ->
        pronta = st == TextToSpeech.SUCCESS && tts.setLanguage(Locale("pt", "BR")) >= TextToSpeech.LANG_AVAILABLE
        aoFicarPronta(pronta)
    }

    init {
        SaidaSom.abrir(app)
    }

    override fun falar(texto: String) {
        if (!pronta) return
        // (05/11/2026) a voz alta, para ouvir de longe: sem fone, pelo alto-falante grande no volume máximo (antes ia pelo
        // canal de ligação, que sem fone sai no alto-falante de ouvido, baixinho); com o fone, por ele
        tts.setAudioAttributes(SaidaSom.atributos(AudioAttributes.CONTENT_TYPE_SPEECH))
        val p = android.os.Bundle().apply { putFloat(TextToSpeech.Engine.KEY_PARAM_VOLUME, 1f) }
        tts.speak(texto, TextToSpeech.QUEUE_FLUSH, p, "fala")
    }

    override fun parar() {
        tts.stop()
        tts.shutdown()
        SaidaSom.fechar(app)
    }
}

/**
 * (05/11/2026) Para onde vão a voz e os bipes. Com um fone (Bluetooth ou com fio) escolhido pelo [Audio], pelo canal de
 * ligação, no fone. Sem fone, pelo alto-falante grande (o de mídia), e enquanto o app fala, o volume de mídia fica no
 * máximo: quem está posando a uns metros ouve os pedidos. Ao fechar a última tela que fala, o volume volta ao de antes.
 */
object SaidaSom {
    @Volatile var externo = false
    private var abertas = 0
    private var volumeAntes = -1

    fun atributos(conteudo: Int): AudioAttributes = AudioAttributes.Builder()
        .setUsage(if (externo) AudioAttributes.USAGE_VOICE_COMMUNICATION else AudioAttributes.USAGE_MEDIA)
        .setContentType(conteudo).build()

    @Synchronized fun abrir(ctx: Context) {
        val am = ctx.getSystemService(Context.AUDIO_SERVICE) as AudioManager
        if (abertas++ == 0) {
            volumeAntes = am.getStreamVolume(AudioManager.STREAM_MUSIC)
            runCatching { am.setStreamVolume(AudioManager.STREAM_MUSIC, am.getStreamMaxVolume(AudioManager.STREAM_MUSIC), 0) }
        }
    }

    @Synchronized fun fechar(ctx: Context) {
        if (abertas == 0) return
        if (--abertas == 0 && volumeAntes >= 0) {
            val am = ctx.getSystemService(Context.AUDIO_SERVICE) as AudioManager
            runCatching { am.setStreamVolume(AudioManager.STREAM_MUSIC, volumeAntes, 0) }
            volumeAntes = -1
        }
    }
}

/**
 * O áudio da sessão (o Manual Técnico, cap. 7, e o pedido 3, 1.3): o microfone e o fone vão para o aparelho externo
 * (o fone Bluetooth ou o microfone de lapela USB-C/P2), escolhido sozinho e de novo quando um é ligado ou desligado
 * (o AudioDeviceCallback). No Android 12+ pelo setCommunicationDevice; antes, pelo SCO do Bluetooth. Os sons de aviso
 * ([Sons]) tocam pelo AudioTrack no mesmo caminho da voz.
 */
class Audio(private val ctx: Context, private val aoMudar: (String) -> Unit) {
    private val am = ctx.getSystemService(Context.AUDIO_SERVICE) as AudioManager
    private val handler = Handler(Looper.getMainLooper())
    var dispositivo: String = "o do celular"
        private set

    private val callback = object : AudioDeviceCallback() {
        override fun onAudioDevicesAdded(added: Array<out AudioDeviceInfo>) = escolher()
        override fun onAudioDevicesRemoved(removed: Array<out AudioDeviceInfo>) = escolher()
    }

    /** A ordem de preferência: Bluetooth (BLE ou SCO), depois o com fio (USB-C ou P2), depois o do celular. */
    private fun prioridade(t: Int): Int = when (t) {
        AudioDeviceInfo.TYPE_BLE_HEADSET, AudioDeviceInfo.TYPE_BLUETOOTH_SCO -> 0
        AudioDeviceInfo.TYPE_USB_HEADSET, AudioDeviceInfo.TYPE_WIRED_HEADSET -> 1
        else -> 9
    }

    fun iniciar() {
        am.registerAudioDeviceCallback(callback, handler)
        escolher()
    }

    fun parar() {
        am.unregisterAudioDeviceCallback(callback)
        if (Build.VERSION.SDK_INT >= 31) am.clearCommunicationDevice() else @Suppress("DEPRECATION") am.stopBluetoothSco()
        am.mode = AudioManager.MODE_NORMAL
    }

    private fun escolher() {
        if (Build.VERSION.SDK_INT >= 31) {
            val melhor = am.availableCommunicationDevices.minByOrNull { prioridade(it.type) }
            if (melhor != null && prioridade(melhor.type) < 9) {
                am.mode = AudioManager.MODE_IN_COMMUNICATION
                am.setCommunicationDevice(melhor)
                dispositivo = melhor.productName?.toString() ?: "o externo"
            } else {
                // (05/11/2026) sem fone: o modo normal, e a voz e os bipes pelo alto-falante grande ([SaidaSom])
                am.clearCommunicationDevice()
                am.mode = AudioManager.MODE_NORMAL
                dispositivo = "o do celular"
            }
        } else {
            val bt = am.getDevices(AudioManager.GET_DEVICES_INPUTS).any { it.type == AudioDeviceInfo.TYPE_BLUETOOTH_SCO }
            am.mode = if (bt) AudioManager.MODE_IN_COMMUNICATION else AudioManager.MODE_NORMAL
            @Suppress("DEPRECATION")
            if (bt) am.startBluetoothSco() else am.stopBluetoothSco()
            dispositivo = if (bt) "Bluetooth" else "o do celular"
        }
        SaidaSom.externo = dispositivo != "o do celular"
        aoMudar(dispositivo)
    }

    /** 1 = há um microfone externo (o botão 3 marca o Ignore_Audio_Gear para o PC apagar o acessório da malha). */
    val temExterno: Boolean get() = dispositivo != "o do celular"

    fun tocar(som: Som) {
        val pcm = Sons.gerar(som)
        val t = AudioTrack.Builder()
            .setAudioAttributes(SaidaSom.atributos(AudioAttributes.CONTENT_TYPE_SONIFICATION))
            .setAudioFormat(AudioFormat.Builder().setSampleRate(Sons.TAXA).setEncoding(AudioFormat.ENCODING_PCM_16BIT).setChannelMask(AudioFormat.CHANNEL_OUT_MONO).build())
            .setTransferMode(AudioTrack.MODE_STATIC)
            .setBufferSizeInBytes(pcm.size * 2)
            .build()
        t.write(pcm, 0, pcm.size)
        t.setNotificationMarkerPosition(pcm.size)
        t.setPlaybackPositionUpdateListener(object : AudioTrack.OnPlaybackPositionUpdateListener {
            override fun onMarkerReached(track: AudioTrack) = track.release()
            override fun onPeriodicNotification(track: AudioTrack) {}
        }, handler)
        t.play()
    }
}
