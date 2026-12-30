using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>F4: a recarga sozinha (a assinatura dos scripts e dos JSON e a marca que o jogo de teste olha).</summary>
[Collection("Ps2")]
public sealed class Ps2RecargaVigiaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2vigia_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2RecargaVigiaTests() => Directory.CreateDirectory(_dir);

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
    public void AMudancaNoScriptOuNoJsonMudaAAssinaturaEAMarcaSobe()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "Vigia");
        Directory.CreateDirectory(Path.Combine(p, "scripts"));
        File.WriteAllText(Path.Combine(p, "scripts", "jogo.lua"), "function iniciar() end\n");
        string a0 = Ps2Recarga.Assinatura(p);
        Assert.Equal(a0, Ps2Recarga.Assinatura(p));
        Assert.Equal(1, Ps2Recarga.GravarEMarcar(p, []));
        // o build/ não entra na assinatura (a gravação da recarga não se recarrega)
        Assert.Equal(a0, Ps2Recarga.Assinatura(p));
        File.WriteAllText(Path.Combine(p, Ps2Fichas.Arquivo), "{ \"itens\": { \"balas\": { \"max\": 60 } } }");
        string a1 = Ps2Recarga.Assinatura(p);
        Assert.NotEqual(a0, a1);
        Assert.Equal(2, Ps2Recarga.GravarEMarcar(p, []));
        Assert.Contains("FICHAS = {", File.ReadAllText(Path.Combine(p, "build", "jogo.lua")), StringComparison.Ordinal);
        Assert.Equal("2", File.ReadAllText(Path.Combine(p, "build", Ps2Recarga.ArquivoMarca)));
        File.WriteAllText(Path.Combine(p, "scripts", "jogo.lua"), "function iniciar() ps2.log('nova') end\n");
        Assert.NotEqual(a1, Ps2Recarga.Assinatura(p));
    }
}
