"""O ditado vira o pedido de assets (itens 36m e 39g), do lado do PC:

1. o Whisper (o openai/whisper, pesos Apache-2.0 no Hugging Face; baixado com o aval do usuário em
   tools/ia/modelos/whisper-base ou whisper-small) refaz o texto do ditado.wav, com mais precisão que o Vosk do celular;
2. as frases viram o ai_manifest_whisper.json pelas mesmas regras do DiretorVoz.kt do app (esta é a cópia em Python; os
   dois testes usam as mesmas frases). O Studio prefere este arquivo ao ai_manifest.json do app.

Uso: python -m captura_pc ditado <pasta da sessão>
"""
from __future__ import annotations

import json
import os
import re
import unicodedata

AQUI = os.path.dirname(os.path.abspath(__file__))
MODELOS = os.path.normpath(os.path.join(AQUI, "..", "ia", "modelos"))

UNIDADES = {
    "zero": 0, "um": 1, "uma": 1, "dois": 2, "duas": 2, "tres": 3, "quatro": 4, "cinco": 5, "seis": 6, "sete": 7, "oito": 8,
    "nove": 9, "dez": 10, "onze": 11, "doze": 12, "treze": 13, "catorze": 14, "quatorze": 14, "quinze": 15, "dezesseis": 16,
    "dezessete": 17, "dezoito": 18, "dezenove": 19, "vinte": 20, "trinta": 30, "quarenta": 40, "cinquenta": 50,
    "sessenta": 60, "setenta": 70, "oitenta": 80, "noventa": 90, "cem": 100, "cento": 100, "duzentos": 200, "duzentas": 200,
    "trezentos": 300, "quatrocentos": 400, "quinhentos": 500, "seiscentos": 600, "setecentos": 700, "oitocentos": 800,
    "novecentos": 900,
}
PARTES = [("mao direita", 15), ("mao esquerda", 8), ("cabeca", 26), ("tronco", 2), ("peito", 2), ("costas", 1), ("cintura", 0),
          ("pe direito", 25), ("pe esquerdo", 21), ("braco direito", 13), ("braco esquerdo", 6)]


def simples(t: str) -> str:
    t = unicodedata.normalize("NFD", t.lower())
    t = "".join(c for c in t if unicodedata.category(c) != "Mn")
    t = re.sub(r"[^a-z0-9 x]", " ", t)
    t = re.sub(r"(\d)x(\d)", r"\1 x \2", t)  # "256x256" e "6x250" (o Whisper) viram "256 x 256"
    return re.sub(r"\s+", " ", t).strip()


def algarismos(texto: str) -> str:
    p = simples(texto).split(" ")
    out: list[str] = []
    i = 0
    while i < len(p):
        if p[i].isdigit():
            # o Whisper mistura: "250 e 6" é 256
            total = int(p[i])
            j = i + 1
            while j + 1 < len(p) and p[j] == "e" and (p[j + 1].isdigit() or p[j + 1] in UNIDADES):
                parte = int(p[j + 1]) if p[j + 1].isdigit() else UNIDADES[p[j + 1]]
                if parte >= total:
                    break
                total += parte
                j += 2
            out.append(str(total))
            i = j
            continue
        comeca = (p[i] in UNIDADES and p[i] not in ("um", "uma")) or (p[i] == "mil" and not out)
        if comeca:
            total = grupo = 0
            j = i
            leu = False
            while j < len(p):
                w = p[j]
                if w in UNIDADES:
                    grupo += UNIDADES[w]
                    leu = True
                    j += 1
                elif w == "mil":
                    total += (grupo or 1) * 1000
                    grupo = 0
                    leu = True
                    j += 1
                elif w == "e" and leu and j + 1 < len(p) and p[j + 1] in UNIDADES:
                    j += 1
                else:
                    break
            out.append(str(total + grupo))
            i = j
        else:
            out.append(p[i])
            i += 1
    return " ".join(out)


def _numero(t: str, padrao: str) -> int | None:
    m = re.search(padrao, t)
    return int(m.group(1)) if m else None


def descricao(t: str) -> str:
    t = re.sub(r"^(ia )?(gere|gerar|crie|criar|faca|fazer|quero)(\s+(um|uma|o|a)\b)?\s*", "", t)
    t = re.sub(r"^(asset 3d|objeto 3d|modelo 3d|asset|objeto|modelo|musica tema|musica|trilha|textura|imagem|som|sons|efeito)\b"
               r"(\s+(de|do|da)\b)?(\s+(um|uma)\b)?\s*", "", t)
    return t.strip()


def encerra(fala: str) -> bool:
    return "encerrar sessao" in simples(fala)


def pedidos(fala: str) -> list[dict]:
    t = algarismos(fala)
    for pre in ("ia ", "i a "):
        if t.startswith(pre):
            t = t[len(pre):]
    t = t.strip()
    if not t or encerra(fala):
        return []
    if re.search(r"\b(musica|trilha|tema)\b", t):
        tipo = "musica"
    elif re.search(r"\b(textura|imagem|estampa)\b", t):
        tipo = "textura"
    elif re.search(r"\b(asset 3d|asset|objeto|modelo|malha|3d)\b", t):
        tipo = "objeto3d"
    elif re.search(r"\b(som|sons|efeito|efeitos|barulho)\b", t):
        tipo = "som"
    else:
        return []
    n: dict[str, int] = {}
    for chave, padrao in (("poligonos", r"(\d+) (poligonos|triangulos|faces)"), ("bpm", r"(\d+) bpm"), ("segundos", r"(\d+) (segundos|s)\b"),
                          ("lado", r"(\d+) ?(x|por) ?\d+")):
        v = _numero(t, padrao)
        if v is not None:
            n[chave] = v
    no = _numero(t, r"\bno (\d+)\b")
    if no is not None and 0 <= no <= 31:
        n["no"] = no
    parte = next((p for p in PARTES if p[0] in t), None)
    if parte and "no" not in n:
        n["no"] = parte[1]
    base = {"fala": fala, **n}
    if parte:
        base["parte"] = parte[0]
    if tipo == "som":
        sons = [s.strip() for s in re.split(r"\be som de\b|\be sons de\b", t) if s.strip()]
        if len(sons) > 1:
            return [{"tipo": "som", "descricao": descricao(s), **base} for s in sons]
    return [{"tipo": tipo, "descricao": descricao(t), **base}]


def manifesto(falas: list[str]) -> dict:
    lista = []
    fim = False
    for f in falas:
        fim = fim or encerra(f)
        lista += pedidos(f)
    return {"versao": 1, "pedidos": lista, "encerrar": fim}


def frases(texto: str) -> list[str]:
    """O texto corrido do Whisper em frases: os pontos e cada "IA," começam uma nova."""
    partes = re.split(r"(?<=[.!?])\s+|(?=\b(?:IA|ia|Ia)\s*,)", texto)
    return [p.strip(" .") for p in partes if p and p.strip(" .")]


def modelo_whisper() -> str | None:
    for nome in ("whisper-small", "whisper-base"):
        d = os.path.join(MODELOS, nome)
        if os.path.isfile(os.path.join(d, "config.json")):
            return d
    return None


def transcrever(wav: str, modelo: str) -> str:
    os.environ.setdefault("HF_HUB_OFFLINE", "1")
    os.environ.setdefault("TRANSFORMERS_OFFLINE", "1")
    import numpy as np
    import torch
    from transformers import WhisperForConditionalGeneration, WhisperProcessor
    from scipy.io import wavfile
    taxa, pcm = wavfile.read(wav)
    if pcm.ndim > 1:
        pcm = pcm.mean(axis=1)
    audio = pcm.astype(np.float32) / 32768.0
    if taxa != 16000:
        from scipy.signal import resample_poly
        audio = resample_poly(audio, 16000, taxa).astype(np.float32)
    disp = "cuda" if torch.cuda.is_available() else "cpu"
    proc = WhisperProcessor.from_pretrained(modelo)
    m = WhisperForConditionalGeneration.from_pretrained(modelo).to(disp).eval()
    textos = []
    for ini in range(0, len(audio), 16000 * 30):  # o Whisper ouve 30 s por vez
        pedaco = audio[ini:ini + 16000 * 30]
        ent = proc(pedaco, sampling_rate=16000, return_tensors="pt").input_features.to(disp)
        with torch.no_grad():
            ids = m.generate(ent, language="pt", task="transcribe")
        textos.append(proc.batch_decode(ids, skip_special_tokens=True)[0].strip())
    return " ".join(textos)


def processar(pasta: str) -> dict:
    wav = os.path.join(pasta, "ditado.wav")
    if not os.path.isfile(wav):
        raise ValueError("a sessão não tem o ditado.wav")
    modelo = modelo_whisper()
    if modelo is None:
        raise ValueError("falta o Whisper em tools/ia/modelos/whisper-base (ou whisper-small); peça o download")
    texto = transcrever(wav, modelo)
    open(os.path.join(pasta, "ditado_whisper.txt"), "w", encoding="utf-8").write(texto)
    m = manifesto(frases(texto))
    json.dump(m, open(os.path.join(pasta, "ai_manifest_whisper.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    return m
