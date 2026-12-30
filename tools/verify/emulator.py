"""
tools/verify/emulator.py - Verificação de boot real no DuckStation (gate G7).

Método (documentado e testado em docs/EMULADOR_AUTOMACAO.md):
  * o DuckStation do usuário já grava a saída TTY do PS1 em %LOCALAPPDATA%/DuckStation/duckstation.log
    ([BIOS] TTYLogging = true, [Logging] LogToFile = true);
  * o jogo imprime marcadores "PS1ENGINE:..." via printf da BIOS;
  * o emulador é iniciado com "-batch -fastboot -nogui -- <cue>"; o log é lido até os marcadores
    exigidos aparecerem ou até o tempo acabar; o processo é sempre encerrado.

PASS somente se TODOS os marcadores aparecerem num log escrito DEPOIS do início desta execução.
Timeout sem marcadores = FAIL. Emulador ou configuração de log ausente = SKIP (que não aprova).
"""

from __future__ import annotations

import contextlib

import json
import os
import shutil
import struct
import sys
import re
import subprocess
import time
from pathlib import Path

DEFAULT_MARKERS = ["PS1ENGINE:BOOT_OK", "PS1ENGINE:FB_PROBE", "PS1ENGINE:FB_COLOR outras", "PS1ENGINE:FRAME 180"]


def _log_path() -> Path:
    return Path(os.environ.get("LOCALAPPDATA", str(Path.home() / "AppData" / "Local"))) / "DuckStation" / "duckstation.log"


def _settings_ok() -> tuple[bool, str]:
    ini = _log_path().parent / "settings.ini"
    if not ini.exists():
        return False, f"{ini} não existe (abra o DuckStation uma vez)"
    text = ini.read_text(encoding="utf-8", errors="replace")
    if not re.search(r"^\s*TTYLogging\s*=\s*true", text, re.M | re.I):
        return False, "DuckStation sem [BIOS] TTYLogging = true"
    if not re.search(r"^\s*LogToFile\s*=\s*true", text, re.M | re.I):
        return False, "DuckStation sem [Logging] LogToFile = true"
    return True, ""


def _memcards_dir() -> Path:
    return _log_path().parent / "memcards"


def _diario_cartao():
    """O leitor do diário (tools/diario_cartao.py): o mesmo que o usuário roda no cartão trazido do console."""
    pasta = str(Path(__file__).resolve().parent.parent)
    if pasta not in sys.path:
        sys.path.insert(0, pasta)
    import diario_cartao
    return diario_cartao


def _tem_diario(card: Path) -> bool:
    diario_cartao = _diario_cartao()
    try:
        return any(n.endswith("DIARIO") for n in diario_cartao.arquivos(card.read_bytes()))
    except (OSError, ValueError):
        return False


def _fresh_memcard(since: float) -> Path | None:
    d = _memcards_dir()
    cards = [p for p in d.glob("*.mc*") if p.stat().st_mtime >= since - 1] if d.exists() else []
    return max(cards, key=lambda p: p.stat().st_mtime) if cards else None


def save_fbdump(lines: list[str], out_dir: Path) -> list[Path]:
    """Remonta as linhas PS1ENGINE:FBDUMP (80x60, BGR555 em hex) em PNG 320x240 (ampliado 4x). Sem dependências."""
    import struct as _st
    import zlib
    frames: dict[int, dict[int, str]] = {}
    for l in lines:
        m = re.search(r"FBDUMP quadro=(\d+) linha=(\d+) ([0-9A-F]{320})", l)
        if m:
            frames.setdefault(int(m.group(1)), {})[int(m.group(2))] = m.group(3)
    saved = []
    for frame, rows in frames.items():
        raw = bytearray()
        for y in range(240):
            hexrow = rows.get(y // 4, "0" * 320)
            raw.append(0)
            for x in range(320):
                c = int(hexrow[(x // 4) * 4:(x // 4) * 4 + 4], 16)
                raw += bytes(((c & 31) * 255 // 31, ((c >> 5) & 31) * 255 // 31, ((c >> 10) & 31) * 255 // 31))

        def chunk(t: bytes, d: bytes) -> bytes:
            return _st.pack(">I", len(d)) + t + d + _st.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)
        png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", _st.pack(">IIBBBBB", 320, 240, 8, 2, 0, 0, 0)) + \
            chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b"")
        out_dir.mkdir(parents=True, exist_ok=True)
        path = out_dir / f"jogo_quadro_{frame}.png"
        path.write_bytes(png)
        saved.append(path)
        # roteiro (FLOWTEST): a mesma foto com o nome da tela
        for l in lines:
            m = re.search(r"FLOWSHOT tela=(\w+) quadro=(\d+)", l)
            if m and int(m.group(2)) == frame:
                named = out_dir / f"jogo_tela_{m.group(1)}.png"
                named.write_bytes(png)
                saved.append(named)
    return saved

def _como_na_tela(png: Path) -> Path | None:
    """12/11/2026 (o usuário: "continua pixelado o que você me manda"): a foto do console (320x240) como o DuckStation a
    mostra na janela, ampliada para 960x720 com o filtro bilinear (o "BilinearSmooth" do settings.ini dele), em
    <nome>_tela.png. A foto crua (pixel por pixel) continua para o gate comparar; a _tela é a que vai para o usuário.
    JD3 (13/11/2026, o usuário: "sim, totalmente" à ampliação nítida): o DuckStation passou a ampliar com o "Nearest", e
    a _tela também: 3 x 3 pixels por pixel do console (960x720 é exatamente 3 vezes 320x240), sem borrar."""
    try:
        from PIL import Image
    except ImportError:
        return None
    try:
        with Image.open(png) as im:
            alvo = png.with_name(png.stem + "_tela.png")
            im.convert("RGB").resize((960, 720), Image.NEAREST).save(alvo)
            return alvo
    except OSError:
        return None


def save_fbfull(lines: list[str], out_dir: Path) -> list[Path]:
    """11/11/2026: as fotos inteiras (PS1ENGINE:FBFULL, a tela pixel por pixel, BGR555 em hex) em PNG na resolução do jogo,
    sem ampliar e sem borrar (jogo_foto_<quadro>.png e, com o nome da tela do roteiro, jogo_foto_<tela>.png). Só aparecem
    no build com PS1_FOTO_INTEIRA (a variável PS1_FOTO_INTEIRA=1 do gate)."""
    import struct as _st
    import zlib
    partes: dict[int, dict[int, dict[int, str]]] = {}
    for l in lines:
        m = re.search(r"FBFULL quadro=(\d+) linha=(\d+)(?: parte=(\d+))? ([0-9A-F]+)", l)
        if m:
            partes.setdefault(int(m.group(1)), {}).setdefault(int(m.group(2)), {})[int(m.group(3) or 0)] = m.group(4)
    # cada linha da tela vem em partes de 80 pixels (o TTY corta a linha longa): junta pela ordem
    frames = {q: {y: "".join(p[k] for k in sorted(p)) for y, p in ls.items()} for q, ls in partes.items()}
    saved = []
    for frame, rows in frames.items():
        w = max(len(r) for r in rows.values()) // 4
        h = max(rows) + 1
        raw = bytearray()
        for y in range(h):
            hexrow = rows.get(y, "0" * (w * 4))
            raw.append(0)
            for x in range(w):
                c = int(hexrow[x * 4:x * 4 + 4] or "0", 16)
                raw += bytes(((c & 31) * 255 // 31, ((c >> 5) & 31) * 255 // 31, ((c >> 10) & 31) * 255 // 31))

        def chunk(t: bytes, d: bytes) -> bytes:
            return _st.pack(">I", len(d)) + t + d + _st.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)
        png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", _st.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0)) + \
            chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b"")
        out_dir.mkdir(parents=True, exist_ok=True)
        path = out_dir / f"jogo_foto_{frame}.png"
        path.write_bytes(png)
        saved.append(path)
        tela = _como_na_tela(path)  # 12/11/2026: a versão que o usuário vê (ampliada e suavizada como o DuckStation)
        if tela:
            saved.append(tela)
        for l in lines:
            m = re.search(r"FLOWSHOT tela=(\w+) quadro=(\d+)", l)
            if m and int(m.group(2)) == frame:
                named = out_dir / f"jogo_foto_{m.group(1)}.png"
                named.write_bytes(png)
                saved.append(named)
    return saved


def save_huddump(lines: list[str], out_dir: Path, scale: int = 4) -> list[Path]:
    """Remonta as linhas PS1ENGINE:HUDDUMP (área de cada estilo da barra de vida, BGR555 em hex) em PNG ampliado."""
    import struct as _st
    import zlib
    shots: dict[str, tuple[int, int, dict[int, str]]] = {}
    for l in lines:
        m = re.search(r"HUDDUMP estilo=(\w+) w=(\d+) h=(\d+) linha=(\d+) ([0-9A-F]+)", l)
        if m:
            name, w, h = m.group(1), int(m.group(2)), int(m.group(3))
            shots.setdefault(name, (w, h, {}))[2][int(m.group(4))] = m.group(5)
    saved = []
    for name, (w, h, rows) in shots.items():
        raw = bytearray()
        for y in range(h * scale):
            hexrow = rows.get(y // scale, "0" * (w * 4))
            raw.append(0)
            for x in range(w * scale):
                i = (x // scale) * 4
                c = int(hexrow[i:i + 4] or "0", 16)
                raw += bytes(((c & 31) * 255 // 31, ((c >> 5) & 31) * 255 // 31, ((c >> 10) & 31) * 255 // 31))

        def chunk(t: bytes, d: bytes) -> bytes:
            return _st.pack(">I", len(d)) + t + d + _st.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)
        png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", _st.pack(">IIBBBBB", w * scale, h * scale, 8, 2, 0, 0, 0)) + \
            chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b"")
        out_dir.mkdir(parents=True, exist_ok=True)
        path = out_dir / f"hud_{name.lower()}.png"
        path.write_bytes(png)
        saved.append(path)
    return saved


def check_lighttest(lines: list[str], rooms_json: Path) -> str | None:
    """LIGHTTEST: refaz em Python a luz de cada sala (rooms.json, Q12 como no room_render.c) e compara com o PS1."""
    import json
    rooms = json.loads(rooms_json.read_text(encoding="utf-8"))["rooms"]
    got = {}
    for l in lines:
        m = re.search(r"LIGHTTEST sala=(\d+) frente=(\d+),(\d+),(\d+) lado=(\d+),(\d+),(\d+)", l)
        if m:
            got[int(m.group(1))] = [int(x) for x in m.groups()[1:]]
    if len(got) != len(rooms):
        return f"LIGHTTEST: {len(got)} salas no TTY, {len(rooms)} no rooms.json"
    for r in rooms:
        light = r.get("light") or {"color": [50, 50, 50], "ambient": [50, 50, 50]}
        amb = [p * 4096 // 100 for p in light["ambient"]]
        col = [p * 4096 // 100 for p in light["color"]]
        front = [min(255, 200 * (a + (c * 4096 >> 12)) >> 12) for a, c in zip(amb, col)]
        side = [min(255, 200 * a >> 12) for a in amb]
        if got[r["id"]] != front + side:
            return f"LIGHTTEST sala {r['id']}: PS1 {got[r['id']]} != esperado {front + side}"
    return None


def check_pointtest(lines: list[str], rooms_json: Path) -> str | None:
    """POINTTEST: refaz em Python (inteiros, como o room_render.c) a cor de cada caso das luzes pontuais da sala, a
    partir do rooms.json, e compara com o PS1. Conta no ponto (vértice): do alcance ou de costas = nada;
    t = (d2>>10) * (2^28 // (r2>>10)) >> 16; a = (4096-t)^2 >> 12; canal = base*(amb + cor*cos>>12 + soma(cor_p*a>>12))>>12."""
    import json
    rooms = {r["id"]: r for r in json.loads(rooms_json.read_text(encoding="utf-8"))["rooms"]}
    cases = 0
    for l in lines:
        m = re.search(r"POINTTEST sala=(\d+) luz=\d+ caso=\d+ ponto=(-?\d+),(-?\d+),(-?\d+) n=(-?\d+),(-?\d+),(-?\d+) dir=-?\d+,-?\d+,-?\d+ cor=(\d+),(\d+),(\d+)", l)
        if not m:
            continue
        cases += 1
        v = [int(x) for x in m.groups()]
        room = rooms.get(v[0])
        if not room or not room.get("light", {}).get("points"):
            return f"POINTTEST: sala {v[0]} sem luz pontual no rooms.json"
        light = room["light"]
        cx, cy, cz, nx, ny, nz = v[1:7]
        q = lambda p: p * 4096 // 100
        d = [int(x) for x in re.search(r"dir=(-?\d+),(-?\d+),(-?\d+)", l).groups()]
        mine = [round(c * 4096) for c in _unit(light["direction"])]
        if any(abs(x - y) > 1 for x, y in zip(d, mine)):
            return f"POINTTEST: direção da luz no PS1 {d} != rooms.json {mine}"
        cosd = max(0, min(4096, (nx * d[0] + ny * d[1] + nz * d[2]) >> 12))
        cen = [cx, cy, cz]  # a luz pronta do cenário é calculada em cada vértice (ponto)
        add = [0, 0, 0]
        for p in light["points"][:4]:
            pos = [round(x * 1024) for x in p["position"]]
            r = round(p["radius"] * 1024)
            dx, dy, dz = (cen[k] - pos[k] for k in range(3))
            if max(abs(dx), abs(dy), abs(dz)) >= r:
                continue
            d2 = dx * dx + dy * dy + dz * dz
            if d2 >= r * r or -(nx * dx + ny * dy + nz * dz) <= 0:
                continue
            t = ((d2 >> 10) * (268435456 // ((r * r) >> 10))) >> 16
            a = max(0, 4096 - t)
            a = (a * a) >> 12
            for k in range(3):
                add[k] += (q(p["color"][k]) * a) >> 12
        want = [min(255, (200 * (q(light["ambient"][k]) + ((q(light["color"][k]) * cosd) >> 12) + add[k])) >> 12) for k in range(3)]
        if want != v[7:10]:
            return f"POINTTEST: {m.group(0)} != esperado {want}"
    if cases == 0:
        return "POINTTEST: nenhum caso no TTY"
    return None


def _unit(v: list[float]) -> list[float]:
    import math
    n = math.sqrt(sum(x * x for x in v))
    return [x / n for x in v]


def save_pointshot(lines: list[str], out_dir: Path) -> Path | None:
    """Remonta as linhas PS1ENGINE:POINTSHOT (160x120, BGR555) em PNG 320x240 (ampliado 2x): a rua com os postes."""
    import struct as _st
    import zlib
    rows = {}
    for l in lines:
        m = re.search(r"POINTSHOT linha=(\d+) parte=([01]) ([0-9A-F]{320})", l)
        if m:
            rows.setdefault(int(m.group(1)), ["0" * 320, "0" * 320])[int(m.group(2))] = m.group(3)
    if not rows:
        return None
    raw = bytearray()
    for y in range(240):
        hexrow = "".join(rows.get(y // 2, ["0" * 320, "0" * 320]))
        raw.append(0)
        for x in range(320):
            c = int(hexrow[(x // 2) * 4:(x // 2) * 4 + 4], 16)
            raw += bytes(((c & 31) * 255 // 31, ((c >> 5) & 31) * 255 // 31, ((c >> 10) & 31) * 255 // 31))

    def chunk(t: bytes, d: bytes) -> bytes:
        return _st.pack(">I", len(d)) + t + d + _st.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", _st.pack(">IIBBBBB", 320, 240, 8, 2, 0, 0, 0)) + \
        chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b"")
    out_dir.mkdir(parents=True, exist_ok=True)
    path = out_dir / "jogo_rua_postes.png"
    path.write_bytes(png)
    return path


def fog_registers(near: int, far: int, h: int) -> tuple[int, int]:
    """DQA e DQB do SetFogNearFar da Sony (Library Reference p. 8-201), calculados aqui de forma independente
    do C do jogo: K = -a*b/(b-a); DQA = (K/h)*256 (1.7.8); DQB = (b/(b-a))*2^24. Truncado para zero, como no C."""
    span = far - near
    num = near * far * 256
    dqa = -(num // (span * h)) if num >= 0 else num // (span * h)
    dqb = (far << 24) // span
    return dqa, dqb


def check_atmotest(lines: list[str]) -> str | None:
    """Confere os registradores que a GTE devolveu no ATMOTEST (preset Silent Hill: 4 m a 14 m, 1 m = 1024)."""
    for l in lines:
        m = re.search(r"ATMOTEST OK h=(\d+) dqa=(-?\d+) dqb=(-?\d+)", l)
        if m:
            h, dqa, dqb = int(m.group(1)), int(m.group(2)), int(m.group(3))
            ref = fog_registers(4 * 1024, 14 * 1024, h)
            if (dqa, dqb) != ref:
                return f"ATMOTEST: DQA/DQB da GTE ({dqa}, {dqb}) diferem do SetFogNearFar ({ref[0]}, {ref[1]})"
            if not 405 <= h <= 425:  # 160 / tan(21 graus) = 416,8
                return f"ATMOTEST: H = {h} fora do esperado para FOV 42 graus (~417)"
            return None
    return "ATMOTEST: linha não encontrada"

def _pilha_livre_do_jogo(make: str, proj: Path, ram: list | None = None) -> int | None:
    """11/11/2026: compila o jogo do disco do jogador (make FINAL=1: sem os autotestes), lê o fim das variáveis (_bss_end) no MAIN.ELF
    e devolve a pilha livre dele (STACK_TOP 0x801FFFF0 menos o _bss_end alinhado em 16, a mesma conta do stack_guard.c);
    limpa o build depois, para o de teste compilar inteiro. None se não deu para medir.
    NC1 (28/11/2026): com a lista ram, o mapa da RAM desse build (ps1cli ram: as regiões, a scratchpad, o malloc e o piso)
    vai para ela como (código de saída, linhas); o código 1 reprova o gate."""
    import verify as v  # módulo principal (já carregado)
    r = v.run([make, "-C", str(proj), "all", "FINAL=1"], env=v.build_env())  # o disco do jogador: sem os autotestes (PS1_FINAL)
    livre = None
    if ram is not None and r.returncode == 0:
        cli_dll = v.ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
        m = v.run([v.find_dotnet_with_sdk(), str(cli_dll), "ram", str(proj)], env=v.build_env())
        ram.append((m.returncode, [l for l in (m.stdout + m.stderr).splitlines() if l.strip()]))
    mips = v.find_mips_bin()
    elf = proj / "build" / "MAIN.ELF"
    if r.returncode == 0 and mips and elf.exists():
        nm = next((mips / n for n in ("mipsel-none-elf-nm.exe", "mipsel-none-elf-nm") if (mips / n).exists()), None)
        if nm:
            out = v.run([str(nm), str(elf)]).stdout
            m = re.search(r"^([0-9a-fA-F]+) \w _bss_end$", out, re.M)
            if m:
                fim = (int(m.group(1), 16) & 0xFFFFFFFF) + 15 & ~15
                livre = 0x801FFFF0 - fim
    v.run([make, "-C", str(proj), "clean"], env=v.build_env())
    return livre if livre and livre > 0 else None


def _write_test_tone(path: Path, seconds: float) -> None:
    """WAV PCM 16 bits 44,1 kHz estéreo com um seno de 440 Hz (dado de teste da faixa CD-DA)."""
    import math
    import struct
    import wave
    path.parent.mkdir(parents=True, exist_ok=True)
    period = [struct.pack("<hh", v, v) for v in
              (int(6000 * math.sin(2 * math.pi * 440 * i / 44100)) for i in range(44100))]
    one_second = b"".join(period)
    with wave.open(str(path), "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(44100)
        w.writeframes(one_second * int(seconds))

def _segundo_plano(proc) -> None:
    """A janela do emulador minimizada sem roubar o foco (JD1: abre com um clique na barra de tarefas; PS_JANELA_MODO=fora
    a leva para fora da tela; PS_JANELA_VISIVEL=1 mostra como antes)."""
    try:
        sys.path.insert(0, str(Path(__file__).resolve().parent))
        import janela_fundo
        janela_fundo.Fundo(proc)
    except Exception:  # noqa: BLE001 - sem o segundo plano o gate roda igual, só com a janela na frente
        pass


def boot_and_collect(emu: Path, cue: Path, seconds: int, markers: list[str],
                     wait_memcard: bool = False, fastboot: bool = True) -> tuple[bool, list[str], str]:
    """Roda o emulador e devolve (todos_marcadores_ok, linhas TTY/avisos relevantes, motivo).
    Com wait_memcard, depois dos marcadores espera o emulador gravar o cartão em disco e o valida.
    fastboot=False dá o boot completo pela BIOS (o shell, a leitura do SYSTEM.CNF e do EXE como no console: DT-480)."""
    log = _log_path()
    started = time.time()
    card_ok, card_msg = True, ""
    proc = subprocess.Popen([str(emu), "-batch"] + (["-fastboot"] if fastboot else []) + ["-nogui", "--", str(cue)],
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    _segundo_plano(proc)  # 12/11/2026: a janela do jogo minimizada, sem roubar o foco (janela_fundo.py, o JD1)
    text = ""
    try:
        deadline = started + seconds
        while time.time() < deadline:
            time.sleep(1.0)
            if log.exists() and log.stat().st_mtime >= started - 1:
                text = log.read_text(encoding="utf-8", errors="replace")
                if all(m in text for m in markers):
                    if wait_memcard:
                        # o DuckStation grava o .mcd alguns segundos depois da última escrita do jogo
                        card_deadline = time.time() + 20
                        card = _fresh_memcard(started)
                        # o DIARIOTEST grava depois do MCTEST: espera o cartão com o diário (o emulador pode ter
                        # gravado o .mcd entre os dois)
                        while (card is None or ("DIARIOTEST OK" in text and not _tem_diario(card)))                                 and time.time() < card_deadline and proc.poll() is None:
                            time.sleep(1.0)
                            card = _fresh_memcard(started)
                        card_ok, card_msg = _validate_memcard(card, text)
                    break
            if proc.poll() is not None:
                break
    finally:
        if proc.poll() is None:
            proc.terminate()
            try:
                proc.wait(timeout=10)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait(timeout=10)
    time.sleep(0.5)
    if log.exists() and log.stat().st_mtime >= started - 1:
        text = log.read_text(encoding="utf-8", errors="replace")
    else:
        return False, [], "o log do DuckStation não foi atualizado nesta execução"
    relevant = [l for l in text.splitlines() if "PS1ENGINE:" in l or "timeout" in l or l.startswith(("W(", "E(", "E/"))]
    if card_msg:
        relevant.append(card_msg)
    missing = [m for m in markers if m not in text]
    # timeouts do SDK no TTY indicam IRQ perdida ou espera curta demais (DT-40): reprovam o boot
    timeouts = sorted({t for t in re.findall(r"(\w+\(\) timeout)", text)})
    if timeouts:
        return False, relevant, "timeouts do SDK no TTY: " + ", ".join(timeouts)
    # qualquer autoteste que escreveu FAIL reprova, mesmo que o gate não exija o OK dele (a auditoria de 2026-10-16:
    # o CHARLOAD e o ROOM só escrevem quando falham, e antes passavam calados)
    falhas = sorted({m for m in re.findall(r"PS1ENGINE:([A-Z0-9_]+) FAIL", text)})
    if falhas:
        return False, relevant, "autotestes com FAIL no TTY: " + ", ".join(falhas)
    if missing:
        return False, relevant, "marcadores ausentes: " + ", ".join(missing)
    probe = re.search(r"PS1ENGINE:FB_PROBE frame=\d+ pixels=(\d+) desenhados=(\d+)", text)
    if probe:
        colors = re.findall(r"PS1ENGINE:FB_COLOR bgr555=0x([0-9A-Fa-f]{4}) pixels=(\d+)", text)
        if int(probe.group(2)) == 0:
            return False, relevant, "framebuffer só com a cor de fundo: nada foi desenhado"
        if len(colors) < 2:
            return False, relevant, "framebuffer com uma única cor: nenhuma primitiva distinguível"
    if not card_ok:
        return False, relevant, card_msg
    return True, relevant, ""


def _validate_memcard(card: Path | None, tty: str) -> tuple[bool, str]:
    """Confere o cartão que o emulador gravou com o validador independente (tools/verify/memcard_check.py)."""
    if card is None:
        return False, "memory card: o DuckStation não gravou nenhum .mcd nesta execução"
    m = re.search(r"PS1ENGINE:MCTEST OK file=(\S+)", tty)
    import memcard_check
    problems, files = memcard_check.check(card.read_bytes(), m.group(1) if m else None)
    if problems:
        return False, f"memory card {card.name}: " + "; ".join(problems)
    if "DIARIOTEST OK" in tty:
        # o diário do DIARIOTEST, lido pelo leitor do PC (tools/diario_cartao.py): os 5 eventos na ordem
        diario_cartao = _diario_cartao()
        try:
            di = diario_cartao.ler(card.read_bytes())
        except ValueError as ex:
            return False, f"memory card {card.name}: diário: {ex}"
        tipos = [e["tipo"] for e in di["eventos"]] if di else []
        # G4: o DEBUGMENUTEST grava depois um relato (a linha "RELATO <versão>", o evento 7, e o evento 11)
        relato = di is not None and di["eventos_total"] == 7 and tipos[5:] == [7, 11]
        if di is None or di["eventos_total"] != (7 if relato else 5) or tipos[:4] != [1, 2, 3, 8] or di["linhas_total"] != (2 if relato else 1)                 or "FAIL" not in di["linhas"][0]:
            return False, f"memory card {card.name}: o diário lido no PC não bate com o DIARIOTEST ({tipos if di else 'sem diário'})"
        # E2: a versão 2 com o mapa de calor (2 marcas na casa do meio da sala 3) e o lugar da morte (x = 5000)
        meio = (diario_cartao.CALOR // 2) * diario_cartao.CALOR + diario_cartao.CALOR // 2
        morte = next((e for e in di["eventos"] if e["tipo"] == 8), None)
        if di.get("versao") != 2 or not di["calor"] or di["calor"][3][meio] != 2 or not morte or morte["a"] != 5000:
            return False, f"memory card {card.name}: o mapa de calor do diário não bate com o DIARIOTEST (versão {di.get('versao')})"
        mapa = Path(__file__).resolve().parent / "saida" / "mapa_de_calor_teste.html"
        mapa.parent.mkdir(parents=True, exist_ok=True)
        mapa.write_text(diario_cartao.mapa_html(di, {3: "a sala do teste"}, {3: (-1.0, -1.0, 1.0, 1.0)}), encoding="utf-8")
        return True, (f"memory card {card.name}: válido ({', '.join(files)}); diário lido no PC: {len(tipos)} eventos, 1 linha, "
                      f"o mapa de calor (2 marcas na casa do meio) e a morte no lugar certo; a página: {mapa}")
    return True, f"memory card {card.name}: válido ({', '.join(files)})"


def _sound_library(root: Path) -> Path | None:
    """Primeira pasta "Sample library" em DocumentaçãoExterna/sounds (a mesma regra do SoundLibrary.FindDefault)."""
    base = root / "DocumentaçãoExterna" / "sounds"
    if not base.is_dir():
        return None
    found = sorted((p for p in base.rglob("Sample library") if p.is_dir()), key=lambda p: len(str(p)))
    return found[0] if found else None


def run_emulator_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT):
    emu = find_duckstation()
    if emu is None:
        return Result("emulator", SKIP, "DuckStation não encontrado")
    ok, why = _settings_ok()
    if not ok:
        return Result("emulator", SKIP, why)
    markers = a.marker or DEFAULT_MARKERS
    rapido = getattr(a, "rapido", False)  # H5: o gate rápido (verify.py rapido)
    # 13/11/2026: PS1_RODADAS=jogo roda só a rodada do jogo, no tempo do console (a CPU e o CD de sempre), para
    # investigar uma falha dela sem os 26 min do gate inteiro. NÃO vale como o gate emulator (o resumo avisa).
    so_jogo = os.environ.get("PS1_RODADAS", "").strip().lower() == "jogo"

    if a.cue:
        cue = Path(a.cue) if Path(a.cue).is_absolute() else ROOT / a.cue
        if not cue.exists():
            return Result("emulator", FAIL, f"{cue} não existe")
        passed, lines, reason = boot_and_collect(emu, cue, a.seconds, markers)
        return Result("emulator", PASS if passed else FAIL,
                      "boot e renderização OK no DuckStation" if passed else reason, lines)

    # Sem --cue: compila jogo e runtime numa cópia limpa, masteriza e testa os dois discos.
    import verify as v  # módulo principal (já carregado)
    # Sons do jogo: a biblioteca de sons é local (fora do git, por licença). Se este computador a tem, o ps1cli assets
    # da cópia limpa converte os sons a partir dela e o SOUNDTEST passa a ser exigido; sem ela o banco fica vazio.
    sound_lib = _sound_library(ROOT)
    SOUND_MARKERS = ["PS1ENGINE:SOUNDTEST OK", "PS1ENGINE:SPUGROUPTEST OK", "PS1ENGINE:PMODTEST OK", "PS1ENGINE:SPUROUBOTEST OK"] if sound_lib else []  # P33: o roubo de voz
    make = v.find_make()
    if not make or not v.find_mips_bin():
        return Result("emulator", SKIP, "make ou mipsel-none-elf-gcc ausente")
    project = getattr(a, "project", None) or "MeuJogoPS1"
    if not (ROOT / "projects" / project / "Makefile").exists():
        return Result("emulator", FAIL, f"projects/{project} não existe ou não tem Makefile")
    # outro projeto: os autotestes que dependem do conteúdo do exemplo (avenida, inimigos na primeira sala...) podem
    # dizer SKIP ("não tem isso aqui"); o resto continua exigindo OK
    # o INTERLACETEST só tem o que testar numa tela entrelaçada (640x480 ou 512x480): nas outras diz SKIP
    content_markers = ["PS1ENGINE:INTERLACETEST OK", "PS1ENGINE:PELETEST OK", "PS1ENGINE:TRAVESSIAJOGO OK"] if project == "MeuJogoPS1" else ["PS1ENGINE:INTERLACETEST OK", "PS1ENGINE:PELETEST OK", "PS1ENGINE:SCRIPTOBJTEST OK", "PS1ENGINE:TREMERTEST OK", "PS1ENGINE:TRANSTEST OK", "PS1ENGINE:IKINIMIGOTEST OK", "PS1ENGINE:AIVMTEST OK", "PS1ENGINE:AISCRIPTTEST OK", "PS1ENGINE:FLASHTEST OK", "PS1ENGINE:FLASHSHADOWTEST OK", "PS1ENGINE:SEAMLESS2TEST OK", "PS1ENGINE:TEXFARTEST OK", "PS1ENGINE:FOGROOMTEST OK",
        "PS1ENGINE:ENEMYTEST OK", "PS1ENGINE:ENEMYDRAW OK", "PS1ENGINE:CHARDRAW OK", "PS1ENGINE:TEXDRAW OK", "PS1ENGINE:SPAWNTEST OK",
        "PS1ENGINE:POINTTEST OK", "PS1ENGINE:FOGCULLTEST OK", "PS1ENGINE:STREAMTEST OK", "PS1ENGINE:PORTALTEST OK",
        "PS1ENGINE:STRTEST OK", "PS1ENGINE:SPLASHTEST OK", "PS1ENGINE:FONTTEST OK", "PS1ENGINE:MUSICTEST OK", "PS1ENGINE:MUSICRESUME OK", "PS1ENGINE:SOUNDROOMTEST OK", "PS1ENGINE:SCARETEST OK", "PS1ENGINE:COVERTEST OK", "PS1ENGINE:LODTEST OK", "PS1ENGINE:AITEST OK", "PS1ENGINE:PHASETEST OK", "PS1ENGINE:NAVTEST OK", "PS1ENGINE:NAVTOTEST OK", "PS1ENGINE:JUMPANIMTEST OK", "PS1ENGINE:AOTEST OK", "PS1ENGINE:LUZTEST OK", "PS1ENGINE:VARIANTTEST OK", "PS1ENGINE:PROBETEST OK", "PS1ENGINE:SMOOTHTEST OK", "PS1ENGINE:REFLEXOTEST OK", "PS1ENGINE:SEMITRANSTEST OK", "PS1ENGINE:WEATHERTEST OK", "PS1ENGINE:BOLTTEST OK", "PS1ENGINE:FOGLAYERSTEST OK", "PS1ENGINE:PUDDLETEST OK", "PS1ENGINE:SEATEST OK", "PS1ENGINE:SEASWIM OK","PS1ENGINE:CAMZONETEST OK", "PS1ENGINE:BLENDTEST OK", "PS1ENGINE:DORMETEST OK", "PS1ENGINE:SOMLONGOTEST OK", "PS1ENGINE:ABAFADOTEST OK", "PS1ENGINE:ENDINGTEST OK", "PS1ENGINE:TENSIONTEST OK", "PS1ENGINE:REMAPTEST OK", "PS1ENGINE:RESETTEST OK", "PS1ENGINE:DIALOGOTAGS OK", "PS1ENGINE:RAMPATEST OK", "PS1ENGINE:TROCATEST OK", "PS1ENGINE:LANGTEST OK", "PS1ENGINE:VIBRATEST OK", "PS1ENGINE:MUSICLAYERTEST OK", "PS1ENGINE:CAMCUTTEST OK", "PS1ENGINE:CUTTEXTTEST OK", "PS1ENGINE:IMPACTTEST OK", "PS1ENGINE:CADERNOTEST OK", "PS1ENGINE:HIDETEST OK", "PS1ENGINE:AIMTEST OK", "PS1ENGINE:ZONETEST OK", "PS1ENGINE:SYNCTEST OK", "PS1ENGINE:VOZTEST OK", "PS1ENGINE:NPCTEST OK", "PS1ENGINE:AISENSETEST OK", "PS1ENGINE:DEBUGMENUTEST OK"]
    content_markers.append("PS1ENGINE:FOGOTEST OK")  # 29/10: o inimigo queimando (queimar_inimigos)
    content_markers.append("PS1ENGINE:ZONACLIPTEST OK")  # 29/10: o clipe do golpe pela parte do corpo (Filme 3D)
    content_markers.append("PS1ENGINE:NPCSOLIDOTEST OK")  # DT-439 (30/10): o NPC sólido
    content_markers.append("PS1ENGINE:NPCSEGUETEST OK")  # 02/11: o NPC que acompanha e o NPC pela flag (o Arthur)
    content_markers.append("PS1ENGINE:NPCFLAGTEST OK")  # 03/11 (M1): a flag que mostra o NPC
    if project != "MeuJogoPS1":
        # P07 (15/11): o limite de distância (P28) precisa de um inimigo na sala; sem ele, o jogo diz SKIP com a conta pura
        content_markers.append("PS1ENGINE:LONGETEST OK")
    if project == "ValeDoEspinho":
        content_markers.append("PS1ENGINE:PELEVARTEST OK")  # 29/10: a máscara arrancada do Otis (a variação da pele)
    shots = Path(os.environ.get("PS1_FB_SHOTS", str(ROOT / "tools" / "verify" / "saida" / ("" if project == "MeuJogoPS1" else project))))
    tmp = v.clean_copy([f"projects/{project}", "runtime", "sdk", "engines/ps1", "cd", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    details, failed = [], []
    try:
        cli_dll = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
        dotnet = v.find_dotnet_with_sdk()
        for label, subdir, cue_rel, extra in (("jogo", f"projects/{project}", "output/game.cue",
                                               ["PS1ENGINE:CDTEST OK", "PS1ENGINE:CDINDEXTEST OK", "PS1ENGINE:TEXLOAD OK", "PS1ENGINE:MCTEST OK", "PS1ENGINE:DIARIOTEST OK", "PS1ENGINE:SPUTEST OK",
                                               "PS1ENGINE:REVERBTEST OK", "PS1ENGINE:SOUNDROOFTEST OK", "PS1ENGINE:TENSIONTEST OK", "PS1ENGINE:REMAPTEST OK", "PS1ENGINE:RESETTEST OK", "PS1ENGINE:LANGTEST OK", "PS1ENGINE:VIBRATEST OK", "PS1ENGINE:MUSICLAYERTEST OK", "PS1ENGINE:CAMCUTTEST OK", "PS1ENGINE:CUTTEXTTEST OK", "PS1ENGINE:IMPACTTEST OK", "PS1ENGINE:CADERNOTEST OK", "PS1ENGINE:HIDETEST OK", "PS1ENGINE:AIMTEST OK", "PS1ENGINE:ZONETEST OK", "PS1ENGINE:SYNCTEST OK", "PS1ENGINE:VOZTEST OK", "PS1ENGINE:NPCTEST OK", "PS1ENGINE:AISENSETEST OK", "PS1ENGINE:DEBUGMENUTEST OK", "PS1ENGINE:GRAINTEST OK",
                                               "PS1ENGINE:SFXLOAD OK", "PS1ENGINE:SFXTEST OK",
                                               "PS1ENGINE:CDDATEST OK", "PS1ENGINE:CDDAFADE OK", "PS1ENGINE:MCDIR OK",
                                               "PS1ENGINE:ATMOTEST OK", "PS1ENGINE:FOGCOLORTEST OK", "PS1ENGINE:PALCYCLETEST OK", "PS1ENGINE:RELAMPAGOTEST OK", "PS1ENGINE:SCREENFXTEST OK", "PS1ENGINE:SEAMLESSTEST OK", "PS1ENGINE:SEAMLESS2TEST OK", "PS1ENGINE:SEAMLESS3TEST OK", "PS1ENGINE:TEXFARTEST OK", "PS1ENGINE:RASTERTEST OK",
                                               "PS1ENGINE:UNALIGNTEST OK", "PS1ENGINE:FOGTEST OK",
                                               "PS1ENGINE:ROOMTEST OK", "PS1ENGINE:PORTALTEST OK", "PS1ENGINE:ROOMDRAW OK",
                                               "PS1ENGINE:CHARTEST OK", "PS1ENGINE:CHARDRAW OK",
                                               "PS1ENGINE:LIFETEST OK", "PS1ENGINE:HAZARDTEST OK",
                                               "PS1ENGINE:ENEMYTEST OK", "PS1ENGINE:ENEMYDRAW OK",
                                               "PS1ENGINE:INPUTTEST OK", "PS1ENGINE:INPUTPLAY OK",
                                               "PS1ENGINE:POISONTEST OK", "PS1ENGINE:HUDTEST OK", "PS1ENGINE:HUDSHOT OK",
                                               "PS1ENGINE:TEXDRAW OK", "PS1ENGINE:CULLTEST OK", "PS1ENGINE:FOGCULLTEST OK", "PS1ENGINE:STREAMTEST OK", "PS1ENGINE:FLOWTEST OK", "PS1ENGINE:TRANSTEST OK", "PS1ENGINE:ITEMTEST OK", "PS1ENGINE:COMBINATEST OK", "PS1ENGINE:ENIGMATEST OK", "PS1ENGINE:FANTASMATEST OK", "PS1ENGINE:PEDACOSTEST OK", "PS1ENGINE:MEMBROTEST OK", "PS1ENGINE:FANTASMADESENHO OK", "PS1ENGINE:FANTASMATVTEST OK", "PS1ENGINE:FANTASMATVJOGO OK", "PS1ENGINE:DIVIDIDAJOGO OK", "PS1ENGINE:TIROPECA OK", "PS1ENGINE:QUEBRATEST OK","PS1ENGINE:MULTITAPTEST OK","PS1ENGINE:ESCOLHATEST OK", "PS1ENGINE:RETRATOTEST OK", "PS1ENGINE:PARAMTEST OK", "PS1ENGINE:GANCHOSTEST OK","PS1ENGINE:WEAPONTEST OK", "PS1ENGINE:SCRIPTOBJTEST OK", "PS1ENGINE:IKINIMIGOTEST OK", "PS1ENGINE:STEPTEST OK", "PS1ENGINE:CUTSCENETEST OK", "PS1ENGINE:DUCKTEST OK", "PS1ENGINE:STRTEST OK", "PS1ENGINE:SPLASHTEST OK", "PS1ENGINE:COLLISIONTEST OK", "PS1ENGINE:WALKTEST OK", "PS1ENGINE:JUMPTEST OK", "PS1ENGINE:NAV3TEST OK", "PS1ENGINE:NAVPILARTEST OK", "PS1ENGINE:DOORSOUNDTEST OK", "PS1ENGINE:PTITEST OK", "PS1ENGINE:SKYTEST OK", "PS1ENGINE:JUMPANIMTEST OK", "PS1ENGINE:NAVFLOORTEST OK", "PS1ENGINE:FONTTEST OK", "PS1ENGINE:MUSICTEST OK", "PS1ENGINE:MUSICRESUME OK", "PS1ENGINE:SOUNDROOMTEST OK", "PS1ENGINE:SCARETEST OK", "PS1ENGINE:COVERTEST OK",
                                               "PS1ENGINE:POINTTEST OK", "PS1ENGINE:OVERLAYTEST OK", "PS1ENGINE:LODTEST OK", "PS1ENGINE:AITEST OK", "PS1ENGINE:PHYSTEST OK", "PS1ENGINE:PHASETEST OK", "PS1ENGINE:LOADTEST OK", "PS1ENGINE:NAVTEST OK", "PS1ENGINE:NAVTOTEST OK", "PS1ENGINE:CAMZONETEST OK", "PS1ENGINE:VMTEST OK", "PS1ENGINE:INTERLACETEST OK", "PS1ENGINE:GPUTEST OK", "PS1ENGINE:CHARLOADTEST OK", "PS1ENGINE:AIVMTEST OK", "PS1ENGINE:AISCRIPTTEST OK", "PS1ENGINE:FLASHTEST OK", "PS1ENGINE:FOGROOMTEST OK", "PS1ENGINE:MENUTEST OK", "PS1ENGINE:STARTROOMTEST OK", "PS1ENGINE:OPTIONSTEST OK", "PS1ENGINE:OPTSAVETEST OK", "PS1ENGINE:INVSAVETEST OK", "PS1ENGINE:SAVEVERTEST OK", "PS1ENGINE:FLAGSAVETEST OK", "PS1ENGINE:JOGOSAVETEST OK", "PS1ENGINE:SALVARTEST OK","PS1ENGINE:PADSOLTOTEST OK", "PS1ENGINE:MAPATEST OK", "PS1ENGINE:CDRETRYTEST OK", "PS1ENGINE:CDSTREAMTEST OK", "PS1ENGINE:NEBLINACOR OK", "PS1ENGINE:CUTCURVA OK", "PS1ENGINE:AREATEST OK", "PS1ENGINE:MASCARATEST OK", "PS1ENGINE:LONGETEST OK", "PS1ENGINE:DOPPLERTEST OK", "PS1ENGINE:RAIZTEST OK","PS1ENGINE:PERFBARTEST OK", "PS1ENGINE:PELETEST OK", "PS1ENGINE:STACKTEST OK", "PS1ENGINE:TEXSUBTEST OK", "PS1ENGINE:SPRITETEST OK", "PS1ENGINE:SPRDIRTEST OK", "PS1ENGINE:SHADOWBLOBTEST OK", "PS1ENGINE:FLASHSHADOWTEST OK", "PS1ENGINE:SPAWNTEST OK", "PS1ENGINE:TALKTEST OK",
                                               "PS1ENGINE:AOTEST OK", "PS1ENGINE:LUZTEST OK", "PS1ENGINE:VARIANTTEST OK", "PS1ENGINE:PROBETEST OK", "PS1ENGINE:SMOOTHTEST OK", "PS1ENGINE:REFLEXOTEST OK", "PS1ENGINE:SEMITRANSTEST OK", "PS1ENGINE:WEATHERTEST OK", "PS1ENGINE:BOLTTEST OK", "PS1ENGINE:FOGLAYERSTEST OK", "PS1ENGINE:PUDDLETEST OK", "PS1ENGINE:SEATEST OK", "PS1ENGINE:SEASWIM OK","PS1ENGINE:ROBOTEST OK", "PS1ENGINE:LIPSYNCTEST OK", "PS1ENGINE:OCLUSAOTEST OK", "PS1ENGINE:BLENDTEST OK", "PS1ENGINE:SHAKETEST OK", "PS1ENGINE:FILMEQ12 OK", "PS1ENGINE:TREMERTEST OK", "PS1ENGINE:CAMSEGUETEST OK", "PS1ENGINE:IKPESTEST OK", "PS1ENGINE:IKGRANDE OK", "PS1ENGINE:MATHFIX OK", "PS1ENGINE:FLASHFAIXA OK", "PS1ENGINE:DORMETEST OK", "PS1ENGINE:SOMLONGOTEST OK", "PS1ENGINE:ABAFADOTEST OK"] + SOUND_MARKERS),
                                              ("runtime", "runtime", "build/runtime.cue", ["PS1ENGINE:HALINDICE OK", "PS1ENGINE:SENO OK", "PS1ENGINE:KCTX OK"])):  # P06, P27, P19
            if (rapido or so_jogo) and label == "runtime":
                continue  # H5: o gate rápido roda só o jogo; PS1_RODADAS=jogo também
            if label == "jogo" and project == "MeuJogoPS1":
                # P32 (12/11/2026): o save à prova de desligamento, por enquanto só no modelo (as cópias recebem no P07)
                extra = extra + ["PS1ENGINE:MCABTEST OK"]
            if label == "jogo":
                # assets do CD (texturas realocadas na VRAM etc.) preparados pela engine, como no build real
                if not (dotnet and cli_dll.exists()):
                    failed.append("jogo: ps1cli.dll não compilado (rode 'verify.py dotnet' antes)")
                    continue
                env = dict(os.environ)
                if sound_lib:
                    env["PS1_SOUND_LIBRARY"] = str(sound_lib)
                # samplers (biblioteca/samplers, fora do git): os sons escolhidos deles também são convertidos
                if (ROOT / "biblioteca" / "samplers").is_dir():
                    env["PS1_SAMPLER_LIBRARY"] = str(ROOT / "biblioteca" / "samplers")
                else:
                    details.append("sons: biblioteca de sons não encontrada neste computador; SOUNDTEST não exigido (banco vazio)")
                # item 52c: o eventos.ps1s da cópia vem do script feito por nós (o grafo de prova gera o mesmo programa do
                # eventos.ps1s do exemplo, conferido nos testes do C#): o VMTEST roda no PS1 o texto do editor de nós
                if project == "MeuJogoPS1":
                    grafo = tmp / subdir / "eventos.nos.json"
                    grafo.write_bytes((ROOT / "tools" / "verify" / "nos" / "eventos_meujogops1.nos.json").read_bytes())
                    nos = v.run([dotnet, str(cli_dll), "nos", "gerar", str(grafo)])
                    if nos.returncode != 0 or "[NOS OK]" not in nos.stdout:
                        failed.append("jogo: ps1cli nos gerar falhou (o eventos.ps1s feito por nós)")
                        details += v.tail(nos.stdout + nos.stderr, 10)
                        continue
                    details.append("nós: o eventos.ps1s da cópia foi gerado do grafo tools/verify/nos/eventos_meujogops1.nos.json (o VMTEST roda o texto feito por nós)")
                    # item 52c: a porta que recorta a parede: o mesmo corte do viewport, na "Parede fundo" da sala 1; o portal
                    # 1 -> 2 passa a ser o vão e o PORTAPASSA (com -DPS1_SELFTEST_PORTA) anda pelo vão com a colisão do jogo
                    porta = v.run([dotnet, str(cli_dll), "porta", "cortar", str(tmp / subdir), "--sala", "1", "--parede", "Parede fundo",
                                   "--em", "0", "--para", "2"])
                    if porta.returncode != 0 or "[PORTA OK]" not in porta.stdout:
                        failed.append("jogo: ps1cli porta cortar falhou (a porta que recorta a parede)")
                        details += v.tail(porta.stdout + porta.stderr, 10)
                        continue
                    details.append("porta: " + porta.stdout.strip().splitlines()[-1])
                st = v.run([dotnet, str(cli_dll), "assets", str(tmp / subdir)], env=env)
                if st.returncode != 0:
                    failed.append("jogo: ps1cli assets falhou")
                    details += v.tail(st.stdout + st.stderr, 10)
                    continue
            if label == "jogo":
                # faixa CD-DA de teste (tom de 440 Hz, 6 s) para o autoteste de música (DT-54/DT-55)
                _write_test_tone(tmp / subdir / "music" / "90_TESTE.wav", 6.0)  # depois das músicas do jogo (01_..89_)
                _write_test_tone(tmp / subdir / "music" / "91_TESTE.wav", 4.0)  # a seguinte: o fim do 1º tom é troca de faixa
            # o jogo é compilado com o autoteste do memory card (grava e relê um save pela BIOS)
            # 11/11/2026 (G3): o ARENATEST longo (100 ativações de sala) só na rodada principal; as outras têm prazo curto
            # 08/12: a sonda de 4 KB e o pool de 120 KB (o build de teste do jogo ficou com ~6 KB livres com o F59/F60: a de 8 passava do
            # fundo; o jogo final mede a folga dele no STACK_LIVRE_JOGO, com o pool de 128 KB)
            flags = ["EXTRA_CFLAGS=-DPS1_SELFTEST_MC -DPS1_SELFTEST_GAMEPLAY -DPS1_ARENATEST_LONGO -DSTACK_SONDA=4096u -DPRIM_POOL_SIZE=122880u" + (" -DPS1_SELFTEST_PORTA -DPS1_SELFTEST_HUD_TODOS" if project == "MeuJogoPS1" else "")] if label == "jogo" else []
            foto_q = os.environ.get("PS1_FOTO_INTEIRA", "").strip()
            if label == "jogo" and foto_q.isdigit() and foto_q != "0":
                # 11/11/2026: a foto pixel por pixel de um quadro do roteiro (jogo_foto_<quadro>.png); 1 = o quadro 240
                flags[0] += f" -DPS1_FOTO_INTEIRA={240 if foto_q == '1' else int(foto_q)}"
            if label == "jogo":
                # 11/11/2026: a pilha livre do jogo que vai para o disco (sem os autotestes): o STACKTEST cobra a folga nela
                ram: list = []
                livre = _pilha_livre_do_jogo(make, tmp / subdir, ram)
                if ram:
                    rc, linhas = ram[0]
                    fim = next((i for i, l in enumerate(linhas) if l.startswith("arquivo ")), len(linhas))
                    details += ["ram: " + l for l in linhas[:fim]]  # sem a tabela dos arquivos (ela fica no ps1cli ram)
                    if rc != 0:
                        failed.append("jogo: o mapa da RAM do disco reprova (NC1: " + next((l for l in linhas if "REPROVA" in l or "✖" in l), "ps1cli ram falhou") + ")")
                else:
                    details.append("ram: o jogo final não compilou para o mapa da RAM (NC1)")
                if livre is None:
                    details.append("pilha: o jogo final não compilou para medir; o STACKTEST usa a pilha do build de teste")
                else:
                    details.append(f"pilha: o jogo final (sem os autotestes) deixa {livre} bytes livres")
                    flags[0] += f" -DSTACK_LIVRE_JOGO={livre}u"
            r = v.run([make, "-C", str(tmp / subdir), "all", "iso", *flags], env=v.build_env())
            if r.returncode != 0:
                failed.append(f"{label}: make all iso falhou")
                details += v.tail(r.stdout + r.stderr, 10)
                continue
            # o jogo roda os autotestes (CD-DA, músicas XA e retomada, memory card...) e o roteiro (FLOWTEST) termina perto de 95 s
            # 150 s: o roteiro de teste vai até o quadro ~820 e, desde as fotos da textura perto da câmera (duas a mais
            # pelo TTY), 120 s paravam no quadro 780
            # 52a: + ~10 s do robô de QA (todas as salas, um quadro desenhado por ponto) e do AOTEST, antes do roteiro
            # 22/10: + ~4 s da passagem por uma porta de verdade (TRANSTEST) antes do final; a rodada da referência terminava
            # no limite e às vezes a cena do final não acabava a tempo
            # 25/10: 240 s: o Hollow Creek (14 salas, a cena de abertura de 26 s que o CUTSCENETEST toca inteira) chegava ao
            # final no limite de 185 s; a rodada para assim que os marcadores aparecem, então os jogos curtos não demoram mais
            # 30/10: 300 s: o Hollow Creek (o final que rola 1520 quadros) mostrava a volta ao início no quadro ~2082 e,
            # com a máquina ocupada, 240 s pararam nos créditos (quadro 1873) sem o FLOWTEST OK
            # 07/11: 360 s: o Hollow com o vídeo da engine na abertura (a renomeação) parou de novo nos créditos (quadro 1887)
            # em 300 s com a máquina ocupada; a rodada para quando os marcadores aparecem, os jogos curtos não demoram mais
            seconds = max(a.seconds, 360) if label == "jogo" else a.seconds
            if label == "jogo" and os.environ.get("PS1_FOTO_INTEIRA", "0").strip() not in ("", "0"):
                seconds += 120  # 11/11/2026: a foto inteira de um quadro pelo TTY (960 linhas de 320 letras) deixa a rodada mais longa
            required = [m for m in markers + extra if m not in content_markers]
            if label == "jogo" and project == "MeuJogoPS1":
                required.append("PS1ENGINE:PORTAPASSA OK")  # item 52c: o jogador atravessa o vão da porta recortada
            # DT-424: a rodada principal com a CPU no tempo do console (o Interpretador, pela configuração por jogo do
            # DuckStation, só durante a rodada): o pior quadro, o robô e os custos medidos ficam como no console
            t_rodada = time.time()
            with (_modo_rapido() if rapido else _cpu_interpreter(label == "jogo")):
                passed, lines, reason = boot_and_collect(emu, tmp / subdir / cue_rel, seconds, required,
                                                         wait_memcard=(label == "jogo"))
            details.append(f"rodada {label}: {time.time() - t_rodada:.0f} s no emulador")
            if passed and label == "jogo":
                for m in content_markers:
                    name = m.split(":")[1].split()[0]
                    if any(m in l for l in lines):
                        continue
                    if any(f"PS1ENGINE:{name} SKIP" in l for l in lines):
                        details.append(f"{name}: SKIP neste projeto (o conteúdo que ele testa não existe aqui)")
                    else:
                        passed, reason = False, f'{name}: nem OK nem SKIP no TTY'
            if passed and label == "jogo":
                # F1 (27/10): a versão que o jogo diz no boot tem de ser a do versao.h que o build gerou
                vh = tmp / subdir / "include" / "versao.h"
                mv = re.search(r'#define JOGO_VERSAO "([^"]*)"', vh.read_text(encoding="utf-8")) if vh.exists() else None
                dita = next((l.split("PS1ENGINE:VERSAO", 1)[1].strip() for l in lines if "PS1ENGINE:VERSAO" in l), None)
                if not mv:
                    passed, reason = False, "F1: o build não gerou o include/versao.h"
                elif dita != mv.group(1):
                    passed, reason = False, f"F1: o jogo diz a versão {dita!r}, o build gerou {mv.group(1)!r}"
                else:
                    details.append(f"VERSAO: {dita} (a mesma do versao.h do build)")
            if label == "jogo":
                # a regra de FPS do PS1 (22/10): o robô de QA reprova o ponto acima do orçamento do alvo; aqui, para ler junto, o
                # pior quadro de jogo de verdade (do 240 em diante: antes são os autotestes do começo)
                try:
                    fps = json.loads((ROOT / "projects" / project / "game_flow.json").read_text(encoding="utf-8")).get("framesPerSecond", 60)
                except (OSError, ValueError):
                    fps = 60
                orc = 526 if fps == 30 else 263
                cpu = [int(m.group(2)) for l in lines for m in [re.search(r"PS1ENGINE:PERF quadro=(\d+) cpu=(\d+) linhas", l)] if m and int(m.group(1)) >= 240]
                if cpu:
                    details.append(f"FPS: alvo {fps} quadros/s ({orc} linhas); o pior quadro de jogo (do 240 em diante) custou {max(cpu)} linhas de CPU")
                details.append("CD: acelerado (o gate rápido): as TROCAS abaixo NÃO são no tempo do console" if rapido else
                               f"CD: sem aceleração na rodada (ReadSpeedup e SeekSpeedup = {CD_SEM_ACELERACAO}, configuração por jogo): as TROCAS abaixo são no tempo do console")
                # as trocas de sala (22/10): cada fase em vblanks (60 por segundo) e o pior quadro, o jogo parado na tela
                for l in lines:
                    mf = re.search(r"PS1ENGINE:TRANSFASES (para=.*)$", l)
                    if mf:
                        details.append("TROCA (fases): " + mf.group(1).strip())
                    m = re.search(r"PS1ENGINE:TRANS (de=.*)$", l)
                    if m:
                        details.append("TROCA: " + m.group(1).strip())
            details.append(f"--- {label} ---")
            details += [l for l in lines if ("PS1ENGINE:" in l and "FBDUMP" not in l and "HUDDUMP" not in l and "POINTSHOT" not in l
                                             and ("PS1ENGINE:ROBO sala=" not in l or "falhas=0" not in l)) or l.startswith("W(") or l.startswith("memory card")]
            if label == "jogo":
                for img in save_fbfull(lines, shots):  # as fotos inteiras saem mesmo se a rodada reprovar (para ver o porquê)
                    details.append(f"foto inteira (a resolução do jogo): {img}")
            if not passed:
                failed.append(f"{label}: {reason}")
            elif label == "jogo":
                for img in save_fbdump(lines, shots):
                    details.append(f"imagem da tela do jogo: {img}")
                # H3: as fotos fixas do roteiro contra as de referência (o gate rápido não compara: o tempo é outro)
                if not rapido:
                    import imagens
                    ref = ROOT / "tools" / "verify" / "referencias" / project
                    linhas_img, ruins = imagens.comparar(shots, ref, atualizar=getattr(a, "atualizar_imagens", False))
                    details += linhas_img
                    if ruins:
                        failed.append(f"jogo: a tela mudou em {', '.join(ruins)} (H3; se a mudança é de propósito, rode com --atualizar-imagens)")
                for img in save_huddump(lines, shots):
                    details.append(f"imagem da barra de vida: {img}")
                why = check_atmotest(lines)
                if why:
                    failed.append(f"jogo: {why}")
                why = check_lighttest(lines, ROOT / "projects" / project / "rooms.json")
                if why:
                    failed.append(f"jogo: {why}")
                else:
                    details.append("LIGHTTEST: a luz de cada sala no PS1 bate com a conta feita em Python a partir do rooms.json")
                why = check_pointtest(lines, ROOT / "projects" / project / "rooms.json") if any("POINTTEST sala=" in l for l in lines) else None
                if why:
                    failed.append(f"jogo: {why}")
                else:
                    details.append("POINTTEST: as luzes pontuais (postes) no PS1 batem com a conta feita em Python a partir do rooms.json")
                shot = save_pointshot(lines, shots)
                if shot:
                    details.append(f"imagem da rua com os postes: {shot}")
                robo = save_robo(lines, ROOT / "projects" / project / "cache" / "robo_qa.txt")
                if robo:
                    details.append(f"o robô de QA: {robo[1]} pontos anotados em {robo[0]} (o mapa de calor do Studio lê daqui)")
                details += orcamento_folga(lines)
    finally:
        import shutil
        shutil.rmtree(tmp, ignore_errors=True)
    if project == "MeuJogoPS1" and not a.marker and not rapido and not so_jogo:  # H5: o gate rápido fica só no jogo
        # Multi-CD (DT-119): o jogo em dois discos, trocando pela tampa no DuckStation
        ok_md, md_lines, md_reason = run_multidisc_check(emu, ROOT)
        details.append("--- multi-CD ---")
        details += md_lines
        if not ok_md:
            failed.append(md_reason)
        # a engine 2D do PS1 (item 51d): o jogo de exemplo com os autotestes
        ok_2d, d2_lines, d2_reason = run_emulator_2d(emu, ROOT)
        details.append("--- engine 2D (51d) ---")
        details += d2_lines
        if not ok_2d:
            failed.append(d2_reason)
        # o editor de personagem (item 53): o herói editado como jogador
        ok_ed, ed_lines, ed_reason = run_editor_check(emu, ROOT)
        details.append("--- editor de personagem (53) ---")
        details += ed_lines
        if not ok_ed:
            failed.append(ed_reason)
        # o Filme 3D (item 54d): a tomada de exemplo no jogador, a cena do cutscenes.json e o FILMEPS1
        ok_f3, f3_lines, f3_reason = run_filme3d_check(emu, ROOT)
        details.append("--- filme 3D (54d) ---")
        details += f3_lines
        if not ok_f3:
            failed.append(f3_reason)
    if so_jogo:
        return Result("emulator", FAIL if failed else PASS, "SÓ A RODADA DO JOGO (PS1_RODADAS=jogo; não vale como o gate emulator): "
                      + ("; ".join(failed) if failed else "o jogo dá boot e passa nos autotestes"), details)
    if failed:
        return Result("emulator", FAIL, "; ".join(failed), details)
    if rapido:
        return Result("emulator", PASS, f"{'o jogo' if project == 'MeuJogoPS1' else project} dá boot, desenha e passa nos autotestes (build limpo)", details)
    return Result("emulator", PASS, ("jogo e runtime dão boot e desenham no DuckStation (build limpo)" if project == "MeuJogoPS1"
                                      else f"{project} e runtime dão boot e desenham no DuckStation (build limpo)"), details)


def run_editor_check(emu: Path, ROOT: Path) -> tuple[bool, list[str], str]:
    """O editor de personagem (item 53) no PS1: uma cópia limpa do jogo com o jogador trocado pelo herói editado pelo
    ps1cli (o Humano pronto com o rosto subdividido, cabelo, cavanhaque e espada como peças, o bíceps engrossado, as
    cores por faixa e 3 variações de cor), reduzido às peças rígidas do PS1. O jogo tem de ler e desenhar o personagem
    (CHARTEST com as peças e os triângulos que o ps1cli disse, CHARDRAW), achar a mandíbula para o lip-sync (LIPSYNCTEST)
    e trocar a cor por faixa pela mesma conta do Studio (PALETATEST)."""
    v = sys.modules["verify"]
    make = v.find_make()
    dotnet = v.find_dotnet_with_sdk()
    cli_dll = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not (make and dotnet and cli_dll.exists()):
        return False, [], "editor de personagem: make, dotnet ou ps1cli.dll ausente (rode 'verify.py dotnet' antes)"
    tmp = v.clean_copy(["projects/MeuJogoPS1", "sdk", "engines/ps1", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    proj = tmp / "projects" / "MeuJogoPS1"
    heroi = tmp / "editor53_heroi"
    details: list[str] = []
    try:
        st = v.run([dotnet, str(cli_dll), "editor", "demo", str(heroi)])
        if st.returncode != 0 or "[EDITOR OK]" not in st.stdout:
            return False, v.tail(st.stdout + st.stderr, 10), "editor de personagem: ps1cli editor demo falhou"
        st = v.run([dotnet, str(cli_dll), "editor", "ps1", str(heroi), str(proj), "--nome", "Jogador", "--cores", "3"])
        if st.returncode != 0 or "[EDITOR OK]" not in st.stdout:
            return False, v.tail(st.stdout + st.stderr, 10), "editor de personagem: ps1cli editor ps1 falhou"
        m = re.search(r"PS1: (\d+) tri\S+, (\d+) pe\S+ com malha", st.stdout)
        if not m:
            return False, v.tail(st.stdout, 10), "editor de personagem: o ps1cli não disse os triângulos e as peças"
        tri, pecas = int(m.group(1)), int(m.group(2))
        details.append(f"editor de personagem: o herói editado como Jogador, {tri} triângulos em {pecas} peças (3 variações de cor)")
        st = v.run([dotnet, str(cli_dll), "assets", str(proj)])
        if st.returncode != 0:
            return False, details + v.tail(st.stdout + st.stderr, 10), "editor de personagem: ps1cli assets falhou"
        # 28/11/2026: como na rodada do jogo, o STACKTEST cobra a folga na pilha do jogo final do herói editado (sem os
        # autotestes); medida no build de teste, ela sobrava só 1,2 KB e qualquer autoteste novo reprovava a rodada
        # 04/12/2026: a sonda do STACKTEST de 4 KB aqui (o build de teste do herói maior fica sem pilha para a de 8 KB; a
        # rodada do jogo continua com a de 8 KB e a folga do jogo final é a mesma conta)
        # 08/12/2026: o pool de primitivas de 112 KB (eram os 128 do jogo) só aqui: com os autotestes de F51/F60/F63 o
        # texto do build de teste (685 KB) deixava 1 KB entre o _bss_end e o topo da pilha e o jogo caía logo no boot
        # (o jogo final do herói deixa 355 KB livres; a rodada do jogo continua com 128 KB)
        flags = "EXTRA_CFLAGS=-DPS1_SELFTEST_MC -DPS1_SELFTEST_GAMEPLAY -DSTACK_SONDA=4096u -DPRIM_POOL_SIZE=114688u"
        livre = _pilha_livre_do_jogo(make, proj)
        if livre is not None:
            details.append(f"editor de personagem: o jogo final deixa {livre} bytes de pilha livres")
            flags += f" -DSTACK_LIVRE_JOGO={livre}u"
        r = v.run([make, "-C", str(proj), "all", "iso", flags], env=v.build_env())
        if r.returncode != 0:
            return False, details + v.tail(r.stdout + r.stderr, 10), "editor de personagem: make all iso falhou"
        marcas = ["PS1ENGINE:CHARTEST OK", "PS1ENGINE:PALETATEST OK", "PS1ENGINE:INIMIGOCORTEST OK", "PS1ENGINE:ROSTOTEST OK", "PS1ENGINE:LIPSYNCTEST OK", "PS1ENGINE:CHARDRAW OK",
                 "PS1ENGINE:EXPRTEST OK"]  # o "expressao" do roteiro no rosto do herói editado (DT-312)
        # 12/11/2026: 240 s (eram 165): com o conteúdo de 12/11 do MeuJogoPS1 a rodada chegava ao ZONACLIPTEST e o prazo
        # acabava logo antes do CHARTEST (o mesmo build de teste da rodada do jogo, que leva ~250 s até o fim); o P32 soma
        # as leituras das duas cópias do save nos autotestes do cartão. A rodada para quando os marcadores aparecem.
        passed, lines, reason = boot_and_collect(emu, proj / "output" / "game.cue", 240, marcas)
        details += [l for l in lines if any(k in l for k in ("CHARTEST", "PALETATEST", "INIMIGOCORTEST", "ROSTOTEST", "PELETEST", "PELEVARTEST", "FOGOTEST", "ZONACLIPTEST", "BLENDTEST", "TEXLOAD", "LIPSYNCTEST", "CHARDRAW", "CHARLOADTEST", "EXPRTEST", "STACKTEST", "MEMBROTEST", "FANTASMADESENHO", "FANTASMATV", "DIVIDIDA", "TIROPECA", "QUEBRATEST"))]
        if not passed:
            return False, details, f"editor de personagem: {reason}"
        falhas = [l for l in lines if "PS1ENGINE:" in l and " FAIL" in l]
        if falhas:
            return False, details + falhas, "editor de personagem: autoteste com FAIL"
        ct = next((l for l in lines if "PS1ENGINE:CHARTEST OK" in l), "")
        if f"nome=Jogador pecas={pecas} " not in ct or f"tri={tri} " not in ct:
            return False, details, f"editor de personagem: o CHARTEST não leu o herói editado ({pecas} peças, {tri} triângulos): {ct}"
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    return True, details, ""


def run_filme3d_check(emu: Path, ROOT: Path) -> tuple[bool, list[str], str]:
    """O Filme 3D (item 54d) no PS1: uma cópia limpa do jogo com a tomada sintética do Studio (ps1cli filme3d exemplo:
    marcha no lugar, aceno, fala, a câmera do ARCore dando a volta) importada e exportada em tempo real (a cena F3D_EXEMPLO
    do cutscenes.json com o clipe f3d_exemplo no jogador, a câmera em pontos-chave, o som F3D01 e os passos). O jogo tem
    de achar o clipe no jogador e tocar na grade dos quadros de vídeo (FILMEPS1 OK), com o Q12 do console igual ao do
    Studio (FILMEQ12 OK) e a cena do motor conferida (CUTSCENETEST OK).
    31/10 (item B da captura): também o .SKEL32 (o esqueleto do Modelo 3D / FreeMoCap; aqui o andar sintético do ps1cli)
    importado como o clipe "andar" do jogador: o build tem de levar o andar de 30 quadros (não o do Studio) e o console
    tem de achar ele com laço, com os passos e sem pulo na emenda (CAPTURAPS1 OK, no build -DPS1_SELFTEST_CAPTURA).
    31/10 (DT-334): a tomada de exemplo anda 1 m (--anda 1.0: a lente e os pontos na imagem, sem a distância digitada);
    o FILMEPS1 tem de ver o corpo inteiro andar perto de 100 cm no clipe do console."""
    v = sys.modules["verify"]
    make = v.find_make()
    dotnet = v.find_dotnet_with_sdk()
    cli_dll = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not (make and dotnet and cli_dll.exists()):
        return False, [], "filme 3D: make, dotnet ou ps1cli.dll ausente (rode 'verify.py dotnet' antes)"
    tmp = v.clean_copy(["projects/MeuJogoPS1", "sdk", "engines/ps1", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    proj = tmp / "projects" / "MeuJogoPS1"
    tomada = tmp / "exemplo.psmov3d"
    andar = tmp / "andar.skel32"
    details: list[str] = []
    try:
        for passo in (["filme3d", "exemplo", str(tomada), "--anda", "1.0"],
                      ["filme3d", "importar", str(proj), str(tomada)],
                      ["filme3d", "exportar", str(proj), "exemplo", "--modo", "jogo"],
                      ["filme3d", "exemplo", str(andar), "--segundos", "1"],
                      ["filme3d", "importar", str(proj), str(andar), "--clipe", "andar"]):
            st = v.run([dotnet, str(cli_dll), *passo])
            if st.returncode != 0 or "[FILME3D OK]" not in st.stdout:
                return False, v.tail(st.stdout + st.stderr, 10), f"filme 3D: ps1cli {' '.join(passo[:2])} falhou"
            details += [l for l in st.stdout.splitlines() if l.startswith("[FILME3D OK]")]
        st = v.run([dotnet, str(cli_dll), "assets", str(proj)])
        if st.returncode != 0:
            return False, details + v.tail(st.stdout + st.stderr, 10), "filme 3D: ps1cli assets falhou"
        jogador = [l.strip() for l in st.stdout.splitlines() if "andar 30q" in l]
        if not jogador:
            return False, details + v.tail(st.stdout, 10), "filme 3D: o build não levou o andar capturado (30 quadros) no jogador"
        details.append("captura: " + jogador[0])
        r = v.run([make, "-C", str(proj), "all", "iso", "EXTRA_CFLAGS=-DPS1_SELFTEST_CAPTURA"], env=v.build_env())
        if r.returncode != 0:
            return False, details + v.tail(r.stdout + r.stderr, 10), "filme 3D: make all iso falhou"
        marcas = ["PS1ENGINE:FILMEQ12 OK", "PS1ENGINE:FILMEPS1 OK", "PS1ENGINE:CUTSCENETEST OK", "PS1ENGINE:CAPTURAPS1 OK"]
        passed, lines, reason = boot_and_collect(emu, proj / "output" / "game.cue", 120, marcas)
        details += [l for l in lines if any(k in l for k in ("FILMEQ12", "FILMEPS1", "CUTSCENETEST", "CHARTEST", "CAPTURAPS1")) or " FAIL" in l]
        if not passed:
            return False, details, f"filme 3D: {reason}"
        falhas = [l for l in lines if "PS1ENGINE:" in l and " FAIL" in l]
        if falhas:
            return False, details + falhas, "filme 3D: autoteste com FAIL"
        if not any("o clipe f3d_exemplo do jogador" in l for l in lines):
            return False, details, "filme 3D: o FILMEPS1 não tocou o clipe f3d_exemplo"
        import re
        anda = [int(m.group(1)) for l in lines if "FILMEPS1 OK" in l for m in [re.search(r"o corpo anda (-?\d+) cm", l)] if m]
        if not anda or not 85 <= anda[0] <= 115:
            return False, details, f"filme 3D: o ator devia andar ~100 cm no clipe do console (DT-334) e andou {anda[0] if anda else '?'} cm"
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    return True, details, ""


def run_multidisc_check(emu: Path, ROOT: Path) -> tuple[bool, list[str], str]:
    """Multi-CD (DT-119): uma cópia limpa do jogo com a última sala no disco 2, os discos gravados pelo Studio (ps1cli
    discos: game_disco1/2 + game.m3u) e o DISCTEST (-DPS1_SELFTEST_DISCO), com um boot por disco no DuckStation. Em cada
    disco o jogo tem de ler o DISCO.ID certo, achar só os arquivos das salas daquele disco e, pedindo o outro disco, parar
    o motor, mostrar a frase e não seguir sem a tampa abrir. A troca pela tampa em si o DuckStation não faz sozinho (a
    troca automática dele vale só para os jogos da base de dados dele; DT-150)."""
    v = sys.modules["verify"]
    make = v.find_make()
    dotnet = v.find_dotnet_with_sdk()
    cli_dll = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not (make and dotnet and cli_dll.exists()):
        return False, [], "multi-CD: make, dotnet ou ps1cli.dll ausente (rode 'verify.py dotnet' antes)"
    tmp = v.clean_copy(["projects/MeuJogoPS1", "sdk", "engines/ps1", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    proj = tmp / "projects" / "MeuJogoPS1"
    details: list[str] = []
    try:
        rooms_path = proj / "rooms.json"
        world = json.loads(rooms_path.read_text(encoding="utf-8"))
        last = max(world["rooms"], key=lambda r: r["id"])
        last["disco"] = 2
        rooms_path.write_text(json.dumps(world, ensure_ascii=False, indent=2), encoding="utf-8")
        details.append(f"multi-CD: a sala {last['id']} ({last['name']}) no disco 2, as outras no 1")
        st = v.run([dotnet, str(cli_dll), "assets", str(proj)])
        if st.returncode != 0:
            return False, details + v.tail(st.stdout + st.stderr, 10), "multi-CD: ps1cli assets falhou"
        r = v.run([make, "-C", str(proj), "all", "iso", "EXTRA_CFLAGS=-DPS1_SELFTEST_DISCO"], env=v.build_env())
        if r.returncode != 0:
            return False, details + v.tail(r.stdout + r.stderr, 10), "multi-CD: make all iso falhou"
        st = v.run([dotnet, str(cli_dll), "discos", str(proj)], env=v.build_env())
        details += [l for l in (st.stdout + st.stderr).splitlines() if l.strip()]
        out = proj / "output"
        if st.returncode != 0 or not (out / "game_disco1.cue").exists() or not (out / "game_disco2.cue").exists() or not (out / "game.m3u").exists():
            return False, details, "multi-CD: ps1cli discos não gravou os dois discos e o game.m3u"
        for disco in (1, 2):
            passed, lines, reason = boot_and_collect(emu, out / f"game_disco{disco}.cue", 90, ["PS1ENGINE:DISCTEST"])
            test = next((l for l in lines if "PS1ENGINE:DISCTEST" in l), "")
            details.append(f"disco {disco}: {test or reason}")
            if "DISCTEST OK" not in test or f"disco={disco} de 2" not in test:
                return False, details + [l for l in lines if "DISC" in l], reason or f"multi-CD: o DISCTEST do disco {disco} não deu OK"
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    return True, details, ""

# os marcadores do jogo 2D do PS1 (item 51d): os autotestes do núcleo 2D (os mesmos do PS2), a VRAM e a RAM do SPU lidas
# de volta, o save no cartão e o jogo jogado e desenhado; o 2DROBO e o 2DTELA vêm um por fase (conferidos à parte)
MARCAS_2D = ["PS1ENGINE:BOOT_OK modelo 2D"] + [f"PS1ENGINE:{n} OK" for n in (
    "2DMAPA", "2DPLATAFORMA", "2DCIMA", "2DNAVINHA", "2DLUTA", "2DPARALAXE", "2DANIM", "2DSAVE",
    "2DTEXTURA", "2DSOM", "2DCARTAO", "2DJOGO", "2DRESUMO", "MARCA")]  # MARCA: o vídeo da engine na abertura (DT-451)


def run_emulator_2d(emu: Path, ROOT: Path) -> tuple[bool, list[str], str]:
    """A engine 2D do PS1 (item 51d): uma cópia limpa do projects/MeuJogoPS1_2D (o jogo de exemplo, uma fase de cada
    gênero), o C gerado pelo ps1cli build (Jogo2dGerador), o build de teste (-DPS1_SELFTEST_2D) e o boot no DuckStation.
    Passa com todos os MARCAS_2D e um 2DROBO OK e um 2DTELA OK para cada fase do jogo2d.json (qualquer FAIL reprova)."""
    v = sys.modules["verify"]
    make = v.find_make()
    dotnet = v.find_dotnet_with_sdk()
    cli_dll = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not (make and dotnet and cli_dll.exists()):
        return False, [], "2D: make, dotnet ou ps1cli.dll ausente (rode 'verify.py dotnet' antes)"
    tmp = v.clean_copy(["projects/MeuJogoPS1_2D", "sdk", "engines/ps1", "engines/marca", "Ps1EngineStudio.sln", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    # o .sln marca a raiz: sem ele o MarcaEngine não acha o vídeo da engine (engines/marca) e o 2D sai sem a abertura
    proj = tmp / "projects" / "MeuJogoPS1_2D"
    details: list[str] = []
    try:
        fases = [json.loads((proj / "assets" / "mapas2d" / f"{f}.json").read_text(encoding="utf-8"))["nome"].upper()
                 for f in json.loads((proj / "jogo2d.json").read_text(encoding="utf-8"))["fases"]]
        st = v.run([dotnet, str(cli_dll), "build", str(proj)], env=dict(os.environ))
        if st.returncode != 0:
            return False, v.tail(st.stdout + st.stderr, 12), "2D: ps1cli build falhou"
        v.run([make, "-C", str(proj), "clean"], env=v.build_env())
        r = v.run([make, "-C", str(proj), "all", "iso", "EXTRA_CFLAGS=-DPS1_SELFTEST_2D"], env=v.build_env())
        if r.returncode != 0:
            return False, v.tail(r.stdout + r.stderr, 12), "2D: make (build de teste) falhou"
        passed, lines, reason = boot_and_collect(emu, proj / "output" / "game.cue", 180, MARCAS_2D)
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    details += [l for l in lines if "PS1ENGINE:" in l]
    for f in fases:
        for marca in ("2DROBO", "2DTELA"):
            if not any(f"PS1ENGINE:{marca} {f} OK" in l for l in lines):
                passed = False
                reason = reason or f"2D: sem {marca} OK da fase {f}"
    return passed, details, reason


def orcamento_folga(lines: list[str]) -> list[str]:
    """P4 (30/10): a folga do jogo em cada orçamento medido no console (o que o jogo declarou no certificacao.json ou o
    padrão da engine): as linhas do pior ponto do robô, a pilha livre além da sonda do STACKTEST e o espaço dos
    personagens. Só mostra; quem reprova é o próprio autoteste (ROBOTEST, STACKTEST, CHARLOADTEST)."""
    out = []
    txt = "\n".join(lines)
    m = re.search(r"ROBOTEST \w+ .*?pior=(\d+) linhas \(orcamento (\d+)\)", txt)
    if m:
        pior, orc = int(m.group(1)), int(m.group(2))
        out.append(f"ORÇAMENTO linhas do quadro (o pior ponto do robô): {pior} de {orc} (folga {orc - pior}, {100 * (orc - pior) / orc:.0f}%)")
    m = re.search(r"STACKTEST OK .*?\(de (\d+) livres\); a sonda de \d+ KB baixou o fundo para (\d+)", txt)
    if m:
        livre, fundo = int(m.group(1)), int(m.group(2))
        out.append(f"ORÇAMENTO pilha: {livre - fundo} bytes de folga além da sonda (o STACKTEST pede 16384 ou o declarado em pilha_livre_kb)")
    m = re.search(r"CHARLOADTEST \w+ .*?espaco (\d+) de (\d+) KB", txt)
    if m:
        usado, total = int(m.group(1)), int(m.group(2))
        out.append(f"ORÇAMENTO espaço dos personagens: {total} KB (do tamanho do maior grupo de uma sala; usado {usado}: cada clipe novo aumenta o espaço e tira da pilha)")
    return out


def save_robo(lines: list[str], out: Path) -> tuple[Path, int] | None:
    """As linhas do robô de QA (PS1ENGINE:ROBO sala=...) num arquivo do projeto, para o mapa de calor do Studio (52a)."""
    robo = [l[l.index("PS1ENGINE:ROBO"):] for l in lines if "PS1ENGINE:ROBO sala=" in l or "PS1ENGINE:ROBOTEST" in l]
    if not robo:
        return None
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text("\n".join(robo) + "\n", encoding="utf-8")
    return out, sum(1 for l in robo if l.startswith("PS1ENGINE:ROBO sala="))


CD_SEM_ACELERACAO = "1"


@contextlib.contextmanager
def _cpu_interpreter(on: bool):
    """DT-424: com on, o DuckStation roda a CPU no Interpretador (o tempo do console; o modo dos outros testes, o
    Recompiler sem o cache de instruções simulado, mede a CPU ~8 a 13% mais rápida) pela configuração por jogo
    (MAINEXE.ini), e a de antes volta no fim. F3 (27/10): na mesma configuração, o CD sem aceleração (ReadSpeedup e
    SeekSpeedup = 1, o valor que o settings.ini do DuckStation do usuário já tinha), para as trocas de sala medidas
    (PS1ENGINE:TRANS) serem as do console mesmo que a configuração global mude."""
    if not on:
        yield
        return
    ini = _gamesettings_ini()
    backup = ini.with_name(ini.name + ".verify-cpu")
    ini.parent.mkdir(parents=True, exist_ok=True)
    if ini.exists():
        shutil.copy2(ini, backup)
    nl = chr(10)
    ini.write_text("[CPU]" + nl + "ExecutionMode = Interpreter" + nl + nl + "[CDROM]" + nl + "ReadSpeedup = " + CD_SEM_ACELERACAO + nl
                   + "SeekSpeedup = " + CD_SEM_ACELERACAO + nl, encoding="utf-8")
    try:
        yield
    finally:
        if backup.exists():
            shutil.move(str(backup), str(ini))
        elif ini.exists():
            ini.unlink()


@contextlib.contextmanager
def _modo_rapido():
    """H5 (27/10): o gate rápido. Pela mesma configuração por jogo do DuckStation (MAINEXE.ini), a CPU no Recompilador, a
    emulação sem limite de velocidade (EmulationSpeed = 0) e o CD acelerado: o roteiro de teste anda mais depressa que o
    relógio. Os tempos medidos (o pior quadro, o robô, as trocas de sala) deixam de ser os do console."""
    ini = _gamesettings_ini()
    backup = ini.with_name(ini.name + ".verify-rapido")
    ini.parent.mkdir(parents=True, exist_ok=True)
    if ini.exists():
        shutil.copy2(ini, backup)
    nl = chr(10)
    ini.write_text("[Main]" + nl + "EmulationSpeed = 0" + nl + nl + "[CPU]" + nl + "ExecutionMode = Recompiler" + nl + nl + "[CDROM]" + nl
                   + "ReadSpeedup = 8" + nl + "SeekSpeedup = 8" + nl, encoding="utf-8")
    try:
        yield
    finally:
        if backup.exists():
            shutil.move(str(backup), str(ini))
        elif ini.exists():
            ini.unlink()


def _gamesettings_ini() -> Path:
    return Path(os.environ.get("LOCALAPPDATA", str(Path.home() / "AppData" / "Local"))) / "DuckStation" / "gamesettings" / "MAINEXE.ini"


def run_hotreload_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT):
    """Atualização ao vivo (hotreload.c + LiveSession): cópia limpa do jogo compilada no modo ao vivo, a pasta do PC
    preparada pelo `ps1cli vivo atualizar` (com um eventos.ps1s de teste) e a 1ª textura da 1ª sala trocada só na pasta
    do PC; o PCDrv ligado SÓ durante o teste pela configuração por jogo do DuckStation (MAINEXE.ini; a de antes volta);
    o jogo tem de dar HOTRELOADTEST OK (textura da pasta, versão percebida, sala e scripts recarregados)."""
    v = sys.modules["verify"]
    emu = find_duckstation()
    if not emu:
        return Result("hotreload", SKIP, "DuckStation não encontrado")
    ok, why = _settings_ok()
    if not ok:
        return Result("hotreload", SKIP, why)
    make = shutil.which("make", path=v.build_env().get("PATH"))
    dotnet = v.find_dotnet_with_sdk()
    cli_dll = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not (make and dotnet and cli_dll.exists()):
        return Result("hotreload", FAIL, "make, dotnet ou ps1cli.dll ausente (rode 'verify.py dotnet' antes)")
    tmp = v.clean_copy(["projects/MeuJogoPS1", "sdk", "engines/ps1", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    proj = tmp / "projects" / "MeuJogoPS1"
    ini = _gamesettings_ini()
    backup = ini.with_name(ini.name + ".verify-antes")
    details = []
    try:
        (proj / "eventos.ps1s").write_text("quando sinal 77\n  ligar_flag 27\n", encoding="utf-8")  # só na cópia
        env = dict(os.environ)
        st = v.run([dotnet, str(cli_dll), "assets", str(proj)], env=env)
        if st.returncode != 0:
            return Result("hotreload", FAIL, "ps1cli assets falhou", v.tail(st.stdout + st.stderr, 10))
        st = v.run([dotnet, str(cli_dll), "vivo", "atualizar", str(proj)], env=env)
        if st.returncode != 0:
            return Result("hotreload", FAIL, "ps1cli vivo atualizar falhou", v.tail(st.stdout + st.stderr, 10))
        r = v.run([make, "-C", str(proj), "all", "iso", "EXTRA_CFLAGS=-DPS1_HOTRELOAD -DPS1_SELFTEST_GAMEPLAY"], env=v.build_env())
        if r.returncode != 0:
            return Result("hotreload", FAIL, "make (modo ao vivo) falhou", v.tail(r.stdout + r.stderr, 15))
        data = (proj / "src" / "world_rooms_data.c").read_text(encoding="utf-8", errors="replace")
        m = re.search(r"s_Room0_Textures\[\d+\] = \{\s*\"([^\"]+)\"", data)
        if not m:
            return Result("hotreload", FAIL, "a 1ª sala não tem textura para o teste")
        rel = m.group(1).replace("\\\\", "\\").lstrip("\\").split(";")[0].replace("\\", "/")
        tex = proj / "build" / "vivo" / rel
        if not tex.exists():
            return Result("hotreload", FAIL, f"{rel} não está na pasta do PC (vivo atualizar não copiou)")
        b = bytearray(tex.read_bytes())
        struct.pack_into("<H", b, 22, 0x7C1F)  # cor 1 da paleta (cabeçalho 8 + bloco 12 + cor 0) = magenta
        tex.write_bytes(bytes(b))
        details.append(f"pasta do PC: {proj / 'build' / 'vivo'} (textura {rel} com a cor 1 magenta)")
        ini.parent.mkdir(parents=True, exist_ok=True)
        if ini.exists():
            shutil.copy2(ini, backup)
        ini.write_text(f"[PCDrv]\nEnabled = true\nEnableWrites = true\nRoot = {proj / 'build' / 'vivo'}\n", encoding="utf-8")
        passed, lines, reason = boot_and_collect(emu, proj / "output" / "game.cue", 120, ["PS1ENGINE:HOTRELOADTEST"])
    finally:
        if backup.exists():
            shutil.move(str(backup), str(ini))
        elif ini.exists() and "PCDrv" in ini.read_text(encoding="utf-8", errors="replace") and str(tmp) in ini.read_text(encoding="utf-8", errors="replace"):
            ini.unlink()
        shutil.rmtree(tmp, ignore_errors=True)
    hot = [l for l in lines if "HOTRELOAD" in l]
    details += hot[:6]
    if any("HOTRELOADTEST OK" in l for l in lines):
        return Result("hotreload", PASS, "o jogo leu da pasta do PC, percebeu a versão nova e recarregou sala e scripts sem reiniciar", details)
    return Result("hotreload", FAIL, reason or "HOTRELOADTEST não deu OK", details)


def run_structure_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT):
    """Estrutura do jogo (Game Director, submódulo 3): numa cópia limpa do jogo, a sala inicial do roteiro vira a 2ª
    sala do rooms.json; o build de teste tem de começar o Novo jogo nela (STARTROOMTEST OK com essa sala, e não a 1ª
    da lista) e o Continuar sem save tem de ficar apagado e não fazer nada (MENUTEST OK). A cópia também libera a
    largura 640 para o jogador (Opções → Resolução): o jogo troca para ela no meio do jogo e confere a GPU (RESTEST OK);
    a foto da tela em 640 fica em tools/verify/saida."""
    v = sys.modules["verify"]
    emu = find_duckstation()
    if not emu:
        return Result("estrutura", SKIP, "DuckStation não encontrado")
    ok, why = _settings_ok()
    if not ok:
        return Result("estrutura", SKIP, why)
    make = shutil.which("make", path=v.build_env().get("PATH"))
    dotnet = v.find_dotnet_with_sdk()
    cli_dll = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not (make and dotnet and cli_dll.exists()):
        return Result("estrutura", FAIL, "make, dotnet ou ps1cli.dll ausente (rode 'verify.py dotnet' antes)")
    tmp = v.clean_copy(["projects/MeuJogoPS1", "sdk", "engines/ps1", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    proj = tmp / "projects" / "MeuJogoPS1"
    details = []
    try:
        rooms = json.loads((proj / "rooms.json").read_text(encoding="utf-8"))
        rooms = rooms["rooms"] if isinstance(rooms, dict) else rooms
        if len(rooms) < 2:
            return Result("estrutura", FAIL, "o MeuJogoPS1 precisa de 2 salas para o teste")
        first, start = int(rooms[0]["id"]), int(rooms[1]["id"])
        flow_path = proj / "game_flow.json"
        flow = json.loads(flow_path.read_text(encoding="utf-8"))
        flow["startRoom"] = start
        flow["playerScreenWidths"] = [640]
        flow_path.write_text(json.dumps(flow, ensure_ascii=False, indent=2), encoding="utf-8")
        details.append(f"sala inicial do roteiro = {start} (a 1ª da lista é {first}); larguras para o jogador: 320 e 640")
        st = v.run([dotnet, str(cli_dll), "build", str(proj)], env=dict(os.environ))
        if st.returncode != 0:
            return Result("estrutura", FAIL, "ps1cli build falhou", v.tail(st.stdout + st.stderr, 10))
        data = (proj / "src" / "game_flow_data.c").read_text(encoding="utf-8", errors="replace")
        # a sala inicial vem logo antes da linha das opções (opt_items, brilho, música, efeitos)
        if not re.search(r"\n    %d,\n    \d+, -?\d+, \d+, \d+,\n" % start, data):
            return Result("estrutura", FAIL, "o game_flow_data.c não tem a sala inicial", [data[-200:]])
        r = v.run([make, "-C", str(proj), "clean"], env=v.build_env())
        r = v.run([make, "-C", str(proj), "all", "iso", "EXTRA_CFLAGS=-DPS1_SELFTEST_GAMEPLAY"], env=v.build_env())
        if r.returncode != 0:
            return Result("estrutura", FAIL, "make (build de teste) falhou", v.tail(r.stdout + r.stderr, 15))
        passed, lines, reason = boot_and_collect(emu, proj / "output" / "game.cue", 120, ["PS1ENGINE:STARTROOMTEST", "PS1ENGINE:RESTEST"])
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    got = [l for l in lines if "MENUTEST" in l or "STARTROOMTEST" in l or "RESTEST" in l]
    details += got[:6]
    shots = [p for p in save_fbdump(lines, ROOT / "tools" / "verify" / "saida") if "resolucao" in p.name]
    details += [f"foto da tela em 640: {p}" for p in shots]
    menu_ok = any("MENUTEST OK" in l for l in lines)
    start_ok = any("STARTROOMTEST OK" in l and f"sala={start} " in l for l in lines)
    res_ok = any("RESTEST OK" in l and "640x240" in l for l in lines)
    if menu_ok and start_ok and res_ok:
        return Result("estrutura", PASS, f"Novo jogo começou na sala inicial do roteiro ({start}), o Continuar sem save ficou apagado e a tela trocou para 640 no jogo", details)
    return Result("estrutura", FAIL, reason or "MENUTEST/STARTROOMTEST não deram OK", details)


def run_multitap_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT):
    """F52 (04/12/2026): o multitap do PS1. Numa cópia limpa do MeuJogoPS1, o build com PS1_SELFTEST_MULTITAP roda no
    DuckStation com o multitap na porta 1 (a configuração por jogo, MAINEXE.ini: [ControllerPorts] MultitapMode =
    Port1Only; a de antes volta no fim); o autoteste MULTITAPTEST tem de ver a resposta do multitap (o id 80h) e o
    controle A no buffer do jogo. A rodada principal prova o outro lado: sem o multitap, a leitura cai na comum."""
    v = sys.modules["verify"]
    emu = find_duckstation()
    if not emu:
        return Result("multitap", SKIP, "DuckStation não encontrado")
    ok, why = _settings_ok()
    if not ok:
        return Result("multitap", SKIP, why)
    make = shutil.which("make", path=v.build_env().get("PATH"))
    dotnet = v.find_dotnet_with_sdk()
    cli_dll = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not (make and dotnet and cli_dll.exists()):
        return Result("multitap", FAIL, "make, dotnet ou ps1cli.dll ausente (rode 'verify.py dotnet' antes)")
    tmp = v.clean_copy(["projects/MeuJogoPS1", "sdk", "engines/ps1", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    proj = tmp / "projects" / "MeuJogoPS1"
    ini = _gamesettings_ini()
    backup = ini.with_name(ini.name + ".verify-multitap")
    lines, reason = [], ""
    try:
        st = v.run([dotnet, str(cli_dll), "build", str(proj)], env=dict(os.environ))
        if st.returncode != 0:
            return Result("multitap", FAIL, "ps1cli build falhou", v.tail(st.stdout + st.stderr, 10))
        v.run([make, "-C", str(proj), "clean"], env=v.build_env())
        r = v.run([make, "-C", str(proj), "all", "iso", "EXTRA_CFLAGS=-DPS1_SELFTEST_MULTITAP"], env=v.build_env())
        if r.returncode != 0:
            return Result("multitap", FAIL, "make (build do multitap) falhou", v.tail(r.stdout + r.stderr, 15))
        ini.parent.mkdir(parents=True, exist_ok=True)
        if ini.exists():
            shutil.copy2(ini, backup)
        nl = chr(10)
        ini.write_text("[ControllerPorts]" + nl + "MultitapMode = Port1Only" + nl, encoding="utf-8")
        try:
            _, lines, reason = boot_and_collect(emu, proj / "output" / "game.cue", 240, ["PS1ENGINE:MULTITAPTEST"])
        finally:
            if backup.exists():
                shutil.move(str(backup), str(ini))
            elif ini.exists():
                ini.unlink()
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    got = [l for l in lines if "MULTITAPTEST" in l]
    if got and got[0].startswith("PS1ENGINE:MULTITAPTEST OK"):
        return Result("multitap", PASS, "o multitap respondeu (id 80h) e o controle A ficou no buffer do jogo", got[:2])
    return Result("multitap", FAIL, (got[0] if got else "sem a linha MULTITAPTEST") + (f" ({reason})" if reason else ""), got[:2])


def _bgr555(r: int, g: int, b: int) -> int:
    return (r >> 3) | ((g >> 3) << 5) | ((b >> 3) << 10)


def run_crash_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT):
    """C3 (27/10): a tela de erro. Numa cópia limpa do MeuJogoPS1, o build com PS1_SELFTEST_CRASH lê uma palavra num
    endereço ímpar no quadro 300; o desvio no vetor de exceção tem de mandar o erro para a tela (CRASH com a causa 4, o
    endereço ruim 80000001 e o PC dentro do jogo) e a tela tem de estar desenhada (CRASHSHOT: o fundo vermelho e a
    letra clara lidos de volta da VRAM). Antes do erro, o jogo roda 300 quadros com o desvio instalado (as interrupções
    seguem para a BIOS: o VSync conta, o CD lê)."""
    v = sys.modules["verify"]
    emu = find_duckstation()
    if not emu:
        return Result("erro", SKIP, "DuckStation não encontrado")
    ok, why = _settings_ok()
    if not ok:
        return Result("erro", SKIP, why)
    make = shutil.which("make", path=v.build_env().get("PATH"))
    dotnet = v.find_dotnet_with_sdk()
    cli_dll = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not (make and dotnet and cli_dll.exists()):
        return Result("erro", FAIL, "make, dotnet ou ps1cli.dll ausente (rode 'verify.py dotnet' antes)")
    tmp = v.clean_copy(["projects/MeuJogoPS1", "sdk", "engines/ps1", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    proj = tmp / "projects" / "MeuJogoPS1"
    details = []
    try:
        st = v.run([dotnet, str(cli_dll), "build", str(proj)], env=dict(os.environ))
        if st.returncode != 0:
            return Result("erro", FAIL, "ps1cli build falhou", v.tail(st.stdout + st.stderr, 10))
        v.run([make, "-C", str(proj), "clean"], env=v.build_env())
        r = v.run([make, "-C", str(proj), "all", "iso", "EXTRA_CFLAGS=-DPS1_SELFTEST_CRASH"], env=v.build_env())
        if r.returncode != 0:
            return Result("erro", FAIL, "make (build com o erro de propósito) falhou", v.tail(r.stdout + r.stderr, 15))
        # com a CPU no interpretador (o tempo do console, como a rodada principal): o recompilador do DuckStation guarda
        # o código já traduzido do vetor de exceção e seguia pelo salto velho da BIOS depois da troca (o console de
        # verdade lê o vetor novo depois do FlushCache)
        with _cpu_interpreter(True):
            passed, lines, reason = boot_and_collect(emu, proj / "output" / "game.cue", 90, ["PS1ENGINE:CRASHSHOT"])
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    got = [l for l in lines if "CRASH" in l]
    details += got[:6]
    inst = any("PS1ENGINE:CRASH tela de erro instalada" in l for l in lines)
    m = next((re.search(r"PS1ENGINE:CRASH causa=(\d+) epc=([0-9a-f]{8}) badvaddr=([0-9a-f]{8})", l) for l in lines
              if "PS1ENGINE:CRASH causa=" in l), None)
    s = next((re.search(r"PS1ENGINE:CRASHSHOT fundo=([0-9a-f]{4}) letra=([0-9a-f]{4})", l) for l in lines if "CRASHSHOT" in l), None)
    falhas = []
    if not inst:
        falhas.append("o jogo não disse que instalou a tela de erro")
    if not m:
        falhas.append("o erro não chegou à tela de erro (sem a linha CRASH causa=)")
    else:
        causa, epc, badv = int(m.group(1)), int(m.group(2), 16), int(m.group(3), 16)
        if causa != 4:
            falhas.append(f"a causa devia ser 4 (endereço ruim na leitura), veio {causa}")
        if badv != 0x80000001:
            falhas.append(f"o endereço ruim devia ser 80000001, veio {badv:08x}")
        if not 0x80010000 <= epc < 0x80200000:
            falhas.append(f"o PC {epc:08x} não está no programa do jogo")
    fundo_ok = _bgr555(96, 0, 0)
    letra_ok = _bgr555(248, 240, 220)
    if not s:
        falhas.append("a tela de erro não foi lida de volta (sem CRASHSHOT)")
    elif (int(s.group(1), 16) & 0x7FFF) != fundo_ok or (int(s.group(2), 16) & 0x7FFF) != letra_ok:
        falhas.append(f"a tela de erro não está desenhada: fundo {s.group(1)} (esperado {fundo_ok:04x}), letra {s.group(2)} (esperado {letra_ok:04x})")
    if not falhas:
        return Result("erro", PASS, "o erro de propósito foi para a tela de erro (causa 4, endereço 80000001, o PC no jogo) e a tela está desenhada", details)
    return Result("erro", FAIL, "; ".join(falhas) + (f" ({reason})" if reason else ""), details)


def _com_pcdrv(vivo: Path):
    """O PCDrv do DuckStation ligado na pasta vivo só durante o bloco (a configuração do jogo; a de antes volta)."""
    ini = _gamesettings_ini()
    backup = ini.with_name(ini.name + ".verify-antes")

    class _Ctx:
        def __enter__(self):
            ini.parent.mkdir(parents=True, exist_ok=True)
            if ini.exists():
                shutil.copy2(ini, backup)
            ini.write_text(f"[PCDrv]\nEnabled = true\nEnableWrites = true\nRoot = {vivo}\n", encoding="utf-8")

        def __exit__(self, *exc):
            if backup.exists():
                shutil.move(str(backup), str(ini))
            elif ini.exists() and str(vivo) in ini.read_text(encoding="utf-8", errors="replace"):
                ini.unlink()
            return False
    return _Ctx()


PARTIDA_PROVA_QUADROS = 7000  # P2: acima do limite da fita 1 (6000): prova os pedaços


def run_partida_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT):
    """P2 (30/10): a partida completa. 1) A prova da fita em pedaços: no jogo de exemplo, a esteira grava 7000 quadros
    (acima do limite da fita 1) na pasta do PC aos pedaços, e o build de repetição com o PCDrv lê do PC aos pedaços e
    chega ao mesmo estado (REPLAYTEST OK, "de=PC"). 2) Com a fita da partida inteira do jogo (projects/<Jogo>/fitas/
    partida_completa.fita), o jogo repetido chega à tela do final (PARTIDA final), no mesmo estado (REPLAYTEST OK), e o
    p95 de cada sala fica no orçamento (P4: o linhas_quadro do certificacao.json, ou o do alvo de FPS). Sem a fita: SKIP
    (grave a partida inteira uma vez: docs/GRAVAR_E_REPETIR.md)."""
    v = sys.modules["verify"]
    emu = find_duckstation()
    if not emu:
        return Result("partida", SKIP, "DuckStation não encontrado")
    ok, why = _settings_ok()
    if not ok:
        return Result("partida", SKIP, why)
    make = shutil.which("make", path=v.build_env().get("PATH"))
    if not make:
        return Result("partida", FAIL, "make ausente")
    sys.path.insert(0, str(ROOT / "tools" / "verify"))
    import vblank_chart  # noqa: E402
    details = []
    # 1) a prova da fita em pedaços, no jogo de exemplo
    tmp = v.clean_copy(["projects/MeuJogoPS1", "sdk", "engines/ps1", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    proj = tmp / "projects" / "MeuJogoPS1"
    vivo = proj / "build" / "vivo"
    try:
        r = v.run([make, "-C", str(proj), "all", "iso",
                   f"EXTRA_CFLAGS=-DPS1_HOTRELOAD -DPS1_RECORD -DPS1_SELFTEST_GAMEPLAY -DTAPE_TESTE_QUADROS={PARTIDA_PROVA_QUADROS}u"], env=v.build_env())
        if r.returncode != 0:
            return Result("partida", FAIL, "make (gravação longa) falhou", v.tail(r.stdout + r.stderr, 15))
        vivo.mkdir(parents=True, exist_ok=True)
        with _com_pcdrv(vivo):
            _, rec, reason = boot_and_collect(emu, proj / "output" / "game.cue", 600, ["PS1ENGINE:TAPE gravada"])
        details += [l for l in rec if "TAPE gravada" in l][:1]
        fita = vivo / "FITA.BIN"
        if not fita.exists() or fita.read_bytes()[:8] != b"PS1FITA2":
            return Result("partida", FAIL, reason or "a gravação longa não gravou a fita 2 (PS1FITA2) na pasta do PC", details)
        cab = fita.read_bytes()[:24]
        quadros, trechos = int.from_bytes(cab[8:12], "little"), int.from_bytes(cab[20:24], "little")
        details.append(f"a fita longa: {quadros} quadros em {trechos} trechos ({fita.stat().st_size} bytes; a fita 1 teria {24 + 12 * quadros})")
        v.run([make, "-C", str(proj), "clean"], env=v.build_env())
        r = v.run([make, "-C", str(proj), "all", "iso", "EXTRA_CFLAGS=-DPS1_HOTRELOAD -DPS1_REPLAY -DPS1_SELFTEST_GAMEPLAY"], env=v.build_env())
        if r.returncode != 0:
            return Result("partida", FAIL, "make (repetição pelo PC) falhou", v.tail(r.stdout + r.stderr, 15))
        with _com_pcdrv(vivo):
            _, rep, reason = boot_and_collect(emu, proj / "output" / "game.cue", 600, ["PS1ENGINE:REPLAYTEST"])
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    details += [l.strip() for l in rep if "TAPE repetindo" in l or "REPLAYTEST" in l][:3]
    prova = any("REPLAYTEST OK" in l for l in rep) and any("de=PC" in l for l in rep) and quadros >= PARTIDA_PROVA_QUADROS
    if not prova:
        return Result("partida", FAIL, reason or "a fita longa não foi repetida do PC com o mesmo estado (REPLAYTEST)", details)
    details.append(f"a fita em pedaços: {quadros} quadros gravados e repetidos pelo PC com o mesmo estado")
    # 2) a partida inteira do jogo
    jogo = ROOT / "projects" / a.project
    fita_jogo = jogo / "fitas" / "partida_completa.fita"
    if not fita_jogo.exists():
        return Result("partida", SKIP, f"a fita em pedaços está provada; falta a partida inteira de {a.project} "
                      f"(grave uma vez e salve como fitas/partida_completa.fita: docs/GRAVAR_E_REPETIR.md)", details)
    cab = fita_jogo.read_bytes()[:24]
    total = int.from_bytes(cab[8:12], "little")
    tmp = v.clean_copy([f"projects/{a.project}", "sdk", "engines/ps1", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    proj = tmp / "projects" / a.project
    vivo = proj / "build" / "vivo"
    try:
        r = v.run([make, "-C", str(proj), "all", "iso", "EXTRA_CFLAGS=-DPS1_HOTRELOAD -DPS1_REPLAY"], env=v.build_env())
        if r.returncode != 0:
            return Result("partida", FAIL, "make (repetição da partida) falhou", v.tail(r.stdout + r.stderr, 15), )
        vivo.mkdir(parents=True, exist_ok=True)
        shutil.copy2(fita_jogo, vivo / "FITA.BIN")
        with _com_pcdrv(vivo):
            _, lines, reason = boot_and_collect(emu, proj / "output" / "game.cue", int(total / 60 * 1.5) + 300, ["PS1ENGINE:REPLAYTEST"])
        orc = 526
        flow = (proj / "src" / "game_flow_data.c").read_text(encoding="utf-8", errors="replace")
        m = re.search(r"g_OrcamentoLinhas = (\d+);", flow)
        if m and int(m.group(1)) > 0:
            orc = int(m.group(1))
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    salas = vblank_chart.por_sala(vblank_chart.parse(lines))
    final = [l.strip() for l in lines if "PARTIDA final" in l]
    replay_ok = any("REPLAYTEST OK" in l for l in lines)
    details += final[:1] + [l.strip() for l in lines if "REPLAYTEST" in l][:1]
    acima = []
    for s, d in salas.items():
        details.append(f"sala {s}: {d['quadros']} quadros, p95 {d['p95']}, pior {d['pior']} linhas (orçamento {orc})")
        if d["p95"] > orc:
            acima.append(s)
    if not replay_ok:
        return Result("partida", FAIL, reason or "a partida repetida não chegou ao estado gravado (REPLAYTEST)", details)
    if not final:
        return Result("partida", FAIL, "a partida repetida não chegou à tela do final (a fita acaba antes?)", details)
    if acima:
        return Result("partida", FAIL, f"o p95 passou do orçamento ({orc} linhas) nas salas {acima}", details)
    return Result("partida", PASS, f"a partida inteira de {a.project} ({total} quadros) chegou ao final no mesmo estado, "
                  f"com o p95 de cada sala no orçamento ({orc} linhas)", details)


def run_tape_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT):
    """Gravar e repetir partida (tape.c): numa cópia limpa, o build de gravação (PS1_HOTRELOAD + PS1_RECORD + esteira)
    roda no DuckStation com o PCDrv ligado só durante o teste e grava a fita na pasta do PC no quadro 600; a fita vai
    para o CD do build de repetição (PS1_REPLAY + esteira), que tem de chegar ao mesmo estado (REPLAYTEST OK). O custo
    de cada quadro da repetição vira o gráfico tools/verify/saida/fita_grafico.html."""
    v = sys.modules["verify"]
    emu = find_duckstation()
    if not emu:
        return Result("fita", SKIP, "DuckStation não encontrado")
    ok, why = _settings_ok()
    if not ok:
        return Result("fita", SKIP, why)
    make = shutil.which("make", path=v.build_env().get("PATH"))
    if not make:
        return Result("fita", FAIL, "make ausente")
    tmp = v.clean_copy(["projects/MeuJogoPS1", "sdk", "engines/ps1", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    proj = tmp / "projects" / "MeuJogoPS1"
    vivo = proj / "build" / "vivo"
    ini = _gamesettings_ini()
    backup = ini.with_name(ini.name + ".verify-antes")
    details = []
    try:
        r = v.run([make, "-C", str(proj), "all", "iso", "EXTRA_CFLAGS=-DPS1_HOTRELOAD -DPS1_RECORD -DPS1_SELFTEST_GAMEPLAY"], env=v.build_env())
        if r.returncode != 0:
            return Result("fita", FAIL, "make (gravação) falhou", v.tail(r.stdout + r.stderr, 15))
        vivo.mkdir(parents=True, exist_ok=True)
        ini.parent.mkdir(parents=True, exist_ok=True)
        if ini.exists():
            shutil.copy2(ini, backup)
        ini.write_text(f"[PCDrv]\nEnabled = true\nEnableWrites = true\nRoot = {vivo}\n", encoding="utf-8")
        try:
            _, rec_lines, reason = boot_and_collect(emu, proj / "output" / "game.cue", 150, ["PS1ENGINE:TAPE gravada"])
        finally:
            if backup.exists():
                shutil.move(str(backup), str(ini))
            elif ini.exists() and str(tmp) in ini.read_text(encoding="utf-8", errors="replace"):
                ini.unlink()
        rec = [l for l in rec_lines if "TAPE gravada" in l]
        details += rec[:1]
        tape = vivo / "FITA.BIN"
        if not tape.exists():
            return Result("fita", FAIL, reason or "a gravação não gravou FITA.BIN na pasta do PC", details)
        shutil.copy2(tape, proj / "cd" / "FITA.BIN")
        shutil.copy2(tape, proj / "cd" / "DEMO.BIN")  # item 58, 4b: a mesma fita como a demonstração
        details.append(f"fita: {tape.stat().st_size} bytes")
        v.run([make, "-C", str(proj), "clean"], env=v.build_env())
        r = v.run([make, "-C", str(proj), "all", "iso", "EXTRA_CFLAGS=-DPS1_REPLAY -DPS1_SELFTEST_GAMEPLAY"], env=v.build_env())
        if r.returncode != 0:
            return Result("fita", FAIL, "make (repetição) falhou", v.tail(r.stdout + r.stderr, 15))
        _, rep_lines, reason = boot_and_collect(emu, proj / "output" / "game.cue", 150, ["PS1ENGINE:REPLAYTEST"])
        # o modo demonstração (item 58, 4b): o build normal toca o DEMO.BIN (no teste, a partir do 1º quadro) e tem de
        # chegar ao mesmo estado da gravação (DEMOTEST)
        v.run([make, "-C", str(proj), "clean"], env=v.build_env())
        r = v.run([make, "-C", str(proj), "all", "iso", "EXTRA_CFLAGS=-DPS1_DEMO_SELFTEST -DPS1_SELFTEST_GAMEPLAY"], env=v.build_env())
        if r.returncode != 0:
            return Result("fita", FAIL, "make (demonstração) falhou", v.tail(r.stdout + r.stderr, 15))
        _, demo_lines, demo_reason = boot_and_collect(emu, proj / "output" / "game.cue", 150, ["PS1ENGINE:DEMOTEST"])
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    sys.path.insert(0, str(ROOT / "tools" / "verify"))
    import vblank_chart  # noqa: E402
    rows = vblank_chart.parse(rep_lines)
    out = ROOT / "tools" / "verify" / "saida" / "fita_grafico.html"
    if rows:
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_text(vblank_chart.render(rows, "Partida repetida (gate fita)"), encoding="utf-8")
        sm = vblank_chart.summary(rows)
        details.append(f"gráfico: {out} ({sm['quadros']} quadros; CPU média {sm['media']}, p95 {sm['p95']}, máx {sm['maximo']}; "
                       f"{sm['acima_1_vsync']} acima de 1 VSync)")
    details += [l for l in rep_lines if "REPLAYTEST" in l or "TAPE repetindo" in l][:3]
    details += [l for l in demo_lines if "DEMOTEST" in l or "PS1ENGINE:DEMO " in l][:3]
    if not any("DEMOTEST OK" in l for l in demo_lines):
        return Result("fita", FAIL, demo_reason or "a demonstração (DEMO.BIN) não chegou ao estado gravado (DEMOTEST)", details)
    if any("REPLAYTEST OK" in l for l in rep_lines) and rows:
        return Result("fita", PASS, "a partida gravada foi repetida com o mesmo estado (e como demonstração), e o gráfico por quadro foi gerado", details)
    return Result("fita", FAIL, reason or "REPLAYTEST não deu OK", details)


def resumo_sala(lines: list[str], sala: int) -> tuple[list[str], int, int, int]:
    """O gate rápido por sala: as linhas do robô naquela sala viram o resumo (o pior ponto com e sem a lanterna e os
    pontos acima do orçamento). Devolve (linhas do resumo, pontos, falhas, orçamento)."""
    orc = 0
    m = next((re.search(r"SALATEST sala=\d+ lanterna=(\d) orcamento=(\d+)", l) for l in lines if "SALATEST sala=" in l), None)
    lanterna = bool(m and m.group(1) == "1")
    if m:
        orc = int(m.group(2))
    pontos, falhas, piores = 0, 0, []
    for l in lines:
        r = re.search(r"PS1ENGINE:ROBO sala=(\d+) x=(-?\d+) z=(-?\d+) linhas=(\d+)(?: sem_lanterna=(\d+))? falhas=(\d+)(.*)", l)
        if not r or int(r.group(1)) != sala:
            continue
        n = int(r.group(6))
        falhas += n
        if r.group(4) == "0" and n:  # spawn, interação ou porta sem lugar: não é ponto medido
            piores.append((0, 0, int(r.group(2)), int(r.group(3)), r.group(7).strip()))
            continue
        pontos += 1
        sem = int(r.group(5)) if r.group(5) else int(r.group(4))
        piores.append((int(r.group(4)), sem, int(r.group(2)), int(r.group(3)), r.group(7).strip()))
    out = []
    medidos = [p for p in piores if p[0] > 0]
    if medidos:
        pior = max(medidos)
        txt = f"pior ponto: {pior[0]} linhas" + (f" com a lanterna ({pior[1]} sem)" if lanterna else "")
        out.append(f"{txt} em x={pior[2] / 1024:.1f} m z={pior[3] / 1024:.1f} m; orçamento {orc} (folga {orc - pior[0]})")
    for p in sorted(medidos, reverse=True)[:5]:
        out.append(f"  x={p[2] / 1024:5.1f} m z={p[3] / 1024:5.1f} m: {p[0]} linhas" + (f" ({p[1]} sem a lanterna)" if lanterna else "")
                   + (f" {p[4]}" if p[4] else ""))
    out += [f"  x={p[2] / 1024:.1f} m z={p[3] / 1024:.1f} m: {p[4]}" for p in piores if p[0] == 0]
    # R5 (01/11): os pedaços na tela jogados fora perto da câmera (o buraco), em todos os pontos e não só nos 5 piores
    buracos = [(int(b.group(1)), p) for p in medidos if (b := re.search(r"perdidos=(\d+)", p[4]))]
    if buracos:
        com = [b for b in buracos if b[0] > 0]
        txt = f"buracos perto da câmera (pedaços na tela jogados fora): {len(com)} de {len(buracos)} pontos"
        if com:
            n, p = max(com)
            txt += f", o pior {n} em x={p[2] / 1024:.1f} m z={p[3] / 1024:.1f} m"
        out.append(txt)
    return out, pontos, falhas, orc


def pior_ponto_sala(lines: list[str], sala: int) -> dict | None:
    """QH5 (12/11/2026): o pior ponto medido pelo robô na sala (as linhas com e sem a lanterna e onde), ou None."""
    pior = None
    for l in lines:
        r = re.search(r"PS1ENGINE:ROBO sala=(\d+) x=(-?\d+) z=(-?\d+) linhas=(\d+)(?: sem_lanterna=(\d+))? falhas=(\d+)", l)
        if not r or int(r.group(1)) != sala or r.group(4) == "0":
            continue
        com = int(r.group(4))
        sem = int(r.group(5)) if r.group(5) else com
        if pior is None or com > pior["comLanterna"]:
            pior = {"comLanterna": com, "semLanterna": sem, "x": round(int(r.group(2)) / 1024, 1), "z": round(int(r.group(3)) / 1024, 1)}
    return pior


ORCAMENTO_MEDIDO = "orcamento_medido.json"


def gravar_orcamento_medido(proj_dir: Path, sala: int, pior: dict, pontos: int) -> Path:
    """QH5: o pior ponto da sala no orcamento_medido.json do projeto (a certificação e o gate orcamento leem). Uma entrada
    por sala, trocada a cada rodada do gate de sala; as rodadas só de medida (PS1_SALA_CFLAGS) não gravam."""
    caminho = proj_dir / ORCAMENTO_MEDIDO
    dados = {}
    if caminho.exists():
        try:
            dados = json.loads(caminho.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            dados = {}
    salas = dados.get("salas") if isinstance(dados.get("salas"), dict) else {}
    salas[str(sala)] = {**pior, "pontos": pontos, "data": time.strftime("%Y-%m-%d")}
    dados = {"sobre": "o pior ponto do robô de cada sala no gate de sala (verify.py sala), em linhas do quadro", "salas": dict(sorted(salas.items(), key=lambda kv: int(kv[0])))}
    caminho.write_text(json.dumps(dados, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return caminho


def _sincronizar(dest: Path, subdirs: list[str], ROOT: Path) -> None:
    """A cópia do gate rápido fica entre as rodadas (a pasta de build e os .o junto): só o que mudou é copiado de novo,
    então o make recompila só o que mudou."""
    out = subprocess.run(["git", "ls-files", "--cached", "--others", "--exclude-standard", "-z", "--", *subdirs], cwd=ROOT,
                         capture_output=True, text=True)
    if out.returncode != 0:
        raise RuntimeError("git ls-files falhou: " + out.stderr.strip())
    # 12/11/2026 (QH2a): o arquivo copiado ganha a data de agora e o que a origem tinha fica num registro à parte. Com o
    # copy2 (a data da origem), um .c ou .h novo chegava mais velho que o .o da rodada anterior e o make não recompilava:
    # a rota ligou um impact.o antigo sem o Impact_DrawCabo ("undefined reference")
    registro_path = dest / ".sincronizado.json"
    try:
        registro = json.loads(registro_path.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        registro = {}
    for rel in filter(None, out.stdout.split("\0")):
        src = ROOT / rel
        if not src.is_file():
            continue
        dst = dest / rel
        st = src.stat()
        marca = [st.st_size, int(st.st_mtime)]
        if dst.exists() and registro.get(rel) == marca:
            continue
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(src, dst)
        registro[rel] = marca
    dest.mkdir(parents=True, exist_ok=True)
    registro_path.write_text(json.dumps(registro), encoding="utf-8")


def run_sala_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT):
    """O gate rápido por sala (31/10): o jogo compilado com -DPS1_SELFTEST_SALA=<id> entra direto na sala, passa o robô
    de QA só nela (cada ponto sem e com a lanterna, se o roteiro tem lanterna) e para. A CPU no tempo do console (o
    Interpretador, como a rodada do gate emulator), então as linhas são as do console. Serve para medir enquanto se
    monta a sala; NÃO aprova commit (o commit continua pedindo o gate emulator inteiro)."""
    v = sys.modules["verify"]
    emu = find_duckstation()
    if emu is None:
        return Result("sala", SKIP, "DuckStation não encontrado")
    ok, why = _settings_ok()
    if not ok:
        return Result("sala", SKIP, why)
    project = getattr(a, "project", None) or "MeuJogoPS1"
    rooms_json = ROOT / "projects" / project / "rooms.json"
    if not rooms_json.exists():
        return Result("sala", FAIL, f"projects/{project}/rooms.json não existe")
    rooms = json.loads(rooms_json.read_text(encoding="utf-8"))
    rooms = rooms["rooms"] if isinstance(rooms, dict) else rooms
    ids = [int(r["id"]) for r in rooms]
    sala = getattr(a, "sala", None)
    if sala is None or sala not in ids:
        return Result("sala", FAIL, f"diga a sala com --sala (as do {project}: {', '.join(map(str, ids))})")
    make = v.find_make()
    dotnet = v.find_dotnet_with_sdk()
    cli_dll = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not (make and v.find_mips_bin() and dotnet and cli_dll.exists()):
        return Result("sala", FAIL, "make, mipsel-none-elf-gcc, dotnet ou ps1cli.dll ausente (rode 'verify.py dotnet' antes)")
    import tempfile
    base = Path(tempfile.gettempdir()) / "ps1sala" / project
    details = []
    t0 = time.time()
    _sincronizar(base, [f"projects/{project}", "sdk", "engines/ps1", "tools/elf2exe.exe", "tools/cdrom_master.py"], ROOT)
    proj = base / "projects" / project
    env = dict(os.environ)
    sound_lib = _sound_library(ROOT)
    if sound_lib:
        env["PS1_SOUND_LIBRARY"] = str(sound_lib)
    if (ROOT / "biblioteca" / "samplers").is_dir():
        env["PS1_SAMPLER_LIBRARY"] = str(ROOT / "biblioteca" / "samplers")
    st = v.run([dotnet, str(cli_dll), "assets", str(proj)], env=env)
    if st.returncode != 0:
        return Result("sala", FAIL, "ps1cli assets falhou", v.tail(st.stdout + st.stderr, 10))
    # o main.o depende do número da sala (a opção do compilador): o make não vê a troca, então ele sai antes
    (proj / "build" / "main.o").unlink(missing_ok=True)
    # 10/11/2026: as opções de medida (PS1_SALA_CFLAGS, como o FLASH_ABL) valem para todos os arquivos: mudou, recompila
    # tudo (sem isto o room_render.o da rodada anterior ficava e a medida por eliminação saía igual)
    # 11/11/2026: a marca guarda todas as opções do build (o modo de sala, a foto e as de medida): um build da mesma cópia
    # com outras opções (à mão, o do jogo final) deixava objetos sem as funções do modo de sala
    extra = ("-DPS1_SELFTEST_GAMEPLAY -DPS1_SELFTEST_SALA " + ("-DPS1_FOTO_SALA " if os.environ.get("PS1_FOTO_SALA", "") == "1" else "")
             + os.environ.get('PS1_SALA_CFLAGS', '')).strip()
    marca = proj / "build" / "sala_cflags.txt"
    if (marca.read_text(encoding="utf-8") if marca.exists() else "") != extra:
        for o in (proj / "build").glob("*.o"):
            o.unlink(missing_ok=True)
        marca.parent.mkdir(parents=True, exist_ok=True)
        marca.write_text(extra, encoding="utf-8")
    foto = os.environ.get("PS1_FOTO_SALA", "") == "1"  # 11/11/2026: a foto inteira da sala, dos 4 lados (sala_<jogo>_<sala>_lado<k>.png)
    r = v.run([make, "-C", str(proj), "all", "iso", f"EXTRA_CFLAGS=-DPS1_SELFTEST_GAMEPLAY -DPS1_SELFTEST_SALA={sala} {'-DPS1_FOTO_SALA ' if foto else ''}{os.environ.get('PS1_SALA_CFLAGS', '')}".strip()], env=v.build_env())
    if r.returncode != 0:
        return Result("sala", FAIL, "make all iso falhou", v.tail(r.stdout + r.stderr, 15))
    details.append(f"preparo (cópia, assets e build): {time.time() - t0:.0f} s; a cópia fica em {base}")
    t1 = time.time()
    with _cpu_interpreter(True):
        passed, lines, reason = boot_and_collect(emu, proj / "output" / "game.cue", max(a.seconds, 240) + (420 if foto else 0), ["PS1ENGINE:SALATEST FIM"])
    details.append(f"rodada no emulador: {time.time() - t1:.0f} s (CPU no tempo do console)")
    # 10/11/2026: o TTY inteiro da rodada fica em tools/verify/saida (sem ele, um autoteste que falha antes do robô não
    # deixava nenhum número para achar a causa)
    saida = ROOT / "tools" / "verify" / "saida"
    saida.mkdir(parents=True, exist_ok=True)
    (saida / f"sala_{project}_{sala}.log").write_text(chr(10).join(lines), encoding="utf-8")
    details.append(f"o TTY da rodada: tools/verify/saida/sala_{project}_{sala}.log")
    if foto:
        pasta = saida / f"fotos_sala_{project}_{sala}"
        for img in save_fbfull(lines, pasta):
            q = int(re.findall(r"(\d+)", img.stem)[-1])
            if q >= 9100:
                final = saida / f"sala_{project}_{sala}_lado{q - 9100}.png"
                final.write_bytes(img.read_bytes())
                details.append(f"foto inteira da sala: {final}")
    resumo, pontos, falhas, orc = resumo_sala(lines, sala)
    details += resumo
    # QH5 (12/11/2026): o pior ponto vai para o orcamento_medido.json do projeto (o original, não a cópia), menos nas
    # rodadas só de medida (PS1_SALA_CFLAGS, como o FLASH_ABL), que não são o jogo de verdade
    pior = pior_ponto_sala(lines, sala)
    # (o robô chegou ao fim da sala: a rodada com pontos acima do orçamento também grava, é ela que o orçamento precisa ver)
    if pior and any("SALATEST FIM" in l for l in lines) and not os.environ.get("PS1_SALA_CFLAGS", "").strip():
        details.append(f"o pior ponto gravado em {gravar_orcamento_medido(ROOT / 'projects' / project, sala, pior, pontos)}")
    if pontos == 0 or (not passed and not falhas):
        return Result("sala", FAIL, f"MEDIDA da sala {sala}: " + (reason or "o robô não mediu nenhum ponto"), details)
    if falhas:
        return Result("sala", FAIL, f"MEDIDA da sala {sala} (não aprova commit): {pontos} pontos, {falhas} falhas (acima de {orc} linhas ou colisão)", details)
    return Result("sala", PASS, f"MEDIDA da sala {sala} (não aprova commit): {pontos} pontos dentro do orçamento de {orc} linhas", details)


def run_rota_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT):
    """M4 (03/11): o piloto da rota. O jogo compilado com -DPS1_SELFTEST_ROTA joga a partida sozinho pela rota do
    include/rota_data.h do projeto (andar, examinar, pegar, passar as portas; as cenas inteiras e 4 s em cada mensagem),
    no passo normal e com a CPU no tempo do console (o Interpretador). Aprova se chega ao ROTA FIM (a flag do fim do
    roteiro) sem travar e sem quadro acima do orçamento; o tempo da rota sai no resultado (o do primeiro jogador é 2 a 3
    vezes ele: só o usuário mede jogando)."""
    v = sys.modules["verify"]
    emu = find_duckstation()
    if emu is None:
        return Result("rota", SKIP, "DuckStation não encontrado")
    ok, why = _settings_ok()
    if not ok:
        return Result("rota", SKIP, why)
    project = getattr(a, "project", None) or "ValeDoEspinho"
    if not (ROOT / "projects" / project / "include" / "rota_data.h").exists():
        return Result("rota", SKIP, f"projects/{project}/include/rota_data.h não existe (o projeto não tem rota)")
    make = v.find_make()
    dotnet = v.find_dotnet_with_sdk()
    cli_dll = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not (make and v.find_mips_bin() and dotnet and cli_dll.exists()):
        return Result("rota", FAIL, "make, mipsel-none-elf-gcc, dotnet ou ps1cli.dll ausente (rode 'verify.py dotnet' antes)")
    import re
    import tempfile
    base = Path(tempfile.gettempdir()) / "ps1rota" / project
    details = []
    t0 = time.time()
    _sincronizar(base, [f"projects/{project}", "sdk", "engines/ps1", "tools/elf2exe.exe", "tools/cdrom_master.py"], ROOT)
    proj = base / "projects" / project
    env = dict(os.environ)
    sound_lib = _sound_library(ROOT)
    if sound_lib:
        env["PS1_SOUND_LIBRARY"] = str(sound_lib)
    if (ROOT / "biblioteca" / "samplers").is_dir():
        env["PS1_SAMPLER_LIBRARY"] = str(ROOT / "biblioteca" / "samplers")
    st = v.run([dotnet, str(cli_dll), "assets", str(proj)], env=env)
    if st.returncode != 0:
        return Result("rota", FAIL, "ps1cli assets falhou", v.tail(st.stdout + st.stderr, 10))
    (proj / "build" / "main.o").unlink(missing_ok=True)  # a opção do compilador mudou: o make não vê
    r = v.run([make, "-C", str(proj), "all", "iso", "EXTRA_CFLAGS=-DPS1_SELFTEST_ROTA"], env=v.build_env())
    if r.returncode != 0:
        return Result("rota", FAIL, "make all iso falhou", v.tail(r.stdout + r.stderr, 15))
    details.append(f"preparo (cópia, assets e build): {time.time() - t0:.0f} s; a cópia fica em {base}")
    t1 = time.time()
    with _cpu_interpreter(True):
        passed, lines, reason = boot_and_collect(emu, proj / "output" / "game.cue", max(a.seconds, 3000),
                                                 ["PS1ENGINE:ROTA ACABOU"])
    details.append(f"rodada no emulador: {time.time() - t1:.0f} s (CPU no tempo do console)")
    details += [l for l in lines if "PS1ENGINE:ROTA" in l]
    fim = [l for l in lines if "PS1ENGINE:ROTA FIM" in l or "PS1ENGINE:ROTA TRAVOU" in l or "PS1ENGINE:ROTA FIM SEM" in l]
    if not fim:
        return Result("rota", FAIL, "a rota não acabou: " + (reason or "sem o ROTA FIM no TTY"), details)
    m = re.search(r"ROTA FIM passos=(\d+)/(\d+) tempo=(\d+) s \((\S+)\) pior=(\d+) orcamento=(\d+)", fim[-1])
    if not m:
        return Result("rota", FAIL, "a rota travou: " + fim[-1].split("PS1ENGINE:", 1)[-1], details)
    passos, total, seg, mmss, pior, orc = m.group(1), m.group(2), int(m.group(3)), m.group(4), int(m.group(5)), int(m.group(6))
    # regra 16 do CLAUDE.md (07/11/2026): nos jogos de PS1 a 30 fps, um quadro caro é aceito; reprova o segundo abaixo de
    # 26 fps em alguma sala (o fps_min do ROTA PIOR, quando o jogo o manda)
    # ES7 (28/11/2026): o pior segundo de cada sala vem com a posição do jogador nele (o mapa de calor da rota)
    fps = [(int(s), float(f), (px or "?") + "," + (pz or "?"))
           for s, f, px, pz in re.findall(r"ROTA PIOR sala=(\d+) .*fps_min=(\d+\.\d)(?: em \((-?\d+),(-?\d+)\))?", "\n".join(lines))]
    if fps:
        ruins = [f"sala {s}: {f:.1f} fps em ({p})" for s, f, p in fps if 0 < f < 26.0]
        texto = ", ".join(f"sala {s} {f:.1f} em ({p})" for s, f, p in fps)
        if ruins:
            return Result("rota", FAIL, f"a rota acabou em {mmss}, mas houve segundo abaixo de 26 fps ({'; '.join(ruins)})", details)
        return Result("rota", PASS, f"a rota inteira ({passos} de {total} passos) em {mmss}; o pior segundo de cada sala: {texto} fps (o mínimo é 26)", details)
    if pior > orc:
        return Result("rota", FAIL, f"a rota acabou em {mmss}, mas o pior quadro passou do orçamento ({pior} de {orc} linhas)", details)
    return Result("rota", PASS, f"a rota inteira ({passos} de {total} passos) em {mmss} ({seg} s), o pior quadro em {pior} de {orc} linhas", details)
