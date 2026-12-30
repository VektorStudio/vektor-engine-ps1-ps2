using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Rede;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O protocolo do jogo online (item 50a) do lado do PC: o pacote de 32 bytes igual ao do jogo (o mesmo pacote conhecido
/// do REDEPACOTE do rede_pacote.c, byte a byte), o CRC, a sequência dando a volta, e a mesma rede de mentira do REDECAOS
/// (perda, atraso variável, ordem trocada, repetidos e quebrados) com o canal e o de-jitter do C#.
/// </summary>
public sealed class Ps2RedeTests
{
    /// <summary>O pacote conhecido: os mesmos campos do Rede_TestePacote do jogo.</summary>
    private static Ps2RedePacote Conhecido()
    {
        var p = new Ps2RedePacote { Tipo = Ps2RedeTipo.Estado, De = 3, Seq = 0x1234, Ack = 0x1230, AckBits = 0x8001 };
        new Ps2RedeEstado { Tempo = 600, X = 1.5f, Y = -2.25f, Z = 100f, Yaw = 3.1415927f, Anim = 2, Hp = 90, Acoes = 0x0101, Extra = 7 }.Por(p);
        return p;
    }

    [Fact]
    public void Crc32DoZip()
    {
        Assert.Equal(0xCBF43926u, Ps2RedePacote.Crc32("123456789"u8));
    }

    [Fact]
    public void PacoteConhecidoTemOsMesmosBytesDoJogo()
    {
        // os 32 bytes que o rede_pacote.c monta (o REDEPACOTE confere os 28 primeiros e mostra o CRC 680F3A62)
        byte[] esperado =
        [
            0x10, 0x03, 0x34, 0x12, 0x30, 0x12, 0x01, 0x80, 0x58, 0x02, 0x00, 0x00, 0x60, 0x00, 0x70, 0xFF,
            0x00, 0x19, 0x00, 0x80, 0x02, 0x5A, 0x01, 0x01, 0x07, 0x00, 0x00, 0x00, 0x62, 0x3A, 0x0F, 0x68,
        ];
        byte[] b = Conhecido().Montar();
        Assert.Equal(esperado, b);
        var q = Ps2RedePacote.Ler(b)!;
        var e = Ps2RedeEstado.De(q);
        Assert.Equal((Ps2RedeTipo.Estado, (byte)3, (ushort)0x1234, (ushort)0x1230, (ushort)0x8001), (q.Tipo, q.De, q.Seq, q.Ack, q.AckBits));
        Assert.Equal((600u, 1.5f, -2.25f, 100f, (byte)2, (byte)90, (ushort)0x0101, 7u), (e.Tempo, e.X, e.Y, e.Z, e.Anim, e.Hp, e.Acoes, e.Extra));
        Assert.Equal(3.1415927f, e.Yaw, 4);
    }

    [Fact]
    public void CadaBitTrocadoEhRecusado()
    {
        byte[] b = Conhecido().Montar();
        for (int bit = 0; bit < 256; bit++)
        {
            var c = (byte[])b.Clone();
            c[bit >> 3] ^= (byte)(1 << (bit & 7));
            Assert.Null(Ps2RedePacote.Ler(c));
        }
        Assert.Null(Ps2RedePacote.Ler(b.AsSpan(0, 31)));
        var tipo = (byte[])b.Clone();
        tipo[0] = 0x2F; // a versão 2 não existe (mesmo com o CRC certo; o tipo 15 é o dos botões da luta, item 55)
        BitConverter.GetBytes(Ps2RedePacote.Crc32(tipo.AsSpan(0, 28))).CopyTo(tipo, 28);
        Assert.Null(Ps2RedePacote.Ler(tipo));
    }

    [Fact]
    public void PosicaoLongeEhCortadaNoLimite()
    {
        var p = new Ps2RedePacote();
        new Ps2RedeEstado { X = 9999f, Y = -9999f }.Por(p);
        var e = Ps2RedeEstado.De(p);
        Assert.True(e.X > 511f && e.Y < -511f);
    }

    [Fact]
    public void SequenciaDaAVoltaSemPerderNemRepetir()
    {
        var a = new Ps2RedeCanal { SeqOut = 65534 };
        var d = new Ps2RedeCanal();
        int novos = 0;
        for (int k = 0; k < 4; k++)
        {
            var x = new Ps2RedePacote();
            a.Enviar(x, false, k);
            novos += d.Receber(x.Montar(), k) is null ? 0 : 1;
        }
        a.SeqOut = 65535;
        var r = new Ps2RedePacote();
        a.Enviar(r, false, 5);
        Assert.Null(d.Receber(r.Montar(), 5));
        Assert.Equal(4, novos);
        Assert.Equal((ushort)1, d.SeqIn);
        Assert.Equal(1, d.Repetidos);
    }

    [Fact]
    public void ConfiavelEhEntregueUmaVezMesmoReenviado()
    {
        var a = new Ps2RedeCanal();
        var b = new Ps2RedeCanal();
        var p = new Ps2RedePacote(Ps2RedeTipo.Frase, 1, 4);
        a.Enviar(p, true, 0);
        Assert.NotNull(b.Receber(p.Montar(), 1));
        var r = a.Reenviar(20)!; // o ack não voltou: sai de novo com outra sequência
        Assert.NotEqual(p.Seq, r.Seq);
        Assert.Null(b.Receber(r.Montar(), 21)); // já entregue
        // o ack do B (de qualquer um dos dois envios) tira da fila do A
        var volta = new Ps2RedePacote();
        b.Enviar(volta, false, 22);
        Assert.NotNull(a.Receber(volta.Montar(), 23));
        Assert.Equal(0, a.Pendentes);
    }

    [Fact]
    public void FilaDeConfiaveisCheiaRecusa()
    {
        var a = new Ps2RedeCanal();
        for (int i = 0; i < Ps2RedeCanal.Confiaveis; i++) Assert.True(a.Enviar(new Ps2RedePacote(Ps2RedeTipo.Frase, 1), true, 0));
        Assert.False(a.Enviar(new Ps2RedePacote(Ps2RedeTipo.Frase, 1), true, 0));
    }

    [Fact]
    public void RedeDoPcsx2DoUsuarioSoValeLigada()
    {
        string ini = Path.Combine(Path.GetTempPath(), "pcsx2_" + Guid.NewGuid().ToString("N")[..8] + ".ini");
        try
        {
            File.WriteAllText(ini, """
                [EmuCore]
                HostFs = false

                [DEV9/Eth]
                EthEnable = false
                EthApi = Unset
                InterceptDHCP = false

                [DEV9/Hdd]
                HddEnable = false
                """);
            Assert.Null(Ps2Pcsx2.RedeDoUsuario(ini));
            File.WriteAllText(ini, """
                [DEV9/Eth]
                EthEnable = true
                EthApi = Sockets
                EthDevice = Auto
                InterceptDHCP = true

                [DEV9/Eth/Hosts]
                Count = 0

                [DEV9/Hdd]
                HddEnable = true
                """);
            string sec = Ps2Pcsx2.RedeDoUsuario(ini)!;
            Assert.Contains("[DEV9/Eth]", sec, StringComparison.Ordinal);
            Assert.Contains("EthApi = Sockets", sec, StringComparison.Ordinal);
            Assert.Contains("[DEV9/Eth/Hosts]", sec, StringComparison.Ordinal);
            Assert.DoesNotContain("Hdd", sec, StringComparison.Ordinal); // só a rede vem
        }
        finally
        {
            File.Delete(ini);
        }
    }

    // ------------------------------------------------------------------ a rede de mentira (a mesma do REDECAOS)

    private sealed record Caos(int Frases1Vez, int Nunca, int Duas, int QuebradosRecusados, int QuebradosMandados, int PctInterp,
        float Media, float Pior, float Salto, int ForaDeOrdem, int SemNada);

    private static Caos Simular(bool duro)
    {
        int perda = duro ? 25 : 10, bas = 4, variacao = duro ? 15 : 6;
        const int quadros = 1800, frases = 30;
        var a = new Ps2RedeCanal();
        var b = new Ps2RedeCanal();
        var ret = new Ps2RedeRetratos();
        uint semente = duro ? 0xC0FFEEu : 0x5EED50Au;
        uint Sorte(uint n)
        {
            semente = semente * 1103515245u + 12345u;
            return ((semente >> 16) & 0x7FFF) % n;
        }
        var fila = new List<(byte[] B, int Chega, int Para)>();
        int quebradosMandados = 0;
        void Mandar(Ps2RedePacote p, int para, int q)
        {
            byte[] x = p.Montar();
            if ((int)Sorte(100) < perda) return;
            int copias = Sorte(100) < 3 ? 2 : 1;
            for (int c = 0; c < copias && fila.Count < 256; c++)
            {
                var y = (byte[])x.Clone();
                int chega = q + bas + (int)Sorte((uint)variacao + 1);
                if (Sorte(100) < 2)
                {
                    y[Sorte(32)] ^= (byte)(1u << (int)Sorte(8));
                    quebradosMandados++;
                }
                fila.Add((y, chega, para));
            }
        }
        static void Caminho(float t, out float x, out float z)
        {
            x = 3f * MathF.Sin(t * 0.02f);
            z = t * 0.05f;
        }
        var entregues = new int[frases];
        int frase = 0, desenhados = 0, semNada = 0, foraDeOrdem = 0, ultima = -1;
        float pior = 0, soma = 0, salto = 0, antX = 0, antZ = 0;
        bool temAnt = false;
        for (int q = 0; q < quadros; q++)
        {
            if (q % 3 == 0)
            {
                var p = new Ps2RedePacote(Ps2RedeTipo.Estado, 1);
                Caminho(q, out float x, out float z);
                new Ps2RedeEstado { Tempo = (uint)q, X = x, Z = z, Hp = 100 }.Por(p);
                a.Enviar(p, false, q);
                Mandar(p, 0, q);
            }
            if (q % 50 == 25 && frase < frases)
            {
                var p = new Ps2RedePacote(Ps2RedeTipo.Frase, 1, (byte)frase);
                if (a.Enviar(p, true, q))
                {
                    Mandar(p, 0, q);
                    frase++;
                }
            }
            while (a.Reenviar(q) is { } r) Mandar(r, 0, q);
            if (q % 3 == 1)
            {
                var p = new Ps2RedePacote(Ps2RedeTipo.Estado, 2);
                b.Enviar(p, false, q);
                Mandar(p, 1, q);
            }
            // a ordem de chegada no mesmo quadro é a do jogo: o da vez sai trocado pelo último da fila
            for (int i = 0; i < fila.Count;)
            {
                if (fila[i].Chega > q)
                {
                    i++;
                    continue;
                }
                if (fila[i].Para == 0)
                {
                    if (b.Receber(fila[i].B, q) is { } r)
                    {
                        if (r.Tipo == Ps2RedeTipo.Estado)
                        {
                            var e = Ps2RedeEstado.De(r);
                            if ((int)e.Tempo < ultima) foraDeOrdem++;
                            else ultima = (int)e.Tempo;
                            ret.Por(e, q);
                        }
                        else if (r.Tipo == Ps2RedeTipo.Frase && r.D[0] < frases) entregues[r.D[0]]++;
                    }
                }
                else a.Receber(fila[i].B, q);
                fila[i] = fila[^1];
                fila.RemoveAt(fila.Count - 1);
            }
            int como = ret.Pegar(q, out var est, out float t);
            if (q < 60) continue;
            if (como == 0)
            {
                semNada++;
                continue;
            }
            Caminho(t, out float vx, out float vz);
            float erro = MathF.Sqrt((est.X - vx) * (est.X - vx) + (est.Z - vz) * (est.Z - vz));
            pior = Math.Max(pior, erro);
            soma += erro;
            desenhados++;
            if (temAnt) salto = Math.Max(salto, MathF.Sqrt((est.X - antX) * (est.X - antX) + (est.Z - antZ) * (est.Z - antZ)));
            (antX, antZ, temAnt) = (est.X, est.Z, true);
        }
        int total = ret.Interpolados + ret.Extrapolados + ret.Parados;
        return new Caos(entregues.Count(x => x == 1), entregues.Count(x => x == 0), entregues.Count(x => x > 1), a.Quebrados + b.Quebrados,
            quebradosMandados, total > 0 ? ret.Interpolados * 100 / total : 0, desenhados > 0 ? soma / desenhados : 0, pior, salto, foraDeOrdem, semNada);
    }

    [Fact]
    public void RedeDeCasaDesenhaSemSaltoEEntregaCadaConfiavelUmaVez()
    {
        var c = Simular(false);
        Assert.Equal(30, c.Frases1Vez);
        Assert.Equal((0, 0, 0), (c.Nunca, c.Duas, c.SemNada));
        Assert.True(c.QuebradosMandados > 0 && c.QuebradosRecusados == c.QuebradosMandados, $"{c}");
        Assert.True(c.ForaDeOrdem > 0, "a simulação tem de trocar a ordem");
        Assert.True(c.Salto <= 0.15f && c.Media <= 0.03f && c.Pior <= 0.35f && c.PctInterp >= 95, $"{c}");
    }

    [Fact]
    public void RedeRuimDesenhaSemSaltoEEntregaCadaConfiavelUmaVez()
    {
        var c = Simular(true);
        Assert.Equal(30, c.Frases1Vez);
        Assert.Equal((0, 0, 0), (c.Nunca, c.Duas, c.SemNada));
        Assert.True(c.QuebradosMandados > 0 && c.QuebradosRecusados == c.QuebradosMandados, $"{c}");
        Assert.True(c.Salto <= 0.15f && c.Media <= 0.15f && c.Pior <= 1.0f && c.PctInterp >= 70, $"{c}");
    }
}
