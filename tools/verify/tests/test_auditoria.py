"""Auditoria das engines (tools/verify/auditoria.py): a leitura das abas do Studio."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import auditoria  # noqa: E402


class AbasTests(unittest.TestCase):
    def test_header_em_qualquer_posicao(self):
        # um x:Name antes do Header também conta (antes, essa aba escapava da auditoria)
        axaml = ('<TabItem Header="⚙ Projeto" FontSize="13">\n'
                 '<TabItem x:Name="AbaModelos" Header="🧱 Modelos 3D" FontSize="13">\n'
                 '<TabItem\n    x:Name="AbaManuais"\n    Header="📄 Manuais">\n'
                 '<TabItem.Header>não é uma aba</TabItem.Header>\n'
                 '<Button Header="não é aba" />')
        self.assertEqual(auditoria._abas(axaml), ["⚙ Projeto", "🧱 Modelos 3D", "📄 Manuais"])

    def test_nao_confunde_atributo_parecido(self):
        self.assertEqual(auditoria._abas('<TabItem SubHeader="x" Header="y">'), ["y"])


class OpcoesTests(unittest.TestCase):
    CS = ("public sealed class GameFlowDef\n{\n    public string Title { get; set; } = \"\";\n"
          "    public int LoadingMinFrames { get; set; } = 20;\n    public float[] EndingMin { get; set; } = [];\n}\n"
          "public sealed class Outra\n{\n    public int Nada { get; set; }\n}\n")

    def test_acha_a_opcao_sem_campo_na_tela(self):
        studio = "next.Title = box.Text; f.EndingMin = v;"
        self.assertEqual(auditoria.opcoes_sem_tela(self.CS, studio, ("GameFlowDef",)), ["GameFlowDef.LoadingMinFrames"])

    def test_nome_parecido_nao_conta(self):
        # ".LoadingMinFramesBox" não é a opção ".LoadingMinFrames"
        self.assertEqual(auditoria.opcoes_sem_tela(self.CS, "a.Title b.EndingMin c.LoadingMinFramesBox", ("GameFlowDef",)),
                         ["GameFlowDef.LoadingMinFrames"])


class CopiasTests(unittest.TestCase):
    """DT-115: as cópias da engine nos projetos (o fim de linha e os gerados pelo build não contam)."""

    def _arvore(self, raiz: Path, arquivos: dict) -> None:
        for rel, dados in arquivos.items():
            f = raiz / rel
            f.parent.mkdir(parents=True, exist_ok=True)
            f.write_bytes(dados)

    def test_fim_de_linha_e_gerados_nao_contam(self):
        import tempfile
        with tempfile.TemporaryDirectory() as t:
            eng, proj = Path(t) / "eng", Path(t) / "proj"
            self._arvore(eng, {"src/a.c": b"int a;\r\nint b;\r\n", "src/b.c": b"x\n", "src/modelos_ia.c": b"1\n",
                               "src/script_jogo.c": b"2\n", "Makefile": b"all:\n"})
            self._arvore(proj, {"src/a.c": b"int a;\nint b;\n", "src/b.c": b"y\n", "src/modelos_ia.c": b"outro\n",
                                "src/so_do_projeto.c": b"z\n"})
            faltam, dif = auditoria.diferencas_da_engine(eng, proj, ("src", "Makefile"), True)
            self.assertEqual(faltam, ["Makefile"])  # o script_jogo.c e o modelos_ia.c são do build
            self.assertEqual(dif, ["src/b.c"])  # o a.c só muda o fim de linha

    def test_gerados_seguem_o_atualizar_engine(self):
        self.assertTrue(auditoria.gerado("src/sons_ia.c", True))
        self.assertTrue(auditoria.gerado("src/world_rooms_data.c", False))
        self.assertTrue(auditoria.gerado("include/game_flow.h", False))
        self.assertTrue(auditoria.gerado("src/video_intro.c", True))
        self.assertFalse(auditoria.gerado("src/video_intro.c", False))
        self.assertFalse(auditoria.gerado("src/script.c", True))

    def test_demo_desatualizada_e_problema_e_projeto_do_usuario_e_aviso(self):
        import tempfile
        with tempfile.TemporaryDirectory() as t:
            raiz = Path(t)
            self._arvore(raiz, {"engines/ps2/modelo3d/src/novo.c": b"n\n", "engines/ps2/modelo3d/Makefile": b"m\n",
                                "projects_ps2/MeuJogoPS2/src/x.c": b"", "projects_ps2/MeuJogoPS2/Makefile": b"m\r\n",
                                "projects_ps2/DoUsuario/src/x.c": b"",
                                # P07 (14/11): a engine do PS1 é uma só (engines/ps1); a cópia dela num jogo reprova, e no
                                # Hollow (a fusão do P07 em andamento) é aviso
                                "engines/ps1/src/main.c": b"m\n", "projects/Casa/src/main.c": b"velho\n",
                                "projects/Casa/rooms.json": b"{}", "projects/ValeDoEspinho/src/main.c": b"m\n"})
            probs, avisos = auditoria.auditar_copias(raiz)
            self.assertEqual(probs[0], "PS2: projects_ps2/MeuJogoPS2 não tem o src/novo.c da engine (copie de engines/ps2/modelo3d)")
            self.assertEqual(len(probs), 2)
            self.assertTrue(probs[1].startswith("PS1: projects/Casa tem 1 cópia(s) da engine do PS1 (main.c)"))
            self.assertEqual(len(avisos), 2)
            self.assertTrue(avisos[0].startswith("PS2 (aviso): projects_ps2/DoUsuario está 2 arquivo(s) atrás"))
            self.assertTrue(avisos[1].startswith("PS1 (aviso): projects/ValeDoEspinho tem 1 cópia(s)"))


if __name__ == "__main__":
    unittest.main()
