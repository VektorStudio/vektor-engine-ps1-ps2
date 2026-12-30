"""A sessão de depuração: o DuckStation com o servidor GDB, o ELF do jogo e o registro (TTY)."""
from __future__ import annotations

import contextlib
import os
import re
import struct
import subprocess
import time
from pathlib import Path

from . import hardware as hw
from . import mips
from .elf import Elf
from .gdb import NOMES_GPR, REG_BAD, REG_CAUSE, REG_HI, REG_LO, REG_PC, REG_SR, ErroGdb, Gdb, conectar
from .injetor import Injetor

RAIZ = Path(__file__).resolve().parents[2]


def _local() -> Path:
    return Path(os.environ.get("LOCALAPPDATA", str(Path.home() / "AppData" / "Local")))


def duckstation() -> Path | None:
    for c in (os.environ.get("PS1_DUCKSTATION"), str(_local() / "Programs" / "DuckStation" / "duckstation-qt-x64-ReleaseLTCG.exe")):
        if c and Path(c).exists():
            return Path(c)
    return None


def gdb_ligado() -> tuple[bool, int]:
    ini = _local() / "DuckStation" / "settings.ini"
    t = ini.read_text(encoding="utf-8", errors="replace") if ini.exists() else ""
    porta = re.search(r"^\s*GDBServerPort\s*=\s*(\d+)", t, re.M)
    return bool(re.search(r"^\s*EnableGDBServer\s*=\s*true", t, re.M | re.I)), int(porta.group(1)) if porta else 2345


def log_tty() -> Path:
    return _local() / "DuckStation" / "duckstation.log"


class Sessao:
    def __init__(self):
        self.g: Gdb | None = None
        self.proc: subprocess.Popen | None = None
        self.elf: Elf | None = None
        self.inj: Injetor | None = None
        self.projeto: str | None = None
        self.log_inicio = 0
        self.breakpoints: set[int] = set()

    # ---------------------------------------------------------------- abrir e fechar
    def abrir(self, projeto: str = "MeuJogoPS1", cue: str | None = None, elf: str | None = None, pausado: bool = False) -> dict:
        if self.g:
            self.fechar()
        ligado, porta = gdb_ligado()
        if not ligado:
            raise ErroGdb("o servidor GDB do DuckStation está desligado: [Debug] EnableGDBServer = true no settings.ini")
        exe = duckstation()
        if exe is None:
            raise ErroGdb("DuckStation não encontrado (defina PS1_DUCKSTATION)")
        pasta = RAIZ / "projects" / projeto
        cue_p = Path(cue) if cue else pasta / "output" / "game.cue"
        elf_p = Path(elf) if elf else pasta / "build" / "MAIN.ELF"
        if not cue_p.exists():
            raise ErroGdb(f"{cue_p} não existe: compile o jogo (Studio > Pipeline & ISO, ou make e o masterizador)")
        self.log_inicio = log_tty().stat().st_size if log_tty().exists() else 0
        self.proc = subprocess.Popen([str(exe), "-fastboot", "-nogui", "--", str(cue_p)], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        self.g = conectar(porta=porta, espera=40)
        self.inj = Injetor(self.g)
        self.projeto = projeto
        self.elf = Elf(elf_p) if elf_p.exists() else None
        if not pausado:
            self.g.continuar()
        return {"aberto": str(cue_p), "elf": str(elf_p) if self.elf else "sem ELF (sem nomes de funções)", "pausado": pausado}

    def ligar(self, porta: int | None = None, elf: str | None = None) -> dict:
        """Liga-se a um DuckStation já aberto (com o jogo rodando)."""
        if self.g:
            self.fechar(encerrar=False)
        self.g = conectar(porta=porta or gdb_ligado()[1], espera=5)
        self.inj = Injetor(self.g)
        self.elf = Elf(Path(elf)) if elf and Path(elf).exists() else None
        self.log_inicio = log_tty().stat().st_size if log_tty().exists() else 0
        return {"ligado": True, "pausado": True, "elf": elf or "sem ELF"}

    def fechar(self, encerrar: bool = True) -> dict:
        if self.g:
            try:
                for b in list(self.breakpoints):
                    with contextlib.suppress(ErroGdb, OSError):
                        if self.g.rodando:
                            self.g.pausar()
                        self.g.bp_tirar(b)
                if self.g.rodando is False:
                    with contextlib.suppress(ErroGdb, OSError):
                        self.g.continuar()
            finally:
                self.g.fechar()
        if encerrar and self.proc and self.proc.poll() is None:
            self.proc.terminate()
            try:
                self.proc.wait(10)
            except subprocess.TimeoutExpired:
                self.proc.kill()
        self.g, self.proc, self.inj = None, None, None
        self.breakpoints.clear()
        return {"fechado": True}

    def exigir(self) -> Gdb:
        if not self.g:
            raise ErroGdb("nenhuma sessão: use sessao_abrir (ou sessao_ligar com o DuckStation aberto)")
        return self.g

    @contextlib.contextmanager
    def pausa(self):
        """Pausa para ler e, se estava rodando, continua depois."""
        g = self.exigir()
        rodava = g.rodando
        if rodava:
            g.pausar()
        try:
            yield g
        finally:
            if rodava:
                g.continuar()

    # ---------------------------------------------------------------- nomes
    def nome(self, endereco: int) -> str | None:
        if self.elf:
            n = self.elf.nome_de(endereco)
            if n:
                return n
        if 0xBFC00000 <= endereco < 0xBFC80000:
            return "BIOS"
        if 0x80000000 <= endereco < 0x80010000 or endereco < 0x10000:
            return "kernel da BIOS (RAM baixa)"
        return None

    def endereco(self, texto: str | int) -> int:
        if isinstance(texto, int):
            return texto
        t = str(texto).strip()
        if re.fullmatch(r"(0x)?[0-9A-Fa-f]+h?", t) and (t.lower().startswith("0x") or t.lower().endswith("h") or len(t) == 8):
            return int(t.lower().removesuffix("h"), 16)
        if self.elf:
            a = self.elf.endereco_de(t)
            if a is not None:
                return a
        raise ValueError(f"'{t}' não é um endereço (0x...) nem um símbolo do ELF")

    # ---------------------------------------------------------------- CPU
    def cpu(self) -> dict:
        with self.pausa() as g:
            r = g.registradores()
        pc = r[REG_PC]
        gpr = {f"{NOMES_GPR[i]} (r{i})": f"0x{r[i]:08X}" for i in range(32)}
        return {"pc": f"0x{pc:08X}", "funcao": self.nome(pc), "hi": f"0x{r[REG_HI]:08X}", "lo": f"0x{r[REG_LO]:08X}",
                "ra_funcao": self.nome(r[31]), "registradores": gpr}

    def cop0(self) -> dict:
        with self.pausa() as g:
            r = g.registradores()
        return {"SR": hw.sr(r[REG_SR]), "CAUSE": hw.cause(r[REG_CAUSE]), "BadVaddr": f"0x{r[REG_BAD]:08X}",
                "nota": "o EPC não vem pelo GDB do DuckStation; numa exceção, o PC aponta para o tratador e o RA/k0/k1 ajudam"}

    def ler_ram(self, endereco: int, tamanho: int) -> bytes:
        with self.pausa() as g:
            return g.ler(endereco, tamanho)

    def desmontar(self, endereco: int | None, n: int) -> list[str]:
        with self.pausa() as g:
            if endereco is None:
                endereco = g.registradores()[REG_PC] - 4 * (n // 3)
            dados = g.ler(endereco, n * 4)
            pc = g.registradores()[REG_PC]
        saida = []
        for i in range(n):
            a = endereco + i * 4
            w = struct.unpack_from("<I", dados, i * 4)[0]
            nome = self.nome(a) if (self.elf and self.elf.endereco_de((self.nome(a) or "").split("+")[0]) == a) else None
            if nome:
                saida.append(f"<{nome}>:")
            saida.append(f"{'=>' if a == pc else '  '} {a:08X}: {w:08X}  {mips.desmontar(w, a, self._nome_alvo)}")
        return saida

    def _nome_alvo(self, a: int) -> str | None:
        return self.elf.nome_de(a) if self.elf else None

    def pilha(self, palavras: int) -> dict:
        with self.pausa() as g:
            r = g.registradores()
            sp = r[29]
            dados = g.ler(sp, palavras * 4)
        chamadas = []
        for i in range(palavras):
            v = struct.unpack_from("<I", dados, i * 4)[0]
            if self.elf and self.elf.dentro_do_codigo(v) and v & 3 == 0:
                chamadas.append(f"sp+0x{i * 4:X}: 0x{v:08X} <{self.nome(v)}> (possível endereço de volta)")
        return {"sp": f"0x{sp:08X}", "ra": f"0x{r[31]:08X} <{self.nome(r[31])}>", "possiveis_chamadas": chamadas[:24],
                "palavras": [f"{struct.unpack_from('<I', dados, i * 4)[0]:08X}" for i in range(palavras)]}

    def conferir_executavel(self) -> dict:
        if not self.elf:
            return {"confere": None, "motivo": "sem o ELF do jogo"}
        difs = []
        with self.pausa() as g:
            for s in self.elf.codigo():
                ram = g.ler(s.endereco, len(s.dados))
                errados = sum(1 for k in range(0, len(s.dados), 4) if ram[k:k + 4] != s.dados[k:k + 4])
                if errados:
                    primeiro = next(k for k in range(0, len(s.dados), 4) if ram[k:k + 4] != s.dados[k:k + 4])
                    difs.append(f"{s.nome}: {errados} de {len(s.dados) // 4} palavras diferentes (a 1ª em 0x{s.endereco + primeiro:08X})")
        return {"confere": not difs, "elf": str(self.elf.caminho), "diferencas": difs,
                "o_que_fazer": "" if not difs else "o ELF não é o do jogo que está rodando: os nomes das funções podem estar errados; recompile e regrave o CD"}

    # ---------------------------------------------------------------- hardware
    def portas(self, lista: list[tuple[int, int]], consumir: bool = False) -> list[int]:
        with self.pausa():
            return self.inj.ler_portas(lista, consumir)

    def tty(self, linhas: int = 60, filtro: str | None = None) -> list[str]:
        p = log_tty()
        if not p.exists():
            return []
        with open(p, "rb") as f:
            f.seek(self.log_inicio if self.log_inicio <= p.stat().st_size else 0)
            t = f.read().decode("utf-8", errors="replace").splitlines()
        t = [l for l in t if "TTY" in l or "PS1ENGINE" in l]
        if filtro:
            t = [l for l in t if filtro in l]
        return t[-linhas:]

    def amostrar_pc(self, vezes: int = 8, intervalo: float = 0.25) -> list[int]:
        g = self.exigir()
        pcs = []
        if not g.rodando:
            g.continuar()
        for _ in range(vezes):
            time.sleep(intervalo)
            g.pausar()
            pcs.append(g.registradores()[REG_PC])
            g.continuar()
        return pcs
