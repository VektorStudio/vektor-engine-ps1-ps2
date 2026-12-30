"""Os registradores do hardware do PS1 e o que cada bit quer dizer, pelo psx-spx (DocumentaçãoExterna/psx-spx: GPU Status
Register, DMA Channels, Interrupts, Timers, SPU Control and Status, CD-ROM HSTS, CPU Specifications - COP0, Memory
Control). Cada decodificador recebe os números e devolve um dicionário legível."""
from __future__ import annotations

EXCECOES = {0x00: ("INT", "interrupção externa"), 0x04: ("AdEL", "endereço errado na leitura ou na busca de instrução"),
            0x05: ("AdES", "endereço errado na escrita"), 0x06: ("IBE", "erro de barramento na busca de instrução"),
            0x07: ("DBE", "erro de barramento na leitura ou na escrita"), 0x08: ("Sys", "instrução syscall"),
            0x09: ("Bp", "instrução break"), 0x0A: ("RI", "instrução inexistente"),
            0x0B: ("CpU", "coprocessador desligado no SR"), 0x0C: ("Ovf", "estouro aritmético (add/addi/sub)")}
IRQS = ["VBLANK", "GPU", "CDROM", "DMA", "TMR0", "TMR1", "TMR2", "controle/cartão", "SIO", "SPU", "lightpen/PIO"]
CANAIS_DMA = ["MDECin", "MDECout", "GPU", "CDROM", "SPU", "PIO", "OTC"]


def bits(v: int, a: int, b: int | None = None) -> int:
    b = a if b is None else b
    return (v >> a) & ((1 << (b - a + 1)) - 1)


# ---------------------------------------------------------------- COP0
def sr(v: int) -> dict:
    return {"valor": f"0x{v:08X}", "interrupcoes_ligadas (IEc)": bool(v & 1), "modo_usuario (KUc)": bool(v & 2),
            "mascara_IM (bits 8-15)": f"0x{bits(v, 8, 15):02X}", "cache_isolado (Isc)": bool(v & (1 << 16)),
            "vetores_na_ROM (BEV)": bool(v & (1 << 22)), "COP0 em modo usuário (CU0)": bool(v & (1 << 28)),
            "GTE ligada (CU2)": bool(v & (1 << 30))}


def cause(v: int) -> dict:
    cod = bits(v, 2, 6)
    nome, texto = EXCECOES.get(cod, (f"0x{cod:02X}", "código não usado no PS1"))
    return {"valor": f"0x{v:08X}", "ExcCode": f"{cod} {nome}", "o_que_e": texto, "IP (pendentes)": f"0x{bits(v, 8, 15):02X}",
            "no_delay_slot (BD)": bool(v & (1 << 31)), "coprocessador (CE)": bits(v, 28, 29)}


# ---------------------------------------------------------------- interrupções
def interrupcoes(i_stat: int, i_mask: int) -> dict:
    lista = []
    for b, n in enumerate(IRQS):
        if i_stat & (1 << b) or i_mask & (1 << b):
            lista.append(f"IRQ{b} {n}: {'pendente' if i_stat & (1 << b) else 'quieta'}, {'ligada' if i_mask & (1 << b) else 'mascarada'}")
    return {"I_STAT": f"0x{i_stat:04X}", "I_MASK": f"0x{i_mask:04X}", "por_irq": lista}


# ---------------------------------------------------------------- DMA
def chcr(v: int) -> dict:
    return {"valor": f"0x{v:08X}", "sentido": "RAM -> dispositivo" if v & 1 else "dispositivo -> RAM",
            "passo": "-4" if v & 2 else "+4", "modo": ["burst", "fatias", "lista ligada", "reservado"][bits(v, 9, 10)],
            "ocupado (bit 24)": bool(v & (1 << 24)), "forcado (bit 28)": bool(v & (1 << 28))}


def dicr(v: int) -> dict:
    return {"valor": f"0x{v:08X}", "erro_de_barramento (bit 15)": bool(v & (1 << 15)),
            "mascara_canais (16-22)": f"0x{bits(v, 16, 22):02X}", "mestre_ligado (bit 23)": bool(v & (1 << 23)),
            "flags_canais (24-30)": f"0x{bits(v, 24, 30):02X}", "flag_mestre (bit 31)": bool(v & (1 << 31))}


def dpcr(v: int) -> dict:
    return {"valor": f"0x{v:08X}", "canais": [f"{CANAIS_DMA[c]}: {'ligado' if v & (1 << (c * 4 + 3)) else 'desligado'}, prioridade {bits(v, c * 4, c * 4 + 2)}" for c in range(7)]}


# ---------------------------------------------------------------- GPU
def gpustat(v: int) -> dict:
    hres = [256, 320, 512, 640][bits(v, 17, 18)] if not v & (1 << 16) else 368
    vres = 480 if (v & (1 << 19)) and (v & (1 << 22)) else 240
    return {"valor": f"0x{v:08X}", "pagina_de_textura": f"x={bits(v, 0, 3) * 64}, y={bits(v, 4) * 256}",
            "semitransparencia": ["B/2+F/2", "B+F", "B-F", "B+F/4"][bits(v, 5, 6)],
            "cores_da_textura": ["4 bits", "8 bits", "15 bits", "reservado"][bits(v, 7, 8)], "pontilhado": bool(v & (1 << 9)),
            "desenha_na_area_mostrada": bool(v & (1 << 10)), "resolucao": f"{hres}x{vres}",
            "video": "PAL 50 Hz" if v & (1 << 20) else "NTSC 60 Hz", "cor_da_tela": "24 bits" if v & (1 << 21) else "15 bits",
            "entrelacado": bool(v & (1 << 22)), "tela_ligada": not v & (1 << 23), "irq1": bool(v & (1 << 24)),
            "pronta_para_comando (bit 26)": bool(v & (1 << 26)), "dado_para_ler (bit 27)": bool(v & (1 << 27)),
            "fila_vazia (bit 28)": bool(v & (1 << 28)), "dma": ["desligado", "?", "CPU -> GP0", "GPUREAD -> CPU"][bits(v, 29, 30)]}


# ---------------------------------------------------------------- timers
def timer_modo(v: int, n: int) -> dict:
    fonte = {0: ["clock do sistema", "dotclock"], 1: ["clock do sistema", "hblank"], 2: ["clock do sistema", "clock / 8"]}[n]
    return {"valor": f"0x{v:04X}", "sincronizado": bool(v & 1), "modo_sinc": bits(v, 1, 2), "zera_no_alvo": bool(v & 8),
            "irq_no_alvo": bool(v & 16), "irq_no_FFFF": bool(v & 32), "repete": bool(v & 64),
            "fonte": fonte[bits(v, 9) if n == 2 else bits(v, 8)], "atingiu_alvo": bool(v & (1 << 11)), "atingiu_FFFF": bool(v & (1 << 12))}


# ---------------------------------------------------------------- SPU
def spucnt(v: int) -> dict:
    return {"valor": f"0x{v:04X}", "ligada (bit 15)": bool(v & (1 << 15)), "sem_mudo (bit 14)": bool(v & (1 << 14)),
            "reverb (bit 7)": bool(v & (1 << 7)), "irq9 (bit 6)": bool(v & (1 << 6)),
            "transferencia": ["parada", "manual", "DMA escrita", "DMA leitura"][bits(v, 4, 5)],
            "entrada_do_CD (bit 0)": bool(v & 1), "reverb_do_CD (bit 2)": bool(v & 4)}


def spustat(v: int) -> dict:
    return {"valor": f"0x{v:04X}", "transferindo (bit 10)": bool(v & (1 << 10)), "irq9 (bit 6)": bool(v & (1 << 6)),
            "modo_aplicado": f"0x{bits(v, 0, 5):02X}"}


def volume(v: int) -> str:
    if v & 0x8000:
        return f"varredura 0x{v:04X}"
    s = v if v < 0x4000 else v - 0x8000
    return f"{s * 100 // 0x3FFF}% (0x{v:04X})"


# ---------------------------------------------------------------- CD-ROM
def hsts(v: int) -> dict:
    return {"valor": f"0x{v:02X}", "banco": bits(v, 0, 1), "tocando_XA (bit 2)": bool(v & 4),
            "fila_de_parametros_vazia (bit 3)": bool(v & 8), "pode_escrever_parametro (bit 4)": bool(v & 16),
            "tem_resposta (bit 5)": bool(v & 32), "dado_pendente (bit 6)": bool(v & 64), "ocupado (bit 7)": bool(v & 128)}


# ---------------------------------------------------------------- os conjuntos de portas de cada ferramenta
PORTAS_IRQ = [(0x1F801070, 2), (0x1F801074, 2)]
PORTAS_DMA = [(0x1F8010F0, 4), (0x1F8010F4, 4)] + [(0x1F801080 + c * 0x10 + k, 4) for c in range(7) for k in (0, 4, 8)]
PORTAS_TIMERS = [(0x1F801100 + n * 0x10, 2) for n in range(3)] + [(0x1F801108 + n * 0x10, 2) for n in range(3)]
PORTAS_TIMERS_MODO = [(0x1F801104 + n * 0x10, 2) for n in range(3)]
PORTAS_GPU = [(0x1F801814, 4)]
PORTAS_SPU = [(0x1F801D80, 2), (0x1F801D82, 2), (0x1F801D84, 2), (0x1F801D86, 2), (0x1F801DAA, 2), (0x1F801DAE, 2),
              (0x1F801DA2, 2), (0x1F801DA6, 2), (0x1F801D9C, 2), (0x1F801D9E, 2), (0x1F801DB0, 2), (0x1F801DB2, 2)]
PORTAS_SIO = [(0x1F801044, 2), (0x1F801048, 2), (0x1F80104A, 2), (0x1F80104E, 2)]
PORTAS_MEMCTRL = [(0x1F801000 + k, 4) for k in range(0, 0x24, 4)] + [(0x1F801060, 4), (0xFFFE0130, 4)]
NOMES_MEMCTRL = ["Exp1 base", "Exp2 base", "Exp1 delay", "Exp3 delay", "BIOS delay", "SPU delay", "CDROM delay",
                 "Exp2 delay", "COM delay", "RAM_SIZE", "Cache control (BCC)"]


def porta_voz(n: int) -> list[tuple[int, int]]:
    base = 0x1F801C00 + n * 0x10
    return [(base + k, 2) for k in (0, 2, 4, 6, 8, 0xA, 0xC, 0xE)]


def voz(n: int, v: list[int]) -> dict:
    vol_e, vol_d, passo, inicio, adsr1, adsr2, atual, laco = v
    return {"voz": n, "volume": f"E {volume(vol_e)}, D {volume(vol_d)}", "taxa": f"0x{passo:04X} ({passo * 44100 // 4096} Hz)",
            "inicio": f"0x{inicio * 8:05X}", "laco": f"0x{laco * 8:05X}", "ADSR": f"0x{adsr2:04X}{adsr1:04X}",
            "volume_do_envelope": f"0x{atual:04X}", "tocando": atual != 0}
