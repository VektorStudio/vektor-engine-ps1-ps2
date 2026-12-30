using System.Security.Cryptography;
using System.Text.Json;

namespace Ps1Engine.Core.Ps2;

public sealed record VariantePs2Lite(
    string Id,
    string Desenho,
    string Tela,
    bool Disco,
    bool Entrega,
    bool Menu,
    bool Rede,
    string Arquivo,
    long Bytes,
    string Sha256);

public sealed record ArtefatoPs2Lite(string Arquivo, long Bytes, string Sha256);

public sealed class ManifestoPs2Lite
{
    public int SchemaVersion { get; init; }
    public string EngineVersao { get; init; } = "";
    public ArtefatoPs2Lite? Vu1 { get; init; }
    public Dictionary<string, ArtefatoPs2Lite> Iop { get; init; } = [];
    public List<VariantePs2Lite> Variantes { get; init; } = [];
}

/// <summary>
/// Seleciona e valida a variante binária pré-compilada da PS2 Lite (EE, IOP e VU1) compatível com o <c>ps2projeto.json</c>.
/// </summary>
public static class Ps2LiteVariantes
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static ManifestoPs2Lite Carregar(string liteHome)
    {
        string path = Path.Combine(liteHome, "lib", "variantes.json");
        if (!File.Exists(path))
            throw new FileNotFoundException($"Manifesto PS2 Lite não encontrado: {path}");
        ManifestoPs2Lite m = JsonSerializer.Deserialize<ManifestoPs2Lite>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException("variantes.json vazio.");
        if (m.SchemaVersion != 1 || m.Vu1 == null || m.Iop.Count == 0 || m.Variantes.Count == 0)
            throw new InvalidDataException("variantes.json inválido ou incompleto.");
        return m;
    }

    public static bool ValidarHashes(string liteHome, ManifestoPs2Lite m, out List<string> erros)
    {
        var lista = new List<string>();
        void Checar(string rotulo, string rel, string esperado)
        {
            string p = Path.Combine(liteHome, rel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(p)) { lista.Add($"{rotulo}: arquivo ausente ({rel})"); return; }
            using var fs = File.OpenRead(p);
            string got = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
            if (!got.Equals(esperado, StringComparison.OrdinalIgnoreCase))
                lista.Add($"{rotulo}: SHA-256 divergente em {rel}");
        }

        if (m.Vu1 != null) Checar("vu1", m.Vu1.Arquivo, m.Vu1.Sha256);
        foreach (var (k, v) in m.Iop) Checar($"iop/{k}", v.Arquivo, v.Sha256);
        foreach (VariantePs2Lite v in m.Variantes) Checar($"ee/{v.Id}", v.Arquivo, v.Sha256);
        erros = lista;
        return lista.Count == 0;
    }

    public static (VariantePs2Lite? Variante, string? Erro) Selecionar(
        string liteHome,
        Ps2ProjetoInfo? info,
        bool disco,
        bool depurar,
        string telaResolvida)
    {
        if (depurar)
            return (null, "PS2 Lite: build de depuração (ps2gdb) não é suportado no SDK binário.");

        string desenho = (info?.Desenho ?? "vu1").Trim().ToLowerInvariant();
        if (desenho == "ps2gl")
            return (null, "PS2 Lite: o desenho 'ps2gl' não está disponível no SDK binário; use 'vu1' ou 'ee'.");
        if (info?.Https == true)
            return (null, "PS2 Lite: 'https: true' (wolfSSL/GPLv3) não está disponível no SDK binário.");
        if (info?.ModelosMax > 0 && info.ModelosMax != Ps2Projeto.MaxModelos)
            return (null, $"PS2 Lite: 'modelosMax' customizado ({info.ModelosMax}) altera ABI e requer build com fontes.");
        if (info?.PacoteKb > 0)
            return (null, "PS2 Lite: 'pacoteKb' customizado requer build com fontes.");
        if (info?.PacoteSalaKb > 0)
            return (null, "PS2 Lite: 'pacoteSalaKb' (modo sala) requer build com fontes.");
        if (info?.PersonagensNaTela > 0)
            return (null, "PS2 Lite: 'personagensNaTela' customizado requer build com fontes.");
        if (info?.PacoteVu1Kb > 0)
            return (null, "PS2 Lite: 'pacoteVu1Kb' customizado requer build com fontes.");
        if (info?.Sobrepor == true)
            return (null, "PS2 Lite: 'sobrepor: true' altera chamadas DMA no compile-time e requer build com fontes.");
        if (info?.Ucab == true)
            return (null, "PS2 Lite: 'ucab: true' requer build com fontes.");
        if (info?.Multitap == true)
            return (null, "PS2 Lite: 'multitap: true' usa #ifdef PS2_MULTITAP no runtime EE (cartao.c/lutador.c/main.c); requer variante EE com PS2_MULTITAP.");
        if (info?.Queda30 == true)
            return (null, "PS2 Lite: 'queda30: true' requer build com fontes.");
        if (info?.Recorte is { Length: > 0 } rec && !rec.Equals("ee", StringComparison.OrdinalIgnoreCase))
            return (null, "PS2 Lite: 'recorte: vu1' requer build com fontes.");
        if (info?.SkinNaBorda is { Length: > 0 } sb && !sb.Equals("ee", StringComparison.OrdinalIgnoreCase))
            return (null, "PS2 Lite: 'skinNaBorda' diferente de 'ee' requer build com fontes.");
        if (info?.Luz is { Length: > 0 } lz && !lz.Equals("sh", StringComparison.OrdinalIgnoreCase))
            return (null, "PS2 Lite: 'luz: hl' inicial requer build com fontes (use ps2.luz_modo no Lua em runtime).");

        bool menu = info?.Menu == true;
        bool rede = info?.Online == true;

        ManifestoPs2Lite manifesto;
        try
        {
            manifesto = Carregar(liteHome);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            return (null, $"PS2 Lite: {ex.Message}");
        }

        VariantePs2Lite? match = manifesto.Variantes.FirstOrDefault(v =>
            v.Desenho.Equals(desenho, StringComparison.OrdinalIgnoreCase) &&
            v.Tela.Equals(telaResolvida, StringComparison.OrdinalIgnoreCase) &&
            v.Disco == disco &&
            v.Menu == menu &&
            v.Rede == rede);

        if (match == null)
        {
            return (null, $"PS2 Lite: não há biblioteca pré-compilada para desenho={desenho}, tela={telaResolvida}, disco={disco}, menu={menu}, rede={rede}.");
        }

        string libPath = Path.Combine(liteHome, match.Arquivo.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(libPath))
            return (null, $"PS2 Lite: biblioteca da variante ausente ({match.Arquivo}).");

        return (match, null);
    }
}
