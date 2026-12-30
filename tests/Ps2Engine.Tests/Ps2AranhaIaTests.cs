using System.Globalization;
using System.Numerics;
using System.Text;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A aranha feita pela IA (DT-127, <see cref="IaAranha"/>). A IA de modelagem vê a aranha de frente e devolve as patas
/// fundidas numa lâmina; aqui a malha da IA é a de um teste com o mesmo defeito (um corpo e uma lâmina larga e fina, pela
/// <see cref="Procedural"/>), e o personagem tem de sair com as 8 patas separadas, cada uma no osso dela e mexendo no andar.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2AranhaIaTests
{
    /// <summary>A "malha da IA" da aranha de frente: o corpo e o abdômen e as patas fundidas numa lâmina, no formato do trabalhador.</summary>
    private static string MalhaFundida()
    {
        var r = new ReceitaSdf
        {
            Celulas = 64,
            Pecas =
            [
                new() { Forma = FormaSdf.Esfera, Pos = [0, 0.45f, 0.08f], Tam = [0.2f], Cor = [40, 35, 35] },
                new() { Forma = FormaSdf.Esfera, Pos = [0, 0.42f, -0.22f], Tam = [0.24f], Suave = 0.05f, Cor = [45, 30, 30] },
                // as patas fundidas: uma lâmina larga e fina, do chão até acima do corpo (os joelhos)
                new() { Forma = FormaSdf.Caixa, Pos = [0, 0.4f, 0], Tam = [0.6f, 0.4f, 0.04f], Cor = [30, 25, 25] },
            ],
        };
        SceneMesh m = Procedural.Malha(r);
        // o Studio (Y para baixo) → a câmera (Y para cima) → o trabalhador (a frente em +X, a esquerda da imagem em +Z)
        var p = new StringBuilder();
        foreach (Vector3 v in m.Positions)
        {
            var cam = new Vector3(v.X, -v.Y, v.Z);
            p.Append(CultureInfo.InvariantCulture, $"{cam.Z},{cam.Y},{-cam.X},");
        }
        var f = new StringBuilder();
        var c = new StringBuilder();
        var cores = new Vector3[m.Positions.Count];
        foreach (MeshTriangle t in m.Triangles)
        {
            // o espelho do Y troca a volta: a frente horária do Studio vira a anti-horária (pela mão direita) do TripoSR
            f.Append(CultureInfo.InvariantCulture, $"{t.I0},{t.I1},{t.I2},");
            foreach (int i in new[] { t.I0, t.I1, t.I2 }) cores[i] = new Vector3(t.R, t.G, t.B);
        }
        foreach (Vector3 k in cores) c.Append(CultureInfo.InvariantCulture, $"{(int)k.X},{(int)k.Y},{(int)k.Z},");
        return $"{{\"positions\":[{p.ToString().TrimEnd(',')}],\"faces\":[{f.ToString().TrimEnd(',')}],\"colors\":[{c.ToString().TrimEnd(',')}]}}";
    }

    /// <summary>A "vista" da IA de imagem: a aranha escura de frente num fundo branco, com listras vermelhas nas patas.</summary>
    private static byte[] Vista()
    {
        using var bmp = new SKBitmap(256, 256);
        using (var g = new SKCanvas(bmp))
        {
            g.Clear(SKColors.White);
            using var preto = new SKPaint { Color = new SKColor(30, 25, 25) };
            using var vermelho = new SKPaint { Color = new SKColor(200, 30, 30) };
            g.DrawRect(16, 60, 224, 180, preto);
            g.DrawOval(128, 120, 50, 45, preto);
            for (int x = 20; x < 230; x += 36) g.DrawRect(x, 70, 14, 100, vermelho);
        }
        using SKData d = bmp.Encode(SKEncodedImageFormat.Png, 100);
        return d.ToArray();
    }

    [Fact]
    public void FusedLegsBecomeEightSeparateLegsThatWalk()
    {
        foreach (int max in new[] { IaHumano.MaxTriangulos, IaHumano.MaxTriangulosAtor })
        {
            IaHumanoResultado r = IaHumano.Fazer(MalhaFundida(), Vista(), IaAranha.Esqueleto, "Aranha", 0.8f, max);
            Assert.Contains("8 patas novas", r.Ajuste, StringComparison.Ordinal);
            Assert.True(r.Ajuste.Contains("listras", StringComparison.Ordinal), r.Ajuste); // a cor das juntas veio do vermelho da vista
            Assert.True(r.Triangulos <= max, $"{r.Triangulos} triângulos (o limite é {max})");
            string glb = Path.Combine(Path.GetTempPath(), "aranha_" + Guid.NewGuid().ToString("N")[..8] + ".glb");
            try
            {
                File.WriteAllBytes(glb, r.Glb);
                var problemas = new List<string>();
                Ps2PersonagemDados d = Ps2Personagem.Ler(glb, problemas) ?? throw new InvalidDataException(string.Join(" ", problemas));
                string[] nomes = [.. d.NomesOssos!];
                // cada um dos 16 ossos das patas manda no tubo dele (pelo menos 2 dos 3 trechos: o começo do fêmur fica dentro do corpo)
                int OssoMaior(int v) => d.Pesos[v][0] >= d.Pesos[v][1] ? d.Ossos[v][0] : d.Ossos[v][1];
                var porOsso = Enumerable.Range(0, d.Pos.Count).GroupBy(OssoMaior).ToDictionary(x => x.Key, x => x.ToList());
                var tibias = new List<int>();
                for (int b = 0; b < nomes.Length; b++)
                {
                    if (!nomes[b].StartsWith("Fêmur", StringComparison.Ordinal) && !nomes[b].StartsWith("Tíbia", StringComparison.Ordinal)) continue;
                    Assert.True(porOsso.TryGetValue(b, out var l) && l.Count >= 2 * IaAranha.Lados * 2 * 3, $"{nomes[b]} manda em {(porOsso.TryGetValue(b, out var q) ? q.Count : 0)} cantos");
                    if (nomes[b].StartsWith("Tíbia", StringComparison.Ordinal)) tibias.Add(b);
                }
                Assert.Equal(8, tibias.Count);
                // as 8 pontas (o canto mais baixo de cada tíbia, parada) ficam separadas umas das outras
                int parado = d.Clipes.FindIndex(c => c.Nome == "parado"), andar = d.Clipes.FindIndex(c => c.Nome == "andar");
                int[] pontas = [.. tibias.Select(b => porOsso[b].MinBy(v => Ps2Personagem.PosicaoNoJogo(d, parado, 0, v).Y))];
                var pp = pontas.Select(v => Ps2Personagem.PosicaoNoJogo(d, parado, 0, v)).ToList();
                for (int i = 0; i < 8; i++)
                    for (int j = i + 1; j < 8; j++)
                        Assert.True(Vector2.Distance(new(pp[i].X, pp[i].Z), new(pp[j].X, pp[j].Z)) > 0.05f, $"as pontas {nomes[tibias[i]]} e {nomes[tibias[j]]} ficaram juntas");
                // no andar cada ponta anda (o passo da aranha pronta) pelo menos 4 cm no chão
                foreach (var (v, b) in pontas.Zip(tibias))
                {
                    var trilha = Enumerable.Range(0, d.Clipes[andar].Quadros.Count).Select(f => Ps2Personagem.PosicaoNoJogo(d, andar, f, v)).ToList();
                    float passo = trilha.Max(a => trilha.Max(c => Vector2.Distance(new(a.X, a.Z), new(c.X, c.Z))));
                    Assert.True(passo > 0.04f, $"a ponta da {nomes[b]} andou só {passo * 100:0.0} cm no andar");
                }
            }
            finally
            {
                File.Delete(glb);
            }
        }
    }

    [Fact]
    public void OtherMonstersKeepTheirMeshUntouched()
    {
        // só a aranha troca as patas: o cão continua com a malha da IA inteira
        IaHumanoResultado r = IaHumano.Fazer(MalhaFundida(), Vista(), "Cão monstro", "Cão", 0.8f, vistaDeLado: false);
        Assert.DoesNotContain("patas novas", r.Ajuste, StringComparison.Ordinal);
    }
}
