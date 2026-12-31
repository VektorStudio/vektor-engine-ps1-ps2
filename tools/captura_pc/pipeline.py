"""O pipeline inteiro: a pasta da sessão do celular → personagem.glb (+ a textura, a grade do rosto e o relatório).

Uso: python -m captura_pc gerar <pasta da sessão> <saída.glb> [--alvo malha.obj] [--sem-blender] [--lado 256]
Imprime uma linha "CAPTURA ..." por etapa e, no fim, "CAPTURA OK <triângulos> triângulos, <ossos> ossos, <clipes> clipes".
"""
from __future__ import annotations

import io
import json
import os
import tempfile
import time

import numpy as np

from . import animacao as AN
from . import esqueleto as E
from . import expressoes as EX
from . import glb as GL
from . import grade as GR
from . import icp as IC
from . import inpaint as IP
from . import malha_base as MB
from . import mascara as MK
from . import raster
from . import silhueta as SI
from . import textura as TX
from .sessao import Sessao, Vista, camera_perspectiva

MIN_VISTAS = 8


def _log(msg: str) -> None:
    print("CAPTURA " + msg, flush=True)


def _ler_alvo(caminho: str) -> tuple[np.ndarray, np.ndarray]:
    """Uma malha alvo para o ICP (o .obj: v e f)."""
    vs, fs = [], []
    for linha in open(caminho, encoding="utf-8", errors="replace"):
        p = linha.split()
        if not p:
            continue
        if p[0] == "v":
            vs.append([float(x) for x in p[1:4]])
        elif p[0] == "f":
            ids = [int(x.split("/")[0]) - 1 for x in p[1:]]
            for k in range(1, len(ids) - 1):
                fs.append((ids[0], ids[k], ids[k + 1]))
    return np.array(vs), np.array(fs)


def _acessorios(s: Sessao, v: Vista, ia) -> np.ndarray | None:
    if not s.ignorar_acessorios:
        return None
    if ia is not None:
        m = ia.acessorios(v.imagem, v.pts_img)
        if m is not None:
            return m
    hc = float(v.pts_img[:, 1].max() - v.pts_img[:, 1].min())
    norm = np.c_[v.pts_img[:, 0] / s.largura, v.pts_img[:, 1] / s.altura, v.pts_img[:, 2:]]
    return MK.acessorios_por_pontos(norm, s.largura, s.altura, hc)


def _vista_da_foto(s: Sessao, info: dict, img: np.ndarray, rel: dict | None = None) -> Vista | None:
    """A foto do close como uma vista: o quadro do esqueleto mais perto da hora dela, a câmera pela focal da análise
    levada para a foto pelo recorte conferido (sessao.recorte_da_foto: a proporção e o tamanho da foto contra os da
    análise, DT-138) e só os pontos do rosto (o corpo está fora do quadro). rel (ou None) recebe o recorte usado."""
    if s.focal <= 0:
        return None
    k = int(np.argmin(np.abs(s.t - info["t"])))
    if abs(s.t[k] - info["t"]) > 0.3:
        return None
    h, w = img.shape[:2]
    from .sessao import recorte_da_foto
    rc = recorte_da_foto(info, w, h, s.largura, s.altura)
    if rel is not None:
        rel[info.get("arquivo", "?")] = {k2: v2 for k2, v2 in rc.items()}
    if "recusada" in rc:
        _log(f"foto {info.get('arquivo', '?')}: fica de fora ({rc['recusada']})")
        return None
    for a in rc["avisos"]:
        _log(f"foto {info.get('arquivo', '?')}: {a}")
    esc = rc["escala"]
    pi = s.imagem[k].copy()
    pi[:, 0] = rc["x0"] + pi[:, 0] * s.largura * esc
    pi[:, 1] = rc["y0"] + pi[:, 1] * s.altura * esc
    rosto = np.zeros(32, bool)
    rosto[[3, 26, 27, 28, 29, 30, 31]] = True
    pi[~rosto, 3] = 0.0
    v = Vista(float(info["t"]), "CLOSE_FACIAL", img, np.ones((h, w), bool), pi, s.mundo[k, :, :3].copy())
    v.guinada = E.guinada(v.pts_mundo)
    v.escala = 1.0
    # o ponto de partida da câmera: a distância pelo tamanho entre as orelhas
    orelhas = np.linalg.norm(v.pts_mundo[29] - v.pts_mundo[31])
    orelhas_px = np.linalg.norm(pi[29, :2] - pi[31, :2])
    focal = s.focal * esc
    v.escala = orelhas_px / max(orelhas, 1e-3)
    v.tu = float(pi[26, 0] - v.escala * v.pts_mundo[26, 0])
    v.tv = float(pi[26, 1] + v.escala * v.pts_mundo[26, 1])
    # o centro óptico: o meio da análise dentro da foto (o recorte do ViewPort é centralizado)
    camera_perspectiva(v, focal, rc["x0"] + s.largura * esc / 2, rc["y0"] + s.altura * esc / 2)
    return v


def gerar(pasta: str, saida: str, alvo: str | None = None, blender: bool = True, lado: int = 256, ia=None, anny: bool = True) -> dict:
    t0 = time.time()
    os.makedirs(os.path.dirname(os.path.abspath(saida)), exist_ok=True)
    rel: dict = {"sessao": os.path.abspath(pasta)}
    s = Sessao(pasta)
    vistas = s.vistas()
    _log(f"vistas: {len(vistas)} quadros da volta, {s.largura}x{s.altura}, focal {s.focal:.0f} px")
    if len(vistas) < MIN_VISTAS:
        raise ValueError(f"só {len(vistas)} vistas com máscara; o ajuste pede {MIN_VISTAS} ou mais (grave a volta inteira)")
    from .sessao import repouso_da_volta
    rest = repouso_da_volta(vistas)
    rel["altura_m"] = float(rest[:, 1].max() - rest[:, 1].min())
    partes, m = MB.malha_base(rest, lado)
    _log(f"malha base: {len(m.f)} triângulos, {len(partes)} partes, {E.N_OSSOS} ossos")
    medidos = SI.medir_raios(partes, rest, vistas)
    folga = (0.35, 1.8)
    anny_malha: dict = {}
    if anny:
        from . import corpo_anny as CA
        if CA.disponivel():
            rel["anny"] = CA.ajustar(rest, partes, medidos, guardar=anny_malha)
            folga = (0.75, 1.3)
            _log(f"corpo Anny: o fenótipo {rel['anny']['fenotipo']} ({rel['anny']['avaliacoes']} tentativas) é a forma de partida")
        else:
            _log("corpo Anny: não está instalado (sh tools/ia_workers/instalar_captura.sh); a forma de partida é a padrão")
    rel["ajuste"] = SI.ajustar(partes, rest, vistas, *folga, medidos=medidos)
    MB.atualizar(m, partes)
    _log("silhuetas: os raios ajustados pela volta")
    if anny_malha:
        # DT-139: o que a volta não mede (a sola dos pés, os sovacos) pelo Anny posto na pose da pessoa, no ICP
        rel["anny_icp"] = CA.corrigir_pelo_anny(m, partes, rest, anny_malha["R"], anny_malha["v"])
        _log(f"corpo Anny nos pés e sovacos: {rel['anny_icp']['vertices']} vértices, distância ao Anny "
             f"{rel['anny_icp']['distancia_cm'][0]} → {rel['anny_icp']['distancia_cm'][1]} cm")
    if alvo:
        va, fa = _ler_alvo(alvo)
        pontos = IC.amostrar_superficie(va, fa, 60000)
        m.v, hist = IC.icp_nao_rigido(m.v, m.f, pontos)
        rel["icp"] = {"alvo": alvo, "distancia_media_m": hist}
        _log(f"ICP não rígido: distância média ao alvo {hist[0] * 100:.2f} → {hist[-1] * 100:.2f} cm")

    # -------------------------------------------------------------- a textura
    tm = TX.mapa_texels(m, lado)
    cores, pesos, accs = [], [], []
    for v in vistas:
        c, p, a = TX.projetar_vista(m, rest, v, tm, _acessorios(s, v, ia))
        cores.append(c)
        pesos.append(p)
        accs.append(a)
    cabeca = [p.nome for p in partes].index("cabeca")
    grade_rel = []
    metodos = set()
    fotos = s.fotos_rosto()
    pontos_fotos = []
    vista_neutra = None
    recortes: dict = {}
    for info, img in fotos:
        vf = _vista_da_foto(s, info, img, recortes)
        if vf is None:
            continue
        foto = img
        if s.grade_rosto:
            pontos_fotos.append((info.get("expressao", ""), GR.intersecoes(img)))
            if vista_neutra is None:
                vista_neutra = vf  # a 1ª foto é a neutra da grade (a base do deslocamento)
            if not s.debug_grade:
                _, riscos = GR.riscos(img)
                foto, met = IP.preencher(img, riscos)
                metodos.add(met)
        vf.imagem = foto
        # a cobertura da própria malha no lugar da máscara da pessoa (a foto não tem o recorte)
        g = E.rotacoes_globais(rest, vf.pts_mundo)
        from .sessao import projetar
        xy = projetar(vf, E.posar(m.v, m.ossos, m.pesos, rest, g, vf.pts_mundo))
        ids, _, _ = raster.rasterizar(xy, np.zeros(len(m.v)), m.f, img.shape[1], img.shape[0])
        vf.mascara = ids >= 0
        c, p, _ = TX.projetar_vista(m, rest, vf, tm)
        p = np.where(tm["parte"] == cabeca, p * 4.0, 0.0)  # só o rosto, com mais peso (a foto é mais nítida)
        if info.get("expressao", "neutro") != "neutro" and any(x.get("expressao") == "neutro" for x, _ in fotos):
            p *= 0.0  # a textura sai da expressão neutra; as outras servem para a grade
        cores.append(c)
        pesos.append(p)
        accs.append(np.zeros_like(p))
    if recortes:
        rel["recortes_fotos"] = recortes
    exprs = []
    if pontos_fotos:
        neutro = pontos_fotos[0][1]
        idx_n, _, _ = GR.organizar(neutro)
        for nome, pts in pontos_fotos:
            idx, _, _ = GR.organizar(pts)
            comp = GR.comparar(neutro, pts, idx_n, idx)
            grade_rel.append({"expressao": nome, "intersecoes": int(len(pts)), "na_grade": len(idx),
                              "deslocamento_medio_px": comp.get("media_px", 0.0), "deslocamento_maximo_px": comp.get("maximo_px", 0.0),
                              "por_ponto": comp.get("por_ponto", {})})
            pp = comp.get("por_ponto", {})
            if nome != pontos_fotos[0][0] and len(pp) >= 4:
                chaves = [tuple(int(x) for x in c.split(",")) for c in pp]
                d, trocadas = EX.tirar_saltos(chaves, np.array([pp[c] for c in pp]))
                grade_rel[-1]["corrigidas"] = trocadas
                exprs.append((nome, np.array([neutro[idx_n[c]] for c in chaves]), d))
        json.dump(grade_rel, open(os.path.splitext(saida)[0] + "_grade.json", "w", encoding="utf-8"), indent=1)
        _log("grade do rosto: " + ", ".join(f"{g['expressao']} {g['na_grade']} pontos, {g['deslocamento_medio_px']:.1f} px" for g in grade_rel))
    # onde a foto do rosto (mais nítida e limpa da grade) vê bem, as vistas de longe saem
    n_vistas = len(vistas)
    if len(pesos) > n_vistas:
        foto_ok = sum(pesos[n_vistas:]) > 0.8
        for i in range(n_vistas):
            pesos[i] = np.where(foto_ok, 0.0, pesos[i])
        rel["texels_da_foto"] = int(foto_ok.sum())
    cor, total, ganhos = TX.juntar(cores, pesos)
    rel["ganhos"] = ganhos
    img = TX.imagem_do_mapa(tm, cor)
    coberto = np.zeros((lado, lado), bool)
    coberto[tm["ys"], tm["xs"]] = True
    conhecido = np.zeros((lado, lado), bool)
    conhecido[tm["ys"], tm["xs"]] = total > 0.05
    rel["texels_vistos"] = float((total > 0.05).mean())
    img = TX.preencher_buracos(img, conhecido, tm)
    # os texels que só viram o acessório: apagados
    acc_total = sum(accs)
    so_acessorio = (acc_total > 0) & (acc_total * 0.02 >= 0.5 * np.maximum(total, 1e-9))
    if np.any(so_acessorio):
        mk = np.zeros((lado, lado), bool)
        mk[tm["ys"][so_acessorio], tm["xs"][so_acessorio]] = True
        mk = np.asarray(__import__("scipy.ndimage", fromlist=["x"]).binary_dilation(mk, iterations=2)) & coberto
        img, met = IP.preencher(np.clip(img, 0, 255).astype(np.uint8), mk)
        img = img.astype(np.float64)
        metodos.add(met)
        rel["texels_acessorio"] = int(mk.sum())
        _log(f"acessórios apagados da textura: {int(mk.sum())} texels ({met})")
    if s.grade_rosto and not s.debug_grade:
        # o que sobrou da grade na cabeça (as vistas de longe, onde a foto não alcança): apagado
        u0, v0, w, h = partes[cabeca].uv_ret
        ret = (slice(int(v0 * lado), int((v0 + h) * lado) + 1), slice(int(u0 * lado), int((u0 + w) * lado) + 1))
        _, rk = GR.riscos(np.clip(img[ret], 0, 255).astype(np.uint8), largura_px=5)
        mk = np.zeros((lado, lado), bool)
        mk[ret] = rk
        mk &= coberto
        if np.any(mk):
            img, met = IP.preencher(np.clip(img, 0, 255).astype(np.uint8), mk)
            img = img.astype(np.float64)
            metodos.add(met)
            rel["texels_grade"] = int(mk.sum())
    img = TX.tirar_luz(img, tm)
    if blender:
        with tempfile.TemporaryDirectory() as tmp:
            try:
                ao = TX.oclusao_blender(m, lado, tmp)
            except (RuntimeError, OSError) as e:
                ao = None
                _log("oclusão: o Blender falhou (" + str(e)[:120] + ")")
        if ao is not None:
            img = img * (1 - 0.35 * (1 - np.clip(ao, 0.4, 1.0)))[..., None]
            rel["oclusao"] = "blender"
            _log("oclusão de ambiente assada no Blender")
    img = TX.margem(np.clip(img, 0, 255), coberto, 3)
    from PIL import Image
    buf = io.BytesIO()
    Image.fromarray(np.clip(img, 0, 255).astype(np.uint8)).save(buf, "PNG")
    png = buf.getvalue()
    open(os.path.splitext(saida)[0] + "_textura.png", "wb").write(png)
    rel["inpaint"] = sorted(metodos)

    # -------------------------------------------------------------- os clipes e o GLB
    clipes = AN.clipes_da_sessao(s, rest)
    _, nv = raster.normais(m.v, m.f)
    # as expressões do rosto pela grade (DT-136): os alvos de morph do .glb (o PS2 leva até 8, Ps2Personagem.MaxMorphs)
    morphs = []
    if exprs and vista_neutra is not None:
        for r in EX.morphs_da_grade(m, rest, vista_neutra, m.parte == cabeca, exprs[:8]):
            morphs.append((r["nome"], r["delta"]))
            rel.setdefault("morphs", []).append({"nome": r["nome"], "vertices": r["vertices"], "maximo_mm": round(r["maximo_m"] * 1000, 1)})
        _log("expressões do rosto (alvos de morph): " + ", ".join(f"{x['nome']} {x['vertices']} vértices, até {x['maximo_mm']} mm" for x in rel["morphs"]))
    GL.gravar(saida, m.v, m.f, m.uv, m.ossos, m.pesos, rest, png, clipes, normais=nv, morphs=morphs)
    rel.update({"triangulos": int(len(m.f)), "vertices": int(len(m.v)), "ossos": E.N_OSSOS,
                "clipes": [{"nome": c["nome"], "quadros": int(len(c["tempos"]))} for c in clipes], "segundos": round(time.time() - t0, 1)})
    json.dump(rel, open(os.path.splitext(saida)[0] + "_relatorio.json", "w", encoding="utf-8"), indent=1, default=float)
    _log(f"OK {len(m.f)} triângulos, {E.N_OSSOS} ossos, {len(clipes)} clipes ({', '.join(c['nome'] for c in clipes)}) em {rel['segundos']} s")
    return rel
