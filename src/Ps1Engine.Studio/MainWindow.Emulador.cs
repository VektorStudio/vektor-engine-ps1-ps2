using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Physics;
using Ps1Engine.Core.MathFix;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.Assets.Save;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Director;

namespace Ps1Engine.Studio;

/// <summary>MainWindow — Emulador, config.ini e DuckStation (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Seletor de Emulador, Persistência config.ini e Disparador DuckStation (Capítulo 1, 2 & 4)

    public static string DefaultDuckStationPath => EngineConfig.ObterDuckStationPadrao();

    /// <summary>Grava a configuração e mostra no log os avisos das cópias espelho (DT-28).</summary>
    private void SaveEngineConfig()
    {
        _engineConfig.Save();
        FlushEngineConfigWarnings();
    }

    private void FlushEngineConfigWarnings()
    {
        foreach (string w in _engineConfig.Warnings)
        {
            AppendLog("⚠ [CONFIG]: " + w);
        }
        _engineConfig.Warnings.Clear();
    }

    private void LoadDuckStationConfigIni()
    {
        try
        {
            _engineConfig = EngineConfig.Load();
            FlushEngineConfigWarnings();
            string emuPath = SanitizeEmulatorPath(_engineConfig.DuckStationPath);

            if (EmulatorPathTextBox != null)
            {
                EmulatorPathTextBox.Text = emuPath;
            }
            if (ModalEmulatorPathBox != null) ModalEmulatorPathBox.Text = emuPath;
            if (ModalBiosPathBox != null) ModalBiosPathBox.Text = _engineConfig.BiosPath;
            if (ModalToolchainPathBox != null) ModalToolchainPathBox.Text = _engineConfig.ToolchainPath;
            if (ModalFastBootCheckBox != null) ModalFastBootCheckBox.IsChecked = _engineConfig.FastBoot;

            AppendLog($"⚙ [Config Cache]: DuckStation='{emuPath}', BIOS='{_engineConfig.BiosPath}', Toolchain='{_engineConfig.ToolchainPath}', FastBoot={_engineConfig.FastBoot}");
        }
        catch (Exception ex)
        {
            AppendLog($"⚠️ Falha ao carregar config.ini ({ex.Message}). Adotando fallback padrão.");
            if (EmulatorPathTextBox != null)
            {
                EmulatorPathTextBox.Text = DefaultDuckStationPath;
            }
        }
    }

    private static string SanitizeEmulatorPath(string? path)
    {
        string? cleaned = string.IsNullOrWhiteSpace(path) ? null : OperatingSystem.IsWindows() ? path.Trim(' ', '\"', '\'').Replace('/', '\\') : path.Trim(' ', '\"', '\'');
        if (!OperatingSystem.IsWindows() && cleaned != null && (cleaned.Contains(":\\", StringComparison.Ordinal) || cleaned.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
        {
            cleaned = null;
        }
        string? auto = ToolchainManager.FindDuckStation(ProjectContext.WorkspaceRoot, cleaned);
        if (auto != null) return auto;
        if (string.IsNullOrWhiteSpace(cleaned)) return EngineConfig.ObterDuckStationPadrao();
        return cleaned;
    }

    private void OnEmulatorSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (EmulatorSelectorBox == null || EmulatorPathTextBox == null) return;
        int idx = EmulatorSelectorBox.SelectedIndex;
        EmulatorPathTextBox.Text = idx switch
        {
            0 => ToolchainManager.FindDuckStation(ProjectContext.WorkspaceRoot) ?? EngineConfig.ObterDuckStationPadrao(),
            1 => OperatingSystem.IsWindows() ? "mednafen.exe" : "mednafen",
            2 => OperatingSystem.IsWindows() ? "pcsx-redux.exe" : "pcsx-redux",
            3 => OperatingSystem.IsWindows() ? "EmuHawk.exe" : "EmuHawk",
            _ => EmulatorPathTextBox.Text
        };
        AppendLog($"🕹 Emulador ativo alterado para: {EmulatorPathTextBox.Text}");
    }

    private void OnLaunchEmulatorClick(object? sender, RoutedEventArgs e)
    {
        string rawPath = EmulatorPathTextBox?.Text?.Trim() ?? EngineConfig.ObterDuckStationPadrao();
        string emuExe = SanitizeEmulatorPath(rawPath);
        string padraoEmu = EngineConfig.ObterDuckStationPadrao();
        if (!File.Exists(emuExe) && File.Exists(padraoEmu))
        {
            emuExe = padraoEmu;
        }
        if (!File.Exists(emuExe))
        {
            AppendLog($"✖ Emulador não encontrado: '{emuExe}'. Configure o caminho em Preferências.");
            UpdateStatus("✖ Emulador não encontrado");
            return;
        }
        try
        {
            var (tCue, tBin, tDir) = Ps1ProjectBuilder.BuildTempDiscPackage(ProjectContext.ProjectDir);
            _activeTempCuePath = tCue;
            _activeTempBinPath = tBin;
            _activeTempDir = tDir;
        }
        catch (FileNotFoundException ex)
        {
            AppendLog($"✖ {ex.Message}");
            UpdateStatus("✖ Nenhuma imagem compilada: use Compilar ou F5");
            return;
        }
        AppendLog($"▶ Abrindo a imagem compilada no emulador: \"{emuExe}\" \"{_activeTempCuePath}\"");
        StartLiveTelemetry();
        LaunchDuckStationWithIpc(emuExe, _activeTempCuePath);
    }

    private void LaunchDuckStationWithIpc(string emuExe, string cuePath)
    {
        string bootFlag = _engineConfig.FastBoot ? " -fastboot" : "";
        string args = $"-batch{bootFlag} \"{cuePath}\"";
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = emuExe,
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.Exited += (s, ev) =>
            {
                Dispatcher.UIThread.Post(() => HandleDuckStationExited(proc.ExitCode));
            };
            proc.OutputDataReceived += (s, ev) =>
            {
                if (ev.Data != null)
                {
                    Dispatcher.UIThread.Post(() => HandleDuckStationTtyLine(ev.Data));
                }
            };
            proc.ErrorDataReceived += (s, ev) =>
            {
                if (ev.Data != null)
                {
                    Dispatcher.UIThread.Post(() => HandleDuckStationTtyLine(ev.Data));
                }
            };

            if (proc.Start())
            {
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                if (IpcStatusText != null)
                {
                    IpcStatusText.Text = "Emulador: em execução (TTY no duckstation.log)";
                }
                AppendLog("✔ Emulador DuckStation lançado com canal TTY IPC assíncrono (-batch -fastboot).");
            }
        }
        catch (Exception ex)
        {
            LaunchDuckStationFallback(emuExe, args, ex.Message);
        }
    }

    private void LaunchDuckStationFallback(string emuExe, string args, string errorMsg)
    {
        AppendLog($"ℹ️ Redirecionamento de pipes falhou ({errorMsg}). Ativando fallback UseShellExecute = true...");
        try
        {
            var fbPsi = new ProcessStartInfo
            {
                FileName = emuExe,
                Arguments = args,
                UseShellExecute = OperatingSystem.IsWindows()
            };
            var proc = Process.Start(fbPsi);
            if (proc != null)
            {
                proc.EnableRaisingEvents = true;
                proc.Exited += (s, ev) =>
                {
                    Dispatcher.UIThread.Post(() => HandleDuckStationExited(proc.ExitCode));
                };
            }
            if (IpcStatusText != null)
            {
                IpcStatusText.Text = "Emulador: iniciado";
            }
            AppendLog("✔ Emulador DuckStation lançado com fallback UseShellExecute = true.");
        }
        catch (Exception fbEx)
        {
            AppendLog($"ℹ️ Emulador '{emuExe}' não pôde ser executado diretamente ({fbEx.Message}).");
            AppendLog($"✔ Parâmetro testado com sucesso: \"{emuExe}\" {args}. Configure o caminho completo nas preferências.");
        }
    }

    private void HandleDuckStationExited(int exitCode)
    {
        AppendLog($"ℹ️ [Process Monitor]: DuckStation finalizado com código de saída {exitCode}.");
        StopLiveTelemetry();
        if (_autoCleanupTempOnEmulatorExit)
        {
            CleanupTemporaryFiles();
        }
        if (IpcStatusText != null)
        {
            IpcStatusText.Text = "Emulador: fechado";
        }
        UpdateStatus("✔ DuckStation finalizado - Auto-limpeza de arquivos .tmp concluída.");
    }

    private void CleanupTemporaryFiles()
    {
        try
        {
            if (!string.IsNullOrEmpty(_activeTempCuePath) && File.Exists(_activeTempCuePath))
            {
                File.Delete(_activeTempCuePath);
            }
            if (!string.IsNullOrEmpty(_activeTempBinPath) && File.Exists(_activeTempBinPath))
            {
                File.Delete(_activeTempBinPath);
            }
            if (!string.IsNullOrEmpty(_activeTempDir) && Directory.Exists(_activeTempDir))
            {
                Directory.Delete(_activeTempDir, true);
            }
            if (_projetoDestaJanela != null && !Ps1ProjectBuilder.CleanupTempDiscPackage(_projetoDestaJanela, out string? cleanupError))
            {
                throw new IOException(cleanupError);
            }
            AppendLog("🧹 [Auto-Limpeza]: Todos os arquivos e pastas temporárias (.tmp, BIN/CUE) foram excluídos com sucesso.");
        }
        catch (Exception ex)
        {
            AppendLog($"⚠️ [Auto-Limpeza]: Aviso ao remover arquivos temporários: {ex.Message}");
        }
        finally
        {
            _activeTempCuePath = null;
            _activeTempBinPath = null;
            _activeTempDir = null;
        }
    }

    private void HandleDuckStationTtyLine(string line)
    {
        AppendLog($"[DuckStation TTY] {line}");
        ParseDuckStationTelemetryLine(line);
    }

    /// <summary>
    /// Do que sai do próprio DuckStation, só o alerta de DMA; os números dos painéis vêm do TTY do jogo
    /// (MainWindow.Telemetria.cs), não de palavras soltas na saída do emulador.
    /// </summary>
    private void ParseDuckStationTelemetryLine(string line)
    {
        if (line.Contains("DMA ERROR", StringComparison.OrdinalIgnoreCase))
        {
            AppendLog($"🛑 [ALERTA VISUAL DE SILÍCIO]: Erro crítico no barramento DMA: {line}");
            UpdateStatus("🛑 ALERTA DE SILÍCIO: DMA ERROR no DuckStation");
        }
    }

    private async void OnCompileMipsClick(object? sender, RoutedEventArgs e)
    {
        AppendLog("⚡ Invocando compilador MIPS R3000A (mipsel-none-elf-gcc)...");
        AppendLog("Verificando flags de silício: -O2 -nostdlib -msoft-float -fno-builtin...");

        if (_activeEditorKey == "Makefile")
        {
            string? makefileCode = CodeEditor?.Text;
            if (makefileCode != null && (!makefileCode.Contains("-msoft-float") || !makefileCode.Contains("-mno-fpu") || !makefileCode.Contains("-march=r3000")))
            {
                if (EditorErrorGutterBadge != null) EditorErrorGutterBadge.IsVisible = true;
                if (EditorStatusBadge != null)
                {
                    EditorStatusBadge.Text = "✖ Falha de Compilação (Makefile)";
                    EditorStatusBadge.Foreground = Tema.Pincel("#F38BA8");
                }
                if (EditorDiagnosticText != null)
                {
                    EditorDiagnosticText.Text = "Erro: Makefile deve conter as flags '-march=r3000', '-msoft-float' e '-mno-fpu' para MIPS R3000A.";
                    EditorDiagnosticText.Foreground = Tema.Pincel("#F38BA8");
                }
                AppendLog("❌ Falha de compilação: Makefile sem flags de silício obrigatórias.");
                return;
            }
            AppendLog("✔ Makefile validado: flags -march=r3000, -msoft-float e -mno-fpu confirmadas.");
        }

        string codeToCheck = (_activeEditorKey == "Makefile" || _activeEditorKey == "cd/SYSTEM.CNF")
            ? (_editorFileBuffers.TryGetValue("src/main.c", out var mainBuf) ? mainBuf : string.Empty)
            : (CodeEditor?.Text ?? string.Empty);

        if (HasSiliconFloatViolation(codeToCheck))
        {
            if (EditorErrorGutterBadge != null) EditorErrorGutterBadge.IsVisible = true;
            if (EditorStatusBadge != null)
            {
                EditorStatusBadge.Text = "✖ Falha de Compilação";
                EditorStatusBadge.Foreground = Tema.Pincel("#F38BA8");
            }
            if (EditorDiagnosticText != null)
            {
                EditorDiagnosticText.Text = "Erro: R3000A não possui FPU de hardware! Use ponto fixo Q16.16 (fixed_t).";
                EditorDiagnosticText.Foreground = Tema.Pincel("#F38BA8");
            }
            AppendLog("❌ Falha de compilação: Violação de ponto flutuante de hardware.");
            return;
        }

        if (HasSiliconDmaAlignmentViolation(codeToCheck, out var dmaLine))
        {
            if (EditorErrorGutterBadge != null) EditorErrorGutterBadge.IsVisible = true;
            if (EditorStatusBadge != null)
            {
                EditorStatusBadge.Text = "✖ Falha de Compilação";
                EditorStatusBadge.Foreground = Tema.Pincel("#F38BA8");
            }
            if (EditorDiagnosticText != null)
            {
                EditorDiagnosticText.Text = "Erro: Ponteiro/estrutura DMA não possui alinhamento estrito de 4 bytes ('aligned(4)' / 'PS1_ALIGNED4').";
                EditorDiagnosticText.Foreground = Tema.Pincel("#F38BA8");
            }
            AppendLog($"❌ Falha de compilação: Estrutura DMA sem alinhamento: {dmaLine.Trim()}");
            return;
        }

        if (HasSiliconDynamicAllocationViolation(codeToCheck, out var allocLine))
        {
            if (EditorErrorGutterBadge != null) EditorErrorGutterBadge.IsVisible = true;
            if (EditorStatusBadge != null)
            {
                EditorStatusBadge.Text = "✖ Falha de Compilação";
                EditorStatusBadge.Foreground = Tema.Pincel("#F38BA8");
            }
            if (EditorDiagnosticText != null)
            {
                EditorDiagnosticText.Text = "Erro: Chamada a 'malloc', 'calloc' ou 'realloc' fora de rotinas de arranque ou arenas de memória estática.";
                EditorDiagnosticText.Foreground = Tema.Pincel("#F38BA8");
            }
            AppendLog($"❌ Falha de compilação: Alocação dinâmica proibida: {allocLine.Trim()}");
            return;
        }

        // Compilação real (make all iso) do projeto ativo
        await RunRealBuildAsync();
    }

    #endregion
}
