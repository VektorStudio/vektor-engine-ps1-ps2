using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Input;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>A aba Controles do PS2: os nomes do Lua batem com o script.c e os comandos do manual vão e voltam do projeto.</summary>
[Collection("Ps2")]
public sealed class Ps2ControlesTests : IDisposable
{
    private readonly string _projeto = Path.Combine(Raiz.Repo(), "build", "ps2controles_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2ControlesTests() => Directory.CreateDirectory(_projeto);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_projeto, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private static string Fonte(string arquivo) => File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", arquivo));

    [Fact]
    public void EveryLuaNameIsInTheEngineSource()
    {
        string codigo = Fonte("script.c") + Fonte("controle.c");
        foreach ((string botao, string lua) in Ps2ControlesPanel.Botoes())
            Assert.True(codigo.Contains($"\"{lua}\"", StringComparison.Ordinal), $"{botao}: \"{lua}\" não está no script.c nem no controle.c");
    }

    [Fact]
    public void ButtonListIsExactlyTheScriptTable()
    {
        // a tabela BOTOES do script.c: { "nome", PAD_... }
        var doScript = Regex.Matches(Fonte("script.c"), "\\{ \"([a-z0-9]+)\", PAD_[A-Z0-9]+ \\}").Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(doScript);
        Assert.Equal(doScript, Ps2ControlesPanel.Botoes().Select(b => b.NomeLua).ToList());
    }

    [Fact]
    public void PressureNamesAreExactlyTheScriptOnes()
    {
        Match m = Regex.Match(Fonte("script.c"), "nomes\\[CTRL_PRESSOES\\] = \\{([^}]*)\\}");
        Assert.True(m.Success, "o L_pressao mudou de forma no script.c");
        var doScript = Regex.Matches(m.Groups[1].Value, "\"([a-z0-9]+)\"").Select(x => x.Groups[1].Value).ToList();
        Assert.Equal(doScript, Ps2ControlesPanel.BotoesComPressao());
        Assert.All(Ps2ControlesPanel.BotoesComPressao(), p => Assert.Contains(p, Ps2ControlesPanel.Botoes().Select(b => b.NomeLua)));
    }

    [Fact]
    public void SavingAndReadingTheManualCommandsGivesTheSameText()
    {
        Ps2Projeto.Salvar(_projeto, new Ps2ProjetoInfo { Versao = "1.07" });
        const string texto = "Pegar e falar = △ Triângulo\nCorrer = R1 segurado\nPausar = START";
        Assert.Equal(3, Ps2ControlesPanel.GravarTextoComandos(_projeto, texto));
        Assert.Equal(texto, Ps2ControlesPanel.LerTextoComandos(_projeto));
        Assert.Equal("1.07", Ps2Projeto.Info(_projeto)!.Versao); // o resto do projeto fica igual
        Assert.Equal("R1 segurado", Ps2Projeto.Info(_projeto)!.Comandos["Correr"]);
    }

    [Fact]
    public void LinesWithoutEqualsAreLeftOutAndCarriageReturnsAreDropped()
    {
        Ps2Projeto.Salvar(_projeto, new Ps2ProjetoInfo());
        Assert.Equal(1, Ps2ControlesPanel.GravarTextoComandos(_projeto, "linha solta\r\nMirar = L2\r\n = vazio\r\n"));
        Assert.Equal("Mirar = L2", Ps2ControlesPanel.LerTextoComandos(_projeto));
    }

    [Fact]
    public void FolderWithoutPs2ProjectIsRefused()
    {
        Assert.Equal(-1, Ps2ControlesPanel.GravarTextoComandos(_projeto, "Mirar = L2"));
        Assert.False(File.Exists(Path.Combine(_projeto, Ps2ProjetoInfo.FileName)));
        Assert.Equal("", Ps2ControlesPanel.LerTextoComandos(_projeto));
    }

    [AvaloniaFact]
    public void PanelShowsTheLuaNameAndSavesTheCommands()
    {
        Ps2Projeto.Salvar(_projeto, new Ps2ProjetoInfo { Comandos = new() { ["Lanterna"] = "L1" } });
        var p = new Ps2ControlesPanel(_projeto);
        var w = new Window { Width = 900, Height = 900, Content = p };
        w.Show();
        p.Carregar(_projeto);
        Assert.Equal("Lanterna = L1", p.TextoComandos);

        p.Escolher(PadButton.Cross);
        Assert.Contains("ps2.botao(\"x\")", p.Detalhe, StringComparison.Ordinal);
        Assert.Contains("ps2.pressao(\"x\")", p.Detalhe, StringComparison.Ordinal);
        Assert.Contains("Pular", p.Detalhe, StringComparison.Ordinal);
        p.Escolher(PadButton.Start);
        Assert.Contains("ps2.botao(\"start\")", p.Detalhe, StringComparison.Ordinal);
        Assert.Contains("não tem pressão", p.Detalhe, StringComparison.Ordinal);
        p.Escolher(PadButton.L3);
        Assert.Contains("não lê", p.Detalhe, StringComparison.Ordinal);

        p.TextoComandos = "Lanterna = L1\nCorrer = R1";
        Assert.True(p.SalvarComandos());
        Assert.Contains("2 comando(s)", p.Status, StringComparison.Ordinal);
        Assert.Equal("R1", Ps2Projeto.Info(_projeto)!.Comandos["Correr"]);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps2_controles.png"));
        w.Close();
    }
}
