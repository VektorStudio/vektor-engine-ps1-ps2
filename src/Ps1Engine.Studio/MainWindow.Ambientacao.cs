using Avalonia.Controls;
using Avalonia.Interactivity;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

/// <summary>O painel 🌄 Ambientação na aba do Viewport (<see cref="AmbientacaoPanel"/>): liga os campos à sala aberta.</summary>
public partial class MainWindow
{
    private AmbientacaoPanel? _ambientacao;

    private static AmbienteSala AmbienteDe(RoomGraphNode r) => new()
    {
        Atmosfera = r.Atmosphere, NeblinaPerto = r.FogNear, NeblinaLonge = r.FogFar, NeblinaCor = r.FogColor is { } c ? [.. c] : null,
        Clima = r.Clima is { } w ? new WorldWeatherDef { Tipo = w.Tipo, Intensidade = w.Intensidade, VentoX = w.VentoX, VentoZ = w.VentoZ } : null,
        NeblinaImagem = r.FogImage.Enabled, Pocas = r.Pocas?.Select(p => (float[])p.Clone()).ToList(), Luz = r.Light.Clone(),
        Eco = r.ReverbMode, EcoManual = r.ReverbManual ?? r.ReverbMode != 1, SomAmbiente = r.AmbientSfxId, FaixaCd = r.CddaTrack,
    };

    private void GravarAmbiente(AmbienteSala a, string oQue)
    {
        if (ViewportRoom is not { } r) return;
        r.Atmosphere = a.Atmosfera;
        (r.FogNear, r.FogFar) = (a.NeblinaPerto, a.NeblinaLonge);
        r.FogColor = a.NeblinaCor;
        r.Clima = a.Clima;
        r.FogImage.Enabled = a.NeblinaImagem;
        r.Pocas = a.Pocas;
        r.Light = a.Luz;
        (r.ReverbMode, r.ReverbManual) = (a.Eco, a.EcoManual);
        (r.AmbientSfxId, r.CddaTrack) = (a.SomAmbiente, a.FaixaCd);
        SaveRoomGraphsCache();
        _ambientacaoGravando = true;
        try
        {
            RefreshRoomPanel();
        }
        finally
        {
            _ambientacaoGravando = false;
        }
        UpdateStatus($"🌄 Sala {r.Id}: {oQue}.");
    }

    private bool _ambientacaoGravando;

    /// <summary>O que está na sala para a lista de tirar: os objetos da cena (menos a câmera, que não é ambientação) e os sprites.</summary>
    private List<ItemDaSala> ItensDaSala()
    {
        var l = new List<ItemDaSala>();
        foreach (SceneObject o in Scene.Objects.Where(o => o.Kind != ObjectKind.Camera && o.ParentId == null))
        {
            Guid id = o.Id;
            l.Add(new ItemDaSala($"{o.Name} ({o.Mesh.Triangles.Count} triângulos)", () =>
            {
                Scene.SelectOnly(id);
                Scene.DeleteSelected();
            }));
        }
        if (ViewportRoom is { } r)
        {
            foreach (WorldSpriteDef s in r.Sprites.ToList())
            {
                l.Add(new ItemDaSala($"sprite {s.Atlas}", () =>
                {
                    r.Sprites.Remove(s);
                    SaveRoomGraphsCache();
                    RefreshRoomPanel();
                }));
            }
        }
        return l;
    }

    /// <summary>Põe a sala aberta nos campos, se o painel está aberto.</summary>
    private void RefreshAmbientacao()
    {
        if (VpAmbientacao == null || VpAmbientacaoGrupo?.IsVisible != true) return;
        if (VpAmbientacao.Content is AcaoObjetoPanel acao)
        {
            acao.Recarregar();
            return;
        }
        if (ViewportRoom is { } r && VpAmbientacaoTitulo != null) VpAmbientacaoTitulo.Text = $"🌄 Ambientação: sala {r.Id}, {r.Name}";
        _ambientacao ??= CriarAmbientacao();
        if (!_ambientacaoGravando) _ambientacao.Recarregar();
    }

    private AmbientacaoPanel CriarAmbientacao()
    {
        var p = new AmbientacaoPanel(
            () => ViewportRoom is { } r ? AmbienteDe(r) : null,
            GravarAmbiente,
            () => _roomNodes.Where(n => n.Id != ViewportRoom?.Id).Select(n => (n.Id, n.Name, AmbienteDe(n))).ToList(),
            ItensDaSala,
            () => OnViewportBibliotecaClick(this, new RoutedEventArgs()),
            () => ProjectContext.ProjectDir);
        VpAmbientacao!.Content = p;
        return p;
    }

    /// <summary>O botão da barra do Viewport e o Fechar: mostra ou esconde o painel, com o Viewport à vista.</summary>
    internal void OnAmbientacaoClick(object? sender, RoutedEventArgs e)
    {
        if (VpAmbientacaoGrupo == null) return;
        // o botão ✖ Fechar e o botão da barra com o painel de ambientação aberto fecham; com o 🎯 aberto, a barra troca para este
        if (VpAmbientacaoGrupo.IsVisible && (VpAmbientacao?.Content is not AcaoObjetoPanel || sender is Button { Content: "✖ Fechar" }))
        {
            VpAmbientacaoGrupo.IsVisible = false;
            return;
        }
        if (ViewportRoom == null)
        {
            UpdateStatus("🌄 Ambientação: escolha uma sala no alto do Viewport.");
            return;
        }
        VpAmbientacaoGrupo.IsVisible = true;
        _ambientacao ??= CriarAmbientacao();
        if (VpAmbientacao != null) VpAmbientacao.Content = _ambientacao;
        RefreshAmbientacao();
    }
}
