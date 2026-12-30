using System.Numerics;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>A aba 🧱 Modelagem 3D do PS2 (item 38): a otimização, a planta, o OpenStreetMap, o GeoTIFF e o asset.</summary>
public sealed class Ps2ModelagemTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2mod_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>Uma grade plana de n x n quadrados (2 triângulos cada), de 0 a 1 m, com a borda aberta.</summary>
    private static SceneMesh Grade(int n)
    {
        var m = new SceneMesh();
        for (int z = 0; z <= n; z++)
            for (int x = 0; x <= n; x++) m.Positions.Add(new Vector3(x / (float)n, 0, z / (float)n));
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int a = z * (n + 1) + x;
                m.Triangles.Add(new MeshTriangle(a, a + n + 1, a + 1, 100, 100, 100));
                m.Triangles.Add(new MeshTriangle(a + 1, a + n + 1, a + n + 2, 100, 100, 100));
            }
        return m;
    }

    [Fact]
    public void QuadricReductionRespectsTheLimitAndKeepsTheBorder()
    {
        SceneMesh g = Grade(16); // 512 triângulos
        SceneMesh r = Otimizacao.Reduzir(g, 60);
        Assert.InRange(r.Triangles.Count, 2, 60);
        // a borda fica: os quatro cantos continuam lá e nada sai do quadrado de 1 m
        foreach (Vector3 canto in new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1), new Vector3(1, 0, 1) })
            Assert.Contains(r.Positions, p => Vector3.Distance(p, canto) < 1e-4f);
        Assert.All(r.Positions, p => Assert.True(p.X > -1e-4f && p.X < 1.0001f && p.Z > -1e-4f && p.Z < 1.0001f && MathF.Abs(p.Y) < 1e-4f));
        // a área continua a mesma (a grade é plana: nenhuma face virou)
        float area = r.Triangles.Sum(t => Vector3.Cross(r.Positions[t.I1] - r.Positions[t.I0], r.Positions[t.I2] - r.Positions[t.I0]).Length() / 2);
        Assert.Equal(1f, area, 3);
        // os LODs
        var lods = Otimizacao.Lods(g);
        Assert.Equal(3, lods.Count);
        Assert.True(lods[0].Triangles.Count > lods[2].Triangles.Count);
        Assert.Equal(512 * 3 * Otimizacao.BytesPorVertice, Otimizacao.Memoria(g).BytesRam);
        Assert.Equal(256 * 256 + 1024, Otimizacao.Memoria(g, 256, 8).BytesVram);
    }

    [Fact]
    public void WeldingJoinsRepeatedVertices()
    {
        var m = new SceneMesh();
        m.Positions.AddRange([new(0, 0, 0), new(1, 0, 0), new(0, 0, 1), new(1, 0, 0.00001f), new(0, 0, 1), new(1, 0, 1)]);
        m.Triangles.Add(new MeshTriangle(0, 1, 2, 1, 1, 1));
        m.Triangles.Add(new MeshTriangle(3, 5, 4, 1, 1, 1));
        SceneMesh s = Otimizacao.Soldar(m, 0.001f);
        Assert.Equal(4, s.Positions.Count);
        Assert.Equal(2, s.Triangles.Count);
    }

    [Fact]
    public void SquareOutlinePlanGivesFourWalls()
    {
        using var img = new SKBitmap(100, 100);
        img.Erase(SKColors.White);
        using (var c = new SKCanvas(img))
        using (var preto = new SKPaint { Color = SKColors.Black })
        {
            c.DrawRect(10, 10, 80, 5, preto);  // em cima
            c.DrawRect(10, 85, 80, 5, preto);  // embaixo
            c.DrawRect(10, 15, 5, 70, preto);  // esquerda
            c.DrawRect(85, 15, 5, 70, preto);  // direita
        }
        List<Parede> p = Planta.Paredes(img, 0.1f);
        Assert.Equal(4, p.Count);
        Assert.Contains(p, w => MathF.Abs(w.L - 8f) < 1e-4f && MathF.Abs(w.P - 0.5f) < 1e-4f);
        SceneMesh m = Planta.Malha(p, 2.5f, piso: true);
        Assert.Equal(4 * 10 + 2, m.Triangles.Count); // 5 faces por parede e o piso
        var (min, max) = m.Bounds();
        Assert.Equal(-2.5f, min.Y, 4); // Y para baixo: a parede sobe até -2,5
        Assert.Equal(8f, max.X - min.X, 3);
    }

    private const string OsmQuadrado = """
        <?xml version="1.0" encoding="UTF-8"?>
        <osm version="0.6">
          <node id="1" lat="-23.5500" lon="-46.6330"/>
          <node id="2" lat="-23.5500" lon="-46.6329"/>
          <node id="3" lat="-23.5499" lon="-46.6329"/>
          <node id="4" lat="-23.5499" lon="-46.6330"/>
          <node id="5" lat="-23.5502" lon="-46.6332"/>
          <node id="6" lat="-23.5502" lon="-46.6327"/>
          <way id="10"><nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/><tag k="building" v="yes"/><tag k="building:levels" v="3"/></way>
          <way id="11"><nd ref="5"/><nd ref="6"/><tag k="highway" v="residential"/></way>
        </osm>
        """;

    [Fact]
    public void OsmBuildingIsExtrudedByItsLevelsAndRoadsAreStrips()
    {
        var (predios, ruas) = Osm.Ler(OsmQuadrado);
        PredioOsm pr = Assert.Single(predios);
        Assert.Equal(4, pr.Contorno.Count);
        Assert.Equal(9f, pr.Altura); // 3 andares x 3 m
        Assert.Single(ruas);
        // ~10 m de lado (0,0001° de longitude e de latitude perto de São Paulo)
        float lado = Vector2.Distance(pr.Contorno[0], pr.Contorno[1]);
        Assert.InRange(lado, 9.5f, 10.7f);
        SceneMesh m = Osm.Malha([pr], []);
        Assert.Equal(4 * 2 + 2, m.Triangles.Count); // as 4 paredes e o telhado
        Assert.Equal(2, Osm.Malha([], ruas).Triangles.Count);
        Assert.Equal(2, Osm.Triangular([new(0, 0), new(1, 0), new(1, 1), new(0, 1)]).Count);
        Assert.Equal(3, Osm.Triangular([new(0, 0), new(2, 0), new(2, 2), new(1, 1), new(0, 2)]).Count); // o "M" côncavo: 5 pontas, 3 triângulos
    }

    private static string Dado(string nome) => Path.Combine(Raiz.Repo(), "tests", "Ps2Engine.Tests", "dados", nome);

    [Theory]
    [InlineData("relevo_lzw_u16.tif")]
    [InlineData("relevo_lzw_pred2_u16.tif")]
    public void GeoTiffWithLzwIsReadExactly(string arquivo)
    {
        // os arquivos de verdade gravados pela libtiff (o Pillow): o valor é x * 10 + y * 100
        Relevo r = GeoTiff.Ler(File.ReadAllBytes(Dado(arquivo)));
        Assert.Equal((40, 30), (r.Largura, r.Altura));
        Assert.Equal(570f, r.Metros[5 * 40 + 7]);
        Assert.Equal(39 * 10 + 29 * 100, r.Metros[^1]);
    }

    [Fact]
    public void GeoTiffWithDeflateFloatIsReadAndBecomesAHeightMap()
    {
        Relevo r = GeoTiff.Ler(File.ReadAllBytes(Dado("relevo_deflate_f32.tif")));
        Assert.Equal(104.5f, r.Metros[4 * 40 + 10], 4); // 100,5 + x/2 - y/4
        var (png, tamanho, altura) = GeoTiff.MapaDeAltura(r, 32);
        using SKBitmap b = SKBitmap.Decode(png);
        Assert.Equal((32, 32), (b.Width, b.Height));
        Assert.Equal(19.5f - (-7.25f), altura, 3); // de 100,5 - 7,25 a 100,5 + 19,5
        Assert.Equal(40f, tamanho, 3);             // sem a escala do pixel: 1 m por pixel
        Assert.True(b.GetPixel(31, 0).Red > b.GetPixel(0, 31).Red); // o canto de cima à direita é o mais alto
    }

    [Fact]
    public void AssetIsCreatedWithinTheLimitAndItsOriginGoesToTheCredits()
    {
        Directory.CreateDirectory(_dir);
        var (pasta, tri, mem) = Ps2Modelagem.CriarAsset(_dir, "Bairro", Grade(30), new OrigemAsset { Fonte = "OSM", Licenca = "ODbL 1.0", Atribuicao = Osm.Atribuicao }, maxFaces: 100);
        Assert.True(tri <= 100);
        Assert.Equal(tri * 3 * Otimizacao.BytesPorVertice, mem.BytesRam);
        Assert.True(File.Exists(Path.Combine(pasta, "objeto.json")));
        // o build leva o asset para o jogo pelo mesmo caminho dos importados
        var problemas = new List<string>();
        Assert.Equal(1, Ps2Projeto.GerarModelos(_dir, problemas));
        Assert.Equal([Osm.Atribuicao], Ps2Modelagem.Atribuicoes(_dir));
        Assert.Contains(Osm.Atribuicao, Ps2Avisos.Texto(_dir), StringComparison.Ordinal);
        Assert.Equal(1, Ps2Avisos.GerarC(_dir));
        Assert.Contains("g_AvisosProjetoN = 1", File.ReadAllText(Path.Combine(_dir, "src", "avisos_ia.c")), StringComparison.Ordinal);
        Assert.Throws<IOException>(() => Ps2Modelagem.CriarAsset(_dir, "Bairro", Grade(2), new OrigemAsset()));
    }

    private static readonly float[] PrimeiraParede = [-4f, 0f, -4f, 4f, 2.5f, -3.5f];
    private static readonly float[] CaixaMin = [-4f, 0f, -4f];
    private static readonly float[] CaixaMax = [4f, 2.5f, 4f];
    private static readonly float[] PrimeiraDobrada = [-8f, 0f, -8f, 8f, 5f, -7f];

    [Fact]
    public void PlanWallsBecomeOneCollisionBoxEachInTheBuild()
    {
        // DT-112: a sala da planta não vira um bloco maciço; cada parede é uma caixa no colisoes_ia.c
        Directory.CreateDirectory(_dir);
        List<Parede> p = [new(0, 0, 8, 0.5f), new(0, 7.5f, 8, 0.5f), new(0, 0.5f, 0.5f, 7), new(7.5f, 0.5f, 0.5f, 7)];
        List<float[]> caixas = Planta.Caixas(p, 2.5f);
        Assert.Equal(4, caixas.Count);
        Assert.Equal(PrimeiraParede, caixas[0]); // centradas como a malha, o Y para cima
        var (pasta, _, _) = Ps2Modelagem.CriarAsset(_dir, "Sala", Planta.Malha(p, 2.5f, piso: false), new OrigemAsset { Fonte = "planta" });
        Ps2Colisao.Salvar(pasta, caixas);
        Ps2Colisao.Dados d = Ps2Colisao.Ler(pasta)!;
        Assert.Equal(CaixaMin, d.Min);
        Assert.Equal(CaixaMax, d.Max);
        // o modelo dobrado de tamanho depois: as caixas acompanham
        List<float[]> dobro = Ps2Colisao.Ajustar(d, new Vector3(-8, 0, -8), new Vector3(8, 5, 8));
        Assert.Equal(PrimeiraDobrada, dobro[0]);
        var problemas = new List<string>();
        Assert.Equal(1, Ps2Projeto.GerarModelos(_dir, problemas));
        Assert.Empty(problemas);
        string c = File.ReadAllText(Path.Combine(_dir, "src", "colisoes_ia.c"));
        Assert.Contains("{ \"Sala\", 4, s_caixas0 }", c, StringComparison.Ordinal);
        Assert.Contains("g_ColisoesIaCount = 1;", c, StringComparison.Ordinal);
        Assert.Contains("-4.0f,0.0f,-4.0f,4.0f,2.5f,-3.5f", c, StringComparison.Ordinal);
        // sem colisao.json (MJ5): a sala oca de 8 m ganha as caixas da própria malha, não a caixa inteira
        File.Delete(Path.Combine(pasta, Ps2Colisao.Arquivo));
        Ps2Projeto.GerarModelos(_dir, problemas);
        string semJson = File.ReadAllText(Path.Combine(_dir, "src", "colisoes_ia.c"));
        Assert.Contains("g_ColisoesIaCount = 1;", semJson, StringComparison.Ordinal);
        Assert.DoesNotContain("{ \"Sala\", 1, ", semJson, StringComparison.Ordinal);
        // quebrado: avisa e segue sem as caixas
        File.WriteAllText(Path.Combine(pasta, Ps2Colisao.Arquivo), "{ nada");
        problemas.Clear();
        Ps2Projeto.GerarModelos(_dir, problemas);
        Assert.Contains(problemas, s => s.Contains(Ps2Colisao.Arquivo, StringComparison.Ordinal));
    }

    [Fact]
    public void Ps2CommandsPageHasTheEngineAndTheGameCommands()
    {
        // 48b no PS2: os comandos da engine e os do "comandos" do ps2projeto.json (o mesmo nome troca o da engine)
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "ps2projeto.json"), """{ "plataforma": "PS2", "nome": "T", "comandos": { "Pegar e falar": "△ Triângulo", "Pular": "✕ Xis (duas vezes no ar)" } }""");
        List<Ps1Engine.Core.Capas.LinhaComando> l = Ps1Engine.Core.Capas.CapaComandos.DoProjeto(_dir);
        Assert.Equal(["Andar", "Girar a câmera", "Pausar", "Pular", "Pegar e falar"], l.Select(x => x.Acao).OrderBy(x => x == "Andar" ? 0 : x == "Girar a câmera" ? 1 : x == "Pausar" ? 2 : x == "Pular" ? 3 : 4).ToList());
        Assert.Equal("✕ Xis (duas vezes no ar)", l.Single(x => x.Acao == "Pular").Botoes);
        Assert.Equal(5, l.Count);
    }
}
