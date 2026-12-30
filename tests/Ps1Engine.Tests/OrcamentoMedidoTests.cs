using Ps1Engine.Core.Build;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// QH5 (12/11/2026): o orçamento medido de cada sala (o <c>orcamento_medido.json</c> que o gate de sala grava) entra na
/// certificação ao lado da estimativa, no FPS do jogo (a regra 16: a 30 por segundo, 526 linhas, aviso até 606, a queda
/// permitida até 26); e a Sound RAM conta o banco gerado, não a pasta.
/// </summary>
public sealed class OrcamentoMedidoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "orcm_" + Guid.NewGuid().ToString("N"));

    public OrcamentoMedidoTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private void Medidas(string json) => File.WriteAllText(Path.Combine(_dir, OrcamentoMedido.Arquivo), json);

    [Fact]
    public void LeAsSalasMedidasEIgnoraOEstragado()
    {
        Assert.Empty(OrcamentoMedido.Load(_dir));
        Medidas("""{"salas": {"15": {"comLanterna": 565, "semLanterna": 348, "x": -0.8, "z": 7.2, "pontos": 29, "data": "2026-11-12"}, "x": {"comLanterna": 1}, "9": {"comLanterna": 0}}}""");
        Dictionary<uint, OrcamentoMedido.Sala> m = OrcamentoMedido.Load(_dir);
        Assert.Single(m);
        Assert.Equal(new OrcamentoMedido.Sala(565, 348, -0.8f, 7.2f, 29, "2026-11-12"), m[15]);
        Medidas("{ estragado");
        Assert.Empty(OrcamentoMedido.Load(_dir));
    }

    [Theory]
    [InlineData(400, 30, BudgetLevel.Ok)]
    [InlineData(565, 30, BudgetLevel.Aviso)]   // passa de 526, dentro da queda até 26 (606)
    [InlineData(700, 30, BudgetLevel.Excesso)]
    [InlineData(400, 60, BudgetLevel.Aviso)]   // a 60 por segundo: acima de 263, cai para 30
    public void ONivelDaMedidaSegueOFpsDoJogo(int linhas, int fps, BudgetLevel esperado) =>
        Assert.Equal(esperado, Ps1Budget.NivelMedido(linhas, fps));

    [Fact]
    public void ASoundRamContaOBancoGerado()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "src"));
        Directory.CreateDirectory(Path.Combine(_dir, "assets", "audio"));
        // um VAG que ficou de fora do banco (48 de cabeçalho + 64 KB): a pasta contaria, o banco não
        File.WriteAllBytes(Path.Combine(_dir, "assets", "audio", "m_sobra.vag"), new byte[48 + 65536]);
        Assert.Equal(65536, Ps1Budget.SoundBytes(_dir));
        File.WriteAllText(Path.Combine(_dir, "src", "sound_bank_data.c"),
            "const SoundBankEntry g_SoundBank[2] = {\n    { \"TIRO\", \"\\\\ASSETS\\\\AUDIO\\\\M_TIRO.VAG;1\", 22050, 95, 100, 60, 1 },\n" +
            "    { \"PASSO\", \"\\\\ASSETS\\\\AUDIO\\\\M_PASSO.VAG;1\", 22050, 55, 128, 60, 1 },\n};\n");
        Assert.Equal(128 + 128, Ps1Budget.SoundBytes(_dir)); // 100 e 128 bytes, cada um alinhado a 64
    }
}
