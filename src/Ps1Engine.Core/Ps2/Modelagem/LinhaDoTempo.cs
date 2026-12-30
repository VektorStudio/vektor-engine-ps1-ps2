using System.Numerics;

namespace Ps1Engine.Core.Ps2.Modelagem;

/// <summary>
/// PA2 (28/11/2026): um clipe do personagem do PS2 por chaves: em cada nó do esqueleto (o <see cref="EsqueletoAnim"/> do
/// .glb), os quadros com chave e a rotação e a posição locais deles. Entre duas chaves o giro vai pelo slerp e a posição
/// em linha; antes da 1ª e depois da última, fica a da ponta; um nó sem chave fica no repouso. Grava como o
/// <see cref="ClipeAnim"/> de sempre (um valor por quadro, 30 por segundo), que o <see cref="Retarget.GravarNoGlb"/> põe no
/// .glb e o jogo toca (ator.c e personagem.c pelo leitor <see cref="Ps2Personagem.Ler"/>).
/// </summary>
public sealed class ClipeChaves
{
    public required string Nome { get; set; }
    public bool Laco { get; set; } = true;
    public int Quadros { get; set; }
    public required SortedDictionary<int, (Quaternion R, Vector3 T)>[] Chaves { get; init; }

    /// <summary>Um clipe vazio (todos os nós no repouso).</summary>
    public static ClipeChaves Novo(EsqueletoAnim e, string nome, int quadros, bool laco = true) => new()
    {
        Nome = nome, Laco = laco, Quadros = Math.Clamp(quadros, 1, Ps2Personagem.MaxQuadros),
        Chaves = [.. Enumerable.Range(0, e.N).Select(_ => new SortedDictionary<int, (Quaternion, Vector3)>())],
    };

    /// <summary>Um clipe do arquivo: o nó que não muda fica com uma chave só (no quadro 0); o que muda, com uma por quadro.</summary>
    public static ClipeChaves DoClipe(EsqueletoAnim e, ClipeAnim c)
    {
        ClipeChaves k = Novo(e, c.Nome, c.R.Length, c.Laco);
        for (int b = 0; b < e.N; b++)
        {
            bool muda = false;
            for (int f = 1; f < c.R.Length && !muda; f++)
                muda = MathF.Abs(Quaternion.Dot(c.R[f][b], c.R[0][b])) < 0.999999f || Vector3.DistanceSquared(c.T[f][b], c.T[0][b]) > 1e-10f;
            bool repouso = !muda && MathF.Abs(Quaternion.Dot(c.R[0][b], e.R[b])) > 0.999999f && Vector3.DistanceSquared(c.T[0][b], e.T[b]) < 1e-10f;
            if (repouso) continue;
            for (int f = 0; f < (muda ? c.R.Length : 1); f++) k.Chaves[b][f] = (c.R[f][b], c.T[f][b]);
        }
        return k;
    }

    /// <summary>A rotação e a posição locais do nó <paramref name="b"/> no quadro <paramref name="f"/>.</summary>
    public (Quaternion R, Vector3 T) Amostra(EsqueletoAnim e, int b, int f)
    {
        SortedDictionary<int, (Quaternion R, Vector3 T)> ch = Chaves[b];
        if (ch.Count == 0) return (e.R[b], e.T[b]);
        if (ch.TryGetValue(f, out var exato)) return exato;
        int antes = -1, depois = -1;
        foreach (int q in ch.Keys)
        {
            if (q < f) antes = q;
            else
            {
                depois = q;
                break;
            }
        }
        if (antes < 0) return ch[depois];
        if (depois < 0) return ch[antes];
        float a = (f - antes) / (float)(depois - antes);
        var (r0, t0) = ch[antes];
        var (r1, t1) = ch[depois];
        return (Quaternion.Normalize(Quaternion.Slerp(r0, r1, a)), Vector3.Lerp(t0, t1, a));
    }

    /// <summary>O clipe de um valor por quadro (o que vai para o .glb).</summary>
    public ClipeAnim ParaClipe(EsqueletoAnim e)
    {
        var r = new Quaternion[Quadros][];
        var t = new Vector3[Quadros][];
        for (int f = 0; f < Quadros; f++)
        {
            r[f] = new Quaternion[e.N];
            t[f] = new Vector3[e.N];
            for (int b = 0; b < e.N; b++) (r[f][b], t[f][b]) = Amostra(e, b, f);
        }
        return new ClipeAnim(Nome, Laco, r, t);
    }

    /// <summary>Uma cópia (a pose pendente da prévia não mexe no clipe).</summary>
    public ClipeChaves Clone() => new()
    {
        Nome = Nome, Laco = Laco, Quadros = Quadros,
        Chaves = [.. Chaves.Select(c => new SortedDictionary<int, (Quaternion, Vector3)>(c))],
    };
}

/// <summary>
/// PA2: a linha do tempo do personagem do PS2 (a da janela do PS1, <c>MainWindow.Animacao.cs</c>, no esqueleto do .glb):
/// os clipes por chaves, a chave por nó (<c>I</c>) e a tirada (<c>Alt+I</c>), a prévia pela mesma conta do jogo e a
/// gravação no .glb (uma cópia do antes fica ao lado, <c>.glb.antes_animacao</c>, só na 1ª vez).
/// </summary>
public sealed class LinhaDoTempoPs2
{
    public required string Arquivo { get; init; }
    public required byte[] Glb { get; set; }
    public required EsqueletoAnim Esqueleto { get; init; }
    public List<ClipeChaves> Clipes { get; } = [];

    /// <summary>Os clipes mexidos desde a abertura (só eles são regravados no .glb).</summary>
    public HashSet<string> Mexidos { get; } = new(StringComparer.Ordinal);

    public static LinhaDoTempoPs2 Abrir(string glb)
    {
        if (!glb.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("a linha do tempo abre o .glb do personagem (o jogador ou um ator)");
        byte[] d = File.ReadAllBytes(glb);
        EsqueletoAnim e = Retarget.LerGlb(d);
        var l = new LinhaDoTempoPs2 { Arquivo = glb, Glb = d, Esqueleto = e };
        foreach (ClipeAnim c in e.Clipes) l.Clipes.Add(ClipeChaves.DoClipe(e, c));
        return l;
    }

    /// <summary>O nó do esqueleto pelo nome (-1 = não tem).</summary>
    public int No(string nome) => Array.IndexOf(Esqueleto.Nomes, nome);

    /// <summary>Um clipe novo (ou o do mesmo nome, se já existe).</summary>
    public int NovoClipe(string nome, int quadros, bool laco = true)
    {
        int i = Clipes.FindIndex(c => c.Nome == nome);
        if (i >= 0) return i;
        Clipes.Add(ClipeChaves.Novo(Esqueleto, nome, quadros, laco));
        Mexidos.Add(nome);
        return Clipes.Count - 1;
    }

    /// <summary>I: a chave do nó no quadro (a rotação e a posição locais).</summary>
    public void PorChave(int clipe, int no, int quadro, Quaternion r, Vector3 t)
    {
        ClipeChaves c = Clipes[clipe];
        c.Chaves[no][Math.Clamp(quadro, 0, c.Quadros - 1)] = (Quaternion.Normalize(r), t);
        Mexidos.Add(c.Nome);
    }

    /// <summary>Alt+I: tira a chave do nó no quadro. Devolve se tinha.</summary>
    public bool TirarChave(int clipe, int no, int quadro)
    {
        bool tinha = Clipes[clipe].Chaves[no].Remove(quadro);
        if (tinha) Mexidos.Add(Clipes[clipe].Nome);
        return tinha;
    }

    /// <summary>O .glb com os clipes de <paramref name="clipes"/> (null = os mexidos) no lugar dos de mesmo nome.</summary>
    public byte[] ComClipes(IEnumerable<ClipeChaves>? clipes = null) =>
        Retarget.GravarNoGlb(Glb, Esqueleto, [.. (clipes ?? Clipes.Where(c => Mexidos.Contains(c.Nome))).Select(c => c.ParaClipe(Esqueleto))]);

    /// <summary>
    /// A prévia pela conta do jogo: o .glb com <paramref name="clipe"/> lido pelo <see cref="Ps2Personagem.Ler"/> (o mesmo
    /// do build); devolve os dados e o número do clipe neles. É o que o PS2 desenha (o skin pelo
    /// <see cref="Ps2Personagem.PosicaoNoJogo"/>).
    /// </summary>
    public (Ps2PersonagemDados Dados, int Clipe) Previa(ClipeChaves clipe)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "ps2_linha_" + Guid.NewGuid().ToString("N")[..8] + ".glb");
        try
        {
            File.WriteAllBytes(tmp, ComClipes([clipe]));
            var problemas = new List<string>();
            Ps2PersonagemDados d = Ps2Personagem.Ler(tmp, problemas) ?? throw new InvalidDataException("a prévia não abre no leitor do PS2: " + string.Join(" ", problemas));
            int ci = d.Clipes.FindIndex(x => x.Nome == clipe.Nome);
            if (ci < 0) throw new InvalidDataException($"o clipe \"{clipe.Nome}\" não entrou no .glb");
            return (d, ci);
        }
        finally
        {
            File.Delete(tmp);
        }
    }

    /// <summary>Grava os clipes mexidos no .glb (conferido pelo leitor do PS2 antes).</summary>
    public void Salvar()
    {
        if (Mexidos.Count == 0) return;
        byte[] novo = ComClipes();
        string tmp = Path.Combine(Path.GetTempPath(), "ps2_linha_" + Guid.NewGuid().ToString("N")[..8] + ".glb");
        try
        {
            File.WriteAllBytes(tmp, novo);
            var problemas = new List<string>();
            if (Ps2Personagem.Ler(tmp, problemas) == null) throw new InvalidDataException("o .glb com os clipes novos não abre no leitor do PS2: " + string.Join(" ", problemas));
        }
        finally
        {
            File.Delete(tmp);
        }
        string antes = Arquivo + ".antes_animacao";
        if (!File.Exists(antes)) File.Copy(Arquivo, antes);
        File.WriteAllBytes(Arquivo, novo);
        Glb = novo;
        Mexidos.Clear();
    }

    /// <summary>O giro local em graus (X, Y e Z nos eixos do nó, em relação ao repouso) para a tela.</summary>
    public Vector3 GrausDe(int no, Quaternion r)
    {
        Quaternion d = Quaternion.Normalize(Quaternion.Inverse(Esqueleto.R[no]) * r);
        // XYZ: d = qz * qy * qx (o X primeiro)
        float sinx = 2 * (d.W * d.X + d.Y * d.Z), cosx = 1 - 2 * (d.X * d.X + d.Y * d.Y);
        float siny = Math.Clamp(2 * (d.W * d.Y - d.Z * d.X), -1, 1);
        float sinz = 2 * (d.W * d.Z + d.X * d.Y), cosz = 1 - 2 * (d.Y * d.Y + d.Z * d.Z);
        const float g = 180 / MathF.PI;
        return new Vector3(MathF.Atan2(sinx, cosx) * g, MathF.Asin(siny) * g, MathF.Atan2(sinz, cosz) * g);
    }

    /// <summary>A rotação local do nó para o giro em graus da tela (o inverso do <see cref="GrausDe"/>).</summary>
    public Quaternion DeGraus(int no, Vector3 graus)
    {
        const float k = MathF.PI / 180;
        Quaternion qx = Quaternion.CreateFromAxisAngle(Vector3.UnitX, graus.X * k);
        Quaternion qy = Quaternion.CreateFromAxisAngle(Vector3.UnitY, graus.Y * k);
        Quaternion qz = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, graus.Z * k);
        return Quaternion.Normalize(Esqueleto.R[no] * (qz * qy * qx));
    }
}
