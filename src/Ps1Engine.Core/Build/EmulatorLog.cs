namespace Ps1Engine.Core.Build;

/// <summary>
/// As linhas novas do log do DuckStation (<c>%LOCALAPPDATA%\DuckStation\duckstation.log</c>), como os gates leem: o que
/// o jogo imprime vira "I/TTY: PS1ENGINE:...". A aba ▶ Jogar mostra os autotestes e marcadores em tempo real.
/// <para>
/// O DuckStation recria o log a cada vez que abre, e o começo do arquivo é sempre igual (sem data), e o Windows guarda a
/// data de criação de um arquivo recriado com o mesmo nome. Por isso a leitura guarda os últimos bytes que leu: se eles
/// não estão mais na mesma posição, o arquivo é outro e a leitura recomeça do início.
/// </para>
/// </summary>
public sealed class EmulatorLog
{
    private const int Mark = 64;
    private readonly string _path;
    private long _pos;
    private byte[] _mark = [];

    public EmulatorLog(string? path = null)
    {
        _path = path ?? DefaultPath();
    }

    public static string DefaultPath() =>
        Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DuckStation", "duckstation.log");

    /// <summary>Começa do fim do log de agora (o que já estava lá é de outra execução).</summary>
    public void SkipToEnd()
    {
        if (!File.Exists(_path))
        {
            _pos = 0;
            _mark = [];
            return;
        }
        using FileStream fs = Open();
        _pos = fs.Length;
        _mark = ReadAt(fs, Math.Max(0, _pos - Mark), (int)Math.Min(Mark, _pos));
    }

    private FileStream Open() => new(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static byte[] ReadAt(FileStream fs, long at, int n)
    {
        var b = new byte[n];
        fs.Seek(at, SeekOrigin.Begin);
        fs.ReadExactly(b);
        return b;
    }

    /// <summary>As linhas novas que têm "PS1ENGINE:" (sem o prefixo do emulador).</summary>
    public List<string> ReadNew()
    {
        var lines = new List<string>();
        if (!File.Exists(_path)) return lines;
        using FileStream fs = Open();
        bool same = fs.Length >= _pos && (_mark.Length == 0 || ReadAt(fs, _pos - _mark.Length, _mark.Length).AsSpan().SequenceEqual(_mark));
        if (!same) _pos = 0; // outro arquivo (o emulador recriou o log)
        fs.Seek(_pos, SeekOrigin.Begin);
        var buf = new byte[fs.Length - _pos];
        fs.ReadExactly(buf);
        int last = Array.LastIndexOf(buf, (byte)'\n');
        if (last < 0) return lines; // linha ainda incompleta
        string text = System.Text.Encoding.UTF8.GetString(buf, 0, last);
        _pos += last + 1;
        _mark = ReadAt(fs, Math.Max(0, _pos - Mark), (int)Math.Min(Mark, _pos));
        foreach (string l in text.Split('\n'))
        {
            int i = l.IndexOf("PS1ENGINE:", StringComparison.Ordinal);
            if (i >= 0) lines.Add(l[i..].TrimEnd('\r'));
        }
        return lines;
    }
}
