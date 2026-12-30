using Avalonia;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Ps1Engine.Core.Common;

namespace Ps1Engine.Studio.Temas;

/// <summary>
/// Os temas visuais do Studio, nas janelas do PS1 e do PS2 (07/11/2026). A interface foi escrita com as cores do tema
/// clássico; aqui cada uma dessas cores vira um pincel único e compartilhado. Trocar de tema só muda a cor dos pincéis,
/// então a tela inteira muda na hora, sem reabrir nada. No tema clássico as cores são exatamente as de sempre.
/// </summary>
public static class Tema
{
    /// <summary>
    /// DS3 I7 (18/11/2026): a fonte de máquina do Studio (registros, código, números), a mesma do recurso FonteMono do
    /// App.axaml. Antes cada tela escrevia a sua (12 jeitos: "Consolas", "Consolas,monospace", "Consolas, Courier New"...).
    /// </summary>
    public static Avalonia.Media.FontFamily FonteMono { get; } = new("Consolas, Cascadia Mono, Courier New, monospace");

    /// <summary>Os papéis de cor: a cor clássica de cada um. Toda paleta dá a sua cor para cada papel.</summary>
    public const string Fundo0 = "#11111B", Fundo1 = "#181825", Fundo2 = "#1E1E2E", Sup0 = "#313244", Sup1 = "#45475A", Sup2 = "#585B70",
        Mudo = "#6C7086", Texto3 = "#A6ADC8", Texto2 = "#BAC2DE", Texto = "#CDD6F4", Azul = "#89B4FA", Verde = "#A6E3A1", Vermelho = "#F38BA8",
        Amarelo = "#F9E2AF", Laranja = "#FAB387", Roxo = "#CBA6F7", Ceu = "#89DCEB", Turquesa = "#94E2D5", Rosa = "#F5C2E7";

    private static readonly string[] Papeis =
        [Fundo0, Fundo1, Fundo2, Sup0, Sup1, Sup2, Mudo, Texto3, Texto2, Texto, Azul, Verde, Vermelho, Amarelo, Laranja, Roxo, Ceu, Turquesa, Rosa];

    /// <summary>Monta um tema a partir das 19 cores, na ordem de <see cref="Papeis"/>.</summary>
    private static TemaVisual T(string id, string nome, string descricao, bool claro, int raio, string fonte, bool lateral, string cores)
    {
        string[] c = cores.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (c.Length != Papeis.Length) throw new ArgumentException($"O tema {id} tem {c.Length} cores; são {Papeis.Length}.");
        var mapa = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < c.Length; i++) mapa[Papeis[i]] = "#" + c[i];
        return new TemaVisual(id, nome, descricao, claro, raio, fonte, lateral, mapa);
    }

    private const string FonteNormal = "";

    /// <summary>A lista que aparece na janela 🎨 Aparência. O primeiro é o padrão.</summary>
    public static readonly IReadOnlyList<TemaVisual> Todos =
    [
        T("classico", "Clássico noturno", "O visual de sempre: escuro, azulado e colorido.", false, 4, FonteNormal, false,
            "11111B 181825 1E1E2E 313244 45475A 585B70 6C7086 A6ADC8 BAC2DE CDD6F4 89B4FA A6E3A1 F38BA8 F9E2AF FAB387 CBA6F7 89DCEB 94E2D5 F5C2E7"),
        T("branco", "Branco minimalista", "Tudo branco e limpo, com uma cor de destaque só. Quase sem enfeite.", true, 2, FonteNormal, false,
            "F3F4F6 F9FAFB FFFFFF E5E7EB D1D5DB 9CA3AF 6B7280 4B5563 374151 111827 2563EB 15803D B91C1C 92400E C2410C 6D28D9 0E7490 0F766E BE185D"),
        T("guiado", "Guiado (mais intuitivo)", "Claro, com as abas numa coluna à esquerda, como um índice, e botões bem marcados.", true, 8, FonteNormal, true,
            "DBEAFE EFF6FF F8FAFC DCE5F2 C3D0E3 94A3B8 64748B 475569 334155 0F172A 1D4ED8 166534 B91C1C 854D0E C2410C 7E22CE 0369A1 0F766E BE185D"),
        T("latte", "Claro suave", "Claro de tons quentes, descansa a vista durante o dia.", true, 6, FonteNormal, false,
            "DCE0E8 E6E9EF EFF1F5 CCD0DA BCC0CC ACB0BE 7C7F93 5C5F77 4C4F69 2B2D42 1E66F5 2F7D1F C8102F 8A5A00 C84A00 7A2BD6 04708F 0F7670 B5309A"),
        T("papel", "Papel antigo", "Bege de caderno com tinta marrom. Combina com jogos de terror e de época.", true, 3, "Georgia, Times New Roman, serif", false,
            "E4D8C0 EDE3CE F6EEDD DCCFB4 CBBB9C B3A180 7F6F55 5F513B 4A3E2C 2C2317 8A3B12 4F6B1E 9B1C1C 7A5A00 A94C10 6B3A87 2F6775 2F6F62 9C2F66"),
        T("neon", "Neon de fliperama", "Roxo profundo com ciano e rosa elétricos. O mais chamativo de todos.", false, 10, FonteNormal, false,
            "0B0620 120A2E 1A1040 2A1A5E 3B2780 5A44A8 8878C8 C2B8EC DAD4F7 F5F3FF 22D3EE 4ADE80 FF4D8D FDE047 FB923C E879F9 67E8F9 2DD4BF F9A8D4"),
        T("aurora", "Aurora", "Azul-noite com verde e violeta suaves, cantos bem redondos.", false, 12, FonteNormal, false,
            "071421 0C1C2C 11263A 1C3A52 2A4F6C 3F6A8A 6E93AE A9C4D6 C4D9E6 E8F3F8 5EC8F2 5EEAB0 FF7F9F FFE08A FFB07A B9A2FF 7FE3F2 6FE7D2 F6B8E0"),
        T("terminal", "Terminal âmbar", "Preto com letras âmbar e fonte de máquina de escrever, como um monitor antigo.", false, 0, "Consolas, Courier New, monospace", false,
            "050400 0B0800 120E02 2B2206 40330B 5C4A12 8F7524 C9A63E DDB94A FFD166 FFB000 B8E04A FF6B4A FFE08A FF9A3C E0B060 F0D060 C8D060 F0B080"),
        T("floresta", "Floresta", "Verde-musgo escuro e tons de terra, calmo e orgânico.", false, 6, FonteNormal, false,
            "0D1510 121C16 18261D 263A2C 34503D 4B6B55 78957F ADC4B2 C6D8C9 E6F0E6 7FC8A9 A3D977 F08A7A EFD98A E8A86F C4A8E0 8FD3C8 86D0B0 E8B4C4"),
        T("contraste", "Alto contraste", "Preto puro, branco puro e amarelo. Para ler com mais facilidade.", false, 2, FonteNormal, false,
            "000000 000000 000000 1F1F1F 333333 666666 BFBFBF E6E6E6 F2F2F2 FFFFFF FFFF00 00FF66 FF5C5C FFFF66 FFAA33 FF80FF 66FFFF 33FFCC FF99DD"),
    ];

    private static readonly object Trava = new();
    private static readonly Dictionary<string, SolidColorBrush> Pinceis = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>O tema em uso.</summary>
    public static TemaVisual Atual { get; private set; } = Todos[0];

    /// <summary>A janela e os painéis podem reagir à troca (por exemplo, pôr as abas de lado).</summary>
    public static event Action? Mudou;

    /// <summary>Abas numa coluna à esquerda, em vez de em cima. Cada tema tem o seu padrão; o usuário pode mudar.</summary>
    public static bool AbasLaterais { get; private set; }

    /// <summary>Os avisos que aparecem flutuando quando uma ação termina.</summary>
    public static bool AvisosFlutuantes { get; private set; } = true;

    /// <summary>O pincel compartilhado de uma cor da interface: acompanha o tema. Quem precisa mudar a opacidade usa <see cref="Cor"/>.</summary>
    public static IBrush Pincel(string hex)
    {
        // fora da thread da interface (um ViewModel criado num teste [Fact], 09/11/2026) o SolidColorBrush não pode nascer: o
        // construtor dele confere a thread e estourava, e no construtor estático de quem chamou isso quebrava o tipo para o
        // resto do processo. Lá vai uma cor imutável (não acompanha a troca de tema, que só acontece na interface).
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) return new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Cor(hex));
        lock (Trava)
        {
            if (!Pinceis.TryGetValue(hex, out var p))
            {
                p = new SolidColorBrush(Cor(hex));
                Pinceis[hex] = p;
            }
            return p;
        }
    }

    /// <summary>A cor da interface no tema atual; uma cor fora da paleta vai para o papel mais parecido, ou fica como está.</summary>
    public static Color Cor(string hex) => Mapear(hex, Atual);

    /// <summary>A mesma conta, para um tema qualquer (a prévia da janela de Aparência mostra todos).</summary>
    public static Color Mapear(string hex, TemaVisual tema)
    {
        Color original = Color.Parse(hex);
        if (tema == Todos[0]) return original;
        string opaca = $"#{original.R:X2}{original.G:X2}{original.B:X2}";
        if (!tema.Cores.TryGetValue(opaca, out string? nova))
        {
            nova = MaisParecida(original, tema);
            if (nova == null) return original;
        }
        Color c = Color.Parse(nova);
        return Color.FromArgb(original.A, c.R, c.G, c.B);
    }

    /// <summary>As cores soltas da interface (um azul de botão, um fundo esverdeado) seguem o papel mais perto; preto e branco puros, não.</summary>
    private static string? MaisParecida(Color c, TemaVisual tema)
    {
        if ((c.R == 0 && c.G == 0 && c.B == 0) || (c.R == 255 && c.G == 255 && c.B == 255)) return null;
        string? melhor = null;
        int menor = 70 * 70;
        foreach (string papel in Papeis)
        {
            Color p = Color.Parse(papel);
            int d = (p.R - c.R) * (p.R - c.R) + (p.G - c.G) * (p.G - c.G) + (p.B - c.B) * (p.B - c.B);
            if (d < menor)
            {
                menor = d;
                melhor = tema.Cores[papel];
            }
        }
        return melhor;
    }

    /// <summary>Lê a escolha guardada e aplica; o tema que não existe mais volta para o padrão.</summary>
    public static void AplicarGuardado(EngineConfig cfg)
    {
        AvisosFlutuantes = cfg.AvisosFlutuantes;
        Aplicar(cfg.TemaVisual, cfg.AbasLaterais);
    }

    /// <summary>Troca o tema na hora, em todas as janelas abertas. <paramref name="lateral"/> nulo usa o padrão do tema.</summary>
    public static void Aplicar(string? id, bool? lateral = null)
    {
        TemaVisual tema = Todos.FirstOrDefault(t => t.Id == id) ?? Todos[0];
        Atual = tema;
        AbasLaterais = lateral ?? tema.AbasLaterais;
        lock (Trava)
        {
            foreach (var (hex, p) in Pinceis) p.Color = Cor(hex);
        }
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = tema.Claro ? ThemeVariant.Light : ThemeVariant.Dark;
            Color destaque = Cor(Azul);
            app.Resources["SystemAccentColor"] = destaque;
            app.Resources["SystemAccentColorDark1"] = destaque;
            app.Resources["SystemAccentColorDark2"] = destaque;
            app.Resources["SystemAccentColorDark3"] = destaque;
            app.Resources["SystemAccentColorLight1"] = destaque;
            app.Resources["SystemAccentColorLight2"] = destaque;
            app.Resources["SystemAccentColorLight3"] = destaque;
            app.Resources["ControlCornerRadius"] = new CornerRadius(tema.Raio);
            app.Resources["OverlayCornerRadius"] = new CornerRadius(tema.Raio);
            if (tema.Fonte.Length > 0) app.Resources["ContentControlThemeFontFamily"] = new FontFamily(tema.Fonte);
            else app.Resources.Remove("ContentControlThemeFontFamily");
        }
        Mudou?.Invoke();
    }

    /// <summary>Guarda a escolha no config.json e aplica.</summary>
    public static void Escolher(string id, bool lateral, bool avisos, string? arquivo = null)
    {
        EngineConfig cfg = EngineConfig.Load(arquivo);
        cfg.TemaVisual = id;
        cfg.AbasLaterais = lateral;
        cfg.AvisosFlutuantes = avisos;
        cfg.Save(arquivo);
        AvisosFlutuantes = avisos;
        Aplicar(id, lateral);
    }

    /// <summary>O contraste da norma WCAG entre duas cores: 1 (iguais) a 21 (preto e branco).</summary>
    public static double Contraste(Color a, Color b)
    {
        static double L(Color c)
        {
            static double Canal(byte v)
            {
                double s = v / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Canal(c.R) + 0.7152 * Canal(c.G) + 0.0722 * Canal(c.B);
        }
        double x = L(a), y = L(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}

/// <summary>Um tema: as cores por papel e o que muda além delas.</summary>
public sealed record TemaVisual(string Id, string Nome, string Descricao, bool Claro, int Raio, string Fonte, bool AbasLaterais, IReadOnlyDictionary<string, string> Cores)
{
    /// <summary>A cor deste tema para um papel (para a prévia da janela de Aparência).</summary>
    public IBrush Amostra(string papel) => Tema.Pincel(Cores[papel]);
}

/// <summary>A cor da interface no XAML: <c>{tm:C 313244}</c>. Devolve o pincel compartilhado, que acompanha o tema.</summary>
public sealed class C : MarkupExtension
{
    private readonly string _hex;

    public C(string hex) => _hex = "#" + hex;

    public override object ProvideValue(IServiceProvider serviceProvider) => Tema.Pincel(_hex);
}
