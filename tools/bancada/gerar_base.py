"""P75 (13/11/2026): o gerador da base de bancada.

Lê dados/bancada/componentes.json (uma fonte da verdade), valida pelo componentes.schema.json e pelas regras que o
schema não expressa, e gera:
  - engines/ps2/modelo3d/src/bancada/bancada_base_dados.c/.h (com o catálogo em texto embutido, para gravar no
    cartão/pendrive);
  - projects/MeuJogoPS1/src/bancada_base_dados.c/.h (só as tabelas; no PS1 tem de caber em 24 KB);
  - dados/bancada/CATALOGO_DE_BANCADA.TXT (pt-BR, com a confiança de cada dado).

Uso:
  python tools/bancada/gerar_base.py            gera os arquivos
  python tools/bancada/gerar_base.py --conferir  só confere (base válida e os gerados iguais ao que sairia); 1 = diferente

Regras (o material DIAG_CORE colado errava em todas): número sem fonte só com "a_confirmar"; "manual" só com a página
(pPDF); o que veio da tabela colada é sempre "a_confirmar"; todo procedimento começa por medir; o verbo "cravar" é
proibido; o laudo nunca afirma defeito.
"""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[2]
JSON = RAIZ / "dados" / "bancada" / "componentes.json"
SCHEMA = RAIZ / "dados" / "bancada" / "componentes.schema.json"
GLOSSARIO = RAIZ / "dados" / "bancada" / "glossario.json"
CATALOGO = RAIZ / "dados" / "bancada" / "CATALOGO_DE_BANCADA.TXT"
PS2_DIR = RAIZ / "engines" / "ps2" / "bancada" / "src"
PS1_DIR = RAIZ / "projects" / "MeuJogoPS1" / "src"
CONFIANCA = {"manual": 0, "comunidade": 1, "a_confirmar": 2}
CONFIANCA_NOME = {"manual": "manual de serviço", "comunidade": "comunidade", "a_confirmar": "a confirmar"}
CONSOLE = {"ps1": 1, "ps2": 2}


# ---------------------------------------------------------------- validação


def _validar_schema(v, s: dict, defs: dict, caminho: str, erros: list[str]) -> None:
    """Um validador mínimo do JSON Schema usado aqui (type, required, properties, additionalProperties, items, enum,
    pattern, minimum, minItems, $ref), sem dependência nova."""
    if "$ref" in s:
        s = defs[s["$ref"].split("/")[-1]]
    if "enum" in s and v not in s["enum"]:
        erros.append(f"{caminho}: {v!r} fora de {s['enum']}")
        return
    t = s.get("type")
    tipos = {"object": dict, "array": list, "string": str, "integer": int, "number": (int, float)}
    if t and not isinstance(v, tipos[t]) or (t in ("integer", "number") and isinstance(v, bool)):
        erros.append(f"{caminho}: esperava {t}")
        return
    if t == "object":
        for r in s.get("required", []):
            if r not in v:
                erros.append(f"{caminho}: falta '{r}'")
        props = s.get("properties", {})
        for k, x in v.items():
            if k in props:
                _validar_schema(x, props[k], defs, f"{caminho}.{k}", erros)
            elif s.get("additionalProperties") is False:
                erros.append(f"{caminho}: campo não previsto '{k}'")
    elif t == "array":
        if len(v) < s.get("minItems", 0):
            erros.append(f"{caminho}: menos de {s['minItems']} itens")
        if "items" in s:
            for i, x in enumerate(v):
                _validar_schema(x, s["items"], defs, f"{caminho}[{i}]", erros)
    elif t == "string" and "pattern" in s and not re.search(s["pattern"], v):
        erros.append(f"{caminho}: '{v}' fora do padrão {s['pattern']}")
    elif t in ("integer", "number") and "minimum" in s and v < s["minimum"]:
        erros.append(f"{caminho}: {v} abaixo de {s['minimum']}")


def validar(base: dict, schema: dict) -> list[str]:
    erros: list[str] = []
    _validar_schema(base, schema, schema.get("$defs", {}), "base", erros)
    if erros:
        return erros
    fams = {f["id"] for f in base["familias"]}
    sints = {s["id"] for s in base["sintomas"]}
    if len(fams) != len(base["familias"]) or len(sints) != len(base["sintomas"]):
        erros.append("id de família ou de sintoma repetido")
    if len(fams) > 32:
        erros.append("mais de 32 famílias (o C guarda as famílias num inteiro de 32 bits)")
    ids = set()
    pesos = 0
    for c in base["componentes"]:
        cid = c["id"]
        if cid in ids:
            erros.append(f"{cid}: id repetido")
        ids.add(cid)
        for f in c["familias"]:
            if f not in fams:
                erros.append(f"{cid}: família desconhecida '{f}'")
        for s in c["sintomas"]:
            if s["id"] not in sints:
                erros.append(f"{cid}: sintoma desconhecido '{s['id']}'")
        pesos += len(c["sintomas"])
        tem_numero = any(k in c for k in ("tensao_mV", "corrente_mA", "bobina_mOhm"))
        fonte = c["fonte"].strip()
        if tem_numero and not fonte:
            erros.append(f"{cid}: número sem fonte")
        if c["confianca"] == "manual" and "pPDF" not in fonte:
            erros.append(f"{cid}: confiança 'manual' sem a página (pPDF) na fonte")
        if c["confianca"] == "comunidade" and not fonte:
            erros.append(f"{cid}: confiança 'comunidade' sem a fonte")
        if "tabela colada" in fonte and c["confianca"] != "a_confirmar":
            erros.append(f"{cid}: dado da tabela colada tem de ser 'a_confirmar'")
        if not re.match(r"^(Meça|Medir|Meçam)\b", c["procedimento"][0]):
            erros.append(f"{cid}: o procedimento tem de começar por medir ('Meça ...')")
        if "bobina_mOhm" in c and c["bobina_mOhm"]["min"] > c["bobina_mOhm"]["max"]:
            erros.append(f"{cid}: bobina com mínimo acima do máximo")
        if c.get("topologia") and "topologia_confianca" not in c:
            erros.append(f"{cid}: topologia sem 'topologia_confianca'")
    if pesos > 255 or len(base["componentes"]) > 32767:
        erros.append("pesos demais para o índice de 8 bits do C")
    texto = json.dumps(base, ensure_ascii=False).lower()
    if "cravar" in texto or "crave" in texto:
        erros.append("o verbo 'cravar' é proibido na base (o laudo aponta onde medir)")
    for r in base["identificacao_ps2"]:
        if r["familia"] not in fams:
            erros.append(f"identificacao_ps2: família desconhecida '{r['familia']}'")
    return erros


# ---------------------------------------------------------------- geração


def c_str(s: str) -> str:
    """Uma string de C com escapes (UTF-8 cru; nunca uma quebra de linha de verdade dentro das aspas)."""
    out = ['"']
    for ch in s:
        if ch == "\\":
            out.append("\\\\")
        elif ch == '"':
            out.append('\\"')
        elif ch == "\n":
            out.append("\\n")
        elif ch == "\r":
            continue
        elif ch == "\t":
            out.append("\\t")
        elif ord(ch) < 32:
            out.append(f"\\{ord(ch):03o}")
        else:
            out.append(ch)
    out.append('"')
    # um "?" seguido de "?" vira trígrafo em C antigo (o -std=c99 do PS1 liga os trígrafos): quebra entre TODO par, também
    # em "???" (o replace simples deixava "??" sobrando: achado B9, 13/11)
    return re.sub(r'\?(?=\?)', '?""', "".join(out))


def _cabecalho(base: dict, console: int) -> str:
    linhas = [
        "/* GERADO por tools/bancada/gerar_base.py a partir de dados/bancada/componentes.json: não edite à mão. */",
        "#ifndef BANCADA_BASE_DADOS_H",
        "#define BANCADA_BASE_DADOS_H",
        "",
        f"/* os componentes deste arquivo: 1 = só as famílias do PS1 (cabe em 24 KB); 2 = todas */",
        f"#define BANCADA_BASE_CONSOLE {console}",
        f"#define BANCADA_SINTOMAS {len(base['sintomas'])}",
        f"#define BANCADA_FAMILIAS {len(base['familias'])}",
        "",
        "enum {",
    ]
    for i, s in enumerate(base["sintomas"]):
        linhas.append(f"    BANCADA_S_{s['id'].upper()} = {i},")
    linhas.append("};")
    linhas.append("enum {")
    for i, f in enumerate(base["familias"]):
        linhas.append(f"    BANCADA_F_{f['id'].upper()} = {i},")
    linhas += ["};", "", "/* o catálogo em texto (só no PS2, para gravar no cartão e no pendrive) */",
               "extern const char g_BancadaCatalogo[];", "", "#endif", ""]
    return "\n".join(linhas)


def _dados_c(base: dict, com_catalogo: bool, catalogo: str) -> str:
    fam_idx = {f["id"]: i for i, f in enumerate(base["familias"])}
    s_idx = {s["id"]: i for i, s in enumerate(base["sintomas"])}
    L = [
        "/* GERADO por tools/bancada/gerar_base.py a partir de dados/bancada/componentes.json: não edite à mão. */",
        '#include "bancada_laudo.h"',
        "",
        "const BancadaFamilia g_BancadaFamilias[] = {",
    ]
    for f in base["familias"]:
        L.append(f"    {{ {c_str(f['id'])}, {c_str(f['nome'])}, {CONSOLE[f['console']]}, {CONFIANCA[f['confianca']]}, {c_str(f['fonte'])} }},")
    L += ["};", f"const int g_BancadaFamiliasN = {len(base['familias'])};", "", "const BancadaSintoma g_BancadaSintomas[] = {"]
    for s in base["sintomas"]:
        L.append(f"    {{ {c_str(s['id'])}, {c_str(s['nome'])}, {c_str(s['descricao'])}, {c_str(s['como_detecta'])}, {c_str(s['tecnico_confirma'])} }},")
    L += ["};", f"const int g_BancadaSintomasN = {len(base['sintomas'])};", "", "const BancadaPeso g_BancadaPesos[] = {"]
    primeiro = []
    k = 0
    for c in base["componentes"]:
        primeiro.append(k)
        for s in c["sintomas"]:
            L.append(f"    {{ {s_idx[s['id']]}, {s['peso']} }}, /* {c['id']} */")
            k += 1
    L += ["};", "", "const BancadaComponente g_BancadaComponentes[] = {"]
    for i, c in enumerate(base["componentes"]):
        bits = 0
        for f in c["familias"]:
            bits |= 1 << fam_idx[f]
        bob = c.get("bobina_mOhm")
        campos = [
            c_str(c["designador"]), c_str(c["categoria"]), c_str(c.get("marcacao", "")), c_str(c.get("malha", "")),
            c_str(c.get("topologia", "")), c_str("\n".join(c["procedimento"])), c_str(c["fonte"]), c_str(c.get("nota", "")),
            c_str(",".join(c["placas"])), f"0x{bits:x}u", str(c.get("tensao_mV", -1)), str(c.get("corrente_mA", -1)),
            str(bob["min"] if bob else -1), str(bob["max"] if bob else -1), str(CONFIANCA[c["confianca"]]),
            str(CONFIANCA[c.get("topologia_confianca", "a_confirmar")]), str(len(c["sintomas"])), str(primeiro[i]),
        ]
        L.append(f"    /* {c['id']} */")
        L.append("    { " + ", ".join(campos) + " },")
    L += ["};", f"const int g_BancadaComponentesN = {len(base['componentes'])};", "", "const BancadaIdentPs2 g_BancadaIdentPs2[] = {"]
    for r in base["identificacao_ps2"]:
        L.append(f"    {{ {r['mecha_major']}, {r['mecha_minor_min']}, {min(r['mecha_minor_max'], 255)}, {fam_idx[r['familia']]}, "
                 f"{CONFIANCA[r['confianca']]}, {c_str(r['chassi'])}, {c_str(r['regra'])} }},")
    L += ["};", f"const int g_BancadaIdentPs2N = {len(base['identificacao_ps2'])};", ""]
    if com_catalogo:
        L.append("const char g_BancadaCatalogo[] =")
        for linha in catalogo.split("\n"):
            L.append("    " + c_str(linha + "\n"))
        L[-1] += ";"
        L.append("")
    return "\n".join(L)


def catalogo_txt(base: dict, glossario: dict) -> str:
    fam = {f["id"]: f for f in base["familias"]}
    sint = {s["id"]: s for s in base["sintomas"]}
    L = ["CATÁLOGO DE BANCADA (PS1/PSone e PS2) - gerado de dados/bancada/componentes.json",
         "A bancada não afirma defeito: aponta onde MEDIR. Confiança: 'manual de serviço' (com a página), 'comunidade'",
         "(fonte pública) ou 'a confirmar' (sem fonte; confira na bancada antes de confiar).", ""]
    for f in base["familias"]:
        L.append(f"== {f['nome']} ({f['id']}) ==")
        L.append(f"Modelos: {', '.join(f['modelos'])}")
        L.append(f"Placas: {', '.join(f['placas'])}")
        L.append(f"Fonte: {f['fonte']} (confiança: {CONFIANCA_NOME[f['confianca']]})")
        L.append("")
        for c in base["componentes"]:
            if f["id"] not in c["familias"]:
                continue
            placas = ", ".join(c["placas"]) if c["placas"] else "todas"
            L.append(f"  {c['designador']} [{c['categoria']}] placas: {placas} - confiança: {CONFIANCA_NOME[c['confianca']]}")
            dados = []
            if "marcacao" in c:
                dados.append(f"marcação {c['marcacao']}")
            if "codigo_peca" in c:
                dados.append(f"código {c['codigo_peca']}")
            if "tensao_mV" in c:
                dados.append(f"{c['tensao_mV'] / 1000:.1f} V".replace(".", ","))
            if "corrente_mA" in c:
                dados.append(f"{c['corrente_mA'] / 1000:.2f} A".replace(".", ","))
            if "bobina_mOhm" in c:
                b = c["bobina_mOhm"]
                dados.append(f"bobina {b['min'] / 1000:.1f} a {b['max'] / 1000:.1f} Ω".replace(".", ","))
            if "malha" in c:
                dados.append(f"malha {c['malha']}")
            if dados:
                L.append("    " + "; ".join(dados))
            if c.get("topologia"):
                L.append(f"    Alimenta: {c['topologia']} (ligação: {CONFIANCA_NOME[c['topologia_confianca']]})")
            L.append("    Sintomas: " + ", ".join(f"{sint[s['id']]['nome']} (peso {s['peso']})" for s in c["sintomas"]))
            for p in c["procedimento"]:
                L.append(f"    - {p}")
            if c.get("nota"):
                L.append(f"    Atenção: {c['nota']}")
            L.append(f"    Fonte: {c['fonte']}")
            L.append("")
    L.append("== Identificação do PS2 pelo Mechacon ==")
    for r in base["identificacao_ps2"]:
        L.append(f"  {r['regra']} -> {fam[r['familia']]['nome']} (confiança: {CONFIANCA_NOME[r['confianca']]}; {r['fonte']})")
    L.append("")
    L.append("== Glossário ==")
    for termo, expl in glossario.items():
        L.append(f"  {termo}: {expl}")
    L.append("")
    return "\n".join(L)


def so_console(base: dict, console: str) -> dict:
    """A base só com os componentes das famílias de um console (o PS1 tem de caber em 24 KB; as famílias ficam todas,
    para os índices serem os mesmos nas duas engines). A identificação do PS2 sai do PS1."""
    fams = {f["id"] for f in base["familias"] if f["console"] == console}
    b = dict(base)
    b["componentes"] = [c for c in base["componentes"] if fams & set(c["familias"])]
    if console != "ps2":
        b["identificacao_ps2"] = []
    return b


def gerar(base: dict, glossario: dict) -> dict[Path, str]:
    cat = catalogo_txt(base, glossario)
    ps1 = so_console(base, "ps1")
    return {
        PS2_DIR / "bancada_base_dados.h": _cabecalho(base, 2),
        PS2_DIR / "bancada_base_dados.c": _dados_c(base, True, cat),
        PS1_DIR / "bancada_base_dados.h": _cabecalho(ps1, 1),
        PS1_DIR / "bancada_base_dados.c": _dados_c(ps1, False, cat).rstrip("\n") + "\n\nconst char g_BancadaCatalogo[] = \"\";\n",
        CATALOGO: cat,
    }


def carregar() -> tuple[dict, dict, dict]:
    base = json.loads(JSON.read_text(encoding="utf-8"))
    schema = json.loads(SCHEMA.read_text(encoding="utf-8"))
    glossario = json.loads(GLOSSARIO.read_text(encoding="utf-8"))
    return base, schema, glossario


def main(argv: list[str]) -> int:
    conferir = "--conferir" in argv
    base, schema, glossario = carregar()
    erros = validar(base, schema)
    if erros:
        print("BASE INVÁLIDA:")
        for e in erros:
            print("  - " + e)
        return 1
    saidas = gerar(base, glossario)
    diferentes = []
    for arq, texto in saidas.items():
        atual = arq.read_text(encoding="utf-8") if arq.exists() else None
        if atual != texto:
            diferentes.append(arq)
            if not conferir:
                arq.parent.mkdir(parents=True, exist_ok=True)
                arq.write_text(texto, encoding="utf-8", newline="\n")
    a_conf = sum(1 for c in base["componentes"] if c["confianca"] == "a_confirmar")
    print(f"base OK: {len(base['familias'])} famílias, {len(base['sintomas'])} sintomas, {len(base['componentes'])} componentes "
          f"({a_conf} a confirmar)")
    if conferir and diferentes:
        print("os gerados estão desatualizados (rode tools/bancada/gerar_base.py): " + ", ".join(str(p.relative_to(RAIZ)) for p in diferentes))
        return 1
    if not conferir:
        print("gerados: " + (", ".join(str(p.relative_to(RAIZ)) for p in diferentes) or "nada mudou"))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
