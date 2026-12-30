using System.Numerics;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A pintura de textura na malha (item 4 das ferramentas estilo Blender): o raio acha a face e a UV no ponto, a face sem
/// UV tapa as de trás, a UV vira o texel, o disco do pincel, o traço e o gravar que só muda os pixels pintados.
/// </summary>
public sealed class PinturaNaMalhaTests
{
    /// <summary>Um quadrado em z = 0 (0..1 em X e Y) com a UV de 0,25 a 0,75 (a UV = 0,25 + 0,5 × a posição).</summary>
    private static SceneMesh Quadrado()
    {
        var m = new SceneMesh();
        m.Positions.AddRange([new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0)]);
        Vector2 a = new(0.25f, 0.25f), b = new(0.75f, 0.25f), c = new(0.75f, 0.75f), d = new(0.25f, 0.75f);
        m.Triangles.Add(new MeshTriangle(0, 1, 2, 255, 255, 255) { Uv = new TriangleUv(a, b, c) });
        m.Triangles.Add(new MeshTriangle(0, 2, 3, 255, 255, 255) { Uv = new TriangleUv(a, c, d) });
        return m;
    }

    [Fact]
    public void ORaioAchaAUvNoPontoEAFaceSemUvTapa()
    {
        SceneMesh m = Quadrado();
        UvHit h = PinturaNaMalha.Hit(m, Matrix4x4.Identity, new Vector3(0.75f, 0.25f, -5), Vector3.UnitZ)!.Value;
        Assert.Equal(0, h.Face);
        Assert.Equal(0.625f, h.Uv.X, 5);
        Assert.Equal(0.375f, h.Uv.Y, 5);
        Assert.Equal(5f, h.Distance, 4);
        // no outro triângulo, e com o objeto deslocado no mundo
        UvHit h2 = PinturaNaMalha.Hit(m, Matrix4x4.CreateTranslation(10, 0, 0), new Vector3(10.25f, 0.75f, -5), Vector3.UnitZ)!.Value;
        Assert.Equal(1, h2.Face);
        Assert.Equal(0.375f, h2.Uv.X, 5);
        Assert.Equal(0.625f, h2.Uv.Y, 5);
        // fora do quadrado: nada
        Assert.Null(PinturaNaMalha.Hit(m, Matrix4x4.Identity, new Vector3(2, 2, -5), Vector3.UnitZ));
        // uma face sem UV na frente (z = −1) tapa: não se pinta através dela
        m.Positions.AddRange([new(-1, -1, -1), new(2, -1, -1), new(0.5f, 3, -1)]);
        m.Triangles.Add(new MeshTriangle(4, 5, 6, 10, 10, 10));
        Assert.Null(PinturaNaMalha.Hit(m, Matrix4x4.Identity, new Vector3(0.75f, 0.25f, -5), Vector3.UnitZ));
        // vindo de trás, a face com UV está na frente
        Assert.Equal(0, PinturaNaMalha.Hit(m, Matrix4x4.Identity, new Vector3(0.75f, 0.25f, 5), -Vector3.UnitZ)!.Value.Face);
    }

    [Fact]
    public void TexelPincelETraco()
    {
        Assert.Equal((40, 24), PinturaNaMalha.Texel(new Vector2(0.625f, 0.375f), 64, 64));
        Assert.Equal((63, 0), PinturaNaMalha.Texel(new Vector2(1.2f, -0.1f), 64, 64)); // dentro da textura

        PixelArt a = PixelArt.New(16, 16, false); // toda da cor 1
        Assert.Equal(1, PinturaNaMalha.Pincel(a, 8, 8, 0, 5));
        Assert.Equal(5, a.Get(8, 8));
        Assert.Equal(8, PinturaNaMalha.Pincel(a, 8, 8, 1, 5)); // o 3×3; o do meio já era 5
        Assert.Equal(5, a.Get(9, 9));
        PixelArt b = PixelArt.New(16, 16, false);
        Assert.Equal(21, PinturaNaMalha.Pincel(b, 8, 8, 2, 7)); // o disco de raio 2: 21 texels
        Assert.Equal(1, b.Get(10, 10)); // o canto do quadrado fica de fora
        // na borda, o que sai da textura não conta
        Assert.Equal(4, PinturaNaMalha.Pincel(PixelArt.New(16, 16, false), 0, 0, 1, 3));

        PixelArt c = PixelArt.New(16, 16, false);
        Assert.Equal(6, PinturaNaMalha.Traco(c, 0, 0, 5, 0, 0, 9));
        Assert.Equal(9, c.Get(5, 0));
        Assert.Equal(1, c.Get(6, 0));
        Assert.Equal(5, PinturaNaMalha.Traco(c, 0, 1, 4, 5, 0, 9)); // a diagonal
        Assert.Equal(9, c.Get(4, 5));
    }

    [Fact]
    public void GravarSoMudaOsPixelsPintados()
    {
        // a original com cores que a paleta de 15 bits não tem igual (o 1 de diferença some na redução)
        var original = Enumerable.Range(0, 64).Select(i => new RgbaColor((byte)(i * 4 + 1), 101, 203)).ToArray();
        PixelArt arte = PixelArt.FromImage(8, 8, original, eightBit: true);
        PixelArt antes = PixelArt.FromTim(arte.ToTim());
        PinturaNaMalha.Pincel(arte, 3, 2, 0, 1 + arte.Pixels[2 * 8 + 3] % 200);
        RgbaColor[] r = PinturaNaMalha.Mesclar(antes, arte, original);
        int i = 2 * 8 + 3;
        RgbaColor esperado = arte.ToRgba()[i];
        Assert.Equal((esperado.R, esperado.G, esperado.B), (r[i].R, r[i].G, r[i].B));
        for (int k = 0; k < r.Length; k++)
        {
            if (k == i) continue;
            Assert.Same(original[k], r[k]); // as outras ficam com a cor de antes, sem a redução
        }
        Assert.Throws<ArgumentException>(() => PinturaNaMalha.Mesclar(antes, PixelArt.New(16, 16, true), original));
    }
}
