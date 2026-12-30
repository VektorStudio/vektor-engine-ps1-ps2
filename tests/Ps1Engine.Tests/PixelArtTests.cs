using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Textures;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O editor de pixel art das texturas do PS1 (22/10): a paleta vai para a TIM exatamente como foi escolhida (sem
/// recalcular), as ferramentas pintam os pixels certos, o desfazer volta e a janela grava a textura na biblioteca.
/// </summary>
[Collection("Studio")]
public sealed class PixelArtTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pixelart_" + Guid.NewGuid().ToString("N")[..8]);

    public PixelArtTests() => Directory.CreateDirectory(_dir);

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
    public void ThePaletteGoesToTheTimExactly()
    {
        foreach (bool oito in new[] { false, true })
        {
            PixelArt a = PixelArt.New(32, 16, oito);
            Assert.Equal(oito ? 256 : 16, a.Palette.Length);
            Assert.Equal(0, a.Palette[0]);                            // a cor 0 é a transparente
            Assert.Equal(0x8000, a.Palette[15]);                      // o preto opaco tem o bit STP
            Assert.Equal(0x8000, PixelArt.Bgr555(0, 0, 0));
            Assert.Equal((ushort)((31 << 10) | (16 << 5) | 1), PixelArt.Bgr555(1, 16, 31));
            // duas cores quase iguais (que a redução de cores juntaria) ficam separadas
            a.SetPaletteColor(5, PixelArt.Bgr555(10, 10, 10));
            a.SetPaletteColor(6, PixelArt.Bgr555(10, 10, 11));
            a.Set(0, 0, 5);
            a.Set(1, 0, 6);
            a.Set(2, 0, 0);
            byte[] tim = a.ToTim();
            PixelArt b = PixelArt.FromTim(tim);
            Assert.Equal(a.Width, b.Width);
            Assert.Equal(a.Height, b.Height);
            Assert.Equal(a.EightBit, b.EightBit);
            Assert.Equal(a.Palette, b.Palette);
            Assert.Equal(a.Pixels, b.Pixels);
            // o leitor de sempre da biblioteca vê as mesmas cores (o transparente como 0)
            var (w, h, bpp, argb) = TextureLibrary.Decode(tim);
            Assert.Equal((32, 16, oito ? 8 : 4), (w, h, bpp));
            Assert.Equal(0, argb[2]);
            Assert.Equal(TextureLibrary.Argb(PixelArt.Bgr555(10, 10, 11)), argb[1]);
            Assert.NotEqual(argb[0], argb[1]);
        }
        Assert.Throws<ArgumentException>(() => PixelArt.New(30, 16, false)); // a largura é múltipla de 4
    }

    [Fact]
    public void ToolsPaintTheRightPixels()
    {
        PixelArt a = PixelArt.New(16, 16, false);
        Assert.Equal(16 * 16, a.Usage()[1]);                          // começa toda da cor 1
        Assert.Equal(16, a.Line(0, 0, 15, 15, 7));                   // a diagonal
        Assert.Equal(7, a.Get(8, 8));
        Assert.Equal(5, a.Line(5, 3, 9, 3, 7));                      // horizontal, os dois pontos inclusive
        Assert.Equal(4 * 4, a.Rect(10, 0, 13, 3, 9, filled: true));  // 4 × 4 cheio (a diagonal passa fora)
        Assert.Equal(9, a.Get(11, 2));
        Assert.Equal(12, a.Rect(0, 10, 3, 13, 4, filled: false));     // só a borda de 4 × 4
        Assert.Equal(1, a.Get(1, 11));                                // o miolo não muda
        // o balde: a diagonal divide a imagem; pinta só o lado de baixo, sem passar a linha
        int baixo = a.Usage()[1];
        int n = a.Fill(0, 15, 3);
        Assert.True(n > 50 && n < baixo, $"pintou {n} de {baixo}");
        Assert.Equal(3, a.Get(0, 15));
        Assert.Equal(1, a.Get(15, 0));                                // o outro lado da diagonal ficou
        Assert.Equal(0, a.Fill(0, 15, 3));                            // mesma cor: nada
        // trocar a cor na imagem inteira, espelhar e dar a volta
        Assert.Equal(a.Usage()[7], a.Replace(7, 8));
        Assert.Equal(0, a.Usage()[7]);
        int antes = a.Get(0, 15);
        a.Mirror(horizontal: true);
        Assert.Equal(antes, a.Get(15, 15));
        a.Wrap(8, 0);
        Assert.Equal(antes, a.Get(7, 15));
    }

    [Fact]
    public void UndoAndRedo()
    {
        PixelArt a = PixelArt.New(8, 8, false);
        byte[] limpa = (byte[])a.Pixels.Clone();
        a.BeginEdit();
        a.Line(0, 0, 7, 0, 2);
        a.Line(0, 1, 7, 1, 2);                                        // um traço só: um desfazer volta tudo
        a.SetPaletteColor(2, PixelArt.Bgr555(31, 0, 0));              // mudar a cor já guarda o desfazer
        ushort vermelho = a.Palette[2];
        Assert.True(a.Undo());
        Assert.NotEqual(vermelho, a.Palette[2]);
        Assert.Equal(2, a.Get(3, 1));
        Assert.True(a.Undo());
        Assert.Equal(limpa, a.Pixels);
        Assert.False(a.Undo());
        Assert.True(a.Redo());
        Assert.Equal(2, a.Get(3, 1));
        a.BeginEdit();                                                // editar de novo apaga o refazer
        Assert.False(a.CanRedo);
    }

    [AvaloniaFact]
    public void TheWindowDrawsAndSavesToTheLibrary()
    {
        var salvas = new List<string>();
        var vm = new PixelArtViewModel(_dir, null, salvas.Add);
        var w = new PixelArtWindow(vm) { Width = 1180, Height = 760 };
        w.Show();
        Assert.Equal(64, vm.Arte.Width);
        Assert.Equal(8, w.Zoom);                                      // 64 pixels em ~560 pontos
        // o lápis: um traço arrastado sem buracos
        vm.Cor = 8;
        vm.Apertar(2, 2, direito: false);
        vm.Arrastar(20, 2);
        vm.Soltar(20, 2);
        Assert.All(Enumerable.Range(2, 19), x => Assert.Equal(8, vm.Arte.Get(x, 2)));
        // o retângulo cheio só no soltar
        vm.Ferramenta = PixelTool.RetanguloCheio;
        vm.Cor = 11;
        vm.Apertar(30, 30, false);
        vm.Arrastar(40, 40);
        Assert.Equal(1, vm.Arte.Get(35, 35));
        vm.Soltar(40, 40);
        Assert.Equal(11, vm.Arte.Get(35, 35));
        // o botão direito pega a cor; mexer no vermelho muda a paleta e os pixels dela
        vm.Apertar(2, 2, direito: true);
        Assert.Equal(8, vm.Cor);
        vm.Vermelho = 31;
        vm.Verde = 0;
        vm.Azul = 0;
        Assert.Equal(PixelArt.Bgr555(31, 0, 0), vm.Arte.Palette[8]);
        vm.DesfazerCommand.Execute(null);
        Assert.NotEqual(PixelArt.Bgr555(31, 0, 0), vm.Arte.Palette[8]);
        vm.RefazerCommand.Execute(null);
        // nome inválido não salva; o certo grava a TIM e avisa
        vm.Nome = "Muito";
        Assert.False(vm.Salvar());
        vm.Nome = "teto";
        Assert.True(vm.Salvar());
        Assert.Equal(["teto"], salvas);
        string tim = TextureLibrary.PathFor(_dir, "teto");
        PixelArt lida = PixelArt.FromTim(File.ReadAllBytes(tim));
        Assert.Equal(vm.Arte.Palette, lida.Palette);
        Assert.Equal(vm.Arte.Pixels, lida.Pixels);
        Assert.Contains(TextureLibrary.Scan(_dir), t => t.Name == "teto" && t.Width == 64);
        // abrir de novo pela biblioteca
        var vm2 = new PixelArtViewModel(_dir, "teto");
        Assert.Equal(lida.Pixels, vm2.Arte.Pixels);
        Assert.Equal("teto", vm2.Nome);
        Assert.Equal(16, vm.Paleta.Count);
        Assert.NotNull(w.FindControl<Image>("Tela")!.Source);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps1_pixel_art.png"));
        w.Close();
    }
}
