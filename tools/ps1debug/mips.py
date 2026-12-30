"""O MIPS R3000A do PS1: o desmontador (com os nomes da GTE) e os codificadores das instruções das rotinas injetadas.

As codificações são as do conjunto MIPS I (o R3000A) e os comandos da GTE os do psx-spx ("GTE Command Summary").
"""
from __future__ import annotations

from .gdb import NOMES_GPR

R = {n: i for i, n in enumerate(NOMES_GPR)}

_ESPECIAL = {0x00: "sll", 0x02: "srl", 0x03: "sra", 0x04: "sllv", 0x06: "srlv", 0x07: "srav", 0x08: "jr", 0x09: "jalr",
             0x0C: "syscall", 0x0D: "break", 0x10: "mfhi", 0x11: "mthi", 0x12: "mflo", 0x13: "mtlo", 0x18: "mult",
             0x19: "multu", 0x1A: "div", 0x1B: "divu", 0x20: "add", 0x21: "addu", 0x22: "sub", 0x23: "subu",
             0x24: "and", 0x25: "or", 0x26: "xor", 0x27: "nor", 0x2A: "slt", 0x2B: "sltu"}
_IMEDIATO = {0x08: "addi", 0x09: "addiu", 0x0A: "slti", 0x0B: "sltiu", 0x0C: "andi", 0x0D: "ori", 0x0E: "xori"}
_CARGA = {0x20: "lb", 0x21: "lh", 0x22: "lwl", 0x23: "lw", 0x24: "lbu", 0x25: "lhu", 0x26: "lwr", 0x28: "sb",
          0x29: "sh", 0x2A: "swl", 0x2B: "sw", 0x2E: "swr", 0x32: "lwc2", 0x3A: "swc2"}
_DESVIO = {0x04: "beq", 0x05: "bne", 0x06: "blez", 0x07: "bgtz"}
_GTE = {0x01: "rtps", 0x06: "nclip", 0x0C: "op", 0x10: "dpcs", 0x11: "intpl", 0x12: "mvmva", 0x13: "ncds", 0x14: "cdp",
        0x16: "ncdt", 0x1B: "nccs", 0x1C: "cc", 0x1E: "ncs", 0x20: "nct", 0x28: "sqr", 0x29: "dcpl", 0x2A: "dpct",
        0x2D: "avsz3", 0x2E: "avsz4", 0x30: "rtpt", 0x3D: "gpf", 0x3E: "gpl", 0x3F: "ncct"}
_COP0 = {3: "BPC", 5: "BDA", 6: "JUMPDEST", 7: "DCIC", 8: "BadVaddr", 9: "BDAM", 11: "BPCM", 12: "SR", 13: "CAUSE",
         14: "EPC", 15: "PRID"}


def _s16(v: int) -> int:
    return v - 0x10000 if v & 0x8000 else v


def desvia(palavra: int) -> bool:
    """A instrução é um desvio ou um salto (a próxima é o "delay slot")."""
    op = palavra >> 26
    if op == 0:
        return (palavra & 0x3F) in (0x08, 0x09)
    return op in (0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07)


def desmontar(palavra: int, pc: int, simbolo=None) -> str:
    """Uma instrução em texto. simbolo(endereco) -> nome ou None, para os alvos dos saltos."""
    if palavra == 0:
        return "nop"
    op, rs, rt, rd = palavra >> 26, (palavra >> 21) & 31, (palavra >> 16) & 31, (palavra >> 11) & 31
    sa, fn, imm = (palavra >> 6) & 31, palavra & 0x3F, palavra & 0xFFFF
    n = NOMES_GPR

    def alvo(a: int) -> str:
        s = simbolo(a) if simbolo else None
        return f"0x{a:08X}" + (f" <{s}>" if s else "")

    if op == 0:
        m = _ESPECIAL.get(fn)
        if m is None:
            return f".word 0x{palavra:08X}"
        if fn in (0x00, 0x02, 0x03):
            return f"{m} {n[rd]}, {n[rt]}, {sa}"
        if fn in (0x04, 0x06, 0x07):
            return f"{m} {n[rd]}, {n[rt]}, {n[rs]}"
        if fn == 0x08:
            return f"jr {n[rs]}"
        if fn == 0x09:
            return f"jalr {n[rd]}, {n[rs]}"
        if fn in (0x0C, 0x0D):
            return f"{m} 0x{(palavra >> 6) & 0xFFFFF:X}"
        if fn in (0x10, 0x12):
            return f"{m} {n[rd]}"
        if fn in (0x11, 0x13):
            return f"{m} {n[rs]}"
        if fn in (0x18, 0x19, 0x1A, 0x1B):
            return f"{m} {n[rs]}, {n[rt]}"
        return f"{m} {n[rd]}, {n[rs]}, {n[rt]}"
    if op == 0x01:
        m = {0x00: "bltz", 0x01: "bgez", 0x10: "bltzal", 0x11: "bgezal"}.get(rt, "bcond?")
        return f"{m} {n[rs]}, {alvo(pc + 4 + (_s16(imm) << 2))}"
    if op in (0x02, 0x03):
        return f"{'j' if op == 2 else 'jal'} {alvo(((pc + 4) & 0xF0000000) | ((palavra & 0x3FFFFFF) << 2))}"
    if op in _DESVIO:
        if op in (0x04, 0x05):
            return f"{_DESVIO[op]} {n[rs]}, {n[rt]}, {alvo(pc + 4 + (_s16(imm) << 2))}"
        return f"{_DESVIO[op]} {n[rs]}, {alvo(pc + 4 + (_s16(imm) << 2))}"
    if op in _IMEDIATO:
        v = _s16(imm) if op in (0x08, 0x09, 0x0A, 0x0B) else imm
        return f"{_IMEDIATO[op]} {n[rt]}, {n[rs]}, {v if op in (0x08, 0x09, 0x0A, 0x0B) else hex(v)}"
    if op == 0x0F:
        return f"lui {n[rt]}, 0x{imm:X}"
    if op == 0x10:
        if rs == 0x00:
            return f"mfc0 {n[rt]}, {_COP0.get(rd, f'cop0r{rd}')}"
        if rs == 0x04:
            return f"mtc0 {n[rt]}, {_COP0.get(rd, f'cop0r{rd}')}"
        if rs == 0x10 and fn == 0x10:
            return "rfe"
        return f"cop0 0x{palavra & 0x1FFFFFF:X}"
    if op == 0x12:
        if rs & 0x10:
            return f"{_GTE.get(fn, 'gte?')} (0x{palavra & 0x1FFFFFF:07X})"
        m = {0x00: "mfc2", 0x02: "cfc2", 0x04: "mtc2", 0x06: "ctc2"}.get(rs, "cop2?")
        return f"{m} {n[rt]}, ${rd}"
    if op in _CARGA:
        reg = f"${rt}" if op in (0x32, 0x3A) else n[rt]
        return f"{_CARGA[op]} {reg}, {_s16(imm)}({n[rs]})"
    return f".word 0x{palavra:08X}"


# ---------------------------------------------------------------- os codificadores (só o que as rotinas usam)
def lui(rt: str, v: int) -> int:
    return (0x0F << 26) | (R[rt] << 16) | (v & 0xFFFF)


def ori(rt: str, rs: str, v: int) -> int:
    return (0x0D << 26) | (R[rs] << 21) | (R[rt] << 16) | (v & 0xFFFF)


def addiu(rt: str, rs: str, v: int) -> int:
    return (0x09 << 26) | (R[rs] << 21) | (R[rt] << 16) | (v & 0xFFFF)


def and_(rd: str, rs: str, rt: str) -> int:
    return (R[rs] << 21) | (R[rt] << 16) | (R[rd] << 11) | 0x24


def lw(rt: str, off: int, rs: str) -> int:
    return (0x23 << 26) | (R[rs] << 21) | (R[rt] << 16) | (off & 0xFFFF)


def lhu(rt: str, off: int, rs: str) -> int:
    return (0x25 << 26) | (R[rs] << 21) | (R[rt] << 16) | (off & 0xFFFF)


def lbu(rt: str, off: int, rs: str) -> int:
    return (0x24 << 26) | (R[rs] << 21) | (R[rt] << 16) | (off & 0xFFFF)


def sw(rt: str, off: int, rs: str) -> int:
    return (0x2B << 26) | (R[rs] << 21) | (R[rt] << 16) | (off & 0xFFFF)


def beq(rs: str, rt: str, saltos: int) -> int:
    """saltos: em instruções, a partir da instrução seguinte (o delay slot)."""
    return (0x04 << 26) | (R[rs] << 21) | (R[rt] << 16) | (saltos & 0xFFFF)


def bne(rs: str, rt: str, saltos: int) -> int:
    return (0x05 << 26) | (R[rs] << 21) | (R[rt] << 16) | (saltos & 0xFFFF)


NOP = 0
