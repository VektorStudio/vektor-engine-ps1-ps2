using Avalonia.Interactivity;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Studio;

/// <summary>
/// O botão 🎨 Material do painel de Textura (item 7 das ferramentas estilo Blender, 04/11/2026): abre o
/// <see cref="MaterialWindow"/> sobre a cena do Viewport; cada mudança redesenha os painéis do objeto e da textura.
/// </summary>
public partial class MainWindow
{
    private void OnMaterialClick(object? sender, RoutedEventArgs e) => AbrirMaterial().Show(this);

    private void OnPerfilClick(object? sender, RoutedEventArgs e) => AbrirPerfil()?.Show(this);

    /// <summary>
    /// Os perfis de modelo 3D (itens 11 e 12 do pedido 2) para o objeto ativo: a conferência e a redução para o perfil
    /// (um passo de desfazer). null sem objeto ativo.
    /// </summary>
    internal PerfilModeloWindow? AbrirPerfil()
    {
        if (Scene.Active is not { } a)
        {
            UpdateStatus("📏 Perfil: escolha um objeto no Viewport.");
            return null;
        }
        Guid id = a.Id;
        _textureLibrary = TextureLibrary.Scan(ProjectContext.ProjectDir);
        return new PerfilModeloWindow("PS1", a.Name, () => Scene.Find(id)?.Mesh,
            () => Scene.Find(id)?.Texture is { } t ? _textureLibrary.FirstOrDefault(x => x.Name == t.Name) : null,
            r =>
            {
                if (Scene.Find(id) == null) return "o objeto saiu da cena";
                Scene.SetMesh(id, r, "Reduzir para o perfil");
                Viewport3D?.InvalidateVisual();
                return null;
            });
    }

    /// <summary>A janela do material do console sobre a cena do Viewport (os objetos selecionados).</summary>
    internal MaterialWindow AbrirMaterial()
    {
        _textureLibrary = TextureLibrary.Scan(ProjectContext.ProjectDir);
        return new MaterialWindow(Scene, () => _textureLibrary, () =>
        {
            RefreshTexturePanel();
            RefreshObjectCollision();
            Viewport3D?.InvalidateVisual();
        });
    }
}
