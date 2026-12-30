using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>O que o personagem editado vira no console e os números conferidos.</summary>
public sealed record ConstrucaoResultado(int Triangulos, int Ossos, int Pecas, List<string> Avisos)
{
    /// <summary>O rosto do PS1 com textura (DT-233; null = sem): a TIM vai para a biblioteca de texturas do projeto.</summary>
    public RostoResultado? Rosto { get; init; }

    /// <summary>A textura do corpo do PS1 (27/10; o PNG da IA, null = o corpo liso): vai para a biblioteca de texturas.</summary>
    public byte[]? Corpo { get; init; }
}

/// <summary>
/// Monta o personagem editado para cada console (item 53): junta o corpo e as peças presas aos encaixes, aplica as cores
/// das faixas, reduz o esqueleto de edição e confere o orçamento antes de gravar.
/// <list type="bullet">
/// <item><b>PS2</b> (<see cref="Ps2"/>): o .glb que o jogador e os atores leem; até 30 ossos e 2 pesos por vértice;
/// <see cref="IaHumano.MaxTriangulos"/> (jogador) ou <see cref="IaHumano.MaxTriangulosAtor"/> (ator) triângulos; as
/// expressões como alvos de morph (o <c>ps2.morph_pesos</c> da DT-102).</item>
/// <item><b>PS1</b> (<see cref="Ps1"/>): o personagem de peças rígidas do <see cref="CharacterBuilder"/>
/// (<c>characters/*.ps1char.json</c>), até <see cref="CharacterBuilder.MaxTriangles"/> triângulos, a cor de cada
/// triângulo (27/10: e, no personagem da IA, a textura do corpo com a UV de cada triângulo), as animações do personagem pronto com as juntas do personagem
/// novo, a mandíbula como peça (o lip-sync do PS1 gira a peça "Mandíbula") e as peças presas dentro da peça do osso do
/// encaixe (o mesmo número de peças: o orçamento da mistura de animações).</item>
/// </list>
/// </summary>
public static class ConstrucaoConsole
{
    /// <summary>A troca do espaço do jogo de PS2 para o do PS1 (e de volta): um giro de 180° em Z.</summary>
    private static Vector3 Conj(Vector3 v) => new(-v.X, -v.Y, v.Z);

    /// <summary>
    /// O personagem no PS2: o corpo (reduzido se passar de <paramref name="maxTriangulos"/> menos as peças), as peças com
    /// peso 1 no osso do encaixe e o rig reduzido com os <paramref name="extras"/> (null = só a mandíbula,
    /// <see cref="ReducaoConsole.ExtrasComDedos"/>: a boca mexe na fala e os dedos animam, DT-236).
    /// </summary>
    public static (IaHumanoResultado Glb, ConstrucaoResultado Info) Ps2(PersonagemEditavel origem, int maxTriangulos = IaHumano.MaxTriangulos, IEnumerable<string>? extras = null,
        IReadOnlyList<IReadOnlyDictionary<FaixaCor, Vector3>>? variacoes = null)
    {
        var avisos = new List<string>();
        PersonagemEditavel p = PaletaFaixas.Aplicar(origem);
        int tPecas = p.Pecas.Sum(x => x.Tris.Count);
        if (tPecas >= maxTriangulos) throw new IaException($"As peças presas somam {tPecas} triângulos: não sobra nada do limite de {maxTriangulos} para o corpo.");
        if (p.Triangulos > maxTriangulos)
        {
            int antes = p.Tris.Count;
            List<IaGlbMorph> expr = p.Expressoes;
            PersonagemEditavel r = p.Reduzido(maxTriangulos - tPecas);
            // as expressões voltam pelo vértice mais perto do original
            r.Expressoes = [.. expr.Select(m => new IaGlbMorph(m.Nome, [.. r.Pos.Select(q => m.Delta[p.Perto(q)])]))];
            r.Pecas = p.Pecas;
            p = r;
            avisos.Add($"o corpo foi reduzido de {antes} para {p.Tris.Count} triângulos (o limite é {maxTriangulos} com as peças)");
        }
        EsqueletoEditado e = p.Edicao;
        IaRigResultado rig = ReducaoConsole.ParaPs2(e, extras ?? ReducaoConsole.ExtrasComDedos(e));
        List<string> conf = ReducaoConsole.ConferirPs2(rig);
        if (conf.Count > 0) throw new IaException("O esqueleto reduzido não cabe no PS2: " + string.Join("; ", conf));
        string[] nomes = [.. rig.Ossos.Select(o => o.Nome)];
        string[] mapa = ReducaoConsole.Mapa(e, new HashSet<string>(nomes, StringComparer.Ordinal));

        var pos = new List<Vector3>(p.Pos);
        var tris = new List<(int, int, int)>(p.Tris.Select(t => (t.A, t.B, t.C)));
        var st = new List<Vector2[]?>(p.St);
        var cor = new List<Vector3>(p.Cor);
        var pesos = new List<(int[], float[])>(rig.Pesos);
        var encs = Encaixes.Ajustar(e);
        // PA3: a espera com a arma na mão (os clipes parado_arma_baixa e parado_arma_pronta; o "parado" vira o escolhido)
        rig = rig with
        {
            Clipes = EsperaArma.Acrescentar(rig, p.Pecas,
                n => encs.FirstOrDefault(x => x.Nome == n) is { } en ? (Array.IndexOf(nomes, mapa[en.Osso]), en.Espaco) : null, avisos),
        };
        // com textura: as peças ganham um pedaço livre dela (a cor delas troca pela paleta) e a textura vai em índices por faixa
        byte[]? textura = p.Textura;
        Vector2[]?[][]? stPecas = null;
        IaGlbPaleta? paleta = null;
        if (p.Textura != null)
        {
            var (tex2, faixaTexel, sts) = PaletaFaixas.AmostrasDasPecas(p);
            int semLugar = sts.Sum(x => x.Count(s => s == null));
            if (semLugar > 0) avisos.Add($"{semLugar} triângulos das peças ficaram sem lugar na textura (a cor deles não troca pela paleta)");
            PersonagemEditavel comPecas = p.Clone();
            comPecas.Textura = tex2;
            comPecas.FaixaTexel = faixaTexel;
            TexturaIndexada ti = PaletaFaixas.Indexar(comPecas, 8);
            var pals = new List<uint[]>();
            pals.Add([.. ti.Paleta.Select(PaletaFaixas.Rgb)]);
            foreach (var v in variacoes ?? [])
            {
                if (pals.Count >= Ps1Engine.Core.Ps2.Ps2Personagem.MaxPaletas) break;
                pals.Add([.. PaletaFaixas.Variacao(ti, v).Select(PaletaFaixas.Rgb)]);
            }
            textura = PaletaFaixas.Png(ti, ti.Paleta);
            stPecas = sts;
            paleta = new IaGlbPaleta(ti.Lado, ti.Indices, pals, ["base", .. Enumerable.Range(1, pals.Count - 1).Select(i => $"variação {i}")], ti.Transparente);
            if (ti.Transparente >= 0) avisos.Add("as pontas das mechas ficam recortadas pelo alfa no PS2 (o teste de alfa do desenho do personagem)");
        }
        for (int k = 0; k < p.Pecas.Count; k++)
        {
            PecaPresa peca = p.Pecas[k];
            EncaixeEditado enc = encs.FirstOrDefault(x => x.Nome == peca.Encaixe) ?? throw new IaException($"A peça {peca.Nome} está no encaixe \"{peca.Encaixe}\", que não existe.");
            Matrix4x4 m = peca.Ajuste() * enc.Espaco;
            int osso = Array.IndexOf(nomes, mapa[enc.Osso]);
            for (int t = 0; t < peca.Tris.Count; t++)
            {
                var (a, b, c) = peca.Tris[t];
                int b0 = pos.Count;
                Vector2[]? s = stPecas?[k][t];
                foreach (int v in new[] { a, b, c })
                {
                    pos.Add(Vector3.Transform(peca.Pos[v], m));
                    cor.Add(s != null ? Vector3.One : peca.CorTri[t]);
                    pesos.Add(([osso], [1f]));
                }
                tris.Add((b0, b0 + 1, b0 + 2));
                st.Add(s);
            }
        }
        var morphs = p.Expressoes.Count == 0 ? null : p.Expressoes.Select(x => new IaGlbMorph(x.Nome, [.. x.Delta, .. Enumerable.Repeat(Vector3.Zero, pos.Count - p.Pos.Count)])).ToList();
        if (morphs is { Count: > Ps1Engine.Core.Ps2.Ps2Personagem.MaxMorphs }) throw new IaException($"{morphs.Count} expressões: o PS2 aceita até {Ps1Engine.Core.Ps2.Ps2Personagem.MaxMorphs}.");
        var rigFinal = new IaRigResultado(rig.Ossos, pesos, rig.Clipes, rig.Ajuste);
        var b2 = new IaHumanoBase(p.Nome, p.Esqueleto, pos, tris, [.. st], [.. cor], textura, rigFinal, morphs, paleta);
        IaHumanoResultado r2 = IaHumano.Resultado(b2, rigFinal);
        return (r2, new ConstrucaoResultado(tris.Count, rig.Ossos.Length, p.Pecas.Count, avisos));
    }

    /// <summary>
    /// O personagem no PS1: as peças rígidas (uma por osso do console, mais a mandíbula na gente), cada triângulo na peça
    /// de maior peso, a cor de cada triângulo e as peças presas dentro da peça do osso do encaixe. Devolve a lista para o
    /// <see cref="CharacterBuilder.Save"/> (a raiz com os clipes é a primeira).
    /// </summary>
    public static (List<SceneObject> Objetos, ConstrucaoResultado Info) Ps1(PersonagemEditavel origem, int maxTriangulos = CharacterBuilder.MaxTriangles,
        IReadOnlyList<IReadOnlyDictionary<FaixaCor, Vector3>>? variacoes = null, bool dedos = false, bool rosto = true, bool corpo = true,
        byte[]? retrato = null)
    {
        var avisos = new List<string>();
        PersonagemEditavel p = PaletaFaixas.Aplicar(origem);
        int tPecas = p.Pecas.Sum(x => x.Tris.Count);
        if (tPecas >= maxTriangulos) throw new IaException($"As peças presas somam {tPecas} triângulos: não sobra nada do limite de {maxTriangulos} do PS1.");
        int alvo = retrato != null ? maxTriangulos - CabecaTriangulos : maxTriangulos;
        if (p.Triangulos > alvo)
        {
            int antes = p.Tris.Count;
            List<PecaPresa> pecas = p.Pecas;
            p = p.Reduzido(alvo - tPecas);
            p.Pecas = pecas;
            avisos.Add($"o corpo foi reduzido de {antes} para {p.Tris.Count} triângulos (o limite do PS1 é {maxTriangulos} por personagem)");
        }
        EsqueletoEditado e = p.Edicao;
        // a mandíbula vira peça na gente (gira com o lip-sync do PS1); ela tem a mesma rotação da cabeça
        // e os dedos (DT-236, desligados por padrão): os quatro de cada mão numa peça que dobra para a palma (o polegar fica
        // na mão). São 2 peças a mais na mistura de animações do jogador: o BLENDTEST mede o custo (até 4 linhas do quadro)
        string[] extras = [.. (e.Osso("Mandíbula") >= 0 && e.Ossos[e.Osso("Mandíbula")].Base == "Cabeça" ? new[] { "Mandíbula" } : []),
            .. (dedos ? AnimacaoEdicao.DedosPs1(e) : [])];
        IaRigResultado rig = ReducaoConsole.ParaPs2(e, extras);
        IaOsso[] ossos = rig.Ossos;
        int n = ossos.Length;

        // o personagem pronto: as rotações de repouso, os clipes e o perfil
        List<SceneObject> pronto = CharacterPresets.Create(p.Esqueleto, Vector3.Zero);
        SceneObject raizPronta = pronto[0];
        var porNome = pronto.Skip(1).ToDictionary(o => o.Name, StringComparer.Ordinal);
        List<(SceneObject Part, Matrix4x4 Model)> ms = CharacterRig.ModelSpace(pronto, raizPronta, null, 0);
        int ossoRaiz = Array.FindIndex(ossos, o => o.Pai < 0);
        Vector3 jt = Conj(ms.First(x => x.Part.Name == ossos[ossoRaiz].Nome).Model.Translation); // a junta da raiz no pronto (espaço do jogo)
        Vector3 jf = ossos[ossoRaiz].Liga.Translation;
        float s = jt.Y > 1e-4f ? jf.Y / jt.Y : 1;

        var inv = new Matrix4x4[n];
        for (int b = 0; b < n; b++)
            if (!Matrix4x4.Invert(ossos[b].Liga, out inv[b])) throw new IaException($"A ligação do osso {ossos[b].Nome} não se inverte.");
        // cada triângulo na peça de maior peso
        var malhas = Enumerable.Range(0, n).Select(b => new SceneMesh { Name = ossos[b].Nome, Faixas = [] }).ToArray();
        var mapaV = Enumerable.Range(0, n).Select(_ => new Dictionary<int, int>()).ToArray();
        var soma = new float[n];
        var donos = new int[p.Tris.Count];
        for (int t = 0; t < p.Tris.Count; t++)
        {
            Array.Clear(soma);
            var (a, bb, c) = p.Tris[t];
            foreach (int v in new[] { a, bb, c })
            {
                var (os, ps) = rig.Pesos[v];
                for (int k = 0; k < os.Length; k++) soma[os[k]] += ps[k];
            }
            donos[t] = Array.IndexOf(soma, soma.Max());
        }
        // o rosto com textura (DT-233): os triângulos da frente da cabeça vão por último na peça dela, com a UV da célula 0
        int ossoCabeca = Array.FindIndex(ossos, o => o.Nome == "Cabeça");
        bool cabecaLimpa = retrato != null && rosto && ossoCabeca >= 0;
        RostoResultado? rostoPs1 = !cabecaLimpa && rosto && ossoCabeca >= 0 && e.Familia is FamiliaEdicao.Humano or FamiliaEdicao.Monstro
            ? RostoPs1.Montar(p, [.. Enumerable.Range(0, p.Tris.Count).Where(t => donos[t] == ossoCabeca)])
            : null;
        // 27/10, a cabeça limpa: os triângulos da cabeça da IA (o cabelo e o rosto amassados pela redução) saem; no lugar,
        // um elipsoide do tamanho e no lugar dela, o retrato na frente (o rosto parado, a textura do rosto) e a cor do
        // cabelo atrás
        var forDaCabeca = new HashSet<int>();
        if (cabecaLimpa)
            for (int t = 0; t < p.Tris.Count; t++)
                if (donos[t] == ossoCabeca) forDaCabeca.Add(t);
        var uvRosto = new Dictionary<int, Vector2[]>();
        if (rostoPs1 != null)
            for (int i = 0; i < rostoPs1.Triangulos.Length; i++) uvRosto[rostoPs1.Triangulos[i]] = rostoPs1.Uv[i];
        // o corpo com textura (27/10): a textura da IA e o S,T de cada triângulo (a mesma convenção da UV: V para baixo)
        // 27/10: a textura da IA projetada de frente cobre só o que a câmera via; as costas e os lados ficam com a mesma
        // vista atravessando o corpo (a conta de x, y para s, t achada pelos triângulos vistos; com o UV de um atlas, como o
        // do Stable Fast 3D, a conta não fecha e nada muda)
        if (corpo && p.Textura != null && p.St.Count == p.Tris.Count)
        {
            int costas = PreencherCostas(p, out double erroProj);
            avisos.Add(costas > 0 ? $"as costas e os lados com a vista de frente: {costas} triângulos"
                                  : $"as costas ficaram lisas (a textura não é uma projeção de frente: erro {erroProj:0.000})");
        }
        // (só os triângulos com a UV numa área de verdade: a UV num ponto só é uma cor chapada, mais barata lisa)
        bool UvBoa(int t) => p.St[t] is { } s && MathF.Abs((s[1].X - s[0].X) * (s[2].Y - s[0].Y) - (s[2].X - s[0].X) * (s[1].Y - s[0].Y)) > 1e-7f;
        bool comCorpo = corpo && p.Textura != null && p.St.Count == p.Tris.Count && Enumerable.Range(0, p.Tris.Count).Any(UvBoa);
        void PorTriangulo(int t)
        {
            var (a, bb, c) = p.Tris[t];
            int dono = donos[t];
            int Vert(int v)
            {
                if (mapaV[dono].TryGetValue(v, out int i)) return i;
                malhas[dono].Positions.Add(Conj(Vector3.Transform(p.Pos[v], inv[dono])));
                return mapaV[dono][v] = malhas[dono].Positions.Count - 1;
            }
            Vector3 cm = p.CorDoTri(t) * 255;
            TriangleUv? uv = uvRosto.TryGetValue(t, out Vector2[]? q)
                ? new TriangleUv(q[0] / new Vector2(rostoPs1!.Largura, rostoPs1.Altura), q[1] / new Vector2(rostoPs1.Largura, rostoPs1.Altura), q[2] / new Vector2(rostoPs1.Largura, rostoPs1.Altura))
                : comCorpo && UvBoa(t) && p.St[t] is { } s3 ? new TriangleUv(s3[0], s3[1], s3[2]) : null;
            malhas[dono].Triangles.Add(new MeshTriangle(Vert(a), Vert(bb), Vert(c), B(cm.X), B(cm.Y), B(cm.Z)) { Uv = uv });
            malhas[dono].Faixas!.Add((byte)p.FaixaTri[t]);
        }
        // os com a textura do corpo primeiro em cada peça (o PS1 desenha os primeiros com textura e o resto liso)
        foreach (int t in Enumerable.Range(0, p.Tris.Count).Where(t => !forDaCabeca.Contains(t) && !uvRosto.ContainsKey(t) && comCorpo && UvBoa(t))) PorTriangulo(t);
        foreach (int t in Enumerable.Range(0, p.Tris.Count).Where(t => !forDaCabeca.Contains(t) && !uvRosto.ContainsKey(t) && !(comCorpo && UvBoa(t)))) PorTriangulo(t);
        (List<(Vector3, Vector3, Vector3)> Rosto, Vector2[][] Uv, byte[] Tim)? cabecaNova = null;
        if (cabecaLimpa && forDaCabeca.Count > 0)
            cabecaNova = CabecaLimpa(p, forDaCabeca, retrato!, malhas[ossoCabeca], inv[ossoCabeca]);
        if (cabecaNova is { } cn0)
            rostoPs1 = new RostoResultado(new int[cn0.Rosto.Count], cn0.Uv, ["neutro"], RostoPs1.CelulaRetrato, cn0.Tim, RostoPs1.CelulaRetrato, RostoPs1.CelulaRetrato);

        // as variações de cor por faixa (53f): no PS1 a cor de cada triângulo da faixa troca no desenho (o pad do RenderTri)
        CharacterProfile? perfil = raizPronta.Profile;
        if (variacoes is { Count: > 0 })
        {
            FaixaCor[] ordem = [FaixaCor.Pele, FaixaCor.Olhos, FaixaCor.Cabelo, FaixaCor.Roupa1, FaixaCor.Roupa2];
            List<int[]> pals = [.. variacoes.Take(CharacterProfile.MaxPaletas).Select(v => ordem.Select(f => v.TryGetValue(f, out Vector3 c) ? (int)PaletaFaixas.Rgb(c) : -1).ToArray())];
            perfil = (perfil ?? new CharacterProfile()) with { Paletas = pals };
        }
        if (rostoPs1 != null)
            perfil = (perfil ?? new CharacterProfile()) with
            {
                RostoTextura = RostoPs1.NomeTextura(p.Nome), RostoExpressoes = rostoPs1.Expressoes, RostoCelula = rostoPs1.Celula,
                RostoTriangulos = rostoPs1.Triangulos.Length,
            };
        if (comCorpo)
            perfil = (perfil ?? new CharacterProfile()) with { CorpoTextura = NomeTexturaCorpo(p.Nome) };
        var raiz = new SceneObject { Name = p.Nome, Mesh = new SceneMesh { Name = p.Nome }, Kind = ObjectKind.Entity, Profile = perfil };
        var objs = new List<SceneObject> { raiz };
        var obj = new SceneObject[n];
        for (int b = 0; b < n; b++)
        {
            Vector3 rest = porNome.TryGetValue(ossos[b].Nome, out SceneObject? po) ? po.RotationDegrees : Vector3.Zero;
            obj[b] = new SceneObject
            {
                Name = ossos[b].Nome, Mesh = malhas[b], Kind = ObjectKind.Entity, RotationDegrees = rest,
                Position = ossos[b].Pai < 0 ? Conj(ossos[b].Liga.Translation) : Conj(ossos[b].Local),
                ParentId = ossos[b].Pai < 0 ? raiz.Id : obj[ossos[b].Pai].Id,
            };
            objs.Add(obj[b]);
        }
        // as peças presas entram na malha da peça do osso do encaixe (no espaço dela): o personagem fica com as mesmas peças
        // (cada peça a mais custa um desenho e a mistura de animações dela por quadro: o orçamento do BLENDTEST)
        string[] nomes = [.. ossos.Select(o => o.Nome)];
        string[] mapa = ReducaoConsole.Mapa(e, new HashSet<string>(nomes, StringComparer.Ordinal));
        var encs = Encaixes.Ajustar(e);
        foreach (PecaPresa peca in p.Pecas)
        {
            EncaixeEditado enc = encs.FirstOrDefault(x => x.Nome == peca.Encaixe) ?? throw new IaException($"A peça {peca.Nome} está no encaixe \"{peca.Encaixe}\", que não existe.");
            int b = Array.IndexOf(nomes, mapa[enc.Osso]);
            Matrix4x4 m = peca.Ajuste() * enc.Espaco * inv[b];
            SceneMesh malha = malhas[b];
            int b0 = malha.Positions.Count;
            malha.Positions.AddRange(peca.Pos.Select(v => Conj(Vector3.Transform(v, m))));
            for (int t = 0; t < peca.Tris.Count; t++)
            {
                Vector3 cm = peca.CorTri[t] * 255;
                malha.Triangles.Add(new MeshTriangle(peca.Tris[t].A + b0, peca.Tris[t].B + b0, peca.Tris[t].C + b0, B(cm.X), B(cm.Y), B(cm.Z)));
                malha.Faixas!.Add((byte)peca.Faixa);
            }
        }
        // o rosto por último na peça da cabeça (depois do cabelo e da barba presos nela): o PS1 desenha do tri_first ao fim
        if (cabecaNova == null) foreach (int t in rostoPs1?.Triangulos ?? []) PorTriangulo(t);
        if (cabecaNova is { } cn)
        {
            SceneMesh mc = malhas[ossoCabeca];
            for (int i = 0; i < cn.Rosto.Count; i++)
            {
                var (a, bb, c) = cn.Rosto[i];
                int b0 = mc.Positions.Count;
                mc.Positions.AddRange([a, bb, c]);
                Vector2 cel = new(RostoPs1.CelulaRetrato, RostoPs1.CelulaRetrato);
                mc.Triangles.Add(new MeshTriangle(b0, b0 + 1, b0 + 2, 200, 170, 150) { Uv = new TriangleUv(cn.Uv[i][0] / cel, cn.Uv[i][1] / cel, cn.Uv[i][2] / cel) });
                mc.Faixas!.Add((byte)FaixaCor.Pele);
            }
        }
        // os clipes do pronto com as juntas do personagem novo (as peças que o pronto não tem ficam paradas; os dedos
        // dobram na pose da mão de cada clipe, e o "fechar_mao" é o "parado" com o punho, DT-236)
        var clipes = new List<AnimationClip>();
        int[] dedosPs1 = [.. Enumerable.Range(0, n).Where(b => AnimacaoEdicao.DedosPs1(e).Contains(ossos[b].Nome))];
        List<AnimationClip> prontos = [.. raizPronta.Clips ?? []];
        if (dedosPs1.Length > 0 && prontos.FirstOrDefault(x => x.Name == "parado") is { } parado && prontos.All(x => x.Name != "fechar_mao"))
            prontos.Add(new AnimationClip("fechar_mao", parado.FrameCount, false, parado.Tracks));
        foreach (AnimationClip c in prontos)
        {
            var trilhas = new Dictionary<string, IReadOnlyList<Keyframe>>(StringComparer.Ordinal);
            foreach (var (parte, chaves) in c.Tracks)
            {
                int b = Array.IndexOf(nomes, parte);
                if (b < 0) continue;
                trilhas[parte] = [.. chaves.Select(k => k with
                {
                    Position = ossos[b].Pai < 0 ? Conj(jf) + (k.Position - Conj(jt)) * s : Conj(ossos[b].Local),
                })];
            }
            foreach (int b in dedosPs1)
            {
                // o giro local da curva no espaço do PS1 (o mesmo giro de 180° em Z da troca de espaço: P·R·P)
                Matrix4x4 r = AnimacaoEdicao.CurvaLocal(e, ossos[b], AnimacaoEdicao.PoseDoClipe(c.Name));
                Matrix4x4 p1 = Matrix4x4.CreateScale(-1, -1, 1) * r * Matrix4x4.CreateScale(-1, -1, 1);
                trilhas[ossos[b].Nome] = [new Keyframe(0, Conj(ossos[b].Local), SceneDocument.EulerXyzDegrees(p1))];
            }
            clipes.Add(new AnimationClip(c.Name, c.FrameCount, c.Loop, trilhas));
        }
        raiz.Clips = clipes;
        int total = objs.Sum(o => o.Mesh.Triangles.Count);
        if (total > maxTriangulos) throw new IaException($"O personagem do PS1 ficou com {total} triângulos (o limite é {maxTriangulos}).");
        if (rostoPs1 != null)
            avisos.Add($"o rosto do PS1 com textura: {rostoPs1.Triangulos.Length} triângulos e {rostoPs1.Expressoes.Length} expressões ({string.Join(", ", rostoPs1.Expressoes)}), a TIM de {rostoPs1.Largura}x{rostoPs1.Altura} em {(retrato != null ? 8 : 4)} bits{(retrato != null ? " (o retrato)" : "")}");
        if (comCorpo)
            avisos.Add($"o corpo do PS1 com textura: {Enumerable.Range(0, p.Tris.Count).Count(t => !uvRosto.ContainsKey(t) && UvBoa(t))} triângulos com a textura da IA (até {LadoCorpo}x{LadoCorpo}, 8 bits)");
        return (objs, new ConstrucaoResultado(total, n, p.Pecas.Count, avisos) { Rosto = rostoPs1, Corpo = comCorpo ? p.Textura : null });
    }

    /// <summary>
    /// Os triângulos sem S,T de um personagem com a textura projetada de frente ganham a mesma projeção (s = a·x + b·y + c,
    /// t = d·x + e·y + f pelos mínimos quadrados nos cantos com S,T). Só se a conta fecha (erro médio abaixo de 5% da
    /// textura: a projeção de frente da IA, com a malha nivelada depois, fica perto de 2,5%); num atlas de UV não muda nada.
    /// </summary>
    public static int PreencherCostas(PersonagemEditavel p, out double erroMedio)
    {
        erroMedio = double.NaN;
        // as somas da regressão de s e t em x, y, 1
        double sxx = 0, sxy = 0, sx = 0, syy = 0, sy = 0, n = 0, sxs = 0, sys = 0, ss = 0, sxt = 0, syt = 0, st = 0;
        for (int t = 0; t < p.Tris.Count; t++)
        {
            if (p.St[t] is not { } q) continue;
            var (a, b, c) = p.Tris[t];
            int[] vs = [a, b, c];
            for (int k = 0; k < 3; k++)
            {
                double x = p.Pos[vs[k]].X, y = p.Pos[vs[k]].Y;
                sxx += x * x; sxy += x * y; sx += x; syy += y * y; sy += y; n++;
                sxs += x * q[k].X; sys += y * q[k].X; ss += q[k].X;
                sxt += x * q[k].Y; syt += y * q[k].Y; st += q[k].Y;
            }
        }
        if (n < 30) return 0;
        double[,] m = { { sxx, sxy, sx }, { sxy, syy, sy }, { sx, sy, n } };
        double[]? cs = Resolver(m, [sxs, sys, ss]), ct = Resolver(m, [sxt, syt, st]);
        if (cs == null || ct == null) return 0;
        Vector2 Proj(Vector3 v) => new((float)(cs[0] * v.X + cs[1] * v.Y + cs[2]), (float)(ct[0] * v.X + ct[1] * v.Y + ct[2]));
        double erro = 0;
        int ne = 0;
        for (int t = 0; t < p.Tris.Count; t++)
        {
            if (p.St[t] is not { } q) continue;
            var (a, b, c) = p.Tris[t];
            erro += (Proj(p.Pos[a]) - q[0]).Length() + (Proj(p.Pos[b]) - q[1]).Length() + (Proj(p.Pos[c]) - q[2]).Length();
            ne += 3;
        }
        erroMedio = erro / Math.Max(1, ne);
        if (erroMedio > 0.05) return 0; // não é uma projeção de frente
        int feitos = 0;
        for (int t = 0; t < p.Tris.Count; t++)
        {
            if (p.St[t] != null) continue;
            var (a, b, c) = p.Tris[t];
            p.St[t] = [Vector2.Clamp(Proj(p.Pos[a]), Vector2.Zero, Vector2.One), Vector2.Clamp(Proj(p.Pos[b]), Vector2.Zero, Vector2.One),
                Vector2.Clamp(Proj(p.Pos[c]), Vector2.Zero, Vector2.One)];
            feitos++;
        }
        return feitos;
    }

    private static double[]? Resolver(double[,] m, double[] r)
    {
        double det = m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1]) - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0]) + m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
        if (Math.Abs(det) < 1e-12) return null;
        double D(int col)
        {
            var k = (double[,])m.Clone();
            for (int i = 0; i < 3; i++) k[i, col] = r[i];
            return k[0, 0] * (k[1, 1] * k[2, 2] - k[1, 2] * k[2, 1]) - k[0, 1] * (k[1, 0] * k[2, 2] - k[1, 2] * k[2, 0]) + k[0, 2] * (k[1, 0] * k[2, 1] - k[1, 1] * k[2, 0]);
        }
        return [D(0) / det, D(1) / det, D(2) / det];
    }

    /// <summary>Os triângulos da cabeça limpa (o elipsoide de 8 lados e 6 faixas).</summary>
    public const int CabecaTriangulos = 80;

    /// <summary>
    /// A cabeça limpa (27/10): o elipsoide no lugar da cabeça da IA (o centro e os raios pela faixa de 10% a 90% dos
    /// vértices dela: as pontas do cabelo não esticam), de 8 lados e 6 faixas, no espaço da peça da cabeça. A metade de
    /// trás e o alto vão para a malha da peça com a cor do cabelo (a média da faixa de cima do retrato); os da frente
    /// voltam (o rosto: o retrato em projeção de frente, a mesma conta do <see cref="RostoPs1"/>) para entrar por último.
    /// </summary>
    private static (List<(Vector3, Vector3, Vector3)>, Vector2[][], byte[]) CabecaLimpa(PersonagemEditavel p, HashSet<int> tris, byte[] retrato,
        SceneMesh malha, Matrix4x4 inv)
    {
        var vs = tris.SelectMany(t => new[] { p.Tris[t].A, p.Tris[t].B, p.Tris[t].C }).Distinct().Select(v => p.Pos[v]).ToList();
        float Q(Func<Vector3, float> f, float q)
        {
            var o = vs.Select(f).OrderBy(x => x).ToList();
            return o[Math.Clamp((int)(q * (o.Count - 1)), 0, o.Count - 1)];
        }
        Vector3 mn = new(Q(v => v.X, 0.1f), Q(v => v.Y, 0.08f), Q(v => v.Z, 0.1f)), mx = new(Q(v => v.X, 0.9f), Q(v => v.Y, 0.97f), Q(v => v.Z, 0.9f));
        Vector3 c = (mn + mx) / 2, r = (mx - mn) / 2;
        r = new Vector3(MathF.Max(r.X, 0.07f), MathF.Max(r.Y, 0.09f), MathF.Max(r.Z, 0.08f));
        const int lados = 8, faixas = 6;
        Vector3 Ponto(int f, int l)
        {
            float lat = MathF.PI * f / faixas, lon = 2 * MathF.PI * l / lados;
            return c + new Vector3(r.X * MathF.Sin(lat) * MathF.Sin(lon), r.Y * MathF.Cos(lat), r.Z * MathF.Sin(lat) * MathF.Cos(lon));
        }
        // a cor do cabelo: a faixa de cima do retrato
        using SkiaSharp.SKBitmap img = SkiaSharp.SKBitmap.Decode(retrato) ?? throw new IaException("O retrato do rosto não abre.");
        double sr = 0, sg = 0, sb = 0;
        int n = 0;
        for (int y = 0; y < img.Height / 8; y++)
            for (int x = 0; x < img.Width; x += 2)
            {
                SkiaSharp.SKColor k = img.GetPixel(x, y);
                if (k.Red > 235 && k.Green > 235 && k.Blue > 235) continue; // o fundo branco
                sr += k.Red; sg += k.Green; sb += k.Blue; n++;
            }
        byte cr = n > 0 ? (byte)(sr / n) : (byte)90, cg = n > 0 ? (byte)(sg / n) : (byte)70, cb = n > 0 ? (byte)(sb / n) : (byte)50;
        float x0 = c.X - r.X, x1 = c.X + r.X, y0 = c.Y - r.Y * 0.95f, y1 = c.Y + r.Y * 0.95f;
        int cel = RostoPs1.CelulaRetrato;
        Vector2 Texel(Vector3 q) => new(((c.X - q.X) / (x1 - x0) + 0.5f) * (cel - 1) + 0.5f, ((c.Y - q.Y) / (y1 - y0) + 0.5f) * (cel - 1) + 0.5f);
        var rosto = new List<(Vector3, Vector3, Vector3)>();
        var uvs = new List<Vector2[]>();
        Vector3 L(Vector3 v) => Conj(Vector3.Transform(v, inv));
        void Tri(Vector3 a, Vector3 b, Vector3 d)
        {
            Vector3 m = (a + b + d) / 3;
            Vector3 nrm = Vector3.Cross(b - a, d - a);
            if (Vector3.Dot(nrm, m - c) < 0) (b, d) = (d, b); // a frente para fora
            bool frente = (m.Z - c.Z) > r.Z * 0.15f && m.Y < c.Y + r.Y * 0.75f;
            if (frente)
            {
                rosto.Add((L(a), L(b), L(d)));
                uvs.Add([Texel(a), Texel(b), Texel(d)]);
                return;
            }
            int b0 = malha.Positions.Count;
            malha.Positions.AddRange([L(a), L(b), L(d)]);
            malha.Triangles.Add(new MeshTriangle(b0, b0 + 1, b0 + 2, cr, cg, cb));
            malha.Faixas!.Add((byte)FaixaCor.Cabelo);
        }
        for (int f = 0; f < faixas; f++)
            for (int l = 0; l < lados; l++)
            {
                Vector3 a = Ponto(f, l), b = Ponto(f, l + 1), d = Ponto(f + 1, l), e2 = Ponto(f + 1, l + 1);
                if (f > 0) Tri(a, b, e2);
                if (f < faixas - 1) Tri(a, e2, d);
            }
        // a TIM do retrato (8 bits, a mesma do RostoPs1 com retrato)
        using SkiaSharp.SKBitmap peq = img.Resize(new SkiaSharp.SKImageInfo(cel, cel), SkiaSharp.SKFilterQuality.High);
        var px = new Assets.Textures.RgbaColor[cel * cel];
        for (int y = 0; y < cel; y++)
            for (int x = 0; x < cel; x++)
            {
                SkiaSharp.SKColor k = peq.GetPixel(x, y);
                px[y * cel + x] = new Assets.Textures.RgbaColor(Math.Max(k.Red, (byte)8), Math.Max(k.Green, (byte)8), Math.Max(k.Blue, (byte)8));
            }
        return (rosto, [.. uvs], Assets.Textures.TimTextureCompiler.Compile(cel, cel, px, Assets.Textures.TimBppMode.Bpp8));
    }

    /// <summary>O lado da textura do corpo no PS1: 128 texels (8 bits: uma página inteira da VRAM, 16 KB).</summary>
    public const int LadoCorpo = 128;

    /// <summary>O nome da textura do corpo na biblioteca (4 letras, como as outras): "co" e um número do nome do personagem.</summary>
    public static string NomeTexturaCorpo(string personagem)
    {
        uint h = 2166136261;
        foreach (char ch in personagem) h = (h ^ ch) * 16777619;
        return $"co{h & 0xFF:x2}";
    }

    /// <summary>A textura do corpo para a biblioteca: até <see cref="LadoCorpo"/> (lados em potência de 2), 4 bits se couber em 16 cores, senão 8.</summary>
    public static void GravarTexturaCorpo(string projeto, string nome, byte[] png)
    {
        using SkiaSharp.SKBitmap bmp = SkiaSharp.SKBitmap.Decode(png) ?? throw new IaException("A textura do corpo não abre.");
        static int Pot(int v)
        {
            int q = 8;
            while (q * 2 <= Math.Min(v, LadoCorpo)) q *= 2;
            return q;
        }
        int w = Pot(bmp.Width), h = Pot(bmp.Height);
        using SkiaSharp.SKBitmap img = bmp.Resize(new SkiaSharp.SKImageInfo(w, h), SkiaSharp.SKFilterQuality.High);
        // a sangria: o fundo branco da vista (o que sobra em volta do personagem) toma a cor do vizinho do personagem,
        // passo a passo (os triângulos da borda e das costas não pegam o branco)
        var rgb = new (int R, int G, int B)[w * h];
        var fundo = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                SkiaSharp.SKColor k = img.GetPixel(x, y);
                rgb[y * w + x] = (k.Red, k.Green, k.Blue);
                fundo[y * w + x] = k.Red > 235 && k.Green > 235 && k.Blue > 235;
            }
        for (int passo = 0; passo < 64 && fundo.Contains(true) && !fundo.All(f => f); passo++)
        {
            var novo = (bool[])fundo.Clone();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (!fundo[i]) continue;
                    int sr = 0, sg = 0, sb = 0, n = 0;
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx < 0 || yy < 0 || xx >= w || yy >= h || fundo[yy * w + xx]) continue;
                        var q = rgb[yy * w + xx];
                        sr += q.R; sg += q.G; sb += q.B; n++;
                    }
                    if (n == 0) continue;
                    rgb[i] = (sr / n, sg / n, sb / n);
                    novo[i] = false;
                }
            fundo = novo;
        }
        var px = new Assets.Textures.RgbaColor[w * h];
        var cores = new HashSet<int>();
        for (int i = 0; i < w * h; i++)
        {
            var (r, g, bb) = rgb[i];
            px[i] = new Assets.Textures.RgbaColor((byte)r, (byte)g, (byte)bb, 255);
            cores.Add((r >> 3) << 10 | (g >> 3) << 5 | bb >> 3);
        }
        Textures.TextureLibrary.Save(projeto, nome, w, h, px, eightBit: cores.Count > 16);
    }

    private static byte B(float x) => (byte)Math.Clamp(MathF.Round(x), 0, 255);

    /// <summary>Grava o personagem do PS1 em <c>characters/</c> do projeto (o nome do arquivo sai do nome do personagem).</summary>
    public static string SalvarPs1(string projeto, PersonagemEditavel p, out ConstrucaoResultado info, IReadOnlyList<IReadOnlyDictionary<FaixaCor, Vector3>>? variacoes = null,
        bool dedos = false, bool rosto = true, int maxTriangulos = CharacterBuilder.MaxTriangles, byte[]? retrato = null)
    {
        (List<SceneObject> objs, info) = Ps1(p, Math.Clamp(maxTriangulos, 100, CharacterBuilder.MaxTriangles), variacoes, dedos, rosto, retrato: retrato);
        // a textura do corpo (27/10) na biblioteca de texturas: o alocador dá a ela um lugar fixo na VRAM
        if (info.Corpo is { } corpoPng && objs[0].Profile?.CorpoTextura is { } nomeCorpo) GravarTexturaCorpo(projeto, nomeCorpo, corpoPng);
        // a TIM do rosto (DT-233) na biblioteca de texturas: o alocador dá a ela um lugar fixo na VRAM
        if (info.Rosto is { } r && objs[0].Profile?.RostoTextura is { } nome)
        {
            string dir = Path.Combine(projeto, "assets", "textures");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, Textures.TextureLibrary.Prefix + nome + ".tim"), r.Tim);
        }
        return CharacterBuilder.Save(projeto, objs, objs[0]);
    }
}
