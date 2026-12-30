using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Ps1Engine.Core.Producao;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>O que a geração do personagem deu: o .glb no projeto, o relatório do pipeline e a mensagem.</summary>
public sealed record CapturaGerada(bool Ok, string Mensagem, string? Glb = null, string? Relatorio = null);

/// <summary>
/// A fase D (item 34): a sessão recebida do celular vira o personagem do jogo. O Studio chama o pipeline do PC
/// (<c>tools/captura_pc</c>, item 32) no Python da AMD (<c>tools/ia/rocm</c>: tem o NumPy, o SciPy e o OpenCV que lê os
/// vídeos), confere o resultado pelo próprio leitor do jogo (<see cref="Ps2Personagem.Ler"/>) e põe o
/// <c>personagem.glb</c> em <c>assets/personagem</c>. Os .glb que já estavam lá vão para <c>assets/personagem_antigo</c>
/// (nada é apagado): o jogo usa o primeiro .glb da pasta.
/// </summary>
public sealed class CapturaPersonagem
{
    private readonly string _repo;
    private readonly IIaExecutor _x;

    public CapturaPersonagem(string repoRoot, IIaExecutor executor)
    {
        _repo = repoRoot;
        _x = executor;
    }

    /// <summary>O Python que roda o pipeline; null = o da AMD (<c>tools/ia/rocm</c>). Os testes trocam pelo do sistema.</summary>
    public string? PythonForcado { get; set; }

    public string Python => PythonForcado ?? Path.Combine(_repo, "tools", "ia", "rocm", "Scripts", "python.exe");
    public string Pasta => Path.Combine(_repo, "tools", "captura_pc");

    /// <summary>Sem o Blender a oclusão de ambiente não é assada (o pipeline avisa e segue).</summary>
    public bool SemBlender { get; set; }

    public TimeSpan Limite { get; set; } = TimeSpan.FromMinutes(20);

    public List<string> Falta()
    {
        var r = new List<string>();
        if (PythonForcado == null && !File.Exists(Python)) r.Add("o Python da AMD (tools/ia/rocm: sh tools/ia_workers/instalar_amd.sh)");
        if (!File.Exists(Path.Combine(Pasta, "pipeline.py"))) r.Add("o pipeline tools/captura_pc");
        return r;
    }

    public async Task<CapturaGerada> GerarAsync(string projectDir, string pastaSessao, Action<string>? linha = null, CancellationToken ct = default)
    {
        List<string> falta = Falta();
        if (falta.Count > 0) return new(false, "Falta: " + string.Join("; ", falta));
        if (!File.Exists(Path.Combine(pastaSessao, "manifesto.json"))) return new(false, "A pasta não é uma sessão do celular (falta o manifesto.json).");
        string tmp = Path.Combine(Path.GetTempPath(), "captura_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmp);
        try
        {
            string saida = Path.Combine(tmp, "personagem.glb");
            var args = new List<string> { "-m", "captura_pc", "gerar", pastaSessao, saida };
            if (SemBlender) args.Add("--sem-blender");
            var amb = new Dictionary<string, string>
            {
                ["PYTHONPATH"] = Path.Combine(_repo, "tools"), ["PYTHONIOENCODING"] = "utf-8", ["HF_HUB_OFFLINE"] = "1", ["TRANSFORMERS_OFFLINE"] = "1",
            };
            IaExecucao r = await _x.RodarAsync(Python, args, amb, Limite, ct, linha).ConfigureAwait(false);
            if (r.Estourou) return new(false, $"O pipeline passou de {Limite.TotalMinutes:0} min e foi parado.");
            if (r.Saida != 0 || !File.Exists(saida))
            {
                string fim = string.Join(" ", (r.Erros + "\n" + r.Texto).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).TakeLast(3));
                return new(false, "O pipeline falhou: " + fim);
            }
            var problemas = new List<string>();
            Ps2PersonagemDados? d = Ps2Personagem.Ler(saida, problemas);
            if (d == null) return new(false, "O personagem gerado não abre no leitor do jogo: " + string.Join("; ", problemas));
            string dir = Path.Combine(projectDir, Ps2Personagem.PastaPersonagem);
            Directory.CreateDirectory(dir);
            foreach (string antigo in Directory.GetFiles(dir, "*.glb"))
            {
                string guarda = Path.Combine(projectDir, "assets", "personagem_antigo");
                Directory.CreateDirectory(guarda);
                string alvo = Path.Combine(guarda, Path.GetFileNameWithoutExtension(antigo) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".glb");
                File.Move(antigo, alvo);
            }
            string glb = Path.Combine(dir, "personagem.glb");
            File.Copy(saida, glb, true);
            string? rel = null;
            foreach (string extra in new[] { "_textura.png", "_relatorio.json", "_grade.json" })
            {
                string de = Path.Combine(tmp, "personagem" + extra);
                if (!File.Exists(de)) continue;
                string para = Path.Combine(pastaSessao, "personagem" + extra);
                File.Copy(de, para, true);
                if (extra == "_relatorio.json") rel = para;
            }
            int tris = d.Pos.Count / 3;
            return new(true, string.Create(CultureInfo.InvariantCulture,
                $"✔ Personagem gerado: {tris} triângulos, {d.NOssos} ossos, clipes {string.Join(", ", d.Clipes.Select(c => c.Nome))}" +
                $"{(d.Esqueleto?.Pernas.Count == 2 ? ", IK dos pés ligado" : "")} → {Ps2Personagem.PastaPersonagem}/personagem.glb (o build leva para o jogo)."), glb, rel);
        }
        finally
        {
            try
            {
                Directory.Delete(tmp, true);
            }
            catch (IOException)
            {
            }
        }
    }
}

/// <summary>
/// Um quadro da prévia ao vivo: o tempo, os 32 pontos (metros, Y para cima) com a visibilidade e, opcionalmente, os
/// campos expandidos do modo Estúdio Completo (mãos, 52 feições, olhar, câmera ARCore, quadril e estado de gravação).
/// </summary>
public sealed record QuadroPrevia(
    float T,
    Vector3[] Pontos,
    float[] Vis,
    Vector3[]? MaoEsquerda = null,
    Vector3[]? MaoDireita = null,
    float[]? Feicoes = null,
    float[]? Olhar = null,
    Vector3? CameraPos = null,
    Quaternion? CameraGiro = null,
    Vector3? Quadril = null,
    bool Gravando = false,
    string? CameraId = null,
    long TimestampMs = 0);

/// <summary>
/// A prévia ao vivo (item 36l): o app manda os 32 pontos de cada quadro de análise por UDP (a porta
/// <see cref="Porta"/>), em JSON: <c>{"t": segundos, "p": [[x, y, z, visibilidade] × 32]}</c> (o Previa.pacote do app).
/// O Studio escuta e desenha o esqueleto enquanto a pessoa grava.
/// </summary>
public sealed class ReceptorPrevia : IDisposable
{
    public const int Porta = 47322;
    private readonly UdpClient _udp;
    private readonly CancellationTokenSource _parar = new();
    private readonly Task _laco;

    public event Action<QuadroPrevia>? Quadro;
    public event Action<QuadroVCamPc>? QuadroVCam;

    /// <summary>Os quadros recebidos (os pacotes que não são da prévia são ignorados).</summary>
    public int Recebidos { get; private set; }
    public int RecebidosVCam { get; private set; }

    public int PortaLocal => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;

    public ReceptorPrevia(int porta = Porta)
    {
        _udp = new UdpClient(AddressFamily.InterNetwork);
        _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        _udp.Client.Bind(new IPEndPoint(IPAddress.Any, porta));
        _laco = Task.Run(Escutar);
    }

    private async Task Escutar()
    {
        while (!_parar.IsCancellationRequested)
        {
            UdpReceiveResult r;
            try
            {
                r = await _udp.ReceiveAsync(_parar.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }
            if (Ler(r.Buffer) is { } q)
            {
                Recebidos++;
                Quadro?.Invoke(q);
            }
            else if (VCamPc.LerPacoteUdp(r.Buffer) is { } vq)
            {
                RecebidosVCam++;
                QuadroVCam?.Invoke(vq);
            }
        }
    }

    /// <summary>O pacote do app → o quadro (null se não é um pacote da prévia).</summary>
    public static QuadroPrevia? Ler(byte[] pacote)
    {
        try
        {
            using JsonDocument d = JsonDocument.Parse(pacote);
            JsonElement r = d.RootElement;
            if (!r.TryGetProperty("t", out JsonElement t) || !r.TryGetProperty("p", out JsonElement p) || p.GetArrayLength() != 32) return null;
            var pts = new Vector3[32];
            var vis = new float[32];
            int i = 0;
            foreach (JsonElement a in p.EnumerateArray())
            {
                if (a.GetArrayLength() < 4) return null;
                pts[i] = new Vector3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle());
                vis[i] = a[3].GetSingle();
                i++;
            }
            return new QuadroPrevia(
                t.GetSingle(),
                pts,
                vis,
                LerMao(r, "me"),
                LerMao(r, "md"),
                LerFloats(r, "f", 52),
                LerFloats(r, "o", 4),
                LerCameraPos(r),
                LerCameraGiro(r),
                LerVec3(r, "q"),
                r.TryGetProperty("grav", out JsonElement gv) && gv.ValueKind == JsonValueKind.True,
                r.TryGetProperty("id", out JsonElement idEl) && idEl.ValueKind == JsonValueKind.String ? idEl.GetString() : null,
                r.TryGetProperty("ts", out JsonElement tsEl) && tsEl.ValueKind == JsonValueKind.Number ? tsEl.GetInt64() : 0L);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static Vector3[]? LerMao(JsonElement r, string chave)
    {
        if (!r.TryGetProperty(chave, out JsonElement m) || m.ValueKind != JsonValueKind.Array || m.GetArrayLength() != 21) return null;
        var res = new Vector3[21];
        int i = 0;
        foreach (JsonElement a in m.EnumerateArray())
        {
            if (a.ValueKind != JsonValueKind.Array || a.GetArrayLength() < 3) return null;
            res[i++] = new Vector3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle());
        }
        return res;
    }

    private static float[]? LerFloats(JsonElement r, string chave, int n)
    {
        if (!r.TryGetProperty(chave, out JsonElement f) || f.ValueKind != JsonValueKind.Array || f.GetArrayLength() != n) return null;
        var res = new float[n];
        int i = 0;
        foreach (JsonElement x in f.EnumerateArray()) res[i++] = x.GetSingle();
        return res;
    }

    private static Vector3? LerVec3(JsonElement r, string chave)
    {
        if (!r.TryGetProperty(chave, out JsonElement v) || v.ValueKind != JsonValueKind.Array || v.GetArrayLength() < 3) return null;
        return new Vector3(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle());
    }

    private static Vector3? LerCameraPos(JsonElement r)
    {
        if (!r.TryGetProperty("cam", out JsonElement c) || c.ValueKind != JsonValueKind.Array || c.GetArrayLength() < 7) return null;
        return new Vector3(c[0].GetSingle(), c[1].GetSingle(), c[2].GetSingle());
    }

    private static Quaternion? LerCameraGiro(JsonElement r)
    {
        if (!r.TryGetProperty("cam", out JsonElement c) || c.ValueKind != JsonValueKind.Array || c.GetArrayLength() < 7) return null;
        return new Quaternion(c[3].GetSingle(), c[4].GetSingle(), c[5].GetSingle(), c[6].GetSingle());
    }

    public void Dispose()
    {
        _parar.Cancel();
        _udp.Dispose();
        try
        {
            _laco.Wait(1000);
        }
        catch (AggregateException)
        {
        }
        _parar.Dispose();
    }
}

/// <summary>
/// Grava os quadros recebidos em tempo real pelo <see cref="ReceptorPrevia"/> direto em um arquivo <c>.psmov3d</c>
/// compatível com o editor de Filme 3D, PS2 e PS1 (sem áudio; para áudio sincronizado com zero perda, use a tomada
/// gravada no celular via Wi-Fi/ZIP).
/// </summary>
public sealed class GravadorAoVivoPsmov3d
{
    private readonly List<QuadroFilme3d> _quadros = [];
    private readonly object _trava = new();
    private float _tInicio = float.NaN;
    private bool _temCamera;

    public int Quantidade
    {
        get
        {
            lock (_trava) return _quadros.Count;
        }
    }

    public void Adicionar(QuadroPrevia q)
    {
        lock (_trava)
        {
            if (float.IsNaN(_tInicio)) _tInicio = q.T;
            float t = Math.Max(0f, q.T - _tInicio);
            if (_quadros.Count > 0 && t <= _quadros[^1].T) t = _quadros[^1].T + 1f / 30f;
            long amostra = (long)Math.Round(t * Psmov3d.TaxaDoSkel32);
            var corpo = new (Vector3 P, float Vis)[32];
            for (int i = 0; i < 32; i++) corpo[i] = (q.Pontos[i], q.Vis[i]);
            (Vector3, Quaternion)? cam = q.CameraPos is { } cp && q.CameraGiro is { } cg ? (cp, cg) : null;
            if (cam != null) _temCamera = true;
            _quadros.Add(new QuadroFilme3d(amostra, t, corpo, q.Feicoes, q.Olhar ?? [], q.MaoEsquerda, q.MaoDireita, cam));
        }
    }

    public int Salvar(string arquivo, string? nome = null, float alturaAtorM = 1.75f)
    {
        List<QuadroFilme3d> copia;
        bool cam;
        lock (_trava)
        {
            copia = [.. _quadros];
            cam = _temCamera;
        }
        if (copia.Count == 0) return 0;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(arquivo))!);
        string json = JsonSerializer.Serialize(new
        {
            nome = nome ?? Path.GetFileNameWithoutExtension(arquivo),
            origem = "ao_vivo_udp",
            altura_ator_m = alturaAtorM,
            camera = cam ? "arcore" : "parada",
        });
        Psmov3d.Gravar(arquivo, Psmov3d.TaxaDoSkel32, 30, cam ? Psmov3d.CameraArCore : Psmov3d.CameraParada,
            Ps1Engine.Core.Filme3d.Filme3dAssar.Feicoes52, json, copia);
        return copia.Count;
    }
}

/// <summary>Um celular achado na rede: o nome do serviço, o IP e a porta do envio.</summary>
public sealed record CelularAchado(string Nome, string Ip, int Porta);

/// <summary>
/// Achar o celular sozinho (item 36l): o app se anuncia pelo mDNS (o NsdManager, o serviço <see cref="Servico"/>). O Studio
/// manda a pergunta PTR para o endereço do mDNS (224.0.0.251:5353) e lê as respostas (o PTR dá o nome, o SRV a porta e o A
/// o IP). Código próprio, só o pedaço do DNS que o mDNS usa (RFC 1035 e 6762).
/// </summary>
public static class DescobertaCelular
{
    public const string Servico = "_ps2scan3d._tcp.local";

    /// <summary>A pergunta PTR (id 0, uma pergunta, a classe IN com o bit de "responda direto para mim").</summary>
    public static byte[] Consulta()
    {
        var b = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (string parte in Servico.Split('.'))
        {
            byte[] p = Encoding.ASCII.GetBytes(parte);
            b.Add((byte)p.Length);
            b.AddRange(p);
        }
        b.Add(0);
        b.AddRange(new byte[] { 0, 12, 0x80, 1 }); // PTR, IN + QU
        return [.. b];
    }

    private static string Nome(byte[] d, ref int o)
    {
        var partes = new List<string>();
        int volta = -1, pulos = 0;
        while (true)
        {
            if (o >= d.Length) throw new InvalidDataException("nome cortado");
            byte n = d[o];
            if (n == 0)
            {
                o++;
                break;
            }
            if ((n & 0xC0) == 0xC0)
            {
                if (++pulos > 20) throw new InvalidDataException("ponteiros em laço");
                int alvo = ((n & 0x3F) << 8) | d[o + 1];
                if (volta < 0) volta = o + 2;
                o = alvo;
                continue;
            }
            partes.Add(Encoding.UTF8.GetString(d, o + 1, n));
            o += 1 + n;
        }
        if (volta >= 0) o = volta;
        return string.Join('.', partes);
    }

    /// <summary>Os celulares de uma resposta do mDNS (vazio se a resposta não fala do serviço do app).</summary>
    public static List<CelularAchado> Ler(byte[] d)
    {
        var instancias = new List<string>();
        var srv = new Dictionary<string, (string Host, int Porta)>(StringComparer.OrdinalIgnoreCase);
        var ips = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            int qd = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(4)), an = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(6));
            int ns = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(8)), ar = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(10));
            int o = 12;
            for (int i = 0; i < qd; i++)
            {
                Nome(d, ref o);
                o += 4;
            }
            for (int i = 0; i < an + ns + ar; i++)
            {
                string nome = Nome(d, ref o);
                int tipo = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(o));
                int tam = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(o + 8));
                int dados = o + 10;
                if (tipo == 12 && nome.Equals(Servico, StringComparison.OrdinalIgnoreCase))
                {
                    int p = dados;
                    instancias.Add(Nome(d, ref p));
                }
                else if (tipo == 33)
                {
                    int porta = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(dados + 4));
                    int p = dados + 6;
                    srv[nome] = (Nome(d, ref p), porta);
                }
                else if (tipo == 1 && tam == 4)
                {
                    ips[nome] = $"{d[dados]}.{d[dados + 1]}.{d[dados + 2]}.{d[dados + 3]}";
                }
                o = dados + tam;
            }
        }
        catch (InvalidDataException)
        {
            // uma resposta cortada: fica o que já foi lido
        }
        catch (ArgumentOutOfRangeException)
        {
            // uma resposta cortada: fica o que já foi lido
        }
        catch (IndexOutOfRangeException)
        {
            // uma resposta cortada: fica o que já foi lido
        }
        var r = new List<CelularAchado>();
        foreach (string inst in instancias.Distinct())
        {
            if (!srv.TryGetValue(inst, out var s) || !ips.TryGetValue(s.Host, out string? ip)) continue;
            r.Add(new CelularAchado(inst.Split('.')[0], ip, s.Porta));
        }
        return r;
    }

    /// <summary>Pergunta na rede local e espera as respostas por <paramref name="espera"/>.</summary>
    public static async Task<List<CelularAchado>> ProcurarAsync(TimeSpan espera, CancellationToken ct = default)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
        byte[] q = Consulta();
        await udp.SendAsync(q, q.Length, new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353)).ConfigureAwait(false);
        var achados = new List<CelularAchado>();
        using var tempo = CancellationTokenSource.CreateLinkedTokenSource(ct);
        tempo.CancelAfter(espera);
        while (true)
        {
            try
            {
                UdpReceiveResult r = await udp.ReceiveAsync(tempo.Token).ConfigureAwait(false);
                foreach (CelularAchado c in Ler(r.Buffer))
                    if (!achados.Any(a => a.Ip == c.Ip)) achados.Add(c);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException)
            {
                break;
            }
        }
        return achados;
    }
}

/// <summary>Um pedido do diretor por voz (o ai_manifest.json do app): o tipo, o que gerar e os números ditos.</summary>
public sealed record PedidoDiretor(string Tipo, string Descricao, IReadOnlyDictionary<string, int> Numeros, string? Parte, string Fala)
{
    public int? Numero(string k) => Numeros.TryGetValue(k, out int v) ? v : null;
}

/// <summary>
/// O ditado vira assets (itens 36m e 39g): o ai_manifest.json da sessão (o do app pelo Vosk, ou o do Whisper do PC, que
/// é mais preciso, quando existe) e cada pedido mandado para a esteira que já existe no Studio:
/// <list type="bullet">
/// <item>o objeto 3D → a Produção IA inteira (a ideia, a imagem, a malha nos limites do PS2);</item>
/// <item>a textura → a IA de imagem (o FLUX ou o leve), pixelada no lado pedido (até 256) com 256 cores;</item>
/// <item>o som → os efeitos por IA (Stable Audio Open → VAG; IaEfeitos);</item>
/// <item>a música → a música por IA (ACE-Step; Ps2MusicaIa).</item>
/// </list>
/// O que falta instalar (os pesos da Stability, o ACE-Step) volta como mensagem, sem fingir.
/// </summary>
public sealed class DiretorIa
{
    private readonly string _repo;
    private readonly IIaExecutor _x;
    private readonly IaFerramentas _f;

    public DiretorIa(string repoRoot, IIaExecutor executor, IaFerramentas? ferramentas = null)
    {
        _repo = repoRoot;
        _x = executor;
        _f = ferramentas ?? IaFerramentas.DoRepositorio(repoRoot);
    }

    /// <summary>Os pedidos da sessão (o ai_manifest_whisper.json, se o PC já transcreveu; senão o ai_manifest.json do app).</summary>
    public static List<PedidoDiretor> Ler(string pastaSessao)
    {
        string w = Path.Combine(pastaSessao, "ai_manifest_whisper.json"), a = Path.Combine(pastaSessao, "ai_manifest.json");
        string? arq = File.Exists(w) ? w : File.Exists(a) ? a : null;
        if (arq == null) return [];
        using JsonDocument d = JsonDocument.Parse(File.ReadAllText(arq));
        var r = new List<PedidoDiretor>();
        if (!d.RootElement.TryGetProperty("pedidos", out JsonElement ps)) return r;
        foreach (JsonElement p in ps.EnumerateArray())
        {
            var n = new Dictionary<string, int>();
            foreach (JsonProperty x in p.EnumerateObject())
                if (x.Value.ValueKind == JsonValueKind.Number && x.Value.TryGetInt32(out int v)) n[x.Name] = v;
            r.Add(new PedidoDiretor(p.GetProperty("tipo").GetString() ?? "", p.GetProperty("descricao").GetString() ?? "", n,
                p.TryGetProperty("parte", out JsonElement pt) ? pt.GetString() : null, p.TryGetProperty("fala", out JsonElement f) ? f.GetString() ?? "" : ""));
        }
        return r;
    }

    /// <summary>O nome do arquivo do pedido: letras minúsculas, números e "_", até 12 (o limite dos efeitos).</summary>
    public static string NomeDe(PedidoDiretor p, int indice)
    {
        string s = IaOrquestrador.Slug(p.Descricao);
        if (s.Length > 9) s = s[..9].TrimEnd('_');
        return $"{s}_{indice}";
    }

    public static PedidoEfeito ParaEfeito(PedidoDiretor p) =>
        new(p.Descricao, Math.Clamp(p.Numero("segundos") ?? 2, 1, (int)IaEfeitos.SegundosMax));

    public static PedidoMusicaIa ParaMusica(PedidoDiretor p) => new()
    {
        Descricao = p.Descricao,
        Segundos = Math.Clamp(p.Numero("segundos") ?? 60, Ps2MusicaIa.SegundosMin, Ps2MusicaIa.SegundosMax),
        Bpm = p.Numero("bpm") ?? 0,
    };

    /// <summary>O lado da textura: o pedido (8 a 256, potência de 2) ou 256.</summary>
    public static int LadoDe(PedidoDiretor p)
    {
        int l = p.Numero("lado") ?? 256;
        int lado = 8;
        while (lado * 2 <= Math.Clamp(l, 8, 256)) lado *= 2;
        return lado;
    }

    public async Task<string> GerarAsync(string projectDir, PedidoDiretor p, int indice, Action<string>? linha = null, CancellationToken ct = default)
    {
        string nome = NomeDe(p, indice);
        switch (p.Tipo)
        {
            case "objeto3d":
            {
                var orq = new IaOrquestrador(projectDir, _f, _x);
                IaObjeto o = await orq.EsteiraAsync(p.Descricao, 7 + indice, IaTipo.Objeto, new Progress<string>(s => linha?.Invoke(s)), ct).ConfigureAwait(false);
                string preso = p.Numero("no") is int no && no is >= 0 and < 32 ? $" (para prender no ponto {no}, {Esqueleto32.Nomes[no]}, na aba Cena)" : "";
                return $"✔ objeto 3D \"{o.Nome}\": {o.Faces} faces em assets/ia/{o.Pasta}{preso}.";
            }
            case "textura":
            {
                var orq = new IaOrquestrador(projectDir, _f, _x);
                string dir = Path.Combine(projectDir, "assets", "texturas_voz");
                Directory.CreateDirectory(dir);
                string bruta = Path.Combine(dir, nome + "_ia.png");
                await orq.GerarImagemAsync("seamless texture, " + p.Descricao, 7 + indice, bruta, ct).ConfigureAwait(false);
                int lado = LadoDe(p);
                PixelImage px = IaPosProcesso.Pixelate(File.ReadAllBytes(bruta), lado, 256);
                string destino = Path.Combine(dir, nome + ".png");
                File.WriteAllBytes(destino, IaPosProcesso.ToPng(px));
                return $"✔ textura {lado}x{lado} de até 256 cores em assets/texturas_voz/{nome}.png{(p.Parte != null ? $" (para: {p.Parte})" : "")}.";
            }
            case "som":
            {
                EfeitoGerado r = await new IaEfeitos(_repo, _x).GerarAsync(projectDir, nome, ParaEfeito(p), linha, ct).ConfigureAwait(false);
                return r.Ok ? r.Mensagem : "✖ som: " + r.Mensagem;
            }
            case "musica":
            {
                Ps2MusicaIaGerada r = await new Ps2MusicaIa(_repo, _x).GerarAsync(projectDir, nome, ParaMusica(p), linha, ct).ConfigureAwait(false);
                return r.Ok ? r.Mensagem : "✖ música: " + r.Mensagem;
            }
            default:
                return $"✖ pedido de tipo desconhecido: {p.Tipo}";
        }
    }
}

/// <summary>
/// A ponte com o FreeMoCap instalado no PC (AGPL-3.0, usado como programa de fora; aval de 2026-10-17, DT-141): o Studio
/// chama o <c>tools/captura_pc/freemocap.py</c>, que fala com o servidor da janela dele (a porta achada pelo processo).
/// <list type="bullet">
/// <item><b>Mandar:</b> os vídeos da sessão (e os de outras câmeras) vão para o FreeMoCap, que sincroniza, importa e processa
/// (sem abrir o Blender);</item>
/// <item><b>Trazer:</b> o esqueleto 3D da gravação dele vira um clipe da sessão (<c>clipes_extra.json</c>), que o
/// personagem ganha no próximo "Gerar personagem". Com uma câmera só ele avisa que não há profundidade.</item>
/// </list>
/// </summary>
public sealed class FreeMoCapPonte
{
    private readonly string _repo;
    private readonly IIaExecutor _x;

    public FreeMoCapPonte(string repoRoot, IIaExecutor executor)
    {
        _repo = repoRoot;
        _x = executor;
    }

    /// <summary>O Python que roda a ponte (só usa o NumPy); null = o da AMD, senão o do sistema.</summary>
    public string? PythonForcado { get; set; }

    public string Python
    {
        get
        {
            if (PythonForcado != null) return PythonForcado;
            string amd = Path.Combine(_repo, "tools", "ia", "rocm", "Scripts", "python.exe");
            return File.Exists(amd) ? amd : "python";
        }
    }

    /// <summary>A pasta das gravações do FreeMoCap (a de costume: freemocap_data/recordings da pasta do usuário).</summary>
    public static string PastaGravacoes() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "freemocap_data", "recordings");

    /// <summary>As gravações já processadas (com o esqueleto 3D), da mais nova para a mais velha.</summary>
    public static List<string> Gravacoes(string? pasta = null)
    {
        pasta ??= PastaGravacoes();
        if (!Directory.Exists(pasta)) return [];
        return [.. Directory.GetDirectories(pasta)
            .Where(d => File.Exists(Path.Combine(d, "output_data", "rtmpose_body_3d_xyz.npy")))
            .OrderByDescending(Directory.GetLastWriteTimeUtc)];
    }

    private async Task<(bool Ok, List<string> Linhas)> Rodar(List<string> args, Action<string>? linha, CancellationToken ct)
    {
        var amb = new Dictionary<string, string> { ["PYTHONPATH"] = Path.Combine(_repo, "tools"), ["PYTHONIOENCODING"] = "utf-8" };
        var linhas = new List<string>();
        IaExecucao r = await _x.RodarAsync(Python, ["-m", "captura_pc", "freemocap", .. args], amb, TimeSpan.FromMinutes(90), ct,
            l => { lock (linhas) linhas.Add(l); linha?.Invoke(l); }).ConfigureAwait(false);
        if (r.Estourou) linhas.Add("FREEMOCAP FALHOU passou de 90 min");
        foreach (string l in (r.Texto + "\n" + r.Erros).Split('\n').Select(x => x.Trim()).Where(x => x.StartsWith("FREEMOCAP", StringComparison.Ordinal)))
            if (!linhas.Contains(l)) linhas.Add(l);
        return (r.Saida == 0 && linhas.Any(l => l.StartsWith("FREEMOCAP OK", StringComparison.Ordinal)), linhas);
    }

    /// <summary>Manda os vídeos da sessão (mais os de outras câmeras, sincronizados por um flash de luz) para o FreeMoCap.</summary>
    public Task<(bool Ok, List<string> Linhas)> MandarAsync(string pastaSessao, IReadOnlyList<string>? outrosVideos = null, Action<string>? linha = null,
        CancellationToken ct = default)
    {
        var a = new List<string> { "enviar", pastaSessao };
        foreach (string v in outrosVideos ?? []) a.AddRange(["--video", v]);
        if ((outrosVideos?.Count ?? 0) > 0) a.AddRange(["--sincronizar", "brilho"]);
        return Rodar(a, linha, ct);
    }

    /// <summary>Traz o esqueleto da gravação do FreeMoCap como o clipe <paramref name="clipe"/> da sessão.</summary>
    public Task<(bool Ok, List<string> Linhas)> TrazerAsync(string gravacao, string pastaSessao, string clipe, bool laco = true, Action<string>? linha = null,
        CancellationToken ct = default)
    {
        var a = new List<string> { "trazer", gravacao, pastaSessao, "--clipe", clipe };
        if (!laco) a.Add("--sem-laco");
        return Rodar(a, linha, ct);
    }
}
