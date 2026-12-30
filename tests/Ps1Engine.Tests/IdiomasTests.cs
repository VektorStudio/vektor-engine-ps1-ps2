using System.Globalization;
using System.Text.RegularExpressions;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>E3: os idiomas do PS1 (o hash do lang.c, a coleta dos textos e a tabela gerada).</summary>
public sealed class IdiomasTests : IDisposable
{
    private readonly string _proj = Path.Combine(Path.GetTempPath(), "ps1idioma_" + Guid.NewGuid().ToString("N"));

    public IdiomasTests() => Directory.CreateDirectory(Path.Combine(_proj, "src"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_proj, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [Fact]
    public void TheHashIsTheFnv1aOfTheUtf8Bytes()
    {
        Assert.Equal(0x811C9DC5u, Idiomas.Hash(""));   // a base do FNV-1a de 32 bits
        Assert.Equal(0xE40C292Cu, Idiomas.Hash("a"));  // o valor publicado do FNV-1a para "a"
        Assert.NotEqual(Idiomas.Hash("VOLTAR"), Idiomas.Hash("VOLTAR "));
    }

    [Fact]
    public void WithoutTheFileTheTableIsEmptyAndWithItTheTextsComeInOrder()
    {
        File.WriteAllText(Path.Combine(_proj, "src", "scripts_data.c"),
            "#include \"script_vm.h\"\nconst char *const g_ScriptStrings[4] = {\n    \"O QUADRO ESTA LIGADO.\",\n    \"PORTA\",\n    \"\\\\ASSETS\\\\X.VAG;1\",\n    \"A LUZ PISCA.\",\n};\n");
        var p = new List<string>();
        Assert.Contains("só português", Idiomas.Gerar(_proj, p), StringComparison.Ordinal);
        Assert.Contains("g_LangEnCount = 0;", File.ReadAllText(Path.Combine(_proj, "src", "lang_data.c")), StringComparison.Ordinal);
        // com o arquivo: os textos do jogo entram (sem o id do som e sem o caminho), um deles traduzido
        Idiomas.Gravar(_proj, new ArquivoTraducao { Textos = [new TextoTraduzido { Pt = "O QUADRO ESTA LIGADO.", En = "THE FUSE BOX IS ON." }] });
        Idiomas.Gerar(_proj, p);
        Assert.Empty(p);
        ArquivoTraducao a = Idiomas.Ler(_proj)!;
        Assert.Equal(["O QUADRO ESTA LIGADO.", "A LUZ PISCA."], a.Textos.Select(t => t.Pt));
        string c = File.ReadAllText(Path.Combine(_proj, "src", "lang_data.c"));
        Assert.Contains($"0x{Idiomas.Hash("O QUADRO ESTA LIGADO."):X8}u, \"THE FUSE BOX IS ON.\"", c, StringComparison.Ordinal);
        Assert.Contains($"0x{Idiomas.Hash("VOLTAR"):X8}u, \"BACK\"", c, StringComparison.Ordinal); // os da engine
        // em ordem de hash (a busca binária do lang.c)
        uint[] hs = [.. Regex.Matches(c, @"0x([0-9A-F]{8})u").Select(m => uint.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture))];
        Assert.Equal(hs.OrderBy(x => x), hs);
        Assert.Contains($"g_LangEnCount = {hs.Length};", c, StringComparison.Ordinal);
    }
}
