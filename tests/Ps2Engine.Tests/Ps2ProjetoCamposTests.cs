using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DT-400 (21/10): um Studio mais velho que o projeto apagava, ao salvar, os campos do ps2projeto.json que ele não
/// conhecia (no Farol: o "pacoteKb", o "skinNaBorda" e a "oclusao"; o jogo ficou sem memória para os pacotes do quadro).
/// Agora o que o Studio não conhece volta para o arquivo como veio.
/// </summary>
public sealed class Ps2ProjetoCamposTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2campos_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2ProjetoCamposTests() => Directory.CreateDirectory(_dir);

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
    public void FieldsThisStudioDoesNotKnowSurviveTheSave()
    {
        File.WriteAllText(Path.Combine(_dir, Ps2ProjetoInfo.FileName),
            """{ "plataforma": "PS2", "nome": "Teste", "campoDoFuturo": { "ligado": true, "raio": 1.5 }, "outroNovo": [1, 2, 3] }""");
        Ps2ProjetoInfo info = Ps2Projeto.Info(_dir)!;
        Assert.Equal("Teste", info.Nome);
        info.Nome = "Teste 2";
        Ps2Projeto.Salvar(_dir, info);
        string json = File.ReadAllText(Path.Combine(_dir, Ps2ProjetoInfo.FileName));
        Assert.Contains("\"campoDoFuturo\"", json, StringComparison.Ordinal);
        Assert.Contains("\"raio\": 1.5", json, StringComparison.Ordinal);
        Assert.Contains("\"outroNovo\"", json, StringComparison.Ordinal);
        Assert.Contains("Teste 2", json, StringComparison.Ordinal);
    }
}
