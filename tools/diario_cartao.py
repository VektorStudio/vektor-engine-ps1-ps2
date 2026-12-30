"""Lê o diário de testes do cartão de memória do PS1 (diario.c do disco de teste) e escreve o relatório: o que deu errado
no console de verdade (25/10, pedido do usuário: o cartão via SD é trazido para o PC).

Uso: python tools/diario_cartao.py <imagem do cartão> [--projeto projects/ValeDoEspinho] [--saida relatorio.txt]
                                    [--mapa mapa_de_calor.html]

E2 (27/10): a versão 2 do diário traz o mapa de calor de cada sala (8 x 8 casas: o tempo do jogador em cada uma) e o
lugar de cada morte; --mapa escreve a página com os mapas (a sala vista de cima, o norte em cima).

A imagem: o cartão cru de 128 KB (.mcd/.mcr/.bin, como os cartões SD guardam: MemCard PRO, SD2PSX) ou a do DexDrive
(.gme, 3904 bytes de cabeçalho antes). O formato do cartão: a documentação pública do hardware (nocash psx-spx, "Memory
Card Data Format"): o bloco 0 com o diretório (os quadros 1 a 15 de 128 bytes: o estado no byte 0, o nome em 0x0A), os
blocos 1 a 15 com os arquivos. O diário: os 8192 bytes do arquivo "<código>DIARIO", o cabeçalho "SC" de 512 bytes e o
DiarioDados de include/diario.h (as mesmas posições; little-endian, como o PS1).
"""
import contextlib
import json
import os
import struct
import sys

CARTAO = 128 * 1024
BLOCO = 8192
CAB_SC = 512
MAGIC = 0x52414944  # "DIAR"
VERSOES = (1, 2)  # 2: o mapa de calor (E2)
CALOR = 8
SALAS, EVENTOS, LINHAS, LINHA_TAM = 16, 128, 44, 80
CAB_FMT = "<IHHIIHHHHIII"  # o começo do DiarioDados (36 bytes)
SALA_FMT = "<HHIHH"         # 12 bytes
EV_FMT = "<BBHIii"          # 16 bytes

TIPOS = {1: "sessão", 2: "quadro lento", 3: "fora da sala", 4: "caiu pelo chão", 5: "troca de sala lenta",
         6: "pilha quase cheia", 7: "erro no TTY", 8: "morte", 9: "final", 10: "o cartão falhou ao gravar",
         11: "RELATO DO TESTADOR (o menu de depuração)"}


def imagem_crua(dados: bytes) -> bytes:
    if len(dados) == CARTAO:
        return dados
    if len(dados) == CARTAO + 3904 and dados[:12].startswith(b"123-456-STD"):
        return dados[3904:]  # DexDrive (.gme)
    if len(dados) > CARTAO and dados[len(dados) - CARTAO:len(dados) - CARTAO + 2] == b"MC":
        return dados[len(dados) - CARTAO:]  # um cabeçalho qualquer antes do cartão
    raise ValueError(f"não parece uma imagem de cartão de PS1 ({len(dados)} bytes; o cru tem {CARTAO})")


def arquivos(cartao: bytes) -> dict[str, int]:
    """nome -> o bloco onde o arquivo começa (os quadros de diretório com o estado 0x51: o 1º bloco em uso)."""
    if cartao[:2] != b"MC":
        raise ValueError("o bloco 0 não começa com 'MC': não é um cartão de PS1 (ou está estragado)")
    achados = {}
    for i in range(1, 16):
        q = cartao[i * 128:(i + 1) * 128]
        if q[0] == 0x51:
            nome = q[0x0A:0x0A + 21].split(b"\0")[0].decode("ascii", "replace")
            achados[nome] = i
    return achados


def ler(cartao: bytes) -> dict | None:
    """O diário decodificado (ou None se o cartão não tem); ValueError se está estragado."""
    nomes = [n for n in arquivos(cartao) if n.endswith("DIARIO")]
    if not nomes:
        return None
    bloco = arquivos(cartao)[nomes[0]]
    d = cartao[bloco * BLOCO + CAB_SC:(bloco + 1) * BLOCO]
    cab = struct.unpack_from(CAB_FMT, d, 0)
    magic, versao, sessoes, gravacoes, quadros, pior, pior_sala, pilha_min, orcamento, ev_total, lin_total, chk = cab
    if magic != MAGIC or versao not in VERSOES:
        raise ValueError(f"o arquivo {nomes[0]} não é um diário desta versão (magic {magic:#x}, versão {versao})")
    tam = struct.calcsize(CAB_FMT) + SALAS * 12 + EVENTOS * 16 + LINHAS * LINHA_TAM + (SALAS * CALOR * CALOR if versao >= 2 else 0)
    palavras = struct.unpack_from(f"<{tam // 4}I", d, 0)
    x = 0
    for k, w in enumerate(palavras):
        if k != 8:  # o campo do checksum (o 9º uint32)
            x ^= w
    if x ^ 0x5A5A5A5A != chk:
        raise ValueError(f"o diário {nomes[0]} está com o checksum errado (a gravação foi cortada?)")
    p = struct.calcsize(CAB_FMT)
    salas = []
    for i in range(SALAS):
        v, pl, q, ac, an = struct.unpack_from(SALA_FMT, d, p + i * 12)
        salas.append({"visitas": v, "pior": pl, "quadros": q, "acima": ac, "anomalias": an})
    p += SALAS * 12
    eventos = []
    n = min(ev_total, EVENTOS)
    for k in range(ev_total - n, ev_total):  # do mais antigo ao mais novo do anel
        t, s, ex, q, a, b = struct.unpack_from(EV_FMT, d, p + (k % EVENTOS) * 16)
        eventos.append({"tipo": t, "sala": s, "sessao": ex, "quadro": q, "a": a, "b": b})
    p += EVENTOS * 16
    linhas = [d[p + i * LINHA_TAM:p + (i + 1) * LINHA_TAM].split(b"\0")[0].decode("latin-1") for i in range(LINHAS)]
    p += LINHAS * LINHA_TAM
    calor = [list(d[p + i * CALOR * CALOR:p + (i + 1) * CALOR * CALOR]) for i in range(SALAS)] if versao >= 2 else []
    return {"arquivo": nomes[0], "sessoes": sessoes, "gravacoes": gravacoes, "quadros": quadros, "pior": pior,
            "pior_sala": pior_sala, "pilha_min": pilha_min, "orcamento": orcamento, "eventos_total": ev_total,
            "linhas_total": lin_total, "salas": salas, "eventos": eventos, "linhas": linhas, "versao": versao,
            "calor": calor}


def nomes_das_salas(projeto: str | None) -> dict[int, str]:
    if not projeto:
        return {}
    try:
        w = json.load(open(os.path.join(projeto, "rooms.json"), encoding="utf-8"))
        return {r["id"]: r.get("name", "") for r in w.get("rooms", [])}
    except (OSError, ValueError):
        return {}


def limites_das_salas(projeto: str | None) -> dict[int, tuple[float, float, float, float]]:
    """id -> (x0, z0, x1, z1) em metros (o boundsMin/boundsMax do rooms.json): para pôr as mortes no mapa."""
    if not projeto:
        return {}
    try:
        w = json.load(open(os.path.join(projeto, "rooms.json"), encoding="utf-8"))
        return {r["id"]: (r["boundsMin"][0], r["boundsMin"][2], r["boundsMax"][0], r["boundsMax"][2]) for r in w.get("rooms", [])}
    except (OSError, ValueError, KeyError, IndexError):
        return {}


def mapa_html(di: dict, salas_nome: dict[int, str], limites: dict[int, tuple[float, float, float, float]]) -> str:
    """E2: a página com o mapa de calor de cada sala visitada (8 x 8 casas, o norte em cima) e as mortes (x vermelho)."""
    import html
    mortes = {}
    for e in di["eventos"]:
        if e["tipo"] == 8:
            mortes.setdefault(e["sala"], []).append((e["a"] / 1024, e["b"] / 1024))
    partes = []
    for i, cel in enumerate(di["calor"]):
        if not any(cel) and i not in mortes:
            continue
        topo = max(cel) or 1
        quadros = []
        for lin in range(CALOR - 1, -1, -1):  # a linha 0 é o -Z (o sul): desenha de cima (norte) para baixo
            for col in range(CALOR):
                v = cel[lin * CALOR + col]
                t = v / topo
                cor = f"rgba(230, {int(200 * (1 - t))}, 40, {0.12 + 0.88 * t:.2f})" if v else "transparent"
                quadros.append(f'<div class="c" style="background:{cor}" title="{v} (cerca de {v} s)"></div>')
        marcas = ""
        if i in limites and i in mortes:
            x0, z0, x1, z1 = limites[i]
            for mx, mz in mortes[i]:
                px = (mx - x0) / max(1e-6, x1 - x0) * 100
                pz = (1 - (mz - z0) / max(1e-6, z1 - z0)) * 100
                marcas += f'<div class="m" style="left:{px:.1f}%;top:{pz:.1f}%" title="morte em x={mx:.1f} z={mz:.1f}">x</div>'
        nome = html.escape(f"Sala {i}" + (f": {salas_nome[i]}" if i in salas_nome else ""))
        info = f"{sum(cel)} s marcados, {len(mortes.get(i, []))} morte(s)"
        partes.append(f'<section><h2>{nome}</h2><p>{info}</p><div class="g">{"".join(quadros)}{marcas}</div></section>')
    corpo = "".join(partes) or "<p>O diário não tem o mapa de calor (é da versão 1, antes de 27/10) ou ninguém jogou ainda.</p>"
    return ("<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><title>Mapa de calor</title><style>"
            ":root{--fundo:#16161d;--texto:#e8e6e3;--grade:#3a3a46}body{background:var(--fundo);color:var(--texto);"
            "font-family:system-ui,sans-serif;margin:16px}main{display:flex;flex-wrap:wrap;gap:24px}"
            ".g{position:relative;display:grid;grid-template-columns:repeat(8,28px);grid-template-rows:repeat(8,28px);"
            "border:1px solid var(--grade)}.c{border:1px solid var(--grade)}"
            ".m{position:absolute;transform:translate(-50%,-50%);color:#ff4040;font-weight:700;font-size:18px}"
            "h2{font-size:15px;margin:0 0 4px}p{margin:0 0 6px;font-size:12px;opacity:.8}</style></head><body>"
            f"<h1>Mapa de calor: {html.escape(di['arquivo'])}</h1><p>Onde o jogador passou mais tempo (mais forte = mais "
            "tempo; o norte em cima) e onde morreu (x).</p><main>" + corpo + "</main></body></html>")


def relatorio(di: dict, salas_nome: dict[int, str]) -> list[str]:
    def sala(i):
        return f"sala {i}" + (f" ({salas_nome[i]})" if i in salas_nome else "")
    fps = 30 if di["orcamento"] > 300 else 60
    r = [f"DIÁRIO DE TESTE: {di['arquivo']}",
         f"  sessões: {di['sessoes']} | gravações: {di['gravacoes']} | quadros de jogo: {di['quadros']} "
         f"(~{di['quadros'] / fps / 60:.1f} min a {fps} quadros/s)",
         f"  o pior quadro: {di['pior']} linhas de CPU, na {sala(di['pior_sala'])} (o orçamento: {di['orcamento']})",
         f"  a pilha: o mínimo livre {di['pilha_min']} bytes" if di["pilha_min"] != 0xFFFF else "  a pilha: sem medida",
         ""]
    problemas = []
    if di["pior"] > di["orcamento"] > 0:
        problemas.append(f"lentidão: o quadro passou do orçamento (o pior, {di['pior']} de {di['orcamento']} linhas, na "
                         f"{sala(di['pior_sala'])})")
    if di["pilha_min"] < 4096:
        problemas.append(f"a pilha chegou a {di['pilha_min']} bytes livres (perto de acabar: risco de travar)")
    contagem = {}
    for e in di["eventos"]:
        contagem[e["tipo"]] = contagem.get(e["tipo"], 0) + 1
    if contagem.get(3):
        problemas.append(f"o jogador saiu dos limites da sala {contagem[3]} vez(es): atravessou uma parede (a colisão falhou)")
    if contagem.get(4):
        problemas.append(f"o jogador caiu pelo chão {contagem[4]} vez(es)")
    if contagem.get(5):
        problemas.append(f"troca de sala demorada {contagem[5]} vez(es) (mais de 5 s: o leitor de CD lendo devagar ou repetindo)")
    if contagem.get(6):
        problemas.append("a pilha ficou abaixo de 4 KB")
    if contagem.get(7):
        problemas.append(f"{contagem[7]} linha(s) de erro do jogo (abaixo)")
    if contagem.get(10):
        problemas.append("o cartão falhou ao gravar o diário (o cartão cheio, solto ou com mau contato?)")
    r.append("FORA DO NORMAL:" if problemas else "FORA DO NORMAL: nada")
    r += [f"  - {p}" for p in problemas]
    r += ["", "AS SALAS (as visitadas):", "  sala | visitas | quadros | pior | acima do orçamento | anomalias"]
    for i, s in enumerate(di["salas"]):
        if s["visitas"] or s["quadros"]:
            r.append(f"  {sala(i)} | {s['visitas']} | {s['quadros']} | {s['pior']} | {s['acima']} | {s['anomalias']}")
    r += ["", f"OS EVENTOS (os {len(di['eventos'])} mais novos de {di['eventos_total']}):"]
    for e in di["eventos"]:
        t = TIPOS.get(e["tipo"], f"tipo {e['tipo']}")
        extra = {2: f"{e['a']} linhas (o orçamento {e['b']})", 3: f"x={e['a'] / 1024:.2f} m z={e['b'] / 1024:.2f} m",
                 4: f"y={e['a'] / 1024:.2f} m", 5: f"{e['a']} vblanks (~{e['a'] / 60:.1f} s), vindo da sala {e['b']}",
                 6: f"{e['a']} bytes livres", 7: di["linhas"][e["a"]] if 0 <= e["a"] < LINHAS else "",
                 9: f"o final {['B (o do roteiro)', 'A', 'C', '3'][e['a']] if 0 <= e['a'] < 4 else e['a']}",
                 10: f"o código {e['a']}", 1: f"a sessão {e['a']}",
                 11: f"x={e['a'] / 1024:.2f} m z={e['b'] / 1024:.2f} m"}.get(e["tipo"], "")
        r.append(f"  [sessão {e['sessao']}, quadro {e['quadro']}] {t} — {sala(e['sala'])}: {extra}")
    erros = [l for l in di["linhas"] if l]
    if erros:
        r += ["", f"AS LINHAS DE ERRO DO JOGO (as {len(erros)} guardadas de {di['linhas_total']}):"] + [f"  {l}" for l in erros]
    return r


def main() -> int:
    with contextlib.suppress(AttributeError, ValueError):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")  # os acentos no terminal do Windows
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    projeto = sys.argv[sys.argv.index("--projeto") + 1] if "--projeto" in sys.argv else None
    saida = sys.argv[sys.argv.index("--saida") + 1] if "--saida" in sys.argv else None
    try:
        cartao = imagem_crua(open(sys.argv[1], "rb").read())
        di = ler(cartao)
    except (OSError, ValueError) as ex:
        print(f"ERRO: {ex}")
        return 1
    if di is None:
        nomes = ", ".join(arquivos(cartao)) or "nenhum"
        print(f"O cartão não tem o diário de teste (os arquivos: {nomes}). Jogou com o disco de teste (game_analise.cue)?")
        return 1
    texto = relatorio(di, nomes_das_salas(projeto))
    print("\n".join(texto))
    if saida:
        with open(saida, "w", encoding="utf-8") as f:
            f.write("\n".join(texto) + "\n")
    mapa = sys.argv[sys.argv.index("--mapa") + 1] if "--mapa" in sys.argv else None
    if mapa:
        with open(mapa, "w", encoding="utf-8") as f:
            f.write(mapa_html(di, nomes_das_salas(projeto), limites_das_salas(projeto)))
        print(f"o mapa de calor: {mapa}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
