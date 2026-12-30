using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit;
using Ps1Engine.Core.Build;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O 📝 Editor de código da janela do PS2, par do Editor C/C++ do PS1: a árvore dos .c, .h, .cpp e .lua do projeto (as
/// pastas src/ e scripts/), e o texto num TextEditor (AvaloniaEdit) para abrir, mudar e salvar (Ctrl+S). Os arquivos que
/// o build escreve (os *_ia.c e os outros com o cabeçalho "AUTO-GERADO pelo PS1 Engine Studio") abrem só para leitura:
/// a próxima compilação passaria por cima. Ao trocar de arquivo com mudanças não salvas, o texto fica guardado aqui
/// (até salvar ou fechar o Studio) e o Status avisa.
/// </summary>
public sealed class Ps2EditorCodigoPanel : UserControl
{
    /// <summary>As extensões que a árvore mostra.</summary>
    public static readonly string[] Extensoes = [".c", ".h", ".cpp", ".lua"];

    /// <summary>As pastas do projeto que a árvore mostra.</summary>
    public static readonly string[] Pastas = ["src", "scripts"];

    /// <summary>O começo do cabeçalho que o Ps2Projeto põe nos arquivos que ele gera.</summary>
    public const string MarcaGerado = "AUTO-GERADO pelo PS1 Engine Studio";

    /// <summary>O aviso fixo sobre o 🔄 Atualizar a engine (ver Ps2Window.Engine.cs e AtualizarEngine).</summary>
    public const string AvisoEngine =
        "ℹ O \"🔄 Atualizar a engine do projeto\" (⚙ Projeto → 🔧 Ferramentas) troca os arquivos da engine que estiverem " +
        "diferentes do modelo e guarda os antigos em " + AtualizarEngine.PastaDaCopia + "/<data>/ dentro do projeto: " +
        "uma mudança sua num arquivo da engine sai do src/ e fica lá, na cópia.";

    /// <summary>Definição de snippet/documentação rápida do runtime PS2 (Lua / C99).</summary>
    public sealed record SnippetPs2(string Id, string Titulo, string Linguagem, string Assinatura, string Descricao, string Codigo);

    /// <summary>Catálogo de snippets das APIs PS2 clean-room (OBB, projeção tela, banco de variáveis RAM).</summary>
    public static readonly IReadOnlyList<SnippetPs2> SnippetsPs2 =
    [
        new(
            "obb_colisao",
            "Colisão OBB 2 fases (Lua)",
            "Lua",
            "ps2.obb_colisao(ax,ay,az, ahx,ahy,ahz, ayaw, bx,by,bz, bhx,bhy,bhz, byaw) -> hit, mtvx, mtvy, mtvz",
            "Broad-phase esfera + narrow-phase SAT 15 eixos em float simples (zero malloc). Devolve se colidiu e o vetor mínimo de separação (MTV) para afastar A de B. Ângulos yaw em radianos.",
            """
            -- Colisao OBB (2 fases: Esfera -> SAT 15 eixos)
            local hit, mx, my, mz = ps2.obb_colisao(
                ax, ay, az, ahx, ahy, ahz, ayaw,
                bx, by, bz, bhx, bhy, bhz, byaw
            )
            if hit then
                -- Afasta A de B usando o MTV
                ax = ax + mx
                ay = ay + my
                az = az + mz
            end
            """
        ),
        new(
            "mundo_para_tela",
            "Mundo 3D → Tela 640×448 (Lua)",
            "Lua",
            "ps2.mundo_para_tela(x, y, z) -> sx, sy, visivel",
            "Projeta uma coordenada 3D do mundo usando a matriz view_screen atual para pixels (640×448). Retorna visivel=false se estiver atrás da câmera ou fora da tela. Ideal para barras de vida e balões.",
            """
            -- Projecao 3D -> 2D (640x448) usando view_screen atual
            local sx, sy, visivel = ps2.mundo_para_tela(x, y + 1.8, z)
            if visivel then
                -- Use sx, sy para desenhar icone, texto ou barra de vida
            end
            """
        ),
        new(
            "vars_salvar_ler",
            "Banco rápido de variáveis + Memory Card (Lua)",
            "Lua",
            "ps2.vars_salvar(slot, tbl) | ps2.vars_ler(slot) | ps2.vars_mc_salvar() | ps2.vars_mc_ler()",
            "Guarda até 32 números por slot em 8 slots (1..8) em RAM estática (zero malloc). Chame ps2.vars_mc_salvar() / ps2.vars_mc_ler() para persistir o banco inteiro em VARS.BIN no Memory Card.",
            """
            -- Banco estatico em RAM: 8 slots (1..8) x 32 floats (zero malloc)
            local ok = ps2.vars_salvar(1, { 100, 42.5, 3 })
            if ok then
                local dados = ps2.vars_ler(1)
                local score = dados[1] or 0
                local tempo = dados[2] or 0
                local fase  = dados[3] or 1
                -- Persistir ou restaurar no Memory Card (VARS.BIN):
                local salvou, erro = ps2.vars_mc_salvar()
                -- local leu, erro = ps2.vars_mc_ler()
            end
            """
        ),
        new(
            "obb_c99",
            "Colisão OBB 2 fases (C99)",
            "C99",
            "Obb_DeYaw / Obb_Colide / Obb_ContemPonto (#include \"obb_ps2.h\")",
            "API nativa C99 (float simples, zero malloc) para portas giratórias, veículos, caixas rotacionadas e hitboxes de golpe. Use na sua lógica de jogo ou módulo em src/.",
            """
            #include "obb_ps2.h"

            Obb3D a, b;
            float mtv[3] = { 0.0f, 0.0f, 0.0f };
            Obb_DeYaw(&a, 0.0f, 0.5f, 0.0f, 0.5f, 0.5f, 1.0f, 0.0f);
            Obb_DeYaw(&b, 0.8f, 0.5f, 0.0f, 0.5f, 0.5f, 0.5f, 0.785398f);
            if (Obb_Colide(&a, &b, mtv)) {
                a.centro[0] += mtv[0];
                a.centro[1] += mtv[1];
                a.centro[2] += mtv[2];
            }
            """
        ),
        new(
            "hw_opt_ps2",
            "Otimizações Hardware PS2 (SPR/VU0/Field/Z)",
            "Lua",
            "ps2.field_render | ps2.letterbox | ps2.cull_esferas | ps2.spr_stats | ps2.z_orcamento",
            "Ativa Field Rendering 480i (offset subpixel 0,5 px), letterbox GS (32 px = -14% fillrate), culling em lote via VU0 SIMD na Scratchpad 16 KB (0x70000000) e consulta de orçamento eDRAM do Z-buffer.",
            """
            -- Otimizacoes seguras de hardware PS2 (zero malloc)
            ps2.field_render(true)
            ps2.letterbox(32) -- 640x384 (-14% fillrate GS; 0 = desligado)
            ps2.bloom(48, 180) -- bloom 1/4 res (160x112) ja integrado
            local vis = ps2.cull_esferas(cx, cy, cz, 20.0, { {1, 0, 2, 0.5}, {30, 0, 0, 1.0} })
            local usado, pico, cap = ps2.spr_stats()
            local bytes, econ, okFnd = ps2.z_orcamento(2) -- 0=PSMZ32, 2=PSMZ16
            """
        ),
    ];

    private readonly string _pasta;
    private readonly TreeView _arvore = new();
    private readonly TextEditor _editor = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private readonly TextBlock _titulo = new() { FontWeight = FontWeight.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _faixaLeitura = new() { IsVisible = false, Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(4) };
    private readonly TextBlock _textoLeitura = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private readonly Border _painelSnippets = new() { IsVisible = false, Padding = new Thickness(8), CornerRadius = new CornerRadius(4) };
    private readonly ComboBox _comboSnippets = new() { MinWidth = 240 };
    private readonly TextBlock _snipAssinatura = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _snipDescricao = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private readonly TextBox _snipCodigo = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 96, MaxHeight = 150, FontSize = 11 };

    /// <summary>O texto ainda não salvo de cada arquivo deixado de lado (caminho completo → texto).</summary>
    private readonly Dictionary<string, string> _naoSalvos = new(StringComparer.OrdinalIgnoreCase);

    private string? _atual;
    private string _textoDoDisco = string.Empty;

    public Ps2EditorCodigoPanel(string pasta)
    {
        _pasta = Path.GetFullPath(pasta);
        Background = Tema.Pincel(Tema.Fundo2);

        _editor.ShowLineNumbers = true;
        _editor.FontFamily = Tema.FonteMono;
        _editor.FontSize = 12;
        _editor.Foreground = Tema.Pincel(Tema.Texto);
        _editor.Background = Tema.Pincel(Tema.Fundo1);
        _editor.LineNumbersForeground = Tema.Pincel(Tema.Texto3);
        _editor.Padding = new Thickness(4, 8);
        _editor.IsReadOnly = true;
        _editor.HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        _editor.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;

        _status.Foreground = Tema.Pincel(Tema.Texto2);
        _titulo.Foreground = Tema.Pincel(Tema.Texto);
        _textoLeitura.Foreground = Tema.Pincel(Tema.Fundo0);
        _faixaLeitura.Background = Tema.Pincel(Tema.Amarelo);
        _faixaLeitura.Child = _textoLeitura;

        _arvore.Background = Tema.Pincel(Tema.Fundo1);
        _arvore.SelectionChanged += (_, _) =>
        {
            if (_arvore.SelectedItem is TreeViewItem { Tag: string rel }) Abrir(rel);
        };

        var aviso = new Border
        {
            Background = Tema.Pincel(Tema.Sup0),
            Padding = new Thickness(8, 4),
            CornerRadius = new CornerRadius(4),
            Child = new TextBlock { Text = AvisoEngine, TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = Tema.Pincel(Tema.Texto2) },
        };

        var barra = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        barra.Children.Add(Botao("💾 Salvar (Ctrl+S)", () => Salvar()));
        barra.Children.Add(Botao("↩ Voltar ao do disco", VoltarAoDisco));
        barra.Children.Add(Botao("🔄 Atualizar a lista", AtualizarLista));
        barra.Children.Add(Botao("⚡ Snippets PS2", () => _painelSnippets.IsVisible = !_painelSnippets.IsVisible));
        barra.Children.Add(_titulo);

        _painelSnippets.Background = Tema.Pincel(Tema.Sup0);
        _snipAssinatura.Foreground = Tema.Pincel(Tema.Amarelo);
        _snipDescricao.Foreground = Tema.Pincel(Tema.Texto2);
        _snipCodigo.FontFamily = Tema.FonteMono;
        _comboSnippets.ItemsSource = SnippetsPs2.Select(s => $"[{s.Linguagem}] {s.Titulo}").ToList();
        _comboSnippets.SelectionChanged += (_, _) => AtualizarSnippetSelecionado();
        _comboSnippets.SelectedIndex = 0;
        var snipTopo = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        snipTopo.Children.Add(_comboSnippets);
        snipTopo.Children.Add(Botao("⤵ Inserir no editor", InserirSnippetSelecionado));
        snipTopo.Children.Add(Botao("📋 Copiar", () => CopiarSnippetSelecionado()));
        _painelSnippets.Child = new StackPanel
        {
            Spacing = 4,
            Children = { snipTopo, _snipAssinatura, _snipDescricao, _snipCodigo },
        };

        var lado = new DockPanel { MinWidth = 200 };
        var tituloArvore = new TextBlock { Text = "📁 Código do projeto", Margin = new Thickness(6, 4), FontWeight = FontWeight.SemiBold, Foreground = Tema.Pincel(Tema.Texto) };
        DockPanel.SetDock(tituloArvore, Dock.Top);
        lado.Children.Add(tituloArvore);
        lado.Children.Add(_arvore);

        var direita = new DockPanel();
        foreach (Control c in new Control[] { aviso, barra, _painelSnippets, _faixaLeitura })
        {
            c.Margin = new Thickness(0, 0, 0, 6);
            DockPanel.SetDock(c, Dock.Top);
            direita.Children.Add(c);
        }
        DockPanel.SetDock(_status, Dock.Bottom);
        _status.Margin = new Thickness(0, 6, 0, 0);
        direita.Children.Add(_status);
        direita.Children.Add(_editor);

        var grade = new Grid { ColumnDefinitions = new ColumnDefinitions("240,6,*"), Margin = new Thickness(8) };
        grade.Children.Add(lado);
        var divisor = new GridSplitter { Background = Tema.Pincel(Tema.Sup0) };
        Grid.SetColumn(divisor, 1);
        grade.Children.Add(divisor);
        Grid.SetColumn(direita, 2);
        grade.Children.Add(direita);
        Content = grade;

        AddHandler(KeyDownEvent, AoApertarTecla, RoutingStrategies.Tunnel);
        AtualizarLista();
        Status = "Escolha um arquivo na árvore para abrir.";
    }

    /// <summary>O que aconteceu na última ação (também aparece embaixo do texto).</summary>
    public string Status
    {
        get => _status.Text ?? string.Empty;
        private set => _status.Text = value;
    }

    /// <summary>O arquivo aberto agora, relativo ao projeto (com '/'), ou nulo.</summary>
    public string? Atual => _atual == null ? null : Relativo(_atual);

    /// <summary>O arquivo aberto é gerado pelo build e não pode ser salvo daqui.</summary>
    public bool SomenteLeitura { get; private set; } = true;

    /// <summary>O texto no editor (os testes e a janela mudam por aqui).</summary>
    public string Texto
    {
        get => _editor.Text ?? string.Empty;
        set => _editor.Text = value;
    }

    /// <summary>O texto aberto tem mudanças que ainda não foram para o disco.</summary>
    public bool Modificado => _atual != null && !SomenteLeitura && Texto != _textoDoDisco;

    /// <summary>Os arquivos (relativos ao projeto) com texto não salvo guardado aqui, fora o aberto.</summary>
    public IReadOnlyList<string> NaoSalvos => [.. _naoSalvos.Keys.Select(Relativo).Order(StringComparer.Ordinal)];

    /// <summary>Os .c, .h, .cpp e .lua de src/ e scripts/ (com subpastas), relativos ao projeto, com '/'.</summary>
    public static List<string> ListarArquivos(string pasta)
    {
        var lista = new List<string>();
        foreach (string p in Pastas)
        {
            string dir = Path.Combine(pasta, p);
            if (!Directory.Exists(dir)) continue;
            lista.AddRange(Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Where(f => Extensoes.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .Select(f => Path.GetRelativePath(pasta, f).Replace('\\', '/'))
                .Order(StringComparer.OrdinalIgnoreCase));
        }
        return lista;
    }

    /// <summary>
    /// O arquivo é escrito pelo build: os da regra do AtualizarEngine (os *_ia.c, *_data.c e a lista dele) ou os que
    /// começam com o cabeçalho do Ps2Projeto ("AUTO-GERADO pelo PS1 Engine Studio").
    /// </summary>
    public static bool EhGerado(string pasta, string arquivo)
    {
        string completo = Path.IsPathRooted(arquivo) ? arquivo : Path.Combine(pasta, arquivo);
        string rel = Path.GetRelativePath(pasta, completo).Replace('\\', '/');
        if (AtualizarEngine.Gerado(rel, ps2: true)) return true;
        if (!File.Exists(completo)) return false;
        using var leitor = new StreamReader(completo);
        var inicio = new char[400];
        int lidos = leitor.ReadBlock(inicio, 0, inicio.Length);
        return new string(inicio, 0, lidos).Contains(MarcaGerado, StringComparison.Ordinal);
    }

    /// <summary>
    /// Abre um arquivo do projeto (relativo ou completo). Se o aberto tinha mudanças, elas ficam guardadas aqui e o
    /// Status avisa; voltando a ele, o texto guardado volta. Devolve false (com o motivo no Status) se não abriu.
    /// </summary>
    public bool Abrir(string arquivo)
    {
        string completo = Path.GetFullPath(Path.IsPathRooted(arquivo) ? arquivo : Path.Combine(_pasta, arquivo));
        string rel = Relativo(completo);
        if (!Extensoes.Contains(Path.GetExtension(completo).ToLowerInvariant()))
        {
            Status = $"✖ {rel}: o editor abre só {string.Join(", ", Extensoes)}.";
            return false;
        }
        if (string.Equals(completo, _atual, StringComparison.OrdinalIgnoreCase)) return true;
        string conteudo;
        try
        {
            conteudo = File.ReadAllText(completo);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"✖ {rel} não abriu: {e.Message}";
            return false;
        }

        string guardou = string.Empty;
        if (_atual != null && Modificado)
        {
            _naoSalvos[_atual] = Texto;
            guardou = $"⚠ {Relativo(_atual)} tem mudanças não salvas: ficaram guardadas aqui (volte a ele e salve com Ctrl+S). ";
        }

        _atual = completo;
        _textoDoDisco = conteudo;
        SomenteLeitura = EhGerado(_pasta, completo);
        bool voltou = _naoSalvos.Remove(completo, out string? guardado);
        Texto = voltou ? guardado! : conteudo;
        _editor.IsReadOnly = SomenteLeitura;
        _editor.ScrollToHome();
        _titulo.Text = (SomenteLeitura ? "🔒 " : "📝 ") + rel;
        _faixaLeitura.IsVisible = SomenteLeitura;
        _textoLeitura.Text = SomenteLeitura
            ? $"🔒 {rel} é escrito pelo build (Compilar): só leitura. Uma mudança aqui seria apagada na próxima compilação; mude a origem dele (o jogo.lua, os assets, a Produção IA) e compile de novo."
            : string.Empty;
        Status = guardou + (voltou
            ? $"Aberto {rel} com as mudanças que estavam guardadas (ainda não salvas)."
            : $"Aberto {rel} ({conteudo.Length} caracteres){(SomenteLeitura ? ", só leitura" : string.Empty)}.");
        return true;
    }

    /// <summary>Grava o arquivo aberto (Ctrl+S). Devolve false, com o motivo no Status, se não gravou.</summary>
    public bool Salvar()
    {
        if (_atual == null)
        {
            Status = "Abra um arquivo na árvore primeiro.";
            return false;
        }
        string rel = Relativo(_atual);
        if (SomenteLeitura)
        {
            Status = $"✖ {rel} é gerado pelo build: só leitura, nada foi gravado.";
            return false;
        }
        string texto = Texto;
        try
        {
            string tmp = _atual + ".salvando";
            File.WriteAllText(tmp, texto);
            File.Move(tmp, _atual, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"✖ {rel} não foi gravado: {e.Message}";
            return false;
        }
        _textoDoDisco = texto;
        Status = $"💾 {rel} salvo ({texto.Length} caracteres). Compile para ver no jogo." +
            (_naoSalvos.Count > 0 ? $" Ainda sem salvar: {string.Join(", ", NaoSalvos)}." : string.Empty);
        return true;
    }

    /// <summary>Joga fora as mudanças do arquivo aberto e mostra o que está no disco.</summary>
    public void VoltarAoDisco()
    {
        if (_atual == null)
        {
            Status = "Abra um arquivo na árvore primeiro.";
            return;
        }
        if (!Modificado)
        {
            Status = $"{Relativo(_atual)} já está igual ao do disco.";
            return;
        }
        Texto = _textoDoDisco;
        Status = $"↩ {Relativo(_atual)} voltou ao que está no disco (as mudanças foram descartadas).";
    }

    /// <summary>Lê de novo a lista dos arquivos (depois de compilar ou de criar um arquivo por fora).</summary>
    public void AtualizarLista()
    {
        List<string> arquivos = ListarArquivos(_pasta);
        var raizes = new List<TreeViewItem>();
        foreach (string p in Pastas)
        {
            var raiz = new TreeViewItem { Header = "📁 " + p, IsExpanded = true };
            foreach (string rel in arquivos.Where(a => a.StartsWith(p + "/", StringComparison.Ordinal)))
                PorNaArvore(raiz, rel, rel[(p.Length + 1)..]);
            if (raiz.ItemCount > 0) raizes.Add(raiz);
        }
        _arvore.ItemsSource = raizes;
        Status = arquivos.Count == 0
            ? "O projeto não tem .c, .h, .cpp nem .lua em src/ ou scripts/."
            : $"{arquivos.Count} arquivo(s) de código no projeto.";
    }

    private void PorNaArvore(TreeViewItem pai, string rel, string resto)
    {
        int barra = resto.IndexOf('/', StringComparison.Ordinal);
        if (barra < 0)
        {
            bool gerado = EhGerado(_pasta, rel);
            pai.Items.Add(new TreeViewItem { Header = (gerado ? "🔒 " : "📄 ") + resto, Tag = rel });
            return;
        }
        string sub = "📁 " + resto[..barra];
        TreeViewItem? filho = pai.Items.OfType<TreeViewItem>().FirstOrDefault(i => i.Tag == null && Equals(i.Header, sub));
        if (filho == null)
        {
            filho = new TreeViewItem { Header = sub };
            pai.Items.Add(filho);
        }
        PorNaArvore(filho, rel, resto[(barra + 1)..]);
    }

    private void AoApertarTecla(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            Salvar();
            e.Handled = true;
        }
    }

    /// <summary>Insere o snippet de <paramref name="id"/> no cursor do arquivo aberto (se editável).</summary>
    public bool InserirSnippet(string id)
    {
        SnippetPs2? s = SnippetsPs2.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
        if (s == null)
        {
            Status = $"✖ Snippet '{id}' não encontrado.";
            return false;
        }
        if (_atual == null)
        {
            Status = "Abra um arquivo editável na árvore antes de inserir o snippet.";
            return false;
        }
        if (SomenteLeitura)
        {
            Status = $"🔒 {Relativo(_atual)} é só leitura: abra um .lua ou .c seu para inserir '{s.Titulo}'.";
            return false;
        }
        int caret = Math.Clamp(_editor.CaretOffset, 0, _editor.Document.TextLength);
        string bloco = Environment.NewLine + s.Codigo + Environment.NewLine;
        _editor.Document.Insert(caret, bloco);
        _editor.CaretOffset = caret + bloco.Length;
        Status = $"⚡ Snippet '{s.Titulo}' inserido em {Relativo(_atual)} (Ctrl+S para salvar).";
        return true;
    }

    private void AtualizarSnippetSelecionado()
    {
        int i = _comboSnippets.SelectedIndex;
        if (i < 0 || i >= SnippetsPs2.Count) return;
        SnippetPs2 s = SnippetsPs2[i];
        _snipAssinatura.Text = s.Assinatura;
        _snipDescricao.Text = s.Descricao;
        _snipCodigo.Text = s.Codigo;
    }

    private void InserirSnippetSelecionado()
    {
        int i = _comboSnippets.SelectedIndex;
        if (i < 0 || i >= SnippetsPs2.Count) return;
        InserirSnippet(SnippetsPs2[i].Id);
    }

    private async void CopiarSnippetSelecionado()
    {
        int i = _comboSnippets.SelectedIndex;
        if (i < 0 || i >= SnippetsPs2.Count) return;
        SnippetPs2 s = SnippetsPs2[i];
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb)
        {
            await cb.SetTextAsync(s.Codigo);
            Status = $"📋 Snippet '{s.Titulo}' copiado para a área de transferência.";
        }
        else
        {
            Status = $"Área de transferência indisponível para copiar '{s.Titulo}'.";
        }
    }

    private string Relativo(string completo) => Path.GetRelativePath(_pasta, completo).Replace('\\', '/');

    private static Button Botao(string texto, Action acao) => Pecas.Botao(texto, acao);
}
