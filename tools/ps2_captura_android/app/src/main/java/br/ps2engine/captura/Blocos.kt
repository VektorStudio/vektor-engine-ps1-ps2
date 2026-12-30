package br.ps2engine.captura

import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.opengl.GLES30
import android.opengl.GLSurfaceView
import android.opengl.Matrix
import android.view.View
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.FloatBuffer
import javax.microedition.khronos.egl.EGLConfig
import javax.microedition.khronos.opengles.GL10
import kotlin.math.atan2
import kotlin.math.cos
import kotlin.math.sin
import kotlin.math.sqrt

/** Os ossos da árvore de 32 (os pares de pontos) e a cor de cada parte (o estilo PrimeSense do Manual Técnico, cap. 9). */
object Ossos {
    data class Osso(val a: Int, val b: Int, val cor: Int, val grossura: Float)

    private val TRONCO = Color.rgb(40, 110, 230)      // azul
    private val ESQUERDA = Color.rgb(220, 50, 50)     // vermelho
    private val DIREITA = Color.rgb(40, 190, 70)      // verde

    val LISTA = listOf(
        Osso(0, 1, TRONCO, 0.16f), Osso(1, 2, TRONCO, 0.18f), Osso(2, 3, TRONCO, 0.12f),
        Osso(4, 5, ESQUERDA, 0.06f), Osso(5, 6, ESQUERDA, 0.07f), Osso(6, 7, ESQUERDA, 0.055f), Osso(7, 8, ESQUERDA, 0.05f),
        Osso(11, 12, DIREITA, 0.06f), Osso(12, 13, DIREITA, 0.07f), Osso(13, 14, DIREITA, 0.055f), Osso(14, 15, DIREITA, 0.05f),
        Osso(18, 19, ESQUERDA, 0.09f), Osso(19, 20, ESQUERDA, 0.07f), Osso(20, 21, ESQUERDA, 0.05f),
        Osso(22, 23, DIREITA, 0.09f), Osso(23, 24, DIREITA, 0.07f), Osso(24, 25, DIREITA, 0.05f),
        Osso(0, 18, TRONCO, 0.08f), Osso(0, 22, TRONCO, 0.08f), Osso(2, 4, TRONCO, 0.06f), Osso(2, 11, TRONCO, 0.06f),
    )
    const val CABECA = 26
    val AMARELO = Color.rgb(250, 210, 40)
}

/** As linhas dos ossos por cima do vídeo (os pontos na imagem, 0..1); os pontos com pouca visibilidade não aparecem. */
class LinhasView(ctx: Context) : View(ctx) {
    @Volatile var pontos: List<Ponto> = emptyList()
    private val tinta = Paint(Paint.ANTI_ALIAS_FLAG).apply { strokeWidth = 6f; strokeCap = Paint.Cap.ROUND }

    override fun onDraw(c: Canvas) {
        val p = pontos
        if (p.size != Esqueleto32.PONTOS) return
        for (o in Ossos.LISTA) {
            val a = p[o.a]
            val b = p[o.b]
            if (a.vis < 0.5f || b.vis < 0.5f) continue
            tinta.color = o.cor
            c.drawLine(a.x * width, a.y * height, b.x * width, b.y * height, tinta)
        }
        tinta.color = Ossos.AMARELO
        for (q in p) if (q.vis >= 0.5f) c.drawCircle(q.x * width, q.y * height, 7f, tinta)
    }
}

/**
 * O avatar em blocos sobre o fundo preto (o estilo PrimeSense): uma caixa por osso, esticada entre os 2 pontos, com a cor
 * da parte, e uma esfera amarela na cabeça; desenhado pelo OpenGL ES 3.0 em uma chamada por forma (instancing: a matriz e a
 * cor de cada bloco vão como atributos por instância).
 */
class BlocosView(ctx: Context) : GLSurfaceView(ctx) {
    private val r = Renderizador()

    init {
        setEGLContextClientVersion(3)
        setRenderer(r)
        renderMode = RENDERMODE_CONTINUOUSLY
    }

    /** Os 32 pontos em metros (a origem no quadril, Y para cima). */
    fun mostrar(mundo: List<Ponto>) {
        r.pontos = mundo
    }

    private class Forma(val vbo: Int, val n: Int)

    private class Renderizador : Renderer {
        @Volatile var pontos: List<Ponto> = emptyList()
        private var prog = 0
        private lateinit var caixa: Forma
        private lateinit var esfera: Forma
        private var instancias = 0
        private val proj = FloatArray(16)
        private val vista = FloatArray(16)
        private val pv = FloatArray(16)
        private val dados: FloatBuffer = ByteBuffer.allocateDirect(64 * 20 * 4).order(ByteOrder.nativeOrder()).asFloatBuffer()

        private val VS = """#version 300 es
            layout(location = 0) in vec3 pos;
            layout(location = 1) in vec3 nrm;
            layout(location = 2) in vec4 m0;
            layout(location = 3) in vec4 m1;
            layout(location = 4) in vec4 m2;
            layout(location = 5) in vec4 m3;
            layout(location = 6) in vec4 cor;
            uniform mat4 pv;
            out vec4 vcor;
            void main() {
                mat4 m = mat4(m0, m1, m2, m3);
                vec3 n = normalize(mat3(m) * nrm);
                float luz = 0.35 + 0.65 * max(dot(n, normalize(vec3(0.4, 0.8, 0.6))), 0.0);
                vcor = vec4(cor.rgb * luz, 1.0);
                gl_Position = pv * m * vec4(pos, 1.0);
            }"""
        private val FS = """#version 300 es
            precision mediump float;
            in vec4 vcor;
            out vec4 cor;
            void main() { cor = vcor; }"""

        private fun shader(tipo: Int, src: String) = GLES30.glCreateShader(tipo).also {
            GLES30.glShaderSource(it, src)
            GLES30.glCompileShader(it)
        }

        private fun subir(v: FloatArray): Forma {
            val b = IntArray(1)
            GLES30.glGenBuffers(1, b, 0)
            GLES30.glBindBuffer(GLES30.GL_ARRAY_BUFFER, b[0])
            val fb = ByteBuffer.allocateDirect(v.size * 4).order(ByteOrder.nativeOrder()).asFloatBuffer().put(v).also { it.position(0) }
            GLES30.glBufferData(GLES30.GL_ARRAY_BUFFER, v.size * 4, fb, GLES30.GL_STATIC_DRAW)
            return Forma(b[0], v.size / 6)
        }

        /** A caixa unitária (x, z de -0,5 a 0,5; y de 0 a 1), com as normais. */
        private fun caixa(): FloatArray {
            val f = mutableListOf<Float>()
            fun face(n: FloatArray, vs: List<FloatArray>) = listOf(0, 1, 2, 0, 2, 3).forEach { i -> f.addAll(vs[i].toList()); f.addAll(n.toList()) }
            val c = { x: Float, y: Float, z: Float -> floatArrayOf(x, y, z) }
            face(floatArrayOf(0f, 0f, 1f), listOf(c(-.5f, 0f, .5f), c(.5f, 0f, .5f), c(.5f, 1f, .5f), c(-.5f, 1f, .5f)))
            face(floatArrayOf(0f, 0f, -1f), listOf(c(.5f, 0f, -.5f), c(-.5f, 0f, -.5f), c(-.5f, 1f, -.5f), c(.5f, 1f, -.5f)))
            face(floatArrayOf(1f, 0f, 0f), listOf(c(.5f, 0f, .5f), c(.5f, 0f, -.5f), c(.5f, 1f, -.5f), c(.5f, 1f, .5f)))
            face(floatArrayOf(-1f, 0f, 0f), listOf(c(-.5f, 0f, -.5f), c(-.5f, 0f, .5f), c(-.5f, 1f, .5f), c(-.5f, 1f, -.5f)))
            face(floatArrayOf(0f, 1f, 0f), listOf(c(-.5f, 1f, .5f), c(.5f, 1f, .5f), c(.5f, 1f, -.5f), c(-.5f, 1f, -.5f)))
            face(floatArrayOf(0f, -1f, 0f), listOf(c(-.5f, 0f, -.5f), c(.5f, 0f, -.5f), c(.5f, 0f, .5f), c(-.5f, 0f, .5f)))
            return f.toFloatArray()
        }

        /** A esfera de raio 0,5 (12 x 8 faixas). */
        private fun esfera(): FloatArray {
            val f = mutableListOf<Float>()
            val nl = 12
            val nb = 8
            fun p(i: Int, j: Int): FloatArray {
                val th = Math.PI * j / nb
                val ph = 2 * Math.PI * i / nl
                return floatArrayOf((sin(th) * cos(ph)).toFloat(), cos(th).toFloat(), (sin(th) * sin(ph)).toFloat())
            }
            for (j in 0 until nb) for (i in 0 until nl) {
                val a = p(i, j)
                val b = p(i + 1, j)
                val c = p(i + 1, j + 1)
                val d = p(i, j + 1)
                for (v in listOf(a, b, c, a, c, d)) {
                    f.addAll(v.map { it * 0.5f })
                    f.addAll(v.toList())
                }
            }
            return f.toFloatArray()
        }

        override fun onSurfaceCreated(gl: GL10?, config: EGLConfig?) {
            GLES30.glClearColor(0f, 0f, 0f, 1f)
            GLES30.glEnable(GLES30.GL_DEPTH_TEST)
            prog = GLES30.glCreateProgram()
            GLES30.glAttachShader(prog, shader(GLES30.GL_VERTEX_SHADER, VS))
            GLES30.glAttachShader(prog, shader(GLES30.GL_FRAGMENT_SHADER, FS))
            GLES30.glLinkProgram(prog)
            caixa = subir(caixa())
            esfera = subir(esfera())
            val b = IntArray(1)
            GLES30.glGenBuffers(1, b, 0)
            instancias = b[0]
        }

        override fun onSurfaceChanged(gl: GL10?, w: Int, h: Int) {
            GLES30.glViewport(0, 0, w, h)
            Matrix.perspectiveM(proj, 0, 45f, w.toFloat() / maxOf(h, 1), 0.1f, 20f)
            Matrix.setLookAtM(vista, 0, 0f, 0.1f, 3.2f, 0f, 0f, 0f, 0f, 1f, 0f)
            Matrix.multiplyMM(pv, 0, proj, 0, vista, 0)
        }

        /** A matriz de um bloco: a caixa unitária esticada de a até b, com a grossura dada. */
        private fun bloco(a: Ponto, b: Ponto, g: Float, m: FloatArray) {
            val dx = b.x - a.x
            val dy = b.y - a.y
            val dz = b.z - a.z
            val len = sqrt(dx * dx + dy * dy + dz * dz).coerceAtLeast(1e-4f)
            Matrix.setIdentityM(m, 0)
            Matrix.translateM(m, 0, a.x, a.y, a.z)
            // gira o eixo Y da caixa para a direção do osso
            val yaw = Math.toDegrees(atan2(dx.toDouble(), dz.toDouble())).toFloat()
            val pitch = Math.toDegrees(atan2(sqrt(dx * dx + dz * dz).toDouble(), dy.toDouble())).toFloat()
            Matrix.rotateM(m, 0, yaw, 0f, 1f, 0f)
            Matrix.rotateM(m, 0, pitch, 1f, 0f, 0f)
            Matrix.scaleM(m, 0, g, len, g)
        }

        private fun desenhar(f: Forma, n: Int) {
            GLES30.glBindBuffer(GLES30.GL_ARRAY_BUFFER, f.vbo)
            GLES30.glEnableVertexAttribArray(0)
            GLES30.glVertexAttribPointer(0, 3, GLES30.GL_FLOAT, false, 24, 0)
            GLES30.glEnableVertexAttribArray(1)
            GLES30.glVertexAttribPointer(1, 3, GLES30.GL_FLOAT, false, 24, 12)
            GLES30.glBindBuffer(GLES30.GL_ARRAY_BUFFER, instancias)
            GLES30.glBufferData(GLES30.GL_ARRAY_BUFFER, n * 20 * 4, dados.also { it.position(0) }, GLES30.GL_STREAM_DRAW)
            for (k in 0 until 5) {
                GLES30.glEnableVertexAttribArray(2 + k)
                GLES30.glVertexAttribPointer(2 + k, 4, GLES30.GL_FLOAT, false, 80, k * 16)
                GLES30.glVertexAttribDivisor(2 + k, 1)
            }
            GLES30.glDrawArraysInstanced(GLES30.GL_TRIANGLES, 0, f.n, n)
        }

        override fun onDrawFrame(gl: GL10?) {
            GLES30.glClear(GLES30.GL_COLOR_BUFFER_BIT or GLES30.GL_DEPTH_BUFFER_BIT)
            val p = pontos
            if (p.size != Esqueleto32.PONTOS) return
            GLES30.glUseProgram(prog)
            GLES30.glUniformMatrix4fv(GLES30.glGetUniformLocation(prog, "pv"), 1, false, pv, 0)
            val m = FloatArray(16)
            dados.clear()
            var n = 0
            for (o in Ossos.LISTA) {
                bloco(p[o.a], p[o.b], o.grossura, m)
                dados.put(m)
                dados.put(Color.red(o.cor) / 255f).put(Color.green(o.cor) / 255f).put(Color.blue(o.cor) / 255f).put(1f)
                n++
            }
            desenhar(caixa, n)
            // a cabeça: a esfera amarela no ponto 26, do tamanho da distância entre as orelhas
            dados.clear()
            val h = p[Ossos.CABECA]
            val tam = sqrt((p[29].x - p[31].x).let { it * it } + (p[29].y - p[31].y).let { it * it } + (p[29].z - p[31].z).let { it * it }).coerceIn(0.12f, 0.3f) * 1.4f
            Matrix.setIdentityM(m, 0)
            Matrix.translateM(m, 0, h.x, h.y, h.z)
            Matrix.scaleM(m, 0, tam, tam * 1.2f, tam)
            dados.put(m)
            dados.put(Color.red(Ossos.AMARELO) / 255f).put(Color.green(Ossos.AMARELO) / 255f).put(Color.blue(Ossos.AMARELO) / 255f).put(1f)
            desenhar(esfera, 1)
        }
    }
}
