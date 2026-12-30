using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// GP8 (20/11/2026): as texturas por regra pelo Studio (<see cref="Ps2TexturasRegra"/>): a lista de materiais é a do
/// gerador (tools/texturas_ps2.py --lista); a textura, a folha 2 x 2 e a receita vão para assets/texturas_regra; a areia
/// ondulada emenda; os valores que o PS2 não leva são recusados sem rodar nada.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2TexturasRegraTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2texr_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2TexturasRegraTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); }
        catch (IOException) { /* pasta temporária */ }
    }

    private static string Raiz => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public async Task AAreiaSaiComAFolhaEAReceitaEOsMateriaisSaoOsDoGerador()
    {
        var t = new Ps2TexturasRegra(Raiz, new IaExecutorProcesso());
        if (t.Falta().Count > 0) return; // sem o Python da Produção IA nesta cópia
        // a lista do Studio é a do gerador
        IaExecucao lista = await new IaExecutorProcesso().RodarAsync(IaFerramentas.DoRepositorio(Raiz).Python, [t.Gerador, "--lista"],
            new Dictionary<string, string>(), TimeSpan.FromMinutes(1), CancellationToken.None);
        var doGerador = lista.Texto.Split('\n').Select(l => l.Trim()).Where(l => l.Contains(':', StringComparison.Ordinal)).Select(l => l[..l.IndexOf(':', StringComparison.Ordinal)]).ToList();
        Assert.Equal(doGerador, Ps2TexturasRegra.Materiais.Select(m => m.Nome));

        Ps2TexturaGerada r = await t.GerarAsync(_dir, "areia", 64, 4, 7);
        Assert.True(r.Ok, r.Mensagem);
        Assert.True(File.Exists(r.Arquivo) && File.Exists(r.Folha) && File.Exists(r.Receita));
        Assert.StartsWith(Path.Combine(_dir, "assets", Ps2TexturasRegra.Pasta), r.Arquivo!, StringComparison.Ordinal);
        using var folha = SkiaSharp.SKBitmap.Decode(r.Folha);
        Assert.Equal(128, folha.Width); // 2 x 2 do lado de 64
        Assert.Contains("até você aprovar", r.Mensagem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RecusaOQueOPs2NaoLeva()
    {
        var t = new Ps2TexturasRegra(Raiz, new IaExecutorProcesso());
        if (t.Falta().Count > 0) return;
        Assert.False((await t.GerarAsync(_dir, "lava", 128, 8)).Ok);
        Assert.Contains("64, 128 ou 256", (await t.GerarAsync(_dir, "terra", 100, 8)).Mensagem, StringComparison.Ordinal);
        Assert.Contains("4 (16 cores)", (await t.GerarAsync(_dir, "terra", 128, 6)).Mensagem, StringComparison.Ordinal);
        Assert.Contains("#rrggbb", (await t.GerarAsync(_dir, "terra", 128, 8, 1, ["vermelho"])).Mensagem, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_dir, "assets", Ps2TexturasRegra.Pasta)));
    }
}
