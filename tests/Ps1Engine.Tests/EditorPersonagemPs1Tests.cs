using System.Numerics;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Producao.Editor;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;
using Xunit.Abstractions;

namespace Ps1Engine.Tests;

/// <summary>
/// O editor de personagem (item 53) no PS1: o esqueleto de edição reduzido às peças rígidas (53a), as peças presas aos
/// encaixes como peças filhas (53b, o PutWeaponInHand generalizado) e a mandíbula para o lip-sync. As posições do PS1
/// conferidas por uma conta à parte (a pose do rig osso a osso, <see cref="IaRig.Pose"/>).
/// </summary>
public sealed class EditorPersonagemPs1Tests(ITestOutputHelper output)
{
    private static Vector3 Conj(Vector3 v) => new(-v.X, -v.Y, v.Z);

    /// <summary>Uma caixa de lados <paramref name="s"/> com o meio na origem (12 triângulos).</summary>
    private static (List<Vector3>, List<(int, int, int)>) Caixa(Vector3 s)
    {
        var pos = new List<Vector3>();
        for (int i = 0; i < 8; i++) pos.Add(new Vector3((i & 1) != 0 ? s.X / 2 : -s.X / 2, (i & 2) != 0 ? s.Y / 2 : -s.Y / 2, (i & 4) != 0 ? s.Z / 2 : -s.Z / 2));
        List<(int, int, int)> tris = [(0, 2, 1), (1, 2, 3), (4, 5, 6), (5, 7, 6), (0, 1, 4), (1, 5, 4), (2, 6, 3), (3, 6, 7), (0, 4, 2), (2, 4, 6), (1, 3, 5), (3, 7, 5)];
        return (pos, tris);
    }

    /// <summary>
    /// O Humano pronto aberto no editor e de volta ao PS1: as peças rígidas do console mais a mandíbula, o CharacterBuilder
    /// assa sem problemas, e em todos os quadros do "andar" cada vértice de cada peça cai onde a pose do rig (a conta à
    /// parte: o skin do PS2 osso a osso, trocado de espaço) diz.
    /// </summary>
    [Fact]
    public void TheEditedPresetBecomesRigidPiecesThatMatchTheRigPose()
    {
        PersonagemEditavel p = PersonagemEditavel.DePronto("Humano");
        var (objs, info) = ConstrucaoConsole.Ps1(p);
        output.WriteLine($"{info.Triangulos} triângulos, {info.Ossos} peças");
        SceneObject raiz = objs[0];
        Assert.NotNull(raiz.Clips);
        Assert.Contains(raiz.Clips!, c => c.Name == "andar");
        var problemas = new List<string>();
        BakedCharacter assado = CharacterBuilder.Bake(objs, raiz, problemas);
        Assert.Empty(problemas);
        Assert.InRange(assado.Parts.Sum(x => x.Triangles.Length), 100, CharacterBuilder.MaxTriangles);
        // a mandíbula é filha da cabeça (o lip-sync do PS1 gira a peça "Mandíbula")
        SceneObject cab = objs.Single(o => o.Name == "Cabeça"), mand = objs.Single(o => o.Name == "Mandíbula");
        Assert.Equal(cab.Id, mand.ParentId);

        IaRigResultado rig = ReducaoConsole.ParaPs2(p.Edicao, ["Mandíbula"]);
        AnimationClip andar = raiz.Clips!.Single(c => c.Name == "andar");
        IaClipeRig andarRig = rig.Clipes.Single(c => c.Nome == "andar");
        for (int f = 0; f < andar.FrameCount; f += 4)
        {
            Matrix4x4[] pose = IaRig.Pose(rig.Ossos, andarRig, f);
            foreach (var (parte, model) in CharacterRig.ModelSpace(objs, raiz, andar, f))
            {
                int b = Array.FindIndex(rig.Ossos, o => o.Nome == parte.Name);
                Assert.True(b >= 0, parte.Name);
                foreach (Vector3 local in parte.Mesh.Positions)
                {
                    Vector3 ps1 = Vector3.Transform(local, model);
                    Vector3 aparte = Conj(Vector3.Transform(Conj(local), pose[b]));
                    Assert.True(Vector3.Distance(ps1, aparte) < 2e-3f, $"{parte.Name}, quadro {f}: {ps1} x {aparte}");
                }
            }
        }
    }

    /// <summary>
    /// 53b no PS1: o escudo preso à mão esquerda entra na peça do antebraço esquerdo (a peça do osso do console da mão:
    /// o personagem continua com as mesmas peças, o orçamento da mistura de animações), na posição do encaixe; com ele o
    /// personagem continua no limite do PS1.
    /// </summary>
    [Fact]
    public void AShieldOnTheLeftHandGoesIntoTheForearmPiece()
    {
        PersonagemEditavel p = PersonagemEditavel.DePronto("Humano");
        var (objs0, _) = ConstrucaoConsole.Ps1(p);
        var (pos, tris) = Caixa(new Vector3(0.4f, 0.5f, 0.04f));
        Encaixes.Prender(p, "Escudo", "MãoE", pos, tris, [.. tris.Select(_ => new Vector3(0.5f, 0.35f, 0.2f))], deitar: false);
        var (objs, info) = ConstrucaoConsole.Ps1(p);
        Assert.Equal(objs0.Count, objs.Count); // as mesmas peças
        SceneObject ante0 = objs0.Single(o => o.Name == "AntebraçoE"), anteE = objs.Single(o => o.Name == "AntebraçoE");
        Assert.Equal(ante0.Mesh.Triangles.Count + 12, anteE.Mesh.Triangles.Count);
        Assert.Equal(1, info.Pecas);
        // o meio do escudo (os 8 vértices do fim da peça) no "parado" fica onde a pose do rig leva o encaixe da mão (a conta à parte)
        AnimationClip parado = objs[0].Clips!.Single(c => c.Name == "parado");
        var ms = CharacterRig.ModelSpace(objs, objs[0], parado, 0).Single(x => x.Part.Name == "AntebraçoE");
        var doEscudo = anteE.Mesh.Positions.Skip(anteE.Mesh.Positions.Count - 8).ToList();
        Vector3 meio = doEscudo.Aggregate(Vector3.Zero, (a, b) => a + b) / doEscudo.Count;
        Vector3 ondeFicou = Vector3.Transform(meio, ms.Model);
        IaRigResultado rig = ReducaoConsole.ParaPs2(p.Edicao, ["Mandíbula"]);
        int ante = Array.FindIndex(rig.Ossos, o => o.Nome == "AntebraçoE");
        Matrix4x4.Invert(rig.Ossos[ante].Liga, out Matrix4x4 inv);
        Matrix4x4[] pose = IaRig.Pose(rig.Ossos, rig.Clipes.Single(c => c.Nome == "parado"), 0);
        Vector3 encaixe = Encaixes.Ajustar(p.Edicao).Single(x => x.Nome == "MãoE").Espaco.Translation;
        Vector3 aparte = Conj(Vector3.Transform(encaixe, inv * pose[ante]));
        output.WriteLine($"escudo em {ondeFicou}, pela pose do rig {aparte}");
        Assert.True(Vector3.Distance(ondeFicou, aparte) < 2e-3f);
        var problemas = new List<string>();
        CharacterBuilder.Bake(objs, objs[0], problemas);
        Assert.Empty(problemas);
    }

    /// <summary>
    /// 53f no PS1: as 3 variações de cor do herói editado. A conta inteira do jogo (o <see cref="CharacterBuilder.CorDaFaixa"/>,
    /// a mesma do RoomRender_BandColor) bate com a conta em float do Studio (o <see cref="PaletaFaixas.Trocar"/>: a cor
    /// nova vezes o brilho do triângulo sobre o médio da faixa) em até 3 por canal, só os triângulos das faixas trocadas
    /// mudam, e o characters_data.c traz a tabela das variações e a conferência do PALETATEST.
    /// </summary>
    [Fact]
    public void TheBandColorsOfThePs1MatchTheStudioMath()
    {
        PersonagemEditavel p = EditorDemo.Heroi();
        var vars = EditorDemo.Variacoes();
        var (objs, _) = ConstrucaoConsole.Ps1(p, CharacterBuilder.MaxTriangles, vars);
        var probs = new List<string>();
        BakedCharacter b = CharacterBuilder.Bake(objs, objs[0], probs) with { Profile = objs[0].Profile! };
        Assert.Empty(probs);
        CharacterBuilder.Tinta[] t = CharacterBuilder.Tintas(b)!;
        Assert.Equal(3 * CharacterBuilder.Faixas, t.Length);
        // a média de cada faixa (em float, a conta à parte)
        var media = new Dictionary<int, System.Numerics.Vector3>();
        for (int f = 1; f <= 5; f++)
        {
            var cs = b.Parts.SelectMany(pp => pp.Triangles.Where((_, i) => pp.Faixas![i] == f)).Select(x => new System.Numerics.Vector3(x.R, x.G, x.B) / 255f).ToList();
            if (cs.Count > 0) media[f] = cs.Aggregate(System.Numerics.Vector3.Zero, (a, c) => a + c) / cs.Count;
        }
        FaixaCor[] ordem = [FaixaCor.Pele, FaixaCor.Olhos, FaixaCor.Cabelo, FaixaCor.Roupa1, FaixaCor.Roupa2];
        int mudaram = 0, conferidos = 0;
        for (int k = 0; k < vars.Count; k++)
            foreach (BakedPart pp in b.Parts)
                for (int i = 0; i < pp.Triangles.Length; i++)
                {
                    var tr = pp.Triangles[i];
                    byte f = pp.Faixas![i];
                    var nova = CharacterBuilder.CorDaFaixa(tr.R, tr.G, tr.B, f, t, k * CharacterBuilder.Faixas);
                    if (f == 0 || !vars[k].TryGetValue(ordem[f - 1], out System.Numerics.Vector3 alvo))
                    {
                        Assert.Equal((tr.R, tr.G, tr.B), nova);
                        continue;
                    }
                    System.Numerics.Vector3 esperado = PaletaFaixas.Trocar(new System.Numerics.Vector3(tr.R, tr.G, tr.B) / 255f, media[f], alvo) * 255;
                    // o jogo guarda o brilho médio da faixa como inteiro (0..255): o erro relativo é de até 1/brilho
                    float folga = 3 + esperado.Length() * 1.5f / MathF.Max(1, PaletaFaixas.Brilho(media[f]) * 255);
                    Assert.InRange(nova.R, esperado.X - folga, esperado.X + folga);
                    Assert.InRange(nova.G, esperado.Y - folga, esperado.Y + folga);
                    Assert.InRange(nova.B, esperado.Z - folga, esperado.Z + folga);
                    conferidos++;
                    if (nova != (tr.R, tr.G, tr.B)) mudaram++;
                }
        output.WriteLine($"{conferidos} triângulos conferidos, {mudaram} mudaram de cor");
        Assert.True(mudaram > 20);
        string c = CharacterBuilder.Generate([b]);
        Assert.Contains("const CharPaletteSet g_CharPalettes[1] = {", c, StringComparison.Ordinal);
        Assert.Contains("    { 0, 3, s_c0_pal, &s_c0_palchk },", c, StringComparison.Ordinal);
        Assert.Contains("const uint32_t g_CharPaletteSetCount = 1;", c, StringComparison.Ordinal);
        // sem variações, nada (os símbolos fracos do jogo ficam vazios)
        var (objs0, _) = ConstrucaoConsole.Ps1(p);
        Assert.DoesNotContain("g_CharPalettes", CharacterBuilder.Generate([CharacterBuilder.Bake(objs0, objs0[0], [])]), StringComparison.Ordinal);
    }

    /// <summary>O personagem da IA (o boneco do executor falso, ~3.900 triângulos) é reduzido para caber nos 1.500 do PS1, com aviso.</summary>
    [Fact]
    public void TheAiCharacterIsReducedToThePs1Budget()
    {
        IaHumanoBase b = IaHumano.Preparar(IaExecutorFalso.MalhaBoneco(), IaExecutorFalso.Imagem(512, false), "Humano", "Boneco", 1.75f);
        PersonagemEditavel p = PersonagemEditavel.DeIa(b);
        Assert.True(p.Tris.Count > CharacterBuilder.MaxTriangles);
        var (objs, info) = ConstrucaoConsole.Ps1(p);
        Assert.InRange(info.Triangulos, 300, CharacterBuilder.MaxTriangles);
        Assert.Contains(info.Avisos, a => a.Contains("reduzido", StringComparison.Ordinal));
        var problemas = new List<string>();
        CharacterBuilder.Bake(objs, objs[0], problemas);
        Assert.Empty(problemas);
        // a cor dos triângulos vem da textura (o PS1 desenha o personagem sem textura): há mais de uma cor
        Assert.True(objs.SelectMany(o => o.Mesh.Triangles).Select(t => (t.R, t.G, t.B)).Distinct().Count() > 3);
        string dir = Path.Combine(Path.GetTempPath(), $"ed53ps1_{Guid.NewGuid():N}");
        try
        {
            string arq = ConstrucaoConsole.SalvarPs1(dir, p, out _);
            Assert.EndsWith(CharacterBuilder.Extension, arq, StringComparison.Ordinal);
            var (raiz, lidos) = CharacterBuilder.Load(arq);
            Assert.Equal(objs.Count, lidos.Count);
            Assert.Equal(raiz.Clips!.Count, objs[0].Clips!.Count);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    /// <summary>
    /// DT-236 no PS1 (ligado à mão: 2 peças a mais na mistura de animações): os quatro dedos de cada mão viram uma peça filha do antebraço ("Médio1E"/"Médio1D", o polegar fica na
    /// mão), com triângulos; o "fechar_mao" (o "parado" com o punho) existe e a peça dobra 90° nele, 25° no "andar"
    /// (relaxada) e fica parada sem os dedos. O personagem passa no CharacterBuilder (o mesmo número de triângulos).
    /// </summary>
    [Fact]
    public void TheFingerPiecesCurlInTheHandClipsOnThePs1()
    {
        PersonagemEditavel p = PersonagemEditavel.DePronto("Humano");
        var (objs, info) = ConstrucaoConsole.Ps1(p, dedos: true);
        var (sem, infoSem) = ConstrucaoConsole.Ps1(p);
        output.WriteLine($"com os dedos: {info.Ossos} peças; sem: {infoSem.Ossos}");
        Assert.Equal(infoSem.Ossos + 2, info.Ossos);
        Assert.Equal(infoSem.Triangulos, info.Triangulos);
        SceneObject raiz = objs[0];
        var problemas = new List<string>();
        CharacterBuilder.Bake(objs, raiz, problemas);
        Assert.Empty(problemas);
        foreach (char l in "ED")
        {
            SceneObject dedos = objs.Single(o => o.Name == "Médio1" + l), ante = objs.Single(o => o.Name == "Antebraço" + l);
            Assert.Equal(ante.Id, dedos.ParentId);
            Assert.True(dedos.Mesh.Triangles.Count > 0, $"a peça dos dedos {l} sem triângulos");
            float Graus(string clipe)
            {
                AnimationClip c = raiz.Clips!.Single(x => x.Name == clipe);
                Vector3 e = c.Tracks["Médio1" + l][0].RotationDegrees;
                Matrix4x4 r = Matrix4x4.CreateRotationX(e.X * MathF.PI / 180) * Matrix4x4.CreateRotationY(e.Y * MathF.PI / 180) * Matrix4x4.CreateRotationZ(e.Z * MathF.PI / 180);
                Quaternion q = Quaternion.CreateFromRotationMatrix(r);
                return 2 * MathF.Acos(Math.Clamp(MathF.Abs(q.W), 0, 1)) * 180 / MathF.PI;
            }
            Assert.InRange(Graus("fechar_mao"), 89, 91);
            Assert.InRange(Graus("atirar"), 89, 91);
            Assert.InRange(Graus("andar"), 24, 26);
        }
        Assert.DoesNotContain(sem[0].Clips!, c => c.Name == "fechar_mao");
    }

    /// <summary>
    /// DT-233: o rosto do PS1 com textura. O herói da demonstração (com as expressões "boca aberta" e "sorriso") vai para o
    /// PS1: os triângulos da frente da cabeça ficam no fim da peça "Cabeça" com a UV dentro da célula 0, a TIM de 4 bits
    /// tem 3 células de 32 (a neutra e as 2 expressões), e a célula da "boca aberta" mostra mais do fundo escuro da boca
    /// que a neutra (a conta à parte: as cores lidas de volta da TIM gravada). Pelo projeto, a TIM entra na biblioteca de
    /// texturas, ganha lugar na VRAM, e o characters_data.c traz a tabela g_CharFaces com a UV já na página.
    /// </summary>
    [Fact]
    public void TheFaceGetsATextureWithOneCellPerExpressionOnThePs1()
    {
        PersonagemEditavel p = EditorDemo.Heroi();
        var (objs, info) = ConstrucaoConsole.Ps1(p, corpo: false); // só o rosto com UV (o corpo com textura: PeleTexturaPs1Tests)
        RostoResultado r = info.Rosto!;
        Assert.NotNull(r);
        Assert.Equal("neutro|boca aberta|sorriso", string.Join("|", r.Expressoes));
        Assert.Equal(3 * RostoPs1.Celula, r.Largura);
        output.WriteLine($"{r.Triangulos.Length} triângulos no rosto; {string.Join(" ", info.Avisos)}");
        SceneObject cab = objs.Single(o => o.Name == "Cabeça");
        List<MeshTriangle> tris = cab.Mesh.Triangles;
        int comUv = tris.Count(t => t.Uv != null);
        Assert.Equal(r.Triangulos.Length, comUv);
        Assert.All(tris.Take(tris.Count - comUv), t => Assert.Null(t.Uv));
        foreach (MeshTriangle t in tris.Skip(tris.Count - comUv))
            foreach (Vector2 q in new[] { t.Uv!.Value.A, t.Uv.Value.B, t.Uv.Value.C })
            {
                Assert.InRange(q.X * r.Largura, 0, RostoPs1.Celula);
                Assert.InRange(q.Y * r.Altura, 0, RostoPs1.Celula);
            }
        Assert.Equal(RostoPs1.NomeTextura(p.Nome), objs[0].Profile!.RostoTextura);
        // a TIM lida de volta: as cores de cada célula; a boca aberta mostra o fundo da boca em mais texels
        (int Bpp, int W, int H, ushort[] Clut, byte[] Idx) tim = LerTim4(r.Tim);
        Assert.Equal((4, r.Largura, RostoPs1.Celula), (tim.Bpp, tim.W, tim.H));
        int Fundo(int celula)
        {
            Vector3 f = RostoPs1.Fundo * 31;
            int n = 0;
            for (int y = 0; y < tim.H; y++)
                for (int x = 0; x < RostoPs1.Celula; x++)
                {
                    ushort c = tim.Clut[tim.Idx[y * tim.W + celula * RostoPs1.Celula + x]];
                    if (MathF.Abs((c & 31) - f.X) <= 2 && MathF.Abs(((c >> 5) & 31) - f.Y) <= 2 && MathF.Abs(((c >> 10) & 31) - f.Z) <= 2) n++;
                }
            return n;
        }
        output.WriteLine($"o fundo da boca: neutra {Fundo(0)}, boca aberta {Fundo(1)}, sorriso {Fundo(2)} texels");
        Assert.True(Fundo(1) > Fundo(0), "a boca aberta mostra o fundo escuro da boca");
        int dif = 0;
        for (int i = 0; i < tim.H * RostoPs1.Celula; i++)
            if (tim.Idx[i / RostoPs1.Celula * tim.W + i % RostoPs1.Celula] != tim.Idx[i / RostoPs1.Celula * tim.W + 2 * RostoPs1.Celula + i % RostoPs1.Celula]) dif++;
        Assert.True(dif > 0, "o sorriso muda a célula");

        // pelo projeto: a TIM na biblioteca, o lugar na VRAM e a tabela do rosto no characters_data.c
        string dir = Path.Combine(Path.GetTempPath(), "rosto_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "src"));
        try
        {
            ConstrucaoConsole.SalvarPs1(dir, p, out ConstrucaoResultado info2);
            string nome = RostoPs1.NomeTextura(p.Nome);
            Assert.True(File.Exists(Path.Combine(dir, "assets", "textures", $"tex_{nome}.tim")));
            CharacterBuildResult b = CharacterBuilder.Build(dir);
            Assert.True(b.Ok, string.Join("; ", b.Problems));
            BakedFace f = Assert.Single(CharacterBuilder.Faces(dir, b.Characters, []));
            BakedPart cabeca = b.Characters[0].Parts[f.Part];
            Assert.Equal("Cabeça", cabeca.Name);
            Assert.Equal(cabeca.Triangles.Length - info2.Rosto!.Triangulos.Length, f.TriFirst);
            Assert.Equal(6 * info2.Rosto.Triangulos.Length, f.Uv.Length);
            Assert.Equal(RostoPs1.SomaPixels(info2.Rosto.Tim), f.PixelSum);
            Ps1Engine.Core.Textures.PlannedTexture tex = Ps1Engine.Core.Textures.TexturePlan.Build(dir).Find(nome)!;
            Assert.All(f.Uv.Where((_, i) => i % 2 == 0), u => Assert.InRange(u, tex.UOffset, tex.UOffset + RostoPs1.Celula - 1));
            string data = File.ReadAllText(Path.Combine(dir, "src", "characters_data.c"));
            Assert.Contains("const CharFace g_CharFaces[1]", data);
            Assert.Contains("\"neutro\", \"boca aberta\", \"sorriso\"", data);
            Assert.Contains(tex.CdPath.Replace("\\", "\\\\", StringComparison.Ordinal), data);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
        // sem o rosto: nenhum triângulo com UV
        var (sem, infoSem) = ConstrucaoConsole.Ps1(p, rosto: false, corpo: false);
        Assert.Null(infoSem.Rosto);
        Assert.DoesNotContain(sem.SelectMany(o => o.Mesh.Triangles), t => t.Uv != null);
    }

    /// <summary>Lê uma TIM de 4 bits (a conta à parte do teste: o formato da TIM, sem o código do Studio).</summary>
    private static (int Bpp, int W, int H, ushort[] Clut, byte[] Idx) LerTim4(byte[] d)
    {
        uint flag = BitConverter.ToUInt32(d, 4);
        int pos = 8;
        int clutLen = (int)BitConverter.ToUInt32(d, pos);
        var clut = new ushort[16];
        for (int i = 0; i < 16; i++) clut[i] = BitConverter.ToUInt16(d, pos + 12 + i * 2);
        pos += clutLen;
        int wUnits = BitConverter.ToUInt16(d, pos + 8), h = BitConverter.ToUInt16(d, pos + 10);
        int w = wUnits * 4;
        var idx = new byte[w * h];
        for (int i = 0; i < w * h; i++) idx[i] = (byte)((d[pos + 12 + i / 2] >> ((i & 1) * 4)) & 15);
        return ((flag & 3) == 0 ? 4 : 8, w, h, clut, idx);
    }
}
