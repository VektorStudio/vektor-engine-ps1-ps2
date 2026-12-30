using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ps1Engine.Core.Ps2;

/// <summary>Uma cópia de um modelo da sala: onde fica e o giro em volta do y (em graus; o Lua leva em radianos).</summary>
public sealed class Ps2RwCopia
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }

    /// <summary>O giro em graus (a frente +z vai para (sen, 0, cos), como no rw.h).</summary>
    public double Giro { get; set; }
}

/// <summary>Um .txd da sala: o arquivo de fonte e o nome dele em <c>disco/RW/</c>.</summary>
public sealed class Ps2RwTxdSala
{
    /// <summary>O arquivo de fonte (relativo ao projeto, com /, ou absoluto).</summary>
    public string Arquivo { get; set; } = "";

    /// <summary>O nome no disco (8.3, maiúsculas): vai para <c>disco/RW/NOME.TXD</c>.</summary>
    public string Disco { get; set; } = "";
}

/// <summary>Um modelo da sala (.dff ou .bsp): a posição, as cópias e a sombra.</summary>
public sealed class Ps2RwModeloSala
{
    public string Arquivo { get; set; } = "";
    public string Disco { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }

    /// <summary>As cópias (o <c>ps2.rw_instancias</c>, até 64). Com cópias, o modelo é desenhado só nelas (o rw.h: n_inst).</summary>
    public List<Ps2RwCopia> Copias { get; set; } = [];

    /// <summary>A sombra planar no chão (o <c>ps2.rw_sombra</c>).</summary>
    public bool Sombra { get; set; }

    /// <summary>Velocidade UVAnim em runtime (<c>ps2.rw_uv_anim</c>): voltas por segundo em U e V.</summary>
    public double UvVelU { get; set; }

    /// <inheritdoc cref="UvVelU"/>
    public double UvVelV { get; set; }

    /// <summary>Intensidade MatFX (<c>ps2.rw_matfx</c>): 0 desligado, até 1.0 brilho ambiental/especular.</summary>
    public double MatFxBrilho { get; set; }

    public double MatFxR { get; set; } = 1.0;
    public double MatFxG { get; set; } = 1.0;
    public double MatFxB { get; set; } = 1.0;
}

/// <summary>O documento de uma sala RenderWare: <c>rw_salas/&lt;sala&gt;.json</c>.</summary>
public sealed class Ps2RwSalaDoc
{
    public int Versao { get; set; } = 1;

    /// <summary>O nome da sala do <c>entrar_sala(nome)</c>.</summary>
    public string Sala { get; set; } = "";

    /// <summary>Os .txd, carregados antes dos modelos (na ordem da lista).</summary>
    public List<Ps2RwTxdSala> Texturas { get; set; } = [];

    public List<Ps2RwModeloSala> Modelos { get; set; } = [];
}

/// <summary>O que se sabe de um arquivo da sala: o tamanho, os triângulos (modelos) e o lado de cada textura na VRAM (.txd).</summary>
public sealed record Ps2RwArquivoInfo(string Disco, long Bytes, int? Triangulos, long? VramBytes, int? Texturas, string? Erro);

/// <summary>A conta da memória da sala contra os limites do modo de sala da engine (rw.h e rw.c).</summary>
public sealed record Ps2RwOrcamento(long BytesArquivos, long RamBytes, bool RamCompleta, long VramBytes, bool VramCompleta, int Modelos, int Texturas,
    int Copias, List<Ps2RwArquivoInfo> Arquivos, List<string> Avisos)
{
    public bool Cabe => Avisos.Count == 0;
}

/// <summary>O resultado do salvar: o json, o Lua, os arquivos copiados para o disco e os avisos.</summary>
public sealed record Ps2RwSalaResultado(string Json, string Lua, List<string> Copiados, Ps2RwOrcamento Orcamento);

/// <summary>
/// HE16 (22/11/2026): o modo de sala do RenderWare pelo Studio. Uma sala é um json (<c>rw_salas/&lt;sala&gt;.json</c>) com os
/// .txd e os modelos (.dff ou .bsp) da sala, a posição, as cópias e a sombra de cada modelo. O salvar copia os arquivos para
/// <c>disco/RW/</c> (o disco/ vai inteiro para a ISO; nomes 8.3) e refaz o <c>scripts/rw_gerado.lua</c>, um módulo com o
/// <c>montar(nome)</c> que chama o <c>ps2.rw_texturas</c>, o <c>ps2.rw_modelo</c>, o <c>ps2.rw_instancias</c> e o
/// <c>ps2.rw_sombra</c> (as assinaturas do script.c da engine). A memória da sala (a arena de 4 MB e os 256 KB de VRAM) é
/// zerada pela engine a cada troca de sala (sala.c: o Rw_SalaComecar antes do entrar_sala).
/// </summary>
public static class Ps2RwSala
{
    public const string PastaSalas = "rw_salas";
    public const string PastaDisco = "RW";
    public const string ModuloLua = "rw_gerado";
    public const string ArquivoLua = ModuloLua + ".lua";

    // os limites da engine (engines/ps2/modelo3d/src/rw.h e rw.c), copiados daqui: mudou lá, muda aqui
    /// <summary>rw.c: RW_ARENA_SALA (4 * 1024 * 1024), a RAM da sala.</summary>
    public const long ArenaSala = 4 * 1024 * 1024;

    /// <summary>rw.c: RW_VRAM_SALA = 131072 palavras (512 KB), a VRAM das texturas da sala.</summary>
    public const long VramSala = 131072L * 4;

    /// <summary>rw.h: RW_MAX_MODELOS (16, contando os de fora do modo de sala).</summary>
    public const int ModelosMax = 16;

    /// <summary>rw.h: RW_MAX_VERTS = 30000 vértices por modelo (3 por triângulo).</summary>
    public const int TriangulosMax = 30000 / 3;

    /// <summary>rw.h: RW_MAX_INST (as cópias de um modelo).</summary>
    public const int CopiasMax = 64;

    /// <summary>rw.h: RW_MAX_TEXTURAS (todas, as do jogo inteiro e as da sala).</summary>
    public const int TexturasMax = 64;

    /// <summary>rw.h: RW_TEX_LADO_MAX (o lado maior na VRAM; > 128 sobe como PSMT8+CLUT até 256).</summary>
    public const int LadoMax = 256;

    /// <summary>rw.c (Reservar): 6 vetores de 16 bytes por vértice (pos, nrm, st, cor, cor_luz, cor_i) na arena.</summary>
    public const int BytesPorVertice = 6 * 16;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // ------------------------------------------------------------------ o json

    /// <summary>O nome do arquivo do json da sala (o que não vale em nome de arquivo vira _).</summary>
    public static string NomeArquivo(string sala)
    {
        string s = new([.. sala.Trim().Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_')]);
        return s.Length == 0 ? "_" : s;
    }

    public static string CaminhoJson(string projeto, string sala) => Path.Combine(projeto, PastaSalas, NomeArquivo(sala) + ".json");

    public static string Serializar(Ps2RwSalaDoc d) => JsonSerializer.Serialize(d, Json);

    public static Ps2RwSalaDoc Desserializar(string texto) =>
        JsonSerializer.Deserialize<Ps2RwSalaDoc>(texto, Json) ?? throw new InvalidDataException("o json da sala RenderWare está vazio");

    public static Ps2RwSalaDoc Ler(string arquivo) => Desserializar(File.ReadAllText(arquivo));

    public static void Gravar(string arquivo, Ps2RwSalaDoc d)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(arquivo))!);
        File.WriteAllText(arquivo, Serializar(d), new UTF8Encoding(false));
    }

    /// <summary>As salas do projeto (os <c>rw_salas/*.json</c>), em ordem de nome; o que não abre fica de fora.</summary>
    public static List<Ps2RwSalaDoc> Todas(string projeto)
    {
        string pasta = Path.Combine(projeto, PastaSalas);
        var o = new List<Ps2RwSalaDoc>();
        if (!Directory.Exists(pasta)) return o;
        foreach (string a in Directory.EnumerateFiles(pasta, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                o.Add(Ler(a));
            }
            catch (Exception e) when (e is IOException or JsonException or InvalidDataException)
            {
                // um json quebrado não derruba os outros
                System.Diagnostics.Trace.TraceWarning($"[Ps2RwSala] Sala RW ignorada ({a}): {e.Message}");
            }
        }
        return o;
    }

    public static string Resolver(string projeto, string caminho) =>
        string.IsNullOrWhiteSpace(caminho) ? "" : Path.IsPathRooted(caminho) ? caminho : Path.GetFullPath(Path.Combine(projeto, caminho));

    public static string Relativo(string projeto, string arquivo)
    {
        string r = Path.GetRelativePath(projeto, arquivo);
        return r.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(r) ? arquivo : r.Replace('\\', '/');
    }

    // ------------------------------------------------------------------ os nomes do disco (ISO9660 nível 1)

    private static bool Letra(char c) => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_';

    /// <summary>O nome vale no disco: de 1 a 8 letras (A-Z, 0-9, _), ponto e a extensão .DFF, .BSP ou .TXD.</summary>
    public static bool NomeDiscoValido(string nome)
    {
        string[] p = nome.Split('.');
        return p.Length == 2 && p[0].Length is >= 1 and <= 8 && p[0].All(Letra) && p[1] is "DFF" or "BSP" or "TXD";
    }

    /// <summary>A extensão no disco do arquivo de fonte (.dff, .bsp ou .txd), ou null.</summary>
    public static string? Extensao(string arquivo) => Path.GetExtension(arquivo).ToLowerInvariant() switch
    {
        ".dff" => "DFF",
        ".bsp" => "BSP",
        ".txd" => "TXD",
        _ => null,
    };

    /// <summary>
    /// O nome 8.3 do arquivo no disco: o nome da fonte em maiúsculas, só A-Z, 0-9 e _, até 8 letras. Se o nome já está
    /// tomado por outra fonte (<paramref name="tomados"/>: o nome do disco e a fonte), os 2 últimos viram um número.
    /// </summary>
    public static string NomeDisco(string arquivo, IReadOnlyDictionary<string, string> tomados)
    {
        string ext = Extensao(arquivo) ?? throw new ArgumentException($"\"{Path.GetFileName(arquivo)}\" não é .dff, .bsp nem .txd");
        string b = new([.. Path.GetFileNameWithoutExtension(arquivo).ToUpperInvariant().Normalize(NormalizationForm.FormD).Where(Letra)]);
        if (b.Length == 0) b = "RW";
        if (b.Length > 8) b = b[..8];
        string fonte = Path.GetFullPath(arquivo);
        bool Livre(string n) => !tomados.TryGetValue(n, out string? f) || string.Equals(f, fonte, StringComparison.OrdinalIgnoreCase);
        string nome = b + "." + ext;
        for (int i = 1; !Livre(nome) && i < 100; i++) nome = (b.Length > 6 ? b[..6] : b) + i.ToString("00", CultureInfo.InvariantCulture) + "." + ext;
        if (!Livre(nome)) throw new InvalidOperationException($"não achei um nome livre no disco para {Path.GetFileName(arquivo)}");
        return nome;
    }

    /// <summary>Os nomes do disco já usados pelas salas do projeto (o nome e a fonte).</summary>
    public static Dictionary<string, string> Tomados(string projeto, IEnumerable<Ps2RwSalaDoc> docs)
    {
        var o = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Ps2RwSalaDoc d in docs)
        {
            foreach (var (disco, arq) in d.Texturas.Select(t => (t.Disco, t.Arquivo)).Concat(d.Modelos.Select(m => (m.Disco, m.Arquivo))))
                if (disco.Length > 0 && arq.Length > 0) o.TryAdd(disco, Resolver(projeto, arq));
        }
        return o;
    }

    /// <summary>Dá o nome do disco aos itens que ainda não têm (os outros ficam como estão).</summary>
    public static void Nomear(string projeto, Ps2RwSalaDoc d)
    {
        Dictionary<string, string> tomados = Tomados(projeto, Todas(projeto).Where(x => x.Sala.Trim() != d.Sala.Trim()).Append(d));
        foreach (Ps2RwTxdSala t in d.Texturas.Where(t => t.Disco.Length == 0))
        {
            t.Disco = NomeDisco(Resolver(projeto, t.Arquivo), tomados);
            tomados[t.Disco] = Resolver(projeto, t.Arquivo);
        }
        foreach (Ps2RwModeloSala m in d.Modelos.Where(m => m.Disco.Length == 0))
        {
            m.Disco = NomeDisco(Resolver(projeto, m.Arquivo), tomados);
            tomados[m.Disco] = Resolver(projeto, m.Arquivo);
        }
    }

    // ------------------------------------------------------------------ o que cada arquivo pesa

    /// <summary>O lado na VRAM (rw.c, Lado): a potência de 2 mais perto de baixo, de 8 até 128.</summary>
    public static int Lado(int v)
    {
        int l = 8;
        while (l * 2 <= v && l * 2 <= LadoMax) l *= 2;
        return l;
    }

    /// <summary>
    /// As palavras da VRAM de uma textura da sala (rw.c: a largura do buffer é no mínimo 64; graph_vram_size em 32 bits com
    /// a largura em múltiplos de 64 e o alinhamento de bloco, 64 palavras; o uso anda em blocos de 64).
    /// </summary>
    public static long PalavrasVram(int largura, int altura)
    {
        int w = Lado(largura), h = Lado(altura), bw = Math.Max(64, w);
        long p = (long)((bw + 63) & ~63) * h;
        return (p + 63) & ~63L;
    }

    /// <summary>
    /// Os triângulos de um mundo (.bsp): o número do cabeçalho do mundo (o bloco 0x0B; o struct dele, como o orwf_world.c lê,
    /// com as propriedades de superfície nas versões antigas, de 52 ou 76 bytes). A engine confere que bate com os setores.
    /// </summary>
    public static int TriangulosBsp(byte[] d)
    {
        if (d.Length < 24 || BinaryPrimitives.ReadUInt32LittleEndian(d) != 0x0B) throw new InvalidDataException("não é um mundo RenderWare (.bsp): o 1º bloco não é o 0x0B");
        if (BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(12)) != 0x01) throw new InvalidDataException("o mundo não começa pelo struct (0x01)");
        int tam = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(16));
        int o = 24 + 4 + 12 + (tam is 52 or 76 ? 12 : 0);
        if (o + 4 > d.Length || o + 4 > 24 + tam) throw new InvalidDataException("o struct do mundo está cortado");
        return (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(o));
    }

    /// <summary>O tamanho, os triângulos (modelo) ou a VRAM (.txd) de um arquivo; o que não dá para ler vem com o erro.</summary>
    public static Ps2RwArquivoInfo Info(string arquivo, string disco)
    {
        if (!File.Exists(arquivo)) return new Ps2RwArquivoInfo(disco, 0, null, null, null, "o arquivo não existe");
        byte[] d = File.ReadAllBytes(arquivo);
        try
        {
            switch (Extensao(arquivo))
            {
                case "TXD":
                {
                    List<RwTextura> t = RwTxd.Ler(d);
                    return new Ps2RwArquivoInfo(disco, d.Length, null, t.Sum(x => PalavrasVram(x.Largura, x.Altura)) * 4, t.Count, null);
                }
                case "BSP":
                    return new Ps2RwArquivoInfo(disco, d.Length, TriangulosBsp(d), null, null, null);
                case "DFF":
                    return new Ps2RwArquivoInfo(disco, d.Length, RwDff.Ler(d).Sum(g => g.Triangulos.Count), null, null, null);
                default:
                    return new Ps2RwArquivoInfo(disco, d.Length, null, null, null, "não é .dff, .bsp nem .txd");
            }
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException or NotSupportedException or OverflowException)
        {
            return new Ps2RwArquivoInfo(disco, d.Length, null, null, null, e.Message);
        }
    }

    /// <summary>A caixa do modelo no chão (x e z, no espaço dele), para a vista de cima; null quando não dá para ler.</summary>
    public static (float X0, float Z0, float X1, float Z1)? Caixa(string arquivo)
    {
        try
        {
            if (Extensao(arquivo) != "DFF" || !File.Exists(arquivo)) return null;
            List<Vector3> p = [.. RwDff.Ler(arquivo).SelectMany(g => g.Posicoes)];
            if (p.Count == 0) return null;
            return (p.Min(v => v.X), p.Min(v => v.Z), p.Max(v => v.X), p.Max(v => v.Z));
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// O orçamento da sala: a arena (6 vetores de 16 bytes por vértice, 3 vértices por triângulo, como o Reservar do rw.c)
    /// contra os 4 MB, a VRAM das texturas contra os 256 KB, e os limites de modelos, triângulos, cópias e texturas.
    /// </summary>
    public static Ps2RwOrcamento Orcamento(string projeto, Ps2RwSalaDoc d)
    {
        // a fonte; sem ela, a cópia que já está em disco/RW
        Ps2RwArquivoInfo Info(string arquivo, string disco)
        {
            string fonte = Resolver(projeto, arquivo), copia = Path.Combine(projeto, "disco", PastaDisco, disco);
            return Ps2RwSala.Info(!File.Exists(fonte) && NomeDiscoValido(disco) && File.Exists(copia) ? copia : fonte, disco);
        }
        var avisos = new List<string>();
        var infos = new List<Ps2RwArquivoInfo>();
        long bytes = 0, ram = 0, vram = 0;
        bool ramOk = true, vramOk = true;
        int texturas = 0;
        foreach (Ps2RwTxdSala t in d.Texturas)
        {
            Ps2RwArquivoInfo i = Info(t.Arquivo, t.Disco);
            infos.Add(i);
            bytes += i.Bytes;
            if (i.VramBytes is { } v) vram += v;
            else vramOk = false;
            texturas += i.Texturas ?? 0;
            if (i.Erro != null) avisos.Add($"{Path.GetFileName(t.Arquivo)}: {i.Erro} (a VRAM dele não foi medida)");
        }
        foreach (Ps2RwModeloSala m in d.Modelos)
        {
            Ps2RwArquivoInfo i = Info(m.Arquivo, m.Disco);
            infos.Add(i);
            bytes += i.Bytes;
            if (i.Triangulos is { } n)
            {
                ram += (long)n * 3 * BytesPorVertice;
                if (n > TriangulosMax) avisos.Add($"{m.Disco}: {n} triângulos; a engine aceita até {TriangulosMax} por modelo");
                if (n == 0) avisos.Add($"{m.Disco}: nenhum triângulo (a engine recusa o modelo vazio)");
            }
            else
            {
                ramOk = false;
                avisos.Add($"{Path.GetFileName(m.Arquivo)}: {i.Erro} (a RAM dele não foi medida)");
            }
            if (m.Copias.Count > CopiasMax) avisos.Add($"{m.Disco}: {m.Copias.Count} cópias; a engine aceita até {CopiasMax}");
        }
        if (d.Modelos.Count > ModelosMax) avisos.Add($"{d.Modelos.Count} modelos; a engine aceita {ModelosMax} (contando os carregados fora da sala)");
        if (texturas > TexturasMax) avisos.Add($"{texturas} texturas; a engine aceita {TexturasMax} (contando as do jogo inteiro)");
        if (ram > ArenaSala) avisos.Add($"a RAM da sala passa da arena: {Kb(ram)} de {Kb(ArenaSala)} (o modelo que não cabe é recusado com \"sem memoria\")");
        if (vram > VramSala) avisos.Add($"as texturas passam da VRAM da sala: {Kb(vram)} de {Kb(VramSala)} (a textura que não cabe não sobe)");
        if (d.Sala.Trim().Length == 0) avisos.Add("a sala não tem nome: o Lua gerado põe na sala \"\" (escreva o nome do entrar_sala)");
        return new Ps2RwOrcamento(bytes, ram, ramOk, vram, vramOk, d.Modelos.Count, texturas, d.Modelos.Sum(m => m.Copias.Count), infos, avisos);
    }

    public static string Kb(long b) => (b / 1024.0).ToString("0.0", CultureInfo.GetCultureInfo("pt-BR")) + " KB";

    /// <summary>O orçamento em texto (para a tela e o ps1cli).</summary>
    public static string Texto(Ps2RwOrcamento o)
    {
        var sb = new StringBuilder();
        CultureInfo br = CultureInfo.GetCultureInfo("pt-BR");
        sb.Append(br, $"RAM da sala (arena): {Kb(o.RamBytes)} de {Kb(ArenaSala)} ({100.0 * o.RamBytes / ArenaSala:0.0}%){(o.RamCompleta ? "" : ", sem os não medidos")}\n");
        sb.Append(br, $"VRAM das texturas: {Kb(o.VramBytes)} de {Kb(VramSala)} ({100.0 * o.VramBytes / VramSala:0.0}%){(o.VramCompleta ? "" : ", sem os não medidos")}\n");
        sb.Append(CultureInfo.InvariantCulture, $"Modelos {o.Modelos}/{ModelosMax}, texturas {o.Texturas}/{TexturasMax}, cópias {o.Copias}; os arquivos no disco: {Kb(o.BytesArquivos)}\n");
        foreach (Ps2RwArquivoInfo i in o.Arquivos)
        {
            string q = i.Triangulos is { } n ? $"{n} triângulos, {Kb((long)n * 3 * BytesPorVertice)} na arena"
                : i.VramBytes is { } v ? $"{i.Texturas} textura(s), {Kb(v)} na VRAM" : "não medido";
            sb.Append(CultureInfo.InvariantCulture, $"  {(i.Disco.Length > 0 ? i.Disco : "(sem nome)")}: {Kb(i.Bytes)}; {q}\n");
        }
        foreach (string a in o.Avisos) sb.Append("⚠ ").Append(a).Append('\n');
        return sb.ToString().TrimEnd('\n');
    }

    // ------------------------------------------------------------------ o Lua

    private static string N(double v)
    {
        string s = Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);
        return s == "-0" ? "0" : s;
    }

    private static string TextoLua(string s) => "\"" + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal) + "\"";

    /// <summary>
    /// O <c>scripts/rw_gerado.lua</c>: um módulo (o Studio junta os <c>scripts/*.lua</c> como módulos do <c>require</c>) com
    /// uma função por sala. Cada uma sobe os .txd (<c>ps2.rw_texturas(caminho)</c>), põe os modelos
    /// (<c>ps2.rw_modelo(caminho, x, y, z)</c>, que devolve o número ou nil e o erro), as cópias
    /// (<c>ps2.rw_instancias(n, { x, y, z, yaw, ... })</c>, o yaw em radianos) e a sombra (<c>ps2.rw_sombra(n, true)</c>).
    /// <c>M.num["NOME.DFF"]</c> guarda o número de cada modelo (para o <c>ps2.rw_mover</c> e o <c>ps2.rw_apagar</c>) e
    /// <c>M.erros</c> o que a engine recusou. No jogo.lua: <c>local rw = require("rw_gerado")</c> e, no
    /// <c>entrar_sala(nome)</c>, <c>rw.montar(nome)</c>.
    /// </summary>
    public static string GerarLua(IEnumerable<Ps2RwSalaDoc> docs)
    {
        var sb = new StringBuilder();
        sb.Append("-- AUTO-GERADO pelo Studio (🗺 Mundo → 🏠 Cena → 🧱 Sala RenderWare, HE16) a partir de rw_salas/*.json.\n");
        sb.Append("-- Não edite: é refeito a cada Salvar (e pelo ps1cli ps2 rw-sala --de).\n");
        sb.Append("-- No jogo.lua:\n--   local rw = require(\"rw_gerado\")\n--   function entrar_sala(nome)\n--     rw.montar(nome)  -- os .txd e os modelos RenderWare da sala (a engine zera a memória da sala a cada troca)\n--   end\n");
        sb.Append("local M = { salas = {}, num = {}, erros = {} }\n\n");
        sb.Append("local function erro(caminho, e)\n  M.erros[#M.erros + 1] = caminho .. \": \" .. tostring(e)\nend\n");
        var porSala = docs.GroupBy(d => d.Sala.Trim()).OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var g in porSala)
        {
            sb.Append(CultureInfo.InvariantCulture, $"\nM.salas[{TextoLua(g.Key)}] = function()\n  local n, e\n");
            foreach (Ps2RwSalaDoc d in g)
            {
                foreach (Ps2RwTxdSala t in d.Texturas.Where(t => NomeDiscoValido(t.Disco)))
                {
                    string c = PastaDisco + "/" + t.Disco;
                    sb.Append(CultureInfo.InvariantCulture, $"  n, e = ps2.rw_texturas(\"{c}\")\n  if not n then erro(\"{c}\", e) end\n");
                }
                foreach (Ps2RwModeloSala m in d.Modelos.Where(m => NomeDiscoValido(m.Disco)))
                {
                    string c = PastaDisco + "/" + m.Disco;
                    sb.Append(CultureInfo.InvariantCulture, $"  n, e = ps2.rw_modelo(\"{c}\", {N(m.X)}, {N(m.Y)}, {N(m.Z)})\n");
                    sb.Append(CultureInfo.InvariantCulture, $"  if not n then\n    erro(\"{c}\", e)\n  else\n    M.num[\"{m.Disco}\"] = n\n");
                    if (m.Copias.Count > 0)
                    {
                        sb.Append("    ps2.rw_instancias(n, {");
                        for (int i = 0; i < m.Copias.Count; i++)
                        {
                            Ps2RwCopia k = m.Copias[i];
                            sb.Append(i == 0 ? " " : ", ").Append(N(k.X)).Append(", ").Append(N(k.Y)).Append(", ").Append(N(k.Z)).Append(", ")
                              .Append(N(k.Giro * Math.PI / 180.0));
                        }
                        sb.Append(" })\n");
                    }
                    if (m.Sombra) sb.Append("    ps2.rw_sombra(n, true)\n");
                    if (m.UvVelU != 0 || m.UvVelV != 0)
                        sb.Append(CultureInfo.InvariantCulture, $"    ps2.rw_uv_anim(n, {N(m.UvVelU)}, {N(m.UvVelV)})\n");
                    if (m.MatFxBrilho > 0)
                        sb.Append(CultureInfo.InvariantCulture, $"    ps2.rw_matfx(n, {N(m.MatFxBrilho)}, {N(m.MatFxR)}, {N(m.MatFxG)}, {N(m.MatFxB)})\n");
                    sb.Append("  end\n");
                }
            }
            sb.Append("end\n");
        }
        sb.Append("\n-- põe os .txd e os modelos da sala; devolve true quando a sala tem modelos RenderWare (os erros ficam em M.erros)\n");
        sb.Append("function M.montar(nome)\n  M.num, M.erros = {}, {}\n  local f = M.salas[nome]\n  if f then\n    f()\n    return true\n  end\n  return false\nend\n\nreturn M\n");
        return sb.ToString();
    }

    /// <summary>Refaz o <c>scripts/rw_gerado.lua</c> com todas as salas do projeto; devolve o caminho.</summary>
    public static string GravarLua(string projeto)
    {
        string arq = Path.Combine(projeto, "scripts", ArquivoLua);
        Directory.CreateDirectory(Path.GetDirectoryName(arq)!);
        File.WriteAllText(arq, GerarLua(Todas(projeto)), new UTF8Encoding(false));
        return arq;
    }

    // ------------------------------------------------------------------ salvar (o Studio e o ps1cli ps2 rw-sala --de)

    /// <summary>
    /// Salva a sala: dá os nomes do disco que faltam, copia cada arquivo para <c>disco/RW/</c> (quando a fonte existe; sem
    /// a fonte, o que já está no disco fica), grava o json e refaz o <c>scripts/rw_gerado.lua</c>. Um arquivo sem a fonte e
    /// sem a cópia no disco é recusado (nada é gravado).
    /// </summary>
    public static Ps2RwSalaResultado Salvar(string projeto, Ps2RwSalaDoc d)
    {
        Nomear(projeto, d);
        string pasta = Path.Combine(projeto, "disco", PastaDisco);
        var itens = d.Texturas.Select(t => (t.Arquivo, t.Disco)).Concat(d.Modelos.Select(m => (m.Arquivo, m.Disco))).ToList();
        foreach (var (arq, disco) in itens)
        {
            if (!NomeDiscoValido(disco)) throw new ArgumentException($"\"{disco}\" não vale no disco (de 1 a 8 letras A-Z, 0-9 ou _, e .DFF, .BSP ou .TXD)");
            if (!File.Exists(Resolver(projeto, arq)) && !File.Exists(Path.Combine(pasta, disco)))
                throw new FileNotFoundException($"{arq}: o arquivo não existe (nem a cópia em disco/RW/{disco})");
        }
        var copiados = new List<string>();
        Directory.CreateDirectory(pasta);
        foreach (var (arq, disco) in itens)
        {
            string fonte = Resolver(projeto, arq), destino = Path.Combine(pasta, disco);
            if (!File.Exists(fonte) || string.Equals(Path.GetFullPath(fonte), Path.GetFullPath(destino), StringComparison.OrdinalIgnoreCase)) continue;
            File.Copy(fonte, destino, true);
            copiados.Add(destino);
        }
        string json = CaminhoJson(projeto, d.Sala);
        Gravar(json, d);
        string lua = GravarLua(projeto);
        return new Ps2RwSalaResultado(json, lua, copiados, Orcamento(projeto, d));
    }
}
