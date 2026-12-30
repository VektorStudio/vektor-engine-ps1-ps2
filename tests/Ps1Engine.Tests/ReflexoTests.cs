using System.Buffers.Binary;
using Ps1Engine.Core.Luz;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Item 60e: o reflexo de metal. A textura gerada (64x64, 4 bits, a cor 0 preta sem STP e as outras com STP), o campo
/// salvo na cena e a exportação: a entidade com reflexo leva a força na tabela, o TMD dela leva as normais suaves e a
/// sala leva o lugar da textura na VRAM; sem reflexo, nada disso.
/// </summary>
[Collection("Studio")]
public class ReflexoTests
{
    [Fact]
    public void TheTextureIsSkyOnTopGroundBelowWithStp()
    {
        ushort[] clut = ReflexoTexture.Clut();
        Assert.Equal(0, clut[0]);
        Assert.All(clut.Skip(1), c => Assert.True((c & 0x8000) != 0));
        byte[] idx = ReflexoTexture.Indices();
        int S = ReflexoTexture.Size;
        double Media(int y0, int y1) => Enumerable.Range(y0 * S, (y1 - y0) * S).Average(i => idx[i]);
        Assert.True(Media(2, 12) > Media(52, 62) + 5, "o céu mais claro que o chão");
        byte[] tim = ReflexoTexture.Tim();
        Assert.Equal(0x10u, BinaryPrimitives.ReadUInt32LittleEndian(tim));
        Assert.Equal(8 + 12 + 32 + 12 + S * S / 2, tim.Length);
    }

    [Fact]
    public void TheSceneKeepsTheReflection()
    {
        string f = Path.Combine(Path.GetTempPath(), "reflexo_" + Guid.NewGuid().ToString("N")[..8] + ".ps1scene.json");
        try
        {
            var o = new SceneObject { Name = "Carro", Mesh = Primitives.Cube(1), Kind = ObjectKind.Entity, Reflexo = 0.7f };
            SceneFile.SaveObjects([o], f);
            Assert.Equal(0.7f, Assert.Single(SceneFile.Load(f)).Reflexo, 3);
            var doc = new SceneDocument();
            doc.ReplaceAll([o]);
            Assert.True(doc.SetReflexo([o.Id], 2f));
            Assert.Equal(1f, doc.Find(o.Id)!.Reflexo);
        }
        finally
        {
            File.Delete(f);
        }
    }

    [Fact]
    public void TheExportCarriesTheStrengthTheNormalsAndTheTexture()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldFile world = WorldFile.TryLoad(proj)!;
            // a 1ª sala com uma entidade: ela ganha 50% de reflexo
            string? cena = null;
            string? nome = null;
            foreach (WorldRoomDef r in world.Rooms.Where(r => r.Scene.Length > 0))
            {
                string p = Path.Combine(proj, r.Scene.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(p)) continue;
                List<SceneObject> objs = SceneFile.Load(p);
                SceneObject? e = objs.FirstOrDefault(o => o.Kind == ObjectKind.Entity && !o.Hidden && o.Clips == null && o.ParentId == null);
                if (e == null) continue;
                e.Reflexo = 0.5f;
                SceneFile.SaveObjects(objs, p);
                cena = p;
                nome = e.Name;
                break;
            }
            Assert.NotNull(cena);
            WorldBuildResult res = WorldBuilder.Build(proj, world);
            Assert.True(res.Ok, string.Join("; ", res.Problems));
            Assert.True(File.Exists(Path.Combine(proj, "assets", "textures", "tex_" + ReflexoTexture.Name + ".tim")));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            Assert.Contains("u, 128, { 0, 0, 0 } }", c, StringComparison.Ordinal); // 0,5 x 255 = 127,5 -> 128
            Assert.Contains(", 1, 0 },", c, StringComparison.Ordinal);             // refl_on da sala
            Assert.Contains("uint8_t refl_u, refl_v, refl_on, refl_pad;", File.ReadAllText(Path.Combine(proj, "include", "world_rooms.h")), StringComparison.Ordinal);
            // o TMD da entidade leva o bloco das normais suaves
            string tmd = Directory.GetFiles(Path.Combine(proj, "assets", "models"), "*.tmd")
                .Single(f => Path.GetFileNameWithoutExtension(f).Equals(Ps1Engine.Core.Assets.AssetCdStager.ToIsoBase(nome!), StringComparison.OrdinalIgnoreCase));
            byte[] b = File.ReadAllBytes(tmd);
            Assert.Contains(Enumerable.Range(0, b.Length / 4), i => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(i * 4)) == Suavizacao.Magica);
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}
