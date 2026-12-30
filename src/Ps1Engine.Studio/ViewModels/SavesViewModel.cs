using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Saves;
using SkiaSharp;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// O gerenciador de saves dos cartões do PC (itens 40e e 40f): abre o cartão do DuckStation (<c>.mcr</c>/<c>.mcd</c>, PS1)
/// ou do PCSX2 (<c>.ps2</c>, PS2), lista os saves com o título e o ícone, mostra e muda os campos do save da engine (no PS1
/// a sala, a vida, os itens e o tempo; no PS2 o texto do ps2.salvar e o inventário) com a soma de conferência refeita, e
/// apaga. Antes de gravar, guarda uma cópia do cartão (<c>.bak</c>) ao lado.
/// </summary>
public sealed partial class SavesViewModel : ObservableObject
{
    private byte[]? _ps1;
    private Ps2Cartao? _ps2;
    private List<SavePs1> _saves1 = [];
    private List<SavePs2> _saves2 = [];

    public ObservableCollection<string> Saves { get; } = [];

    [ObservableProperty] private string _arquivo = "";
    [ObservableProperty] private int _saveIndex = -1;
    [ObservableProperty] private bool _ehPs1;
    [ObservableProperty] private bool _ehPs2;
    [ObservableProperty] private string _detalhe = "";
    [ObservableProperty] private string _status = "Abra um cartão de memória do emulador (.mcr do DuckStation ou .ps2 do PCSX2).";
    [ObservableProperty] private Avalonia.Media.Imaging.Bitmap? _icone;
    // PS1
    [ObservableProperty] private double _sala;
    [ObservableProperty] private double _vida;
    [ObservableProperty] private string _itens = "";
    [ObservableProperty] private double _segundos;
    // PS2
    [ObservableProperty] private string _texto = "";
    [ObservableProperty] private string _inventario = "";
    /// <summary>O save do PS1 escolhido tem o bloco das quantidades (item 48c).</summary>
    [ObservableProperty] private bool _inventarioPs1;

    /// <summary>Abre o cartão pela extensão: .ps2 = PS2; .mcr/.mcd/.mc = PS1.</summary>
    public void Abrir(string arquivo)
    {
        try
        {
            Arquivo = arquivo;
            _ps1 = null;
            _ps2 = null;
            if (Path.GetExtension(arquivo).Equals(".ps2", StringComparison.OrdinalIgnoreCase)) _ps2 = Ps2Cartao.Abrir(arquivo);
            else _ps1 = File.ReadAllBytes(arquivo);
            EhPs1 = _ps1 != null;
            EhPs2 = _ps2 != null;
            Atualizar();
            Status = $"✔ {Path.GetFileName(arquivo)}: {Saves.Count} save(s).";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status = "✖ O cartão não abriu: " + e.Message;
        }
    }

    private void Atualizar()
    {
        int antes = SaveIndex;
        Saves.Clear();
        if (_ps1 != null)
        {
            _saves1 = SavesPc.ListarPs1(_ps1);
            foreach (SavePs1 s in _saves1)
                Saves.Add($"{s.Titulo} ({s.Arquivo}){(s.DaEngine ? (s.SomaOk ? "" : " ⚠ soma errada") : " · de outro jogo")}");
        }
        if (_ps2 != null)
        {
            _saves2 = SavesPc.ListarPs2(_ps2);
            foreach (SavePs2 s in _saves2)
                Saves.Add($"{s.Pasta} ({s.Arquivos.Count} arquivos){(s.SomaOk ? "" : " ⚠ soma errada")}");
        }
        SaveIndex = Saves.Count == 0 ? -1 : Math.Clamp(antes, 0, Saves.Count - 1);
        Carregar();
    }

    partial void OnSaveIndexChanged(int value) => Carregar();

    private static Avalonia.Media.Imaging.Bitmap? Bitmap(uint[] rgba, int lado)
    {
        if (rgba.Length != lado * lado) return null;
        using var b = new SKBitmap(lado, lado, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (int i = 0; i < rgba.Length; i++)
        {
            uint k = rgba[i];
            b.SetPixel(i % lado, i / lado, new SKColor((byte)k, (byte)(k >> 8), (byte)(k >> 16), (byte)(k >> 24)));
        }
        using SKData png = b.Encode(SKEncodedImageFormat.Png, 100);
        using var ms = new MemoryStream(png.ToArray());
        return new Avalonia.Media.Imaging.Bitmap(ms);
    }

    private void Carregar()
    {
        int i = SaveIndex;
        if (_ps1 != null && i >= 0 && i < _saves1.Count)
        {
            SavePs1 s = _saves1[i];
            Icone = Bitmap(s.Icone, 16);
            Sala = s.Sala;
            Vida = s.Vida;
            Itens = string.Join(" ", Enumerable.Range(1, 16).Where(k => (s.Itens & (1 << (k - 1))) != 0));
            Segundos = s.Segundos;
            Inventario = string.Join(" ", s.Inventario.Select(x => string.Create(CultureInfo.InvariantCulture, $"{x.Id}:{x.Qtd}")));
            InventarioPs1 = s.TemInventario;
            Detalhe = s.DaEngine
                ? $"Save da engine (versão {s.Versao}); posição {s.X / 65536.0:0.00}, {s.Y / 65536.0:0.00}, {s.Z / 65536.0:0.00}; cenas vistas: {s.Cenas:X4}; soma {(s.SomaOk ? "certa" : "ERRADA")}."
                : "Save de outro jogo: só dá para ver e apagar.";
        }
        else if (_ps2 != null && i >= 0 && i < _saves2.Count)
        {
            SavePs2 s = _saves2[i];
            Icone = Bitmap(s.Icone, Ps2Icone.Textura);
            Texto = s.Texto ?? "";
            Inventario = string.Join(" ", s.Inventario.Select(x => string.Create(CultureInfo.InvariantCulture, $"{x.Id}:{x.Qtd}")));
            Detalhe = $"Arquivos: {string.Join(", ", s.Arquivos.Select(a => $"{a.Nome} ({a.Tamanho} bytes)"))}; soma {(s.SomaOk ? "certa" : "ERRADA")}.";
        }
        else
        {
            Icone = null;
            Detalhe = "";
        }
    }

    private void Copia()
    {
        if (File.Exists(Arquivo)) File.Copy(Arquivo, Arquivo + ".bak", overwrite: true);
    }

    /// <summary>Grava os campos do save escolhido de volta no cartão (com a soma refeita).</summary>
    [RelayCommand]
    public void Gravar()
    {
        int i = SaveIndex;
        try
        {
            if (_ps1 != null && i >= 0 && i < _saves1.Count)
            {
                SavePs1 s = _saves1[i];
                if (!s.DaEngine)
                {
                    Status = "✖ Este save é de outro jogo: o Studio não sabe o formato dele.";
                    return;
                }
                s.Sala = (uint)Math.Max(0, Sala);
                s.Vida = (short)Math.Clamp(Vida, short.MinValue, short.MaxValue);
                s.Segundos = (uint)Math.Max(0, Segundos);
                ushort bits = 0;
                foreach (string p in Itens.Split(' ', ',', ';').Where(p => p.Length > 0))
                {
                    if (!int.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out int k) || k is < 1 or > 16)
                    {
                        Status = $"✖ \"{p}\" não é um item de 1 a 16.";
                        return;
                    }
                    bits |= (ushort)(1 << (k - 1));
                }
                s.Itens = bits;
                if (s.TemInventario)
                {
                    var invPs1 = new List<(ushort, ushort)>();
                    foreach (string p in Inventario.Split(' ', ',', ';').Where(p => p.Length > 0))
                    {
                        string[] d = p.Split(':');
                        if (d.Length != 2 || !ushort.TryParse(d[0], CultureInfo.InvariantCulture, out ushort id) || id is < 1 or > SavePs1.InventarioItens
                            || !ushort.TryParse(d[1], CultureInfo.InvariantCulture, out ushort q) || q > 9999)
                        {
                            Status = $"✖ \"{p}\" não está no formato item:quantidade (o item de 1 a 32, até 9999).";
                            return;
                        }
                        invPs1.Add((id, q));
                    }
                    s.Inventario = invPs1;
                }
                byte[] novo = SavesPc.GravarPs1(_ps1, s);
                Copia();
                File.WriteAllBytes(Arquivo, novo);
                _ps1 = novo;
            }
            else if (_ps2 != null && i >= 0 && i < _saves2.Count)
            {
                SavePs2 s = _saves2[i];
                var inv = new List<(ushort, ushort)>();
                foreach (string p in Inventario.Split(' ', ',', ';').Where(p => p.Length > 0))
                {
                    string[] d = p.Split(':');
                    if (d.Length != 2 || !ushort.TryParse(d[0], CultureInfo.InvariantCulture, out ushort id) || id == 0 || !ushort.TryParse(d[1], CultureInfo.InvariantCulture, out ushort q))
                    {
                        Status = $"✖ \"{p}\" não está no formato número:quantidade (ex.: 1:3).";
                        return;
                    }
                    inv.Add((id, q));
                }
                s.Texto = Texto;
                s.Inventario = inv;
                SavesPc.GravarPs2(_ps2, s);
                Copia();
                _ps2.Salvar(Arquivo);
            }
            else return;
            Atualizar();
            Status = "✔ Gravado com a soma refeita (a cópia de antes ficou em .bak).";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status = "✖ Não gravou: " + e.Message;
        }
    }

    /// <summary>PS2: o save escolhido num .psu (o formato que o uLaunchELF e o PCSX2 importam).</summary>
    public void ExportarPsu(string destino)
    {
        int i = SaveIndex;
        if (_ps2 == null || i < 0 || i >= _saves2.Count) return;
        try
        {
            File.WriteAllBytes(destino, _ps2.ExportarPsu(_saves2[i].Pasta));
            Status = $"✔ {Path.GetFileName(destino)} exportado.";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status = "✖ Não exportou: " + e.Message;
        }
    }

    /// <summary>PS2: põe um save .psu no cartão (cria a pasta dele).</summary>
    public void ImportarPsu(string arquivo)
    {
        if (_ps2 == null) return;
        try
        {
            string pasta = _ps2.ImportarPsu(File.ReadAllBytes(arquivo));
            Copia();
            _ps2.Salvar(Arquivo);
            Atualizar();
            Status = $"✔ {pasta} criado no cartão a partir de {Path.GetFileName(arquivo)} (a cópia de antes ficou em .bak).";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status = "✖ Não importou: " + e.Message;
        }
    }

    [RelayCommand]
    public void Apagar()
    {
        int i = SaveIndex;
        try
        {
            if (_ps1 != null && i >= 0 && i < _saves1.Count)
            {
                byte[] novo = SavesPc.ApagarPs1(_ps1, _saves1[i].Arquivo);
                Copia();
                File.WriteAllBytes(Arquivo, novo);
                _ps1 = novo;
            }
            else if (_ps2 != null && i >= 0 && i < _saves2.Count)
            {
                SavesPc.ApagarPs2(_ps2, _saves2[i].Pasta);
                Copia();
                _ps2.Salvar(Arquivo);
            }
            else return;
            Atualizar();
            Status = "✔ Save apagado (a cópia de antes ficou em .bak).";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status = "✖ Não apagou: " + e.Message;
        }
    }
}
