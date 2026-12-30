"""ES4 (28/11/2026): o catálogo "o emulador esconde", conferido no gate auditoria.

Cada diferença entre o PCSX2 e o console (o SCPH-90006) que já custou uma ida ao aparelho vira uma regra com a conferência
dela no código ou no build. O texto de cada regra fica em docs/ps2/O_EMULADOR_ESCONDE.md. A regra que só o console prova
(o vídeo parado no 1º quadro) entra no catálogo sem conferência automática: o gate lista, não aprova.

Uma violação conhecida, com a dívida aberta, fica em CONHECIDAS e sai como aviso; uma nova reprova o gate.
"""
from __future__ import annotations

import re
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[2]

# (regra, arquivo relativo) -> a dívida que cobre a correção
CONHECIDAS: dict[tuple[str, str], str] = {}  # o 480p (DT-495) foi acertado em 03/12


def _c(raiz: Path, *pastas: str):
    for p in pastas:
        yield from sorted((raiz / p).rglob("*.c"))


def conf_480p(raiz: Path) -> list[str]:
    """O libgraph põe o 480p com 1440 de largura: a tela de 640 sai com a ampliação errada no console (a imagem anda para o
    lado); o PCSX2 mostra certo. Quem liga o GRAPH_MODE_HDTV_480P tem de acertar o DISPLAY com a largura de 1280 (2 x 640)."""
    ruins = []
    for f in _c(raiz, "engines/ps2"):
        t = f.read_text(encoding="utf-8", errors="replace")
        if "GRAPH_MODE_HDTV_480P" in t and not re.search(r"GS_SET_DISPLAY\([^;]*1280", t):
            ruins.append(f.relative_to(raiz).as_posix())
    return ruins


def conf_sif0(raiz: Path) -> list[str]:
    """O tratador do SIF0 que o initCmdRpc do ps2link instala come a resposta de um SifLoadModule pedido depois (a tela
    travava no PADMAN); no PCSX2 às vezes passava. O controle (Prds_ControlePreparar) vem antes do initCmdRpc no patch."""
    patch = raiz / "engines/ps2/prds/ps2link/ps2link_prds.patch"
    if not patch.is_file():
        return [f"{patch.relative_to(raiz).as_posix()}: não existe"]
    t = patch.read_text(encoding="utf-8", errors="replace")
    a, b = t.find("Prds_ControlePreparar();"), t.find("initCmdRpc();")
    return [] if 0 <= a < b else [f"{patch.relative_to(raiz).as_posix()}: o Prds_ControlePreparar não vem antes do initCmdRpc"]


def conf_pilha(raiz: Path) -> list[str]:
    """O ELF que passa do espaço antes da pilha (o ps2link em 0xF8000) roda no PCSX2 e cai no console (a TLB store
    exception): a trava de memória (ES1) tem de estar no build do ps2link e nos da Central."""
    falta = []
    for rel, marca in (("tools/ps2_setup/ps2link.sh", "trava_memoria.py"), ("tools/prds/montar_central.py", "trava_memoria"),
                       ("tools/verify/central_prds.py", "trava_memoria")):
        f = raiz / rel
        if not f.is_file() or marca not in f.read_text(encoding="utf-8", errors="replace"):
            falta.append(f"{rel}: sem a trava de memória (ES1)")
    return falta


def conf_host(raiz: Path) -> list[str]:
    """O PCSX2 abre o host: (a pasta do PC) e o console sem o ps2link não: o jogo de teste lia e gravava pelo host: e no
    aparelho travou. O disco para o console é sempre o da entrega (ENTREGA=sim, sem os autotestes, regra 27)."""
    f = raiz / "src/Ps1Engine.Core/Ps2/Ps2Projeto.cs"
    t = f.read_text(encoding="utf-8", errors="replace") if f.is_file() else ""
    return [] if '"ENTREGA=sim"' in t else ["src/Ps1Engine.Core/Ps2/Ps2Projeto.cs: o build do disco sem o ENTREGA=sim"]


# id, a diferença, a conferência (None: só o console prova)
REGRAS = [
    ("480p", "o 480p de 1440 de largura do libgraph (a imagem anda para o lado no console)", conf_480p),
    ("host", "o host: do PCSX2 (o console sem o ps2link não tem a pasta do PC)", conf_host),
    ("sif0", "o tratador do SIF0 do ps2link come a resposta de RPC pedida depois", conf_sif0),
    ("pilha", "o ELF que atropela a pilha roda no PCSX2 e cai no console", conf_pilha),
    ("video", "o vídeo parado no 1º quadro no console (no PCSX2 anda)", None),
]


def conferir(raiz: Path = RAIZ) -> tuple[list[str], list[str]]:
    """Devolve (os problemas que reprovam, os avisos: as violações conhecidas e as regras só do console)."""
    probs, avisos = [], []
    for rid, texto, conf in REGRAS:
        if conf is None:
            avisos.append(f"emulador esconde [{rid}] {texto}: só o console prova (docs/ps2/O_EMULADOR_ESCONDE.md)")
            continue
        for ruim in conf(raiz):
            arq = ruim.split(":", 1)[0]
            if (rid, arq) in CONHECIDAS:
                avisos.append(f"emulador esconde [{rid}] {ruim}: conhecido, {CONHECIDAS[(rid, arq)]}")
            else:
                probs.append(f"emulador esconde [{rid}] {texto}: {ruim}")
    return probs, avisos


if __name__ == "__main__":
    p, a = conferir()
    print("\n".join(p + a) or "nada")
    raise SystemExit(1 if p else 0)
