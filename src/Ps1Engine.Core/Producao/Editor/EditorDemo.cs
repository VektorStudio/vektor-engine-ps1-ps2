using System.Numerics;
using SkiaSharp;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>
/// O personagem de demonstração do editor (item 53): o Humano pronto do Studio editado por todas as partes do 53 (o
/// rosto subdividido, as cores assadas numa textura com a paleta por faixas, o cabelo, o cavanhaque, a espada na mão, o
/// bíceps engrossado nos dois lados e duas expressões), e as variações de cor. É o que os gates rodam nos emuladores
/// (<c>ps1cli editor demo</c>) e o que a aba do editor abre quando não há personagem.
/// </summary>
public static class EditorDemo
{
    public static readonly Vector3 CorCabelo = new(0.22f, 0.13f, 0.07f);

    /// <summary>O herói editado.</summary>
    public static PersonagemEditavel Heroi()
    {
        PersonagemEditavel p = PersonagemEditavel.DePronto("Humano");
        p.Nome = "heroi_editado";
        MalhaOps.Aplicar(p, [new OperacaoMalha("subdividir", "Cabeça"), new OperacaoMalha("subdividir", "Cabeça")]);
        Aparencia.PorSobrancelhas(p, "grossa", CorCabelo);
        AssarCores(p, 64);
        p.FaixasPelasPartes();
        Aparencia.PorCabelo(p, "curto", 0.1f, 1.1f, CorCabelo);
        Aparencia.PorBarba(p, "cavanhaque", CorCabelo);
        var (pos, tris) = Caixa(new Vector3(0.03f, 0.75f, 0.06f));
        Encaixes.Prender(p, "Espada", "MãoD", pos, tris, [.. tris.Select(_ => new Vector3(0.62f, 0.62f, 0.68f))]);
        MalhaOps.Aplicar(p, [new OperacaoMalha("engrossar", "BícepsE", 1.3f), new OperacaoMalha("espelhar")]);
        Expressoes.Criar(p, "boca aberta", Expressoes.Prontas["boca aberta"]);
        Expressoes.Criar(p, "sorriso", Expressoes.Prontas["sorriso"]);
        p.Mudou();
        return p;
    }

    /// <summary>As 3 variações de cor da demonstração (o cabelo loiro; a roupa vermelha e a pele morena; a calça azul).</summary>
    public static List<IReadOnlyDictionary<FaixaCor, Vector3>> Variacoes() =>
    [
        new Dictionary<FaixaCor, Vector3> { [FaixaCor.Cabelo] = new(0.85f, 0.75f, 0.35f) },
        new Dictionary<FaixaCor, Vector3> { [FaixaCor.Roupa1] = new(0.65f, 0.12f, 0.1f), [FaixaCor.Pele] = new(0.45f, 0.3f, 0.2f) },
        new Dictionary<FaixaCor, Vector3> { [FaixaCor.Roupa2] = new(0.12f, 0.25f, 0.6f) },
    ];

    /// <summary>Uma caixa de lados <paramref name="s"/> com o meio na origem (12 triângulos, virados para fora).</summary>
    public static (List<Vector3>, List<(int, int, int)>) Caixa(Vector3 s)
    {
        var pos = new List<Vector3>();
        for (int i = 0; i < 8; i++) pos.Add(new Vector3((i & 1) != 0 ? s.X / 2 : -s.X / 2, (i & 2) != 0 ? s.Y / 2 : -s.Y / 2, (i & 4) != 0 ? s.Z / 2 : -s.Z / 2));
        List<(int, int, int)> tris = [(0, 2, 1), (1, 2, 3), (4, 5, 6), (5, 7, 6), (0, 1, 4), (1, 5, 4), (2, 6, 3), (3, 6, 7), (0, 4, 2), (2, 4, 6), (1, 3, 5), (3, 7, 5)];
        return (pos, tris);
    }

    /// <summary>
    /// Assa as cores dos triângulos numa textura de <paramref name="lado"/> (53f, para os personagens sem textura, como
    /// os prontos do Studio): cada cor (até um bloco de 4×4 texels por cor, juntando as parecidas pelo corte da mediana)
    /// e o S,T dos 3 cantos de cada triângulo no meio do bloco dela. A partir daí a cor de cada faixa troca pela paleta.
    /// </summary>
    public static void AssarCores(PersonagemEditavel p, int lado = 64)
    {
        if (p.Textura != null) return;
        int blocos = lado / 4 * (lado / 4) - 1; // o último bloco fica para o branco do canto
        Vector3[] cores = [.. Enumerable.Range(0, p.Tris.Count).Select(p.CorDoTri)];
        List<Vector3> pal = PaletaFaixas.Mediana(cores, Math.Min(blocos, 200));
        using var bmp = new SKBitmap(lado, lado);
        bmp.Erase(SKColors.White);
        var meio = new Vector2[pal.Count];
        for (int k = 0; k < pal.Count; k++)
        {
            int bx = k % (lado / 4) * 4, by = k / (lado / 4) * 4;
            Vector3 c = Vector3.Clamp(pal[k], Vector3.Zero, Vector3.One) * 255;
            for (int y = by; y < by + 4; y++)
                for (int x = bx; x < bx + 4; x++) bmp.SetPixel(x, y, new SKColor((byte)c.X, (byte)c.Y, (byte)c.Z));
            meio[k] = new Vector2((bx + 2f) / lado, (by + 2f) / lado);
        }
        for (int t = 0; t < p.Tris.Count; t++)
        {
            int m = 0;
            float dm = float.MaxValue;
            for (int k = 0; k < pal.Count; k++)
            {
                float d = Vector3.DistanceSquared(cores[t], pal[k]);
                if (d < dm)
                {
                    dm = d;
                    m = k;
                }
            }
            p.St[t] = [meio[m], meio[m], meio[m]];
        }
        using SKImage im = SKImage.FromBitmap(bmp);
        using SKData dd = im.Encode(SKEncodedImageFormat.Png, 100);
        p.Textura = dd.ToArray();
        p.TexturaMudou();
    }
}
