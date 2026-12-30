using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;

namespace Ps1Engine.Studio.Idiomas;

/// <summary>
/// Os idiomas da interface do Studio (03/12/2026, DT-07). As telas são escritas em português; com outro idioma escolhido,
/// todo texto que um controle recebe (do XAML, dos modelos do App.axaml ou do código C#) passa pelo dicionário
/// Idiomas/&lt;idioma&gt;.json (o texto em português é a chave; tools/i18n/extrair_textos.py --faltam lista o que falta). O que
/// não está no dicionário (os textos montados com números, o registro) fica em português. O SetCurrentValue não desfaz as
/// ligações ({Binding}).
/// </summary>
public static class Traducao
{
    private static Dictionary<string, string> _dic = new();

    /// <summary>O idioma carregado (pt-BR quando não há dicionário).</summary>
    public static string Idioma { get; private set; } = "pt-BR";

    /// <summary>Carrega o dicionário do idioma e liga a tradução em toda janela e painel que abrir.</summary>
    public static void Iniciar(string idioma)
    {
        if (Carregar(idioma)) LigarTroca();
    }

    private static bool _ligada;

    /// <summary>Passa a traduzir todo texto que um controle recebe (uma vez só; sem dicionário não troca nada).</summary>
    public static void LigarTroca()
    {
        if (_ligada) return;
        _ligada = true;
        // todo texto que muda (o do XAML ao carregar e o que o código põe nos painéis montados em C#) passa pelo dicionário
        Ligar(TextBlock.TextProperty);
        Ligar(Run.TextProperty);
        Ligar(ContentControl.ContentProperty);
        Ligar(HeaderedContentControl.HeaderProperty);
        Ligar(HeaderedSelectingItemsControl.HeaderProperty);
        Ligar(HeaderedItemsControl.HeaderProperty);
        Ligar(TextBox.WatermarkProperty);
        Ligar(Window.TitleProperty);
        Ligar(ToolTip.TipProperty);
        Ligar(ToggleSwitch.OnContentProperty);
        Ligar(ToggleSwitch.OffContentProperty);
    }

    private static void Ligar(AvaloniaProperty p) =>
        p.Changed.Subscribe(new Observador(e =>
        {
            // o TextBox (e o TextPresenter dele) dividem o TextBlock.TextProperty: o que se digita nunca é traduzido
            if (_trocando || e.Sender is TextBox or Avalonia.Controls.Presenters.TextPresenter
                || e.NewValue is not string s || s.Length == 0) return;
            string t = T(s);
            if (ReferenceEquals(t, s)) return;
            _trocando = true; // a troca dispara o Changed de novo: sem cadeia (A→B, B→A)
            try { e.Sender.SetCurrentValue(p, t); }
            finally { _trocando = false; }
        }));

    private static bool _trocando;

    private sealed class Observador(Action<AvaloniaPropertyChangedEventArgs> f) : IObserver<AvaloniaPropertyChangedEventArgs>
    {
        public void OnNext(AvaloniaPropertyChangedEventArgs e) => f(e);
        public void OnCompleted() { }
        public void OnError(Exception error) { }
    }

    /// <summary>
    /// Lê o &lt;idioma&gt;.json da pasta, ou o embutido no Studio sem pasta; falso no português ou sem o dicionário.
    /// </summary>
    public static bool Carregar(string idioma, string? pasta = null)
    {
        _dic = new();
        Idioma = "pt-BR";
        if (string.IsNullOrWhiteSpace(idioma) || idioma.Equals("pt-BR", StringComparison.OrdinalIgnoreCase)) return false;
        Stream? s = pasta != null
            ? (File.Exists(Path.Combine(pasta, idioma + ".json")) ? File.OpenRead(Path.Combine(pasta, idioma + ".json")) : null)
            : typeof(Traducao).Assembly.GetManifestResourceStream($"Idiomas.{idioma}.json");
        if (s == null) return false;
        using (s) _dic = JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? new();
        Idioma = idioma;
        return _dic.Count > 0;
    }

    /// <summary>O texto no idioma escolhido (para os textos montados no código); o próprio quando não há tradução.</summary>
    public static string T(string texto)
    {
        if (_dic.Count == 0 || string.IsNullOrEmpty(texto)) return texto;
        string t = texto.Trim();
        if (!_dic.TryGetValue(t, out var tr) || tr == t) return texto;
        return t.Length == texto.Length ? tr : texto.Replace(t, tr);
    }

    private static void Trocar(AvaloniaObject o, AvaloniaProperty p)
    {
        if (o.GetValue(p) is string s && s.Length > 0)
        {
            string t = T(s);
            if (!ReferenceEquals(t, s)) o.SetCurrentValue(p, t);
        }
    }

    /// <summary>Traduz os textos fixos do controle e de tudo dentro dele.</summary>
    public static void Aplicar(ILogical raiz)
    {
        if (_dic.Count == 0) return;
        foreach (var l in raiz.GetSelfAndLogicalDescendants())
        {
            if (l is not Control c) continue;
            Trocar(c, ToolTip.TipProperty);
            switch (c)
            {
                case Window w: Trocar(w, Window.TitleProperty); break;
                case TextBlock tb:
                    Trocar(tb, TextBlock.TextProperty);
                    if (tb.Inlines != null)
                        foreach (var i in tb.Inlines)
                            if (i is Run r) Trocar(r, Run.TextProperty);
                    break;
                case TextBox tx: Trocar(tx, TextBox.WatermarkProperty); break;
            }
            if (c is HeaderedContentControl hc) Trocar(hc, HeaderedContentControl.HeaderProperty);
            if (c is HeaderedSelectingItemsControl hs) Trocar(hs, HeaderedSelectingItemsControl.HeaderProperty);
            if (c is HeaderedItemsControl hi) Trocar(hi, HeaderedItemsControl.HeaderProperty);
            if (c is ContentControl cc) Trocar(cc, ContentControl.ContentProperty);
        }
    }
}
