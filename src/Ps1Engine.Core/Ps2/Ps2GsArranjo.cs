namespace Ps1Engine.Core.Ps2;

/// <summary>
/// Arruma uma textura de 8 ou 4 bits como ela fica na memória do GS, lida em PSMCT32 (o "swizzle"): o jogo manda a
/// imagem pronta como um retângulo de 32 bits (transferências maiores e sem a conversão do GS para 8 ou 4 bits) e a lê
/// de volta como PSMT8 ou PSMT4. É o inverso exato do que o <see cref="RwTxdPs2"/> desfaz nos <c>.txd</c> de PS2, pelas
/// mesmas tabelas medidas no GS (<see cref="Ps2GsTabelas"/>). Só páginas inteiras: 8 bits com a largura múltipla de 128
/// e a altura de 64 (vira w/2 x h/2 em 32 bits); 4 bits com os dois lados múltiplos de 128 (vira w/2 x h/4).
/// </summary>
public static class Ps2GsArranjo
{
    /// <summary>1 se a textura (lado x lado, 4 ou 8 bits) ocupa páginas inteiras e pode ir arrumada.</summary>
    public static bool Cabe(int lado, int bits) => lado % 128 == 0 && (bits == 8 ? lado % 64 == 0 : lado % 128 == 0);

    /// <summary>Os índices de 8 bits (um por texel, linha a linha) arrumados: (w/2) x (h/2) pixels de 32 bits.</summary>
    public static byte[] Arrumar8(ReadOnlySpan<byte> idx, int w, int h)
    {
        if (w % 128 != 0 || h % 64 != 0 || idx.Length < w * h) throw new ArgumentException($"8 bits: {w}x{h} não é de páginas inteiras (128x64).");
        int rrw = w / 2, ppl = w / 128;
        var t = new byte[w * h];
        for (int v = 0; v < h; v++)
        {
            for (int u = 0; u < w; u++)
            {
                int p = (v / 64) * ppl + u / 128;
                int pos = Ps2GsTabelas.T8[(v % 64) * 128 + u % 128];
                int px = (p % ppl) * 64 + (pos >> 2) % 64, py = (p / ppl) * 32 + (pos >> 2) / 64;
                t[(py * rrw + px) * 4 + (pos & 3)] = idx[v * w + u];
            }
        }
        return t;
    }

    /// <summary>Os índices de 4 bits (um por texel, 0..15, linha a linha) arrumados: (w/2) x (h/4) pixels de 32 bits.</summary>
    public static byte[] Arrumar4(ReadOnlySpan<byte> idx, int w, int h)
    {
        if (w % 128 != 0 || h % 128 != 0 || idx.Length < w * h) throw new ArgumentException($"4 bits: {w}x{h} não é de páginas inteiras (128x128).");
        int rrw = w / 2, ppl = w / 128;
        var t = new byte[w * h / 2];
        for (int v = 0; v < h; v++)
        {
            for (int u = 0; u < w; u++)
            {
                int p = (v / 128) * ppl + u / 128;
                int pos = Ps2GsTabelas.T4[(v % 128) * 128 + u % 128];
                int b = pos >> 1, px = (p % ppl) * 64 + (b >> 2) % 64, py = (p / ppl) * 32 + (b >> 2) / 64;
                t[(py * rrw + px) * 4 + (b & 3)] |= (byte)((idx[v * w + u] & 15) << (4 * (pos & 1)));
            }
        }
        return t;
    }
}
