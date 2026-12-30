"""Grava os grafos (formato da API do ComfyUI) que os condutores mandam: no repositório (tools/asset3d/workflows/, a
fonte versionada) e na pasta de workflows do ComfyUI (user/default/workflows/psx/, para abrir na tela dele: o ComfyUI
aceita o formato da API arrastando o arquivo). Regra 8 do CLAUDE.md: os workflows de IA ficam salvos e mapeados."""
import json
import os

AQUI = os.path.dirname(os.path.abspath(__file__))
COMFY = os.environ.get("COMFYUI", r"<COMFYUI_DIR>")


def salvar(nome, grafo):
    """Grava <nome>.api.json nos dois lugares (o nome sem o prefixo do asset: o grafo é o mesmo para todos)."""
    for d in (os.path.join(AQUI, "workflows"), os.path.join(COMFY, "user", "default", "workflows", "psx")):
        try:
            os.makedirs(d, exist_ok=True)
            with open(os.path.join(d, f"{nome}.api.json"), "w", encoding="utf-8", newline="\n") as f:
                json.dump(grafo, f, ensure_ascii=False, indent=1)
        except OSError as e:
            print(f"AVISO: não gravei o workflow em {d}: {e}")
