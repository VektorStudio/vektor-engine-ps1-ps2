using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;

namespace Ps1Engine.Core.Producao;

/// <summary>O pedido de um efeito sonoro (a descrição em inglês, que o modelo entende melhor).</summary>
public sealed record PedidoEfeito(string Descricao, double Segundos = 2.0, int Semente = 1, int Passos = 100);

/// <summary>O efeito gerado: no PS1, o nome para a aba Sons (<c>ia:nome.wav</c>); no PS2, o VAG em assets/sons.</summary>
public sealed record EfeitoGerado(bool Ok, string Mensagem, string? Wav = null, string? Vag = null, string? Amostra = null);

/// <summary>
/// Os efeitos sonoros pela IA (aval de 2026-10-16): o Stable Audio Open 1.0 (Stability AI Community License; comercial
/// grátis abaixo de US$ 1 milhão de receita por ano, com o registro em stability.ai/community-license) gera o som pela
/// descrição (<c>tools/ia_workers/stableaudio_efeitos.py</c>, no PyTorch da AMD de <c>tools/ia/rocm</c>). Depois a esteira
/// do console do projeto:
/// <list type="bullet">
/// <item>PS1: o WAV fica em <c>&lt;projeto&gt;/sons_ia/&lt;nome&gt;.wav</c> e entra na aba 🔊 Sons como a amostra
/// <c>ia:&lt;nome&gt;.wav</c>; o build faz o VAG na taxa e na duração da vaga escolhida (<see cref="GameSounds"/>);</item>
/// <item>PS2: o WAV fica em <c>assets/sons_ia</c> (para refazer) e vira o VAG mono em <c>assets/sons/&lt;nome&gt;.vag</c>, a
/// <see cref="Ps2.Ps2Projeto.TaxaEfeitos"/> Hz, como os efeitos do sintetizador (no Lua, <c>ps2.som("sons/&lt;nome&gt;")</c>).</item>
/// </list>
/// </summary>
public sealed class IaEfeitos
{
    public const string Worker = "stableaudio_efeitos.py";
    public const string PastaPesos = "stable-audio-open-1.0";
    /// <summary>A pasta do projeto de PS1 com os efeitos da IA (versionável: é o áudio do jogo).</summary>
    public const string PastaPs1 = "sons_ia";
    /// <summary>O prefixo da amostra na aba Sons do PS1.</summary>
    public const string Prefixo = "ia:";
    public const double SegundosMax = 8.0;

    private readonly IaFerramentas _ia;
    private readonly IIaExecutor _x;

    public IaEfeitos(string repoRoot, IIaExecutor executor)
        : this(IaFerramentas.DoAmbienteOuRepositorio(repoRoot), executor)
    {
    }

    public IaEfeitos(IaFerramentas ia, IIaExecutor executor)
    {
        _ia = ia;
        _x = executor;
    }

    /// <summary>Python acelerado escolhido pelo perfil de hardware (ROCm, CUDA ou CPU universal).</summary>
    public string Python => _ia.PythonAcelerado;
    public string Trabalhador => Path.Combine(_ia.Workers, Worker);
    public string Pesos => _ia.Modelo(PastaPesos);

    /// <summary>O que falta neste computador (vazio = pronto).</summary>
    public List<string> Falta()
    {
        var r = new List<string>();
        if (!File.Exists(Python)) r.Add($"o ambiente Python acelerado ({IaHardwareDetector.RotuloPerfil(_ia.PerfilHardware)}) — instale em Ferramentas → Módulos e modelos de IA");
        if (!File.Exists(Path.Combine(Pesos, "model_index.json"))) r.Add("os pesos do Stable Audio Open — baixe em Ferramentas → Módulos e modelos de IA");
        if (!File.Exists(Trabalhador)) r.Add("o trabalhador " + Worker);
        return r;
    }

    public static bool EhPs2(string projectDir) => File.Exists(Path.Combine(projectDir, Ps2.Ps2ProjetoInfo.FileName));

    /// <summary>O nome do efeito: letras minúsculas, números e "_", até 12 (vira nome de arquivo no PS1 e no PS2).</summary>
    public static bool NomeValido(string nome) => Regex.IsMatch(nome, "^[a-z0-9_]{1,12}$");

    /// <summary>O WAV de um efeito do PS1 pela amostra <c>ia:nome.wav</c> (null se não é desse tipo).</summary>
    public static string? Resolver(string amostra, string projectDir) =>
        amostra.StartsWith(Prefixo, StringComparison.Ordinal) ? Path.Combine(projectDir, PastaPs1, amostra[Prefixo.Length..]) : null;

    /// <summary>Os efeitos da IA de um projeto de PS1 (as amostras <c>ia:nome.wav</c>).</summary>
    public static List<string> Listar(string projectDir)
    {
        string d = Path.Combine(projectDir, PastaPs1);
        return Directory.Exists(d) ? [.. Directory.GetFiles(d, "*.wav").Select(f => Prefixo + Path.GetFileName(f)).Order(StringComparer.Ordinal)] : [];
    }

    public async Task<EfeitoGerado> GerarAsync(string projectDir, string nome, PedidoEfeito pedido, Action<string>? linha = null, CancellationToken ct = default)
    {
        if (!NomeValido(nome)) return new(false, "O nome do efeito: letras minúsculas, números e _ (até 12).");
        if (string.IsNullOrWhiteSpace(pedido.Descricao)) return new(false, "Descreva o som (em inglês o modelo entende melhor: \"wooden door creaking open\").");
        if (pedido.Segundos is < 0.5 or > SegundosMax) return new(false, $"A duração vai de 0,5 a {SegundosMax:0} s (o PS1 aceita até 8 s por som).");
        List<string> falta = Falta();
        if (falta.Count > 0) return new(false, "Falta: " + string.Join("; ", falta));
        string tmp = Path.Combine(Path.GetTempPath(), "efeito_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmp);
        try
        {
            string json = Path.Combine(tmp, "pedido.json"), wav = Path.Combine(tmp, nome + ".wav");
            await File.WriteAllTextAsync(json, JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["descricao"] = pedido.Descricao.Trim(), ["segundos"] = pedido.Segundos, ["semente"] = pedido.Semente, ["passos"] = pedido.Passos,
            }), ct).ConfigureAwait(false);
            var amb = new Dictionary<string, string> { ["PS1_IA_DIR"] = _ia.Root, ["HF_HUB_OFFLINE"] = "1", ["TRANSFORMERS_OFFLINE"] = "1", ["PYTHONIOENCODING"] = "utf-8" };
            IaExecucao r = await _x.RodarAsync(Python, [Trabalhador, json, wav], amb, TimeSpan.FromMinutes(15), ct, linha).ConfigureAwait(false);
            if (r.Saida != 0 || !File.Exists(wav))
                return new(false, "O Stable Audio Open falhou: " + string.Join(" ", (r.Erros + r.Texto).Split('\n').Where(l => l.Trim().Length > 0).TakeLast(3)));
            var (pcm, taxa) = WavReader.Read(wav); // o estéreo vira mono pela média
            if (pcm.Length == 0 || pcm.All(s => Math.Abs((int)s) < 64))
                return new(false, "O som gerado veio mudo; tente outra descrição ou outra semente.");
            if (EhPs2(projectDir))
            {
                string guarda = Path.Combine(projectDir, "assets", "sons_ia");
                Directory.CreateDirectory(guarda);
                File.Copy(wav, Path.Combine(guarda, nome + ".wav"), true);
                short[] baixo = GameSounds.Resample(pcm, taxa, Ps2.Ps2Projeto.TaxaEfeitos);
                string dir = Path.Combine(projectDir, "assets", "sons");
                Directory.CreateDirectory(dir);
                string vag = Path.Combine(dir, nome + ".vag");
                await File.WriteAllBytesAsync(vag, VagAdpcmEncoder.Encode(baixo, (uint)Ps2.Ps2Projeto.TaxaEfeitos, nome.ToUpperInvariant()), ct).ConfigureAwait(false);
                return new(true, string.Create(CultureInfo.InvariantCulture,
                    $"✔ {nome}: {pcm.Length / (double)taxa:0.0} s → assets/sons/{nome}.vag ({Ps2.Ps2Projeto.TaxaEfeitos} Hz mono). No Lua: ps2.som(\"sons/{nome}\")."), wav, vag);
            }
            string pasta = Path.Combine(projectDir, PastaPs1);
            Directory.CreateDirectory(pasta);
            string destino = Path.Combine(pasta, nome + ".wav");
            File.Copy(wav, destino, true);
            return new(true, string.Create(CultureInfo.InvariantCulture,
                $"✔ {nome}: {pcm.Length / (double)taxa:0.0} s em {PastaPs1}/{nome}.wav. Na aba 🔊 Sons, escolha a amostra {Prefixo}{nome}.wav para uma vaga (o build faz o VAG na taxa da vaga)."),
                destino, null, Prefixo + nome + ".wav");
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
