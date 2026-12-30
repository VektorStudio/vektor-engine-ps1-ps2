using System.Buffers.Binary;
using System.Numerics;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.Assets.Model;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DT-421: a mistura por objeto (vidro, água, fumaça). O TMD marca a face (o bit ABE no código, o modo no TSB ou na
/// flag), a cena guarda a escolha e o CD leva a textura do objeto misturado com o bit STP (a cor 0 continua transparente).
/// </summary>
[Collection("Studio")]
public class MisturaTests
{
    private static MeshData DuasFaces(byte blendLisa, byte blendTextura)
    {
        var md = new MeshData();
        md.Positions.AddRange([new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)]);
        md.Triangles.Add(new TriangleFace(0, 1, 2, 0, Vector3.UnitZ));
        md.Triangles.Add(new TriangleFace(0, 1, 2, 0, Vector3.UnitZ));
        md.FaceColors.AddRange([Vector4.One, Vector4.One]);
        md.FaceTextures.Add(null);
        md.FaceTextures.Add(new FaceTexture(0, 0, 10, 0, 0, 10, 0x7800, 0x0005));
        md.FaceBlend.AddRange([blendLisa, blendTextura]);
        return md;
    }

    [Fact]
    public void TheTmdMarksTheBlendedFaces()
    {
        byte[] tmd = TmdWriter.Compile(new IntermediateModel { ModelId = "X", VisualMesh = DuasFaces(2, 4) }, 1024);
        int obj = 12, primTop = (int)BinaryPrimitives.ReadUInt32LittleEndian(tmd.AsSpan(obj + 16));
        int f3 = obj + primTop, ft3 = f3 + 16;
        Assert.Equal(0x22, tmd[f3 + 3]);              // F3 com o ABE
        Assert.Equal(1 << 4, tmd[f3 + 2]);            // o modo 1 (soma) nos bits 4-5 da flag
        Assert.Equal(0x26, tmd[ft3 + 3]);             // FT3 com o ABE
        ushort tsb = BinaryPrimitives.ReadUInt16LittleEndian(tmd.AsSpan(ft3 + 10));
        Assert.Equal(3 << 5 | 0x05, tsb);             // o modo 3 (um quarto) nos bits 5-6 da página, a página mantida
        // opaco: nada muda
        byte[] op = TmdWriter.Compile(new IntermediateModel { ModelId = "X", VisualMesh = DuasFaces(0, 0) }, 1024);
        Assert.Equal(0x20, op[f3 + 3]);
        Assert.Equal(0, op[f3 + 2]);
        Assert.Equal(0x24, op[ft3 + 3]);
        Assert.Equal(0x0005, BinaryPrimitives.ReadUInt16LittleEndian(op.AsSpan(ft3 + 10)));
    }

    [Fact]
    public void TheSceneKeepsTheBlendAndTheBakedMeshCarriesIt()
    {
        string f = Path.Combine(Path.GetTempPath(), "mistura_" + Guid.NewGuid().ToString("N")[..8] + ".ps1scene.json");
        try
        {
            var o = new SceneObject { Name = "Vidro", Mesh = Primitives.Cube(1), Mistura = 1 };
            SceneFile.SaveObjects([o], f);
            Assert.Equal(1, Assert.Single(SceneFile.Load(f)).Mistura);
            var doc = new SceneDocument();
            doc.ReplaceAll([o]);
            Assert.Equal(1, doc.BakedMeshes().Single().Mistura);
            Assert.True(doc.SetMistura([o.Id], 3));
            Assert.False(doc.SetMistura([o.Id], 3));
        }
        finally
        {
            File.Delete(f);
        }
    }

    [Fact]
    public void TheStpBitGoesOnTheColorsButNotOnTheTransparentOne()
    {
        // TIM de 4 bits com CLUT: 16 cores, a 0 é a transparente
        var tim = new byte[8 + 12 + 32 + 12 + 8];
        BinaryPrimitives.WriteUInt32LittleEndian(tim, 0x10);
        BinaryPrimitives.WriteUInt32LittleEndian(tim.AsSpan(4), 0x08);
        BinaryPrimitives.WriteUInt32LittleEndian(tim.AsSpan(8), 12 + 32);
        for (int i = 1; i < 16; i++) BinaryPrimitives.WriteUInt16LittleEndian(tim.AsSpan(20 + i * 2), (ushort)(i * 2));
        BinaryPrimitives.WriteUInt32LittleEndian(tim.AsSpan(52), 12 + 8);
        byte[] r = TexturaStp.LigarStp(tim);
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(20)));
        for (int i = 1; i < 16; i++) Assert.Equal((ushort)(0x8000 | i * 2), BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(20 + i * 2)));
        Assert.Equal(tim[56..], r[56..]); // os índices não mudam
    }

    [Fact]
    public void TheBuildListsTheTextureAndTheCdCopyGetsTheBit()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldFile world = WorldFile.TryLoad(proj)!;
            string? nome = null;
            foreach (WorldRoomDef r in world.Rooms.Where(r => r.Scene.Length > 0))
            {
                string p = Path.Combine(proj, r.Scene.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(p)) continue;
                List<SceneObject> objs = SceneFile.Load(p);
                SceneObject? o = objs.FirstOrDefault(x => x.Texture != null && !x.Hidden && x.Kind == ObjectKind.Scenery);
                if (o == null) continue;
                o.Mistura = 1;
                nome = o.Texture!.Name;
                SceneFile.SaveObjects(objs, p);
                break;
            }
            Assert.NotNull(nome);
            WorldBuildResult res = WorldBuilder.Build(proj, world);
            Assert.True(res.Ok, string.Join("; ", res.Problems));
            Assert.Contains(nome, File.ReadAllLines(Path.Combine(proj, "cache", TexturaStp.Arquivo)));
            Ps1Engine.Core.Assets.AssetStageResult st = Ps1Engine.Core.Assets.AssetCdStager.Stage(proj);
            Assert.True(st.Success, string.Join("; ", st.Errors));
            string cd = Path.Combine(proj, "cd", "ASSETS", "TEXTURES", Ps1Engine.Core.Assets.AssetCdStager.ToIsoBase("tex_" + nome) + ".TIM");
            byte[] tim = File.ReadAllBytes(cd);
            Assert.Equal(8u, BinaryPrimitives.ReadUInt32LittleEndian(tim.AsSpan(4)) & 8u); // com paleta
            int len = (int)BinaryPrimitives.ReadUInt32LittleEndian(tim.AsSpan(8));
            var cores = Enumerable.Range(0, (len - 12) / 2).Select(i => BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(20 + i * 2))).ToList();
            Assert.All(cores.Where(c => c != 0), c => Assert.True((c & 0x8000) != 0));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}
