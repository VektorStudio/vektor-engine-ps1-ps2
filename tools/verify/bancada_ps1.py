"""O gate da bancada do PS1 (P76, 13/11/2026), dentro do `verify.py bancada`.

1. compila o BANCADA.EXE de teste (BANCADA_TESTE=1) e monta o disco com o PADRAO.BIN (20.000 setores);
2. roda no DuckStation (o mesmo do gate emulator, pelo run_game.py) com o cartão do disco apagado antes (o
   `memcards/bancada_1.mcd`: o DuckStation dá um cartão a cada disco; os dos jogos não são tocados);
3. confere: os autotestes, as sondas do Rápido, o Checkup geral inteiro, um Geral cancelado (o parcial), o disco de teste
   (setores conferidos e o conteúdo das zonas certo, as assinaturas das zonas diferentes entre si), e o cartão lido de
   volta pelo validador independente (memcard_check.py): as 3 sessões e o índice, cada bloco com o CRC certo;
4. compila o BANCADA.EXE de console e deixa o disco pronto para gravar em tools/verify/saida/bancada_ps1/.

Os tempos do leitor e do cartão são os do DuckStation, não os de um console.
"""
from __future__ import annotations

import json
import os
import re
import shutil
import struct
import subprocess
import sys
import zlib
from pathlib import Path

ESPERADAS = ["BANCADA LAUDOTEST OK", "BANCADA CRCTEST OK", "BANCADA MARCHTEST OK", "BANCADA IDENT ", "BANCADA CONTROLE ", "BANCADA CARTAO OK",
             "BANCADA RAM OK", "BANCADA SCRATCHPAD OK", "BANCADA VRAM OK", "BANCADA LEITOR OK", "BANCADA PADRAO ", "BANCADA RELOGIO ", "BANCADA FERRAMENTA PROVA abriu", "BANCADA CDAUDIO ", "BANCADA RELOGIOVIDEO ", "BANCADA SPU OK", "BANCADA SOM tom esquerda=ouviu direita=ouviu", "BANCADA VIDEO ",
             "BANCADA VIBRACAO ", "BANCADA CANCELADA", "BANCADA FIM",
             # BC25c: a versão do GPU, o mouse da porta 2 (o gate não tem: anota e segue) e a tampa (pulada no emulador)
             "BANCADA GPU versao=", "BANCADA MOUSE ", "BANCADA TAMPA ",
             # BC26: o leitor mais fundo no Geral (1x e 2x nas 3 zonas, 6 buscas, o SCEx e o veredito)
             "BANCADA LEITORFUNDO controlador", "BANCADA LEITORFUNDO zona=externa 2x", "BANCADA LEITORFUNDO buscas", "BANCADA LEITORFUNDO scex",
             "BANCADA LEITORFUNDO veredito",
             # BC28: o original contra o CD-R (a troca pela tampa: pulada no emulador)
             "BANCADA ORIGINAL ",
             # BC29: o leitor quente (no gate, a espera é de 20 s em vez de 15 min, dentro do Geral)
             "BANCADA DERIVA ",
             # BC30: botão por botão (o roteiro aperta cada um)
             "BANCADA BOTOES ",
             # BC31: o cartão inteiro só lendo
             "BANCADA CARTAOTUDO ",
             # BC32 (B): a região do leitor; BC35: o cartão setor por setor (o DuckStation responde o 52h)
             "BANCADA LEITORFUNDO regiao do leitor", "BANCADA LEITORFUNDO getid int2", "BANCADA CARTAOCRU 1024 setores",
             # BC36: a BIOS conferida pelo CRC32 (o DuckStation do gate usa a 3.0a, 8D8CB7E4: tem de conferir)
             "BANCADA BIOSCRC "]


def run_bancada_ps1(root: Path, run, tail, build_env) -> tuple[list[str], list[str]]:
    """(problemas, detalhes)."""
    det: list[str] = []
    proj = root / "projects" / "MeuJogoPS1" / "bancada"
    env = build_env()
    make = shutil.which("make", path=env.get("PATH")) or "make"
    saida = root / "tools" / "verify" / "saida" / "bancada_ps1"
    shutil.rmtree(saida, ignore_errors=True)
    saida.mkdir(parents=True, exist_ok=True)
    run([make, "clean"], cwd=proj, env=env, timeout=120)
    r = run([make, "iso", "BANCADA_TESTE=1", "PADRAO_SETORES=20000"], cwd=proj, env=env, timeout=900)
    cue = proj / "output" / "bancada.cue"
    if r.returncode != 0 or not cue.exists():
        return ["PS1: o BANCADA.EXE ou o disco não compilou"] + tail(r.stdout + r.stderr, 20), det
    sys.path.insert(0, str(root / "tools" / "verify"))
    import emulator
    import memcard_check
    cartao = emulator._memcards_dir() / "bancada_1.mcd"
    if cartao.exists():
        cartao.unlink()
    r = run([sys.executable, str(root / "tools" / "verify" / "run_game.py"), str(cue), "--seconds", "420", "--until", "PS1ENGINE:BANCADA FERRAMENTA PROVA", "--json"],
            cwd=root, timeout=900, env={**os.environ, "PYTHONIOENCODING": "utf-8"})
    try:
        d = json.loads(r.stdout)
    except json.JSONDecodeError:
        return ["PS1: a saída do run_game.py não é o JSON esperado"] + tail(r.stdout + r.stderr, 10), det
    linhas = [l[l.find("PS1ENGINE:") + 10:] for l in d.get("tty", []) if "PS1ENGINE:" in l]
    timeouts = sum(1 for l in d.get("tty", []) if "timeout" in l.lower())
    (saida / "registro.txt").write_text("\n".join(linhas) + "\n", encoding="utf-8")
    prob = [f"PS1: falta a linha '{e}'" for e in ESPERADAS if not any(l.startswith(e) for l in linhas)]
    prob += [f"PS1: {l}" for l in linhas if l.startswith("BANCADA") and " FAIL" in l]
    if not any(l.startswith("BANCADA ROTEIRO apagou") and l.endswith("ok") for l in linhas):
        prob.append("PS1: o roteiro não apagou a sessão 0001 (o caso positivo do C2 ficou sem prova)")
    for n, est in ((1, "completa"), (2, "completa"), (3, "parcial")):
        if not any(f"numero={n} {est}" in l for l in linhas):
            prob.append(f"PS1: esperava a sessão {n} {est} (Rápido, Checkup geral, Geral cancelado)")
    zonas = [l for l in linhas if "LEITOR zona=" in l and "passada=1" in l]
    if any("conteudo=ERRADO" in l for l in zonas) or not any("conteudo=certo" in l for l in zonas):
        prob.append("PS1: o conteúdo das zonas do disco de teste não conferiu")
    ass = {re.search(r"assinatura=([0-9A-F]+)", l).group(1) for l in zonas[:3] if re.search(r"assinatura=([0-9A-F]+)", l)}
    if len(ass) < 3:
        prob.append(f"PS1: as 3 zonas deram a mesma assinatura ({ass}): a dupla leitura ficaria cega")
    if any(re.search(r"PADRAO \d+ setores .* [1-9]\d* errado", l) for l in linhas):
        prob.append("PS1: setor errado no disco de teste (no emulador não pode)")
    # o cartão
    if not cartao.exists():
        prob.append("PS1: o DuckStation não gravou o memcards/bancada_1.mcd")
    else:
        problemas, arqs = memcard_check.check(cartao.read_bytes())
        prob += [f"PS1 cartão: {p}" for p in problemas if "BANCADA" in p]
        nomes = sorted(arqs)
        # o caso positivo do C2: o roteiro apaga a 0001 antes da 3ª sessão, e a 3ª sai 0003 (sem regravar a 0002)
        if "BABANCADA-0001" in arqs:
            prob.append("PS1 cartão: a sessão 0001 devia ter sido apagada pelo roteiro (o caso positivo do C2)")
        for n in ("BABANCADA-0002", "BABANCADA-0003", "BABANCADA-INDICE"):
            if n not in arqs:
                prob.append(f"PS1 cartão: falta {n} (há: {', '.join(nomes)})")
                continue
            b = arqs[n][:8192]
            if struct.unpack("<I", b[8188:8192])[0] != (zlib.crc32(b[:8188]) & 0xFFFFFFFF):
                prob.append(f"PS1 cartão: {n} com o CRC do bloco errado")
        if "BABANCADA-0002" in arqs:
            texto = arqs["BABANCADA-0002"][512:8188].split(b"\0")[0].decode("utf-8", "replace")
            (saida / "sessao_0002.txt").write_text(texto, encoding="utf-8")
            for t in ("LAUDO DA BANCADA", "Disco de teste:", "VRAM:", "VSync:"):
                if t not in texto:
                    prob.append(f"PS1 cartão: o texto da sessão 2 não tem '{t}'")
        shutil.copy2(cartao, saida / "bancada_1.mcd")
    if timeouts:
        det.append(f"PS1: aviso: {timeouts} 'VSync() timeout' do SDK logo depois das gravações longas no cartão (as interrupções ficam com a BIOS ~2 s)")
    det += [f"  PS1 {l}" for l in linhas if l.startswith(("BANCADA IDENT", "BANCADA CARTAO", "BANCADA RAM", "BANCADA VRAM", "BANCADA LEITOR OK", "BANCADA PADRAO", "BANCADA RELOGIO", "BANCADA SPU", "BANCADA SOM", "BANCADA SALVAR"))][:18]
    # o disco de console para o usuário gravar
    run([make, "clean"], cwd=proj, env=env, timeout=120)
    r = run([make, "iso", "PADRAO_SETORES=200000"], cwd=proj, env=env, timeout=1800)
    if r.returncode == 0 and cue.exists():
        for a in ("bancada.bin", "bancada.cue"):
            shutil.copy2(proj / "output" / a, saida / a)
        shutil.copy2(proj / "build" / "BANCADA.ELF", saida / "BANCADA.ELF")  # com os nomes: para a auditoria de segurança
        det.append("PS1: disco de console (com o PADRAO.BIN de 200.000 setores, ~400 MB: cobre o CD até perto da borda) em tools/verify/saida/bancada_ps1/bancada.cue")
        # DT-480: o disco de console pelo boot completo da BIOS (sem o -fastboot): o shell lê o SYSTEM.CNF e carrega o EXE
        # como no console. Prova o caminho de boot com a BIOS que o DuckStation tiver (a região do disco sai "Other": ele
        # usa a americana); a conferência do código de região (SCEx) e do logo ficam com o console e o desbloqueio.
        r = run([sys.executable, str(root / "tools" / "verify" / "run_game.py"), str(saida / "bancada.cue"), "--seconds", "90",
                 "--until", "PS1ENGINE:BANCADA MARCHTEST OK", "--bios-completa", "--json"],
                cwd=root, timeout=300, env={**os.environ, "PYTHONIOENCODING": "utf-8"})
        try:
            d = json.loads(r.stdout)
        except json.JSONDecodeError:
            d = {}
        tty = d.get("tty", [])
        bios = next((l for l in tty if "Using BIOS" in l), "")
        if any("BANCADA MARCHTEST OK" in l for l in tty):
            det.append("PS1: boot completo pela BIOS (sem o atalho) do disco de console: abriu" + (f" ({bios.strip()})" if bios else ""))
        else:
            prob.append("PS1: o disco de console não abriu pelo boot completo da BIOS (DT-480)")
    else:
        prob.append("PS1: o disco de console não compilou")
    run([make, "clean"], cwd=proj, env=env, timeout=120)
    return prob, det
