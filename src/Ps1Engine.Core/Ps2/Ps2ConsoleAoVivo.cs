using System.Globalization;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um resumo de FPS de uma sala, como a versão de teste do jogo manda (relatorio.c, a cada 30 s e ao trocar de sala).</summary>
public sealed record Ps2ResumoFps(string Sala, string Porque, int Quadro, int Quadros, double Fps, double PiorMs, int Lentos, int HeapKb);

/// <summary>
/// Onde o quadro gastou no console, em microssegundos (relatorio.c, "RELAT:TEMPOS" a cada 30 quadros, 03/12/2026): o EE monta,
/// o DMA leva, a VU1 transforma e o GS desenha. O maior é o gargalo.
/// </summary>
public sealed record Ps2TemposQuadro(int Quadro, string Sala, int Ee, int Dma, int Vu1, int Gs)
{
    /// <summary>A peça que mais gastou e o tempo dela.</summary>
    public (string Peca, int Microssegundos) Gargalo =>
        new[] { ("EE", Ee), ("DMA", Dma), ("VU1", Vu1), ("GS", Gs) }.MaxBy(x => x.Item2);
}

/// <summary>Uma foto da tela que o jogo gravou (FOTO_001.PPM...), com a sala e o porquê.</summary>
public sealed record Ps2FotoConsole(string Arquivo, string Sala, int Quadro, string Porque);

/// <summary>
/// Os 4 itens da depuração pela rede (18/11/2026, o usuário: "Sim os 4"), a parte do PC. Com o jogo mandado ao PS2 pelo
/// ps2link, a pasta do ELF no console é a pasta build do projeto no PC (o host:), então o que a engine já grava chega aqui
/// sozinho, sem mudar a engine (congelada até o piloto rodar no console):
/// <list type="bullet">
/// <item>o registro do jogo em build/ps2engine.log;</item>
/// <item>na versão de teste (RELATORIO=sim), a pasta build/RELATORIO: o REGISTRO.TXT com o FPS por sala ("RELAT:FPS") e as
/// fotos da tela (FOTO_001.PPM..., L1+R1+L2+R2 tira uma);</item>
/// <item>os ciclos do EE na lógica do quadro ("PS2ENGINE:CONTADORES").</item>
/// </list>
/// Aqui só se lê: as linhas viram números e as fotos viram imagem.
/// </summary>
public static partial class Ps2ConsoleAoVivo
{
    /// <summary>A pasta que a versão de teste grava ao lado do ELF (o RELATORIO/ do relatorio.c).</summary>
    public const string PastaRelatorio = "RELATORIO";

    [GeneratedRegex(@"RELAT:FPS sala (?<sala>.+?) \((?<porque>.*?), quadro (?<q>\d+)\): (?<n>\d+) quadros, media (?<fps>\d+(?:\.\d+)?) fps, pior quadro (?<pior>\d+(?:\.\d+)?) ms, (?<lentos>\d+) lentos.*?heap (?<heap>\d+) KB")]
    private static partial Regex ReFps();

    [GeneratedRegex(@"RELAT:FOTO (?<arq>\S+) na sala (?<sala>.+?), quadro (?<q>\d+) \((?<porque>.*)\)")]
    private static partial Regex ReFoto();

    [GeneratedRegex(@"PS2ENGINE:CONTADORES no quadro (?<q>\d+): (?<ciclos>\d+) ciclos do EE.*?\((?<us>\d+) us\)")]
    private static partial Regex ReContadores();

    /// <summary>Os resumos de FPS das linhas (na ordem em que vieram).</summary>
    public static List<Ps2ResumoFps> Resumos(IEnumerable<string> linhas)
    {
        var r = new List<Ps2ResumoFps>();
        foreach (string l in linhas)
        {
            Match m = ReFps().Match(l);
            if (!m.Success) continue;
            r.Add(new Ps2ResumoFps(m.Groups["sala"].Value, m.Groups["porque"].Value, Int(m, "q"), Int(m, "n"),
                Num(m, "fps"), Num(m, "pior"), Int(m, "lentos"), Int(m, "heap")));
        }
        return r;
    }

    /// <summary>As fotos citadas nas linhas (o arquivo fica em build/RELATORIO/).</summary>
    public static List<Ps2FotoConsole> Fotos(IEnumerable<string> linhas)
    {
        var r = new List<Ps2FotoConsole>();
        foreach (string l in linhas)
        {
            Match m = ReFoto().Match(l);
            if (m.Success) r.Add(new Ps2FotoConsole(m.Groups["arq"].Value, m.Groups["sala"].Value, Int(m, "q"), m.Groups["porque"].Value));
        }
        return r;
    }

    [GeneratedRegex(@"RELAT:TEMPOS q=(?<q>\d+) sala=(?<sala>\S*) ee=(?<ee>\d+) dma=(?<dma>\d+) vu1=(?<vu>\d+) gs=(?<gs>\d+)")]
    private static partial Regex ReTempos();

    /// <summary>Os tempos do EE, do DMA, da VU1 e do GS por quadro medido (RELAT:TEMPOS), na ordem em que vieram.</summary>
    public static List<Ps2TemposQuadro> Tempos(IEnumerable<string> linhas)
    {
        var r = new List<Ps2TemposQuadro>();
        foreach (string l in linhas)
        {
            Match m = ReTempos().Match(l);
            if (m.Success) r.Add(new Ps2TemposQuadro(Int(m, "q"), m.Groups["sala"].Value, Int(m, "ee"), Int(m, "dma"), Int(m, "vu"), Int(m, "gs")));
        }
        return r;
    }

    /// <summary>Os microssegundos do EE na lógica de cada quadro medido (PS2ENGINE:CONTADORES).</summary>
    public static List<(int Quadro, int Microssegundos)> LogicaEe(IEnumerable<string> linhas)
    {
        var r = new List<(int, int)>();
        foreach (string l in linhas)
        {
            Match m = ReContadores().Match(l);
            if (m.Success) r.Add((Int(m, "q"), Int(m, "us")));
        }
        return r;
    }

    /// <summary>As linhas que o console mandou até agora: o ps2engine.log e o REGISTRO.TXT da versão de teste (sem repetir).</summary>
    public static List<string> LerLinhas(string pastaBuild)
    {
        var r = new List<string>();
        var vistas = new HashSet<string>(StringComparer.Ordinal);
        foreach (string arq in new[] { Path.Combine(pastaBuild, "ps2engine.log"), Path.Combine(pastaBuild, PastaRelatorio, "REGISTRO.TXT") })
        {
            if (!File.Exists(arq)) continue;
            string[] ls;
            try
            {
                using var fs = new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs);
                ls = sr.ReadToEnd().Split('\n');
            }
            catch (IOException)
            {
                continue; // o ps2client está gravando: lê na próxima volta
            }
            foreach (string l in ls)
            {
                string t = l.TrimEnd('\r');
                if (t.Length > 0 && vistas.Add(t)) r.Add(t);
            }
        }
        return r;
    }

    /// <summary>A foto mais nova que chegou (build/RELATORIO/FOTO_*.PPM), ou null.</summary>
    public static string? FotoMaisNova(string pastaBuild)
    {
        string dir = Path.Combine(pastaBuild, PastaRelatorio);
        if (!Directory.Exists(dir)) return null;
        return Directory.GetFiles(dir, "FOTO_*.PPM").OrderByDescending(File.GetLastWriteTimeUtc).ThenByDescending(f => f, StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>
    /// Lê um PPM binário (P6, 8 bits por canal), o formato que a engine grava (main.c, a foto da tela): devolve a largura, a
    /// altura e os pixels em RGB. Recusa o que não for P6 de 255.
    /// </summary>
    public static (int Largura, int Altura, byte[] Rgb) LerPpm(byte[] dados)
    {
        int i = 0;
        string Token()
        {
            while (i < dados.Length)
            {
                if (dados[i] == (byte)'#')
                {
                    while (i < dados.Length && dados[i] != (byte)'\n') i++;
                }
                else if (char.IsWhiteSpace((char)dados[i])) i++;
                else break;
            }
            int ini = i;
            while (i < dados.Length && !char.IsWhiteSpace((char)dados[i])) i++;
            return System.Text.Encoding.ASCII.GetString(dados, ini, i - ini);
        }
        if (Token() != "P6") throw new InvalidDataException("não é um PPM P6");
        if (!int.TryParse(Token(), out int w) || !int.TryParse(Token(), out int h) || !int.TryParse(Token(), out int max) || w <= 0 || h <= 0 || w > 4096 || h > 4096)
            throw new InvalidDataException("o cabeçalho do PPM está quebrado");
        if (max != 255) throw new InvalidDataException($"o PPM tem {max} níveis (a engine grava 255)");
        i++; // um espaço depois do máximo
        long precisa = (long)w * h * 3;
        if (dados.Length - i < precisa) throw new InvalidDataException("o PPM está incompleto (o console ainda está gravando?)");
        byte[] rgb = new byte[precisa];
        Array.Copy(dados, i, rgb, 0, precisa);
        return (w, h, rgb);
    }

    private static int Int(Match m, string g) => int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);

    private static double Num(Match m, string g) => double.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
}
