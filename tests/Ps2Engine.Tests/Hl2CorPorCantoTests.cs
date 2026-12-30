using System.Numerics;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// HE1 do porte do HL2 (21/11): a cor de cada canto do OBJ (a luz assada por vértice do mapa e dos props) chega ao PS2 sem
/// virar a média da face. Um triângulo de três cores sai com as três; o "y_cima" troca a ordem dos cantos e a cor vai
/// junto com o seu vértice; o OBJ sem cor por vértice segue como era (sem cor por canto).
/// </summary>
public sealed class Hl2CorPorCantoTests
{
    // um triângulo vermelho, verde e azul nos cantos, com a UV
    private const string ObjTresCores = "v 0 0 0 1 0 0\nv 1 0 0 0 1 0\nv 0 1 0 0 0 1\nvt 0 0\nvt 1 0\nvt 0 1\nf 1/1 2/2 3/3\n";

    private static Ps2Projeto.Ps2Malha Malha(string obj, string eixo, bool comTextura)
    {
        string dir = Directory.CreateTempSubdirectory("he1_").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "malha.obj"), obj);
            var o = new IaObjeto { Nome = "teste", Pasta = "teste", Malha = "malha.obj", Eixo = eixo };
            o.Save(dir);
            return Assert.IsType<Ps2Projeto.Ps2Malha>(Ps2Projeto.MalhaDoObjeto(dir, IaObjeto.Load(dir), comTextura));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void OLerObjGuardaACorDeCadaCantoEAMediaNaFace()
    {
        string arq = Path.Combine(Directory.CreateTempSubdirectory("he1_obj_").FullName, "malha.obj");
        File.WriteAllText(arq, ObjTresCores);
        MeshTriangle t = Assert.Single(IaOrquestrador.LerObj(arq, "teste").Triangles);
        Assert.Equal(new TriangleCores(new CorCanto(255, 0, 0), new CorCanto(0, 255, 0), new CorCanto(0, 0, 255)), t.Cores);
        Assert.Equal((byte)85, t.R); // a face segue a média (o PS1 e quem desenha flat)
        Directory.Delete(Path.GetDirectoryName(arq)!, true);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATresCoresChegaAoPs2ComOsTresCantos(bool comTextura)
    {
        Ps2Projeto.Ps2Malha m = Malha(ObjTresCores, "", comTextura);
        Assert.Equal([new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, 1)], m.Cor);
    }

    [Fact]
    public void OYCimaTrocaACorJuntoComOVertice()
    {
        Ps2Projeto.Ps2Malha m = Malha(ObjTresCores, IaOrquestrador.EixoYCima, comTextura: true);
        // a ordem trocada (o canto 2 vem antes do 1): cada cor segue o seu vértice
        Assert.Equal([new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 0, 0)], m.Pos);
        Assert.Equal([new Vector3(1, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 1, 0)], m.Cor);
    }

    [Fact]
    public void SemCorPorVerticeNadaMuda()
    {
        string arq = Path.Combine(Directory.CreateTempSubdirectory("he1_sem_").FullName, "malha.obj");
        File.WriteAllText(arq, "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");
        Assert.Null(Assert.Single(IaOrquestrador.LerObj(arq, "teste").Triangles).Cores);
        Directory.Delete(Path.GetDirectoryName(arq)!, true);
        // com textura e sem UV própria: a cor neutra (1 = a cor da textura), como antes do HE1
        Assert.All(Malha("v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n", "", comTextura: true).Cor, c => Assert.Equal(Vector3.One, c));
    }

    [Fact]
    public void ViraraFaceTrocaACorDosCantos()
    {
        var c = new TriangleCores(new CorCanto(1, 2, 3), new CorCanto(4, 5, 6), new CorCanto(7, 8, 9));
        Assert.Equal(new TriangleCores(c.A, c.C, c.B), c.Flipped());
        Assert.Equal(c, c.Flipped().Flipped());
    }
}
