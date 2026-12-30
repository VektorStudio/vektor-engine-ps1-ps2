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

/// <summary>MainWindow — Game Director: tela de título e menu (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Game Director - Submódulo 2: Tela de Título & Menu Interativo

    public sealed class DirectorMenuItem
    {
        public string Label { get; set; } = "NOVO JOGO";
        public int Action { get; set; } // 0=Novo Jogo, 1=Carregar Jogo, 2=Configurações, 3=Créditos, 4=Sair
        public int PosXQ12 { get; set; } = 1280;
        public int PosYQ12 { get; set; } = 2048;
        public int TargetSceneId { get; set; } = 1;
    }

    private readonly List<DirectorMenuItem> _directorMenuItems = new();
    private int _directorMenuSelectedIndex;
    private DispatcherTimer? _directorMenuBlinkTimer;
    private int _directorMenuBlinkCounter;
    private bool _isUpdatingMenuUi;
    private int _menuActiveSubTab;
    private readonly Ps1Engine.Core.Director.MenuFxConfig _menuFxConfig = new();
    private readonly Ps1Engine.Core.Director.MenuFxRuntime _menuFxRuntime = new();
    private readonly Ps1Engine.Core.Director.MenuAudioConfig _menuAudioConfig = new();
    private readonly Ps1Engine.Core.Director.MenuAudioRuntime _menuAudioRuntime = new();
    private readonly Ps1Engine.Core.Director.MenuAudioTelemetry _menuAudioTelemetry = new();

    private void InitGameDirectorMenu()
    {
        SetMenuPreset(0); // Preset Padrão Vertical
        Ps1Engine.Core.Director.Ps1MenuAudioService.InitDefaults(_menuAudioConfig, _menuAudioRuntime);
        Ps1Engine.Core.Director.Ps1MenuAudioService.CalculateTelemetry(_menuAudioConfig, _menuAudioTelemetry);

        _directorMenuBlinkTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(120)
        };
        _directorMenuBlinkTimer.Tick += OnDirectorMenuTimerTick;
        _directorMenuBlinkTimer.Start();
    }

    private void OnDirectorMenuTimerTick(object? sender, EventArgs e)
    {
        _directorMenuBlinkCounter++;
        if (DirectorMostra(DirectorAbaMenu))
        {
            Ps1Engine.Core.Director.Ps1MenuDirectorService.Update(_menuFxConfig, _menuFxRuntime);
            Ps1Engine.Core.Director.Ps1MenuAudioService.UpdateRuntime(_menuAudioConfig, _menuAudioRuntime, 1);
            Ps1Engine.Core.Director.Ps1MenuAudioService.CalculateTelemetry(_menuAudioConfig, _menuAudioTelemetry);
            SyncMenuVisuals();
        }
    }

    private void SetMenuPreset(int preset)
    {
        _directorMenuItems.Clear();

        string[] labels = ["NOVO JOGO", "CARREGAR JOGO", "CONFIGURACOES", "CREDITOS", "SALA DE SOM"];
        int[] actions = [0, 1, 2, 3, 5]; // 5 = sala de som (ouvir as músicas do music.json)

        int count = (preset == 3) ? 3 : 5;
        int baseX = 1280;
        int baseY = 2048;
        int stepY = 375;

        if (preset == 1) // Horror
        {
            baseX = 576;
            baseY = 2304;
            stepY = 409;
        }
        else if (preset == 2) // Action
        {
            baseX = 1024;
            baseY = 2730;
            stepY = 307;
        }
        else if (preset == 3) // JRPG
        {
            baseX = 1408;
            baseY = 2389;
            stepY = 426;
        }

        for (int i = 0; i < count; i++)
        {
            _directorMenuItems.Add(new DirectorMenuItem
            {
                Label = labels[i],
                Action = actions[i],
                PosXQ12 = baseX,
                PosYQ12 = baseY + (i * stepY),
                TargetSceneId = (i == 0) ? 1 : 0
            });
        }

        _directorMenuSelectedIndex = 0;
        RefreshMenuListUi();
        UpdateSelectedMenuFields();
        SyncMenuVisuals();
    }

    private string? _menuLoadedFor;

    /// <summary>
    /// Abre o menu do projeto (o src/title_menu_data.c que o jogo compila) uma vez por projeto; sem ele, fica o modelo
    /// padrão. Antes o submódulo abria sempre o modelo, e exportar apagava o menu que o projeto já tinha.
    /// </summary>
    internal void LoadMenuFromProject()
    {
        string dir = ActiveProjectDir();
        if (_menuLoadedFor == dir) return;
        _menuLoadedFor = dir;
        List<Ps1Engine.Core.Director.TitleMenuButton> buttons = Ps1Engine.Core.World.GameStructure.ReadMenu(dir);
        if (buttons.Count == 0) return;
        _directorMenuItems.Clear();
        foreach (Ps1Engine.Core.Director.TitleMenuButton b in buttons)
        {
            _directorMenuItems.Add(new DirectorMenuItem { Label = b.Label, Action = (int)b.Action, PosXQ12 = b.PosXQ12, PosYQ12 = b.PosYQ12, TargetSceneId = b.TargetSceneId });
        }
        _directorMenuSelectedIndex = 0;
        RefreshMenuListUi();
        UpdateSelectedMenuFields();
        SyncMenuVisuals();
    }

    internal IReadOnlyList<string> MenuLabels => _directorMenuItems.Select(i => i.Label).ToList();

    private void OnMenuPresetVerticalClick(object? sender, RoutedEventArgs e) => SetMenuPreset(0);
    private void OnMenuPresetHorrorClick(object? sender, RoutedEventArgs e) => SetMenuPreset(1);
    private void OnMenuPresetActionClick(object? sender, RoutedEventArgs e) => SetMenuPreset(2);
    private void OnMenuPresetJrpgClick(object? sender, RoutedEventArgs e) => SetMenuPreset(3);

    private void OnMenuSubTabLayoutClick(object? sender, RoutedEventArgs e) => SetMenuSubTab(0);
    private void OnMenuSubTabTransitionsClick(object? sender, RoutedEventArgs e) => SetMenuSubTab(1);
    private void OnMenuSubTabAudioClick(object? sender, RoutedEventArgs e) => SetMenuSubTab(2);
    private void OnMenuSubTabTelemetryClick(object? sender, RoutedEventArgs e) => SetMenuSubTab(3);

    private void SetMenuSubTab(int tabIndex)
    {
        _menuActiveSubTab = Math.Clamp(tabIndex, 0, 3);

        if (MenuSubTab0Panel != null) MenuSubTab0Panel.IsVisible = (_menuActiveSubTab == 0);
        if (MenuSubTab1Panel != null) MenuSubTab1Panel.IsVisible = (_menuActiveSubTab == 1);
        if (MenuSubTab2AudioPanel != null) MenuSubTab2AudioPanel.IsVisible = (_menuActiveSubTab == 2);
        if (MenuSubTab3Panel != null) MenuSubTab3Panel.IsVisible = (_menuActiveSubTab == 3);

        if (BtnMenuSubTabLayout != null)
        {
            BtnMenuSubTabLayout.Background = Tema.Pincel(_menuActiveSubTab == 0 ? "#45475A" : "#313244");
            BtnMenuSubTabLayout.Foreground = Tema.Pincel(_menuActiveSubTab == 0 ? "#89B4FA" : "#CDD6F4");
        }
        if (BtnMenuSubTabTransitions != null)
        {
            BtnMenuSubTabTransitions.Background = Tema.Pincel(_menuActiveSubTab == 1 ? "#45475A" : "#313244");
            BtnMenuSubTabTransitions.Foreground = Tema.Pincel(_menuActiveSubTab == 1 ? "#FAB387" : "#CDD6F4");
        }
        if (BtnMenuSubTabAudio != null)
        {
            BtnMenuSubTabAudio.Background = Tema.Pincel(_menuActiveSubTab == 2 ? "#45475A" : "#313244");
            BtnMenuSubTabAudio.Foreground = Tema.Pincel(_menuActiveSubTab == 2 ? "#A6E3A1" : "#CDD6F4");
        }
        if (BtnMenuSubTabTelemetry != null)
        {
            BtnMenuSubTabTelemetry.Background = Tema.Pincel(_menuActiveSubTab == 3 ? "#45475A" : "#313244");
            BtnMenuSubTabTelemetry.Foreground = Tema.Pincel(_menuActiveSubTab == 3 ? "#F9E2AF" : "#CDD6F4");
        }

        UpdateMenuAudioUi();
        UpdateMenuTelemetryUi();
    }

    private void OnMenuBgmNoneClick(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.SetBgmMode(_menuAudioConfig, Ps1Engine.Core.Director.MenuBgmMode.None);
        UpdateMenuAudioUi();
    }
    private void OnMenuBgmCddaClick(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.SetBgmMode(_menuAudioConfig, Ps1Engine.Core.Director.MenuBgmMode.Cdda);
        UpdateMenuAudioUi();
    }
    private void OnMenuBgmXaClick(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.SetBgmMode(_menuAudioConfig, Ps1Engine.Core.Director.MenuBgmMode.Xa);
        UpdateMenuAudioUi();
    }
    private void OnMenuBgmVagClick(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.SetBgmMode(_menuAudioConfig, Ps1Engine.Core.Director.MenuBgmMode.VagLoop);
        UpdateMenuAudioUi();
    }

    private void OnMenuBgmVol0Click(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.SetBgmVolume(_menuAudioConfig, 0);
        UpdateMenuAudioUi();
    }
    private void OnMenuBgmVol50Click(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.SetBgmVolume(_menuAudioConfig, 0x1FFF);
        UpdateMenuAudioUi();
    }
    private void OnMenuBgmVol100Click(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.SetBgmVolume(_menuAudioConfig, 0x3FFF);
        UpdateMenuAudioUi();
    }

    private void OnMenuSfxVol0Click(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.SetSfxVolume(_menuAudioConfig, 0);
        UpdateMenuAudioUi();
    }
    private void OnMenuSfxVol50Click(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.SetSfxVolume(_menuAudioConfig, 0x1FFF);
        UpdateMenuAudioUi();
    }
    private void OnMenuSfxVol100Click(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.SetSfxVolume(_menuAudioConfig, 0x3FFF);
        UpdateMenuAudioUi();
    }

    private void OnMenuTestSfxMoveClick(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.TriggerSfx(_menuAudioConfig, _menuAudioRuntime, Ps1Engine.Core.Director.MenuSfxId.NavMove);
        UpdateMenuAudioUi();
    }
    private void OnMenuTestSfxConfirmClick(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.TriggerSfx(_menuAudioConfig, _menuAudioRuntime, Ps1Engine.Core.Director.MenuSfxId.NavConfirm);
        UpdateMenuAudioUi();
    }
    private void OnMenuTestSfxCancelClick(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.TriggerSfx(_menuAudioConfig, _menuAudioRuntime, Ps1Engine.Core.Director.MenuSfxId.NavCancel);
        UpdateMenuAudioUi();
    }
    private void OnMenuTestSfxDenyClick(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.TriggerSfx(_menuAudioConfig, _menuAudioRuntime, Ps1Engine.Core.Director.MenuSfxId.NavDeny);
        UpdateMenuAudioUi();
    }

    private void UpdateMenuAudioUi()
    {
        Ps1Engine.Core.Director.Ps1MenuAudioService.CalculateTelemetry(_menuAudioConfig, _menuAudioTelemetry);

        if (DirectorMenuBgmInfoText != null)
        {
            DirectorMenuBgmInfoText.Text = _menuAudioConfig.BgmMode switch
            {
                Ps1Engine.Core.Director.MenuBgmMode.Cdda => string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Modo BGM: CD-DA Track {0:D2} (150 KB/s Red Book Audio)", _menuAudioConfig.CddaTrack),
                Ps1Engine.Core.Director.MenuBgmMode.Xa => string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Modo BGM: CD-XA Form 2 ADPCM | Canal {0} (~75 KB/s)", _menuAudioConfig.XaChannel),
                Ps1Engine.Core.Director.MenuBgmMode.VagLoop => string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Modo BGM: VAG Loop SPU (0x{0:X5}) {1} KB Sound RAM", _menuAudioConfig.VagLoopSpuOffset, _menuAudioConfig.VagLoopSizeBytes / 1024),
                _ => "Modo BGM: Mudo / Desativado"
            };
        }

        if (DirectorMenuAudioTelemText != null)
        {
            DirectorMenuAudioTelemText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Memória de som do menu: {0} KB de {1} KB (a parte do menu; a SPU tem 512 KB) | CD: {2} KB/s | Vozes da SPU: {3} de 24",
                _menuAudioTelemetry.SoundRamMenuKb, Ps1Engine.Core.Director.Ps1MenuAudioService.SramBudgetKb, _menuAudioTelemetry.CdBandwidthKbs, _menuAudioTelemetry.ActiveSpuVoices);
        }
    }

    private void UpdateMenuTelemetryUi()
    {
        var telem = Ps1Engine.Core.Director.Ps1MenuDirectorService.CalculateTelemetry(_menuFxConfig, _directorMenuItems.Count);
        if (DirectorMenuTelemVramText != null)
        {
            DirectorMenuTelemVramText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Fundo TPage: ({0}, {1}) | CLUT: ({2}, {3}) | Seguro",
                telem.VramBgTpageX, telem.VramBgTpageY, telem.VramFontClutX, telem.VramFontClutY);
        }
        if (DirectorMenuTelemOtText != null)
        {
            DirectorMenuTelemOtText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Slots de OT: {0} quads alocados (Max 32) | Buffer estático 128 KB", telem.OrderingTableDepth);
        }
        if (DirectorMenuTelemGteText != null)
        {
            DirectorMenuTelemGteText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Estimativa: ~{0} ciclos/frame | Carga no menu: < 0.8%", telem.EstimatedGteCycles);
        }
        if (DirectorMenuTelemRamText != null)
        {
            DirectorMenuTelemRamText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Dados do menu: {0} bytes estáticos alinhados (ROM/RAM)", telem.RamConsumedBytes);
        }
    }

    private void OnMenuTransNoneClick(object? sender, RoutedEventArgs e) { _menuFxConfig.TransitionType = Ps1Engine.Core.Director.MenuTransitionType.None; UpdateMenuTransText(); }
    private void OnMenuTransFadeBlackClick(object? sender, RoutedEventArgs e) { _menuFxConfig.TransitionType = Ps1Engine.Core.Director.MenuTransitionType.FadeBlack; UpdateMenuTransText(); }
    private void OnMenuTransDissolveClick(object? sender, RoutedEventArgs e) { _menuFxConfig.TransitionType = Ps1Engine.Core.Director.MenuTransitionType.Dissolve; UpdateMenuTransText(); }
    private void OnMenuTransSlideClick(object? sender, RoutedEventArgs e) { _menuFxConfig.TransitionType = Ps1Engine.Core.Director.MenuTransitionType.SlideHoriz; UpdateMenuTransText(); }
    private void OnMenuTransWipeClick(object? sender, RoutedEventArgs e) { _menuFxConfig.TransitionType = Ps1Engine.Core.Director.MenuTransitionType.Wipe; UpdateMenuTransText(); }

    private void OnMenuDurationMinusClick(object? sender, RoutedEventArgs e)
    {
        if (_menuFxConfig.DurationFrames > 5) _menuFxConfig.DurationFrames -= 5;
        UpdateMenuTransText();
    }
    private void OnMenuDurationPlusClick(object? sender, RoutedEventArgs e)
    {
        if (_menuFxConfig.DurationFrames < 120) _menuFxConfig.DurationFrames += 5;
        UpdateMenuTransText();
    }

    private void UpdateMenuTransText()
    {
        if (DirectorMenuTransDurationText != null)
        {
            DirectorMenuTransDurationText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Duração: {0} frames NTSC ({1:F2}s) [{2}]",
                _menuFxConfig.DurationFrames, (double)_menuFxConfig.DurationFrames / 60.0, _menuFxConfig.TransitionType);
        }
    }

    private void OnMenuToggleLogoWaveClick(object? sender, RoutedEventArgs e)
    {
        _menuFxConfig.LogoWaveEnabled = !_menuFxConfig.LogoWaveEnabled;
        if (BtnMenuLogoWave != null)
            BtnMenuLogoWave.Content = _menuFxConfig.LogoWaveEnabled ? "🌊 Logo Wave: [ON]" : "🌊 Logo Wave: [OFF]";
        SyncMenuVisuals();
    }

    private void OnMenuToggleCursorPulseClick(object? sender, RoutedEventArgs e)
    {
        _menuFxConfig.CursorPulseEnabled = !_menuFxConfig.CursorPulseEnabled;
        if (BtnMenuCursorPulse != null)
            BtnMenuCursorPulse.Content = _menuFxConfig.CursorPulseEnabled ? "⚡ Cursor Pulse: [ON]" : "⚡ Cursor Pulse: [OFF]";
        SyncMenuVisuals();
    }

    private void OnMenuAbr50Click(object? sender, RoutedEventArgs e) => _menuFxConfig.WindowAbrMode = Ps1Engine.Core.Director.MenuAbrMode.Abr50B50F;
    private void OnMenuAbr100AddClick(object? sender, RoutedEventArgs e) => _menuFxConfig.WindowAbrMode = Ps1Engine.Core.Director.MenuAbrMode.Abr100B100F;
    private void OnMenuAbrSubClick(object? sender, RoutedEventArgs e) => _menuFxConfig.WindowAbrMode = Ps1Engine.Core.Director.MenuAbrMode.Abr100BSub100F;
    private void OnMenuAbr25AddClick(object? sender, RoutedEventArgs e) => _menuFxConfig.WindowAbrMode = Ps1Engine.Core.Director.MenuAbrMode.Abr100B25F;

    private void OnMenuBgDarken0Click(object? sender, RoutedEventArgs e) => SetMenuBgDarken(0);
    private void OnMenuBgDarken20Click(object? sender, RoutedEventArgs e) => SetMenuBgDarken(20);
    private void OnMenuBgDarken40Click(object? sender, RoutedEventArgs e) => SetMenuBgDarken(40);
    private void OnMenuBgDarken60Click(object? sender, RoutedEventArgs e) => SetMenuBgDarken(60);

    private void SetMenuBgDarken(byte pct)
    {
        _menuFxConfig.BackgroundDarkenPct = pct;
        if (DirectorMenuBgDarkenText != null)
            DirectorMenuBgDarkenText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Escurecimento de Fundo: {0}%", pct);
        SyncMenuVisuals();
    }

    private void OnMenuTestFadeInClick(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuDirectorService.StartTransition(_menuFxRuntime, _menuFxConfig.TransitionType, true, _menuFxConfig.DurationFrames);
        SyncMenuVisuals();
    }

    private void OnMenuTestFadeOutClick(object? sender, RoutedEventArgs e)
    {
        Ps1Engine.Core.Director.Ps1MenuDirectorService.StartTransition(_menuFxRuntime, _menuFxConfig.TransitionType, false, _menuFxConfig.DurationFrames);
        SyncMenuVisuals();
    }

    private void OnMenuResetFxClick(object? sender, RoutedEventArgs e)
    {
        _menuFxConfig.TransitionType = Ps1Engine.Core.Director.MenuTransitionType.FadeBlack;
        _menuFxConfig.DurationFrames = 30;
        _menuFxConfig.LogoWaveEnabled = true;
        _menuFxConfig.CursorPulseEnabled = true;
        _menuFxConfig.BackgroundDarkenPct = 20;
        Ps1Engine.Core.Director.Ps1MenuDirectorService.StartTransition(_menuFxRuntime, Ps1Engine.Core.Director.MenuTransitionType.FadeBlack, true, 0);
        UpdateMenuTransText();
        SetMenuBgDarken(20);
        SyncMenuVisuals();
    }

    private void RefreshMenuListUi()
    {
        if (DirectorMenuListBox == null) return;

        _isUpdatingMenuUi = true;
        try
        {
            var displayItems = new List<string>();
            string[] actionNames = ["Novo Jogo", "Carregar Jogo", "Configurações", "Créditos", "Sair", "Sala de som"];

            for (int i = 0; i < _directorMenuItems.Count; i++)
            {
                var item = _directorMenuItems[i];
                string act = item.Action >= 0 && item.Action < actionNames.Length ? actionNames[item.Action] : "Ação";
                displayItems.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0}. {1} [{2}] (Q12: {3}, {4})", i + 1, item.Label, act, item.PosXQ12, item.PosYQ12));
            }

            DirectorMenuListBox.ItemsSource = null;
            DirectorMenuListBox.ItemsSource = displayItems;
            if (_directorMenuSelectedIndex >= 0 && _directorMenuSelectedIndex < _directorMenuItems.Count)
            {
                DirectorMenuListBox.SelectedIndex = _directorMenuSelectedIndex;
            }

            if (DirectorMenuButtonCountLabel != null)
            {
                DirectorMenuButtonCountLabel.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Botões do Menu ({0} / 8):", _directorMenuItems.Count);
            }
        }
        finally
        {
            _isUpdatingMenuUi = false;
        }
    }

    private void UpdateSelectedMenuFields()
    {
        if (_directorMenuItems.Count == 0 || _directorMenuSelectedIndex < 0 || _directorMenuSelectedIndex >= _directorMenuItems.Count)
        {
            return;
        }

        _isUpdatingMenuUi = true;
        try
        {
            var sel = _directorMenuItems[_directorMenuSelectedIndex];
            if (DirectorMenuSelectedLabelBox != null) DirectorMenuSelectedLabelBox.Text = sel.Label;
            if (DirectorMenuSelectedActionBox != null) DirectorMenuSelectedActionBox.SelectedIndex = Math.Clamp(sel.Action, 0, 4);
            if (DirectorMenuSelectedTargetSceneBox != null) DirectorMenuSelectedTargetSceneBox.Text = sel.TargetSceneId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (DirectorMenuSelectedPosXBox != null) DirectorMenuSelectedPosXBox.Text = sel.PosXQ12.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (DirectorMenuSelectedPosYBox != null) DirectorMenuSelectedPosYBox.Text = sel.PosYQ12.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        finally
        {
            _isUpdatingMenuUi = false;
        }
    }

    private void OnDirectorMenuListSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingMenuUi) return;
        if (DirectorMenuListBox != null && DirectorMenuListBox.SelectedIndex >= 0 && DirectorMenuListBox.SelectedIndex < _directorMenuItems.Count)
        {
            _directorMenuSelectedIndex = DirectorMenuListBox.SelectedIndex;
            UpdateSelectedMenuFields();
            SyncMenuVisuals();
        }
    }

    private void OnMenuAddButtonClick(object? sender, RoutedEventArgs e)
    {
        if (_directorMenuItems.Count >= 8)
        {
            UpdateStatus("⚠️ Limite de 8 botões atingido para a tela de título de PS1.", "#FAB387");
            return;
        }

        int nextY = 2048 + (_directorMenuItems.Count * 350);
        _directorMenuItems.Add(new DirectorMenuItem
        {
            Label = string.Format(System.Globalization.CultureInfo.InvariantCulture, "OPÇÃO {0}", _directorMenuItems.Count + 1),
            Action = 2,
            PosXQ12 = 1280,
            PosYQ12 = Math.Min(3800, nextY),
            TargetSceneId = 0
        });

        _directorMenuSelectedIndex = _directorMenuItems.Count - 1;
        RefreshMenuListUi();
        UpdateSelectedMenuFields();
        SyncMenuVisuals();
    }

    private void OnMenuRemoveButtonClick(object? sender, RoutedEventArgs e)
    {
        if (_directorMenuItems.Count <= 1)
        {
            UpdateStatus("⚠️ O menu de PlayStation 1 deve conter pelo menos 1 botão ativo.", "#FAB387");
            return;
        }

        if (_directorMenuSelectedIndex >= 0 && _directorMenuSelectedIndex < _directorMenuItems.Count)
        {
            _directorMenuItems.RemoveAt(_directorMenuSelectedIndex);
            _directorMenuSelectedIndex = Math.Clamp(_directorMenuSelectedIndex, 0, _directorMenuItems.Count - 1);
            RefreshMenuListUi();
            UpdateSelectedMenuFields();
            SyncMenuVisuals();
        }
    }

    private void OnMenuMoveUpClick(object? sender, RoutedEventArgs e)
    {
        if (_directorMenuItems.Count <= 1 || _directorMenuSelectedIndex <= 0) return;
        if (Ps1Engine.Core.Director.Ps1MenuDirectorService.MoveButtonUp(_directorMenuItems, _directorMenuSelectedIndex))
        {
            _directorMenuSelectedIndex--;
            RefreshMenuListUi();
            UpdateSelectedMenuFields();
            SyncMenuVisuals();
        }
    }

    private void OnMenuMoveDownClick(object? sender, RoutedEventArgs e)
    {
        if (_directorMenuItems.Count <= 1 || _directorMenuSelectedIndex >= _directorMenuItems.Count - 1) return;
        if (Ps1Engine.Core.Director.Ps1MenuDirectorService.MoveButtonDown(_directorMenuItems, _directorMenuSelectedIndex))
        {
            _directorMenuSelectedIndex++;
            RefreshMenuListUi();
            UpdateSelectedMenuFields();
            SyncMenuVisuals();
        }
    }

    private void OnMenuDuplicateClick(object? sender, RoutedEventArgs e)
    {
        if (_directorMenuItems.Count >= 8 || _directorMenuSelectedIndex < 0 || _directorMenuSelectedIndex >= _directorMenuItems.Count)
        {
            UpdateStatus("⚠️ Limite de 8 botões atingido no menu de PS1.", "#FAB387");
            return;
        }
        var sel = _directorMenuItems[_directorMenuSelectedIndex];
        var copy = new DirectorMenuItem
        {
            Label = sel.Label + " C",
            Action = sel.Action,
            PosXQ12 = sel.PosXQ12,
            PosYQ12 = Math.Clamp(sel.PosYQ12 + 341, 0, 4000),
            TargetSceneId = sel.TargetSceneId
        };
        _directorMenuItems.Add(copy);
        _directorMenuSelectedIndex = _directorMenuItems.Count - 1;
        RefreshMenuListUi();
        UpdateSelectedMenuFields();
        SyncMenuVisuals();
    }

    private void SetSelectedButtonLabelAndAction(string label, int action)
    {
        if (_directorMenuItems.Count == 0 || _directorMenuSelectedIndex < 0 || _directorMenuSelectedIndex >= _directorMenuItems.Count) return;
        var sel = _directorMenuItems[_directorMenuSelectedIndex];
        sel.Label = label;
        sel.Action = action;
        UpdateSelectedMenuFields();
        RefreshMenuListUi();
        SyncMenuVisuals();
    }

    private void OnMenuPresetLabelNovoClick(object? sender, RoutedEventArgs e) => SetSelectedButtonLabelAndAction("NOVO JOGO", 0);
    private void OnMenuPresetLabelLoadClick(object? sender, RoutedEventArgs e) => SetSelectedButtonLabelAndAction("CARREGAR JOGO", 1);
    private void OnMenuPresetLabelConfigClick(object? sender, RoutedEventArgs e) => SetSelectedButtonLabelAndAction("CONFIGURACOES", 2);
    private void OnMenuPresetLabelCreditsClick(object? sender, RoutedEventArgs e) => SetSelectedButtonLabelAndAction("CREDITOS", 3);
    private void OnMenuPresetLabelQuitClick(object? sender, RoutedEventArgs e) => SetSelectedButtonLabelAndAction("SAIR", 4);

    private void OnMenuTargetSceneMinusClick(object? sender, RoutedEventArgs e)
    {
        if (_directorMenuItems.Count == 0 || _directorMenuSelectedIndex < 0 || _directorMenuSelectedIndex >= _directorMenuItems.Count) return;
        var sel = _directorMenuItems[_directorMenuSelectedIndex];
        if (sel.TargetSceneId > -1) sel.TargetSceneId--;
        UpdateSelectedMenuFields();
        RefreshMenuListUi();
    }

    private void OnMenuTargetScenePlusClick(object? sender, RoutedEventArgs e)
    {
        if (_directorMenuItems.Count == 0 || _directorMenuSelectedIndex < 0 || _directorMenuSelectedIndex >= _directorMenuItems.Count) return;
        var sel = _directorMenuItems[_directorMenuSelectedIndex];
        if (sel.TargetSceneId < 32) sel.TargetSceneId++;
        UpdateSelectedMenuFields();
        RefreshMenuListUi();
    }

    private void AdjustSelectedButtonPos(int deltaX, int deltaY)
    {
        if (_directorMenuItems.Count == 0 || _directorMenuSelectedIndex < 0 || _directorMenuSelectedIndex >= _directorMenuItems.Count) return;
        var sel = _directorMenuItems[_directorMenuSelectedIndex];
        sel.PosXQ12 = Math.Clamp(sel.PosXQ12 + deltaX, 0, 4096);
        sel.PosYQ12 = Math.Clamp(sel.PosYQ12 + deltaY, 0, 4096);
        UpdateSelectedMenuFields();
        RefreshMenuListUi();
        SyncMenuVisuals();
    }

    private void OnMenuPosXSub50Click(object? sender, RoutedEventArgs e) => AdjustSelectedButtonPos(-50, 0);
    private void OnMenuPosXSub10Click(object? sender, RoutedEventArgs e) => AdjustSelectedButtonPos(-10, 0);
    private void OnMenuPosXAdd10Click(object? sender, RoutedEventArgs e) => AdjustSelectedButtonPos(10, 0);
    private void OnMenuPosXAdd50Click(object? sender, RoutedEventArgs e) => AdjustSelectedButtonPos(50, 0);

    private void OnMenuPosYSub50Click(object? sender, RoutedEventArgs e) => AdjustSelectedButtonPos(0, -50);
    private void OnMenuPosYSub10Click(object? sender, RoutedEventArgs e) => AdjustSelectedButtonPos(0, -10);
    private void OnMenuPosYAdd10Click(object? sender, RoutedEventArgs e) => AdjustSelectedButtonPos(0, 10);
    private void OnMenuPosYAdd50Click(object? sender, RoutedEventArgs e) => AdjustSelectedButtonPos(0, 50);

    private bool _isDraggingMenuButton;

    private void OnMenuCrtPointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (DirectorMenuCrtCanvas == null || _directorMenuItems.Count == 0) return;
        var pt = e.GetPosition(DirectorMenuCrtCanvas);
        double w = DirectorMenuCrtCanvas.Bounds.Width > 50 ? DirectorMenuCrtCanvas.Bounds.Width : 320.0;
        double h = DirectorMenuCrtCanvas.Bounds.Height > 50 ? DirectorMenuCrtCanvas.Bounds.Height : 240.0;

        for (int i = 0; i < _directorMenuItems.Count; i++)
        {
            var b = _directorMenuItems[i];
            double bx = ((double)b.PosXQ12 / 4096.0) * w;
            double by = ((double)b.PosYQ12 / 4096.0) * h;
            if (pt.X >= bx - 25.0 && pt.X <= bx + 120.0 && pt.Y >= by - 5.0 && pt.Y <= by + 25.0)
            {
                _directorMenuSelectedIndex = i;
                _isDraggingMenuButton = true;
                RefreshMenuListUi();
                UpdateSelectedMenuFields();
                SyncMenuVisuals();
                return;
            }
        }

        if (_directorMenuSelectedIndex >= 0 && _directorMenuSelectedIndex < _directorMenuItems.Count)
        {
            _isDraggingMenuButton = true;
            UpdateDraggedMenuButtonPos(pt.X, pt.Y, w, h);
        }
    }

    private void OnMenuCrtPointerMoved(object? sender, Avalonia.Input.PointerEventArgs e)
    {
        if (!_isDraggingMenuButton || DirectorMenuCrtCanvas == null) return;
        var pt = e.GetPosition(DirectorMenuCrtCanvas);
        double w = DirectorMenuCrtCanvas.Bounds.Width > 50 ? DirectorMenuCrtCanvas.Bounds.Width : 320.0;
        double h = DirectorMenuCrtCanvas.Bounds.Height > 50 ? DirectorMenuCrtCanvas.Bounds.Height : 240.0;
        UpdateDraggedMenuButtonPos(pt.X, pt.Y, w, h);
    }

    private void OnMenuCrtPointerReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        _isDraggingMenuButton = false;
    }

    private void UpdateDraggedMenuButtonPos(double px, double py, double w, double h)
    {
        if (_directorMenuItems.Count == 0 || _directorMenuSelectedIndex < 0 || _directorMenuSelectedIndex >= _directorMenuItems.Count) return;
        var sel = _directorMenuItems[_directorMenuSelectedIndex];
        int qx = (int)Math.Clamp((px / w) * 4096.0, 0, 4096);
        int qy = (int)Math.Clamp((py / h) * 4096.0, 0, 4096);
        sel.PosXQ12 = qx;
        sel.PosYQ12 = qy;
        UpdateSelectedMenuFields();
        RefreshMenuListUi();
        SyncMenuVisuals();
    }

    private void OnMenuSelectedPropChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingMenuUi || _directorMenuItems.Count == 0 || _directorMenuSelectedIndex >= _directorMenuItems.Count) return;

        var sel = _directorMenuItems[_directorMenuSelectedIndex];
        if (DirectorMenuSelectedLabelBox != null && !string.IsNullOrWhiteSpace(DirectorMenuSelectedLabelBox.Text))
        {
            sel.Label = DirectorMenuSelectedLabelBox.Text.Trim();
        }
        if (DirectorMenuSelectedTargetSceneBox != null && int.TryParse(DirectorMenuSelectedTargetSceneBox.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int scn))
        {
            sel.TargetSceneId = Math.Clamp(scn, -1, 32);
        }
        if (DirectorMenuSelectedPosXBox != null && int.TryParse(DirectorMenuSelectedPosXBox.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int px))
        {
            sel.PosXQ12 = Math.Clamp(px, 0, 4096);
        }
        if (DirectorMenuSelectedPosYBox != null && int.TryParse(DirectorMenuSelectedPosYBox.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int py))
        {
            sel.PosYQ12 = Math.Clamp(py, 0, 4096);
        }

        RefreshMenuListUi();
        SyncMenuVisuals();
    }

    private void OnMenuSelectedActionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingMenuUi || _directorMenuItems.Count == 0 || _directorMenuSelectedIndex >= _directorMenuItems.Count) return;

        if (DirectorMenuSelectedActionBox != null && DirectorMenuSelectedActionBox.SelectedIndex >= 0)
        {
            _directorMenuItems[_directorMenuSelectedIndex].Action = DirectorMenuSelectedActionBox.SelectedIndex;
            RefreshMenuListUi();
            SyncMenuVisuals();
        }
    }

    private void OnMenuNavUpClick(object? sender, RoutedEventArgs e)
    {
        if (_directorMenuItems.Count == 0) return;
        _directorMenuSelectedIndex = (_directorMenuSelectedIndex - 1 + _directorMenuItems.Count) % _directorMenuItems.Count;
        _directorMenuBlinkCounter = 0;
        RefreshMenuListUi();
        UpdateSelectedMenuFields();
        SyncMenuVisuals();
    }

    private void OnMenuNavDownClick(object? sender, RoutedEventArgs e)
    {
        if (_directorMenuItems.Count == 0) return;
        _directorMenuSelectedIndex = (_directorMenuSelectedIndex + 1) % _directorMenuItems.Count;
        _directorMenuBlinkCounter = 0;
        RefreshMenuListUi();
        UpdateSelectedMenuFields();
        SyncMenuVisuals();
    }

    private void OnMenuSimulateSelectClick(object? sender, RoutedEventArgs e)
    {
        if (_directorMenuItems.Count == 0 || _directorMenuSelectedIndex >= _directorMenuItems.Count) return;

        var sel = _directorMenuItems[_directorMenuSelectedIndex];
        string[] actNames = ["Novo Jogo", "Carregar Jogo", "Configurações", "Créditos", "Sair", "Sala de som"];
        string actStr = sel.Action >= 0 && sel.Action < actNames.Length ? actNames[sel.Action] : "Ação";

        AppendLog(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "🎮 [MENU PS1]: START/X pressionado no botão '{0}' (Ação: {1}).", sel.Label, actStr));
        UpdateStatus(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "🎮 START Pressionado: {0} ({1})", sel.Label, actStr), "#A6E3A1");
    }

    private void SyncMenuVisuals()
    {
        if (DirectorMenuCrtCanvas == null) return;

        DirectorMenuCrtCanvas.Children.Clear();

        double w = DirectorMenuCrtCanvas.Bounds.Width > 50 ? DirectorMenuCrtCanvas.Bounds.Width : 320.0;
        double h = DirectorMenuCrtCanvas.Bounds.Height > 50 ? DirectorMenuCrtCanvas.Bounds.Height : 240.0;

        // Escurecimento de Fundo
        if (_menuFxConfig.BackgroundDarkenPct > 0)
        {
            byte darkA = (byte)((_menuFxConfig.BackgroundDarkenPct * 255) / 100);
            var darkRect = new Avalonia.Controls.Shapes.Rectangle
            {
                Width = w,
                Height = h,
                Fill = new SolidColorBrush(Color.FromArgb(darkA, 0, 0, 0))
            };
            DirectorMenuCrtCanvas.Children.Add(darkRect);
        }

        // Título Centralizado com Deslocamento Senoidal Q12
        double logoOffset = _menuFxConfig.LogoWaveEnabled ? ((double)_menuFxRuntime.LogoOffsetYQ12 * 20.0) / 4096.0 : 0.0;

        var titleBlock = new TextBlock
        {
            Text = "MEU JOGO PS1",
            FontWeight = FontWeight.Bold,
            FontSize = 16,
            Foreground = Tema.Pincel("#F9E2AF")
        };
        Canvas.SetLeft(titleBlock, Math.Max(20.0, (w / 2.0) - 55.0));
        Canvas.SetTop(titleBlock, 25.0 + logoOffset);
        DirectorMenuCrtCanvas.Children.Add(titleBlock);

        var subBlock = new TextBlock
        {
            Text = "- PRESS START BUTTON -",
            FontSize = 10,
            Foreground = Tema.Pincel("#A6ADC8")
        };
        Canvas.SetLeft(subBlock, Math.Max(20.0, (w / 2.0) - 65.0));
        Canvas.SetTop(subBlock, 48.0 + (logoOffset / 2.0));
        DirectorMenuCrtCanvas.Children.Add(subBlock);

        // Guia / Retícula do botão selecionado
        if (_directorMenuSelectedIndex >= 0 && _directorMenuSelectedIndex < _directorMenuItems.Count)
        {
            var selBtn = _directorMenuItems[_directorMenuSelectedIndex];
            double sx = ((double)selBtn.PosXQ12 / 4096.0) * w;
            double sy = ((double)selBtn.PosYQ12 / 4096.0) * h;

            var lineH = new Avalonia.Controls.Shapes.Line
            {
                StartPoint = new Avalonia.Point(0, sy),
                EndPoint = new Avalonia.Point(w, sy),
                Stroke = new SolidColorBrush(Color.FromArgb(70, 249, 226, 175)),
                StrokeThickness = 1,
                StrokeDashArray = [4, 4]
            };
            var lineV = new Avalonia.Controls.Shapes.Line
            {
                StartPoint = new Avalonia.Point(sx, 0),
                EndPoint = new Avalonia.Point(sx, h),
                Stroke = new SolidColorBrush(Color.FromArgb(70, 249, 226, 175)),
                StrokeThickness = 1,
                StrokeDashArray = [4, 4]
            };
            DirectorMenuCrtCanvas.Children.Add(lineH);
            DirectorMenuCrtCanvas.Children.Add(lineV);
        }

        // Botões e Cursor Animado
        bool cursorBlinkOn = (_directorMenuBlinkCounter % 6) < 4;

        for (int i = 0; i < _directorMenuItems.Count; i++)
        {
            var btn = _directorMenuItems[i];
            double normX = (double)btn.PosXQ12 / 4096.0;
            double normY = (double)btn.PosYQ12 / 4096.0;

            double px = normX * w;
            double py = normY * h;

            bool isSel = (i == _directorMenuSelectedIndex);

            if (isSel && cursorBlinkOn)
            {
                var cursorText = new TextBlock
                {
                    Text = "▶",
                    FontWeight = FontWeight.Bold,
                    FontSize = 12,
                    Foreground = Tema.Pincel("#F9E2AF")
                };
                Canvas.SetLeft(cursorText, Math.Max(0.0, px - 18.0));
                Canvas.SetTop(cursorText, py);
                DirectorMenuCrtCanvas.Children.Add(cursorText);
            }

            var labelText = new TextBlock
            {
                Text = btn.Label,
                FontWeight = isSel ? FontWeight.Bold : FontWeight.Normal,
                FontSize = 12,
                Foreground = Tema.Pincel(isSel ? "#F9E2AF" : "#CDD6F4")
            };
            Canvas.SetLeft(labelText, px);
            Canvas.SetTop(labelText, py);
            DirectorMenuCrtCanvas.Children.Add(labelText);
        }

        // Cortina de Fade se ativa
        if (_menuFxRuntime.FadeAlphaQ12 > 0)
        {
            byte fadeA = (byte)Math.Clamp((_menuFxRuntime.FadeAlphaQ12 * 255) / 4096, 0, 255);
            var fadeOverlay = new Avalonia.Controls.Shapes.Rectangle
            {
                Width = w,
                Height = h,
                Fill = new SolidColorBrush(Color.FromArgb(fadeA, 0, 0, 0)),
                IsHitTestVisible = false
            };
            DirectorMenuCrtCanvas.Children.Add(fadeOverlay);
        }

        if (DirectorMenuStatusText != null && _directorMenuItems.Count > 0 && _directorMenuSelectedIndex < _directorMenuItems.Count)
        {
            var sel = _directorMenuItems[_directorMenuSelectedIndex];
            DirectorMenuStatusText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Item: {0}/{1} [{2}]", _directorMenuSelectedIndex + 1, _directorMenuItems.Count, sel.Label);
        }
    }

    private void OnExportMenuCSourceClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var buttons = _directorMenuItems
                .Select(b => new TitleMenuButton(b.Label, (TitleMenuActionKind)Math.Clamp(b.Action, 0, 4), b.PosXQ12, b.PosYQ12, b.TargetSceneId))
                .ToList();
            string code = TitleMenuCodegen.GenerateCSource(buttons,
                DirectorMenuBgTimBox?.Text?.Trim() ?? "assets/textures/title_bg.tim",
                DirectorMenuFontTimBox?.Text?.Trim() ?? "assets/textures/font_title.tim",
                DirectorMenuCursorSfxBox?.Text?.Trim() ?? "assets/audio/cursor_move.vag",
                DirectorMenuConfirmSfxBox?.Text?.Trim() ?? "assets/audio/cursor_select.vag");
            string dir = Path.Combine(ActiveProjectDir(), "src");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "title_menu_data.c"), code.Replace("\r\n", "\n", StringComparison.Ordinal));
            if (DirectorMenuExportFeedback != null)
            {
                DirectorMenuExportFeedback.Text = $"✔ src/title_menu_data.c gravado em {Path.GetFileName(ActiveProjectDir())} ({buttons.Count} botões)";
            }
            AppendLog($"✔ [MENU]: title_menu_data.c gravado em {ActiveProjectDir()}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (DirectorMenuExportFeedback != null)
            {
                DirectorMenuExportFeedback.Text = $"✖ Erro: {ex.Message}";
            }
            AppendLog($"✖ [MENU]: {ex.Message}");
        }
    }

    #endregion
}
