"""O teste de ponta a ponta do depurador: abre o servidor MCP como o Claude Code abre (um processo, JSON-RPC por linha),
dá boot no jogo no DuckStation e chama as ferramentas. Sai com 0 se tudo respondeu como deveria.

Uso: python tools/ps1debug/teste_ponta_a_ponta.py [--cue jogo.cue --elf MAIN.ELF] [--png saida.png]
(o gate: python tools/verify/verify.py depurador, que compila o jogo antes, numa cópia limpa).
"""
from __future__ import annotations

import argparse
import base64
import json
import re
import subprocess
import sys
import time
from pathlib import Path

AQUI = Path(__file__).resolve().parent


class Cliente:
    def __init__(self):
        self.p = subprocess.Popen([sys.executable, str(AQUI / "servidor_mcp.py")], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                  stderr=subprocess.PIPE, text=True, encoding="utf-8")
        self.id = 0

    def chamar(self, metodo: str, params: dict | None = None) -> dict:
        self.id += 1
        self.p.stdin.write(json.dumps({"jsonrpc": "2.0", "id": self.id, "method": metodo, "params": params or {}}) + "\n")
        self.p.stdin.flush()
        linha = self.p.stdout.readline()
        if not linha:
            raise RuntimeError("o servidor caiu: " + self.p.stderr.read()[-2000:])
        return json.loads(linha)

    def ferramenta(self, nome: str, **args) -> tuple[dict | str, list]:
        r = self.chamar("tools/call", {"name": nome, "arguments": args})["result"]
        texto = r["content"][0]["text"]
        if r["isError"]:
            raise RuntimeError(f"{nome}: {texto}")
        return json.loads(texto), r["content"][1:]

    def fechar(self):
        try:
            self.p.stdin.close()
            self.p.wait(30)
        except (OSError, subprocess.TimeoutExpired):
            self.p.kill()


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--cue")
    ap.add_argument("--elf")
    ap.add_argument("--png")
    ap.add_argument("--projeto", default="MeuJogoPS1")
    a = ap.parse_args()
    falhas: list[str] = []
    c = Cliente()
    try:
        init = c.chamar("initialize", {"protocolVersion": "2024-11-05", "capabilities": {}, "clientInfo": {"name": "teste", "version": "1"}})
        print("initialize:", init["result"]["serverInfo"])
        nomes = [t["name"] for t in c.chamar("tools/list")["result"]["tools"]]
        print(f"{len(nomes)} ferramentas")
        if len(nomes) < 25:
            falhas.append(f"só {len(nomes)} ferramentas")
        args = {"projeto": a.projeto}
        if a.cue:
            args["cue"] = a.cue
        if a.elf:
            args["elf"] = a.elf
        print("sessao_abrir:", c.ferramenta("sessao_abrir", **args)[0])
        # espera o jogo carregar uma fonte na VRAM: o próprio jogo escreve no TTY onde ela ficou ("FONTLOAD OK PIXEL
        # img=832,0 256x60"), a referência independente para conferir a leitura da VRAM
        fonte = None
        for _ in range(90):
            time.sleep(1)
            linhas = c.ferramenta("tty", filtro="FONTLOAD OK")[0]["linhas"]
            m = next((re.search(r"img=(\d+),(\d+) (\d+)x(\d+)", l) for l in linhas if "img=" in l), None)
            if m:
                fonte = tuple(int(g) for g in m.groups())
                break
        print("fonte na VRAM pelo TTY:", fonte)
        if fonte is None:
            falhas.append("o jogo não escreveu FONTLOAD OK no TTY em 90 s")
        est, _ = c.ferramenta("sessao_estado")
        print("sessao_estado:", est)
        conf, _ = c.ferramenta("conferir_executavel")
        print("conferir_executavel:", conf.get("confere"), conf.get("diferencas"))
        if a.cue and conf.get("confere") is not True:
            falhas.append("o ELF compilado agora não confere com a RAM")
        cpu, _ = c.ferramenta("cpu_registradores")
        print("cpu: pc", cpu["pc"], cpu["funcao"])
        cop0, _ = c.ferramenta("cop0")
        print("cop0: SR", cop0["SR"]["valor"], "CAUSE", cop0["CAUSE"]["ExcCode"])
        gpu, _ = c.ferramenta("gpu_status")
        print("gpu:", gpu["valor"], gpu["resolucao"], gpu["video"], "tela ligada" if gpu["tela_ligada"] else "tela desligada")
        if not gpu["valor"].startswith("0x") or gpu["valor"] == "0x00000000":
            falhas.append("o GPUSTAT veio vazio")
        irq, _ = c.ferramenta("interrupcoes")
        print("irq:", irq)
        if not int(irq["I_MASK"], 16) & 1:
            falhas.append("o VBLANK está mascarado num jogo que roda (esperava o IRQ0 ligado)")
        dma, _ = c.ferramenta("dma")
        print("dma: DPCR", dma["DPCR"]["valor"])
        spu, _ = c.ferramenta("spu_estado")
        print("spu:", spu["SPUCNT"]["valor"], spu["volume_principal"])
        print("spu_vozes(0):", c.ferramenta("spu_vozes", voz=0)[0])
        print("timers:", c.ferramenta("timers")[0])
        print("cdrom:", c.ferramenta("cdrom_estado")[0])
        print("sio:", c.ferramenta("controle_sio")[0])
        print("memoria_controle:", c.ferramenta("memoria_controle")[0])
        print("desmontar:", "\n  ".join(c.ferramenta("desmontar", n=8)[0]["codigo"]))
        print("pilha:", c.ferramenta("pilha", palavras=32)[0]["possiveis_chamadas"][:5])
        print("ler_memoria:", c.ferramenta("ler_memoria", onde="0x80010000", tamanho=32)[0])
        print("amostrar_pc:", c.ferramenta("amostrar_pc", vezes=6)[0])
        # a VRAM: pausa no VSync (um ponto do quadro em que a GPU acabou) e lê a tela mostrada
        vs = c.ferramenta("rodar_ate", onde="VSync", prazo=5)[0] if conf.get("confere") is not False else {"chegou": False}
        print("rodar_ate VSync:", vs)
        if fonte:
            fx, fy, fw, fh = fonte
            # o atlas da fonte: 4 bits por pixel (o font.c escreve a largura da VRAM vezes 4: 4 pixels por palavra de 16 bits)
            r, img = c.ferramenta("vram_ler", x=fx, y=fy, largura=max(1, fw // 4), altura=fh, **({"arquivo": a.png} if a.png else {}))
            print("vram_ler (a fonte):", r)
            if r["cores_distintas"] < 3 or r["pretos"] == r["pixels"]:
                falhas.append(f"a área da fonte na VRAM ({fx},{fy}) não tem o desenho dela: {r}")
            if not img or base64.b64decode(img[0]["data"])[:4] != b"\x89PNG":
                falhas.append("a VRAM não veio como PNG")
        tela, _ = c.ferramenta("vram_ler", x=0, y=0, largura=320, altura=480)
        print("vram_ler (as duas telas):", tela)
        c.ferramenta("continuar")
        d, _ = c.ferramenta("diagnosticar")
        print("diagnosticar:", d["resumo"], "->", d["arquivo"])
        for ach in d["achados"]:
            print("  ", ach["gravidade"], ach["o_que"])
        jogo_tty = c.ferramenta("tty", filtro="PS1ENGINE")[0]["linhas"]
        print("tty:", len(jogo_tty), "linhas do jogo")
        print("sessao_fechar:", c.ferramenta("sessao_fechar")[0])
    except Exception as e:  # noqa: BLE001
        falhas.append(str(e))
        try:
            c.ferramenta("sessao_fechar")
        except Exception:  # noqa: BLE001
            pass
    finally:
        c.fechar()
    for f in falhas:
        print("FALHA:", f)
    print("RESULTADO:", "OK" if not falhas else f"{len(falhas)} falha(s)")
    return 1 if falhas else 0


if __name__ == "__main__":
    sys.exit(main())
