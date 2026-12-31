#!/usr/bin/env python3
"""
tools/verify/verify.py - Esteira de verificação honesta da Vektor Engine.

Princípios (ver PLANO_DE_CORRECAO.md, seção 0.3 e F1):
  * Cada verificação devolve PASS, FAIL ou SKIP.
  * SKIP (ferramenta ausente) NUNCA conta como aprovação: `all` falha se houver
    SKIP, a não ser que --allow-skip seja passado explicitamente.
  * Builds rodam numa cópia limpa (somente arquivos versionados ou não ignorados
    pelo git) em pasta temporária, para que binários antigos não valham como prova.

Uso:
  python tools/verify/verify.py <subcomando> [<subcomando> ...] [--json] [--allow-skip]
  Subcomandos: dotnet, runtime, game, iso, assets, emulator, antifake, ps2, docs, auditoria, depurador, all (ver GATES.md)
"""

from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import time
from dataclasses import dataclass, field
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PASS, FAIL, SKIP = "PASS", "FAIL", "SKIP"


@dataclass
class Result:
    name: str
    status: str
    summary: str
    details: list[str] = field(default_factory=list)


# --------------------------------------------------------------------------- #
# Ambiente / ferramentas
# --------------------------------------------------------------------------- #

def _localappdata() -> Path:
    return Path(os.environ.get("LOCALAPPDATA", str(Path.home() / "AppData" / "Local")))


def find_mips_bin() -> Path | None:
    candidates = []
    if os.environ.get("PS1_GCC_BIN"):
        candidates.append(Path(os.environ["PS1_GCC_BIN"]))
    exe = shutil.which("mipsel-none-elf-gcc")
    if exe:
        candidates.append(Path(exe).parent)
    candidates.append(ROOT / "tools" / "toolchains" / "ps1" / "bin")  # o lugar fixo, igual ao ToolchainManager
    candidates.append(Path.home() / "Downloads" / "gcc-mipsel-none-elf-12.3.0-windows" / "bin")
    for c in candidates:
        if (c / "mipsel-none-elf-gcc.exe").exists() or (c / "mipsel-none-elf-gcc").exists():
            return c
    return None


def find_make() -> str | None:
    for c in (shutil.which("make"), r"C:\w64devkit\bin\make.exe"):
        if c and Path(c).exists():
            return c
    return None


def find_dotnet_with_sdk() -> str | None:
    candidates = []
    if os.environ.get("DOTNET_ROOT"):
        candidates.append(Path(os.environ["DOTNET_ROOT"]) / "dotnet.exe")
    candidates.append(_localappdata() / "Microsoft" / "dotnet" / "dotnet.exe")
    w = shutil.which("dotnet")
    if w:
        candidates.append(Path(w))
    for c in candidates:
        if not c.exists():
            continue
        try:
            out = subprocess.run([str(c), "--list-sdks"], capture_output=True, text=True, timeout=60)
        except (OSError, subprocess.TimeoutExpired):
            continue
        if out.returncode == 0 and out.stdout.strip():
            return str(c)
    return None


def find_duckstation() -> Path | None:
    candidates = []
    if os.environ.get("PS1_DUCKSTATION"):
        candidates.append(Path(os.environ["PS1_DUCKSTATION"]))
    candidates.append(_localappdata() / "Programs" / "DuckStation" / "duckstation-qt-x64-ReleaseLTCG.exe")
    for c in candidates:
        if c.exists():
            return c
    return None


def build_env() -> dict[str, str]:
    env = dict(os.environ)
    extra = []
    mips = find_mips_bin()
    if mips:
        extra.append(str(mips))
    if Path(r"C:\w64devkit\bin").exists():
        extra.append(r"C:\w64devkit\bin")
    env["PATH"] = os.pathsep.join(extra + [env.get("PATH", "")])
    return env


def run(cmd: list[str], cwd: Path | None = None, timeout: int = 900, env: dict | None = None) -> subprocess.CompletedProcess:
    return subprocess.run(cmd, cwd=str(cwd) if cwd else None, capture_output=True, text=True,
                          encoding="utf-8", errors="replace", timeout=timeout, env=env)


def tail(text: str, n: int = 25) -> list[str]:
    lines = [l for l in text.splitlines() if l.strip()]
    return lines[-n:]


# --------------------------------------------------------------------------- #
# Cópia limpa do repositório
# --------------------------------------------------------------------------- #

def clean_copy(subdirs: list[str]) -> Path:
    """Copia para uma pasta temporária apenas os arquivos versionados ou não ignorados
    (git ls-files --cached --others --exclude-standard) dentro de `subdirs`."""
    out = run(["git", "ls-files", "--cached", "--others", "--exclude-standard", "-z", "--", *subdirs], cwd=ROOT)
    if out.returncode != 0:
        raise RuntimeError("git ls-files falhou: " + out.stderr.strip())
    dest = Path(tempfile.mkdtemp(prefix="ps1verify_"))
    for rel in filter(None, out.stdout.split("\0")):
        src = ROOT / rel
        if not src.is_file():
            continue
        dst = dest / rel
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(src, dst)
    return dest


# --------------------------------------------------------------------------- #
# Formatos binários
# --------------------------------------------------------------------------- #

def check_psx_exe(path: Path) -> list[str]:
    """Retorna lista de problemas (vazia = OK)."""
    problems = []
    if not path.exists():
        return [f"{path} não existe"]
    data = path.read_bytes()
    if data[:4] == b"\x7fELF":
        return [f"{path.name} é um ELF renomeado (falha do elf2exe mascarada)"]
    if data[:8] != b"PS-X EXE":
        return [f"{path.name} não começa com 'PS-X EXE'"]
    pc, gp, t_addr, t_size = struct.unpack_from("<IIII", data, 0x10)
    if t_size == 0:
        problems.append("text size (0x1C) = 0")
    if len(data) != 0x800 + t_size:
        problems.append(f"tamanho do arquivo {len(data)} != 0x800 + t_size ({0x800 + t_size})")
    if not (0x80010000 <= t_addr < 0x80200000):
        problems.append(f"t_addr 0x{t_addr:08X} fora da RAM de usuário")
    if not (t_addr <= pc < t_addr + max(t_size, 1)):
        problems.append(f"PC inicial 0x{pc:08X} fora da seção de texto")
    body = data[0x800:]
    if body and body.count(0) == len(body):
        problems.append("corpo do executável é todo zero (EXE fabricado)")
    return problems


EDC_TABLE = []
for _i in range(256):
    _e = _i
    for _ in range(8):
        _e = (_e >> 1) ^ 0xD8018001 if _e & 1 else _e >> 1
    EDC_TABLE.append(_e)


def edc(data: bytes) -> int:
    crc = 0
    for b in data:
        crc = (crc >> 8) ^ EDC_TABLE[(crc ^ b) & 0xFF]
    return crc


class DiscImage:
    SYNC = b"\x00" + b"\xff" * 10 + b"\x00"

    def __init__(self, bin_path: Path):
        self.raw = bin_path.read_bytes()
        if len(self.raw) % 2352:
            raise ValueError(f"tamanho {len(self.raw)} não é múltiplo de 2352")
        self.count = len(self.raw) // 2352

    def sector(self, lba: int) -> bytes:
        if lba >= self.count:
            raise ValueError(f"setor {lba} além do fim da imagem ({self.count} setores)")
        return self.raw[lba * 2352:(lba + 1) * 2352]

    def user_data(self, lba: int) -> bytes:
        s = self.sector(lba)
        if s[:12] != self.SYNC:
            raise ValueError(f"setor {lba} sem padrão de sincronismo")
        mode = s[15]
        if mode == 1:
            return s[16:2064]
        if mode == 2:
            return s[24:2072]
        raise ValueError(f"setor {lba} com modo {mode} desconhecido")

    def edc_ok(self, lba: int) -> bool:
        s = self.sector(lba)
        if s[15] == 2 and not (s[18] & 0x20):  # Mode 2 Form 1
            return struct.unpack_from("<I", s, 2072)[0] == edc(s[16:2072])
        if s[15] == 2:  # Mode 2 Form 2: EDC em 92Ch (0 = sem EDC, permitido no Form 2)
            stored = struct.unpack_from("<I", s, 0x92C)[0]
            return stored == 0 or stored == edc(s[16:0x92C])
        if s[15] == 1:
            return struct.unpack_from("<I", s, 2064)[0] == edc(s[0:2064])
        return True

    def read_extent(self, lba: int, size: int) -> bytes:
        out = bytearray()
        n = (size + 2047) // 2048
        for i in range(n):
            out += self.user_data(lba + i)
        return bytes(out[:size])

    def dir_entries(self, lba: int, size: int) -> dict[str, tuple[int, int, bool]]:
        data = self.read_extent(lba, size)
        entries, pos = {}, 0
        while pos < len(data):
            ln = data[pos]
            if ln == 0:
                pos = ((pos // 2048) + 1) * 2048
                continue
            rec = data[pos:pos + ln]
            ext = struct.unpack_from("<I", rec, 2)[0]
            sz = struct.unpack_from("<I", rec, 10)[0]
            is_dir = bool(rec[25] & 0x02)
            nlen = rec[32]
            name = rec[33:33 + nlen]
            if name not in (b"\x00", b"\x01"):
                entries[name.decode("ascii", "replace")] = (ext, sz, is_dir)
            pos += ln
        return entries


def check_disc(cue: Path, expected_exe: Path | None = None) -> tuple[list[str], list[str]]:
    """Retorna (problemas, informações)."""
    info: list[str] = []
    if not cue.exists():
        return [f"{cue} não existe"], info
    text = cue.read_text(errors="replace")
    m = re.search(r'FILE\s+"([^"]+)"', text)
    if not m:
        return ["cue sem linha FILE"], info
    bin_path = cue.parent / m.group(1)
    if not bin_path.exists():
        return [f"bin referenciado não existe: {bin_path}"], info
    try:
        img = DiscImage(bin_path)
        pvd = img.user_data(16)
    except ValueError as e:
        return [f"imagem inválida: {e}"], info
    if pvd[0:6] != b"\x01CD001":
        return ["setor 16 sem Primary Volume Descriptor (CD001): não é ISO9660"], info
    system_id = pvd[8:40].decode("ascii", "replace").strip()
    info.append(f"{img.count} setores, system id '{system_id}'")
    problems = []
    try:
        lic = img.user_data(4)
        info.append("área de sistema: " + ("texto de licença presente" if lic[0:32] == b"          Licensed  by          "
                                           else "sem licença (zerada)"))
    except ValueError as e:
        problems.append(f"área de sistema ilegível: {e}")
    if system_id != "PLAYSTATION":
        problems.append(f"system id '{system_id}' != 'PLAYSTATION'")
    root = pvd[156:156 + 34]
    root_lba, root_size = struct.unpack_from("<I", root, 2)[0], struct.unpack_from("<I", root, 10)[0]
    pt_size = struct.unpack_from("<I", pvd, 132)[0]
    pt_l = struct.unpack_from("<I", pvd, 140)[0]
    if pt_size == 0 or pt_l == 0:
        problems.append("PVD sem path table (o CdSearchFile do PS1 depende dela)")
    else:
        try:
            pt = img.user_data(pt_l)
            if struct.unpack_from("<I", pt, 2)[0] != root_lba:
                problems.append("path table L: primeira entrada não aponta para a raiz")
        except ValueError as e:
            problems.append(f"path table L ilegível: {e}")
    entries = img.dir_entries(root_lba, root_size)
    info.append("raiz: " + ", ".join(sorted(entries)))
    cnf = entries.get("SYSTEM.CNF;1")
    if not cnf:
        return problems + ["SYSTEM.CNF;1 ausente na raiz"], info
    cnf_text = img.read_extent(cnf[0], cnf[1]).decode("ascii", "replace")
    bm = re.search(r"BOOT\s*=\s*cdrom:\\?\\?([^\s;]+)(;1)?", cnf_text)
    if not bm:
        return problems + ["SYSTEM.CNF sem linha BOOT"], info
    exe_name = bm.group(1).upper() + ";1"
    exe = entries.get(exe_name)
    if not exe:
        return problems + [f"executável de BOOT '{exe_name}' ausente na raiz"], info
    exe_bytes = img.read_extent(exe[0], exe[1])
    tmp_exe = Path(tempfile.mkdtemp()) / "BOOT.EXE"
    tmp_exe.write_bytes(exe_bytes)
    problems += [f"EXE do disco: {p}" for p in check_psx_exe(tmp_exe)]
    if expected_exe is not None:
        if not expected_exe.exists():
            problems.append(f"EXE esperado {expected_exe} não existe")
        elif expected_exe.read_bytes() != exe_bytes:
            problems.append(f"EXE do disco difere de {expected_exe}")
    # faixas de áudio (CD-DA) no mesmo .bin: o EDC só vale para a faixa 1 (dados); o resto é PCM cru
    data_sectors = img.count
    audio = re.findall(r"TRACK\s+(\d+)\s+AUDIO\s+INDEX\s+00\s+(\d+):(\d+):(\d+)\s+INDEX\s+01\s+(\d+):(\d+):(\d+)", text)
    if re.search(r"TRACK\s+\d+\s+AUDIO", text) and not audio:
        problems.append("cue com faixa AUDIO sem INDEX 00/01")
    starts = []
    for i, (num, m0, s0, f0, m1, s1, f1) in enumerate(audio):
        i0 = (int(m0) * 60 + int(s0)) * 75 + int(f0)
        i1 = (int(m1) * 60 + int(s1)) * 75 + int(f1)
        if int(num) != i + 2:
            problems.append(f"faixa de áudio {num} fora de ordem (esperado {i + 2})")
        # pregap de no mínimo 2 s (150 setores); o masterizador põe até 74 a mais para o INDEX 01 cair num segundo
        # exato, porque o jogo acha a faixa pelo CdlGetTD, que só devolve minutos:segundos (DT-73)
        if i1 - i0 < 150 or i1 - i0 > 224:
            problems.append(f"faixa {num}: pregap de {i1 - i0} setores (esperado 150 a 224)")
        if (i1 + 150) % 75 != 0:
            problems.append(f"faixa {num}: INDEX 01 fora de um segundo exato (o CdlGetTD do jogo cairia no pregap)")
        starts.append((int(num), i0, i1))
    if starts:
        data_sectors = starts[0][1]
        for k, (num, i0, i1) in enumerate(starts):
            end = starts[k + 1][1] if k + 1 < len(starts) else img.count
            if end - i1 < 300:
                problems.append(f"faixa {num}: {end - i1} setores (mínimo do Red Book: 300 = 4 s)")
        info.append(f"{len(starts)} faixa(s) de áudio CD-DA")
    bad_edc = [l for l in range(data_sectors) if not img.edc_ok(l)]
    if bad_edc:
        problems.append(f"EDC inválido em {len(bad_edc)} setores (ex.: {bad_edc[:5]})")
    info.append(f"BOOT={exe_name} ({exe[1]} bytes)")
    return problems, info


def check_tim(data: bytes) -> list[str]:
    if len(data) < 8:
        return ["arquivo menor que 8 bytes"]
    magic, flags = struct.unpack_from("<II", data, 0)
    if magic != 0x10:
        return [f"magic 0x{magic:X} != 0x10"]
    bpp = flags & 7
    if bpp > 3:
        return [f"modo de pixel inválido {bpp}"]
    off = 8
    probs = []
    blocks = (["clut"] if flags & 8 else []) + ["img"]
    for b in blocks:
        if off + 12 > len(data):
            return probs + [f"bloco {b} truncado"]
        ln, x, y, w, h = struct.unpack_from("<IHHHH", data, off)
        if ln != 12 + w * h * 2:
            probs.append(f"bloco {b}: len {ln} != 12 + {w}*{h}*2")
        off += ln
    if off != len(data):
        probs.append(f"fim calculado {off} != tamanho do arquivo {len(data)}")
    return probs


def check_chr(data: bytes) -> list[str]:
    """Personagem do CharacterBuilder (assets/chars/PERSnn.CHR): "PCHR", versão 1, peças e clipes, tamanho igual ao arquivo."""
    if len(data) < 16 or data[:4] != b"PCHR":
        return ["sem o cabeçalho PCHR"]
    probs = []
    ver, parts, clips, _pad, size = struct.unpack_from("<HHHHI", data, 4)
    if ver != 1:
        probs.append(f"versão {ver} (esperado 1)")
    if parts == 0:
        probs.append("nenhuma peça")
    if size != len(data):
        probs.append(f"tamanho no cabeçalho {size} != arquivo {len(data)}")
    if len(data) % 4:
        probs.append("tamanho não é múltiplo de 4")
    return probs


def check_tmd(data: bytes) -> list[str]:
    if len(data) < 12:
        return ["arquivo menor que 12 bytes"]
    magic, flags, nobj = struct.unpack_from("<III", data, 0)
    if magic != 0x41:
        return [f"magic 0x{magic:X} != 0x41"]
    if nobj == 0 or nobj > 4096:
        return [f"número de objetos inválido: {nobj}"]
    base = 12
    if base + nobj * 28 > len(data):
        return ["tabela de objetos além do fim do arquivo"]
    probs = []
    for o in range(nobj):
        vt, nv, nt, nn, pt, np_, _scale = struct.unpack_from("<IIIIIIi", data, base + o * 28)
        rel = 0 if flags & 1 else base
        for nome, top, cnt, sz in (("vértices", vt, nv, 8), ("normais", nt, nn, 8)):
            if rel + top + cnt * sz > len(data):
                probs.append(f"obj {o}: {nome} ({cnt} x {sz} B em {rel + top}) além do fim ({len(data)})")
        pos = rel + pt
        for p in range(np_):
            if pos + 4 > len(data):
                probs.append(f"obj {o}: primitiva {p} começa além do fim")
                break
            olen, ilen, pflag, mode = data[pos], data[pos + 1], data[pos + 2], data[pos + 3]
            if ilen == 0:
                probs.append(f"obj {o}: primitiva {p} com ilen=0")
                break
            pos += 4 + ilen * 4
            if pos > len(data):
                probs.append(f"obj {o}: primitiva {p} termina além do fim")
                break
        if nv == 0:
            probs.append(f"obj {o}: zero vértices")
    return probs


def check_vag(data: bytes) -> list[str]:
    if len(data) < 48 + 16:
        return ["arquivo menor que cabeçalho + 1 bloco"]
    if data[:4] != b"VAGp":
        return [f"magic {data[:4]!r} != b'VAGp'"]
    version, _res, size, rate = struct.unpack_from(">IIII", data, 4)
    probs = []
    if version not in (2, 3, 4, 0x20):
        probs.append(f"versão (big-endian) {version} inválida — cabeçalho provavelmente little-endian")
    if size != len(data) - 48:
        probs.append(f"tamanho de dados (big-endian) {size} != {len(data) - 48}")
    if not (1000 <= rate <= 48000):
        probs.append(f"sample rate (big-endian) {rate} fora de 1000..48000")
    body = data[48:]
    if len(body) % 16:
        probs.append("dados não são múltiplos de 16 bytes")
    flags = [body[i + 1] for i in range(0, len(body) - 15, 16)]
    if not any(f & 1 for f in flags[-2:]):
        probs.append("nenhum bloco final com flag de fim (bit 0)")
    for i in range(0, len(body) - 15, 16):
        if (body[i] >> 4) > 4:
            probs.append(f"bloco {i // 16}: filtro {(body[i] >> 4)} > 4")
            break
    # mesmas regras do AssetValidator.VagBlocks (psx-spx): shift 13..15 reservado, bits 3..7 das flags em zero
    for i in range(0, len(body) - 15, 16):
        if (body[i] & 15) > 12:
            probs.append(f"bloco {i // 16}: shift {body[i] & 15} reservado (13..15)")
            break
    for i in range(0, len(body) - 15, 16):
        if body[i + 1] & 0xF8:
            probs.append(f"bloco {i // 16}: bits 3..7 das flags = {body[i + 1]:02X}h (deveriam ser 0)")
            break
    return probs


# --------------------------------------------------------------------------- #
# Verificações
# --------------------------------------------------------------------------- #

def v_dotnet(_a) -> Result:
    dn = find_dotnet_with_sdk()
    if not dn:
        return Result("dotnet", SKIP, ".NET SDK não encontrado")
    b = run([dn, "build", str(ROOT / "Ps1EngineStudio.sln"), "-nologo", "-v", "q", "-warnaserror"], cwd=ROOT)
    if b.returncode != 0:
        return Result("dotnet", FAIL, "build falhou", tail(b.stdout + b.stderr))
    # só os testes do PS1 (tests/Ps1Engine.Tests); os do PS2 (tests/Ps2Engine.Tests) rodam no gate ps2: PS1 e PS2 não se
    # misturam. ~600 testes em ~14 min (6 deles compilam o jogo de PS1 de verdade, ~2 min cada): prazo de 30 min
    # 12/11/2026: 60 min. A suíte levou 20 min com a máquina livre e passou dos 30 com ela ocupada (o verificador cortava
    # a suíte sem nenhum teste falhar); um teste que falha continua reprovando
    t = run([dn, "test", str(ROOT / "tests" / "Ps1Engine.Tests" / "Ps1Engine.Tests.csproj"), "--nologo", "-v", "q", "--no-build",
             *_trx_args("dotnet_ps1_testes")], cwd=ROOT, timeout=3600)
    out = t.stdout + t.stderr
    passed = re.search(r"(?:Aprovado|Passed):\s*(\d+)", out)
    failed = re.search(r"(?:Com falha|Failed):\s*(\d+)", out)
    skipped = re.search(r"(?:Ignorado|Skipped):\s*(\d+)", out)
    summ = f"aprovados={passed.group(1) if passed else '?'} falhas={failed.group(1) if failed else '?'} ignorados={skipped.group(1) if skipped else '?'}"
    if t.returncode != 0 or not passed:
        return Result("dotnet", FAIL, "testes falharam: " + summ, _falhas_dotnet(out, "dotnet_ps1_testes") or tail(out))
    if skipped and int(skipped.group(1)) > 0:
        return Result("dotnet", SKIP, "testes com itens ignorados: " + summ, tail(out, 10))
    return Result("dotnet", PASS, summ)


def _make_build(name: str, subdir: str, exe_rel: str, targets: tuple[str, ...] = ("all",),
                cue_rel: str | None = None) -> Result:
    make = find_make()
    if not make or not find_mips_bin():
        return Result(name, SKIP, "make ou mipsel-none-elf-gcc ausente")
    tmp = clean_copy([subdir, "sdk", "engines/ps1/src", "engines/ps1/include", "tools/elf2exe.exe", "tools/cdrom_master.py", "cd"])
    try:
        proj = tmp / subdir
        r = run([make, "-C", str(proj), "clean"], env=build_env())
        r = run([make, "-C", str(proj), *targets], env=build_env())
        if r.returncode != 0:
            errs = [l for l in (r.stdout + r.stderr).splitlines() if re.search(r"error:|\*\*\*|undefined reference", l)]
            return Result(name, FAIL, f"make falhou (código {r.returncode})", (errs or tail(r.stdout + r.stderr))[:25])
        exe = proj / exe_rel
        probs = check_psx_exe(exe)
        if probs:
            return Result(name, FAIL, "executável inválido", probs)
        size = exe.stat().st_size
        if cue_rel:
            dprobs, dinfo = check_disc(proj / cue_rel, exe)
            if dprobs:
                return Result(name, FAIL, "imagem de CD gerada é inválida", dprobs + dinfo)
            return Result(name, PASS, f"build limpo OK, {exe_rel} = {size} bytes; {cue_rel} válida ({dinfo[0]})")
        return Result(name, PASS, f"build limpo OK, {exe_rel} = {size} bytes")
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def v_runtime(_a) -> Result:
    return _make_build("runtime", "runtime", "build/MAIN.EXE", ("all", "iso"), "build/runtime.cue")


def v_game(_a) -> Result:
    return _make_build("game", "projects/MeuJogoPS1", "build/MAIN.EXE", ("all", "iso"), "output/game.cue")


def v_iso(a) -> Result:
    cue = Path(a.cue) if a.cue else ROOT / "projects" / "MeuJogoPS1" / "output" / "game.cue"
    if not cue.is_absolute():
        cue = ROOT / cue
    expected = Path(a.expect_exe) if a.expect_exe else None
    if expected and not expected.is_absolute():
        expected = ROOT / expected
    probs, info = check_disc(cue, expected)
    if probs:
        return Result("iso", FAIL, f"{cue.relative_to(ROOT) if cue.is_relative_to(ROOT) else cue}: imagem inválida", probs + info)
    return Result("iso", PASS, f"{cue.name}: ISO9660 PlayStation válida", info)


ASSET_DIRS = ["projects/MeuJogoPS1/assets", "projects/MeuJogoPS1/cd", "cd"]


def v_assets(_a) -> Result:
    checkers = {".tim": check_tim, ".tmd": check_tmd, ".vag": check_vag, ".chr": check_chr}
    bad, ok = [], 0
    for d in ASSET_DIRS:
        base = ROOT / d
        if not base.exists():
            continue
        for f in sorted(base.rglob("*")):
            fn = checkers.get(f.suffix.lower())
            if not fn or not f.is_file():
                continue
            probs = fn(f.read_bytes())
            if probs:
                bad.append(f"{f.relative_to(ROOT)}: " + "; ".join(probs))
            else:
                ok += 1
    if bad:
        return Result("assets", FAIL, f"{len(bad)} inválidos, {ok} válidos", bad)
    if ok == 0:
        return Result("assets", SKIP, "nenhum asset encontrado")
    return Result("assets", PASS, f"{ok} assets válidos")


ANTIFAKE_PATTERNS = [
    (r"GeneratePsxExecutable\s*\(", "gerador de EXE falso"),
    (r"GenerateCdRomBinImage\s*\(\s*\)", "imagem de CD vazia fabricada"),
    (r"\|\|\s*cp\s+\$\(TARGET_ELF\)", "falha do elf2exe mascarada com cp"),
    (r"Math\.(Sin|Cos)\(_telemetryPhase", "telemetria inventada"),
    (r"AppendLog\(\"\[PASSED\]", "PASSED fixo no código"),
    (r"CONVERTERS_INITIALIZED_OK", "CLI convert que não converte"),
    (r"Valida[çc][ãa]o est[áa]tica de imagem conclu[íi]da com sucesso", "sucesso sem emulador"),
    (r"DuckStation executou com sucesso \(300 quadros", "timeout tratado como sucesso"),
    (r"Fallback garantido para gerador de cabe[çc]alho", "fallback falso de EXE"),
    (r"(tmd|tod|tim|vag)Header\s*=\s*new byte\[\d+\]", "asset gravado a partir de buffer fixo (só cabeçalho)"),
    (r"bw\.Write\(\(uint\)0x00000041\)", "TMD escrito à mão fora do TmdWriter"),
]
ANTIFAKE_EXTS = {".c", ".h", ".cs", ".py", ".axaml", ".mk"}
# catch vazio genérico (sem tipo ou com Exception) esconde qualquer erro; um tipo específico com comentário é aceito
EMPTY_CATCH = re.compile(r"\bcatch\b\s*(\(\s*(System\.)?Exception\b[^)]*\)\s*(when\s*\([^{]*\))?)?\s*\{\s*(//[^\n]*\s*)*\}")
ANTIFAKE_EXCLUDE = ("_arquivado/", "docs/", "tools/verify/")


def v_pilha(_a) -> Result:
    """Checagem de pilha estática: compila uma cópia limpa do jogo (o Makefile grava o grafo de chamadas do GCC com a
    pilha de cada função, build/*.ci) e o `ps1cli pilha` tem de achar o pior caminho a partir do main cabendo, com 16
    KB de folga, entre o fim das variáveis e o topo da pilha, sem recursão sem limite declarado. A medição no jogo é
    o STACKTEST do gate emulator."""
    make = shutil.which("make", path=build_env().get("PATH"))
    dotnet = find_dotnet_with_sdk()
    cli_dll = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not (make and dotnet and cli_dll.exists()):
        return Result("pilha", FAIL, "make, dotnet ou ps1cli.dll ausente (rode 'verify.py dotnet' antes)")
    tmp = clean_copy(["projects/MeuJogoPS1", "sdk", "engines/ps1/src", "engines/ps1/include", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    try:
        proj = tmp / "projects" / "MeuJogoPS1"
        r = run([make, "-C", str(proj), "all"], env=build_env())
        if r.returncode != 0:
            return Result("pilha", FAIL, "make falhou", tail(r.stdout + r.stderr, 15))
        # P38 (14/11/2026): o 4º muro contra o float, no binário (o mesmo build): nenhuma instrução do COP1
        sys.path.insert(0, str(ROOT / "tools" / "verify"))
        import float_binario  # noqa: E402
        achados = float_binario.achar(proj / "build" / "MAIN.ELF", float_binario.objdump_padrao(ROOT))
        if achados:
            return Result("pilha", FAIL, f"{len(achados)} instrução(ões) de float (COP1) no MAIN.ELF: o PS1 não tem a unidade de float",
                          [f"{e} {i} em {f}" for e, i, f in achados[:12]])
        # ES1 (19/11/2026): a trava de memória no binário (o mesmo build): o fim das variáveis longe do topo da pilha
        import trava_memoria  # noqa: E402
        fim, _origem = trava_memoria.ler_fim((proj / "build" / "MAIN.ELF").read_bytes())
        cabe, txt_trava = trava_memoria.conferir("ps1", fim)
        if not cabe:
            return Result("pilha", FAIL, f"TRAVA_MEMORIA: o MAIN.ELF não cabe: {txt_trava}", [])
        st = run([dotnet, str(cli_dll), "pilha", str(proj), "--json"])
        try:
            j = json.loads(st.stdout)
        except json.JSONDecodeError:
            return Result("pilha", FAIL, "ps1cli pilha não devolveu JSON", tail(st.stdout + st.stderr, 10))
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    chain = " -> ".join(f"{x['function']} ({x['bytes']})" for x in j.get("path", [])[:8])
    details = [f"pior caminho: {chain}", f"{j.get('functions')} funções no grafo; {j.get('indirectCalls')} chamadas por ponteiro fora dele",
               f"recursão declarada/sem limite: {j.get('recursion')}", "FLOAT_BINARIO OK nenhuma instrução do COP1 no MAIN.ELF (P38)",
               f"TRAVA_MEMORIA OK {txt_trava} (ES1)"]
    if j.get("ok"):
        return Result("pilha", PASS, f"pior caminho {j['worstBytes']} bytes de {j['freeBytes'] // 1024} KB livres (folga de {j['marginBytes'] // 1024} KB)", details)
    return Result("pilha", FAIL, j.get("error") or f"pior caminho {j.get('worstBytes')} bytes não cabe em {j.get('freeBytes')} com folga, ou recursão sem limite", details)


def v_material(_a) -> Result:
    """Auditoria de material (material_audit.py): nada de BIOS (512 KiB que não seja o OpenBIOS), texto de fabricante
    em cabeçalho de executável ou na área de sistema do disco, nem o nome da empresa ou vídeos de abertura dela no
    conteúdo dos jogos e do Studio (só na detecção de região, nos testes dela e na documentação)."""
    sys.path.insert(0, str(ROOT / "tools" / "verify"))
    import material_audit  # noqa: E402
    problems, notes = material_audit.audit(ROOT)
    if problems:
        return Result("material", FAIL, f"{len(problems)} achado(s): material da Sony ou asset sem licença para distribuir", problems[:25] + notes)
    return Result("material", PASS, "nenhuma BIOS, cabeçalho ou texto da Sony fora do permitido; os assets dos manifestos com licença", notes)


def v_antifake(_a) -> Result:
    out = run(["git", "ls-files", "--cached", "--others", "--exclude-standard"], cwd=ROOT)
    hits = []
    for rel in out.stdout.splitlines():
        p = Path(rel)
        if rel.startswith(ANTIFAKE_EXCLUDE):
            continue
        if p.suffix.lower() not in ANTIFAKE_EXTS and p.name != "Makefile":
            continue
        f = ROOT / rel
        if not f.is_file():
            continue
        try:
            lines = f.read_text(encoding="utf-8", errors="replace").splitlines()
        except OSError:
            continue
        for i, line in enumerate(lines, 1):
            for pat, desc in ANTIFAKE_PATTERNS:
                if re.search(pat, line):
                    hits.append(f"{rel}:{i}: {desc}")
        if p.suffix.lower() == ".cs":
            # catch sem nenhuma instrução (só espaços/comentários) esconde erro (DT-28/DT-29)
            text = "\n".join(lines)
            for m in EMPTY_CATCH.finditer(text):
                hits.append(f"{rel}:{text.count(chr(10), 0, m.start()) + 1}: catch vazio (erro engolido)")
    if hits:
        return Result("antifake", FAIL, f"{len(hits)} padrões proibidos encontrados", hits)
    return Result("antifake", PASS, "nenhum padrão de sucesso simulado encontrado")


def _texto_c_aberto(nome: str) -> Result | None:
    """PR3 (12/11/2026): o texto entre aspas aberto no C reprova em segundos, antes de compilar e de abrir o emulador."""
    sys.path.insert(0, str(ROOT / "tools" / "verify"))
    import texto_c_aberto
    ruins = texto_c_aberto.conferir(ROOT)
    return Result(nome, FAIL, f"{len(ruins)} linha(s) do C com o texto entre aspas aberto (o \\n quebrado)", ruins[:30]) if ruins else None


def v_emulator(a) -> Result:
    aberto = _texto_c_aberto("emulator")
    if aberto:
        return aberto
    try:
        from emulator import run_emulator_check  # noqa: E402  (tools/verify/emulator.py)
    except ImportError as e:
        # o emulator.py existe desde o T5.3: falha de import é defeito, não SKIP
        return Result("emulator", FAIL, f"tools/verify/emulator.py não importou: {e}")
    return run_emulator_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT)


def v_rapido(a) -> Result:
    """H5 (27/10): o gate rápido do dia a dia. O mesmo roteiro do gate emulator (a cópia limpa, os autotestes e o robô),
    só o jogo (sem o runtime), com a CPU no Recompilador, a emulação sem limite de velocidade e o CD acelerado. Serve
    para achar erro cedo; NÃO substitui o gate emulator: o pior quadro, o robô e as trocas de sala não são do tempo do
    console, e o commit continua pedindo o gate completo."""
    try:
        from emulator import run_emulator_check  # noqa: E402
    except ImportError:
        return Result("rapido", SKIP, "tools/verify/emulator.py ausente")
    a.rapido = True
    r = run_emulator_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT)
    return Result("rapido", r.status, "RÁPIDO (não vale como o gate emulator): " + r.summary,
                  ["RÁPIDO: CPU no Recompilador, emulação sem limite e CD acelerado; os números de tempo não são do console"] + list(r.details))


def v_hl2(a) -> Result:
    """O gate rápido do porte do HL2 (tools/verify/hl2_rapido.py): a cena do porte no PCSX2 em minutos. Não substitui o
    gate ps2, que segue no fim de cada bloco."""
    from hl2_rapido import run_hl2_check  # noqa: E402
    return run_hl2_check(a, Result, PASS, FAIL, SKIP, ROOT, run, tail)


def v_depurador(a) -> Result:
    from depurador import run_depurador_check  # noqa: E402  (tools/verify/depurador.py)
    return run_depurador_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT)


def v_hotreload(a) -> Result:
    from emulator import run_hotreload_check  # noqa: E402
    return run_hotreload_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT)


def v_multitap(a) -> Result:
    from emulator import run_multitap_check  # noqa: E402  (F52)
    return run_multitap_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT)


def v_fita(a) -> Result:
    from emulator import run_tape_check  # noqa: E402
    return run_tape_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT)


def v_partida(a) -> Result:
    from emulator import run_partida_check  # noqa: E402
    return run_partida_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT)


def v_erro(a) -> Result:
    from emulator import run_crash_check  # noqa: E402
    return run_crash_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT)


def v_headless(a) -> Result:
    from headless import run_headless_check  # noqa: E402
    return run_headless_check(a, Result, PASS, FAIL, SKIP)


def v_sala(a) -> Result:
    aberto = _texto_c_aberto("sala")
    if aberto:
        return aberto
    from emulator import run_sala_check  # noqa: E402
    return run_sala_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT)


def v_orcamento(a) -> Result:
    """QH5 (12/11/2026): o orçamento por sala do jogo de PS1 (ps1cli orcamento). Reprova quando o pior ponto medido no gate
    de sala (o orcamento_medido.json do projeto) passa da queda permitida no FPS do jogo (a regra 16: 606 linhas a 30 por
    segundo), ou quando a RAM, a VRAM, a Sound RAM ou o disco passam do limite. As estimativas do PC só informam."""
    dn = find_dotnet_with_sdk()
    cli = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not dn or not cli.exists():
        return Result("orcamento", FAIL, "dotnet ou ps1cli.dll ausente (rode 'verify.py dotnet' antes)")
    project = getattr(a, "project", None) or "MeuJogoPS1"
    proj = ROOT / "projects" / project
    if not (proj / "rooms.json").exists():
        return Result("orcamento", SKIP, f"projects/{project} não tem rooms.json (sem salas para orçar)")
    r = subprocess.run([dn, str(cli), "orcamento", str(proj)], cwd=ROOT, capture_output=True, timeout=900)
    out = (r.stdout + r.stderr).decode("utf-8", errors="replace")
    linhas = [l for l in out.splitlines() if l.strip()]
    medidas = next((l for l in linhas if l.startswith("Orçamento por sala")), "")
    detalhes = [l for l in linhas if "ESTOURA" in l or "medido no gate" in l or "[aviso]" in l or l.startswith("Orçamento")]
    if r.returncode == 1:
        return Result("orcamento", FAIL, f"{project}: passou do orçamento", detalhes)
    if r.returncode != 0:
        return Result("orcamento", FAIL, f"ps1cli orcamento falhou (saída {r.returncode})", tail(out, 15))
    return Result("orcamento", PASS, f"{project}: dentro do orçamento ({medidas.split(': ', 1)[-1] if medidas else 'sem tabela'})", detalhes)


def v_rota(a) -> Result:
    from emulator import run_rota_check  # noqa: E402
    return run_rota_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT)


def v_estrutura(a) -> Result:
    from emulator import run_structure_check  # noqa: E402
    return run_structure_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT)


def _trx_args(nome: str) -> list[str]:
    """DT-422: o relatório .trx da rodada em tools/verify/saida/trx/<nome>.trx (o da rodada anterior é apagado antes). Com
    "-v q" o console do dotnet test só traz a contagem ("Com falha: 4"), sem o nome nem a mensagem do teste que falhou;
    o .trx traz os dois sempre."""
    pasta = Path(__file__).resolve().parent / "saida" / "trx"
    pasta.mkdir(parents=True, exist_ok=True)
    (pasta / f"{nome}.trx").unlink(missing_ok=True)
    return ["--logger", f"trx;LogFileName={nome}.trx", "--results-directory", str(pasta)]


def falhas_do_trx(trx: Path) -> list[str]:
    """DT-422: o nome e as primeiras linhas da mensagem de cada teste que falhou, lidos do relatório .trx do dotnet test."""
    import xml.etree.ElementTree as ET
    if not trx.exists():
        return []
    try:
        raiz = ET.parse(trx).getroot()
    except ET.ParseError:
        return []
    r: list[str] = []
    for res in raiz.iter():
        if not res.tag.endswith("UnitTestResult") or res.get("outcome") != "Failed":
            continue
        r.append("FALHOU: " + (res.get("testName") or "?"))
        msg = next((e.text or "" for e in res.iter() if e.tag.endswith("Message")), "")
        for linha in [x.strip() for x in msg.splitlines() if x.strip()][:6]:
            r.append("    " + linha[:300])
    return r


def _falhas_dotnet(out: str, nome: str) -> list[str]:
    """DT-407: o nome e a mensagem de cada teste .NET que falhou (sem a pilha), e a saída inteira em
    tools/verify/saida/<nome>.log: o tail das últimas linhas cortava a mensagem (o teste do TIM2 de 21/10 ficou sem causa).
    DT-422: primeiro pelo relatório .trx da rodada (o console com "-v q" não traz os nomes)."""
    saida = Path(__file__).resolve().parent / "saida"
    saida.mkdir(parents=True, exist_ok=True)
    (saida / f"{nome}.log").write_text(out, encoding="utf-8")
    pelo_trx = falhas_do_trx(saida / "trx" / f"{nome}.trx")
    if pelo_trx:
        return pelo_trx + [f"(o relatório inteiro em tools/verify/saida/trx/{nome}.trx)"]
    r: list[str] = []
    linhas = out.splitlines()
    for i, l in enumerate(linhas):
        m = re.match(r"\s*(?:Com falha|Failed) ([^\[]+?) \[", l)
        if not m:
            continue
        r.append("FALHOU: " + m.group(1).strip())
        for x in linhas[i + 1:i + 14]:
            t = x.strip()
            if re.match(r"(?:at|em) ", t) or t.startswith(("Rastreamento", "Stack Trace")):
                break
            if t and not t.startswith(("Mensagem de erro", "Error Message")):
                r.append("    " + t[:300])
    if r:
        r.append(f"(a saída inteira em tools/verify/saida/{nome}.log)")
    return r


def _testes_ps2() -> tuple[str, str, list[str]]:
    """Os testes .NET do PS2 (tests/Ps2Engine.Tests: a engine, a janela de PS2 do Studio, a ISO, o cartão, a
    RenderWare): (estado, resumo, detalhes)."""
    dn = find_dotnet_with_sdk()
    if not dn:
        return SKIP, ".NET SDK não encontrado", []
    proj = str(ROOT / "tests" / "Ps2Engine.Tests" / "Ps2Engine.Tests.csproj")
    b = run([dn, "build", proj, "-nologo", "-v", "q", "-warnaserror"], cwd=ROOT)
    if b.returncode != 0:
        return FAIL, "o build dos testes do PS2 falhou", tail(b.stdout + b.stderr)
    # ~400 testes em ~22 min (04/11/2026: 403 em 21 min 43 s; os de captura, IA e console levam 2 a 3 min cada): prazo de
    # 30 min, como o do PS1 (com 20 min a suíte inteira passava e o verificador cortava no fim)
    # 12/11/2026: 60 min. A suíte cresceu para ~550 testes (eram 403) e, com a máquina ocupada, passou dos 30 min sem
    # nenhum teste falhar (287 aprovados em 13 min antes do primeiro que compila e roda um jogo no Play!)
    t = run([dn, "test", proj, "--nologo", "-v", "q", "--no-build", *_trx_args("dotnet_ps2_testes")], cwd=ROOT, timeout=3600)
    out = t.stdout + t.stderr
    passed = re.search(r"(?:Aprovado|Passed):\s*(\d+)", out)
    failed = re.search(r"(?:Com falha|Failed):\s*(\d+)", out)
    summ = f"testes .NET do PS2: aprovados={passed.group(1) if passed else '?'} falhas={failed.group(1) if failed else '?'}"
    if t.returncode != 0 or not passed:
        return FAIL, summ, _falhas_dotnet(out, "dotnet_ps2_testes") or tail(out)
    return PASS, summ, []


def _cache_fim(nome: str) -> Result | None:
    """P22 (12/11/2026): o fim das faixas de cache do EE na engine de PS2 é o último byte (tools/verify/dma_flush.py)."""
    sys.path.insert(0, str(ROOT / "tools" / "verify"))
    import dma_flush
    ruins = dma_flush.conferir(ROOT)
    return Result(nome, FAIL, f"{len(ruins)} chamada(s) de cache do PS2 com o fim depois do buffer (o cache.h)", ruins[:30]) if ruins else None


def v_ps2(a) -> Result:
    import ps2 as ps2mod  # noqa: E402  (tools/verify/ps2.py: a engine de PS2, separada)
    cache = _cache_fim("ps2")
    if cache:
        return cache
    # 22/11/2026: as rodadas pelo que mudou desde o último commit (--rodadas auto, o padrão); --rodadas todas é o gate
    # inteiro (antes de uma entrega); --rodadas "modelo3d,ps2gl" escolhe pelos pedaços dos nomes
    escolha = (getattr(a, "rodadas", None) or "auto").strip().lower()
    nota = ""
    if escolha == "todas":
        ps2mod.SELECAO, dotnet = None, True
    elif escolha == "auto":
        ps2mod.SELECAO, dotnet, pesaram = ps2mod.rodadas_por_mudanca(ROOT)
        if ps2mod.SELECAO is None:
            nota = f"todas as rodadas ({pesaram[0]} mudou)"
        else:
            nota = (f"rodadas escolhidas pelo que mudou: {', '.join(sorted(ps2mod.SELECAO)) or 'nenhuma'}; as outras reaproveitam o "
                    f"último registro ({len(pesaram)} arquivo(s) pesaram; --rodadas todas roda o gate inteiro)")
    else:
        ps2mod.SELECAO, dotnet = {p.strip() for p in escolha.split(",") if p.strip()}, False
        nota = f"rodadas pedidas: {', '.join(sorted(ps2mod.SELECAO))}; as outras reaproveitam o último registro"
    # os testes .NET do PS2 também são do gate ps2 (o gate dotnet só roda os do PS1); na escolha, só se o C# mudou
    st, summ, det = _testes_ps2() if dotnet else (PASS, "testes .NET do PS2: não rodaram (nada do C# mudou)", [])
    r = ps2mod.run_ps2_check(a, Result, PASS, FAIL, SKIP, ROOT, clean_copy, run, tail, find_make)
    if nota:
        r = Result(r.name, r.status, r.summary, [f"ESCOLHA: {nota}"] + list(r.details))
    if st == FAIL:
        return Result("ps2", FAIL, summ, det + [f"(e o jogo: {r.status} {r.summary})"] + r.details)
    return Result("ps2", r.status, r.summary + "; " + summ, r.details)


def v_docs(_a) -> Result:
    doc = ROOT / "ARQUITETURA_DO_PROJETO.md"
    if not doc.exists():
        return Result("docs", FAIL, "ARQUITETURA_DO_PROJETO.md ausente")
    text = doc.read_text(encoding="utf-8", errors="replace")
    missing = []
    for m in re.finditer(r"`([A-Za-z0-9_./\\-]+\.(?:c|h|cs|py|md|axaml|ps1|sh|ld|s|json|ini)|[A-Za-z0-9_.-]+/(?:[A-Za-z0-9_.-]+/?)*)`", text):
        ref = m.group(1).rstrip("/")
        if "*" in ref or ref.startswith(("http", "-")):
            continue
        if not (ROOT / ref).exists():
            missing.append(ref)
    missing = sorted(set(missing))
    # um caminho que o git ignora é produto do build (ex.: tools/bin/ps1cli.exe, publicado só no Windows): não conta
    if missing:
        # separado por NUL e em bytes: no Windows o modo texto troca o \n por \r\n e o git devolve "caminho\r" entre aspas
        ign = subprocess.run(["git", "check-ignore", "--stdin", "-z"], input=chr(0).join(missing).encode("utf-8"), capture_output=True, cwd=ROOT)
        ignorados = set(ign.stdout.decode("utf-8", errors="replace").split(chr(0)))
        missing = [m for m in missing if m not in ignorados]
    if missing:
        return Result("docs", FAIL, f"{len(missing)} caminhos citados não existem", missing[:60])
    # as skills do projeto (.claude/skills) são cópia das do plugin da engine (item 56a)
    sys.path.insert(0, str(ROOT / "tools" / "claude"))
    import sincronizar_skills
    skills = sincronizar_skills.diferencas()
    if skills:
        return Result("docs", FAIL, "as skills de .claude/skills diferem do plugin (rode python tools/claude/sincronizar_skills.py)", skills[:30])
    # PR1 (12/11/2026): o item da fila citado num commit tem a linha na tabela de estado
    sys.path.insert(0, str(ROOT / "tools" / "verify"))
    import fila_estado
    fila_prob, sem_estado = fila_estado.conferir(ROOT)
    aberto = _texto_c_aberto("docs")
    if aberto:
        return aberto
    cache = _cache_fim("docs")
    if cache:
        return cache
    if fila_prob:
        return Result("docs", FAIL, f"{len(fila_prob)} item(ns) da fila citados em commits sem a linha de estado (docs/FILA_MEGAPROMPT_2026-11-10.md)",
                      fila_prob[:30])
    return Result("docs", PASS, "todos os caminhos citados existem; as skills do projeto batem com o plugin; "
                  f"a fila em dia ({len(sem_estado)} itens ainda sem estado: não começados)")


def v_auditoria(_a) -> Result:
    """A auditoria lógica (tools/verify/auditoria.py): o que está no código das engines tem de estar na aplicação."""
    sys.path.insert(0, str(ROOT / "tools" / "verify"))
    import auditoria
    import emulador_esconde  # ES4: o catálogo "o emulador esconde" (docs/ps2/O_EMULADOR_ESCONDE.md)
    esconde, avisos = emulador_esconde.conferir(ROOT)
    probs = auditoria.auditar_ps2(ROOT) + auditoria.auditar_ps1(ROOT) + esconde
    if probs:
        return Result("auditoria", FAIL, f"{len(probs)} diferença(s) entre o código e a aplicação", (probs + avisos)[:80])
    return Result("auditoria", PASS, "PS2 e PS1: módulos, autotestes, API do Lua, opções do projeto e abas do Studio batem com os mapas; "
                  "o catálogo \"o emulador esconde\" conferido", avisos)


def v_origem(a) -> Result:
    """P5 (30/10): cada arquivo que vai para o disco do jogo tem origem e licença no origem.json do projeto
    (tools/origem_assets.py); os créditos saem em output/CREDITOS.txt. Sem o origem.json, reprova: publicar pede."""
    proj = ROOT / "projects" / a.project
    r = run([sys.executable, str(ROOT / "tools" / "origem_assets.py"), str(proj), "--creditos"], cwd=ROOT)
    out = (r.stdout + r.stderr).strip().splitlines()
    if r.returncode != 0:
        return Result("origem", FAIL, out[0] if out else "a conferência da origem falhou", out[1:25])
    return Result("origem", PASS, out[0] if out else "origem conferida", out[1:25])


def v_pytools(_a) -> Result:
    """Testes das ferramentas em Python (masterizador de CD, harness do Blender...) em tools/verify/tests."""
    # 12/11/2026: prazo de 30 min (era o padrão de 15): 164 testes em 570 s com a máquina livre, mais de 900 s com ela ocupada
    r = run([sys.executable, "-m", "unittest", "discover", "-v", str(ROOT / "tools" / "verify" / "tests")], cwd=ROOT, timeout=1800)
    out = r.stdout + r.stderr
    ran = re.search(r"Ran (\d+) tests?", out)
    skipped = re.findall(r"^(\S+) \(.*\) \.\.\. skipped (.*)$", out, re.M)
    if r.returncode != 0 or not ran:
        bad = [l for l in out.splitlines() if l.startswith(("FAIL:", "ERROR:")) or "Error" in l]
        return Result("pytools", FAIL, "testes das ferramentas falharam", (bad or tail(out, 20))[:25])
    details = [f"pulado: {n} ({why})" for n, why in skipped]
    if skipped:
        return Result("pytools", SKIP, f"{ran.group(1)} testes; {len(skipped)} pulados", details)
    return Result("pytools", PASS, f"{ran.group(1)} testes das ferramentas aprovados", details)


def v_host(_a) -> Result:
    """SW2 + DB4 (21/11/2026): os autotestes da lógica em C no PC, com os detectores do gcc (tools/verify/host_c.py)."""
    from host_c import rodar  # noqa: E402
    sit, resumo, linhas = rodar(ROOT)
    return Result("host", {"PASS": PASS, "FAIL": FAIL, "SKIP": SKIP}[sit], resumo, linhas)


def v_bancada(a) -> Result:
    """P77/P78 (13/11/2026): a bancada de diagnóstico do PS2 (tools/verify/bancada_ps2.py): o BANCADA.ELF compilado, sem
    escrita na NVM, rodado no PCSX2 com o roteiro do gate, o relatório no cartão e em OPL/BANCADA/ conferidos."""
    from bancada_ps2 import run_bancada_check  # noqa: E402
    from bancada_ps1 import run_bancada_ps1  # noqa: E402
    from ps2 import _curto  # noqa: E402
    r2 = run_bancada_check(a, Result, PASS, FAIL, SKIP, ROOT, run, tail, find_make, _curto)
    # P76 (13/11): a bancada do PS1 no DuckStation, no mesmo gate
    p1, d1 = run_bancada_ps1(ROOT, run, tail, build_env)
    # a auditoria de seguranca (13/11): os binarios nao podem ter nada que grave a NVM, a configuracao da BIOS ou o cartao
    # fora da bancada, nem tocar em hardware fora da lista (tools/bancada/auditar_seguranca.py)
    s2, s1 = ROOT / "tools" / "verify" / "saida" / "bancada", ROOT / "tools" / "verify" / "saida" / "bancada_ps1"
    args = [sys.executable, "-I", str(ROOT / "tools" / "bancada" / "auditar_seguranca.py"), "--saida", str(s2 / "AUDITORIA_SEGURANCA.md")]
    for opc, arq in (("--ps2-elf", s2 / "BANCADA_simbolos.elf"), ("--pendrive", s2 / "PENDRIVE"), ("--ps1-elf", s1 / "BANCADA.ELF"), ("--ps1-cue", s1 / "bancada.cue")):
        if arq.exists():
            args += [opc, str(arq)]
    ra = run(args, cwd=ROOT, timeout=600)
    d1 = d1 + ["auditoria de seguranca: " + (ra.stdout.strip().splitlines() or ["(sem saida)"])[0]]
    if ra.returncode != 0:
        p1 = p1 + ["auditoria de seguranca REPROVADA (tools/verify/saida/bancada/AUDITORIA_SEGURANCA.md)"] + tail(ra.stdout, 15)
    if p1 or r2.status == FAIL:
        return Result("bancada", FAIL, f"PS2: {r2.summary}; PS1: {len(p1)} problema(s)", p1 + r2.details + d1)
    if r2.status == SKIP:
        return Result("bancada", SKIP, f"PS2: {r2.summary}; PS1 aprovado", r2.details + d1)
    return Result("bancada", PASS, r2.summary + "; PS1: BANCADA.EXE no DuckStation (Rapido, Geral, cancelado, disco de teste, cartao)", r2.details + d1)


def v_alinhamento(_a) -> Result:
    """P06 (13/11/2026): as structs dos headers do PS1 (runtime/include, engines/ps1/include e projects/MeuJogoPS1/include) em múltiplos de 4,
    pelo próprio gcc do PS1 (tools/verify/alinhamento.py). Reprova a struct nova fora da regra; as conhecidas (dados
    gerados pelo Studio e as que esperam decisão, DT-462) e os headers que não compilam sozinhos só aparecem."""
    sys.path.insert(0, str(ROOT / "tools" / "verify"))
    import alinhamento
    if not alinhamento.gcc(ROOT).exists():
        return Result("alinhamento", FAIL, "o gcc do PS1 (tools/toolchains/ps1) não está na máquina")
    novas, conhecidas, sozinhos = alinhamento.conferir(ROOT)
    faltam = alinhamento.sem_definicao(ROOT)  # P27: nada declarado no math_fix.h sem definição
    detalhes = ([f"FORA DA REGRA: {n}" for n in novas] + [f"SEM DEFINIÇÃO: {n}" for n in faltam] + [f"conhecida: {n}" for n in conhecidas]
                + [f"não compila sozinho: {s}" for s in sozinhos])
    if novas or faltam:
        return Result("alinhamento", FAIL, f"{len(novas)} struct(s) nova(s) fora do múltiplo de 4; {len(faltam)} declaração(ões) sem definição", detalhes)
    return Result("alinhamento", PASS, f"as structs do PS1 em múltiplos de 4 ({len(conhecidas)} conhecidas à parte) e o math_fix.h sem declaração solta", detalhes)


def v_central(a) -> Result:
    """ES16 (19/11/2026): a Central PRDS (tools/verify/central_prds.py): a ISO de entrega com o Game ID, a trava de memória
    e duas rodadas no PCSX2 com a rede própria da engine (o ping, as medidas, o jogo do PC aberto mandando a telemetria;
    o boot pela ISO abrindo o jogo de dentro do disco), sem nenhum endereço de rede na saída."""
    from central_prds import run_central_check  # noqa: E402
    from ps2 import _curto  # noqa: E402
    return run_central_check(a, Result, PASS, FAIL, SKIP, ROOT, run, tail, find_make, _curto)


CHECKS = {
    "alinhamento": v_alinhamento, "bancada": v_bancada, "central": v_central,
    "dotnet": v_dotnet, "runtime": v_runtime, "game": v_game, "iso": v_iso,
    "assets": v_assets, "antifake": v_antifake, "material": v_material, "pilha": v_pilha, "emulator": v_emulator, "hotreload": v_hotreload, "estrutura": v_estrutura, "erro": v_erro, "fita": v_fita, "ps2": v_ps2, "docs": v_docs, "auditoria": v_auditoria, "depurador": v_depurador, "rapido": v_rapido, "hl2": v_hl2,
    "pytools": v_pytools, "host": v_host, "origem": v_origem, "partida": v_partida, "sala": v_sala, "orcamento": v_orcamento, "rota": v_rota, "headless": v_headless, "multitap": v_multitap,
}
# regra 33 (29/11): as travas que cada gate pega (o DuckStation do PS1, o Play!/PCSX2 do PS2; a bancada abre os dois)
TRAVAS = {**{g: ("ps1",) for g in ("emulator", "rapido", "depurador", "hotreload", "fita", "partida", "erro", "sala", "rota",
                                    "estrutura", "multitap")},
          "ps2": ("ps2",), "hl2": ("ps2",), "central": ("ps2",), "bancada": ("ps1", "ps2")}
ALL_ORDER = ["dotnet", "headless", "pytools", "runtime", "game", "iso", "assets", "antifake", "material", "pilha", "emulator", "hotreload", "estrutura", "erro", "fita", "ps2", "docs", "auditoria", "depurador"]


def main() -> int:
    for stream in (sys.stdout, sys.stderr):
        try:
            stream.reconfigure(encoding="utf-8")
        except (AttributeError, ValueError):
            pass
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    sys.modules.setdefault("verify", sys.modules[__name__])
    import gate_trava  # noqa: E402  (29/11: lê o %TEMP% das travas antes da troca do TEMP logo abaixo)
    # regra 28 (21/11/2026): os temporários dos gates no <TEMP_DIR> (o C: está com pouco espaço); sem o D:, o de sempre
    temp_d = Path(tempfile.gettempdir()) / "vektor_verify"
    if Path("D:/").exists():
        try:
            temp_d.mkdir(parents=True, exist_ok=True)
            tempfile.tempdir = str(temp_d)
            os.environ["TMP"] = os.environ["TEMP"] = str(temp_d)
        except OSError:
            pass
    ap = argparse.ArgumentParser(description="Esteira de verificação honesta da Vektor Engine")
    ap.add_argument("checks", nargs="+", choices=list(CHECKS) + ["all"])
    ap.add_argument("--json", action="store_true")
    ap.add_argument("--allow-skip", action="store_true", help="não falhar por SKIP (deve ser explícito)")
    ap.add_argument("--cue", help="iso/emulator: caminho do .cue")
    ap.add_argument("--atualizar-imagens", action="store_true",
                    help="emulator (H3): as fotos de agora viram a referência do teste de imagem")
    ap.add_argument("--expect-exe", help="iso: EXE que deve estar no disco (comparação byte a byte)")
    ap.add_argument("--seconds", type=int, default=25, help="emulator: tempo máximo de execução")
    ap.add_argument("--marker", action="append", help="emulator: marcadores TTY exigidos")
    ap.add_argument("--project", default="MeuJogoPS1",
                    help="emulator: projeto em projects/ a compilar e jogar (padrão: o jogo de referência)")
    ap.add_argument("--rodadas", default="auto",
                    help="ps2: auto (o padrão: só as rodadas do que mudou desde o último commit), todas (o gate inteiro, antes de uma entrega) "
                         "ou pedaços dos nomes separados por vírgula (\"modelo3d,ps2gl\")")
    ap.add_argument("--sala", type=int, help="sala: o id da sala que o gate rápido mede (rooms.json)")
    a = ap.parse_args()
    names = ALL_ORDER if "all" in a.checks else a.checks
    results = []
    for n in names:
        t0 = time.time()
        try:
            # regra 33 (29/11): o gate que abre um emulador pega a trava dele antes e solta no fim (também no erro e
            # no Ctrl+C); ocupada por outro processo vivo, sai na hora com RC_OCUPADA, sem esperar
            with gate_trava.trava(TRAVAS.get(n, ()), n):
                r = CHECKS[n](a)
        except gate_trava.Ocupada as e:
            print(f"[OCUPADA] {n}: a trava do emulador é de outro gate: {e} (rode quando ele acabar; nada foi feito)", flush=True)
            return gate_trava.RC_OCUPADA
        except Exception as e:  # erro interno do verificador é FAIL, nunca PASS
            import traceback
            # o fim do traceback nos detalhes: sem ele um FileNotFoundError não diz qual arquivo nem onde
            r = Result(n, FAIL, f"erro interno do verificador: {e!r}", traceback.format_exc().strip().splitlines()[-8:])
        r.summary += f" [{time.time() - t0:.1f}s]"
        results.append(r)
        if not a.json:
            print(f"[{r.status}] {r.name}: {r.summary}")
            for d in r.details:
                print(f"        {d}")
            sys.stdout.flush()
    bad = [r for r in results if r.status == FAIL or (r.status == SKIP and not a.allow_skip)]
    if a.json:
        print(json.dumps({"ok": not bad, "results": [r.__dict__ for r in results]}, ensure_ascii=False, indent=2))
    else:
        print("=" * 60)
        print(f"RESULTADO: {'APROVADO' if not bad else 'REPROVADO'} "
              f"({sum(r.status == PASS for r in results)} PASS, "
              f"{sum(r.status == FAIL for r in results)} FAIL, "
              f"{sum(r.status == SKIP for r in results)} SKIP)")
    return 0 if not bad else 1


if __name__ == "__main__":
    sys.exit(main())
