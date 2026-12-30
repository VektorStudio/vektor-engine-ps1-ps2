using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A tela de 16 bits do PS2 ("tela": "16" no ps2projeto.json): o build passa TELA=16 para o make (o gate ps2 roda o jogo
/// assim), recusa com o ps2gl (que cuida da tela dele) e recusa um valor que não existe.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2TelaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2tela_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2TelaTests() => Directory.CreateDirectory(_dir);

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
    public void SixteenBitScreenIsRefusedWithPs2glAndUnknownValuesAreRefused()
    {
        if (!_f.Pronto) return; // sem o ps2dev: o gate ps2 diz o que falta
        string p = Ps2Projeto.Criar(_f, _dir, "JogoTela");
        Assert.Equal("32", Ps2Projeto.Info(p)!.Tela);
        Ps2ProjetoInfo info = Ps2Projeto.Info(p)!;
        info.Tela = "16";
        info.Desenho = "ps2gl";
        Ps2Projeto.Salvar(p, info);
        Ps2Build b = Ps2Projeto.Compilar(_f, p);
        Assert.False(b.Ok);
        Assert.Contains(b.Problemas, s => s.Contains("16 bits não vale com o desenho ps2gl", StringComparison.Ordinal));
        info.Tela = "24";
        info.Desenho = "vu1";
        Ps2Projeto.Salvar(p, info);
        b = Ps2Projeto.Compilar(_f, p);
        Assert.False(b.Ok);
        Assert.Contains(b.Problemas, s => s.Contains("\"tela\": \"24\" não existe", StringComparison.Ordinal));
        // a de 16 com a VU1 compila (o make recebe TELA=16)
        info.Tela = "16";
        Ps2Projeto.Salvar(p, info);
        b = Ps2Projeto.Compilar(_f, p);
        Assert.True(b.Ok, string.Join("\n", b.Problemas.Concat(b.Log.TakeLast(10))));
        Assert.Contains(b.Log, l => l.Contains("tela de 16 bits", StringComparison.Ordinal));
        Assert.Contains(b.Log, l => l.Contains("-DPS2_TELA16", StringComparison.Ordinal));
    }
}
