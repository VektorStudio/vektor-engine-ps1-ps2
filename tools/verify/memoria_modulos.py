"""HE13 (22/11/2026): o orçamento da RAM do PS2 por módulo, medido (o pedido do usuário: "Sim, aplique").

Duas partes, as duas medidas, nenhum número de fora:
- a fixa: cada objeto da build/ (os .o do jogo) pelo size do EE: o código (.text e as .rodata), os dados (.data), o
  zerado (.bss) e a arena do nível (.arena_nivel, a seção NOLOAD do linkfile); agrupados por módulo (MODULOS);
- a do heap: as linhas do registro do jogo. MEMETAPA <etapa> heap <n> KB (o heap usado depois de cada marco do boot e
  de cada sala), SALA (o "heap livre" de cada sala) e PACOTESALA (a RAM da região da sala e o pico).

Uso:
  python tools/verify/memoria_modulos.py <pasta build/> [--registro <log do jogo>] [--md <saída.md>]
"""
from __future__ import annotations

import argparse
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SIZE = ROOT / "tools" / "ps2" / "ps2dev" / "ps2dev" / "ee" / "bin" / "mips64r5900el-ps2-elf-size.exe"

# o módulo de cada objeto, pelo começo do nome (o primeiro que casa); o resto vai em "outros"
MODULOS = [
    ("mundo e desenho", ("mundo", "lod", "faixa", "octree", "luz", "luz_assada", "sombra", "decal", "reflexo", "anel",
                         "efeitos", "telafx", "particulas", "sprite3d", "camada2d", "simd", "recorte", "agua", "mar",
                         "lanterna", "clima", "fundo", "camera", "inspetor", "gs_leitor")),
    ("pacote e disco", ("pacote", "disco", "lz4", "mapa", "arena", "sala", "fluxo")),
    ("física, IA e entidades", ("fisica", "entidade", "spawn", "campo", "jogador", "ik", "ator", "atores_ia", "lutador",
                                "combate", "impactos", "personagem")),
    ("som e música", ("som", "voz", "reverb", "musica", "fonemas", "boca", "ritmo", "audsrv", "libsd", "ps2snd")),
    ("Lua e roteiro", ("script", "lua", "dialogo", "cinematica", "sustos", "diario", "caderno", "inventario", "marcas")),
    ("vídeo", ("video", "mpeg", "ogg", "som_video", "filme")),
    ("RenderWare", ("rw", "orwf")),
    ("rede e USB", ("rede", "lobby", "online", "luta_rede", "usb", "ps2kbd", "ps2mouse")),
    ("tabelas do projeto (_ia)", ("modelos_ia", "sons_ia", "vazio_ia", "colisoes_ia", "terreno_ia", "sprites_ia",
                                  "personagem_ia", "icone_ia", "dados_ia", "filme3d_ia", "musica_ia", "boca_ia",
                                  "avisos_ia", "imagens_ia")),
    ("motor (main e o resto)", ("main", "doutor", "crash", "texto", "fonte", "controle", "cartao", "pausa", "creditos",
                                "estresse", "depurar", "captura", "fita", "savever", "hudvida", "pilha", "fps")),
]


def modulo_de(nome: str) -> str:
    base = nome.lower()
    # o mais comprido que casa primeiro ("som_video" é vídeo, não som; "luz_assada" é o mundo)
    melhor = ("outros", 0)
    for mod, prefixos in MODULOS:
        for p in prefixos:
            if base.startswith(p) and len(p) > melhor[1]:
                melhor = (mod, len(p))
    return melhor[0]


def tamanhos(objeto: Path) -> dict[str, int]:
    """As seções de um .o pelo size -A do EE: código, dados, bss e arena (bytes)."""
    r = subprocess.run([str(SIZE), "-A", str(objeto)], capture_output=True, text=True)
    t = {"codigo": 0, "dados": 0, "bss": 0, "arena": 0}
    for linha in r.stdout.splitlines():
        m = re.match(r"^(\.\S+)\s+(\d+)\s+\d+", linha.strip())
        if not m:
            continue
        sec, n = m.group(1), int(m.group(2))
        if sec == ".text" or sec.startswith(".rodata"):
            t["codigo"] += n
        elif sec in (".data", ".sdata"):
            t["dados"] += n
        elif sec in (".bss", ".sbss") or sec.startswith(".bss."):
            t["bss"] += n
        elif sec == ".arena_nivel":
            t["arena"] += n
    return t


def fixa(build: Path) -> dict[str, dict[str, int]]:
    por_mod: dict[str, dict[str, int]] = {}
    for o in sorted(build.glob("*.o")):
        t = tamanhos(o)
        m = por_mod.setdefault(modulo_de(o.stem), {"codigo": 0, "dados": 0, "bss": 0, "arena": 0, "objetos": 0})
        for k, v in t.items():
            m[k] += v
        m["objetos"] += 1
    return por_mod


def do_registro(texto: str) -> dict:
    """As linhas MEMETAPA, SALA (heap livre) e PACOTESALA (a região da sala) do registro do jogo."""
    etapas = [(m.group(1), int(m.group(2))) for m in re.finditer(r"PS2ENGINE:MEMETAPA (\S+) heap (\d+) KB", texto)]
    salas = [(m.group(1), int(m.group(2))) for m in re.finditer(r"PS2ENGINE:SALA (\S+) \(.*?heap livre (\d+) KB\)", texto)]
    regiao = [(m.group(1), int(m.group(2)), int(m.group(3)), int(m.group(4)))
              for m in re.finditer(r"PACOTESALA \S+ sala (\S+): .*?RAM (\d+) de (\d+) KB \(pico (\d+)\)", texto)]
    mapa = re.search(r"MAPATEST OK .*?heap ate \S+ \((\d+) KB.*?arena do nivel \S+ \((\d+) de (\d+) KB\)", texto)
    return {"etapas": etapas, "salas": salas, "regiao": regiao,
            "heap_kb": int(mapa.group(1)) if mapa else None,
            "arena_kb": (int(mapa.group(2)), int(mapa.group(3))) if mapa else None}


META_LIVRE_KB = 2048  # o plano de testes do porte (HL2_PLANO_DE_TESTES.md): 2 MB livres em toda sala


def livre_de_verdade(reg: dict) -> list[tuple[str, int, int | None]]:
    """A RAM livre de cada sala: o "heap livre" da linha SALA é só o mallinfo (os blocos livres dentro do heap já pedido
    ao sistema); o que falta pedir até o fim do heap também está livre. Livre de verdade = o heap inteiro (MAPATEST) - o
    heap já pedido (o MEMETAPA da sala, logo antes da linha SALA) + os blocos livres. O MEMETAPA da sala é medido antes
    de os objetos dela serem montados (no quadro seguinte): por isso o heap já pedido usado é o maior até ali e o da
    sala seguinte (o que a montagem desta pediu aparece no próximo marco)."""
    usados = [u for nome, u in reg["etapas"] if nome.startswith("sala_")]
    saida = []
    for i, (sala, livre) in enumerate(reg["salas"]):
        real = None
        if reg["heap_kb"] and i < len(usados):
            pedido = max(usados[: i + 2])  # (o marco da próxima sala já traz a montagem desta)
            real = reg["heap_kb"] - pedido + livre
        saida.append((sala, livre, real))
    return saida


def tabela_md(por_mod: dict, reg: dict | None) -> str:
    kb = lambda b: f"{b / 1024:,.0f}".replace(",", ".")
    linhas = ["| Módulo | Objetos | Código | Dados | Zerado (bss) | Arena do nível | Total fixo |",
              "|---|---:|---:|---:|---:|---:|---:|"]
    tot = {"codigo": 0, "dados": 0, "bss": 0, "arena": 0}
    for mod, t in sorted(por_mod.items(), key=lambda kv: -(kv[1]["codigo"] + kv[1]["dados"] + kv[1]["bss"] + kv[1]["arena"])):
        soma = t["codigo"] + t["dados"] + t["bss"] + t["arena"]
        linhas.append(f"| {mod} | {t['objetos']} | {kb(t['codigo'])} | {kb(t['dados'])} | {kb(t['bss'])} | {kb(t['arena'])} | {kb(soma)} |")
        for k in tot:
            tot[k] += t[k]
    linhas.append(f"| **total** | | {kb(tot['codigo'])} | {kb(tot['dados'])} | {kb(tot['bss'])} | {kb(tot['arena'])} | "
                  f"{kb(sum(tot.values()))} |")
    partes = ["Valores em KB, medidos pelo `size -A` do EE nos `.o` da build (a parte fixa).", "", *linhas]
    if reg:
        partes += ["", "### O heap, medido no jogo"]
        if reg["heap_kb"]:
            partes.append(f"- O heap vai até {reg['heap_kb']:,} KB; a arena do nível usa {reg['arena_kb'][0]:,} de "
                          f"{reg['arena_kb'][1]:,} KB (MAPATEST).".replace(",", "."))
        anterior = 0
        for etapa, usado in reg["etapas"]:
            partes.append(f"- depois de **{etapa}**: o heap usado é {usado:,} KB (+{usado - anterior:,} KB)".replace(",", "."))
            anterior = usado
        for sala, livre, real in livre_de_verdade(reg):
            txt = f"- sala **{sala}**: {livre:,} KB livres dentro do heap já pedido"
            if real is not None:
                txt += f"; **RAM livre de verdade {real:,} KB** {'(meta de 2 MB: ok)' if real >= META_LIVRE_KB else '(ABAIXO da meta de 2 MB)'}"
            partes.append(txt.replace(",", "."))
        for sala, uso, cap, pico in reg["regiao"]:
            partes.append(f"- a região da sala **{sala}**: {uso:,} de {cap:,} KB (pico {pico:,})".replace(",", "."))
    return "\n".join(partes) + "\n"


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("build")
    ap.add_argument("--registro", default="")
    ap.add_argument("--md", default="")
    a = ap.parse_args(argv[1:])
    if not SIZE.exists():
        print(f"falta o {SIZE}")
        return 2
    por_mod = fixa(Path(a.build))
    reg = do_registro(Path(a.registro).read_text(encoding="utf-8", errors="replace")) if a.registro else None
    md = tabela_md(por_mod, reg)
    if a.md:
        Path(a.md).write_text(md, encoding="utf-8")
    print(md)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
