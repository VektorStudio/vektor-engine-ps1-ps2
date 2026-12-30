package br.ps2engine.captura

import android.app.Activity
import android.graphics.Bitmap
import android.graphics.Color
import android.graphics.pdf.PdfRenderer
import android.os.Bundle
import android.os.ParcelFileDescriptor
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import java.io.File

/**
 * O manual do app (o item 39a): o PDF de docs/ps2/manuais, dentro do APK (assets/manual.pdf), mostrado página por página
 * pelo PdfRenderer do próprio Android (sem biblioteca de fora). As páginas são desenhadas na largura da tela. Aberto de
 * um modo (item 57: [ChecklistActivity.EXTRA_MODO] e [ChecklistActivity.EXTRA_JEITO]), o manual curto daquele modo vem
 * antes, em texto; o PDF é o manual técnico completo, igual para os dois.
 */
class ManualActivity : Activity() {
    private var renderer: PdfRenderer? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        // o PdfRenderer lê de um arquivo: a cópia do asset vai para o cache
        val arq = File(cacheDir, "manual.pdf")
        if (!arq.exists()) assets.open("manual.pdf").use { i -> arq.outputStream().use { o -> i.copyTo(o) } }
        val r = PdfRenderer(ParcelFileDescriptor.open(arq, ParcelFileDescriptor.MODE_READ_ONLY))
        renderer = r
        val coluna = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(Color.DKGRAY)
        }
        intent.getStringExtra(ChecklistActivity.EXTRA_MODO)?.let { t ->
            val modo = ModoApp.doTipo(t)
            val jeito = Jeito.doCodigo(intent.getStringExtra(ChecklistActivity.EXTRA_JEITO))
            coluna.addView(android.widget.TextView(this).apply {
                text = "Manual: ${modo.titulo}" + (if (modo == ModoApp.MODELO_3D && jeito != null) " (${jeito.titulo})" else "") + "\n\n" +
                    Guias.de(modo, jeito).manual.joinToString("\n\n") + "\n\nAbaixo, o manual técnico completo do app."
                textSize = 15f
                setTextColor(Color.WHITE)
                setBackgroundColor(Color.rgb(24, 24, 37))
                setPadding(24, 24, 24, 24)
            })
        }
        val largura = resources.displayMetrics.widthPixels
        for (i in 0 until r.pageCount) {
            r.openPage(i).use { p ->
                val bmp = Bitmap.createBitmap(largura, largura * p.height / p.width, Bitmap.Config.ARGB_8888)
                bmp.eraseColor(Color.WHITE)
                p.render(bmp, null, null, PdfRenderer.Page.RENDER_MODE_FOR_DISPLAY)
                coluna.addView(ImageView(this).apply {
                    setImageBitmap(bmp)
                    adjustViewBounds = true
                    setPadding(0, 0, 0, 8)
                })
            }
        }
        setContentView(ScrollView(this).apply { addView(coluna) })
    }

    override fun onDestroy() {
        renderer?.close()
        super.onDestroy()
    }
}
