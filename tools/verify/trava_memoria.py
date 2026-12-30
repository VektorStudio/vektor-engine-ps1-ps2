#!/usr/bin/env python3
"""ES1 (19/11/2026): a trava de memória no build.

Lê o fim de um ELF (o símbolo _end, _bss_end ou, num ELF sem símbolos, a última seção carregada) e recusa o
que não cabe no mapa do console. Nasceu da queda do ps2link da tela PRDS (18/11): o ELF passou do espaço que
o ps2link deixa antes da pilha (0xF8000), o malloc devolveu NULL e o console caiu com a TLB store exception;
o compilador e o linkfile do ps2link não reclamam disso.

Perfis (os números são os dos linkfiles do projeto, não estimativas):
  ps2link  o ps2link mora em 0x94000..0x100000 (ee/linkfile dele: bram de 432 KB, pilha de 32 KB no fim,
           _stack = 0xF8000); a memória dinâmica é o que sobra entre o _end e o _stack. Recusa quando sobra
           menos que --heap-min (o padrão é o do ps2link original que roda no console, medido com --medir).
  ps2      o jogo da engine (engines/ps2/modelo3d/linkfile, DT-105): o ELF termina antes da arena do nível
           (0x015F8000). O linkfile já tem o ASSERT; aqui vale para qualquer ELF, inclusive de fora do make.
  ps1      o jogo do PS1 (PSn00bSDK): o _bss_end antes do topo da pilha (0x801FFFF0) com --pilha-min livres.
           O pior caminho da pilha de verdade é o gate 'pilha' (ps1cli pilha); aqui é a trava grossa do build.

Uso:
  python tools/verify/trava_memoria.py ps2link build/PS2LINK.ELF
  python tools/verify/trava_memoria.py ps2 build/jogo.elf
  python tools/verify/trava_memoria.py ps1 build/MAIN.ELF --pilha-min 16384
  python tools/verify/trava_memoria.py ps2link X.ELF --medir     (só mostra os números, não recusa)
  python tools/verify/trava_memoria.py --autoteste               (ELFs de prova montados aqui: um cabe, um passa)
Saída 0 = cabe; 1 = não cabe (o build tem de parar); 2 = ELF ilegível.
"""
from __future__ import annotations

import argparse
import struct
import sys
from pathlib import Path

# os mapas (dos linkfiles; ver o docstring)
PS2LINK_INICIO = 0x00094000
PS2LINK_PILHA = 0x000F8000          # END_MAIN_REGION (0x100000) - _stack_size (32 KB)
# a memória dinâmica mínima do ps2link: a que o ps2link original deixa (o do pendrive, que roda no SCPH-90006), medida
# em 19/11 com --medir no ee/ps2link.elf montado do código do GitHub: fim 0xDE660, sobram 0x199A0 (102 KB). É o único
# número provado no console: com 0 KB (a tela PRDS com o pacote no .bss) o EE caiu; com os 61 KB da última versão da
# tela a TV ficou preta, sem a causa provada. O pico real do malloc do ps2link não foi medido: até medir, não menos que
# o original (para baixar, medir o pico no PCSX2 e anotar aqui o número e a data).
PS2LINK_HEAP_MIN = 0x000199A0       # 102 KB
PS2_ARENA = 0x015F8000              # engines/ps2/modelo3d/src/mapa.h, MAPA_ARENA_NIVEL
PS1_TOPO_PILHA = 0x801FFFF0         # o STACK_TOP do stack_guard.c
PS1_PILHA_MIN = 16 * 1024

SHF_ALLOC = 0x2
SHT_NOBITS = 8
SHT_SYMTAB = 2


class ElfIlegivel(Exception):
    pass


def ler_fim(dados: bytes) -> tuple[int, str]:
    """O fim do ELF de 32 bits little-endian (EE e R3000): (endereço, de onde veio)."""
    if dados[:4] != b"\x7fELF" or dados[4] != 1 or dados[5] != 1:
        raise ElfIlegivel("não é um ELF de 32 bits little-endian")
    phoff, shoff = struct.unpack_from("<II", dados, 0x1C)
    phentsize, phnum, shentsize, shnum, shstrndx = struct.unpack_from("<HHHHH", dados, 0x2A)
    if shoff == 0 or shnum == 0 or shoff + shnum * shentsize > len(dados):
        # 3) sem seções (o PS2LINK.ELF final): o fim do último segmento de carga (PT_LOAD), o que o carregador ocupa
        fim = 0
        for i in range(phnum):
            if phoff + (i + 1) * phentsize > len(dados):
                break
            tipo, _off, vaddr, _pa, _fs, memsz = struct.unpack_from("<IIIIII", dados, phoff + i * phentsize)
            if tipo == 1 and memsz and not 0x70000000 <= vaddr < 0x80000000:
                fim = max(fim, vaddr + memsz)
        if not fim:
            raise ElfIlegivel("sem seções e sem segmentos de carga")
        return fim, "último segmento de carga"
    secoes = []
    for i in range(shnum):
        nome, tipo, flags, addr, off, size, link, _info, _al, entsize = struct.unpack_from("<IIIIIIIIII", dados, shoff + i * shentsize)
        secoes.append((nome, tipo, flags, addr, off, size, link, entsize))
    strtab = secoes[shstrndx] if shstrndx < shnum else None

    def nome_secao(s) -> str:
        if not strtab:
            return ""
        ini = strtab[4] + s[0]
        return dados[ini:dados.index(b"\0", ini)].decode("latin-1")

    # 1) o símbolo: _end (ps2sdk) ou _bss_end (PSn00bSDK)
    for s in secoes:
        if s[1] != SHT_SYMTAB:
            continue
        nomes = secoes[s[6]]
        for k in range(s[5] // 16):
            st_nome, st_valor = struct.unpack_from("<II", dados, s[4] + k * 16)
            ini = nomes[4] + st_nome
            nome = dados[ini:dados.index(b"\0", ini)]
            if nome in (b"_end", b"_bss_end"):
                return st_valor, "símbolo " + nome.decode()
    # 2) sem símbolos (o ELF com strip): a última seção carregada na RAM principal (fora o scratchpad e a arena NOLOAD)
    fim = 0
    for s in secoes:
        if not s[2] & SHF_ALLOC or s[5] == 0:
            continue
        if nome_secao(s) in (".arena_nivel", ".spad") or 0x70000000 <= s[3] < 0x80000000:
            continue
        fim = max(fim, s[3] + s[5])
    if not fim:
        raise ElfIlegivel("nenhuma seção carregada")
    return fim, "última seção carregada"


def conferir(perfil: str, fim: int, heap_min: int = PS2LINK_HEAP_MIN, pilha_min: int = PS1_PILHA_MIN) -> tuple[bool, str]:
    if perfil == "ps2link":
        if fim < PS2LINK_INICIO:
            return False, f"o fim 0x{fim:X} está antes do começo do ps2link (0x{PS2LINK_INICIO:X}): ELF de outro mapa?"
        if fim > 0x00100000:
            return False, (f"o fim 0x{fim:X} passa de 0x100000: é o PS2LINK.ELF comprimido pelo ps2-packer? "
                           "confira o ee/ps2link.elf, o binário que roda")
        sobra = PS2LINK_PILHA - fim
        txt = f"fim 0x{fim:X}, pilha em 0x{PS2LINK_PILHA:X}: sobram {sobra // 1024} KB de memória dinâmica (mínimo {heap_min // 1024} KB)"
        return sobra >= heap_min, txt
    if perfil == "ps2":
        txt = f"fim 0x{fim:X}, arena do nível em 0x{PS2_ARENA:X}: folga de {(PS2_ARENA - fim) // 1024} KB"
        return fim <= PS2_ARENA, txt
    if perfil == "ps1":
        fim16 = (fim + 15) & ~15
        livre = PS1_TOPO_PILHA - fim16
        txt = f"fim 0x{fim:X}, topo da pilha em 0x{PS1_TOPO_PILHA:X}: {livre // 1024} KB para a pilha (mínimo {pilha_min // 1024} KB)"
        return livre >= pilha_min, txt
    raise ValueError(perfil)


def _elf_de_prova(fim: int, com_simbolo: bool) -> bytes:
    """Um ELF mínimo (cabeçalho, uma seção .bss até 'fim' e, se pedido, o símbolo _end) para o autoteste."""
    shstr = b"\0.bss\0.symtab\0.strtab\0.shstrtab\0"
    strtab = b"\0_end\0"
    sym = b"\0" * 16 + struct.pack("<IIIBBH", 1, fim, 0, 0x10, 0, 1)
    corpo = shstr + strtab + sym
    shoff = 52 + len(corpo)
    shoff += (-shoff) % 4
    def sh(nome, tipo, flags, addr, off, size, link=0, entsize=0):
        return struct.pack("<IIIIIIIIII", nome, tipo, flags, addr, off, size, link, 0, 4, entsize)
    base = 0x1000
    secoes = [sh(0, 0, 0, 0, 0, 0), sh(1, SHT_NOBITS, SHF_ALLOC | 1, base, 0, fim - base)]
    n_shstr = 4
    if com_simbolo:
        secoes += [sh(6, SHT_SYMTAB, 0, 0, 52 + len(shstr) + len(strtab), len(sym), 3, 16), sh(14, 3, 0, 0, 52 + len(shstr), len(strtab))]
    else:
        n_shstr = 2
    secoes.append(sh(22, 3, 0, 0, 52, len(shstr)))
    cab = b"\x7fELF\x01\x01\x01" + b"\0" * 9 + struct.pack("<HHIIIIIHHHHHH", 2, 8, 1, base, 0, shoff, 0, 52, 0, 0, 40, len(secoes), n_shstr)
    return cab + corpo + b"\0" * (shoff - 52 - len(corpo)) + b"".join(secoes)


def autoteste() -> list[str]:
    erros = []
    casos = [  # (perfil, fim, com símbolo, deve caber)
        ("ps2link", 0x000DE660, True, True),            # o original: sobram 102 KB
        ("ps2link", 0x000E8B40, True, False),           # a última tela PRDS: sobram 61 KB
        ("ps2link", 0x000F9000, False, False),          # a tela com o pacote no .bss (passou da pilha), sem símbolos
        ("ps2link", 0x01D05C60, True, False),           # o comprimido pelo ps2-packer
        ("ps2", 0x00400000, True, True),
        ("ps2", 0x015F9000, True, False),
        ("ps1", 0x80150000, True, True),
        ("ps1", 0x801FE000, True, False),               # 8 KB de pilha
    ]
    for perfil, fim, simb, espera in casos:
        lido, origem = ler_fim(_elf_de_prova(fim, simb))
        if lido != fim:
            erros.append(f"{perfil}: leu 0x{lido:X} ({origem}), esperava 0x{fim:X}")
            continue
        ok, txt = conferir(perfil, lido)
        if ok != espera:
            erros.append(f"{perfil} 0x{fim:X}: {'aceitou' if ok else 'recusou'} ({txt})")
    try:
        ler_fim(b"nao e elf")
        erros.append("aceitou um arquivo que não é ELF")
    except ElfIlegivel:
        pass
    return erros


def main() -> int:
    try:
        sys.stdout.reconfigure(encoding="utf-8")  # o texto tem acento; capturado no Windows, sairia em cp1252
    except (AttributeError, ValueError):
        pass
    ap =argparse.ArgumentParser(description="A trava de memória no build (ES1)")
    ap.add_argument("perfil", nargs="?", choices=("ps2link", "ps2", "ps1"))
    ap.add_argument("elf", nargs="?", type=Path)
    ap.add_argument("--heap-min", type=lambda s: int(s, 0), default=PS2LINK_HEAP_MIN)
    ap.add_argument("--pilha-min", type=lambda s: int(s, 0), default=PS1_PILHA_MIN)
    ap.add_argument("--medir", action="store_true", help="só mostra os números")
    ap.add_argument("--autoteste", action="store_true")
    a = ap.parse_args()
    if a.autoteste:
        erros = autoteste()
        print("TRAVA_MEMORIA autoteste: " + ("OK (8 ELFs de prova: os que cabem aceitos, os que passam recusados)" if not erros else "FALHOU"))
        for e in erros:
            print("  " + e)
        return 1 if erros else 0
    if not a.perfil or not a.elf:
        ap.error("informe o perfil e o ELF (ou --autoteste)")
    try:
        fim, origem = ler_fim(a.elf.read_bytes())
    except (OSError, ElfIlegivel) as e:
        print(f"TRAVA_MEMORIA: {a.elf}: {e}")
        return 2
    ok, txt = conferir(a.perfil, fim, a.heap_min, a.pilha_min)
    if a.medir:
        print(f"TRAVA_MEMORIA {a.perfil}: {a.elf.name}: {txt} ({origem})")
        return 0
    print(f"TRAVA_MEMORIA {a.perfil}: {'cabe' if ok else 'NÃO CABE'}: {a.elf.name}: {txt} ({origem})")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
