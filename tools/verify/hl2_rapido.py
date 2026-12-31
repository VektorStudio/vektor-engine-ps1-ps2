import tempfile
"""O gate rápido do porte do HL2 (21/11/2026; o plano da equipe, docs/ps2/HL2_PLANO_EQUIPE.md, corte 1).

Só a cena do porte, em minutos, no lugar das 80 minutos do gate ps2 inteiro (que segue valendo no fim de cada bloco):
  1. copia o projeto de teste para o <TEMP_DIR> (regra 28), sem a build/, com o src, o Makefile e o linkfile da
     engine de agora (engines/ps2/modelo3d) no lugar dos do projeto;
  2. junta o percurso do FPS (engines/ps2/modelo3d/teste/percurso.lua) ao scripts/jogo.lua da cópia;
  3. compila o disco de teste pelo ps1cli ps2 build --disco e roda no PCSX2 por ele (ps1cli ps2 run --sem-build --disco
     --emulador pcsx2 --json; desde 22/11, para os objetos virem do PACOTE.BIN, com os lotes prontos);
  4. confere: nenhum autoteste FAIL, o percurso até o fim dentro do "fps_alvo" do ps2projeto.json (o HL0: 28 fps de
     média e nenhum quadro acima de 50 ms no porte; sem ele, a regra 5) e a tela lida da VRAM;
  5. grava a foto da tela e a de cada sala do percurso em 05_CONFERENCIA/gate_rapido (a PPM do jogo em PNG, no tamanho
     da tela do PS2: regra 20) e a saída do teste (o .elf, o .elf com os símbolos e a .iso de que ele lê os objetos) em
     2_JOGOS_TESTE/saida/<projeto> (o HL0).

Uso: python tools/verify/verify.py hl2 [--project <pasta do projeto>]  (padrão: <LOCAL_PORT_DIR>\\2_JOGOS_TESTE\\hl2_teste)
"""
from __future__ import annotations

import json
import os
import shutil
import time
from pathlib import Path

PASTA_PCSX2_VAR, PASTA_PCSX2 = "PS1ENGINE_PCSX2_DADOS", "pcsx2_dados_hl2"

PROJETO_PADRAO = Path(os.environ.get("HL2_RAIZ", "")) / "2_JOGOS_TESTE" / "hl2_teste"
FOTOS = Path(os.environ.get("HL2_RAIZ", "")) / "1_EXTRACAO" / "05_CONFERENCIA" / "gate_rapido"
TEMP = Path(tempfile.gettempdir()) / "verify" / "hl2_rapido"
SAIDA = Path(os.environ.get("HL2_RAIZ", "")) / "2_JOGOS_TESTE" / "saida"


def _projeto(a) -> Path:
    p = Path(getattr(a, "project", "") or "")
    return p if p.is_absolute() and (p / "ps2projeto.json").exists() else PROJETO_PADRAO


def _foto(ppm: Path, destino: Path) -> str | None:
    """A PPM (P6) da tela do jogo em PNG, no tamanho dela. None se a PPM não existe ou está fora do formato."""
    try:
        from PIL import Image
        with Image.open(ppm) as im:
            destino.parent.mkdir(parents=True, exist_ok=True)
            im.convert("RGB").save(destino)
        return str(destino)
    except (OSError, ValueError):
        return None


def run_hl2_check(a, Result, PASS, FAIL, SKIP, ROOT: Path, run, tail) -> "Result":
    import ps2  # tools/verify/ps2.py: o percurso e o alvo de FPS (HL0)

    proj = _projeto(a)
    if not (proj / "ps2projeto.json").exists():
        return Result("hl2", SKIP, f"o projeto de teste do porte não existe em {proj}")
    cli = ROOT / "tools" / "bin" / "ps1cli.exe"
    if not cli.exists():
        return Result("hl2", SKIP, "falta o tools/bin/ps1cli.exe (python tools/atualizar_executaveis.py)")
    t0 = time.time()
    # 1. a cópia no D: (regra 28), sem a build/ (o build refaz tudo)
    copia = TEMP / proj.name
    if copia.exists():
        shutil.rmtree(copia)
    shutil.copytree(proj, copia, ignore=shutil.ignore_patterns("build"))
    # (28/11) a engine de agora na cópia: o src, o Makefile e o linkfile do projeto são a cópia do dia em que ele foi
    # feito (o porte ficou parado de 22 a 28/11); o build refaz os arquivos *_ia.c do projeto. O projeto no D: não muda.
    eng = ROOT / "engines" / "ps2" / "modelo3d"
    if not getattr(a, "engine_do_projeto", False):
        shutil.copytree(eng / "src", copia / "src", dirs_exist_ok=True)
        for nome in ("Makefile", "linkfile"):
            shutil.copy2(eng / nome, copia / nome)
    # 2. o percurso do FPS no fim do jogo.lua da cópia (o projeto declara a tabela PERCURSO)
    jogo = copia / "scripts" / "jogo.lua"
    if not jogo.exists():
        return Result("hl2", FAIL, f"o projeto não tem o scripts/jogo.lua ({proj})")
    if "PERCURSO" not in jogo.read_text(encoding="utf-8"):
        return Result("hl2", FAIL, "o jogo.lua do porte não declara a tabela PERCURSO (a regra 5 e o HL0)")
    with open(jogo, "a", encoding="utf-8") as f:
        f.write("\n" + ps2._percurso_lua(ROOT))
    # 3. compila e roda no PCSX2
    # pelo disco (HE2, 22/11): o jogo de verdade lê os objetos do PACOTE.BIN, e os lotes prontos ("lotePronto") só
    # existem nele; o build sem o disco embutiria os objetos no ELF
    b = run([str(cli), "ps2", "build", str(copia), "--disco"], cwd=copia, timeout=1200)
    if b.returncode != 0:
        return Result("hl2", FAIL, f"ps1cli ps2 build falhou ({b.returncode})", tail(b.stdout + b.stderr, 12))
    segundos = int(getattr(a, "seconds", 0) or 0)
    segundos = max(segundos, 90)
    # a segunda cópia do PCSX2 (22/11): a pasta de dados própria deste gate (tools/ps2/pcsx2_dados_hl2), para rodar ao
    # mesmo tempo que o gate ps2 (o cartão, o cache e o registro de cada um separados; cada gate fecha só o PCSX2 dele)
    antes = os.environ.get(PASTA_PCSX2_VAR)
    os.environ[PASTA_PCSX2_VAR] = PASTA_PCSX2
    try:
        r = run([str(cli), "ps2", "run", str(copia), "--sem-build", "--disco", "--emulador", "pcsx2", "--seconds", str(segundos), "--json",
                 # o percurso começa no quadro 450; sem o --until, o ps2 run para no FRAME 300
                 "--until", "PS2ENGINE:LUA PERCURSO FIM"],
                cwd=copia, timeout=segundos + 180)
    finally:
        if antes is None:
            os.environ.pop(PASTA_PCSX2_VAR, None)
        else:
            os.environ[PASTA_PCSX2_VAR] = antes
    try:
        saida = json.loads(r.stdout[r.stdout.index("{"):])
        linhas = [l for l in saida["run"]["linhas"] if l]
    except (ValueError, KeyError, TypeError):
        return Result("hl2", FAIL, "a saída do ps1cli ps2 run não é o JSON esperado", tail(r.stdout + r.stderr, 12))
    # 4. a conferência
    pj = json.loads((proj / "ps2projeto.json").read_text(encoding="utf-8"))
    alvo, p_alvo = ps2.alvo_de_fps(pj)
    problemas = list(p_alvo)
    problemas += [l for l in linhas if " FAIL" in l][:12]
    problemas += ps2._conferir_percurso(linhas, alvo)
    if not linhas:
        problemas.append("o jogo não escreveu nada no registro")
    # 5. a foto da tela
    carimbo = time.strftime("%Y-%m-%d_%H%M%S")
    foto = _foto(copia / "build" / "ps2tela.ppm", FOTOS / f"{carimbo}.png")
    # a foto de cada sala do percurso (o percurso_<sala>.ppm) ao lado da tela
    for ppm in sorted((copia / "build").glob("percurso_*.ppm")):
        _foto(ppm, FOTOS / f"{carimbo}_{ppm.stem}.png")
    # HL0: a saída do teste em .elf no <LOCAL_PORT_DIR>\2_JOGOS_TESTE (o .elf lê os objetos do disco: a .iso vai junto)
    saida = SAIDA / proj.name
    saida.mkdir(parents=True, exist_ok=True)
    for nome in ("jogo.elf", "jogo_simbolos.elf", "jogo.iso"):
        if (copia / "build" / nome).exists():
            shutil.copy2(copia / "build" / nome, saida / nome)
    # o registro inteiro do console ao lado da foto (para achar a causa de um FAIL sem rodar de novo)
    registro = FOTOS / f"{carimbo}.log"
    registro.parent.mkdir(parents=True, exist_ok=True)
    registro.write_text("\n".join(linhas) + "\n", encoding="utf-8")
    pontos = [l for l in linhas if l.startswith("PS2ENGINE:LUA PERCURSO ")]
    det = [f"projeto: {proj}", f"alvo: {alvo[0]:g} fps e {alvo[1]:g} ms", f"foto: {foto or 'sem a tela'}", f"registro: {registro}", f"elf: {saida}",
           f"tempo: {time.time() - t0:.0f} s"] + pontos[:20]
    resumo = f"RÁPIDO do porte (não vale como o gate ps2): {len(pontos)} pontos do percurso, {len(problemas)} problema(s)"
    return Result("hl2", FAIL if problemas else PASS, resumo, problemas + det)
