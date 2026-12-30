using System.Globalization;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

public class AtmospherePresetsTests
{
    private static int P(string s) => int.Parse(s, CultureInfo.InvariantCulture);

    private static string Root()
    {
        string dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "CLAUDE.md"))) dir = Path.GetDirectoryName(dir)!;
        return dir;
    }

    [Fact]
    public void CoreTableMatchesTheGameTable()
    {
        string c = File.ReadAllText(Path.Combine(Root(), "engines", "ps1", "src", "atmosphere.c"));
        var rows = Regex.Matches(c, @"^\s*\[ATMOSPHERE_\w+\]\s*=\s*\{\s*([^}]*)\}", RegexOptions.Multiline);
        Assert.Equal(Ps1AtmospherePresets.All.Length, rows.Count);
        for (int i = 0; i < rows.Count; i++)
        {
            string[] f = rows[i].Groups[1].Value.Split(',').Select(s => s.Trim()).ToArray();
            int Eval(string e) => e.Contains('*') ? P(e.Split('*')[0].Trim()) * Ps1AtmospherePresets.UnitsPerMeter : P(e);
            Ps1AtmospherePresets.Preset p = Ps1AtmospherePresets.All[i];
            Assert.Equal(p.NearZ, Eval(f[0]));
            Assert.Equal(p.FarZ, Eval(f[1]));
            Assert.Equal(p.FovDegrees, P(f[2]));
            Assert.Equal(new[] { p.R, p.G, p.B }, new[] { (byte)P(f[3]), (byte)P(f[4]), (byte)P(f[5]) });
        }
    }

    [Fact]
    public void FogPresetsAreInsideTheHardwareRange()
    {
        foreach (Ps1AtmospherePresets.Preset p in Ps1AtmospherePresets.All.Where(p => p.HasFog))
        {
            int h = Ps1AtmospherePresets.EffectiveH(p);
            Assert.True(Ps1GteDepthQueuing.IsValidRange(p.NearZ, p.FarZ), p.Name);
            Assert.True(p.NearZ * 2 >= h, $"{p.Name}: near < H/2 (a divisão da GTE satura)");
            Ps1GteDepthQueuing.ComputeFogCoefficients(p.NearZ, p.FarZ, h, out short dqa, out int dqb);
            Assert.InRange(Ps1GteDepthQueuing.EvaluateDepthCueFactor(dqa, dqb, h, p.NearZ), 0, 8);
            Assert.InRange(Ps1GteDepthQueuing.EvaluateDepthCueFactor(dqa, dqb, h, p.FarZ), 4088, 4096);
        }
    }

    [Theory]
    [InlineData(45, 386)]
    [InlineData(35, 507)]
    [InlineData(42, 417)]
    public void HFromFovFollowsTheProjection(int fov, int expected)
    {
        Assert.Equal(expected, Ps1AtmospherePresets.HFromFov(fov));
    }

    [Fact]
    public void RoomAtmosphereIsWrittenToTheGeneratedTable()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "atmo_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(tmp, "include"));
        Directory.CreateDirectory(Path.Combine(tmp, "src"));
        try
        {
            var rooms = new List<RoomGraphRoom> { new(7, "Sala", "A.TMD", "A.TIM", -1, -1, -1, 1, 1, 1, 1024, 0, 2, 1, 2) };
            WorldRoomsCodegen.WriteToProject(tmp, "t", rooms, new List<RoomGraphLink>());
            string data = File.ReadAllText(Path.Combine(tmp, "src", "world_rooms_data.c"));
            Assert.Contains("1024, 0, 2, 1, 2, 0, ", data); // depois vêm câmera e entidades (capítulo 3)
            Assert.Contains("uint8_t  atmosphere;", File.ReadAllText(Path.Combine(tmp, "include", "world_rooms.h")));
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }
}
