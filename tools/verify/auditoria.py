"""A auditoria lógica das engines (pedido de 2026-10-16): o que está no código-fonte tem de estar na aplicação.

Para o PS2 (engines/ps2/modelo3d), confere:
  - todo módulo (.c) está no mapa (docs/ps2/MAPA_DA_ENGINE_PS2.md);
  - toda função ps2.* do Lua está no guia (COMO_CRIAR_JOGOS_PS2.md) e toda ps2.* citada no mapa existe;
  - todo autoteste (PS2ENGINE:X OK/FAIL/SKIP) está numa área do resumo (AREAS do main.c) e no mapa;
  - toda opção do ps2projeto.json (Ps2ProjetoInfo) aparece na aba ⚙ Projeto (Ps2ProjetoViewModel);
  - toda aba da janela de PS2 está no mapa, e toda aba do mapa existe na janela.
Para o PS1 (projects/MeuJogoPS1), confere:
  - todo módulo do jogo (src/*.c e include/*.h) está no mapa (docs/MAPA_DA_ENGINE_PS1.md);
  - todo autoteste do jogo (PS1ENGINE:X OK/FAIL/SKIP) é exigido pelo gate do emulador (tools/verify/emulator.py) ou
    está na lista dos que só rodam em outra configuração (o mapa diz por quê);
  - toda aba do Studio do PS1 está no mapa;
  - toda opção do roteiro do jogo (game_flow.json: GameFlowDef e GameOptionsDef) aparece no Studio do PS1.
As cópias da engine nos projetos (DT-115, 2026-10-19):
  - o projeto de demonstração do PS2 (MeuJogoPS2) tem o src/ e o Makefile iguais aos da engine
    (engines/ps2/modelo3d), sem contar o fim de linha e os arquivos que o build gera (as mesmas regras do botão
    "Atualizar a engine", Build/AtualizarEngine.cs): esquecer de copiar uma mudança da engine é problema;
  - os outros projetos (os do usuário, como a CasaFechada) só recebem um AVISO com o que falta da engine: atualizar
    é decisão de quem fez o projeto (o botão 🔄 Atualizar a engine), não é falha.

Uso: python tools/verify/auditoria.py   (ou verify.py auditoria). Sai com 1 se achar algo.
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[2]


def _ler(p: Path) -> str:
    return p.read_text(encoding="utf-8", errors="replace")


def _abas(axaml: str) -> list[str]:
    # o Header em qualquer posição (um x:Name antes dele também conta)
    return [a.strip() for a in re.findall(r'<TabItem\b[^>]*?\sHeader="([^"]+)"', axaml)]


def _props(cs: str, classe: str) -> list[str]:
    """As propriedades { get; set; } de uma classe C# (do "class X" até a próxima classe do arquivo)."""
    i = cs.index(f"public sealed class {classe}")
    j = cs.find("\npublic ", i + 1)
    return re.findall(r"public (?:[\w<>,\[\]\? ]+) (\w+) \{ get; set; \}", cs[i:j if j > 0 else len(cs)])


def opcoes_sem_tela(cs: str, studio: str, classes: tuple[str, ...]) -> list[str]:
    """As opções de cada classe que nenhum código do Studio lê ou grava (o ".Opcao")."""
    return [f"{c}.{pr}" for c in classes for pr in _props(cs, c) if not re.search(r"\." + pr + r"\b", studio)]


def auditar_ps2(raiz: Path = RAIZ) -> list[str]:
    p: list[str] = []
    eng = raiz / "engines" / "ps2" / "modelo3d" / "src"
    mapa = _ler(raiz / "docs" / "ps2" / "MAPA_DA_ENGINE_PS2.md")
    guia = _ler(raiz / "docs" / "ps2" / "COMO_CRIAR_JOGOS_PS2.md")
    # 1. os módulos no mapa
    for c in sorted(eng.glob("*.c")):
        nome = c.stem
        if nome.endswith("_ia") or nome in ("vazio_ia",):
            continue
        if f"`{nome}`" not in mapa and f"`{nome}.c`" not in mapa:
            p.append(f"PS2: o módulo {nome}.c não está no mapa (docs/ps2/MAPA_DA_ENGINE_PS2.md)")
    # 2. a API do Lua no guia e o mapa sem função inventada
    # (o script.c e as partes da tabela ps2 em outros arquivos: o script_luta.c dos lutadores, item 55)
    script = "".join(_ler(f) for f in (eng / "script.c", eng / "script_luta.c") if f.exists())
    api = set(re.findall(r'\{\s*"(\w+)",\s*L_\w+\s*\}', script))
    for f in sorted(api):
        if not re.search(r"ps2\." + re.escape(f) + r"\b", guia):
            p.append(f"PS2: ps2.{f} existe no Lua e não está no guia (COMO_CRIAR_JOGOS_PS2.md)")
    for f in sorted(set(re.findall(r"`ps2\.(\w+)`", mapa))):
        if f not in api:
            p.append(f"PS2: o mapa cita ps2.{f}, que não existe no Lua")
    # 3. os autotestes nas áreas e no mapa
    main = _ler(eng / "main.c")
    testes: set[str] = set()
    for c in eng.glob("*.c"):
        testes |= set(re.findall(r'"PS2ENGINE:([A-Z0-9_]+) (?:OK|FAIL|SKIP|PASS)', _ler(c)))
    testes -= {"RESUMO"}
    testes = {t for t in testes if not t.startswith("TESTE_")}
    m = re.search(r"AREAS\[\]\[\d+\]\s*=\s*\{(.*?)\n\};", main, re.S)
    areas = set(re.findall(r'"([A-Z0-9_]+)"', m.group(1))) if m else set()
    for t in sorted(testes - areas):
        p.append(f"PS2: o autoteste {t} não está em nenhuma área TESTE_* do resumo (AREAS do main.c)")
    for t in sorted(testes):
        if f"`{t}`" not in mapa:
            p.append(f"PS2: o autoteste {t} não está no mapa")
    # 4. as opções do projeto na aba ⚙ Projeto
    proj = _ler(raiz / "src" / "Ps1Engine.Core" / "Ps2" / "Ps2Projeto.cs")
    i = proj.index("public sealed class Ps2ProjetoInfo")
    j = proj.index("\n}\n", i)
    props = re.findall(r"public (?:[\w<>,\? ]+) (\w+) \{ get; set; \}", proj[i:j])
    # (20/11/2026: as opções de build e as da abertura ganharam painéis próprios, a 🎛 Build avançado e a 🎞 Abertura e
    # telas: a opção vale se o modelo da aba ⚙ Projeto ou um painel do PS2 lê e grava o campo do Ps2ProjetoInfo)
    vm = _ler(raiz / "src" / "Ps1Engine.Studio" / "ViewModels" / "Ps2ProjetoViewModel.cs") + "\n" + "\n".join(
        _ler(f) for f in sorted((raiz / "src" / "Ps1Engine.Studio" / "Views").glob("Ps2*Panel.cs")))
    for pr in props:
        if pr in ("Plataforma", "Tipo", "Nome", "Modelo"):
            continue  # fixas: o projeto de PS2 3D; o nome vem na criação (o título da janela) e o modelo é o modelo3d
        if pr == "Desconhecidos":
            continue  # (DT-400) não é uma opção: os campos que esta versão do Studio não conhece, gravados de volta como vieram
        if not re.search(r"\b(?:info|pi|i)\." + pr + r"\b", vm):
            p.append(f"PS2: a opção \"{pr[0].lower() + pr[1:]}\" do ps2projeto.json não está na aba ⚙ Projeto (Ps2ProjetoViewModel)")
    # 5. as abas da janela e do mapa
    import html  # (o nome como a janela mostra: o "&amp;" do XML vira "&", como no mapa do PS2)
    janela = [html.unescape(a) for a in _abas(_ler(raiz / "src" / "Ps1Engine.Studio" / "Views" / "Ps2Window.axaml"))]
    abas_mapa = re.findall(r"^\| ([^|]+?) \| Para quê", mapa, re.M)  # (o cabeçalho)
    linhas = re.findall(r"^\| (.+?) \| [^|]+ \|$", mapa.split("## As abas do Studio")[1].split("\n## ")[0], re.M)
    nomes_mapa = [l.strip() for l in linhas if l.strip() not in ("Aba", "---")]
    for a in janela:
        if a not in nomes_mapa:
            p.append(f"PS2: a aba {a} da janela de PS2 não está no mapa")
    for a in nomes_mapa:
        if a not in janela:
            p.append(f"PS2: o mapa cita a aba {a}, que não existe na janela de PS2")
    del abas_mapa
    return p


def auditar_ps1(raiz: Path = RAIZ) -> list[str]:
    p: list[str] = []
    mapa_arq = raiz / "docs" / "MAPA_DA_ENGINE_PS1.md"
    if not mapa_arq.exists():
        return ["PS1: falta o mapa docs/MAPA_DA_ENGINE_PS1.md"]
    mapa = _ler(mapa_arq)
    jogo = raiz / "projects" / "MeuJogoPS1"
    for c in sorted((jogo / "src").glob("*.c")):
        if f"`{c.stem}`" not in mapa and f"`{c.name}`" not in mapa:
            p.append(f"PS1: o módulo {c.name} não está no mapa (docs/MAPA_DA_ENGINE_PS1.md)")
    testes: set[str] = set()
    for c in (jogo / "src").glob("*.c"):
        testes |= set(re.findall(r'PS1ENGINE:([A-Z0-9_]+) (?:OK|FAIL|SKIP)', _ler(c)))
    gate = _ler(raiz / "tools" / "verify" / "emulator.py")
    exigidos = set(re.findall(r'"PS1ENGINE:([A-Z0-9_]+)(?: OK)?"', gate))  # com o OK, ou o marcador de uma rodada à parte
    fora = re.search(r"<!-- fora do gate: (.*?) -->", mapa, re.S)
    explicados = set(re.findall(r"`([A-Z0-9_]+)`", fora.group(1))) if fora else set()
    for t in sorted(testes - exigidos - explicados):
        p.append(f"PS1: o autoteste {t} roda no jogo e o gate do emulador não o exige (nem o mapa diz por quê)")
    for t in sorted(testes):
        if f"`{t}`" not in mapa:
            p.append(f"PS1: o autoteste {t} não está no mapa")
    janela = _abas(_ler(raiz / "src" / "Ps1Engine.Studio" / "MainWindow.axaml"))
    for a in janela:
        if a not in mapa:
            p.append(f"PS1: a aba {a} do Studio do PS1 não está no mapa")
    # as opções do roteiro (DT-115, 2026-10-17): o texto e o tempo da tela de carregamento estavam no game_flow.json e no
    # jogo, sem nenhum campo no Studio
    studio = "\n".join(_ler(f) for f in (raiz / "src" / "Ps1Engine.Studio").rglob("*.cs") if "obj" not in f.parts and "bin" not in f.parts)
    for o in opcoes_sem_tela(_ler(raiz / "src" / "Ps1Engine.Core" / "World" / "GameFlow.cs"), studio, ("GameFlowDef", "GameOptionsDef")):
        p.append(f"PS1: a opção {o} do game_flow.json não aparece no Studio do PS1")
    # a janela do Laboratório (decisão D4): as abas dela também no mapa
    for a in _abas(_ler(raiz / "src" / "Ps1Engine.Studio" / "Views" / "LaboratorioWindow.axaml")):
        if a not in mapa:
            p.append(f"PS1: a aba {a} do Laboratório não está no mapa")
    return p


# o que o build gera no projeto (a regra do AtualizarEngine.Gerado): fica fora da comparação
GERADOS_PS1 = {"include/assets_cd_paths.h", "include/game_flow.h", "include/screen_config.h", "include/world_rooms.h"}
GERADOS_PS2 = {"src/script_jogo.c", "src/video_intro.c", "src/fonte_ps2.c"}
DEMOS_PS2 = ("MeuJogoPS2",)  # (27/11: o Farol fora dos testes)


def gerado(rel: str, ps2: bool) -> bool:
    nome = rel.rsplit("/", 1)[-1].lower()
    if nome.endswith(("_data.c", "_data.h", "_ia.c")):
        return True
    return rel.lower() in (GERADOS_PS2 if ps2 else GERADOS_PS1)


def _sem_cr(f: Path) -> bytes:
    return f.read_bytes().replace(b"\r\n", b"\n")


def diferencas_da_engine(engine: Path, projeto: Path, partes: tuple[str, ...], ps2: bool) -> tuple[list[str], list[str]]:
    """Os arquivos da engine que faltam no projeto e os que estão diferentes (sem contar o fim de linha e os gerados)."""
    faltam: list[str] = []
    diferentes: list[str] = []
    for parte in partes:
        base = engine / parte
        arqs = [base] if base.is_file() else sorted(f for f in base.rglob("*") if f.is_file()) if base.is_dir() else []
        for f in arqs:
            rel = f.relative_to(engine).as_posix()
            if gerado(rel, ps2):
                continue
            g = projeto / rel
            if not g.exists():
                faltam.append(rel)
            elif _sem_cr(f) != _sem_cr(g):
                diferentes.append(rel)
    return faltam, diferentes


def auditar_copias(raiz: Path = RAIZ) -> tuple[list[str], list[str]]:
    """(problemas, avisos) das cópias da engine nos projetos."""
    p: list[str] = []
    avisos: list[str] = []
    eng2 = raiz / "engines" / "ps2" / "modelo3d"
    for d in sorted((raiz / "projects_ps2").iterdir()) if (raiz / "projects_ps2").is_dir() else []:
        if not (d / "src").is_dir():
            continue
        faltam, dif = diferencas_da_engine(eng2, d, ("src", "Makefile"), True)
        if d.name in DEMOS_PS2:
            p += [f"PS2: projects_ps2/{d.name} não tem o {r} da engine (copie de engines/ps2/modelo3d)" for r in faltam]
            p += [f"PS2: o {r} de projects_ps2/{d.name} está diferente do da engine (copie de engines/ps2/modelo3d)" for r in dif]
        elif faltam or dif:
            avisos.append(f"PS2 (aviso): projects_ps2/{d.name} está {len(faltam)} arquivo(s) atrás da engine e com {len(dif)} diferente(s) "
                          f"(o botão 🔄 Atualizar a engine; decisão do dono do projeto)")
    # P07 (14/11/2026): a engine do PS1 é uma só (engines/ps1); um projeto guarda só os dados dele. Uma cópia de arquivo da
    # engine dentro de projects/*/src ou include reprova; o Hollow (a fusão do P07 em andamento) e o jogo 2D (a nucleo2d,
    # passo 5 do P07) ficam como aviso até a vez deles.
    eng1 = raiz / "engines" / "ps1"
    nomes = {f.name for pasta in ("src", "include") if (eng1 / pasta).is_dir() for f in (eng1 / pasta).iterdir() if f.is_file()}
    for d in sorted((raiz / "projects").iterdir()) if (raiz / "projects").is_dir() and nomes else []:
        copias = sorted(f"{pasta}/{f.name}" for pasta in ("src", "include") if (d / pasta).is_dir()
                        for f in (d / pasta).iterdir() if f.is_file() and f.name in nomes)
        if not copias:
            continue
        texto = (f"projects/{d.name} tem {len(copias)} cópia(s) da engine do PS1 ({', '.join(c.rsplit('/', 1)[-1] for c in copias[:6])}"
                 f"{' ...' if len(copias) > 6 else ''}): a engine é a de engines/ps1 (P07)")
        if d.name in ("ValeDoEspinho", "MeuJogoPS1_2D"):
            avisos.append("PS1 (aviso): " + texto + "; a fusão deste projeto é um passo do P07")
        else:
            p.append("PS1: " + texto)
    return p, avisos


def main() -> int:
    for s in (sys.stdout, sys.stderr):
        try:
            s.reconfigure(encoding="utf-8")
        except (AttributeError, ValueError):
            pass
    copias, avisos = auditar_copias()
    probs = auditar_ps2() + auditar_ps1() + copias
    for l in avisos:
        print(l)
    for l in probs:
        print(l)
    print(f"{len(probs)} problema(s)")
    return 1 if probs else 0


if __name__ == "__main__":
    sys.exit(main())
