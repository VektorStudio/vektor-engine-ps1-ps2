"""PRDS4 (28/11/2026): o protocolo PRDS v1 nos dois lados: o tools/prds/protocolo.py e o C do console
(engines/ps2/prds/include/prds_protocolo.c, compilado no PC com o gcc), com os mesmos bytes."""
from __future__ import annotations

import random
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(RAIZ / "tools" / "prds"))
import protocolo as P  # noqa: E402

# o quadro de referência: telemetria, tipo 5, comprimido e crítico, seq 7, tempo 123456,
# a carga "PRDS:POS " e 20 'A'
CARGA_VETOR = b"PRDS:POS " + b"A" * 20
VETOR = P.montar(1, 5, CARGA_VETOR, 7, 123456, P.F_COMPRIMIDO | P.F_CRITICO).hex()


def _gcc() -> str | None:
    return shutil.which("gcc") or (r"C:\w64devkit\bin\gcc.exe" if Path(r"C:\w64devkit\bin\gcc.exe").exists() else None)


class PythonTest(unittest.TestCase):
    def test_vetor(self):
        # fixado: se mudar, o protocolo mudou (o C do console também)
        self.assertEqual(VETOR, "50524453010103050700000040e201000c001d000d1141a008505244533a504f5320ed41")
        q, n = P.ler(bytes.fromhex(VETOR))
        self.assertEqual((q.canal, q.tipo, q.seq, q.tempo_us, q.carga, n), (1, 5, 7, 123456, CARGA_VETOR, len(VETOR) // 2))

    def test_packbits_ida_e_volta(self):
        rnd = random.Random(1)
        for _ in range(300):
            d = bytes(rnd.choice((0, 0, 0, 7, rnd.randrange(256))) for _ in range(rnd.randrange(0, 600)))
            self.assertEqual(P.unpackbits(P.packbits(d)), d)

    def test_nao_comprime_o_que_cresce(self):
        q, _ = P.ler(P.montar(0, 5, bytes(range(50)), 1, 0, P.F_COMPRIMIDO))
        self.assertFalse(q.flags & P.F_COMPRIMIDO)

    def test_erros(self):
        b = bytearray(P.montar(2, 1, b"abc", 1, 2))
        with self.assertRaises(P.ErroQuadro) as e:
            P.ler(bytes(b[:10]))
        self.assertEqual(e.exception.codigo, -1)
        b2 = bytearray(b)
        b2[-1] ^= 1
        with self.assertRaises(P.ErroQuadro) as e:
            P.ler(bytes(b2))
        self.assertEqual(e.exception.codigo, -5)
        b3 = bytearray(b)
        b3[4] = 2
        with self.assertRaises(P.ErroQuadro) as e:
            P.ler(bytes(b3))
        self.assertEqual(e.exception.codigo, -3)

    def test_leitor_do_fluxo(self):
        a, b = P.montar(0, 2, b"\x01\x00\x00\x00", 1, 0), P.montar(0, 2, b"\x02\x00\x00\x00", 2, 0)
        lixo = b"xx" + a[:5]
        lt = P.Leitor()
        out = lt.dar(lixo)
        out += lt.dar(a + b[:30])
        out += lt.dar(b[30:])
        self.assertEqual([q.seq for q in out], [1, 2])

    def test_seq(self):
        s = P.Seq()
        for x in (1, 2, 5, 3, 3, 6):
            s.ver(x)
        self.assertEqual((s.recebidos, s.perdidos, s.repetidos, s.fora_de_ordem), (5, 1, 1, 1))

    def test_fila_prioridade(self):
        f = P.Fila(n_max=3)
        for i, c in enumerate("nncnc"):
            f.por(bytes([i]), c == "c")
        saida = []
        while (x := f.tirar()) is not None:
            saida.append(x[0])
        self.assertEqual((saida, f.recusados, f.descartados), ([2, 4, 1], 1, 1))

    def test_caps(self):
        self.assertEqual(P.caps_comuns(0x21, 0x61), ["telemetria", "batida"])


@unittest.skipUnless(_gcc(), "sem o gcc do PC")
class CTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory()
        cls.exe = Path(cls.tmp.name) / "teste_protocolo.exe"
        inc = RAIZ / "engines" / "ps2" / "prds" / "include"
        r = subprocess.run([_gcc(), "-std=c99", "-O2", "-Wall", "-Wextra", "-Werror", f"-I{inc}", str(Path(__file__).parent / "dados_prds" / "teste_protocolo.c"),
                            str(inc / "prds_protocolo.c"), "-o", str(cls.exe)], capture_output=True, text=True)
        if r.returncode != 0:
            raise AssertionError("o C do protocolo não compilou:\n" + r.stdout + r.stderr)

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    def c(self, *args) -> str:
        return subprocess.run([str(self.exe), *map(str, args)], capture_output=True, text=True, check=True).stdout.strip()

    def test_montar_igual_ao_python(self):
        rnd = random.Random(2)
        casos = [(1, 5, P.F_COMPRIMIDO | P.F_CRITICO, 7, 123456, CARGA_VETOR), (0, 1, 0, 0, 0, b""), (5, 4, P.F_COMPRIMIDO, 2**32 - 1, 99, bytes(range(40)))]
        casos += [(rnd.randrange(6), rnd.randrange(256), rnd.choice((0, 1, 3)), rnd.randrange(2**32), rnd.randrange(2**32),
                   bytes(rnd.choice((0, 9, rnd.randrange(256))) for _ in range(rnd.randrange(1, 300)))) for _ in range(25)]
        for canal, tipo, flags, seq, tempo, carga in casos:
            self.assertEqual(self.c("montar", canal, tipo, flags, seq, tempo, carga.hex()), P.montar(canal, tipo, carga, seq, tempo, flags).hex())
        self.assertEqual(self.c("montar", 1, 5, 3, 7, 123456, CARGA_VETOR.hex()), VETOR)

    def test_ler_o_do_python(self):
        q = P.montar(3, 9, b"\x00" * 300 + b"fim", 42, 7, P.F_COMPRIMIDO)
        self.assertEqual(self.c("ler", q.hex()), f"OK 3 9 1 42 7 {(b'\x00' * 300 + b'fim').hex()} {len(q)}")
        ruim = bytearray(q)
        ruim[30] ^= 0xFF
        self.assertEqual(self.c("ler", ruim.hex()), "ERRO -5")

    def test_seq_igual(self):
        for lista in ((1, 2, 5, 3, 3, 6), (10, 9, 8, 50, 11), (2**32 - 2, 2**32 - 1, 0, 1, 0)):
            s = P.Seq()
            for x in lista:
                s.ver(x)
            self.assertEqual(self.c("seq", *lista), f"{s.recebidos} {s.perdidos} {s.repetidos} {s.fora_de_ordem}")

    def test_fila_igual(self):
        for padrao in ("nncnc" * 4, "c" * 20, "n" * 20, "cnnnnnnnnnnnnnnnnc"):
            f = P.Fila()
            for i, ch in enumerate(padrao):
                f.por(bytes([i]), ch == "c")
            saida = []
            while (x := f.tirar()) is not None:
                saida.append(str(x[0]))
            self.assertEqual(self.c("fila", padrao), " ".join(saida) + (" " if saida else "") + f"| {f.recusados} {f.descartados}")


if __name__ == "__main__":
    unittest.main()
