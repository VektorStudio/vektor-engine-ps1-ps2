using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>
/// O app do celular (o PS2Scan3D da captura, do Modelo 3D e do Filme 3D) para o botão "📱 Instalar no celular" do Studio: onde
/// fica o APK, se ele é mais velho que o código do app, gerar o APK novo (o Gradle sem internet, como o
/// <c>tools/ps2_captura_android/compilar.sh</c>) e instalar pelo cabo (o <c>adb install -r</c>, como o
/// <c>instalar_no_celular.sh</c>). As ferramentas (o JDK 21, o Gradle 8.10.2 e o Android SDK) ficam fora do git.
/// </summary>
public static class AppCelular
{
    /// <summary>
    /// A pasta do app no repositório (<c>compilar.sh</c>) ou no pacote Lite (<c>apk/app-release.apk</c>),
    /// subindo a partir de <paramref name="inicio"/>, do LiteHome e do programa; ou null.
    /// </summary>
    public static string? Pasta(string? inicio = null)
    {
        var bases = new List<string>();
        if (!string.IsNullOrWhiteSpace(inicio)) bases.Add(inicio);
        if (Environment.GetEnvironmentVariable("PS2ENGINE_LITE_HOME") is { Length: > 0 } l2) bases.Add(l2);
        if (Environment.GetEnvironmentVariable("PS1ENGINE_LITE_HOME") is { Length: > 0 } l1) bases.Add(l1);
        bases.Add(Directory.GetCurrentDirectory());
        bases.Add(AppContext.BaseDirectory);

        foreach (string comeco in bases.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(comeco)) continue;
            for (DirectoryInfo? d = new(Path.GetFullPath(comeco)); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "tools", "ps2_captura_android");
                if (File.Exists(Path.Combine(p, "compilar.sh")) ||
                    File.Exists(ApkLiteRelease(p)) ||
                    File.Exists(ApkLiteDebug(p)))
                    return p;
            }
        }
        return null;
    }

    public static bool TemCodigoFonte(string? pasta) =>
        pasta != null && File.Exists(Path.Combine(pasta, "compilar.sh"));

    public static string ApkLiteRelease(string pasta) => Path.Combine(pasta, "apk", "app-release.apk");

    public static string ApkLiteDebug(string pasta) => Path.Combine(pasta, "apk", "app-debug.apk");

    public static string Apk(string pasta) => Path.Combine(pasta, "app", "build", "outputs", "apk", "debug", "app-debug.apk");

    public static string ApkRelease(string pasta) => Path.Combine(pasta, "app", "build", "outputs", "apk", "release", "app-release.apk");

    /// <summary>Retorna o APK disponível (prioriza debug compilado em workspace, ou APK pré-compilado no modo Lite).</summary>
    public static string? ApkPreferencial(string pasta, bool preferirRelease = false)
    {
        string[] candidatos = preferirRelease
            ? [ApkRelease(pasta), ApkLiteRelease(pasta), Apk(pasta), ApkLiteDebug(pasta)]
            : TemCodigoFonte(pasta)
                ? [Apk(pasta), ApkRelease(pasta), ApkLiteRelease(pasta), ApkLiteDebug(pasta)]
                : [ApkLiteRelease(pasta), ApkLiteDebug(pasta), ApkRelease(pasta), Apk(pasta)];
        return candidatos.FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Lê (versionCode, versionName) do <c>output-metadata.json</c> ao lado do APK gerado pelo Gradle, ou faz fallback
    /// lendo o <c>app/build.gradle.kts</c>.
    /// </summary>
    public static (int VersionCode, string VersionName) LerVersaoApk(string pasta, string? apkPath = null)
    {
        var metas = new List<string>();
        if (apkPath != null) metas.Add(Path.Combine(Path.GetDirectoryName(apkPath) ?? "", "output-metadata.json"));
        metas.Add(Path.Combine(Path.GetDirectoryName(ApkLiteRelease(pasta))!, "output-metadata.json"));
        metas.Add(Path.Combine(Path.GetDirectoryName(Apk(pasta))!, "output-metadata.json"));
        metas.Add(Path.Combine(Path.GetDirectoryName(ApkRelease(pasta))!, "output-metadata.json"));
        foreach (string meta in metas.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(meta)) continue;
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(meta));
                if (doc.RootElement.TryGetProperty("elements", out JsonElement els) && els.GetArrayLength() > 0)
                {
                    JsonElement el = els[0];
                    int code = el.TryGetProperty("versionCode", out JsonElement vc) ? vc.GetInt32() : 1;
                    string name = el.TryGetProperty("versionName", out JsonElement vn) ? (vn.GetString() ?? code.ToString(System.Globalization.CultureInfo.InvariantCulture)) : code.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    return (code, name);
                }
            }
            catch (Exception e) when (e is IOException or JsonException or InvalidOperationException)
            {
                // tenta próximo metadata ou fallback pelo build.gradle.kts
            }
        }
        string gradle = Path.Combine(pasta, "app", "build.gradle.kts");
        if (File.Exists(gradle))
        {
            try
            {
                string txt = File.ReadAllText(gradle);
                var mc = Regex.Match(txt, @"versionCode\s*=\s*(\d+)");
                var mn = Regex.Match(txt, @"versionName\s*=\s*""([^""]+)""");
                int code = mc.Success ? int.Parse(mc.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 1;
                string name = mn.Success ? mn.Groups[1].Value : code.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return (code, name);
            }
            catch (IOException)
            {
            }
        }
        return (1, "1.0");
    }

    /// <summary>Endereços IPv4 locais do PC na LAN/Wi-Fi (para mostrar ao usuário quando ligar o servidor OTA).</summary>
    public static List<string> EnderecosLocais()
    {
        var lista = new List<string>();
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                        lista.Add(ua.Address.ToString());
            }
        }
        catch (NetworkInformationException)
        {
        }
        return lista;
    }

    /// <summary>O código do app mudou depois do APK (no modo Lite pré-compilado nunca está desatualizado).</summary>
    public static bool Desatualizado(string pasta)
    {
        if (!TemCodigoFonte(pasta)) return false;
        string apk = Apk(pasta);
        if (!File.Exists(apk)) return true;
        DateTime quando = File.GetLastWriteTimeUtc(apk);
        string src = Path.Combine(pasta, "app", "src", "main");
        IEnumerable<string> fontes = (Directory.Exists(src) ? Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories) : [])
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "assets" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Concat(new[] { Path.Combine(pasta, "app", "build.gradle.kts"), Path.Combine(pasta, "build.gradle.kts") }.Where(File.Exists));
        return fontes.Any(f => File.GetLastWriteTimeUtc(f) > quando);
    }

    /// <summary>A linha de estado do APK para a tela: onde está, de quando, o tamanho e se está velho.</summary>
    public static string Estado(string? pasta)
    {
        if (pasta == null) return "✖ Não achei a pasta do app (tools/ps2_captura_android).";
        string? apk = ApkPreferencial(pasta);
        if (apk == null) return $"Ainda não há APK: 🔨 Gerar o APK novo (sai em {Apk(pasta)}).";
        var fi = new FileInfo(apk);
        var (vCode, vName) = LerVersaoApk(pasta, apk);
        string sufixo = TemCodigoFonte(pasta)
            ? (Desatualizado(pasta) ? " — ⚠ DESATUALIZADO: o código do app mudou depois dele; gere de novo antes de instalar." : " — ✔ em dia com o código do app.")
            : $" — ✔ APK pré-compilado v{vName} (build {vCode}), pronto para instalar pelo cabo ou Wi-Fi OTA.";
        return $"APK: {apk} — de {fi.LastWriteTime:dd/MM/yyyy HH:mm}, {fi.Length / 1048576.0:0.0} MB{sufixo}";
    }

    /// <summary>O adb do Android SDK (local.properties, lugares padrão ou PATH do sistema Linux/Windows), ou null.</summary>
    public static string? Adb(string pasta)
    {
        string adbExe = OperatingSystem.IsWindows() ? "adb.exe" : "adb";
        var lugares = new List<string>();
        string lp = Path.Combine(pasta, "local.properties");
        if (File.Exists(lp))
            foreach (string l in File.ReadAllLines(lp))
                if (l.StartsWith("sdk.dir=", StringComparison.Ordinal))
                    lugares.Add(Path.Combine(l["sdk.dir=".Length..].Replace("\\:", ":", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal), "platform-tools", adbExe));
        if (OperatingSystem.IsWindows())
        {
            lugares.Add(@"C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe");
            lugares.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk", "platform-tools", "adb.exe"));
        }
        else
        {
            lugares.Add("/usr/bin/adb");
            lugares.Add("/usr/local/bin/adb");
            lugares.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Android", "Sdk", "platform-tools", "adb"));
        }
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            lugares.Add(Path.Combine(dir, adbExe));
        return lugares.FirstOrDefault(File.Exists);
    }

    /// <summary>Os JDK 21 desta máquina (o compilar.sh procura nos mesmos).</summary>
    private static readonly string[] JdksConhecidos = [@"C:\Program Files\Android\openjdk\jdk-21.0.8", @"C:\tools\jdk-21.0.12.1+1"];

    /// <summary>Gera o APK Release assinado localmente (offline). Devolve (ok, o fim da saída).</summary>
    public static Task<(bool Ok, string Saida)> GerarRelease(string pasta, CancellationToken cancelar = default)
        => ExecutarGradle(pasta, "assembleRelease", cancelar);

    /// <summary>Gera o APK de depuração (o Gradle sem internet). Devolve (ok, o fim da saída).</summary>
    public static Task<(bool Ok, string Saida)> Gerar(string pasta, CancellationToken cancelar = default)
        => ExecutarGradle(pasta, "assembleDebug", cancelar);

    private static async Task<(bool Ok, string Saida)> ExecutarGradle(string pasta, string task, CancellationToken cancelar)
    {
        string raiz = Path.GetFullPath(Path.Combine(pasta, "..", ".."));
        string gradle = Path.Combine(raiz, "tools", "android", "gradle-8.10.2", "bin", OperatingSystem.IsWindows() ? "gradle.bat" : "gradle");
        if (!File.Exists(gradle)) return (false, $"✖ Falta o Gradle 8.10.2 em {gradle}.");
        string? java = Environment.GetEnvironmentVariable("JAVA_HOME") is { Length: > 0 } jh && File.Exists(Path.Combine(jh, "bin", "java.exe")) ? jh
            : JdksConhecidos.FirstOrDefault(j => File.Exists(Path.Combine(j, "bin", "java.exe")));
        if (java == null) return (false, "✖ Falta o JDK 21 (o Gradle 8.10.2 não aceita o JDK 25).");
        var psi = new ProcessStartInfo(gradle) { WorkingDirectory = pasta, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add("--offline");
        psi.ArgumentList.Add(task);
        psi.Environment["JAVA_HOME"] = java;
        return await Rodar(psi, cancelar).ConfigureAwait(false);
    }

    /// <summary>Instala o APK pelo cabo (o celular com a Depuração USB ligada). Devolve (ok, a saída do adb).</summary>
    public static async Task<(bool Ok, string Saida)> Instalar(string pasta, CancellationToken cancelar = default)
    {
        string? adb = Adb(pasta);
        if (adb == null) return (false, "✖ Não achei o adb (Android Platform Tools). Use \"🛡 Diagnóstico & Dependências\" para instalar com 1 clique.");
        string? apk = ApkPreferencial(pasta);
        if (apk == null) return (false, "✖ Ainda não há APK: gere primeiro ou baixe o pacote Lite completo.");
        var lista = new ProcessStartInfo(adb) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        lista.ArgumentList.Add("devices");
        var (_, aparelhos) = await Rodar(lista, cancelar).ConfigureAwait(false);
        if (!aparelhos.Split('\n').Skip(1).Any(l => l.TrimEnd().EndsWith("\tdevice", StringComparison.Ordinal)))
            return (false, "✖ Nenhum celular pelo cabo. No celular: Configurações > Sobre o telefone > toque 7 vezes em \"Número da versão\"; " +
                           "depois Opções do desenvolvedor > ligue a \"Depuração USB\"; ligue o cabo e aceite a pergunta na tela do celular.\n" + aparelhos.Trim());
        var psi = new ProcessStartInfo(adb) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add("install");
        psi.ArgumentList.Add("-r");
        psi.ArgumentList.Add(apk);
        var (ok, saida) = await Rodar(psi, cancelar).ConfigureAwait(false);
        return (ok && saida.Contains("Success", StringComparison.Ordinal), saida);
    }

    private static async Task<(bool, string)> Rodar(ProcessStartInfo psi, CancellationToken cancelar)
    {
        try
        {
            using Process p = Process.Start(psi)!;
            var sb = new StringBuilder();
            Task a = Task.Run(async () => sb.Append(await p.StandardOutput.ReadToEndAsync(cancelar).ConfigureAwait(false)), cancelar);
            Task b = Task.Run(async () => sb.Append(await p.StandardError.ReadToEndAsync(cancelar).ConfigureAwait(false)), cancelar);
            await p.WaitForExitAsync(cancelar).ConfigureAwait(false);
            await Task.WhenAll(a, b).ConfigureAwait(false);
            string s = sb.ToString();
            return (p.ExitCode == 0, s.Length > 4000 ? s[^4000..] : s);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return (false, "✖ " + e.Message);
        }
    }
}
