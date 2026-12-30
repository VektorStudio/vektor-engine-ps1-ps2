"""AH1 (28/11/2026): a etapa dos padrões caros no quadro da auditoria do PS2 acha cada caso plantado e deixa em paz o que
só roda na troca de sala (tools/verify/auditoria_ps2.py, etapa_padroes; só o texto, sem o ps2dev)."""
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import auditoria_ps2 as au  # noqa: E402

MAIN = r"""
#include <stdlib.h>
static qword_t s_pacote[64];
static qword_t s_alinhado[64] __attribute__((aligned(64)));
extern unsigned char audsrv_irx[];
extern unsigned char sobra_irx[];
static int s_sala = 0;
static void Desenhar(int n);
static void Trocar(void)
{
    char *p = malloc(100);        /* só na troca: não conta */
    free(p);
}
static void Guarda(int q)
{
    if (q != 100) return;
    Log("uma vez");               /* depois da guarda: não conta */
}
static void Objetos(int n, float *x, float d)
{
    for (int i = 0; i < n; i++) {
        FlushCache(0);
        x[i] = sqrtf(x[i] * x[i] + d) + sqrtf(x[i] * x[i] + d);
        x[i] = x[i] / d + 1.0f / d;
    }
}
static void Desenhar(int n)
{
    char *b = malloc(64);
    Log("quadro %d", n);
    sceCdSync(0);
    draw_texture_transfer(0, 0, 0, 0, 0, 0, 0);
    if (n == 3) printf("so no 3\n");
    Objetos(n, 0, 1.0f);
    free(b);
}
int main(void)
{
    SifExecModuleBuffer(audsrv_irx, 1, 0, 0, 0);
    char *uma = malloc(10);       /* fora do laço: não conta */
    for (;;) {
        Desenhar(s_sala);
        Guarda(s_sala);
        if (s_sala != 1) {
            Trocar();
        }
        Quadro_Esperar();
    }
    return 0;
}
"""
MAKE = "EE_OBJS = build/main.o build/audsrv_irx.o build/sobra_irx.o build/outro_irx.o\n"


def vsm(instrucoes: int) -> str:
    return "; o microprograma\n.vu\nInicio:\n" + "    NOP  IADDIU VI01, VI00, 1\n" * instrucoes + "    NOP[E]  NOP\n"


class PadroesPlantadosTests(unittest.TestCase):
    def rodar(self, n_vsm: int) -> list[au.Achado]:
        tmp = Path(tempfile.mkdtemp(dir="D:/PSX_TEMP" if Path("D:/").exists() else None))
        self.addCleanup(shutil.rmtree, tmp, True)
        src = tmp / "src"
        src.mkdir()
        (src / "main.c").write_text(MAIN, encoding="utf-8")
        (src / "vu1.vsm").write_text(vsm(n_vsm), encoding="utf-8")
        (tmp / "Makefile").write_text(MAKE, encoding="utf-8")
        return au.etapa_padroes([au.Projeto("plantado", tmp, [src], [src], [], {"vu1": []})])

    def test_cada_caso_plantado(self):
        ach = self.rodar(100)
        por = {}
        for a in ach:
            por.setdefault(a.regra, []).append(a)
        texto = "\n".join(f"{a.regra} {a.linha} {a.mensagem}" for a in ach)
        # no laço do quadro: a alocação, o registro, a espera do CD e a textura reenviada (só na Desenhar)
        self.assertEqual([a.mensagem.split("(")[0] for a in por["quadro-alocacao"]], ["Desenhar"], texto)
        self.assertEqual(len(por["quadro-log"]), 1, texto)  # o printf do "if (n == 3)" e o Log depois da guarda não contam
        self.assertIn("sceCdSync", por["quadro-arquivo"][0].mensagem)
        self.assertIn("draw_texture_transfer", por["quadro-textura"][0].mensagem)
        # o FlushCache por objeto, as contas repetidas no laço, o buffer sem alinhamento e o IRX sem carga
        self.assertEqual(len(por["espera-no-laco"]), 1)
        self.assertEqual(sorted(a.mensagem.split(" ")[1] for a in por["quadro-conta-repetida"]), ["a", "sqrt"])
        self.assertEqual([a.mensagem.split()[2] for a in por["dma-alinhamento"]], ["s_pacote[]"])
        self.assertEqual(sorted(a.mensagem.split()[1] for a in por["irx-sem-carga"]), ["outro_irx", "sobra_irx"])
        self.assertNotIn("vu1-micro-16kb", por)
        self.assertFalse(any("Trocar" in a.mensagem for a in ach))

    def test_o_microprograma_acima_de_16_kb(self):
        ach = [a for a in self.rodar(2100) if a.regra == "vu1-micro-16kb"]
        self.assertEqual(len(ach), 1)
        self.assertEqual(ach[0].gravidade, "critico")
        self.assertIn("16384", ach[0].mensagem)


if __name__ == "__main__":
    unittest.main()
