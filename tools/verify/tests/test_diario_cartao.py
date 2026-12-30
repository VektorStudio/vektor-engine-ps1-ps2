"""O leitor do diário de testes (tools/diario_cartao.py) com um cartão montado aqui, byte a byte como o diario.c grava.
O caminho de verdade (o jogo grava, o emulador salva o .mcd, o leitor lê) é o DIARIOTEST do gate emulator."""
import struct
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
import diario_cartao as dc  # noqa: E402


def _diario(eventos, linhas=(), pior=300, orcamento=526, pilha=9000):
    salas = bytearray(16 * 12)
    struct.pack_into("<HHIHH", salas, 3 * 12, 2, pior, 500, 1, len(eventos))
    ev = bytearray(128 * 16)
    for k, (t, sala, a, b) in enumerate(eventos):
        struct.pack_into("<BBHIii", ev, (k % 128) * 16, t, sala, 1, 10 * k, a, b)
    lin = bytearray(44 * 80)
    for i, l in enumerate(linhas):
        lin[i * 80:i * 80 + len(l)] = l.encode("latin-1")
    corpo = bytes(salas) + bytes(ev) + bytes(lin)
    cab = [dc.MAGIC, 1, 1, 3, 500, pior, 3, pilha, orcamento, len(eventos), len(linhas), 0]
    dados = struct.pack(dc.CAB_FMT, *cab) + corpo
    x = 0
    for k, w in enumerate(struct.unpack(f"<{len(dados) // 4}I", dados)):
        if k != 8:
            x ^= w
    cab[-1] = x ^ 0x5A5A5A5A
    return struct.pack(dc.CAB_FMT, *cab) + corpo


def _cartao(arquivos):
    c = bytearray(dc.CARTAO)
    c[0:2] = b"MC"
    for bloco, (nome, dados) in enumerate(arquivos, start=1):
        q = bytearray(128)
        q[0] = 0x51
        q[0x0A:0x0A + len(nome)] = nome.encode("ascii")
        c[bloco * 128:(bloco + 1) * 128] = q
        base = bloco * dc.BLOCO
        c[base:base + 2] = b"SC"
        c[base + dc.CAB_SC:base + dc.CAB_SC + len(dados)] = dados
    return bytes(c)


class DiarioCartao(unittest.TestCase):
    def test_le_e_aponta_os_problemas(self):
        d = _diario([(1, 0, 1, 0), (2, 3, 600, 526), (3, 3, 5000, 0), (7, 3, 0, 0)],
                    ["PS1ENGINE:XTEST FAIL algo"], pior=600)
        cartao = _cartao([("BASLUS-00000HOLLOW", b"save"), ("BASLUS-00000DIARIO", d)])
        di = dc.ler(cartao)
        self.assertEqual([e["tipo"] for e in di["eventos"]], [1, 2, 3, 7])
        texto = "\n".join(dc.relatorio(di, {3: "porão"}))
        self.assertIn("lentidão", texto)
        self.assertIn("atravessou uma parede", texto)
        self.assertIn("XTEST FAIL algo", texto)
        self.assertIn("sala 3 (porão)", texto)

    def test_sessao_limpa_nao_acusa_nada(self):
        di = dc.ler(_cartao([("BASLUS-00000DIARIO", _diario([(1, 0, 1, 0)]))]))
        self.assertIn("FORA DO NORMAL: nada", dc.relatorio(di, {}))

    def test_checksum_errado(self):
        d = bytearray(_diario([(1, 0, 1, 0)]))
        d[40] ^= 1
        with self.assertRaises(ValueError):
            dc.ler(_cartao([("BASLUS-00000DIARIO", bytes(d))]))

    def test_anel_com_mais_de_128_eventos(self):
        eventos = [(1, 0, i, 0) for i in range(130)]
        di = dc.ler(_cartao([("BASLUS-00000DIARIO", _diario(eventos))]))
        self.assertEqual(len(di["eventos"]), 128)
        self.assertEqual(di["eventos"][0]["a"], 2)   # os 2 primeiros foram sobrescritos
        self.assertEqual(di["eventos"][-1]["a"], 129)

    def test_sem_diario_e_dexdrive(self):
        cartao = _cartao([("BASLUS-00000HOLLOW", b"save")])
        self.assertIsNone(dc.ler(cartao))
        gme = b"123-456-STD" + bytes(3904 - 11) + cartao
        self.assertEqual(dc.imagem_crua(gme), cartao)
        with self.assertRaises(ValueError):
            dc.imagem_crua(b"x" * 1000)


if __name__ == "__main__":
    unittest.main()
