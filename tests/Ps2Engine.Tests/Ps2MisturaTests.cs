using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O correr e os lados da mistura de animações do jogador de PS2 (DT-193, item 52d): o campo dos clipes da mistura na
/// aba 🧱 Modelos 3D (gravado no ps2projeto.json e levado para o personagem_ia.c, também no build do disco), a escolha
/// conferida contra os clipes do personagem e as funções do Lua (ps2.velocidade e ps2.mirar) na engine e no guia. As
/// contas no console (o correr puro a 6 m/s, meio a meio a 4,5, o lado puro com a mira) são do autoteste MISTURATEST.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2MisturaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2mistura_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2MisturaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string Glb => Path.Combine(_f.Modelos, "modelo3d", "teste", "personagem_teste.glb");

    private static string Engine(params string[] partes) => Path.Combine([Raiz.Repo(), "engines", "ps2", "modelo3d", "src", .. partes]);

    [Fact]
    public void OsClipesDaMisturaVaoDaTelaParaOProjetoEParaOJogo()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoMistura");
        var vm = new Ps2ProjetoViewModel(p, _f);
        // o boneco da engine: só as duas escolhas fixas
        Assert.Equal([Ps2ProjetoViewModel.MisturaPeloNome, Ps2ProjetoViewModel.MisturaNenhum], vm.ClipesMistura);
        Assert.StartsWith("✔", vm.Importar(Glb, DestinoModelo.Jogador), StringComparison.Ordinal);
        var prob = new List<string>();
        List<string> clipes = Ps2Personagem.Ler(Glb, prob)!.Clipes.Select(c => c.Nome).ToList();
        Assert.Equal([Ps2ProjetoViewModel.MisturaPeloNome, Ps2ProjetoViewModel.MisturaNenhum, .. clipes], vm.ClipesMistura);
        // nada escolhido: o projeto grava sem o "mistura" (o json dos jogos de antes não muda)
        vm.Salvar();
        Assert.Null(Ps2Projeto.Info(p)!.Mistura);
        Assert.DoesNotContain("mistura", File.ReadAllText(Path.Combine(p, Ps2ProjetoInfo.FileName)), StringComparison.Ordinal);
        // o correr = o último clipe, o lado esquerdo = nenhum, o direito pelo nome
        string escolhido = clipes[^1];
        vm.MisturaCorrerIndex = vm.ClipesMistura.IndexOf(escolhido);
        vm.MisturaEsquerdoIndex = 1;
        vm.MisturaDireitoIndex = 0;
        Assert.Contains($"correr \"{escolhido}\"", vm.MisturaInfo, StringComparison.Ordinal);
        Assert.Contains("lado esquerdo nenhum", vm.MisturaInfo, StringComparison.Ordinal);
        vm.Salvar();
        Ps2MisturaClipes m = Ps2Projeto.Info(p)!.Mistura!;
        Assert.Equal((escolhido, "-", ""), (m.Correr, m.LadoEsquerdo, m.LadoDireito));
        // de volta na tela
        var vm2 = new Ps2ProjetoViewModel(p, _f);
        Assert.Equal((vm.MisturaCorrerIndex, 1, 0), (vm2.MisturaCorrerIndex, vm2.MisturaEsquerdoIndex, vm2.MisturaDireitoIndex));
        // o personagem_ia.c leva os nomes, no build do ELF e no do disco (o personagem vai no pacote, os nomes no ELF)
        string linha = $"const char g_PersIaMistura[3][32] = {{ \"{escolhido}\", \"-\", \"\" }};";
        foreach (bool disco in new[] { false, true })
        {
            prob.Clear();
            Ps2Personagem.Gerar(p, prob, disco);
            Assert.Empty(prob);
            Assert.Contains(linha, File.ReadAllText(Path.Combine(p, "src", "personagem_ia.c")), StringComparison.Ordinal);
        }
        // o personagem_ia.h da engine declara (fraco: o personagem_ia.c de um Studio antigo não tem)
        Assert.Contains("extern const char g_PersIaMistura[3][32] __attribute__((weak));", File.ReadAllText(Engine("personagem_ia.h")), StringComparison.Ordinal);
        // um nome que o personagem não tem: o aviso e "pelo nome"
        Ps2Projeto.Salvar(p, new Ps2ProjetoInfo { Mistura = new Ps2MisturaClipes { Correr = "corrida que nao existe" } });
        prob.Clear();
        Ps2Personagem.Gerar(p, prob);
        Assert.Contains(prob, x => x.Contains("corrida que nao existe", StringComparison.Ordinal) && x.Contains("correr", StringComparison.Ordinal));
        Assert.Contains("const char g_PersIaMistura[3][32] = { \"\", \"\", \"\" };", File.ReadAllText(Path.Combine(p, "src", "personagem_ia.c")), StringComparison.Ordinal);
    }

    [Fact]
    public void AEscolhaEOPeloNomeSaoAMesmaRegraDoPersonagemC()
    {
        List<string> clipes = ["Idle", "Walk", "Run Fast", "Strafe Left", "Strafe Right", "Correr Devagar"];
        // pelo nome: as mesmas chaves e a mesma ordem do personagem.c (o "correr" antes do "run")
        Assert.Equal([5, 3, 4], Ps2Personagem.ClipesDaMistura(clipes, ["", "", ""]).ToList());
        // escolhidos (sem diferença de maiúsculas) e "-" = nenhum
        Assert.Equal([2, -1, 3], Ps2Personagem.ClipesDaMistura(clipes, ["run fast", "-", "Strafe Left"]).ToList());
        // o nome no C: sem aspas nem barras e até 31 bytes (o pacote do disco)
        Assert.Equal("ab", Ps2Personagem.NomeNoC("a\"b\\"));
        Assert.Equal(31, System.Text.Encoding.UTF8.GetByteCount(Ps2Personagem.NomeNoC(new string('ç', 40))) + 1);
        var prob = new List<string>();
        Assert.Equal(["Run Fast", "-", ""], Ps2Personagem.NomesDaMistura(new Ps2MisturaClipes { Correr = "Run Fast", LadoEsquerdo = "-" }, clipes, prob).ToList());
        Assert.Empty(prob);
        Assert.Equal(["", "", ""], Ps2Personagem.NomesDaMistura(null, clipes, prob).ToList());
    }

    [Fact]
    public void AVelocidadeEAMiraEstaoNoLuaNaEngineENoGuia()
    {
        string script = File.ReadAllText(Engine("script.c"));
        Assert.Contains("{ \"velocidade\", L_velocidade }", script, StringComparison.Ordinal);
        Assert.Contains("{ \"mirar\", L_mirar }", script, StringComparison.Ordinal);
        // a velocidade do jogador sai do JOG_VELOCIDADE fixo: o passo e o alcance da octree usam a do jogo, até o correr
        string jog = File.ReadAllText(Engine("jogador.h")), jc = File.ReadAllText(Engine("jogador.c"));
        Assert.Contains("#define JOG_CORRER (2.0f * JOG_VELOCIDADE)", jog, StringComparison.Ordinal);
        Assert.Contains("float passo = g_JogadorVelocidade * JOG_DT;", jc, StringComparison.Ordinal);
        Assert.Contains("g_JogadorVelocidade * JOG_DT", File.ReadAllText(Engine("octree.c")), StringComparison.Ordinal);
        // a mira no corpo e o autoteste que confere o correr e os lados
        string pc = File.ReadAllText(Engine("personagem.c"));
        Assert.Contains("float y = p->mira ? p->mira_yaw : atan2f(dx, dz)", pc, StringComparison.Ordinal);
        Assert.Contains("correr (%d erros)", pc, StringComparison.Ordinal);
        Assert.Contains("mira (%d erros)", pc, StringComparison.Ordinal);
        // o guia do Lua (o gate auditoria exige toda ps2.* nele)
        string guia = File.ReadAllText(Path.Combine(Raiz.Repo(), "docs", "ps2", "COMO_CRIAR_JOGOS_PS2.md"));
        Assert.Contains("ps2.velocidade", guia, StringComparison.Ordinal);
        Assert.Contains("ps2.mirar", guia, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void AAbaModelosTemOsTresCamposDaMistura()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoMisturaAba");
        var w = new Ps2Window(p, _f) { Width = 1280, Height = 800 };
        w.Show();
        w.FindControl<TabControl>("Abas")!.SelectedItem = w.FindControl<TabItem>("AbaModelos");
        var painel = w.FindControl<Ps2ModelosPanel>("ModelosPanel")!;
        foreach (string nome in new[] { "MisturaCorrerCombo", "MisturaEsquerdoCombo", "MisturaDireitoCombo" })
        {
            ComboBox c = painel.FindControl<ComboBox>(nome)!;
            Assert.NotNull(c);
            Assert.Equal(2, c.ItemCount); // o boneco: pelo nome e nenhum
            Assert.Equal(0, c.SelectedIndex);
        }
        Assert.NotNull(painel.FindControl<TextBlock>("MisturaInfoText"));
        w.Close();
    }
}
