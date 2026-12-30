using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O leitor próprio de modelos RenderWare (.dff) e o importador para projetos de PS2. O arquivo de teste é montado
/// aqui, bloco a bloco, a partir da descrição pública do formato (sem nenhum arquivo do SDK); e, se a pasta de
/// documentação do usuário existir nesta máquina, todos os .dff dela são lidos.
/// </summary>
public sealed class RwDffTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rwdff_" + Guid.NewGuid().ToString("N")[..8]);

    public RwDffTests()
    {
        Directory.CreateDirectory(_dir);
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

    private static byte[] Bloco(uint tipo, params byte[][] filhos)
    {
        byte[] corpo = filhos.SelectMany(f => f).ToArray();
        var b = new byte[12 + corpo.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(b, tipo);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), corpo.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), 0x310); // RenderWare 3.1 (versão antiga, direta)
        corpo.CopyTo(b, 12);
        return b;
    }

    private static byte[] Dados(Action<BinaryWriter> w)
    {
        using var ms = new MemoryStream();
        using (var bw = new BinaryWriter(ms)) w(bw);
        return ms.ToArray();
    }

    /// <summary>
    /// Um clump com 2 frames (o 2º filho do 1º, deslocado 10 em X), uma geometria de 1 triângulo com UV e o material
    /// vermelho com a textura "tijolo", e o atomic pondo a geometria no frame 1.
    /// </summary>
    internal static byte[] DffDeTeste()
    {
        byte[] frames = Bloco(RwDff.TipoFrames, Bloco(RwDff.TipoStruct, Dados(w =>
        {
            w.Write(2);
            foreach (var (px, pai) in new[] { (0f, -1), (10f, 0) })
            {
                foreach (float f in new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1, px, 0, 0 }) w.Write(f);
                w.Write(pai);
                w.Write(0);
            }
        })));
        byte[] geoStruct = Bloco(RwDff.TipoStruct, Dados(w =>
        {
            w.Write(0x02u | 0x04u | 0x10000u); // posições, com textura, 1 camada de UV
            w.Write(1); // triângulos
            w.Write(3); // vértices
            w.Write(1); // morph targets
            w.Write(0f);
            w.Write(0f);
            w.Write(0f); // luz (versão antiga)
            foreach (float f in new float[] { 0, 0, 1, 0, 0, 1 }) w.Write(f); // UV
            w.Write((ushort)1); // vértice 2
            w.Write((ushort)0); // vértice 1
            w.Write((ushort)0); // material
            w.Write((ushort)2); // vértice 3
            foreach (float f in new float[] { 0, 0, 0, 5 }) w.Write(f); // esfera
            w.Write(1); // tem posições
            w.Write(0); // sem normais
            foreach (float f in new float[] { 0, 0, 0, 1, 0, 0, 0, 2, 0 }) w.Write(f);
        }));
        byte[] tex = Bloco(RwDff.TipoTextura, Bloco(RwDff.TipoStruct, Dados(w => w.Write(0x1106))),
            Bloco(RwDff.TipoString, Encoding.ASCII.GetBytes("tijolo\0\0")), Bloco(RwDff.TipoString, new byte[4]), Bloco(RwDff.TipoExtensao));
        byte[] mat = Bloco(RwDff.TipoMaterial, Bloco(RwDff.TipoStruct, Dados(w =>
        {
            w.Write(0);
            w.Write(new byte[] { 200, 10, 20, 255 });
            w.Write(0);
            w.Write(1); // com textura
        })), tex, Bloco(RwDff.TipoExtensao));
        byte[] mats = Bloco(RwDff.TipoListaMateriais, Bloco(RwDff.TipoStruct, Dados(w =>
        {
            w.Write(1);
            w.Write(-1);
        })), mat);
        byte[] geo = Bloco(RwDff.TipoGeometria, geoStruct, mats, Bloco(RwDff.TipoExtensao));
        byte[] lista = Bloco(RwDff.TipoListaGeometrias, Bloco(RwDff.TipoStruct, Dados(w => w.Write(1))), geo);
        byte[] atomic = Bloco(RwDff.TipoAtomic, Bloco(RwDff.TipoStruct, Dados(w =>
        {
            w.Write(1); // frame
            w.Write(0); // geometria
            w.Write(5);
            w.Write(0);
        })), Bloco(RwDff.TipoExtensao));
        return Bloco(RwDff.TipoClump, Bloco(RwDff.TipoStruct, Dados(w => w.Write(1))), frames, lista, atomic, Bloco(RwDff.TipoExtensao));
    }

    [Fact]
    public void ReadsFramesGeometryUvMaterialsAndAtomics()
    {
        RwGeometria g = Assert.Single(RwDff.Ler(DffDeTeste()));
        // o atomic põe a geometria no frame 1 (10 em X, filho do frame 0)
        Assert.Equal([new Vector3(10, 0, 0), new Vector3(11, 0, 0), new Vector3(10, 2, 0)], g.Posicoes);
        Assert.Equal([new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1)], g.Uv);
        Assert.Equal((0, 1, 2, 0), g.Triangulos[0]); // guardado como (2º, 1º, material, 3º)
        Assert.Equal(new RwMaterial(200, 10, 20, 255, "tijolo"), Assert.Single(g.Materiais));
        Assert.Equal(0x31000u, RwDff.VersaoDe(0x310));
        Assert.Equal(0x36003u, RwDff.VersaoDe(0x1803FFFF)); // versão empacotada (3.6.0.3, build FFFF)
    }

    [Fact]
    public void BrokenFilesGiveClearErrors()
    {
        byte[] d = DffDeTeste();
        Assert.Throws<InvalidDataException>(() => RwDff.Ler(d.AsSpan(0, d.Length - 30).ToArray()));
        byte[] outro = (byte[])d.Clone();
        outro[0] = 0x16; // um dicionário de texturas, não um modelo
        Assert.Contains("Não é um modelo", Assert.Throws<InvalidDataException>(() => RwDff.Ler(outro)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ImportsIntoAPs2ProjectWithTextureAndTheBuildCodegensIt()
    {
        string projeto = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "JogoImport");
        string modelos = Path.Combine(_dir, "fora");
        Directory.CreateDirectory(Path.Combine(modelos, "textures"));
        File.WriteAllBytes(Path.Combine(modelos, "parede.dff"), DffDeTeste());
        using (var bmp = new SKBitmap(64, 64))
        {
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++) bmp.SetPixel(x, y, ((x / 8 + y / 8) & 1) == 0 ? new SKColor(180, 60, 40) : new SKColor(90, 90, 90));
            }
            using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(modelos, "textures", "tijolo.png"), png.ToArray());
        }
        Ps2Importacao r = Ps2Importar.Dff(projeto, Path.Combine(modelos, "parede.dff"), "Parede", 2f);
        Assert.Empty(r.Avisos);
        Assert.Equal((1, 1), (r.Triangulos, r.Texturas));
        Assert.Throws<IOException>(() => Ps2Importar.Dff(projeto, Path.Combine(modelos, "parede.dff"), "Parede", 2f)); // nunca sobrescreve
        // de pé no chão, na altura pedida (Y para cima no PS2)
        Ps2Projeto.Ps2Malha m = Ps2Projeto.MalhaDoObjeto(r.Pasta, r.Objeto, comTextura: true)!;
        Assert.Equal(2f, m.Pos.Max(p => p.Y) - m.Pos.Min(p => p.Y), 3);
        Assert.Equal(0f, m.Pos.Min(p => p.Y), 3);
        Assert.Equal(new Vector2(1, 0), m.St![1]); // a UV do arquivo, não a projeção
        Assert.Equal(new Vector3(200 / 255f, 10 / 255f, 20 / 255f), m.Cor[0]); // a cor do material
        // a textura vira 8 bits de 64 px e o build leva o objeto
        var problemas = new List<string>();
        Ps2Projeto.Ps2Textura t = Ps2Projeto.TexturaDoObjeto(r.Pasta, r.Objeto, problemas)!;
        Assert.Equal(64, t.Lado);
        Assert.Equal(1, Ps2Projeto.GerarModelos(projeto, problemas));
        Assert.Contains($"{{ \"Parede\", 3, s_pos0, s_cor0, s_st0, 64, s_tex0, s_clut0, {t.Bits} }}", File.ReadAllText(Path.Combine(projeto, "src", "modelos_ia.c")), StringComparison.Ordinal);
    }

    /// <summary>Os .dff de verdade das pastas de documentação do usuário (se estiverem nesta máquina).</summary>
    [Fact]
    [Trait("Category", "Integration")]
    public void ReadsTheUsersRenderWareModels()
    {
        string raiz = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        string[] pastas = ["PS2 documentação", "ps2 documentação 2", "ps2 documentação 3"];
        var arquivos = pastas.Select(p => Path.Combine(raiz, p)).Where(Directory.Exists)
            .SelectMany(p => Directory.EnumerateFiles(p, "*.dff", SearchOption.AllDirectories)).ToList();
        if (arquivos.Count == 0)
        {
            Assert.Empty(arquivos); // as pastas não estão nesta máquina: não há o que provar
            return;
        }
        int ok = 0, nativos = 0, triangulos = 0;
        var falhas = new List<string>();
        foreach (string f in arquivos)
        {
            try
            {
                List<RwGeometria> g = RwDff.Ler(f);
                triangulos += g.Sum(x => x.Triangulos.Count);
                ok++;
            }
            catch (InvalidDataException e) when (e.Message.Contains("nativa", StringComparison.Ordinal))
            {
                nativos++;
            }
            catch (InvalidDataException e)
            {
                falhas.Add($"{f}: {e.Message}");
            }
        }
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "rwdff_usuario.txt"), $"{ok} lidos, {nativos} nativos, {falhas.Count} falhas, {triangulos} triângulos\n" + string.Join("\n", falhas));
        Assert.True(falhas.Count == 0, string.Join("\n", falhas.Take(20)));
        Assert.True(ok > 0);
    }
}
