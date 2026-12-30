using System.Diagnostics;
using System.Numerics;
using EngineTests.Comum;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Xunit;
using Xunit.Abstractions;

namespace Ps2Engine.Tests;

/// <summary>
/// O personagem por IA do PS2 (a etapa "personagem humano por IA" da Produção IA, <see cref="IaHumano"/> e
/// <see cref="IaRig"/>): a vista da IA de imagem, a malha da IA de modelagem, a redução, a textura da vista, o esqueleto
/// do personagem pronto ajustado à malha, os pesos (até 2 ossos), as animações e o .glb que o jogador e os atores leem.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2PersonagemIaTests : IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2persia_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly IaFerramentas _f = new(Path.Combine(Path.GetTempPath(), "ia_falsa"), Path.Combine(Path.GetTempPath(), "ia_falsa_workers"));

    public Ps2PersonagemIaTests(ITestOutputHelper output)
    {
        _out = output;
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "ps2projeto.json"), """{ "plataforma": "PS2", "tipo": "3D", "nome": "Teste" }""");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>
    /// DT-130 (o pedido do usuário: "ele se movimenta como um robô e as mãos estão em sentido contrário abertas"), no
    /// jogador e no faroleiro de verdade do Farol, pelo leitor do jogo: (1) no "parado" a mão fica de lado, o plano dela
    /// (os vértices da ponta do antebraço, pela covariância) com a normal em X, a palma para a coxa, e não de chapa para a
    /// frente ou para trás; (2) no "andar" os clipes de gente: o braço balança (a mão anda mais de 25 cm para a frente e
    /// para trás) e o joelho dobra no balanço (mais de 45°), o que os clipes do personagem pronto não faziam.
    /// </summary>
    [Fact]
    public void TheAiHumansOfTheLighthouseWalkLikePeopleWithTheHandsAtTheSides()
    {
        // (27/11: os humanos da IA dos dados do teste, não de um projeto: o Farol fora dos testes)
        string farol = Path.Combine(Raiz.Repo(), "tests", "Ps2Engine.Tests", "dados", "personagens");
        foreach (string arq in new[] { "humano_4500.glb", "corpo2000.glb" })
        {
            Ps2PersonagemDados d = Ps2Personagem.Ler(Path.Combine(farol, arq), [])!;
            var nomes = d.NomesOssos!.ToList();
            int parado = d.Clipes.FindIndex(c => c.Nome == "parado"), andar = d.Clipes.FindIndex(c => c.Nome == "andar");
            foreach (string lado in new[] { "E", "D" })
            {
                int ante = nomes.IndexOf("Antebraço" + lado), canela = nomes.IndexOf("Canela" + lado), coxa = nomes.IndexOf("Coxa" + lado);
                Vector3 cot = d.Esqueleto!.Juntas[ante];
                var doAnte = Enumerable.Range(0, d.Pos.Count).Where(v => d.Ossos[v][0] == ante && d.Pesos[v][0] == 255).ToList();
                // a mão: os vértices a menos de 8% da altura da ponta do braço, na ligação (o mesmo critério do rig)
                Vector3 pontaLiga = d.Pos[doAnte.MaxBy(v => Vector3.Distance(d.Pos[v], cot))];
                float altura = d.Pos.Max(v => v.Y) - d.Pos.Min(v => v.Y);
                var mao = Enumerable.Range(0, d.Pos.Count).Where(v => Vector3.Distance(d.Pos[v], pontaLiga) < 0.08f * altura)
                    .Select(v => Ps2Personagem.PosicaoNoJogo(d, parado, 0, v)).ToList();
                Vector3 n = MenorEixo(mao);
                _out.WriteLine($"{arq} {lado}: {mao.Count} vértices da mão, a normal do plano dela no parado ({n.X:0.00}, {n.Y:0.00}, {n.Z:0.00})");
                Assert.True(MathF.Abs(n.X) > 0.7f, $"{arq} {lado}: a mão não está de lado ({n})");
                // a ponta da mão para a frente e para trás no andar, e o joelho
                int ponta = doAnte.MaxBy(v => Vector3.Distance(d.Pos[v], cot));
                var zs = Enumerable.Range(0, d.Clipes[andar].Quadros.Count).Select(f => Ps2Personagem.PosicaoNoJogo(d, andar, f, ponta).Z).ToList();
                float joelho = 0;
                for (int f = 0; f < d.Clipes[andar].Quadros.Count; f++)
                {
                    // o giro da canela em relação à coxa (as matrizes do skin: na ligação a perna está esticada)
                    Matrix4x4 mc = d.Clipes[andar].Quadros[f][coxa] with { M41 = 0, M42 = 0, M43 = 0 }, mk = d.Clipes[andar].Quadros[f][canela] with { M41 = 0, M42 = 0, M43 = 0 };
                    Matrix4x4.Invert(mc, out Matrix4x4 ic);
                    Quaternion r = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(mk * ic));
                    joelho = MathF.Max(joelho, 2 * MathF.Acos(Math.Clamp(MathF.Abs(r.W), 0, 1)) * 180 / MathF.PI);
                }
                _out.WriteLine($"  andar: a mão vai de {zs.Min():0.00} a {zs.Max():0.00} m em Z; o joelho dobra até {joelho:0}°");
                Assert.True(zs.Max() - zs.Min() > 0.25f, $"{arq} {lado}: o braço quase não balança");
                Assert.True(joelho > 45, $"{arq} {lado}: o joelho quase não dobra ({joelho:0}°)");
            }
        }
    }

    /// <summary>A direção em que os pontos menos se espalham (o autovetor do menor autovalor da covariância, pela iteração da inversa).</summary>
    private static Vector3 MenorEixo(List<Vector3> pts)
    {
        Vector3 c = pts.Aggregate(Vector3.Zero, (a, p) => a + p) / pts.Count;
        var m = new Matrix4x4();
        foreach (Vector3 p in pts)
        {
            Vector3 d = p - c;
            m.M11 += d.X * d.X; m.M12 += d.X * d.Y; m.M13 += d.X * d.Z;
            m.M21 += d.Y * d.X; m.M22 += d.Y * d.Y; m.M23 += d.Y * d.Z;
            m.M31 += d.Z * d.X; m.M32 += d.Z * d.Y; m.M33 += d.Z * d.Z;
        }
        m.M44 = 1;
        float tr = m.M11 + m.M22 + m.M33;
        m.M11 += 1e-6f * tr; m.M22 += 1e-6f * tr; m.M33 += 1e-6f * tr;
        Matrix4x4.Invert(m, out Matrix4x4 inv);
        Vector3 v = Vector3.Normalize(new Vector3(1, 1, 1));
        for (int i = 0; i < 60; i++) v = Vector3.Normalize(Vector3.TransformNormal(v, inv));
        return v;
    }

    private static IaObjeto Ficha(IaOrquestrador ia, IaTipo tipo, string esqueleto, float altura)
    {
        var o = new IaObjeto { Pasta = "heroi", Nome = "Herói", PromptImagem = "a fisherman in a yellow raincoat", Tipo = tipo.ToString(), Esqueleto = esqueleto, AlturaMetros = altura };
        o.Marcar(IaEtapa.Ideacao);
        Directory.CreateDirectory(ia.PastaDo(o));
        o.Save(ia.PastaDo(o));
        return o;
    }

    /// <summary>
    /// A esteira com o executor falso: a vista em pose T (um pedido só ao gerador de imagens), o TripoSR com a grade de
    /// 256, o boneco reduzido, o esqueleto do Humano ajustado pelas medidas, o .glb lido pelo leitor do PS2 com os 11
    /// ossos, os 8 clipes (o pulo e o morrer sem repetir), no máximo 2 ossos por vértice, a textura de 256 da vista, e na
    /// pose "parado" as mãos abaixo dos ombros (os braços desceram da pose T) com os pés no chão.
    /// </summary>
    [Fact]
    public async Task TheHumanBecomesARiggedAnimatedGlbForThePs2()
    {
        var x = new IaExecutorFalso { TripoBoneco = true };
        var ia = new IaOrquestrador(_dir, _f, x);
        Assert.True(ia.Perfil.EhPs2);
        Assert.Contains(ia.Perfil.Tipos, t => t.Tipo == IaTipo.PersonagemIa);
        IaObjeto o = Ficha(ia, IaTipo.PersonagemIa, "Humano", 1.75f);
        await ia.ImagensAsync(o);
        Assert.Single(x.Chamadas, c => Path.GetFileName(c.Programa).StartsWith("sd", StringComparison.Ordinal)); // só a vista, sem a textura de material
        string prompt = x.Chamadas[0].Args[x.Chamadas[0].Args.ToList().IndexOf("-p") + 1];
        Assert.Contains("T-pose", prompt, StringComparison.Ordinal);
        Assert.Contains("a fisherman in a yellow raincoat", prompt, StringComparison.Ordinal);
        await ia.ModelarAsync(o);
        var tripo = x.Chamadas.Last().Args.ToList();
        Assert.Equal("256", tripo[tripo.IndexOf("--resolucao") + 1]);
        Assert.Equal(IaHumano.ArquivoGlb, o.Personagem);
        Assert.Equal(12, o.Ossos); // os 11 do rig e a mandíbula (DT-180: a boca mexe nas falas)
        Assert.Contains("pelas medidas", o.Ajuste, StringComparison.Ordinal);
        Assert.InRange(o.Faces, 100, IaHumano.MaxTriangulos);
        Assert.True(File.Exists(Path.Combine(ia.PastaDo(o), "malha.obj"))); // a prévia do Studio
        Assert.Equal(IaHumano.ArquivoTextura, o.Textura);

        var problemas = new List<string>();
        Ps2PersonagemDados? d = Ps2Personagem.Ler(Path.Combine(ia.PastaDo(o), o.Personagem), problemas);
        Assert.True(d != null, string.Join(" ", problemas));
        Assert.Equal(12, d.NOssos);
        Assert.Equal("Mandíbula", d.NomesOssos![d.Esqueleto!.Mandibula]);
        Assert.Equal(["parado", "andar", "correr", "mirar", "atirar", "ser atingido", "morrer", "pular"], d.Clipes.Select(c => c.Nome));
        Assert.False(d.Clipes.Single(c => c.Nome == "pular").Laco);
        Assert.False(d.Clipes.Single(c => c.Nome == "morrer").Laco);
        Assert.True(d.Clipes.Single(c => c.Nome == "andar").Laco);
        Assert.Equal(256, d.Textura!.Lado);
        Assert.NotNull(d.St);
        // no máximo 2 ossos por vértice, somando 255
        Assert.All(d.Pesos, p => Assert.Equal(255, p.Sum(b => b)));
        Assert.All(d.Pesos, p => Assert.Equal(0, p[2] + p[3]));
        Assert.Equal(2, d.Esqueleto!.Pernas.Count); // o IK dos pés acha as 2 pernas
        Assert.True(d.Esqueleto.Cabeca >= 0);

        // a pose "parado": os braços desceram (as mãos, que estavam nas pontas da pose T, ficam abaixo dos ombros)
        int parado = d.Clipes.FindIndex(c => c.Nome == "parado");
        var noJogo = Enumerable.Range(0, d.Pos.Count).Select(v => Ps2Personagem.PosicaoNoJogo(d, parado, 0, v)).ToList();
        float alturaJogo = noJogo.Max(p => p.Y) - noJogo.Min(p => p.Y);
        Assert.InRange(alturaJogo, 1.55f, 1.75f);
        Assert.InRange(noJogo.Min(p => p.Y), -0.05f, 0.05f);
        int mao = Enumerable.Range(0, d.Pos.Count).MaxBy(v => d.Pos[v].X); // a ponta da mão esquerda na pose T
        Assert.True(noJogo[mao].Y < 1.2f, $"a mão ficou a {noJogo[mao].Y:0.00} m: o braço não desceu");
        Assert.True(MathF.Abs(noJogo[mao].X) < 0.45f, $"a mão ficou a {noJogo[mao].X:0.00} m do meio: o braço não desceu");
        // o andar mexe as pernas (um pé vai para a frente do outro)
        int andar = d.Clipes.FindIndex(c => c.Nome == "andar");
        int peE = Enumerable.Range(0, d.Pos.Count).Where(v => d.Pos[v].Y < 0.05f && d.Pos[v].X > 0).First();
        int peD = Enumerable.Range(0, d.Pos.Count).Where(v => d.Pos[v].Y < 0.05f && d.Pos[v].X < 0).First();
        float dz = Ps2Personagem.PosicaoNoJogo(d, andar, 0, peE).Z - Ps2Personagem.PosicaoNoJogo(d, andar, 0, peD).Z;
        Assert.True(MathF.Abs(dz) > 0.1f, $"no andar os pés ficaram a {dz:0.00} m um do outro");
    }

    /// <summary>
    /// O monstro de 4 patas (o cão): a vista de lado (a IA de modelagem entende melhor o corpo comprido), o esqueleto do
    /// Cão monstro esticado pela caixa da malha (sem as medidas de gente) e as animações dele (atacar, ser atingido...).
    /// </summary>
    [Fact]
    public async Task TheDogUsesTheSideViewAndTheBoxFit()
    {
        var x = new IaExecutorFalso();
        var ia = new IaOrquestrador(_dir, _f, x);
        IaObjeto o = Ficha(ia, IaTipo.MonstroIa, "Cão monstro", 0.9f);
        await ia.ImagensAsync(o);
        string prompt = x.Chamadas[0].Args[x.Chamadas[0].Args.ToList().IndexOf("-p") + 1];
        Assert.Contains("side view", prompt, StringComparison.Ordinal);
        await ia.ModelarAsync(o);
        Assert.Contains("pela caixa", o.Ajuste, StringComparison.Ordinal);
        Assert.Equal(12, o.Ossos); // o corpo, a cabeça, a mandíbula, a cauda e as 4 patas de 2 ossos
        Ps2PersonagemDados? d = Ps2Personagem.Ler(Path.Combine(ia.PastaDo(o), o.Personagem), []);
        Assert.NotNull(d);
        Assert.True(Ps2Personagem.Escolher(d.Clipes.Select(c => c.Nome).ToList(), "atacar") >= 0);
        Assert.Empty(d.Esqueleto!.Pernas); // 4 patas: sem o IK de 2 pernas
    }

    /// <summary>Com o Stable Fast 3D (os pesos instalados): o UV e a textura assada dele valem, e todos os triângulos usam a textura.</summary>
    [Fact]
    public async Task WithStableFast3dTheBakedTextureIsUsed()
    {
        var x = new IaExecutorFalso();
        _f.MotorModelagemForcado = "sf3d";
        var ia = new IaOrquestrador(_dir, _f, x);
        IaObjeto o = Ficha(ia, IaTipo.PersonagemIa, "Humano", 1.75f);
        await ia.ImagensAsync(o);
        await ia.ModelarAsync(o);
        Assert.Equal("sf3d", o.MotorModelagem);
        var sf = x.Chamadas.Last().Args.ToList();
        Assert.Equal("sf3d_malha.py", Path.GetFileName(sf[0]));
        Assert.Equal((IaHumano.MaxTriangulos / 2).ToString(System.Globalization.CultureInfo.InvariantCulture), sf[sf.IndexOf("--vertices") + 1]);
        Ps2PersonagemDados? d = Ps2Personagem.Ler(Path.Combine(ia.PastaDo(o), o.Personagem), []);
        Assert.NotNull(d);
        Assert.NotNull(d.Textura);
        Assert.All(d.Cor, c => Assert.Equal(Vector3.One, c)); // nenhum triângulo ficou só com a cor do vértice
    }

    /// <summary>Com o Hunyuan3D-2mini (DT-140): a forma dele e a textura da projeção da imagem (a mesma do TripoSR).</summary>
    [Fact]
    public async Task WithHunyuanTheShapeGetsTheProjectedTexture()
    {
        var x = new IaExecutorFalso { TripoBoneco = true };
        _f.MotorModelagemForcado = "hunyuan";
        var ia = new IaOrquestrador(_dir, _f, x);
        IaObjeto o = Ficha(ia, IaTipo.PersonagemIa, "Humano", 1.75f);
        await ia.ImagensAsync(o);
        await ia.ModelarAsync(o);
        Assert.Equal("hunyuan", o.MotorModelagem);
        Assert.Equal("hunyuan_forma.py", Path.GetFileName(x.Chamadas.Last().Args[0]));
        Ps2PersonagemDados? d = Ps2Personagem.Ler(Path.Combine(ia.PastaDo(o), o.Personagem), []);
        Assert.NotNull(d);
        Assert.NotNull(d.Textura);
        Assert.True(o.Ossos > 10);
        // o malha_ia.json guardado (o ator refaz dele) já leva a cor da imagem
        using var j = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(ia.PastaDo(o), "malha_ia.json")));
        Assert.Equal(j.RootElement.GetProperty("positions").GetArrayLength(), j.RootElement.GetProperty("colors").GetArrayLength());
    }

    /// <summary>No PS1 o tipo não aparece e a modelagem recusa com o motivo (a regra de não misturar PS1 e PS2).</summary>
    [Fact]
    public async Task ThePs1DoesNotOfferTheRiggedTypeButModelsTheCharacter()
    {
        Assert.DoesNotContain(IaPerfil.Ps1.Tipos, t => t.Modelagem == IaModelagem.IaEsqueleto);
        string ps1 = Path.Combine(_dir, "ps1");
        Directory.CreateDirectory(ps1);
        var ia = new IaOrquestrador(ps1, _f, new IaExecutorFalso());
        Assert.False(ia.Perfil.EhPs2);
        IaObjeto o = Ficha(ia, IaTipo.PersonagemIa, "Humano", 1.75f);
        await ia.ImagensAsync(o);
        // 27/10 (2f8b21ef): a modelagem vale também no PS1 (o editor de personagem leva a malha às peças rígidas)
        await ia.ModelarAsync(o);
        Assert.True(o.Faces > 0, $"o personagem do PS1 tem {o.Faces} triângulos");
    }

    /// <summary>
    /// O personagem vira o ator do projeto: o .glb vai para assets/atores, o atores.json troca o personagem pronto de mesmo
    /// nome e o C dos atores leva os clipes (o "atirar" do humano serve de ataque; o morrer achado) sem repetir o morrer.
    /// </summary>
    [Fact]
    public async Task TheCharacterReplacesTheActorInAtoresJson()
    {
        Ps2Atores.Salvar(_dir, [new AtorDef { Nome = "faroleiro", Fonte = "preset:Humano" }, new AtorDef { Nome = "cao", Fonte = "preset:Cão monstro" }]);
        var ia = new IaOrquestrador(_dir, _f, new IaExecutorFalso { TripoBoneco = true });
        IaObjeto o = Ficha(ia, IaTipo.PersonagemIa, "Humano", 1.7f);
        await ia.ImagensAsync(o);
        await ia.ModelarAsync(o);
        Assert.True(o.Faces > IaHumano.MaxTriangulosAtor, $"o boneco tem {o.Faces} triângulos"); // o ator sai reduzido do mesmo boneco
        string glbAtor = ia.GlbDeAtor(o);
        Assert.Equal(IaHumano.ArquivoGlbAtor, Path.GetFileName(glbAtor));
        Ps2PersonagemDados? da = Ps2Personagem.Ler(glbAtor, []);
        Assert.NotNull(da);
        Assert.InRange(da.Pos.Count / 3, 100, IaHumano.MaxTriangulosAtor);
        Assert.Equal(12, da.NOssos);
        Assert.Equal(IaHumano.LadoTexturaAtor, da.Textura!.Lado);
        string slug = IaHumano.UsarComoAtor(_dir, glbAtor, "faroleiro");
        Assert.Equal("faroleiro", slug);
        List<AtorDef> atores = Ps2Atores.Ler(_dir);
        Assert.Equal(2, atores.Count);
        Assert.Equal("assets/atores/faroleiro.glb", atores[0].Fonte);
        Assert.Equal("preset:Cão monstro", atores[1].Fonte);
        Assert.True(File.Exists(Path.Combine(_dir, "assets", "atores", "faroleiro.glb")));
        var problemas = new List<string>();
        Assert.Equal(2, Ps2Atores.Gerar(_dir, problemas));
        string c = File.ReadAllText(Path.Combine(_dir, "src", "atores_ia.c"));
        Assert.Contains("{ \"faroleiro\", &g_Ator0Elf, 4, 5, 6, 2, g_Ator0_OssosNomes },", c, StringComparison.Ordinal);
        Assert.Contains("{ \"morrer\", 45, 0,", c, StringComparison.Ordinal);
        // e o jogador: o personagem.glb do projeto
        string jog = IaHumano.UsarComoJogador(_dir, Path.Combine(ia.PastaDo(o), o.Personagem));
        Assert.Equal(jog, Ps2Personagem.Fonte(_dir));
    }

    /// <summary>
    /// As IAs de verdade (se instaladas em tools/ia): o FLUX faz a vista em pose T, o TripoSR a malha, e o personagem sai
    /// rigado e animado, com o tempo de cada etapa medido.
    /// </summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task RealAIsMakeARiggedHuman()
    {
        IaFerramentas f = IaFerramentas.DoRepositorio(Raiz.Repo());
        if (Environment.GetEnvironmentVariable("PS1_IA_DIR") is { Length: > 0 } fora) f = new IaFerramentas(fora, f.Workers);
        f.MotorForcado = "flux";
        f.MotorModelagemForcado = "triposr";
        if (!f.Status().Where(s => s.Etapa is IaEtapa.Imagens or IaEtapa.Modelagem).All(s => s.Pronta))
        {
            _out.WriteLine("As IAs não estão instaladas aqui: " + string.Join("; ", f.Status().Select(s => s.Detalhe)));
            return;
        }
        var ia = new IaOrquestrador(_dir, f, new IaExecutorProcesso()) { Limite = TimeSpan.FromMinutes(20) };
        IaObjeto o = Ficha(ia, IaTipo.PersonagemIa, "Humano", 1.75f);
        o.PromptImagem = "a young fisherman in a dark blue raincoat and brown boots";
        o.Semente = 11;
        var sw = Stopwatch.StartNew();
        await ia.ImagensAsync(o);
        double tImagem = sw.Elapsed.TotalSeconds;
        sw.Restart();
        await ia.ModelarAsync(o);
        double tModelagem = sw.Elapsed.TotalSeconds;
        _out.WriteLine($"Imagem (FLUX): {tImagem:0.0} s; modelagem + rig (TripoSR + IaHumano): {tModelagem:0.0} s; {o.Faces} triângulos, {o.Ossos} ossos; {o.Ajuste}");
        Assert.Contains("pelas medidas", o.Ajuste, StringComparison.Ordinal);
        Ps2PersonagemDados? d = Ps2Personagem.Ler(Path.Combine(ia.PastaDo(o), o.Personagem), []);
        Assert.NotNull(d);
        Assert.InRange(d.Pos.Count / 3, 1000, IaHumano.MaxTriangulos);
        Assert.Equal(8, d.Clipes.Count);
    }
}
