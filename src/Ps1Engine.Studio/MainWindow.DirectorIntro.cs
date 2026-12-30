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
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>MainWindow — Game Director: introdução (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Game Director - Submódulo 1: Introdução & Abertura

    private DispatcherTimer? _directorIntroTimer;
    private int _directorIntroPlaybackFrame;
    private bool _directorIntroIsPlaying = true;
    private int _introFadeInFrames = 30;
    private int _introHoldFrames = 120;
    private int _introFadeOutFrames = 30;

    private void InitGameDirectorIntro()
    {
        InitSplashPhasesEditor();
        _directorIntroTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(16) // ~60 Hz NTSC
        };
        _directorIntroTimer.Tick += OnDirectorIntroTimerTick;
        _directorIntroTimer.Start();
    }

    private void OnOpenGameDirectorClick(object? sender, RoutedEventArgs e)
    {
        if (TabGameDirector != null)
        {
            AbrirAba(TabGameDirector);
            UpdateStatus("🎬 Game Director aberto: Autoria e Direção de Cenas PS1.", "#F5C2E7");
        }
    }

    /// <summary>
    /// DSU8 parte b: as 6 telas do Game Director são abas de verdade (DirectorAbas). Ao trocar de aba, a tela nova
    /// lê o que o projeto tem agora, como faziam os botões de antes.
    /// </summary>
    private void OnDirectorAbaMudou(object? sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, DirectorAbas)) return; // as listas de dentro também mandam SelectionChanged
        TabItem? aba = DirectorAbas?.SelectedItem as TabItem;
        if (ReferenceEquals(aba, DirectorAbaMenu))
        {
            LoadMenuFromProject(); // o menu que o projeto já tem (uma vez por projeto)
            SyncMenuVisuals();
        }
        else if (ReferenceEquals(aba, DirectorAbaEstrutura))
        {
            StructureVm?.Reload(); /* a estrutura sempre como está agora (salas, roteiro, menu) */
        }
        else if (ReferenceEquals(aba, DirectorAbaCreditos))
        {
            SyncCreditsVisuals();
        }
        else if (ReferenceEquals(aba, DirectorAbaCartao))
        {
            RenderSaveMcGrid();
            RenderSaveMcPalette();
            SyncSaveMcBiosVisuals();
        }
        else if (ReferenceEquals(aba, DirectorAbaRoteiro))
        {
            RefreshFlowPanel();
        }
        // só avisa com o Game Director na tela (a primeira aba é escolhida ao montar a janela, e o aviso enganava)
        if (aba != null && ReferenceEquals(AbaAtual, TabGameDirector)) UpdateStatus("🎬 Game Director › " + aba.Header, "#89B4FA");
    }

    /// <summary>A tela do Game Director que está aberta (os timers da prévia só andam na tela que se vê).</summary>
    private static bool DirectorMostra(TabItem? aba) => aba != null && aba.IsSelected;

    /* ========================================================================
     * SUB-ABAS E MOTOR DE TELEMETRIA FMV DO SUBMÓDULO 1 (GAME DIRECTOR)
     * ======================================================================== */
    private FmvBudgetConfig _fmvBudgetConfig = new FmvBudgetConfig();
    private FmvBudgetCalculation? _fmvBudgetCalc;

    private void SetIntroSubTab(int tabIndex)
    {
        if (IntroSubTabBootPanel != null) IntroSubTabBootPanel.IsVisible = (tabIndex == 0);
        if (IntroSubTabBudgetPanel != null) IntroSubTabBudgetPanel.IsVisible = (tabIndex == 1);
        if (IntroSubTabTimelinePanel != null) IntroSubTabTimelinePanel.IsVisible = (tabIndex == 2);
        if (IntroSubTabTitleBarPanel != null) IntroSubTabTitleBarPanel.IsVisible = (tabIndex == 3);
        if (IntroSubTabBenchmarksPanel != null) IntroSubTabBenchmarksPanel.IsVisible = (tabIndex == 4);
        if (IntroSubTabStrCompilerPanel != null) IntroSubTabStrCompilerPanel.IsVisible = (tabIndex == 5);

        Button?[] btns = { BtnIntroSubTabBoot, BtnIntroSubTabBudget, BtnIntroSubTabTimeline, BtnIntroSubTabTitleBar, BtnIntroSubTabBenchmarks, BtnIntroSubTabStrCompiler };
        for (int i = 0; i < btns.Length; i++)
        {
            if (btns[i] == null) continue;
            bool sel = (i == tabIndex);
            btns[i]!.Background = Tema.Pincel(sel ? "#89B4FA" : "#313244");
            btns[i]!.Foreground = Tema.Pincel(sel ? "#11111B" : "#CDD6F4");
        }

        if (tabIndex == 1) UpdateFmvBudgetUi();
        else if (tabIndex == 2) UpdateTimelineUi();
        else if (tabIndex == 3) UpdateTitleBarUi();
        else if (tabIndex == 5) UpdateStrCompilerUi();
    }

    private void OnIntroSubTabBootClick(object? sender, RoutedEventArgs e) => SetIntroSubTab(0);
    private void OnIntroSubTabBudgetClick(object? sender, RoutedEventArgs e) => SetIntroSubTab(1);
    private void OnIntroSubTabTimelineClick(object? sender, RoutedEventArgs e) => SetIntroSubTab(2);
    private void OnIntroSubTabTitleBarClick(object? sender, RoutedEventArgs e) => SetIntroSubTab(3);
    private void OnIntroSubTabBenchmarksClick(object? sender, RoutedEventArgs e) => SetIntroSubTab(4);
    private void OnIntroSubTabStrCompilerClick(object? sender, RoutedEventArgs e) => SetIntroSubTab(5);

    private void UpdateStrCompilerUi()
    {
        if (_fmvBudgetCalc == null)
        {
            _fmvBudgetCalc = Ps1FmvBudgetService.Calculate(_fmvBudgetConfig);
        }

        bool isUnderrun = !_fmvBudgetCalc.IsBandwidthSafe;
        bool isOverflow = _fmvBudgetCalc.IsDiscOverflow;

        if (StrAlertBufferUnderrunBorder != null)
        {
            StrAlertBufferUnderrunBorder.IsVisible = isUnderrun;
            if (TxtStrAlertBufferUnderrun != null)
            {
                TxtStrAlertBufferUnderrun.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "⚠️ ALERTA DE SILÍCIO: Buffer Underrun no leitor 2x! (Taxa {0:F1} KB/s excede teto seguro de 300.0 KB/s)",
                    _fmvBudgetCalc.DriveReadRateKbs);
            }
        }

        if (StrAlertDiscOverflowBorder != null)
        {
            StrAlertDiscOverflowBorder.IsVisible = isOverflow;
            if (TxtStrAlertDiscOverflow != null)
            {
                TxtStrAlertDiscOverflow.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "⚠️ ALERTA DE CAPACIDADE: Cota reservada do CD excedida! (Tamanho {0:F1} MB excede cota máxima de 350.0 MB)",
                    _fmvBudgetCalc.TotalVideoBytes / (1024.0f * 1024.0f));
            }
        }

        if (StrAlertSafeBorder != null)
        {
            StrAlertSafeBorder.IsVisible = (!isUnderrun && !isOverflow);
        }

        uint width = _fmvBudgetConfig.Resolution switch
        {
            FmvResolution.Res320x224 => 320u,
            FmvResolution.Res368x240 => 368u,
            FmvResolution.Res384x240 => 384u,
            _ => 320u
        };
        uint height = _fmvBudgetConfig.Resolution == FmvResolution.Res320x224 ? 224u : 240u;

        var strCfg = new Ps1StrEncoderConfig
        {
            Width = width,
            Height = height,
            Fps = (uint)Math.Max(1, _fmvBudgetConfig.Fps),
            DurationSec = _fmvBudgetConfig.DurationSec,
            Profile = _fmvBudgetConfig.Profile,
            EnableAudioXa = _fmvBudgetConfig.AudioMode != FmvAudioMode.None
        };

        Ps1StrEncoderService.CalculateSectors(strCfg, out uint vSec, out uint aSec, out uint frames);
        uint totalSec = vSec + aSec;
        uint totalBytes = totalSec * (uint)Ps1StrEncoderService.SectorSizeRaw;

        if (TxtStrConfigProfile != null)
            TxtStrConfigProfile.Text = $"• Perfil: {_fmvBudgetConfig.Profile} ({_fmvBudgetCalc.VideoDataRateKbs:F0} KB/s)";
        if (TxtStrConfigResolution != null)
            TxtStrConfigResolution.Text = $"• Resolução MDEC: {strCfg.Width}x{strCfg.Height} (Compatível com DMA0/DMA1)";
        if (TxtStrConfigFpsDuration != null)
            TxtStrConfigFpsDuration.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "• Taxa: {0} FPS | Duração: {1:F1} segundos", strCfg.Fps, strCfg.DurationSec);
        if (TxtStrConfigAudioXa != null)
            TxtStrConfigAudioXa.Text = $"• Intercalação Áudio CD-XA: {(strCfg.EnableAudioXa ? "Ativa" : "Desativada")} (ADPCM Form 2)";

        if (TxtStrTelSectors != null)
            TxtStrTelSectors.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "• Setores CD-ROM: {0:N0} totais (Vídeo: {1:N0} | Áudio: {2:N0}) em Mode 2 Form 2 (2352B)",
                totalSec, vSec, aSec);
        if (TxtStrTelFramesSize != null)
            TxtStrTelFramesSize.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "• Quadros: {0} frames | Tamanho: {1:F2} MB ({2:N0} bytes)",
                frames, totalBytes / (1024.0f * 1024.0f), totalBytes);
    }

    private void OnCompileStrProjectClick(object? sender, RoutedEventArgs e)
    {
        // DT-04: a engine não codifica MDEC. Antes este botão gravava um intro.str com setores sintéticos
        // e anunciava sucesso. Agora apenas informa o caminho real.
        // DT-08 (23/10): o vídeo de verdade é convertido na aba Vídeos (o psxavenc, DT-79); aqui só a estimativa
        const string msg = "O vídeo .STR de verdade é convertido pelo psxavenc na aba 🎬 Vídeos (FMV). Os números acima são só uma estimativa.";
        AppendLog("ℹ " + msg);
        if (TxtStrCompileStatus != null)
        {
            TxtStrCompileStatus.Text = "⚠ " + msg;
            TxtStrCompileStatus.Foreground = Tema.Pincel("#F9E2AF");
        }
    }

    /* ========================================================================
     * ESTADO E MANIPULADORES DA BARRA DE ESTILO E TÍTULOS FMV (ETAPA 3)
     * ======================================================================== */
    private readonly Ps1FmvTitleBarState _titleBarState = new();

    private void UpdateTitleBarUi()
    {
        var style = _titleBarState.Style;
        string displayText = Ps1FmvTitleBarService.FormatDisplayText(_titleBarState.Text, style.Casing);

        if (TitleBarFontFamilyBox != null && TitleBarFontFamilyBox.SelectedIndex != (int)style.FontFamily)
            TitleBarFontFamilyBox.SelectedIndex = (int)style.FontFamily;

        if (TitleBarFontSizeBox != null)
            TitleBarFontSizeBox.Text = style.FontSize.ToString(System.Globalization.CultureInfo.InvariantCulture);

        if (TitleBarInputBox != null && TitleBarInputBox.Text != _titleBarState.Text)
            TitleBarInputBox.Text = _titleBarState.Text;

        bool isBold = (style.StyleFlags & Ps1FmvTitleStyles.Bold) != 0;
        bool isItalic = (style.StyleFlags & Ps1FmvTitleStyles.Italic) != 0;
        bool isUnderline = (style.StyleFlags & Ps1FmvTitleStyles.Underline) != 0;
        bool isStrike = (style.StyleFlags & Ps1FmvTitleStyles.Strikethrough) != 0;
        bool isCustomCase = style.Casing != Ps1FmvTextCasing.Normal;

        if (BtnTitleStyleBold != null)
        {
            BtnTitleStyleBold.Background = Tema.Pincel(isBold ? "#89B4FA" : "#313244");
            BtnTitleStyleBold.Foreground = Tema.Pincel(isBold ? "#11111B" : "#CDD6F4");
        }
        if (BtnTitleStyleItalic != null)
        {
            BtnTitleStyleItalic.Background = Tema.Pincel(isItalic ? "#89B4FA" : "#313244");
            BtnTitleStyleItalic.Foreground = Tema.Pincel(isItalic ? "#11111B" : "#CDD6F4");
        }
        if (BtnTitleStyleUnderline != null)
        {
            BtnTitleStyleUnderline.Background = Tema.Pincel(isUnderline ? "#89B4FA" : "#313244");
            BtnTitleStyleUnderline.Foreground = Tema.Pincel(isUnderline ? "#11111B" : "#CDD6F4");
        }
        if (BtnTitleStyleStrike != null)
        {
            BtnTitleStyleStrike.Background = Tema.Pincel(isStrike ? "#89B4FA" : "#313244");
            BtnTitleStyleStrike.Foreground = Tema.Pincel(isStrike ? "#11111B" : "#CDD6F4");
        }
        if (BtnTitleStyleCasing != null)
        {
            BtnTitleStyleCasing.Background = Tema.Pincel(isCustomCase ? "#FAB387" : "#313244");
            BtnTitleStyleCasing.Foreground = Tema.Pincel(isCustomCase ? "#11111B" : "#CDD6F4");
        }

        Button?[] alignBtns = { BtnTitleAlignLeft, BtnTitleAlignCenter, BtnTitleAlignRight, BtnTitleAlignJustify };
        for (int i = 0; i < alignBtns.Length; i++)
        {
            if (alignBtns[i] == null) continue;
            bool sel = (i == (int)style.Alignment);
            alignBtns[i]!.Background = Tema.Pincel(sel ? "#A6E3A1" : "#313244");
            alignBtns[i]!.Foreground = Tema.Pincel(sel ? "#11111B" : "#CDD6F4");
        }

        bool hasShadow = (style.EffectFlags & Ps1FmvTitleEffects.Shadow) != 0;
        bool hasBorder = (style.EffectFlags & Ps1FmvTitleEffects.Border) != 0;
        bool hasGlow = (style.EffectFlags & Ps1FmvTitleEffects.Glow) != 0;
        bool hasAnim = (style.EffectFlags & Ps1FmvTitleEffects.AnimIn) != 0;

        if (BtnTitleEffectShadow != null)
        {
            BtnTitleEffectShadow.Background = Tema.Pincel(hasShadow ? "#F38BA8" : "#313244");
            BtnTitleEffectShadow.Foreground = Tema.Pincel(hasShadow ? "#11111B" : "#CDD6F4");
        }
        if (BtnTitleEffectBorder != null)
        {
            BtnTitleEffectBorder.Background = Tema.Pincel(hasBorder ? "#F38BA8" : "#313244");
            BtnTitleEffectBorder.Foreground = Tema.Pincel(hasBorder ? "#11111B" : "#CDD6F4");
        }
        if (BtnTitleEffectGlow != null)
        {
            BtnTitleEffectGlow.Background = Tema.Pincel(hasGlow ? "#F38BA8" : "#313244");
            BtnTitleEffectGlow.Foreground = Tema.Pincel(hasGlow ? "#11111B" : "#CDD6F4");
        }
        if (BtnTitleEffectAnim != null)
        {
            BtnTitleEffectAnim.Background = Tema.Pincel(hasAnim ? "#F38BA8" : "#313244");
            BtnTitleEffectAnim.Foreground = Tema.Pincel(hasAnim ? "#11111B" : "#CDD6F4");
        }

        if (TitlePreviewShadowText != null)
        {
            TitlePreviewShadowText.Text = displayText;
            TitlePreviewShadowText.FontSize = style.FontSize;
            TitlePreviewShadowText.IsVisible = hasShadow;
        }
        if (TitlePreviewBorderText != null)
        {
            TitlePreviewBorderText.Text = displayText;
            TitlePreviewBorderText.FontSize = style.FontSize;
            TitlePreviewBorderText.IsVisible = hasBorder;
        }
        if (TitlePreviewMainText != null)
        {
            TitlePreviewMainText.Text = displayText;
            TitlePreviewMainText.FontSize = style.FontSize;
            TitlePreviewMainText.Foreground = Tema.Pincel(style.TextColorHex);
            TitlePreviewMainText.FontWeight = isBold ? FontWeight.Bold : FontWeight.Normal;
            TitlePreviewMainText.FontStyle = isItalic ? FontStyle.Italic : FontStyle.Normal;
            TitlePreviewMainText.HorizontalAlignment = style.Alignment switch
            {
                Ps1FmvTextAlign.Left => Avalonia.Layout.HorizontalAlignment.Left,
                Ps1FmvTextAlign.Right => Avalonia.Layout.HorizontalAlignment.Right,
                _ => Avalonia.Layout.HorizontalAlignment.Center
            };
        }

        if (TitlePreviewHudText != null)
        {
            TitlePreviewHudText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Fonte: {0} | Tam: {1}pt | BGR555: 0x{2:X4} ({3}) | Alin: {4}",
                style.FontFamily, style.FontSize, style.TextColorBgr555, style.TextColorHex, style.Alignment);
        }
    }

    private void OnTitleBarFontChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (TitleBarFontFamilyBox != null && TitleBarFontFamilyBox.SelectedIndex >= 0)
        {
            _titleBarState.Style.FontFamily = (Ps1FmvFontFamily)TitleBarFontFamilyBox.SelectedIndex;
            UpdateTitleBarUi();
        }
    }

    private void OnTitleBarSizeMinusClick(object? sender, RoutedEventArgs e)
    {
        if (_titleBarState.Style.FontSize > 8)
        {
            _titleBarState.Style.FontSize -= 2;
            UpdateTitleBarUi();
        }
    }

    private void OnTitleBarSizePlusClick(object? sender, RoutedEventArgs e)
    {
        if (_titleBarState.Style.FontSize < 72)
        {
            _titleBarState.Style.FontSize += 2;
            UpdateTitleBarUi();
        }
    }

    private void OnTitleBarSizeTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (TitleBarFontSizeBox != null && int.TryParse(TitleBarFontSizeBox.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int sz))
        {
            _titleBarState.Style.FontSize = Math.Clamp(sz, 8, 72);
            UpdateTitleBarUi();
        }
    }

    private void ApplyTitleSwatch(string hex, byte r, byte g, byte b, int idx)
    {
        _titleBarState.SelectedSwatchIndex = idx;
        _titleBarState.Style.TextColorHex = hex;
        _titleBarState.Style.TextColorBgr555 = Ps1FmvTitleBarService.RgbToBgr555(r, g, b);
        UpdateTitleBarUi();
        UpdateStatus(string.Format(System.Globalization.CultureInfo.InvariantCulture, "🎨 Cor aplicada: {0} (BGR555: 0x{1:X4})", hex, _titleBarState.Style.TextColorBgr555), hex);
    }

    private void OnTitleSwatchWhiteClick(object? sender, RoutedEventArgs e) => ApplyTitleSwatch("#FFFFFF", 255, 255, 255, 0);
    private void OnTitleSwatchGoldClick(object? sender, RoutedEventArgs e) => ApplyTitleSwatch("#F9E2AF", 249, 226, 175, 1);
    private void OnTitleSwatchRedClick(object? sender, RoutedEventArgs e) => ApplyTitleSwatch("#F38BA8", 243, 139, 168, 2);
    private void OnTitleSwatchGreenClick(object? sender, RoutedEventArgs e) => ApplyTitleSwatch("#A6E3A1", 166, 227, 161, 3);
    private void OnTitleSwatchCyanClick(object? sender, RoutedEventArgs e) => ApplyTitleSwatch("#89DCEB", 137, 220, 235, 4);
    private void OnTitleSwatchBlueClick(object? sender, RoutedEventArgs e) => ApplyTitleSwatch("#89B4FA", 137, 180, 250, 5);
    private void OnTitleSwatchDarkClick(object? sender, RoutedEventArgs e) => ApplyTitleSwatch("#11111B", 17, 17, 27, 6);

    private void OnTitleStyleBoldClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.StyleFlags ^= Ps1FmvTitleStyles.Bold;
        UpdateTitleBarUi();
    }

    private void OnTitleStyleItalicClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.StyleFlags ^= Ps1FmvTitleStyles.Italic;
        UpdateTitleBarUi();
    }

    private void OnTitleStyleUnderlineClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.StyleFlags ^= Ps1FmvTitleStyles.Underline;
        UpdateTitleBarUi();
    }

    private void OnTitleStyleStrikeClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.StyleFlags ^= Ps1FmvTitleStyles.Strikethrough;
        UpdateTitleBarUi();
    }

    private void OnTitleStyleCasingClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.Casing = (Ps1FmvTextCasing)(((int)_titleBarState.Style.Casing + 1) % 3);
        UpdateTitleBarUi();
    }

    private void OnTitleAlignLeftClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.Alignment = Ps1FmvTextAlign.Left;
        UpdateTitleBarUi();
    }

    private void OnTitleAlignCenterClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.Alignment = Ps1FmvTextAlign.Center;
        UpdateTitleBarUi();
    }

    private void OnTitleAlignRightClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.Alignment = Ps1FmvTextAlign.Right;
        UpdateTitleBarUi();
    }

    private void OnTitleAlignJustifyClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.Alignment = Ps1FmvTextAlign.Justified;
        UpdateTitleBarUi();
    }

    private void OnTitleEffectShadowClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.EffectFlags ^= Ps1FmvTitleEffects.Shadow;
        UpdateTitleBarUi();
    }

    private void OnTitleEffectBorderClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.EffectFlags ^= Ps1FmvTitleEffects.Border;
        UpdateTitleBarUi();
    }

    private void OnTitleEffectGlowClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.EffectFlags ^= Ps1FmvTitleEffects.Glow;
        UpdateTitleBarUi();
    }

    private void OnTitleEffectAnimClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.EffectFlags ^= Ps1FmvTitleEffects.AnimIn;
        UpdateTitleBarUi();
    }

    private void OnTitleBarInputTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (TitleBarInputBox != null)
        {
            _titleBarState.Text = TitleBarInputBox.Text ?? string.Empty;
            UpdateTitleBarUi();
        }
    }

    private void OnTitlePosTopClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.PosY = 45;
        UpdateTitleBarUi();
        UpdateStatus("📌 Posição vertical definida no Topo (Y=45).", "#CDD6F4");
    }

    private void OnTitlePosCenterClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.PosY = 120;
        UpdateTitleBarUi();
        UpdateStatus("📌 Posição vertical definida no Centro (Y=120).", "#CDD6F4");
    }

    private void OnTitlePosBottomClick(object? sender, RoutedEventArgs e)
    {
        _titleBarState.Style.PosY = 195;
        UpdateTitleBarUi();
        UpdateStatus("📌 Posição vertical definida na Base (Y=195).", "#CDD6F4");
    }

    /* ========================================================================
     * ESTADO E MANIPULADORES DA LINHA DO TEMPO MULTITRACK (ETAPA 2)
     * ======================================================================== */
    private static readonly string[] s_fmvMediaPatterns = ["*.str", "*.tim", "*.vag", "*.xa", "*.wav", "*.png", "*.bmp", "*.mp4", "*.avi"];
    private static readonly string[] s_allFilesPatterns = ["*.*"];
    private readonly List<Ps1FmvTimelineClip> _fmvTimelineClips = Ps1FmvTimelineService.CreateDefaultClips();
    private float _timelinePlayheadSec;
    private bool _isTimelinePlaying;
    private DispatcherTimer? _timelinePlayTimer;
    private float _timelineZoom = 1.0f;
    private Ps1FmvTimelineClip? _selectedTimelineClip;

    private void InitTimelinePlayback()
    {
        if (_timelinePlayTimer == null)
        {
            _timelinePlayTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(50)
            };
            _timelinePlayTimer.Tick += (s, e) =>
            {
                if (!_isTimelinePlaying) return;
                _timelinePlayheadSec += 0.05f;
                float total = Ps1FmvTimelineService.CalculateTotalDuration(_fmvTimelineClips);
                if (_timelinePlayheadSec >= total)
                {
                    _timelinePlayheadSec = 0.0f;
                    _isTimelinePlaying = false;
                    _timelinePlayTimer.Stop();
                    if (BtnTimelinePlayPause != null) BtnTimelinePlayPause.Content = "▶ Play";
                }
                UpdateTimelinePlayheadText();
            };
        }
    }

    private void UpdateTimelinePlayheadText()
    {
        float total = Ps1FmvTimelineService.CalculateTotalDuration(_fmvTimelineClips);
        int curMin = (int)(_timelinePlayheadSec / 60.0f);
        float curSec = _timelinePlayheadSec % 60.0f;
        int totMin = (int)(total / 60.0f);
        float totSec = total % 60.0f;
        if (TimelinePlayheadText != null)
        {
            TimelinePlayheadText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0:D2}:{1:00.00} / {2:D2}:{3:00.00}", curMin, curSec, totMin, totSec);
        }
    }

    private void UpdateTimelineUi()
    {
        InitTimelinePlayback();
        UpdateTimelinePlayheadText();
        if (_selectedTimelineClip == null && _fmvTimelineClips.Count > 0)
        {
            _selectedTimelineClip = _fmvTimelineClips[0];
        }
        if (_selectedTimelineClip != null)
        {
            if (TimelineClipNameBox != null) TimelineClipNameBox.Text = _selectedTimelineClip.Name;
            if (TimelineClipStartBox != null) TimelineClipStartBox.Text = _selectedTimelineClip.StartTimeSec.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
            if (TimelineClipDurationBox != null) TimelineClipDurationBox.Text = _selectedTimelineClip.DurationSec.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
            if (TimelineClipTransBox != null) TimelineClipTransBox.SelectedIndex = (int)_selectedTimelineClip.TransitionSync.Type;
        }
    }

    private void OnTimelinePlayPauseClick(object? sender, RoutedEventArgs e)
    {
        InitTimelinePlayback();
        _isTimelinePlaying = !_isTimelinePlaying;
        if (_isTimelinePlaying)
        {
            _timelinePlayTimer?.Start();
            if (BtnTimelinePlayPause != null) BtnTimelinePlayPause.Content = "⏸ Pause";
            UpdateStatus("🎬 Reproduzindo linha do tempo FMV...", "#89B4FA");
        }
        else
        {
            _timelinePlayTimer?.Stop();
            if (BtnTimelinePlayPause != null) BtnTimelinePlayPause.Content = "▶ Play";
            UpdateStatus("⏸ Linha do tempo FMV pausada.", "#CDD6F4");
        }
    }

    private void OnTimelineResetClick(object? sender, RoutedEventArgs e)
    {
        _isTimelinePlaying = false;
        _timelinePlayTimer?.Stop();
        _timelinePlayheadSec = 0.0f;
        if (BtnTimelinePlayPause != null) BtnTimelinePlayPause.Content = "▶ Play";
        UpdateTimelinePlayheadText();
        UpdateStatus("⏹ Agulha de reprodução reiniciada para 00:00.00.", "#CDD6F4");
    }

    private void OnTimelineSplitClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedTimelineClip == null && _fmvTimelineClips.Count > 0)
        {
            _selectedTimelineClip = _fmvTimelineClips[0];
        }
        if (_selectedTimelineClip != null)
        {
            float splitPoint = _timelinePlayheadSec > _selectedTimelineClip.StartTimeSec
                ? _timelinePlayheadSec
                : _selectedTimelineClip.StartTimeSec + (_selectedTimelineClip.DurationSec / 2.0f);
            if (Ps1FmvTimelineService.SplitClip(_fmvTimelineClips, _selectedTimelineClip.Id, splitPoint, out uint newId))
            {
                UpdateTimelineUi();
                UpdateStatus($"✂ Clipe '{_selectedTimelineClip.Name}' dividido no ponto {splitPoint:F1}s (Novo ID: {newId}).", "#FAB387");
            }
            else
            {
                UpdateStatus("⚠️ Posição inválida para corte (mínimo de 0.2s das bordas do clipe).", "#F38BA8");
            }
        }
    }

    private void OnTimelineZoomInClick(object? sender, RoutedEventArgs e)
    {
        _timelineZoom = Math.Min(3.0f, _timelineZoom + 0.25f);
        UpdateStatus($"🔍 Zoom da linha de tempo: {_timelineZoom:F2}x", "#89B4FA");
    }

    private void OnTimelineZoomOutClick(object? sender, RoutedEventArgs e)
    {
        _timelineZoom = Math.Max(0.5f, _timelineZoom - 0.25f);
        UpdateStatus($"🔍 Zoom da linha de tempo: {_timelineZoom:F2}x", "#89B4FA");
    }

    private void OnTimelineAddClipClick(object? sender, RoutedEventArgs e)
    {
        uint maxId = _fmvTimelineClips.Count > 0 ? _fmvTimelineClips.Max(c => c.Id) : 0;
        float total = Ps1FmvTimelineService.CalculateTotalDuration(_fmvTimelineClips);
        var newClip = new Ps1FmvTimelineClip
        {
            Id = maxId + 1,
            Name = $"NOVO_CLIPE_{maxId + 1}",
            FilePath = "assets/media/clip.str",
            Track = Ps1FmvTrackType.VideoMdec,
            MediaType = Ps1FmvMediaType.VideoMdec,
            StartTimeSec = Math.Min(total - 5.0f, _timelinePlayheadSec),
            DurationSec = 5.0f,
            ColorHex = "#3B82F6"
        };
        _fmvTimelineClips.Add(newClip);
        _selectedTimelineClip = newClip;
        UpdateTimelineUi();
        UpdateStatus($"➕ Novo clipe '{newClip.Name}' adicionado na Faixa 1.", "#A6E3A1");
    }

    private async void OnTimelineImportMediaClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider != null)
            {
                var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Selecionar Mídia para Importação FMV (Vídeo, Imagem, Áudio)",
                    AllowMultiple = false,
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("Formatos Multimídia PS1")
                        {
                            Patterns = s_fmvMediaPatterns
                        },
                        new FilePickerFileType("Todos os Arquivos")
                        {
                            Patterns = s_allFilesPatterns
                        }
                    }
                });

                if (files != null && files.Count > 0)
                {
                    string selectedPath = files[0].Path.LocalPath;
                    string fileName = System.IO.Path.GetFileName(selectedPath);
                    string ext = System.IO.Path.GetExtension(selectedPath).ToLowerInvariant();
                    Ps1FmvTrackType track = Ps1FmvTrackType.VideoMdec;
                    Ps1FmvMediaType mediaType = Ps1FmvMediaType.VideoMdec;
                    string color = "#3B82F6";

                    if (ext == ".wav" || ext == ".xa" || ext == ".vag")
                    {
                        track = Ps1FmvTrackType.AudioXaForm2;
                        mediaType = Ps1FmvMediaType.AudioXa;
                        color = "#A855F7";
                    }
                    else if (ext == ".png" || ext == ".bmp" || ext == ".tim")
                    {
                        track = Ps1FmvTrackType.TitlesSubtitles;
                        mediaType = Ps1FmvMediaType.ImageStill;
                        color = "#10B981";
                    }

                    uint maxId = _fmvTimelineClips.Count > 0 ? _fmvTimelineClips.Max(c => c.Id) : 0;
                    var importedClip = new Ps1FmvTimelineClip
                    {
                        Id = maxId + 1,
                        Name = fileName,
                        FilePath = selectedPath,
                        Track = track,
                        MediaType = mediaType,
                        StartTimeSec = _timelinePlayheadSec,
                        DurationSec = 10.0f,
                        ColorHex = color
                    };
                    _fmvTimelineClips.Add(importedClip);
                    _selectedTimelineClip = importedClip;
                    UpdateTimelineUi();
                    UpdateStatus($"📁 Mídia importada: '{fileName}' ({track})", "#A6E3A1");
                }
            }
        }
        catch (Exception ex)
        {
            UpdateStatus($"⚠️ Erro ao importar mídia: {ex.Message}", "#F38BA8");
        }
    }

    private void OnTimelineSaveClipClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedTimelineClip != null)
        {
            if (TimelineClipNameBox != null) _selectedTimelineClip.Name = TimelineClipNameBox.Text ?? _selectedTimelineClip.Name;
            if (TimelineClipStartBox != null && float.TryParse(TimelineClipStartBox.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float st))
            {
                _selectedTimelineClip.StartTimeSec = Math.Max(0.0f, st);
            }
            if (TimelineClipDurationBox != null && float.TryParse(TimelineClipDurationBox.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float dur))
            {
                _selectedTimelineClip.DurationSec = Math.Max(0.5f, dur);
            }
            if (TimelineClipTransBox != null && TimelineClipTransBox.SelectedIndex >= 0)
            {
                _selectedTimelineClip.TransitionSync.Type = (Ps1FmvTransitionType)TimelineClipTransBox.SelectedIndex;
            }
            UpdateTimelineUi();
            UpdateStatus($"Clipe '{_selectedTimelineClip.Name}' atualizado na linha do tempo (em memória).", "#A6E3A1");
        }
    }

    private void OnTimelineDeleteClipClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedTimelineClip != null)
        {
            string name = _selectedTimelineClip.Name;
            _fmvTimelineClips.Remove(_selectedTimelineClip);
            _selectedTimelineClip = _fmvTimelineClips.Count > 0 ? _fmvTimelineClips[0] : null;
            UpdateTimelineUi();
            UpdateStatus($"🗑️ Clipe '{name}' excluído da linha do tempo.", "#F38BA8");
        }
    }

    private void SelectFmvProfile(FmvCompressionProfile profile)
    {
        _fmvBudgetConfig.Profile = profile;
        Button?[] btns = { BtnFmvProfileEcon, BtnFmvProfileStd, BtnFmvProfileHigh, BtnFmvProfileCinema };
        for (int i = 0; i < btns.Length; i++)
        {
            if (btns[i] == null) continue;
            bool isSel = (i == (int)profile);
            btns[i]!.Background = Tema.Pincel(isSel ? "#89B4FA" : "#313244");
            btns[i]!.Foreground = Tema.Pincel(isSel ? "#11111B" : "#CDD6F4");
            btns[i]!.FontWeight = isSel ? FontWeight.Bold : FontWeight.Normal;
        }
        UpdateFmvBudgetUi();
    }

    private void OnFmvProfileEconClick(object? sender, RoutedEventArgs e) => SelectFmvProfile(FmvCompressionProfile.Economy);
    private void OnFmvProfileStdClick(object? sender, RoutedEventArgs e) => SelectFmvProfile(FmvCompressionProfile.Standard);
    private void OnFmvProfileHighClick(object? sender, RoutedEventArgs e) => SelectFmvProfile(FmvCompressionProfile.High);
    private void OnFmvProfileCinemaClick(object? sender, RoutedEventArgs e) => SelectFmvProfile(FmvCompressionProfile.SquareCinema);

    private void OnFmvResolutionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (FmvResolutionBox != null && FmvResolutionBox.SelectedIndex >= 0)
        {
            _fmvBudgetConfig.Resolution = (FmvResolution)FmvResolutionBox.SelectedIndex;
            UpdateFmvBudgetUi();
        }
    }

    private void OnFmvAudioModeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (FmvAudioModeBox != null && FmvAudioModeBox.SelectedIndex >= 0)
        {
            _fmvBudgetConfig.AudioMode = (FmvAudioMode)FmvAudioModeBox.SelectedIndex;
            UpdateFmvBudgetUi();
        }
    }

    private void OnFmvDurationTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (FmvDurationBox != null && float.TryParse(FmvDurationBox.Text, out float dur) && dur > 0)
        {
            _fmvBudgetConfig.DurationSec = dur;
            UpdateFmvBudgetUi();
        }
    }

    private void OnFmvSub60sClick(object? sender, RoutedEventArgs e) => AdjustFmvDuration(-60);
    private void OnFmvSub10sClick(object? sender, RoutedEventArgs e) => AdjustFmvDuration(-10);
    private void OnFmvAdd10sClick(object? sender, RoutedEventArgs e) => AdjustFmvDuration(10);
    private void OnFmvAdd60sClick(object? sender, RoutedEventArgs e) => AdjustFmvDuration(60);

    private void AdjustFmvDuration(float delta)
    {
        _fmvBudgetConfig.DurationSec = Math.Max(5.0f, _fmvBudgetConfig.DurationSec + delta);
        if (FmvDurationBox != null) FmvDurationBox.Text = ((int)_fmvBudgetConfig.DurationSec).ToString(System.Globalization.CultureInfo.InvariantCulture);
        UpdateFmvBudgetUi();
    }

    private void OnFmvRecalculateClick(object? sender, RoutedEventArgs e) => UpdateFmvBudgetUi();

    private void ApplyHistoricalBenchmark(int index)
    {
        var benchmarks = Ps1FmvBudgetService.GetHistoricalBenchmarks();
        if (index < 0 || index >= benchmarks.Count) return;
        var b = benchmarks[index];
        _fmvBudgetConfig.Profile = b.Profile;
        _fmvBudgetConfig.Resolution = b.Resolution;
        _fmvBudgetConfig.AudioMode = b.AudioMode;
        _fmvBudgetConfig.DurationSec = b.AvgMinutesPerDisc * 60.0f;

        if (FmvResolutionBox != null) FmvResolutionBox.SelectedIndex = (int)b.Resolution;
        if (FmvAudioModeBox != null) FmvAudioModeBox.SelectedIndex = (int)b.AudioMode;
        if (FmvDurationBox != null) FmvDurationBox.Text = ((int)_fmvBudgetConfig.DurationSec).ToString(System.Globalization.CultureInfo.InvariantCulture);

        SelectFmvProfile(b.Profile);
        OnIntroSubTabBudgetClick(null, new RoutedEventArgs());
        UpdateStatus($"🏆 Benchmark aplicado: {b.Title} ({b.AvgRateKbs} KB/s, {b.ResolutionStr}).", "#A6E3A1");
    }

    private void OnApplyBenchmarkFf7Click(object? sender, RoutedEventArgs e) => ApplyHistoricalBenchmark(0);
    private void OnApplyBenchmarkFf8Click(object? sender, RoutedEventArgs e) => ApplyHistoricalBenchmark(1);
    private void OnApplyBenchmarkXenoClick(object? sender, RoutedEventArgs e) => ApplyHistoricalBenchmark(2);
    private void OnApplyBenchmarkRe2Click(object? sender, RoutedEventArgs e) => ApplyHistoricalBenchmark(3);
    private void OnApplyBenchmarkSilentHillClick(object? sender, RoutedEventArgs e) => ApplyHistoricalBenchmark(4);

    private void UpdateFmvBudgetUi()
    {
        _fmvBudgetCalc = Ps1FmvBudgetService.Calculate(_fmvBudgetConfig);
        if (_fmvBudgetCalc == null) return;

        if (FmvRateInfoText != null)
        {
            FmvRateInfoText.Text = $"Taxa Total: {_fmvBudgetCalc.DriveReadRateKbs:F1} KB/s ({_fmvBudgetCalc.DriveReadRateKbps:F0} kbps) [Vídeo: {_fmvBudgetCalc.VideoDataRateKbs:F1}K | Áudio: {_fmvBudgetCalc.AudioDataRateKbs:F1}K]";
        }

        if (FmvBandwidthBar != null)
        {
            FmvBandwidthBar.Value = Math.Min(348.6, _fmvBudgetCalc.DriveReadRateKbs);
            string barColor = _fmvBudgetCalc.IsBandwidthSafe ? "#A6E3A1" : (_fmvBudgetCalc.DriveReadRateKbs <= 348.6f ? "#F9E2AF" : "#F38BA8");
            FmvBandwidthBar.Foreground = Tema.Pincel(barColor);
        }

        if (FmvSentinelBadge != null && FmvSentinelText != null)
        {
            if (_fmvBudgetCalc.IsBandwidthSafe)
            {
                FmvSentinelBadge.Background = Tema.Pincel("#233C2D");
                FmvSentinelBadge.BorderBrush = Tema.Pincel("#A6E3A1");
                FmvSentinelText.Text = "✔ Estimativa abaixo de 300 KB/s: cabe na leitura do CD 2x";
                FmvSentinelText.Foreground = Tema.Pincel("#A6E3A1");
            }
            else
            {
                FmvSentinelBadge.Background = Tema.Pincel("#461E28");
                FmvSentinelBadge.BorderBrush = Tema.Pincel("#F38BA8");
                FmvSentinelText.Text = "⚠ Estimativa acima de 300 KB/s: o CD 2x pode não acompanhar (o vídeo trava)";
                FmvSentinelText.Foreground = Tema.Pincel("#F38BA8");
            }
        }

        if (FmvDiscUsageText != null)
        {
            FmvDiscUsageText.Text = $"Vídeo STR: {_fmvBudgetCalc.CdUsedForFmvMb:F2} MB | Espaço Livre: {_fmvBudgetCalc.CdRemainingCapacityMb:F2} MB";
        }

        if (FmvDiscProgressBar != null)
        {
            FmvDiscProgressBar.Maximum = Math.Max(1.0, _fmvBudgetCalc.CdMaxFmvAllowanceMb);
            FmvDiscProgressBar.Value = Math.Min(FmvDiscProgressBar.Maximum, _fmvBudgetCalc.CdUsedForFmvMb);
            FmvDiscProgressBar.Foreground = Tema.Pincel(_fmvBudgetCalc.IsDiscOverflow ? "#F38BA8" : "#FAB387");
        }

        if (FmvSectorsFramesText != null)
        {
            FmvSectorsFramesText.Text = $"Setores Form 2 (2324 B): {_fmvBudgetCalc.TotalSectorsCount} | Quadros MDEC: {_fmvBudgetCalc.TotalFramesCount} (~{_fmvBudgetCalc.BytesPerFrameAvg:F0} B/quadro)";
        }

        if (FmvDiscStatusText != null)
        {
            if (_fmvBudgetCalc.IsDiscOverflow)
            {
                FmvDiscStatusText.Text = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"⚠ Estimativa acima do espaço para vídeo ({_fmvBudgetCalc.CdMaxFmvAllowanceMb:F0} MB: o disco menos os outros arquivos)");
                FmvDiscStatusText.Foreground = Tema.Pincel("#F38BA8");
            }
            else
            {
                FmvDiscStatusText.Text = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"✔ Estimativa dentro do espaço para vídeo ({_fmvBudgetCalc.CdMaxFmvAllowanceMb:F0} MB: o disco menos os outros arquivos)");
                FmvDiscStatusText.Foreground = Tema.Pincel("#A6E3A1");
            }
        }
    }

    /// <summary>Modelo "vídeo do estúdio": o vídeo e o texto são do projeto (nada da abertura da Sony; ver a auditoria de material).</summary>
    private void OnIntroPresetStudioVideoClick(object? sender, RoutedEventArgs e)
    {
        if (DirectorIntroAssetTypeBox != null) DirectorIntroAssetTypeBox.SelectedIndex = 0; // STR
        if (DirectorIntroAssetPathBox != null) DirectorIntroAssetPathBox.Text = "assets/movies/estudio_logo.str";
        if (DirectorIntroAudioTypeBox != null) DirectorIntroAudioTypeBox.SelectedIndex = 0; // None
        if (DirectorIntroAudioPathBox != null) DirectorIntroAudioPathBox.Text = string.Empty;
        if (DirectorIntroLegalTextBox != null) DirectorIntroLegalTextBox.Text = "UM JOGO DO MEU ESTUDIO";
        if (DirectorIntroFadeInBox != null) DirectorIntroFadeInBox.Text = "15";
        if (DirectorIntroHoldBox != null) DirectorIntroHoldBox.Text = "180";
        if (DirectorIntroFadeOutBox != null) DirectorIntroFadeOutBox.Text = "15";
        if (DirectorIntroSkipCheckBox != null) DirectorIntroSkipCheckBox.IsChecked = false;
        SyncIntroVisuals();
    }

    private void OnIntroPresetStudioClick(object? sender, RoutedEventArgs e)
    {
        if (DirectorIntroAssetTypeBox != null) DirectorIntroAssetTypeBox.SelectedIndex = 1; // TIM
        if (DirectorIntroAssetPathBox != null) DirectorIntroAssetPathBox.Text = "assets/textures/studio_splash.tim";
        if (DirectorIntroAudioTypeBox != null) DirectorIntroAudioTypeBox.SelectedIndex = 1; // VAG
        if (DirectorIntroAudioPathBox != null) DirectorIntroAudioPathBox.Text = "assets/audio/studio_jingle.vag";
        if (DirectorIntroLegalTextBox != null) DirectorIntroLegalTextBox.Text = "Produced by Independent Studio";
        if (DirectorIntroFadeInBox != null) DirectorIntroFadeInBox.Text = "30";
        if (DirectorIntroHoldBox != null) DirectorIntroHoldBox.Text = "120";
        if (DirectorIntroFadeOutBox != null) DirectorIntroFadeOutBox.Text = "30";
        if (DirectorIntroSkipCheckBox != null) DirectorIntroSkipCheckBox.IsChecked = true;
        SyncIntroVisuals();
    }

    private void OnIntroPresetLogo3DClick(object? sender, RoutedEventArgs e)
    {
        if (DirectorIntroAssetTypeBox != null) DirectorIntroAssetTypeBox.SelectedIndex = 2; // TMD
        if (DirectorIntroAssetPathBox != null) DirectorIntroAssetPathBox.Text = "assets/models/logo_3d.tmd";
        if (DirectorIntroAudioTypeBox != null) DirectorIntroAudioTypeBox.SelectedIndex = 2; // CDDA
        if (DirectorIntroAudioPathBox != null) DirectorIntroAudioPathBox.Text = "Track 02 (CD-DA)";
        if (DirectorIntroLegalTextBox != null) DirectorIntroLegalTextBox.Text = "PSn00bSDK Clean-Room Engine 3D";
        if (DirectorIntroFadeInBox != null) DirectorIntroFadeInBox.Text = "20";
        if (DirectorIntroHoldBox != null) DirectorIntroHoldBox.Text = "140";
        if (DirectorIntroFadeOutBox != null) DirectorIntroFadeOutBox.Text = "20";
        if (DirectorIntroSkipCheckBox != null) DirectorIntroSkipCheckBox.IsChecked = true;
        SyncIntroVisuals();
    }

    private void OnIntroPresetLegalClick(object? sender, RoutedEventArgs e)
    {
        if (DirectorIntroAssetTypeBox != null) DirectorIntroAssetTypeBox.SelectedIndex = 1; // TIM
        if (DirectorIntroAssetPathBox != null) DirectorIntroAssetPathBox.Text = "assets/textures/health_warning.tim";
        if (DirectorIntroAudioTypeBox != null) DirectorIntroAudioTypeBox.SelectedIndex = 0; // None
        if (DirectorIntroAudioPathBox != null) DirectorIntroAudioPathBox.Text = string.Empty;
        if (DirectorIntroLegalTextBox != null) DirectorIntroLegalTextBox.Text = "PHOTOSENSITIVE SEIZURE WARNING: READ BEFORE PLAYING";
        if (DirectorIntroFadeInBox != null) DirectorIntroFadeInBox.Text = "45";
        if (DirectorIntroHoldBox != null) DirectorIntroHoldBox.Text = "240";
        if (DirectorIntroFadeOutBox != null) DirectorIntroFadeOutBox.Text = "45";
        if (DirectorIntroSkipCheckBox != null) DirectorIntroSkipCheckBox.IsChecked = false;
        SyncIntroVisuals();
    }

    private void OnIntroAssetTypeChanged(object? sender, SelectionChangedEventArgs e)
    {
        SyncIntroVisuals();
    }

    private void OnIntroAudioTypeChanged(object? sender, SelectionChangedEventArgs e)
    {
        SyncIntroVisuals();
    }

    private void OnIntroTimingChanged(object? sender, TextChangedEventArgs e)
    {
        if (int.TryParse(DirectorIntroFadeInBox?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int fi))
            _introFadeInFrames = Math.Max(0, fi);
        if (int.TryParse(DirectorIntroHoldBox?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int hd))
            _introHoldFrames = Math.Max(0, hd);
        if (int.TryParse(DirectorIntroFadeOutBox?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int fo))
            _introFadeOutFrames = Math.Max(0, fo);
    }

    private void OnIntroAssetPathChanged(object? sender, TextChangedEventArgs e) => SyncIntroVisuals();

    /// <summary>
    /// 📂 Escolher (24/10): a imagem pela janela de arquivos; o vídeo pela lista dos vídeos da aba 🎬 Vídeos (o vídeo da
    /// abertura é um deles, já convertido para o PS1 lá; aqui vai o nome curto).
    /// </summary>
    private async void OnIntroAssetPickClick(object? sender, RoutedEventArgs e)
    {
        if (DirectorIntroAssetPathBox == null || DirectorIntroAssetTypeBox == null) return;
        if (DirectorIntroAssetTypeBox.SelectedIndex == 0)
        {
            if (VideosData.Videos.Count == 0)
            {
                UpdateStatus("Nenhum vídeo na aba 🎬 Vídeos: importe e converta o vídeo lá; depois escolha aqui.", "#F9E2AF");
                return;
            }
            var menu = new ContextMenu
            {
                ItemsSource = VideosData.Videos.Select(v =>
                {
                    var item = new MenuItem { Header = $"{v.Id}: {v.Name}" };
                    item.Click += (_, _) => DirectorIntroAssetPathBox.Text = v.Id;
                    return item;
                }).ToList(),
            };
            menu.Open(sender as Control ?? DirectorIntroAssetPathBox);
            return;
        }
        var top = TopLevel.GetTopLevel(this);
        if (top?.StorageProvider == null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Imagem da abertura (PNG, BMP ou JPG)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Imagens") { Patterns = ["*.png", "*.bmp", "*.jpg", "*.jpeg"] }],
        });
        if (files.Count > 0) DirectorIntroAssetPathBox.Text = files[0].Path.LocalPath;
    }

    /// <summary>O arquivo da imagem da abertura (o caminho como está ou dentro do projeto), ou null.</summary>
    private static string? IntroImageFile(string asset)
    {
        if (asset.Length == 0 || asset == Ps1Engine.Core.World.SplashImage.GeneratedLogo) return null;
        if (File.Exists(asset)) return asset;
        string? dir = ProjectContext.ProjectDir;
        return dir != null && File.Exists(Path.Combine(dir, asset)) ? Path.Combine(dir, asset) : null;
    }

    private void SyncIntroVisuals()
    {
        string asset = DirectorIntroAssetPathBox?.Text?.Trim() ?? string.Empty;
        int type = DirectorIntroAssetTypeBox?.SelectedIndex ?? 1;
        if (DirectorCrtAssetLabel != null)
        {
            DirectorCrtAssetLabel.Text = type == 0 && asset.Length > 0 && VideosData.Videos.All(v => !string.Equals(v.Id, asset, StringComparison.OrdinalIgnoreCase))
                ? $"'{asset}' não é um vídeo da aba Vídeos (use 📂 Escolher)"
                : asset;
        }
        if (DirectorCrtAssetIcon != null)
        {
            DirectorCrtAssetIcon.Text = type switch
            {
                0 => "🎬 VÍDEO: toca no jogo (a prévia do vídeo fica na aba Vídeos)",
                1 => "🖼️ IMAGEM (abertura do estúdio)",
                _ => "🎬 ABERTURA"
            };
        }
        // a imagem de verdade no monitor (aparece e some com os tempos do Play); o logo gerado e o vídeo ficam no cartão
        string? img = type == 1 ? IntroImageFile(asset) : null;
        Avalonia.Media.Imaging.Bitmap? bmp = null;
        if (img != null)
        {
            try
            {
                bmp = new Avalonia.Media.Imaging.Bitmap(img);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or NotSupportedException)
            {
                bmp = null;
                if (DirectorCrtAssetLabel != null) DirectorCrtAssetLabel.Text = "não deu para abrir a imagem: " + ex.Message;
            }
        }
        if (DirectorCrtImage != null)
        {
            DirectorCrtImage.Source = bmp;
            DirectorCrtImage.IsVisible = bmp != null;
        }
        if (DirectorCrtAssetCard != null) DirectorCrtAssetCard.IsVisible = bmp == null;
        if (DirectorCrtLegalText != null && DirectorIntroLegalTextBox != null)
        {
            DirectorCrtLegalText.Text = DirectorIntroLegalTextBox.Text;
        }
        _directorIntroPlaybackFrame = 0;
    }

    private void OnIntroPlayClick(object? sender, RoutedEventArgs e)
    {
        _directorIntroIsPlaying = true;
        if (BtnIntroPlay != null) BtnIntroPlay.Background = Tema.Pincel("#A6E3A1");
        if (BtnIntroPause != null) BtnIntroPause.Background = Tema.Pincel("#313244");
    }

    private void OnIntroPauseClick(object? sender, RoutedEventArgs e)
    {
        _directorIntroIsPlaying = false;
        if (BtnIntroPlay != null) BtnIntroPlay.Background = Tema.Pincel("#313244");
        if (BtnIntroPause != null) BtnIntroPause.Background = Tema.Pincel("#F9E2AF");
    }

    private void OnIntroResetClick(object? sender, RoutedEventArgs e)
    {
        _directorIntroPlaybackFrame = 0;
    }

    private void OnDirectorIntroTimerTick(object? sender, EventArgs e)
    {
        if (!_directorIntroIsPlaying) return;

        int total = _introFadeInFrames + _introHoldFrames + _introFadeOutFrames;
        if (total <= 0) total = 180;

        _directorIntroPlaybackFrame++;
        if (_directorIntroPlaybackFrame > total)
        {
            _directorIntroPlaybackFrame = 0;
        }

        double alpha = 1.0;
        string phase = "EXIBIÇÃO";

        if (_directorIntroPlaybackFrame < _introFadeInFrames && _introFadeInFrames > 0)
        {
            alpha = (double)_directorIntroPlaybackFrame / _introFadeInFrames;
            phase = "FADE-IN";
        }
        else if (_directorIntroPlaybackFrame < _introFadeInFrames + _introHoldFrames)
        {
            alpha = 1.0;
            phase = "EXIBIÇÃO (HOLD)";
        }
        else if (_introFadeOutFrames > 0)
        {
            int fadeOutStep = _directorIntroPlaybackFrame - (_introFadeInFrames + _introHoldFrames);
            alpha = Math.Max(0.0, 1.0 - ((double)fadeOutStep / _introFadeOutFrames));
            phase = "FADE-OUT";
        }

        if (DirectorCrtScreenSurface != null)
        {
            DirectorCrtScreenSurface.Opacity = alpha;
        }

        if (DirectorCrtPhaseStatus != null)
        {
            DirectorCrtPhaseStatus.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Fase: {0} | Frame: {1} / {2} ({3:P0})", phase, _directorIntroPlaybackFrame, total, (double)_directorIntroPlaybackFrame / total);
        }
    }

    private void OnExportIntroCSourceClick(object? sender, RoutedEventArgs e) => SaveIntroToFlow();

    /// <summary>
    /// Submódulo 1 → roteiro do jogo (game_flow.json), que o jogo toca depois do logo da BIOS: "Vídeo" escolhe o vídeo de
    /// abertura (aba Vídeos); "Imagem" converte PNG/BMP/JPG (ou o logo gerado) numa TIM de 16 bits em assets/splash,
    /// mostrada com o texto legal, aparecendo, ficando e sumindo nos quadros dados. Som: um espaço da aba Sons ou uma
    /// faixa de música do CD. Recusa o que o jogo não sabe tocar, explicando.
    /// </summary>
    internal bool SaveIntroToFlow()
    {
        string asset = DirectorIntroAssetPathBox?.Text?.Trim() ?? string.Empty;
        string audio = DirectorIntroAudioPathBox?.Text?.Trim() ?? string.Empty;
        string legal = DirectorIntroLegalTextBox?.Text ?? string.Empty;
        int assetType = DirectorIntroAssetTypeBox?.SelectedIndex ?? 1;
        int audioType = DirectorIntroAudioTypeBox?.SelectedIndex ?? 0;
        GameFlowDef next = GameFlow.Clone();
        string? why = null;
        if (assetType == 0)
        {
            // vídeo: o nome curto de um vídeo da aba Vídeos; a imagem sai
            if (asset.Length > 0 && VideosData.Videos.All(v => !string.Equals(v.Id, asset, StringComparison.OrdinalIgnoreCase))) why = $"o vídeo '{asset}' não existe na aba Vídeos";
            next.IntroVideo = asset.ToUpperInvariant();
            next.SplashImage = string.Empty;
        }
        else if (asset.Length == 0)
        {
            next.SplashImage = string.Empty;
        }
        else if (ProjectContext.ProjectDir is { } dir)
        {
            try
            {
                next.SplashImage = asset == Ps1Engine.Core.World.SplashImage.GeneratedLogo ? asset : ImportSplashImage(dir, asset);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException)
            {
                why = ex.Message;
            }
        }
        next.SplashLines = [.. legal.Replace("\r", string.Empty, StringComparison.Ordinal).Split(['|', '\n']).Select(x => x.Trim()).Where(x => x.Length > 0)];
        next.SplashFadeIn = _introFadeInFrames;
        next.SplashHold = _introHoldFrames;
        next.SplashFadeOut = _introFadeOutFrames;
        next.SplashSkippable = DirectorIntroSkipCheckBox?.IsChecked ?? true;
        next.SplashSound = string.Empty;
        next.SplashTrack = 0;
        if (audioType == 1) next.SplashSound = audio.ToUpperInvariant();
        else if (audioType == 2)
        {
            if (int.TryParse(audio, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int track)) next.SplashTrack = track;
            else why ??= "a faixa de música do CD é um número (2 em diante)";
        }
        if (why != null)
        {
            UpdateStatus("✖ Abertura: " + why + ".", "#F38BA8");
            if (DirectorIntroExportFeedback != null) DirectorIntroExportFeedback.Text = "✖ " + why;
            return false;
        }
        if (!SaveGameFlow(next, "abertura do estúdio")) return false;
        if (DirectorIntroExportFeedback != null)
        {
            DirectorIntroExportFeedback.Text = next.HasSplash || next.IntroVideo.Length > 0
                ? "✔ Salvo no roteiro (game_flow.json): toca depois do logo da BIOS, antes da tela de início."
                : "✔ Salvo: sem abertura do estúdio.";
        }
        RefreshVideosTab();
        return true;
    }

    /// <summary>PNG/BMP/JPG (ou uma TIM de 16 bits) → assets/splash/&lt;nome&gt;.tim, reduzida para caber em 320x240.</summary>
    private static string ImportSplashImage(string projectDir, string path)
    {
        string full = Path.IsPathRooted(path) ? path : Path.Combine(projectDir, path);
        if (!File.Exists(full)) throw new IOException($"a imagem '{path}' não existe");
        string name = Ps1Engine.Core.Assets.AssetCdStager.ToIsoBase(Path.GetFileNameWithoutExtension(full)).ToLowerInvariant();
        string rel = Ps1Engine.Core.World.SplashImage.Folder + "/" + name + ".tim";
        string target = Path.Combine(projectDir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (Path.GetExtension(full).Equals(".tim", StringComparison.OrdinalIgnoreCase))
        {
            byte[] tim = File.ReadAllBytes(full);
            if (Ps1Engine.Core.World.SplashImage.CenterColor(tim) == null) throw new InvalidDataException("a TIM da abertura tem de ser de 16 bits (sem paleta)");
            if (!string.Equals(Path.GetFullPath(full), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) File.WriteAllBytes(target, tim);
            return rel;
        }
        using var bmp = SkiaSharp.SKBitmap.Decode(full) ?? throw new InvalidDataException($"'{Path.GetFileName(full)}' não é uma imagem que dá para ler");
        float k = Math.Min(1f, Math.Min(320f / bmp.Width, 240f / bmp.Height));
        int w = Math.Max(1, (int)(bmp.Width * k)), h = Math.Max(1, (int)(bmp.Height * k));
        using SkiaSharp.SKBitmap img = w != bmp.Width || h != bmp.Height ? bmp.Resize(new SkiaSharp.SKImageInfo(w, h), SkiaSharp.SKFilterQuality.Medium) : bmp.Copy();
        var rgb = new byte[w * h * 3];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                SkiaSharp.SKColor c = img.GetPixel(x, y);
                rgb[(y * w + x) * 3] = c.Red;
                rgb[(y * w + x) * 3 + 1] = c.Green;
                rgb[(y * w + x) * 3 + 2] = c.Blue;
            }
        }
        File.WriteAllBytes(target, Ps1Engine.Core.World.SplashImage.Tim16(w, h, rgb));
        return rel;
    }

    #endregion
}
