using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Sprites;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um triângulo da cena, nas coordenadas da engine (Y para cima, metros).</summary>
public readonly record struct Ps2FundoTriangulo(Vector3 A, Vector3 B, Vector3 C);

/// <summary>Um ponto do mundo na tela: o pixel (px, py), o Z do GS e o w do recorte (w &lt; 1 = atrás do plano perto).</summary>
public readonly record struct Ps2FundoPonto(double Px, double Py, double Z, double W);

/// <summary>O <c>.FND</c> v1 na memória (docs/ps2/FUNDO_PRE_RENDERIZADO.md).</summary>
/// <param name="Paleta">256 cores, R no byte de baixo, depois G, B e A (0x80).</param>
/// <param name="Indices">largura × altura índices, linha a linha, de cima para baixo.</param>
/// <param name="Z">largura × altura u16 (<c>Z_GS &gt;&gt; 15</c>, 0 = céu).</param>
public sealed record Ps2FundoArquivo(int Largura, int Altura, Vector3 Pos, Vector3 Alvo, bool TelaLarga, uint[] Paleta, byte[] Indices, ushort[] Z);

/// <summary>O que o <c>ps1cli ps2 fundo</c> gravou.</summary>
public sealed record Ps2FundoResultado(string Arquivo, string Previa, long Bytes, int ZBytes, double Cobertura, int Triangulos, string Motor, TimeSpan Tempo);

/// <summary>O resultado da conferência do contorno (o Blender contra o rasterizador do Z), numa tela.</summary>
public sealed record Ps2FundoConferencia(bool TelaLarga, int Pixels, int Concordantes, int SoImagem, int SoZ, int Uniao, int Intersecao,
    (int X0, int Y0, int X1, int Y1)? CaixaImagem, (int X0, int Y0, int X1, int Y1)? CaixaZ)
{
    /// <summary>Os pixels em que a imagem (alfa ≥ 128) e o Z (&gt; 0) dizem a mesma coisa, sobre a tela inteira.</summary>
    public double Porcentagem => 100.0 * Concordantes / Pixels;

    /// <summary>A interseção sobre a união das duas silhuetas (não fica alta só porque a maior parte da tela é fundo).</summary>
    public double PorcentagemSilhueta => Uniao == 0 ? 0 : 100.0 * Intersecao / Uniao;
}

/// <summary>
/// HE17 (22/11/2026): o lado do PC do fundo pré-renderizado com câmera fixa do PS2 (docs/ps2/FUNDO_PRE_RENDERIZADO.md).
/// <list type="bullet">
/// <item>a câmera da engine: a world_view (<c>create_world_view</c> do ps2sdk, <c>math3d.c</c>, vetor-linha, <c>v' = v · M</c>) e a
/// view_screen (<c>create_view_screen(aspecto, -3, 3, -3, 3, 1, 2000)</c>), e o ponto do mundo para o pixel e o Z do GS;</item>
/// <item>o rasterizador só do Z: o maior Z por pixel (o teste GEQUAL), o recorte no plano w ≥ 1, a amostra no ponto inteiro;</item>
/// <item>a imagem do Blender reduzida a 256 cores (as k-médias no CIELAB da engine, <see cref="Ps2Paleta"/>, sem pontilhado);</item>
/// <item>o <c>.FND</c> (o Z em u16 comprimido em bloco LZ4, <see cref="Ps2Lz4"/>, que o console abre com o <c>lz4.c</c>);</item>
/// <item>o Blender: a mesma câmera, a imagem e os triângulos da cena (o script <see cref="ScriptBlender"/>).</item>
/// </list>
/// </summary>
public static class Ps2Fundo
{
    public const int Largura = 640, Altura = 448;
    public const double Perto = 1.0, Longe = 2000.0;

    /// <summary>O Z do GS do plano perto (w = 1): (1 + 1) · 2^30 = 2^31.</summary>
    public const double ZMaximo = 2147483648.0;

    /// <summary>A tangente do meio ângulo vertical: 224 · 3 / 2048 = 0,328125.</summary>
    public const double TanMeioVertical = 224.0 * 3.0 / 2048.0;

    // ------------------------------------------------------------------ a câmera (a conta do ps2sdk, math3d.c)

    private static double[] Unidade() => [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];

    /// <summary><c>matrix_multiply(saida, a, b)</c> do ps2sdk: <c>saida[i][k] = Σ a[i][j] · b[j][k]</c> (a primeiro, b depois, vetor-linha).</summary>
    public static double[] Multiplicar(double[] a, double[] b)
    {
        var o = new double[16];
        for (int i = 0; i < 4; i++)
            for (int k = 0; k < 4; k++)
            {
                double s = 0;
                for (int j = 0; j < 4; j++) s += a[i * 4 + j] * b[j * 4 + k];
                o[i * 4 + k] = s;
            }
        return o;
    }

    /// <summary><c>Camera_Olhar</c> da engine (camera.c): yaw = atan2(-dx, -dz), pitch = atan2(dy, √(dx² + dz²)).</summary>
    public static (double Pitch, double Yaw) Olhar(Vector3 pos, Vector3 alvo)
    {
        double dx = alvo.X - pos.X, dy = alvo.Y - pos.Y, dz = alvo.Z - pos.Z;
        if (dx * dx + dy * dy + dz * dz < 1e-12) throw new ArgumentException("a câmera e o alvo estão no mesmo ponto");
        return (Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz)), Math.Atan2(-dx, -dz));
    }

    /// <summary>
    /// A world_view: <c>create_world_view(wv, pos, (pitch, yaw, 0))</c> = <c>T(-pos) · Rz(-0) · Ry(-yaw) · Rx(-pitch)</c>
    /// (a ordem do <c>matrix_rotate</c>: z, depois y, depois x), índices <c>[linha * 4 + coluna]</c>.
    /// </summary>
    public static double[] WorldView(Vector3 pos, Vector3 alvo)
    {
        (double pitch, double yaw) = Olhar(pos, alvo);
        double[] m = Unidade();
        double[] t = Unidade();
        t[12] = -pos.X;
        t[13] = -pos.Y;
        t[14] = -pos.Z;
        m = Multiplicar(m, t);
        // Rz(-roll), com o roll 0: a identidade (cos 0 = 1, sin 0 = 0), fica como no ps2sdk
        double[] rz = Unidade();
        m = Multiplicar(m, rz);
        double a = -yaw;
        double[] ry = Unidade();
        ry[0] = Math.Cos(a);
        ry[2] = -Math.Sin(a);
        ry[8] = Math.Sin(a);
        ry[10] = Math.Cos(a);
        m = Multiplicar(m, ry);
        double b = -pitch;
        double[] rx = Unidade();
        rx[5] = Math.Cos(b);
        rx[6] = Math.Sin(b);
        rx[9] = -Math.Sin(b);
        rx[10] = Math.Cos(b);
        return Multiplicar(m, rx);
    }

    /// <summary>O aspecto da engine: 4/3 · 448/640 (0,93333) na tela 4:3, 16/9 · 448/640 na 16:9.</summary>
    public static double Aspecto(bool telaLarga) => (telaLarga ? 16.0 / 9.0 : 4.0 / 3.0) * Altura / Largura;

    /// <summary><c>create_view_screen(vs, aspecto, -3, 3, -3, 3, 1, 2000)</c> do ps2sdk.</summary>
    public static double[] ViewScreen(bool telaLarga)
    {
        double aspecto = Aspecto(telaLarga);
        double esq = -3 * aspecto, dir = 3 * aspecto, baixo = -3, cima = 3;
        double[] vs = Unidade();
        vs[0] = 2 * Perto / (dir - esq);
        vs[5] = 2 * Perto / (cima - baixo);
        vs[8] = (dir + esq) / (dir - esq);
        vs[9] = (cima + baixo) / (cima - baixo);
        vs[10] = (Longe + Perto) / (Longe - Perto);
        vs[11] = -1;
        vs[14] = 2 * Longe * Perto / (Longe - Perto);
        vs[15] = 0;
        return vs;
    }

    /// <summary>A world_view vezes a view_screen (o mundo para o recorte).</summary>
    public static double[] MundoTela(Vector3 pos, Vector3 alvo, bool telaLarga) => Multiplicar(WorldView(pos, alvo), ViewScreen(telaLarga));

    private static (double X, double Y, double Z, double W) Recorte(double[] m, double x, double y, double z) =>
        (x * m[0] + y * m[4] + z * m[8] + m[12],
         x * m[1] + y * m[5] + z * m[9] + m[13],
         x * m[2] + y * m[6] + z * m[10] + m[14],
         x * m[3] + y * m[7] + z * m[11] + m[15]);

    /// <summary>O ponto do mundo para a tela: <c>px = 320 + 2048 · x/w</c>, <c>py = 224 - 2048 · y/w</c>, <c>Z = (z/w + 1) · 2^30</c>.</summary>
    public static Ps2FundoPonto Projetar(double[] mundoTela, Vector3 p)
    {
        var c = Recorte(mundoTela, p.X, p.Y, p.Z);
        return new Ps2FundoPonto(320 + 2048 * c.X / c.W, 224 - 2048 * c.Y / c.W, (c.Z / c.W + 1) * 1073741824.0, c.W);
    }

    /// <summary>O mesmo, com a câmera dada.</summary>
    public static Ps2FundoPonto Projetar(Vector3 pos, Vector3 alvo, bool telaLarga, Vector3 p) => Projetar(MundoTela(pos, alvo, telaLarga), p);

    // ------------------------------------------------------------------ o rasterizador do Z

    /// <summary>
    /// Desenha os triângulos só no Z: <c>u32[640 · 448]</c> com o maior Z do GS por pixel (o teste GEQUAL; 0 = céu). Cada
    /// triângulo é recortado no plano perto (w ≥ 1) no espaço de recorte (o pedaço da frente fica, não o triângulo inteiro);
    /// o pixel (i, j) amostra o ponto (i, j) da tela, com a borda incluída; o z/w é interpolado linearmente na tela. O Z além
    /// do plano longe fica 0 (é céu).
    /// </summary>
    public static uint[] RasterizarZ(IEnumerable<Ps2FundoTriangulo> tris, Vector3 pos, Vector3 alvo, bool telaLarga)
    {
        double[] m = MundoTela(pos, alvo, telaLarga);
        var z = new uint[Largura * Altura];
        Span<(double X, double Y, double Z, double W)> ent = stackalloc (double, double, double, double)[3];
        Span<(double X, double Y, double Z, double W)> poli = stackalloc (double, double, double, double)[4];
        Span<(double Px, double Py, double Zn)> tela = stackalloc (double, double, double)[4];
        foreach (Ps2FundoTriangulo t in tris)
        {
            ent[0] = Recorte(m, t.A.X, t.A.Y, t.A.Z);
            ent[1] = Recorte(m, t.B.X, t.B.Y, t.B.Z);
            ent[2] = Recorte(m, t.C.X, t.C.Y, t.C.Z);
            // o recorte de Sutherland–Hodgman contra w - 1 ≥ 0 (um plano: o triângulo vira até 4 cantos)
            int n = 0;
            for (int i = 0; i < 3; i++)
            {
                var a = ent[i];
                var b = ent[(i + 1) % 3];
                double da = a.W - Perto, db = b.W - Perto;
                if (da >= 0) poli[n++] = a;
                if ((da >= 0) != (db >= 0))
                {
                    double f = da / (da - db);
                    poli[n++] = (a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f, a.Z + (b.Z - a.Z) * f, a.W + (b.W - a.W) * f);
                }
            }
            if (n < 3) continue;
            for (int i = 0; i < n; i++)
            {
                var c = poli[i];
                tela[i] = (320 + 2048 * c.X / c.W, 224 - 2048 * c.Y / c.W, c.Z / c.W);
            }
            for (int i = 1; i + 1 < n; i++) Triangulo(z, tela[0], tela[i], tela[i + 1]);
        }
        return z;
    }

    private static void Triangulo(uint[] zb, (double X, double Y, double Zn) a, (double X, double Y, double Zn) b, (double X, double Y, double Zn) c)
    {
        double area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (Math.Abs(area) < 1e-12 || double.IsNaN(area)) return;
        if (area < 0)
        {
            (b, c) = (c, b);
            area = -area;
        }
        int x0 = (int)Math.Max(0, Math.Ceiling(Math.Min(a.X, Math.Min(b.X, c.X))));
        int x1 = (int)Math.Min(Largura - 1, Math.Floor(Math.Max(a.X, Math.Max(b.X, c.X))));
        int y0 = (int)Math.Max(0, Math.Ceiling(Math.Min(a.Y, Math.Min(b.Y, c.Y))));
        int y1 = (int)Math.Min(Altura - 1, Math.Floor(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
        if (x0 > x1 || y0 > y1) return;
        for (int j = y0; j <= y1; j++)
        {
            for (int i = x0; i <= x1; i++)
            {
                // as funções de aresta no ponto inteiro (i, j): os três ≥ 0 = dentro (a borda conta: sem buraco entre vizinhos)
                double w0 = (c.X - b.X) * (j - b.Y) - (c.Y - b.Y) * (i - b.X);
                double w1 = (a.X - c.X) * (j - c.Y) - (a.Y - c.Y) * (i - c.X);
                double w2 = (b.X - a.X) * (j - a.Y) - (b.Y - a.Y) * (i - a.X);
                if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                double zn = (w0 * a.Zn + w1 * b.Zn + w2 * c.Zn) / area;
                double zg = (zn + 1) * 1073741824.0;
                if (!(zg > 0)) continue;
                uint u = zg >= ZMaximo ? 2147483648u : (uint)zg;
                int k = j * Largura + i;
                if (u > zb[k]) zb[k] = u;
            }
        }
    }

    /// <summary>O Z do GS no u16 do arquivo: <c>min(Z &gt;&gt; 15, 65535)</c> (no console volta como <c>u16 &lt;&lt; 15</c>).</summary>
    public static ushort[] ZParaU16(uint[] z) => [.. z.Select(v => (ushort)Math.Min(v >> 15, 65535u))];

    /// <summary>A parte da tela com Z (de 0 a 1).</summary>
    public static double Cobertura(ushort[] z) => z.Length == 0 ? 0 : z.Count(v => v != 0) / (double)z.Length;

    // ------------------------------------------------------------------ a imagem em 256 cores

    /// <summary>
    /// A imagem (640 × 448) em 256 cores: o alfa é aplicado sobre o preto, a paleta pelas k-médias no CIELAB
    /// (<see cref="Ps2Paleta.PaletaLab"/>) e cada pixel na cor mais perto, sem pontilhado (o fundo é uma pintura: o
    /// pontilhado forte apareceria como chuvisco parado). A paleta sai com A = 0x80 (opaco no GS), as sobras em preto.
    /// </summary>
    public static (uint[] Paleta, byte[] Indices, ImagemRgba Previa) Reduzir256(ImagemRgba im)
    {
        var px = new RgbaColor[im.Px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            RgbaColor c = im.Px[i];
            px[i] = c.A == 255 ? new RgbaColor(c.R, c.G, c.B, 255)
                : new RgbaColor((byte)(c.R * c.A / 255), (byte)(c.G * c.A / 255), (byte)(c.B * c.A / 255), 255);
        }
        RgbaColor[] pal = Ps2Paleta.PaletaLab(px, 256);
        RgbaColor[] o = Ps2Paleta.Aplicar(px, im.Largura, im.Altura, pal, floyd: false);
        // o Aplicar devolve o próprio objeto da paleta em cada pixel: o índice sai pela referência
        var indiceDe = new Dictionary<RgbaColor, int>(ReferenceEqualityComparer.Instance);
        for (int k = 0; k < pal.Length; k++) indiceDe[pal[k]] = k;
        var idx = new byte[o.Length];
        for (int i = 0; i < o.Length; i++) idx[i] = (byte)indiceDe[o[i]];
        var paleta = new uint[256];
        for (int k = 0; k < 256; k++)
        {
            RgbaColor c = k < pal.Length ? pal[k] : new RgbaColor(0, 0, 0, 255);
            paleta[k] = c.R | (uint)c.G << 8 | (uint)c.B << 16 | 0x80u << 24;
        }
        return (paleta, idx, new ImagemRgba(im.Largura, im.Altura, o));
    }

    // ------------------------------------------------------------------ o arquivo .FND v1

    private const int Cabecalho = 64, BytesPaleta = 256 * 4;

    /// <summary>O <c>.FND</c> v1 em bytes (little-endian; a tabela do docs/ps2/FUNDO_PRE_RENDERIZADO.md).</summary>
    public static byte[] Bytes(Ps2FundoArquivo f)
    {
        int n = f.Largura * f.Altura;
        if (f.Largura is <= 0 or > 65535 || f.Altura is <= 0 or > 65535) throw new ArgumentException($"o tamanho {f.Largura}x{f.Altura} não vale");
        if (f.Paleta.Length != 256) throw new ArgumentException($"a paleta tem {f.Paleta.Length} cores (são 256)");
        if (f.Indices.Length != n || f.Z.Length != n) throw new ArgumentException($"os índices ({f.Indices.Length}) e o Z ({f.Z.Length}) precisam de {n} pixels");
        var zb = new byte[n * 2];
        for (int i = 0; i < n; i++)
        {
            zb[2 * i] = (byte)f.Z[i];
            zb[2 * i + 1] = (byte)(f.Z[i] >> 8);
        }
        byte[] lz = Ps2Lz4.Comprimir(zb);
        using var ms = new MemoryStream(Cabecalho + BytesPaleta + n + lz.Length);
        using (var w = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true))
        {
            w.Write("FND1"u8);
            w.Write((ushort)f.Largura);
            w.Write((ushort)f.Altura);
            foreach (float v in new[] { f.Pos.X, f.Pos.Y, f.Pos.Z, f.Alvo.X, f.Alvo.Y, f.Alvo.Z }) w.Write(v);
            w.Write(f.TelaLarga ? 1u : 0u);
            w.Write((uint)lz.Length);
            w.Write(new byte[24]);
            foreach (uint c in f.Paleta) w.Write(c);
            w.Write(f.Indices);
            w.Write(lz);
        }
        return ms.ToArray();
    }

    /// <summary>Grava o <c>.FND</c>; devolve o tamanho do bloco LZ4 do Z.</summary>
    public static int Escrever(string arquivo, Ps2FundoArquivo f)
    {
        byte[] b = Bytes(f);
        string? dir = Path.GetDirectoryName(Path.GetFullPath(arquivo));
        if (dir != null) Directory.CreateDirectory(dir);
        File.WriteAllBytes(arquivo, b);
        return BitConverter.ToInt32(b, 36);
    }

    /// <summary>Lê um <c>.FND</c> v1 (erro se a marca, o tamanho ou o bloco do Z não baterem).</summary>
    public static Ps2FundoArquivo Ler(string arquivo) => Ler(File.ReadAllBytes(arquivo));

    public static Ps2FundoArquivo Ler(byte[] b)
    {
        if (b.Length < Cabecalho + BytesPaleta || b[0] != (byte)'F' || b[1] != (byte)'N' || b[2] != (byte)'D' || b[3] != (byte)'1')
            throw new InvalidDataException("não é um .FND v1 (falta a marca FND1)");
        int w = BitConverter.ToUInt16(b, 4), h = BitConverter.ToUInt16(b, 6);
        float F(int o) => BitConverter.ToSingle(b, o);
        var pos = new Vector3(F(8), F(12), F(16));
        var alvo = new Vector3(F(20), F(24), F(28));
        uint larga = BitConverter.ToUInt32(b, 32);
        int zBytes = checked((int)BitConverter.ToUInt32(b, 36));
        int n = w * h;
        if (b.Length != Cabecalho + BytesPaleta + n + zBytes)
            throw new InvalidDataException($"o .FND tem {b.Length} bytes; o cabeçalho pede {Cabecalho + BytesPaleta + n + zBytes}");
        var pal = new uint[256];
        for (int k = 0; k < 256; k++) pal[k] = BitConverter.ToUInt32(b, Cabecalho + 4 * k);
        byte[] idx = b.AsSpan(Cabecalho + BytesPaleta, n).ToArray();
        byte[] zb = Ps2Lz4.Descomprimir(b.AsSpan(Cabecalho + BytesPaleta + n, zBytes), n * 2);
        var z = new ushort[n];
        for (int i = 0; i < n; i++) z[i] = (ushort)(zb[2 * i] | zb[2 * i + 1] << 8);
        return new Ps2FundoArquivo(w, h, pos, alvo, larga != 0, pal, idx, z);
    }

    // ------------------------------------------------------------------ o Blender

    /// <summary>
    /// A matriz do mundo da câmera do Blender (as linhas de uma 4x4 de vetor-coluna): a inversa da world_view, nos eixos
    /// do Blender. Com o vetor-linha, <c>v_vista = (v - pos) · R</c> (R = o 3x3 da world_view), então
    /// <c>v = R · v_vista + pos</c> no vetor-coluna: a coluna c de R é o eixo c da câmera no mundo (x = direita, y = cima,
    /// z = para trás; a câmera olha para -Z, como a do Blender). Cada eixo e a posição vão da engine (x, y, z) para o
    /// Blender (x, -z, y).
    /// </summary>
    public static double[][] MatrizCameraBlender(Vector3 pos, Vector3 alvo)
    {
        double[] wv = WorldView(pos, alvo);
        static (double X, double Y, double Z) B(double x, double y, double z) => (x, -z, y);
        var eixo = new (double X, double Y, double Z)[3];
        for (int c = 0; c < 3; c++) eixo[c] = B(wv[c], wv[4 + c], wv[8 + c]);
        var p = B(pos.X, pos.Y, pos.Z);
        return
        [
            [eixo[0].X, eixo[1].X, eixo[2].X, p.X],
            [eixo[0].Y, eixo[1].Y, eixo[2].Y, p.Y],
            [eixo[0].Z, eixo[1].Z, eixo[2].Z, p.Z],
            [0, 0, 0, 1],
        ];
    }

    /// <summary>
    /// O pixel_aspect do Blender (x, y). O Blender (sensor_fit VERTICAL) mantém o ângulo vertical e abre o horizontal pela
    /// razão (640 · px) / (448 · py): tan(meio horizontal) = 0,328125 · 640 · px / (448 · py).
    /// <list type="bullet">
    /// <item>4:3: 0,328125 · 640 · 14 / (448 · 15) = 0,328125 · 4/3 = 0,4375 (o da engine: 320 / 2048 · 3 · 0,93333);</item>
    /// <item>16:9: 0,328125 · 640 · 56 / (448 · 45) = 0,328125 · 16/9 = 0,583333 (o da engine: 320 / 2048 · 3 · 1,244444).</item>
    /// </list>
    /// </summary>
    public static (int X, int Y) PixelAspect(bool telaLarga) => telaLarga ? (56, 45) : (14, 15);

    /// <summary>
    /// O deslocamento da lente (shift_x, shift_y) que põe o centro do pixel do Blender no ponto inteiro da engine. O Blender
    /// amostra o pixel i no meio (i + 0,5) e a engine no ponto i; a lente anda meio pixel para a esquerda e meio para cima.
    /// No sensor_fit VERTICAL o shift é medido em <c>ycor · 448</c> (ycor = py / px; o Blender e o Cycles fazem a mesma
    /// conta): meio pixel na horizontal = -0,5 / (ycor · 448); na vertical uma linha mede ycor, então +0,5 / 448.
    /// </summary>
    public static (double X, double Y) DeslocamentoLente(bool telaLarga)
    {
        (int px, int py) = PixelAspect(telaLarga);
        double ycor = (double)py / px;
        return (-0.5 / (ycor * Altura), 0.5 / Altura);
    }

    /// <summary>
    /// O script do Blender (sem janela). O config (JSON) traz a cena, as saídas, a matriz da câmera, o pixel_aspect, o
    /// deslocamento da lente e o modo de conferência. O .blend vem aberto pela linha de comando (com <c>--disable-autoexec</c>:
    /// os scripts do arquivo não rodam) e renderiza no motor dele; o .glb/.gltf entra numa cena vazia e vai no Cycles (ou no
    /// EEVEE, se o Cycles não existir). Grava o PNG e os triângulos de todas as malhas visíveis no render (avaliadas, com
    /// os modificadores e as instâncias), no mundo e nos eixos da engine: float32 × 9 por triângulo, little-endian.
    /// </summary>
    public const string ScriptBlender = """
import bpy, sys, os, json, math
import numpy as np
from mathutils import Matrix

def log(*a):
    print('FUNDO', *a, flush=True)

cfg = json.load(open(sys.argv[sys.argv.index('--') + 1], encoding='utf-8'))
cena = cfg['cena']
ext = os.path.splitext(cena)[1].lower()

def por_motor(scene, nomes):
    for n in nomes:
        try:
            scene.render.engine = n
            return n
        except TypeError:
            pass
    return scene.render.engine

if ext == '.blend':
    try:
        bpy.ops.file.find_missing_files(directory=os.path.dirname(bpy.data.filepath))
    except Exception as e:
        log('AVISO texturas', e)
    scene = bpy.context.scene
    motor = scene.render.engine
else:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=cena)
    scene = bpy.context.scene
    motor = por_motor(scene, ['CYCLES', 'BLENDER_EEVEE_NEXT', 'BLENDER_EEVEE'])
    if motor == 'CYCLES':
        scene.cycles.samples = int(cfg['amostras'])
        try:
            scene.cycles.use_denoising = not cfg['conferir']
        except Exception:
            pass
    if not any(o.type == 'LIGHT' for o in scene.objects):
        sol = bpy.data.lights.new('FundoSol', 'SUN')
        sol.energy = 3.0
        ob = bpy.data.objects.new('FundoSol', sol)
        ob.rotation_euler = (math.radians(50), math.radians(10), math.radians(30))
        scene.collection.objects.link(ob)
    if scene.world is None:
        scene.world = bpy.data.worlds.new('FundoMundo')
    try:
        scene.world.use_nodes = True
    except Exception:
        pass
    nos = scene.world.node_tree.nodes if scene.world.node_tree is not None else []
    fundo = next((n for n in nos if n.type == 'BACKGROUND'), None)
    if fundo is not None:
        fundo.inputs[0].default_value = (0.25, 0.27, 0.3, 1.0)
        fundo.inputs[1].default_value = 1.0
    try:
        scene.view_settings.view_transform = 'Standard'
    except TypeError:
        pass

cam_d = bpy.data.cameras.new('FundoCamera')
cam_d.type = 'PERSP'
cam_d.sensor_fit = 'VERTICAL'
cam_d.angle_y = float(cfg['angulo_y'])
cam_d.clip_start = float(cfg['perto'])
cam_d.clip_end = float(cfg['longe'])
cam_d.shift_x = float(cfg['shift_x'])
cam_d.shift_y = float(cfg['shift_y'])
cam = bpy.data.objects.new('FundoCamera', cam_d)
scene.collection.objects.link(cam)
cam.matrix_world = Matrix(cfg['matriz'])
scene.camera = cam

r = scene.render
r.resolution_x = int(cfg['largura'])
r.resolution_y = int(cfg['altura'])
r.resolution_percentage = 100
r.pixel_aspect_x = float(cfg['pixel_x'])
r.pixel_aspect_y = float(cfg['pixel_y'])
r.use_border = False
r.film_transparent = bool(cfg['conferir'])
r.image_settings.file_format = 'PNG'
r.image_settings.color_mode = 'RGBA'
r.image_settings.color_depth = '8'
r.filepath = cfg['png']
bpy.context.view_layer.update()
log('MOTOR', motor)
bpy.ops.render.render(write_still=True)

dg = bpy.context.evaluated_depsgraph_get()
tipos = {'MESH', 'CURVE', 'SURFACE', 'META', 'FONT'}
total = 0
with open(cfg['tris'], 'wb') as saida:
    for inst in dg.object_instances:
        ob = inst.object
        if ob.type not in tipos:
            continue
        orig = ob.original
        if orig.hide_render:
            continue
        if not inst.is_instance and not orig.visible_get():
            continue
        try:
            me = ob.to_mesh()
        except RuntimeError:
            continue
        if me is None:
            continue
        me.calc_loop_triangles()
        nt = len(me.loop_triangles)
        nv = len(me.vertices)
        if nt == 0 or nv == 0:
            ob.to_mesh_clear()
            continue
        co = np.empty(nv * 3, dtype=np.float32)
        me.vertices.foreach_get('co', co)
        idx = np.empty(nt * 3, dtype=np.int32)
        me.loop_triangles.foreach_get('vertices', idx)
        ob.to_mesh_clear()
        m = np.array(inst.matrix_world, dtype=np.float64)
        w = co.reshape(-1, 3).astype(np.float64) @ m[:3, :3].T + m[:3, 3]
        # o Blender (x, y, z) volta para a engine (x, z, -y)
        e = np.stack([w[:, 0], w[:, 2], -w[:, 1]], axis=1).astype('<f4')
        saida.write(e[idx].tobytes())
        total += nt
log('TRIS', total)
log('OK')
""";

    /// <summary>A pasta dos temporários (regra 28: <c><TEMP_DIR>/he17</c> quando o D: existe).</summary>
    public static string PastaTemporaria()
    {
        string raiz = Path.Combine(Path.GetTempPath(), "PSX_TEMP_he17");
        string p = Path.Combine(raiz, "fundo_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(p);
        return p;
    }

    /// <summary>
    /// Renderiza a cena no Blender com a câmera da engine. Devolve o PNG, os triângulos e o motor; <paramref name="log"/>
    /// recebe as linhas FUNDO do Blender.
    /// </summary>
    public static (string Png, List<Ps2FundoTriangulo> Tris, string Motor) RenderizarNoBlender(string cena, Vector3 pos, Vector3 alvo, bool telaLarga,
        string pasta, bool conferir = false, int amostras = 64, Action<string>? log = null)
    {
        if (!File.Exists(cena)) throw new ArgumentException($"a cena não existe: {cena}");
        string ext = Path.GetExtension(cena).ToLowerInvariant();
        if (ext is not (".blend" or ".glb" or ".gltf")) throw new ArgumentException($"a cena precisa ser .blend, .glb ou .gltf (veio {ext})");
        string blender = SpriteRender3d.AcharBlender() ?? throw new InvalidOperationException("o Blender não está instalado (blender.org; ou ponha o caminho em PS1_BLENDER)");
        string script = Path.Combine(pasta, "fundo_blender.py");
        File.WriteAllText(script, ScriptBlender, new UTF8Encoding(false));
        string png = Path.Combine(pasta, "render.png"), tris = Path.Combine(pasta, "tris.bin"), cfg = Path.Combine(pasta, "config.json");
        (int px, int py) = PixelAspect(telaLarga);
        (double sx, double sy) = DeslocamentoLente(telaLarga);
        File.WriteAllText(cfg, JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["cena"] = Path.GetFullPath(cena),
            ["png"] = png,
            ["tris"] = tris,
            ["matriz"] = MatrizCameraBlender(pos, alvo),
            ["angulo_y"] = 2 * Math.Atan(TanMeioVertical),
            ["perto"] = Perto,
            ["longe"] = Longe,
            ["shift_x"] = sx,
            ["shift_y"] = sy,
            ["pixel_x"] = px,
            ["pixel_y"] = py,
            ["largura"] = Largura,
            ["altura"] = Altura,
            ["conferir"] = conferir,
            ["amostras"] = amostras,
        }));
        var psi = new ProcessStartInfo(blender) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        var argumentos = ext == ".blend"
            ? new[] { "-b", "--disable-autoexec", Path.GetFullPath(cena), "--python", script, "--", cfg }
            : new[] { "-b", "--factory-startup", "--python", script, "--", cfg };
        foreach (string a in argumentos) psi.ArgumentList.Add(a);
        using Process p = Process.Start(psi) ?? throw new InvalidOperationException("o Blender não abriu");
        Task<string> err = p.StandardError.ReadToEndAsync();
        string saida = p.StandardOutput.ReadToEnd();
        if (!p.WaitForExit(TimeSpan.FromMinutes(60)))
        {
            p.Kill(true);
            throw new InvalidOperationException("o Blender passou de 60 minutos");
        }
        var linhas = saida.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("FUNDO", StringComparison.Ordinal)).ToList();
        foreach (string l in linhas) log?.Invoke(l);
        if (p.ExitCode != 0 || !linhas.Contains("FUNDO OK") || !File.Exists(png) || !File.Exists(tris))
            throw new InvalidOperationException("o Blender falhou: " + string.Concat((saida + err.Result).TakeLast(800)));
        string motor = linhas.Where(l => l.StartsWith("FUNDO MOTOR ", StringComparison.Ordinal)).Select(l => l["FUNDO MOTOR ".Length..]).LastOrDefault() ?? "?";
        return (png, LerTriangulos(tris), motor);
    }

    /// <summary>Os triângulos do Blender: float32 × 9 por triângulo (A, B, C), little-endian, nos eixos da engine.</summary>
    public static List<Ps2FundoTriangulo> LerTriangulos(string arquivo)
    {
        byte[] b = File.ReadAllBytes(arquivo);
        if (b.Length % 36 != 0) throw new InvalidDataException($"o arquivo de triângulos tem {b.Length} bytes (não é múltiplo de 36)");
        var o = new List<Ps2FundoTriangulo>(b.Length / 36);
        for (int i = 0; i < b.Length; i += 36)
        {
            Vector3 V(int k) => new(BitConverter.ToSingle(b, i + k), BitConverter.ToSingle(b, i + k + 4), BitConverter.ToSingle(b, i + k + 8));
            o.Add(new Ps2FundoTriangulo(V(0), V(12), V(24)));
        }
        return o;
    }

    /// <summary>
    /// O <c>ps1cli ps2 fundo</c>: renderiza a cena com a câmera da engine, desenha o Z, reduz a imagem e grava
    /// <c>&lt;projeto&gt;/disco/FUNDOS/&lt;nome&gt;.FND</c> e o <c>&lt;projeto&gt;/fundos/&lt;nome&gt;_256.png</c> (a imagem reduzida, para o
    /// Studio; fora do disco/, que vai inteiro para a ISO).
    /// </summary>
    public static Ps2FundoResultado Gerar(string projeto, string cena, Vector3 pos, Vector3 alvo, string nome, bool telaLarga, Action<string>? log = null)
    {
        var relogio = Stopwatch.StartNew();
        if (!Directory.Exists(projeto)) throw new ArgumentException($"o projeto não existe: {projeto}");
        nome = nome.ToUpperInvariant();
        if (nome.Length is < 1 or > 8 || nome.Any(c => !(c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')))
            throw new ArgumentException($"o nome \"{nome}\" não vale no disco (de 1 a 8 letras, números ou _)");
        Olhar(pos, alvo);
        string pasta = PastaTemporaria();
        try
        {
            (string png, List<Ps2FundoTriangulo> tris, string motor) = RenderizarNoBlender(cena, pos, alvo, telaLarga, pasta, log: log);
            ImagemRgba im = ImagemRgba.Abrir(png);
            if (im.Largura != Largura || im.Altura != Altura) throw new InvalidDataException($"o Blender gravou {im.Largura}x{im.Altura} (eram {Largura}x{Altura})");
            ushort[] z = ZParaU16(RasterizarZ(tris, pos, alvo, telaLarga));
            (uint[] paleta, byte[] idx, ImagemRgba previa) = Reduzir256(im);
            string dir = Path.Combine(projeto, "disco", "FUNDOS");
            // a prévia fica em fundos/, fora do disco/ (tudo o que está em disco/ vai para a ISO)
            string arq = Path.Combine(dir, nome + ".FND"), prev = Path.Combine(projeto, "fundos", nome + "_256.png");
            Directory.CreateDirectory(Path.GetDirectoryName(prev)!);
            int zBytes = Escrever(arq, new Ps2FundoArquivo(Largura, Altura, pos, alvo, telaLarga, paleta, idx, z));
            previa.GravarPng(prev);
            return new Ps2FundoResultado(arq, prev, new FileInfo(arq).Length, zBytes, Cobertura(z), tris.Count, motor, relogio.Elapsed);
        }
        finally
        {
            try { Directory.Delete(pasta, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    // ------------------------------------------------------------------ a conferência (ps1cli ps2 fundo --conferir)

    /// <summary>O cubo da conferência: o centro em (0, 1, 0), 2 m de lado (de 0 a 2 m de altura).</summary>
    public static List<Ps2FundoTriangulo> Cubo(Vector3 centro, float meio)
    {
        var v = new Vector3[8];
        for (int i = 0; i < 8; i++) v[i] = centro + new Vector3((i & 1) != 0 ? meio : -meio, (i & 2) != 0 ? meio : -meio, (i & 4) != 0 ? meio : -meio);
        int[] f = CuboIndices;
        var o = new List<Ps2FundoTriangulo>();
        for (int i = 0; i < f.Length; i += 3) o.Add(new Ps2FundoTriangulo(v[f[i]], v[f[i + 1]], v[f[i + 2]]));
        return o;
    }

    // as 6 faces (2 triângulos cada), anti-horárias vistas de fora; o canto i tem x = bit 0, y = bit 1, z = bit 2
    private static readonly int[] CuboIndices =
    [
        0, 2, 3, 0, 3, 1, // -z
        4, 5, 7, 4, 7, 6, // +z
        0, 4, 6, 0, 6, 2, // -x
        1, 3, 7, 1, 7, 5, // +x
        0, 1, 5, 0, 5, 4, // -y
        2, 6, 7, 2, 7, 3, // +y
    ];

    /// <summary>Um .gltf mínimo (o buffer dentro, em base64) com a malha dada, nos eixos da engine (os mesmos do glTF).</summary>
    public static string Gltf(IReadOnlyList<Ps2FundoTriangulo> tris)
    {
        var pos = new List<Vector3>();
        foreach (Ps2FundoTriangulo t in tris)
        {
            pos.Add(t.A);
            pos.Add(t.B);
            pos.Add(t.C);
        }
        var buf = new byte[pos.Count * 12];
        for (int i = 0; i < pos.Count; i++)
        {
            BitConverter.TryWriteBytes(buf.AsSpan(i * 12), pos[i].X);
            BitConverter.TryWriteBytes(buf.AsSpan(i * 12 + 4), pos[i].Y);
            BitConverter.TryWriteBytes(buf.AsSpan(i * 12 + 8), pos[i].Z);
        }
        Vector3 mn = pos.Aggregate(Vector3.Min), mx = pos.Aggregate(Vector3.Max);
        string F(float v) => v.ToString("R", CultureInfo.InvariantCulture);
        return "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0,\"name\":\"cubo\"}],"
             + "\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0}}]}],"
             + $"\"accessors\":[{{\"bufferView\":0,\"componentType\":5126,\"count\":{pos.Count},\"type\":\"VEC3\",\"min\":[{F(mn.X)},{F(mn.Y)},{F(mn.Z)}],\"max\":[{F(mx.X)},{F(mx.Y)},{F(mx.Z)}]}}],"
             + $"\"bufferViews\":[{{\"buffer\":0,\"byteOffset\":0,\"byteLength\":{buf.Length}}}],"
             + $"\"buffers\":[{{\"byteLength\":{buf.Length},\"uri\":\"data:application/octet-stream;base64,{Convert.ToBase64String(buf)}\"}}]}}";
    }

    /// <summary>
    /// A conferência: um cubo num .gltf, renderizado no Blender (fundo transparente) e desenhado no Z pelo rasterizador,
    /// com a mesma câmera, na tela 4:3 e na 16:9. Compara a silhueta (alfa ≥ 128 na imagem; Z &gt; 0 no rasterizador).
    /// Os triângulos que o Blender devolve também são conferidos contra os do cubo (o caminho dos eixos de volta).
    /// </summary>
    public static List<Ps2FundoConferencia> Conferir(Action<string>? log = null)
    {
        var pos = new Vector3(3.0f, 2.5f, 4.5f);
        var alvo = new Vector3(0.0f, 1.0f, 0.0f);
        List<Ps2FundoTriangulo> cubo = Cubo(new Vector3(0, 1, 0), 1);
        string pasta = PastaTemporaria();
        var o = new List<Ps2FundoConferencia>();
        try
        {
            string cena = Path.Combine(pasta, "cubo.gltf");
            File.WriteAllText(cena, Gltf(cubo), new UTF8Encoding(false));
            foreach (bool larga in new[] { false, true })
            {
                string sub = Path.Combine(pasta, larga ? "larga" : "normal");
                Directory.CreateDirectory(sub);
                (string png, List<Ps2FundoTriangulo> tris, _) = RenderizarNoBlender(cena, pos, alvo, larga, sub, conferir: true, amostras: 32, log: log);
                if (tris.Count != cubo.Count) throw new InvalidDataException($"o Blender devolveu {tris.Count} triângulos (o cubo tem {cubo.Count})");
                // os cantos que voltam do Blender têm de ser os do cubo (a conversão dos eixos de ida e de volta)
                var cantos = cubo.SelectMany(t => new[] { t.A, t.B, t.C }).ToList();
                foreach (Vector3 c in tris.SelectMany(t => new[] { t.A, t.B, t.C }))
                    if (!cantos.Any(k => Vector3.Distance(k, c) < 1e-4f)) throw new InvalidDataException($"o canto {c} do Blender não é do cubo");
                ImagemRgba im = ImagemRgba.Abrir(png);
                if (im.Largura != Largura || im.Altura != Altura) throw new InvalidDataException($"o Blender gravou {im.Largura}x{im.Altura}");
                uint[] z = RasterizarZ(tris, pos, alvo, larga);
                o.Add(Comparar(im, z, larga));
            }
            return o;
        }
        finally
        {
            try { Directory.Delete(pasta, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Compara a silhueta da imagem (alfa ≥ 128) com a do Z (&gt; 0).</summary>
    public static Ps2FundoConferencia Comparar(ImagemRgba im, uint[] z, bool telaLarga)
    {
        int conc = 0, soIm = 0, soZ = 0, uniao = 0, inter = 0;
        int ix0 = int.MaxValue, iy0 = int.MaxValue, ix1 = -1, iy1 = -1, zx0 = int.MaxValue, zy0 = int.MaxValue, zx1 = -1, zy1 = -1;
        for (int j = 0; j < Altura; j++)
            for (int i = 0; i < Largura; i++)
            {
                int k = j * Largura + i;
                bool a = im.Px[k].A >= 128, b = z[k] > 0;
                if (a == b) conc++;
                if (a && !b) soIm++;
                if (b && !a) soZ++;
                if (a || b) uniao++;
                if (a && b) inter++;
                if (a)
                {
                    ix0 = Math.Min(ix0, i); iy0 = Math.Min(iy0, j); ix1 = Math.Max(ix1, i); iy1 = Math.Max(iy1, j);
                }
                if (b)
                {
                    zx0 = Math.Min(zx0, i); zy0 = Math.Min(zy0, j); zx1 = Math.Max(zx1, i); zy1 = Math.Max(zy1, j);
                }
            }
        return new Ps2FundoConferencia(telaLarga, Largura * Altura, conc, soIm, soZ, uniao, inter,
            ix1 < 0 ? null : (ix0, iy0, ix1, iy1), zx1 < 0 ? null : (zx0, zy0, zx1, zy1));
    }
}
