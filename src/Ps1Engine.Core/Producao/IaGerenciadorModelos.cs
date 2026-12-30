using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Producao;

public enum EstadoPacoteIa { Ausente, Parcial, Instalado, Invalido }

public sealed record ArquivoPacoteIa(string Caminho, string Url, string Sha256);

public sealed record PacoteModeloIa(
    string Id,
    string Nome,
    string Categoria,
    string Licenca,
    string Repositorio,
    string Revisao,
    bool RequerAceite,
    IReadOnlyList<ArquivoPacoteIa> Arquivos)
{
    public string Hardware { get; init; } = "";
    public string GrupoModulo { get; init; } = "";
    public long? TamanhoEstimadoBytes { get; init; }
    public bool EhSnapshot { get; init; }
    public string? PastaDestino { get; init; }
    public string? PontoEntrada { get; init; }
    public IReadOnlyList<string> PadroesIncluir { get; init; } = [];
    public IReadOnlyList<string> PadroesExcluir { get; init; } = [];
}

public sealed record EstadoPacoteModeloIa(
    PacoteModeloIa Pacote,
    EstadoPacoteIa Estado,
    int ArquivosPresentes,
    long BytesPresentes);

public sealed record ProgressoDownloadIa(
    string PacoteId,
    string Arquivo,
    long BytesRecebidos,
    long? BytesTotais);

/// <summary>
/// Catálogo e instalação dos pesos opcionais da Produção IA (arquivos individuais e snapshots Hugging Face).
/// Mantém os diretórios atuais em tools/ia/modelos, baixa por HTTPS e preserva arquivos externos ou modificados.
/// </summary>
public sealed class IaGerenciadorModelos
{
    private const string NomeRecursoCatalogo = "IaModelosCatalogo.json";
    private const string NomeManifestoSnapshot = ".vektor-snapshot.json";
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = true });
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };
    private static readonly Regex IdValido = new("^[a-z0-9][a-z0-9._-]{1,79}$", RegexOptions.CultureInvariant);
    private static readonly Regex ShaValido = new("^[a-fA-F0-9]{64}$", RegexOptions.CultureInvariant);
    private readonly string _pastaIa;
    private readonly string _pastaModelos;
    private readonly IReadOnlyList<PacoteModeloIa> _pacotes;

    public string PastaModelos => _pastaModelos;

    public IaGerenciadorModelos(string pastaIa)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaIa);
        _pastaIa = Path.GetFullPath(pastaIa);
        _pastaModelos = Path.GetFullPath(Path.Combine(_pastaIa, "modelos"));
        _pacotes = LerCatalogo();
    }

    public IReadOnlyList<EstadoPacoteModeloIa> Listar()
    {
        return _pacotes.Select(p =>
        {
            if (p.EhSnapshot)
            {
                string dir = ResolverPastaSnapshot(p);
                string man = Path.Combine(dir, NomeManifestoSnapshot);
                if (File.Exists(man))
                {
                    try
                    {
                        ManifestoSnapshot? m = JsonSerializer.Deserialize<ManifestoSnapshot>(File.ReadAllText(man), Json);
                        if (m != null && m.Arquivos.Count > 0)
                        {
                            int ok = 0;
                            long soma = 0;
                            foreach (ArquivoPacoteIa a in m.Arquivos)
                            {
                                string arq = ResolverArquivoEm(dir, a.Caminho);
                                if (!File.Exists(arq)) continue;
                                ok++;
                                soma += new FileInfo(arq).Length;
                            }
                            EstadoPacoteIa est = ok == 0 ? EstadoPacoteIa.Ausente
                                : ok < m.Arquivos.Count ? EstadoPacoteIa.Parcial : EstadoPacoteIa.Instalado;
                            return new EstadoPacoteModeloIa(p, est, ok, soma);
                        }
                    }
                    catch (JsonException) { /* cai na detecção por entrypoint */ }
                }
                if (!string.IsNullOrWhiteSpace(p.PontoEntrada) &&
                    File.Exists(ResolverArquivoEm(dir, p.PontoEntrada)))
                {
                    long bytesDir = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
                    return new EstadoPacoteModeloIa(p, EstadoPacoteIa.Instalado, 1, bytesDir);
                }
                return new EstadoPacoteModeloIa(p, Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any()
                    ? EstadoPacoteIa.Parcial : EstadoPacoteIa.Ausente, 0, 0);
            }

            int presentes = 0;
            long bytes = 0;
            foreach (ArquivoPacoteIa arquivo in p.Arquivos)
            {
                string caminho = ResolverCaminho(arquivo.Caminho);
                if (!File.Exists(caminho)) continue;
                presentes++;
                bytes += new FileInfo(caminho).Length;
            }
            EstadoPacoteIa estado = presentes == 0 ? EstadoPacoteIa.Ausente
                : presentes < p.Arquivos.Count ? EstadoPacoteIa.Parcial : EstadoPacoteIa.Instalado;
            return new EstadoPacoteModeloIa(p, estado, presentes, bytes);
        }).ToArray();
    }

    /// <summary>Confere os SHA-256 de um pacote sem baixar nada.</summary>
    public async Task<EstadoPacoteModeloIa> VerificarAsync(string id, CancellationToken cancelar = default)
    {
        PacoteModeloIa pacote = Obter(id);
        if (pacote.EhSnapshot)
        {
            string dir = ResolverPastaSnapshot(pacote);
            string man = Path.Combine(dir, NomeManifestoSnapshot);
            if (!File.Exists(man))
            {
                bool presente = !string.IsNullOrWhiteSpace(pacote.PontoEntrada) && File.Exists(ResolverArquivoEm(dir, pacote.PontoEntrada));
                return new EstadoPacoteModeloIa(pacote, presente ? EstadoPacoteIa.Instalado : EstadoPacoteIa.Ausente, presente ? 1 : 0, 0);
            }
            ManifestoSnapshot? m = JsonSerializer.Deserialize<ManifestoSnapshot>(await File.ReadAllTextAsync(man, cancelar).ConfigureAwait(false), Json);
            if (m == null || m.Arquivos.Count == 0) return new EstadoPacoteModeloIa(pacote, EstadoPacoteIa.Invalido, 0, 0);
            int presSnap = 0;
            long bytesSnap = 0;
            bool invSnap = false;
            foreach (ArquivoPacoteIa a in m.Arquivos)
            {
                cancelar.ThrowIfCancellationRequested();
                string arq = ResolverArquivoEm(dir, a.Caminho);
                if (!File.Exists(arq)) continue;
                presSnap++;
                bytesSnap += new FileInfo(arq).Length;
                if (!string.IsNullOrEmpty(a.Sha256))
                {
                    string h = await Sha256ArquivoAsync(arq, cancelar).ConfigureAwait(false);
                    if (!h.Equals(a.Sha256, StringComparison.OrdinalIgnoreCase)) invSnap = true;
                }
            }
            EstadoPacoteIa estSnap = invSnap ? EstadoPacoteIa.Invalido
                : presSnap == 0 ? EstadoPacoteIa.Ausente
                : presSnap < m.Arquivos.Count ? EstadoPacoteIa.Parcial : EstadoPacoteIa.Instalado;
            return new EstadoPacoteModeloIa(pacote, estSnap, presSnap, bytesSnap);
        }

        int presentes = 0;
        long bytes = 0;
        bool invalido = false;
        foreach (ArquivoPacoteIa arquivo in pacote.Arquivos)
        {
            cancelar.ThrowIfCancellationRequested();
            string caminho = ResolverCaminho(arquivo.Caminho);
            if (!File.Exists(caminho)) continue;
            presentes++;
            bytes += new FileInfo(caminho).Length;
            string hash = await Sha256ArquivoAsync(caminho, cancelar).ConfigureAwait(false);
            if (!hash.Equals(arquivo.Sha256, StringComparison.OrdinalIgnoreCase)) invalido = true;
        }
        EstadoPacoteIa estado = invalido ? EstadoPacoteIa.Invalido
            : presentes == 0 ? EstadoPacoteIa.Ausente
            : presentes < pacote.Arquivos.Count ? EstadoPacoteIa.Parcial
            : EstadoPacoteIa.Instalado;
        return new EstadoPacoteModeloIa(pacote, estado, presentes, bytes);
    }

    /// <summary>Consulta o tamanho total antes de iniciar o download; para snapshots, consulta a árvore do Hugging Face.</summary>
    public async Task<long?> EstimarTamanhoAsync(string id, CancellationToken cancelar = default)
    {
        PacoteModeloIa pacote = Obter(id);
        if (pacote.EhSnapshot)
        {
            try
            {
                IReadOnlyList<EntradaSnapshotHf> itens = await ListarArvoreSnapshotAsync(pacote, cancelar).ConfigureAwait(false);
                if (itens.Count > 0) return itens.Sum(i => i.Tamanho);
            }
            catch (HttpRequestException)
            {
                return pacote.TamanhoEstimadoBytes;
            }
            return pacote.TamanhoEstimadoBytes;
        }

        long soma = 0;
        foreach (ArquivoPacoteIa arquivo in pacote.Arquivos)
        {
            cancelar.ThrowIfCancellationRequested();
            using var request = CriarRequisicao(HttpMethod.Head, arquivo.Url);
            using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancelar).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return pacote.TamanhoEstimadoBytes;
            if (response.Content.Headers.ContentLength is not { } tamanho) return pacote.TamanhoEstimadoBytes;
            soma = checked(soma + tamanho);
        }
        return soma;
    }

    /// <summary>
    /// Instala os pesos ou snapshot no diretório apropriado. O usuário precisa confirmar o aceite de licença quando o pacote pede.
    /// O token opcional é lido da variável HF_TOKEN ou do arquivo de login padrão do Hugging Face; nunca é gravado aqui.
    /// </summary>
    public async Task InstalarAsync(string id, bool aceiteConfirmado, IProgress<ProgressoDownloadIa>? progresso = null,
        CancellationToken cancelar = default)
    {
        PacoteModeloIa pacote = Obter(id);
        if (pacote.RequerAceite && !aceiteConfirmado)
            throw new InvalidOperationException("Este pacote exige que você aceite a licença no Hugging Face antes de instalar.");

        if (pacote.EhSnapshot)
        {
            await InstalarSnapshotAsync(pacote, progresso, cancelar).ConfigureAwait(false);
            return;
        }

        Directory.CreateDirectory(_pastaModelos);
        foreach (ArquivoPacoteIa arquivo in pacote.Arquivos)
        {
            cancelar.ThrowIfCancellationRequested();
            string destino = ResolverCaminho(arquivo.Caminho);
            if (File.Exists(destino))
            {
                string existente = await Sha256ArquivoAsync(destino, cancelar).ConfigureAwait(false);
                if (existente.Equals(arquivo.Sha256, StringComparison.OrdinalIgnoreCase)) continue;
                throw new IOException($"O arquivo já existe e não corresponde ao catálogo; foi preservado: {arquivo.Caminho}");
            }
            await BaixarArquivoAsync(pacote, arquivo, destino, progresso, cancelar).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Remove apenas pesos/arquivos do pacote que ainda correspondem ao hash publicado no manifesto/catálogo. Arquivos
    /// divergentes ou instalações externas sem manifesto são preservados, assim como projects/*/assets/ia.
    /// </summary>
    public async Task<IReadOnlyList<string>> RemoverAsync(string id, CancellationToken cancelar = default)
    {
        PacoteModeloIa pacote = Obter(id);
        if (pacote.EhSnapshot)
        {
            string dir = ResolverPastaSnapshot(pacote);
            string man = Path.Combine(dir, NomeManifestoSnapshot);
            if (!File.Exists(man))
                throw new InvalidOperationException("Este snapshot não foi instalado pelo gerenciador; os arquivos existentes foram preservados.");
            ManifestoSnapshot? m = JsonSerializer.Deserialize<ManifestoSnapshot>(await File.ReadAllTextAsync(man, cancelar).ConfigureAwait(false), Json);
            if (m == null || m.Id != pacote.Id)
                throw new InvalidDataException("Manifesto do snapshot inválido; nada foi removido.");

            var preservadosSnap = new List<string>();
            foreach (ArquivoPacoteIa a in m.Arquivos)
            {
                cancelar.ThrowIfCancellationRequested();
                string arq = ResolverArquivoEm(dir, a.Caminho);
                if (!File.Exists(arq)) continue;
                if (!string.IsNullOrEmpty(a.Sha256))
                {
                    string h = await Sha256ArquivoAsync(arq, cancelar).ConfigureAwait(false);
                    if (!h.Equals(a.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        preservadosSnap.Add(a.Caminho);
                        continue;
                    }
                }
                File.Delete(arq);
            }
            if (preservadosSnap.Count == 0 && File.Exists(man)) File.Delete(man);
            return preservadosSnap;
        }

        var preservados = new List<string>();
        foreach (ArquivoPacoteIa arquivo in pacote.Arquivos)
        {
            cancelar.ThrowIfCancellationRequested();
            string caminho = ResolverCaminho(arquivo.Caminho);
            if (!File.Exists(caminho)) continue;
            string atual = await Sha256ArquivoAsync(caminho, cancelar).ConfigureAwait(false);
            if (!atual.Equals(arquivo.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                preservados.Add(arquivo.Caminho);
                continue;
            }
            File.Delete(caminho);
        }
        return preservados;
    }

    private async Task InstalarSnapshotAsync(PacoteModeloIa pacote, IProgress<ProgressoDownloadIa>? progresso, CancellationToken cancelar)
    {
        string dir = ResolverPastaSnapshot(pacote);
        string man = Path.Combine(dir, NomeManifestoSnapshot);
        if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any() && !File.Exists(man))
            throw new IOException($"A pasta do snapshot já existe e foi preservada: {dir}");

        IReadOnlyList<EntradaSnapshotHf> entradas = await ListarArvoreSnapshotAsync(pacote, cancelar).ConfigureAwait(false);
        if (entradas.Count == 0)
            throw new InvalidDataException($"Nenhum arquivo encontrado no repositório {pacote.Repositorio} ({pacote.Revisao}).");

        Directory.CreateDirectory(dir);
        var arquivosManifesto = new List<ArquivoPacoteIa>();
        foreach (EntradaSnapshotHf e in entradas)
        {
            cancelar.ThrowIfCancellationRequested();
            string destino = ResolverArquivoEm(dir, e.Caminho);
            string url = $"https://huggingface.co/{pacote.Repositorio}/resolve/{pacote.Revisao}/{e.Caminho}";
            var arq = new ArquivoPacoteIa(e.Caminho, url, e.Sha256 ?? "");
            if (File.Exists(destino))
            {
                string hashAtual = await Sha256ArquivoAsync(destino, cancelar).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(e.Sha256) && !hashAtual.Equals(e.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"Arquivo existente diverge do snapshot e foi preservado: {e.Caminho}");
                arquivosManifesto.Add(new ArquivoPacoteIa(e.Caminho, url, hashAtual));
                continue;
            }
            await BaixarArquivoAsync(pacote, arq, destino, progresso, cancelar).ConfigureAwait(false);
            string hashFinal = await Sha256ArquivoAsync(destino, cancelar).ConfigureAwait(false);
            arquivosManifesto.Add(new ArquivoPacoteIa(e.Caminho, url, hashFinal));
        }
        var manifesto = new ManifestoSnapshot(pacote.Id, pacote.Revisao, arquivosManifesto);
        await File.WriteAllTextAsync(man, JsonSerializer.Serialize(manifesto, Json), cancelar).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<EntradaSnapshotHf>> ListarArvoreSnapshotAsync(PacoteModeloIa pacote, CancellationToken cancelar)
    {
        string apiUrl = $"https://huggingface.co/api/models/{pacote.Repositorio}/tree/{pacote.Revisao}?recursive=true";
        using var req = CriarRequisicao(HttpMethod.Get, apiUrl);
        using HttpResponseMessage resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancelar).ConfigureAwait(false);
        if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new HttpRequestException($"Hugging Face negou acesso a {pacote.Repositorio}: aceite a licença na página do modelo e configure HF_TOKEN.");
        resp.EnsureSuccessStatusCode();
        await using Stream s = await resp.Content.ReadAsStreamAsync(cancelar).ConfigureAwait(false);
        List<HfTreeItemJson>? itens = await JsonSerializer.DeserializeAsync<List<HfTreeItemJson>>(s, Json, cancelar).ConfigureAwait(false);
        if (itens == null) return [];

        var resultado = new List<EntradaSnapshotHf>();
        foreach (HfTreeItemJson item in itens)
        {
            if (!string.Equals(item.Type, "file", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(item.Path)) continue;
            if (pacote.PadroesIncluir.Count > 0 && !pacote.PadroesIncluir.Any(p => CasaPadrao(item.Path, p))) continue;
            if (pacote.PadroesExcluir.Any(p => CasaPadrao(item.Path, p))) continue;
            resultado.Add(new EntradaSnapshotHf(item.Path, item.Size, item.Lfs?.Oid));
        }
        return resultado;
    }

    private static bool CasaPadrao(string caminho, string padrao)
    {
        string regex = "^" + Regex.Escape(padrao.Replace('\\', '/')).Replace("\\*", ".*", StringComparison.Ordinal) + "$";
        return Regex.IsMatch(caminho.Replace('\\', '/'), regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static async Task BaixarArquivoAsync(PacoteModeloIa pacote, ArquivoPacoteIa arquivo, string destino,
        IProgress<ProgressoDownloadIa>? progresso, CancellationToken cancelar)
    {
        string? pasta = Path.GetDirectoryName(destino);
        if (!string.IsNullOrEmpty(pasta)) Directory.CreateDirectory(pasta);
        string parcial = destino + ".lite.part";
        long jaBaixado = File.Exists(parcial) ? new FileInfo(parcial).Length : 0;
        using var request = CriarRequisicao(HttpMethod.Get, arquivo.Url);
        if (jaBaixado > 0) request.Headers.Range = new RangeHeaderValue(jaBaixado, null);
        using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancelar).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new HttpRequestException($"Hugging Face negou {arquivo.Caminho}: entre na conta, aceite a licença se solicitada e configure HF_TOKEN.");
        response.EnsureSuccessStatusCode();

        bool continua = jaBaixado > 0 && response.StatusCode == HttpStatusCode.PartialContent;
        long baseBytes = continua ? jaBaixado : 0;
        long? total = response.Content.Headers.ContentRange?.Length;
        if (total == null && response.Content.Headers.ContentLength is { } contentLength)
            total = checked(baseBytes + contentLength);

        await using (var saida = new FileStream(parcial, continua ? FileMode.Append : FileMode.Create, FileAccess.Write,
            FileShare.None, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
        await using (Stream entrada = await response.Content.ReadAsStreamAsync(cancelar).ConfigureAwait(false))
        {
            byte[] buffer = new byte[1024 * 1024];
            long recebidos = baseBytes;
            int lidos;
            while ((lidos = await entrada.ReadAsync(buffer, cancelar).ConfigureAwait(false)) > 0)
            {
                await saida.WriteAsync(buffer.AsMemory(0, lidos), cancelar).ConfigureAwait(false);
                recebidos += lidos;
                progresso?.Report(new ProgressoDownloadIa(pacote.Id, arquivo.Caminho, recebidos, total));
            }
            await saida.FlushAsync(cancelar).ConfigureAwait(false);
        }

        if (!string.IsNullOrEmpty(arquivo.Sha256))
        {
            string hash = await Sha256ArquivoAsync(parcial, cancelar).ConfigureAwait(false);
            if (!hash.Equals(arquivo.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                string falho = parcial + $".sha256-invalido-{DateTime.UtcNow:yyyyMMddHHmmssfff}";
                File.Move(parcial, falho);
                throw new InvalidDataException($"O SHA-256 recebido não confere para {arquivo.Caminho}; download preservado em {Path.GetFileName(falho)}.");
            }
        }
        File.Move(parcial, destino);
    }

    private static HttpRequestMessage CriarRequisicao(HttpMethod metodo, string endereco)
    {
        if (!Uri.TryCreate(endereco, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps ||
            uri.Host is not ("huggingface.co" or "github.com"))
            throw new InvalidDataException("O catálogo só pode baixar de HTTPS em huggingface.co ou github.com.");
        var request = new HttpRequestMessage(metodo, uri);
        if (uri.Host.Equals("huggingface.co", StringComparison.OrdinalIgnoreCase) && LerTokenHuggingFace() is { Length: > 0 } token)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.UserAgent.ParseAdd("VektorEngineLite/1.0");
        return request;
    }

    private static string? LerTokenHuggingFace()
    {
        string? token = Environment.GetEnvironmentVariable("HF_TOKEN");
        if (!string.IsNullOrWhiteSpace(token)) return token.Trim();
        string? home = Environment.GetEnvironmentVariable("HF_HOME");
        string[] candidatos =
        [
            string.IsNullOrWhiteSpace(home) ? "" : Path.Combine(home, "token"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "huggingface", "token"),
        ];
        foreach (string caminho in candidatos)
        {
            if (!File.Exists(caminho)) continue;
            string salvo = File.ReadAllText(caminho).Trim();
            if (salvo.Length > 0) return salvo;
        }
        return null;
    }

    private string ResolverCaminho(string relativo) => ResolverArquivoEm(_pastaModelos, relativo);

    private string ResolverPastaSnapshot(PacoteModeloIa pacote)
    {
        if (string.IsNullOrWhiteSpace(pacote.PastaDestino)) return ResolverCaminho(pacote.Id);
        return ResolverArquivoEm(_pastaIa, pacote.PastaDestino);
    }

    private static string ResolverArquivoEm(string raiz, string relativo)
    {
        if (Path.IsPathRooted(relativo)) throw new InvalidDataException("O catálogo contém caminho absoluto.");
        string caminho = Path.GetFullPath(Path.Combine(raiz, relativo.Replace('/', Path.DirectorySeparatorChar)));
        string prefixo = raiz.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!caminho.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("O catálogo tenta gravar fora do diretório permitido.");
        return caminho;
    }

    private PacoteModeloIa Obter(string id) => _pacotes.FirstOrDefault(p => p.Id.Equals(id, StringComparison.Ordinal))
        ?? throw new KeyNotFoundException($"Pacote de IA não encontrado no catálogo: {id}");

    private static async Task<string> Sha256ArquivoAsync(string caminho, CancellationToken cancelar)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var stream = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read,
            1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] buffer = new byte[1024 * 1024];
        int lidos;
        while ((lidos = await stream.ReadAsync(buffer, cancelar).ConfigureAwait(false)) > 0)
            sha.AppendData(buffer, 0, lidos);
        return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
    }

    private static PacoteModeloIa[] LerCatalogo()
    {
        using Stream stream = typeof(IaGerenciadorModelos).Assembly.GetManifestResourceStream(NomeRecursoCatalogo)
            ?? throw new InvalidOperationException($"Recurso interno ausente: {NomeRecursoCatalogo}");
        var catalogo = JsonSerializer.Deserialize<CatalogoJson>(stream, Json)
            ?? throw new InvalidDataException("Catálogo de módulos de IA vazio.");
        if (catalogo.SchemaVersion != 1 || catalogo.Modules.Count == 0)
            throw new InvalidDataException("Versão ou lista de módulos inválida no catálogo de IA.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (ModuloJson modulo in catalogo.Modules)
        {
            if (!IdValido.IsMatch(modulo.Id) || !ids.Add(modulo.Id) || (!modulo.IsSnapshot && modulo.Files.Count == 0))
                throw new InvalidDataException($"Identificador duplicado/inválido ou módulo sem arquivos: {modulo.Id}");
            foreach (ArquivoJson arquivo in modulo.Files)
            {
                if (!ShaValido.IsMatch(arquivo.Sha256) || string.IsNullOrWhiteSpace(arquivo.Path) || string.IsNullOrWhiteSpace(arquivo.Url))
                    throw new InvalidDataException($"Arquivo/hash inválido no pacote {modulo.Id}: {arquivo.Path}");
            }
        }
        return catalogo.Modules.Select(m => new PacoteModeloIa(m.Id, m.Name, m.Category, m.License, m.Repository,
            m.Revision, m.RequiresAcceptance, m.Files.Select(f => new ArquivoPacoteIa(f.Path, f.Url, f.Sha256)).ToArray())
        {
            Hardware = m.Hardware,
            GrupoModulo = m.ModuleGroup,
            TamanhoEstimadoBytes = m.EstimatedBytes,
            EhSnapshot = m.IsSnapshot,
            PastaDestino = m.TargetDir,
            PontoEntrada = m.EntryPoint,
            PadroesIncluir = m.IncludePatterns,
            PadroesExcluir = m.ExcludePatterns,
        }).ToArray();
    }

    private sealed class CatalogoJson
    {
        public int SchemaVersion { get; init; }
        public List<ModuloJson> Modules { get; init; } = [];
    }

    private sealed class ModuloJson
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public string Category { get; init; } = "";
        public string ModuleGroup { get; init; } = "";
        public string Hardware { get; init; } = "";
        public long? EstimatedBytes { get; init; }
        public string License { get; init; } = "";
        public string Repository { get; init; } = "";
        public string Revision { get; init; } = "";
        public bool RequiresAcceptance { get; init; }
        public bool IsSnapshot { get; init; }
        public string? TargetDir { get; init; }
        public string? EntryPoint { get; init; }
        public List<string> IncludePatterns { get; init; } = [];
        public List<string> ExcludePatterns { get; init; } = [];
        public List<ArquivoJson> Files { get; init; } = [];
    }

    private sealed class ArquivoJson
    {
        public string Path { get; init; } = "";
        public string Url { get; init; } = "";
        public string Sha256 { get; init; } = "";
    }

    private sealed class HfTreeItemJson
    {
        public string Type { get; init; } = "";
        public string Path { get; init; } = "";
        public long Size { get; init; }
        public HfLfsJson? Lfs { get; init; }
    }

    private sealed class HfLfsJson
    {
        public string? Oid { get; init; }
    }

    private sealed record EntradaSnapshotHf(string Caminho, long Tamanho, string? Sha256);
    private sealed record ManifestoSnapshot(string Id, string Revisao, List<ArquivoPacoteIa> Arquivos);
}
