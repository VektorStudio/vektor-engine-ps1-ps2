using Avalonia.Interactivity;
using Ps1Engine.Core.Build;

namespace Ps1Engine.Studio;

/// <summary>
/// "🔄 Atualizar a engine" (Configurações, DT-125): primeiro mostra o que muda no projeto aberto; o botão de aplicar só
/// liga depois, e só aplica se o plano continuar o mesmo que foi mostrado (<see cref="AtualizarEngine"/>).
/// </summary>
public partial class MainWindow
{
    private string? _planoEngineMostrado;

    /// <summary>O plano para o projeto aberto, ou o motivo de não ter plano.</summary>
    internal static (PlanoDaEngine? Plano, string? Problema) PlanoDaEngineDoProjeto()
    {
        string projeto = ProjectContext.ProjectDir;
        try
        {
            if (Program.ModoLite && AtualizarEngine.LiteHomePs1() is { } lite)
                return (AtualizarEngine.PlanejarLite(lite, projeto, ps2: false), null);
            string? referencia = AtualizarEngine.ReferenciaPs1(null, projeto);
            if (referencia == null) return (null, "A engine de referência (projects/MeuJogoPS1) não foi achada.");
            return (AtualizarEngine.Planejar(referencia, projeto, ps2: false), null);
        }
        catch (InvalidOperationException ex)
        {
            return (null, ex.Message);
        }
    }

    internal void OnEnginePreviewClick(object? sender, RoutedEventArgs? e)
    {
        var (plano, problema) = PlanoDaEngineDoProjeto();
        _planoEngineMostrado = plano?.Texto();
        if (EngineUpdatePlanText != null) EngineUpdatePlanText.Text = problema ?? _planoEngineMostrado;
        if (BtnEngineApply != null) BtnEngineApply.IsEnabled = plano is { NadaAMudar: false };
        if (BtnEngineRollback != null) BtnEngineRollback.IsEnabled = AtualizarEngine.ListarCopias(ProjectContext.ProjectDir).Count > 0;
        UpdateStatus(problema ?? (plano!.NadaAMudar ? "Engine do projeto: já está igual à de referência." : $"Engine do projeto: {plano.Novos.Count} novo(s), {plano.Trocados.Count} trocado(s), {plano.Removidos.Count} removido(s)."));
    }

    internal void OnEngineApplyClick(object? sender, RoutedEventArgs? e)
    {
        var (plano, problema) = PlanoDaEngineDoProjeto();
        if (plano == null || _planoEngineMostrado == null || plano.Texto() != _planoEngineMostrado)
        {
            // o projeto ou a engine mudaram depois do "Ver o que muda": mostra de novo, sem aplicar
            OnEnginePreviewClick(sender, e);
            UpdateStatus(problema ?? "O que muda ficou diferente do que foi mostrado: confira de novo e clique outra vez.", "#F9E2AF");
            return;
        }
        try
        {
            AtualizacaoFeita feita = Program.ModoLite && AtualizarEngine.LiteHomePs1() is { } lite
                ? AtualizarEngine.AplicarLite(lite, plano.Projeto, ps2: false)
                : AtualizarEngine.Aplicar(plano.Referencia, plano.Projeto, ps2: false);
            string fim = feita.CopiaDeSeguranca != null ? $"Os arquivos trocados estão em {feita.CopiaDeSeguranca}." : "Nenhum arquivo foi trocado.";
            if (EngineUpdatePlanText != null) EngineUpdatePlanText.Text = feita.Plano.Texto() + "Feito. " + fim + " Compile (F5) para conferir.";
            AppendLog($"🔄 Engine do projeto atualizada: {feita.Plano.Novos.Count} novo(s), {feita.Plano.Trocados.Count} trocado(s), {feita.Plano.Removidos.Count} removido(s). {fim}");
            UpdateStatus("Engine do projeto atualizada; compile para conferir.", "#A6E3A1");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            UpdateStatus("✖ A atualização parou: " + ex.Message, "#F38BA8");
        }
        _planoEngineMostrado = null;
        if (BtnEngineApply != null) BtnEngineApply.IsEnabled = false;
        if (BtnEngineRollback != null) BtnEngineRollback.IsEnabled = AtualizarEngine.ListarCopias(ProjectContext.ProjectDir).Count > 0;
    }

    internal void OnEngineRollbackClick(object? sender, RoutedEventArgs? e)
    {
        string projeto = ProjectContext.ProjectDir;
        try
        {
            RestauracaoFeita rest = AtualizarEngine.RestaurarCopia(projeto);
            string msg = $"↩ Cópia '{rest.CopiaRestaurada}' restaurada ({rest.Restaurados} restaurado(s), {rest.RemovidosNovos} arquivo(s) novo(s) removido(s)). Compile para conferir.";
            if (EngineUpdatePlanText != null) EngineUpdatePlanText.Text = msg;
            AppendLog(msg);
            UpdateStatus("Versão anterior da engine restaurada.", "#A6E3A1");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
        {
            UpdateStatus("✖ Não foi possível restaurar: " + ex.Message, "#F38BA8");
        }
        _planoEngineMostrado = null;
        if (BtnEngineApply != null) BtnEngineApply.IsEnabled = false;
        if (BtnEngineRollback != null) BtnEngineRollback.IsEnabled = AtualizarEngine.ListarCopias(projeto).Count > 0;
    }
}
