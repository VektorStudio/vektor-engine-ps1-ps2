"""H3 (27/10): o teste de imagem do gate emulator. As fotos da tela que o jogo manda pelo TTY nos pontos fixos do roteiro
de teste (as telas com nome: início, menu, a cena, o final... e os quadros 120 e 240) são comparadas com as fotos de
referência guardadas em tools/verify/referencias/<Projeto>/. Pega o que o "dá boot e desenha" não pega: uma textura
trocada, um menu torto, uma cor errada.

A regra: um ponto conta como diferente quando algum canal muda mais que LIMIAR (as fotos são de 5 bits por canal,
remontadas em 8: o arredondamento fica longe disso); a foto reprova quando mais de MAXIMO dos pontos mudam. Uma foto sem
referência não reprova: o gate diz qual falta. Para aceitar as fotos novas (o jogo mudou de propósito):
    python tools/verify/verify.py emulator --project <Jogo> --atualizar-imagens
"""
from __future__ import annotations

import shutil
from pathlib import Path

LIMIAR = 24
MAXIMO = 0.02

# as fotos que saem sempre no mesmo ponto do roteiro (as outras levam o número do quadro, que muda de uma rodada para outra)
FIXAS = ("jogo_tela_inicio.png", "jogo_tela_menu.png", "jogo_tela_estudio.png", "jogo_tela_video.png", "jogo_tela_textura_sem.png",
         "jogo_tela_textura_com.png", "jogo_tela_cena.png", "jogo_tela_final.png", "jogo_tela_creditos.png", "jogo_tela_volta.png",
         "jogo_quadro_120.png", "jogo_quadro_240.png")


def diferenca(a: Path, b: Path) -> float:
    """A fração dos pontos que mudaram (1.0 se o tamanho mudou)."""
    from PIL import Image

    ia, ib = Image.open(a).convert("RGB"), Image.open(b).convert("RGB")
    if ia.size != ib.size:
        return 1.0
    pa, pb = ia.load(), ib.load()
    w, h = ia.size
    mudou = 0
    for y in range(h):
        for x in range(w):
            ca, cb = pa[x, y], pb[x, y]
            if abs(ca[0] - cb[0]) > LIMIAR or abs(ca[1] - cb[1]) > LIMIAR or abs(ca[2] - cb[2]) > LIMIAR:
                mudou += 1
    return mudou / max(1, w * h)


def comparar(fotos: Path, referencias: Path, atualizar: bool = False) -> tuple[list[str], list[str]]:
    """Devolve (as linhas para os detalhes do gate, as fotos que reprovaram). Com atualizar, as fotos de agora viram a
    referência (e nada reprova)."""
    linhas: list[str] = []
    ruins: list[str] = []
    presentes = [n for n in FIXAS if (fotos / n).exists()]
    if atualizar:
        referencias.mkdir(parents=True, exist_ok=True)
        for n in presentes:
            shutil.copy2(fotos / n, referencias / n)
        linhas.append(f"IMAGEM: {len(presentes)} fotos viraram a referência em {referencias}")
        return linhas, ruins
    sem = []
    for n in presentes:
        ref = referencias / n
        if not ref.exists():
            sem.append(n)
            continue
        d = diferenca(fotos / n, ref)
        if d > MAXIMO:
            ruins.append(n)
            linhas.append(f"IMAGEM: {n} mudou em {d * 100:.1f}% dos pontos (o limite é {MAXIMO * 100:.0f}%): compare com {ref}")
        else:
            linhas.append(f"IMAGEM: {n} igual à referência ({d * 100:.1f}% dos pontos mudaram)")
    if sem:
        linhas.append(f"IMAGEM: sem referência para {', '.join(sem)} (rode com --atualizar-imagens para guardar as de agora)")
    return linhas, ruins
