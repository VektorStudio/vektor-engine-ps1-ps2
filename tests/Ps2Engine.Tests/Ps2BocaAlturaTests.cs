using System.Numerics;
using System.Text.Json;
using EngineTests.Comum;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Producao.Editor;
using Ps1Engine.Core.Ps2;
using Xunit;
using Xunit.Abstractions;

namespace Ps2Engine.Tests;

/// <summary>
/// DT-180 (a mandíbula no jogador e nos personagens humanos, para o lip-sync do 52b) e DT-126 (cada ator com a própria
/// altura, a da edição 3D). As contas conferidas por fora: a altura medida pelo skin feito aqui (as matrizes do quadro 0
/// pelos pesos), o osso da mandíbula achado pelo nome na lista dos ossos.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2BocaAlturaTests(ITestOutputHelper output)
{
    private static string Temp() => Path.Combine(Path.GetTempPath(), $"dt180_{Guid.NewGuid():N}.glb");

    /// <summary>A altura no jogo medida à parte: cada vértice levado pelo quadro 0 do 1º clipe com os pesos (255 avos).</summary>
    internal static float AlturaNoJogo(Ps2PersonagemDados d)
    {
        Matrix4x4[] m = d.Clipes[0].Quadros[0];
        float mn = float.MaxValue, mx = float.MinValue;
        for (int v = 0; v < d.Pos.Count; v++)
        {
            Vector3 p = Vector3.Zero;
            for (int k = 0; k < 4; k++)
                if (d.Pesos[v][k] > 0) p += Vector3.Transform(d.Pos[v], m[d.Ossos[v][k]]) * (d.Pesos[v][k] / 255f);
            mn = MathF.Min(mn, p.Y);
            mx = MathF.Max(mx, p.Y);
        }
        return mx - mn;
    }

    /// <summary>
    /// DT-180: o personagem do editor vai para o PS2 com o osso "Mandíbula" (o padrão do editor e da Produção IA), com
    /// vértices do queixo nele; o C do jogador leva o osso + 1 no fim da g_PersIaElf e o bloco do pacote leva em 156. O
    /// personagem pronto (sem o osso) leva 0, e o editor sem extras (a lista vazia) também.
    /// </summary>
    [Fact]
    public void TheEditedCharacterGoesToThePs2WithTheJaw()
    {
        PersonagemEditavel p = Ps2EditorPersonagemTests.Editavel();
        Assert.Equal(["Mandíbula"], ReducaoConsole.ExtrasBoca(p.Edicao));
        var (r, _) = ConstrucaoConsole.Ps2(p);
        string arq = Temp();
        File.WriteAllBytes(arq, r.Glb);
        try
        {
            Ps2PersonagemDados d = Ps2Personagem.Ler(arq, [])!;
            int m = d.NomesOssos!.ToList().IndexOf("Mandíbula");
            output.WriteLine($"{d.NOssos} ossos; a mandíbula é o {m}");
            Assert.True(m >= 0, "o .glb tem o osso Mandíbula");
            Assert.Equal(m, d.Esqueleto!.Mandibula);
            // o queixo: há vértices com peso na mandíbula, todos na cabeça (acima de 75% da altura no bind; o queixo do boneco de teste fica no fundo da caixa da cabeça, a 78%)
            float topo = d.Pos.Max(v => v.Y), chao = d.Pos.Min(v => v.Y);
            var noQueixo = Enumerable.Range(0, d.Pos.Count).Where(v => (d.Ossos[v][0] == m && d.Pesos[v][0] > 0) || (d.Ossos[v][1] == m && d.Pesos[v][1] > 0)).ToList();
            Assert.NotEmpty(noQueixo);
            Assert.All(noQueixo, v => Assert.True(d.Pos[v].Y > chao + 0.75f * (topo - chao), $"vértice {v} da mandíbula em Y = {d.Pos[v].Y}"));
            Assert.Equal(m + 1, Ps2Personagem.Mandibula1(d));
            Assert.Contains($", g_PersIaPaletas, {m + 1} }};", Ps2Personagem.Codigo(d), StringComparison.Ordinal);
            Assert.Equal(m + 1, BitConverter.ToInt32(Ps2Personagem.Bloco(d), 156));
        }
        finally
        {
            File.Delete(arq);
        }
        // sem extras de propósito: os ossos do console, sem a mandíbula
        var (r0, _) = ConstrucaoConsole.Ps2(p, IaHumano.MaxTriangulos, []);
        File.WriteAllBytes(arq, r0.Glb);
        try
        {
            Ps2PersonagemDados d0 = Ps2Personagem.Ler(arq, [])!;
            Assert.DoesNotContain("Mandíbula", d0.NomesOssos!);
            Assert.Equal(0, Ps2Personagem.Mandibula1(d0));
        }
        finally
        {
            File.Delete(arq);
        }
        // o personagem pronto do Studio não tem o osso
        Ps2PersonagemDados pronto = Ps2Personagem.Ler("preset:Humano", [])!;
        Assert.Equal(-1, pronto.Esqueleto!.Mandibula);
        Assert.Equal(0, BitConverter.ToInt32(Ps2Personagem.Bloco(pronto), 156));
        // o cão pronto já tem a mandíbula como osso do console: nada a mais
        Assert.Empty(ReducaoConsole.ExtrasBoca(PersonagemEditavel.DePronto("Cão monstro").Edicao));
    }

    /// <summary>
    /// DT-180: a mandíbula num .glb que já existe (<see cref="GlbMandibula"/>), sem refazer o personagem. A conta à parte:
    /// parada, a mandíbula anda com a cabeça, então a matriz dela é a da cabeça em todos os quadros de todos os clipes; as
    /// posições, os outros ossos e as animações não mudam; o queixo fica na frente e embaixo da cabeça. Duas vezes não pode.
    /// (Os personagens do Farol saíram deste teste em 27/11: o Farol fora dos testes.)
    /// </summary>
    [Fact]
    public void TheJawGoesIntoAnExistingGlbWithoutChangingThePose()
    {
        var (r, _) = ConstrucaoConsole.Ps2(Ps2EditorPersonagemTests.Editavel(), IaHumano.MaxTriangulos, []);
        Conferir(r.Glb, "o boneco do editor sem a mandíbula");
    }

    private void Conferir(byte[] glb, string quem)
    {
        string a = Temp(), b = Temp();
        File.WriteAllBytes(a, glb);
        GlbMandibulaResultado res = GlbMandibula.Adicionar(glb);
        File.WriteAllBytes(b, res.Glb);
        try
        {
            Ps2PersonagemDados d0 = Ps2Personagem.Ler(a, [])!, d1 = Ps2Personagem.Ler(b, [])!;
            output.WriteLine($"{quem}: a mandíbula é o osso {res.Osso} (filha de {res.Cabeca}), {res.Vertices} cantos no queixo");
            Assert.Equal(d0.NOssos + 1, d1.NOssos);
            Assert.Equal(GlbMandibula.Nome, d1.NomesOssos![res.Osso]);
            Assert.Equal(res.Osso, d1.Esqueleto!.Mandibula);
            Assert.Equal(d0.Pos, d1.Pos);
            int cab = d1.NomesOssos.ToList().IndexOf(res.Cabeca);
            float pior = 0;
            for (int c = 0; c < d0.Clipes.Count; c++)
                for (int q = 0; q < d0.Clipes[c].Quadros.Count; q++)
                {
                    Matrix4x4[] m0 = d0.Clipes[c].Quadros[q], m1 = d1.Clipes[c].Quadros[q];
                    for (int o = 0; o < d0.NOssos; o++) pior = MathF.Max(pior, Dif(m0[o], m1[o]));
                    pior = MathF.Max(pior, Dif(m1[cab], m1[res.Osso]));
                }
            output.WriteLine($"  a maior diferença das matrizes (os ossos de antes e a mandíbula contra a cabeça): {pior:0.000000}");
            Assert.True(pior < 1e-4f, $"diferença {pior}");
            // o queixo: os vértices da mandíbula estão na frente e embaixo dos outros da cabeça
            var mand = Enumerable.Range(0, d1.Pos.Count).Where(v => d1.Ossos[v][0] == res.Osso && d1.Pesos[v][0] > 0 || d1.Ossos[v][1] == res.Osso && d1.Pesos[v][1] > 0).ToList();
            var resto = Enumerable.Range(0, d1.Pos.Count).Where(v => d1.Ossos[v][0] == cab && d1.Pesos[v][0] > 127).ToList();
            Assert.NotEmpty(mand);
            Assert.True(mand.Average(v => d1.Pos[v].Y) < resto.Average(v => d1.Pos[v].Y));
            Assert.True(mand.Average(v => d1.Pos[v].Z) > resto.Average(v => d1.Pos[v].Z));
            Assert.Throws<IaException>(() => GlbMandibula.Adicionar(res.Glb));
        }
        finally
        {
            File.Delete(a);
            File.Delete(b);
        }
    }

    private static float Dif(Matrix4x4 x, Matrix4x4 y)
    {
        Matrix4x4 d = x - y;
        return new[] { d.M11, d.M12, d.M13, d.M21, d.M22, d.M23, d.M31, d.M32, d.M33, d.M41, d.M42, d.M43 }.Max(MathF.Abs);
    }

    /// <summary>DT-180: o personagem humano da Produção IA (a esteira com o executor falso) já sai com a mandíbula.</summary>
    [Fact]
    public void TheAiHumanComesWithTheJaw()
    {
        IaHumanoResultado r = IaHumano.Fazer(IaExecutorFalso.MalhaBoneco(), IaExecutorFalso.Imagem(512, false), "Humano", "Boneco", 1.75f);
        string arq = Temp();
        File.WriteAllBytes(arq, r.Glb);
        try
        {
            Ps2PersonagemDados d = Ps2Personagem.Ler(arq, [])!;
            Assert.Contains("Mandíbula", d.NomesOssos!);
            Assert.True(Ps2Personagem.Mandibula1(d) > 0);
        }
        finally
        {
            File.Delete(arq);
        }
    }


    /// <summary>
    /// DT-126: a altura na edição 3D. O personagem de 1,75 m vai para 0,90 m: a malha, as juntas (a da cabeça) e a raiz
    /// das animações encolhem na mesma conta, com os pés no chão; o .glb grava "altura": 0.9; no PS2 o ator fica com
    /// 0,90 m (medido pelo skin do quadro 0) e o jogador continua com 1,70 m.
    /// </summary>
    [Fact]
    public void TheHeightSetInTheEditorGoesToTheActor()
    {
        PersonagemEditavel p = Ps2EditorPersonagemTests.Editavel();
        float h0 = p.Altura;
        IaOsso cab0 = p.Rig.Ossos.First(o => o.Nome == "Cabeça");
        Vector3 raiz0 = p.Rig.Clipes[0].Raiz[0];
        p.MudarAltura(0.9f);
        float k = 0.9f / h0;
        Assert.Equal(0.9f, p.Altura, 3);
        Assert.Equal(0f, p.Pos.Min(v => v.Y), 4);
        Vector3 cab = p.Rig.Ossos.First(o => o.Nome == "Cabeça").Liga.Translation;
        Assert.Equal(cab0.Liga.Translation.Y * k, cab.Y, 3);
        Assert.Equal(raiz0.Y * k, p.Rig.Clipes[0].Raiz[0].Y, 3);
        Assert.Throws<IaException>(() => p.MudarAltura(0.01f));
        var (r, _) = ConstrucaoConsole.Ps2(p);
        string arq = Temp();
        File.WriteAllBytes(arq, r.Glb);
        try
        {
            Assert.Equal(0.9f, Ps2Personagem.AlturaDoGlb(arq)!.Value, 2);
            float ator = AlturaNoJogo(Ps2Personagem.LerAtor(arq, [])!);
            float jogador = AlturaNoJogo(Ps2Personagem.Ler(arq, [])!);
            float doJson = AlturaNoJogo(Ps2Personagem.LerAtor(arq, [], 1.2f)!);
            output.WriteLine($"ator {ator:0.000} m, jogador {jogador:0.000} m, pelo atores.json {doJson:0.000} m");
            Assert.Equal(0.9f, ator, 2);
            Assert.Equal(Ps2Personagem.Altura, jogador, 2);
            Assert.Equal(1.2f, doJson, 2);
            // o atores.json: a altura entra no C do ator (a caixa dele) e o arquivo sem "altura" continua igual
            string semAltura = Ps2Atores.Codigo([new AtorDef { Nome = "npc", Fonte = arq }], []);
            string comAltura = Ps2Atores.Codigo([new AtorDef { Nome = "npc", Fonte = arq, Altura = 1.2f }], []);
            Assert.NotEqual(semAltura, comAltura);
            string pasta = Path.Combine(Path.GetTempPath(), $"dt126_{Guid.NewGuid():N}");
            Directory.CreateDirectory(pasta);
            try
            {
                Ps2Atores.Salvar(pasta, [new AtorDef { Nome = "a", Fonte = "x.glb" }, new AtorDef { Nome = "b", Fonte = "y.glb", Altura = 0.9f }]);
                using JsonDocument j = JsonDocument.Parse(File.ReadAllText(Path.Combine(pasta, Ps2Atores.Arquivo)));
                Assert.False(j.RootElement[0].TryGetProperty("altura", out _));
                Assert.Equal(0.9f, j.RootElement[1].GetProperty("altura").GetSingle(), 3);
                Assert.Equal(0.9f, Ps2Atores.Ler(pasta)[1].Altura);
            }
            finally
            {
                Directory.Delete(pasta, true);
            }
        }
        finally
        {
            File.Delete(arq);
        }
    }

    /// <summary>DT-126: a ordem da altura do ator (o atores.json, o .glb, 1,70 m) e os valores fora de 0,1 a 20 m.</summary>
    [Fact]
    public void TheActorHeightFollowsJsonThenGlbThenDefault()
    {
        Assert.Equal(1.2f, Ps2Personagem.AlturaDoAtor(1.2f, 0.9f));
        Assert.Equal(0.9f, Ps2Personagem.AlturaDoAtor(null, 0.9f));
        Assert.Equal(Ps2Personagem.Altura, Ps2Personagem.AlturaDoAtor(null, null));
        Assert.Equal(0.9f, Ps2Personagem.AlturaDoAtor(0f, 0.9f));
        Assert.Equal(Ps2Personagem.Altura, Ps2Personagem.AlturaDoAtor(50f, 0.01f));
        // os personagens prontos e os .glb de fora: 1,70 m como antes
        Assert.Equal(Ps2Personagem.Altura, AlturaNoJogo(Ps2Personagem.LerAtor("preset:Cão monstro", [])!), 2);
    }
}
