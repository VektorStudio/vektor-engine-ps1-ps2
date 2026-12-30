"""AG3: o cliente único do ComfyUI (tools/asset3d/comfy_cliente.py) com um servidor falso: a conferência antes de
enviar, o /upload/image, o /prompt, o /history, o erro do nó e o registro."""
import json
import os
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "asset3d"))
import comfy_cliente as cc  # noqa: E402


class Falso:
    """Um ComfyUI de mentira: guarda os pedidos e responde o que o teste mandar."""

    def __init__(self, ram=30e9, vram=12e9, fila=0, historico=None):
        self.pedidos, self.ram, self.vram, self.fila = [], ram, vram, fila
        self.historico = historico or {"status": {"status_str": "success", "messages": []},
                                       "outputs": {"9": {"images": [{"filename": "a_00001_.png", "subfolder": "psx", "type": "output"}]}}}

    def __call__(self, metodo, caminho, corpo, tipo, timeout):
        self.pedidos.append((metodo, caminho, corpo, tipo))
        if caminho == "/system_stats":
            return json.dumps({"system": {"ram_free": self.ram, "comfyui_version": "0.43.0"},
                               "devices": [{"name": "placa", "vram_free": self.vram}]}).encode()
        if caminho == "/queue":
            return json.dumps({"queue_running": [1] * self.fila, "queue_pending": []}).encode()
        if caminho == "/free":
            return b""
        if caminho == "/prompt":
            return b'{"prompt_id": "p1"}'
        if caminho == "/history/p1":
            return json.dumps({"p1": self.historico}).encode()
        if caminho == "/upload/image":
            return b'{"name": "ref.png", "subfolder": "psx", "type": "input"}'
        if caminho.startswith("/view?"):
            return b"PNG"
        raise AssertionError(caminho)


GRAFO = {"1": {"class_type": "EmptyImage", "inputs": {}}, "9": {"class_type": "SaveImage", "inputs": {}}}


class ClienteTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp()
        self.reg = os.path.join(self.dir, "registro.jsonl")

    def cliente(self, falso):
        return cc.Cliente(url="http://x", comfy=self.dir, registro=self.reg, http=falso, dormir=lambda s: None)

    def test_roda_e_registra(self):
        f = Falso()
        c = self.cliente(f)
        r = c.rodar(GRAFO, nome="t")
        self.assertEqual(r["status"], "success")
        self.assertEqual([a["filename"] for a in r["arquivos"]], ["a_00001_.png"])
        self.assertEqual(c.baixar(r["arquivos"][0]), b"PNG")
        linha = json.loads(Path(self.reg).read_text(encoding="utf-8").splitlines()[-1])
        self.assertEqual((linha["nome"], linha["status"], linha["nos"]), ("t", "success", ["EmptyImage", "SaveImage"]))
        caminhos = [p[1] for p in f.pedidos]
        self.assertLess(caminhos.index("/queue"), caminhos.index("/prompt"))  # conferido antes de enviar

    def test_recusa_fila_ocupada_e_pouca_ram_sem_enviar(self):
        for f, msg in ((Falso(fila=1), "fila"), (Falso(ram=5e9), "RAM")):
            with self.assertRaises(cc.Recusado) as e:
                self.cliente(f).rodar(GRAFO, ram_min_gb=18)
            self.assertIn(msg, str(e.exception))
            self.assertNotIn("/prompt", [p[1] for p in f.pedidos])

    def test_erro_do_no_vira_falhou_e_vai_ao_registro(self):
        h = {"status": {"status_str": "error", "messages": [["execution_error", {"node_type": "KSampler", "exception_message": "sem memória"}]]},
             "outputs": {}}
        with self.assertRaises(cc.Falhou) as e:
            self.cliente(Falso(historico=h)).rodar(GRAFO)
        self.assertIn("KSampler: sem memória", str(e.exception))
        self.assertIn("KSampler: sem memória", Path(self.reg).read_text(encoding="utf-8"))

    def test_upload_multipart(self):
        img = os.path.join(self.dir, "ref.png")
        Path(img).write_bytes(b"\x89PNG")
        f = Falso()
        self.assertEqual(self.cliente(f).enviar_imagem(img), "psx/ref.png")
        metodo, _, corpo, tipo = f.pedidos[-1]
        self.assertTrue(tipo.startswith("multipart/form-data; boundary="))
        self.assertIn(b'filename="ref.png"', corpo)
        self.assertIn(b"\x89PNG", corpo)


class LimitesTests(unittest.TestCase):
    """AG7: o teto por jogo e o cache do mesmo pedido."""

    def setUp(self):
        self.dir = tempfile.mkdtemp()
        self.proj = os.path.join(self.dir, "jogo")
        os.makedirs(os.path.join(self.dir, "output", "psx"))
        os.makedirs(self.proj)

    def cliente(self, falso):
        return cc.Cliente(url="http://x", comfy=self.dir, registro=os.path.join(self.dir, "r.jsonl"), http=falso,
                          dormir=lambda s: None, projeto=self.proj)

    def test_o_mesmo_pedido_volta_do_cache(self):
        Path(self.dir, "output", "psx", "a_00001_.png").write_bytes(b"x")
        f = Falso()
        self.assertFalse(self.cliente(f).rodar(GRAFO).get("cache"))
        f2 = Falso()
        r = self.cliente(f2).rodar(GRAFO)
        self.assertTrue(r["cache"])
        self.assertNotIn("/prompt", [p[1] for p in f2.pedidos])
        # a saída apagada: gera de novo
        os.remove(os.path.join(self.dir, "output", "psx", "a_00001_.png"))
        self.assertFalse(self.cliente(Falso()).rodar(GRAFO).get("cache"))

    def test_teto_de_geracoes_e_de_tentativas(self):
        Path(self.proj, "LIMITES_IA.json").write_text('{"geracoes": 2, "tentativas": 1}', encoding="utf-8")
        h = {"status": {"status_str": "error", "messages": [["execution_error", {"node_type": "X", "exception_message": "y"}]]}, "outputs": {}}
        with self.assertRaises(cc.Falhou):
            self.cliente(Falso(historico=h)).rodar(GRAFO)
        with self.assertRaises(cc.Recusado) as e:  # o mesmo pedido já gastou a 1 tentativa
            self.cliente(Falso()).rodar(GRAFO)
        self.assertIn("tentativas", str(e.exception))
        outro = {"1": {"class_type": "EmptyImage", "inputs": {"width": 2}}}
        self.cliente(Falso()).rodar(outro)
        with self.assertRaises(cc.Recusado) as e:  # 2 gerações gastas
            self.cliente(Falso()).rodar({"1": {"class_type": "EmptyImage", "inputs": {"width": 3}}})
        self.assertIn("2 gerações", str(e.exception))

    def test_teto_de_disco(self):
        Path(self.proj, "LIMITES_IA.json").write_text('{"disco_mb": 1}', encoding="utf-8")
        os.makedirs(os.path.join(self.proj, "assets", "ia"))
        Path(self.proj, "assets", "ia", "grande.bin").write_bytes(bytes(1_000_001))
        with self.assertRaises(cc.Recusado) as e:
            self.cliente(Falso()).rodar(GRAFO)
        self.assertIn("MB em assets/ia", str(e.exception))


if __name__ == "__main__":
    unittest.main()
