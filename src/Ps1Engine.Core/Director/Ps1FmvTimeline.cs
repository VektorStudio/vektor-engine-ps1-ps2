using System;
using System.Collections.Generic;
using System.Linq;

namespace Ps1Engine.Core.Director;

/// <summary>
/// Tipos de faixas canônicas da timeline multitrack.
/// </summary>
public enum Ps1FmvTrackType
{
    VideoMdec = 0,
    TitlesSubtitles = 1,
    Transitions3D = 2,
    AudioXaForm2 = 3
}

/// <summary>
/// Tipos de ativos multimídia suportados na esteira FMV.
/// </summary>
public enum Ps1FmvMediaType
{
    VideoMdec = 0,
    ImageStill = 1,
    AudioXa = 2,
    Subtitle = 3,
    TransitionMarker = 4
}

/// <summary>
/// Modos de transição ótica entre vídeo e cena 3D.
/// </summary>
public enum Ps1FmvTransitionType
{
    Cut = 0,
    Crossfade = 1,
    DipToBlack = 2,
    DipToWhite = 3
}

/// <summary>
/// Parâmetros de sincronização ótica FMV <-> 3D Gameplay.
/// </summary>
public sealed class Ps1FmvTransitionSync
{
    public Ps1FmvTransitionType Type { get; set; } = Ps1FmvTransitionType.Crossfade;
    public ushort DurationFrames { get; set; } = 30;
    public ushort TargetCameraId { get; set; } = 1;
    public ushort TargetLightId { get; set; } = 1;
    public bool SyncGameplaySpawn { get; set; } = true;
}

/// <summary>
/// Representação de um clipe na linha do tempo.
/// </summary>
public sealed class Ps1FmvTimelineClip
{
    public uint Id { get; set; }
    public string Name { get; set; } = "Clip";
    public string FilePath { get; set; } = string.Empty;
    public Ps1FmvTrackType Track { get; set; } = Ps1FmvTrackType.VideoMdec;
    public Ps1FmvMediaType MediaType { get; set; } = Ps1FmvMediaType.VideoMdec;
    public float StartTimeSec { get; set; }
    public float DurationSec { get; set; } = 5.0f;
    public float FadeInSec { get; set; } = 0.5f;
    public float FadeOutSec { get; set; } = 0.5f;
    public string ColorHex { get; set; } = "#3B82F6";
    public bool IsSelected { get; set; }
    public Ps1FmvTransitionSync TransitionSync { get; set; } = new();
}

/// <summary>
/// Serviço de gerenciamento e orquestração da linha do tempo multitrack.
/// </summary>
public static class Ps1FmvTimelineService
{
    public static List<Ps1FmvTimelineClip> CreateDefaultClips()
    {
        return new List<Ps1FmvTimelineClip>
        {
            new()
            {
                Id = 1,
                Name = "INTRO_SQ_CINEMA.STR",
                FilePath = "assets/fmv/intro.str",
                Track = Ps1FmvTrackType.VideoMdec,
                MediaType = Ps1FmvMediaType.VideoMdec,
                StartTimeSec = 0.0f,
                DurationSec = 22.0f,
                ColorHex = "#3B82F6"
            },
            new()
            {
                Id = 2,
                Name = "TITULO_LOGO",
                FilePath = "text/intro_title",
                Track = Ps1FmvTrackType.TitlesSubtitles,
                MediaType = Ps1FmvMediaType.Subtitle,
                StartTimeSec = 2.0f,
                DurationSec = 6.0f,
                ColorHex = "#10B981"
            },
            new()
            {
                Id = 3,
                Name = "TRANSICAO_MANSAO_3D",
                FilePath = "scene/hall_3d",
                Track = Ps1FmvTrackType.Transitions3D,
                MediaType = Ps1FmvMediaType.TransitionMarker,
                StartTimeSec = 20.0f,
                DurationSec = 2.0f,
                ColorHex = "#F59E0B"
            },
            new()
            {
                Id = 4,
                Name = "TRILHA_ORQUESTRA.XA",
                FilePath = "assets/audio/intro_bgm.xa",
                Track = Ps1FmvTrackType.AudioXaForm2,
                MediaType = Ps1FmvMediaType.AudioXa,
                StartTimeSec = 0.0f,
                DurationSec = 22.0f,
                ColorHex = "#A855F7"
            }
        };
    }

    public static float CalculateTotalDuration(IEnumerable<Ps1FmvTimelineClip> clips)
    {
        if (clips == null) return 30.0f;
        float maxEnd = 30.0f;
        foreach (var c in clips)
        {
            float end = c.StartTimeSec + c.DurationSec;
            if (end > maxEnd) maxEnd = end;
        }
        return maxEnd + 5.0f;
    }

    public static bool SplitClip(List<Ps1FmvTimelineClip> clips, uint clipId, float splitTimeSec, out uint newClipId)
    {
        newClipId = 0;
        if (clips == null) return false;
        var clip = clips.FirstOrDefault(c => c.Id == clipId);
        if (clip == null) return false;

        float rel = splitTimeSec - clip.StartTimeSec;
        if (rel <= 0.2f || rel >= clip.DurationSec - 0.2f) return false;

        float oldDur = clip.DurationSec;
        clip.DurationSec = rel;

        uint maxId = clips.Count > 0 ? clips.Max(c => c.Id) : 0;
        newClipId = maxId + 1;

        var part2 = new Ps1FmvTimelineClip
        {
            Id = newClipId,
            Name = $"{clip.Name}_Pt2",
            FilePath = clip.FilePath,
            Track = clip.Track,
            MediaType = clip.MediaType,
            StartTimeSec = splitTimeSec,
            DurationSec = oldDur - rel,
            ColorHex = clip.ColorHex
        };
        clips.Add(part2);
        return true;
    }
}
