using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Producao;

public sealed record ArquivoRemotoHf(
    string Caminho,
    long TamanhoBytes,
    string? Sha256,
    string UrlDownload);

public sealed record ModeloUsuarioIa(
    string Id,
    string Nome,
    string Finalidade,
    string Repositorio,
    string ArquivoRelativo,
    string Url,
    long TamanhoBytes,
    string Sha256,
    DateTime InstaladoEmUtc);

public sealed record EstadoModeloUsuarioIa(
    ModeloUsuarioIa Modelo,
    bool Presente);

/// <summary>
/// Gerencia modelos opcionais escolhidos livremente pelo usuário (repositórios Hugging Face ou URLs HTTPS diretas) em
/// <c>&lt;iaRoot&gt;/modelos/custom/</c>, sem alterar projetos e permitindo trocar o modelo ativo por finalidade.
/// </summary>
public sealed class IaModelosUsuario
{
    public const string FinalidadeTexto = "texto";
    public const string FinalidadeCodigo = "codigo";
    public const string FinalidadeImagem = "imagem";
    public const string NomeArquivoRegistro = "modelos-usuario.json";
    private const int BufferDownload = 1024 * 1024;
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = true });
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    private readonly string _pastaIa;
    private readonly string _pastaModelos;
    private readonly string _pastaCustom;
    private readonly string _caminhoRegistro;

    public string PastaIa => _pastaIa;
    public string PastaCustom => _pastaCustom;

    public IaModelosUsuario(string pastaIa)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaIa);
        _pastaIa = Path.GetFullPath(pastaIa);
        _pastaModelos = Path.Combine(_pastaIa, "modelos");
        _pastaCustom = Path.Combine(_pastaModelos, "custom");
        _caminhoRegistro = Path.Combine(_pastaIa, NomeArquivoRegistro);
    }

    public static bool FinalidadeValida(string? f) =>
        f is FinalidadeTexto or FinalidadeCodigo or FinalidadeImagem;

    public IReadOnlyList<EstadoModeloUsuarioIa> Listar()
    {
        RegistroUsuario? reg = LerRegistro();
        if (reg == null || reg.Modelos.Count == 0) return [];
        return reg.Modelos.Select(m =>
        {
            string full = ResolverSeguro(_pastaModelos, m.ArquivoRelativo);
            return new EstadoModeloUsuarioIa(m, File.Exists(full));
        }).ToArray();
    }

    /// <summary>Lista arquivos relativos em <c>modelos/</c> disponíveis para seleção numa finalidade.</summary>
    public IReadOnlyList<string> ListarModelosDisponiveisPorFinalidade(string finalidade)
    {
        if (!FinalidadeValida(finalidade)) return [];
        var resultados = new List<string>();
        void AddIfExists(string rel)
        {
            string full = ResolverSeguro(_pastaModelos, rel);
            if (File.Exists(full) && !resultados.Contains(rel, StringComparer.OrdinalIgnoreCase))
                resultados.Add(rel);
        }

        switch (finalidade)
        {
            case FinalidadeTexto:
                AddIfExists(IaFerramentas.ModeloTexto);
                break;
            case FinalidadeCodigo:
                AddIfExists(Ps2ScriptIa.Modelo);
                AddIfExists(Ps2ScriptIa.Modelo30);
                AddIfExists(Ps2ScriptIa.ModeloLeve3B);
                break;
            case FinalidadeImagem:
                AddIfExists(IaFerramentas.ModeloImagemLeve);
                AddIfExists(IaFerramentas.ModeloImagemOficial);
                AddIfExists(IaFerramentas.ModeloImagem);
                break;
        }

        foreach (EstadoModeloUsuarioIa u in Listar())
        {
            if (u.Presente && string.Equals(u.Modelo.Finalidade, finalidade, StringComparison.OrdinalIgnoreCase))
                AddIfExists(u.Modelo.ArquivoRelativo);
        }

        if (Directory.Exists(_pastaCustom))
        {
            string subPrefix = "custom/";
            foreach (string file in Directory.EnumerateFiles(_pastaCustom, "*", SearchOption.TopDirectoryOnly).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                string ext = Path.GetExtension(file);
                bool aceito = finalidade == FinalidadeImagem
                    ? ext.Equals(".gguf", StringComparison.OrdinalIgnoreCase) || ext.Equals(".safetensors", StringComparison.OrdinalIgnoreCase)
                    : ext.Equals(".gguf", StringComparison.OrdinalIgnoreCase);
                if (!aceito) continue;
                string rel = subPrefix + Path.GetFileName(file);
                if (!resultados.Contains(rel, StringComparer.OrdinalIgnoreCase))
                    resultados.Add(rel);
            }
        }
        return resultados;
    }

    /// <summary>Consulta arquivos .gguf / .safetensors publicados em um repositório Hugging Face.</summary>
    public static async Task<IReadOnlyList<ArquivoRemotoHf>> ListarArquivosHuggingFaceAsync(
        string repositorio, string revisao = "main", CancellationToken cancelar = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositorio);
        string repoLimpo = NormalizarRepoHf(repositorio);
        string revLimpa = string.IsNullOrWhiteSpace(revisao) ? "main" : revisao.Trim();
        string apiUrl = $"https://huggingface.co/api/models/{repoLimpo}/tree/{Uri.EscapeDataString(revLimpa)}?recursive=true";

        using HttpRequestMessage req = CriarRequisicaoHf(HttpMethod.Get, apiUrl);
        using HttpResponseMessage resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancelar).ConfigureAwait(false);
        if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidOperationException("Repositório restrito: faça login no Hugging Face (hf auth login) ou defina HF_TOKEN.");
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Falha ao consultar repositório Hugging Face '{repoLimpo}': HTTP {(int)resp.StatusCode}");

        await using Stream stream = await resp.Content.ReadAsStreamAsync(cancelar).ConfigureAwait(false);
        List<HfTreeItem>? itens = await JsonSerializer.DeserializeAsync<List<HfTreeItem>>(stream, Json, cancelar).ConfigureAwait(false);
        if (itens == null) return [];

        var lista = new List<ArquivoRemotoHf>();
        foreach (HfTreeItem item in itens)
        {
            if (!string.Equals(item.Type, "file", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(item.Path))
                continue;
            string ext = Path.GetExtension(item.Path);
            if (!ext.Equals(".gguf", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".safetensors", StringComparison.OrdinalIgnoreCase))
                continue;
            string url = $"https://huggingface.co/{repoLimpo}/resolve/{Uri.EscapeDataString(revLimpa)}/{item.Path.Replace('\\', '/')}";
            lista.Add(new ArquivoRemotoHf(item.Path, item.Size, item.Lfs?.Oid, url));
        }
        return lista.OrderBy(a => a.TamanhoBytes).ThenBy(a => a.Caminho, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public ModeloUsuarioIa RegistrarLocal(string nome, string finalidade, string arquivoRelativo, string? repositorio = null, string? url = null)
    {
        if (!FinalidadeValida(finalidade))
            throw new ArgumentException($"Finalidade inválida: '{finalidade}'.", nameof(finalidade));
        string relNorm = arquivoRelativo.Replace('\\', '/').TrimStart('/');
        string full = ResolverSeguro(_pastaModelos, relNorm);
        if (!File.Exists(full))
            throw new FileNotFoundException($"Arquivo de modelo não encontrado: {full}", full);

        string sha = Sha256Arquivo(full);
        long tamanho = new FileInfo(full).Length;
        string display = string.IsNullOrWhiteSpace(nome) ? Path.GetFileNameWithoutExtension(full) : nome.Trim();
        var modelo = new ModeloUsuarioIa(
            "custom." + Guid.NewGuid().ToString("N")[..10],
            display,
            finalidade,
            string.IsNullOrWhiteSpace(repositorio) ? "local" : repositorio.Trim(),
            relNorm,
            url?.Trim() ?? "",
            tamanho,
            sha,
            DateTime.UtcNow);
        AdicionarAoRegistro(modelo);
        return modelo;
    }

    public async Task<ModeloUsuarioIa> BaixarERegistrarAsync(
        string nome,
        string finalidade,
        string url,
        string nomeArquivoDestino,
        string? repositorio = null,
        string? sha256Esperado = null,
        IProgress<ProgressoDownloadIa>? progresso = null,
        CancellationToken cancelar = default)
    {
        if (!FinalidadeValida(finalidade))
            throw new ArgumentException($"Finalidade inválida: '{finalidade}'.", nameof(finalidade));
        Uri uri = ValidarUrlSegura(url);
        string arquivoLimpo = SanitizarNomeArquivo(nomeArquivoDestino);
        string relNorm = "custom/" + arquivoLimpo;
        string destino = ResolverSeguro(_pastaModelos, relNorm);

        Directory.CreateDirectory(_pastaCustom);
        string parcial = destino + ".part";
        long offset = File.Exists(parcial) ? new FileInfo(parcial).Length : 0;

        using HttpRequestMessage req = CriarRequisicaoHf(HttpMethod.Get, uri.ToString());
        if (offset > 0) req.Headers.Range = new RangeHeaderValue(offset, null);
        using HttpResponseMessage resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancelar).ConfigureAwait(false);
        if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidOperationException("Acesso negado ao modelo. Confira se aceitou a licença e configure HF_TOKEN.");
        if (resp.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            File.Delete(parcial);
            offset = 0;
        }
        else if (!resp.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Falha ao baixar {uri}: HTTP {(int)resp.StatusCode}");
        }

        if (offset > 0 && resp.StatusCode == HttpStatusCode.PartialContent)
        {
            await using Stream origem = await resp.Content.ReadAsStreamAsync(cancelar).ConfigureAwait(false);
            await using var saida = new FileStream(parcial, FileMode.Append, FileAccess.Write, FileShare.None, BufferDownload, FileOptions.Asynchronous);
            await CopiarComProgressoAsync(origem, saida, offset, resp.Content.Headers.ContentLength + offset, arquivoLimpo, progresso, cancelar).ConfigureAwait(false);
        }
        else
        {
            long? total = resp.Content.Headers.ContentLength;
            await using Stream origem = await resp.Content.ReadAsStreamAsync(cancelar).ConfigureAwait(false);
            await using var saida = new FileStream(parcial, FileMode.Create, FileAccess.Write, FileShare.None, BufferDownload, FileOptions.Asynchronous);
            await CopiarComProgressoAsync(origem, saida, 0, total, arquivoLimpo, progresso, cancelar).ConfigureAwait(false);
        }

        string shaReal = await Sha256ArquivoAsync(parcial, cancelar).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(sha256Esperado) && !shaReal.Equals(sha256Esperado.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(parcial);
            throw new InvalidDataException($"SHA-256 divergente para '{arquivoLimpo}' (esperado {sha256Esperado}, obtido {shaReal}).");
        }

        File.Move(parcial, destino, overwrite: true);
        long bytesFinais = new FileInfo(destino).Length;
        string display = string.IsNullOrWhiteSpace(nome) ? Path.GetFileNameWithoutExtension(arquivoLimpo) : nome.Trim();
        var registro = new ModeloUsuarioIa(
            "custom." + Guid.NewGuid().ToString("N")[..10],
            display,
            finalidade,
            string.IsNullOrWhiteSpace(repositorio) ? uri.Host : repositorio.Trim(),
            relNorm,
            uri.ToString(),
            bytesFinais,
            shaReal,
            DateTime.UtcNow);
        AdicionarAoRegistro(registro);
        return registro;
    }

    public async Task<bool> RemoverAsync(string id, CancellationToken cancelar = default)
    {
        RegistroUsuario reg = LerRegistro() ?? new RegistroUsuario(1, []);
        ModeloUsuarioIa? alvo = reg.Modelos.FirstOrDefault(m => m.Id.Equals(id, StringComparison.Ordinal));
        if (alvo == null) return false;

        string full = ResolverSeguro(_pastaModelos, alvo.ArquivoRelativo);
        bool arquivoRemovido = true;
        if (File.Exists(full))
        {
            string atual = await Sha256ArquivoAsync(full, cancelar).ConfigureAwait(false);
            if (atual.Equals(alvo.Sha256, StringComparison.OrdinalIgnoreCase))
                File.Delete(full);
            else
                arquivoRemovido = false; // modificado manualmente: preserva o arquivo
        }
        reg.Modelos.RemoveAll(m => m.Id.Equals(id, StringComparison.Ordinal));
        GravarRegistro(reg);
        return arquivoRemovido;
    }

    public static Uri ValidarUrlSegura(string url)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Somente URLs HTTPS válidas são aceitas para baixar modelos.");
        }
        if (uri.IsLoopback)
            throw new InvalidOperationException("URLs locais (loopback) não são permitidas.");
        return uri;
    }

    private static string NormalizarRepoHf(string raw)
    {
        string txt = raw.Trim();
        if (txt.StartsWith("https://huggingface.co/", StringComparison.OrdinalIgnoreCase))
            txt = txt["https://huggingface.co/".Length..];
        txt = txt.Trim('/');
        string[] partes = txt.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length < 2)
            throw new ArgumentException("Informe o repositório Hugging Face no formato 'usuario/repositorio'.", nameof(raw));
        return $"{partes[0]}/{partes[1]}";
    }

    private static string SanitizarNomeArquivo(string raw)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(raw);
        if (raw.Contains("..", StringComparison.Ordinal) || raw.Contains('/') || raw.Contains('\\'))
            throw new InvalidDataException($"Nome de arquivo inválido: '{raw}'.");
        string nome = Path.GetFileName(raw.Trim());
        string ext = Path.GetExtension(nome);
        if (!ext.Equals(".gguf", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".safetensors", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Apenas modelos .gguf ou .safetensors são suportados como modelos customizados.");
        if (nome.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidDataException($"Nome de arquivo contém caracteres inválidos: '{nome}'.");
        return nome;
    }

    private static async Task CopiarComProgressoAsync(
        Stream origem, FileStream destino, long inicial, long? total, string arquivo,
        IProgress<ProgressoDownloadIa>? progresso, CancellationToken ct)
    {
        byte[] buffer = new byte[BufferDownload];
        long atual = inicial;
        int lidos;
        while ((lidos = await origem.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            await destino.WriteAsync(buffer.AsMemory(0, lidos), ct).ConfigureAwait(false);
            atual += lidos;
            progresso?.Report(new ProgressoDownloadIa("custom", arquivo, atual, total));
        }
    }

    private static HttpRequestMessage CriarRequisicaoHf(HttpMethod metodo, string url)
    {
        var req = new HttpRequestMessage(metodo, url);
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("VektorEngineLite", "1.0"));
        if (LerTokenHf() is { Length: > 0 } token)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return req;
    }

    private static string? LerTokenHf()
    {
        string? env = Environment.GetEnvironmentVariable("HF_TOKEN") ?? Environment.GetEnvironmentVariable("HUGGING_FACE_HUB_TOKEN");
        if (!string.IsNullOrWhiteSpace(env)) return env.Trim();
        string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "huggingface", "token");
        return File.Exists(cache) ? File.ReadAllText(cache).Trim() : null;
    }

    private void AdicionarAoRegistro(ModeloUsuarioIa item)
    {
        RegistroUsuario reg = LerRegistro() ?? new RegistroUsuario(1, []);
        reg.Modelos.RemoveAll(m => string.Equals(m.ArquivoRelativo, item.ArquivoRelativo, StringComparison.OrdinalIgnoreCase));
        reg.Modelos.Add(item);
        GravarRegistro(reg);
    }

    private RegistroUsuario? LerRegistro()
    {
        if (!File.Exists(_caminhoRegistro)) return null;
        try
        {
            return JsonSerializer.Deserialize<RegistroUsuario>(File.ReadAllText(_caminhoRegistro), Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void GravarRegistro(RegistroUsuario reg)
    {
        Directory.CreateDirectory(_pastaIa);
        string tmp = _caminhoRegistro + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(reg, Json));
            File.Move(tmp, _caminhoRegistro, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private static string ResolverSeguro(string baseDir, string rel)
    {
        string baseFull = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(Path.Combine(baseFull, rel.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Caminho fora da pasta de modelos: '{rel}'.");
        return full;
    }

    private static string Sha256Arquivo(string caminho)
    {
        using var stream = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, BufferDownload, FileOptions.SequentialScan);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static async Task<string> Sha256ArquivoAsync(string caminho, CancellationToken cancelar)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var stream = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, BufferDownload,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] buffer = new byte[BufferDownload];
        int lidos;
        while ((lidos = await stream.ReadAsync(buffer, cancelar).ConfigureAwait(false)) > 0)
            sha.AppendData(buffer, 0, lidos);
        return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
    }

    private sealed record RegistroUsuario(int SchemaVersion, List<ModeloUsuarioIa> Modelos);
    private sealed class HfTreeItem
    {
        public string Type { get; init; } = "";
        public string Path { get; init; } = "";
        public long Size { get; init; }
        public HfLfs? Lfs { get; init; }
    }
    private sealed class HfLfs { public string? Oid { get; init; } }
}
