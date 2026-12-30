using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.World;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>CT3 (28/11/2026): a aba 📦 Conteúdo: cada linha com "gerar pela IA" e "trazer de fora", a aprovação e a caixa.</summary>
public sealed class ConteudoPanelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "conteudo_painel_" + Guid.NewGuid().ToString("N"));
    private readonly List<(RotaIa Rota, ItemConteudo Item, string Pedido)> _pedidos = [];

    public ConteudoPanelTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "scenes"));
        var mundo = new WorldFile();
        mundo.Rooms.Add(new WorldRoomDef { Id = 1, Name = "Hall", Scene = "scenes/sala_1.ps1scene.json" });
        mundo.Save(Path.Combine(_dir, WorldFile.FileName));
        string ia = Path.Combine(_dir, "assets", "ia", "cadeira");
        Directory.CreateDirectory(ia);
        File.WriteAllText(Path.Combine(ia, "cadeira.glb"), "glb");
        new IaObjeto { Nome = "cadeira", Pasta = "cadeira", Malha = "cadeira.glb" }.Save(ia);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private (Window W, ConteudoPanel P) Abrir()
    {
        var p = new ConteudoPanel(() => _dir, (r, i, t) => _pedidos.Add((r, i, t)));
        var w = new Window { Content = p, Width = 1400, Height = 900 };
        w.Show();
        p.Ler();
        return (w, p);
    }

    private static Grid Linha(ConteudoPanel p, string chave) =>
        p.GetLogicalDescendants().OfType<Grid>().Single(g => g.Tag as string == chave);

    private static Button Botao(Grid linha, string inicio) =>
        linha.Children.OfType<Button>().Single(b => (b.Content as string)!.StartsWith(inicio, StringComparison.Ordinal));

    private static T Achar<T>(ConteudoPanel p, string nome) where T : Control =>
        p.GetLogicalDescendants().OfType<T>().Single(c => c.Name == nome);

    private static void Clicar(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [AvaloniaFact]
    public void CadaLinhaTemAsDuasRotasEAAprovacao()
    {
        var (w, p) = Abrir();
        Grid cadeira = Linha(p, "assets/ia/cadeira/cadeira.glb");
        Assert.True(Botao(cadeira, "🤖").IsEnabled);
        Assert.True(Botao(cadeira, "📥").IsEnabled);
        Assert.True(Botao(cadeira, "✔").IsEnabled);
        // a sala falta (sem a cena): aprovar não vale
        Assert.False(Botao(Linha(p, "scenes/sala_1.ps1scene.json"), "✔").IsEnabled);

        Clicar(Botao(cadeira, "✔"));
        Assert.True(ConteudoDoJogo.LerRegistro(_dir)["assets/ia/cadeira/cadeira.glb"].Aprovado);
        Assert.False(Botao(Linha(p, "assets/ia/cadeira/cadeira.glb"), "✔").IsEnabled);
        w.Close();
    }

    [AvaloniaFact]
    public void GerarPelaIaPedeAFilosofia()
    {
        var (w, p) = Abrir();
        Clicar(Botao(Linha(p, "assets/ia/cadeira/cadeira.glb"), "🤖"));
        Assert.Empty(_pedidos);
        Assert.Contains("FILOSOFIA_DO_JOGO.md", Achar<TextBlock>(p, "ConteudoAviso").Text, StringComparison.Ordinal);

        File.WriteAllText(Path.Combine(_dir, "FILOSOFIA_DO_JOGO.md"),
            "# A filosofia\n\n**Bloco de contexto:**\n\n> Jogo de terror num hotel fechado,\n> sempre de noite.\n\n**Bloco de estilo:**\n\n> outro\n");
        Clicar(Botao(Linha(p, "assets/ia/cadeira/cadeira.glb"), "🤖"));
        var (rota, item, pedido) = Assert.Single(_pedidos);
        Assert.Equal((RotaIa.Esteira, "cadeira"), (rota, item.Nome));
        Assert.Equal("O objeto \"cadeira\", que segue o contexto do jogo: Jogo de terror num hotel fechado, sempre de noite.", pedido);
        // o som vai para a IA de efeitos
        Clicar(Botao(Linha(p, ConteudoDoJogo.Listar(_dir).First(i => i.Tipo == TipoConteudo.Som).Chave), "🤖"));
        Assert.Equal(RotaIa.Efeito, _pedidos[^1].Rota);
        w.Close();
    }

    [AvaloniaFact]
    public void ACaixaDeEntradaImportaComOAutorEALicenca()
    {
        Directory.CreateDirectory(CaixaDeEntrada.Pasta(_dir));
        CaixaDeEntradaTests.Wav(Path.Combine(CaixaDeEntrada.Pasta(_dir), "tema.wav"), 22050, 10);
        var (w, p) = Abrir();
        Assert.Equal(TipoEntrada.Musica, CaixaDeEntrada.Listar(_dir).Single().Tipo);
        Assert.Equal("música", Achar<ComboBox>(p, "EntradaTipo").SelectedItem);
        Clicar(Achar<Button>(p, "EntradaImportar"));
        Assert.StartsWith("✖", Achar<TextBlock>(p, "ConteudoAviso").Text, StringComparison.Ordinal); // sem o autor e a licença
        Achar<TextBox>(p, "EntradaAutor").Text = "Fulano";
        Achar<TextBox>(p, "EntradaLicenca").Text = "CC0";
        Achar<ComboBox>(p, "EntradaDestino").SelectedIndex = 1; // a música da sala Hall
        Clicar(Achar<Button>(p, "EntradaImportar"));
        Assert.StartsWith("✔ Entrou como audio/musicas/tema.wav", Achar<TextBlock>(p, "ConteudoAviso").Text, StringComparison.Ordinal);
        Assert.Equal("TEMA", Core.Audio.MusicFile.Load(_dir).Rooms[1].Music);
        Assert.NotNull(Linha(p, "audio/musicas/tema.wav"));
        w.Close();
    }
}
