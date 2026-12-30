#!/usr/bin/env python3
"""
tools/cdrom_master.py - Masterizador de imagem de CD-ROM do PlayStation (ISO9660, Mode 2 Form 1, 2352 B/setor).

Gera <out>.bin + <out>.cue com TODOS os arquivos da pasta --cd-dir (recursivo):
  * Primary Volume Descriptor com system id "PLAYSTATION" e o terminador;
  * path tables L (little-endian) e M (big-endian), usadas pelo CdSearchFile do PS1;
  * diretórios ISO9660 ordenados, arquivos contíguos;
  * setores com sync, cabeçalho MSF, subcabeçalho XA, EDC e ECC (RSPC P/Q) no padrão Yellow Book.

Faixas de áudio (CD-DA, Red Book) opcionais com --audio-track arquivo.wav (repetível; a primeira vira a faixa 2):
  * WAV PCM 16 bits, 44100 Hz, estéreo (mono é duplicado nos dois canais; outra taxa é erro: não há reamostragem);
  * cada faixa recebe pregap de 2 s (150 setores de silêncio, INDEX 00) mais até 74 setores para o INDEX 01 cair num
    segundo exato (o CdlGetTD do jogo só devolve minutos:segundos), e tem no mínimo 4 s (300 setores),
    que é a duração mínima de faixa do Red Book; o resto do último setor é completado com silêncio;
  * as amostras vão cruas (2352 bytes por setor, little-endian L/R), como na faixa de áudio de um CD comum.

Vídeo e áudio intercalados (.STR e .XA, feitos pelo psxavenc com "-t str" ou "-t xa"):
  * o arquivo vem em setores de 2336 bytes (Mode 2 sem sincronismo/cabeçalho: subcabeçalho de 8 bytes + dados);
  * cada setor é gravado como está no arquivo: Form 1 (vídeo, 2048 bytes, EDC e ECC) ou Form 2 (áudio XA, 2324 bytes,
    só EDC), pelo bit Form 2 do subcabeçalho; as duas cópias do subcabeçalho têm de ser iguais (senão é erro);
  * o tamanho no diretório é setores x 2048 (como o mkpsxiso), e o jogo lê em tempo real (CdlReadS + CdlModeRT): o
    drive toca o áudio XA sozinho e entrega só os setores de vídeo.

Área de sistema (setores 0-15) opcional com --system-area arquivo (Capítulo 4, licença):
  * sem a opção, segue o layout do psx-spx ("System Area") com zeros: setores 0-11 Mode 2 Form 1 e 12-15
    Mode 2 Form 2. O disco dá boot em emulador e em console com modchip, sem a tela de licença;
  * com a opção, o conteúdo vem do arquivo do PRÓPRIO usuário (o LICENSEA/E/J.DAT que a Sony entrega aos
    licenciados e que o CD Generator grava como "System Area File"). Nenhum dado da Sony vem com a engine;
  * formatos aceitos (16 setores, reconhecidos pelos próprios bytes): 16x2352 (setor cru com sincronismo),
    16x2336 (Mode 2 sem sincronismo/cabeçalho) e 16x2048 (só dados). Cabeçalho, EDC e ECC são recalculados
    para os LBAs 0-15; o subcabeçalho (Form 1/Form 2) do arquivo é mantido;
  * o setor 4 deve conter o texto de licença ("Licensed by" + "Sony Computer Entertainment ..."); a região
    encontrada é informada. Sem ele é erro (o arquivo não é de licença).

Índice do disco (DT-418, 23/10): a raiz ganha o arquivo CDINDEX.BIN com a posição (LBA) e o tamanho de cada arquivo,
calculados depois de arrumar o disco. O jogo lê o índice uma vez, no começo, e as leituras por nome (a sala nova na
troca de sala, os personagens, a música XA) vão direto para a posição, sem o CdSearchFile ler o diretório do disco.
Formato (little-endian): "CDX1", u32 quantidade, e por arquivo u32 hash, u32 LBA, u32 tamanho (o do diretório). O hash
é o FNV-1a de 32 bits do caminho em maiúsculas, com a barra invertida no começo e sem o ";1" (ASSETS/X.TMD com barras invertidas e uma no começo); dois
caminhos com o mesmo hash são erro (troque um nome).

Não existe fallback: qualquer problema (pasta ausente, SYSTEM.CNF ausente, EXE do BOOT ausente,
nome inválido) termina com código de saída diferente de 0 e nenhuma imagem é deixada para trás.

Uso:
  python tools/cdrom_master.py --cd-dir projects/MeuJogoPS1/cd \
      --out-bin projects/MeuJogoPS1/output/game.bin --out-cue projects/MeuJogoPS1/output/game.cue \
      [--audio-track music/01_TEMA.wav ...]
"""

from __future__ import annotations

import argparse
import re
import struct
import sys
import wave
from dataclasses import dataclass, field
from pathlib import Path

SECTOR_RAW = 2352
SECTOR_DATA = 2048
DIR_LIMITE_SDK = 4096  # QH2a: o buffer estático do diretório no CdSearchFile do SDK (sdk/src/psxcd_isofs.c)
AUDIO_PREGAP = 150        # 2 s a 75 setores/s (INDEX 00 de cada faixa de áudio)
AUDIO_MIN_SECTORS = 300   # 4 s: duração mínima de uma faixa no Red Book
SYNC = b"\x00" + b"\xff" * 10 + b"\x00"
FIXED_DATE = bytes([126, 10, 9, 0, 0, 0, 0])  # 2026-10-09 00:00:00 GMT (build reprodutível)

EXIT_OK, EXIT_INPUT, EXIT_NAME, EXIT_LAYOUT = 0, 2, 3, 4

FILE_NAME_RE = re.compile(r"^[A-Z0-9_]{1,8}(\.[A-Z0-9_]{0,3})?$")
DIR_NAME_RE = re.compile(r"^[A-Z0-9_]{1,8}$")


class MasterError(Exception):
    def __init__(self, code: int, message: str):
        super().__init__(message)
        self.code = code


# --------------------------------------------------------------------------- #
# EDC / ECC (Yellow Book). ECC conforme o algoritmo RSPC usado por ferramentas como o ECM.
# --------------------------------------------------------------------------- #

EDC_LUT = []
for _i in range(256):
    _e = _i
    for _ in range(8):
        _e = (_e >> 1) ^ 0xD8018001 if _e & 1 else _e >> 1
    EDC_LUT.append(_e)

ECC_F = [0] * 256
ECC_B = [0] * 256
for _i in range(256):
    _j = ((_i << 1) ^ (0x11D if _i & 0x80 else 0)) & 0xFF
    ECC_F[_i] = _j
    ECC_B[_i ^ _j] = _i


def edc(data: bytes | bytearray) -> int:
    crc = 0
    for b in data:
        crc = (crc >> 8) ^ EDC_LUT[(crc ^ b) & 0xFF]
    return crc


def _ecc_block(sector: bytearray, major_count: int, minor_count: int, major_mult: int,
               minor_inc: int, dest: int) -> None:
    size = major_count * minor_count
    src = 0x0C
    for major in range(major_count):
        index = (major >> 1) * major_mult + (major & 1)
        a = b = 0
        for _ in range(minor_count):
            temp = sector[src + index]
            index += minor_inc
            if index >= size:
                index -= size
            a ^= temp
            b ^= temp
            a = ECC_F[a]
        a = ECC_B[ECC_F[a] ^ b]
        sector[dest + major] = a
        sector[dest + major + major_count] = a ^ b


def ecc_generate(sector: bytearray) -> None:
    """Calcula P (172 B em 0x81C) e Q (104 B em 0x8C8). Em Mode 2 o cabeçalho conta como zero."""
    header = bytes(sector[12:16])
    sector[12:16] = b"\x00\x00\x00\x00"
    _ecc_block(sector, 86, 24, 2, 86, 0x81C)
    _ecc_block(sector, 52, 43, 86, 88, 0x8C8)
    sector[12:16] = header


def to_bcd(v: int) -> int:
    return ((v // 10) << 4) | (v % 10)


FORM2_DATA = 2324


def make_sector_form2(lba: int, data: bytes, subheader: bytes = b"\x00\x00\x20\x00") -> bytes:
    """Setor Mode 2 Form 2 (2324 bytes de dados, EDC em 92Ch, sem ECC)."""
    if len(data) > FORM2_DATA:
        raise ValueError("dados maiores que 2324 bytes")
    s = bytearray(SECTOR_RAW)
    s[0:12] = SYNC
    a = lba + 150
    s[12], s[13], s[14], s[15] = to_bcd(a // 4500), to_bcd((a // 75) % 60), to_bcd(a % 75), 0x02
    s[16:20] = subheader
    s[20:24] = subheader
    s[24:24 + len(data)] = data
    struct.pack_into("<I", s, 0x92C, edc(s[16:0x92C]))
    return bytes(s)


def make_sector(lba: int, data: bytes, submode: int = 0x08) -> bytes:
    """Setor Mode 2 Form 1 completo (2352 bytes)."""
    if len(data) > SECTOR_DATA:
        raise ValueError("dados maiores que 2048 bytes")
    s = bytearray(SECTOR_RAW)
    s[0:12] = SYNC
    a = lba + 150
    s[12], s[13], s[14], s[15] = to_bcd(a // 4500), to_bcd((a // 75) % 60), to_bcd(a % 75), 0x02
    sub = bytes([0, 0, submode, 0])
    s[16:20] = sub
    s[20:24] = sub
    s[24:24 + len(data)] = data
    struct.pack_into("<I", s, 0x818, edc(s[16:0x818]))
    ecc_generate(s)
    return bytes(s)


# --------------------------------------------------------------------------- #
# Árvore ISO9660
# --------------------------------------------------------------------------- #

@dataclass
class Node:
    name: str                      # nome ISO ("" para a raiz)
    is_dir: bool
    path: Path | None = None       # origem (arquivos)
    data: bytes = b""
    children: list["Node"] = field(default_factory=list)
    parent: "Node | None" = None
    lba: int = 0
    size: int = 0                  # bytes (diretórios: múltiplo de 2048)
    number: int = 0                # número no path table (diretórios)
    raw_sectors: int = 0           # .STR/.XA: setores de 2336 bytes gravados como estão (0 = arquivo comum)


def both32(v: int) -> bytes:
    return struct.pack("<I", v) + struct.pack(">I", v)


def both16(v: int) -> bytes:
    return struct.pack("<H", v) + struct.pack(">H", v)


def dir_record(node_lba: int, size: int, is_dir: bool, ident: bytes) -> bytes:
    ln = 33 + len(ident)
    if ln % 2:
        ln += 1
    r = bytearray(ln)
    r[0] = ln
    r[2:10] = both32(node_lba)
    r[10:18] = both32(size)
    r[18:25] = FIXED_DATE
    r[25] = 0x02 if is_dir else 0x00
    r[28:32] = both16(1)
    r[32] = len(ident)
    r[33:33 + len(ident)] = ident
    return bytes(r)


def iso_ident(node: Node) -> bytes:
    if node.is_dir:
        return node.name.encode("ascii")
    return (node.name + ";1").encode("ascii")


def build_tree(cd_dir: Path) -> Node:
    root = Node("", True, cd_dir)

    def walk(src: Path, node: Node) -> None:
        for p in sorted(src.iterdir(), key=lambda q: q.name.upper()):
            name = p.name
            if p.is_dir():
                if not DIR_NAME_RE.match(name):
                    raise MasterError(EXIT_NAME, f"nome de diretório inválido para ISO9660 do PS1: '{p}' (use A-Z, 0-9, _ e até 8 caracteres)")
                child = Node(name, True, p, parent=node)
                node.children.append(child)
                walk(p, child)
            elif p.is_file():
                if not FILE_NAME_RE.match(name):
                    raise MasterError(EXIT_NAME, f"nome de arquivo inválido para ISO9660 do PS1: '{p}' (formato 8.3 em maiúsculas)")
                data = p.read_bytes()
                if p.suffix.upper() in XA_EXTENSIONS:
                    n = check_xa_file(p, data)
                    node.children.append(Node(name, False, p, data=data, size=n * SECTOR_DATA, parent=node, raw_sectors=n))
                else:
                    node.children.append(Node(name, False, p, data=data, size=len(data), parent=node))
        names = [c.name for c in node.children]
        if len(set(names)) != len(names):
            raise MasterError(EXIT_NAME, f"nomes duplicados em '{src}'")

    walk(cd_dir, root)
    return root


XA_EXTENSIONS = (".STR", ".XA")
XA_SECTOR = 2336


def check_xa_file(path: Path, data: bytes) -> int:
    """Confere um .STR/.XA de setores de 2336 bytes e devolve quantos setores tem."""
    if len(data) == 0 or len(data) % XA_SECTOR:
        raise MasterError(EXIT_INPUT, f"'{path.name}': {len(data)} bytes não é um múltiplo de 2336 (setores Mode 2 do psxavenc -t str/xa)")
    n = len(data) // XA_SECTOR
    for i in range(n):
        s = data[i * XA_SECTOR:(i + 1) * XA_SECTOR]
        if s[0:4] != s[4:8]:
            raise MasterError(EXIT_INPUT, f"'{path.name}': setor {i} com as duas cópias do subcabeçalho diferentes")
    return n


def make_sector_raw2336(lba: int, raw: bytes) -> bytes:
    """Setor de um .STR/.XA: Form 2 (áudio) ou Form 1 (vídeo/dados) pelo subcabeçalho, com EDC/ECC recalculados."""
    sub = raw[0:4]
    if sub[2] & 0x20:
        return make_sector_form2(lba, raw[8:8 + FORM2_DATA], sub)
    return _make_sector_sub(lba, raw[8:8 + SECTOR_DATA], sub)


def _all_files(node: Node):
    for c in node.children:
        if c.is_dir:
            yield from _all_files(c)
        else:
            yield c


def dirs_bfs(root: Node) -> list[Node]:
    out, queue = [], [root]
    while queue:
        d = queue.pop(0)
        out.append(d)
        queue.extend(sorted((c for c in d.children if c.is_dir), key=lambda c: c.name))
    for i, d in enumerate(out, 1):
        d.number = i
    return out


def dir_contents(d: Node) -> bytes:
    """Registros do diretório; um registro nunca cruza a fronteira de setor."""
    parent = d.parent or d
    records = [dir_record(d.lba, d.size, True, b"\x00"), dir_record(parent.lba, parent.size, True, b"\x01")]
    for c in sorted(d.children, key=lambda c: iso_ident(c)):
        records.append(dir_record(c.lba, c.size, c.is_dir, iso_ident(c)))
    out = bytearray()
    for r in records:
        if (len(out) % SECTOR_DATA) + len(r) > SECTOR_DATA:
            out += bytes(SECTOR_DATA - (len(out) % SECTOR_DATA))
        out += r
    if len(out) % SECTOR_DATA:
        out += bytes(SECTOR_DATA - (len(out) % SECTOR_DATA))
    return bytes(out)


def dir_size(d: Node) -> int:
    # tamanho depende só da quantidade e dos nomes dos registros, não dos LBAs
    return len(dir_contents(d))


def path_table(dirs: list[Node], big_endian: bool) -> bytes:
    out = bytearray()
    fmt_i, fmt_h = (">I", ">H") if big_endian else ("<I", "<H")
    for d in dirs:
        ident = b"\x00" if d.parent is None else d.name.encode("ascii")
        parent_no = 1 if d.parent is None else d.parent.number
        out += bytes([len(ident), 0]) + struct.pack(fmt_i, d.lba) + struct.pack(fmt_h, parent_no) + ident
        if len(ident) % 2:
            out += b"\x00"
    return bytes(out)


def pvd(volume: str, total: int, pt_size: int, pt_l: int, pt_m: int, root: Node) -> bytes:
    s = bytearray(SECTOR_DATA)
    s[0] = 1
    s[1:6] = b"CD001"
    s[6] = 1
    s[8:40] = b"PLAYSTATION".ljust(32, b" ")
    s[40:72] = volume.encode("ascii").ljust(32, b" ")
    s[80:88] = both32(total)
    s[120:124] = both16(1)
    s[124:128] = both16(1)
    s[128:132] = both16(SECTOR_DATA)
    s[132:140] = both32(pt_size)
    struct.pack_into("<I", s, 140, pt_l)
    struct.pack_into(">I", s, 148, pt_m)
    s[156:190] = dir_record(root.lba, root.size, True, b"\x00")
    s[190:318] = volume.encode("ascii").ljust(128, b" ")
    s[318:446] = b"PS1ENGINE_STUDIO".ljust(128, b" ")
    s[446:574] = b"PS1ENGINE_STUDIO".ljust(128, b" ")
    s[574:702] = b"PLAYSTATION".ljust(128, b" ")
    for off in (702, 739, 776):
        s[off:off + 37] = b" " * 37
    date = b"2026100900000000\x00"
    unset = b"0000000000000000\x00"
    s[813:830] = date
    s[830:847] = date
    s[847:864] = unset
    s[864:881] = unset
    s[881] = 1
    return bytes(s)


def terminator() -> bytes:
    s = bytearray(SECTOR_DATA)
    s[0] = 0xFF
    s[1:6] = b"CD001"
    s[6] = 1
    return bytes(s)


def check_boot(root: Node) -> None:
    cnf = next((c for c in root.children if not c.is_dir and c.name == "SYSTEM.CNF"), None)
    if cnf is None:
        raise MasterError(EXIT_INPUT, "SYSTEM.CNF ausente na raiz da pasta do CD")
    m = re.search(rb"BOOT\s*=\s*cdrom:\\?\\?([^\s;]+)", cnf.data)
    if not m:
        raise MasterError(EXIT_INPUT, "SYSTEM.CNF sem linha 'BOOT = cdrom:\\\\<EXE>;1'")
    exe_name = m.group(1).decode("ascii", "replace").upper()
    exe = next((c for c in root.children if not c.is_dir and c.name == exe_name), None)
    if exe is None:
        raise MasterError(EXIT_INPUT, f"executável do BOOT '{exe_name}' ausente na raiz da pasta do CD")
    if exe.data[:8] != b"PS-X EXE":
        raise MasterError(EXIT_INPUT, f"'{exe_name}' não é um executável PS-X EXE")


LICENSE_LINE1 = b"          Licensed  by          "
LICENSE_REGIONS = {  # início da linha 2 do texto de licença (psx-spx, "System Area")
    b"Sony Computer Entertainment Amer": "América (LICENSEA)",
    b"Sony Computer Entertainment Euro": "Europa (LICENSEE)",
    b"Sony Computer Entertainment Inc.": "Japão (LICENSEJ)",
}


def load_system_area(path: Path) -> tuple[list[tuple[bytes, bytes]], str]:
    """16 setores (subcabeçalho de 4 bytes, dados) do arquivo de licença do usuário e a região encontrada."""
    if not path.is_file():
        raise MasterError(EXIT_INPUT, f"arquivo da área de sistema não existe: {path}")
    raw = path.read_bytes()
    out: list[tuple[bytes, bytes]] = []
    if len(raw) == 16 * SECTOR_RAW:
        for i in range(16):
            s = raw[i * SECTOR_RAW:(i + 1) * SECTOR_RAW]
            if s[0:12] != SYNC or s[15] != 2:
                raise MasterError(EXIT_INPUT, f"'{path.name}': setor {i} sem sincronismo Mode 2 (formato 16x2352)")
            out.append((s[16:20], s[24:24 + (FORM2_DATA if s[18] & 0x20 else SECTOR_DATA)]))
    elif len(raw) == 16 * 2336:
        for i in range(16):
            s = raw[i * 2336:(i + 1) * 2336]
            if s[0:4] != s[4:8]:
                raise MasterError(EXIT_INPUT, f"'{path.name}': setor {i} com subcabeçalho inconsistente (formato 16x2336)")
            out.append((s[0:4], s[8:8 + (FORM2_DATA if s[2] & 0x20 else SECTOR_DATA)]))
    elif len(raw) == 16 * SECTOR_DATA:
        for i in range(16):
            d = raw[i * SECTOR_DATA:(i + 1) * SECTOR_DATA]
            if i >= 12 and not any(d):
                out.append((b"\x00\x00\x20\x00", b""))  # 12-15 zerados: Form 2, como no layout do psx-spx
            else:
                out.append((b"\x00\x00\x00\x00", d))
    else:
        raise MasterError(EXIT_INPUT, f"'{path.name}' tem {len(raw)} bytes; a área de sistema são 16 setores "
                                      f"({16 * SECTOR_RAW}, {16 * 2336} ou {16 * SECTOR_DATA} bytes)")
    lic = out[4][1]
    if lic[0:32] != LICENSE_LINE1:
        raise MasterError(EXIT_INPUT, f"'{path.name}': o setor 4 não tem o texto de licença ('Licensed  by'); "
                                      "não parece um arquivo de licença")
    region = LICENSE_REGIONS.get(bytes(lic[32:64]), "região desconhecida")
    return out, region


def load_audio_track(path: Path) -> bytes:
    """Amostras PCM 16 bits estéreo 44,1 kHz do WAV, completadas até setores inteiros e ao mínimo de 4 s."""
    if not path.is_file():
        raise MasterError(EXIT_INPUT, f"faixa de áudio não existe: {path}")
    try:
        with wave.open(str(path), "rb") as w:
            ch, width, rate, n = w.getnchannels(), w.getsampwidth(), w.getframerate(), w.getnframes()
            frames = w.readframes(n)
    except (wave.Error, EOFError) as e:
        raise MasterError(EXIT_INPUT, f"'{path.name}' não é um WAV PCM legível: {e}") from e
    if width != 2 or rate != 44100 or ch not in (1, 2):
        raise MasterError(EXIT_INPUT, f"'{path.name}': precisa ser PCM 16 bits 44100 Hz mono/estéreo "
                                      f"(veio {width * 8} bits, {rate} Hz, {ch} canais)")
    if n == 0:
        raise MasterError(EXIT_INPUT, f"'{path.name}' não tem amostras")
    if ch == 1:
        out = bytearray(len(frames) * 2)
        lo, hi = frames[0::2], frames[1::2]
        out[0::4], out[1::4], out[2::4], out[3::4] = lo, hi, lo, hi  # L = R = amostra mono
        frames = bytes(out)
    sectors = max(AUDIO_MIN_SECTORS, (len(frames) + SECTOR_RAW - 1) // SECTOR_RAW)
    return frames + bytes(sectors * SECTOR_RAW - len(frames))


def _make_sector_sub(lba: int, data: bytes, subheader: bytes) -> bytes:
    """Form 1 com subcabeçalho completo do arquivo (arquivo/canal/codificação diferentes de zero)."""
    s = bytearray(make_sector(lba, data, subheader[2]))
    s[16:20] = subheader
    s[20:24] = subheader
    struct.pack_into("<I", s, 0x818, edc(s[16:0x818]))
    ecc_generate(s)
    return bytes(s)


def audio_pregaps(data_sectors: int, track_sectors: list[int]) -> list[int]:
    """Pregap de cada faixa de áudio: 2 s (150 setores) mais o que faltar para o INDEX 01 cair num segundo exato.

    O jogo acha o início da faixa pelo CdlGetTD, que devolve só minutos e segundos (sem o setor). Se o INDEX 01 não
    estiver num segundo inteiro, o jogo começa até 74 setores antes, dentro do pregap (INDEX 00, silêncio, tempo
    relativo contando para baixo) — a causa do DT-73. O tempo absoluto do CD tem +150 setores de lead-in, que é
    múltiplo de 75, então basta alinhar o LBA.
    """
    gaps = []
    pos = data_sectors
    for n in track_sectors:
        gap = AUDIO_PREGAP + (-(pos + AUDIO_PREGAP)) % 75
        gaps.append(gap)
        pos += gap + n
    return gaps


def msf(lba: int) -> str:
    return f"{lba // 4500:02d}:{lba // 75 % 60:02d}:{lba % 75:02d}"


INDEX_NAME = "CDINDEX.BIN"
INDEX_MAGIC = b"CDX1"


def index_hash(path: str) -> int:
    """FNV-1a de 32 bits do caminho em maiúsculas (a mesma conta do cd_stream.c do jogo)."""
    h = 0x811C9DC5
    for b in path.upper().encode("ascii"):
        h ^= b
        h = (h * 0x01000193) & 0xFFFFFFFF
    return h


def node_path(node: Node) -> str:
    parts = []
    while node.parent is not None:
        parts.append(node.name)
        node = node.parent
    return "\\" + "\\".join(reversed(parts))


def index_data(files: list[Node]) -> bytes:
    """O CDINDEX.BIN: cada arquivo do disco (menos o próprio índice) com a posição e o tamanho."""
    seen: dict[int, str] = {}
    out = bytearray(INDEX_MAGIC + struct.pack("<I", len(files)))
    for f in files:
        p = node_path(f)
        h = index_hash(p)
        if h in seen:
            raise MasterError(EXIT_NAME, f"'{p}' e '{seen[h]}' dão o mesmo número no índice do disco (troque um dos nomes)")
        seen[h] = p
        out += struct.pack("<III", h, f.lba, f.size)
    return bytes(out)


def load_order(path: Path | None) -> list[str]:
    """Item 58, 3b (23/10): a ordem dos arquivos no disco, um caminho do CD por linha (ex.: ASSETS/MODELS/SALA001.TMD),
    na ordem em que o jogo os lê. Vazio ou sem arquivo: a ordem de sempre (pasta por pasta, por nome)."""
    if path is None:
        return []
    if not path.is_file():
        raise MasterError(EXIT_INPUT, f"lista de ordem não existe: {path}")
    out = []
    for line in path.read_text(encoding="utf-8").splitlines():
        p = line.strip().replace("/", "\\").split(";")[0].upper()
        if p and not p.startswith("#"):
            out.append(p if p.startswith("\\") else "\\" + p)
    return out


def master(cd_dir: Path, out_bin: Path, out_cue: Path, volume: str,
           audio_tracks: list[Path] | None = None, system_area: Path | None = None,
           order: list[str] | None = None) -> tuple[int, int]:
    audio = [load_audio_track(p) for p in (audio_tracks or [])]
    sysarea = load_system_area(system_area)[0] if system_area else None
    if len(audio) > 98:
        raise MasterError(EXIT_LAYOUT, "no máximo 98 faixas de áudio (faixas 2..99)")
    if not cd_dir.is_dir():
        raise MasterError(EXIT_INPUT, f"pasta do CD não existe: {cd_dir}")
    if not re.match(r"^[A-Z0-9_]{1,32}$", volume):
        raise MasterError(EXIT_NAME, f"nome de volume inválido: '{volume}'")
    root = build_tree(cd_dir)
    check_boot(root)
    # o índice do disco (DT-418): o tamanho já entra na arrumação; o conteúdo vem depois, com as posições
    root.children = [c for c in root.children if c.name != INDEX_NAME]
    n_files = sum(1 for _ in _all_files(root))
    index = Node(INDEX_NAME, False, None, size=8 + 12 * n_files, parent=root)
    root.children.append(index)
    dirs = dirs_bfs(root)

    pt_size = len(path_table(dirs, False))
    if pt_size > SECTOR_DATA:
        raise MasterError(EXIT_LAYOUT, "path table maior que um setor (árvore de diretórios grande demais)")

    # Layout: 0-15 área de sistema, 16 PVD, 17 terminador, 18 path L, 19 path M, depois diretórios e arquivos.
    lba = 20
    for d in dirs:
        d.size = dir_size(d)
        d.lba = lba
        lba += d.size // SECTOR_DATA
        # QH2a (12/11/2026): o CdSearchFile do SDK lê o diretório num buffer estático de 4 KB (sdk/src/psxcd_isofs.c, a
        # DT-49); um diretório maior não é achado por ele (o jogo acha pelo CDINDEX.BIN). Antes travava o console.
        if d.size > DIR_LIMITE_SDK:
            print(f"[cdrom_master] AVISO: o diretório '{d.name or '/'}' tem {d.size} bytes ({len(d.children)} itens), acima dos "
                  f"{DIR_LIMITE_SDK} que o CdSearchFile do SDK lê: os arquivos dele só pelo índice do disco (CDINDEX.BIN)",
                  file=sys.stderr)
    # os arquivos da lista de ordem primeiro, um atrás do outro (as salas vizinhas perto no disco: a cabeça anda menos);
    # depois o resto, pasta por pasta e por nome, como sempre
    every = [c for d in dirs for c in sorted((c for c in d.children if not c.is_dir), key=lambda c: c.name)]
    by_path = {node_path(c).upper(): c for c in every}
    first = []
    for p in order or []:
        c = by_path.get(p)
        if c is not None and c not in first:
            first.append(c)
    files = []
    for c in first + [c for c in every if c not in first]:
        c.lba = lba
        lba += max(1, (c.size + SECTOR_DATA - 1) // SECTOR_DATA)
        files.append(c)
    total = lba
    index.data = index_data([f for f in files if f is not index])

    sectors: dict[int, tuple[bytes, int]] = {}
    for i in range(16):
        sectors[i] = (b"", 0x00)  # 0-11: Form 1 zerado; 12-15 vão como Form 2 zerado na gravação
    sectors[16] = (pvd(volume, total, pt_size, 18, 19, root), 0x09)
    sectors[17] = (terminator(), 0x89)
    sectors[18] = (path_table(dirs, False), 0x89)
    sectors[19] = (path_table(dirs, True), 0x89)
    for d in dirs:
        content = dir_contents(d)
        n = len(content) // SECTOR_DATA
        for i in range(n):
            sectors[d.lba + i] = (content[i * SECTOR_DATA:(i + 1) * SECTOR_DATA], 0x89 if i == n - 1 else 0x08)
    for f in files:
        if f.raw_sectors:
            for i in range(f.raw_sectors):
                sectors[f.lba + i] = (f.data[i * XA_SECTOR:(i + 1) * XA_SECTOR], -1)  # -1: setor de 2336 como está
            continue
        n = max(1, (f.size + SECTOR_DATA - 1) // SECTOR_DATA)
        for i in range(n):
            sectors[f.lba + i] = (f.data[i * SECTOR_DATA:(i + 1) * SECTOR_DATA], 0x89 if i == n - 1 else 0x08)

    pregaps = audio_pregaps(total, [len(pcm) // SECTOR_RAW for pcm in audio])
    out_bin.parent.mkdir(parents=True, exist_ok=True)
    tmp = out_bin.with_suffix(out_bin.suffix + ".tmp")
    try:
        with open(tmp, "wb") as fh:
            for i in range(total):
                if i < 16:
                    if sysarea:
                        sh, d = sysarea[i]
                        fh.write(make_sector_form2(i, d, sh) if sh[2] & 0x20 else _make_sector_sub(i, d, sh))
                    elif i >= 12:
                        fh.write(make_sector_form2(i, b""))
                    else:
                        fh.write(make_sector(i, b"", 0x00))
                    continue
                data, sub = sectors[i]
                fh.write(make_sector_raw2336(i, data) if sub < 0 else make_sector(i, data, sub))
            for pcm, gap in zip(audio, pregaps):
                fh.write(bytes(gap * SECTOR_RAW))
                fh.write(pcm)
            # pós-silêncio na última faixa: o fim do disco (lead-out) também num segundo exato. O CdlGetTD(0) do jogo devolve
            # o fim só em minutos e segundos; sem isto, a última faixa parecia até 74 setores mais curta (achado pelo
            # ps1cli run: a última música de um build real media 70 setores a menos que o WAV)
            if audio:
                end = total + sum(pregaps) + sum(len(pcm) // SECTOR_RAW for pcm in audio)
                fh.write(bytes(((-end) % 75) * SECTOR_RAW))
        tmp.replace(out_bin)
    finally:
        if tmp.exists():
            tmp.unlink()
    out_cue.parent.mkdir(parents=True, exist_ok=True)
    cue = f'FILE "{out_bin.name}" BINARY\n  TRACK 01 MODE2/2352\n    INDEX 01 00:00:00\n'
    pos = total
    for n, (pcm, gap) in enumerate(zip(audio, pregaps), start=2):
        cue += f"  TRACK {n:02d} AUDIO\n    INDEX 00 {msf(pos)}\n    INDEX 01 {msf(pos + gap)}\n"
        pos += gap + len(pcm) // SECTOR_RAW
    out_cue.write_text(cue, encoding="ascii")
    return total, len(files)


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description="Masterizador ISO9660 Mode 2 Form 1 para PlayStation")
    ap.add_argument("--cd-dir", required=True, help="pasta com o conteúdo do CD (SYSTEM.CNF, EXE, assets)")
    ap.add_argument("--out-bin", required=True)
    ap.add_argument("--out-cue", required=True)
    ap.add_argument("--volume", default="PS1GAME")
    ap.add_argument("--system-area", help="arquivo de licença do usuário (LICENSEx.DAT) para os setores 0-15")
    ap.add_argument("--ordem", help="lista de arquivos do CD na ordem em que o jogo lê (o build grava em build/cd_order.txt)")
    ap.add_argument("--audio-track", action="append", default=[],
                    help="WAV PCM 16 bits 44,1 kHz gravado como faixa CD-DA (repetível; a primeira é a faixa 2)")
    a = ap.parse_args(argv)
    try:
        region = load_system_area(Path(a.system_area))[1] if a.system_area else None
        order = load_order(Path(a.ordem) if a.ordem else None)
        total, nfiles = master(Path(a.cd_dir), Path(a.out_bin), Path(a.out_cue), a.volume,
                               [Path(p) for p in a.audio_track], Path(a.system_area) if a.system_area else None, order)
    except MasterError as e:
        print(f"[cdrom_master] ERRO: {e}", file=sys.stderr)
        return e.code
    print(f"[cdrom_master] {a.out_bin}: {total} setores ({total * SECTOR_RAW} bytes), {nfiles} arquivos"
          + (f", {len(a.audio_track)} faixa(s) de áudio" if a.audio_track else "")
          + (f", {len(order)} na ordem das salas" if order else "")
          + (f", área de sistema: {Path(a.system_area).name} ({region})" if a.system_area else
             ", área de sistema zerada (sem licença: boot em emulador ou console com modchip)"))
    return EXIT_OK


if __name__ == "__main__":
    sys.exit(main())
