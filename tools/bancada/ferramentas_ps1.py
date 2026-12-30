"""BC25 (14/11/2026): monta a pasta local das ferramentas do disco da bancada do PS1.

O usuário entregou as ferramentas em Downloads/ps1 toolsss (extraídas em D:\\ps1_toolsss_extraido) e liberou, para uso
pessoal, pôr tudo no disco da bancada (inclusive o da Sony). Este script copia os programas que rodam no PS1 para a pasta
local (fora do git: projects/MeuJogoPS1/bancada/ferramentas_locais) e escreve o FERRAM.TXT que o menu Ferramentas lê.
Nada é executado: só cópia e a leitura da ISO9660 da imagem do disco de serviço da Sony (para tirar o PSX.EXE de dentro).

    python -I tools/bancada/ferramentas_ps1.py --origem D:/ps1_toolsss_extraido --saida projects/MeuJogoPS1/bancada/ferramentas_locais

O FERRAM.TXT: uma linha por programa, "ARQUIVO.EXE|nome|o que faz" (os nomes ISO9660 nível 1, na raiz do disco).
"""
from __future__ import annotations

import argparse
import shutil
import struct
import sys
from pathlib import Path


def arquivo_da_imagem(imagem: Path, nome: str) -> bytes:
    """Um arquivo da raiz de uma imagem .bin crua (2352 bytes por setor) ou .iso (2048)."""
    dados = imagem.read_bytes()
    cru = len(dados) % 2352 == 0 and dados[0:12] == b"\x00" + b"\xff" * 10 + b"\x00"

    def setor(n: int) -> bytes:
        if cru:
            b = n * 2352
            off = 24 if dados[b + 15] == 2 else 16
            return dados[b + off:b + off + 2048]
        return dados[n * 2048:(n + 1) * 2048]

    pvd = setor(16)
    if pvd[1:6] != b"CD001":
        raise ValueError(f"{imagem}: sem ISO9660")
    raiz = pvd[156:190]
    lba, tam = struct.unpack_from("<I", raiz, 2)[0], struct.unpack_from("<I", raiz, 10)[0]
    for i in range((tam + 2047) // 2048):
        s, p = setor(lba + i), 0
        while p < 2048 and s[p]:
            r = s[p:p + s[p]]
            if r[33:33 + r[32]].decode("ascii", "replace").upper() == nome.upper() + ";1":
                el, et = struct.unpack_from("<I", r, 2)[0], struct.unpack_from("<I", r, 10)[0]
                return b"".join(setor(el + k) for k in range((et + 2047) // 2048))[:et]
            p += s[p]
    raise FileNotFoundError(f"{nome} não está em {imagem}")


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--origem", required=True, type=Path)
    ap.add_argument("--saida", required=True, type=Path)
    ap.add_argument("--testes", type=Path, help="a pasta extraída do tests.zip do ps1-tests (a versão pronta)")
    ap.add_argument("--armips", type=Path, help="o armips.exe, para montar o lado do console do PSn00b-Debugger")
    a = ap.parse_args()
    o, s = a.origem, a.saida
    s.mkdir(parents=True, exist_ok=True)
    linhas, faltam = [], []

    def copiar(rel: str, destino: str) -> bool:
        f = o / rel
        if not f.is_file():
            faltam.append(rel)
            return False
        shutil.copyfile(f, s / destino)
        return True

    # o disco de serviço do controle analógico da Sony (Europa): o PSX.EXE de dentro da imagem
    img = o / "AnalogControllerServiceDiscEurope.7z" / "Analog Controller Service Disc (Europe).7z_x" / "Analog Controller Service Disc (Europe).bin"
    if img.is_file():
        (s / "ANALOG.EXE").write_bytes(arquivo_da_imagem(img, "PSX.EXE"))
        linhas.append("ANALOG.EXE|Disco de serviço do controle analógico (Sony, Europa)|o teste oficial do DualShock: botões, analógicos e motores")
    else:
        faltam.append(str(img))
    # o psxtest (Haunted, 2012): músicas para os alto-falantes, pixels mortos, botões
    if copiar("psxtest/PSXTEST/PSXTEST.EXE", "PSXTEST.EXE"):
        linhas.append("PSXTEST.EXE|psxtest (Haunted, 2012)|3 músicas para os alto-falantes, pixels mortos e os botões")
    # o RetroRegen, SEM MODIFICAR (a licença): os quatro arquivos do disco dele, na raiz, com a licença junto
    rr = "RetroRegen-PS1-Test-latest/RetroRegen-PS1-Test-v0.1.23/"
    # os quatro arquivos tirados da própria imagem do disco dele (iguais byte a byte ao que ele grava no CD)
    ok = (o / rr / "RetroRegen-PS1-Test.bin").is_file()
    if ok:
        for n in ("RRTEST.EXE", "RRLITE.EXE", "VERIFY.BIN", "README.TXT"):
            (s / n).write_bytes(arquivo_da_imagem(o / rr / "RetroRegen-PS1-Test.bin", n))
    else:
        faltam.append(rr + "RetroRegen-PS1-Test.bin")
    copiar(rr + "LICENSE.txt", "RRLICENS.TXT")
    if ok:
        linhas.append("RRTEST.EXE|RetroRegen PS1 Test (completo)|a suíte de teste de hardware da Retro Regen (sem modificar)")
        linhas.append("RRLITE.EXE|RetroRegen PS1 Test (leve)|a versão leve da suíte da Retro Regen (sem modificar)")
    # BC25b: as faixas do YEDS-18 (o CD de teste de áudio da Sony) viram faixas de áudio do disco da bancada, para a sonda
    # do áudio do CD. Só o que cabe nos 80 minutos do CD-R de 700 MB junto com os ~45 min de dados (o PADRAO.BIN de
    # 200.000 setores): fica de fora a faixa 19 (o concerto de 40 min). O ffmpeg (tools/ffmpeg) converte o FLAC no WAV de
    # CD (44,1 kHz, 16 bits, estéreo) que o cdrom_master.py grava; o FAIXAS.TXT diz a faixa do disco de cada uma
    yeds = o / "YEDS-18" / "Sony - 2000 - Sony YEDS-18 Test CD [FLAC]"
    audio = s / "audio"
    faixas = []
    if yeds.is_dir():
        audio.mkdir(exist_ok=True)
        import shutil as _sh
        import subprocess
        ffmpeg = _sh.which("ffmpeg")
        for flac in sorted(yeds.glob("*.flac")):
            n = int(flac.name.split(".")[0])
            if n == 19:
                continue
            wav = audio / f"{n:02d}.wav"
            if not wav.is_file() and ffmpeg:
                subprocess.run([ffmpeg, "-v", "error", "-y", "-i", str(flac), "-ar", "44100", "-ac", "2", "-sample_fmt", "s16", str(wav)], check=True)
            if wav.is_file():
                # a faixa do disco: a 1 é a de dados; as de áudio seguem a ordem dos arquivos
                titulo = flac.stem.split(" - ", 1)[-1]
                faixas.append(f"{len(faixas) + 2}|{n}|{titulo}")
        (s / "FAIXAS.TXT").write_text("\n".join(faixas) + "\n", encoding="utf-8")
        print(f"{len(faixas)} faixa(s) de áudio do YEDS-18 em {audio}")
    else:
        faltam.append(str(yeds))
    # BC25d: o joymon (WTFPL): o monitor que fala com o PC pela porta do controle (uma UART feita em software nos pinos /SEL
    # e /ACK; precisa do cabo com o diodo do README dele e do programa do PC, na pasta tool/). Montado aqui do fonte, com o
    # mipsel-none-elf do projeto; o <regdef.h> do Linux que ele pede (só os nomes dos registradores) é o tools/bancada/inc
    jm = o / "joymon-master" / "joymon-master" / "monitor"
    gcc = shutil.which("mipsel-none-elf-gcc")
    if (jm / "monitor.S").is_file() and gcc:
        import subprocess
        import tempfile
        with tempfile.TemporaryDirectory() as tmp:
            t = Path(tmp)
            inc = Path(__file__).resolve().parent / "inc"
            subprocess.run([gcc, "-O1", "-EL", "-march=r3000", "-mfp32", "-mno-abicalls", "-fno-pic", f"-I{inc}", "-c", str(jm / "monitor.S"), "-o", str(t / "m.o")],
                           check=True)
            subprocess.run([str(Path(gcc).with_name(Path(gcc).name.replace("gcc", "ld"))), "-T", str(jm / "monitor.ld"), str(t / "m.o"), "-o", str(t / "m.exe")],
                           check=True)
            exe = (t / "m.exe").read_bytes()
        if exe[:8] == b"PS-X EXE":
            (s / "JOYMON.EXE").write_bytes(exe)
            linhas.append("JOYMON.EXE|joymon (monitor pela porta do controle)|conversa com o PC por um cabo na porta do controle (veja o README do joymon)")
        else:
            faltam.append("joymon: a montagem não deu um PS-X EXE")
    else:
        faltam.append(f"{jm / 'monitor.S'} (ou o mipsel-none-elf-gcc no PATH)")
    # BC25d: o ps1-tests (MIT; a versão pronta build-158 da página dele, baixada em 14/11 com o aval do usuário). A maioria
    # dos testes só escreve o resultado no TTY (a saída de depuração, que o console não mostra sem cabo); entram no menu só
    # os que mostram na tela ou tocam. O cdrom/terminal fica de fora: manda qualquer comando ao leitor, inclusive os de teste
    # que ajustam o servo (a regra da bancada: só os que leem)
    pt = a.testes
    if pt and pt.is_dir():
        for rel, nome, titulo, desc in (
            ("gpu/benchmark/benchmark.exe", "PT_BENCH.EXE", "ps1-tests: GPU benchmark", "a velocidade de desenho do GPU, na tela"),
            ("gpu/animated-triangle/animated-triangle.exe", "PT_TRIAN.EXE", "ps1-tests: triângulo girando", "o desenho com buffer duplo, na tela"),
            ("gpu/transparency/transparency.exe", "PT_TRANS.EXE", "ps1-tests: transparência", "os 4 modos de mistura do GPU, na tela"),
            ("spu/stereo/stereo.exe", "PT_STERE.EXE", "ps1-tests: som estéreo", "vozes tocadas na esquerda e na direita"),
        ):
            f = pt / rel
            if f.is_file() and f.read_bytes()[:8] == b"PS-X EXE":
                shutil.copyfile(f, s / nome)
                linhas.append(f"{nome}|{titulo}|{desc}")
            else:
                faltam.append(str(f))
    # BC25d: o PSn00b-Debugger (GPL-3; o uso pessoal da bancada): o lado do console é o monitor.bin e o patch.bin, montados
    # pelo armips (baixado em 14/11 com o aval do usuário). Não abre pelo menu: o programa do PC o manda pelo cabo serial,
    # com o LITELOAD 1.3 no console (o README dele). Fica guardado em ferramentas_locais/debugger (fora do disco)
    dbg = o / "PSn00b-Debugger-master" / "PSn00b-Debugger-master" / "monitor"
    if a.armips and a.armips.is_file() and (dbg / "monitor.asm").is_file():
        import subprocess
        import tempfile
        with tempfile.TemporaryDirectory() as tmp:
            t = Path(tmp)
            for f in list(dbg.glob("*.asm")) + list(dbg.glob("*.inc")):
                shutil.copyfile(f, t / f.name)
            for asm in ("monitor.asm", "patch.asm"):
                subprocess.run([str(a.armips), asm], cwd=t, check=True)
            (s / "debugger").mkdir(exist_ok=True)
            for b in ("monitor.bin", "patch.bin"):
                shutil.copyfile(t / b, s / "debugger" / b)
        print(f"PSn00b-Debugger: monitor.bin e patch.bin em {s / 'debugger'} (o lado do console; vai pelo cabo serial)")
    # DT-480: a área de sistema (o texto de licença e o logo, setores 0 a 15) do disco da bancada, tirada do licensee.dat
    # europeu que vem no joymon (o README dele: os consoles europeus são os únicos que conferem a região do jogo, então o
    # disco com a licença europeia dá boot em todo console desbloqueado; o psx-spx, "CDROM Disk Format": a BIOS americana
    # aceita qualquer logo, a europeia 4.x e a japonesa conferem). O arquivo vem em 12 setores de 2336 bytes (o formato do
    # mkpsxiso); o cdrom_master.py quer 16: os setores 12 a 15 entram vazios em Mode 2 Form 2, como no layout do psx-spx.
    lic = o / "joymon-master" / "joymon-master" / "monitor" / "licensee.dat"
    if lic.is_file():
        d = lic.read_bytes()
        if len(d) == 12 * 2336 and b"Licensed  by" in d[4 * 2336:5 * 2336]:
            vazio = b"\x00\x00\x20\x00" * 2 + bytes(2336 - 8)
            (s / "licenca").mkdir(exist_ok=True)
            (s / "licenca" / "LICENSEE.DAT").write_bytes(d + vazio * 4)
            print(f"área de sistema europeia em {s / 'licenca' / 'LICENSEE.DAT'} (16 setores)")
        else:
            faltam.append(f"{lic} (não tem 12 setores de 2336 bytes com o texto de licença)")
    else:
        faltam.append(str(lic))
    (s / "FERRAM.TXT").write_text("\n".join(linhas) + "\n", encoding="utf-8")
    print(f"{len(linhas)} ferramenta(s) em {s}; FERRAM.TXT escrito")
    for f in faltam:
        print(f"  ! não achado: {f}")
    return 0 if linhas else 1


if __name__ == "__main__":
    sys.exit(main())
