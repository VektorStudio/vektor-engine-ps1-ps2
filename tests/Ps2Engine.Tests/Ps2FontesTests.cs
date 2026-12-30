using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Fonts;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>A aba 🔤 Fontes do PS2 (Ps2FontesViewModel): gravar e reler, o atlas de verdade e a faixa do tamanho.</summary>
[Collection("Ps2")]
public sealed class Ps2FontesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2fontes_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2FontesTests()
    {
        Directory.CreateDirectory(_dir);
        Ps2Projeto.Salvar(_dir, new Ps2ProjetoInfo { Nome = "TesteFontes", Desenho = "ee" });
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

    [AvaloniaFact]
    public void GravaFonteETamanhoERele()
    {
        var vm = new Ps2FontesViewModel(_dir);
        Assert.True(vm.Fontes.Count >= 2, "as fontes do pacote (tools/fonts) não foram achadas");
        string padrao = new Ps2ProjetoInfo().Fonte;
        Assert.Equal(padrao, vm.FonteEscolhida);

        int outra = Enumerable.Range(0, vm.Fontes.Count).First(i => i != vm.FonteIndex);
        vm.FonteIndex = outra;
        string escolhida = vm.FonteEscolhida!;
        Assert.NotEqual(padrao, escolhida);
        vm.Tamanho = 12;
        vm.Gravar();
        Assert.Equal("✔ Fonte gravada; vale no próximo 🔨 Compilar ou ▶ Jogar.", vm.Status);

        Ps2ProjetoInfo info = Ps2Projeto.Info(_dir)!;
        Assert.Equal(escolhida, info.Fonte);
        Assert.Equal(12, info.FonteTamanho);
        Assert.Equal("TesteFontes", info.Nome); // os outros campos ficam
        Assert.Equal("ee", info.Desenho);

        var relida = new Ps2FontesViewModel(_dir);
        Assert.Equal(outra, relida.FonteIndex);
        Assert.Equal(escolhida, relida.FonteEscolhida);
        Assert.Equal(12, relida.Tamanho);
    }

    [AvaloniaFact]
    public void AtlasGeradoTemBytesIguaisAoDoBuild()
    {
        var vm = new Ps2FontesViewModel(_dir);
        FontAtlas at = Assert.IsType<FontAtlas>(vm.Atlas);
        Assert.NotEmpty(at.Pixels);
        Assert.Contains(at.Pixels, p => p == 15); // as letras na cor cheia
        var (w, h) = Ps2FontesViewModel.LadosNoJogo(at);
        Assert.Equal(w * h + 256 * 4, vm.AtlasBytes);
        Assert.True(vm.AtlasBytes > 256 * 4 && vm.AtlasBytes <= Ps2FontesViewModel.AtlasBytesMax);
        Assert.Contains("✔ Cabe", vm.AtlasInfo, StringComparison.Ordinal);
        Assert.NotNull(vm.Previa);
        Assert.Equal(640, vm.Previa!.PixelSize.Width);
        Assert.Equal(448, vm.Previa.PixelSize.Height);

        // o build grava o mesmo atlas: a largura e a altura do fonte_ps2.c batem com as da aba
        var problemas = new List<string>();
        Assert.True(Ps2Projeto.GerarFonte(_dir, problemas) > 0, string.Join("; ", problemas));
        string c = File.ReadAllText(Path.Combine(_dir, "src", "fonte_ps2.c"));
        Match m = Regex.Match(c, @"g_FonteLargura = (\d+), g_FonteAltura = (\d+);");
        Assert.True(m.Success);
        Assert.Equal(w, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
        Assert.Equal(h, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));

        // a prévia pinta cada pixel de cor cheia (índice 15, branco 255) na cor do texto x 255 / 128
        FontGlyph a = at.Find('A')!.Value;
        int cheios = 0;
        for (int y = 0; y < a.H; y++)
        {
            for (int x = 0; x < a.W; x++) cheios += at.Pixels[(a.V + y) * at.Width + a.U + x] == 15 ? 1 : 0;
        }
        Assert.True(cheios > 0);
        int[] tela = Ps2FontesViewModel.DesenharTela(at, "A", 100, 100, 64, 0, 255);
        int vermelho = 255 * 64 / 128; // 127
        Assert.Equal(cheios, tela.Count(p => p == unchecked((int)0xFF000000) + (vermelho << 16) + 255));
        Assert.Equal(640 * 448 - cheios, tela.Count(p => p == unchecked((int)0xFF000000)));
    }

    [AvaloniaFact]
    public void TamanhoForaDaFaixaELimitado()
    {
        var vm = new Ps2FontesViewModel(_dir);
        vm.Tamanho = 99;
        Assert.Equal(40, vm.Tamanho);
        vm.Tamanho = 2;
        Assert.Equal(6, vm.Tamanho);

        // gravado à mão fora da faixa: a aba lê no limite
        Ps2ProjetoInfo info = Ps2Projeto.Info(_dir)!;
        info.FonteTamanho = 300;
        Ps2Projeto.Salvar(_dir, info);
        var relida = new Ps2FontesViewModel(_dir);
        Assert.Equal(40, relida.Tamanho);
        relida.Gravar();
        Assert.Equal(40, Ps2Projeto.Info(_dir)!.FonteTamanho);
    }
}
