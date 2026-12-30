"""O ELF do jogo (build/MAIN.ELF): os símbolos (para dar nome a um endereço) e as seções de código (para conferir se o
ELF é mesmo o do jogo que está rodando: o código na RAM tem de ser igual)."""
from __future__ import annotations

import bisect
import struct
from dataclasses import dataclass
from pathlib import Path


@dataclass
class Simbolo:
    nome: str
    endereco: int
    tamanho: int
    funcao: bool


@dataclass
class Secao:
    nome: str
    endereco: int
    dados: bytes
    codigo: bool


class Elf:
    def __init__(self, caminho: Path, minimo: int = 0x80000000):
        """minimo: o menor endereço de símbolo aceito (o PS1 roda em 80000000h; o depurador do PS2 passa 0)."""
        self.caminho = Path(caminho)
        d = self.caminho.read_bytes()
        if d[:4] != b"\x7fELF" or d[4] != 1 or d[5] != 1:
            raise ValueError(f"{caminho} não é um ELF de 32 bits little-endian")
        e_shoff, = struct.unpack_from("<I", d, 0x20)
        e_shentsize, e_shnum, e_shstrndx = struct.unpack_from("<HHH", d, 0x2E)
        cab = [struct.unpack_from("<IIIIIIIIII", d, e_shoff + i * e_shentsize) for i in range(e_shnum)]
        nomes_off = cab[e_shstrndx][4]

        def nome(off: int, base: int) -> str:
            fim = d.index(b"\0", base + off)
            return d[base + off:fim].decode("latin-1")

        self.secoes: list[Secao] = []
        simtab = None
        for c in cab:
            n = nome(c[0], nomes_off)
            tipo, flags, addr, off, tam = c[1], c[2], c[3], c[4], c[5]
            if tipo == 1 and flags & 2 and tam:  # PROGBITS carregada na memória
                self.secoes.append(Secao(n, addr, d[off:off + tam], bool(flags & 4)))
            if tipo == 2:
                simtab = c
        self.simbolos: list[Simbolo] = []
        if simtab is not None:
            strtab = cab[simtab[6]]
            for k in range(simtab[5] // 16):
                st_name, st_value, st_size, st_info, _, st_shndx = struct.unpack_from("<IIIBBH", d, simtab[4] + k * 16)
                tipo = st_info & 0xF
                if st_name == 0 or st_value < minimo or tipo not in (0, 1, 2):
                    continue
                self.simbolos.append(Simbolo(nome(st_name, strtab[4]), st_value, st_size, tipo == 2))
        self.simbolos.sort(key=lambda s: s.endereco)
        self._enderecos = [s.endereco for s in self.simbolos]
        self._por_nome = {s.nome: s for s in self.simbolos}

    def nome_de(self, endereco: int) -> str | None:
        """'funcao+0x1C' para um endereço dentro de uma função (ou depois do último símbolo, sem passar de 64 KB)."""
        i = bisect.bisect_right(self._enderecos, endereco) - 1
        while i >= 0:
            s = self.simbolos[i]
            if s.funcao or s.tamanho:
                dentro = endereco < s.endereco + s.tamanho if s.tamanho else endereco - s.endereco < 0x10000
                if not dentro:
                    return None
                off = endereco - s.endereco
                return s.nome + (f"+0x{off:X}" if off else "")
            i -= 1
        return None

    def endereco_de(self, nome: str) -> int | None:
        s = self._por_nome.get(nome)
        return s.endereco if s else None

    def codigo(self) -> list[Secao]:
        return [s for s in self.secoes if s.codigo]

    def dentro_do_codigo(self, endereco: int) -> bool:
        return any(s.endereco <= endereco < s.endereco + len(s.dados) for s in self.codigo())

    def limites(self) -> dict[str, int]:
        """Os símbolos do linker que interessam ao diagnóstico (fim das variáveis, pilha), quando existem."""
        return {n: s.endereco for n, s in self._por_nome.items() if n in ("_end", "__bss_end", "_bss_end", "__heap_start", "_stack_top", "__stack_top", "_text_end")}
