using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Core.Producao;

/// <summary>Uma fala do objeto: o texto e, depois da etapa Áudio, os arquivos de voz.</summary>
public sealed class IaFala
{
    public string Id { get; set; } = "";
    public string Texto { get; set; } = "";

    /// <summary>A voz no PS1 (VAG mono na taxa retrô), relativa à pasta do objeto; vazio = ainda sem voz.</summary>
    public string Vag { get; set; } = "";

    /// <summary>A mesma voz em WAV (mono, taxa retrô), para ouvir no Studio.</summary>
    public string Wav { get; set; } = "";

    public double Segundos { get; set; }
}

/// <summary>
/// A ficha do objeto (<c>assets/ia/&lt;objeto&gt;/objeto.json</c>): o pedido, o que a Ideação criou e os arquivos de
/// cada etapa (relativos à pasta). É o que liga as etapas da esteira e o que a Montagem usa.
/// </summary>
public sealed class IaObjeto
{
    public const string FileName = "objeto.json";

    public int Versao { get; set; } = 1;
    public string Pedido { get; set; } = "";
    public string Pasta { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Descricao { get; set; } = "";
    public string PromptImagem { get; set; } = "";
    public string Material { get; set; } = "";
    public List<IaFala> Falas { get; set; } = [];
    public int Semente { get; set; } = 7;
    public string Voz { get; set; } = "pf_dora";

    /// <summary>O tipo (<see cref="IaTipo"/>): decide a medida, o limite de faces, a textura e o jeito de modelar.</summary>
    public string Tipo { get; set; } = nameof(IaTipo.Objeto);

    /// <summary>A medida em metros: a altura (objeto, porta, personagem) ou o maior lado (chave, item, arma).</summary>
    public float AlturaMetros { get; set; } = 1f;

    /// <summary>Personagem e monstro: o personagem pronto que dá o corpo e as animações.</summary>
    public string Esqueleto { get; set; } = "";

    /// <summary>Pontilhado ordenado na textura (mais tons com as 16 cores).</summary>
    public bool Pontilhado { get; set; }

    /// <summary>
    /// PS1: a textura com 128 px de lado no lugar do lado do tipo (B6, 26/10): mais detalhe para paredes, portas e móveis
    /// grandes; continua com 16 cores (4 bits), e ocupa 4 vezes a VRAM de uma de 64. O PS2 já usa 128 ou 256.
    /// </summary>
    public bool Textura128 { get; set; }

    /// <summary>
    /// PS2 (item 8 do documento mestre; a decisão do usuário em 17/10: só para objetos parados): o objeto não se ilumina
    /// pela luz do jogo nem troca de nível de detalhe; os lotes da VU1 dele vão prontos no PACOTE.BIN (a engine só põe a
    /// matriz e manda). Os outros objetos seguem montados ao carregar.
    /// </summary>
    public bool LotePronto { get; set; }

    /// <summary>
    /// PS2 (F24, 04/12/2026): a textura ganha os mipmaps (até 3 níveis, feitos pela engine ao carregar) e o GS escolhe o
    /// nível pela distância. Para o chão e as paredes vistos de longe (sem eles a textura cintila ao longe).
    /// </summary>
    public bool Mipmap { get; set; }

    /// <summary>
    /// HE4 (28/11/2026): a transparência da textura no PS2. "" = opaca (o alfa da imagem é ignorado, como antes);
    /// "recorte" = o pixel com alfa abaixo da metade vira buraco (folhas, grades); "mistura" = o alfa da imagem mistura com
    /// o fundo (vidro), desenhado depois do opaco. Pede a imagem já quadrada (lado potência de 2) e com até 256 cores.
    /// </summary>
    public string Transparencia { get; set; } = "";

    [JsonIgnore]
    public IaTipoRegra Regra => IaTipos.Regra(Enum.TryParse(Tipo, out IaTipo t) ? t : IaTipo.Objeto);

    public string Imagem { get; set; } = "";
    public string Icone { get; set; } = "";
    public string Textura { get; set; } = "";
    public string Malha { get; set; } = "";

    /// <summary>
    /// HL2 (20/11/2026, docs/ps2/HL2_PROMPT_MESTRE.md, regra 2): o eixo de cima da malha .obj. Vazio ou "y_baixo" = o espaço
    /// do Studio do PS1 (Y para baixo), o de toda a esteira; "y_cima" = Y para cima (o OBJ comum e os assets convertidos
    /// pelo tools/hl2). A leitura (<see cref="IaOrquestrador.LerMalhaDoObjeto"/>) leva ao espaço do Studio uma vez só,
    /// virando o Y e trocando a ordem das faces juntos. Vale só para a malha .obj: o modelo.bin está sempre no espaço do
    /// Studio. Quem grava uma malha.obj nova (a esteira) grava no espaço do Studio e zera o eixo.
    /// </summary>
    public string Eixo { get; set; } = "";

    /// <summary>A malha de antes do UV (item 49g; vazio = não teve): o "voltar" usa.</summary>
    public string MalhaOriginal { get; set; } = "";
    public int Faces { get; set; }

    /// <summary>Quem fez a malha: "triposr" (cores por vértice), "sf3d" (UV e textura assada) ou "hunyuan" (a forma do
    /// Hunyuan3D-2mini com a cor da imagem); vazio = antes disso.</summary>
    public string MotorModelagem { get; set; } = "";

    /// <summary>O personagem por IA do PS2 (<see cref="IaModelagem.IaEsqueleto"/>): o .glb com o esqueleto e as animações; vazio = não tem.</summary>
    public string Personagem { get; set; } = "";

    /// <summary>O personagem por IA: os ossos, as animações e como o esqueleto foi ajustado à malha.</summary>
    public int Ossos { get; set; }

    public List<string> Animacoes { get; set; } = [];
    public string Ajuste { get; set; } = "";

    /// <summary>Nome da textura na biblioteca do projeto (depois da Montagem).</summary>
    public string TexturaNoProjeto { get; set; } = "";

    public List<string> Etapas { get; set; } = [];

    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static IaObjeto Load(string folder) =>
        JsonSerializer.Deserialize<IaObjeto>(File.ReadAllText(Path.Combine(folder, FileName)), Json) ?? throw new InvalidDataException("objeto.json vazio.");

    public void Save(string folder) => File.WriteAllText(Path.Combine(folder, FileName), JsonSerializer.Serialize(this, Json));

    public void Marcar(IaEtapa e)
    {
        string n = e.ToString();
        if (!Etapas.Contains(n)) Etapas.Add(n);
    }

    public bool Feita(IaEtapa e) => Etapas.Contains(e.ToString());
}

/// <summary>Erro de uma etapa, com a mensagem para a pessoa (o que deu errado e o que fazer).</summary>
public sealed class IaException(string mensagem) : Exception(mensagem);

/// <summary>
/// O orquestrador da Produção IA: roda cada etapa da esteira chamando a IA dela (um processo à parte, ver
/// <see cref="IaFerramentas"/>) e passa o resultado pelo <see cref="IaPosProcesso"/>, que garante as regras do PS1.
/// Tudo fica em <c>projects/&lt;jogo&gt;/assets/ia/&lt;objeto&gt;/</c>:
/// <list type="bullet">
/// <item><b>Ideação</b>: nome, descrição, o pedido de imagem (em inglês, para o FLUX), o material e até 3 falas;</item>
/// <item><b>Imagens</b>: a imagem do objeto (fundo branco), o ícone 32×32 e a textura pixelada no lado e nas cores do
/// console (PS1: 64×64 de 16 cores; PS2: 128 ou 256 de 256 cores, ver <see cref="IaPerfil"/>);</item>
/// <item><b>Modelagem</b>: a malha 3D da imagem, no limite de faces do tipo e do console, de pé no chão, com a cor de cada face;</item>
/// <item><b>Áudio</b>: a voz de cada fala, mono, na taxa do console (PS1 11025 Hz, PS2 24000 Hz), em WAV e VAG;</item>
/// <item><b>Montagem</b>: a textura vai para a biblioteca do projeto e o objeto (malha + textura) para a cena.</item>
/// </list>
/// Uma etapa que falha diz o porquê e não apaga o que as outras já fizeram; cada uma pode ser refeita sozinha.
/// </summary>
public sealed class IaOrquestrador
{
    private readonly IaFerramentas _f;
    private readonly IIaExecutor _x;

    public string ProjectDir { get; }

    /// <summary>Os limites do console do projeto (PS1 ou PS2), escolhidos pela marca do projeto; ver <see cref="IaPerfil"/>.</summary>
    public IaPerfil Perfil { get; set; }

    /// <summary>A regra do tipo do objeto nos limites do console do projeto.</summary>
    public IaTipoRegra RegraDe(IaObjeto o)
    {
        IaTipoRegra r = Perfil.Regra(o.Regra.Tipo);
        return o.Textura128 && !Perfil.EhPs2 && r.TexturaLado < 128 ? r with { TexturaLado = 128 } : r;
    }

    /// <summary>Limite de tempo por chamada de IA (a modelagem no processador é a mais lenta).</summary>
    public TimeSpan Limite { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Limite de uma rodada do Hunyuan3D-2mini (DT-140): medida na RX 9060 XT em ~2 a 3 min com a atenção que economiza
    /// memória da AMD ligada; o limite fica folgado porque a 1ª rodada numa máquina compila os núcleos da placa.
    /// </summary>
    public TimeSpan LimiteHunyuan { get; set; } = TimeSpan.FromMinutes(45);

    /// <summary>Recebe onde cada etapa está (a fração feita e o que a IA faz), para o cronômetro da aba.</summary>
    public IProgress<IaProgresso>? Progresso { get; set; }

    /// <summary>Os tempos desta máquina (o cronômetro aprende com eles); null = não registra.</summary>
    public IaTempos? Tempos { get; set; }

    private double _ultimaFracao;

    /// <summary>Avisa o progresso; dentro da etapa a fração só anda para a frente.</summary>
    private void Avisar(IaEtapa e, double f, string m)
    {
        _ultimaFracao = f <= 0 ? 0 : Math.Max(_ultimaFracao, Math.Clamp(f, 0, 1));
        Progresso?.Report(new IaProgresso(e, _ultimaFracao, m));
    }

    /// <summary>A linha da IA vira progresso da etapa: a fração dela vai para o pedaço [inicio, inicio + parte].</summary>
    private Action<string> Linhas(IaEtapa e, double inicio, double parte) => l =>
    {
        if (IaTempos.LerLinha(l) is not { } p) return;
        if (p.Fracao is { } fr) Avisar(e, inicio + parte * fr, p.Texto);
        else Avisar(e, _ultimaFracao, p.Texto);
    };

    public IaOrquestrador(string projectDir, IaFerramentas ferramentas, IIaExecutor executor)
    {
        ProjectDir = projectDir;
        Perfil = IaPerfil.Do(projectDir);
        _f = ferramentas;
        _x = executor;
    }

    public static string PastaIa(string projectDir) => Path.Combine(projectDir, "assets", "ia");

    public string PastaDo(IaObjeto o) => Path.Combine(PastaIa(ProjectDir), o.Pasta);

    /// <summary>Os objetos já produzidos neste projeto (as pastas com objeto.json).</summary>
    public List<IaObjeto> Objetos()
    {
        string root = PastaIa(ProjectDir);
        if (!Directory.Exists(root)) return [];
        var list = new List<IaObjeto>();
        foreach (string d in Directory.GetDirectories(root).Order(StringComparer.Ordinal))
        {
            if (!File.Exists(Path.Combine(d, IaObjeto.FileName))) continue;
            try
            {
                list.Add(IaObjeto.Load(d));
            }
            catch (JsonException)
            {
                // ficha quebrada: fica de fora da lista (a pasta continua lá)
            }
        }
        return list;
    }

    /// <summary>Nome de pasta a partir do nome do objeto: minúsculas sem acento, números e "_" (até 24).</summary>
    public static string Slug(string nome)
    {
        var sb = new StringBuilder();
        foreach (char ch in nome.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9') sb.Append(ch);
            else if ((ch == ' ' || ch == '-' || ch == '_') && sb.Length > 0 && sb[^1] != '_') sb.Append('_');
        }
        string s = sb.ToString().Trim('_');
        if (s.Length > 24) s = s[..24].TrimEnd('_');
        return s.Length == 0 ? "objeto" : s;
    }

    private async Task<IaExecucao> Rodar(string programa, List<string> args, CancellationToken ct, IReadOnlyDictionary<string, string>? env = null, Action<string>? linha = null,
        TimeSpan? limite = null)
    {
        TimeSpan lim = limite ?? Limite;
        IaExecucao r = await _x.RodarAsync(programa, args, env, lim, ct, linha).ConfigureAwait(false);
        if (r.Estourou) throw new IaException($"{Path.GetFileName(programa)} passou de {lim.TotalMinutes:0} min e foi parado.");
        if (r.Saida != 0)
        {
            string last = string.Join(" | ", r.Erros.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).TakeLast(3));
            throw new IaException($"{Path.GetFileName(programa)} terminou com erro ({r.Saida}): {last}");
        }
        return r;
    }

    private Dictionary<string, string> PythonEnv() => new() { ["PS1_IA_DIR"] = _f.Root, ["PYTHONIOENCODING"] = "utf-8" };

    /// <summary>
    /// Roda o Hunyuan3D-2mini (DT-140) na placa AMD e devolve o JSON da malha (a forma, nos eixos do TripoSR) já com a
    /// cor de cada vértice tirada da imagem da vista pelo Studio (<see cref="IaHumano.CoresPelaVista"/>). A atenção que
    /// economiza memória do PyTorch da AMD vai ligada: sem ela a rodada pediu 18,8 GB (mais que os 16 da placa) e levou
    /// 51 min; com ela, 5 GB e ~2 min.
    /// </summary>
    private async Task<string> HunyuanAsync(string imagem, string raw, double ate, CancellationToken ct)
    {
        var amb = PythonEnv();
        amb["HF_HUB_OFFLINE"] = "1";
        amb["TORCH_ROCM_AOTRITON_ENABLE_EXPERIMENTAL"] = "1";
        await Rodar(_f.PythonAcelerado, [Path.Combine(_f.Workers, "hunyuan_forma.py"), "--imagem", imagem, "--saida", raw, "--json"], ct, amb,
            Linhas(IaEtapa.Modelagem, 0, ate), LimiteHunyuan).ConfigureAwait(false);
        if (!File.Exists(raw)) throw new IaException("O Hunyuan3D-2mini terminou sem gravar a malha.");
        return ComCoresDaVista(File.ReadAllText(raw), File.ReadAllBytes(imagem));
    }

    /// <summary>O JSON de uma malha da IA sem cor (positions, faces) mais as "colors" que a imagem da vista dá.</summary>
    public static string ComCoresDaVista(string json, byte[] imagem)
    {
        var no = System.Text.Json.Nodes.JsonNode.Parse(json)?.AsObject() ?? throw new IaException("A malha da IA não é um JSON.");
        float[] p = [.. no["positions"]!.AsArray().Select(x => (float)x!)];
        int[] f = [.. no["faces"]!.AsArray().Select(x => (int)x!)];
        byte[] c = IaHumano.CoresPelaVista(p, f, imagem);
        if (c.Length == p.Length) no["colors"] = new System.Text.Json.Nodes.JsonArray([.. c.Select(x => (System.Text.Json.Nodes.JsonNode)(int)x)]);
        return no.ToJsonString();
    }

    // ------------------------------------------------------------------ Ideação

    /// <summary>O formato que a IA de texto tem de seguir (o llama.cpp força a resposta a caber nele).</summary>
    public const string EsquemaIdeia = """
{"type":"object","properties":{"nome":{"type":"string","maxLength":24},"descricao":{"type":"string","maxLength":160},"prompt_imagem":{"type":"string","maxLength":200},"material":{"type":"string","maxLength":60},"falas":{"type":"array","minItems":1,"maxItems":3,"items":{"type":"string","maxLength":90}}},"required":["nome","descricao","prompt_imagem","material","falas"]}
""";

    private const string SistemaIdeia =
        "Voce cria objetos para um jogo de PlayStation 1. Responda so com JSON. nome, descricao e falas em portugues do Brasil. " +
        "prompt_imagem e material em INGLES (palavras simples, so o objeto, sem cenario). falas: o que o personagem diz ao examinar o objeto.";

    /// <summary>Ideação: o pedido da pessoa vira nome, descrição, pedido de imagem, material e falas (cria a pasta do objeto).</summary>
    public async Task<IaObjeto> IdearAsync(string pedido, int semente = 7, IaTipo tipo = IaTipo.Objeto, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(pedido)) throw new IaException("Escreva o que quer criar (ex.: \"uma lanterna antiga enferrujada\").");
        string schema = Path.Combine(Path.GetTempPath(), "ps1ia_esquema.json");
        File.WriteAllText(schema, EsquemaIdeia);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Avisar(IaEtapa.Ideacao, 0, "escrevendo a ficha");
        string prompt = "<|im_start|>system\n" + SistemaIdeia + "<|im_end|>\n<|im_start|>user\nObjeto: " + pedido.Trim() + "<|im_end|>\n<|im_start|>assistant\n";
        string ngl = _f.PerfilHardware == "cpu" ? "0" : "99";
        IaExecucao r = await Rodar(_f.Llama, ["-m", _f.ArquivoModeloTexto, "-p", prompt, "-n", "400", "-no-cnv", "--no-display-prompt",
            "-jf", schema, "-s", semente.ToString(CultureInfo.InvariantCulture), "--temp", "0.7", "-ngl", ngl], ct).ConfigureAwait(false);
        IaObjeto o = LerIdeia(r.Texto);
        o.Pedido = pedido.Trim();
        o.Semente = semente;
        IaTipoRegra regra = IaTipos.Regra(tipo);
        o.Tipo = tipo.ToString();
        o.AlturaMetros = regra.Medida;
        o.Esqueleto = IaTipos.Esqueletos(tipo).FirstOrDefault() ?? "";
        o.Pasta = PastaLivre(Slug(o.Nome));
        Directory.CreateDirectory(PastaDo(o));
        o.Marcar(IaEtapa.Ideacao);
        o.Save(PastaDo(o));
        Tempos?.Registrar(IaEtapa.Ideacao, sw.Elapsed.TotalSeconds);
        Avisar(IaEtapa.Ideacao, 1, "pronto");
        return o;
    }

    /// <summary>Lê o JSON que a IA de texto devolveu (o texto pode ter "[end of text]" depois).</summary>
    public static IaObjeto LerIdeia(string saida)
    {
        int a = saida.IndexOf('{'), b = saida.LastIndexOf('}');
        if (a < 0 || b <= a) throw new IaException("A IA de texto não devolveu a ficha do objeto. Tente outra semente.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(saida[a..(b + 1)]);
            JsonElement e = doc.RootElement;
            string S(string k) => e.TryGetProperty(k, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
            var o = new IaObjeto { Nome = S("nome"), Descricao = S("descricao"), PromptImagem = S("prompt_imagem"), Material = S("material") };
            if (e.TryGetProperty("falas", out JsonElement f) && f.ValueKind == JsonValueKind.Array)
            {
                int i = 1;
                foreach (JsonElement x in f.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String && x.GetString()!.Trim().Length > 0).Take(3))
                {
                    o.Falas.Add(new IaFala { Id = "fala" + i++.ToString(CultureInfo.InvariantCulture), Texto = x.GetString()!.Trim() });
                }
            }
            if (o.Nome.Length == 0 || o.PromptImagem.Length == 0) throw new IaException("A ficha veio sem nome ou sem pedido de imagem. Tente outra semente.");
            return o;
        }
        catch (JsonException ex)
        {
            throw new IaException("A IA de texto devolveu um JSON quebrado: " + ex.Message);
        }
    }

    private string PastaLivre(string slug)
    {
        string s = slug;
        for (int i = 2; Directory.Exists(Path.Combine(PastaIa(ProjectDir), s)); i++) s = slug + "_" + i.ToString(CultureInfo.InvariantCulture);
        return s;
    }

    // ------------------------------------------------------------------ Imagens

    /// <summary>O pedido de imagem do objeto (fundo branco liso: a Modelagem recorta o fundo por ele).</summary>
    public static string PromptObjeto(IaObjeto o) => o.Regra.Modelagem == IaModelagem.IaEsqueleto
        ? $"{o.PromptImagem}, {IaHumano.DicaImagem(o.Esqueleto)}"
        : $"{o.PromptImagem}, {o.Regra.DicaImagem}, centered, full view, plain white background, studio light, game asset, simple shapes";

    /// <summary>O pedido da textura (o material, de frente, repetível).</summary>
    public static string PromptTextura(IaObjeto o) =>
        $"seamless tileable texture of {(o.Material.Length > 0 ? o.Material : o.PromptImagem)}, flat, front view, even lighting, game texture";

    private List<string> SdArgs(string prompt, int seed, string saida) => ArgsImagem(_f, prompt, seed, saida);

    /// <summary>Os argumentos do stable-diffusion.cpp para uma imagem de 512×512 no motor escolhido (o FLUX ou o leve).</summary>
    public static List<string> ArgsImagem(IaFerramentas f, string prompt, int seed, string saida) => f.MotorImagem == "leve" ? SdArgsLeve(f, prompt, seed, saida) :
    [
        "--diffusion-model", f.Modelo(IaFerramentas.ModeloImagem), "--vae", f.Modelo(IaFerramentas.ModeloVae),
        "--clip_l", f.Modelo(IaFerramentas.ModeloClip), "--t5xxl", f.Modelo(IaFerramentas.ModeloT5),
        "-p", prompt, "--cfg-scale", "1.0", "--sampling-method", "euler", "--steps", "4", "-W", "512", "-H", "512",
        "-s", seed.ToString(CultureInfo.InvariantCulture), "-o", saida,
    ];

    /// <summary>
    /// O motor leve (abaixo de 4 GB): o SD 1.5 com o LCM-LoRA, 4 passos no amostrador LCM e a escala 1 (a LoRA pede
    /// assim). A pixelização de cada console vem depois, como no FLUX: 16 cores no PS1, 256 ou 16 no PS2.
    /// </summary>
    public static List<string> SdArgsLeve(IaFerramentas f, string prompt, int seed, string saida) =>
        f.ArquivoModeloImagemCustom is { } custom
            ? ["-m", custom, "-p", prompt, "--cfg-scale", "7.0", "--steps", "20", "-W", "512", "-H", "512", "-s", seed.ToString(CultureInfo.InvariantCulture), "-o", saida]
            :
            [
                "-m", f.Sd15, "--lora-model-dir", f.Modelo(IaFerramentas.PastaLora),
                "-p", $"<lora:{IaFerramentas.LoraLcm}:1> {prompt}", "--cfg-scale", "1.0", "--sampling-method", "lcm", "--steps", "4",
                "-W", "512", "-H", "512", "-s", seed.ToString(CultureInfo.InvariantCulture), "-o", saida,
            ];

    /// <summary>
    /// Uma imagem livre de 512×512 pelo mesmo motor das Imagens (o FLUX ou o leve), sem pixelar: a arte da capa e do
    /// manual (item 40b). Lança <see cref="IaException"/> se a IA terminar sem gravar.
    /// </summary>
    public async Task GerarImagemAsync(string prompt, int semente, string saida, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(saida))!);
        await Rodar(_f.Sd, SdArgs(prompt, semente, saida), ct).ConfigureAwait(false);
        if (!File.Exists(saida)) throw new IaException("A IA de imagem terminou sem gravar a imagem.");
    }

    /// <summary>Imagens: a imagem do objeto e a da textura (o FLUX ou o leve), o ícone 32×32 e a textura 64×64 pixelada.</summary>
    public async Task ImagensAsync(IaObjeto o, CancellationToken ct = default)
    {
        Exigir(o, IaEtapa.Ideacao);
        string dir = PastaDo(o);
        string img = Path.Combine(dir, "imagem.png"), texSrc = Path.Combine(dir, "textura_original.png");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        if (o.Regra.Modelagem == IaModelagem.IaEsqueleto)
        {
            // o personagem por IA: só a vista (a pose que o rig espera); a textura dele sai dessa mesma imagem na Modelagem
            Avisar(IaEtapa.Imagens, 0, IaHumano.VistaDeLado(o.Esqueleto) ? "a vista de lado" : "a vista de frente");
            await Rodar(_f.Sd, SdArgs(PromptObjeto(o), o.Semente, img), ct, linha: Linhas(IaEtapa.Imagens, 0, 1)).ConfigureAwait(false);
            if (!File.Exists(img)) throw new IaException("A IA de imagem terminou sem gravar a imagem.");
            File.WriteAllBytes(Path.Combine(dir, "icone.png"), IaPosProcesso.ToPng(IaPosProcesso.Pixelate(File.ReadAllBytes(img), IaPosProcesso.IconSide)));
            o.Imagem = "imagem.png";
            o.Icone = "icone.png";
            o.Marcar(IaEtapa.Imagens);
            o.Save(dir);
            Tempos?.Registrar(IaEtapa.Imagens, sw.Elapsed.TotalSeconds);
            Avisar(IaEtapa.Imagens, 1, "pronto");
            return;
        }
        Avisar(IaEtapa.Imagens, 0, "imagem do objeto");
        await Rodar(_f.Sd, SdArgs(PromptObjeto(o), o.Semente, img), ct, linha: Linhas(IaEtapa.Imagens, 0, 0.5)).ConfigureAwait(false);
        Avisar(IaEtapa.Imagens, 0.5, "imagem da textura");
        await Rodar(_f.Sd, SdArgs(PromptTextura(o), o.Semente + 1, texSrc), ct, linha: Linhas(IaEtapa.Imagens, 0.5, 0.5)).ConfigureAwait(false);
        if (!File.Exists(img) || !File.Exists(texSrc)) throw new IaException("A IA de imagem terminou sem gravar a imagem.");
        File.WriteAllBytes(Path.Combine(dir, "icone.png"), IaPosProcesso.ToPng(IaPosProcesso.Pixelate(File.ReadAllBytes(img), IaPosProcesso.IconSide)));
        File.WriteAllBytes(Path.Combine(dir, "textura.png"), IaPosProcesso.ToPng(IaPosProcesso.Pixelate(File.ReadAllBytes(texSrc), RegraDe(o).TexturaLado, Perfil.Cores, o.Pontilhado)));
        o.Imagem = "imagem.png";
        o.Icone = "icone.png";
        o.Textura = "textura.png";
        o.Marcar(IaEtapa.Imagens);
        o.Save(dir);
        Tempos?.Registrar(IaEtapa.Imagens, sw.Elapsed.TotalSeconds);
        Avisar(IaEtapa.Imagens, 1, "pronto");
    }

    /// <summary>
    /// Item 60b: um objeto novo a partir da foto da pessoa, sem a IA de texto: a ficha só com o nome e o tipo (sem falas;
    /// a pessoa escreve as falas no painel, se quiser) e a foto no lugar das Imagens (<see cref="UsarFoto"/>).
    /// </summary>
    public IaObjeto DaFoto(string foto, string nome, IaTipo tipo = IaTipo.Objeto)
    {
        if (!File.Exists(foto)) throw new IaException("A foto não existe: " + foto);
        nome = string.IsNullOrWhiteSpace(nome) ? Path.GetFileNameWithoutExtension(foto) : nome.Trim();
        IaTipoRegra regra = IaTipos.Regra(tipo);
        var o = new IaObjeto
        {
            Pedido = "minha foto: " + Path.GetFileName(foto), Nome = nome, Descricao = "Feito da foto " + Path.GetFileName(foto),
            Tipo = tipo.ToString(), AlturaMetros = regra.Medida, Esqueleto = IaTipos.Esqueletos(tipo).FirstOrDefault() ?? "",
        };
        o.Pasta = PastaLivre(Slug(o.Nome));
        Directory.CreateDirectory(PastaDo(o));
        o.Marcar(IaEtapa.Ideacao);
        UsarFoto(o, foto);
        return o;
    }

    /// <summary>
    /// Item 60b: a foto da pessoa no lugar da imagem gerada (pula o FLUX): vira o <c>imagem.png</c> quadrado
    /// (<see cref="IaSilhueta.FotoQuadrada"/>), o ícone e a textura do console tirada da própria foto. A Modelagem que já
    /// existia deixa de valer (a foto mudou).
    /// </summary>
    public void UsarFoto(IaObjeto o, string foto)
    {
        Exigir(o, IaEtapa.Ideacao);
        string dir = PastaDo(o);
        byte[] png = IaSilhueta.FotoQuadrada(File.ReadAllBytes(foto));
        File.WriteAllBytes(Path.Combine(dir, "imagem.png"), png);
        File.WriteAllBytes(Path.Combine(dir, "icone.png"), IaPosProcesso.ToPng(IaPosProcesso.Pixelate(png, IaPosProcesso.IconSide)));
        o.Imagem = "imagem.png";
        o.Icone = "icone.png";
        if (o.Regra.Modelagem != IaModelagem.IaEsqueleto)
        {
            File.WriteAllBytes(Path.Combine(dir, "textura.png"), IaPosProcesso.ToPng(IaPosProcesso.Pixelate(png, RegraDe(o).TexturaLado, Perfil.Cores, o.Pontilhado)));
            o.Textura = "textura.png";
        }
        o.TexturaNoProjeto = "";
        o.Etapas.Remove(nameof(IaEtapa.Modelagem));
        o.Marcar(IaEtapa.Imagens);
        o.Save(dir);
        Avisar(IaEtapa.Imagens, 1, "a sua foto");
    }

    /// <summary>
    /// Item 60b: a Modelagem sem IA (o rascunho): a silhueta da imagem inflada, frente e verso, com a foto projetada como
    /// textura (<see cref="IaSilhueta"/>). Só para os tipos que a IA de modelagem faz (objeto, item, arma...).
    /// </summary>
    public void ModelarSemIa(IaObjeto o)
    {
        Exigir(o, IaEtapa.Imagens);
        IaTipoRegra regra = RegraDe(o);
        if (regra.Modelagem != IaModelagem.Ia) throw new IaException("A silhueta sem IA é para objetos: porta e personagem têm a modelagem própria do tipo.");
        if (o.AlturaMetros <= 0.01f || o.AlturaMetros > 20f) throw new IaException("A medida tem de ficar entre 0,01 m e 20 m.");
        string dir = PastaDo(o);
        byte[] img = File.ReadAllBytes(Path.Combine(dir, o.Imagem));
        SceneMesh low = IaSilhueta.Malha(img, o.Nome, o.AlturaMetros, regra.MaxFaces, regra.PorMaiorLado);
        File.WriteAllText(Path.Combine(dir, "malha.obj"), Obj(low));
        // a textura é a da foto inteira (a UV da silhueta é o lugar de cada canto na foto)
        File.WriteAllBytes(Path.Combine(dir, "textura.png"), IaPosProcesso.ToPng(IaPosProcesso.Pixelate(img, regra.TexturaLado, Perfil.Cores, o.Pontilhado)));
        o.Malha = "malha.obj"; o.Eixo = "";
        o.Textura = "textura.png";
        o.TexturaNoProjeto = "";
        o.Faces = low.Triangles.Count;
        o.MotorModelagem = "silhueta";
        o.Marcar(IaEtapa.Modelagem);
        o.Save(dir);
        Avisar(IaEtapa.Modelagem, 1, "rascunho pela silhueta");
    }

    // ------------------------------------------------------------------ Modelagem

    public const string ArquivoPersonagem = "personagem.ps1char.json";

    /// <summary>
    /// Modelagem, pelo tipo: a imagem vira malha 3D (TripoSR) e a malha vira low-poly no limite de faces do tipo, na
    /// medida dele (de pé no chão); a porta é a porta pronta na altura do tipo; personagem e monstro são o esqueleto de
    /// um personagem pronto (com as animações) na altura pedida, pintado pela imagem.
    /// </summary>
    public async Task ModelarAsync(IaObjeto o, CancellationToken ct = default)
    {
        Exigir(o, IaEtapa.Imagens);
        string dir = PastaDo(o);
        IaTipoRegra regra = RegraDe(o);
        if (o.AlturaMetros <= 0.01f || o.AlturaMetros > 20f) throw new IaException("A medida tem de ficar entre 0,01 m e 20 m.");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Avisar(IaEtapa.Modelagem, 0, regra.Modelagem == IaModelagem.Ia ? "carregando a IA de modelagem" : "montando");
        switch (regra.Modelagem)
        {
            case IaModelagem.Esqueleto:
            {
                string esq = IaTipos.Esqueletos(regra.Tipo).Contains(o.Esqueleto) ? o.Esqueleto : IaTipos.Esqueletos(regra.Tipo)[0];
                List<SceneObject> objs = IaPersonagem.Criar(esq, o.Nome, o.AlturaMetros, File.ReadAllBytes(Path.Combine(dir, o.Imagem)));
                SceneFile.SaveObjects(objs, Path.Combine(dir, ArquivoPersonagem));
                o.Esqueleto = esq;
                o.Malha = ArquivoPersonagem;
                o.Faces = objs.Sum(x => x.Mesh.Triangles.Count);
                break;
            }
            case IaModelagem.PortaPronta:
            {
                SceneMesh door = Props.Create("Porta");
                var (min, max) = door.Bounds();
                float k = o.AlturaMetros / (max.Y - min.Y);
                for (int i = 0; i < door.Positions.Count; i++) door.Positions[i] *= k;
                door.Name = o.Nome;
                File.WriteAllText(Path.Combine(dir, "malha.obj"), Obj(door));
                o.Malha = "malha.obj"; o.Eixo = "";
                o.Faces = door.Triangles.Count;
                break;
            }
            case IaModelagem.IaEsqueleto:
                await PersonagemIaAsync(o, dir, ct).ConfigureAwait(false);
                Tempos?.Registrar(IaEtapa.Modelagem, sw.Elapsed.TotalSeconds);
                break;
            case IaModelagem.Ia when _f.ObterMotor3dCustomAtivo() is { } motorCustom:
            {
                string imgPath = Path.Combine(dir, o.Imagem);
                string saidaBase = Path.Combine(dir, "malha_custom.glb");
                string arquivoSaida;
                if (motorCustom.Modo == IaMotoresPlugaveis.ModoHttp)
                {
                    Avisar(IaEtapa.Modelagem, 0.15, $"enviando imagem para {motorCustom.Nome} (HTTP)");
                    arquivoSaida = await IaMotoresPlugaveis.ExecutarHttp3dAsync(
                        motorCustom, imgPath, saidaBase, o.PromptImagem, regra.MaxFaces, o.AlturaMetros, ct).ConfigureAwait(false);
                }
                else
                {
                    var regPlug = new IaMotoresPlugaveis(_f.Root);
                    string exe = regPlug.ResolverCaminho(motorCustom.Executavel, motorCustom.PastaTrabalho);
                    string extPreferida = motorCustom.Argumentos.Contains(".json", StringComparison.OrdinalIgnoreCase) ? ".json"
                                        : motorCustom.Argumentos.Contains(".obj", StringComparison.OrdinalIgnoreCase) ? ".obj"
                                        : ".glb";
                    arquivoSaida = Path.ChangeExtension(saidaBase, extPreferida);
                    var args = IaMotoresPlugaveis.ExpandirArgumentos(motorCustom.Argumentos, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["imagem"] = imgPath,
                        ["saida"] = arquivoSaida,
                        ["textura"] = Path.Combine(dir, "textura_assada.png"),
                        ["prompt"] = o.PromptImagem,
                        ["faces"] = regra.MaxFaces.ToString(CultureInfo.InvariantCulture),
                        ["altura"] = o.AlturaMetros.ToString("0.###", CultureInfo.InvariantCulture),
                    }).ToList();
                    await Rodar(exe, args, ct, PythonEnv(), Linhas(IaEtapa.Modelagem, 0, 0.9), TimeSpan.FromMinutes(Math.Clamp(motorCustom.TimeoutMinutos, 1, 120))).ConfigureAwait(false);
                }
                SceneMesh low = IaMotoresPlugaveis.CarregarSaida3d(arquivoSaida, o.Nome, o.AlturaMetros, regra.MaxFaces, regra.PorMaiorLado, motorCustom.Eixos, motorCustom.Escala);
                File.WriteAllText(Path.Combine(dir, "malha.obj"), Obj(low));
                o.Malha = "malha.obj"; o.Eixo = "";
                o.Faces = low.Triangles.Count;
                o.MotorModelagem = "custom:" + motorCustom.Id;
                Tempos?.Registrar(IaEtapa.Modelagem, sw.Elapsed.TotalSeconds);
                break;
            }
            case IaModelagem.Ia when _f.MotorModelagem == "hunyuan":
            {
                // o Hunyuan3D-2mini (DT-140): só a forma (~160 mil faces); a cor sai da imagem e a redução é a de sempre
                string raw = Path.Combine(dir, "malha_ia.json");
                string json = await HunyuanAsync(Path.Combine(dir, o.Imagem), raw, 0.9, ct).ConfigureAwait(false);
                SceneMesh low = MalhaDaIa(json, o.Nome, o.AlturaMetros, regra.MaxFaces, regra.PorMaiorLado);
                File.WriteAllText(Path.Combine(dir, "malha.obj"), Obj(low));
                o.Malha = "malha.obj"; o.Eixo = "";
                o.Faces = low.Triangles.Count;
                o.MotorModelagem = "hunyuan";
                Tempos?.Registrar(IaEtapa.Modelagem, sw.Elapsed.TotalSeconds);
                break;
            }
            case IaModelagem.Ia when _f.MotorModelagem == "sf3d":
            {
                // o Stable Fast 3D: a malha já no número de faces do tipo (vértices ≈ faces / 2), com o UV desdobrado e a
                // textura assada nele; a textura vira a do console (o lado e as cores do tipo) e encaixa na UV
                string raw = Path.Combine(dir, "malha_ia.json"), assada = Path.Combine(dir, "textura_assada.png");
                int vertices = Math.Max(16, regra.MaxFaces / 2);
                var amb = PythonEnv();
                amb["HF_HUB_OFFLINE"] = "1";
                await Rodar(_f.PythonAcelerado, [Path.Combine(_f.Workers, "sf3d_malha.py"), "--imagem", Path.Combine(dir, o.Imagem), "--saida", raw, "--textura", assada,
                        "--vertices", vertices.ToString(CultureInfo.InvariantCulture), "--lado-textura", "512"], ct, amb, Linhas(IaEtapa.Modelagem, 0, 0.95)).ConfigureAwait(false);
                if (!File.Exists(raw) || !File.Exists(assada)) throw new IaException("O Stable Fast 3D terminou sem gravar a malha ou a textura.");
                SceneMesh low = MalhaDaIa(File.ReadAllText(raw), o.Nome, o.AlturaMetros, regra.MaxFaces, regra.PorMaiorLado);
                File.WriteAllText(Path.Combine(dir, "malha.obj"), Obj(low));
                File.WriteAllBytes(Path.Combine(dir, "textura.png"), IaPosProcesso.ToPng(IaPosProcesso.Pixelate(File.ReadAllBytes(assada), regra.TexturaLado, Perfil.Cores, o.Pontilhado)));
                o.Malha = "malha.obj"; o.Eixo = "";
                o.Textura = "textura.png";
                o.TexturaNoProjeto = ""; // a textura mudou: a Montagem põe a nova na biblioteca
                o.Faces = low.Triangles.Count;
                o.MotorModelagem = "sf3d";
                Tempos?.Registrar(IaEtapa.Modelagem, sw.Elapsed.TotalSeconds);
                break;
            }
            default:
            {
                o.MotorModelagem = "triposr";
                string raw = Path.Combine(dir, "malha_ia.json");
                await Rodar(_f.Python, [Path.Combine(_f.Workers, "triposr_malha.py"), "--imagem", Path.Combine(dir, o.Imagem), "--saida", raw, "--resolucao", Perfil.ResolucaoModelagem.ToString(System.Globalization.CultureInfo.InvariantCulture)], ct, PythonEnv(),
                    Linhas(IaEtapa.Modelagem, 0, 0.95)).ConfigureAwait(false);
                if (!File.Exists(raw)) throw new IaException("A IA de modelagem terminou sem gravar a malha.");
                SceneMesh low = MalhaDaIa(File.ReadAllText(raw), o.Nome, o.AlturaMetros, regra.MaxFaces, regra.PorMaiorLado);
                File.WriteAllText(Path.Combine(dir, "malha.obj"), Obj(low));
                o.Malha = "malha.obj"; o.Eixo = "";
                o.Faces = low.Triangles.Count;
                Tempos?.Registrar(IaEtapa.Modelagem, sw.Elapsed.TotalSeconds);
                break;
            }
        }
        o.Marcar(IaEtapa.Modelagem);
        o.Save(dir);
        Avisar(IaEtapa.Modelagem, 1, "pronto");
    }

    /// <summary>
    /// A modelagem do personagem por IA (27/10: também no PS1, onde o editor de personagem o leva às peças rígidas com a
    /// textura do corpo, <see cref="Editor.ConstrucaoConsole.Ps1"/>): a IA de modelagem faz a malha da vista (o TripoSR com a grade de
    /// <see cref="IaHumano.ResolucaoModelagem"/>, ou o Stable Fast 3D com o UV e a textura assada, quando os pesos dele
    /// estão instalados) e o <see cref="IaHumano"/> reduz, texturiza, faz o rig e grava o personagem.glb.
    /// </summary>
    private async Task PersonagemIaAsync(IaObjeto o, string dir, CancellationToken ct)
    {
        string esq = IaTipos.Esqueletos(o.Regra.Tipo).Contains(o.Esqueleto) ? o.Esqueleto : IaTipos.Esqueletos(o.Regra.Tipo)[0];
        string raw = Path.Combine(dir, "malha_ia.json"), imagem = Path.Combine(dir, o.Imagem);
        byte[]? assada = null;
        if (_f.MotorModelagem == "sf3d")
        {
            string tex = Path.Combine(dir, "textura_assada.png");
            var amb = PythonEnv();
            amb["HF_HUB_OFFLINE"] = "1";
            await Rodar(_f.PythonAcelerado, [Path.Combine(_f.Workers, "sf3d_malha.py"), "--imagem", imagem, "--saida", raw, "--textura", tex,
                    "--vertices", (IaHumano.MaxTriangulos / 2).ToString(CultureInfo.InvariantCulture), "--lado-textura", "512"], ct, amb, Linhas(IaEtapa.Modelagem, 0, 0.8)).ConfigureAwait(false);
            if (!File.Exists(raw) || !File.Exists(tex)) throw new IaException("O Stable Fast 3D terminou sem gravar a malha ou a textura.");
            assada = File.ReadAllBytes(tex);
            o.MotorModelagem = "sf3d";
        }
        else if (_f.MotorModelagem == "hunyuan")
        {
            // a forma do Hunyuan3D-2mini; a textura do personagem sai da projeção da imagem (o IaHumano faz)
            File.WriteAllText(raw, await HunyuanAsync(imagem, raw, 0.8, ct).ConfigureAwait(false));
            o.MotorModelagem = "hunyuan";
        }
        else
        {
            await Rodar(_f.Python, [Path.Combine(_f.Workers, "triposr_malha.py"), "--imagem", imagem, "--saida", raw,
                    "--resolucao", IaHumano.ResolucaoModelagem.ToString(CultureInfo.InvariantCulture)], ct, PythonEnv(), Linhas(IaEtapa.Modelagem, 0, 0.8)).ConfigureAwait(false);
            if (!File.Exists(raw)) throw new IaException("A IA de modelagem terminou sem gravar a malha.");
            o.MotorModelagem = "triposr";
        }
        Avisar(IaEtapa.Modelagem, 0.85, "reduzindo, texturizando e fazendo o esqueleto");
        // o mesmo do IaHumano.Fazer, guardando a base para o editor de personagem (item 53: o edicao.json da pasta)
        IaHumanoBase b = await Task.Run(() => IaHumano.Preparar(File.ReadAllText(raw), File.ReadAllBytes(imagem), esq, o.Nome, o.AlturaMetros,
            RegraDe(o).MaxFaces, assada), ct).ConfigureAwait(false);
        Editor.EsqueletoEditado ed = Editor.EsqueletoEdicao.Ajustar(b.Rig, b.Pos, b.Tris, esq);
        IaHumanoResultado r = IaHumano.Resultado(b, Editor.ReducaoConsole.ParaPs2(ed, Editor.ReducaoConsole.ExtrasBoca(ed)));
        Editor.PersonagemEditavel.DeIa(b).Salvar(dir);
        File.WriteAllBytes(Path.Combine(dir, IaHumano.ArquivoGlb), r.Glb);
        File.WriteAllText(Path.Combine(dir, "malha.obj"), Obj(r.Previa));
        if (r.TexturaPng != null)
        {
            File.WriteAllBytes(Path.Combine(dir, IaHumano.ArquivoTextura), r.TexturaPng);
            o.Textura = IaHumano.ArquivoTextura;
        }
        o.Esqueleto = esq;
        o.Malha = "malha.obj"; o.Eixo = "";
        o.Personagem = IaHumano.ArquivoGlb;
        o.Faces = r.Triangulos;
        o.Ossos = r.Ossos;
        o.Animacoes = [.. r.Animacoes];
        o.Ajuste = r.Ajuste;
    }

    /// <summary>
    /// O .glb do personagem por IA para ser um ator: o personagem.glb se ele já tem até <see cref="IaHumano.MaxTriangulosAtor"/>
    /// triângulos e não tem textura; senão o rig é refeito da mesma malha da IA (o malha_ia.json da pasta) nesse limite e com a
    /// textura de <see cref="IaHumano.LadoTexturaAtor"/>, e gravado em ator.glb (a RAM e a VRAM do jogo não aguentam vários atores
    /// do tamanho do jogador). Devolve o caminho.
    /// </summary>
    public string GlbDeAtor(IaObjeto o)
    {
        if (o.Personagem.Length == 0) throw new IaException("Faça a Modelagem de um personagem por IA primeiro.");
        string dir = PastaDo(o);
        if (o.Faces <= IaHumano.MaxTriangulosAtor && o.Textura.Length == 0) return Path.Combine(dir, o.Personagem);
        string raw = Path.Combine(dir, "malha_ia.json"), ator = Path.Combine(dir, IaHumano.ArquivoGlbAtor);
        if (!File.Exists(raw))
        {
            if (File.Exists(ator)) return ator; // a malha bruta não vai para o git; o ator.glb feito antes vale
            throw new IaException("Falta o malha_ia.json para refazer o ator com menos triângulos: rode a Modelagem de novo.");
        }
        string assada = Path.Combine(dir, "textura_assada.png");
        byte[]? tex = o.MotorModelagem == "sf3d" && File.Exists(assada) ? File.ReadAllBytes(assada) : null;
        IaHumanoResultado r = IaHumano.Fazer(File.ReadAllText(raw), File.ReadAllBytes(Path.Combine(dir, o.Imagem)), o.Esqueleto, o.Nome, o.AlturaMetros,
            IaHumano.MaxTriangulosAtor, tex, ladoTextura: IaHumano.LadoTexturaAtor);
        File.WriteAllBytes(ator, r.Glb);
        return ator;
    }

    /// <summary>O JSON do trabalhador de modelagem (positions, faces, colors e, do Stable Fast 3D, uvs: 6 por face) → malha low-poly do objeto.</summary>
    public static SceneMesh MalhaDaIa(string json, string nome, float alturaMetros, int maxFaces = IaPosProcesso.MaxFaces, bool porMaiorLado = false)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement e = doc.RootElement;
        float[] p = [.. e.GetProperty("positions").EnumerateArray().Select(x => x.GetSingle())];
        int[] f = [.. e.GetProperty("faces").EnumerateArray().Select(x => x.GetInt32())];
        byte[] c = e.TryGetProperty("colors", out JsonElement ce) ? [.. ce.EnumerateArray().Select(x => (byte)x.GetInt32())] : [];
        if (p.Length % 3 != 0 || f.Length % 3 != 0) throw new IaException("A malha da IA veio com listas de tamanho errado.");
        var pos = Enumerable.Range(0, p.Length / 3).Select(i => new Vector3(p[i * 3], p[i * 3 + 1], p[i * 3 + 2])).ToList();
        var faces = Enumerable.Range(0, f.Length / 3).Select(i => (f[i * 3], f[i * 3 + 1], f[i * 3 + 2])).ToList();
        List<(byte, byte, byte)>? cols = c.Length == p.Length ? [.. Enumerable.Range(0, c.Length / 3).Select(i => (c[i * 3], c[i * 3 + 1], c[i * 3 + 2]))] : null;
        List<TriangleUv>? uvs = null;
        if (e.TryGetProperty("uvs", out JsonElement ue))
        {
            float[] u = [.. ue.EnumerateArray().Select(x => x.GetSingle())];
            if (u.Length != f.Length * 2) throw new IaException("A malha da IA veio com a UV de tamanho errado (6 números por face).");
            Vector2 P(int i) => Vector2.Clamp(new Vector2(u[i * 2], u[i * 2 + 1]), Vector2.Zero, Vector2.One);
            uvs = [.. Enumerable.Range(0, f.Length / 3).Select(i => new TriangleUv(P(i * 3), P(i * 3 + 1), P(i * 3 + 2)))];
        }
        return IaPosProcesso.LowPoly(pos, faces, cols, nome, alturaMetros, maxFaces, porMaiorLado, uvs);
    }

    /// <summary>
    /// A malha em OBJ (com a cor de cada vértice, a média das faces dele) para abrir em outros programas. Se os triângulos
    /// têm UV (o Stable Fast 3D), vai um <c>vt</c> por canto (V de baixo para cima, como o OBJ manda) e <c>f v/vt</c>.
    /// </summary>
    public static string Obj(SceneMesh m)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("# Produção IA da Vektor Studios: eixos do PS1 (Y para baixo), metros\n");
        var acc = new (int R, int G, int B, int N)[m.Positions.Count];
        foreach (MeshTriangle t in m.Triangles)
        {
            foreach (int i in new[] { t.I0, t.I1, t.I2 }) acc[i] = (acc[i].R + t.R, acc[i].G + t.G, acc[i].B + t.B, acc[i].N + 1);
        }
        for (int i = 0; i < m.Positions.Count; i++)
        {
            Vector3 v = m.Positions[i];
            var (r, g, b, n) = acc[i];
            n = Math.Max(n, 1);
            sb.Append(inv, $"v {v.X:0.#####} {v.Y:0.#####} {v.Z:0.#####} {r / n / 255f:0.###} {g / n / 255f:0.###} {b / n / 255f:0.###}\n");
        }
        if (m.Triangles.Count > 0 && m.Triangles.All(t => t.Uv != null))
        {
            foreach (MeshTriangle t in m.Triangles)
            {
                foreach (Vector2 u in new[] { t.Uv!.Value.A, t.Uv.Value.B, t.Uv.Value.C }) sb.Append(inv, $"vt {u.X:0.######} {1 - u.Y:0.######}\n");
            }
            int k = 1;
            foreach (MeshTriangle t in m.Triangles)
            {
                sb.Append(inv, $"f {t.I0 + 1}/{k} {t.I1 + 1}/{k + 1} {t.I2 + 1}/{k + 2}\n");
                k += 3;
            }
            return sb.ToString();
        }
        foreach (MeshTriangle t in m.Triangles) sb.Append(inv, $"f {t.I0 + 1} {t.I1 + 1} {t.I2 + 1}\n");
        return sb.ToString();
    }

    public const string EixoYBaixo = "y_baixo";
    public const string EixoYCima = "y_cima";

    /// <summary>
    /// A malha .obj de um objeto já no espaço do Studio (Y para baixo), pelo <see cref="IaObjeto.Eixo"/> declarado: é a
    /// leitura que toda tela e todo build usam para a malha de um objeto.
    /// </summary>
    public static SceneMesh LerMalhaDoObjeto(string path, IaObjeto o) => NoEspacoDoStudio(LerObj(path, o.Nome), o.Eixo);

    /// <summary>
    /// Leva a malha do eixo declarado ao espaço do Studio. "y_cima": vira o Y e troca a ordem das faces (e da UV) juntos,
    /// porque virar um eixo só espelha a malha e, sem a troca, as faces ficam de costas e somem no recorte. Um eixo que não
    /// existe é erro, nunca ignorado.
    /// </summary>
    public static SceneMesh NoEspacoDoStudio(SceneMesh m, string eixo)
    {
        if (eixo.Length == 0 || eixo == EixoYBaixo) return m;
        if (eixo != EixoYCima)
            throw new InvalidDataException($"O eixo \"{eixo}\" do objeto.json não existe (use \"{EixoYBaixo}\" ou \"{EixoYCima}\").");
        for (int i = 0; i < m.Positions.Count; i++)
        {
            Vector3 p = m.Positions[i];
            m.Positions[i] = new Vector3(p.X, -p.Y, p.Z);
        }
        for (int i = 0; i < m.Triangles.Count; i++)
        {
            MeshTriangle t = m.Triangles[i];
            m.Triangles[i] = t with { I1 = t.I2, I2 = t.I1, Uv = t.Uv?.Flipped(), Cores = t.Cores?.Flipped() };
        }
        return m;
    }

    /// <summary>Lê o malha.obj da pasta (as cores por vértice voltam como a cor média de cada face e, desde o HE1, também
    /// como a cor de cada canto em <see cref="MeshTriangle.Cores"/>; a UV, se tem <c>f v/vt</c>).</summary>
    public static SceneMesh LerObj(string path, string nome)
    {
        var m = new SceneMesh { Name = nome };
        var cols = new List<(float R, float G, float B)>();
        var vts = new List<Vector2>();
        bool comCor = false;
        static byte Canal(float x) => (byte)Math.Clamp(x * 255f, 0, 255);
        static CorCanto Canto((float R, float G, float B) c) => new(Canal(c.R), Canal(c.G), Canal(c.B));
        foreach (string line in File.ReadLines(path))
        {
            string[] t = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (t.Length == 0) continue;
            float F(int i) => float.Parse(t[i], CultureInfo.InvariantCulture);
            if (t[0] == "v" && t.Length >= 4)
            {
                m.Positions.Add(new Vector3(F(1), F(2), F(3)));
                cols.Add(t.Length >= 7 ? (F(4), F(5), F(6)) : (0.7f, 0.7f, 0.7f));
                comCor |= t.Length >= 7;
            }
            else if (t[0] == "vt" && t.Length >= 3)
            {
                vts.Add(new Vector2(F(1), 1 - F(2))); // o OBJ mede V de baixo para cima; a TIM, de cima para baixo
            }
            else if (t[0] == "f" && t.Length >= 4)
            {
                int V(int i) => int.Parse(t[i].Split('/')[0], CultureInfo.InvariantCulture) - 1;
                int? T(int i) => t[i].Split('/') is { Length: >= 2 } s && s[1].Length > 0 ? int.Parse(s[1], CultureInfo.InvariantCulture) - 1 : null;
                int a = V(1), b = V(2), c = V(3);
                byte Ch(Func<(float R, float G, float B), float> k) => (byte)Math.Clamp((k(cols[a]) + k(cols[b]) + k(cols[c])) / 3f * 255f, 0, 255);
                var tri = new MeshTriangle(a, b, c, Ch(x => x.R), Ch(x => x.G), Ch(x => x.B));
                // HE1: com a cor no "v" (a luz assada por vértice), cada canto guarda a dele; a da face segue a média
                if (comCor) tri = tri with { Cores = new TriangleCores(Canto(cols[a]), Canto(cols[b]), Canto(cols[c])) };
                if (T(1) is int ta && T(2) is int tb && T(3) is int tc && Math.Min(ta, Math.Min(tb, tc)) >= 0 && Math.Max(ta, Math.Max(tb, tc)) < vts.Count)
                    tri = tri with { Uv = new TriangleUv(vts[ta], vts[tb], vts[tc]) };
                m.Triangles.Add(tri);
            }
        }
        return m;
    }

    // ------------------------------------------------------------------ Áudio

    /// <summary>Vozes do Kokoro em português do Brasil.</summary>
    public static readonly (string Id, string Rotulo)[] Vozes = [("pf_dora", "Dora (feminina)"), ("pm_alex", "Alex (masculina)"), ("pm_santa", "Santa (masculina, grave)")];

    /// <summary>Áudio: cada fala vira voz (Kokoro) e a voz vira mono na taxa retrô, em WAV e VAG.</summary>
    public async Task AudioAsync(IaObjeto o, CancellationToken ct = default)
    {
        Exigir(o, IaEtapa.Ideacao);
        if (o.Falas.Count == 0) throw new IaException("O objeto não tem falas (Ideação).");
        string dir = PastaDo(o), raw = Path.Combine(dir, "voz_ia");
        Directory.CreateDirectory(raw);
        string pedido = Path.Combine(dir, "voz_pedido.json");
        File.WriteAllText(pedido, JsonSerializer.Serialize(new
        {
            voz = o.Voz, idioma = "pt-br", velocidade = 1.0, saida = raw,
            falas = o.Falas.Select(f => new { id = f.Id, texto = f.Texto }),
        }, IaObjeto.Json));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Avisar(IaEtapa.Audio, 0, "carregando a voz");
        MotorPlugavelIa? vozCustom = _f.ObterMotorVozCustomAtivo();
        if (vozCustom != null)
        {
            var regPlug = new IaMotoresPlugaveis(_f.Root);
            for (int i = 0; i < o.Falas.Count; i++)
            {
                IaFala f = o.Falas[i];
                string wavDestino = Path.Combine(raw, f.Id + ".wav");
                if (vozCustom.Modo == IaMotoresPlugaveis.ModoHttp)
                {
                    await IaMotoresPlugaveis.ExecutarHttpVozAsync(vozCustom, f.Texto, o.Voz, wavDestino, ct).ConfigureAwait(false);
                }
                else
                {
                    string exe = regPlug.ResolverCaminho(vozCustom.Executavel, vozCustom.PastaTrabalho);
                    var args = IaMotoresPlugaveis.ExpandirArgumentos(vozCustom.Argumentos, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["texto"] = f.Texto,
                        ["pedido"] = pedido,
                        ["voz"] = o.Voz,
                        ["saida"] = wavDestino,
                    }).ToList();
                    await Rodar(exe, args, ct, PythonEnv(), Linhas(IaEtapa.Audio, i / (double)o.Falas.Count, 0.9 / o.Falas.Count),
                        TimeSpan.FromMinutes(Math.Clamp(vozCustom.TimeoutMinutos, 1, 120))).ConfigureAwait(false);
                }
            }
        }
        else
        {
            await Rodar(_f.Python, [Path.Combine(_f.Workers, "kokoro_falas.py"), "--pedido", pedido], ct, PythonEnv(), Linhas(IaEtapa.Audio, 0, 0.95)).ConfigureAwait(false);
        }
        foreach (IaFala f in o.Falas)
        {
            string wav = Path.Combine(raw, f.Id + ".wav");
            if (!File.Exists(wav)) throw new IaException($"A IA de voz não gravou a fala '{f.Id}'.");
            var (pcm, vag) = IaPosProcesso.RetroAudio(File.ReadAllBytes(wav), f.Id.ToUpperInvariant(), Perfil.TaxaAudio);
            File.WriteAllBytes(Path.Combine(dir, f.Id + ".vag"), vag);
            File.WriteAllBytes(Path.Combine(dir, f.Id + ".wav"), IaPosProcesso.ToWav(pcm, Perfil.TaxaAudio));
            f.Vag = f.Id + ".vag";
            f.Wav = f.Id + ".wav";
            f.Segundos = Math.Round(pcm.Length / (double)Perfil.TaxaAudio, 2);
        }
        o.Marcar(IaEtapa.Audio);
        o.Save(dir);
        Tempos?.Registrar(IaEtapa.Audio, sw.Elapsed.TotalSeconds, o.Falas.Count);
        Avisar(IaEtapa.Audio, 1, "pronto");
    }

    /// <summary>
    /// Falas soltas, fora de um objeto da IA (ex.: as frases da roda do lobby do PS2, DT-163): o Kokoro grava cada
    /// (id, texto) com a voz dada; cada uma volta mono na taxa do console (o perfil do projeto) em PCM e em VAG.
    /// </summary>
    public async Task<List<(string Id, short[] Pcm, byte[] Vag)>> FalasSoltasAsync(IReadOnlyList<(string Id, string Texto)> falas, string voz, string pasta, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(falas);
        if (falas.Count == 0) return [];
        string raw = Path.Combine(pasta, "voz_ia");
        Directory.CreateDirectory(raw);
        string pedido = Path.Combine(pasta, "voz_pedido.json");
        File.WriteAllText(pedido, JsonSerializer.Serialize(new
        {
            voz, idioma = "pt-br", velocidade = 1.0, saida = raw,
            falas = falas.Select(f => new { id = f.Id, texto = f.Texto }),
        }, IaObjeto.Json));
        Avisar(IaEtapa.Audio, 0, "carregando a voz");
        MotorPlugavelIa? vozCustom = _f.ObterMotorVozCustomAtivo();
        if (vozCustom != null)
        {
            var regPlug = new IaMotoresPlugaveis(_f.Root);
            for (int i = 0; i < falas.Count; i++)
            {
                var (id, texto) = falas[i];
                string wavDestino = Path.Combine(raw, id + ".wav");
                if (vozCustom.Modo == IaMotoresPlugaveis.ModoHttp)
                {
                    await IaMotoresPlugaveis.ExecutarHttpVozAsync(vozCustom, texto, voz, wavDestino, ct).ConfigureAwait(false);
                }
                else
                {
                    string exe = regPlug.ResolverCaminho(vozCustom.Executavel, vozCustom.PastaTrabalho);
                    var args = IaMotoresPlugaveis.ExpandirArgumentos(vozCustom.Argumentos, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["texto"] = texto,
                        ["pedido"] = pedido,
                        ["voz"] = voz,
                        ["saida"] = wavDestino,
                    }).ToList();
                    await Rodar(exe, args, ct, PythonEnv(), Linhas(IaEtapa.Audio, i / (double)falas.Count, 0.9 / falas.Count),
                        TimeSpan.FromMinutes(Math.Clamp(vozCustom.TimeoutMinutos, 1, 120))).ConfigureAwait(false);
                }
            }
        }
        else
        {
            await Rodar(_f.Python, [Path.Combine(_f.Workers, "kokoro_falas.py"), "--pedido", pedido], ct, PythonEnv(), Linhas(IaEtapa.Audio, 0, 0.95)).ConfigureAwait(false);
        }
        var r = new List<(string, short[], byte[])>();
        foreach (var (id, _) in falas)
        {
            string wav = Path.Combine(raw, id + ".wav");
            if (!File.Exists(wav)) throw new IaException($"A IA de voz não gravou a fala '{id}'.");
            var (pcm, vag) = IaPosProcesso.RetroAudio(File.ReadAllBytes(wav), id.ToUpperInvariant(), Perfil.TaxaAudio);
            r.Add((id, pcm, vag));
        }
        Avisar(IaEtapa.Audio, 1, "pronto");
        return r;
    }

    // ------------------------------------------------------------------ Montagem

    /// <summary>
    /// Montagem: a textura do tipo entra na biblioteca do projeto (TIM de 4 bits) e o objeto vira objetos de cena: a
    /// malha low-poly com a textura, de pé no chão; ou, para personagem e monstro, o personagem inteiro (a raiz com as
    /// animações e o perfil, e as peças pintadas). Devolve os objetos (o primeiro é a raiz).
    /// </summary>
    public List<SceneObject> Montar(IaObjeto o)
    {
        Exigir(o, IaEtapa.Modelagem);
        string dir = PastaDo(o);
        if (Perfil.EhPs2 && o.Malha != ArquivoPersonagem)
        {
            // a biblioteca de TIM é do PS1: no PS2 a montagem só lê a malha (a prévia do painel) e o objeto entra no jogo
            // pelo build (src/modelos_ia.c, com a textura de 4 ou 8 bits do próprio objeto); nada do projeto muda aqui
            return [new SceneObject { Name = o.Nome, Mesh = LerMalhaDoObjeto(Path.Combine(dir, o.Malha), o), Kind = ObjectKind.Scenery }];
        }
        if (o.Malha == ArquivoPersonagem)
        {
            List<SceneObject> objs = SceneFile.Load(Path.Combine(dir, o.Malha));
            objs[0].Name = o.Nome;
            return objs;
        }
        SceneMesh mesh = LerMalhaDoObjeto(Path.Combine(dir, o.Malha), o);
        ObjectTexture? tex = null;
        if (o.Textura.Length > 0 && File.Exists(Path.Combine(dir, o.Textura)))
        {
            if (o.TexturaNoProjeto.Length == 0 || !File.Exists(TextureLibrary.PathFor(ProjectDir, o.TexturaNoProjeto)))
            {
                PixelImage px = IaPosProcesso.Pixelate(File.ReadAllBytes(Path.Combine(dir, o.Textura)), o.Textura128 ? Math.Max(128, o.Regra.TexturaLado) : o.Regra.TexturaLado);
                o.TexturaNoProjeto = NomeDeTextura(o.Nome);
                TextureLibrary.Save(ProjectDir, o.TexturaNoProjeto, px.Width, px.Height, px.Pixels, eightBit: false);
                Dictionary<string, string> labels = TexturePacks.Labels(ProjectDir);
                labels[o.TexturaNoProjeto] = $"IA: {o.Nome}";
                File.WriteAllText(Path.Combine(TextureLibrary.Folder(ProjectDir), TexturePacks.LabelsFile), JsonSerializer.Serialize(labels, IaObjeto.Json));
            }
            tex = new ObjectTexture(o.TexturaNoProjeto, 1f);
        }
        o.Save(dir);
        return [new SceneObject { Name = o.Nome, Mesh = mesh, Kind = ObjectKind.Scenery, Texture = tex }];
    }

    private string NomeDeTextura(string nome)
    {
        string b = Slug(nome).Replace("_", "", StringComparison.Ordinal);
        if (b.Length == 0) b = "ia";
        string n = b.Length > 4 ? b[..4] : b;
        for (int i = 1; File.Exists(TextureLibrary.PathFor(ProjectDir, n)); i++)
        {
            string s = i.ToString(CultureInfo.InvariantCulture);
            n = b[..Math.Min(b.Length, 4 - s.Length)] + s;
        }
        return n;
    }

    private static void Exigir(IaObjeto o, IaEtapa antes)
    {
        if (!o.Feita(antes)) throw new IaException($"Rode a etapa {Rotulo(antes)} antes.");
    }

    public static string Rotulo(IaEtapa e) => e switch
    {
        IaEtapa.Ideacao => "Ideação",
        IaEtapa.Imagens => "Imagens",
        IaEtapa.Modelagem => "Modelagem",
        _ => "Áudio",
    };

    /// <summary>A esteira inteira: Ideação → Imagens → Modelagem → Áudio (a Montagem é no Studio, na cena aberta).</summary>
    public async Task<IaObjeto> EsteiraAsync(string pedido, int semente, IaTipo tipo = IaTipo.Objeto, IProgress<string>? progresso = null, CancellationToken ct = default)
    {
        progresso?.Report("Ideação…");
        IaObjeto o = await IdearAsync(pedido, semente, tipo, ct).ConfigureAwait(false);
        progresso?.Report("Imagens…");
        await ImagensAsync(o, ct).ConfigureAwait(false);
        progresso?.Report("Modelagem…");
        await ModelarAsync(o, ct).ConfigureAwait(false);
        progresso?.Report("Áudio…");
        await AudioAsync(o, ct).ConfigureAwait(false);
        return o;
    }
}
