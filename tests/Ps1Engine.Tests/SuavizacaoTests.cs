using System.Buffers.Binary;
using System.Numerics;
using Ps1Engine.Core.Assets.Model;
using Ps1Engine.Core.Luz;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Item 60d: a luz pronta suavizada. A normal de cada canto é a média das faces vizinhas até o ângulo de corte: um telhado
/// dobrado em 40° fica liso na aresta; uma quina de 90° continua viva; o bloco "SMN1" vai no fim do TMD da sala, depois
/// do da oclusão, quando o rooms.json pede.
/// </summary>
[Collection("Studio")]
public class SuavizacaoTests
{
    /// <summary>Dois triângulos com a aresta comum em x = 0 (vértices repetidos, como as peças da sala chegam), cada aba descendo
    /// <paramref name="graus"/> graus (Y para baixo; as normais apontam para cima, −Y).</summary>
    private static MeshData Telhado(float graus)
    {
        float a = graus * MathF.PI / 180, dx = MathF.Cos(a), dy = MathF.Sin(a);
        var md = new MeshData();
        md.Positions.AddRange([new(0, 0, -1), new(0, 0, 1), new(dx, dy, -1), new(0, 0, -1), new(-dx, dy, -1), new(0, 0, 1)]);
        md.Triangles.Add(new TriangleFace(0, 1, 2, 0, Vector3.Normalize(new Vector3(dy, -dx, 0))));
        md.Triangles.Add(new TriangleFace(3, 4, 5, 0, Vector3.Normalize(new Vector3(-dy, -dx, 0))));
        md.FaceColors.AddRange([Vector4.One, Vector4.One]);
        return md;
    }

    [Fact]
    public void AGentleFoldBecomesSmoothOnTheSharedEdge()
    {
        Vector3[] n = Suavizacao.Normais(Telhado(20), Suavizacao.AnguloPadrao); // 40° entre as faces
        // os cantos da aresta (0 e 1 do 1º triângulo, 0 e 2 do 2º) têm a mesma normal, a vertical
        foreach (int i in new[] { 0, 1, 3, 5 }) Assert.True(Vector3.Distance(n[i], -Vector3.UnitY) < 1e-4f, $"canto {i}: {n[i]}");
        // o canto de fora fica com a normal da face
        Assert.True(Vector3.Dot(n[2], -Vector3.UnitY) < 0.95f);
        Assert.Equal(4, Suavizacao.Suavizados(Telhado(20), Suavizacao.AnguloPadrao));
    }

    [Fact]
    public void ASharpCornerStaysSharp()
    {
        // 30° para cada lado = 60° entre as faces; com o corte em 55°, nada se junta; com 90°, junta
        Assert.Equal(0, Suavizacao.Suavizados(Telhado(30), 55));
        Assert.Equal(4, Suavizacao.Suavizados(Telhado(30), 90));
        // uma quina de 90° entre as faces (45° cada aba) continua viva no padrão
        Assert.Equal(0, Suavizacao.Suavizados(Telhado(45), Suavizacao.AnguloPadrao));
    }

    [Fact]
    public void TheBlockHasTheMagicCountAndBytes()
    {
        MeshData md = Telhado(20);
        byte[] b = Suavizacao.Bloco(md, Suavizacao.AnguloPadrao);
        Assert.Equal(Suavizacao.Magica, BinaryPrimitives.ReadUInt32LittleEndian(b));
        Assert.Equal(2u, BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(4)));
        Assert.Equal(0, b.Length % 4);
        Assert.Equal((8 + 2 * 9 + 3) & ~3, b.Length);
        // o canto 0 (na aresta): (0, −127, 0)
        Assert.Equal((0, -127, 0), ((int)(sbyte)b[8], (int)(sbyte)b[9], (int)(sbyte)b[10]));
    }

    [Fact]
    public void TheRoomTmdGetsTheBlockOnlyWhenAsked()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldFile world = WorldFile.TryLoad(proj)!;
            world.Oclusao.Ligada = false;
            world.Suavizacao.Ligada = false;
            Assert.True(WorldBuilder.Build(proj, world).Ok);
            string tmd = Path.Combine(proj, "assets", "models", "sala001.tmd");
            Assert.False(TemBloco(File.ReadAllBytes(tmd)));
            world.Suavizacao.Ligada = true;
            WorldBuildResult r = WorldBuilder.Build(proj, world);
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            Assert.True(TemBloco(File.ReadAllBytes(tmd)));
            Assert.Contains(r.Log, l => l.Contains("luz suavizada", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    private static bool TemBloco(byte[] f)
    {
        for (int i = 0; i + 4 <= f.Length; i += 4)
            if (BinaryPrimitives.ReadUInt32LittleEndian(f.AsSpan(i)) == Suavizacao.Magica) return true;
        return false;
    }
}
