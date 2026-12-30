"""O item 55 (o Mesh Depth) no gate ps2: as contas de referência, escritas de novo aqui, para conferir o que o jogo fez.

- _lutador_referencia: a física dos lutadores em ponto fixo (engines/ps2/modelo3d/src/lutador.c, Fisica e o roteiro do
  LUTADORTEST), as mesmas regras em Python, com a divisão de inteiros do C (truncar para o zero).
"""
from __future__ import annotations

from pathlib import Path

LB_ESQ, LB_DIR, LB_CIMA, LB_BAIXO, LB_ATQ, LB_PULO = 1, 2, 4, 8, 16, 32
VEL, PULO, GRAV, DESCE = 50, 67, 3, 10


def _div(a: int, b: int) -> int:
    """A divisão de inteiros do C (trunca para o zero)."""
    q = abs(a) // abs(b)
    return q if (a >= 0) == (b > 0) else -q


def _roteiro(i: int, q: int) -> int:
    if i == 0:
        if q < 40:
            return LB_DIR
        if 40 <= q < 42:
            return LB_PULO
        if 120 <= q < 122:
            return LB_BAIXO | LB_PULO
        return 0
    if i == 1:
        return LB_ESQ if q < 200 else 0
    if i == 2:
        return LB_PULO if (10 <= q < 12) or (30 <= q < 32) else 0
    if 5 <= q < 7:
        return LB_PULO | LB_ESQ
    return LB_ESQ if q < 60 else 0


def _chao_em(x: int, y0: int, y1: int, descendo: bool, chao: int, plats: list[tuple[int, int, int]]) -> tuple[int, int]:
    h, qual = chao, -1
    if not descendo:
        for k, (x0, x1, y) in enumerate(plats):
            if x0 <= x <= x1 and y0 >= y >= y1 and y > h:
                h, qual = y, k
    return h, qual


def _lutador_referencia(quadros: int = 240) -> str:
    """O resultado do LUTADORTEST: "x,y,vx,vy,lado,no_chao,plataforma" de cada um dos 4 lutadores no fim."""
    xmin, xmax, chao = -3000, 3000, 0
    plats = [(-500, 500, 400)]
    ls = []
    for i in range(4):
        ls.append(dict(x=(1 if i % 2 else -1) * (1000 + 1000 * (i // 2)), y=chao, vx=0, vy=0, lado=-1 if i % 2 else 1,
                       no_chao=1, plat=-1, desce=0, b=0, ba=0))
    for i, x in enumerate((-2000, 1000, 2000, 600)):
        ls[i]["x"] = x
    for q in range(quadros):
        for i, l in enumerate(ls):
            l["ba"], l["b"] = l["b"], _roteiro(i, q)
        for l in ls:
            b = l["b"]
            novo = b & ~l["ba"]
            d = (1 if b & LB_DIR else 0) - (1 if b & LB_ESQ else 0)
            if l["no_chao"]:
                l["vx"] = d * VEL
                if (novo & LB_PULO) and (b & LB_BAIXO) and l["plat"] >= 0:
                    l["desce"], l["no_chao"], l["plat"], l["vy"] = DESCE, 0, -1, 0
                elif novo & LB_PULO:
                    l["vy"], l["no_chao"], l["plat"] = PULO, 0, -1
            else:
                l["vx"] = d * _div(VEL * 3, 4)
            if d:
                l["lado"] = d
            y0 = l["y"]
            if not l["no_chao"]:
                l["vy"] -= GRAV
            l["x"] += l["vx"]
            l["y"] += l["vy"]
            l["x"] = min(max(l["x"], xmin), xmax)
            if l["no_chao"] and l["plat"] >= 0:
                x0, x1, _ = plats[l["plat"]]
                if l["x"] < x0 or l["x"] > x1:
                    l["no_chao"], l["plat"] = 0, -1
            if not l["no_chao"] and l["vy"] <= 0:
                h, qual = _chao_em(l["x"], y0, l["y"], l["desce"] > 0, chao, plats)
                if l["y"] <= h:
                    l["y"], l["vy"], l["no_chao"], l["plat"] = h, 0, 1, qual
            if l["desce"] > 0:
                l["desce"] -= 1
    return " ".join(f"{l['x']},{l['y']},{l['vx']},{l['vy']},{l['lado']},{l['no_chao']},{l['plat']}" for l in ls)


def conferir_lutador(nome: str, linhas: list[str]) -> list[str]:
    """O LUTADORTEST do jogo igual à conta de referência (os 4 lutadores, número a número)."""
    l = next((l for l in linhas if l.startswith("PS2ENGINE:LUTADORTEST")), None)
    if not linhas:
        return []
    if l is None:
        return [f"{nome}: falta o LUTADORTEST"]
    esperado = _lutador_referencia()
    if "LUTADORTEST OK 4 lutadores em 240 quadros: " + esperado + ";" not in l:
        return [f"{nome}: o LUTADORTEST não bate com a conta de referência em Python ({esperado}): {l[10:200]}"]
    return []


def conferir_redeluta(nome: str, linhas: list[str]) -> list[str]:
    """O REDELUTA do Mesh Depth (E8): nos 3 perfis da rede de mentira, os 2 lados com as somas do estado conferidas e
    nenhuma diferente, a volta (o rollback) de no máximo 8 quadros e o pior quadro de um lado (com a volta) dentro dos
    16,6 ms do quadro."""
    if not linhas:
        return []
    r = [l for l in linhas if l.startswith("PS2ENGINE:LUA MESH REDELUTA perfil ")]
    if len(r) != 3:
        return [f"{nome}: esperava o REDELUTA nos 3 perfis da rede (achou {len(r)})"]
    import re
    problemas = []
    for l in r:
        m = re.search(r"perfil (\d): (\d+) e (\d+) quadros; somas (\d+) e (\d+) conferidas, (\d+) e (\d+) diferentes; "
                      r"voltas (\d+) \(a maior (\d+) quadros\).*?pior quadro com a volta (\d+) us", l)
        if not m:
            problemas.append(f"{nome}: linha do REDELUTA fora do formato: {l[10:200]}")
            continue
        v = [int(x) for x in m.groups()]
        perfil, ra, rb, ca, cb, da, db, voltas, maior, pior = v
        if da or db:
            problemas.append(f"{nome}: a luta pela rede dessincronizou no perfil {perfil} ({da} e {db} somas diferentes)")
        if ca < 10 or cb < 10:
            problemas.append(f"{nome}: poucas somas conferidas no perfil {perfil} ({ca} e {cb})")
        if ra < 800 or rb < 800:
            problemas.append(f"{nome}: a luta pela rede quase não andou no perfil {perfil} ({ra} e {rb} quadros)")
        if maior > 8:
            problemas.append(f"{nome}: a volta passou de 8 quadros no perfil {perfil} ({maior})")
        if pior > 16600:
            problemas.append(f"{nome}: o pior quadro com a volta passou de 16,6 ms no perfil {perfil} ({pior} us)")
    return problemas


# ------------------------------------------------------------------ as rodadas do jogo Mesh Depth (item 55)

def _soma_pc(lua: Path, proj: Path, run) -> tuple[str | None, str]:
    """Os testes do combate (combate/testes/teste_combate.lua) num Lua do PC: as linhas SOMA e SOMAPLAT (a luta com a
    plataforma da arena, DT-224) juntas por " | ", ou None e o motivo."""
    r = run([str(lua), "combate/testes/teste_combate.lua", "dados/QUADROS.MDQ"], cwd=proj, timeout=300)
    linhas = (r.stdout or "").splitlines()
    soma = next((l for l in linhas if l.startswith("SOMA ")), None)
    plat = next((l for l in linhas if l.startswith("SOMAPLAT ")), None)
    if r.returncode != 0 or soma is None or plat is None:
        falhas = " | ".join(l for l in linhas if l.startswith("FALHA"))
        return None, f"{lua.name}: os testes do combate falharam ({r.returncode}): {falhas[:300]}"
    return soma + " | " + plat, next((l for l in linhas if "testes passaram" in l), "")


def conferir_ossos(nome: str, linhas: list[str]) -> tuple[list[str], list[str]]:
    """DT-224: as esferas presas aos ossos dos 4 lutadores (4 em cada) e, no lutador parado, cobrindo o corpo (de perto
    dos pés até a cabeça: de menos de 300 mm a mais de 1.500 mm acima dos pés)."""
    import re
    l = next((l for l in linhas if l.startswith("PS2ENGINE:LUA MESH OSSOS ")), None)
    if l is None:
        return [f"{nome}: falta o MESH OSSOS (as esferas nos ossos, DT-224)"], []
    m = re.search(r"MESH OSSOS (\d+) esferas presas em (\d+) lutadores;.*cobre de (-?\d+) a (-?\d+) mm; 1 pergunta (\d+) us", l)
    if not m:
        return [f"{nome}: linha do MESH OSSOS fora do formato: {l[10:220]}"], []
    presas, n, ymin, ymax, us = (int(x) for x in m.groups())
    p = []
    if presas != 4 * n or n != 4:
        p.append(f"{nome}: esperava 16 esferas presas aos ossos dos 4 lutadores (achou {presas} em {n})")
    if not (ymin < 300 and ymax > 1500):
        p.append(f"{nome}: as esferas não cobrem o corpo parado (de {ymin} a {ymax} mm acima dos pés)")
    return p, [f"{nome}: {l[len('PS2ENGINE:LUA '):]}"]


def rodadas_meshdepth(P, root: Path, tmp: Path, cli: Path | None, env: dict, make: str, play: Path, run, tail,
                      segundos: int) -> tuple[list[str], list[str]]:
    """O jogo do Mesh Depth (projects_ps2/MeshDepth): o combate no Lua do PC de 32 e de 64 bits e no EE (a mesma soma),
    o custo do passo e do rollback no EE, os 4 lutadores no percurso do FPS e a fita (gravar e repetir: o mesmo estado do
    combate a cada 30 quadros). P é o módulo ps2 do gate."""
    import json
    import shutil
    problemas: list[str] = []
    detalhes: list[str] = []
    src = root / "projects_ps2" / "MeshDepth"
    if not src.exists():
        return ["Mesh Depth: falta o projects_ps2/MeshDepth"], []
    if cli is None:
        return ["Mesh Depth: falta o ps1cli (compile o .NET: verify.py dotnet)"], []
    # 1) o combate no PC: o Lua de 32 bits (o mesmo do PS2) e o de 64, a mesma soma (o combate/testes/rodar.sh)
    lua_dir = root / "tools" / "ps2" / "lua_pc"
    somas = {}
    for nome in ("lua.exe", "lua64.exe"):
        if not (lua_dir / nome).exists():
            problemas.append(f"Mesh Depth: falta o tools/ps2/lua_pc/{nome} (sh tools/ps2_setup/lua_pc.sh)")
            continue
        s, info = _soma_pc(lua_dir / nome, src, run)
        if s is None:
            problemas.append("Mesh Depth: " + info)
        else:
            somas[nome] = s
            detalhes.append(f"Mesh Depth: PC {nome}: {info}; {s}")
    if len(set(somas.values())) > 1:
        problemas.append(f"Mesh Depth: o combate muda entre o Lua de 32 e o de 64 bits do PC: {somas}")
    soma_pc = next(iter(somas.values()), None)
    # 2) o jogo com o percurso do FPS (os 4 lutadores lutando na demonstração enquanto mede)
    jogo = tmp / "engines" / "ps2" / "meshdepth"
    shutil.copytree(src, jogo, ignore=shutil.ignore_patterns("build", "cache"))
    with open(jogo / "scripts" / "jogo.lua", "a", encoding="utf-8") as fl:
        fl.write("\n" + P._percurso_lua(root))
    g = None if P._ja_rodou("Mesh Depth: percurso") else run([str(cli), "ps2", "build", str(jogo)], cwd=jogo, timeout=1200)
    if g is not None and g.returncode != 0:
        problemas += [f"Mesh Depth: ps1cli ps2 build falhou ({g.returncode})"] + tail(g.stdout + g.stderr, 8)
        return problemas, detalhes
    problemas += P._sem_script("Mesh Depth", g) if g is not None else []
    info = json.loads((jogo / "ps2projeto.json").read_text(encoding="utf-8"))
    args = ["QUEDA30=sim"] if info.get("queda30") else []
    if info.get("multitap"):
        args.append("MULTITAP=sim")
    pj, lj, _ = P._rodada("Mesh Depth: percurso", jogo, env, make, play, run, tail, segundos * 2, make_args=tuple(args),
                          ate="PS2ENGINE:LUA PERCURSO FIM", espera_max=P.ESPERA_PERCURSO)
    if lj:
        for m in ("LUTADORTEST OK", "DADOSTEST OK", "LUA MESH QUADROS 6 classes", "LUA MESH MENU 3 modos, 5 classes", "LUA MESH LUTADORES 4 ligados", "LUA MESH SOMA",
                  "LUA MESH CUSTO", "LUAJOGO OK"):
            if not any(l.startswith("PS2ENGINE:" + m) for l in lj):
                pj.append(f"Mesh Depth: esperava '{m}'")
        if "QUEDA30=sim" in args and not any(l.startswith("PS2ENGINE:RITMO ligado") for l in lj):
            pj.append("Mesh Depth: o projeto pede a queda para 30 fps (queda30) e o RITMO não ligou")
        ee_s = next((l[len("PS2ENGINE:LUA MESH "):] for l in lj if l.startswith("PS2ENGINE:LUA MESH SOMA ")), None)
        ee_p = next((l[len("PS2ENGINE:LUA MESH "):] for l in lj if l.startswith("PS2ENGINE:LUA MESH SOMAPLAT ")), None)
        ee = f"{ee_s} | {ee_p}" if ee_s and ee_p else None
        if not ee_p:
            pj.append("Mesh Depth: esperava 'LUA MESH SOMAPLAT' (a luta com a plataforma pelo ps2.chao_em, DT-224)")
        if ee and soma_pc and ee != soma_pc:
            pj.append(f"Mesh Depth: o combate no EE deu outra soma: EE '{ee}', PC '{soma_pc}'")
        elif ee and soma_pc:
            detalhes.append(f"Mesh Depth: as mesmas somas no EE (32 bits, as plataformas pelo ps2.chao_em), no Lua de 32 e no de 64 "
                            f"do PC: {ee}")
        po_, do_ = conferir_ossos("Mesh Depth", lj)
        pj += po_
        detalhes += do_
        # DT-223: o jogo põe os objetos dele (a arena): o chão de xadrez do mundo de teste não vai para a tela
        xz = next((l for l in lj if l.startswith("PS2ENGINE:XADREZ ")), None)
        if xz is None or not xz.startswith("PS2ENGINE:XADREZ OK 0 fileiras"):
            pj.append(f"Mesh Depth: esperava 'XADREZ OK 0 fileiras' (o xadrez do mundo de teste com os objetos postos, DT-223): {xz}")
        else:
            detalhes.append(f"Mesh Depth: {xz[10:]}")
        pj += conferir_lutador("Mesh Depth", lj)
        pj += conferir_redeluta("Mesh Depth", lj)
        # E2: a câmera da luta (o teste da tela e, no jogo, os 4 sempre inteiros na tela) e ninguém fora do plano; E4: o
        # golpe no quadro exato com o corpo de ator
        for m in ("CAMERALUTA OK", "LUTAPITEST OK"):
            if not any(l.startswith("PS2ENGINE:" + m) for l in lj):
                pj.append(f"Mesh Depth: esperava '{m}'")
        tela = [l for l in lj if l.startswith("PS2ENGINE:LUA MESH TELA ")]
        plano = [l for l in lj if l.startswith("PS2ENGINE:LUA MESH PLANO ")]
        if not tela or not plano:
            pj.append("Mesh Depth: o jogo não registrou a contagem da tela e do plano (MESH TELA, MESH PLANO)")
        else:
            t, p_ = tela[-1].split(), plano[-1].split()
            if int(t[3]) < 300 or int(t[6]) != 0:
                pj.append(f"Mesh Depth: a câmera da luta deixou lutador fora da tela: {tela[-1][14:]}")
            if int(p_[5]) != 0:
                pj.append(f"Mesh Depth: lutador fora do plano ou da arena: {plano[-1][14:]}")
            detalhes += [f"Mesh Depth: {tela[-1][14:]}", f"Mesh Depth: {plano[-1][14:]}"]
        pj += [p.replace("demo:", "Mesh Depth:") for p in P._conferir_percurso(lj)]
        detalhes += [f"Mesh Depth: {l[10:]}" for l in lj
                     if any(k in l for k in ("MESH CUSTO", "PERCURSO FIM", "MESH LUTADORES", "RITMO ligado"))]
    problemas += pj
    # 3) o orçamento do visual (E1): os 4 corpos com 2.000 triângulos (o corpo2000.glb do fixture: 12 ossos, os clipes de
    # sempre), com a luz em faixas e o contorno (o casco de mais 2.000 cada): 16.000 triângulos com skin por quadro e a
    # regra do FPS. (27/11: o corpo vem do fixture, não de um projeto: o Farol fora dos testes.)
    farol = root / "tests" / "Ps2Engine.Tests" / "dados" / "personagens" / "corpo2000.glb"
    if farol.exists():
        orc = tmp / "engines" / "ps2" / "meshdepth_orcamento"
        shutil.copytree(src, orc, ignore=shutil.ignore_patterns("build", "cache"))
        (orc / "assets" / "atores").mkdir(parents=True, exist_ok=True)
        shutil.copy(farol, orc / "assets" / "atores" / "corpo2000.glb")
        # os 4 corpos que o jogo.lua liga (os lutadores do Mesh Depth, 04/11/2026), todos com o mesmo corpo de 2.000
        nomes = ("taua", "mirela", "yara", "bento")
        (orc / "atores.json").write_text(
            "[" + ", ".join(f'{{"nome": "{n}", "fonte": "assets/atores/corpo2000.glb"}}' for n in nomes) + "]",
            encoding="utf-8")
        with open(orc / "scripts" / "jogo.lua", "a", encoding="utf-8") as fl:
            fl.write("\n" + P._percurso_lua(root))
        g = None if P._ja_rodou("Mesh Depth: orçamento (4 x 2.000 + contorno)") else run([str(cli), "ps2", "build", str(orc)], cwd=orc, timeout=1200)
        problemas += P._sem_script("Mesh Depth orçamento", g) if g is not None and g.returncode == 0 else []
        if g is not None and g.returncode != 0:
            problemas += [f"Mesh Depth orçamento: ps1cli ps2 build falhou ({g.returncode})"] + tail(g.stdout + g.stderr, 8)
        else:
            po, lo, _ = P._rodada("Mesh Depth: orçamento (4 x 2.000 + contorno)", orc, env, make, play, run, tail, segundos * 2,
                                  make_args=tuple(args), ate="PS2ENGINE:LUA PERCURSO FIM", espera_max=P.ESPERA_PERCURSO)
            if lo:
                for m in ("LUA MESH VISUAL 2 faixas", "CONTORNOTEST OK", "LUA MESH LUTADORES 4 ligados"):
                    if not any(l.startswith("PS2ENGINE:" + m) for l in lo):
                        po.append(f"Mesh Depth orçamento: esperava '{m}'")
                po += [p.replace("demo:", "Mesh Depth orçamento:") for p in P._conferir_percurso(lo)]
                detalhes += [f"Mesh Depth orçamento: {l[10:]}" for l in lo if any(k in l for k in ("PERCURSO FIM", "MESH VISUAL", "VU1TEST", "CONTORNOTEST"))]
            problemas += po
    else:
        problemas.append("Mesh Depth: falta o tests/Ps2Engine.Tests/dados/personagens/corpo2000.glb (o corpo de 2.000 triângulos do orçamento)")
    # 4) a fita: a luta gravada (os botões dos 4 lutadores a cada quadro) e repetida pelo FITA.BIN: o REPLAYTEST (o estado da
    # engine, com os lutadores) e o estado do combate a cada 30 quadros iguais nas duas
    fita_host = P._pasta_play() / "vfs" / "host" / "FITA.BIN"
    fita_host.unlink(missing_ok=True)
    fg = tmp / "engines" / "ps2" / "meshdepth_fita_gravar"
    shutil.copytree(src, fg, ignore=shutil.ignore_patterns("build", "cache"))
    fita_reaproveitada = P._ja_rodou("Mesh Depth: fita gravar") and P._ja_rodou("Mesh Depth: fita repetir")
    g = None if fita_reaproveitada else run([str(cli), "ps2", "build", str(fg)], cwd=fg, timeout=1200)
    if g is not None and g.returncode != 0:
        problemas += [f"Mesh Depth fita: ps1cli ps2 build falhou ({g.returncode})"] + tail(g.stdout + g.stderr, 8)
        return problemas, detalhes
    fr = tmp / "engines" / "ps2" / "meshdepth_fita_repetir"
    shutil.copytree(fg, fr, ignore=shutil.ignore_patterns("build"))
    pg, lg, _ = P._rodada("Mesh Depth: fita gravar", fg, env, make, play, run, tail, segundos * 2,
                          make_args=(*args, "FITA=gravar", "FITA_QUADROS=900"), ate="PS2ENGINE:FITAGRAVOU")
    if fita_host.exists() or not P._selecionada("Mesh Depth: fita repetir"):  # fora da escolha: o registro da última vez
        pr, lr, _ = P._rodada("Mesh Depth: fita repetir", fr, env, make, play, run, tail, segundos * 2,
                              make_args=(*args, "FITA=repetir"), ate="PS2ENGINE:REPLAYTEST")
    else:
        pr, lr = ["Mesh Depth: a fita gravada não deixou o host:FITA.BIN"], []
    fita_host.unlink(missing_ok=True)
    if lg and not any(l.startswith("PS2ENGINE:FITAGRAVOU OK 900 quadros") for l in lg):
        pg.append("Mesh Depth fita: esperava 'FITAGRAVOU OK 900 quadros'")
    if lr and not any(l.startswith("PS2ENGINE:REPLAYTEST OK 900 quadros repetidos") for l in lr):
        pr.append("Mesh Depth fita: esperava 'REPLAYTEST OK 900 quadros repetidos' (o estado da engine e dos lutadores igual)")
    eg = [l.split()[3:6] for l in lg if l.startswith("PS2ENGINE:LUA MESH ESTADO")]
    er = [l.split()[3:6] for l in lr if l.startswith("PS2ENGINE:LUA MESH ESTADO")]
    ate_fim = [e for e in eg if int(e[0]) <= 900]
    if lg and lr:
        if len(ate_fim) < 25:
            pr.append(f"Mesh Depth fita: só {len(ate_fim)} estados do combate até o quadro 900 na gravação")
        else:
            diferentes = [(a, b) for a, b in zip(ate_fim, er) if a != b]
            if diferentes or len(er) < len(ate_fim):
                pr.append(f"Mesh Depth fita: o estado do combate mudou na repetição: {diferentes[:2]} ({len(er)} de {len(ate_fim)} estados)")
            else:
                detalhes.append(f"Mesh Depth: a fita repetida deu o mesmo estado do combate e dos lutadores nos {len(ate_fim)} pontos "
                                "(a cada 30 quadros até o 900)")
    problemas += pg + pr
    detalhes += [f"Mesh Depth fita: {l[10:]}" for l in lg + lr if any(k in l for k in ("FITAGRAVOU", "REPLAYTEST"))]
    return problemas, detalhes


def rodada_multitap(P, tmp: Path, com: Path, cli: Path | None, env: dict, make: str, run, tail, segundos: int) -> tuple[list[str], list[str]]:
    """E3: o multitap no PCSX2 (com a BIOS do console do usuário): o build MULTITAP=sim com o multitap ligado na porta 1 e 4
    controles na pasta de dados da engine; o MULTITAP OK diz que as 4 entradas ficaram prontas pelo libmtap e o PADTEST OK
    que a porta 1 responde pelos módulos novos. Sem o PCSX2 ou sem a BIOS, não roda (o motivo vai nos detalhes)."""
    import json
    import shutil
    if cli is None:
        return [], ["multitap: falta o ps1cli"]
    if not P._selecionada("pcsx2"):
        return [], ["multitap (E3): fora das rodadas escolhidas pelo que mudou (verify.py ps2 --rodadas todas roda)"]
    st = run([str(cli), "ps2", "status"], cwd=com, timeout=60)
    linha = next((l for l in (st.stdout or "").splitlines() if "PCSX2" in l), "")
    if not linha.startswith("[OK]"):
        return [], [f"multitap (E3): o PCSX2 não roda aqui ({linha or 'sem informação'}): sem a prova dos 4 controles"]
    mt = tmp / "engines" / "ps2" / "com_multitap"
    shutil.copytree(com, mt, ignore=shutil.ignore_patterns("build"))
    for alvo in ("clean", "all"):
        r = run([make, alvo, "MULTITAP=sim"], cwd=Path(P._curto(mt)), env=env, timeout=600)
        if r.returncode != 0:
            return [f"multitap (E3): make {alvo} MULTITAP=sim falhou"] + tail(r.stdout + r.stderr, 6), []
    r = run([str(cli), "ps2", "run", str(mt), "--sem-build", "--emulador", "pcsx2", "--multitap", "--seconds", str(segundos * 3),
             "--until", "PS2ENGINE:MULTITAP OK", "--json"], cwd=mt, timeout=segundos * 3 + 120)
    try:
        saida = json.loads(r.stdout[r.stdout.index("{"):])
        linhas = [l for l in saida["run"]["linhas"] if l]
    except (ValueError, KeyError, TypeError):
        return ["multitap (E3): a saída do ps1cli ps2 run não é o JSON esperado"] + tail(r.stdout + r.stderr, 8), []
    problemas = [f"multitap (E3): esperava '{m}'" for m in ("PADTEST OK", "MULTITAP OK") if not any(l.startswith("PS2ENGINE:" + m) for l in linhas)]
    problemas += [f"multitap (E3): {l}" for l in linhas if " FAIL" in l]
    if problemas:
        problemas += [f"multitap (E3): o fim do registro: {l[:200]}" for l in linhas[-6:]]
    return problemas, [f"multitap (E3, PCSX2): {l[10:]}" for l in linhas if "MULTITAP" in l or "PADTEST" in l]


if __name__ == "__main__":
    print(_lutador_referencia())
