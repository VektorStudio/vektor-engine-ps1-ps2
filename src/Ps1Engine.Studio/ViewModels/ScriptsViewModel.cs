using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Scripting;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// Aba 📜 Scripts no padrão MVVM (DT-82): o eventos.ps1s do projeto (a linguagem de eventos da VM do PS1) num editor de
/// texto, com a referência dos comandos e a compilação na hora de salvar (erros com o número da linha; com erro não
/// grava). A tela (Views/ScriptsPanel.axaml) só liga os campos; a regra fica aqui, sem depender da janela.
/// </summary>
public sealed partial class ScriptsViewModel : ObservableObject
{
    // lidos na hora (não num campo estático): o pincel do tema é o da thread de quem usa (Tema.Pincel)
    private static IBrush Normal => Tema.Pincel("#A6ADC8");
    private static IBrush Bom => Tema.Pincel("#A6E3A1");
    private static IBrush Ruim => Tema.Pincel("#F38BA8");
    private readonly Func<string> _projectDir;

    public const string Ajuda =
        "quando inicio | entrar_sala N | pegar_item N | inimigo_morto | interagir N | sinal N\n" +
        "  mensagem \"linha\" | \"linha\"   som ID   musica N   esperar quadros   escurecer quadros   clarear quadros\n" +
        "  ligar_flag N   desligar_flag N   se_flag N / se_item N ... senao ... fim   dar_item N   tirar_item N\n" +
        "  emitir N   cena ID   teleportar x z (metros)   tremer N (1..100 %)   parar       # comentário";

    /// <summary>O texto do editor.</summary>
    [ObservableProperty] private string _texto = "";

    /// <summary>O resultado da última gravação (vazio antes de salvar).</summary>
    [ObservableProperty] private string _status = "";

    /// <summary>A cor do resultado: verde se gravou, vermelho se não compilou ou não gravou.</summary>
    [ObservableProperty] private IBrush _corStatus = Normal;

    /// <param name="projectDir">a pasta do projeto aberto agora</param>
    public ScriptsViewModel(Func<string> projectDir)
    {
        _projectDir = projectDir ?? throw new ArgumentNullException(nameof(projectDir));
        Load();
    }

    /// <summary>Lê o eventos.ps1s do projeto (sem ele, o modelo de um "quando inicio").</summary>
    public void Load()
    {
        string path = Path.Combine(_projectDir(), ScriptCompiler.FileName);
        Texto = File.Exists(path) ? File.ReadAllText(path) : "# eventos do jogo\nquando inicio\n";
    }

    [RelayCommand]
    private void Salvar() => Save(Texto);

    /// <summary>Compila; sem erro, grava o eventos.ps1s e o src/scripts_data.c. Devolve false (e mostra os erros) se não compila.</summary>
    public bool Save(string text)
    {
        CompiledScript s = ScriptCompiler.Compile(text);
        if (!s.Ok)
        {
            Status = "✖ " + string.Join("  ·  ", s.Errors.Take(6));
            CorStatus = Ruim;
            return false;
        }
        try
        {
            File.WriteAllText(Path.Combine(_projectDir(), ScriptCompiler.FileName), text);
            ScriptCompiler.BuildProject(_projectDir());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "✖ " + ex.Message;
            return false;
        }
        Status = $"✔ {s.Handlers.Count} 'quando', {s.Code.Length} bytes de bytecode. Salvo (o F5 leva para o jogo).";
        CorStatus = Bom;
        if (Texto != text) Texto = text;
        return true;
    }
}
