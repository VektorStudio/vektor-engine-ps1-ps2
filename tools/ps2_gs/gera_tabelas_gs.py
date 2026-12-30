"""Lê sonda_gs.bin (6 passadas de 8 KB, ver sonda_gs/src/main.c), confere que são permutações e gera Ps2GsTabelas.cs."""
import sys, base64, struct
d = open(sys.argv[1], "rb").read()
assert len(d) == 6 * 8192
p = [d[i * 8192:(i + 1) * 8192] for i in range(6)]
# T8: cada byte da página lida em 32 bits (posição b = pixel * 4 + byte) guarda o índice do texel T8 (2 passadas)
t8 = [p[0][b] | (p[1][b] << 8) for b in range(8192)]
assert sorted(t8) == list(range(8192)), "T8 não é permutação"
inv8 = [0] * 8192
for b, i in enumerate(t8):
    inv8[i] = b
# T4: cada meio byte (posição n = byte * 2 + (0 = baixo, 1 = alto)) guarda o índice do texel T4 (4 passadas)
t4 = []
for n in range(16384):
    b, alto = n >> 1, n & 1
    v = 0
    for k in range(4):
        v |= ((p[2 + k][b] >> (4 * alto)) & 0xF) << (4 * k)
    t4.append(v)
assert sorted(t4) == list(range(16384)), "T4 não é permutação"
inv4 = [0] * 16384
for n, i in enumerate(t4):
    inv4[i] = n
b8 = base64.b64encode(struct.pack("<8192H", *inv8)).decode()
b4 = base64.b64encode(struct.pack("<16384H", *inv4)).decode()
def linhas(s, n=150):
    return "\n".join('        "' + s[i:i + n] + '" +' for i in range(0, len(s), n)).rstrip(" +") + ");"
cs = f'''namespace Ps1Engine.Core.Ps2;

/// <summary>
/// O arranjo da memória do GS numa página (8 KB), medido no próprio GS emulado: o programa de sonda escreve uma página em
/// PSMT8 (128x64) e uma em PSMT4 (128x128) com o índice de cada texel e lê a mesma memória de volta em PSMCT32 (64x32).
/// O PCSX2 2.8.2 e o Play! 0.72 deram exatamente as mesmas tabelas (duas implementações independentes do GS). Cada
/// tabela é uma permutação: <see cref="T8"/>[índice do texel T8 na página (v * 128 + u)] = a posição do byte na página
/// lida em 32 bits (pixel * 4 + byte, pixel = y * 64 + x); <see cref="T4"/>[índice do texel T4 (v * 128 + u)] = a
/// posição do meio byte (byte * 2 + 0 para o meio baixo, 1 para o alto). Gerado por tools/ps2_gs/gera_tabelas_gs.py
/// a partir de tools/ps2_gs/sonda_gs.bin; não edite.
/// </summary>
public static class Ps2GsTabelas
{{
    public static readonly ushort[] T8 = Ler(
{linhas(b8)}

    public static readonly ushort[] T4 = Ler(
{linhas(b4)}

    private static ushort[] Ler(string b64)
    {{
        byte[] b = Convert.FromBase64String(b64);
        var r = new ushort[b.Length / 2];
        for (int i = 0; i < r.Length; i++) r[i] = (ushort)(b[2 * i] | (b[2 * i + 1] << 8));
        return r;
    }}
}}
'''
open(sys.argv[2], "w", encoding="utf-8", newline="\n").write(cs)
print("ok: T8 e T4 são permutações; exemplos T8[0..7] =", inv8[:8], "T4[0..7] =", inv4[:8])
