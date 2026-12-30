"""O FBX de teste com pré-rotação, pós-rotação e ordem de rotação, lido pelo importador do Blender (DT-118).

O Blender não grava PreRotation, PostRotation nem RotationOrder (o Mixamo grava). Para conferir o leitor próprio
(Ps2Fbx) nessas propriedades, este script:
1. copia o FBX binário 7.4 do personagem de teste (exporta_fbx.py) e põe no osso "braco" RotationActive = 1,
   RotationOrder = 4 (ZXY), PreRotation = (20, -10, 5) e PostRotation = (0, 15, 0); no clipe "andar", a curva X da
   rotação do braço passa a valer 25 graus (com o giro em Z, a ordem dos eixos muda a pose);
2. importa essa cópia pelo importador FBX do Blender e exporta como .glb (glTF 2.0), a referência do teste.

Uso (sem janela):
  blender --background --factory-startup --python tools/ps2_personagem/fbx_prerotacao.py -- <entrada.fbx> <saida.fbx> <saida.glb>
"""
import struct
import sys

import bpy


class Elem:
    def __init__(self, nome, props, filhos, sentinela):
        self.nome, self.props, self.filhos, self.sentinela = nome, props, filhos, sentinela


def ler(d):
    """Os elementos do FBX 7.4 (deslocamentos de 32 bits); as propriedades ficam em bytes, como vieram."""
    if d[:23] != b"Kaydara FBX Binary  \x00\x1a\x00" or struct.unpack("<I", d[23:27])[0] >= 7500:
        raise SystemExit("o script lê só o FBX binário 7.4 (como o Blender grava)")

    def prop(o):
        t = d[o:o + 1]
        tam = {b"Y": 2, b"C": 1, b"I": 4, b"F": 4, b"D": 8, b"L": 8}.get(t)
        if tam:
            return d[o:o + 1 + tam], o + 1 + tam
        if t in (b"S", b"R"):
            n = struct.unpack("<I", d[o + 1:o + 5])[0]
            return d[o:o + 5 + n], o + 5 + n
        n = struct.unpack("<I", d[o + 9:o + 13])[0]  # arrays: contagem, codificação, bytes
        return d[o:o + 13 + n], o + 13 + n

    def elem(o):
        fim, nprops, _ = struct.unpack("<III", d[o:o + 12])
        n = d[o + 12]
        if fim == 0:
            return None, o + 13
        nome = d[o + 13:o + 13 + n]
        o += 13 + n
        props = []
        for _ in range(nprops):
            p, o = prop(o)
            props.append(p)
        filhos, sentinela = [], False
        while o < fim:
            e, o = elem(o)
            if e is None:
                sentinela = True
                break
            filhos.append(e)
        return Elem(nome, props, filhos, sentinela), fim

    o, raiz = 27, []
    while True:
        e, o = elem(o)
        if e is None:
            break
        raiz.append(e)
    return d[:27], raiz, d[o - 13:]


def escrever(cab, raiz, cauda):
    saida = bytearray(cab)

    def elem(e):
        ini = len(saida)
        saida.extend(b"\0" * 12)
        saida.append(len(e.nome))
        saida.extend(e.nome)
        p0 = len(saida)
        for p in e.props:
            saida.extend(p)
        plen = len(saida) - p0
        for f in e.filhos:
            elem(f)
        if e.sentinela:
            saida.extend(b"\0" * 13)
        saida[ini:ini + 12] = struct.pack("<III", len(saida), len(e.props), plen)

    for e in raiz:
        elem(e)
    saida.extend(cauda)
    return bytes(saida)


def s(txt):
    b = txt.encode()
    return b"S" + struct.pack("<I", len(b)) + b


def p(nome, tipo, rotulo, valores):
    return Elem(b"P", [s(nome), s(tipo), s(rotulo), s("")] + valores, [], False)


def i32(v):
    return b"I" + struct.pack("<i", v)


def f64(v):
    return b"D" + struct.pack("<d", v)


def floats(vs):
    dados = struct.pack("<%df" % len(vs), *vs)
    return b"f" + struct.pack("<III", len(vs), 0, len(dados)) + dados


def nome_de(e):
    return e.props[1][5:].split(b"\x00\x01")[0] if len(e.props) > 1 and e.props[1][:1] == b"S" else b""


def id_de(e):
    return struct.unpack("<q", e.props[0][1:9])[0]


args = sys.argv[sys.argv.index("--") + 1:]
entrada, saida_fbx, saida_glb = args
cab, raiz, cauda = ler(open(entrada, "rb").read())
objetos = next(e for e in raiz if e.nome == b"Objects")
conexoes = [(c.props[0][5:], struct.unpack("<q", c.props[1][1:9])[0], struct.unpack("<q", c.props[2][1:9])[0],
             c.props[3][5:] if len(c.props) > 3 else b"") for c in next(e for e in raiz if e.nome == b"Connections").filhos]
por_id = {id_de(e): e for e in objetos.filhos}

braco = next(e for e in objetos.filhos if e.nome == b"Model" and nome_de(e) == b"braco")
p70 = next(f for f in braco.filhos if f.nome == b"Properties70")
p70.filhos += [
    p("RotationActive", "bool", "", [i32(1)]),
    p("RotationOrder", "enum", "", [i32(4)]),
    p("PreRotation", "Vector3D", "Vector", [f64(20), f64(-10), f64(5)]),
    p("PostRotation", "Vector3D", "Vector", [f64(0), f64(15), f64(0)]),
]

# a curva X da rotação do braço no "andar": 25 graus em todas as chaves
pilha = next(e for e in objetos.filhos if e.nome == b"AnimationStack" and nome_de(e).endswith(b"|andar"))
camada = next(f for (t, f, pai, _) in conexoes if pai == id_de(pilha) and por_id[f].nome == b"AnimationLayer")
no_r = next(f for (t, f, pai, prop) in conexoes if pai == id_de(braco) and prop == b"Lcl Rotation"
            and any(f2 == f and p2 == camada for (_, f2, p2, _) in conexoes))
curva = por_id[next(f for (t, f, pai, prop) in conexoes if pai == no_r and prop == b"d|X")]
valores = next(f for f in curva.filhos if f.nome == b"KeyValueFloat")
n = struct.unpack("<I", valores.props[0][1:5])[0]
valores.props[0] = floats([25.0] * n)

open(saida_fbx, "wb").write(escrever(cab, raiz, cauda))

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=saida_fbx, anim_offset=0.0)  # sem empurrar a animação 1 quadro (o padrão é 1)
bpy.ops.export_scene.gltf(filepath=saida_glb, export_format="GLB", export_animation_mode="ACTIONS")
