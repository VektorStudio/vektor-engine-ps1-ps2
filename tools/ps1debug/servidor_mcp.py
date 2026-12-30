"""O servidor MCP do depurador do PS1: o modelo inspeciona a CPU, a memória, a VRAM e os registradores do hardware emulado
(o DuckStation pelo servidor GDB dele) enquanto trabalha. Protocolo MCP sobre stdio (JSON-RPC 2.0, uma mensagem por
linha), só com a biblioteca padrão do Python.

Uso: python tools/ps1debug/servidor_mcp.py   (o .mcp.json do projeto já registra). Ver docs/DEPURADOR_PS1.md.
"""
from __future__ import annotations

import base64
import json
import struct
import sys
import time
import traceback
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
    __package__ = "ps1debug"  # noqa: A001

from ps1debug import hardware as hw  # noqa: E402
from ps1debug import imagem  # noqa: E402
from ps1debug.diagnostico import diagnosticar  # noqa: E402
from ps1debug.gdb import REG_PC, ErroGdb  # noqa: E402
from ps1debug.injetor import MODOS_DOS_TIMERS, PORTAS_QUE_CONSOMEM  # noqa: E402
from ps1debug.sessao import RAIZ, Sessao, duckstation, gdb_ligado  # noqa: E402

VERSAO = "1.0.0"
S = Sessao()
FERRAMENTAS: dict[str, dict] = {}


def ferramenta(nome: str, descricao: str, props: dict | None = None, obrig: list[str] | None = None):
    def deco(f):
        FERRAMENTAS[nome] = {"f": f, "def": {"name": nome, "description": descricao,
                                             "inputSchema": {"type": "object", "properties": props or {}, "required": obrig or []}}}
        return f
    return deco


def _int(v, padrao=None) -> int:
    if v is None:
        return padrao
    return S.endereco(v) if isinstance(v, str) else int(v)


T_END = {"type": "string", "description": "endereço (0x80010000) ou nome de função do ELF"}

# ---------------------------------------------------------------- a sessão (1-7)


@ferramenta("sessao_abrir", "Abre o DuckStation com o jogo de um projeto (projects/<projeto>/output/game.cue e build/MAIN.ELF) e liga o depurador pelo GDB. O jogo começa rodando.",
            {"projeto": {"type": "string", "description": "pasta em projects/ (padrão MeuJogoPS1)"}, "cue": {"type": "string"}, "elf": {"type": "string"},
             "pausado": {"type": "boolean", "description": "começar pausado (na BIOS)"}})
def sessao_abrir(a):
    return S.abrir(a.get("projeto") or "MeuJogoPS1", a.get("cue"), a.get("elf"), bool(a.get("pausado")))


@ferramenta("sessao_ligar", "Liga o depurador a um DuckStation que já está aberto (o jogo pausa ao ligar).", {"elf": {"type": "string"}, "porta": {"type": "integer"}})
def sessao_ligar(a):
    return S.ligar(a.get("porta"), a.get("elf"))


@ferramenta("sessao_fechar", "Fecha a sessão (e o DuckStation que ela abriu).")
def sessao_fechar(a):
    return S.fechar()


@ferramenta("sessao_estado", "O estado: há sessão, a CPU roda ou está pausada, o PC e a função, o servidor GDB ligado.")
def sessao_estado(a):
    ligado, porta = gdb_ligado()
    e = {"duckstation": str(duckstation()), "gdb_ligado_no_ini": ligado, "porta": porta, "sessao": S.g is not None}
    if S.g:
        e["rodando"] = S.g.rodando
        with S.pausa() as g:
            pc = g.registradores()[REG_PC]
        e["pc"] = f"0x{pc:08X} <{S.nome(pc)}>"
        e["projeto"] = S.projeto
    return e


@ferramenta("pausar", "Pausa a CPU emulada.")
def pausar(a):
    r = S.exigir().pausar()
    pc = S.g.registradores()[REG_PC]
    return {"parada": r, "pc": f"0x{pc:08X} <{S.nome(pc)}>"}


@ferramenta("continuar", "Continua a CPU emulada.")
def continuar(a):
    S.exigir().continuar()
    return {"rodando": True}


@ferramenta("passo", "Executa n instruções (a CPU tem de estar pausada) e mostra onde parou.", {"n": {"type": "integer"}})
def passo(a):
    g = S.exigir()
    if g.rodando:
        g.pausar()
    for _ in range(max(1, int(a.get("n") or 1))):
        g.passo()
    return {"pc": f"0x{g.registradores()[REG_PC]:08X}", "codigo": S.desmontar(None, 6)}

# ---------------------------------------------------------------- breakpoints (8-10)


@ferramenta("breakpoint_por", "Põe um breakpoint num endereço ou numa função do ELF.", {"onde": T_END}, ["onde"])
def breakpoint_por(a):
    end = S.endereco(a["onde"])
    with S.pausa() as g:
        g.bp_por(end)
    S.breakpoints.add(end)
    return {"breakpoint": f"0x{end:08X} <{S.nome(end)}>"}


@ferramenta("breakpoint_tirar", "Tira um breakpoint (ou todos, sem 'onde').", {"onde": T_END})
def breakpoint_tirar(a):
    alvos = [S.endereco(a["onde"])] if a.get("onde") else list(S.breakpoints)
    with S.pausa() as g:
        for e in alvos:
            g.bp_tirar(e)
            S.breakpoints.discard(e)
    return {"tirados": [f"0x{e:08X}" for e in alvos]}


@ferramenta("rodar_ate", "Continua até chegar num endereço ou função (um breakpoint temporário) e para lá. Bom para pausar num ponto seguro do quadro (VSync) antes de ler a VRAM.",
            {"onde": T_END, "prazo": {"type": "number", "description": "segundos (padrão 10)"}}, ["onde"])
def rodar_ate(a):
    g = S.exigir()
    end = S.endereco(a["onde"])
    if g.rodando:
        g.pausar()
    g.bp_por(end)
    g.continuar()
    r = g.esperar_parada(float(a.get("prazo") or 10))
    if r is None:
        g.pausar()
    g.bp_tirar(end)
    pc = g.registradores()[REG_PC]
    return {"chegou": pc == end, "pc": f"0x{pc:08X} <{S.nome(pc)}>", "pausado": True}

# ---------------------------------------------------------------- a CPU (11-16)


@ferramenta("cpu_registradores", "Os 32 registradores da CPU, o PC, o HI e o LO, com o nome da função do PC e do RA.")
def cpu_registradores(a):
    return S.cpu()


@ferramenta("cop0", "O COP0: o SR (interrupções, modo, BEV, GTE ligada) e o CAUSE (o tipo da última exceção, as interrupções pendentes) decodificados pelo psx-spx, e o BadVaddr.")
def cop0(a):
    return S.cop0()


@ferramenta("desmontar", "Desmonta instruções MIPS (com os nomes da GTE e das funções do ELF). Sem endereço: em volta do PC.", {"onde": T_END, "n": {"type": "integer"}})
def desmontar(a):
    return {"codigo": S.desmontar(_int(a.get("onde")), int(a.get("n") or 16))}


@ferramenta("pilha", "A pilha: o SP, o RA e as palavras da pilha que são endereços de volta dentro do código (a cadeia de chamadas provável).", {"palavras": {"type": "integer"}})
def pilha(a):
    return S.pilha(int(a.get("palavras") or 64))


@ferramenta("simbolo", "O nome de um endereço ou o endereço de um nome (pelo ELF do jogo).", {"onde": T_END}, ["onde"])
def simbolo(a):
    end = S.endereco(a["onde"])
    return {"endereco": f"0x{end:08X}", "nome": S.nome(end)}


@ferramenta("conferir_executavel", "Confere se o código na RAM é o do ELF (se não for, os nomes das funções estão errados: o CD é de outro build).")
def conferir_executavel(a):
    return S.conferir_executavel()

# ---------------------------------------------------------------- a memória (17-20)


@ferramenta("ler_memoria", "Lê a RAM, o scratchpad ou a BIOS (até 64 KB) em hexadecimal com o texto ao lado, ou em palavras de 32 bits.",
            {"onde": T_END, "tamanho": {"type": "integer"}, "formato": {"type": "string", "enum": ["hex", "palavras"]}}, ["onde"])
def ler_memoria(a):
    end, tam = _int(a["onde"]), min(int(a.get("tamanho") or 256), 0x10000)
    d = S.ler_ram(end, tam)
    if (a.get("formato") or "hex") == "palavras":
        return {"palavras": [f"{end + k:08X}: {struct.unpack_from('<I', d, k)[0]:08X}" for k in range(0, len(d) - 3, 4)]}
    return {"linhas": [f"{end + k:08X}: {d[k:k + 16].hex(' ')}  {''.join(chr(c) if 32 <= c < 127 else '.' for c in d[k:k + 16])}" for k in range(0, len(d), 16)]}


@ferramenta("escrever_memoria", "Escreve bytes na RAM (muda o jogo: só para testar uma hipótese). Pede confirmar=true.",
            {"onde": T_END, "hex": {"type": "string"}, "confirmar": {"type": "boolean"}}, ["onde", "hex", "confirmar"])
def escrever_memoria(a):
    if not a.get("confirmar"):
        raise ValueError("escrever muda o jogo: passe confirmar=true")
    end, dados = _int(a["onde"]), bytes.fromhex(a["hex"].replace(" ", ""))
    with S.pausa() as g:
        g.escrever(end, dados)
    return {"escrito": len(dados), "em": f"0x{end:08X}"}


@ferramenta("scratchpad", "O scratchpad (1 KB de RAM rápida em 1F800000h) em palavras.")
def scratchpad(a):
    d = S.ler_ram(0x1F800000, 0x400)
    return {"palavras": [f"{0x1F800000 + k:08X}: " + " ".join(f"{struct.unpack_from('<I', d, k + j)[0]:08X}" for j in range(0, 16, 4)) for k in range(0, 0x400, 16)]}


@ferramenta("procurar_memoria", "Procura bytes (hex) ou um texto na RAM (2 MB) e devolve onde estão.", {"hex": {"type": "string"}, "texto": {"type": "string"}, "max": {"type": "integer"}})
def procurar_memoria(a):
    alvo = bytes.fromhex(a["hex"].replace(" ", "")) if a.get("hex") else (a.get("texto") or "").encode("latin-1")
    if not alvo:
        raise ValueError("passe hex ou texto")
    ram = S.ler_ram(0x80000000, 0x200000)
    achados, k = [], ram.find(alvo)
    while k >= 0 and len(achados) < int(a.get("max") or 32):
        achados.append(f"0x{0x80000000 + k:08X} <{S.nome(0x80000000 + k)}>")
        k = ram.find(alvo, k + 1)
    return {"achados": achados}

# ---------------------------------------------------------------- o hardware (21-31)


@ferramenta("interrupcoes", "O I_STAT e o I_MASK (1F801070h/1F801074h) decodificados: cada IRQ pendente ou quieta, ligada ou mascarada.")
def interrupcoes(a):
    st, mk = S.portas(hw.PORTAS_IRQ)
    return hw.interrupcoes(st, mk)


@ferramenta("dma", "Os 7 canais de DMA (MADR, BCR e CHCR decodificados), o DPCR e o DICR.")
def dma(a):
    v = S.portas(hw.PORTAS_DMA)
    return {"DPCR": hw.dpcr(v[0]), "DICR": hw.dicr(v[1]),
            "canais": {hw.CANAIS_DMA[c]: {"MADR": f"0x{v[2 + c * 3]:08X}", "BCR": f"0x{v[3 + c * 3]:08X}", "CHCR": hw.chcr(v[4 + c * 3])} for c in range(7)}}


@ferramenta("timers", "Os 3 timers: o valor atual e o alvo. Com ler_modo=true, o modo também (CUIDADO: ler o modo zera os bits 'atingiu', psx-spx).", {"ler_modo": {"type": "boolean"}})
def timers(a):
    v = S.portas(hw.PORTAS_TIMERS)
    t = {f"timer{n}": {"atual": v[n], "alvo": v[3 + n]} for n in range(3)}
    if a.get("ler_modo"):
        m = S.portas(hw.PORTAS_TIMERS_MODO)
        for n in range(3):
            t[f"timer{n}"]["modo"] = hw.timer_modo(m[n], n)
    return t


@ferramenta("gpu_status", "O GPUSTAT (1F801814h) decodificado: a resolução, PAL/NTSC, a tela ligada, a página de textura, se a GPU está pronta e a direção do DMA.")
def gpu_status(a):
    return hw.gpustat(S.portas(hw.PORTAS_GPU)[0])


@ferramenta("vram_ler", "Lê um retângulo da VRAM (x, y, largura, altura; a VRAM é 1024 x 512 pixels de 16 bits) pela cópia VRAM->CPU da GPU, com o jogo pausado. Devolve o resumo (cores, pretos) e uma imagem PNG. Pause antes num ponto seguro (rodar_ate VSync).",
            {"x": {"type": "integer"}, "y": {"type": "integer"}, "largura": {"type": "integer"}, "altura": {"type": "integer"}, "escala": {"type": "integer"},
             "arquivo": {"type": "string", "description": "onde gravar o PNG (opcional)"}}, ["x", "y", "largura", "altura"])
def vram_ler(a):
    x, y, w, h = int(a["x"]), int(a["y"]), int(a["largura"]), int(a["altura"])
    with S.pausa():
        t0 = time.time()
        px = S.inj.ler_vram(x, y, w, h)
    esc = max(1, min(4, int(a.get("escala") or (2 if w * h <= 320 * 240 else 1))))
    dados = imagem.png(px, w, h, esc)
    r = {"area": f"{x},{y} {w}x{h}", "segundos": round(time.time() - t0, 2), **imagem.resumo(px)}
    if a.get("arquivo"):
        Path(a["arquivo"]).write_bytes(dados)
        r["arquivo"] = a["arquivo"]
    return r, dados


@ferramenta("vram_pixel", "Um pixel da VRAM (16 bits): o valor, o RGB e o bit de máscara.", {"x": {"type": "integer"}, "y": {"type": "integer"}}, ["x", "y"])
def vram_pixel(a):
    with S.pausa():
        p = S.inj.ler_vram(int(a["x"]), int(a["y"]), 1, 1)[0]
    return {"valor": f"0x{p:04X}", "rgb": imagem.rgb(p), "mascara": bool(p & 0x8000)}


@ferramenta("spu_estado", "A SPU: o SPUCNT e o SPUSTAT decodificados, os volumes (principal, reverb, CD), as vozes que terminaram (ENDX), o início da área de reverb e o endereço de transferência.")
def spu_estado(a):
    v = S.portas(hw.PORTAS_SPU)
    return {"volume_principal": f"E {hw.volume(v[0])}, D {hw.volume(v[1])}", "volume_reverb": f"E 0x{v[2]:04X}, D 0x{v[3]:04X}",
            "SPUCNT": hw.spucnt(v[4]), "SPUSTAT": hw.spustat(v[5]), "reverb_inicio (mBASE)": f"0x{v[6] * 8:05X}",
            "transferencia_em": f"0x{v[7] * 8:05X}", "ENDX (vozes que chegaram ao fim)": f"0x{(v[9] << 16) | v[8]:06X}",
            "volume_do_CD": f"E {hw.volume(v[10])}, D {hw.volume(v[11])}"}


@ferramenta("spu_vozes", "As 24 vozes da SPU (ou uma): volume, taxa, endereço de início e de laço, ADSR e o volume atual do envelope (tocando ou não).", {"voz": {"type": "integer"}})
def spu_vozes(a):
    vozes = [int(a["voz"])] if a.get("voz") is not None else list(range(24))
    portas = [p for n in vozes for p in hw.porta_voz(n)]
    v = S.portas(portas)
    return {"vozes": [hw.voz(n, v[i * 8:i * 8 + 8]) for i, n in enumerate(vozes)]}


@ferramenta("cdrom_estado", "O HSTS do CD (1F801800h): o banco, tocando XA, as filas de parâmetro e de resposta, dado pendente, ocupado. As outras portas do CD se consomem ao serem lidas e ficam de fora.")
def cdrom_estado(a):
    return hw.hsts(S.portas([(0x1F801800, 1)])[0] & 0xFF)


@ferramenta("controle_sio", "A porta do controle e do cartão (SIO0): JOY_STAT, JOY_MODE, JOY_CTRL e JOY_BAUD. O RX não é lido (se consome).")
def controle_sio(a):
    v = S.portas(hw.PORTAS_SIO)
    return {"JOY_STAT": f"0x{v[0]:04X}", "tx_pronto": bool(v[0] & 1), "rx_tem_dado": bool(v[0] & 2), "ack": bool(v[0] & 0x80),
            "irq": bool(v[0] & 0x200), "JOY_MODE": f"0x{v[1]:04X}", "JOY_CTRL": f"0x{v[2]:04X}", "JOY_BAUD": f"0x{v[3]:04X}"}


@ferramenta("memoria_controle", "O controle de memória: os atrasos de cada região (BIOS, SPU, CD, expansão), o RAM_SIZE (1F801060h) e o controle do cache (FFFE0130h).")
def memoria_controle(a):
    v = S.portas(hw.PORTAS_MEMCTRL)
    return {n: f"0x{x:08X}" for n, x in zip(hw.NOMES_MEMCTRL, v)}


@ferramenta("ler_porta", "Lê uma porta de E/S qualquer (8, 16 ou 32 bits) pela CPU emulada. As que se consomem ao serem lidas são recusadas.",
            {"onde": {"type": "string"}, "bits": {"type": "integer", "enum": [8, 16, 32]}}, ["onde"])
def ler_porta(a):
    end = int(str(a["onde"]).lower().removesuffix("h"), 16)
    if end in MODOS_DOS_TIMERS:
        raise ValueError("o modo dos timers zera bits ao ser lido: use timers com ler_modo=true")
    v = S.portas([(end, {8: 1, 16: 2, 32: 4}[int(a.get("bits") or 32)])])[0]
    return {"porta": f"0x{end:08X}", "valor": f"0x{v:08X}", "portas_recusadas": {f"0x{k:08X}": t for k, t in PORTAS_QUE_CONSOMEM.items()}}

# ---------------------------------------------------------------- o jogo e o diagnóstico (32-35)


@ferramenta("tty", "As linhas do TTY do jogo desde a abertura da sessão (PS1ENGINE:, printf). Filtro opcional (ex.: FAIL).", {"linhas": {"type": "integer"}, "filtro": {"type": "string"}})
def tty(a):
    return {"linhas": S.tty(int(a.get("linhas") or 60), a.get("filtro"))}


@ferramenta("amostrar_pc", "Com o jogo rodando, pausa várias vezes e anota o PC e a função: mostra onde o jogo passa o tempo (ou se está preso num laço).",
            {"vezes": {"type": "integer"}, "intervalo": {"type": "number"}})
def amostrar_pc(a):
    pcs = S.amostrar_pc(int(a.get("vezes") or 10), float(a.get("intervalo") or 0.2))
    return {"amostras": [f"0x{p:08X} <{S.nome(p)}>" for p in pcs]}


@ferramenta("diagnosticar", "O diagnóstico completo: lê a CPU, as amostras do PC, as interrupções, o DMA, a GPU, a SPU, o CD, confere o ELF e o TTY, aplica as regras e escreve o relatório (problemas, o que não deu para saber, os limites do depurador). Mostre o relatório ao usuário para decidirem juntos.")
def diagnosticar_(a):
    return diagnosticar(S)


@ferramenta("relatorios", "Lista os relatórios de diagnóstico gravados (tools/ps1debug/relatorios) ou mostra um.", {"arquivo": {"type": "string"}})
def relatorios(a):
    pasta = Path(__file__).resolve().parent / "relatorios"
    if a.get("arquivo"):
        return {"texto": (pasta / Path(a["arquivo"]).name).read_text(encoding="utf-8")}
    return {"relatorios": sorted(p.name for p in pasta.glob("*.md"))[-20:] if pasta.exists() else []}


# ---------------------------------------------------------------- o protocolo MCP
def _resposta(id_, resultado=None, erro=None) -> None:
    m = {"jsonrpc": "2.0", "id": id_}
    if erro is not None:
        m["error"] = erro
    else:
        m["result"] = resultado
    sys.stdout.write(json.dumps(m, ensure_ascii=False) + "\n")
    sys.stdout.flush()


def tratar(msg: dict) -> None:
    metodo, id_ = msg.get("method"), msg.get("id")
    if metodo == "initialize":
        _resposta(id_, {"protocolVersion": msg.get("params", {}).get("protocolVersion", "2024-11-05"),
                        "capabilities": {"tools": {}}, "serverInfo": {"name": "ps1-depurador", "version": VERSAO}})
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
            conteudo = []
            if isinstance(r, tuple):
                r, png = r
                conteudo.append({"type": "image", "data": base64.b64encode(png).decode(), "mimeType": "image/png"})
            conteudo.insert(0, {"type": "text", "text": json.dumps(r, ensure_ascii=False, indent=1)})
            _resposta(id_, {"content": conteudo, "isError": False})
        except (ErroGdb, ValueError, OSError, KeyError) as e:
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
