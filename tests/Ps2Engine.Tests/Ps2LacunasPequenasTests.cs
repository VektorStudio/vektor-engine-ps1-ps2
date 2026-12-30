using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DS11 i (20/11/2026): os itens pequenos que só o ps1cli tinha e ganharam tela no Studio do PS2: a praia do gerador de
/// terreno, a ISO de teste com os personagens de um projeto, a análise da pilha e o TIM2 (ver e virar PNG).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2LacunasPequenasTests : IDisposable
{
    private readonly string _dir = Path.Combine(Raiz.Repo(), "build", "ps2lacunas_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2LacunasPequenasTests() => Directory.CreateDirectory(_dir);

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

    [Fact]
    public void APraiaVaiEVoltaComoTexto()
    {
        Ps2TerrenoPraia p = Ps2TerrenoTexto.Praia("z+, 0, 20, 6, 4");
        Assert.Equal("z+,0,20,6,4", Ps2TerrenoTexto.DePraia(p));
        Assert.Equal(p, Ps2TerrenoTexto.Praia(Ps2TerrenoTexto.DePraia(p)));
        Assert.Equal("", Ps2TerrenoTexto.DePraia(null));
        Assert.Throws<FormatException>(() => Ps2TerrenoTexto.Praia("y+,0,20,6,4"));
    }

    [Fact]
    public void AIsoDeTesteListaOsProjetosComPersonagens()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoLista");
        var vm = new Ps2ProjetoViewModel(p, _f);
        List<string> lista = vm.ProjetosComPersonagens;
        Assert.Equal(Ps2ProjetoViewModel.SemPersonagens, lista[0]);
        Assert.Equal(0, vm.IsoTestePersonagensIndex); // o padrão: sem
        // os projetos de PS2 do repositório (os que têm o ps2projeto.json)
        Assert.Contains("MeshDepth", lista); // (o Farol fora dos testes, 27/11)
        Assert.All(lista.Skip(1), n => Assert.True(File.Exists(Path.Combine(Raiz.Repo(), "projects_ps2", n, Ps2ProjetoInfo.FileName)), n));
    }

    [Fact]
    public void APilhaDizQueFaltaOBuildOuMostraOPiorCaminho()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoPilha");
        Assert.StartsWith("Sem o último build", Ps2HardwarePanel.TextoDaPilha(p), StringComparison.Ordinal);
        // um projeto que já foi compilado (os build/*.ci do compilador e o linkfile): o mesmo texto do ps1cli pilha --ps2
        string compilado = Path.Combine(Raiz.Repo(), "projects_ps2", "MeuJogoPS2");
        if (Ps2Pilha.Analisar(compilado) is not { } r) return; // sem um build dele nesta máquina: o gate cobre
        string t = Ps2HardwarePanel.TextoDaPilha(compilado);
        Assert.StartsWith(r.Ok ? "✓ " : "✕ ", t, StringComparison.Ordinal);
        Assert.Contains("bytes", t, StringComparison.Ordinal);
    }

    [Fact]
    public void OTim2EVistoEViraPng()
    {
        string png = Path.Combine(_dir, "cor.png");
        using (var bmp = new SkiaSharp.SKBitmap(32, 16))
        {
            bmp.Erase(new SkiaSharp.SKColor(10, 200, 30));
            using SkiaSharp.SKData d = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(png, d.ToArray());
        }
        string tm2 = Path.Combine(_dir, "cor.tm2");
        Ps2Tim2.PngParaTim2(png, tm2, 8);
        string p = Ps2Projeto.Criar(_f, _dir, "JogoTim2");
        var vm = new Ps2ProjetoViewModel(p, _f);
        Assert.Contains("32x16 8 bits", vm.VerTim2(tm2), StringComparison.Ordinal);
        string volta = Path.Combine(_dir, "volta.png");
        Assert.StartsWith("✔", vm.Tim2ParaPng(tm2, volta), StringComparison.Ordinal);
        using SkiaSharp.SKBitmap? b = SkiaSharp.SKBitmap.Decode(volta);
        Assert.NotNull(b);
        Assert.Equal(32, b!.Width);
        Assert.Equal(new SkiaSharp.SKColor(10, 200, 30), b.GetPixel(5, 5));
    }
}
