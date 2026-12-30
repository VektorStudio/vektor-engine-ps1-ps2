using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Fonts;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Video.Editing;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O 🎞 Editor de vídeo da janela do PS2. Usa o mesmo motor do editor de vídeo do PS1: a edição (VideoEdit, as faixas e
/// os pedaços), as operações (VideoEditEditor), a linha do tempo (EditTimelineControl) e a montagem dos quadros e do som
/// (EditRenderer). Muda o que é do PS2: a edição nasce em 640x448, 30 quadros por segundo (Ps2VideoRules); fica salva em
/// <c>videos_edicao/&lt;nome&gt;.json</c> (o mesmo JSON do PS1); e o 🎬 Gerar escreve <c>assets/videos/&lt;nome&gt;.mp4</c>,
/// que o build converte como a intro e põe no disco em VIDEO/ (Ps2Videos), para o <c>ps2.video("NOME")</c> do script.
/// </summary>
public sealed class Ps2EditorVideoPanel : UserControl
{
    /// <summary>A pasta das edições salvas, dentro do projeto.</summary>
    public const string PastaEdicoes = "videos_edicao";

    private readonly string _pasta;
    private readonly EditTimelineControl _linha = new();
    private readonly TextBox _nome = new() { Width = 130, Watermark = "NOME (até 8)", FontSize = 12 };
    private readonly ComboBox _salvas = new() { Width = 150, FontSize = 12, PlaceholderText = "Edições salvas" };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private readonly TextBlock _resumo = new() { FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
    private bool _ocupado;

    public Ps2EditorVideoPanel(string pasta)
    {
        _pasta = Path.GetFullPath(pasta);
        Background = Tema.Pincel(Tema.Fundo2);
        Editor.Open(Ps2VideoRules.New("VIDEO1", "Vídeo do jogo"));
        _nome.Text = "VIDEO1";
        _linha.Editor = Editor;
        _linha.KeyHandler = Tecla;
        Editor.Changed += MostrarResumo;
        _status.Foreground = Tema.Pincel(Tema.Texto2);
        _resumo.Foreground = Tema.Pincel(Tema.Texto3);
        _nome.Foreground = Tema.Pincel(Tema.Texto);
        _nome.Background = Tema.Pincel(Tema.Fundo1);
        _salvas.Foreground = Tema.Pincel(Tema.Texto);
        _salvas.Background = Tema.Pincel(Tema.Fundo1);
        _salvas.SelectionChanged += (_, _) =>
        {
            if (_salvas.SelectedItem is string n && !string.Equals(n, Nome, StringComparison.OrdinalIgnoreCase)) AbrirEdicao(n);
        };

        var linha1 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        linha1.Children.Add(new TextBlock { Text = "Nome:", VerticalAlignment = VerticalAlignment.Center, Foreground = Tema.Pincel(Tema.Texto) });
        linha1.Children.Add(_nome);
        linha1.Children.Add(_salvas);
        linha1.Children.Add(Botao("🆕 Nova", () => Nova()));
        linha1.Children.Add(Botao("💾 Salvar edição", () => SalvarEdicao()));
        linha1.Children.Add(Botao("🎬 Gerar vídeo", async () => await Gerar(Nome)));
        linha1.Children.Add(_resumo);

        var linha2 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        linha2.Children.Add(Botao("➕ Clipe…", async () => await EscolherClipe()));
        linha2.Children.Add(Botao("✂ Cortar no cursor", () => Cortar()));
        linha2.Children.Add(Botao("⏪ Para antes", () => MoverClipe(-1)));
        linha2.Children.Add(Botao("Para depois ⏩", () => MoverClipe(1)));
        linha2.Children.Add(Botao("🗑 Apagar", () => Apagar()));
        linha2.Children.Add(Botao("↶ Desfazer", () => Status = Editor.Undo() ? "↶ Desfeito." : "Não há o que desfazer."));
        linha2.Children.Add(Botao("↷ Refazer", () => Status = Editor.Redo() ? "↷ Refeito." : "Não há o que refazer."));
        linha2.Children.Add(Botao("🔍 Ver tudo", () => _linha.ZoomToFit()));

        var ajuda = new TextBlock
        {
            Text = "Clique na régua para mover o cursor; arraste um pedaço para mover, a ponta para aparar. O vídeo gerado vai para " +
                "assets/videos/ e entra no disco em VIDEO/ (ps2.video(\"NOME\") no script ou o gatilho \"video\" da 🏠 Cena).",
            TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = Tema.Pincel(Tema.Texto3),
        };

        var raiz = new DockPanel { Margin = new Thickness(8) };
        foreach (Control c in new Control[] { linha1, linha2, ajuda })
        {
            c.Margin = new Thickness(0, 0, 0, 6);
            DockPanel.SetDock(c, Dock.Top);
            raiz.Children.Add(c);
        }
        DockPanel.SetDock(_status, Dock.Bottom);
        _status.Margin = new Thickness(0, 6, 0, 0);
        raiz.Children.Add(_status);
        raiz.Children.Add(new ScrollViewer { Content = _linha, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
        Content = raiz;

        LerSalvas();
        MostrarResumo();
        Status = "Acrescente um clipe (➕ Clipe…) para começar.";
    }

    /// <summary>Cada mensagem nova do Status (a janela mostra na barra dela).</summary>
    public event Action<string>? StatusMudou;

    /// <summary>As operações da edição (o mesmo do PS1).</summary>
    public VideoEditEditor Editor { get; } = new();

    /// <summary>A última mensagem (também embaixo da linha do tempo).</summary>
    public string Status
    {
        get => _status.Text ?? string.Empty;
        private set
        {
            _status.Text = value;
            StatusMudou?.Invoke(value);
        }
    }

    /// <summary>O nome do vídeo, como está na caixa.</summary>
    public string Nome
    {
        get => (_nome.Text ?? string.Empty).Trim();
        set => _nome.Text = value;
    }

    /// <summary>O arquivo da edição salva com esse nome.</summary>
    public string ArquivoEdicao(string nome) => Path.Combine(_pasta, PastaEdicoes, nome.Trim().ToLowerInvariant() + ".json");

    /// <summary>O vídeo que o 🎬 Gerar escreve com esse nome.</summary>
    public string ArquivoVideo(string nome) => Path.Combine(Ps2Videos.Pasta(_pasta), nome.Trim().ToLowerInvariant() + ".mp4");

    /// <summary>Começa uma edição vazia (640x448, 30 quadros por segundo).</summary>
    public void Nova()
    {
        string nome = Ps2Videos.NomeNoDisco(Nome) ?? "VIDEO1";
        Editor.Open(Ps2VideoRules.New(nome, nome));
        Status = $"🆕 Edição nova ({Ps2VideoRules.MaxWidth}x{Ps2VideoRules.MaxHeight}, {Ps2VideoRules.MaxFps} quadros por segundo).";
    }

    /// <summary>
    /// Põe um arquivo (vídeo, imagem, GIF ou som) na faixa certa, no cursor. A duração vem do ffprobe quando há; um arquivo
    /// dentro do projeto fica com o caminho relativo. Devolve o índice do pedaço na faixa, ou -1 (motivo no Status).
    /// </summary>
    public int AdicionarClipe(string arquivo)
    {
        string completo = Path.GetFullPath(Path.IsPathRooted(arquivo) ? arquivo : Path.Combine(_pasta, arquivo));
        if (!File.Exists(completo))
        {
            Status = $"✖ O arquivo {arquivo} não existe.";
            return -1;
        }
        if (VideoEdit.KindOf(completo) is not { } tipo)
        {
            Status = $"✖ {Path.GetFileName(completo)}: o editor aceita vídeo ({string.Join(" ", VideoEdit.VideoExtensions)}), imagem ou som.";
            return -1;
        }
        string rel = Path.GetRelativePath(_pasta, completo);
        string fonte = rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel) ? completo : rel.Replace('\\', '/');
        double? duracao = tipo == EditTrackKind.Imagem || Ffmpeg.Find(_pasta) is not { } ff ? null : Ffmpeg.Duration(ff, completo);
        int i = Editor.AddMedia(fonte, duracao);
        if (i < 0)
        {
            Status = $"✖ {Path.GetFileName(completo)} não entrou na edição.";
            return -1;
        }
        EditClip c = Editor.Selected!;
        Status = string.Create(CultureInfo.InvariantCulture,
            $"➕ {Path.GetFileName(completo)} em \"{Editor.SelectedTrack!.Name}\", de {c.Start:0.00} s a {c.End:0.00} s" +
            $"{(duracao == null && tipo != EditTrackKind.Imagem ? " (duração padrão: o ffprobe não mediu)" : string.Empty)}.");
        _linha.ZoomToFit();
        return i;
    }

    /// <summary>Divide o pedaço escolhido no cursor (a 2ª parte começa no cursor).</summary>
    public bool Cortar()
    {
        if (Editor.Selected is not { } c)
        {
            Status = "Escolha um pedaço na linha do tempo primeiro.";
            return false;
        }
        if (!Editor.SplitAtPlayhead())
        {
            Status = string.Create(CultureInfo.InvariantCulture, $"Ponha o cursor dentro do pedaço (de {c.Start:0.00} s a {c.End:0.00} s) para cortar.");
            return false;
        }
        Status = string.Create(CultureInfo.InvariantCulture, $"✂ Cortado em {Editor.Playhead:0.00} s.");
        return true;
    }

    /// <summary>Apaga o pedaço escolhido.</summary>
    public bool Apagar()
    {
        if (!Editor.DeleteSelected())
        {
            Status = "Escolha um pedaço na linha do tempo primeiro.";
            return false;
        }
        Status = "🗑 Pedaço apagado (↶ Desfazer traz de volta).";
        return true;
    }

    /// <summary>
    /// Troca o pedaço escolhido de lugar com o vizinho da mesma faixa (-1: para antes; +1: para depois). Os dois ficam
    /// emendados, a partir do começo do primeiro deles.
    /// </summary>
    public bool MoverClipe(int direcao)
    {
        if (Editor.Selected == null)
        {
            Status = "Escolha um pedaço na linha do tempo primeiro.";
            return false;
        }
        int faixa = Editor.Track, i = Editor.Clip, j = i + Math.Sign(direcao);
        if (direcao == 0 || j < 0 || j >= Editor.Edit.Tracks[faixa].Clips.Count)
        {
            Status = direcao < 0 ? "Esse pedaço já é o primeiro da faixa." : "Esse pedaço já é o último da faixa.";
            return false;
        }
        Editor.ChangeEdit(e =>
        {
            List<EditClip> pedacos = e.Tracks[faixa].Clips;
            int a = Math.Min(i, j), b = Math.Max(i, j);
            double inicio = pedacos[a].Start;
            (pedacos[a], pedacos[b]) = (pedacos[b], pedacos[a]);
            pedacos[a].Start = inicio;
            pedacos[b].Start = inicio + pedacos[a].Duration;
        });
        Editor.Select(faixa, j);
        Status = direcao < 0 ? "⏪ O pedaço passou para antes do vizinho." : "⏩ O pedaço passou para depois do vizinho.";
        return true;
    }

    /// <summary>Grava a edição em <c>videos_edicao/&lt;nome&gt;.json</c>. Devolve o caminho, ou nulo (motivo no Status).</summary>
    public string? SalvarEdicao()
    {
        if (Ps2Videos.NomeNoDisco(Nome) is not { } nome)
        {
            Status = $"✖ O nome \"{Nome}\" não serve: de 1 a {Ps2Videos.NomeMax} letras sem acento, números ou _.";
            return null;
        }
        Editor.Edit.Id = nome;
        Editor.Edit.Name = nome;
        string arquivo = ArquivoEdicao(nome);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
            File.WriteAllText(arquivo + ".tmp", Editor.Edit.ToJson());
            File.Move(arquivo + ".tmp", arquivo, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"✖ A edição não foi gravada: {e.Message}";
            return null;
        }
        Editor.MarkSaved();
        LerSalvas();
        Status = $"💾 Edição salva em {PastaEdicoes}/{Path.GetFileName(arquivo)}.";
        return arquivo;
    }

    /// <summary>Abre uma edição salva. Devolve false (motivo no Status) se não abriu.</summary>
    public bool AbrirEdicao(string nome)
    {
        string arquivo = ArquivoEdicao(nome);
        if (!File.Exists(arquivo))
        {
            Status = $"✖ Não há edição salva com o nome {nome}.";
            return false;
        }
        try
        {
            VideoEdit e = VideoEdit.Load(arquivo);
            e.Console = Ps2VideoRules.Console;
            Editor.Open(e);
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or InvalidDataException)
        {
            Status = $"✖ {Path.GetFileName(arquivo)} não abriu: {e.Message}";
            return false;
        }
        Nome = nome.ToUpperInvariant();
        _linha.ZoomToFit();
        Status = $"📂 Edição {Nome} aberta.";
        return true;
    }

    /// <summary>
    /// Monta a edição (EditRenderer, como no PS1) e grava <c>assets/videos/&lt;nome&gt;.mp4</c> pelo FFmpeg do projeto.
    /// O nome passa pelo <see cref="Ps2Videos.NomeNoDisco"/>. Devolve o caminho do .mp4, ou nulo (motivo no Status).
    /// </summary>
    public async Task<string?> Gerar(string nome)
    {
        if (_ocupado)
        {
            Status = "Já está gerando um vídeo: espere terminar.";
            return null;
        }
        if (Ps2Videos.NomeNoDisco(nome) is not { } noDisco)
        {
            Status = $"✖ O nome \"{nome}\" não serve para o disco: de 1 a {Ps2Videos.NomeMax} letras sem acento, números ou _.";
            return null;
        }
        if (noDisco == Ps2Videos.NomeReservado)
        {
            Status = $"✖ O nome {Ps2Videos.NomeReservado} é o da intro no disco: escolha outro.";
            return null;
        }
        VideoEdit edicao = Editor.Edit.Clone();
        (edicao.Id, edicao.Name, edicao.Console) = (noDisco, noDisco, Ps2VideoRules.Console);
        if (edicao.Duration <= 0)
        {
            Status = "A edição está vazia: acrescente um clipe (➕ Clipe…) primeiro.";
            return null;
        }
        List<string> problemas = edicao.Validate();
        if (problemas.Count > 0)
        {
            Status = "✖ A edição tem problemas: " + string.Join("; ", problemas) + ".";
            return null;
        }
        if (Ffmpeg.Find(_pasta) is not { } ffmpeg)
        {
            Status = "✖ Falta o FFmpeg (tools/ffmpeg) para gerar o vídeo.";
            return null;
        }
        string destino = ArquivoVideo(noDisco);
        _ocupado = true;
        Status = $"🎬 Gerando {Path.GetFileName(destino)}…";
        string? erro;
        try
        {
            erro = await Task.Run(() => Montar(_pasta, edicao, ffmpeg, destino));
        }
        finally
        {
            _ocupado = false;
        }
        if (erro != null)
        {
            Status = "✖ O vídeo não foi gerado: " + erro;
            return null;
        }
        string[] mesmoNome = [.. Ps2Videos.Listar(_pasta)
            .Where(f => Ps2Videos.NomeNoDisco(Path.GetFileName(f)) == noDisco && !string.Equals(Path.GetFullPath(f), destino, StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetFileName(f))];
        Status = $"🎬 Pronto: assets/videos/{Path.GetFileName(destino)} ({new FileInfo(destino).Length / 1024} KB). No disco vira {Ps2Videos.PastaNoDisco}/{noDisco}; no script, ps2.video(\"{noDisco}\")." +
            (mesmoNome.Length > 0 ? $" ⚠ Também há {string.Join(", ", mesmoNome)} com o mesmo nome no disco: apague um deles." : string.Empty);
        return destino;
    }

    /// <summary>A montagem fora da interface: os quadros num AVI temporário e o FFmpeg faz o .mp4. Nulo = deu certo.</summary>
    private static string? Montar(string pasta, VideoEdit edicao, string ffmpeg, string destino)
    {
        FontsFile fontes = File.Exists(FontsFile.PathIn(pasta)) ? FontsFile.Load(pasta) : new FontsFile();
        var midia = new MediaCache(pasta, ffmpeg, EditBuild.CacheDir(pasta));
        var montador = new EditRenderer(edicao, fontes, midia);
        List<string> faltam = montador.PrepareAll();
        if (faltam.Count > 0) return string.Join("; ", faltam);
        if (montador.AviBytes > EditRenderer.MaxAviBytes) return "a edição passa de 1,9 GB sem compressão: encurte ou diminua o tamanho.";
        string avi = Path.Combine(Path.GetTempPath(), "ps2_edicao_" + Guid.NewGuid().ToString("N")[..12] + ".avi");
        string tmp = destino + ".tmp.mp4";
        try
        {
            montador.WriteAvi(avi);
            Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
            string? erro = Ffmpeg.Run(ffmpeg,
            [
                "-y", "-v", "error", "-i", avi,
                "-c:v", "mpeg4", "-q:v", "2", "-pix_fmt", "yuv420p",
                "-c:a", "aac", "-b:a", "192k",
                "-movflags", "+faststart", tmp,
            ]);
            if (erro != null) return "o FFmpeg não fez o .mp4: " + erro;
            if (!File.Exists(tmp) || new FileInfo(tmp).Length == 0) return "o FFmpeg não escreveu o .mp4.";
            File.Move(tmp, destino, overwrite: true);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return e.Message;
        }
        finally
        {
            if (File.Exists(avi)) File.Delete(avi);
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private async Task EscolherClipe()
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
        {
            Status = "A janela não está pronta para escolher arquivos.";
            return;
        }
        IReadOnlyList<IStorageFile> arquivos = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Escolha um vídeo, uma imagem ou um som",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Vídeo, imagem ou som")
                {
                    Patterns = [.. VideoEdit.VideoExtensions.Concat(VideoEdit.ImageExtensions).Concat(VideoEdit.AudioExtensions).Select(e => "*" + e)],
                },
            ],
        });
        if (arquivos.Count == 0)
        {
            Status = "Nenhum arquivo escolhido.";
            return;
        }
        foreach (IStorageFile a in arquivos)
        {
            if (a.TryGetLocalPath() is { } p) AdicionarClipe(p);
        }
    }

    private void LerSalvas()
    {
        string dir = Path.Combine(_pasta, PastaEdicoes);
        _salvas.ItemsSource = Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*.json").Select(f => Path.GetFileNameWithoutExtension(f).ToUpperInvariant()).Order(StringComparer.Ordinal).ToList()
            : new List<string>();
    }

    private void MostrarResumo()
    {
        VideoEdit e = Editor.Edit;
        int pedacos = e.Tracks.Sum(t => t.Clips.Count);
        _resumo.Text = string.Create(CultureInfo.InvariantCulture, $"{e.Width}x{e.Height}, {e.Fps} q/s, {e.Duration:0.00} s, {pedacos} pedaço(s){(Editor.Dirty ? " • não salva" : string.Empty)}");
    }

    private bool Tecla(Key k, KeyModifiers m)
    {
        bool ctrl = m.HasFlag(KeyModifiers.Control);
        switch (k)
        {
            case Key.Delete:
                Apagar();
                return true;
            case Key.S when ctrl:
                SalvarEdicao();
                return true;
            case Key.Z when ctrl:
                Status = Editor.Undo() ? "↶ Desfeito." : "Não há o que desfazer.";
                return true;
            case Key.Y when ctrl:
                Status = Editor.Redo() ? "↷ Refeito." : "Não há o que refazer.";
                return true;
            case Key.C when !ctrl:
                Cortar();
                return true;
            default:
                return false;
        }
    }

    private static Button Botao(string texto, Action acao) => Pecas.Botao(texto, acao);
}
