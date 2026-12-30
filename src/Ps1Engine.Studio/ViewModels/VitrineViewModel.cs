using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Video;
using Ps1Engine.Core.Video.Editing;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>Um trecho da vitrine na tela (o arquivo é relativo à pasta da vitrine).</summary>
public sealed partial class VitrineTrechoRow : ObservableObject
{
    [ObservableProperty] private string _arquivo = "";
    [ObservableProperty] private decimal _inicio;
    [ObservableProperty] private decimal _fim = 5;
    [ObservableProperty] private string _titulo = "";
}

/// <summary>
/// Aba 📣 Vitrine (item 9, 23/10): o vídeo vitrine do jogo para postar sem a linha de comando. O roteiro é o
/// <c>vitrine/vitrine.json</c> do projeto; gravar o jogo, conferir e montar o MP4 são os do <see cref="Vitrine"/> (o mesmo
/// do <c>ps1cli vitrine</c>), pelo FFmpeg do projeto (tools/ffmpeg).
/// </summary>
public sealed partial class VitrineViewModel : ObservableObject
{
    private readonly Func<string> _projectDir;

    /// <summary>
    /// A aba aberta pela janela do PS2: a assinatura dos créditos de um roteiro novo cita a engine do PS2 e a dica do
    /// campo da janela cita os emuladores do PS2. O resto (gravar, montar) é igual nos dois consoles.
    /// </summary>
    public bool Ps2 { get; init; }
    private string Assinatura => Ps2 ? "Feito com a Vektor Engine (PS2)" : "Feito com a Vektor Engine (PS1)";
    public string DicaJanela => Ps2 ? "o título da janela do PCSX2 ou do Play!" : "o título da janela do emulador";

    public ObservableCollection<VitrineTrechoRow> Trechos { get; } = [];

    public ObservableCollection<string> Problemas { get; } = [];

    [ObservableProperty] private VitrineTrechoRow? _escolhido;
    [ObservableProperty] private string _musica = "";
    [ObservableProperty] private string _creditos = "";
    [ObservableProperty] private string _marca = "";
    [ObservableProperty] private decimal _transicao = 0.5m;
    /// <summary>O título da janela a gravar ("tela" = a tela inteira, só se a pessoa escrever: pega tudo o que está aberto).</summary>
    [ObservableProperty] private string _janela = "";
    [ObservableProperty] private decimal _segundos = 20;
    [ObservableProperty] private string _status = "Grave trechos do jogo (ou adicione vídeos), escreva os textos e monte o MP4.";
    [ObservableProperty] private bool _ocupado;
    /// <summary>O MP4 montado (vazio enquanto não há).</summary>
    [ObservableProperty] private string _saida = "";

    public VitrineViewModel(Func<string> projectDir)
    {
        _projectDir = projectDir ?? throw new ArgumentNullException(nameof(projectDir));
    }

    public string Pasta => Path.Combine(_projectDir(), "vitrine");

    public string Roteiro => Path.Combine(Pasta, "vitrine.json");

    private string? FfmpegExe() => Ffmpeg.Find(_projectDir()) ?? Ffmpeg.Find();

    /// <summary>Lê o roteiro do projeto (sem ele, um vazio com os créditos do nome do projeto).</summary>
    [RelayCommand]
    public void Ler()
    {
        VitrineRoteiro r;
        try
        {
            r = File.Exists(Roteiro) ? VitrineRoteiro.Ler(Roteiro) : Novo();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            Status = "✖ vitrine.json com erro: " + ex.Message;
            r = Novo();
        }
        Trechos.Clear();
        foreach (VitrineTrecho t in r.Trechos)
        {
            Trechos.Add(new VitrineTrechoRow { Arquivo = t.Arquivo, Inicio = (decimal)t.Inicio, Fim = (decimal)t.Fim, Titulo = t.Titulo ?? "" });
        }
        Musica = r.Musica ?? "";
        Creditos = r.Creditos ?? "";
        Marca = r.Marca ?? "";
        Transicao = (decimal)r.Transicao;
        string mp4 = Path.Combine(Pasta, "vitrine.mp4");
        Saida = File.Exists(mp4) ? mp4 : "";
    }

    private VitrineRoteiro Novo()
    {
        string nome = Path.GetFileName(_projectDir().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return new VitrineRoteiro { Creditos = nome + "\n" + Assinatura, Marca = nome };
    }

    /// <summary>O roteiro como está na tela.</summary>
    public VitrineRoteiro ParaRoteiro() => new()
    {
        Trechos = [.. Trechos.Select(t => new VitrineTrecho
        {
            Arquivo = t.Arquivo, Inicio = (double)t.Inicio, Fim = (double)t.Fim, Titulo = string.IsNullOrWhiteSpace(t.Titulo) ? null : t.Titulo,
        })],
        Musica = string.IsNullOrWhiteSpace(Musica) ? null : Musica,
        Creditos = string.IsNullOrWhiteSpace(Creditos) ? null : Creditos,
        Marca = string.IsNullOrWhiteSpace(Marca) ? null : Marca,
        Transicao = (double)Transicao,
    };

    /// <summary>Grava o roteiro em vitrine/vitrine.json.</summary>
    [RelayCommand]
    public void Salvar()
    {
        Directory.CreateDirectory(Pasta);
        ParaRoteiro().Gravar(Roteiro);
    }

    /// <summary>Copia o vídeo para a pasta da vitrine (se estiver fora) e o põe como trecho inteiro.</summary>
    public VitrineTrechoRow? AdicionarVideo(string arquivo)
    {
        if (!File.Exists(arquivo)) return null;
        Directory.CreateDirectory(Pasta);
        string destino = Path.Combine(Pasta, Path.GetFileName(arquivo));
        if (!string.Equals(Path.GetFullPath(arquivo), Path.GetFullPath(destino), StringComparison.OrdinalIgnoreCase)) File.Copy(arquivo, destino, overwrite: true);
        double dur = FfmpegExe() is { } ff ? Ffmpeg.Duration(ff, destino) ?? 5 : 5;
        var row = new VitrineTrechoRow { Arquivo = Path.GetFileName(destino), Inicio = 0, Fim = Math.Round((decimal)dur, 2) };
        Trechos.Add(row);
        Escolhido = row;
        Salvar();
        Status = $"➕ {row.Arquivo} ({row.Fim.ToString("0.##", CultureInfo.InvariantCulture)} s)";
        return row;
    }

    /// <summary>A música (copiada para a pasta da vitrine).</summary>
    public void EscolherMusica(string arquivo)
    {
        if (!File.Exists(arquivo)) return;
        Directory.CreateDirectory(Pasta);
        string destino = Path.Combine(Pasta, Path.GetFileName(arquivo));
        if (!string.Equals(Path.GetFullPath(arquivo), Path.GetFullPath(destino), StringComparison.OrdinalIgnoreCase)) File.Copy(arquivo, destino, overwrite: true);
        Musica = Path.GetFileName(destino);
        Salvar();
    }

    [RelayCommand]
    public void Remover()
    {
        if (Escolhido == null) return;
        Trechos.Remove(Escolhido);
        Escolhido = Trechos.LastOrDefault();
        Salvar();
    }

    [RelayCommand]
    public void Subir() => Mover(-1);

    [RelayCommand]
    public void Descer() => Mover(1);

    private void Mover(int d)
    {
        if (Escolhido == null) return;
        int i = Trechos.IndexOf(Escolhido), j = i + d;
        if (j < 0 || j >= Trechos.Count) return;
        Trechos.Move(i, j);
        Salvar();
    }

    /// <summary>O botão ✔ Conferir.</summary>
    [RelayCommand]
    private void ConferirTela() => Conferir();

    /// <summary>Confere o roteiro (os arquivos, os cortes, a fusão). True sem problemas.</summary>
    public bool Conferir()
    {
        Salvar();
        Problemas.Clear();
        foreach (string p in Vitrine.Conferir(ParaRoteiro(), Pasta, FfmpegExe())) Problemas.Add("✖ " + p);
        Status = Problemas.Count == 0
            ? $"✔ Roteiro válido: {Vitrine.Duracao(ParaRoteiro()).ToString("0.##", CultureInfo.InvariantCulture)} s"
            : $"✖ {Problemas.Count} problema(s) no roteiro";
        return Problemas.Count == 0;
    }

    /// <summary>Grava a janela (ou a tela) por <see cref="Segundos"/> e põe a gravação como trecho. Só no Windows.</summary>
    public async Task<bool> GravarAsync()
    {
        if (string.IsNullOrWhiteSpace(Janela))
        {
            Status = "✖ escreva o título da janela do emulador (ou \"tela\" para a tela inteira, que grava tudo o que está aberto)";
            return false;
        }
        if (FfmpegExe() is not { } ff)
        {
            Status = "✖ falta o FFmpeg (tools/ffmpeg)";
            return false;
        }
        Directory.CreateDirectory(Pasta);
        int n = 1;
        while (File.Exists(Path.Combine(Pasta, $"gravacao{n}.mp4"))) n++;
        string saida = Path.Combine(Pasta, $"gravacao{n}.mp4");
        Ocupado = true;
        Status = $"🎥 gravando {Segundos.ToString("0", CultureInfo.InvariantCulture)} s de \"{Janela}\"...";
        string? erro;
        try
        {
            erro = await Task.Run(() => Vitrine.Gravar(ff, Janela, (double)Segundos, saida));
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            erro = "o FFmpeg não rodou: " + e.Message; // 07/11 (C5): antes o Ocupado ficava preso e o erro derrubava o clique
        }
        finally
        {
            Ocupado = false;
        }
        if (erro != null)
        {
            Status = "✖ " + erro;
            return false;
        }
        AdicionarVideo(saida);
        return true;
    }

    /// <summary>Confere e monta o MP4 em vitrine/vitrine.mp4.</summary>
    public async Task<bool> MontarAsync()
    {
        if (!Conferir()) return false;
        if (FfmpegExe() is not { } ff)
        {
            Status = "✖ falta o FFmpeg (tools/ffmpeg)";
            return false;
        }
        string saida = Path.Combine(Pasta, "vitrine.mp4");
        Ocupado = true;
        Status = "🎬 montando o MP4...";
        string? erro;
        try
        {
            erro = await Task.Run(() => Vitrine.Montar(ff, Roteiro, saida));
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            erro = "o FFmpeg não rodou: " + e.Message; // 07/11 (C5)
        }
        finally
        {
            Ocupado = false;
        }
        if (erro != null)
        {
            Status = "✖ " + erro;
            return false;
        }
        Saida = saida;
        double? d = Ffmpeg.Duration(ff, saida);
        Status = $"✔ {saida} ({new FileInfo(saida).Length / 1024} KB{(d is double x ? ", " + x.ToString("0.##", CultureInfo.InvariantCulture) + " s" : "")})";
        return true;
    }
}
