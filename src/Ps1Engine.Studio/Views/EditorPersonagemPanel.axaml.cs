using System.Numerics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio.Views;

/// <summary>Tela da aba 🧍 Editor de personagem (item 53); o DataContext é um <see cref="ViewModels.EditorPersonagemViewModel"/>.</summary>
public partial class EditorPersonagemPanel : UserControl
{
    private ViewModels.EditorPersonagemViewModel? _vm;

    public EditorPersonagemPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Ligar(DataContext as ViewModels.EditorPersonagemViewModel);
        if (this.FindControl<Viewport3DControl>("EditorViewport") is { } v)
        {
            // tocar no corpo escolhe a parte; soltar uma peça perto de outro encaixe a muda de lugar
            v.FaceClicada += (o, tri) =>
            {
                if (o.Name == "Corpo") _vm?.TocarTriangulo(tri);
            };
            v.ObjetoSolto += () =>
            {
                if (_vm == null || v.Scene.Objects.FirstOrDefault(o => v.Scene.Selected.Contains(o.Id) && o.Name.StartsWith("peça: ", StringComparison.Ordinal)) is not { } peca)
                {
                    MostrarPrevia();
                    return;
                }
                Matrix4x4 w = v.Scene.WorldMatrix(peca);
                Vector3 meio = peca.Mesh.Positions.Aggregate(Vector3.Zero, (a, b) => a + Vector3.Transform(b, w)) / Math.Max(1, peca.Mesh.Positions.Count);
                _vm.PecaSolta(peca.Name["peça: ".Length..], meio);
            };
            // um objeto da Produção IA arrastado da lista e solto em cima do personagem: o encaixe mais perto (DT-235)
            v.ObjetoIaSolto += (nome, ponto) => _vm?.ObjetoSolto(nome, ponto);
        }
        if (this.FindControl<ListBox>("EditorObjetosArrastar") is { } lista)
            lista.AddHandler(PointerPressedEvent, OnArrastarObjeto, RoutingStrategies.Tunnel);
    }

    private async void OnArrastarObjeto(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is not Control c || !e.GetCurrentPoint(c).Properties.IsLeftButtonPressed) return;
        if (c.DataContext is not string nome) return;
        var dados = new DataObject();
        dados.Set(Viewport3DControl.FormatoObjetoIa, nome);
        await DragDrop.DoDragDrop(e, dados, DragDropEffects.Copy);
    }

    private void Ligar(ViewModels.EditorPersonagemViewModel? vm)
    {
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = vm;
        if (vm == null) return;
        vm.PropertyChanged += OnVmChanged;
        MostrarPrevia();
    }

    private void OnVmChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModels.EditorPersonagemViewModel.Previa)) MostrarPrevia();
    }

    private bool _primeira = true;

    private void MostrarPrevia()
    {
        if (Viewport is not { } v || _vm == null) return;
        v.Scene = _vm.Previa;
        // os encaixes como marcas (o lugar e o nome)
        v.Overlays.Clear();
        foreach (var (pos, nome) in _vm.MarcasEncaixe)
            v.Overlays.Add(new ViewportOverlay(pos - new Vector3(0.015f), pos + new Vector3(0.015f), Color.FromRgb(120, 220, 255), nome, pos));
        if (_primeira && _vm.Previa.Objects.Count > 0)
        {
            v.FrameAll();
            _primeira = false;
        }
        v.InvalidateVisual();
    }

    private async void OnAbrirArquivo(object? sender, RoutedEventArgs e)
    {
        if (_vm == null || TopLevel.GetTopLevel(this)?.StorageProvider is not { } sp) return;
        var f = await sp.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Personagem com esqueleto",
            AllowMultiple = false,
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Personagem com esqueleto") { Patterns = ["*.glb", "*.gltf", "*.fbx", "*.dff"] }],
        });
        if (f.Count > 0 && f[0].TryGetLocalPath() is { } caminho && _vm.AbrirArquivo(caminho)) _primeira = true;
        MostrarPrevia();
    }

    private void OnTirarPeca(object? sender, RoutedEventArgs e)
    {
        if (this.FindControl<ListBox>("EditorPecasList")?.SelectedItem is ViewModels.PecaItem p) _vm?.TirarPecaCommand.Execute(p);
    }

    /// <summary>O Viewport do personagem (os testes conferem o que ele mostra).</summary>
    public Viewport3DControl? Viewport => this.FindControl<Viewport3DControl>("EditorViewport");
}
