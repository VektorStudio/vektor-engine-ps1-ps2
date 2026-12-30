using System.Globalization;
using System.Net.Http.Headers;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Producao;

/// <summary>Registro de um motor plugável de IA (3D, Voz ou Áudio) gravado em <c>ia-motores-3d.json</c>.</summary>
public sealed record MotorPlugavelIa(
    string Id,
    string Nome,
    string Categoria,
    string Modo,
    string Executavel,
    string Argumentos,
    string UrlEndpoint,
    string PastaTrabalho,
    string PerfilHardware,
    string Eixos,
    float Escala,
    int TimeoutMinutos,
    string RepositorioHf,
    DateTime CriadoEmUtc);

/// <summary>Resultado do teste rápido (Dry-run) antes de ativar um motor plugável na engine.</summary>
public sealed record ResultadoDryRunMotorIa(
    bool Ok,
    string Resumo,
    IReadOnlyList<string> Avisos);

/// <summary>
/// Gerencia o registro plugável <c>ia-motores-3d.json</c> (em <c>&lt;iaRoot&gt;</c>) permitindo adicionar, validar (dry-run),
/// escolher e executar motores externos de <b>3D</b> (imagem → malha), <b>Voz</b> (texto → WAV) e <b>Áudio</b> (prompt → WAV),
/// tanto via <b>comando/Python em venv isolado</b> quanto via <b>API HTTP local</b> (ex.: TRELLIS, InstantMesh, Meshy, XTTS).
/// </summary>
public sealed class IaMotoresPlugaveis
{
    public const string NomeArquivo = "ia-motores-3d.json";
    public const string Categoria3d = "3d";
    public const string CategoriaVoz = "voz";
    public const string CategoriaAudio = "audio";
    public const string ModoComando = "comando";
    public const string ModoHttp = "http";
    public const string EixoYBaixo = "y_baixo";
    public const string EixoYCima = "y_cima";
    public const string EixoGltf = "gltf";
    public const string EixoZCima = "z_cima";

    public static readonly string[] Categorias = [Categoria3d, CategoriaVoz, CategoriaAudio];
    public static readonly string[] Modos = [ModoComando, ModoHttp];
    public static readonly string[] EixosSuportados = [EixoYCima, EixoGltf, EixoZCima, EixoYBaixo];

    private static readonly Regex IdValido = new("^[a-z0-9][a-z0-9._-]{1,63}$", RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    private static readonly HttpClient HttpProbe = new() { Timeout = TimeSpan.FromSeconds(4) };
    private static readonly HttpClient HttpRun = new() { Timeout = TimeSpan.FromMinutes(30) };

    public string PastaIa { get; }
    public string CaminhoArquivo { get; }

    public IaMotoresPlugaveis(string pastaIa)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaIa);
        PastaIa = Path.GetFullPath(pastaIa);
        CaminhoArquivo = Path.Combine(PastaIa, NomeArquivo);
    }

    public static bool CategoriaValida(string? c) => c is Categoria3d or CategoriaVoz or CategoriaAudio;
    public static bool ModoValido(string? m) => m is ModoComando or ModoHttp;
    public static bool EixoValido(string? e) => e is EixoYBaixo or EixoYCima or EixoGltf or EixoZCima;

    public static string GerarId(string nome)
    {
        var sb = new StringBuilder();
        foreach (char ch in nome.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-' or '_') sb.Append(ch);
            else if (ch == ' ' && sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        string s = sb.ToString().Trim('-', '_', '.');
        if (s.Length < 2) s = "motor-" + Math.Abs(nome.GetHashCode(StringComparison.Ordinal) % 1000).ToString(CultureInfo.InvariantCulture);
        if (s.Length > 64) s = s[..64].TrimEnd('-', '_', '.');
        return s;
    }

    public IReadOnlyList<MotorPlugavelIa> Listar(string? categoria = null)
    {
        ArquivoRegistro reg = Ler();
        IEnumerable<MotorPlugavelIa> q = reg.Motores;
        if (!string.IsNullOrWhiteSpace(categoria))
            q = q.Where(m => string.Equals(m.Categoria, categoria, StringComparison.OrdinalIgnoreCase));
        return q.OrderBy(m => m.Categoria, StringComparer.OrdinalIgnoreCase)
                .ThenBy(m => m.Nome, StringComparer.OrdinalIgnoreCase)
                .ToArray();
    }

    public MotorPlugavelIa? Obter(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return Ler().Motores.FirstOrDefault(m => string.Equals(m.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<string> Validar(MotorPlugavelIa m)
    {
        var erros = new List<string>();
        if (string.IsNullOrWhiteSpace(m.Id) || !IdValido.IsMatch(m.Id))
            erros.Add("ID inválido (use 2..64 caracteres minúsculos: a-z, 0-9, '.', '-' ou '_').");
        if (string.IsNullOrWhiteSpace(m.Nome))
            erros.Add("Informe um nome amigável para o motor.");
        if (!CategoriaValida(m.Categoria))
            erros.Add($"Categoria inválida: '{m.Categoria}' (use 3d, voz ou audio).");
        if (!ModoValido(m.Modo))
            erros.Add($"Modo inválido: '{m.Modo}' (use comando ou http).");
        if (!EixoValido(m.Eixos))
            erros.Add($"Convenção de eixos inválida: '{m.Eixos}' (use y_cima, gltf, z_cima ou y_baixo).");
        if (!float.IsFinite(m.Escala) || m.Escala <= 0.0001f || m.Escala > 10000f)
            erros.Add("Escala deve estar entre 0,001 e 10000.");
        if (m.TimeoutMinutos is < 1 or > 120)
            erros.Add("Timeout deve ficar entre 1 e 120 minutos.");
        if (!string.IsNullOrWhiteSpace(m.PerfilHardware) && !IaHardwareDetector.PerfilValido(m.PerfilHardware))
            erros.Add($"Perfil de hardware inválido: '{m.PerfilHardware}'.");

        if (m.Modo == ModoComando)
        {
            if (string.IsNullOrWhiteSpace(m.Executavel))
                erros.Add("No modo comando, informe o executável (ex.: python.exe ou caminho do venv isolado).");
            if (string.IsNullOrWhiteSpace(m.Argumentos))
                erros.Add("No modo comando, informe os argumentos (ex.: worker.py --imagem {imagem} --saida {saida}).");
            else if (!m.Argumentos.Contains("{saida}", StringComparison.OrdinalIgnoreCase))
                erros.Add("Os argumentos precisam conter o marcador {saida}.");
            else if (m.Categoria == Categoria3d && !m.Argumentos.Contains("{imagem}", StringComparison.OrdinalIgnoreCase))
                erros.Add("Para motores 3D, os argumentos precisam conter {imagem}.");
            else if (m.Categoria == CategoriaVoz && !m.Argumentos.Contains("{texto}", StringComparison.OrdinalIgnoreCase) && !m.Argumentos.Contains("{pedido}", StringComparison.OrdinalIgnoreCase))
                erros.Add("Para motores de voz, os argumentos precisam conter {texto} ou {pedido}.");
        }
        else if (m.Modo == ModoHttp)
        {
            if (!Uri.TryCreate(m.UrlEndpoint, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https"))
                erros.Add("No modo HTTP, informe uma URL http:// ou https:// válida (ex.: http://127.0.0.1:8080/gerar).");
        }
        return erros;
    }

    public MotorPlugavelIa AdicionarOuAtualizar(MotorPlugavelIa motor)
    {
        ArgumentNullException.ThrowIfNull(motor);
        MotorPlugavelIa normalizado = motor with
        {
            Id = string.IsNullOrWhiteSpace(motor.Id) ? GerarId(motor.Nome) : motor.Id.Trim().ToLowerInvariant(),
            Nome = motor.Nome.Trim(),
            Categoria = motor.Categoria.Trim().ToLowerInvariant(),
            Modo = motor.Modo.Trim().ToLowerInvariant(),
            Executavel = motor.Executavel?.Trim() ?? "",
            Argumentos = motor.Argumentos?.Trim() ?? "",
            UrlEndpoint = motor.UrlEndpoint?.Trim() ?? "",
            PastaTrabalho = motor.PastaTrabalho?.Trim() ?? "",
            PerfilHardware = string.IsNullOrWhiteSpace(motor.PerfilHardware) ? "auto" : motor.PerfilHardware.Trim().ToLowerInvariant(),
            Eixos = string.IsNullOrWhiteSpace(motor.Eixos) ? EixoYCima : motor.Eixos.Trim().ToLowerInvariant(),
            Escala = motor.Escala <= 0 ? 1f : motor.Escala,
            TimeoutMinutos = motor.TimeoutMinutos <= 0 ? 15 : motor.TimeoutMinutos,
            RepositorioHf = motor.RepositorioHf?.Trim() ?? "",
            CriadoEmUtc = motor.CriadoEmUtc == default ? DateTime.UtcNow : motor.CriadoEmUtc,
        };

        IReadOnlyList<string> erros = Validar(normalizado);
        if (erros.Count > 0)
            throw new ArgumentException(string.Join(" ", erros), nameof(motor));

        ArquivoRegistro reg = Ler();
        int idx = reg.Motores.FindIndex(x => string.Equals(x.Id, normalizado.Id, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) reg.Motores[idx] = normalizado;
        else reg.Motores.Add(normalizado);
        Salvar(reg);
        return normalizado;
    }

    public bool Remover(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        ArquivoRegistro reg = Ler();
        int removed = reg.Motores.RemoveAll(x => string.Equals(x.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
        if (removed == 0) return false;
        Salvar(reg);
        return true;
    }

    /// <summary>Executa validação rápida (sem rodar geração pesada) do executável/script/pasta ou endpoint HTTP.</summary>
    public async Task<ResultadoDryRunMotorIa> DryRunAsync(string id, CancellationToken ct = default)
    {
        MotorPlugavelIa? m = Obter(id);
        if (m == null) return new ResultadoDryRunMotorIa(false, $"Motor '{id}' não encontrado em {NomeArquivo}.", []);
        return await DryRunAsync(m, ct).ConfigureAwait(false);
    }

    public async Task<ResultadoDryRunMotorIa> DryRunAsync(MotorPlugavelIa m, CancellationToken ct = default)
    {
        var avisos = new List<string>();
        IReadOnlyList<string> erros = Validar(m);
        if (erros.Count > 0)
            return new ResultadoDryRunMotorIa(false, string.Join(" ", erros), avisos);

        if (m.Modo == ModoComando)
        {
            string exeResolvido = ResolverCaminho(m.Executavel, m.PastaTrabalho);
            bool exeOk = File.Exists(exeResolvido) || AcharNoPath(m.Executavel) != null;
            if (!exeOk)
                return new ResultadoDryRunMotorIa(false, $"Executável não encontrado: '{m.Executavel}' (verifique o caminho do Python/venv isolado).", avisos);

            if (!string.IsNullOrWhiteSpace(m.PastaTrabalho) && !Directory.Exists(ResolverCaminho(m.PastaTrabalho, "")))
                return new ResultadoDryRunMotorIa(false, $"Pasta de trabalho inexistente: '{m.PastaTrabalho}'.", avisos);

            IReadOnlyList<string> tokens = ExpandirArgumentos(m.Argumentos, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["imagem"] = "teste.png",
                ["saida"] = "saida_teste.glb",
                ["textura"] = "textura_teste.png",
                ["texto"] = "teste",
                ["pedido"] = "pedido.json",
                ["voz"] = "padrao",
                ["prompt"] = "teste",
                ["faces"] = "500",
                ["altura"] = "1.7",
            });
            string? primeiroScript = tokens.FirstOrDefault(t =>
                t.EndsWith(".py", StringComparison.OrdinalIgnoreCase) ||
                t.EndsWith(".sh", StringComparison.OrdinalIgnoreCase) ||
                t.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) ||
                t.EndsWith(".bat", StringComparison.OrdinalIgnoreCase));
            if (primeiroScript != null)
            {
                string scriptPath = ResolverCaminho(primeiroScript, m.PastaTrabalho);
                if (!File.Exists(scriptPath))
                    avisos.Add($"Script '{primeiroScript}' não localizado no disco agora (confira o caminho relativo à pasta de trabalho).");
            }

            if (m.Categoria == Categoria3d && !m.Argumentos.Contains("{faces}", StringComparison.OrdinalIgnoreCase))
                avisos.Add("Dica: o worker não recebe {faces}; a engine aplicará a redução low-poly automaticamente após gerar a malha.");

            string resumo = avisos.Count == 0
                ? $"✔ Dry-run OK: executável e argumentos válidos para '{m.Nome}' (eixos: {m.Eixos}, escala: {m.Escala.ToString("0.###", CultureInfo.InvariantCulture)})."
                : $"⚠ Dry-run parcial para '{m.Nome}': executável encontrado, mas há {avisos.Count} aviso(s).";
            return new ResultadoDryRunMotorIa(avisos.Count == 0 || !avisos.Any(a => a.StartsWith("Script ", StringComparison.Ordinal)), resumo, avisos);
        }

        // Modo HTTP: testa conexão sem enviar dados pesados
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, m.UrlEndpoint);
            using HttpResponseMessage resp = await HttpProbe.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            string msg = $"✔ Endpoint acessível: HTTP {(int)resp.StatusCode} ({resp.ReasonPhrase}) em {m.UrlEndpoint}.";
            if ((int)resp.StatusCode == 405)
                msg = $"✔ Endpoint ativo (HTTP 405 em GET, normal para APIs que aceitam apenas POST): {m.UrlEndpoint}.";
            return new ResultadoDryRunMotorIa(true, msg, avisos);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or UriFormatException)
        {
            return new ResultadoDryRunMotorIa(false, $"✖ Endpoint inacessível agora ({ex.Message}). Inicie o servidor local antes de ativar.", avisos);
        }
    }

    public string ResolverCaminho(string caminho, string pastaTrabalho)
    {
        if (Path.IsPathRooted(caminho)) return caminho;
        if (!string.IsNullOrWhiteSpace(pastaTrabalho))
        {
            string baseDir = Path.IsPathRooted(pastaTrabalho) ? pastaTrabalho : Path.Combine(PastaIa, pastaTrabalho);
            string cand = Path.Combine(baseDir, caminho);
            if (File.Exists(cand) || Directory.Exists(cand)) return cand;
        }
        string emIa = Path.Combine(PastaIa, caminho);
        return File.Exists(emIa) || Directory.Exists(emIa) ? emIa : caminho;
    }

    /// <summary>Divide o template preservando aspas e substitui marcadores <c>{chave}</c> com segurança.</summary>
    public static IReadOnlyList<string> ExpandirArgumentos(string template, IReadOnlyDictionary<string, string> variaveis)
    {
        var tokens = new List<string>();
        var cur = new StringBuilder();
        bool emAspas = false;
        char aspa = '"';
        for (int i = 0; i < template.Length; i++)
        {
            char ch = template[i];
            if (emAspas)
            {
                if (ch == aspa) emAspas = false;
                else cur.Append(ch);
            }
            else if (ch is '"' or '\'')
            {
                emAspas = true;
                aspa = ch;
            }
            else if (char.IsWhiteSpace(ch))
            {
                if (cur.Length > 0) { tokens.Add(cur.ToString()); cur.Clear(); }
            }
            else
            {
                cur.Append(ch);
            }
        }
        if (cur.Length > 0) tokens.Add(cur.ToString());

        for (int i = 0; i < tokens.Count; i++)
        {
            string t = tokens[i];
            foreach (var kv in variaveis)
                t = t.Replace("{" + kv.Key + "}", kv.Value, StringComparison.OrdinalIgnoreCase);
            tokens[i] = t;
        }
        return tokens;
    }

    /// <summary>Normaliza eixos e escala da malha retornada por uma IA 3D externa para o espaço do Studio (Y para baixo).</summary>
    public static SceneMesh NormalizarMalhaSaida(SceneMesh malha, string eixos, float escala = 1f)
    {
        ArgumentNullException.ThrowIfNull(malha);
        float s = float.IsFinite(escala) && escala > 0.0001f ? escala : 1f;
        bool inverterFace = false;

        for (int i = 0; i < malha.Positions.Count; i++)
        {
            Vector3 p = malha.Positions[i] * s;
            malha.Positions[i] = eixos switch
            {
                EixoYCima or EixoGltf => new Vector3(p.X, -p.Y, p.Z),
                EixoZCima => new Vector3(p.X, -p.Z, p.Y),
                _ => p,
            };
        }

        if (eixos is EixoYCima or EixoGltf)
            inverterFace = true;

        if (inverterFace)
        {
            for (int i = 0; i < malha.Triangles.Count; i++)
            {
                MeshTriangle t = malha.Triangles[i];
                malha.Triangles[i] = t with { I1 = t.I2, I2 = t.I1, Uv = t.Uv?.Flipped(), Cores = t.Cores?.Flipped() };
            }
        }
        return malha;
    }

    /// <summary>Carrega uma saída 3D (<c>.json</c>, <c>.obj</c>, <c>.glb</c> ou <c>.gltf</c>) gerada por um worker externo.</summary>
    public static SceneMesh CarregarSaida3d(
        string arquivoSaida,
        string nome,
        float alturaMetros,
        int maxFaces,
        bool porMaiorLado,
        string eixos,
        float escala)
    {
        if (!File.Exists(arquivoSaida))
            throw new IaException($"O motor 3D customizado terminou sem gravar o arquivo '{arquivoSaida}'.");

        string ext = Path.GetExtension(arquivoSaida).ToLowerInvariant();
        if (ext == ".json")
        {
            SceneMesh rawJson = IaOrquestrador.MalhaDaIa(File.ReadAllText(arquivoSaida), nome, alturaMetros, maxFaces, porMaiorLado);
            return NormalizarMalhaSaida(rawJson, eixos == EixoYBaixo ? EixoYBaixo : eixos, escala);
        }

        SceneMesh carregada;
        if (ext is ".glb" or ".gltf")
        {
            LoadedModel lm = GltfReader.Read(arquivoSaida);
            carregada = MesclarMalhas(lm.Meshes, nome);
        }
        else if (ext == ".obj")
        {
            carregada = IaOrquestrador.LerObj(arquivoSaida, nome);
        }
        else
        {
            throw new IaException($"Formato 3D não suportado: '{ext}'. O worker deve gerar .glb, .gltf, .obj ou .json.");
        }

        NormalizarMalhaSaida(carregada, eixos, escala);
        var faces = carregada.Triangles.Select(t => (t.I0, t.I1, t.I2)).ToList();
        var cores = ExtrairCoresPorVertice(carregada);
        var uvs = carregada.Triangles.All(t => t.Uv != null) ? carregada.Triangles.Select(t => t.Uv!.Value).ToList() : null;
        return IaPosProcesso.LowPoly(carregada.Positions, faces, cores, nome, alturaMetros, maxFaces, porMaiorLado, uvs);
    }

    /// <summary>Envia imagem para endpoint HTTP local e grava a saída binária/JSON no caminho <paramref name="destino"/>.</summary>
    public static async Task<string> ExecutarHttp3dAsync(
        MotorPlugavelIa motor,
        string imagemPath,
        string destinoSemOuComExt,
        string prompt,
        int maxFaces,
        float alturaMetros,
        CancellationToken ct)
    {
        byte[] imgBytes = await File.ReadAllBytesAsync(imagemPath, ct).ConfigureAwait(false);
        string payload = JsonSerializer.Serialize(new
        {
            imagemBase64 = Convert.ToBase64String(imgBytes),
            prompt,
            faces = maxFaces,
            altura = alturaMetros,
            eixos = motor.Eixos,
        });
        using var req = new HttpRequestMessage(HttpMethod.Post, motor.UrlEndpoint)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("model/gltf-binary"));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromMinutes(Math.Clamp(motor.TimeoutMinutos, 1, 120)));
        using HttpResponseMessage resp = await HttpRun.SendAsync(req, cts.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new IaException($"API HTTP '{motor.Nome}' retornou erro HTTP {(int)resp.StatusCode} ({resp.ReasonPhrase}).");

        string ctHeader = resp.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() ?? "";
        byte[] bytes = await resp.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
        string ext = ctHeader.Contains("json", StringComparison.Ordinal) ? ".json"
                   : ctHeader.Contains("obj", StringComparison.Ordinal) || ctHeader.Contains("text/plain", StringComparison.Ordinal) ? ".obj"
                   : ".glb";
        string destino = Path.ChangeExtension(destinoSemOuComExt, ext);
        await File.WriteAllBytesAsync(destino, bytes, cts.Token).ConfigureAwait(false);
        return destino;
    }

    /// <summary>Envia texto para endpoint HTTP local de voz/TTS e grava o WAV em <paramref name="wavDestino"/>.</summary>
    public static async Task ExecutarHttpVozAsync(
        MotorPlugavelIa motor,
        string texto,
        string voz,
        string wavDestino,
        CancellationToken ct)
    {
        string payload = JsonSerializer.Serialize(new { texto, voz, idioma = "pt-br" });
        using var req = new HttpRequestMessage(HttpMethod.Post, motor.UrlEndpoint)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromMinutes(Math.Clamp(motor.TimeoutMinutos, 1, 120)));
        using HttpResponseMessage resp = await HttpRun.SendAsync(req, cts.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new IaException($"API HTTP de voz '{motor.Nome}' retornou erro HTTP {(int)resp.StatusCode} ({resp.ReasonPhrase}).");
        byte[] wav = await resp.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
        await File.WriteAllBytesAsync(wavDestino, wav, cts.Token).ConfigureAwait(false);
    }

    private static SceneMesh MesclarMalhas(IReadOnlyList<SceneMesh> malhas, string nome)
    {
        var dest = new SceneMesh { Name = nome };
        foreach (SceneMesh m in malhas)
        {
            int off = dest.Positions.Count;
            dest.Positions.AddRange(m.Positions);
            foreach (MeshTriangle t in m.Triangles)
                dest.Triangles.Add(t with { I0 = t.I0 + off, I1 = t.I1 + off, I2 = t.I2 + off });
        }
        if (dest.Positions.Count == 0 || dest.Triangles.Count == 0)
            throw new IaException("A malha GLB/glTF devolvida pelo motor 3D está vazia.");
        return dest;
    }

    private static List<(byte, byte, byte)> ExtrairCoresPorVertice(SceneMesh m)
    {
        var acc = new (int R, int G, int B, int N)[m.Positions.Count];
        foreach (MeshTriangle t in m.Triangles)
        {
            foreach (int i in new[] { t.I0, t.I1, t.I2 })
                acc[i] = (acc[i].R + t.R, acc[i].G + t.G, acc[i].B + t.B, acc[i].N + 1);
        }
        var cols = new List<(byte, byte, byte)>(m.Positions.Count);
        foreach (var (r, g, b, n) in acc)
        {
            int d = Math.Max(n, 1);
            cols.Add(((byte)(r / d), (byte)(g / d), (byte)(b / d)));
        }
        return cols;
    }

    private ArquivoRegistro Ler()
    {
        if (!File.Exists(CaminhoArquivo)) return new ArquivoRegistro();
        try
        {
            return JsonSerializer.Deserialize<ArquivoRegistro>(File.ReadAllText(CaminhoArquivo), JsonOpts) ?? new ArquivoRegistro();
        }
        catch (JsonException)
        {
            return new ArquivoRegistro();
        }
    }

    private void Salvar(ArquivoRegistro reg)
    {
        Directory.CreateDirectory(PastaIa);
        string tmp = CaminhoArquivo + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(reg, JsonOpts));
        File.Move(tmp, CaminhoArquivo, overwrite: true);
    }

    private static string? AcharNoPath(string exe)
    {
        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string cand = Path.Combine(dir.Trim(), exe);
                if (File.Exists(cand)) return cand;
                if (OperatingSystem.IsWindows() && !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    string candExe = cand + ".exe";
                    if (File.Exists(candExe)) return candExe;
                }
            }
            catch (ArgumentException) { }
        }
        return null;
    }

    private sealed class ArquivoRegistro
    {
        public int SchemaVersion { get; set; } = 1;
        public List<MotorPlugavelIa> Motores { get; set; } = [];
    }
}
