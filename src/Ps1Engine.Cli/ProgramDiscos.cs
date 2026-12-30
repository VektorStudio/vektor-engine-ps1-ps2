using Ps1Engine.Core.Build;
using Ps1Engine.Core.CdRom;

namespace Ps1Engine.Cli;

/// <summary>
/// <c>ps1cli discos [projeto]</c> (DT-119): grava um disco por vez (output/game_disco{N}.bin/.cue) e o output/game.m3u a
/// partir do cd/ já compilado e do plano do mundo (build/discos.json). O <c>ps1cli build</c> faz isso sozinho; este
/// comando serve a quem compila com o make direto (o gate emulator).
/// </summary>
public static partial class Program
{
    private static int ExecuteDiscos(string[] args)
    {
        string dir;
        try
        {
            dir = Ps1ProjectBuilder.ResolveProjectDirectory(args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)));
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine($"ERRO: {ex.Message}");
            return 2;
        }
        Ps1ToolchainReport tc = new ToolchainManager().CheckPs1();
        if (!tc.Python.Ok)
        {
            Console.Error.WriteLine($"ERRO: Python {tc.Python.Problem}.");
            return 2;
        }
        MultiDiscoResult r = Ps1MultiDisco.Masterizar(dir, tc.Python.Path!, Console.WriteLine);
        foreach (string e in r.Erros) Console.Error.WriteLine("ERRO: " + e);
        return r.Ok ? 0 : 1;
    }
}
