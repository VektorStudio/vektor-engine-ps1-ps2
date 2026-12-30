using Avalonia.Headless.XUnit;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>O 📝 Editor de código da janela do PS2 (Ps2EditorCodigoPanel): abrir, editar, salvar, os gerados e a troca.</summary>
[Collection("Ps2")]
public sealed class Ps2EditorCodigoTests : IDisposable
{
    private const string Cabecalho = "/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Projeto.GerarScript): o scripts/jogo.lua do projeto. Não edite. */\n";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2codigo_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2EditorCodigoTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "src", "libmpeg"));
        Directory.CreateDirectory(Path.Combine(_dir, "scripts"));
        File.WriteAllText(Path.Combine(_dir, "src", "main.c"), "int main(void) { return 0; }\n");
        File.WriteAllText(Path.Combine(_dir, "src", "main.h"), "#pragma once\n");
        File.WriteAllText(Path.Combine(_dir, "src", "libmpeg", "mpeg.c"), "/* mpeg */\n");
        File.WriteAllText(Path.Combine(_dir, "src", "atores_ia.c"), "/* feito pelo build */\n");
        File.WriteAllText(Path.Combine(_dir, "src", "script_jogo.c"), Cabecalho + "const char g_x = 1;\n");
        File.WriteAllText(Path.Combine(_dir, "src", "notas.txt"), "fora da árvore\n");
        File.WriteAllText(Path.Combine(_dir, "scripts", "jogo.lua"), "-- jogo\n");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // a pasta temporária fica para o sistema limpar
        }
    }

    [Fact]
    public void ListaOsArquivosDeCodigoDeSrcEScripts()
    {
        List<string> lista = Ps2EditorCodigoPanel.ListarArquivos(_dir);
        Assert.Equal(["src/atores_ia.c", "src/libmpeg/mpeg.c", "src/main.c", "src/main.h", "src/script_jogo.c", "scripts/jogo.lua"], lista);
    }

    [Fact]
    public void ReconheceOsArquivosGerados()
    {
        Assert.True(Ps2EditorCodigoPanel.EhGerado(_dir, "src/atores_ia.c"));
        Assert.True(Ps2EditorCodigoPanel.EhGerado(_dir, "src/script_jogo.c"));
        File.WriteAllText(Path.Combine(_dir, "src", "outro.c"), Cabecalho);
        Assert.True(Ps2EditorCodigoPanel.EhGerado(_dir, Path.Combine(_dir, "src", "outro.c")));
        Assert.False(Ps2EditorCodigoPanel.EhGerado(_dir, "src/main.c"));
        Assert.False(Ps2EditorCodigoPanel.EhGerado(_dir, "scripts/jogo.lua"));
    }

    [AvaloniaFact]
    public void AbreEditaESalva()
    {
        var painel = new Ps2EditorCodigoPanel(_dir);
        Assert.True(painel.Abrir("src/main.c"));
        Assert.Equal("src/main.c", painel.Atual);
        Assert.False(painel.SomenteLeitura);
        Assert.Equal("int main(void) { return 0; }\n", painel.Texto);
        painel.Texto = "int main(void) { return 7; }\n";
        Assert.True(painel.Modificado);
        Assert.True(painel.Salvar());
        Assert.False(painel.Modificado);
        Assert.Equal("int main(void) { return 7; }\n", File.ReadAllText(Path.Combine(_dir, "src", "main.c")));
        Assert.Contains("salvo", painel.Status, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_dir, "src", "main.c.salvando")));
    }

    [AvaloniaFact]
    public void ArquivoGeradoAbreSoLeituraENaoGrava()
    {
        var painel = new Ps2EditorCodigoPanel(_dir);
        foreach (string gerado in new[] { "src/atores_ia.c", "src/script_jogo.c" })
        {
            string antes = File.ReadAllText(Path.Combine(_dir, gerado));
            Assert.True(painel.Abrir(gerado));
            Assert.True(painel.SomenteLeitura);
            painel.Texto = "mudado";
            Assert.False(painel.Salvar());
            Assert.Contains("só leitura", painel.Status, StringComparison.Ordinal);
            Assert.Equal(antes, File.ReadAllText(Path.Combine(_dir, gerado)));
        }
    }

    [AvaloniaFact]
    public void TrocarDeArquivoComTextoNaoSalvoNaoPerde()
    {
        var painel = new Ps2EditorCodigoPanel(_dir);
        Assert.True(painel.Abrir("src/main.c"));
        painel.Texto = "/* mudança não salva */\n";
        Assert.True(painel.Abrir("scripts/jogo.lua"));
        Assert.Contains("não salvas", painel.Status, StringComparison.Ordinal);
        Assert.Contains("src/main.c", painel.Status, StringComparison.Ordinal);
        Assert.Equal(["src/main.c"], painel.NaoSalvos);
        Assert.Equal("-- jogo\n", painel.Texto);
        // o disco não mudou; voltando ao arquivo, o texto guardado volta e dá para salvar
        Assert.Equal("int main(void) { return 0; }\n", File.ReadAllText(Path.Combine(_dir, "src", "main.c")));
        Assert.True(painel.Abrir("src/main.c"));
        Assert.Equal("/* mudança não salva */\n", painel.Texto);
        Assert.True(painel.Modificado);
        Assert.Empty(painel.NaoSalvos);
        Assert.True(painel.Salvar());
        Assert.Equal("/* mudança não salva */\n", File.ReadAllText(Path.Combine(_dir, "src", "main.c")));
    }

    [AvaloniaFact]
    public void NaoAbreOQueNaoECodigo()
    {
        var painel = new Ps2EditorCodigoPanel(_dir);
        Assert.False(painel.Abrir("src/notas.txt"));
        Assert.Null(painel.Atual);
        Assert.False(painel.Salvar());
        Assert.Contains("Abra um arquivo", painel.Status, StringComparison.Ordinal);
    }

    [Fact]
    public void AvisoFalaDaCopiaDoAtualizarEngine() =>
        Assert.Contains(Ps1Engine.Core.Build.AtualizarEngine.PastaDaCopia, Ps2EditorCodigoPanel.AvisoEngine, StringComparison.Ordinal);

    [AvaloniaFact]
    public void SnippetsPs2SaoListadosEInseridosEmArquivoEditavel()
    {
        var ids = Ps2EditorCodigoPanel.SnippetsPs2.Select(s => s.Id).ToList();
        Assert.Contains("obb_colisao", ids);
        Assert.Contains("mundo_para_tela", ids);
        Assert.Contains("vars_salvar_ler", ids);
        Assert.Contains("obb_c99", ids);

        var painel = new Ps2EditorCodigoPanel(_dir);
        Assert.False(painel.InserirSnippet("obb_colisao"));
        Assert.True(painel.Abrir("src/script_jogo.c"));
        Assert.False(painel.InserirSnippet("obb_colisao"));

        Assert.True(painel.Abrir("scripts/jogo.lua"));
        Assert.True(painel.InserirSnippet("obb_colisao"));
        Assert.Contains("ps2.obb_colisao", painel.Texto, StringComparison.Ordinal);
        Assert.True(painel.InserirSnippet("mundo_para_tela"));
        Assert.Contains("ps2.mundo_para_tela", painel.Texto, StringComparison.Ordinal);
        Assert.True(painel.InserirSnippet("vars_salvar_ler"));
        Assert.Contains("ps2.vars_salvar", painel.Texto, StringComparison.Ordinal);
        Assert.True(painel.Modificado);
    }
}
