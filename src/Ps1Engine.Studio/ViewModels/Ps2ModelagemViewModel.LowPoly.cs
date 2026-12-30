using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// Catálogo de modelos 3D padrão da engine do PS2 (<see cref="Ps2ModelosPadrao"/>) e
/// Conversor High-Poly → Low-Poly preservando qualidade (<see cref="Ps2LowPolyConversor"/>).
/// </summary>
public sealed partial class Ps2ModelagemViewModel
{
    public static IReadOnlyList<string> CategoriasPadrao { get; } = ["Todos", "Armas", "Acessórios", "Cenários"];
    public static IReadOnlyList<string> PerfisLowPoly { get; } = [.. Ps2LowPolyConversor.Perfis.Select(p => $"{p.Id} — {p.Nome} (≤ {p.TriangulosAlvo} tris)")];

    public ObservableCollection<string> ModelosPadraoLista { get; } = [];
    private List<ModeloPadraoPs2> _modelosPadraoAtuais = [];

    [ObservableProperty] private int _categoriaPadraoIndex;
    [ObservableProperty] private int _modeloPadraoIndex = -1;
    [ObservableProperty] private bool _otimizarAoImportarPadrao = true;
    [ObservableProperty] private string _modeloPadraoStatus = "";

    [ObservableProperty] private int _perfilLowPolyIndex = 2; // prop
    [ObservableProperty] private double _lowPolyTrisAlvo = 450;
    [ObservableProperty] private bool _lowPolyPreservarQuinas = true;
    [ObservableProperty] private bool _lowPolyAssarAo = true;
    [ObservableProperty] private bool _lowPolyGerarLods;
    [ObservableProperty] private string _lowPolyStatus = "";

    private void IniciarCatalogoELowPoly()
    {
        AtualizarCatalogoPadrao();
    }

    partial void OnCategoriaPadraoIndexChanged(int value) => AtualizarCatalogoPadrao();

    partial void OnPerfilLowPolyIndexChanged(int value)
    {
        if (value >= 0 && value < Ps2LowPolyConversor.Perfis.Count)
            LowPolyTrisAlvo = Ps2LowPolyConversor.Perfis[value].TriangulosAlvo;
    }

    [RelayCommand]
    public void AtualizarCatalogoPadrao()
    {
        string cat = CategoriaPadraoIndex >= 0 && CategoriaPadraoIndex < CategoriasPadrao.Count
            ? CategoriasPadrao[CategoriaPadraoIndex]
            : "Todos";
        _modelosPadraoAtuais = Ps2ModelosPadrao.Listar(Pasta, cat);
        ModelosPadraoLista.Clear();
        foreach (ModeloPadraoPs2 m in _modelosPadraoAtuais)
        {
            double kb = m.Bytes / 1024.0;
            ModelosPadraoLista.Add(string.Create(CultureInfo.InvariantCulture,
                $"[{m.Categoria}] {m.Nome} ({kb:0.#} KB · meta PS2 ≤ {m.TriangulosAlvoPs2} tris)"));
        }
        ModeloPadraoIndex = ModelosPadraoLista.Count > 0 ? 0 : -1;
        ModeloPadraoStatus = _modelosPadraoAtuais.Count > 0
            ? $"{_modelosPadraoAtuais.Count} modelo(s) padrão disponível(is) na engine do PS2."
            : "Nenhum modelo padrão encontrado (verifique biblioteca_ps2/modelos_padrao ou modelos_padrao/).";
    }

    [RelayCommand]
    public void ImportarModeloPadrao()
    {
        if (ModeloPadraoIndex < 0 || ModeloPadraoIndex >= _modelosPadraoAtuais.Count)
        {
            ModeloPadraoStatus = "Escolha um modelo padrão na lista acima.";
            return;
        }
        ModeloPadraoPs2 sel = _modelosPadraoAtuais[ModeloPadraoIndex];
        try
        {
            string nomeAlvo = string.IsNullOrWhiteSpace(Nome) || Nome == "cidade" ? sel.Id : Nome.Trim();
            var (_, imp, rel) = Ps2ModelosPadrao.ImportarParaProjeto(Pasta, sel.Id, nomeAlvo, OtimizarAoImportarPadrao);
            AtualizarAssets();
            Ps2Conteudo.Avisar(Pasta, Ps2Conteudo.Modelos);
            ModeloPadraoStatus = rel != null
                ? $"✔ '{imp.Objeto.Nome}' importado e otimizado: {rel.Resumo}"
                : $"✔ '{imp.Objeto.Nome}' importado para assets/ia/ ({imp.Triangulos} tris).";
            Status = ModeloPadraoStatus;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            ModeloPadraoStatus = "✖ Falha ao importar modelo padrão: " + e.Message;
            Status = ModeloPadraoStatus;
        }
    }

    public void ConverterEImportarLowPoly(string caminhoArquivo)
    {
        if (string.IsNullOrWhiteSpace(caminhoArquivo) || !File.Exists(caminhoArquivo))
        {
            LowPolyStatus = "Arquivo 3D inválido ou inexistente.";
            return;
        }
        try
        {
            string perfilId = PerfilLowPolyIndex >= 0 && PerfilLowPolyIndex < Ps2LowPolyConversor.Perfis.Count
                ? Ps2LowPolyConversor.Perfis[PerfilLowPolyIndex].Id
                : "prop";
            OpcoesLowPolyPs2 op = Ps2LowPolyConversor.OpcoesDoPerfil(
                perfilId,
                trisOverride: (int)Math.Clamp(LowPolyTrisAlvo, 8, 12000),
                preservarQuinas: LowPolyPreservarQuinas,
                assarAo: LowPolyAssarAo,
                gerarLods: LowPolyGerarLods);
            string baseNome = string.IsNullOrWhiteSpace(Nome) || Nome == "cidade"
                ? Path.GetFileNameWithoutExtension(caminhoArquivo).ToLowerInvariant().Replace(' ', '_')
                : Nome.Trim();
            var (rel, imp) = Ps2LowPolyConversor.ConverterEImportarParaProjeto(caminhoArquivo, Pasta, baseNome, op);
            AtualizarAssets();
            Ps2Conteudo.Avisar(Pasta, Ps2Conteudo.Modelos);
            string lodTxt = rel.LodsGerados.Count > 0 ? $" + {rel.LodsGerados.Count} LODs" : "";
            LowPolyStatus = $"✔ '{imp.Objeto.Nome}' convertido{lodTxt}: {rel.Resumo}";
            Status = LowPolyStatus;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            LowPolyStatus = "✖ Falha na conversão low-poly: " + e.Message;
            Status = LowPolyStatus;
        }
    }
}
