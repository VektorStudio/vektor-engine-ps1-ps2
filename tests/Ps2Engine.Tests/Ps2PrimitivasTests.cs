using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>As formas prontas do PS2 (o "Adicionar" da aba 🏠 Cena): cada uma vira um objeto do projeto pelo importador.</summary>
[Collection("Ps2")]
public sealed class Ps2PrimitivasTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("ps2prim_").FullName;
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    // os triângulos do gerador do PS1 (Primitives.Create, 8 lados):
    // cubo 6 faces x 2 = 12; plano 2; cilindro 8 x (2 do lado + 1 em cima + 1 embaixo) = 32;
    // esfera 8 lados e 5 anéis: 8 + 8 nos polos e 3 faixas x 8 x 2 = 48 -> 64; cone 8 x 2 = 16
    [Theory]
    [InlineData("Cubo", 12)]
    [InlineData("Plano", 2)]
    [InlineData("Cilindro", 32)]
    [InlineData("Esfera", 64)]
    [InlineData("Cone", 16)]
    public void CadaFormaViraObjetoDoProjetoComOsTriangulosEsperados(string forma, int triangulos)
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoForma" + forma);
        string nome = "minha " + forma;
        string criado = Ps2Primitivas.Criar(p, forma, nome);
        Assert.Equal(nome, criado);
        Assert.Contains(criado, Ps2Projeto.NomesModelos(p));

        string pasta = Path.Combine(IaOrquestrador.PastaIa(p), IaOrquestrador.Slug(nome));
        IaObjeto o = IaObjeto.Load(pasta);
        Assert.Equal(triangulos, o.Faces);
        SceneMesh malha = SceneFile.Load(Path.Combine(pasta, o.Malha)).Single().Mesh;
        Assert.Equal(triangulos, malha.Triangles.Count);
        // de pé no chão: o importador põe a base em Y = 0 (Y para baixo na malha do Studio, então tudo fica em Y <= 0)
        var (_, max) = malha.Bounds();
        Assert.Equal(0f, max.Y, 3);
    }

    [Fact]
    public void AsFormasSaoAsDoAdicionarDoPs1()
    {
        Assert.Equal(Primitives.Names, Ps2Primitivas.Nomes);
        Assert.Contains("Cubo", Ps2Primitivas.Nomes);
        Assert.Contains("Esfera", Ps2Primitivas.Nomes);
    }

    [Fact]
    public void FormaDesconhecidaERecusada()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoFormaRuim");
        Assert.Throws<ArgumentException>(() => Ps2Primitivas.Criar(p, "Toro", "rosca"));
        Assert.DoesNotContain("rosca", Ps2Projeto.NomesModelos(p));
    }

    [Fact]
    public void NomeRepetidoNaoApagaOPrimeiro()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoFormaDupla");
        Ps2Primitivas.Criar(p, "Cubo", "caixa");
        Assert.Throws<IOException>(() => Ps2Primitivas.Criar(p, "Esfera", "caixa"));
        Assert.Single(Ps2Projeto.NomesModelos(p), "caixa");
    }
}
