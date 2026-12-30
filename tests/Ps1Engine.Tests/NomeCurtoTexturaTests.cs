using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Assets.Textures;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DT-311 (23/10): duas texturas com o mesmo começo caem no mesmo nome curto do CD (8 letras). Antes a 2ª ficava de fora
/// sem aviso; agora ela ganha um número no fim do nome do CD, com o aviso, e o plano das texturas e a cópia do CD usam o
/// mesmo nome.
/// </summary>
public sealed class NomeCurtoTexturaTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("nomecurto_").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private void Textura(string nome, byte cor)
    {
        string dir = Path.Combine(_dir, "assets", "textures");
        Directory.CreateDirectory(dir);
        var px = Enumerable.Repeat(new RgbaColor(cor, cor, cor, 255), 16 * 16).ToArray();
        File.WriteAllBytes(Path.Combine(dir, nome), TimTextureCompiler.Compile(16, 16, px, TimBppMode.Bpp4));
    }

    [Fact]
    public void TheSecondTextureWithTheSameShortNameGetsANumber()
    {
        Textura("tex_rosto_a.tim", 40);
        Textura("tex_rosto_b.tim", 80);
        Textura("tex_rosto_c.tim", 120);
        var avisos = new List<string>();
        var inputs = AssetCdStager.TextureInputs(_dir, avisos);
        Assert.Equal(["TEX_ROST.TIM", "TEX_ROS1.TIM", "TEX_ROS2.TIM"], inputs.Select(i => i.CdName));
        Assert.Equal(2, avisos.Count);
        Assert.Contains("tex_rosto_b.tim", avisos[0], StringComparison.Ordinal);
        Assert.Contains("TEX_ROS1.TIM", avisos[0], StringComparison.Ordinal);
        // o nome com número que já existe de verdade também é respeitado (sempre o mesmo resultado)
        var used = new HashSet<string>(StringComparer.Ordinal) { "TEX_ROST.TIM", "TEX_ROS1.TIM" };
        Assert.Equal("TEX_ROS2", AssetCdStager.UniqueIsoBase("tex_rosto_x", ".TIM", used));
        Assert.Equal("TEX_R10", AssetCdStager.UniqueIsoBase("tex_r10", ".TIM", used));

        // a cópia do CD: as três texturas, com o aviso e sem erro
        AssetStageResult r = AssetCdStager.Stage(_dir);
        Assert.True(r.Success, string.Join("; ", r.Errors));
        Assert.Equal(2, r.Warnings.Count);
        foreach (string n in new[] { "TEX_ROST.TIM", "TEX_ROS1.TIM", "TEX_ROS2.TIM" })
            Assert.True(File.Exists(Path.Combine(_dir, "cd", "ASSETS", "TEXTURES", n)), n);
        Assert.Contains(r.Staged, s => s.CdPath == "\\ASSETS\\TEXTURES\\TEX_ROS2.TIM;1");
    }
}
