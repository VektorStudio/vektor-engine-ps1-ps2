using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O relevo do terreno pela IA (Ps2Relevo + tools/ia_workers/relevo_depth.py, Depth-Anything V2 Small): o mapa de altura
/// vai para assets/terreno/altura.png só quando o trabalhador diz que deu certo, e o modelo de verdade (quando está em
/// tools/ia/modelos) tira de uma imagem com morros um mapa que o Ps2Terreno transforma em terreno.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2RelevoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2relevo_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2RelevoTests() => Directory.CreateDirectory(_dir);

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

    /// <summary>O Python de mentira: escreve um PNG cinza no --saida e responde a linha JSON (ou falha).</summary>
    private sealed class PythonFalso(bool ok) : IIaExecutor
    {
        public List<IReadOnlyList<string>> Chamadas { get; } = [];

        public Task<IaExecucao> RodarAsync(string programa, IReadOnlyList<string> argumentos, IReadOnlyDictionary<string, string>? ambiente, TimeSpan limite,
            CancellationToken cancelar, Action<string>? linha = null)
        {
            Chamadas.Add(argumentos);
            if (!ok) return Task.FromResult(new IaExecucao(2, "{\"ok\": false, \"erro\": \"falta o modelo\"}", "", false));
            string saida = argumentos[argumentos.ToList().IndexOf("--saida") + 1];
            using (var bmp = new SKBitmap(8, 8))
            {
                bmp.Erase(new SKColor(128, 128, 128));
                using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(saida, png.ToArray());
            }
            return Task.FromResult(new IaExecucao(0, "carregando\n{\"ok\": true, \"min\": 0.0, \"max\": 1.0, \"segundos\": 0.5}\n", "", false));
        }
    }

    private string Foto()
    {
        // dois morros escuros num céu claro: a rede vê os morros mais perto que o céu
        using var bmp = new SKBitmap(320, 240);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(new SKColor(90, 140, 200));
            using var p1 = new SKPaint { Color = new SKColor(110, 90, 60) };
            using var p2 = new SKPaint { Color = new SKColor(60, 120, 40) };
            var a = new SKPath();
            a.MoveTo(0, 240);
            a.LineTo(120, 80);
            a.LineTo(220, 240);
            a.Close();
            c.DrawPath(a, p1);
            c.DrawRect(0, 200, 320, 40, p2);
        }
        string arq = Path.Combine(_dir, "foto.png");
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(arq, png.ToArray());
        return arq;
    }

    [Fact]
    public async Task TheHeightmapIsOnlyReplacedWhenTheWorkerSucceeds()
    {
        var ia = new Ps2Relevo(Raiz.Repo(), new PythonFalso(true));
        if (ia.Falta().Count > 0) return; // sem o Python da Produção IA: o relevo diz o que falta
        string proj = Path.Combine(_dir, "proj");
        Ps2RelevoGerado r = await ia.GerarAsync(Foto(), proj, inverter: true, lado: 64);
        Assert.True(r.Ok, r.Mensagem);
        Assert.Equal(Path.Combine(proj, "assets", "terreno", "altura.png"), r.Arquivo);
        Assert.True(File.Exists(r.Arquivo));
        Assert.False(File.Exists(r.Arquivo + ".novo.png"));

        // o trabalhador falhou: o mapa que estava lá fica
        byte[] antes = File.ReadAllBytes(r.Arquivo!);
        var falso = new PythonFalso(false);
        Ps2RelevoGerado r2 = await new Ps2Relevo(Raiz.Repo(), falso).GerarAsync(Foto(), proj);
        Assert.False(r2.Ok);
        Assert.Contains("falta o modelo", r2.Mensagem, StringComparison.Ordinal);
        Assert.Equal(antes, File.ReadAllBytes(r.Arquivo!));
        // os argumentos: o trabalhador, a foto, o --inverter só quando pedido
        Assert.DoesNotContain("--inverter", falso.Chamadas[0]);
        Assert.EndsWith("relevo_depth.py", falso.Chamadas[0][0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task RealModelMakesAHeightmapThatBecomesTerrain()
    {
        var ia = new Ps2Relevo(Raiz.Repo(), new IaExecutorProcesso());
        if (ia.Falta().Count > 0) return; // sem o modelo baixado: tools/ia/baixar_modelos.sh
        string proj = Path.Combine(_dir, "real");
        Directory.CreateDirectory(Path.Combine(proj, "src"));
        Ps2Projeto.Salvar(proj, new Ps2ProjetoInfo { TerrenoLado = 33, TerrenoTamanho = 32, TerrenoAltura = 6 });
        Ps2RelevoGerado r = await ia.GerarAsync(Foto(), proj, lado: 128);
        Assert.True(r.Ok, r.Mensagem);
        using (SKBitmap b = SKBitmap.Decode(r.Arquivo)!)
        {
            Assert.Equal((128, 128), (b.Width, b.Height));
            // o mapa vai de preto a branco (esticado) e o morro (perto) é mais claro que o céu (longe)
            int morro = b.GetPixel(48, 96).Red, ceu = b.GetPixel(120, 8).Red;
            Assert.True(morro > ceu + 40, $"morro {morro}, céu {ceu}");
        }
        var problemas = new List<string>();
        Ps2TerrenoDados d = Ps2Terreno.Ler(proj, problemas)!;
        Assert.Empty(problemas);
        Assert.Equal(33, d.Lado);
        Assert.InRange(d.Altura.Max(), 5.0f, 6.0f);
    }
}
