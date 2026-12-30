using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>U4: o ps1cli ps2 npcs (a conta por tipo de NPC e a multidão medida).</summary>
public sealed class Ps2NpcsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2npcs_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2NpcsTests() => Directory.CreateDirectory(Path.Combine(_dir, "build"));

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
    public void AContaDoAtorEAMedidaDoPercurso()
    {
        string glb = Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "teste", "personagem_teste.glb");
        File.WriteAllText(Path.Combine(_dir, "atores.json"), "[{\"nome\": \"passante\", \"fonte\": \"" + glb.Replace("\\", "\\\\", StringComparison.Ordinal) + "\"}]");
        var problemas = new List<string>();
        List<ContaNpc> contas = Ps2Npcs.Contas(_dir, problemas);
        Assert.Empty(problemas);
        ContaNpc c = Assert.Single(contas);
        Assert.True(c.Vertices > 0 && c.Ossos > 0);
        Assert.Equal(c.Vertices * Ps2Npcs.BytesVertice, c.BytesMalha);
        Assert.Equal(c.Quadros * c.Ossos * Ps2Npcs.BytesMatriz, c.BytesClipes);
        Assert.Equal(c.BytesMalha + c.Ossos * Ps2Npcs.BytesMatriz, c.BytesPorInstancia);

        string semMedida = Ps2Npcs.Relatorio(_dir);
        Assert.Contains("passante:", semMedida, StringComparison.Ordinal);
        Assert.Contains("Sem medida", semMedida, StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(_dir, "build", "ps2engine.log"),
            "PS2ENGINE:LUA PERCURSO FIM 1 pontos\nPS2ENGINE:LUA PERCURSO_MULTIDAO 1024 de 1024 vivos, 32 desenhados (passante): 60.0 fps, pior quadro 17.4 ms; ee 2312 dma 277 vu1 277 gs 273 us\n");
        Assert.Contains("Medido no último percurso: PERCURSO_MULTIDAO 1024 de 1024 vivos", Ps2Npcs.Relatorio(_dir), StringComparison.Ordinal);
    }
}
