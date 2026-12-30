using Avalonia.Interactivity;
using Ps1Engine.Core.CdRom;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

public partial class MainWindow
{
    private void OnPublicarJogoFinalClick(object? sender, RoutedEventArgs e)
    {
        string proj = ProjectContext.ProjectDir;
        if (string.IsNullOrWhiteSpace(proj) || !Directory.Exists(proj))
        {
            UpdateStatus("✖ Publicação Final: abra um projeto de PS1 primeiro.", "#F38BA8");
            return;
        }
        var win = new PublicadorFinalWindow(proj);
        win.ShowDialog(this);
    }

    private void OnExportarPopstarterClick(object? sender, RoutedEventArgs e)
    {
        string proj = ProjectContext.ProjectDir;
        if (string.IsNullOrWhiteSpace(proj) || !Directory.Exists(proj))
        {
            UpdateStatus("✖ POPStarter: abra um projeto de PS1 primeiro.", "#F38BA8");
            return;
        }
        string cue = Path.Combine(proj, "output", "game.cue");
        if (!File.Exists(cue))
        {
            UpdateStatus("✖ POPStarter: ainda não há imagem compilada (output/game.cue). Clique em ▶ Jogar (F5) ou compile primeiro.", "#F38BA8");
            return;
        }
        try
        {
            string nome = new DirectoryInfo(proj).Name.ToUpperInvariant();
            string outVcd = Path.Combine(proj, "output", "POPSTARTER", "POPS", nome + ".VCD");
            ResultadoVcd res = PopstarterVcd.ConverterCueParaVcd(cue, outVcd);
            AppendLog($"💿 POPStarter (.VCD para PS2/OPL): {res.CaminhoVcd} ({res.TotalSetores} setores, {res.TamanhoBytes / 1048576.0:0.1} MB)");
            AppendLog($"📄 Instruções de uso no PS2 gravadas em: {res.GuiaPs2}");
            AppendLog("💡 Dica: no PS2/PS1, aperte L1 + R1 + SELECT durante o jogo para abrir o diagnóstico em tempo real na TV.");
            UpdateStatus($"✔ .VCD para PS2 (POPStarter) gerado: {Path.GetFileName(res.CaminhoVcd)}", "#A6E3A1");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            UpdateStatus("✖ POPStarter falhou: " + ex.Message, "#F38BA8");
        }
    }
}
