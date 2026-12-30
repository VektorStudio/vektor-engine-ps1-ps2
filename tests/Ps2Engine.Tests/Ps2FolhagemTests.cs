using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A folhagem no PS2 (item 8 das ferramentas estilo Blender), sem mudar a engine: a aba 🏠 Cena abre a janela, o Pôr na
/// cena grava um tufo de cartões cruzados como objeto do projeto (com a textura da folha) e o põe na sala uma vez por
/// tufo, com o giro e o tamanho de cada um e sem colidir; o cena.json leva tudo e o PS2 lê a malha com a UV. A sala não
/// passa dos 64 objetos da engine.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2FolhagemTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2folha_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2FolhagemTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string Folha()
    {
        string png = Path.Combine(_dir, "folha.png");
        using var bmp = new SKBitmap(32, 32);
        bmp.Erase(SKColors.Transparent);
        for (int y = 4; y < 32; y++)
            for (int x = 16 - y / 3; x < 16 + y / 3; x++) bmp.SetPixel(x, y, new SKColor(50, 130, 40));
        using SKData d = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(png, d.ToArray());
        return png;
    }

    [AvaloniaFact]
    public void OTufoViraObjetoERepeteNaSala()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoFolha");
        var vm = new Ps2CenaViewModel(p);
        vm.NovaSala();
        var painel = new Ps2CenaPanel { DataContext = vm };
        var win = new Window { Content = painel, Width = 1200, Height = 800 };
        win.Show();
        Assert.Contains(painel.GetLogicalDescendants().OfType<Button>(), b => b.Name == "FolhagemBotao");
        FolhagemWindow f = painel.AbrirFolhagem()!;
        f.Show();
        Assert.Contains(f.GetLogicalDescendants().OfType<Button>(), b => b.Name == "BtnFolhagemImagem");
        var o = new FolhagemOpcoes(Largura: 4, Profundidade: 3, Tufos: 18, Altura: 0.8f, LarguraCartao: 0.6f, Planos: 3, DoisLados: true, Variacao: 0.3f, Semente: 4);
        f.Opcoes = o;
        f.Textura = FolhagemWindow.LerImagem(Folha());
        Assert.Contains("18 tufos = 18 objetos", f.InfoText);
        Assert.True(f.Aplicar(), f.InfoText);

        // o tufo gravado como objeto: a malha de um tufo, com a textura da folha
        string dir = Path.Combine(IaOrquestrador.PastaIa(p), IaOrquestrador.Slug("Folhagem"));
        IaObjeto obj = IaObjeto.Load(dir);
        Assert.Equal("Folhagem", obj.Nome);
        Assert.Equal("textura.png", obj.Textura);
        Assert.True(File.Exists(Path.Combine(dir, "textura.png")));
        Assert.Equal(Folhagem.TriangulosPorTufo(o), obj.Faces);
        Assert.Contains("Folhagem", vm.Modelos);
        // o PS2 lê a malha com a UV da folha (S,T de 0 a 1)
        Ps2Projeto.Ps2Malha m = Ps2Projeto.MalhaDoObjeto(dir, obj, comTextura: true)!;
        Assert.NotNull(m.St);
        Assert.All(m.St!, st => Assert.True(st.X is >= 0 and <= 1 && st.Y is >= 0 and <= 1));

        // um por tufo na sala, sem colidir, com o tamanho e o giro de cada um
        Assert.Equal(18, vm.Documento.Objects.Count);
        vm.Salvar();
        SalaCena sala = Ps2Cena.Ler(p).Single();
        Assert.Equal(18, sala.Objetos.Count);
        List<TufoFolhagem> tufos = Folhagem.Pontos(o);
        for (int i = 0; i < tufos.Count; i++)
        {
            ObjetoCena oc = sala.Objetos[i];
            Assert.Equal("Folhagem", oc.Modelo);
            Assert.False(oc.Colide);
            Assert.Equal(tufos[i].Pe.X, oc.X, 3);
            Assert.Equal(tufos[i].Pe.Z, oc.Z, 3);
            Assert.Equal(0f, oc.Y, 3);
            Assert.Equal(Folhagem.Escala(tufos[i], o), oc.Escala, 3);
            // o giro em volta do eixo vertical (o sinal segue a troca de eixos do Studio para o jogo)
            Assert.Equal(tufos[i].GiroGraus * MathF.PI / 180f, MathF.Abs(oc.Giro), 3);
        }
        var (erros, _) = Ps2Cena.Validar([sala], vm.Modelos);
        Assert.Empty(erros);

        // a segunda folhagem tem outro nome; e a sala não passa dos 64 objetos
        Assert.True(f.Aplicar(), f.InfoText);
        Assert.Contains("Folhagem 2", vm.Modelos);
        Assert.Equal(36, vm.Documento.Objects.Count);
        f.Opcoes = o with { Tufos = 40 };
        Assert.False(f.Aplicar());
        Assert.Contains("cabem só mais 28", f.InfoText);
        Assert.Equal(36, vm.Documento.Objects.Count);
        f.Close();
        win.Close();
    }
}
