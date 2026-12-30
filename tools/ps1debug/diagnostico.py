"""O diagnóstico: lê o hardware emulado, aplica as regras (cada uma com o porquê, do psx-spx) e escreve o relatório que o
usuário lê para decidir o que fazer: os problemas, o que o depurador não conseguiu saber e o que fazer em seguida."""
from __future__ import annotations

import collections
import datetime
from pathlib import Path

from . import hardware as hw
from .gdb import REG_BAD, REG_CAUSE, REG_PC, REG_SR, ErroGdb

PASTA = Path(__file__).resolve().parent / "relatorios"
ESPERAS = ("VSync", "DrawSync", "CdSync", "CdReady", "SpuIsTransferCompleted", "Wait", "wait", "Sync")
LIMITES_CONHECIDOS = [
    "O GDB do DuckStation não entrega o EPC (o endereço da exceção): numa exceção, o PC aponta para o tratador; o RA, o "
    "k0/k1 e o BadVaddr ajudam a achar a origem.",
    "Os registradores de E/S são lidos por uma rotina injetada na CPU emulada. As portas que se consomem ao serem lidas "
    "(RX do controle, a fila de respostas e de dados do CD, o GPUREAD, os dados do MDEC) e o modo dos timers (os bits 11 e "
    "12 zeram ao serem lidos) ficam de fora.",
    "A VRAM só pode ser lida com a GPU livre e o DMA dela parado: pause num ponto do quadro (rodar_ate VSync).",
]


def _item(gravidade: str, oque: str, porque: str, fazer: str) -> dict:
    return {"gravidade": gravidade, "o_que": oque, "por_que": porque, "o_que_fazer": fazer}


def diagnosticar(s) -> dict:
    g = s.exigir()
    achados: list[dict] = []
    faltou: list[str] = []
    estado: dict = {}

    # 1. por onde o PC anda (8 amostras com o jogo rodando)
    pcs = s.amostrar_pc(8, 0.25)
    g.pausar()
    try:
        r = g.registradores()
        pc, sr, cause, bad, sp, ra = r[REG_PC], r[REG_SR], r[REG_CAUSE], r[REG_BAD], r[29], r[31]
        estado["cpu"] = {"pc": f"0x{pc:08X} <{s.nome(pc)}>", "ra": f"0x{ra:08X} <{s.nome(ra)}>", "sp": f"0x{sp:08X}",
                         "SR": hw.sr(sr), "CAUSE": hw.cause(cause), "BadVaddr": f"0x{bad:08X}"}
        funcoes = collections.Counter((s.nome(p) or f"0x{p:08X}").split("+")[0] for p in pcs)
        estado["amostras_do_pc"] = [f"0x{p:08X} <{s.nome(p)}>" for p in pcs]
        cod = hw.bits(cause, 2, 6)
        if (0x80000080 <= pc < 0x80000100 or 0xBFC00180 <= pc < 0xBFC00200) and cod not in (0x00, 0x08):
            nome, texto = hw.EXCECOES.get(cod, (str(cod), "?"))
            achados.append(_item("erro", f"a CPU está no tratador de exceções com CAUSE {nome} ({texto})",
                                 "psx-spx, COP0 CAUSE: o ExcCode diz o tipo da última exceção",
                                 f"veja o BadVaddr (0x{bad:08X}) e o RA ({s.nome(ra)}); desmonte em volta do RA"))
        if len(funcoes) == 1:
            f = next(iter(funcoes))
            if any(e in f for e in ESPERAS):
                achados.append(_item("aviso", f"nas 8 amostras (2 s) o jogo só estava em {f}: esperando o hardware",
                                     "uma espera longa num Sync é a GPU, o CD ou a SPU sem terminar o que foi pedido",
                                     "confira o GPUSTAT, o HSTS do CD, o DMA e as interrupções abaixo"))
            elif f not in ("BIOS", "kernel da BIOS (RAM baixa)"):
                achados.append(_item("aviso", f"nas 8 amostras (2 s) o jogo só estava em {f}: preso num laço?",
                                     "um quadro do jogo passa por várias funções; ficar 2 s numa só costuma ser um laço esperando algo",
                                     f"desmonte {f} e veja o que o laço espera; rode de novo o diagnóstico para confirmar"))
        if s.elf and all(not s.elf.dentro_do_codigo(p) for p in pcs) and not any(0xBFC00000 <= p < 0xBFC80000 or p < 0x80010000 for p in pcs):
            achados.append(_item("erro", "o PC está fora do código do jogo e da BIOS", "o código fica nas seções do ELF",
                                 "um salto para um ponteiro errado; veja o RA e a pilha"))
        if not all(0x80000000 <= v < 0x80200000 or 0x1F800000 <= v < 0x1F800400 for v in (sp,)):
            achados.append(_item("erro", f"a pilha (sp = 0x{sp:08X}) está fora da RAM e do scratchpad",
                                 "psx-spx, Memory Map: 2 MB de RAM em 80000000h e 1 KB de scratchpad em 1F800000h",
                                 "a pilha estourou ou o sp foi corrompido; veja o STACKTEST e o ps1cli pilha"))

        # 2. as portas, lidas pela CPU emulada
        try:
            v = s.inj.ler_portas(hw.PORTAS_IRQ + hw.PORTAS_DMA + hw.PORTAS_GPU + hw.PORTAS_SPU + [(0x1F801800, 1)])
            i_stat, i_mask = v[0], v[1]
            dpcr, dicr = v[2], v[3]
            canais = [(v[4 + c * 3], v[5 + c * 3], v[6 + c * 3]) for c in range(7)]
            gpustat = v[25]
            spu = v[26:38]
            hsts = v[38] & 0xFF
            estado["interrupcoes"] = hw.interrupcoes(i_stat, i_mask)
            estado["dma"] = {"DPCR": hw.dpcr(dpcr), "DICR": hw.dicr(dicr),
                             "canais": {hw.CANAIS_DMA[c]: {"MADR": f"0x{m:08X}", "BCR": f"0x{b:08X}", "CHCR": hw.chcr(ch)} for c, (m, b, ch) in enumerate(canais)}}
            estado["gpu"] = hw.gpustat(gpustat)
            estado["spu"] = {"SPUCNT": hw.spucnt(spu[4]), "SPUSTAT": hw.spustat(spu[5]),
                             "volume_principal": f"E {hw.volume(spu[0])}, D {hw.volume(spu[1])}",
                             "volume_do_CD": f"E {hw.volume(spu[10])}, D {hw.volume(spu[11])}"}
            estado["cdrom"] = hw.hsts(hsts)
            if not i_mask & 1:
                achados.append(_item("aviso", "o VBLANK (IRQ0) está mascarado no I_MASK",
                                     "psx-spx, Interrupts: sem o IRQ0 o VSync() da biblioteca nunca acorda",
                                     "veja quem escreve no I_MASK (o InitPAD/ResetCallback costuma ligar)"))
            if not (sr & 1) and pc >= 0x80010000 and not (0xBFC00000 <= pc):
                achados.append(_item("info", "as interrupções estão desligadas (SR.IEc = 0) no ponto parado",
                                     "psx-spx, COP0 SR bit 0", "normal dentro de seções críticas; se ficar assim, o jogo não recebe o VSync"))
            if dicr & (1 << 15):
                achados.append(_item("erro", "o DMA acusou erro de barramento (DICR bit 15)",
                                     "psx-spx, DICR: endereço fora da RAM numa transferência", "veja o MADR dos canais abaixo"))
            for c, (m, b, ch) in enumerate(canais):
                if ch & (1 << 24):
                    achados.append(_item("info", f"o DMA {hw.CANAIS_DMA[c]} está correndo (MADR 0x{m:08X})",
                                         "psx-spx, CHCR bit 24 = ocupado", "se continuar ocupado em outro diagnóstico, a transferência travou"))
            if gpustat & (1 << 23):
                achados.append(_item("aviso", "a tela está desligada (GPUSTAT bit 23)", "psx-spx, GP1(03h) liga e desliga a tela",
                                     "o jogo ainda não ligou a tela (SetDispMask(1)) ou desligou de propósito"))
            if not spu[4] & (1 << 15):
                achados.append(_item("aviso", "a SPU está desligada (SPUCNT bit 15)", "psx-spx, SPU ATTR bit 15", "sem som: o SpuInit não rodou?"))
            elif not spu[4] & (1 << 14):
                achados.append(_item("aviso", "a SPU está no mudo (SPUCNT bit 14 = 0)", "psx-spx, SPU ATTR bit 14", "sem som até o jogo tirar o mudo"))
            if spu[0] == 0 and spu[1] == 0:
                achados.append(_item("aviso", "o volume principal da SPU é zero", "psx-spx, 1F801D80h/1F801D82h", "veja o SpuSetCommonMasterVolume"))
        except (ErroGdb, ValueError) as e:
            faltou.append(f"as portas de E/S não foram lidas: {e}")

        # 3. o ELF confere com o jogo?
        try:
            conf = s.conferir_executavel()
            estado["executavel"] = conf
            if conf.get("confere") is False:
                achados.append(_item("aviso", "o ELF não é o do jogo que está rodando", "o código na RAM é diferente do ELF",
                                     "os nomes das funções podem estar errados: recompile e regrave o CD"))
            elif conf.get("confere") is None:
                faltou.append("sem o ELF do jogo: os endereços ficam sem nome")
        except ErroGdb as e:
            faltou.append(f"o ELF não foi conferido: {e}")
    finally:
        g.continuar()

    # 4. o registro do jogo (TTY)
    tty = s.tty(400)
    falhas = [l for l in tty if " FAIL" in l or "timeout" in l]
    estado["tty_ultimas"] = tty[-15:]
    for l in falhas[:10]:
        achados.append(_item("erro", l.split("TTY: ")[-1][:200], "um autoteste do jogo ou o SDK escreveu FAIL/timeout no TTY",
                             "veja o autoteste no docs/MAPA_DA_ENGINE_PS1.md (qual módulo testa o quê)"))
    if not tty:
        faltou.append("o TTY não tem linhas novas desde a abertura da sessão (o jogo ainda não escreveu ou o TTYLogging está desligado)")

    ordem = {"erro": 0, "aviso": 1, "info": 2}
    achados.sort(key=lambda a: ordem[a["gravidade"]])
    rel = {"quando": datetime.datetime.now().isoformat(timespec="seconds"), "projeto": s.projeto,
           "resumo": f"{sum(a['gravidade'] == 'erro' for a in achados)} erro(s), {sum(a['gravidade'] == 'aviso' for a in achados)} aviso(s)",
           "achados": achados, "nao_deu_para_saber": faltou, "limites_do_depurador": LIMITES_CONHECIDOS, "estado": estado}
    rel["arquivo"] = str(gravar(rel))
    return rel


def gravar(rel: dict) -> Path:
    PASTA.mkdir(exist_ok=True)
    p = PASTA / f"diagnostico_{rel['quando'].replace(':', '-')}.md"
    l = [f"# Diagnóstico do PS1 — {rel['quando']}", "", f"Projeto: {rel['projeto']}. {rel['resumo']}.", "", "## Problemas", ""]
    if not rel["achados"]:
        l.append("Nenhum problema achado pelas regras.")
    for a in rel["achados"]:
        l += [f"- **{a['gravidade'].upper()}**: {a['o_que']}", f"  - por quê: {a['por_que']}", f"  - o que fazer: {a['o_que_fazer']}"]
    l += ["", "## O que não deu para saber", ""] + [f"- {f}" for f in rel["nao_deu_para_saber"] or ["(nada)"]]
    l += ["", "## Os limites do depurador (dívidas)", ""] + [f"- {f}" for f in rel["limites_do_depurador"]]
    cpu = rel["estado"].get("cpu", {})
    if cpu:
        l += ["", "## A CPU", "", f"- PC {cpu['pc']}, RA {cpu['ra']}, SP {cpu['sp']}", f"- CAUSE: {cpu['CAUSE']['ExcCode']}",
              "- amostras do PC: " + ", ".join(rel["estado"].get("amostras_do_pc", []))]
    if "gpu" in rel["estado"]:
        gp = rel["estado"]["gpu"]
        l += ["", "## A GPU", "", f"- GPUSTAT {gp['valor']}: {gp['resolucao']} {gp['video']}, tela {'ligada' if gp['tela_ligada'] else 'desligada'}, DMA {gp['dma']}"]
    if rel["estado"].get("tty_ultimas"):
        l += ["", "## As últimas linhas do TTY", "", "```"] + rel["estado"]["tty_ultimas"] + ["```"]
    p.write_text("\n".join(l) + "\n", encoding="utf-8")
    return p
