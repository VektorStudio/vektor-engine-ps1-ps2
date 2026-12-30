using System.Globalization;
using Avalonia.Interactivity;
using Avalonia.Media;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// O mapa de calor do robô de QA (item 52a) no Viewport do PS1: o botão "🤖 Robô" lê o <c>cache/robo_qa.txt</c> que o gate
/// <c>emulator</c> grava (o ROBOTEST do jogo anda por todas as salas) e pinta no chão da sala aberta um ladrilho por ponto:
/// verde = 60 quadros por segundo com folga, amarelo = perto das 263 linhas do quadro, vermelho = passou do quadro ou a
/// colisão falhou (atravessou uma caixa, ficou dentro, saiu da sala).
/// </summary>
public partial class MainWindow
{
    private bool _showRobo;

    internal bool ShowRobo => _showRobo;

    internal int LastRoboPoints { get; private set; }

    private void OnToggleRoboClick(object? sender, RoutedEventArgs e) => SetShowRobo(!_showRobo);

    /// <summary>Liga/desliga o mapa de calor do robô no Viewport.</summary>
    internal void SetShowRobo(bool on)
    {
        _showRobo = on;
        if (BtnVpRobo != null)
        {
            BtnVpRobo.Background = Tema.Pincel(on ? "#A6E3A1" : "#313244");
            BtnVpRobo.Foreground = Tema.Pincel(on ? "#11111B" : "#CDD6F4");
        }
        RefreshRoboMapa();
        if (!on) return;
        UpdateStatus(LastRoboPoints > 0
            ? $"🤖 Robô de QA: {LastRoboPoints} ponto(s) nesta sala (verde = folga; amarelo = perto das {Ps1Robo.LinhasPorQuadro} linhas do quadro; vermelho = passou ou a colisão falhou)."
            : $"🤖 Robô de QA: nenhum ponto desta sala em {RoboQa.Caminho(ProjectContext.ProjectDir)}. Rode o gate: python tools/verify/verify.py emulator");
    }

    /// <summary>Refaz os ladrilhos da sala aberta (chamado com as caixas de colisão, quando a sala muda).</summary>
    private void RefreshRoboMapa()
    {
        if (Viewport3D == null) return;
        Viewport3D.MapaCalor.Clear();
        LastRoboPoints = 0;
        if (_showRobo && ViewportRoom is { } room)
        {
            string sala = room.Id.ToString(CultureInfo.InvariantCulture);
            List<RoboPonto> pontos = Ps1Robo.Ler(RoboQa.Linhas(ProjectContext.ProjectDir), GameFlowDef.LinesBudget(GameFlowDef.Load(ProjectContext.ProjectDir).FramesPerSecond)).Where(p => p.Sala == sala).ToList();
            LastRoboPoints = pontos.Count;
            Viewport3D.MapaCalor.AddRange(Viewport3DControl.MarcasDoRobo(pontos, p => p.Falhas > 0 ? $"{p.Medida:0} linhas {p.Motivos}" : ""));
        }
        Viewport3D.InvalidateVisual();
    }
}
