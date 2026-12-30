using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Build;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>FR3 (20/11/2026): as ferramentas do ps1cli com botão no Studio do PS1 (Ps1FerramentasCli e o painel).</summary>
public sealed class Ps1FerramentasCliTests
{
    [Fact]
    public void AsFerramentasTemNomesUnicosEOProjetoNoLugarCerto()
    {
        Assert.Equal(Ps1FerramentasCli.Todas.Count, Ps1FerramentasCli.Todas.Select(f => f.Id).Distinct().Count());
        Assert.Equal(Ps1FerramentasCli.Todas.Count, Ps1FerramentasCli.Todas.Select(f => f.Rotulo).Distinct().Count());
        FerramentaCli alinhar = Ps1FerramentasCli.Achar("alinhar_aplicar")!;
        Assert.Equal("alinhar|C:\\jogo|--aplicar", string.Join('|', Ps1FerramentasCli.Argumentos(alinhar, @"C:\jogo")));
        Assert.True(alinhar.Muda);
        Assert.Equal("texturas|paleta-sala|X", string.Join('|', Ps1FerramentasCli.Argumentos(Ps1FerramentasCli.Achar("paleta_sala")!, "X")));
        Assert.True(Ps1FerramentasCli.Achar("idioma_traduzir")!.Demorada);
        Assert.Null(Ps1FerramentasCli.Achar("nao_existe"));
        // DS12 (28/11): os samplers da biblioteca inteira, sem o projeto; só o organizar muda (e tem o desfazer)
        Assert.Equal("samplers|simular", string.Join('|', Ps1FerramentasCli.Argumentos(Ps1FerramentasCli.Achar("samplers_simular")!, "X")));
        Assert.False(Ps1FerramentasCli.Achar("samplers_simular")!.Muda);
        Assert.True(Ps1FerramentasCli.Achar("samplers_organizar")!.Muda);
    }

    [Fact]
    public async Task SemOPs1cliAvisaComoRefazer()
    {
        string raiz = Path.Combine(Path.GetTempPath(), "ferr_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(raiz);
        try
        {
            ResultadoFerramenta r = await Ps1FerramentasCli.RodarAsync(raiz, Ps1FerramentasCli.Achar("prova")!, raiz);
            Assert.Equal(127, r.Codigo);
            Assert.Contains("atualizar_executaveis", r.Saida, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(raiz, true);
        }
    }

    [Fact]
    public async Task AProvaRodaPeloPs1cliDeVerdade()
    {
        string raiz = WorldRoomsCodegenTests.RepoRoot();
        if (Ps1FerramentasCli.AcharPs1cli(raiz) == null) return; // sem o tools/bin (outra máquina): o teste acima cobre o aviso
        string jogo = Path.Combine(raiz, "projects", "MeuJogoPS1"); // a prova só lê
        var linhas = new List<string>();
        ResultadoFerramenta r = await Ps1FerramentasCli.RodarAsync(raiz, Ps1FerramentasCli.Achar("prova")!, jogo, l => { lock (linhas) linhas.Add(l); });
        Assert.Contains("[PROVA", r.Saida, StringComparison.Ordinal);
        Assert.NotEmpty(linhas);
        Assert.Equal(r.Saida.Contains("[PROVA OK]", StringComparison.Ordinal) ? 0 : 1, r.Codigo);
    }
}

[Collection("Studio")]
public sealed class Ps1FerramentasPanelTests
{
    [AvaloniaFact]
    public async Task OPainelTemUmBotaoPorFerramentaERecusaSemProjeto()
    {
        var p = new Ps1FerramentasPanel(() => "", () => WorldRoomsCodegenTests.RepoRoot());
        var w = new Window { Content = p };
        w.Show();
        foreach (FerramentaCli f in Ps1FerramentasCli.Todas) Assert.NotNull(FindByName(p, "Ferr_" + f.Id));
        string? status = null;
        p.StatusMudou += s => status = s;
        ResultadoFerramenta r = await p.RodarAsync("prova");
        Assert.Equal(2, r.Codigo);
        Assert.StartsWith("✕", status, StringComparison.Ordinal);
        w.Close();
    }

    private static Button? FindByName(Control raiz, string nome) =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(raiz).OfType<Button>().FirstOrDefault(b => b.Name == nome);
}
