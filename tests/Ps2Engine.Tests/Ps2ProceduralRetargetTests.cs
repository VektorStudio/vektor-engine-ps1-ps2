using System.Numerics;
using System.Text;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O item 38 com código próprio: a modelagem procedural (as formas por distância e a nuvem de pontos viram malha pelo
/// "surface nets") e o retargeting (as animações de outro esqueleto no esqueleto do personagem do PS2). Os arquivos de
/// tests/Ps2Engine.Tests/dados/retarget foram gravados pelo Blender 5.0.1 (o gera_retarget_blender.py da mesma pasta):
/// o mesmo esqueleto animado em .bvh, .fbx e .glb, com os nomes do Blender, o Z para cima e 24 quadros por segundo.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2ProceduralRetargetTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2proc_" + Guid.NewGuid().ToString("N")[..8]);
    private static string Dados => Path.Combine(Raiz.Repo(), "tests", "Ps2Engine.Tests", "dados", "retarget");
    private static string Jogador => Path.Combine(Raiz.Repo(), "tests", "Ps2Engine.Tests", "dados", "personagens", "humano_4500.glb"); // (27/11: o Farol fora dos testes)

    public Ps2ProceduralRetargetTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    // ------------------------------------------------------------------ a malha

    /// <summary>Cada aresta em exatamente 2 triângulos, nas duas voltas (a malha fechada e com a frente coerente).</summary>
    private static void Fechada(SceneMesh m)
    {
        var arestas = new Dictionary<(int, int), int>();
        foreach (MeshTriangle t in m.Triangles)
            foreach (var (a, b) in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) })
                arestas[(a, b)] = arestas.GetValueOrDefault((a, b)) + 1;
        foreach (var ((a, b), n) in arestas)
        {
            Assert.Equal(1, n);
            Assert.True(arestas.ContainsKey((b, a)), $"a aresta {a}-{b} não tem o outro lado");
        }
    }

    /// <summary>
    /// O volume com sinal, positivo com a frente para fora na volta do Studio (a horária do PS1, a das paredes do Planta:
    /// no Studio o Y é para baixo, e a conta da mão direita dá o volume negativo).
    /// </summary>
    private static double Volume(SceneMesh m) => -m.Triangles.Sum(t =>
        (double)Vector3.Dot(m.Positions[t.I0], Vector3.Cross(m.Positions[t.I1], m.Positions[t.I2]))) / 6;

    [Fact]
    public void SphereRecipeBecomesAClosedMeshWithTheRightSizeAndOutsideFacing()
    {
        var r = new ReceitaSdf { Celulas = 40, Pecas = [new() { Forma = FormaSdf.Esfera, Pos = [0, 1, 0], Tam = [0.5f] }] };
        SceneMesh m = Procedural.Malha(r);
        Fechada(m);
        // o centro fica a 0,5 m do chão (Y para baixo no Studio) e cada vértice a ~0,5 m dele
        var c = new Vector3(0, -0.5f, 0);
        float pior = m.Positions.Max(p => MathF.Abs(Vector3.Distance(p, c) - 0.5f));
        Assert.True(pior < 0.5f * 0.03f, $"um vértice ficou a {pior} m da esfera");
        double v = Volume(m), certo = 4.0 / 3 * Math.PI * 0.125;
        Assert.True(Math.Abs(v - certo) / certo < 0.04, $"volume {v} (o certo é {certo})");
        // a mesma volta das paredes da planta (que o jogo já desenha)
        SceneMesh caixa = Planta.Malha([new Parede(0, 0, 1, 1)], 1f, false);
        Assert.True(Volume(caixa) > 0);
    }

    [Fact]
    public void SubtractionCutsAndSmoothUnionAddsVolume()
    {
        var caixa = new PecaSdf { Forma = FormaSdf.Caixa, Pos = [0, 0.5f, 0], Tam = [0.5f, 0.5f, 0.5f] };
        double soCaixa = Volume(Procedural.Malha(new ReceitaSdf { Celulas = 48, Pecas = [caixa] }));
        Assert.True(Math.Abs(soCaixa - 1) < 0.03, $"a caixa de 1 m³ deu {soCaixa}");
        // um furo de cilindro de raio 0,2 atravessando: tira π·0,2²·1
        SceneMesh furada = Procedural.Malha(new ReceitaSdf
        {
            Celulas = 64,
            Pecas = [caixa, new() { Forma = FormaSdf.Cilindro, Pos = [0, 0.5f, 0], Tam = [0.2f, 0.8f], Operacao = OperacaoSdf.Subtracao }],
        });
        Fechada(furada);
        double furo = 1 - Volume(furada);
        Assert.True(Math.Abs(furo - Math.PI * 0.04) < 0.02, $"o furo tirou {furo} m³ (o certo é {Math.PI * 0.04})");
        // a junção macia de duas esferas encostadas tem mais volume que a junção seca
        PecaSdf a = new() { Forma = FormaSdf.Esfera, Pos = [-0.3f, 0.5f, 0], Tam = [0.35f] };
        double seca = Volume(Procedural.Malha(new ReceitaSdf { Pecas = [a, new() { Forma = FormaSdf.Esfera, Pos = [0.3f, 0.5f, 0], Tam = [0.35f] }] }));
        double macia = Volume(Procedural.Malha(new ReceitaSdf { Pecas = [a, new() { Forma = FormaSdf.Esfera, Pos = [0.3f, 0.5f, 0], Tam = [0.35f], Suave = 0.3f }] }));
        Assert.True(macia > seca * 1.02, $"a junção macia ({macia}) não engordou a seca ({seca})");
    }

    [Fact]
    public void AllExampleRecipesBuildAndBecomeProjectObjectsWithinTheLimit()
    {
        string projeto = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "JogoProc");
        foreach (var (nome, r) in Procedural.Exemplos)
        {
            // a receita vai e volta pelo JSON (o que a aba e a CLI gravam)
            ReceitaSdf lida = Procedural.LerReceita(Procedural.Gravar(r));
            SceneMesh m = Procedural.Malha(lida, nome);
            Assert.True(m.Triangles.Count > 100, nome);
            Fechada(m);
            Assert.True(Volume(m) > 0, nome);
            var (pasta, tris, _) = Ps2Modelagem.CriarAsset(projeto, nome, m, new OrigemAsset { Fonte = "procedural", Licenca = "própria" });
            Assert.True(tris <= Ps2Modelagem.LimiteFaces, $"{nome}: {tris} faces");
            Assert.True(File.Exists(Path.Combine(pasta, Ps2Importar.ArquivoModelo)));
        }
        Assert.Throws<InvalidDataException>(() => Procedural.Malha(new ReceitaSdf { Pecas = [new() { Forma = FormaSdf.Esfera, Operacao = OperacaoSdf.Subtracao }] }));
        Assert.Throws<InvalidDataException>(() => Procedural.Malha(new ReceitaSdf { Pecas = [new() { Forma = FormaSdf.Caixa, Tam = [0, 1, 1] }] }));
    }

    /// <summary>Pontos na esfera de raio 1 (uma espiral regular), com a normal para fora.</summary>
    private static (Vector3[] P, Vector3[] N) PontosDaEsfera(int n)
    {
        var p = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            float y = 1 - 2 * (i + 0.5f) / n, r = MathF.Sqrt(1 - y * y), a = i * 2.39996323f;
            p[i] = new Vector3(r * MathF.Cos(a), y, r * MathF.Sin(a));
        }
        return (p, [.. p]);
    }

    [Fact]
    public void PointCloudFromPlyBecomesTheSurfaceWithAndWithoutNormals()
    {
        var (p, n) = PontosDaEsfera(3000);
        // o .ply binário com normais e cor; o .ply em texto só com as posições
        string bin = Path.Combine(_dir, "esfera.ply");
        using (var w = new BinaryWriter(File.Create(bin)))
        {
            w.Write(Encoding.ASCII.GetBytes($"ply\nformat binary_little_endian 1.0\nelement vertex {p.Length}\nproperty float x\nproperty float y\nproperty float z\nproperty float nx\nproperty float ny\nproperty float nz\nproperty uchar red\nproperty uchar green\nproperty uchar blue\nend_header\n"));
            for (int i = 0; i < p.Length; i++)
            {
                foreach (float f in new[] { p[i].X, p[i].Y, p[i].Z, n[i].X, n[i].Y, n[i].Z }) w.Write(f);
                w.Write((byte)200); w.Write((byte)50); w.Write((byte)40);
            }
        }
        string txt = Path.Combine(_dir, "esfera_texto.ply");
        File.WriteAllText(txt, $"ply\nformat ascii 1.0\nelement vertex {p.Length}\nproperty float x\nproperty float y\nproperty float z\nend_header\n"
            + string.Join("\n", p.Select(v => FormattableString.Invariant($"{v.X} {v.Y} {v.Z}"))) + "\n");
        foreach (string arq in new[] { bin, txt })
        {
            Procedural.Nuvem nuvem = Procedural.LerNuvem(arq);
            Assert.Equal(3000, nuvem.Pos.Length);
            SceneMesh m = Procedural.MalhaDaNuvem(nuvem, 48);
            Fechada(m);
            var c = new Vector3(0, -1, 0);
            float pior = m.Positions.Max(v => MathF.Abs(Vector3.Distance(v, c) - 1));
            Assert.True(pior < 0.06f, $"{Path.GetFileName(arq)}: um vértice ficou a {pior} m da esfera");
            Assert.True(Volume(m) > 0, Path.GetFileName(arq));
            if (arq == bin) Assert.All(m.Triangles, t => Assert.Equal((200, 50, 40), (t.R, t.G, t.B)));
        }
        // as normais estimadas (sem as do arquivo) apontam para fora
        Vector3[] est = Procedural.Normais(p);
        Assert.True(est.Zip(p).All(x => Vector3.Dot(x.First, x.Second) > 0.95f));
    }

    // ------------------------------------------------------------------ o retargeting

    [Theory]
    [InlineData("LeftArm", "braco", 'E')]
    [InlineData("mixamorig:RightForeArm", "antebraco", 'D')]
    [InlineData("upper_arm.L", "braco", 'E')]
    [InlineData("thigh.R", "coxa", 'D')]
    [InlineData("shin.L", "canela", 'E')]
    [InlineData("Bip01 L Calf", "canela", 'E')]
    [InlineData("BraçoE", "braco", 'E')]
    [InlineData("AntebraçoD", "antebraco", 'D')]
    [InlineData("CoxaE", "coxa", 'E')]
    [InlineData("Quadril", "quadril", ' ')]
    [InlineData("Cabeça", "cabeca", ' ')]
    [InlineData("Pescoço", "pescoco", ' ')]
    [InlineData("spine.001", "tronco", ' ')]
    [InlineData("PéE", "pe", 'E')]
    [InlineData("LeftHandIndex1", null, 'E')]
    [InlineData("Armature", null, ' ')]
    public void BoneRoleAndSideComeFromTheName(string nome, string? papel, char lado)
    {
        Assert.Equal(papel, Retarget.Papel(nome));
        Assert.Equal(lado, Retarget.Lado(nome));
    }

    [Fact]
    public void RetargetingAClipOntoItsOwnSkeletonGivesTheSameCharacter()
    {
        string glb = Path.Combine(_dir, "jogador.glb");
        File.Copy(Jogador, glb);
        EsqueletoAnim e = Retarget.LerGlb(File.ReadAllBytes(glb));
        RetargetResultado r = Retarget.Arquivo(glb, glb, glb, ["andar"], "andar copia");
        Assert.Equal(e.Nomes.Length, r.Mapa.Count(kv => kv.Key == kv.Value) + e.Nomes.Count(n => !r.Mapa.ContainsKey(n)));
        var problemas = new List<string>();
        Ps2PersonagemDados d = Ps2Personagem.Ler(glb, problemas)!;
        int a = d.Clipes.FindIndex(c => c.Nome == "andar"), b = d.Clipes.FindIndex(c => c.Nome == "andar copia");
        Assert.True(a >= 0 && b >= 0, string.Join(", ", d.Clipes.Select(c => c.Nome)));
        Assert.Equal(d.Clipes[a].Quadros.Count, d.Clipes[b].Quadros.Count);
        Assert.Equal(d.Clipes[a].Laco, d.Clipes[b].Laco);
        float pior = 0;
        for (int f = 0; f < d.Clipes[a].Quadros.Count; f++)
            for (int v = 0; v < d.Pos.Count; v += 7)
                pior = MathF.Max(pior, Vector3.Distance(Ps2Personagem.PosicaoNoJogo(d, a, f, v), Ps2Personagem.PosicaoNoJogo(d, b, f, v)));
        Assert.True(pior < 2e-3f, $"a cópia ficou a {pior} m do clipe original");
        // de novo com o mesmo nome: troca, não duplica
        Retarget.Arquivo(glb, glb, glb, ["andar"], "andar copia");
        Assert.Single(Ps2Personagem.Ler(glb, problemas)!.Clipes, c => c.Nome == "andar copia");
    }

    /// <summary>A direção de cada osso do alvo (até o 1º filho com par) e a do par dele na fonte, no mundo de cada um.</summary>
    private static List<(string Osso, Vector3 Alvo, Vector3 Fonte)> Direcoes(EsqueletoAnim alvo, ClipeAnim clipe, int f, EsqueletoAnim fonte, int ff, Dictionary<string, string> mapa)
    {
        Matrix4x4[] ga = alvo.Globais(clipe.R[f], clipe.T[f]);
        Matrix4x4[] gf = fonte.Globais(fonte.Clipes[0].R[ff], fonte.Clipes[0].T[ff]);
        var r = new List<(string, Vector3, Vector3)>();
        for (int t = 0; t < alvo.N; t++)
        {
            if (!mapa.TryGetValue(alvo.Nomes[t], out string? s)) continue;
            int c = Enumerable.Range(0, alvo.N).FirstOrDefault(x => alvo.Pais[x] == t && mapa.ContainsKey(alvo.Nomes[x]), -1);
            if (c < 0) continue;
            int si = Array.IndexOf(fonte.Nomes, s), ci = Array.IndexOf(fonte.Nomes, mapa[alvo.Nomes[c]]);
            r.Add((alvo.Nomes[t], Vector3.Normalize(ga[c].Translation - ga[t].Translation), Vector3.Normalize(gf[ci].Translation - gf[si].Translation)));
        }
        return r;
    }

    private static float Graus(Vector3 a, Vector3 b) => MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1, 1)) * 180 / MathF.PI;

    [Fact]
    public void BlenderBvhBecomesTheSamePoseOnTheGameSkeleton()
    {
        EsqueletoAnim alvo = Retarget.LerGlb(File.ReadAllBytes(Jogador));
        EsqueletoAnim fonte = Retarget.Ler(Path.Combine(Dados, "andar_blender.bvh"));
        // 25 quadros a 24 por segundo = 1 s = 31 quadros a 30 por segundo
        Assert.Equal(31, fonte.Clipes[0].R.Length);
        RetargetResultado r = Retarget.Passar(alvo, fonte, nomeNovo: "andar do blender");
        Assert.Equal("andar do blender", Assert.Single(r.Clipes).Nome);
        // os pares pelo papel (o Tronco pega a última vértebra; o ombro e a mão do Blender não têm onde ir)
        Assert.Equal("hips", r.Mapa["Quadril"]);
        Assert.Equal("spine.001", r.Mapa["Tronco"]);
        Assert.Equal("head", r.Mapa["Cabeça"]);
        Assert.Equal("upper_arm.L", r.Mapa["BraçoE"]);
        Assert.Equal("forearm.R", r.Mapa["AntebraçoD"]);
        Assert.Equal("thigh.L", r.Mapa["CoxaE"]);
        Assert.Equal("shin.R", r.Mapa["CanelaD"]);
        // o mundo do Blender (Z para cima, a frente em -Y) vira o do jogo (Y para cima, a frente em +Z): o giro W leva
        // (x, y, z) para (x, z, -y); cada osso do alvo aponta para onde o par dele aponta, em todos os quadros
        static Vector3 W(Vector3 v) => new(v.X, v.Z, -v.Y);
        float pior = 0;
        string qual = "";
        for (int f = 0; f < 31; f++)
            foreach (var (osso, a, s) in Direcoes(alvo, r.Clipes[0], f, fonte, f, r.Mapa))
                if (Graus(a, W(s)) > pior)
                {
                    pior = Graus(a, W(s));
                    qual = $"{osso} no quadro {f}";
                }
        Assert.True(pior < 1.5f, $"o pior osso ({qual}) ficou a {pior:0.00}° da fonte");
        // o quadril anda para a frente (+Z) a mesma fração da altura do quadril: na fonte, 0,4 m em 1 s com o quadril a
        // 0,93 m do chão (0,95 m menos a ponta do pé em 0,02 m); o jogador tem os pés em Y = 0
        Matrix4x4[] g0 = alvo.Globais(r.Clipes[0].R[0], r.Clipes[0].T[0]), g30 = alvo.Globais(r.Clipes[0].R[30], r.Clipes[0].T[30]);
        int q = Array.IndexOf(alvo.Nomes, "Quadril");
        float altura = alvo.Globais(alvo.R, alvo.T)[q].Translation.Y;
        Assert.True(MathF.Abs(alvo.Pontos.Min(p => p.Y)) < 0.01f, "o chão do jogador é o Y = 0");
        float andou = g30[q].Translation.Z - g0[q].Translation.Z;
        Assert.True(MathF.Abs(andou - 0.4f / 0.93f * altura) < 0.01f * altura, $"o quadril andou {andou} m (altura do quadril {altura} m)");
    }

    [Fact]
    public void BvhFbxAndGlbFromBlenderGiveTheSameAnimation()
    {
        EsqueletoAnim alvo = Retarget.LerGlb(File.ReadAllBytes(Jogador));
        RetargetResultado bvh = Retarget.Passar(alvo, Retarget.Ler(Path.Combine(Dados, "andar_blender.bvh")));
        foreach (string ext in new[] { "glb", "fbx" })
        {
            EsqueletoAnim fonte = Retarget.Ler(Path.Combine(Dados, "andar_blender." + ext));
            RetargetResultado r = Retarget.Passar(alvo, fonte, [fonte.Clipes[0].Nome]);
            ClipeAnim a = bvh.Clipes[0], b = r.Clipes[0];
            int n = Math.Min(a.R.Length, b.R.Length);
            Assert.True(Math.Abs(a.R.Length - b.R.Length) <= 1, $"{ext}: {b.R.Length} quadros, o .bvh {a.R.Length}");
            float pior = 0;
            for (int f = 0; f < n; f++)
            {
                Matrix4x4[] ga = alvo.Globais(a.R[f], a.T[f]), gb = alvo.Globais(b.R[f], b.T[f]);
                for (int i = 0; i < alvo.N; i++) pior = MathF.Max(pior, Vector3.Distance(ga[i].Translation, gb[i].Translation));
            }
            Assert.True(pior < 0.01f, $"o .{ext} ficou a {pior * 100:0.0} cm do .bvh");
        }
    }

    [Fact]
    public void RetargetedClipGoesIntoAProjectActorAndTheBuildReadsIt()
    {
        string glb = Path.Combine(_dir, "ator.glb");
        File.Copy(Jogador, glb);
        int antes = Ps2Personagem.Ler(glb, [])!.Clipes.Count;
        Retarget.Arquivo(glb, Path.Combine(Dados, "andar_blender.fbx"), glb, nomeNovo: "andar blender");
        Ps2PersonagemDados d = Ps2Personagem.Ler(glb, [])!;
        Assert.Equal(antes + 1, d.Clipes.Count);
        Ps2PersClipe c = d.Clipes.Single(x => x.Nome == "andar blender");
        Assert.Equal(31, c.Quadros.Count);
        Assert.True(c.Laco, "o andar volta ao começo: repete");
        // o atores.json com o .glb: o build gera as tabelas com o clipe novo
        string projeto = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "JogoRetarget");
        Ps2Importar.Ator(projeto, glb, "andarilho");
        var problemas = new List<string>();
        Assert.Equal(1, Ps2Atores.Gerar(projeto, problemas));
        Assert.DoesNotContain(problemas, p => p.Contains("andarilho", StringComparison.Ordinal));
    }
    [Fact]
    public void ModelingTabCreatesFromTheRecipeAndPassesAnAnimationToTheProjectPlayer()
    {
        string projeto = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "JogoAba38");
        Directory.CreateDirectory(Path.Combine(projeto, Ps2Personagem.PastaPersonagem));
        File.Copy(Jogador, Path.Combine(projeto, Ps2Personagem.PastaPersonagem, "personagem.glb"));
        var vm = new Ps2ModelagemViewModel(projeto) { Nome = "barril", ExemploIndex = Ps2ModelagemViewModel.ExemplosProcedural.ToList().IndexOf("Barril") };
        Assert.Contains("Toro", vm.Receita, StringComparison.Ordinal);
        vm.CriarProcedural();
        Assert.StartsWith("✔", vm.Status, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(projeto, "assets", "ia", "barril", "receita.json")));
        vm.Receita = "{ nada";
        vm.CriarProcedural();
        Assert.StartsWith("✖", vm.Status, StringComparison.Ordinal);
        // o jogador do projeto recebe o andar do Blender com o nome do papel: troca o "andar" dele
        Assert.Equal("assets/personagem/personagem.glb", Assert.Single(vm.Personagens));
        vm.NomeClipe = "andar";
        vm.PassarAnimacao(Path.Combine(Dados, "andar_blender.bvh"));
        Assert.StartsWith("✔", vm.Status, StringComparison.Ordinal);
        Ps2PersonagemDados d = Ps2Personagem.Ler(Path.Combine(projeto, Ps2Personagem.PastaPersonagem, "personagem.glb"), [])!;
        Assert.Single(d.Clipes, c => c.Nome == "andar");
        Assert.Equal(31, d.Clipes[Ps2Personagem.Escolher(d.Clipes.Select(c => c.Nome).ToList(), "andar")].Quadros.Count);
        Assert.True(File.Exists(Path.Combine(projeto, Ps2Personagem.PastaPersonagem, "personagem.glb.antes_retarget")));
        // a cópia do antes não vira um 2º personagem
        Assert.EndsWith("personagem.glb", Ps2Personagem.Fonte(projeto), StringComparison.Ordinal);
    }
}
