"""HL14: os figurantes leves (decisão do usuário, 21/11): os cidadãos que só ficam parados ou sentados viram figurantes,
com uma animação simples em laço, sem IA e com menos ossos. Os que falam ou andam ficam inteiros.

A escolha sai do próprio mapa, sem lista feita à mão:
  - o cidadão (npc_citizen) é inteiro quando alguma cena coreografada que o tem como ator (logic_choreographed_scene,
    target1 a target8, ou o nome dele dentro da cena) tem uma fala ou um "andar até", ou quando um scripted_sequence
    leva ele andando ou correndo (m_fMoveTo 1 ou 2) ou toca uma sequência que se move (o movimento da animação);
  - o resto é figurante. O laço é o do scripted_sequence dele (m_iszIdle, senão m_iszPlay) e, sem nenhum, a sequência
    de ACT_IDLE de maior peso dos modelos incluídos; com o m_fMoveTo 4 (aparecer no lugar) ele fica no lugar do
    scripted_sequence.
O olhar das cenas (o "olhar" e o "virar") não deixa o cidadão inteiro: os olhos seguem o jogador no figurante também
(tools/hl2/olhos.py).

O esqueleto do figurante é o do NPC com mais ossos juntados (hl2_parametros.json, figurantes.juntar_a_mais): de 23
para 16 no cidadão. Como os ossos do meio da cadeia (a clavícula, o pescoço) somem, a pose de cada osso que fica é
refeita no espaço do novo pai: local = inversa(mundo do pai que fica) x mundo do osso, com o mundo montado pelo
esqueleto inteiro. Assim a pose é a mesma do original nos ossos que ficam.

Uso: python tools/hl2/figurantes.py <mapa> [...]   (grava 03_CONVERTIDO/figurantes/<mapa>.json e os clipes)
"""
from __future__ import annotations

import fnmatch
import json
import math
import re
import struct
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import animacao, config, mdl, sequencias, skin

ANDAR, CORRER, APARECER = 1, 2, 4
PASTA_MODELOS = None  # trocável nos testes


def _pasta() -> Path:
    return PASTA_MODELOS or config.ARQUIVOS / "zip0_xbox" / "models"


def _parametros() -> dict:
    return json.loads((Path(__file__).with_name("hl2_parametros.json")).read_text(encoding="utf-8"))


def incluidos(d: bytes) -> list[str]:
    """Os .mdl de animação que o modelo inclui ($includemodel): (contagem, deslocamento) empacotados em 0xAC; cada
    entrada tem 8 bytes (o rótulo e o nome, relativos à entrada). Medido no barney, no male_07 e no police."""
    n, o0 = mdl._empacotado(d, 0xAC, 0)
    saida = []
    for k in range(n):
        e = o0 + k * 8
        nome = struct.unpack_from("<i", d, e + 4)[0]
        if nome:
            t = d[e + nome:d.index(b"\0", e + nome)].decode("latin-1").replace("\\", "/")
            saida.append(t.removeprefix("models/").removesuffix(".mdl").lower())
    return saida


def _arquivo(rel: str) -> Path | None:
    """O .mdl pelo nome sem diferença de maiúsculas (o Xbox grava Vortigaunt_Gestures e o disco tem vortigaunt_gestures)."""
    p = _pasta() / f"{rel}.mdl"
    if p.exists():
        return p
    pasta = p.parent
    if pasta.exists():
        for q in pasta.iterdir():
            if q.name.lower() == p.name.lower():
                return q
    return None


def achar_sequencia(modelo: str, nome_seq: str | None, atividade: str = "ACT_IDLE") -> tuple[str, dict] | None:
    """(o arquivo de animação, a sequência) pelo nome, nos modelos incluídos na ordem; sem nome, a de `atividade` de
    maior peso."""
    d = _arquivo(modelo).read_bytes()
    melhor = None
    for inc in incluidos(d):
        arq = _arquivo(inc)
        if arq is None:
            continue
        rel = arq.relative_to(_pasta()).with_suffix("").as_posix()
        for s in sequencias.ler_sequencias(arq.read_bytes()):
            if nome_seq is not None and s["nome"].lower() == nome_seq.lower():
                return rel, s
            if nome_seq is None and s["atividade"] == atividade and not s["ajuste"]:
                if melhor is None or s["peso"] > melhor[1]["peso"]:
                    melhor = (rel, s)
    return melhor


def _anim_da_sequencia(s: dict) -> str:
    """A animação de uma sequência para o laço: a célula da mistura mais perto do parâmetro em zero."""
    m = s["mistura"]
    g0, g1 = m["grade"]
    if g0 * g1 == 1:
        return m["animacoes"][0]
    i0 = min(range(g0), key=lambda i: abs(m["chaves"][0][i]) if m["chaves"] else i)
    i1 = min(range(g1), key=lambda i: abs(m["chaves"][1][i]) if m["chaves"] and len(m["chaves"][1]) > i else i)
    return m["animacoes"][i1 * g0 + i0]


def _mat_para_quat(r) -> tuple:
    t = r[0][0] + r[1][1] + r[2][2]
    if t > 0:
        s = math.sqrt(t + 1.0) * 2
        return ((r[2][1] - r[1][2]) / s, (r[0][2] - r[2][0]) / s, (r[1][0] - r[0][1]) / s, 0.25 * s)
    i = max(range(3), key=lambda k: r[k][k])
    j, k = (i + 1) % 3, (i + 2) % 3
    s = math.sqrt(1.0 + r[i][i] - r[j][j] - r[k][k]) * 2
    q = [0.0, 0.0, 0.0, 0.0]
    q[i] = 0.25 * s
    q[j] = (r[j][i] + r[i][j]) / s
    q[k] = (r[k][i] + r[i][k]) / s
    q[3] = (r[k][j] - r[j][k]) / s
    return tuple(q)


def _inversa_rigida(m):
    """A inversa de uma 3x4 de rotação e translação."""
    rt = tuple(tuple(m[j][i] for j in range(3)) for i in range(3))
    t = tuple(-sum(rt[i][k] * m[k][3] for k in range(3)) for i in range(3))
    return tuple((rt[i][0], rt[i][1], rt[i][2], t[i]) for i in range(3))


def esqueleto_reduzido(ossos: list[mdl.Osso], juntar: list[str]) -> tuple[list[int], list[int]]:
    """(os ossos que ficam, o pai de cada um entre os que ficam, -1 na raiz)."""
    fica = mdl.juntar_ossos(ossos, juntar)
    mantidos = [k for k in range(len(ossos)) if fica[k] == k]
    pais = []
    for k in mantidos:
        p = ossos[k].pai
        while p >= 0 and fica[p] != p:
            p = ossos[p].pai
        pais.append(mantidos.index(p) if p >= 0 else -1)
    return mantidos, pais


def poses_locais(ossos: list[mdl.Osso], pose: list[tuple], mantidos: list[int], pais: list[int]) -> list[list[float]]:
    """A pose de cada osso que fica no espaço do novo pai: [x, y, z, qx, qy, qz, qw] (polegadas, Z para cima)."""
    mundo = skin.matrizes_do_mundo(ossos, pose)
    saida = []
    for i, k in enumerate(mantidos):
        m = mundo[k] if pais[i] < 0 else skin._mul(_inversa_rigida(mundo[mantidos[pais[i]]]), mundo[k])
        q = _mat_para_quat(tuple(tuple(m[a][b] for b in range(3)) for a in range(3)))
        saida.append([round(m[0][3], 4), round(m[1][3], 4), round(m[2][3], 4)] + [round(v, 5) for v in q])
    return saida


def clipe(modelo: str, arq_anim: str, nome_anim: str, juntar: list[str], poses_por_segundo: float) -> dict:
    """O clipe em laço do figurante, já no esqueleto reduzido do modelo (a animação vale pelo nome do osso)."""
    ossos = mdl.ler_ossos(_arquivo(modelo).read_bytes())
    am = _arquivo(arq_anim).read_bytes()
    aa = _arquivo(arq_anim).with_suffix(".ani").read_bytes()
    ossos_anim = mdl.ler_ossos(am)
    anim = next(a for a in animacao.ler_descricoes(am) if a.nome == nome_anim)
    por_nome = {o.nome: k for k, o in enumerate(ossos_anim)}
    mantidos, pais = esqueleto_reduzido(ossos, juntar)
    duracao = max(1, anim.quadros - 1) / anim.fps
    n = max(1, round(duracao * poses_por_segundo))
    poses = []
    for i in range(n):
        quadro = min(anim.quadros - 1, round(i * (anim.quadros - 1) / n))
        pa = animacao.pose(am, aa, anim, quadro, ossos_anim)
        pm = [pa[por_nome[o.nome]] if o.nome in por_nome else (o.posicao, o.quaternion) for o in ossos]
        poses.append(poses_locais(ossos, pm, mantidos, pais))
    return {"modelo": modelo, "animacao": nome_anim, "arquivo": arq_anim, "repete": True, "poses_por_segundo": poses_por_segundo,
            "ossos": [{"nome": ossos[k].nome, "pai": p} for k, p in zip(mantidos, pais)], "poses": poses,
            "bytes_no_ps2": len(poses) * len(mantidos) * (8 + 6),
            "_leia": "Cada pose: [x, y, z, qx, qy, qz, qw] por osso que fica, no espaço do pai que fica, em polegadas do "
                     "Source (Z para cima). O vértice usa o osso que fica no lugar do juntado (mdl.juntar_ossos)."}


PERTO_POL = 64  # o ponto de ocupado até aqui do cidadão: ele não anda para chegar


def _forcados(entidades: list[dict], saidas: list[str], goal: str, cidadao: dict, nome: str) -> list[tuple[dict, bool]]:
    """Os pontos (info_node_hint) para onde as saídas "goal,ForceNPCToActBusy,<npc> <ponto> [teleport|$andar]" levam o
    cidadão, cada um com "anda" (True quando ele vai andando: sem o teleport e com o ponto longe, ou com o andar
    pedido). As saídas vêm do texto inteiro das entidades: a mesma chave (OnTrigger) se repete e o dicionário guarda
    só a última."""
    saida_lista = []
    origem = [float(v) for v in cidadao.get("origin", "0 0 0").split()]
    for saida in saidas:
        partes = saida.split(",")
        if len(partes) < 3 or partes[0] != goal or partes[1].lower() != "forcenpctoactbusy":
            continue
        args = partes[2].split()
        if len(args) < 2 or not fnmatch.fnmatchcase(nome, args[0]):
            continue
        ponto = next((h for h in entidades if h.get("classname") == "info_node_hint" and h.get("targetname") == args[1]), None)
        if ponto is None:
            continue
        extra = [a.lower() for a in args[2:]]
        p = [float(v) for v in ponto.get("origin", "0 0 0").split()]
        longe = math.dist(origem, p) > PERTO_POL
        anda = "teleport" not in extra and (longe or any(a.startswith("$") for a in extra))
        saida_lista.append((ponto, anda))
    return saida_lista


def ler_kv(texto: str) -> dict:
    """KeyValues simples do Source (o scripts/actbusy.txt): "chave" "valor" e "chave" { ... }, com // de comentário."""
    fichas = re.findall(r'"([^"]*)"|([{}])|(\S+)', re.sub(r"//[^\n]*", "", texto))
    pilha: list[dict] = [{}]
    chave = None
    for aspas, chave_bloco, solta in fichas:
        if chave_bloco == "{":
            novo: dict = {}
            pilha[-1][(chave or "").lower()] = novo
            pilha.append(novo)
            chave = None
        elif chave_bloco == "}":
            pilha.pop()
        else:
            t = aspas if aspas or not solta else solta
            if chave is None:
                chave = t
            else:
                pilha[-1][chave.lower()] = t
                chave = None
    return pilha[0]


_OCUPADOS = None


def ocupado(nome: str) -> dict | None:
    """A entrada do scripts/actbusy.txt (busy_sequence ou busy_anim) pelo nome do ponto."""
    global _OCUPADOS
    if _OCUPADOS is None:
        arq = config.ARQUIVOS / "zip0_xbox" / "scripts" / "actbusy.txt"
        _OCUPADOS = ler_kv(arq.read_text(encoding="latin-1")).get("actbusy.txt", {})
    return _OCUPADOS.get(nome.lower())


def _nome_modelo(e: dict) -> str:
    return e.get("model", "").replace("\\", "/").lower().removeprefix("models/").removesuffix(".mdl")


def classificar(entidades: list[dict], cena_de: callable, saidas: list[str] | None = None) -> list[dict]:
    """Para cada npc_citizen: inteiro ou figurante, com o porquê e o scripted_sequence (ou o ponto de ocupado) que o
    põe parado. `saidas`: todos os valores do texto das entidades (as conexões repetidas)."""
    if saidas is None:
        saidas = [v for e in entidades for v in e.values()]
    cidadaos = [e for e in entidades if e.get("classname") == "npc_citizen"]
    saida = []
    for i, c in enumerate(cidadaos):
        # o cidadão sem nome não é alvo de cena nem de scripted_sequence: vira figurante com o ACT_IDLE
        nome = c.get("targetname") or f"(sem nome {i})"
        motivos = []
        for e in entidades:
            if e.get("classname") != "logic_choreographed_scene" or not e.get("SceneFile"):
                continue
            alvos = [e.get(f"target{i}") for i in range(1, 9)]
            # a cena grava "!Target1" ou "!target1": o nome do ator vale sem diferença de maiúsculas
            atores = {f"!target{i}" for i, a in enumerate(alvos, 1) if a == nome} | {nome.lower()}
            cena = cena_de(e["SceneFile"])
            if cena is None:
                if nome in alvos:
                    motivos.append(f"cena {e['SceneFile']} sem conversão")
                continue
            for ator in cena.get("atores", []):
                if ator["nome"].lower() not in atores:
                    continue
                tipos = {ev["tipo"] for canal in ator["canais"] for ev in canal["eventos"]}
                for t in ("fala", "andar_ate"):
                    if t in tipos:
                        motivos.append(f"{t} em {e['SceneFile']}")
        parado = None
        # o "ocupado" do Source (ai_goal_actbusy): com o ForceNPCToActBusy ... teleport o cidadão aparece no ponto
        # (info_node_hint) e fica nele; sem o teleport ele anda até um ponto; na fila (ai_goal_actbusy_queue) anda
        # na fila. O ponto diz o nome do "ocupado" (hintactivity), que o scripts/actbusy.txt liga à sequência.
        for e in entidades:
            cls = e.get("classname", "")
            if not cls.startswith("ai_goal_actbusy") or not fnmatch.fnmatchcase(nome, e.get("actor", "") or "\0"):
                continue
            if cls == "ai_goal_actbusy_queue":
                motivos.append(f"anda na fila {e.get('targetname')}")
                continue
            pontos = _forcados(entidades, saidas, e.get("targetname", ""), c, nome)
            # o goal ligado (Activate) ou o ForceThisNPCToActBusy/ToLeave do 02 (os passantes): ele procura um ponto
            # ou sai andando
            entradas = {s.split(",")[1].lower() for s in saidas if s.count(",") >= 3 and s.split(",")[0] == e.get("targetname")}
            ligado = e.get("StartActive") == "1" or bool(entradas & {"activate", "forcethisnpctoactbusy", "forcethisnpctoleave"})
            if not pontos and ligado:
                motivos.append(f"procura um ponto do {e.get('targetname')} (anda)")
            for ponto, anda in pontos:
                if anda:
                    motivos.append(f"anda até o ponto {ponto.get('targetname')}")
                elif parado is None:
                    parado = {"ocupado": ponto}
        for e in entidades:
            if e.get("classname") != "scripted_sequence" or e.get("m_iszEntity") != nome:
                continue
            mover = int(float(e.get("m_fMoveTo", "0") or 0))
            if mover in (ANDAR, CORRER):
                motivos.append(f"anda até {e.get('targetname')}")
            elif parado is None or ("ocupado" not in parado and e.get("m_iszIdle") and not parado.get("m_iszIdle")):
                parado = e
        saida.append({"entidade": c, "nome": nome, "inteiro": bool(motivos), "motivos": sorted(set(motivos)), "parado": parado})
    return saida


def _cena_convertida(rel: str) -> dict | None:
    p = config.CONVERTIDO / "cenas" / Path(rel.replace("\\", "/").lower().removeprefix("scenes/")).with_suffix(".json")
    return json.loads(p.read_text(encoding="utf-8")) if p.exists() else None


def converter(mapa_nome: str) -> dict:
    from tools.hl2.bsp import Bsp
    par = _parametros()
    fig = par["figurantes"]
    juntar = par["animacao_npc"]["juntar_ossos"] + fig["juntar_a_mais"]
    bsp = Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / f"{mapa_nome}.bsp")
    saidas = re.findall(r'"[^"]*"\s+"([^"]*)"', bsp.entidades())
    lista = classificar(bsp.entidades_lista(), _cena_convertida, saidas)
    figurantes, inteiros, clipes = [], [], {}
    for c in lista:
        e = c["entidade"]
        modelo = _nome_modelo(e)
        if c["inteiro"]:
            inteiros.append({"nome": c["nome"], "modelo": modelo, "motivos": c["motivos"]})
            continue
        ss = c["parado"]
        nota = None
        nome_seq, atividade = None, "ACT_IDLE"
        if ss and "ocupado" in ss:
            nome_ocupado = (ss["ocupado"].get("hintactivity", "").split() or [""])[0]
            entrada = ocupado(nome_ocupado)
            if entrada is None:
                # o ponto com o nome da sequência direto (o d1_t03_Sit_Bed da 03 não está no actbusy.txt)
                entrada = {"busy_sequence": nome_ocupado}
                nota = f"o ocupado {nome_ocupado} não está no actbusy.txt: o nome vale como sequência"
            nome_seq = entrada.get("busy_sequence")
            atividade = entrada.get("busy_anim", "ACT_IDLE")
            fonte = ss["ocupado"]
        else:
            nome_seq = (ss.get("m_iszIdle") or ss.get("m_iszPlay")) if ss else None
            no_lugar = ss is not None and int(float(ss.get("m_fMoveTo", "0") or 0)) == APARECER
            fonte = ss if no_lugar else e
        achada = achar_sequencia(modelo, nome_seq, atividade) if nome_seq else achar_sequencia(modelo, None, atividade)
        if achada is None and nome_seq:
            nota = f"a sequência {nome_seq} não está nos modelos incluídos: ficou o {atividade}"
            achada = achar_sequencia(modelo, None, atividade)
        if achada is None:
            raise ValueError(f"{mapa_nome}: {c['nome']} ({modelo}) sem a sequência {nome_seq} nem {atividade}")
        arq, s = achada
        if s["ajuste"]:
            nota = f"a sequência {s['nome']} é de ajuste (precisa de outra por baixo): ficou o ACT_IDLE"
            arq, s = achar_sequencia(modelo, None)
        anim = _anim_da_sequencia(s)
        chave = f"{modelo}|{arq}|{anim}"
        if chave not in clipes:
            cl = clipe(modelo, arq, anim, juntar, fig["poses_por_segundo"])
            destino = config.CONVERTIDO / "figurantes" / "clipes" / modelo / f"{anim.lstrip('@')}.json"
            destino.parent.mkdir(parents=True, exist_ok=True)
            destino.write_text(json.dumps(cl, ensure_ascii=False), encoding="utf-8")
            clipes[chave] = {"arquivo": destino.relative_to(config.CONVERTIDO).as_posix(), "ossos": len(cl["ossos"]),
                             "poses": len(cl["poses"]), "bytes_no_ps2": cl["bytes_no_ps2"]}
        item = {"nome": c["nome"], "modelo": modelo, "pele": int(e.get("skin", "0") or 0),
                "origem_pol": [float(v) for v in fonte.get("origin", "0 0 0").split()],
                "angulos": [float(v) for v in fonte.get("angles", "0 0 0").split()],
                "sequencia": s["nome"], "animacao": anim, "clipe": clipes[chave]["arquivo"],
                "posto_por": (f"ocupado {ss['ocupado'].get('targetname')}" if ss and "ocupado" in ss
                              else f"scripted_sequence {ss.get('targetname')}" if ss else "a própria entidade")}
        if nota:
            item["nota"] = nota
        figurantes.append(item)
    saida = {"mapa": mapa_nome, "figurantes": figurantes, "inteiros": inteiros, "clipes": list(clipes.values()),
             "_leia": "tools/hl2/figurantes.py: os cidadãos parados viram figurantes leves (laço, sem IA, esqueleto "
                      "reduzido); os que falam ou andam numa cena ou num scripted_sequence ficam inteiros."}
    destino = config.CONVERTIDO / "figurantes" / f"{mapa_nome}.json"
    destino.parent.mkdir(parents=True, exist_ok=True)
    destino.write_text(json.dumps(saida, ensure_ascii=False, indent=1), encoding="utf-8")
    return {"mapa": mapa_nome, "figurantes": len(figurantes), "inteiros": len(inteiros), "clipes": len(clipes),
            "ossos": sorted({c["ossos"] for c in clipes.values()}), "bytes_clipes": sum(c["bytes_no_ps2"] for c in clipes.values())}


def foto_corpo(modelo: str, arq_anim: str, nome_anim: str, juntar: list[str], rotulo: str, quadro: int = 0,
               distancia_m: float = 2.6):
    """O corpo inteiro na simulação do PS2 (de frente e de 3/4), posado com o esqueleto pedido (juntar)."""
    import numpy as np

    from tools.hl2 import eixos, simulacao
    r = skin.posar(modelo, arq_anim, nome_anim, quadro, 0, juntar, 2)
    todos = [eixos.ponto(*p) for tris in r["tris"].values() for t in tris for p, _uv in t]
    arr = np.array(todos)
    lo, hi = arr.min(axis=0), arr.max(axis=0)
    centro = (lo + hi) / 2
    imagens = []
    cache: dict = {}
    for ang in (0, 40):
        a = math.radians(ang)
        # a frente do personagem do Source é o +X; no porte o +X fica +X
        olho = centro + np.array([math.cos(a), 0.0, -math.sin(a)]) * distancia_m
        cam = simulacao.Camera(olho, centro)
        q = simulacao.Quadro()
        for tex, tris in r["tris"].items():
            png = skin._textura_do_modelo(modelo, tex)
            if png is None:
                continue
            pos = np.array([[eixos.ponto(*p) for p, _uv in t] for t in tris], dtype=np.float64)
            uv = np.array([[uv for _p, uv in t] for t in tris], dtype=np.float32)
            n = np.cross(pos[:, 1] - pos[:, 0], pos[:, 2] - pos[:, 0])
            n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-9
            cor = simulacao.luz_simples(np.repeat(-n[:, None, :], 3, axis=1), direcao=(0.6, 0.6, -0.3))
            q.triangulos(cam, pos[:, ::-1], uv[:, ::-1], simulacao.textura_ps2(png, 8, cache=cache), cor[:, ::-1])
        imagens.append(q.salvar(config.CONFERENCIA / "hl14" / f"_corpo_{modelo.split('/')[-1]}_{ang}.png", f"{rotulo} ({ang} graus)"))
    return imagens


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    for m in argv[1:]:
        print(json.dumps(converter(m), ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
