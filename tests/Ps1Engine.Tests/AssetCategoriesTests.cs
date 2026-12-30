using System.Globalization;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Limite de triângulos por categoria de modelo (custo medido neste motor), na regra de peso e na importação.</summary>
public class AssetCategoriesTests
{
    [Fact]
    public void LimitsAndLevels()
    {
        Assert.Equal(300, AssetCategories.Limit(AssetCategory.Jogador));
        Assert.Equal(300, AssetCategories.Limit(AssetCategory.Inimigo));
        Assert.Equal(300, AssetCategories.Limit(AssetCategory.Cenario));
        Assert.Equal(120, AssetCategories.Limit(AssetCategory.Objeto));
        Assert.Equal(BudgetLevel.Ok, AssetCategories.Level(AssetCategory.Cenario, 300));
        Assert.Equal(BudgetLevel.Aviso, AssetCategories.Level(AssetCategory.Cenario, 301));
        Assert.Equal(BudgetLevel.Excesso, AssetCategories.Level(AssetCategory.Cenario, 601));
        Assert.Null(AssetCategories.ImportWarning("Caixa", AssetCategory.Objeto, 12));
        Assert.Contains("o limite de objeto do cenário neste motor é 300", AssetCategories.ImportWarning("Carro", AssetCategory.Cenario, 900)!, StringComparison.Ordinal);
    }

    [Fact]
    public void CategoryComesFromTheRoleOrTheKind()
    {
        Assert.Equal(AssetCategory.Inimigo, AssetCategories.Of(new SceneObject { Profile = new CharacterProfile { Role = CharacterRole.Inimigo } }));
        Assert.Equal(AssetCategory.Jogador, AssetCategories.Of(new SceneObject { Profile = new CharacterProfile { Role = CharacterRole.Jogador } }));
        Assert.Equal(AssetCategory.Objeto, AssetCategories.Of(new SceneObject { Kind = ObjectKind.Entity }));
        Assert.Equal(AssetCategory.Cenario, AssetCategories.Of(new SceneObject { Kind = ObjectKind.Scenery }));
    }

    [Fact]
    public void SampleRoomIsWithinTheLimitsAndAHeavyPropIsFlagged()
    {
        string proj = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1");
        var doc = new SceneDocument();
        doc.ReplaceAll(SceneFile.Load(Path.Combine(proj, "scenes", "sala_1.ps1scene.json")));
        BudgetInput input = Ps1Budget.FromScene(doc, 256, 204);
        // o cão (252) e o corvo (132) são personagens inteiros (todas as peças), dentro de 300
        Assert.Contains(input.Models, m => m.Category == AssetCategory.Inimigo && m.Triangles == 252);
        Assert.Contains(input.Models, m => m.Category == AssetCategory.Jogador && m.Triangles == 204);
        BudgetRule ok = Ps1Budget.Evaluate(input).Single(r => r.Name == "Peso por categoria");
        Assert.Equal(BudgetLevel.Ok, ok.Level);

        // uma esfera de 32 x 16 (992 triângulos) como objeto do cenário: excesso, citada pelo nome
        doc.Add(Primitives.Sphere(1, 32, 16), "Esfera pesada", new System.Numerics.Vector3(0, -1, 4));
        BudgetRule heavy = Ps1Budget.Evaluate(Ps1Budget.FromScene(doc, 256, 204)).Single(r => r.Name == "Peso por categoria");
        Assert.Equal(BudgetLevel.Excesso, heavy.Level);
        Assert.Contains("Esfera pesada (", heavy.Advice, StringComparison.Ordinal);
    }
}

/// <summary>Importar um modelo pesado avisa na barra de status e no log.</summary>
[Collection("Studio")]
public sealed class AssetCategoriesUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public AssetCategoriesUiTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    /// <summary>OBJ de uma grade de n x n quadrados (2·n² triângulos).</summary>
    private static string Grid(string path, int n)
    {
        var sb = new StringBuilder();
        for (int z = 0; z <= n; z++) for (int x = 0; x <= n; x++) sb.Append(CultureInfo.InvariantCulture, $"v {x * 0.1f} 0 {z * 0.1f}\n");
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                int a = z * (n + 1) + x + 1, b = a + 1, c = a + n + 1, d = c + 1;
                sb.Append(CultureInfo.InvariantCulture, $"f {a} {c} {b}\nf {b} {c} {d}\n");
            }
        }
        File.WriteAllText(path, sb.ToString());
        return path;
    }

    [AvaloniaFact]
    public void HeavyImportWarns()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        string dir = Path.GetDirectoryName(_project)!;
        w.LoadMeshIntoViewport(Grid(Path.Combine(dir, "leve.obj"), 5)); // 50 triângulos
        Assert.StartsWith("✔ Importado", w.FindControl<TextBlock>("GlobalStatusText")?.Text ?? "✔ Importado", StringComparison.Ordinal);
        w.LoadMeshIntoViewport(Grid(Path.Combine(dir, "pesado.obj"), 20)); // 800 triângulos
        string status = w.FindControl<TextBlock>("GlobalStatusText")?.Text ?? string.Empty;
        Assert.Contains("pesado", status, StringComparison.Ordinal);
        Assert.Contains("800 triângulos", status, StringComparison.Ordinal);
        w.Close();
    }
}
