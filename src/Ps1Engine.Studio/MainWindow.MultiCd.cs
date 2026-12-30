using System.Globalization;
using Avalonia.Input;
using Avalonia.Interactivity;
using Ps1Engine.Core.CdRom;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// Multi-CD (DT-119): o campo "disco" da sala (aba Cenários) e o botão "💿 Multi-CD: os discos" (aba Build), que mostra o
/// plano (as salas de cada disco) e os discos que o último build gravou. A gravação é do build
/// (<see cref="Ps1MultiDisco.Masterizar"/>).
/// </summary>
public partial class MainWindow
{
    private void OnRoomDiscoKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyRoomDisco();
    }

    private void OnRoomDiscoLostFocus(object? sender, RoutedEventArgs e) => ApplyRoomDisco();

    /// <summary>O disco da sala (1 a 4). Inválido: recusa e volta o valor de antes.</summary>
    internal bool ApplyRoomDisco()
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || VpRoomDisco == null) return false;
        string t = (VpRoomDisco.Text ?? string.Empty).Trim();
        if (!int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out int d) || d < 1 || d > Ps1MultiDisco.MaxDiscos)
        {
            UpdateStatus($"✖ disco: de 1 a {Ps1MultiDisco.MaxDiscos}.", "#F38BA8");
            RefreshRoomPanel();
            return false;
        }
        byte novo = d == 1 ? (byte)0 : (byte)d; // 0 = o disco 1 (o rooms.json não ganha o campo)
        if (room.Disco == novo) return true;
        room.Disco = novo;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus($"Sala {room.Id}: no disco {d}. " + (d > 1 ? "O build grava um disco por sala marcada (output/game_disco1.bin...)." : ""));
        return true;
    }

    /// <summary>O texto do plano: as salas de cada disco e os problemas (disco sem sala, número fora de 1..4).</summary>
    internal static List<string> TextoDoPlano(WorldFile w)
    {
        var linhas = new List<string>();
        List<string> problemas = Ps1MultiDisco.Validar(w);
        int total = Ps1MultiDisco.TotalDe(w);
        if (total <= 1 && problemas.Count == 0)
        {
            linhas.Add("💿 Multi-CD: todas as salas estão no disco 1 (o jogo cabe num disco). Para dividir, ponha o número do disco no campo \"disco (Multi-CD)\" da sala, na aba Cenários.");
            return linhas;
        }
        linhas.Add($"💿 Multi-CD: {total} discos.");
        for (int d = 1; d <= total; d++)
        {
            var salas = w.Rooms.Where(r => Ps1MultiDisco.DiscoDa(r) == d).Select(r => $"{r.Id} {r.Name}").ToList();
            linhas.Add($"   disco {d}: {(salas.Count > 0 ? string.Join(", ", salas) : "(nenhuma sala)")}");
        }
        linhas.AddRange(problemas.Select(p => "✖ " + p));
        return linhas;
    }

    private void OnConfigureMultiDiscClick(object? sender, RoutedEventArgs e)
    {
        WorldFile? w = _roomNodes.Count > 0 ? WorldFromGraph() : WorldFile.TryLoad(ProjectContext.ProjectDir);
        if (w == null)
        {
            AppendLog("💿 Multi-CD: o projeto não tem salas (rooms.json).");
            return;
        }
        foreach (string l in TextoDoPlano(w)) AppendLog(l);
        string output = Path.Combine(ProjectContext.ProjectDir, "output");
        string m3u = Path.Combine(output, "game.m3u");
        if (Ps1MultiDisco.TotalDe(w) > 1)
        {
            if (File.Exists(m3u))
            {
                foreach (string cue in File.ReadAllLines(m3u).Where(l => l.Trim().Length > 0))
                {
                    string bin = Path.Combine(output, Path.ChangeExtension(cue.Trim(), ".bin"));
                    AppendLog(File.Exists(bin)
                        ? string.Create(CultureInfo.InvariantCulture, $"   gravado: {cue.Trim()} ({new FileInfo(bin).Length / 1024} KB)")
                        : $"   ✖ falta {Path.GetFileName(bin)} (compile de novo)");
                }
                AppendLog($"   No DuckStation, abra {m3u}; a troca de disco é pelo menu do DuckStation (em inglês: System → Change Disc), que faz o papel da tampa do console.");
            }
            else
            {
                AppendLog("   Os discos ainda não foram gravados: compile (F5) para gravar output/game_disco1.bin, game_disco2.bin... e o game.m3u.");
            }
        }
        UpdateStatus($"Multi-CD: {Ps1MultiDisco.TotalDe(w)} disco(s)");
    }
}
