"""O analisador da bancada no PC (13/11/2026, o aval do usuário para ir além das ferramentas da época).

As ferramentas de diagnóstico do PS2 dos anos 2000 rodavam só no console: davam "passou/falhou" na tela, com limites
fixos, sem histórico e sem comparar consoles. Aqui o PC lê o que a bancada gravou (a pasta BANCADA/ do pendrive ou do
cartão copiada para o PC, uma ou várias) e faz o que o console não faz:

1. **A frota:** compara cada console com os outros da mesma família pela mediana e pelo desvio absoluto mediano (MAD),
   com o z-score robusto de Iglewicz e Hoaglin (|z| > 3,5 = fora do normal). A faixa normal sai das medidas reais, não de
   um número inventado. Com menos de 5 consoles na família, só mostra os valores (a frota é pequena para dizer "normal").
2. **O mapa da superfície do disco** (MAPA_SUPERFICIE.CSV, do Checkup geral): tira a tendência (a velocidade muda com o
   raio), procura os pontos fora da curva (resíduo > 4 MAD: risco, sujeira, defeito numa faixa), os degraus (uma faixa
   contínua mais lenta) e a periodicidade (a transformada de Fourier discreta do resíduo: um pico com mais de 30% da
   energia = padrão que se repete ao longo do disco, como disco empenado ou excêntrico, ou o trilho/engrenagem do
   carrinho). Também mede o tempo de busca ao longo do disco.
3. **O aprendizado com os consertos:** cada sessão grava o SINTOMAS.CSV; depois do conserto o técnico escreve, na pasta da
   sessão, um SOLUCAO.CSV ("componente;resolveu", com o id do componente da base, e "sim" ou "nao"). O analisador junta
   tudo e sugere pesos novos para a base (uma atualização bayesiana: o peso atual vira a crença inicial, e cada conserto
   confirmado ou não confirmado move a estimativa). A sugestão vai para PESOS_SUGERIDOS.CSV: o usuário revisa antes de
   mudar o dados/bancada/componentes.json (nada muda sozinho).

Uso:
  python tools/bancada/analisar.py <pasta BANCADA> [<outra pasta BANCADA> ...] [--saida <pasta>]
Saída: ANALISE.HTML (abre no navegador, sem internet), ANALISE.json e PESOS_SUGERIDOS.CSV (na pasta de saída; por padrão
a primeira pasta BANCADA dada: só arquivos novos dentro dela).
"""
from __future__ import annotations

import cmath
import html
import json
import sys
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[2]
BASE = RAIZ / "dados" / "bancada" / "componentes.json"

# as medidas comparadas na frota: (arquivo, chave, nome, menor é melhor)
MEDIDAS = [
    ("MEDIDAS.CSV", "leitor_pronto_us", "Leitor: tempo até ficar pronto (us)", True),
    ("MEDIDAS.CSV", "leitor_busca_ida_us", "Leitor: busca longa, ida (us)", True),
    ("MEDIDAS.CSV", "leitor_busca_volta_us", "Leitor: busca longa, volta (us)", True),
    ("MEDIDAS.CSV", "leitor_interna_us_setor", "Leitor: zona interna (us/setor)", True),
    ("MEDIDAS.CSV", "leitor_media_us_setor", "Leitor: zona média (us/setor)", True),
    ("MEDIDAS.CSV", "leitor_externa_us_setor", "Leitor: zona externa (us/setor)", True),
    ("MEDIDAS.CSV", "cartao_gravar_us", "Cartão: gravar 16 KB (us)", True),
    ("MEDIDAS.CSV", "controle_ruido", "Controle: variação parado (milésimos)", True),
    ("RELOGIOS.CSV", "relogio_ppm", "Cristal do EE contra o relógio do Mechacon (ppm)", None),
    ("RELOGIOS.CSV", "vsync_ns_desvio", "VSync: desvio padrão (ns)", True),
    ("RELOGIOS.CSV", "sif_mediana_us", "SIF: mediana de um pedido (us)", True),
    ("RELOGIOS.CSV", "sif_max_us", "SIF: pior pedido (us)", True),
]


# ---------------------------------------------------------------- leitura


def ler_csv(arq: Path) -> list[list[str]]:
    if not arq.is_file():
        return []
    linhas = arq.read_text(encoding="utf-8", errors="replace").splitlines()
    return [l.split(";") for l in linhas[1:] if l.strip()]


def ler_chaves(arq: Path, avisos: list[str] | None = None) -> dict[str, int]:
    out = {}
    for n, c in enumerate(ler_csv(arq), start=2):
        if len(c) >= 2:
            try:
                out[c[0]] = int(c[1])
            except ValueError:
                # BM4 (28/11): a linha que não converte é avisada, não pulada calada
                if avisos is not None:
                    avisos.append(f"{arq.parent.name}/{arq.name}, linha {n}: '{';'.join(c)[:60]}' não é um número")
    return out


FIM = "FIM DO RELATÓRIO DA BANCADA"  # o BANCADA_FIM do bancada.h (da versão 1.1 em diante)


def conferir_relatorio(ses: Path, avisos: list[str]) -> str:
    """BM4: a versão (1ª linha do RELATORIO.TXT), o fim do relatório (1.1 em diante) e a sessão cancelada. Devolve a versão."""
    arq = ses / "RELATORIO.TXT"
    if not arq.is_file():
        return ""
    texto = arq.read_text(encoding="utf-8", errors="replace")
    primeira = texto.split("\n", 1)[0]
    versao = primeira.split("versão", 1)[1].strip() if "versão" in primeira else ""
    if not versao:
        avisos.append(f"{ses.name}/RELATORIO.TXT: sem a linha da versão no começo (o arquivo é da bancada?)")
    elif not versao.startswith("1.0") and FIM not in texto:
        avisos.append(f"{ses.name}/RELATORIO.TXT (versão {versao}): sem a linha de fim, o relatório foi cortado ou a gravação parou no meio")
    if "SESSÃO CANCELADA" in texto:
        avisos.append(f"{ses.name}: a sessão foi cancelada (SELECT), as medidas são parciais")
    return versao


def carregar(pastas: list[Path]) -> list[dict]:
    """Uma entrada por sessão: o console, a família, a sessão, as medidas, o mapa, os sintomas e a solução."""
    sessoes = []
    vistas: set[tuple[str, str]] = set()  # a mesma sessão no pendrive e no cartão entra uma vez só (M14 da revisão final)
    for banc in pastas:
        familias = {c[0]: c[1] for c in ler_csv(banc / "INDICE.CSV") if len(c) >= 2}
        for cons in sorted((banc / "CONSOLES").glob("*")) if (banc / "CONSOLES").is_dir() else []:
            for ses in sorted(cons.glob("SESSAO_*")):
                if (cons.name, ses.name) in vistas:
                    continue
                vistas.add((cons.name, ses.name))
                avisos: list[str] = []
                versao = conferir_relatorio(ses, avisos)
                med = {}
                for arq in ("MEDIDAS.CSV", "RELOGIOS.CSV"):
                    for k, v in ler_chaves(ses / arq, avisos).items():
                        med[(arq, k)] = v
                if (("RELOGIOS.CSV", "relogio_medido") in med) and not med[("RELOGIOS.CSV", "relogio_medido")]:
                    med.pop(("RELOGIOS.CSV", "relogio_ppm"), None)
                # os relatórios antigos gravavam 0 no que a sessão não mediu (a Rápida não mede o SIF nem o VSync): zero
                # nesses campos não é medida e não entra na frota (achado M6, 13/11)
                # (a média de um quadro e a mediana de um pedido ao IOP nunca são 0 quando medidas; o desvio pode ser)
                for sinal, chaves in (("vsync_us_media", ("vsync_us_media", "vsync_ns_desvio")), ("sif_mediana_us", ("sif_mediana_us", "sif_p95_us", "sif_max_us"))):
                    if str(med.get(("RELOGIOS.CSV", sinal), "0")).strip() in ("0", ""):
                        for k in chaves:
                            med.pop(("RELOGIOS.CSV", k), None)
                mapa = []
                for n, c in enumerate(ler_csv(ses / "MAPA_SUPERFICIE.CSV"), start=2):
                    try:
                        mapa.append({"lba": int(c[1]), "pos": int(c[2]) / 1000.0, "busca": int(c[3]), "seq": int(c[4]), "setores": int(c[5]), "erro": int(c[6])})
                    except (ValueError, IndexError):
                        avisos.append(f"{ses.name}/MAPA_SUPERFICIE.CSV, linha {n}: '{';'.join(c)[:60]}' fora do formato")
                sintomas = {c[0]: int(c[1]) for c in ler_csv(ses / "SINTOMAS.CSV") if len(c) >= 2 and c[1].isdigit()}
                solucao = [(c[0].strip(), c[1].strip().lower() in ("sim", "s", "1")) for c in ler_csv(ses / "SOLUCAO.CSV") if len(c) >= 2]
                nvm_arq = ses / "NVM_BACKUP.BIN"
                nvm = nvm_arq.read_bytes() if nvm_arq.is_file() else None
                sessoes.append({"console": cons.name, "familia": familias.get(cons.name, ""), "sessao": ses.name, "pasta": str(ses),
                                "medidas": med, "mapa": mapa, "sintomas": sintomas, "solucao": solucao, "nvm": nvm,
                                "versao": versao, "avisos": [f"{cons.name}: {a}" for a in avisos]})
    return sessoes


# ---------------------------------------------------------------- 1. a frota


def mediana(v: list[float]) -> float:
    s = sorted(v)
    n = len(s)
    return 0.0 if n == 0 else (s[n // 2] if n % 2 else (s[n // 2 - 1] + s[n // 2]) / 2.0)


def z_robusto(x: float, valores: list[float]) -> float | None:
    """O z-score modificado (Iglewicz e Hoaglin): 0,6745 (x - mediana) / MAD. None se o MAD for 0."""
    med = mediana(valores)
    mad = mediana([abs(v - med) for v in valores])
    if mad == 0:
        return None
    return 0.6745 * (x - med) / mad


def frota(sessoes: list[dict]) -> list[dict]:
    """Para cada console, a última sessão com cada medida, comparada com os outros consoles da mesma família."""
    # a sessão mais recente de cada console POR MEDIDA (achado B10, 13/11): uma Rápida depois de um Geral não apaga as
    # medidas do Geral; a ordem é o número da SESSAO_nnnn, não a ordem das pastas passadas
    def numero(s: dict) -> int:
        try:
            return int(s["sessao"].split("_")[-1])
        except ValueError:
            return 0

    consoles: dict[tuple[str, str], list[dict]] = {}
    for s in sessoes:
        consoles.setdefault((s["familia"], s["console"]), []).append(s)
    for lista in consoles.values():
        lista.sort(key=numero)
    achados = []
    for (arq, chave, nome, menor) in MEDIDAS:
        por_familia: dict[str, list[tuple[str, float]]] = {}
        nao_medidos: list[tuple[str, str]] = []
        for (fam, cons), lista in consoles.items():
            com = [s for s in lista if (arq, chave) in s["medidas"]]
            if com:
                try:
                    por_familia.setdefault(fam, []).append((cons, float(com[-1]["medidas"][(arq, chave)])))
                except ValueError:
                    pass
            else:
                nao_medidos.append((fam, cons))
        # BM4 (28/11): o console sem a medida aparece como "não medido" (fora da mediana), em vez de sumir ou de entrar como 0
        for fam, cons in nao_medidos:
            achados.append({"familia": fam, "console": cons, "medida": nome, "valor": None, "mediana_familia": None, "consoles": 0,
                            "z": None, "fora_do_normal": False, "nao_medido": True})
        for fam, itens in por_familia.items():
            valores = [v for _, v in itens]
            med = mediana(valores)
            for cons, v in itens:
                z = z_robusto(v, valores) if len(valores) >= 5 else None
                fora = z is not None and abs(z) > 3.5 and (menor is None or (z > 0) == menor)
                achados.append({"familia": fam, "console": cons, "medida": nome, "valor": v, "mediana_familia": med, "consoles": len(valores),
                                "z": None if z is None else round(z, 2), "fora_do_normal": fora, "nao_medido": False})
    return achados


# ---------------------------------------------------------------- 2. o mapa da superfície


def regressao(x: list[float], y: list[float]) -> tuple[float, float]:
    n = len(x)
    mx, my = sum(x) / n, sum(y) / n
    sxx = sum((a - mx) ** 2 for a in x)
    b = 0.0 if sxx == 0 else sum((a - mx) * (c - my) for a, c in zip(x, y)) / sxx
    return my - b * mx, b


def espectro(r: list[float]) -> list[float]:
    """A magnitude ao quadrado da DFT do resíduo, das frequências 1 a n/2 (ciclos ao longo do disco)."""
    n = len(r)
    out = []
    for k in range(1, n // 2 + 1):
        s = sum(r[t] * cmath.exp(-2j * cmath.pi * k * t / n) for t in range(n))
        out.append(abs(s) ** 2)
    return out


def analisar_mapa(mapa: list[dict]) -> dict | None:
    bons = [p for p in mapa if not p["erro"] and p["seq"] > 0]
    if len(bons) < 16:
        return None
    x = [p["pos"] for p in bons]
    y = [p["seq"] / p["setores"] for p in bons]  # us por setor
    a, b = regressao(x, y)
    res = [yy - (a + b * xx) for xx, yy in zip(x, y)]
    med_res = mediana(res)
    mad = mediana([abs(r - med_res) for r in res]) or 1e-9
    # fora da curva: mais de 4 MAD acima E mais de 25% do tempo típico por setor. Com dados uniformes o MAD é quase zero e
    # qualquer variação viraria "defeito"; no PCSX2 a variação normal do bloco chega a ~15%. Uma releitura num leitor real
    # custa ao menos uma volta do disco a mais (dezenas de por cento no bloco de 16 setores)
    limite = max(4.0 * mad, 0.25 * mediana(y))
    anomalos = [i for i, r in enumerate(res) if r - med_res > limite]
    # degraus: 3 ou mais pontos anômalos seguidos = uma faixa do disco mais lenta
    faixas, atual = [], []
    for i in anomalos:
        if atual and i != atual[-1] + 1:
            if len(atual) >= 3:
                faixas.append(atual)
            atual = []
        atual.append(i)
    if len(atual) >= 3:
        faixas.append(atual)
    esp = espectro(res)
    total = sum(esp) or 1e-9
    k = max(range(len(esp)), key=lambda i: esp[i])
    # a amplitude do harmônico (2|X_k|/n) contra o tempo típico por setor: um pico que concentra a energia mas é minúsculo
    # (uma curva lisa, só ruído numérico) não conta
    amplitude = 2 * (esp[k] ** 0.5) / len(res)
    periodico = esp[k] / total > 0.30 and amplitude > 0.03 * mediana(y)
    busca = [p["busca"] for p in bons]
    return {
        "pontos": len(mapa), "pontos_com_erro": len(mapa) - len(bons),
        "tendencia_us_por_setor_centro": round(a, 2), "tendencia_us_por_setor_borda": round(a + b, 2),
        "pontos_fora_da_curva": [{"lba": bons[i]["lba"], "pos_pct": round(bons[i]["pos"] * 100, 1), "us_por_setor": round(y[i], 1)} for i in anomalos],
        "faixas_lentas": [{"de_pct": round(bons[f[0]]["pos"] * 100, 1), "ate_pct": round(bons[f[-1]]["pos"] * 100, 1), "pontos": len(f)} for f in faixas],
        "periodico": periodico, "frequencia_ciclos": k + 1, "energia_do_pico_pct": round(100 * esp[k] / total, 1),
        "busca_mediana_us": mediana(busca), "busca_max_us": max(busca),
        "_x": x, "_y": y, "_tend": [a + b * xx for xx in x], "_anom": anomalos,
    }


def interpretar_mapa(m: dict) -> list[str]:
    """O que o mapa sugere, sempre como hipótese a medir (nunca como defeito afirmado)."""
    t = []
    if m["pontos_com_erro"]:
        t.append(f"{m['pontos_com_erro']} ponto(s) com erro de leitura: limpar a lente e repetir; se ficar no mesmo lugar com outro disco, é o leitor.")
    if m["faixas_lentas"]:
        for f in m["faixas_lentas"]:
            t.append(f"faixa mais lenta de {f['de_pct']}% a {f['ate_pct']}% do disco ({f['pontos']} pontos seguidos): risco ou sujeira no disco "
                     "nessa faixa, ou o carrinho agarrando ali; repetir com outro disco separa os dois.")
    elif m["pontos_fora_da_curva"]:
        t.append(f"{len(m['pontos_fora_da_curva'])} ponto(s) isolado(s) 25% ou mais lentos que a curva: possível releitura nesses pontos "
                 "(defeito pontual do disco usado, mais provável que do leitor); repetir com outro disco.")
    if m["periodico"]:
        t.append(f"padrão periódico ({m['frequencia_ciclos']} ciclo(s) ao longo do disco, {m['energia_do_pico_pct']}% da variação): disco empenado ou "
                 "excêntrico, ou o trilho/engrenagem do carrinho com um ponto que se repete; repetir com outro disco separa o disco do leitor.")
    if not t:
        t.append("curva lisa: nenhum ponto, faixa ou padrão fora do normal.")
    return t


# ---------------------------------------------------------------- 3. o aprendizado com os consertos


def pesos_sugeridos(sessoes: list[dict]) -> list[dict]:
    """Para cada par (sintoma, componente) com consertos registrados: a taxa de acerto com a crença inicial do peso atual
    (Beta(peso, 4 - peso): peso 3 = 75% de crença inicial) e o peso sugerido (1 a 3)."""
    base = json.loads(BASE.read_text(encoding="utf-8"))
    peso_atual = {(s["id"], c["id"]): s["peso"] for c in base["componentes"] for s in c["sintomas"]}
    contagem: dict[tuple[str, str], list[int]] = {}
    for s in sessoes:
        for comp, resolveu in s["solucao"]:
            for sint in s["sintomas"]:
                c = contagem.setdefault((sint, comp), [0, 0])
                c[0 if resolveu else 1] += 1
    out = []
    for (sint, comp), (sim, nao) in sorted(contagem.items()):
        p = peso_atual.get((sint, comp), 0)
        alfa, beta = (p, 4 - p) if p else (1, 3)
        taxa = (alfa + sim) / (alfa + beta + sim + nao)
        sugerido = 3 if taxa >= 0.6 else (2 if taxa >= 0.35 else 1)
        out.append({"sintoma": sint, "componente": comp, "resolveu": sim, "nao_resolveu": nao, "peso_atual": p, "taxa_estimada": round(taxa, 2),
                    "peso_sugerido": sugerido, "muda": sugerido != p})
    return out


# ---------------------------------------------------------------- a saída


def svg_mapa(m: dict) -> str:
    w, h, pad = 600, 180, 30
    ys = m["_y"] + m["_tend"]
    lo, hi = min(ys), max(ys)
    hi = hi if hi > lo else lo + 1

    def px(x, y):
        return pad + x * (w - 2 * pad), h - pad - (y - lo) / (hi - lo) * (h - 2 * pad)

    pts = " ".join(f"{px(x, y)[0]:.1f},{px(x, y)[1]:.1f}" for x, y in zip(m["_x"], m["_y"]))
    tend = " ".join(f"{px(x, y)[0]:.1f},{px(x, y)[1]:.1f}" for x, y in zip(m["_x"], m["_tend"]))
    anom = "".join(f'<circle cx="{px(m["_x"][i], m["_y"][i])[0]:.1f}" cy="{px(m["_x"][i], m["_y"][i])[1]:.1f}" r="4" fill="#c0392b"/>' for i in m["_anom"])
    return (f'<svg width="{w}" height="{h}" role="img" aria-label="tempo por setor ao longo do disco">'
            f'<polyline points="{pts}" fill="none" stroke="#3a6ea5" stroke-width="1.5"/>'
            f'<polyline points="{tend}" fill="none" stroke="#999" stroke-dasharray="4 3"/>{anom}'
            f'<text x="{pad}" y="{h - 8}" font-size="11">centro</text><text x="{w - pad - 30}" y="{h - 8}" font-size="11">borda</text>'
            f'<text x="4" y="14" font-size="11">{hi:.0f} us/setor</text><text x="4" y="{h - pad}" font-size="11">{lo:.0f}</text></svg>')


# ---------------------------------------------------------------- 4. a NVM entre sessões (BC7, parte D)


def _numero_sessao(s: dict) -> int:
    try:
        return int(s["sessao"].split("_")[-1])
    except ValueError:
        return 0


def comparar_nvm(sessoes: list[dict]) -> list[dict]:
    """Para cada console, a NVM (o NVM_BACKUP.BIN, só leitura) de cada sessão contra a da sessão anterior: quantos bytes
    mudaram e em que faixas. Serve para separar "a bateria do relógio" de "a NVM não grava": se o técnico mudou uma
    configuração no menu da BIOS (idioma, fuso) entre as duas sessões e a NVM não mudou nada, a configuração não está
    sendo gravada. O lugar de cada configuração dentro da NVM não está documentado no projeto: a comparação é da NVM
    inteira, e as faixas que mudaram são só o endereço."""
    por_console: dict[str, list[dict]] = {}
    for s in sessoes:
        if s.get("nvm"):
            por_console.setdefault(s["console"], []).append(s)
    saida = []
    for cons, lista in sorted(por_console.items()):
        lista.sort(key=_numero_sessao)
        for a, b in zip(lista, lista[1:]):
            na, nb = a["nvm"], b["nvm"]
            n = min(len(na), len(nb))
            dif = [i for i in range(n) if na[i] != nb[i]]
            faixas: list[list[int]] = []
            for i in dif:
                if faixas and i <= faixas[-1][1] + 1:
                    faixas[-1][1] = i
                else:
                    faixas.append([i, i])
            saida.append({"console": cons, "de": a["sessao"], "para": b["sessao"], "bytes_comparados": n, "tamanhos_iguais": len(na) == len(nb),
                          "bytes_diferentes": len(dif), "faixas": [f"0x{x:03X}-0x{y:03X}" for x, y in faixas]})
    return saida


def gerar(pastas: list[Path], saida: Path) -> dict:
    sessoes = carregar(pastas)
    resultado = {"sessoes": len(sessoes), "consoles": sorted({s["console"] for s in sessoes}), "frota": frota(sessoes), "mapas": [], "pesos": pesos_sugeridos(sessoes),
                 "nvm": comparar_nvm(sessoes), "avisos": [a for s in sessoes for a in s["avisos"]],
                 "versoes": {f"{s['console']}/{s['sessao']}": s["versao"] for s in sessoes if s["versao"]}}
    partes = ["<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><title>Análise da bancada</title><style>"
              "body{font-family:sans-serif;max-width:960px;margin:1em auto;padding:0 16px}td,th{border:1px solid #999;padding:2px 6px}"
              "table{border-collapse:collapse;margin:.5em 0}.fora{background:#f8d7d4}</style></head><body>",
              f"<h1>Análise da bancada</h1><p>{len(sessoes)} sessão(ões) de {len(resultado['consoles'])} console(s). A faixa normal sai da comparação "
              "entre consoles da mesma família (com 5 ou mais); nada aqui afirma defeito: aponta o que medir.</p>",
              "<h2>Comparação entre consoles</h2><table><tr><th>Console</th><th>Família</th><th>Medida</th><th>Valor</th><th>Mediana da família</th>"
              "<th>Consoles</th><th>z robusto</th></tr>"]
    for a in sorted(resultado["frota"], key=lambda a: (not a["fora_do_normal"], a["nao_medido"], a["console"], a["medida"])):
        valor = "não medido" if a["nao_medido"] else f"{a['valor']:.0f}"
        mediana_f = "-" if a["mediana_familia"] is None else f"{a['mediana_familia']:.0f}"
        partes.append(f"<tr class=\"{'fora' if a['fora_do_normal'] else ''}\"><td>{html.escape(a['console'])}</td><td>{html.escape(a['familia'])}</td>"
                      f"<td>{html.escape(a['medida'])}</td><td>{valor}</td><td>{mediana_f}</td><td>{a['consoles']}</td>"
                      f"<td>{'-' if a['z'] is None else a['z']}</td></tr>")
    partes.append("</table>")
    if resultado["avisos"]:
        partes.append("<h2>Avisos da leitura</h2><ul>" + "".join(f"<li>{html.escape(t)}</li>" for t in resultado["avisos"]) + "</ul>")
    partes.append("<h2>Mapa da superfície do disco</h2>")
    for s in sessoes:
        m = analisar_mapa(s["mapa"]) if s["mapa"] else None
        if not m:
            continue
        leitura = interpretar_mapa(m)
        resultado["mapas"].append({"console": s["console"], "sessao": s["sessao"], **{k: v for k, v in m.items() if not k.startswith("_")}, "leitura": leitura})
        partes.append(f"<h3>{html.escape(s['console'])} - {html.escape(s['sessao'])}</h3>{svg_mapa(m)}<p>Tendência: {m['tendencia_us_por_setor_centro']} us/setor "
                      f"no centro, {m['tendencia_us_por_setor_borda']} na borda. Busca: mediana {m['busca_mediana_us']:.0f} us, pior {m['busca_max_us']} us.</p><ul>"
                      + "".join(f"<li>{html.escape(t)}</li>" for t in leitura) + "</ul>")
    partes.append("<h2>Pesos sugeridos pelos consertos</h2>")
    if resultado["pesos"]:
        partes.append("<table><tr><th>Sintoma</th><th>Componente</th><th>Resolveu</th><th>Não resolveu</th><th>Peso atual</th><th>Taxa</th><th>Sugerido</th></tr>")
        for p in resultado["pesos"]:
            partes.append(f"<tr class=\"{'fora' if p['muda'] else ''}\"><td>{p['sintoma']}</td><td>{p['componente']}</td><td>{p['resolveu']}</td><td>{p['nao_resolveu']}</td>"
                          f"<td>{p['peso_atual']}</td><td>{p['taxa_estimada']}</td><td>{p['peso_sugerido']}</td></tr>")
        partes.append("</table><p>Revise antes de mudar o <code>dados/bancada/componentes.json</code>.</p>")
    else:
        partes.append("<p>Nenhum SOLUCAO.CSV ainda. Depois de um conserto, escreva na pasta da sessão um arquivo SOLUCAO.CSV com a linha "
                      "<code>componente;resolveu</code> e, por exemplo, <code>gh035_ps0007;sim</code>.</p>")
    partes.append("<h2>A NVM entre as sessões (relógio × configuração)</h2>")
    if resultado["nvm"]:
        partes.append("<p>Se você mudou uma configuração no menu da BIOS entre as duas sessões e a NVM <b>não mudou nada</b>, a configuração não está "
                      "sendo gravada (a NVM ou o Mechacon), e a bateria do relógio não explica isso sozinha. Se mudou e só a hora se perde, o "
                      "provável é a bateria. A bancada só lê a NVM; o lugar de cada configuração dentro dela não está documentado.</p>"
                      "<table><tr><th>Console</th><th>De</th><th>Para</th><th>Bytes diferentes</th><th>Faixas</th></tr>")
        for c in resultado["nvm"]:
            partes.append(f"<tr><td>{html.escape(c['console'])}</td><td>{html.escape(c['de'])}</td><td>{html.escape(c['para'])}</td>"
                          f"<td>{c['bytes_diferentes']} de {c['bytes_comparados']}</td><td>{html.escape(', '.join(c['faixas'][:12]) or 'nenhuma')}</td></tr>")
        partes.append("</table>")
    else:
        partes.append("<p>Menos de duas sessões com o NVM_BACKUP.BIN no mesmo console (a cópia por sessão existe desde 13/11; as sessões antigas só têm a da pasta do console).</p>")
    partes.append("</body></html>\n")
    saida.mkdir(parents=True, exist_ok=True)
    (saida / "ANALISE.HTML").write_text("".join(partes), encoding="utf-8")
    (saida / "ANALISE.json").write_text(json.dumps(resultado, ensure_ascii=False, indent=1), encoding="utf-8")
    linhas = ["sintoma;componente;resolveu;nao_resolveu;peso_atual;taxa_estimada;peso_sugerido"]
    linhas += [f"{p['sintoma']};{p['componente']};{p['resolveu']};{p['nao_resolveu']};{p['peso_atual']};{str(p['taxa_estimada']).replace('.', ',')};{p['peso_sugerido']}"
               for p in resultado["pesos"]]
    (saida / "PESOS_SUGERIDOS.CSV").write_text("\n".join(linhas) + "\n", encoding="utf-8")
    return resultado


def main(argv: list[str]) -> int:
    pastas, saida = [], None
    it = iter(argv)
    for a in it:
        if a == "--saida":
            saida = Path(next(it))
        else:
            pastas.append(Path(a))
    if not pastas:
        print(__doc__)
        return 2
    for p in pastas:
        if not (p / "CONSOLES").is_dir():
            print(f"{p} não parece uma pasta BANCADA (falta CONSOLES/)")
            return 2
    r = gerar(pastas, saida or pastas[0])
    fora = sum(1 for a in r["frota"] if a["fora_do_normal"])
    print(f"{r['sessoes']} sessões, {len(r['consoles'])} consoles; {fora} medida(s) fora do normal da família; {len(r['mapas'])} mapa(s) de superfície; "
          f"{sum(1 for p in r['pesos'] if p['muda'])} peso(s) com sugestão de mudança; {len(r['nvm'])} comparação(ões) da NVM entre sessões; "
          f"{len(r['avisos'])} aviso(s) da leitura")
    for a in r["avisos"][:20]:
        print("  aviso: " + a)
    print(f"saída: {(saida or pastas[0]) / 'ANALISE.HTML'}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
