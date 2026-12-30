using System.Text;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>Os avisos de terceiros (item 37): as linhas do jogo iguais às do Studio, o AVISOS.TXT no disco e o ps2gl fora do disco.</summary>
public sealed class Ps2AvisosTests : IDisposable
{
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2avisos_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void EngineCreditsHaveTheSameNoticeLinesAsTheStudio()
    {
        string c = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "creditos.c"));
        Match m = Regex.Match(c, @"g_CreditosAvisos\[\] = \{(?<l>.*?)\};", RegexOptions.Singleline);
        Assert.True(m.Success);
        string[] linhas = [.. Regex.Matches(m.Groups["l"].Value, @"""([^""]*)""").Select(x => x.Groups[1].Value)];
        Assert.Equal(Ps2Avisos.Linhas, linhas);
        // a cópia do projeto de exemplo também
        Assert.Equal(c, File.ReadAllText(Path.Combine(Raiz.Repo(), "projects_ps2", "MeuJogoPS2", "src", "creditos.c")));
    }

    [Fact]
    public void DiscCarriesTheNoticesFile()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "build"));
        File.WriteAllText(Path.Combine(_dir, "ps2projeto.json"), "{}");
        string elf = Path.Combine(_dir, "build", "jogo.elf");
        File.WriteAllBytes(elf, [0x7F, (byte)'E', (byte)'L', (byte)'F', 0, 0, 0, 0]);
        Ps2Disco d = Ps2Iso.Gerar(_dir, elf);
        byte[] iso = File.ReadAllBytes(d.Iso);
        string txt = Ps2Avisos.Texto(_dir);
        Assert.Contains("AVISOS.TXT;1", Encoding.ASCII.GetString(iso), StringComparison.Ordinal);
        Assert.True(Encoding.UTF8.GetString(iso).Contains("Academic Free License 2.0", StringComparison.Ordinal));
        Assert.Contains("BSD-3-Clause", txt, StringComparison.Ordinal);
    }

    [Fact]
    public void Ps2glNeverGoesToTheDisc()
    {
        if (!_f.Pronto) return; // sem o ps2dev: o gate ps2 diz o que falta
        string p = Ps2Projeto.Criar(_f, _dir, "JogoGl");
        Ps2ProjetoInfo info = Ps2Projeto.Info(p)!;
        info.Desenho = "ps2gl";
        Ps2Projeto.Salvar(p, info);
        Ps2Build b = Ps2Projeto.Compilar(_f, p, disco: true);
        Assert.False(b.Ok);
        Assert.Contains(b.Problemas, s => s.Contains("LGPL", StringComparison.Ordinal));
    }
}
