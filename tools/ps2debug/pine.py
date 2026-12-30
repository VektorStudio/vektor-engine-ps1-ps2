"""O cliente do PINE, o canal de controle do PCSX2 (a mesma conta do src/Ps1Engine.Core/Ps2/Ps2Pine.cs).

No Windows é um TCP em 127.0.0.1 na porta do slot (28011, ligado no PCSX2.ini pelo Ps2Pcsx2.Preparar). Cada pedido: o
tamanho total (u32 little-endian, contando os 4 bytes), o código (u8) e os argumentos; a resposta: o tamanho total, o
resultado (0 = certo, 0xFF = falhou) e os dados. Lê e escreve a memória do EE, diz o estado e grava ou carrega o estado da
máquina. Não tem ponto de parada nem registradores (o PCSX2 2.8 não tem servidor GDB).
"""
from __future__ import annotations

import socket
import struct

SLOT_PADRAO = 28011
LER8, LER16, LER32, LER64 = 0x00, 0x01, 0x02, 0x03
ESCREVER8, ESCREVER16, ESCREVER32, ESCREVER64 = 0x04, 0x05, 0x06, 0x07
VERSAO, GRAVAR_ESTADO, CARREGAR_ESTADO, TITULO, ESTADO = 0x08, 0x09, 0x0A, 0x0B, 0x0F
ESTADOS = {0: "rodando", 1: "pausado", 2: "desligado"}


class ErroPine(RuntimeError):
    pass


class Pine:
    def __init__(self, porta: int = SLOT_PADRAO, prazo: float = 3.0):
        try:
            self.s = socket.create_connection(("127.0.0.1", porta), timeout=prazo)
        except OSError as e:
            raise ErroPine(f"sem o PINE do PCSX2 na porta {porta} ({e}): o PCSX2 está aberto pelo Studio ou pelo gate?") from e
        self.s.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)

    def fechar(self) -> None:
        try:
            self.s.close()
        except OSError:
            pass

    def _exato(self, n: int) -> bytes:
        b = bytearray()
        while len(b) < n:
            r = self.s.recv(n - len(b))
            if not r:
                raise ErroPine("o PCSX2 fechou a ligação do PINE")
            b += r
        return bytes(b)

    def pedir(self, codigo: int, args: bytes = b"") -> bytes | None:
        """Os dados da resposta; None = o PCSX2 recusou (endereço fora da RAM, máquina sem jogo)."""
        self.s.sendall(struct.pack("<IB", 5 + len(args), codigo) + args)
        total, = struct.unpack("<I", self._exato(4))
        if total < 5 or total > 1 << 20:
            raise ErroPine(f"PINE: resposta com tamanho {total}")
        resto = self._exato(total - 4)
        return resto[1:] if resto[0] == 0 else None

    @staticmethod
    def _texto(d: bytes | None) -> str | None:
        if not d or len(d) < 4:
            return None
        n = min(struct.unpack_from("<I", d)[0], len(d) - 4)
        return d[4:4 + n].decode("utf-8", "replace").rstrip("\0")

    def versao(self) -> str | None:
        return self._texto(self.pedir(VERSAO))

    def titulo(self) -> str | None:
        return self._texto(self.pedir(TITULO))

    def estado(self) -> str | None:
        d = self.pedir(ESTADO)
        return ESTADOS.get(struct.unpack_from("<I", d)[0], "?") if d and len(d) >= 4 else None

    def ler(self, endereco: int, tamanho: int) -> bytes:
        """Lê de 8 em 8 bytes (o fim de 1 em 1). Lança ErroPine no primeiro endereço recusado."""
        saida = bytearray()
        a, fim = endereco, endereco + tamanho
        while a < fim:
            n = 8 if fim - a >= 8 and a % 8 == 0 else 1
            d = self.pedir(LER64 if n == 8 else LER8, struct.pack("<I", a))
            if d is None or len(d) < n:
                raise ErroPine(f"o PCSX2 recusou ler 0x{a:08X}")
            saida += d[:n]
            a += n
        return bytes(saida)

    def escrever(self, endereco: int, dados: bytes) -> None:
        for k, b in enumerate(dados):
            if self.pedir(ESCREVER8, struct.pack("<IB", endereco + k, b)) is None:
                raise ErroPine(f"o PCSX2 recusou escrever em 0x{endereco + k:08X}")

    def gravar_estado(self, slot: int) -> bool:
        return self.pedir(GRAVAR_ESTADO, bytes([slot])) is not None

    def carregar_estado(self, slot: int) -> bool:
        return self.pedir(CARREGAR_ESTADO, bytes([slot])) is not None
