using System.Buffers.Binary;
using System.Numerics;
using Ps1Engine.Core.Assets.Model;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Luz;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A oclusão de ambiente e o rebote de cor (item 52a), do lado do PS1: o canto em L (o chão e uma parede) escurece o
/// tanto que uma conta feita à parte (a integral na meia esfera, numa grade fina, sem os raios do cálculo) diz; a parede
/// vermelha tinge o chão branco ao lado; longe de tudo nada muda; a conta é sempre a mesma; o bloco "AOC1" do fim do TMD
/// da sala; e o robô de QA (as linhas do ROBOTEST e as cores do mapa de calor).
/// </summary>
public class OclusaoAmbienteTests
{
    // o espaço do PS1: metros, Y para baixo (o "para cima" é -Y). O chão em y = 0, de -5 a 5 m; a parede no plano x = 0,
    // de z = -5 a 5, do chão até 3 m de altura (y = -3), virada para +X.
    private static List<TrianguloOclusor> CantoEmL(Vector3 corParede, Vector3 corChao)
    {
        Vector3 a = new(0, 0, -5), b = new(5, 0, -5), c = new(5, 0, 5), d = new(0, 0, 5);
        Vector3 e = new(0, -3, -5), f = new(0, -3, 5);
        return
        [
            new(a, b, c, corChao), new(a, c, d, corChao),
            new(a, d, f, corParede), new(a, f, e, corParede),
        ];
    }

    /// <summary>
    /// A medida à parte: o fator no chão a d metros da parede (cinza a) pela integral na meia esfera (pesada pelo
    /// cosseno, 1/π · cos θ · sen θ dθ dφ), numa grade de 600 x 1200, sem os pontos de Hammersley nem a árvore do cálculo.
    /// O raio na direção (dx < 0) bate na parede à distância t = d / |dx| (se a altura do acerto estiver abaixo de 3 m).
    /// </summary>
    private static double Integral(double d, double a, double raio, double rebote)
    {
        const int nt = 600, nf = 1200;
        double soma = 0, peso = 0;
        for (int i = 0; i < nt; i++)
        {
            double th = (i + 0.5) * (Math.PI / 2) / nt;
            for (int k = 0; k < nf; k++)
            {
                double fi = (k + 0.5) * 2 * Math.PI / nf;
                double dx = Math.Sin(th) * Math.Cos(fi), dy = Math.Cos(th), w = Math.Cos(th) * Math.Sin(th);
                double v = 1;
                if (dx < -1e-12)
                {
                    double t = d / -dx;
                    if (t < raio && t * dy < 3)
                    {
                        double o = 1 - t / raio;
                        v = (1 - o) + o * a * rebote;
                    }
                }
                soma += v * w;
                peso += w;
            }
        }
        return soma / peso;
    }

    [Fact]
    public void CantoEmLEscureceOQueAIntegralFeitaAParteDiz()
    {
        var oc = new OclusaoAmbiente(CantoEmL(new Vector3(0.5f), Vector3.One));
        var par = new OclusaoParametros(Raio: 1f, Raios: 256, Forca: 1f, Rebote: 0.6f);
        foreach (float d in new[] { 0.02f, 0.1f, 0.3f, 0.6f })
        {
            Vector3 f = oc.Fator(new Vector3(d, 0, 0), -Vector3.UnitY, par);
            double esperado = Integral(d, 0.5, 1.0, 0.6);
            Assert.InRange(f.X, esperado - 0.015, esperado + 0.015);
            Assert.Equal(f.X, f.Y);
            Assert.Equal(f.X, f.Z);
        }
        // colado na parede: metade dos raios bate logo na saída: 0,5 + 0,5 · 0,5 · 0,6 = 0,65
        Assert.InRange(oc.Fator(new Vector3(0.005f, 0, 0), -Vector3.UnitY, par).X, 0.65f - 0.02f, 0.65f + 0.02f);
        // quanto mais perto da parede, mais escuro
        Assert.True(oc.Fator(new Vector3(0.05f, 0, 0), -Vector3.UnitY, par).X < oc.Fator(new Vector3(0.5f, 0, 0), -Vector3.UnitY, par).X);
    }

    [Fact]
    public void LongeDeTudoNadaMudaEAContaESempreAMesma()
    {
        var oc = new OclusaoAmbiente(CantoEmL(new Vector3(0.5f), Vector3.One));
        var par = OclusaoParametros.Padrao;
        Assert.Equal(Vector3.One, oc.Fator(new Vector3(3, 0, 0), -Vector3.UnitY, par)); // a 3 m da parede, com o raio de 1 m
        Assert.Equal((128, 128, 128), ((int, int, int))OclusaoAmbiente.Bytes(new Vector3(0.98f)));     // quase 1 vira 128 exato
        Vector3 a = oc.Fator(new Vector3(0.1f, 0, 0.3f), -Vector3.UnitY, par), b = new OclusaoAmbiente(CantoEmL(new Vector3(0.5f), Vector3.One)).Fator(new Vector3(0.1f, 0, 0.3f), -Vector3.UnitY, par);
        Assert.Equal(a, b);
        Assert.Equal(OclusaoAmbiente.Direcoes(64), OclusaoAmbiente.Direcoes(64));
        // as direções ficam na meia esfera (z > 0) e a média do cosseno é 2/3 (a distribuição pelo cosseno)
        Vector3[] dirs = OclusaoAmbiente.Direcoes(1024);
        Assert.All(dirs, v => Assert.True(v.Z > 0 && MathF.Abs(v.Length() - 1) < 1e-4f));
        Assert.InRange(dirs.Average(v => v.Z), 0.66, 0.672);
    }

    [Fact]
    public void AParedeVermelhaTingeOChaoBrancoAoLado()
    {
        var oc = new OclusaoAmbiente(CantoEmL(new Vector3(1f, 0.1f, 0.1f), Vector3.One));
        var par = new OclusaoParametros(Raio: 1f, Raios: 128, Forca: 1f, Rebote: 0.6f);
        Vector3 perto = oc.Fator(new Vector3(0.05f, 0, 0), -Vector3.UnitY, par);
        // perto da parede o vermelho fica mais alto que o verde e o azul (o rebote), e todos abaixo de 1 (a oclusão)
        Assert.True(perto.X > perto.Y + 0.15f, $"vermelho {perto.X} x verde {perto.Y}");
        Assert.Equal(perto.Y, perto.Z);
        Assert.True(perto.X < 1f && perto.Y < 0.75f);
        // a conta à parte por canal: o vermelho com a = 1, o verde com a = 0,1
        Assert.InRange(perto.X, Integral(0.05, 1.0, 1.0, 0.6) - 0.02, Integral(0.05, 1.0, 1.0, 0.6) + 0.02);
        Assert.InRange(perto.Y, Integral(0.05, 0.1, 1.0, 0.6) - 0.02, Integral(0.05, 0.1, 1.0, 0.6) + 0.02);
        Assert.Equal(Vector3.One, oc.Fator(new Vector3(4f, 0, 0), -Vector3.UnitY, par));
    }

    [Fact]
    public void AParedeComTexturaVermelhaDevolveACorMediaDaTextura()
    {
        // DT-201: a face com textura devolve no rebote a cor média da TIM (antes, o cinza do meio)
        Assert.Null(Ps1Engine.Core.Textures.TexturePlan.MeanColor([0x00FF0000, 0x00000000])); // tudo transparente
        Vector3 meio = Ps1Engine.Core.Textures.TexturePlan.MeanColor([unchecked((int)0xFFFF0000), unchecked((int)0xFF0000FF), 0x0000FF00])!.Value;
        Assert.Equal(new Vector3(0.5f, 0f, 0.5f), meio); // o verde transparente não conta
        string proj = Path.Combine(Path.GetTempPath(), "ao_tex_" + Guid.NewGuid().ToString("N"));
        try
        {
            var px = new Ps1Engine.Core.Assets.Textures.RgbaColor[16 * 16];
            for (int i = 0; i < px.Length; i++) px[i] = i % 2 == 0 ? new(255, 0, 0) : new(200, 40, 40);
            Ps1Engine.Core.Textures.TextureLibrary.Save(proj, "verm", 16, 16, px, eightBit: false);
            var plan = Ps1Engine.Core.Textures.TexturePlan.Build(proj);
            Ps1Engine.Core.Textures.PlannedTexture t = plan.Find("verm")!;
            var ft = new FaceTexture(0, 0, 15, 0, 0, 15, t.Cba, t.Tsb);
            Vector3 media = plan.MeanColor(ft)!.Value;
            Assert.InRange(media.X, 0.85f, 0.92f); // (255 + 200) / 2 em 5 bits por canal
            Assert.InRange(media.Y, 0.05f, 0.12f);
            Assert.Null(plan.MeanColor(new FaceTexture(0, 0, 0, 0, 0, 0, 1, 2))); // de fora do plano
            // o canto em L com a parede de textura vermelha: o chão perto dela fica avermelhado
            var md = new MeshData();
            md.Positions.AddRange([new(0, 0, -5), new(5, 0, -5), new(5, 0, 5), new(0, 0, 5), new(0, -3, -5), new(0, -3, 5)]);
            md.Triangles.Add(new TriangleFace(0, 1, 2, 0, -Vector3.UnitY));
            md.Triangles.Add(new TriangleFace(0, 2, 3, 0, -Vector3.UnitY));
            md.Triangles.Add(new TriangleFace(0, 3, 5, 0, Vector3.UnitX));
            md.Triangles.Add(new TriangleFace(0, 5, 4, 0, Vector3.UnitX));
            md.FaceColors.AddRange([Vector4.One, Vector4.One, Vector4.One, Vector4.One]);
            md.FaceTextures.AddRange([null, null, ft, ft]);
            List<TrianguloOclusor> com = WorldBuilder.Oclusores(md, plan), sem = WorldBuilder.Oclusores(md);
            Assert.Equal(media, com[2].Cor);
            Assert.Equal(new Vector3(0.5f), sem[2].Cor); // sem o plano: o cinza do meio, como antes
            Assert.Equal(Vector3.One, com[0].Cor); // a face lisa segue com a cor dela
            Vector3 f = new OclusaoAmbiente(com).Fator(new Vector3(0.05f, 0, 0), -Vector3.UnitY, OclusaoParametros.Padrao);
            Assert.True(f.X > f.Y + 0.1f, $"vermelho {f.X} x verde {f.Y}");
        }
        finally
        {
            if (Directory.Exists(proj)) Directory.Delete(proj, true);
        }
    }

    [Fact]
    public void OBlocoDoFimDoTmdTemUmFatorPorVerticeDeCadaPrimitiva()
    {
        // o chão (2 triângulos, 4 vértices) e a parede vermelha: a primitiva do chão encostada na parede escurece nos
        // vértices de x = 0 e fica 128 nos de x = 5
        var md = new MeshData();
        md.Positions.AddRange([new(0, 0, -5), new(5, 0, -5), new(5, 0, 5), new(0, 0, 5), new(0, -3, -5), new(0, -3, 5)]);
        md.Triangles.Add(new TriangleFace(0, 1, 2, 0, -Vector3.UnitY));
        md.Triangles.Add(new TriangleFace(0, 2, 3, 0, -Vector3.UnitY));
        md.Triangles.Add(new TriangleFace(0, 3, 5, 0, Vector3.UnitX));
        md.Triangles.Add(new TriangleFace(0, 5, 4, 0, Vector3.UnitX));
        md.FaceColors.AddRange([Vector4.One, Vector4.One, new(1, 0.1f, 0.1f, 1), new(1, 0.1f, 0.1f, 1)]);
        md.FaceTextures.AddRange([null, null, null, null]);
        var oc = new OclusaoAmbiente(WorldBuilder.Oclusores(md));
        byte[] b = WorldBuilder.OclusaoBloco(md, oc, OclusaoParametros.Padrao);
        Assert.Equal(WorldBuilder.OclusaoMagica, BinaryPrimitives.ReadUInt32LittleEndian(b));
        Assert.Equal("AOC1", System.Text.Encoding.ASCII.GetString(b, 0, 4));
        Assert.Equal(4u, BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(4)));
        Assert.Equal(0, b.Length % 4);
        Assert.True(b.Length >= 8 + 4 * 9);
        // a 1ª primitiva (0, 1, 2): o vértice 0 (x = 0, no canto) escurece e fica avermelhado; o 1 e o 2 (x = 5) não mudam
        Assert.True(b[8] < 128 && b[8] > b[9]);
        Assert.Equal(new byte[] { 128, 128, 128, 128, 128, 128 }, b[11..17]);
        Assert.True(WorldBuilder.OclusaoEscurecidos(b) >= 4);
        // a multiplicação do console: c · f / 128 (até 255)
        Assert.Equal(100, OclusaoAmbiente.Aplicar(200, 64));
        Assert.Equal(255, OclusaoAmbiente.Aplicar(255, 128));
    }

    [Fact]
    public void OsParametrosForaDosLimitesSaoRecusados()
    {
        Assert.Empty(OclusaoParametros.Padrao.Validar());
        Assert.Equal(4, new OclusaoParametros(0, 2, 2, -1).Validar().Count);
        var w = new WorldFile();
        Assert.False(w.Oclusao.Ligada); // desligada por padrão: o projeto antigo sai igual
    }

    [Fact]
    public void ORoboDoPs1LeAsLinhasDoRobotestEPintaPeloOrcamentoDoQuadro()
    {
        string[] linhas =
        [
            "PS1ENGINE:ROBO sala=1 x=-3840 z=-768 linhas=120 falhas=0",
            "lixo PS1ENGINE:ROBO sala=1 x=1024 z=2048 linhas=230 falhas=0",
            "PS1ENGINE:ROBO sala=2 x=0 z=4096 linhas=150 falhas=1 atravessou",
            "PS1ENGINE:ROBO sala=4 x=0 z=0 linhas=300 falhas=0",
            "PS1ENGINE:ROBOTEST OK salas=4 pontos=3 pulados=0",
        ];
        List<RoboPonto> p = Ps1Robo.Ler(linhas);
        Assert.Equal(4, p.Count);
        Assert.Equal(new Vector3(-3.75f, 0, -0.75f), p[0].Lugar);
        Assert.Equal(CalorNivel.Verde, p[0].Nivel);
        Assert.Equal(CalorNivel.Amarelo, p[1].Nivel);    // 230 > 80% de 263
        Assert.Equal(CalorNivel.Vermelho, p[2].Nivel);   // a colisão falhou
        Assert.Equal("atravessou", p[2].Motivos);
        Assert.Equal(CalorNivel.Vermelho, p[3].Nivel);   // passou das 263 linhas
        Assert.Equal("1", p[0].Sala);
        // num jogo de 30 quadros por segundo (526 linhas) os 230 e os 300 ficam verdes
        List<RoboPonto> p30 = Ps1Robo.Ler(linhas, GameFlowDef.LinesBudget(30));
        Assert.Equal(CalorNivel.Verde, p30[1].Nivel);
        Assert.Equal(CalorNivel.Verde, p30[3].Nivel);    // 300 < 80% de 526 (420)
        Assert.Equal(CalorNivel.Vermelho, p30[2].Nivel); // a colisão falhou continua vermelha
    }
}
