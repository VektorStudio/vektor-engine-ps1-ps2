using Ps1Engine.Core.Scripting;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// CP3: os 6 perfis prontos de IA do PS1 compilam e se comportam como o nome diz, rodados na VM do Studio (o
/// <see cref="AiCompiler.RunCheck"/>, a mesma conta do ai_vm.c) com o jogador longe, perto e no alcance.
/// </summary>
public sealed class AiPerfisTests
{
    private static readonly string Repo = WorldRoomsCodegenTests.RepoRoot();

    private static AiProgram Perfil(string nome) => AiCompiler.Compile(File.ReadAllText(Path.Combine(AiPerfis.Pasta(Repo), nome + ".ps1ia")), nome);

    /// <summary>Um quadro de 100 ms com o jogador a <paramref name="m"/> metros (alcance 1 m, visão 8 m).</summary>
    private static AiSense Ver(double m, bool visto = true, int ouviu = 0) => new()
    {
        Dist = (int)(m * 1024), Visible = visto ? 1 : 0, Heard = ouviu, Health = 10, HealthMax = 10, PlayerHealth = 10,
        AttackRange = 1024, SightRange = 8 * 1024, Cover = -1,
    };

    private static AiIntent Ultimo(string perfil, params AiSense[] s) => AiCompiler.RunCheck(Perfil(perfil), s)[^1].It;

    [Fact]
    public void AllSixProfilesExistAndCompile()
    {
        Assert.Equal(["adversario_luta", "emboscador", "fugitivo", "npc_segue", "patrulheiro", "perseguidor"], AiPerfis.Lista(Repo));
        foreach (string p in AiPerfis.Lista(Repo)) Assert.NotEmpty(Perfil(p).Code);
    }

    [Fact]
    public void EachProfileBehavesAsItsName()
    {
        // o patrulheiro anda reto sem ver; vendo, corre para o jogador; no alcance, ataca
        Assert.Equal(3, Ultimo("patrulheiro", Ver(20, false)).Move);
        AiIntent p = Ultimo("patrulheiro", Ver(5), Ver(5));
        Assert.Equal((1, 1), (p.Move, p.Run));
        Assert.Equal(1, Ultimo("patrulheiro", Ver(5), Ver(0.5)).Attack);
        // o perseguidor, ouvindo, vai atrás pelas portas
        AiIntent q = Ultimo("perseguidor", Ver(20, false, 1), Ver(20, false));
        Assert.Equal((1, 1), (q.Stalk, q.Move));
        // o emboscador fica parado longe e dá o bote a menos de 3 m
        Assert.Equal(0, Ultimo("emboscador", Ver(6)).Move);
        Assert.Equal((1, 1), (Ultimo("emboscador", Ver(2), Ver(2)).Move, Ultimo("emboscador", Ver(2), Ver(2)).Run));
        // o que foge corre do jogador perto
        AiIntent f = Ultimo("fugitivo", Ver(3), Ver(3));
        Assert.Equal((2, 1), (f.Move, f.Run));
        // o NPC corre de longe, anda no meio e para olhando de perto
        Assert.Equal((1, 1), (Ultimo("npc_segue", Ver(8)).Move, Ultimo("npc_segue", Ver(8)).Run));
        Assert.Equal((1, 0), (Ultimo("npc_segue", Ver(3)).Move, Ultimo("npc_segue", Ver(3)).Run));
        AiIntent n = Ultimo("npc_segue", Ver(1));
        Assert.Equal((0, 1), (n.Move, n.Look));
        // o adversário chega perto e, no alcance, ataca em alguma das vezes (a sorte da VM)
        Assert.Equal(1, Ultimo("adversario_luta", Ver(5)).Move);
        var luta = AiCompiler.RunCheck(Perfil("adversario_luta"), Enumerable.Repeat(Ver(0.8), 60).ToArray());
        Assert.Contains(luta, x => x.It.Attack == 1);
        Assert.Contains(luta, x => x.It.Move == 2); // o recuo depois do golpe
    }

    [Fact]
    public void TheGameTunesTheNumbersAndBadOnesAreRefused()
    {
        string dir = Path.Combine(Path.GetTempPath(), "perfis_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            string arq = AiPerfis.Aplicar(Repo, dir, "emboscador", "lobo", "Lobo", new Dictionary<string, string> { ["perto"] = "5m" });
            string texto = File.ReadAllText(arq);
            Assert.Contains("personagem \"Lobo\"", texto, StringComparison.Ordinal);
            Assert.Contains("var perto = 5m", texto, StringComparison.Ordinal);
            // com o bote a 5 m, o jogador a 4 m já dispara
            Assert.Equal(1, AiCompiler.RunCheck(AiCompiler.Compile(texto), [Ver(4), Ver(4)])[^1].It.Move);
            Assert.Throws<ArgumentException>(() => AiPerfis.Aplicar(Repo, dir, "emboscador", "x", "X", new Dictionary<string, string> { ["nao_tem"] = "1" }));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
