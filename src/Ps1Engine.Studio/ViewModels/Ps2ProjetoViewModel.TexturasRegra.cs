using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// GP8 (20/11/2026): as texturas por regra (o GP5, <see cref="Ps2TexturasRegra"/>) na aba 🗺 Mundo → 🏔 Terreno: o
/// material, o lado, as cores (16 ou 256), a semente e as cores do jogo; o botão grava em assets/texturas_regra e a tela
/// mostra a folha 2 x 2 para o usuário ver a emenda e aprovar (as regras 6 e 11).
/// </summary>
public sealed partial class Ps2ProjetoViewModel
{
    public IReadOnlyList<string> TexMateriais { get; } = [.. Ps2TexturasRegra.Materiais.Select(m => $"{m.Nome}: {m.Descricao}")];
    public IReadOnlyList<string> TexLados { get; } = ["64", "128", "256"];
    public IReadOnlyList<string> TexBitsOpcoes { get; } = ["16 cores (PSMT4)", "256 cores (PSMT8)"];

    [ObservableProperty] private int _texMaterialIndex;
    [ObservableProperty] private int _texLadoIndex = 1;
    [ObservableProperty] private int _texBitsIndex = 1;
    [ObservableProperty] private decimal _texSemente = 1;
    /// <summary>A rampa do escuro para o claro, "#rrggbb, #rrggbb, ..." (vazio = as do material).</summary>
    [ObservableProperty] private string _texCores = "";
    [ObservableProperty] private string _texRelatorio = "Escolha o material e gere: a folha 2 x 2 mostra se a emenda aparece.";
    [ObservableProperty] private Bitmap? _texFolha;

    /// <summary>Gera a textura com as escolhas da tela e mostra a folha 2 x 2.</summary>
    [RelayCommand]
    private async Task GerarTexturaRegra()
    {
        if (Aguarde()) return;
        string material = Ps2TexturasRegra.Materiais[Math.Clamp(TexMaterialIndex, 0, Ps2TexturasRegra.Materiais.Count - 1)].Nome;
        int lado = int.Parse(TexLados[Math.Clamp(TexLadoIndex, 0, TexLados.Count - 1)], System.Globalization.CultureInfo.InvariantCulture);
        int bits = TexBitsIndex == 0 ? 4 : 8;
        var cores = (TexCores ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        Ocupado = true;
        Status = $"⏳ Gerando a textura \"{material}\"...";
        Ps2TexturaGerada r;
        try
        {
            r = await new Ps2TexturasRegra(_f.RepoRoot, Executor).GerarAsync(Pasta, material, lado, bits, (int)TexSemente, cores.Count > 0 ? cores : null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            r = new Ps2TexturaGerada(false, null, null, null, e.Message);
        }
        _ui(() =>
        {
            Ocupado = false;
            TexRelatorio = r.Arquivo != null ? $"{Path.GetFileName(r.Arquivo)}: {r.Mensagem}" : "✖ " + r.Mensagem;
            Bitmap? antiga = TexFolha;
            TexFolha = null;
            if (r.Folha != null)
            {
                try
                {
                    using FileStream fs = File.OpenRead(r.Folha);
                    TexFolha = new Bitmap(fs);
                }
                catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException) { TexFolha = null; }
            }
            antiga?.Dispose();
            Status = r.Arquivo == null ? "✖ A textura não foi gerada." : r.Ok ? "✔ Textura gerada: olhe a folha e aprove antes de usar no jogo." : "⚠ A emenda aparece: gere com outra semente.";
        });
    }

    /// <summary>Outra semente e a textura de novo.</summary>
    [RelayCommand]
    private async Task SementeNovaTextura()
    {
        if (Ocupado) { Aguarde(); return; }
        TexSemente = Random.Shared.Next(1, 100000);
        await GerarTexturaRegra();
    }
}
