using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O "Material do console" no PS2 (item 7 das ferramentas estilo Blender): o botão 🎨 Material da aba 🏠 Cena abre o
/// objeto escolhido; o resumo segue a conversão do build (o lado, os bits e a VRAM da <see cref="Ps2Projeto.TexturaDoObjeto"/>),
/// avisa que os pixels transparentes não recortam e o Trocar a textura grava a nova textura.png do objeto.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2MaterialTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2mat_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2MaterialTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string Png(string nome, int lado, bool furo)
    {
        string png = Path.Combine(_dir, nome);
        using var bmp = new SKBitmap(lado, lado);
        for (int y = 0; y < lado; y++)
            for (int x = 0; x < lado; x++) bmp.SetPixel(x, y, (x + y) % 2 == 0 ? new SKColor(200, 40, 40) : new SKColor(40, 40, 200));
        if (furo) bmp.SetPixel(0, 0, SKColors.Transparent);
        using SKData d = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(png, d.ToArray());
        return png;
    }

    [AvaloniaFact]
    public void OMaterialMostraAConversaoETrocaATextura()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoMaterial");
        // um objeto do projeto com textura: o gerador de folhagem grava um (objeto.json, modelo.json e textura.png)
        (string pasta, string nome) = Ps2Modelagem.CriarTufo(p, new FolhagemOpcoes(), Png("a.png", 32, furo: false));
        var vm = new Ps2CenaViewModel(p);
        vm.ModeloIndex = vm.Modelos.IndexOf(nome);
        var painel = new Ps2CenaPanel { DataContext = vm };
        var win = new Window { Content = painel, Width = 1200, Height = 800 };
        win.Show();
        Assert.Contains(painel.GetLogicalDescendants().OfType<Button>(), b => b.Name == "MaterialBotao");

        Ps2MaterialWindow m = painel.AbrirMaterial()!;
        m.Show();
        Assert.Contains(m.GetLogicalDescendants().OfType<Button>(), b => b.Name == "BtnMaterialTrocar");
        // 2 cores em 32×32: o build faz 4 bits; a VRAM é a conta da Ps2Textura (a do mundo.c)
        Ps2Projeto.Ps2Textura t = m.Convertida!;
        Assert.Equal(32, t.Lado);
        Assert.Equal(4, t.Bits);
        Assert.Contains($"Textura no GS: 32×32, 4 bits, 2 cores usadas: {t.BytesVram} bytes de VRAM.", m.Resumo);
        Assert.Contains("Sem pixels transparentes", m.Resumo);
        Assert.Contains($"Triângulos: {Folhagem.TriangulosPorTufo(new FolhagemOpcoes())}.", m.Resumo);

        // trocar por uma de 64 com um pixel transparente: grava a textura.png e avisa que não recorta
        Assert.Null(m.TrocarTextura(Png("b.png", 64, furo: true)));
        using (SKBitmap nova = SKBitmap.Decode(Path.Combine(pasta, "textura.png")))
            Assert.Equal(64, nova.Width);
        Assert.Equal("textura.png", IaObjeto.Load(pasta).Textura);
        Assert.Equal(64, m.Convertida!.Lado);
        Assert.Contains("Recorte por alfa ativo no GS", m.Resumo);
        Assert.Contains("1 pixels transparentes", m.Resumo);
        Assert.Contains("mudou", vm.Status);
        Assert.NotNull(m.TrocarTextura(Path.Combine(_dir, "nao_existe.png")));
        // a textura padrão do Studio (o jeans, 64 px): vira a textura.png do objeto
        Assert.Contains(m.GetLogicalDescendants().OfType<ComboBox>(), c => c.Name == "Ps2MaterialPadrao");
        Assert.Null(m.UsarPadrao("pd05"));
        Assert.Equal(64, m.Convertida!.Lado);
        Assert.Contains("Sem pixels transparentes", m.Resumo);
        m.Close();
        win.Close();
    }
}
