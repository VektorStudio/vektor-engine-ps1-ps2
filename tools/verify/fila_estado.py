"""PR1 da fila (12/11/2026, o pedido do usuário): a fila com o estado obrigatório.

O gate `docs` reprova quando um commit desde a criação da fila cita um item dela pelo código (`K3`, `LANT2`, `N1`...)
e a tabela de estado (a seção "## 4. Estado" do docs/FILA_MEGAPROMPT_2026-11-10.md) não tem a linha desse item. O motivo:
itens foram feitos e commitados sem a linha de estado (o S1 a S5), e a fila parecia parada quando não estava, e vice-versa.

Também devolve, só para informar, os itens da fila que ainda não têm linha de estado nenhuma.
"""
from __future__ import annotations

import re
import subprocess
from pathlib import Path

FILA = Path("docs") / "FILA_MEGAPROMPT_2026-11-10.md"
# a fila foi criada no commit 76ff1f92 (10/11/2026 07:45:31 -0300). Com a data e a hora: só com a data, o git completa
# com a hora de agora, e o resultado mudava ao longo do dia (13/11: depois da meia-noite entrava o b87b1e4b, de 10/11 à
# 01:03, de antes da fila, com os botões "L1+L2" que se confundiam com os itens L1 e L2)
DESDE = "2026-11-10 07:45:31 -0300"
_CODIGO = r"[A-Z]{1,4}\d+[a-z]?"

# os commits que citam um código igual ao de um item da fila, mas falam de outra coisa (14/11/2026). Cada par (os 8
# primeiros caracteres do hash, o código) tem o motivo; só estes pares são ignorados, nunca o código inteiro
FALSOS_POSITIVOS = {
    ("2c0b9e5e", "L1"): "as medidas da perna no IK do PS1 (L1, L2 e d), não a abertura 3D",
    ("2c0b9e5e", "L2"): "as medidas da perna no IK do PS1 (L1, L2 e d), não a abertura do Hollow Creek",
    ("2c656464", "L1"): "os botões L1+R1+L2+R2 (a foto da versão de teste do Ponto Morto), não a abertura 3D",
    ("2c656464", "L2"): "os botões L1+R1+L2+R2 (a foto da versão de teste do Ponto Morto), não a abertura do Hollow Creek",
    ("9e10ef4c", "L1"): "a mensagem explica o falso positivo do 2c656464",
    ("d0ebceb1", "L1"): "os botões L1 + R1 + Start que ligam o medidor do MJ10, não a abertura 3D",
    ("9e10ef4c", "L2"): "a mensagem explica o falso positivo do 2c656464",
    ("5f192a0b", "L1"): "a mensagem do próprio registro do falso positivo do 2c656464",
    ("5f192a0b", "L2"): "a mensagem do próprio registro do falso positivo do 2c656464",
    ("2cb765ca", "L2"): "o botão L2 (L2+R2 troca o modo de vídeo da bancada do PS2), não a abertura do Hollow Creek",
    ("5c9ab8ba", "L1"): "a mensagem explica o falso positivo do 2c0b9e5e",
    ("5c9ab8ba", "L2"): "a mensagem explica o falso positivo do 2c0b9e5e",
    ("5c9ab8ba", "M1"): "os achados médios da revisão da bancada (M1 a M8), não a parede de floresta",
    ("5c9ab8ba", "M5"): "o achado médio M5 da revisão da bancada (o índice do PS2), não o item do PS2 da floresta",
    ("68df8c2f", "K1"): "o achado K1 da revisão BC14 (o salvar de novo por destino), não os quads",
    ("68df8c2f", "K2"): "o achado K2 da revisão BC14 (o ID com o i.LINK), não a GTE intercalada",
    ("68df8c2f", "M1"): "os achados médios da revisão BC14 (M1 a M14), não a parede de floresta",
    ("6d1f7839", "U1"): "os pacotes da análise do Studio (U1 a U8, renomeados DSU1 a DSU8 em 16/11), não a IA por faixas do PS2",
    ("338e54ae", "U1"): "a mensagem explica a troca de nome (U1 a U5 já eram do bloco U do PS2), não a IA por faixas",
    ("338e54ae", "U5"): "a mensagem explica a troca de nome (U1 a U5 já eram do bloco U do PS2), não as regras do PS2",
}


def itens_e_estado(texto: str) -> tuple[list[str], dict[str, str]]:
    """Os códigos dos itens (nas tabelas antes da seção de estado) e as linhas de estado (código -> texto)."""
    i = texto.find("## 4. Estado")
    corpo, estado = (texto, "") if i < 0 else (texto[:i], texto[i:])
    # só as tabelas da seção 3 (a fila): as outras seções têm tabelas de outra coisa (o SPU2 é o chip de som do PS2)
    j = corpo.find("## 3. A fila")
    if j >= 0:
        corpo = corpo[j:]
    itens: list[str] = []
    tabela_de_itens = False  # só as tabelas com o cabeçalho "| # |" são de itens (as outras comparam com o hardware)
    for linha in corpo.splitlines():
        if not linha.startswith("|"):
            tabela_de_itens = False
            continue
        if linha.startswith("| # |"):
            tabela_de_itens = True
            continue
        m = re.match(rf"^\| ({_CODIGO}) \|", linha)
        if tabela_de_itens and m and m.group(1) not in itens:
            itens.append(m.group(1))
    st: dict[str, str] = {}
    for linha in estado.splitlines():
        m = re.match(rf"^\| ({_CODIGO}) \| (.*?) \|", linha)
        if m:
            st[m.group(1)] = m.group(2)
    return itens, st


def citados_nos_commits(raiz: Path, itens: list[str], mensagens: list[tuple[str, str]] | None = None) -> dict[str, list[str]]:
    """Código do item -> os commits (hash curto) cuja mensagem o cita como palavra inteira. 'mensagens' (hash, texto)
    substitui o git log (o teste)."""
    if mensagens is None:
        saida = subprocess.run(["git", "log", f"--since={DESDE}", "--format=%h%x00%B%x01"], capture_output=True, cwd=raiz)
        mensagens = []
        for bloco in saida.stdout.decode("utf-8", errors="replace").split("\x01"):
            if "\x00" in bloco:
                h, corpo = bloco.split("\x00", 1)
                mensagens.append((h.strip(), corpo))
    conjunto = set(itens)
    citados: dict[str, list[str]] = {}
    for h, corpo in mensagens:
        for m in re.finditer(rf"(?<![A-Za-z0-9_]){_CODIGO}(?![A-Za-z0-9_])", corpo):
            c = m.group(0)
            if (h[:8], c) in FALSOS_POSITIVOS:
                continue
            if c in conjunto and h not in citados.setdefault(c, []):
                citados[c].append(h)
    return citados


def conferir(raiz: Path, mensagens: list[tuple[str, str]] | None = None, texto: str | None = None) -> tuple[list[str], list[str]]:
    """(problemas, sem_registro): os itens citados em commits sem a linha de estado (reprova) e os itens da fila sem
    linha de estado nenhuma (informa)."""
    if texto is None:
        arq = raiz / FILA
        if not arq.exists():
            return [f"{FILA.as_posix()} não existe"], []
        texto = arq.read_text(encoding="utf-8", errors="replace")
    itens, st = itens_e_estado(texto)
    citados = citados_nos_commits(raiz, itens, mensagens)
    problemas = [f"{c}: citado no commit {', '.join(hs[:3])} e sem a linha na tabela de estado da fila"
                 for c, hs in sorted(citados.items()) if c not in st]
    sem_registro = [c for c in itens if c not in st]
    return problemas, sem_registro
