using System;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio;

/// <summary>
/// MainWindow — perfil de jogo do personagem (DT-75): papel (jogador, inimigo, enfeite), movimento (chão ou voo),
/// vida, dano, velocidades, alcance de visão e de ataque, intervalo, quadro do golpe, altura de voo e o tamanho do
/// corpo para o tiro. Vai para o characters_data.c e decide como o jogo usa o personagem.
/// </summary>
public partial class MainWindow
{
    private static readonly string[] RoleNames = ["Enfeite (não age)", "Jogador", "Inimigo"];
    private static readonly string[] MovementNames = ["Anda pelo chão", "Voa"];

    private bool _syncingProfileUi;

    private TextBox?[] ProfileBoxes => [VpProfHealth, VpProfDamage, VpProfWalk, VpProfRun, VpProfSight, VpProfRange, VpProfCooldown, VpProfHitFrame, VpProfFly, VpProfRadius, VpProfBody, VpProfPoison,
                                        VpProfSpawnMax, VpProfSpawnTotal, VpProfSpawnDist, VpProfSpawnWait];

    private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private void RefreshProfilePanel()
    {
        SceneObject? root = ActiveCharacter;
        if (VpCharPanel != null) VpCharPanel.IsVisible = root != null;
        if (root == null) return;
        CharacterProfile p = root.Profile ?? new CharacterProfile();
        _syncingProfileUi = true;
        try
        {
            if (VpProfRole != null)
            {
                VpProfRole.ItemsSource ??= RoleNames;
                VpProfRole.SelectedIndex = (int)p.Role;
            }
            if (VpProfMove != null)
            {
                VpProfMove.ItemsSource ??= MovementNames;
                VpProfMove.SelectedIndex = (int)p.Movement;
            }
            string[] values =
            [
                p.Health.ToString(CultureInfo.InvariantCulture), p.AttackDamage.ToString(CultureInfo.InvariantCulture), F(p.WalkSpeed), F(p.RunSpeed),
                F(p.SightRange), F(p.AttackRange), F(p.AttackCooldown), p.AttackHitFrame.ToString(CultureInfo.InvariantCulture), F(p.FlyHeight),
                F(p.HitRadius), F(p.BodyHeight), F(p.PoisonSeconds),
                p.SpawnMax.ToString(CultureInfo.InvariantCulture), p.SpawnTotal.ToString(CultureInfo.InvariantCulture), F(p.SpawnDistance), F(p.SpawnCooldown),
            ];
            if (VpProfSpawnNear != null) VpProfSpawnNear.IsChecked = p.SpawnNear;
            if (VpProfSpawnOnce != null) VpProfSpawnOnce.IsChecked = p.SpawnOnce;
            if (VpProfSpawnPalette is { IsFocused: false } pal) pal.Text = PaletteText(p.SpawnPalette);
            // Bloco 3/5: o NPC
            if (VpProfNpc != null) VpProfNpc.IsChecked = p.Npc;
            if (VpProfNpcGrid != null) VpProfNpcGrid.IsEnabled = p.Npc;
            if (VpProfNpcW is { IsFocused: false } nw) nw.Text = F(p.NpcZonaLargura);
            if (VpProfNpcD is { IsFocused: false } nd) nd.Text = F(p.NpcZonaFundo);
            if (VpProfNpcTimbre != null)
            {
                VpProfNpcTimbre.ItemsSource ??= CharacterProfile.NpcTimbres;
                VpProfNpcTimbre.SelectedIndex = Math.Clamp(p.NpcTimbre, 0, CharacterProfile.NpcTimbres.Length - 1);
            }
            if (VpProfNpcFala is { IsFocused: false } nf) nf.Text = string.Join("\n", p.NpcFala ?? []);
            if (VpProfClipSons is { IsFocused: false } cs) cs.Text = ClipSound.Texto(p.ClipSounds); // F7
            TextBox?[] boxes = ProfileBoxes;
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i] is { IsFocused: false } b) b.Text = values[i];
            }
            if (VpProfInfo != null)
            {
                VpProfInfo.Text = p.Role switch
                {
                    CharacterRole.Jogador => "Jogador: o jogo usa o personagem chamado \"Jogador\" (ou o primeiro com este papel), gravado com 💾.",
                    CharacterRole.Inimigo => "Inimigo: coloque-o numa sala (cena da sala no Viewport). No jogo ele vê o jogador a até a distância de visão, persegue (corre longe, anda perto), ataca com o clipe \"atacar\" e o golpe acerta no quadro escolhido. Um tiro tira " + CharacterProfile.ShotDamage + " de vida. O spawn (em amarelo): quantos ao mesmo tempo, quantos no total, ao entrar ou quando o jogador chega perto, a espera e o \"uma vez só\".",
                    _ when p.Npc => "NPC: na sala, anda na caixa (0 x 0 = parado no lugar, com o clipe \"parado\"; andando, o \"andar\"), vira a cabeça para o jogador a 2,5 m e, com 'Interagir' de frente a até 1,4 m, fala as linhas com a voz por fonema (a boca: a peça \"Mandíbula\"). Até 4 por sala.",
                    _ => "Enfeite: não entra no jogo como jogador nem como inimigo (marque NPC para ele andar, olhar e falar).",
                };
            }
        }
        finally
        {
            _syncingProfileUi = false;
        }
    }

    private static bool TryFloat(TextBox? b, out float v) =>
        float.TryParse((b?.Text ?? string.Empty).Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    private static bool TryInt(TextBox? b, out int v) =>
        int.TryParse((b?.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

    /// <summary>A variação de cor do inimigo na sala (DT-232): -1 = "em roda".</summary>
    internal static string PaletteText(int v) => v < 0 ? "em roda" : v.ToString(CultureInfo.InvariantCulture);

    /// <summary>Lê a variação de cor: vazio, "roda" ou "em roda" = -1; senão o número (0 = a base).</summary>
    internal static bool TryPalette(string? text, out int v)
    {
        string t = (text ?? string.Empty).Trim().ToLowerInvariant();
        v = -1;
        return t is "" or "roda" or "em roda" || int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
    }

    /// <summary>Aplica os campos do perfil (com desfazer). Valores fora da faixa são recusados com o motivo.</summary>
    internal bool ApplyProfileFields()
    {
        if (_syncingProfileUi || ActiveCharacter is not { } root) return false;
        if (!TryInt(VpProfHealth, out int health) || !TryInt(VpProfDamage, out int damage) || !TryFloat(VpProfWalk, out float walk) ||
            !TryFloat(VpProfRun, out float run) || !TryFloat(VpProfSight, out float sight) || !TryFloat(VpProfRange, out float range) ||
            !TryFloat(VpProfCooldown, out float cooldown) || !TryInt(VpProfHitFrame, out int hitFrame) || !TryFloat(VpProfFly, out float fly) ||
            !TryFloat(VpProfRadius, out float radius) || !TryFloat(VpProfBody, out float body) || !TryFloat(VpProfPoison, out float poison) ||
            !TryInt(VpProfSpawnMax, out int spawnMax) || !TryInt(VpProfSpawnTotal, out int spawnTotal) || !TryFloat(VpProfSpawnDist, out float spawnDist) ||
            !TryFloat(VpProfSpawnWait, out float spawnWait) || !TryPalette(VpProfSpawnPalette?.Text, out int spawnPalette) ||
            !TryFloat(VpProfNpcW, out float npcW) || !TryFloat(VpProfNpcD, out float npcD))
        {
            UpdateStatus("✖ Perfil: use números (vida, dano e quadro inteiros; o resto em metros, segundos ou m/s; a cor: \"em roda\" ou o número da variação).", "#F38BA8");
            RefreshProfilePanel();
            return false;
        }
        if (ClipSound.Ler(VpProfClipSons?.Text, out string erroSons) is not { } sons) // F7
        {
            UpdateStatus("✖ Perfil, os sons do clipe: " + erroSons + ".", "#F38BA8");
            RefreshProfilePanel();
            return false;
        }
        // com o "with": o que o painel não mostra (as variações de cor do editor de personagem) fica
        CharacterProfile p = (root.Profile ?? new CharacterProfile()) with
        {
            Role = (CharacterRole)Math.Max(0, VpProfRole?.SelectedIndex ?? 0),
            Movement = (CharacterMovement)Math.Max(0, VpProfMove?.SelectedIndex ?? 0),
            Health = health, AttackDamage = damage, WalkSpeed = walk, RunSpeed = run, SightRange = sight, AttackRange = range,
            AttackCooldown = cooldown, AttackHitFrame = hitFrame, FlyHeight = fly, HitRadius = radius, BodyHeight = body, PoisonSeconds = poison,
            SpawnMax = spawnMax, SpawnTotal = spawnTotal, SpawnDistance = spawnDist, SpawnCooldown = spawnWait,
            SpawnNear = VpProfSpawnNear?.IsChecked == true, SpawnOnce = VpProfSpawnOnce?.IsChecked == true, SpawnPalette = spawnPalette,
            Npc = VpProfNpc?.IsChecked == true, NpcZonaLargura = npcW, NpcZonaFundo = npcD, NpcTimbre = Math.Max(0, VpProfNpcTimbre?.SelectedIndex ?? 0),
            NpcFala = NpcLinhas(VpProfNpcFala?.Text),
            ClipSounds = sons.Count > 0 ? sons : null,
        };
        var problems = p.Validate();
        if (problems.Count > 0)
        {
            UpdateStatus("✖ Perfil: " + string.Join("; ", problems) + ".", "#F38BA8");
            RefreshProfilePanel();
            return false;
        }
        if (p == (root.Profile ?? new CharacterProfile())) return false;
        Scene.SetProfile(root.Id, p);
        UpdateStatus($"✔ Perfil de '{root.Name}' atualizado ({RoleNames[(int)p.Role]}).");
        return true;
    }

    /// <summary>As linhas da fala do NPC (vazias fora; null sem nenhuma).</summary>
    internal static string[]? NpcLinhas(string? text)
    {
        string[] l = (text ?? string.Empty).Replace("\r", "", StringComparison.Ordinal).Split('\n').Select(x => x.TrimEnd()).Where(x => x.Length > 0).ToArray();
        return l.Length > 0 ? l : null;
    }

    /// <summary>Bloco 5: o testador de voz: a fala do NPC como o PS1 toca (PhonemeVoice.Falar), num WAV temporário.</summary>
    private void OnProfileNpcOuvirClick(object? sender, RoutedEventArgs e)
    {
        string[] linhas = NpcLinhas(VpProfNpcFala?.Text) ?? ["OLA. TUDO BEM?"];
        int timbre = Math.Max(0, VpProfNpcTimbre?.SelectedIndex ?? 0);
        short[] pcm = Ps1Engine.Core.Audio.PhonemeVoice.Falar(linhas, timbre);
        string wav = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ps1_voz_npc.wav");
        System.IO.File.WriteAllBytes(wav, Ps1Engine.Core.Audio.SomEditavel.Wav(pcm, 22050));
        PlayWav(wav);
    }

    private void OnProfileFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        ApplyProfileFields();
    }

    private void OnProfileFieldLostFocus(object? sender, RoutedEventArgs e) => ApplyProfileFields();

    private void OnProfileCheckChanged(object? sender, RoutedEventArgs e)
    {
        if (!_syncingProfileUi) ApplyProfileFields();
    }

    private void OnProfileComboChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_syncingProfileUi) ApplyProfileFields();
    }
}
