"""Testes do tools/cdrom_master.py. Rodar: python -m unittest discover tools/verify/tests"""

import importlib.util
import struct
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]


def _load(name: str, path: Path):
    spec = importlib.util.spec_from_file_location(name, path)
    mod = importlib.util.module_from_spec(spec)
    sys.modules[name] = mod
    spec.loader.exec_module(mod)
    return mod


cm = _load("cdrom_master", ROOT / "tools" / "cdrom_master.py")
verify = _load("verify_mod", ROOT / "tools" / "verify" / "verify.py")


def fake_exe(text_size: int = 2048) -> bytes:
    hdr = bytearray(0x800)
    hdr[0:8] = b"PS-X EXE"
    struct.pack_into("<IIII", hdr, 0x10, 0x80010000, 0, 0x80010000, text_size)
    hdr[0x4C:0x4C + 20] = b"Sony Computer Ent.  "[:20]
    body = bytes((i * 7 + 1) & 0xFF for i in range(text_size))
    return bytes(hdr) + body


class CdromMasterTests(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="cdm_"))
        self.cd = self.tmp / "cd"
        self.cd.mkdir()
        (self.cd / "SYSTEM.CNF").write_bytes(b"BOOT = cdrom:\\MAIN.EXE;1\r\nTCB = 4\r\nEVENT = 16\r\nSTACK = 801FFFF0\r\n")
        (self.cd / "MAIN.EXE").write_bytes(fake_exe())

    def run_master(self):
        return cm.main(["--cd-dir", str(self.cd), "--out-bin", str(self.tmp / "o" / "g.bin"),
                        "--out-cue", str(self.tmp / "o" / "g.cue")])

    def check(self):
        return verify.check_disc(self.tmp / "o" / "g.cue", self.cd / "MAIN.EXE")

    def test_minimal_disc_is_valid(self):
        self.assertEqual(self.run_master(), 0)
        problems, info = self.check()
        self.assertEqual(problems, [], info)

    def test_file_of_5kb_takes_3_sectors_and_round_trips(self):
        payload = bytes(range(256)) * 20  # 5120 bytes
        (self.cd / "DATA.BIN").write_bytes(payload)
        self.assertEqual(self.run_master(), 0)
        img = verify.DiscImage(self.tmp / "o" / "g.bin")
        pvd = img.user_data(16)
        root = pvd[156:190]
        entries = img.dir_entries(struct.unpack_from("<I", root, 2)[0], struct.unpack_from("<I", root, 10)[0])
        lba, size, _ = entries["DATA.BIN;1"]
        self.assertEqual(size, 5120)
        self.assertEqual(img.read_extent(lba, size), payload)
        # arquivos em ordem alfabética e contíguos: DATA.BIN (3 setores) e logo depois MAIN.EXE
        self.assertEqual(entries["MAIN.EXE;1"][0], lba + 3)

    def test_directory_above_the_sdk_buffer_warns(self):
        # QH2a (12/11/2026): o CdSearchFile do SDK lê o diretório num buffer de 4 KB; o diretório maior sai com o aviso
        import contextlib
        import io
        (self.cd / "MODELS").mkdir()
        for i in range(120):
            (self.cd / "MODELS" / f"R16C{i:03d}.TMD").write_bytes(b"\x41\x00\x00\x00" + bytes(60))
        err = io.StringIO()
        with contextlib.redirect_stderr(err):
            self.assertEqual(self.run_master(), 0)
        self.assertIn("MODELS", err.getvalue())
        self.assertIn("CdSearchFile", err.getvalue())
        # e o diretório pequeno não avisa
        err2 = io.StringIO()
        (self.cd / "POUCOS").mkdir()
        (self.cd / "POUCOS" / "A.BIN").write_bytes(bytes(4))
        with contextlib.redirect_stderr(err2):
            self.run_master()
        self.assertNotIn("POUCOS", err2.getvalue())

    def test_subdirectory_becomes_iso_directory(self):
        (self.cd / "ASSETS").mkdir()
        (self.cd / "ASSETS" / "ROOM.TIM").write_bytes(b"\x10\x00\x00\x00" + bytes(60))
        self.assertEqual(self.run_master(), 0)
        img = verify.DiscImage(self.tmp / "o" / "g.bin")
        root = img.user_data(16)[156:190]
        entries = img.dir_entries(struct.unpack_from("<I", root, 2)[0], struct.unpack_from("<I", root, 10)[0])
        self.assertTrue(entries["ASSETS"][2])
        sub = img.dir_entries(entries["ASSETS"][0], entries["ASSETS"][1])
        self.assertIn("ROOM.TIM;1", sub)
        # path table com 2 diretórios
        pt = img.user_data(struct.unpack_from("<I", img.user_data(16), 140)[0])
        self.assertEqual(struct.unpack_from("<I", img.user_data(16), 132)[0], 10 + 8 + 6)

    def test_disc_index_has_the_position_of_every_file(self):
        """DT-418: o CDINDEX.BIN da raiz tem, para cada arquivo, o LBA e o tamanho do diretório (o jogo lê por ele)."""
        (self.cd / "ASSETS").mkdir()
        (self.cd / "ASSETS" / "SALA001.TMD").write_bytes(bytes(5000))
        (self.cd / "CDINDEX.BIN").write_bytes(b"velho")  # um índice antigo na pasta é trocado pelo novo
        self.assertEqual(self.run_master(), 0)
        img = verify.DiscImage(self.tmp / "o" / "g.bin")
        root = img.user_data(16)[156:190]
        entries = img.dir_entries(struct.unpack_from("<I", root, 2)[0], struct.unpack_from("<I", root, 10)[0])
        sub = img.dir_entries(entries["ASSETS"][0], entries["ASSETS"][1])
        lba, size, _ = entries["CDINDEX.BIN;1"]
        data = img.read_extent(lba, size)
        self.assertEqual(data[:4], b"CDX1")
        n = struct.unpack_from("<I", data, 4)[0]
        idx = {struct.unpack_from("<I", data, 8 + 12 * i)[0]: struct.unpack_from("<II", data, 12 + 12 * i) for i in range(n)}
        self.assertEqual(n, 3)  # SYSTEM.CNF, MAIN.EXE e a sala (o índice não entra nele mesmo)
        self.assertEqual(idx[cm.index_hash("\\ASSETS\\SALA001.TMD")], sub["SALA001.TMD;1"][:2])
        self.assertEqual(idx[cm.index_hash("\\MAIN.EXE")], entries["MAIN.EXE;1"][:2])
        self.assertEqual(idx[cm.index_hash("\\system.cnf")], entries["SYSTEM.CNF;1"][:2])  # maiúsculas ou não, o mesmo
        # o hash é o FNV-1a de 32 bits (o mesmo do cd_stream.c)
        self.assertEqual(cm.index_hash(""), 0x811C9DC5)
        self.assertEqual(cm.index_hash("A"), 0xC40BF6CC)  # FNV-1a de "A" (o caminho vai em maiúsculas)
        self.assertEqual(cm.index_hash("a"), 0xC40BF6CC)

    def test_order_list_puts_the_room_files_together(self):
        """Item 58, 3b: os arquivos da lista de ordem vêm primeiro e um atrás do outro, mesmo em pastas diferentes; o
        resto continua por pasta e nome; o índice acha todos; um caminho que não existe é ignorado."""
        for d in ("MODELS", "TEXTURES"):
            (self.cd / "ASSETS" / d).mkdir(parents=True)
        (self.cd / "ASSETS" / "MODELS" / "A.TMD").write_bytes(bytes(3000))
        (self.cd / "ASSETS" / "MODELS" / "B.TMD").write_bytes(bytes(5000))
        (self.cd / "ASSETS" / "TEXTURES" / "TB.TIM").write_bytes(bytes(100))
        (self.cd / "ASSETS" / "TEXTURES" / "TA.TIM").write_bytes(bytes(100))
        ordem = self.tmp / "ordem.txt"
        ordem.write_text("# comentário\nassets/models/B.TMD\nASSETS/TEXTURES/TB.TIM;1\nASSETS/NAO/EXISTE.TMD\n", encoding="utf-8")
        self.assertEqual(cm.main(["--cd-dir", str(self.cd), "--out-bin", str(self.tmp / "o" / "g.bin"),
                                  "--out-cue", str(self.tmp / "o" / "g.cue"), "--ordem", str(ordem)]), 0)
        img = verify.DiscImage(self.tmp / "o" / "g.bin")
        root = img.user_data(16)[156:190]
        entries = img.dir_entries(struct.unpack_from("<I", root, 2)[0], struct.unpack_from("<I", root, 10)[0])
        assets = img.dir_entries(entries["ASSETS"][0], entries["ASSETS"][1])
        models = img.dir_entries(assets["MODELS"][0], assets["MODELS"][1])
        texs = img.dir_entries(assets["TEXTURES"][0], assets["TEXTURES"][1])
        b, tb = models["B.TMD;1"][0], texs["TB.TIM;1"][0]
        self.assertEqual(tb, b + 3)  # B.TMD (5000 bytes, 3 setores) e logo a textura dela, de outra pasta
        files = [models["A.TMD;1"][0], texs["TA.TIM;1"][0], entries["MAIN.EXE;1"][0]]
        self.assertTrue(all(x > tb for x in files))  # o resto depois
        problems, _ = self.check()
        self.assertEqual(problems, [])
        # o índice continua achando cada arquivo onde ele ficou
        lba, size, _ = entries["CDINDEX.BIN;1"]
        data = img.read_extent(lba, size)
        n = struct.unpack_from("<I", data, 4)[0]
        idx = {struct.unpack_from("<I", data, 8 + 12 * i)[0]: struct.unpack_from("<II", data, 12 + 12 * i) for i in range(n)}
        self.assertEqual(idx[cm.index_hash("\\ASSETS\\MODELS\\B.TMD")][0], b)
        self.assertEqual(idx[cm.index_hash("\\ASSETS\\TEXTURES\\TB.TIM")][0], tb)

    def test_all_sectors_have_valid_edc_and_ecc(self):
        self.assertEqual(self.run_master(), 0)
        raw = (self.tmp / "o" / "g.bin").read_bytes()
        for lba in range(len(raw) // 2352):
            s = bytearray(raw[lba * 2352:(lba + 1) * 2352])
            if s[18] & 0x20:  # Form 2 (setores 12-15 da área de sistema, layout do psx-spx)
                self.assertIn(lba, range(12, 16))
                self.assertEqual(struct.unpack_from("<I", s, 0x92C)[0], cm.edc(s[16:0x92C]), f"EDC Form 2 lba {lba}")
                continue
            self.assertEqual(struct.unpack_from("<I", s, 0x818)[0], cm.edc(s[16:0x818]), f"EDC lba {lba}")
            t = bytearray(s)
            cm.ecc_generate(t)
            self.assertEqual(t[0x81C:], s[0x81C:], f"ECC lba {lba}")

    def test_missing_system_cnf_fails(self):
        (self.cd / "SYSTEM.CNF").unlink()
        self.assertEqual(self.run_master(), cm.EXIT_INPUT)
        self.assertFalse((self.tmp / "o" / "g.bin").exists())

    def test_missing_boot_exe_fails(self):
        (self.cd / "MAIN.EXE").unlink()
        self.assertEqual(self.run_master(), cm.EXIT_INPUT)

    def test_invalid_name_fails(self):
        (self.cd / "iso.xml").write_text("x")
        self.assertEqual(self.run_master(), cm.EXIT_NAME)

    def test_missing_cd_dir_fails(self):
        rc = cm.main(["--cd-dir", str(self.tmp / "nao_existe"), "--out-bin", str(self.tmp / "g.bin"),
                      "--out-cue", str(self.tmp / "g.cue")])
        self.assertEqual(rc, cm.EXIT_INPUT)

    def write_wav(self, name: str, seconds: float, channels: int = 2, rate: int = 44100) -> Path:
        import math
        import wave
        path = self.tmp / name
        n = int(seconds * rate)
        pcm = bytearray()
        for i in range(n):
            v = int(8000 * math.sin(2 * math.pi * 440 * i / rate))
            pcm += struct.pack("<h", v) * channels
        with wave.open(str(path), "wb") as w:
            w.setnchannels(channels)
            w.setsampwidth(2)
            w.setframerate(rate)
            w.writeframes(bytes(pcm))
        return path

    def test_audio_tracks_follow_red_book_layout(self):
        a = self.write_wav("a.wav", 1.0)           # curta: completada até 4 s (300 setores)
        b = self.write_wav("b.wav", 4.0, channels=1)  # mono: vira estéreo, 4 s = 300 setores exatos
        rc = cm.main(["--cd-dir", str(self.cd), "--out-bin", str(self.tmp / "o" / "g.bin"),
                      "--out-cue", str(self.tmp / "o" / "g.cue"), "--audio-track", str(a), "--audio-track", str(b)])
        self.assertEqual(rc, 0)
        problems, info = self.check()
        self.assertEqual(problems, [], info)
        self.assertIn("2 faixa(s) de áudio CD-DA", info)
        cue = (self.tmp / "o" / "g.cue").read_text()
        raw = (self.tmp / "o" / "g.bin").read_bytes()
        # fim dos dados = INDEX 00 da faixa 2 no .cue (mm:ss:ff)
        mm, ss, ff = (int(x) for x in cue.split("TRACK 02 AUDIO")[1].split("INDEX 00 ")[1][:8].split(":"))
        data = (mm * 60 + ss) * 75 + ff
        # pregap de 2 s + o que faltar para o INDEX 01 cair num segundo exato (o jogo só lê m:s pelo CdlGetTD)
        g2 = 150 + (-(data + 150)) % 75
        g3 = 150 + (-(data + g2 + 300 + 150)) % 75
        self.assertIn(f"TRACK 02 AUDIO\n    INDEX 00 {cm.msf(data)}\n    INDEX 01 {cm.msf(data + g2)}", cue)
        self.assertIn(f"TRACK 03 AUDIO\n    INDEX 00 {cm.msf(data + g2 + 300)}\n    INDEX 01 {cm.msf(data + g2 + 300 + g3)}", cue)
        self.assertEqual((data + g2) % 75, 0)
        self.assertEqual((data + g2 + 300 + g3) % 75, 0)
        # pregap em silêncio; primeira amostra da faixa 2 = 0 (seno) e a segunda igual à do WAV
        self.assertEqual(len(raw) // 2352, data + g2 + 300 + g3 + 300)
        self.assertEqual(raw[data * 2352:(data + g2) * 2352], bytes(g2 * 2352))
        t2 = (data + g2) * 2352
        import math
        v1 = int(8000 * math.sin(2 * math.pi * 440 / 44100))
        self.assertEqual(raw[t2:t2 + 8], struct.pack("<hhhh", 0, 0, v1, v1))
        # mono duplicado: L == R em toda a faixa 3
        t3 = (data + 600) * 2352
        self.assertEqual(raw[t3:t3 + 2352][0::4], raw[t3:t3 + 2352][2::4])

    def test_last_track_ends_on_a_whole_second(self):
        # 5,01 s = 376 setores: sem o pós-silêncio, o fim do disco cairia no meio de um segundo e o CdlGetTD(0) (só m:s)
        # mostraria a última faixa mais curta do que ela é
        a = self.write_wav("a.wav", 5.01)
        rc = cm.main(["--cd-dir", str(self.cd), "--out-bin", str(self.tmp / "o" / "g.bin"),
                      "--out-cue", str(self.tmp / "o" / "g.cue"), "--audio-track", str(a)])
        self.assertEqual(rc, 0)
        problems, info = self.check()
        self.assertEqual(problems, [], info)
        raw = (self.tmp / "o" / "g.bin").read_bytes()
        cue = (self.tmp / "o" / "g.cue").read_text()
        mm, ss, ff = (int(x) for x in cue.split("TRACK 02 AUDIO")[1].split("INDEX 01 ")[1][:8].split(":"))
        start = (mm * 60 + ss) * 75 + ff
        total = len(raw) // 2352
        self.assertEqual(total % 75, 0)                 # o fim do disco num segundo exato
        self.assertTrue(0 <= total - (start + 376) < 75)  # só o silêncio que faltava
        self.assertEqual(raw[(start + 376) * 2352:], bytes((total - start - 376) * 2352))

    def str_sectors(self):
        """3 setores como o psxavenc -t str: vídeo (Form 1, submodo 0x48), áudio XA (Form 2, 0x64) e vídeo."""
        out = b""
        for k, sm in enumerate((0x48, 0x64, 0x48)):
            sub = bytes([1, 0, sm, 0x01 if sm == 0x64 else 0])
            body = bytes(((k * 31 + i) & 0xFF) for i in range(2328))
            out += sub + sub + body
        return out

    def test_str_file_keeps_form1_video_and_form2_audio_sectors(self):
        (self.cd / "VIDEO").mkdir()
        raw = self.str_sectors()
        (self.cd / "VIDEO" / "ABERT.STR").write_bytes(raw)
        self.assertEqual(self.run_master(), 0)
        problems, _ = self.check()
        self.assertEqual(problems, [])  # EDC de todos os setores (Form 1 e Form 2) confere
        img = verify.DiscImage(self.tmp / "o" / "g.bin")
        root = img.user_data(16)[156:190]
        entries = img.dir_entries(struct.unpack_from("<I", root, 2)[0], struct.unpack_from("<I", root, 10)[0])
        sub = img.dir_entries(entries["VIDEO"][0], entries["VIDEO"][1])
        lba, size, _ = sub["ABERT.STR;1"]
        self.assertEqual(size, 3 * 2048)  # tamanho no diretório: setores x 2048, como o mkpsxiso
        for k in range(3):
            s = img.sector(lba + k)
            self.assertEqual(s[16:24], raw[k * 2336:k * 2336 + 8])  # subcabeçalho do arquivo
            n = 2324 if raw[k * 2336 + 2] & 0x20 else 2048
            self.assertEqual(s[24:24 + n], raw[k * 2336 + 8:k * 2336 + 8 + n])  # dados como estão

    def test_str_file_with_wrong_size_or_subheader_fails(self):
        (self.cd / "BAD.STR").write_bytes(self.str_sectors()[:-1])
        self.assertEqual(self.run_master(), cm.EXIT_INPUT)
        raw = bytearray(self.str_sectors())
        raw[2336 + 6] ^= 0x20  # a 2ª cópia do subcabeçalho do setor 1 difere
        (self.cd / "BAD.STR").write_bytes(bytes(raw))
        self.assertEqual(self.run_master(), cm.EXIT_INPUT)
        self.assertFalse((self.tmp / "o" / "g.bin").exists())

    def test_audio_track_with_wrong_rate_fails(self):
        a = self.write_wav("a.wav", 0.5, rate=22050)
        rc = cm.main(["--cd-dir", str(self.cd), "--out-bin", str(self.tmp / "o" / "g.bin"),
                      "--out-cue", str(self.tmp / "o" / "g.cue"), "--audio-track", str(a)])
        self.assertEqual(rc, cm.EXIT_INPUT)
        self.assertFalse((self.tmp / "o" / "g.bin").exists())


def synthetic_license(region_line: bytes) -> list[bytes]:
    """16 setores de dados de uma área de sistema SINTÉTICA: só o texto do setor 4 segue o formato do psx-spx;
    o resto é padrão de teste (nenhum dado da Sony)."""
    sectors = []
    for i in range(16):
        if i == 4:
            d = b"          Licensed  by          " + region_line
        elif 5 <= i <= 11:
            d = bytes((i * 31 + k) & 0xFF for k in range(2048))
        else:
            d = b""
        sectors.append(d + bytes(2048 - len(d)))
    return sectors


class SystemAreaTests(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="cdm_sa_"))
        self.cd = self.tmp / "cd"
        self.cd.mkdir()
        (self.cd / "SYSTEM.CNF").write_bytes(b"BOOT = cdrom:\\MAIN.EXE;1\r\nTCB = 4\r\nEVENT = 16\r\nSTACK = 801FFFF0\r\n")
        (self.cd / "MAIN.EXE").write_bytes(fake_exe())
        self.data = synthetic_license(b"Sony Computer Entertainment Amer  ica ")

    def master(self, lic: Path):
        return cm.main(["--cd-dir", str(self.cd), "--out-bin", str(self.tmp / "o" / "g.bin"),
                        "--out-cue", str(self.tmp / "o" / "g.cue"), "--system-area", str(lic)])

    def assert_system_area(self):
        problems, info = verify.check_disc(self.tmp / "o" / "g.cue", self.cd / "MAIN.EXE")
        self.assertEqual(problems, [], info)
        self.assertIn("área de sistema: texto de licença presente", info)
        img = verify.DiscImage(self.tmp / "o" / "g.bin")
        for lba in range(16):
            s = img.sector(lba)
            self.assertEqual(s[12:15], bytes([0x00, 0x02, lba + 0x00 if lba < 10 else lba + 6]), f"MSF lba {lba}")
            if lba < 12:
                self.assertEqual(img.user_data(lba), self.data[lba], f"dados lba {lba}")

    def test_user_data_format_2048(self):
        lic = self.tmp / "LICENSEA.DAT"
        lic.write_bytes(b"".join(self.data))
        self.assertEqual(self.master(lic), 0)
        self.assert_system_area()
        self.assertEqual(cm.load_system_area(lic)[1], "América (LICENSEA)")

    def test_raw_format_2352_keeps_subheaders(self):
        raw = b"".join(cm.make_sector(i + 1000, d, 0x00) if i < 12 else cm.make_sector_form2(i + 1000, b"")
                       for i, d in enumerate(self.data))  # LBAs errados de propósito: o masterizador refaz
        lic = self.tmp / "LICENSEA.DAT"
        lic.write_bytes(raw)
        self.assertEqual(self.master(lic), 0)
        self.assert_system_area()
        img = verify.DiscImage(self.tmp / "o" / "g.bin")
        self.assertTrue(img.sector(13)[18] & 0x20, "setor 13 deveria continuar Form 2")

    def test_mode2_format_2336(self):
        raw = b"".join(cm.make_sector(i, d, 0x00)[16:] for i, d in enumerate(self.data))
        lic = self.tmp / "LICENSEA.DAT"
        lic.write_bytes(raw)
        self.assertEqual(self.master(lic), 0)
        self.assert_system_area()

    def test_wrong_size_and_missing_text_fail(self):
        bad = self.tmp / "X.DAT"
        bad.write_bytes(bytes(1000))
        self.assertEqual(self.master(bad), cm.EXIT_INPUT)
        bad.write_bytes(bytes(16 * 2048))
        self.assertEqual(self.master(bad), cm.EXIT_INPUT)
        self.assertFalse((self.tmp / "o" / "g.bin").exists())


if __name__ == "__main__":
    unittest.main()
