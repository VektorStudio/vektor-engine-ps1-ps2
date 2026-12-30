using Ps1Engine.Core.Common;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>O manual principal em PDF (item 51f): sai dos documentos do projeto, com páginas, e recusa documento que falta.</summary>
public sealed class ManualPdfTests
{
    [Fact]
    public void OManualPrincipalViraPdf()
    {
        string saida = Path.Combine(Path.GetTempPath(), "manual_" + Guid.NewGuid().ToString("N")[..8] + ".pdf");
        try
        {
            int paginas = ManualPdf.Gerar(WorldRoomsCodegenTests.RepoRoot(), saida);
            Assert.InRange(paginas, 12, 120);
            byte[] b = File.ReadAllBytes(saida);
            Assert.Equal("%PDF"u8.ToArray(), b[..4]);
            Assert.DoesNotContain("/DCTDecode", System.Text.Encoding.Latin1.GetString(b), StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), ManualPdf.Saida)), "o PDF do repositório (ps1cli manual pdf) não foi gerado");
        }
        finally
        {
            File.Delete(saida);
        }
    }

    [Fact]
    public void TodosOsManuaisSeparadosViramPdfComImagens()
    {
        string repo = WorldRoomsCodegenTests.RepoRoot();
        string tmp = Directory.CreateTempSubdirectory("manuais_pdf_").FullName;
        try
        {
            foreach (var (doc, saidaRel, titulo) in ManualPdf.ManuaisSeparados)
            {
                string destino = Path.Combine(tmp, Path.GetFileName(saidaRel));
                int pgs = ManualPdf.Gerar(repo, destino, [doc], titulo);
                Assert.True(pgs >= 8, $"{doc} deveria gerar ao menos 8 paginas em HD, gerou {pgs}");
                byte[] bytes = File.ReadAllBytes(destino);
                Assert.Equal("%PDF"u8.ToArray(), bytes[..4]);
                Assert.True(bytes.Length > 200_000, $"{doc} deveria conter imagens HD embutidas");
                Assert.DoesNotContain("/DCTDecode", System.Text.Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
            }
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void DocumentoQueFaltaRecusa()
    {
        string saida = Path.Combine(Path.GetTempPath(), "manual_" + Guid.NewGuid().ToString("N")[..8] + ".pdf");
        Assert.Throws<FileNotFoundException>(() => ManualPdf.Gerar(WorldRoomsCodegenTests.RepoRoot(), saida, ["docs/NAO_EXISTE.md"]));
        if (File.Exists(saida)) File.Delete(saida);
    }
}
