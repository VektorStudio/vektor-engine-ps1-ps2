"""P5 (30/10): a origem e a licença de cada arquivo que vai para o disco de um jogo de PS1.

Uso: python tools/origem_assets.py projects/<Jogo> [--creditos]

O jogo declara no origem.json (na pasta do projeto) regras com os arquivos (padrões do glob, relativos ao projeto) e de
onde eles vêm: "ia" (a IA local: o modelo e a licença dele), "pacote" (arte de terceiro: o autor, a obra, o endereço e a
licença), "codigo" (feito por código no projeto ou pela engine) ou "fonte" (fonte de letra). A primeira regra que casa
vale. A ferramenta:
  1. lista os arquivos que vão para o disco (os padrões de DISCO abaixo: o que o AssetCdStager leva e a música do CD);
  2. diz quais não têm origem (nenhuma regra casa) e quais têm a licença "A CONFERIR";
  3. com --creditos, escreve output/CREDITOS.txt: as obras de terceiros (autor, obra, endereço e licença, como a CC BY
     pede), as IAs usadas (o modelo, a licença e quantos arquivos: o aviso de IA) e o que foi feito por código.
Sai com 1 se algum arquivo do disco não tem origem (o gate "origem" do verify.py reprova).
"""
import fnmatch
import json
import sys
from pathlib import Path

# os arquivos de um projeto de PS1 que vão para o disco (relativos à pasta do projeto)
DISCO = ["assets/audio/*.vag", "assets/textures/*.tim", "assets/covers/*.tim", "assets/splash/*", "assets/fonts/*.tim",
         "assets/chars/*", "assets/models/*.tmd", "assets/skins/*.png", "assets/sprites/*/*.png", "music/*.wav",
         "music_xa/*.wav"]

ORIGENS = ("ia", "pacote", "codigo", "fonte")


def arquivos_do_disco(proj: Path) -> list[str]:
    out = []
    for padrao in DISCO:
        out += [p.relative_to(proj).as_posix() for p in sorted(proj.glob(padrao)) if p.is_file()]
    return out


def carregar(proj: Path) -> list[dict]:
    """As regras do origem.json (ValueError se faltar o arquivo ou se uma regra estiver errada)."""
    arq = proj / "origem.json"
    if not arq.exists():
        raise ValueError(f"o projeto não tem o origem.json ({arq})")
    d = json.loads(arq.read_text(encoding="utf-8"))
    regras = d.get("regras")
    if not isinstance(regras, list) or not regras:
        raise ValueError("o origem.json precisa da lista \"regras\"")
    for i, r in enumerate(regras):
        if not isinstance(r.get("arquivos"), list) or not r["arquivos"]:
            raise ValueError(f"a regra {i + 1} não tem \"arquivos\"")
        if r.get("origem") not in ORIGENS:
            raise ValueError(f"a regra {i + 1} tem a origem \"{r.get('origem')}\" (use {', '.join(ORIGENS)})")
        if r["origem"] in ("ia", "pacote", "fonte") and not r.get("licenca"):
            raise ValueError(f"a regra {i + 1} ({r['origem']}) precisa da \"licenca\"")
        if r["origem"] == "pacote" and not r.get("autor"):
            raise ValueError(f"a regra {i + 1} (pacote) precisa do \"autor\"")
        if r["origem"] == "ia" and not r.get("modelo"):
            raise ValueError(f"a regra {i + 1} (ia) precisa do \"modelo\"")
    return regras


def casa(arquivo: str, padrao: str) -> bool:
    # "**" casa com qualquer pasta; o resto como o fnmatch (sem diferença de maiúsculas, como o disco do PS1)
    return fnmatch.fnmatch(arquivo.lower(), padrao.lower().replace("**/", "*"))


def conferir(proj: Path, regras: list[dict]) -> tuple[dict[str, dict], list[str]]:
    """(arquivo -> a regra dele, os arquivos sem origem)."""
    dono, sem = {}, []
    for a in arquivos_do_disco(proj):
        r = next((r for r in regras if any(casa(a, p) for p in r["arquivos"])), None)
        if r is None:
            sem.append(a)
        else:
            dono[a] = r
    return dono, sem


def creditos(nome: str, dono: dict[str, dict]) -> str:
    """O texto dos créditos: as obras de terceiros, o aviso de IA e o feito por código."""
    por_regra: dict[int, tuple[dict, list[str]]] = {}
    for a, r in dono.items():
        por_regra.setdefault(id(r), (r, []))[1].append(a)
    grupos = list(por_regra.values())
    linhas = [f"CRÉDITOS: {nome}", "", "Gerado pelo tools/origem_assets.py a partir do origem.json (P5).", ""]
    terceiros = [(r, l) for r, l in grupos if r["origem"] in ("pacote", "fonte")]
    if terceiros:
        linhas += ["OBRAS DE TERCEIROS", "------------------"]
        for r, l in terceiros:
            obra = f" — {r['obra']}" if r.get("obra") else ""
            url = f" ({r['url']})" if r.get("url") else ""
            linhas.append(f"- {r.get('autor', '?')}{obra}{url}. Licença: {r['licenca']}. {r.get('como', '')} [{len(l)} arquivo(s)]".rstrip())
        linhas.append("")
    ias = [(r, l) for r, l in grupos if r["origem"] == "ia"]
    if ias:
        linhas += ["O AVISO DE IA", "-------------", "Feito por IAs que rodam no computador do autor, sem mandar nada para fora:"]
        for r, l in ias:
            linhas.append(f"- {r['modelo']} (licença: {r['licenca']}): {r.get('como', '')} [{len(l)} arquivo(s)]")
        linhas.append("")
    codigo = [(r, l) for r, l in grupos if r["origem"] == "codigo"]
    if codigo:
        linhas += ["FEITO POR CÓDIGO", "----------------"]
        linhas += [f"- {r.get('como', '')} [{len(l)} arquivo(s)]" for r, l in codigo]
        linhas.append("")
    a_conferir = [r for r, _l in grupos if "A CONFERIR" in str(r.get("licenca", "")).upper()]
    if a_conferir:
        linhas += ["A CONFERIR ANTES DE PUBLICAR"] + [f"- {r.get('modelo') or r.get('autor')}: {r['licenca']}" for r in a_conferir] + [""]
    return "\n".join(linhas)


def main() -> int:
    for s in (sys.stdout, sys.stderr):
        try:
            s.reconfigure(encoding="utf-8", errors="replace")
        except (AttributeError, ValueError):
            pass
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    proj = Path(sys.argv[1]).resolve()
    try:
        regras = carregar(proj)
    except (ValueError, OSError, json.JSONDecodeError) as e:
        print(f"ERRO: {e}")
        return 1
    dono, sem = conferir(proj, regras)
    total = len(dono) + len(sem)
    print(f"{proj.name}: {total} arquivos no disco, {len(dono)} com origem, {len(sem)} sem")
    for a in sem:
        print(f"  SEM ORIGEM: {a}")
    sobras = sorted(a for a, r in dono.items() if "SOBRA" in str(r.get("como", "")).upper())
    for a in sobras:
        print(f"  SOBRA (vai para o disco sem uso): {a}")
    conferir_lic = sorted({str(r.get("modelo") or r.get("autor")) for r in dono.values() if "A CONFERIR" in str(r.get("licenca", "")).upper()})
    for c in conferir_lic:
        print(f"  LICENÇA A CONFERIR: {c}")
    if "--creditos" in sys.argv:
        out = proj / "output"
        out.mkdir(exist_ok=True)
        (out / "CREDITOS.txt").write_text(creditos(proj.name, dono) + "\n", encoding="utf-8")
        print(f"os créditos: {out / 'CREDITOS.txt'}")
    return 1 if sem else 0


if __name__ == "__main__":
    sys.exit(main())
