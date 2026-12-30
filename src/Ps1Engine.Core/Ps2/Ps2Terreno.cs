using System.Globalization;
using System.Numerics;
using System.Text;
using SkiaSharp;

namespace Ps1Engine.Core.Ps2;

/// <summary>O terreno pronto para o jogo: a grade de Lado x Lado vértices, as alturas (m) e as cores (0..1, com a luz).</summary>
public sealed record Ps2TerrenoDados(int Lado, float Tamanho, float[] Altura, Vector3[] Cor, string Origem);

/// <summary>
/// O terreno do jogo de PS2 a partir de um mapa de altura: <c>assets/terreno/altura.png</c> (claro = alto; a imagem é
/// lida em tons de cinza, qualquer tamanho) e, se tiver, <c>assets/terreno/cor.png</c> (a cor de cada ponto; sem ela, a
/// cor vem da altura: grama embaixo, terra no meio, pedra em cima). A grade tem <see cref="Ps2ProjetoInfo.TerrenoLado"/>
/// vértices por lado (até 65: 64 x 64 células, 8192 triângulos), <see cref="Ps2ProjetoInfo.TerrenoTamanho"/> metros de
/// lado e vai de 0 a <see cref="Ps2ProjetoInfo.TerrenoAltura"/> metros de altura. A luz (uma direção fixa, de cima) vai
/// pronta nas cores dos vértices, como no PS1. Gera <c>src/terreno_ia.c</c> (ver engines/ps2/modelo3d/src/terreno.h).
/// </summary>
public static class Ps2Terreno
{
    public const string Pasta = "terreno";
    public const string ArquivoAltura = "altura.png";
    public const string ArquivoCor = "cor.png";
    /// <summary>O TERR_MAX_LADO do terreno.h.</summary>
    public const int LadoMax = 65;

    /// <summary>O mapa de altura do projeto, ou null.</summary>
    public static string? Fonte(string projectDir)
    {
        string a = Path.Combine(projectDir, "assets", Pasta, ArquivoAltura);
        return File.Exists(a) ? a : null;
    }

    /// <summary>Lê o mapa de altura (e a cor) e monta a grade; null se o projeto não tem terreno ou a imagem não abre.</summary>
    public static Ps2TerrenoDados? Ler(string projectDir, List<string> problemas)
    {
        string? arq = Fonte(projectDir);
        if (arq == null) return null;
        Ps2ProjetoInfo info = Ps2Projeto.Info(projectDir) ?? new Ps2ProjetoInfo();
        int lado = Math.Clamp(info.TerrenoLado, 2, LadoMax);
        float tamanho = info.TerrenoTamanho > 0 ? info.TerrenoTamanho : 64f, alto = info.TerrenoAltura >= 0 ? info.TerrenoAltura : 8f;
        if (lado != info.TerrenoLado) problemas.Add($"ps2projeto.json: \"terrenoLado\" {info.TerrenoLado} vai como {lado} (de 2 a {LadoMax}).");
        using SKBitmap? bmp = SKBitmap.Decode(arq);
        if (bmp == null)
        {
            problemas.Add($"O mapa de altura {ArquivoAltura} não abre: o jogo fica com o chão de xadrez.");
            return null;
        }
        string corArq = Path.Combine(Path.GetDirectoryName(arq)!, ArquivoCor);
        using SKBitmap? cor = File.Exists(corArq) ? SKBitmap.Decode(corArq) : null;
        if (File.Exists(corArq) && cor == null) problemas.Add($"A imagem de cor {ArquivoCor} não abre: a cor vem da altura.");
        var h = new float[lado * lado];
        for (int z = 0; z < lado; z++)
            for (int x = 0; x < lado; x++)
            {
                SKColor c = Amostra(bmp, x / (float)(lado - 1), z / (float)(lado - 1));
                h[z * lado + x] = (0.299f * c.Red + 0.587f * c.Green + 0.114f * c.Blue) / 255f * alto;
            }
        float celula = tamanho / (lado - 1);
        Vector3 luz = Vector3.Normalize(new Vector3(0.4f, 1f, 0.3f));
        var cores = new Vector3[lado * lado];
        for (int z = 0; z < lado; z++)
            for (int x = 0; x < lado; x++)
            {
                float A(int i, int k) => h[Math.Clamp(k, 0, lado - 1) * lado + Math.Clamp(i, 0, lado - 1)];
                // a normal pelas diferenças centrais (Y para cima)
                Vector3 n = Vector3.Normalize(new Vector3(A(x - 1, z) - A(x + 1, z), 2 * celula, A(x, z - 1) - A(x, z + 1)));
                float sombra = 0.45f + 0.55f * Math.Max(0f, Vector3.Dot(n, luz));
                Vector3 baseCor;
                if (cor != null)
                {
                    SKColor c = Amostra(cor, x / (float)(lado - 1), z / (float)(lado - 1));
                    baseCor = new Vector3(c.Red, c.Green, c.Blue) / 255f;
                }
                else baseCor = CorDaAltura(alto > 0 ? h[z * lado + x] / alto : 0f);
                cores[z * lado + x] = Vector3.Clamp(baseCor * sombra, Vector3.Zero, Vector3.One);
            }
        return new Ps2TerrenoDados(lado, tamanho, h, cores, arq);
    }

    /// <summary>A cor pela altura (0 = embaixo, 1 = no alto): grama, terra, pedra.</summary>
    public static Vector3 CorDaAltura(float t)
    {
        Vector3 grama = new(0.25f, 0.55f, 0.2f), terra = new(0.55f, 0.42f, 0.25f), pedra = new(0.7f, 0.7f, 0.72f);
        t = Math.Clamp(t, 0f, 1f);
        return t < 0.5f ? Vector3.Lerp(grama, terra, t * 2) : Vector3.Lerp(terra, pedra, (t - 0.5f) * 2);
    }

    /// <summary>O ponto (u, v) de 0 a 1 da imagem, com a média bilinear dos 4 pixels em volta (a linha 0 é -Z).</summary>
    private static SKColor Amostra(SKBitmap b, float u, float v)
    {
        float fx = u * (b.Width - 1), fy = v * (b.Height - 1);
        int x0 = (int)fx, y0 = (int)fy, x1 = Math.Min(x0 + 1, b.Width - 1), y1 = Math.Min(y0 + 1, b.Height - 1);
        float ax = fx - x0, ay = fy - y0;
        SKColor c00 = b.GetPixel(x0, y0), c10 = b.GetPixel(x1, y0), c01 = b.GetPixel(x0, y1), c11 = b.GetPixel(x1, y1);
        byte M(byte p, byte q, byte r, byte s) => (byte)Math.Round((p * (1 - ax) + q * ax) * (1 - ay) + (r * (1 - ax) + s * ax) * ay);
        return new SKColor(M(c00.Red, c10.Red, c01.Red, c11.Red), M(c00.Green, c10.Green, c01.Green, c11.Green), M(c00.Blue, c10.Blue, c01.Blue, c11.Blue));
    }

    /// <summary>A altura do chão em (x, z) do jogo: a mesma conta do Terreno_Altura (o triângulo desenhado).</summary>
    public static float Altura(Ps2TerrenoDados d, float x, float z)
    {
        int n = d.Lado;
        float c = d.Tamanho / (n - 1);
        float fx = Math.Clamp((x + 0.5f * d.Tamanho) / c, 0, n - 1), fz = Math.Clamp((z + 0.5f * d.Tamanho) / c, 0, n - 1);
        int ix = Math.Min((int)fx, n - 2), iz = Math.Min((int)fz, n - 2);
        float u = fx - ix, v = fz - iz;
        float a = d.Altura[iz * n + ix], b = d.Altura[iz * n + ix + 1], cc = d.Altura[(iz + 1) * n + ix + 1], dd = d.Altura[(iz + 1) * n + ix];
        return u >= v ? a + (b - a) * u + (cc - b) * v : a + (cc - dd) * u + (dd - a) * v;
    }

    private static string N(float v) => v.ToString("0.0###", CultureInfo.InvariantCulture) + "f";

    /// <summary>O número como o C lê do terreno_ia.c (as 4 casas que o <see cref="Codigo"/> grava).</summary>
    public static float ComoNoC(float v) => float.Parse(v.ToString("0.0###", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    /// <summary>O C do terreno (o terreno_ia.c); vazio sem terreno.</summary>
    public static string Codigo(Ps2TerrenoDados? d)
    {
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Terreno): o terreno do mapa de altura (assets/terreno). Não edite. */\n");
        sb.Append("#include \"terreno_ia.h\"\n\n");
        if (d == null)
        {
            sb.Append("const int g_TerrLado = 0;\nconst float g_TerrTamanho = 0.0f;\nconst float g_TerrAltura[1] = {0};\nconst float g_TerrCor[1] = {0};\n");
            return sb.ToString();
        }
        sb.Append(CultureInfo.InvariantCulture, $"const int g_TerrLado = {d.Lado};\nconst float g_TerrTamanho = {N(d.Tamanho)};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const float g_TerrAltura[{d.Altura.Length}] = {{");
        sb.Append(string.Join(",", d.Altura.Select(N)));
        sb.Append("};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const float g_TerrCor[{d.Cor.Length * 3}] = {{");
        sb.Append(string.Join(",", d.Cor.Select(c => $"{N(c.X)},{N(c.Y)},{N(c.Z)}")));
        sb.Append("};\n");
        return sb.ToString();
    }

    /// <summary>
    /// O mapa de altura de teste (o mesmo do gate ps2): 64x64, um morro redondo de raio 6 m em (0, +10) m num terreno de
    /// 32 m, na frente da câmera; o resto em 0 (o jogador começa no plano). Use com tamanho 32, altura 4 e lado 33.
    /// </summary>
    public static void MorroDeTeste(string arquivo)
    {
        using var bmp = new SKBitmap(64, 64);
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                double dx = (x / 63.0 - 0.5) * 32.0, dz = (y / 63.0 - 0.5) * 32.0 - 10.0;
                byte v = (byte)Math.Clamp((int)(255 * (1.0 - Math.Sqrt(dx * dx + dz * dz) / 6.0)), 0, 255);
                bmp.SetPixel(x, y, new SKColor(v, v, v));
            }
        Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(arquivo, png.ToArray());
    }

    /// <summary>
    /// Gera <c>src/terreno_ia.c</c>; devolve os triângulos do terreno (0 = sem terreno, o chão de xadrez). Com
    /// <paramref name="oclusao"/> (a tabela da oclusão do terreno, DT-200: o <see cref="Ps2Oclusao.CTerreno"/>), ela vai
    /// no fim, se o terreno_ia.h do projeto a declara (uma engine antiga não declara: o jogo só fica sem ela).
    /// </summary>
    public static int Gerar(string projectDir, List<string> problemas, string? oclusao = null)
    {
        Ps2TerrenoDados? d = Ler(projectDir, problemas);
        string c = Codigo(d);
        string hdr = Ps2Projeto.ResolverHeader(projectDir, "terreno_ia.h") ?? Path.Combine(projectDir, "src", "terreno_ia.h");
        if (File.Exists(hdr) && File.ReadAllText(hdr).Contains("Ps2OclusaoTerrIa", StringComparison.Ordinal))
            c += d != null && oclusao != null ? oclusao : Ps2Oclusao.CTerreno([]);
        File.WriteAllText(Path.Combine(projectDir, "src", "terreno_ia.c"), c);
        return d == null ? 0 : (d.Lado - 1) * (d.Lado - 1) * 2;
    }
}
