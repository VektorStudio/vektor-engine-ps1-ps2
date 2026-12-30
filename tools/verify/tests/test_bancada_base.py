"""P75/P77/P78 (13/11/2026): a base de bancada e as travas de segurança das bancadas.

- a base dados/bancada/componentes.json é válida e os arquivos gerados estão em dia (tools/bancada/gerar_base.py);
- as regras que o material DIAG_CORE colado quebrava: número da tabela colada só como "a_confirmar", "manual" com a
  página, procedimento que começa por medir, nada de "cravar";
- o motor de laudo é o MESMO arquivo nas duas engines e passa no LAUDOTEST compilado no PC (com a base do PS1 e a do PS2);
- a base do PS1 cabe em 24 KB (compilada pelo gcc do PS1);
- a bancada do PS2 nunca grava na NVM (nenhuma chamada de escrita do Mechacon no código) e só abre para escrita caminhos
  montados dentro de BANCADA/.
"""
from __future__ import annotations

import copy
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(RAIZ / "tools" / "bancada"))
import gerar_base  # noqa: E402

PS2 = RAIZ / "engines" / "ps2" / "bancada" / "src"
PS1 = RAIZ / "projects" / "MeuJogoPS1" / "src"
ESCRITAS_NVM = re.compile(r"\b(sceCd(WriteNVM|WI|WM|WriteConsoleID|WriteClock|ApplySCmd)|mc(Format|Unformat|EraseBlock|WritePage))\s*\(")
PRINCIPAL_PC = ('#include "bancada_laudo.h"\n#include <stdio.h>\nint main(void){char m[300];int ok=Bancada_TesteLaudo(m,sizeof m);'
                'printf("LAUDOTEST %s %s\\n",ok?"OK":"FAIL",m);return !ok;}\n')


def _fontes_bancada_ps2() -> list[Path]:
    return sorted(PS2.glob("*.c")) + sorted(PS2.glob("*.h"))


class TesteBaseBancada(unittest.TestCase):
    def test_base_valida_e_gerados_em_dia(self):
        base, schema, glossario = gerar_base.carregar()
        self.assertEqual(gerar_base.validar(base, schema), [])
        for arq, texto in gerar_base.gerar(base, glossario).items():
            self.assertTrue(arq.exists(), f"falta {arq} (rode tools/bancada/gerar_base.py)")
            self.assertEqual(arq.read_text(encoding="utf-8"), texto, f"{arq} desatualizado (rode tools/bancada/gerar_base.py)")

    def test_regras_do_material_colado(self):
        base, schema, _ = gerar_base.carregar()
        casos = [
            (dict(confianca="manual", fonte="tabela colada pelo usuário pPDF 1"), "tabela colada"),
            (dict(confianca="manual", fonte="um fórum"), "pPDF"),
            (dict(procedimento=["Troque o fusível."]), "medir"),
            (dict(procedimento=["Meça e depois crave o fusível novo."]), "cravar"),
            (dict(fonte=""), "fonte"),
        ]
        for estrago, trecho in casos:
            ruim = copy.deepcopy(base)
            next(c for c in ruim["componentes"] if "corrente_mA" in c).update(estrago)
            erros = gerar_base.validar(ruim, schema)
            self.assertTrue(any(trecho in e for e in erros), (trecho, erros))

    def test_dados_da_tabela_colada_sao_a_confirmar(self):
        base, _, _ = gerar_base.carregar()
        for c in base["componentes"]:
            if "tabela colada" in c["fonte"]:
                self.assertEqual(c["confianca"], "a_confirmar", c["id"])

    def test_motor_igual_nas_duas_engines(self):
        for nome in ("bancada_laudo.c", "bancada_laudo.h"):
            self.assertEqual((PS2 / nome).read_bytes(), (PS1 / nome).read_bytes(), f"{nome} diferente entre o PS1 e o PS2")

    def test_laudotest_no_pc(self):
        gcc = shutil.which("gcc")
        if not gcc:
            self.fail("sem gcc no PC (o w64devkit): o LAUDOTEST não roda")
        with tempfile.TemporaryDirectory() as t:
            principal = Path(t) / "p.c"
            principal.write_text(PRINCIPAL_PC, encoding="utf-8")
            for pasta, rotulo in ((PS2, "PS2"), (PS1, "PS1")):
                exe = Path(t) / f"t_{rotulo}.exe"
                r = subprocess.run([gcc, "-std=c99", "-Wall", "-Wextra", "-Werror", "-Wdouble-promotion", f"-I{pasta}", str(principal),
                                    str(pasta / "bancada_laudo.c"), str(pasta / "bancada_base_dados.c"), "-o", str(exe)],
                                   capture_output=True, text=True)
                self.assertEqual(r.returncode, 0, r.stderr)
                s = subprocess.run([str(exe)], capture_output=True, text=True, encoding="utf-8", errors="replace")
                self.assertTrue(s.returncode == 0 and s.stdout.startswith("LAUDOTEST OK"), f"{rotulo}: {s.stdout}")

    def test_base_do_ps1_cabe_em_24_kb(self):
        binp = RAIZ / "tools" / "toolchains" / "ps1" / "bin"
        gcc, size = binp / "mipsel-none-elf-gcc.exe", binp / "mipsel-none-elf-size.exe"
        if not gcc.exists():
            self.skipTest("sem o gcc do PS1 (tools/toolchains/ps1)")
        with tempfile.TemporaryDirectory() as t:
            obj = Path(t) / "b.o"
            r = subprocess.run([str(gcc), "-O2", "-march=r3000", "-mabi=32", "-EL", "-msoft-float", "-mno-gpopt", "-fno-builtin", "-Wall",
                                "-Wextra", "-Werror", "-std=c99", "-ffreestanding", "-D__NO_FLOAT__",
                                f"-I{RAIZ / 'projects' / 'MeuJogoPS1' / 'include'}", f"-I{RAIZ / 'sdk' / 'include'}", "-c",
                                str(PS1 / "bancada_base_dados.c"), "-o", str(obj)], capture_output=True, text=True)
            self.assertEqual(r.returncode, 0, r.stderr)
            out = subprocess.run([str(size), str(obj)], capture_output=True, text=True).stdout.splitlines()[-1].split()
            total = int(out[0]) + int(out[1])
            self.assertLessEqual(total, 24 * 1024, f"a base do PS1 tem {total} bytes (máximo 24 KB)")

    def test_bancada_ps2_nunca_grava_na_nvm(self):
        """A única exceção (BC11, 13/11): a consulta da temperatura do PS2Temps, o comando S 0x03 com o buffer `consulta`
        ({0xEF}), em sondas.c; a auditoria de segurança confere o resto (só a Bancada_Temperatura chama, e o 0xEF)."""
        achados = []
        for f in _fontes_bancada_ps2():
            for n, l in enumerate(f.read_text(encoding="utf-8").splitlines(), 1):
                if f.name == "sondas.c" and re.search(r"sceCdApplySCmd\s*\(\s*0x03\s*,\s*consulta\s*,", l):
                    continue
                if ESCRITAS_NVM.search(l):
                    achados.append(f"{f.name}:{n}: {l.strip()}")
        self.assertFalse(achados, "a bancada do PS2 não pode gravar na NVM nem mandar comando S cru:\n" + "\n".join(achados))

    def test_bancada_ps2_so_escreve_em_bancada(self):
        """Nenhum fopen/open/mcOpen/mkdir de escrita com caminho fixo fora de BANCADA: todo caminho de escrita sai do
        Rel_Caminho (que monta <destino>/BANCADA/...)."""
        achados = []
        for f in _fontes_bancada_ps2():
            for n, l in enumerate(f.read_text(encoding="utf-8").splitlines(), 1):
                if not re.search(r"\b(fopen|open|mcOpen|mkdir|mcMkDir|remove|rename|mcDelete|mcRename)\s*\(", l):
                    continue
                for s in re.findall(r'"([^"]*)"', l):
                    if (":" in s or s.startswith("/")) and "BANCADA" not in s and not s.startswith(("rom0:", "cdrom0:")):
                        achados.append(f"{f.name}:{n}: {l.strip()}")
        self.assertFalse(achados, "caminho de escrita fora de BANCADA/:\n" + "\n".join(achados))


if __name__ == "__main__":
    unittest.main()
