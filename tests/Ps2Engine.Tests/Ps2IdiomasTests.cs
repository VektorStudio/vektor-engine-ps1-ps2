using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DS11 f (20/11/2026): os idiomas do jogo de PS2 pelo Studio (Core/Ps2/Ps2Idiomas e Views/Ps2IdiomasPanel). Os textos
/// que a engine traduz saem do jogo.lua; o build põe o ps2.idioma_tabela(nome, tabela) no começo do jogo, com os
/// limites da engine (7 idiomas, 256 textos, 16 KB); o script inteiro passa no Lua do PC (o validar.lua, que agora
/// recebe o nome e a tabela como a engine).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2IdiomasTests : IDisposable
{
    private readonly string _dir = Path.Combine(Raiz.Repo(), "build", "ps2idiomas_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2IdiomasTests() => Directory.CreateDirectory(_dir);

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

    private const string JogoLua = """
        function iniciar()
          ps2.texto(1, 20, 40, "Bem-vindo ao farol")
          ps2.dialogo("Velho", 'Cuidado com a "névoa"')
          ps2.legenda("Uma porta bateu", 3)
          local n = ps2.traduzir("Continuar")
          ps2.texto(2, 20, 60, "Pontos: " .. 10)
        end
        """;

    private string Projeto(string nome)
    {
        string p = Ps2Projeto.Criar(_f, _dir, nome);
        Directory.CreateDirectory(Path.Combine(p, "scripts"));
        File.WriteAllText(Path.Combine(p, "scripts", "jogo.lua"), JogoLua);
        return p;
    }

    [Fact]
    public void OsTextosDoJogoSaemDasChamadasQueAEngineTraduz()
    {
        string p = Projeto("JogoTextos");
        List<string> t = Ps2Idiomas.TextosDoJogo(p);
        Assert.Contains("Bem-vindo ao farol", t);
        Assert.Contains("Velho", t);
        Assert.Contains("Cuidado com a \"névoa\"", t);
        Assert.Contains("Uma porta bateu", t);
        Assert.Contains("Continuar", t);
        Assert.Contains("Pontos: ", t); // o pedaço fixo do texto montado
    }

    [Fact]
    public void OBuildPoeAsTabelasNoComecoESoComOQueFoiTraduzido()
    {
        string p = Projeto("JogoBuild");
        var a = new Ps2ArquivoIdiomas();
        var en = new Ps2Idioma { Nome = "English" };
        Ps2Idiomas.Juntar(en, Ps2Idiomas.TextosDoJogo(p));
        en.Textos["Bem-vindo ao farol"] = "Welcome to the lighthouse";
        en.Textos["Cuidado com a \"névoa\""] = "Beware of the \"fog\"";
        a.Idiomas.Add(en);
        a.Idiomas.Add(new Ps2Idioma { Nome = "Español" }); // sem tradução: não vai
        Ps2Idiomas.Salvar(p, a);
        var problemas = new List<string>();
        string lua = Encoding.UTF8.GetString(Ps2Projeto.ScriptCompleto(p, problemas));
        Assert.Contains("ps2.idioma_tabela(\"English\", {", lua, StringComparison.Ordinal);
        Assert.Contains("[\"Bem-vindo ao farol\"] = \"Welcome to the lighthouse\",", lua, StringComparison.Ordinal);
        Assert.Contains("[\"Cuidado com a \\\"névoa\\\"\"] = \"Beware of the \\\"fog\\\"\",", lua, StringComparison.Ordinal);
        Assert.DoesNotContain("Español", lua, StringComparison.Ordinal);
        Assert.DoesNotContain("[\"Uma porta bateu\"]", lua, StringComparison.Ordinal); // sem tradução: fica o português
        Assert.Empty(problemas);
    }

    [Fact]
    public void OsLimitesDaEngineSaoConferidos()
    {
        var a = new Ps2ArquivoIdiomas();
        for (int i = 0; i < 8; i++) a.Idiomas.Add(new Ps2Idioma { Nome = "L" + i });
        Assert.Contains(Ps2Idiomas.Conferir(a), x => x.Contains("no máximo 7", StringComparison.Ordinal));
        var muitos = new Ps2Idioma { Nome = "English" };
        for (int i = 0; i < 300; i++) muitos.Textos["t" + i] = "x";
        Assert.Contains(Ps2Idiomas.Conferir(new Ps2ArquivoIdiomas { Idiomas = [muitos] }), x => x.Contains("256", StringComparison.Ordinal));
        var grande = new Ps2Idioma { Nome = "English" };
        for (int i = 0; i < 40; i++) grande.Textos["t" + i] = new string('a', 500);
        Assert.Contains(Ps2Idiomas.Conferir(new Ps2ArquivoIdiomas { Idiomas = [grande] }), x => x.Contains("16384", StringComparison.Ordinal));
        // com problema, o build não põe nada e avisa
        string p = Projeto("JogoLimite");
        Ps2Idiomas.Salvar(p, new Ps2ArquivoIdiomas { Idiomas = [grande] });
        var problemas = new List<string>();
        Assert.DoesNotContain("idioma_tabela", Encoding.UTF8.GetString(Ps2Projeto.ScriptCompleto(p, problemas)), StringComparison.Ordinal);
        Assert.Contains(problemas, x => x.Contains(Ps2Idiomas.Arquivo, StringComparison.Ordinal));
    }

    [Fact]
    public async Task OScriptComOsIdiomasPassaNoLuaDoPc()
    {
        var ia = new Ps2ScriptIa(Raiz.Repo(), new IaExecutorProcesso());
        if (!File.Exists(ia.LuaPc)) return; // sem o Lua do PC (sh tools/ps2_setup/lua_pc.sh): o gate ps2 cobre
        string p = Projeto("JogoLuaPc");
        var en = new Ps2Idioma { Nome = "English" };
        en.Textos["Bem-vindo ao farol"] = "Welcome";
        Ps2Idiomas.Salvar(p, new Ps2ArquivoIdiomas { Idiomas = [en] });
        string lua = Encoding.UTF8.GetString(Ps2Projeto.ScriptCompleto(p, []));
        var (ok, linha) = await ia.Conferir(lua);
        Assert.True(ok, linha);
    }

    [AvaloniaFact]
    public void OPainelCriaOIdiomaJaComOsTextosEGrava()
    {
        string p = Projeto("JogoPainel");
        var painel = new Ps2IdiomasPanel(p);
        var w = new Window { Content = painel };
        w.Show();
        try
        {
            Assert.Null(painel.NovoIdioma("English"));
            Assert.NotNull(painel.NovoIdioma("english")); // o mesmo nome
            Ps2Idioma en = painel.Arquivo.Idiomas[0];
            Assert.Contains("Bem-vindo ao farol", en.Textos.Keys);
            Assert.Equal(0, painel.JuntarTextos()); // já estão todos
            en.Textos["Continuar"] = "Continue";
            painel.Ler(); // nada gravado ainda: volta vazio
            Assert.Empty(painel.Arquivo.Idiomas);
            Assert.Null(painel.NovoIdioma("English"));
            Assert.True(painel.Gravar());
            Assert.Single(Ps2Idiomas.Ler(p).Idiomas);
        }
        finally
        {
            w.Close();
        }
    }
}
