using System.Numerics;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.MathFix;
using Ps1Engine.Core.Ps2.Captura;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A matemática do Filme 3D (item 54a, comum ao PS1 e ao PS2). Cada teste também roda a versão errada do código que o
/// usuário colou (a lista dos 18 erros) e confere que ela reprovaria: um teste que passa com a conta errada não prova nada.
/// </summary>
public sealed class Filme3dMatematicaTests
{
    // uma lente de celular com distorção forte (barril), numa foto de 4000 x 3000: os números são do teste, não de um aparelho
    private static readonly Lente Celular = new(3000, 3000, 2000, 1500, K1: -0.28, K2: 0.09, K3: -0.012, P1: 0.0012, P2: -0.0008);

    [Fact]
    public void BrownConradyInversoVoltaNoPontoDaBorda()
    {
        // o canto da foto (onde a distorção é maior): o ponto real, o pixel que a câmera mede e a correção
        double xr = (3990 - 2000) / 3000.0, yr = (2990 - 1500) / 3000.0;
        var (u, v) = Celular.PixelDistorcido(xr, yr);
        Assert.True(Math.Abs(u - 3990) > 50, $"a lente do teste quase não distorce na borda ({u:F1})");
        var (x, y, ok) = Celular.CorrigirPixel(u, v);
        Assert.True(ok);
        Assert.InRange(Math.Abs(x * 3000 + 2000 - 3990) + Math.Abs(y * 3000 + 1500 - 2990), 0, 1e-6); // menos de um milionésimo de pixel

        // a versão errada (o BackProjectPixelTo3D colado): aplica a fórmula direta no pixel medido
        var (xe, ye) = Celular.Distorcer((u - 2000) / 3000.0, (v - 1500) / 3000.0);
        Assert.True(Math.Abs(xe * 3000 + 2000 - 3990) > 50, "a fórmula direta no pixel medido devia errar feio na borda");

        // no ponto principal a distorção é zero: por isso o teste colado (só em cx, cy) passava com a conta errada
        var (x0, y0) = Celular.Distorcer(0, 0);
        Assert.Equal(0, x0);
        Assert.Equal(0, y0);
    }

    [Fact]
    public void BrownConradyInversoNaFotoInteira()
    {
        double pior = 0;
        for (int py = 0; py <= 3000; py += 250)
            for (int px = 0; px <= 4000; px += 250)
            {
                double xr = (px - 2000) / 3000.0, yr = (py - 1500) / 3000.0;
                var (u, v) = Celular.PixelDistorcido(xr, yr);
                var (x, y, ok) = Celular.CorrigirPixel(u, v);
                Assert.True(ok, $"não convergiu em ({px}, {py})");
                pior = Math.Max(pior, Math.Abs(x - xr) + Math.Abs(y - yr));
            }
        Assert.InRange(pior * 3000, 0, 1e-6);
    }

    [Fact]
    public void VoltaAo3DUsaOZDaAlturaDoAtor()
    {
        // um ator de 1,62 m (do tornozelo à orelha, no corpo Anny dele) a 3,4 m da câmera ocupa fy·1,62/3,4 pixels
        double z = 3.4, alturaPx = 3000 * 1.62 / z;
        double zMedido = Escala.ProfundidadePelaAltura(3000, 1.62, alturaPx);
        Assert.InRange(zMedido, 3.4 - 1e-9, 3.4 + 1e-9);
        // um ponto real (0,4; −0,7; 3,4) visto pela lente com distorção volta ao lugar
        var (u, v) = Celular.PixelDistorcido(0.4 / z, -0.7 / z);
        var (p, ok) = Celular.VoltarAo3D(u, v, zMedido);
        Assert.True(ok);
        Assert.InRange(Vector3.Distance(p, new Vector3(0.4f, -0.7f, 3.4f)), 0, 1e-5f);
    }

    [Fact]
    public void EscalaPeloCorpoDeReferencia()
    {
        Vector3[] anny = Pose(1.0f, 0);
        // o MediaPipe deu a mesma pessoa numa escala própria (0,37), deslocada e com um pouco de ruído nos pontos
        var rnd = new Random(54);
        Vector3[] capturado = [.. anny.Select(p => p * 0.37f + new Vector3(5, -2, 1) + new Vector3((float)rnd.NextDouble(), (float)rnd.NextDouble(), (float)rnd.NextDouble()) * 0.002f)];
        float s = Escala.PorReferencia(capturado, anny);
        Assert.InRange(s, 1 / 0.37f * 0.99f, 1 / 0.37f * 1.01f);
        // pela altura: o Anny ajustado à captura mede 0,6105 na escala dela; o ator disse 1,65 m
        Assert.InRange(Escala.PelaAltura(1.65, 0.6105), 2.7027f - 1e-3f, 2.7027f + 1e-3f);
        Assert.Throws<ArgumentOutOfRangeException>(() => Escala.PelaAltura(1.65, 0));
    }

    [Fact]
    public void GradeDeTempoNaoEscorregaEmUmaHora()
    {
        const int taxa = 48000; // o Galaxy A52s grava a 48.000 Hz
        long umaHora = 3600L * taxa;
        var ntsc = new GradeDeTempo(ModoVideo.Ntsc);
        var pal = new GradeDeTempo(ModoVideo.Pal);
        Assert.Equal(215784, ntsc.QuadroDaAmostra(umaHora, taxa)); // 3600 · 60000/1001 = 215.784,2
        Assert.Equal(180000, pal.QuadroDaAmostra(umaHora, taxa));
        // o quadro e a amostra conferem dos dois lados em qualquer ponto da hora
        for (long q = 1; q <= 215784; q += 7919)
        {
            long a = ntsc.AmostraDoQuadro(q, taxa);
            Assert.Equal(q, ntsc.QuadroDaAmostra(a, taxa));
            Assert.Equal(q - 1, ntsc.QuadroDaAmostra(a - 1, taxa));
        }
        // a versão errada: 60 Hz fixos (amostra / (taxa / 60)) escorrega 216 quadros = 3,6 s na hora
        long errado60 = umaHora / (taxa / 60);
        Assert.Equal(216000, errado60);
        Assert.InRange((errado60 - 215784) / ntsc.QuadrosPorSegundo, 3.5, 3.7);
        // e a taxa errada (44.100 num arquivo de 48.000): o relógio anda 8,8% mais rápido que o som
        long errado441 = ntsc.QuadroDaAmostra(umaHora, 44100);
        Assert.True(errado441 - 215784 > 18000, $"a taxa errada devia escorregar muito ({errado441})");
    }

    [Fact]
    public void ReamostraDe30ParaAGradeDoConsole()
    {
        // um giro de 90°/s em volta do Y, gravado a 30 quadros/s por 10 s (com 3 quadros perdidos no meio)
        static Quaternion Giro(double t) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(t * Math.PI / 2));
        var chaves = Enumerable.Range(0, 301).Where(i => i is not (100 or 101 or 102)).Select(i => (T: i / 30.0, Q: Giro(i / 30.0))).ToList();
        var ntsc = new GradeDeTempo(ModoVideo.Ntsc);
        long n = ntsc.QuadroDaAmostra(10L * 48000, 48000);
        Quaternion[] r = ntsc.Reamostrar(chaves, n);
        float pior = 0;
        for (long q = 0; q < n; q++) pior = MathF.Max(pior, Quaternios.Angulo(r[q], Giro(ntsc.TempoDoQuadro(q))));
        Assert.InRange(pior, 0, 0.002f);
        // a versão errada: o quadro q do console é a chave q/2 (supõe 60 exatos e nenhum quadro perdido)
        float piorErrado = 0;
        for (long q = 0; q < n; q++)
        {
            int k = (int)Math.Min(q / 2, chaves.Count - 1);
            piorErrado = MathF.Max(piorErrado, Quaternios.Angulo(chaves[k].Q, Giro(ntsc.TempoDoQuadro(q))));
        }
        Assert.True(piorErrado > 0.05f, $"a versão errada devia escorregar ({piorErrado})");
    }

    [Fact]
    public void SlerpPeloCaminhoCurtoEPertoDeZero()
    {
        Quaternion a = Quaternion.Identity, b = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 10 * MathF.PI / 180);
        Quaternion menosB = Quaternion.Negate(b); // a mesma rotação, com o sinal trocado
        Quaternion meio = Quaternios.Slerp(a, menosB, 0.5f);
        Assert.InRange(Quaternios.Angulo(meio, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 5 * MathF.PI / 180)), 0, 1e-4f);
        // a versão errada (sem trocar o sinal): o meio do caminho longo, a 175° do certo
        Quaternion errado = SlerpSemCaminhoCurto(a, menosB, 0.5f);
        Assert.True(Quaternios.Angulo(errado, meio) > 3f, "sem o caminho curto o meio devia dar a volta longa");

        // perto de zero: sem NaN e com o comprimento 1 (o SLERP puro divide por sen(Ω) ≈ 0)
        Quaternion c = Quaternion.Normalize(new Quaternion(1e-7f, 0, 0, 1));
        for (float t = 0; t <= 1; t += 0.125f)
        {
            Quaternion q = Quaternios.Slerp(a, c, t);
            Assert.False(float.IsNaN(q.X) || float.IsNaN(q.W));
            Assert.InRange(q.Length(), 0.99999f, 1.00001f);
        }
        Quaternion puro = SlerpSemCaminhoCurto(a, a, 0.5f);
        Assert.True(float.IsNaN(puro.W), "o SLERP puro com os dois iguais devia dar NaN (0/0)");
        // os extremos
        Assert.InRange(Quaternios.Angulo(Quaternios.Slerp(a, b, 0), a), 0, 1e-4f);
        Assert.InRange(Quaternios.Angulo(Quaternios.Slerp(a, b, 1), b), 0, 1e-4f);
    }

    [Fact]
    public void Ps1Q12ArredondaPeloSinalENlerpPeloCaminhoCurto()
    {
        Assert.Equal(-1, Ps1QuatQ12.ToQ12(-0.5 / 4096));
        Assert.Equal(1, Ps1QuatQ12.ToQ12(0.5 / 4096));
        Assert.Equal(0, (int)Math.Floor(-0.5 / 4096 * 4096 + 0.5)); // a fórmula do pedido puxa o −0,5 para 0
        Assert.Equal(short.MaxValue, Ps1QuatQ12.ToQ12(9.0));
        Assert.Equal(short.MinValue, Ps1QuatQ12.ToQ12(-9.0));
        // o caminho curto em Q12: −b é a mesma rotação; o meio fica a 5° (o mesmo que o SLERP em float, a menos de 1/4096)
        Quaternion b = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 10 * MathF.PI / 180);
        var qa = Ps1QuatQ12.Identity;
        var qb = Ps1QuatQ12.FromFloat(-b.W, -b.X, -b.Y, -b.Z);
        var m = Ps1QuatQ12.Nlerp(qa, qb, 2048);
        Quaternion s = Quaternios.Slerp(Quaternion.Identity, b, 0.5f);
        Assert.InRange(Math.Abs(m.W / 4096.0 - s.W) + Math.Abs(m.Y / 4096.0 - s.Y), 0, 2.0 / 4096);
    }

    [Fact]
    public void VerletComPassoFixoNaoDependeDoFps()
    {
        // um rabo de cavalo de 5 pontos, começando na horizontal, cai pela gravidade por 2 s
        Vector3[] repouso = [.. Enumerable.Range(0, 5).Select(i => new Vector3(0, -0.06f * i, 0))];
        Vector3[] inicio = [.. Enumerable.Range(0, 5).Select(i => new Vector3(0.06f * i, 0, 0))];
        Vector3[] Rodar(IEnumerable<double> quadros)
        {
            var c = new CorrenteVerlet(repouso, Vector3.Zero, maxPassosPorQuadro: 8);
            c.Posicionar(inicio);
            foreach (double dt in quadros) c.Avancar(dt, Vector3.Zero, Quaternion.Identity);
            return [.. c.Pontos];
        }
        // 60 fps, 30 fps e um FPS variando de verdade entre 42 e 61 (sempre somando 2 s)
        var rnd = new Random(7);
        var vfr = new List<double>();
        double soma = 0;
        while (soma < 2 - 1e-9)
        {
            double dt = Math.Min(1.0 / (42 + rnd.NextDouble() * 19), 2 - soma);
            vfr.Add(dt);
            soma += dt;
        }
        Assert.InRange(vfr.Select(d => 1 / d).Take(vfr.Count - 1).Min(), 41.9, 47);
        Vector3[] a = Rodar(Enumerable.Repeat(1.0 / 60, 120)), b = Rodar(Enumerable.Repeat(1.0 / 30, 60)), c = Rodar(vfr);
        Assert.InRange(Diferenca(a, b), 0, 1e-5f);
        Assert.InRange(Diferenca(a, c), 0, 1e-5f);
        // a versão errada (o passo é o tempo do quadro): o resultado muda com o FPS
        Vector3[] ea = VerletIngenuo(repouso, inicio, Enumerable.Repeat(1.0 / 60, 120)), ec = VerletIngenuo(repouso, inicio, vfr);
        Assert.True(Diferenca(ea, ec) > 1e-3f, $"sem passo fixo o resultado devia mudar com o FPS ({Diferenca(ea, ec)})");
    }

    [Fact]
    public void VerletComLimiteAguentaOQuadroLento()
    {
        Vector3[] repouso = [.. Enumerable.Range(0, 5).Select(i => new Vector3(0, -0.06f * i, 0))];
        var c = new CorrenteVerlet(repouso, Vector3.Zero, rigidez: 400f);
        // a âncora anda e, no meio, um quadro de meio segundo (o jogo travou carregando)
        double[] quadros = [.. Enumerable.Repeat(1.0 / 60, 30), 0.5, .. Enumerable.Repeat(1.0 / 60, 60)];
        int i = 0;
        foreach (double dt in quadros)
        {
            int passos = c.Avancar(dt, new Vector3(MathF.Sin(i * 0.1f) * 0.3f, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, i * 0.02f));
            Assert.InRange(passos, 0, c.MaxPassosPorQuadro);
            i++;
        }
        Assert.All(c.Pontos, p => Assert.True(float.IsFinite(p.X) && p.Length() < 1f));
        Assert.InRange(c.ErroDosElos(), 0, 0.01f);
        Assert.True(c.PassosDescartados > 0);
        // a versão errada (um passo do tamanho do quadro lento, com a mesma mola): explode
        Vector3[] inicio = [.. Enumerable.Range(0, 5).Select(k => new Vector3(0.06f * k, 0, 0))];
        Vector3[] e = VerletIngenuo(repouso, inicio, [.. Enumerable.Repeat(1.0 / 60, 30), 0.5, .. Enumerable.Repeat(1.0 / 60, 60)], rigidez: 400f, elos: false);
        Assert.True(e.Any(p => !float.IsFinite(p.X) || p.Length() > 10f), "o passo de meio segundo devia explodir a mola");
    }

    [Fact]
    public void RespiracaoSoEntraComPeso()
    {
        Assert.Equal(Vector3.Zero, Respiracao.Deslocamento(1.3, 0.25f, new Vector3(0, 0.01f, 0.005f), 0));
        Assert.Equal(Vector3.Zero, Respiracao.Deslocamento(0, 0.25f, new Vector3(0, 0.01f, 0.005f), 1)); // começa no vazio
        Vector3 cheio = Respiracao.Deslocamento(2.0, 0.25f, new Vector3(0, 0.01f, 0.005f), 1); // meio ciclo de 4 s
        Assert.InRange(cheio.Y, 0.00999f, 0.01001f);
        Assert.InRange(Respiracao.Deslocamento(2.0, 0.25f, new Vector3(0, 0.01f, 0), 0.5f).Y, 0.00499f, 0.00501f);
    }

    [Fact]
    public void CentroDeMassaPelaTabelaCitada()
    {
        Assert.InRange(CentroDeMassa.Tabela.Sum(s => s.Massa), 0.9999, 1.0001);
        Vector3[] pe = Pose(1.0f, 0);
        Vector3 c = CentroDeMassa.Calcular(pe);
        Assert.InRange(c.X, -1e-5f, 1e-5f); // a pose simétrica: o centro no meio
        // levantar o braço direito na horizontal: o centro anda Σ mᵢ·Δcᵢ (braço 0,028 + antebraço 0,016 + mão 0,006)
        Vector3[] braco = Pose(1.0f, 1);
        Vector3 d = CentroDeMassa.Calcular(braco) - c;
        Vector3 esperado = Vector3.Zero;
        foreach (var s in CentroDeMassa.Tabela)
            esperado += (float)s.Massa * (Vector3.Lerp(braco[s.De], braco[s.Ate], (float)s.Centro) - Vector3.Lerp(pe[s.De], pe[s.Ate], (float)s.Centro));
        Assert.InRange(Vector3.Distance(d, esperado), 0, 1e-5f);
        Assert.InRange(d.Y, 0.01f, 0.05f);
        // a versão errada (a média dos 32 pontos, todos com o mesmo peso): o braço levantado anda o centro muito mais
        Vector3 me = Media(braco) - Media(pe);
        Assert.True(MathF.Abs(me.Y - d.Y) > 0.01f, $"a média simples devia dar outro centro ({me.Y} contra {d.Y})");
    }

    [Fact]
    public void OlharPresoAoPontoComLimite()
    {
        Vector3 olho = new(0, 1.6f, 0);
        var (yaw, pitch, lim) = Mira.Olhar(olho, Quaternion.Identity, new Vector3(1, 1.6f, 1), 1.2f, 0.6f);
        Assert.False(lim);
        Assert.InRange(yaw, MathF.PI / 4 - 1e-4f, MathF.PI / 4 + 1e-4f);
        Assert.InRange(pitch, -1e-4f, 1e-4f);
        Vector3 dir = Mira.Direcao(Quaternion.Identity, yaw, pitch);
        Assert.InRange(Vector3.Distance(dir, Vector3.Normalize(new Vector3(1, 0, 1))), 0, 1e-4f);
        // com a cabeça já virada 90° para a direita, o mesmo alvo fica 45° para a esquerda dela
        Quaternion virada = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        var (y2, _, _) = Mira.Olhar(olho, virada, new Vector3(1, 1.6f, 1), 1.2f, 0.6f);
        Assert.InRange(y2, -MathF.PI / 4 - 1e-4f, -MathF.PI / 4 + 1e-4f);
        // atrás da cabeça: limitado
        var (y3, _, l3) = Mira.Olhar(olho, Quaternion.Identity, new Vector3(0.1f, 1.6f, -1), 1.2f, 0.6f);
        Assert.True(l3);
        Assert.Equal(1.2f, y3);
    }

    [Fact]
    public void MaoPresaAoPontoChegaPelaFk()
    {
        Vector3[] p = Pose(1.0f, 0);
        Vector3 ombro = p[12], cotovelo = p[13], pulso = p[14];
        float l1 = (cotovelo - ombro).Length(), l2 = (pulso - cotovelo).Length();
        // a maçaneta fora do plano do braço (na frente e para dentro)
        Vector3 alvo = ombro + new Vector3(-0.15f, -0.25f, 0.35f);
        var (c, w) = Mira.MaoNoPonto(ombro, cotovelo, pulso, alvo);
        Assert.InRange(Vector3.Distance(w, alvo), 0, 0.001f);
        Assert.InRange(MathF.Abs((c - ombro).Length() - l1), 0, 0.001f); // os ossos da pessoa não esticam
        Assert.InRange(MathF.Abs((w - c).Length() - l2), 0, 0.001f);
        // a versão errada (o SolveTwoBoneFootIk colado: gira só em volta de um eixo fixo, sem mirar no alvo)
        Vector3 errado = UmEixoSo(ombro, cotovelo, pulso, alvo);
        Assert.True(Vector3.Distance(errado, alvo) > 0.05f, "girar num eixo só não devia alcançar um alvo fora do plano");
    }

    // ------------------------------------------------------------ apoio: poses e as versões erradas (para reprovar)

    /// <summary>Uma pessoa de pé (Y para cima, de frente para +Z), em metros vezes a escala; braco = 1 levanta o braço direito na horizontal.</summary>
    private static Vector3[] Pose(float s, int braco)
    {
        var p = new Vector3[32];
        p[0] = new(0, 0.95f, 0);
        p[3] = new(0, 1.45f, 0);
        p[1] = Vector3.Lerp(p[0], p[3], 1f / 3);
        p[2] = Vector3.Lerp(p[0], p[3], 2f / 3);
        for (int lado = 0; lado < 2; lado++)
        {
            float sx = lado == 0 ? 1 : -1; // a esquerda da pessoa em +X
            int b = lado == 0 ? 4 : 11;
            p[b] = new(0.09f * sx, 1.45f, 0);
            p[b + 1] = new(0.19f * sx, 1.43f, 0);
            if (lado == 1 && braco == 1)
            {
                p[b + 2] = new(-0.48f, 1.43f, 0);
                p[b + 3] = new(-0.73f, 1.43f, 0);
                p[b + 4] = new(-0.78f, 1.43f, 0);
                p[b + 5] = new(-0.92f, 1.43f, 0);
                p[b + 6] = new(-0.80f, 1.43f, 0.04f);
            }
            else
            {
                p[b + 2] = new(0.21f * sx, 1.14f, 0.02f);
                p[b + 3] = new(0.22f * sx, 0.89f, 0.04f);
                p[b + 4] = new(0.22f * sx, 0.84f, 0.05f);
                p[b + 5] = new(0.22f * sx, 0.72f, 0.06f);
                p[b + 6] = new(0.20f * sx, 0.86f, 0.09f);
            }
            int h = lado == 0 ? 18 : 22;
            p[h] = new(0.09f * sx, 0.93f, 0);
            p[h + 1] = new(0.10f * sx, 0.50f, 0.03f);
            p[h + 2] = new(0.10f * sx, 0.08f, 0);
            p[h + 3] = new(0.11f * sx, 0.02f, 0.17f);
        }
        p[26] = new(0, 1.62f, 0);
        p[27] = new(0, 1.63f, 0.10f);
        p[28] = new(0.03f, 1.66f, 0.08f);
        p[29] = new(0.075f, 1.62f, 0);
        p[30] = new(-0.03f, 1.66f, 0.08f);
        p[31] = new(-0.075f, 1.62f, 0);
        return [.. p.Select(v => v * s)];
    }

    private static Vector3 Media(Vector3[] p) => p.Aggregate(Vector3.Zero, (a, b) => a + b) / p.Length;

    private static float Diferenca(Vector3[] a, Vector3[] b) => a.Zip(b).Max(t => Vector3.Distance(t.First, t.Second));

    private static Quaternion SlerpSemCaminhoCurto(Quaternion a, Quaternion b, float t)
    {
        float th = MathF.Acos(Math.Clamp(Quaternion.Dot(a, b), -1, 1));
        float s = MathF.Sin(th);
        float wa = MathF.Sin((1 - t) * th) / s, wb = MathF.Sin(t * th) / s;
        return new Quaternion(wa * a.X + wb * b.X, wa * a.Y + wb * b.Y, wa * a.Z + wb * b.Z, wa * a.W + wb * b.W);
    }

    /// <summary>O Verlet sem passo fixo nem limite: o passo é o tempo do quadro.</summary>
    private static Vector3[] VerletIngenuo(Vector3[] repouso, Vector3[] inicio, IEnumerable<double> quadros, float rigidez = 20f, bool elos = true)
    {
        Vector3[] x = (Vector3[])inicio.Clone(), antes = (Vector3[])inicio.Clone();
        float[] elo = [.. Enumerable.Range(1, repouso.Length - 1).Select(i => (repouso[i] - repouso[i - 1]).Length())];
        foreach (double dq in quadros)
        {
            float h = (float)dq;
            for (int i = 1; i < x.Length; i++)
            {
                Vector3 a = new Vector3(0, -9.81f, 0) + rigidez * (repouso[i] - x[i]);
                Vector3 n = x[i] + (x[i] - antes[i]) * 0.98f + a * h * h;
                antes[i] = x[i];
                x[i] = n;
            }
            if (!elos) continue;
            for (int it = 0; it < 4; it++)
                for (int i = 1; i < x.Length; i++)
                {
                    Vector3 d = x[i] - x[i - 1];
                    float l = d.Length();
                    if (l < 1e-9f) continue;
                    Vector3 c = d * ((l - elo[i - 1]) / l);
                    if (i == 1) x[i] -= c;
                    else
                    {
                        x[i - 1] += c * 0.5f;
                        x[i] -= c * 0.5f;
                    }
                }
        }
        return x;
    }

    /// <summary>O IK errado: o braço inteiro gira em volta do eixo X do ombro até o pulso ficar na altura do alvo.</summary>
    private static Vector3 UmEixoSo(Vector3 ombro, Vector3 cotovelo, Vector3 pulso, Vector3 alvo)
    {
        Vector3 melhor = pulso;
        float menor = float.MaxValue;
        for (int g = 0; g < 3600; g++)
        {
            var r = Quaternion.CreateFromAxisAngle(Vector3.UnitX, g * MathF.PI / 1800);
            Vector3 w = ombro + Vector3.Transform(pulso - ombro, r);
            float d = Vector3.Distance(w, alvo);
            if (d < menor)
            {
                menor = d;
                melhor = w;
            }
        }
        return melhor;
    }
}
