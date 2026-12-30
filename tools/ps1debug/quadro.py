#!/usr/bin/env python3
"""H7 (27/10): a captura de um quadro do jogo de PS1, o "RenderDoc do PS1".

    python tools/ps1debug/quadro.py projects/<Jogo> [--quadro 90] [--saida pasta] [--segundos 200]
    python tools/ps1debug/quadro.py --tty arquivo.txt [--saida pasta]     (só remonta um TTY já gravado)

Compila uma cópia limpa do jogo com -DPS1_CAPTURA_QUADRO=N (e o roteiro de teste, -DPS1_SELFTEST_GAMEPLAY, que leva o
jogo do menu até a partida sozinho), roda no DuckStation e lê do TTY os pacotes da ordering table do quadro N da partida
(captura.c: cada pacote na ordem em que a GPU desenha). Depois decodifica os comandos GP0 (psx-spx, "GPU Render Polygon /
Line / Rectangle Commands") e escreve na pasta de saída:
  - quadro.html: o quadro remontado passo a passo (uma barra anda primitiva por primitiva e mostra o comando, a cor, se
    tem textura e transparência e quanto da tela cobre), a sobreposição (quantas vezes cada pixel foi pintado) e as
    primitivas mais caras;
  - sobreposicao.png e quadro.png (o desenho em cores chapadas: a textura não vem, só a cor da primitiva);
  - quadro.json com tudo.
O custo é a conta da engine (Ps1Budget.cs, medida no DuckStation): 2,31e-4 linha de vídeo por pixel liso e 4,75e-4 por
pixel com textura, mais ~0,07 linha por primitiva.
"""
from __future__ import annotations

import argparse
import base64
import io
import json
import re
import sys
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(RAIZ / "tools" / "verify"))

LARG, ALT = 320, 240
LINHA_PIXEL_LISO, LINHA_PIXEL_TEXTURA, LINHA_PRIMITIVA = 2.31e-4, 4.75e-4, 0.07


def xy(w: int) -> tuple[int, int]:
    """O vértice do GP0: x nos 11 bits de baixo e y nos 11 bits da metade de cima, com sinal."""
    x, y = w & 0x7FF, (w >> 16) & 0x7FF
    return (x - 0x800 if x & 0x400 else x, y - 0x800 if y & 0x400 else y)


def rgb(w: int) -> tuple[int, int, int]:
    return (w & 0xFF, (w >> 8) & 0xFF, (w >> 16) & 0xFF)


def decodificar(pacotes: list[list[int]]) -> tuple[list[dict], list[str]]:
    """Os comandos GP0 de cada pacote. Devolve as primitivas (na ordem do desenho) e os avisos."""
    prims: list[dict] = []
    avisos: list[str] = []
    tpage = 0
    for np_, pac in enumerate(pacotes):
        i = 0
        while i < len(pac):
            w0 = pac[i]
            c = w0 >> 24
            if 0x20 <= c <= 0x3F:
                quad, tex, gour, semi = bool(c & 8), bool(c & 4), bool(c & 0x10), bool(c & 2)
                nv = 4 if quad else 3
                tam = 1 + nv * (1 + tex) + (nv - 1 if gour else 0)
                if i + tam > len(pac):
                    avisos.append(f"pacote {np_}: o polígono 0x{c:02x} passa do fim do pacote (cortado na captura?)")
                    break
                k, vs, cores = i + 1, [], [rgb(w0)]
                for v in range(nv):
                    if gour and v > 0:
                        cores.append(rgb(pac[k]))
                        k += 1
                    vs.append(xy(pac[k]))
                    k += 1
                    if tex:
                        if v == 1:
                            tpage = (pac[k] >> 16) & 0xFFFF  # o tpage vem no 2º uv do polígono com textura
                        k += 1
                prims.append({"tipo": "quad" if quad else "tri", "cmd": c, "v": vs, "cores": cores, "textura": tex, "semi": semi,
                              "prof": (tpage >> 7) & 3 if tex else None, "modo": (tpage >> 5) & 3, "pacote": np_})
                i += tam
            elif 0x40 <= c <= 0x5F:
                gour, poli = bool(c & 0x10), bool(c & 8)
                k, vs, cores = i + 1, [], [rgb(w0)]
                while k < len(pac):
                    if poli and len(vs) >= 2 and (pac[k] & 0xF000F000) == 0x50005000:
                        k += 1
                        break
                    if gour and vs:
                        cores.append(rgb(pac[k]))
                        k += 1
                    if k >= len(pac):
                        break
                    vs.append(xy(pac[k]))
                    k += 1
                    if not poli and len(vs) == 2:
                        break
                prims.append({"tipo": "linha", "cmd": c, "v": vs, "cores": cores, "textura": False, "semi": bool(c & 2), "prof": None, "pacote": np_})
                i = k
            elif 0x60 <= c <= 0x7F:
                tam_cod, tex = (c >> 3) & 3, bool(c & 4)
                tam = 2 + tex + (tam_cod == 0)
                if i + tam > len(pac):
                    avisos.append(f"pacote {np_}: o retângulo 0x{c:02x} passa do fim do pacote")
                    break
                x, y = xy(pac[i + 1])
                if tam_cod == 0:
                    wh = pac[i + 2 + tex]
                    w, h = wh & 0x3FF, (wh >> 16) & 0x1FF
                else:
                    w = h = {1: 1, 2: 8, 3: 16}[tam_cod]
                prims.append({"tipo": "ret", "cmd": c, "v": [(x, y), (x + w, y), (x + w, y + h), (x, y + h)], "cores": [rgb(w0)],
                              "textura": tex, "semi": bool(c & 2), "prof": (tpage >> 7) & 3 if tex else None, "modo": (tpage >> 5) & 3,
                              "pacote": np_})
                i += tam
            elif c == 0x02:
                if i + 3 > len(pac):
                    break
                x, y = xy(pac[i + 1])
                w, h = pac[i + 2] & 0x3FF, (pac[i + 2] >> 16) & 0x1FF
                prims.append({"tipo": "preencher", "cmd": c, "v": [(x, y), (x + w, y), (x + w, y + h), (x, y + h)], "cores": [rgb(w0)],
                              "textura": False, "semi": False, "prof": None, "pacote": np_})
                i += 3
            elif c == 0xE1:
                tpage = w0 & 0xFFFF
                i += 1
            elif 0xE2 <= c <= 0xE6 or c in (0x00, 0x01):
                i += 1
            elif 0x80 <= c <= 0x9F:
                i += 4
            else:
                avisos.append(f"pacote {np_}: o comando 0x{c:02x} a prova não conhece; o resto do pacote fica de fora")
                break
    return prims, avisos


def area(vs: list[tuple[int, int]]) -> float:
    s = 0.0
    for a, b in zip(vs, vs[1:] + vs[:1]):
        s += a[0] * b[1] - b[0] * a[1]
    return abs(s) / 2


def remontar(prims: list[dict]):
    """O quadro em cores chapadas e a sobreposição (quantas vezes cada pixel foi pintado), com o PIL e o numpy."""
    import numpy as np
    from PIL import Image, ImageDraw

    tela = np.zeros((ALT, LARG, 3), np.int32)
    conta = np.zeros((ALT, LARG), np.uint16)
    for p in prims:
        vs = p["v"]
        if p["tipo"] == "quad":
            vs = [vs[0], vs[1], vs[3], vs[2]]  # o quad do PS1 é dois triângulos (0,1,2) e (1,2,3): em volta é 0,1,3,2
        cor = np.array([int(sum(c[k] for c in p["cores"]) / len(p["cores"])) for k in range(3)], np.int32)
        if p["textura"]:
            cor = np.minimum(255, cor * 16 // 10)  # a cor da textura vezes a do vértice: mais clara
        m = Image.new("L", (LARG, ALT), 0)
        if p["tipo"] == "linha":
            ImageDraw.Draw(m).line(vs, fill=1)
        else:
            ImageDraw.Draw(m).polygon(vs, fill=1)
        sel = np.asarray(m, bool)
        conta += sel
        if p["semi"]:
            # os 4 modos da transparência (psx-spx, "GPU Semi-Transparency"): B/2+F/2, B+F, B-F, B+F/4
            fundo = tela[sel]
            modo = p.get("modo", 0)
            nova = (fundo + cor) // 2 if modo == 0 else fundo + cor if modo == 1 else fundo - cor if modo == 2 else fundo + cor // 4
            tela[sel] = np.clip(nova, 0, 255)
        else:
            tela[sel] = cor
    quadro = Image.fromarray(tela.astype(np.uint8), "RGB")
    pior = int(conta.max()) if conta.size else 0
    cores = np.array([[0, 0, 0], [30, 60, 160], [40, 170, 90], [230, 200, 40], [240, 120, 30], [220, 40, 40], [255, 255, 255]], np.uint8)
    sobre = Image.fromarray(cores[np.clip(conta, 0, 6)], "RGB")
    return quadro, sobre, pior, float((conta > 0).mean()), float(conta.sum() / max(1, (conta > 0).sum()))


def png64(img) -> str:
    b = io.BytesIO()
    img.resize((LARG * 2, ALT * 2), 0).save(b, "PNG")
    return base64.b64encode(b.getvalue()).decode()


HTML = """<!doctype html><html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Captura do quadro</title><style>
:root{--fundo:#15161a;--texto:#e6e3da;--fraco:#9a978e;--borda:#33343a;--real:#e8b14a}
body{background:var(--fundo);color:var(--texto);font:14px system-ui,sans-serif;margin:16px;max-width:1100px}
h1{font-size:20px}h2{font-size:16px;margin-top:24px}canvas,img{image-rendering:pixelated;border:1px solid var(--borda);max-width:100%}
.lin{display:flex;gap:16px;flex-wrap:wrap}.peq{color:var(--fraco)}table{border-collapse:collapse}td,th{border-bottom:1px solid var(--borda);padding:3px 8px;text-align:left}
input[type=range]{width:100%}#info{font-family:ui-monospace,monospace;white-space:pre-wrap}
</style></head><body>
<h1>Captura do quadro __QUADRO__</h1>
<p class="peq">__RESUMO__</p>
<div class="lin"><div><canvas id="c" width="640" height="480"></canvas><br>
<input type="range" id="r" min="0" max="__N__" value="__N__"><div id="info"></div></div>
<div><img src="data:image/png;base64,__SOBRE__" width="640" alt="sobreposição"><p class="peq">sobreposição: azul 1 vez, verde 2, amarelo 3, laranja 4, vermelho 5, branco 6 ou mais</p></div></div>
<h2>As primitivas mais caras</h2><table><tr><th>nº</th><th>tipo</th><th>pixels</th><th>linhas</th><th>textura</th><th>transparente</th></tr>__TOP__</table>
<p class="peq">As cores são as das primitivas (a textura não vem na captura). Custo pela conta da engine (Ps1Budget).</p>
<script>
const P=__PRIMS__;const c=document.getElementById('c'),g=c.getContext('2d'),r=document.getElementById('r'),info=document.getElementById('info');
function cor(p){let n=p.cores.length,s=[0,0,0];p.cores.forEach(k=>{s[0]+=k[0];s[1]+=k[1];s[2]+=k[2]});s=s.map(v=>v/n*(p.textura?1.6:1));return `rgb(${s.map(v=>Math.min(255,v|0))})`}
function desenha(k){g.fillStyle='#000';g.fillRect(0,0,640,480);g.save();g.scale(2,2);
for(let i=0;i<k;i++){const p=P[i];let v=p.v;if(p.tipo=='quad')v=[v[0],v[1],v[3],v[2]];g.beginPath();g.moveTo(v[0][0],v[0][1]);v.slice(1).forEach(q=>g.lineTo(q[0],q[1]));
if(p.tipo=='linha'){g.strokeStyle=cor(p);g.stroke()}else{g.closePath();g.globalCompositeOperation=p.semi?['source-over','lighter','difference','lighter'][p.modo]:'source-over';g.globalAlpha=p.semi&&(p.modo==0)?.5:p.semi&&p.modo==3?.25:1;g.fillStyle=cor(p);g.fill();g.globalAlpha=1;g.globalCompositeOperation='source-over'}
if(i==k-1){g.strokeStyle='#ff3';g.lineWidth=1;g.stroke()}}g.restore();
const p=P[k-1];info.textContent=k?`primitiva ${k} de ${P.length}: ${p.tipo} (comando 0x${p.cmd.toString(16)}), ${p.pixels} pixels, ~${p.linhas.toFixed(2)} linhas${p.textura?', textura '+['4 bits','8 bits','15 bits','?'][p.prof]:''}${p.semi?', transparente':''}\\nvértices ${JSON.stringify(p.v)}`:'nada desenhado'}
r.oninput=()=>desenha(+r.value);desenha(P.length);
</script></body></html>"""


def escrever(tty: list[str], saida: Path, quadro_n: str) -> dict:
    pacotes = []
    for l in tty:
        m = re.search(r"PS1ENGINE:QPKT ([0-9a-f]{2})((?: [0-9a-f]{8})*)", l)
        if m:
            pacotes.append([int(w, 16) for w in m.group(2).split()])
    fim = next((l for l in tty if "PS1ENGINE:QUADRO fim" in l), None)
    prims, avisos = decodificar(pacotes)
    if fim is None:
        avisos.append("o TTY não tem o fim da captura (PS1ENGINE:QUADRO fim): o quadro pode estar incompleto")
    for p in prims:
        p["pixels"] = int(area(p["v"])) if p["tipo"] != "linha" else 0
        p["linhas"] = p["pixels"] * (LINHA_PIXEL_TEXTURA if p["textura"] else LINHA_PIXEL_LISO) + LINHA_PRIMITIVA
    saida.mkdir(parents=True, exist_ok=True)
    quadro, sobre, pior, cobre, media = remontar(prims)
    quadro.save(saida / "quadro.png")
    sobre.save(saida / "sobreposicao.png")
    total = sum(p["linhas"] for p in prims)
    tipos: dict[str, int] = {}
    for p in prims:
        tipos[p["tipo"]] = tipos.get(p["tipo"], 0) + 1
    resumo = (f"{len(pacotes)} pacotes, {len(prims)} primitivas ({', '.join(f'{v} {k}' for k, v in sorted(tipos.items()))}); "
              f"{sum(1 for p in prims if p['textura'])} com textura, {sum(1 for p in prims if p['semi'])} transparentes; "
              f"a tela coberta {cobre * 100:.0f}%, cada pixel pintado {media:.1f} vez(es) em média e no pior {pior}; "
              f"custo estimado da GPU ~{total:.0f} linhas de vídeo (263 = 60 quadros/s)")
    caras = sorted(range(len(prims)), key=lambda i: -prims[i]["linhas"])[:15]
    top = "".join(f"<tr><td>{i + 1}</td><td>{prims[i]['tipo']}</td><td>{prims[i]['pixels']}</td><td>{prims[i]['linhas']:.2f}</td>"
                  f"<td>{'sim' if prims[i]['textura'] else ''}</td><td>{'sim' if prims[i]['semi'] else ''}</td></tr>" for i in caras)
    html = (HTML.replace("__QUADRO__", quadro_n).replace("__RESUMO__", resumo + ("<br>" + "<br>".join(avisos) if avisos else ""))
            .replace("__N__", str(len(prims))).replace("__SOBRE__", png64(sobre)).replace("__TOP__", top)
            .replace("__PRIMS__", json.dumps(prims, separators=(",", ":"))))
    (saida / "quadro.html").write_text(html, encoding="utf-8")
    dados = {"pacotes": len(pacotes), "primitivas": len(prims), "tipos": tipos, "linhas": round(total, 1), "cobre": round(cobre, 3),
             "pior_sobreposicao": pior, "media_sobreposicao": round(media, 2), "avisos": avisos}
    (saida / "quadro.json").write_text(json.dumps({**dados, "lista": prims}, ensure_ascii=False), encoding="utf-8")
    return dados


def capturar(projeto: Path, n: int, segundos: int) -> list[str]:
    import emulator
    import verify as v

    emu = v.find_duckstation()
    make = v.find_make()
    if not emu or not make or not v.find_mips_bin():
        sys.exit("ERRO: falta o DuckStation, o make ou o GCC do MIPS (os mesmos do gate emulator)")
    rel = projeto.resolve().relative_to(RAIZ).as_posix()
    tmp = v.clean_copy([rel, "sdk", "cd", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    dotnet = v.find_dotnet_with_sdk()
    cli = RAIZ / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    st = v.run([dotnet, str(cli), "assets", str(tmp / rel)])
    if st.returncode != 0:
        sys.exit("ERRO: ps1cli assets falhou\n" + st.stdout[-2000:])
    r = v.run([make, "-C", str(tmp / rel), "all", "iso", f"EXTRA_CFLAGS=-DPS1_SELFTEST_GAMEPLAY -DPS1_CAPTURA_QUADRO={n}"], env=v.build_env())
    if r.returncode != 0:
        sys.exit("ERRO: o make falhou\n" + (r.stdout + r.stderr)[-3000:])
    _, linhas, motivo = emulator.boot_and_collect(emu, tmp / rel / "output" / "game.cue", segundos, ["PS1ENGINE:QUADRO fim"])
    if not any("PS1ENGINE:QUADRO fim" in l for l in linhas):
        sys.exit(f"ERRO: o quadro {n} não saiu no TTY em {segundos} s ({motivo})")
    return linhas


def main() -> int:
    with __import__("contextlib").suppress(AttributeError, ValueError):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    a = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    a.add_argument("projeto", nargs="?")
    a.add_argument("--quadro", type=int, default=90)
    a.add_argument("--saida")
    a.add_argument("--segundos", type=int, default=200)
    a.add_argument("--tty")
    o = a.parse_args()
    if o.tty:
        linhas = Path(o.tty).read_text(encoding="utf-8", errors="replace").splitlines()
        saida = Path(o.saida or Path(o.tty).with_suffix(""))
    elif o.projeto:
        proj = (RAIZ / o.projeto) if not Path(o.projeto).is_absolute() else Path(o.projeto)
        linhas = capturar(proj, o.quadro, o.segundos)
        saida = Path(o.saida or proj / "build" / "quadro")
        saida.mkdir(parents=True, exist_ok=True)
        (saida / "tty.txt").write_text("\n".join(linhas), encoding="utf-8")
    else:
        a.print_help()
        return 2
    d = escrever(linhas, saida, str(o.quadro))
    print(f"[QUADRO OK] {d['primitivas']} primitivas em {d['pacotes']} pacotes, ~{d['linhas']} linhas de GPU, sobreposição pior {d['pior_sobreposicao']}: {saida / 'quadro.html'}")
    for av in d["avisos"]:
        print("aviso:", av)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
