using System.Diagnostics;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>MJ8: as zonas de câmera postas na 🏠 Cena (fixa e trilho) viram o ps2.camera_fixa e o ps2.camera_trilho da sala.</summary>
[Collection("Ps2")]
public sealed class Ps2CenaCamerasTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2cam_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2CenaCamerasTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [Fact]
    public void AsZonasDaCenaViramAsCamerasDaSala()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "Cameras");
        var vm = new Ps2CenaViewModel(p);
        vm.NovaSalaCommand.Execute(null);
        vm.NovaCameraCommand.Execute(null);
        Assert.True(vm.TemCameraEscolhida);
        vm.CameraMin = "-3 0 -3";
        vm.CameraMax = "3 3 3";
        vm.CameraPontos = "0 2.5 -4";
        vm.NovaCameraCommand.Execute(null);
        vm.CameraTipoIndex = 1;
        vm.CameraMin = "3 0 -3";
        vm.CameraMax = "9 3 3";
        vm.CameraPontos = "3 2 -4; 9 2 -4";
        Assert.Equal(2, vm.Cameras.Count);
        Assert.StartsWith("🎥 trilho", vm.Cameras[1], StringComparison.Ordinal);
        vm.SalvarCommand.Execute(null);
        List<SalaCena> salas = Ps2Cena.Ler(p);
        Assert.Equal(2, salas[0].Cameras.Count);
        string lua = Ps2Cena.Lua(salas, Ps2Projeto.NomesModelos(p));
        Assert.Contains("ps2.camera_fixa(-3, 0, -3, 3, 3, 3, 0, 2.5, -4)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.camera_trilho(3, 0, -3, 9, 3, 3, { 3, 2, -4, 9, 2, -4 })", lua, StringComparison.Ordinal);
        // no Lua do PC: a cena_sala chama as duas
        string luaPc = Path.Combine(Raiz.Repo(), "tools", "ps2", "lua_pc", OperatingSystem.IsWindows() ? "lua.exe" : "lua");
        Assert.True(File.Exists(luaPc), "falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh)");
        string arq = Path.Combine(_dir, "cam.lua");
        File.WriteAllText(arq,
            "ps2 = {}\n" +
            "function ps2.camera_fixa(...) print('FIXA ' .. table.concat({...}, ',')) end\n" +
            "function ps2.camera_trilho(a, b, c, d, e, f, t) print('TRILHO ' .. #t) end\n" +
            lua + "cena_sala('" + salas[0].Nome + "')\n");
        var psi = new ProcessStartInfo(luaPc, [arq]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using Process pr = Process.Start(psi)!;
        string saida = pr.StandardOutput.ReadToEnd() + pr.StandardError.ReadToEnd();
        pr.WaitForExit();
        Assert.Contains("FIXA -3,0,-3,3,3,3,0,2.5,-4", saida, StringComparison.Ordinal);
        Assert.Contains("TRILHO 6", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void AZonaErradaNaoEntra()
    {
        var s = new SalaCena { Nome = "sala" };
        s.Cameras.Add(new CameraCena { Min = [0, 0, 0], Max = [0, 3, 3] });
        s.Cameras.Add(new CameraCena { Tipo = "trilho", Pontos = [0, 2, 0] });
        var (erros, _) = Ps2Cena.Validar([s], []);
        Assert.Contains(erros, e => e.Contains("a zona de câmera precisa da caixa", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("o trilho da câmera tem de 2 a 16 pontos", StringComparison.Ordinal));
        var problemas = new List<string>();
        Assert.Equal("", Ps2Cena.Lua([s], [], problemas));
        Assert.NotEmpty(problemas);
    }
}
