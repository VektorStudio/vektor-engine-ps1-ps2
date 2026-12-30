"""Converte um grafo do ComfyUI no formato da interface (o .json dos modelos de workflow) para o formato da API (o que o
POST /prompt aceita), mantendo só os nós que alimentam as saídas pedidas. Os valores dos widgets vão para os nomes das
entradas pelo /object_info do servidor (na ordem da definição; o "control_after_generate" das sementes é pulado).

    python tools/asset3d/grafo_ui_para_api.py <grafo_ui.json> <saida_api.json> --saidas 285,282 [--troca 122.image=x.png]
                                             [--chave 248.switch=false]

--troca NO.ENTRADA=VALOR muda um valor de widget (o número do nó e o nome da entrada; o valor em JSON se der, senão
texto). As notas, as prévias e os nós "Note"/"MarkdownNote" ficam fora. Um nó ComfySwitchNode é resolvido aqui mesmo:
com o valor do widget (ou o --troca), a entrada on_true ou on_false passa direto para quem usa a saída dele.
"""
import argparse
import json
import os
import sys
import urllib.request

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from comfy_cliente import URL  # noqa: E402  (o endereço num lugar só, AG3)

FORA = {"Note", "MarkdownNote", "PreviewImage", "MaskPreview", "Preview3DAdvanced", "Preview3D"}


def info():
    with urllib.request.urlopen(URL + "/object_info", timeout=60) as r:
        return json.loads(r.read())


def widgets_de(defn):
    """Os nomes das entradas que são widget (não ligação), na ordem, com o 'control_after_generate' depois das sementes."""
    nomes = []
    for grupo in ("required", "optional"):
        for nome, spec in (defn.get("input", {}).get(grupo) or {}).items():
            tipo = spec[0] if isinstance(spec, list) and spec else spec
            opts = spec[1] if isinstance(spec, list) and len(spec) > 1 and isinstance(spec[1], dict) else {}
            if isinstance(tipo, list) or tipo in ("INT", "FLOAT", "STRING", "BOOLEAN", "COMBO") or opts.get("multiline") is not None:
                nomes.append(nome)
                if opts.get("control_after_generate") or (tipo == "INT" and nome in ("seed", "noise_seed")):
                    nomes.append(None)  # o widget "fixed/randomize" que a interface grava depois da semente
    return nomes


def main():
    a = argparse.ArgumentParser()
    a.add_argument("ui")
    a.add_argument("saida")
    a.add_argument("--saidas", required=True)
    a.add_argument("--troca", action="append", default=[])
    a.add_argument("--chave", action="append", default=[])
    args = a.parse_args()
    g = json.load(open(args.ui, encoding="utf-8"))
    oi = info()
    nos = {n["id"]: n for n in g["nodes"]}
    links = {l[0]: l for l in g["links"]}  # id -> [id, de, slot, para, slot_para, tipo]
    trocas = {}
    for t in args.troca + args.chave:
        k, v = t.split("=", 1)
        no, ent = k.split(".", 1)
        try:
            v = json.loads(v)
        except ValueError:
            pass
        trocas[(int(no), ent)] = v

    def origem(link_id):
        """(nó, saída) de uma ligação, atravessando os ComfySwitchNode."""
        _, de, slot, *_ = links[link_id]
        n = nos[de]
        if n["type"] == "ComfySwitchNode":
            liga = trocas.get((de, "switch"), (n.get("widgets_values") or [True])[0])
            alvo = "on_true" if liga else "on_false"
            ent = next(i for i in n["inputs"] if i["name"] == alvo)
            return origem(ent["link"])
        return de, slot

    api, fila = {}, [int(s) for s in args.saidas.split(",")]
    while fila:
        nid = fila.pop()
        if str(nid) in api:
            continue
        n = nos[nid]
        if n["type"] in FORA:
            continue
        defn = oi.get(n["type"])
        if defn is None:
            raise SystemExit(f"ERRO: o nó {nid} ({n['type']}) não existe neste ComfyUI")
        entradas = {}
        ligadas = set()
        for i in n.get("inputs", []):
            if i.get("link") is not None:
                de, slot = origem(i["link"])
                entradas[i["name"]] = [str(de), slot]
                ligadas.add(i["name"])
                fila.append(de)
        vals = list(n.get("widgets_values") or [])
        if isinstance(n.get("widgets_values"), dict):
            for k, v in n["widgets_values"].items():
                if k not in ligadas:
                    entradas[k] = v
        else:
            for nome, v in zip(widgets_de(defn), vals):
                if nome and nome not in ligadas:
                    entradas[nome] = v
        for (no, ent), v in trocas.items():
            if no == nid:
                entradas[ent] = v
        api[str(nid)] = {"class_type": n["type"], "inputs": entradas}
    json.dump(api, open(args.saida, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print(f"[API OK] {len(api)} nós: {sorted(set(v['class_type'] for v in api.values()))}")


if __name__ == "__main__":
    main()
