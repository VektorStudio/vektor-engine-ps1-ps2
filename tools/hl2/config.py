"""Os caminhos do porte num lugar só (docs/ps2/HL2_PROMPT_MESTRE.md, seção 2).

Cada caminho pode ser trocado por uma variável de ambiente, para os testes e para outra máquina.
"""
from __future__ import annotations

import os
from pathlib import Path


def _caminho(var: str, padrao: str) -> Path:
    return Path(os.environ.get(var, padrao))


# o disco do Xbox, como o usuário guardou
ORIGINAL = _caminho("HL2_ORIGINAL", r"<USER_HOME>\Downloads\Half-Life 2")
GAMEMEDIA = ORIGINAL / "GameMedia"

# a pasta do porte no D:
RAIZ = _caminho("HL2_RAIZ", r"<LOCAL_PORT_DIR>")
FERRAMENTAS = RAIZ / "0_FERRAMENTAS"
EXTRACAO = RAIZ / "1_EXTRACAO"
MANIFESTO = EXTRACAO / "00_MANIFESTO"
XZP = EXTRACAO / "01_XZP"
ARQUIVOS = EXTRACAO / "02_ARQUIVOS"
CONVERTIDO = EXTRACAO / "03_CONVERTIDO"
PACOTES_PS2 = EXTRACAO / "04_PACOTES_PS2"
CONFERENCIA = EXTRACAO / "05_CONFERENCIA"
JOGOS_TESTE = RAIZ / "2_JOGOS_TESTE"

XZPTOOL = FERRAMENTAS / "xzptool.exe"

# os pacotes do disco: o principal e o das falas em inglês
PACOTES = ("zip0_xbox", "zip0_xbox_english")
