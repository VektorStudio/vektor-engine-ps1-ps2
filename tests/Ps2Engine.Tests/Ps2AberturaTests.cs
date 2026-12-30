using System.Text.Json;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A abertura em fases do PS2 (M12 do porte do PS1): o "abertura" do ps2projeto.json lido, conferido e gerado na tabela
/// do abertura_ia.c, com a cor do meio de cada fase para o ABERTURATEST e o struct igual ao do abertura.h.
/// </summary>
public sealed class Ps2AberturaTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2abertura_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static void Png(string arq, int l, int a, SkiaSharp.SKColor fundo, SkiaSharp.SKColor meio)
    {
        using var bmp = new SkiaSharp.SKBitmap(l, a);
        for (int y = 0; y < a; y++)
            for (int x = 0; x < l; x++)
                bmp.SetPixel(x, y, Math.Abs(x - l / 2) < 12 && Math.Abs(y - a / 2) < 12 ? meio : fundo);
        using SkiaSharp.SKData d = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(arq, d.ToArray());
    }

    [Fact]
    public void ReadsThePhasesFromTheProjectJson()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, Ps2ProjetoInfo.FileName),
            """{ "nome": "X", "abertura": [ { "cor": [1, 2, 3], "aparecer": 10, "ficar": 20, "sumir": 5, "curva": "linear" }, { "imagem": "logo" } ], "aberturaSemPular": true }""");
        Ps2ProjetoInfo info = Ps2Projeto.Info(_dir)!;
        Assert.Equal(2, info.Abertura!.Count);
        Assert.Equal("1,2,3", string.Join(",", info.Abertura[0].Cor));
        Assert.Equal(("linear", 10, 20, 5), (info.Abertura[0].Curva, info.Abertura[0].Aparecer, info.Abertura[0].Ficar, info.Abertura[0].Sumir));
        Assert.Equal(("logo", "suave", 30, 90, 30), (info.Abertura[1].Imagem, info.Abertura[1].Curva, info.Abertura[1].Aparecer, info.Abertura[1].Ficar, info.Abertura[1].Sumir));
        Assert.True(info.AberturaSemPular);
        // sem abertura, o campo não é gravado
        Assert.DoesNotContain("abertura", JsonSerializer.Serialize(new Ps2ProjetoInfo(), Json), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsWrongPhases()
    {
        var fases = new List<Ps2FaseAbertura>
        {
            new() { Cor = [0, 0, 300] },
            new() { Ficar = 0 },
            new() { Aparecer = 999 },
            new() { Curva = "rapida" },
            new() { Imagem = "nao_existe" },
            new() { Imagem = "Logo" },
        };
        List<string> p = Ps2Abertura.Conferir(fases, ["logo"]);
        Assert.Equal(5, p.Count);
        Assert.Contains(p, x => x.Contains("fase 1") && x.Contains("cor"));
        Assert.Contains(p, x => x.Contains("fase 2") && x.Contains("ficar"));
        Assert.Contains(p, x => x.Contains("fase 3") && x.Contains("aparecer"));
        Assert.Contains(p, x => x.Contains("fase 4") && x.Contains("curva"));
        Assert.Contains(p, x => x.Contains("fase 5") && x.Contains("nao_existe"));
        Assert.Single(Ps2Abertura.Conferir([.. Enumerable.Repeat(new Ps2FaseAbertura(), 7)], []));
    }

    [Fact]
    public void GeneratesTheTableWithTheCenterColor()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "src"));
        Directory.CreateDirectory(Path.Combine(_dir, Ps2Imagens.Pasta));
        // 300x200 não é potência de 2: vai para o jogo em 288x192 (múltiplos de 16); o meio é laranja
        Png(Path.Combine(_dir, Ps2Imagens.Pasta, "Logo Estudio.png"), 300, 200, new SkiaSharp.SKColor(10, 10, 10), new SkiaSharp.SKColor(220, 140, 40));
        var info = new Ps2ProjetoInfo
        {
            Abertura = [new() { Cor = [40, 90, 160], Curva = "linear" }, new() { Imagem = "Logo Estudio", Aparecer = 0, Ficar = 60, Sumir = 12 }],
        };
        var problemas = new List<string>();
        Assert.True(Ps2Abertura.Gerar(_dir, info, problemas), string.Join("; ", problemas));
        string c = File.ReadAllText(Path.Combine(_dir, "src", "abertura_ia.c"));
        Assert.Contains("{ 0, 40, 90, 160, 0, 30, 90, 30, { 40, 90, 160 }, 0 },", c);
        Assert.Contains("{ \"logo_estudio\", 0, 0, 0, 1, 0, 60, 12, { 220, 140, 40 }, 0 },", c);
        Assert.Contains("const int g_AberturaCount = 2;", c);
        Assert.Contains("const int g_AberturaPular = 1;", c);
        // uma fase errada para o build e não grava
        File.Delete(Path.Combine(_dir, "src", "abertura_ia.c"));
        Assert.False(Ps2Abertura.Gerar(_dir, new Ps2ProjetoInfo { Abertura = [new() { Imagem = "outra" }] }, problemas));
        Assert.Contains(problemas, x => x.StartsWith("ps2projeto.json: abertura, fase 1", StringComparison.Ordinal));
        Assert.False(File.Exists(Path.Combine(_dir, "src", "abertura_ia.c")));
        // sem abertura: a tabela vazia
        Assert.True(Ps2Abertura.Gerar(_dir, new Ps2ProjetoInfo(), problemas));
        Assert.Contains("const int g_AberturaCount = 0;", File.ReadAllText(Path.Combine(_dir, "src", "abertura_ia.c")));
    }

    [Fact]
    public void TheEngineStructHasTheFieldsInTheGeneratedOrder()
    {
        string h = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "abertura.h"));
        int i = h.IndexOf("typedef struct {", StringComparison.Ordinal);
        string s = h[i..h.IndexOf("} Ps2FaseAbertura;", i, StringComparison.Ordinal)];
        string[] ordem = ["const char *imagem", "unsigned char r, g, b", "unsigned char curva", "unsigned short aparecer, ficar, sumir", "unsigned char centro[3]", "unsigned char livre"];
        int pos = 0;
        foreach (string campo in ordem)
        {
            int k = s.IndexOf(campo, pos, StringComparison.Ordinal);
            Assert.True(k >= 0, campo);
            pos = k;
        }
        // o abertura_ia.c padrão da engine é o que o gerador faz sem abertura
        string padrao = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "abertura_ia.c"));
        Assert.Equal(Ps2Abertura.Codigo([], [], true), padrao);
    }
}
