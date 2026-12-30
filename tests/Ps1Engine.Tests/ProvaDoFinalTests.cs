using Ps1Engine.Core.Scripting;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// H8: a prova de que o jogo pode ser terminado. Um mundo de 3 salas (1 → 2 → 3, a 3 é a do final) com a porta da 2
/// para a 3 trancada pelo item 2: o item vem de um script; num roteiro bom ele sempre chega à mão, no ruim o script gasta
/// o item antes da porta e o jogo fica sem saída (o beco tem de aparecer com o caminho).
/// </summary>
public sealed class ProvaDoFinalTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "prova_" + Guid.NewGuid().ToString("N"));

    public ProvaDoFinalTests()
    {
        Directory.CreateDirectory(_dir);
        var w = new WorldFile();
        for (uint i = 1; i <= 3; i++) w.Rooms.Add(new WorldRoomDef { Id = i, Name = $"Sala {i}" });
        w.Rooms[1].Interactions.Add(new WorldInteractionDef { Kind = InteractionKind.Mensagem, Lines = ["UM COFRE", "", ""] });
        w.Rooms[1].Interactions.Add(new WorldInteractionDef { Kind = InteractionKind.Mensagem, Lines = ["UMA FORNALHA", "", ""] });
        w.Portals.Add(new WorldPortalDef { From = 1, To = 2 });
        w.Portals.Add(new WorldPortalDef { From = 2, To = 1 });
        w.Portals.Add(new WorldPortalDef { From = 2, To = 3, RequiresItem = 2 });
        w.Save(WorldFile.PathIn(_dir));
        new GameFlowDef { StartRoom = 1, EndingRoom = 3 }.Save(_dir);
    }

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

    private ProvaResultado Prova(string script)
    {
        File.WriteAllText(Path.Combine(_dir, ScriptCompiler.FileName), script);
        return ProvaDoFinal.Analisar(_dir);
    }

    [Fact]
    public void RoteiroBomTerminaDeQualquerPonto()
    {
        ProvaResultado r = Prova("quando interagir 2 1\n  dar_item 2\n  mensagem \"A CHAVE\"\n");
        Assert.True(r.Ok, string.Join("\n", ProvaDoFinal.Linhas(r)));
        Assert.Contains("o final do roteiro (a área do final)", r.Finais);
        Assert.Equal(["porta da sala 1 para a 2", "examinar \"UM COFRE\" na sala 2", "porta da sala 2 para a 3 (com o item 2)"], r.Caminho);
    }

    [Fact]
    public void PeleEQueimarNaoParamOEvento()
    {
        // 11/11 (H1): a prova não conhecia o "pele" e o "queimar_inimigos" (29/10) e parava o evento antes do dar_item:
        // o Hollow Creek (o galão na caldeira) aparecia sem final
        ProvaResultado r = Prova("quando interagir 2 1\n  pele \"Otis\" \"sem_mascara\"\n  queimar_inimigos 4\n  dar_item 2\n");
        Assert.True(r.Ok, string.Join("\n", ProvaDoFinal.Linhas(r)));
    }

    [Fact]
    public void ItemGastoAntesDaPortaViraBecoSemSaida()
    {
        // o cofre dá a chave uma vez só (flag 1); a fornalha queima a chave: depois disso não há como sair
        ProvaResultado r = Prova(
            "quando interagir 2 1\n  se_flag 1\n    parar\n  fim\n  ligar_flag 1\n  dar_item 2\n" +
            "quando interagir 2 2\n  tirar_item 2\n");
        Assert.True(r.Termina);
        Assert.False(r.Ok);
        string beco = Assert.Single(r.Becos);
        Assert.StartsWith("\"examinar \"UMA FORNALHA\" na sala 2\" deixa o jogo sem saída", beco, StringComparison.Ordinal);
        Assert.Contains("sala 2, itens []", beco, StringComparison.Ordinal);
    }

    [Fact]
    public void SemOItemNenhumFinal()
    {
        ProvaResultado r = Prova("quando interagir 2 1\n  mensagem \"VAZIO\"\n");
        Assert.False(r.Termina);
        Assert.Contains(ProvaDoFinal.Linhas(r), l => l.Contains("NENHUM final", StringComparison.Ordinal));
    }

    /// <summary>O "esperar" deixa o jogador agir no meio do evento: a flag ligada por 10 s abre a chance de pegar a chave.</summary>
    [Fact]
    public void JanelaDoEsperarContaComoTempo()
    {
        ProvaResultado r = Prova("quando interagir 2 1\n  ligar_flag 1\n  esperar 600\n  desligar_flag 1\n" +
                                 "quando interagir 2 2\n  se_flag 1\n    dar_item 2\n  fim\n");
        Assert.True(r.Ok, string.Join("\n", ProvaDoFinal.Linhas(r)));
    }

    [Fact]
    public void TerminarComOFinalEscolhido()
    {
        ProvaResultado r = Prova("quando interagir 2 2\n  final 2\n  terminar\nquando interagir 2 1\n  dar_item 2\n");
        Assert.True(r.Ok, string.Join("\n", ProvaDoFinal.Linhas(r)));
        Assert.Contains("o final 2", r.Finais);
    }
}
