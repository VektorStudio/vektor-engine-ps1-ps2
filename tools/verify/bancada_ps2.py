"""O gate `bancada` (P77/P78, 13/11/2026): a bancada de diagnóstico do PS2 no PCSX2.

1. a base do P75 em dia (tools/bancada/gerar_base.py --conferir);
2. compila o BANCADA.ELF de console e o do gate (BANCADA_TESTE=1) numa pasta sem espaços; o ELF de console não pode
   ter nenhuma função de escrita na NVM nem de formatar o cartão (os símbolos do ELF com os nomes);
3. roda o do gate no PCSX2 (pasta de dados própria: tools/ps2/pcsx2_bancada) com:
   - um "pendrive do OPL" falso no host: (APPS/, CFG/, DVD/, ul.cfg), com o hash de cada arquivo antes;
   - uma ISO como disco no leitor (o leitor do PCSX2: os tempos não são de um leitor real, só a lógica);
   - um cartão novo formatado pela engine (ps1cli ps2 cartao ... formatar);
   o roteiro aperta os botões: uma sessão Rápida salva nos dois destinos e uma Geral cancelada no meio (o parcial);
4. confere: os autotestes, as sondas, os dois "SALVAR ... OK" de cada sessão, a sessão 1 completa e a 2 parcial, os
   arquivos em OPL/BANCADA/ (o RELATORIO.HTML, o COMPARATIVO da 2ª sessão, o INDICE com 2 sessões), o cartão lido de
   volta pelo ps1cli (o icon.sys e o LAUDO.TXT), e nenhum arquivo fora de OPL/BANCADA/ mudado ou criado.

O PCSX2 é opcional na máquina: sem ele (ou sem a BIOS), o gate dá SKIP com o motivo (o SKIP não aprova nada).
"""
from __future__ import annotations

import hashlib
import re
import os
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

ESPERADAS = [
    "BANCADA LAUDOTEST OK", "BANCADA CRCTEST OK", "BANCADA MARCHTEST OK", "BANCADA ORIGEMTEST OK", "BANCADA IDENT ",
    "BANCADA CONTROLE ", "BANCADA CARTAO slot=1", "BANCADA RDRAM OK", "BANCADA SCRATCHPAD OK", "BANCADA GS OK",
    "BANCADA VU OK", "BANCADA EXPANSAO ", "BANCADA SIF OK", "BANCADA RELOGIO ", "BANCADA MAPA 128 pontos", "BANCADA VIBRACAO vibrou", "BANCADA VIDEO ", "BANCADA CANCELADA", "BANCADA NVM 512 de 512", "BANCADA SEMRETENTATIVA ", "BANCADA LEITORIOP zona=", "BANCADA LEITORIOP busca", "BANCADA VIDEOMODO voltou sozinho", "BANCADA VIDEOMODO confirmado: 480p", "BANCADA IOPRAM OK", "BANCADA CARTAOTODO OK", "BANCADA REDE ", "BANCADA INFRAVERMELHO ", "BANCADA PORTASUSB ", "BANCADA DVDCAMADAS ", "BANCADA BANDEJA ", "BANCADA SOM RAM OK", "BANCADA SOM tom esquerda=ouviu direita=ouviu; no SPU2 a voz tocou: esquerda=sim direita=sim", "BANCADA PADRAO o disco de teste", "BANCADA CARGA OK", "BANCADA LEITORQUENTE ", "BANCADA REFERENCIA gravada", "BANCADA REFERENCIA VU0 igual", "BANCADA DURACOES ", "BANCADA FERRAMENTAS 1 app", "BANCADA TELATEST OK", "BANCADA FIM",
    # BC7: o relógio lido na Identificação (no PCSX2 ele anda) e a comparação com a sessão anterior pelo índice
    "BANCADA RELOGIO stat=", "BANCADA RELOGIO contra a sessao anterior",
    # BC8: a ficha do console (o autoteste com o SCPH-90006 e a linha medida no console emulado)
    "BANCADA CONSOLETEST OK", "BANCADA CONSOLE ",
    # BC10: a varredura completa da ISO do gate (5ª sessão)
    "BANCADA VARREDURA comecou", "BANCADA VARREDURA OK",
    # BC11: o padrão do TESTMODE na RDRAM (o PS2 RDRAM Test) e a consulta da temperatura (o PS2Temps; no PCSX2 pode sair "nao medida")
    "BANCADA RDRAMTM OK", "BANCADA TEMPERATURA ",
    # BC12: a velocidade do pendrive (o host: do PCSX2 faz o papel dele), com o dado conferido
    "BANCADA VELOCIDADE pendrive medida",
]
# o ID do console do gate no PCSX2 (a família FAT pela BIOS 1.60, sem o modelo, o Mechacon 6.2, a região A e a série que o
# roteiro digita): o índice semeado usa este ID para o caso positivo do relógio
ID_GATE = "FAT-SEMMODELO-M6.2-A-0000001"
PADRAO_SETORES = 200000  # o disco de teste da ISO da bancada (BC5): o mesmo tamanho do disco de console do PS1
PROIBIDOS = ("sceCdWriteNVM", "sceCdWI", "sceCdWM", "sceCdWriteConsoleID", "mcFormat", "mcUnformat", "mcEraseBlock", "mcWritePage")


def _hash_arvore(raiz: Path) -> dict[str, str]:
    """Cada arquivo pelo hash e cada pasta pela marca "pasta" (BM1, 28/11: a pasta vazia criada fora da área da bancada
    não aparecia, porque só os arquivos entravam)."""
    return {str(p.relative_to(raiz)).replace("\\", "/") + ("/" if p.is_dir() else ""): hashlib.sha256(p.read_bytes()).hexdigest() if p.is_file() else "pasta"
            for p in sorted(raiz.rglob("*"))}


def _pcsx2() -> Path:
    e = os.environ.get("PS1ENGINE_PCSX2")
    return Path(e) if e else Path(os.environ.get("ProgramFiles", r"C:\Program Files")) / "PCSX2" / "pcsx2-qt.exe"


def _bios() -> str | None:
    pasta = Path.home() / "Documents" / "PCSX2" / "bios"
    if not pasta.is_dir():
        return None
    env = os.environ.get("PS1ENGINE_PCSX2_BIOS")
    if env and (pasta / env).exists():
        return env
    bins = sorted(p.name for p in pasta.iterdir() if p.is_file() and p.stat().st_size == 4 * 1024 * 1024)
    return next((b for b in bins if "39001" in b.lower()), bins[0] if bins else None)


def _ini(dados: Path, bios: str) -> None:
    (dados / "PCSX2" / "inis").mkdir(parents=True, exist_ok=True)
    (dados / "PCSX2" / "inis" / "PCSX2.ini").write_text(f"""[UI]
SettingsVersion = 1
SetupWizardIncomplete = false
ConfirmShutdown = false
PauseOnFocusLoss = false
StartPaused = false
StartFullscreen = false

[Folders]
Bios = {Path.home() / 'Documents' / 'PCSX2' / 'bios'}

[Filenames]
BIOS = {bios}

[EmuCore]
EnableFastBoot = true
HostFs = true
EnableDiscordPresence = false
EnableCheats = false
EnablePatches = false

[Logging]
EnableSystemConsole = false
EnableFileLogging = true
EnableTimestamps = false
EnableEEConsole = true
EnableIOPConsole = true

[AutoUpdater]
CheckAtStartup = false
""", encoding="utf-8")


def _linhas(log: Path) -> list[str]:
    if not log.exists():
        return []
    out = []
    for l in log.read_text(encoding="utf-8", errors="replace").splitlines():
        i = l.find("PS2ENGINE:")
        if i >= 0:
            out.append(l[i + len("PS2ENGINE:"):].rstrip())
    return out


def run_bancada_check(a, Result, PASS, FAIL, SKIP, root: Path, run, tail, find_make, curto) -> "Result":
    t_ini = time.time()
    det: list[str] = []
    r = run([sys.executable, "-I", str(root / "tools" / "bancada" / "gerar_base.py"), "--conferir"], cwd=root, timeout=120)
    if r.returncode != 0:
        return Result("bancada", FAIL, "a base do P75 está desatualizada ou inválida", tail(r.stdout + r.stderr, 15))
    det.append(r.stdout.strip().splitlines()[0])
    dev = root / "tools" / "ps2" / "ps2dev" / "ps2dev"
    if os.environ.get("PS2DEV") and Path(os.environ["PS2DEV"]).is_dir():
        dev = Path(os.environ["PS2DEV"])  # o mesmo PS2DEV que o Ps2Ferramentas do Studio aceita (numa worktree sem o tools/ps2)
    make = find_make()
    if not (dev / "ee" / "bin" / "mips64r5900el-ps2-elf-gcc.exe").exists() or not make:
        return Result("bancada", SKIP, "sem o ps2dev (tools/ps2/ps2dev) ou sem o make", det)
    d = curto(dev)
    env = dict(os.environ)
    env.update(PS2DEV=d, PS2SDK=d + "/ps2sdk", GSKIT=d + "/gsKit")
    env["PATH"] = os.pathsep.join([str(dev / "bin"), str(dev / "ee" / "bin"), str(dev / "iop" / "bin"), str(Path(make).parent), env.get("PATH", "")])
    tmp = Path(tempfile.mkdtemp(prefix="bancada_"))
    saida = root / "tools" / "verify" / "saida" / "bancada"
    shutil.rmtree(saida, ignore_errors=True)
    saida.mkdir(parents=True, exist_ok=True)
    try:
        # a cópia sem espaços: engines/ps2/bancada e o src da engine que ela usa
        shutil.copytree(root / "engines" / "ps2" / "bancada", tmp / "ps2" / "bancada", ignore=shutil.ignore_patterns("build"))
        shutil.copytree(root / "engines" / "ps2" / "modelo3d" / "src", tmp / "ps2" / "modelo3d" / "src")
        proj = tmp / "ps2" / "bancada"
        elfs = {}
        for nome, extra in (("console", []), ("gate", ["BANCADA_TESTE=1"])):
            run([make, "clean"], cwd=proj, env=env, timeout=120)
            r = run([make, *extra], cwd=proj, env=env, timeout=900)
            elf = proj / "build" / "BANCADA.ELF"
            if r.returncode != 0 or not elf.exists():
                return Result("bancada", FAIL, f"o BANCADA.ELF ({nome}) não compilou", tail(r.stdout + r.stderr, 30))
            dst = tmp / f"BANCADA_{nome}.ELF"
            shutil.copy2(elf, dst)
            shutil.copy2(proj / "build" / "BANCADA_simbolos.elf", tmp / f"simbolos_{nome}.elf")
            elfs[nome] = dst
        nm = dev / "ee" / "bin" / "mips64r5900el-ps2-elf-nm.exe"
        simb = run([str(nm), str(tmp / "simbolos_console.elf")], cwd=tmp, timeout=120).stdout
        achados = [p for p in PROIBIDOS if any(l.split()[-1] == p for l in simb.splitlines() if l.split())]
        if achados:
            return Result("bancada", FAIL, "o BANCADA.ELF tem função proibida (NVM só leitura; o cartão nunca é formatado)", achados)
        det.append(f"BANCADA.ELF de console: {elfs['console'].stat().st_size // 1024} KB, sem {', '.join(PROIBIDOS)}")
        shutil.copy2(tmp / "simbolos_console.elf", saida / "BANCADA_simbolos.elf")  # para a auditoria de segurança
        # a pasta pronta para a raiz do pendrive do OPL (a aba Apps lê APPS/<pasta>/title.cfg: title= e boot=)
        apps = saida / "PENDRIVE" / "APPS" / "BANCADA"
        apps.mkdir(parents=True, exist_ok=True)
        shutil.copy2(elfs["console"], apps / "BANCADA.ELF")
        (apps / "title.cfg").write_bytes(b"title=Bancada de diagnostico\nboot=BANCADA.ELF\n")
        # a fonte do menu (PT Sans, SIL OFL 1.1) vai dentro do ELF: a licença acompanha o programa, como a OFL pede
        shutil.copy2(root / "tools" / "fonts" / "ptsans" / "OFL.txt", apps / "FONTE_PT_SANS_OFL.txt")
        det.append(f"pasta para o pendrive: {apps.relative_to(root)} (copie a pasta APPS para a raiz do pendrive do OPL)")
        cli = next((p for p in (root / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.exe", root / "tools" / "bin" / "ps1cli.exe") if p.exists()), None)
        if cli is None:
            return Result("bancada", SKIP, "compilou; falta o ps1cli (para gravar a ISO e ler o cartão)", det)
        # BC5: a ISO da bancada (o BANCADA.ELF de console, a licença da fonte e o disco de teste PADRAO.BIN, o mesmo da bancada
        # do PS1: 200.000 setores, ~400 MB, para as zonas do leitor caírem longe do centro). Guardado entre os gates
        padrao = root / "tools" / "verify" / "saida" / "cache_bancada" / f"PADRAO_{PADRAO_SETORES}.BIN"
        if not padrao.is_file() or padrao.stat().st_size != PADRAO_SETORES * 2048:
            padrao.parent.mkdir(parents=True, exist_ok=True)
            r = run([sys.executable, "-I", str(root / "tools" / "bancada" / "padrao.py"), "--setores", str(PADRAO_SETORES), "--saida", str(padrao)], cwd=root, timeout=1800)
            if r.returncode != 0 or not padrao.is_file():
                return Result("bancada", FAIL, "o PADRAO.BIN da ISO não foi gerado", tail(r.stdout + r.stderr, 8))
        iso_bancada = saida / "BANCADA_PS2.iso"
        r = run([str(cli), "ps2", "iso-elf", str(elfs["console"]), str(iso_bancada), "--nome", "BANCADA.ELF", "--volume", "BANCADA",
                 "--arquivo", f"PADRAO.BIN={padrao}", "--arquivo", f"OFL.TXT={root / 'tools' / 'fonts' / 'ptsans' / 'OFL.txt'}"], cwd=root, timeout=600)
        if r.returncode != 0 or not iso_bancada.is_file():
            return Result("bancada", FAIL, "a ISO da bancada (BANCADA_PS2.iso) não foi gravada", tail(r.stdout + r.stderr, 8))
        sys.path.insert(0, str(root / "tools" / "verify"))
        import ps2 as ps2_gate
        disco = ps2_gate._ler_iso(iso_bancada)
        cnf = disco.get("SYSTEM.CNF", b"").decode("ascii", errors="replace")
        if "BOOT2 = cdrom0:\\BANCADA.ELF;1" not in cnf or disco.get("BANCADA.ELF") != elfs["console"].read_bytes() or len(disco.get("PADRAO.BIN", b"")) != PADRAO_SETORES * 2048:
            return Result("bancada", FAIL, "a ISO da bancada relida não tem o SYSTEM.CNF, o ELF ou o PADRAO.BIN certos", [cnf] + sorted(disco))
        det.append(f"ISO da bancada: {iso_bancada.relative_to(root)} ({iso_bancada.stat().st_size // (1024 * 1024)} MB: o ELF de "
                   f"{elfs['console'].stat().st_size // 1024} KB e o PADRAO.BIN de teste; relida pelo leitor próprio)")

        pcsx2, bios = _pcsx2(), _bios()
        if not pcsx2.exists() or not bios:
            return Result("bancada", SKIP, "compilou; sem o PCSX2 ou sem a BIOS do console para rodar (SKIP não aprova)", det)
        # o pendrive do OPL falso no host: (a pasta do ELF)
        host = tmp / "pendrive"
        (host / "APPS" / "BANCADA").mkdir(parents=True)
        (host / "CFG").mkdir()
        (host / "DVD").mkdir()
        (host / "CFG" / "conf_opl.cfg").write_text("usb_prefix=\n", encoding="utf-8")
        (host / "ul.cfg").write_bytes(b"\x00" * 64)
        (host / "DVD" / "JOGO.iso").write_bytes(b"ISO de mentira" * 100)
        # no PCSX2 o argv[0] é "host:BANCADA.ELF" e o host: é a pasta do ELF: o ELF fica na raiz do pendrive falso (no
        # console, pela aba Apps, o argv[0] é "mass:/APPS/BANCADA/BANCADA.ELF" e a raiz é mass:/)
        shutil.copy2(elfs["gate"], host / "BANCADA.ELF")
        (host / "APPS" / "BANCADA" / "title.cfg").write_text("title=Bancada de diagnostico\nboot=BANCADA.ELF\n", encoding="utf-8")
        # os casos positivos (o baixo 10 da revisão final): um INDICE.CSV já com mais de 64 KB (420 consoles de mentira: a
        # conferência do índice grande, M1) e com a linha do console do gate com a hora do relógio no FUTURO (a 1ª sessão
        # tem de achar "VOLTOU NO TEMPO" e marcar o sintoma: o BC7 de verdade)
        indice = ["id;familia;modelo;placa;sessoes;primeira;ultima;estado;ultimo_laudo;relogio_s"]
        indice += [f"FAT-SCPH{30000 + i}-M5.6-J-OUTRO{i:04d};ps2_fat_v1_v8;SCPH-{30000 + i};GH-0{10 + i % 9};3;2026-01-01 10:00;2026-02-01 11:00;completo;"
                   f"medir PS{i % 99:03d} (linha de enchimento do gate, um console que nao existe);{800000000 + i}" for i in range(420)]
        indice.append(f"{ID_GATE};ps2_fat_v1_v8;;GH-TESTE;0;2026-01-01 00:00;2026-01-01 00:00;completo;sem achados;4000000000")
        (host / "OPL" / "BANCADA").mkdir(parents=True)
        (host / "OPL" / "BANCADA" / "INDICE.CSV").write_text("\n".join(indice) + "\n", encoding="utf-8")
        antes = _hash_arvore(host)
        dados = root / "tools" / "ps2" / "pcsx2_bancada"
        shutil.rmtree(dados, ignore_errors=True)
        _ini(dados, bios)
        cartao = dados / "PCSX2" / "memcards" / "Mcd001.ps2"
        cartao.parent.mkdir(parents=True, exist_ok=True)
        r = run([str(cli), "ps2", "cartao", str(cartao), "formatar", "--forcar"], cwd=root, timeout=120)
        if r.returncode != 0:
            return Result("bancada", FAIL, "o ps1cli não formatou o cartão do PCSX2", tail(r.stdout + r.stderr, 8))
        # DT-469: o disco no leitor durante as sessões é uma ISO pequena da bancada (o PADRAO.BIN de 6.000 setores), com UM
        # setor do disco de teste estragado de propósito dentro do bloco da zona interna: o caso positivo da conferência
        # (o leitor e a varredura têm de achar o dado errado num setor que lê sem erro)
        padrao_gate = tmp / "PADRAO_GATE.BIN"
        r = run([sys.executable, "-I", str(root / "tools" / "bancada" / "padrao.py"), "--setores", "6000", "--saida", str(padrao_gate)], cwd=root, timeout=300)
        iso = tmp / "BANCADA_GATE.iso"
        r2 = run([str(cli), "ps2", "iso-elf", str(elfs["console"]), str(iso), "--nome", "BANCADA.ELF", "--volume", "BANCADA", "--arquivo", f"PADRAO.BIN={padrao_gate}"],
                 cwd=root, timeout=300)
        if r.returncode != 0 or r2.returncode != 0 or not iso.is_file():
            return Result("bancada", FAIL, "a ISO do gate (com o disco de teste) não foi gravada", tail(r.stdout + r.stderr + r2.stdout + r2.stderr, 8))
        disco_gate = bytearray(iso.read_bytes())
        setores_gate = len(disco_gate) // 2048
        # a mesma conta das zonas da bancada (sondas.c): disco com menos de 8192 setores, a interna começa em tamanho / 8
        alvo_estragado = (setores_gate // 8 if setores_gate < 8192 else 1024) + 10
        if disco_gate[alvo_estragado * 2048: alvo_estragado * 2048 + 4] != b"PADR":
            return Result("bancada", FAIL, f"a ISO do gate: o setor {alvo_estragado} não é do PADRAO.BIN (a conta das zonas mudou?)", det)
        disco_gate[alvo_estragado * 2048 + 100] ^= 0xFF
        iso.write_bytes(bytes(disco_gate))
        det.append(f"disco do gate: {setores_gate} setores, o setor {alvo_estragado} do PADRAO.BIN estragado de propósito")
        log = dados / "PCSX2" / "logs" / "bancada_console.txt"
        log.parent.mkdir(parents=True, exist_ok=True)
        args = [str(pcsx2), "-datapath", str(dados), "-batch", "-nogui", "-fastboot", "-logfile", str(log), "-elf", str(host / "BANCADA.ELF")]
        if iso.exists():
            args += ["--", str(iso)]
        p = subprocess.Popen(args, cwd=str(pcsx2.parent))
        prazo = time.time() + int(getattr(a, "seconds", 0) or 0) + 420
        linhas: list[str] = []
        ultimo, n_ultimo = time.time(), 0
        # as fotos da janela (regra 20: como o usuário vê): o carregamento no começo, depois uma a cada 12 s
        fotos = saida / "fotos"
        fotos.mkdir(parents=True, exist_ok=True)
        try:
            sys.path.insert(0, str(root / "tools" / "verify"))
            import janela_fundo
        except ImportError:
            janela_fundo = None
        inicio, n_foto, prox_foto = time.time(), 0, time.time() + 1.5
        while time.time() < prazo and p.poll() is None:
            time.sleep(0.5)
            if janela_fundo and time.time() >= prox_foto and n_foto < 40:
                try:
                    if janela_fundo.foto(p.pid, fotos / f"bancada_{n_foto:02d}_{int(time.time() - inicio):03d}s.png"):
                        n_foto += 1
                except Exception:  # a foto é só para olhar: nunca derruba o gate
                    pass
                prox_foto = time.time() + (1.0 if time.time() - inicio < 8 else 12.0)
            linhas = _linhas(log)
            if len(linhas) != n_ultimo:
                n_ultimo, ultimo = len(linhas), time.time()
            if any(l.startswith("BANCADA FIM") for l in linhas):
                break
            if time.time() - ultimo > 120:
                det.append("(o registro ficou 120 s sem linha nova: trava)")
                break
        time.sleep(1)
        if p.poll() is None:
            p.kill()
            p.wait(10)
        linhas = _linhas(log)
        (saida / "registro.txt").write_text("\n".join(linhas) + "\n", encoding="utf-8")
        problemas = [f"falta a linha '{e}'" for e in ESPERADAS if not any(l.startswith(e) for l in linhas)]
        problemas += [l for l in linhas if l.startswith("BANCADA") and " FAIL" in l]
        # no PCSX2 o relógio é o do PC: tem de andar, com data válida. A 1ª sessão TEM de achar "VOLTOU" (o índice semeado
        # com a hora no futuro: o caso positivo do BC7) e as outras, "andou para a frente"
        problemas += [f"relógio no PCSX2: {l}" for l in linhas if l.startswith("BANCADA RELOGIO") and ("PARADO" in l or "IMPOSSIVEL" in l or "nao respondeu" in l)]
        comparacoes = [l for l in linhas if l.startswith("BANCADA RELOGIO contra a sessao anterior")]
        if not comparacoes or "VOLTOU" not in comparacoes[0]:
            problemas.append("o caso positivo do relógio: a 1ª sessão (o índice semeado com a hora no futuro) não achou 'VOLTOU NO TEMPO'")
        problemas += [f"o relógio voltou numa sessão que não devia: {l}" for l in comparacoes[1:] if "VOLTOU" in l]
        salvos = [l for l in linhas if l.startswith("BANCADA SALVAR")]
        if sum(1 for l in salvos if " OK " in l) < 10:
            problemas.append(f"esperava 10 'SALVAR ... OK' (cartão e pendrive nas 5 sessões); veio: {salvos}")
        if not any("numero=4 completa" in l for l in linhas):
            problemas.append("esperava a sessão 4 (Geral + deriva) completa")
        if not any("numero=5 completa" in l for l in linhas):
            problemas.append("esperava a sessão 5 (a varredura completa do disco) completa")
        # a revisão de 14/11: a leitura no IOP tem de ter lido certo (erro 0 e a mesma assinatura da 1ª passada) em todas as zonas
        iop_zonas = [l for l in linhas if l.startswith("BANCADA LEITORIOP zona=")]
        problemas += [f"a leitura no IOP não saiu certa: {l}" for l in iop_zonas if "erro=0" not in l or "assinatura igual" not in l]
        # o que o emulador não prova (a revisão de 14/11): fica dito no resumo do gate, e não escondido no PASS
        nao_provadas = [l.split(" ", 2)[1] + ": " + l.split(" ", 2)[2] for l in linhas
                        if l.startswith(("BANCADA BANDEJA", "BANCADA PORTASUSB", "BANCADA INFRAVERMELHO", "BANCADA DVDCAMADAS", "BANCADA REDE"))
                        and any(k in l for k in ("pulad", "nao se aplica", "nao medid"))]
        if nao_provadas:
            det.append("NÃO PROVADAS no emulador (ficam para o console, DT-466): " + "; ".join(sorted(set(nao_provadas))))
        # DT-469: o setor estragado de propósito achado pelo leitor (nas zonas) e pela varredura (uma vez só)
        padrao_leitor = [re.search(r"BANCADA PADRAO leitor: (\d+) leituras .*?, (\d+) errada", l) for l in linhas]
        padrao_leitor = [m_ for m_ in padrao_leitor if m_]
        if not padrao_leitor or not all(int(m_.group(1)) > 0 and int(m_.group(2)) > 0 for m_ in padrao_leitor):
            problemas.append(f"o leitor não achou o setor estragado do disco de teste em todas as sessões: {[m_.group(0) for m_ in padrao_leitor]}")
        varr = [re.search(r"BANCADA PADRAO varredura: (\d+) setores .*?, (\d+) errado", l) for l in linhas]
        varr = [m_ for m_ in varr if m_]
        if not varr or varr[-1].group(2) != "1" or int(varr[-1].group(1)) < 5000:
            problemas.append(f"a varredura não conferiu o disco de teste inteiro com exatamente 1 setor errado: {[m_.group(0) for m_ in varr]}")
        if not any(l.startswith(f"BANCADA PADRAO setor {alvo_estragado} ") for l in linhas):
            problemas.append(f"o registro não aponta o setor {alvo_estragado} (o estragado de propósito)")
        # BC16: o 480p sem o X voltou sozinho ao entrelaçado, o 480p com o X ficou e a volta ao entrelaçado foi confirmada
        video = [l for l in linhas if l.startswith("BANCADA VIDEOMODO")]
        if not any(l.startswith("BANCADA VIDEOMODO voltou sozinho") and "i " in l for l in video) or not any(l.startswith("BANCADA VIDEOMODO confirmado") and ("480i" in l or "576i" in l) for l in video):
            problemas.append(f"a troca do vídeo (L2 + R2) não voltou ao entrelaçado sozinha ou não confirmou a volta: {video}")
        problemas += [f"o pendrive do gate voltou dado diferente: {l}" for l in linhas if l.startswith("BANCADA VELOCIDADE") and " 0 bloco(s)" not in l]
        # a varredura leu a ISO inteira sem setor ilegível (no emulador não pode haver)
        for l in linhas:
            mv = re.search(r"BANCADA VARREDURA \w+ (\d+) de (\d+) setores .*?; (\d+) ilegivel", l)
            if mv and (mv.group(1) != mv.group(2) or mv.group(3) != "0"):
                problemas.append(f"a varredura não leu o disco inteiro ou achou setor ilegível no emulador: {l}")
        if not any("numero=1 completa" in l for l in linhas) or not any("numero=2 completa" in l for l in linhas) or not any("numero=3 parcial" in l for l in linhas):
            problemas.append("esperava a sessão 1 (Rápido) e a 2 (Checkup geral) completas e a 3 parcial (cancelada pelo SELECT)")
        leitor = [l for l in linhas if l.startswith("BANCADA LEITOR")]
        if iso.exists() and not any("passada=3" in l for l in leitor):
            problemas.append("no Checkup geral, esperava a 3ª passada do leitor (a mediana)")
        if iso.exists() and not any("dupla leitura" in l for l in leitor) and not any("MODOJOGO" in l for l in linhas):
            problemas.append("com a ISO no leitor, esperava a dupla leitura com CRC")
        # o pendrive: só OPL/BANCADA/ mudou
        depois = _hash_arvore(host)
        fora = [k for k in set(antes) | set(depois) if not k.startswith("OPL/BANCADA/") and antes.get(k) != depois.get(k)]
        if fora:
            problemas.append("arquivo fora de OPL/BANCADA/ criado ou mudado: " + ", ".join(sorted(fora)[:8]))
        banc = host / "OPL" / "BANCADA"
        indice = (banc / "INDICE.CSV").read_text(encoding="utf-8", errors="replace") if (banc / "INDICE.CSV").exists() else ""
        consoles = sorted((banc / "CONSOLES").iterdir()) if (banc / "CONSOLES").is_dir() else []
        if not indice or not consoles:
            problemas.append("o pendrive não tem OPL/BANCADA/INDICE.CSV ou CONSOLES/")
        else:
            c = consoles[0]
            for arq in ("FICHA.TXT", "COMPARATIVO.TXT", "SESSAO_0001/RELATORIO.HTML", "SESSAO_0001/RELATORIO.TXT", "SESSAO_0001/LAUDO.TXT", "SESSAO_0001/LEITOR.CSV",
                        "SESSAO_0001/MEDIDAS.CSV", "SESSAO_0002/RELATORIO.TXT", "SESSAO_0003/LAUDO.TXT", "SESSAO_0005/VARREDURA.CSV"):
                if not (c / arq).exists():
                    problemas.append(f"falta OPL/BANCADA/CONSOLES/{c.name}/{arq}")
            comp = (c / "COMPARATIVO.TXT").read_text(encoding="utf-8", errors="replace") if (c / "COMPARATIVO.TXT").exists() else ""
            # a última sessão do roteiro é a 5ª (a varredura do disco, BC10)
            if "sessão 5" not in comp or "contra a 1ª" not in comp:
                problemas.append("o COMPARATIVO.TXT da 5ª sessão não compara com a 1ª")
            if f"{c.name};" not in indice or ";5;" not in indice:
                problemas.append("o INDICE.CSV não tem o console com 5 sessões")
            for arq in ("NVM_BACKUP.BIN", "NVM_BACKUP.TXT", "SESSAO_0004/RELATORIO.TXT"):
                if not (c / arq).exists():
                    problemas.append(f"falta OPL/BANCADA/CONSOLES/{c.name}/{arq}")
            if (c / "NVM_BACKUP.BIN").exists() and (c / "NVM_BACKUP.BIN").stat().st_size != 1024:
                problemas.append(f"o NVM_BACKUP.BIN tem {(c / 'NVM_BACKUP.BIN').stat().st_size} bytes (esperado 1024)")
            for arq in ("REFERENCIAS.CSV", "DURACOES.CSV"):
                if not (banc / arq).exists():
                    problemas.append(f"falta OPL/BANCADA/{arq}")
            deriva = (c / "SESSAO_0004" / "RELATORIO.TXT").read_text(encoding="utf-8", errors="replace") if (c / "SESSAO_0004" / "RELATORIO.TXT").exists() else ""
            for trecho in ("ESTABILIDADE SOB CARGA", "Depois da carga (quente)", "Com o mínimo de retentativas", "Contra o console bom de referência"):
                if trecho not in deriva:
                    problemas.append(f"o relatório do Geral + deriva não tem '{trecho}'")
            geral = (c / "SESSAO_0002" / "RELATORIO.TXT").read_text(encoding="utf-8", errors="replace") if (c / "SESSAO_0002" / "RELATORIO.TXT").exists() else ""
            for trecho in ("Memórias das VUs", "VU0 em modo macro", "DEV9", "SIF (os pedidos", "Barras de cor", "Vibração (guiada): vibrou", "mediana"):
                if trecho not in geral:
                    problemas.append(f"o relatório do Checkup geral não tem '{trecho}'")
            ant = banc / "INDICE.CSV.ANT"
            if not ant.is_file() or ant.read_bytes() != (banc / "INDICE.CSV").read_bytes():
                problemas.append("a cópia de segurança INDICE.CSV.ANT não é igual ao INDICE.CSV (a regravação segura)")
            for trecho in ("Mapa da superfície", "RELÓGIOS", "VSync medido"):
                if trecho not in geral:
                    problemas.append(f"o relatório do Checkup geral não tem '{trecho}'")
            for arq in ("SESSAO_0002/MAPA_SUPERFICIE.CSV", "SESSAO_0002/RELOGIOS.CSV", "SESSAO_0002/SINTOMAS.CSV"):
                if not (c / arq).exists():
                    problemas.append(f"falta OPL/BANCADA/CONSOLES/{c.name}/{arq}")
            # o caso positivo do relógio chegou ao relatório e aos sintomas da 1ª sessão
            rel1 = (c / "SESSAO_0001" / "RELATORIO.TXT").read_text(encoding="utf-8", errors="replace") if (c / "SESSAO_0001" / "RELATORIO.TXT").exists() else ""
            sint1 = (c / "SESSAO_0001" / "SINTOMAS.CSV").read_text(encoding="utf-8", errors="replace") if (c / "SESSAO_0001" / "SINTOMAS.CSV").exists() else ""
            if "NÃO GUARDA A HORA" not in rel1 or "relogio_nao_guarda_hora" not in sint1:
                problemas.append("o relógio que voltou no tempo (o índice semeado) não chegou ao RELATORIO.TXT ou ao SINTOMAS.CSV da 1ª sessão")
            # o índice grande (mais de 64 KB) foi regravado inteiro: os 420 consoles de mentira continuam lá
            if indice.count("OUTRO") < 420:
                problemas.append(f"o índice grande perdeu linhas: {indice.count('OUTRO')} de 420 consoles de mentira (a conferência acima de 64 KB, M1)")
            shutil.copytree(banc, saida / "OPL_BANCADA")
            # o analisador do PC sobre o que a bancada gravou (a frota, o mapa da superfície, os pesos)
            r = run([sys.executable, "-I", str(root / "tools" / "bancada" / "analisar.py"), str(saida / "OPL_BANCADA")], cwd=root, timeout=300)
            if r.returncode != 0 or not re.search(r"[1-9]\d* mapa\(s\)", r.stdout) or not (saida / "OPL_BANCADA" / "ANALISE.HTML").exists():
                problemas.append("o analisador do PC não leu o mapa da superfície do Checkup geral: " + " ".join(tail(r.stdout + r.stderr, 4)))
            # sem acento na expressão: a saída do analisador chega com a codificação do console do Windows
            if not re.search(r"[1-9]\d* compara\S* da NVM", r.stdout):
                problemas.append("o analisador do PC não comparou a NVM entre as sessões (BC7, o NVM_BACKUP.BIN em cada SESSAO_nnnn): " + " ".join(tail(r.stdout, 2)))
            else:
                det.append("analisador do PC: " + r.stdout.strip().splitlines()[0])
            # o cartão lido de volta pelo leitor da engine
            r = run([str(cli), "ps2", "cartao", str(cartao), "listar", f"/BANCADA/CONSOLES/{c.name}/SESSAO_0001"], cwd=root, timeout=120)
            if r.returncode != 0 or "LAUDO.TXT" not in r.stdout:
                problemas.append("o cartão não tem /BANCADA/CONSOLES/<ID>/SESSAO_0001/LAUDO.TXT: " + " ".join(tail(r.stdout + r.stderr, 4)))
            r = run([str(cli), "ps2", "cartao", str(cartao), "listar", "/BANCADA"], cwd=root, timeout=120)
            if "icon.sys" not in r.stdout or "INDICE.CSV" not in r.stdout:
                problemas.append("o cartão não tem o icon.sys e o INDICE.CSV em /BANCADA")
            laudo_mc = tmp / "laudo_cartao.txt"
            run([str(cli), "ps2", "cartao", str(cartao), "ler", f"/BANCADA/CONSOLES/{c.name}/SESSAO_0001/LAUDO.TXT", str(laudo_mc)], cwd=root, timeout=120)
            if not laudo_mc.exists() or laudo_mc.read_bytes() != (c / "SESSAO_0001" / "LAUDO.TXT").read_bytes():
                problemas.append("o LAUDO.TXT do cartão não é igual ao do pendrive")
            det.append(f"console {c.name}: pendrive e cartão com as 2 sessões; nada fora de OPL/BANCADA/ mudou ({len(antes)} arquivos do OPL conferidos)")
        # BC5: o boot pela ISO da bancada (sem o -elf: a BIOS lê o SYSTEM.CNF e abre o cdrom0:\BANCADA.ELF). O ELF de console
        # para no menu esperando o técnico: basta a linha do boot dizer que abriu pelo disco
        log_iso = dados / "PCSX2" / "logs" / "bancada_iso.txt"
        p = subprocess.Popen([str(pcsx2), "-datapath", str(dados), "-batch", "-nogui", "-logfile", str(log_iso), "--", str(iso_bancada)], cwd=str(pcsx2.parent))
        boot, fim_iso = [], time.time() + 120
        while time.time() < fim_iso and p.poll() is None and not boot:
            time.sleep(1)
            boot = [l for l in _linhas(log_iso) if l.startswith("BANCADA BOOT")]
        if janela_fundo and p.poll() is None:
            try:
                time.sleep(3)
                janela_fundo.foto(p.pid, fotos / "iso_menu.png")
            except Exception:
                pass
        if p.poll() is None:
            p.kill()
            p.wait(10)
        if not boot or "cdrom0:" not in boot[0]:
            problemas.append(f"a ISO da bancada não deu boot pelo disco no PCSX2 (esperava 'BANCADA BOOT ... aberta por cdrom0:'): {boot[:1]}")
        else:
            det.append(f"boot pela ISO no PCSX2: {boot[0]}")
        det += [f"  {l}" for l in linhas if l.startswith(("BANCADA IDENT", "BANCADA LEITOR", "BANCADA RDRAM", "BANCADA GS", "BANCADA CARTAO", "BANCADA SALVAR", "BANCADA SESSAO", "BANCADA PASTA", "BANCADA MODOJOGO", "BANCADA VU", "BANCADA EXPANSAO", "BANCADA SIF", "BANCADA VIBRACAO", "BANCADA VIDEO", "BANCADA MAPA", "BANCADA RELOGIO", "BANCADA NVM", "BANCADA CARGA", "BANCADA REFERENCIA", "BANCADA SEMRETENTATIVA", "BANCADA LEITORIOP", "BANCADA VIDEOMODO", "BANCADA PADRAO", "BANCADA IOPRAM", "BANCADA SOM", "BANCADA CARTAOTODO", "BANCADA REDE", "BANCADA INFRAVERMELHO", "BANCADA PORTASUSB", "BANCADA DVDCAMADAS", "BANCADA BANDEJA", "BANCADA FERRAMENTAS"))]
        det.append(f"(registro e arquivos em tools/verify/saida/bancada; {time.time() - t_ini:.0f} s; os tempos do leitor são do PCSX2, não de um leitor real)")
        if problemas:
            return Result("bancada", FAIL, f"{len(problemas)} problema(s) na bancada do PS2", problemas + det)
        return Result("bancada", PASS, "BANCADA.ELF no PCSX2: autotestes, o Rápido, o Checkup geral inteiro, um Geral cancelado com o parcial salvo, cartão + OPL/BANCADA conferidos", det)
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
