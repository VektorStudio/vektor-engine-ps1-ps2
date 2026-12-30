using Ps1Engine.Core.Build;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Item 58, 4b: o modo demonstração. O roteiro guarda os segundos parado na tela de início (0 = desligado) e o
/// game_flow_data.c leva o número; a fita vira o cd/DEMO.BIN (até 3600 quadros).
/// </summary>
public class DemonstracaoTests
{
    private static byte[] Fita(int frames)
    {
        var b = new byte[24 + 12 * frames];
        System.Text.Encoding.ASCII.GetBytes("PS1FITA1").CopyTo(b, 0);
        BitConverter.GetBytes(frames).CopyTo(b, 8);
        BitConverter.GetBytes(frames).CopyTo(b, 12);
        BitConverter.GetBytes(0xCAFEu).CopyTo(b, 16);
        return b;
    }

    [Fact]
    public void TheFlowKeepsTheSecondsAndTheGameGetsThem()
    {
        var f = new GameFlowDef();
        Assert.Equal(20, f.DemoSeconds);
        Assert.Equal(20, f.Clone().DemoSeconds);
        f.DemoSeconds = 3;
        Assert.Contains(f.Validate(null), p => p.Contains("demonstração", StringComparison.Ordinal));
        f.DemoSeconds = 0;
        Assert.DoesNotContain(f.Validate(null), p => p.Contains("demonstração", StringComparison.Ordinal));

        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            GameFlowDef flow = GameFlowDef.Load(proj);
            flow.DemoSeconds = 30;
            flow.Save(proj);
            WorldBuildResult r = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "game_flow_data.c"));
            Assert.Matches(@", (60|30), 30, 0, 0, \d+, [01],\s*\n\s+\d+, \d+,", c);
            Assert.Contains("uint8_t demo_seconds;", File.ReadAllText(Path.Combine(proj, "include", "game_flow.h")), StringComparison.Ordinal);
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    [Fact]
    public void TheTapeGoesToTheDiscAsTheDemo()
    {
        string dir = Path.Combine(Path.GetTempPath(), "demo_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string tape = Path.Combine(dir, "p.fita");
            File.WriteAllBytes(tape, Fita(600));
            var problems = new List<string>();
            string? d = TapeSession.UseAsDemo(dir, tape, problems);
            Assert.Empty(problems);
            Assert.Equal(Path.Combine(dir, "cd", "DEMO.BIN"), d);
            Assert.Equal(File.ReadAllBytes(tape), File.ReadAllBytes(d!));

            File.WriteAllBytes(tape, Fita(TapeSession.DemoMaxFrames + 1)); // longa demais para o tape.c
            Assert.Null(TapeSession.UseAsDemo(dir, tape, problems));
            Assert.Contains(problems, p => p.Contains("3600", StringComparison.Ordinal));
            File.WriteAllBytes(tape, [1, 2, 3]);
            problems.Clear();
            Assert.Null(TapeSession.UseAsDemo(dir, tape, problems));
            Assert.Contains(problems, p => p.Contains("PS1FITA1", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
