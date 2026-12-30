using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using SkiaSharp;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// 30/10: a biblioteca de modelos (biblioteca/pacotes): o modelo do artista vira prefab cortado, em pé na origem, com a
/// textura reduzida; posto num projeto, a textura vira uma TIM só (mesmo pondo de novo) e o pacote sem licença comercial
/// é recusado.
/// </summary>
public sealed class BibliotecaModelosTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "bibmod_" + Guid.NewGuid().ToString("N"));

    public BibliotecaModelosTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // o antivírus segurando um arquivo: a pasta temporária fica
        }
    }

    /// <summary>Um OBJ com textura: uma grade de n x n quadrados de 2 m de lado, 1 m acima do chão e fora do centro, com
    /// a UV repetindo 2 vezes (de 0 a 2) e uma imagem de 256 px.</summary>
    private string Obj(int n)
    {
        string pasta = Path.Combine(_dir, "origem");
        Directory.CreateDirectory(pasta);
        using (var bmp = new SKBitmap(256, 256))
        {
            for (int y = 0; y < 256; y++) for (int x = 0; x < 256; x++) bmp.SetPixel(x, y, new SKColor((byte)x, (byte)y, 90));
            using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(pasta, "grade.png"), png.ToArray());
        }
        File.WriteAllText(Path.Combine(pasta, "grade.mtl"), "newmtl m\nKd 1 1 1\nmap_Kd grade.png\n");
        var s = new System.Text.StringBuilder("mtllib grade.mtl\nusemtl m\n");
        for (int j = 0; j <= n; j++)
        {
            for (int i = 0; i <= n; i++)
            {
                s.Append(System.Globalization.CultureInfo.InvariantCulture, $"v {5 + 2.0 * i / n} {1 + 2.0 * j / n} 3\n");
                s.Append(System.Globalization.CultureInfo.InvariantCulture, $"vt {2.0 * i / n} {2.0 * j / n}\n");
            }
        }
        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
            {
                int a = j * (n + 1) + i + 1, b = a + 1, c = a + n + 2, d = a + n + 1;
                s.Append(System.Globalization.CultureInfo.InvariantCulture, $"f {a}/{a} {b}/{b} {c}/{c}\nf {a}/{a} {c}/{c} {d}/{d}\n");
            }
        }
        string arq = Path.Combine(pasta, "grade.obj");
        File.WriteAllText(arq, s.ToString());
        return arq;
    }

    [Fact]
    public void ImportaCortadoEmPeComATexturaReduzida()
    {
        string pacote = Path.Combine(_dir, "pacotes", "Teste");
        var avisos = new List<string>();
        ModeloBiblioteca m = BibliotecaModelos.Importar(Obj(10), pacote, "grade", 60, null, avisos);
        Assert.True(m.Triangulos <= 60, $"{m.Triangulos} triângulos");
        Assert.InRange(m.Tamanho.X, 1.9f, 2.1f);
        Assert.InRange(m.Tamanho.Y, 1.9f, 2.1f);

        List<SceneObject> objs = SceneFile.Load(m.Arquivo);
        var pts = objs.SelectMany(o => o.Mesh.Positions.Select(p => p + o.Position)).ToList();
        Assert.InRange(pts.Max(p => p.Y), -1e-3f, 1e-3f);           // a base no chão (Y do PS1 para baixo)
        Assert.InRange(pts.Min(p => p.X) + pts.Max(p => p.X), -1e-3f, 1e-3f); // o centro em X no 0
        // a UV que repetia 2 vezes voltou para 0..1 em cada triângulo (cada quadrado cabe numa repetição)
        Assert.All(objs.SelectMany(o => o.Mesh.Triangles), t =>
        {
            Assert.NotNull(t.Uv);
            foreach (Vector2 q in new[] { t.Uv!.Value.A, t.Uv.Value.B, t.Uv.Value.C }) Assert.InRange(q.X, -1e-3f, 1.001f);
        });
        string png = Directory.GetFiles(Path.Combine(pacote, BibliotecaModelos.TexturasFolder)).Single();
        using SKBitmap img = SKBitmap.Decode(png);
        Assert.Equal(ModelTextureImport.MaxSide, img.Width);
    }

    [Fact]
    public void PoeNoProjetoComUmaTimSoEGiraEmVolta()
    {
        string raiz = Path.Combine(_dir, "pacotes");
        string pacote = Path.Combine(raiz, "Teste");
        BibliotecaModelos.Importar(Obj(2), pacote, "grade", 400);
        BibliotecaModelos.GravarPacote(pacote, new BibliotecaModelos.PacoteInfo(true, "Teste, de alguém"));
        ModeloBiblioteca m = Assert.Single(BibliotecaModelos.Listar(raiz));
        Assert.Equal("Teste/grade", m.Id);

        string proj = Path.Combine(_dir, "proj");
        Directory.CreateDirectory(proj);
        Assert.Null(BibliotecaModelos.ConferirUso(proj, m, false));
        List<SceneObject> a = BibliotecaModelos.Por(proj, m, new Vector3(10, 0, 4), 90);
        List<SceneObject> b = BibliotecaModelos.Por(proj, m, new Vector3(-3, 0, 0));
        Assert.Single(TextureLibrary.Scan(proj)); // a mesma textura: uma TIM só, mesmo pondo outra vez
        Assert.Equal(a[0].Texture!.Name, b[0].Texture!.Name);
        Assert.NotEqual(a[0].Id, b[0].Id);
        Assert.Equal(90, a[0].RotationDegrees.Y, 3);
        Assert.Equal(10, a[0].Position.X, 2);
        Assert.Contains("Teste, de alguém", File.ReadAllText(Path.Combine(proj, BibliotecaModelos.CreditosArquivo)), StringComparison.Ordinal);
    }

    [Fact]
    public void ComASementeOsIdsSaoOsMesmosACadaVez()
    {
        string raiz = Path.Combine(_dir, "pacotes");
        BibliotecaModelos.Importar(Obj(2), Path.Combine(raiz, "Teste"), "grade", 400);
        ModeloBiblioteca m = Assert.Single(BibliotecaModelos.Listar(raiz));
        string proj = Path.Combine(_dir, "proj");
        Directory.CreateDirectory(proj);
        List<SceneObject> a = BibliotecaModelos.Por(proj, m, Vector3.Zero, semente: "z1#0");
        List<SceneObject> b = BibliotecaModelos.Por(proj, m, Vector3.Zero, semente: "z1#0");
        List<SceneObject> c = BibliotecaModelos.Por(proj, m, Vector3.Zero, semente: "z1#1");
        List<SceneObject> d = BibliotecaModelos.Por(proj, m, Vector3.Zero);
        Assert.Equal(a.Select(o => o.Id), b.Select(o => o.Id));
        Assert.NotEqual(a[0].Id, c[0].Id);
        Assert.NotEqual(a[0].Id, d[0].Id); // sem semente: sorteado (o Studio)
    }

    [Fact]
    public void PacoteSemLicencaComercialERecusado()
    {
        string raiz = Path.Combine(_dir, "pacotes");
        BibliotecaModelos.Importar(Obj(2), Path.Combine(raiz, "SemLicenca"), "grade", 400);
        ModeloBiblioteca m = Assert.Single(BibliotecaModelos.Listar(raiz));
        string proj = Path.Combine(_dir, "proj");
        Directory.CreateDirectory(proj);
        Assert.Contains("licença comercial", BibliotecaModelos.ConferirUso(proj, m, false), StringComparison.Ordinal);
        Assert.Null(BibliotecaModelos.ConferirUso(proj, m, true)); // aceito de propósito
    }

    [Fact]
    public void APreviaDesenhaOModelo()
    {
        string raiz = Path.Combine(_dir, "pacotes");
        BibliotecaModelos.Importar(Obj(2), Path.Combine(raiz, "Teste"), "grade", 400);
        using SKBitmap p = BibliotecaModelos.Previa(Assert.Single(BibliotecaModelos.Listar(raiz)), 64);
        var fundo = new SKColor(40, 40, 48);
        int pintados = 0;
        for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) if (p.GetPixel(x, y) != fundo) pintados++;
        Assert.True(pintados > 300, $"{pintados} pixels desenhados");
    }
}
