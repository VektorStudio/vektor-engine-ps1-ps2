"""A esteira do porte (22/11/2026, pedido do usuário pela sessão da engine): um mapa inteiro do BSP vira as salas do jogo
de teste do PS2, num comando só, sem ajuste à mão por área.

1. Cada área do BSP (menos as de `esteira.excluir_areas` do hl2_parametros.json) sai pelo mapa.py e pelo props.py, com
   a luz.
2. Cada área vira uma ou mais salas pelo objetos_ps2.py (--sala, --lote-pronto, --celula), dentro do orçamento da sala
   (`esteira.orcamento_triangulos`, 9.000; a engine aceita 30.000 vértices somados por sala). A área que passa dele é
   reduzida nesta ordem, com tudo anotado no relatório:
   (a) cortada em faixas no chão (até `max_pecas`), com portas entre as faixas e uma beirada de cada vizinha dentro de
       cada faixa (`beirada_m`), para não se ver o vazio na emenda;
   (b) com a malha mais simples que o próprio jogo tem: o LOD menor de cada prop (o .xbox.vtx) e menos cortes de luz no
       mapa (o limite de tons mais alto), nos níveis de `esteira.niveis`;
   (c) só por último, o que ainda passa fica de fora: os pedaços de prop mais longe do meio da faixa primeiro.
   O limite total de objetos do jogo (`esteira.objetos_max`, o "modelosMax" da engine, somado em todas as salas) vem
   depois: passou, saem os objetos de menos triângulos (os detalhes), também anotados.
3. As portas: as de cada func_areaportal (a caixa do pincel e a chegada do outro lado, na área de lá) e as das faixas;
   o jogo.lua ganha, entre as marcas "-- ESTEIRA INICIO" e "-- ESTEIRA FIM", as tabelas dos objetos, as portas, o
   entrar_sala, o começo e o PERCURSO (o resto do script fica como está).
4. O relatório do mapa (03_CONVERTIDO/salas/<mapa>/relatorio_esteira.json): as salas, os triângulos, os objetos, as
   texturas, a memória estimada, o que foi reduzido e o que ficou de fora.

Cada regra nova que aparecer na conversão entra aqui com um teste (tools/hl2/testes, TesteEsteira).

Uso: python tools/hl2/esteira.py <mapa> <projeto> [--areas 1,2,10] [--comeco x,y,z,yaw] [--celula 0]
"""
from __future__ import annotations

import argparse
import json
import math
import re
import struct
import sys
from collections import defaultdict
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config, eixos, objetos_ps2

MARCA_INICIO, MARCA_FIM = "-- ESTEIRA INICIO", "-- ESTEIRA FIM"
POL = 0.0254


def parametros() -> dict:
    return json.loads(Path(__file__).with_name("hl2_parametros.json").read_text(encoding="utf-8"))["esteira"]


# ----------------------------------------------------------------- a geometria de uma área num nível de redução
class Tri:
    __slots__ = ("material", "pontos", "uvs", "cores", "cx", "cz")

    def __init__(self, material, pontos, uvs, cores):
        self.material, self.pontos, self.uvs, self.cores = material, pontos, uvs, cores
        self.cx = sum(p[0] for p in pontos) / 3.0
        self.cz = sum(p[2] for p in pontos) / 3.0


def ler_area(pasta: Path) -> tuple[list[Tri], dict[str, dict]]:
    """Os triângulos do mapa.obj e do props.obj de uma pasta de área, com o material e o MTL de cada um."""
    tris, mtls = [], {}
    for arq in ("mapa.obj", "props.obj"):
        if not (pasta / arq).exists():
            continue
        vs, vts, faces, mtl = objetos_ps2.ler_obj(pasta / arq)
        for material, lista in faces.items():
            chave = f"{arq[:-4]}__{material}"
            mtls[chave] = mtl.get(material, {})
            for tri in lista:
                tris.append(Tri(chave, [vs[v][:3] for v, _ in tri],
                                [vts[t] if t >= 0 else (0.0, 0.0) for _, t in tri], [vs[v][3:6] for v, _ in tri]))
    return tris, mtls


def exportar_nivel(mapa: str, area: int, nivel: dict) -> Path:
    """A pasta da área no nível pedido (feita uma vez: o mapa.py e o props.py gravam e a esteira só relê)."""
    from tools.hl2 import mapa as mod_mapa, props
    sufixo = "" if nivel["nome"] == "normal" else f"_{nivel['nome']}"
    pasta = config.CONVERTIDO / "mapas" / mapa / f"area_{area}{sufixo}"
    if not (pasta / "relatorio.json").exists():
        mod_mapa.exportar(mapa, {area}, sufixo=sufixo, erro_luz=nivel.get("erro_luz"))
    if not (pasta / "props_relatorio.json").exists():
        props.exportar(mapa, {area}, sufixo=sufixo, lod=nivel.get("lod", 0))
    return pasta


# ----------------------------------------------------------------- o corte em faixas
def eixo_maior(tris: list[Tri]) -> int:
    """0 = X, 2 = Z: o lado mais comprido da área no chão."""
    xs = [t.cx for t in tris]
    zs = [t.cz for t in tris]
    return 0 if (max(xs) - min(xs)) >= (max(zs) - min(zs)) else 2


def limites_das_faixas(tris: list[Tri], n: int, eixo: int) -> list[float]:
    """As n - 1 linhas de corte, pelos quantis dos centros (as faixas com o mesmo número de triângulos)."""
    vals = sorted(t.cx if eixo == 0 else t.cz for t in tris)
    return [vals[len(vals) * k // n] for k in range(1, n)]


def faixa_do_ponto(valor: float, limites: list[float]) -> int:
    return sum(1 for l in limites if valor >= l)


def afastar_limites(limites: list[float], evitar: list[float], distancia: float) -> list[float]:
    """As linhas de corte a pelo menos `distancia` dos pontos de `evitar` (a 01, 22/11: o começo do jogador ficava a
    2 m da linha e, olhando para trás, só se via o vazio da outra faixa). A linha perto pula para o lado mais perto."""
    saida = []
    for l in limites:
        for v in evitar:
            if abs(l - v) < distancia:
                l = v - distancia if l < v else v + distancia
        saida.append(l)
    return sorted(saida)


def cortar(tris: list[Tri], n: int, eixo: int, beirada: float, orcamento: int,
           evitar: list[float] = (), distancia_evitar: float = 8.0) -> tuple[list[list[Tri]], list[float]]:
    """As n faixas e as linhas de corte. Cada faixa leva os seus triângulos e, enquanto couber no orçamento, os das
    vizinhas até `beirada` metros da linha (do mais perto ao mais longe). evitar: os pontos (no eixo do corte) longe
    dos quais as linhas ficam (o começo do jogador)."""
    if n <= 1:
        return [list(tris)], []
    limites = afastar_limites(limites_das_faixas(tris, n, eixo), list(evitar), distancia_evitar)
    faixas: list[list[Tri]] = [[] for _ in range(n)]
    for t in tris:
        # o triângulo vai em todas as faixas que ele cobre (a 01, 22/11: o piso grande do pátio ia só para a faixa do
        # centro dele e sumia na frente da câmera na faixa vizinha)
        vals = [p[eixo] for p in t.pontos]
        for k in range(faixa_do_ponto(min(vals), limites), faixa_do_ponto(max(vals), limites) + 1):
            faixas[k].append(t)
    saida = []
    for i, propria in enumerate(faixas):
        extra = []
        lo = limites[i - 1] if i > 0 else -math.inf
        hi = limites[i] if i < n - 1 else math.inf
        ja = {id(t) for t in propria}
        for t in tris:
            if id(t) in ja:
                continue
            v = t.cx if eixo == 0 else t.cz
            d = lo - v if v < lo else (v - hi if v >= hi else None)
            if d is not None and d <= beirada:
                extra.append((d, t))
        extra.sort(key=lambda e: e[0])
        livre = orcamento - len(propria)
        saida.append(propria + [t for _, t in extra[:max(0, livre)]])
    return saida, limites


def cortar_excesso(tris: list[Tri], orcamento: int, centro: tuple[float, float]) -> tuple[list[Tri], list[dict]]:
    """A redução (c): passou do orçamento, saem os pedaços de prop (por material) mais longe do meio, depois os do
    mapa; cada um anotado."""
    if len(tris) <= orcamento:
        return tris, []
    grupos: dict[str, list[Tri]] = defaultdict(list)
    for t in tris:
        grupos[t.material].append(t)

    def dist(m):
        g = grupos[m]
        return min(math.hypot(t.cx - centro[0], t.cz - centro[1]) for t in g)
    ordem = sorted(grupos, key=lambda m: (not m.startswith("props__"), -dist(m)))
    fora, total, tirados = [], len(tris), []
    for m in ordem:
        if total <= orcamento:
            break
        total -= len(grupos[m])
        tirados.append(m)
    # tirar o material inteiro passa do ponto: os que ainda cabem voltam, do mais perto ao mais longe (a 01, 22/11: a
    # faixa do começo ficava com 6.376 de 9.000 e sem o relógio)
    for m in sorted(tirados, key=dist):
        if total + len(grupos[m]) <= orcamento:
            total += len(grupos[m])
        else:
            fora.append({"material": m, "triangulos": len(grupos[m]), "a_m": round(dist(m), 1), "motivo": "orcamento da sala"})
            del grupos[m]
    return [t for g in grupos.values() for t in g], fora


def escolher_objetos_que_saem(salas: list[dict], quantos: int) -> dict[tuple[str, str], int]:
    """O limite de objetos do jogo: saem `quantos` objetos (sala, material), os de menos triângulos antes e, no empate,
    o pedaço de prop antes do mapa; nunca o último objeto de uma sala (a 01, 22/11: a sala a4 tem um objeto só e
    ficava vazia). Pôr todos os props antes de qualquer mapa tirava os 125 mil triângulos de props da 01."""
    grupos, restantes = [], {}
    for s in salas:
        cont: dict[str, int] = defaultdict(int)
        for t in s["tris"]:
            cont[t.material] += 1
        restantes[s["nome"]] = len(cont)
        grupos += [(n, not m.startswith("props__"), s["nome"], m) for m, n in cont.items()]
    grupos.sort()
    sair: dict[tuple[str, str], int] = {}
    for n, _mapa, nome, m in grupos:
        if len(sair) >= quantos:
            break
        if restantes[nome] <= 1:
            continue
        sair[(nome, m)] = n
        restantes[nome] -= 1
    return sair


def planejar(tris_por_nivel, orcamento: int, max_pecas: int) -> dict:
    """O plano da área: o nível e o número de faixas. tris_por_nivel(i) dá a contagem do nível i (feito só quando
    preciso). Primeiro (a) faixas no nível normal; não bastando, (b) os níveis mais simples; no fim, (c) o corte."""
    t0 = tris_por_nivel(0)
    if t0 <= orcamento:
        return {"nivel": 0, "faixas": 1, "reducao": []}
    n = math.ceil(t0 / orcamento)
    if n <= max_pecas:
        return {"nivel": 0, "faixas": n, "reducao": ["a"]}
    i = 1
    while True:
        try:
            t = tris_por_nivel(i)
        except IndexError:
            return {"nivel": i - 1, "faixas": max_pecas, "reducao": ["a", "b", "c"]}
        n = math.ceil(t / orcamento)
        if n <= max_pecas:
            return {"nivel": i, "faixas": n, "reducao": ["a", "b"] if n > 1 else ["b"]}
        i += 1


# ----------------------------------------------------------------- as portas dos func_areaportal
CLIP_PORTAL_VERTS = 41


def portais(bsp) -> list[dict]:
    """Cada portal entre áreas, de um lado: a caixa do polígono do portal (Source, polegadas), o plano e as duas áreas.
    Medido na d1_trainstation_01 (22/11): o lump 20 tem 8 bytes por área (o número de portais e o primeiro); o lump 21,
    12 bytes por portal (a chave, a outra área, o primeiro vértice, os vértices, o plano); os vértices ficam no lump 41
    (o "clip portal verts" do v19: 80 vértices, 4 por portal). No Xbox o func_areaportal vem sem o "model" (o pincel
    saiu do mapa), então a caixa sai do polígono, não da entidade."""
    a = bsp.lump(20)
    p = bsp.lump(21)
    v = bsp.lump(CLIP_PORTAL_VERTS)
    verts = [struct.unpack_from("<3f", v, k * 12) for k in range(len(v) // 12)]
    planos = bsp.planos()
    saida = []
    for area in range(len(a) // 8):
        n, primeiro = struct.unpack_from("<ii", a, area * 8)
        for k in range(primeiro, primeiro + n):
            chave, outra, v0, nv, plano = struct.unpack_from("<HHHHi", p, k * 12)
            if not chave or nv < 3 or v0 + nv > len(verts):
                continue
            pts = verts[v0:v0 + nv]
            saida.append({"chave": chave, "de": area, "para": outra, "normal": planos[plano][:3],
                          "min": [min(q[i] for q in pts) for i in range(3)], "max": [max(q[i] for q in pts) for i in range(3)]})
    return saida


def para_porte(p) -> tuple[float, float, float]:
    return eixos.ponto(*p)


def chegada_do_portal(bsp, portal: dict, folhas) -> tuple[list[float], float] | None:
    """O ponto do outro lado (na área "para"), a 1,2 m do meio da caixa pelo lado fino, no chão da porta (Source), e o
    yaw da engine olhando para dentro da área nova. None quando nenhum dos dois lados cai na área."""
    mn, mx = portal["min"], portal["max"]
    meio = [(mn[i] + mx[i]) / 2 for i in range(3)]
    n = portal.get("normal") or (1.0, 0.0, 0.0)
    h = math.hypot(n[0], n[1]) or 1.0
    d = (n[0] / h, n[1] / h)  # pelo chão: o portal pode ser inclinado, a chegada não
    passo = 1.2 / POL
    for sinal in (1, -1):
        q = [meio[0] + sinal * d[0] * passo, meio[1] + sinal * d[1] * passo, mn[2] + 16]  # 16 pol acima do pé da porta
        if folhas[bsp.folha_do_ponto(tuple(q))]["area"] == portal["para"]:
            q[2] = mn[2]
            dx, _dy, dz = eixos.direcao(sinal * d[0], sinal * d[1], 0.0)
            return q, math.atan2(-dx, -dz)
    return None


def caixa_da_porta(portal: dict, folga_m: float = 0.3) -> tuple[list[float], list[float]]:
    """A caixa no espaço do porte, com o lado fino aberto até `folga_m` para cada lado (o jogador encosta e troca)."""
    cantos = [para_porte((x, y, z)) for x in (portal["min"][0], portal["max"][0]) for y in (portal["min"][1], portal["max"][1])
              for z in (portal["min"][2], portal["max"][2])]
    mn = [min(c[i] for c in cantos) for i in range(3)]
    mx = [max(c[i] for c in cantos) for i in range(3)]
    fino = min((0, 2), key=lambda i: mx[i] - mn[i])
    meio = (mn[fino] + mx[fino]) / 2
    mn[fino], mx[fino] = meio - folga_m, meio + folga_m
    return mn, mx


def altura_do_chao(tris: list[Tri], x: float, z: float, acima: float) -> float | None:
    """A altura do chão (porte, Y) no ponto: o triângulo virado para cima mais alto abaixo de `acima`."""
    melhor = None
    for t in tris:
        (x0, y0, z0), (x1, y1, z1), (x2, y2, z2) = t.pontos
        den = (z1 - z2) * (x0 - x2) + (x2 - x1) * (z0 - z2)
        if abs(den) < 1e-9:
            continue
        a = ((z1 - z2) * (x - x2) + (x2 - x1) * (z - z2)) / den
        b = ((z2 - z0) * (x - x2) + (x0 - x2) * (z - z2)) / den
        c = 1 - a - b
        if min(a, b, c) < 0:
            continue
        ny = (x1 - x0) * (z2 - z0) - (z1 - z0) * (x2 - x0)
        if ny > 0:  # a face de baixo (no OBJ do porte a frente é anti-horária vista de cima: ny < 0 olha para cima)
            continue
        y = a * y0 + b * y1 + c * y2
        if y <= acima and (melhor is None or y > melhor):
            melhor = y
    return melhor


# ----------------------------------------------------------------- a colisão da sala (o HE9 mínimo, 22/11)
# O formato combinado com a sessão da engine: <projeto>/disco/COL/<SALA>.BIN (nome 8.3; o Lua pede "COL/<SALA>.BIN"),
# little-endian: "COL1", o u32 do número de
# caixas e dois u32 zerados; depois cada caixa em 24 bytes (min[3] e max[3] em f32, metros, Y para cima, o espaço dos
# objetos do mapa). Entram os sólidos do mundo e das entidades que não se mexem, só pela caixa; até 2.048 por sala.
CLASSES_QUE_MEXEM = ("func_door", "func_tracktrain", "func_train", "func_movelinear", "func_rotating", "func_physbox",
                     "func_breakable", "func_button", "func_platrot", "func_pushable", "func_water_analog")
COL_MAX = 2048


def colisao_bin(caixas: list[tuple[list[float], list[float]]]) -> bytes:
    if len(caixas) > COL_MAX:
        raise ValueError(f"{len(caixas)} caixas na sala (o máximo combinado é {COL_MAX})")
    d = bytearray(b"COL1" + struct.pack("<III", len(caixas), 0, 0))
    for mn, mx in caixas:
        d += struct.pack("<6f", *mn, *mx)
    return bytes(d)


def caixas_da_area(bsp, mapa: str, area: int) -> list[tuple[list[float], list[float]]]:
    """As caixas dos sólidos da área (o colisao.py), do mundo e das entidades paradas."""
    from tools.hl2 import colisao
    arq = config.CONVERTIDO / "mapas" / mapa / f"colisao_{area}.json"
    if not arq.exists():
        colisao.exportar(mapa, {area})
    solidos = json.loads(arq.read_text(encoding="utf-8"))["solidos"]
    classe = {}
    for e in bsp.entidades_lista():
        if e.get("model", "").startswith("*"):
            classe[e.get("targetname") or e.get("classname")] = e.get("classname", "")
    saida = []
    for s in solidos:
        if s["dono"] != "mundo" and classe.get(s["dono"], "").startswith(CLASSES_QUE_MEXEM):
            continue
        saida.append((s["caixa_m"]["min"], s["caixa_m"]["max"]))
    return saida


def caixas_da_faixa(caixas, eixo: int, lo: float, hi: float, beirada: float):
    """As caixas que tocam a faixa (com a beirada, a mesma da geometria)."""
    return [(mn, mx) for mn, mx in caixas if mx[eixo] >= lo - beirada and mn[eixo] <= hi + beirada]


def piso_dominante(tris: list[Tri]) -> float | None:
    """A altura (porte, Y) do piso que mais cobre a área: a mediana pesada pela área das faces viradas para cima."""
    pesos = []
    for t in tris:
        (x0, y0, z0), (x1, y1, z1), (x2, y2, z2) = t.pontos
        ny = (x1 - x0) * (z2 - z0) - (z1 - z0) * (x2 - x0)
        if ny >= 0:
            continue
        area = abs(ny) / 2
        pesos.append(((y0 + y1 + y2) / 3, area))
    if not pesos:
        return None
    pesos.sort()
    meta, soma = sum(a for _, a in pesos) / 2, 0.0
    for y, a in pesos:
        soma += a
        if soma >= meta:
            return y
    return pesos[-1][0]


# ----------------------------------------------------------------- o jogo.lua
def bloco_lua(salas: list[dict], comeco: dict) -> str:
    linhas = [MARCA_INICIO, "-- gerado pelo tools/hl2/esteira.py: não editar à mão entre as marcas (a esteira regrava)", ""]
    for s in salas:
        linhas.append(objetos_ps2.tabela_lua(s["resumo"], s["variavel"]).rstrip())
    linhas.append("")
    linhas.append("PORTAS_ESTEIRA = {")
    for s in salas:
        linhas.append(f'  ["{s["nome"]}"] = {{')
        for p in s["portas"]:
            mn, mx, (cx, cy, cz), yaw = p["min"], p["max"], p["chegada"], p["yaw"]
            linhas.append(f'    {{ {mn[0]:.2f}, {mn[1]:.2f}, {mn[2]:.2f}, {mx[0]:.2f}, {mx[1]:.2f}, {mx[2]:.2f}, '
                          f'"{p["destino"]}", {cx:.2f}, {cy:.2f}, {cz:.2f}, {yaw:.2f} }},')
        linhas.append("  },")
    linhas.append("}")
    linhas.append("")
    linhas.append("OBJETOS_ESTEIRA = {")
    for s in salas:
        linhas.append(f'  ["{s["nome"]}"] = {s["variavel"]},')
    linhas.append("}")
    linhas.append("")
    linhas.append("COLISAO_ESTEIRA = {")
    for s in salas:
        if s.get("colisao"):
            linhas.append(f'  ["{s["nome"]}"] = "{s["colisao"]}",')
    linhas.append("}")
    linhas.append("")
    linhas.append("PERCURSO = {")
    for s in salas:
        x, y, z = s["ponto_percurso"]
        linhas.append(f'  {{ sala = "{s["nome"]}", x0 = {x - 2:.2f}, x1 = {x + 2:.2f}, z0 = {z - 2:.2f}, z1 = {z + 2:.2f}, '
                      f'passo = 2, y = {y:.2f} }},')
    linhas.append("}")
    linhas += ["", "function novo_jogo()", "  ps2.fps_mostrar(true)",
               f'  ps2.ir_para("{comeco["sala"]}", {comeco["x"]:.3f}, {comeco["y"]:.3f}, {comeco["z"]:.3f}, {comeco["yaw"]:.2f})',
               "end", "", "function iniciar()", "  novo_jogo()", "end", "",
               "function entrar_sala(nome)",
               "  for _, n in ipairs(OBJETOS_ESTEIRA[nome] or {}) do",
               "    ps2.objeto(n, 0, 0, 0, 0, 1, false)",
               "  end",
               "  for _, p in ipairs(PORTAS_ESTEIRA[nome] or {}) do",
               "    ps2.porta(p[1], p[2], p[3], p[4], p[5], p[6], p[7], p[8], p[9], p[10], p[11])",
               "  end",
               "  -- a colisão da sala (COL1, o HE9 mínimo): só quando a engine já tem o ps2.colisao",
               "  if ps2.colisao and COLISAO_ESTEIRA[nome] then",
               "    ps2.colisao(COLISAO_ESTEIRA[nome])",
               "  end",
               "end", MARCA_FIM]
    return "\n".join(linhas) + "\n"


def gravar_lua(caminho: Path, bloco: str) -> None:
    """Troca o que está entre as marcas; sem as marcas, põe o bloco no fim (o Lua usa a última definição)."""
    texto = caminho.read_text(encoding="utf-8") if caminho.exists() else ""
    if MARCA_INICIO in texto and MARCA_FIM in texto:
        a = texto.index(MARCA_INICIO)
        b = texto.index(MARCA_FIM) + len(MARCA_FIM)
        texto = texto[:a] + bloco.rstrip("\n") + texto[b:]
    else:
        texto = texto.rstrip("\n") + ("\n\n" if texto else "") + bloco
    caminho.parent.mkdir(parents=True, exist_ok=True)
    caminho.write_text(texto, encoding="utf-8")


def gravar_cena(pasta: Path, tris: list[Tri], mtls: dict[str, dict]) -> None:
    """A pasta de cena da sala (um mapa.obj com o mapa e os props, como o objetos_ps2.py lê)."""
    pasta.mkdir(parents=True, exist_ok=True)
    linhas = ["# sala da esteira (tools/hl2/esteira.py): Y para cima, metros", "mtllib mapa.mtl"]
    mtl = []
    por: dict[str, list[Tri]] = defaultdict(list)
    for t in tris:
        por[t.material].append(t)
    nv = nt = 0
    for mat, lista in sorted(por.items()):
        nome = mat.split("__", 1)[1] if mat.startswith("mapa__") else mat
        mtl.append(f"newmtl {nome}")
        for k, v in mtls.get(mat, {}).items():
            mtl.append(f"{k} {v}")
        mtl.append("")
        linhas.append(f"usemtl {nome}")
        for t in lista:
            for (x, y, z), (r, g, b) in zip(t.pontos, t.cores):
                linhas.append(f"v {x:.4f} {y:.4f} {z:.4f} {r:.4f} {g:.4f} {b:.4f}")
            for u, v in t.uvs:
                linhas.append(f"vt {u:.5f} {v:.5f}")
            linhas.append(f"f {nv + 1}/{nt + 1} {nv + 2}/{nt + 2} {nv + 3}/{nt + 3}")
            nv += 3
            nt += 3
    (pasta / "mapa.obj").write_text("\n".join(linhas) + "\n", encoding="utf-8")
    (pasta / "mapa.mtl").write_text("\n".join(mtl) + "\n", encoding="utf-8")
    p = pasta / "props.obj"
    if p.exists():
        p.unlink()


def memoria_kb(resumo: dict) -> float:
    """A memória estimada da sala: a textura em 4 bits (lado² / 2 + a paleta de 64 bytes) e 96 bytes por triângulo (os
    3 vértices com a posição, a UV e a cor no lote pronto). Estimativa (medido=false): o tamanho real do lote "LOTC" sai
    no pacote da engine."""
    tex = sum((o["textura_px"] ** 2) / 2 + 64 for o in resumo["objetos"] if o["textura_px"])
    return round((tex + resumo["triangulos"] * 96) / 1024, 1)


# ----------------------------------------------------------------- o mapa inteiro
def converter(mapa: str, projeto: Path, areas: list[int] | None = None, comeco: tuple | None = None,
              celula: float | None = None) -> dict:
    from tools.hl2 import porte
    from tools.hl2.bsp import Bsp
    par = parametros()
    orc, max_pecas, beirada = par["orcamento_triangulos"], par["max_pecas"], par["beirada_m"]
    celula = par["celula_m"] if celula is None else celula
    niveis = par["niveis"]
    bsp = Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / f"{mapa}.bsp")
    folhas = bsp.folhas()
    excluir = set(par.get("excluir_areas", {}).get(mapa, []))
    areas = sorted(areas or (a for a in porte.todas_as_areas(mapa) if a not in excluir))
    # a área sem nenhum portal não se alcança (a 01, 22/11: as áreas 1 e 4, espaços fechados): fica de fora, anotada,
    # a não ser que o jogador comece nela; os objetos dela iam contar no limite do jogo
    com_portal = {p["de"] for p in portais(bsp)}
    if comeco is not None:
        x, y, z = comeco[:3]
        com_portal.add(folhas[bsp.folha_do_ponto((x / POL, -z / POL, y / POL + 16))]["area"])
    sem_portal = [a for a in areas if a not in com_portal]
    areas = [a for a in areas if a in com_portal]
    relatorio = {"mapa": mapa, "orcamento_triangulos": orc, "objetos_max": par["objetos_max"], "areas": areas,
                 "excluidas": sorted(excluir), "sem_portal": sem_portal, "salas": [], "fora": [], "avisos": []}

    # 1 e 2: o plano de cada área e as faixas
    salas: list[dict] = []
    faixas_da_area: dict[int, dict] = {}
    for area in areas:
        cache: dict[int, tuple] = {}

        def nivel(i, area=area, cache=cache):
            if i >= len(niveis):
                raise IndexError(i)
            if i not in cache:
                cache[i] = ler_area(exportar_nivel(mapa, area, niveis[i]))
            return cache[i]
        plano = planejar(lambda i: len(nivel(i)[0]), orc, max_pecas)
        tris, mtls = nivel(plano["nivel"])
        if not tris:
            relatorio["avisos"].append(f"área {area}: sem triângulos (fica sem sala)")
            continue
        eixo = eixo_maior(tris)
        evitar = [comeco[0] if eixo == 0 else comeco[2]] if comeco is not None else []
        pedacos, limites = cortar(tris, plano["faixas"], eixo, beirada, orc, evitar)
        faixas_da_area[area] = {"eixo": eixo, "limites": limites, "salas": []}
        for k, ped in enumerate(pedacos):
            nome = f"a{area}" if len(pedacos) == 1 else f"a{area}p{k + 1}"
            meio = (sum(t.cx for t in ped) / len(ped), sum(t.cz for t in ped) / len(ped))
            # na faixa do começo, o que fica é o que está perto de onde o jogador começa (a 01, 22/11: pelo meio da
            # faixa saíam o trem e o relógio que ele vê ao começar)
            if comeco is not None:
                lim_ = [-math.inf] + limites + [math.inf]
                v = comeco[0] if eixo == 0 else comeco[2]
                if lim_[k] <= v < lim_[k + 1]:
                    meio = (comeco[0], comeco[2])
            ped, fora = cortar_excesso(ped, orc, meio)
            for f in fora:
                relatorio["fora"].append({"sala": nome, **f})
            salas.append({"nome": nome, "area": area, "faixa": k, "tris": ped, "mtls": mtls, "plano": plano,
                          "nivel": niveis[plano["nivel"]]["nome"], "portas": []})
            faixas_da_area[area]["salas"].append(nome)

    # o limite total de objetos (o "modelosMax"): saem os objetos de menos triângulos
    def objetos(s):
        return len({t.material for t in s["tris"]})
    total = sum(objetos(s) for s in salas)
    if total > par["objetos_max"]:
        sair = escolher_objetos_que_saem(salas, total - par["objetos_max"])
        for s in salas:
            s["tris"] = [t for t in s["tris"] if (s["nome"], t.material) not in sair]
        for (nome, m), n in sair.items():
            relatorio["fora"].append({"sala": nome, "material": m, "triangulos": n, "motivo": "limite de objetos do jogo"})

    def sala_do_ponto(area: int, x: float, z: float) -> str | None:
        f = faixas_da_area.get(area)
        if not f:
            return None
        return f["salas"][faixa_do_ponto(x if f["eixo"] == 0 else z, f["limites"])]
    por_nome = {s["nome"]: s for s in salas}

    # 3: as portas dos func_areaportal
    for p in portais(bsp):
        if p["de"] not in faixas_da_area or p["para"] not in faixas_da_area:
            continue
        chegada = chegada_do_portal(bsp, p, folhas)
        if chegada is None:
            relatorio["avisos"].append(f"portal {p['chave']} ({p['de']} -> {p['para']}): os dois lados fora da área")
            continue
        q, yaw = chegada
        cx, cy, cz = para_porte(q)
        mn, mx = caixa_da_porta(p)
        meio_x, meio_z = (mn[0] + mx[0]) / 2, (mn[2] + mx[2]) / 2
        origem = sala_do_ponto(p["de"], meio_x, meio_z)
        destino = sala_do_ponto(p["para"], cx, cz)
        # o pé do polígono do portal pode ficar abaixo do piso (o pincel do areaportal entra no chão): a chegada vai no
        # chão de verdade da sala de destino, até 2,5 m acima do pé
        chao = altura_do_chao(por_nome[destino]["tris"], cx, cz, cy + 2.5)
        if chao is None:
            relatorio["avisos"].append(f"portal {p['chave']} ({p['de']} -> {p['para']}): sem chão na chegada")
        else:
            cy = chao
        mn[1], mx[1] = min(mn[1], cy - 0.5), max(mx[1], cy + 2.5)
        por_nome[origem]["portas"].append({"min": mn, "max": mx, "destino": destino, "chegada": (cx, cy, cz), "yaw": yaw,
                                           "tipo": f"areaportal {p['chave']}"})

    # as portas entre as faixas de uma área: segmentos de 4 m ao longo da linha, cada um com a chegada logo depois. Só
    # onde se anda: perto (3 m) de um nó de chão da IA (o .ain), e o chão tirado da altura dele (a 01, 22/11: o ponto
    # mais alto debaixo da porta era o teto de uma cobertura, a 2 m do chão)
    from tools.hl2 import ain
    arq_ia = config.CONVERTIDO / "ia" / f"{mapa}.json"
    if not arq_ia.exists():
        ain.converter(mapa)
    nos_chao = [n["pos_m"] for n in json.loads(arq_ia.read_text(encoding="utf-8"))["nos"] if n["tipo"] == "chao"]

    def chao_de_quem_anda(tris, x, z, ref_reserva=None):
        perto = [n for n in nos_chao if math.hypot(n[0] - x, n[2] - z) <= 3.0]
        if perto:
            ref = min(perto, key=lambda n: math.hypot(n[0] - x, n[2] - z))[1]
        elif ref_reserva is not None:
            ref = ref_reserva
        else:
            return None
        return altura_do_chao(tris, x, z, ref + 1.0)
    for area, f in faixas_da_area.items():
        for i, lim in enumerate(f["limites"]):
            a_nome, b_nome = f["salas"][i], f["salas"][i + 1]
            todos = por_nome[a_nome]["tris"] + por_nome[b_nome]["tris"]
            outro = 2 if f["eixo"] == 0 else 0
            vals = [t.cz if outro == 2 else t.cx for t in todos]
            c0, c1 = min(vals), max(vals)

            def portas_da_linha(ref_reserva):
                novas = []
                s = c0
                while s < c1:
                    meio = s + 2.0
                    for de, para, sentido in ((a_nome, b_nome, 1), (b_nome, a_nome, -1)):
                        alvo = lim + sentido * 1.0
                        x, z = (alvo, meio) if f["eixo"] == 0 else (meio, alvo)
                        y = chao_de_quem_anda(por_nome[para]["tris"], x, z, ref_reserva)
                        if y is None:
                            continue
                        mn = [0.0, y - 0.5, 0.0]
                        mx = [0.0, y + 2.5, 0.0]
                        e, o = (0, 2) if f["eixo"] == 0 else (2, 0)
                        mn[e], mx[e] = lim - 0.3, lim + 0.3
                        mn[o], mx[o] = s, s + 4.0
                        d = [0.0, 0.0]
                        d[0 if f["eixo"] == 0 else 1] = sentido
                        novas.append((de, {"min": mn, "max": mx, "destino": para, "chegada": (x, y, z),
                                           "yaw": math.atan2(-d[0], -d[1]), "tipo": "faixa"}))
                    s += 4.0
                return novas
            novas = portas_da_linha(None)
            # (a 01, 22/11) sem nó da IA perto da linha, as faixas a2p1, a2p2, a10p1 e a10p2 ficavam sem porta: aí o
            # chão de referência é o piso dominante das duas faixas
            if {de for de, _ in novas} != {a_nome, b_nome}:
                novas = portas_da_linha(piso_dominante(todos))
                if {de for de, _ in novas} != {a_nome, b_nome}:
                    relatorio["avisos"].append(f"{a_nome} e {b_nome}: a linha entre elas ficou sem porta num dos lados")
            for de, porta in novas:
                por_nome[de]["portas"].append(porta)

    # o começo do jogador
    if comeco is None:
        ps = next((e for e in bsp.entidades_lista() if e.get("classname") == "info_player_start"), None)
        if ps:
            o = [float(v) for v in ps["origin"].split()]
            area_ps = folhas[bsp.folha_do_ponto((o[0], o[1], o[2] + 16))]["area"]
            if area_ps in faixas_da_area:
                x, y, z = para_porte(o)
                comeco = (x, y, z, 0.0)
        if comeco is None:
            maior = max(salas, key=lambda s: len(s["tris"]))
            x, z = (sum(t.cx for t in maior["tris"]) / len(maior["tris"]), sum(t.cz for t in maior["tris"]) / len(maior["tris"]))
            y = altura_do_chao(maior["tris"], x, z, 1e9) or 0.0
            comeco = (x, y, z, 0.0)
            relatorio["avisos"].append("o começo do mapa fica fora das áreas: o jogador começa no meio da maior sala")
    x, y, z, yaw = comeco
    area_c = folhas[bsp.folha_do_ponto((x / POL, -z / POL, y / POL + 16))]["area"]
    sala_c = sala_do_ponto(area_c, x, z) or salas[0]["nome"]
    comeco_d = {"sala": sala_c, "x": x, "y": y, "z": z, "yaw": yaw}

    # 2 (o objetos_ps2.py), a colisão e o relatório de cada sala
    caixas_area: dict[int, list] = {}
    for s in salas:
        if s["area"] not in caixas_area:
            caixas_area[s["area"]] = caixas_da_area(bsp, mapa, s["area"])
        f = faixas_da_area[s["area"]]
        lim = [-math.inf] + f["limites"] + [math.inf]
        caixas = caixas_da_faixa(caixas_area[s["area"]], f["eixo"], lim[s["faixa"]], lim[s["faixa"] + 1], beirada)
        s["colisao"] = f"COL/{s['nome'].upper()}.BIN"
        s["caixas"] = len(caixas)
        if len(caixas) > COL_MAX:
            relatorio["avisos"].append(f"{s['nome']}: {len(caixas)} caixas de colisão (o máximo combinado é {COL_MAX})")
            caixas = caixas[:COL_MAX]
        # a raiz do disco é <projeto>/disco/ (o Ps2Iso.cs copia tudo de lá para a ISO, em maiúsculas)
        (projeto / "disco" / "COL").mkdir(parents=True, exist_ok=True)
        (projeto / "disco" / s["colisao"]).write_bytes(colisao_bin(caixas))
    for s in salas:
        pasta = config.CONVERTIDO / "salas" / mapa / s["nome"]
        gravar_cena(pasta, s["tris"], s["mtls"])
        meio = (sum(t.cx for t in s["tris"]) / len(s["tris"]), 0.0, sum(t.cz for t in s["tris"]) / len(s["tris"]))
        resumo = objetos_ps2.converter(pasta, projeto, 1e9, orc, meio, celula=celula, lote_pronto=True, sala=s["nome"])
        s["resumo"] = resumo
        s["variavel"] = "OBJ_" + re.sub(r"[^A-Z0-9]", "_", s["nome"].upper())
        if s["portas"]:
            s["ponto_percurso"] = s["portas"][0]["chegada"]
        else:
            yy = altura_do_chao(s["tris"], meio[0], meio[2], 1e9) or 0.0
            s["ponto_percurso"] = (meio[0], yy, meio[2])
        texturas = sorted({o["textura_px"] for o in resumo["objetos"] if o["textura_px"]})
        relatorio["salas"].append({
            "sala": s["nome"], "area": s["area"], "faixa": s["faixa"], "nivel": s["nivel"], "reducao": s["plano"]["reducao"],
            "triangulos": resumo["triangulos"], "vertices": resumo["vertices_no_ps2"], "objetos": len(resumo["objetos"]),
            "texturas_px": texturas, "memoria_kb_estimada": memoria_kb(resumo), "portas": len(s["portas"]),
            "colisao": s["colisao"], "caixas_de_colisao": s["caixas"],
            "fora_pelo_teto": resumo["fora_pelo_teto"]})
        if memoria_kb(resumo) > par["memoria_kb"]:
            relatorio["avisos"].append(f"{s['nome']}: {memoria_kb(resumo)} KB estimados, acima de {par['memoria_kb']}")
    gravar_lua(projeto / "scripts" / "jogo.lua", bloco_lua(salas, comeco_d))
    relatorio["comeco"] = comeco_d
    relatorio["total"] = {"salas": len(salas), "objetos": sum(r["objetos"] for r in relatorio["salas"]),
                          "triangulos": sum(r["triangulos"] for r in relatorio["salas"]),
                          "portas": sum(r["portas"] for r in relatorio["salas"])}
    destino = config.CONVERTIDO / "salas" / mapa / "relatorio_esteira.json"
    destino.parent.mkdir(parents=True, exist_ok=True)
    destino.write_text(json.dumps(relatorio, indent=1, ensure_ascii=False), encoding="utf-8")
    return relatorio


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("mapa")
    ap.add_argument("projeto")
    ap.add_argument("--areas", default="")
    ap.add_argument("--comeco", default="", help="x,y,z,yaw no espaço do porte (metros)")
    ap.add_argument("--celula", type=float, default=None)
    a = ap.parse_args(argv[1:])
    areas = [int(x) for x in a.areas.split(",")] if a.areas else None
    comeco = tuple(float(x) for x in a.comeco.split(",")) if a.comeco else None
    r = converter(a.mapa, Path(a.projeto), areas, comeco, a.celula)
    print(json.dumps(r["total"], ensure_ascii=False))
    for s in r["salas"]:
        print(f"  {s['sala']}: {s['triangulos']} tri, {s['objetos']} objetos, {s['portas']} portas, "
              f"{s['memoria_kb_estimada']} KB, nível {s['nivel']}, redução {''.join(s['reducao']) or '-'}")
    print(f"fora: {len(r['fora'])}; avisos: {r['avisos']}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
