namespace Ps1Engine.Core.Ps2;

/// <summary>Os formatos de pixel do GS que a calculadora de VRAM conhece.</summary>
public enum Ps2FormatoGs
{
    /// <summary>32 bits por pixel (RGBA 8888). Página de 64x32.</summary>
    Psmct32,
    /// <summary>16 bits por pixel (RGBA 5551). Página de 64x64.</summary>
    Psmct16,
    /// <summary>8 bits por pixel (índice da paleta). Página de 128x64.</summary>
    Psmt8,
    /// <summary>4 bits por pixel (índice da paleta). Página de 128x128.</summary>
    Psmt4,
}

/// <summary>O que uma área da VRAM do GS ocupa: os bytes pelos pixels, arredondados ao bloco e às páginas inteiras.</summary>
public sealed record Ps2VramConta(int Largura, int Altura, Ps2FormatoGs Formato, int BitsPorPixel, int Bytes, int BytesBlocos,
    int PaginasLargura, int PaginasAltura, int BytesPaginas, double PorcentoVram);

/// <summary>Os bytes de um som no ADPCM do SPU2 e quanto ele ocupa da RAM de som.</summary>
public sealed record Ps2SomConta(long Amostras, int Taxa, long Blocos, long Bytes, double PorcentoSpu2, double PorcentoLimite, bool CabeNoLimite);

/// <summary>Os macroblocos que o IPU decodifica num quadro de vídeo e os bytes do quadro em RGBA.</summary>
public sealed record Ps2VideoConta(int Largura, int Altura, int Macroblocos, bool CabeNoLimite, int BytesQuadroRgba);

/// <summary>O que os vértices de um quadro gastam: a RAM do EE e o pacote do quadro (a cadeia que vai para a VU1).</summary>
public sealed record Ps2PacoteConta(int Vertices, bool ComTextura, long BytesRam, long BytesRamLimite, long QwordsPacote, long BytesPacote,
    long BytesPacoteMinimo, bool CabeNoMinimo);

/// <summary>
/// As contas do 🔬 Laboratório do PS2 (o par do Laboratório do PS1): funções puras, cada número com fonte. Os do hardware
/// (os 4 MB do GS, a página de 8 KB e o bloco de 256 bytes, as páginas de cada formato, os 2 MB do SPU2, o ADPCM de 16 bytes
/// para 28 amostras e o macrobloco de 16x16 do IPU) são os públicos do console; os da engine vêm das constantes do Core e
/// dos .h da engine (citadas em cada uma).
/// </summary>
public static class Ps2Laboratorio
{
    /// <summary>A memória do GS: 4 MB.</summary>
    public const int VramBytes = 4 * 1024 * 1024;
    /// <summary>Uma página do GS: 8 KB (o framebuffer e o zbuffer começam e terminam em página inteira).</summary>
    public const int PaginaBytes = 8192;
    /// <summary>Um bloco do GS: 256 bytes (o endereço de uma textura, o TBP, anda de bloco em bloco).</summary>
    public const int BlocoBytes = 256;

    /// <summary>A RAM de som do SPU2: 2 MB.</summary>
    public const int Spu2Bytes = 2 * 1024 * 1024;
    /// <summary>Um bloco ADPCM: 16 bytes (2 de cabeçalho e 14 de dados) para 28 amostras (o mesmo do SPU do PS1).</summary>
    public const int AdpcmBlocoBytes = 16, AdpcmBlocoAmostras = 28;

    /// <summary>O macrobloco do IPU: 16x16 pixels.</summary>
    public const int Macrobloco = 16;
    /// <summary>O máximo de macroblocos de um quadro da engine (640x448: o mpeg.h da engine, DT-90).</summary>
    public const int MacroblocosMax = 1120;

    /// <summary>Os qwords (16 bytes) do pacote por vértice que passa pelo recorte: 1 sem textura, 2 com (recorte.h).</summary>
    public const int QwordsVerticeSem = 1, QwordsVerticeCom = 2;
    /// <summary>O recorte pode dobrar os vértices (um triângulo cortado vira 2 ou mais): o MUNDO_SAIDA_SEM/COM do mundo.h.</summary>
    public const int FatorRecorte = 2;

    /// <summary>Bits por pixel e o tamanho da página (em pixels) de cada formato.</summary>
    public static (int Bits, int PaginaL, int PaginaA) Formato(Ps2FormatoGs f) => f switch
    {
        Ps2FormatoGs.Psmct32 => (32, 64, 32),
        Ps2FormatoGs.Psmct16 => (16, 64, 64),
        Ps2FormatoGs.Psmt8 => (8, 128, 64),
        Ps2FormatoGs.Psmt4 => (4, 128, 128),
        _ => throw new ArgumentOutOfRangeException(nameof(f)),
    };

    /// <summary>
    /// Uma área de <paramref name="largura"/> x <paramref name="altura"/> no formato <paramref name="formato"/>: os bytes
    /// (largura x altura x bits / 8), arredondados para cima ao bloco de 256 e às páginas inteiras de 8 KB (as páginas
    /// cobrem a largura e a altura separadas, como um framebuffer). Lados de 1 a 2048 (o máximo do GS).
    /// </summary>
    public static Ps2VramConta Vram(int largura, int altura, Ps2FormatoGs formato)
    {
        if (largura is < 1 or > 2048) throw new ArgumentOutOfRangeException(nameof(largura), "A largura vai de 1 a 2048.");
        if (altura is < 1 or > 2048) throw new ArgumentOutOfRangeException(nameof(altura), "A altura vai de 1 a 2048.");
        var (bits, pl, pa) = Formato(formato);
        int bytes = (int)(((long)largura * altura * bits + 7) / 8);
        int blocos = (bytes + BlocoBytes - 1) / BlocoBytes * BlocoBytes;
        int nl = (largura + pl - 1) / pl, na = (altura + pa - 1) / pa;
        int paginas = nl * na * PaginaBytes;
        return new Ps2VramConta(largura, altura, formato, bits, bytes, blocos, nl, na, paginas, 100.0 * paginas / VramBytes);
    }

    /// <summary>
    /// A VRAM que sobra depois das 2 telas e do zbuffer de 640x448 (a mesma tela do <see cref="Ps2Orcamento.VramLivre"/>), aqui
    /// pela conta das páginas: 4 MB menos 3 vezes as páginas da tela de 32 ou de 16 bits.
    /// </summary>
    public static int VramLivreTela(bool tela16)
    {
        Ps2VramConta t = Vram(640, 448, tela16 ? Ps2FormatoGs.Psmct16 : Ps2FormatoGs.Psmct32);
        return VramBytes - 3 * t.BytesPaginas;
    }

    /// <summary>
    /// Um som de <paramref name="amostras"/> amostras a <paramref name="taxa"/> Hz no ADPCM do SPU2: blocos = amostras / 28
    /// arredondado para cima, bytes = blocos x 16; a porcentagem dos 2 MB do SPU2 e do limite dos sons da engine
    /// (<see cref="Ps2Projeto.SonsBytesMax"/>).
    /// </summary>
    public static Ps2SomConta Som(long amostras, int taxa)
    {
        if (amostras < 1) throw new ArgumentOutOfRangeException(nameof(amostras), "O som tem de ter pelo menos 1 amostra.");
        if (taxa is < 1 or > 48000) throw new ArgumentOutOfRangeException(nameof(taxa), "A taxa vai de 1 a 48000 Hz (o máximo do SPU2).");
        long blocos = (amostras + AdpcmBlocoAmostras - 1) / AdpcmBlocoAmostras;
        long bytes = blocos * AdpcmBlocoBytes;
        return new Ps2SomConta(amostras, taxa, blocos, bytes, 100.0 * bytes / Spu2Bytes, 100.0 * bytes / Ps2Projeto.SonsBytesMax, bytes <= Ps2Projeto.SonsBytesMax);
    }

    /// <summary>O mesmo som medido em segundos: amostras = segundos x taxa (arredondado para cima).</summary>
    public static Ps2SomConta SomSegundos(double segundos, int taxa)
    {
        if (!(segundos > 0) || double.IsInfinity(segundos)) throw new ArgumentOutOfRangeException(nameof(segundos), "A duração tem de ser maior que 0.");
        return Som((long)Math.Ceiling(segundos * taxa), taxa);
    }

    /// <summary>
    /// Um quadro de vídeo de <paramref name="largura"/> x <paramref name="altura"/>: os macroblocos do IPU (lado / 16 em cada
    /// eixo) contra o máximo da engine (<see cref="MacroblocosMax"/>) e os bytes do quadro em RGBA (4 por pixel). Lado que não
    /// é múltiplo de 16 é recusado (o IPU decodifica em blocos de 16x16).
    /// </summary>
    public static Ps2VideoConta Video(int largura, int altura)
    {
        if (largura < Macrobloco || largura % Macrobloco != 0) throw new ArgumentException($"A largura ({largura}) tem de ser múltipla de 16.", nameof(largura));
        if (altura < Macrobloco || altura % Macrobloco != 0) throw new ArgumentException($"A altura ({altura}) tem de ser múltipla de 16.", nameof(altura));
        int mb = largura / Macrobloco * (altura / Macrobloco);
        return new Ps2VideoConta(largura, altura, mb, mb <= MacroblocosMax, largura * altura * 4);
    }

    /// <summary>
    /// <paramref name="vertices"/> vértices dos objetos num quadro: a RAM do EE (x <see cref="Ps2Orcamento.BytesPorVertice"/>,
    /// contra <see cref="Ps2Projeto.MaxVertsModelos"/> vértices) e o pacote do quadro no pior caso do recorte (x 2), a 1 qword
    /// por vértice sem textura e 2 com, contra o menor pacoteKb aceito (<see cref="Ps2ProjetoInfo.PacoteKbMinimo"/>). O
    /// mínimo inclui a parte fixa do pacote (o texto, os efeitos, os cabeçalhos), que não entra nesta conta.
    /// </summary>
    public static Ps2PacoteConta Pacote(int vertices, bool comTextura)
    {
        if (vertices < 0) throw new ArgumentOutOfRangeException(nameof(vertices), "Os vértices não podem ser negativos.");
        long ram = (long)vertices * Ps2Orcamento.BytesPorVertice;
        long ramLimite = (long)Ps2Projeto.MaxVertsModelos * Ps2Orcamento.BytesPorVertice;
        long qw = (long)vertices * FatorRecorte * (comTextura ? QwordsVerticeCom : QwordsVerticeSem);
        long bytes = qw * 16;
        long minimo = Ps2ProjetoInfo.PacoteKbMinimo * 1024L;
        return new Ps2PacoteConta(vertices, comTextura, ram, ramLimite, qw, bytes, minimo, bytes <= minimo);
    }
}
