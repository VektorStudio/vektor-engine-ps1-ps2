using System.Text.RegularExpressions;
using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// F12 (CLI para IA): o ps1cli describe (limites, arquivos, linguagens, a API C lida dos cabeçalhos de verdade) e as
/// receitas C (toda função citada existe no jogo). O ps1cli run é provado rodando no DuckStation (docs/IA_CRIANDO_JOGOS.md).
/// </summary>
public class CliIaTests
{
    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static string Game => Path.Combine(Root, "projects", "MeuJogoPS1");

    [Fact]
    public void DescribeReadsTheRealHeadersAndListsTheLanguages()
    {
        EngineDescription d = EngineDescription.Build(Game);
        var all = d.RuntimeApi.SelectMany(h => h.Functions.Select(f => (h.Header, f))).ToList();
        Assert.True(all.Count > 200, $"{all.Count} funções");
        Assert.Contains(all, x => x.Header == "ai_vm.h" && x.f.Name == "Ai_Tick" && x.f.Comment.Contains("quadro", StringComparison.Ordinal));
        Assert.Contains(all, x => x.Header == "room_render.h" && x.f.Name == "RoomRender_SetFlashlight" && x.f.Signature.Contains("cos_out", StringComparison.Ordinal));
        Assert.Contains(all, x => x.f.Name == "Combat_SpawnEnemy");
        Assert.DoesNotContain(d.RuntimeApi, h => h.Header.StartsWith("psx", StringComparison.Ordinal)); // o SDK fica de fora
        Assert.All(all, x => Assert.Matches(@"^[A-Za-z_]\w*$", x.f.Name));
        Assert.Contains("entrar_sala", d.Languages["eventos.ps1s: quando"]);
        Assert.Contains("distancia", d.Languages["ia: funções"]);
        Assert.Equal(Core.World.Ps1Budget.LinesPerFrame, d.Hardware["lines_per_frame_ntsc"]);
        Assert.Contains(d.ProjectFiles, f => f.Path == "eventos.ps1s" && f.Exists);
        Assert.Contains(d.Commands, c => c.StartsWith("ps1cli run", StringComparison.Ordinal));
        Assert.All(d.Docs.Concat(d.ProjectFiles.Select(f => f.Doc)), doc => Assert.True(File.Exists(Path.Combine(Root, doc)), doc));
    }

    [Fact]
    public void EveryFunctionInTheRecipesExistsInTheGame()
    {
        string recipes = File.ReadAllText(Path.Combine(Root, "docs", "RECEITAS_C.md"));
        // P07: os cabeçalhos do jogo e os da engine única (engines/ps1/include)
        string headers = string.Join("\n", Directory.EnumerateFiles(Path.Combine(Game, "include"), "*.h")
            .Concat(Directory.EnumerateFiles(Path.Combine(Root, "engines", "ps1", "include"), "*.h")).Select(File.ReadAllText));
        var used = Regex.Matches(recipes, "```c\r?\n(.*?)```", RegexOptions.Singleline)
            .SelectMany(m => Regex.Matches(m.Groups[1].Value, @"\b([A-Z][A-Za-z0-9]*_[A-Za-z0-9_]+)\s*\(").Select(x => x.Groups[1].Value))
            .Distinct().ToList();
        Assert.True(used.Count >= 12, string.Join(", ", used));
        foreach (string f in used) Assert.Matches(new Regex(@"\b" + Regex.Escape(f) + @"\s*\("), headers);
        // e cada receita cita o autoteste que a prova, que existe no emulador
        string emu = File.ReadAllText(Path.Combine(Root, "tools", "verify", "emulator.py")) + File.ReadAllText(Core.Build.AtualizarEngine.CaminhoPs1(Game, "src/main.c"));
        foreach (Match m in Regex.Matches(recipes, @"\*\*([A-Z0-9]+TEST|INPUTPLAY|MUSICRESUME)\*\*"))
        {
            Assert.Contains("PS1ENGINE:" + m.Groups[1].Value, emu, StringComparison.Ordinal);
        }
    }
}
