using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Build;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>CP6: as linguagens reais de cada console; o C++ só com a prova do g++; a tela não deixa escolher a que falta.</summary>
[Collection("Studio")]
public sealed class LinguagensDoConsoleTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ling_" + Guid.NewGuid().ToString("N")[..8]);

    public LinguagensDoConsoleTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void EachConsoleListsItsRealLanguagesAndNeverPython()
    {
        string repo = WorldRoomsCodegenTests.RepoRoot();
        var ps1 = LinguagensDoConsole.Conferir(repo, ps2: false, (_, _) => (1, "sem g++"));
        Assert.Equal(["c", "roteiro", "ia", "nos", "cpp", "python"], ps1.Select(l => l.Chave));
        Assert.False(ps1.Single(l => l.Chave == "python").Disponivel);
        var ps2 = LinguagensDoConsole.Conferir(repo, ps2: true, (_, _) => (1, "sem g++"));
        Assert.Equal(["c", "lua", "nos", "cpp", "python"], ps2.Select(l => l.Chave));
    }

    [Fact]
    public void CppIsOfferedOnlyWhenTheProofCompiles()
    {
        string gcc = Path.Combine(_dir, "x-gcc.exe"), gpp = Path.Combine(_dir, "x-g++.exe");
        File.WriteAllText(gcc, "");
        Assert.False(LinguagensDoConsole.Cpp(gcc, false, (_, _) => (0, "")).Disponivel); // sem o g++ ao lado
        File.WriteAllText(gpp, "");
        var falhou = LinguagensDoConsole.Cpp(gcc, false, (_, _) => (1, "cc1plus: erro"));
        Assert.False(falhou.Disponivel);
        Assert.Contains("cc1plus: erro", falhou.Detalhe, StringComparison.Ordinal);
        var ok = LinguagensDoConsole.Cpp(gcc, false, (_, a) => { File.WriteAllBytes(a[^1], new byte[700]); return (0, ""); });
        Assert.True(ok.Disponivel);
        Assert.Contains("700 bytes de objeto", ok.Detalhe, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void TheWindowSavesTheChoiceAndDisablesWhatIsMissing()
    {
        var lista = new List<LinguagemDoConsole> { new("c", "C", true, "ok"), new("roteiro", "Roteiro", true, "ok"), new("cpp", "C++", false, "sem g++") };
        var w = new LinguagensWindow(_dir, _dir, false, lista);
        Assert.True(w.Opcoes[0].IsChecked); // o C é o padrão
        Assert.False(w.Opcoes[2].IsEnabled);
        w.Opcoes[1].IsChecked = true;
        Assert.Equal("roteiro", LinguagensDoConsole.Escolhida(_dir));
        Assert.Throws<InvalidOperationException>(() => LinguagensDoConsole.Escolher(_dir, lista[2]));
        // CP7: o relatório no Studio, com o erro clicável (o botão leva o arquivo e a linha)
        w.MostrarRelatorio(_dir, new RelatorioDeCodigo([new("codigo/jogo.c", 4, "unused variable 'x'")], ["jogo_iniciar"], 0, 0, 0, "0 bytes", ["⚠ x"]));
        Assert.Contains(w.Relatorio.Children.OfType<Avalonia.Controls.Button>(), b => (string)b.Content! == "codigo/jogo.c:4: unused variable 'x'");
    }
}
