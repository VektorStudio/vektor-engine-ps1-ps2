using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using EngineTests.Comum;
using Ps1Engine.Core.Producao.Editor;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// PA2: a linha do tempo do personagem do PS2 (a aba 🎞 Animação). Um clipe feito à mão (2 chaves no braço, I e Alt+I
/// pelas teclas) é gravado no .glb; o leitor do jogo (<see cref="Ps2Personagem.Ler"/>) toca igual à prévia, vértice por
/// vértice, e o quadro do meio fica no meio do giro (o slerp entre as chaves).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2LinhaDoTempoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2linha_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2LinhaDoTempoTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [Fact]
    public void KeysInterpolateBySlerpAndUnkeyedBonesStayAtRest()
    {
        string glb = Path.Combine(_dir, "heroi.glb");
        File.WriteAllBytes(glb, ConstrucaoConsole.Ps2(EditorDemo.Heroi()).Glb.Glb);
        LinhaDoTempoPs2 l = LinhaDoTempoPs2.Abrir(glb);
        int c = l.NovoClipe("aceno", 31);
        int b = l.No("BraçoE");
        Assert.True(b >= 0, string.Join(", ", l.Esqueleto.Nomes));
        l.PorChave(c, b, 0, l.DeGraus(b, Vector3.Zero), l.Esqueleto.T[b]);
        l.PorChave(c, b, 30, l.DeGraus(b, new Vector3(0, 0, 60)), l.Esqueleto.T[b]);
        Vector3 meio = l.GrausDe(b, l.Clipes[c].Amostra(l.Esqueleto, b, 15).R);
        Assert.Equal(30, meio.Z, 0.5f);
        Assert.Equal(new Vector3(0, 0, 45), l.GrausDe(b, l.DeGraus(b, new Vector3(0, 0, 45))), new Comparador(0.01f));
        int outro = l.No("CoxaD");
        Assert.Equal(l.Esqueleto.R[outro], l.Clipes[c].Amostra(l.Esqueleto, outro, 15).R);
        Assert.True(l.TirarChave(c, b, 30));
        Assert.False(l.TirarChave(c, b, 30));
    }

    [AvaloniaFact]
    public void AHandMadeClipPlaysInTheGameLikeThePreview()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoLinha");
        string pasta = Path.Combine(p, Ps2Personagem.PastaPersonagem);
        Directory.CreateDirectory(pasta);
        string glb = Path.Combine(pasta, "heroi.glb");
        File.WriteAllBytes(glb, ConstrucaoConsole.Ps2(EditorDemo.Heroi()).Glb.Glb);

        var w = new Ps1Engine.Studio.Views.Ps2Window(p, _f) { Width = 1400, Height = 900 };
        w.Show();
        w.FindControl<TabItem>("AbaModelos")!.IsSelected = true;
        w.FindControl<TabItem>("AbaAnimacao")!.IsSelected = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Ps2AnimacaoPanel painel = w.GetLogicalDescendants().OfType<Ps2AnimacaoPanel>().Distinct().Single();
        var vm = (Ps2AnimacaoViewModel)painel.DataContext!;
        vm.AtualizarCommand.Execute(null);
        Assert.Contains("assets/personagem/heroi.glb", vm.Personagens);
        vm.PersonagemIndex = vm.Personagens.IndexOf("assets/personagem/heroi.glb");
        vm.AbrirCommand.Execute(null);
        Assert.StartsWith("Aberto: heroi.glb", vm.Status, StringComparison.Ordinal);

        // o clipe à mão: o braço do repouso no quadro 0 a 80° no 20 (I pelas teclas); uma chave posta e tirada (Alt+I)
        vm.NomeNovo = "aceno";
        vm.QuadrosNovo = 21;
        vm.NovoClipeCommand.Execute(null);
        vm.OssoIndex = vm.Ossos.IndexOf("BraçoE");
        vm.Quadro = 0;
        Assert.True(painel.Tecla(Key.I, KeyModifiers.None));
        vm.Quadro = 20;
        vm.GiroZ = 80;
        Assert.True(painel.Tecla(Key.I, KeyModifiers.None));
        vm.Quadro = 10;
        vm.GiroX = 15;
        Assert.True(painel.Tecla(Key.I, KeyModifiers.None));
        Assert.True(painel.Tecla(Key.I, KeyModifiers.Alt));
        Assert.Equal("chaves: 0, 20", vm.Chaves);
        Assert.Equal(40, vm.GiroZ, 1);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame();
        Assert.Single(painel.Vista.Scene.Objects);

        // a prévia do quadro 10 e o jogo depois de gravar: os mesmos vértices
        LinhaDoTempoPs2 l = vm.Linha!;
        var (dp, cp) = l.Previa(l.Clipes[vm.ClipeIndex]);
        vm.SalvarCommand.Execute(null);
        Assert.StartsWith("✔ \"aceno\"", vm.Status, StringComparison.Ordinal);
        Assert.True(File.Exists(glb + ".antes_animacao"));
        Ps2PersonagemDados jogo = Ps2Personagem.Ler(glb, [])!;
        int cj = jogo.Clipes.FindIndex(x => x.Nome == "aceno");
        Assert.True(cj >= 0);
        Assert.Equal(21, jogo.Clipes[cj].Quadros.Count);
        float maior = 0, mexeu = 0;
        for (int v = 0; v < jogo.Pos.Count; v++)
        {
            maior = MathF.Max(maior, Vector3.Distance(Ps2Personagem.PosicaoNoJogo(jogo, cj, 10, v), Ps2Personagem.PosicaoNoJogo(dp, cp, 10, v)));
            mexeu = MathF.Max(mexeu, Vector3.Distance(Ps2Personagem.PosicaoNoJogo(jogo, cj, 10, v), Ps2Personagem.PosicaoNoJogo(jogo, cj, 0, v)));
        }
        Assert.True(maior < 1e-4f, $"a prévia e o jogo diferem {maior} m");
        Assert.True(mexeu > 0.05f, $"o braço mexeu só {mexeu} m no quadro 10");
        w.Close();
    }

    private sealed class Comparador(float tol) : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 a, Vector3 b) => Vector3.Distance(a, b) <= tol;

        public int GetHashCode(Vector3 v) => 0;
    }
}
