"""O cliente do protocolo remoto do GDB (o servidor GDB do DuckStation, porta 2345).

O que o servidor do DuckStation faz (medido em 2026-10-16 na versão 0.1-12070):
  - ao conectar, a CPU para (a resposta de "?" é S02);
  - "g" devolve 73 registradores de 32 bits na ordem do GDB para MIPS: r0..r31, sr, lo, hi, bad, cause, pc e os de
    ponto flutuante (que o PS1 não tem: vêm como "xxxxxxxx");
  - "m" lê a RAM, o scratchpad e a BIOS, mas NÃO os registradores de E/S (1F801000h..): responde E00. Para eles o
    depurador injeta uma rotina (injetor.py);
  - "M", "P" (um registrador), "G" (todos), "Z0"/"z0" (breakpoint), "c" e "s" funcionam; Ctrl-C (03h) para a CPU.
"""
from __future__ import annotations

import socket
import struct
import time

# os índices do "g"/"P" (o GDB para MIPS)
REG_SR, REG_LO, REG_HI, REG_BAD, REG_CAUSE, REG_PC = 32, 33, 34, 35, 36, 37
NOMES_GPR = ["zero", "at", "v0", "v1", "a0", "a1", "a2", "a3", "t0", "t1", "t2", "t3", "t4", "t5", "t6", "t7",
             "s0", "s1", "s2", "s3", "s4", "s5", "s6", "s7", "t8", "t9", "k0", "k1", "gp", "sp", "fp", "ra"]


class ErroGdb(RuntimeError):
    pass


class Gdb:
    def __init__(self, host: str = "127.0.0.1", porta: int = 2345, prazo: float = 10.0):
        self.s = socket.create_connection((host, porta), timeout=prazo)
        self.buf = b""
        self.rodando = False  # a CPU está correndo (depois de um "c")

    def fechar(self) -> None:
        try:
            self.s.close()
        except OSError:
            pass

    # ---------------------------------------------------------------- o protocolo
    def _pacote(self, prazo: float) -> str:
        self.s.settimeout(prazo)
        while True:
            i = self.buf.find(b"$")
            j = self.buf.find(b"#", i + 1) if i >= 0 else -1
            if i >= 0 and j >= 0 and len(self.buf) >= j + 3:
                corpo = self.buf[i + 1:j].decode("latin-1")
                self.buf = self.buf[j + 3:]
                self.s.sendall(b"+")
                return corpo
            dado = self.s.recv(65536)
            if not dado:
                raise ErroGdb("o DuckStation fechou a conexão do GDB")
            self.buf += dado

    def _enviar(self, c: str) -> None:
        soma = sum(c.encode("latin-1")) & 0xFF
        self.s.sendall(f"${c}#{soma:02x}".encode("latin-1"))

    def cmd(self, c: str, prazo: float = 10.0) -> str:
        if self.rodando:
            raise ErroGdb("a CPU está rodando: pause antes (ferramenta pausar)")
        self._enviar(c)
        r = self._pacote(prazo)
        if r.startswith("E") and len(r) == 3:
            raise ErroGdb(f"o GDB recusou '{c[:24]}': {r}")
        return r

    # ---------------------------------------------------------------- execução
    def continuar(self) -> None:
        if self.rodando:
            return
        self._enviar("c")
        self.rodando = True

    def pausar(self, prazo: float = 5.0) -> str:
        if not self.rodando:
            return "já pausado"
        self.s.sendall(b"\x03")
        r = self._pacote(prazo)
        self.rodando = False
        return r

    def esperar_parada(self, prazo: float) -> str | None:
        """Depois de um continuar: espera a CPU parar (um breakpoint). None = não parou no prazo (segue rodando)."""
        try:
            r = self._pacote(prazo)
        except socket.timeout:
            return None
        self.rodando = False
        return r

    def passo(self) -> str:
        r = self.cmd("s", prazo=5.0)
        return r

    def bp_por(self, endereco: int) -> None:
        self.cmd(f"Z0,{endereco:x},4")

    def bp_tirar(self, endereco: int) -> None:
        self.cmd(f"z0,{endereco:x},4")

    # ---------------------------------------------------------------- registradores
    def registradores_brutos(self) -> str:
        return self.cmd("g")

    def registradores(self) -> list[int | None]:
        g = self.registradores_brutos()
        return [None if "x" in g[k:k + 8] else int.from_bytes(bytes.fromhex(g[k:k + 8]), "little") for k in range(0, len(g), 8)]

    def escrever_registrador(self, indice: int, valor: int) -> None:
        self.cmd(f"P{indice:x}=" + struct.pack("<I", valor & 0xFFFFFFFF).hex())

    def restaurar_registradores(self, brutos: str) -> None:
        self.cmd("G" + brutos)

    # ---------------------------------------------------------------- memória
    def ler(self, endereco: int, tamanho: int) -> bytes:
        saida = bytearray()
        while tamanho > 0:
            n = min(tamanho, 0x1800)
            saida += bytes.fromhex(self.cmd(f"m{endereco:x},{n:x}"))
            endereco += n
            tamanho -= n
        return bytes(saida)

    def escrever(self, endereco: int, dados: bytes) -> None:
        for k in range(0, len(dados), 0x1000):
            parte = dados[k:k + 0x1000]
            self.cmd(f"M{endereco + k:x},{len(parte):x}:{parte.hex()}")


def conectar(host: str = "127.0.0.1", porta: int = 2345, espera: float = 30.0) -> Gdb:
    fim = time.time() + espera
    ultimo: Exception | None = None
    while time.time() < fim:
        try:
            g = Gdb(host, porta)
            g.cmd("?")
            return g
        except OSError as e:
            ultimo = e
            time.sleep(0.5)
    raise ErroGdb(f"sem o servidor GDB do DuckStation em {host}:{porta} ({ultimo}); ligue [Debug] EnableGDBServer = true")
