package br.ps2engine.captura

import android.app.Activity
import android.content.Context
import android.graphics.Color
import android.os.Bundle
import android.widget.CheckBox
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView

/** Os itens do checklist de pré-gravação (o anexo B do Manual Técnico; o item 39i), com as palavras do projeto. */
val CHECKLIST = listOf(
    "Grade de caneta no rosto: quadrados de 1,5 a 2 cm, da testa ao pescoço (se for usar a grade, botão 4).",
    "Roupa justa, cinza médio ou preta fosca, sem estampa e sem brilho.",
    "Celular no tripé entre 1,15 m e 1,25 m do chão, reto (inclinação 0°).",
    "Fita no chão: a marca A a 2,20 m (corpo inteiro) e a marca B a 0,65 m (o rosto).",
    "Fone Bluetooth ou microfone de lapela ligado (botão 3 mostra qual; o PC apaga o acessório da malha).",
    "Cadeiras e móveis a mais de 1,2 m, modo 1 (botão 2) e o ambiente escaneado com a sala vazia (botão 5).",
    "Tocar no botão 6, ir até a marca A e seguir a voz e os 5 sons no fone, sem tocar mais no celular.",
)

/**
 * A tela do checklist: cada item com a caixinha; o estado fica guardado no celular. Cada modo e jeito (item 57) tem o
 * seu checklist ([Guias]): o Intent leva o modo ([EXTRA_MODO]) e o jeito ([EXTRA_JEITO]); sem eles, o do tripé.
 */
class ChecklistActivity : Activity() {
    companion object {
        const val EXTRA_MODO = "modo"
        const val EXTRA_JEITO = "jeito"

        fun completo(ctx: Context, modo: ModoApp = ModoApp.MODELO_3D, jeito: Jeito? = Jeito.TRIPE): Boolean {
            val p = ctx.getSharedPreferences(Guias.chave(modo, jeito), Context.MODE_PRIVATE)
            return Guias.de(modo, jeito).checklist.indices.all { p.getBoolean("item$it", false) }
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val modo = ModoApp.doTipo(intent.getStringExtra(EXTRA_MODO))
        val jeito = Jeito.doCodigo(intent.getStringExtra(EXTRA_JEITO)) ?: Jeito.TRIPE
        val itens = Guias.de(modo, jeito).checklist
        val p = getSharedPreferences(Guias.chave(modo, jeito), Context.MODE_PRIVATE)
        val col = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(24, 24, 24, 24)
            setBackgroundColor(Color.rgb(24, 24, 37))
        }
        col.addView(TextView(this).apply { text = "Checklist antes de gravar: ${modo.titulo}" + if (modo == ModoApp.MODELO_3D) " (${jeito.titulo})" else ""; textSize = 20f; setTextColor(Color.WHITE) })
        itens.forEachIndexed { i, item ->
            col.addView(CheckBox(this).apply {
                text = "%02d. %s".format(i + 1, item)
                setTextColor(Color.WHITE)
                textSize = 15f
                isChecked = p.getBoolean("item$i", false)
                setOnCheckedChangeListener { _, v -> p.edit().putBoolean("item$i", v).apply() }
            })
        }
        setContentView(ScrollView(this).apply { addView(col) })
    }
}
