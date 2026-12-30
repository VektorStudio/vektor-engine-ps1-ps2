"""DT-407: o gate guarda o nome e a mensagem de cada teste .NET que falhou (verify._falhas_dotnet)."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import verify  # noqa: E402

SAIDA_PT = """Iniciando execução de teste, espere...
[xUnit.net 00:00:00.89]     Ps2Engine.Tests.Ps2Tim2Tests.ImportarComoSpriteGravaOsQuadrosQueOAtlasLe [FAIL]
  Com falha Ps2Engine.Tests.Ps2Tim2Tests.ImportarComoSpriteGravaOsQuadrosQueOAtlasLe [12 ms]
  Mensagem de erro:
   Assert.Equal() Failure: Values differ
Expected: 2
Actual:   1
  Rastreamento de pilha:
     at Ps2Engine.Tests.Ps2Tim2Tests.ImportarComoSpriteGravaOsQuadrosQueOAtlasLe() in C:\\x\\Ps2Tim2Tests.cs:line 200
Com falha! – Com falha:     1, Aprovado:   388, Ignorado:     0, Total:   389
"""

SAIDA_EN = """  Failed Ps1Engine.Tests.FooTests.Bar [3 ms]
  Error Message:
   System.IO.IOException : arquivo em uso
  Stack Trace:
     at Ps1Engine.Tests.FooTests.Bar()
"""


class FalhasDotnetTests(unittest.TestCase):
    def test_nome_e_mensagem_sem_a_pilha(self):
        r = verify._falhas_dotnet(SAIDA_PT, "teste_falhas_pt")
        self.assertEqual(r[0], "FALHOU: Ps2Engine.Tests.Ps2Tim2Tests.ImportarComoSpriteGravaOsQuadrosQueOAtlasLe")
        self.assertIn("    Assert.Equal() Failure: Values differ", r)
        self.assertIn("    Expected: 2", r)
        self.assertFalse(any("line 200" in x for x in r))  # a pilha fica de fora
        self.assertTrue(r[-1].startswith("(a saída inteira em tools/verify/saida/teste_falhas_pt.log"))
        guardada = Path(verify.__file__).resolve().parent / "saida" / "teste_falhas_pt.log"
        self.assertEqual(guardada.read_text(encoding="utf-8"), SAIDA_PT)
        guardada.unlink()

    def test_em_ingles_e_sem_falha(self):
        r = verify._falhas_dotnet(SAIDA_EN, "teste_falhas_en")
        self.assertEqual(r[:2], ["FALHOU: Ps1Engine.Tests.FooTests.Bar", "    System.IO.IOException : arquivo em uso"])
        (Path(verify.__file__).resolve().parent / "saida" / "teste_falhas_en.log").unlink()
        self.assertEqual(verify._falhas_dotnet("Aprovado!  – Com falha: 0, Aprovado: 3", "teste_falhas_ok"), [])
        (Path(verify.__file__).resolve().parent / "saida" / "teste_falhas_ok.log").unlink()

# DT-422: com "-v q" o console só traz a contagem; o relatório .trx traz o nome e a mensagem
SAIDA_QUIETA = "Com falha! – Com falha:     1, Aprovado:   907, Ignorado:     0, Total:   908"
TRX = """<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Results>
    <UnitTestResult testName="Ps1Engine.Tests.ClimaTests.TheRoomExportsItsWeather" outcome="Failed">
      <Output><ErrorInfo><Message>Assert.Contains() Failure: Sub-string not found
String:    "/**"
Not found: ", 1, 48, 819, 0, 0 },"</Message><StackTrace>at Ps1Engine.Tests.ClimaTests.X() in x.cs:line 9</StackTrace></ErrorInfo></Output>
    </UnitTestResult>
    <UnitTestResult testName="Ps1Engine.Tests.ClimaTests.Passou" outcome="Passed" />
  </Results>
</TestRun>
"""


class FalhasPeloTrxTests(unittest.TestCase):
    def test_o_trx_da_o_nome_e_a_mensagem_quando_o_console_nao_da(self):
        pasta = Path(verify.__file__).resolve().parent / "saida" / "trx"
        pasta.mkdir(parents=True, exist_ok=True)
        trx = pasta / "teste_falhas_trx.trx"
        trx.write_text(TRX, encoding="utf-8")
        try:
            r = verify._falhas_dotnet(SAIDA_QUIETA, "teste_falhas_trx")
        finally:
            trx.unlink()
            (Path(verify.__file__).resolve().parent / "saida" / "teste_falhas_trx.log").unlink()
        self.assertEqual(r[0], "FALHOU: Ps1Engine.Tests.ClimaTests.TheRoomExportsItsWeather")
        self.assertIn("    Assert.Contains() Failure: Sub-string not found", r)
        self.assertIn('    Not found: ", 1, 48, 819, 0, 0 },"', r)
        self.assertFalse(any("Passou" in x or "line 9" in x for x in r))  # só as falhas, sem a pilha
        self.assertTrue(r[-1].startswith("(o relatório inteiro em tools/verify/saida/trx/teste_falhas_trx.trx"))

    def test_os_argumentos_apagam_o_relatorio_velho(self):
        pasta = Path(verify.__file__).resolve().parent / "saida" / "trx"
        pasta.mkdir(parents=True, exist_ok=True)
        velho = pasta / "teste_velho.trx"
        velho.write_text(TRX, encoding="utf-8")
        args = verify._trx_args("teste_velho")
        self.assertFalse(velho.exists())  # a falha de ontem não aparece na rodada de hoje
        self.assertEqual(args[0], "--logger")
        self.assertIn("LogFileName=teste_velho.trx", args[1])



if __name__ == "__main__":
    unittest.main()
