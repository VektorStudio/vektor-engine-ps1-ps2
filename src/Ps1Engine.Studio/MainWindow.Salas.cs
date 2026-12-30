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

/// <summary>MainWindow — Grafo de salas e compilador C (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Editor Dinâmico de Grafo de Salas (Room Graph) e Compilador C MIPS

    private void InitRoomGraph()
    {
        LoadRoomGraphsCache();
        SyncGraphFromWorldFile(); // rooms.json do projeto é a fonte do mundo (MainWindow.Mundo.cs)
    }

    private static readonly System.Text.Json.JsonSerializerOptions RoomGraphJsonOptions = new()
    {
        WriteIndented = true
    };

    public void SaveRoomGraphsCache()
    {
        try
        {
            if (_projectGraphs.Count > 0 && _currentGraphIndex >= 0 && _currentGraphIndex < _projectGraphs.Count)
            {
                var cur = _projectGraphs[_currentGraphIndex];
                cur.Title = _roomGraphTitle;
                cur.Nodes = new List<RoomGraphNode>(_roomNodes);
                cur.Connections = new List<RoomGraphConnection>(_roomConnections);
            }

            string projectCacheDir = Path.Combine(ProjectContext.ProjectDir, "cache");
            string globalCacheDir = Path.Combine(Directory.GetCurrentDirectory(), "cache");
            Directory.CreateDirectory(projectCacheDir);
            Directory.CreateDirectory(globalCacheDir);

            string json = System.Text.Json.JsonSerializer.Serialize(_projectGraphs, RoomGraphJsonOptions);

            string projFile = Path.Combine(projectCacheDir, "room_graphs.json");
            string globalFile = Path.Combine(globalCacheDir, "room_graphs.json");

            File.WriteAllText(projFile, json);
            File.WriteAllText(globalFile, json);

            AppendLog($"💾 Cache Grafo: {_projectGraphs.Count} grafos salvos com sucesso no cache do projeto ({projFile}).");
            WriteWorldFile();
            RefreshViewportRoomList();
        }
        catch (Exception ex)
        {
            AppendLog($"⚠️ Erro ao salvar cache de grafos: {ex.Message}");
        }
    }

    public void LoadRoomGraphsCache()
    {
        try
        {
            string projFile = Path.Combine(ProjectContext.ProjectDir, "cache", "room_graphs.json");
            string globalFile = Path.Combine(Directory.GetCurrentDirectory(), "cache", "room_graphs.json");
            string? targetFile = File.Exists(projFile) ? projFile : (File.Exists(globalFile) ? globalFile : null);

            _projectGraphs.Clear();
            if (targetFile != null)
            {
                string json = File.ReadAllText(targetFile);
                var loaded = System.Text.Json.JsonSerializer.Deserialize<List<RoomGraphDocument>>(json, RoomGraphJsonOptions);
                if (loaded != null && loaded.Count > 0)
                {
                    _projectGraphs.AddRange(loaded.Take(MAX_PROJECT_GRAPHS));
                    for (int i = 0; i < _projectGraphs.Count; i++)
                    {
                        var g = _projectGraphs[i];
                        if (g.BoundsWidth <= 0) g.BoundsWidth = 640;
                        if (g.BoundsHeight <= 0) g.BoundsHeight = 420;
                        if (g.BoundsX <= 0 && g.BoundsY <= 0)
                        {
                            g.BoundsX = 30 + (i % 3) * 680;
                            g.BoundsY = 30 + (i / 3) * 460;
                        }
                    }
                    AppendLog($"📂 Cache Grafo: {_projectGraphs.Count} grafos restaurados do cache do projeto ({targetFile}).");
                }
            }

            if (_projectGraphs.Count == 0)
            {
                var defaultDoc = new RoomGraphDocument
                {
                    Title = "Mansão Principal",
                    Nodes = new List<RoomGraphNode>
                    {
                        new RoomGraphNode
                        {
                            Id = 1,
                            Name = "Sala 1 (Hall de Entrada)",
                            TmdAsset = "assets/models/hall.tmd",
                            TimAsset = "assets/textures/hall.tim",
                            CanvasX = 60,
                            CanvasY = 80,
                            Width = 180,
                            Height = 90,
                            EstimatedRamBytes = 65536,
                            CddaTrack = 2,
                            ReverbMode = 1
                        },
                        new RoomGraphNode
                        {
                            Id = 2,
                            Name = "Sala 2 (Corredor Leste)",
                            TmdAsset = "assets/models/corridor.tmd",
                            TimAsset = "assets/textures/corridor.tim",
                            CanvasX = 360,
                            CanvasY = 140,
                            Width = 180,
                            Height = 90,
                            EstimatedRamBytes = 65536,
                            CddaTrack = 3,
                            ReverbMode = 3
                        }
                    },
                    Connections = new List<RoomGraphConnection>
                    {
                        new RoomGraphConnection
                        {
                            FromRoomId = 1,
                            ToRoomId = 2,
                            TransitionType = 1
                        }
                    }
                };
                _projectGraphs.Add(defaultDoc);
                SaveRoomGraphsCache();
            }

            RefreshGraphSelectorUi();
            ActivateGraphIndex(0);
        }
        catch (Exception ex)
        {
            AppendLog($"⚠️ Erro ao carregar cache de grafos: {ex.Message}");
        }
    }

    private void RefreshGraphSelectorUi()
    {
        if (GraphSelectorComboBox == null) return;
        GraphSelectorComboBox.Items.Clear();
        for (int i = 0; i < _projectGraphs.Count; i++)
        {
            GraphSelectorComboBox.Items.Add($"Grafo {i + 1}: {_projectGraphs[i].Title}");
        }
        if (_projectGraphs.Count > 0)
        {
            GraphSelectorComboBox.SelectedIndex = Math.Clamp(_currentGraphIndex, 0, _projectGraphs.Count - 1);
        }
    }

    private void ActivateGraphIndex(int index)
    {
        if (index < 0 || index >= _projectGraphs.Count) return;
        _currentGraphIndex = index;
        var doc = _projectGraphs[index];

        _roomGraphTitle = doc.Title;
        if (RoomGraphTitleTextBox != null) RoomGraphTitleTextBox.Text = doc.Title;

        _roomNodes.Clear();
        _roomNodes.AddRange(doc.Nodes);
        _roomConnections.Clear();
        _roomConnections.AddRange(doc.Connections);

        _selectedRoomNode = _roomNodes.FirstOrDefault();
        _isConnectingNodes = false;
        _connectionSourceNode = null;

        UpdatePropPanelUi();
        RenderRoomGraph();
    }

    private void OnGraphSelectorSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (GraphSelectorComboBox == null || GraphSelectorComboBox.SelectedIndex < 0) return;
        int newIdx = GraphSelectorComboBox.SelectedIndex;
        if (newIdx != _currentGraphIndex && newIdx < _projectGraphs.Count)
        {
            // Salva o atual antes de trocar
            if (_projectGraphs.Count > 0 && _currentGraphIndex >= 0 && _currentGraphIndex < _projectGraphs.Count)
            {
                var cur = _projectGraphs[_currentGraphIndex];
                cur.Title = _roomGraphTitle;
                cur.Nodes = new List<RoomGraphNode>(_roomNodes);
                cur.Connections = new List<RoomGraphConnection>(_roomConnections);
            }
            ActivateGraphIndex(newIdx);
            AppendLog($"🗺 Grafo ativo alternado para: '{_roomGraphTitle}' ({_currentGraphIndex + 1}/{_projectGraphs.Count}).");
        }
    }

    private void OnToggleAllGraphsViewClick(object? sender, RoutedEventArgs e)
    {
        _showAllGraphsOnSameScreen = !_showAllGraphsOnSameScreen;
        if (BtnToggleAllGraphsView != null)
        {
            if (_showAllGraphsOnSameScreen)
            {
                BtnToggleAllGraphsView.Background = Tema.Pincel("#A6E3A1");
                BtnToggleAllGraphsView.Foreground = Tema.Pincel("#11111B");
                BtnToggleAllGraphsView.Content = "🌐 Todos na Tela [ATIVO]";
                UpdateStatus("🌐 Modo Visão Unificada ativado: Todos os grafos do projeto exibidos no mesmo canvas.");
                AppendLog($"🌐 Visão Unificada ativada: {_projectGraphs.Count} grafos renderizados conjuntamente.");
            }
            else
            {
                BtnToggleAllGraphsView.Background = Tema.Pincel("#313244");
                BtnToggleAllGraphsView.Foreground = Tema.Pincel("#89DCEB");
                BtnToggleAllGraphsView.Content = "🌐 Todos na Tela";
                UpdateStatus($"🗺 Exibindo grafo isolado: '{_roomGraphTitle}'.");
                AppendLog($"🗺 Retornado à visão isolada do grafo '{_roomGraphTitle}'.");
            }
        }
        RenderRoomGraph();
    }

    private void OnSaveRoomGraphsCacheClick(object? sender, RoutedEventArgs e)
    {
        SaveRoomGraphsCache();
        UpdateStatus("💾 Coleção de até 300 grafos salva no cache com sucesso.");
    }

    private void UpdatePropPanelUi()
    {
        if (_selectedRoomNode == null)
        {
            if (PropRoomNameTextBox != null) PropRoomNameTextBox.Text = string.Empty;
            if (PropRoomWidthTextBox != null) PropRoomWidthTextBox.Text = string.Empty;
            if (PropRoomHeightTextBox != null) PropRoomHeightTextBox.Text = string.Empty;
            if (PropRoomTmdTextBox != null) PropRoomTmdTextBox.Text = string.Empty;
            if (PropRoomTimTextBox != null) PropRoomTimTextBox.Text = string.Empty;
            if (PropRoomInfoText != null) PropRoomInfoText.Text = "Nenhuma sala selecionada.";
            return;
        }

        if (PropRoomNameTextBox != null) PropRoomNameTextBox.Text = _selectedRoomNode.Name;
        if (PropRoomWidthTextBox != null) PropRoomWidthTextBox.Text = ((int)_selectedRoomNode.Width).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (PropRoomHeightTextBox != null) PropRoomHeightTextBox.Text = ((int)_selectedRoomNode.Height).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (PropRoomTmdTextBox != null) PropRoomTmdTextBox.Text = _selectedRoomNode.TmdAsset;
        if (PropRoomTimTextBox != null) PropRoomTimTextBox.Text = _selectedRoomNode.TimAsset;

        int outgoingPortals = _roomConnections.Count(c => c.FromRoomId == _selectedRoomNode.Id);
        if (PropRoomInfoText != null)
        {
            PropRoomInfoText.Text = $"ID: {_selectedRoomNode.Id} | RAM: {_selectedRoomNode.EstimatedRamBytes / 1024} KB\n" +
                                   $"Tamanho: {_selectedRoomNode.Width:0}x{_selectedRoomNode.Height:0} px\n" +
                                   $"AABB: [{_selectedRoomNode.MinX}, {_selectedRoomNode.MaxX}] Q12\n" +
                                   $"Portais de Saída: {outgoingPortals}";
        }
    }

    private void OnPropRoomNameChanged(object? sender, TextChangedEventArgs e)
    {
        if (_selectedRoomNode == null || PropRoomNameTextBox == null) return;
        _selectedRoomNode.Name = PropRoomNameTextBox.Text?.Trim() ?? $"Sala {_selectedRoomNode.Id}";
        RenderRoomGraph();
        SaveRoomGraphsCache();
    }

    private void OnPropRoomWidthChanged(object? sender, TextChangedEventArgs e)
    {
        if (_selectedRoomNode == null || PropRoomWidthTextBox == null) return;
        if (double.TryParse(PropRoomWidthTextBox.Text, out double w) && w >= 60.0 && w <= 800.0)
        {
            _selectedRoomNode.Width = w;
            RenderRoomGraph();
            SaveRoomGraphsCache();
        }
    }

    private void OnPropRoomHeightChanged(object? sender, TextChangedEventArgs e)
    {
        if (_selectedRoomNode == null || PropRoomHeightTextBox == null) return;
        if (double.TryParse(PropRoomHeightTextBox.Text, out double h) && h >= 40.0 && h <= 600.0)
        {
            _selectedRoomNode.Height = h;
            RenderRoomGraph();
            SaveRoomGraphsCache();
        }
    }

    private void OnPropRoomTmdChanged(object? sender, TextChangedEventArgs e)
    {
        if (_selectedRoomNode == null || PropRoomTmdTextBox == null) return;
        _selectedRoomNode.TmdAsset = PropRoomTmdTextBox.Text?.Trim() ?? "assets/models/room.tmd";
        RenderRoomGraph();
        SaveRoomGraphsCache();
    }

    private void OnPropRoomTimChanged(object? sender, TextChangedEventArgs e)
    {
        if (_selectedRoomNode == null || PropRoomTimTextBox == null) return;
        _selectedRoomNode.TimAsset = PropRoomTimTextBox.Text?.Trim() ?? "assets/textures/room.tim";
        RenderRoomGraph();
        SaveRoomGraphsCache();
    }

    private void OnPropTransitionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_selectedRoomNode == null || PropTransitionCombo == null) return;
        uint trans = (uint)PropTransitionCombo.SelectedIndex;
        foreach (var conn in _roomConnections.Where(c => c.FromRoomId == _selectedRoomNode.Id))
        {
            conn.TransitionType = trans;
        }
        RenderRoomGraph();
        SaveRoomGraphsCache();
    }

    private void OnRoomGraphTitleChanged(object? sender, TextChangedEventArgs e)
    {
        _roomGraphTitle = RoomGraphTitleTextBox?.Text?.Trim() ?? "Mansão Principal";
        if (_projectGraphs.Count > 0 && _currentGraphIndex >= 0 && _currentGraphIndex < _projectGraphs.Count)
        {
            _projectGraphs[_currentGraphIndex].Title = _roomGraphTitle;
            if (GraphSelectorComboBox != null && GraphSelectorComboBox.Items.Count > _currentGraphIndex)
            {
                GraphSelectorComboBox.Items[_currentGraphIndex] = $"Grafo {_currentGraphIndex + 1}: {_roomGraphTitle}";
            }
            SaveRoomGraphsCache();
        }
    }

    private void OnNewRoomGraphClick(object? sender, RoutedEventArgs e)
    {
        if (_projectGraphs.Count >= MAX_PROJECT_GRAPHS)
        {
            AppendLog($"⚠️ Limite de {MAX_PROJECT_GRAPHS} grafos atingido no mesmo projeto.");
            UpdateStatus($"✖ Limite de {MAX_PROJECT_GRAPHS} grafos alcançado.");
            return;
        }

        // Salva grafo atual
        if (_projectGraphs.Count > 0 && _currentGraphIndex >= 0 && _currentGraphIndex < _projectGraphs.Count)
        {
            var cur = _projectGraphs[_currentGraphIndex];
            cur.Title = _roomGraphTitle;
            cur.Nodes = new List<RoomGraphNode>(_roomNodes);
            cur.Connections = new List<RoomGraphConnection>(_roomConnections);
        }

        int newGraphNum = _projectGraphs.Count + 1;
        var newDoc = new RoomGraphDocument
        {
            Title = $"Grafo {newGraphNum}",
            Nodes = new List<RoomGraphNode>
            {
                new RoomGraphNode
                {
                    Id = 1,
                    Name = "Sala 1 (Raiz)",
                    TmdAsset = "assets/models/room1.tmd",
                    TimAsset = "assets/textures/room1.tim",
                    CanvasX = 80,
                    CanvasY = 80,
                    Width = 180,
                    Height = 90,
                    EstimatedRamBytes = 65536
                }
            },
            Connections = new List<RoomGraphConnection>()
        };

        _projectGraphs.Add(newDoc);
        RefreshGraphSelectorUi();
        ActivateGraphIndex(_projectGraphs.Count - 1);
        SaveRoomGraphsCache();

        AppendLog($"✨ Novo Grafo '{newDoc.Title}' criado com sucesso ({_projectGraphs.Count}/{MAX_PROJECT_GRAPHS}).");
        UpdateStatus($"✨ Grafo {_projectGraphs.Count} de {MAX_PROJECT_GRAPHS} criado.");
    }

    private void OnAddRoomNodeClick(object? sender, RoutedEventArgs e)
    {
        uint newId = _roomNodes.Count > 0 ? _roomNodes.Max(n => n.Id) + 1 : 1;
        double nextX = 50.0 + ((_roomNodes.Count * 140.0) % 520.0);
        double nextY = 60.0 + (((_roomNodes.Count / 3) * 120.0) % 320.0);

        var newNode = new RoomGraphNode
        {
            Id = newId,
            Name = $"Sala {newId}",
            TmdAsset = $"assets/models/room{newId}.tmd",
            TimAsset = $"assets/textures/room{newId}.tim",
            CanvasX = nextX,
            CanvasY = nextY,
            Width = 180,
            Height = 90,
            EstimatedRamBytes = 65536
        };

        _roomNodes.Add(newNode);
        _selectedRoomNode = newNode;
        UpdatePropPanelUi();
        RenderRoomGraph();
        SaveRoomGraphsCache();
        AppendLog($"➕ Grafo: Adicionada '{newNode.Name}' (ID {newId}) em ({nextX:0}, {nextY:0}).");
        UpdateStatus($"➕ Sala {newId} adicionada ao grafo.");
    }

    private void OnConnectNodesToggleClick(object? sender, RoutedEventArgs e)
    {
        _isConnectingNodes = !_isConnectingNodes;
        if (_isConnectingNodes)
        {
            _connectionSourceNode = _selectedRoomNode;
            if (BtnConnectNodes != null) BtnConnectNodes.Background = Tema.Pincel("#A6E3A1");
            UpdateStatus(_connectionSourceNode != null
                ? $"🔗 Origem: '{_connectionSourceNode.Name}'. Clique no nó de destino."
                : "🔗 Clique na sala de origem para iniciar a ligação.");
        }
        else
        {
            _connectionSourceNode = null;
            if (BtnConnectNodes != null) BtnConnectNodes.Background = Tema.Pincel("#313244");
            UpdateStatus("Modo Seleção Ativo.");
        }
        RenderRoomGraph();
    }

    // DSU2 (16/11/2026): antes a sala sumia na hora, com as portas, e o grafo era gravado; agora pergunta antes
    private async void OnDeleteSelectedGraphElementClick(object? sender, RoutedEventArgs e) => await ApagarSalaEscolhidaAsync();

    internal async Task<bool> ApagarSalaEscolhidaAsync()
    {
        if (_selectedRoomNode != null)
        {
            RoomGraphNode alvo = _selectedRoomNode;
            int portas = _roomConnections.Count(c => c.FromRoomId == alvo.Id || c.ToRoomId == alvo.Id);
            string texto = $"A sala \"{alvo.Name}\" sai do grafo junto com as {portas} ligação(ões) dela, e o grafo é gravado na hora. "
                + "O arquivo da cena da sala continua na pasta scenes/ do projeto.";
            if (!await Confirmacao.Perguntar(this, "Apagar a sala?", texto, "Apagar a sala")) return false;
            if (!ReferenceEquals(_selectedRoomNode, alvo)) return false; // a escolha mudou enquanto a pergunta estava aberta
            uint delId = _selectedRoomNode.Id;
            string delName = _selectedRoomNode.Name;
            _roomConnections.RemoveAll(c => c.FromRoomId == delId || c.ToRoomId == delId);
            _roomNodes.Remove(_selectedRoomNode);
            _selectedRoomNode = _roomNodes.FirstOrDefault();
            _isConnectingNodes = false;
            _connectionSourceNode = null;
            if (BtnConnectNodes != null) BtnConnectNodes.Background = Tema.Pincel("#313244");
            UpdatePropPanelUi();
            RenderRoomGraph();
            SaveRoomGraphsCache();
            AppendLog($"🗑 Grafo: Nó '{delName}' (ID {delId}) e suas conexões foram excluídos.");
            UpdateStatus($"🗑 Sala '{delName}' removida.");
            return true;
        }
        UpdateStatus("Nenhuma sala selecionada para apagar.");
        return false;
    }

    private Avalonia.Media.Geometry CreateConnectionGeometry(RoomGraphNode fromNode, RoomGraphNode toNode)
    {
        double fromW = (fromNode.Width > 0 ? fromNode.Width : 180.0) * _roomGraphZoom;
        double fromH = (fromNode.Height > 0 ? fromNode.Height : 90.0) * _roomGraphZoom;
        double toW = (toNode.Width > 0 ? toNode.Width : 180.0) * _roomGraphZoom;
        double toH = (toNode.Height > 0 ? toNode.Height : 90.0) * _roomGraphZoom;

        double fromCenterX = (fromNode.CanvasX * _roomGraphZoom) + _roomGraphPanX + (fromW * 0.5);
        double fromCenterY = (fromNode.CanvasY * _roomGraphZoom) + _roomGraphPanY + (fromH * 0.5);
        double toCenterX = (toNode.CanvasX * _roomGraphZoom) + _roomGraphPanX + (toW * 0.5);
        double toCenterY = (toNode.CanvasY * _roomGraphZoom) + _roomGraphPanY + (toH * 0.5);

        double x1, y1, x2, y2;
        if (toCenterX >= fromCenterX)
        {
            x1 = (fromNode.CanvasX * _roomGraphZoom) + _roomGraphPanX + fromW;
            y1 = fromCenterY;
            x2 = (toNode.CanvasX * _roomGraphZoom) + _roomGraphPanX;
            y2 = toCenterY;
        }
        else
        {
            x1 = (fromNode.CanvasX * _roomGraphZoom) + _roomGraphPanX;
            y1 = fromCenterY;
            x2 = (toNode.CanvasX * _roomGraphZoom) + _roomGraphPanX + toW;
            y2 = toCenterY;
        }

        double dx = Math.Abs(x2 - x1);
        double cp1X = (toCenterX >= fromCenterX) ? x1 + Math.Max(30.0 * _roomGraphZoom, dx * 0.5) : x1 - Math.Max(30.0 * _roomGraphZoom, dx * 0.5);
        double cp2X = (toCenterX >= fromCenterX) ? x2 - Math.Max(30.0 * _roomGraphZoom, dx * 0.5) : x2 + Math.Max(30.0 * _roomGraphZoom, dx * 0.5);

        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return Avalonia.Media.Geometry.Parse(
            $"M {x1.ToString(inv)},{y1.ToString(inv)} C {cp1X.ToString(inv)},{y1.ToString(inv)} {cp2X.ToString(inv)},{y2.ToString(inv)} {x2.ToString(inv)},{y2.ToString(inv)}");
    }

    private void UpdateNodeVisualPosition(RoomGraphNode node)
    {
        if (_roomNodeVisuals.TryGetValue(node.Id, out var b))
        {
            double sx = (node.CanvasX * _roomGraphZoom) + _roomGraphPanX;
            double sy = (node.CanvasY * _roomGraphZoom) + _roomGraphPanY;
            Canvas.SetLeft(b, sx);
            Canvas.SetTop(b, sy);
        }
    }

    private void UpdateConnectionsForNode(RoomGraphNode node)
    {
        foreach (var conn in _roomConnections)
        {
            if (conn.FromRoomId == node.Id || conn.ToRoomId == node.Id)
            {
                if (_roomConnectionVisuals.TryGetValue(conn, out var path))
                {
                    var fn = _roomNodes.FirstOrDefault(n => n.Id == conn.FromRoomId);
                    var tn = _roomNodes.FirstOrDefault(n => n.Id == conn.ToRoomId);
                    if (fn != null && tn != null)
                    {
                        path.Data = CreateConnectionGeometry(fn, tn);
                    }
                }
            }
        }
    }

    private void UpdateAllVisualPositions()
    {
        foreach (var node in _roomNodes)
        {
            UpdateNodeVisualPosition(node);
        }
        foreach (var kvp in _roomConnectionVisuals)
        {
            var conn = kvp.Key;
            var path = kvp.Value;
            var fn = _roomNodes.FirstOrDefault(n => n.Id == conn.FromRoomId);
            var tn = _roomNodes.FirstOrDefault(n => n.Id == conn.ToRoomId);
            if (fn != null && tn != null)
            {
                path.Data = CreateConnectionGeometry(fn, tn);
            }
        }
    }

    private void UpdateRoomGraphStatus()
    {
        if (RoomGraphStatusText != null)
        {
            string mode = _isConnectingNodes
                ? "🔗 Conectando..."
                : (_isResizingRoomNode ? "📐 Redimensionando" : (_isDraggingRoomNode ? "🖐 Movendo Nó" : (_isPanningGraph ? "🧭 Pan" : "Seleção")));
            RoomGraphStatusText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Grafos: {0}/300 | Nós: {1} | Portais: {2} | Modo: {3} | Pan: ({4:0}, {5:0}) | Zoom: {6:0}%",
                _projectGraphs.Count, _roomNodes.Count, _roomConnections.Count, mode, _roomGraphPanX, _roomGraphPanY, _roomGraphZoom * 100.0);
        }
    }

    private void OnRoomGraphCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_isDraggingRoomNode || _isResizingRoomNode || RoomGraphCanvas == null) return;
        var props = e.GetCurrentPoint(RoomGraphCanvas).Properties;
        if (props.IsLeftButtonPressed || props.IsRightButtonPressed || props.IsMiddleButtonPressed)
        {
            _isPanningGraph = true;
            _canvasPanStartPointerPos = e.GetPosition(RoomGraphCanvas);
            _canvasPanStartPanX = _roomGraphPanX;
            _canvasPanStartPanY = _roomGraphPanY;
            e.Pointer.Capture(RoomGraphCanvas);
            UpdateRoomGraphStatus();
            e.Handled = true;
        }
    }

    private void OnRoomGraphCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_isResizingGraphFrame && _resizingGraphDoc != null && RoomGraphCanvas != null)
        {
            var curPos = e.GetPosition(RoomGraphCanvas);
            double deltaW = (curPos.X - _graphResizeStartPointerPos.X) / _roomGraphZoom;
            double deltaH = (curPos.Y - _graphResizeStartPointerPos.Y) / _roomGraphZoom;

            if (_activeGraphResizeBorderZone == 1 || _activeGraphResizeBorderZone == 3)
            {
                _resizingGraphDoc.BoundsWidth = Math.Clamp(_graphResizeStartWidth + deltaW, 300.0, 3000.0);
            }
            if (_activeGraphResizeBorderZone == 2 || _activeGraphResizeBorderZone == 3)
            {
                _resizingGraphDoc.BoundsHeight = Math.Clamp(_graphResizeStartHeight + deltaH, 200.0, 2000.0);
            }
            RenderRoomGraph();
            e.Handled = true;
            return;
        }

        if (_isResizingRoomNode && _resizingRoomNode != null && RoomGraphCanvas != null)
        {
            var curPos = e.GetPosition(RoomGraphCanvas);
            double deltaW = (curPos.X - _nodeResizeStartPointerPos.X) / _roomGraphZoom;
            double deltaH = (curPos.Y - _nodeResizeStartPointerPos.Y) / _roomGraphZoom;

            switch (_activeResizeBorderZone)
            {
                case 1: // Borda Direita
                    _resizingRoomNode.Width = Math.Clamp(_nodeResizeStartWidth + deltaW, 80.0, 800.0);
                    break;
                case 2: // Borda Inferior
                    _resizingRoomNode.Height = Math.Clamp(_nodeResizeStartHeight + deltaH, 50.0, 600.0);
                    break;
                case 3: // Canto Inferior Direito
                    _resizingRoomNode.Width = Math.Clamp(_nodeResizeStartWidth + deltaW, 80.0, 800.0);
                    _resizingRoomNode.Height = Math.Clamp(_nodeResizeStartHeight + deltaH, 50.0, 600.0);
                    break;
                case 4: // Borda Esquerda
                    {
                        double newW = Math.Clamp(_nodeResizeStartWidth - deltaW, 80.0, 800.0);
                        _resizingRoomNode.CanvasX = _nodeResizeStartCanvasX + (_nodeResizeStartWidth - newW);
                        _resizingRoomNode.Width = newW;
                        break;
                    }
                case 5: // Borda Superior
                    {
                        double newH = Math.Clamp(_nodeResizeStartHeight - deltaH, 50.0, 600.0);
                        _resizingRoomNode.CanvasY = _nodeResizeStartCanvasY + (_nodeResizeStartHeight - newH);
                        _resizingRoomNode.Height = newH;
                        break;
                    }
            }

            if (_roomNodeVisuals.TryGetValue(_resizingRoomNode.Id, out var b))
            {
                b.Width = _resizingRoomNode.Width * _roomGraphZoom;
                b.Height = _resizingRoomNode.Height * _roomGraphZoom;
                Canvas.SetLeft(b, (_resizingRoomNode.CanvasX * _roomGraphZoom) + _roomGraphPanX);
                Canvas.SetTop(b, (_resizingRoomNode.CanvasY * _roomGraphZoom) + _roomGraphPanY);
            }

            UpdateConnectionsForNode(_resizingRoomNode);
            if (PropRoomWidthTextBox != null) PropRoomWidthTextBox.Text = ((int)_resizingRoomNode.Width).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (PropRoomHeightTextBox != null) PropRoomHeightTextBox.Text = ((int)_resizingRoomNode.Height).ToString(System.Globalization.CultureInfo.InvariantCulture);
            UpdateRoomGraphStatus();
            e.Handled = true;
            return;
        }

        if (_isDraggingRoomNode && _draggingRoomNode != null && RoomGraphCanvas != null)
        {
            var curPos = e.GetPosition(RoomGraphCanvas);
            double deltaX = (curPos.X - _nodeDragStartPointerPos.X) / _roomGraphZoom;
            double deltaY = (curPos.Y - _nodeDragStartPointerPos.Y) / _roomGraphZoom;

            _draggingRoomNode.CanvasX = _nodeDragStartNodeX + deltaX;
            _draggingRoomNode.CanvasY = _nodeDragStartNodeY + deltaY;

            UpdateNodeVisualPosition(_draggingRoomNode);
            UpdateConnectionsForNode(_draggingRoomNode);
            UpdateRoomGraphStatus();
            e.Handled = true;
            return;
        }

        if (_isPanningGraph && RoomGraphCanvas != null)
        {
            var curPos = e.GetPosition(RoomGraphCanvas);
            _roomGraphPanX = _canvasPanStartPanX + (curPos.X - _canvasPanStartPointerPos.X);
            _roomGraphPanY = _canvasPanStartPanY + (curPos.Y - _canvasPanStartPointerPos.Y);
            UpdateAllVisualPositions();
            UpdateRoomGraphStatus();
            e.Handled = true;
        }
    }

    private void OnRoomGraphCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_isResizingGraphFrame)
        {
            _isResizingGraphFrame = false;
            _resizingGraphDoc = null;
            SaveRoomGraphsCache();
            UpdateRoomGraphStatus();
        }

        if (_isResizingRoomNode)
        {
            _isResizingRoomNode = false;
            _resizingRoomNode = null;
            _activeResizeBorderZone = 0;
            SaveRoomGraphsCache();
            UpdatePropPanelUi();
            UpdateRoomGraphStatus();
        }

        if (_isDraggingRoomNode && _draggingRoomNode != null)
        {
            _isDraggingRoomNode = false;
            _draggingRoomNode = null;
            SaveRoomGraphsCache();
            UpdatePropPanelUi();
            UpdateRoomGraphStatus();
        }

        if (_isPanningGraph)
        {
            _isPanningGraph = false;
            e.Pointer.Capture(null);
            UpdateRoomGraphStatus();
            e.Handled = true;
        }
    }

    private void OnRoomGraphCanvasPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (RoomGraphCanvas == null) return;
        double oldZoom = _roomGraphZoom;
        double zoomDelta = e.Delta.Y > 0 ? 0.1 : -0.1;
        _roomGraphZoom = Math.Clamp(_roomGraphZoom + zoomDelta, 0.4, 2.2);

        var mousePos = e.GetPosition(RoomGraphCanvas);
        double factor = _roomGraphZoom / oldZoom;
        _roomGraphPanX = mousePos.X - (mousePos.X - _roomGraphPanX) * factor;
        _roomGraphPanY = mousePos.Y - (mousePos.Y - _roomGraphPanY) * factor;

        RenderRoomGraph();
        e.Handled = true;
    }

    private void OnResetRoomGraphViewClick(object? sender, RoutedEventArgs e)
    {
        _roomGraphPanX = 0.0;
        _roomGraphPanY = 0.0;
        _roomGraphZoom = 1.0;
        RenderRoomGraph();
        UpdateStatus("🎯 Visão do Grafo de Salas centralizada (Zoom 100%, Pan 0, 0).");
    }

    private void RenderRoomGraph()
    {
        if (RoomGraphCanvas == null) return;
        RoomGraphCanvas.Children.Clear();
        _roomNodeVisuals.Clear();
        _roomConnectionVisuals.Clear();

        // Salva estado atual do grafo selecionado
        if (_projectGraphs.Count > 0 && _currentGraphIndex >= 0 && _currentGraphIndex < _projectGraphs.Count)
        {
            var cur = _projectGraphs[_currentGraphIndex];
            cur.Title = _roomGraphTitle;
            cur.Nodes = new List<RoomGraphNode>(_roomNodes);
            cur.Connections = new List<RoomGraphConnection>(_roomConnections);
        }

        // 1. Grade de fundo para navegação espacial e percepção de arrasto
        double gridSpacing = 40.0 * _roomGraphZoom;
        if (gridSpacing >= 14.0)
        {
            double canvasWidth = Math.Max(RoomGraphCanvas.Bounds.Width, 2400.0);
            double canvasHeight = Math.Max(RoomGraphCanvas.Bounds.Height, 1600.0);
            double startGridX = (_roomGraphPanX % gridSpacing + gridSpacing) % gridSpacing;
            double startGridY = (_roomGraphPanY % gridSpacing + gridSpacing) % gridSpacing;

            var gridGeometry = new StreamGeometry();
            using (var ctx = gridGeometry.Open())
            {
                for (double gx = startGridX; gx < canvasWidth; gx += gridSpacing)
                {
                    ctx.BeginFigure(new Point(gx, 0), false);
                    ctx.LineTo(new Point(gx, canvasHeight));
                    ctx.EndFigure(false);
                }
                for (double gy = startGridY; gy < canvasHeight; gy += gridSpacing)
                {
                    ctx.BeginFigure(new Point(0, gy), false);
                    ctx.LineTo(new Point(canvasWidth, gy));
                    ctx.EndFigure(false);
                }
            }
            var gridPath = new Avalonia.Controls.Shapes.Path
            {
                Data = gridGeometry,
                Stroke = Tema.Pincel("#161822"),
                StrokeThickness = 1.0,
                IsHitTestVisible = false
            };
            RoomGraphCanvas.Children.Add(gridPath);
        }

        if (_showAllGraphsOnSameScreen)
        {
            // Renderiza TODOS os grafos do projeto no mesmo canvas
            for (int gIdx = 0; gIdx < _projectGraphs.Count; gIdx++)
            {
                var gDoc = _projectGraphs[gIdx];
                double fW = Math.Max(gDoc.BoundsWidth, 320.0);
                double fH = Math.Max(gDoc.BoundsHeight, 220.0);
                bool isCurG = (gIdx == _currentGraphIndex);

                var graphFrame = new Border
                {
                    Width = fW * _roomGraphZoom,
                    Height = fH * _roomGraphZoom,
                    Background = Tema.Pincel(isCurG ? "#141522" : "#0D0E15"),
                    BorderBrush = Tema.Pincel(isCurG ? "#89B4FA" : "#282936"),
                    BorderThickness = new Thickness(isCurG ? 2.0 : 1.0),
                    CornerRadius = new CornerRadius(8),
                    Opacity = 0.95
                };
                Canvas.SetLeft(graphFrame, (gDoc.BoundsX * _roomGraphZoom) + _roomGraphPanX);
                Canvas.SetTop(graphFrame, (gDoc.BoundsY * _roomGraphZoom) + _roomGraphPanY);

                var frameGrid = new Grid
                {
                    RowDefinitions = new RowDefinitions($"{26 * _roomGraphZoom}, *")
                };

                var frameHeader = new Border
                {
                    Background = Tema.Pincel(isCurG ? "#2A2B3D" : "#181825"),
                    CornerRadius = new CornerRadius(7, 7, 0, 0),
                    Padding = new Thickness(8, 4),
                    Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
                };
                var frameHeaderText = new TextBlock
                {
                    Text = $"🗺 Grafo {gIdx + 1}: {gDoc.Title} ({gDoc.Nodes.Count} salas)" + (isCurG ? " [ATIVO]" : ""),
                    Foreground = Tema.Pincel(isCurG ? "#89B4FA" : "#BAC2DE"),
                    FontSize = Math.Clamp(11 * _roomGraphZoom, 8, 15),
                    FontWeight = FontWeight.Bold
                };
                frameHeader.Child = frameHeaderText;
                int capturedIdx = gIdx;
                frameHeader.PointerPressed += (s, e) =>
                {
                    if (e.GetCurrentPoint(frameHeader).Properties.IsLeftButtonPressed)
                    {
                        ActivateGraphIndex(capturedIdx);
                        RefreshGraphSelectorUi();
                        e.Handled = true;
                    }
                };
                Grid.SetRow(frameHeader, 0);

                // Frame edge resize handlers (Right, Bottom, BottomRight)
                var frameGrip = new Border
                {
                    Width = 16,
                    Height = 16,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
                    Background = Brushes.Transparent,
                    Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.BottomRightCorner),
                    Child = new TextBlock
                    {
                        Text = "◢",
                        FontSize = 9,
                        Foreground = Tema.Pincel("#CBA6F7"),
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
                        Margin = new Thickness(0, 0, 2, 2)
                    }
                };
                frameGrip.PointerPressed += (s, e) =>
                {
                    if (!e.GetCurrentPoint(frameGrip).Properties.IsLeftButtonPressed) return;
                    _isResizingGraphFrame = true;
                    _resizingGraphDoc = gDoc;
                    _activeGraphResizeBorderZone = 3;
                    _graphResizeStartPointerPos = e.GetPosition(RoomGraphCanvas);
                    _graphResizeStartWidth = gDoc.BoundsWidth;
                    _graphResizeStartHeight = gDoc.BoundsHeight;
                    e.Pointer.Capture(frameGrip);
                    e.Handled = true;
                };

                frameGrid.Children.Add(frameHeader);
                frameGrid.Children.Add(frameGrip);
                graphFrame.Child = frameGrid;
                RoomGraphCanvas.Children.Add(graphFrame);

                // Conexões do grafo
                foreach (var conn in gDoc.Connections)
                {
                    var fromNode = gDoc.Nodes.FirstOrDefault(n => n.Id == conn.FromRoomId);
                    var toNode = gDoc.Nodes.FirstOrDefault(n => n.Id == conn.ToRoomId);
                    if (fromNode == null || toNode == null) continue;

                    string strokeColor = conn.TransitionType switch
                    {
                        0 => "#89B4FA",
                        1 => "#A6E3A1",
                        2 => "#F9E2AF",
                        _ => "#A6E3A1"
                    };

                    var path = new Avalonia.Controls.Shapes.Path
                    {
                        Stroke = Tema.Pincel(strokeColor),
                        StrokeThickness = Math.Max(1.5, 2.5 * _roomGraphZoom),
                        Data = CreateConnectionGeometry(fromNode, toNode)
                    };
                    RoomGraphCanvas.Children.Add(path);
                    _roomConnectionVisuals[conn] = path;
                }

                // Nós do grafo
                foreach (var node in gDoc.Nodes)
                {
                    RenderNodeCard(node, gIdx);
                }
            }
        }
        else
        {
            // Renderiza apenas as conexões do grafo ativo
            foreach (var conn in _roomConnections)
            {
                var fromNode = _roomNodes.FirstOrDefault(n => n.Id == conn.FromRoomId);
                var toNode = _roomNodes.FirstOrDefault(n => n.Id == conn.ToRoomId);
                if (fromNode == null || toNode == null) continue;

                string strokeColor = conn.TransitionType switch
                {
                    0 => "#89B4FA",
                    1 => "#A6E3A1",
                    2 => "#F9E2AF",
                    _ => "#A6E3A1"
                };

                var path = new Avalonia.Controls.Shapes.Path
                {
                    Stroke = Tema.Pincel(strokeColor),
                    StrokeThickness = Math.Max(1.5, 2.5 * _roomGraphZoom),
                    Data = CreateConnectionGeometry(fromNode, toNode)
                };
                RoomGraphCanvas.Children.Add(path);
                _roomConnectionVisuals[conn] = path;
            }

            // Renderiza os nós do grafo ativo
            foreach (var node in _roomNodes)
            {
                RenderNodeCard(node, _currentGraphIndex);
            }
        }

        UpdateRoomGraphStatus();
    }

    private void RenderNodeCard(RoomGraphNode node, int graphOwnerIndex)
    {
        if (RoomGraphCanvas == null) return;
        bool isSelected = node == _selectedRoomNode;
        bool isSource = node == _connectionSourceNode;

        double nodeW = (node.Width > 0 ? node.Width : 180.0) * _roomGraphZoom;
        double nodeH = (node.Height > 0 ? node.Height : 90.0) * _roomGraphZoom;

        var border = new Border
        {
            Width = nodeW,
            Height = nodeH,
            Background = Tema.Pincel("#181825"),
            BorderBrush = Tema.Pincel(isSelected ? "#F9E2AF" : (isSource ? "#A6E3A1" : "#313244")),
            BorderThickness = new Thickness(isSelected ? 2.5 : (isSource ? 2.0 : 1.0)),
            CornerRadius = new CornerRadius(6)
        };
        Canvas.SetLeft(border, (node.CanvasX * _roomGraphZoom) + _roomGraphPanX);
        Canvas.SetTop(border, (node.CanvasY * _roomGraphZoom) + _roomGraphPanY);

        var grid = new Grid
        {
            RowDefinitions = new RowDefinitions($"{24 * _roomGraphZoom}, *")
        };

        var header = new Border
        {
            Background = Tema.Pincel(isSelected ? "#3D3850" : "#2E4A7D"),
            CornerRadius = new CornerRadius(5, 5, 0, 0),
            Padding = new Thickness(6, 3)
        };
        var headerText = new TextBlock
        {
            Text = node.Name,
            Foreground = Tema.Pincel(Tema.Texto), // pelo tema: o branco fixo sumia no cabeçalho claro (DS3, 17/11)
            FontSize = Math.Clamp(11 * _roomGraphZoom, 8, 16),
            FontWeight = FontWeight.Bold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        header.Child = headerText;
        Grid.SetRow(header, 0);

        var body = new StackPanel
        {
            Margin = new Thickness(6, 4),
            Spacing = 2
        };
        var tmdText = new TextBlock { Text = $"TMD: {Path.GetFileName(node.TmdAsset)}", Foreground = Tema.Pincel("#BAC2DE"), FontSize = Math.Clamp(9 * _roomGraphZoom, 7, 14) };
        var timText = new TextBlock { Text = $"TIM: {Path.GetFileName(node.TimAsset)}", Foreground = Tema.Pincel("#BAC2DE"), FontSize = Math.Clamp(9 * _roomGraphZoom, 7, 14) };
        var infoText = new TextBlock { Text = $"RAM: {node.EstimatedRamBytes / 1024} KB | {node.Width:0}x{node.Height:0}", Foreground = Tema.Pincel("#A6ADC8"), FontSize = Math.Clamp(8 * _roomGraphZoom, 6, 12) };

        body.Children.Add(tmdText);
        body.Children.Add(timText);
        body.Children.Add(infoText);
        Grid.SetRow(body, 1);

        grid.Children.Add(header);
        grid.Children.Add(body);

        // 4 Bordas Redimensionáveis + Grip Canto Inferior Direito:
        // 1: Borda Direita
        var edgeRight = new Border
        {
            Width = 8,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Background = Brushes.Transparent,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.SizeWestEast)
        };
        edgeRight.PointerPressed += (s, e) =>
        {
            if (!e.GetCurrentPoint(edgeRight).Properties.IsLeftButtonPressed) return;
            StartNodeResize(node, 1, e);
            e.Handled = true;
        };

        // 2: Borda Inferior
        var edgeBottom = new Border
        {
            Height = 8,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
            Background = Brushes.Transparent,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.SizeNorthSouth)
        };
        edgeBottom.PointerPressed += (s, e) =>
        {
            if (!e.GetCurrentPoint(edgeBottom).Properties.IsLeftButtonPressed) return;
            StartNodeResize(node, 2, e);
            e.Handled = true;
        };

        // 4: Borda Esquerda
        var edgeLeft = new Border
        {
            Width = 8,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            Background = Brushes.Transparent,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.SizeWestEast)
        };
        edgeLeft.PointerPressed += (s, e) =>
        {
            if (!e.GetCurrentPoint(edgeLeft).Properties.IsLeftButtonPressed) return;
            StartNodeResize(node, 4, e);
            e.Handled = true;
        };

        // 5: Borda Superior
        var edgeTop = new Border
        {
            Height = 8,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Background = Brushes.Transparent,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.SizeNorthSouth)
        };
        edgeTop.PointerPressed += (s, e) =>
        {
            if (!e.GetCurrentPoint(edgeTop).Properties.IsLeftButtonPressed) return;
            StartNodeResize(node, 5, e);
            e.Handled = true;
        };

        // 3: Grip Canto Inferior Direito
        var resizeGrip = new Border
        {
            Width = 16,
            Height = 16,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
            Background = Brushes.Transparent,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.BottomRightCorner),
            Child = new TextBlock
            {
                Text = "◢",
                FontSize = 9,
                Foreground = Tema.Pincel("#89B4FA"),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 2, 2)
            }
        };
        resizeGrip.PointerPressed += (s, e) =>
        {
            if (!e.GetCurrentPoint(resizeGrip).Properties.IsLeftButtonPressed) return;
            StartNodeResize(node, 3, e);
            e.Handled = true;
        };

        grid.Children.Add(edgeRight);
        grid.Children.Add(edgeBottom);
        grid.Children.Add(edgeLeft);
        grid.Children.Add(edgeTop);
        grid.Children.Add(resizeGrip);
        border.Child = grid;

        // Manipulador de clique e início de arrasto no nó
        border.PointerPressed += (s, e) =>
        {
            var props = e.GetCurrentPoint(border).Properties;
            if (!props.IsLeftButtonPressed) return;

            if (_isConnectingNodes)
            {
                if (_connectionSourceNode == null)
                {
                    _connectionSourceNode = node;
                    UpdateStatus($"🔗 Conexão: Origem '{node.Name}'. Agora clique na sala de destino.");
                    RenderRoomGraph();
                }
                else if (_connectionSourceNode.Id != node.Id)
                {
                    if (!_roomConnections.Any(c => c.FromRoomId == _connectionSourceNode.Id && c.ToRoomId == node.Id))
                    {
                        _roomConnections.Add(new RoomGraphConnection
                        {
                            FromRoomId = _connectionSourceNode.Id,
                            ToRoomId = node.Id,
                            TransitionType = 1
                        });
                        AppendLog($"🔗 Grafo: Conexão criada de '{_connectionSourceNode.Name}' -> '{node.Name}'.");
                    }
                    _isConnectingNodes = false;
                    _connectionSourceNode = null;
                    if (BtnConnectNodes != null) BtnConnectNodes.Background = Tema.Pincel("#313244");
                    _selectedRoomNode = node;
                    UpdatePropPanelUi();
                    RenderRoomGraph();
                    SaveRoomGraphsCache();
                }
                e.Handled = true;
                return;
            }

            if (graphOwnerIndex != _currentGraphIndex && graphOwnerIndex >= 0 && graphOwnerIndex < _projectGraphs.Count)
            {
                ActivateGraphIndex(graphOwnerIndex);
                RefreshGraphSelectorUi();
            }

            _selectedRoomNode = node;
            UpdatePropPanelUi();

            // Inicia arrasto do nó
            _isDraggingRoomNode = true;
            _draggingRoomNode = node;
            _nodeDragStartPointerPos = e.GetPosition(RoomGraphCanvas);
            _nodeDragStartNodeX = node.CanvasX;
            _nodeDragStartNodeY = node.CanvasY;
            e.Pointer.Capture(border);
            UpdateRoomGraphStatus();
            RenderRoomGraph();
            e.Handled = true;
        };

        border.PointerMoved += (s, e) =>
        {
            if (_isDraggingRoomNode && _draggingRoomNode == node && RoomGraphCanvas != null)
            {
                var curPos = e.GetPosition(RoomGraphCanvas);
                double deltaX = (curPos.X - _nodeDragStartPointerPos.X) / _roomGraphZoom;
                double deltaY = (curPos.Y - _nodeDragStartPointerPos.Y) / _roomGraphZoom;

                node.CanvasX = _nodeDragStartNodeX + deltaX;
                node.CanvasY = _nodeDragStartNodeY + deltaY;

                UpdateNodeVisualPosition(node);
                UpdateConnectionsForNode(node);
                UpdateRoomGraphStatus();
                e.Handled = true;
            }
        };

        border.PointerReleased += (s, e) =>
        {
            if (_isDraggingRoomNode && _draggingRoomNode == node)
            {
                _isDraggingRoomNode = false;
                _draggingRoomNode = null;
                e.Pointer.Capture(null);
                UpdatePropPanelUi();
                UpdateRoomGraphStatus();
                SaveRoomGraphsCache();
                UpdateStatus(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "🗺 Sala '{0}' posicionada em ({1:0}, {2:0}).", node.Name, node.CanvasX, node.CanvasY));
                e.Handled = true;
            }
        };

        RoomGraphCanvas.Children.Add(border);
        _roomNodeVisuals[node.Id] = border;
    }

    private void StartNodeResize(RoomGraphNode node, int zone, PointerPressedEventArgs e)
    {
        _isResizingRoomNode = true;
        _resizingRoomNode = node;
        _activeResizeBorderZone = zone;
        _nodeResizeStartPointerPos = e.GetPosition(RoomGraphCanvas);
        _nodeResizeStartWidth = node.Width;
        _nodeResizeStartHeight = node.Height;
        _nodeResizeStartCanvasX = node.CanvasX;
        _nodeResizeStartCanvasY = node.CanvasY;
        if (e.Source is Avalonia.Input.IInputElement el)
        {
            e.Pointer.Capture(el);
        }
        UpdateRoomGraphStatus();
    }

    private void OnCompileRoomGraphClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            string projectDir = ProjectContext.ProjectDir;
            var result = RebuildRoomGraphTarget(projectDir);
            AppendLog($"Grafo de Salas '{_roomGraphTitle}': {result.Message}" + (result.HeaderWritten ? " (world_rooms.h atualizado)" : ""));
            UpdateStatus(result.DataWritten ? $"Grafo '{_roomGraphTitle}' gravado em world_rooms_data.c" : $"Grafo '{_roomGraphTitle}': nenhum dado gravado (ver log)");
        }
        catch (Exception ex)
        {
            AppendLog($"✖ Falha ao compilar Grafo de Salas: {ex.Message}");
            UpdateStatus($"✖ Erro ao compilar Grafo: {ex.Message}");
        }
    }

    /// <summary>
    /// Grava rooms.json e gera o mundo pelo WorldBuilder (TMD das salas a partir das cenas do Viewport, entidades,
    /// câmera, portais, include/world_rooms.h e src/world_rooms_data.c). Nunca sobrescreve src/world_rooms.c.
    /// </summary>
    private Ps1Engine.Core.World.WorldRoomsWriteResult RebuildRoomGraphTarget(string projectDir)
    {
        if (_roomNodes.Count == 0)
        {
            return new Ps1Engine.Core.World.WorldRoomsWriteResult(false, false, "Grafo de salas vazio: dados existentes mantidos.");
        }
        var world = BuildWorldFromEditors(projectDir);
        if (world == null) return new Ps1Engine.Core.World.WorldRoomsWriteResult(false, false, "Projeto sem rooms.json: mundo não gerado.");
        return world.Ok ? world.Code : new Ps1Engine.Core.World.WorldRoomsWriteResult(false, false, "Mundo com problemas: " + string.Join("; ", world.Problems));
    }

    #endregion
}
