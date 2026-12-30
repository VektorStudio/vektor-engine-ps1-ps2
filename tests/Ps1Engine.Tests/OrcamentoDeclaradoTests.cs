using Ps1Engine.Core.Build;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// P4 (30/10): o orçamento declarado no certificacao.json vai para o console no game_flow_data.c: as linhas do quadro do
/// robô ("linhas_quadro", até as de 30 quadros por segundo) e a folga da pilha ("pilha_livre_kb"); sem o arquivo, 0 (o
/// padrão da engine).
/// </summary>
public sealed class OrcamentoDeclaradoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "orc_" + Guid.NewGuid().ToString("N"));

    public OrcamentoDeclaradoTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void SemOArquivoFicaOPadrao()
    {
        string c = GameFlowCodegen.OrcamentoSource(_dir);
        Assert.Contains("g_OrcamentoLinhas = 0;", c, StringComparison.Ordinal);
        Assert.Contains("g_OrcamentoPilhaKb = 0;", c, StringComparison.Ordinal);
    }

    [Fact]
    public void ODeclaradoVaiParaOConsole()
    {
        new CertificationFile { Subsistemas = new() { ["linhas_quadro"] = 480, ["pilha_livre_kb"] = 24 } }.Save(_dir);
        string c = GameFlowCodegen.OrcamentoSource(_dir);
        Assert.Contains("g_OrcamentoLinhas = 480;", c, StringComparison.Ordinal);
        Assert.Contains("g_OrcamentoPilhaKb = 24;", c, StringComparison.Ordinal);
        // acima do hardware (2 x 263 a 30 quadros por segundo) não passa
        new CertificationFile { Subsistemas = new() { ["linhas_quadro"] = 9000 } }.Save(_dir);
        Assert.Contains($"g_OrcamentoLinhas = {2 * Ps1Budget.LinesPerFrame};", GameFlowCodegen.OrcamentoSource(_dir), StringComparison.Ordinal);
        // e o game_flow_data.c do projeto leva as duas linhas
        GameFlowCodegen.WriteToProject(_dir, new GameFlowDef());
        string data = File.ReadAllText(Path.Combine(_dir, "src", "game_flow_data.c"));
        Assert.Contains("const uint16_t g_OrcamentoLinhas", data, StringComparison.Ordinal);
        Assert.Contains("g_OrcamentoPilhaKb", File.ReadAllText(Path.Combine(_dir, "include", "game_flow.h")), StringComparison.Ordinal);
    }
}
