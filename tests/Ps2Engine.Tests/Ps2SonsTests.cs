using System.Buffers.Binary;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>A aba 🔈 Sons do jogo do PS2 (Ps2SonsViewModel): importar, a conta dos bytes ADPCM, apagar e o aviso do limite.</summary>
[Collection("Ps2")]
public sealed class Ps2SonsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2sons_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2SonsTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // a pasta temporária fica para o sistema limpar
        }
    }

    /// <summary>Um WAV PCM de 16 bits mono escrito à mão (RIFF, "fmt " de 16 bytes, "data"), com um seno de 440 Hz.</summary>
    private string Wav(string nome, int taxa, int amostras)
    {
        var d = new byte[44 + amostras * 2];
        "RIFF"u8.CopyTo(d);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(4), 36 + amostras * 2);
        "WAVEfmt "u8.CopyTo(d.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(20), 1); // PCM
        BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(22), 1); // mono
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(24), taxa);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(28), taxa * 2);
        BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(34), 16);
        "data"u8.CopyTo(d.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(40), amostras * 2);
        for (int i = 0; i < amostras; i++)
            BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(44 + i * 2), (short)(8000 * Math.Sin(2 * Math.PI * 440 * i / taxa)));
        string arq = Path.Combine(_dir, nome + ".wav");
        File.WriteAllBytes(arq, d);
        return arq;
    }

    [Fact]
    public void ImportarWavApareceComOsBytesCertos()
    {
        var vm = new Ps2SonsViewModel(_dir);
        Assert.Empty(vm.Sons);

        // 2205 amostras a 22050 Hz (0,1 s): ceil(2205 / 28) = 79 blocos de som (78 x 28 = 2184 < 2205) + 1 bloco de fim
        // = 80 blocos x 16 bytes = 1280 bytes ADPCM; o build conta 80 x 28 = 2240 amostras, 2240 / 22050 s.
        vm.Importar(Wav("bip", 22050, 2205));
        Ps2SomLinha s = Assert.Single(vm.Sons);
        Assert.Equal("bip", s.Nome);
        Assert.Equal(22050, s.Taxa);
        Assert.Equal(1280, s.BytesAdpcm);
        Assert.Equal(2240 / 22050.0, s.Segundos, 6);
        Assert.Equal(1280, vm.BytesTotal);
        Assert.False(vm.Passou);
        Assert.StartsWith("✔ bip", vm.Status, StringComparison.Ordinal);
        Assert.Contains("ps2.som_id(\"sons/bip\")", vm.ExemploLua, StringComparison.Ordinal);
        Assert.Contains("ps2.som(som_bip, 100)", vm.ExemploLua, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(_dir, "assets", "sons", "bip.vag")));
        Assert.DoesNotContain("⚠", vm.BarraTexto, StringComparison.Ordinal);

        // a 44100 Hz desce para 22050: 4410 amostras viram 4410 / 2 = 2205, e de novo 80 blocos = 1280 bytes
        vm.Importar(Wav("porta rangendo", 44100, 4410));
        Ps2SomLinha p = Assert.Single(vm.Sons, x => x.Nome == "porta_rangendo");
        Assert.Equal(Ps2Projeto.TaxaEfeitos, p.Taxa);
        Assert.Equal(1280, p.BytesAdpcm);
        Assert.Equal(2560, vm.BytesTotal);
        Assert.Equal("porta_rangendo", vm.Escolhido?.Nome);

        // a mesma conta do build (ColetarSons): os dois sons entram
        var problemas = new List<string>();
        List<Ps2Projeto.Ps2SomColetado> coletados = Ps2Projeto.ColetarSons(_dir, problemas);
        Assert.Equal(vm.BytesTotal, coletados.Sum(c => c.Apcm.Length - 16));

        // ouvir: o WAV temporário existe quando a janela recebe o pedido
        string? tocado = null;
        vm.Tocar += w => tocado = w;
        vm.Ouvir();
        Assert.NotNull(tocado);
        Assert.True(File.Exists(tocado));
        vm.Parar();
        Assert.Null(tocado);
    }

    [Fact]
    public void ApagarTiraDaLista()
    {
        var vm = new Ps2SonsViewModel(_dir);
        vm.Apagar();
        Assert.Equal("Escolha um som na lista primeiro.", vm.Status);
        vm.Ouvir();
        Assert.Equal("Escolha um som na lista primeiro.", vm.Status);

        vm.Importar(Wav("a", 22050, 2205));
        vm.Importar(Wav("b", 22050, 2205));
        Assert.Equal(2, vm.Sons.Count);
        vm.SomIndex = vm.Sons.ToList().FindIndex(s => s.Nome == "a");
        vm.Apagar();
        Ps2SomLinha resto = Assert.Single(vm.Sons);
        Assert.Equal("b", resto.Nome);
        Assert.False(File.Exists(Path.Combine(_dir, "assets", "sons", "a.vag")));
        Assert.StartsWith("🗑 a apagado", vm.Status, StringComparison.Ordinal);
        Assert.Equal(1280, vm.BytesTotal);
    }

    [Fact]
    public void PassarDoLimiteDaAviso()
    {
        // um VAG de silêncio com 1 bloco além do limite: SonsBytesMax (1.500.000, múltiplo de 16) + 16 bytes de dados
        int dados = Ps2Projeto.SonsBytesMax + 16;
        var vag = new byte[48 + dados];
        "VAGp"u8.CopyTo(vag);
        BinaryPrimitives.WriteUInt32BigEndian(vag.AsSpan(4), 3);
        BinaryPrimitives.WriteUInt32BigEndian(vag.AsSpan(12), (uint)dados);
        BinaryPrimitives.WriteUInt32BigEndian(vag.AsSpan(16), 22050);
        vag[48 + dados - 16 + 1] = 0x01; // o último bloco marca o fim
        string arq = Path.Combine(_dir, "grande.vag");
        File.WriteAllBytes(arq, vag);

        var vm = new Ps2SonsViewModel(_dir);
        Assert.False(vm.Passou);
        vm.Importar(arq);
        Ps2SomLinha s = Assert.Single(vm.Sons);
        Assert.Equal(dados, s.BytesAdpcm);
        Assert.True(vm.Passou);
        Assert.StartsWith("⚠", vm.BarraTexto, StringComparison.Ordinal);
        Assert.Contains("⚠", vm.Status, StringComparison.Ordinal);

        // relida a pasta, o aviso continua
        var outra = new Ps2SonsViewModel(_dir);
        Assert.True(outra.Passou);
        Assert.Contains("⚠", outra.Status, StringComparison.Ordinal);

        // apagado, o aviso some
        outra.Apagar();
        Assert.False(outra.Passou);
        Assert.DoesNotContain("⚠", outra.BarraTexto, StringComparison.Ordinal);
    }
}
