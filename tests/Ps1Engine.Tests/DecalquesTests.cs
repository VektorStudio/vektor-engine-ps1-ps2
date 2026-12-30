using System.Numerics;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Xunit;

namespace Ps1Engine.Tests;

// B5 (26/10): os decalques assados no PC (o recorte da parede e a textura nova)
public class DecalquesTests
{
    // uma parede de 4 x 3 m no plano z = 0 (a frente para -Z), e um decalque de 1 x 1 m no meio, 1 cm na frente
    private static readonly Decalques.Retangulo Ret = new(new Vector3(1.5f, -2f, -0.01f), Vector3.UnitX, Vector3.UnitY, -Vector3.UnitZ, 1f, 1f);

    private static float Area(Vector3 a, Vector3 b, Vector3 c) => Vector3.Cross(b - a, c - a).Length() / 2;

    private static float Area(Vector3[] p)
    {
        float s = 0;
        for (int k = 1; k + 1 < p.Length; k++) s += Area(p[0], p[k], p[k + 1]);
        return s;
    }

    [Fact]
    public void ORecorteDivideOTrianguloSemPerderArea()
    {
        Vector3 a = new(0, 0, 0), b = new(0, -3, 0), c = new(4, 0, 0);
        Assert.True(Decalques.NaParede(Ret, a, b, c));
        var (fora, dentro) = Decalques.Recortar(Ret, a, b, c);
        Assert.NotNull(dentro);
        float total = fora.Sum(Area) + Area(dentro!);
        Assert.InRange(total, Area(a, b, c) - 1e-3f, Area(a, b, c) + 1e-3f);
        Assert.All(dentro!, p => Assert.InRange(Ret.Local(p).X, -1e-4f, 1.0001f));
    }

    [Fact]
    public void AParedeLongeOuDeLadoNaoRecebe()
    {
        Assert.False(Decalques.NaParede(Ret, new(0, 0, 0.5f), new(0, -3, 0.5f), new(4, 0, 0.5f))); // 50 cm atrás
        Assert.False(Decalques.NaParede(Ret, new(0, 0, 0), new(0, -3, 0), new(0, 0, 4)));          // de lado (outra parede)
        Assert.False(Decalques.NaParede(Ret, new(5, 0, 0), new(5, -3, 0), new(9, 0, 0)));          // no plano, mas fora
    }

    [Fact]
    public void OsModosJuntamAParedeEAMancha()
    {
        var parede = new Decalques.Parede(new(0, 0, 0), new(0, -8, 0), new(8, 0, 0), Vector2.Zero, Vector2.Zero, Vector2.Zero,
            [unchecked((int)0xFFC8C8C8)], 1, 1); // cinza 200
        int[] mancha = [unchecked((int)0xFF808080), 0]; // metade cinza 128, metade transparente
        RgbaColor[] mult = Decalques.Compor(Ret, [parede], mancha, 2, 1, 2, 8, 8);
        RgbaColor[] rec = Decalques.Compor(Ret, [parede], mancha, 2, 1, 1, 8, 8);
        Assert.Equal(100, mult[0].R);  // 200 x 128 / 255
        Assert.Equal(200, mult[7].R);  // o transparente da mancha: a parede como é
        Assert.Equal(128, rec[0].R);   // recorte: a mancha por cima
        Assert.Equal(200, rec[7].R);
    }

    [Fact]
    public void AExportacaoPoeATexturaDoDecalqueSoDentroDoRetangulo()
    {
        var wall = new SceneMesh { Name = "parede" };
        wall.Positions.AddRange([new(0, 0, 0), new(0, -3, 0), new(4, -3, 0), new(4, 0, 0)]);
        wall.Triangles.Add(new MeshTriangle(0, 1, 2, 90, 80, 70));
        wall.Triangles.Add(new MeshTriangle(0, 2, 3, 90, 80, 70));
        var entry = new TextureEntry("z001", "nada", 32, 32, 8, new int[32 * 32]);
        var tex = new PlannedTexture(entry, "\\ASSETS\\TEXTURES\\TEX_Z001.TIM;1", 0x0105, 0x7800, 0, 0);
        var plan = new TexturePlan();
        var usados = new HashSet<string>();
        var md = plan.ToMeshData([wall], null, [], usados, [new TexturePlan.DecalquePlanejado(Ret, tex)]);
        float areaDecal = 0, areaTotal = 0;
        for (int t = 0; t < md.Triangles.Count; t++)
        {
            var f = md.Triangles[t];
            float a = Area(md.Positions[f.I0], md.Positions[f.I1], md.Positions[f.I2]);
            areaTotal += a;
            if (md.FaceTextures[t] is { } ft)
            {
                Assert.Equal(tex.Cba, ft.Cba);
                areaDecal += a;
            }
        }
        Assert.InRange(areaTotal, 12f - 1e-2f, 12f + 1e-2f); // a parede inteira continua
        Assert.InRange(areaDecal, 1f - 1e-2f, 1f + 1e-2f);   // 1 m² com a textura do decalque
        Assert.Contains("z001", usados);
    }

    [Fact]
    public void ANomeacaoDasTexturasGeradas()
    {
        Assert.True(Decalques.NomeGerado("z001"));
        Assert.False(Decalques.NomeGerado("zeta"));
        Assert.False(Decalques.NomeGerado("hcpa"));
    }
}
