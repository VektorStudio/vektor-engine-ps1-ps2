"""HL14: as sequências dos NPCs do Half-Life 2 do Xbox (o <modelo>_animations.mdl), com as atividades, as misturas, as
camadas, o movimento e o IK.

Decifrado em 21/11/2026 no police_animations.mdl (156 sequências, 268 animações), pelas estruturas públicas do .mdl do
PC (Valve Developer Wiki, "MDL") compactadas como o resto do Xbox (contagem no byte de baixo e deslocamento nos 24 bits
de cima, relativo à própria estrutura):
  - cabeçalho: em 0x48 dois u16 (as animações, as sequências); em 0x50 o início das sequências; em 0x88 as cadeias de IK;
    em 0x90 os parâmetros de pose; em 0xA0 as travas de IK padrão;
  - parâmetro de pose (20 bytes): o nome relativo, as flags, o começo, o fim e o laço (float);
  - cadeia de IK (12 bytes): o nome relativo, o tipo (u16), os elos (u16) e o deslocamento deles; o elo (16 bytes): o
    osso e a direção do joelho (3 floats). No policial: rhand, lhand, rfoot, lfoot, de 3 ossos cada;
  - sequência (100 bytes, 212 no PC):
      +0 a base (volta ao cabeçalho), +4 o nome, +8 o nome da atividade, +12 as flags (0x1 laço, 0x4 ajuste,
      0x10 depois das outras, 0x400 escondida), +16 os eventos empacotados, +20 a caixa em 6 float16, +32 o índice das
      animações da mistura (s16 por célula), +36 o movimento da mistura (0 em todas), +40 e +44 os dois parâmetros de
      pose da mistura (-1 = nenhum), +48 o número de misturas (u16) e a grade (u8 x u8), +52 e +56 o começo e o fim dos
      parâmetros (2 float16 cada), +60 o pai do parâmetro (u16) e a entrada suave (float16), +64 a saída suave (float16)
      e os nós de entrada e saída (u8, u8), +68 a atividade no jogo (-1 no arquivo), +72 o peso da atividade (u8) e a
      lista de pesos usada (u8 em +75), +76 as camadas automáticas empacotadas, +80 a lista de pesos por osso (float por
      osso, relativa), +84 as chaves de pose da mistura (float por célula de cada eixo), +88 as travas de IK
      empacotadas, +92 o texto de chaves e valores, +96 o tamanho dele;
  - evento (20 bytes): o ciclo (float), o número, o tipo (1024 = pelo nome), as opções e o nome (relativos);
  - camada automática (24 bytes, como no PC): a sequência (s16), o parâmetro de pose (s16), as flags e o começo, o pico,
    a cauda e o fim (float);
  - trava de IK (12 bytes, 32 no PC): a cadeia, o peso da posição e o da rotação local.
Na descrição da animação (tools/hl2/animacao.py, 32 bytes):
  - +20 o movimento empacotado; cada um tem 44 bytes como no PC: o último quadro, as flags (0xC0 = andar em X e Y), a
    velocidade no começo e no fim, o ângulo, a direção e a posição final (polegadas). Medido: o a_WalkN anda 57,7 pol
    em 30 quadros a 30 fps (1,47 m/s);
  - +28 as regras de IK empacotadas; ficam no bloco do .ani da própria animação (o deslocamento é relativo ao início
    do bloco), 88 bytes cada: o índice, o tipo (s16: 1 próprio, 2 mundo, 3 chão, 4 solta, 5 anexo, 6 destrava), o osso
    seguido (s16, -1 = nenhum; medido nas regras 1 e 5 dos gestos da Alyx), a cadeia e a vaga (u16, u16), a altura, o
    raio, o chão, a posição (3 floats), o quaternion (4 floats), o erro comprimido (relativo), o quadro do começo, o
    erro cru, e o começo, o pico, a cauda, o fim e o contato (em ciclo; passam de 1 quando o passo dá a volta).
O erro comprimido do IK (a posição do pé quadro a quadro) não é lido: no PS2 o pé assenta pelo chão de verdade.
"""
from __future__ import annotations

import json
import struct
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import animacao, config
from tools.hl2.mdl import _empacotado, ler_ossos

TAM_SEQ, TAM_EVENTO, TAM_CAMADA, TAM_TRAVA, TAM_PARAM, TAM_CADEIA, TAM_ELO = 100, 20, 24, 12, 20, 12, 16
TAM_MOVIMENTO, TAM_REGRA_IK = 44, 88
LACO, AJUSTE, DEPOIS, ESCONDIDA = 0x1, 0x4, 0x10, 0x400
TIPOS_IK = {1: "proprio", 2: "mundo", 3: "chao", 4: "solta", 5: "anexo", 6: "destrava"}


def meio(h: int) -> float:
    """float16."""
    s, e, m = h >> 15, (h >> 10) & 0x1F, h & 0x3FF
    v = m / 1024.0 * 2.0 ** -14 if e == 0 else (1 + m / 1024.0) * 2.0 ** (e - 15)
    return -v if s else v


def _texto(d: bytes, o: int) -> str:
    return d[o:d.index(b"\0", o)].decode("latin-1")


def parametros_de_pose(d: bytes) -> list[dict]:
    n, o0 = _empacotado(d, 0x90, 0)
    saida = []
    for k in range(n):
        o = o0 + k * TAM_PARAM
        nome, flags, ini, fim, laco = struct.unpack_from("<iifff", d, o)
        saida.append({"nome": _texto(d, o + nome), "flags": flags, "inicio": round(ini, 4), "fim": round(fim, 4),
                      "laco": round(laco, 4)})
    return saida


def cadeias_ik(d: bytes, nomes_ossos: list[str]) -> list[dict]:
    n, o0 = _empacotado(d, 0x88, 0)
    saida = []
    for k in range(n):
        o = o0 + k * TAM_CADEIA
        nome, tipo, n_elos, o_elos = struct.unpack_from("<iHHi", d, o)
        elos = []
        for j in range(n_elos):
            e = o + o_elos + j * TAM_ELO
            osso = struct.unpack_from("<i", d, e)[0]
            elos.append({"osso": nomes_ossos[osso] if 0 <= osso < len(nomes_ossos) else osso,
                         "joelho": [round(x, 4) for x in struct.unpack_from("<3f", d, e + 4)]})
        saida.append({"nome": _texto(d, o + nome), "tipo": tipo, "elos": elos})
    return saida


def _eventos(d: bytes, o_seq: int) -> list[dict]:
    n, o0 = _empacotado(d, o_seq + 16, o_seq)
    saida = []
    for k in range(n):
        o = o0 + k * TAM_EVENTO
        ciclo, ev, tipo, opc, nome = struct.unpack_from("<fiiii", d, o)
        item = {"ciclo": round(ciclo, 4), "evento": ev, "tipo": tipo, "opcoes": _texto(d, o + opc) if opc else ""}
        if nome:
            item["nome"] = _texto(d, o + nome)
        saida.append(item)
    return saida


def ler_sequencias(d: bytes) -> list[dict]:
    """As sequências do .mdl, com os nomes das animações de cada célula da mistura."""
    n_anim, n_seq = struct.unpack_from("<HH", d, 0x48)
    o0 = struct.unpack_from("<i", d, 0x50)[0]
    anims = animacao.ler_descricoes(d)
    params = parametros_de_pose(d)
    n_ossos = _empacotado(d, 0x3C, 0)[0]
    nomes_seq = []
    for k in range(n_seq):
        o = o0 + k * TAM_SEQ
        nomes_seq.append(_texto(d, o + struct.unpack_from("<i", d, o + 4)[0]))
    saida = []
    for k in range(n_seq):
        o = o0 + k * TAM_SEQ
        base, nome, atividade, flags = struct.unpack_from("<iiii", d, o)
        if base != -o:
            raise ValueError(f"a sequência {k} em 0x{o:X} não volta ao cabeçalho (base {base})")
        caixa = [round(meio(h), 2) for h in struct.unpack_from("<6H", d, o + 20)]
        o_anims, _mov, p0, p1 = struct.unpack_from("<iiii", d, o + 32)
        n_mist, g0, g1 = struct.unpack_from("<HBB", d, o + 48)
        if n_mist != g0 * g1:
            raise ValueError(f"{nomes_seq[k]}: {n_mist} misturas numa grade {g0}x{g1}")
        celulas = struct.unpack_from(f"<{n_mist}h", d, o + o_anims)
        if any(not 0 <= c < n_anim for c in celulas):
            raise ValueError(f"{nomes_seq[k]}: animação fora da lista em {celulas}")
        ini = [round(meio(h), 4) for h in struct.unpack_from("<2H", d, o + 52)]
        fim = [round(meio(h), 4) for h in struct.unpack_from("<2H", d, o + 56)]
        _pai, h_entra, h_sai, no_entra, no_sai = struct.unpack_from("<HHHBB", d, o + 60)
        peso_ativ, _x1, _x2, lista_pesos = struct.unpack_from("<4B", d, o + 72)
        n_cam, o_cam = _empacotado(d, o + 76, o)
        o_pesos, o_chaves = struct.unpack_from("<ii", d, o + 80)
        n_trava, o_trava = _empacotado(d, o + 88, o)
        o_kv, tam_kv = struct.unpack_from("<ii", d, o + 92)
        pesos = struct.unpack_from(f"<{n_ossos}f", d, o + o_pesos)
        camadas = []
        for j in range(n_cam):
            c = o_cam + j * TAM_CAMADA
            seq, pose, cflags, a, b, cc, dd = struct.unpack_from("<hhiffff", d, c)
            camadas.append({"sequencia": nomes_seq[seq], "parametro": pose, "flags": cflags,
                            "comeco": round(a, 4), "pico": round(b, 4), "cauda": round(cc, 4), "fim": round(dd, 4)})
        travas = [dict(zip(("cadeia", "peso_posicao", "peso_rotacao"), struct.unpack_from("<iff", d, o_trava + j * TAM_TRAVA)))
                  for j in range(n_trava)]
        eixos_p = [p for p in (p0, p1) if p >= 0]
        chaves = []
        if o_chaves:
            vals = struct.unpack_from(f"<{g0 + g1}f", d, o + o_chaves)
            chaves = [[round(v, 4) for v in vals[:g0]], [round(v, 4) for v in vals[g0:]]]
        item = {
            "indice": k, "nome": nomes_seq[k], "atividade": _texto(d, o + atividade) if atividade else "",
            "peso": peso_ativ, "flags": flags, "laco": bool(flags & LACO), "ajuste": bool(flags & AJUSTE),
            "escondida": bool(flags & ESCONDIDA), "caixa_pol": caixa,
            "mistura": {"grade": [g0, g1], "animacoes": [anims[c].nome for c in celulas],
                        "parametros": [params[p]["nome"] for p in eixos_p], "inicio": ini, "fim": fim, "chaves": chaves},
            "entrada_s": round(meio(h_entra), 3), "saida_s": round(meio(h_sai), 3), "nos": [no_entra, no_sai],
            "lista_de_pesos": lista_pesos, "ossos_com_peso": sum(1 for p in pesos if p > 0),
            "camadas": camadas, "eventos": _eventos(d, o), "travas_ik": travas,
        }
        if tam_kv:
            item["chaves_valores"] = d[o + o_kv:o + o_kv + tam_kv].split(b"\0")[0].decode("latin-1")
        saida.append(item)
    return saida


def movimento(d: bytes, k_anim: int) -> list[dict]:
    """O movimento da animação k (o campo +20 da descrição)."""
    o_desc = struct.unpack_from("<i", d, 0x4C)[0] + k_anim * animacao.TAM_DESC
    n, o0 = _empacotado(d, o_desc + 20, o_desc)
    saida = []
    for j in range(n):
        q, fl, v0, v1, ang, *resto = struct.unpack_from("<ii3f3f3f", d, o0 + j * TAM_MOVIMENTO)
        saida.append({"ultimo_quadro": q, "flags": fl, "vel_inicio": round(v0, 3), "vel_fim": round(v1, 3),
                      "angulo": round(ang, 3), "direcao": [round(x, 4) for x in resto[:3]],
                      "posicao_pol": [round(x, 3) for x in resto[3:]]})
    return saida


def regras_ik(d: bytes, ani: bytes, k_anim: int, cadeias: list[dict]) -> list[dict]:
    """As regras de IK da animação k (o campo +28 da descrição), no bloco do .ani dela."""
    anim = animacao.ler_descricoes(d)[k_anim]
    o_desc = struct.unpack_from("<i", d, 0x4C)[0] + k_anim * animacao.TAM_DESC
    u = struct.unpack_from("<I", d, o_desc + 28)[0]
    n, desl = u & 0xFF, u >> 8
    if not n:
        return []
    if anim.bloco == 0:
        raise ValueError(f"{anim.nome}: regras de IK fora de um bloco do .ani (não medido)")
    ini_bloco, fim_bloco = animacao.ler_blocos(d)[anim.bloco]
    saida = []
    for j in range(n):
        o = ini_bloco + desl + j * TAM_REGRA_IK
        if o + TAM_REGRA_IK > fim_bloco:
            raise ValueError(f"{anim.nome}: a regra de IK {j} passa do fim do bloco")
        idx, tipo, osso, cadeia, vaga, alt, raio, chao = struct.unpack_from("<ihhHHfff", ani, o)
        pos = struct.unpack_from("<3f", ani, o + 24)
        q = struct.unpack_from("<4f", ani, o + 36)
        a, b, c, e, contato = struct.unpack_from("<5f", ani, o + 64)
        # o índice não é a ordem (0, 1, 2, 3 no policial; 0, 0, 0, 0 no a_RunN da Alyx): a conferência é o tipo e a cadeia
        if tipo not in TIPOS_IK or cadeia >= max(1, len(cadeias)):
            raise ValueError(f"{anim.nome}: a regra de IK {j} em 0x{o:X} tem tipo {tipo} e cadeia {cadeia}")
        saida.append({"indice": idx, "tipo":TIPOS_IK.get(tipo, tipo), "cadeia": cadeias[cadeia]["nome"] if cadeia < len(cadeias) else cadeia,
                      "vaga": vaga, "altura": round(alt, 3), "raio": round(raio, 3), "chao": round(chao, 3),
                      "posicao": [round(x, 3) for x in pos], "quaternion": [round(x, 5) for x in q],
                      "comeco": round(a, 4), "pico": round(b, 4), "cauda": round(c, 4), "fim": round(e, 4),
                      "contato": round(contato, 4)})
    return saida


def converter(nome: str, pasta: Path | None = None, destino: Path | None = None) -> dict:
    """Grava 03_CONVERTIDO/sequencias/<nome>.json: os parâmetros, as cadeias de IK, as sequências e, por animação,
    o movimento e as regras de IK."""
    pasta = pasta or config.ARQUIVOS / "zip0_xbox" / "models"
    d = (pasta / f"{nome}.mdl").read_bytes()
    ani_arq = pasta / f"{nome}.ani"
    ani = ani_arq.read_bytes() if ani_arq.exists() else b""
    ossos = [o.nome for o in ler_ossos(d)]
    cadeias = cadeias_ik(d, ossos)
    anims = animacao.ler_descricoes(d)
    por_anim = {}
    for k, a in enumerate(anims):
        mov = movimento(d, k)
        ik = regras_ik(d, ani, k, cadeias) if ani else []
        if mov or ik:
            por_anim[a.nome] = {"quadros": a.quadros, "fps": a.fps, "movimento": mov, "ik": ik}
    seqs = ler_sequencias(d)
    saida = {"modelo": nome, "parametros": parametros_de_pose(d), "cadeias_ik": cadeias, "sequencias": seqs,
             "animacoes": por_anim,
             "_leia": "tools/hl2/sequencias.py: as sequências do .mdl do Xbox (atividade, mistura, camadas, eventos) e, "
                      "por animação, o movimento (polegadas) e as regras de IK (em ciclo)."}
    destino = destino or config.CONVERTIDO / "sequencias" / f"{nome}.json"
    destino.parent.mkdir(parents=True, exist_ok=True)
    destino.write_text(json.dumps(saida, ensure_ascii=False, indent=0), encoding="utf-8")
    return {"modelo": nome, "sequencias": len(seqs), "com_atividade": sum(1 for s in seqs if s["atividade"]),
            "misturas": sum(1 for s in seqs if len(s["mistura"]["animacoes"]) > 1),
            "com_camadas": sum(1 for s in seqs if s["camadas"]), "animacoes_com_movimento": sum(1 for a in por_anim.values() if a["movimento"]),
            "animacoes_com_ik": sum(1 for a in por_anim.values() if a["ik"]), "destino": destino.as_posix()}


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    for nome in argv[1:]:
        print(json.dumps(converter(nome), ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
