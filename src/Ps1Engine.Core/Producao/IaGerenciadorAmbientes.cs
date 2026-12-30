using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Producao;

public enum EstadoAmbienteIa { Ausente, Instalado, Externo, Invalido }

public sealed record PacoteAmbienteIa(
    string Id,
    string Nome,
    string Tipo,
    string Categoria,
    string Licenca,
    string Hardware,
    long? TamanhoEstimadoBytes,
    string Repositorio,
    string Revisao,
    string? Url,
    string? Sha256,
    string? ArchiveRootPrefix,
    string? PythonTag,
    string Diretorio,
    string PontoEntrada,
    IReadOnlyList<string> PipPackages);

public sealed record EstadoPacoteAmbienteIa(
    PacoteAmbienteIa Pacote,
    EstadoAmbienteIa Estado,
    int Arquivos,
    int ArquivosDivergentes);

/// <summary>
/// Gerencia pacotes de workers Python, repositórios de código (TripoSR, ACE-Step, SF3D, Hunyuan) e ambientes virtuais
/// Python isolados. Instalações já existentes sem manifesto são tratadas como externas e preservadas.
/// </summary>
public sealed class IaGerenciadorAmbientes
{
    private const string NomeRecurso = "IaAmbientesCatalogo.json";
    private const string NomeManifesto = ".vektor-module.json";
    private const long MaxDownloadBytes = 256L * 1024 * 1024;
    private const long MaxExtraidoBytes = 512L * 1024 * 1024;
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = true });
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };
    private static readonly Regex IdValido = new("^[a-z0-9][a-z0-9._-]{1,100}$", RegexOptions.CultureInvariant);
    private static readonly Regex ShaValido = new("^[a-fA-F0-9]{64}$", RegexOptions.CultureInvariant);

    private readonly string _pastaIa;
    private readonly string _pastaWorkersDestino;
    private readonly string? _pastaWorkersOrigem;
    private readonly IReadOnlyList<PacoteAmbienteIa> _pacotes;

    public string PastaIa => _pastaIa;
    public string PastaWorkers => _pastaWorkersDestino;

    public IaGerenciadorAmbientes(string pastaIa, string? pastaWorkersDestino = null, string? pastaWorkersOrigem = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaIa);
        _pastaIa = Path.GetFullPath(pastaIa);
        _pastaWorkersDestino = !string.IsNullOrWhiteSpace(pastaWorkersDestino)
            ? Path.GetFullPath(pastaWorkersDestino)
            : Path.GetFullPath(Path.Combine(_pastaIa, "..", "ia_workers"));
        _pastaWorkersOrigem = !string.IsNullOrWhiteSpace(pastaWorkersOrigem)
            ? Path.GetFullPath(pastaWorkersOrigem)
            : DescobrirOrigemWorkers();
        _pacotes = LerCatalogo();
    }

    private static string? DescobrirOrigemWorkers()
    {
        string aoLado = Path.Combine(AppContext.BaseDirectory, "tools", "ia_workers");
        if (File.Exists(Path.Combine(aoLado, "workers-manifesto.json"))) return aoLado;
        return null;
    }

    public IReadOnlyList<EstadoPacoteAmbienteIa> Listar() => _pacotes.Select(p =>
    {
        string destino = ResolverDestino(p);
        string entrada = Path.Combine(destino, p.PontoEntrada.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(entrada))
            return new EstadoPacoteAmbienteIa(p, Directory.Exists(destino) && Directory.EnumerateFileSystemEntries(destino).Any()
                ? EstadoAmbienteIa.Invalido : EstadoAmbienteIa.Ausente, 0, 0);
        bool gerenciado = File.Exists(Path.Combine(destino, NomeManifesto));
        return new EstadoPacoteAmbienteIa(p, gerenciado ? EstadoAmbienteIa.Instalado : EstadoAmbienteIa.Externo, 0, 0);
    }).ToArray();

    public async Task<EstadoPacoteAmbienteIa> VerificarAsync(string id, CancellationToken cancelar = default)
    {
        PacoteAmbienteIa pacote = Obter(id);
        string destino = ResolverDestino(pacote);
        string entrada = Path.Combine(destino, pacote.PontoEntrada.Replace('/', Path.DirectorySeparatorChar));
        string manifestoPath = Path.Combine(destino, NomeManifesto);
        if (!File.Exists(manifestoPath))
        {
            EstadoAmbienteIa st = File.Exists(entrada) ? EstadoAmbienteIa.Externo
                : Directory.Exists(destino) && Directory.EnumerateFileSystemEntries(destino).Any() ? EstadoAmbienteIa.Invalido
                : EstadoAmbienteIa.Ausente;
            return new EstadoPacoteAmbienteIa(pacote, st, 0, 0);
        }

        ManifestoAmbiente? m = await LerManifestoAsync(manifestoPath, cancelar).ConfigureAwait(false);
        if (m == null || m.Id != pacote.Id || m.Revisao != pacote.Revisao)
            return new EstadoPacoteAmbienteIa(pacote, EstadoAmbienteIa.Invalido, 0, 0);

        if (m.Tipo == "venv")
            return new EstadoPacoteAmbienteIa(pacote, File.Exists(entrada) ? EstadoAmbienteIa.Instalado : EstadoAmbienteIa.Invalido, 1, File.Exists(entrada) ? 0 : 1);

        if (m.Arquivos.Count == 0)
            return new EstadoPacoteAmbienteIa(pacote, EstadoAmbienteIa.Invalido, 0, 0);

        int divergentes = 0;
        foreach (ArquivoGerenciadoAmb a in m.Arquivos)
        {
            cancelar.ThrowIfCancellationRequested();
            string caminho = ResolverArquivo(destino, a.Caminho);
            if (ContemLink(destino, caminho) || !File.Exists(caminho) || !ShaValido.IsMatch(a.Sha256) ||
                !string.Equals(await Sha256Async(caminho, cancelar).ConfigureAwait(false), a.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                divergentes++;
            }
        }
        return new EstadoPacoteAmbienteIa(pacote, divergentes == 0 && File.Exists(entrada) ? EstadoAmbienteIa.Instalado : EstadoAmbienteIa.Invalido,
            m.Arquivos.Count, divergentes);
    }

    public async Task<long?> EstimarTamanhoAsync(string id, CancellationToken cancelar = default)
    {
        PacoteAmbienteIa pacote = Obter(id);
        if (pacote.Tipo == "repo" && !string.IsNullOrWhiteSpace(pacote.Url))
        {
            using HttpRequestMessage req = CriarRequisicaoGitHub(HttpMethod.Head, pacote.Url);
            using HttpResponseMessage resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancelar).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode && resp.Content.Headers.ContentLength is { } len) return len;
        }
        return pacote.TamanhoEstimadoBytes;
    }

    public async Task InstalarAsync(string id, IProgress<ProgressoDownloadIa>? progresso = null, CancellationToken cancelar = default)
    {
        PacoteAmbienteIa pacote = Obter(id);
        string destino = ResolverDestino(pacote);
        if (Directory.Exists(destino) && Directory.EnumerateFileSystemEntries(destino).Any())
            throw new IOException($"A pasta já existe e será preservada: {destino}. Remova manualmente antes de instalar a versão do catálogo.");

        if (pacote.Tipo == "workers")
        {
            await InstalarWorkersAsync(pacote, destino, progresso, cancelar).ConfigureAwait(false);
            return;
        }
        if (pacote.Tipo == "repo")
        {
            await InstalarRepoAsync(pacote, destino, progresso, cancelar).ConfigureAwait(false);
            return;
        }
        if (pacote.Tipo == "venv")
        {
            await InstalarVenvAsync(pacote, destino, progresso, cancelar).ConfigureAwait(false);
            return;
        }
        throw new InvalidDataException($"Tipo de ambiente desconhecido: {pacote.Tipo}");
    }

    public async Task<IReadOnlyList<string>> RemoverAsync(string id, CancellationToken cancelar = default)
    {
        PacoteAmbienteIa pacote = Obter(id);
        string destino = ResolverDestino(pacote);
        string manifestoPath = Path.Combine(destino, NomeManifesto);
        if (!File.Exists(manifestoPath))
            throw new InvalidOperationException("Este módulo não foi instalado pelo gerenciador; a pasta existente foi preservada.");
        ManifestoAmbiente? manifesto = await LerManifestoAsync(manifestoPath, cancelar).ConfigureAwait(false);
        if (manifesto == null || manifesto.Id != pacote.Id)
            throw new InvalidDataException("O manifesto local não confere; nenhum arquivo foi removido.");

        if (manifesto.Tipo == "venv")
        {
            if (ContemLink(_pastaIa, destino))
                throw new InvalidOperationException("Pasta de ambiente contém link simbólico; remoção abortada.");
            Directory.Delete(destino, recursive: true);
            return [];
        }

        var preservados = new List<string>();
        foreach (ArquivoGerenciadoAmb arquivo in manifesto.Arquivos)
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
            File.Delete(manifestoPath);
            Directory.Delete(destino, recursive: false);
        }
        else if (restantes.Length > 0)
        {
            preservados.AddRange(restantes.Select(p => Path.GetRelativePath(destino, p)));
        }
        return preservados.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private async Task InstalarWorkersAsync(PacoteAmbienteIa pacote, string destino, IProgress<ProgressoDownloadIa>? progresso, CancellationToken cancelar)
    {
        if (string.IsNullOrWhiteSpace(_pastaWorkersOrigem) || !Directory.Exists(_pastaWorkersOrigem))
            throw new DirectoryNotFoundException("Origem de workers empacotados (tools/ia_workers/workers-manifesto.json) não encontrada.");
        string manOrig = Path.Combine(_pastaWorkersOrigem, "workers-manifesto.json");
        if (!File.Exists(manOrig))
            throw new FileNotFoundException($"Manifesto de workers ausente: {manOrig}");

        WorkersManifestoJson man = JsonSerializer.Deserialize<WorkersManifestoJson>(await File.ReadAllTextAsync(manOrig, cancelar).ConfigureAwait(false), Json)
            ?? throw new InvalidDataException("workers-manifesto.json vazio.");
        if (man.SchemaVersion != 1 || man.Workers.Count == 0)
            throw new InvalidDataException("workers-manifesto.json inválido.");

        string staging = Path.Combine(_pastaIa, ".vektor-staging", pacote.Id + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var gerenciados = new List<ArquivoGerenciadoAmb>();
            long total = man.Workers.Sum(w => w.Bytes);
            long feito = 0;
            foreach (WorkerItemJson w in man.Workers)
            {
                cancelar.ThrowIfCancellationRequested();
                if (!ShaValido.IsMatch(w.Sha256)) throw new InvalidDataException($"SHA-256 inválido para worker {w.Caminho}.");
                string orig = ResolverArquivo(_pastaWorkersOrigem, w.Caminho);
                if (!File.Exists(orig)) throw new FileNotFoundException($"Worker ausente na origem: {w.Caminho}");
                string hashOrig = await Sha256Async(orig, cancelar).ConfigureAwait(false);
                if (!hashOrig.Equals(w.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Worker corrompido na origem (SHA-256 divergente): {w.Caminho}");
                string dst = ResolverArquivo(staging, w.Caminho);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(orig, dst);
                gerenciados.Add(new ArquivoGerenciadoAmb(w.Caminho, hashOrig));
                feito += w.Bytes;
                progresso?.Report(new ProgressoDownloadIa(pacote.Id, w.Caminho, feito, total));
            }
            var manifesto = new ManifestoAmbiente(pacote.Id, pacote.Revisao, pacote.Tipo, gerenciados);
            await File.WriteAllTextAsync(Path.Combine(staging, NomeManifesto), JsonSerializer.Serialize(manifesto, Json), cancelar).ConfigureAwait(false);
            string? pai = Path.GetDirectoryName(destino);
            if (!string.IsNullOrEmpty(pai)) Directory.CreateDirectory(pai);
            if (Directory.Exists(destino)) Directory.Delete(destino, recursive: false);
            Directory.Move(staging, destino);
        }
        catch
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            throw;
        }
    }

    private async Task InstalarRepoAsync(PacoteAmbienteIa pacote, string destino, IProgress<ProgressoDownloadIa>? progresso, CancellationToken cancelar)
    {
        if (string.IsNullOrWhiteSpace(pacote.Url))
            throw new InvalidDataException($"Repositório {pacote.Id} sem URL.");

        string downloads = Path.Combine(_pastaIa, ".vektor-downloads");
        string temporarios = Path.Combine(_pastaIa, ".vektor-staging");
        Directory.CreateDirectory(downloads);
        Directory.CreateDirectory(temporarios);
        string zip = Path.Combine(downloads, pacote.Id + ".zip");
        if (!File.Exists(zip))
            await BaixarGitHubAsync(pacote, zip, progresso, cancelar).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(pacote.Sha256))
        {
            string sha = await Sha256Async(zip, cancelar).ConfigureAwait(false);
            if (!sha.Equals(pacote.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                string invalido = zip + $".sha256-invalido-{DateTime.UtcNow:yyyyMMddHHmmssfff}";
                File.Move(zip, invalido);
                throw new InvalidDataException($"O SHA-256 do pacote {pacote.Id} não confere.");
            }
        }

        string extracao = Path.Combine(temporarios, pacote.Id + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(extracao);
        try
        {
            List<ArquivoGerenciadoAmb> arquivos = ExtrairSeguro(zip, extracao, pacote.ArchiveRootPrefix, cancelar);
            if (!File.Exists(Path.Combine(extracao, pacote.PontoEntrada.Replace('/', Path.DirectorySeparatorChar))))
                throw new InvalidDataException($"O repositório extraído não contém o ponto de entrada esperado: {pacote.PontoEntrada}.");
            var manifesto = new ManifestoAmbiente(pacote.Id, pacote.Revisao, pacote.Tipo, arquivos);
            await File.WriteAllTextAsync(Path.Combine(extracao, NomeManifesto), JsonSerializer.Serialize(manifesto, Json), cancelar).ConfigureAwait(false);
            string? pai = Path.GetDirectoryName(destino);
            if (!string.IsNullOrEmpty(pai)) Directory.CreateDirectory(pai);
            Directory.Move(extracao, destino);
        }
        catch
        {
            if (Directory.Exists(extracao)) Directory.Delete(extracao, recursive: true);
            throw;
        }
    }

    private async Task InstalarVenvAsync(PacoteAmbienteIa pacote, string destino, IProgress<ProgressoDownloadIa>? progresso, CancellationToken cancelar)
    {
        if (string.IsNullOrWhiteSpace(pacote.PythonTag))
            throw new InvalidDataException($"Ambiente {pacote.Id} sem versão Python definida.");
        (string cmd, string[] prefixArgs) = LocalizarPython(pacote.PythonTag);

        string staging = Path.Combine(_pastaIa, ".vektor-staging", pacote.Id + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.GetDirectoryName(staging)!);
        try
        {
            progresso?.Report(new ProgressoDownloadIa(pacote.Id, "Criando ambiente Python " + pacote.PythonTag, 1, 100));
            await ExecutarProcessoAsync(cmd, [.. prefixArgs, "-m", "venv", staging], cancelar).ConfigureAwait(false);
            string pyVenv = Path.Combine(staging, OperatingSystem.IsWindows() ? "Scripts\\python.exe" : "bin/python");
            if (!File.Exists(pyVenv))
                throw new InvalidOperationException($"venv criado sem executável Python em {pyVenv}.");

            await ExecutarProcessoAsync(pyVenv, ["-m", "pip", "install", "--upgrade", "pip", "setuptools", "wheel"], cancelar).ConfigureAwait(false);
            for (int i = 0; i < pacote.PipPackages.Count; i++)
            {
                cancelar.ThrowIfCancellationRequested();
                string spec = pacote.PipPackages[i];
                progresso?.Report(new ProgressoDownloadIa(pacote.Id, spec, i + 1, pacote.PipPackages.Count));
                string[] pkgArgs = spec.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                await ExecutarProcessoAsync(pyVenv, ["-m", "pip", "install", .. pkgArgs], cancelar).ConfigureAwait(false);
            }

            var manifesto = new ManifestoAmbiente(pacote.Id, pacote.Revisao, pacote.Tipo, []);
            await File.WriteAllTextAsync(Path.Combine(staging, NomeManifesto), JsonSerializer.Serialize(manifesto, Json), cancelar).ConfigureAwait(false);
            string? pai = Path.GetDirectoryName(destino);
            if (!string.IsNullOrEmpty(pai)) Directory.CreateDirectory(pai);
            Directory.Move(staging, destino);
        }
        catch
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            throw;
        }
    }

    private static (string Cmd, string[] Args) LocalizarPython(string tag)
    {
        if (OperatingSystem.IsWindows())
        {
            string pyLauncher = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "py.exe");
            if (File.Exists(pyLauncher)) return (pyLauncher, ["-" + tag]);
        }
        return ("python", []);
    }

    private static async Task ExecutarProcessoAsync(string exe, IReadOnlyList<string> args, CancellationToken cancelar)
    {
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Não foi possível iniciar {exe}.");
        Task<string> outTask = p.StandardOutput.ReadToEndAsync(cancelar);
        Task<string> errTask = p.StandardError.ReadToEndAsync(cancelar);
        await p.WaitForExitAsync(cancelar).ConfigureAwait(false);
        string err = await errTask.ConfigureAwait(false);
        _ = await outTask.ConfigureAwait(false);
        if (p.ExitCode != 0)
            throw new InvalidOperationException($"{Path.GetFileName(exe)} saiu com código {p.ExitCode}: {string.Join(" | ", err.Split('\n').TakeLast(5))}");
    }

    private static async Task BaixarGitHubAsync(PacoteAmbienteIa pacote, string destino, IProgress<ProgressoDownloadIa>? progresso, CancellationToken cancelar)
    {
        string parcial = destino + ".part";
        long recebido = File.Exists(parcial) ? new FileInfo(parcial).Length : 0;
        using HttpRequestMessage request = CriarRequisicaoGitHub(HttpMethod.Get, pacote.Url!);
        if (recebido > 0) request.Headers.Range = new RangeHeaderValue(recebido, null);
        using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancelar).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        bool continua = recebido > 0 && response.StatusCode == HttpStatusCode.PartialContent && response.Content.Headers.ContentRange?.From == recebido;
        long baseBytes = continua ? recebido : 0;
        long? total = response.Content.Headers.ContentRange?.Length ?? response.Content.Headers.ContentLength + baseBytes;
        if (total > MaxDownloadBytes) throw new InvalidDataException("Arquivo excedeu o limite de tamanho permitido.");

        await using var saida = new FileStream(parcial, continua ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None,
            1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using Stream entrada = await response.Content.ReadAsStreamAsync(cancelar).ConfigureAwait(false);
        byte[] buffer = new byte[1024 * 1024];
        int lidos;
        long atual = baseBytes;
        while ((lidos = await entrada.ReadAsync(buffer, cancelar).ConfigureAwait(false)) > 0)
        {
            atual += lidos;
            if (atual > MaxDownloadBytes) throw new InvalidDataException("Download excedeu o limite permitido.");
            await saida.WriteAsync(buffer.AsMemory(0, lidos), cancelar).ConfigureAwait(false);
            progresso?.Report(new ProgressoDownloadIa(pacote.Id, Path.GetFileName(destino), atual, total));
        }
        await saida.FlushAsync(cancelar).ConfigureAwait(false);
        File.Move(parcial, destino, overwrite: true);
    }

    private static List<ArquivoGerenciadoAmb> ExtrairSeguro(string zip, string destino, string? prefixoRaiz, CancellationToken cancelar)
    {
        var resultado = new List<ArquivoGerenciadoAmb>();
        using var arquivo = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var pacote = new ZipArchive(arquivo, ZipArchiveMode.Read);
        if (pacote.Entries.Count is 0 or > 10000) throw new InvalidDataException("ZIP fora do limite de entradas.");
        long previsto = 0;
        foreach (ZipArchiveEntry entrada in pacote.Entries.Where(e => !e.FullName.EndsWith('/')))
        {
            previsto = checked(previsto + entrada.Length);
            if (previsto > MaxExtraidoBytes) throw new InvalidDataException("ZIP excede o tamanho máximo extraído.");
        }
        foreach (ZipArchiveEntry entrada in pacote.Entries)
        {
            cancelar.ThrowIfCancellationRequested();
            string nome = entrada.FullName;
            if (!string.IsNullOrEmpty(prefixoRaiz) && nome.StartsWith(prefixoRaiz, StringComparison.Ordinal))
                nome = nome[prefixoRaiz.Length..];
            if (string.IsNullOrWhiteSpace(nome) || nome.EndsWith('/')) continue;
            string relativo = nome.Replace('/', Path.DirectorySeparatorChar);
            if (relativo.Contains('\\') && Path.DirectorySeparatorChar != '\\') throw new InvalidDataException("Nome proibido no ZIP.");
            if (Path.IsPathRooted(relativo) || relativo.Contains(':') || ((entrada.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                throw new InvalidDataException("ZIP contém caminho absoluto, link ou nome proibido.");
            string caminho = ResolverArquivo(destino, relativo);
            Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
            using Stream origem = entrada.Open();
            using var saida = new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            origem.CopyTo(saida);
            resultado.Add(new ArquivoGerenciadoAmb(Path.GetRelativePath(destino, caminho), Sha256(caminho)));
        }
        return resultado;
    }

    private string ResolverDestino(PacoteAmbienteIa pacote)
    {
        if (pacote.Tipo == "workers") return _pastaWorkersDestino;
        if (Path.IsPathRooted(pacote.Diretorio)) throw new InvalidDataException("Destino absoluto proibido.");
        string destino = Path.GetFullPath(Path.Combine(_pastaIa, pacote.Diretorio.Replace('/', Path.DirectorySeparatorChar)));
        string prefixo = _pastaIa.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!destino.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Destino de ambiente fora da pasta de IA.");
        return destino;
    }

    private static string ResolverArquivo(string raiz, string relativo)
    {
        if (Path.IsPathRooted(relativo)) throw new InvalidDataException("Caminho absoluto proibido.");
        string caminho = Path.GetFullPath(Path.Combine(raiz, relativo.Replace('/', Path.DirectorySeparatorChar)));
        string prefixo = raiz.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!caminho.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Caminho fora da pasta do módulo.");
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
            string cur = atual;
            foreach (string parte in pai.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
            {
                cur = Path.Combine(cur, parte);
                if (Directory.Exists(cur) && (File.GetAttributes(cur) & FileAttributes.ReparsePoint) != 0) return true;
            }
        }
        return File.Exists(alvo) && (File.GetAttributes(alvo) & FileAttributes.ReparsePoint) != 0;
    }

    private static HttpRequestMessage CriarRequisicaoGitHub(HttpMethod metodo, string endereco)
    {
        if (!Uri.TryCreate(endereco, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps || uri.Host != "github.com")
            throw new InvalidDataException("O catálogo de ambientes permite somente downloads HTTPS do GitHub.");
        var req = new HttpRequestMessage(metodo, uri);
        req.Headers.UserAgent.ParseAdd("VektorEngineLite/1.0");
        return req;
    }

    private PacoteAmbienteIa Obter(string id) => _pacotes.FirstOrDefault(p => p.Id == id)
        ?? throw new KeyNotFoundException($"Ambiente/worker de IA não encontrado: {id}");

    private static PacoteAmbienteIa[] LerCatalogo()
    {
        using Stream stream = typeof(IaGerenciadorAmbientes).Assembly.GetManifestResourceStream(NomeRecurso)
            ?? throw new InvalidOperationException($"Recurso interno ausente: {NomeRecurso}");
        var cat = JsonSerializer.Deserialize<CatalogoAmbJson>(stream, Json)
            ?? throw new InvalidDataException("Catálogo de ambientes vazio.");
        if (cat.SchemaVersion != 1 || cat.Modules.Count == 0)
            throw new InvalidDataException("Versão ou lista inválida no catálogo de ambientes.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (ModuloAmbJson m in cat.Modules)
        {
            if (!IdValido.IsMatch(m.Id) || !ids.Add(m.Id) || string.IsNullOrWhiteSpace(m.Name) ||
                string.IsNullOrWhiteSpace(m.Kind) || string.IsNullOrWhiteSpace(m.EntryPoint))
                throw new InvalidDataException($"Metadados inválidos no catálogo de ambientes: {m.Id}");
            if (!string.IsNullOrWhiteSpace(m.Sha256) && !ShaValido.IsMatch(m.Sha256))
                throw new InvalidDataException($"SHA-256 inválido no catálogo de ambientes: {m.Id}");
        }
        return cat.Modules.Select(m => new PacoteAmbienteIa(
            m.Id, m.Name, m.Kind, m.Category, m.License, m.Hardware, m.EstimatedBytes,
            m.Repository, m.Revision, m.Url, m.Sha256, m.ArchiveRootPrefix, m.PythonTag,
            m.Directory, m.EntryPoint, m.PipPackages)).ToArray();
    }

    private static async Task<ManifestoAmbiente?> LerManifestoAsync(string caminho, CancellationToken cancelar)
    {
        try
        {
            await using var stream = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read,
                4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return await JsonSerializer.DeserializeAsync<ManifestoAmbiente>(stream, Json, cancelar).ConfigureAwait(false);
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

    private sealed class CatalogoAmbJson { public int SchemaVersion { get; init; } public List<ModuloAmbJson> Modules { get; init; } = []; }
    private sealed class ModuloAmbJson
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public string Kind { get; init; } = "";
        public string Category { get; init; } = "";
        public string License { get; init; } = "";
        public string Hardware { get; init; } = "";
        public long? EstimatedBytes { get; init; }
        public string Repository { get; init; } = "";
        public string Revision { get; init; } = "";
        public string? Url { get; init; }
        public string? Sha256 { get; init; }
        public string? ArchiveRootPrefix { get; init; }
        public string? PythonTag { get; init; }
        public string Directory { get; init; } = "";
        public string EntryPoint { get; init; } = "";
        public List<string> PipPackages { get; init; } = [];
    }
    private sealed class WorkersManifestoJson { public int SchemaVersion { get; init; } public List<WorkerItemJson> Workers { get; init; } = []; }
    private sealed class WorkerItemJson { public string Caminho { get; init; } = ""; public long Bytes { get; init; } public string Sha256 { get; init; } = ""; }
    private sealed record ArquivoGerenciadoAmb(string Caminho, string Sha256);
    private sealed record ManifestoAmbiente(string Id, string Revisao, string Tipo, List<ArquivoGerenciadoAmb> Arquivos);
}
