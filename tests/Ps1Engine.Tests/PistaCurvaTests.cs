using System.Numerics;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.World;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>KC2: o traçado da pista, a curva amostrada, o C dos pontos, a malha virada para cima e a janela do Studio.</summary>
[Collection("Studio")]
public sealed class PistaCurvaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pista_" + Guid.NewGuid().ToString("N")[..8]);

    public PistaCurvaTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void TheCurvePassesThroughTheControlPointsAndTheMeshFacesUp()
    {
        PistaCurva p = PistaCurva.Oval();
        var a = p.Amostrar();
        Assert.Empty(p.Validar());
        Assert.InRange(a.Count, 40, 80);
        Assert.Equal(new PistaControle(0, -30, 12), a[0]); // a curva passa pelo 1º ponto de controle
        Assert.All(a.Zip(a.Skip(1).Append(a[0])), t => Assert.InRange(Vector2.Distance(new(t.First.X, t.First.Z), new(t.Second.X, t.Second.Z)), 1f, 6f));
        var m = p.Malha();
        Assert.Equal(2 * a.Count, m.Triangles.Count);
        Assert.All(m.Triangles, t => Assert.True(Vector3.Cross(m.Positions[t.I1] - m.Positions[t.I0], m.Positions[t.I2] - m.Positions[t.I0]).Y > 0));
        Assert.InRange(Vector3.Distance(m.Positions[0], m.Positions[1]), 11.99f, 12.01f); // a largura na chegada
        // os pedaços cabem no int16 do TMD (±32 m em volta da origem de cada um) e juntos têm todos os triângulos
        var pedacos = p.Pedacos();
        Assert.True(pedacos.Count >= 2, "a oval de 72 m não cabe num pedaço só");
        Assert.Equal(m.Triangles.Count, pedacos.Sum(x => x.Malha.Triangles.Count));
        Assert.All(pedacos, x => Assert.All(x.Malha.Positions, v => Assert.True(MathF.Abs(v.X) < 31f && MathF.Abs(v.Z) < 31f)));
        Assert.All(p.Tmds(), t => Assert.Equal(0x41, t[0])); // o TMD do PS1
        string c = p.CodigoC();
        Assert.Contains($"static const PistaPonto s_pista_pontos[{a.Count}]", c, StringComparison.Ordinal);
        Assert.Contains("{ 0, -30720, 12288 },", c, StringComparison.Ordinal); // metros para unidades (1024)
        Assert.Contains($"const Pista g_Pista = {{ s_pista_pontos, {a.Count} }};", c, StringComparison.Ordinal);
    }

    [Fact]
    public void BadTracksAreRefused()
    {
        var p = new PistaCurva { Controles = [new(0, 0, 12), new(10, 0, 50), new(10, 10, 12)] };
        var e = p.Validar();
        Assert.Contains(e, x => x.Contains("pelo menos 4", StringComparison.Ordinal));
        Assert.Contains(e, x => x.Contains("ponto 2", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => p.Gerar(_dir));
    }

    [AvaloniaFact]
    public void TheWindowDrawsAndGeneratesTheFiles()
    {
        var w = new PistaWindow(_dir);
        Assert.True(w.Previa.Children.Count >= 4); // as duas bordas, o meio e a chegada
        Assert.True(w.Gerar(), w.Status.Text);
        Assert.True(File.Exists(Path.Combine(_dir, "src", "pista_data.c")));
        Assert.True(File.Exists(Path.Combine(_dir, "assets", "models", "pista_00.tmd")));
        Assert.Contains("g_PistaPedacos[", File.ReadAllText(Path.Combine(_dir, "src", "pista_data.c")), StringComparison.Ordinal);
        Assert.Equal(6, PistaCurva.Carregar(_dir).Controles.Count);
        w.Pontos.Text = "0 0 12\nx";
        Assert.False(w.Gerar());
        Assert.StartsWith("✖ linha 2", w.Status.Text, StringComparison.Ordinal);
    }
}
