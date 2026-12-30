using EngineTests.Comum;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;
using SkiaSharp;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Item 60b: a foto da pessoa no lugar da imagem gerada e a Modelagem sem IA (a silhueta inflada). A foto é feita aqui
/// (um disco vermelho sobre o fundo cinza, mais largo que alto), nenhuma IA roda: o executor falso tem de ficar sem
/// chamadas.
/// </summary>
[Collection("Studio")]
public sealed class IaSilhuetaTests : IDisposable
{
    private readonly string _project = CliContractsTests.CopyGameProjectToTemp();
    private readonly string _foto = Path.Combine(Path.GetTempPath(), "foto60b_" + Guid.NewGuid().ToString("N")[..8] + ".png");

    public IaSilhuetaTests()
    {
        if (Directory.Exists(IaOrquestrador.PastaIa(_project))) Directory.Delete(IaOrquestrador.PastaIa(_project), true);
        // 400×300, fundo cinza, um disco vermelho de raio 100 no meio e uma mancha solta no canto (não pode virar objeto)
        using var bmp = new SKBitmap(400, 300);
        using (var cv = new SKCanvas(bmp))
        {
            cv.Clear(new SKColor(200, 200, 200));
            using var red = new SKPaint { Color = new SKColor(200, 30, 30), IsAntialias = true };
            cv.DrawCircle(200, 150, 100, red);
            using var white = new SKPaint { Color = SKColors.White };
            cv.DrawCircle(200, 150, 12, white); // o reflexo branco no meio: furo que tem de ser fechado
            using var dot = new SKPaint { Color = SKColors.Black };
            cv.DrawRect(5, 5, 14, 14, dot);
        }
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(_foto, png.ToArray());
    }

    public void Dispose()
    {
        try
        {
            CliContractsTests.DeleteTempProject(_project);
            File.Delete(_foto);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [Fact]
    public void ThePhotoBecomesSquareAndTheMaskKeepsOnlyTheObject()
    {
        byte[] q = IaSilhueta.FotoQuadrada(File.ReadAllBytes(_foto));
        using SKBitmap b = SKBitmap.Decode(q);
        Assert.Equal((IaSilhueta.Lado, IaSilhueta.Lado), (b.Width, b.Height));
        bool[] m = IaSilhueta.Mascara(q);
        int n = IaSilhueta.Grade, cel = m.Count(x => x);
        // o disco tem raio 100 de 400 → 128 px de 512 → 12 células de 48: ~π·12² ≈ 452 células
        Assert.InRange(cel, 380, 520);
        Assert.True(m[n / 2 * n + n / 2], "o meio (o reflexo branco) é do objeto");
        Assert.False(m[0], "a mancha do canto ficou de fora");
    }

    [Fact]
    public void WithoutAiThePhotoBecomesAClosedPillowWithTheTypeLimits()
    {
        var x = new IaExecutorFalso();
        var orq = new IaOrquestrador(_project, IaFerramentas.DoRepositorio(WorldRoomsCodegenTests.RepoRoot()), x);
        IaObjeto o = orq.DaFoto(_foto, "", IaTipo.Objeto);
        Assert.True(o.Feita(IaEtapa.Imagens));
        Assert.Equal("imagem.png", o.Imagem);
        Assert.True(File.Exists(Path.Combine(orq.PastaDo(o), "textura.png")));
        orq.ModelarSemIa(o);
        Assert.Empty(x.Chamadas);
        Assert.Equal("silhueta", o.MotorModelagem);
        Assert.True(o.Feita(IaEtapa.Modelagem));

        SceneMesh m = IaOrquestrador.LerObj(Path.Combine(orq.PastaDo(o), o.Malha), o.Nome);
        IaTipoRegra regra = orq.RegraDe(o);
        Assert.InRange(m.Triangles.Count, 8, regra.MaxFaces);
        Assert.All(m.Triangles, t => Assert.NotNull(t.Uv));
        var (min, max) = m.Bounds();
        // de pé no chão (Y para baixo: o chão é o maior Y), na altura do tipo
        Assert.Equal(0, max.Y, 3);
        Assert.Equal(o.AlturaMetros, max.Y - min.Y, 2);
        // o travesseiro: tem espessura, menor que a largura, e a frente e o verso iguais
        float largura = max.X - min.X, fundo = max.Z - min.Z;
        Assert.InRange(fundo, 0.15f * largura, 0.6f * largura);
        Assert.Equal(-min.Z, max.Z, 1);
        // fechada: toda aresta é de dois triângulos
        var arestas = new Dictionary<(int, int), int>();
        foreach (MeshTriangle t in m.Triangles)
        {
            foreach (var (a, b) in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) })
            {
                var k = (Math.Min(a, b), Math.Max(a, b));
                arestas[k] = arestas.GetValueOrDefault(k) + 1;
            }
        }
        Assert.All(arestas.Values, c => Assert.Equal(2, c));
        // a textura vem da foto: a cor do meio é o vermelho do disco
        Assert.Contains(IaPosProcesso.Pixelate(File.ReadAllBytes(Path.Combine(orq.PastaDo(o), "textura.png")), regra.TexturaLado).Pixels,
            p => p.R > 150 && p.G < 80 && p.B < 80);
    }

    [Fact]
    public void ANewPhotoInvalidatesTheOldModel()
    {
        var orq = new IaOrquestrador(_project, IaFerramentas.DoRepositorio(WorldRoomsCodegenTests.RepoRoot()), new IaExecutorFalso());
        IaObjeto o = orq.DaFoto(_foto, "Disco", IaTipo.Objeto);
        orq.ModelarSemIa(o);
        orq.UsarFoto(o, _foto);
        Assert.False(o.Feita(IaEtapa.Modelagem));
        Assert.Throws<IaException>(() => orq.Montar(o));
        // a porta tem modelagem própria: a silhueta recusa
        IaObjeto porta = orq.DaFoto(_foto, "Porta", IaTipo.Porta);
        Assert.Throws<IaException>(() => orq.ModelarSemIa(porta));
        // sem objeto na foto (tudo fundo liso)
        using var liso = new SKBitmap(64, 64);
        liso.Erase(SKColors.Gray);
        Assert.Throws<IaException>(() => IaSilhueta.Inflar(IaSilhueta.Mascara(IaSilhueta.FotoQuadrada(liso.Encode(SKEncodedImageFormat.Png, 100).ToArray()))));
    }
}
