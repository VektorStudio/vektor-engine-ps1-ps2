using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>
/// Um quadro de uma tomada do Filme 3D: o relógio (a amostra do áudio e o tempo) e as partes que vieram. Desde 31/10
/// (DT-334), os 32 pontos na imagem em pé (<see cref="Imagem"/>: x, y de 0 a 1 e a visibilidade), que com a lente dão
/// onde o quadril estava na sala (<see cref="Ps1Engine.Core.Filme3d.QuadrilPelaImagem"/>).
/// </summary>
public sealed record QuadroFilme3d(long Amostra, float T, (Vector3 P, float Vis)[]? Corpo, float[]? Feicoes, float[] Olhar,
    Vector3[]? MaoEsquerda, Vector3[]? MaoDireita, (Vector3 Posicao, Quaternion Giro)? Camera, (float X, float Y, float Vis)[]? Imagem = null);

/// <summary>
/// Uma tomada .PSMOV3D do modo Filme 3D do app (item 54b; o <c>GravadorPsmov3d</c> do <c>Filme3d.kt</c>), little-endian:
/// o cabeçalho de 32 bytes ("PM3D", a versão 1, o tamanho do cabeçalho, a taxa do áudio, os quadros por segundo, o modo da
/// câmera virtual, os bytes por quadro) e os blocos "NOME", "TOMA", "QUAD", "AUDI" e "FIM ". As feições são lidas pelo
/// <b>nome</b> (a tabela "NOME" do arquivo), nunca pela posição. O áudio não é carregado: fica a posição e o tamanho dele
/// no arquivo, e <see cref="CopiarAudio"/> copia aos pedaços.
/// </summary>
public sealed class Psmov3d
{
    public const int Versao = 1;
    public const int CameraParada = 0;
    public const int CameraArCore = 1;
    private const int MaxNomes = 256;

    public int TaxaAudio { get; private init; }

    public int Fps { get; private init; }

    public int ModoCamera { get; private init; }

    public IReadOnlyList<string> Nomes { get; private init; } = [];

    public string TomadaJson { get; private init; } = "";

    public IReadOnlyList<QuadroFilme3d> Quadros { get; private init; } = [];

    /// <summary>Onde o .wav da tomada começa no arquivo e quantos bytes tem (0 = sem áudio).</summary>
    public long AudioPosicao { get; private init; }

    public long AudioBytes { get; private init; }

    public string Arquivo { get; private init; } = "";

    /// <summary>O valor de uma feição pelo nome (NaN se o arquivo não tem esse nome ou o quadro não tem o rosto).</summary>
    public float Feicao(QuadroFilme3d q, string nome)
    {
        int i = -1;
        for (int k = 0; k < Nomes.Count && i < 0; k++)
            if (Nomes[k] == nome) i = k;
        return i < 0 || q.Feicoes == null || i >= q.Feicoes.Length ? float.NaN : q.Feicoes[i];
    }

    /// <summary>A duração pelo relógio do áudio: da primeira à última amostra dos quadros, na taxa do arquivo.</summary>
    public double Segundos => Quadros.Count < 2 || TaxaAudio <= 0 ? 0 : (double)(Quadros[^1].Amostra - Quadros[0].Amostra) / TaxaAudio;

    /// <summary>O relógio de uma tomada que veio de um .SKEL32 (sem áudio): o tempo de cada quadro em amostras a 48 kHz.</summary>
    public const int TaxaDoSkel32 = 48000;

    /// <summary>A tomada veio de um .SKEL32 (só o corpo: sem rosto, mãos, câmera nem áudio)?</summary>
    public bool DoSkel32 { get; private init; }

    /// <summary>
    /// 31/10 (item B da captura): o .SKEL32 do Modelo 3D (o modo tripé do app, ou o do FreeMoCap pelo
    /// <c>tools/captura_pc/freemocap.py</c>) como uma tomada só com o corpo. Os eixos são os mesmos do Filme 3D (metros,
    /// a origem no quadril, o Y para cima, +Z saindo da tela: o app grava os dois pelo mesmo <c>Esqueleto32.deMediaPipe</c>
    /// com (x, −y, −z)), então o resto do caminho (o corte, o 1€, o retarget e o clipe do .CHR) é o do filme. A altura do
    /// ator vem do <c>manifesto.json</c> da sessão, se estiver na mesma pasta.
    /// </summary>
    public static Psmov3d LerSkel32(string arquivo)
    {
        var (fps, quadros) = Skel32.Ler(File.ReadAllBytes(arquivo));
        if (quadros.Count == 0) throw new InvalidDataException("o .SKEL32 não tem quadros");
        float t0 = quadros[0].T;
        var q = new List<QuadroFilme3d>(quadros.Count);
        long antes = -1;
        foreach (QuadroSkel32 s in quadros)
        {
            if (!float.IsFinite(s.T)) throw new InvalidDataException("o .SKEL32 tem um tempo inválido");
            long a = (long)Math.Round((double)(s.T - t0) * TaxaDoSkel32);
            if (a <= antes) continue; // o tempo que não anda (quadro repetido) sai: o relógio da tomada só vai para a frente
            antes = a;
            q.Add(new QuadroFilme3d(a, s.T - t0, s.Pontos, null, [], null, null, null));
        }
        string json = "{\"origem\":\"skel32\"}";
        string man = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(arquivo)) ?? ".", "manifesto.json");
        if (File.Exists(man))
        {
            try
            {
                float h = ManifestoCaptura.Ler(File.ReadAllText(man)).AlturaPessoa;
                if (h > 0) json = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{{\"origem\":\"skel32\",\"altura_ator_m\":{h}}}");
            }
            catch (System.Text.Json.JsonException)
            {
                // o manifesto que não abre: a tomada fica sem a altura (o Assar avisa)
            }
            catch (InvalidDataException)
            {
                // o mesmo caso acima
            }
            catch (KeyNotFoundException)
            {
                // o mesmo caso acima
            }
            catch (InvalidOperationException)
            {
                // o mesmo caso acima
            }
        }
        return new Psmov3d { TaxaAudio = TaxaDoSkel32, Fps = fps > 0 ? fps : 30, ModoCamera = CameraParada, Nomes = [], TomadaJson = json, Quadros = q, Arquivo = arquivo, DoSkel32 = true };
    }

    public static Psmov3d Ler(string arquivo)
    {
        using var f = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.Read);
        Span<byte> cab = stackalloc byte[32];
        int lidos = f.Read(cab);
        if (lidos >= 4 && cab[0] == 'S' && cab[1] == 'K' && cab[2] == '3' && cab[3] == '2')
        {
            f.Dispose();
            return LerSkel32(arquivo);
        }
        if (lidos != 32 || cab[0] != 'P' || cab[1] != 'M' || cab[2] != '3' || cab[3] != 'D')
            throw new InvalidDataException("não é um .PSMOV3D nem um .SKEL32");
        int versao = BinaryPrimitives.ReadInt32LittleEndian(cab[4..]);
        if (versao != Versao)
            throw new InvalidDataException(versao == 0x01000000 ? "o .PSMOV3D está em big-endian (o app tem de gravar em little-endian)" : $"o .PSMOV3D é da versão {versao} (este Studio lê a {Versao})");
        int tamCab = BinaryPrimitives.ReadInt32LittleEndian(cab[8..]);
        int taxa = BinaryPrimitives.ReadInt32LittleEndian(cab[12..]), fps = BinaryPrimitives.ReadInt32LittleEndian(cab[16..]);
        int modo = BinaryPrimitives.ReadInt32LittleEndian(cab[20..]), porQuadro = BinaryPrimitives.ReadInt32LittleEndian(cab[24..]);
        if (tamCab < 32 || taxa <= 0 || porQuadro < 16) throw new InvalidDataException("o cabeçalho do .PSMOV3D está estragado");
        f.Position = tamCab;
        var nomes = new List<string>();
        string tomada = "";
        var quadros = new List<QuadroFilme3d>();
        long audioPos = 0, audioBytes = 0;
        Span<byte> bh = stackalloc byte[8];
        while (f.Position + 8 <= f.Length)
        {
            f.ReadExactly(bh);
            string id = Encoding.ASCII.GetString(bh[..4]);
            long n = BinaryPrimitives.ReadUInt32LittleEndian(bh[4..]);
            long ini = f.Position;
            if (ini + n > f.Length) throw new InvalidDataException($"o bloco {id} do .PSMOV3D passa do fim do arquivo");
            if (id == "FIM ") break;
            switch (id)
            {
                case "NOME":
                    {
                        byte[] d = Bloco(f, n);
                        int k = BinaryPrimitives.ReadInt32LittleEndian(d);
                        if (k < 0 || k > MaxNomes) throw new InvalidDataException("a tabela de nomes do .PSMOV3D está estragada");
                        int o = 4;
                        for (int i = 0; i < k; i++)
                        {
                            int l = d[o++];
                            nomes.Add(Encoding.ASCII.GetString(d, o, l));
                            o += l;
                        }
                        break;
                    }
                case "TOMA":
                    tomada = Encoding.UTF8.GetString(Bloco(f, n));
                    break;
                case "QUAD":
                    {
                        byte[] d = Bloco(f, n);
                        int k = BinaryPrimitives.ReadInt32LittleEndian(d);
                        if (k < 0 || 4L + (long)k * porQuadro > n) throw new InvalidDataException("o bloco dos quadros do .PSMOV3D está cortado");
                        int nf = nomes.Count > 0 ? nomes.Count : 52;
                        // 31/10 (DT-334): os pontos na imagem vêm no fim do quadro, quando os bytes por quadro cabem eles
                        bool comImagem = porQuadro >= BytesPorQuadroComImagem(nf);
                        for (int i = 0; i < k; i++) quadros.Add(Quadro(d, 4 + i * porQuadro, nf, comImagem));
                        break;
                    }
                case "AUDI":
                    audioPos = ini;
                    audioBytes = n;
                    break;
            }
            f.Position = ini + n;
        }
        return new Psmov3d
        {
            TaxaAudio = taxa, Fps = fps, ModoCamera = modo, Nomes = nomes, TomadaJson = tomada, Quadros = quadros,
            AudioPosicao = audioPos, AudioBytes = audioBytes, Arquivo = arquivo,
        };
    }

    private static byte[] Bloco(FileStream f, long n)
    {
        var d = new byte[n];
        f.ReadExactly(d);
        return d;
    }

    private static QuadroFilme3d Quadro(byte[] d, int inicio, int nFeicoes, bool comImagem)
    {
        int o = inicio + 8;
        float F()
        {
            float v = BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(o));
            o += 4;
            return v;
        }
        long amostra = BinaryPrimitives.ReadInt64LittleEndian(d.AsSpan(inicio));
        float t = F();
        uint bits = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(o));
        o += 4;
        var corpo = new (Vector3, float)[32];
        for (int i = 0; i < 32; i++) corpo[i] = (new Vector3(F(), F(), F()), F());
        var fe = new float[nFeicoes];
        for (int i = 0; i < nFeicoes; i++) fe[i] = F();
        float[] olhar = [F(), F(), F(), F()];
        Vector3[] Mao()
        {
            var m = new Vector3[21];
            for (int i = 0; i < 21; i++) m[i] = new Vector3(F(), F(), F());
            return m;
        }
        Vector3[] me = Mao(), md = Mao();
        var pos = new Vector3(F(), F(), F());
        var giro = new Quaternion(F(), F(), F(), F());
        (float, float, float)[]? img = null;
        if (comImagem && (bits & 32) != 0)
        {
            img = new (float, float, float)[32];
            for (int i = 0; i < 32; i++) img[i] = (F(), F(), F());
        }
        return new QuadroFilme3d(amostra, t, (bits & 1) != 0 ? corpo : null, (bits & 2) != 0 ? fe : null, olhar, (bits & 4) != 0 ? me : null,
            (bits & 8) != 0 ? md : null, (bits & 16) != 0 ? (pos, giro) : null, img);
    }

    /// <summary>Copia o .wav da tomada para <paramref name="destino"/> aos pedaços de 64 KB (sem carregar o áudio inteiro).</summary>
    public long CopiarAudio(Stream destino)
    {
        if (AudioBytes == 0) return 0;
        using var f = new FileStream(Arquivo, FileMode.Open, FileAccess.Read, FileShare.Read);
        f.Position = AudioPosicao;
        var buf = new byte[1 << 16];
        long falta = AudioBytes;
        while (falta > 0)
        {
            int n = f.Read(buf, 0, (int)Math.Min(buf.Length, falta));
            if (n <= 0) throw new EndOfStreamException("o áudio do .PSMOV3D acabou antes do tamanho do bloco");
            destino.Write(buf, 0, n);
            falta -= n;
        }
        return AudioBytes;
    }

    /// <summary>Os bytes de um quadro com <paramref name="nFeicoes"/> feições (o POR_QUADRO do app com 52).</summary>
    public static int BytesPorQuadro(int nFeicoes) => 8 + 4 + 4 + 32 * 16 + nFeicoes * 4 + 4 * 4 + 2 * 21 * 12 + 7 * 4;

    /// <summary>31/10 (DT-334): os bytes de um quadro com os 32 pontos na imagem no fim (x, y, visibilidade: o POR_QUADRO novo do app).</summary>
    public static int BytesPorQuadroComImagem(int nFeicoes) => BytesPorQuadro(nFeicoes) + 32 * 12;

    /// <summary>
    /// Grava uma tomada no mesmo formato do <c>GravadorPsmov3d</c> do app (little-endian, versão 1): os testes do Filme 3D
    /// (item 54c/54d) montam tomadas sintéticas com o movimento que querem conferir, e o <c>ps1cli filme3d exemplo</c> grava
    /// uma para experimentar sem o celular. A parte que falta num quadro fica com zeros e o bit apagado, como no app.
    /// </summary>
    public static void Gravar(string arquivo, int taxaAudio, int fps, int modoCamera, IReadOnlyList<string> nomes, string tomadaJson,
        IReadOnlyList<QuadroFilme3d> quadros, byte[]? wav = null)
    {
        if (nomes.Count is 0 or > MaxNomes) throw new ArgumentException($"de 1 a {MaxNomes} nomes de feições", nameof(nomes));
        int porQuadro = BytesPorQuadroComImagem(nomes.Count);
        using var f = new FileStream(arquivo, FileMode.Create, FileAccess.Write);
        using var w = new BinaryWriter(f); // o BinaryWriter grava sempre em little-endian
        w.Write("PM3D"u8.ToArray());
        w.Write(Versao);
        w.Write(32);
        w.Write(taxaAudio);
        w.Write(fps);
        w.Write(modoCamera);
        w.Write(porQuadro);
        w.Write(0);
        void Bloco(string id, byte[] d)
        {
            w.Write(Encoding.ASCII.GetBytes(id));
            w.Write((uint)d.Length);
            w.Write(d);
        }
        using (var ms = new MemoryStream())
        {
            using var n = new BinaryWriter(ms);
            n.Write(nomes.Count);
            foreach (string s in nomes)
            {
                byte[] b = Encoding.ASCII.GetBytes(s);
                n.Write((byte)b.Length);
                n.Write(b);
            }
            n.Flush();
            Bloco("NOME", ms.ToArray());
        }
        Bloco("TOMA", Encoding.UTF8.GetBytes(tomadaJson));
        w.Write("QUAD"u8.ToArray());
        w.Write((uint)(4 + quadros.Count * porQuadro));
        w.Write(quadros.Count);
        foreach (QuadroFilme3d q in quadros)
        {
            uint bits = (q.Corpo?.Length == 32 ? 1u : 0) | (q.Feicoes?.Length == nomes.Count ? 2u : 0) | (q.MaoEsquerda?.Length == 21 ? 4u : 0) |
                        (q.MaoDireita?.Length == 21 ? 8u : 0) | (q.Camera != null ? 16u : 0) | (q.Imagem?.Length == 32 ? 32u : 0);
            w.Write(q.Amostra);
            w.Write(q.T);
            w.Write(bits);
            for (int i = 0; i < 32; i++)
            {
                var (p, v) = (bits & 1) != 0 ? q.Corpo![i] : (Vector3.Zero, 0f);
                w.Write(p.X);
                w.Write(p.Y);
                w.Write(p.Z);
                w.Write(v);
            }
            for (int i = 0; i < nomes.Count; i++) w.Write((bits & 2) != 0 ? q.Feicoes![i] : 0f);
            for (int i = 0; i < 4; i++) w.Write(i < q.Olhar.Length ? q.Olhar[i] : 0f);
            foreach (var (bit, mao) in (ReadOnlySpan<(uint, Vector3[]?)>)[(4u, q.MaoEsquerda), (8u, q.MaoDireita)])
                for (int i = 0; i < 21; i++)
                {
                    Vector3 p = (bits & bit) != 0 ? mao![i] : Vector3.Zero;
                    w.Write(p.X);
                    w.Write(p.Y);
                    w.Write(p.Z);
                }
            var (cp, cq) = q.Camera ?? (Vector3.Zero, new Quaternion(0, 0, 0, 0));
            foreach (float x in (ReadOnlySpan<float>)[cp.X, cp.Y, cp.Z, cq.X, cq.Y, cq.Z, cq.W]) w.Write(x);
            for (int i = 0; i < 32; i++)
            {
                var (ix, iy, iv) = (bits & 32) != 0 ? q.Imagem![i] : (0f, 0f, 0f);
                w.Write(ix);
                w.Write(iy);
                w.Write(iv);
            }
        }
        if (wav != null) Bloco("AUDI", wav);
        Bloco("FIM ", []);
    }

    /// <summary>A taxa do .wav embutido (do cabeçalho "fmt " dele), para conferir com a do .PSMOV3D.</summary>
    public int TaxaDoWav()
    {
        if (AudioBytes < 44) return 0;
        using var f = new FileStream(Arquivo, FileMode.Open, FileAccess.Read, FileShare.Read);
        f.Position = AudioPosicao;
        Span<byte> h = stackalloc byte[28];
        f.ReadExactly(h);
        return h[0] == 'R' && h[8] == 'W' ? BinaryPrimitives.ReadInt32LittleEndian(h[24..]) : 0;
    }
}
