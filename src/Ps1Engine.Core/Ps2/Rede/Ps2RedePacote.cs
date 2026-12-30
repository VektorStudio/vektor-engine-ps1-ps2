using System.Buffers.Binary;

namespace Ps1Engine.Core.Ps2.Rede;

/// <summary>Os tipos do pacote (os 4 bits de baixo do byte 0): os mesmos do <c>rede_pacote.h</c> do jogo (RP_*).</summary>
public enum Ps2RedeTipo : byte
{
    Estado = 0, Ola = 1, Tchau = 2, Lista = 3, Criar = 4, Entrar = 5, Sala = 6, Pronto = 7, Frase = 8, Comecar = 9,
    Ping = 10, Pong = 11, Evento = 12, SairSala = 13,
    /// <summary>O nome do jogador d[0] (d[1..12]), do servidor para a sala.</summary>
    Nome = 14,
    /// <summary>A luta por botões (item 55, E8; o luta_rede.c do jogo): d[0..3] = o quadro, d[4..19] = os botões dele e dos
    /// 7 de antes (2 bytes cada). Sem confirmação: o servidor repassa para os outros da sala.</summary>
    Botoes = 15,
}

/// <summary>A resposta do entrar e do criar (o d[1]): a mesma do jogo (RE_*).</summary>
public enum Ps2RedeResposta : byte { Ok = 0, Cheia = 1, Senha = 2, NaoExiste = 3, EmJogo = 4, Bloqueado = 5, SemSala = 6 }

/// <summary>
/// O pacote de 32 bytes do jogo online (item 50a), igual ao <c>engines/ps2/modelo3d/src/rede_pacote.c</c>: a versão e o
/// tipo, quem manda, a sequência, o ack e os 16 bits do ack, 20 bytes de dados e o CRC-32 (o do zip) dos 28 primeiros. Os
/// números vão com o byte menor primeiro.
/// </summary>
public sealed class Ps2RedePacote
{
    public const int Tamanho = 32, Dados = 20, Versao = 1, Tipos = 16;
    public const byte SemId = 0xFF;

    public Ps2RedeTipo Tipo { get; set; }
    public byte De { get; set; } = SemId;
    public ushort Seq { get; set; }
    public ushort Ack { get; set; }
    public ushort AckBits { get; set; }
    public byte[] D { get; } = new byte[Dados];

    public Ps2RedePacote() { }
    public Ps2RedePacote(Ps2RedeTipo tipo, byte de, params byte[] dados)
    {
        Tipo = tipo;
        De = de;
        dados.AsSpan(0, Math.Min(dados.Length, Dados)).CopyTo(D);
    }

    public Ps2RedePacote Copia()
    {
        var p = new Ps2RedePacote { Tipo = Tipo, De = De, Seq = Seq, Ack = Ack, AckBits = AckBits };
        D.CopyTo(p.D, 0);
        return p;
    }

    private static readonly uint[] Tabela = CriarTabela();

    private static uint[] CriarTabela()
    {
        var t = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[i] = c;
        }
        return t;
    }

    public static uint Crc32(ReadOnlySpan<byte> b)
    {
        uint c = 0xFFFFFFFFu;
        foreach (byte x in b) c = Tabela[(c ^ x) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    public byte[] Montar()
    {
        var b = new byte[Tamanho];
        b[0] = (byte)(Versao << 4 | ((byte)Tipo & 15));
        b[1] = De;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), Seq);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4), Ack);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(6), AckBits);
        D.CopyTo(b, 8);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(28), Crc32(b.AsSpan(0, 28)));
        return b;
    }

    /// <summary>Lê 32 bytes; null = o tamanho, a versão, o tipo ou o CRC errados.</summary>
    public static Ps2RedePacote? Ler(ReadOnlySpan<byte> b)
    {
        if (b.Length != Tamanho || b[0] >> 4 != Versao || (b[0] & 15) >= Tipos) return null;
        if (BinaryPrimitives.ReadUInt32LittleEndian(b[28..]) != Crc32(b[..28])) return null;
        var p = new Ps2RedePacote
        {
            Tipo = (Ps2RedeTipo)(b[0] & 15), De = b[1], Seq = BinaryPrimitives.ReadUInt16LittleEndian(b[2..]),
            Ack = BinaryPrimitives.ReadUInt16LittleEndian(b[4..]), AckBits = BinaryPrimitives.ReadUInt16LittleEndian(b[6..]),
        };
        b.Slice(8, Dados).CopyTo(p.D);
        return p;
    }

    /// <summary>Os tipos que não passam pelo número dos confiáveis (o d[19]): o estado e o ping vão sem reenvio.</summary>
    public static bool SemConfirmacao(Ps2RedeTipo t) => t is Ps2RedeTipo.Estado or Ps2RedeTipo.Ping or Ps2RedeTipo.Pong or Ps2RedeTipo.Botoes;
}

/// <summary>O estado de um jogador (o RP_ESTADO): o quadro de quem mandou, a posição (1/64 m em 16 bits), o giro, o clipe,
/// a vida, os botões de ação e um número livre do jogo.</summary>
public struct Ps2RedeEstado
{
    public const float Escala = 64f;
    public uint Tempo { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Yaw { get; set; }
    public byte Anim { get; set; }
    public byte Hp { get; set; }
    public ushort Acoes { get; set; }
    public uint Extra { get; set; }

    private static short Metros16(float v)
    {
        float e = v * Escala;
        int i = (int)(e < 0f ? e - 0.5f : e + 0.5f);
        return (short)Math.Clamp(i, -32768, 32767);
    }

    public readonly void Por(Ps2RedePacote p)
    {
        var d = p.D.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(d, Tempo);
        BinaryPrimitives.WriteInt16LittleEndian(d[4..], Metros16(X));
        BinaryPrimitives.WriteInt16LittleEndian(d[6..], Metros16(Y));
        BinaryPrimitives.WriteInt16LittleEndian(d[8..], Metros16(Z));
        float y = Yaw % 6.2831853f;
        if (y < 0f) y += 6.2831853f;
        BinaryPrimitives.WriteUInt16LittleEndian(d[10..], (ushort)((uint)(y * (65536f / 6.2831853f) + 0.5f) & 0xFFFF));
        d[12] = Anim;
        d[13] = Hp;
        BinaryPrimitives.WriteUInt16LittleEndian(d[14..], Acoes);
        BinaryPrimitives.WriteUInt32LittleEndian(d[16..], Extra);
    }

    public static Ps2RedeEstado De(Ps2RedePacote p)
    {
        var d = p.D.AsSpan();
        return new Ps2RedeEstado
        {
            Tempo = BinaryPrimitives.ReadUInt32LittleEndian(d),
            X = BinaryPrimitives.ReadInt16LittleEndian(d[4..]) / Escala,
            Y = BinaryPrimitives.ReadInt16LittleEndian(d[6..]) / Escala,
            Z = BinaryPrimitives.ReadInt16LittleEndian(d[8..]) / Escala,
            Yaw = BinaryPrimitives.ReadUInt16LittleEndian(d[10..]) * (6.2831853f / 65536f),
            Anim = d[12], Hp = d[13],
            Acoes = BinaryPrimitives.ReadUInt16LittleEndian(d[14..]),
            Extra = BinaryPrimitives.ReadUInt32LittleEndian(d[16..]),
        };
    }
}

/// <summary>
/// O canal de um lado da conversa (o RedeCanal do jogo): põe a sequência e o ack em cada pacote, joga fora o quebrado, o
/// repetido e o velho demais, e reenvia os confiáveis até o ack (o número do confiável vai em d[19]; cada número é
/// entregue uma vez só).
/// </summary>
public sealed class Ps2RedeCanal
{
    public const int Confiaveis = 8, Reenvio = 10, PendSeqs = 4;

    private sealed class Pendente
    {
        public int Quando;
        public readonly List<ushort> Seqs = new();
        public required Ps2RedePacote P;
    }

    private ushort _seqOut, _seqIn;
    private uint _bitsIn;
    private bool _recebeu;
    private byte _ridOut;
    private readonly bool[] _vistos = new bool[256];
    private readonly Pendente?[] _pend = new Pendente?[Confiaveis];
    private readonly ushort[] _envSeq = new ushort[64];
    private readonly int[] _envQuadro = new int[64];

    public float Rtt { get; private set; } = -1f;
    public int Quebrados { get; private set; }
    public int Repetidos { get; private set; }
    public int Velhos { get; private set; }
    public int Aceitos { get; private set; }
    public int Reenvios { get; private set; }
    public int Confirmados { get; private set; }
    public ushort SeqOut { get => _seqOut; set => _seqOut = value; }
    public ushort SeqIn => _seqIn;
    public int Pendentes => _pend.Count(p => p is not null);

    /// <summary>Prepara p para sair. Confiável: guarda para reenviar (false = a fila de 8 está cheia).</summary>
    public bool Enviar(Ps2RedePacote p, bool confiavel, int quadro)
    {
        if (confiavel)
        {
            int livre = Array.FindIndex(_pend, x => x is null);
            if (livre < 0) return false;
            p.D[Ps2RedePacote.Dados - 1] = _ridOut++;
            _pend[livre] = new Pendente { Quando = quadro, P = p.Copia() };
            _pend[livre]!.Seqs.Add(_seqOut);
        }
        Carimbar(p, quadro, true);
        return true;
    }

    private void Carimbar(Ps2RedePacote p, int quadro, bool mede)
    {
        p.Seq = _seqOut++;
        p.Ack = _seqIn;
        p.AckBits = (ushort)(_recebeu ? _bitsIn & 0xFFFF : 0);
        _envSeq[p.Seq & 63] = p.Seq;
        _envQuadro[p.Seq & 63] = mede ? quadro : -1;
    }

    private static bool Confirmada(ushort s, ushort ack, ushort bits)
    {
        ushort dif = (ushort)(ack - s);
        return dif == 0 || (dif >= 1 && dif <= 16 && ((bits >> (dif - 1)) & 1) != 0);
    }

    /// <summary>Os bytes que chegaram: o pacote novo, ou null (quebrado, repetido, velho ou confiável já entregue).</summary>
    public Ps2RedePacote? Receber(ReadOnlySpan<byte> b, int quadro)
    {
        var p = Ps2RedePacote.Ler(b);
        if (p is null)
        {
            Quebrados++;
            return null;
        }
        if (!_recebeu)
        {
            _recebeu = true;
            _seqIn = p.Seq;
            _bitsIn = 0;
        }
        else
        {
            short dif = (short)(ushort)(p.Seq - _seqIn);
            if (dif > 0)
            {
                _bitsIn = dif >= 32 ? 0 : _bitsIn << dif;
                if (dif <= 32) _bitsIn |= 1u << (dif - 1);
                _seqIn = p.Seq;
            }
            else if (dif == 0)
            {
                Repetidos++;
                return null;
            }
            else
            {
                int k = -dif - 1;
                if (k >= 32)
                {
                    Velhos++;
                    return null;
                }
                if (((_bitsIn >> k) & 1) != 0)
                {
                    Repetidos++;
                    return null;
                }
                _bitsIn |= 1u << k;
            }
        }
        for (int i = 0; i < Confiaveis; i++)
            if (_pend[i] is { } e && e.Seqs.Any(s => Confirmada(s, p.Ack, p.AckBits)))
            {
                _pend[i] = null;
                Confirmados++;
            }
        if (_envSeq[p.Ack & 63] == p.Ack && _envQuadro[p.Ack & 63] >= 0)
        {
            float r = quadro - _envQuadro[p.Ack & 63];
            Rtt = Rtt < 0f ? r : Rtt + (r - Rtt) * 0.1f;
            _envQuadro[p.Ack & 63] = -1;
        }
        if (!Ps2RedePacote.SemConfirmacao(p.Tipo))
        {
            int rid = p.D[Ps2RedePacote.Dados - 1];
            if (_vistos[rid])
            {
                Repetidos++;
                return null;
            }
            _vistos[rid] = true;
            _vistos[(rid + 128) & 255] = false;
        }
        Aceitos++;
        return p;
    }

    /// <summary>Um confiável sem ack há <see cref="Reenvio"/> quadros (ou 1,5 x o ping): sai de novo, com sequência nova.</summary>
    public Ps2RedePacote? Reenviar(int quadro)
    {
        int espera = Reenvio;
        if (Rtt * 1.5f > espera) espera = (int)(Rtt * 1.5f);
        foreach (var e in _pend)
        {
            if (e is null || quadro - e.Quando < espera) continue;
            var p = e.P.Copia();
            e.Quando = quadro;
            if (e.Seqs.Count == PendSeqs) e.Seqs.RemoveAt(0);
            e.Seqs.Add(_seqOut);
            Carimbar(p, quadro, false);
            Reenvios++;
            return p;
        }
        return null;
    }
}

/// <summary>
/// O de-jitter de outro jogador (o RedeRetratos do jogo): os estados guardados em ordem de tempo, desenhados uns quadros
/// no passado (o atraso, que cresce se a rede varia muito), com a interpolação entre os dois em volta; faltando o de
/// depois, anda um pouco para a frente pela velocidade. O relógio do desenho anda 1 quadro por quadro e se acerta no
/// máximo 10%: o boneco não salta.
/// </summary>
public sealed class Ps2RedeRetratos
{
    public const int Max = 8, Atraso = 9, Extrapola = 6, Envio = 3;
    private readonly List<Ps2RedeEstado> _r = new();
    private float _offset;
    private bool _temOffset;
    public float Jitter { get; private set; }
    public float AtrasoAgora { get; private set; } = Atraso;
    private float _ultimo = -1f;
    public int Interpolados { get; private set; }
    public int Extrapolados { get; private set; }
    public int Parados { get; private set; }
    public int Quantos => _r.Count;

    public void Por(Ps2RedeEstado e, int quadro)
    {
        float amostra = (float)e.Tempo - quadro;
        if (!_temOffset || amostra > _offset) _offset = amostra;
        else _offset += (amostra - _offset) * 0.02f;
        _temOffset = true;
        Jitter += (_offset - amostra - Jitter) * 0.05f;
        if (_r.Any(x => x.Tempo == e.Tempo)) return;
        int i = _r.Count;
        while (i > 0 && _r[i - 1].Tempo > e.Tempo) i--;
        if (_r.Count == Max)
        {
            if (i == 0) return;
            _r.RemoveAt(0);
            i--;
        }
        _r.Insert(i, e);
    }

    private static float Angulo(float a, float b, float f)
    {
        float d = b - a;
        while (d > 3.1415927f) d -= 6.2831853f;
        while (d < -3.1415927f) d += 6.2831853f;
        return a + d * f;
    }

    private static Ps2RedeEstado Misturar(in Ps2RedeEstado a, in Ps2RedeEstado b, float f)
    {
        var e = f < 0.5f ? a : b;
        e.X = a.X + (b.X - a.X) * f;
        e.Y = a.Y + (b.Y - a.Y) * f;
        e.Z = a.Z + (b.Z - a.Z) * f;
        e.Yaw = Angulo(a.Yaw, b.Yaw, f);
        return e;
    }

    /// <summary>A curva de Hermite entre a e b (as velocidades pelos retratos de antes e de depois), como o rede_pacote.c.</summary>
    private static Ps2RedeEstado Hermite(Ps2RedeEstado? p, in Ps2RedeEstado a, in Ps2RedeEstado b, Ps2RedeEstado? q, float t, Ps2RedeEstado e)
    {
        float t0 = a.Tempo, t1 = b.Tempo, h = t1 - t0, s = (t - t0) / h, s2 = s * s, s3 = s2 * s;
        float h00 = 2f * s3 - 3f * s2 + 1f, h10 = s3 - 2f * s2 + s, h01 = -2f * s3 + 3f * s2, h11 = s3 - s2;
        float Eixo(float va, float vb, float? vp, float? vq)
        {
            float ma = p is { } pp ? (vb - vp!.Value) / (t1 - pp.Tempo) : (vb - va) / h;
            float mb = q is { } qq ? (vq!.Value - va) / (qq.Tempo - t0) : (vb - va) / h;
            return h00 * va + h10 * h * ma + h01 * vb + h11 * h * mb;
        }
        e.X = Eixo(a.X, b.X, p?.X, q?.X);
        e.Y = Eixo(a.Y, b.Y, p?.Y, q?.Y);
        e.Z = Eixo(a.Z, b.Z, p?.Z, q?.Z);
        return e;
    }

    /// <summary>O estado para desenhar: 1 = interpolado, 2 = para a frente, 3 = parado, 0 = nada ainda.</summary>
    public int Pegar(int quadro, out Ps2RedeEstado e, out float t)
    {
        e = default;
        t = 0f;
        if (_r.Count == 0) return 0;
        float quer = Envio + 1f + 2f * Jitter;
        if (quer < Atraso) quer = Atraso;
        AtrasoAgora += Math.Clamp(quer - AtrasoAgora, -0.05f, 0.05f);
        float pedido = quadro + _offset - AtrasoAgora, alvo;
        if (_ultimo < 0f || pedido - _ultimo > 30f || pedido - _ultimo < -30f) alvo = pedido;
        else alvo = _ultimo + 1f + Math.Clamp(pedido - (_ultimo + 1f), -0.1f, 0.1f);
        if (alvo < _ultimo) alvo = _ultimo;
        _ultimo = alvo;
        t = alvo;
        if (alvo <= _r[0].Tempo)
        {
            e = _r[0];
            Parados++;
            return 3;
        }
        for (int k = 0; k + 1 < _r.Count; k++)
            if (alvo <= _r[k + 1].Tempo)
            {
                e = Misturar(_r[k], _r[k + 1], (alvo - _r[k].Tempo) / (_r[k + 1].Tempo - _r[k].Tempo));
                e = Hermite(k > 0 ? _r[k - 1] : null, _r[k], _r[k + 1], k + 2 < _r.Count ? _r[k + 2] : null, alvo, e);
                Interpolados++;
                return 1;
            }
        var n = _r[^1];
        if (_r.Count >= 2)
        {
            var a = _r[^2];
            float passo = Math.Min(alvo - n.Tempo, Extrapola);
            e = Misturar(a, n, 1f + passo / (n.Tempo - a.Tempo));
            Extrapolados++;
            return 2;
        }
        e = n;
        Parados++;
        return 3;
    }
}
