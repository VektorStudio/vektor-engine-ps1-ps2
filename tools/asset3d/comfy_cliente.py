"""AG3 (28/11/2026): o cliente único do ComfyUI, usado pelo Qwen Image (qwen_imagem.py), pelo TRELLIS.2 e o Pixal3D
(trellis2.py) e pelo Hunyuan3D (conduz_comfy.py).

O endereço fica num lugar só: a variável COMFY_URL ou http://127.0.0.1:8188 (o mesmo do `ps1cli ia diagnostico`, AG1),
e a pasta do ComfyUI em COMFY_DIR. Antes de cada pedido o cliente confere a fila (vazia: dois grafos pesados juntos
estouram a placa) e a memória livre da placa e da RAM (04/11: o PC travou com ~12 GB de RAM livres). Cada pedido vai
para o registro (output/psx/registro.jsonl do ComfyUI): o grafo resumido, o tempo, o pico de VRAM, o estado e as saídas.
Com Cliente(projeto=...) valem os limites do jogo (AG7: LIMITES_IA.json, o uso em IA_USO.json) e o cache: o mesmo grafo
já gerado, com as saídas no disco, volta sem gerar de novo.

    from comfy_cliente import Cliente
    c = Cliente()
    nome = c.enviar_imagem("ref.png")              # /upload/image -> o nome em input/psx/
    r = c.rodar(grafo, nome="qwen_t2i", ram_min_gb=18)   # /prompt e /history; levanta Recusado ou Falhou
    png = c.baixar(r["arquivos"][0])               # /view

    python tools/asset3d/comfy_cliente.py estado     # a placa, a RAM e a fila, sem rodar nada
"""
import json
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid

URL = os.environ.get("COMFY_URL", "http://127.0.0.1:8188").rstrip("/")
COMFY = os.environ.get("COMFY_DIR", r"<COMFYUI_DIR>")


class Recusado(RuntimeError):
    """O pedido nem foi enviado (a fila ocupada, pouca memória, o grafo recusado pelo ComfyUI)."""


class Falhou(RuntimeError):
    """O ComfyUI aceitou e o grafo falhou (o erro do nó) ou parou de responder."""


class Cliente:
    def __init__(self, url=URL, comfy=COMFY, registro=None, http=None, dormir=time.sleep, projeto=None):
        self.url = url.rstrip("/")
        self.projeto = projeto  # com o projeto, valem os limites e o cache do AG7 (LIMITES_IA.json e IA_USO.json)
        self.comfy = comfy
        self.registro = registro if registro is not None else os.path.join(comfy, "output", "psx", "registro.jsonl")
        self._http = http or self._urllib
        self._dormir = dormir

    # o transporte (trocado nos testes)
    def _urllib(self, metodo, caminho, corpo=None, tipo="application/json", timeout=30):
        req = urllib.request.Request(self.url + caminho, data=corpo, method=metodo, headers={"Content-Type": tipo})
        with urllib.request.urlopen(req, timeout=timeout) as r:
            return r.read()

    def pedir(self, caminho, dados=None, timeout=30):
        corpo = self._http("GET" if dados is None else "POST", caminho,
                           None if dados is None else json.dumps(dados).encode(), "application/json", timeout)
        return json.loads(corpo) if corpo and corpo.strip() else {}  # o /free responde sem corpo

    def estado(self):
        """A placa (o nome e a VRAM livre), a RAM livre e o tamanho da fila."""
        s = self.pedir("/system_stats")
        f = self.pedir("/queue")
        d = (s.get("devices") or [{}])[0]
        return {"versao": s.get("system", {}).get("comfyui_version"), "placa": d.get("name"),
                "vram_livre": d.get("vram_free", 0), "ram_livre": s.get("system", {}).get("ram_free", 0),
                "fila": len(f.get("queue_running", [])) + len(f.get("queue_pending", []))}

    def conferir(self, vram_min_gb=0.0, ram_min_gb=0.0):
        """Recusa se a fila não está vazia ou se falta memória. Devolve o estado conferido."""
        e = self.estado()
        if e["fila"]:
            raise Recusado(f"a fila do ComfyUI tem {e['fila']} pedido(s): espere terminar")
        if e["ram_livre"] / 1e9 < ram_min_gb:
            raise Recusado(f"só {e['ram_livre'] / 1e9:.1f} GB de RAM livre (o mínimo é {ram_min_gb:.0f} GB): feche programas")
        if e["vram_livre"] / 1e9 < vram_min_gb:
            raise Recusado(f"só {e['vram_livre'] / 1e9:.1f} GB livres na placa (o mínimo é {vram_min_gb:.0f} GB)")
        return e

    def enviar_imagem(self, caminho, subpasta="psx"):
        """Manda a imagem pelo /upload/image (substitui a de mesmo nome) e devolve o nome para o LoadImage."""
        limite = uuid.uuid4().hex
        with open(caminho, "rb") as f:
            dados = f.read()
        partes = [
            f'--{limite}\r\nContent-Disposition: form-data; name="image"; filename="{os.path.basename(caminho)}"\r\n'
            "Content-Type: application/octet-stream\r\n\r\n".encode() + dados + b"\r\n",
            f'--{limite}\r\nContent-Disposition: form-data; name="subfolder"\r\n\r\n{subpasta}\r\n'.encode(),
            f'--{limite}\r\nContent-Disposition: form-data; name="overwrite"\r\n\r\ntrue\r\n'.encode(),
            f"--{limite}--\r\n".encode(),
        ]
        r = json.loads(self._http("POST", "/upload/image", b"".join(partes), f"multipart/form-data; boundary={limite}", 60))
        return f"{r['subfolder']}/{r['name']}" if r.get("subfolder") else r["name"]

    def baixar(self, arquivo):
        """Os bytes de uma saída pelo /view (arquivo = o dicionário {filename, subfolder, type} das saídas)."""
        q = urllib.parse.urlencode({"filename": arquivo["filename"], "subfolder": arquivo.get("subfolder", ""),
                                    "type": arquivo.get("type", "output")})
        return self._http("GET", "/view?" + q, None, "application/json", 120)

    def rodar(self, grafo, nome="pedido", vram_min_gb=0.0, ram_min_gb=0.0, liberar=True, espera=2.0, sem_resposta=30):
        """Confere, envia o grafo, espera o /history e devolve {prompt_id, status, tempo, pico_vram, saidas, arquivos}.
        Com o projeto: o mesmo grafo já gerado (as saídas ainda no disco) volta do cache sem gerar; fora dos limites, Recusado."""
        chave = chave_do_pedido(grafo)
        if self.projeto:
            uso = self.uso()
            feito = uso["pedidos"].get(chave, {}).get("resultado")
            if feito and all(os.path.exists(self.caminho_saida(a)) for a in feito["arquivos"]):
                print("cache: o mesmo pedido já foi gerado", feito["prompt_id"])
                return dict(feito, cache=True)
            self.dentro_dos_limites(uso, chave)
        try:
            r = self._rodar(grafo, nome, vram_min_gb, ram_min_gb, liberar, espera, sem_resposta)
        except Falhou:
            self._contar(chave, None, 0.0)
            raise
        self._contar(chave, r, r["tempo"])
        return r

    def _rodar(self, grafo, nome, vram_min_gb, ram_min_gb, liberar, espera, sem_resposta):
        if liberar:
            self.pedir("/free", {"unload_models": True, "free_memory": True})
        e = self.conferir(vram_min_gb, ram_min_gb)
        try:
            pid = self.pedir("/prompt", {"prompt": grafo, "client_id": str(uuid.uuid4())})["prompt_id"]
        except urllib.error.HTTPError as x:
            raise Recusado("o ComfyUI recusou o grafo: " + x.read().decode(errors="replace")[:3000]) from x
        print("pedido", pid, flush=True)
        t0, menor, falhas = time.time(), e["vram_livre"], 0
        while True:
            self._dormir(espera)
            try:
                menor = min(menor, self.estado()["vram_livre"])
                h = self.pedir(f"/history/{pid}")
                falhas = 0
            except (OSError, ValueError):
                falhas += 1
                if falhas >= sem_resposta:
                    self._registrar(nome, grafo, pid, "sem resposta", time.time() - t0, e["vram_livre"] - menor, {})
                    raise Falhou("o ComfyUI parou de responder no meio do pedido")
                continue
            if pid in h:
                h = h[pid]
                break
        st = h.get("status", {})
        erros = [f"{m[1].get('node_type')}: {m[1].get('exception_message')}" for m in st.get("messages", [])
                 if m[0] in ("execution_error", "execution_interrupted")]
        r = {"prompt_id": pid, "versao_comfyui": e["versao"], "status": st.get("status_str"), "tempo": time.time() - t0, "pico_vram": e["vram_livre"] - menor,
             "saidas": h.get("outputs", {}), "arquivos": arquivos(h.get("outputs", {}))}
        self._registrar(nome, grafo, pid, r["status"], r["tempo"], r["pico_vram"], r["saidas"], erros)
        print(f"status: {r['status']} | tempo: {r['tempo']:.0f} s | pico de VRAM usado: {r['pico_vram'] / 1e9:.1f} GB")
        if erros:
            raise Falhou("; ".join(erros))
        return r

    # AG7: os limites de produção por jogo e o uso
    def limites(self):
        """O LIMITES_IA.json do projeto sobre os padrões (gerações, tentativas do mesmo pedido, minutos e MB em assets/ia)."""
        lim = dict(LIMITES_PADRAO)
        arq = os.path.join(self.projeto, "LIMITES_IA.json")
        if os.path.exists(arq):
            with open(arq, encoding="utf-8") as f:
                lim.update({k: v for k, v in json.load(f).items() if k in LIMITES_PADRAO})
        return lim

    def uso(self):
        arq = os.path.join(self.projeto, "IA_USO.json")
        if os.path.exists(arq):
            with open(arq, encoding="utf-8") as f:
                return json.load(f)
        return {"geracoes": 0, "segundos": 0.0, "pedidos": {}}

    def dentro_dos_limites(self, uso, chave):
        lim = self.limites()
        tentativas = uso["pedidos"].get(chave, {}).get("tentativas", 0)
        disco = sum(os.path.getsize(os.path.join(d, n)) for d, _, ns in os.walk(os.path.join(self.projeto, "assets", "ia")) for n in ns)
        for passou, msg in ((uso["geracoes"] >= lim["geracoes"], f"o teto de {lim['geracoes']} gerações do jogo"),
                            (tentativas >= lim["tentativas"], f"as {lim['tentativas']} tentativas deste pedido"),
                            (uso["segundos"] >= lim["minutos"] * 60, f"o teto de {lim['minutos']} minutos de geração"),
                            (disco >= lim["disco_mb"] * 1e6, f"o teto de {lim['disco_mb']} MB em assets/ia")):
            if passou:
                raise Recusado(f"chegou a {msg} (LIMITES_IA.json do projeto)")

    def _contar(self, chave, r, segundos):
        if not self.projeto:
            return
        uso = self.uso()
        uso["geracoes"] += 1
        uso["segundos"] = round(uso["segundos"] + segundos, 1)
        p = uso["pedidos"].setdefault(chave, {"tentativas": 0})
        p["tentativas"] += 1
        if r is not None:
            p["resultado"] = {k: r[k] for k in ("prompt_id", "versao_comfyui", "status", "saidas", "arquivos")}
        with open(os.path.join(self.projeto, "IA_USO.json"), "w", encoding="utf-8", newline="\n") as f:
            json.dump(uso, f, ensure_ascii=False, indent=1)

    def caminho_saida(self, arquivo):
        """O caminho no disco de uma saída (o ComfyUI na mesma máquina)."""
        return os.path.join(self.comfy, arquivo.get("type", "output"), arquivo.get("subfolder", ""), arquivo["filename"])

    def _registrar(self, nome, grafo, pid, status, tempo, pico, saidas, erros=()):
        linha = {"data": time.strftime("%Y-%m-%d %H:%M:%S"), "nome": nome, "prompt_id": pid, "status": status,
                 "tempo_s": round(tempo, 1), "pico_vram_gb": round(pico / 1e9, 2),
                 "nos": sorted({n.get("class_type", "?") for n in grafo.values()}),
                 "arquivos": [a["filename"] for a in arquivos(saidas)], "erros": list(erros)}
        try:
            os.makedirs(os.path.dirname(self.registro), exist_ok=True)
            with open(self.registro, "a", encoding="utf-8") as f:
                f.write(json.dumps(linha, ensure_ascii=False) + "\n")
        except OSError as x:
            print(f"AVISO: não gravei o registro em {self.registro}: {x}")


LIMITES_PADRAO = {"geracoes": 200, "tentativas": 3, "minutos": 600, "disco_mb": 2000}


def chave_do_pedido(grafo):
    """O sha256 do grafo em JSON canônico: o mesmo pedido (os mesmos nós, prompt e semente) dá a mesma chave."""
    import hashlib
    return hashlib.sha256(json.dumps(grafo, sort_keys=True, ensure_ascii=False).encode()).hexdigest()[:16]


def registrar_no_manifesto(projeto, arquivo, modelo, licenca, prompt="", semente=None, refs=(), workflow="", versao_modelo="",
                           versao_comfyui=""):
    """AG6: o registro do asset no ASSET_MANIFEST.json do jogo (o mesmo formato do ManifestoDeAssets do Core): o sha256 do
    arquivo, o modelo e a versão, a licença, o prompt, a semente, o sha256 de cada referência, o workflow e o ComfyUI."""
    import hashlib

    def sha(c):
        with open(c, "rb") as f:
            return hashlib.sha256(f.read()).hexdigest()

    arq_m = os.path.join(projeto, "ASSET_MANIFEST.json")
    m = {"assets": []}
    if os.path.exists(arq_m):
        with open(arq_m, encoding="utf-8") as f:
            m = json.load(f)
    rel = os.path.relpath(os.path.abspath(arquivo), os.path.abspath(projeto)).replace("\\", "/")
    m["assets"] = [a for a in m.get("assets", []) if a.get("arquivo") != rel]
    m["assets"].append({"arquivo": rel, "sha256": sha(arquivo), "modelo": modelo, "versao_modelo": versao_modelo,
                        "licenca": licenca, "prompt": prompt, "semente": semente, "hash_referencias": [sha(r) for r in refs],
                        "workflow": workflow, "versao_comfyui": versao_comfyui})
    with open(arq_m, "w", encoding="utf-8", newline="\n") as f:
        json.dump(m, f, ensure_ascii=False, indent=2)
        f.write("\n")
    return rel


def copiar_para_o_projeto(cliente, projeto, arquivo, modelo, licenca, prompt, semente, refs, workflow, versao_comfyui):
    """Baixa a saída pelo /view para <projeto>/assets/ia/<nome> e a registra no manifesto; devolve o caminho relativo."""
    destino = os.path.join(projeto, "assets", "ia", arquivo["filename"])
    os.makedirs(os.path.dirname(destino), exist_ok=True)
    with open(destino, "wb") as f:
        f.write(cliente.baixar(arquivo))
    return registrar_no_manifesto(projeto, destino, modelo, licenca, prompt, semente, refs, workflow, versao_comfyui=versao_comfyui)


def arquivos(saidas):
    """Os arquivos das saídas de todos os nós (imagens, malhas 3D e o resto que tem filename)."""
    r = []
    for no in saidas.values():
        for lista in no.values():
            if isinstance(lista, list):
                r += [x for x in lista if isinstance(x, dict) and "filename" in x]
    return r


if __name__ == "__main__":
    if sys.argv[1:] == ["estado"]:
        print(json.dumps(Cliente().estado(), ensure_ascii=False))
    else:
        print(__doc__)
