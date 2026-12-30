using System.Text.Json;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Studio.Idiomas;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Os idiomas da interface (03/12/2026): os dicionários EN e ES cobrem os textos fixos das telas e a troca acontece.</summary>
[Collection("Studio")]
public sealed class IdiomasStudioTests
{
    private static string Studio() => Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "src", "Ps1Engine.Studio");

    private static readonly string[] Atributos = ["Text", "Content", "Header", "ToolTip.Tip", "Watermark", "Title"];

    /// <summary>Os mesmos textos do tools/i18n/extrair_textos.py.</summary>
    private static HashSet<string> TextosDasTelas()
    {
        var t = new HashSet<string>(StringComparer.Ordinal);
        foreach (string f in Directory.GetFiles(Studio(), "*.axaml", SearchOption.AllDirectories))
        {
            if (f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") || f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
            foreach (var el in XDocument.Load(f).Descendants())
                foreach (var a in el.Attributes())
                {
                    if (!Atributos.Contains(a.Name.LocalName)) continue;
                    string v = a.Value.Trim();
                    if (v.Length > 0 && v[0] != '{' && v.Any(char.IsLetter)) t.Add(v);
                }
        }
        return t;
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("es-ES")]
    public void EveryFixedTextOfTheScreensHasATranslation(string idioma)
    {
        var dic = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(Studio(), "Idiomas", idioma + ".json")))!;
        var faltam = TextosDasTelas().Where(x => !dic.TryGetValue(x, out var tr) || string.IsNullOrWhiteSpace(tr)).ToList();
        Assert.True(faltam.Count == 0, $"{faltam.Count} textos sem tradução em {idioma}: " + string.Join(" | ", faltam.Take(5)));
    }

    [AvaloniaFact]
    public void ApplyingTheDictionarySwapsTheTextsAndPortugueseLeavesThemAlone()
    {
        string pasta = Path.Combine(Studio(), "Idiomas");
        var b = new Button { Content = "🇧🇷 Português do Brasil (PT-BR)" };
        var tb = new TextBlock { Text = "texto que não está no dicionário" };
        var w = new Window { Content = new StackPanel { Children = { b, tb } } };
        try
        {
            Assert.True(Traducao.Carregar("en-US", pasta));
            Traducao.Aplicar(w);
            Assert.NotEqual("🇧🇷 Português do Brasil (PT-BR)", b.Content);
            Assert.Equal("texto que não está no dicionário", tb.Text);
        }
        finally
        {
            Assert.False(Traducao.Carregar("pt-BR", pasta));
        }
        Assert.Equal("pt-BR", Traducao.Idioma);
        Assert.Equal("abc", Traducao.T("abc"));
        // o embutido no Studio (o que o .exe de arquivo único usa)
        Assert.True(Traducao.Carregar("es-ES"));
        Assert.Equal("🇧🇷 Portugués de Brasil (PT-BR)", Traducao.T("🇧🇷 Português do Brasil (PT-BR)"));
        Assert.False(Traducao.Carregar("pt-BR"));
    }

    /// <summary>O que se digita num campo nunca é traduzido (o TextBox divide o TextBlock.TextProperty).</summary>
    [AvaloniaFact]
    public void TheTypedTextOfABoxIsNeverTranslated()
    {
        try
        {
            Assert.True(Traducao.Carregar("en-US", Path.Combine(Studio(), "Idiomas")));
            Traducao.LigarTroca();
            var tx = new TextBox { Text = "Altura" };
            var tb = new TextBlock { Text = "Altura" };
            Assert.Equal("Altura", tx.Text);
            Assert.Equal("Height", tb.Text);
        }
        finally
        {
            Traducao.Carregar("pt-BR");
        }
    }

    /// <summary>A janela principal inteira em inglês e em espanhol: troca os textos sem quebrar (e a foto, com IDIOMAS_SAIDA).</summary>
    [AvaloniaTheory]
    [InlineData("en-US")]
    [InlineData("es-ES")]
    public void TheMainWindowOpensTranslated(string idioma)
    {
        string pasta = Path.Combine(Studio(), "Idiomas");
        // a mesma montagem do StudioHeadlessTests: um projeto copiado, a pasta atual na raiz dele
        string projeto = CliContractsTests.CopyGameProjectToTemp();
        string raiz = Path.GetFullPath(Path.Combine(projeto, "..", ".."));
        string antes = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(raiz);
        File.WriteAllText(Path.Combine(raiz, "config.ini"), "[Project]\nlast_project_path = " + projeto + "\n");
        Ps1Engine.Studio.ProjectContext.SetProject(projeto);
        Assert.True(Traducao.Carregar(idioma, pasta));
        Traducao.LigarTroca(); // como o Studio abre: o texto se traduz ao chegar (XAML, modelos e o que o C# monta)
        var w = new Ps1Engine.Studio.MainWindow { Width = 1400, Height = 900 };
        try
        {
            w.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain(w.GetLogicalDescendants().OfType<Button>(), b => b.Content as string == "▼ Inspetor de Modelos");
            var abas = w.GetLogicalDescendants().OfType<TabItem>().Select(t => t.Header as string).Where(h => h != null).ToList();
            Assert.NotEmpty(abas);
            Assert.DoesNotContain("🌐 Idioma (Localization)", abas); // a aba do idioma saiu traduzida
            if (Environment.GetEnvironmentVariable("IDIOMAS_SAIDA") is { } saida)
            {
                Directory.CreateDirectory(saida);
                Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)?.Save(Path.Combine(saida, $"studio_{idioma}.png"));
            }
        }
        finally
        {
            Traducao.Carregar("pt-BR", pasta);
            w.Close();
            Directory.SetCurrentDirectory(antes);
            try { CliContractsTests.DeleteTempProject(projeto); } catch (IOException) { }
        }
    }
}
