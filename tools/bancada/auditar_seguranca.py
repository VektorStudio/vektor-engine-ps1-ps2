"""A auditoria de segurança das bancadas (13/11/2026): o BANCADA.ELF do PS2, o BANCADA.EXE do PS1, o disco do PS1 e a pasta
do pendrive podem estragar ("brickar") o console ou só leem e diagnosticam?

O que pode deixar um PS2/PS1 inutilizável por software, e o que esta auditoria confere em cada um:
  1. gravar a NVM/EEPROM do Mechacon (configuração do leitor, região, ID, modelo) ou a configuração da BIOS;
  2. mandar um comando cru ao Mechacon (comando S) que não se conhece;
  3. formatar ou apagar blocos do cartão, ou gravar setores crus nele (perde os saves);
  4. gravar fora da pasta da bancada no pendrive/HD (estraga o OPL e os jogos);
  5. escrever em registradores de hardware sem saber o que fazem, ou sem devolver o estado;
  6. abrir outro programa sem o técnico pedir.

Como confere:
  - os SÍMBOLOS do ELF ligado (o nm do binário com os nomes): nenhuma função perigosa pode estar dentro dele (a função
    nem existe no binário, então nunca é chamada);
  - os ENDEREÇOS de hardware escritos no código-fonte: cada um tem de estar na lista permitida, com o porquê;
  - os CAMINHOS de escrita: só dentro de BANCADA/ (PS2) e só arquivos B?BANCADA* no cartão do PS1;
  - o DISCO do PS1 e a PASTA do pendrive: o que vai dentro, o SYSTEM.CNF, o cabeçalho do EXE.

Uso:
  python tools/bancada/auditar_seguranca.py --ps2-elf <BANCADA_simbolos.elf> --ps1-elf <BANCADA.ELF> --ps1-cue <bancada.cue>
         --pendrive <pasta com APPS/> [--nm <nm do PS2>] [--nm1 <nm do PS1>] [--saida <relatorio.md>]
Devolve 1 se achar qualquer coisa perigosa.
"""
from __future__ import annotations

import argparse
import re
import subprocess
import sys
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[2]

# 1-3 e 6: as funções que não podem estar no binário (o motivo de cada uma)
PROIBIDAS_PS2 = {
    "sceCdWriteNVM": "grava a NVM do Mechacon (pode inutilizar o leitor ou a região)",
    "sceCdWI": "troca o ID do i.LINK",
    "sceCdWM": "troca o nome do modelo",
    "sceCdWriteConsoleID": "troca o ID do console",
    "sceCdWriteClock": "acerta o relógio (muda o console)",
    "sceCdApplySCmd": "comando S cru ao Mechacon (efeito desconhecido)",
    "sceCdApplyNCmd": "comando N cru ao Mechacon",
    "sceCdPowerOff": "desliga o console",
    "sceCdForbidRead": "bloqueia a leitura do disco",
    "SetOsdConfigParam": "muda a configuração da BIOS na RAM do kernel",
    "SetOsdConfigParam2": "muda a configuração da BIOS na RAM do kernel",
    "sceCdOpenConfig": "abre a configuração na NVM para gravar",
    "sceCdWriteConfig": "grava a configuração na NVM",
    "configSetTimezone": "grava a configuração da BIOS",
    "configSetLanguage": "grava a configuração da BIOS",
    "configSetTvScreenType": "grava a configuração da BIOS",
    "configSetDateFormat": "grava a configuração da BIOS",
    "configSetTimeFormat": "grava a configuração da BIOS",
    "configSetSpdifEnabled": "grava a configuração da BIOS",
    "configSetDaylightSavingEnabled": "grava a configuração da BIOS",
    # as do libcdvd que mudam o estado do leitor ou do console (o baixo 7 da revisão final, conferidas com o nm)
    "sceCdAutoAdjustCtrl": "muda o ajuste automático do leitor",
    "sceCdDecSet": "muda o decodificador do leitor",
    "sceCdSetHDMode": "muda o modo do leitor",
    "sceCdBootCertify": "certifica o boot (muda o estado do Mechacon)",
    "sceCdForbidDVDP": "bloqueia o player de DVD",
    "sceCdCtrlADout": "muda a saída de áudio digital",
    "sceCdNoticeGameStart": "avisa o Mechacon de jogo começando",
    "sceCdSpinCtrlEE": "muda a rotação padrão do leitor",
    "sceCdMmode": "muda o tipo de mídia do leitor",
    "mcFormat": "formata o cartão (apaga todos os saves)",
    "mcUnformat": "desformata o cartão",
    "mcEraseBlock": "apaga um bloco cru do cartão",
    "mcWritePage": "grava uma página crua do cartão",
}
PROIBIDAS_PS1 = {
    "format": "formata o cartão pela BIOS",
    "_card_write": "grava um setor cru do cartão",
    "_card_clear": "apaga o cartão",
    "_new_card": "zera o estado do cartão",
}
# uma função proibida que está no binário só passa se TODOS os pontos que a chamam (achados pelo desmontador) forem estes,
# com o motivo conferido no código desmontado
CHAMADORES_ACEITOS_PS2 = {
    "sceCdApplySCmd": ({"Bancada_Temperatura"}, "a consulta da temperatura do Mechacon do PS2Temps (comando S 0x03, subcomando 0xEF: só lê o "
                                                 "sensor); o código-fonte é conferido em consulta_temperatura(): nenhum outro comando S"),
    "SetOsdConfigParam": ({"PatchIsNeeded"}, "a PatchIsNeeded do ps2sdk (chamada pela InitExecPS2, o caminho de abrir outro programa): lê a "
                                             "configuração do kernel, liga um bit, lê de novo e grava de volta o valor original, para "
                                             "reconhecer o kernel dos primeiros PS2 (SCPH-10000). É a cópia na RAM do kernel, não a NVM"),
}

# as que existem de propósito e só podem ser chamadas do lugar certo (conferido no código-fonte)
CONTROLADAS_PS2 = {
    "LoadELFFromFile": "a aba Ferramentas: abre outro app só depois de o técnico confirmar duas vezes (X e X)",
    "mcDelete": "apaga só o /BANCADA/TESTE.TMP que a própria sonda do cartão criou",
    "sceCdReadNVM": "LÊ a NVM (o backup); não grava",
}

# 5: os endereços de hardware que o código pode tocar, e o porquê
ENDERECOS_PS2 = {
    "0x12001000": "o CSR do GS: leitura do ID/revisão e os bits VSINT e FINISH (escrever 1 limpa só esse aviso: o retraço e o fim do desenho)",
    "0x70000000": "o scratchpad: testado com interrupções desligadas e devolvido palavra a palavra",
    "0x11000000": "a memória de microprograma da VU0: testada e devolvida (a VU está parada)",
    "0x11004000": "a memória de dados da VU0: testada e devolvida",
    "0x11008000": "a memória de microprograma da VU1: testada e devolvida",
    "0x1100C000": "a memória de dados da VU1: testada e devolvida",
    "0x20000000": "o espelho sem cache da RAM: só em blocos do malloc da própria bancada",
    "0x1FFFFFFF": "máscara de endereço (não é acesso)",
    "0x1FFFFFFFu": "máscara de endereço (não é acesso)",
    # os arquivos da engine ligados no BANCADA.ELF (o leitor da VRAM e o fim do quadro)
    "0x12001040": "o BUSDIR do GS: virado para a leitura da VRAM (local -> host) e devolvido a 0 logo depois (gs_leitor.c)",
    "0x10003C00": "o VIF1_STAT (bit FDR, a direção do FIFO): ligado para a leitura da VRAM e devolvido a 0 (gs_leitor.c)",
    "0x10009000": "o CHCR do DMA canal 1 (VIF1): traz a VRAM lida para um buffer da bancada; parado no prazo (gs_leitor.c, quadro.c só lê)",
    "0x10009010": "o MADR do DMA canal 1: o endereço do buffer da bancada que recebe a VRAM",
    "0x10009020": "o QWC do DMA canal 1: o tamanho da leitura",
    "0xA0000000": "no IOP (leitor_iop.c, BC18): o segmento sem cache (kseg1) do bloco livre que o próprio módulo reservou para o teste da "
                  "RAM do IOP e devolve no fim",
}
ENDERECOS_PS1 = {
    "0x1F8010C8": "o CHCR do DMA 4 (DT-481): só lido, para esperar o fim da transferência da memória de som",
    "0x1F801DAE": "o SPUSTAT (DT-481): só lido, o bit 10 (a transferência ocupada)",
    "0x1F801810": "o GP0/GPUREAD (BC25c): a resposta do GP1(10h) na identificação da versão do GPU; o E1 escrito volta ao valor de antes",
    "0x1F801814": "o GP1/GPUSTAT (BC25c): o pedido de informação GP1(10h) e a leitura do estado na identificação do GPU",
    "0x1F801100": "o root counter 0 (BC25c): conta o relógio de pixel do GPU na sonda do relógio; a bancada não o usa para mais nada",
    "0x1F801104": "o modo do root counter 0: o relógio de pixel na sonda e o modo 0 de volta no fim",
    "0x1F801110": "o root counter 1 (o relógio da bancada): só a contagem",
    "0x1F801114": "o modo do root counter 1 (hblank, contagem livre): nada do jogo usa neste programa",
    "0x1F801120": "o root counter 2: só a contagem",
    "0x1F801124": "o modo do root counter 2 (sysclk/8)",
    "0x1F801814": "o GPUSTAT: só leitura (NTSC ou PAL)",
    "0xBFC7FF32": "a string de versão da BIOS: só leitura",
    "0xBFC00000": "o começo da BIOS (BC36): os 512 KB só lidos para o CRC32 (a ROM não se grava)",
    "0x1F800000": "o scratchpad: testado com interrupções desligadas e devolvido",
    "0xA0000000": "o segmento sem cache da RAM: só a área livre entre o fim do programa e a pilha",
    "0x1FFFFFFF": "máscara de endereço (não é acesso)",
    "0x1FFFFFFFu": "máscara de endereço (não é acesso)",
}
# a pasta da bancada e TODOS os arquivos da engine que o Makefile liga no mesmo binário (o que entra no ELF é auditado,
# não só o que está na pasta da bancada)
FONTES_PS2 = ["engines/ps2/bancada/src", "engines/ps2/bancada/iop", "engines/ps2/bancada/iop_som"] + [f"engines/ps2/modelo3d/src/{n}" for n in
                                            ("texto.c", "controle.c", "gs_leitor.c", "disco.c", "usb.c", "quadro.c", "icone_ia.c", "quadro.h")]

# BC6: o módulo próprio do IOP (engines/ps2/bancada/iop/leitor_iop.irx) só pode importar estas funções. Ler e buscar no
# leitor (com prazo e o sceCdBreak), o RPC, as threads e o relógio do IOP, a memória do próprio módulo. Nenhum comando
# cru (sceCdApplyNCmd/SCmd), nada que grave (NVM, configuração, relógio, ID) e nada de registrador
IMPORTS_IOP_ACEITOS = {
    "I_sceSifInitRpc", "I_sceSifRegisterRpc", "I_sceSifSetRpcQueue", "I_sceSifRpcLoop",
    "I_memset", "I_memcpy", "I_AllocSysMemory", "I_FreeSysMemory", "I_QueryMaxFreeMemSize", "I_QueryTotalFreeMemSize",
    "I_CreateThread", "I_StartThread", "I_DeleteThread", "I_GetThreadId", "I_DelayThread", "I_GetSystemTime", "I_USec2SysClock", "I_SysClock2USec",
    "I_sceCdRead", "I_sceCdSeek", "I_sceCdSync", "I_sceCdGetError", "I_sceCdBreak",
    "I_sceCdReadDvdDualInfo",  # BC23: só lê as camadas do DVD
}
# BC17: o som_iop.irx só pode, além do RPC, das threads e do relógio, iniciar o libsd e transferir (DMA) entre a memória
# do próprio módulo e a do SPU2; nenhuma função de efeito, de voz ou de registrador cru
IMPORTS_SOM_ACEITOS = (IMPORTS_IOP_ACEITOS - {"I_sceCdRead", "I_sceCdSeek", "I_sceCdSync", "I_sceCdGetError", "I_sceCdBreak", "I_sceCdReadDvdDualInfo"}) | {
    "I_sceSdInit", "I_sceSdVoiceTrans", "I_sceSdVoiceTransStatus"}


def imports_iop() -> tuple[list[str], list[str]]:
    """O que cada módulo próprio do IOP importa (o imports.lst é a lista inteira: o IOP só liga o que está nele)."""
    prob, ok = [], []
    for pasta, aceitos, nome in (("iop", IMPORTS_IOP_ACEITOS, "leitor_iop.irx"), ("iop_som", IMPORTS_SOM_ACEITOS, "som_iop.irx")):
        arq = RAIZ / "engines/ps2/bancada" / pasta / "imports.lst"
        if not arq.exists():
            prob.append(f"engines/ps2/bancada/{pasta}/imports.lst não existe (a auditoria do módulo do IOP ficaria cega)")
            continue
        nomes = [l.strip() for l in arq.read_text(encoding="utf-8").splitlines() if l.strip().startswith("I_")]
        p = [f"{pasta}/imports.lst: {n} não está na lista do que o {nome} pode usar" for n in nomes if n not in aceitos]
        prob += p
        if not p:
            ok.append(f"{nome} importa só {len(nomes)} funções da lista permitida")
    return prob, ok
FONTES_PS1 = ["projects/MeuJogoPS1/bancada", "engines/ps1/src/vibra.c", "projects/MeuJogoPS1/src/bancada_laudo.c"]


def teste_leitor_ps1() -> tuple[list[str], list[str]]:
    """BC26: o comando de teste do leitor do PS1 (CdlTest, 19h) tem subfunções que ajustam o servo, o ganho e os registradores
    do decodificador (psx-spx). A bancada só pode mandar as que leem: 04h e 05h (os contadores do SCEx), 20h (a versão) e
    22h (a região, BC32). Confere: o CdlTest aparece numa função só (a CdTeste), e ela recusa tudo fora dessas."""
    prob, ok = [], []
    usos = []
    for pasta in FONTES_PS1:
        alvo = RAIZ / pasta
        arquivos = [alvo] if alvo.is_file() else sorted(alvo.glob("*.c"))
        for arq in arquivos:
            for n, linha in enumerate(arq.read_text(encoding="utf-8", errors="replace").splitlines(), 1):
                if "CdlTest" in linha:
                    usos.append((arq.name, n, linha.strip()))
    if not usos:
        ok.append("o CdlTest não é usado")
        return prob, ok
    fora = [u for u in usos if "CdCommand(CdlTest" not in u[2] and not u[2].startswith(("/*", "*", "//"))]
    chamadas = [u for u in usos if "CdCommand(CdlTest" in u[2]]
    if len(chamadas) != 1:
        prob.append(f"o CdlTest é mandado em {len(chamadas)} lugares (só a CdTeste pode): {chamadas}")
    if fora:
        prob.append(f"o CdlTest aparece fora da CdTeste: {fora}")
    fonte = (RAIZ / "projects/MeuJogoPS1/bancada/sondas_ps1.c").read_text(encoding="utf-8", errors="replace")
    i = fonte.find("static int CdTeste(")
    corpo = fonte[i:fonte.find("\n}\n", i)] if i >= 0 else ""
    if "sub != 0x04 && sub != 0x05 && sub != 0x20 && sub != 0x22)" not in corpo or "return 0" not in corpo:
        prob.append("a CdTeste não recusa as subfunções fora de 04h, 05h, 20h e 22h")
    else:
        ok.append(f"o CdlTest só pela CdTeste ({chamadas[0][0]}:{chamadas[0][1]}), que recusa tudo fora de 04h, 05h (SCEx), 20h (versão) e 22h (região)")
    return prob, ok


def cartao_cru_ps1() -> tuple[list[str], list[str]]:
    """BC35: a leitura direta do cartão (o 52h pelo SIO0) não pode mandar o comando de gravar (57h, psx-spx). Confere o corpo
    da CartaoSetorCru: o 81h e o 52h, e nenhum 57h; e que ela é a única função que escreve o SIO_DATA na bancada."""
    prob, ok = [], []
    fonte = (RAIZ / "projects/MeuJogoPS1/bancada/sondas_ps1.c").read_text(encoding="utf-8", errors="replace")
    i = fonte.find("static int CartaoSetorCru(")
    if i < 0:
        ok.append("sem leitura direta do cartão")
        return prob, ok
    corpo = fonte[i:fonte.find("\n}\n", i)]
    if "0x57" in corpo or "0x57u" in corpo:
        prob.append("a CartaoSetorCru tem 0x57 (o comando de GRAVAR do cartão)")
    if "0x52" not in corpo or "0x81" not in corpo:
        prob.append("a CartaoSetorCru não manda o 81h 52h (a leitura)")
    if fonte.count("SIO_DATA(0) =") != 1:
        prob.append(f"o SIO_DATA é escrito em {fonte.count('SIO_DATA(0) =')} lugares no sondas_ps1.c (só a CartaoSetorCru pode)")
    if not prob:
        ok.append("a leitura direta do cartão só manda 81h 52h (ler), nunca 57h (gravar)")
    return prob, ok


def simbolos(nm: str, elf: Path) -> set[str]:
    r = subprocess.run([nm, str(elf)], capture_output=True, text=True)
    out = set()
    for l in r.stdout.splitlines():
        p = l.split()
        if len(p) >= 2:
            out.add(p[-1])
    return out


def chamadores(objdump: str, elf: Path, alvo: str) -> set[str]:
    """As funções que chamam alvo (jal/j/bal para o endereço dele), pelo código desmontado."""
    r = subprocess.run([objdump, "-d", str(elf)], capture_output=True, text=True)
    atual, out = "", set()
    for l in r.stdout.splitlines():
        m = re.match(r"^[0-9a-f]+ <([^>]+)>:$", l)
        if m:
            atual = m.group(1)
        elif re.search(r"\s(jal|j|bal|jalr)\s.*<" + re.escape(alvo) + r">", l):
            out.add(atual)
    return out


def enderecos(pastas: list[str], permitidos: dict[str, str]) -> tuple[list[str], list[str]]:
    """(problemas, ok): todo literal hexadecimal de 0x10000000 para cima no código é um endereço de hardware."""
    prob, ok = [], []
    for p in pastas:
        alvo = RAIZ / p
        arquivos = [alvo] if alvo.is_file() else sorted(alvo.glob("*.[ch]"))
        if not alvo.exists():
            prob.append(f"{p}: o arquivo da lista de fontes não existe (a auditoria ficaria cega)")
        for f in arquivos:
            if "base_dados" in f.name:
                continue
            for n, l in enumerate(f.read_text(encoding="utf-8").splitlines(), 1):
                for h in re.findall(r"0x[0-9A-Fa-f]{8}u?", l):
                    v = int(h.rstrip("u"), 16)
                    if v < 0x10000000 or v >= 0xC0000000:
                        continue
                    # os padrões de teste (0x5A5A0000, 0xA5C30000...) não são endereços: só os usados com ponteiro
                    if not re.search(r"(\*\s*\)?\s*|volatile|\|\s*|&\s*)" + re.escape(h), l) and "(volatile" not in l and "| " + h not in l:
                        continue
                    chave = h if h in permitidos else h.rstrip("u")
                    if chave in permitidos or h.upper().replace("0X", "0x") in permitidos:
                        ok.append(f"{f.name}:{n} {h}: {permitidos.get(chave, permitidos.get(h, ''))}")
                    else:
                        prob.append(f"{f.name}:{n} endereço de hardware fora da lista permitida: {h}: {l.strip()}")
    return prob, ok


# as esperas que bloqueiam sem prazo: num leitor com defeito (carrinho preso, leitura em retentativa) travariam a bancada
# para sempre, sem tela e sem o SELECT (achado M8 da revisão de 13/11); toda espera do leitor tem de ter prazo
ESPERAS_SEM_PRAZO = [r"\bsceCdSync\s*\(\s*0\s*\)", r"\bCdSync\s*\(\s*0\s*,", r"\bCdReadSync\s*\(\s*0\s*,", r"\bsceCdDiskReady\s*\(\s*0\s*\)"]


def esperas(pastas: list[str]) -> tuple[list[str], list[str]]:
    prob, ok = [], []
    for p in pastas:
        alvo = RAIZ / p
        for f in ([alvo] if alvo.is_file() else sorted(alvo.glob("*.c"))):
            for n, l in enumerate(f.read_text(encoding="utf-8").splitlines(), 1):
                if l.strip().startswith(("/*", "*", "//")):
                    continue
                for pad in ESPERAS_SEM_PRAZO:
                    if re.search(pad, l):
                        prob.append(f"{f.name}:{n} espera sem prazo: {l.strip()}")
    if not prob:
        ok.append("nenhuma espera do leitor sem prazo (sceCdSync(0), CdSync(0), CdReadSync(0), sceCdDiskReady(0))")
    return prob, ok


def consulta_temperatura() -> tuple[list[str], list[str]]:
    """O único comando S cru da bancada (BC11): sceCdApplySCmd só com o comando 0x03 e o buffer de entrada {0xEF}, a
    consulta da temperatura do PS2Temps. Qualquer outra chamada, outro comando ou outro subcomando reprova."""
    prob, ok = [], []
    chamadas = []
    for f in sorted((RAIZ / "engines/ps2/bancada/src").glob("*.c")) + sorted((RAIZ / "engines/ps2/bancada/iop").glob("*.c")) + sorted((RAIZ / "engines/ps2/bancada/iop_som").glob("*.c")):
        for n, l in enumerate(f.read_text(encoding="utf-8").splitlines(), 1):
            if re.search(r"\bsceCdApplySCmd\s*\(", l) and not l.strip().startswith(("/*", "*", "//")):
                chamadas.append((f.name, n, l.strip()))
    if not chamadas:
        ok.append("nenhum comando S cru no código da bancada")
        return prob, ok
    texto = (RAIZ / "engines/ps2/bancada/src/sondas.c").read_text(encoding="utf-8")
    for arq, n, l in chamadas:
        if arq != "sondas.c" or not re.search(r"sceCdApplySCmd\s*\(\s*0x03\s*,\s*consulta\s*,", l):
            prob.append(f"{arq}:{n} comando S fora da consulta da temperatura: {l}")
    if not re.search(r"static\s+const\s+u8\s+consulta\[1\]\s*=\s*\{\s*0xEF\s*\}", texto):
        prob.append("sondas.c: o buffer da consulta não é o subcomando 0xEF (só leitura)")
    if len(chamadas) != 1:
        prob.append(f"esperava 1 chamada de sceCdApplySCmd (a temperatura); há {len(chamadas)}")
    if not prob:
        ok.append("sceCdApplySCmd: 1 chamada, comando 0x03 com o subcomando 0xEF (a consulta da temperatura do PS2Temps, só leitura)")
    return prob, ok


def caminhos_ps1() -> list[str]:
    """No PS1 o cartão só recebe arquivos B?BANCADA* e só apaga o arquivo de teste."""
    prob = []
    for f in sorted((RAIZ / "projects/MeuJogoPS1/bancada").glob("*.c")):
        texto = f.read_text(encoding="utf-8")
        for n, l in enumerate(texto.splitlines(), 1):
            m = re.search(r"Cartao_(Gravar|Apagar)\(\s*\"([^\"]+)\"", l)
            if m and not m.group(2).startswith("BABANC"):
                prob.append(f"{f.name}:{n} grava/apaga no cartão um arquivo que não é da bancada: {m.group(2)}")
            if re.search(r"\berase\(", l) and "Cartao_Apagar" not in texto[max(0, texto.rfind("int Cartao_Apagar", 0, texto.find(l))):]:
                pass
        # a função format() da BIOS, com o nome do aparelho ("bu00:"); não o __attribute__((format(printf, ...))) do C
        if re.search(r"(?<![(_])\bformat\s*\(\s*\"", texto):
            prob.append(f"{f.name}: chama format() da BIOS")
    return prob


def disco_ps1(cue: Path) -> tuple[list[str], list[str]]:
    sys.path.insert(0, str(RAIZ / "tools" / "verify"))
    import verify  # o leitor de ISO do gate

    prob, info = [], []
    problemas, infos = verify.check_disc(cue)
    prob += [f"disco do PS1: {p}" for p in problemas if "EXE" in p or "SYSTEM.CNF" in p or "BOOT" in p]
    info += infos[:6]
    binf = cue.with_suffix(".bin")
    leitor = verify.CdBin(binf) if hasattr(verify, "CdBin") else None
    if leitor is None:
        for nome in dir(verify):
            obj = getattr(verify, nome)
            if isinstance(obj, type) and hasattr(obj, "dir_entries") and hasattr(obj, "read_extent"):
                leitor = obj(binf)
                break
    if leitor is not None:
        pvd = leitor.user_data(16)
        raiz_lba = int.from_bytes(pvd[158:162], "little")
        raiz_tam = int.from_bytes(pvd[166:170], "little")
        arqs = leitor.dir_entries(raiz_lba, raiz_tam)
        nomes = sorted(k.split(";")[0] for k in arqs)
        info.append("arquivos no disco: " + ", ".join(nomes))
        # o CDINDEX.BIN é o índice de arquivos que o masterizador de CD da engine grava (tools/cdrom_master.py, DT-418): só
        # dados de leitura
        # BC25: o menu Ferramentas. O FERRAM.TXT lista os programas que o menu abre (nome|título|descrição) e o FAIXAS.TXT,
        # as faixas de áudio; os programas listados são aceitos (o usuário escolheu cada um: tools/bancada/ferramentas_ps1.py),
        # os arquivos de dados e textos que vêm com eles também. Um programa (.EXE) que o FERRAM.TXT não lista é problema:
        # ninguém o abre pelo menu, então não deveria estar no disco.
        listados = set()
        for k, (lba, tam, pasta) in arqs.items():
            if k.startswith("FERRAM.TXT") and tam:
                for linha in leitor.read_extent(lba, tam).decode("ascii", "replace").splitlines():
                    nome = linha.split("|")[0].strip().upper()
                    if nome:
                        listados.add(nome)
        if listados:
            info.append("menu Ferramentas (FERRAM.TXT): " + ", ".join(sorted(listados)))
        base = ("BANCADA.EXE", "SYSTEM.CNF", "PADRAO.BIN", "CDINDEX.BIN", "FERRAM.TXT", "FAIXAS.TXT")
        extras = [n for n in nomes if n not in base and n not in listados]
        soltos = [n for n in extras if n.endswith(".EXE")]
        dados = [n for n in extras if not n.endswith(".EXE")]
        if dados:
            info.append(f"arquivos de dados e textos das ferramentas: {dados}")
        if soltos:
            prob.append(f"disco do PS1: programas que o menu Ferramentas não lista: {soltos}")
        sem_arquivo = sorted(n for n in listados if n not in nomes)
        if sem_arquivo:
            prob.append(f"disco do PS1: o FERRAM.TXT lista programas que não estão no disco: {sem_arquivo}")
        for k, (lba, tam, pasta) in arqs.items():
            if k.startswith("SYSTEM.CNF"):
                cnf = leitor.read_extent(lba, tam).decode("ascii", "replace")
                info.append("SYSTEM.CNF: " + cnf.replace("\r", "").replace("\n", " | "))
                if "BANCADA.EXE" not in cnf:
                    prob.append("disco do PS1: o SYSTEM.CNF não aponta para o BANCADA.EXE")
            if k.startswith("BANCADA.EXE"):
                exe = leitor.read_extent(lba, min(tam, 2048))
                if exe[:8] != b"PS-X EXE":
                    prob.append("disco do PS1: o BANCADA.EXE não tem o cabeçalho PS-X EXE")
    return prob, info


def pendrive(pasta: Path) -> tuple[list[str], list[str]]:
    prob, info = [], []
    arqs = sorted(str(p.relative_to(pasta)).replace("\\", "/") for p in pasta.rglob("*") if p.is_file())
    info.append("pasta do pendrive: " + ", ".join(arqs))
    for a in arqs:
        if not a.startswith("APPS/BANCADA/"):
            prob.append(f"pendrive: arquivo fora de APPS/BANCADA/: {a}")
    cfg = pasta / "APPS" / "BANCADA" / "title.cfg"
    if cfg.exists():
        t = cfg.read_text(encoding="utf-8", errors="replace")
        info.append("title.cfg: " + t.strip().replace("\n", " | "))
        if "boot=BANCADA.ELF" not in t:
            prob.append("pendrive: o title.cfg não abre o BANCADA.ELF")
    elf = pasta / "APPS" / "BANCADA" / "BANCADA.ELF"
    if elf.exists() and elf.read_bytes()[:4] != b"\x7fELF":
        prob.append("pendrive: o BANCADA.ELF não é um ELF")
    return prob, info


def main(argv: list[str]) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--ps2-elf", type=Path)
    ap.add_argument("--ps1-elf", type=Path)
    ap.add_argument("--ps1-cue", type=Path)
    ap.add_argument("--pendrive", type=Path)
    ap.add_argument("--nm", default=str(RAIZ / "tools/ps2/ps2dev/ps2dev/ee/bin/mips64r5900el-ps2-elf-nm.exe"))
    ap.add_argument("--nm1", default=str(RAIZ / "tools/toolchains/ps1/bin/mipsel-none-elf-nm.exe"))
    ap.add_argument("--saida", type=Path)
    a = ap.parse_args(argv)
    prob: list[str] = []
    linhas = ["# Auditoria de segurança das bancadas", ""]

    def secao(titulo, p, ok):
        linhas.append(f"## {titulo}")
        linhas.append("")
        linhas.extend([f"- PROBLEMA: {x}" for x in p] or ["- nenhum problema"])
        linhas.extend([f"- ok: {x}" for x in ok])
        linhas.append("")

    if a.ps2_elf:
        s = simbolos(a.nm, a.ps2_elf)
        objdump = a.nm.replace("-nm", "-objdump")
        p, ok = [], []
        for f, m in PROIBIDAS_PS2.items():
            if f not in s:
                ok.append(f"{f} ausente ({m})")
                continue
            quem = chamadores(objdump, a.ps2_elf, f)
            aceitos, motivo = CHAMADORES_ACEITOS_PS2.get(f, (set(), ""))
            if quem and quem <= aceitos:
                ok.append(f"{f} está no binário, chamada só por {', '.join(sorted(quem))}: {motivo}")
            elif not quem:
                ok.append(f"{f} está no binário (veio junto da biblioteca), mas nenhum ponto do programa chama ({m})")
            else:
                p.append(f"PS2: a função {f} ({m}) é chamada por {', '.join(sorted(quem - aceitos))}")
        ok += [f"{f} presente de propósito: {m}" for f, m in CONTROLADAS_PS2.items() if f in s]
        secao("PS2: funções perigosas no BANCADA.ELF", p, ok)
        prob += p
    p, ok = enderecos(FONTES_PS2, ENDERECOS_PS2)
    secao("PS2: endereços de hardware no código", p, ok)
    prob += p
    p, ok = consulta_temperatura()
    secao("PS2: o único comando S ao Mechacon (a temperatura)", p, ok)
    prob += p
    p, ok = esperas(["engines/ps2/bancada/src", "engines/ps2/bancada/iop", "engines/ps2/bancada/iop_som", "projects/MeuJogoPS1/bancada"])
    secao("PS2 e PS1: esperas do leitor com prazo", p, ok)
    prob += p
    p, ok = imports_iop()
    secao("PS2: o módulo próprio do IOP (o leitor medido no IOP)", p, ok)
    prob += p
    if a.ps1_elf:
        s = simbolos(a.nm1, a.ps1_elf)
        p = [f"PS1: a função {f} está no EXE: {m}" for f, m in PROIBIDAS_PS1.items() if f in s]
        ok = [f"{f} ausente ({m})" for f, m in PROIBIDAS_PS1.items() if f not in s]
        secao("PS1: funções perigosas no BANCADA.EXE", p, ok)
        prob += p
    p, ok = teste_leitor_ps1()
    secao("PS1: o comando de teste do leitor (19h) só com as subfunções que leem", p, ok)
    prob += p
    p, ok = cartao_cru_ps1()
    secao("PS1: a leitura direta do cartão só lê (52h, nunca 57h)", p, ok)
    prob += p
    p, ok = enderecos(FONTES_PS1, ENDERECOS_PS1)
    p += caminhos_ps1()
    secao("PS1: endereços de hardware e o cartão", p, ok)
    prob += p
    if a.ps1_cue:
        p, info = disco_ps1(a.ps1_cue)
        secao("PS1: o disco", p, info)
        prob += p
    if a.pendrive:
        p, info = pendrive(a.pendrive)
        secao("PS2: a pasta do pendrive", p, info)
        prob += p
    linhas.insert(1, f"Resultado: {'REPROVADO: ' + str(len(prob)) + ' problema(s)' if prob else 'APROVADO: nada que grave fora da bancada ou mexa no que não volta'}")
    texto = "\n".join(linhas) + "\n"
    if a.saida:
        a.saida.write_text(texto, encoding="utf-8")
    print(texto if prob else linhas[1])
    return 1 if prob else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
