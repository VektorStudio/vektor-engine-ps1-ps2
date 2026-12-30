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

/// <summary>MainWindow — Game Director: créditos (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Game Director - Submódulo 4: Rolador de Créditos Finais

    private const string CreditsPresetCinemaText =
        "VEKTOR ENGINE\n\n" +
        "EXECUTIVE PRODUCER\n" +
        "Antigravity Studio\n\n" +
        "DIRECTOR & LEAD PROGRAMMER\n" +
        "Samuel Lucas\n\n" +
        "EMBEDDED C99 ARCHITECT\n" +
        "Antigravity Agent\n\n" +
        "GRAPHICS & GTE PIPELINE\n" +
        "PSn00bSDK Clean-Room Engine\n\n" +
        "AUDIO DESIGN & SPU DRIVER\n" +
        "24-Channel ADPCM SPU Hardware\n\n" +
        "QUALITY ASSURANCE\n" +
        "Hardware Silicon Verification Pipeline\n\n" +
        "SPECIAL THANKS\n" +
        "PSX Homebrew Community\n" +
        "PSn00bSDK (Lameguy64, spicyjpeg)\n\n" +
        "(C) 2026 ALL RIGHTS RESERVED";

    private const string CreditsPresetDualColumnText =
        "LEAD PROGRAMMER ........ SAMUEL LUCAS\n" +
        "SOFTWARE ARCH .......... ANTIGRAVITY\n" +
        "3D MESH ENGINE ......... GTE HARDWARE\n" +
        "AUDIO SUBSYSTEM ........ SPU DRIVER\n" +
        "DISC STREAMING ......... CD-ROM DMA\n" +
        "COLLISION ENGINE ....... MANIFOLD Q16\n" +
        "SYSTEM SCRATCHPAD ...... 1KB D-CACHE\n" +
        "HOST APPLICATION ....... RAYLIB C99\n\n" +
        "THANK YOU FOR PLAYING!";

    private const string CreditsPresetThanksText =
        "SPECIAL THANKS & SUPPORTERS\n\n" +
        "To all developers, testers,\n" +
        "and retro enthusiasts who kept\n" +
        "the PlayStation 1 spirit alive.\n\n" +
        "Engine built with pure C99,\n" +
        "zero floating-point math,\n" +
        "and direct bare-metal hardware control.\n\n" +
        "SEE YOU IN THE NEXT GAME!";

    private DispatcherTimer? _directorCreditsTimer;
    private int _directorCreditsScrollYQ16;
    private int _directorCreditsSpeedQ16 = 65536;
    private int _directorCreditsDelayFrames = 180;
    private int _directorCreditsDelayElapsed;
    private bool _directorCreditsIsScrolling = true;
    private bool _directorCreditsAllowSkip = true;
    private bool _directorCreditsIsFastForward;
    private int _directorCreditsAudioModeIndex;
    private string _directorCreditsAudioPath = "assets/audio/credits_cinema.vag";
    private string _directorCreditsText = string.Empty;
    private bool _isUpdatingCreditsUi;

    private void InitGameDirectorCredits()
    {
        SetCreditsPreset(0);

        _directorCreditsTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(16) // ~60 Hz NTSC
        };
        _directorCreditsTimer.Tick += OnDirectorCreditsTimerTick;
        _directorCreditsTimer.Start();
    }

    private void OnDirectorCreditsTimerTick(object? sender, EventArgs e)
    {
        if (!DirectorMostra(DirectorAbaCreditos) || !_directorCreditsIsScrolling)
        {
            return;
        }

        int effSpeed = _directorCreditsIsFastForward ? (_directorCreditsSpeedQ16 * 3) : _directorCreditsSpeedQ16;
        _directorCreditsScrollYQ16 += effSpeed;
        int currentYPx = _directorCreditsScrollYQ16 >> 16;
        int totalH = CountLines(_directorCreditsText) * 16;

        if (currentYPx > totalH + 240)
        {
            _directorCreditsDelayElapsed++;
            if (_directorCreditsDelayElapsed >= _directorCreditsDelayFrames)
            {
                _directorCreditsScrollYQ16 = 0;
                _directorCreditsDelayElapsed = 0;
            }
        }

        SyncCreditsVisuals();
    }

    private void SetCreditsPreset(int preset)
    {
        _isUpdatingCreditsUi = true;
        if (preset == 1)
        {
            _directorCreditsText = CreditsPresetDualColumnText;
            _directorCreditsAudioPath = "Track 03 (CD-DA)";
            _directorCreditsSpeedQ16 = 98304; // 1.5x
            _directorCreditsDelayFrames = 120;
            _directorCreditsAllowSkip = true;
        }
        else if (preset == 2)
        {
            _directorCreditsText = CreditsPresetThanksText;
            _directorCreditsAudioPath = "assets/audio/epilogue.vag";
            _directorCreditsSpeedQ16 = 131072; // 2.0x
            _directorCreditsDelayFrames = 240;
            _directorCreditsAllowSkip = false;
        }
        else
        {
            _directorCreditsText = CreditsPresetCinemaText;
            _directorCreditsAudioPath = "assets/audio/credits_cinema.vag";
            _directorCreditsSpeedQ16 = 65536; // 1.0x
            _directorCreditsDelayFrames = 180;
            _directorCreditsAllowSkip = true;
        }

        _directorCreditsScrollYQ16 = 0;
        _directorCreditsDelayElapsed = 0;

        if (DirectorCreditsTextBox != null) DirectorCreditsTextBox.Text = _directorCreditsText;
        if (DirectorCreditsAudioPathBox != null) DirectorCreditsAudioPathBox.Text = _directorCreditsAudioPath;
        if (DirectorCreditsDelayBox != null) DirectorCreditsDelayBox.Text = _directorCreditsDelayFrames.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (DirectorCreditsAllowSkipCheck != null) DirectorCreditsAllowSkipCheck.IsChecked = _directorCreditsAllowSkip;

        UpdateCreditsSpeedButtons();
        _isUpdatingCreditsUi = false;

        SyncCreditsVisuals();
    }

    private void OnCreditsPresetCinemaClick(object? sender, RoutedEventArgs e)
    {
        SetCreditsPreset(0);
        UpdateStatus("📜 Preset 'Cinema Clássico' aplicado aos créditos.", "#89B4FA");
    }

    private void OnCreditsPresetDualColumnClick(object? sender, RoutedEventArgs e)
    {
        SetCreditsPreset(1);
        UpdateStatus("📜 Preset 'Duas Colunas' aplicado aos créditos.", "#89B4FA");
    }

    private void OnCreditsPresetThanksClick(object? sender, RoutedEventArgs e)
    {
        SetCreditsPreset(2);
        UpdateStatus("📜 Preset 'Agradecimentos' aplicado aos créditos.", "#89B4FA");
    }

    private void OnCreditsTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingCreditsUi || DirectorCreditsTextBox == null) return;
        _directorCreditsText = DirectorCreditsTextBox.Text ?? string.Empty;
        SyncCreditsVisuals();
    }

    private void OnCreditsAudioChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingCreditsUi || DirectorCreditsAudioPathBox == null) return;
        _directorCreditsAudioPath = DirectorCreditsAudioPathBox.Text?.Trim() ?? string.Empty;
        if (DirectorCreditsAudioHudText != null)
        {
            DirectorCreditsAudioHudText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Áudio: {0}", _directorCreditsAudioPath);
        }
    }

    private void OnCreditsDelayChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingCreditsUi || DirectorCreditsDelayBox == null) return;
        if (int.TryParse(DirectorCreditsDelayBox.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int delay))
        {
            _directorCreditsDelayFrames = Math.Max(0, delay);
        }
    }

    private void OnCreditsSkipChanged(object? sender, RoutedEventArgs e)
    {
        if (_isUpdatingCreditsUi || DirectorCreditsAllowSkipCheck == null) return;
        _directorCreditsAllowSkip = DirectorCreditsAllowSkipCheck.IsChecked ?? true;
    }

    private void OnCreditsAudioModeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingCreditsUi || DirectorCreditsAudioModeCombo == null) return;
        _directorCreditsAudioModeIndex = DirectorCreditsAudioModeCombo.SelectedIndex;
        if (_directorCreditsAudioModeIndex == 0)
        {
            _directorCreditsAudioPath = "Track 02 (CD-DA Audio)";
        }
        else if (_directorCreditsAudioModeIndex == 1)
        {
            _directorCreditsAudioPath = "assets/audio/credits_cinema.vag";
        }
        else
        {
            _directorCreditsAudioPath = "(Nenhum áudio)";
        }

        if (DirectorCreditsAudioPathBox != null)
        {
            DirectorCreditsAudioPathBox.Text = _directorCreditsAudioPath;
        }
        SyncCreditsVisuals();
    }

    private void OnCreditsAddTitleClick(object? sender, RoutedEventArgs e) => InsertCreditsTag("\n# NOVO TÍTULO\n");
    private void OnCreditsAddSectionClick(object? sender, RoutedEventArgs e) => InsertCreditsTag("\n## NOVA SEÇÃO\n");
    private void OnCreditsAddNoteClick(object? sender, RoutedEventArgs e) => InsertCreditsTag("\n* Nota de agradecimento\n");

    private void InsertCreditsTag(string tag)
    {
        if (DirectorCreditsTextBox == null) return;
        int caret = DirectorCreditsTextBox.CaretIndex;
        string text = DirectorCreditsTextBox.Text ?? string.Empty;
        if (caret < 0 || caret > text.Length) caret = text.Length;
        DirectorCreditsTextBox.Text = text.Insert(caret, tag);
        DirectorCreditsTextBox.CaretIndex = caret + tag.Length;
    }

    private void OnCreditsSpeed05Click(object? sender, RoutedEventArgs e) => SetCreditsSpeed(32768);
    private void OnCreditsSpeed10Click(object? sender, RoutedEventArgs e) => SetCreditsSpeed(65536);
    private void OnCreditsSpeed15Click(object? sender, RoutedEventArgs e) => SetCreditsSpeed(98304);
    private void OnCreditsSpeed20Click(object? sender, RoutedEventArgs e) => SetCreditsSpeed(131072);

    private void SetCreditsSpeed(int speedQ16)
    {
        _directorCreditsSpeedQ16 = speedQ16;
        UpdateCreditsSpeedButtons();
        SyncCreditsVisuals();
    }

    private void UpdateCreditsSpeedButtons()
    {
        int spd = _directorCreditsSpeedQ16;
        double speedVal = (double)spd / 65536.0;

        if (DirectorCreditsSpeedLabel != null)
        {
            DirectorCreditsSpeedLabel.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Velocidade de Subida (Q16.16): {0:0.00} px/frame ({1})", speedVal, spd);
        }

        HighlightSpeedButton(BtnCreditsSpeed05, spd == 32768);
        HighlightSpeedButton(BtnCreditsSpeed10, spd == 65536);
        HighlightSpeedButton(BtnCreditsSpeed15, spd == 98304);
        HighlightSpeedButton(BtnCreditsSpeed20, spd == 131072);
    }

    private static void HighlightSpeedButton(Button? btn, bool isSelected)
    {
        if (btn == null) return;
        btn.Background = Tema.Pincel(isSelected ? "#89B4FA" : "#313244");
        btn.Foreground = Tema.Pincel(isSelected ? "#11111B" : "#CDD6F4");
        btn.FontWeight = isSelected ? FontWeight.Bold : FontWeight.Normal;
    }

    private void OnCreditsPlayClick(object? sender, RoutedEventArgs e)
    {
        _directorCreditsIsScrolling = true;
        SyncCreditsVisuals();
        UpdateStatus("▶ Pré-visualização de créditos em execução.", "#A6E3A1");
    }

    private void OnCreditsPauseClick(object? sender, RoutedEventArgs e)
    {
        _directorCreditsIsScrolling = false;
        SyncCreditsVisuals();
        UpdateStatus("⏸ Pré-visualização de créditos pausada.", "#F9E2AF");
    }

    private void OnCreditsFastForwardClick(object? sender, RoutedEventArgs e)
    {
        _directorCreditsIsFastForward = !_directorCreditsIsFastForward;
        if (BtnCreditsFastForward != null)
        {
            BtnCreditsFastForward.Background = Tema.Pincel(_directorCreditsIsFastForward ? "#F9E2AF" : "#313244");
            BtnCreditsFastForward.Foreground = Tema.Pincel(_directorCreditsIsFastForward ? "#11111B" : "#CDD6F4");
        }
        SyncCreditsVisuals();
        UpdateStatus(_directorCreditsIsFastForward ? "⏩ Fast-Forward 3x ATIVADO." : "▶ Velocidade normal restaurada.", "#F9E2AF");
    }

    private void OnCreditsResetClick(object? sender, RoutedEventArgs e)
    {
        _directorCreditsScrollYQ16 = 0;
        _directorCreditsDelayElapsed = 0;
        SyncCreditsVisuals();
        UpdateStatus("🔄 Rolo de créditos reiniciado para o topo.", "#89B4FA");
    }

    private void SyncCreditsVisuals()
    {
        if (DirectorCreditsCrtCanvas == null) return;
        DirectorCreditsCrtCanvas.Children.Clear();

        double w = DirectorCreditsCrtCanvas.Bounds.Width;
        double h = DirectorCreditsCrtCanvas.Bounds.Height;
        if (w <= 10.0 || h <= 10.0)
        {
            w = 360.0;
            h = 270.0;
        }

        for (double sy = 0; sy < h; sy += 3.0)
        {
            var scanline = new Avalonia.Controls.Shapes.Line
            {
                StartPoint = new Point(0, sy),
                EndPoint = new Point(w, sy),
                Stroke = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                StrokeThickness = 1
            };
            DirectorCreditsCrtCanvas.Children.Add(scanline);
        }

        int currentYPx = _directorCreditsScrollYQ16 >> 16;
        double startY = h - currentYPx;
        double lineY = startY;

        var lines = _directorCreditsText.Split('\n');
        foreach (var rawLine in lines)
        {
            string line = rawLine.TrimEnd('\r');
            if (lineY >= -18.0 && lineY <= h + 18.0 && !string.IsNullOrWhiteSpace(line))
            {
                string displayLine = line;
                int fontSize = 10;
                var fontWeight = FontWeight.Normal;
                var color = "#CDD6F4";

                if (line.StartsWith("##", StringComparison.Ordinal))
                {
                    displayLine = line.Substring(2).Trim();
                    fontSize = 11;
                    fontWeight = FontWeight.Bold;
                    color = "#FAB387";
                }
                else if (line.StartsWith('#'))
                {
                    displayLine = line.Substring(1).Trim();
                    fontSize = 12;
                    fontWeight = FontWeight.Bold;
                    color = "#F9E2AF";
                }
                else if (line.StartsWith('*'))
                {
                    displayLine = line.Substring(1).Trim();
                    fontSize = 9;
                    fontWeight = FontWeight.Normal;
                    color = "#A6ADC8";
                }
                else if (line.Equals(line.ToUpperInvariant(), StringComparison.Ordinal) && line.Length > 2 && !line.Contains("....", StringComparison.Ordinal))
                {
                    fontSize = 11;
                    fontWeight = FontWeight.Bold;
                    color = "#F9E2AF";
                }

                var textBlock = new TextBlock
                {
                    Text = displayLine,
                    FontSize = fontSize,
                    FontWeight = fontWeight,
                    Foreground = Tema.Pincel(color),
                    TextAlignment = displayLine.Contains("....", StringComparison.Ordinal) ? TextAlignment.Left : TextAlignment.Center,
                    Width = w - 30.0
                };
                Canvas.SetLeft(textBlock, 15.0);
                Canvas.SetTop(textBlock, lineY);
                DirectorCreditsCrtCanvas.Children.Add(textBlock);
            }
            lineY += 16.0;
        }

        int sInt = _directorCreditsSpeedQ16 >> 16;
        int sFrac = ((_directorCreditsSpeedQ16 & 0xFFFF) * 100) >> 16;
        string ffStatus = _directorCreditsIsFastForward ? " | FF: 3x" : "";

        if (DirectorCreditsHudText != null)
        {
            DirectorCreditsHudText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Vel: {0}.{1:D2} px/f{2} | Y: {3} px | Status: {4}",
                sInt, sFrac, ffStatus, currentYPx, _directorCreditsIsScrolling ? "ROLANDO" : "PAUSADO");
        }
        if (DirectorCreditsAudioHudText != null)
        {
            DirectorCreditsAudioHudText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Áudio: {0}", _directorCreditsAudioPath);
        }
    }

    private static int CountLines(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        int count = 1;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n') count++;
        }
        return count;
    }

    private void OnExportCreditsCSourceClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var state = new Ps1CreditsDirectorState
            {
                TextRaw = _directorCreditsText,
                BgAudioPath = _directorCreditsAudioPath.Replace("\\", "/"),
                ScrollSpeedQ16 = _directorCreditsSpeedQ16,
                AutoReturnDelayFrames = _directorCreditsDelayFrames,
                AllowSkipWithButton = _directorCreditsAllowSkip,
                AudioType = (CreditsAudioType)_directorCreditsAudioModeIndex,
                CdDaTrackNumber = 2,
                SpuVagPath = _directorCreditsAudioPath.Replace("\\", "/"),
                VolumeQ12 = 4096,
                FadeOutFrames = 120,
                FastForwardMultiplierQ16 = 3 * 65536
            };
            Ps1CreditsDirectorService.ParseRawTextToLines(state);

            if (!Ps1CreditsDirectorService.BakeCreditsToProject(state, ActiveProjectDir()))
            {
                throw new InvalidOperationException("dados de créditos inválidos");
            }

            if (DirectorCreditsExportFeedback != null)
            {
                DirectorCreditsExportFeedback.Text = "✔ Exportado com sucesso: src/credits_data.c/.h";
            }
            AppendLog("✔ [GAME DIRECTOR]: credits_data.c/.h exportado com sucesso para PSn00bSDK.");
            UpdateStatus("✔ Código C99 de Créditos Finais exportado com sucesso!", "#A6E3A1");
        }
        catch (Exception ex)
        {
            if (DirectorCreditsExportFeedback != null)
            {
                DirectorCreditsExportFeedback.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, "✖ Erro: {0}", ex.Message);
            }
            AppendLog(string.Format(System.Globalization.CultureInfo.InvariantCulture, "✖ [GAME DIRECTOR CREDITS ERRO]: {0}", ex.Message));
        }
    }

    #endregion
}
