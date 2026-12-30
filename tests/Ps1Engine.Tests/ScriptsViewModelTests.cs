using Ps1Engine.Core.Scripting;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>A aba 📜 Scripts no padrão MVVM (DT-82): a regra no ScriptsViewModel, sem a janela.</summary>
public sealed class ScriptsViewModelTests
{
    [Fact]
    public void LoadsCompilesOnSaveAndRefusesErrorsWithTheLine()
    {
        string dir = Path.Combine(Path.GetTempPath(), "scripts_vm_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(dir, "src"));
        try
        {
            var vm = new ScriptsViewModel(() => dir);
            Assert.StartsWith("# eventos do jogo", vm.Texto, StringComparison.Ordinal); // sem o arquivo: o modelo
            Assert.Equal("", vm.Status);
            // com erro: não grava e mostra a linha
            vm.Texto = "quando inicio\n  ligar_flag 300\n";
            vm.SalvarCommand.Execute(null);
            Assert.Contains("linha 2", vm.Status, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(dir, ScriptCompiler.FileName)));
            // sem erro: grava o eventos.ps1s e o src/scripts_data.c
            Assert.True(vm.Save("quando inicio\n  ligar_flag 3\n"));
            Assert.Contains("1 'quando'", vm.Status, StringComparison.Ordinal);
            Assert.Equal("quando inicio\n  ligar_flag 3\n", vm.Texto);
            Assert.True(File.Exists(Path.Combine(dir, "src", "scripts_data.c")));
            // e lê de volta
            var outro = new ScriptsViewModel(() => dir);
            Assert.Contains("ligar_flag 3", outro.Texto, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
