using System.Buffers.Binary;
using System.Globalization;
using System.Net.Http;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>Um arquivo do manifesto do celular: o caminho relativo, os bytes e o SHA-256.</summary>
public sealed record ArquivoCaptura(string Caminho, long Bytes, string Sha256, int? Largura = null, int? Altura = null, int? Quadros = null);

/// <summary>
/// O manifesto.json da sessão (o Manifesto.kt do app): o aparelho, o modo, a marca Ignore_Audio_Gear e os arquivos. Desde o
/// item 57, o <see cref="Tipo"/> (o modo escolhido na abertura do app: <c>modelo3d</c> ou <c>filme3d</c>) e o
/// <see cref="Jeito"/> do Modelo 3D (<c>volta</c> ou <c>tripe</c>) dizem para onde o Studio manda o pacote
/// (<see cref="RotaCaptura"/>); o pacote antigo, sem o tipo, vale pelo modo (3 = Filme 3D).
/// </summary>
public sealed record ManifestoCaptura(int Versao, string Aparelho, int Modo, bool IgnorarAcessorios, string Esqueleto, IReadOnlyList<ArquivoCaptura> Arquivos,
    string Tipo = ManifestoCaptura.TipoModelo3d, string? Jeito = null, float AlturaPessoa = 1.75f)
{
    public const string TipoModelo3d = "modelo3d";
    public const string TipoFilme3d = "filme3d";

    public static ManifestoCaptura Ler(string json)
    {
        using var d = JsonDocument.Parse(json);
        JsonElement r = d.RootElement;
        if (!r.TryGetProperty("versao", out JsonElement v) || v.GetInt32() != 1) throw new InvalidDataException("o manifesto não é da versão 1");
        var arquivos = new List<ArquivoCaptura>();
        foreach (JsonElement a in r.GetProperty("arquivos").EnumerateArray())
        {
            int? N(string k) => a.TryGetProperty(k, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
            arquivos.Add(new ArquivoCaptura(a.GetProperty("caminho").GetString() ?? "", a.GetProperty("bytes").GetInt64(), a.GetProperty("sha256").GetString() ?? "",
                N("largura"), N("altura"), N("quadros")));
        }
        int modo = r.TryGetProperty("modo", out JsonElement m) ? m.GetInt32() : 1;
        string tipo = r.TryGetProperty("tipo", out JsonElement tp) && tp.GetString() is { } t ? t : modo == 3 ? TipoFilme3d : TipoModelo3d;
        if (tipo is not (TipoModelo3d or TipoFilme3d)) throw new InvalidDataException($"o manifesto tem o tipo \"{tipo}\" (este Studio conhece modelo3d e filme3d)");
        return new ManifestoCaptura(1, r.TryGetProperty("aparelho", out JsonElement ap) ? ap.GetString() ?? "" : "",
            modo,
            r.TryGetProperty("Ignore_Audio_Gear", out JsonElement ig) && ig.GetBoolean(),
            r.TryGetProperty("esqueleto", out JsonElement e) ? e.GetString() ?? "" : "", arquivos, tipo,
            r.TryGetProperty("jeito", out JsonElement j) ? j.GetString() : null,
            r.TryGetProperty("altura_pessoa", out JsonElement al) && al.ValueKind == JsonValueKind.Number ? al.GetSingle() : 1.75f);
    }
}

/// <summary>Um quadro do .SKEL32: o tempo e os 32 pontos (x, y, z em metros e a visibilidade).</summary>
public sealed record QuadroSkel32(float T, (Vector3 P, float Vis)[] Pontos);

/// <summary>
/// O .SKEL32 do app (o Skel32 do Esqueleto32.kt), little-endian: "SK32", a versão 1, os quadros, os pontos por quadro (32),
/// os quadros por segundo e 12 bytes livres (32 de cabeçalho); por quadro, o tempo e os 32 pontos (4 floats cada).
/// </summary>
public static class Skel32
{
    public const int Cabecalho = 32;
    public const int PorQuadro = 4 + 32 * 16;

    public static (int Fps, List<QuadroSkel32> Quadros) Ler(byte[] d)
    {
        if (d.Length < Cabecalho || d[0] != 'S' || d[1] != 'K' || d[2] != '3' || d[3] != '2' || BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(4)) != 1)
            throw new InvalidDataException("não é um .SKEL32 da versão 1");
        int n = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(8)), pontos = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(12));
        int fps = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(16));
        if (pontos != 32) throw new InvalidDataException($"o .SKEL32 tem {pontos} pontos por quadro (esperado 32)");
        if (n < 0 || (long)Cabecalho + (long)n * PorQuadro > d.Length) throw new InvalidDataException("o .SKEL32 está cortado");
        var q = new List<QuadroSkel32>(n);
        int o = Cabecalho;
        for (int i = 0; i < n; i++)
        {
            float t = BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(o));
            var p = new (Vector3, float)[32];
            for (int k = 0; k < 32; k++)
            {
                int b = o + 4 + k * 16;
                p[k] = (new Vector3(BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(b)), BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(b + 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(b + 8))), BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(b + 12)));
            }
            q.Add(new QuadroSkel32(t, p));
            o += PorQuadro;
        }
        return (fps, q);
    }
}

/// <summary>O que o Studio recebeu: a pasta, o manifesto, quantos arquivos e o que deu errado.</summary>
public sealed record ResultadoRecebimento(string Pasta, ManifestoCaptura? Manifesto, int Arquivos, long Bytes, List<string> Problemas,
    List<string>? Relatorio = null)
{
    public bool Ok => Manifesto != null && Problemas.Count == 0;
}

/// <summary>
/// O Studio recebe a sessão do celular (item 34, a fase D do ecossistema): só na rede local, pelo servidor do app
/// (a porta <see cref="Porta"/>), com o código de 6 dígitos que a tela do celular mostra. Baixa o manifesto.json e cada
/// arquivo, confere o tamanho e o SHA-256 e só aceita caminhos de dentro da sessão. Os arquivos vão para
/// <c>assets/captura/&lt;sessão&gt;/</c> do projeto.
/// </summary>
public static partial class Recebimento
{
    public const int Porta = 47321;

    /// <summary>O endereço do celular (o IP da tela do app, com ou sem a porta).</summary>
    public static Uri Endereco(string ip)
    {
        string s = ip.Trim();
        if (s.Length == 0) throw new ArgumentException("Digite o IP do celular (aparece na tela do app).", nameof(ip));
        if (!s.Contains(':', StringComparison.Ordinal)) s += ":" + Porta.ToString(CultureInfo.InvariantCulture);
        return new Uri("http://" + s + "/");
    }

    /// <summary>O caminho relativo do manifesto é seguro (sem "..", sem raiz, sem letra de disco)?</summary>
    public static bool CaminhoSeguro(string caminho) =>
        caminho.Length > 0 && !caminho.StartsWith('/') && !caminho.StartsWith('\\') && !caminho.Contains(':', StringComparison.Ordinal)
        && caminho.Split('/', '\\').All(p => p.Length > 0 && p != "." && p != "..");

    public static async Task<ResultadoRecebimento> BaixarAsync(HttpClient http, Uri celular, string codigo, string pastaDestino, IProgress<string>? progresso = null, CancellationToken ct = default)
    {
        var problemas = new List<string>();
        string cod = Uri.EscapeDataString(codigo.Trim());
        ManifestoCaptura man;
        string bruto;
        try
        {
            using HttpResponseMessage r = await http.GetAsync(new Uri(celular, "manifesto.json?codigo=" + cod), ct).ConfigureAwait(false);
            if (r.StatusCode == System.Net.HttpStatusCode.Forbidden)
                return new ResultadoRecebimento(pastaDestino, null, 0, 0, ["o celular recusou o código: confira os 6 dígitos da tela do app"]);
            r.EnsureSuccessStatusCode();
            bruto = await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            man = ManifestoCaptura.Ler(bruto);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException)
        {
            return new ResultadoRecebimento(pastaDestino, null, 0, 0, [$"o manifesto não veio: {e.Message}"]);
        }
        Directory.CreateDirectory(pastaDestino);
        int ok = 0;
        long total = 0;
        var relatorio = new List<string>();
        foreach (ArquivoCaptura a in man.Arquivos)
        {
            if (!CaminhoSeguro(a.Caminho))
            {
                problemas.Add($"{a.Caminho}: caminho fora da sessão; não baixado.");
                continue;
            }
            string destino = Path.GetFullPath(Path.Combine(pastaDestino, a.Caminho.Replace('/', Path.DirectorySeparatorChar)));
            if (!destino.StartsWith(Path.GetFullPath(pastaDestino) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                problemas.Add($"{a.Caminho}: caminho fora da sessão; não gravado.");
                continue;
            }
            progresso?.Report($"Baixando {a.Caminho} ({a.Bytes / 1024} KB)...");
            Uri url = new(celular, "arquivo?codigo=" + cod + "&caminho=" + Uri.EscapeDataString(a.Caminho));
            string? erro = await BaixarConferindoAsync(http, url, a, destino, relatorio, ct).ConfigureAwait(false);
            if (erro != null)
            {
                problemas.Add(erro);
                continue;
            }
            ConferirMidia(destino, a, relatorio, problemas);
            ok++;
            total += a.Bytes;
        }
        // o manifesto como o celular mandou (já conferido acima): os campos que o Studio não usa aqui (a grade do rosto, o
        // Debug_Wireframe_Skin, a altura da pessoa) são do pipeline do PC
        await File.WriteAllTextAsync(Path.Combine(pastaDestino, "manifesto.json"), bruto, ct).ConfigureAwait(false);
        return new ResultadoRecebimento(pastaDestino, man, ok, total, problemas, relatorio);
    }

    /// <summary>
    /// O resumo do esqueleto recebido, depois do filtro 1€ (posição) e do pé travado no chão (itens 36b e 36c; o chão é o
    /// pé mais baixo da sessão, porque o app grava a origem no quadril): quantos
    /// quadros, a duração e quantos quadros tiveram o pé travado. O esqueleto limpo vai para
    /// <c>skeleton_32joints_limpo.skel32</c> ao lado do original.
    /// </summary>
    public static (int Quadros, float Segundos, int Travados) Limpar(string pastaSessao, string arquivoEsqueleto)
    {
        string arq = Path.Combine(pastaSessao, arquivoEsqueleto);
        var (fps, quadros) = Skel32.Ler(File.ReadAllBytes(arq));
        if (quadros.Count == 0) return (0, 0, 0);
        float te = fps > 0 ? 1f / fps : 1f / 15f;
        var filtros = Enumerable.Range(0, 32).Select(_ => new FiltroUmEuroPonto()).ToArray();
        var limpos = new List<Vector3[]>();
        foreach (QuadroSkel32 q in quadros)
            limpos.Add([.. Enumerable.Range(0, 32).Select(k => filtros[k].Filtrar(q.Pontos[k].P, te))]);
        // o app grava o Y para cima com a origem no quadril: o chão é a altura do pé mais baixo da sessão
        float chao = limpos.Min(q => MathF.Min(q[PeTravado.Pernas[0].Pe].Y, q[PeTravado.Pernas[1].Pe].Y));
        var (travados, n) = PeTravado.Aplicar(limpos, new PeTravado.Opcoes(Chao: chao, Te: te));
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("SK32"u8);
        w.Write(1);
        w.Write(quadros.Count);
        w.Write(32);
        w.Write(fps);
        w.Write(new byte[12]);
        for (int i = 0; i < quadros.Count; i++)
        {
            w.Write(quadros[i].T);
            for (int k = 0; k < 32; k++)
            {
                Vector3 p = travados[i][k];
                w.Write(p.X);
                w.Write(p.Y);
                w.Write(p.Z);
                w.Write(quadros[i].Pontos[k].Vis);
            }
        }
        w.Flush();
        File.WriteAllBytes(Path.Combine(pastaSessao, Path.GetFileNameWithoutExtension(arquivoEsqueleto) + "_limpo.skel32"), ms.ToArray());
        return (quadros.Count, quadros[^1].T - quadros[0].T, n);
    }
}
