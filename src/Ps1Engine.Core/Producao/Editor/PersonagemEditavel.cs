using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using SkiaSharp;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>As faixas da paleta do personagem (53f): trocar a cor de uma faixa é trocar só as entradas dela na paleta.</summary>
public enum FaixaCor : byte
{
    Outro = 0,
    Pele = 1,
    Olhos = 2,
    Cabelo = 3,
    Roupa1 = 4,
    Roupa2 = 5,
}

/// <summary>
/// Uma peça presa a um encaixe (53b): o objeto (uma arma, um chapéu, uma mochila, o cabelo...) no espaço dele (a pega na
/// origem, o comprimento em +Y, a frente em +Z, em metros, Y para cima como o jogo de PS2), a cor de cada triângulo, a
/// faixa da paleta, o encaixe e o ajuste fino (a posição em metros, o giro em graus e a escala, no espaço do encaixe).
/// </summary>
public sealed class PecaPresa
{
    public string Nome { get; set; } = "peça";
    public string Encaixe { get; set; } = "MãoD";
    public List<Vector3> Pos { get; set; } = [];
    public List<(int A, int B, int C)> Tris { get; set; } = [];
    public List<Vector3> CorTri { get; set; } = [];
    public FaixaCor Faixa { get; set; } = FaixaCor.Outro;
    public Vector3 Posicao { get; set; }
    public Vector3 GiroGraus { get; set; }
    public float Escala { get; set; } = 1;

    /// <summary>"cabelo", "barba"... (53f) ou vazio (uma peça qualquer).</summary>
    public string Tipo { get; set; } = "";

    /// <summary>PA3: a espera com a arma na mão ("baixa", "pronta" ou vazio; <see cref="EsperaArma"/>).</summary>
    public string Espera { get; set; } = "";

    /// <summary>PA3: na espera, a cabeça vira para os lados.</summary>
    public bool OlharLados { get; set; }

    /// <summary>PA3: a arma de 2 mãos (a outra mão vai à arma pelo IK).</summary>
    public bool DuasMaos { get; set; }

    /// <summary>
    /// As mechas (DT-230): por triângulo, o U,V dos 3 cantos no desenho das mechas (0..1; V = 1 é a ponta), ou null (o
    /// triângulo fica com a cor lisa). No PS2 o desenho vai para um pedaço da textura com as pontas transparentes (o alfa
    /// da paleta), recortadas pelo teste de alfa no console. Null = a peça não tem mechas.
    /// </summary>
    public List<Vector2[]?>? Mechas { get; set; }

    public PecaPresa Clone() => new()
    {
        Nome = Nome, Encaixe = Encaixe, Pos = [.. Pos], Tris = [.. Tris], CorTri = [.. CorTri], Faixa = Faixa, Posicao = Posicao,
        GiroGraus = GiroGraus, Escala = Escala, Tipo = Tipo, Espera = Espera, OlharLados = OlharLados, DuasMaos = DuasMaos, Mechas = Mechas == null ? null : [.. Mechas.Select(m => m == null ? null : (Vector2[])m.Clone())],
    };

    /// <summary>O ajuste fino como matriz (escala, giro em X, Y, Z e a posição), no espaço do encaixe.</summary>
    public Matrix4x4 Ajuste() =>
        Matrix4x4.CreateScale(Escala) *
        Matrix4x4.CreateFromYawPitchRoll(GiroGraus.Y * MathF.PI / 180, GiroGraus.X * MathF.PI / 180, GiroGraus.Z * MathF.PI / 180) *
        Matrix4x4.CreateTranslation(Posicao);
}

/// <summary>
/// O personagem aberto no editor (item 53): a malha no espaço do jogo de PS2 (Y para cima, a frente em +Z, a esquerda em
/// +X, os pés em Y = 0, metros), o S,T dos 3 cantos de cada triângulo (null = sem textura), a cor de cada vértice, a
/// faixa da paleta de cada triângulo, a textura, o rig do console (os ossos que as animações mexem e os pesos), as peças
/// presas aos encaixes e as expressões (alvos de morph). O esqueleto de edição detalhado (<see cref="Edicao"/>) é
/// recalculado do rig e da malha. Fica em <c>edicao.json</c> + <c>edicao_textura.png</c> na pasta do objeto.
/// </summary>
public sealed class PersonagemEditavel
{
    public const string Arquivo = "edicao.json";
    public const string ArquivoTextura = "edicao_textura.png";

    public string Nome { get; set; } = "personagem";

    /// <summary>O personagem pronto do esqueleto do rig ("Humano", "Cão monstro"...).</summary>
    public string Esqueleto { get; set; } = "Humano";

    public FamiliaEdicao Familia { get; set; } = FamiliaEdicao.Humano;

    /// <summary>Feito pelas IAs (a malha do TripoSR/SF3D com o rig ajustado), não um pronto do Studio.</summary>
    public bool DaIa { get; set; }
    public List<Vector3> Pos { get; set; } = [];
    public List<(int A, int B, int C)> Tris { get; set; } = [];
    public List<Vector2[]?> St { get; set; } = [];
    public List<Vector3> Cor { get; set; } = [];
    public List<FaixaCor> FaixaTri { get; set; } = [];
    public byte[]? Textura { get; set; }

    /// <summary>A faixa forçada de cada texel (0 = a do triângulo; senão a faixa + 1): a barba e as sobrancelhas pintadas
    /// no rosto ficam na faixa do cabelo (53f).</summary>
    public byte[]? FaixaTexel { get; set; }
    public required IaRigResultado Rig { get; set; }
    public List<PecaPresa> Pecas { get; set; } = [];

    /// <summary>As expressões (53e): o deslocamento de cada vértice do corpo (vão para o .glb como alvos de morph).</summary>
    public List<IaGlbMorph> Expressoes { get; set; } = [];

    /// <summary>As cores trocadas por faixa (53f): a cor nova de cada faixa (null = a original).</summary>
    public Dictionary<FaixaCor, Vector3> CoresFaixa { get; set; } = [];

    private EsqueletoEditado? _edicao;

    /// <summary>O esqueleto de edição ajustado ao rig e à malha de agora.</summary>
    public EsqueletoEditado Edicao => _edicao ??= EsqueletoEdicao.Ajustar(Rig, Pos, Tris, Esqueleto, Familia);

    /// <summary>Avisa que a malha ou o rig mudaram (o esqueleto de edição é refeito na próxima leitura).</summary>
    public void Mudou() => _edicao = null;

    public int Triangulos => Tris.Count + Pecas.Sum(p => p.Tris.Count);

    // ------------------------------------------------------------------ de onde vem

    /// <summary>Do personagem por IA (<see cref="IaHumano.Preparar"/>).</summary>
    public static PersonagemEditavel DeIa(IaHumanoBase b)
    {
        var p = new PersonagemEditavel
        {
            Nome = b.Nome, Esqueleto = b.Esqueleto, Familia = EsqueletoEdicao.FamiliaDe(b.Esqueleto), DaIa = true, Pos = [.. b.Pos],
            Tris = [.. b.Tris.Select(t => (t.Item1, t.Item2, t.Item3))], St = [.. b.St], Cor = [.. b.CorV], Textura = b.TexturaPng, Rig = b.Rig,
        };
        p.FaixaTri = [.. Enumerable.Repeat(FaixaCor.Outro, p.Tris.Count)];
        p.FaixasPelasPartes();
        return p;
    }

    /// <summary>
    /// Da pasta de um personagem por IA da Produção IA (<c>assets/ia/&lt;nome&gt;</c>): o <c>edicao.json</c> se já existe;
    /// senão refeito da malha da IA (<c>malha_ia.json</c>), da vista e, do Stable Fast 3D, da textura assada.
    /// </summary>
    public static PersonagemEditavel DaPastaIa(string pasta)
    {
        if (Ler(pasta) is { } salvo) return salvo;
        IaObjeto o = IaObjeto.Load(pasta);
        if (o.Regra.Modelagem != IaModelagem.IaEsqueleto) throw new IaException($"\"{o.Nome}\" não é um personagem por IA (o tipo é {o.Tipo}).");
        string raw = Path.Combine(pasta, "malha_ia.json");
        if (!File.Exists(raw) || o.Imagem.Length == 0) throw new IaException("Falta a malha da IA (malha_ia.json) ou a vista: rode as Imagens e a Modelagem.");
        string assada = Path.Combine(pasta, "textura_assada.png");
        byte[]? tex = o.MotorModelagem == "sf3d" && File.Exists(assada) ? File.ReadAllBytes(assada) : null;
        IaHumanoBase b = IaHumano.Preparar(File.ReadAllText(raw), File.ReadAllBytes(Path.Combine(pasta, o.Imagem)), o.Esqueleto, o.Nome, o.AlturaMetros,
            o.Regra.MaxFaces, tex);
        return DeIa(b);
    }

    /// <summary>
    /// De um personagem pronto do Studio (as caixas coloridas; serve ao PS1 e ao PS2): a malha das peças no espaço do
    /// jogo e o rig do <see cref="IaRig"/> (que, nas caixas, cai no ajuste pela caixa: o esqueleto do pronto).
    /// </summary>
    public static PersonagemEditavel DePronto(string preset, float altura = 1.75f)
    {
        List<SceneObject> objs = CharacterPresets.Create(preset, Vector3.Zero);
        var pos = new List<Vector3>();
        var tris = new List<(int, int, int)>();
        var cor = new List<Vector3>();
        foreach (var (part, model) in CharacterRig.ModelSpace(objs, objs[0], null, 0))
        {
            int b0 = pos.Count;
            // do espaço do PS1 (Y para baixo, a esquerda em -X) para o do jogo de PS2: um giro de 180° em Z
            pos.AddRange(part.Mesh.Positions.Select(v => Vector3.Transform(v * part.Scale, model) * new Vector3(-1, -1, 1)));
            foreach (MeshTriangle t in part.Mesh.Triangles) tris.Add((t.I0 + b0, t.I1 + b0, t.I2 + b0));
            for (int i = 0; i < part.Mesh.Positions.Count; i++)
            {
                MeshTriangle? t = part.Mesh.Triangles.FirstOrDefault(x => x.I0 == i || x.I1 == i || x.I2 == i);
                cor.Add(t is { } tt ? new Vector3(tt.R, tt.G, tt.B) / 255f : new Vector3(0.7f));
            }
        }
        float mn = pos.Min(v => v.Y), mx = pos.Max(v => v.Y);
        float k = mx - mn > 1e-4f && EsqueletoEdicao.FamiliaDe(preset) is FamiliaEdicao.Humano ? altura / (mx - mn) : 1;
        for (int i = 0; i < pos.Count; i++) pos[i] = new Vector3(pos[i].X * k, (pos[i].Y - mn) * k, pos[i].Z * k);
        IaRigResultado rig = IaRig.Fazer(pos, tris, preset, clipesNaturais: false); // as peças do PS1 andam com os clipes do pronto
        var p = new PersonagemEditavel
        {
            Nome = preset, Esqueleto = preset, Familia = EsqueletoEdicao.FamiliaDe(preset), Pos = pos, Tris = tris, St = [.. tris.Select(_ => (Vector2[]?)null)],
            Cor = cor, Rig = rig,
        };
        p.FaixaTri = [.. Enumerable.Repeat(FaixaCor.Outro, p.Tris.Count)];
        p.FaixasPelasPartes();
        return p;
    }

    /// <summary>
    /// PA1 (28/11/2026): um personagem de fora com esqueleto (.glb, .gltf, .fbx ou .dff) aberto para editar, pelo mesmo
    /// leitor do jogador e dos atores (<see cref="Ps2.Ps2Personagem.Ler"/>): a malha na pose de ligação no espaço do jogo
    /// (soldada pelos cantos iguais), os ossos do arquivo com os pais antes dos filhos (o esqueleto de edição é o do
    /// arquivo, osso por osso), os pesos (até 2), os clipes (30 por segundo) e a textura. Sem esqueleto: a
    /// <see cref="IaException"/> manda para 📦 Modelos.
    /// </summary>
    public static PersonagemEditavel DeArquivo(string arquivo)
    {
        string ext = Path.GetExtension(arquivo).ToLowerInvariant();
        if (!Ps2.Ps2Importar.ExtensoesAnimadas.Contains(ext) || !Ps2.Ps2Importar.TemEsqueleto(arquivo))
            throw new IaException($"{Path.GetFileName(arquivo)} não tem esqueleto: o editor abre o personagem com ossos. Um modelo parado entra pela aba 📦 Modelos.");
        string fonte = Path.GetFullPath(arquivo);
        string? tmp = null;
        if (ext is ".gltf" or ".fbx")
        {
            tmp = Path.Combine(Path.GetTempPath(), "ps2_editor_" + Guid.NewGuid().ToString("N")[..8] + ".glb");
            File.WriteAllBytes(tmp, ext == ".gltf" ? Ps2.Ps2Importar.GltfParaGlb(fonte) : Ps2.Ps2Fbx.ParaGlb(fonte));
            fonte = tmp;
        }
        var problemas = new List<string>();
        Ps2.Ps2PersonagemDados? d;
        Ps2.Ps2PersRepouso? rep;
        float? alturaGlb;
        try
        {
            d = Ps2.Ps2Personagem.Ler(fonte, problemas);
            rep = d == null ? null : Ps2.Ps2Personagem.Repouso(fonte, problemas);
            alturaGlb = ext == ".dff" ? null : Ps2.Ps2Personagem.AlturaDoGlb(fonte);
        }
        finally
        {
            if (tmp != null) File.Delete(tmp);
        }
        if (d == null || rep == null)
            throw new IaException($"{Path.GetFileName(arquivo)} não abre: " + (problemas.Count > 0 ? string.Join(" ", problemas) : "sem esqueleto que o PS2 use."));

        // os ossos com os pais antes dos filhos (o esqueleto de edição pede essa ordem)
        int nb = rep.Nomes.Length;
        var ordem = new List<int>(nb);
        var visto = new bool[nb];
        void Por(int b)
        {
            if (visto[b]) return;
            visto[b] = true;
            int pai = rep.Pais[b];
            if (pai >= 0 && pai < nb) Por(pai);
            ordem.Add(b);
        }
        for (int b = 0; b < nb; b++) Por(b);
        var novo = new int[nb];
        for (int i = 0; i < nb; i++) novo[ordem[i]] = i;
        var usados = new HashSet<string>(StringComparer.Ordinal);
        var ossos = new IaOsso[nb];
        for (int i = 0; i < nb; i++)
        {
            int b = ordem[i];
            string nome = rep.Nomes[b] is { Length: > 0 } n0 ? n0 : $"osso{b}";
            while (!usados.Add(nome)) nome += "_" + b.ToString(CultureInfo.InvariantCulture);
            int pai = rep.Pais[b] >= 0 && rep.Pais[b] < nb ? novo[rep.Pais[b]] : -1;
            Vector3 j = rep.Juntas[b];
            // a ligação sem giro na junta: a pose do arquivo fica nos clipes
            ossos[i] = new IaOsso(nome, pai, Matrix4x4.CreateTranslation(j), pai < 0 ? j : j - rep.Juntas[rep.Pais[b]]);
        }

        // a malha na ligação (o skin pela matriz de repouso), soldada pelos cantos na mesma posição e com os mesmos ossos
        var pos = new List<Vector3>();
        var cor = new List<Vector3>();
        var pesos = new List<(int[] Ossos, float[] Pesos)>();
        var tris = new List<(int, int, int)>();
        var st = new List<Vector2[]?>();
        var solda = new Dictionary<(int, int, int, int, int), int>();
        var origem = new List<int>(); // o vértice do arquivo de cada vértice soldado (as expressões)
        int[] canto = new int[3];
        for (int v0 = 0; v0 + 2 < d.Pos.Count; v0 += 3)
        {
            for (int k = 0; k < 3; k++)
            {
                int v = v0 + k;
                byte[] ob = d.Ossos[v], pb = d.Pesos[v];
                var os = new List<int>();
                var ps = new List<float>();
                Vector3 g = Vector3.Zero;
                for (int q = 0; q < 4; q++)
                {
                    if (pb[q] == 0) continue;
                    float w = pb[q] / 255f;
                    g += Vector3.Transform(d.Pos[v], rep.Matrizes[ob[q]]) * w;
                    os.Add(novo[ob[q]]);
                    ps.Add(w);
                }
                if (os.Count == 0)
                {
                    g = Vector3.Transform(d.Pos[v], rep.Matrizes[0]);
                    os.Add(novo[0]);
                    ps.Add(1);
                }
                var chave = ((int)MathF.Round(g.X * 1e4f), (int)MathF.Round(g.Y * 1e4f), (int)MathF.Round(g.Z * 1e4f), os[0], os.Count > 1 ? os[1] : -1);
                if (!solda.TryGetValue(chave, out int idx))
                {
                    idx = pos.Count;
                    solda[chave] = idx;
                    pos.Add(g);
                    origem.Add(v);
                    cor.Add(d.Cor[v]);
                    pesos.Add(([.. os], [.. ps]));
                }
                canto[k] = idx;
            }
            if (canto[0] == canto[1] || canto[1] == canto[2] || canto[0] == canto[2]) continue; // o triângulo que sumiu na solda
            tris.Add((canto[0], canto[1], canto[2]));
            st.Add(d.St is { } s ? [s[v0], s[v0 + 1], s[v0 + 2]] : null);
        }

        // os clipes: a matriz de cada osso no mundo (a ligação sem giro levada pelo quadro) e o giro local dela
        var inv = new Matrix4x4[nb];
        for (int b = 0; b < nb; b++)
            if (!Matrix4x4.Invert(rep.Matrizes[b], out inv[b])) inv[b] = Matrix4x4.Identity;
        var clipes = new List<IaClipeRig>();
        foreach (Ps2.Ps2PersClipe c in d.Clipes)
        {
            var rot = new Quaternion[c.Quadros.Count][];
            var raiz = new Vector3[c.Quadros.Count];
            for (int f = 0; f < c.Quadros.Count; f++)
            {
                var mundo = new Matrix4x4[nb];
                rot[f] = new Quaternion[nb];
                for (int i = 0; i < nb; i++)
                {
                    int b = ordem[i];
                    Matrix4x4 m = ossos[i].Liga * inv[b] * c.Quadros[f][b];
                    Matrix4x4.Decompose(m, out _, out Quaternion qm, out Vector3 tm);
                    mundo[i] = Matrix4x4.CreateFromQuaternion(qm) * Matrix4x4.CreateTranslation(tm);
                    Quaternion local = qm;
                    if (ossos[i].Pai >= 0)
                    {
                        Matrix4x4.Decompose(mundo[ossos[i].Pai], out _, out Quaternion qp, out _);
                        local = Quaternion.Inverse(qp) * qm;
                    }
                    else raiz[f] = tm;
                    rot[f][i] = Quaternion.Normalize(local);
                }
            }
            clipes.Add(new IaClipeRig(c.Nome, c.Laco, rot, raiz));
        }

        byte[]? png = null;
        if (d.Textura is { } t && d.St != null)
        {
            int[] argb = t.Argb();
            using var bmp = new SKBitmap(t.Lado, t.Lado, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            for (int y = 0; y < t.Lado; y++)
                for (int x = 0; x < t.Lado; x++)
                {
                    uint a = unchecked((uint)argb[y * t.Lado + x]);
                    bmp.SetPixel(x, y, new SKColor((byte)(a >> 16), (byte)(a >> 8), (byte)a, 255));
                }
            using SKData png0 = bmp.Encode(SKEncodedImageFormat.Png, 100);
            png = png0.ToArray();
        }
        else st = [.. st.Select(_ => (Vector2[]?)null)];

        string nomeP = Path.GetFileNameWithoutExtension(arquivo);
        var p = new PersonagemEditavel
        {
            Nome = nomeP, Esqueleto = nomeP, Familia = FamiliaEdicao.Generico, Pos = pos, Tris = tris, St = st, Cor = cor, Textura = png,
            Rig = new IaRigResultado(ossos, pesos, clipes, "do arquivo " + Path.GetFileName(arquivo)),
        };
        // as expressões (os morphs do arquivo), levadas para o jogo pela matriz de repouso do osso maior do vértice
        foreach (Ps2.Ps2PersMorph m in d.Morphs ?? [])
            p.Expressoes.Add(new IaGlbMorph(m.Nome, [.. origem.Select(v => Vector3.TransformNormal(m.Delta[v], rep.Matrizes[d.Ossos[v][0]]))]));
        p.FaixaTri = [.. Enumerable.Repeat(FaixaCor.Outro, p.Tris.Count)];
        p.FaixasPelasPartes();
        if (alturaGlb is { } h and >= 0.1f and <= 20f && MathF.Abs(h - p.Altura) > 1e-3f) p.MudarAltura(h);
        return p;
    }

    /// <summary>
    /// A faixa da paleta de cada triângulo pela parte do corpo (53f): o rosto, o pescoço e as mãos são pele; os olhos são
    /// olhos; o tronco e os braços são a roupa 1; as pernas e os pés, a roupa 2. Nos bichos, tudo é pele (o couro) e os
    /// olhos. Um triângulo pintado de cor de pele fora do rosto também vira pele (o braço de fora).
    /// </summary>
    public void FaixasPelasPartes()
    {
        EsqueletoEditado e = Edicao;
        var faixaOsso = new FaixaCor[e.Ossos.Length];
        bool gente = e.Familia is FamiliaEdicao.Humano or FamiliaEdicao.Monstro;
        for (int b = 0; b < e.Ossos.Length; b++)
        {
            string n = e.Ossos[b].Nome;
            faixaOsso[b] = !gente ? FaixaCor.Pele
                : n is "Cabeça" or "Pescoço" or "Mandíbula" || n.StartsWith("Mão", StringComparison.Ordinal) || n.StartsWith("Pulso", StringComparison.Ordinal) ||
                  Array.Exists(["Polegar", "Indicador", "Médio", "Anelar", "Mínimo"], d => n.StartsWith(d, StringComparison.Ordinal)) ? FaixaCor.Pele
                : n.StartsWith("Coxa", StringComparison.Ordinal) || n.StartsWith("Joelho", StringComparison.Ordinal) || n.StartsWith("Canela", StringComparison.Ordinal) ||
                  n.StartsWith("Tornozelo", StringComparison.Ordinal) || n.StartsWith("Pé", StringComparison.Ordinal) || n.StartsWith("DedosPé", StringComparison.Ordinal) || n == "Quadril" ? FaixaCor.Roupa2
                : FaixaCor.Roupa1;
        }
        var olho = new float[Pos.Count];
        foreach (string r in new[] { "OlhoE", "OlhoD" })
        {
            int i = e.Regiao(r);
            if (i < 0) continue;
            float[] w = e.PesoRegiao(i, Pos);
            for (int v = 0; v < w.Length; v++) olho[v] = MathF.Max(olho[v], w[v]);
        }
        // o tom da pele: a cor média do rosto (sem os olhos)
        Vector3 pele = Vector3.Zero;
        int np = 0;
        var faixa = new FaixaCor[Tris.Count];
        for (int t = 0; t < Tris.Count; t++)
        {
            var (a, b, c) = Tris[t];
            var soma = new Dictionary<FaixaCor, float>();
            foreach (int v in new[] { a, b, c })
            {
                var (os, ps) = e.Pesos[v];
                for (int k = 0; k < os.Length; k++) soma[faixaOsso[os[k]]] = soma.GetValueOrDefault(faixaOsso[os[k]]) + ps[k];
            }
            faixa[t] = soma.MaxBy(kv => kv.Value).Key;
            if (gente && (olho[a] + olho[b] + olho[c]) / 3 > 0.35f) faixa[t] = FaixaCor.Olhos;
            if (faixa[t] == FaixaCor.Pele && e.Ossos[DonoTri(t)].Nome is "Cabeça")
            {
                pele += CorDoTri(t);
                np++;
            }
        }
        if (gente && np > 0)
        {
            pele /= np;
            for (int t = 0; t < Tris.Count; t++)
                if (faixa[t] is FaixaCor.Roupa1 or FaixaCor.Roupa2 && Vector3.Distance(CorDoTri(t), pele) < 0.08f) faixa[t] = FaixaCor.Pele;
        }
        FaixaTri = [.. faixa];
    }

    /// <summary>O osso de edição de maior peso no triângulo.</summary>
    public int DonoTri(int t)
    {
        var (a, b, c) = Tris[t];
        var soma = new Dictionary<int, float>();
        foreach (int v in new[] { a, b, c })
        {
            var (os, ps) = Edicao.Pesos[v];
            for (int k = 0; k < os.Length; k++) soma[os[k]] = soma.GetValueOrDefault(os[k]) + ps[k];
        }
        return soma.MaxBy(kv => kv.Value).Key;
    }

    private SKBitmap? _tex;

    private SKBitmap? Bitmap()
    {
        if (_tex == null && Textura != null) _tex = SKBitmap.Decode(Textura);
        return _tex;
    }

    /// <summary>Avisa que a textura mudou.</summary>
    public void TexturaMudou() => _tex = null;

    /// <summary>A cor do texel em S,T (0..1, V para baixo).</summary>
    public Vector3 Amostra(Vector2 st)
    {
        SKBitmap? b = Bitmap();
        if (b == null) return Vector3.One;
        int x = Math.Clamp((int)(st.X * b.Width), 0, b.Width - 1), y = Math.Clamp((int)(st.Y * b.Height), 0, b.Height - 1);
        SKColor c = b.GetPixel(x, y);
        return new Vector3(c.Red, c.Green, c.Blue) / 255f;
    }

    /// <summary>A cor que o triângulo mostra: a média da textura nos 3 cantos e no meio, ou a dos vértices.</summary>
    public Vector3 CorDoTri(int t)
    {
        var (a, b, c) = Tris[t];
        if (St[t] is { } s && Textura != null)
            return (Amostra(s[0]) + Amostra(s[1]) + Amostra(s[2]) + 3 * Amostra((s[0] + s[1] + s[2]) / 3)) / 6;
        return (Cor[a] + Cor[b] + Cor[c]) / 3;
    }

    // ------------------------------------------------------------------ cópia (o histórico)

    public PersonagemEditavel Clone() => new()
    {
        Nome = Nome, Esqueleto = Esqueleto, Familia = Familia, DaIa = DaIa, Pos = [.. Pos], Tris = [.. Tris], St = [.. St.Select(s => s == null ? null : (Vector2[])s.Clone())],
        Cor = [.. Cor], FaixaTri = [.. FaixaTri], Textura = Textura, FaixaTexel = (byte[]?)FaixaTexel?.Clone(), Rig = CopiarRig(Rig), Pecas = [.. Pecas.Select(p => p.Clone())],
        Expressoes = [.. Expressoes.Select(m => new IaGlbMorph(m.Nome, (Vector3[])m.Delta.Clone()))], CoresFaixa = new(CoresFaixa),
    };

    public static IaRigResultado CopiarRig(IaRigResultado r) =>
        new([.. r.Ossos], [.. r.Pesos.Select(w => ((int[])w.Ossos.Clone(), (float[])w.Pesos.Clone()))], r.Clipes, r.Ajuste);

    // ------------------------------------------------------------------ as juntas acompanham a malha

    /// <summary>
    /// Leva as juntas do rig do console por <paramref name="campo"/> (a mesma deformação que a malha sofreu, avaliada em
    /// cada junta) e refaz a posição local de cada osso. As animações não mudam (são rotações).
    /// </summary>
    public void MoverJuntas(Func<int, Vector3, Vector3> campo)
    {
        IaOsso[] o = Rig.Ossos;
        var junta = o.Select((x, b) => campo(b, x.Liga.Translation)).ToArray();
        var novos = new IaOsso[o.Length];
        for (int b = 0; b < o.Length; b++)
        {
            Matrix4x4 liga = o[b].Liga with { M41 = junta[b].X, M42 = junta[b].Y, M43 = junta[b].Z };
            int pai = o[b].Pai;
            Vector3 local = pai < 0 ? junta[b] : Vector3.Transform(junta[b] - junta[pai], Matrix4x4.Transpose(o[pai].Liga with { M41 = 0, M42 = 0, M43 = 0 }));
            novos[b] = new IaOsso(o[b].Nome, pai, liga, local);
        }
        // a raiz das animações anda junto com a junta dela
        int raiz = Array.FindIndex(o, x => x.Pai < 0);
        Vector3 dr = junta[raiz] - o[raiz].Liga.Translation;
        List<IaClipeRig> clipes = dr.LengthSquared() < 1e-12f ? Rig.Clipes : [.. Rig.Clipes.Select(c => c with { Raiz = [.. c.Raiz.Select(p => p + dr)] })];
        Rig = new IaRigResultado(novos, Rig.Pesos, clipes, Rig.Ajuste);
        Mudou();
    }

    /// <summary>A altura do corpo em metros (do pé ao topo, na pose de ligação): a que vai para o .glb e para o jogo.</summary>
    public float Altura => Pos.Count == 0 ? 0 : Pos.Max(v => v.Y) - Pos.Min(v => v.Y);

    /// <summary>
    /// Muda a altura do personagem inteiro (DT-126: a altura de cada ator é a da edição 3D): a malha, as juntas, a raiz das
    /// animações, as expressões e as peças presas crescem juntos, em volta dos pés (o chão fica em Y = 0). Entre 0,1 m e
    /// 20 m.
    /// </summary>
    public void MudarAltura(float metros)
    {
        float h = Altura;
        if (h < 1e-4f) throw new IaException("O personagem não tem altura para mudar.");
        if (metros < 0.1f || metros > 20f) throw new IaException("A altura tem de ficar entre 0,1 m e 20 m.");
        float k = metros / h, chao = Pos.Min(v => v.Y);
        Vector3 Escalar(Vector3 v) => new(v.X * k, (v.Y - chao) * k, v.Z * k);
        for (int i = 0; i < Pos.Count; i++) Pos[i] = Escalar(Pos[i]);
        Expressoes = [.. Expressoes.Select(m => new IaGlbMorph(m.Nome, [.. m.Delta.Select(d => d * k)]))];
        foreach (PecaPresa pc in Pecas)
        {
            pc.Posicao *= k;
            pc.Escala *= k;
        }
        List<IaClipeRig> clipes = Rig.Clipes;
        MoverJuntas((_, j) => Escalar(j));
        // a raiz das animações: a posição dela em cada quadro também cresce (o passo fica do tamanho da perna)
        Rig = Rig with { Clipes = [.. clipes.Select(c => c with { Raiz = [.. c.Raiz.Select(Escalar)] })] };
        Mudou();
    }

    // ------------------------------------------------------------------ a redução de triângulos

    /// <summary>
    /// Uma cópia com no máximo <paramref name="alvo"/> triângulos no corpo (<see cref="Otimizacao.Reduzir"/>): a cor, o
    /// S,T e a faixa de cada triângulo vão junto; os pesos e a cor de cada vértice vêm do vértice mais perto do original.
    /// As expressões não passam (refeitas depois da redução).
    /// </summary>
    public PersonagemEditavel Reduzido(int alvo)
    {
        if (Tris.Count <= alvo) return Clone();
        var m = new SceneMesh { Name = Nome };
        m.Positions.AddRange(Pos);
        for (int t = 0; t < Tris.Count; t++)
        {
            var (a, b, c) = Tris[t];
            // a faixa vai no canal azul da cor (só para a redução levar junto); a cor de verdade fica nos vértices
            var tri = new MeshTriangle(a, b, c, (byte)FaixaTri[t], (byte)(St[t] != null ? 1 : 0), 0);
            if (St[t] is { } s) tri = tri with { Uv = new TriangleUv(s[0], s[1], s[2]) };
            m.Triangles.Add(tri);
        }
        SceneMesh r = Otimizacao.Reduzir(m, alvo);
        if (r.Triangles.Count > alvo)
        {
            float Area(MeshTriangle t) => Vector3.Cross(r.Positions[t.I1] - r.Positions[t.I0], r.Positions[t.I2] - r.Positions[t.I0]).Length();
            var fica = r.Triangles.OrderByDescending(Area).Take(alvo).ToList();
            r.Triangles.Clear();
            r.Triangles.AddRange(fica);
        }
        int[] perto = [.. r.Positions.Select(Perto)];
        var p = Clone();
        p.Pos = [.. r.Positions];
        p.Tris = [.. r.Triangles.Select(t => (t.I0, t.I1, t.I2))];
        p.St = [.. r.Triangles.Select(t => t.G == 1 && t.Uv is { } u ? new[] { u.A, u.B, u.C } : null)];
        p.FaixaTri = [.. r.Triangles.Select(t => (FaixaCor)t.R)];
        p.Cor = [.. perto.Select(i => Cor[i])];
        p.Rig = new IaRigResultado(Rig.Ossos, [.. perto.Select(i => ((int[])Rig.Pesos[i].Ossos.Clone(), (float[])Rig.Pesos[i].Pesos.Clone()))], Rig.Clipes, Rig.Ajuste);
        p.Expressoes = [];
        p.Mudou();
        return p;
    }

    /// <summary>O vértice da malha mais perto de <paramref name="q"/>.</summary>
    public int Perto(Vector3 q)
    {
        int m = 0;
        float d = float.MaxValue;
        for (int i = 0; i < Pos.Count; i++)
        {
            float x = Vector3.DistanceSquared(Pos[i], q);
            if (x < d)
            {
                d = x;
                m = i;
            }
        }
        return m;
    }

    // ------------------------------------------------------------------ gravar e ler

    private static JsonArray V(Vector3 v) => [v.X, v.Y, v.Z];

    private static Vector3 V(JsonNode? n) => new(n![0]!.GetValue<float>(), n[1]!.GetValue<float>(), n[2]!.GetValue<float>());

    private static JsonArray Floats(IEnumerable<float> f) => [.. f.Select(x => (JsonNode)x)];

    private static float[] Floats(JsonNode? n) => [.. n!.AsArray().Select(x => x!.GetValue<float>())];

    private static JsonArray Vs(IEnumerable<Vector3> vs) => Floats(vs.SelectMany(v => new[] { v.X, v.Y, v.Z }));

    private static List<Vector3> Vs(JsonNode? n)
    {
        float[] f = Floats(n);
        return [.. Enumerable.Range(0, f.Length / 3).Select(i => new Vector3(f[i * 3], f[i * 3 + 1], f[i * 3 + 2]))];
    }

    private static JsonArray Ts(IEnumerable<(int A, int B, int C)> ts) => [.. ts.SelectMany(t => new[] { t.A, t.B, t.C }).Select(x => (JsonNode)x)];

    private static List<(int, int, int)> Ts(JsonNode? n)
    {
        int[] f = [.. n!.AsArray().Select(x => x!.GetValue<int>())];
        return [.. Enumerable.Range(0, f.Length / 3).Select(i => (f[i * 3], f[i * 3 + 1], f[i * 3 + 2]))];
    }

    private static float[] M(Matrix4x4 m) => [m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44];

    private static Matrix4x4 M(float[] f) => new(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10], f[11], f[12], f[13], f[14], f[15]);

    /// <summary>Grava <c>edicao.json</c> (e a textura ao lado) na pasta.</summary>
    public void Salvar(string pasta)
    {
        Directory.CreateDirectory(pasta);
        var j = new JsonObject
        {
            ["versao"] = 1, ["nome"] = Nome, ["esqueleto"] = Esqueleto, ["familia"] = Familia.ToString(), ["da_ia"] = DaIa,
            ["pos"] = Vs(Pos), ["tris"] = Ts(Tris), ["cor"] = Vs(Cor),
            ["st"] = new JsonArray([.. St.Select(s => s == null ? null : (JsonNode)Floats(s.SelectMany(x => new[] { x.X, x.Y })))]),
            ["faixas"] = new JsonArray([.. FaixaTri.Select(f => (JsonNode)(int)f)]),
            ["ossos"] = new JsonArray([.. Rig.Ossos.Select(o => (JsonNode)new JsonObject { ["nome"] = o.Nome, ["pai"] = o.Pai, ["liga"] = Floats(M(o.Liga)), ["local"] = V(o.Local) })]),
            ["pesos"] = new JsonArray([.. Rig.Pesos.Select(w => (JsonNode)new JsonArray([.. w.Ossos.Zip(w.Pesos).SelectMany(x => new JsonNode[] { x.First, x.Second })]))]),
            ["clipes"] = new JsonArray([.. Rig.Clipes.Select(c => (JsonNode)new JsonObject
            {
                ["nome"] = c.Nome, ["laco"] = c.Laco,
                ["rot"] = Floats(c.Rot.SelectMany(q => q.SelectMany(x => new[] { x.X, x.Y, x.Z, x.W }))),
                ["raiz"] = Vs(c.Raiz),
            })]),
            ["ajuste"] = Rig.Ajuste,
            ["pecas"] = new JsonArray([.. Pecas.Select(p => (JsonNode)new JsonObject
            {
                ["nome"] = p.Nome, ["encaixe"] = p.Encaixe, ["tipo"] = p.Tipo, ["pos"] = Vs(p.Pos), ["tris"] = Ts(p.Tris), ["cor"] = Vs(p.CorTri),
                ["faixa"] = (int)p.Faixa, ["posicao"] = V(p.Posicao), ["giro"] = V(p.GiroGraus), ["escala"] = p.Escala,
                ["espera"] = p.Espera, ["olhar"] = p.OlharLados, ["duas_maos"] = p.DuasMaos,
                ["mechas"] = p.Mechas == null ? null : new JsonArray([.. p.Mechas.Select(m => m == null ? null : (JsonNode)Floats(m.SelectMany(u => new[] { u.X, u.Y })))]),
            })]),
            ["expressoes"] = new JsonArray([.. Expressoes.Select(m => (JsonNode)new JsonObject { ["nome"] = m.Nome, ["delta"] = Vs(m.Delta) })]),
            ["cores_faixa"] = new JsonObject(CoresFaixa.Select(kv => KeyValuePair.Create(kv.Key.ToString(), (JsonNode?)V(kv.Value)))),
            ["faixa_texel"] = FaixaTexel == null ? null : Convert.ToBase64String(FaixaTexel),
        };
        File.WriteAllText(Path.Combine(pasta, Arquivo), j.ToJsonString());
        string tex = Path.Combine(pasta, ArquivoTextura);
        if (Textura != null) File.WriteAllBytes(tex, Textura);
        else if (File.Exists(tex)) File.Delete(tex);
    }

    /// <summary>Lê o <c>edicao.json</c> da pasta (null = não tem).</summary>
    public static PersonagemEditavel? Ler(string pasta)
    {
        string f = Path.Combine(pasta, Arquivo);
        if (!File.Exists(f)) return null;
        JsonNode j = JsonNode.Parse(File.ReadAllText(f)) ?? throw new IaException("O edicao.json está vazio.");
        var ossos = j["ossos"]!.AsArray().Select(o => new IaOsso(o!["nome"]!.GetValue<string>(), o["pai"]!.GetValue<int>(), M(Floats(o["liga"])), V(o["local"]))).ToArray();
        int n = ossos.Length;
        var pesos = j["pesos"]!.AsArray().Select(w =>
        {
            float[] a = Floats(w);
            return ((int[])[.. Enumerable.Range(0, a.Length / 2).Select(i => (int)a[i * 2])], (float[])[.. Enumerable.Range(0, a.Length / 2).Select(i => a[i * 2 + 1])]);
        }).ToList();
        var clipes = j["clipes"]!.AsArray().Select(c =>
        {
            float[] r = Floats(c!["rot"]);
            List<Vector3> raiz = Vs(c["raiz"]);
            int q = raiz.Count;
            var rot = new Quaternion[q][];
            for (int k = 0; k < q; k++)
                rot[k] = [.. Enumerable.Range(0, n).Select(b => new Quaternion(r[(k * n + b) * 4], r[(k * n + b) * 4 + 1], r[(k * n + b) * 4 + 2], r[(k * n + b) * 4 + 3]))];
            return new IaClipeRig(c["nome"]!.GetValue<string>(), c["laco"]!.GetValue<bool>(), rot, [.. raiz]);
        }).ToList();
        var p = new PersonagemEditavel
        {
            Nome = j["nome"]!.GetValue<string>(), Esqueleto = j["esqueleto"]!.GetValue<string>(),
            Familia = Enum.Parse<FamiliaEdicao>(j["familia"]!.GetValue<string>()), DaIa = j["da_ia"]?.GetValue<bool>() ?? false,
            Pos = Vs(j["pos"]), Tris = Ts(j["tris"]), Cor = Vs(j["cor"]),
            St = [.. j["st"]!.AsArray().Select(s => s == null ? null : Floats(s) is var a ? new[] { new Vector2(a[0], a[1]), new Vector2(a[2], a[3]), new Vector2(a[4], a[5]) } : null)],
            FaixaTri = [.. j["faixas"]!.AsArray().Select(x => (FaixaCor)x!.GetValue<int>())],
            Rig = new IaRigResultado(ossos, pesos, clipes, j["ajuste"]?.GetValue<string>() ?? ""),
            Pecas = [.. j["pecas"]!.AsArray().Select(x => new PecaPresa
            {
                Nome = x!["nome"]!.GetValue<string>(), Encaixe = x["encaixe"]!.GetValue<string>(), Tipo = x["tipo"]?.GetValue<string>() ?? "",
                Pos = Vs(x["pos"]), Tris = Ts(x["tris"]), CorTri = Vs(x["cor"]), Faixa = (FaixaCor)x["faixa"]!.GetValue<int>(),
                Posicao = V(x["posicao"]), GiroGraus = V(x["giro"]), Escala = x["escala"]!.GetValue<float>(),
                Espera = x["espera"]?.GetValue<string>() ?? "", OlharLados = x["olhar"]?.GetValue<bool>() ?? false, DuasMaos = x["duas_maos"]?.GetValue<bool>() ?? false,
                Mechas = x["mechas"] is JsonArray me
                    ? [.. me.Select(s => s == null ? null : Floats(s) is var a ? new[] { new Vector2(a[0], a[1]), new Vector2(a[2], a[3]), new Vector2(a[4], a[5]) } : null)]
                    : null,
            })],
            Expressoes = [.. j["expressoes"]!.AsArray().Select(x => new IaGlbMorph(x!["nome"]!.GetValue<string>(), [.. Vs(x["delta"])]))],
            CoresFaixa = j["cores_faixa"] is JsonObject cf ? cf.ToDictionary(kv => Enum.Parse<FaixaCor>(kv.Key), kv => V(kv.Value)) : [],
            FaixaTexel = j["faixa_texel"] is JsonNode ft ? Convert.FromBase64String(ft.GetValue<string>()) : null,
        };
        string tex = Path.Combine(pasta, ArquivoTextura);
        if (File.Exists(tex)) p.Textura = File.ReadAllBytes(tex);
        if (p.Pos.Count != p.Cor.Count || p.Pos.Count != p.Rig.Pesos.Count || p.Tris.Count != p.St.Count || p.Tris.Count != p.FaixaTri.Count)
            throw new IaException("O edicao.json tem listas de tamanhos que não batem.");
        return p;
    }

    /// <summary>
    /// O aviso do rig (null = nenhum): na gente, o esqueleto ajustado pela caixa da malha (a imagem da IA não ficou em pose T
    /// ou A) costuma dar pesos errados perto do pescoço e dos ombros, e as partes pegam vértices vizinhos (DT-231).
    /// </summary>
    public string? AvisoRig => DaIa && Familia is FamiliaEdicao.Humano or FamiliaEdicao.Monstro && Rig.Ajuste.StartsWith("pela caixa", StringComparison.Ordinal)
        ? "⚠ O esqueleto deste personagem foi ajustado pela caixa da malha (a imagem da IA não ficou em pose T): as partes podem pegar vértices vizinhos. Confira o amarelo na prévia antes de pedir; refazer as Imagens com a pose T resolve."
        : null;

    /// <summary>Um resumo curto para a tela.</summary>
    public string Resumo() => string.Create(CultureInfo.InvariantCulture,
        $"{Nome}: {Tris.Count} triângulos no corpo + {Pecas.Sum(p => p.Tris.Count)} nas peças ({Pecas.Count}); {Rig.Ossos.Length} ossos no console, {Edicao.Ossos.Length} de edição ({Edicao.Familia}), {Edicao.Regioes.Length} regiões; {Expressoes.Count} expressões");
}
