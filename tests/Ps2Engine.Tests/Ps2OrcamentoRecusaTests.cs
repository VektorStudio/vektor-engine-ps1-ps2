using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>MJ3 (24/11/2026): a ISO de entrega recusa o jogo acima do orçamento do PS2; a de teste não.</summary>
public class Ps2OrcamentoRecusaTests
{
    private static string Projeto(int objetos)
    {
        string dir = Path.Combine(Path.GetTempPath(), "mj3_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var sala = new SalaCena { Nome = "praca" };
        for (int i = 0; i < objetos; i++) sala.Objetos.Add(new ObjetoCena { Modelo = "poste", X = i });
        Ps2Cena.Salvar(dir, [sala]);
        return dir;
    }

    [Fact]
    public void ASalaQueCabeNaoTemRecusa()
    {
        string dir = Projeto(Ps2Cena.ObjetosPorSala);
        try
        {
            Assert.Empty(Ps2Orcamento.Recusas(dir));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ASalaComObjetosDemaisRecusaAIsoDeEntrega()
    {
        string dir = Projeto(Ps2Cena.ObjetosPorSala + 1);
        try
        {
            List<string> r = Ps2Orcamento.Recusas(dir);
            Assert.Contains(r, l => l.StartsWith("sala praca: objetos na sala 65 de 64", StringComparison.Ordinal));
            string elf = Path.Combine(dir, "jogo.elf");
            File.WriteAllBytes(elf, new byte[64]);
            var e = Assert.Throws<ArgumentException>(() => Ps2Iso.Gerar(dir, elf, true, Path.Combine(dir, "x.iso"), "HABC_123.45"));
            Assert.Contains("orçamento do PS2", e.Message, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(dir, "x.iso")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
