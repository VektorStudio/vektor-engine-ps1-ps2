"""As leituras do hardware que o GDB do DuckStation não faz: uma rotina MIPS curta é escrita na RAM e executada pela CPU
emulada, e o resultado sai pelo scratchpad.

Como cada injeção acontece (com a CPU pausada):
  1. se a CPU parou no "delay slot" de um desvio, anda uma instrução (senão o desvio se perderia ao devolver o PC);
  2. guarda todos os registradores (o "g"), a área de código e a parte do scratchpad que vai usar;
  3. escreve a rotina, aponta o PC para ela, desliga as interrupções (SR.IEc = 0) e põe um breakpoint no fim;
  4. continua e espera a CPU parar no breakpoint; lê o scratchpad;
  5. devolve a área de código, o scratchpad e os registradores (o "G"), e tira o breakpoint.
A área de código fica na RAM perto do topo (a pilha cresce para baixo a partir de 801FFF00h) e anda em rodízio entre
injeções. Sem a interrupção ligada e com a CPU parada, só a rotina usa essa memória enquanto ela roda.

Lidas pela rotina, as portas dão o valor que o jogo veria (é a CPU emulada que lê). Por isso as que se consomem ao
serem lidas ficam de fora (ver PORTAS_QUE_CONSOMEM).
"""
from __future__ import annotations

import struct

from . import mips
from .gdb import REG_PC, REG_SR, ErroGdb, Gdb

SCRATCH = 0x1F800000
SCRATCH_PALAVRAS = 256
CODIGO_BASE = 0x801F0000   # o rodízio: 16 áreas de 1 KB de 801F0000h a 801F3FFFh
CODIGO_AREAS = 16

# psx-spx: ler estas portas tira o dado da fila (o jogo perderia o dado) ou muda o estado
PORTAS_QUE_CONSOMEM = {
    0x1F801040: "JOY_RX_DATA (tira o byte recebido do controle/cartão)",
    0x1F801801: "CD RESULT (tira um byte da fila de respostas)",
    0x1F801802: "CD RDDATA (tira dados do setor)",
    0x1F801803: "CD HINTSTS/HINTMSK (depende do banco; o depurador só lê o HSTS)",
    0x1F801810: "GPUREAD (tira uma palavra da fila de leitura da GPU)",
    0x1F801820: "MDEC data/response (tira uma palavra)",
}
# timers: os bits 11 e 12 do modo zeram ao serem lidos (psx-spx, Timers)
MODOS_DOS_TIMERS = {0x1F801104, 0x1F801114, 0x1F801124}


class Injetor:
    def __init__(self, gdb: Gdb):
        self.g = gdb
        self.vez = 0

    def _sair_do_delay_slot(self) -> None:
        for _ in range(3):
            pc = self.g.registradores()[REG_PC]
            if pc is None:
                return
            anterior = struct.unpack("<I", self.g.ler(pc - 4, 4))[0]
            if not mips.desvia(anterior):
                return
            self.g.passo()

    def executar(self, rotina: list[int], parada: int, scratch_bytes: int, prazo: float = 5.0) -> bytes:
        """Roda a rotina (parada = o índice da instrução do breakpoint) e devolve os scratch_bytes do scratchpad."""
        if self.g.rodando:
            raise ErroGdb("pause a CPU antes de ler o hardware")
        if len(rotina) * 4 > 0x400:
            raise ValueError("a rotina passa de 1 KB")
        self._sair_do_delay_slot()
        regs_brutos = self.g.registradores_brutos()
        regs = self.g.registradores()
        base = CODIGO_BASE + (self.vez % CODIGO_AREAS) * 0x400
        self.vez += 1
        codigo = b"".join(struct.pack("<I", w) for w in rotina)
        guarda_cod = self.g.ler(base, len(codigo))
        guarda_scr = self.g.ler(SCRATCH, max(4, scratch_bytes))
        fim = base + parada * 4
        try:
            self.g.escrever(base, codigo)
            self.g.escrever_registrador(REG_PC, base)
            self.g.escrever_registrador(REG_SR, (regs[REG_SR] or 0) & ~1)
            self.g.bp_por(fim)
            self.g.continuar()
            r = self.g.esperar_parada(prazo)
            if r is None:
                self.g.pausar()
                raise ErroGdb("a rotina não terminou no prazo (a GPU ou o dispositivo não respondeu); o estado da CPU foi devolvido")
            pc = self.g.registradores()[REG_PC]
            if pc != fim:
                raise ErroGdb(f"a rotina parou em 0x{pc:08X}, não no fim (0x{fim:08X}): uma exceção? (ver cop0)")
            saida = self.g.ler(SCRATCH, scratch_bytes) if scratch_bytes else b""
        finally:
            try:
                self.g.bp_tirar(fim)
            except ErroGdb:
                pass
            self.g.escrever(base, guarda_cod)
            self.g.escrever(SCRATCH, guarda_scr)
            self.g.restaurar_registradores(regs_brutos)
        return saida

    # ---------------------------------------------------------------- as portas de E/S
    def ler_portas(self, portas: list[tuple[int, int]], permitir_consumo: bool = False) -> list[int]:
        """portas: (endereço, tamanho em bytes 1, 2 ou 4). Devolve os valores na mesma ordem."""
        for a, _ in portas:
            if a in PORTAS_QUE_CONSOMEM and not permitir_consumo:
                raise ValueError(f"0x{a:08X} é {PORTAS_QUE_CONSOMEM[a]}: ler mudaria o jogo")
        valores: list[int] = []
        for k in range(0, len(portas), 60):
            lote = portas[k:k + 60]
            rot = [mips.lui("t2", SCRATCH >> 16)]
            for i, (a, tam) in enumerate(lote):
                alto = ((a + 0x8000) >> 16) & 0xFFFF
                baixo = (a - (alto << 16)) & 0xFFFF
                carga = {4: mips.lw, 2: mips.lhu, 1: mips.lbu}[tam]
                rot += [mips.lui("t0", alto), carga("t1", baixo, "t0"), mips.NOP, mips.sw("t1", i * 4, "t2")]
            parada = len(rot)
            rot += [mips.NOP, mips.NOP]
            dados = self.executar(rot, parada, len(lote) * 4)
            valores += list(struct.unpack(f"<{len(lote)}I", dados))
        return valores

    # ---------------------------------------------------------------- a VRAM
    def ler_vram(self, x: int, y: int, w: int, h: int) -> list[int]:
        """Os pixels de 16 bits do retângulo, linha a linha, pela cópia VRAM -> CPU da GPU (GP0 C0h, psx-spx), em
        pedaços de até 512 pixels (o scratchpad). Antes, a GPU tem de estar livre (GPUSTAT bit 26) e o DMA dela parado."""
        if not (0 <= x < 1024 and 0 <= y < 512 and w > 0 and h > 0 and x + w <= 1024 and y + h <= 512):
            raise ValueError("fora da VRAM (1024 x 512)")
        gpustat, chcr2 = self.ler_portas([(0x1F801814, 4), (0x1F8010A8, 4)])
        if not gpustat & (1 << 26):
            raise ErroGdb(f"a GPU está ocupada (GPUSTAT 0x{gpustat:08X}, bit 26 = 0): pause num ponto do quadro (rodar_ate VSync)")
        if chcr2 & (1 << 24):
            raise ErroGdb(f"o DMA da GPU está correndo (D2_CHCR 0x{chcr2:08X}): pause num ponto do quadro (rodar_ate VSync)")
        pixels = [0] * (w * h)
        larg = min(w, 512)
        for x0 in range(0, w, larg):
            lw_ = min(larg, w - x0)
            linhas = max(1, 512 // lw_)
            for y0 in range(0, h, linhas):
                lh_ = min(linhas, h - y0)
                n = (lw_ * lh_ + 1) // 2
                dados = self._copia_vram(x + x0, y + y0, lw_, lh_, n)
                px = struct.unpack(f"<{n * 2}H", dados)
                for j in range(lh_):
                    for i in range(lw_):
                        pixels[(y0 + j) * w + x0 + i] = px[j * lw_ + i]
        return pixels

    def _copia_vram(self, x: int, y: int, w: int, h: int, palavras: int) -> bytes:
        m = mips
        rot = [
            m.lui("t0", 0x1F80),          # 0
            m.lui("t3", 0x0400),          # 1  GPUSTAT bit 26: pronta para um comando
            m.lw("t1", 0x1814, "t0"),     # 2  <- espera 1
            m.NOP,                        # 3
            m.and_("t1", "t1", "t3"),     # 4
            m.beq("t1", "zero", -4),      # 5  volta para o 2
            m.NOP,                        # 6
            m.lui("t1", 0xC000),          # 7  GP0(C0h): copiar da VRAM para a CPU
            m.sw("t1", 0x1810, "t0"),     # 8
            m.lui("t1", y),               # 9
            m.ori("t1", "t1", x),         # 10
            m.sw("t1", 0x1810, "t0"),     # 11 (Y << 16) | X
            m.lui("t1", h),               # 12
            m.ori("t1", "t1", w),         # 13
            m.sw("t1", 0x1810, "t0"),     # 14 (H << 16) | W
            m.lui("t3", 0x0800),          # 15 GPUSTAT bit 27: o dado pronto para ler
            m.lw("t1", 0x1814, "t0"),     # 16 <- espera 2
            m.NOP,                        # 17
            m.and_("t1", "t1", "t3"),     # 18
            m.beq("t1", "zero", -4),      # 19 volta para o 16
            m.NOP,                        # 20
            m.lui("t2", 0x1F80),          # 21 o destino: o scratchpad
            m.addiu("t4", "zero", palavras),  # 22
            m.lw("t1", 0x1810, "t0"),     # 23 <- GPUREAD
            m.NOP,                        # 24
            m.sw("t1", 0, "t2"),          # 25
            m.addiu("t2", "t2", 4),       # 26
            m.addiu("t4", "t4", -1),      # 27
            m.bne("t4", "zero", -6),      # 28 volta para o 23
            m.NOP,                        # 29
            m.NOP,                        # 30 <- o fim (o breakpoint)
            m.NOP,                        # 31
        ]
        return self.executar(rot, 30, palavras * 4)
