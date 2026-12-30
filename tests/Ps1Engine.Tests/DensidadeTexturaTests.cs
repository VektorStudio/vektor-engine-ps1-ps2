using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// P1 (30/10): a densidade da textura no cenário. O poste do Hollow Creek (22 cm de largura, 6 m de altura, a textura de
/// 16 x 64 a cada 2 m) vira uma risca e é cortado pela repetição: os dois avisos; a parede de 4 m alinhada à repetição de
/// 2 m (64 texels) não avisa nada; e o aviso some quando o objeto fica liso (sem conta).
/// </summary>
public sealed class DensidadeTexturaTests
{
    /// <summary>Uma caixa de lx x ly x lz metros com o canto de baixo em (x0, 0, z0) (o Y do Studio para cima).</summary>
    private static SceneMesh Caixa(float x0, float z0, float lx, float ly, float lz)
    {
        SceneMesh m = Primitives.Cube(1f);
        for (int i = 0; i < m.Positions.Count; i++)
        {
            Vector3 p = m.Positions[i];
            m.Positions[i] = new Vector3(x0 + (p.X + 0.5f) * lx, (p.Y + 0.5f) * ly, z0 + (p.Z + 0.5f) * lz);
        }
        return m;
    }

    [Fact]
    public void OPosteFinoViraRiscaECortado()
    {
        SceneMesh poste = Caixa(6.09f, -12.11f, 0.22f, 6.5f, 0.22f);
        DensidadeTextura.Medida d = DensidadeTextura.Medir(poste, 2f, 16, 64);
        Assert.True(d.AreaRisca > d.Area / 2, $"risca {d.AreaRisca} de {d.Area}");
        Assert.InRange(d.TexelsRisca, 0.5f, DensidadeTextura.TexelsMin);
        Assert.True(d.Lascas >= DensidadeTextura.LascasMin, $"{d.Lascas} lascas ({d.TriangulosAntes} -> {d.TriangulosDepois})");
        List<string> avisos = DensidadeTextura.Avisos("Poste de luz", "hcpt", 2f, d);
        Assert.Contains(avisos, a => a.Contains("risca", StringComparison.Ordinal));
        Assert.Contains(avisos, a => a.Contains("lascas finas", StringComparison.Ordinal));
    }

    [Fact]
    public void AParedeAlinhadaNaoAvisa()
    {
        SceneMesh parede = Caixa(0f, 0f, 4f, 2f, 0.2f);
        DensidadeTextura.Medida d = DensidadeTextura.Medir(parede, 2f, 64, 64);
        // a frente e o fundo (4 x 2 m) com 64 texels a cada 2 m; só as bordas de 20 cm são estreitas (menos da metade da área)
        Assert.True(d.AreaRisca < d.Area / 2);
        Assert.True(d.TriangulosDepois > d.TriangulosAntes); // cortada nos quadrados da repetição, o normal: sem aviso
        Assert.Empty(DensidadeTextura.Avisos("Parede", "hcpa", 2f, d));
    }

    [Fact]
    public void AMalhaComAUvPropriaNaoConta()
    {
        SceneMesh m = Caixa(0f, 0f, 0.1f, 5f, 0.1f);
        m.Triangles[0] = m.Triangles[0] with { Uv = new TriangleUv(Vector2.Zero, Vector2.UnitX, Vector2.One) };
        DensidadeTextura.Medida d = DensidadeTextura.Medir(m, 2f, 16, 64);
        Assert.Equal(0, d.Faces);
        Assert.Empty(DensidadeTextura.Avisos("Malha", "x", 2f, d));
    }
}
