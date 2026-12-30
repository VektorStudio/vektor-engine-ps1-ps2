"""Lê a captura de um quadro do PS2 (host:quadro.bin, M13 de 09/11) e conta o que o quadro mandou.

O arquivo vem da engine (engines/ps2/modelo3d/src/captura.c). O cabeçalho tem 16 bytes:
"PS2Q", a versão, o caminho (1 = VIF1, 0 = GIF) e o quadro. Depois vem cada tag de DMA na ordem em que o DMA anda,
com os 16 bytes da tag e os qwc qwords de dados.

O caminho da VIF1 (o desenho pela VU1):
  - nas 2 palavras de cima de cada tag e nos dados ficam os comandos VIF;
  - os UNPACK levam os vértices para a VU1;
  - o MSCAL roda o microprograma;
  - o DIRECT passa pacotes prontos ao GIF.
Os triângulos que a VU1 monta (o XGKICK) não estão na cadeia: o relatório diz quantos vértices subiram e quantas vezes o
microprograma rodou.

O caminho do GIF (o desenho pelo EE): os dados são os pacotes do GIF.

Dos pacotes do GIF saem:
  - os PRIM (o tipo de cada primitiva);
  - os vértices (cada XYZ2 que dispara o desenho);
  - os registradores A+D, por nome. Do TEX0 vem cada textura usada (o endereço, o formato, o tamanho e a paleta).

Uso:
    python tools/ps2debug/quadro.py <quadro.bin> [--json saida.json] [--tags]
O código de saída é 0 se o arquivo é uma captura inteira (o cabeçalho certo, todas as tags e o END no fim).
"""
from __future__ import annotations

import argparse
import json
import struct
import sys
from collections import Counter
from pathlib import Path

PRIMS = ["ponto", "linha", "faixa de linhas", "triangulo", "faixa de triangulos", "leque de triangulos", "sprite", "proibido"]
PSM = {0x00: "PSMCT32", 0x01: "PSMCT24", 0x02: "PSMCT16", 0x0A: "PSMCT16S", 0x13: "PSMT8", 0x14: "PSMT4", 0x1B: "PSMT8H",
       0x24: "PSMT4HL", 0x2C: "PSMT4HH", 0x30: "PSMZ32", 0x31: "PSMZ24", 0x32: "PSMZ16", 0x3A: "PSMZ16S"}
# os registradores que o A+D escreve (GS User's Manual, a tabela dos registradores gerais)
REGS_AD = {0x00: "PRIM", 0x01: "RGBAQ", 0x02: "ST", 0x03: "UV", 0x04: "XYZF2", 0x05: "XYZ2", 0x06: "TEX0_1", 0x07: "TEX0_2",
           0x08: "CLAMP_1", 0x09: "CLAMP_2", 0x0A: "FOG", 0x0C: "XYZF3", 0x0D: "XYZ3", 0x14: "TEX1_1", 0x15: "TEX1_2",
           0x16: "TEX2_1", 0x17: "TEX2_2", 0x18: "XYOFFSET_1", 0x19: "XYOFFSET_2", 0x1A: "PRMODECONT", 0x1B: "PRMODE",
           0x1C: "TEXCLUT", 0x22: "SCANMSK", 0x34: "MIPTBP1_1", 0x35: "MIPTBP1_2", 0x36: "MIPTBP2_1", 0x37: "MIPTBP2_2",
           0x3B: "TEXA", 0x3D: "FOGCOL", 0x3F: "TEXFLUSH", 0x40: "SCISSOR_1", 0x41: "SCISSOR_2", 0x42: "ALPHA_1", 0x43: "ALPHA_2",
           0x44: "DIMX", 0x45: "DTHE", 0x46: "COLCLAMP", 0x47: "TEST_1", 0x48: "TEST_2", 0x49: "PABE", 0x4A: "FBA_1", 0x4B: "FBA_2",
           0x4C: "FRAME_1", 0x4D: "FRAME_2", 0x4E: "ZBUF_1", 0x4F: "ZBUF_2", 0x50: "BITBLTBUF", 0x51: "TRXPOS", 0x52: "TRXREG",
           0x53: "TRXDIR", 0x54: "HWREG", 0x60: "SIGNAL", 0x61: "FINISH", 0x62: "LABEL"}
# os registradores do GIFtag no modo PACKED (o número de 4 bits do REGS)
REGS_GIF = {0x0: "PRIM", 0x1: "RGBAQ", 0x2: "ST", 0x3: "UV", 0x4: "XYZF2", 0x5: "XYZ2", 0x6: "TEX0_1", 0x7: "TEX0_2",
            0x8: "CLAMP_1", 0x9: "CLAMP_2", 0xA: "FOG", 0xC: "XYZF3", 0xD: "XYZ3", 0xE: "A+D", 0xF: "NOP"}
IDS_DMA = {0: "REFE", 1: "CNT", 2: "NEXT", 3: "REF", 4: "REFS", 5: "CALL", 6: "RET", 7: "END"}
VIF = {0x00: "NOP", 0x01: "STCYCL", 0x02: "OFFSET", 0x03: "BASE", 0x04: "ITOP", 0x05: "STMOD", 0x06: "MSKPATH3", 0x07: "MARK",
       0x10: "FLUSHE", 0x11: "FLUSH", 0x13: "FLUSHA", 0x14: "MSCAL", 0x15: "MSCALF", 0x17: "MSCNT", 0x20: "STMASK",
       0x30: "STROW", 0x31: "STCOL", 0x4A: "MPG", 0x50: "DIRECT", 0x51: "DIRECTHL"}
UNPACK = {0x0: "S-32", 0x1: "S-16", 0x2: "S-8", 0x4: "V2-32", 0x5: "V2-16", 0x6: "V2-8", 0x8: "V3-32", 0x9: "V3-16", 0xA: "V3-8",
          0xC: "V4-32", 0xD: "V4-16", 0xE: "V4-8", 0xF: "V4-5"}


def ler(caminho: Path) -> dict:
    """As tags do arquivo: [{id, qwc, endereco, vif (2 palavras), dados (bytes)}] e o cabeçalho."""
    b = caminho.read_bytes()
    if len(b) < 16 or b[:4] != b"PS2Q":
        raise ValueError(f"{caminho}: não é uma captura do PS2 (falta o PS2Q no começo)")
    versao, tte, quadro = struct.unpack_from("<III", b, 4)
    if versao != 1:
        raise ValueError(f"{caminho}: versão {versao} (este leitor conhece a 1)")
    tags, pos, fim = [], 16, False
    while pos < len(b):
        if pos + 16 > len(b):
            raise ValueError(f"tag {len(tags)} cortada no fim do arquivo")
        lo, hi, w2, w3 = struct.unpack_from("<IIII", b, pos)
        qwc, id_ = lo & 0xFFFF, (lo >> 28) & 7
        dados = b[pos + 16: pos + 16 + qwc * 16]
        if len(dados) != qwc * 16:
            raise ValueError(f"tag {len(tags)}: faltam dados ({len(dados)} de {qwc * 16} bytes)")
        tags.append({"id": id_, "qwc": qwc, "endereco": hi & 0x7FFFFFFF, "vif": (w2, w3), "dados": dados})
        pos += 16 + qwc * 16
        if id_ in (7, 0):
            fim = True
            break
    if not fim:
        raise ValueError("a cadeia acabou sem o END (ou o REFE)")
    if pos != len(b):
        raise ValueError(f"sobram {len(b) - pos} bytes depois do END")
    return {"versao": versao, "vif1": bool(tte), "quadro": quadro, "tags": tags, "bytes": len(b)}


class Gif:
    """Os pacotes do GIF: as primitivas, os vértices, os registradores e as texturas."""

    def __init__(self) -> None:
        self.pacotes = 0
        self.prims: Counter = Counter()
        self.vertices = 0
        self.regs: Counter = Counter()
        self.texturas: dict[int, dict] = {}
        self.imagem_qwords = 0

    def _prim(self, v: int) -> None:
        self.prims[PRIMS[v & 7]] += 1

    def _tex0(self, v: int) -> None:
        if v in self.texturas:
            self.texturas[v]["usos"] += 1
            return
        self.texturas[v] = {"tbp": v & 0x3FFF, "tbw": (v >> 14) & 0x3F, "psm": PSM.get((v >> 20) & 0x3F, hex((v >> 20) & 0x3F)),
                            "largura": 1 << ((v >> 26) & 0xF), "altura": 1 << ((v >> 30) & 0xF), "cbp": (v >> 37) & 0x3FFF,
                            "cpsm": PSM.get((v >> 51) & 0xF, hex((v >> 51) & 0xF)), "usos": 1}

    def _reg(self, nome: str, v: int) -> None:
        self.regs[nome] += 1
        if nome == "PRIM":
            self._prim(v)
        elif nome in ("XYZ2", "XYZF2"):
            self.vertices += 1
        elif nome.startswith("TEX0"):
            self._tex0(v)

    def andar(self, d: bytes) -> None:
        """Os pacotes de um trecho de dados do GIF (qwords inteiros)."""
        q, n = 0, len(d) // 16
        while q < n:
            lo, hi = struct.unpack_from("<QQ", d, q * 16)
            q += 1
            self.pacotes += 1
            nloop, pre, prim, flg, nreg = lo & 0x7FFF, (lo >> 46) & 1, (lo >> 47) & 0x7FF, (lo >> 58) & 3, (lo >> 60) & 0xF
            nreg = nreg or 16
            regs = [(hi >> (4 * i)) & 0xF for i in range(nreg)]
            if pre:
                self._reg("PRIM", prim)
            if flg == 0:  # PACKED
                for _ in range(nloop):
                    for r in regs:
                        if q >= n:
                            return
                        a, b = struct.unpack_from("<QQ", d, q * 16)
                        q += 1
                        if r == 0xE:
                            self._reg(REGS_AD.get(b & 0xFF, f"0x{b & 0xFF:02X}"), a)
                        elif r == 0xF:
                            continue
                        elif r == 0x0:
                            self._reg("PRIM", a & 0x7FF)
                        elif r == 0x6 or r == 0x7:
                            self._reg(REGS_GIF[r], a)
                        else:
                            self._reg(REGS_GIF.get(r, f"0x{r:X}"), a)
            elif flg == 1:  # REGLIST: 64 bits por registrador, em qwords inteiros
                total = nloop * nreg
                palavras = [struct.unpack_from("<Q", d, (q * 16) + 8 * i)[0] for i in range(min(total, (n - q) * 2))]
                for i, v in enumerate(palavras):
                    r = regs[i % nreg]
                    if r not in (0xE, 0xF):
                        self._reg(REGS_GIF.get(r, f"0x{r:X}"), v)
                q += (total + 1) // 2
            else:  # IMAGE: a textura que sobe
                self.imagem_qwords += nloop
                q += nloop


def relatorio(cap: dict, listar_tags: bool = False) -> dict:
    """O que o quadro mandou: as tags de DMA, os comandos VIF e os pacotes do GIF."""
    ids = Counter(IDS_DMA[t["id"]] for t in cap["tags"])
    vif: Counter = Counter()
    unpack: Counter = Counter()
    mscal: Counter = Counter()
    vertices_vu1 = 0
    gif = Gif()
    direct = bytearray()
    linhas_tags = []
    if cap["vif1"]:
        palavras: list[int] = []
        for t in cap["tags"]:
            palavras += list(t["vif"])
            palavras += list(struct.unpack(f"<{t['qwc'] * 4}I", t["dados"]))
        i = 0
        while i < len(palavras):
            c = palavras[i]
            cmd, num, imm = (c >> 24) & 0x7F, (c >> 16) & 0xFF, c & 0xFFFF
            i += 1
            if cmd >= 0x60:
                vn, vl = (cmd >> 2) & 3, cmd & 3
                elems = num or 256
                bits, comps = (16, 1) if vl == 3 else (32 >> vl, vn + 1)
                falta = (elems * comps * bits // 8 + 3) // 4
                unpack[UNPACK.get(cmd & 0xF, hex(cmd & 0xF))] += 1
                vif["UNPACK"] += 1
                vertices_vu1 += elems
                i += falta
                continue
            nome = VIF.get(cmd, f"0x{cmd:02X}")
            vif[nome] += 1
            if cmd in (0x14, 0x15):
                mscal[imm] += 1
            elif cmd == 0x20:
                i += 1
            elif cmd in (0x30, 0x31):
                i += 4
            elif cmd == 0x4A:
                i += (num or 256) * 2
            elif cmd in (0x50, 0x51):
                qw = imm or 65536
                pedaco = palavras[i: i + qw * 4]
                direct += struct.pack(f"<{len(pedaco)}I", *pedaco)
                i += qw * 4
        gif.andar(bytes(direct))
    else:
        gif.andar(b"".join(t["dados"] for t in cap["tags"]))
    if listar_tags:
        for k, t in enumerate(cap["tags"]):
            linhas_tags.append(f"{k:6d} {IDS_DMA[t['id']]:5s} qwc {t['qwc']:5d} end 0x{t['endereco']:08X} vif {t['vif'][0]:08X} {t['vif'][1]:08X}")
    return {
        "quadro": cap["quadro"], "caminho": "VIF1 (VU1)" if cap["vif1"] else "GIF (EE)", "bytes": cap["bytes"],
        "tags": len(cap["tags"]), "tags_por_tipo": dict(ids), "qwords": sum(t["qwc"] for t in cap["tags"]),
        "vif": dict(vif), "unpack": dict(unpack), "vertices_para_vu1": vertices_vu1,
        "mscal": {str(k): v for k, v in sorted(mscal.items())}, "direct_qwords": len(direct) // 16,
        "gif_pacotes": gif.pacotes, "primitivas": dict(gif.prims), "vertices_gif": gif.vertices, "registradores": dict(gif.regs),
        "imagem_qwords": gif.imagem_qwords, "texturas": list(gif.texturas.values()), "lista_tags": linhas_tags,
    }


def texto(r: dict) -> str:
    o = [f"Quadro {r['quadro']} pelo caminho {r['caminho']}: {r['tags']} tags de DMA, {r['qwords']} qwords, {r['bytes']} bytes",
         "  tags: " + ", ".join(f"{k} {v}" for k, v in sorted(r["tags_por_tipo"].items()))]
    if r["vif"]:
        o.append("  VIF: " + ", ".join(f"{k} {v}" for k, v in sorted(r["vif"].items(), key=lambda x: -x[1])))
        o.append(f"  para a VU1: {r['vertices_para_vu1']} elementos pelo UNPACK (" + ", ".join(f"{k} {v}" for k, v in sorted(r["unpack"].items())) + ")")
        o.append("  o microprograma (MSCAL por endereço): " + (", ".join(f"{k}: {v}" for k, v in r["mscal"].items()) or "nenhum"))
        o.append(f"  pelo DIRECT ao GIF: {r['direct_qwords']} qwords (os triângulos que a VU1 monta pelo XGKICK não passam na cadeia)")
    o.append(f"  GIF: {r['gif_pacotes']} pacotes, {r['vertices_gif']} vértices, " +
             (", ".join(f"{k} {v}" for k, v in sorted(r["primitivas"].items())) or "nenhuma primitiva") +
             (f", {r['imagem_qwords']} qwords de imagem" if r["imagem_qwords"] else ""))
    if r["registradores"]:
        o.append("  registradores: " + ", ".join(f"{k} {v}" for k, v in sorted(r["registradores"].items(), key=lambda x: -x[1])))
    for t in r["texturas"]:
        o.append(f"  textura em {t['tbp']} ({t['psm']}, {t['largura']}x{t['altura']}, paleta em {t['cbp']} {t['cpsm']}): {t['usos']} uso(s)")
    o += r["lista_tags"]
    return "\n".join(o)


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description="Lê a captura de um quadro do PS2 (host:quadro.bin)")
    ap.add_argument("arquivo", type=Path)
    ap.add_argument("--json", type=Path, help="grava o relatório em JSON")
    ap.add_argument("--tags", action="store_true", help="lista cada tag de DMA")
    a = ap.parse_args(argv)
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")  # (o console do Windows trocava os acentos)
    try:
        r = relatorio(ler(a.arquivo), a.tags)
    except (OSError, ValueError, struct.error) as e:
        print(f"ERRO: {e}")
        return 1
    print(texto(r))
    if a.json:
        a.json.write_text(json.dumps(r, ensure_ascii=False, indent=1), encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())
