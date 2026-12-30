using System.Globalization;
using System.Text;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>MJ7: a importação em um passo (a prévia do PS2, a colisão do MJ5 e o orçamento do MJ3) e o projeto da prévia no PCSX2.</summary>
[Collection("Ps2")]
public sealed class Ps2ImportarUmPassoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2umpasso_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2ImportarUmPassoTests() => Directory.CreateDirectory(_dir);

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

    /// <summary>Um .obj feito de caixas (min e max em metros, Y para cima).</summary>
    private string Obj(string nome, params (float[] Min, float[] Max)[] caixas)
    {
        var sb = new StringBuilder();
        int b = 1;
        foreach (var (mn, mx) in caixas)
        {
            for (int i = 0; i < 8; i++)
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"v {((i & 1) != 0 ? mx[0] : mn[0])} {((i & 2) != 0 ? mx[1] : mn[1])} {((i & 4) != 0 ? mx[2] : mn[2])}"));
            int[][] faces = [[0, 2, 3, 1], [4, 5, 7, 6], [0, 1, 5, 4], [2, 6, 7, 3], [0, 4, 6, 2], [1, 3, 7, 5]];
            foreach (int[] q in faces)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"f {b + q[0]} {b + q[1]} {b + q[2]}");
                sb.AppendLine(CultureInfo.InvariantCulture, $"f {b + q[0]} {b + q[2]} {b + q[3]}");
            }
            b += 8;
        }
        string arq = Path.Combine(_dir, nome + ".obj");
        File.WriteAllText(arq, sb.ToString());
        return arq;
    }

    [Fact]
    public void OObjetoPequenoFicaComACaixaInteiraECabeNoOrcamento()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "UmPasso");
        Ps2ImportacaoUmPasso r = Ps2ImportarUmPasso.Importar(p, Obj("caixote", ([0, 0, 0], [1, 1, 1])), null, 0.8f);
        Assert.Equal(12, r.Previa.Triangulos);
        Assert.Equal(1, r.Caixas);
        Assert.StartsWith("a caixa inteira", r.Colisao, StringComparison.Ordinal);
        Assert.Empty(r.Orcamento);
        List<string> l = r.Linhas();
        Assert.StartsWith("caixote (assets/ia/caixote): 12 triângulos", l[0], StringComparison.Ordinal);
        Assert.Contains("Colisão: a caixa inteira", l[1], StringComparison.Ordinal);
        Assert.Equal("Orçamento do PS2: cabe (RAM, VRAM, SPU e as caixas da sala).", l[2]);
        Assert.DoesNotContain(l, x => x.Contains("Passa do limite", StringComparison.Ordinal));
    }

    [Fact]
    public void ACasaOcaGanhaAsCaixasDaMalha()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "UmPassoCasa");
        // 4 paredes de 20 cm numa casa de 6 x 4 m e 3 m de altura
        string casa = Obj("casa", ([-3, 0, -2], [3, 3, -1.8f]), ([-3, 0, 1.8f], [3, 3, 2]), ([-3, 0, -1.8f], [-2.8f, 3, 1.8f]), ([2.8f, 0, -1.8f], [3, 3, 1.8f]));
        Ps2ImportacaoUmPasso r = Ps2ImportarUmPasso.Importar(p, casa, null, 3f);
        Assert.True(r.Caixas > 1, r.Colisao);
        Assert.Equal($"{r.Caixas} caixa(s) tiradas da malha", r.Colisao);
    }

    [Fact]
    public void APreviaEUmProjetoAParteSoComOObjeto()
    {
        string pastaBase = Path.Combine(_dir, "previa");
        var (prev, rel) = Ps2ImportarUmPasso.ProjetoDePrevia(_f, Obj("banco", ([0, 0, 0], [1.5f, 0.5f, 0.4f])), 0.5f, pastaBase);
        Assert.StartsWith(pastaBase, prev, StringComparison.Ordinal);
        Assert.True(Ps2Projeto.EhPs2(prev));
        Assert.True(Directory.Exists(Path.Combine(prev, "assets", "ia", "banco")));
        Assert.Equal("banco", rel.Previa.Pasta);
    }
}
