using System.Text.RegularExpressions;
using Ps1Engine.Core.Scripting;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Todo exemplo ```ps1ia do docs/IA_DOS_PERSONAGENS.md compila (a documentação não ensina script quebrado).</summary>
public class AiDocExamplesTests
{
    [Fact]
    public void EveryExampleInTheGuideCompiles()
    {
        string doc = File.ReadAllText(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "IA_DOS_PERSONAGENS.md")));
        var blocks = Regex.Matches(doc, "```ps1ia\\r?\\n(.*?)```", RegexOptions.Singleline).Select(m => m.Groups[1].Value).ToList();
        Assert.True(blocks.Count >= 6, $"só {blocks.Count} exemplos");
        foreach (string b in blocks)
        {
            AiProgram p = AiCompiler.Compile(b);
            Assert.True(p.Ok, p.Character + ": " + string.Join("; ", p.Errors));
            Assert.NotEmpty(p.States);
            // e roda sem passar do limite de instruções nas sensações do autoteste
            Assert.All(AiCompiler.RunCheck(p, AiCompiler.CheckSenses()), t => Assert.Equal(0, t.It.Overrun));
        }
    }
}
