using Avalonia.Interactivity;
using Ps1Engine.Core.Build;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// "🔄 Atualizar a engine do projeto" na janela do PS2 (⚙ Projeto → 🔧 Ferramentas, DT-125): o mesmo da janela do PS1,
/// com o modelo do projeto (engines/ps2/&lt;modelo&gt;) como referência. Primeiro mostra; só aplica o que foi mostrado.
/// </summary>
public partial class Ps2Window
{
    private string? _planoEngineMostrado;

    internal (PlanoDaEngine? Plano, string? Problema) PlanoDaEngineDoProjeto()
    {
        if (Vm is not { } vm) return (null, "Nenhum projeto de PS2 aberto.");
        string projeto = vm.Pasta;
        try
        {
            if (Program.ModoLite && AtualizarEngine.LiteHomePs2() is { } lite)
                return (AtualizarEngine.PlanejarLite(lite, projeto, ps2: true), null);
            string? referencia = AtualizarEngine.ReferenciaPs2(projeto);
            if (referencia == null) return (null, "O modelo do projeto (engines/ps2) não foi achado.");
            return (AtualizarEngine.Planejar(referencia, projeto, ps2: true), null);
        }
        catch (InvalidOperationException ex)
        {
            return (null, ex.Message);
        }
    }

    internal void OnEngineVerClick(object? sender, RoutedEventArgs? e)
    {
        var (plano, problema) = PlanoDaEngineDoProjeto();
        _planoEngineMostrado = plano?.Texto();
        EnginePlanoText.Text = problema ?? _planoEngineMostrado;
        EngineAtualizarBotao.IsEnabled = plano is { NadaAMudar: false };
        if (Vm is { } vm) EngineRollbackBotao.IsEnabled = AtualizarEngine.ListarCopias(vm.Pasta).Count > 0;
    }

    internal void OnEngineAtualizarClick(object? sender, RoutedEventArgs? e)
    {
        var (plano, problema) = PlanoDaEngineDoProjeto();
        if (plano == null || _planoEngineMostrado == null || plano.Texto() != _planoEngineMostrado)
        {
            OnEngineVerClick(sender, e);
            EnginePlanoText.Text = (problema ?? "O que muda ficou diferente do que foi mostrado: confira de novo e clique outra vez.") + "\n" + EnginePlanoText.Text;
            return;
        }
        try
        {
            AtualizacaoFeita feita = Program.ModoLite && AtualizarEngine.LiteHomePs2() is { } lite
                ? AtualizarEngine.AplicarLite(lite, plano.Projeto, ps2: true)
                : AtualizarEngine.Aplicar(plano.Referencia, plano.Projeto, ps2: true);
            EnginePlanoText.Text = feita.Plano.Texto() + "Feito. " + (feita.CopiaDeSeguranca != null
                ? $"Os arquivos trocados estão em {feita.CopiaDeSeguranca}." : "Nenhum arquivo foi trocado.") + " Compile para conferir.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            EnginePlanoText.Text = "✖ A atualização parou: " + ex.Message;
        }
        _planoEngineMostrado = null;
        EngineAtualizarBotao.IsEnabled = false;
        if (Vm is { } vm) EngineRollbackBotao.IsEnabled = AtualizarEngine.ListarCopias(vm.Pasta).Count > 0;
    }

    internal void OnEngineRollbackClick(object? sender, RoutedEventArgs? e)
    {
        if (Vm is not { } vm) return;
        try
        {
            RestauracaoFeita rest = AtualizarEngine.RestaurarCopia(vm.Pasta);
            EnginePlanoText.Text = $"↩ Cópia '{rest.CopiaRestaurada}' restaurada ({rest.Restaurados} restaurado(s), {rest.RemovidosNovos} arquivo(s) novo(s) removido(s)). Compile para conferir.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
        {
            EnginePlanoText.Text = "✖ Não foi possível restaurar: " + ex.Message;
        }
        _planoEngineMostrado = null;
        EngineAtualizarBotao.IsEnabled = false;
        EngineRollbackBotao.IsEnabled = AtualizarEngine.ListarCopias(vm.Pasta).Count > 0;
    }
}
