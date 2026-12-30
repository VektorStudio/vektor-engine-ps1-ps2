using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// A porta que recorta a parede no viewport do PS1 (item 52c, 2.4): soltar uma "Porta" sobre uma parede alinhada tira o
/// vão da malha da parede, põe a porta no vão (atravessável), faz do portal da sala para a de destino o portal do vão
/// (o escolhido no painel da sala, ou um novo para a primeira outra sala), e a colisão e a grade de navegação saem da
/// malha nova. Um Ctrl+Z volta a malha, a porta e o portal.
/// </summary>
public partial class MainWindow
{
    private void InitPortaNaParede()
    {
        if (Viewport3D != null) Viewport3D.ObjetoSolto += () => CortarPortaNaParede();
    }

    /// <summary>A porta ativa está sobre uma parede: recorta. Devolve true se cortou.</summary>
    internal bool CortarPortaNaParede(uint? destino = null)
    {
        if (Scene.Active is not { } porta || !PortaNaParede.EhPorta(porta) || PortaNaParede.ParedeSob(Scene, porta) is not { } parede) return false;
        CorteDaParede? corte = PortaNaParede.Cortar(Scene, parede, porta, out string erro);
        if (corte == null)
        {
            UpdateStatus($"✖ A porta não recortou a parede '{parede.Name}': {erro}.", "#F38BA8");
            return false;
        }
        RoomGraphNode? sala = ViewportRoom;
        uint? para = destino ?? SelectedPortal()?.ToRoomId ?? _roomNodes.Where(n => sala != null && n.Id != sala.Id).Select(n => (uint?)n.Id).FirstOrDefault();
        RoomGraphConnection? conn = sala != null && para != null ? _roomConnections.FirstOrDefault(c => c.FromRoomId == sala.Id && c.ToRoomId == para) : null;
        bool novo = conn == null && sala != null && para != null;
        if (novo) conn = new RoomGraphConnection { FromRoomId = sala!.Id, ToRoomId = para!.Value };
        (float[] Min, float[] Max)? antes = conn != null && !novo ? ([.. conn.TriggerMin], [.. conn.TriggerMax]) : null;
        (float[] min, float[] max) = PortaRecortada.AreaDoPortal(corte.Vao);
        void Aplicar()
        {
            if (conn == null) return;
            if (novo && !_roomConnections.Contains(conn)) _roomConnections.Add(conn);
            conn.TriggerMin = [.. min];
            conn.TriggerMax = [.. max];
            PortalMudou();
        }
        void Voltar()
        {
            if (conn == null) return;
            if (novo) _roomConnections.Remove(conn);
            else if (antes is { } a)
            {
                conn.TriggerMin = [.. a.Min];
                conn.TriggerMax = [.. a.Max];
            }
            PortalMudou();
        }
        Scene.Checkpoint("Porta na parede", new PassoExtra(Voltar, Aplicar));
        parede.Mesh = corte.Malha;
        PortaNaParede.EncaixarPorta(Scene, porta, corte.Vao);
        Aplicar();
        Scene.NotifyChanged();
        string vaoTxt = $"{corte.Vao.Largura:0.##} × {corte.Vao.Altura:0.##} m";
        UpdateStatus(conn == null
            ? $"✔ A porta recortou a parede '{parede.Name}' ({vaoTxt}). Sem outra sala no 🗺 Grafo de Salas, nenhum portal foi feito."
            : $"✔ A porta recortou a parede '{parede.Name}' ({vaoTxt}); o portal → Sala {conn.ToRoomId} é o vão{(novo ? " (novo: acerte a chegada no painel da sala)" : "")}. Ctrl+Z desfaz tudo.",
            "#A6E3A1");
        return true;
    }

    /// <summary>O portal mudou fora do painel (o corte ou o desfazer): grava o mundo e redesenha a colisão e a grade.</summary>
    private void PortalMudou()
    {
        SaveRoomGraphsCache();
        RenderRoomGraph();
        RefreshRoomPanel();
        RefreshColliderOverlays();
        RefreshNavOverlays();
    }
}
