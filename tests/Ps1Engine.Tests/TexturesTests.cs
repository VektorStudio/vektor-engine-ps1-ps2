using System.Buffers.Binary;
using System.Numerics;
using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.Assets.Model;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Texturas (etapa C): biblioteca (exemplos 64×64 de 16 cores, ida e volta da TIM), projeção em caixa com corte por
/// repetição (UV dentro da textura, área preservada, cada repetição de uma face retangular = 2 triângulos), o triângulo
/// com textura do TMD no layout do Filefrmt (modo 0x24), o lugar na VRAM igual ao do estágio do CD e a exportação da
/// sala de exemplo. O desenho no PS1 é conferido no emulador (TEXROOM, TEXDRAW).
/// </summary>
public class TexturesTests
{
    private static string TempProject()
    {
        string dir = Path.Combine(Path.GetTempPath(), "proj_tex_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void DefaultTexturesAreCreatedOnceAndDecodeBack()
    {
        string proj = TempProject();
        try
        {
            Assert.Equal(TextureLibrary.Defaults.Length, TextureLibrary.EnsureDefaults(proj));
            List<TextureEntry> lib = TextureLibrary.Scan(proj);
            Assert.Equal(TextureLibrary.Defaults.Select(d => d.Name).OrderBy(n => n, StringComparer.Ordinal), lib.Select(t => t.Name));
            foreach (TextureEntry t in lib)
            {
                Assert.Equal((64, 64, 4), (t.Width, t.Height, t.Bpp));
                Assert.InRange(t.Argb.Distinct().Count(), 2, 16);
                Assert.DoesNotContain(0, t.Argb); // nenhum pixel transparente
            }
            // ida e volta: a cor decodificada é a gerada reduzida a 15 bits
            RgbaColor g = TextureLibrary.Generate("tijo")[0];
            int back = lib.Single(t => t.Name == "tijo").Argb[0];
            Assert.Equal((g.R >> 3) * 255 / 31, (back >> 16) & 255);
            // apagar uma não faz voltar (a biblioteca não está vazia)
            File.Delete(TextureLibrary.PathFor(proj, "gram"));
            Assert.Equal(0, TextureLibrary.EnsureDefaults(proj));
            Assert.False(File.Exists(TextureLibrary.PathFor(proj, "gram")));
            Assert.Throws<ArgumentException>(() => TextureLibrary.Save(proj, "tijolo", 64, 64, TextureLibrary.Generate("tijo"), false)); // nome > 4
            Assert.NotNull(TextureLibrary.CheckSize(300, 64));
            Assert.NotNull(TextureLibrary.CheckSize(62, 64));
            Assert.Null(TextureLibrary.CheckSize(64, 32));
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }

    [Fact]
    public void WallIsCutAtEveryRepetitionWithUvInsideTheTexture()
    {
        // parede de 4 m × 2 m no plano XY (normal −Z), repetição de 2 m: 2 repetições, 2 triângulos cada
        Vector3[] quad = [new(0, 0, 0), new(0, -2, 0), new(4, -2, 0), new(4, 0, 0)];
        List<TexturedTriangle> pieces = TextureMapping.MapPolygon(quad, 2f, 64, 64);
        Assert.Equal(4, pieces.Count);
        float area = 0;
        foreach (TexturedTriangle p in pieces)
        {
            area += Vector3.Cross(p.P1 - p.P0, p.P2 - p.P0).Length() / 2;
            foreach (Vector2 uv in new[] { p.Uv0, p.Uv1, p.Uv2 })
            {
                Assert.InRange(uv.X, 0, 63);
                Assert.InRange(uv.Y, 0, 63);
            }
            // cada pedaço fica dentro de uma repetição só: 2 m de largura no máximo
            Assert.True(MathF.Max(p.P0.X, MathF.Max(p.P1.X, p.P2.X)) - MathF.Min(p.P0.X, MathF.Min(p.P1.X, p.P2.X)) <= 2.0001f);
        }
        Assert.Equal(8f, area, 3);
        // um triângulo sozinho (não retangular) também é cortado e preserva a área
        List<TexturedTriangle> tri = TextureMapping.Map(new(0, 0, 0), new(3.3f, 0, 0), new(0, 0, 2.7f), 1f, 32, 32);
        Assert.Equal(3.3f * 2.7f / 2, tri.Sum(p => Vector3.Cross(p.P1 - p.P0, p.P2 - p.P0).Length() / 2), 3);
        Assert.Throws<ArgumentException>(() => TextureMapping.Map(new(0, 0, 0), new(1000, 0, 0), new(0, 0, 1000), 0.1f, 64, 64));
    }

    [Fact]
    public void BoxFacesAreMergedSoEachRepetitionIsTwoTriangles()
    {
        SceneMesh cube = Primitives.Create("Cubo"); // 2 m, 12 triângulos
        Assert.Equal(6, TexturePlan.Faces(cube).Count);
        Assert.All(TexturePlan.Faces(cube), f => Assert.Equal(4, f.Count));
        // repetição de 1 m: cada face de 2×2 m = 4 repetições = 8 triângulos; 6 faces = 48
        Assert.Equal(48, TexturePlan.MapMesh(cube, null, 1f, 64, 64).Count);
    }

    [Fact]
    public void TexturedTriangleFollowsTheFilefrmtLayout()
    {
        var md = new MeshData();
        md.Positions.AddRange([new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0)]);
        md.Triangles.Add(new TriangleFace(0, 1, 2, 0, Vector3.Zero));
        md.FaceColors.Add(Vector4.One);
        md.FaceTextures.Add(new FaceTexture(10, 20, 30, 40, 50, 60, 0x7801, 0x0005));
        byte[] tmd = TmdWriter.Compile(new IntermediateModel { ModelId = "t", VisualMesh = md });
        Assert.Empty(AssetValidator.Tmd(tmd));
        int prim = 12 + 28; // primeira primitiva logo depois da tabela de objetos
        Assert.Equal(new byte[] { 7, 5, 0, 0x24 }, tmd[prim..(prim + 4)]);                 // olen, ilen, flag, mode
        Assert.Equal(new byte[] { 10, 20 }, tmd[(prim + 4)..(prim + 6)]);                  // U0 V0
        Assert.Equal(0x7801, BinaryPrimitives.ReadUInt16LittleEndian(tmd.AsSpan(prim + 6))); // CBA
        Assert.Equal(new byte[] { 30, 40 }, tmd[(prim + 8)..(prim + 10)]);                 // U1 V1
        Assert.Equal(0x0005, BinaryPrimitives.ReadUInt16LittleEndian(tmd.AsSpan(prim + 10))); // TSB
        Assert.Equal(new byte[] { 50, 60 }, tmd[(prim + 12)..(prim + 14)]);                // U2 V2
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(tmd.AsSpan(prim + 16)));   // normal
        Assert.Equal((0, 1, 2), (BinaryPrimitives.ReadUInt16LittleEndian(tmd.AsSpan(prim + 18)), BinaryPrimitives.ReadUInt16LittleEndian(tmd.AsSpan(prim + 20)),
            BinaryPrimitives.ReadUInt16LittleEndian(tmd.AsSpan(prim + 22))));
        TmdMesh back = TmdMesh.Parse(tmd);
        Assert.Equal((1, 1), (back.Triangles.Count, back.TexturedTriangles));
    }

    [Fact]
    public void VramPlanMatchesTheCdStageAndSdkMacros()
    {
        // getTPage(tp, abr, x, y) do PSn00bSDK e getClut(x, y)
        Assert.Equal(5, TexturePlan.TPage(4, 320, 0));
        Assert.Equal(5 | (1 << 4) | (1 << 7), TexturePlan.TPage(8, 320, 256));
        Assert.Equal((480 << 6) | (96 >> 4), TexturePlan.Clut(96, 480));
        string proj = TempProject();
        try
        {
            TextureLibrary.EnsureDefaults(proj);
            TexturePlan plan = TexturePlan.Build(proj);
            Assert.Empty(plan.Problems);
            AssetStageResult staged = AssetCdStager.Stage(proj);
            Assert.True(staged.Success, string.Join("; ", staged.Errors));
            foreach (PlannedTexture t in plan.All)
            {
                string cdName = Path.GetFileName(t.CdPath.Replace(";1", string.Empty).Replace('\\', '/'));
                VramPlacement p = staged.Vram!.Placements.Single(x => x.Name == cdName);
                Assert.Equal(TexturePlan.TPage(p.Bpp, p.Image.X, p.Image.Y), t.Tsb);
                Assert.Equal(TexturePlan.Clut(p.Clut!.Value.X, p.Clut.Value.Y), t.Cba);
                Assert.Equal(p.Image.X % 64 * 4, t.UOffset);
                // a TIM do CD foi gravada nesse mesmo lugar
                byte[] tim = File.ReadAllBytes(Path.Combine(proj, "cd", "ASSETS", "TEXTURES", cdName));
                int clutLen = (int)BinaryPrimitives.ReadUInt32LittleEndian(tim.AsSpan(8));
                Assert.Equal(p.Image.X, BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(8 + clutLen + 4)));
            }
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }

    [Fact]
    public void SceneKeepsTheTextureAndUndoRestoresIt()
    {
        var doc = new SceneDocument();
        SceneObject wall = doc.Add(Primitives.Create("Cubo"), "Parede");
        Assert.Equal(1, doc.SetTexture([wall.Id], new ObjectTexture("tijo", 2f)));
        Assert.Equal(new ObjectTexture("tijo", 2f), wall.Texture);
        doc.Undo();
        Assert.Null(doc.Find(wall.Id)!.Texture);
        doc.Redo();
        string file = Path.Combine(Path.GetTempPath(), "cena_tex_" + Guid.NewGuid().ToString("N") + ".ps1scene.json");
        try
        {
            SceneFile.Save(doc, file);
            Assert.Equal(new ObjectTexture("tijo", 2f), SceneFile.Load(file).Single().Texture);
            File.WriteAllText(file, File.ReadAllText(file).Replace("\"tijo\"", "\"tijolo\"", StringComparison.Ordinal));
            Assert.Throws<InvalidDataException>(() => SceneFile.Load(file));
            Assert.Equal(new ObjectTexture("tijo", 2f), doc.BakedMeshes().Single().Texture);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void SampleRoomExportsTexturedTrianglesAndItsTextureList()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldBuildResult? r = WorldBuilder.BuildIfPresent(proj);
            Assert.NotNull(r);
            Assert.True(r!.Ok, string.Join("; ", r.Problems));
            TmdMesh sala = TmdMesh.Parse(File.ReadAllBytes(Path.Combine(proj, "assets", "models", "sala001.tmd")));
            Assert.Equal(0, sala.SkippedPrimitives);
            Assert.InRange(sala.TexturedTriangles, 300, sala.Triangles.Count);
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            Assert.Contains("static const char *const s_Room0_Textures[4] = {", c, StringComparison.Ordinal);
            Assert.Contains("\"\\\\ASSETS\\\\TEXTURES\\\\TEX_TIJO.TIM;1\",", c, StringComparison.Ordinal);
            Assert.Contains("uint32_t texture_count;", File.ReadAllText(Path.Combine(proj, "include", "world_rooms.h")), StringComparison.Ordinal);
            // textura que não existe na biblioteca: o build acusa
            string scene = Path.Combine(proj, "scenes", "sala_2.ps1scene.json");
            File.WriteAllText(scene, File.ReadAllText(scene).Replace("\"conc\"", "\"xyzw\"", StringComparison.Ordinal));
            WorldBuildResult r2 = WorldBuilder.BuildIfPresent(proj)!;
            Assert.Contains(r2.Problems, p => p.Contains("'xyzw' não está na biblioteca", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}
