using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;
using SkiaSharp;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um clipe do personagem: as matrizes de todos os ossos em cada quadro (30 por segundo), já no espaço do jogo.</summary>
public sealed record Ps2PersClipe(string Nome, bool Laco, List<Matrix4x4[]> Quadros);

/// <summary>
/// O personagem do jogador pronto para o PS2 (personagem_ia.c): os vértices em triângulos soltos no espaço de ligação
/// (bind), a cor e o S,T de cada um, até 2 ossos com os pesos (em 255 avos, somando 255; os outros 2 do byte[4] ficam 0),
/// os clipes e a textura de 8 bits.
/// A matriz de um osso num quadro leva o vértice do espaço de ligação direto para o espaço do jogo: em volta dos pés
/// (0, 0, 0), 1,70 m de altura, Y para cima, olhando para +Z.
/// </summary>
public sealed record Ps2PersonagemDados(List<Vector3> Pos, List<Vector3> Cor, List<Vector2>? St, List<byte[]> Ossos, List<byte[]> Pesos,
    int NOssos, List<Ps2PersClipe> Clipes, Ps2Projeto.Ps2Textura? Textura, string Origem, Ps2PersEsqueleto? Esqueleto = null,
    IReadOnlyList<string>? NomesOssos = null, IReadOnlyList<Ps2PersMorph>? Morphs = null, IReadOnlyList<uint[]>? Paletas = null,
    Ps2Projeto.Ps2Textura? Textura2 = null, int SplitVerts = 0);

/// <summary>
/// Um alvo de morph do personagem (DT-102, os "morph targets" / "shape keys" do glTF): o nome (o <c>extras.targetNames</c>
/// da malha, como o Blender grava) e o deslocamento de cada vértice no espaço de ligação (o mesmo das posições: no jogo, a
/// posição vira base + peso x delta antes do skin, na VU1).
/// </summary>
public sealed record Ps2PersMorph(string Nome, Vector3[] Delta);

/// <summary>
/// O esqueleto para o IK dos pés e o "olhar para" do jogo (item 14 da fila do documento mestre, 8.5): o pai de cada osso
/// (-1 = raiz), a junta de cada osso no espaço de ligação (o mesmo dos vértices dele: a matriz do quadro leva para o
/// jogo), as 2 pernas (a coxa, a canela, o osso que leva o tornozelo e o tornozelo no espaço dele; vazio = o personagem
/// não tem 2 pernas reconhecidas), a cabeça (-1 = não tem) e a mandíbula (DT-180: o osso com "mandib", "queixo" ou
/// "jaw" no nome, que o lip-sync do jogo gira na fala; -1 = não tem).
/// </summary>
public sealed record Ps2PersEsqueleto(int[] Pais, Vector3[] Juntas, List<(int Coxa, int Canela, int OssoPe, Vector3 Pe)> Pernas, int Cabeca, int Mandibula = -1);

/// <summary>A pose de repouso do personagem no espaço do jogo (a pose ao vivo parte dela): o nome e o pai de cada osso, a
/// matriz de cada osso (espaço de ligação → jogo) e a junta de cada osso no jogo.</summary>
public sealed record Ps2PersRepouso(string[] Nomes, int[] Pais, Matrix4x4[] Matrizes, Vector3[] Juntas);

/// <summary>
/// O personagem com esqueleto do jogo de PS2 (DT-96), com código próprio:
/// <list type="bullet">
/// <item>um <b>GLB</b> (glTF 2.0 binário) com skin em <c>assets/personagem/</c>: a hierarquia dos nós, o skin (as juntas
/// e as matrizes inversas de ligação), os pesos por vértice (JOINTS_0/WEIGHTS_0), a cor e a textura do material e as
/// animações (translação, rotação e escala; interpolação linear, degrau ou cúbica). Malhas sem skin seguem o nó delas;</item>
/// <item>ou um <b>.dff</b> RenderWare com skin e os <c>.anm</c> dele (DT-109, <see cref="LerAnm"/>);</item>
/// <item>ou um personagem pronto do Studio (<see cref="CharacterPresets"/>, "personagem": "Soldado" no ps2projeto.json):
/// cada peça vira um osso com peso 1.</item>
/// </list>
/// Os clipes são amostrados a 30 quadros por segundo; o jogo usa "parado", "andar" e "pular" (pelo nome, em português ou
/// inglês: idle/walk/jump). No PS2 (personagem.c) o EE junta as matrizes dos ossos pelos pesos a cada quadro.
/// </summary>
public static partial class Ps2Personagem
{
    /// <summary>O máximo de vértices do personagem no jogo (o PERS_MAX_VERTS do personagem.h): 4500 triângulos.</summary>
    public const int MaxVerts = 13500;
    /// <summary>O máximo de ossos (o PERS_MAX_OSSOS do personagem.h).</summary>
    public const int MaxOssos = 128;
    /// <summary>A altura do jogador (o JOG_ALTURA do jogador.h), em metros.</summary>
    public const float Altura = 1.7f;
    public const int Fps = 30;
    /// <summary>Ossos por vértice (as diretrizes de hardware do projeto: 1 ou 2).</summary>
    public const int MaxPesos = 2;
    public const int MaxQuadros = 300;
    public const string PastaPersonagem = "assets/personagem";
    /// <summary>Os alvos de morph que vão para o jogo (o PERS_MAX_MORPHS do personagem.h; 2 deles ativos de cada vez, na
    /// VU1).</summary>
    public const int MaxMorphs = 8;

    /// <summary>Um esqueleto genérico (o GLB ou o personagem do Studio) antes de ir para o espaço do jogo.</summary>
    private sealed class Esqueleto
    {
        public readonly List<Vector3> Pos = [], Cor = [];
        public readonly List<Vector2> St = [];
        public readonly List<(int[] J, float[] W)> Pesos = [];
        public int NOssos;
        public bool YParaBaixo; // o Studio (o PS1) tem Y para baixo
        public readonly List<(string Nome, bool Laco, int Quadros)> Clipes = [];
        public Func<int, int, Matrix4x4[]> Matrizes = (_, _) => []; // (clipe, quadro) -> a matriz de cada osso
        public Ps2Projeto.Ps2Textura? Textura;
        public Ps2Projeto.Ps2Textura? Textura2; // 2o submaterial opcional (ex.: corpo 256x256 apos cabeca 128x128)
        public int SplitVerts; // [0..SplitVerts) usa Textura, [SplitVerts..N) usa Textura2
        public bool[]? SemTextura; // vértices de partes sem textura (vão para o pixel branco)
        public List<uint[]>? Paletas; // a paleta por faixas (53f): as CLUTs (ordem CSM1) da base e das variações
        public float? AlturaGlb; // o extras.altura do .glb (DT-126: a altura da edição 3D, em metros)
        // o esqueleto (o IK e o "olhar para"): o nome, o pai e a junta (no espaço de ligação) de cada osso
        public string[] Nomes = [];
        public int[] Pais = [];
        public Vector3[] Juntas = [];
        // os alvos de morph (DT-102): o nome e o delta de cada vértice (zero nos vértices das malhas que não têm o alvo)
        public readonly List<(string Nome, List<Vector3> Delta)> Morphs = [];
        public int MorphsDeFora; // os que passaram do MaxMorphs
    }

    // ------------------------------------------------------------------ a fonte do projeto

    /// <summary>O personagem do projeto: o primeiro .glb de assets/personagem (depois o .dff e o .ps1char.json do Studio), ou
    /// o "personagem" do ps2projeto.json (um personagem pronto do Studio). Nulo = o boneco da engine.</summary>
    public static string? Fonte(string projectDir)
    {
        string pasta = Path.Combine(projectDir, PastaPersonagem);
        if (Directory.Exists(pasta))
        {
            string? glb = Directory.EnumerateFiles(pasta, "*.glb").Order(StringComparer.Ordinal).FirstOrDefault();
            if (glb != null) return glb;
            // o personagem RenderWare (DT-109): o .dff com skin e os .anm dele na mesma pasta
            string? dff = Directory.EnumerateFiles(pasta, "*.dff").Order(StringComparer.Ordinal).FirstOrDefault();
            if (dff != null) return dff;
            // o personagem de peças do Studio (.ps1char.json), feito com a pose, o IK e a folha de chaves do Viewport
            string? chr = Directory.EnumerateFiles(pasta, "*" + World.CharacterBuilder.Extension).Order(StringComparer.Ordinal).FirstOrDefault();
            if (chr != null) return chr;
        }
        string json = Path.Combine(projectDir, "ps2projeto.json");
        if (!File.Exists(json)) return null;
        try
        {
            using JsonDocument d = JsonDocument.Parse(File.ReadAllText(json));
            if (d.RootElement.TryGetProperty("personagem", out JsonElement p) && p.ValueKind == JsonValueKind.String && p.GetString() is { Length: > 0 } nome)
                return "preset:" + nome;
        }
        catch (JsonException)
        {
        }
        return null;
    }

    /// <summary>Lê o personagem (o caminho de um .glb ou "preset:Nome"). Nulo com o motivo em problemas.</summary>
    public static Ps2PersonagemDados? Ler(string fonte, List<string> problemas)
    {
        Esqueleto? e = Abrir(fonte, problemas);
        return e == null ? null : ParaOJogo(e, fonte, Altura);
    }

    /// <summary>
    /// O personagem do jogador do projeto com os clipes dos filmes da aba 🎬 Filme 3D (item 54d) no fim: um clipe
    /// <c>f3d_nome</c> por filme (<see cref="Filme3d.Filme3dExportar.ClipesPs2"/>). Os clipes de antes não mudam de número.
    /// </summary>
    public static Ps2PersonagemDados? LerJogador(string projectDir, string fonte, List<string> problemas)
    {
        Ps2PersonagemDados? d = Ler(fonte, problemas);
        if (d == null) return null;
        List<Ps2PersClipe> filmes = Filme3d.Filme3dExportar.ClipesPs2(projectDir, fonte, d.Morphs?.Select(m => m.Nome).ToList() ?? [], problemas);
        if (filmes.Count == 0) return d;
        return d with { Clipes = [.. d.Clipes, .. filmes] };
    }

    /// <summary>
    /// Lê um ator (DT-126: cada um com a própria altura): a <paramref name="altura"/> do <c>atores.json</c>, senão a do
    /// .glb (o <c>extras.altura</c> que o Studio grava: a da Produção IA e a do editor de personagem), senão
    /// <see cref="Altura"/> (os .glb de fora e os personagens prontos). O jogador fica sempre em <see cref="Altura"/>.
    /// </summary>
    /// <param name="ossos4">I2: até 4 ossos por vértice (o ator vai pela Skin4Luz da VU1, com luz); senão os 2 maiores.</param>
    public static Ps2PersonagemDados? LerAtor(string fonte, List<string> problemas, float? altura = null, bool ossos4 = false)
    {
        Esqueleto? e = Abrir(fonte, problemas);
        if (e == null) return null;
        float h = AlturaDoAtor(altura, e.AlturaGlb);
        return ParaOJogo(e, fonte, h, ossos4 ? 4 : MaxPesos);
    }

    /// <summary>A altura de um ator: a do <c>atores.json</c>, senão a do .glb, senão <see cref="Altura"/> (fora de 0,1 a
    /// 20 m vale a seguinte).</summary>
    public static float AlturaDoAtor(float? doJson, float? doGlb) =>
        doJson is { } a and >= 0.1f and <= 20f ? a : doGlb is { } g and >= 0.1f and <= 20f ? g : Altura;

    /// <summary>O <c>extras.altura</c> de um .glb (null = não tem; os .glb de fora).</summary>
    public static float? AlturaDoGlb(string glb)
    {
        try
        {
            byte[] d = File.ReadAllBytes(glb);
            if (d.Length < 20 || BitConverter.ToUInt32(d, 0) != 0x46546C67) return null;
            int tam = BitConverter.ToInt32(d, 12);
            using JsonDocument doc = JsonDocument.Parse(Encoding.UTF8.GetString(d, 20, tam));
            return doc.RootElement.TryGetProperty("extras", out JsonElement ex) && ex.ValueKind == JsonValueKind.Object &&
                   ex.TryGetProperty("altura", out JsonElement a) && a.ValueKind == JsonValueKind.Number ? a.GetSingle() : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>A pose de repouso no espaço do jogo, para a pose ao vivo (Captura/Ps2PoseAoVivo): o nome e o pai de cada
    /// osso, a matriz dele na pose de repouso (levada para o espaço do jogo pela mesma conta dos clipes) e a junta dele
    /// nessa pose. Nulo com o motivo em problemas.</summary>
    public static Ps2PersRepouso? Repouso(string fonte, List<string> problemas)
    {
        Esqueleto? e = Abrir(fonte, problemas);
        if (e == null) return null;
        Matrix4x4 n = NoJogo(e);
        Matrix4x4[] m0 = e.Matrizes(-1, 0);
        int nb = e.NOssos;
        var ms = new Matrix4x4[nb];
        var js = new Vector3[nb];
        for (int b = 0; b < nb; b++)
        {
            ms[b] = (b < m0.Length ? m0[b] : Matrix4x4.Identity) * n;
            js[b] = Vector3.Transform(b < e.Juntas.Length ? e.Juntas[b] : Vector3.Zero, ms[b]);
        }
        string[] nomes = [.. Enumerable.Range(0, nb).Select(b => b < e.Nomes.Length ? e.Nomes[b] : "")];
        int[] pais = [.. Enumerable.Range(0, nb).Select(b => b < e.Pais.Length ? e.Pais[b] : -1)];
        return new Ps2PersRepouso(nomes, pais, ms, js);
    }

    /// <summary>Tira os acentos e põe em minúsculas (para achar os ossos pelo nome, em português ou inglês).</summary>
    public static string NomeSimples(string s) => Simples(s);

    private static Esqueleto? Abrir(string fonte, List<string> problemas)
    {
        Esqueleto e;
        try
        {
            if (fonte.StartsWith("preset:", StringComparison.Ordinal))
            {
                string nome = fonte["preset:".Length..];
                if (!CharacterPresets.Names.Contains(nome))
                {
                    problemas.Add($"Personagem: \"{nome}\" não é um personagem pronto do Studio ({string.Join(", ", CharacterPresets.Names)}).");
                    return null;
                }
                e = DoPreset(nome);
            }
            else if (fonte.EndsWith(World.CharacterBuilder.Extension, StringComparison.OrdinalIgnoreCase))
            {
                (SceneObject raiz, List<SceneObject> objs) = World.CharacterBuilder.Load(fonte);
                e = DoStudio(objs, raiz);
            }
            else if (fonte.EndsWith(".dff", StringComparison.OrdinalIgnoreCase)) e = LerDff(File.ReadAllBytes(fonte), Path.GetDirectoryName(fonte) ?? ".");
            else e = LerGlb(File.ReadAllBytes(fonte), Path.GetDirectoryName(fonte) ?? ".");
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or KeyNotFoundException or IndexOutOfRangeException or ArgumentException)
        {
            problemas.Add($"Personagem: {Path.GetFileName(fonte)} não abre ({ex.Message}).");
            return null;
        }
        if (e.Pos.Count == 0)
        {
            problemas.Add($"Personagem: {Path.GetFileName(fonte)} não tem triângulos.");
            return null;
        }
        if (e.NOssos > MaxOssos)
        {
            problemas.Add($"Personagem: {Path.GetFileName(fonte)} tem {e.NOssos} ossos; o PS2 aceita até {MaxOssos}.");
            return null;
        }
        if (e.Pos.Count > MaxVerts)
        {
            problemas.Add($"Personagem: {Path.GetFileName(fonte)} tem {e.Pos.Count / 3} triângulos; o PS2 aceita até {MaxVerts / 3} (simplifique no programa de modelagem).");
            return null;
        }
        if (e.MorphsDeFora > 0)
            problemas.Add($"Personagem: {Path.GetFileName(fonte)} tem {e.Morphs.Count + e.MorphsDeFora} alvos de morph; o PS2 leva os {MaxMorphs} primeiros ({string.Join(", ", e.Morphs.Select(m => m.Nome))}).");
        return e;
    }

    // ------------------------------------------------------------------ o espaço do jogo

    /// <summary>Leva o esqueleto para o espaço do jogo: a pose de referência (o "parado" no quadro 0, ou a de ligação)
    /// medida, a altura levada para <see cref="Altura"/>, os pés em Y = 0 e o meio em X = Z = 0.</summary>
    private static Ps2PersonagemDados ParaOJogo(Esqueleto e, string origem, float altura, int maxPesos = MaxPesos)
    {
        Matrix4x4 n = NoJogo(e, altura);
        Matrix4x4[] m0 = e.Clipes.Count > 0 ? [] : e.Matrizes(-1, 0);
        var clipes = new List<Ps2PersClipe>();
        if (e.Clipes.Count == 0) clipes.Add(new Ps2PersClipe("parado", true, [[.. m0.Select(m => m * n)]]));
        for (int ci = 0; ci < e.Clipes.Count; ci++)
        {
            var quadros = new List<Matrix4x4[]>();
            for (int f = 0; f < e.Clipes[ci].Quadros; f++) quadros.Add([.. e.Matrizes(ci, f).Select(m => m * n)]);
            clipes.Add(new Ps2PersClipe(e.Clipes[ci].Nome, e.Clipes[ci].Laco, quadros));
        }
        // os pesos em 255 avos (somando 255), com os 2 maiores: a regra de hardware do projeto (1 ou 2 ossos por vértice;
        // metade da conta do skin no EE, e o que um microprograma de skin da VU1 aguentaria)
        var ossos = new List<byte[]>();
        var pesos = new List<byte[]>();
        foreach (var (j, w) in e.Pesos)
        {
            var par = j.Zip(w).Where(x => x.Second > 0).OrderByDescending(x => x.Second).Take(maxPesos).ToList();
            if (par.Count == 0) par.Add((0, 1f));
            float soma = par.Sum(x => x.Second);
            var b = new byte[4];
            var q = new byte[4];
            int resto = 255;
            for (int i = 0; i < par.Count; i++)
            {
                b[i] = (byte)par[i].First;
                q[i] = i == par.Count - 1 ? (byte)resto : (byte)Math.Round(par[i].Second / soma * 255);
                resto -= q[i];
            }
            ossos.Add(b);
            pesos.Add(q);
        }
        List<Vector2>? st = e.Textura != null ? [.. e.St] : null;
        if (st != null && e.SemTextura != null)
        {
            // as partes sem textura usam o pixel branco do canto (a cor do vértice vale sozinha)
            float canto = 1f - 0.5f / e.Textura!.Lado;
            for (int i = 0; i < st.Count; i++)
                if (e.SemTextura[i]) st[i] = new Vector2(canto, canto);
        }
        // os deltas do morph ficam no espaço de ligação (somados antes do skin; as matrizes do quadro já levam para o jogo)
        List<Ps2PersMorph>? morphs = e.Morphs.Count > 0 ? [.. e.Morphs.Select(m => new Ps2PersMorph(m.Nome, [.. m.Delta]))] : null;
        return new Ps2PersonagemDados([.. e.Pos], [.. e.Cor], st, ossos, pesos, e.NOssos, clipes, e.Textura, origem, MontarEsqueleto(e), [.. e.Nomes], morphs,
            e.Paletas is { Count: > 1 } pal ? pal : null, e.Textura2, e.Textura2 != null ? e.SplitVerts : 0);
    }

    /// <summary>A matriz que leva para o espaço do jogo: a pose de referência (o "parado" no quadro 0, ou a de ligação)
    /// medida, a altura levada para <see cref="Altura"/>, os pés em Y = 0 e o meio em X = Z = 0.</summary>
    private static Matrix4x4 NoJogo(Esqueleto e, float altura = Altura)
    {
        // DT-336 (23/10): o pronto do Studio (Y para baixo, a esquerda dele em -X) vai para o jogo (Y para cima, a esquerda em +X,
        // como o .glb) pela meia volta em torno do Z (x -> -x, y -> -y): um giro. Virar só o Y espelhava (a arma do Soldado
        // ia para a mão esquerda e a pose ao vivo tinha de trocar os lados)
        Matrix4x4 c = e.YParaBaixo ? Matrix4x4.CreateScale(-1, -1, 1) : Matrix4x4.Identity;
        int refClipe = Escolher(e.Clipes.Select(x => x.Nome).ToList(), "parado") is int pc and >= 0 ? pc : 0;
        Matrix4x4[] m0 = e.Clipes.Count > 0 ? e.Matrizes(refClipe, 0) : e.Matrizes(-1, 0);
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        for (int i = 0; i < e.Pos.Count; i++)
        {
            Vector3 p = Vector3.Transform(Skin(e.Pos[i], e.Pesos[i], m0), c);
            mn = Vector3.Min(mn, p);
            mx = Vector3.Max(mx, p);
        }
        float h = mx.Y - mn.Y, k = h > 1e-5f ? altura / h : 1f;
        return c * Matrix4x4.CreateTranslation(-(mn.X + mx.X) / 2, -mn.Y, -(mn.Z + mx.Z) / 2) * Matrix4x4.CreateScale(k);
    }

    /// <summary>Tira os acentos e põe em minúsculas (para achar os ossos pelo nome, em português ou inglês).</summary>
    private static string Simples(string s)
    {
        var sb = new StringBuilder();
        foreach (char ch in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    private static readonly string[] Coxas = ["upleg", "up_leg", "upperleg", "upper_leg", "thigh", "coxa", "femur"];
    private static readonly string[] Canelas = ["shin", "calf", "canela", "lowerleg", "lower_leg", "tibia", "knee"];
    private static readonly string[] Pes = ["foot", "ankle", "tornozelo"];
    private static bool NomeCoxa(string n) => Coxas.Any(n.Contains);
    private static bool NomeCanela(string n) => Canelas.Any(n.Contains) || (n.Contains("leg", StringComparison.Ordinal) && !NomeCoxa(n));
    private static bool NomePe(string n) => Pes.Any(n.Contains);

    /// <summary>
    /// O esqueleto para o IK: as pernas pela forma (uma canela cujo pai é uma coxa, pelos nomes em português ou inglês; o
    /// tornozelo é a junta do pé, filho da canela, ou, sem pé, o vértice da canela mais longe do joelho) e a cabeça. Só um
    /// personagem com exatamente 2 pernas ganha o IK (os de 4 ou 8 pernas não).
    /// </summary>
    private static Ps2PersEsqueleto? MontarEsqueleto(Esqueleto e)
    {
        int n = e.Nomes.Length;
        if (n == 0 || e.Pais.Length != n || e.Juntas.Length != n) return null;
        string[] nomes = [.. e.Nomes.Select(Simples)];
        var pernas = new List<(int, int, int, Vector3)>();
        for (int b = 0; b < n; b++)
        {
            int c = e.Pais[b];
            if (c < 0 || !NomeCanela(nomes[b]) || NomeCoxa(nomes[b]) || !NomeCoxa(nomes[c])) continue;
            int pe = Enumerable.Range(0, n).FirstOrDefault(f => e.Pais[f] == b && NomePe(nomes[f]), -1);
            if (pe >= 0)
            {
                pernas.Add((c, b, pe, e.Juntas[pe]));
                continue;
            }
            // sem o osso do pé: o vértice da canela (peso maior nela) mais longe do joelho
            Vector3 ponta = e.Juntas[b];
            float longe = -1;
            for (int v = 0; v < e.Pos.Count; v++)
            {
                var (js, ws) = e.Pesos[v];
                int maior = 0;
                for (int k = 1; k < js.Length; k++)
                    if (ws[k] > ws[maior]) maior = k;
                if (js[maior] != b) continue;
                float d = Vector3.Distance(e.Pos[v], e.Juntas[b]);
                if (d > longe)
                {
                    longe = d;
                    ponta = e.Pos[v];
                }
            }
            if (longe > 0) pernas.Add((c, b, b, ponta));
        }
        int cabeca = Array.FindIndex(nomes, x => x.Contains("head") || x.Contains("cabeca"));
        // a mandíbula (DT-180): o mesmo nome que o Boca_OssoMandibula do jogo procura nos atores
        int mandibula = Array.FindIndex(nomes, x => x.Contains("mandib") || x.Contains("queixo") || x.Contains("jaw"));
        return new Ps2PersEsqueleto([.. e.Pais], [.. e.Juntas], pernas.Count == 2 ? pernas : [], cabeca, mandibula);
    }

    private static Vector3 Skin(Vector3 v, (int[] J, float[] W) p, Matrix4x4[] m)
    {
        Vector3 r = Vector3.Zero;
        float s = 0;
        for (int i = 0; i < p.J.Length; i++)
        {
            if (p.W[i] <= 0) continue;
            r += Vector3.Transform(v, m[p.J[i]]) * p.W[i];
            s += p.W[i];
        }
        return s > 0 ? r / s : v;
    }

    /// <summary>O clipe do jogo pelo nome: "parado" (idle, stand), "andar" (walk), "pular" (jump) e os dos atores ("atacar",
    /// "dano", "morrer", "correr"); -1 se não tem.</summary>
    public static int Escolher(IReadOnlyList<string> nomes, string papel)
    {
        string[] chaves = papel switch
        {
            "parado" => ["parado", "idle", "stand", "respira", "breath"],
            "andar" => ["andar", "anda", "walk", "caminh"],
            "pular" => ["pular", "pulo", "jump", "salt"],
            // os papéis dos atores (item 49f)
            "atacar" => ["atacar", "ataque", "attack", "golpe", "morde", "bite", "atirar"],
            "dano" => ["ser atingido", "atingido", "dano", "hit", "hurt"],
            "morrer" => ["morrer", "morte", "die", "death", "dead"],
            "correr" => ["correr", "corre", "run"],
            // os lados da mistura do jogador (item 52d; as mesmas chaves do Personagem_ClipesMistura do personagem.c)
            "lado esquerdo" => ["lado esquerdo", "esquerd", "left"],
            "lado direito" => ["lado direito", "direit", "right"],
            _ => [papel],
        };
        foreach (string ch in chaves)
        {
            // os clipes dos filmes (f3d_nome, item 54d) nunca viram o parado, o andar ou o pular
            int i = nomes.ToList().FindIndex(n => n.Contains(ch, StringComparison.OrdinalIgnoreCase) && !n.StartsWith(Filme3d.Filme3dExportar.PrefixoClipe, StringComparison.Ordinal));
            if (i >= 0) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------------ o personagem pronto do Studio

    private static Esqueleto DoPreset(string nome)
    {
        List<SceneObject> objs = CharacterPresets.Create(nome, Vector3.Zero);
        return DoStudio(objs, objs[0]);
    }

    /// <summary>
    /// Um personagem de peças do Studio (pronto ou um .ps1char.json): cada peça vira um osso com peso 1, e os clipes são as
    /// poses das chaves (com a suavização de cada trecho, a do item 6 das ferramentas estilo Blender) quadro a quadro.
    /// </summary>
    private static Esqueleto DoStudio(List<SceneObject> objs, SceneObject root)
    {
        var partes = CharacterRig.ModelSpace(objs, root, null, 0).Select(x => x.Part).ToList();
        var e = new Esqueleto { NOssos = partes.Count, YParaBaixo = true };
        e.Nomes = [.. partes.Select(x => x.Name ?? "")];
        e.Pais = [.. partes.Select(x => partes.FindIndex(q => q.Id == x.ParentId))];
        e.Juntas = new Vector3[partes.Count]; // cada peça gira em volta da origem do espaço dela
        for (int o = 0; o < partes.Count; o++)
        {
            SceneObject p = partes[o];
            Matrix4x4 escala = Matrix4x4.CreateScale(p.Scale);
            foreach (MeshTriangle t in p.Mesh.Triangles)
            {
                foreach (int vi in new[] { t.I0, t.I1, t.I2 })
                {
                    e.Pos.Add(Vector3.Transform(p.Mesh.Positions[vi], escala));
                    e.Cor.Add(new Vector3(t.R / 255f, t.G / 255f, t.B / 255f));
                    e.St.Add(Vector2.Zero);
                    e.Pesos.Add(([o], [1f]));
                }
            }
        }
        List<AnimationClip> clipes = root.Clips?.ToList() ?? [];
        foreach (AnimationClip c in clipes) e.Clipes.Add((c.Name, c.Loop, Math.Min(c.FrameCount, MaxQuadros)));
        e.Matrizes = (ci, f) =>
        {
            AnimationClip? clip = ci >= 0 && ci < clipes.Count ? clipes[ci] : null;
            var ms = CharacterRig.ModelSpace(objs, root, clip, f);
            return [.. partes.Select(p => ms.First(x => x.Part == p).Model)];
        };
        return e;
    }

    // ------------------------------------------------------------------ o GLB (glTF 2.0)

    private sealed class Gltf
    {
        public required JsonElement J;
        public required byte[] Bin;
        public required string Pasta;

        public JsonElement Arr(string nome) => J.TryGetProperty(nome, out JsonElement a) ? a : default;

        /// <summary>Um acessor inteiro: count x componentes, em float (os inteiros normalizados viram 0..1).</summary>
        public float[][] Ler(int idx)
        {
            JsonElement a = Arr("accessors")[idx];
            int count = a.GetProperty("count").GetInt32(), tipo = a.GetProperty("componentType").GetInt32();
            int comps = a.GetProperty("type").GetString() switch
            {
                "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16,
                var t => throw new InvalidDataException($"acessor do tipo {t}"),
            };
            bool norm = a.TryGetProperty("normalized", out JsonElement nz) && nz.GetBoolean();
            var r = new float[count][];
            if (!a.TryGetProperty("bufferView", out JsonElement bvi))
            {
                for (int i = 0; i < count; i++) r[i] = new float[comps];
                return r;
            }
            JsonElement bv = Arr("bufferViews")[bvi.GetInt32()];
            if (bv.GetProperty("buffer").GetInt32() != 0) throw new InvalidDataException("buffer externo ao GLB");
            int tam = tipo switch { 5120 or 5121 => 1, 5122 or 5123 => 2, 5125 or 5126 => 4, _ => throw new InvalidDataException($"componente {tipo}") };
            int ini = (bv.TryGetProperty("byteOffset", out JsonElement bo) ? bo.GetInt32() : 0) + (a.TryGetProperty("byteOffset", out JsonElement ao) ? ao.GetInt32() : 0);
            int passo = bv.TryGetProperty("byteStride", out JsonElement bs) ? bs.GetInt32() : tam * comps;
            for (int i = 0; i < count; i++)
            {
                var v = new float[comps];
                for (int c = 0; c < comps; c++)
                {
                    int o = ini + i * passo + c * tam;
                    v[c] = tipo switch
                    {
                        5126 => BitConverter.ToSingle(Bin, o),
                        5121 => norm ? Bin[o] / 255f : Bin[o],
                        5120 => norm ? Math.Max((sbyte)Bin[o] / 127f, -1f) : (sbyte)Bin[o],
                        5123 => norm ? BitConverter.ToUInt16(Bin, o) / 65535f : BitConverter.ToUInt16(Bin, o),
                        5122 => norm ? Math.Max(BitConverter.ToInt16(Bin, o) / 32767f, -1f) : BitConverter.ToInt16(Bin, o),
                        _ => BitConverter.ToUInt32(Bin, o),
                    };
                }
                r[i] = v;
            }
            return r;
        }

        public byte[]? Imagem(int textura)
        {
            JsonElement t = Arr("textures")[textura];
            if (!t.TryGetProperty("source", out JsonElement s)) return null;
            JsonElement img = Arr("images")[s.GetInt32()];
            if (img.TryGetProperty("bufferView", out JsonElement bvi))
            {
                JsonElement bv = Arr("bufferViews")[bvi.GetInt32()];
                int ini = bv.TryGetProperty("byteOffset", out JsonElement bo) ? bo.GetInt32() : 0;
                return Bin.AsSpan(ini, bv.GetProperty("byteLength").GetInt32()).ToArray();
            }
            if (img.TryGetProperty("uri", out JsonElement u) && u.GetString() is { } uri)
            {
                if (uri.StartsWith("data:", StringComparison.Ordinal)) return Convert.FromBase64String(uri[(uri.IndexOf(',') + 1)..]);
                string f = Path.Combine(Pasta, Uri.UnescapeDataString(uri));
                return File.Exists(f) ? File.ReadAllBytes(f) : null;
            }
            return null;
        }
    }

    private static Matrix4x4 Mat(float[] m) => new(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);

    private static Esqueleto LerGlb(byte[] d, string pasta)
    {
        if (d.Length < 20 || Encoding.ASCII.GetString(d, 0, 4) != "glTF") throw new InvalidDataException("não é um GLB (falta o \"glTF\")");
        if (BitConverter.ToUInt32(d, 4) != 2) throw new InvalidDataException("só o glTF 2.0 é lido");
        int o = 12, jsonTam = BitConverter.ToInt32(d, o);
        if (BitConverter.ToUInt32(d, o + 4) != 0x4E4F534A) throw new InvalidDataException("o 1º pedaço do GLB não é o JSON");
        string json = Encoding.UTF8.GetString(d, o + 8, jsonTam);
        o += 8 + jsonTam;
        byte[] bin = o + 8 <= d.Length && BitConverter.ToUInt32(d, o + 4) == 0x004E4942 ? d.AsSpan(o + 8, BitConverter.ToInt32(d, o)).ToArray() : [];
        using JsonDocument doc = JsonDocument.Parse(json);
        var g = new Gltf { J = doc.RootElement.Clone(), Bin = bin, Pasta = pasta };
        float? alturaGlb = g.J.TryGetProperty("extras", out JsonElement exRaiz) && exRaiz.ValueKind == JsonValueKind.Object &&
                           exRaiz.TryGetProperty("altura", out JsonElement altEl) && altEl.ValueKind == JsonValueKind.Number ? altEl.GetSingle() : null;
        JsonElement nos = g.Arr("nodes");
        int nNos = nos.ValueKind == JsonValueKind.Array ? nos.GetArrayLength() : 0;
        // a pose de repouso de cada nó (T, R, S) e o pai
        var pai = Enumerable.Repeat(-1, nNos).ToArray();
        var restT = new Vector3[nNos];
        var restR = new Quaternion[nNos];
        var restS = new Vector3[nNos];
        for (int i = 0; i < nNos; i++)
        {
            JsonElement n = nos[i];
            restR[i] = Quaternion.Identity;
            restS[i] = Vector3.One;
            if (n.TryGetProperty("matrix", out JsonElement mm))
            {
                Matrix4x4.Decompose(Mat([.. mm.EnumerateArray().Select(x => x.GetSingle())]), out restS[i], out restR[i], out restT[i]);
            }
            if (n.TryGetProperty("translation", out JsonElement tt)) restT[i] = new Vector3(tt[0].GetSingle(), tt[1].GetSingle(), tt[2].GetSingle());
            if (n.TryGetProperty("rotation", out JsonElement rr)) restR[i] = new Quaternion(rr[0].GetSingle(), rr[1].GetSingle(), rr[2].GetSingle(), rr[3].GetSingle());
            if (n.TryGetProperty("scale", out JsonElement ss)) restS[i] = new Vector3(ss[0].GetSingle(), ss[1].GetSingle(), ss[2].GetSingle());
            if (n.TryGetProperty("children", out JsonElement ch))
                foreach (JsonElement c in ch.EnumerateArray()) pai[c.GetInt32()] = i;
        }
        // os nós em ordem (pais antes dos filhos)
        var ordem = new List<int>();
        var visto = new bool[nNos];
        void Visitar(int i)
        {
            if (visto[i]) return;
            if (pai[i] >= 0) Visitar(pai[i]);
            visto[i] = true;
            ordem.Add(i);
        }
        for (int i = 0; i < nNos; i++) Visitar(i);
        // as animações: por clipe, as trilhas (nó, caminho, tempos, valores, interpolação)
        var anims = new List<(string Nome, float Dur, List<(int No, string Cam, float[] T, float[][] V, string Interp)> Trilhas)>();
        var lacos = new List<bool?>(); // o extras.laco de cada clipe (o personagem feito pela Produção IA grava)
        JsonElement an = g.Arr("animations");
        if (an.ValueKind == JsonValueKind.Array)
        {
            int ai = 0;
            foreach (JsonElement a in an.EnumerateArray())
            {
                var trilhas = new List<(int, string, float[], float[][], string)>();
                float dur = 0;
                JsonElement samplers = a.GetProperty("samplers");
                foreach (JsonElement ch in a.GetProperty("channels").EnumerateArray())
                {
                    JsonElement alvo = ch.GetProperty("target");
                    if (!alvo.TryGetProperty("node", out JsonElement nodo)) continue;
                    string cam = alvo.GetProperty("path").GetString() ?? "";
                    if (cam is not ("translation" or "rotation" or "scale")) continue;
                    JsonElement s = samplers[ch.GetProperty("sampler").GetInt32()];
                    float[] t = [.. g.Ler(s.GetProperty("input").GetInt32()).Select(x => x[0])];
                    float[][] v = g.Ler(s.GetProperty("output").GetInt32());
                    string interp = s.TryGetProperty("interpolation", out JsonElement ie) ? ie.GetString() ?? "LINEAR" : "LINEAR";
                    if (t.Length == 0) continue;
                    dur = Math.Max(dur, t[^1]);
                    trilhas.Add((nodo.GetInt32(), cam, t, v, interp));
                }
                string nome = a.TryGetProperty("name", out JsonElement ne) && ne.GetString() is { Length: > 0 } nn ? nn : $"clipe {ai}";
                anims.Add((nome, dur, trilhas));
                lacos.Add(a.TryGetProperty("extras", out JsonElement ex) && ex.ValueKind == JsonValueKind.Object && ex.TryGetProperty("laco", out JsonElement lc)
                    && lc.ValueKind is JsonValueKind.True or JsonValueKind.False ? lc.GetBoolean() : null);
                ai++;
            }
        }
        float[] Amostrar((int No, string Cam, float[] T, float[][] V, string Interp) tr, float t)
        {
            int n = tr.T.Length;
            bool cubica = tr.Interp == "CUBICSPLINE";
            float[] Valor(int k) => cubica ? tr.V[3 * k + 1] : tr.V[k];
            if (t <= tr.T[0]) return Valor(0);
            if (t >= tr.T[n - 1]) return Valor(n - 1);
            int i = Array.BinarySearch(tr.T, t);
            if (i >= 0) return Valor(i);
            i = ~i - 1;
            if (tr.Interp == "STEP") return Valor(i);
            float u = (t - tr.T[i]) / (tr.T[i + 1] - tr.T[i]);
            float[] a = Valor(i), b = Valor(i + 1);
            if (tr.Cam == "rotation")
            {
                Quaternion q = Quaternion.Slerp(new Quaternion(a[0], a[1], a[2], a[3]), new Quaternion(b[0], b[1], b[2], b[3]), u);
                return [q.X, q.Y, q.Z, q.W];
            }
            return [.. a.Zip(b, (x, y) => x + (y - x) * u)];
        }
        Matrix4x4[] Globais(int clipe, float t)
        {
            var tt = (Vector3[])restT.Clone();
            var rr = (Quaternion[])restR.Clone();
            var ss = (Vector3[])restS.Clone();
            if (clipe >= 0 && clipe < anims.Count)
            {
                foreach (var tr in anims[clipe].Trilhas)
                {
                    if (tr.No >= nNos) continue;
                    float[] v = Amostrar(tr, t);
                    if (tr.Cam == "translation") tt[tr.No] = new Vector3(v[0], v[1], v[2]);
                    else if (tr.Cam == "rotation") rr[tr.No] = Quaternion.Normalize(new Quaternion(v[0], v[1], v[2], v[3]));
                    else ss[tr.No] = new Vector3(v[0], v[1], v[2]);
                }
            }
            var gl = new Matrix4x4[nNos];
            foreach (int i in ordem)
            {
                Matrix4x4 local = Matrix4x4.CreateScale(ss[i]) * Matrix4x4.CreateFromQuaternion(rr[i]) * Matrix4x4.CreateTranslation(tt[i]);
                gl[i] = pai[i] >= 0 ? local * gl[pai[i]] : local;
            }
            return gl;
        }
        Matrix4x4[] repouso = Globais(-1, 0);
        // os ossos: as juntas dos skins (pelo nó) e os nós das malhas sem skin
        var ossoDoNo = new Dictionary<int, int>();
        var ossoNo = new List<int>();
        var invLiga = new List<Matrix4x4>();
        int Osso(int no, Matrix4x4 inv)
        {
            if (ossoDoNo.TryGetValue(no, out int b)) return b;
            ossoDoNo[no] = ossoNo.Count;
            ossoNo.Add(no);
            invLiga.Add(inv);
            return ossoNo.Count - 1;
        }
        var e = new Esqueleto { AlturaGlb = alturaGlb };
        var semTex = new List<bool>();
        int? texturaUsada = null;
        int? texturaUsada2 = null;
        int splitVerts = 0;
        JsonElement malhas = g.Arr("meshes"), materiais = g.Arr("materials"), skins = g.Arr("skins");
        for (int ni = 0; ni < nNos; ni++)
        {
            JsonElement no = nos[ni];
            if (!no.TryGetProperty("mesh", out JsonElement mi)) continue;
            int[]? juntas = null;
            if (no.TryGetProperty("skin", out JsonElement si) && skins.ValueKind == JsonValueKind.Array)
            {
                JsonElement sk = skins[si.GetInt32()];
                int[] js = [.. sk.GetProperty("joints").EnumerateArray().Select(x => x.GetInt32())];
                float[][]? ib = sk.TryGetProperty("inverseBindMatrices", out JsonElement ibi) ? g.Ler(ibi.GetInt32()) : null;
                juntas = new int[js.Length];
                for (int k = 0; k < js.Length; k++) juntas[k] = Osso(js[k], ib != null ? Mat(ib[k]) : Matrix4x4.Identity);
            }
            int ossoRigido = -1;
            Matrix4x4 ligaRigida = Matrix4x4.Identity;
            if (juntas == null)
            {
                // uma malha sem skin segue o nó dela: o osso é o próprio nó (a ligação é a pose de repouso)
                Matrix4x4.Invert(repouso[ni], out Matrix4x4 inv);
                ossoRigido = Osso(ni, inv);
                ligaRigida = repouso[ni];
            }
            JsonElement malha = malhas[mi.GetInt32()];
            // os nomes dos alvos de morph da malha (o Blender grava em extras.targetNames; sem nome, "alvo N")
            string[] nomesAlvos = malha.TryGetProperty("extras", out JsonElement mex) && mex.ValueKind == JsonValueKind.Object &&
                                  mex.TryGetProperty("targetNames", out JsonElement tn) && tn.ValueKind == JsonValueKind.Array
                ? [.. tn.EnumerateArray().Select(x => x.GetString() ?? "")]
                : [];
            foreach (JsonElement prim in malha.GetProperty("primitives").EnumerateArray())
            {
                if (prim.TryGetProperty("mode", out JsonElement md) && md.GetInt32() != 4) continue; // só triângulos
                JsonElement at = prim.GetProperty("attributes");
                float[][] pos = g.Ler(at.GetProperty("POSITION").GetInt32());
                float[][]? uv = at.TryGetProperty("TEXCOORD_0", out JsonElement tc) ? g.Ler(tc.GetInt32()) : null;
                float[][]? cv = at.TryGetProperty("COLOR_0", out JsonElement cc) ? g.Ler(cc.GetInt32()) : null;
                float[][]? jv = juntas != null && at.TryGetProperty("JOINTS_0", out JsonElement jj) ? g.Ler(jj.GetInt32()) : null;
                float[][]? wv = juntas != null && at.TryGetProperty("WEIGHTS_0", out JsonElement ww) ? g.Ler(ww.GetInt32()) : null;
                int[] idx = prim.TryGetProperty("indices", out JsonElement ix) ? [.. g.Ler(ix.GetInt32()).Select(x => (int)x[0])] : [.. Enumerable.Range(0, pos.Length)];
                Vector4 baseCor = Vector4.One;
                int? tex = null;
                if (prim.TryGetProperty("material", out JsonElement mt) && materiais.ValueKind == JsonValueKind.Array)
                {
                    JsonElement m = materiais[mt.GetInt32()];
                    if (m.TryGetProperty("pbrMetallicRoughness", out JsonElement pbr))
                    {
                        if (pbr.TryGetProperty("baseColorFactor", out JsonElement bf))
                            baseCor = new Vector4(bf[0].GetSingle(), bf[1].GetSingle(), bf[2].GetSingle(), bf[3].GetSingle());
                        if (pbr.TryGetProperty("baseColorTexture", out JsonElement bt)) tex = bt.GetProperty("index").GetInt32();
                    }
                }
                if (texturaUsada == null) texturaUsada = tex;
                else if (tex != null && tex != texturaUsada && texturaUsada2 == null)
                {
                    texturaUsada2 = tex;
                    splitVerts = e.Pos.Count;
                }
                bool comTex = tex != null && (tex == texturaUsada || tex == texturaUsada2) && uv != null;
                // os alvos de morph desta primitiva (o POSITION de cada um é o delta) ligados aos do personagem pelo nome
                var alvos = new List<(int Global, float[][] D)>();
                if (prim.TryGetProperty("targets", out JsonElement tg) && tg.ValueKind == JsonValueKind.Array)
                {
                    int k = 0;
                    foreach (JsonElement alvo in tg.EnumerateArray())
                    {
                        string nome = k < nomesAlvos.Length && nomesAlvos[k].Length > 0 ? nomesAlvos[k] : $"alvo {k}";
                        k++;
                        if (!alvo.TryGetProperty("POSITION", out JsonElement ap)) continue;
                        int gi = e.Morphs.FindIndex(m => m.Nome == nome);
                        if (gi < 0)
                        {
                            if (e.Morphs.Count >= MaxMorphs)
                            {
                                e.MorphsDeFora++;
                                continue;
                            }
                            e.Morphs.Add((nome, [.. Enumerable.Repeat(Vector3.Zero, e.Pos.Count)]));
                            gi = e.Morphs.Count - 1;
                        }
                        alvos.Add((gi, g.Ler(ap.GetInt32())));
                    }
                }
                for (int k = 0; k + 2 < idx.Length; k += 3)
                {
                    for (int q = 0; q < 3; q++)
                    {
                        int v = idx[k + q];
                        var p = new Vector3(pos[v][0], pos[v][1], pos[v][2]);
                        if (ossoRigido >= 0)
                        {
                            e.Pos.Add(Vector3.Transform(p, ligaRigida));
                            e.Pesos.Add(([ossoRigido], [1f]));
                        }
                        else
                        {
                            e.Pos.Add(p);
                            int[] js = jv != null ? [.. jv[v].Select(x => juntas![Math.Clamp((int)x, 0, juntas.Length - 1)])] : [juntas![0]];
                            float[] ws = wv != null ? [.. wv[v]] : [1f];
                            e.Pesos.Add((js, ws));
                        }
                        for (int gm = 0; gm < e.Morphs.Count; gm++)
                        {
                            Vector3 dm = Vector3.Zero;
                            foreach (var (gi, dd) in alvos)
                                if (gi == gm && v < dd.Length) dm = new Vector3(dd[v][0], dd[v][1], dd[v][2]);
                            // a malha sem skin vai para o espaço do nó: o delta gira e escala junto (sem a translação)
                            e.Morphs[gm].Delta.Add(ossoRigido >= 0 ? Vector3.TransformNormal(dm, ligaRigida) : dm);
                        }
                        Vector3 cor = new(baseCor.X, baseCor.Y, baseCor.Z);
                        if (cv != null) cor *= new Vector3(cv[v][0], cv[v][1], cv[v][2]);
                        e.Cor.Add(cor);
                        e.St.Add(comTex ? new Vector2(uv![v][0], uv[v][1]) : Vector2.Zero);
                        semTex.Add(!comTex);
                    }
                }
            }
        }
        e.NOssos = Math.Max(1, ossoNo.Count);
        if (ossoNo.Count == 0)
        {
            ossoNo.Add(0);
            invLiga.Add(Matrix4x4.Identity);
        }
        foreach (var a in anims) e.Clipes.Add((a.Nome, true, Math.Clamp((int)MathF.Ceiling(a.Dur * Fps) + 1, 1, MaxQuadros)));
        e.Nomes = [.. ossoNo.Select(no => nos[no].TryGetProperty("name", out JsonElement nn) ? nn.GetString() ?? "" : "")];
        e.Pais = new int[ossoNo.Count];
        e.Juntas = new Vector3[ossoNo.Count];
        for (int b = 0; b < ossoNo.Count; b++)
        {
            int no = pai[ossoNo[b]];
            while (no >= 0 && !ossoDoNo.ContainsKey(no)) no = pai[no];
            e.Pais[b] = no >= 0 ? ossoDoNo[no] : -1;
            e.Juntas[b] = Matrix4x4.Invert(invLiga[b], out Matrix4x4 liga) ? liga.Translation : Vector3.Zero;
        }
        e.Matrizes = (ci, f) =>
        {
            Matrix4x4[] gl = ci < 0 ? repouso : Globais(ci, (float)f / Fps);
            return [.. ossoNo.Select((no, b) => invLiga[b] * gl[no])];
        };
        // o pulo e o morrer não repetem (o resto repete); o extras.laco do clipe, quando tem, vale mais
        foreach (string papel in new[] { "pular", "morrer" })
        {
            int k = Escolher(e.Clipes.Select(x => x.Nome).ToList(), papel);
            if (k >= 0) e.Clipes[k] = (e.Clipes[k].Nome, false, e.Clipes[k].Quadros);
        }
        for (int k = 0; k < e.Clipes.Count; k++)
            if (lacos[k] is bool laco) e.Clipes[k] = (e.Clipes[k].Nome, laco, e.Clipes[k].Quadros);
        if (texturaUsada is int ti && g.Imagem(ti) is { } img)
        {
            bool algumaSem = semTex.Any(x => x);
            (e.Textura, e.Paletas) = PaletaFaixas(g, algumaSem) is { } pf ? (pf.Textura, pf.Paletas) : (Textura8(img, algumaSem), null);
            if (e.Textura != null && algumaSem) e.SemTextura = [.. semTex];
            if (texturaUsada2 is int ti2 && splitVerts > 0 && splitVerts < e.Pos.Count && g.Imagem(ti2) is { } img2)
            {
                e.Textura2 = Textura8(img2, false);
                if (e.Textura2 != null) e.SplitVerts = splitVerts;
            }
        }
        return e;
    }

    /// <summary>
    /// A paleta por faixas (53f, o <c>extras.paleta_faixas</c> do .glb que o editor de personagem grava): os índices como
    /// estão (o lado potência de 2, de 8 a 256) e uma CLUT por paleta (a base e as variações, na ordem CSM1). Com
    /// <paramref name="cantoBranco"/>, o texel do canto de baixo à direita vai para o índice 255, branco em todas. Null =
    /// o .glb não tem (ou está fora do formato): vale a textura da imagem.
    /// </summary>
    private static (Ps2Projeto.Ps2Textura Textura, List<uint[]> Paletas)? PaletaFaixas(Gltf g, bool cantoBranco)
    {
        if (!g.J.TryGetProperty("extras", out JsonElement ex) || ex.ValueKind != JsonValueKind.Object || !ex.TryGetProperty("paleta_faixas", out JsonElement pf))
            return null;
        int lado = pf.GetProperty("lado").GetInt32();
        if (lado < 8 || lado > 256 || (lado & (lado - 1)) != 0) return null;
        JsonElement bv = g.Arr("bufferViews")[pf.GetProperty("indices").GetInt32()];
        int ini = bv.TryGetProperty("byteOffset", out JsonElement bo) ? bo.GetInt32() : 0;
        if (bv.GetProperty("byteLength").GetInt32() != lado * lado) return null;
        byte[] idx = g.Bin.AsSpan(ini, lado * lado).ToArray();
        // DT-230: o índice transparente (as pontas das mechas) vai com o alfa 0 em todas as CLUTs: o jogo liga o teste de alfa
        int transparente = pf.TryGetProperty("transparente", out JsonElement te) && te.TryGetInt32(out int tv) && tv is >= 0 and < 255 ? tv : -1;
        var pals = new List<uint[]>();
        foreach (JsonElement p in pf.GetProperty("paletas").EnumerateArray())
        {
            uint[] rgb = [.. p.EnumerateArray().Select(x => x.GetUInt32())];
            if (rgb.Length != 256) return null;
            if (cantoBranco) rgb[255] = 0xFFFFFF;
            var clut = new uint[256];
            for (int i = 0; i < 256; i++)
                clut[Ps2Projeto.PosicaoClut(i)] = ((rgb[i] >> 16) & 0xFF) | (((rgb[i] >> 8) & 0xFF) << 8) | ((rgb[i] & 0xFF) << 16) | (0x80u << 24);
            if (transparente >= 0) clut[Ps2Projeto.PosicaoClut(transparente)] = 0;
            pals.Add(clut);
            if (pals.Count >= MaxPaletas) break;
        }
        if (pals.Count == 0) return null;
        if (cantoBranco) idx[^1] = 255;
        return (new Ps2Projeto.Ps2Textura(lado, idx, pals[0]), pals);
    }

    /// <summary>O máximo de paletas (a base e as variações) de um personagem: cada uma é 1 KB de VRAM (o PERS_MAX_PALETAS do personagem_ia.h).</summary>
    public const int MaxPaletas = 8;

    /// <summary>A textura em 8 bits para o GS: quadrada (o lado potência de 2 de 8 a 256, perto do maior lado da imagem,
    /// esticada: o S,T continua valendo), até 255 cores e, com <paramref name="cantoBranco"/>, o pixel do canto de baixo à
    /// direita branco (para as partes do personagem sem textura).</summary>
    public static Ps2Projeto.Ps2Textura? Textura8(byte[] imagem, bool cantoBranco = false)
    {
        using SKBitmap? bmp = SKBitmap.Decode(imagem);
        if (bmp == null) return null;
        int lado = 8;
        while (lado < 256 && lado * 2 <= Math.Max(bmp.Width, bmp.Height)) lado *= 2;
        using SKBitmap quadrada = bmp.Resize(new SKImageInfo(lado, lado, SKColorType.Rgba8888, SKAlphaType.Unpremul), SKFilterQuality.Medium) ?? throw new InvalidDataException("a textura não redimensiona");
        using SKImage im = SKImage.FromBitmap(quadrada);
        using SKData png = im.Encode(SKEncodedImageFormat.Png, 100);
        PixelImage px = IaPosProcesso.Pixelate(png.ToArray(), lado, 255);
        RgbaColor[] pixels = [.. px.Pixels];
        if (cantoBranco) pixels[^1] = new RgbaColor(255, 255, 255, 255);
        var paleta = new List<RgbaColor>();
        var indiceDe = new Dictionary<(byte, byte, byte), byte>();
        var idx = new byte[pixels.Length];
        for (int i = 0; i < idx.Length; i++)
        {
            RgbaColor c = pixels[i];
            if (!indiceDe.TryGetValue((c.R, c.G, c.B), out byte k))
            {
                if (paleta.Count >= 256) k = 0;
                else
                {
                    k = (byte)paleta.Count;
                    indiceDe[(c.R, c.G, c.B)] = k;
                    paleta.Add(c);
                }
            }
            idx[i] = k;
        }
        var clut = new uint[256];
        for (int i = 0; i < paleta.Count; i++)
            clut[Ps2Projeto.PosicaoClut(i)] = paleta[i].R | ((uint)paleta[i].G << 8) | ((uint)paleta[i].B << 16) | (0x80u << 24);
        return new Ps2Projeto.Ps2Textura(lado, idx, clut);
    }

    // ------------------------------------------------------------------ o C do jogo

    /// <summary>A posição do vértice <paramref name="v"/> no quadro <paramref name="f"/> do clipe <paramref name="c"/>, com os
    /// pesos em 255 avos, como o personagem.c faz (para o autoteste PERSIA).</summary>
    public static Vector3 PosicaoNoJogo(Ps2PersonagemDados d, int c, int f, int v)
    {
        Matrix4x4[] m = d.Clipes[c].Quadros[f];
        Vector3 r = Vector3.Zero;
        for (int i = 0; i < 4; i++)
        {
            if (d.Pesos[v][i] == 0) continue;
            r += Vector3.Transform(d.Pos[v], m[d.Ossos[v][i]]) * (d.Pesos[v][i] / 255f);
        }
        return r;
    }

    private static string N(float v) => v.ToString("0.0#####", CultureInfo.InvariantCulture) + "f";

    /// <summary>Um float no C como as matrizes do personagem_ia.c (6 casas): o Filme 3D grava a conferência do mesmo jeito.</summary>
    public static string FloatC(float v) => N(v);

    /// <summary>
    /// Gera <c>src/personagem_ia.c</c> (ver personagem_ia.h): o personagem do projeto, ou vazio (o jogo usa o boneco da
    /// engine). Devolve os vértices (0 = o boneco).
    /// </summary>
    public static int Gerar(string projectDir, List<string> problemas, bool disco = false)
    {
        string? fonte = Fonte(projectDir);
        Ps2PersonagemDados? d = fonte != null ? LerJogador(projectDir, fonte, problemas) : null;
        // os clipes da mistura escolhidos no projeto (DT-193): conferidos contra os clipes deste personagem
        string[] mistura = NomesDaMistura(Ps2Projeto.Info(projectDir)?.Mistura, d?.Clipes.Select(c => c.Nome).ToList(), problemas);
        // no build do disco o personagem vai no PACOTE.BIN (Bloco, tipo 3): o ELF leva a tabela vazia (os nomes da mistura vão)
        File.WriteAllText(Path.Combine(projectDir, "src", "personagem_ia.c"), Codigo(disco ? null : d, mistura));
        return d?.Pos.Count ?? 0;
    }

    /// <summary>Os papéis da mistura na ordem do jogo (o g_PersIaMistura): o correr e os dois lados.</summary>
    public static readonly string[] PapeisDaMistura = ["correr", "lado esquerdo", "lado direito"];

    /// <summary>O nome de um clipe como vai para o C (sem aspas nem barras; o pacote do disco guarda até 31 bytes).</summary>
    public static string NomeNoC(string nome)
    {
        string s = nome.Replace("\"", "", StringComparison.Ordinal).Replace("\\", "", StringComparison.Ordinal);
        while (Encoding.UTF8.GetByteCount(s) > 31) s = s[..^1];
        return s;
    }

    /// <summary>
    /// Os nomes da mistura para o jogo (DT-193): os escolhidos no projeto (<see cref="Ps2MisturaClipes"/>), "" = pelo nome,
    /// "-" = nenhum. Um nome que o personagem não tem (com <paramref name="clipes"/>) vira "" e um aviso.
    /// </summary>
    public static string[] NomesDaMistura(Ps2MisturaClipes? m, IReadOnlyList<string>? clipes, List<string> problemas)
    {
        string[] e = m?.EmOrdem() ?? ["", "", ""];
        var r = new string[3];
        for (int k = 0; k < 3; k++)
        {
            string n = e[k].Trim();
            if (n.Length == 0 || n == Ps2MisturaClipes.Nenhum)
            {
                r[k] = n;
                continue;
            }
            if (clipes != null && !clipes.Any(c => string.Equals(NomeNoC(c), NomeNoC(n), StringComparison.OrdinalIgnoreCase)))
            {
                problemas.Add($"ps2projeto.json: o clipe \"{n}\" escolhido para o {PapeisDaMistura[k]} da mistura não está no personagem; vai pelo nome do clipe.");
                r[k] = "";
                continue;
            }
            r[k] = NomeNoC(n);
        }
        return r;
    }

    /// <summary>
    /// Os clipes que o jogo usa na mistura (a mesma regra do Personagem_ClipesMistura): o índice do correr, do lado
    /// esquerdo e do lado direito em <paramref name="clipes"/> (-1 = nenhum), pela escolha ou pelo nome.
    /// </summary>
    public static int[] ClipesDaMistura(IReadOnlyList<string> clipes, string[] escolha)
    {
        var r = new int[3];
        for (int k = 0; k < 3; k++)
        {
            string n = k < escolha.Length ? escolha[k] : "";
            int achado = n.Length > 0 && n != Ps2MisturaClipes.Nenhum
                ? clipes.ToList().FindIndex(c => string.Equals(NomeNoC(c), NomeNoC(n), StringComparison.OrdinalIgnoreCase)) : -2;
            r[k] = n == Ps2MisturaClipes.Nenhum ? -1 : achado >= 0 ? achado : Escolher(clipes, PapeisDaMistura[k]);
        }
        return r;
    }

    /// <summary>
    /// O personagem para o PACOTE.BIN (a entrada "personagem/jogador", tipo 3; persia_carga.c na engine), little-endian,
    /// cada parte num múltiplo de 16: o cabeçalho de 160 bytes ("PERS", 1, vértices, ossos, clipes, floats das matrizes,
    /// parado, andar, pular, lado da textura, cabeça, as 2 pernas, o teste; em 80 a caixa, o esperado do teste e o
    /// tornozelo de cada perna; em 144 se tem S,T), depois as posições, as cores, o S,T, os ossos, os pesos, as matrizes, os
    /// clipes (48 bytes: o nome em 32, os quadros, o laço, o início), a textura e a paleta, os pais e as juntas; com morph
    /// (DT-102; o número de alvos em 148, 0 nos blocos antigos), no fim o nome de cada alvo (32 bytes) e os deltas (alvo
    /// após alvo, 3 floats por vértice). Os mesmos números do <see cref="Codigo"/>.
    /// </summary>
    public static byte[] Bloco(Ps2PersonagemDados d)
    {
        var t = Tabela(d);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        void Alinhar()
        {
            while (ms.Position % 16 != 0) w.Write((byte)0);
        }
        w.Write("PERS"u8.ToArray());
        w.Write(1);
        w.Write(t.Nv);
        w.Write(d.NOssos);
        w.Write(d.Clipes.Count);
        w.Write(t.Mats.Count);
        w.Write(t.Parado);
        w.Write(t.Andar);
        w.Write(t.Pular);
        w.Write(d.Textura?.Lado ?? 0);
        w.Write(d.Esqueleto != null && d.NOssos > 0 ? d.Esqueleto.Cabeca : -1);
        foreach (int p in t.Pernas) w.Write(p);
        foreach (int p in t.Teste) w.Write(p);
        while (ms.Position < 80) w.Write((byte)0);
        foreach (float f in t.Caixa) w.Write(f);
        foreach (float f in t.Esperado) w.Write(f);
        foreach (float f in t.PePonto) w.Write(f);
        w.Write(d.Textura2 != null && d.SplitVerts > 0 && d.SplitVerts < t.Nv ? d.SplitVerts : 0);
        while (ms.Position < 144) w.Write((byte)0);
        w.Write(d.St != null ? 1 : 0);
        w.Write(d.Morphs?.Count ?? 0);
        int nPal = d.Textura != null && d.Paletas is { Count: >= 2 } ? d.Paletas.Count : 0;
        w.Write(nPal);
        w.Write(Mandibula1(d)); // DT-180: o osso da mandíbula + 1 (0 = não tem; os blocos antigos têm 0 aqui)
        while (ms.Position < 160) w.Write((byte)0);
        foreach (Vector3 p in d.Pos) { w.Write(p.X); w.Write(p.Y); w.Write(p.Z); }
        Alinhar();
        foreach (Vector3 p in d.Cor) { w.Write(p.X); w.Write(p.Y); w.Write(p.Z); }
        Alinhar();
        if (d.St != null)
        {
            foreach (Vector2 p in d.St) { w.Write(p.X); w.Write(p.Y); }
            Alinhar();
        }
        foreach (byte[] o in d.Ossos) w.Write(o);
        Alinhar();
        foreach (byte[] o in d.Pesos) w.Write(o);
        Alinhar();
        foreach (float f in t.Mats) w.Write(f);
        Alinhar();
        int inicio = 0;
        foreach (Ps2PersClipe c in d.Clipes)
        {
            var nome = new byte[32];
            string n = c.Nome.Replace("\"", "", StringComparison.Ordinal).Replace("\\", "", StringComparison.Ordinal);
            System.Text.Encoding.ASCII.GetBytes(n[..Math.Min(31, n.Length)]).CopyTo(nome, 0);
            w.Write(nome);
            w.Write(c.Quadros.Count);
            w.Write(c.Laco ? 1 : 0);
            w.Write(inicio);
            w.Write(0);
            inicio += c.Quadros.Count * d.NOssos;
        }
        Alinhar();
        if (d.Textura is { } tx)
        {
            w.Write(tx.Indices);
            Alinhar();
            foreach (uint k in tx.Clut) w.Write(k);
            Alinhar();
        }
        for (int o = 0; o < d.NOssos; o++) w.Write(d.Esqueleto != null && o < d.Esqueleto.Pais.Length ? d.Esqueleto.Pais[o] : -1);
        Alinhar();
        for (int o = 0; o < d.NOssos; o++)
        {
            Vector3 j = d.Esqueleto != null && o < d.Esqueleto.Juntas.Length ? d.Esqueleto.Juntas[o] : Vector3.Zero;
            w.Write(j.X); w.Write(j.Y); w.Write(j.Z);
        }
        Alinhar();
        if (d.Morphs is { Count: > 0 } alvos)
        {
            foreach (Ps2PersMorph m in alvos) w.Write(NomeC32(m.Nome));
            foreach (Ps2PersMorph m in alvos)
                foreach (Vector3 p in m.Delta) { w.Write(p.X); w.Write(p.Y); w.Write(p.Z); }
            Alinhar();
        }
        if (nPal > 0)
        {
            foreach (uint[] p in d.Paletas!)
                foreach (uint k in p) w.Write(k);
            Alinhar();
        }
        if (d.Textura2 is { } tx2 && d.SplitVerts > 0 && d.SplitVerts < t.Nv)
        {
            w.Write(tx2.Lado);
            Alinhar();
            w.Write(tx2.Indices);
            Alinhar();
            foreach (uint k in tx2.Clut) w.Write(k);
            Alinhar();
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Os números que o C e o bloco levam (as matrizes, os clipes do jogo, a caixa, o teste e as pernas).</summary>
    private static (int Nv, List<float> Mats, int Parado, int Andar, int Pular, float[] Caixa, int[] Teste, float[] Esperado, int[] Pernas, float[] PePonto) Tabela(Ps2PersonagemDados d)
    {
        int nv = d.Pos.Count;
        var mats = new List<float>();
        foreach (Ps2PersClipe c in d.Clipes)
            foreach (Matrix4x4[] q in c.Quadros)
                foreach (Matrix4x4 m in q)
                    mats.AddRange([m.M11, m.M21, m.M31, m.M41, m.M12, m.M22, m.M32, m.M42, m.M13, m.M23, m.M33, m.M43]);
        var nomes = d.Clipes.Select(c => c.Nome).ToList();
        Vector3 cmn = new(float.MaxValue), cmx = new(float.MinValue);
        for (int ci = 0; ci < d.Clipes.Count; ci++)
            for (int fi = 0; fi < d.Clipes[ci].Quadros.Count; fi++)
                for (int v = 0; v < nv; v++)
                {
                    Vector3 q = PosicaoNoJogo(d, ci, fi, v);
                    cmn = Vector3.Min(cmn, q);
                    cmx = Vector3.Max(cmx, q);
                }
        int ct = Escolher(nomes, "andar") is int ca and >= 0 ? ca : 0, ft = d.Clipes[ct].Quadros.Count / 2, vt = 0;
        float maior = -1;
        for (int v = 0; v < nv; v++)
        {
            float dist = Vector3.Distance(PosicaoNoJogo(d, ct, ft, v), PosicaoNoJogo(d, ct, 0, v));
            if (dist > maior)
            {
                maior = dist;
                vt = v;
            }
        }
        Vector3 esp = PosicaoNoJogo(d, ct, ft, vt);
        var pernas = new int[6] { -1, -1, -1, -1, -1, -1 };
        var ponto = new float[6];
        if (d.Esqueleto != null && d.NOssos > 0)
            for (int k = 0; k < 2 && k < d.Esqueleto.Pernas.Count; k++)
            {
                var (c, cn, op, pp) = d.Esqueleto.Pernas[k];
                pernas[3 * k] = c;
                pernas[3 * k + 1] = cn;
                pernas[3 * k + 2] = op;
                ponto[3 * k] = pp.X;
                ponto[3 * k + 1] = pp.Y;
                ponto[3 * k + 2] = pp.Z;
            }
        return (nv, mats, Math.Max(0, Escolher(nomes, "parado")), Escolher(nomes, "andar"), Escolher(nomes, "pular"),
            [cmn.X, cmn.Y, cmn.Z, cmx.X, cmx.Y, cmx.Z], [ct, ft, vt], [esp.X, esp.Y, esp.Z], pernas, ponto);
    }

    /// <summary>Os arrays do esqueleto no C (o IK e o "olhar para", personagem.c): o pai e a junta de cada osso, as 2 pernas
    /// (coxa, canela, o osso do tornozelo; -1 sem pernas) com o tornozelo no espaço do osso e a cabeça.</summary>
    private static string EsqueletoC(Ps2PersEsqueleto? s, int ossos)
    {
        var sb = new StringBuilder();
        if (s == null || ossos <= 0)
        {
            sb.Append("const int g_PersIaPai[1] = {-1};\nconst float g_PersIaJunta[3] = {0};\n");
            sb.Append("const int g_PersIaPernas[6] = {-1, -1, -1, -1, -1, -1};\nconst float g_PersIaPePonto[6] = {0};\nconst int g_PersIaCabeca = -1;\n");
            return sb.ToString();
        }
        sb.Append(CultureInfo.InvariantCulture, $"const int g_PersIaPai[{ossos}] = {{{string.Join(",", s.Pais.Take(ossos))}}};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const float g_PersIaJunta[{ossos * 3}] = {{{string.Join(",", s.Juntas.Take(ossos).SelectMany(j => new[] { N(j.X), N(j.Y), N(j.Z) }))}}};\n");
        var pe = new List<string>();
        var ponto = new List<string>();
        for (int k = 0; k < 2; k++)
        {
            if (k < s.Pernas.Count)
            {
                var (c, cn, op, pp) = s.Pernas[k];
                pe.AddRange(new[] { c, cn, op }.Select(x => x.ToString(CultureInfo.InvariantCulture)));
                ponto.AddRange(new[] { N(pp.X), N(pp.Y), N(pp.Z) });
            }
            else
            {
                pe.AddRange(["-1", "-1", "-1"]);
                ponto.AddRange(["0", "0", "0"]);
            }
        }
        sb.Append(CultureInfo.InvariantCulture, $"const int g_PersIaPernas[6] = {{{string.Join(",", pe)}}};\nconst float g_PersIaPePonto[6] = {{{string.Join(",", ponto)}}};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const int g_PersIaCabeca = {s.Cabeca};\n");
        return sb.ToString();
    }

    /// <summary>O texto do personagem_ia.c.</summary>
    public static string Codigo(Ps2PersonagemDados? d, string[]? mistura = null)
    {
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Personagem.Gerar): o personagem do jogador (o .glb de assets/personagem ou o \"personagem\" do ps2projeto.json). Não edite. */\n");
        sb.Append("#include \"personagem_ia.h\"\n\n");
        // os clipes da mistura escolhidos no projeto (DT-193; "" = pelo nome, "-" = nenhum), também no build do disco
        string[] mi = mistura ?? ["", "", ""];
        sb.Append(CultureInfo.InvariantCulture, $"const char g_PersIaMistura[3][32] = {{ \"{NomeNoC(mi[0])}\", \"{NomeNoC(mi[1])}\", \"{NomeNoC(mi[2])}\" }};\n");
        int nv = d?.Pos.Count ?? 0;
        sb.Append(CultureInfo.InvariantCulture, $"const int g_PersIaVerts = {nv};\nconst int g_PersIaOssos = {d?.NOssos ?? 0};\n");
        if (d == null)
        {
            sb.Append("const float g_PersIaPos[3] = {0};\nconst float g_PersIaCor[3] = {0};\nconst float g_PersIaSt[2] = {0};\n");
            sb.Append("const unsigned char g_PersIaOsso[4] = {0};\nconst unsigned char g_PersIaPeso[4] = {0};\nconst float g_PersIaMat[12] = {0};\n");
            sb.Append("const PersIaClipe g_PersIaClipes[1] = {{ \"\", 0, 0, 0 }};\nconst int g_PersIaClipesCount = 0;\n");
            sb.Append("const int g_PersIaParado = -1;\nconst int g_PersIaAndar = -1;\nconst int g_PersIaPular = -1;\n");
            sb.Append("const float g_PersIaCaixa[6] = {0};\n");
            sb.Append("const int g_PersIaTexLado = 0;\nconst unsigned char g_PersIaTex[1] __attribute__((aligned(16))) = {0};\nconst unsigned int g_PersIaClut[1] __attribute__((aligned(16))) = {0};\n");
            sb.Append("const int g_PersIaTeste[3] = {0, 0, 0};\nconst float g_PersIaTesteEsperado[3] = {0};\n");
            sb.Append(EsqueletoC(null, 0));
            sb.Append(MorphC(null, 0));
            sb.Append(PaletasC(null));
            sb.Append(ElfC(0, 0, 0, -1, -1, -1, 0, false));
            return sb.ToString();
        }
        sb.Append(CultureInfo.InvariantCulture, $"const float g_PersIaPos[{nv * 3}] = {{{string.Join(",", d.Pos.SelectMany(p => new[] { N(p.X), N(p.Y), N(p.Z) }))}}};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const float g_PersIaCor[{nv * 3}] = {{{string.Join(",", d.Cor.SelectMany(p => new[] { N(p.X), N(p.Y), N(p.Z) }))}}};\n");
        if (d.St != null) sb.Append(CultureInfo.InvariantCulture, $"const float g_PersIaSt[{nv * 2}] = {{{string.Join(",", d.St.SelectMany(p => new[] { N(p.X), N(p.Y) }))}}};\n");
        else sb.Append("const float g_PersIaSt[2] = {0};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const unsigned char g_PersIaOsso[{nv * 4}] = {{{string.Join(",", d.Ossos.SelectMany(x => x))}}};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const unsigned char g_PersIaPeso[{nv * 4}] = {{{string.Join(",", d.Pesos.SelectMany(x => x))}}};\n");
        // as matrizes: 3 linhas de 4 (saída = M x [x y z 1]) por osso, por quadro, clipe após clipe
        var mats = new List<string>();
        var clipes = new List<string>();
        int inicio = 0;
        foreach (Ps2PersClipe c in d.Clipes)
        {
            clipes.Add(string.Create(CultureInfo.InvariantCulture, $"{{ \"{c.Nome.Replace("\"", "", StringComparison.Ordinal).Replace("\\", "", StringComparison.Ordinal)}\", {c.Quadros.Count}, {(c.Laco ? 1 : 0)}, {inicio} }}"));
            foreach (Matrix4x4[] q in c.Quadros)
                foreach (Matrix4x4 m in q)
                    mats.AddRange(new[] { m.M11, m.M21, m.M31, m.M41, m.M12, m.M22, m.M32, m.M42, m.M13, m.M23, m.M33, m.M43 }.Select(N));
            inicio += c.Quadros.Count * d.NOssos;
        }
        sb.Append(CultureInfo.InvariantCulture, $"const float g_PersIaMat[{mats.Count}] = {{{string.Join(",", mats)}}};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const PersIaClipe g_PersIaClipes[{d.Clipes.Count}] = {{{string.Join(", ", clipes)}}};\nconst int g_PersIaClipesCount = {d.Clipes.Count};\n");
        var nomes = d.Clipes.Select(c => c.Nome).ToList();
        sb.Append(CultureInfo.InvariantCulture, $"const int g_PersIaParado = {Math.Max(0, Escolher(nomes, "parado"))};\nconst int g_PersIaAndar = {Escolher(nomes, "andar")};\nconst int g_PersIaPular = {Escolher(nomes, "pular")};\n");
        // a caixa de todos os quadros de todos os clipes (o jogo decide por ela se o personagem vai pela VU1)
        Vector3 cmn = new(float.MaxValue), cmx = new(float.MinValue);
        for (int ci = 0; ci < d.Clipes.Count; ci++)
            for (int fi = 0; fi < d.Clipes[ci].Quadros.Count; fi++)
                for (int v = 0; v < nv; v++)
                {
                    Vector3 q = PosicaoNoJogo(d, ci, fi, v);
                    cmn = Vector3.Min(cmn, q);
                    cmx = Vector3.Max(cmx, q);
                }
        sb.Append(CultureInfo.InvariantCulture, $"const float g_PersIaCaixa[6] = {{{N(cmn.X)}, {N(cmn.Y)}, {N(cmn.Z)}, {N(cmx.X)}, {N(cmx.Y)}, {N(cmx.Z)}}};\n");
        if (d.Textura is { } t)
        {
            sb.Append(CultureInfo.InvariantCulture, $"const int g_PersIaTexLado = {t.Lado};\n");
            sb.Append(CultureInfo.InvariantCulture, $"const unsigned char g_PersIaTex[{t.Indices.Length}] __attribute__((aligned(16))) = {{{string.Join(",", t.Indices)}}};\n");
            sb.Append(CultureInfo.InvariantCulture, $"const unsigned int g_PersIaClut[256] __attribute__((aligned(16))) = {{{string.Join(",", t.Clut.Select(x => "0x" + x.ToString("X8", CultureInfo.InvariantCulture)))}}};\n");
        }
        else sb.Append("const int g_PersIaTexLado = 0;\nconst unsigned char g_PersIaTex[1] __attribute__((aligned(16))) = {0};\nconst unsigned int g_PersIaClut[1] __attribute__((aligned(16))) = {0};\n");
        sb.Append(EsqueletoC(d.Esqueleto, d.NOssos));
        // o autoteste PERSIA: o vértice que mais se mexe no meio do clipe "andar" (ou do 1º), com a conta daqui
        int ct = Escolher(nomes, "andar") is int ca and >= 0 ? ca : 0, ft = d.Clipes[ct].Quadros.Count / 2, vt = 0;
        float maior = -1;
        for (int v = 0; v < nv; v++)
        {
            float dist = Vector3.Distance(PosicaoNoJogo(d, ct, ft, v), PosicaoNoJogo(d, ct, 0, v));
            if (dist > maior)
            {
                maior = dist;
                vt = v;
            }
        }
        Vector3 esp = PosicaoNoJogo(d, ct, ft, vt);
        sb.Append(CultureInfo.InvariantCulture, $"const int g_PersIaTeste[3] = {{{ct}, {ft}, {vt}}};\nconst float g_PersIaTesteEsperado[3] = {{{N(esp.X)}, {N(esp.Y)}, {N(esp.Z)}}};\n");
        sb.Append(MorphC(d.Morphs, nv));
        sb.Append(PaletasC(d.Textura != null ? d.Paletas : null));
        int splitV = d.Textura2 != null && d.SplitVerts > 0 && d.SplitVerts < nv ? d.SplitVerts : 0;
        if (d.Textura2 is { } t2 && splitV > 0)
        {
            sb.Append(CultureInfo.InvariantCulture, $"const int g_PersIaTex2Lado = {t2.Lado};\n");
            sb.Append(CultureInfo.InvariantCulture, $"const unsigned char g_PersIaTex2[{t2.Indices.Length}] __attribute__((aligned(16))) = {{{string.Join(",", t2.Indices)}}};\n");
            sb.Append(CultureInfo.InvariantCulture, $"const unsigned int g_PersIaClut2[256] __attribute__((aligned(16))) = {{{string.Join(",", t2.Clut.Select(x => "0x" + x.ToString("X8", CultureInfo.InvariantCulture)))}}};\n");
        }
        else sb.Append("const int g_PersIaTex2Lado = 0;\nconst unsigned char g_PersIaTex2[1] __attribute__((aligned(16))) = {0};\nconst unsigned int g_PersIaClut2[1] __attribute__((aligned(16))) = {0};\n");
        var tab = Tabela(d);
        sb.Append(ElfC(nv, d.NOssos, d.Clipes.Count, tab.Parado, tab.Andar, tab.Pular, d.Textura?.Lado ?? 0, d.St != null, tab.Caixa, tab.Teste, tab.Esperado,
            tab.Pernas, tab.PePonto, d.Esqueleto != null && d.NOssos > 0 ? d.Esqueleto.Cabeca : -1, d.Morphs?.Count ?? 0, d.Textura != null ? d.Paletas?.Count ?? 0 : 0,
            Mandibula1(d), splitV, splitV > 0 ? d.Textura2!.Lado : 0));
        return sb.ToString();
    }

    /// <summary>O osso da mandíbula + 1 (DT-180; 0 = não tem): o lip-sync do jogador gira esse osso na fala.</summary>
    public static int Mandibula1(Ps2PersonagemDados d) =>
        d.Esqueleto is { Mandibula: >= 0 } s && d.NOssos > 0 && s.Mandibula < d.NOssos ? s.Mandibula + 1 : 0;

    /// <summary>O nome em 32 bytes ASCII (o fim com zeros; sem aspas nem barras, como os nomes dos clipes).</summary>
    private static byte[] NomeC32(string s)
    {
        var nome = new byte[32];
        string n = new([.. s.Where(c => c is >= ' ' and <= '~' and not '"' and not '\\')]);
        Encoding.ASCII.GetBytes(n[..Math.Min(31, n.Length)]).CopyTo(nome, 0);
        return nome;
    }

    /// <summary>Os alvos de morph no C (DT-102): quantos, o nome de cada um e os deltas (alvo após alvo, 3 floats por
    /// vértice).</summary>
    private static string MorphC(IReadOnlyList<Ps2PersMorph>? m, int nv)
    {
        if (m == null || m.Count == 0 || nv == 0)
            return "const int g_PersIaMorphsN = 0;\nconst char g_PersIaMorphNomes[1][32] = {\"\"};\nconst float g_PersIaMorphDelta[1] = {0};\n";
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"const int g_PersIaMorphsN = {m.Count};\n");
        string Nome(string s) => Encoding.ASCII.GetString(NomeC32(s)).TrimEnd('\0');
        sb.Append(CultureInfo.InvariantCulture, $"const char g_PersIaMorphNomes[{m.Count}][32] = {{{string.Join(", ", m.Select(x => "\"" + Nome(x.Nome) + "\""))}}};\n");
        sb.Append(CultureInfo.InvariantCulture,
            $"const float g_PersIaMorphDelta[{m.Count * nv * 3}] = {{{string.Join(",", m.SelectMany(x => x.Delta.SelectMany(p => new[] { N(p.X), N(p.Y), N(p.Z) })))}}};\n");
        return sb.ToString();
    }

    /// <summary>As paletas por faixa no C (53f): quantas e as CLUTs (paleta após paleta, 256 cada, na ordem CSM1).</summary>
    private static string PaletasC(IReadOnlyList<uint[]>? p)
    {
        if (p == null || p.Count < 2)
            return "const int g_PersIaPaletasN = 0;\nconst unsigned int g_PersIaPaletas[1] __attribute__((aligned(16))) = {0};\n";
        return string.Create(CultureInfo.InvariantCulture,
            $"const int g_PersIaPaletasN = {p.Count};\nconst unsigned int g_PersIaPaletas[{p.Count * 256}] __attribute__((aligned(16))) = {{{string.Join(",", p.SelectMany(x => x).Select(x => "0x" + x.ToString("X8", CultureInfo.InvariantCulture)))}}};\n");
    }

    /// <summary>A g_PersIaElf (personagem_ia.h): os números em literais (no C, um const int não é constante de compilação) e os
    /// endereços das tabelas acima.</summary>
    private static string ElfC(int nv, int ossos, int clipes, int parado, int andar, int pular, int lado, bool st, float[]? caixa = null,
        int[]? teste = null, float[]? esperado = null, int[]? pernas = null, float[]? pe = null, int cabeca = -1, int morphs = 0, int paletas = 0, int mandibula1 = 0,
        int splitVerts = 0, int lado2 = 0)
    {
        caixa ??= new float[6];
        teste ??= new int[3];
        esperado ??= new float[3];
        pernas ??= [-1, -1, -1, -1, -1, -1];
        pe ??= new float[6];
        string F(IEnumerable<float> v) => string.Join(", ", v.Select(N));
        string I(IEnumerable<int> v) => string.Join(", ", v.Select(x => x.ToString(CultureInfo.InvariantCulture)));
        return string.Create(CultureInfo.InvariantCulture,
            $"const PersIa g_PersIaElf = {{ {nv}, {ossos}, {clipes}, g_PersIaPos, g_PersIaCor, {(st ? "g_PersIaSt" : "0")}, g_PersIaMat, g_PersIaOsso, g_PersIaPeso, g_PersIaClipes, " +
            $"{parado}, {andar}, {pular}, {{ {F(caixa)} }}, {lado}, g_PersIaTex, g_PersIaClut, {{ {I(teste)} }}, {{ {F(esperado)} }}, g_PersIaPai, g_PersIaJunta, " +
            $"{{ {I(pernas)} }}, {{ {F(pe)} }}, {cabeca}, {morphs}, g_PersIaMorphNomes, g_PersIaMorphDelta, {(paletas >= 2 ? paletas : 0)}, g_PersIaPaletas, {mandibula1}, " +
            $"{splitVerts}, {lado2}, {(lado2 > 0 ? "g_PersIaTex2" : "0")}, {(lado2 > 0 ? "g_PersIaClut2" : "0")} }};\n");
    }
}
