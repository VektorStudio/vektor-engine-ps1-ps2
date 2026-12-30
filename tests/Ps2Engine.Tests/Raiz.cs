namespace Ps2Engine.Tests;

/// <summary>A raiz do repositório (a pasta com o Ps1EngineStudio.sln).</summary>
internal static class Raiz
{
    internal static string Repo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Ps1EngineStudio.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Raiz do repositório não encontrada.");
    }
}
