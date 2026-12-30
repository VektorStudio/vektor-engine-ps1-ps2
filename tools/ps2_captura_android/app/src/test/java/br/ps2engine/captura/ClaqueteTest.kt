package br.ps2engine.captura

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/** Testes do Bloco 2: Claquete digital (Slate & Takes), notas do diretor e nomes seguros. */
class ClaqueteTest {
    @Test
    fun slugRemoveAcentosESimbolos() {
        assertEquals("heroi_principal", GerenciadorClaquete.slug("Herói Principal!", "ator"))
        assertEquals("ataque_giratorio", GerenciadorClaquete.slug("Ataque Giratório", "acao"))
        assertEquals("ator", GerenciadorClaquete.slug("   !!! ", "ator"))
    }

    @Test
    fun registraClassificaESerializaClaquete() {
        val g = GerenciadorClaquete()
        g.atual = DadosClaquete("Guerreiro", "cena_02", "Ataque")
        val nome1 = g.nomeBase(1)
        assertEquals("tomada_01_guerreiro_ataque", nome1)

        g.registrar(1, "tomadas/$nome1.psmov3d", g.atual, 120, 4.0f, "tomadas/${nome1}_ref.mp4")
        g.registrar(2, "tomadas/tomada_02_guerreiro_ataque.psmov3d", g.atual, 95, 3.1f)
        g.classificar(1, NotaTomada.BOA)
        g.observar(1, "ótima postura")
        g.definirCorte(1, 0.5f, 3.2f)
        g.classificar(2, NotaTomada.DESCARTAR)

        assertEquals("2 · 1★", g.resumoContagem())

        val lido = GerenciadorClaquete.deJson(g.paraJson().toString())
        assertEquals(2, lido.tomadas.size)
        assertEquals(NotaTomada.BOA, lido.tomadas[0].nota)
        assertEquals("ótima postura", lido.tomadas[0].observacao)
        assertEquals("tomadas/${nome1}_ref.mp4", lido.tomadas[0].videoRef)
        assertEquals(0.5f, lido.tomadas[0].corteInicioSeg, 1e-4f)
        assertEquals(3.2f, lido.tomadas[0].corteFimSeg, 1e-4f)
        assertEquals(NotaTomada.DESCARTAR, lido.tomadas[1].nota)
        assertEquals("Guerreiro", lido.atual.personagem)
        assertTrue(lido.tomadas[0].arquivo.endsWith(".psmov3d"))
    }
}
