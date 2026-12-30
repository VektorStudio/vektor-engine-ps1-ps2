using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DS11 c (20/11/2026): as opções do build que só o make da linha de comando mudava (LUZ, SOBREPOR, UCAB) agora vêm do
/// ps2projeto.json e têm tela no ⚙ Projeto → 🎛 Build avançado, junto com a oclusão e o terreno. Sem mexer, o build fica
/// igual (os argumentos só vão quando o projeto pede); o quadro em paralelo sem a VU1 é recusado.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2OpcoesBuildTests : IDisposable
{
    private readonly string _dir = Path.Combine(Raiz.Repo(), "build", "ps2opcoes_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2OpcoesBuildTests() => Directory.CreateDirectory(_dir);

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

    private static T Achar<T>(Control raiz, string nome) where T : Control =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(raiz).OfType<T>().First(c => c.Name == nome);

    [AvaloniaFact]
    public void OPainelGravaSoAsOpcoesEOPadraoNaoMudaNada()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoOpcoes");
        string antes = File.ReadAllText(Path.Combine(p, Ps2ProjetoInfo.FileName));
        var painel = new Ps2OpcoesBuildPanel(p);
        var w = new Window { Content = painel };
        w.Show();
        try
        {
            // gravar sem mexer não acrescenta luz, sobrepor nem ucab ao arquivo (os padrões do make)
            Assert.True(painel.Gravar());
            string semMexer = File.ReadAllText(Path.Combine(p, Ps2ProjetoInfo.FileName));
            Assert.DoesNotContain("\"luz\"", semMexer, StringComparison.Ordinal);
            Assert.DoesNotContain("\"sobrepor\"", semMexer, StringComparison.Ordinal);
            Assert.DoesNotContain("\"ucab\"", semMexer, StringComparison.Ordinal);

            Achar<ComboBox>(painel, "BuildLuzCombo").SelectedIndex = 1;
            Achar<CheckBox>(painel, "BuildUcabBox").IsChecked = true;
            Achar<CheckBox>(painel, "BuildOclusaoBox").IsChecked = true;
            Achar<NumericUpDown>(painel, "BuildTerrenoLado").Value = 33;
            Assert.True(painel.Gravar());
            Ps2ProjetoInfo i = Ps2Projeto.Info(p)!;
            Assert.Equal("hl", i.Luz);
            Assert.True(i.Ucab);
            Assert.False(i.Sobrepor);
            Assert.True(i.Oclusao.Ligada);
            Assert.Equal(33, i.TerrenoLado);
            Assert.Equal(Ps2Projeto.Info(p)!.Desenho, i.Desenho);
            Assert.NotEqual(antes, File.ReadAllText(Path.Combine(p, Ps2ProjetoInfo.FileName)));
        }
        finally
        {
            w.Close();
        }
    }

    [Fact]
    public void OQuadroEmParaleloSemAVu1ELuzErradaSaoRecusadosPeloBuild()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoRecusa");
        Ps2ProjetoInfo i = Ps2Projeto.Info(p)!;
        i.Desenho = "ee";
        i.Sobrepor = true;
        Ps2Projeto.Salvar(p, i);
        Ps2Build b = Ps2Projeto.Compilar(_f, p);
        Assert.False(b.Ok);
        Assert.Contains(b.Problemas, x => x.Contains("sobrepor", StringComparison.Ordinal));

        i.Desenho = "vu1";
        i.Sobrepor = false;
        i.Luz = "outra";
        Ps2Projeto.Salvar(p, i);
        b = Ps2Projeto.Compilar(_f, p);
        Assert.False(b.Ok);
        Assert.Contains(b.Problemas, x => x.Contains("\"luz\"", StringComparison.Ordinal));
    }

    [Fact]
    public void OBuildPassaAsOpcoesAoMakeQuandoOProjetoPede()
    {
        if (!_f.Pronto) return; // sem o ps2dev: o gate ps2 diz o que falta
        string p = Ps2Projeto.Criar(_f, _dir, "JogoLuz");
        Ps2ProjetoInfo i = Ps2Projeto.Info(p)!;
        i.Luz = "hl";
        i.Ucab = true;
        Ps2Projeto.Salvar(p, i);
        Ps2Build b = Ps2Projeto.Compilar(_f, p);
        Assert.True(b.Ok, string.Join("\n", b.Problemas.Concat(b.Log.TakeLast(15))));
        string log = string.Join("\n", b.Log);
        // o make mostra as linhas do compilador com as marcas das duas opções
        Assert.Contains("-DPS2_LUZ_HL", log, StringComparison.Ordinal);
        Assert.Contains("-DPS2_UCAB", log, StringComparison.Ordinal);
    }
}
