"""SDK1 (20/11/2026): o relógio da rede do EE. O libps2ip.a do pacote ps2dev v2.0.0 (17/05/2026) tirava o sys_now() do
clock() de 32 bits, que volta a zero aos 71,6 minutos: dali em diante os timers do lwIP (TCP, ARP, DHCP, DNS) não
disparavam mais. O tools/ps2_setup/ps2ip.sh refaz a biblioteca da fonte fixada do ps2sdk (commits 11daa5d e a2b78da),
em que o sys_now() vem do GetTimerSystemTime() de 64 bits. Este teste confere a biblioteca instalada e o script.

Sem a toolchain do PS2 instalada (tools/ps2, fora do git), a parte da biblioteca é pulada (pular não é aprovação).

Rodar: python -m unittest tools/verify/tests/test_ps2ip_relogio.py"""
from __future__ import annotations

import os
import subprocess
import unittest

RAIZ = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
DEV = os.path.join(RAIZ, "tools", "ps2", "ps2dev", "ps2dev")
NM = os.path.join(DEV, "ee", "bin", "mips64r5900el-ps2-elf-nm.exe")
LIB = os.path.join(DEV, "ps2sdk", "ee", "lib")
SCRIPT = os.path.join(RAIZ, "tools", "ps2_setup", "ps2ip.sh")


def simbolos_do_objeto(biblioteca: str, objeto: str) -> list[str]:
    """As linhas do nm de um objeto de dentro da biblioteca (.a)."""
    r = subprocess.run([NM, biblioteca], capture_output=True, text=True, timeout=60)
    if r.returncode != 0:
        raise RuntimeError(r.stderr)
    linhas, dentro = [], False
    for l in r.stdout.splitlines():
        if l.endswith(".o:"):
            dentro = l[:-1] == objeto
            continue
        if dentro and l.strip():
            linhas.append(l.strip())
    return linhas


class Ps2ipRelogioTest(unittest.TestCase):
    def test_script_fixa_a_fonte_e_confere(self):
        texto = open(SCRIPT, encoding="utf-8").read()
        self.assertIn('SDK_COMMIT="cf9557d3c931544c6940c0f5e1ad24fe7d2ac596"', texto)
        self.assertIn("SDK_SHA=", texto)
        self.assertIn("LWIP_SHA=", texto)
        self.assertIn("GetTimerSystemTime", texto)
        self.assertIn("--voltar", texto)

    @unittest.skipUnless(os.path.isfile(NM) and os.path.isfile(os.path.join(LIB, "libps2ip.a")),
                         "a toolchain do PS2 não está instalada em tools/ps2")
    def test_sys_now_usa_o_relogio_de_64_bits(self):
        for nome in ("libps2ip.a", "libsocket.a"):
            with self.subTest(biblioteca=nome):
                s = simbolos_do_objeto(os.path.join(LIB, nome), "sys_arch.o")
                # o clock() continua nas esperas (a diferença de dois clock() sem sinal não sofre com a volta a zero);
                # só o sys_now passou para o GetTimerSystemTime, que a biblioteca antiga não chamava
                self.assertIn("U GetTimerSystemTime", s, "o sys_now ainda vem do clock() de 32 bits (volta a zero aos "
                              "71,6 minutos): rode sh tools/ps2_setup/ps2ip.sh")


if __name__ == "__main__":
    unittest.main()
