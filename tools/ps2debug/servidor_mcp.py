"""O servidor MCP do depurador do PS2 (27/11/2026): o modelo inspeciona o jogo de PS2 enquanto trabalha.

Duas pontas, a mesma memória:
  - o PCSX2, pelo PINE (pine.py): ler e escrever a RAM do EE, as variáveis pelo nome, o estado da máquina e gravar ou
    carregar o estado. Sem ponto de parada nem registradores (o PCSX2 2.8 não tem servidor GDB);
  - o console, pelo stub do ps2gdb (o build DEPURAR=1, IP:12; o protocolo remoto do GDB, o mesmo cliente do PS1,
    tools/ps1debug/gdb.py): pausar, continuar, um passo, pontos de parada, registradores e memória. Ainda não provado no
    console (DT-97): o formato dos registradores do r5900 no ps2gdb não foi conferido, por isso eles saem crus.
Os nomes vêm do build/jogo_simbolos.elf (a cópia que o Makefile guarda antes do strip). Protocolo MCP sobre stdio (JSON-RPC
2.0, uma mensagem por linha), só com a biblioteca padrão. Nada do PS1 aqui além do cliente GDB e do leitor de ELF.

Uso: python tools/ps2debug/servidor_mcp.py   (o .mcp.json do projeto registra como ps2-depurador).
"""
from __future__ import annotations

import json
import math
import socket
import struct
import sys
import traceback
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(RAIZ / "tools"))

from ps1debug.elf import Elf  # noqa: E402
from ps1debug.gdb import ErroGdb, Gdb  # noqa: E402
from ps2debug.pine import SLOT_PADRAO, ErroPine, Pine  # noqa: E402

VERSAO_SERVIDOR = "1.0.0"
LER_MAX = 4096
PORTA_PS2GDB = 12


class Sessao:
    def __init__(self):
        self.elf: Elf | None = None
        self.elf_caminho: Path | None = None
        self.pine: Pine | None = None
        self.gdb: Gdb | None = None
        self.console: str | None = None
        self.pontos: set[int] = set()

    # ------------------------------------------------------------ os nomes
    def carregar_elf(self, projeto: str | None = None, elf: str | None = None) -> Path:
        if elf:
            p = Path(elf)
        elif projeto:
            p = RAIZ / "projects_ps2" / projeto / "build" / "jogo_simbolos.elf"
        else:
            achados = sorted((RAIZ / "projects_ps2").glob("*/build/jogo_simbolos.elf"), key=lambda q: q.stat().st_mtime)
            if not achados:
                raise ValueError("nenhum projects_ps2/*/build/jogo_simbolos.elf: compile o jogo (o build guarda a cópia com os nomes)")
            p = achados[-1]
        if not p.is_file():
            raise ValueError(f"falta o {p}: compile o jogo de novo")
        self.elf, self.elf_caminho = Elf(p, 0), p
        return p

    def endereco(self, v) -> int:
        if isinstance(v, int):
            return v
        t = str(v).strip()
        try:
            return int(t, 0)
        except ValueError:
            pass
        if self.elf is None:
            self.carregar_elf()
        a = self.elf.endereco_de(t)
        if a is None:
            raise ValueError(f"o símbolo '{t}' não está no {self.elf_caminho.name}")
        return a

    def simbolo(self, nome: str):
        if self.elf is None:
            self.carregar_elf()
        return self.elf._por_nome.get(nome)

    def nome(self, a: int) -> str | None:
        return self.elf.nome_de(a) if self.elf else None

    # ------------------------------------------------------------ as pontas
    def p(self) -> Pine:
        if self.pine is None:
            self.pine = Pine(SLOT_PADRAO)
        return self.pine

    def g(self) -> Gdb:
        if self.gdb is None:
            raise ValueError("o console não está ligado: use console_ligar com o IP (o jogo do build DEPURAR=1 rodando pelo ps2link)")
        return self.gdb

    def ler(self, a: int, n: int) -> tuple[bytes, str]:
        if self.gdb is not None:
            return self.gdb.ler(a, n), "console"
        return self.p().ler(a, n), "pcsx2"

    def escrever(self, a: int, dados: bytes) -> str:
        if self.gdb is not None:
            self.gdb.escrever(a, dados)
            return "console"
        self.p().escrever(a, dados)
        return "pcsx2"

    def fechar(self) -> None:
        for c in (self.pine, self.gdb):
            if c:
                c.fechar()
        self.pine = self.gdb = None


S = Sessao()
FERRAMENTAS: dict[str, dict] = {}
T_END = {"type": "string", "description": "endereço (0x00100000) ou nome de variável/função do jogo_simbolos.elf"}


def ferramenta(nome: str, descricao: str, props: dict | None = None, obrig: list[str] | None = None):
    def deco(f):
        FERRAMENTAS[nome] = {"f": f, "def": {"name": nome, "description": descricao,
                                             "inputSchema": {"type": "object", "properties": props or {}, "required": obrig or []}}}
        return f
    return deco


def interpretar(d: bytes) -> dict:
    """O mesmo bloco lido de várias formas (só as que cabem)."""
    r: dict = {"hex": d.hex(" ")}
    if len(d) in (1, 2, 4, 8):
        fmt = {1: "<B", 2: "<H", 4: "<I", 8: "<Q"}[len(d)]
        r["u"] = struct.unpack(fmt, d)[0]
        r["s"] = struct.unpack(fmt.lower(), d)[0]
    if len(d) % 4 == 0 and len(d) <= 64:
        r["u32"] = [f"0x{x:08X}" for x in struct.unpack(f"<{len(d) // 4}I", d)]
        r["f32"] = [round(x, 6) if math.isfinite(x) else None for x in struct.unpack(f"<{len(d) // 4}f", d)]  # (NaN não é JSON)
    texto = d.split(b"\0", 1)[0]
    if texto and len(texto) >= 3 and all(32 <= c < 127 for c in texto):
        r["texto"] = texto.decode("ascii")
    return r


# ---------------------------------------------------------------- as ferramentas
@ferramenta("estado", "O estado das duas pontas: o PCSX2 pelo PINE (versão, jogo, rodando ou pausado), o console pelo GDB e o ELF dos nomes.",
            {"projeto": {"type": "string", "description": "pasta em projects_ps2/ para os nomes (padrão: o build mais novo)"}})
def estado(a):
    e: dict = {}
    try:
        if a.get("projeto") or S.elf is None:
            S.carregar_elf(a.get("projeto"))
        e["elf"] = str(S.elf_caminho.relative_to(RAIZ)) if S.elf_caminho.is_relative_to(RAIZ) else str(S.elf_caminho)
        e["simbolos"] = len(S.elf.simbolos)
    except ValueError as x:
        e["elf"] = f"✖ {x}"
    try:
        p = S.p()
        e["pcsx2"] = {"versao": p.versao(), "titulo": p.titulo(), "estado": p.estado()}
    except ErroPine as x:
        S.pine = None
        e["pcsx2"] = f"✖ {x}"
    e["console"] = {"ip": S.console, "rodando": S.gdb.rodando, "pontos": [f"0x{x:08X}" for x in sorted(S.pontos)]} if S.gdb else "não ligado"
    e["memoria_de"] = "console" if S.gdb else "pcsx2"
    return e


@ferramenta("simbolo", "Procura no jogo_simbolos.elf: o endereço de um nome, o nome de um endereço, ou a lista dos que contêm um trecho.",
            {"consulta": {"type": "string", "description": "nome, endereço (0x...) ou trecho"}, "projeto": {"type": "string"}}, ["consulta"])
def simbolo(a):
    if a.get("projeto") or S.elf is None:
        S.carregar_elf(a.get("projeto"))
    q = a["consulta"].strip()
    try:
        end = int(q, 0)
        return {"endereco": f"0x{end:08X}", "nome": S.nome(end)}
    except ValueError:
        pass
    s = S.simbolo(q)
    if s:
        return {"nome": s.nome, "endereco": f"0x{s.endereco:08X}", "tamanho": s.tamanho, "funcao": s.funcao}
    achados = [s for s in S.elf.simbolos if q.lower() in s.nome.lower()][:40]
    return {"parecidos": [{"nome": s.nome, "endereco": f"0x{s.endereco:08X}", "tamanho": s.tamanho, "funcao": s.funcao} for s in achados]}


@ferramenta("ler_memoria", f"Lê a RAM do EE (até {LER_MAX} bytes) do console ligado, senão do PCSX2. Devolve o hex e, nos blocos pequenos, os inteiros, os floats e o texto.",
            {"endereco": T_END, "tamanho": {"type": "integer", "description": "bytes (padrão 64)"}}, ["endereco"])
def ler_memoria(a):
    end, n = S.endereco(a["endereco"]), int(a.get("tamanho") or 64)
    if not 0 < n <= LER_MAX:
        raise ValueError(f"tamanho de 1 a {LER_MAX}")
    d, fonte = S.ler(end, n)
    return {"endereco": f"0x{end:08X}", "nome": S.nome(end), "de": fonte, **interpretar(d)}


@ferramenta("variavel", "Lê uma variável global do jogo pelo nome (o tamanho vem do ELF, até 4 KB).", {"nome": {"type": "string"}}, ["nome"])
def variavel(a):
    s = S.simbolo(a["nome"])
    if s is None:
        raise ValueError(f"'{a['nome']}' não está no {S.elf_caminho.name} (use a ferramenta simbolo para procurar)")
    n = min(max(s.tamanho, 4), LER_MAX)
    d, fonte = S.ler(s.endereco, n)
    return {"nome": s.nome, "endereco": f"0x{s.endereco:08X}", "tamanho": s.tamanho, "de": fonte, **interpretar(d)}


@ferramenta("escrever_memoria", "Escreve bytes na RAM do EE (o console ligado, senão o PCSX2). Muda o jogo que está rodando.",
            {"endereco": T_END, "hex": {"type": "string", "description": "os bytes em hex, ex. '01000000'"}}, ["endereco", "hex"])
def escrever_memoria(a):
    end = S.endereco(a["endereco"])
    dados = bytes.fromhex(a["hex"].replace(" ", ""))
    if not 0 < len(dados) <= LER_MAX:
        raise ValueError(f"de 1 a {LER_MAX} bytes")
    fonte = S.escrever(end, dados)
    return {"escrito": len(dados), "endereco": f"0x{end:08X}", "em": fonte}


@ferramenta("estado_maquina", "Grava ou carrega o estado inteiro do PCSX2 num slot (1 a 10), para repetir um defeito do mesmo ponto.",
            {"acao": {"type": "string", "enum": ["gravar", "carregar"]}, "slot": {"type": "integer"}}, ["acao", "slot"])
def estado_maquina(a):
    slot = int(a["slot"])
    if not 1 <= slot <= 10:
        raise ValueError("slot de 1 a 10")
    ok = S.p().gravar_estado(slot) if a["acao"] == "gravar" else S.p().carregar_estado(slot)
    return {"acao": a["acao"], "slot": slot, "certo": ok}


# ------------------------------------------------------------ o console (ps2gdb)
@ferramenta("console_ligar", "Liga ao stub do ps2gdb no PS2 de verdade (o jogo do build DEPURAR=1 mandado pelo ps2link). A CPU para ao ligar. Ainda não provado no console (DT-97).",
            {"ip": {"type": "string"}, "porta": {"type": "integer", "description": f"padrão {PORTA_PS2GDB}"}, "projeto": {"type": "string"}}, ["ip"])
def console_ligar(a):
    if S.gdb:
        S.gdb.fechar()
        S.gdb = None
    if a.get("projeto") or S.elf is None:
        S.carregar_elf(a.get("projeto"))
    try:
        g = Gdb(a["ip"], int(a.get("porta") or PORTA_PS2GDB), prazo=10.0)
    except OSError as e:
        raise ValueError(f"sem o ps2gdb em {a['ip']}:{a.get('porta') or PORTA_PS2GDB} ({e}): o jogo é do build DEPURAR=1 e está rodando?") from e
    parada = g.cmd("?")
    S.gdb, S.console, S.pontos = g, a["ip"], set()
    return {"ligado": a["ip"], "parada": parada}


@ferramenta("console_desligar", "Desliga do console (tira os pontos de parada e deixa o jogo rodando).")
def console_desligar(a):
    g = S.g()
    if g.rodando:
        g.pausar()
    for p in list(S.pontos):
        g.bp_tirar(p)
    g.continuar()
    g.fechar()
    S.gdb, S.console, S.pontos = None, None, set()
    return {"desligado": True}


@ferramenta("pausar", "Para a CPU do console (Ctrl-C do GDB).")
def pausar(a):
    return {"parada": S.g().pausar()}


@ferramenta("continuar", "Solta a CPU do console. Com 'esperar' (segundos), espera parar num ponto de parada.",
            {"esperar": {"type": "number", "description": "segundos (0 = não espera)"}})
def continuar(a):
    g = S.g()
    g.continuar()
    t = float(a.get("esperar") or 0)
    if t <= 0:
        return {"rodando": True}
    r = g.esperar_parada(t)
    return {"parou": r is not None, "parada": r}


@ferramenta("passo", "Anda uma instrução no console (a CPU tem de estar parada).")
def passo(a):
    return {"parada": S.g().passo()}


@ferramenta("ponto_de_parada", "Põe ou tira um ponto de parada (Z0) num endereço ou função do console.",
            {"endereco": T_END, "tirar": {"type": "boolean"}}, ["endereco"])
def ponto_de_parada(a):
    g, end = S.g(), S.endereco(a["endereco"])
    if a.get("tirar"):
        g.bp_tirar(end)
        S.pontos.discard(end)
    else:
        g.bp_por(end)
        S.pontos.add(end)
    return {"pontos": [f"0x{x:08X} <{S.nome(x)}>" for x in sorted(S.pontos)]}


@ferramenta("registradores", "Os registradores do console como o ps2gdb manda (o pacote 'g' cru, em blocos de 32 bits: o formato do r5900 no ps2gdb ainda não foi conferido).")
def registradores(a):
    bruto = S.g().registradores_brutos()
    palavras = [bruto[k:k + 8] for k in range(0, len(bruto), 8)]
    return {"bytes": len(bruto) // 2, "palavras32": [None if "x" in w else f"0x{int.from_bytes(bytes.fromhex(w), 'little'):08X}" for w in palavras]}


# ---------------------------------------------------------------- o protocolo MCP
def _resposta(id_, resultado=None, erro=None) -> None:
    m = {"jsonrpc": "2.0", "id": id_}
    m["error" if erro is not None else "result"] = erro if erro is not None else resultado
    sys.stdout.write(json.dumps(m, ensure_ascii=False) + "\n")
    sys.stdout.flush()


def tratar(msg: dict) -> None:
    metodo, id_ = msg.get("method"), msg.get("id")
    if metodo == "initialize":
        _resposta(id_, {"protocolVersion": msg.get("params", {}).get("protocolVersion", "2024-11-05"),
                        "capabilities": {"tools": {}}, "serverInfo": {"name": "ps2-depurador", "version": VERSAO_SERVIDOR}})
    elif metodo == "tools/list":
        _resposta(id_, {"tools": [t["def"] for t in FERRAMENTAS.values()]})
    elif metodo == "tools/call":
        p = msg.get("params", {})
        t = FERRAMENTAS.get(p.get("name"))
        if t is None:
            _resposta(id_, erro={"code": -32602, "message": f"ferramenta desconhecida: {p.get('name')}"})
            return
        try:
            r = t["f"](p.get("arguments") or {})
            _resposta(id_, {"content": [{"type": "text", "text": json.dumps(r, ensure_ascii=False, indent=1)}], "isError": False})
        except (ErroPine, ErroGdb, ValueError, OSError, KeyError, socket.timeout) as e:
            if isinstance(e, (ErroPine, OSError)) and not isinstance(e, ErroGdb):
                if S.pine:
                    S.pine.fechar()
                S.pine = None  # a próxima chamada liga de novo (o PCSX2 pode ter sido reaberto)
            _resposta(id_, {"content": [{"type": "text", "text": f"✖ {e}"}], "isError": True})
        except Exception as e:  # noqa: BLE001 - o servidor não pode cair por um erro de uma ferramenta
            _resposta(id_, {"content": [{"type": "text", "text": f"✖ erro interno: {e}\n{traceback.format_exc()[-1500:]}"}], "isError": True})
    elif metodo == "ping":
        _resposta(id_, {})
    elif id_ is not None:
        _resposta(id_, erro={"code": -32601, "message": f"método desconhecido: {metodo}"})


def main() -> None:
    for s in (sys.stdin, sys.stdout):
        s.reconfigure(encoding="utf-8")
    for linha in sys.stdin:
        linha = linha.strip()
        if not linha:
            continue
        try:
            tratar(json.loads(linha))
        except json.JSONDecodeError:
            _resposta(None, erro={"code": -32700, "message": "JSON inválido"})
    S.fechar()


if __name__ == "__main__":
    main()
