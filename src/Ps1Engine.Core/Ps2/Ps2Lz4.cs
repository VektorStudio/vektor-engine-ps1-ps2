namespace Ps1Engine.Core.Ps2;

/// <summary>
/// O formato de bloco do LZ4 (a especificação pública "LZ4 Block Format"), com código próprio: o <c>PACOTE.BIN</c>
/// versão 2 guarda cada entrada comprimida assim, e o jogo descomprime no EE (<c>lz4.c</c>). Cada sequência é um token
/// (os 4 bits altos: quantos literais; os baixos: o tamanho da cópia menos 4; 15 = continua em bytes de 255), os
/// literais, o deslocamento da cópia (2 bytes, até 65535 para trás) e o resto do tamanho. Regras do formato: os últimos
/// 5 bytes são sempre literais e a última cópia começa pelo menos 12 bytes antes do fim. O compressor é o guloso simples
/// (uma tabela de 4096 posições pelos 4 bytes seguintes): comprime menos que o LZ4 oficial, mas o resultado é LZ4 válido.
/// </summary>
public static class Ps2Lz4
{
    private const int MinCopia = 4, UltimosLiterais = 5, FimCopia = 12, Bits = 12;

    /// <summary>Comprime <paramref name="src"/> num bloco LZ4.</summary>
    public static byte[] Comprimir(ReadOnlySpan<byte> src)
    {
        var o = new List<byte>(src.Length / 2 + 16);
        int n = src.Length, ancora = 0, i = 0;
        var tabela = new int[1 << Bits];
        Array.Fill(tabela, -1);
        int limite = n - FimCopia;
        while (i < limite)
        {
            uint quatro = (uint)(src[i] | src[i + 1] << 8 | src[i + 2] << 16 | src[i + 3] << 24);
            int h = (int)((quatro * 2654435761u) >> (32 - Bits));
            int r = tabela[h];
            tabela[h] = i;
            if (r < 0 || i - r > 65535 || src[r] != src[i] || src[r + 1] != src[i + 1] || src[r + 2] != src[i + 2] || src[r + 3] != src[i + 3])
            {
                i++;
                continue;
            }
            int tam = MinCopia;
            while (i + tam < n - UltimosLiterais && src[r + tam] == src[i + tam]) tam++;
            Sequencia(o, src[ancora..i], i - r, tam);
            i += tam;
            ancora = i;
        }
        // o fim: só literais
        int lit = n - ancora;
        Token(o, lit, 0, semCopia: true);
        foreach (byte b in src[ancora..]) o.Add(b);
        return [.. o];
    }

    private static void Token(List<byte> o, int lit, int copia, bool semCopia)
    {
        int c = semCopia ? 0 : copia - MinCopia;
        o.Add((byte)((Math.Min(lit, 15) << 4) | Math.Min(c, 15)));
        if (lit >= 15)
        {
            int r = lit - 15;
            for (; r >= 255; r -= 255) o.Add(255);
            o.Add((byte)r);
        }
    }

    private static void Sequencia(List<byte> o, ReadOnlySpan<byte> literais, int desloc, int copia)
    {
        Token(o, literais.Length, copia, semCopia: false);
        foreach (byte b in literais) o.Add(b);
        o.Add((byte)desloc);
        o.Add((byte)(desloc >> 8));
        int c = copia - MinCopia;
        if (c >= 15)
        {
            int r = c - 15;
            for (; r >= 255; r -= 255) o.Add(255);
            o.Add((byte)r);
        }
    }

    /// <summary>Descomprime um bloco LZ4 para exatamente <paramref name="tamanho"/> bytes (erro se o bloco estiver
    /// quebrado ou der outro tamanho).</summary>
    public static byte[] Descomprimir(ReadOnlySpan<byte> src, int tamanho)
    {
        var o = new byte[tamanho];
        int i = 0, j = 0;
        while (i < src.Length)
        {
            int token = src[i++];
            int lit = token >> 4;
            if (lit == 15)
            {
                int b;
                do
                {
                    if (i >= src.Length) throw new InvalidDataException("LZ4: o tamanho dos literais passa do fim.");
                    b = src[i++];
                    lit += b;
                } while (b == 255);
            }
            if (i + lit > src.Length || j + lit > tamanho) throw new InvalidDataException("LZ4: os literais passam do fim.");
            src.Slice(i, lit).CopyTo(o.AsSpan(j));
            i += lit;
            j += lit;
            if (i >= src.Length) break; // a última sequência não tem cópia
            if (i + 2 > src.Length) throw new InvalidDataException("LZ4: falta o deslocamento.");
            int desloc = src[i] | src[i + 1] << 8;
            i += 2;
            int copia = token & 15;
            if (copia == 15)
            {
                int b;
                do
                {
                    if (i >= src.Length) throw new InvalidDataException("LZ4: o tamanho da cópia passa do fim.");
                    b = src[i++];
                    copia += b;
                } while (b == 255);
            }
            copia += MinCopia;
            if (desloc == 0 || desloc > j || j + copia > tamanho) throw new InvalidDataException("LZ4: cópia fora do bloco.");
            for (int k = 0; k < copia; k++, j++) o[j] = o[j - desloc]; // byte a byte: a cópia pode cobrir a si mesma
        }
        if (j != tamanho) throw new InvalidDataException($"LZ4: deu {j} bytes, eram {tamanho}.");
        return o;
    }
}
