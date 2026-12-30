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

/// <summary>MainWindow — Game Director: memory card (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Game Director - Submódulo 5: Editor de Memory Card & Ícone 16x16

    private readonly byte[,] _saveMcIconPixels = new byte[3, 128];
    private readonly ushort[] _saveMcClutBgr555 = new ushort[16];
    private int _saveMcFrameCount = 2;
    private int _saveMcActiveFrame;
    private byte _saveMcSelectedColorIndex = 1;
    private int _saveMcActiveTool;
    private string _saveMcTitle = "EPIC RPG - SAVE GAME";
    private string _saveMcProductCode = "BASLUS-00000MEUJOGO";
    private DispatcherTimer? _saveMcAnimTimer;
    private int _saveMcAnimFrame;
    private bool _isUpdatingSaveMcUi;
    private int _saveMcActiveSlotIndex;
    private readonly Ps1SaveMcSlotInfo[] _saveMcSlots = new Ps1SaveMcSlotInfo[15];

    private void InitGameDirectorSaveMc()
    {
        for (int i = 0; i < 15; i++)
        {
            _saveMcSlots[i] = new Ps1SaveMcSlotInfo
            {
                SlotIndex = i,
                IsOccupied = (i == 0),
                BlockCount = (i == 0) ? 1 : 0,
                Title = (i == 0) ? _saveMcTitle : string.Empty,
                ProductCode = (i == 0) ? _saveMcProductCode : string.Empty
            };
        }
        _saveMcActiveSlotIndex = 0;
        ApplySaveMcPresetSword();
        _saveMcAnimTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _saveMcAnimTimer.Tick += OnSaveMcAnimTimerTick;
        _saveMcAnimTimer.Start();
        RenderSaveMcPalette();
        RenderSaveMcGrid();
        RenderSaveMcSlotButtons();
        UpdateSaveMcCapacityBadge();
        SyncSaveMcBiosVisuals();
    }

    private void OnSaveMcAnimTimerTick(object? sender, EventArgs e)
    {
        if (_saveMcFrameCount > 1)
        {
            _saveMcAnimFrame = (_saveMcAnimFrame + 1) % _saveMcFrameCount;
            RenderSaveMcBiosIcon();
        }
    }

    private byte GetSaveMcPixel(int frame, int x, int y)
    {
        if (frame < 0 || frame >= 3 || x < 0 || x >= 16 || y < 0 || y >= 16) return 0;
        int byteIdx = (y * 16 + x) / 2;
        byte val = _saveMcIconPixels[frame, byteIdx];
        return (byte)((x % 2 == 0) ? (val & 0x0F) : ((val >> 4) & 0x0F));
    }

    private void SetSaveMcPixel(int frame, int x, int y, byte colorIndex)
    {
        if (frame < 0 || frame >= 3 || x < 0 || x >= 16 || y < 0 || y >= 16) return;
        int byteIdx = (y * 16 + x) / 2;
        byte cur = _saveMcIconPixels[frame, byteIdx];
        byte col = (byte)(colorIndex & 0x0F);
        if (x % 2 == 0)
        {
            _saveMcIconPixels[frame, byteIdx] = (byte)((cur & 0xF0) | col);
        }
        else
        {
            _saveMcIconPixels[frame, byteIdx] = (byte)((cur & 0x0F) | (col << 4));
        }
    }

    private static Color Bgr555ToAvaloniaColor(ushort bgr555)
    {
        byte r = (byte)(((bgr555 & 0x001F) * 255) / 31);
        byte g = (byte)((((bgr555 >> 5) & 0x001F) * 255) / 31);
        byte b = (byte)((((bgr555 >> 10) & 0x001F) * 255) / 31);
        return Color.FromArgb(255, r, g, b);
    }

    private void SyncSaveMcUiFields()
    {
        _isUpdatingSaveMcUi = true;
        try
        {
            if (DirectorSaveMcTitleBox != null) DirectorSaveMcTitleBox.Text = _saveMcTitle;
            if (DirectorSaveMcProductCodeBox != null) DirectorSaveMcProductCodeBox.Text = _saveMcProductCode;
            if (BtnSaveMcFrameCount != null)
            {
                BtnSaveMcFrameCount.Content = string.Format(System.Globalization.CultureInfo.InvariantCulture, "Quadros: {0}/3", _saveMcFrameCount);
            }
            UpdateSaveMcFrameButtonsUi();
        }
        finally
        {
            _isUpdatingSaveMcUi = false;
        }
        if (_saveMcSlots != null && _saveMcActiveSlotIndex >= 0 && _saveMcActiveSlotIndex < 15 && _saveMcSlots[_saveMcActiveSlotIndex] != null)
        {
            _saveMcSlots[_saveMcActiveSlotIndex].Title = _saveMcTitle;
            _saveMcSlots[_saveMcActiveSlotIndex].ProductCode = _saveMcProductCode;
        }
        UpdateSaveMcCapacityBadge();
        RenderSaveMcSlotButtons();
        RenderSaveMcGrid();
        RenderSaveMcPalette();
        SyncSaveMcBiosVisuals();
    }

    private void ApplySaveMcPresetSword()
    {
        ushort[] pal = [
            0x0000, 0x7FFF, 0x5AD6, 0x39CE, 0x1CE7, 0x001F, 0x0017, 0x03E0,
            0x02C0, 0x7C00, 0x5800, 0x03FF, 0x7FE0, 0x7C1F, 0x3DEF, 0x01EF
        ];
        Array.Copy(pal, _saveMcClutBgr555, 16);
        Array.Clear(_saveMcIconPixels, 0, _saveMcIconPixels.Length);
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                byte col = 0;
                if (x == y) col = 1;
                else if (x == y + 1 || x == y - 1) col = 2;
                else if ((x == 12 && y == 3) || (x == 3 && y == 12)) col = 5;
                SetSaveMcPixel(0, x, y, col);
                SetSaveMcPixel(1, x, y, (byte)(col == 1 ? 11 : col));
            }
        }
        _saveMcFrameCount = 2;
        _saveMcTitle = "EPIC RPG - SAVE GAME";
        _saveMcProductCode = "BASLUS-00000MEUJOGO";
        SyncSaveMcUiFields();
    }

    private void ApplySaveMcPresetBio()
    {
        ushort[] pal = [
            0x0000, 0x7FFF, 0x03FF, 0x0340, 0x0280, 0x001F, 0x0014, 0x7C00,
            0x5000, 0x4210, 0x318C, 0x2108, 0x1084, 0x7E00, 0x03E0, 0x1CE7
        ];
        Array.Copy(pal, _saveMcClutBgr555, 16);
        Array.Clear(_saveMcIconPixels, 0, _saveMcIconPixels.Length);
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                int dx = x - 8;
                int dy = y - 8;
                int distSq = dx * dx + dy * dy;
                byte col = 0;
                if (distSq >= 16 && distSq <= 49) col = 2;
                if (distSq <= 4) col = 5;
                SetSaveMcPixel(0, x, y, col);
                SetSaveMcPixel(1, x, y, (byte)(col == 2 ? 7 : col));
            }
        }
        _saveMcFrameCount = 2;
        _saveMcTitle = "BIO DISASTER - FILE 1";
        _saveMcProductCode = "BASLUS-00999";
        SyncSaveMcUiFields();
    }

    private void ApplySaveMcPresetDisc()
    {
        ushort[] pal = [
            0x0000, 0x7FFF, 0x5AD6, 0x39CE, 0x1CE7, 0x001F, 0x0017, 0x03E0,
            0x02C0, 0x7C00, 0x5800, 0x03FF, 0x7FE0, 0x7C1F, 0x3DEF, 0x01EF
        ];
        Array.Copy(pal, _saveMcClutBgr555, 16);
        Array.Clear(_saveMcIconPixels, 0, _saveMcIconPixels.Length);
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                int dx = x - 8;
                int dy = y - 8;
                int distSq = dx * dx + dy * dy;
                byte col = 0;
                if (distSq >= 9 && distSq <= 56) col = 2;
                if (distSq <= 4) col = 4;
                SetSaveMcPixel(0, x, y, col);
                SetSaveMcPixel(1, x, y, (byte)(distSq >= 9 && distSq <= 56 ? (x % 3 == 0 ? 1 : 2) : col));
                SetSaveMcPixel(2, x, y, (byte)(distSq >= 9 && distSq <= 56 ? (y % 3 == 0 ? 11 : 2) : col));
            }
        }
        _saveMcFrameCount = 3;
        _saveMcTitle = "RETRO SPEED - PROFILE";
        _saveMcProductCode = "BASCES-00123";
        SyncSaveMcUiFields();
    }

    private void OnSaveMcPresetSwordClick(object? sender, RoutedEventArgs e)
    {
        ApplySaveMcPresetSword();
        UpdateStatus("🗡️ Preset 'Espada RPG' aplicado ao Memory Card.", "#89B4FA");
    }

    private void OnSaveMcPresetBioClick(object? sender, RoutedEventArgs e)
    {
        ApplySaveMcPresetBio();
        UpdateStatus("☣️ Preset 'Biohazard' aplicado ao Memory Card.", "#A6E3A1");
    }

    private void OnSaveMcPresetDiscClick(object? sender, RoutedEventArgs e)
    {
        ApplySaveMcPresetDisc();
        UpdateStatus("💿 Preset 'Disco CD-ROM' aplicado ao Memory Card.", "#F9E2AF");
    }

    private void OnSaveMcSelectFrame1Click(object? sender, RoutedEventArgs e)
    {
        _saveMcActiveFrame = 0;
        UpdateSaveMcFrameButtonsUi();
        RenderSaveMcGrid();
    }

    private void OnSaveMcSelectFrame2Click(object? sender, RoutedEventArgs e)
    {
        _saveMcActiveFrame = 1;
        UpdateSaveMcFrameButtonsUi();
        RenderSaveMcGrid();
    }

    private void OnSaveMcSelectFrame3Click(object? sender, RoutedEventArgs e)
    {
        _saveMcActiveFrame = 2;
        UpdateSaveMcFrameButtonsUi();
        RenderSaveMcGrid();
    }

    private void UpdateSaveMcFrameButtonsUi()
    {
        if (BtnSaveMcFrame1 != null)
        {
            BtnSaveMcFrame1.Background = Tema.Pincel(_saveMcActiveFrame == 0 ? "#89B4FA" : "#313244");
            BtnSaveMcFrame1.Foreground = Tema.Pincel(_saveMcActiveFrame == 0 ? "#11111B" : "#CDD6F4");
        }
        if (BtnSaveMcFrame2 != null)
        {
            BtnSaveMcFrame2.Background = Tema.Pincel(_saveMcActiveFrame == 1 ? "#89B4FA" : "#313244");
            BtnSaveMcFrame2.Foreground = Tema.Pincel(_saveMcActiveFrame == 1 ? "#11111B" : "#CDD6F4");
        }
        if (BtnSaveMcFrame3 != null)
        {
            BtnSaveMcFrame3.Background = Tema.Pincel(_saveMcActiveFrame == 2 ? "#89B4FA" : "#313244");
            BtnSaveMcFrame3.Foreground = Tema.Pincel(_saveMcActiveFrame == 2 ? "#11111B" : "#CDD6F4");
        }
    }

    private void OnSaveMcToggleFrameCountClick(object? sender, RoutedEventArgs e)
    {
        _saveMcFrameCount = (_saveMcFrameCount % 3) + 1;
        if (_saveMcActiveFrame >= _saveMcFrameCount)
        {
            _saveMcActiveFrame = 0;
        }
        if (BtnSaveMcFrameCount != null)
        {
            BtnSaveMcFrameCount.Content = string.Format(System.Globalization.CultureInfo.InvariantCulture, "Quadros: {0}/3", _saveMcFrameCount);
        }
        UpdateSaveMcFrameButtonsUi();
        RenderSaveMcGrid();
        SyncSaveMcBiosVisuals();
    }

    private void OnSaveMcToolPencilClick(object? sender, RoutedEventArgs e)
    {
        _saveMcActiveTool = 0;
        UpdateSaveMcToolsUi();
    }

    private void OnSaveMcToolFillClick(object? sender, RoutedEventArgs e)
    {
        _saveMcActiveTool = 1;
        UpdateSaveMcToolsUi();
    }

    private void OnSaveMcToolEyedropperClick(object? sender, RoutedEventArgs e)
    {
        _saveMcActiveTool = 2;
        UpdateSaveMcToolsUi();
    }

    private void OnSaveMcToolClearClick(object? sender, RoutedEventArgs e)
    {
        for (int i = 0; i < 128; i++)
        {
            _saveMcIconPixels[_saveMcActiveFrame, i] = 0;
        }
        RenderSaveMcGrid();
        SyncSaveMcBiosVisuals();
        UpdateStatus("🧹 Quadro limpo com sucesso.", "#FAB387");
    }

    private void UpdateSaveMcToolsUi()
    {
        if (BtnSaveMcToolPencil != null)
        {
            BtnSaveMcToolPencil.Background = Tema.Pincel(_saveMcActiveTool == 0 ? "#89B4FA" : "#313244");
            BtnSaveMcToolPencil.Foreground = Tema.Pincel(_saveMcActiveTool == 0 ? "#11111B" : "#CDD6F4");
        }
        if (BtnSaveMcToolFill != null)
        {
            BtnSaveMcToolFill.Background = Tema.Pincel(_saveMcActiveTool == 1 ? "#89B4FA" : "#313244");
            BtnSaveMcToolFill.Foreground = Tema.Pincel(_saveMcActiveTool == 1 ? "#11111B" : "#CDD6F4");
        }
        if (BtnSaveMcToolEyedropper != null)
        {
            BtnSaveMcToolEyedropper.Background = Tema.Pincel(_saveMcActiveTool == 2 ? "#89B4FA" : "#313244");
            BtnSaveMcToolEyedropper.Foreground = Tema.Pincel(_saveMcActiveTool == 2 ? "#11111B" : "#CDD6F4");
        }
    }

    private void OnSaveMcGridPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DirectorSaveMcGridCanvas == null) return;
        var pt = e.GetPosition(DirectorSaveMcGridCanvas);
        int x = Math.Clamp((int)(pt.X / 16.0), 0, 15);
        int y = Math.Clamp((int)(pt.Y / 16.0), 0, 15);

        if (_saveMcActiveTool == 0)
        {
            SetSaveMcPixel(_saveMcActiveFrame, x, y, _saveMcSelectedColorIndex);
        }
        else if (_saveMcActiveTool == 1)
        {
            byte target = GetSaveMcPixel(_saveMcActiveFrame, x, y);
            FloodFillSaveMcPixel(_saveMcActiveFrame, x, y, target, _saveMcSelectedColorIndex);
        }
        else if (_saveMcActiveTool == 2)
        {
            _saveMcSelectedColorIndex = GetSaveMcPixel(_saveMcActiveFrame, x, y);
            RenderSaveMcPalette();
        }

        RenderSaveMcGrid();
        RenderSaveMcBiosIcon();
        UpdateSaveMcTelemetry();
    }

    private void OnSaveMcGridPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_saveMcActiveTool != 0 || DirectorSaveMcGridCanvas == null) return;
        var props = e.GetCurrentPoint(DirectorSaveMcGridCanvas).Properties;
        if (!props.IsLeftButtonPressed) return;

        var pt = e.GetPosition(DirectorSaveMcGridCanvas);
        int x = Math.Clamp((int)(pt.X / 16.0), 0, 15);
        int y = Math.Clamp((int)(pt.Y / 16.0), 0, 15);
        SetSaveMcPixel(_saveMcActiveFrame, x, y, _saveMcSelectedColorIndex);
        RenderSaveMcGrid();
        RenderSaveMcBiosIcon();
        UpdateSaveMcTelemetry();
    }

    private void FloodFillSaveMcPixel(int frame, int startX, int startY, byte targetCol, byte replaceCol)
    {
        if (targetCol == replaceCol) return;
        var queue = new Queue<(int X, int Y)>();
        queue.Enqueue((startX, startY));
        while (queue.Count > 0)
        {
            var (cx, cy) = queue.Dequeue();
            if (cx < 0 || cx >= 16 || cy < 0 || cy >= 16) continue;
            if (GetSaveMcPixel(frame, cx, cy) != targetCol) continue;
            SetSaveMcPixel(frame, cx, cy, replaceCol);
            queue.Enqueue((cx + 1, cy));
            queue.Enqueue((cx - 1, cy));
            queue.Enqueue((cx, cy + 1));
            queue.Enqueue((cx, cy - 1));
        }
    }

    private void RenderSaveMcGrid()
    {
        if (DirectorSaveMcGridCanvas == null) return;
        DirectorSaveMcGridCanvas.Children.Clear();
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                byte pxCol = GetSaveMcPixel(_saveMcActiveFrame, x, y);
                var cell = new Avalonia.Controls.Shapes.Rectangle
                {
                    Width = 15.0,
                    Height = 15.0,
                    Fill = new SolidColorBrush(Bgr555ToAvaloniaColor(_saveMcClutBgr555[pxCol])),
                    Stroke = new SolidColorBrush(Color.FromArgb(60, 49, 50, 68)),
                    StrokeThickness = 1.0
                };
                Canvas.SetLeft(cell, x * 16.0);
                Canvas.SetTop(cell, y * 16.0);
                DirectorSaveMcGridCanvas.Children.Add(cell);
            }
        }
    }

    private void RenderSaveMcPalette()
    {
        if (DirectorSaveMcPaletteContainer == null) return;
        DirectorSaveMcPaletteContainer.Children.Clear();
        for (int i = 0; i < 16; i++)
        {
            byte colIdx = (byte)i;
            var btn = new Button
            {
                Width = 26.0,
                Height = 26.0,
                Margin = new Thickness(1.0),
                Padding = new Thickness(0.0),
                Background = new SolidColorBrush(Bgr555ToAvaloniaColor(_saveMcClutBgr555[colIdx])),
                BorderBrush = Tema.Pincel(colIdx == _saveMcSelectedColorIndex ? "#FAB387" : "#313244"),
                BorderThickness = new Thickness(colIdx == _saveMcSelectedColorIndex ? 2.5 : 1.0),
                CornerRadius = new CornerRadius(3.0)
            };
            btn.Click += (_, _) =>
            {
                _saveMcSelectedColorIndex = colIdx;
                RenderSaveMcPalette();
            };
            DirectorSaveMcPaletteContainer.Children.Add(btn);
        }
    }

    private void SyncSaveMcBiosVisuals()
    {
        if (DirectorSaveMcBiosCanvas == null) return;
        DirectorSaveMcBiosCanvas.Children.Clear();

        for (double sy = 0; sy < 140.0; sy += 3.0)
        {
            var line = new Avalonia.Controls.Shapes.Line
            {
                StartPoint = new Point(0, sy),
                EndPoint = new Point(320, sy),
                Stroke = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)),
                StrokeThickness = 1.0
            };
            DirectorSaveMcBiosCanvas.Children.Add(line);
        }

        var iconBorder = new Avalonia.Controls.Shapes.Rectangle
        {
            Width = 68.0,
            Height = 68.0,
            Stroke = Tema.Pincel("#45475A"),
            StrokeThickness = 1.0,
            Fill = Tema.Pincel("#11111B")
        };
        Canvas.SetLeft(iconBorder, 18.0);
        Canvas.SetTop(iconBorder, 33.0);
        DirectorSaveMcBiosCanvas.Children.Add(iconBorder);

        RenderSaveMcBiosIcon();

        var txtTitle = new TextBlock
        {
            Text = _saveMcTitle,
            FontWeight = FontWeight.Bold,
            FontSize = 12,
            Foreground = Tema.Pincel("#CDD6F4")
        };
        Canvas.SetLeft(txtTitle, 96.0);
        Canvas.SetTop(txtTitle, 36.0);
        DirectorSaveMcBiosCanvas.Children.Add(txtTitle);

        var txtProd = new TextBlock
        {
            Text = _saveMcProductCode,
            FontSize = 11,
            Foreground = Tema.Pincel("#FAB387")
        };
        Canvas.SetLeft(txtProd, 96.0);
        Canvas.SetTop(txtProd, 58.0);
        DirectorSaveMcBiosCanvas.Children.Add(txtProd);

        var txtFrames = new TextBlock
        {
            Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, "Quadro: {0} / {1} (Animado ~4 FPS)", _saveMcAnimFrame + 1, _saveMcFrameCount),
            FontSize = 10,
            Foreground = Tema.Pincel("#A6ADC8")
        };
        Canvas.SetLeft(txtFrames, 96.0);
        Canvas.SetTop(txtFrames, 80.0);
        DirectorSaveMcBiosCanvas.Children.Add(txtFrames);

        UpdateSaveMcTelemetry();
    }

    private void RenderSaveMcBiosIcon()
    {
        if (DirectorSaveMcBiosCanvas == null) return;

        for (int i = DirectorSaveMcBiosCanvas.Children.Count - 1; i >= 0; i--)
        {
            if (DirectorSaveMcBiosCanvas.Children[i] is Avalonia.Controls.Shapes.Rectangle r && Equals(r.Tag, "SaveMcBiosPixel"))
            {
                DirectorSaveMcBiosCanvas.Children.RemoveAt(i);
            }
        }

        int frameToDraw = Math.Clamp(_saveMcAnimFrame, 0, _saveMcFrameCount - 1);
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                byte col = GetSaveMcPixel(frameToDraw, x, y);
                var pxRect = new Avalonia.Controls.Shapes.Rectangle
                {
                    Width = 4.0,
                    Height = 4.0,
                    Fill = new SolidColorBrush(Bgr555ToAvaloniaColor(_saveMcClutBgr555[col])),
                    Tag = "SaveMcBiosPixel"
                };
                Canvas.SetLeft(pxRect, 20.0 + (x * 4.0));
                Canvas.SetTop(pxRect, 35.0 + (y * 4.0));
                DirectorSaveMcBiosCanvas.Children.Add(pxRect);
            }
        }
    }

    private void OnSaveMcTitleChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingSaveMcUi || DirectorSaveMcTitleBox == null) return;
        _saveMcTitle = DirectorSaveMcTitleBox.Text?.Trim() ?? string.Empty;
        if (_saveMcActiveSlotIndex >= 0 && _saveMcActiveSlotIndex < 15 && _saveMcSlots[_saveMcActiveSlotIndex] != null)
        {
            _saveMcSlots[_saveMcActiveSlotIndex].Title = _saveMcTitle;
        }
        SyncSaveMcBiosVisuals();
    }

    private void OnSaveMcProductCodeChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingSaveMcUi || DirectorSaveMcProductCodeBox == null) return;
        _saveMcProductCode = DirectorSaveMcProductCodeBox.Text?.Trim() ?? string.Empty;
        if (_saveMcActiveSlotIndex >= 0 && _saveMcActiveSlotIndex < 15 && _saveMcSlots[_saveMcActiveSlotIndex] != null)
        {
            _saveMcSlots[_saveMcActiveSlotIndex].ProductCode = _saveMcProductCode;
        }
        SyncSaveMcBiosVisuals();
    }

    private void RenderSaveMcSlotButtons()
    {
        if (DirectorSaveMcSlotsContainer == null) return;
        DirectorSaveMcSlotsContainer.Children.Clear();
        for (int i = 0; i < 15; i++)
        {
            int slotIdx = i;
            bool isActive = (_saveMcActiveSlotIndex == slotIdx);
            bool isOcc = _saveMcSlots[slotIdx] != null && _saveMcSlots[slotIdx].IsOccupied;
            var btn = new Button
            {
                Width = 26.0,
                Height = 22.0,
                Margin = new Thickness(1.0),
                Padding = new Thickness(0),
                Content = string.Format(System.Globalization.CultureInfo.InvariantCulture, "S{0}", slotIdx + 1),
                FontSize = 9.0,
                FontWeight = isActive ? FontWeight.Bold : FontWeight.Normal,
                Foreground = new SolidColorBrush(isActive ? Color.Parse("#11111B") : Color.Parse("#CDD6F4")),
                Background = new SolidColorBrush(isActive ? Color.Parse("#89B4FA") : (isOcc ? Color.Parse("#2D4B37") : Color.Parse("#23232D"))),
                BorderBrush = new SolidColorBrush(isActive ? Color.Parse("#F9E2AF") : Color.Parse("#313244")),
                BorderThickness = new Thickness(isActive ? 2.0 : 1.0),
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center
            };
            btn.Click += (_, _) => OnSaveMcSlotButtonClick(slotIdx);
            DirectorSaveMcSlotsContainer.Children.Add(btn);
        }
    }

    private void OnSaveMcSlotButtonClick(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= 15 || _saveMcSlots[slotIndex] == null) return;
        _saveMcActiveSlotIndex = slotIndex;
        var slot = _saveMcSlots[slotIndex];
        _isUpdatingSaveMcUi = true;
        if (slot.IsOccupied)
        {
            _saveMcTitle = slot.Title;
            _saveMcProductCode = slot.ProductCode;
        }
        else
        {
            _saveMcTitle = string.Format(System.Globalization.CultureInfo.InvariantCulture, "SLOT {0:D2} (VAZIO)", slotIndex + 1);
            _saveMcProductCode = "BASLUS-00000";
        }
        if (DirectorSaveMcTitleBox != null) DirectorSaveMcTitleBox.Text = _saveMcTitle;
        if (DirectorSaveMcProductCodeBox != null) DirectorSaveMcProductCodeBox.Text = _saveMcProductCode;
        _isUpdatingSaveMcUi = false;

        RenderSaveMcSlotButtons();
        SyncSaveMcBiosVisuals();
        UpdateSaveMcCapacityBadge();
    }

    private void UpdateSaveMcCapacityBadge()
    {
        if (DirectorSaveMcCapacityBadge == null) return;
        int usedBlocks = 0;
        for (int i = 0; i < 15; i++)
        {
            if (_saveMcSlots[i] != null && _saveMcSlots[i].IsOccupied)
            {
                usedBlocks += _saveMcSlots[i].BlockCount;
            }
        }
        int usedKb = usedBlocks * 8;
        DirectorSaveMcCapacityBadge.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "💾 Cartão: {0} de 15 blocos usados ({1} KB de 120 KB)",
            usedBlocks, usedKb);
    }

    private void UpdateSaveMcTelemetry()
    {
        if (DirectorSaveMcChecksumBadge == null) return;
        DirectorSaveMcChecksumBadge.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "Magic: 'SC' | Tipo: 0x{0:X2} ({1} quadro(s) de ícone) | 1 bloco (8 KB) | arquivo: {2}",
            0x10 | Math.Clamp(_saveMcFrameCount, 1, 3), Math.Clamp(_saveMcFrameCount, 1, 3), _saveMcProductCode);
    }

    /// <summary>Projeto em edição: destino de todos os exportadores de código (DT-44: nunca a pasta atual).</summary>
    private string ActiveProjectDir() => string.IsNullOrWhiteSpace(_currentProjectPath) ? ProjectContext.ProjectDir : _currentProjectPath;

    private byte[] BuildSaveMcHeader()
    {
        int frames = Math.Clamp(_saveMcFrameCount, 1, 3);
        var icons = new byte[frames][];
        for (int f = 0; f < frames; f++)
        {
            icons[f] = new byte[128];
            for (int i = 0; i < 128; i++)
            {
                icons[f][i] = _saveMcIconPixels[f, i];
            }
        }
        return MemoryCardFormat.BuildSaveHeader(new SaveHeaderInfo(_saveMcTitle, (ushort[])_saveMcClutBgr555.Clone(), icons));
    }

    private void ReportSaveMcExport(string message, bool ok)
    {
        if (DirectorSaveMcExportFeedback != null)
        {
            DirectorSaveMcExportFeedback.Text = (ok ? "✔ " : "✖ ") + message;
        }
        AppendLog((ok ? "✔ [MEMORY CARD]: " : "✖ [MEMORY CARD]: ") + message);
        if (ok) UpdateStatus("✔ " + message, "#A6E3A1");
    }

    private void OnExportSaveMcCSourceClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            string dir = ActiveProjectDir();
            string code = MemoryCardFormat.GenerateCSource(_saveMcProductCode, _saveMcTitle, BuildSaveMcHeader());
            Directory.CreateDirectory(Path.Combine(dir, "src"));
            Directory.CreateDirectory(Path.Combine(dir, "include"));
            File.WriteAllText(Path.Combine(dir, "src", "save_mc_data.c"), code.Replace("\r\n", "\n", StringComparison.Ordinal));
            File.WriteAllText(Path.Combine(dir, "include", "save_mc_data.h"), MemoryCardFormat.GenerateCHeader());
            ReportSaveMcExport($"src/save_mc_data.c e include/save_mc_data.h gravados em {Path.GetFileName(dir)} (arquivo no cartão: {_saveMcProductCode}).", true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ReportSaveMcExport(ex.Message, false);
        }
    }

    /// <summary>
    /// Gera uma imagem de cartão (.mcd, 128 KB) com o save do projeto (cabeçalho + dados zerados), para
    /// conferir o ícone e o título no gerenciador de memory card da BIOS de um emulador.
    /// </summary>
    private void OnExportSaveMcBinaryClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            byte[] block = new byte[MemoryCardFormat.BlockSize];
            BuildSaveMcHeader().CopyTo(block, 0);
            byte[] card = MemoryCardFormat.BuildCardImage([new MemoryCardFile(_saveMcProductCode, block)]);
            var (problems, _) = MemoryCardFormat.Validate(card);
            if (problems.Count > 0)
            {
                ReportSaveMcExport("imagem gerada é inválida: " + string.Join("; ", problems), false);
                return;
            }
            string outDir = Path.Combine(ActiveProjectDir(), "output");
            Directory.CreateDirectory(outDir);
            File.WriteAllBytes(Path.Combine(outDir, "memcard_preview.mcd"), card);
            ReportSaveMcExport("output/memcard_preview.mcd (128 KB) gravado; carregue como memory card no emulador para ver o ícone na BIOS.", true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ReportSaveMcExport(ex.Message, false);
        }
    }

    #endregion
}
