using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Producao;

public enum EstadoRuntimeIa { Ausente, Instalado, Externo, Invalido }

public sealed record PacoteRuntimeIa(string Id, string Nome, string Categoria, string Licenca, string Repositorio,
    string Revisao, string Url, string Sha256, string Diretorio, string PontoEntrada);

public sealed record EstadoPacoteRuntimeIa(PacoteRuntimeIa Pacote, EstadoRuntimeIa Estado, int Arquivos,
    int ArquivosDivergentes);

/// <summary>
/// Instala runtimes portáteis versionados sem substituir pastas existentes. ZIPs são verificados antes da extração;
/// a remoção apaga somente arquivos gerenciados que ainda conferem com o manifesto local.
/// </summary>
public sealed class IaGerenciadorRuntime
{
    private const string NomeRecurso = "IaRuntimeCatalogo.json";
    private const string NomeManifesto = ".vektor-module.json";
    private const long MaxDownloadBytes = 1024L * 1024 * 1024;
    private const long MaxExtraidoBytes = 768L * 1024 * 1024;
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = true });
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };
    private static readonly Regex IdValido = new("^[a-z0-9][a-z0-9._-]{1,100}$", RegexOptions.CultureInvariant);
    private static readonly Regex ShaValido = new("^[a-fA-F0-9]{64}$", RegexOptions.CultureInvariant);
    private readonly string _root;
    private readonly IReadOnlyList<PacoteRuntimeIa> _pacotes;
    public string PastaIa => _root;

    public IaGerenciadorRuntime(string pastaIa)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaIa);
        _root = Path.GetFullPath(pastaIa);
        _pacotes = LerCatalogo();
    }

    public IReadOnlyList<EstadoPacoteRuntimeIa> Listar() => _pacotes.Select(p =>
    {
        string destino = ResolverDestino(p);
        string entrada = Path.Combine(destino, p.PontoEntrada);
        if (!File.Exists(entrada))
            return new EstadoPacoteRuntimeIa(p, Directory.Exists(destino) ? EstadoRuntimeIa.Invalido : EstadoRuntimeIa.Ausente, 0, 0);
        bool gerenciado = File.Exists(Path.Combine(destino, NomeManifesto));
        return new EstadoPacoteRuntimeIa(p, gerenciado ? EstadoRuntimeIa.Instalado : EstadoRuntimeIa.Externo, 0, 0);
    }).ToArray();

    public async Task<EstadoPacoteRuntimeIa> VerificarAsync(string id, CancellationToken cancelar = default)
    {
        PacoteRuntimeIa pacote = Obter(id);
        string destino = ResolverDestino(pacote);
        string manifesto = Path.Combine(destino, NomeManifesto);
        if (!File.Exists(manifesto))
            return new EstadoPacoteRuntimeIa(pacote, File.Exists(Path.Combine(destino, pacote.PontoEntrada))
                ? EstadoRuntimeIa.Externo : Directory.Exists(destino) ? EstadoRuntimeIa.Invalido : EstadoRuntimeIa.Ausente, 0, 0);

        ManifestoRuntime? dados = await LerManifestoAsync(manifesto, cancelar).ConfigureAwait(false);
        if (dados == null || dados.Id != pacote.Id || dados.Revisao != pacote.Revisao || dados.Arquivos.Count == 0)
            return new EstadoPacoteRuntimeIa(pacote, EstadoRuntimeIa.Invalido, 0, 0);
        int divergentes = 0;
        foreach (ArquivoGerenciado arquivo in dados.Arquivos)
        {
            cancelar.ThrowIfCancellationRequested();
            string caminho = ResolverArquivo(destino, arquivo.Caminho);
            if (ContemLink(destino, caminho) || !File.Exists(caminho) || !ShaValido.IsMatch(arquivo.Sha256) ||
                !string.Equals(await Sha256Async(caminho, cancelar).ConfigureAwait(false), arquivo.Sha256, StringComparison.OrdinalIgnoreCase))
                divergentes++;
        }
        return new EstadoPacoteRuntimeIa(pacote, divergentes == 0 && File.Exists(Path.Combine(destino, pacote.PontoEntrada))
            ? EstadoRuntimeIa.Instalado : EstadoRuntimeIa.Invalido, dados.Arquivos.Count, divergentes);
    }

    public async Task<long?> EstimarTamanhoAsync(string id, CancellationToken cancelar = default)
    {
        PacoteRuntimeIa pacote = Obter(id);
        using HttpRequestMessage request = CriarRequisicao(HttpMethod.Head, pacote.Url);
        using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancelar).ConfigureAwait(false);
        return response.IsSuccessStatusCode ? response.Content.Headers.ContentLength : null;
    }

    public async Task InstalarAsync(string id, IProgress<ProgressoDownloadIa>? progresso = null, CancellationToken cancelar = default)
    {
        PacoteRuntimeIa pacote = Obter(id);
        string destino = ResolverDestino(pacote);
        if (Directory.Exists(destino))
            throw new IOException($"A pasta já existe e será preservada: {Path.GetRelativePath(_root, destino)}. Remova ou mova essa instalação manualmente antes de instalar a versão do catálogo.");

        string downloads = Path.Combine(_root, ".vektor-downloads");
        string temporarios = Path.Combine(_root, ".vektor-staging");
        Directory.CreateDirectory(downloads);
        Directory.CreateDirectory(temporarios);
        string arquivoZip = Path.Combine(downloads, pacote.Id + ".zip");
        if (!File.Exists(arquivoZip))
            await BaixarAsync(pacote, arquivoZip, progresso, cancelar).ConfigureAwait(false);
        string sha = await Sha256Async(arquivoZip, cancelar).ConfigureAwait(false);
        if (!sha.Equals(pacote.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            string invalido = arquivoZip + $".sha256-invalido-{DateTime.UtcNow:yyyyMMddHHmmssfff}";
            File.Move(arquivoZip, invalido);
            throw new InvalidDataException($"O SHA-256 do runtime não confere. O arquivo recebido foi preservado em {Path.GetFileName(invalido)}.");
        }

        string extracao = Path.Combine(temporarios, pacote.Id + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(extracao);
        IReadOnlyList<ArquivoGerenciado> arquivos = ExtrairSeguro(arquivoZip, extracao, cancelar);
        if (!File.Exists(Path.Combine(extracao, pacote.PontoEntrada)))
            throw new InvalidDataException($"O pacote não contém o executável esperado: {pacote.PontoEntrada}.");
        var manifesto = new ManifestoRuntime(pacote.Id, pacote.Revisao, arquivos.ToList());
        await File.WriteAllTextAsync(Path.Combine(extracao, NomeManifesto), JsonSerializer.Serialize(manifesto, Json), cancelar).ConfigureAwait(false);
        string? pai = Path.GetDirectoryName(destino);
        if (!string.IsNullOrEmpty(pai)) Directory.CreateDirectory(pai);
        Directory.Move(extracao, destino);
    }

    public async Task<IReadOnlyList<string>> RemoverAsync(string id, CancellationToken cancelar = default)
    {
        PacoteRuntimeIa pacote = Obter(id);
        string destino = ResolverDestino(pacote);
        string caminhoManifesto = Path.Combine(destino, NomeManifesto);
        if (!File.Exists(caminhoManifesto))
            throw new InvalidOperationException("Este runtime não foi instalado pelo gerenciador; a pasta existente foi preservada.");
        ManifestoRuntime? manifesto = await LerManifestoAsync(caminhoManifesto, cancelar).ConfigureAwait(false);
        if (manifesto == null || manifesto.Id != pacote.Id)
            throw new InvalidDataException("O manifesto local não confere; nenhum arquivo foi removido.");

        var preservados = new List<string>();
        foreach (ArquivoGerenciado arquivo in manifesto.Arquivos)
        {
            cancelar.ThrowIfCancellationRequested();
            string caminho = ResolverArquivo(destino, arquivo.Caminho);
            if (!File.Exists(caminho)) continue;
            if (ContemLink(destino, caminho))
            {
                preservados.Add(arquivo.Caminho);
                continue;
            }
            string atual = await Sha256Async(caminho, cancelar).ConfigureAwait(false);
            if (!atual.Equals(arquivo.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                preservados.Add(arquivo.Caminho);
                continue;
            }
            File.Delete(caminho);
        }

        foreach (string pasta in manifesto.Arquivos.Select(a => Path.GetDirectoryName(ResolverArquivo(destino, a.Caminho)))
            .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(p => p.Length))
        {
            cancelar.ThrowIfCancellationRequested();
            if (Directory.Exists(pasta) && !ContemLink(destino, pasta) && !Directory.EnumerateFileSystemEntries(pasta).Any())
                Directory.Delete(pasta, recursive: false);
        }
        string[] restantes = Directory.Exists(destino) ? Directory.GetFileSystemEntries(destino) : [];
        if (preservados.Count == 0 && restantes.Length == 1 && Path.GetFileName(restantes[0]) == NomeManifesto)
        {
            File.Delete(caminhoManifesto);
            Directory.Delete(destino, recursive: false);
        }
        else if (restantes.Length > 0)
        {
            preservados.AddRange(restantes.Select(p => Path.GetRelativePath(destino, p)));
        }
        if (!Directory.Exists(destino))
        {
            string cache = Path.Combine(_root, ".vektor-downloads", pacote.Id + ".zip");
            if (File.Exists(cache))
            {
                string hashCache = await Sha256Async(cache, cancelar).ConfigureAwait(false);
                if (hashCache.Equals(pacote.Sha256, StringComparison.OrdinalIgnoreCase)) File.Delete(cache);
                else preservados.Add(Path.GetRelativePath(_root, cache));
            }
        }
        return preservados.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static async Task BaixarAsync(PacoteRuntimeIa pacote, string destino, IProgress<ProgressoDownloadIa>? progresso,
        CancellationToken cancelar)
    {
        string parcial = destino + ".part";
        long recebido = File.Exists(parcial) ? new FileInfo(parcial).Length : 0;
        using HttpRequestMessage request = CriarRequisicao(HttpMethod.Get, pacote.Url);
        if (recebido > 0) request.Headers.Range = new RangeHeaderValue(recebido, null);
        using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancelar).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        bool continua = recebido > 0 && response.StatusCode == HttpStatusCode.PartialContent && response.Content.Headers.ContentRange?.From == recebido;
        if (recebido > 0 && response.StatusCode == HttpStatusCode.PartialContent && !continua)
            throw new InvalidDataException("O servidor retomou o ZIP numa faixa diferente; o arquivo parcial foi preservado.");
        long baseBytes = continua ? recebido : 0;
        long? total = response.Content.Headers.ContentRange?.Length ?? response.Content.Headers.ContentLength + baseBytes;
        if (total > MaxDownloadBytes) throw new InvalidDataException("O runtime excedeu o limite de tamanho permitido para esta instalação.");

        await using var saida = new FileStream(parcial, continua ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None,
            1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using Stream entrada = await response.Content.ReadAsStreamAsync(cancelar).ConfigureAwait(false);
        byte[] buffer = new byte[1024 * 1024];
        int lidos;
        long atual = baseBytes;
        while ((lidos = await entrada.ReadAsync(buffer, cancelar).ConfigureAwait(false)) > 0)
        {
            atual += lidos;
            if (atual > MaxDownloadBytes) throw new InvalidDataException("O runtime excedeu o limite de tamanho permitido para esta instalação.");
            await saida.WriteAsync(buffer.AsMemory(0, lidos), cancelar).ConfigureAwait(false);
            progresso?.Report(new ProgressoDownloadIa(pacote.Id, Path.GetFileName(destino), atual, total));
        }
        await saida.FlushAsync(cancelar).ConfigureAwait(false);
        File.Move(parcial, destino, overwrite: true);
    }

    private static List<ArquivoGerenciado> ExtrairSeguro(string zip, string destino, CancellationToken cancelar)
    {
        var resultado = new List<ArquivoGerenciado>();
        using var arquivo = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var pacote = new ZipArchive(arquivo, ZipArchiveMode.Read);
        if (pacote.Entries.Count is 0 or > 2048) throw new InvalidDataException("O ZIP do runtime tem uma quantidade de arquivos fora do limite.");
        long previsto = 0;
        foreach (ZipArchiveEntry entrada in pacote.Entries.Where(e => !e.FullName.EndsWith('/')))
        {
            previsto = checked(previsto + entrada.Length);
            if (previsto > MaxExtraidoBytes) throw new InvalidDataException("O ZIP excede o limite de tamanho descompactado.");
        }
        string raizVolume = Path.GetPathRoot(destino) ?? throw new InvalidDataException("Não consegui identificar o volume de destino.");
        long folga = 64L * 1024 * 1024;
        if (new DriveInfo(raizVolume).AvailableFreeSpace < checked(previsto + folga))
            throw new IOException($"Espaço livre insuficiente para extrair o runtime ({FormatarBytesRuntime(previsto + folga)} necessários).");
        foreach (ZipArchiveEntry entrada in pacote.Entries)
        {
            cancelar.ThrowIfCancellationRequested();
            string relativo = entrada.FullName.Replace('/', Path.DirectorySeparatorChar);
            if (string.IsNullOrWhiteSpace(relativo) || relativo.Contains('\\') || Path.IsPathRooted(relativo) || relativo.Contains(':') ||
                ((entrada.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                throw new InvalidDataException("O ZIP contém um caminho absoluto, link ou nome proibido.");
            string caminho = ResolverArquivo(destino, relativo);
            if (entrada.FullName.EndsWith('/'))
            {
                Directory.CreateDirectory(caminho);
                continue;
            }
            string? pasta = Path.GetDirectoryName(caminho);
            if (!string.IsNullOrEmpty(pasta)) Directory.CreateDirectory(pasta);
            using Stream origem = entrada.Open();
            using var saida = new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            origem.CopyTo(saida);
            resultado.Add(new ArquivoGerenciado(Path.GetRelativePath(destino, caminho), Sha256(caminho)));
        }
        if (resultado.Count == 0) throw new InvalidDataException("O ZIP do runtime não trouxe arquivos.");
        return resultado;
    }

    private static string FormatarBytesRuntime(long bytes) => $"{bytes / (1024d * 1024d):0.##} MiB";

    private string ResolverDestino(PacoteRuntimeIa pacote)
    {
        if (Path.IsPathRooted(pacote.Diretorio)) throw new InvalidDataException("O catálogo contém um destino absoluto.");
        string destino = Path.GetFullPath(Path.Combine(_root, pacote.Diretorio));
        string prefixo = _root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!destino.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Destino de runtime fora da pasta de IA.");
        return destino;
    }

    private static string ResolverArquivo(string raiz, string relativo)
    {
        if (Path.IsPathRooted(relativo)) throw new InvalidDataException("O manifesto/ZIP contém um caminho absoluto.");
        string caminho = Path.GetFullPath(Path.Combine(raiz, relativo));
        string prefixo = raiz.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!caminho.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Caminho fora da pasta do módulo.");
        return caminho;
    }

    private static bool ContemLink(string raiz, string caminho)
    {
        string atual = Path.GetFullPath(raiz);
        string alvo = Path.GetFullPath(caminho);
        string prefixo = atual.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (alvo != atual && !alvo.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase)) return true;
        if ((File.GetAttributes(atual) & FileAttributes.ReparsePoint) != 0) return true;
        string relativo = Path.GetRelativePath(atual, alvo);
        string? pai = Path.GetDirectoryName(relativo);
        if (!string.IsNullOrEmpty(pai))
        {
            string caminhoPai = atual;
            foreach (string parte in pai.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
            {
                caminhoPai = Path.Combine(caminhoPai, parte);
                if (Directory.Exists(caminhoPai) && (File.GetAttributes(caminhoPai) & FileAttributes.ReparsePoint) != 0) return true;
            }
        }
        return File.Exists(alvo) && (File.GetAttributes(alvo) & FileAttributes.ReparsePoint) != 0;
    }

    private static HttpRequestMessage CriarRequisicao(HttpMethod metodo, string endereco)
    {
        if (!Uri.TryCreate(endereco, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps || uri.Host != "github.com")
            throw new InvalidDataException("O catálogo de runtimes permite somente downloads HTTPS do GitHub.");
        var request = new HttpRequestMessage(metodo, uri);
        request.Headers.UserAgent.ParseAdd("VektorEngineLite/1.0");
        return request;
    }

    private PacoteRuntimeIa Obter(string id) => _pacotes.FirstOrDefault(p => p.Id == id)
        ?? throw new KeyNotFoundException($"Runtime de IA não encontrado: {id}");

    private static PacoteRuntimeIa[] LerCatalogo()
    {
        using Stream stream = typeof(IaGerenciadorRuntime).Assembly.GetManifestResourceStream(NomeRecurso)
            ?? throw new InvalidOperationException($"Recurso interno ausente: {NomeRecurso}");
        var catalogo = JsonSerializer.Deserialize<CatalogoRuntime>(stream, Json)
            ?? throw new InvalidDataException("Catálogo de runtimes vazio.");
        if (catalogo.SchemaVersion != 1 || catalogo.Modules.Count == 0) throw new InvalidDataException("Versão/lista inválida no catálogo de runtimes.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var destinos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ModuloRuntime modulo in catalogo.Modules)
        {
            if (!IdValido.IsMatch(modulo.Id) || !ids.Add(modulo.Id) || !ShaValido.IsMatch(modulo.Sha256) ||
                string.IsNullOrWhiteSpace(modulo.Name) || string.IsNullOrWhiteSpace(modulo.License) ||
                string.IsNullOrWhiteSpace(modulo.Repository) || string.IsNullOrWhiteSpace(modulo.Revision) ||
                string.IsNullOrWhiteSpace(modulo.Directory) || string.IsNullOrWhiteSpace(modulo.EntryPoint) ||
                !destinos.Add(modulo.Directory)) throw new InvalidDataException($"Metadados inválidos/duplicados no runtime {modulo.Id}.");
        }
        return catalogo.Modules.Select(m => new PacoteRuntimeIa(m.Id, m.Name, m.Category, m.License, m.Repository,
            m.Revision, m.Url, m.Sha256, m.Directory, m.EntryPoint)).ToArray();
    }

    private static async Task<ManifestoRuntime?> LerManifestoAsync(string caminho, CancellationToken cancelar)
    {
        try
        {
            await using var stream = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read,
                4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return await JsonSerializer.DeserializeAsync<ManifestoRuntime>(stream, Json, cancelar).ConfigureAwait(false);
        }
        catch (JsonException) { return null; }
    }

    private static string Sha256(string caminho)
    {
        using var stream = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.SequentialScan);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static async Task<string> Sha256Async(string caminho, CancellationToken cancelar)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var stream = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] buffer = new byte[1024 * 1024];
        int lidos;
        while ((lidos = await stream.ReadAsync(buffer, cancelar).ConfigureAwait(false)) > 0) sha.AppendData(buffer, 0, lidos);
        return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
    }

    private sealed class CatalogoRuntime { public int SchemaVersion { get; init; } public List<ModuloRuntime> Modules { get; init; } = []; }
    private sealed class ModuloRuntime
    {
        public string Id { get; init; } = ""; public string Name { get; init; } = ""; public string Category { get; init; } = "";
        public string License { get; init; } = ""; public string Repository { get; init; } = ""; public string Revision { get; init; } = "";
        public string Url { get; init; } = ""; public string Sha256 { get; init; } = ""; public string Directory { get; init; } = "";
        public string EntryPoint { get; init; } = "";
    }
    private sealed record ArquivoGerenciado(string Caminho, string Sha256);
    private sealed record ManifestoRuntime(string Id, string Revisao, List<ArquivoGerenciado> Arquivos);
}
