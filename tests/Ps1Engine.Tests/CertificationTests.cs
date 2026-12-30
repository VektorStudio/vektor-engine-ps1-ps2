using System.Numerics;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Certificação do build (BuildPS1): uma tabela com todas as auditorias (Recurso, Tipo, Excedeu, Atual, Permitido),
/// o perfil decide a gravidade (AVISO / ERRO / BUILD FALHOU), orçamentos declarados por objeto e subsistema, e o pior
/// caso das salas com carregamento por raio.
/// </summary>
public sealed class CertificationTests
{
    [Theory]
    [InlineData("dev", BuildProfile.Desenvolvimento)]
    [InlineData("Desenvolvimento", BuildProfile.Desenvolvimento)]
    [InlineData("certificação", BuildProfile.Certificacao)]
    [InlineData("shipping", BuildProfile.Distribuicao)]
    [InlineData("Distribuição", BuildProfile.Distribuicao)]
    public void ParsesProfiles(string text, BuildProfile want)
    {
        Assert.True(Ps1Certification.TryParse(text, out BuildProfile p));
        Assert.Equal(want, p);
        Assert.False(Ps1Certification.TryParse("qualquer", out _));
    }

    [Fact]
    public void AuditsTheProjectAndTheProfileDecidesTheSeverity()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            new CertificationFile
            {
                Objetos = { ["Parede fundo"] = 1, ["Não existe"] = 50 },
                Subsistemas = { ["vram_kb"] = 1, ["tri_sala"] = 100000 },
            }.Save(proj);
            CertificationReport dev = Ps1Certification.Audit(proj, BuildProfile.Desenvolvimento, ramBytes: 1_000_000, discBytes: 10 * 1024 * 1024);
            AuditEntry wall = dev.Entries.Single(e => e.Resource == "Parede fundo");
            Assert.True(wall.Exceeded);
            Assert.Equal(("Objeto", AuditSeverity.Aviso), (wall.Type, wall.Severity));   // desenvolvimento: só aviso
            Assert.Contains(dev.Entries, e => e.Resource == "Não existe" && !e.Exceeded && e.Severity == AuditSeverity.Aviso);
            AuditEntry vram = dev.Entries.Single(e => e.Resource == "Texturas (VRAM)");
            Assert.True(vram.Exceeded);
            Assert.Equal("1 KB", vram.Allowed);                                           // o orçamento declarado vale
            Assert.Contains(dev.Entries, e => e.Type == "Textura" && e.Resource == "tex_tijo" && !e.Exceeded);
            Assert.Contains(dev.Entries, e => e.Resource == "Memória principal (RAM)" && e.Current == "977 KB");
            Assert.Contains(dev.Entries, e => e.Resource == "Disco (CD)" && e.Current == "10.0 MB");
            Assert.Contains(dev.Entries, e => e.Resource.StartsWith("Sala 1: Processador", StringComparison.Ordinal));
            Assert.False(dev.HasErrors);

            CertificationReport cert = Ps1Certification.Audit(proj, BuildProfile.Certificacao);
            Assert.Equal(AuditSeverity.Erro, cert.Entries.Single(e => e.Resource == "Parede fundo").Severity);
            Assert.True(cert.HasErrors);
            Assert.False(cert.BuildFailed);
            Assert.Contains(cert.Entries, e => e.Resource == "Memória principal (RAM)" && e.Current == "medida depois do link");

            CertificationReport ship = Ps1Certification.Audit(proj, BuildProfile.Distribuicao);
            Assert.True(ship.BuildFailed);
            Assert.Equal(AuditSeverity.BuildFalhou, ship.Entries.Single(e => e.Resource == "Parede fundo").Severity);

            string text = ship.ToText();
            Assert.Contains("Recurso", text, StringComparison.Ordinal);
            Assert.Contains("| Excedeu |", text, StringComparison.Ordinal);
            Assert.Contains("BUILD FALHOU", text, StringComparison.Ordinal);
            Ps1Certification.Write(proj, ship);
            Assert.Contains("\"Severity\": \"BuildFalhou\"", File.ReadAllText(Path.Combine(proj, "build", Ps1Certification.ReportJson)), StringComparison.Ordinal);

            // o perfil do certificacao.json vale quando não há pedido nem variável
            new CertificationFile { Profile = BuildProfile.Certificacao }.Save(proj);
            string? old = Environment.GetEnvironmentVariable("PS1_BUILD_PROFILE");
            Environment.SetEnvironmentVariable("PS1_BUILD_PROFILE", null);
            try
            {
                Assert.Equal(BuildProfile.Certificacao, Ps1Certification.ProfileFor(proj));
                Assert.Equal(BuildProfile.Distribuicao, Ps1Certification.ProfileFor(proj, BuildProfile.Distribuicao));
            }
            finally
            {
                Environment.SetEnvironmentVariable("PS1_BUILD_PROFILE", old);
            }
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    [Fact]
    public void WorstCaseCountsOnlyWhatLoadsTogether()
    {
        // 10 objetos de 100 tri em fila, a cada 20 m: com raio de 5 m, só um fica carregado de cada vez
        var input = new BudgetInput { ProjectionH = 256 };
        for (int k = 0; k < 10; k++)
        {
            input.SceneryObjects.Add((new Vector3(k * 20, 0, 0), 1, 100));
            for (int i = 0; i < 100; i++)
            {
                input.RoomTriangles.Add((new(k * 20, 0, 0), new(k * 20 + 1, 0, 0), new(k * 20, -1, 0)));
                input.RoomTextured.Add(false);
            }
        }
        BudgetRule all = Ps1Budget.Evaluate(input).Single(r => r.Name.StartsWith("Pior caso", StringComparison.Ordinal));
        Assert.Contains("os 1000 tri da sala", all.Value, StringComparison.Ordinal);
        input.LoadRadiusMeters = 5;
        BudgetRule streamed = Ps1Budget.Evaluate(input).Single(r => r.Name.StartsWith("Pior caso", StringComparison.Ordinal));
        Assert.Contains("100 tri carregados juntos (de 1000; raio 5 m)", streamed.Value, StringComparison.Ordinal);
    }
}
