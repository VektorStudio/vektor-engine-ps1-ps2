using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// GP6 e GP10 (20/11/2026) na tela do 🏔 Terreno: o clique na vista de cima vira o ponto da estrada em metros (a linha
/// de cima é −Z); o Shift+clique vira um lugar plano na altura do chão; as marcas voltam do texto; tirar o último ponto e
/// apagar; e a caixa "Pintar o chão também" põe as cores na receita, que o gerador usa para gravar a cor.png.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2TerrenoStudioTests : IDisposable
{
    private readonly string _dir = Path.Combine(Raiz.Repo(), "build", "ps2terstudio_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2TerrenoStudioTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); }
        catch (IOException) { /* pasta temporária */ }
    }

    [Fact]
    public async Task OCliqueDesenhaAEstradaEOPlanoEACorVaiParaAReceita()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoTerreno");
        var vm = new Ps2ProjetoViewModel(p, _f);
        float tam = Ps2Projeto.Info(p) is { TerrenoTamanho: > 0 } pi ? pi.TerrenoTamanho : 64f;
        vm.TerEstrada = "";
        vm.TerPlanos = "";

        // o centro da vista é (0, 0); o canto de cima à esquerda é (−tam/2, −tam/2)
        Assert.Equal((0f, 0f), vm.TerrenoClique(0.5, 0.5, false));
        Assert.Equal((-tam / 2, -tam / 2), vm.TerrenoClique(0, 0, false));
        vm.TerrenoClique(0.75, 0.5, false);
        Assert.Equal(3, Ps2TerrenoTexto.Estrada(vm.TerEstrada).Count);
        var (estrada, planos) = vm.TerrenoMarcas();
        Assert.Equal(3, estrada.Count);
        Assert.Equal(0.75, estrada[2].U, 3);
        Assert.Empty(planos);

        vm.TerTirarPontoCommand.Execute(null);
        Assert.Equal(2, Ps2TerrenoTexto.Estrada(vm.TerEstrada).Count);

        // o Shift+clique: o lugar plano de 2,5 m (sem terreno ainda, na altura 0)
        vm.TerrenoClique(0.25, 0.25, true);
        Ps2TerrenoPlano plano = Assert.Single(Ps2TerrenoTexto.Planos(vm.TerPlanos));
        Assert.Equal(new Ps2TerrenoPlano(-tam / 4, -tam / 4, 2.5f, 0f), plano);
        Assert.Single(vm.TerrenoMarcas().Planos);

        // GP6: a cor junto; a receita guarda as cores e a cor.png sai
        vm.TerCor = true;
        await vm.GerarTerrenoCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(p, "assets", Ps2Terreno.Pasta, Ps2Terreno.ArquivoCor)), vm.Status);
        Assert.NotNull(Ps2TerrenoGerador.LerReceita(p)!.Cores);
        // com o terreno, o plano novo vem na altura do chão ali
        vm.TerrenoClique(0.5, 0.5, true);
        Ps2TerrenoPlano segundo = Ps2TerrenoTexto.Planos(vm.TerPlanos)[1];
        Ps2TerrenoDados d = Ps2Terreno.Ler(p, [])!;
        Assert.Equal(Ps2Terreno.Altura(d, 0, 0), segundo.Altura, 2);

        vm.TerLimparEstradaCommand.Execute(null);
        Assert.Equal("", vm.TerEstrada);
    }
}
