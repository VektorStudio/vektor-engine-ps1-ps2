"""Auditoria de material (gate "material"): o repositório e o que ele gera não podem levar material da Sony.

Ideia do firmware-cleanup do PSoXide (GPL; aqui só a ideia, código próprio). Confere, nos arquivos versionados ou não
ignorados (o que iria num commit ou num pacote) e nos executáveis e discos gerados pelos projetos:

1. arquivos de 512 KiB (o tamanho de uma BIOS do PS1): só passa o OpenBIOS livre (MIT), reconhecido pela marca
   "OpenBIOS" dentro dele;
2. executáveis PS-X EXE: a área de texto opcional do cabeçalho (0x4C..0x7FF) não pode ter texto de fabricante
   (o PSoXide achou "Sony Computer Entertainment..." ali em 20 executáveis);
3. imagens de disco geradas: os 16 primeiros setores (área de sistema, onde fica o texto de licença) sem o texto;
4. qualquer arquivo com "Sony Computer Entertainment" ou um vídeo de abertura "scee/scea/scei_logo": só nos que leem
   esse texto de arquivos do usuário (detecção de BIOS e de região de disco), nos testes deles e na documentação. As
   siglas SCEE/SCEA/SCEI em comentário citando um manual são citação de fonte e passam. O `_arquivado/` (código velho
   que não é compilado) vira nota, não reprovação.

Um achado não prova autoria: precisa de olho humano. A auditoria não substitui um advogado.
"""
from __future__ import annotations

import re
import json
import subprocess
from pathlib import Path

BIOS_SIZE = 512 * 1024
# no cabeçalho do EXE e na área de sistema do disco: o nome e as siglas regionais
VENDOR = re.compile(rb"Sony Computer Entertainment|\bSCE[AEI]\b")
# nos arquivos: o nome como texto e os vídeos de abertura da Sony (as siglas em comentário são citação de fonte)
VENDOR_TEXT = re.compile(rb"Sony Computer Entertainment|sce[aei]_logo", re.IGNORECASE)

# quem pode ter o texto e por quê (caminhos relativos à raiz, com /)
ALLOWED_TEXT = {
    "src/Ps1Engine.Core/Silicon/BiosInfo.cs": "lê a BIOS que o usuário escolhe para mostrar a região",
    "tools/cdrom_master.py": "lê o setor 4 de discos para dizer a região (não escreve o texto)",
    "tools/verify/material_audit.py": "a própria auditoria",
    "tests/Ps1Engine.Tests/BiosInfoTests.cs": "testa a detecção de região",
    "tools/verify/tests/test_material_audit.py": "testa a auditoria",
    "tools/verify/tests/test_cdrom_master.py": "monta um setor de licença falso para testar a detecção de região",
}


def _listed(root: Path) -> list[Path]:
    out = subprocess.run(["git", "ls-files", "--cached", "--others", "--exclude-standard", "-z"],
                         cwd=root, capture_output=True)
    if out.returncode != 0:
        raise RuntimeError("git ls-files falhou: " + out.stderr.decode(errors="replace"))
    return [root / p for p in out.stdout.decode("utf-8", errors="replace").split("\0") if p]


def is_openbios(data: bytes) -> bool:
    return b"OpenBIOS" in data


def exe_header_vendor(data: bytes) -> bool:
    """Um PS-X EXE com texto de fabricante na área opcional do cabeçalho (0x4C..0x7FF)."""
    return data[:8] == b"PS-X EXE" and VENDOR.search(data[0x4C:0x800]) is not None


def disc_vendor(data_head: bytes) -> bool:
    """Os 16 primeiros setores brutos (2352 bytes) de uma imagem de disco com o texto de licença."""
    return VENDOR.search(data_head) is not None


def audit(root: Path) -> tuple[list[str], list[str]]:
    """Devolve (problemas, notas)."""
    problems: list[str] = []
    notes: list[str] = []
    archived = 0
    files = _listed(root)
    generated = list(root.glob("projects/*/build/MAIN.EXE")) + list(root.glob("projects/*/output/*.bin"))
    for p in sorted(set(files + generated)):
        if not p.is_file():
            continue
        rel = p.relative_to(root).as_posix()
        size = p.stat().st_size
        if rel.endswith(".bin") and "/output/" in rel:
            with p.open("rb") as f:
                if disc_vendor(f.read(16 * 2352)):  # a área de sistema (16 setores brutos) basta
                    problems.append(f"{rel}: imagem de disco com texto de licença da Sony na área de sistema")
            continue
        if size > 64 * 1024 * 1024:
            notes.append(f"{rel}: {size // (1024 * 1024)} MB, só o começo foi lido")
        with p.open("rb") as f:
            data = f.read(min(size, 64 * 1024 * 1024))
        if size == BIOS_SIZE:
            if is_openbios(data):
                notes.append(f"{rel}: 512 KiB, é o OpenBIOS livre (MIT)")
            else:
                problems.append(f"{rel}: 512 KiB (tamanho de BIOS do PS1) e não é o OpenBIOS: confira de onde veio")
            continue
        if exe_header_vendor(data):
            problems.append(f"{rel}: executável PS-X EXE com texto de fabricante no cabeçalho (0x4C..0x7FF)")
            continue
        if rel in ALLOWED_TEXT or rel.endswith(".md"):
            continue
        m = VENDOR_TEXT.search(data)
        if m and rel.startswith("_arquivado/"):
            archived += 1
            continue
        if m:
            line = data[:m.start()].count(b"\n") + 1
            problems.append(f"{rel}:{line}: '{m.group().decode(errors='replace')}' (texto da Sony fora da lista permitida)")
    if archived:
        notes.append(f"_arquivado/: {archived} arquivo(s) com o texto (código velho, não compilado nem usado)")
    problems += licencas(root)
    return problems, notes


if __name__ == "__main__":
    import sys
    r = Path(__file__).resolve().parents[2]
    pr, nt = audit(r)
    for n in nt:
        print("nota:", n)
    for x in pr:
        print("PROBLEMA:", x)
    sys.exit(1 if pr else 0)


# AG6 (28/11/2026): as licenças que proíbem distribuir o asset (só pesquisa ou avaliação) e as que ainda não foram
# conferidas. A mesma lista está no ManifestoDeAssets.cs (o test_material_audit confere as duas).
LICENCAS_SO_PESQUISA = ("qwen research", "só pesquisa", "research only", "non-commercial research", "avaliação apenas")
LICENCAS_A_CONFERIR = ("", "a conferir", "não conferida", "desconhecida")


def licencas(root: Path) -> list[str]:
    """Os assets do ASSET_MANIFEST.json de cada jogo (PS1 e PS2) que não podem ir para um disco distribuído."""
    problems = []
    for arq in sorted(list(root.glob("projects/*/ASSET_MANIFEST.json")) + list(root.glob("projects_ps2/*/ASSET_MANIFEST.json"))):
        if arq.parent.name.lower().startswith("farol"):  # o Farol fica fora de todo teste
            continue
        rel = arq.relative_to(root).as_posix()
        try:
            assets = json.loads(arq.read_text(encoding="utf-8")).get("assets", [])
        except (OSError, ValueError) as e:
            problems.append(f"{rel}: não li o manifesto ({e})")
            continue
        for a in assets:
            lic = str(a.get("licenca", "")).strip()
            baixa = lic.lower()
            if baixa in LICENCAS_A_CONFERIR:
                problems.append(f"{rel}: {a.get('arquivo')} sem licença conferida ('{lic}'): não vai para o disco")
            elif any(x in baixa for x in LICENCAS_SO_PESQUISA):
                problems.append(f"{rel}: {a.get('arquivo')} tem a licença '{lic}' (só pesquisa): troque o asset antes de distribuir")
    return problems
