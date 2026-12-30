using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DS3 (17/11/2026, docs/AUDITORIA_DESIGN_STUDIO.md): o papel <c>Mudo</c> é para bordas e o que está desligado, não para
/// texto: no tema clássico ele fica abaixo do contraste de leitura. O texto de apoio usa o <c>Texto3</c>. E os textos das
/// telas montadas por código não usam branco fixo, que some nos temas claros.
/// </summary>
public sealed class TextoLegivelTests
{
    private static string Studio() => Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "src", "Ps1Engine.Studio");

    private static IEnumerable<string> Arquivos(string padrao)
    {
        char sep = Path.DirectorySeparatorChar;
        return Directory.GetFiles(Studio(), padrao, SearchOption.AllDirectories)
            .Where(f => !f.Contains(sep + "obj" + sep, StringComparison.Ordinal) && !f.Contains(sep + "bin", StringComparison.Ordinal));
    }

    [Fact]
    public void NenhumTextoNaCorMudo()
    {
        var achados = new List<string>();
        foreach (string f in Arquivos("*.axaml"))
        {
            string[] linhas = File.ReadAllLines(f);
            for (int i = 0; i < linhas.Length; i++)
            {
                if (linhas[i].Contains("Foreground=\"{tm:C 6C7086}\"", StringComparison.Ordinal)) achados.Add($"{Path.GetFileName(f)}:{i + 1}");
            }
        }
        foreach (string f in Arquivos("*.cs"))
        {
            string[] linhas = File.ReadAllLines(f);
            for (int i = 0; i < linhas.Length; i++)
            {
                string l = linhas[i];
                if (l.Contains("Foreground = Tema.Pincel(Tema.Mudo)", StringComparison.Ordinal) || l.Contains("Foreground = Tema.Pincel(\"#6C7086\")", StringComparison.Ordinal))
                {
                    achados.Add($"{Path.GetFileName(f)}:{i + 1}");
                }
            }
        }
        Assert.Empty(achados);
    }

    [Fact]
    public void AFonteDeMaquinaEUmaSo()
    {
        // DS3 I7 (18/11/2026): o recurso FonteMono (App.axaml) e o Tema.FonteMono; antes, 12 jeitos de escrever "Consolas"
        var achados = new List<string>();
        foreach (string f in Arquivos("*.axaml").Where(f => !f.EndsWith("App.axaml", StringComparison.Ordinal)))
        {
            string t = File.ReadAllText(f);
            if (t.Contains("FontFamily=\"Consolas", StringComparison.Ordinal)) achados.Add(Path.GetFileName(f));
        }
        foreach (string f in Arquivos("*.cs").Where(f => !f.EndsWith("Tema.cs", StringComparison.Ordinal)))
        {
            if (File.ReadAllText(f).Contains("new FontFamily(\"Consolas", StringComparison.Ordinal)) achados.Add(Path.GetFileName(f));
        }
        Assert.Empty(achados);
    }

    [Fact]
    public void ODicaEOAcaoSaoUmSo()
    {
        // DS3 I4 (28/11/2026): o TextBlock.dica e o Button.acao só no App.axaml; uma tela pode ajustar a disposição do
        // botão (a margem, o esticar, a cor do texto sobre um botão colorido), nunca repetir o fundo, o espaço e a fonte.
        // O EditorSomWindow e o EditorPersonagemPanel ficam de fora até as filas que mexem neles (fila-vz e fila-pa) entrarem
        string[] depois = ["EditorSomWindow.axaml", "EditorPersonagemPanel.axaml"];
        var achados = new List<string>();
        foreach (string f in Arquivos("*.axaml").Where(f => !f.EndsWith("App.axaml", StringComparison.Ordinal) && !depois.Contains(Path.GetFileName(f))))
        {
            string t = File.ReadAllText(f);
            if (t.Contains("Selector=\"TextBlock.dica\"", StringComparison.Ordinal)) achados.Add(Path.GetFileName(f) + ": dica");
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(t, "Selector=\"Button\\.acao\">(.*?)</Style>", System.Text.RegularExpressions.RegexOptions.Singleline))
            {
                if (System.Text.RegularExpressions.Regex.IsMatch(m.Groups[1].Value, "Property=\"(Background|Padding|FontSize)\"")) achados.Add(Path.GetFileName(f) + ": acao");
            }
        }
        Assert.Empty(achados);
    }

    [Fact]
    public void OsTextosDasTelasMontadasPorCodigoNaoSaoBrancosFixos()
    {
        // os TextBlocks sobre o fundo do tema; o que é desenhado sobre um fundo escuro de propósito (o Viewport, o vídeo)
        // não entra aqui
        string[] telas = ["Views/Filme3dPanel.cs", "Views/Ps2PreviaWindow.cs", "Views/Ps2ModelosPanel.axaml.cs", "MainWindow.Salas.cs"];
        foreach (string t in telas)
        {
            string texto = File.ReadAllText(Path.Combine(Studio(), t));
            Assert.DoesNotContain("Foreground = Brushes.White", texto, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("Brushes.Gray", File.ReadAllText(Path.Combine(Studio(), "Views", "Ps2CinematicasPanel.axaml.cs")), StringComparison.Ordinal);
    }
}
