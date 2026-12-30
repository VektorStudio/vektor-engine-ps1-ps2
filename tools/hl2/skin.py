"""HL6: a malha de um NPC presa no esqueleto e posada por uma animação, com as regras da VU1 da engine do PS2.

É a mesma conta que a engine faz no console, feita no PC para conferir antes:
  - o vértice no espaço do modelo (o .vvd) vai para o espaço de cada osso pela matriz pose-para-osso do .mdl e volta
    para o mundo pela matriz do osso na pose da animação: v' = soma(peso x Mundo_osso x PoseParaOsso_osso x v);
  - os ossos que a regra junta (os dedos) passam para o osso que fica (a mão), com a matriz dele;
  - no máximo 2 ossos por vértice (o limite da VU1): o peso menor sai e os outros dois são renormalizados.
A malha é a do LOD pedido do modelo 0 de cada parte (o mesmo do mdl.malha_com_materiais); a animação vem do
<modelo>_animations (tools/hl2/animacao.py), com o mesmo esqueleto (os nomes dos ossos conferidos um a um).

Uso: python tools/hl2/skin.py <modelo> <arquivo de animações> <animação> [quadro ...]
Saída: 03_CONVERTIDO/modelos/<modelo>/<animação>_q<quadro>.obj (Y para cima, metros, a frente anti-horária)
"""
from __future__ import annotations

import json
import struct
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import animacao, config, eixos, mapa, mdl


def _mul(a, b):
    """3x4 x 3x4 (a última linha 0 0 0 1 implícita)."""
    return tuple(tuple(sum(a[i][k] * b[k][j] for k in range(3)) + (a[i][3] if j == 3 else 0.0) for j in range(4)) for i in range(3))


def matrizes_do_mundo(ossos: list[mdl.Osso], pose: list[tuple]) -> list[tuple]:
    saida = []
    for o, (t, q) in zip(ossos, pose):
        r = mdl._mat_quat(q)
        local = tuple((r[i][0], r[i][1], r[i][2], t[i]) for i in range(3))
        saida.append(local if o.pai < 0 else _mul(saida[o.pai], local))
    return saida


def posar(modelo: str, arq_anim: str, nome_anim: str, quadro: int, lod: int = 0, juntar: list[str] | None = None,
          max_ossos: int = 2, deslocar: dict[int, tuple] | None = None) -> dict:
    """deslocar: {vértice do .vvd: (dx, dy, dz)} somado antes de posar (o piscar das pálpebras, tools/hl2/olhos.py).
    Devolve também "ids" (os vértices do .vvd de cada triângulo, por textura) e "mundo" (a matriz de cada osso)."""
    pasta = config.ARQUIVOS / "zip0_xbox" / "models"
    m = mdl.ler_mdl((pasta / f"{modelo}.mdl").read_bytes())
    ossos_malha = mdl.ler_ossos((pasta / f"{modelo}.mdl").read_bytes())
    vvd_bytes = (pasta / f"{modelo}.vvd").read_bytes()
    vvd = mdl.Vvd.ler(vvd_bytes)
    _, malhas = mdl.ler_vtx((pasta / f"{modelo}.xbox.vtx").read_bytes())
    am, aa, ossos_anim, anims = animacao.carregar(arq_anim)
    anim = next(x for x in anims if x.nome == nome_anim)
    pose_anim = animacao.pose(am, aa, anim, quadro, ossos_anim)
    # (21/11) a animação vale pelo nome do osso, como o $includemodel do Source: a Alyx e o Kleiner usam as do
    # female_shared e do male_shared, com esqueletos parecidos mas não iguais. O osso que a animação não tem fica na
    # pose de descanso do próprio modelo.
    por_nome = {o.nome: k for k, o in enumerate(ossos_anim)}
    casados = sum(1 for o in ossos_malha if o.nome in por_nome)
    if casados < len(ossos_malha) // 2:
        raise ValueError(f"{modelo} e {arq_anim}: só {casados} de {len(ossos_malha)} ossos com o mesmo nome")
    pose_modelo = [pose_anim[por_nome[o.nome]] if o.nome in por_nome else (o.posicao, o.quaternion) for o in ossos_malha]
    mundo = matrizes_do_mundo(ossos_malha, pose_modelo)
    fica = mdl.juntar_ossos(ossos_malha, juntar or [])
    p2o = [tuple(tuple(o.pose_para_osso[i * 4:i * 4 + 4]) for i in range(3)) for o in ossos_malha]
    # a matriz de cada osso que fica: mundo x pose-para-osso (do osso que fica, já que o juntado segue a mão)
    pele = [_mul(mundo[k], p2o[k]) for k in range(len(ossos_malha))]
    ini = struct.unpack_from("<i", vvd_bytes, 56)[0]
    ordem = vvd.ordem_do_lod(lod)
    cortados = 0

    def vertice(v: int):
        nonlocal cortados
        o = ini + v * mdl.TAM_VERTICE_VVD
        pesos = struct.unpack_from("<3f", vvd_bytes, o)
        idx = struct.unpack_from("<3B", vvd_bytes, o + 12)
        nb = vvd_bytes[o + 15]
        juntos: dict[int, float] = {}
        for i in range(nb):
            if pesos[i] > 0:
                juntos[fica[idx[i]]] = juntos.get(fica[idx[i]], 0.0) + pesos[i]
        par = sorted(juntos.items(), key=lambda kv: -kv[1])
        if len(par) > max_ossos:
            cortados += 1
            par = par[:max_ossos]
        soma = sum(w for _, w in par) or 1.0
        p = vvd.posicoes[v]
        if deslocar and v in deslocar:
            p = tuple(p[i] + deslocar[v][i] for i in range(3))
        r = [0.0, 0.0, 0.0]
        for b, w in par:
            mtx = pele[b]
            for i in range(3):
                r[i] += w / soma * (mtx[i][0] * p[0] + mtx[i][1] * p[1] + mtx[i][2] * p[2] + mtx[i][3])
        return tuple(r)

    tris, ids = {}, {}
    for mm_vtx in malhas:
        if mm_vtx.lod != lod or mm_vtx.modelo != 0 or not m.partes[mm_vtx.parte]:
            continue
        mod = m.partes[mm_vtx.parte][0]
        mm = mod.malhas[mm_vtx.malha]
        tex = m.texturas[m.peles[0][mm.material]]
        lista = tris.setdefault(tex, [])
        lista_ids = ids.setdefault(tex, [])
        for tri in mm_vtx.triangulos:
            vs = [ordem[mod.base + mm.deslocamento + i] for i in tri]
            lista.append([(vertice(v), vvd.uvs[v]) for v in vs])
            lista_ids.append(vs)
    return {"tris": tris, "ids": ids, "mundo": mundo, "ossos": ossos_malha, "vertices_cortados_para_2_ossos": cortados}


_MATERIAIS = None


def _textura_do_modelo(modelo: str, textura: str) -> str | None:
    """O PNG da textura de um material do modelo (o mesmo caminho dos props: o VMT pela pasta do .mdl, a textura de
    base convertida do .xtf). None quando não acha."""
    global _MATERIAIS
    from tools.hl2 import props
    from tools.hl2.texturas import Materiais, xtf_para_png
    if _MATERIAIS is None:
        _MATERIAIS = Materiais(None)
    m = mdl.ler_mdl((config.ARQUIVOS / "zip0_xbox" / "models" / f"{modelo}.mdl").read_bytes())
    material = props._material(_MATERIAIS, m, textura)
    if material is None:
        return None
    base, _shader = _MATERIAIS.textura_de_base(material)
    if not base:
        return None
    xtf = _MATERIAIS.achar(f"materials/{base}.xtf") or _MATERIAIS.achar(f"materials/{base}.vtf")
    if not xtf:
        return None
    destino = config.CONVERTIDO / "texturas" / f"{base}.png"
    if not destino.exists():
        xtf_para_png(xtf, destino)
    return destino.as_posix()


def exportar(modelo: str, arq_anim: str, nome_anim: str, quadros: list[int]) -> list[Path]:
    par = json.loads(mapa.PARAMETROS.read_text(encoding="utf-8"))["animacao_npc"]
    saida = []
    for q in quadros:
        r = posar(modelo, arq_anim, nome_anim, q, 0, par.get("juntar_ossos", []), par.get("ossos_por_vertice", 2))
        base = f"{nome_anim.lstrip('@')}_q{q}"
        linhas = [f"# {modelo} posado por {nome_anim} quadro {q} (tools/hl2/skin.py): Y para cima, metros",
                  f"mtllib {base}.mtl"]
        nv = 0
        mtl = []
        for tex, tris in r["tris"].items():
            png = _textura_do_modelo(modelo, tex)
            nome_mtl = tex.replace("/", "__")
            mtl += [f"newmtl {nome_mtl}"] + ([f"map_Kd {png}"] if png else []) + [""]
            linhas += [f"g {tex}", f"usemtl {nome_mtl}"]
            for tri in tris:
                for p, (u, v) in tri:
                    x, y, z = eixos.ponto(*p)
                    linhas += [f"v {x:.4f} {y:.4f} {z:.4f}", f"vt {u:.5f} {1 - v:.5f}"]
                # a frente do Source é horária: a ordem invertida para o OBJ
                linhas.append(f"f {nv + 1}/{nv + 1} {nv + 3}/{nv + 3} {nv + 2}/{nv + 2}")
                nv += 3
        destino = config.CONVERTIDO / "modelos" / modelo / f"{base}.obj"
        destino.parent.mkdir(parents=True, exist_ok=True)
        destino.write_text("\n".join(linhas) + "\n", encoding="utf-8")
        destino.with_suffix(".mtl").write_text("\n".join(mtl) + "\n", encoding="utf-8")
        saida.append(destino)
    return saida


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 4:
        print(__doc__)
        return 2
    for p in exportar(argv[1], argv[2], argv[3], [int(q) for q in argv[4:]] or [0]):
        print(p)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
