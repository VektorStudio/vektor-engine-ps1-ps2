using System.Buffers.Binary;
using EngineTests.Comum;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// As IAs da placa AMD no PS2 (aval de 2026-10-16), com o executor falso: o efeito do Stable Audio Open vira o VAG mono
/// de assets/sons na taxa dos efeitos do PS2 (o WAV fica em assets/sons_ia), e o Stable Fast 3D dá o objeto com a UV de
/// cada canto e a textura assada no lado e nas 256 cores do PS2 (o build do PS2 usa a UV do triângulo quando ela existe).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2IaAmdTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2iaamd_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _projeto;

    public Ps2IaAmdTests()
    {
        _projeto = Path.Combine(_dir, "Jogo");
        Directory.CreateDirectory(_projeto);
        File.WriteAllText(Path.Combine(_projeto, Ps2ProjetoInfo.FileName), "{}");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string RepoFalso()
    {
        string raiz = Path.Combine(_dir, "repo");
        foreach (string f in new[]
        {
            Path.Combine("tools", "ia", "rocm", "Scripts", "python.exe"), Path.Combine("tools", "ia", "modelos", IaEfeitos.PastaPesos, "model_index.json"),
            Path.Combine("tools", "ia_workers", IaEfeitos.Worker),
        })
        {
            string p = Path.Combine(raiz, f);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllBytes(p, [0]);
        }
        return raiz;
    }

    [Fact]
    public async Task EfeitoDaIaViraOVagDosSonsDoPs2()
    {
        Assert.True(IaEfeitos.EhPs2(_projeto));
        var ia = new IaEfeitos(RepoFalso(), new IaExecutorFalso());
        EfeitoGerado r = await ia.GerarAsync(_projeto, "trovao", new PedidoEfeito("distant thunder rumble", 2.0));
        Assert.True(r.Ok, r.Mensagem);
        Assert.Null(r.Amostra); // no PS2 não há a aba Sons do PS1: o som vai direto para assets/sons
        Assert.Equal(Path.Combine(_projeto, "assets", "sons", "trovao.vag"), r.Vag);
        Assert.True(File.Exists(Path.Combine(_projeto, "assets", "sons_ia", "trovao.wav")));
        byte[] v = File.ReadAllBytes(r.Vag!);
        Assert.Equal("VAGp"u8.ToArray(), v[..4]);
        Assert.Equal((uint)Ps2Projeto.TaxaEfeitos, BinaryPrimitives.ReadUInt32BigEndian(v.AsSpan(16)));
        // 2 s mono na taxa dos efeitos: 28 amostras por bloco de 16 bytes (mais o cabeçalho de 48)
        int amostras = (v.Length - 48) / 16 * 28;
        Assert.InRange(amostras, Ps2Projeto.TaxaEfeitos * 2 - 28, Ps2Projeto.TaxaEfeitos * 2 + 28 * 4);
        Assert.Contains("ps2.som(\"sons/trovao\")", r.Mensagem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sf3dNoPs2DaUvETexturaNoLadoDoPs2()
    {
        var x = new IaExecutorFalso();
        IaFerramentas f = IaFerramentas.DoRepositorio(Raiz.Repo());
        f.MotorModelagemForcado = "sf3d";
        var orq = new IaOrquestrador(_projeto, f, x);
        Assert.True(orq.Perfil.EhPs2);
        IaObjeto o = await orq.IdearAsync("um baú de madeira", 5);
        await orq.ImagensAsync(o);
        await orq.ModelarAsync(o);
        IaTipoRegra regra = orq.RegraDe(o);
        Assert.Equal("sf3d", o.MotorModelagem);
        Assert.InRange(o.Faces, 8, regra.MaxFaces);
        SceneMesh m = Assert.Single(orq.Montar(o)).Mesh; // no PS2 a montagem só lê a malha (o build leva)
        Assert.All(m.Triangles, t => Assert.NotNull(t.Uv));
        using var tex = SkiaSharp.SKBitmap.Decode(Path.Combine(orq.PastaDo(o), o.Textura));
        Assert.Equal((regra.TexturaLado, regra.TexturaLado), (tex.Width, tex.Height));
        Assert.True(tex.Pixels.Select(p => (uint)p).Distinct().Count() <= orq.Perfil.Cores);
        Assert.InRange(m.Positions.Max(p => p.Y) - m.Positions.Min(p => p.Y), o.AlturaMetros * 0.98f, o.AlturaMetros * 1.02f);
        Assert.All(m.Triangles, t => Assert.True(new[] { t.Uv!.Value.A, t.Uv.Value.B, t.Uv.Value.C }.All(u => u.X is >= 0 and <= 1 && u.Y is >= 0 and <= 1)));
    }

    /// <summary>
    /// O 3º motor de modelagem, o Hunyuan3D-2mini (DT-140): só escolhido à mão (o automático continua o Stable Fast 3D ou o
    /// TripoSR), roda no Python da AMD com a malha em JSON, e a forma sem cor sai com a cor da imagem (pelo Studio) e
    /// reduzida no limite do tipo.
    /// </summary>
    [Fact]
    public async Task HunyuanNoPs2DaAFormaComACorDaImagem()
    {
        var x = new IaExecutorFalso();
        IaFerramentas f = IaFerramentas.DoRepositorio(Raiz.Repo());
        Assert.NotEqual("hunyuan", f.MotorModelagem); // nunca no automático
        f.MotorModelagemForcado = "hunyuan";
        Assert.Equal("hunyuan", f.MotorModelagem);
        IaEtapaStatus st = f.Status().Single(e => e.Etapa == IaEtapa.Modelagem);
        Assert.True(st.Pronta || st.Detalhe.Contains("hunyuan3d", StringComparison.Ordinal), st.Detalhe);
        var orq = new IaOrquestrador(_projeto, f, x);
        IaObjeto o = await orq.IdearAsync("um baú de madeira", 5);
        await orq.ImagensAsync(o);
        await orq.ModelarAsync(o);
        Assert.Equal("hunyuan", o.MotorModelagem);
        var (programa, args) = x.Chamadas.Single(c => c.Args.Count > 0 && Path.GetFileName(c.Args[0]) == "hunyuan_forma.py");
        Assert.Equal(f.PythonRocm, programa);
        Assert.Contains("--json", args);
        IaTipoRegra regra = orq.RegraDe(o);
        Assert.InRange(o.Faces, 8, regra.MaxFaces);
        SceneMesh m = Assert.Single(orq.Montar(o)).Mesh;
        // a cor veio da imagem (o falso pinta um círculo em gradiente no fundo branco): não é o cinza de quem não tem cor
        var cores = m.Triangles.Select(t => (t.R, t.G, t.B)).ToList();
        Assert.DoesNotContain(cores, c => c == (180, 180, 180));
        Assert.True(cores.Distinct().Count() > 10, $"só {cores.Distinct().Count()} cores");
        Assert.DoesNotContain(cores, c => c.R > 240 && c.G > 240 && c.B > 240); // o fundo branco não pinta a malha
        Assert.InRange(m.Positions.Max(p => p.Y) - m.Positions.Min(p => p.Y), o.AlturaMetros * 0.98f, o.AlturaMetros * 1.02f);
    }

    [Fact]
    public void CoresPelaVistaPintaAFrenteEOsLados()
    {
        // um quadrado de frente para a câmera (no eixo do trabalhador: a frente em +X) e um de costas, ligados pela borda
        float[] p = [0.1f, 0, -0.5f, 0.1f, 0, 0.5f, 0.1f, 1, 0.5f, 0.1f, 1, -0.5f, -0.1f, 0, -0.5f, -0.1f, 1, -0.5f];
        int[] f = [0, 2, 1, 0, 3, 2, 0, 5, 3, 0, 4, 5]; // a frente com a normal para a câmera
        using var bmp = new SkiaSharp.SKBitmap(64, 64);
        bmp.Erase(SkiaSharp.SKColors.White);
        using (var cv = new SkiaSharp.SKCanvas(bmp))
        {
            using var vermelho = new SkiaSharp.SKPaint { Color = new SkiaSharp.SKColor(200, 30, 30) };
            using var azul = new SkiaSharp.SKPaint { Color = new SkiaSharp.SKColor(30, 30, 200) };
            cv.DrawRect(16, 16, 16, 32, vermelho); // a esquerda da imagem
            cv.DrawRect(32, 16, 16, 32, azul);     // a direita
        }
        using SkiaSharp.SKData d = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        byte[] c = IaHumano.CoresPelaVista(p, f, d.ToArray());
        Assert.Equal(p.Length, c.Length);
        // o canto em +Z (o lado esquerdo da imagem, como o TripoSR grava) é vermelho; o em -Z, azul
        Assert.True(c[1 * 3] > 150 && c[1 * 3 + 2] < 80, $"+Z: {c[3]},{c[4]},{c[5]}");
        Assert.True(c[0 * 3 + 2] > 150 && c[0] < 80, $"-Z: {c[0]},{c[1]},{c[2]}");
        // os 2 de trás (a câmera não vê) pegam a cor do vizinho pintado
        Assert.True(c[4 * 3 + 2] > 150 && c[5 * 3 + 2] > 150);
    }
}
