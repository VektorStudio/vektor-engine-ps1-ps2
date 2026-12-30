using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um material de um modelo RenderWare: a cor (RGBA) e o nome da textura (vazio = sem textura).</summary>
public sealed record RwMaterial(byte R, byte G, byte B, byte A, string Textura);

/// <summary>
/// Uma geometria de um modelo RenderWare já no lugar do frame dela (posições no espaço do modelo): vértices, UV (a 1ª
/// camada; vazio = sem UV), cor por vértice (prelit; vazio = sem), triângulos (3 índices + o material) e os materiais.
/// </summary>
public sealed record RwGeometria(List<Vector3> Posicoes, List<Vector2> Uv, List<(byte R, byte G, byte B, byte A)> Cores,
    List<(int A, int B, int C, int Material)> Triangulos, List<RwMaterial> Materiais);

/// <summary>
/// Leitor próprio de modelos RenderWare (<c>.dff</c>, o "clump"), escrito a partir da descrição pública do formato
/// binário feita pela comunidade (blocos com tipo, tamanho e versão; nenhum código do SDK da RenderWare). Lê a lista de
/// frames (as matrizes e a hierarquia), a lista de geometrias (vértices, UV, cores, triângulos e materiais com o nome da
/// textura) e os atomics (qual geometria vai em qual frame), e devolve as geometrias já no espaço do modelo. Geometrias
/// "nativas" de console (pré-montadas para a VU do PS2) não têm os vértices no formato aberto e dão erro claro.
/// </summary>
public static class RwDff
{
    public const uint TipoStruct = 0x01, TipoString = 0x02, TipoExtensao = 0x03, TipoTextura = 0x06, TipoMaterial = 0x07,
        TipoListaMateriais = 0x08, TipoFrames = 0x0E, TipoGeometria = 0x0F, TipoClump = 0x10, TipoAtomic = 0x14, TipoListaGeometrias = 0x1A,
        TipoBinMesh = 0x50E, TipoNativeData = 0x510;

    internal readonly record struct Bloco(uint Tipo, int Inicio, int Tamanho, uint Versao)
    {
        public int Fim => Inicio + Tamanho;
    }

    /// <summary>A versão da biblioteca guardada no bloco (ex.: 0x31000 para a 3.1.0.0): antiga (direta) ou empacotada.</summary>
    public static uint VersaoDe(uint marca) => (marca & 0xFFFF0000) == 0 ? marca << 8 : (((marca >> 14) & 0x3FF00) + 0x30000) | ((marca >> 16) & 0x3F);

    internal static Bloco Ler(byte[] d, int o, int fim)
    {
        if (o + 12 > fim) throw new InvalidDataException($"Bloco cortado na posição {o}.");
        var b = new Bloco(BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(o)), o + 12, BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o + 4)),
            BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(o + 8)));
        if (b.Tamanho < 0 || b.Fim > fim) throw new InvalidDataException($"Bloco 0x{b.Tipo:X} na posição {o} passa do fim ({b.Tamanho} bytes).");
        return b;
    }

    internal static List<Bloco> Filhos(byte[] d, Bloco pai)
    {
        var r = new List<Bloco>();
        for (int o = pai.Inicio; o < pai.Fim;)
        {
            Bloco b = Ler(d, o, pai.Fim);
            r.Add(b);
            o = b.Fim;
        }
        return r;
    }

    internal static Bloco Primeiro(byte[] d, Bloco pai, uint tipo)
    {
        foreach (Bloco b in Filhos(d, pai))
        {
            if (b.Tipo == tipo) return b;
        }
        throw new InvalidDataException($"Falta o bloco 0x{tipo:X} dentro do 0x{pai.Tipo:X}.");
    }

    private static float F(byte[] d, int o) => BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(o));

    private static int I(byte[] d, int o) => BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o));

    internal static string Texto(byte[] d, Bloco s)
    {
        int n = Array.IndexOf(d, (byte)0, s.Inicio, s.Tamanho);
        return Encoding.ASCII.GetString(d, s.Inicio, (n < 0 ? s.Fim : n) - s.Inicio);
    }

    public static List<RwGeometria> Ler(string arquivo) => Ler(File.ReadAllBytes(arquivo));

    public static List<RwGeometria> Ler(byte[] d)
    {
        Bloco clump = Ler(d, 0, d.Length);
        if (clump.Tipo != TipoClump) throw new InvalidDataException($"Não é um modelo RenderWare (.dff): o 1º bloco é 0x{clump.Tipo:X}, não o clump (0x10).");
        // exportadores antigos (e plugins que acrescentam a extensão depois) gravam o tamanho do clump menor que o
        // conteúdo: os últimos atomics e a extensão ficam depois do fim declarado, ainda dentro do arquivo
        if (clump.Fim < d.Length) clump = clump with { Tamanho = d.Length - clump.Inicio };
        List<Bloco> partes = Filhos(d, clump);
        Matrix4x4[] mundo = Frames(d, partes.FirstOrDefault(b => b.Tipo == TipoFrames));
        Bloco lista = partes.FirstOrDefault(b => b.Tipo == TipoListaGeometrias);
        if (lista.Tipo != TipoListaGeometrias) throw new InvalidDataException("O clump não tem a lista de geometrias (0x1A).");
        List<Bloco> geos = Filhos(d, lista).Where(b => b.Tipo == TipoGeometria).ToList();
        var lidas = geos.Select(g => Geometria(d, g)).ToList();
        var r = new List<RwGeometria>();
        var usadas = new HashSet<int>();
        foreach (Bloco at in partes.Where(b => b.Tipo == TipoAtomic))
        {
            Bloco st = Primeiro(d, at, TipoStruct);
            int frame = I(d, st.Inicio), geo = I(d, st.Inicio + 4);
            if (geo < 0 || geo >= lidas.Count) throw new InvalidDataException($"Atomic aponta para a geometria {geo}, mas há {lidas.Count}.");
            Matrix4x4 m = frame >= 0 && frame < mundo.Length ? mundo[frame] : Matrix4x4.Identity;
            r.Add(Transformar(lidas[geo], m));
            usadas.Add(geo);
        }
        // geometrias sem atomic ficam no lugar delas (alguns arquivos não usam atomics)
        for (int i = 0; i < lidas.Count; i++)
        {
            if (!usadas.Contains(i)) r.Add(lidas[i]);
        }
        return r;
    }

    private static RwGeometria Transformar(RwGeometria g, Matrix4x4 m) =>
        m.IsIdentity ? g : g with { Posicoes = g.Posicoes.Select(p => Vector3.Transform(p, m)).ToList() };

    /// <summary>A matriz de cada frame no espaço do modelo (a do frame vezes a do pai, que vem antes na lista).</summary>
    internal static Matrix4x4[] Frames(byte[] d, Bloco lista)
    {
        if (lista.Tipo != TipoFrames) return [];
        Bloco st = Primeiro(d, lista, TipoStruct);
        int n = I(d, st.Inicio);
        if (n < 0 || 4 + n * 56 > st.Tamanho) throw new InvalidDataException($"Lista de frames com {n} frames não cabe em {st.Tamanho} bytes.");
        var local = new Matrix4x4[n];
        var mundo = new Matrix4x4[n];
        for (int i = 0; i < n; i++)
        {
            int o = st.Inicio + 4 + i * 56;
            // 3x3 de rotação (direita, cima, frente, um vetor por linha) e a posição; depois o pai e as flags
            local[i] = new Matrix4x4(F(d, o), F(d, o + 4), F(d, o + 8), 0, F(d, o + 12), F(d, o + 16), F(d, o + 20), 0,
                F(d, o + 24), F(d, o + 28), F(d, o + 32), 0, F(d, o + 36), F(d, o + 40), F(d, o + 44), 1);
            int pai = I(d, o + 48);
            if (pai >= i) throw new InvalidDataException($"O frame {i} tem o pai {pai}, que vem depois dele.");
            mundo[i] = pai < 0 ? local[i] : local[i] * mundo[pai];
        }
        return mundo;
    }

    internal static RwGeometria Geometria(byte[] d, Bloco geo)
    {
        Bloco st = Primeiro(d, geo, TipoStruct);
        uint versao = VersaoDe(st.Versao);
        int o = st.Inicio;
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(o));
        int camadasUv = (int)((flags >> 16) & 0xFF);
        bool nativa = ((flags >> 24) & 0x01) != 0;
        if (camadasUv == 0) camadasUv = (flags & 0x80) != 0 ? 2 : (flags & 0x04) != 0 ? 1 : 0;
        int nTri = I(d, o + 4), nVert = I(d, o + 8), nMorph = I(d, o + 12);
        o += 16;
        if (versao < 0x34000) o += 12; // luz ambiente, especular e difusa (só nas versões antigas)
        if (nativa) return GeometriaNativa(d, geo, flags);
        if (nTri < 0 || nVert < 0 || nVert > 65536) throw new InvalidDataException($"Geometria com {nVert} vértices e {nTri} triângulos.");
        var cores = new List<(byte, byte, byte, byte)>();
        if ((flags & 0x08) != 0)
        {
            for (int i = 0; i < nVert; i++, o += 4) cores.Add((d[o], d[o + 1], d[o + 2], d[o + 3]));
        }
        var uv = new List<Vector2>();
        for (int c = 0; c < camadasUv; c++)
        {
            for (int i = 0; i < nVert; i++, o += 8)
            {
                if (c == 0) uv.Add(new Vector2(F(d, o), F(d, o + 4)));
            }
        }
        var tris = new List<(int, int, int, int)>();
        for (int i = 0; i < nTri; i++, o += 8)
        {
            // a ordem guardada é: vértice 2, vértice 1, material, vértice 3
            int v2 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o)), v1 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o + 2));
            int mat = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o + 4)), v3 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o + 6));
            if (v1 >= nVert || v2 >= nVert || v3 >= nVert) throw new InvalidDataException($"Triângulo {i} aponta para um vértice que não existe.");
            tris.Add((v1, v2, v3, mat));
        }
        var pos = new List<Vector3>();
        if (nMorph > 0)
        {
            o += 16; // esfera que envolve: centro e raio
            int temPos = I(d, o), temNormais = I(d, o + 4);
            o += 8;
            if (temPos != 0)
            {
                for (int i = 0; i < nVert; i++, o += 12) pos.Add(new Vector3(F(d, o), F(d, o + 4), F(d, o + 8)));
            }
            _ = temNormais;
        }
        if (o > st.Fim) throw new InvalidDataException($"A geometria passa do bloco ({o - st.Inicio} de {st.Tamanho} bytes).");
        if (pos.Count != nVert) throw new InvalidDataException("A geometria não tem as posições dos vértices.");
        var materiais = new List<RwMaterial>();
        Bloco lm = Filhos(d, geo).FirstOrDefault(b => b.Tipo == TipoListaMateriais);
        if (lm.Tipo == TipoListaMateriais)
        {
            Bloco lms = Primeiro(d, lm, TipoStruct);
            int n = I(d, lms.Inicio);
            var indices = Enumerable.Range(0, n).Select(k => I(d, lms.Inicio + 4 + k * 4)).ToList();
            List<Bloco> mats = Filhos(d, lm).Where(b => b.Tipo == TipoMaterial).ToList();
            var proprios = mats.Select(m => Material(d, m)).ToList();
            int prox = 0;
            foreach (int idx in indices)
            {
                // -1 = um material novo (o próximo bloco); outro número = repete um material já lido
                if (idx < 0) materiais.Add(prox < proprios.Count ? proprios[prox++] : new RwMaterial(255, 255, 255, 255, ""));
                else materiais.Add(idx < materiais.Count ? materiais[idx] : new RwMaterial(255, 255, 255, 255, ""));
            }
        }
        if (materiais.Count == 0) materiais.Add(new RwMaterial(255, 255, 255, 255, ""));
        if (tris.Any(t => t.Item4 >= materiais.Count)) throw new InvalidDataException("Um triângulo aponta para um material que não existe.");
        return new RwGeometria(pos, uv, cores, tris, materiais);
    }

    private static List<RwMaterial> Materiais(byte[] d, Bloco geo)
    {
        var materiais = new List<RwMaterial>();
        Bloco lm = Filhos(d, geo).FirstOrDefault(b => b.Tipo == TipoListaMateriais);
        if (lm.Tipo == TipoListaMateriais)
        {
            Bloco lms = Primeiro(d, lm, TipoStruct);
            int n = I(d, lms.Inicio);
            var indices = Enumerable.Range(0, n).Select(k => I(d, lms.Inicio + 4 + k * 4)).ToList();
            List<Bloco> mats = Filhos(d, lm).Where(b => b.Tipo == TipoMaterial).ToList();
            var proprios = mats.Select(m => Material(d, m)).ToList();
            int prox = 0;
            foreach (int idx in indices)
            {
                if (idx < 0) materiais.Add(prox < proprios.Count ? proprios[prox++] : new RwMaterial(255, 255, 255, 255, ""));
                else materiais.Add(idx < materiais.Count ? materiais[idx] : new RwMaterial(255, 255, 255, 255, ""));
            }
        }
        if (materiais.Count == 0) materiais.Add(new RwMaterial(255, 255, 255, 255, ""));
        return materiais;
    }

    /// <summary>Decodifica geometria nativa de PS2 (0x50E BinMesh + 0x510 NativeData com DMA/VIF UNPACK) em malha comum.</summary>
    private static RwGeometria GeometriaNativa(byte[] d, Bloco geo, uint geoFlags)
    {
        List<RwMaterial> materiais = Materiais(d, geo);
        Bloco ext = Filhos(d, geo).FirstOrDefault(b => b.Tipo == TipoExtensao);
        if (ext.Tipo != TipoExtensao) throw new InvalidDataException("Geometria nativa sem extensão (0x03).");
        List<Bloco> exts = Filhos(d, ext);
        Bloco binMesh = exts.FirstOrDefault(b => b.Tipo == TipoBinMesh);
        Bloco native = exts.FirstOrDefault(b => b.Tipo == TipoNativeData);
        if (binMesh.Tipo != TipoBinMesh || native.Tipo != TipoNativeData)
            throw new InvalidDataException("Geometria nativa sem BinMesh (0x50E) ou NativeData (0x510).");

        int meshFlags = I(d, binMesh.Inicio);
        int numMeshes = I(d, binMesh.Inicio + 4);
        bool faixa = (meshFlags & 1) != 0;
        int bmOff = binMesh.Inicio + 12;
        var meshMats = new int[numMeshes];
        for (int m = 0; m < numMeshes && bmOff + 8 <= binMesh.Fim; m++)
        {
            int nIdx = I(d, bmOff);
            meshMats[m] = Math.Clamp(I(d, bmOff + 4), 0, materiais.Count - 1);
            bmOff += 8 + Math.Max(0, nIdx) * 4;
        }

        Bloco nst = Filhos(d, native).FirstOrDefault(b => b.Tipo == TipoStruct);
        int nOff = nst.Tipo == TipoStruct ? nst.Inicio : native.Inicio;
        int nEnd = nst.Tipo == TipoStruct ? nst.Fim : native.Fim;
        if (nOff + 4 > nEnd || BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(nOff)) != 4u)
            throw new InvalidDataException("A geometria nativa não é da plataforma PS2 (id 4).");

        var pos = new List<Vector3>();
        var uv = new List<Vector2>();
        var cores = new List<(byte R, byte G, byte B, byte A)>();
        var tris = new List<(int A, int B, int C, int Material)>();
        bool temUv = false, temCor = false;

        int o = nOff + 4;
        for (int m = 0; m < numMeshes && o + 8 <= nEnd; m++)
        {
            int sz = I(d, o);
            o += 8;
            if (sz <= 0 || o + sz > nEnd) break;
            DecodificarMalhaVif(d, o, o + sz, faixa, meshMats[m], pos, uv, cores, tris, ref temUv, ref temCor);
            o += sz;
        }
        if (pos.Count == 0 || tris.Count == 0)
            throw new InvalidDataException("Geometria nativa de console sem lotes decodificáveis.");
        if (!temUv) uv.Clear();
        if (!temCor) cores.Clear();
        _ = geoFlags;
        return new RwGeometria(pos, uv, cores, tris, materiais);
    }

    private static void DecodificarMalhaVif(
        byte[] d, int baseOff, int endOff, bool faixa, int mat,
        List<Vector3> pos, List<Vector2> uv, List<(byte R, byte G, byte B, byte A)> cores,
        List<(int A, int B, int C, int Material)> tris, ref bool temUv, ref bool temCor)
    {
        var bp = new List<Vector3>();
        var badc = new List<uint>();
        var buv = new List<Vector2>();
        var bc = new List<(byte R, byte G, byte B, byte A)>();
        int falta = 0;
        bool inUnpack = false;
        uint unpackCode = 0;
        var buf = new List<byte>();
        bool uLocal = temUv, cLocal = temCor;

        void FlushBatch()
        {
            if (bp.Count == 0) return;
            int baseV = pos.Count;
            for (int i = 0; i < bp.Count; i++)
            {
                pos.Add(bp[i]);
                uv.Add(i < buv.Count ? buv[i] : Vector2.Zero);
                cores.Add(i < bc.Count ? bc[i] : ((byte)255, (byte)255, (byte)255, (byte)255));
            }
            for (int i = 2; i < bp.Count; i++)
            {
                int a, b, c;
                if (faixa)
                {
                    a = ((i - 2) & 1) != 0 ? i - 1 : i - 2;
                    b = ((i - 2) & 1) != 0 ? i - 2 : i - 1;
                    c = i;
                    if (i < badc.Count && (badc[i] & 0x8000u) != 0) continue;
                }
                else
                {
                    if (i % 3 != 2) continue;
                    a = i - 2; b = i - 1; c = i;
                }
                if (bp[a] == bp[b] || bp[b] == bp[c] || bp[a] == bp[c]) continue;
                tris.Add((baseV + a, baseV + b, baseV + c, mat));
            }
            bp.Clear(); badc.Clear(); buv.Clear(); bc.Clear();
        }

        void ProcessUnpack()
        {
            int cmd = (int)((unpackCode >> 24) & 0x7F);
            int num = (int)((unpackCode >> 16) & 0xFF);
            int usn = (int)((unpackCode >> 14) & 1);
            int vn = (cmd >> 2) & 3, vl = cmd & 3, comps = vn + 1;
            if (num == 0) num = 256;
            byte[] arr = [.. buf];
            if (vl == 0 && (comps == 3 || comps == 4))
            {
                bp.Clear(); badc.Clear();
                for (int i = 0; i < num && (i * comps + 3) * 4 <= arr.Length; i++)
                {
                    bp.Add(new Vector3(F(arr, i * comps * 4), F(arr, (i * comps + 1) * 4), F(arr, (i * comps + 2) * 4)));
                    badc.Add(comps == 4 ? BinaryPrimitives.ReadUInt32LittleEndian(arr.AsSpan((i * comps + 3) * 4)) : 0u);
                }
            }
            else if (vl == 0 && comps == 2)
            {
                buv.Clear();
                for (int i = 0; i < num && (i * 2 + 2) * 4 <= arr.Length; i++)
                    buv.Add(new Vector2(F(arr, i * 8), F(arr, i * 8 + 4)));
                uLocal = true;
            }
            else if (vl == 2 && comps == 4 && usn != 0)
            {
                bc.Clear();
                for (int i = 0; i < num && i * 4 + 4 <= arr.Length; i++)
                    bc.Add((arr[i * 4], arr[i * 4 + 1], arr[i * 4 + 2], arr[i * 4 + 3]));
                cLocal = true;
            }
        }

        void ParseVif(int sOff, int len)
        {
            for (int i = 0; i + 4 <= len; i += 4)
            {
                int p = sOff + i;
                if (p + 4 > endOff) return;
                uint w = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(p));
                if (falta > 0)
                {
                    if (inUnpack) { buf.Add(d[p]); buf.Add(d[p + 1]); buf.Add(d[p + 2]); buf.Add(d[p + 3]); }
                    falta -= 4;
                    if (falta <= 0 && inUnpack) { ProcessUnpack(); inUnpack = false; }
                    continue;
                }
                int cmd = (int)((w >> 24) & 0x7F), num = (int)((w >> 16) & 0xFF), imm = (int)(w & 0xFFFF);
                if ((cmd & 0x60) == 0x60)
                {
                    int vn = (cmd >> 2) & 3, vl = cmd & 3, el = num != 0 ? num : 256;
                    int bEl = vl == 3 ? 2 : (vn + 1) * (4 >> vl);
                    unpackCode = w; inUnpack = true; buf.Clear();
                    falta = (el * bEl + 3) & ~3;
                    if (falta == 0) { ProcessUnpack(); inUnpack = false; }
                    continue;
                }
                inUnpack = false;
                switch (cmd)
                {
                    case 0x20: falta = 4; break;
                    case 0x30: case 0x31: falta = 16; break;
                    case 0x4A: falta = (num != 0 ? num : 256) * 8; break;
                    case 0x50: case 0x51: falta = (imm != 0 ? imm : 65536) * 16; break;
                    case 0x14: case 0x15: case 0x17: FlushBatch(); break;
                }
            }
        }

        int q = baseOff;
        for (int voltas = 0; q + 16 <= endOff && voltas < 100000; voltas++)
        {
            uint lo = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(q));
            uint hi = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(q + 4));
            int qwc = (int)(lo & 0xFFFFu), id = (int)((lo >> 28) & 7);
            int addr = baseOff + (int)(hi & 0x7FFFFFFFu) * 16;
            ParseVif(q + 8, 8);
            if (id == 1) { if (q + 16 + qwc * 16 <= endOff) ParseVif(q + 16, qwc * 16); q += 16 + qwc * 16; }
            else if (id is 3 or 4) { if (addr >= baseOff && addr + qwc * 16 <= endOff) ParseVif(addr, qwc * 16); q += 16; }
            else if (id == 2) { if (q + 16 + qwc * 16 <= endOff) ParseVif(q + 16, qwc * 16); if (addr <= q) break; q = addr; }
            else if (id is 6 or 7) { if (q + 16 + qwc * 16 <= endOff) ParseVif(q + 16, qwc * 16); break; }
            else break;
        }
        FlushBatch();
        temUv = uLocal;
        temCor = cLocal;
    }

    private static RwMaterial Material(byte[] d, Bloco mat)
    {
        Bloco st = Primeiro(d, mat, TipoStruct);
        byte r = d[st.Inicio + 4], g = d[st.Inicio + 5], b = d[st.Inicio + 6], a = d[st.Inicio + 7];
        bool texturizado = I(d, st.Inicio + 12) != 0;
        string nome = "";
        if (texturizado)
        {
            Bloco tex = Filhos(d, mat).FirstOrDefault(x => x.Tipo == TipoTextura);
            if (tex.Tipo == TipoTextura)
            {
                Bloco s = Filhos(d, tex).FirstOrDefault(x => x.Tipo == TipoString);
                if (s.Tipo == TipoString) nome = Texto(d, s);
            }
        }
        return new RwMaterial(r, g, b, a, nome);
    }
}
