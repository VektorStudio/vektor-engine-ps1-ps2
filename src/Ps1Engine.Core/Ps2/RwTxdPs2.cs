using System.Buffers.Binary;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um nível de mipmap de uma textura nativa de PS2, em RGBA de 8 bits por canal.</summary>
public sealed record RwNivelPs2(int Largura, int Altura, byte[] Rgba);

/// <summary>
/// Uma textura nativa de PS2 lida por inteiro: os níveis de mipmap, o arranjo dos texels (as flags do librw: 1 = com os
/// cabeçalhos de transferência, 2 = 8 bits arrumados, 4 = 4 bits arrumados), os registradores gravados e se eles batem
/// com a conta do GS refeita aqui (<see cref="Conferido"/>; os arquivos do librw batem sempre, os de alguns jogos não).
/// </summary>
public sealed record RwTexturaPs2(string Nome, int Profundidade, int FormatoRaster, int Flags, List<RwNivelPs2> Niveis,
    bool Conferido, string Diferencas);

/// <summary>
/// A textura nativa de PS2 do <c>.txd</c> RenderWare (plataforma "PS2\0"), com código próprio. O arranjo segue o
/// <c>ps2raster.cpp</c> do librw (MIT, github.com/aap/librw), portado para C# (DT-106):
/// <list type="bullet">
/// <item>o struct 0x01 com a plataforma e o filtro; o nome e a máscara em blocos 0x02; um struct com o struct de 64 bytes
/// do raster (largura, altura, profundidade, formato, a versão do arranjo, os registradores TEX0, TEX1, MIPTBP1/2 do GS e
/// os tamanhos) e o struct dos dados;</item>
/// <item>versão 2 ("new style"): cada nível de mipmap vem com 80 bytes do pacote GIF da transferência e os texels com a
/// largura mínima da transferência (<see cref="LarguraMinima"/>, o <c>transferMinSize</c>); a paleta vem depois, com os
/// 80 bytes dela. Versões 0 e 1 (grandes demais para um pacote, ou dos arquivos antigos): os texels e a paleta sem
/// cabeçalho; a versão 1 tem os 8 bits arrumados;</item>
/// <item>os texels de 8 e de 4 bits podem vir arrumados para serem enviados como 32 ou 16 bits (<see cref="Desarrumar"/>,
/// o <c>unswizzleRaster</c>); a paleta de 256 cores vem na ordem CSM1 do GS (os blocos 8..15 e 16..23 trocados); o alfa
/// do PS2 vai de 0 a 128;</item>
/// <item>os registradores e os tamanhos são refeitos pela conta do librw (<see cref="CalcularOffsets"/>, o
/// <c>calcOffsets</c>, e o <c>rasterCreateTexture</c>) e comparados com os do arquivo.</item>
/// </list>
/// Conferido contra .txd gravados e relidos pelo próprio librw (tools/ps2_gs/rw_nativo/gera_txd_ps2.cpp), nos testes do
/// gate ps2. Não lido: as texturas de 24 bits (o librw também não grava) e os mipmaps das versões 0 e 1 (só o nível 0).
/// </summary>
public static class RwTxdPs2
{
    private static uint U32(byte[] d, int o) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(o));
    private static int I32(byte[] d, int o) => BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o));
    private static ulong U64(byte[] d, int o) => BinaryPrimitives.ReadUInt64LittleEndian(d.AsSpan(o));

    // os modos de pixel do GS (PSM)
    public const int PSMCT32 = 0x0, PSMCT24 = 0x1, PSMCT16 = 0x2, PSMCT16S = 0xA, PSMT8 = 0x13, PSMT4 = 0x14, PSMT8H = 0x1B,
        PSMT4HL = 0x24, PSMT4HH = 0x2C, PSMZ32 = 0x30, PSMZ24 = 0x31, PSMZ16 = 0x32, PSMZ16S = 0x3A;
    // as flags do raster de PS2 no librw
    public const int NovoEstilo = 0x1, Arrumado8 = 0x2, Arrumado4 = 0x4;
    // o formato do raster (os bits de cor, de paleta e de mipmap)
    private const int C1555 = 0x100, C8888 = 0x500, C888 = 0x600, Pal8 = 0x2000, Pal4 = 0x4000, Mipmap = 0x8000;
    private const int MaxNiveis = 7;

    /// <summary>Lê a textura nativa de PS2 (o bloco 0x15 de ini a fim): o nível 0.</summary>
    public static RwTextura Ler(byte[] d, int ini, int fim)
    {
        RwTexturaPs2 t = LerTudo(d, ini, fim);
        return new RwTextura(t.Nome, t.Niveis[0].Largura, t.Niveis[0].Altura, t.Niveis[0].Rgba);
    }

    /// <summary>Lê a textura nativa de PS2 com todos os níveis e a conferência dos registradores.</summary>
    public static RwTexturaPs2 LerTudo(byte[] d, int ini, int fim)
    {
        // os filhos: struct (plataforma), string (nome), string (máscara), struct (raster + dados), extensão
        var filhos = new List<(uint Tipo, int Corpo, int Tam, uint Versao)>();
        for (int o = ini; o + 12 <= fim;)
        {
            uint tipo = U32(d, o);
            int tam = I32(d, o + 4);
            if (tam < 0 || o + 12 + tam > fim) throw new InvalidDataException($"Bloco 0x{tipo:X} da textura de PS2 passa do fim.");
            filhos.Add((tipo, o + 12, tam, U32(d, o + 8)));
            o += 12 + tam;
        }
        if (filhos.Count < 4 || filhos[0].Tipo != 1 || filhos[1].Tipo != 2 || filhos[3].Tipo != 1)
            throw new InvalidDataException("A textura de PS2 não tem a estrutura esperada (struct, nome, máscara, struct).");
        string nome = Encoding.ASCII.GetString(d, filhos[1].Corpo, filhos[1].Tam).Split('\0')[0];
        var (_, s, stam, _) = filhos[3];
        // dentro: o struct de 64 bytes (o raster) e o struct dos dados
        if (stam < 24 + 64 || U32(d, s) != 1 || I32(d, s + 4) != 64)
            throw new InvalidDataException($"A textura '{nome}' de PS2 não tem o struct de 64 bytes do raster.");
        uint versaoRw = RwDff.VersaoDe(U32(d, s + 8));
        int r = s + 12;
        int w = I32(d, r), h = I32(d, r + 4), prof = I32(d, r + 8);
        int formato = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(r + 12));
        int versao = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(r + 14));
        var arq = new Registradores(U64(d, r + 16), U32(d, r + 24), U32(d, r + 28) & 0xFF, U64(d, r + 32), U64(d, r + 40),
            U32(d, r + 48), U32(d, r + 52), U32(d, r + 56));
        int tamTexels = (int)arq.PixelSize, tamPaleta = (int)arq.PaletteSize;
        int dados = r + 64;
        if (U32(d, dados) != 1) throw new InvalidDataException($"A textura '{nome}' de PS2 não tem o struct dos dados.");
        int dIni = dados + 12, dTam = I32(d, dados + 4), dFim = dIni + dTam;
        if (dTam < 0 || dFim > s + stam) throw new InvalidDataException($"Os dados da textura '{nome}' de PS2 passam do bloco.");
        if (w <= 0 || h <= 0 || w > 1024 || h > 1024)
            throw new InvalidDataException($"A textura '{nome}' de PS2 tem tamanho {w}x{h}.");
        if (prof is not (4 or 8 or 16 or 32))
            throw new InvalidDataException($"A textura '{nome}' de PS2 tem {prof} bits por pixel (formato 0x{formato:X}): só 4, 8, 16 e 32 são lidos.");

        // a conta do librw: os registradores e as flags que o raster teria (o rasterCreateTexture)
        Registradores conta = Calcular(w, h, prof, formato, versao < 2, versaoRw, out int flags);
        // as versões antigas: a 1 tem os 8 bits arrumados, a 0 nada arrumado
        if (versao < 2) flags = versao == 1 && prof == 8 ? Arrumado8 : 0;
        string dif = conta.Diferencas(arq);

        int psm = (formato & Pal8) != 0 ? PSMT8 : (formato & Pal4) != 0 ? PSMT4 : prof == 16 ? PSMCT16S : PSMCT32;
        var (minW, minH) = LarguraMinima(psm, flags);
        int nNiveis = (formato & Mipmap) != 0 ? (int)(arq.Tex1Low >> 2) + 1 : 1;
        if (nNiveis > MaxNiveis) throw new InvalidDataException($"A textura '{nome}' de PS2 diz ter {nNiveis} níveis de mipmap.");
        if ((flags & NovoEstilo) == 0) nNiveis = 1; // os mipmaps das versões antigas não são lidos (sem referência)
        if (tamTexels < 0 || tamPaleta < 0 || (long)tamTexels + tamPaleta > dTam)
            throw new InvalidDataException($"Os texels e a paleta da textura '{nome}' de PS2 passam do bloco dos dados.");

        // a paleta (antes dos texels, porque eles precisam dela)
        byte[]? pal = null;
        if (prof <= 8)
        {
            int cores = prof == 4 ? 16 : 256, bpc = (formato & 0xF00) == C1555 ? 2 : 4;
            int po = dIni + tamTexels + ((flags & NovoEstilo) != 0 ? 0x50 : 0);
            if (tamPaleta <= 0 || po + cores * bpc > dFim) throw new InvalidDataException($"A textura '{nome}' de PS2 não tem a paleta de {cores} cores.");
            pal = new byte[cores * 4];
            for (int i = 0; i < cores; i++)
            {
                int k = i;
                // a ordem CSM1 (só nas de 256 cores): o convertCSM1_32 do librw (o convertCSM1_16 faz a mesma troca)
                if (cores == 256 && (i & 0x18) is 0x08 or 0x10) k = i ^ 0x18;
                if (bpc == 4)
                {
                    pal[4 * i] = d[po + 4 * k];
                    pal[4 * i + 1] = d[po + 4 * k + 1];
                    pal[4 * i + 2] = d[po + 4 * k + 2];
                    pal[4 * i + 3] = Alfa(d[po + 4 * k + 3]);
                }
                else Cor1555(BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(po + 2 * k)), pal, 4 * i);
            }
        }

        var niveis = new List<RwNivelPs2>();
        int o2 = dIni;
        int lw = w, lh = h;
        for (int n = 0; n < nNiveis; n++)
        {
            int mipw = Math.Max(lw, minW), miph = Math.Max(lh, minH);
            if ((flags & NovoEstilo) != 0) o2 += 0x50; // o pacote GIF da transferência do nível
            int bytes = mipw * miph * prof / 8;
            if (o2 + bytes > dIni + tamTexels) throw new InvalidDataException($"O nível {n} da textura '{nome}' de PS2 passa do fim dos texels.");
            byte[] t = d.AsSpan(o2, bytes).ToArray();
            if (prof <= 8) Desarrumar(t, lw, lh, prof, flags);
            niveis.Add(new RwNivelPs2(lw, lh, ParaRgba(t, lw, lh, mipw, prof, pal)));
            o2 += Alinhar(bytes, 16);
            lw /= 2;
            lh /= 2;
        }
        return new RwTexturaPs2(nome, prof, formato, flags, niveis, dif.Length == 0, dif);
    }

    private static int Alinhar(int x, int a) => (x + a - 1) & ~(a - 1);

    private static byte Alfa(byte a) => (byte)(a * 255 / 128 > 255 ? 255 : a * 255 / 128);

    /// <summary>A cor de 16 bits do GS (PSMCT16S: R nos bits baixos, o alfa no bit 15) em RGBA (5 bits viram 8 repetindo os altos).</summary>
    private static void Cor1555(int v, byte[] o, int i)
    {
        int r = v & 31, g = (v >> 5) & 31, b = (v >> 10) & 31;
        o[i] = (byte)((r << 3) | (r >> 2));
        o[i + 1] = (byte)((g << 3) | (g >> 2));
        o[i + 2] = (byte)((b << 3) | (b >> 2));
        o[i + 3] = (byte)((v & 0x8000) != 0 ? 255 : 0);
    }

    private static byte[] ParaRgba(byte[] t, int w, int h, int linha, int prof, byte[]? pal)
    {
        var o = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = 4 * (y * w + x);
                switch (prof)
                {
                    case 4:
                    {
                        int a = y * linha + x;
                        int c = (t[a >> 1] >> (4 * (a & 1))) & 0xF;
                        Array.Copy(pal!, 4 * c, o, i, 4);
                        break;
                    }
                    case 8:
                        Array.Copy(pal!, 4 * t[y * linha + x], o, i, 4);
                        break;
                    case 16:
                        Cor1555(t[2 * (y * linha + x)] | (t[2 * (y * linha + x) + 1] << 8), o, i);
                        break;
                    default:
                    {
                        int k = 4 * (y * linha + x);
                        o[i] = t[k];
                        o[i + 1] = t[k + 1];
                        o[i + 2] = t[k + 2];
                        o[i + 3] = Alfa(t[k + 3]);
                        break;
                    }
                }
            }
        }
        return o;
    }

    /// <summary>A largura e a altura mínimas de uma transferência (o <c>transferMinSize</c> do librw).</summary>
    public static (int W, int H) LarguraMinima(int psm, int flags)
    {
        int w = psm switch
        {
            PSMCT32 or PSMZ32 => 2,
            PSMCT16 or PSMCT16S or PSMZ16 or PSMZ16S => 4,
            _ => 8,
        };
        int h = 1;
        if ((flags & Arrumado8) != 0 && psm == PSMT8) (w, h) = (16, 4);
        if ((flags & Arrumado4) != 0 && psm == PSMT4) (w, h) = (32, 4);
        return (w, h);
    }

    /// <summary>A posição de um texel de 8 (ou 4) bits arrumado como 32 (ou 16) bits (o <c>swizzle</c> do librw).</summary>
    private static int Posicao(int x, int y, int logw)
    {
        static int X(int v, int n) => (v >> n) & 1;
        x ^= (X(y, 1) ^ X(y, 2)) << 2;
        int nx = (x & 7) | ((x >> 1) & ~7);
        int ny = (y & 1) | ((y >> 1) & ~1);
        int n = X(y, 1) | (X(x, 3) << 1);
        return n | (nx << 2) | (ny << (logw - 1 + 2));
    }

    /// <summary>
    /// Desfaz o arranjo dos texels de 8 ou 4 bits enviados como 32 ou 16 bits (o <c>unswizzleRaster</c> do librw), no
    /// lugar: de 4 em 4 linhas, cada texel vem da posição que o GS daria a ele. A largura é a da transferência.
    /// </summary>
    public static void Desarrumar(byte[] px, int largura, int altura, int prof, int flags)
    {
        bool quatro = prof == 4 && (flags & Arrumado4) != 0, oito = prof == 8 && (flags & Arrumado8) != 0;
        if (!quatro && !oito) return;
        var (minw, minh) = LarguraMinima(prof == 4 ? PSMT4 : PSMT8, flags);
        int w = Math.Max(largura, minw), h = Math.Max(altura, minh);
        int logw = 0;
        for (int i = 1; i < w; i *= 2) logw++;
        int mask = (1 << (logw + 2)) - 1;
        var tmp = new byte[4 * w];
        for (int y = 0; y < h; y += 4)
        {
            if (quatro)
            {
                Array.Copy(px, y << (logw - 1), tmp, 0, 2 * w);
                for (int i = 0; i < 4; i++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int a = ((y + i) << logw) + x;
                        int s = Posicao(x, y + i, logw) & mask;
                        int c = (s & 1) != 0 ? tmp[s >> 1] >> 4 : tmp[s >> 1] & 0xF;
                        px[a >> 1] = (a & 1) != 0 ? (byte)((px[a >> 1] & 0xF) | (c << 4)) : (byte)((px[a >> 1] & 0xF0) | c);
                    }
                }
            }
            else
            {
                Array.Copy(px, y << logw, tmp, 0, 4 * w);
                for (int i = 0; i < 4; i++)
                {
                    for (int x = 0; x < w; x++) px[((y + i) << logw) + x] = tmp[Posicao(x, y + i, logw) & mask];
                }
            }
        }
    }

    /// <summary>Os registradores e os tamanhos do struct de 64 bytes do raster.</summary>
    public sealed record Registradores(ulong Tex0, uint PaletteBase, uint Tex1Low, ulong Miptbp1, ulong Miptbp2, uint PixelSize,
        uint PaletteSize, uint TotalSize)
    {
        /// <summary>O que difere de <paramref name="arq"/> (vazio = igual). Os endereços TBP0 e CBP do TEX0 não contam (o librw
        /// também os ignora: são do lugar onde a textura foi carregada).</summary>
        public string Diferencas(Registradores arq)
        {
            const ulong semEnderecos = ~(0x3FFFUL | (0x3FFFUL << 37));
            var l = new List<string>();
            if ((Tex0 & semEnderecos) != (arq.Tex0 & semEnderecos)) l.Add($"TEX0 {arq.Tex0:X16} (a conta dá {Tex0:X16})");
            if (PaletteBase != arq.PaletteBase) l.Add($"paleta no bloco {arq.PaletteBase} (a conta dá {PaletteBase})");
            if (Tex1Low != arq.Tex1Low) l.Add($"TEX1 {arq.Tex1Low:X} (a conta dá {Tex1Low:X})");
            if (Miptbp1 != arq.Miptbp1) l.Add($"MIPTBP1 {arq.Miptbp1:X16} (a conta dá {Miptbp1:X16})");
            if (Miptbp2 != arq.Miptbp2) l.Add($"MIPTBP2 {arq.Miptbp2:X16} (a conta dá {Miptbp2:X16})");
            if (PixelSize != arq.PixelSize) l.Add($"texels {arq.PixelSize} bytes (a conta dá {PixelSize})");
            if (PaletteSize != arq.PaletteSize) l.Add($"paleta {arq.PaletteSize} bytes (a conta dá {PaletteSize})");
            if (TotalSize != arq.TotalSize) l.Add($"total {arq.TotalSize} palavras (a conta dá {TotalSize})");
            return string.Join("; ", l);
        }
    }

    // a ordem dos blocos dentro de uma página do GS, por modo (as tabelas do ps2raster.cpp do librw)
    private static readonly byte[] BlocosCT32 = [0, 1, 4, 5, 16, 17, 20, 21, 2, 3, 6, 7, 18, 19, 22, 23, 8, 9, 12, 13, 24, 25, 28, 29, 10, 11, 14, 15, 26, 27, 30, 31];
    private static readonly byte[] BlocosCT16 = [0, 2, 8, 10, 1, 3, 9, 11, 4, 6, 12, 14, 5, 7, 13, 15, 16, 18, 24, 26, 17, 19, 25, 27, 20, 22, 28, 30, 21, 23, 29, 31];
    private static readonly byte[] BlocosCT16S = [0, 2, 16, 18, 1, 3, 17, 19, 8, 10, 24, 26, 9, 11, 25, 27, 4, 6, 20, 22, 5, 7, 21, 23, 12, 14, 28, 30, 13, 15, 29, 31];
    private static readonly byte[] BlocosZ32 = [24, 25, 28, 29, 8, 9, 12, 13, 26, 27, 30, 31, 10, 11, 14, 15, 16, 17, 20, 21, 0, 1, 4, 5, 18, 19, 22, 23, 2, 3, 6, 7];
    private static readonly byte[] BlocosZ16 = [24, 26, 16, 18, 25, 27, 17, 19, 28, 30, 20, 22, 29, 31, 21, 23, 8, 10, 0, 2, 9, 11, 1, 3, 12, 14, 4, 6, 13, 15, 5, 7];
    private static readonly byte[] BlocosZ16S = [24, 26, 8, 10, 25, 27, 9, 11, 16, 18, 0, 2, 17, 19, 1, 3, 28, 30, 12, 14, 29, 31, 13, 15, 20, 22, 4, 6, 21, 23, 5, 7];

    private static ulong Bloco(ulong b, int psm)
    {
        byte[]? t = psm switch
        {
            PSMCT32 or PSMCT24 or PSMT8 or PSMT8H or PSMT4HL or PSMT4HH => BlocosCT32,
            PSMT4 or PSMCT16 => BlocosCT16,
            PSMCT16S => BlocosCT16S,
            PSMZ32 or PSMZ24 => BlocosZ32,
            PSMZ16 => BlocosZ16,
            PSMZ16S => BlocosZ16S,
            _ => null,
        };
        return t == null ? b : (b & ~0x1FUL) | t[b & 0x1F];
    }

    /// <summary>
    /// O lugar dos níveis de mipmap e da paleta na memória do GS (o <c>calcOffsets</c> do librw, portado): o endereço do
    /// bloco e a largura do buffer de cada nível, o TRXPOS de cada transferência, o tamanho total (em palavras) e o bloco da
    /// paleta. As contas e os "casos" seguem o original linha a linha.
    /// </summary>
    public static (ulong[] Base, ulong[] Largura, uint[] Trxpos, uint Total, uint Paleta) CalcularOffsets(int largura, int altura, int psm)
    {
        uint pw, ph, bw, bh;
        switch (psm)
        {
            case PSMCT32 or PSMCT24 or PSMT8H or PSMT4HL or PSMT4HH or PSMZ32 or PSMZ24:
                (pw, ph, bw, bh) = (64, 32, 8, 8);
                break;
            case PSMT8:
                (pw, ph, bw, bh) = (128, 64, 16, 16);
                break;
            case PSMT4:
                (pw, ph, bw, bh) = (128, 128, 32, 16);
                break;
            default:
                (pw, ph, bw, bh) = (64, 64, 16, 8);
                break;
        }
        uint wPx = (uint)largura, hPx = (uint)altura;
        uint mindim = Math.Min(wPx, hPx);
        int nlevels;
        for (nlevels = 1; mindim > 8; nlevels++)
        {
            if (nlevels >= MaxNiveis) break;
            mindim /= 2;
        }
        uint Nsize(uint dim, uint pag) => (dim + pag - 1) / pag;
        uint paginaB = pw / bw;
        uint NblkX(uint dim) => Nsize(dim, bw);
        uint NblkY(uint dim) => Nsize(dim, bh);
        uint NpgX(uint dim) => Nsize(dim, pw);
        uint NpgY(uint dim) => Nsize(dim, ph);
        uint RealW(uint v) => Math.Max(v, bw);
        uint RealH(uint v) => Math.Max(v, bh);

        var bBase = new ulong[8];
        var bLarg = new ulong[8];
        var bAltP = new uint[8];
        var bPag = new uint[8];
        var trx = new uint[8];
        var pilhaL = new uint[8];
        var pilhaA = new uint[8];
        var pilhaB = new uint[8];
        bBase[0] = 0;
        bLarg[0] = NpgX(wPx) * pw / 64;
        bAltP[0] = NpgY(hPx);
        bPag[0] = 0;
        uint lastw = wPx, lasth = hPx, sp = 0, xoff = 0, yoff = 0, flag = 0;
        for (int n = 1; n < nlevels; n++)
        {
            uint mipw = lastw / 2, miph = lasth / 2;
            if (lastw >= pw)
            {
                if (lasth >= ph)
                {
                    // caso 0: páginas inteiras
                    bBase[n] = bBase[n - 1] + (lastw / bw) * (lasth / bh);
                    bPag[n] = (uint)bBase[n];
                    bLarg[n] = NpgX(mipw) * pw / 64;
                    bAltP[n] = NpgY(miph);
                    xoff = 0;
                    yoff = 0;
                }
                else
                {
                    // caso 1: na vertical, na página atual
                    bPag[n] = bPag[n - 1];
                    bAltP[n] = bAltP[n - 1];
                    bLarg[n] = bLarg[n - 1];
                    if (RealH(lasth) + yoff < ph)
                    {
                        // caso 2
                        yoff += RealH(lasth);
                        bBase[n] = bBase[n - 1] + paginaB * NblkY(lasth) * (uint)bLarg[n] * 64 / pw;
                    }
                    else
                    {
                        // caso 3
                        xoff += RealW(lastw);
                        bBase[n] = bBase[n - 1] + NblkX(lastw);
                    }
                }
            }
            else if (lasth >= ph)
            {
                // caso 4: na horizontal
                bPag[n] = bPag[n - 1];
                bAltP[n] = bAltP[n - 1];
                bLarg[n] = bLarg[n - 1];
                if (RealW(lastw) + xoff < pw)
                {
                    // caso 5
                    pilhaA[sp] = RealH(lasth);
                    pilhaL[sp] = RealW(lastw);
                    pilhaB[sp] = (uint)bBase[n - 1] + NblkY(lasth) * paginaB;
                    sp++;
                    xoff += RealW(lastw);
                    bBase[n] = bBase[n - 1] + NblkX(lastw);
                }
                else if (sp != 0)
                {
                    // caso 7
                    bBase[n] = pilhaB[sp - 1];
                    if (RealW(mipw) < pilhaL[sp - 1])
                    {
                        pilhaB[sp - 1] += NblkX(mipw);
                        pilhaL[sp - 1] -= RealW(mipw);
                    }
                    else if (RealH(miph) < pilhaA[sp - 1])
                    {
                        pilhaB[sp - 1] += NblkY(miph) * paginaB;
                        pilhaA[sp - 1] -= RealH(miph);
                    }
                    else sp--;
                    flag = 1;
                }
                else
                {
                    // caso 6
                    yoff += RealH(lasth);
                    bBase[n] = bBase[n - 1] + paginaB * NblkY(lasth);
                }
            }
            else
            {
                // caso 11
                bAltP[n] = bAltP[n - 1];
                bPag[n] = bPag[n - 1];
                bLarg[n] = bLarg[n - 1];
                if (RealW(lastw) + xoff < bLarg[n - 1] * 64)
                {
                    // caso 12
                    pilhaL[sp] = RealW(lastw);
                    pilhaA[sp] = RealH(lasth);
                    pilhaB[sp] = (uint)bBase[n - 1] + paginaB * NblkY(lasth);
                    sp++;
                    xoff += RealW(lastw);
                    bBase[n] = bBase[n - 1] + NblkX(lastw);
                }
                else if (RealH(lasth) + yoff < ph * bAltP[n] && flag == 0)
                {
                    // caso 13
                    bBase[n] = bBase[n - 1] + paginaB * NblkY(lasth);
                    yoff += lasth;
                    flag = (uint)n;
                }
                else
                {
                    // caso 14
                    bBase[n] = pilhaB[sp - 1];
                    if (RealW(mipw) < pilhaL[sp - 1])
                    {
                        pilhaB[sp - 1] += NblkX(mipw);
                        pilhaL[sp - 1] -= RealW(mipw);
                    }
                    else if (RealH(miph) < pilhaA[sp - 1])
                    {
                        pilhaB[sp - 1] += paginaB * NblkY(miph);
                        pilhaA[sp - 1] -= RealH(miph);
                    }
                    else sp--;
                }
            }
            lastw = mipw;
            lasth = miph;
        }

        // a paleta
        ulong palB = 0;
        ulong bufw = bLarg[nlevels - 1] * 64, bufh = (ulong)bAltP[nlevels - 1] * ph;
        if (bufw != lastw || bufh != lasth)
        {
            if (psm == PSMT8) palB = bPag[nlevels - 1] + ((bufw / pw * bAltP[nlevels - 1]) << 5) - (bufh / pw) * paginaB - 2;
            else if (psm == PSMT4) palB = bPag[nlevels - 1] + ((bufw / pw * bAltP[nlevels - 1]) << 5) - 1;
        }
        else if (psm is PSMT8 or PSMT4) palB = bPag[nlevels - 1] + bufw / bw * (bufh / bh);

        ulong Paginas(ulong b, ulong larguraW)
        {
            // com mais de uma página na largura, as linhas de blocos trocam de lugar com as páginas
            if (larguraW * 64 / pw <= 1) return b;
            ulong passo = larguraW * 64 * 32 / pw, largB = larguraW * 64 / bw;
            return (b & ~(passo - paginaB)) | ((b & (largB - paginaB)) * (passo / largB)) | ((b & (passo - largB)) / (largB / paginaB));
        }
        ulong bufwW = bLarg[0];
        ulong bufpag = bPag[0];
        for (int n = 0; n < nlevels; n++)
        {
            ulong pixeloff = (bBase[n] - bufpag) * bw;
            ulong y0 = pixeloff / (bufwW * 64) * bh, x0 = pixeloff % (bufwW * 64);
            if (bLarg[n] == bufwW && y0 < 0x800) trx[n] = (uint)((y0 << 16) | x0);
            else
            {
                bufwW = bLarg[n];
                bufpag = bPag[n];
                trx[n] = 0;
            }
            bBase[n] = Bloco(Paginas(bBase[n], bufwW), psm);
        }
        palB = Bloco(Paginas(palB, bufwW), psm);
        uint total = (uint)(bPag[nlevels - 1] + bLarg[nlevels - 1] * 64 / bw * ph * bAltP[nlevels - 1] / bh) * 64;
        return (bBase[..nlevels], bLarg[..nlevels], trx[..nlevels], total, (uint)palB);
    }

    /// <summary>
    /// Os registradores e os tamanhos que o librw daria a uma textura (o <c>rasterCreateTexture</c> do ps2raster.cpp, a
    /// parte das contas): o TEX0, o TEX1 (o número de níveis), os MIPTBP, os tamanhos dos texels, da paleta e o total, e
    /// as flags do arranjo.
    /// </summary>
    public static Registradores Calcular(int largura, int altura, int prof, int formato, bool antigo, uint versaoRw, out int flags)
    {
        int corFmt = formato & 0xF00, palFmt = formato & 0x6000;
        int pw = prof switch { 4 or 8 => 128, _ => 64 };
        int ph = prof switch { 4 => 128, 8 or 16 => 64, _ => 32 };
        ulong tw = 0, th = 0;
        for (int s = 1; s < largura; s *= 2) tw++;
        for (int s = 1; s < altura; s *= 2) th++;
        ulong tbw = (ulong)Math.Max(largura, pw) / 64;
        ulong psm, tcc = 1, cpsm = 0, cld = 0;
        int palW = 0, palH = 0, palProf = 0;
        if (palFmt != 0)
        {
            if (palFmt == Pal8) (psm, palW, palH) = (PSMT8, 16, 16);
            else (psm, palW, palH) = (PSMT4, 8, 2);
            cld = 1;
            if (corFmt == C1555) (palProf, cpsm) = (2, PSMCT16S);
            else (palProf, cpsm) = (4, PSMCT32);
        }
        else psm = corFmt switch { C8888 => PSMCT32, C888 => PSMCT24, _ => PSMCT16S };
        if (corFmt == C888 && palFmt == 0) tcc = 0;

        var bufLarg = new ulong[MaxNiveis];
        var bufBase = new ulong[MaxNiveis];
        Array.Fill(bufLarg, 1UL);
        var trx = new uint[8];
        uint pixelSize, paletteSize, totalSize, paletteBase;
        uint tex1low;
        ulong miptbp1, miptbp2;
        if ((formato & Mipmap) != 0)
        {
            // o número de níveis (o laço do rasterCreateTexture; os endereços que ele calcula são refeitos no calcOffsets)
            int mipw = largura, miph = altura, n;
            pixelSize = 0;
            for (n = 0; mipw != 0 && miph != 0 && n < MaxNiveis; n++)
            {
                if (largura >= 8 && altura >= 8 && (mipw < 8 || miph < 8)) break;
                pixelSize += (uint)Alinhar(mipw * miph * prof / 8, 64);
                bufLarg[n] = (ulong)Math.Max(pw, mipw) / 64;
                mipw /= 2;
                miph /= 2;
            }
            var (b, l, t, total, palB) = CalcularOffsets(largura, altura, (int)psm);
            for (int i = 0; i < b.Length; i++)
            {
                bufBase[i] = b[i];
                bufLarg[i] = l[i];
                trx[i] = t[i];
            }
            paletteSize = (uint)(palW * palH * palProf);
            miptbp1 = (bufLarg[1] << 14) | ((bufBase[1] & 0x3FFF) << 0) | (bufLarg[2] << 34) | ((bufBase[2] & 0x3FFF) << 20)
                | (bufLarg[3] << 54) | ((bufBase[3] & 0x3FFF) << 40);
            miptbp2 = (bufLarg[4] << 14) | ((bufBase[4] & 0x3FFF) << 0) | (bufLarg[5] << 34) | ((bufBase[5] & 0x3FFF) << 20)
                | (bufLarg[6] << 54) | ((bufBase[6] & 0x3FFF) << 40);
            tex1low = (uint)(n - 1) << 2;
            totalSize = total;
            if (paletteSize != 0)
            {
                paletteBase = palB;
                if (paletteBase * 64 == totalSize) totalSize += 2048;
            }
            else paletteBase = 0;
        }
        else
        {
            pixelSize = (uint)Alinhar(largura * prof / 8 * altura, 16);
            paletteSize = (uint)(palW * palH * palProf);
            miptbp1 = miptbp2 = (1UL << 54) | (1UL << 34) | (1UL << 14);
            tex1low = 0;
            int npw = (largura + pw - 1) / pw, nph = (altura + ph - 1) / ph;
            totalSize = (uint)(npw * nph * 2048);
            if (paletteSize != 0)
            {
                if (pw * npw > largura || ph * nph > altura) paletteBase = (totalSize - 256) / 64;
                else
                {
                    paletteBase = totalSize / 64;
                    int ppw = palProf == 2 ? 64 : 64, pph = palProf == 2 ? 64 : 32;
                    totalSize += (uint)(((palW + ppw - 1) / ppw) * ((palH + pph - 1) / pph) * 2048);
                }
            }
            else paletteBase = 0;
        }
        ulong tex0 = (tbw << 14) | (psm << 20) | (tw << 26) | (th << 30) | (tcc << 34) | (cpsm << 51) | (cld << 61);

        pixelSize = (uint)Alinhar((int)pixelSize, 16);
        int nNiveis = (int)(tex1low >> 2) + 1;
        flags = 0;
        if (antigo || largura * altura * prof / 8 / 0x10 >= 0x7FFF)
        {
            if (prof == 8) flags |= Arrumado8;
            return new Registradores(tex0, paletteBase, tex1low, miptbp1, miptbp2, pixelSize, paletteSize, totalSize);
        }
        flags |= NovoEstilo;
        if (psm == PSMT8) flags |= Arrumado8;
        if (psm == PSMT4 && versaoRw > 0x31000) flags |= Arrumado4;
        var (minW, minH) = LarguraMinima((int)psm, flags);
        pixelSize = (uint)(0x50 * nNiveis);
        int w = largura, h = altura;
        for (int n = 0; n < nNiveis; n++)
        {
            pixelSize += (uint)Alinhar(Math.Max(w, minW) * Math.Max(h, minH) * prof / 8, 16);
            w /= 2;
            h /= 2;
        }
        if (paletteSize != 0)
        {
            if (versaoRw > 0x31000 && palH == 2) palH = 3;
            paletteSize = (uint)(0x50 + palProf * palW * palH);
        }
        return new Registradores(tex0, paletteBase, tex1low, miptbp1, miptbp2, pixelSize, paletteSize, totalSize);
    }
}
