using System.Numerics;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Captura;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O tratamento do PC para a captura (itens 36a, 36b e 36c do Anexo C): a paleta pelo CIELAB com o Floyd–Steinberg, o
/// mapa dos 33 pontos do MediaPipe para os 32 da árvore, o filtro 1€ e o pé travado com o IK de 2 ossos.
/// </summary>
public sealed class Ps2CapturaTests
{
    [Fact]
    public void LabMatchesTheReferenceValues()
    {
        var w = Ps2Paleta.Lab(new RgbaColor(255, 255, 255, 255));
        Assert.InRange(w.L, 99.99, 100.01);
        Assert.InRange(Math.Abs(w.A) + Math.Abs(w.B), 0, 0.01);
        var r = Ps2Paleta.Lab(new RgbaColor(255, 0, 0, 255)); // o vermelho puro do sRGB: (53,24, 80,09, 67,20)
        Assert.InRange(r.L, 53.2, 53.3);
        Assert.InRange(r.A, 80.0, 80.2);
        Assert.InRange(r.B, 67.1, 67.3);
    }

    [Fact]
    public void LabPaletteKeepsTheLimitAndFloydRemovesTheBanding()
    {
        // um degradê suave de 64x64 (azul para laranja) em 16 cores
        const int n = 64;
        var px = new RgbaColor[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                px[y * n + x] = new RgbaColor((byte)(20 + 3 * x), (byte)(40 + 2 * y), (byte)(200 - 2 * x), 255);
        RgbaColor[] pal = Ps2Paleta.PaletaLab(px, 16);
        Assert.InRange(pal.Length, 2, 16);
        RgbaColor[] seco = Ps2Paleta.Aplicar(px, n, n, pal, floyd: false), fs = Ps2Paleta.Aplicar(px, n, n, pal, floyd: true);
        Assert.True(fs.Select(c => (c.R, c.G, c.B)).Distinct().Count() <= 16);
        // o erro da média de cada bloco 4x4 (o que o olho vê de longe): o Floyd fica bem mais perto do original
        double Erro(RgbaColor[] img)
        {
            double e = 0;
            for (int by = 0; by < n; by += 4)
                for (int bx = 0; bx < n; bx += 4)
                {
                    double r = 0, g = 0, b = 0, ro = 0, go = 0, bo = 0;
                    for (int y = by; y < by + 4; y++)
                        for (int x = bx; x < bx + 4; x++)
                        {
                            RgbaColor c = img[y * n + x], o = px[y * n + x];
                            r += c.R; g += c.G; b += c.B; ro += o.R; go += o.G; bo += o.B;
                        }
                    e += Math.Abs(r - ro) + Math.Abs(g - go) + Math.Abs(b - bo);
                }
            return e;
        }
        Assert.True(Erro(fs) < 0.75 * Erro(seco), $"Floyd {Erro(fs):0} contra {Erro(seco):0}"); // medido: ~40% menos
        // o mesmo resultado a cada vez (a semente fixa)
        Assert.Equal(pal.Select(c => (c.R, c.G, c.B)), Ps2Paleta.PaletaLab(px, 16).Select(c => (c.R, c.G, c.B)));
    }

    [Fact]
    public void MediaPipeBecomesThe32PointTree()
    {
        var mp = new List<(Vector3, float)>();
        for (int i = 0; i < 33; i++) mp.Add((new Vector3(i, 2 * i, 0), 0.9f));
        mp[23] = (new Vector3(-0.1f, 1.0f, 0), 0.8f);
        mp[24] = (new Vector3(0.1f, 1.0f, 0), 0.95f);
        mp[11] = (new Vector3(-0.2f, 1.6f, 0), 0.9f);
        mp[12] = (new Vector3(0.2f, 1.6f, 0), 0.9f);
        var e = Esqueleto32.DeMediaPipe(mp);
        Assert.Equal(32, e.Length);
        Assert.Equal(new Vector3(0, 1.0f, 0), e[0].P);  // a pelvis no meio dos quadris
        Assert.Equal(0.8f, e[0].Vis);                    // a menor visibilidade dos dois
        Assert.Equal(new Vector3(0, 1.6f, 0), e[3].P);  // o pescoço no meio dos ombros
        Assert.Equal(1.2f, e[1].P.Y, 4);                 // a coluna a 1/3 do caminho
        Assert.Equal(1.4f, e[2].P.Y, 4);
        Assert.Equal(mp[0].Item1, e[27].P);              // o nariz
        Assert.Equal(mp[31].Item1, e[21].P);             // a ponta do pé esquerdo
        Assert.Equal(32, Esqueleto32.Pai.Length);
        Assert.Equal(-1, Esqueleto32.Pai[0]);
    }

    [Fact]
    public void OneEuroCutsTheJitterButFollowsTheFastMove()
    {
        var rng = new Random(7);
        var f = new FiltroUmEuro(minCorte: 1.0f, beta: 0.5f);
        const float te = 1.0f / 30.0f;
        // parado com tremor de ±1 cm: a variação cai a menos de 1/4
        double cru = 0, filtrado = 0;
        float ant = 0, antF = 0;
        for (int i = 0; i < 300; i++)
        {
            float x = 1.0f + (float)(rng.NextDouble() - 0.5) * 0.02f, y = f.Filtrar(x, te);
            if (i > 30)
            {
                cru += Math.Abs(x - ant);
                filtrado += Math.Abs(y - antF);
            }
            ant = x;
            antF = y;
        }
        Assert.True(filtrado < 0.25 * cru, $"{filtrado:0.000} contra {cru:0.000}");
        // um salto de 1 m: o filtro chega a 90% em poucos quadros (o corte sobe com a velocidade)
        int quadros = 0;
        float v = 0;
        while (v < 1.9f && quadros < 100)
        {
            v = f.Filtrar(2.0f, te);
            quadros++;
        }
        Assert.True(quadros <= 8, $"chegou em {quadros} quadros");
        // o quatérnio sai normalizado e no mesmo hemisfério, mesmo com o sinal trocado na entrada
        var fq = new FiltroUmEuroPonto(canais: 4);
        Quaternion a = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.3f), b = new(-a.X, -a.Y, -a.Z, -a.W);
        Quaternion qa = fq.Filtrar(a, te), qb = fq.Filtrar(b, te);
        Assert.InRange(qb.Length(), 0.9999f, 1.0001f);
        Assert.True(Quaternion.Dot(qa, qb) > 0.999f);
    }

    [Fact]
    public void FootLockStopsTheSkatingAndKeepsTheBones()
    {
        // 40 quadros: o tornozelo esquerdo no chão "patinando" 2 cm por quadro para a frente (abaixo do limiar de velocidade
        // não: 0,6 m/s); com velocidade baixa (1 mm por quadro) ele é apoio e tem de ficar parado
        var quadros = new List<Vector3[]>();
        for (int f = 0; f < 40; f++)
        {
            var q = new Vector3[32];
            q[18] = new Vector3(-0.1f, 0.9f, 0.002f * f);                // o quadril anda
            q[19] = new Vector3(-0.1f, 0.48f, 0.05f + 0.002f * f);       // o joelho para a frente
            q[20] = new Vector3(-0.1f, 0.05f, 0.001f * f);               // o tornozelo escorrega 1 mm por quadro (3 cm/s)
            q[21] = q[20] + new Vector3(0, -0.04f, 0.12f);
            q[22] = new Vector3(0.1f, 0.9f, 0); q[23] = new Vector3(0.1f, 0.48f, 0.05f); q[24] = new Vector3(0.1f, 0.5f, 0.2f); // a direita no ar
            q[25] = q[24] + new Vector3(0, -0.04f, 0.12f);
            quadros.Add(q);
        }
        var (o, travados) = PeTravado.Aplicar(quadros);
        Assert.True(travados >= 38, $"{travados} quadros travados");
        float l1 = (quadros[0][19] - quadros[0][18]).Length(), l2 = (quadros[0][20] - quadros[0][19]).Length();
        for (int f = 1; f < 40; f++)
        {
            Assert.True((o[f][20] - o[1][20]).Length() < 1e-4f, $"o pé andou no quadro {f}");                  // parado
            Assert.InRange((o[f][19] - o[f][18]).Length(), l1 - 1e-3f, l1 + 1e-3f);                         // o fêmur
            Assert.InRange((o[f][20] - o[f][19]).Length(), (quadros[f][20] - quadros[f][19]).Length() - 1e-3f, (quadros[f][20] - quadros[f][19]).Length() + 1e-3f);
            Assert.True(o[f][19].Z > o[f][18].Z - 0.01f, "o joelho dobrou para trás");
        }
        Assert.Equal(quadros[20][24], o[20][24]); // a perna no ar não muda
        _ = l2;
        // o limite da junta: um joelho que passou para trás volta para a frente com os mesmos comprimentos
        Vector3 qd = new(0, 1, 0), jo = new(0, 0.5f, -0.1f), to = new(0, 0, 0);
        Vector3 certo = PeTravado.SemDobrarParaTras(qd, jo, to, Vector3.UnitZ);
        Assert.True(certo.Z > 0);
        Assert.Equal((jo - qd).Length(), (certo - qd).Length(), 4);
        Assert.Equal((to - jo).Length(), (to - certo).Length(), 4);
    }
}
