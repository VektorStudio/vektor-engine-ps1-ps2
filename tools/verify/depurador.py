"""O gate "depurador" (G7e): o servidor MCP do depurador do PS1 (tools/ps1debug) contra o jogo de verdade.

Compila o MeuJogoPS1 numa cópia limpa (os assets pelo ps1cli, o make e o CD), abre o servidor MCP como o Claude Code
abre e chama as ferramentas pelo protocolo (tools/ps1debug/teste_ponta_a_ponta.py): o ELF compilado agora tem de
conferir com a RAM, o GPUSTAT e as interrupções lidos pela CPU emulada, a VRAM lida em PNG com mais de uma cor, o
diagnóstico com o relatório. Precisa do DuckStation com [Debug] EnableGDBServer = true.
"""
from __future__ import annotations

import re

import sys


def _mensagem_do_teste(saida: str) -> list[str]:
    """As linhas da mensagem do Assert que falhou (do "Mensagem de erro" até o rastreamento de pilha)."""
    linhas = saida.splitlines()
    for i, l in enumerate(linhas):
        if re.search(r"Mensagem de erro|Error Message", l):
            msg = []
            for m in linhas[i + 1:i + 8]:
                if re.search(r"Rastreamento de pilha|Stack Trace", m):
                    break
                if m.strip():
                    msg.append(m.strip())
            return msg
    return []
from pathlib import Path


def run_depurador_check(a, Result, PASS, FAIL, SKIP, find_duckstation, ROOT):
    import verify as v
    sys.path.insert(0, str(ROOT / "tools"))
    from ps1debug.sessao import gdb_ligado

    if find_duckstation() is None:
        return Result("depurador", SKIP, "DuckStation não encontrado")
    ligado, _ = gdb_ligado()
    if not ligado:
        return Result("depurador", SKIP, "o servidor GDB do DuckStation está desligado ([Debug] EnableGDBServer = true)")
    make = v.find_make()
    dotnet = v.find_dotnet_with_sdk()
    cli = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not make or not v.find_mips_bin() or not dotnet or not cli.exists():
        return Result("depurador", SKIP, "make, mipsel-none-elf-gcc ou o ps1cli.dll ausente (rode verify.py dotnet antes)")
    tmp = v.clean_copy(["projects/MeuJogoPS1", "runtime", "sdk", "engines/ps1", "cd", "tools/elf2exe.exe", "tools/cdrom_master.py"])
    try:
        jogo = tmp / "projects" / "MeuJogoPS1"
        st = v.run([dotnet, str(cli), "assets", str(jogo)])
        if st.returncode != 0:
            return Result("depurador", FAIL, "ps1cli assets falhou", v.tail(st.stdout + st.stderr, 10))
        r = v.run([make, "-C", str(jogo), "all", "iso"], env=v.build_env())
        if r.returncode != 0:
            return Result("depurador", FAIL, "make all iso falhou", v.tail(r.stdout + r.stderr, 10))
        saida = ROOT / "tools" / "verify" / "saida"
        saida.mkdir(parents=True, exist_ok=True)
        png = saida / "depurador_vram.png"
        t = v.run([sys.executable, str(ROOT / "tools" / "ps1debug" / "teste_ponta_a_ponta.py"), "--cue", str(jogo / "output" / "game.cue"),
                   "--elf", str(jogo / "build" / "MAIN.ELF"), "--png", str(png)], timeout=600)
        linhas = (t.stdout + t.stderr).splitlines()
        ok = t.returncode == 0 and any(l.startswith("RESULTADO: OK") for l in linhas)
        # a aba 🐞 Depurador do Studio (item 8, 23/10) contra o mesmo jogo no DuckStation: conectar, registradores, memória,
        # ponto de parada pelo nome, passo, pausar (DepuradorNoDuckStationTests, com o PS1_DUCKSTATION_GDB)
        import os
        import subprocess
        proc = subprocess.Popen([str(find_duckstation()), "-fastboot", "-nogui", "--", str(jogo / "output" / "game.cue")],
                                stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        try:  # 12/11/2026: a janela fora da tela, sem roubar o foco (janela_fundo.py; PS_JANELA_VISIVEL=1 mostra)
            import janela_fundo
            janela_fundo.Fundo(proc)
        except Exception:  # noqa: BLE001 - sem o segundo plano o gate roda igual
            pass
        try:
            env = dict(os.environ, PS1_DUCKSTATION_GDB=f"{gdb_ligado()[1]};{jogo}")
            ta = v.run([dotnet, "test", str(ROOT / "tests" / "Ps1Engine.Tests"), "-c", "Release", "--filter", "FullyQualifiedName~DepuradorNoDuckStationTests"],
                       env=env, timeout=900)
        finally:
            proc.kill()
        aba_ok = ta.returncode == 0 and "Aprovado!" in (ta.stdout + ta.stderr)
        linhas.append("aba do Studio: " + ("conectou, pausou, parou no VSync pelo nome e andou um passo" if aba_ok
                                           else "FALHOU: " + " | ".join(_mensagem_do_teste(ta.stdout + ta.stderr) or v.tail(ta.stdout + ta.stderr, 6))))
        ok = ok and aba_ok
        detalhes = [l[:240] for l in linhas if l.startswith(("aba do Studio", "initialize", "conferir", "cpu", "cop0", "gpu", "irq", "spu:", "vram", "rodar_ate", "diagnosticar", "   ", "FALHA", "RESULTADO", "36 ", "tty"))]
        return Result("depurador", PASS if ok else FAIL,
                      "o servidor MCP leu a CPU, a RAM, o hardware e a VRAM do jogo no DuckStation e fez o diagnóstico" if ok else "o teste de ponta a ponta falhou",
                      detalhes + ([f"imagem da VRAM lida: {png}"] if png.exists() else []))
    finally:
        import shutil
        shutil.rmtree(tmp, ignore_errors=True)
