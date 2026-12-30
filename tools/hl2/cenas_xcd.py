"""HL7 (lado do PC): as cenas coreografadas do Half-Life 2 do Xbox (scenes/*.xcd, "xvcd") lidas para o PS2.

O .xcd é a cena do .vcd do PC gravada em binário com os textos dentro (decifrado em 21/11/2026 contra
eli_lab/al_pickuptoss.xcd e conferido lendo os 1.837 arquivos do disco até o fim das cenas):

  cena:    "xvcd", u8 versão (1), u32 (o CRC do texto), u16 eventos da cena + eventos, u16 atores + atores
  ator:    nome\\0, u16 canais + canais, u8 ativo
  canal:   nome\\0, u16 eventos + eventos, u8 ativo
  evento:  u8 tipo, nome\\0, f32 início, f32 fim, parâmetro\\0, parâmetro2\\0,
           a rampa (u32 n, n x (f32 tempo, f32 valor)),
           as flags, a distância até o alvo e duas listas de marcas (ver abaixo),
           duas listas de marcas absolutas (u16 n, n x (nome\\0, f32)),
           no gesto (6) a duração da sequência (f32),
           u8 (a marca relativa em uso), as trilhas de rosto (u16 n, n x trilha),
           no laço (12) u8 vezes, na fala (5) u8 tipo da legenda, token\\0, u8 flags
  trilha:  nome\\0, u8 ativa, u8 combo, f32 mínimo, f32 máximo, u16 n, n x (f32, f32) e, com o combo, outra lista igual
  fim:     a rampa da cena (u32 n, n x (f32, f32)) e zeros até o fim do setor
Os "11 bytes" do evento depois da rampa: u8 x2 (flags), f32 distância até o alvo, u8 (1 nas falas), e duas listas de
marcas (u16 n, n x (nome\\0, f32)): as de tempo (as palavras da fala) e as relativas (as palavras do rosto).
Conferido em 21/11: as 1.837 cenas leem até o fim com o resto só de zeros, e a duração de 368 falas das cenas bate com a
do som convertido (mediana de 0,001 s).

Os tipos são os do Source: 1 seção, 2 expressão, 3 olhar, 4 andar até, 5 fala, 6 gesto, 7 sequência, 8 virar o rosto,
9 gatilho, 10 animação do rosto, 11 subcena, 12 laço, 13 interrupção, 14 ponto de parada, 15 respostas, 16 genérico.

Para o PS2 sai o roteiro da cena: cada ator, cada canal e cada evento com o tipo, o nome, o começo, o fim e os
parâmetros (a fala com o script de som; o olhar e o virar com o alvo; o gesto e a sequência com o nome da animação).
As trilhas do rosto são lidas e contadas, mas não vão (a boca fica parada, decisão do usuário).

Uso: python tools/hl2/cenas_xcd.py <cena.xcd relativa a scenes/> | --todas
Saída: 03_CONVERTIDO/cenas/<cena>.json
"""
from __future__ import annotations

import json
import struct
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config

TIPOS = {1: "secao", 2: "expressao", 3: "olhar", 4: "andar_ate", 5: "fala", 6: "gesto", 7: "sequencia", 8: "virar",
         9: "gatilho", 10: "rosto", 11: "subcena", 12: "laco", 13: "interrupcao", 14: "parada", 15: "respostas",
         16: "generico"}
FALA, GESTO, LACO = 5, 6, 12


class Leitor:
    def __init__(self, d: bytes, i: int = 0) -> None:
        self.d, self.i = d, i

    def u8(self) -> int:
        v = self.d[self.i]
        self.i += 1
        return v

    def u16(self) -> int:
        v = struct.unpack_from("<H", self.d, self.i)[0]
        self.i += 2
        return v

    def u32(self) -> int:
        v = struct.unpack_from("<I", self.d, self.i)[0]
        self.i += 4
        return v

    def f32(self) -> float:
        v = struct.unpack_from("<f", self.d, self.i)[0]
        self.i += 4
        return v

    def texto(self) -> str:
        j = self.d.index(b"\0", self.i)
        s = self.d[self.i:j].decode("latin1")
        self.i = j + 1
        return s

    def pares(self, n: int) -> list[tuple[float, float]]:
        return [(round(self.f32(), 4), round(self.f32(), 4)) for _ in range(n)]


def _marcas(r: Leitor) -> list[tuple[str, float]]:
    return [(r.texto(), round(r.f32(), 4)) for _ in range(r.u16())]


def _evento(r: Leitor) -> dict:
    tipo = r.u8()
    if tipo not in TIPOS:
        raise ValueError(f"tipo de evento {tipo} desconhecido em {r.i - 1:#x}")
    ev = {"tipo": TIPOS[tipo], "nome": r.texto(), "inicio": round(r.f32(), 4), "fim": round(r.f32(), 4),
          "param": r.texto(), "param2": r.texto()}
    rampa = r.u32()
    if rampa > 4096:
        raise ValueError(f"rampa de {rampa} pontos em {r.i - 4:#x}")
    ev["rampa"] = r.pares(rampa)
    flags = r.d[r.i:r.i + 2]
    r.i += 2
    ev["distancia_alvo"] = round(r.f32(), 4)
    fixos = r.d[r.i:r.i + 1]
    r.i += 1
    tempo = _marcas(r)
    relativas = _marcas(r)
    if any(flags) or any(fixos):
        ev["flags"] = (flags + fixos).hex()
    if tempo:
        ev["marcas_de_tempo"] = tempo
    if relativas:
        ev["marcas_relativas"] = relativas
    abs0, abs1 = _marcas(r), _marcas(r)
    if abs0 or abs1:
        ev["marcas"] = [abs0, abs1]
    if tipo == GESTO:
        ev["duracao_sequencia"] = round(r.f32(), 4)
    ev["marca_relativa"] = r.u8()
    trilhas = 0
    for _ in range(r.u16()):
        r.texto()
        r.u8()
        combo = r.u8()
        r.f32()
        r.f32()
        r.pares(r.u16())
        if combo:
            r.pares(r.u16())
        trilhas += 1
    if trilhas:
        ev["trilhas_do_rosto"] = trilhas
    if tipo == LACO:
        ev["vezes"] = r.u8()
    if tipo == FALA:
        ev["legenda_tipo"], ev["legenda_token"], ev["legenda_flags"] = r.u8(), r.texto(), r.u8()
    return ev


def _eventos(r: Leitor) -> list[dict]:
    return [_evento(r) for _ in range(r.u16())]


def ler(d: bytes) -> dict:
    if d[:4] != b"xvcd":
        raise ValueError("não é um xvcd")
    r = Leitor(d, 4)
    cena = {"versao": r.u8(), "crc": r.u32(), "eventos": _eventos(r), "atores": []}
    for _ in range(r.u16()):
        ator = {"nome": r.texto(), "canais": []}
        for _ in range(r.u16()):
            canal = {"nome": r.texto(), "eventos": _eventos(r)}
            canal["ativo"] = r.u8()
            ator["canais"].append(canal)
        ator["ativo"] = r.u8()
        cena["atores"].append(ator)
    cena["fim_dos_atores"] = r.i
    if r.i + 4 <= len(d):  # a rampa da cena inteira (u32 n, n x (f32, f32)); 0 em quase todas
        n = struct.unpack_from("<I", d, r.i)[0]
        if 0 < n <= 4096:
            r.i += 4
            cena["rampa"] = r.pares(n)
    cena["resto_nao_zero"] = sum(1 for b in d[r.i:] if b)
    return cena


def converter(rel: str) -> dict:
    origem = config.ARQUIVOS / "zip0_xbox" / "scenes" / rel
    cena = ler(origem.read_bytes())
    destino = config.CONVERTIDO / "cenas" / Path(rel).with_suffix(".json")
    destino.parent.mkdir(parents=True, exist_ok=True)
    destino.write_text(json.dumps(cena, indent=1, ensure_ascii=False), encoding="utf-8")
    return cena


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    if argv[1] != "--todas":
        c = converter(argv[1])
        print(json.dumps({k: v for k, v in c.items() if k != "atores"} | {"atores": [a["nome"] for a in c["atores"]]},
                         ensure_ascii=False))
        return 0
    base = config.ARQUIVOS / "zip0_xbox" / "scenes"
    ok, falhas = 0, []
    for f in sorted(base.rglob("*.xcd")):
        rel = f.relative_to(base).as_posix()
        try:
            converter(rel)
            ok += 1
        except Exception as erro:  # cada cena que não lê fica na lista com a causa
            falhas.append(f"{rel}: {type(erro).__name__}: {erro}")
    print(f"{ok} cenas lidas, {len(falhas)} falharam")
    for f in falhas[:20]:
        print("  " + f)
    return 1 if falhas else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
