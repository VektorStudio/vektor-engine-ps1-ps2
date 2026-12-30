using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// A aba 🎬 Diretor do PS2 (o par do Game Director do PS1): os créditos (<see cref="Ps2Diretor"/>: as linhas, a velocidade,
/// a música e os avisos, no creditos.json, e a function Lua que os chama) e o menu antes do jogo (o
/// <see cref="Ps2ProjetoInfo.Menu"/> e o nome do jogo na tela de título, no ps2projeto.json). Tudo vale no próximo Compilar.
/// </summary>
public sealed partial class Ps2DiretorViewModel : ObservableObject
{
    /// <summary>O item da lista de músicas que quer dizer "nenhuma" (a música de agora continua).</summary>
    public const string SemMusica = "(a música de agora continua)";

    /// <summary>
    /// Os textos do menu e da pausa que estão fixos no C da engine (fluxo.c e mundo.c): o Studio não os muda. O nome do jogo
    /// na tela de título é o único texto que vem do projeto.
    /// </summary>
    public static IReadOnlyList<string> TextosFixos { get; } =
    [
        "Título: \"APERTE START\" (piscando)",
        "Menu: \"COMECAR\", \"CONTINUAR\", \"JOGAR ONLINE / MULTIPLAYER\" (só no jogo com o online) e \"OPCOES\"",
        "Opções: MUSICA, EFEITOS, VIBRACAO, TELA (DA TV, 16:9, 4:3), POSICAO X, POSICAO Y, BRILHO, DIFICULDADE (FACIL, NORMAL, DIFICIL), LEGENDAS, IDIOMA, SOM (ESTEREO, MONO), TEXTO (LENTO, NORMAL, RAPIDO), MIRA AUTO, CONFIRMAR (X, BOLA), PAUSA SEM CONTROLE e VOLTAR",
        "Carregando: \"CARREGANDO\" com a barra e a porcentagem",
        "Pausa: \"PAUSA\", \"Start: continuar\" e \"Triângulo: modo foto\"",
        "No script (não aqui): ps2.pausa(false) tira a pausa do Start, ps2.pausa_item(n) põe um modelo girando na pausa e ps2.modo_foto(false) tira o modo foto.",
    ];

    /// <summary>A pasta do projeto de PS2.</summary>
    public string Pasta { get; }

    /// <summary>As faixas de música do projeto, com <see cref="SemMusica"/> em primeiro.</summary>
    public ObservableCollection<string> Musicas { get; } = [SemMusica];

    [ObservableProperty] private string _linhasTexto = "";
    [ObservableProperty] private int _velocidade = 1;
    [ObservableProperty] private int _musicaIndex;
    [ObservableProperty] private bool _avisos;
    [ObservableProperty] private string _exemploLua = "";
    [ObservableProperty] private string _problemas = "";
    [ObservableProperty] private bool _temFuncao;
    [ObservableProperty] private bool _menu;
    [ObservableProperty] private string _nomeDoJogo = "";
    [ObservableProperty] private string _status = "";

    private bool _lendo;

    public Ps2DiretorViewModel(string pasta) => Pasta = pasta;

    /// <summary>A menor e a maior velocidade (para o controle da tela).</summary>
    public static decimal VelocidadeMin { get; } = Ps2Diretor.VelocidadeMin;

    public static decimal VelocidadeMax { get; } = Ps2Diretor.VelocidadeMax;

    /// <summary>Os créditos como estão na tela.</summary>
    public Ps2Creditos Creditos => new()
    {
        Linhas = [.. LinhasTexto.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')],
        Velocidade = Velocidade,
        Musica = MusicaIndex > 0 && MusicaIndex < Musicas.Count ? Musicas[MusicaIndex] : "",
        Avisos = Avisos,
    };

    /// <summary>Lê o creditos.json, as faixas de música e o ps2projeto.json (a aba chama ao abrir).</summary>
    public void Ler()
    {
        _lendo = true;
        try
        {
            Musicas.Clear();
            Musicas.Add(SemMusica);
            foreach (string f in Ps2Diretor.Faixas(Pasta)) Musicas.Add(f);
            Ps2Creditos c = Ps2Diretor.Ler(Pasta);
            LinhasTexto = string.Join("\n", c.Linhas);
            Velocidade = Math.Clamp(c.Velocidade, Ps2Diretor.VelocidadeMin, Ps2Diretor.VelocidadeMax);
            int i = string.IsNullOrEmpty(c.Musica) ? 0 : Musicas.IndexOf(c.Musica);
            MusicaIndex = Math.Max(0, i);
            Avisos = c.Avisos;
            Ps2ProjetoInfo? info = Ps2Projeto.Info(Pasta);
            Menu = info?.Menu ?? false;
            NomeDoJogo = info?.Nome ?? "";
            Status = i < 0 ? $"⚠ A música \"{c.Musica}\" do creditos.json não está mais em {Ps2Musica.PastaMusica}; escolha outra." : "";
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Status = "✖ Não deu para ler o projeto: " + e.Message;
        }
        finally
        {
            _lendo = false;
        }
        Atualizar();
    }

    /// <summary>
    /// Como o nome aparece na tela de título: o build (Ps2Icone) passa para maiúsculas, tira aspas e barras e corta em 32
    /// letras; vazio = o nome da pasta.
    /// </summary>
    public string TituloNaTela => "Na tela: " + Ps2Icone.TituloC(NomeDoJogo.Trim().Length > 0 ? NomeDoJogo : Path.GetFileName(Path.GetFullPath(Pasta)));

    partial void OnNomeDoJogoChanged(string value) => OnPropertyChanged(nameof(TituloNaTela));

    partial void OnLinhasTextoChanged(string value) => Atualizar();

    partial void OnVelocidadeChanged(int value) => Atualizar();

    partial void OnMusicaIndexChanged(int value) => Atualizar();

    partial void OnAvisosChanged(bool value) => Atualizar();

    private void Atualizar()
    {
        if (_lendo) return;
        Ps2Creditos c = Creditos;
        ExemploLua = Ps2Diretor.Lua(c);
        try
        {
            List<string> p = Ps2Diretor.Problemas(Pasta, c);
            Problemas = p.Count == 0 ? $"✔ {c.Linhas.Count} linha(s); cabe no PS2." : "⚠ " + string.Join("\n⚠ ", p);
            TemFuncao = Ps2Diretor.TemFuncao(Pasta);
        }
        catch (IOException e)
        {
            Problemas = "✖ " + e.Message;
        }
    }

    /// <summary>Grava os créditos no creditos.json.</summary>
    [RelayCommand]
    public void GravarCreditos()
    {
        Ps2Creditos c = Creditos;
        try
        {
            List<string> p = Ps2Diretor.Problemas(Pasta, c);
            if (p.Count > 0)
            {
                Status = "✖ Não gravei: " + string.Join(" ", p);
                return;
            }
            Ps2Diretor.Gravar(Pasta, c);
            Atualizar();
            Status = TemFuncao
                ? $"✔ Créditos gravados no {Ps2Diretor.Arquivo}. O jogo leva as linhas da function {Ps2Diretor.Funcao} do {Ps2Diretor.Script}, que já existe: troque as linhas nela (copie o trecho) para valerem no próximo Compilar."
                : $"✔ Créditos gravados no {Ps2Diretor.Arquivo}. Falta pôr a function no script (botão Acrescentar no jogo.lua) e chamar {Ps2Diretor.Funcao}(); aí vale no próximo Compilar.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = "✖ Não deu para gravar: " + e.Message;
        }
    }

    /// <summary>Acrescenta a function no fim do scripts/jogo.lua, só se ela ainda não existe.</summary>
    [RelayCommand]
    public void AcrescentarNoScript()
    {
        try
        {
            bool ok = Ps2Diretor.Acrescentar(Pasta, Creditos);
            Atualizar();
            Status = ok
                ? $"✔ A function {Ps2Diretor.Funcao}() entrou no fim do {Ps2Diretor.Script}. Chame-a no fim do jogo; vale no próximo Compilar."
                : $"O {Ps2Diretor.Script} já tem a function {Ps2Diretor.Funcao}(): nada mudou. Para trocar as linhas, edite a function ou apague-a e acrescente de novo.";
        }
        catch (FileNotFoundException)
        {
            Status = $"✖ O projeto não tem {Ps2Diretor.Script}: crie o script primeiro (aba de código).";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = "✖ Não deu para mudar o script: " + e.Message;
        }
    }

    /// <summary>Grava o menu ligado ou desligado e o nome do jogo no ps2projeto.json (os outros campos ficam como estão).</summary>
    [RelayCommand]
    public void GravarMenu()
    {
        try
        {
            Ps2ProjetoInfo? info = Ps2Projeto.Info(Pasta);
            if (info == null)
            {
                Status = $"✖ Não é um projeto de PS2 (falta o {Ps2ProjetoInfo.FileName}).";
                return;
            }
            info.Menu = Menu;
            info.Nome = NomeDoJogo.Trim();
            Ps2Projeto.Salvar(Pasta, info);
            Status = (Menu ? "✔ Menu ligado (título, Começar/Continuar e opções antes do jogo)" : "✔ Menu desligado (o jogo começa direto)")
                     + (info.Nome.Length > 0 ? $", título \"{info.Nome}\"" : ", título: o nome da pasta")
                     + ". Vale no próximo Compilar.";
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Status = "✖ Não deu para gravar o ps2projeto.json: " + e.Message;
        }
    }
}
