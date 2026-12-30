using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DS11 b (20/11/2026): a sub-aba 🎞 Abertura e telas do Diretor do PS2 dá tela à abertura em fases, ao "não pular", à
/// demonstração e às imagens de assets/telas, que antes só existiam no ps2projeto.json. Gravar mexe só nesses campos.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2AberturaPanelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Raiz.Repo(), "build", "ps2abertura_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2AberturaPanelTests() => Directory.CreateDirectory(_dir);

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

    /// <summary>O controle pelo nome na árvore (os do painel feito em C# não estão num escopo de nomes do XAML).</summary>
    private static T Achar<T>(Control raiz, string nome) where T : Control =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(raiz).OfType<T>().First(c => c.Name == nome);

    private string ImagemPng(string nome)
    {
        string arq = Path.Combine(_dir, nome);
        using var bmp = new SkiaSharp.SKBitmap(64, 64);
        bmp.Erase(new SkiaSharp.SKColor(200, 40, 40));
        using SkiaSharp.SKData d = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(arq, d.ToArray());
        return arq;
    }

    [AvaloniaFact]
    public void PorImagemCriarFasesEGravarSoOsCamposDaAbertura()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoAbertura");
        Ps2ProjetoInfo antes = Ps2Projeto.Info(p)!;
        var painel = new Ps2AberturaPanel(p);
        var w = new Window { Content = painel };
        w.Show();
        try
        {
            Assert.NotNull(painel.PorImagem(ImagemPng("Logo Estudio.png")));
            Assert.True(File.Exists(Path.Combine(p, Ps2Imagens.Pasta, "Logo Estudio.png")));
            painel.NovaFase();
            painel.NovaFase();
            Assert.Equal(2, painel.Fases.Count);
            Assert.Equal("logo_estudio", painel.Fases[0].Imagem); // o nome no jogo
            Assert.Empty(painel.Conferir());
            Achar<CheckBox>(painel, "AberturaSemPularBox").IsChecked = true;
            Achar<NumericUpDown>(painel, "DemonstracaoBox").Value = 30;
            Assert.True(painel.Gravar());

            Ps2ProjetoInfo depois = Ps2Projeto.Info(p)!;
            Assert.Equal(2, depois.Abertura!.Count);
            Assert.True(depois.AberturaSemPular);
            Assert.Equal(30, depois.Demonstracao);
            // os outros campos ficaram como estavam
            Assert.Equal(antes.Desenho, depois.Desenho);
            Assert.Equal(antes.Nome, depois.Nome);
        }
        finally
        {
            w.Close();
        }
    }

    [AvaloniaFact]
    public void ODemonstracaoForaDaFaixaEAImagemQueSumiuSaoRecusadas()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoErrado");
        var painel = new Ps2AberturaPanel(p);
        var w = new Window { Content = painel };
        w.Show();
        try
        {
            Achar<NumericUpDown>(painel, "DemonstracaoBox").Value = 3;
            Assert.Contains(painel.Conferir(), x => x.Contains("demonstração", StringComparison.Ordinal));
            Assert.False(painel.Gravar());
            Achar<NumericUpDown>(painel, "DemonstracaoBox").Value = 0;
            // uma fase que aponta para uma imagem que não está em assets/telas
            Ps2ProjetoInfo info = Ps2Projeto.Info(p)!;
            info.Abertura = [new Ps2FaseAbertura { Imagem = "nao_existe" }];
            Ps2Projeto.Salvar(p, info);
            painel.Ler();
            Assert.Contains(painel.Conferir(), x => x.Contains("nao_existe", StringComparison.Ordinal));
        }
        finally
        {
            w.Close();
        }
    }
}
