using System.Globalization;
using Ps1Engine.Core.Producao;

namespace Ps1Engine.Core.Ps2;

/// <summary>O resultado de uma textura por regra: a textura, a folha 2 x 2 (para ver a emenda), a receita e a mensagem.</summary>
public sealed record Ps2TexturaGerada(bool Ok, string? Arquivo, string? Folha, string? Receita, string Mensagem);

/// <summary>
/// GP8 (20/11/2026): as texturas do PS2 por regra (o GP5, <c>tools/texturas_ps2.py</c>) pelo Studio. Roda o gerador no
/// Python da Produção IA (o numpy e o Pillow já estão nele) e grava em <c>assets/texturas_regra</c> do projeto: a textura
/// com a paleta (16 ou 256 cores, sem pontilhado), a folha 2 x 2 (a regra 11: a emenda aparece ou não) e a receita (a
/// regra 8: o que foi gerado e como refazer). A textura fica fora do jogo até o usuário aprovar (as regras 6 e 11): o
/// Studio mostra a folha para ele olhar.
/// </summary>
public sealed class Ps2TexturasRegra
{
    public const string Pasta = "texturas_regra";

    /// <summary>Os materiais do gerador (os do MATERIAIS do texturas_ps2.py), com o que cada um é.</summary>
    public static IReadOnlyList<(string Nome, string Descricao)> Materiais { get; } =
    [
        ("terra", "terra batida com manchas"),
        ("cascalho", "pedrinhas soltas"),
        ("asfalto", "asfalto gasto com grão fino"),
        ("musgo", "musgo sobre pedra"),
        ("madeira", "tábuas com veio"),
        ("ferrugem", "metal enferrujado em placas"),
        ("concreto", "concreto com poros"),
        ("grama", "grama rala com falhas de terra"),
        ("areia", "areia da praia com ondinhas"),
    ];

    private readonly string _repo;
    private readonly IaFerramentas _ia;
    private readonly IIaExecutor _x;

    public Ps2TexturasRegra(string repoRoot, IIaExecutor executor)
    {
        _repo = repoRoot;
        _ia = IaFerramentas.DoRepositorio(repoRoot);
        _x = executor;
    }

    public string Gerador => Path.Combine(_repo, "tools", "texturas_ps2.py");

    /// <summary>O que falta para gerar; vazio = pronto.</summary>
    public List<string> Falta()
    {
        var r = new List<string>();
        if (!File.Exists(_ia.Python)) r.Add("o Python da Produção IA (tools/ia/py: sh tools/ia_workers/instalar.sh)");
        if (!File.Exists(Gerador)) r.Add("o gerador tools/texturas_ps2.py");
        return r;
    }

    /// <summary>Gera a textura. <paramref name="cores"/>: a rampa do escuro para o claro em "#rrggbb" (as do jogo; null =
    /// as do material).</summary>
    public async Task<Ps2TexturaGerada> GerarAsync(string projectDir, string material, int lado = 128, int bits = 8, int semente = 1,
        IReadOnlyList<string>? cores = null, CancellationToken ct = default)
    {
        List<string> falta = Falta();
        if (falta.Count > 0) return new Ps2TexturaGerada(false, null, null, null, "Falta: " + string.Join("; ", falta) + ".");
        if (!Materiais.Any(m => m.Nome == material)) return new Ps2TexturaGerada(false, null, null, null, $"O material \"{material}\" não existe.");
        if (lado is not (64 or 128 or 256)) return new Ps2TexturaGerada(false, null, null, null, "O lado é 64, 128 ou 256.");
        if (bits is not (4 or 8)) return new Ps2TexturaGerada(false, null, null, null, "Os bits são 4 (16 cores) ou 8 (256 cores).");
        if (cores is { Count: > 0 } && cores.Any(c => c.Length != 7 || c[0] != '#' || !int.TryParse(c[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)))
            return new Ps2TexturaGerada(false, null, null, null, "As cores são \"#rrggbb\", do escuro para o claro.");
        string saida = Path.Combine(projectDir, "assets", Pasta);
        Directory.CreateDirectory(saida);
        string I(int v) => v.ToString(CultureInfo.InvariantCulture);
        var args = new List<string> { Gerador, material, "--saida", saida, "--lado", I(lado), "--bits", I(bits), "--semente", I(semente) };
        if (cores is { Count: > 0 }) { args.Add("--cores"); args.Add(string.Join(",", cores)); }
        IaExecucao r = await _x.RodarAsync(_ia.Python, args, new Dictionary<string, string>(), TimeSpan.FromMinutes(2), ct).ConfigureAwait(false);
        string baseNome = Path.Combine(saida, $"{material}_{lado}_{bits}b_s{semente}");
        string png = baseNome + ".png", folha = baseNome + "_lado_a_lado.png", receita = baseNome + "_receita.json";
        string linha = r.Texto.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "";
        if (!File.Exists(png) || !File.Exists(folha))
            return new Ps2TexturaGerada(false, null, null, null, r.Estourou ? "O gerador passou de 2 minutos."
                : (r.Erros.Trim().Length > 0 ? r.Erros.Trim() : "O gerador não gravou a textura."));
        // a linha do gerador: "OK <arquivo>: N cores, emenda x A y B (até 1,6)" ou "EMENDA APARECE ..."
        bool emendaOk = linha.StartsWith("OK ", StringComparison.Ordinal);
        int dois = linha.IndexOf(": ", StringComparison.Ordinal);
        string medida = dois >= 0 ? linha[(dois + 2)..] : linha;
        return new Ps2TexturaGerada(emendaOk, png, folha, File.Exists(receita) ? receita : null,
            (emendaOk ? "A emenda não aparece" : "A EMENDA APARECE (gere com outra semente)") + $": {medida}. A textura fica em assets/{Pasta} até você aprovar.");
    }
}
