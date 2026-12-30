using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.Assets.Model;
using Ps1Engine.Core.Assets.Textures;
using Xunit;

namespace Ps1Engine.Tests;

public class AssetCdStagerTests
{
    [Theory]
    [InlineData("Cubo Padrão", "CUBO_PAD")]
    [InlineData("room_mansion", "ROOM_MAN")]
    [InlineData("test", "TEST")]
    [InlineData("---", "ASSET")]
    [InlineData("Fusivel de 30A", "FUSIVEL")] // o corte em 8 não termina em "_" (e passar de novo dá o mesmo)
    [InlineData("FUSIVEL", "FUSIVEL")]
    public void IsoNamesAreSanitized(string input, string expected)
    {
        Assert.Equal(expected, AssetCdStager.ToIsoBase(input));
    }

    private static string NewProject()
    {
        string dir = Directory.CreateTempSubdirectory("ps1assets_").FullName;
        Directory.CreateDirectory(Path.Combine(dir, "src"));
        File.WriteAllText(Path.Combine(dir, "src", "assets.c"), "/* escrito à mão */");
        foreach (string sub in new[] { "textures", "models", "audio" })
        {
            Directory.CreateDirectory(Path.Combine(dir, "assets", sub));
        }
        return dir;
    }

    [Fact]
    public void ValidAssetsAreCopiedToCdAndHeaderIsGenerated()
    {
        string dir = NewProject();
        try
        {
            var px = Enumerable.Repeat(new RgbaColor(255, 0, 0), 16 * 16).ToArray();
            File.WriteAllBytes(Path.Combine(dir, "assets", "textures", "test_pattern.tim"), TimTextureCompiler.Compile(16, 16, px, TimBppMode.Bpp4));
            File.WriteAllBytes(Path.Combine(dir, "assets", "models", "cube.tmd"),
                TmdWriter.Compile(ObjReader.Parse(TmdWriterTests.CubeObj.Split('\n'), "cube")));
            File.WriteAllBytes(Path.Combine(dir, "assets", "audio", "door.vag"), VagAdpcmEncoder.Encode(VagRoundTripTests.TwoTones(280)));

            AssetStageResult r = AssetCdStager.Stage(dir);

            Assert.True(r.Success, string.Join("; ", r.Errors));
            Assert.Equal(3, r.Staged.Count);
            Assert.True(File.Exists(Path.Combine(dir, "cd", "ASSETS", "TEXTURES", "TEST_PAT.TIM")));
            Assert.True(File.Exists(Path.Combine(dir, "cd", "ASSETS", "MODELS", "CUBE.TMD")));
            Assert.True(File.Exists(Path.Combine(dir, "cd", "ASSETS", "AUDIO", "DOOR.VAG")));
            string header = File.ReadAllText(Path.Combine(dir, "include", "assets_cd_paths.h"));
            Assert.Contains("#define CD_ASSET_TEXTURES_TEST_PAT \"\\\\ASSETS\\\\TEXTURES\\\\TEST_PAT.TIM;1\"", header, StringComparison.Ordinal);
            Assert.Equal("/* escrito à mão */", File.ReadAllText(Path.Combine(dir, "src", "assets.c"))); // src/ intocado

            // 25/10: a fonte que saiu de assets/ sai também do CD no próximo stage (o resto de um build antigo não vai
            // para o disco); o que não é da extensão da pasta fica
            File.Delete(Path.Combine(dir, "assets", "models", "cube.tmd"));
            File.WriteAllText(Path.Combine(dir, "cd", "ASSETS", "MODELS", "LEIAME.TXT"), "x");
            AssetStageResult r2 = AssetCdStager.Stage(dir);
            Assert.True(r2.Success, string.Join("; ", r2.Errors));
            Assert.False(File.Exists(Path.Combine(dir, "cd", "ASSETS", "MODELS", "CUBE.TMD")));
            Assert.True(File.Exists(Path.Combine(dir, "cd", "ASSETS", "MODELS", "LEIAME.TXT")));
            Assert.True(File.Exists(Path.Combine(dir, "cd", "ASSETS", "TEXTURES", "TEST_PAT.TIM")));
            Assert.Contains(r2.Warnings, w => w.Contains("CUBE.TMD", StringComparison.Ordinal) && w.Contains("saiu do disco", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void InvalidAssetFailsAndIsNotCopied()
    {
        string dir = NewProject();
        try
        {
            File.WriteAllBytes(Path.Combine(dir, "assets", "models", "room.tmd"), [0x41, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 28, 0, 0, 0]);
            AssetStageResult r = AssetCdStager.Stage(dir);
            Assert.False(r.Success);
            Assert.Contains(r.Errors, e => e.Contains("room.tmd", StringComparison.Ordinal));
            Assert.False(File.Exists(Path.Combine(dir, "cd", "ASSETS", "MODELS", "ROOM.TMD")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void NameCollisionAfterTruncationIsAnError()
    {
        string dir = NewProject();
        try
        {
            byte[] tmd = TmdWriter.Compile(ObjReader.Parse(TmdWriterTests.CubeObj.Split('\n'), "cube"));
            File.WriteAllBytes(Path.Combine(dir, "assets", "models", "corridor_a.tmd"), tmd);
            File.WriteAllBytes(Path.Combine(dir, "assets", "models", "corridor_b.tmd"), tmd);
            AssetStageResult r = AssetCdStager.Stage(dir);
            Assert.False(r.Success);
            Assert.Contains(r.Errors, e => e.Contains("colide", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
