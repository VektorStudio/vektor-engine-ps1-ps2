using System.Diagnostics;
using System.Globalization;

namespace Ps1Engine.Core.Build;

/// <summary>Resultado de uma atualização ao vivo: a versão nova, os arquivos que mudaram e os problemas.</summary>
public sealed record LiveUpdateResult(bool Ok, int Version, List<string> Changed, List<string> Problems);

/// <summary>
/// Atualização ao vivo (hot reload): o jogo roda no DuckStation num build de desenvolvimento (PS1_HOTRELOAD) com o PCDrv
/// ligado na pasta <c>build/vivo</c> do projeto; a cada atualização o Studio grava ali a cópia do CD que mudou
/// (salas, texturas...), o EVENTOS.BIN (os scripts compilados) e aumenta VIVO.TXT, e o jogo recarrega a sala atual sem
/// reiniciar (hotreload.c). Ver docs/ATUALIZACAO_AO_VIVO.md.
/// <para>
/// O PCDrv é ligado pela configuração por jogo do DuckStation (<c>gamesettings/MAINEXE.ini</c>, o nome que o
/// emulador dá aos discos desta engine): só vale para eles, e o arquivo que já existia é guardado e devolvido no
/// <see cref="DisablePcDrv"/>. As configurações gerais do emulador não são tocadas.
/// </para>
/// </summary>
public static class LiveSession
{
    public const string VersionFile = "VIVO.TXT";
    public const string ScriptsFile = "EVENTOS.BIN";
    private const string BackupSuffix = ".ps1engine-antes";

    public static string VivoDir(string projectDir) => Path.Combine(projectDir, "build", "vivo");

    public static string GameSettingsFile() =>
        Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DuckStation", "gamesettings", "MAINEXE.ini");

    /// <summary>
    /// Prepara a pasta do PC com o estado atual do projeto: mundo (TMD das salas), assets do CD e os scripts. Só copia o
    /// que mudou e aumenta a versão — o jogo percebe em ~0,5 s.
    /// </summary>
    public static LiveUpdateResult Update(string projectDir, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(projectDir);
        var problems = new List<string>();
        var changed = new List<string>();
        string vivo = VivoDir(projectDir);
        Directory.CreateDirectory(vivo);
        World.WorldBuildResult? world = World.WorldBuilder.BuildIfPresent(projectDir);
        if (world is { Ok: false }) problems.AddRange(world.Problems);
        Assets.AssetStageResult staged = Assets.AssetCdStager.Stage(projectDir);
        problems.AddRange(staged.Errors);
        Scripting.CompiledScript scripts = Scripting.ScriptCompiler.BuildProject(projectDir);
        problems.AddRange(scripts.Errors.Select(e => $"{Scripting.ScriptCompiler.FileName}: {e}"));
        if (problems.Count > 0) return new LiveUpdateResult(false, ReadVersion(vivo), changed, problems);

        string cdAssets = Path.Combine(projectDir, "cd", "ASSETS");
        if (Directory.Exists(cdAssets))
        {
            foreach (string f in Directory.EnumerateFiles(cdAssets, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(Path.Combine(projectDir, "cd"), f);
                string dst = Path.Combine(vivo, rel);
                if (CopyIfDifferent(f, dst)) changed.Add(rel.Replace('\\', '/'));
            }
        }
        if (WriteIfDifferent(Path.Combine(vivo, ScriptsFile), Scripting.ScriptCompiler.Blob(scripts))) changed.Add(ScriptsFile);
        int version = ReadVersion(vivo) + 1;
        File.WriteAllText(Path.Combine(vivo, VersionFile), version.ToString(CultureInfo.InvariantCulture));
        log?.Invoke($"Ao vivo: versão {version}, {changed.Count} arquivo(s) novo(s) ({string.Join(", ", changed.Take(6))}{(changed.Count > 6 ? "..." : "")}).");
        return new LiveUpdateResult(true, version, changed, problems);
    }

    public static int ReadVersion(string vivoDir)
    {
        string p = Path.Combine(vivoDir, VersionFile);
        return File.Exists(p) && int.TryParse(File.ReadAllText(p).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
    }

    private static bool CopyIfDifferent(string src, string dst)
    {
        byte[] data = File.ReadAllBytes(src);
        return WriteIfDifferent(dst, data);
    }

    private static bool WriteIfDifferent(string dst, byte[] data)
    {
        if (File.Exists(dst) && File.ReadAllBytes(dst).AsSpan().SequenceEqual(data)) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
        File.WriteAllBytes(dst, data);
        return true;
    }

    /// <summary>Liga o PCDrv (leitura e escrita) na pasta dada só para os discos desta engine. Guarda o arquivo que existia.</summary>
    public static void EnablePcDrv(string vivoDir, string? settingsFile = null)
    {
        string ini = settingsFile ?? GameSettingsFile();
        Directory.CreateDirectory(Path.GetDirectoryName(ini)!);
        if (File.Exists(ini) && !File.Exists(ini + BackupSuffix)) File.Copy(ini, ini + BackupSuffix);
        File.WriteAllText(ini, "; escrito pelo PS1 Engine Studio (atualização ao vivo); o arquivo de antes volta ao parar\n" +
            $"[PCDrv]\nEnabled = true\nEnableWrites = true\nRoot = {Path.GetFullPath(vivoDir)}\n");
    }

    /// <summary>Desliga: devolve o arquivo que existia antes (ou apaga o nosso, se não havia nenhum).</summary>
    public static void DisablePcDrv(string? settingsFile = null)
    {
        string ini = settingsFile ?? GameSettingsFile();
        if (File.Exists(ini + BackupSuffix)) File.Move(ini + BackupSuffix, ini, overwrite: true);
        else if (File.Exists(ini) && File.ReadAllText(ini).Contains("PS1 Engine Studio", StringComparison.Ordinal)) File.Delete(ini);
    }

    /// <summary>
    /// Começa: compila o jogo no modo ao vivo (PS1_HOTRELOAD; o builder limpa os objetos ao trocar de modo), prepara a
    /// pasta, liga o PCDrv e abre o DuckStation com o jogo (janela normal). Devolve o processo do emulador, ou null com o
    /// motivo em <paramref name="problems"/>.
    /// </summary>
    public static Process? Start(string projectDir, string emulatorExe, List<string> problems, Action<string>? log = null,
        IReadOnlyList<string>? extraArgs = null)
    {
        ArgumentNullException.ThrowIfNull(problems);
        string? old = Environment.GetEnvironmentVariable(Ps1ProjectBuilder.LiveModeVariable);
        Environment.SetEnvironmentVariable(Ps1ProjectBuilder.LiveModeVariable, "1");
        Ps1BuildResult b;
        try
        {
            b = Ps1ProjectBuilder.BuildProject(projectDir, log);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Ps1ProjectBuilder.LiveModeVariable, old);
        }
        if (!b.Success)
        {
            problems.AddRange(b.Errors);
            return null;
        }
        LiveUpdateResult u = Update(projectDir, log);
        if (!u.Ok)
        {
            problems.AddRange(u.Problems);
            return null;
        }
        EnablePcDrv(VivoDir(projectDir));
        if (!File.Exists(emulatorExe))
        {
            problems.Add($"DuckStation não encontrado em {emulatorExe}");
            return null;
        }
        var psi = new ProcessStartInfo(emulatorExe) { UseShellExecute = false };
        psi.ArgumentList.Add("-fastboot");
        foreach (string a in extraArgs ?? []) psi.ArgumentList.Add(a); // ex.: -nogui (só a tela do jogo, para encaixar no Studio)
        // no Linux o encaixe é pelo X11 (DT-85): no Wayland o Qt do DuckStation abriria uma janela que o X11 não vê
        if (OperatingSystem.IsLinux() && !psi.Environment.ContainsKey("QT_QPA_PLATFORM")) psi.Environment["QT_QPA_PLATFORM"] = "xcb";
        psi.ArgumentList.Add("--");
        psi.ArgumentList.Add(b.CuePath);
        return Process.Start(psi);
    }
}
