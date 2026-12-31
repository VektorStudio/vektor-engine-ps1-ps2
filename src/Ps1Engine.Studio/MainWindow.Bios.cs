using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Ps1Engine.Core.Silicon;

namespace Ps1Engine.Studio;

/// <summary>
/// Card da BIOS: identifica a BIOS configurada pelo conteúdo (antes era um texto fixo dizendo "validada"), lista as
/// BIOS encontradas para escolher, avisa se a região não combina com a licença do disco e põe a escolhida no DuckStation.
/// </summary>
public partial class MainWindow
{
    private List<BiosInfo> _biosList = [];
    private bool _syncingBios;

    internal IReadOnlyList<BiosInfo> BiosList => _biosList;

    internal string BiosTitleText => BiosStatusTitle?.Text ?? string.Empty;

    private static string? RepoRootForBios()
    {
        for (DirectoryInfo? d = new(ProjectContext.ProjectDir); d != null; d = d.Parent)
        {
            if (Directory.Exists(Path.Combine(d.FullName, "tools")) && Directory.Exists(Path.Combine(d.FullName, "projects"))) return d.FullName;
        }
        return Ps1Engine.Core.Build.AtualizarEngine.LiteHomePs1() ?? (Program.ModoLite ? AppContext.BaseDirectory : null);
    }

    private string ConfiguredBiosPath()
    {
        string p = _engineConfig.BiosPath;
        if (Path.IsPathRooted(p)) return p;
        return RepoRootForBios() is { } root ? Path.Combine(root, p) : Path.GetFullPath(p);
    }

    /// <summary>Lê as BIOS, identifica a configurada e preenche o card.</summary>
    internal void RefreshBiosCard()
    {
        if (BiosStatusTitle == null) return;
        string? root = RepoRootForBios();
        _biosList = root == null ? [] : BiosInfo.Scan(BiosInfo.DefaultDirs(root));
        BiosInfo cur = BiosInfo.Identify(ConfiguredBiosPath());
        char? lic = BiosInfo.LicenseRegion(ProjectContext.ProjectDir);
        bool good = cur.Usable;
        BiosStatusTitle.Text = cur.Kind switch
        {
            BiosKind.Sony => $"✔ BIOS da Sony {cur.Version} ({cur.RegionName})",
            BiosKind.OpenBios => "✔ OpenBIOS (livre): boot Vektor 32 ativo (sem marcas da Sony, sem tela preta)",
            BiosKind.Vazia => "✖ A BIOS configurada é só zeros: não é uma BIOS",
            BiosKind.NaoExiste => "✖ BIOS não encontrada",
            _ => "⚠ BIOS não identificada",
        };
        BiosStatusTitle.Foreground = Tema.Pincel(good ? "#A6E3A1" : "#F38BA8");
        BiosStatusDetail!.Text = $"{cur.Label}\n{_biosList.Count(b => b.Usable)} BIOS que rodam encontradas neste computador.";
        if (BiosCardBorder != null) BiosCardBorder.BorderBrush = Tema.Pincel(good ? "#A6E3A1" : "#F38BA8");
        if (BiosLicenseInfo != null)
        {
            BiosLicenseInfo.Text = lic == null
                ? "Sem licença comercial (Sony): a engine exibe a tela própria VEKTOR 32 Open System BIOS no boot."
                : cur.Kind == BiosKind.Sony && cur.Region != lic
                    ? $"⚠ A licença do disco é da região {lic} e a BIOS é da {cur.Region}: o console recusa (use uma BIOS da mesma região)."
                    : $"Licença da região {lic}: com BIOS comercial exibe boot da região; em OpenBIOS exibe a tela VEKTOR 32.";
        }
        if (BiosCombo != null)
        {
            _syncingBios = true;
            try
            {
                BiosCombo.ItemsSource = _biosList.Select(b => b.Label).ToList();
                BiosCombo.SelectedIndex = _biosList.FindIndex(b => string.Equals(Path.GetFullPath(b.Path), Path.GetFullPath(cur.Path), StringComparison.OrdinalIgnoreCase));
                // a BIOS configurada não existe: a caixa diz o que fazer em vez de ficar vazia (DSU8, revisão 17/11)
                BiosCombo.PlaceholderText = _biosList.Count == 0 ? "nenhuma BIOS encontrada neste computador" : "escolha a BIOS para o DuckStation";
            }
            finally
            {
                _syncingBios = false;
            }
        }
    }

    private void OnBiosComboChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingBios || BiosCombo is not { SelectedIndex: >= 0 } c || c.SelectedIndex >= _biosList.Count) return;
        UseBios(_biosList[c.SelectedIndex]);
    }

    /// <summary>Usa esta BIOS no Studio (config.ini deste computador).</summary>
    internal void UseBios(BiosInfo b)
    {
        if (!b.Usable)
        {
            AppendLog($"✖ {b.Label}");
            return;
        }
        _engineConfig.BiosPath = b.Path;
        SaveEngineConfig();
        AppendLog($"BIOS: {b.Label}");
        RefreshBiosCard();
    }

    private void OnUseBiosInDuckStationClick(object? sender, RoutedEventArgs e)
    {
        BiosInfo cur = BiosInfo.Identify(ConfiguredBiosPath());
        string? local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        if (string.IsNullOrEmpty(local))
        {
            AppendLog("✖ Pasta do DuckStation não encontrada (LOCALAPPDATA).");
            return;
        }
        try
        {
            AppendLog("🦆 " + BiosInfo.UseInDuckStation(cur, Path.Combine(local, "DuckStation")));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppendLog("✖ " + ex.Message);
        }
    }
}
