using System.Text.Json;
using Ps1Engine.Core.Producao;

namespace Ps1Engine.Core.Ps2;

/// <summary>O resultado de gerar o mapa de altura: se deu certo, o arquivo e o que o trabalhador disse.</summary>
public sealed record Ps2RelevoGerado(bool Ok, string? Arquivo, string Mensagem);

/// <summary>
/// O relevo do terreno do PS2 a partir de uma foto ou de um desenho, com o <b>Depth-Anything V2 Small</b> (Apache-2.0,
/// ~99 MB em ONNX; roda no onnxruntime do Python de <c>tools/ia/py</c>, no processador, ~1 s), aprovado pelo usuário no
/// arquivo de diretrizes do PS2. O trabalhador <c>tools/ia_workers/relevo_depth.py</c> grava o
/// <c>assets/terreno/altura.png</c> (perto da câmera = branco = alto; <c>inverter</c> troca), que o
/// <see cref="Ps2Terreno"/> transforma na grade do jogo. As variantes Base e Large do Depth-Anything V2 têm licença não
/// comercial: só a Small entra.
/// </summary>
public sealed class Ps2Relevo
{
    public const string Modelo = "depth_anything_v2_small.onnx";

    private readonly IaFerramentas _ia;
    private readonly IIaExecutor _x;

    public Ps2Relevo(string repoRoot, IIaExecutor executor)
        : this(IaFerramentas.DoAmbienteOuRepositorio(repoRoot), executor)
    {
    }

    public Ps2Relevo(IaFerramentas ia, IIaExecutor executor)
    {
        _ia = ia;
        _x = executor;
    }

    public string ArquivoModelo => _ia.Modelo(Modelo);
    public string Trabalhador => Path.Combine(_ia.Workers, "relevo_depth.py");

    /// <summary>O que falta para gerar (o Python com o onnxruntime, o modelo, o trabalhador); vazio = pronto.</summary>
    public List<string> Falta()
    {
        var r = new List<string>();
        if (!File.Exists(_ia.Python)) r.Add("o Python da Produção IA (tools/ia/py: sh tools/ia_workers/instalar.sh)");
        if (!File.Exists(ArquivoModelo)) r.Add($"o modelo {Modelo} (tools/ia/modelos: sh tools/ia/baixar_modelos.sh)");
        if (!File.Exists(Trabalhador)) r.Add("o trabalhador tools/ia_workers/relevo_depth.py");
        return r;
    }

    /// <summary>Gera o assets/terreno/altura.png do projeto a partir da <paramref name="foto"/> (o que já estava lá é trocado).</summary>
    public async Task<Ps2RelevoGerado> GerarAsync(string foto, string projectDir, bool inverter = false, int lado = 256, CancellationToken ct = default)
    {
        List<string> falta = Falta();
        if (falta.Count > 0) return new Ps2RelevoGerado(false, null, "Falta: " + string.Join("; ", falta) + ".");
        if (!File.Exists(foto)) return new Ps2RelevoGerado(false, null, $"A imagem {foto} não existe.");
        string saida = Path.Combine(projectDir, "assets", Ps2Terreno.Pasta, Ps2Terreno.ArquivoAltura);
        string tmp = saida + ".novo.png";
        Directory.CreateDirectory(Path.GetDirectoryName(saida)!);
        var args = new List<string> { Trabalhador, "--foto", foto, "--saida", tmp, "--lado", lado.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        if (inverter) args.Add("--inverter");
        var amb = new Dictionary<string, string> { ["PS1_IA_DIR"] = _ia.Root };
        IaExecucao r = await _x.RodarAsync(_ia.Python, args, amb, TimeSpan.FromMinutes(5), ct).ConfigureAwait(false);
        string? json = r.Texto.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith('{'));
        bool ok = false;
        string msg = r.Estourou ? "O relevo passou de 5 minutos." : (r.Erros.Trim().Length > 0 ? r.Erros.Trim() : "O trabalhador não respondeu.");
        if (json != null)
        {
            try
            {
                using JsonDocument d = JsonDocument.Parse(json);
                ok = d.RootElement.TryGetProperty("ok", out JsonElement o) && o.GetBoolean();
                msg = ok ? $"Relevo gerado em {d.RootElement.GetProperty("segundos").GetDouble():0.0} s pelo Depth-Anything V2 Small."
                         : d.RootElement.TryGetProperty("erro", out JsonElement e) ? e.GetString() ?? msg : msg;
            }
            catch (JsonException)
            {
                // a linha não era o resultado
            }
        }
        if (!ok || r.Saida != 0 || !File.Exists(tmp))
        {
            if (File.Exists(tmp)) File.Delete(tmp);
            return new Ps2RelevoGerado(false, null, msg);
        }
        File.Move(tmp, saida, overwrite: true);
        return new Ps2RelevoGerado(true, saida, msg);
    }
}
