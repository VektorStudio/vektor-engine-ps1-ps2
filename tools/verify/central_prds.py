"""O gate da Central PRDS (ES16, 19/11/2026): verify.py central.

1. Compila engines/ps2/prds/central três vezes: a de entrega (ENTREGA=1, a que vai na ISO), a de teste (CENTRAL_TESTE=1,
   o roteiro que aperta os botões sozinho) e confere as duas pela trava de memória (ES1, trava_memoria.py).
2. Monta a ISO de entrega pelo ps1cli ps2 iso-elf (com o Game ID aleatório, a regra 27, e um jogo dentro do disco).
3. Sobe o tools/prds/central_pc.py (o lado do PC) com um jogo da engine na pasta de jogos.
4. Roda a Central de teste no PCSX2 com a rede própria da engine (o DEV9 em Sockets/Auto, só na pasta de dados do gate,
   a mesma da constante Ps2Pcsx2.RedeDoGate): a rede, o ping de 10, as medidas, a lista e o jogo do PC aberto pela
   lista, mandando a telemetria. Tira fotos da janela (a regra 20) em tools/verify/saida/central/fotos.
5. Reprova se faltar uma etapa, se uma linha disser FAIL ou se qualquer saída (o registro do PCSX2 e o do PC) trouxer um
   endereço de rede (IP ou MAC): o pedido do usuário.

Rodar sozinho: python tools/verify/central_prds.py [--segundos N]
"""
from __future__ import annotations

import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CENTRAL = ROOT / "engines" / "ps2" / "prds" / "central"
PORTA_GATE = 4760  # a do gate (o controle; a telemetria na 4761), longe da 4750 do console de verdade
SAIDA = ROOT / "tools" / "verify" / "saida" / "central"

ESPERADAS = [
    "CENTRAL INICIO",
    "CENTRAL PRONTA",
    "CENTRAL REDE pilha ligada",
    "CENTRAL REDE link",
    "CENTRAL REDE endereco pronto",
    "CENTRAL REDE OK conectada ao PC",
    "CENTRAL REDE BATIDA OK",
    "CENTRAL TESTE rede conectada",
    "CENTRAL TESTE ping OK 4/4",
    "CENTRAL TESTE monitor visto pelo PC",
    "CENTRAL MEDIDAS",
    "CENTRAL TESTE medidas OK",
    "PRDS:MC slot=1",  # PRDS11: o adaptador do Memory Card (só leitura)
    "CENTRAL TESTE lista",
    "CENTRAL ARQUIVO",
    "CENTRAL ABRIR",
]

_IP = re.compile(r"\b\d{1,3}(?:\.\d{1,3}){3}\b")
_MAC = re.compile(r"\b[0-9A-Fa-f]{2}(?:[:-][0-9A-Fa-f]{2}){5}\b")


def _tem_endereco(s: str) -> bool:
    # o ROMVER e as versões não têm 4 números com pontos; um IP e um MAC, sim
    return bool(_IP.search(s) or _MAC.search(s))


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


# a rede do gate: a mesma da constante Ps2Pcsx2.RedeDoGate (src/Ps1Engine.Core/Ps2/Ps2Pcsx2.cs), sem IP escrito
REDE_DO_GATE = """
[DEV9/Eth]
EthEnable = true
EthApi = Sockets
EthDevice = Auto
InterceptDHCP = true
AutoMask = true
AutoGateway = true
ModeDNS1 = Auto
ModeDNS2 = Auto

[DEV9/Eth/Hosts]
Count = 0
"""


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

[MemoryCards]
Slot1_Enable = false
Slot2_Enable = false
{REDE_DO_GATE}""", encoding="utf-8")


def _linhas(log: Path) -> list[str]:
    if not log.exists():
        return []
    out = []
    for l in log.read_text(encoding="utf-8", errors="replace").splitlines():
        i = l.find("PS2ENGINE:")
        if i >= 0:
            out.append(l[i + len("PS2ENGINE:"):].rstrip())
    return out


def _env_ps2(curto, find_make):
    dev = ROOT / "tools" / "ps2" / "ps2dev" / "ps2dev"
    # numa worktree o ps2dev fica no checkout principal (28/11): PS1ENGINE_PS2DEV aponta para ele, só para ler
    if not dev.is_dir() and os.environ.get("PS1ENGINE_PS2DEV"):
        dev = Path(os.environ["PS1ENGINE_PS2DEV"])
    make = find_make()
    if not (dev / "ee" / "bin" / "mips64r5900el-ps2-elf-gcc.exe").exists() or not make:
        return None, None
    d = curto(dev)
    env = dict(os.environ)
    env.update(PS2DEV=d, PS2SDK=d + "/ps2sdk", GSKIT=d + "/gsKit")
    env["PATH"] = os.pathsep.join([str(dev / "bin"), str(dev / "ee" / "bin"), str(dev / "iop" / "bin"), str(Path(make).parent), env.get("PATH", "")])
    return env, make


def _ip_do_pc() -> str | None:
    import socket
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    try:
        s.connect(("192.0.2.1", 9))
        return s.getsockname()[0]
    except OSError:
        return None
    finally:
        s.close()


SERIAIS = ROOT / "src" / "Ps1Engine.Core" / "Ps2" / "Ps2SeriaisOficiais.txt"


def seriais_oficiais() -> set[str]:
    """GID1: os seriais oficiais do PS2 no formato do SYSTEM.CNF (tools/ps2_seriais.py refaz a lista)."""
    return {l.strip() for l in SERIAIS.read_text(encoding="utf-8").splitlines() if l.strip() and not l.startswith("#")}


def game_id(numero=None, oficiais: set[str] | None = None) -> str:
    """O Game ID da regra 27 (H + 3 letras, _, 3 dígitos, ponto, 2 dígitos), sorteado a cada ISO: HCEN de "Central".
    GID2: o que cair num serial oficial é sorteado de novo (numero e oficiais trocam o gerador e a lista nos testes)."""
    import random
    numero = numero or (lambda: random.SystemRandom().randint(10000, 99999))
    oficiais = seriais_oficiais() if oficiais is None else oficiais
    for _ in range(1000):
        n = numero()
        gid = f"HCEN_{n // 100:03d}.{n % 100:02d}"
        if gid not in oficiais:
            return gid
    raise RuntimeError("o sorteio do Game ID caiu 1000 vezes num serial oficial")


def _jogo_de_teste(env, make, run, tail, tmp: Path) -> tuple[Path | None, list[str]]:
    """O jogo da engine oferecido pelo PC no gate: o modelo3d (os assets dentro do ELF) na versão de entrega (sem os
    autotestes que desenham na tela), com o relatório (a telemetria PRDS) e com a rede (para mandar a telemetria ao PC)."""
    copia = tmp / "modelo3d"
    shutil.copytree(ROOT / "engines" / "ps2" / "modelo3d", copia, ignore=shutil.ignore_patterns("build"))
    r = run([make, "ENTREGA=sim", "RELATORIO=sim", "REDE=sim"], cwd=copia, env=env, timeout=1200)
    elf = copia / "build" / "jogo.elf"
    if r.returncode != 0 or not elf.is_file():
        return None, tail(r.stdout + r.stderr, 20)
    return elf, []


def compilar(env, make, run, tail, pasta: Path, extra: list[str]) -> tuple[Path | None, list[str]]:
    r = run([make, "clean"], cwd=pasta, env=env, timeout=120)
    r = run([make] + extra, cwd=pasta, env=env, timeout=900)
    elf = pasta / "build" / "CENTRAL.ELF"
    if r.returncode != 0 or not elf.is_file():
        return None, tail(r.stdout + r.stderr, 25)
    return elf, []


def rodar(segundos: int, run, tail, curto, find_make, cli: Path, fotos: bool = True) -> tuple[list[str], list[str], dict]:
    """Devolve (problemas, detalhes, info)."""
    det: list[str] = []
    info: dict = {}
    env, make = _env_ps2(curto, find_make)
    if not env:
        return ["SKIP sem o ps2dev ou sem o make"], det, info
    SAIDA.mkdir(parents=True, exist_ok=True)
    tmp = Path(tempfile.mkdtemp(prefix="central_"))
    try:
        # a cópia da pasta da Central (o build não suja a pasta do repositório)
        copia = tmp / "central"
        shutil.copytree(CENTRAL, copia, ignore=shutil.ignore_patterns("build"))
        shutil.copytree(CENTRAL.parent / "include", tmp / "include")  # o protocolo v1 (PRDS5: o -I../include)

        # 1. a de entrega e a de teste, cada uma pela trava de memória
        sys.path.insert(0, str(ROOT / "tools" / "verify"))
        import trava_memoria
        elf_entrega, e = compilar(env, make, run, tail, copia, ["ENTREGA=1"])
        if not elf_entrega:
            return ["a Central de entrega não compilou"] + e, det, info
        entrega = tmp / "CENTRAL_ENTREGA.ELF"
        shutil.copy2(elf_entrega, entrega)
        elf_teste, e = compilar(env, make, run, tail, copia, ["CENTRAL_TESTE=1"])
        if not elf_teste:
            return ["a Central de teste não compilou"] + e, det, info
        for nome, elf in (("entrega", entrega), ("teste", elf_teste)):
            fim, _origem = trava_memoria.ler_fim(elf.read_bytes())
            ok, msg = trava_memoria.conferir("ps2", fim)
            det.append(f"trava de memória ({nome}): {msg}")
            if not ok:
                return [f"a Central de {nome} não passa na trava de memória: {msg}"], det, info
        det.append(f"ELF de entrega {entrega.stat().st_size // 1024} KB; de teste {elf_teste.stat().st_size // 1024} KB")

        # 2. o jogo de teste e a ISO de entrega (com o jogo dentro do disco e o JOGOS.TXT)
        jogo, e = _jogo_de_teste(env, make, run, tail, tmp)
        if not jogo:
            return ["o jogo de teste da engine (ENTREGA, RELATORIO e REDE) não compilou"] + e, det, info
        det.append(f"jogo de teste: o modelo3d de entrega com o relatório e a rede, {jogo.stat().st_size // 1024} KB")
        iso = SAIDA / "CENTRAL_PRDS.iso"
        args_iso = [str(cli), "ps2", "iso-elf", str(entrega), str(iso), "--volume", "CENTRALPRDS", "--nome", game_id()]
        if jogo:
            jt = tmp / "JOGOS.TXT"
            jt.write_text(f"MEUJOGO.ELF {jogo.stat().st_size}\n", encoding="ascii")
            args_iso += ["--arquivo", f"JOGOS.TXT={jt}", "--arquivo", f"JOGOS/MEUJOGO.ELF={jogo}"]
        r = run(args_iso, cwd=ROOT, timeout=300)
        if r.returncode != 0 or not iso.is_file():
            return ["a ISO da Central não foi gravada"] + tail(r.stdout + r.stderr, 10), det, info
        import ps2 as ps2_gate
        disco = ps2_gate._ler_iso(iso)
        cnf = disco.get("SYSTEM.CNF", b"").decode("ascii", errors="replace")
        m = re.search(r"BOOT2\s*=\s*cdrom0:\\([A-Z]{4}_\d{3}\.\d{2});1", cnf)
        if not m or disco.get(m.group(1)) != entrega.read_bytes():
            return ["a ISO relida não tem o SYSTEM.CNF com o Game ID (regra 27) ou o ELF de entrega"] + [cnf] + sorted(disco), det, info
        info["game_id"] = m.group(1)
        det.append(f"ISO: {iso.relative_to(ROOT)} ({iso.stat().st_size // 1024} KB), Game ID {m.group(1)}, "
                   f"{'com o MEUJOGO.ELF dentro' if jogo else 'sem jogo dentro (o MeuJogoPS2 não está compilado)'}")

        pcsx2, bios = _pcsx2(), _bios()
        if not pcsx2.exists() or not bios:
            return ["SKIP compilou; sem o PCSX2 ou sem a BIOS para rodar"], det, info
        ip = _ip_do_pc()
        if not ip:
            return ["SKIP sem placa de rede no PC: a rodada da rede não roda"], det, info
        if not jogo:
            return ["SKIP sem o projects_ps2/MeuJogoPS2/build/jogo.elf para a Central abrir pela rede"], det, info

        # 3. o pendrive falso no host: (a pasta do ELF) com o PRDS.CFG, e a pasta de jogos do PC
        host = tmp / "host"
        host.mkdir()
        shutil.copy2(elf_teste, host / "CENTRAL.ELF")
        # o gate usa as portas 4760/4761, e não as 4750/4751 do uso de verdade: a Central de um console ligado procura o PC
        # na 4750 e se misturava com a do PCSX2 (20/11)
        (host / "PRDS.CFG").write_text(f"dhcp=1\nservidor={ip}\nporta={PORTA_GATE}\n", encoding="ascii")
        pasta_jogos = tmp / "jogos"
        pasta_jogos.mkdir()
        shutil.copy2(jogo, pasta_jogos / "MEUJOGO.ELF")
        # as portas do gate têm de estar livres (outra rodada do gate ao mesmo tempo misturaria as duas no registro)
        import socket
        for porta, tipo in ((PORTA_GATE, socket.SOCK_STREAM), (PORTA_GATE + 1, socket.SOCK_DGRAM)):
            s = socket.socket(socket.AF_INET, tipo)
            try:
                s.bind(("0.0.0.0", porta))
            except OSError:
                return [f"SKIP a porta {porta} está em uso (um central_pc.py aberto? o teste no console?): o gate não roda junto"], det, info
            finally:
                s.close()
        reg_pc = SAIDA / "registro_pc.log"
        reg_pc.unlink(missing_ok=True)
        for antigo in SAIDA.glob("monitor_*.png"):
            antigo.unlink(missing_ok=True)
        srv = subprocess.Popen([sys.executable, "-I", str(ROOT / "tools" / "prds" / "central_pc.py"), "--jogos", str(pasta_jogos),
                                "--registro", str(reg_pc), "--segundos", str(segundos + 60), "--quieto", "--porta", str(PORTA_GATE), "--derrubar-uma", "--ler-teste"],
                               stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace")

        # 4. o PCSX2 com a rede do gate
        # a pasta de dados do PCSX2 é desta rodada (a pasta fixa tools/ps2/pcsx2_central fazia duas rodadas ao mesmo tempo
        # brigarem pelo cartão: "Falha ao ler o cartão de memória", 20/11); os cartões ficam desligados (a Central não usa)
        dados = tmp / "pcsx2_dados"
        _ini(dados, bios)
        log = dados / "PCSX2" / "logs" / "central_console.txt"
        log.parent.mkdir(parents=True, exist_ok=True)
        p = subprocess.Popen([str(pcsx2), "-datapath", str(dados), "-batch", "-nogui", "-fastboot", "-logfile", str(log),
                              "-elf", str(host / "CENTRAL.ELF")], cwd=str(pcsx2.parent))
        dir_fotos = SAIDA / "fotos"
        shutil.rmtree(dir_fotos, ignore_errors=True)
        dir_fotos.mkdir(parents=True)
        try:
            import janela_fundo
        except ImportError:
            janela_fundo = None
        inicio = time.time()
        prazo = inicio + segundos
        prox_foto, n_foto, abriu_em = inicio + 3.0, 0, None
        linhas: list[str] = []
        while time.time() < prazo and p.poll() is None:
            time.sleep(0.5)
            linhas = _linhas(log)
            if fotos and janela_fundo and time.time() >= prox_foto and n_foto < 60:
                try:
                    if janela_fundo.foto(p.pid, dir_fotos / f"central_{n_foto:02d}_{int(time.time() - inicio):03d}s.png"):
                        n_foto += 1
                except Exception:  # a foto é só para olhar: nunca derruba o gate
                    pass
                prox_foto = time.time() + 2.0
            if abriu_em is None and any(l.startswith("CENTRAL ABRIR") for l in linhas):
                abriu_em = time.time()
            # depois de abrir: espera o jogo mandar a telemetria (ou 40 s)
            if abriu_em and (time.time() - abriu_em > 60 or (reg_pc.exists() and reg_pc.read_text(encoding="utf-8", errors="replace").count("PRDS:POS") >= 30)):
                time.sleep(2)
                break
        if p.poll() is None:
            p.kill()
            p.wait(10)
        srv.terminate()
        try:
            srv.wait(10)
        except subprocess.TimeoutExpired:
            srv.kill()
        linhas = _linhas(log)
        (SAIDA / "registro.txt").write_text("\n".join(linhas) + "\n", encoding="utf-8")
        texto_pc = reg_pc.read_text(encoding="utf-8", errors="replace") if reg_pc.exists() else ""
        info.update(fotos=n_foto, linhas=linhas, registro_pc=texto_pc.splitlines())

        problemas = [f"falta a linha '{e}'" for e in ESPERADAS if not any(l.startswith(e) for l in linhas)]
        problemas += [l for l in linhas if l.startswith("CENTRAL") and " FAIL" in l]
        # o pedido do usuário: nenhum endereço em nada que sai. A Central e o PC: nenhum IP ou MAC. Todo o registro (o
        # jogo também): nunca o endereço de verdade do PC
        todo = log.read_text(encoding="utf-8", errors="replace") if log.exists() else ""
        # o registro inteiro do PCSX2 (as linhas do jogo sem o PS2ENGINE:, como as PRDS:REDE), com os endereços tirados
        (SAIDA / "console_completo.txt").write_text(_MAC.sub("<mac>", _IP.sub("<ip>", todo)), encoding="utf-8")
        sujos = [l for l in linhas if l.startswith(("CENTRAL", "PRDS:")) and _tem_endereco(l)]
        sujos += [l for l in texto_pc.splitlines() if _tem_endereco(l)]
        sujos += [l for l in todo.splitlines() if ip in l]
        if sujos:
            problemas.append(f"{len(sujos)} linha(s) com um endereço de rede (IP/MAC) na saída: o pedido do usuário proíbe")
        if "PRDS:INICIO origem=host" not in texto_pc:
            problemas.append("o PC não recebeu a linha PRDS:INICIO (o começo da Central: o PRDS.CFG, o pendrive, os jogos)")
        # PRDS3 (28/11): a batida e a volta: o PC derruba a 1ª conexão depois da 1ª batida e a Central conecta de novo
        if "PC:DERRUBADA" not in texto_pc or not any(l.startswith("CENTRAL REDE OK conectada ao PC") and "volta 1)" in l for l in linhas):
            problemas.append("a volta depois de cair (PRDS3): o PC derrubou a conexão e a Central não conectou de novo (a linha 'volta 1')")
        else:
            det.append("a batida e a volta (PRDS3): o PC derrubou a 1ª conexão depois da 1ª batida e a Central conectou de novo")
        # PRDS5 (28/11): as capacidades no OLA, as linhas nos quadros v1 sem erro e o IOP conferido
        if "PC:CAPS em comum 75" not in texto_pc:
            problemas.append("o núcleo (PRDS5): a Central e o PC não combinaram as capacidades (PC:CAPS em comum 75)")
        # PRDS9 (28/11): a leitura da memória (só leitura): a permitida chega com o CRC certo, a fora da RAM é recusada
        if "PC:MEM 00100000 64 bytes, o CRC conferido" not in texto_pc or "PC:MEM recusada pela Central: 00000000 16" not in texto_pc:
            problemas.append("a leitura da memória (PRDS9): a leitura de 64 bytes em 0x00100000 com o CRC certo e a recusa em 0x00000000 não chegaram")
        else:
            det.append("a memória (PRDS9): 64 bytes lidos em 0x00100000 com o CRC conferido; o pedido em 0x00000000 recusado")
        # PRDS12 (28/11): a captura medida no PC (os quadros e os KB por segundo de cada tamanho)
        m_cap = re.findall(r"PC:CAPTURA tamanho=(\d+x\d+) quadros=(\d+) por_segundo=([\d.]+) kb_por_segundo=([\d.]+)", texto_pc)
        if not m_cap:
            problemas.append("a captura (PRDS12): a linha PC:CAPTURA não saiu")
        else:
            det.append("a captura (PRDS12): " + "; ".join(f"{t_} {n} quadros, {q} por s, {k} KB/s" for t_, n, q, k in m_cap))
        m_q = re.findall(r"PC:QUADROS canal=telemetria recebidos=(\d+) perdidos=(\d+) repetidos=(\d+) fora_de_ordem=(\d+) erros=(\d+)", texto_pc)
        if not m_q or any(int(x[4]) for x in m_q) or sum(int(x[0]) for x in m_q) < 10:
            problemas.append(f"o núcleo (PRDS5): as linhas nos quadros v1 não chegaram certas ({m_q})")
        else:
            det.append(f"o núcleo (PRDS5): {sum(int(x[0]) for x in m_q)} quadro(s) v1 da telemetria, {sum(int(x[1]) for x in m_q)} perdido(s), 0 erro")
        m_iop = re.search(r"PRDS:IOP modulos=(\d+) rede=ok custo_ms=([\d.]+)", texto_pc)
        if not m_iop:
            problemas.append("o núcleo (PRDS5): a linha PRDS:IOP com a rede ok não chegou (a conferência do IOP)")
        else:
            det.append(f"o IOP (PRDS5): {m_iop.group(1)} módulos, os da rede no lugar, a conferência em {m_iop.group(2)} ms")
        # PRDS8 (28/11): o IOP, o SIF, o GS e a SPU2 (esta, indisponível de propósito: a Central não carrega o som)
        faltam_hw = [n for n in ("iop_maior_bloco", "sif_rpc_us", "gs_revisao", "spu2") if f"PRDS:HW {n} " not in texto_pc]
        if faltam_hw:
            problemas.append(f"o monitor do hardware (PRDS8): faltam as medidas {', '.join(faltam_hw)}")
        else:
            m8 = {k: re.search(rf"PRDS:HW {k} (\S+)", texto_pc).group(1) for k in ("iop_maior_bloco", "sif_rpc_us", "gs_revisao")}
            det.append(f"o hardware (PRDS8): o IOP com {int(m8['iop_maior_bloco']) // 1024} KB livres num bloco, a chamada pelo SIF em "
                       f"{m8['sif_rpc_us']} µs, o GS revisão {m8['gs_revisao']}, a SPU2 indisponível (sem o módulo de som)")
        if "PRDS:HW" not in texto_pc:
            problemas.append("o PC não recebeu as linhas PRDS:HW das medidas")
        if "PC:INFO MEUJOGO.ELF" not in texto_pc:
            problemas.append("o PC não mandou o MEUJOGO.ELF")
        # o arquivo em blocos (20/11): todos certos no PCSX2 (no console, a linha diz quantos vieram errados)
        m_arq = re.search(r"PRDS:ARQUIVO bytes=(\d+) blocos=(\d+) errados=(\d+) refeitos=(\d+) segundos=([\d.]+) crc_total=(\w+)", texto_pc)
        if not m_arq or m_arq.group(6) != "ok":
            problemas.append("o arquivo em blocos não chegou certo (a linha PRDS:ARQUIVO)")
        # 20/11: o jogo do PC vai para a memória alta e abre pelo salto próprio (sem o elf-loader e sem o pendrive)
        if "PRDS:ABRIR de=pc" not in texto_pc or "carregador=alto" not in texto_pc:
            problemas.append("o jogo do PC não foi aberto pelo carregador da memória alta (a linha PRDS:ABRIR de=pc ... carregador=alto)")
        else:
            det.append(f"o jogo em blocos: {m_arq.group(2)} blocos de 32 KB, {m_arq.group(3)} errado(s), em {m_arq.group(5)} s")
        # ES17: o ping preciso chega ao PC com a média e o desvio
        m_ping = re.search(r"PRDS:PING enviados=(\d+) recebidos=(\d+) min_ms=([\d.]+) med_ms=([\d.]+) max_ms=([\d.]+) desvio_ms=([\d.]+)", texto_pc)
        if not m_ping:
            problemas.append("o PC não recebeu a linha PRDS:PING (o ping preciso, ES17)")
        else:
            info["ping"] = m_ping.groups()
            det.append(f"ping (ES17): {m_ping.group(2)}/{m_ping.group(1)}, mínimo {m_ping.group(3)} ms, médio {m_ping.group(4)} ms, "
                       f"máximo {m_ping.group(5)} ms, desvio {m_ping.group(6)} ms (o PCSX2, não o console)")
        # ES18: o monitor: os quadros da tela chegaram e o último não é uma cor só
        n_mon = max((int(x) for x in re.findall(r"PC:MONITOR (\d+) quadro", texto_pc)), default=0)
        # ES18 B: o modo alta (320x224) chegou também
        if "(320x224)" not in texto_pc:
            problemas.append("o monitor (ES18 B): nenhum quadro do modo alta (320x224) chegou ao PC")
        if "(160x112)" not in texto_pc:
            problemas.append("o monitor (ES18): nenhum quadro do modo normal (160x112) chegou ao PC")
        png = SAIDA / "monitor_ultimo.png"
        # (o PC anota no registro o 1º quadro, cada 25 e cada troca de tamanho: com 4 s no modo alta, a 2,5 por segundo,
        # o número anotado fica entre 15 e 24; desde o PRDS3, 28/11, a volta da rede derrubada pelo gate custa uns 2 s do modo
        # normal antes da troca: 10 ou mais)
        if n_mon < 10 or not png.is_file():
            problemas.append(f"o monitor (ES18): {n_mon} quadro(s) da tela chegaram ao PC (esperava 10 ou mais) e o PNG {'existe' if png.is_file() else 'não existe'}")
        else:
            try:
                from PIL import Image
                cores = len(set(Image.open(png).convert("RGB").getdata()))
            except Exception:
                cores = -1
            if 0 <= cores < 8:
                problemas.append(f"o monitor (ES18): o último quadro tem só {cores} cor(es): a tela pequena saiu vazia")
            m_c = re.findall(r"monitor_ms=([\d.]+) monitor_pior_ms=([\d.]+)", texto_pc)
            det.append(f"monitor (ES18): {n_mon}+ quadros no PC (o normal 160x112 e o alta 320x224), {cores} cores no último; custo por captura "
                       f"{m_c[-1][0] if m_c else '?'} ms (pior {m_c[-1][1] if m_c else '?'} ms); o PNG em {png.relative_to(ROOT)}")
            info["monitor_png"] = str(png)
        # a interpretação no PC: o tools/prds/telemetria.py lê o registro e escreve a análise (a Central, o hardware, o ping
        # e o caminho do jogo por sala)
        analise = SAIDA / "analise"
        r_an = run([sys.executable, "-I", str(ROOT / "tools" / "prds" / "telemetria.py"), str(reg_pc), "--saida", str(analise)], cwd=ROOT, timeout=120)
        rel = (analise / "relatorio.txt").read_text(encoding="utf-8", errors="replace") if (analise / "relatorio.txt").is_file() else ""
        faltam_an = [t for t in ("A CENTRAL PRDS", "O hardware", "O PING", "POR SALA") if t not in rel]
        if r_an.returncode != 0 or faltam_an:
            problemas.append(f"a análise do telemetria.py não saiu inteira (faltou: {', '.join(faltam_an) or 'o relatório'})")
        else:
            det.append(f"interpretação: o telemetria.py leu o registro do PC (a Central, o hardware, o ping e o jogo por sala) em "
                       f"{(analise / 'relatorio.txt').relative_to(ROOT)}")
        n_pos = texto_pc.count("PRDS:POS")
        info["pos_pela_rede"] = n_pos
        if n_pos < 10:
            problemas.append(f"o jogo aberto pela Central mandou {n_pos} linha(s) PRDS:POS ao PC pela rede (esperava 10 ou mais)")
        det.append(f"{len(linhas)} linhas do console; {len(texto_pc.splitlines())} no registro do PC; {n_foto} fotos em {dir_fotos.relative_to(ROOT)}")

        # 5. a segunda rodada: o boot pela própria ISO (a Central de teste no lugar da de entrega, sem o PRDS.CFG e sem o
        # host:), como o OPL abre no console; o roteiro abre o jogo de dentro do disco
        iso_gate = tmp / "CENTRAL_GATE.iso"
        r = run([str(cli), "ps2", "iso-elf", str(elf_teste), str(iso_gate), "--volume", "CENTRALPRDS", "--nome", game_id(),
                 "--arquivo", f"JOGOS.TXT={tmp / 'JOGOS.TXT'}", "--arquivo", f"JOGOS/MEUJOGO.ELF={jogo}"], cwd=ROOT, timeout=300)
        if r.returncode != 0 or not iso_gate.is_file():
            problemas.append("a ISO do gate (a Central de teste com o jogo dentro) não foi gravada")
            return problemas, det, info
        log2 = dados / "PCSX2" / "logs" / "central_disco.txt"
        p = subprocess.Popen([str(pcsx2), "-datapath", str(dados), "-batch", "-nogui", "-fastboot", "-logfile", str(log2), "--", str(iso_gate)],
                             cwd=str(pcsx2.parent))
        inicio, abriu_em, n2 = time.time(), None, 0
        linhas2: list[str] = []
        while time.time() < inicio + 150 and p.poll() is None:
            time.sleep(0.5)
            linhas2 = _linhas(log2)
            if fotos and janela_fundo and n2 < 12 and int(time.time() - inicio) % 4 == 0:
                try:
                    if janela_fundo.foto(p.pid, dir_fotos / f"disco_{n2:02d}_{int(time.time() - inicio):03d}s.png"):
                        n2 += 1
                except Exception:
                    pass
            if abriu_em is None and any(l.startswith("CENTRAL ABRIR cdrom0") for l in linhas2):
                abriu_em = time.time()
            # o jogo volta sozinho no quadro 600 (o PRDS_VOLTA do roteiro): espera a Central de novo no menu
            if any(l.startswith("CENTRAL TESTE volta OK") for l in linhas2):
                time.sleep(3)
                break
            if abriu_em and time.time() - abriu_em > 70:
                break
        if p.poll() is None:
            p.kill()
            p.wait(10)
        linhas2 = _linhas(log2)
        (SAIDA / "registro_disco.txt").write_text("\n".join(linhas2) + "\n", encoding="utf-8")
        info["linhas_disco"] = linhas2
        for e in ("CENTRAL INICIO", "CENTRAL JOGOS 1 jogo(s) dentro do disco", "CENTRAL DISCO lido antes de zerar o IOP: 1 jogo(s)",
                  "CENTRAL TESTE sem o PC", "CENTRAL ABRIR cdrom0",
                  "CENTRALVOLTA aberto pela Central PRDS", "CENTRALVOLTA voltando a Central", "CENTRAL TESTE volta OK"):
            if not any(l.startswith(e) for l in linhas2):
                problemas.append(f"(boot pela ISO) falta a linha '{e}'")
        if not any(l.startswith("CENTRAL ABRIR") and "pelo salto alto" in l for l in linhas2):
            problemas.append("(boot pela ISO) o jogo do disco não abriu pelo carregador da memória alta")
        k = next((i for i, l in enumerate(linhas2) if l.startswith("CENTRAL ABRIR")), None)
        if k is None or not any(l.startswith("INIT_GS_OK") for l in linhas2[k:]):
            problemas.append("(boot pela ISO) o jogo de dentro do disco não chegou ao INIT_GS_OK depois da Central")
        problemas += [f"(boot pela ISO) {l}" for l in linhas2 if l.startswith("CENTRAL") and " FAIL" in l]
        problemas += [f"(boot pela ISO) endereço na saída: {_IP.sub('<ip>', l)}" for l in linhas2 if l.startswith(("CENTRAL", "PRDS:")) and _tem_endereco(l)]
        det.append(f"boot pela ISO: {len(linhas2)} linhas, o jogo do disco {'aberto' if abriu_em else 'NÃO aberto'}")
        return problemas, det, info
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def run_central_check(a, Result, PASS, FAIL, SKIP, root: Path, run, tail, find_make, curto) -> "Result":
    cli = root / "tools" / "bin" / "ps1cli.exe"
    # o --seconds do verify.py tem o padrão 25 (o do gate emulator): a Central precisa de pelo menos 240 s (a rede, o
    # ping, as medidas, a lista, o jogo trazido pelo cabo e a telemetria dele)
    problemas, det, info = rodar(max(int(getattr(a, "seconds", 0) or 0), 240), run, tail, curto, find_make, cli)
    if problemas and problemas[0].startswith("SKIP"):
        return Result("central", SKIP, problemas[0][5:] + " (SKIP não aprova)", det)
    if problemas:
        return Result("central", FAIL, f"{len(problemas)} problema(s) na Central PRDS", problemas + det + [f"  {l}" for l in info.get("linhas", [])[-25:]])
    return Result("central", PASS, f"a Central PRDS no PCSX2 com a rede: ping, medidas, lista e o jogo do PC aberto (Game ID {info.get('game_id')})", det)


if __name__ == "__main__":
    import argparse
    sys.path.insert(0, str(ROOT / "tools" / "verify"))
    import verify as v
    import ps2
    ap = argparse.ArgumentParser()
    ap.add_argument("--segundos", type=int, default=240)
    o = ap.parse_args()
    pr, de, inf = rodar(o.segundos, v.run, v.tail, ps2._curto, v.find_make, ROOT / "tools" / "bin" / "ps1cli.exe")
    for l in de:
        print(l)
    for l in inf.get("linhas", []):
        print("  ", l)
    print("--- PC ---")
    for l in inf.get("registro_pc", [])[-40:]:
        print("  ", l)
    print("PROBLEMAS:" if pr else "TUDO CERTO", *pr, sep="\n  ")
