using System.Numerics;
using System.Text;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>
/// A pose ao vivo no jogo do PS2 (aval de 2026-10-17, a opção 1 da docs/ps2/ANALISE_CAPTURA_AO_VIVO.md): os 32 pontos
/// que o celular manda na prévia (<see cref="ReceptorPrevia"/>) viram as matrizes dos ossos do personagem do projeto, e o
/// Studio grava o <c>pose_ao_vivo.bin</c> no <c>host:</c> do jogo (a pasta build, que o PCSX2 e o ps2client servem, e a
/// vfs/host do Play!). Nos builds de teste a engine lê esse arquivo a cada 4 quadros (src/pose_ao_vivo.h) e põe a pose
/// nos ossos no lugar do clipe.
/// A conta é a do pipeline (tools/captura_pc/esqueleto.py, <c>rotacoes_globais</c>): o quadril, o peito e a cabeça pela
/// base inteira (o lado e o "para cima"); os outros pelo menor giro a partir do pai. Os ossos são achados pelo nome (os
/// 25 do personagem da captura, os do Mixamo e os do personagem pronto do Studio); os lados são conferidos pela posição
/// (o esquerdo da pessoa fica em +X). O comprimento dos ossos é o do personagem (não o da pessoa) e os pés ficam na altura
/// da pose de repouso.
/// </summary>
public sealed class Ps2PoseAoVivo
{
    public const string Arquivo = "pose_ao_vivo.bin";
    public const int Versao = 1;
    public const int Cabecalho = 32;
    public const int MaxOssos = 128;
    /// <summary>Abaixo disso o ponto não vale (o osso segue o pai).</summary>
    public const float VisMinima = 0.5f;

    // (papel, ponto da junta, ponto para onde aponta (-1 = folha), papel pai, os nomes simples que ele aceita)
    private static readonly (string Papel, int Junta, int Alvo, int Pai, string[] Nomes)[] Papeis =
    [
        ("Hips", 0, 1, -1, ["hips", "quadril", "pelvis", "bacia"]),
        ("Spine", 1, 2, 0, ["spine", "spine1", "coluna"]),
        ("Chest", 2, 3, 1, ["chest", "spine2", "peito", "tronco", "torso"]),
        ("Neck", 3, 26, 2, ["neck", "pescoco"]),
        ("Head", 26, -1, 3, ["head", "cabeca"]),
        ("LeftShoulder", 4, 5, 2, ["leftshoulder", "ombroe", "ombroesquerdo"]),
        ("LeftArm", 5, 6, 5, ["leftarm", "bracoe", "bracoesquerdo"]),
        ("LeftForeArm", 6, 7, 6, ["leftforearm", "antebracoe", "antebracoesquerdo"]),
        ("LeftHand", 7, 8, 7, ["lefthand", "maoe", "maoesquerda"]),
        ("LeftHandIndex", 8, 9, 8, ["lefthandindex", "lefthandindex1"]),
        ("LeftHandThumb", 7, 10, 8, ["lefthandthumb", "lefthandthumb1"]),
        ("RightShoulder", 11, 12, 2, ["rightshoulder", "ombrod", "ombrodireito"]),
        ("RightArm", 12, 13, 11, ["rightarm", "bracod", "bracodireito"]),
        ("RightForeArm", 13, 14, 12, ["rightforearm", "antebracod", "antebracodireito"]),
        ("RightHand", 14, 15, 13, ["righthand", "maod", "maodireita"]),
        ("RightHandIndex", 15, 16, 14, ["righthandindex", "righthandindex1"]),
        ("RightHandThumb", 14, 17, 14, ["righthandthumb", "righthandthumb1"]),
        ("LeftUpLeg", 18, 19, 0, ["leftupleg", "coxae", "coxaesquerda"]),
        ("LeftLeg", 19, 20, 17, ["leftleg", "canelae", "canelaesquerda"]),
        ("LeftFoot", 20, 21, 18, ["leftfoot", "pee", "peesquerdo"]),
        ("LeftToeBase", 21, -1, 19, ["lefttoebase", "lefttoe"]),
        ("RightUpLeg", 22, 23, 0, ["rightupleg", "coxad", "coxadireita"]),
        ("RightLeg", 23, 24, 21, ["rightleg", "canelad", "caneladireita"]),
        ("RightFoot", 24, 25, 22, ["rightfoot", "ped", "pedireito"]),
        ("RightToeBase", 25, -1, 23, ["righttoebase", "righttoe"]),
    ];

    private readonly Ps2PersRepouso _r;
    private readonly int[] _osso;  // papel → osso do personagem (-1 = não tem)
    private readonly int[] _papel; // osso → papel (-1 = segue o pai)
    private readonly Vector3?[] _pontoRepouso = new Vector3?[32]; // os pontos do celular na pose de repouso do personagem
    private readonly int[] _ordem; // os ossos com o pai antes dos filhos
    // os dedos (item 54c, o Hand Landmarker): osso → (lado 0 esquerdo/1 direito, de qual ponto da mão a qual) ou -1
    private readonly (int Lado, int De, int Ate)[] _dedo;
    private readonly Vector3[] _dedoRepouso; // a direção de cada falange na pose de repouso

    /// <summary>Os ossos do personagem (o arquivo leva todos).</summary>
    public int Ossos => _r.Matrizes.Length;
    /// <summary>Quantos dos 25 papéis o personagem tem (os outros ossos seguem o pai).</summary>
    public int Ligados => _osso.Count(b => b >= 0);
    /// <summary>Os papéis achados, como "Hips=Quadril" (para o registro).</summary>
    public IEnumerable<string> Mapa => Papeis.Select((p, i) => _osso[i] >= 0 ? $"{p.Papel}={_r.Nomes[_osso[i]]}" : null).OfType<string>();
    /// <summary>A sequência da próxima pose gravada.</summary>
    public uint Sequencia { get; private set; }

    private Ps2PoseAoVivo(Ps2PersRepouso r)
    {
        _r = r;
        int n = r.Matrizes.Length;
        _osso = [.. Enumerable.Repeat(-1, Papeis.Length)];
        string[] nomes = [.. r.Nomes.Select(Simples)];
        for (int i = 0; i < Papeis.Length; i++)
            _osso[i] = Array.FindIndex(nomes, x => Papeis[i].Nomes.Contains(x));
        // os lados pela posição: o esquerdo da pessoa fica em +X (se o personagem diz o contrário, troca todos)
        int le = Indice("LeftUpLeg"), ld = Indice("RightUpLeg"), be = Indice("LeftArm"), bd = Indice("RightArm");
        float lado = 0;
        if (_osso[le] >= 0 && _osso[ld] >= 0) lado += r.Juntas[_osso[le]].X - r.Juntas[_osso[ld]].X;
        if (_osso[be] >= 0 && _osso[bd] >= 0) lado += r.Juntas[_osso[be]].X - r.Juntas[_osso[bd]].X;
        bool trocarLados = lado < 0;
        if (trocarLados)
            for (int i = 0; i < Papeis.Length; i++)
                if (Papeis[i].Papel.StartsWith("Left", StringComparison.Ordinal))
                {
                    int j = Indice("Right" + Papeis[i].Papel[4..]);
                    (_osso[i], _osso[j]) = (_osso[j], _osso[i]);
                }
        _papel = [.. Enumerable.Repeat(-1, n)];
        for (int i = 0; i < Papeis.Length; i++)
            if (_osso[i] >= 0 && _papel[_osso[i]] < 0) _papel[_osso[i]] = i;
        for (int i = 0; i < Papeis.Length; i++)
            if (_osso[i] >= 0) _pontoRepouso[Papeis[i].Junta] ??= r.Juntas[_osso[i]];
        var ordem = new List<int>();
        var visto = new bool[n];
        void Por(int b, int fundo)
        {
            if (b < 0 || b >= n || visto[b] || fundo > n) return;
            Por(r.Pais[b], fundo + 1);
            if (visto[b]) return;
            visto[b] = true;
            ordem.Add(b);
        }
        for (int b = 0; b < n; b++) Por(b, 0);
        _ordem = [.. ordem];
        // os dedos pelo nome (os do Mixamo, LeftHandIndex1..3, e os do esqueleto de edição do item 53, Indicador1E..3E)
        _dedo = [.. Enumerable.Repeat((-1, 0, 0), n)];
        _dedoRepouso = new Vector3[n];
        for (int b = 0; b < n; b++)
        {
            if (DedoPeloNome(nomes[b]) is not { } dd) continue;
            var (ladoDedo, dedo, falange) = dd;
            if (trocarLados) ladoDedo = 1 - ladoDedo;
            int de = BaseDoDedo[dedo] + falange - 1;
            _dedo[b] = (ladoDedo, de, de + 1);
        }
        for (int b = 0; b < n; b++)
        {
            if (_dedo[b].Lado < 0) continue;
            // a direção de repouso: até a junta da próxima falange; a ponta (sem filha) segue a falange de antes
            int filha = Array.FindIndex(r.Pais, x => x == b);
            filha = filha >= 0 && _dedo[filha].Lado >= 0 ? filha : -1;
            Vector3 d = filha >= 0 ? r.Juntas[filha] - r.Juntas[b] : r.Pais[b] >= 0 ? r.Juntas[b] - r.Juntas[r.Pais[b]] : Vector3.Zero;
            if (!Ok(d)) _dedo[b] = (-1, 0, 0);
            else _dedoRepouso[b] = d;
        }
    }

    /// <summary>O primeiro ponto de cada dedo nos 21 do Hand Landmarker (o pulso é o 0): polegar, indicador, médio, anelar e mínimo.</summary>
    public static readonly int[] BaseDoDedo = [1, 5, 9, 13, 17];

    private static readonly (string Mixamo, string Edicao)[] NomesDedos = [("thumb", "polegar"), ("index", "indicador"), ("middle", "medio"), ("ring", "anelar"), ("pinky", "minimo")];

    /// <summary>O dedo pelo nome do osso: (0 esquerdo/1 direito, o dedo de 0 a 4, a falange de 1 a 3); nulo se não é dedo.</summary>
    public static (int Lado, int Dedo, int Falange)? DedoPeloNome(string nome)
    {
        string s = Simples(nome);
        if (s.Length < 2 || s[^1] is < '1' or > '3' && s[^2] is < '1' or > '3') return null;
        for (int d = 0; d < NomesDedos.Length; d++)
        {
            foreach (string lado in (string[])["left", "right"])
            {
                string m = lado + "hand" + NomesDedos[d].Mixamo;
                if (s.Length == m.Length + 1 && s.StartsWith(m, StringComparison.Ordinal) && s[^1] is >= '1' and <= '3')
                    return (lado == "left" ? 0 : 1, d, s[^1] - '0');
            }
            string e = NomesDedos[d].Edicao;
            if (s.Length == e.Length + 2 && s.StartsWith(e, StringComparison.Ordinal) && s[^2] is >= '1' and <= '3' && s[^1] is 'e' or 'd')
                return (s[^1] == 'e' ? 0 : 1, d, s[^2] - '0');
        }
        return null;
    }

    /// <summary>Quantos ossos de dedo o personagem tem (0 = os dedos só ficam na prévia do Studio).</summary>
    public int Dedos => _dedo.Count(d => d.Lado >= 0);

    /// <summary>O esqueleto de repouso (os nomes, os pais, as matrizes e as juntas no espaço do jogo).</summary>
    public Ps2PersRepouso Esqueleto => _r;

    /// <summary>O osso do personagem num papel da captura ("LeftArm", "Hips"...); -1 = não tem.</summary>
    public int OssoDo(string papel) => Indice(papel) is int i and >= 0 ? _osso[i] : -1;

    /// <summary>A junta de um osso na pose de repouso (no espaço do jogo).</summary>
    public Vector3 JuntaDeRepouso(int osso) => _r.Juntas[osso];

    private static int Indice(string papel) => Array.FindIndex(Papeis, p => p.Papel == papel);

    private static string Simples(string nome)
    {
        string s = Ps2Personagem.NomeSimples(nome);
        int dois = s.LastIndexOf(':');
        if (dois >= 0) s = s[(dois + 1)..];
        if (s.StartsWith("mixamorig", StringComparison.Ordinal)) s = s["mixamorig".Length..];
        return new string([.. s.Where(char.IsLetterOrDigit)]);
    }

    /// <summary>A pose ao vivo do personagem do projeto (o .glb de assets/personagem ou o pronto do ps2projeto.json). Nulo
    /// com o motivo em problemas: sem personagem (o boneco da engine não tem os ossos) ou sem o quadril e os membros.</summary>
    public static Ps2PoseAoVivo? Abrir(string projectDir, List<string> problemas)
    {
        string? fonte = Ps2Personagem.Fonte(projectDir);
        if (fonte == null)
        {
            problemas.Add("Pose ao vivo: o projeto usa o boneco da engine; ponha um personagem (assets/personagem/*.glb ou um pronto do Studio) e compile.");
            return null;
        }
        return DoPersonagem(fonte, problemas);
    }

    /// <summary>A pose ao vivo de um personagem (o caminho do .glb ou "preset:Nome").</summary>
    public static Ps2PoseAoVivo? DoPersonagem(string fonte, List<string> problemas)
    {
        Ps2PersRepouso? r = Ps2Personagem.Repouso(fonte, problemas);
        return r == null ? null : DoRepouso(r, Path.GetFileName(fonte), problemas);
    }

    /// <summary>A pose de um esqueleto de repouso qualquer (o do PS2 pelo .glb, ou o das peças do personagem do PS1, item 54d).</summary>
    public static Ps2PoseAoVivo? DoRepouso(Ps2PersRepouso r, string nome, List<string> problemas)
    {
        if (r.Matrizes.Length > MaxOssos)
        {
            problemas.Add($"Pose ao vivo: o personagem tem {r.Matrizes.Length} ossos; o arquivo leva até {MaxOssos}.");
            return null;
        }
        var p = new Ps2PoseAoVivo(r);
        if (p._osso[Indice("Hips")] < 0 || p.Ligados < 6)
        {
            problemas.Add($"Pose ao vivo: {nome} não tem os ossos com os nomes da captura (o quadril e os membros: Hips, LeftArm, LeftUpLeg... ou Quadril, BraçoE, CoxaE...); achei {p.Ligados}.");
            return null;
        }
        return p;
    }

    /// <summary>A base ortonormal (as linhas X, Y, Z) com o X na direção x e o Y o mais perto possível de y.</summary>
    private static Matrix4x4 Base(Vector3 x, Vector3 y)
    {
        x = Vector3.Normalize(x);
        y -= Vector3.Dot(y, x) * x;
        y = Vector3.Normalize(y);
        Vector3 z = Vector3.Cross(x, y);
        return new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1);
    }

    /// <summary>O giro que leva a base de repouso para a de agora (Vector3.Transform(eixo de repouso) = eixo de agora).</summary>
    private static Quaternion Entre(Matrix4x4 repouso, Matrix4x4 agora) =>
        Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(Matrix4x4.Transpose(repouso) * agora));

    /// <summary>A menor rotação que leva a direção a para a direção b.</summary>
    private static Quaternion Swing(Vector3 a, Vector3 b)
    {
        a = Vector3.Normalize(a);
        b = Vector3.Normalize(b);
        float c = Vector3.Dot(a, b);
        if (c < -0.999999f)
        {
            Vector3 eixo = Vector3.Cross(a, Vector3.UnitX);
            if (eixo.Length() < 1e-6f) eixo = Vector3.Cross(a, Vector3.UnitY);
            eixo = Vector3.Normalize(eixo);
            return new Quaternion(eixo, 0);
        }
        Vector3 x = Vector3.Cross(a, b);
        return Quaternion.Normalize(new Quaternion(x, 1 + c));
    }

    private static bool Ok(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) && v.LengthSquared() > 1e-10f;

    /// <summary>As matrizes de todos os ossos (no espaço do jogo, como as dos clipes) para os 32 pontos do celular
    /// (metros, Y para cima, +Z para a frente da pessoa, +X para a esquerda dela) e a visibilidade de cada um.</summary>
    public Matrix4x4[] Pose(IReadOnlyList<Vector3> pontos, IReadOnlyList<float> vis) => Pose(pontos, vis, null, null);

    /// <summary>
    /// A pose com os dedos (item 54c): os 21 pontos de cada mão do Hand Landmarker (no mesmo espaço dos 32; nulo = a mão
    /// não veio) giram as falanges que o personagem tem, pelo menor giro a partir do pai (como os outros ossos). Os dedos
    /// que não vieram seguem a mão.
    /// </summary>
    public Matrix4x4[] Pose(IReadOnlyList<Vector3> pontos, IReadOnlyList<float> vis, IReadOnlyList<Vector3>? maoE, IReadOnlyList<Vector3>? maoD)
    {
        if (pontos.Count < 32 || vis.Count < 32) throw new ArgumentException("a pose tem 32 pontos", nameof(pontos));
        bool Vale(int i) => i >= 0 && vis[i] >= VisMinima && float.IsFinite(pontos[i].X) && float.IsFinite(pontos[i].Y) && float.IsFinite(pontos[i].Z);
        Vector3 P(int i) => pontos[i];
        Vector3? R(int i) => _pontoRepouso[i];
        // as rotações de cada papel (no espaço do jogo, a partir da pose de repouso)
        var g = new Quaternion[Papeis.Length];
        for (int i = 0; i < Papeis.Length; i++)
        {
            var (papel, j, t, pai, _) = Papeis[i];
            Quaternion gp = pai >= 0 ? g[pai] : Quaternion.Identity;
            g[i] = gp;
            if (_osso[i] < 0) continue;
            if (papel is "Hips" or "Chest" or "Head")
            {
                // (o lado, o "para cima") agora e na pose de repouso
                (int e, int d, int b, int c) = papel switch { "Hips" => (18, 22, 0, 1), "Chest" => (5, 12, 2, 3), _ => (29, 31, 3, 26) };
                // o personagem sem a coluna ou sem o pescoço (o pronto do Studio): o "para cima" até o próximo que ele tem
                if (papel == "Hips" && R(1) == null) c = R(2) != null ? 2 : 3;
                if (papel == "Chest" && R(3) == null) c = 26;
                if (papel == "Head" && R(3) == null) b = 2;
                if (!(Vale(e) && Vale(d) && Vale(b) && Vale(c))) continue;
                Vector3 la = P(e) - P(d), ca = P(c) - P(b);
                // a cabeça não tem as orelhas no personagem: o lado de repouso é o dos ombros e o "para cima", o pescoço → cabeça
                Vector3? lr = papel == "Head" ? R(5) - R(12) : R(e) - R(d);
                Vector3? cr = R(c) - R(b);
                if (lr is not { } l0 || cr is not { } c0 || !Ok(l0) || !Ok(c0) || !Ok(la) || !Ok(ca)) continue;
                g[i] = Entre(Base(l0, c0), Base(la, ca));
                continue;
            }
            if (t < 0 || !Vale(j) || !Vale(t) || R(j) is not { } rj) continue;
            // o personagem sem o osso seguinte (o pronto do Studio não tem a mão nem o pé): na pose de repouso o osso
            // continua a direção do pai (o braço e o antebraço retos), então a ponta de repouso fica nessa direção
            Vector3 rt;
            if (R(t) is { } rtr) rt = rtr;
            else if (pai >= 0 && R(Papeis[pai].Junta) is { } rp && Ok(rj - rp)) rt = rj + (rj - rp);
            else continue;
            Vector3 d0 = Vector3.Transform(rt - rj, gp), d1 = P(t) - P(j);
            if (!Ok(d0) || !Ok(d1)) continue;
            g[i] = Quaternion.Normalize(Quaternion.Concatenate(gp, Swing(d0, d1)));
        }
        // cada osso: o giro do papel dele (ou o do pai) em volta da junta, e a junta levada pelo giro do pai (o comprimento
        // dos ossos é o do personagem)
        int n = Ossos;
        var rot = new Quaternion[n];
        var junta = new Vector3[n];
        foreach (int b in _ordem)
        {
            int pai = _r.Pais[b];
            bool temPai = pai >= 0 && pai < n;
            rot[b] = _papel[b] >= 0 ? g[_papel[b]] : temPai ? rot[pai] : Quaternion.Identity;
            if (_dedo[b].Lado >= 0 && (_dedo[b].Lado == 0 ? maoE : maoD) is { Count: >= 21 } mao)
            {
                Quaternion gp = temPai ? rot[pai] : Quaternion.Identity;
                Vector3 d0 = Vector3.Transform(_dedoRepouso[b], gp), d1 = mao[_dedo[b].Ate] - mao[_dedo[b].De];
                if (Ok(d0) && Ok(d1)) rot[b] = Quaternion.Normalize(Quaternion.Concatenate(gp, Swing(d0, d1)));
            }
            junta[b] = temPai ? junta[pai] + Vector3.Transform(_r.Juntas[b] - _r.Juntas[pai], rot[pai]) : _r.Juntas[b];
        }
        // os pés na altura da pose de repouso (o mais baixo dos pés e dos dedos)
        float baixoR = float.MaxValue, baixo = float.MaxValue;
        foreach (string pe in (string[])["LeftFoot", "RightFoot", "LeftToeBase", "RightToeBase"])
        {
            int b = _osso[Indice(pe)];
            if (b < 0) continue;
            baixoR = Math.Min(baixoR, _r.Juntas[b].Y);
            baixo = Math.Min(baixo, junta[b].Y);
        }
        float sobe = baixoR < float.MaxValue ? baixoR - baixo : 0;
        var m = new Matrix4x4[n];
        for (int b = 0; b < n; b++)
            m[b] = _r.Matrizes[b] * Matrix4x4.CreateTranslation(-_r.Juntas[b]) * Matrix4x4.CreateFromQuaternion(rot[b]) *
                   Matrix4x4.CreateTranslation(junta[b] + new Vector3(0, sobe, 0));
        return m;
    }

    /// <summary>A pose de repouso (as matrizes do personagem sem giro nenhum).</summary>
    public Matrix4x4[] Repouso() => [.. _r.Matrizes];

    /// <summary>Os pontos do celular na pose de repouso do personagem (os que ele tem; o resto zero e invisível): uma pose
    /// de teste que tem de devolver a pose de repouso.</summary>
    public (Vector3[] Pontos, float[] Vis) PontosDeRepouso()
    {
        var p = new Vector3[32];
        var v = new float[32];
        for (int i = 0; i < 32; i++)
            if (_pontoRepouso[i] is { } q)
            {
                p[i] = q;
                v[i] = 1;
            }
        return (p, v);
    }

    /// <summary>O arquivo (o formato do src/pose_ao_vivo.h): "POSV", a versão, a sequência, os ossos, o tempo, 12 bytes
    /// zerados e as matrizes em 3 linhas de 4 floats (a mesma ordem do g_PersIa.mat).</summary>
    public static byte[] Pacote(uint seq, float t, IReadOnlyList<Matrix4x4> m)
    {
        var b = new byte[Cabecalho + m.Count * 48];
        Encoding.ASCII.GetBytes("POSV").CopyTo(b, 0);
        BitConverter.TryWriteBytes(b.AsSpan(4), Versao);
        BitConverter.TryWriteBytes(b.AsSpan(8), seq);
        BitConverter.TryWriteBytes(b.AsSpan(12), m.Count);
        BitConverter.TryWriteBytes(b.AsSpan(16), t);
        int o = Cabecalho;
        foreach (Matrix4x4 x in m)
            foreach (float f in (float[])[x.M11, x.M21, x.M31, x.M41, x.M12, x.M22, x.M32, x.M42, x.M13, x.M23, x.M33, x.M43])
            {
                BitConverter.TryWriteBytes(b.AsSpan(o), f);
                o += 4;
            }
        return b;
    }

    /// <summary>As pastas do host: do jogo: a build do projeto (o PCSX2 e o console pelo ps2client) e a vfs/host do Play!.</summary>
    public static IReadOnlyList<string> Pastas(string projectDir) => [Path.Combine(projectDir, "build"), Ps2Ferramentas.PastaHostPlay()];

    /// <summary>Grava a pose (a próxima sequência) em cada pasta que existe, pelo arquivo temporário e a troca (o jogo
    /// nunca lê um arquivo pela metade). Devolve em quantas gravou.</summary>
    public int Gravar(IEnumerable<string> pastas, float t, IReadOnlyList<Vector3> pontos, IReadOnlyList<float> vis,
        IReadOnlyList<Vector3>? maoE = null, IReadOnlyList<Vector3>? maoD = null)
    {
        Sequencia++;
        return GravarPacote(pastas, Pacote(Sequencia, t, Pose(pontos, vis, maoE, maoD)));
    }

    public static int GravarPacote(IEnumerable<string> pastas, byte[] pacote)
    {
        int ok = 0;
        foreach (string d in pastas)
        {
            if (!Directory.Exists(d)) continue;
            string arq = Path.Combine(d, Arquivo), tmp = arq + ".tmp";
            try
            {
                File.WriteAllBytes(tmp, pacote);
                File.Move(tmp, arq, true);
                ok++;
            }
            catch (IOException)
            {
                // o emulador estava lendo: a próxima pose vem em ~70 ms
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
        return ok;
    }

    /// <summary>Desliga: apaga o arquivo (o jogo volta aos clipes na hora).</summary>
    public static void Apagar(IEnumerable<string> pastas)
    {
        foreach (string d in pastas)
            foreach (string a in (string[])[Path.Combine(d, Arquivo), Path.Combine(d, Arquivo + ".tmp")])
                try
                {
                    if (File.Exists(a)) File.Delete(a);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
    }
}
