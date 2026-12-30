"""Monta a página do relatório da versão de teste de um jogo de PS2 da engine (18/11/2026).

A versão de teste (`ps1cli ps2 entrega --teste`, pela aba Apps do OPL) grava no pendrive a pasta
APPS/<JOGO>_TESTE/RELATORIO/ com o REGISTRO.TXT (o registro inteiro do jogo) e as fotos FOTO_NNN.PPM (640x448, a tela
como o console desenhou). Copie essa pasta para o PC e rode:

    python tools/ps2_relatorio/montar_relatorio.py <pasta RELATORIO>

Sai RELATORIO.html na mesma pasta, com as fotos em PNG (no tamanho da tela do jogo, regra 20): até onde o jogo foi
(os marcos do boot e a última linha), o console, o vídeo de abertura, o FPS de cada sala, o que falhou e cada foto
com o motivo dela.
"""
import html
import re
import sys
from pathlib import Path

from PIL import Image


def ler_ppm(p: Path) -> Image.Image:
    return Image.open(p).convert("RGB")


def main() -> int:
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    pasta = Path(sys.argv[1])
    reg = pasta / "REGISTRO.TXT"
    if not reg.exists():
        print(f"ERRO: {reg} não existe (copie a pasta RELATORIO inteira do pendrive)")
        return 1
    linhas = reg.read_text(encoding="utf-8", errors="replace").splitlines()
    marcos = [l for l in linhas if l.startswith("RELAT:MARCO")]
    salas = [l for l in linhas if l.startswith("RELAT:FPS")]
    falhas = [l for l in linhas if " FAIL" in l or "FALHOU" in l or l.startswith("RELAT:SEM") or l.startswith("ENTREGA:")]
    video = [l for l in linhas if re.match(r"PS2ENGINE:(INTRO|VIDEOSINC|VIDEOMODO)", l)]
    console = [l for l in linhas if re.match(r"PS2ENGINE:(BOOT_OK|CONSOLE|INIT_GS_OK|IOPPATCH|PASTA|PASTALIDA|PACOTETEST|TELACARREGANDO)", l)]
    fotos_info = {}
    for l in linhas:
        m = re.match(r"RELAT:FOTO (FOTO_\d+\.PPM) (.*)", l)
        if m:
            fotos_info[m.group(1)] = m.group(2)

    tabela = []
    for l in salas:
        m = re.match(r"RELAT:FPS sala (\S+) \(([^,]+), quadro (\d+)\): (\d+) quadros, media ([\d.]+) fps, pior quadro ([\d.]+) ms, (\d+) lentos.*heap (\d+) KB", l)
        if m:
            tabela.append(m.groups())

    fotos = sorted(pasta.glob("FOTO_*.PPM"))
    pngs = []
    for f in fotos:
        png = f.with_suffix(".png")
        try:
            ler_ppm(f).save(png)
            pngs.append((f.name, png.name))
        except OSError as e:
            pngs.append((f.name, None))
            print(f"aviso: {f.name} não abriu ({e})")

    e = html.escape
    p = ['<!doctype html><html lang="pt-BR"><head><meta charset="utf-8"><title>Relatório do teste no PS2</title>',
         "<style>body{font-family:system-ui,sans-serif;background:#15171c;color:#e6e6e6;margin:24px;max-width:1100px}"
         "h1,h2{color:#f0a64a}table{border-collapse:collapse;width:100%}td,th{border:1px solid #444;padding:4px 8px;text-align:left}"
         ".ruim{color:#ff7b6b}.bom{color:#8fd18f}pre{white-space:pre-wrap;background:#0e0f12;padding:8px;font-size:12px}"
         "figure{display:inline-block;margin:8px;vertical-align:top}figcaption{max-width:640px;font-size:13px}</style></head><body>",
         f"<h1>Relatório do teste no PS2</h1><p>{e(str(pasta))}: {len(linhas)} linhas no registro, {len(fotos)} foto(s).</p>",
         "<h2>Até onde o jogo foi</h2><ol>"]
    p += [f"<li>{e(l[len('RELAT:MARCO '):])}</li>" for l in marcos]
    p.append(f"</ol><p>A última linha do registro: <code>{e(linhas[-1] if linhas else '(vazio)')}</code></p>")
    p.append("<h2>O console e o disco</h2><pre>" + e("\n".join(console) or "(nenhuma linha)") + "</pre>")
    p.append("<h2>O vídeo e o modo de vídeo</h2><pre>" + e("\n".join(video) or "(nenhum vídeo tocou)") + "</pre>")
    p.append("<h2>O FPS de cada sala</h2>")
    if tabela:
        p.append("<table><tr><th>Sala</th><th>Quando</th><th>Quadros</th><th>FPS médio</th><th>Pior quadro</th><th>Lentos (&gt;20 ms)</th><th>Heap</th></tr>")
        for sala, quando, _q, quadros, fps, pior, lentos, heap in tabela:
            cls = "ruim" if float(fps) < 58 or float(pior) > 20 else "bom"
            p.append(f'<tr class="{cls}"><td>{e(sala)}</td><td>{e(quando)}</td><td>{quadros}</td><td>{fps}</td><td>{pior} ms</td><td>{lentos}</td><td>{heap} KB</td></tr>')
        p.append("</table><p>A regra do PS2: 58 fps ou mais e nenhum quadro acima de 20 ms (em vermelho o que passou).</p>")
    else:
        p.append("<p>Nenhuma medida de sala (o jogo não chegou ao laço, ou ficou menos de 30 s numa sala).</p>")
    p.append(f"<h2>O que falhou ({len(falhas)})</h2><pre class='ruim'>" + e("\n".join(falhas) or "nada") + "</pre>")
    p.append("<h2>As fotos</h2>")
    for nome, png in pngs:
        cap = e(f"{nome}: {fotos_info.get(nome, '')}")
        p.append(f'<figure><img src="{png}" width="640"><figcaption>{cap}</figcaption></figure>' if png else f"<p>{cap} (não abriu)</p>")
    p.append("<h2>O registro inteiro</h2><pre>" + e("\n".join(linhas)) + "</pre></body></html>")
    saida = pasta / "RELATORIO.html"
    saida.write_text("\n".join(p), encoding="utf-8")
    print(f"{saida}: {len(marcos)} marcos, {len(tabela)} medidas de sala, {len(falhas)} falhas, {len(pngs)} fotos")
    return 0


if __name__ == "__main__":
    sys.exit(main())
