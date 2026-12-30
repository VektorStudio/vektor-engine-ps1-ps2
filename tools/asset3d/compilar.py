"""O comando único do asset 3D (o AS1 da fila, o bloco AS: o sistema de assets aprovado pelo usuário em 15/11).

    python tools/asset3d/compilar.py <fonte.glb> --alvo ps2 --perfil <perfil> --saida <pasta> [--nome <nome>]
    python tools/asset3d/compilar.py --relatorio <asset.glb> [--perfil <perfil>]     (só confere um .glb pronto)
    python tools/asset3d/compilar.py --perfis                                         (lista os perfis)

A fonte é a malha do TRELLIS.2 com a cor nos vértices (`tools/asset3d/trellis2.py`, a saída `output/3d/*_cor_*.glb`).
O perfil (`tools/asset3d/perfis_asset.json`) diz o script do rig no Blender, os argumentos, o alvo de triângulos e os
limites do console. O comando roda o Blender em segundo plano, lê de volta o `.glb` que saiu (os triângulos, os ossos, os
clipes, a textura de dentro: o lado e as cores) e escreve o relatório `<nome>.relatorio.json` e `.md` ao lado, com cada
limite APROVADO ou REPROVADO. Nada é dado como pronto sem a leitura do arquivo final.

O alvo `ps1` (o AS3, 16/11) sai da mesma fonte pelo caminho do PS1 que já existia: o `assar_blender.py` (a malha
reduzida, a UV e a cor assada), o `rig_iterar.py` (o `rig_ps1.py`, as 11 peças rígidas, e o `tools/glb_para_ps1.py`, o
`.ps1char.json` e a textura do corpo de 64 ou 128 em 4 ou 8 bits) e o `avaliar_ps1char.py` (as aberturas nas juntas).
O perfil traz o bloco `ps1` (o esqueleto base, a altura, os triângulos do assado, a textura) e o relatório lê de volta o
`.ps1char.json` e a TIM que saíram. O `duplo` faz os dois, o PS2 e o PS1, da mesma fonte.

Os limites do PS2 que o relatório confere vêm da engine: o skin pela VU1 até 30 ossos (`docs/ps2/REGRAS_DO_PS2.md`), a
textura do personagem até 256 de lado em 256 cores (PSMT8, a seção 8 das regras), e o alvo de triângulos do perfil (a
tabela de partida: `docs/ORCAMENTOS_DE_PARTIDA.md`).
"""
from __future__ import annotations

import argparse
import io
import json
import os
import struct
import subprocess
import sys
import time
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[2]
PERFIS = Path(__file__).with_name("perfis_asset.json")
BLENDER = os.environ.get("BLENDER", r"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe")


def ler_glb(caminho: Path) -> tuple[dict, bytes]:
    dados = caminho.read_bytes()
    if dados[:4] != b"glTF":
        raise ValueError(f"{caminho} não é um GLB")
    pos, js, binario = 12, None, b""
    while pos < len(dados):
        tam, tipo = struct.unpack_from("<II", dados, pos)
        pedaco = dados[pos + 8:pos + 8 + tam]
        if tipo == 0x4E4F534A:
            js = json.loads(pedaco)
        elif tipo == 0x004E4942:
            binario = pedaco
        pos += 8 + tam
    if js is None:
        raise ValueError(f"{caminho} sem o bloco JSON")
    return js, binario


def medir(caminho: Path) -> dict:
    """O que o .glb tem de verdade: lido do arquivo, não do script que o gerou."""
    js, binario = ler_glb(caminho)
    tris = 0
    for malha in js.get("meshes", []):
        for prim in malha.get("primitives", []):
            if prim.get("mode", 4) != 4:
                continue
            if "indices" in prim:
                tris += js["accessors"][prim["indices"]]["count"] // 3
            else:
                tris += js["accessors"][prim["attributes"]["POSITION"]]["count"] // 3
    ossos = max((len(s.get("joints", [])) for s in js.get("skins", [])), default=0)
    clipes = [a.get("name", "") for a in js.get("animations", [])]
    texturas = []
    for img in js.get("images", []):
        if "bufferView" not in img:
            texturas.append({"nome": img.get("uri", "?"), "erro": "a imagem não está dentro do GLB"})
            continue
        bv = js["bufferViews"][img["bufferView"]]
        png = binario[bv.get("byteOffset", 0):bv.get("byteOffset", 0) + bv["byteLength"]]
        try:
            from PIL import Image
            im = Image.open(io.BytesIO(png)).convert("RGBA")
            cores = len(im.getcolors(maxcolors=1 << 24))
            texturas.append({"nome": img.get("name", ""), "lado": [im.width, im.height], "cores": cores, "bytes_png": len(png)})
        except Exception as e:  # noqa: BLE001 (a imagem que o PIL não abre vira um erro no relatório, nunca some)
            texturas.append({"nome": img.get("name", ""), "erro": f"não abriu: {e}"})
    return {"arquivo": str(caminho), "triangulos": tris, "ossos": ossos, "clipes": clipes, "texturas": texturas}


def gravar_glb(caminho: Path, js: dict, binario: bytes) -> None:
    j = json.dumps(js, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    j += b" " * (-len(j) % 4)
    binario += b"\0" * (-len(binario) % 4)
    js_len, bin_len = len(j), len(binario)
    total = 12 + 8 + js_len + 8 + bin_len
    caminho.write_bytes(struct.pack("<III", 0x46546C67, 2, total) + struct.pack("<II", js_len, 0x4E4F534A) + j
                        + struct.pack("<II", bin_len, 0x004E4942) + binario)


def reduzir_cores(caminho: Path, cores: int) -> list[str]:
    """A textura de dentro do GLB com mais cores que o console leva vira `cores` cores **sem pontilhado** (a regra 1 do
    REGRAS_DE_TEXTURA.md do Ponto Morto: o build da engine reduziria com o pontilhado, o ruído que a regra proíbe). As
    outras partes do binário andam junto (os bufferViews depois da imagem mudam de lugar)."""
    from PIL import Image
    js, binario = ler_glb(caminho)
    feitas = []
    vistas = sorted(range(len(js.get("bufferViews", []))), key=lambda i: js["bufferViews"][i].get("byteOffset", 0))
    novos = {}
    for img in js.get("images", []):
        if "bufferView" not in img:
            continue
        bv = js["bufferViews"][img["bufferView"]]
        ini = bv.get("byteOffset", 0)
        im = Image.open(io.BytesIO(binario[ini:ini + bv["byteLength"]])).convert("RGB")
        n = len(im.getcolors(maxcolors=1 << 24))
        if n <= cores:
            continue
        q = im.quantize(colors=cores, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")
        buf = io.BytesIO()
        q.save(buf, "PNG", optimize=True)
        novos[img["bufferView"]] = buf.getvalue()
        feitas.append(f"{img.get('name', '?')}: {n} -> {len(q.getcolors(maxcolors=1 << 24))} cores, sem pontilhado")
    if not novos:
        return feitas
    saida = bytearray()
    for i in vistas:
        bv = js["bufferViews"][i]
        ini = bv.get("byteOffset", 0)
        pedaco = novos.get(i, binario[ini:ini + bv["byteLength"]])
        saida += b"\0" * (-len(saida) % 4)
        bv["byteOffset"] = len(saida)
        bv["byteLength"] = len(pedaco)
        saida += pedaco
    js["buffers"][0]["byteLength"] = len(saida)
    gravar_glb(caminho, js, bytes(saida))
    return feitas


def conferir(m: dict, perfil: dict) -> list[dict]:
    lim = perfil.get("limites", {})
    regras = []

    def regra(nome, medido, limite, ok):
        regras.append({"regra": nome, "medido": medido, "limite": limite, "estado": "APROVADO" if ok else "REPROVADO"})

    if "triangulos_max" in lim:
        regra("triângulos", m["triangulos"], lim["triangulos_max"], 0 < m["triangulos"] <= lim["triangulos_max"])
    if "ossos_max" in lim:
        regra("ossos (o skin pela VU1)", m["ossos"], lim["ossos_max"], 0 < m["ossos"] <= lim["ossos_max"])
    if lim.get("clipes"):
        falta = [c for c in lim["clipes"] if c not in m["clipes"]]
        regra("clipes", ", ".join(m["clipes"]) or "nenhum", ", ".join(lim["clipes"]), not falta)
    if "textura_lado_max" in lim:
        if not m["texturas"]:
            regra("textura dentro do GLB", "nenhuma", "1 textura", False)
        for t in m["texturas"]:
            if "erro" in t:
                regra("textura", t["erro"], "PNG dentro do GLB", False)
                continue
            lado_ok = max(t["lado"]) <= lim["textura_lado_max"]
            regra("textura: lado", f'{t["lado"][0]} x {t["lado"][1]}', f'até {lim["textura_lado_max"]}', lado_ok)
            regra("textura: cores", t["cores"], f'até {lim["textura_cores_max"]}', t["cores"] <= lim["textura_cores_max"])
    return regras


PECAS_PS1 = ["Quadril", "Tronco", "Cabeça", "BraçoE", "AntebraçoE", "CoxaE", "CanelaE", "BraçoD", "AntebraçoD", "CoxaD",
             "CanelaD"]


def ler_tim(caminho: Path) -> dict:
    """O cabeçalho de uma TIM com paleta (4 ou 8 bits) e as cores que a imagem usa de fato."""
    d = caminho.read_bytes()
    ident, flag = struct.unpack_from("<II", d, 0)
    if ident != 0x10:
        raise ValueError(f"{caminho} não é uma TIM")
    bits = {0x08: 4, 0x09: 8}.get(flag & 0x0F)
    if bits is None or not flag & 0x08:
        raise ValueError(f"{caminho}: a TIM não é de 4 ou 8 bits com paleta (flag {flag:#x})")
    clut_len = struct.unpack_from("<I", d, 8)[0]
    pos = 8 + clut_len
    tam, _x, _y, unidades, h = struct.unpack_from("<IHHHH", d, pos)
    px = d[pos + 12:pos + tam]
    w = unidades * (4 if bits == 4 else 2)
    usados = set()
    for b in px:
        usados.update((b & 0x0F, b >> 4) if bits == 4 else (b,))
    return {"lado": [w, h], "bits": bits, "cores_usadas": len(usados), "bytes": len(d)}


def medir_ps1(char: Path, tim: Path) -> dict:
    """O que o personagem do PS1 tem de verdade: lido do .ps1char.json e da TIM que saíram, não do script."""
    doc = json.loads(char.read_text(encoding="utf-8"))
    pecas, tris = [], 0
    for o in doc.get("objects", []):
        mi = o.get("mesh", -1)
        if mi is None or mi < 0 or mi >= len(doc.get("meshes", [])):
            continue
        n = len(doc["meshes"][mi].get("triangles", [])) // 4
        tris += n
        if n:
            pecas.append(o.get("name", ""))
    clipes = []
    for o in doc.get("objects", []):
        clipes += [c.get("name", "") for c in o.get("clips", [])]
    m = {"arquivo": str(char), "triangulos": tris, "pecas": pecas, "clipes": clipes}
    m["textura"] = ler_tim(tim) if tim.exists() else {"erro": f"{tim.name} não saiu"}
    return m


def conferir_ps1(m: dict, lim: dict) -> list[dict]:
    regras = []

    def regra(nome, medido, limite, ok):
        regras.append({"regra": nome, "medido": medido, "limite": limite, "estado": "APROVADO" if ok else "REPROVADO"})

    regra("triângulos (o personagem do PS1)", m["triangulos"], lim.get("triangulos_max", 1500),
          0 < m["triangulos"] <= lim.get("triangulos_max", 1500))
    falta = [p for p in PECAS_PS1 if p not in m["pecas"]]
    regra("as 11 peças rígidas", f"{sum(p in m['pecas'] for p in PECAS_PS1)} de 11" + (f" (faltam {', '.join(falta)})" if falta else ""),
          "11", not falta)
    if lim.get("clipes"):
        sem = [c for c in lim["clipes"] if c not in m["clipes"]]
        regra("clipes", ", ".join(m["clipes"]) or "nenhum", ", ".join(lim["clipes"]), not sem)
    t = m["textura"]
    if "erro" in t:
        regra("textura do corpo", t["erro"], "a TIM de 64 ou 128", False)
    else:
        regra("textura: lado", f'{t["lado"][0]} x {t["lado"][1]}', f'{lim.get("textura_lado", 128)}',
              t["lado"] == [lim.get("textura_lado", 128)] * 2)
        regra("textura: bits", t["bits"], f'{lim.get("textura_bits", 8)}', t["bits"] == lim.get("textura_bits", 8))
    return regras


def rodar(cmd: list, log: Path, timeout: int = 3600) -> subprocess.CompletedProcess:
    r = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=timeout)
    with log.open("a", encoding="utf-8") as f:
        f.write(f"$ {' '.join(map(str, cmd))}\n{r.stdout}{r.stderr}\n")
    return r


def compilar_ps2(fonte: Path, perfil_nome: str, perfil: dict, saida: Path, nome: str, alvo: str) -> bool:
    glb = saida / f"{nome}.glb"
    script = RAIZ / perfil["script"]
    args = [str(fonte), str(glb)] + [str(x) for x in perfil.get("args", [])]
    t0 = time.time()
    log = saida / f"{nome}.blender.log"
    log.write_text("", encoding="utf-8")
    r = rodar([BLENDER, "-b", "--factory-startup", "-P", str(script), "--"] + args, log)
    seg = round(time.time() - t0, 1)
    if r.returncode != 0 or not glb.exists():
        print(f"FALHOU: o Blender saiu com {r.returncode}; o registro em {log}", file=sys.stderr)
        return False
    reducao = reduzir_cores(glb, perfil.get("limites", {}).get("textura_cores_max", 256))
    m = medir(glb)
    return escrever_relatorio(saida, nome, alvo if alvo == "ps2" else "ps2 (duplo)", perfil_nome, m, conferir(m, perfil),
                              {"fonte": str(fonte), "segundos_no_blender": seg,
                               "textura reduzida": "; ".join(reducao) or "já cabia"})


def compilar_ps1(fonte: Path, perfil_nome: str, perfil: dict, saida: Path, nome: str, alvo: str) -> bool:
    p1 = perfil.get("ps1")
    if not p1:
        print(f"RECUSADO: o perfil {perfil_nome} não tem o bloco \"ps1\" (o esqueleto base, a altura, os triângulos e a "
              "textura do PS1) em perfis_asset.json", file=sys.stderr)
        return False
    lim = dict(p1.get("limites", {}))
    lim.setdefault("textura_lado", p1.get("lado", 128))
    lim.setdefault("textura_bits", p1.get("bits", 8))
    pasta = saida / f"{nome}_ps1"
    pasta.mkdir(parents=True, exist_ok=True)
    log = pasta / "compilar_ps1.log"
    log.write_text("", encoding="utf-8")
    t0 = time.time()
    assado = pasta / "assado.glb"
    r = rodar([BLENDER, "-b", "--factory-startup", "--python", str(RAIZ / "tools" / "asset3d" / "assar_blender.py"), "--",
               str(fonte), str(assado), str(p1.get("triangulos", 800)), str(p1.get("assar_lado", 256))], log)
    if r.returncode != 0 or not assado.exists():
        print(f"FALHOU: o assado (assar_blender.py) saiu com {r.returncode}; o registro em {log}", file=sys.stderr)
        return False
    textura = p1["textura"]
    cmd = [sys.executable, str(RAIZ / "tools" / "asset3d" / "rig_iterar.py"), str(assado), str(RAIZ / p1["base"]), str(pasta),
           "--nome", nome, "--altura", str(p1["altura"]), "--textura", textura, "--rodadas", str(p1.get("rodadas", 0)),
           "--lado", str(p1.get("lado", 128)), "--bits", str(p1.get("bits", 8))]
    if p1.get("virilha"):
        cmd += ["--virilha", str(p1["virilha"])]
    r = rodar(cmd, log)
    seg = round(time.time() - t0, 1)
    char = pasta / f"{nome.lower()}.ps1char.json"
    if r.returncode != 0 or not char.exists():
        print(f"FALHOU: o rig do PS1 (rig_iterar.py) saiu com {r.returncode}; o registro em {log}", file=sys.stderr)
        return False
    m = medir_ps1(char, pasta / "assets" / "textures" / f"tex_{textura}.tim")
    rod = json.loads((pasta / "rodadas.json").read_text(encoding="utf-8")) if (pasta / "rodadas.json").exists() else {}
    regras = conferir_ps1(m, lim) + avisos_aberturas(rod.get("aberturas_cm", {}))
    return escrever_relatorio(pasta, nome, alvo if alvo == "ps1" else "ps1 (duplo)", perfil_nome, m, regras,
                              {"fonte": str(fonte), "segundos": seg, "fotos das poses": str(pasta / "poses.png")})


def avisos_aberturas(aberturas: dict) -> list[dict]:
    """As aberturas nas juntas (o avaliar_ps1char.py): a pior de cada pose contra o limite que o rig_iterar.py usa na nota
    (a regra das 11 peças aceita uma costura que abre um pouco; o limite não é uma regra aprovada do jogo, então passar
    dele é AVISO, para olhar a folha das poses, e não reprova)."""
    limite = {"parado": 1.0, "andar": 2.5, "correr": 4.0, "mirar": 4.0}
    pior = {}
    for k, v in aberturas.items():
        pose = k.split(":")[0].rstrip("0123456789")
        if v > pior.get(pose, (None, -1.0))[1]:
            pior[pose] = (k, v)
    out = []
    for pose, (k, v) in sorted(pior.items()):
        lim = limite.get(pose, 4.0)
        out.append({"regra": f"abertura nas juntas: {pose}", "medido": f"{v:.1f} cm ({k.split(':', 1)[-1]})",
                    "limite": f"{lim} cm (a nota do rig_iterar)", "estado": "APROVADO" if v <= lim else "AVISO"})
    return out


def escrever_relatorio(saida: Path, nome: str, alvo: str, perfil_nome: str, m: dict, regras: list[dict], extra: dict) -> bool:
    ok = all(r["estado"] != "REPROVADO" for r in regras)  # o AVISO (16/11, AS3) não reprova: pede olhar
    estado = ("APROVADO COM AVISOS" if any(r["estado"] == "AVISO" for r in regras) else "APROVADO") if ok else "REPROVADO"
    rel = {"nome": nome, "alvo": alvo, "perfil": perfil_nome, "estado": estado, "medido": m,
           "regras": regras, **extra}
    (saida / f"{nome}.relatorio.json").write_text(json.dumps(rel, ensure_ascii=False, indent=2), encoding="utf-8")
    linhas = [f"# {nome} ({alvo}, perfil {perfil_nome}): {rel['estado']}", "",
              f"Arquivo: `{m['arquivo']}`", "", "| Regra | Medido | Limite | Estado |", "|---|---|---|---|"]
    linhas += [f"| {r['regra']} | {r['medido']} | {r['limite']} | {r['estado']} |" for r in regras]
    for k, v in extra.items():
        linhas.append(f"\n{k}: {v}")
    (saida / f"{nome}.relatorio.md").write_text("\n".join(linhas) + "\n", encoding="utf-8")
    print(f"RELATORIO {nome}: {rel['estado']}")
    for r in regras:
        print(f"  {r['estado']:9} {r['regra']}: {r['medido']} (limite {r['limite']})")
    return ok


def main() -> int:
    ap = argparse.ArgumentParser(description="O asset 3D do TRELLIS.2 compilado para o console, com o relatório")
    ap.add_argument("fonte", nargs="?", help="a malha do TRELLIS.2 com a cor nos vértices (.glb)")
    ap.add_argument("--alvo", choices=["ps1", "ps2", "duplo"], default="ps2")
    ap.add_argument("--perfil")
    ap.add_argument("--saida", help="a pasta do .glb final e do relatório")
    ap.add_argument("--nome")
    ap.add_argument("--relatorio", help="só confere um .glb pronto")
    ap.add_argument("--perfis", action="store_true")
    a = ap.parse_args()
    perfis = json.loads(PERFIS.read_text(encoding="utf-8"))
    if a.perfis:
        for n, p in perfis.items():
            print(f"{n}: {p.get('descricao', '')}")
        return 0
    if a.relatorio:
        g = Path(a.relatorio)
        perfil = perfis.get(a.perfil or "", {"limites": {}})
        m = medir(g)
        return 0 if escrever_relatorio(g.parent, a.nome or g.stem, a.alvo, a.perfil or "-", m, conferir(m, perfil), {}) else 1
    if not a.fonte or not a.perfil or not a.saida:
        ap.error("a fonte, o --perfil e a --saida são obrigatórios")
    if a.perfil not in perfis:
        ap.error(f"perfil desconhecido: {a.perfil} (veja --perfis)")
    perfil = perfis[a.perfil]
    fonte = Path(a.fonte).resolve()
    saida = Path(a.saida).resolve()
    saida.mkdir(parents=True, exist_ok=True)
    nome = a.nome or a.perfil
    ok = True
    if a.alvo in ("ps2", "duplo"):
        ok = compilar_ps2(fonte, a.perfil, perfil, saida, nome, a.alvo) and ok
    if a.alvo in ("ps1", "duplo"):
        ok = compilar_ps1(fonte, a.perfil, perfil, saida, nome, a.alvo) and ok
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
