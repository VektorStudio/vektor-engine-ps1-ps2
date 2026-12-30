"""HL6: as animações dos NPCs do Half-Life 2 do Xbox (o <modelo>_animations.mdl com o .ani).

Decifrado em 21/11/2026 no police_animations (268 animações, 156 sequências):
  - o cabeçalho do .mdl guarda em 0x48 dois u16 (as animações, as sequências) e em 0x4C o início das descrições;
  - a descrição tem 32 bytes: a base (negativa, volta ao cabeçalho), o nome relativo, os quadros por segundo (float),
    as flags (0x1 repete; 0x4 é de ajuste, somada a outra), o número de quadros, o movimento empacotado, o bloco e o
    deslocamento empacotados em +24 (o bloco no byte de baixo, o deslocamento nos 24 bits de cima) e um campo em +28;
  - os blocos do .ani: (contagem, deslocamento) empacotados em 0xB8; cada bloco é um par (início, fim) em bytes no .ani;
  - os dados de cada osso são os do PC: o osso (u8), as flags (u8), o próximo (s16, 0 = o último); depois a rotação
    (0x02 Quaternion48, 0x20 Quaternion64 ou 0x08 três ponteiros s16 para valores) e a posição (0x01 Vector48 ou 0x04
    três ponteiros); os valores são o RLE do Source (um par válidos/total, depois os valores em s16);
  - a rotação animada é um ângulo em radianos: valor x a escala da rotação do osso (+64 no osso de 160 bytes) + o ângulo
    de referência (+40); a posição: valor x a escala da posição (+52) + a posição de referência (+12). Na animação de
    ajuste (flag 0x4) não se soma a referência.
"""
from __future__ import annotations

import math
import struct
from dataclasses import dataclass
from pathlib import Path

from tools.hl2 import config
from tools.hl2.mdl import Osso, ler_ossos, _empacotado

TAM_DESC = 32
REPETE, AJUSTE, TUDO_ZERO = 0x1, 0x4, 0x20  # TUDO_ZERO: a animação não tem dados (o STUDIO_ALLZEROS do Source)
RAWPOS, RAWROT, ANIMPOS, ANIMROT, RAWROT2 = 0x01, 0x02, 0x04, 0x08, 0x20


@dataclass
class Animacao:
    nome: str
    fps: float
    flags: int
    quadros: int
    bloco: int
    deslocamento: int


@dataclass
class Escalas:
    rot: tuple
    rot_escala: tuple
    pos_escala: tuple


def ler_descricoes(d: bytes) -> list[Animacao]:
    n_anim, _n_seq = struct.unpack_from("<HH", d, 0x48)
    ini = struct.unpack_from("<i", d, 0x4C)[0]
    saida = []
    for k in range(n_anim):
        o = ini + k * TAM_DESC
        base, nome_rel, fps, flags, quadros = struct.unpack_from("<iifii", d, o)
        if base != -o:
            raise ValueError(f"a descrição {k} em 0x{o:X} não volta ao cabeçalho (base {base})")
        bloco_desl = struct.unpack_from("<I", d, o + 24)[0]
        nome = d[o + nome_rel:d.index(b"\0", o + nome_rel)].decode("latin-1")
        saida.append(Animacao(nome, fps, flags, quadros, bloco_desl & 0xFF, bloco_desl >> 8))
    return saida


def ler_blocos(d: bytes) -> list[tuple[int, int]]:
    n, o = _empacotado(d, 0xB8, 0)
    return [struct.unpack_from("<ii", d, o + 8 * k) for k in range(n)]


def escalas(d: bytes) -> list[Escalas]:
    n, o0 = _empacotado(d, 0x3C, 0)
    return [Escalas(struct.unpack_from("<3f", d, o0 + k * 160 + 40), struct.unpack_from("<3f", d, o0 + k * 160 + 64),
                    struct.unpack_from("<3f", d, o0 + k * 160 + 52)) for k in range(n)]


def _valor(a: bytes, o: int, quadro: int) -> int:
    """O valor do RLE do Source no quadro (ExtractAnimValue)."""
    k = quadro
    while True:
        valido, total = a[o], a[o + 1]
        if total == 0:
            return 0
        if total > k:
            break
        k -= total
        o += 2 * (valido + 1)
    i = k + 1 if valido > k else valido
    return struct.unpack_from("<h", a, o + 2 * i)[0]


def _q48(a: bytes, o: int):
    x, y, zw = struct.unpack_from("<HHH", a, o)
    qx, qy, qz = (x - 32768) / 32768.0, (y - 32768) / 16384.0 / 2.0, ((zw & 0x7FFF) - 16384) / 16384.0
    qw = math.sqrt(max(0.0, 1 - qx * qx - qy * qy - qz * qz))
    return (qx, qy, qz, -qw if zw & 0x8000 else qw)


def _q64(a: bytes, o: int):
    v = struct.unpack_from("<Q", a, o)[0]
    x, y, z = v & 0x1FFFFF, (v >> 21) & 0x1FFFFF, (v >> 42) & 0x1FFFFF
    qx, qy, qz = (x - 1048576) / 1048576.5, (y - 1048576) / 1048576.5, (z - 1048576) / 1048576.5
    qw = math.sqrt(max(0.0, 1 - qx * qx - qy * qy - qz * qz))
    return (qx, qy, qz, -qw if v >> 63 else qw)


def _v48(a: bytes, o: int):
    def meia(h):  # float16
        s, e, m = h >> 15, (h >> 10) & 0x1F, h & 0x3FF
        if e == 0:
            v = m / 1024.0 * 2.0 ** -14
        else:
            v = (1 + m / 1024.0) * 2.0 ** (e - 15)
        return -v if s else v
    return tuple(meia(h) for h in struct.unpack_from("<3H", a, o))


def angulo_para_quaternion(x: float, y: float, z: float):
    """O AngleQuaternion do Source (RadianEuler)."""
    sr, cr = math.sin(x * 0.5), math.cos(x * 0.5)
    sp, cp = math.sin(y * 0.5), math.cos(y * 0.5)
    sy, cy = math.sin(z * 0.5), math.cos(z * 0.5)
    return (sr * cp * cy - cr * sp * sy, cr * sp * cy + sr * cp * sy, cr * cp * sy - sr * sp * cy, cr * cp * cy + sr * sp * sy)


def pose(mdl_bytes: bytes, ani_bytes: bytes, anim: Animacao, quadro: int, ossos: list[Osso]) -> list[tuple]:
    """A pose (posição, quaternion) de cada osso no espaço do pai, no quadro pedido."""
    esc = escalas(mdl_bytes)
    blocos = ler_blocos(mdl_bytes)
    ajuste = bool(anim.flags & AJUSTE)
    saida = [(o.posicao, o.quaternion) if not ajuste else ((0.0, 0.0, 0.0), (0.0, 0.0, 0.0, 1.0)) for o in ossos]
    if anim.flags & TUDO_ZERO:
        return saida
    if anim.bloco == 0:
        raise ValueError(f"{anim.nome}: a animação dentro do .mdl (bloco 0) ainda não foi medida")
    o = blocos[anim.bloco][0] + anim.deslocamento
    a = ani_bytes
    while True:
        osso, flags, prox = struct.unpack_from("<BBh", a, o)
        if osso == 0xFF:
            break  # a animação sem nenhum osso (medido em 7 do policial: 0xFF, sem flags, sem próximo)
        p = o + 4
        e = esc[osso]
        pos, q = saida[osso]
        if flags & RAWROT:
            q = _q48(a, p); p += 6
        elif flags & RAWROT2:
            q = _q64(a, p); p += 8
        elif flags & ANIMROT:
            ptrs = struct.unpack_from("<3h", a, p)
            ang = [(_valor(a, p + ptrs[i], quadro) if ptrs[i] else 0) * e.rot_escala[i] + (0.0 if ajuste else e.rot[i]) for i in range(3)]
            q = angulo_para_quaternion(*ang)
            p += 6
        if flags & RAWPOS:
            pos = _v48(a, p); p += 6
        elif flags & ANIMPOS:
            ptrs = struct.unpack_from("<3h", a, p)
            pos = tuple((_valor(a, p + ptrs[i], quadro) if ptrs[i] else 0) * e.pos_escala[i] + (0.0 if ajuste else ossos[osso].posicao[i]) for i in range(3))
            p += 6
        saida[osso] = (pos, q)
        if prox == 0:
            break
        o += prox
    return saida


def exportar_clipe(modelo: str, nome_anim: str, poses_por_segundo: float, juntar: list[str]) -> dict:
    """Um clipe para a engine: as poses no espaço do pai, só dos ossos que ficam depois de juntar (os dedos), na taxa da
    regra do porte (animacao_npc.poses_por_segundo). O tamanho no PS2 é estimado com o quaternion em 4 x s16 e a
    posição em 3 x s16 por osso e pose."""
    import json

    from tools.hl2.mdl import juntar_ossos

    m, a, ossos, anims = carregar(modelo)
    anim = next(x for x in anims if x.nome == nome_anim)
    fica = juntar_ossos(ossos, juntar)
    mantidos = sorted({k for k in range(len(ossos)) if fica[k] == k})
    duracao = max(1, anim.quadros - 1) / anim.fps
    n_poses = max(1, round(duracao * poses_por_segundo) + (0 if anim.flags & REPETE else 1))
    poses = []
    for i in range(n_poses):
        quadro = min(anim.quadros - 1, round(i * (anim.quadros - 1) / max(1, n_poses - (0 if anim.flags & REPETE else 1))))
        p = pose(m, a, anim, quadro, ossos)
        poses.append([[round(v, 5) for v in p[k][0]] + [round(v, 6) for v in p[k][1]] for k in mantidos])
    saida = {"modelo": modelo, "animacao": nome_anim, "repete": bool(anim.flags & REPETE), "ajuste": bool(anim.flags & AJUSTE),
             "quadros_originais": anim.quadros, "fps_original": anim.fps, "poses_por_segundo": poses_por_segundo,
             "ossos": [{"nome": ossos[k].nome, "pai": (mantidos.index(ossos[k].pai) if ossos[k].pai in mantidos else -1)} for k in mantidos],
             "poses": poses, "bytes_no_ps2": len(poses) * len(mantidos) * (8 + 6),
             "_leia": "Cada pose: [x, y, z, qx, qy, qz, qw] por osso, no espaço do pai, em polegadas do Source (Z para cima)."}
    destino = config.CONVERTIDO / "animacoes" / modelo / f"{nome_anim}.json"
    destino.parent.mkdir(parents=True, exist_ok=True)
    destino.write_text(json.dumps(saida, ensure_ascii=False), encoding="utf-8")
    return saida


def carregar(nome: str):
    pasta = config.ARQUIVOS / "zip0_xbox" / "models"
    mdl_bytes = (pasta / f"{nome}.mdl").read_bytes()
    ani_bytes = (pasta / f"{nome}.ani").read_bytes()
    return mdl_bytes, ani_bytes, ler_ossos(mdl_bytes), ler_descricoes(mdl_bytes)
