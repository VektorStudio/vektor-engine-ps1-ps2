using System.Text;
using Ps1Engine.Core.Silicon;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// BIOS identificada pelo conteúdo (versão, data e região do texto da ROM; OpenBIOS; zeros), região da licença do
/// disco, a recomendada e o DuckStation configurado. Usa ROMs falsas geradas no teste (as da Sony não vão para o git)
/// e a OpenBIOS que vem com a engine.
/// </summary>
public sealed class BiosInfoTests : IDisposable
{
    private readonly string _tmp = Path.Combine(Path.GetTempPath(), $"bios_{Guid.NewGuid():N}");

    public BiosInfoTests() => Directory.CreateDirectory(_tmp);

    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    private string Rom(string name, params string[] texts)
    {
        var d = new byte[BiosInfo.Size];
        d[0] = 0x13; // não é só zero
        int pos = 0x7FF00;
        foreach (string t in texts)
        {
            byte[] b = Encoding.Latin1.GetBytes(t);
            b.CopyTo(d, pos);
            pos -= 0x200;
        }
        string p = Path.Combine(_tmp, name);
        File.WriteAllBytes(p, d);
        return p;
    }

    [Fact]
    public void IdentifiesByContent()
    {
        BiosInfo a = BiosInfo.Identify(Rom("x.bin", "Sony Computer Entertainment Inc.", "System ROM Version 4.1 12/16/97 A"));
        Assert.Equal((BiosKind.Sony, "4.1", "12/16/97", 'A'), (a.Kind, a.Version, a.Date, a.Region));
        Assert.True(a.Usable && a.ShowsSonyBoot);
        Assert.Contains("América", a.Label, StringComparison.Ordinal);
        Assert.Equal('E', BiosInfo.Identify(Rom("e.bin", "Sony Computer Entertainment Inc.", "2.2 12/04/95 E")).Region);
        Assert.Equal(('J', "1.1"), (BiosInfo.Identify(Rom("j.bin", "Sony Computer Entertainment Inc.", "1.1 01/22/95")).Region, "1.1"));
        Assert.Equal(("1.0", 'J'), (BiosInfo.Identify(Rom("j10.bin", "Sony Computer Entertainment Inc.")).Version, 'J'));
        BiosInfo open = BiosInfo.Identify(Rom("o.bin", "OpenBIOS"));
        Assert.Equal(BiosKind.OpenBios, open.Kind);
        Assert.True(open.Usable);
        Assert.False(open.ShowsSonyBoot);

        string zeros = Path.Combine(_tmp, "SCPH1001.BIN");
        File.WriteAllBytes(zeros, new byte[BiosInfo.Size]);
        BiosInfo z = BiosInfo.Identify(zeros);
        Assert.Equal(BiosKind.Vazia, z.Kind);
        Assert.False(z.Usable);
        Assert.Contains("só zeros", z.Label, StringComparison.Ordinal);
        File.WriteAllBytes(Path.Combine(_tmp, "pequena.bin"), new byte[1000]);
        Assert.Equal(BiosKind.TamanhoErrado, BiosInfo.Identify(Path.Combine(_tmp, "pequena.bin")).Kind);
        Assert.Equal(BiosKind.NaoExiste, BiosInfo.Identify(Path.Combine(_tmp, "nada.bin")).Kind);
        Assert.Equal(BiosKind.Desconhecida, BiosInfo.Identify(Rom("d.bin", "qualquer coisa")).Kind);
    }

    [Fact]
    public void TheEngineShipsTheOpenBios()
    {
        string root = WorldRoomsCodegenTests.RepoRoot();
        BiosInfo b = BiosInfo.Identify(Path.Combine(root, "tools", "openbios", "openbios.bin"));
        Assert.Equal(BiosKind.OpenBios, b.Kind);
        Assert.Contains("MIT", File.ReadAllText(Path.Combine(root, "tools", "openbios", "LICENSE.txt")), StringComparison.Ordinal);
    }

    [Fact]
    public void LicenseRegionRecommendedAndDuckStation()
    {
        Rom("sony_a.bin", "Sony Computer Entertainment Inc.", "4.1 12/16/97 A");
        Rom("sony_e.bin", "Sony Computer Entertainment Inc.", "4.5 05/25/00 E");
        Rom("sony_a3.bin", "Sony Computer Entertainment Inc.", "3.0 11/18/96 A");
        Rom("open.bin", "OpenBIOS");
        List<BiosInfo> all = BiosInfo.Scan([_tmp]);
        Assert.Equal(4, all.Count);
        Assert.Equal("4.1", BiosInfo.Recommended(all, null)!.Version);       // sem licença: América, a mais nova
        Assert.Equal("4.5", BiosInfo.Recommended(all, 'E')!.Version);
        Assert.Equal(BiosKind.OpenBios, BiosInfo.Recommended([.. all.Where(b => b.Kind == BiosKind.OpenBios)], 'J')!.Kind);

        string proj = Path.Combine(_tmp, "proj");
        Assert.Null(BiosInfo.LicenseRegion(proj));
        Directory.CreateDirectory(Path.Combine(proj, "license"));
        var lic = new byte[16 * 2352];
        Encoding.Latin1.GetBytes("          Licensed  by          Sony Computer Entertainment Euro pe   ").CopyTo(lic, 4 * 2352 + 24);
        File.WriteAllBytes(Path.Combine(proj, "license", "LICENSEE.DAT"), lic);
        Assert.Equal('E', BiosInfo.LicenseRegion(proj));

        string duck = Path.Combine(_tmp, "DuckStation");
        Directory.CreateDirectory(duck);
        File.WriteAllText(Path.Combine(duck, "settings.ini"), "[Main]\nX = 1\n\n[BIOS]\nSearchDirectory = bios\nTTYLogging = true\n\n[Console]\nRegion = Auto\n");
        BiosInfo e = all.Single(b => b.Region == 'E');
        Assert.Contains("PathPAL = sony_e.bin", BiosInfo.UseInDuckStation(e, duck), StringComparison.Ordinal);
        string ini = File.ReadAllText(Path.Combine(duck, "settings.ini"));
        Assert.Contains("[BIOS]\nPathPAL = sony_e.bin\nSearchDirectory = bios", ini.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(duck, "bios", "sony_e.bin")));
        BiosInfo.UseInDuckStation(e, duck); // de novo: troca a linha, não duplica
        Assert.Single(File.ReadAllLines(Path.Combine(duck, "settings.ini")), l => l.StartsWith("PathPAL", StringComparison.Ordinal));
        Assert.Throws<ArgumentException>(() => BiosInfo.UseInDuckStation(BiosInfo.Identify(Path.Combine(_tmp, "nada.bin")), duck));
    }
}
