using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>LP2: o teto do personagem da entrega sai do maior personagem gerado do projeto (o jogador e os atores).</summary>
public sealed class Ps2PersMaxTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2persmax_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2PersMaxTests() => Directory.CreateDirectory(Path.Combine(_dir, "src"));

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

    [Fact]
    public void OMaiorPersonagemDoProjetoComPisoETeto()
    {
        // sem os arquivos: o piso (o boneco tem 216)
        Assert.Equal(2048, Ps2Projeto.PersMaxDoProjeto(_dir));
        File.WriteAllText(Path.Combine(_dir, "src", "personagem_ia.c"), "const PersIa g_PersIaElf = { 3000, 20, 4, g_PersIaPos };\n");
        File.WriteAllText(Path.Combine(_dir, "src", "atores_ia.c"),
            "const PersIa g_AtorZumbi = { 4100, 18, 3, 0 };\nconst PersIa g_AtorCao = {\n 900, 10, 2, 0 };\n");
        Assert.Equal(4352, Ps2Projeto.PersMaxDoProjeto(_dir)); // 4100 para o múltiplo de 256 acima
        File.WriteAllText(Path.Combine(_dir, "src", "personagem_ia.c"), "const PersIa g_PersIaElf = { 20000, 20, 4, 0 };\n");
        Assert.Equal(13500, Ps2Projeto.PersMaxDoProjeto(_dir)); // nunca acima do teto de sempre
    }
}
