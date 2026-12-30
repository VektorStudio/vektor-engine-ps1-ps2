using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A sub-aba 🧩 Nós da 📜 Lógica da janela do PS2 (item 52c): o grafo gera o scripts/jogo.lua, conferido no Lua do PC
/// antes de gravar, e o editor de texto (📝 Texto) recebe o texto novo.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2NosJanelaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2nosjan_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2NosJanelaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    [AvaloniaFact]
    public async Task ASubAbaNosGeraOJogoLuaConferido()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoNos");
        var w = new Ps2Window(p, _f) { Width = 1500, Height = 860 };
        w.Show();
        w.FindControl<TabItem>("AbaLogica")!.IsSelected = true;
        w.FindControl<TabItem>("AbaScriptNos")!.IsSelected = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        NosPanel panel = w.GetLogicalDescendants().OfType<NosPanel>().Distinct().Single();
        var vm = (NosViewModel)panel.DataContext!;
        Assert.Equal(AlvoGrafo.Ps2Lua, vm.Alvo);
        Assert.Contains(vm.Tipos, t => t.Id == "a_cada_n");
        Assert.DoesNotContain(vm.Tipos, t => t.Id == "quando_sinal"); // nada do PS1 na janela do PS2

        vm.TipoEscolhido = vm.Tipos.Single(t => t.Id == "ao_iniciar");
        vm.Adicionar();
        vm.TipoEscolhido = vm.Tipos.Single(t => t.Id == "texto");
        vm.Adicionar();
        vm.Campos.Single(c => c.Chave == "texto").Valor = "Feito por nós";
        Assert.Contains("function iniciar()\n  ps2.texto(1, 24, 40, \"Feito por nós\")\nend\n", vm.Texto, StringComparison.Ordinal);
        await vm.Gerar();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(vm.Status.StartsWith('✔'), vm.Status);
        string lua = File.ReadAllText(Path.Combine(p, "scripts", "jogo.lua"));
        Assert.Contains("ps2.texto(1, 24, 40, \"Feito por nós\")", lua, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(p, "scripts", "jogo.nos.json")));
        Assert.Equal(lua, w.Vm!.Script);
        Assert.Equal(lua, w.GetLogicalDescendants().OfType<TextBox>().Distinct().Single(x => x.Name == "ScriptBox").Text);

        // um script que o validador recusa não é gravado (a linha 9 do HUD não existe)
        vm.SelecionadoId = vm.Grafo.Nos.Single(n => n.Tipo == "texto").Id;
        vm.Grafo.Nos.Single(n => n.Tipo == "texto").Valores["linha"] = "9";
        vm.Atualizar();
        await vm.Gerar();
        Assert.True(vm.Status.StartsWith('✖'), vm.Status);
        Assert.Equal(lua, File.ReadAllText(Path.Combine(p, "scripts", "jogo.lua")));
        w.Close();
    }

    [AvaloniaFact]
    public async Task OBotaoLerTrazOJogoLuaParaOsNos()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoNosLer");
        var w = new Ps2Window(p, _f) { Width = 1500, Height = 860 };
        w.Show();
        w.FindControl<TabItem>("AbaLogica")!.IsSelected = true;
        w.FindControl<TabItem>("AbaScriptNos")!.IsSelected = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        NosPanel panel = w.GetLogicalDescendants().OfType<NosPanel>().Distinct().Single();
        Control Named(string n) => panel.GetLogicalDescendants().OfType<Control>().Distinct().Single(x => x.Name == n);
        var vm = (NosViewModel)panel.DataContext!;

        // um jogo.lua escrito à mão (o do MeuJogoPS2) no editor de texto e nenhum grafo: o botão aparece e monta o grafo
        string original = File.ReadAllText(Path.Combine(Raiz.Repo(), "projects_ps2", "MeuJogoPS2", "scripts", "jogo.lua")).Replace("\r\n", "\n", StringComparison.Ordinal);
        w.Vm!.Script = original;
        vm.Atualizar();
        Assert.True(vm.PodeLer);
        ((Button)Named("NosLerTexto")).Command!.Execute(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(vm.Status.StartsWith('✔'), vm.Status);
        Assert.Contains(vm.Grafo.Nos, n => n.Tipo == "ao_iniciar");
        Assert.False(vm.PodeLer);
        Assert.True(File.Exists(Path.Combine(p, "scripts", "jogo.nos.json")));

        // gerar sem "substituir": confere no Lua do PC e grava as mesmas linhas
        await vm.Gerar();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(vm.Status.StartsWith('✔'), vm.Status);
        string lua = File.ReadAllText(Path.Combine(p, "scripts", "jogo.lua"));
        static List<string> Linhas(string s) => s.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("-- Gerado pelo editor", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(Linhas(original), Linhas(lua));
        Assert.Equal(lua, w.Vm!.Script);
        w.Close();
    }
}
