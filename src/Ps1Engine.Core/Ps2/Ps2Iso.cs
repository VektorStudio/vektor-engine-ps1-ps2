using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>O resultado de gerar o disco de um jogo de PS2.</summary>
public sealed record Ps2Disco(string Iso, int Setores, int Arquivos, List<string> Avisos);

/// <summary>FR5 (21/11/2026): onde um arquivo ficou na ISO: o caminho no disco, o primeiro setor (LBA), os setores e os bytes.</summary>
public sealed record Ps2LbaArquivo(string Caminho, int Lba, int Setores, int Bytes);

/// <summary>
/// Gravador próprio de imagem ISO9660 (ECMA-119, nível 1) com setores de 2048 bytes, a forma de um DVD (ou de um CD
/// Mode 1) de PS2: setores 0 a 15 zerados (área de sistema), o Primary Volume Descriptor (system id "PLAYSTATION") no
/// 16, o terminador no 17, as path tables L e M, os diretórios e os arquivos contíguos. O jogo dá boot pelo
/// <c>SYSTEM.CNF</c> (<c>BOOT2 = cdrom0:\JOGO.ELF;1</c>).
/// </summary>
public static class Ps2Iso
{
    public const int Setor = 2048;
    public const string NomeElf = "JOGO.ELF";

    /// <summary>O arquivo de teste do DISCOTEST: o jogo refaz os bytes pela mesma fórmula e confere todos.</summary>
    public const string ArquivoTeste = "TESTE.BIN";
    public const int TamanhoTeste = 300_000;

    public static byte ByteTeste(int i) => (byte)((i * 31 + 7) ^ (i >> 8));

    /// <summary>
    /// O ID do jogo no formato dos discos de PS2 (4 letras, "_", 3 números, ".", 2 números: ABCD_123.45). É o nome do ELF
    /// de boot na ISO de entrega e no BOOT2 do SYSTEM.CNF: o Open PS2 Loader lê o ID dali e usa nele a arte da pasta ART/
    /// (ABCD_123.45_COV.png...), a configuração do jogo e o cartão virtual. Com o BOOT2 apontando para JOGO.ELF, o OPL
    /// mostrava "JOGO.ELF" no lugar do ID (17/11, no PS2 do usuário). O nome cabe no ISO9660 nível 1 (8 + 3).
    /// </summary>
    public static bool IdValido(string id) => System.Text.RegularExpressions.Regex.IsMatch(id, @"^[A-Z]{4}_\d{3}\.\d{2}$");

    private static readonly Lazy<HashSet<string>> Seriais = new(() =>
    {
        using Stream s = typeof(Ps2Iso).Assembly.GetManifestResourceStream("Ps2SeriaisOficiais.txt")
            ?? throw new InvalidOperationException("falta o recurso Ps2SeriaisOficiais.txt no Ps1Engine.Core");
        using var r = new StreamReader(s);
        var lista = new HashSet<string>(StringComparer.Ordinal);
        while (r.ReadLine() is { } linha)
            if (linha.Length > 0 && linha[0] != '#') lista.Add(linha.Trim());
        return lista;
    });

    /// <summary>
    /// GID1: os seriais oficiais do PS2 no formato do SYSTEM.CNF (SLUS_200.62), do GameIndex.yaml do PCSX2
    /// (<c>Ps2SeriaisOficiais.txt</c>, refeito pelo <c>tools/ps2_seriais.py</c>).
    /// </summary>
    public static IReadOnlySet<string> SeriaisOficiais => Seriais.Value;

    /// <summary>GID1: o ID é o serial de um disco oficial (o OPL daria a ele a capa e a configuração desse jogo).</summary>
    public static bool SerialOficial(string id) => Seriais.Value.Contains((id ?? "").Trim().ToUpperInvariant());

    /// <summary>
    /// O ID do jogo do projeto (GID3, 20/11/2026): o campo <c>id</c> do <c>ps2projeto.json</c>, escolhido pelo
    /// desenvolvedor ou sorteado. Vazio, o ID é sorteado (<see cref="SortearId"/>) e gravado no projeto, e as ISOs
    /// seguintes saem com o mesmo: o OPL guarda a capa (ART/), a configuração e o cartão virtual pelo ID, e um ID novo a
    /// cada ISO fazia o jogo perder tudo isso. Um ID gravado fora do formato para a entrega com o erro (o ArgumentException
    /// que o ps1cli mostra), em vez de sortear outro calado. Sem o <c>ps2projeto.json</c>, só sorteia.
    /// </summary>
    public static string IdDoJogo(string projectDir)
    {
        Ps2ProjetoInfo? info = Ps2Projeto.Info(projectDir);
        if (!string.IsNullOrWhiteSpace(info?.Id))
        {
            string gravado = info.Id.Trim().ToUpperInvariant();
            if (!IdValido(gravado))
                throw new ArgumentException($"o ID '{info.Id}' do {Ps2ProjetoInfo.FileName} não está no formato ABCD_123.45 (4 letras, _, 3 números, ponto, 2 números); corrija ou apague o campo id para sortear outro");
            return gravado;
        }
        string id = SortearId(info?.Nome is { Length: > 0 } n ? n : Path.GetFileName(Path.TrimEndingDirectorySeparator(projectDir)));
        if (info != null) GravarId(projectDir, id);
        return id;
    }

    /// <summary>
    /// Sorteia um ID: H (de homebrew), as 3 primeiras letras do nome sem acento ("Ponto Morto" = HPON; X completa o que
    /// faltar) e 5 números do gerador de números aleatórios do sistema. Os discos da Sony começam com S ou P (SLUS, SCES,
    /// PBPX...), e o H afasta o sorteio do ID (e da configuração no OPL) de um jogo de verdade. GID2: o ID que cair num
    /// serial oficial (<see cref="SerialOficial"/>) é sorteado de novo. <paramref name="numero"/> e
    /// <paramref name="oficial"/> trocam o gerador e a lista (os testes).
    /// </summary>
    public static string SortearId(string nome, Func<int>? numero = null, Func<string, bool>? oficial = null)
    {
        string letras = "H" + new string((nome ?? "").Normalize(NormalizationForm.FormD).ToUpperInvariant().Where(c => c is >= 'A' and <= 'Z').Take(3).ToArray()).PadRight(3, 'X');
        numero ??= () => System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 100000);
        oficial ??= SerialOficial;
        for (int tentativa = 0; ; tentativa++)
        {
            int n = numero();
            string id = $"{letras}_{n / 100:000}.{n % 100:00}";
            if (!oficial(id)) return id;
            if (tentativa >= 1000) throw new InvalidOperationException($"o sorteio caiu {tentativa + 1} vezes num serial oficial ({letras}_...)");
        }
    }

    /// <summary>
    /// Confere o ID que o desenvolvedor quer: devolve o ID em maiúsculas e os avisos, ou null e o erro em
    /// <paramref name="erro"/>. O aviso sai quando o ID começa com S ou P, como os discos da Sony: o OPL pode dar a ele a
    /// capa e a configuração de um jogo comercial com o mesmo ID (a lista dos IDs oficiais é o GID1 da fila).
    /// </summary>
    public static string? ConferirId(string? id, List<string> avisos, out string erro)
    {
        erro = "";
        string t = (id ?? "").Trim().ToUpperInvariant();
        if (!IdValido(t))
        {
            erro = $"'{id}' não é um ID de disco de PS2: o formato é ABCD_123.45 (4 letras, _, 3 números, ponto, 2 números)";
            return null;
        }
        if (SerialOficial(t))
            avisos.Add($"o ID {t} é o serial de um disco oficial do PS2 (a lista do GameIndex do PCSX2): o OPL mostra a capa e usa a configuração e o cartão virtual desse jogo; escolha outro ou sorteie");
        else if (t[0] is 'S' or 'P')
            avisos.Add($"o ID {t} começa com {t[0]}, como os discos da Sony (SLUS, SCES, PBPX...): se for o ID de um jogo comercial, o OPL mostra a capa e usa a configuração dele; o H de homebrew evita isso");
        return t;
    }

    /// <summary>
    /// Grava o ID no <c>ps2projeto.json</c> (null apaga o campo, e a próxima ISO sorteia), mexendo só no campo <c>id</c>:
    /// os outros campos do arquivo ficam como estão, até os que esta versão do Studio não conhece.
    /// </summary>
    public static void GravarId(string projectDir, string? id)
    {
        string f = Path.Combine(projectDir, Ps2ProjetoInfo.FileName);
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(f)) as System.Text.Json.Nodes.JsonObject
                   ?? throw new ArgumentException($"o {f} não é um objeto JSON");
        if (id == null) json.Remove("id");
        else json["id"] = id;
        File.WriteAllText(f, json.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
    }

    private sealed class Pasta
    {
        public string Nome = "";
        public Pasta? Pai;
        public SortedDictionary<string, Pasta> Pastas = new(StringComparer.Ordinal);
        public SortedDictionary<string, byte[]> Arquivos = new(StringComparer.Ordinal);
        public int Lba, Tamanho, Numero;
    }

    private static readonly char[] Validos = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_".ToCharArray();

    private static string NomeIso(string nome, bool arquivo)
    {
        string n = nome.ToUpperInvariant();
        string[] partes = n.Split('.');
        bool ok = arquivo
            ? partes.Length == 2 && partes[0].Length is >= 1 and <= 8 && partes[1].Length <= 3 && (partes[0] + partes[1]).All(c => Validos.Contains(c))
            : partes.Length == 1 && n.Length is >= 1 and <= 8 && n.All(c => Validos.Contains(c));
        if (!ok) throw new ArgumentException($"'{nome}' não é um nome ISO9660 nível 1 ({(arquivo ? "até 8 letras, ponto e até 3" : "até 8 letras")}, só A-Z, 0-9 e _).");
        return n;
    }

    /// <summary>
    /// FR5 (21/11/2026): o tamanho nominal de um DVD-5 de uma camada ("4,7 GB", 4,7 bilhões de bytes). A ISO maior que isso
    /// precisa de um DVD-9 de camada dupla, com o ponto de troca de camada escolhido na montagem, e o gravador da engine não
    /// faz isso (a pesquisa do kit da Sony, item 5).
    /// </summary>
    public const long Dvd5Bytes = 4_700_000_000L;

    /// <summary>
    /// FR5: a posição de um arquivo na ordem do <c>ordemDisco</c> (o índice do primeiro padrão que casa; o "*" vale
    /// qualquer trecho, sem diferença de maiúscula), ou -1 se nenhum casa.
    /// </summary>
    public static int PosicaoNaOrdem(string caminho, IReadOnlyList<string> ordem)
    {
        for (int i = 0; i < ordem.Count; i++)
        {
            string re = "^" + System.Text.RegularExpressions.Regex.Escape(ordem[i].Trim().Replace('\\', '/').ToUpperInvariant()).Replace("\\*", ".*", StringComparison.Ordinal) + "$";
            if (System.Text.RegularExpressions.Regex.IsMatch(caminho.ToUpperInvariant(), re)) return i;
        }
        return -1;
    }

    /// <summary>
    /// Grava a ISO: <paramref name="arquivos"/> é o caminho no disco (com "/", ex.: "ASSETS/TESTE.BIN") e o conteúdo.
    /// O SYSTEM.CNF e o ELF entram na raiz. FR5: <paramref name="ordemDisco"/> põe os arquivos citados no começo do disco,
    /// nessa ordem (depois do SYSTEM.CNF e do ELF); sem ela, pasta por pasta em ordem alfabética, como sempre.
    /// <paramref name="mapa"/> recebe onde cada arquivo ficou, na ordem do disco. Passar de <see cref="Dvd5Bytes"/> é erro.
    /// </summary>
    public static int Gravar(string iso, byte[] elf, IReadOnlyDictionary<string, byte[]> arquivos, string volume = "PS2GAME", string versao = "1.00", string vmode = "NTSC",
                             string nomeElf = NomeElf, IReadOnlyList<string>? ordemDisco = null, List<Ps2LbaArquivo>? mapa = null)
    {
        // o nome do ELF na raiz (o BOOT2 aponta para ele): o dos jogos é JOGO.ELF; a bancada usa BANCADA.ELF (BC5)
        if (!System.Text.RegularExpressions.Regex.IsMatch(nomeElf, @"^[A-Z0-9_]{1,8}\.ELF$") && !IdValido(nomeElf))
            throw new ArgumentException($"o nome do ELF '{nomeElf}' não cabe no ISO9660 nível 1 (até 8 letras maiúsculas, números ou _, e .ELF; ou um ID de jogo como ABCD_123.45)");
        var raiz = new Pasta();
        void Por(string caminho, byte[] dados)
        {
            string[] p = caminho.Split('/', StringSplitOptions.RemoveEmptyEntries);
            Pasta at = raiz;
            for (int i = 0; i < p.Length - 1; i++)
            {
                string n = NomeIso(p[i], false);
                if (!at.Pastas.TryGetValue(n, out Pasta? f)) at.Pastas[n] = f = new Pasta { Nome = n, Pai = at };
                at = f;
            }
            string nome = NomeIso(p[^1], true);
            if (!at.Arquivos.TryAdd(nome + ";1", dados)) throw new ArgumentException($"'{caminho}' aparece duas vezes no disco.");
        }
        // as 3 chaves que a BIOS exige, nessa ordem (psdevwiki, System.cnf): o ELF, a versão e o modo de vídeo
        string ver = System.Text.RegularExpressions.Regex.IsMatch(versao, @"^\d{1,2}\.\d{2}$") ? versao : "1.00";
        string modo = string.Equals(vmode, "PAL", StringComparison.OrdinalIgnoreCase) ? "PAL" : "NTSC";
        string cnf = $"BOOT2 = cdrom0:\\{nomeElf};1\r\nVER = {ver}\r\nVMODE = {modo}\r\n";
        Por("SYSTEM.CNF", Encoding.ASCII.GetBytes(cnf));
        Por(nomeElf, elf);
        foreach (var (c, d) in arquivos) Por(c, d);

        // as pastas em ordem de nível (a ordem das path tables): o número de cada uma é a posição
        var ordem = new List<Pasta> { raiz };
        for (int i = 0; i < ordem.Count; i++) ordem.AddRange(ordem[i].Pastas.Values);
        for (int i = 0; i < ordem.Count; i++) ordem[i].Numero = i + 1;

        TabelaDeCaminhos(ordem, false, out int tamTabela); // só o tamanho (os LBAs ainda não existem)
        int setoresTabela = (tamTabela + Setor - 1) / Setor;
        int lbaL = 18, lbaM = lbaL + setoresTabela, proximo = lbaM + setoresTabela;
        foreach (Pasta d in ordem)
        {
            d.Tamanho = TamanhoDaPasta(d);
            d.Lba = proximo;
            proximo += d.Tamanho / Setor;
        }
        // os arquivos na ordem de sempre (pasta por pasta, em ordem alfabética); com o ordemDisco, os citados vão para o
        // começo, na ordem dele, logo depois do SYSTEM.CNF e do ELF (a ordenação é estável: o resto fica como estava)
        static string CaminhoDe(Pasta d, string n)
        {
            string c = n.EndsWith(";1", StringComparison.Ordinal) ? n[..^2] : n;
            for (Pasta? p = d; p?.Pai != null; p = p.Pai) c = p.Nome + "/" + c;
            return c;
        }
        var lista = new List<(Pasta D, string N, string Caminho, byte[] Dados)>();
        foreach (Pasta d in ordem)
        {
            foreach (var (n, dados) in d.Arquivos) lista.Add((d, n, CaminhoDe(d, n), dados));
        }
        if (ordemDisco is { Count: > 0 })
        {
            int Chave(string c)
            {
                if (c == "SYSTEM.CNF" || c == nomeElf) return -1;
                int i = PosicaoNaOrdem(c, ordemDisco);
                return i < 0 ? int.MaxValue : i;
            }
            lista = [.. lista.Select((x, i) => (x, i)).OrderBy(t => Chave(t.x.Caminho)).ThenBy(t => t.i).Select(t => t.x)];
        }
        var lbaArquivo = new Dictionary<(Pasta, string), int>();
        foreach (var (d, n, caminho, dados) in lista)
        {
            int s = Math.Max(1, (dados.Length + Setor - 1) / Setor);
            lbaArquivo[(d, n)] = proximo;
            mapa?.Add(new Ps2LbaArquivo(caminho, proximo, s, dados.Length));
            proximo += s;
        }
        int total = proximo;
        if ((long)total * Setor > Dvd5Bytes)
            throw new InvalidOperationException($"a ISO teria {(long)total * Setor / 1_000_000} MB: passa dos 4,7 GB de um DVD de uma camada e precisaria de um DVD de camada dupla (DVD-9), que o gravador da engine não monta");
        using var fs = new FileStream(iso, FileMode.Create, FileAccess.Write);
        fs.SetLength((long)total * Setor);
        void Escrever(int lba, byte[] b)
        {
            fs.Position = (long)lba * Setor;
            fs.Write(b);
        }
        DateTime agora = DateTime.UtcNow;
        Escrever(16, Pvd(volume, total, tamTabela, lbaL, lbaM, raiz, agora));
        var term = new byte[Setor];
        term[0] = 255;
        "CD001"u8.CopyTo(term.AsSpan(1));
        term[6] = 1;
        Escrever(17, term);
        Escrever(lbaL, TabelaDeCaminhos(ordem, false, out _)); // de novo: agora com o LBA de cada pasta
        Escrever(lbaM, TabelaDeCaminhos(ordem, true, out _));
        foreach (Pasta d in ordem) Escrever(d.Lba, Diretorio(d, lbaArquivo, agora));
        foreach (var (d, n, _, dados) in lista) Escrever(lbaArquivo[(d, n)], dados);
        return total;
    }

    private static void Ambos16(Span<byte> s, int v)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(s, (ushort)v);
        BinaryPrimitives.WriteUInt16BigEndian(s[2..], (ushort)v);
    }

    private static void Ambos32(Span<byte> s, int v)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(s, (uint)v);
        BinaryPrimitives.WriteUInt32BigEndian(s[4..], (uint)v);
    }

    private static void Texto(Span<byte> s, string t)
    {
        s.Fill((byte)' ');
        Encoding.ASCII.GetBytes(t.AsSpan(0, Math.Min(t.Length, s.Length)), s);
    }

    private static byte[] Registro(int lba, int tamanho, bool pasta, byte[] id, DateTime t)
    {
        int len = 33 + id.Length + (id.Length % 2 == 0 ? 1 : 0);
        var r = new byte[len];
        r[0] = (byte)len;
        Ambos32(r.AsSpan(2), lba);
        Ambos32(r.AsSpan(10), tamanho);
        r[18] = (byte)(t.Year - 1900);
        r[19] = (byte)t.Month;
        r[20] = (byte)t.Day;
        r[21] = (byte)t.Hour;
        r[22] = (byte)t.Minute;
        r[23] = (byte)t.Second;
        r[24] = 0; // UTC
        r[25] = (byte)(pasta ? 2 : 0);
        Ambos16(r.AsSpan(28), 1);
        r[32] = (byte)id.Length;
        id.CopyTo(r, 33);
        return r;
    }

    private static IEnumerable<(byte[] Id, bool Pasta)> Entradas(Pasta d)
    {
        // a ordem do ISO9660: ".", "..", depois por nome (pastas e arquivos juntos)
        yield return ([0], true);
        yield return ([1], true);
        var nomes = d.Pastas.Keys.Select(k => (k, true)).Concat(d.Arquivos.Keys.Select(k => (k, false))).OrderBy(x => x.k, StringComparer.Ordinal);
        foreach (var (k, p) in nomes) yield return (Encoding.ASCII.GetBytes(k), p);
    }

    private static int TamanhoDaPasta(Pasta d)
    {
        int setores = 1, usado = 0;
        foreach (var (id, _) in Entradas(d))
        {
            int len = 33 + id.Length + (id.Length % 2 == 0 ? 1 : 0);
            if (usado + len > Setor)
            {
                setores++;
                usado = 0;
            }
            usado += len;
        }
        return setores * Setor;
    }

    private static byte[] Diretorio(Pasta d, Dictionary<(Pasta, string), int> lbaArquivo, DateTime t)
    {
        var b = new byte[d.Tamanho];
        int o = 0;
        foreach (var (id, pasta) in Entradas(d))
        {
            byte[] r;
            if (id.Length == 1 && id[0] == 0) r = Registro(d.Lba, d.Tamanho, true, id, t);
            else if (id.Length == 1 && id[0] == 1) r = Registro((d.Pai ?? d).Lba, (d.Pai ?? d).Tamanho, true, id, t);
            else
            {
                string n = Encoding.ASCII.GetString(id);
                r = pasta ? Registro(d.Pastas[n].Lba, d.Pastas[n].Tamanho, true, id, t) : Registro(lbaArquivo[(d, n)], d.Arquivos[n].Length, false, id, t);
            }
            if (o % Setor + r.Length > Setor) o = (o / Setor + 1) * Setor; // um registro não atravessa setores
            r.CopyTo(b, o);
            o += r.Length;
        }
        return b;
    }

    private static byte[] TabelaDeCaminhos(List<Pasta> ordem, bool bigEndian, out int tamanho)
    {
        var ms = new MemoryStream();
        foreach (Pasta d in ordem)
        {
            byte[] id = d.Pai == null ? [0] : Encoding.ASCII.GetBytes(d.Nome);
            var r = new byte[8 + id.Length + (id.Length % 2)];
            r[0] = (byte)id.Length;
            if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(2), (uint)d.Lba);
            else BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(2), (uint)d.Lba);
            int pai = d.Pai?.Numero ?? 1;
            if (bigEndian) BinaryPrimitives.WriteUInt16BigEndian(r.AsSpan(6), (ushort)pai);
            else BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(6), (ushort)pai);
            id.CopyTo(r, 8);
            ms.Write(r);
        }
        tamanho = (int)ms.Length;
        return ms.ToArray();
    }

    private static byte[] Pvd(string volume, int total, int tamTabela, int lbaL, int lbaM, Pasta raiz, DateTime t)
    {
        var p = new byte[Setor];
        p[0] = 1;
        "CD001"u8.CopyTo(p.AsSpan(1));
        p[6] = 1;
        Texto(p.AsSpan(8, 32), "PLAYSTATION");
        Texto(p.AsSpan(40, 32), volume.ToUpperInvariant());
        Ambos32(p.AsSpan(80), total);
        Ambos16(p.AsSpan(120), 1);
        Ambos16(p.AsSpan(124), 1);
        Ambos16(p.AsSpan(128), Setor);
        Ambos32(p.AsSpan(132), tamTabela);
        BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(140), (uint)lbaL);
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(148), (uint)lbaM);
        Registro(raiz.Lba, raiz.Tamanho, true, [0], t).CopyTo(p, 156);
        Texto(p.AsSpan(190, 128), "");
        Texto(p.AsSpan(318, 128), "");
        Texto(p.AsSpan(446, 128), "");
        Texto(p.AsSpan(574, 128), "VEKTOR ENGINE - PS2");
        Texto(p.AsSpan(702, 37 * 3), "");
        string data = t.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "00";
        Encoding.ASCII.GetBytes(data).CopyTo(p, 813);
        Encoding.ASCII.GetBytes(data).CopyTo(p, 830);
        Encoding.ASCII.GetBytes("0000000000000000").CopyTo(p, 847);
        Encoding.ASCII.GetBytes("0000000000000000").CopyTo(p, 864);
        p[881] = 1;
        return p;
    }

    /// <summary>
    /// O disco do projeto: o ELF compilado, o arquivo de teste do DISCOTEST em ASSETS e tudo da pasta <c>disco/</c> do
    /// projeto (os nomes no padrão ISO9660 nível 1), em <c>build/jogo.iso</c>. É o disco de TESTE (o dos gates e do
    /// emulador): o ELF como JOGO.ELF e o arquivo do DISCOTEST dentro. A ISO que vai ao console é a de entrega (regra 27),
    /// pela sobrecarga com <c>entrega: true</c> (o <see cref="Ps2Entrega"/>). Corrigido em 21/11: o padrão tinha virado
    /// entrega sem commit e tirava dos discos de teste o JOGO.ELF, o TESTE.BIN e os autotestes (o gate ps2 reprovava).
    /// </summary>
    public static Ps2Disco Gerar(string projectDir, string elf) => Gerar(projectDir, elf, false, null);

    /// <summary>
    /// <paramref name="entrega"/>: a ISO para o console (o build ENTREGA=sim): o ELF de boot com o ID do jogo
    /// (<paramref name="id"/>, ou o <see cref="IdDoJogo"/> do projeto) e sem o arquivo de teste do DISCOTEST; em
    /// <paramref name="iso"/> (por padrão build/jogo.iso). Sem a entrega, o ELF de boot é o JOGO.ELF.
    /// </summary>
    public static Ps2Disco Gerar(string projectDir, string elf, bool entrega, string? iso, string? id = null)
    {
        // MJ3 (24/11/2026): a ISO do console não sai com sala, textura ou som acima do orçamento (o build cortaria em
        // silêncio); a de teste (os gates, o emulador) só avisa pelo build, como antes
        if (entrega && Ps2Orcamento.Recusas(projectDir) is { Count: > 0 } recusas)
            throw new ArgumentException("a ISO de entrega foi recusada: o jogo passa do orçamento do PS2. " + string.Join("; ", recusas));
        var avisos = new List<string>();
        Dictionary<string, byte[]> arquivos = ArquivosDoJogo(projectDir);
        if (entrega) arquivos.Remove("ASSETS/" + ArquivoTeste);
        iso ??= Path.Combine(projectDir, "build", "jogo.iso");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(iso))!);
        string volume = new((Ps2Projeto.Info(projectDir)?.Nome ?? "").ToUpperInvariant().Where(c => Validos.Contains(c)).Take(16).ToArray());
        Ps2ProjetoInfo? info = Ps2Projeto.Info(projectDir);
        var mapa = new List<Ps2LbaArquivo>();
        int setores = Gravar(iso, File.ReadAllBytes(elf), arquivos, volume.Length > 0 ? volume : "PS2GAME", info?.Versao ?? "1.00", info?.Regiao ?? "NTSC",
                             entrega ? id ?? IdDoJogo(projectDir) : NomeElf, info?.OrdemDisco, mapa);
        if ((long)setores * Setor > 700L * 1024 * 1024) avisos.Add($"A ISO tem {setores * (long)Setor / 1024 / 1024} MB: passa de um CD de 700 MB, grave em DVD.");
        // FR5: onde cada arquivo ficou no disco (build/jogo_lba.txt), para conferir a ordem do ordemDisco
        foreach (string p in info?.OrdemDisco ?? [])
            if (!mapa.Any(m => PosicaoNaOrdem(m.Caminho, [p]) >= 0)) avisos.Add($"o ordemDisco cita '{p}', que não está no disco.");
        GravarMapaLba(Path.Combine(projectDir, "build", "jogo_lba.txt"), mapa, setores);
        return new Ps2Disco(iso, setores, arquivos.Count + 2, avisos);
    }

    /// <summary>
    /// FR5 (21/11/2026): o <c>build/jogo_lba.txt</c>: uma linha por arquivo, na ordem do disco, com o primeiro setor (LBA),
    /// os setores, os bytes e o caminho; no fim, o total e o tamanho da ISO.
    /// </summary>
    public static void GravarMapaLba(string arquivo, IReadOnlyList<Ps2LbaArquivo> mapa, int setores)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(arquivo))!);
        var sb = new StringBuilder();
        sb.Append("# o mapa da ISO (FR5): LBA (o primeiro setor de 2048 bytes), setores, bytes, caminho; na ordem do disco\n");
        foreach (Ps2LbaArquivo m in mapa)
            sb.Append(CultureInfo.InvariantCulture, $"{m.Lba,8} {m.Setores,8} {m.Bytes,11} {m.Caminho}\n");
        sb.Append(CultureInfo.InvariantCulture, $"# {mapa.Count} arquivos; a ISO tem {setores} setores ({(long)setores * Setor} bytes)\n");
        File.WriteAllText(arquivo, sb.ToString());
    }

    /// <summary>
    /// Os arquivos do jogo fora o ELF e o SYSTEM.CNF, com o caminho do disco (maiúsculas, "/"): o de teste do DISCOTEST, o
    /// pacote, a intro, os avisos e a pasta <c>disco/</c>. A ISO e a pasta da aba Apps do OPL (<see cref="Ps2Opl"/>, item 55
    /// E6) levam os mesmos.
    /// </summary>
    public static Dictionary<string, byte[]> ArquivosDoJogo(string projectDir)
    {
        var arquivos = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var teste = new byte[TamanhoTeste];
        for (int i = 0; i < teste.Length; i++) teste[i] = ByteTeste(i);
        arquivos["ASSETS/" + ArquivoTeste] = teste;
        // os assets do jogo (o pacote que o Compilar(disco: true) grava)
        string pacote = Path.Combine(projectDir, "build", Ps2Projeto.ArquivoPacote);
        if (File.Exists(pacote)) arquivos["ASSETS/" + Ps2Projeto.ArquivoPacote] = File.ReadAllBytes(pacote);
        // a intro do projeto (o jogo lê VIDEO/INTRO.OGV ou VIDEO/INTRO.M2V do disco, e o som do MPEG em VIDEO/INTRO.OGG)
        foreach (Ps2Projeto.Ps2FormatoVideo fv in Enum.GetValues<Ps2Projeto.Ps2FormatoVideo>())
        {
            string intro = Path.Combine(projectDir, "build", Ps2Projeto.ArquivoIntro(fv));
            if (File.Exists(intro)) arquivos["VIDEO/" + Ps2Projeto.ArquivoIntro(fv)] = File.ReadAllBytes(intro);
        }
        string somIntro = Path.Combine(projectDir, "build", Ps2Projeto.ArquivoSomIntro);
        if (File.Exists(somIntro)) arquivos["VIDEO/" + Ps2Projeto.ArquivoSomIntro] = File.ReadAllBytes(somIntro);
        // os vídeos de assets/videos/ (o ps2.video do script), convertidos como a intro, em VIDEO/; um vídeo com problema
        // fica de fora e o disco sai assim mesmo (o motivo vai para o registro de erros)
        var videosComProblema = new List<string>();
        Dictionary<string, byte[]> videos = Ps2Videos.ParaODisco(projectDir, videosComProblema);
        foreach (KeyValuePair<string, byte[]> v in videos) arquivos[v.Key] = v.Value;
        foreach (string motivo in videosComProblema) Console.Error.WriteLine("⚠ vídeo: " + motivo);
        // os avisos de terceiros na raiz (item 37); um disco/AVISOS.TXT do projeto vale mais
        arquivos[Ps2Avisos.Arquivo] = Encoding.UTF8.GetBytes(Ps2Avisos.Texto(projectDir));
        // os arquivos de dados (item 55, o ps2.dados): o build do disco lê de DADOS/
        foreach (var (nome, arq) in Ps2Projeto.ArquivosDados(projectDir))
            arquivos[Ps2Projeto.PastaDadosDisco + "/" + nome] = File.ReadAllBytes(arq);
        string disco = Path.Combine(projectDir, "disco");
        if (Directory.Exists(disco))
        {
            foreach (string f in Directory.EnumerateFiles(disco, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string rel = Path.GetRelativePath(disco, f).Replace('\\', '/');
                arquivos[rel.ToUpperInvariant()] = File.ReadAllBytes(f);
            }
        }
        return arquivos;
    }
}
