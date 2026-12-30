using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Sprites;

namespace Ps1Engine.Core.Ps2;

/// <summary>Uma imagem (um "picture") de um arquivo TIM2: os campos como estão no arquivo, sem conversão.</summary>
public sealed class Tim2Imagem
{
    public int Largura { get; init; }
    public int Altura { get; init; }
    /// <summary>Bits por pixel da imagem: 4 ou 8 (com paleta), 16, 24 ou 32.</summary>
    public int Bits { get; init; }
    /// <summary>Os pixels linha a linha, como no arquivo (4 bits: o 1º pixel nos 4 bits de baixo do byte).</summary>
    public byte[] Dados { get; init; } = [];
    /// <summary>A paleta crua, na ordem do arquivo (vazia sem paleta).</summary>
    public byte[] Paleta { get; init; } = [];
    /// <summary>Bits por cor da paleta: 16, 24 ou 32 (0 sem paleta).</summary>
    public int BitsPaleta { get; init; }
    /// <summary>A paleta no arquivo está em ordem linear (CSM2, o bit 0x80 do tipo da paleta); senão, na ordem CSM1 do GS.</summary>
    public bool PaletaLinear { get; init; }
    public byte FormatoImagem { get; init; }
    public ulong GsTex0 { get; init; }
    public ulong GsTex1 { get; init; }
    public uint GsReg { get; init; }
    public uint GsClut { get; init; }
    /// <summary>Os bytes entre o cabeçalho de 0x30 (ou o fim do cabeçalho de mipmap) e a imagem (dados do usuário), guardados para a ida e volta.</summary>
    public byte[] Extra { get; init; } = [];
    /// <summary>Sub-níveis de mipmap (1..N-1; nível 0 fica em <see cref="Dados"/>). Vazio = sem mipmaps.</summary>
    public IReadOnlyList<byte[]> Mipmaps { get; init; } = [];
    /// <summary>Registrador GS MIPTBP1 (endereços/larguras dos níveis 1..3).</summary>
    public ulong GsMiptbp1 { get; init; }
    /// <summary>Registrador GS MIPTBP2 (endereços/larguras dos níveis 4..6).</summary>
    public ulong GsMiptbp2 { get; init; }

    /// <summary>Total de níveis (1 = somente nível base; até 7 no GS do PS2).</summary>
    public int NiveisMipmap => 1 + Mipmaps.Count;

    /// <summary>Quantas cores a paleta tem.</summary>
    public int Cores => BitsPaleta == 0 ? 0 : Paleta.Length * 8 / BitsPaleta;
}

/// <summary>
/// O formato de textura TIM2 (<c>.tm2</c>) do PS2, item 51b + DT-320 (mipmaps): ler, gravar e converter de/para RGBA. Os campos seguem o
/// formato publicado pelo projeto OpenKh (Apache-2.0: <c>OpenKh.Imaging/Tm2.cs</c> e a página "TM2" da wiki, cópia em
/// <c>PS2Docs-main/ps2textures.md</c> da pasta do usuário) e o <c>TIM2_MIPMAPHEADER</c> oficial (GsMiptbp1, GsMiptbp2 e MMImageSize[]); o código é próprio. Conferido nos 4 arquivos de exemplo do
/// OpenKh (ver <c>docs/ps2/TIM2.md</c>): o 1º pixel de 4 bits fica nos 4 bits de baixo (a imagem do radar de 512x512 só fica
/// contínua assim, como no PSMT4 do GS) e a paleta de 256 cores na ordem CSM1 troca os blocos de cores 8..15 e 16..23 de
/// cada 32 (a imagem só fica contínua com a troca).
/// <para>Cabeçalho (16 bytes): "TIM2", a versão (4), o formato (0; outro valor = imagens alinhadas em 128 bytes), o número
/// de imagens. Cada imagem: o tamanho total, o da paleta, o da imagem, o do cabeçalho (0x30 sem mipmap; 0x30 + mipmap header alinhado em 16 bytes com mipmap), o número de cores, o formato,
/// o número de mipmaps (1..7), o tipo da paleta, o tipo da imagem (1 = 16 bits A1B5G5R5, 2 = 24 bits, 3 = 32 bits, 4 = 4 bits,
/// 5 = 8 bits), a largura, a altura, os dois GsTex (64 bits), o GsReg e o GsClut; opcionalmente TIM2_MIPMAPHEADER; depois os níveis de imagem e a paleta.</para>
/// </summary>
public static class Ps2Tim2
{
    public const uint Magica = 0x324D4954; // "TIM2"
    const int CabecalhoImagem = 0x30;

    /// <summary>1 se os bytes começam com "TIM2" e têm o cabeçalho inteiro.</summary>
    public static bool EhTim2(ReadOnlySpan<byte> b) => b.Length >= 16 && BitConverter.ToUInt32(b) == Magica;

    /// <summary>Lê todas as imagens. <see cref="InvalidDataException"/> com o motivo se o arquivo não é um TIM2 que dá para ler.</summary>
    public static List<Tim2Imagem> Ler(byte[] b)
    {
        if (!EhTim2(b)) throw new InvalidDataException("não é um TIM2 (falta o \"TIM2\" no começo)");
        int formato = b[5];
        int n = BitConverter.ToUInt16(b, 6);
        int pos = formato == 0 ? 16 : 128;
        var lista = new List<Tim2Imagem>();
        for (int i = 0; i < n; i++)
        {
            if (pos + CabecalhoImagem > b.Length) throw new InvalidDataException($"a imagem {i} passa do fim do arquivo");
            uint total = BitConverter.ToUInt32(b, pos);
            int tamPal = BitConverter.ToInt32(b, pos + 4);
            int tamImg = BitConverter.ToInt32(b, pos + 8);
            int tamCab = BitConverter.ToUInt16(b, pos + 12);
            int cores = BitConverter.ToUInt16(b, pos + 14);
            byte fmtImg = b[pos + 16];
            int mip = b[pos + 17];
            byte tipoPal = b[pos + 18];
            byte tipoImg = b[pos + 19];
            int w = BitConverter.ToUInt16(b, pos + 20), h = BitConverter.ToUInt16(b, pos + 22);
            if (mip == 0) mip = 1;
            if (mip > 7) throw new InvalidDataException($"a imagem {i} tem {mip} níveis de mipmap (o GS do PS2 aceita no máximo 7)");
            int mipHdrBytes = mip > 1 ? ((16 + mip * 4 + 15) & ~15) : 0;
            int minCab = CabecalhoImagem + mipHdrBytes;
            if (tamCab < minCab || w == 0 || h == 0)
                throw new InvalidDataException(mip > 1
                    ? $"a imagem {i} tem {mip} níveis de mipmap, mas o cabeçalho ({tamCab} bytes) é menor que o TIM2_MIPMAPHEADER ({minCab} bytes)"
                    : $"a imagem {i} tem o cabeçalho inválido");
            int bits = tipoImg switch
            {
                1 => 16,
                2 => 24,
                3 => 32,
                4 => 4,
                5 => 8,
                _ => throw new InvalidDataException($"a imagem {i} tem o tipo {tipoImg}, que não é de imagem"),
            };
            // O tipo 2 é de 24 bits no OpenKh e "X8B8G8R8" na wiki: o tamanho da imagem decide (3 ou 4 bytes por pixel).
            if (mip == 1 && bits == 24 && tamImg == w * h * 4) bits = 32;
            int linha = (w * bits + 7) / 8;
            if (tamImg < linha * h) throw new InvalidDataException($"a imagem {i} tem {tamImg} bytes; {w}x{h} em {bits} bits pede {linha * h}");
            int bitsPal = 0;
            if (bits <= 8)
            {
                bitsPal = (tipoPal & 0x3F) switch
                {
                    1 => 16,
                    2 => 24,
                    3 => 32,
                    _ => throw new InvalidDataException($"a imagem {i} é de {bits} bits sem um tipo de paleta válido ({tipoPal})"),
                };
                if (cores == 0) cores = 1 << bits;
                // O radar do KH2 grava 0 no tamanho da paleta (nota do OpenKh): vale o número de cores.
                if (tamPal < cores * bitsPal / 8) tamPal = cores * bitsPal / 8;
            }
            int iniImg = pos + tamCab;
            if (iniImg + tamImg + (bits <= 8 ? tamPal : 0) > b.Length) throw new InvalidDataException($"a imagem {i} passa do fim do arquivo");
            ulong miptbp1 = 0, miptbp2 = 0;
            byte[] dadosNivel0;
            List<byte[]> subNiveis = [];
            if (mip > 1)
            {
                miptbp1 = BitConverter.ToUInt64(b, pos + CabecalhoImagem);
                miptbp2 = BitConverter.ToUInt64(b, pos + CabecalhoImagem + 8);
                int cur = iniImg;
                long somaMip = 0;
                int sz0 = BitConverter.ToInt32(b, pos + CabecalhoImagem + 16);
                if (sz0 < linha * h || sz0 > tamImg)
                    throw new InvalidDataException($"a imagem {i} tem mipmap[0] inválido ({sz0} bytes; esperado >= {linha * h})");
                dadosNivel0 = b[cur..(cur + sz0)];
                cur += sz0;
                somaMip += sz0;
                for (int m = 1; m < mip; m++)
                {
                    int szm = BitConverter.ToInt32(b, pos + CabecalhoImagem + 16 + m * 4);
                    if (szm < 0 || somaMip + szm > tamImg)
                        throw new InvalidDataException($"a imagem {i} tem mipmap[{m}] inválido ({szm} bytes)");
                    subNiveis.Add(b[cur..(cur + szm)]);
                    cur += szm;
                    somaMip += szm;
                }
            }
            else
            {
                dadosNivel0 = b[iniImg..(iniImg + tamImg)];
            }
            lista.Add(new Tim2Imagem
            {
                Largura = w,
                Altura = h,
                Bits = bits,
                Dados = dadosNivel0,
                Paleta = bits <= 8 ? b[(iniImg + tamImg)..(iniImg + tamImg + tamPal)] : [],
                BitsPaleta = bitsPal,
                PaletaLinear = (tipoPal & 0x80) != 0,
                FormatoImagem = fmtImg,
                GsTex0 = BitConverter.ToUInt64(b, pos + 0x18),
                GsTex1 = BitConverter.ToUInt64(b, pos + 0x20),
                GsReg = BitConverter.ToUInt32(b, pos + 0x28),
                GsClut = BitConverter.ToUInt32(b, pos + 0x2C),
                Extra = b[(pos + minCab)..iniImg],
                Mipmaps = subNiveis,
                GsMiptbp1 = miptbp1,
                GsMiptbp2 = miptbp2,
            });
            // O radar do KH2 também grava lixo no tamanho total: confia nele só se bate com as partes.
            long partes = (long)tamCab + tamImg + (bits <= 8 ? tamPal : 0);
            pos += total >= partes && pos + total <= b.Length ? (int)total : (int)partes;
        }
        return lista;
    }

    /// <summary>Grava as imagens (formato 0, versão 4), cada uma com o tamanho total certo.</summary>
    public static byte[] Gravar(IReadOnlyList<Tim2Imagem> imagens)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(Magica);
        w.Write((byte)4);
        w.Write((byte)0);
        w.Write((ushort)imagens.Count);
        w.Write(0L);
        foreach (Tim2Imagem im in imagens)
        {
            int mipTotal = im.NiveisMipmap;
            if (mipTotal > 7) throw new ArgumentException($"TIM2/GS suporta no máximo 7 níveis de mipmap (pedido: {mipTotal})");
            int mipHdrBytes = mipTotal > 1 ? ((16 + mipTotal * 4 + 15) & ~15) : 0;
            int tamCab = CabecalhoImagem + mipHdrBytes + im.Extra.Length;
            int tamImg = im.Dados.Length + im.Mipmaps.Sum(m => m.Length);
            int tamPal = im.Bits <= 8 ? im.Paleta.Length : 0;
            w.Write(tamCab + tamImg + tamPal);
            w.Write(tamPal);
            w.Write(tamImg);
            w.Write((ushort)tamCab);
            w.Write((ushort)(im.Bits <= 8 ? im.Cores : 0));
            w.Write(im.FormatoImagem);
            w.Write((byte)mipTotal);
            w.Write(im.Bits <= 8 ? (byte)(TipoCor(im.BitsPaleta) | (im.PaletaLinear ? 0x80 : 0)) : (byte)0);
            w.Write(im.Bits switch { 16 => (byte)1, 24 => (byte)2, 32 => (byte)3, 4 => (byte)4, 8 => (byte)5, _ => throw new ArgumentException($"{im.Bits} bits não existe no TIM2") });
            w.Write((ushort)im.Largura);
            w.Write((ushort)im.Altura);
            w.Write(im.GsTex0);
            w.Write(im.GsTex1);
            w.Write(im.GsReg);
            w.Write(im.GsClut);
            if (mipTotal > 1)
            {
                w.Write(im.GsMiptbp1);
                w.Write(im.GsMiptbp2);
                w.Write((uint)im.Dados.Length);
                foreach (byte[] sub in im.Mipmaps) w.Write((uint)sub.Length);
                int escrito = 16 + mipTotal * 4;
                for (int pad = escrito; pad < mipHdrBytes; pad++) w.Write((byte)0);
            }
            w.Write(im.Extra);
            w.Write(im.Dados);
            foreach (byte[] sub in im.Mipmaps) w.Write(sub);
            if (tamPal > 0) w.Write(im.Paleta);
        }
        w.Flush();
        return ms.ToArray();
    }

    static byte TipoCor(int bits) => bits switch { 16 => 1, 24 => 2, 32 => 3, _ => throw new ArgumentException($"paleta de {bits} bits não existe no TIM2") };

    /// <summary>
    /// A posição na paleta do arquivo da cor de número <paramref name="i"/>. Na ordem CSM1 (a do GS) com 256 cores, os
    /// blocos 8..15 e 16..23 de cada 32 cores trocam de lugar; com 16 cores, ou na ordem linear, fica igual.
    /// </summary>
    public static int PosicaoCsm1(int i)
    {
        int bloco = i & 0x18;
        return bloco == 0x08 ? i + 8 : bloco == 0x10 ? i - 8 : i;
    }

    /// <summary>
    /// O alfa do arquivo para 0..255. No GS o alfa vai de 0 a 0x80 (0x80 = opaco); muitos arquivos usam 0..255. Se nenhum
    /// alfa da imagem passa de 0x80, a escala é a do GS (×2, 0x80 = 255); senão já é 0..255.
    /// </summary>
    static Func<byte, byte> EscalaAlfa(IEnumerable<byte> alfas)
    {
        bool gs = alfas.All(a => a <= 0x80);
        return gs ? a => a >= 0x80 ? (byte)255 : (byte)(a * 2) : a => a;
    }

    /// <summary>A imagem em RGBA (Largura × Altura, linha a linha).</summary>
    public static RgbaColor[] ParaRgba(Tim2Imagem im)
    {
        int w = im.Largura, h = im.Altura;
        int linha = (w * im.Bits + 7) / 8;
        var px = new RgbaColor[w * h];
        if (im.Bits <= 8)
        {
            RgbaColor[] pal = CoresDaPaleta(im);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int idx = im.Bits == 8 ? im.Dados[y * linha + x] : (im.Dados[y * linha + x / 2] >> ((x & 1) * 4)) & 0xF;
                    RgbaColor c = idx < pal.Length ? pal[idx] : new RgbaColor(0, 0, 0, 0);
                    px[y * w + x] = new RgbaColor(c.R, c.G, c.B, c.A);
                }
            return px;
        }
        var cru = new (byte R, byte G, byte B, byte A)[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int o = y * linha + x * im.Bits / 8;
                cru[y * w + x] = im.Bits switch
                {
                    16 => Cor16(BitConverter.ToUInt16(im.Dados, o)),
                    24 => (im.Dados[o], im.Dados[o + 1], im.Dados[o + 2], (byte)255),
                    _ => (im.Dados[o], im.Dados[o + 1], im.Dados[o + 2], im.Dados[o + 3]),
                };
            }
        Func<byte, byte> alfa = im.Bits == 32 ? EscalaAlfa(cru.Select(c => c.A)) : a => a;
        for (int i = 0; i < px.Length; i++) px[i] = new RgbaColor(cru[i].R, cru[i].G, cru[i].B, alfa(cru[i].A));
        return px;
    }

    /// <summary>As cores da paleta em ordem lógica (a cor de índice i na posição i), já em 0..255.</summary>
    public static RgbaColor[] CoresDaPaleta(Tim2Imagem im)
    {
        int n = im.Cores, bpc = im.BitsPaleta / 8;
        var cru = new (byte R, byte G, byte B, byte A)[n];
        for (int i = 0; i < n; i++)
        {
            int p = (im.PaletaLinear || n != 256 ? i : PosicaoCsm1(i)) * bpc;
            cru[i] = im.BitsPaleta switch
            {
                16 => Cor16(BitConverter.ToUInt16(im.Paleta, p)),
                24 => (im.Paleta[p], im.Paleta[p + 1], im.Paleta[p + 2], (byte)255),
                _ => (im.Paleta[p], im.Paleta[p + 1], im.Paleta[p + 2], im.Paleta[p + 3]),
            };
        }
        Func<byte, byte> alfa = im.BitsPaleta == 32 ? EscalaAlfa(cru.Select(c => c.A)) : a => a;
        return [.. cru.Select(c => new RgbaColor(c.R, c.G, c.B, alfa(c.A)))];
    }

    /// <summary>A1B5G5R5 (o vermelho nos bits de baixo; o bit 15 é o alfa: 1 = opaco).</summary>
    static (byte, byte, byte, byte) Cor16(ushort v)
    {
        static byte E(int c) => (byte)((c << 3) | (c >> 2));
        return (E(v & 31), E((v >> 5) & 31), E((v >> 10) & 31), (v & 0x8000) != 0 ? (byte)255 : (byte)0);
    }

    static ushort Para16(RgbaColor c) => (ushort)((c.R >> 3) | ((c.G >> 3) << 5) | ((c.B >> 3) << 10) | (c.A >= 128 ? 0x8000 : 0));

    /// <summary>O alfa 0..255 na escala do GS (0..0x80), como a engine sobe para o GS.</summary>
    static byte AlfaGs(byte a) => (byte)((a + 1) >> 1);

    /// <summary>A imagem em RGBA do nível de mipmap indicado (0 = base; até <see cref="Tim2Imagem.NiveisMipmap"/> - 1).</summary>
    public static RgbaColor[] ParaRgbaNivel(Tim2Imagem im, int nivel)
    {
        if (nivel < 0 || nivel >= im.NiveisMipmap)
            throw new ArgumentOutOfRangeException(nameof(nivel), $"nível {nivel} fora de 0..{im.NiveisMipmap - 1}");
        if (nivel == 0) return ParaRgba(im);
        int lw = Math.Max(1, im.Largura >> nivel);
        int lh = Math.Max(1, im.Altura >> nivel);
        var tmp = new Tim2Imagem
        {
            Largura = lw,
            Altura = lh,
            Bits = im.Bits,
            Dados = im.Mipmaps[nivel - 1],
            Paleta = im.Paleta,
            BitsPaleta = im.BitsPaleta,
            PaletaLinear = im.PaletaLinear,
        };
        return ParaRgba(tmp);
    }

    /// <summary>
    /// DT-320: cria um TIM2 com pirâmide completa de mipmaps (box filter 2×2, até 7 níveis, lado mínimo 4 px).
    /// Para texturas indexadas (4 ou 8 bits), todos os níveis compartilham a MESMA paleta (zero CLUT thrashing no GS)
    /// e <c>GsTex1</c> sai configurado com <c>MXL = niveis - 1</c>, <c>MMAG = 1</c> (bilinear) e <c>MMIN = 5</c> (trilinear).
    /// </summary>
    public static Tim2Imagem DeRgbaComMipmaps(int w, int h, RgbaColor[] px, int bits, int niveis = 0)
    {
        Tim2Imagem baseImg = DeRgba(w, h, px, bits);
        var subDados = new List<byte[]>();
        RgbaColor[]? palLogica = bits <= 8 ? CoresDaPaleta(baseImg) : null;
        int maxNiveis = niveis is >= 1 and <= 7 ? niveis : 7;

        int cw = w, ch = h;
        RgbaColor[] curPx = px;
        while (subDados.Count + 1 < maxNiveis && cw >= 8 && ch >= 8)
        {
            int nw = cw / 2, nh = ch / 2;
            var nextPx = new RgbaColor[nw * nh];
            for (int y = 0; y < nh; y++)
            {
                for (int x = 0; x < nw; x++)
                {
                    var p0 = curPx[(y * 2) * cw + (x * 2)];
                    var p1 = curPx[(y * 2) * cw + (x * 2 + 1)];
                    var p2 = curPx[(y * 2 + 1) * cw + (x * 2)];
                    var p3 = curPx[(y * 2 + 1) * cw + (x * 2 + 1)];
                    int aSum = p0.A + p1.A + p2.A + p3.A;
                    if (aSum == 0)
                    {
                        nextPx[y * nw + x] = new RgbaColor(0, 0, 0, 0);
                    }
                    else
                    {
                        // Pondera RGB por alfa para evitar escurecimento de bordas recortadas em mipmaps distantes
                        int r = (p0.R * p0.A + p1.R * p1.A + p2.R * p2.A + p3.R * p3.A + aSum / 2) / aSum;
                        int g = (p0.G * p0.A + p1.G * p1.A + p2.G * p2.A + p3.G * p3.A + aSum / 2) / aSum;
                        int b = (p0.B * p0.A + p1.B * p1.A + p2.B * p2.A + p3.B * p3.A + aSum / 2) / aSum;
                        nextPx[y * nw + x] = new RgbaColor((byte)r, (byte)g, (byte)b, (byte)((aSum + 2) / 4));
                    }
                }
            }
            subDados.Add(CodificarNivelComPaleta(nw, nh, nextPx, bits, palLogica));
            cw = nw; ch = nh; curPx = nextPx;
        }

        // TEX1: LCM=0, MXL=(niveis-1)<<2, MMAG=1 (bit 5), MMIN=5 (trilinear, bits 6..8)
        int mxl = subDados.Count;
        ulong tex1 = mxl > 0 ? ((ulong)mxl << 2) | (1UL << 5) | (5UL << 6) : 0UL;
        // Preenche TBW1..TBW6 (largura em blocos de 64 px) nos registradores MIPTBP1/2 com TBP relativo 0 (ajustado no upload VRAM)
        ulong tb1 = 0, tb2 = 0;
        for (int m = 0; m < subDados.Count && m < 6; m++)
        {
            ulong tbw = (ulong)Math.Max(1, ((Math.Max(1, w >> (m + 1))) + 63) / 64);
            if (m < 3) tb1 |= (tbw & 0x3FUL) << (14 + m * 20);
            else tb2 |= (tbw & 0x3FUL) << (14 + (m - 3) * 20);
        }

        return new Tim2Imagem
        {
            Largura = baseImg.Largura,
            Altura = baseImg.Altura,
            Bits = baseImg.Bits,
            Dados = baseImg.Dados,
            Paleta = baseImg.Paleta,
            BitsPaleta = baseImg.BitsPaleta,
            PaletaLinear = baseImg.PaletaLinear,
            FormatoImagem = baseImg.FormatoImagem,
            GsTex0 = baseImg.GsTex0,
            GsTex1 = tex1,
            GsReg = baseImg.GsReg,
            GsClut = baseImg.GsClut,
            Extra = baseImg.Extra,
            Mipmaps = subDados,
            GsMiptbp1 = tb1,
            GsMiptbp2 = tb2,
        };
    }

    static byte[] CodificarNivelComPaleta(int w, int h, RgbaColor[] px, int bits, RgbaColor[]? pal)
    {
        int linha = (w * bits + 7) / 8;
        var dados = new byte[linha * h];
        if (bits <= 8 && pal != null)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    RgbaColor c = px[y * w + x];
                    int best = 0, bestD = int.MaxValue;
                    for (int k = 0; k < pal.Length; k++)
                    {
                        if (c.A < 128 && pal[k].A < 128) { best = k; break; }
                        int dr = c.R - pal[k].R, dg = c.G - pal[k].G, db = c.B - pal[k].B, da = (c.A - pal[k].A) * 2;
                        int d = dr * dr + dg * dg + db * db + da * da;
                        if (d < bestD) { bestD = d; best = k; }
                    }
                    if (bits == 8) dados[y * linha + x] = (byte)best;
                    else dados[y * linha + x / 2] |= (byte)(best << ((x & 1) * 4));
                }
            return dados;
        }
        if (bits == 16)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    ushort v = Para16(px[y * w + x]);
                    int o = y * linha + x * 2;
                    dados[o] = (byte)v;
                    dados[o + 1] = (byte)(v >> 8);
                }
            return dados;
        }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                RgbaColor c = px[y * w + x];
                int o = y * linha + x * 4;
                dados[o] = c.R; dados[o + 1] = c.G; dados[o + 2] = c.B; dados[o + 3] = AlfaGs(c.A);
            }
        return dados;
    }

    /// <summary>Uma imagem RGBA como TIM2 de <paramref name="bits"/> bits (4, 8, 16 ou 32).</summary>
    public static Tim2Imagem DeRgba(int w, int h, RgbaColor[] px, int bits)
    {
        if (px.Length != w * h) throw new ArgumentException("os pixels não batem com o tamanho");
        if (w > 0xFFFF || h > 0xFFFF || w == 0 || h == 0) throw new ArgumentException("tamanho inválido");
        int linha = (w * bits + 7) / 8;
        var dados = new byte[linha * h];
        byte[] paleta = [];
        int bitsPal = 0;
        int psm;
        switch (bits)
        {
            case 4:
            case 8:
            {
                int cores = 1 << bits;
                var (idx, pal) = Indexar(px, w, h, cores);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        byte v = idx[y * w + x];
                        if (bits == 8) dados[y * linha + x] = v;
                        else dados[y * linha + x / 2] |= (byte)(v << ((x & 1) * 4));
                    }
                paleta = new byte[cores * 4];
                for (int i = 0; i < cores; i++)
                {
                    RgbaColor c = i < pal.Length ? pal[i] : new RgbaColor(0, 0, 0, 0);
                    int p = (cores == 256 ? PosicaoCsm1(i) : i) * 4;
                    paleta[p] = c.R;
                    paleta[p + 1] = c.G;
                    paleta[p + 2] = c.B;
                    paleta[p + 3] = AlfaGs(c.A);
                }
                bitsPal = 32;
                psm = bits == 8 ? 19 : 20;
                break;
            }
            case 16:
                for (int i = 0; i < px.Length; i++)
                {
                    ushort v = Para16(px[i]);
                    int o = (i / w) * linha + (i % w) * 2;
                    dados[o] = (byte)v;
                    dados[o + 1] = (byte)(v >> 8);
                }
                psm = 2;
                break;
            case 32:
                for (int i = 0; i < px.Length; i++)
                {
                    int o = (i / w) * linha + (i % w) * 4;
                    dados[o] = px[i].R;
                    dados[o + 1] = px[i].G;
                    dados[o + 2] = px[i].B;
                    dados[o + 3] = AlfaGs(px[i].A);
                }
                psm = 0;
                break;
            default:
                throw new ArgumentException($"o TIM2 da engine grava 4, 8, 16 ou 32 bits (pedido: {bits})");
        }
        bool temAlfa = px.Any(c => c.A != 255);
        ulong tex0 = (ulong)psm << 20 | (ulong)Log2(w) << 26 | (ulong)Log2(h) << 30 | (temAlfa ? 1UL << 34 : 0);
        return new Tim2Imagem
        {
            Largura = w,
            Altura = h,
            Bits = bits,
            Dados = dados,
            Paleta = paleta,
            BitsPaleta = bitsPal,
            GsTex0 = tex0,
        };
    }

    static int Log2(int v)
    {
        int n = 0;
        while ((1 << n) < v) n++;
        return n;
    }

    /// <summary>Os índices e a paleta (a cor 0 transparente quando há transparente), como o <see cref="SpriteAtlas.Indexar"/>.</summary>
    static (byte[] Idx, RgbaColor[] Pal) Indexar(RgbaColor[] px, int w, int h, int cores)
    {
        bool transp = px.Any(p => p.A < 128);
        var opacas = px.Where(p => p.A >= 128).Select(p => (p.R, p.G, p.B)).Distinct().ToList();
        int livres = transp ? cores - 1 : cores;
        RgbaColor[] pal;
        RgbaColor[] mapeados;
        if (opacas.Count <= livres)
        {
            pal = [.. opacas.Select(u => new RgbaColor(u.R, u.G, u.B, 255))];
            mapeados = px;
        }
        else
        {
            pal = Ps2Paleta.PaletaLab(px, livres);
            mapeados = Ps2Paleta.Aplicar(px, w, h, pal, floyd: false);
        }
        int base0 = transp ? 1 : 0;
        var indiceDe = new Dictionary<(byte, byte, byte), int>();
        for (int i = 0; i < pal.Length; i++) indiceDe.TryAdd((pal[i].R, pal[i].G, pal[i].B), i + base0);
        var idx = new byte[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            if (px[i].A < 128) continue;
            RgbaColor c = mapeados[i];
            idx[i] = (byte)indiceDe[(c.R, c.G, c.B)];
        }
        return (idx, transp ? [new RgbaColor(0, 0, 0, 0), .. pal] : pal);
    }

    /// <summary>Lê um PNG (ou outra imagem que o Skia abre) e grava o TIM2.</summary>
    public static void PngParaTim2(string png, string tm2, int bits)
    {
        using SkiaSharp.SKBitmap bmp = SkiaSharp.SKBitmap.Decode(png) ?? throw new InvalidDataException($"{Path.GetFileName(png)} não abre");
        RgbaColor[] px = [.. bmp.Pixels.Select(c => new RgbaColor(c.Red, c.Green, c.Blue, c.Alpha))];
        File.WriteAllBytes(tm2, Gravar([DeRgba(bmp.Width, bmp.Height, px, bits)]));
    }

    /// <summary>
    /// Uma linha por imagem do TIM2: o tamanho, os bits, a paleta (cores, bits e a ordem) e o PSM do GS (o ps1cli ps2 tm2 info
    /// e o 🔍 Ver um TIM2 do Studio, DS11 i, 20/11/2026).
    /// </summary>
    public static List<string> Descrever(string tm2) =>
        [.. Ler(File.ReadAllBytes(tm2)).Select(im => string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{im.Largura}x{im.Altura} {im.Bits} bits{(im.Bits <= 8 ? $", paleta de {im.Cores} cores de {im.BitsPaleta} bits ({(im.PaletaLinear ? "linear" : "CSM1")})" : "")}{(im.NiveisMipmap > 1 ? $", {im.NiveisMipmap} mipmaps" : "")}, PSM {(im.GsTex0 >> 20) & 63}"))];

    /// <summary>Grava cada imagem do TIM2 como PNG (a 1ª no caminho pedido; as outras com _1, _2...). Devolve os arquivos.</summary>
    public static List<string> Tim2ParaPng(string tm2, string png)
    {
        var saida = new List<string>();
        List<Tim2Imagem> ims = Ler(File.ReadAllBytes(tm2));
        for (int i = 0; i < ims.Count; i++)
        {
            Tim2Imagem im = ims[i];
            RgbaColor[] px = ParaRgba(im);
            using var bmp = new SkiaSharp.SKBitmap(im.Largura, im.Altura, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul);
            bmp.Pixels = [.. px.Select(c => new SkiaSharp.SKColor(c.R, c.G, c.B, c.A))];
            string arq = i == 0 ? png : Path.Combine(Path.GetDirectoryName(png) ?? ".", $"{Path.GetFileNameWithoutExtension(png)}_{i}.png");
            using (var fs = File.Create(arq))
                bmp.Encode(fs, SkiaSharp.SKEncodedImageFormat.Png, 100);
            saida.Add(arq);
        }
        return saida;
    }

    /// <summary>
    /// Importa um <c>.tm2</c> como sprite do projeto: cada imagem do arquivo vira um quadro PNG em
    /// <c>assets/sprites/&lt;nome do arquivo&gt;/</c> (a pasta é trocada). Devolve a pasta.
    /// </summary>
    public static string ImportarComoSprite(string projectDir, string tm2)
    {
        string nome = new([.. Path.GetFileNameWithoutExtension(tm2).ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_')]);
        string pasta = Path.Combine(projectDir, "assets", "sprites", nome);
        List<Tim2Imagem> ims = Ler(File.ReadAllBytes(tm2));
        Directory.CreateDirectory(pasta);
        foreach (string antigo in Directory.GetFiles(pasta, "*.png")) File.Delete(antigo);
        Tim2ParaPng(tm2, Path.Combine(pasta, "q00.png"));
        // os quadros extras saem como q00_1.png, q00_2.png...: em ordem de nome eles seguem o q00
        if (ims.Count == 0) throw new InvalidDataException("o TIM2 não tem imagens");
        return pasta;
    }
}
