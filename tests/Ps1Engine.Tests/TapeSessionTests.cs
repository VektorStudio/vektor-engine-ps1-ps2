using System.Text;
using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Gravar e repetir partida (TapeSession): o cabeçalho da fita (o mesmo do tape.h), a fita mais nova, e o "parar" com
/// um jogo de mentira que responde ao FITA.TXT gravando FITA.BIN (o jogo de verdade é o gate "fita": grava no
/// DuckStation, repete e confere o REPLAYTEST). A configuração do emulador usada aqui é um arquivo temporário.
/// </summary>
public sealed class TapeSessionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fita_" + Guid.NewGuid().ToString("N"));

    public TapeSessionTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private static byte[] Tape(int frames, uint hash)
    {
        var b = new List<byte>(Encoding.ASCII.GetBytes("PS1FITA1"));
        b.AddRange(BitConverter.GetBytes(frames));
        b.AddRange(BitConverter.GetBytes(frames));
        b.AddRange(BitConverter.GetBytes(hash));
        b.AddRange(BitConverter.GetBytes(0));
        b.AddRange(new byte[frames * 12]);
        return [.. b];
    }

    [Fact]
    public void HeaderAndLatest()
    {
        string a = Path.Combine(_dir, TapeSession.Folder, "partida_1.fita"), b = Path.Combine(_dir, TapeSession.Folder, "partida_2.fita");
        Directory.CreateDirectory(Path.GetDirectoryName(a)!);
        File.WriteAllBytes(a, Tape(10, 0xDEADBEEF));
        File.WriteAllBytes(b, Tape(600, 0x12345678));
        File.SetLastWriteTimeUtc(a, DateTime.UtcNow.AddMinutes(-5));
        Assert.Equal(b, TapeSession.Latest(_dir));
        Assert.Equal((600, 600, 0x12345678u), TapeSession.ReadHeader(b));
        File.WriteAllText(a, "não é fita");
        Assert.Null(TapeSession.ReadHeader(a));
        // o tamanho do cabeçalho e de cada quadro é o do tape.h
        string h = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "engines", "ps1", "include", "tape.h"));
        Assert.Contains("#define TAPE_MAGIC \"PS1FITA1\"", h, StringComparison.Ordinal);
        Assert.Contains("uint8_t spare[3];", h, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StopAsksTheGameAndKeepsTheTapeInTheProject()
    {
        string vivo = LiveSession.VivoDir(_dir);
        Directory.CreateDirectory(vivo);
        string ini = Path.Combine(_dir, "gamesettings", "MAINEXE.ini");
        // o "jogo": quando vê FITA.TXT com "parar", grava FITA.BIN na pasta do PC
        var game = Task.Run(async () =>
        {
            for (int i = 0; i < 200; i++)
            {
                string cmd = Path.Combine(vivo, "FITA.TXT");
                string text;
                try
                {
                    text = File.Exists(cmd) ? File.ReadAllText(cmd) : string.Empty;
                }
                catch (IOException)
                {
                    text = string.Empty; // o Studio ainda está escrevendo: tenta na próxima volta
                }
                if (text.StartsWith("parar", StringComparison.Ordinal))
                {
                    await File.WriteAllBytesAsync(Path.Combine(vivo, "FITA.BIN"), Tape(42, 7));
                    return true;
                }
                await Task.Delay(50);
            }
            return false;
        });
        var problems = new List<string>();
        string? tape = TapeSession.StopRecording(_dir, TimeSpan.FromSeconds(10), problems, ini);
        Assert.True(await game);
        Assert.NotNull(tape);
        Assert.StartsWith(Path.Combine(_dir, TapeSession.Folder), tape, StringComparison.Ordinal);
        Assert.EndsWith(TapeSession.Extension, tape, StringComparison.Ordinal);
        Assert.Equal(42, TapeSession.ReadHeader(tape!)!.Value.Frames);
        Assert.False(File.Exists(Path.Combine(vivo, "FITA.TXT"))); // o pedido some
        // sem jogo respondendo: não inventa fita
        File.Delete(Path.Combine(vivo, "FITA.BIN"));
        Assert.Null(TapeSession.StopRecording(_dir, TimeSpan.FromSeconds(1), problems, ini));
        Assert.Contains(problems, p => p.Contains("não gravou a fita", StringComparison.Ordinal));
    }
}
