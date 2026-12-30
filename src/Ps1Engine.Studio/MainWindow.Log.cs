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

/// <summary>MainWindow — Log em disco e console (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Sistema de Logs em Disco Persistente (Capítulo 5)

    private void InitDiskLogger()
    {
        try
        {
            string logsDir = Path.Combine(Directory.GetCurrentDirectory(), "logs");
            if (!Directory.Exists(logsDir))
            {
                Directory.CreateDirectory(logsDir);
            }

            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            _currentLogPath = Path.Combine(logsDir, $"engine_{timestamp}.log");
            var fs = new FileStream(_currentLogPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
            _logWriter = new StreamWriter(fs, System.Text.Encoding.UTF8) { AutoFlush = true };
            _logWriter.WriteLine($"=== LOG DA ENGINE PS1/PS2 - INICIADO EM {DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)} ===");
            _logWriter.Flush();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logWriter = null;
            AppendLog($"⚠ [LOG]: o log em arquivo está desativado ({ex.Message}); as mensagens ficam só nesta janela.");
        }
    }

    private void AppendLog(string message)
    {
        string formatted = $"[{DateTime.Now.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)}] {message}";
        if (TerminalLogTextBox != null)
        {
            TerminalLogTextBox.Text += formatted + "\n";
            TerminalLogTextBox.CaretIndex = TerminalLogTextBox.Text.Length;
        }

        _allConsoleLogs.Add(formatted);
        if (PassesCurrentFilter(formatted) && ConsoleLogTextBox != null)
        {
            ConsoleLogTextBox.Text += formatted + "\n";
            if (CheckAutoscroll?.IsChecked == true)
            {
                ConsoleLogTextBox.CaretIndex = ConsoleLogTextBox.Text.Length;
            }
        }

        try
        {
            if (_logWriter != null)
            {
                _logWriter.WriteLine(formatted);
                _logWriter.Flush();
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // desliga o arquivo antes de avisar, para não entrar em laço
            _logWriter = null;
            AppendLog($"⚠ [LOG]: falha ao gravar o log em arquivo ({ex.Message}); gravação em arquivo desativada.");
        }
    }

    private bool PassesCurrentFilter(string logLine)
    {
        if (_filterErrorsOnly && !logLine.Contains("ERRO", StringComparison.OrdinalIgnoreCase) && !logLine.Contains("ERROR", StringComparison.OrdinalIgnoreCase) && !logLine.Contains("FALHA", StringComparison.OrdinalIgnoreCase))
            return false;

        return _currentFilterMode switch
        {
            1 => logLine.Contains("VRAM", StringComparison.OrdinalIgnoreCase),
            2 => logLine.Contains("SILÍCIO", StringComparison.OrdinalIgnoreCase) || logLine.Contains("MIPS", StringComparison.OrdinalIgnoreCase) || logLine.Contains("GTE", StringComparison.OrdinalIgnoreCase) || logLine.Contains("HARDWARE", StringComparison.OrdinalIgnoreCase),
            3 => logLine.Contains("PARSER", StringComparison.OrdinalIgnoreCase) || logLine.Contains("ATIVO", StringComparison.OrdinalIgnoreCase) || logLine.Contains("ASSET", StringComparison.OrdinalIgnoreCase),
            _ => true
        };
    }

    private void RefreshFilteredLogs()
    {
        if (ConsoleLogTextBox == null) return;
        var sb = new System.Text.StringBuilder();
        foreach (var line in _allConsoleLogs)
        {
            if (PassesCurrentFilter(line))
            {
                sb.AppendLine(line);
            }
        }
        ConsoleLogTextBox.Text = sb.ToString();
        if (CheckAutoscroll?.IsChecked == true)
        {
            ConsoleLogTextBox.CaretIndex = ConsoleLogTextBox.Text.Length;
        }
    }

    private void OnLogFilterAllClick(object? sender, RoutedEventArgs e)
    {
        _currentFilterMode = 0;
        RefreshFilteredLogs();
    }

    private void OnLogFilterVramClick(object? sender, RoutedEventArgs e)
    {
        _currentFilterMode = 1;
        RefreshFilteredLogs();
    }

    private void OnLogFilterHardwareClick(object? sender, RoutedEventArgs e)
    {
        _currentFilterMode = 2;
        RefreshFilteredLogs();
    }

    private void OnLogFilterParserClick(object? sender, RoutedEventArgs e)
    {
        _currentFilterMode = 3;
        RefreshFilteredLogs();
    }

    private void OnLogFilterErrorsOnlyClick(object? sender, RoutedEventArgs e)
    {
        _filterErrorsOnly = CheckFilterErrorsOnly?.IsChecked == true;
        RefreshFilteredLogs();
    }

    private async void OnCopyErrorLogClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            string? textToCopy = ConsoleLogTextBox?.SelectedText;
            if (string.IsNullOrEmpty(textToCopy))
            {
                for (int i = _allConsoleLogs.Count - 1; i >= 0; i--)
                {
                    if (_allConsoleLogs[i].Contains("ERRO", StringComparison.OrdinalIgnoreCase) || _allConsoleLogs[i].Contains("ERROR", StringComparison.OrdinalIgnoreCase) || _allConsoleLogs[i].Contains("FALHA", StringComparison.OrdinalIgnoreCase))
                    {
                        textToCopy = _allConsoleLogs[i];
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(textToCopy) && _allConsoleLogs.Count > 0)
            {
                textToCopy = _allConsoleLogs[^1];
            }

            if (!string.IsNullOrEmpty(textToCopy) && Clipboard != null)
            {
                await Clipboard.SetTextAsync(textToCopy);
                if (LogStatusInfo != null)
                {
                    LogStatusInfo.Text = "✔ Linha copiada para a Área de Transferência!";
                }
            }
        }
        catch (Exception ex)
        {
            if (LogStatusInfo != null)
            {
                LogStatusInfo.Text = $"✖ Não foi possível copiar: {ex.Message}";
            }
        }
    }

    private void OnClearLogViewClick(object? sender, RoutedEventArgs e)
    {
        _allConsoleLogs.Clear();
        if (ConsoleLogTextBox != null)
        {
            ConsoleLogTextBox.Text = string.Empty;
        }
        if (LogStatusInfo != null)
        {
            LogStatusInfo.Text = "✔ Visualização do console limpa.";
        }
    }


    private List<ItemDiagnosticoPs1> _preflightItems = [];

    private void OnRunUnifiedPreflightClick(object? sender, RoutedEventArgs e) => RunUnifiedPreflight();

    /// <summary>Executa a varredura unificada do projeto e preenche a lista clicável de diagnóstico.</summary>
    internal List<ItemDiagnosticoPs1> RunUnifiedPreflight()
    {
        _preflightItems = Ps1DiagnosticoUnificado.Analisar(ProjectContext.ProjectDir);
        if (PreflightPanel != null) PreflightPanel.IsVisible = true;
        if (PreflightList != null)
        {
            PreflightList.ItemsSource = _preflightItems.Select(i =>
            {
                string ic = i.Gravidade switch
                {
                    GravidadeDiagnostico.Erro => "✖",
                    GravidadeDiagnostico.Aviso => "⚠",
                    _ => "✔",
                };
                return $"{ic} [{i.Categoria}] {i.Mensagem}  →  ({i.AbaAlvo})";
            }).ToList();
        }
        int erros = _preflightItems.Count(i => i.Gravidade == GravidadeDiagnostico.Erro);
        int avisos = _preflightItems.Count(i => i.Gravidade == GravidadeDiagnostico.Aviso);
        UpdateStatus(erros == 0 && avisos == 0
            ? "🔍 Diagnóstico do projeto: tudo limpo."
            : $"🔍 Diagnóstico: {erros} erro(s), {avisos} aviso(s). Clique em um item no Registro para ir à aba.");
        return _preflightItems;
    }

    private void OnPreflightItemSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (PreflightList is not { SelectedIndex: >= 0 } lb || lb.SelectedIndex >= _preflightItems.Count) return;
        ItemDiagnosticoPs1 item = _preflightItems[lb.SelectedIndex];
        switch (item.AbaAlvo)
        {
            case "viewport": AbrirAba(ViewportTab); break;
            case "personagem": AbrirAba(EditorPersonagemTab); break;
            case "vram": AbrirAba(VramTab); break;
            case "salas": SelectMainTab("🗺 Grafo de Salas"); break;
            case "sons": SelectMainTab("🔊 Sons"); break;
            default: AbrirAba(RegistroTab); break;
        }
        UpdateStatus($"Diagnóstico ({item.Categoria}): {item.Mensagem}");
    }

    private void OnOpenLogsFolderClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            string logsDir = Path.Combine(Directory.GetCurrentDirectory(), "logs");
            if (!Directory.Exists(logsDir))
            {
                Directory.CreateDirectory(logsDir);
            }

            Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(logsDir);
            AppendLog($"📁 Pasta de logs aberta: {logsDir}");
        }
        catch (Exception ex)
        {
            AppendLog($"Erro ao abrir pasta de logs: {ex.Message}");
        }
    }

    #endregion
}
