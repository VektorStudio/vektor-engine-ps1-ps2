"""HL7 (lado do PC): as falas e os sons de um mapa, com as legendas, para o PS2.

O caminho, medido em 21/11/2026 na d1_trainstation_01:
  - as cenas do mapa (o SceneFile dos logic_choreographed_scene) estão compiladas no Xbox (scenes/*.xcd, "xvcd"): cada
    fala aparece como o nome do script de som (ex.: "breencast.br_welcome01");
  - os scripts de som (scripts/*.txt, KeyValues) ligam o nome ao arquivo (o "wave" ou a lista do "rndwave");
  - as falas em inglês ficam no zip0_xbox_english/sound, os outros sons no zip0_xbox/sound; o .wav do Xbox tem um
    cabeçalho próprio e IMA ADPCM de 4 bits (o vgmstream lê; a fala já vem a 22.050 Hz e mono);
  - as legendas ficam no resource/closecaption_english.dat ("VCCD" versão 1): o diretório traz o CRC32 do nome do script
    em minúsculas, o bloco, o deslocamento e o tamanho; o texto é UTF-16.

Saída (fora do git, no D:): 03_CONVERTIDO/sons/<mapa>/ com cada som em PCM de 16 bits na taxa da regra do porte
(hl2_parametros.json, audio) e o falas_<mapa>.json com o nome do script, o arquivo, a duração e a legenda em inglês (a
tradução em pt-BR vai no campo "pt").

Uso: python tools/hl2/vozes.py <mapa>
"""
from __future__ import annotations

import json
import re
import struct
import subprocess
import sys
import zlib
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config, mapa
from tools.hl2.bsp import Bsp

VGMSTREAM = config.RAIZ / "0_FERRAMENTAS" / "vgmstream" / "vgmstream-cli.exe"
_TOKEN = re.compile(r'"([^"]*)"|([{}])|([^\s{}"]+)')


def _tokens(texto: str):
    for linha in texto.splitlines():
        linha = linha.split("//", 1)[0]
        for a, b, c in _TOKEN.findall(linha):
            yield a if a or (not b and not c) else (b or c)


def scripts_de_som(pasta: Path) -> dict[str, list[str]]:
    """{nome do script em minúsculas: [arquivos]} de todos os scripts/*.txt."""
    saida: dict[str, list[str]] = {}
    for arq in sorted(pasta.glob("*.txt")):
        toks = list(_tokens(arq.read_text(encoding="latin-1")))
        i = 0
        while i < len(toks) - 1:
            if toks[i + 1] == "{" and toks[i] not in ("{", "}"):
                nome, i, prof, ondas = toks[i].lower(), i + 2, 1, []
                while i < len(toks) and prof:
                    t = toks[i]
                    if t == "{":
                        prof += 1
                    elif t == "}":
                        prof -= 1
                    elif t.lower() == "wave" and i + 1 < len(toks):
                        ondas.append(toks[i + 1]); i += 1
                    i += 1
                if ondas:
                    saida.setdefault(nome, ondas)
                continue
            i += 1
    return saida


def legendas(dat: Path) -> dict[int, str]:
    """{CRC32 do nome em minúsculas: texto} do closecaption do Xbox (VCCD versão 1)."""
    d = dat.read_bytes()
    if d[:4] != b"VCCD":
        raise ValueError(f"{dat}: não é VCCD")
    versao, _blocos, tam_bloco, n_dir, ini_dados = struct.unpack_from("<5i", d, 4)
    if versao != 1:
        raise ValueError(f"{dat}: versão {versao}; medido só a 1")
    saida = {}
    for k in range(n_dir):
        crc, bloco, desl, tam = struct.unpack_from("<IiHH", d, 24 + k * 12)
        o = ini_dados + bloco * tam_bloco + desl
        saida[crc] = d[o:o + tam].decode("utf-16-le").rstrip("\0")
    return saida


def _crc(nome: str) -> int:
    return zlib.crc32(nome.lower().encode("ascii")) & 0xFFFFFFFF


def _achar(onda: str) -> Path | None:
    rel = onda.lstrip("*#@<>^)}!?").replace("\\", "/").replace("$gender01", "male01")
    for raiz in (config.ARQUIVOS / "zip0_xbox_english" / "sound", config.ARQUIVOS / "zip0_xbox" / "sound", config.ARQUIVOS / "disco" / "sound"):
        for r in (rel, rel.rsplit(".", 1)[0] + ".wav"):  # a música do disco do Xbox é .wav, o script diz .mp3
            p = raiz / r
            # o .wav de 20 bytes do pacote é só o cabeçalho do som em fluxo; o som de verdade fica no disco
            if p.exists() and p.stat().st_size > 64:
                return p
    return None


def falas_do_mapa(nome: str) -> dict:
    bsp = Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / f"{nome}.bsp")
    scripts = scripts_de_som(config.ARQUIVOS / "zip0_xbox" / "scripts")
    usados: dict[str, str] = {}
    for e in bsp.entidades_lista():
        cena = e.get("SceneFile")
        if cena:
            xcd = config.ARQUIVOS / "zip0_xbox" / cena.replace("\\", "/").replace(".vcd", ".xcd")
            if xcd.exists():
                for s in re.findall(rb"[A-Za-z0-9_]+\.[A-Za-z0-9_.]+", xcd.read_bytes()):
                    t = s.decode("ascii").lower()
                    # o byte antes do nome às vezes cola uma letra (o tamanho): tenta também sem o primeiro caractere
                    for c in (t, t[1:]):
                        if c in scripts:
                            usados.setdefault(c, cena)
                            break
        for chave in ("message", "MoveSound", "StopSound"):
            v = e.get(chave, "").lower()
            if v in scripts:
                usados.setdefault(v, e.get("classname"))
    return {"scripts": scripts, "usados": usados}


def converter(nome: str) -> dict:
    par = json.loads(mapa.PARAMETROS.read_text(encoding="utf-8"))["audio"]
    taxa = par["efeitos_e_vozes_hz"]
    r = falas_do_mapa(nome)
    caps = legendas(config.ARQUIVOS / "zip0_xbox" / "resource" / "closecaption_english.dat")
    pasta = config.CONVERTIDO / "sons" / nome
    pasta.mkdir(parents=True, exist_ok=True)
    saida, faltando, total_amostras = [], [], 0
    for script, origem in sorted(r["usados"].items()):
        for onda in r["scripts"][script]:
            arq = _achar(onda)
            if arq is None:
                faltando.append(onda)
                continue
            # a música vai a 44,1 kHz em estéreo pelo disco; as falas e os efeitos a 22.050 Hz em mono (a regra do porte)
            musica = "/music/" in arq.as_posix().lower()
            hz, canais = (par["musica_hz"], 2) if musica else (taxa, 1)
            destino = pasta / (arq.stem + ".wav")
            if not destino.exists():
                tmp = destino.with_suffix(".tmp.wav")
                ff = next(Path("tools/ffmpeg").glob("*/bin/ffmpeg.exe"))
                fonte = arq
                if subprocess.run([str(VGMSTREAM), "-o", str(tmp), str(arq)], capture_output=True).returncode == 0:
                    fonte = tmp
                # sem o cabeçalho do Xbox (a música do disco é um .wav comum): o ffmpeg lê direto
                subprocess.run([str(ff), "-y", "-v", "error", "-i", str(fonte), "-ac", str(canais), "-ar", str(hz), "-c:a", "pcm_s16le", str(destino)], check=True)
                if tmp.exists():
                    tmp.unlink()
            n = (destino.stat().st_size - 44) // (2 * canais)
            if not musica:
                total_amostras += n
            saida.append({"script": script, "origem": origem, "arquivo": destino.name, "segundos": round(n / hz, 3), "musica": musica,
                          "legenda_en": caps.get(_crc(script)), "pt": None})
    # a tradução em pt-BR (feita à mão, fora do git: deriva do texto da Valve)
    trad = pasta / "legendas_ptbr.json"
    pt = json.loads(trad.read_text(encoding="utf-8")) if trad.exists() else {}
    for f in saida:
        f["pt"] = pt.get(f["script"])
    sem_traducao = sorted({f["script"] for f in saida if (f["legenda_en"] or "").strip() and not f["pt"]})
    vag = total_amostras * 16 // 28  # o ADPCM da SPU2: 16 bytes a cada 28 amostras (só as falas e os efeitos)
    rel = {"mapa": nome, "scripts": len(r["usados"]), "arquivos": len(saida), "faltando": faltando,
           "com_legenda": sum(1 for s in saida if s["legenda_en"]), "segundos": round(total_amostras / taxa, 1),
           "bytes_vag_estimados": vag, "taxa_hz": taxa, "legendas_sem_traducao": sem_traducao}
    (pasta / f"falas_{nome}.json").write_text(json.dumps({"relatorio": rel, "falas": saida}, indent=1, ensure_ascii=False), encoding="utf-8")
    return rel


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    print(json.dumps(converter(argv[1]), indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
