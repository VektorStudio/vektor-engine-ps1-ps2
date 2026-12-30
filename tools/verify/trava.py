"""As travas dos emuladores (regra 33, 28/11/2026): dizem numa linha se dá para usar o emulador agora, e se o dono da trava
ainda está vivo (29/11: o verify.py pega e solta a trava; ver gate_trava.py).

  python tools/verify/trava.py ps1   -> a do DuckStation (ps1_gate_lock)
  python tools/verify/trava.py ps2   -> a do Play! e do PCSX2 (ps2_gate_lock)
  python tools/verify/trava.py       -> as duas
Código 0 = livre (todas as pedidas), 1 = alguma ocupada (a de pid morto também: o próximo gate a assume).

Ocupada: não esperar em laço gastando tokens. Fazer o trabalho que não precisa do emulador, ou deixar a prova na fila em
segundo plano (uma notificação só, no fim) e encerrar o turno.
"""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import gate_trava  # noqa: E402

pedidas = [a for a in sys.argv[1:] if a in ("ps1", "ps2")] or ["ps1", "ps2"]
ocupada = 0
for qual in pedidas:
    linha = gate_trava.descrever(qual)
    ocupada |= not linha.endswith("LIVRE")
    print(linha)
sys.exit(ocupada)
