using Ps1Engine.Core.Common;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>CP1 (03/12/2026): o parametros.json do projeto de PS2 vira o src/param_ia.c (o bloco em float que o jogo lê).</summary>
public sealed class Ps2ParametrosTests
{
    [Fact]
    public void TheParametersBecomeTheBlockInsideTheElf()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ps2param_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "src"));
        try
        {
            var problemas = new List<string>();
            Assert.Equal(0, Ps2Projeto.GerarParametros(dir, problemas));
            Assert.Contains("g_ParamBlocoTam = 0;", File.ReadAllText(Path.Combine(dir, "src", "param_ia.c")));

            File.WriteAllText(Path.Combine(dir, ParametrosDoJogo.Arquivo),
                "{ \"global\": { \"fisica.gravidade\": 12 }, \"salas\": { \"sala_b\": { \"jogador.pulo\": 6 } } }");
            int n = Ps2Projeto.GerarParametros(dir, problemas);
            Assert.Empty(problemas);
            var p = ParametrosDoJogo.Carregar(dir, ps2: true);
            byte[] bloco = p.Compilar(["sala_b"]);
            Assert.Equal(bloco.Length, n);
            string c = File.ReadAllText(Path.Combine(dir, "src", "param_ia.c"));
            Assert.Contains($"g_ParamBlocoTam = {bloco.Length};", c);
            Assert.Contains(string.Join(",", bloco.Take(12)), c);
            var (ps2, global, salas) = ParametrosDoJogo.Ler(bloco);
            Assert.True(ps2);
            Assert.Equal(12.0, global[1], 3);
            Assert.Equal("sala_b", salas[0].Sala);
            Assert.Equal(6.0, salas[0].Valores[5], 3);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
