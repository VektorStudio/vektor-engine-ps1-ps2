using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// As opções da janela do PS2 (08/11/2026, reescritas na DT-452): as combinações que o build recusa aparecem na hora
/// (as mesmas regras do <see cref="Ps2Opcoes"/>, que o build usa), o que é da máquina fica no studio_local.json e a música
/// do lobby "(a do jogo)" grava vazio.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2OpcoesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2opcoes_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2OpcoesTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Theory]
    [InlineData("ps2gl", "16", "ee", "ee", 0, "16 bits")]
    [InlineData("ee", "32", "vu1", "ee", 0, "recorte")]
    [InlineData("ee", "32", "ee", "vu1", 0, "skinNaBorda")]
    [InlineData("ee", "32", "ee", "vu1recorte", 0, "skinNaBorda")]
    [InlineData("vu1", "32", "ee", "ee", 512, "mínimo")]
    public void CombinacaoRecusadaTemUmErro(string desenho, string tela, string recorte, string skin, int pacote, string trecho)
    {
        string erro = Assert.Single(Ps2Opcoes.Erros(desenho, tela, recorte, skin, pacote));
        Assert.Contains(trecho, erro, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("vu1", "32", "vu1", "vu1recorte", 0)]
    [InlineData("vu1", "16", "ee", "vu1", 1024)]
    [InlineData("ee", "16", "ee", "ee", 0)]
    [InlineData("ps2gl", "32", "ee", "ee", 4096)]
    public void CombinacaoAceitaNaoTemErro(string desenho, string tela, string recorte, string skin, int pacote) =>
        Assert.Empty(Ps2Opcoes.Erros(desenho, tela, recorte, skin, pacote));

    [Fact]
    public void Ps2glAvisaOModoDeVideoEODisco()
    {
        Assert.Empty(Ps2Opcoes.Avisos("vu1", "480p", lembrarDisco: true));
        Assert.Equal([Ps2Opcoes.Ps2glForaDoDisco], Ps2Opcoes.Avisos("ps2gl", "480i", lembrarDisco: true));
        Assert.Single(Ps2Opcoes.Avisos("ps2gl", "480p", lembrarDisco: false));
    }

    [Fact]
    public void BuildRecusaComOMesmoTextoQueAJanelaMostra()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoOpcoes");
        Ps2ProjetoInfo info = Ps2Projeto.Info(p)!;
        info.Desenho = "ee";
        info.Recorte = "vu1";
        Ps2Projeto.Salvar(p, info);
        Ps2Build b = Ps2Projeto.Compilar(_f, p);
        Assert.False(b.Ok);
        Assert.Contains(Assert.Single(Ps2Opcoes.Erros("ee", "32", "vu1", "ee", 0)), b.Problemas);
    }

    [Fact]
    public void JanelaMostraOAvisoAssimQueAEscolhaMuda()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoAviso");
        var vm = new Ps2ProjetoViewModel(p, _f);
        Assert.Equal("", vm.AvisoOpcoes);
        vm.DesenhoIndex = Array.IndexOf(Ps2Projeto.Desenhos, "ps2gl");
        vm.TelaIndex = 1;
        Assert.StartsWith(Ps2Opcoes.Erros("ps2gl", "16", "ee", "ee", 0)[0], vm.AvisoOpcoes, StringComparison.Ordinal);
        Assert.Contains(Ps2Opcoes.Ps2glForaDoDisco, vm.AvisoOpcoes, StringComparison.Ordinal);
        Assert.StartsWith("⚠", vm.Status, StringComparison.Ordinal);
        vm.DesenhoIndex = Array.IndexOf(Ps2Projeto.Desenhos, "vu1");
        Assert.Equal("", vm.AvisoOpcoes);
        vm.Dispose();
    }

    [Fact]
    public void StudioLocalGuardaOsCamposSoltosEToleraArquivoQuebrado()
    {
        Assert.Null(Ps2StudioLocal.Ler(_dir).ConsoleIp);
        Assert.True(Ps2StudioLocal.Gravar(_dir, consoleIp: "192.168.0.10"));
        Assert.True(Ps2StudioLocal.Gravar(_dir, porta: 9000, upnp: true));
        Ps2StudioLocal l = Ps2StudioLocal.Ler(_dir);
        Assert.Equal(("192.168.0.10", (string?)null, 9000m, true), (l.ConsoleIp, l.CelularIp, l.Porta, l.Upnp));
        File.WriteAllText(Path.Combine(_dir, Ps2StudioLocal.Arquivo), "{ \"consoleIp\": 5, quebrado");
        Assert.Null(Ps2StudioLocal.Ler(_dir).ConsoleIp);
    }

    [Fact]
    public void IpDoConsoleVoltaAoAbrirDeNovo()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoIp");
        var vm = new Ps2ProjetoViewModel(p, _f) { ConsoleIp = "10.1.2.3" };
        vm.Dispose();
        var vm2 = new Ps2ProjetoViewModel(p, _f);
        Assert.Equal("10.1.2.3", vm2.ConsoleIp);
        Assert.DoesNotContain("10.1.2.3", File.ReadAllText(Path.Combine(p, Ps2ProjetoInfo.FileName)), StringComparison.Ordinal);
        vm2.Dispose();
    }

    [Fact]
    public void MusicaDoLobbyDoJogoGravaVazio()
    {
        Assert.Equal("", Ps2ProjetoViewModel.LobbyNoArquivo(Ps2ProjetoViewModel.MusicaLobbyPadrao));
        Assert.Equal("", Ps2ProjetoViewModel.LobbyNoArquivo("  "));
        Assert.Equal("espera", Ps2ProjetoViewModel.LobbyNoArquivo(" espera "));
        Assert.Equal(Ps2ProjetoViewModel.MusicaLobbyPadrao, Ps2ProjetoViewModel.LobbyNaTela(null));
        Assert.Equal("espera", Ps2ProjetoViewModel.LobbyNaTela("espera"));
    }
}
