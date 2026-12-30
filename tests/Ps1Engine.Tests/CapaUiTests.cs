using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Capas;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using SkiaSharp;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O editor de capa e de manual pela janela, sem tela (item 48g): a página de comandos do manual (48b), a imagem do
/// usuário na área reservada e a região (48a), o salvar e o exportar.
/// </summary>
[Collection("Studio")]
public sealed class CapaUiTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "capaui_" + Guid.NewGuid().ToString("N")[..8]);

    public CapaUiTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static Button Botao(Window w, string texto) =>
        w.GetLogicalDescendants().OfType<Button>().First(b => b.Content is string s && s.Contains(texto, StringComparison.Ordinal));

    [AvaloniaFact]
    public void ManualGetsTheCommandsPageAndTheCoverTakesTheUsersArtInTheReservedArea()
    {
        var w = new CapaWindow(_dir, null) { Width = 1400, Height = 900 };
        w.Show();
        var vm = (CapaViewModel)w.DataContext!;
        // o manual do PS1: o botão da página de comandos põe a página depois da atual
        vm.ModeloIndex = CapaModelo.Todos.ToList().FindIndex(m => m.Id == "ps1-manual");
        Botao(w, "Página de comandos").Command!.Execute(null);
        Assert.Equal(2, vm.Documento.Paginas.Count);
        Assert.Equal(1, vm.PaginaIndex);
        Assert.Equal("COMANDOS", vm.Documento.Paginas[1].Elementos[0].Texto);
        Assert.Contains(vm.Documento.Paginas[1].Elementos, e => e.Texto == "Correr");
        Assert.StartsWith("✔", vm.Status, StringComparison.Ordinal);
        // a capa do PS2: as 3 áreas reservadas na lista; o arquivo do usuário vai para a tarja da frente no tamanho dela
        vm.ModeloIndex = CapaModelo.Todos.ToList().FindIndex(m => m.Id == "ps2-capa");
        Assert.Equal(3, vm.Reservadas.Count);
        vm.ReservadaIndex = vm.Reservadas.IndexOf("tarja de cima da frente (o logo do console)");
        string tarja = Path.Combine(_dir, "minha_tarja.png");
        using (var bmp = new SKBitmap(64, 8))
        {
            bmp.Erase(SKColors.Blue);
            using var f = File.Create(tarja);
            bmp.Encode(f, SKEncodedImageFormat.Png, 100);
        }
        vm.PreencherReservada(tarja);
        CapaElemento img = vm.Documento.Paginas[0].Elementos[^1];
        Assert.Equal(("imagem", 143.5f, 0f, 129.5f, 18f), (img.Tipo, img.X, img.Y, img.L, img.A));
        Assert.True(File.Exists(Path.Combine(vm.PastaCapas, "minha_tarja.png")));
        vm.RegiaoIndex = 0;
        Botao(w, "Região").Command!.Execute(null);
        Assert.Equal("NTSC U/C", vm.Documento.Paginas[0].Elementos[^1].Texto);
        // salvar e abrir de novo: tudo volta
        vm.Salvar();
        var vm2 = new CapaViewModel(_dir);
        vm2.Abrir(vm.Nome);
        Assert.Contains(vm2.Documento.Paginas[0].Elementos, e => e.Arquivo == "minha_tarja.png");
        Assert.Contains(vm2.Documento.Paginas[0].Elementos, e => e.Texto == "NTSC U/C");
        w.Close();
    }
}
