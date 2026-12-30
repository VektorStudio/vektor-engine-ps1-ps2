using System.Buffers.Binary;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um arquivo ou uma pasta dentro do cartão de memória do PS2.</summary>
public sealed record Ps2CartaoEntrada(string Nome, bool Pasta, int Tamanho, ushort Modo, DateTime Modificado);

/// <summary>
/// Leitor e gravador próprio de imagens de cartão de memória do PS2 (os <c>.ps2</c> do PCSX2, 8 MB), reescrito em C# a
/// partir do mymc (Ross Ridge, domínio público). Faz o que o jogo e o Studio precisam: formatar, listar, ler, gravar e
/// apagar arquivos e pastas, e importar/exportar saves no formato <c>.psu</c> (EMS).
/// <para>O formato: páginas de 512 bytes, cada uma seguida de 16 bytes de sobra com o código de correção (ECC, 3 bytes
/// por pedaço de 128); a imagem sem ECC (8 MB exatos) também é aceita. Dois blocos de página formam um cluster de
/// 1 KB. A página 0 é o superbloco ("Sony PS2 Memory Card Format "); a FAT tem dois níveis (a lista de clusters
/// indiretos no superbloco aponta para os clusters da FAT); a pasta raiz começa no cluster alocável 0. Cada entrada de
/// pasta tem 512 bytes (modo, tamanho, datas no fuso do Japão, primeiro cluster, nome de até 32 letras).</para>
/// </summary>
public sealed class Ps2Cartao
{
    public const string Assinatura = "Sony PS2 Memory Card Format ";
    public const int TamanhoComEcc = 16384 * 528, TamanhoSemEcc = 16384 * 512;

    // os bits do modo de uma entrada
    public const ushort DfLer = 0x0001, DfGravar = 0x0002, DfExecutar = 0x0004, DfProtegido = 0x0008, DfArquivo = 0x0010,
        DfPasta = 0x0020, Df0400 = 0x0400, DfOculto = 0x2000, DfExiste = 0x8000;
    /// <summary>O modo que o PS2 grava nas pastas de save e nos arquivos delas.</summary>
    public const ushort ModoPasta = 0x8427, ModoArquivo = 0x8497;

    private const uint FatAlocado = 0x80000000, FatFim = 0xFFFFFFFF, FatLivreFim = 0x7FFFFFFF;
    private const int Entrada = 512;

    private readonly byte[] _img;
    private readonly bool _ecc;
    private int _pagina, _sobra, _bruta, _paginasPorCluster, _paginasPorBloco, _cluster, _porCluster;
    private int _clustersNoCartao, _inicioAlocavel, _fimAlocavel, _bom1, _bom2, _limite;
    private uint[] _indiretos = new uint[32];
    private uint[] _ruins = new uint[32];

    /// <summary>A pasta dos saves dos jogos feitos com a engine (<c>CARTAO_PASTA</c> do <c>cartao.h</c>).</summary>
    public const string PastaDaEngine = "/PS2ENGINE";

    /// <summary>Monta um save no formato do <c>cartao.c</c> da engine: "PS2S", versão 1, tamanho e soma FNV-1a dos dados.</summary>
    public static byte[] SaveDaEngine(ReadOnlySpan<byte> dados)
    {
        var r = new byte[16 + dados.Length];
        Encoding.ASCII.GetBytes("PS2S").CopyTo(r, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(8), (uint)dados.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(12), Ps2Projeto.Fnv1a(dados));
        dados.CopyTo(r.AsSpan(16));
        return r;
    }

    /// <summary>Os dados de um save da engine, conferindo o cabeçalho e a soma (como o <c>Cartao_Carregar</c>). Aceita a
    /// versão 1 (16 bytes de cabeçalho) e a 2 do P32 (32 bytes, com a sequência e o complemento dela).</summary>
    public static byte[] DadosDoSave(byte[] save)
    {
        if (save.Length < 16 || Encoding.ASCII.GetString(save, 0, 4) != "PS2S")
            throw new InvalidDataException("Não é um save da engine (falta o cabeçalho \"PS2S\").");
        uint versao = BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(4));
        int ofs = versao switch
        {
            1 => 16,
            2 => 32,
            _ => throw new InvalidDataException($"O save da engine tem a versão {versao} (esta lê a 1 e a 2)."),
        };
        if (save.Length < ofs) throw new InvalidDataException("O cabeçalho do save está cortado.");
        if (versao == 2 && SequenciaDoSave(save) is null) throw new InvalidDataException("A sequência do save não confere (corrompido).");
        uint n = BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(8));
        if (ofs + n != save.Length) throw new InvalidDataException($"O save diz ter {n} bytes, mas tem {save.Length - ofs}.");
        var d = save.AsSpan(ofs).ToArray();
        if (Ps2Projeto.Fnv1a(d) != BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(12))) throw new InvalidDataException("A soma do save não confere (corrompido).");
        return d;
    }

    /// <summary>P32: a sequência de um save da versão 2 (null se a sequência e o complemento não conferem; 0 na versão 1).</summary>
    public static uint? SequenciaDoSave(ReadOnlySpan<byte> save)
    {
        if (save.Length < 16) return null;
        if (BinaryPrimitives.ReadUInt32LittleEndian(save[4..]) == 1) return 0;
        if (save.Length < 32) return null;
        uint seq = BinaryPrimitives.ReadUInt32LittleEndian(save[16..]), nao = BinaryPrimitives.ReadUInt32LittleEndian(save[20..]);
        return nao == ~seq && seq != 0 && seq <= 0x7FFFFFFFu ? seq : null;
    }

    /// <summary>P32: o nome da cópia B de um save da engine (o nome com um "B", ou a última letra trocada no nome de 31
    /// letras), igual ao <c>NomeB</c> do <c>cartao.c</c>.</summary>
    public static string NomeCopiaB(string nome)
    {
        ArgumentException.ThrowIfNullOrEmpty(nome);
        if (nome.Length < 31) return nome + "B";
        return nome[..^1] + (nome[^1] == 'B' ? "C" : "B");
    }

    public byte[] Imagem => _img;
    public int Clusters => _limite;

    private Ps2Cartao(byte[] img, bool ecc)
    {
        _img = img;
        _ecc = ecc;
    }

    // ------------------------------------------------------------------ abrir, formatar, gravar

    public static Ps2Cartao Abrir(string arquivo) => Abrir(File.ReadAllBytes(arquivo));

    public static Ps2Cartao Abrir(byte[] img)
    {
        bool ecc = img.Length switch
        {
            TamanhoComEcc => true,
            TamanhoSemEcc => false,
            _ => throw new InvalidDataException($"Imagem de cartão com {img.Length} bytes: o cartão de 8 MB do PS2 tem {TamanhoComEcc} (com ECC, o do PCSX2) ou {TamanhoSemEcc} (sem ECC)."),
        };
        if (Encoding.ASCII.GetString(img, 0, Assinatura.Length) != Assinatura)
            throw new InvalidDataException("O cartão não está formatado (não tem o superbloco \"Sony PS2 Memory Card Format\"). Formate com ps1cli ps2 cartao <imagem> formatar.");
        var c = new Ps2Cartao(img, ecc);
        c.LerSuperbloco();
        var raiz = c.LerEntrada(0, 0);
        var ponto2 = c.LerEntrada(0, 1);
        if (raiz.Nome != "." || ponto2.Nome != ".." || (raiz.Modo & DfPasta) == 0)
            throw new InvalidDataException("A pasta raiz do cartão está danificada (faltam as entradas \".\" e \"..\").");
        return c;
    }

    /// <summary>Formata um cartão novo de 8 MB (com ECC, como o PCSX2 grava), igual ao mymc: superbloco, FAT de dois níveis e a raiz.</summary>
    public static Ps2Cartao Formatar(bool comEcc = true, DateTime? agora = null)
    {
        var c = new Ps2Cartao(new byte[comEcc ? TamanhoComEcc : TamanhoSemEcc], comEcc);
        c._pagina = 512; c._paginasPorCluster = 2; c._paginasPorBloco = 16;
        int paginas = 16384, blocos = paginas / c._paginasPorBloco;
        c._clustersNoCartao = paginas / c._paginasPorCluster;
        c._bom1 = blocos - 1; c._bom2 = blocos - 2;
        c.Derivar();
        int epc = c._porCluster;
        int primeiroIndireto = (0x2000 + c._cluster - 1) / c._cluster;
        int alocaveis = c._clustersNoCartao - (primeiroIndireto + 2);
        int clustersFat = (alocaveis + epc - 1) / epc;
        int indiretos = Math.Min((clustersFat + epc - 1) / epc, 32);
        clustersFat = Math.Min(clustersFat, indiretos * epc);
        alocaveis = clustersFat * epc;
        c._inicioAlocavel = primeiroIndireto + indiretos + clustersFat;
        int fim = c._bom2 * (c._paginasPorBloco / c._paginasPorCluster) - c._inicioAlocavel;
        for (int i = 0; i < indiretos; i++) c._indiretos[i] = (uint)(primeiroIndireto + i);
        Array.Fill(c._ruins, 0xFFFFFFFF);
        c.Derivar();

        // todas as páginas zeradas (com o ECC dos zeros)
        var zero = new byte[c._pagina];
        for (int p = 0; p < paginas; p++) c.GravarPagina(p, zero);

        // a FAT indireta aponta para os clusters da FAT
        int primeiroFat = primeiroIndireto + indiretos;
        for (int i = 0; i < indiretos; i++)
        {
            var buf = new byte[c._cluster];
            for (int k = 0; k < epc; k++)
            {
                int n = i * epc + k;
                BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(k * 4), n < clustersFat ? (uint)(primeiroFat + n) : 0xFFFFFFFF);
            }
            c.GravarCluster((int)c._indiretos[i], buf);
        }
        c._fimAlocavel = alocaveis; // para poder marcar a FAT inteira
        for (int i = alocaveis - 1; i >= fim; i--) c.Fat(i, FatFim);
        for (int i = fim - 1; i > 0; i--) c.Fat(i, FatLivreFim);
        c.Fat(0, FatFim);
        c._fimAlocavel = fim;

        // a raiz: "." e ".."
        var t = agora ?? DateTime.UtcNow;
        var raiz = new byte[c._cluster];
        new Ps2CartaoEntradaBruta((ushort)(DfLer | DfGravar | DfExecutar | DfPasta | Df0400 | DfExiste), 2, t, 0, 0, t, 0, ".").Escrever(raiz, 0);
        new Ps2CartaoEntradaBruta((ushort)(DfGravar | DfExecutar | DfPasta | Df0400 | DfOculto | DfExiste), 0, t, 0, 0, t, 0, "..").Escrever(raiz, Entrada);
        c.GravarClusterAlocavel(0, raiz);
        c.GravarSuperbloco();
        return c;
    }

    public void Salvar(string arquivo)
    {
        string? d = Path.GetDirectoryName(Path.GetFullPath(arquivo));
        if (d != null) Directory.CreateDirectory(d);
        File.WriteAllBytes(arquivo, _img);
    }

    private void Derivar()
    {
        _sobra = _ecc ? (_pagina + 127) / 128 * 4 : 0;
        _bruta = _pagina + _sobra;
        _cluster = _pagina * _paginasPorCluster;
        _porCluster = _cluster / 4;
        _limite = Math.Min(_bom1, _bom2) * _paginasPorBloco / _paginasPorCluster - _inicioAlocavel;
    }

    private void LerSuperbloco()
    {
        // o superbloco fica na página 0, sem passar pelo ECC (para descobrir o tamanho da página)
        var s = _img.AsSpan(0, 0x154);
        _pagina = BinaryPrimitives.ReadUInt16LittleEndian(s[40..]);
        _paginasPorCluster = BinaryPrimitives.ReadUInt16LittleEndian(s[42..]);
        _paginasPorBloco = BinaryPrimitives.ReadUInt16LittleEndian(s[44..]);
        _clustersNoCartao = (int)BinaryPrimitives.ReadUInt32LittleEndian(s[48..]);
        _inicioAlocavel = (int)BinaryPrimitives.ReadUInt32LittleEndian(s[52..]);
        _fimAlocavel = (int)BinaryPrimitives.ReadUInt32LittleEndian(s[56..]);
        _bom1 = (int)BinaryPrimitives.ReadUInt32LittleEndian(s[64..]);
        _bom2 = (int)BinaryPrimitives.ReadUInt32LittleEndian(s[68..]);
        for (int i = 0; i < 32; i++)
        {
            _indiretos[i] = BinaryPrimitives.ReadUInt32LittleEndian(s[(80 + i * 4)..]);
            _ruins[i] = BinaryPrimitives.ReadUInt32LittleEndian(s[(208 + i * 4)..]);
        }
        if (_pagina != 512 || _paginasPorCluster != 2 || _paginasPorBloco < 1)
            throw new InvalidDataException($"Cartão com página de {_pagina} bytes e {_paginasPorCluster} página(s) por cluster: só o cartão padrão (512 e 2) é lido.");
        Derivar();
        if (_inicioAlocavel <= 0 || _fimAlocavel <= 0 || _limite <= 0 || (long)(_inicioAlocavel + _limite) * _cluster > (long)_img.Length / _bruta * _pagina)
            throw new InvalidDataException("O superbloco do cartão tem valores fora do tamanho da imagem.");
        LerPagina(0); // confere o ECC do superbloco
    }

    private void GravarSuperbloco()
    {
        var s = new byte[_pagina];
        Encoding.ASCII.GetBytes(Assinatura).CopyTo(s, 0);
        Encoding.ASCII.GetBytes("1.2.0.0").CopyTo(s, 28);
        BinaryPrimitives.WriteUInt16LittleEndian(s.AsSpan(40), (ushort)_pagina);
        BinaryPrimitives.WriteUInt16LittleEndian(s.AsSpan(42), (ushort)_paginasPorCluster);
        BinaryPrimitives.WriteUInt16LittleEndian(s.AsSpan(44), (ushort)_paginasPorBloco);
        BinaryPrimitives.WriteUInt16LittleEndian(s.AsSpan(46), 0xFF00);
        BinaryPrimitives.WriteUInt32LittleEndian(s.AsSpan(48), (uint)_clustersNoCartao);
        BinaryPrimitives.WriteUInt32LittleEndian(s.AsSpan(52), (uint)_inicioAlocavel);
        BinaryPrimitives.WriteUInt32LittleEndian(s.AsSpan(56), (uint)_fimAlocavel);
        BinaryPrimitives.WriteUInt32LittleEndian(s.AsSpan(60), 0); // a raiz começa no cluster alocável 0
        BinaryPrimitives.WriteUInt32LittleEndian(s.AsSpan(64), (uint)_bom1);
        BinaryPrimitives.WriteUInt32LittleEndian(s.AsSpan(68), (uint)_bom2);
        for (int i = 0; i < 32; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(s.AsSpan(80 + i * 4), _indiretos[i]);
            BinaryPrimitives.WriteUInt32LittleEndian(s.AsSpan(208 + i * 4), _ruins[i]);
        }
        s[336] = 2;    // tipo: cartão de PS2
        s[337] = 0x2B; // as marcas do cartão
        GravarPagina(0, s);
        // o bloco de reserva (usado pelo PS2 para gravar com segurança) fica apagado: tudo 0xFF
        int ini = _bom2 * _paginasPorBloco * _bruta;
        _img.AsSpan(ini, _paginasPorBloco * _bruta).Fill(0xFF);
    }

    // ------------------------------------------------------------------ páginas, clusters e FAT

    private byte[] LerPagina(int n)
    {
        int ini = n * _bruta;
        if (ini + _bruta > _img.Length) throw new InvalidDataException($"Página {n} além do fim da imagem.");
        var p = _img.AsSpan(ini, _pagina).ToArray();
        if (!_ecc) return p;
        for (int k = 0; k < _pagina / 128; k++)
        {
            var dado = p.AsSpan(k * 128, 128);
            var ecc = _img.AsSpan(ini + _pagina + k * 3, 3);
            if (Ps2CartaoEcc.Conferir(dado, ecc) == Ps2CartaoEcc.Resultado.Falhou)
                throw new InvalidDataException($"Erro de ECC que não dá para corrigir na página {n} do cartão (imagem danificada).");
        }
        return p;
    }

    private void GravarPagina(int n, ReadOnlySpan<byte> dados)
    {
        int ini = n * _bruta;
        dados[.._pagina].CopyTo(_img.AsSpan(ini));
        if (!_ecc) return;
        var sobra = _img.AsSpan(ini + _pagina, _sobra);
        sobra.Clear();
        for (int k = 0; k < _pagina / 128; k++)
            Ps2CartaoEcc.Calcular(dados.Slice(k * 128, 128), sobra.Slice(k * 3, 3));
    }

    private byte[] LerCluster(int n)
    {
        var b = new byte[_cluster];
        for (int i = 0; i < _paginasPorCluster; i++) LerPagina(n * _paginasPorCluster + i).CopyTo(b, i * _pagina);
        return b;
    }

    private void GravarCluster(int n, ReadOnlySpan<byte> b)
    {
        for (int i = 0; i < _paginasPorCluster; i++) GravarPagina(n * _paginasPorCluster + i, b.Slice(i * _pagina, _pagina));
    }

    private byte[] LerClusterAlocavel(int n) => LerCluster(n + _inicioAlocavel);
    private void GravarClusterAlocavel(int n, ReadOnlySpan<byte> b) => GravarCluster(n + _inicioAlocavel, b);

    private (int cluster, int pos) PosFat(int n)
    {
        if (n < 0 || n >= _fimAlocavel) throw new InvalidDataException($"Índice da FAT fora do cartão ({n}).");
        int fatCluster = n / _porCluster;
        uint indireto = _indiretos[fatCluster / _porCluster];
        var ind = LerCluster((int)indireto);
        int cl = (int)BinaryPrimitives.ReadUInt32LittleEndian(ind.AsSpan(fatCluster % _porCluster * 4));
        return (cl, n % _porCluster * 4);
    }

    private uint Fat(int n)
    {
        var (cl, pos) = PosFat(n);
        return BinaryPrimitives.ReadUInt32LittleEndian(LerCluster(cl).AsSpan(pos));
    }

    private void Fat(int n, uint valor)
    {
        var (cl, pos) = PosFat(n);
        var b = LerCluster(cl);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(pos), valor);
        GravarCluster(cl, b);
    }

    private List<int> Cadeia(uint primeiro)
    {
        var r = new List<int>();
        uint c = primeiro;
        while (c != FatFim)
        {
            if (c >= (uint)_limite || r.Count > _limite) throw new InvalidDataException("Cadeia de clusters quebrada no cartão (FAT danificada).");
            r.Add((int)c);
            uint prox = Fat((int)c);
            if (prox == FatFim || (prox & FatAlocado) == 0) break;
            c = prox & ~FatAlocado;
        }
        return r;
    }

    private int Alocar()
    {
        for (int i = 0; i < _limite; i++)
            if ((Fat(i) & FatAlocado) == 0)
            {
                Fat(i, FatFim);
                return i;
            }
        throw new IOException("O cartão de memória está cheio.");
    }

    private void Liberar(uint primeiro)
    {
        foreach (int c in Cadeia(primeiro))
            Fat(c, Fat(c) & ~FatAlocado);
    }

    /// <summary>Espaço livre em bytes (clusters livres x 1 KB).</summary>
    public int Livre
    {
        get
        {
            int n = 0;
            for (int i = 0; i < _limite; i++) if ((Fat(i) & FatAlocado) == 0) n++;
            return n * _cluster;
        }
    }

    // ------------------------------------------------------------------ pastas

    private Ps2CartaoEntradaBruta LerEntrada(uint primeiroCluster, int indice)
    {
        var cadeia = Cadeia(primeiroCluster);
        int porCluster = _cluster / Entrada;
        if (indice / porCluster >= cadeia.Count) throw new InvalidDataException($"Entrada {indice} além do fim da pasta.");
        var b = LerClusterAlocavel(cadeia[indice / porCluster]);
        return Ps2CartaoEntradaBruta.Ler(b, indice % porCluster * Entrada);
    }

    private void GravarEntrada(uint primeiroCluster, int indice, Ps2CartaoEntradaBruta e)
    {
        var cadeia = Cadeia(primeiroCluster);
        int porCluster = _cluster / Entrada;
        while (indice / porCluster >= cadeia.Count)
        {
            int novo = Alocar();
            GravarClusterAlocavel(novo, new byte[_cluster]);
            Fat(cadeia[^1], (uint)novo | FatAlocado);
            cadeia.Add(novo);
        }
        int cl = cadeia[indice / porCluster];
        var b = LerClusterAlocavel(cl);
        e.Escrever(b, indice % porCluster * Entrada);
        GravarClusterAlocavel(cl, b);
    }

    /// <summary>Uma pasta aberta: onde começam as entradas e onde fica a entrada que guarda quantas são.</summary>
    private sealed record Pasta(uint Primeiro, int Quantas, uint DonoCluster, int DonoIndice);

    private Pasta Raiz()
    {
        var e = LerEntrada(0, 0);
        return new Pasta(0, (int)e.Tamanho, 0, 0);
    }

    private IEnumerable<(int indice, Ps2CartaoEntradaBruta e)> Entradas(Pasta p)
    {
        for (int i = 0; i < p.Quantas; i++)
        {
            var e = LerEntrada(p.Primeiro, i);
            if ((e.Modo & DfExiste) != 0) yield return (i, e);
        }
    }

    private static string[] Partes(string caminho)
    {
        var partes = caminho.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var p in partes)
            if (p.Length > 31 || p is "." or "..")
                throw new ArgumentException($"Nome inválido no cartão: \"{p}\" (até 31 letras, sem \".\" e \"..\").");
        return partes;
    }

    private Pasta AbrirPasta(string caminho)
    {
        var p = Raiz();
        foreach (var nome in Partes(caminho))
        {
            var achou = Entradas(p).FirstOrDefault(x => x.e.Nome == nome);
            if (achou.e == null) throw new FileNotFoundException($"Pasta não encontrada no cartão: {caminho}");
            if ((achou.e.Modo & DfPasta) == 0) throw new IOException($"Não é pasta: {nome}");
            p = new Pasta(achou.e.Cluster, (int)achou.e.Tamanho, p.Primeiro, achou.indice);
        }
        return p;
    }

    private (Pasta pai, string nome) Separar(string caminho)
    {
        var partes = Partes(caminho);
        if (partes.Length == 0) throw new ArgumentException("Caminho vazio.");
        return (AbrirPasta(string.Join('/', partes[..^1])), partes[^1]);
    }

    private void MudarQuantas(Pasta p, int quantas)
    {
        var dono = LerEntrada(p.DonoCluster, p.DonoIndice);
        dono.Tamanho = (uint)quantas;
        GravarEntrada(p.DonoCluster, p.DonoIndice, dono);
    }

    /// <summary>Cria uma entrada nova (ou reaproveita uma apagada) e devolve o índice.</summary>
    private int NovaEntrada(Pasta p, Ps2CartaoEntradaBruta e)
    {
        int livre = -1;
        for (int i = 2; i < p.Quantas; i++)
            if ((LerEntrada(p.Primeiro, i).Modo & DfExiste) == 0) { livre = i; break; }
        if (livre < 0)
        {
            livre = p.Quantas;
            GravarEntrada(p.Primeiro, livre, e);
            MudarQuantas(p, p.Quantas + 1);
        }
        else GravarEntrada(p.Primeiro, livre, e);
        return livre;
    }

    public List<Ps2CartaoEntrada> Listar(string pasta = "/")
    {
        var p = AbrirPasta(pasta);
        return Entradas(p).Where(x => x.e.Nome is not "." and not "..")
            .Select(x => new Ps2CartaoEntrada(x.e.Nome, (x.e.Modo & DfPasta) != 0, (int)x.e.Tamanho, x.e.Modo, x.e.Modificado)).ToList();
    }

    public bool Existe(string caminho)
    {
        try
        {
            var (pai, nome) = Separar(caminho);
            return Entradas(pai).Any(x => x.e.Nome == nome);
        }
        catch (FileNotFoundException) { return false; }
    }

    public void CriarPasta(string caminho, ushort modo = ModoPasta, DateTime? quando = null)
    {
        var (pai, nome) = Separar(caminho);
        if (Entradas(pai).Any(x => x.e.Nome == nome)) throw new IOException($"Já existe no cartão: {caminho}");
        var t = quando ?? DateTime.UtcNow;
        int cl = Alocar();
        var e = new Ps2CartaoEntradaBruta((ushort)((modo | DfPasta | DfExiste) & ~DfArquivo), 2, t, (uint)cl, 0, t, 0, nome);
        int idx = NovaEntrada(pai, e);
        // o "." da pasta nova aponta para a entrada dela na pasta de cima; o ".." fica zerado (como o PS2 grava)
        var b = new byte[_cluster];
        new Ps2CartaoEntradaBruta((ushort)(DfLer | DfGravar | DfExecutar | Df0400 | DfPasta | DfExiste), 0, t, pai.Primeiro, (uint)idx, t, 0, ".").Escrever(b, 0);
        new Ps2CartaoEntradaBruta((ushort)(DfLer | DfGravar | DfExecutar | Df0400 | DfPasta | DfExiste), 0, t, 0, 0, t, 0, "..").Escrever(b, Entrada);
        GravarClusterAlocavel(cl, b);
    }

    public byte[] Ler(string caminho)
    {
        var (pai, nome) = Separar(caminho);
        var achou = Entradas(pai).FirstOrDefault(x => x.e.Nome == nome);
        if (achou.e == null) throw new FileNotFoundException($"Arquivo não encontrado no cartão: {caminho}");
        if ((achou.e.Modo & DfArquivo) == 0) throw new IOException($"Não é arquivo: {caminho}");
        var r = new byte[achou.e.Tamanho];
        int pos = 0;
        foreach (int c in Cadeia(achou.e.Cluster))
        {
            if (pos >= r.Length) break;
            var b = LerClusterAlocavel(c);
            int n = Math.Min(_cluster, r.Length - pos);
            b.AsSpan(0, n).CopyTo(r.AsSpan(pos));
            pos += n;
        }
        if (pos < r.Length) throw new InvalidDataException($"O arquivo {caminho} tem menos clusters que o tamanho dele (cartão danificado).");
        return r;
    }

    /// <summary>Grava (cria ou substitui) um arquivo.</summary>
    public void Gravar(string caminho, ReadOnlySpan<byte> dados, ushort modo = ModoArquivo, DateTime? quando = null)
    {
        var (pai, nome) = Separar(caminho);
        var t = quando ?? DateTime.UtcNow;
        var antigo = Entradas(pai).FirstOrDefault(x => x.e.Nome == nome);
        if (antigo.e != null && (antigo.e.Modo & DfPasta) != 0) throw new IOException($"Já existe uma pasta com esse nome: {caminho}");
        int precisa = (dados.Length + _cluster - 1) / _cluster;
        int livres = Livre / _cluster + (antigo.e == null || antigo.e.Cluster == FatFim ? 0 : Cadeia(antigo.e.Cluster).Count);
        if (precisa > livres) throw new IOException($"Não cabe no cartão: {dados.Length} bytes, {livres} KB livres.");
        if (antigo.e != null && antigo.e.Cluster != FatFim) Liberar(antigo.e.Cluster);
        uint primeiro = FatFim;
        int anterior = -1;
        for (int i = 0; i < precisa; i++)
        {
            int c = Alocar();
            var b = new byte[_cluster];
            dados.Slice(i * _cluster, Math.Min(_cluster, dados.Length - i * _cluster)).CopyTo(b);
            GravarClusterAlocavel(c, b);
            if (anterior < 0) primeiro = (uint)c;
            else Fat(anterior, (uint)c | FatAlocado);
            anterior = c;
        }
        var e = new Ps2CartaoEntradaBruta((ushort)((modo | DfArquivo | DfExiste) & ~DfPasta), (uint)dados.Length,
            antigo.e?.Criado ?? t, primeiro, 0, t, 0, nome);
        if (antigo.e != null) GravarEntrada(pai.Primeiro, antigo.indice, e);
        else NovaEntrada(pai, e);
    }

    /// <summary>Apaga um arquivo ou uma pasta (com o que tiver dentro).</summary>
    public void Apagar(string caminho)
    {
        var (pai, nome) = Separar(caminho);
        var achou = Entradas(pai).FirstOrDefault(x => x.e.Nome == nome);
        if (achou.e == null) throw new FileNotFoundException($"Não encontrado no cartão: {caminho}");
        if ((achou.e.Modo & DfPasta) != 0)
            foreach (var f in Listar(caminho)) Apagar(caminho.TrimEnd('/') + "/" + f.Nome);
        if (achou.e.Cluster != FatFim) Liberar(achou.e.Cluster);
        achou.e.Modo = (ushort)(achou.e.Modo & ~DfExiste);
        GravarEntrada(pai.Primeiro, achou.indice, achou.e);
    }

    // ------------------------------------------------------------------ saves .psu (EMS)

    /// <summary>Exporta uma pasta de save (só arquivos dentro) para o formato .psu.</summary>
    public byte[] ExportarPsu(string pasta)
    {
        var (pai, nome) = Separar(pasta);
        var dir = Entradas(pai).FirstOrDefault(x => x.e.Nome == nome);
        if (dir.e == null || (dir.e.Modo & DfPasta) == 0) throw new FileNotFoundException($"Pasta de save não encontrada no cartão: {pasta}");
        var p = AbrirPasta(pasta);
        var arquivos = Entradas(p).Where(x => x.e.Nome is not "." and not "..").ToList();
        if (arquivos.Any(x => (x.e.Modo & DfPasta) != 0)) throw new IOException("A pasta de save tem uma subpasta: o .psu não guarda subpastas.");
        using var ms = new MemoryStream();
        var b = new byte[Entrada];
        void Por(Ps2CartaoEntradaBruta e) { Array.Clear(b); e.Escrever(b, 0); ms.Write(b); }
        Por(new Ps2CartaoEntradaBruta(dir.e.Modo, (uint)(arquivos.Count + 2), dir.e.Criado, 0, 0, dir.e.Modificado, dir.e.Atributo, nome));
        Por(new Ps2CartaoEntradaBruta((ushort)(DfLer | DfGravar | DfExecutar | DfPasta | Df0400 | DfExiste), 0, dir.e.Criado, 0, 0, dir.e.Criado, 0, "."));
        Por(new Ps2CartaoEntradaBruta((ushort)(DfLer | DfGravar | DfExecutar | DfPasta | Df0400 | DfExiste), 0, dir.e.Criado, 0, 0, dir.e.Criado, 0, ".."));
        foreach (var (_, e) in arquivos)
        {
            var dados = Ler(pasta.TrimEnd('/') + "/" + e.Nome);
            Por(new Ps2CartaoEntradaBruta(e.Modo, (uint)dados.Length, e.Criado, 0, 0, e.Modificado, e.Atributo, e.Nome));
            ms.Write(dados);
            ms.Write(new byte[(dados.Length + 1023) / 1024 * 1024 - dados.Length]);
        }
        return ms.ToArray();
    }

    /// <summary>Importa um save .psu para a raiz do cartão. Devolve o nome da pasta criada.</summary>
    public string ImportarPsu(byte[] psu, bool substituir = false)
    {
        if (psu.Length < 3 * Entrada) throw new InvalidDataException("Arquivo .psu curto demais.");
        var dir = Ps2CartaoEntradaBruta.Ler(psu, 0);
        var p1 = Ps2CartaoEntradaBruta.Ler(psu, Entrada);
        var p2 = Ps2CartaoEntradaBruta.Ler(psu, 2 * Entrada);
        bool EhPasta(ushort m) => (m & (DfArquivo | DfPasta | DfExiste)) == (DfPasta | DfExiste);
        if (!EhPasta(dir.Modo) || !EhPasta(p1.Modo) || !EhPasta(p2.Modo) || dir.Tamanho < 2 || dir.Nome.Length == 0)
            throw new InvalidDataException("Não é um save .psu (EMS): as três primeiras entradas têm de ser pastas.");
        int pos = 3 * Entrada;
        var arquivos = new List<(Ps2CartaoEntradaBruta e, byte[] d)>();
        for (int i = 0; i < dir.Tamanho - 2; i++)
        {
            if (pos + Entrada > psu.Length) throw new InvalidDataException("O .psu termina antes dos arquivos que ele diz ter.");
            var e = Ps2CartaoEntradaBruta.Ler(psu, pos);
            pos += Entrada;
            if ((e.Modo & (DfArquivo | DfPasta | DfExiste)) != (DfArquivo | DfExiste)) throw new InvalidDataException($"O .psu tem uma subpasta ({e.Nome}): não é suportado.");
            if (pos + e.Tamanho > psu.Length) throw new InvalidDataException($"O arquivo {e.Nome} do .psu passa do fim.");
            arquivos.Add((e, psu.AsSpan(pos, (int)e.Tamanho).ToArray()));
            pos += ((int)e.Tamanho + 1023) / 1024 * 1024;
        }
        string pasta = "/" + dir.Nome;
        if (Existe(pasta))
        {
            if (!substituir) throw new IOException($"O cartão já tem a pasta {dir.Nome}.");
            Apagar(pasta);
        }
        CriarPasta(pasta, dir.Modo, dir.Criado);
        foreach (var (e, d) in arquivos) Gravar(pasta + "/" + e.Nome, d, e.Modo, e.Modificado);
        return dir.Nome;
    }
}

/// <summary>Uma entrada de pasta do cartão como está gravada (512 bytes).</summary>
internal sealed class Ps2CartaoEntradaBruta
{
    public ushort Modo;
    public uint Tamanho;
    public DateTime Criado, Modificado;
    public uint Cluster, Indice, Atributo;
    public string Nome;

    public Ps2CartaoEntradaBruta(ushort modo, uint tamanho, DateTime criado, uint cluster, uint indice, DateTime modificado, uint atributo, string nome)
    {
        Modo = modo; Tamanho = tamanho; Criado = criado; Cluster = cluster; Indice = indice; Modificado = modificado; Atributo = atributo; Nome = nome;
    }

    public static Ps2CartaoEntradaBruta Ler(byte[] b, int o)
    {
        var s = b.AsSpan(o, 512);
        var nome = s.Slice(64, 32);
        int fim = nome.IndexOf((byte)0);
        return new Ps2CartaoEntradaBruta(
            BinaryPrimitives.ReadUInt16LittleEndian(s), BinaryPrimitives.ReadUInt32LittleEndian(s[4..]), LerData(s.Slice(8, 8)),
            BinaryPrimitives.ReadUInt32LittleEndian(s[16..]), BinaryPrimitives.ReadUInt32LittleEndian(s[20..]), LerData(s.Slice(24, 8)),
            BinaryPrimitives.ReadUInt32LittleEndian(s[32..]), Encoding.ASCII.GetString(fim < 0 ? nome : nome[..fim]));
    }

    public void Escrever(byte[] b, int o)
    {
        var s = b.AsSpan(o, 512);
        s.Clear();
        BinaryPrimitives.WriteUInt16LittleEndian(s, Modo);
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..], Tamanho);
        EscreverData(s.Slice(8, 8), Criado);
        BinaryPrimitives.WriteUInt32LittleEndian(s[16..], Cluster);
        BinaryPrimitives.WriteUInt32LittleEndian(s[20..], Indice);
        EscreverData(s.Slice(24, 8), Modificado);
        BinaryPrimitives.WriteUInt32LittleEndian(s[32..], Atributo);
        var n = Encoding.ASCII.GetBytes(Nome);
        n.AsSpan(0, Math.Min(n.Length, 31)).CopyTo(s[64..]);
    }

    // as datas do cartão ficam no horário do Japão (UTC+9): byte 0 livre, segundo, minuto, hora, dia, mês, ano (16 bits)
    private static DateTime LerData(ReadOnlySpan<byte> t)
    {
        try
        {
            int ano = BinaryPrimitives.ReadUInt16LittleEndian(t[6..]);
            return new DateTime(ano, Math.Max((int)t[5], 1), Math.Max((int)t[4], 1), t[3], t[2], t[1], DateTimeKind.Utc).AddHours(-9);
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.UnixEpoch;
        }
    }

    private static void EscreverData(Span<byte> t, DateTime quando)
    {
        var j = quando.ToUniversalTime().AddHours(9);
        t[0] = 0; t[1] = (byte)j.Second; t[2] = (byte)j.Minute; t[3] = (byte)j.Hour; t[4] = (byte)j.Day; t[5] = (byte)j.Month;
        BinaryPrimitives.WriteUInt16LittleEndian(t[6..], (ushort)j.Year);
    }
}

/// <summary>O código de Hamming (ECC) dos cartões de PS2: 3 bytes por pedaço de 128 bytes (paridade de colunas e de linhas).</summary>
internal static class Ps2CartaoEcc
{
    public enum Resultado { Ok, Corrigido, Falhou }

    private static readonly byte[] Paridade = new byte[256];
    private static readonly byte[] MascaraColuna = new byte[256];

    static Ps2CartaoEcc()
    {
        int[] m = [0x55, 0x33, 0x0F, 0x00, 0xAA, 0xCC, 0xF0];
        for (int b = 0; b < 256; b++)
        {
            int x = b ^ (b >> 1); x ^= x >> 2; x ^= x >> 4;
            Paridade[b] = (byte)(x & 1);
        }
        for (int b = 0; b < 256; b++)
        {
            int mascara = 0;
            for (int i = 0; i < m.Length; i++) mascara |= Paridade[b & m[i]] << i;
            MascaraColuna[b] = (byte)mascara;
        }
    }

    public static void Calcular(ReadOnlySpan<byte> d, Span<byte> ecc)
    {
        int coluna = 0x77, linha0 = 0x7F, linha1 = 0x7F;
        for (int i = 0; i < d.Length; i++)
        {
            coluna ^= MascaraColuna[d[i]];
            if (Paridade[d[i]] != 0) { linha0 ^= ~i; linha1 ^= i; }
        }
        ecc[0] = (byte)coluna; ecc[1] = (byte)(linha0 & 0x7F); ecc[2] = (byte)(linha1 & 0x7F);
    }

    /// <summary>Confere e corrige (no lugar) um bit errado nos dados ou no ECC.</summary>
    public static Resultado Conferir(Span<byte> d, Span<byte> ecc)
    {
        Span<byte> c = stackalloc byte[3];
        Calcular(d, c);
        if (c[0] == ecc[0] && c[1] == ecc[1] && c[2] == ecc[2]) return Resultado.Ok;
        int cp = (c[0] ^ ecc[0]) & 0x77, lp0 = (c[1] ^ ecc[1]) & 0x7F, lp1 = (c[2] ^ ecc[2]) & 0x7F;
        int lp = lp0 ^ lp1, cpc = (cp >> 4) ^ (cp & 0x07);
        if (lp == 0x7F && cpc == 0x07)
        {
            d[lp1] ^= (byte)(1 << (cp >> 4));
            return Resultado.Corrigido;
        }
        if ((cp == 0 && lp0 == 0 && lp1 == 0) || int.PopCount(lp) + int.PopCount(cpc) == 1)
        {
            c.CopyTo(ecc);
            return Resultado.Corrigido;
        }
        return Resultado.Falhou;
    }
}
