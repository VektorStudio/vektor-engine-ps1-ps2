using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using SkiaSharp;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um lugar que fica plano numa altura dada (a frente de uma porta, o pátio, o chão de uma casa): o centro (x, z)
/// e o raio em metros e a altura em metros (de 0 à altura do terreno).</summary>
public sealed record Ps2TerrenoPlano(float X, float Z, float Raio, float Altura);

/// <summary>
/// AQ6 (17/11/2026): a praia de um lado do mapa. Lado: "x+", "x-", "z+" ou "z-" (para onde fica o mar); Nivel: a altura da
/// água (a do ps2.mar), em metros; Linha: onde a areia encontra a água, em metros do centro para aquele lado; Largura: a
/// rampa da areia (de Nivel + 0,5 m em terra até a linha); Fundo: quanto o fundo do mar desce abaixo do nível, em metros,
/// ao longo de outra Largura. Desse lado o barranco da borda não sobe (o mar segue até o limite).
/// </summary>
public sealed record Ps2TerrenoPraia(string Lado, float Nivel, float Linha, float Largura, float Fundo);

/// <summary>
/// A receita do terreno por regra (GP1, 16/11/2026; a análise em docs/pesquisas/2026-11-16_geracao_procedural_ps2.md).
/// Os controles são os do lugar, não os números do ruído: os morros, o vale, o barranco no limite do mapa, a estrada
/// abaulada com as valetas, os lugares planos (as portas) e a inclinação máxima. A mesma receita dá sempre a mesma imagem.
/// </summary>
public sealed record Ps2TerrenoReceita
{
    /// <summary>A semente: a mesma dá o mesmo terreno; outra muda os morros.</summary>
    public int Semente { get; init; } = 1;
    /// <summary>O lado da imagem gerada em pixels (o jogo lê com a média bilinear na grade de até 65 pontos).</summary>
    public int LadoImagem { get; init; } = 257;
    /// <summary>A altura do chão comum, em fração da altura máxima (o resto fica para os morros subirem e o vale descer).</summary>
    public float Base { get; init; } = 0.2f;
    /// <summary>O tamanho dos morros, em fração da altura máxima (0 = plano).</summary>
    public float Morros { get; init; } = 0.3f;
    /// <summary>A largura de um morro em metros (morros longos: 20 m ou mais).</summary>
    public float EscalaMorros { get; init; } = 24f;
    /// <summary>As camadas de detalhe do ruído (1 = só os morros grandes; 4 = com as ondulações pequenas).</summary>
    public int Oitavas { get; init; } = 4;
    /// <summary>O quanto cada camada pequena pesa em relação à maior (0,3 = liso; 0,6 = áspero).</summary>
    public float Aspereza { get; init; } = 0.45f;
    /// <summary>O quanto o meio do mapa afunda, em fração da altura máxima (o lugar num vale).</summary>
    public float Vale { get; init; }
    /// <summary>O quanto o chão sobe no limite do mapa, em fração da altura máxima (o barranco até a mata, o morro).</summary>
    public float Barranco { get; init; } = 0.4f;
    /// <summary>A largura da faixa do barranco a partir da borda, em metros.</summary>
    public float LarguraBarranco { get; init; } = 10f;
    /// <summary>Os pontos da estrada [x, z] em metros, na ordem (vazio = sem estrada).</summary>
    public List<float[]> Estrada { get; init; } = [];
    /// <summary>A largura da pista em metros.</summary>
    public float LarguraEstrada { get; init; } = 4f;
    /// <summary>O abaulado: o meio da pista mais alto que as beiradas, em metros.</summary>
    public float Abaulado { get; init; } = 0.08f;
    /// <summary>A fundura da valeta de cada lado, em metros (0 = sem valeta).</summary>
    public float Valeta { get; init; } = 0.25f;
    /// <summary>A largura da valeta, em metros.</summary>
    public float LarguraValeta { get; init; } = 0.8f;
    /// <summary>A estrada sobe e desce seguindo o terreno, suavizada nesta distância em metros (sobe e desce devagar).</summary>
    public float SuavizarEstrada { get; init; } = 16f;
    /// <summary>Os lugares planos (as portas, o pátio): o chão fica na altura dada no raio e volta ao terreno em 3 m.</summary>
    public List<Ps2TerrenoPlano> Planos { get; init; } = [];
    /// <summary>AQ6: a praia (null = sem). Ver <see cref="Ps2TerrenoPraia"/>.</summary>
    public Ps2TerrenoPraia? Praia { get; init; }
    /// <summary>A inclinação máxima entre dois pontos vizinhos da grade do jogo, em graus (o pé sobe sem virar parede).</summary>
    public float InclinacaoMax { get; init; } = 24f;
    /// <summary>GP6: as cores do chão (null = o gerador não mexe na <c>assets/terreno/cor.png</c>). Ver <see cref="Ps2TerrenoCores"/>.</summary>
    public Ps2TerrenoCores? Cores { get; init; }
}

/// <summary>
/// GP6 (20/11/2026): a cor do terreno por regra, gravada na <c>assets/terreno/cor.png</c> junto com o relevo. Cada ponto
/// pega a cor do que ele é: a pista da estrada, a valeta, a areia da praia, o fundo debaixo d'água; no resto, a encosta
/// decide (o plano é grama, a encosta média é terra, a forte é pedra, pela inclinação em relação à máxima pedida). Uma
/// variação pequena pelo ruído da semente tira o chapado. As cores são as do jogo (regra 10): os padrões abaixo são só
/// o ponto de partida (os mesmos da cor pela altura do <see cref="Ps2Terreno.CorDaAltura"/>, mais os da estrada e da
/// praia); cada jogo põe as da filosofia dele. Cores em "#RRGGBB".
/// </summary>
public sealed record Ps2TerrenoCores
{
    public string Grama { get; init; } = "#408C33";
    public string Terra { get; init; } = "#8C6B40";
    public string Pedra { get; init; } = "#B3B3B8";
    public string Estrada { get; init; } = "#5A544C";
    public string Valeta { get; init; } = "#5E4A32";
    public string Areia { get; init; } = "#C2B38C";
    public string Fundo { get; init; } = "#7A6E52";
    /// <summary>O quanto a cor varia pelo ruído (0 = chapado; 0,08 = 8% para mais ou para menos).</summary>
    public float Variacao { get; init; } = 0.08f;
}

/// <summary>A estrada e os lugares planos em texto (o comando e a tela do Studio): "x,z; x,z" e "x,z,raio,altura; ...",
/// em metros, com o ponto como separador decimal.</summary>
public static class Ps2TerrenoTexto
{
    public static List<float[]> Estrada(string texto) =>
        [.. Partes(texto).Select(p => p.Length == 2 ? p : throw new FormatException($"cada ponto da estrada é \"x,z\" ({string.Join(",", p)})"))];

    public static List<Ps2TerrenoPlano> Planos(string texto) =>
        [.. Partes(texto).Select(p => p.Length == 4 ? new Ps2TerrenoPlano(p[0], p[1], p[2], p[3])
            : throw new FormatException($"cada lugar plano é \"x,z,raio,altura\" ({string.Join(",", p)})"))];

    public static string DeEstrada(IEnumerable<float[]> pts) =>
        string.Join("; ", pts.Select(p => string.Join(",", p.Select(N))));

    public static string DePlanos(IEnumerable<Ps2TerrenoPlano> ps) =>
        string.Join("; ", ps.Select(p => $"{N(p.X)},{N(p.Z)},{N(p.Raio)},{N(p.Altura)}"));

    /// <summary>AQ6: a praia em texto: "lado,nivel,linha,largura,fundo" (o lado x+, x-, z+ ou z-).</summary>
    public static Ps2TerrenoPraia Praia(string texto)
    {
        string[] p = texto.Split(',', StringSplitOptions.TrimEntries);
        if (p.Length != 5 || p[0] is not ("x+" or "x-" or "z+" or "z-"))
            throw new FormatException($"a praia é \"lado,nivel,linha,largura,fundo\" com o lado x+, x-, z+ ou z- ({texto})");
        float F(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v
            : throw new FormatException($"\"{s}\" não é um número (use o ponto: 2.5)");
        return new Ps2TerrenoPraia(p[0], F(p[1]), F(p[2]), F(p[3]), F(p[4]));
    }

    /// <summary>DS11 i (20/11/2026): a praia de volta em texto, para a tela do Studio ("" = sem praia).</summary>
    public static string DePraia(Ps2TerrenoPraia? p) =>
        p == null ? "" : $"{p.Lado},{N(p.Nivel)},{N(p.Linha)},{N(p.Largura)},{N(p.Fundo)}";

    private static string N(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static IEnumerable<float[]> Partes(string texto) =>
        texto.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.Split(',', StringSplitOptions.TrimEntries)
                .Select(s => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v
                    : throw new FormatException($"\"{s}\" não é um número (use o ponto: 2.5)")).ToArray());
}

/// <summary>O que o gerador fez, medido na grade que o jogo lê (o <see cref="Ps2Terreno.Ler"/>).</summary>
public sealed record Ps2TerrenoGerado(string Arquivo, float Minimo, float Maximo, float InclinacaoMaxMedida,
    float InclinacaoPedida, string? Anterior, IReadOnlyList<string> Avisos)
{
    /// <summary>A diferença entre o ponto mais baixo e o mais alto da grade, em metros.</summary>
    public float Desnivel => Maximo - Minimo;
    /// <summary>GP6: a cor.png gravada (null sem as cores na receita) e a anterior guardada.</summary>
    public string? Cor { get; init; }
    public string? CorAnterior { get; init; }
}

/// <summary>
/// O terreno do PS2 gerado por regra (GP1, aprovado pelo usuário em 16/11/2026): grava o mesmo
/// <c>assets/terreno/altura.png</c> que o <see cref="Ps2Terreno"/> transforma na grade do jogo (a engine não muda) e a
/// receita em <c>assets/terreno/gerador.json</c> (a semente e as opções: rodar de novo dá o mesmo). A imagem anterior, se
/// houver, vai para <c>altura_anterior_&lt;data&gt;.png</c> (o terreno feito à mão não se perde).
///
/// A conta, em metros e de 0 à altura máxima do projeto:
/// <list type="number">
/// <item>o chão comum (<see cref="Ps2TerrenoReceita.Base"/>) mais os morros: o ruído de gradiente em camadas (fBm),
/// com a semente própria (um hash nosso, não o <see cref="Random"/>: o resultado não muda com a versão do .NET);</item>
/// <item>o vale (o meio afunda) e o barranco (o chão sobe na faixa da borda, com a curva suave);</item>
/// <item>a estrada: a altura do terreno ao longo dela, suavizada, com o abaulado no meio da pista e as valetas dos lados, e
/// a volta ao terreno numa faixa de 3 m;</item>
/// <item>os lugares planos, na altura pedida, com a volta ao terreno em 3 m;</item>
/// <item>a inclinação máxima: os pontos vizinhos que passam do degrau permitido se aproximam, em rodadas (a estrada e os
/// planos ficam presos), até nenhum passar;</item>
/// <item>a imagem em 8 bits (256 níveis: com 8 m de altura, 3 cm por nível) e a medida de volta pela grade do jogo.</item>
/// </list>
/// </summary>
public static class Ps2TerrenoGerador
{
    public const string ArquivoReceita = "gerador.json";
    private const float Transicao = 3f;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    /// <summary>A receita gravada do projeto, ou null.</summary>
    public static Ps2TerrenoReceita? LerReceita(string projectDir)
    {
        string arq = Path.Combine(projectDir, "assets", Ps2Terreno.Pasta, ArquivoReceita);
        if (!File.Exists(arq)) return null;
        try { return JsonSerializer.Deserialize<Ps2TerrenoReceita>(File.ReadAllText(arq), Json); }
        catch (JsonException) { return null; }
    }

    public static string ReceitaJson(Ps2TerrenoReceita r) => JsonSerializer.Serialize(r, Json);

    public static Ps2TerrenoReceita ReceitaDeJson(string json) =>
        JsonSerializer.Deserialize<Ps2TerrenoReceita>(json, Json) ?? throw new InvalidDataException("a receita está vazia");

    /// <summary>As alturas em metros, linha por linha (a linha 0 é −Z, como o <see cref="Ps2Terreno"/> lê), sem gravar.</summary>
    public static float[] Alturas(Ps2TerrenoReceita r, float tamanho, float alto, List<string>? avisos = null) =>
        Alturas(r, tamanho, alto, avisos, null);

    // GP6: o que cada ponto é (para a cor): o chão comum, a pista, a valeta, a areia da praia, o fundo debaixo d'água
    private const byte TipoChao = 0, TipoEstrada = 1, TipoValeta = 2, TipoAreia = 3, TipoFundo = 4;

    private static float[] Alturas(Ps2TerrenoReceita r, float tamanho, float alto, List<string>? avisos, byte[]? tipo)
    {
        int n = Math.Clamp(r.LadoImagem, 17, 1025);
        float px = tamanho / (n - 1);
        var h = new float[n * n];
        var preso = new bool[n * n];
        float X(int i) => (i / (float)(n - 1) - 0.5f) * tamanho;

        // 1. o chão comum e os morros
        int oit = Math.Clamp(r.Oitavas, 1, 8);
        float esc = Math.Max(1f, r.EscalaMorros);
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float x = X(i), z = X(j);
                float f = 0, amp = 1, soma = 0, freq = 1;
                for (int o = 0; o < oit; o++)
                {
                    f += amp * Ruido(x * freq / esc, z * freq / esc, r.Semente + o * 1013);
                    soma += amp;
                    amp *= Math.Clamp(r.Aspereza, 0.05f, 0.95f);
                    freq *= 2;
                }
                h[j * n + i] = (r.Base + r.Morros * (f / soma)) * alto;
            }

        // 2. o vale e o barranco
        float meio = tamanho / 2;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float x = X(i), z = X(j);
                float rr = Math.Min(1f, MathF.Sqrt(x * x + z * z) / meio);
                h[j * n + i] -= r.Vale * alto * (1 - rr * rr);
                float borda = meio - Math.Max(Math.Abs(x), Math.Abs(z));
                if (r.Praia != null && Lado(r.Praia, x, z) > 0) continue; /* do lado do mar o barranco não sobe */
                if (r.LarguraBarranco > 0 && borda < r.LarguraBarranco)
                    h[j * n + i] += r.Barranco * alto * Suave(1 - borda / r.LarguraBarranco);
            }

        // 3. a estrada
        if (r.Estrada.Count >= 2 && r.Estrada.All(p => p.Length >= 2))
            Estrada(r, h, preso, n, tamanho, alto, X, avisos, tipo);
        else if (r.Estrada.Count == 1) avisos?.Add("A estrada precisa de pelo menos 2 pontos: ficou de fora.");

        // 3b. a praia (AQ6): em terra, a areia desce na rampa até um pouco acima da água; depois da linha, o fundo desce
        if (r.Praia is { } pr)
        {
            float larg = Math.Max(1f, pr.Largura), seco = Math.Clamp(pr.Nivel + 0.5f, 0, alto), fundo = Math.Clamp(pr.Nivel - pr.Fundo, 0, alto);
            if (pr.Nivel - pr.Fundo < 0) avisos?.Add($"O fundo do mar da praia ({pr.Nivel - pr.Fundo:0.##} m) ficou abaixo de 0: vai em 0.");
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float s = Lado(pr, X(i), X(j)) - pr.Linha; // > 0: do lado do mar, depois da linha
                    ref float hh = ref h[j * n + i];
                    if (s > 0)
                    {
                        float t = Suave(Math.Min(1f, s / larg));
                        hh = (pr.Nivel - 0.05f) + (fundo - (pr.Nivel - 0.05f)) * t;
                        if (tipo != null) tipo[j * n + i] = TipoFundo;
                    }
                    else if (s > -larg)
                    {
                        float t = Suave(1f + s / larg); // 0 no começo da rampa, 1 na linha
                        float alvo = seco + (pr.Nivel - 0.05f - seco) * t;
                        hh += (alvo - hh) * t; // do chão de sempre (no começo) até a areia que encosta na água (na linha)
                        if (tipo != null && t > 0.35f) tipo[j * n + i] = TipoAreia;
                    }
                }
        }

        // 4. os lugares planos
        foreach (Ps2TerrenoPlano p in r.Planos)
        {
            float alvo = Math.Clamp(p.Altura, 0, alto);
            if (alvo != p.Altura) avisos?.Add($"O lugar plano em ({p.X:0.#}, {p.Z:0.#}) pediu {p.Altura:0.##} m: vai em {alvo:0.##} m (de 0 a {alto:0.#}).");
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float d = MathF.Sqrt((X(i) - p.X) * (X(i) - p.X) + (X(j) - p.Z) * (X(j) - p.Z));
                    if (d <= p.Raio) { h[j * n + i] = alvo; preso[j * n + i] = true; }
                    else if (d < p.Raio + Transicao)
                    {
                        float t = Suave((d - p.Raio) / Transicao);
                        h[j * n + i] = alvo + (h[j * n + i] - alvo) * t;
                    }
                }
        }

        for (int k = 0; k < h.Length; k++) h[k] = Math.Clamp(h[k], 0, alto);

        // 5. a inclinação máxima, com a folga do arredondamento: a imagem tem 256 níveis (com 8 m, 3,1 cm cada) e o jogo
        // arredonda de novo ao ler (a média bilinear em byte); entre dois pontos vizinhos da grade mais fina do jogo (65
        // pontos) isso soma até 2 níveis. Medido: com a folga fixa de 8%, o pedido de 15° saía 17,4°.
        float graus = Math.Clamp(r.InclinacaoMax, 1f, 80f);
        float celulaJogo = tamanho / (Ps2Terreno.LadoMax - 1);
        float tanUtil = Math.Max(0.02f, MathF.Tan(graus * MathF.PI / 180f) - 2f * (alto / 255f) / celulaJogo);
        float degrau = tanUtil * px;
        Limitar(h, preso, n, degrau, degrau * 1.41421356f);
        return h;
    }

    /// <summary>Gera, grava a imagem e a receita no projeto e mede o resultado pela grade do jogo.</summary>
    public static Ps2TerrenoGerado Gerar(string projectDir, Ps2TerrenoReceita r)
    {
        Ps2ProjetoInfo info = Ps2Projeto.Info(projectDir) ?? new Ps2ProjetoInfo();
        float tamanho = info.TerrenoTamanho > 0 ? info.TerrenoTamanho : 64f, alto = info.TerrenoAltura > 0 ? info.TerrenoAltura : 8f;
        var avisos = new List<string>();
        int ladoImg = Math.Clamp(r.LadoImagem, 17, 1025);
        byte[]? tipo = r.Cores != null ? new byte[ladoImg * ladoImg] : null;
        float[] h = Alturas(r, tamanho, alto, avisos, tipo);
        int n = (int)Math.Round(Math.Sqrt(h.Length));
        string pasta = Path.Combine(projectDir, "assets", Ps2Terreno.Pasta);
        Directory.CreateDirectory(pasta);
        string arq = Path.Combine(pasta, Ps2Terreno.ArquivoAltura);
        string? anterior = null;
        if (File.Exists(arq))
        {
            anterior = Path.Combine(pasta, $"altura_anterior_{DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.png");
            File.Copy(arq, anterior, overwrite: true);
        }
        using (var bmp = new SKBitmap(new SKImageInfo(n, n, SKColorType.Gray8, SKAlphaType.Opaque)))
        {
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    byte v = (byte)Math.Clamp((int)MathF.Round(h[j * n + i] / alto * 255f), 0, 255);
                    bmp.SetPixel(i, j, new SKColor(v, v, v));
                }
            using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(arq, png.ToArray());
        }
        string? corArq = null, corAnterior = null;
        if (r.Cores != null && tipo != null)
        {
            SKColor[] cores = Cores(r, h, tipo, n, tamanho / (n - 1), avisos);
            corArq = Path.Combine(pasta, Ps2Terreno.ArquivoCor);
            if (File.Exists(corArq))
            {
                corAnterior = Path.Combine(pasta, $"cor_anterior_{DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.png");
                File.Copy(corArq, corAnterior, overwrite: true);
            }
            using var bmp = new SKBitmap(new SKImageInfo(n, n, SKColorType.Rgba8888, SKAlphaType.Opaque));
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++) bmp.SetPixel(i, j, cores[j * n + i]);
            using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(corArq, png.ToArray());
        }
        File.WriteAllText(Path.Combine(pasta, ArquivoReceita), ReceitaJson(r));
        var problemas = new List<string>();
        Ps2TerrenoDados d = Ps2Terreno.Ler(projectDir, problemas) ?? throw new InvalidDataException("o terreno gerado não abriu: " + string.Join("; ", problemas));
        (float min, float max, float incl) = Medir(d);
        avisos.AddRange(problemas);
        if (incl > r.InclinacaoMax + 1.5f)
            avisos.Add($"A inclinação medida na grade do jogo ({incl:0.#}°) passou da pedida ({r.InclinacaoMax:0.#}°): diminua os morros, o barranco ou a fundura da valeta.");
        return new Ps2TerrenoGerado(arq, min, max, incl, r.InclinacaoMax, anterior, avisos) { Cor = corArq, CorAnterior = corAnterior };
    }

    /// <summary>GP6: a cor de cada ponto da imagem (ver <see cref="Ps2TerrenoCores"/>). A inclinação é a do ponto com os
    /// vizinhos (a maior das duas direções), comparada com a máxima pedida: até 35% dela é grama, até 75% vira terra,
    /// depois pedra, com a passagem suave.</summary>
    private static SKColor[] Cores(Ps2TerrenoReceita r, float[] h, byte[] tipo, int n, float px, List<string> avisos)
    {
        Ps2TerrenoCores c = r.Cores!;
        System.Numerics.Vector3 Cor(string hex, string nome)
        {
            if (SKColor.TryParse(hex, out SKColor k)) return new(k.Red / 255f, k.Green / 255f, k.Blue / 255f);
            avisos.Add($"A cor \"{nome}\" do terreno ({hex}) não é #RRGGBB: vai cinza.");
            return new(0.5f, 0.5f, 0.5f);
        }
        var grama = Cor(c.Grama, "grama");
        var terra = Cor(c.Terra, "terra");
        var pedra = Cor(c.Pedra, "pedra");
        var estrada = Cor(c.Estrada, "estrada");
        var valeta = Cor(c.Valeta, "valeta");
        var areia = Cor(c.Areia, "areia");
        var fundo = Cor(c.Fundo, "fundo");
        float tanMax = MathF.Tan(Math.Clamp(r.InclinacaoMax, 1f, 80f) * MathF.PI / 180f);
        float varia = Math.Clamp(c.Variacao, 0f, 0.5f);
        var saida = new SKColor[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int k = j * n + i;
                float A(int a, int b) => h[Math.Clamp(b, 0, n - 1) * n + Math.Clamp(a, 0, n - 1)];
                float tx = Math.Abs(A(i + 1, j) - A(i - 1, j)) / (2 * px), tz = Math.Abs(A(i, j + 1) - A(i, j - 1)) / (2 * px);
                float t = Math.Max(tx, tz) / tanMax; // 0 = plano, 1 = a inclinação máxima
                System.Numerics.Vector3 v = tipo[k] switch
                {
                    TipoEstrada => estrada,
                    TipoValeta => valeta,
                    TipoAreia => areia,
                    TipoFundo => fundo,
                    _ => t < 0.35f ? grama
                        : t < 0.55f ? System.Numerics.Vector3.Lerp(grama, terra, Suave((t - 0.35f) / 0.2f))
                        : t < 0.75f ? terra
                        : System.Numerics.Vector3.Lerp(terra, pedra, Suave(Math.Min(1f, (t - 0.75f) / 0.2f))),
                };
                float f = 1f + varia * Ruido(i * px / 3f, j * px / 3f, r.Semente + 7919);
                v = System.Numerics.Vector3.Clamp(v * f, System.Numerics.Vector3.Zero, System.Numerics.Vector3.One);
                saida[k] = new SKColor((byte)MathF.Round(v.X * 255), (byte)MathF.Round(v.Y * 255), (byte)MathF.Round(v.Z * 255));
            }
        return saida;
    }

    /// <summary>O mais baixo, o mais alto e a maior inclinação (em graus) entre pontos vizinhos da grade do jogo, nas duas
    /// direções e na diagonal que o jogo desenha (do canto (x0, z0) ao (x1, z1)).</summary>
    public static (float Minimo, float Maximo, float Inclinacao) Medir(Ps2TerrenoDados d)
    {
        int n = d.Lado;
        float c = d.Tamanho / (n - 1), maxTan = 0;
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                float a = d.Altura[z * n + x];
                if (x + 1 < n) maxTan = Math.Max(maxTan, Math.Abs(d.Altura[z * n + x + 1] - a) / c);
                if (z + 1 < n) maxTan = Math.Max(maxTan, Math.Abs(d.Altura[(z + 1) * n + x] - a) / c);
                if (x + 1 < n && z + 1 < n) maxTan = Math.Max(maxTan, Math.Abs(d.Altura[(z + 1) * n + x + 1] - a) / (c * 1.41421356f));
            }
        return (d.Altura.Min(), d.Altura.Max(), MathF.Atan(maxTan) * 180f / MathF.PI);
    }

    // ------------------------------------------------------------------------------------------------ a estrada
    private static void Estrada(Ps2TerrenoReceita r, float[] h, bool[] preso, int n, float tamanho, float alto,
        Func<int, float> X, List<string>? avisos, byte[]? tipo)
    {
        // a linha da estrada em pontos a cada 0,5 m, com a altura do terreno embaixo, suavizada ao longo dela
        var pts = new List<(float X, float Z)>();
        for (int s = 0; s + 1 < r.Estrada.Count; s++)
        {
            float x0 = r.Estrada[s][0], z0 = r.Estrada[s][1], x1 = r.Estrada[s + 1][0], z1 = r.Estrada[s + 1][1];
            float len = MathF.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
            int k = Math.Max(1, (int)(len / 0.5f));
            for (int t = 0; t < k; t++) pts.Add((x0 + (x1 - x0) * t / k, z0 + (z1 - z0) * t / k));
        }
        pts.Add((r.Estrada[^1][0], r.Estrada[^1][1]));
        float meio = tamanho / 2;
        if (pts.Any(p => Math.Abs(p.X) > meio || Math.Abs(p.Z) > meio))
            avisos?.Add("Parte da estrada passa fora do terreno: o que sai do mapa fica de fora.");
        var alt = pts.Select(p => AmostraM(h, n, tamanho, p.X, p.Z)).ToArray();
        int janela = Math.Max(1, (int)(Math.Max(0.5f, r.SuavizarEstrada) / 0.5f / 2));
        var suave = new float[alt.Length];
        for (int i = 0; i < alt.Length; i++)
        {
            int a = Math.Max(0, i - janela), b = Math.Min(alt.Length - 1, i + janela);
            float soma = 0;
            for (int k = a; k <= b; k++) soma += alt[k];
            suave[i] = soma / (b - a + 1);
        }
        float w = Math.Max(0.5f, r.LarguraEstrada / 2), lv = Math.Max(0f, r.LarguraValeta), fim = w + lv + Transicao;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float x = X(i), z = X(j);
                // o ponto da estrada mais perto (pelos segmentos de 0,5 m)
                float melhor = float.MaxValue, alvo = 0;
                for (int k = 0; k + 1 < pts.Count; k++)
                {
                    (float ax, float az) = pts[k];
                    (float bx, float bz) = pts[k + 1];
                    float dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
                    float t = l2 > 0 ? Math.Clamp(((x - ax) * dx + (z - az) * dz) / l2, 0, 1) : 0;
                    float px = ax + dx * t - x, pz = az + dz * t - z, d2 = px * px + pz * pz;
                    if (d2 < melhor) { melhor = d2; alvo = suave[k] + (suave[k + 1] - suave[k]) * t; }
                }
                float d = MathF.Sqrt(melhor);
                if (d >= fim) continue;
                int idx = j * n + i;
                float valetaFundo = Math.Max(0, alvo - r.Valeta);
                if (d <= w)
                {
                    float s = d / w;
                    h[idx] = Math.Min(alto, alvo + r.Abaulado * (1 - s * s));
                    preso[idx] = true;
                    if (tipo != null) tipo[idx] = TipoEstrada;
                }
                else if (d <= w + lv)
                {
                    float s = (d - w) / Math.Max(0.01f, lv);
                    h[idx] = alvo - (alvo - valetaFundo) * MathF.Sin(s * MathF.PI);
                    preso[idx] = true;
                    if (tipo != null) tipo[idx] = TipoValeta;
                }
                else
                {
                    float t = Suave((d - w - lv) / Transicao);
                    h[idx] = alvo + (h[idx] - alvo) * t;
                }
            }
    }

    // ------------------------------------------------------------------------------------------------ a inclinação
    private static void Limitar(float[] h, bool[] preso, int n, float degrau, float degrauDiag)
    {
        for (int rodada = 0; rodada < 400; rodada++)
        {
            bool mudou = false;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    mudou |= Par(h, preso, j * n + i, i + 1 < n ? j * n + i + 1 : -1, degrau);
                    mudou |= Par(h, preso, j * n + i, j + 1 < n ? (j + 1) * n + i : -1, degrau);
                    mudou |= Par(h, preso, j * n + i, i + 1 < n && j + 1 < n ? (j + 1) * n + i + 1 : -1, degrauDiag);
                    mudou |= Par(h, preso, j * n + i, i > 0 && j + 1 < n ? (j + 1) * n + i - 1 : -1, degrauDiag);
                }
            if (!mudou) return;
        }
    }

    private static bool Par(float[] h, bool[] preso, int a, int b, float max)
    {
        if (b < 0) return false;
        float d = h[b] - h[a];
        if (Math.Abs(d) <= max + 1e-5f) return false;
        float sobra = Math.Abs(d) - max, sinal = Math.Sign(d);
        if (preso[a] && preso[b]) return false;
        if (preso[a]) h[b] -= sinal * sobra;
        else if (preso[b]) h[a] += sinal * sobra;
        else { h[a] += sinal * sobra / 2; h[b] -= sinal * sobra / 2; }
        return true;
    }

    // ------------------------------------------------------------------------------------------------ o ruído
    /// <summary>O ruído de gradiente 2D (o de Perlin), de −1 a 1 mais ou menos, com o hash próprio pela semente.</summary>
    public static float Ruido(float x, float y, int semente)
    {
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = x - x0, fy = y - y0;
        float G(int ix, int iy, float dx, float dy)
        {
            uint hh = Hash(ix, iy, semente);
            float ang = hh / 4294967296f * MathF.Tau;
            return MathF.Cos(ang) * dx + MathF.Sin(ang) * dy;
        }
        float u = Fade(fx), v = Fade(fy);
        float a = G(x0, y0, fx, fy), b = G(x0 + 1, y0, fx - 1, fy), c = G(x0, y0 + 1, fx, fy - 1), d = G(x0 + 1, y0 + 1, fx - 1, fy - 1);
        float ab = a + (b - a) * u, cd = c + (d - c) * u;
        return (ab + (cd - ab) * v) * 1.41421356f;
    }

    private static uint Hash(int x, int y, int s)
    {
        unchecked
        {
            uint h = (uint)x * 0x8DA6B343u ^ (uint)y * 0xD8163841u ^ (uint)s * 0xCB1AB31Fu;
            h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
            return h;
        }
    }

    private static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);
    private static float Suave(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>AQ6: a distância do centro para o lado do mar da praia (positiva desse lado).</summary>
    private static float Lado(Ps2TerrenoPraia p, float x, float z) => p.Lado switch
    {
        "x-" => -x,
        "z+" => z,
        "z-" => -z,
        _ => x,
    };

    /// <summary>A altura em (x, z) metros, bilinear, na grade da imagem (para a estrada seguir o terreno).</summary>
    private static float AmostraM(float[] h, int n, float tamanho, float x, float z)
    {
        float fx = Math.Clamp((x / tamanho + 0.5f) * (n - 1), 0, n - 1), fz = Math.Clamp((z / tamanho + 0.5f) * (n - 1), 0, n - 1);
        int x0 = Math.Min((int)fx, n - 2), z0 = Math.Min((int)fz, n - 2);
        float ax = fx - x0, az = fz - z0;
        float a = h[z0 * n + x0], b = h[z0 * n + x0 + 1], c = h[(z0 + 1) * n + x0], d = h[(z0 + 1) * n + x0 + 1];
        return (a * (1 - ax) + b * ax) * (1 - az) + (c * (1 - ax) + d * ax) * az;
    }
}
