using System.Buffers.Binary;
using System.Numerics;
using SkiaSharp;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um clipe de um <c>.anm</c> RenderWare (as chaves do HAnim): a duração e as chaves de cada osso, em ordem.</summary>
public sealed record RwClipe(float Duracao, List<RwChave>[] Chaves);

/// <summary>Uma chave do HAnim: o tempo, a rotação (quatérnio) e a posição do osso em relação ao pai.</summary>
public readonly record struct RwChave(float Tempo, Quaternion Rotacao, Vector3 Posicao);

/// <summary>
/// O personagem RenderWare animado (DT-109, item 37.1 do pacote ps2e), com código próprio: um <c>.dff</c> com skin e
/// hierarquia e os <c>.anm</c> dele na mesma pasta (um clipe por arquivo, com o nome do arquivo). O formato segue o
/// <c>skin.cpp</c>, o <c>hanim.cpp</c> e o <c>anim.cpp</c> do librw (MIT, github.com/aap/librw):
/// <list type="bullet">
/// <item>o skin (bloco 0x116 na extensão da geometria): o número de ossos, os usados e o máximo de pesos; os 4 ossos e os
/// 4 pesos de cada vértice; a matriz inversa de ligação de cada osso (no formato antigo, cada uma depois de 4 bytes
/// 0xDEADDEAD);</item>
/// <item>a hierarquia (bloco 0x11E na extensão do frame do 1º osso): o id, o índice e as flags de cada nó, em pré-ordem;
/// as flags PUSH (2) e POP (1) dão o pai de cada um. O osso <i>i</i> do skin é o nó <i>i</i> da hierarquia;</item>
/// <item>o <c>.anm</c> (bloco 0x1B, as chaves do tipo 1): o tempo, o quatérnio, a posição e a chave anterior do mesmo osso;
/// as primeiras chaves são a 1ª de cada osso, na ordem da hierarquia.</item>
/// </list>
/// A matriz de um osso num instante é a das chaves (interpoladas: posição linear, rotação pelo slerp) vezes a do pai, e o
/// vértice vai para o modelo pela matriz inversa de ligação vezes essa (o que o renderizador de skin do librw faz). Depois o
/// personagem passa pelo mesmo caminho do GLB (<see cref="ParaOJogo"/>): a altura do jogo e os 2 ossos de maior peso por
/// vértice. Conferido contra um .dff e .anm gravados pelo librw a partir do personagem de teste e os vértices que o próprio
/// librw anima (tools/ps2_gs/rw_nativo/gera_personagem_rw.cpp), nos testes do gate ps2. Não lido: a geometria nativa de PS2
/// (o skin já montado para a VU) e as chaves comprimidas (tipo 2).
/// </summary>
public static partial class Ps2Personagem
{
    private const uint TipoSkin = 0x116, TipoHAnim = 0x11E, TipoNomeFrame = 0x253F2FE, TipoAnimacao = 0x1B;

    private static float F(byte[] d, int o) => BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(o));
    private static int I(byte[] d, int o) => BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o));

    private static float DescomprimirFloat16(ushort v)
    {
        uint bits = (uint)(v & 0x8000u) << 16;
        if ((v & 0x7FFFu) != 0) bits |= ((uint)(v & 0x7FFFu) << 12) + 0x38000000u;
        return BitConverter.Int32BitsToSingle(unchecked((int)bits));
    }

    /// <summary>Lê um <c>.anm</c> (HAnim tipo 1 sem compressão ou tipo 2 comprimido) com <paramref name="nos"/> ossos.</summary>
    public static RwClipe LerAnm(byte[] d, int nos)
    {
        var b = RwDff.Ler(d, 0, d.Length);
        if (b.Tipo != TipoAnimacao) throw new InvalidDataException($"não é uma animação RenderWare (.anm): o 1º bloco é 0x{b.Tipo:X}, não o 0x1B");
        int o = b.Inicio;
        if (I(d, o) != 0x100) throw new InvalidDataException($"a versão da animação é 0x{I(d, o):X}; só a 0x100 é lida");
        int tipo = I(d, o + 4), n = I(d, o + 8);
        float dur = F(d, o + 16);
        var osso = new int[n];
        var chaves = Enumerable.Range(0, nos).Select(_ => new List<RwChave>()).ToArray();
        if (tipo == 1)
        {
            if (n < 2 * nos || o + 20 + n * 36 > b.Fim) throw new InvalidDataException($"a animação tem {n} chaves para {nos} ossos (no mínimo 2 por osso)");
            for (int k = 0; k < n; k++)
            {
                int p = o + 20 + k * 36;
                int ant = I(d, p + 32) / 36;
                var q = new Quaternion(F(d, p + 4), F(d, p + 8), F(d, p + 12), F(d, p + 16));
                var c = new RwChave(F(d, p), q, new Vector3(F(d, p + 20), F(d, p + 24), F(d, p + 28)));
                if (k < nos) osso[k] = k;
                else if (ant < 0 || ant >= k) throw new InvalidDataException($"a chave {k} aponta para a chave {ant}, que não vem antes dela");
                else osso[k] = osso[ant];
                chaves[osso[k]].Add(c);
            }
        }
        else if (tipo == 2)
        {
            if (n < 2 * nos || o + 20 + n * 24 + 24 > b.Fim) throw new InvalidDataException($"a animação comprimida tem {n} chaves e não cabe no bloco");
            int custom = o + 20 + n * 24;
            var offset = new Vector3(F(d, custom), F(d, custom + 4), F(d, custom + 8));
            var scale = new Vector3(F(d, custom + 12), F(d, custom + 16), F(d, custom + 20));
            for (int k = 0; k < n; k++)
            {
                int p = o + 20 + k * 24;
                ushort U16(int off) => BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(off));
                var q = new Quaternion(DescomprimirFloat16(U16(p + 4)), DescomprimirFloat16(U16(p + 6)), DescomprimirFloat16(U16(p + 8)), DescomprimirFloat16(U16(p + 10)));
                var pos = new Vector3(DescomprimirFloat16(U16(p + 12)), DescomprimirFloat16(U16(p + 14)), DescomprimirFloat16(U16(p + 16))) * scale + offset;
                int ant = I(d, p + 20) / 24;
                var c = new RwChave(F(d, p), q, pos);
                if (k < nos) osso[k] = k;
                else if (ant < 0 || ant >= k) throw new InvalidDataException($"a chave {k} aponta para a chave {ant}, que não vem antes dela");
                else osso[k] = osso[ant];
                chaves[osso[k]].Add(c);
            }
        }
        else
        {
            throw new InvalidDataException($"a animação usa chaves do tipo {tipo}: só os tipos 1 e 2 são lidos");
        }
        foreach (List<RwChave> l in chaves)
        {
            if (l.Count < 2) throw new InvalidDataException("um osso tem menos de 2 chaves na animação");
            for (int i = 1; i < l.Count; i++)
                if (l[i].Tempo < l[i - 1].Tempo) throw new InvalidDataException("as chaves de um osso não estão em ordem de tempo");
        }
        return new RwClipe(dur, chaves);
    }

    /// <summary>A matriz local de cada osso no instante <paramref name="t"/> (o interpolador do HAnim).</summary>
    public static Matrix4x4[] Locais(RwClipe c, float t)
    {
        var r = new Matrix4x4[c.Chaves.Length];
        for (int b = 0; b < r.Length; b++)
        {
            List<RwChave> l = c.Chaves[b];
            int i = 0;
            // o trecho que começa na última chave já alcançada (como o addTime do librw: num tempo igual ao de uma chave, o
            // trecho que começa nela)
            while (i < l.Count - 2 && l[i + 1].Tempo <= t) i++;
            RwChave k1 = l[i], k2 = l[i + 1];
            float a = k2.Tempo > k1.Tempo ? Math.Clamp((t - k1.Tempo) / (k2.Tempo - k1.Tempo), 0f, 1f) : 0f;
            Quaternion q = Slerp(k1.Rotacao, k2.Rotacao, a);
            Vector3 p = Vector3.Lerp(k1.Posicao, k2.Posicao, a);
            Matrix4x4 m = Matrix4x4.CreateFromQuaternion(q);
            m.Translation = p;
            r[b] = m;
        }
        return r;
    }

    /// <summary>
    /// O slerp do librw (base.cpp), igual conta a conta: as chaves dos arquivos nem sempre têm o quatérnio com tamanho 1, e
    /// aí o slerp do .NET dá outro resultado. Pelo caminho mais curto; quase iguais (ou fora do domínio do acos) = o 1º.
    /// </summary>
    public static Quaternion Slerp(Quaternion q, Quaternion p, float a)
    {
        float c = Quaternion.Dot(q, p);
        if (c < 0f)
        {
            c = -c;
            q = Quaternion.Negate(q);
        }
        float phi = MathF.Acos(c);
        if (phi > 0.00001f)
        {
            float s = MathF.Sin(phi);
            return q * (MathF.Sin((1f - a) * phi) / s) + p * (MathF.Sin(a * phi) / s);
        }
        return q;
    }

    /// <summary>O pai de cada nó da hierarquia pelas flags PUSH e POP (como o updateMatrices do librw); -1 = a raiz.</summary>
    public static int[] PaisDaHierarquia(int[] flags)
    {
        var pais = new int[flags.Length];
        var pilha = new Stack<int>();
        int pai = -1;
        pilha.Push(pai);
        for (int i = 0; i < flags.Length; i++)
        {
            pais[i] = pai;
            if ((flags[i] & 2) != 0) pilha.Push(pai);
            pai = i;
            if ((flags[i] & 1) != 0)
            {
                if (pilha.Count == 0) throw new InvalidDataException("as flags da hierarquia tiram da pilha mais do que puseram");
                pai = pilha.Pop();
            }
        }
        return pais;
    }

    /// <summary>
    /// Lê o .dff com skin e os .anm (a pasta do .dff, ou <paramref name="anms"/>). Os vértices ficam no espaço de ligação
    /// e as matrizes de cada quadro os levam para o modelo, como no GLB.
    /// </summary>
    private static Esqueleto LerDff(byte[] d, string pasta, IReadOnlyList<string>? anms = null) => LerDff(d, pasta, anms, out _);

    /// <summary>O mesmo, dizendo quais cantos de triângulo vêm de pedaços com skin (os outros são os rígidos).</summary>
    private static Esqueleto LerDff(byte[] d, string pasta, IReadOnlyList<string>? anms, out bool[] doSkin)
    {
        var clump = RwDff.Ler(d, 0, d.Length);
        if (clump.Tipo != RwDff.TipoClump) throw new InvalidDataException($"não é um modelo RenderWare (.dff): o 1º bloco é 0x{clump.Tipo:X}");
        if (clump.Fim < d.Length) clump = clump with { Tamanho = d.Length - clump.Inicio };
        List<RwDff.Bloco> partes = RwDff.Filhos(d, clump);
        RwDff.Bloco lf = partes.FirstOrDefault(b => b.Tipo == RwDff.TipoFrames);
        if (lf.Tipo != RwDff.TipoFrames) throw new InvalidDataException("o clump não tem a lista de frames");
        Matrix4x4[] ltm = RwDff.Frames(d, lf);
        int nf = ltm.Length;
        var paiFrame = new int[nf];
        RwDff.Bloco fst = RwDff.Primeiro(d, lf, RwDff.TipoStruct);
        for (int i = 0; i < nf; i++) paiFrame[i] = I(d, fst.Inicio + 4 + i * 56 + 48);
        // as extensões dos frames, na ordem: o id do HAnim, a hierarquia e o nome
        var idFrame = Enumerable.Repeat(-1, nf).ToArray();
        var nomeFrame = new string[nf];
        int frameHier = -1;
        int[] idsNos = [], flagsNos = [];
        List<RwDff.Bloco> exts = RwDff.Filhos(d, lf).Where(b => b.Tipo == RwDff.TipoExtensao).ToList();
        for (int i = 0; i < nf && i < exts.Count; i++)
        {
            foreach (RwDff.Bloco x in RwDff.Filhos(d, exts[i]))
            {
                if (x.Tipo == TipoNomeFrame) nomeFrame[i] = System.Text.Encoding.ASCII.GetString(d, x.Inicio, x.Tamanho).TrimEnd('\0');
                if (x.Tipo != TipoHAnim) continue;
                RwDff.Bloco h = x;
                if (I(d, h.Inicio) != 0x100) throw new InvalidDataException("a versão do bloco da hierarquia (HAnim) não é a 0x100");
                idFrame[i] = I(d, h.Inicio + 4);
                int nn = I(d, h.Inicio + 8);
                if (nn <= 0) continue;
                if (nn > 256 || h.Inicio + 20 + nn * 12 > h.Fim) throw new InvalidDataException($"a hierarquia diz ter {nn} ossos");
                frameHier = i;
                idsNos = new int[nn];
                flagsNos = new int[nn];
                for (int k = 0; k < nn; k++)
                {
                    idsNos[k] = I(d, h.Inicio + 20 + k * 12);
                    flagsNos[k] = I(d, h.Inicio + 20 + k * 12 + 8);
                }
            }
        }
        if (frameHier < 0) throw new InvalidDataException("o modelo não tem a hierarquia dos ossos (o bloco HAnim 0x11E)");
        int nb = idsNos.Length;
        // o frame de cada nó (pelo id; ids repetidos: o 1º que ainda não foi usado, como o attach do librw)
        var frameNo = new int[nb];
        var usado = new bool[nf];
        for (int k = 0; k < nb; k++)
        {
            frameNo[k] = Enumerable.Range(0, nf).FirstOrDefault(f => idFrame[f] == idsNos[k] && !usado[f], -1);
            if (frameNo[k] >= 0) usado[frameNo[k]] = true;
        }
        int[] pais = PaisDaHierarquia(flagsNos);
        // a raiz da hierarquia fica embaixo do pai do frame que a guarda (o LTM dele)
        Matrix4x4 raiz = paiFrame[frameHier] >= 0 ? ltm[paiFrame[frameHier]] : Matrix4x4.Identity;

        // os pedaços (atomics), na ordem do arquivo: os com skin e os rígidos (presos a um frame: seguem o osso mais perto)
        RwDff.Bloco lg = partes.FirstOrDefault(b => b.Tipo == RwDff.TipoListaGeometrias);
        if (lg.Tipo != RwDff.TipoListaGeometrias) throw new InvalidDataException("o clump não tem a lista de geometrias");
        List<RwDff.Bloco> geos = RwDff.Filhos(d, lg).Where(b => b.Tipo == RwDff.TipoGeometria).ToList();
        var pedacos = new List<(RwGeometria G, int[][]? Js, float[][]? Ws, int Frame)>();
        Matrix4x4[]? inv = null;
        foreach (RwDff.Bloco at in partes.Where(b => b.Tipo == RwDff.TipoAtomic))
        {
            RwDff.Bloco st = RwDff.Primeiro(d, at, RwDff.TipoStruct);
            int frame = I(d, st.Inicio), gi = I(d, st.Inicio + 4);
            if (gi < 0 || gi >= geos.Count) throw new InvalidDataException($"um pedaço aponta para a geometria {gi}, mas há {geos.Count}");
            RwGeometria rg = RwDff.Geometria(d, geos[gi]); // dá erro claro se a geometria for nativa de PS2
            RwDff.Bloco ext = RwDff.Filhos(d, geos[gi]).FirstOrDefault(b => b.Tipo == RwDff.TipoExtensao);
            RwDff.Bloco skin = ext.Tipo == RwDff.TipoExtensao ? RwDff.Filhos(d, ext).FirstOrDefault(b => b.Tipo == TipoSkin) : default;
            if (skin.Tipo != TipoSkin)
            {
                pedacos.Add((rg, null, null, frame));
                continue;
            }
            var (js, ws, invG) = LerSkin(d, skin, rg.Posicoes.Count, nb);
            if (inv == null) inv = invG;
            else if (Enumerable.Range(0, nb).Any(k => !Perto(inv[k], invG[k])))
                throw new InvalidDataException("os pedaços do modelo têm matrizes de ligação diferentes para o mesmo osso: esse arranjo não é lido");
            pedacos.Add((rg, js, ws, frame));
        }
        if (inv == null) throw new InvalidDataException("nenhum pedaço do modelo tem o skin (o bloco 0x116): é um modelo sem esqueleto");
        // o osso de cada frame (para os pedaços rígidos): o próprio, ou o do frame pai mais perto
        var ossoDoFrame = new int[nf];
        for (int f = 0; f < nf; f++)
        {
            int k = Array.IndexOf(frameNo, f);
            ossoDoFrame[f] = k >= 0 ? k : paiFrame[f] >= 0 && paiFrame[f] < f ? ossoDoFrame[paiFrame[f]] : 0;
        }

        var e = new Esqueleto { NOssos = nb };
        // a textura: a do 1º material com textura, de um .png com o nome dela ou de um .txd da pasta
        string? nomeTex = pedacos.SelectMany(p => p.G.Materiais).Select(m => m.Textura).FirstOrDefault(t => t.Length > 0);
        byte[]? img = nomeTex != null ? ImagemDaTextura(pasta, nomeTex) : null;
        var semTex = new List<bool>();
        var cantosDoSkin = new List<bool>();
        foreach (var (rg, js, ws, frame) in pedacos)
        {
            int nv = rg.Posicoes.Count;
            int osso = frame >= 0 && frame < nf ? ossoDoFrame[frame] : 0;
            Matrix4x4 lugar = frame >= 0 && frame < nf ? ltm[frame] : Matrix4x4.Identity;
            foreach (var (a, bb, c, mat) in rg.Triangulos)
            {
                foreach (int v in new[] { a, bb, c })
                {
                    // o rígido vai para o espaço de ligação pelo lugar do frame dele
                    e.Pos.Add(js != null ? rg.Posicoes[v] : Vector3.Transform(rg.Posicoes[v], lugar));
                    RwMaterial m = rg.Materiais[mat];
                    var cor = new Vector3(m.R / 255f, m.G / 255f, m.B / 255f);
                    if (rg.Cores.Count == nv) cor *= new Vector3(rg.Cores[v].R / 255f, rg.Cores[v].G / 255f, rg.Cores[v].B / 255f);
                    e.Cor.Add(cor);
                    bool comTex = img != null && m.Textura == nomeTex && rg.Uv.Count == nv;
                    e.St.Add(comTex ? rg.Uv[v] : Vector2.Zero);
                    semTex.Add(!comTex);
                    e.Pesos.Add(js != null ? (js[v], ws![v]) : ([osso, 0, 0, 0], [1f, 0, 0, 0]));
                    cantosDoSkin.Add(js != null);
                }
            }
        }
        doSkin = [.. cantosDoSkin];
        e.Nomes = [.. Enumerable.Range(0, nb).Select(k => frameNo[k] >= 0 && nomeFrame[frameNo[k]] is { Length: > 0 } n ? n : $"osso {k}")];
        e.Pais = pais;
        e.Juntas = [.. inv.Select(m => Matrix4x4.Invert(m, out Matrix4x4 liga) ? liga.Translation : Vector3.Zero)];

        // os clipes: os .anm da pasta (o nome do arquivo é o nome do clipe)
        IReadOnlyList<string> arquivos = anms ?? (Directory.Exists(pasta) ? [.. Directory.EnumerateFiles(pasta, "*.anm").Order(StringComparer.Ordinal)] : []);
        var clipes = new List<RwClipe>();
        foreach (string a in arquivos)
        {
            clipes.Add(LerAnm(File.ReadAllBytes(a), nb));
            e.Clipes.Add((Path.GetFileNameWithoutExtension(a), true, Math.Clamp((int)MathF.Ceiling(clipes[^1].Duracao * Fps) + 1, 1, MaxQuadros)));
        }
        // a pose de ligação (sem clipe): a dos frames do arquivo
        Matrix4x4[] repouso = [.. Enumerable.Range(0, nb).Select(k => frameNo[k] >= 0 ? ltm[frameNo[k]] : Matrix4x4.Identity)];
        e.Matrizes = (ci, f) =>
        {
            Matrix4x4[] gl;
            if (ci < 0 || ci >= clipes.Count) gl = repouso;
            else gl = Globais(Locais(clipes[ci], Math.Min((float)f / Fps, clipes[ci].Duracao)), pais, raiz);
            return [.. Enumerable.Range(0, nb).Select(k => inv[k] * gl[k])];
        };
        int pulo = Escolher(e.Clipes.Select(x => x.Nome).ToList(), "pular");
        if (pulo >= 0) e.Clipes[pulo] = (e.Clipes[pulo].Nome, false, e.Clipes[pulo].Quadros);
        if (img != null)
        {
            bool algumaSem = semTex.Any(x => x);
            e.Textura = Textura8(img, algumaSem);
            if (e.Textura != null && algumaSem) e.SemTextura = [.. semTex];
        }
        return e;
    }

    /// <summary>O bloco do skin de uma geometria: os 4 ossos e os 4 pesos de cada vértice e as matrizes inversas de ligação.</summary>
    private static (int[][] Js, float[][] Ws, Matrix4x4[] Inv) LerSkin(byte[] d, RwDff.Bloco skin, int nv, int nb)
    {
        int o = skin.Inicio;
        int nOssos = d[o], nUsados = d[o + 1];
        bool antigo = nUsados == 0;
        o += 4 + (antigo ? 0 : nUsados);
        if (nOssos != nb) throw new InvalidDataException($"o skin tem {nOssos} ossos e a hierarquia {nb}");
        if (o + nv * 20 + nOssos * (antigo ? 68 : 64) > skin.Fim) throw new InvalidDataException("o bloco do skin é menor que os pesos e as matrizes");
        var js = new int[nv][];
        var ws = new float[nv][];
        for (int v = 0; v < nv; v++) js[v] = [d[o + 4 * v], d[o + 4 * v + 1], d[o + 4 * v + 2], d[o + 4 * v + 3]];
        o += 4 * nv;
        for (int v = 0; v < nv; v++) ws[v] = [F(d, o + 16 * v), F(d, o + 16 * v + 4), F(d, o + 16 * v + 8), F(d, o + 16 * v + 12)];
        o += 16 * nv;
        var inv = new Matrix4x4[nb];
        for (int k = 0; k < nb; k++)
        {
            if (antigo) o += 4; // 0xDEADDEAD
            inv[k] = new Matrix4x4(F(d, o), F(d, o + 4), F(d, o + 8), 0, F(d, o + 16), F(d, o + 20), F(d, o + 24), 0,
                F(d, o + 32), F(d, o + 36), F(d, o + 40), 0, F(d, o + 48), F(d, o + 52), F(d, o + 56), 1);
            o += 64;
        }
        for (int v = 0; v < nv; v++)
            for (int k = 0; k < 4; k++)
                if (ws[v][k] != 0f && js[v][k] >= nb) throw new InvalidDataException("um vértice aponta para um osso que não existe");
        return (js, ws, inv);
    }

    private static bool Perto(Matrix4x4 a, Matrix4x4 b)
    {
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++)
                if (MathF.Abs(a[i, j] - b[i, j]) > 1e-3f * Math.Max(1f, MathF.Abs(a[i, j]))) return false;
        return true;
    }

    /// <summary>A matriz de cada osso no modelo: a local vezes a do pai (a raiz embaixo de <paramref name="raiz"/>).</summary>
    public static Matrix4x4[] Globais(Matrix4x4[] locais, int[] pais, Matrix4x4 raiz)
    {
        var g = new Matrix4x4[locais.Length];
        for (int b = 0; b < g.Length; b++) g[b] = locais[b] * (pais[b] >= 0 ? g[pais[b]] : raiz);
        return g;
    }

    /// <summary>
    /// Os vértices do .dff animados no quadro <paramref name="quadro"/> do clipe <paramref name="clipe"/>, no espaço do
    /// modelo (antes de ir para o espaço do jogo), com todos os pesos (o que o skin do librw faz). Para conferir o leitor.
    /// </summary>
    public static List<Vector3> VerticesDoDff(byte[] dff, IReadOnlyList<string> anms, int clipe, int quadro)
    {
        Esqueleto e = LerDff(dff, "", anms, out bool[] doSkin);
        Matrix4x4[] m = e.Matrizes(clipe, quadro);
        // os pesos como estão no arquivo, sem dividir pela soma (o skin do librw e do console fazem assim)
        return [.. e.Pos.Select((p, i) => (p, i)).Where(x => doSkin[x.i]).Select(x =>
        {
            var (p, i) = x;
            Vector3 r = Vector3.Zero;
            for (int k = 0; k < e.Pesos[i].J.Length; k++)
                if (e.Pesos[i].W[k] != 0f) r += Vector3.Transform(p, m[e.Pesos[i].J[k]]) * e.Pesos[i].W[k];
            return r;
        })];
    }

    private static byte[]? ImagemDaTextura(string pasta, string nome)
    {
        if (!Directory.Exists(pasta)) return null;
        string png = Path.Combine(pasta, nome + ".png");
        if (File.Exists(png)) return File.ReadAllBytes(png);
        foreach (string txd in Directory.EnumerateFiles(pasta, "*.txd").Order(StringComparer.Ordinal))
        {
            RwTextura? t;
            try
            {
                t = RwTxd.Ler(txd).FirstOrDefault(x => string.Equals(x.Nome, nome, StringComparison.OrdinalIgnoreCase));
            }
            catch (InvalidDataException)
            {
                continue;
            }
            if (t == null) continue;
            var info = new SKImageInfo(t.Largura, t.Altura, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            using var bmp = new SKBitmap(info);
            System.Runtime.InteropServices.Marshal.Copy(t.Rgba, 0, bmp.GetPixels(), t.Rgba.Length);
            using SKImage im = SKImage.FromBitmap(bmp);
            using SKData dados = im.Encode(SKEncodedImageFormat.Png, 100);
            return dados.ToArray();
        }
        return null;
    }
}
