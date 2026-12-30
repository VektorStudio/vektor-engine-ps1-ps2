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

/// <summary>MainWindow — Conversor de ativos (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Pipeline e Conversor de Ativos (Capítulo 5)

    /// <summary>Converte um BMP escolhido pelo usuário para TIM no projeto ativo (DT-06: antes convertia uma textura vermelha fixa e não salvava).</summary>
    private async void OnConvertTextureClick(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Imagem BMP (24/32 bits) para converter em TIM",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Bitmap") { Patterns = ["*.bmp", "*.BMP"] }]
        });
        string? src = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (string.IsNullOrEmpty(src))
        {
            return;
        }
        try
        {
            var (w, h, px) = BmpReader.Read(src);
            int distinct = px.Select(TimTextureCompiler.ConvertToBgr555).Distinct().Count();
            TimBppMode mode = distinct <= 16 ? TimBppMode.Bpp4 : TimBppMode.Bpp8;
            byte[] tim = TimTextureCompiler.Compile(w, h, px, mode, TimDither.FloydSteinberg);
            string dir = Path.Combine(ProjectContext.ProjectDir, "assets", "textures");
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, Ps1Engine.Core.Assets.AssetCdStager.ToIsoBase(Path.GetFileNameWithoutExtension(src)).ToLowerInvariant() + ".tim");
            File.WriteAllBytes(target, tim);
            InitProjectTree();
            AppendLog($"✔ '{Path.GetFileName(src)}' ({w}x{h}, {distinct} cores) → '{target}' ({(mode == TimBppMode.Bpp4 ? 4 : 8)} bpp, {tim.Length} B).");
            UpdateStatus($"✔ TIM gravada: {Path.GetFileName(target)}");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            AppendLog($"✖ Conversão falhou: {ex.Message}");
            UpdateStatus("✖ Conversão de textura falhou");
        }
    }

    private async void OnAuditClick(object? sender, RoutedEventArgs e)
    {
        string root = ProjectContext.WorkspaceRoot ?? Directory.GetCurrentDirectory();
        string script = Path.Combine(root, "tools", "verify", "verify.py");
        if (!File.Exists(script))
        {
            AppendLog($"✖ Verificador não encontrado: {script}");
            return;
        }
        AppendLog("--> python tools/verify/verify.py antifake assets");
        ProcessResult r = await System.Threading.Tasks.Task.Run(() =>
            ProcessRunner.Run("python", [script, "antifake", "assets"], root, TimeSpan.FromMinutes(5)));
        if (r.StartError != null)
        {
            AppendLog($"✖ {r.StartError}");
            return;
        }
        foreach (string line in r.CombinedOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            AppendLog(line.TrimEnd());
        }
        UpdateStatus(r.Succeeded ? "✔ Auditoria aprovada" : "✖ Auditoria reprovada (ver log)");
    }

    #endregion
}
