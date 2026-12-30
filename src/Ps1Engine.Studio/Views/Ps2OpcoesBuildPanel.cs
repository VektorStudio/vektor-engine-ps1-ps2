using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Luz;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// DS11 c (20/11/2026, docs/ps2/STUDIO_LACUNAS_PS2.md): a sub-aba 🔧 Build avançado do ⚙ Projeto do PS2. Dá tela ao que só
/// o ps2projeto.json ou o make da linha de comando mudavam:
/// <list type="bullet">
/// <item>o modelo da luz (LUZ: sh ou o Half-Lambert), o quadro em paralelo (SOBREPOR, só com a VU1) e o UCAB;</item>
/// <item>a oclusão de ambiente e o rebote de cor (calculados no PC no build; custo zero por quadro);</item>
/// <item>o terreno: o lado em metros, a altura do branco e os vértices por lado.</item>
/// </list>
/// Os padrões são os do Makefile e do Core: sem mexer aqui, o jogo sai igual. Gravar mexe só nesses campos.
/// </summary>
public sealed class Ps2OpcoesBuildPanel : UserControl
{
    private readonly string _pasta;
    private readonly ComboBox _luz = new() { Name = "BuildLuzCombo", ItemsSource = new[] { "sh (o padrão)", "hl (Half-Lambert: a sombra mais clara)" }, MinWidth = 300 };
    private readonly CheckBox _sobrepor = new() { Name = "BuildSobreporBox", Content = "Quadro em paralelo (SOBREPOR; só com o desenho pela VU1)" };
    private readonly CheckBox _ucab = new() { Name = "BuildUcabBox", Content = "Pacotes da VU1 pelo UCAB (escrita sem cache, de 64 em 64 bytes)" };
    private readonly CheckBox _fieldRender = new() { Name = "BuildFieldRenderBox", Content = "Field Rendering 480i (offset 0,5 px por campo + letterbox GS opcional)" };
    private readonly TextBlock _hwInfo = new() { Name = "BuildHwInfoText", TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private readonly CheckBox _oclusao = new() { Name = "BuildOclusaoBox", Content = "Ligar a oclusão de ambiente (escurece os cantos e os vãos)" };
    private readonly CheckBox _luzMapa = new() { Name = "BuildLuzMapaBox", Content = "Luz das lâmpadas em lightmap (sombra nítida no meio do triângulo; um 2º passe no console)" };
    private readonly NumericUpDown _aoRaio = Numero("BuildAoRaio", 0.05m, 10m, 0.1m, "0.##"), _aoRaios = Numero("BuildAoRaios", 8, 1024, 8, "0");
    private readonly NumericUpDown _aoForca = Numero("BuildAoForca", 0, 1, 0.05m, "0.##"), _aoRebote = Numero("BuildAoRebote", 0, 1, 0.05m, "0.##");
    private readonly NumericUpDown _terTamanho = Numero("BuildTerrenoTamanho", 4, 1024, 4, "0.#"), _terAltura = Numero("BuildTerrenoAltura", 0, 256, 0.5m, "0.#");
    private readonly NumericUpDown _terLado = Numero("BuildTerrenoLado", 2, Ps2Terreno.LadoMax, 1, "0");
    private readonly TextBlock _problemas = new() { Name = "BuildProblemasText", TextWrapping = TextWrapping.Wrap, FontSize = 12 };

    /// <summary>A última mensagem (vai para o rodapé da janela).</summary>
    public event Action<string>? StatusMudou;

    public Ps2OpcoesBuildPanel(string pasta)
    {
        _pasta = pasta;
        Name = "Ps2OpcoesBuildRaiz";
        var pilha = new StackPanel { Margin = new Thickness(8), Spacing = 8, MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left };
        pilha.Children.Add(Dica("Opções de quem mede e ajusta o jogo. Os padrões são os da engine: sem mexer aqui, o jogo sai igual. Valem na próxima compilação."));

        pilha.Children.Add(Titulo("💡 A luz e o desempenho"));
        pilha.Children.Add(Linha("Modelo da luz no começo:", _luz));
        pilha.Children.Add(Dica("O Half-Lambert deixa o lado da sombra mais claro (mais fácil de ver no escuro). O jogo troca durante a partida pelo ps2.luz_modo."));
        pilha.Children.Add(_sobrepor);
        pilha.Children.Add(Dica("O EE monta o quadro seguinte enquanto a VU1 e o GS desenham este. O ganho só se mede no console: no Play! do gate o percurso do Farol teve 2 quadros de 33 ms com ele (21/10). Confira o FPS no console antes de deixar ligado (regra 5)."));
        pilha.Children.Add(_ucab);
        pilha.Children.Add(Dica("Opção de quem mede desempenho: o UCABTEST do registro mostra o tempo. Desligado é o padrão."));

        pilha.Children.Add(Titulo("⚡ Otimizações seguras de hardware PS2 (SPR, VU0, Bloom 1/4, Z)"));
        pilha.Children.Add(_fieldRender);
        pilha.Children.Add(Dica("Alterna offset vertical em +0,5 px (8 em 1/16 px) nos campos 480i e habilita ps2.letterbox(32) (-14% fillrate GS) ou ps2.letterbox(48) (-21% fillrate GS)."));
        _hwInfo.FontFamily = Tema.FonteMono;
        _hwInfo.Text =
            "Bloom 1/4 res (já ativo em efeitos.c): 160×112 (1/16 do fillrate) -> ps2.bloom(forca, limiar)\n" +
            "Scratchpad 16 KB (0x70000000): culling de esferas em lote VU0 SIMD -> ps2.cull_esferas(...)\n" +
            "Z-buffer eDRAM (640×448): PSMZ32 = 1120 KiB (compatível .FND) | PSMZ16 = 560 KiB (-560 KiB, incompatível .FND)";
        pilha.Children.Add(_hwInfo);
        var copiarHw = new Button { Content = "📋 Copiar snippets Lua (HW PS2)" };
        copiarHw.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb)
            {
                await cb.SetTextAsync(
                    "ps2.field_render(true)\n" +
                    "ps2.letterbox(32) -- 640x384 (-14% fillrate GS)\n" +
                    "ps2.bloom(48, 180) -- bloom 1/4 res 160x112\n" +
                    "local vis = ps2.cull_esferas(cx, cy, cz, 20.0, { {1,0,2,0.5}, {30,0,0,1.0} })\n" +
                    "local u, p, cap = ps2.spr_stats()\n" +
                    "local bytes, econ, okFnd = ps2.z_orcamento(2) -- 2 = PSMZ16\n");
                StatusMudou?.Invoke("📋 Snippets Lua de hardware PS2 copiados.");
            }
        };
        pilha.Children.Add(copiarHw);

        pilha.Children.Add(Titulo("🌑 A oclusão de ambiente"));
        pilha.Children.Add(_oclusao);
        pilha.Children.Add(Linha("Raio (m) e raios por ponto:", _aoRaio, _aoRaios));
        pilha.Children.Add(Linha("Força e rebote de cor (0 a 1):", _aoForca, _aoRebote));
        pilha.Children.Add(_luzMapa);
        pilha.Children.Add(Dica("Calculada no PC na compilação, para cada objeto de cada sala, e gravada nas cores dos vértices: no console não custa nada por quadro, mas a compilação demora mais. A prévia da luz da 🏠 Cena mostra o resultado."));

        pilha.Children.Add(Titulo("🏔 O terreno"));
        pilha.Children.Add(Linha("Lado em metros:", _terTamanho));
        pilha.Children.Add(Linha("Altura do branco (m):", _terAltura));
        pilha.Children.Add(Linha("Vértices por lado:", _terLado));
        pilha.Children.Add(Dica($"O mapa de altura (assets/terreno/altura.png, em 🗺 Mundo → 🏔 Terreno) vira uma grade com estes vértices por lado (até {Ps2Terreno.LadoMax}: {Ps2Terreno.LadoMax - 1} x {Ps2Terreno.LadoMax - 1} células) e este tamanho; o preto fica em 0 e o branco na altura dada."));

        pilha.Children.Add(_problemas);
        var gravar = new Button { Name = "BuildGravarBotao", Content = "💾 Gravar as opções", Background = Tema.Pincel(Tema.Azul), Foreground = Tema.Pincel(Tema.Fundo0) };
        gravar.Classes.Add("acao");
        gravar.Click += (_, _) => Gravar();
        pilha.Children.Add(gravar);
        Content = new ScrollViewer { Content = pilha };
        foreach (NumericUpDown n in new[] { _aoRaio, _aoRaios, _aoForca, _aoRebote, _terTamanho, _terAltura, _terLado })
            n.ValueChanged += (_, _) => Conferir();
        _sobrepor.IsCheckedChanged += (_, _) => Conferir();
        Ler();
    }

    private static NumericUpDown Numero(string nome, decimal min, decimal max, decimal passo, string formato) =>
        new() { Name = nome, Minimum = min, Maximum = max, Increment = passo, FormatString = formato, Width = 120 };

    private static TextBlock Titulo(string t) => Pecas.Titulo(t);

    private static TextBlock Dica(string t)
    {
        var d = new TextBlock { Text = t };
        d.Classes.Add("dica");
        return d;
    }

    private static StackPanel Linha(string rotulo, params Control[] controles)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        s.Children.Add(new TextBlock { Text = rotulo, VerticalAlignment = VerticalAlignment.Center, MinWidth = 220 });
        foreach (Control c in controles) s.Children.Add(c);
        return s;
    }

    /// <summary>Relê o ps2projeto.json.</summary>
    public void Ler()
    {
        Ps2ProjetoInfo i = Ps2Projeto.Info(_pasta) ?? new Ps2ProjetoInfo();
        _luz.SelectedIndex = string.Equals(i.Luz, "hl", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _sobrepor.IsChecked = i.Sobrepor;
        _ucab.IsChecked = i.Ucab;
        _fieldRender.IsChecked = i.FieldRender;
        _oclusao.IsChecked = i.Oclusao.Ligada;
        _luzMapa.IsChecked = i.Oclusao.LuzMapa;
        _aoRaio.Value = (decimal)i.Oclusao.Raio;
        _aoRaios.Value = i.Oclusao.Raios;
        _aoForca.Value = (decimal)i.Oclusao.Forca;
        _aoRebote.Value = (decimal)i.Oclusao.Rebote;
        _terTamanho.Value = (decimal)i.TerrenoTamanho;
        _terAltura.Value = (decimal)i.TerrenoAltura;
        _terLado.Value = i.TerrenoLado;
        Conferir();
    }

    private OclusaoParametros Parametros() =>
        new((float)(_aoRaio.Value ?? 1), (int)(_aoRaios.Value ?? 64), (float)(_aoForca.Value ?? 1), (float)(_aoRebote.Value ?? 0.6m));

    /// <summary>Os problemas que o build recusaria (vazio = certo).</summary>
    public List<string> Conferir()
    {
        var p = Parametros().Validar();
        string desenho = (Ps2Projeto.Info(_pasta)?.Desenho ?? "vu1").Trim().ToLowerInvariant();
        if (_sobrepor.IsChecked == true && desenho != "vu1")
            p.Add($"o quadro em paralelo só existe com o desenho pela VU1 (o projeto está com \"{desenho}\", em 🖥 Tela e desenho)");
        if ((_terTamanho.Value ?? 0) <= 0) p.Add("o lado do terreno tem de ser maior que 0");
        _problemas.Text = p.Count == 0 ? "✓ As opções estão certas." : "✕ " + string.Join("\n✕ ", p);
        _problemas.Foreground = Tema.Pincel(p.Count == 0 ? Tema.Verde : Tema.Vermelho);
        return p;
    }

    /// <summary>Grava só estes campos no ps2projeto.json (recusa com problema).</summary>
    public bool Gravar()
    {
        List<string> p = Conferir();
        if (p.Count > 0)
        {
            StatusMudou?.Invoke("✕ As opções não foram gravadas: " + p[0]);
            return false;
        }
        Ps2ProjetoInfo i = Ps2Projeto.Info(_pasta) ?? new Ps2ProjetoInfo();
        i.Luz = _luz.SelectedIndex == 1 ? "hl" : null;
        i.Sobrepor = _sobrepor.IsChecked == true;
        i.Ucab = _ucab.IsChecked == true;
        i.FieldRender = _fieldRender.IsChecked == true;
        OclusaoParametros a = Parametros();
        i.Oclusao = new OclusaoOpcao { Ligada = _oclusao.IsChecked == true, Raio = a.Raio, Raios = a.Raios, Forca = a.Forca, Rebote = a.Rebote, LuzMapa = _luzMapa.IsChecked == true };
        i.TerrenoTamanho = (float)(_terTamanho.Value ?? 64);
        i.TerrenoAltura = (float)(_terAltura.Value ?? 8);
        i.TerrenoLado = (int)(_terLado.Value ?? Ps2Terreno.LadoMax);
        Ps2Projeto.Salvar(_pasta, i);
        StatusMudou?.Invoke("✓ Opções do build gravadas; valem na próxima compilação.");
        return true;
    }
}
