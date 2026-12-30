using Ps1Engine.Core.Input;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O view model da aba 🎮 Controles sem a janela (DT-82, R7 da fila do megaprompt, 10/11): o mapa de botões, a
/// conferência de conflitos, a zona morta, o analógico, o ▶ de cada ação e a gravação do controls.json.
/// </summary>
[Collection("Studio")]
public sealed class ControlesViewModelTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "controles_vm_" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _log = [];
    private PadSnapshot _pad = new(PadButton.None);

    public ControlesViewModelTests() => Directory.CreateDirectory(_pasta);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_pasta, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private ControlesViewModel Novo() => new(() => _pad, _log.Add);

    [Fact]
    public void ComecaNoPadraoSemConflitos()
    {
        ControlesViewModel vm = Novo();
        Assert.Equal(GameControls.Actions.Length, vm.Acoes.Count);
        Assert.Equal(GameControls.Buttons.Length + 1, vm.Botoes.Count);
        Assert.Equal(ControlesViewModel.SemBotao, vm.Botoes[0]);
        Assert.StartsWith("✔", vm.Problemas, StringComparison.Ordinal);
        Assert.Contains("Apertados: nada", vm.PadInfo, StringComparison.Ordinal);
        // cada linha mostra os botões do padrão
        ControlsFile padrao = ControlsFile.Defaults();
        for (int i = 0; i < vm.Acoes.Count; i++)
        {
            List<string> b = padrao.Bindings.GetValueOrDefault(GameControls.Actions[i].Id) ?? [];
            string esperado = b.Count == 0 ? ControlesViewModel.SemBotao : GameControls.Buttons.First(x => x.Id == b[0]).Label;
            Assert.Equal(esperado, vm.Botoes[vm.Acoes[i].Primeiro]);
        }
    }

    [Fact]
    public void ConflitoNaoGravaETrocaResolve()
    {
        ControlesViewModel vm = Novo();
        int atualizados = 0;
        vm.Atualizado += (_, _) => atualizados++;
        // correr no R2, que é o mirar: conflito, e a gravação recusa
        vm.TrocarBotoes("CORRER", "R2", null);
        Assert.True(atualizados > 0);
        Assert.StartsWith("✖", vm.Problemas, StringComparison.Ordinal);
        Assert.Equal(GameControls.ActionIndex("CORRER"), vm.AcaoSelecionada);
        Assert.Equal(PadButton.R2, vm.Destaque);
        Assert.False(vm.Gravar(_pasta));
        Assert.False(File.Exists(Path.Combine(_pasta, "controls.json")));
        Assert.Contains(_log, l => l.StartsWith("✖ Controles:", StringComparison.Ordinal));
        // pular no círculo e correr no triângulo: sem conflito, grava
        vm.TrocarBotoes("PULAR", "CIRCULO", null);
        vm.TrocarBotoes("CORRER", "TRIANGULO", null);
        Assert.StartsWith("✔", vm.Problemas, StringComparison.Ordinal);
        Assert.True(vm.Gravar(_pasta));
        ControlsFile gravado = ControlsFile.LoadOrDefaults(_pasta);
        Assert.Equal(["TRIANGULO"], gravado.Bindings["CORRER"]);
        Assert.Equal(["CIRCULO"], gravado.Bindings["PULAR"]);
        // a mudança pela linha (o combo da tela) também vai para o mapa
        ControleAcaoLinha pular = vm.Acoes[GameControls.ActionIndex("PULAR")];
        pular.Segundo = vm.Botoes.ToList().IndexOf(GameControls.Buttons.First(b => b.Id == "L1").Label);
        Assert.Equal(["CIRCULO", "L1"], vm.Controles.Bindings["PULAR"]);
    }

    [Fact]
    public void ZonaMortaForaDaFaixaVolta()
    {
        ControlesViewModel vm = Novo();
        string antes = vm.ZonaMorta;
        vm.ZonaMorta = "90";
        Assert.False(vm.AplicarZonaMorta());
        Assert.Equal(antes, vm.ZonaMorta);
        vm.ZonaMorta = "abc";
        Assert.False(vm.AplicarZonaMorta());
        vm.ZonaMorta = "20";
        Assert.True(vm.AplicarZonaMorta());
        Assert.Equal(20, vm.Controles.Analog.DeadzonePercent);
    }

    [Fact]
    public void AnalogicoEEixosVaoParaOMapa()
    {
        ControlesViewModel vm = Novo();
        // inclinado para a frente com ANALOG ligado: anda; desligado no projeto: o jogo ignora
        _pad = new PadSnapshot(PadButton.None, true, 128, 0, 128, 128);
        vm.Atualizar();
        Assert.True(vm.Resolvido.Forward > 0);
        vm.Analogico = false;
        Assert.False(vm.Controles.Analog.Enabled);
        Assert.Equal(0, vm.Resolvido.Forward);
        Assert.Contains("o analógico está desligado no projeto", vm.PadInfo, StringComparison.Ordinal);
        vm.EixoRX = 1; // girar (o padrão é andar de lado)
        Assert.Equal(AxisFunction.Girar, vm.Controles.Analog.RightX);
        vm.CorrerNaBorda = !vm.CorrerNaBorda;
        Assert.Equal(vm.CorrerNaBorda, vm.Controles.Analog.RunAtEdge);
        vm.AtirarSoMirando = !vm.AtirarSoMirando;
        Assert.Equal(vm.AtirarSoMirando, vm.Controles.FireNeedsAim);
        // o Padrão volta tudo, sem gravar
        vm.PadraoCommand.Execute(null);
        Assert.True(vm.Analogico);
        Assert.Equal(ControlsFile.Defaults().Analog.RightX, vm.Controles.Analog.RightX);
        Assert.False(File.Exists(Path.Combine(_pasta, "controls.json")));
    }

    [Fact]
    public void MostrarApertaOQueAAcaoPrecisa()
    {
        ControlesViewModel vm = Novo();
        int pedido = -1;
        vm.MostrarPedido += (_, i) => pedido = i;
        int correr = GameControls.ActionIndex("CORRER");
        // correr precisa de andar para a frente
        Assert.Equal(vm.Controles.Mask("CORRER") | vm.Controles.Mask("FRENTE"), vm.BotoesParaMostrar(correr));
        Assert.Equal(correr, vm.AcaoSelecionada);
        // atirar só mirando: o ▶ aperta o mirar junto
        vm.AtirarSoMirando = true;
        Assert.Equal(vm.Controles.Mask("ATIRAR") | vm.Controles.Mask("MIRAR"), vm.BotoesParaMostrar(GameControls.ActionIndex("ATIRAR")));
        // o ▶ da linha pede à janela
        vm.Acoes[correr].MostrarCommand.Execute(null);
        Assert.Equal(correr, pedido);
        // clicar num botão do controle escolhe a ação dele
        vm.BotaoClicado(PadButton.R2);
        Assert.Equal(GameControls.ActionIndex("MIRAR"), vm.AcaoSelecionada);
    }
}
