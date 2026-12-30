using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// P07 (14/11/2026): a engine do PS1 é uma só (<c>engines/ps1</c>), como o SDK. Um projeto de <c>projects/</c> guarda só o
/// que é dele (os dados gerados pelo Studio e o <c>include/jogo_config.h</c>); um arquivo da engine copiado dentro dele
/// volta a divergir e a perder as correções.
/// </summary>
public class EngineUnicaPs1Tests
{
    /// <summary>Os projetos cuja fusão é um passo do P07 ainda em andamento (sai daqui quando a fusão terminar).</summary>
    private static readonly string[] AindaComCopia = ["ValeDoEspinho", "MeuJogoPS1_2D"];
    private static readonly string[] PastasDaEngine = ["src", "include"];

    [Fact]
    public void NenhumProjetoTemCopiaDaEngine()
    {
        string root = WorldRoomsCodegenTests.RepoRoot();
        string engine = Path.Combine(root, "engines", "ps1");
        var nomes = new HashSet<string>(
            PastasDaEngine.SelectMany(p => Directory.EnumerateFiles(Path.Combine(engine, p))).Select(Path.GetFileName)!,
            StringComparer.OrdinalIgnoreCase);
        Assert.Contains("room_render.c", nomes);
        Assert.Contains("main.c", nomes);
        var copias = new List<string>();
        foreach (string proj in Directory.EnumerateDirectories(Path.Combine(root, "projects")))
        {
            string nome = Path.GetFileName(proj);
            if (AindaComCopia.Contains(nome, StringComparer.Ordinal)) continue;
            foreach (string pasta in new[] { "src", "include" })
            {
                string d = Path.Combine(proj, pasta);
                if (!Directory.Exists(d)) continue;
                copias.AddRange(Directory.EnumerateFiles(d).Where(f => nomes.Contains(Path.GetFileName(f))).Select(f => $"{nome}/{pasta}/{Path.GetFileName(f)}"));
            }
        }
        Assert.True(copias.Count == 0, "Cópias da engine dentro dos projetos (a engine é a de engines/ps1): " + string.Join(", ", copias));
    }

    [Fact]
    public void OsJogosCompilamAEngineUnica()
    {
        string root = WorldRoomsCodegenTests.RepoRoot();
        foreach (string nome in new[] { "MeuJogoPS1", "CasaFechada", "FarolDoPs1", "Task_Fools" })
        {
            string mk = File.ReadAllText(Path.Combine(root, "projects", nome, "Makefile"));
            Assert.Contains("ENGINE_DIR ?= ../../engines/ps1", mk, StringComparison.Ordinal);
            Assert.Contains("-I$(ENGINE_DIR)/include", mk, StringComparison.Ordinal);
        }
    }
}
