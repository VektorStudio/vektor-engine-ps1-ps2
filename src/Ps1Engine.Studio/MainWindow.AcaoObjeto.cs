using System.Numerics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Ps1Engine.Core.Fonts;
using Ps1Engine.Core.Input;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

/// <summary>
/// O painel 🎯 Ação do objeto na aba do Viewport (<see cref="AcaoObjetoPanel"/>): clicar no modelo e dizer o que ele faz no jogo.
/// Cada método devolve o problema (null = feito), para o painel mostrar e os testes conferirem.
/// </summary>
public partial class MainWindow
{
    private AcaoObjetoPanel? _acaoObjeto;

    internal AcaoObjetoPanel AbrirAcaoObjeto()
    {
        _acaoObjeto ??= new AcaoObjetoPanel(this);
        if (VpAmbientacao != null) VpAmbientacao.Content = _acaoObjeto;
        if (VpAmbientacaoGrupo != null) VpAmbientacaoGrupo.IsVisible = true;
        if (VpAmbientacaoTitulo != null) VpAmbientacaoTitulo.Text = "🎯 Ação do objeto";
        _acaoObjeto.Recarregar();
        return _acaoObjeto;
    }

    private void OnAcaoObjetoClick(object? sender, RoutedEventArgs e)
    {
        if (ViewportRoom == null)
        {
            UpdateStatus("🎯 Ação do objeto: escolha uma sala no alto do Viewport.");
            return;
        }
        AbrirAcaoObjeto();
    }

    internal string? NomeDoObjetoAtivo => Scene.Active is { Kind: not ObjectKind.Camera } a ? a.Name : null;

    internal IReadOnlyList<(uint Id, string Nome)> SalasParaPorta =>
        [.. _roomNodes.Where(n => n.Id != ViewportRoom?.Id).Select(n => (n.Id, n.Name))];

    internal static List<string> EstilosDeTexto() => [.. FontsFile.Load(ProjectContext.ProjectDir).Styles.Select(s => s.Name)];

    internal static List<string> TexturasDoProjeto() =>
        [.. Ps1Engine.Core.Textures.TextureLibrary.Scan(ProjectContext.ProjectDir).Select(t => t.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    internal IEnumerable<WorldInteractionDef> TodasAsInteracoes => _roomNodes.SelectMany(n => n.Interactions);

    internal byte ProximoItemLivre() => AcoesObjeto.ItemLivre(TodasAsInteracoes);

    /// <summary>A caixa do objeto ativo, ou a mensagem do que falta.</summary>
    private string? ConferirAtivo(out SceneObject? a, out RoomGraphNode? sala, out (float[] Min, float[] Max) area)
    {
        (a, sala, area) = (Scene.Active, ViewportRoom, ([], []));
        if (sala == null) return "Escolha uma sala no alto do Viewport.";
        if (a == null || a.Kind == ObjectKind.Camera) return "Clique num modelo da cena primeiro.";
        if (BoundsOf([a]) is not { } b) return "Esse objeto não tem malha.";
        area = AcoesObjeto.Area(b.Min, b.Max);
        return null;
    }

    private string? PorInteracao(RoomGraphNode sala, WorldInteractionDef it)
    {
        List<string> p = it.Validate();
        if (p.Count > 0) return string.Join("; ", p) + ".";
        if (sala.Interactions.Count >= WorldInteractionDef.MaxPerRoom) return $"A sala já tem {WorldInteractionDef.MaxPerRoom} interações (o máximo).";
        sala.Interactions.Add(it);
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        return null;
    }

    internal string? AcaoMensagem(IReadOnlyList<string> linhas, string estilo)
    {
        if (ConferirAtivo(out _, out RoomGraphNode? sala, out var area) is { } erro) return erro;
        List<string> texto = [.. linhas.Where(l => !string.IsNullOrWhiteSpace(l))];
        if (texto.Count == 0) return "Escreva a mensagem.";
        return PorInteracao(sala!, new WorldInteractionDef { Kind = InteractionKind.Mensagem, Min = area.Min, Max = area.Max, Lines = texto, Estilo = estilo });
    }

    internal string? AcaoItem(string nome, byte numero, IReadOnlyList<string>? falaTexto = null, int falaTimbre = 0, string? falaAudio = null)
    {
        if (ConferirAtivo(out SceneObject? a, out RoomGraphNode? sala, out var area) is { } erro) return erro;
        if (TodasAsInteracoes.Any(i => i.Kind == InteractionKind.Item && i.ItemId == numero)) return $"O item {numero} já existe em outro objeto.";
        // o número que um cadeado libera é escondido: um item com ele abriria a porta sem as chaves
        if (TodasAsInteracoes.Any(i => i.Kind == InteractionKind.Cadeado && i.Libera == numero)) return $"O número {numero} é o que um cadeado libera: use outro.";
        if (a!.Kind != ObjectKind.Entity) Scene.SetKind(a.Id, ObjectKind.Entity); // o cenário é assado e não some: o item tem de ser entidade
        string[] fala = [
            falaTexto is { Count: > 0 } ? falaTexto[0].Trim() : "",
            falaTexto is { Count: > 1 } ? falaTexto[1].Trim() : "",
            falaTexto is { Count: > 2 } ? falaTexto[2].Trim() : "",
        ];
        return PorInteracao(sala!, new WorldInteractionDef
        {
            Kind = InteractionKind.Item, Min = area.Min, Max = area.Max, Lines = [nome], ItemId = numero, ItemObject = a.Name,
            FalaTexto = fala, FalaTimbre = Math.Clamp(falaTimbre, 0, AcoesObjeto.TimbresVoz.Count - 1),
            FalaAudio = (falaAudio ?? "").Trim(),
        });
    }

    internal string? AcaoPorta(uint destino, float[] chegada, byte trancaItem, string textoTrancada, int graus, bool modeloGira)
    {
        if (ConferirAtivo(out SceneObject? a, out RoomGraphNode? sala, out var area) is { } erro) return erro;
        if (_roomNodes.All(n => n.Id != destino) || destino == sala!.Id) return "Escolha outra sala como destino.";
        if (chegada.Length != 3) return "A chegada são 3 números em metros.";
        if (modeloGira && a!.Kind != ObjectKind.Entity) Scene.SetKind(a.Id, ObjectKind.Entity); // só a entidade gira: o cenário é assado
        RoomGraphConnection? p = _roomConnections.FirstOrDefault(c => c.FromRoomId == sala.Id && c.ToRoomId == destino);
        if (p == null)
        {
            p = new RoomGraphConnection { FromRoomId = sala.Id, ToRoomId = destino };
            _roomConnections.Add(p);
        }
        p.TransitionType = 1; // a porta animada
        p.TriggerMin = area.Min;
        p.TriggerMax = area.Max;
        p.Spawn = chegada;
        p.RequiresItem = trancaItem;
        p.LockedText = textoTrancada;
        p.PortaObjeto = modeloGira ? a!.Name : string.Empty;
        p.PortaGraus = graus;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        return null;
    }

    /// <summary>O cadeado no modelo ativo. <paramref name="porta"/>: a sala de destino da porta que ele tranca (0 = nenhuma).</summary>
    internal string? AcaoCadeado(IReadOnlyList<byte> chaves, bool gasta, byte flag, string cena, string falta, string abriu, uint porta)
    {
        if (ConferirAtivo(out _, out RoomGraphNode? sala, out var area) is { } erro) return erro;
        byte libera = AcoesObjeto.ItemLivre(TodasAsInteracoes.Append(new WorldInteractionDef { Kind = InteractionKind.Cadeado, Chaves = [.. chaves] }));
        if (libera == 0) return $"O jogo já usa os {WorldInteractionDef.MaxItemId} números de item.";
        RoomGraphConnection? p = null;
        if (porta != 0)
        {
            p = _roomConnections.FirstOrDefault(c => c.FromRoomId == sala!.Id && c.ToRoomId == porta);
            if (p == null) return $"Esta sala não tem porta para a sala {porta}: crie a porta antes.";
        }
        string? r = PorInteracao(sala!, new WorldInteractionDef
        {
            Kind = InteractionKind.Cadeado, Min = area.Min, Max = area.Max, Lines = ["CADEADO"], Chaves = [.. chaves], Libera = libera, GastaChaves = gasta,
            LigaFlag = flag, CenaId = cena, TextoFalta = falta, TextoAbriu = abriu,
        });
        if (r != null || p == null) return r;
        p.RequiresItem = libera;
        p.LockedText = falta;
        SaveRoomGraphsCache();
        return null;
    }

    /// <summary>A travessia (o gancho) a partir do modelo ativo. <paramref name="salaDestino"/>: 0 = esta sala.</summary>
    internal string? AcaoTravessia(string nome, float[] destino, uint salaDestino, float arco, int quadros)
    {
        if (ConferirAtivo(out _, out RoomGraphNode? sala, out var area) is { } erro) return erro;
        if (salaDestino != 0 && _roomNodes.All(n => n.Id != salaDestino)) return $"A sala {salaDestino} não existe.";
        return PorInteracao(sala!, new WorldInteractionDef
        {
            Kind = InteractionKind.Travessia, Min = area.Min, Max = area.Max, Lines = [string.IsNullOrWhiteSpace(nome) ? "GANCHO" : nome],
            Destino = destino, SalaDestino = salaDestino == sala!.Id ? 0 : salaDestino, Arco = arco, Quadros = quadros,
        });
    }

    /// <summary>Fala do personagem (texto + timbre/áudio) ao entrar numa área ou ao interagir com o modelo.</summary>
    internal string? AcaoFalaCena(IReadOnlyList<string> linhas, int timbre, string audio, bool aoEntrar, bool umaVez, byte ligaFlag, string cenaId)
    {
        if (ConferirAtivo(out _, out RoomGraphNode? sala, out var area) is { } erro) return erro;
        string[] texto = [
            linhas.Count > 0 ? linhas[0].Trim() : "",
            linhas.Count > 1 ? linhas[1].Trim() : "",
            linhas.Count > 2 ? linhas[2].Trim() : "",
        ];
        string preview = texto.FirstOrDefault(l => l.Length > 0) ?? (audio.Trim().Length > 0 ? audio.Trim() : "FALA");
        if (preview.Length > 34) preview = preview[..34];
        return PorInteracao(sala!, new WorldInteractionDef
        {
            Kind = InteractionKind.FalaCena, Min = area.Min, Max = area.Max, Lines = [preview],
            FalaTexto = texto, FalaTimbre = Math.Clamp(timbre, 0, AcoesObjeto.TimbresVoz.Count - 1),
            FalaAudio = audio.Trim(), FalaAoEntrar = aoEntrar, FalaUmaVez = umaVez,
            LigaFlag = ligaFlag, CenaId = cenaId.Trim(),
        });
    }

    /// <summary>Puzzle interativo (7 tipos) no modelo ativo.</summary>
    internal string? AcaoEnigma(int tipo, string titulo, string dados, string dica, byte recompensaItem, byte ligaFlag, string cenaId, string falaAoResolver, int timbre, string audio, string textura = "")
    {
        if (ConferirAtivo(out _, out RoomGraphNode? sala, out var area) is { } erro) return erro;
        string tit = titulo.Trim();
        string lineLabel = tit.Length > 34 ? tit[..34] : (tit.Length > 0 ? tit : "ENIGMA");
        return PorInteracao(sala!, new WorldInteractionDef
        {
            Kind = InteractionKind.Enigma, Min = area.Min, Max = area.Max, Lines = [lineLabel],
            EnigmaTipo = tipo, EnigmaTitulo = tit, EnigmaDados = dados.Trim(), EnigmaDica = dica.Trim(),
            EnigmaRecompensaItem = recompensaItem, LigaFlag = ligaFlag, CenaId = cenaId.Trim(),
            EnigmaTextura = textura.Trim(),
            FalaTexto = [falaAoResolver.Trim(), "", ""],
            FalaTimbre = Math.Clamp(timbre, 0, AcoesObjeto.TimbresVoz.Count - 1),
            FalaAudio = audio.Trim(),
        });
    }

    /// <summary>O pé do modelo ativo em metros, para usar como destino do voo (no PS1, Y para baixo: o pé é o maior Y).</summary>
    internal float[]? PeDoObjetoAtivo() =>
        Scene.Active is { } a && BoundsOf([a]) is { } b ? [(b.Min.X + b.Max.X) / 2, b.Max.Y, (b.Min.Z + b.Max.Z) / 2] : null;

    /// <summary>Muda a origem do modelo para a borda dele: é em volta dela que a porta gira. Um passo de desfazer.</summary>
    internal string? OrigemNaDobradica()
    {
        if (ConferirAtivo(out SceneObject? a, out _, out _) is { } erro) return erro;
        if (a!.Mesh.Positions.Count == 0) return "Esse objeto não tem malha.";
        Scene.Checkpoint("Origem na dobradiça");
        var (malha, deslocamento) = AcoesObjeto.DobradicaLocal(a.Mesh);
        Matrix4x4 m = Scene.WorldMatrix(a);
        m.Translation = Vector3.Zero;
        a.Position += Vector3.Transform(deslocamento, m);
        a.Mesh = malha;
        Scene.NotifyChanged();
        return null;
    }

    /// <summary>O botão de "Interagir"; quem já usava esse botão fica com o antigo.</summary>
    internal static string? BotaoDeInteragir(string botao)
    {
        ControlsFile f = ControlsFile.LoadOrDefaults(ProjectContext.ProjectDir);
        AcoesObjeto.InteragirCom(f, botao);
        var (erros, _) = GameControls.Check(f);
        if (erros.Count > 0) return string.Join("; ", erros);
        f.Save(ProjectContext.ProjectDir);
        return null;
    }

    internal static string BotaoDeInteragirAtual() =>
        string.Join("+", ControlsFile.LoadOrDefaults(ProjectContext.ProjectDir).Bindings.GetValueOrDefault("INTERAGIR") ?? []);

    /// <summary>O que já está na sala, para a lista de tirar.</summary>
    internal List<ItemDaSala> AcoesDaSala()
    {
        var l = new List<ItemDaSala>();
        if (ViewportRoom is not { } r) return l;
        foreach (WorldInteractionDef i in r.Interactions.ToList())
        {
            string desc = i.Kind switch
            {
                InteractionKind.Enigma => $"Enigma ({(i.EnigmaTipo >= 0 && i.EnigmaTipo < AcoesObjeto.EnigmaModelos.Count ? AcoesObjeto.EnigmaModelos[i.EnigmaTipo].Id : "?") }): {i.EnigmaTitulo}",
                InteractionKind.FalaCena => $"Fala {(i.FalaAoEntrar ? "(área)" : "(interagir)")}: {i.Lines.FirstOrDefault()}",
                _ => $"{i.Kind}: {i.Lines.FirstOrDefault()}",
            };
            l.Add(new ItemDaSala(desc, () =>
            {
                r.Interactions.Remove(i);
                // sem o cadeado, ninguém mais dá o item que a porta pedia: ela volta a abrir, em vez de ficar trancada para sempre
                if (i.Kind == InteractionKind.Cadeado)
                {
                    foreach (RoomGraphConnection c in _roomConnections.Where(c => c.RequiresItem == i.Libera)) c.RequiresItem = 0;
                }
                SaveRoomGraphsCache();
                RefreshRoomPanel();
            }));
        }
        foreach (RoomGraphConnection p in _roomConnections.Where(c => c.FromRoomId == r.Id && c.PortaObjeto.Length > 0).ToList())
        {
            l.Add(new ItemDaSala($"Modelo '{p.PortaObjeto}' girando na porta para a sala {p.ToRoomId}", () =>
            {
                // só solta o modelo: a ligação entre as salas continua, e quem a apaga é o Grafo de Salas
                p.PortaObjeto = string.Empty;
                SaveRoomGraphsCache();
                RefreshRoomPanel();
            }));
        }
        return l;
    }

    internal void AbrirFontes()
    {
        AbrirAba(this.FindControl<TabItem>("FontTab"));
    }
}
