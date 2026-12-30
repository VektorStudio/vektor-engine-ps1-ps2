using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DS11 (20/11/2026): o 💿 Gerar a ISO do Studio faz a ISO de entrega da regra 27, a mesma do <c>ps1cli ps2 entrega</c>
/// (Core/Ps2/Ps2Entrega): o build com ENTREGA=sim (o -DPS2_ENTREGA no compilador, sem os autotestes que travavam a VRAM
/// no SCPH-90006), a ISO com o ID do jogo em entrega/OPL/DVD e a aba Apps. Antes o botão compilava o disco com os autotestes.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2EntregaStudioTests : IDisposable
{
    private readonly string _dir = Path.Combine(Raiz.Repo(), "build", "ps2entrega_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2EntregaStudioTests() => Directory.CreateDirectory(_dir);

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
    public async Task OBotaoGerarAIsoFazAEntregaDaRegra27()
    {
        if (!_f.Pronto) return; // sem o ps2dev: o gate ps2 diz o que falta
        string p = Ps2Projeto.Criar(_f, _dir, "JogoEntrega");
        var vm = new Ps2ProjetoViewModel(p, _f);
        await vm.GerarIsoCommand.ExecuteAsync(null);
        Assert.Contains("-DPS2_ENTREGA", vm.Log, StringComparison.Ordinal);
        string dvd = Path.Combine(Ps2Entrega.RaizOpl(p), "DVD");
        string iso = Assert.Single(Directory.GetFiles(dvd, "*.iso"));
        // o nome que o OPL mostra começa pelo ID do jogo, o mesmo que ficou gravado no projeto (regra 27)
        string id = Ps2Iso.IdDoJogo(p);
        Assert.StartsWith(id + ".", Path.GetFileName(iso), StringComparison.Ordinal);
        Assert.NotNull(Ps2Iso.ConferirId(id, [], out _));
        Assert.True(Directory.Exists(Path.Combine(Ps2Entrega.RaizOpl(p), "APPS")));
        // o estado do projeto reconhece a ISO de entrega
        Assert.DoesNotContain(Ps2Prontidao.Calcular(p).Pendencias, x => x.Texto.Contains("ISO", StringComparison.Ordinal));
    }
}
