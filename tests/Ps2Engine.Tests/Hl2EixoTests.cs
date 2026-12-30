using System.Numerics;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// HL2 da fila (o porte de teste do Half-Life 2, docs/ps2/HL2_PROMPT_MESTRE.md, regra 2): o eixo declarado no objeto.json.
/// Um OBJ com o Y para cima, declarado "y_cima", chega ao console igual ao que o truque antigo fazia escondido no arquivo
/// (o Y gravado negativo e a ordem das faces trocada à mão); o padrão (vazio) segue o espaço do Studio; um eixo que não
/// existe é erro.
/// </summary>
public sealed class Hl2EixoTests
{
    // um triângulo de 1 m de altura em pé no chão, com a frente para +Z (anti-horário visto de +Z) e a UV de cada canto
    private const string ObjYCima = "v 0 0 0\nv 1 0 0\nv 0 1 0\nvt 0 0\nvt 1 0\nvt 0 1\nf 1/1 2/2 3/3\n";

    // o mesmo triângulo pelo truque antigo: o Y negativo e a ordem das faces trocada
    private const string ObjTruqueAntigo = "v 0 0 0\nv 1 0 0\nv 0 -1 0\nvt 0 0\nvt 1 0\nvt 0 1\nf 1/1 3/3 2/2\n";

    private static Ps2Projeto.Ps2Malha Malha(string obj, string eixo)
    {
        string dir = Directory.CreateTempSubdirectory("hl2eixo_").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "malha.obj"), obj);
            var o = new IaObjeto { Nome = "teste", Pasta = "teste", Malha = "malha.obj", Eixo = eixo };
            o.Save(dir);
            return Assert.IsType<Ps2Projeto.Ps2Malha>(Ps2Projeto.MalhaDoObjeto(dir, IaObjeto.Load(dir), comTextura: true));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void OYCimaChegaIgualAoTruqueAntigo()
    {
        Ps2Projeto.Ps2Malha certo = Malha(ObjYCima, IaOrquestrador.EixoYCima);
        Ps2Projeto.Ps2Malha antigo = Malha(ObjTruqueAntigo, "");
        Assert.Equal(antigo.Pos, certo.Pos);
        Assert.Equal(antigo.St!, certo.St!);
    }

    [Fact]
    public void OYCimaFicaEmPeEComAFaceTrocada()
    {
        Ps2Projeto.Ps2Malha m = Malha(ObjYCima, IaOrquestrador.EixoYCima);
        // em pé: o canto de cima continua 1 m acima do chão, nada enterrado
        Assert.Contains(new Vector3(0, 1, 0), m.Pos);
        Assert.All(m.Pos, p => Assert.True(p.Y >= 0));
        // a ordem trocada junto (o que faz a face não sumir no recorte do PS2), e a UV acompanha o vértice
        Assert.Equal([new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 0, 0)], m.Pos);
        Assert.Equal(m.St![1], new Vector2(0, 0)); // o vt 0 1 vira (0, 1 - 1) na leitura do OBJ
    }

    [Fact]
    public void OPadraoSegueOEspacoDoStudio()
    {
        Ps2Projeto.Ps2Malha m = Malha(ObjYCima, "");
        Assert.Equal([new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, -1, 0)], m.Pos);
        Assert.Equal(m.Pos, Malha(ObjYCima, IaOrquestrador.EixoYBaixo).Pos);
    }

    /// <summary>
    /// O policial convertido pelo tools/hl2 (fora do git, em <LOCAL_PORT_DIR>): pelo caminho do build, em pé de 0 a 1,85 m, com os
    /// 3.232 triângulos do LOD 0. Sem a pasta (outra máquina) o teste diz isso na saída e não confere nada.
    /// </summary>
    [Fact]
    public void OPolicialDoHl2ChegaEmPePeloCaminhoDoBuild()
    {
        string pasta = Environment.GetEnvironmentVariable("HL2_POLICIAL") ?? "";
        if (!File.Exists(Path.Combine(pasta, IaObjeto.FileName)))
        {
            Console.WriteLine($"HL2: {pasta} não existe nesta máquina; o teste do policial real não rodou.");
            return;
        }
        IaObjeto o = IaObjeto.Load(pasta);
        Assert.Equal(IaOrquestrador.EixoYCima, o.Eixo);
        Ps2Projeto.Ps2Malha m = Assert.IsType<Ps2Projeto.Ps2Malha>(Ps2Projeto.MalhaDoObjeto(pasta, o, comTextura: true));
        Assert.Equal(3232 * 3, m.Pos.Count);
        Assert.InRange(m.Pos.Min(p => p.Y), -0.01f, 0.01f);
        Assert.InRange(m.Pos.Max(p => p.Y), 1.80f, 1.90f);
        Console.WriteLine($"HL2: policial real conferido ({m.Pos.Count / 3} triângulos, Y de {m.Pos.Min(p => p.Y):0.000} a {m.Pos.Max(p => p.Y):0.000} m).");
    }

    [Fact]
    public void UmEixoQueNaoExisteEErro()
    {
        var e = Assert.Throws<InvalidDataException>(() => Malha(ObjYCima, "z_cima"));
        Assert.Contains("z_cima", e.Message, StringComparison.Ordinal);
    }
}
