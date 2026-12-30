using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Build;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// MainWindow — mundo do jogo (capítulo 3 do Viewport 3D). O arquivo <c>rooms.json</c> do projeto é a fonte única
/// das salas e portais: o Grafo de Salas e o Viewport editam o mesmo arquivo, e o F5 / <c>ps1cli assets</c> gera
/// o jogo a partir dele pelo <see cref="WorldBuilder"/> (TMD de cada sala, entidades, câmera, portais).
/// <list type="bullet">
/// <item>Ao abrir o projeto, o grafo com o título do mundo passa a refletir o <c>rooms.json</c> (criado no cache se
/// não existir); os outros grafos do cache ficam como estão.</item>
/// <item>Toda gravação do grafo regrava o <c>rooms.json</c> (nós → salas, ligações → portais).</item>
/// <item>No Viewport, escolher uma sala abre <c>scenes/sala_&lt;id&gt;.ps1scene.json</c>; trocar de sala ou apertar F5
/// grava a cena da sala antes.</item>
/// </list>
/// </summary>
public partial class MainWindow
{
    private bool _worldSyncReady;
    private uint? _viewportRoomId;
    private bool _syncingRoomUi;

    /// <summary>Sala aberta no Viewport (null = cena avulsa).</summary>
    internal uint? ViewportRoomId => _viewportRoomId;

    internal IReadOnlyList<RoomGraphNode> WorldRooms => _roomNodes;

    internal IReadOnlyList<RoomGraphConnection> WorldPortals => _roomConnections;

    // ------------------------------------------------------------------ rooms.json <-> grafo

    /// <summary>Depois de carregar o cache do grafo: o grafo do mundo passa a refletir o rooms.json e fica ativo.</summary>
    private void SyncGraphFromWorldFile()
    {
        _worldSyncReady = false;
        WorldFile? world = null;
        try
        {
            world = WorldFile.TryLoad(ProjectContext.ProjectDir);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            AppendLog($"⚠ rooms.json inválido, mantido como está (corrija ou apague): {ex.Message}");
            RefreshViewportRoomList();
            return; // não regrava por cima de um arquivo que não deu para ler
        }
        if (world != null)
        {
            int idx = _projectGraphs.FindIndex(g => g.Title == world.Title);
            RoomGraphDocument doc;
            if (idx < 0)
            {
                doc = new RoomGraphDocument { Title = world.Title };
                _projectGraphs.Insert(0, doc);
                idx = 0;
            }
            else
            {
                doc = _projectGraphs[idx];
            }
            var old = doc.Nodes.GroupBy(n => n.Id).ToDictionary(g => g.Key, g => g.First());
            doc.Nodes = world.Rooms.Select((r, i) => NodeFromRoom(r, old.GetValueOrDefault(r.Id), i)).ToList();
            doc.Connections = world.Portals.Select(p => new RoomGraphConnection
            {
                FromRoomId = p.From,
                ToRoomId = p.To,
                TransitionType = p.Transition,
                TriggerMin = (float[])p.TriggerMin.Clone(),
                TriggerMax = (float[])p.TriggerMax.Clone(),
                Spawn = (float[])p.Spawn.Clone(),
                RequiresItem = p.RequiresItem,
                LockedText = p.LockedText,
                PortaObjeto = p.PortaObjeto,
                PortaGraus = p.PortaGraus,
                SpawnYaw = p.SpawnYaw,
                TargetCameraZone = p.TargetCameraZone,
                Rotulo = p.Rotulo,
            }).ToList();
            RefreshGraphSelectorUi();
            ActivateGraphIndex(idx);
            AppendLog($"🗺 Mundo do projeto (rooms.json): {world.Rooms.Count} sala(s), {world.Portals.Count} portal(is) — grafo '{world.Title}' ativo.");
        }
        _worldSyncReady = true;
        RefreshViewportRoomList();
    }

    private static RoomGraphNode NodeFromRoom(WorldRoomDef r, RoomGraphNode? old, int index) => new()
    {
        Id = r.Id,
        Name = r.Name,
        Scene = r.Scene,
        TmdAsset = old?.TmdAsset ?? string.Empty,
        TimAsset = r.TimAsset,
        CanvasX = old?.CanvasX ?? 60 + (index % 4) * 220,
        CanvasY = old?.CanvasY ?? 80 + (index / 4) * 140,
        Width = old?.Width ?? 180,
        Height = old?.Height ?? 90,
        EstimatedRamBytes = r.EstimatedRamBytes,
        MinX = WorldBuilder.ToUnits(r.BoundsMin[0]),
        MinY = WorldBuilder.ToUnits(r.BoundsMin[1]),
        MinZ = WorldBuilder.ToUnits(r.BoundsMin[2]),
        MaxX = WorldBuilder.ToUnits(r.BoundsMax[0]),
        MaxY = WorldBuilder.ToUnits(r.BoundsMax[1]),
        MaxZ = WorldBuilder.ToUnits(r.BoundsMax[2]),
        AmbientSfxId = r.AmbientSfxId,
        CddaTrack = r.CddaTrack,
        ReverbMode = r.ReverbMode,
        ReverbManual = r.ReverbManual,
        Atmosphere = r.Atmosphere,
        FogNear = r.FogNear,
        FogFar = r.FogFar,
        FogColor = r.FogColor is { } fc ? [.. fc] : null,
        PaletteCycles = r.PaletteCycles?.Select(c => c.Clone()).ToList(),
        TexFar = r.TexFar,
        VisualPreset = r.VisualPreset,
        DitheringAtivo = r.DitheringAtivo,
        TransicaoEntrada = r.TransicaoEntrada,
        OrcamentoVfx = r.OrcamentoVfx,
        CameraLivre = r.CameraLivre,
        Clima = r.Clima is { } wc ? new WorldWeatherDef { Tipo = wc.Tipo, Intensidade = wc.Intensidade, VentoX = wc.VentoX, VentoZ = wc.VentoZ } : null,
        Pocas = r.Pocas?.Select(q => (float[])q.Clone()).ToList(),
        CameraSeguir = r.CameraSeguir is { } cs ? [.. cs] : null,
        FogImage = (r.FogImage ?? new()).Clone(),
        LoadRadius = r.LoadRadius,
        Disco = r.Disco,
        Surface = r.Surface,
        Interactions = [.. r.Interactions.Select(i => i.Clone())],
        Hazards = [.. r.Hazards.Select(h => h.Clone())],
        Sprites = [.. r.Sprites.Select(s => s.Clone())],
        Light = r.Light.Clone(),
        Espaco = r.Espaco,
        PermitirPulo = r.PermitirPulo,
        ImpedirQuedaBorda = r.ImpedirQuedaBorda,
        AlturaDanoQueda = r.AlturaDanoQueda,
        Ceu = r.Ceu?.Clone(),
    };

    private static float M(int units) => units / (float)WorldBuilder.UnitsPerMeter;

    /// <summary>Os campos da sala e do mundo que o grafo edita; o resto vem do rooms.json do disco (WorldFile.PreservarDoDisco).</summary>
    private static readonly string[] CamposDaSalaNoGrafo =
    [
        nameof(WorldRoomDef.Id), nameof(WorldRoomDef.Name), nameof(WorldRoomDef.Scene), nameof(WorldRoomDef.BoundsMin), nameof(WorldRoomDef.BoundsMax),
        nameof(WorldRoomDef.Atmosphere), nameof(WorldRoomDef.FogNear), nameof(WorldRoomDef.FogFar), nameof(WorldRoomDef.FogColor),
        nameof(WorldRoomDef.PaletteCycles), nameof(WorldRoomDef.TexFar), nameof(WorldRoomDef.Clima), nameof(WorldRoomDef.Pocas),
        nameof(WorldRoomDef.CameraSeguir), nameof(WorldRoomDef.FogImage), nameof(WorldRoomDef.LoadRadius), nameof(WorldRoomDef.Disco),
        nameof(WorldRoomDef.Surface), nameof(WorldRoomDef.Interactions), nameof(WorldRoomDef.ReverbMode), nameof(WorldRoomDef.ReverbManual),
        nameof(WorldRoomDef.CddaTrack), nameof(WorldRoomDef.AmbientSfxId), nameof(WorldRoomDef.EstimatedRamBytes), nameof(WorldRoomDef.TimAsset),
        nameof(WorldRoomDef.Hazards), nameof(WorldRoomDef.Sprites), nameof(WorldRoomDef.Light),
        nameof(WorldRoomDef.Espaco), nameof(WorldRoomDef.PermitirPulo), nameof(WorldRoomDef.ImpedirQuedaBorda), nameof(WorldRoomDef.AlturaDanoQueda),
        nameof(WorldRoomDef.Ceu),
    ];

    private static readonly string[] CamposDoMundoNoGrafo = [nameof(WorldFile.Title), nameof(WorldFile.Rooms), nameof(WorldFile.Portals)];

    private WorldFile? _mundoDisco;
    private DateTime _mundoDiscoHora;
    private string _mundoDiscoCaminho = string.Empty;

    /// <summary>O rooms.json do disco, relido só quando o arquivo muda (o WorldFromGraph é chamado a cada controle mexido).</summary>
    private WorldFile? MundoDoDisco()
    {
        string caminho = WorldFile.PathIn(ProjectContext.ProjectDir);
        try
        {
            if (!File.Exists(caminho)) return null;
            DateTime hora = File.GetLastWriteTimeUtc(caminho);
            if (_mundoDisco == null || hora != _mundoDiscoHora || caminho != _mundoDiscoCaminho)
            {
                _mundoDisco = WorldFile.Load(caminho);
                _mundoDiscoHora = hora;
                _mundoDiscoCaminho = caminho;
            }
            return _mundoDisco;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>O mundo como está no grafo ativo (o que vai para o rooms.json). 11/11/2026: os campos que o grafo não edita
    /// (o terreno, o céu, as opções do mundo...) vêm do rooms.json do disco, para a gravação não apagá-los.</summary>
    internal WorldFile WorldFromGraph()
    {
        WorldFile w = WorldFromGraphSoGrafo();
        WorldFile.PreservarDoDisco(w, MundoDoDisco(), CamposDoMundoNoGrafo, CamposDaSalaNoGrafo);
        return w;
    }

    private WorldFile WorldFromGraphSoGrafo() => new()
    {
        Title = _roomGraphTitle,
        Rooms = _roomNodes.Select(n => new WorldRoomDef
        {
            Id = n.Id,
            Name = n.Name,
            Scene = ScenePathOf(n),
            BoundsMin = [M(n.MinX), M(n.MinY), M(n.MinZ)],
            BoundsMax = [M(n.MaxX), M(n.MaxY), M(n.MaxZ)],
            Atmosphere = n.Atmosphere,
            FogNear = n.FogNear,
            FogFar = n.FogFar,
            FogColor = n.FogColor is { } fc ? [.. fc] : null,
            PaletteCycles = n.PaletteCycles?.Select(c => c.Clone()).ToList(),
            TexFar = n.TexFar,
            VisualPreset = n.VisualPreset,
            DitheringAtivo = n.DitheringAtivo,
            TransicaoEntrada = n.TransicaoEntrada,
            OrcamentoVfx = n.OrcamentoVfx,
            CameraLivre = n.CameraLivre,
            Clima = n.Clima is { } wc ? new WorldWeatherDef { Tipo = wc.Tipo, Intensidade = wc.Intensidade, VentoX = wc.VentoX, VentoZ = wc.VentoZ } : null,
            Pocas = n.Pocas?.Select(q => (float[])q.Clone()).ToList(),
            CameraSeguir = n.CameraSeguir is { } cs ? [.. cs] : null,
            FogImage = (n.FogImage ?? new()).Clone(),
            LoadRadius = n.LoadRadius,
            Disco = n.Disco,
            Surface = n.Surface,
            Interactions = [.. n.Interactions.Select(i => i.Clone())],
            ReverbMode = n.ReverbMode,
            ReverbManual = n.ReverbManual,
            CddaTrack = n.CddaTrack,
            AmbientSfxId = n.AmbientSfxId,
            EstimatedRamBytes = n.EstimatedRamBytes,
            TimAsset = n.TimAsset,
            Hazards = [.. n.Hazards.Select(h => h.Clone())],
            Sprites = [.. n.Sprites.Select(s => s.Clone())],
            Light = n.Light.Clone(),
            Espaco = n.Espaco,
            PermitirPulo = n.PermitirPulo,
            ImpedirQuedaBorda = n.ImpedirQuedaBorda,
            AlturaDanoQueda = n.AlturaDanoQueda,
            Ceu = n.Ceu?.Clone(),
        }).ToList(),
        Portals = _roomConnections.Select(c => new WorldPortalDef
        {
            From = c.FromRoomId,
            To = c.ToRoomId,
            Transition = c.TransitionType,
            TriggerMin = (float[])c.TriggerMin.Clone(),
            TriggerMax = (float[])c.TriggerMax.Clone(),
            Spawn = (float[])c.Spawn.Clone(),
            RequiresItem = c.RequiresItem,
            LockedText = c.LockedText,
            PortaObjeto = c.PortaObjeto,
            PortaGraus = c.PortaGraus,
            SpawnYaw = c.SpawnYaw,
            TargetCameraZone = c.TargetCameraZone,
            Rotulo = c.Rotulo,
        }).ToList(),
    };

    private static string ScenePathOf(RoomGraphNode n) => n.Scene.Length > 0 ? n.Scene : WorldRoomDef.DefaultScenePath(n.Id);

    /// <summary>Regrava o rooms.json a partir do grafo ativo (chamado em toda gravação do grafo).</summary>
    private void WriteWorldFile()
    {
        if (!_worldSyncReady || _roomNodes.Count == 0) return;
        try
        {
            WorldFromGraph().Save(WorldFile.PathIn(ProjectContext.ProjectDir));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog($"✖ Falha ao gravar rooms.json: {ex.Message}");
        }
    }

    /// <summary>
    /// F5 e "Compilar grafo": grava a cena da sala aberta, o rooms.json e gera o mundo (TMD, câmera, entidades,
    /// portais, world_rooms_data.c). Null quando o projeto não tem mundo.
    /// </summary>
    internal WorldBuildResult? BuildWorldFromEditors(string projectDir)
    {
        AutoSaveRoomScene();
        SaveCutscenesIfDirty();    // cenas mudadas no editor de cenas (se estiverem certas)
        SaveCharactersWithFiles(); // personagens editados na cena e já gravados em characters/
        WriteWorldFile();
        WorldBuildResult? r = WorldBuilder.BuildIfPresent(projectDir);
        if (r == null) return null;
        foreach (string l in r.Log) AppendLog("   " + l);
        foreach (string p in r.Problems) AppendLog("   ✖ " + p);
        _lastWorldBuild = r;
        RefreshRoomPanel();
        return r;
    }

    private WorldBuildResult? _lastWorldBuild;

    // ------------------------------------------------------------------ sala aberta no Viewport

    private void RefreshViewportRoomList()
    {
        if (VpRoomCombo == null) return;
        _syncingRoomUi = true;
        try
        {
            var items = new List<string> { "Cena avulsa (sem sala)" };
            items.AddRange(_roomNodes.Select(n => $"Sala {n.Id}: {n.Name}"));
            VpRoomCombo.ItemsSource = items;
            int idx = _viewportRoomId is { } id ? _roomNodes.FindIndex(n => n.Id == id) + 1 : 0;
            if (idx <= 0 && _viewportRoomId != null)
            {
                _viewportRoomId = null; // a sala foi apagada no grafo
            }
            VpRoomCombo.SelectedIndex = Math.Max(0, idx);
        }
        finally
        {
            _syncingRoomUi = false;
        }
        RefreshRoomPanel();
    }

    private void OnViewportRoomChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpRoomCombo == null) return;
        int i = VpRoomCombo.SelectedIndex;
        SwitchViewportRoom(i >= 1 && i <= _roomNodes.Count ? _roomNodes[i - 1].Id : null);
    }

    /// <summary>Grava a cena da sala aberta (sem perguntar: é o arquivo da sala).</summary>
    private void AutoSaveRoomScene()
    {
        if (_viewportRoomId == null || _scenePath == null) return;
        try
        {
            SceneFile.Save(Scene, _scenePath);
            _cenaMudou = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog($"✖ Falha ao gravar a cena da sala: {ex.Message}");
        }
    }

    /// <summary>Abre no Viewport a cena da sala (grava antes a da sala anterior). Null = cena avulsa vazia.</summary>
    internal void SwitchViewportRoom(uint? id)
    {
        if (id == _viewportRoomId) return;
        AutoSaveRoomScene();
        _viewportRoomId = null;
        if (id is { } rid && _roomNodes.FirstOrDefault(n => n.Id == rid) is { } node)
        {
            string path = Path.Combine(ProjectContext.ProjectDir, ScenePathOf(node));
            if (File.Exists(path))
            {
                if (!OpenViewportScene(path)) return;
            }
            else
            {
                Scene.ReplaceAll([]);
                _scenePath = path;
                AppendLog($"Viewport 3D: sala {rid} ainda sem cena — monte a geometria e ela será gravada em {ScenePathOf(node)}.");
            }
            _viewportRoomId = rid;
            Viewport3D?.FrameAll();
        }
        else
        {
            Scene.ReplaceAll([]);
            _scenePath = null;
        }
        _lastImportIds.Clear();
        _syncingRoomUi = true;
        if (VpRoomCombo != null) VpRoomCombo.SelectedIndex = _viewportRoomId is { } x ? _roomNodes.FindIndex(n => n.Id == x) + 1 : 0;
        _syncingRoomUi = false;
        RefreshRoomPanel();
        _cenaMudou = false; // a cena acabou de vir do disco (ou é a avulsa vazia): nada para gravar (DSU2)
    }

    private RoomGraphNode? ViewportRoom => _viewportRoomId is { } id ? _roomNodes.FirstOrDefault(n => n.Id == id) : null;

    private static string V3(float[] v) => string.Create(CultureInfo.InvariantCulture, $"{v[0]:0.###} {v[1]:0.###} {v[2]:0.###}");

    private static bool TryV3(TextBox? b, out float[] v)
    {
        v = [0, 0, 0];
        string[] parts = (b?.Text ?? string.Empty).Split([' ', ';', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3) return false;
        for (int i = 0; i < 3; i++)
        {
            if (!float.TryParse(parts[i].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return false;
        }
        return true;
    }

    private static Color Hex(string s) => Color.Parse(s);

    /// <summary>Painel "Sala do jogo", caixas de limites e portais no Viewport e atmosfera da prévia.</summary>
    private void RefreshRoomPanel()
    {
        RoomGraphNode? room = ViewportRoom;
        RefreshFogImagePanel();
        RefreshAmbientacao();
        if (VpRoomPanel != null) VpRoomPanel.IsVisible = room != null;
        if (Viewport3D != null)
        {
            Viewport3D.Overlays.Clear();
            Viewport3D.ExtraItems.Clear(); // a sala vizinha volta abaixo, se esta sala tem porta sem tela
            Viewport3D.Atmosphere = room != null ? Ps1AtmospherePresets.ForRoom(room.Atmosphere, room.FogNear, room.FogFar, room.FogColor) : null;
            Viewport3D.RoomLight = room?.Light ?? new WorldLightDef();
            Viewport3D.SkyConfig = room?.Ceu;
            if (room?.Ceu != null && _skyCycleTimer is not { IsEnabled: true })
                Viewport3D.SkyPreviewHour = room.Ceu.HoraInicial;
            Viewport3D.FaixasDe ??= nome => Ps1Engine.Core.Textures.FaixasDeAcabamento.DaTextura(ProjectContext.ProjectDir, nome);
        }
        if (room == null)
        {
            if (Viewport3D != null) Viewport3D.BudgetSummary = string.Empty; // cena avulsa: a regra é da sala
            _climaTimer?.Stop(); // e o clima também é da sala
            _skyCycleTimer?.Stop();
            Viewport3D?.InvalidateVisual();
            return;
        }
        _syncingRoomUi = true;
        try
        {
            void Set(TextBox? b, string s)
            {
                if (b != null && !b.IsFocused) b.Text = s;
            }
            Set(VpRoomMin, V3([M(room.MinX), M(room.MinY), M(room.MinZ)]));
            Set(VpRoomMax, V3([M(room.MaxX), M(room.MaxY), M(room.MaxZ)]));
            if (VpRoomAtmo != null)
            {
                VpRoomAtmo.ItemsSource = Ps1AtmospherePresets.All.Select(p => p.Name).ToList();
                VpRoomAtmo.SelectedIndex = Math.Max(0, Array.FindIndex(Ps1AtmospherePresets.All, p => p.Id == room.Atmosphere));
            }
            if (VpRoomSpaceType != null) VpRoomSpaceType.SelectedIndex = (int)room.Espaco;
            if (VpRoomAllowJump != null) VpRoomAllowJump.IsChecked = room.PermitirPulo ?? true;
            if (VpRoomLedgeGuard != null) VpRoomLedgeGuard.IsChecked = room.ImpedirQuedaBorda;
            Set(VpRoomFallDamageM, room.AlturaDanoQueda.ToString("0.##", CultureInfo.InvariantCulture));
            if (VpLightPreset != null)
            {
                VpLightPreset.ItemsSource = WorldLightDef.Presets.Select(p => p.Name).Append("(personalizada)").ToList();
                int pi = Array.FindIndex(WorldLightDef.Presets, p => SameLight(p.Light, room.Light));
                VpLightPreset.SelectedIndex = pi >= 0 ? pi : WorldLightDef.Presets.Length;
            }
            Set(VpRoomFog, room.FogFar > 0 ? string.Create(CultureInfo.InvariantCulture, $"{room.FogNear:0.##} {room.FogFar:0.##}") : "0 0");
            RefreshFogColor(room);
            Set(VpRoomPalette, WorldPaletteCycleDef.Format(room.PaletteCycles));
            Set(VpRoomTexFar, room.TexFar.ToString("0.##", CultureInfo.InvariantCulture));
            if (VpRoomVisualPreset != null)
            {
                string vp = room.VisualPreset ?? "padrao";
                int idx = Array.IndexOf(s_visualPresets, vp);
                VpRoomVisualPreset.SelectedIndex = idx >= 0 ? idx : 0;
            }
            if (VpTexCorrCombo != null)
            {
                VpTexCorrCombo.SelectedIndex = Math.Clamp(GameFlow.TextureCorrection, 0, 2);
            }
            if (VpLetterboxCombo != null)
            {
                VpLetterboxCombo.SelectedIndex = Math.Clamp(GameFlow.LetterboxMode, 0, 2);
            }
            if (VpRoomTransicao != null)
            {
                string tr = room.TransicaoEntrada ?? "fade";
                int idx = Array.IndexOf(s_transicoes, tr);
                VpRoomTransicao.SelectedIndex = idx >= 0 ? idx : 0;
            }
            if (VpRoomDithering != null) VpRoomDithering.IsChecked = room.DitheringAtivo ?? true;
            if (VpRoomCameraLivre != null) VpRoomCameraLivre.IsChecked = room.CameraLivre ?? false;
            Set(VpRoomVfxBudget, room.OrcamentoVfx?.ToString(CultureInfo.InvariantCulture) ?? "");
            Set(VpRoomClima, WorldWeatherDef.Format(room.Clima));
            Set(VpRoomPocas, WorldWeatherDef.FormatPocas(room.Pocas));
            Set(VpRoomLoad, room.LoadRadius.ToString("0.##", CultureInfo.InvariantCulture));
            Set(VpRoomFollow, room.CameraSeguir is { Length: 2 } seg ? string.Create(CultureInfo.InvariantCulture, $"{seg[0]:0.##} {seg[1]:0.##}") : "");
            Set(VpRoomDisco, Math.Max(1, (int)room.Disco).ToString(CultureInfo.InvariantCulture));
            RefreshRoomSurface(room);
            var (yaw, height) = room.Light.Angles();
            Set(VpLightAngles, string.Create(CultureInfo.InvariantCulture, $"{yaw:0} {height:0}"));
            Set(VpLightColor, string.Join(' ', room.Light.Color));
            Set(VpLightAmbient, string.Join(' ', room.Light.Ambient));
            RefreshPointLightPanel(room);
            var outgoing = _roomConnections.Where(c => c.FromRoomId == room.Id).ToList();
            if (VpConnectTargetRoom != null)
            {
                _connectRoomIds = [.. _roomNodes.Where(n => n.Id != room.Id).Select(n => (uint?)n.Id), null];
                var opts = _roomNodes.Where(n => n.Id != room.Id).Select(n => $"Sala {n.Id}: {n.Name}")
                    .Append("➕ Nova sala pré-renderizada").ToList();
                int keepDest = VpConnectTargetRoom.SelectedIndex;
                VpConnectTargetRoom.ItemsSource = opts;
                VpConnectTargetRoom.SelectedIndex = keepDest >= 0 && keepDest < opts.Count ? keepDest : 0;
            }
            if (VpPortalCombo != null)
            {
                int keep = VpPortalCombo.SelectedIndex;
                VpPortalCombo.ItemsSource = outgoing.Select(c => $"→ Sala {c.ToRoomId}: {RoomName(c.ToRoomId)} ({PortalKindShort(c.TransitionType)})").ToList();
                VpPortalCombo.SelectedIndex = outgoing.Count == 0 ? -1 : Math.Clamp(keep, 0, outgoing.Count - 1);
            }
            RoomGraphConnection? portal = SelectedPortal();
            foreach (Control? c in new Control?[] { VpPortalTipo, VpPortalMin, VpPortalMax, VpPortalSpawn, VpPortalSpawnYaw, VpPortalTargetCam, BtnVpPortalFromObject, BtnVpTestPortal, VpPortalItem, VpPortalLocked })
            {
                if (c != null) c.IsEnabled = portal != null;
            }
            RefreshSkyUi(room);
            if (VpHazardCombo != null)
            {
                int keep = VpHazardCombo.SelectedIndex;
                VpHazardCombo.ItemsSource = room.Hazards.Select((h, i) => string.Create(CultureInfo.InvariantCulture,
                    $"{i + 1}. {WorldHazardDef.KindNames[(int)h.Kind]} — {h.DamagePerSecond}/s")).ToList();
                VpHazardCombo.SelectedIndex = room.Hazards.Count == 0 ? -1 : Math.Clamp(keep < 0 ? 0 : keep, 0, room.Hazards.Count - 1);
            }
            WorldHazardDef? hz = SelectedHazard();
            foreach (Control? c in new Control?[] { VpHazardMin, VpHazardMax, VpHazardDps, VpHazardKind })
            {
                if (c != null) c.IsEnabled = hz != null;
            }
            Set(VpHazardMin, hz != null ? V3(hz.Min) : string.Empty);
            Set(VpHazardMax, hz != null ? V3(hz.Max) : string.Empty);
            Set(VpHazardDps, hz?.DamagePerSecond.ToString(CultureInfo.InvariantCulture) ?? string.Empty);
            if (VpHazardKind != null)
            {
                VpHazardKind.ItemsSource ??= WorldHazardDef.KindNames;
                VpHazardKind.SelectedIndex = hz != null ? (int)hz.Kind : -1;
            }
            if (VpPortalTipo != null)
                VpPortalTipo.SelectedIndex = portal != null ? Math.Clamp((int)portal.TransitionType, 0, 5) : -1;
            Set(VpPortalMin, portal != null ? V3(portal.TriggerMin) : string.Empty);
            Set(VpPortalMax, portal != null ? V3(portal.TriggerMax) : string.Empty);
            Set(VpPortalSpawn, portal != null ? V3(portal.Spawn) : string.Empty);
            Set(VpPortalSpawnYaw, portal?.SpawnYaw is { } py ? py.ToString(CultureInfo.InvariantCulture) : string.Empty);
            Set(VpPortalTargetCam, portal != null ? portal.TargetCameraZone.ToString(CultureInfo.InvariantCulture) : string.Empty);
            Set(VpPortalItem, portal != null ? portal.RequiresItem.ToString(CultureInfo.InvariantCulture) : string.Empty);
            Set(VpPortalLocked, portal?.LockedText ?? string.Empty);
            RefreshSeamInfo(room, portal);
            RefreshInteractionPanel(room);
            RefreshPoeiraPanel();
        }
        finally
        {
            _syncingRoomUi = false;
        }

        if (Viewport3D != null)
        {
            Viewport3D.Overlays.Add(new ViewportOverlay(new Vector3(M(room.MinX), M(room.MinY), M(room.MinZ)),
                new Vector3(M(room.MaxX), M(room.MaxY), M(room.MaxZ)), Hex("#A6E3A1"), $"Sala {room.Id}: limites"));
            foreach (RoomGraphConnection c in _roomConnections.Where(c => c.FromRoomId == room.Id))
            {
                string colHex = c == SelectedPortal()
                    ? "#F9E2AF"
                    : c.TransitionType switch
                    {
                        WorldPortalDef.TransitionPassagem => "#89DCEB",
                        WorldPortalDef.TransitionCortePreRender => "#F5C2E7",
                        WorldPortalDef.TransitionSeamless => "#40E070",
                        _ => "#FAB387",
                    };
                Viewport3D.Overlays.Add(new ViewportOverlay(ToV(c.TriggerMin), ToV(c.TriggerMax),
                    Hex(colHex), $"{PortalKindShort(c.TransitionType)} → Sala {c.ToRoomId}: {RoomName(c.ToRoomId)}"));
                if (c.TransitionType == WorldPortalDef.TransitionSeamless)
                {
                    // item 59d: a moldura verde da abertura por onde a outra sala aparece
                    var (omin, omax) = SeamlessMeter.Opening(c.TriggerMin, c.TriggerMax);
                    Viewport3D.Overlays.Add(new ViewportOverlay(omin, omax, Hex("#40E070"), $"Abertura → Sala {c.ToRoomId} (sem tela de carregamento)"));
                }
            }
            // item 61f: as poças (azul-claro, rentes ao chão) e, com clima, uma amostra das gotas/flocos/folhas
            foreach (float[] q in room.Pocas ?? [])
                Viewport3D.Overlays.Add(new ViewportOverlay(new Vector3(MathF.Min(q[0], q[2]), -0.02f, MathF.Min(q[1], q[3])),
                    new Vector3(MathF.Max(q[0], q[2]), 0, MathF.Max(q[1], q[3])), Hex("#89DCEB"), "Poça (brilho, ondas da chuva e o raio espelhado)"));
            ClimaPreviewStart(room);
            SalaVizinhaPreview(room);
            for (int i = 0; i < room.Hazards.Count; i++)
            {
                WorldHazardDef h = room.Hazards[i];
                string kind = WorldHazardDef.KindNames[(int)h.Kind];
                Viewport3D.Overlays.Add(new ViewportOverlay(ToV(h.Min), ToV(h.Max), i == SelectedHazardIndex ? Hex("#FF6B6B") : Hex("#E64553"),
                    string.Create(CultureInfo.InvariantCulture, $"Perigo: {kind} {h.DamagePerSecond}/s")));
            }
            foreach (RoomGraphConnection c in _roomConnections.Where(c => c.ToRoomId == room.Id))
            {
                Vector3 s = ToV(c.Spawn);
                Viewport3D.Overlays.Add(new ViewportOverlay(s - new Vector3(0.3f, 0, 0.3f), s + new Vector3(0.3f, 0, 0.3f),
                    Hex("#89DCEB"), $"Chegada (vindo da Sala {c.FromRoomId})", s));
            }
            AddCameraZoneOverlays();
            AddPointLightOverlays(room);
            AddEndingOverlay(room);
            AddInteractionOverlays(room);
            RefreshCutOverlays();
            RefreshColliderOverlays();
            Viewport3D.InvalidateVisual();
        }
        RefreshRoomBudget();
    }

    private static Vector3 ToV(float[] v) => new(v[0], v[1], v[2]);

    /// <summary>
    /// Item 59d: o medidor da porta sem tela de carregamento: o tempo de ler a sala de lá (o modelo dela no projeto e a
    /// procura medida) contra o tempo correndo da chegada mais perto da sala até a porta.
    /// </summary>
    private void RefreshSeamInfo(RoomGraphNode room, RoomGraphConnection? portal)
    {
        if (VpPortalSeamInfo == null) return;
        bool on = portal is { TransitionType: WorldPortalDef.TransitionSeamless };
        VpPortalSeamInfo.IsVisible = on;
        if (!on) return;
        RoomGraphNode? other = _roomNodes.FirstOrDefault(n => n.Id == portal!.ToRoomId);
        long bytes = 0;
        if (other != null && ProjectContext.ProjectDir is { } dir)
        {
            string tmd = Path.Combine(dir, other.TmdAsset);
            if (File.Exists(tmd)) bytes = new FileInfo(tmd).Length;
        }
        var spawns = _roomConnections.Where(c => c.ToRoomId == room.Id).Select(c => c.Spawn).ToList();
        VpPortalSeamInfo.Text = "🚪 Sem tela de carregamento: " + SeamlessMeter.Describe(bytes, SeamlessMeter.WalkSeconds(spawns, portal!.TriggerMin, portal.TriggerMax));
    }

    private string RoomName(uint id) => _roomNodes.FirstOrDefault(n => n.Id == id)?.Name ?? "(não existe)";

    private RoomGraphConnection? SelectedPortal()
    {
        if (ViewportRoom is not { } room || VpPortalCombo == null || VpPortalCombo.SelectedIndex < 0) return null;
        var outgoing = _roomConnections.Where(c => c.FromRoomId == room.Id).ToList();
        return VpPortalCombo.SelectedIndex < outgoing.Count ? outgoing[VpPortalCombo.SelectedIndex] : null;
    }

    /// <summary>
    /// Orçamento da sala como o jogo vai ver: triângulos depois da divisão dos polígonos grandes (cenário e
    /// entidades) contra o buffer de primitivas por quadro, e se a sala tem câmera.
    /// </summary>
    private (string Path, DateTime Stamp, int Triangles) _playerTrisCache = (string.Empty, DateTime.MinValue, 0);

    /// <summary>Triângulos do personagem do jogador (characters/, o que não é inimigo), guardado até o arquivo mudar.</summary>
    private int PlayerTriangles()
    {
        string dir = Path.Combine(ProjectContext.ProjectDir, CharacterBuilder.Folder);
        if (!Directory.Exists(dir)) return 0;
        foreach (string f in Directory.GetFiles(dir, "*" + CharacterBuilder.Extension).OrderBy(x => x, StringComparer.Ordinal))
        {
            DateTime stamp = File.GetLastWriteTimeUtc(f);
            if (_playerTrisCache.Path == f && _playerTrisCache.Stamp == stamp) return _playerTrisCache.Triangles;
            try
            {
                var (root, objs) = CharacterBuilder.Load(f);
                if (root.Profile is { Role: CharacterRole.Inimigo }) continue;
                int n = CharacterRig.Parts(objs, root).Sum(p => p.Mesh.Triangles.Count);
                _playerTrisCache = (f, stamp, n);
                return n;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
            {
                // personagem ilegível: avisa uma vez (guardado com 0 triângulos até o arquivo mudar); o build também acusa
                _playerTrisCache = (f, stamp, 0);
                AppendLog($"⚠️ Regra de peso: o personagem '{Path.GetFileName(f)}' não abriu ({ex.Message}); contado sem o jogador.");
                return 0;
            }
        }
        return 0;
    }

    /// <summary>Regra de peso do PS1 da sala aberta (Ps1Budget), no painel da sala e no canto do viewport.</summary>
    internal List<BudgetRule> RoomBudgetRules { get; private set; } = [];

    private void RefreshRoomBudget()
    {
        if (VpRoomInfo == null || ViewportRoom is not { } room)
        {
            if (Viewport3D != null) Viewport3D.BudgetSummary = string.Empty;
            MostrarPoligonos(-1, null);
            return;
        }
        string? error = null;
        List<BudgetRule> rules = [];
        try
        {
            int h = Viewport3D?.Atmosphere is { } atmo ? Ps1AtmospherePresets.EffectiveH(atmo) : Ps1AtmospherePresets.DefaultH;
            BudgetInput input = Ps1Budget.FromScene(Scene, h, PlayerTriangles(), CurrentTexturePlan());
            input.LoadRadiusMeters = room.LoadRadius;
            input.FogFarMeters = Viewport3D?.Atmosphere is { HasFog: true } fogAtmo ? fogAtmo.FarZ / (float)Ps1AtmospherePresets.UnitsPerMeter : 0;
            input.RamBytes = Ps1Budget.RamFromMap(ProjectContext.ProjectDir);
            input.Stack = StackCheck.Analyze(ProjectContext.ProjectDir);
            input.VramTextureBytes = Ps1Budget.VramBytes(ProjectContext.ProjectDir);
            input.SoundBytes = Ps1Budget.SoundBytes(ProjectContext.ProjectDir);
            input.SoundAreaBytes = Ps1Engine.Core.Audio.GameSounds.TetoDoProjeto(ProjectContext.ProjectDir) - Ps1Engine.Core.Audio.GameSounds.SpuStart;
            input.ScreenWidth = GameFlow.ScreenWidth;
            input.ScreenHeight = GameFlow.ScreenHeight;
            input.Flashlight = GameFlow.FlashlightEnabled;
            input.FramesPerSecond = GameFlow.FramesPerSecond; // QH5: o orçamento no FPS do jogo (regra 16)
            input.TextureCorrection = GameFlow.TextureCorrection;
            input.Brightness = GameFlow.OptionsScreen is { } os && (os.Show.Contains("brilho") || os.Brightness != 0);
            input.FogImage = room.FogImage is { Enabled: true };
            input.FogLayers = 1 + (room.FogImage?.Camadas?.Count ?? 0);
            input.FollowCamera = room.CameraSeguir;
            const float um = WorldBuilder.UnitsPerMeter;
            input.WalkBounds = (new System.Numerics.Vector3(room.MinX / um, room.MinY / um, room.MinZ / um), new System.Numerics.Vector3(room.MaxX / um, room.MaxY / um, room.MaxZ / um));
            rules = Ps1Budget.Evaluate(input);
            MostrarPoligonos(Ps1Budget.ContarPoligonos(input), $"Sala {room.Id}");
        }
        catch (ArgumentException ex)
        {
            error = ex.Message;
        }
        RoomBudgetRules = rules;
        bool cam = Scene.Objects.Any(o => o.Kind == ObjectKind.Camera);
        static string Mark(BudgetLevel l) => l switch { BudgetLevel.Ok => "✔", BudgetLevel.Aviso => "⚠", _ => "✖" };
        var sb = new System.Text.StringBuilder("Peso no PS1 (regra padrão, custo medido no jogo):");
        foreach (BudgetRule r in rules) sb.Append(CultureInfo.InvariantCulture, $"\n{Mark(r.Level)} {r.Name}: {r.Value} (limite {r.Limit}). {r.Advice}");
        sb.Append(CultureInfo.InvariantCulture, $"\nCâmera do jogo: {(cam ? "sim" : "não — o jogo usa a vista padrão (origem olhando para +Z)")}");
        if (error != null) sb.Append("\n✖ " + error);
        if (_lastWorldBuild?.Problems.FirstOrDefault(p => p.StartsWith($"Sala {room.Id}", StringComparison.Ordinal)) is { } prob) sb.Append("\n✖ Último F5: " + prob);
        VpRoomInfo.Text = sb.ToString();
        BudgetLevel worst = error != null ? BudgetLevel.Excesso : Ps1Budget.Worst(rules);
        string color = worst switch { BudgetLevel.Ok => "#A6E3A1", BudgetLevel.Aviso => "#F9E2AF", _ => "#F38BA8" };
        VpRoomInfo.Foreground = Tema.Pincel(color);
        if (Viewport3D != null)
        {
            BudgetRule? cpu = rules.FirstOrDefault();
            Viewport3D.BudgetSummary = cpu == null ? string.Empty
                : $"PS1 {Mark(worst)}  {cpu.Value.Split(':')[0]} de {Ps1Budget.LinesPerFrame} · " +
                  (worst == BudgetLevel.Ok ? "cabe" : string.Join(", ", rules.Where(r => r.Level != BudgetLevel.Ok).Select(r => r.Name.Split(' ')[0].ToLowerInvariant())));
            Viewport3D.BudgetColor = Color.Parse(color);
            Viewport3D.InvalidateVisual();
        }
    }

    private BudgetLevel _nivelPoligonos;

    /// <summary>
    /// O medidor de polígonos no cabeçalho do Viewport e no Game Director (bloco 4 das ferramentas, 23/10); ao passar para
    /// o vermelho, o som de alerta do Windows (uma vez por subida).
    /// </summary>
    private void MostrarPoligonos(int poligonos, string? sala)
    {
        VpMedidorPoligonos?.Mostrar(poligonos, sala);
        DirectorMedidorPoligonos?.Mostrar(poligonos, sala);
        if (_telemetria is not { TemDados: true }) AtualizarGraficosOrcamento(); // a sala aberta no gráfico da GPU (DSU8 d)
        BudgetLevel nivel = poligonos < 0 ? BudgetLevel.Ok : Ps1Budget.NivelPoligonos(poligonos);
        if (nivel == BudgetLevel.Excesso && _nivelPoligonos != BudgetLevel.Excesso)
        {
            AppendLog($"🔺 {sala}: {poligonos} polígonos, passou do limite de {Ps1Budget.PoligonosLimite}.");
            if (OperatingSystem.IsWindows()) System.Media.SystemSounds.Exclamation.Play();
        }
        _nivelPoligonos = nivel;
    }

    // ------------------------------------------------------------------ zonas de perigo

    private int SelectedHazardIndex => VpHazardCombo?.SelectedIndex ?? -1;

    private WorldHazardDef? SelectedHazard() =>
        ViewportRoom is { } room && SelectedHazardIndex >= 0 && SelectedHazardIndex < room.Hazards.Count ? room.Hazards[SelectedHazardIndex] : null;

    /// <summary>Zona nova: na caixa do objeto ativo (ex.: o bloco de fogo) ou de 1 x 1 m no alvo da vista.</summary>
    internal WorldHazardDef? AddHazard()
    {
        if (ViewportRoom is not { } room) return null;
        WorldHazardDef h;
        if (Scene.Active is { } a && BoundsOf([a]) is { } b)
        {
            h = new WorldHazardDef { Min = [b.Min.X, Math.Min(b.Min.Y, -0.5f), b.Min.Z], Max = [b.Max.X, Math.Max(b.Max.Y, 0f), b.Max.Z] };
        }
        else
        {
            Vector3 t = Viewport3D?.Camera.Target ?? Vector3.Zero;
            h = new WorldHazardDef { Min = [t.X - 0.5f, -0.5f, t.Z - 0.5f], Max = [t.X + 0.5f, 0f, t.Z + 0.5f] };
        }
        room.Hazards.Add(h);
        SaveRoomGraphsCache();
        _syncingRoomUi = true;
        RefreshRoomPanel();
        if (VpHazardCombo != null) VpHazardCombo.SelectedIndex = room.Hazards.Count - 1;
        _syncingRoomUi = false;
        RefreshRoomPanel();
        UpdateStatus($"✔ Zona de perigo na sala {room.Id}: {WorldHazardDef.KindNames[(int)h.Kind]} {h.DamagePerSecond}/s (rooms.json).");
        return h;
    }

    private void OnAddHazardClick(object? sender, RoutedEventArgs e) => AddHazard();

    private void OnDeleteHazardClick(object? sender, RoutedEventArgs e)
    {
        if (ViewportRoom is not { } room || SelectedHazard() is not { } h) return;
        room.Hazards.Remove(h);
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus("Zona de perigo apagada.");
    }

    private void OnHazardFromObjectClick(object? sender, RoutedEventArgs e)
    {
        if (SelectedHazard() is not { } h || Scene.Active is not { } a || BoundsOf([a]) is not { } b)
        {
            UpdateStatus("Escolha uma zona e clique num objeto da cena (ex.: o bloco de fogo).");
            return;
        }
        h.Min = [b.Min.X, Math.Min(b.Min.Y, -0.5f), b.Min.Z];
        h.Max = [b.Max.X, Math.Max(b.Max.Y, 0f), b.Max.Z];
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus($"✔ Zona de perigo = caixa de '{a.Name}' (com 0,5 m de altura para pegar os pés).");
    }

    private void OnHazardSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_syncingRoomUi) RefreshRoomPanel();
    }

    private void OnHazardKindChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || SelectedHazard() is not { } h || VpHazardKind == null || VpHazardKind.SelectedIndex < 0) return;
        h.Kind = (HazardKind)VpHazardKind.SelectedIndex;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
    }

    /// <summary>Aplica os campos da zona escolhida (mín, máx, dano por segundo).</summary>
    internal bool ApplyHazardFields()
    {
        if (_syncingRoomUi || SelectedHazard() is not { } h) return false;
        if (!TryV3(VpHazardMin, out float[] min) || !TryV3(VpHazardMax, out float[] max) || min[0] > max[0] || min[1] > max[1] || min[2] > max[2] ||
            !int.TryParse(VpHazardDps?.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dps) || dps < 1 || dps > 1000)
        {
            UpdateStatus("✖ Zona de perigo: três números em metros (x y z) com mínimo menor que o máximo, e dano de 1 a 1000 por segundo.", "#F38BA8");
            RefreshRoomPanel();
            return false;
        }
        h.Min = min;
        h.Max = max;
        h.DamagePerSecond = dps;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        return true;
    }

    private void OnHazardFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        ApplyHazardFields();
    }

    private void OnHazardFieldLostFocus(object? sender, RoutedEventArgs e) => ApplyHazardFields();

    // ------------------------------------------------------------------ edição pelo painel

    private void ApplyRoomFields()
    {
        if (_syncingRoomUi || ViewportRoom is not { } room) return;
        if (!TryV3(VpRoomMin, out float[] min) || !TryV3(VpRoomMax, out float[] max) || min[0] >= max[0] || min[1] >= max[1] || min[2] >= max[2])
        {
            UpdateStatus("✖ Limites da sala: use três números em metros (x y z), com o mínimo menor que o máximo.", "#F38BA8");
            RefreshRoomPanel();
            return;
        }
        SetRoomBounds(room, min, max);
    }

    private void SetRoomBounds(RoomGraphNode room, float[] min, float[] max)
    {
        room.MinX = WorldBuilder.ToUnits(min[0]);
        room.MinY = WorldBuilder.ToUnits(min[1]);
        room.MinZ = WorldBuilder.ToUnits(min[2]);
        room.MaxX = WorldBuilder.ToUnits(max[0]);
        room.MaxY = WorldBuilder.ToUnits(max[1]);
        room.MaxZ = WorldBuilder.ToUnits(max[2]);
        SaveRoomGraphsCache();
        RenderRoomGraph();
        RefreshRoomPanel();
        UpdateStatus($"✔ Limites da sala {room.Id} atualizados (rooms.json).");
    }

    private void ApplyPortalFields()
    {
        if (_syncingRoomUi || SelectedPortal() is not { } portal) return;
        if (!TryV3(VpPortalMin, out float[] min) || !TryV3(VpPortalMax, out float[] max) || !TryV3(VpPortalSpawn, out float[] spawn) ||
            min[0] > max[0] || min[1] > max[1] || min[2] > max[2])
        {
            UpdateStatus("✖ Portal: use três números em metros (x y z) em cada campo, com o mínimo menor que o máximo.", "#F38BA8");
            RefreshRoomPanel();
            return;
        }
        if (!byte.TryParse(string.IsNullOrWhiteSpace(VpPortalItem?.Text) ? "0" : VpPortalItem!.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte item) ||
            item > WorldInteractionDef.MaxItemId)
        {
            UpdateStatus($"✖ Portal: 'precisa do item' é o número do item (1 a {WorldInteractionDef.MaxItemId}) ou 0 para aberta.", "#F38BA8");
            return;
        }
        string locked = (VpPortalLocked?.Text ?? string.Empty).Trim();
        if (GameFlowDef.ForBiosFont(locked).Length > GameFlowDef.MaxColumns)
        {
            UpdateStatus($"✖ Portal: mensagem de trancada com mais de {GameFlowDef.MaxColumns} letras.", "#F38BA8");
            return;
        }
        portal.TriggerMin = min;
        portal.TriggerMax = max;
        portal.Spawn = spawn;
        portal.RequiresItem = item;
        portal.LockedText = locked.Length > 0 ? locked : "ESTA TRANCADA.";
        string yawTxt = (VpPortalSpawnYaw?.Text ?? string.Empty).Trim();
        portal.SpawnYaw = yawTxt.Length > 0 && int.TryParse(yawTxt, NumberStyles.Integer, CultureInfo.InvariantCulture, out int deg)
            ? ((deg % 360) + 360) % 360
            : null;
        string camTxt = (VpPortalTargetCam?.Text ?? "-1").Trim();
        portal.TargetCameraZone = int.TryParse(camTxt, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tz)
            ? Math.Clamp(tz, -1, 63)
            : -1;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus(item > 0 ? $"✔ Portal → Sala {portal.ToRoomId}: trancado, abre com o item {item} (rooms.json)." : $"✔ Portal → Sala {portal.ToRoomId} atualizado (rooms.json).");
    }

    private void OnPortalTypeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || SelectedPortal() is not { } portal || VpPortalTipo == null || VpPortalTipo.SelectedIndex < 0) return;
        portal.TransitionType = (uint)VpPortalTipo.SelectedIndex;
        SaveRoomGraphsCache();
        RenderRoomGraph();
        RefreshRoomPanel();
        UpdateStatus($"✔ Passagem → Sala {portal.ToRoomId}: {PortalKindShort(portal.TransitionType)}.");
    }

    private List<uint?> _connectRoomIds = [];

    private static string PortalKindShort(uint t) => t switch
    {
        WorldPortalDef.TransitionSeamless => "Vão Seamless",
        WorldPortalDef.TransitionPassagem => "Estrada/Caminho",
        WorldPortalDef.TransitionCortePreRender => "Corte Pré-Render",
        1 => "Porta",
        0 => "Corte Instantâneo",
        _ => "Streaming/Fade",
    };

    private void OnConnectRoomClick(object? sender, RoutedEventArgs e)
    {
        uint? targetId = VpConnectTargetRoom != null && VpConnectTargetRoom.SelectedIndex >= 0 && VpConnectTargetRoom.SelectedIndex < _connectRoomIds.Count
            ? _connectRoomIds[VpConnectTargetRoom.SelectedIndex]
            : null;
        uint trans = (VpConnectKind?.SelectedIndex ?? 1) switch
        {
            0 => 1u,
            1 => WorldPortalDef.TransitionPassagem,
            2 => WorldPortalDef.TransitionCortePreRender,
            _ => WorldPortalDef.TransitionSeamless,
        };
        bool bi = VpConnectBidirectional?.IsChecked != false;
        ConnectRoomFromViewport(targetId, trans, bi);
    }

    internal (RoomGraphConnection Forward, RoomGraphConnection? Reverse)? ConnectRoomFromViewport(uint? targetRoomId, uint transitionType, bool bidirectional)
    {
        if (ViewportRoom is not { } room)
        {
            UpdateStatus("Abra uma sala no Viewport para criar passagens entre salas.");
            return null;
        }
        Vector3 min, max;
        if (Scene.Active is { Kind: not ObjectKind.Camera } act && BoundsOf([act]) is { } b)
        {
            min = new Vector3(b.Min.X, MathF.Min(b.Min.Y, -1.8f), b.Min.Z);
            max = new Vector3(b.Max.X, MathF.Max(b.Max.Y, 0.2f), b.Max.Z);
        }
        else
        {
            Vector3 c = Viewport3D?.Camera.Target ?? Vector3.Zero;
            min = new Vector3(c.X - 1f, -1.8f, c.Z - 1f);
            max = new Vector3(c.X + 1f, 0.2f, c.Z + 1f);
        }

        RoomGraphNode? target = targetRoomId is { } tid ? _roomNodes.FirstOrDefault(n => n.Id == tid) : null;
        if (target == null)
        {
            uint nextId = _roomNodes.Count > 0 ? _roomNodes.Max(n => n.Id) + 1 : 2;
            target = new RoomGraphNode
            {
                Id = nextId,
                Name = $"Sala {nextId}",
                Scene = WorldRoomDef.DefaultScenePath(nextId),
                TmdAsset = string.Create(CultureInfo.InvariantCulture, $"assets/models/SALA{nextId:000}.TMD"),
                TimAsset = string.Create(CultureInfo.InvariantCulture, $"assets/textures/SALA{nextId:000}.TIM"),
                CanvasX = room.CanvasX + 240,
                CanvasY = room.CanvasY,
                MinX = -4096, MinY = -2048, MinZ = -4096,
                MaxX = 4096, MaxY = 2048, MaxZ = 4096,
                Espaco = room.Espaco,
                Ceu = room.Ceu?.Clone(),
            };
            _roomNodes.Add(target);
            string targetScenePath = Path.Combine(ProjectContext.ProjectDir, ScenePathOf(target));
            if (!File.Exists(targetScenePath))
            {
                var destDoc = new SceneDocument();
                SceneObject piso = destDoc.Add(Primitives.Plane(8f), "PisoInvisivel", Vector3.Zero, ObjectKind.Scenery);
                piso.Collision = CollisionMode.SoChao;
                SceneObject cam = destDoc.Add(Primitives.Create("Câmera"), "CamChegada", new Vector3(0f, -2.2f, -4.5f), ObjectKind.Camera);
                cam.RotationDegrees = CameraFixaOps.RotacaoParaOlhar(cam.Position, new Vector3(0f, -0.5f, 1.5f));
                SceneFile.Save(destDoc, targetScenePath);
            }
        }

        var forward = new RoomGraphConnection
        {
            FromRoomId = room.Id,
            ToRoomId = target.Id,
            TransitionType = transitionType,
            TriggerMin = [min.X, min.Y, min.Z],
            TriggerMax = [max.X, max.Y, max.Z],
            Spawn = [0f, 0f, 1.5f],
            SpawnYaw = 0,
            TargetCameraZone = -1,
            Rotulo = $"{PortalKindShort(transitionType)} → {target.Name}",
        };
        _roomConnections.Add(forward);

        RoomGraphConnection? reverse = null;
        if (bidirectional)
        {
            float cx = (min.X + max.X) * 0.5f;
            float cz = max.Z + 1.6f; // recuado fora da caixa de entrada para evitar loop
            reverse = new RoomGraphConnection
            {
                FromRoomId = target.Id,
                ToRoomId = room.Id,
                TransitionType = transitionType,
                TriggerMin = [-1f, -1.8f, -1f],
                TriggerMax = [1f, 0.2f, 0.2f],
                Spawn = [cx, 0f, cz],
                SpawnYaw = 0,
                TargetCameraZone = -1,
                Rotulo = $"{PortalKindShort(transitionType)} → {room.Name}",
            };
            _roomConnections.Add(reverse);
        }

        SaveRoomGraphsCache();
        RenderRoomGraph();
        RefreshViewportRoomList();
        var outgoing = _roomConnections.Where(c => c.FromRoomId == room.Id).ToList();
        int sel = outgoing.IndexOf(forward);
        if (VpPortalCombo != null && sel >= 0) VpPortalCombo.SelectedIndex = sel;
        RefreshRoomPanel();
        UpdateStatus($"🔗 Passagem criada ({PortalKindShort(transitionType)}): Sala {room.Id} ↔ Sala {target.Id}.");
        return (forward, reverse);
    }

    private void OnTestPortalArrivalClick(object? sender, RoutedEventArgs e) => TestSelectedPortalArrival();

    internal bool TestSelectedPortalArrival()
    {
        if (SelectedPortal() is not { } portal)
        {
            UpdateStatus("Selecione um portal desta sala primeiro.");
            return false;
        }
        SwitchViewportRoom(portal.ToRoomId);
        RefreshViewportRoomList();
        if (Viewport3D != null)
        {
            Vector3 sp = ToV(portal.Spawn);
            Viewport3D.Camera.Target = sp + new Vector3(0, -0.5f, 0);
            if (portal.SpawnYaw is { } deg) Viewport3D.Camera.Yaw = deg;
        }
        SceneObject? zoneCam = null;
        var cams = Scene.Objects.Where(o => o.Kind == ObjectKind.Camera && !o.Hidden).ToList();
        if (portal.TargetCameraZone >= 0)
        {
            var zoned = cams.Where(c => c.Gatilho is { Length: 4 }).ToList();
            if (portal.TargetCameraZone < zoned.Count) zoneCam = zoned[portal.TargetCameraZone];
        }
        zoneCam ??= cams.FirstOrDefault(c => c.Gatilho is { Length: 4 } g &&
            portal.Spawn[0] >= g[0] && portal.Spawn[0] <= g[2] && portal.Spawn[2] >= g[1] && portal.Spawn[2] <= g[3]);
        if (zoneCam != null) Scene.SelectOnly(zoneCam.Id);
        ViewThroughGameCamera();
        UpdateStatus($"🧭 Prévia da chegada em Sala {portal.ToRoomId} ({PortalKindShort(portal.TransitionType)}).");
        return true;
    }

    private void OnRoomFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (sender == VpRoomMin || sender == VpRoomMax) ApplyRoomFields();
        else ApplyPortalFields();
    }

    private void OnRoomFieldLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender == VpRoomMin || sender == VpRoomMax) ApplyRoomFields();
        else ApplyPortalFields();
    }

    private void OnRoomAtmosphereChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || VpRoomAtmo == null || VpRoomAtmo.SelectedIndex < 0) return;
        byte id = Ps1AtmospherePresets.All[VpRoomAtmo.SelectedIndex].Id;
        if (room.Atmosphere == id) return;
        room.Atmosphere = id;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus($"Atmosfera da sala {room.Id}: {Ps1AtmospherePresets.All[VpRoomAtmo.SelectedIndex].Name} (ligue a Prévia PS1 para ver).");
    }

    private void OnRoomFogKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyRoomFog();
    }

    private static readonly string[] s_visualPresets = ["padrao", "noir", "quente", "frio", "terror"];
    private static readonly string[] s_transicoes = ["fade", "wipe_h", "wipe_v", "iris", "dissolve"];

    private void OnRoomVisualPresetChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || VpRoomVisualPreset == null) return;
        int idx = VpRoomVisualPreset.SelectedIndex;
        room.VisualPreset = idx > 0 && idx < s_visualPresets.Length ? s_visualPresets[idx] : null;
        SaveRoomGraphsCache();
    }

    private void OnTexCorrComboChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpTexCorrCombo == null || VpTexCorrCombo.SelectedIndex < 0) return;
        int val = Math.Clamp(VpTexCorrCombo.SelectedIndex, 0, 2);
        GameFlowDef gf = GameFlow;
        if (gf.TextureCorrection == val) return;
        gf.TextureCorrection = val;
        if (SaveGameFlow(gf, "Anti-warp afim"))
            UpdateStatus($"Anti-warp afim (subdivisão adaptativa por aresta DT-476): {val switch { 0 => "Clássico PS1 (0 px)", 1 => "Normal (16 px)", _ => "Alta (8 px)" }}.");
    }

    private void OnLetterboxComboChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpLetterboxCombo == null || VpLetterboxCombo.SelectedIndex < 0) return;
        int val = Math.Clamp(VpLetterboxCombo.SelectedIndex, 0, 2);
        GameFlowDef gf = GameFlow;
        if (gf.LetterboxMode == val) return;
        gf.LetterboxMode = val;
        if (SaveGameFlow(gf, "Letterbox GPU"))
            UpdateStatus($"Letterbox cinematográfico PS1 (DR_AREA + barras): {val switch { 0 => "320×240 cheio", 1 => "320×208 (−13,3% fillrate GPU)", _ => "320×192 (−20% fillrate GPU)" }}.");
    }

    private void OnRoomTransicaoChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || VpRoomTransicao == null) return;
        int idx = VpRoomTransicao.SelectedIndex;
        room.TransicaoEntrada = idx > 0 && idx < s_transicoes.Length ? s_transicoes[idx] : null;
        SaveRoomGraphsCache();
    }

    private void OnRoomVisualFlagChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncingRoomUi || ViewportRoom is not { } room) return;
        if (VpRoomDithering != null) room.DitheringAtivo = VpRoomDithering.IsChecked == true ? null : false;
        if (VpRoomCameraLivre != null) room.CameraLivre = VpRoomCameraLivre.IsChecked == true ? true : null;
        SaveRoomGraphsCache();
    }

    private void OnRoomVfxBudgetLostFocus(object? sender, RoutedEventArgs e)
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || VpRoomVfxBudget == null) return;
        string t = (VpRoomVfxBudget.Text ?? "").Trim();
        if (t.Length == 0) room.OrcamentoVfx = null;
        else if (int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v >= 0 && v <= 128) room.OrcamentoVfx = v;
        SaveRoomGraphsCache();
    }

    private void OnRoomFogLostFocus(object? sender, RoutedEventArgs e) => ApplyRoomFog();

    /// <summary>Neblina da sala em metros ("início fim"; "0 0" = a da atmosfera). Inválida: recusa.</summary>
    internal bool ApplyRoomFog()
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || VpRoomFog == null) return false;
        string[] parts = (VpRoomFog.Text ?? string.Empty).Replace(',', '.').Split([' ', ';'], StringSplitOptions.RemoveEmptyEntries);
        float near = 0, far = 0;
        bool ok = parts.Length == 2 && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out near) &&
                  float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out far);
        List<string> problems = ok ? WorldRoomDef.ValidateFog(near, far) : ["neblina: escreva 'início fim' em metros (ex.: 2 9; 0 0 = a da atmosfera)"];
        if (problems.Count > 0)
        {
            UpdateStatus("✖ " + string.Join("; ", problems) + ".", "#F38BA8");
            RefreshRoomPanel();
            return false;
        }
        if (room.FogNear == near && room.FogFar == far) return true;
        room.FogNear = near;
        room.FogFar = far;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus(far > 0
            ? string.Create(CultureInfo.InvariantCulture, $"Neblina da sala {room.Id}: começa em {near:0.##} m e fecha em {far:0.##} m (o jogo não desenha o que fica além; ligue a Prévia PS1).")
            : $"Neblina da sala {room.Id}: a da atmosfera.");
        return true;
    }

    /// <summary>A cor da neblina no painel: a livre da sala ou, desmarcada, a da atmosfera (só para ver).</summary>
    private void RefreshFogColor(RoomGraphNode room)
    {
        Ps1AtmospherePresets.Preset? p = Ps1AtmospherePresets.ForRoom(room.Atmosphere, room.FogNear, room.FogFar, room.FogColor);
        byte r = p?.R ?? 0, g = p?.G ?? 0, b = p?.B ?? 0;
        if (VpFogColorOn != null) VpFogColorOn.IsChecked = room.FogColor != null;
        if (VpFogColorSliders != null) VpFogColorSliders.IsVisible = room.FogColor != null;
        if (VpFogColorR != null) VpFogColorR.Value = r;
        if (VpFogColorG != null) VpFogColorG.Value = g;
        if (VpFogColorB != null) VpFogColorB.Value = b;
        if (VpFogColorRText != null) VpFogColorRText.Text = r.ToString(CultureInfo.InvariantCulture);
        if (VpFogColorGText != null) VpFogColorGText.Text = g.ToString(CultureInfo.InvariantCulture);
        if (VpFogColorBText != null) VpFogColorBText.Text = b.ToString(CultureInfo.InvariantCulture);
        if (VpFogColorSwatch != null) VpFogColorSwatch.Background = new SolidColorBrush(Color.FromRgb(r, g, b));
    }

    private void OnFogColorChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncingRoomUi || VpFogColorOn == null) return;
        if (VpFogColorOn.IsChecked == true)
        {
            // começa da cor da atmosfera, para o ajuste partir do que já se via
            var p = ViewportRoom is { } room ? Ps1AtmospherePresets.ForRoom(room.Atmosphere, room.FogNear, room.FogFar) : null;
            SetRoomFogColor([p?.R ?? 0, p?.G ?? 0, p?.B ?? 0]);
        }
        else SetRoomFogColor(null);
    }

    private void OnFogColorSliderChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_syncingRoomUi || VpFogColorOn?.IsChecked != true || VpFogColorR == null || VpFogColorG == null || VpFogColorB == null) return;
        SetRoomFogColor([(int)Math.Round(VpFogColorR.Value), (int)Math.Round(VpFogColorG.Value), (int)Math.Round(VpFogColorB.Value)]);
    }

    /// <summary>A cor livre da neblina da sala (23/10): [r, g, b] de 0 a 255, ou null para a da atmosfera.</summary>
    internal bool SetRoomFogColor(int[]? color)
    {
        if (ViewportRoom is not { } room) return false;
        List<string> problems = WorldRoomDef.ValidateFogColor(color);
        if (problems.Count > 0)
        {
            UpdateStatus("✖ " + string.Join("; ", problems) + ".", "#F38BA8");
            return false;
        }
        if (room.FogColor is { } old && color != null && old.SequenceEqual(color)) return true;
        if (room.FogColor == null && color == null) return true;
        room.FogColor = color;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus(color != null
            ? $"Cor da neblina da sala {room.Id}: {color[0]}, {color[1]}, {color[2]} (também o fundo da tela; ligue a Prévia PS1)."
            : $"Cor da neblina da sala {room.Id}: a da atmosfera.");
        return true;
    }

    private void OnRoomTexFarKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyRoomTexFar();
    }

    private void OnRoomTexFarLostFocus(object? sender, RoutedEventArgs e) => ApplyRoomTexFar();

    /// <summary>Textura até (item 58, 1a), em metros; 0 = sempre com textura. Inválida: recusa.</summary>
    internal bool ApplyRoomTexFar()
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || VpRoomTexFar == null) return false;
        bool ok = float.TryParse((VpRoomTexFar.Text ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float m);
        List<string> problems = ok ? WorldRoomDef.ValidateTexFar(m) : ["textura até: um número em metros (0 = sempre com textura)"];
        if (problems.Count > 0)
        {
            UpdateStatus("✖ " + string.Join("; ", problems) + ".", "#F38BA8");
            RefreshRoomPanel();
            return false;
        }
        if (room.TexFar == m) return true;
        room.TexFar = m;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus(m > 0
            ? string.Create(CultureInfo.InvariantCulture, $"Sala {room.Id}: além de {m:0.##} m o cenário sai liso, na cor média da textura.")
            : $"Sala {room.Id}: o cenário sempre com textura.");
        return true;
    }

    // ------------------------------------------------------------------ a sala do outro lado da porta (pendência do item 59)

    private readonly Dictionary<string, (DateTime Data, SceneDocument Doc)> _salaVizinhaCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Quantas salas vizinhas a prévia está mostrando agora (o teste lê).</summary>
    internal int SalasVizinhasNoViewport { get; private set; }

    /// <summary>
    /// A sala do outro lado de cada porta sem tela de carregamento da sala aberta, no lugar em que o jogo a desenha pela
    /// abertura: a cena dela deslocada pelo <see cref="WorldBuilder.SeamlessLink"/> (a porta de volta encaixada nesta).
    /// Só para ver: não entra na cena aberta, não dá para escolher. As cenas lidas ficam guardadas até o arquivo mudar.
    /// </summary>
    internal void SalaVizinhaPreview(RoomGraphNode room)
    {
        if (Viewport3D == null) return;
        Viewport3D.ExtraItems.Clear();
        SalasVizinhasNoViewport = 0;
        if (ProjectContext.ProjectDir is not { } dir) return;
        WorldFile world = WorldFromGraph();
        foreach (WorldPortalDef p in world.Portals.Where(p => p.From == room.Id && p.Transition == WorldPortalDef.TransitionSeamless))
        {
            var (off, _) = WorldBuilder.SeamlessLink(world, p, []);
            if (off.All(v => v == 0) || _roomNodes.FirstOrDefault(n => n.Id == p.To) is not { } other) continue;
            string path = Path.Combine(dir, ScenePathOf(other).Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) continue;
            DateTime data = File.GetLastWriteTimeUtc(path);
            if (!_salaVizinhaCache.TryGetValue(path, out var c) || c.Data != data)
            {
                try
                {
                    var doc = new SceneDocument();
                    doc.ReplaceAll(SceneFile.Load(path));
                    c = (data, doc);
                    _salaVizinhaCache[path] = c;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
                {
                    continue; // a cena ilegível é avisada quando a sala dela é aberta
                }
            }
            Matrix4x4 desloca = Matrix4x4.CreateTranslation(off[0] / (float)WorldBuilder.UnitsPerMeter, off[1] / (float)WorldBuilder.UnitsPerMeter,
                off[2] / (float)WorldBuilder.UnitsPerMeter);
            foreach (SceneObject o in c.Doc.Objects.Where(o => !o.Hidden && o.Kind != ObjectKind.Camera))
                Viewport3D.ExtraItems.Add(new ViewportItem(o.Mesh, c.Doc.WorldMatrix(o) * desloca, false, false, Guid.Empty, o.Texture, o.Material));
            SalasVizinhasNoViewport++;
        }
        Viewport3D.InvalidateVisual();
    }

    // ------------------------------------------------------------------ a prévia animada do clima (pendência do item 61f)

    /// <summary>O id dos contornos das partículas do clima no Viewport (os outros contornos ficam como estão).</summary>
    internal const int ClimaOverlayId = -61;

    private Avalonia.Threading.DispatcherTimer? _climaTimer;
    private RoomGraphNode? _climaRoom;
    private readonly System.Diagnostics.Stopwatch _climaRelogio = System.Diagnostics.Stopwatch.StartNew();

    /// <summary>Quantos quadros da prévia animada do clima já foram desenhados (o teste lê).</summary>
    internal int ClimaPreviewFrames { get; private set; }

    /// <summary>
    /// Liga (ou desliga) a prévia animada do clima da sala no Viewport: as gotas caem, os flocos balançam e as folhas
    /// giram, no vento da sala, a ~10 quadros por segundo (o Viewport desenha a cena inteira a cada quadro; mais rápido
    /// pesaria nas salas grandes). As velocidades são as do jogo (weather.c): a chuva ~7,6 m/s, a neve ~0,6 m/s, as
    /// folhas ~0,5 m/s, mais o vento.
    /// </summary>
    internal void ClimaPreviewStart(RoomGraphNode room)
    {
        _climaRoom = room.Clima is { Tipo: not WeatherKind.Nenhum } ? room : null;
        if (_climaRoom == null)
        {
            _climaTimer?.Stop();
            Viewport3D?.Overlays.RemoveAll(o => o.Id == ClimaOverlayId);
            return;
        }
        ClimaPreviewTick();
        if (_climaTimer == null)
        {
            _climaTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _climaTimer.Tick += (_, _) =>
            {
                if (_climaRoom == null || Viewport3D == null || !Viewport3D.IsEffectivelyVisible) return;
                ClimaPreviewTick();
                Viewport3D.InvalidateVisual();
            };
        }
        _climaTimer.Start();
    }

    /// <summary>Um quadro da prévia: as partículas na posição do tempo de agora (a mesma amostra, a queda dá a volta na altura).</summary>
    internal void ClimaPreviewTick()
    {
        if (_climaRoom is not { Clima: { } clima } room || Viewport3D == null) return;
        Viewport3D.Overlays.RemoveAll(o => o.Id == ClimaOverlayId);
        double t = _climaRelogio.Elapsed.TotalSeconds;
        var rnd = new Random((int)room.Id * 7919 + 1); // a mesma amostra (as partículas não pulam de lugar)
        int n = Math.Max(4, clima.Particulas / 3);
        float queda = clima.Tipo switch { WeatherKind.Chuva => 7.6f, WeatherKind.Neve => 0.6f, _ => 0.5f };
        float balanco = clima.Tipo switch { WeatherKind.Chuva => 0f, WeatherKind.Neve => 0.06f, _ => 0.15f };
        float altura = clima.Tipo == WeatherKind.Chuva ? 0.35f : 0.06f, topo = 3f;
        string cor = clima.Tipo switch { WeatherKind.Chuva => "#74C7EC", WeatherKind.Neve => "#F5F5F5", _ => "#D08C3C" };
        float x0 = M(room.MinX), x1 = M(room.MaxX), z0 = M(room.MinZ), z1 = M(room.MaxZ);
        for (int k = 0; k < n; k++)
        {
            float bx = (float)rnd.NextDouble(), bz = (float)rnd.NextDouble(), by = (float)rnd.NextDouble(), fase = (float)rnd.NextDouble() * 6.28f;
            // cai do topo (3 m) ao chão e volta ao topo; o vento e o balanço empurram de lado (e dão a volta na sala)
            float y = -topo + (float)((by * topo + t * queda) % topo);
            float sway = balanco * MathF.Sin((float)t * 3f + fase);
            float x = x0 + Volta(bx * (x1 - x0) + (float)t * clima.VentoX + sway, x1 - x0);
            float z = z0 + Volta(bz * (z1 - z0) + (float)t * clima.VentoZ, z1 - z0);
            Viewport3D.Overlays.Add(new ViewportOverlay(new Vector3(x, y - altura, z), new Vector3(x + 0.02f, y, z + 0.02f), Hex(cor), "", null, ClimaOverlayId));
        }
        ClimaPreviewFrames++;
    }

    private static float Volta(float v, float lado) => lado <= 0 ? 0 : ((v % lado) + lado) % lado;

    private void OnRoomClimaKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyRoomClima();
    }

    private void OnRoomClimaLostFocus(object? sender, RoutedEventArgs e) => ApplyRoomClima();

    /// <summary>O clima da sala (item 61f): "tipo intensidade ventoX ventoZ"; vazio = sem clima. Inválido: recusa.</summary>
    internal bool ApplyRoomClima()
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || VpRoomClima == null) return false;
        WorldWeatherDef? w = WorldWeatherDef.Parse(VpRoomClima.Text, out List<string> problems);
        if (problems.Count > 0)
        {
            UpdateStatus("✖ " + string.Join("; ", problems) + ".", "#F38BA8");
            RefreshRoomPanel();
            return false;
        }
        if (WorldWeatherDef.Format(w) == WorldWeatherDef.Format(room.Clima)) return true;
        room.Clima = w;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus(w == null ? $"Sala {room.Id}: sem clima." : $"Sala {room.Id}: clima {WorldWeatherDef.Format(w)} ({w.Particulas} partículas de {WorldWeatherDef.MaxParticles}).");
        return true;
    }

    private void OnRoomPocasKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyRoomPocas();
    }

    private void OnRoomPocasLostFocus(object? sender, RoutedEventArgs e) => ApplyRoomPocas();

    /// <summary>As poças da sala (item 61f): "x0 z0 x1 z1; ..." em metros; vazio = nenhuma. Inválidas: recusa.</summary>
    internal bool ApplyRoomPocas()
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || VpRoomPocas == null) return false;
        List<float[]>? p = WorldWeatherDef.ParsePocas(VpRoomPocas.Text, out List<string> problems);
        if (problems.Count > 0)
        {
            UpdateStatus("✖ " + string.Join("; ", problems) + ".", "#F38BA8");
            RefreshRoomPanel();
            return false;
        }
        if (WorldWeatherDef.FormatPocas(p) == WorldWeatherDef.FormatPocas(room.Pocas)) return true;
        room.Pocas = p;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus($"Sala {room.Id}: {p?.Count ?? 0} poça(s).");
        return true;
    }

    /// <summary>Item 61f: ouvir o trovão do sintetizador (o mesmo do som TROVAO do jogo, na taxa do PS1).</summary>
    private void OnRoomTrovaoClick(object? sender, RoutedEventArgs e)
    {
        short[] pcm = Ps1Engine.Core.Audio.SoundSynth.Generate("trovao");
        short[] ps1 = Ps1Engine.Core.Audio.GameSounds.Resample(pcm, (uint)Ps1Engine.Core.Audio.SoundSynth.Rate, 11025);
        PlayWav(Ps1Engine.Core.Producao.IaPosProcesso.ToWav(ps1, 11025), "Trovão (o som TROVAO do jogo; no script: raio metros força)");
    }

    private void OnRoomPaletteKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyRoomPalette();
    }

    private void OnRoomPaletteLostFocus(object? sender, RoutedEventArgs e) => ApplyRoomPalette();

    /// <summary>A paleta animada da sala (item 58, 1c): "textura 1ª_cor cores quadros; ..."; vazio = nenhuma. Inválida: recusa.</summary>
    internal bool ApplyRoomPalette()
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || VpRoomPalette == null) return false;
        List<WorldPaletteCycleDef>? cycles = WorldPaletteCycleDef.Parse(VpRoomPalette.Text, out List<string> problems);
        if (problems.Count > 0)
        {
            UpdateStatus("✖ " + string.Join("; ", problems) + ".", "#F38BA8");
            RefreshRoomPanel();
            return false;
        }
        if (WorldPaletteCycleDef.Format(cycles) == WorldPaletteCycleDef.Format(room.PaletteCycles)) return true;
        room.PaletteCycles = cycles;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus(cycles != null
            ? $"Sala {room.Id}: {cycles.Count} paleta(s) animada(s) ({WorldPaletteCycleDef.Format(cycles)}); a textura tem de ser desta sala (o build confere)."
            : $"Sala {room.Id}: sem paleta animada.");
        return true;
    }

    private void OnRoomFollowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyRoomFollow();
    }

    private void OnRoomFollowLostFocus(object? sender, RoutedEventArgs e) => ApplyRoomFollow();

    /// <summary>A câmera que segue o jogador (DT-191): "distância altura" em metros; vazio = a câmera fixa da sala.</summary>
    internal bool ApplyRoomFollow()
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || VpRoomFollow == null) return false;
        string[] parts = (VpRoomFollow.Text ?? string.Empty).Replace(',', '.').Split([' ', ';'], StringSplitOptions.RemoveEmptyEntries);
        float[]? seg = null;
        List<string> problems = [];
        if (parts.Length > 0)
        {
            bool ok = parts.Length == 2 && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float d) &&
                      float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float h) && (seg = [d, h]) != null;
            problems = ok ? WorldRoomDef.ValidateFollow(seg) : ["câmera de seguir: escreva 'distância altura' em metros (ex.: 3,5 1,6; vazio = a câmera fixa)"];
        }
        if (problems.Count > 0)
        {
            UpdateStatus("✖ " + string.Join("; ", problems) + ".", "#F38BA8");
            RefreshRoomPanel();
            return false;
        }
        if (seg == null && room.CameraSeguir == null || seg != null && room.CameraSeguir is { } old && old.SequenceEqual(seg)) return true;
        room.CameraSeguir = seg;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus(seg != null
            ? string.Create(CultureInfo.InvariantCulture, $"Sala {room.Id}: a câmera segue o jogador a {seg[0]:0.##} m atrás e {seg[1]:0.##} m acima (encosta na parede).")
            : $"Sala {room.Id}: a câmera fixa da sala.");
        return true;
    }

    private void OnRoomLoadKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyRoomLoadRadius();
    }

    private void OnRoomLoadLostFocus(object? sender, RoutedEventArgs e) => ApplyRoomLoadRadius();

    /// <summary>Carregamento por distância da sala ("carregar até", metros; 0 = a sala inteira). Inválido: recusa.</summary>
    internal bool ApplyRoomLoadRadius()
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || VpRoomLoad == null) return false;
        string t = (VpRoomLoad.Text ?? string.Empty).Trim().Replace(',', '.');
        List<string> problems = float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out float r)
            ? WorldRoomDef.ValidateLoadRadius(r) : ["carregar até: um número em metros (0 = a sala inteira)"];
        if (problems.Count > 0)
        {
            UpdateStatus("✖ " + string.Join("; ", problems) + ".", "#F38BA8");
            RefreshRoomPanel();
            return false;
        }
        if (room.LoadRadius == r) return true;
        room.LoadRadius = r;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus(r > 0
            ? string.Create(CultureInfo.InvariantCulture, $"Sala {room.Id}: o jogo carrega só o cenário a até {r:0.#} m do jogador (células de {WorldRoomDef.CellMeters(r):0.#} m, com as texturas delas).")
            : $"Sala {room.Id}: o cenário inteiro é carregado ao entrar.");
        return true;
    }

    private static bool SameLight(WorldLightDef a, WorldLightDef b) =>
        a.Color.SequenceEqual(b.Color) && a.Ambient.SequenceEqual(b.Ambient) && Vector3.Distance(a.DirectionVector(), b.DirectionVector()) < 1e-3f;

    private void OnLightPresetChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || VpLightPreset is not { SelectedIndex: >= 0 } c || c.SelectedIndex >= WorldLightDef.Presets.Length) return;
        WorldLightDef preset = WorldLightDef.Presets[c.SelectedIndex].Light.Clone();
        preset.Points = room.Light.Points.Select(p => p.Clone()).ToList(); // a predefinição troca só a luz geral; os postes ficam
        SetRoomLight(preset, WorldLightDef.Presets[c.SelectedIndex].Name);
    }

    private void OnLightFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyLightFields();
    }

    private void OnLightFieldLostFocus(object? sender, RoutedEventArgs e) => ApplyLightFields();

    /// <summary>Aplica os campos da luz (giro e altura em graus; cor e ambiente em % por canal). Inválido: recusa.</summary>
    internal bool ApplyLightFields()
    {
        if (_syncingRoomUi || ViewportRoom is not { } room) return false;
        static float[]? Nums(TextBox? b, int n)
        {
            string[] parts = (b?.Text ?? string.Empty).Replace(',', '.').Split([' ', ';'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != n) return null;
            var v = new float[n];
            for (int i = 0; i < n; i++) if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return null;
            return v;
        }
        float[]? ang = Nums(VpLightAngles, 2), col = Nums(VpLightColor, 3), amb = Nums(VpLightAmbient, 3);
        var light = new WorldLightDef
        {
            Direction = ang != null ? WorldLightDef.FromAngles(ang[0], Math.Clamp(ang[1], -90, 90)) : room.Light.Direction,
            Color = col?.Select(x => (int)MathF.Round(x)).ToArray() ?? [],
            Ambient = amb?.Select(x => (int)MathF.Round(x)).ToArray() ?? [],
            Points = room.Light.Points.Select(p => p.Clone()).ToList(),
        };
        List<string> problems = light.Validate();
        if (ang == null) problems.Insert(0, "direção: 'giro altura' em graus (ex.: 150 55)");
        if (problems.Count > 0)
        {
            UpdateStatus("✖ Luz da sala: " + string.Join("; ", problems) + ".", "#F38BA8");
            RefreshRoomPanel();
            return false;
        }
        if (SameLight(light, room.Light)) return true;
        SetRoomLight(light, "personalizada");
        return true;
    }

    private void SetRoomLight(WorldLightDef light, string label)
    {
        if (ViewportRoom is not { } room) return;
        room.Light = light;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        Viewport3D?.InvalidateVisual();
        UpdateStatus($"Luz da sala {room.Id}: {label} (a Prévia PS1 mostra como no jogo).");
    }

    private void OnPortalSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_syncingRoomUi) RefreshRoomPanel();
    }

    /// <summary>Caixa (metros) que envolve os objetos dados, já com as transformações.</summary>
    private (Vector3 Min, Vector3 Max)? BoundsOf(IEnumerable<SceneObject> objects)
    {
        var pts = objects.SelectMany(o => o.Mesh.Positions.Select(p => Vector3.Transform(p, Scene.WorldMatrix(o)))).ToList();
        if (pts.Count == 0) return null;
        return (pts.Aggregate(Vector3.Min), pts.Aggregate(Vector3.Max));
    }

    /// <summary>"Limites = cenário": a caixa da sala passa a envolver todo o cenário da cena.</summary>
    private void OnRoomBoundsFromSceneClick(object? sender, RoutedEventArgs e)
    {
        if (ViewportRoom is not { } room) return;
        if (BoundsOf(Scene.Objects.Where(o => o.Kind == ObjectKind.Scenery && !o.Hidden)) is not { } b)
        {
            UpdateStatus("Nada de cenário na cena para medir.");
            return;
        }
        SetRoomBounds(room, [b.Min.X, b.Min.Y, b.Min.Z], [b.Max.X, b.Max.Y, b.Max.Z]);
    }

    /// <summary>"Área = objeto ativo": a área do portal passa a ser a caixa do objeto ativo (ex.: um cubo na porta).</summary>
    private void OnPortalFromObjectClick(object? sender, RoutedEventArgs e)
    {
        if (SelectedPortal() is not { } portal || Scene.Active is not { } a || BoundsOf([a]) is not { } b)
        {
            UpdateStatus("Escolha um portal e clique num objeto da cena (ex.: um cubo na porta).");
            return;
        }
        portal.TriggerMin = [b.Min.X, b.Min.Y, b.Min.Z];
        portal.TriggerMax = [b.Max.X, b.Max.Y, b.Max.Z];
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus($"✔ Área do portal → Sala {portal.ToRoomId} = caixa de '{a.Name}'.");
    }

    /// <summary>"Ver pela câmera do jogo": o Viewport passa a olhar pela câmera da sala, com o campo de visão do jogo.</summary>
    internal bool ViewThroughGameCamera()
    {
        // a câmera escolhida (para conferir cada câmera com gatilho); sem escolha, a 1ª (a do começo da sala)
        SceneObject? cam = Scene.Active is { Kind: ObjectKind.Camera } ativa ? ativa : Scene.Objects.FirstOrDefault(o => o.Kind == ObjectKind.Camera);
        if (Viewport3D == null || cam == null)
        {
            UpdateStatus("A cena não tem câmera do jogo: use Adicionar → Câmera do jogo.");
            return false;
        }
        Matrix4x4 m = Scene.WorldMatrix(cam);
        Vector3 pos = Vector3.Transform(Vector3.Zero, m);
        Vector3 f = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, m));
        OrbitCamera c = Viewport3D.Camera;
        const float d = Viewport3DControl.DistanciaCameraJogo;
        c.Orthographic = false;
        c.Target = pos + f * d;
        c.Distance = d;
        c.Pitch = MathF.Asin(Math.Clamp(f.Y, -1f, 1f)) * 180f / MathF.PI;
        c.Yaw = MathF.Atan2(f.X, f.Z) * 180f / MathF.PI;
        // tela de 240 linhas e distância de projeção H da sala (256 sem FOV no preset), ou FOV próprio da câmera
        int h = Viewport3D.Atmosphere is { } atmo ? Ps1AtmospherePresets.EffectiveH(atmo) : Ps1AtmospherePresets.DefaultH;
        c.FovYDegrees = cam.CameraFov is { } cf
            ? Math.Clamp(cf, CameraFixaOps.MinFovGraus, CameraFixaOps.MaxFovGraus)
            : 2f * MathF.Atan(120f / h) * 180f / MathF.PI;
        Viewport3D.CameraBackdropPreviewLookup ??= CarregarFundoParaPrevia;
        if (CarregarFundoParaPrevia(cam) is { } bg)
        {
            Viewport3D.FundoCameraPixels = bg.Pixels;
            Viewport3D.FundoCameraLargura = bg.W;
            Viewport3D.FundoCameraAltura = bg.H;
            Viewport3D.MascarasCameraAtiva = cam.FundoMascaras;
        }
        else
        {
            Viewport3D.FundoCameraPixels = null;
            Viewport3D.MascarasCameraAtiva = cam.FundoMascaras;
        }
        Viewport3D.Ps1Preview = true;
        Viewport3D.InvalidateVisual();
        UpdateViewportButtons();
        UpdateStatus($"Vista pela câmera do jogo '{cam.Name}' (Prévia PS1 ligada). Gire a vista para sair.");
        return true;
    }

    private readonly Dictionary<string, (DateTime Mtime, int[] Pixels, int W, int H)> _bgPreviewCache = new(StringComparer.OrdinalIgnoreCase);

    internal (int[] Pixels, int W, int H)? CarregarFundoParaPrevia(SceneObject cam)
    {
        if (string.IsNullOrWhiteSpace(cam.FundoImagem)) return null;
        string full = Path.IsPathRooted(cam.FundoImagem)
            ? cam.FundoImagem
            : Path.Combine(ProjectContext.ProjectDir, cam.FundoImagem.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full)) return null;
        DateTime mt = File.GetLastWriteTimeUtc(full);
        if (_bgPreviewCache.TryGetValue(full, out var cached) && cached.Mtime == mt)
            return (cached.Pixels, cached.W, cached.H);
        if (Ps1FundoPreBuilder.LerImagemArgb(full) is not { } loaded) return null;
        _bgPreviewCache[full] = (mt, loaded.Pixels, loaded.W, loaded.H);
        return loaded;
    }

    // ------------------------------------------------------------------ espaço aberto/fechado, física por sala e editor completo de câmera fixa

    private void OnRoomSpaceChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpRoomSpaceType == null || ViewportRoom is not { } room || VpRoomSpaceType.SelectedIndex < 0) return;
        SetRoomSpaceType((TipoEspacoSala)VpRoomSpaceType.SelectedIndex);
    }

    internal void SetRoomSpaceType(TipoEspacoSala tipo)
    {
        if (ViewportRoom is not { } room) return;
        room.Espaco = tipo;
        if (tipo == TipoEspacoSala.Aberto)
        {
            room.Ceu ??= WorldSkyDef.PresetCampoAbertoOot();
            if (!room.ReverbManual.HasValue || room.ReverbManual == false) room.ReverbMode = 0;
        }
        else
        {
            room.Ceu = null;
            if (!room.ReverbManual.HasValue || room.ReverbManual == false) room.ReverbMode = 1;
        }
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus(tipo == TipoEspacoSala.Aberto
            ? $"🌤 Sala {room.Id}: Espaço aberto (céu OoT + ciclo dia/noite ligados, reverb externo)."
            : $"🏠 Sala {room.Id}: Espaço fechado (interior, paredes contêm, reverb de sala).");
    }

    private DispatcherTimer? _skyCycleTimer;

    private void RefreshSkyUi(RoomGraphNode room)
    {
        WorldSkyDef? sky = room.Ceu;
        if (VpSkyPreset != null)
        {
            VpSkyPreset.SelectedIndex = sky == null ? 0
                : sky.CicloDiaNoite && sky.SkyboxNuvens ? 1
                : !sky.CicloDiaNoite && sky.SkyboxNuvens && sky.HoraInicial is >= 16.5f and <= 18.8f ? 2
                : !sky.CicloDiaNoite && sky.SkyboxNuvens && (sky.HoraInicial >= 19.5f || sky.HoraInicial < 4.5f) ? 3
                : !sky.CicloDiaNoite && sky.SkyboxNuvens ? 4
                : 5;
        }
        if (VpSkyCycleOn != null) VpSkyCycleOn.IsChecked = sky?.CicloDiaNoite == true;
        if (VpSkyCloudsOn != null) VpSkyCloudsOn.IsChecked = sky?.SkyboxNuvens == true;
        if (VpSkySunMoonOn != null) VpSkySunMoonOn.IsChecked = sky?.MostrarSolELua == true;
        if (VpSkySyncLightOn != null) VpSkySyncLightOn.IsChecked = sky?.SincronizarLuzENeblina == true;
        foreach (Control? c in new Control?[] { VpSkyCycleOn, VpSkyCloudsOn, VpSkySunMoonOn, VpSkySyncLightOn, VpSkyHourSlider, BtnVpSkyPlayCycle, VpSkyDaySeconds })
        {
            if (c != null) c.IsEnabled = sky != null;
        }
        float hour = Viewport3D?.SkyPreviewHour ?? sky?.HoraInicial ?? 10f;
        if (VpSkyHourSlider != null) VpSkyHourSlider.Value = Math.Clamp(hour, 0f, 24f);
        UpdateSkyHourLabel(hour);
        if (VpSkyDaySeconds != null && !VpSkyDaySeconds.IsFocused)
            VpSkyDaySeconds.Text = (sky?.DuracaoDiaSegundos ?? 240f).ToString("0", CultureInfo.InvariantCulture);
    }

    private void UpdateSkyHourLabel(float hour)
    {
        if (VpSkyHourLabel == null) return;
        float h = hour % 24f;
        if (h < 0f) h += 24f;
        int hh = (int)h;
        int mm = Math.Clamp((int)MathF.Floor((h - hh) * 60f), 0, 59);
        SkySample s = SkyCycleMath.Sample(h);
        VpSkyHourLabel.Text = string.Create(CultureInfo.InvariantCulture, $"{hh:00}:{mm:00} ({s.PeriodoNome})");
    }

    private void OnSkyPresetChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpSkyPreset == null || VpSkyPreset.SelectedIndex < 0) return;
        ApplySkyPreset(VpSkyPreset.SelectedIndex);
    }

    internal void ApplySkyPreset(int presetIndex)
    {
        if (ViewportRoom is not { } room) return;
        room.Ceu = presetIndex switch
        {
            0 => null,
            1 => WorldSkyDef.PresetCampoAbertoOot(),
            2 => WorldSkyDef.PresetPorDoSol(),
            3 => WorldSkyDef.PresetNoiteComLua(),
            4 => WorldSkyDef.PresetAmanhecer(),
            _ => new WorldSkyDef { Topo = [65, 118, 210], Meio = [148, 190, 232] },
        };
        if (room.Ceu != null && Viewport3D != null) Viewport3D.SkyPreviewHour = room.Ceu.HoraInicial;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus(room.Ceu == null
            ? $"Sala {room.Id}: céu desativado."
            : $"🌤 Sala {room.Id}: céu atualizado ({room.Ceu.HoraInicial:0.#}h, nuvens={(room.Ceu.SkyboxNuvens ? "sim" : "não")}).");
    }

    private void OnSkyOptionChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncingRoomUi || ViewportRoom is not { Ceu: { } sky }) return;
        sky.CicloDiaNoite = VpSkyCycleOn?.IsChecked == true;
        sky.SkyboxNuvens = VpSkyCloudsOn?.IsChecked == true;
        sky.MostrarSolELua = VpSkySunMoonOn?.IsChecked == true;
        sky.SincronizarLuzENeblina = VpSkySyncLightOn?.IsChecked == true;
        if (Viewport3D != null) { Viewport3D.SkyConfig = sky; Viewport3D.InvalidateVisual(); }
        SaveRoomGraphsCache();
    }

    private void OnSkyHourChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_syncingRoomUi) return;
        SetSkyPreviewHour((float)e.NewValue);
    }

    internal void SetSkyPreviewHour(float hour)
    {
        float h = Math.Clamp(hour, 0f, 24f);
        if (ViewportRoom?.Ceu is { } sky)
        {
            sky.HoraInicial = h;
            SaveRoomGraphsCache();
        }
        UpdateSkyHourLabel(h);
        if (Viewport3D != null)
        {
            Viewport3D.SkyPreviewHour = h;
            Viewport3D.SkyConfig = ViewportRoom?.Ceu;
            Viewport3D.InvalidateVisual();
        }
    }

    private void OnSkyPlayCycleClick(object? sender, RoutedEventArgs e) => ToggleSkyCycleSimulation();

    internal bool ToggleSkyCycleSimulation()
    {
        if (_skyCycleTimer is { IsEnabled: true })
        {
            _skyCycleTimer.Stop();
            if (BtnVpSkyPlayCycle != null) BtnVpSkyPlayCycle.Content = "▶ Simular";
            return false;
        }
        _skyCycleTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _skyCycleTimer.Tick -= OnSkyCycleTick;
        _skyCycleTimer.Tick += OnSkyCycleTick;
        _skyCycleTimer.Start();
        if (BtnVpSkyPlayCycle != null) BtnVpSkyPlayCycle.Content = "⏸ Pausar";
        return true;
    }

    private void OnSkyCycleTick(object? sender, EventArgs e)
    {
        if (Viewport3D == null || ViewportRoom?.Ceu is not { } sky)
        {
            _skyCycleTimer?.Stop();
            if (BtnVpSkyPlayCycle != null) BtnVpSkyPlayCycle.Content = "▶ Simular";
            return;
        }
        float nextHour = (Viewport3D.SkyPreviewHour + 0.12f) % 24f;
        Viewport3D.SkyPreviewHour = nextHour;
        Viewport3D.SkyCloudYaw += 0.025f * Math.Max(0.1f, sky.VelocidadeNuvens);
        _syncingRoomUi = true;
        try
        {
            if (VpSkyHourSlider != null) VpSkyHourSlider.Value = nextHour;
            UpdateSkyHourLabel(nextHour);
        }
        finally { _syncingRoomUi = false; }
        Viewport3D.InvalidateVisual();
    }

    private void OnSkyDaySecondsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { ApplySkyDaySeconds(); e.Handled = true; }
    }

    private void OnSkyDaySecondsLostFocus(object? sender, RoutedEventArgs e) => ApplySkyDaySeconds();

    private void ApplySkyDaySeconds()
    {
        if (_syncingRoomUi || VpSkyDaySeconds == null || ViewportRoom?.Ceu is not { } sky) return;
        string txt = (VpSkyDaySeconds.Text ?? "240").Trim().Replace(',', '.');
        if (!float.TryParse(txt, NumberStyles.Float, CultureInfo.InvariantCulture, out float sec) || !float.IsFinite(sec)) sec = 240f;
        sky.DuracaoDiaSegundos = Math.Clamp(sec, 0f, 7200f);
        SaveRoomGraphsCache();
    }

    private void OnRoomAllowJumpChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncingRoomUi || VpRoomAllowJump == null || ViewportRoom is not { } room) return;
        SetRoomJumpAllowed(VpRoomAllowJump.IsChecked != false);
    }

    internal void SetRoomJumpAllowed(bool permitir)
    {
        if (ViewportRoom is not { } room) return;
        room.PermitirPulo = permitir ? null : false;
        SyncRoomPhysicsParams(room);
        SaveRoomGraphsCache();
        UpdateStatus($"🦘 Sala {room.Id}: {(permitir ? "pulo permitido." : "pulo bloqueado (fisica.permitir_pulo = 0).")}");
    }

    private void OnRoomLedgeGuardChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncingRoomUi || VpRoomLedgeGuard == null || ViewportRoom is not { } room) return;
        SetRoomLedgeGuard(VpRoomLedgeGuard.IsChecked == true);
    }

    internal void SetRoomLedgeGuard(bool impedir)
    {
        if (ViewportRoom is not { } room) return;
        room.ImpedirQuedaBorda = impedir;
        SyncRoomPhysicsParams(room);
        SaveRoomGraphsCache();
        UpdateStatus($"🛡 Sala {room.Id}: {(impedir ? "trava de borda ligada (impede cair andando)." : "trava de borda desligada (cai livremente).")}");
    }

    private void OnRoomFallDamageKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { ApplyRoomFallDamage(); e.Handled = true; }
    }

    private void OnRoomFallDamageLostFocus(object? sender, RoutedEventArgs e) => ApplyRoomFallDamage();

    private void ApplyRoomFallDamage()
    {
        if (_syncingRoomUi || VpRoomFallDamageM == null || ViewportRoom is not { } room) return;
        string txt = (VpRoomFallDamageM.Text ?? "0").Trim().Replace(',', '.');
        if (!float.TryParse(txt, NumberStyles.Float, CultureInfo.InvariantCulture, out float m) || !float.IsFinite(m)) m = 0;
        room.AlturaDanoQueda = Math.Clamp(m, 0f, 10f);
        SyncRoomPhysicsParams(room);
        SaveRoomGraphsCache();
        UpdateStatus(room.AlturaDanoQueda > 0
            ? $"⬇ Sala {room.Id}: dano de queda a partir de {room.AlturaDanoQueda:0.##} m."
            : $"⬇ Sala {room.Id}: sem dano por queda.");
    }

    private void SyncRoomPhysicsParams(RoomGraphNode room)
    {
        try
        {
            string dir = ProjectContext.ProjectDir;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            var p = Ps1Engine.Core.Common.ParametrosDoJogo.Carregar(dir, ps2: false);
            string sid = room.Id.ToString(CultureInfo.InvariantCulture);
            if (!p.Salas.TryGetValue(sid, out var tbl)) p.Salas[sid] = tbl = new Dictionary<string, double>(StringComparer.Ordinal);
            if (room.PermitirPulo == false) tbl["fisica.permitir_pulo"] = 0; else tbl.Remove("fisica.permitir_pulo");
            if (room.ImpedirQuedaBorda) tbl["fisica.impedir_queda_borda"] = 1; else tbl.Remove("fisica.impedir_queda_borda");
            if (room.AlturaDanoQueda > 0f) tbl["fisica.altura_dano_queda"] = Math.Round(room.AlturaDanoQueda * 1024.0); else tbl.Remove("fisica.altura_dano_queda");
            p.Gravar(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            AppendLog("⚠ parametros.json: " + ex.Message);
        }
    }

    internal void RefreshCameraFixaPanel()
    {
        if (VpSecaoCameraFixa == null) return;
        SceneObject? cam = Scene.Active is { Kind: ObjectKind.Camera } c ? c : null;
        VpSecaoCameraFixa.IsVisible = cam != null;
        if (cam == null) return;
        _syncingRoomUi = true;
        try
        {
            Vector3 look = CameraFixaOps.AlvoDaCamera(cam);
            static void Put(TextBox? b, string v) { if (b != null && !b.IsFocused) b.Text = v; }
            Put(VpCamLookX, look.X.ToString("0.##", CultureInfo.InvariantCulture));
            Put(VpCamLookY, look.Y.ToString("0.##", CultureInfo.InvariantCulture));
            Put(VpCamLookZ, look.Z.ToString("0.##", CultureInfo.InvariantCulture));
            int h = Viewport3D?.Atmosphere is { } a ? Ps1AtmospherePresets.EffectiveH(a) : Ps1AtmospherePresets.DefaultH;
            float defFov = 2f * MathF.Atan(120f / h) * 180f / MathF.PI;
            Put(VpCamFov, (cam.CameraFov ?? defFov).ToString("0.#", CultureInfo.InvariantCulture));
            if (cam.Gatilho is { Length: 4 } g)
            {
                Put(VpCamTrigX0, g[0].ToString("0.##", CultureInfo.InvariantCulture));
                Put(VpCamTrigZ0, g[1].ToString("0.##", CultureInfo.InvariantCulture));
                Put(VpCamTrigX1, g[2].ToString("0.##", CultureInfo.InvariantCulture));
                Put(VpCamTrigZ1, g[3].ToString("0.##", CultureInfo.InvariantCulture));
            }
            else
            {
                Put(VpCamTrigX0, ""); Put(VpCamTrigZ0, ""); Put(VpCamTrigX1, ""); Put(VpCamTrigZ1, "");
            }
            if (VpCamBgPath != null)
                VpCamBgPath.Text = string.IsNullOrWhiteSpace(cam.FundoImagem) ? "(nenhum — usa cenário 3D)" : cam.FundoImagem;
            if (VpCamBgBpp != null) VpCamBgBpp.SelectedIndex = cam.FundoBpp == 0 ? 0 : 1;
            if (VpCamMasksList != null)
            {
                VpCamMasksList.ItemsSource = (cam.FundoMascaras ?? []).Select((m, idx) =>
                    string.Create(CultureInfo.InvariantCulture, $"{idx + 1}. ({m.X},{m.Y}) {m.W}×{m.H} · Z={m.ProfundidadeMetros:0.##}m")).ToList();
            }
            if (VpCamBgOpacity != null && Viewport3D != null)
            {
                int pct = (int)MathF.Round(Math.Clamp(Viewport3D.FundoCameraOpacidade, 0f, 1f) * 100f);
                VpCamBgOpacity.Value = pct;
                if (VpCamBgOpacityLabel != null) VpCamBgOpacityLabel.Text = $"{pct}%";
            }
        }
        finally
        {
            _syncingRoomUi = false;
        }
    }

    private void OnCameraMoveToViewClick(object? sender, RoutedEventArgs e) => MoveFixedCameraToCurrentView();

    internal bool MoveFixedCameraToCurrentView()
    {
        if (Viewport3D == null || Scene.Active is not { Kind: ObjectKind.Camera } cam) return false;
        Scene.Checkpoint("Mover câmera fixa para vista");
        OrbitCamera oc = Viewport3D.Camera;
        cam.Position = oc.Eye;
        cam.RotationDegrees = CameraFixaOps.RotacaoParaOlhar(oc.Eye, oc.Target);
        Scene.NotifyChanged();
        RefreshObjectProperties();
        UpdateStatus($"📍 Câmera fixa '{cam.Name}' movida para a vista atual.");
        return true;
    }

    private void OnCameraAimAtTargetClick(object? sender, RoutedEventArgs e)
    {
        if (Viewport3D == null || Scene.Active is not { Kind: ObjectKind.Camera } cam) return;
        AimFixedCameraAt(Viewport3D.Camera.Target);
    }

    internal bool AimFixedCameraAt(Vector3 alvo)
    {
        if (Scene.Active is not { Kind: ObjectKind.Camera } cam) return false;
        Scene.Checkpoint("Mirar câmera fixa");
        cam.RotationDegrees = CameraFixaOps.RotacaoParaOlhar(cam.Position, alvo);
        Scene.NotifyChanged();
        RefreshObjectProperties();
        UpdateStatus($"🎯 Câmera fixa '{cam.Name}' apontada para ({alvo.X:0.##}; {alvo.Y:0.##}; {alvo.Z:0.##}).");
        return true;
    }

    private void OnCameraApplyLookAtClick(object? sender, RoutedEventArgs e)
    {
        static float P(TextBox? b) => float.TryParse((b?.Text ?? "0").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) ? v : 0f;
        AimFixedCameraAt(new Vector3(P(VpCamLookX), P(VpCamLookY), P(VpCamLookZ)));
    }

    private void OnCameraApplyFovClick(object? sender, RoutedEventArgs e)
    {
        if (VpCamFov == null || Scene.Active is not { Kind: ObjectKind.Camera } cam) return;
        if (!float.TryParse((VpCamFov.Text ?? "50").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float fov)) return;
        Scene.Checkpoint("FOV da câmera");
        cam.CameraFov = Math.Clamp(fov, CameraFixaOps.MinFovGraus, CameraFixaOps.MaxFovGraus);
        Scene.NotifyChanged();
        RefreshCameraFixaPanel();
        UpdateStatus($"FOV de '{cam.Name}': {cam.CameraFov:0.#}°.");
    }

    private void OnCameraApplyTriggerClick(object? sender, RoutedEventArgs e)
    {
        if (Scene.Active is not { Kind: ObjectKind.Camera } cam) return;
        static float? F(TextBox? b) => float.TryParse((b?.Text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) ? v : null;
        if (F(VpCamTrigX0) is { } x0 && F(VpCamTrigZ0) is { } z0 && F(VpCamTrigX1) is { } x1 && F(VpCamTrigZ1) is { } z1)
        {
            Scene.Checkpoint("Gatilho livre da câmera");
            cam.Gatilho = [MathF.Min(x0, x1), MathF.Min(z0, z1), MathF.Max(x0, x1), MathF.Max(z0, z1)];
            Scene.NotifyChanged();
            RefreshRoomPanel();
            RefreshCameraFixaPanel();
            UpdateStatus($"Gatilho da câmera '{cam.Name}' atualizado: ({cam.Gatilho[0]:0.##}; {cam.Gatilho[1]:0.##}) → ({cam.Gatilho[2]:0.##}; {cam.Gatilho[3]:0.##}).");
        }
    }

    private void OnCameraBgBppChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpCamBgBpp == null || Scene.Active is not { Kind: ObjectKind.Camera } cam || VpCamBgBpp.SelectedIndex < 0) return;
        Scene.Checkpoint("BPP do fundo pré-renderizado");
        cam.FundoBpp = (byte)(VpCamBgBpp.SelectedIndex == 0 ? 0 : 1);
        Scene.NotifyChanged();
    }

    private void OnCameraBakeBackdropClick(object? sender, RoutedEventArgs e) => BakeFixedCameraBackdrop();

    /// <summary>Renderiza a cena 3D atual exatamente pela câmera fixa ativa (320×240) e grava como fundo pré-renderizado.</summary>
    internal string? BakeFixedCameraBackdrop()
    {
        if (Viewport3D == null || Scene.Active is not { Kind: ObjectKind.Camera } cam) return null;
        if (!ViewThroughGameCamera()) return null;
        byte[] rgba = Viewport3D.CapturarPreviaRgba(Ps1FundoPreBuilder.LarguraTela, Ps1FundoPreBuilder.AlturaTela);
        string slug = Prefabs.NomeDe(cam.Name).ToLowerInvariant();
        uint roomId = ViewportRoom?.Id ?? 0;
        string rel = $"{Ps1FundoPreBuilder.PastaImagens}/bg_r{roomId}_{slug}_{cam.Id.ToString("N")[..4]}.png";
        string full = Path.Combine(ProjectContext.ProjectDir, rel.Replace('/', Path.DirectorySeparatorChar));
        Ps1FundoPreBuilder.SalvarPng320x240(rgba, Ps1FundoPreBuilder.LarguraTela, Ps1FundoPreBuilder.AlturaTela, full);
        Scene.Checkpoint("Capturar fundo 320x240");
        cam.FundoImagem = rel;
        Scene.NotifyChanged();
        ViewThroughGameCamera();
        RefreshCameraFixaPanel();
        UpdateStatus($"📸 Fundo pré-renderizado 320×240 capturado em {rel}.");
        return rel;
    }

    private async void OnCameraImportBackdropClick(object? sender, RoutedEventArgs e)
    {
        if (Scene.Active is not { Kind: ObjectKind.Camera } cam) return;
        try
        {
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return;
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Imagem pré-renderizada 320×240 (PNG, JPG ou BMP)",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Imagens") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp"] }],
            });
            if (files.Count == 0 || files[0].TryGetLocalPath() is not { } src) return;
            string slug = Prefabs.NomeDe(cam.Name).ToLowerInvariant();
            string ext = Path.GetExtension(src);
            if (string.IsNullOrEmpty(ext)) ext = ".png";
            string rel = $"{Ps1FundoPreBuilder.PastaImagens}/bg_{slug}_{cam.Id.ToString("N")[..4]}{ext}";
            string dest = Path.Combine(ProjectContext.ProjectDir, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(src, dest, overwrite: true);
            Scene.Checkpoint("Vincular fundo pré-renderizado");
            cam.FundoImagem = rel;
            Scene.NotifyChanged();
            ViewThroughGameCamera();
            RefreshCameraFixaPanel();
            UpdateStatus($"🖼 Fundo '{rel}' vinculado à câmera '{cam.Name}'.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            UpdateStatus("Fundo 2D: " + ex.Message, "#F38BA8");
        }
    }

    private void OnCameraClearBackdropClick(object? sender, RoutedEventArgs e)
    {
        if (Scene.Active is not { Kind: ObjectKind.Camera } cam) return;
        Scene.Checkpoint("Limpar fundo pré-renderizado");
        cam.FundoImagem = null;
        if (Viewport3D != null) { Viewport3D.FundoCameraPixels = null; Viewport3D.MascarasCameraAtiva = null; Viewport3D.InvalidateVisual(); }
        Scene.NotifyChanged();
        RefreshCameraFixaPanel();
        UpdateStatus($"Fundo pré-renderizado removido de '{cam.Name}'.");
    }

    private void OnCameraAddMaskClick(object? sender, RoutedEventArgs e)
    {
        static int I(TextBox? b, int def) => int.TryParse((b?.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : def;
        static float F(TextBox? b, float def) => float.TryParse((b?.Text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) ? v : def;
        List<float[]>? poly = ParseMaskPolygon(VpMaskPoly?.Text);
        bool semi = VpMaskSemiTrans?.IsChecked == true;
        AddFixedCameraMask(I(VpMaskX, 80), I(VpMaskY, 60), Math.Max(4, I(VpMaskW, 48)), Math.Max(4, I(VpMaskH, 96)), Math.Clamp(F(VpMaskZ, 4f), 0.2f, 40f), semi, poly);
    }

    private static List<float[]>? ParseMaskPolygon(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var pts = new List<float[]>();
        foreach (string par in texto.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] xy = par.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (xy.Length != 2) continue;
            if (float.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                float.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
            {
                pts.Add([Math.Clamp(x, 0f, 319f), Math.Clamp(y, 0f, 239f)]);
            }
        }
        return pts.Count >= 3 ? pts : null;
    }

    private void OnCameraMaskPreviewChanged(object? sender, RoutedEventArgs e)
    {
        if (Viewport3D == null) return;
        Viewport3D.PreviewOclusaoBoneco = VpMaskPreviewOn?.IsChecked == true;
        if (float.TryParse((VpMaskPreviewZ?.Text ?? "5.0").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float z) && z > 0.2f)
            Viewport3D.PreviewOclusaoZ = Math.Clamp(z, 0.5f, 40f);
        Viewport3D.InvalidateVisual();
    }

    internal bool AddFixedCameraMask(int x, int y, int w, int h, float depthM, bool semiTrans = false, List<float[]>? poligono = null)
    {
        if (Scene.Active is not { Kind: ObjectKind.Camera } cam) return false;
        Scene.Checkpoint("Adicionar máscara de profundidade");
        var list = cam.FundoMascaras != null ? [.. cam.FundoMascaras] : new List<FundoMascaraDef>();
        if (list.Count >= 16)
        {
            UpdateStatus("Máximo de 16 máscaras por câmera no PS1.");
            return false;
        }
        list.Add(new FundoMascaraDef(Math.Clamp(x, 0, 319), Math.Clamp(y, 0, 239), Math.Clamp(w, 1, 320), Math.Clamp(h, 1, 240), depthM, SemiTransparente: semiTrans, Poligono: poligono));
        cam.FundoMascaras = list;
        if (Viewport3D != null) { Viewport3D.MascarasCameraAtiva = list; Viewport3D.InvalidateVisual(); }
        Scene.NotifyChanged();
        RefreshCameraFixaPanel();
        UpdateStatus($"Máscara adicionada em ({x},{y}) {w}×{h} a Z={depthM:0.##}m{(poligono != null ? $" [polígono {poligono.Count} pts]" : "")}{(semiTrans ? " [STP]" : "")}.");
        return true;
    }

    private void OnCameraRemoveMaskClick(object? sender, RoutedEventArgs e)
    {
        if (Scene.Active is not { Kind: ObjectKind.Camera } cam || cam.FundoMascaras is not { Count: > 0 } masks) return;
        int idx = VpCamMasksList?.SelectedIndex ?? -1;
        if (idx < 0 || idx >= masks.Count) idx = masks.Count - 1;
        Scene.Checkpoint("Remover máscara de profundidade");
        var next = new List<FundoMascaraDef>(masks);
        next.RemoveAt(idx);
        cam.FundoMascaras = next.Count > 0 ? next : null;
        if (Viewport3D != null) { Viewport3D.MascarasCameraAtiva = cam.FundoMascaras; Viewport3D.InvalidateVisual(); }
        Scene.NotifyChanged();
        RefreshCameraFixaPanel();
    }

    private void OnViewThroughGameCameraClick(object? sender, RoutedEventArgs e) => ViewThroughGameCamera();

    /// <summary>
    /// Item 6 (23/10): o gatilho da câmera escolhida, 3 x 3 m no chão em volta do ponto que o Viewport olha. Com o jogador
    /// dentro, o jogo passa a ver a sala por esta câmera. Com o gatilho já posto, o botão o tira.
    /// </summary>
    internal bool ToggleCameraTrigger(bool resize = false)
    {
        if (Scene.Active is not { Kind: ObjectKind.Camera } cam)
        {
            UpdateStatus("Escolha uma câmera do jogo na cena para pôr o gatilho dela.");
            return false;
        }
        if (cam.Gatilho is { Length: 4 } g && resize)
        {
            // G2: o mesmo centro, o próximo tamanho (2, 3, 4, 6, 8 m e de volta a 2)
            float cx = (g[0] + g[2]) / 2, cz = (g[1] + g[3]) / 2, lado = g[2] - g[0];
            float[] tamanhos = [2, 3, 4, 6, 8];
            float novo = tamanhos.FirstOrDefault(s => s > lado + 0.01f, tamanhos[0]);
            cam.Gatilho = [MathF.Round(cx - novo / 2, 2), MathF.Round(cz - novo / 2, 2), MathF.Round(cx + novo / 2, 2), MathF.Round(cz + novo / 2, 2)];
            UpdateStatus(string.Create(CultureInfo.InvariantCulture, $"Gatilho da câmera '{cam.Name}': {novo:0} x {novo:0} m (📐 troca o tamanho)."));
        }
        else if (cam.Gatilho != null)
        {
            cam.Gatilho = null;
            UpdateStatus($"Gatilho da câmera '{cam.Name}' tirado.");
        }
        else
        {
            Vector3 t = Viewport3D?.Camera.Target ?? Vector3.Zero;
            cam.Gatilho = [MathF.Round(t.X - 1.5f, 2), MathF.Round(t.Z - 1.5f, 2), MathF.Round(t.X + 1.5f, 2), MathF.Round(t.Z + 1.5f, 2)];
            UpdateStatus(string.Create(CultureInfo.InvariantCulture,
                $"Gatilho da câmera '{cam.Name}': x {cam.Gatilho[0]:0.##} a {cam.Gatilho[2]:0.##}, z {cam.Gatilho[1]:0.##} a {cam.Gatilho[3]:0.##} m. Com o jogador dentro, o jogo usa esta câmera."));
        }
        Scene.NotifyChanged();
        RefreshRoomPanel();
        return true;
    }

    private void OnCameraTriggerClick(object? sender, RoutedEventArgs e) => ToggleCameraTrigger();

    private void OnCameraTriggerSizeClick(object? sender, RoutedEventArgs e)
    {
        if (Scene.Active is { Kind: ObjectKind.Camera, Gatilho: { Length: 4 } }) ToggleCameraTrigger(resize: true);
        else UpdateStatus("Escolha uma câmera com gatilho (🎯) para trocar o tamanho dele.");
    }

    /// <summary>Os gatilhos das câmeras no chão do Viewport (o da câmera escolhida mais claro).</summary>
    private void AddCameraZoneOverlays()
    {
        if (Viewport3D == null) return;
        foreach (SceneObject c in Scene.Objects.Where(o => o.Kind == ObjectKind.Camera && o.Gatilho is { Length: 4 }))
        {
            float[] g = c.Gatilho!;
            Viewport3D.Overlays.Add(new ViewportOverlay(new Vector3(g[0], -0.05f, g[1]), new Vector3(g[2], 0f, g[3]),
                Hex(Scene.IsSelected(c.Id) ? "#CBA6F7" : "#9399B2"), $"Gatilho da câmera: {c.Name}"));
        }
    }

    // ------------------------------------------------------------------ tipo do objeto

    private static readonly string[] KindNames = ["Cenário (vai no TMD da sala)", "Entidade (objeto do jogo)", "Câmera do jogo (vista da sala)"];

    private void RefreshObjectKind()
    {
        if (VpObjKind == null) return;
        _syncingRoomUi = true;
        try
        {
            VpObjKind.ItemsSource ??= KindNames;
            VpObjKind.IsEnabled = Scene.Active != null;
            VpObjKind.SelectedIndex = Scene.Active is { } a ? (int)a.Kind : -1;
        }
        finally
        {
            _syncingRoomUi = false;
        }
        RefreshObjectCollision();
    }

    private void OnObjectKindChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpObjKind == null || Scene.Active is not { } a || VpObjKind.SelectedIndex < 0) return;
        Scene.SetKind(a.Id, (ObjectKind)VpObjKind.SelectedIndex);
        UpdateStatus($"'{a.Name}' agora é: {KindNames[VpObjKind.SelectedIndex]}");
    }

    /// <summary>Câmera do jogo no ponto de vista atual do Viewport (como "alinhar câmera à vista" do Blender).</summary>
    internal SceneObject AddGameCameraFromView()
    {
        OrbitCamera c = Viewport3D?.Camera ?? new OrbitCamera();
        Vector3 f = c.Basis().Forward;
        // LocalMatrix gira X e depois Y: +Z vira (cos x · sen y, −sen x, cos x · cos y)
        float yaw = MathF.Atan2(f.X, f.Z) * 180f / MathF.PI, pitch = MathF.Asin(Math.Clamp(f.Y, -1f, 1f)) * 180f / MathF.PI;
        SceneObject o = Scene.Add(Primitives.Create("Câmera"), "Câmera", c.Eye, ObjectKind.Camera);
        o.RotationDegrees = new Vector3(-pitch, yaw, 0);
        Scene.NotifyChanged();
        UpdateStatus("Câmera do jogo adicionada no ponto de vista atual (é por ela que a sala aparece no jogo).");
        return o;
    }

    // ------------------------------------------------------------------ Fade de painéis pré-render & Oclusores 3D (Vídeo 2 - Mercado OoT)

    private void OnCameraBgOpacityChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_syncingRoomUi) return;
        SetFixedCameraBackdropOpacity((float)e.NewValue / 100f);
    }

    internal void SetFixedCameraBackdropOpacity(float opacidade)
    {
        float op = Math.Clamp(opacidade, 0f, 1f);
        if (Viewport3D != null)
        {
            Viewport3D.FundoCameraOpacidade = op;
            Viewport3D.InvalidateVisual();
        }
        int pct = (int)MathF.Round(op * 100f);
        if (VpCamBgOpacityLabel != null) VpCamBgOpacityLabel.Text = $"{pct}%";
        if (VpCamBgOpacity != null && Math.Abs(VpCamBgOpacity.Value - pct) > 0.5)
        {
            _syncingRoomUi = true;
            try { VpCamBgOpacity.Value = pct; }
            finally { _syncingRoomUi = false; }
        }
        UpdateStatus($"Fade dos painéis pré-renderizados: {pct}% ({(op < 0.99f ? "oclusores 3D verdes visíveis por trás" : "fundo opaco")}).");
    }

    private void OnCameraProjectOccludersClick(object? sender, RoutedEventArgs e) => ProjectOccludersToFixedCamera();

    internal int ProjectOccludersToFixedCamera()
    {
        SceneObject? cam = Scene.Active is { Kind: ObjectKind.Camera } c
            ? c
            : Scene.Objects.FirstOrDefault(o => o.Kind == ObjectKind.Camera && !o.Hidden);
        if (cam == null)
        {
            UpdateStatus("Selecione ou adicione uma câmera fixa antes de projetar os oclusores 3D.");
            return 0;
        }
        int h = Viewport3D?.Atmosphere is { } atmo ? Ps1AtmospherePresets.EffectiveH(atmo) : Ps1AtmospherePresets.DefaultH;
        float defFov = 2f * MathF.Atan(120f / h) * 180f / MathF.PI;
        List<FundoMascaraDef> projMasks = Ps1FundoPreBuilder.ProjetarOclusores3DEmMascaras(Scene, cam, defFov);
        Scene.Checkpoint("Auto-gerar máscaras dos oclusores 3D");
        cam.FundoMascaras = projMasks;
        if (Viewport3D != null)
        {
            Viewport3D.MascarasCameraAtiva = projMasks;
            Viewport3D.InvalidateVisual();
        }
        Scene.NotifyChanged();
        RefreshCameraFixaPanel();
        UpdateStatus($"🟢 {projMasks.Count} máscara(s) projetada(s) a partir dos oclusores 3D da câmera '{cam.Name}'.");
        return projMasks.Count;
    }

    // ------------------------------------------------------------------ Tentáculos Procedurais Editáveis (Vídeo 1 - Morpha OoT)

    private DispatcherTimer? _tentTimer;
    private float _tentTimeSeg;

    internal SceneObject AddTentaculo(TentaculoConfig cfg, string? customName = null)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        TentaculoConfig clone = cfg.Clone();
        Vector3 at = Viewport3D?.Camera.Target ?? Vector3.Zero;
        at.Y = Math.Min(0f, at.Y);
        SceneMesh mesh = TentaculoProcedural.ConstruirMalha(clone, _tentTimeSeg, customName ?? clone.PresetNome);
        SceneObject o = Scene.Add(mesh, customName ?? clone.PresetNome, at, ObjectKind.Entity);
        o.Tentaculo = clone;
        o.Mistura = (byte)(clone.Semitransparente ? 1 : 0);
        Scene.SelectOnly(o.Id);
        Scene.NotifyChanged();
        RefreshTentaculoPanel();
        UpdateTentaculoGuia(o);
        UpdateStatus($"🐙 Tentáculo '{o.Name}' criado ({clone.Segmentos} segmentos, modo {clone.Modo}).");
        return o;
    }

    internal SceneObject AddFisicaObjeto(FisicaObjetoConfig cfg, string? customName = null)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        FisicaObjetoConfig clone = cfg.Clone();
        Vector3 at = Viewport3D?.Camera.Target ?? Vector3.Zero;
        at.Y = Math.Max(0f, at.Y);
        SceneMesh mesh = clone.Tipo switch
        {
            FisicaObjTipo.Plataforma => Primitives.Create("Cubo"),
            FisicaObjTipo.Escada => Props.Create("Rampa"),
            _ => Primitives.Create("Cubo"),
        };
        SceneObject o = Scene.Add(mesh, customName ?? clone.PresetNome, at, ObjectKind.Entity);
        o.FisicaObj = clone;
        o.Collision = Ps1Engine.Core.World.CollisionMode.Atravessavel;
        if (clone.Tipo == FisicaObjTipo.Plataforma)
            o.Scale = new Vector3(2.0f, 0.35f, 2.0f);
        else if (clone.Tipo == FisicaObjTipo.Escada)
            o.Scale = new Vector3(0.8f, 3.0f, 0.4f);
        else if (clone.Tipo == FisicaObjTipo.Agua)
        {
            o.Scale = new Vector3(6.0f, 1.6f, 6.0f);
            o.Mistura = 1;
        }
        Scene.SelectOnly(o.Id);
        Scene.NotifyChanged();
        RefreshFisicaPanel();
        UpdateStatus($"⚙️ Física Interativa '{o.Name}' ({clone.Tipo}) adicionada à sala. Mova/escale com G/S e exporte em Mundo.");
        return o;
    }

    internal void RefreshFisicaPanel()
    {
        if (VpSecaoFisica == null) return;
        SceneObject? obj = Scene.Active is { FisicaObj: not null } f ? f : null;
        VpSecaoFisica.IsVisible = obj != null;
        if (obj?.FisicaObj is not { } fc) return;
        _syncingRoomUi = true;
        try
        {
            if (VpFisTipo != null) VpFisTipo.SelectedIndex = Math.Clamp((int)fc.Tipo, 0, 3);
            if (VpFisSinal != null && !VpFisSinal.IsFocused) VpFisSinal.Text = fc.SinalPlaca.ToString(CultureInfo.InvariantCulture);
            if (VpFisPlacaX != null && !VpFisPlacaX.IsFocused) VpFisPlacaX.Text = (fc.PlacaOffsetXZ.Length >= 1 ? fc.PlacaOffsetXZ[0] : 2f).ToString("0.##", CultureInfo.InvariantCulture);
            if (VpFisPlacaZ != null && !VpFisPlacaZ.IsFocused) VpFisPlacaZ.Text = (fc.PlacaOffsetXZ.Length >= 2 ? fc.PlacaOffsetXZ[1] : 0f).ToString("0.##", CultureInfo.InvariantCulture);
            if (VpFisDestX != null && !VpFisDestX.IsFocused) VpFisDestX.Text = (fc.DeltaDestino.Length >= 1 ? fc.DeltaDestino[0] : 0f).ToString("0.##", CultureInfo.InvariantCulture);
            if (VpFisDestY != null && !VpFisDestY.IsFocused) VpFisDestY.Text = (fc.DeltaDestino.Length >= 2 ? fc.DeltaDestino[1] : 2.5f).ToString("0.##", CultureInfo.InvariantCulture);
            if (VpFisDestZ != null && !VpFisDestZ.IsFocused) VpFisDestZ.Text = (fc.DeltaDestino.Length >= 3 ? fc.DeltaDestino[2] : 0f).ToString("0.##", CultureInfo.InvariantCulture);
            if (VpFisVel != null && !VpFisVel.IsFocused) VpFisVel.Text = fc.Velocidade.ToString(CultureInfo.InvariantCulture);
            if (VpFisMeiaLarg != null && !VpFisMeiaLarg.IsFocused) VpFisMeiaLarg.Text = fc.MeiaLargura.ToString("0.##", CultureInfo.InvariantCulture);
            if (VpFisMeiaAlt != null && !VpFisMeiaAlt.IsFocused) VpFisMeiaAlt.Text = fc.MeiaAltura.ToString("0.##", CultureInfo.InvariantCulture);
            if (VpFisAltVert != null && !VpFisAltVert.IsFocused) VpFisAltVert.Text = fc.AlturaVertical.ToString("0.##", CultureInfo.InvariantCulture);
        }
        finally
        {
            _syncingRoomUi = false;
        }
    }

    private void OnFisicaTipoChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpFisTipo == null || Scene.Active is not { FisicaObj: { } fc } || VpFisTipo.SelectedIndex < 0) return;
        fc.Tipo = (FisicaObjTipo)VpFisTipo.SelectedIndex;
        Scene.NotifyChanged();
        UpdateStatus($"⚙️ Tipo físico atualizado para {fc.Tipo}.");
    }

    private void OnFisicaFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { ApplyFisicaFields(); e.Handled = true; }
    }

    private void OnFisicaFieldLostFocus(object? sender, RoutedEventArgs e) => ApplyFisicaFields();

    internal void ApplyFisicaFields()
    {
        if (_syncingRoomUi || Scene.Active is not { FisicaObj: { } fc }) return;
        static float F(TextBox? b, float def) => float.TryParse((b?.Text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) ? v : def;
        if (int.TryParse((VpFisSinal?.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int sinal))
            fc.SinalPlaca = (byte)Math.Clamp(sinal, 0, 255);
        fc.PlacaOffsetXZ =
        [
            Math.Clamp(F(VpFisPlacaX, fc.PlacaOffsetXZ.Length >= 1 ? fc.PlacaOffsetXZ[0] : 2f), -30f, 30f),
            Math.Clamp(F(VpFisPlacaZ, fc.PlacaOffsetXZ.Length >= 2 ? fc.PlacaOffsetXZ[1] : 0f), -30f, 30f),
        ];
        fc.DeltaDestino =
        [
            Math.Clamp(F(VpFisDestX, fc.DeltaDestino.Length >= 1 ? fc.DeltaDestino[0] : 0f), -30f, 30f),
            Math.Clamp(F(VpFisDestY, fc.DeltaDestino.Length >= 2 ? fc.DeltaDestino[1] : 2.5f), -30f, 30f),
            Math.Clamp(F(VpFisDestZ, fc.DeltaDestino.Length >= 3 ? fc.DeltaDestino[2] : 0f), -30f, 30f),
        ];
        if (int.TryParse((VpFisVel?.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int vel))
            fc.Velocidade = Math.Clamp(vel, 64, 8192);
        fc.MeiaLargura = Math.Clamp(F(VpFisMeiaLarg, fc.MeiaLargura), 0.1f, 30f);
        fc.MeiaAltura = Math.Clamp(F(VpFisMeiaAlt, fc.MeiaAltura), 0.1f, 30f);
        fc.AlturaVertical = Math.Clamp(F(VpFisAltVert, fc.AlturaVertical), 0.2f, 30f);
        Scene.NotifyChanged();
    }

    private void UpdateTentaculoGuia(SceneObject? o)
    {
        if (Viewport3D == null) return;
        if (o?.Tentaculo is { } tc)
        {
            TentaculoCadeia chain = TentaculoProcedural.AvaliarCadeia(tc, _tentTimeSeg);
            Viewport3D.TentaculoGuiaAtivo = (o.Position, Scene.WorldMatrix(o), chain);
        }
        else
        {
            Viewport3D.TentaculoGuiaAtivo = null;
        }
        Viewport3D.InvalidateVisual();
    }

    internal void RefreshTentaculoPanel()
    {
        if (VpSecaoTentaculo == null) return;
        SceneObject? obj = Scene.Active is { Tentaculo: not null } t ? t : null;
        VpSecaoTentaculo.IsVisible = obj != null;
        UpdateTentaculoGuia(obj);
        if (obj?.Tentaculo is not { } tc) return;
        _syncingRoomUi = true;
        try
        {
            if (VpTentPreset != null)
            {
                VpTentPreset.SelectedIndex = tc.PresetNome switch
                {
                    var n when n.Contains("Água", StringComparison.OrdinalIgnoreCase) => 0,
                    var n when n.Contains("Monstro", StringComparison.OrdinalIgnoreCase) => 1,
                    var n when n.Contains("Cobra", StringComparison.OrdinalIgnoreCase) => 2,
                    var n when n.Contains("Cipó", StringComparison.OrdinalIgnoreCase) => 3,
                    _ => 4,
                };
            }
            if (VpTentModo != null) VpTentModo.SelectedIndex = Math.Clamp((int)tc.Modo, 0, 4);
            if (VpTentSegmentos != null && !VpTentSegmentos.IsFocused) VpTentSegmentos.Text = tc.Segmentos.ToString(CultureInfo.InvariantCulture);
            if (VpTentComprimento != null && !VpTentComprimento.IsFocused) VpTentComprimento.Text = tc.Comprimento.ToString("0.##", CultureInfo.InvariantCulture);
            if (VpTentRaioBase != null && !VpTentRaioBase.IsFocused) VpTentRaioBase.Text = tc.RaioBase.ToString("0.##", CultureInfo.InvariantCulture);
            if (VpTentRaioPonta != null && !VpTentRaioPonta.IsFocused) VpTentRaioPonta.Text = tc.RaioPonta.ToString("0.##", CultureInfo.InvariantCulture);
            if (VpTentAmplitude != null && !VpTentAmplitude.IsFocused) VpTentAmplitude.Text = tc.Amplitude.ToString("0.##", CultureInfo.InvariantCulture);
            if (VpTentBlendPose != null) VpTentBlendPose.Value = Math.Clamp(tc.BlendPose * 100f, 0f, 100f);
        }
        finally
        {
            _syncingRoomUi = false;
        }
    }

    private void RebuildActiveTentaculoMesh()
    {
        if (Scene.Active is not { Tentaculo: { } tc } obj) return;
        SceneMesh rebuilt = TentaculoProcedural.ConstruirMalha(tc, _tentTimeSeg, obj.Name);
        obj.Mesh.Positions.Clear();
        obj.Mesh.Positions.AddRange(rebuilt.Positions);
        obj.Mesh.Triangles.Clear();
        obj.Mesh.Triangles.AddRange(rebuilt.Triangles);
        obj.Mistura = (byte)(tc.Semitransparente ? 1 : 0);
        UpdateTentaculoGuia(obj);
        Scene.NotifyChanged();
    }

    private void OnTentPresetChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpTentPreset == null || Scene.Active is not { Tentaculo: not null } obj || VpTentPreset.SelectedIndex < 0) return;
        ApplyTentaculoPreset(VpTentPreset.SelectedIndex);
    }

    internal void ApplyTentaculoPreset(int idx)
    {
        if (Scene.Active is not { Tentaculo: not null } obj) return;
        Scene.Checkpoint("Trocar preset do tentáculo");
        obj.Tentaculo = idx switch
        {
            0 => TentaculoConfig.PresetAguaMorpha(),
            1 => TentaculoConfig.PresetMonstroTentaculo(),
            2 => TentaculoConfig.PresetCobraCauda(),
            3 => TentaculoConfig.PresetCipoPlanta(),
            _ => TentaculoConfig.PresetChicoteCorrente(),
        };
        RebuildActiveTentaculoMesh();
        RefreshTentaculoPanel();
    }

    private void OnTentModoChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpTentModo == null || Scene.Active is not { Tentaculo: { } tc } || VpTentModo.SelectedIndex < 0) return;
        tc.Modo = (TentaculoModo)VpTentModo.SelectedIndex;
        RebuildActiveTentaculoMesh();
    }

    private void OnTentBlendChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_syncingRoomUi || Scene.Active is not { Tentaculo: { } tc }) return;
        tc.BlendPose = Math.Clamp((float)e.NewValue / 100f, 0f, 1f);
        RebuildActiveTentaculoMesh();
    }

    private void OnTentFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { ApplyTentaculoFields(); e.Handled = true; }
    }

    private void OnTentFieldLostFocus(object? sender, RoutedEventArgs e) => ApplyTentaculoFields();

    internal void ApplyTentaculoFields()
    {
        if (_syncingRoomUi || Scene.Active is not { Tentaculo: { } tc }) return;
        static float F(TextBox? b, float def) => float.TryParse((b?.Text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) ? v : def;
        if (int.TryParse((VpTentSegmentos?.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int segs))
            tc.Segmentos = Math.Clamp(segs, 4, 24);
        tc.Comprimento = Math.Clamp(F(VpTentComprimento, tc.Comprimento), 0.5f, 16f);
        tc.RaioBase = Math.Clamp(F(VpTentRaioBase, tc.RaioBase), 0.02f, 1.5f);
        tc.RaioPonta = Math.Clamp(F(VpTentRaioPonta, tc.RaioPonta), 0.01f, 1.0f);
        tc.Amplitude = Math.Clamp(F(VpTentAmplitude, tc.Amplitude), 0f, 3f);
        RebuildActiveTentaculoMesh();
    }

    private void OnTentAnimateClick(object? sender, RoutedEventArgs e) => ToggleTentaculoAnimation();

    internal bool ToggleTentaculoAnimation()
    {
        if (_tentTimer is { IsEnabled: true })
        {
            _tentTimer.Stop();
            if (BtnVpTentAnimar != null) BtnVpTentAnimar.Content = "▶ Animar ao vivo";
            return false;
        }
        _tentTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _tentTimer.Tick -= OnTentTimerTick;
        _tentTimer.Tick += OnTentTimerTick;
        _tentTimer.Start();
        if (BtnVpTentAnimar != null) BtnVpTentAnimar.Content = "⏸ Pausar";
        return true;
    }

    private void OnTentTimerTick(object? sender, EventArgs e)
    {
        if (Scene.Active is not { Tentaculo: not null })
        {
            _tentTimer?.Stop();
            if (BtnVpTentAnimar != null) BtnVpTentAnimar.Content = "▶ Animar ao vivo";
            return;
        }
        _tentTimeSeg += 0.033f;
        RebuildActiveTentaculoMesh();
    }

    private void OnTentFreezeClick(object? sender, RoutedEventArgs e) => FreezeTentaculoMesh();

    internal bool FreezeTentaculoMesh()
    {
        if (Scene.Active is not { Tentaculo: not null } obj) return false;
        _tentTimer?.Stop();
        if (BtnVpTentAnimar != null) BtnVpTentAnimar.Content = "▶ Animar ao vivo";
        Scene.Checkpoint("Congelar tentáculo como malha editável");
        RebuildActiveTentaculoMesh();
        obj.Tentaculo = null;
        RefreshTentaculoPanel();
        UpdateStatus($"🧊 Malha '{obj.Name}' congelada para edição livre de vértices/escultura!");
        return true;
    }

    // ------------------------------------------------------------------ Poeira Flipbook 8×(32×32) (Vídeo 3 - Epona OoT)

    private PoeiraFxConfig _poeiraFx = PoeiraFxConfig.PresetEponaPoeira();
    private DispatcherTimer? _poeiraTimer;
    private int _poeiraPreviewFrame = 1;

    internal void RefreshPoeiraPanel()
    {
        _syncingRoomUi = true;
        try
        {
            if (VpPoeiraQuadroIni != null && !VpPoeiraQuadroIni.IsFocused)
                VpPoeiraQuadroIni.Text = _poeiraFx.QuadroInicial.ToString(CultureInfo.InvariantCulture);
            if (VpPoeiraEscala != null && !VpPoeiraEscala.IsFocused)
                VpPoeiraEscala.Text = _poeiraFx.EscalaFinal.ToString("0.##", CultureInfo.InvariantCulture);
            if (VpPoeiraDebugMagenta != null)
                VpPoeiraDebugMagenta.IsChecked = _poeiraFx.ModoDebugMagenta;
        }
        finally
        {
            _syncingRoomUi = false;
        }
        UpdatePoeiraStripImage();
    }

    private void UpdatePoeiraStripImage()
    {
        if (VpPoeiraStripImage == null) return;
        byte r = _poeiraFx.ModoDebugMagenta ? (byte)255 : _poeiraFx.Cor[0];
        byte g = _poeiraFx.ModoDebugMagenta ? (byte)40 : _poeiraFx.Cor[1];
        byte b = _poeiraFx.ModoDebugMagenta ? (byte)235 : _poeiraFx.Cor[2];
        byte[] bgra = Ps1PoeiraFlipbook.GerarTiraPreviewBgra(_poeiraPreviewFrame, _poeiraFx.QuadroInicial, r, g, b, out int w, out int h, escala: 2);
        var bmp = new WriteableBitmap(new PixelSize(w, h), new Avalonia.Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (ILockedFramebuffer fb = bmp.Lock())
        {
            for (int y = 0; y < h; y++) Marshal.Copy(bgra, y * w * 4, fb.Address + y * fb.RowBytes, w * 4);
        }
        VpPoeiraStripImage.Source = bmp;
    }

    private void OnPoeiraPresetChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpPoeiraPreset == null || VpPoeiraPreset.SelectedIndex < 0) return;
        ApplyPoeiraPreset(VpPoeiraPreset.SelectedIndex);
    }

    internal void ApplyPoeiraPreset(int idx)
    {
        _poeiraFx = idx switch
        {
            0 => PoeiraFxConfig.PresetEponaPoeira(),
            1 => PoeiraFxConfig.PresetImpactoDenso(),
            2 => PoeiraFxConfig.PresetFumaca(),
            _ => PoeiraFxConfig.PresetDebugMagenta(),
        };
        _poeiraPreviewFrame = _poeiraFx.QuadroInicial;
        if (VpPoeiraPreset != null && VpPoeiraPreset.SelectedIndex != idx)
        {
            _syncingRoomUi = true;
            try { VpPoeiraPreset.SelectedIndex = idx; }
            finally { _syncingRoomUi = false; }
        }
        RefreshPoeiraPanel();
    }

    private void OnPoeiraOptionChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncingRoomUi) return;
        _poeiraFx.ModoDebugMagenta = VpPoeiraDebugMagenta?.IsChecked == true;
        UpdatePoeiraStripImage();
    }

    private void OnPoeiraFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { ApplyPoeiraFields(); e.Handled = true; }
    }

    private void OnPoeiraFieldLostFocus(object? sender, RoutedEventArgs e) => ApplyPoeiraFields();

    private void ApplyPoeiraFields()
    {
        if (_syncingRoomUi) return;
        if (int.TryParse((VpPoeiraQuadroIni?.Text ?? "1").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int q0))
            _poeiraFx.QuadroInicial = Math.Clamp(q0, 0, 7);
        if (float.TryParse((VpPoeiraEscala?.Text ?? "1.5").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float esc) && float.IsFinite(esc))
            _poeiraFx.EscalaFinal = Math.Clamp(esc, 0.3f, 4.0f);
        _poeiraPreviewFrame = Math.Clamp(_poeiraPreviewFrame, _poeiraFx.QuadroInicial, _poeiraFx.QuadroFinal);
        UpdatePoeiraStripImage();
    }

    private void OnPoeiraEmitClick(object? sender, RoutedEventArgs e) => EmitPoeiraPreview();

    internal int EmitPoeiraPreview(Vector3? origem = null)
    {
        if (Viewport3D == null) return 0;
        Vector3 at = origem ?? Viewport3D.Camera.Target;
        byte r = _poeiraFx.ModoDebugMagenta ? (byte)255 : _poeiraFx.Cor[0];
        byte g = _poeiraFx.ModoDebugMagenta ? (byte)42 : _poeiraFx.Cor[1];
        byte b = _poeiraFx.ModoDebugMagenta ? (byte)236 : _poeiraFx.Cor[2];

        // Emite uma trilha em arco de poeira em múltiplos estágios (como casco de cavalo/corrida no terreno)
        for (int k = 0; k < 5; k++)
        {
            float age = k * 0.14f;
            float ox = (k - 2) * 0.52f;
            float oz = MathF.Sin(k * 1.1f) * 0.25f;
            Viewport3D.PoeiraParticulas.Add(new Viewport3DControl.ViewportPoeiraParticula(
                at + new Vector3(ox, -0.25f - k * 0.06f, oz),
                new Vector3(0.15f, -0.22f, 0f),
                age, 0.85f,
                _poeiraFx.EscalaInicial, _poeiraFx.EscalaFinal,
                _poeiraFx.QuadroInicial, _poeiraFx.QuadroFinal,
                r, g, b));
        }

        _poeiraPreviewFrame = Math.Clamp(_poeiraFx.QuadroInicial + 1, _poeiraFx.QuadroInicial, _poeiraFx.QuadroFinal);
        UpdatePoeiraStripImage();
        Viewport3D.InvalidateVisual();

        _poeiraTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _poeiraTimer.Tick -= OnPoeiraTimerTick;
        _poeiraTimer.Tick += OnPoeiraTimerTick;
        _poeiraTimer.Start();
        UpdateStatus($"💨 Poeira 8×(32×32) emitida (início quadro {_poeiraFx.QuadroInicial}..{_poeiraFx.QuadroFinal}, {(_poeiraFx.ModoDebugMagenta ? "debug magenta" : _poeiraFx.PresetNome)}).");
        return Viewport3D.PoeiraParticulas.Count;
    }

    private void OnPoeiraTimerTick(object? sender, EventArgs e)
    {
        if (Viewport3D == null || Viewport3D.PoeiraParticulas.Count == 0)
        {
            _poeiraTimer?.Stop();
            return;
        }
        float dt = 0.05f;
        for (int i = Viewport3D.PoeiraParticulas.Count - 1; i >= 0; i--)
        {
            var p = Viewport3D.PoeiraParticulas[i];
            float na = p.Idade + dt;
            if (na >= p.Duracao) Viewport3D.PoeiraParticulas.RemoveAt(i);
            else Viewport3D.PoeiraParticulas[i] = p with { Idade = na, Pos = p.Pos + p.Vel * dt };
        }
        _poeiraPreviewFrame = _poeiraFx.QuadroInicial + ((_poeiraPreviewFrame - _poeiraFx.QuadroInicial + 1) % Math.Max(1, _poeiraFx.QuadroFinal - _poeiraFx.QuadroInicial + 1));
        UpdatePoeiraStripImage();
        Viewport3D.InvalidateVisual();
    }

    private void OnPoeiraExportClick(object? sender, RoutedEventArgs e)
    {
        string outPath = ExportPoeiraAtlas();
        UpdateStatus($"💾 Atlas flipbook 256×32 (8×32×32) exportado para '{outPath}'.");
    }

    internal string ExportPoeiraAtlas()
    {
        string rel = "assets/textures/poeira_8x32.png";
        string full = Path.Combine(ProjectContext.ProjectDir, rel.Replace('/', Path.DirectorySeparatorChar));
        byte r = _poeiraFx.ModoDebugMagenta ? (byte)255 : _poeiraFx.Cor[0];
        byte g = _poeiraFx.ModoDebugMagenta ? (byte)42 : _poeiraFx.Cor[1];
        byte b = _poeiraFx.ModoDebugMagenta ? (byte)236 : _poeiraFx.Cor[2];
        Ps1PoeiraFlipbook.SalvarAtlasPng(full, r, g, b);
        return rel;
    }
}
