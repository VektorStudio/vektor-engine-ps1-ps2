using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Common;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O PS1EngineStudio (21/10): a tela inicial só do PS1. O último projeto é o último de PS1 (mesmo com um de PS2 aberto
/// depois), o bloco do PS2 some e o "Novo" já começa no PS1.
/// </summary>
[Collection("Studio")]
public sealed class EntradaPs1Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "entradaps1_" + Guid.NewGuid().ToString("N")[..8]);

    public EntradaPs1Tests() => Directory.CreateDirectory(_dir);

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

    [AvaloniaFact]
    public void Ps1EntryShowsOnlyThePs1Side()
    {
        // um projeto de PS1 como o Studio reconhece (o Makefile e o src)
        string ps1 = Path.Combine(_dir, "projects", "JogoSoPs1");
        Directory.CreateDirectory(Path.Combine(ps1, "src"));
        File.WriteAllText(Path.Combine(ps1, "Makefile"), "all:\n");
        var c = new EngineConfig { LastProjectPath = ps1, LastPs2ProjectPath = Path.Combine(_dir, "nao_existe"), LastPlatform = "PS2" };
        var vm = new InicioViewModel(_dir, c, _ => { }, Plataforma.PS1);
        Assert.Equal(Plataforma.PS1, vm.Ultimo!.Plataforma);
        Assert.True(vm.MostraPs1);
        Assert.False(vm.MostraPs2);
        Assert.Equal("Vektor Engine - PS1", vm.Titulo);
        vm.NovoCommand.Execute(null);
        Assert.True(vm.PlataformaEscolhida);
        Assert.Equal(Plataforma.PS1, vm.Plataforma);
        var w = new InicioWindow { DataContext = new InicioViewModel(_dir, c, _ => { }, Plataforma.PS1), Width = 760, Height = 700 };
        w.Show();
        Assert.Equal("Vektor Engine - PS1", w.Title);
        Assert.True(w.FindControl<Button>("BlocoPs1")!.IsVisible);
        Assert.False(w.FindControl<Button>("BlocoPs2")!.IsVisible);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps1_entrada.png"));
        w.Close();
    }

    /// <summary>
    /// (04/11/2026) O app do celular na tela inicial, também na do PS1: o estado do APK (achado a partir do programa, que
    /// roda dentro do repositório) e os botões de gerar, instalar pelo cabo e abrir a pasta, ligados.
    /// </summary>
    [AvaloniaFact]
    public void StartScreenShowsThePhoneAppOnPs1()
    {
        var w = new InicioWindow { DataContext = new InicioViewModel(_dir, new EngineConfig(), _ => { }, Plataforma.PS1), Width = 760, Height = 700 };
        w.Show();
        var painel = w.FindControl<AppCelularPainel>("AppCelularView")!;
        Assert.True(painel.IsVisible);
        string estado = painel.Estado.Text ?? "";
        Assert.Contains("APK", estado, StringComparison.Ordinal);
        Assert.DoesNotContain("Não achei a pasta do app", estado, StringComparison.Ordinal);
        Assert.True(painel.Gerar.IsEnabled);
        Assert.True(painel.Instalar.IsEnabled);
        Assert.True(painel.Pasta.IsEnabled);
        w.Close();
    }
}
