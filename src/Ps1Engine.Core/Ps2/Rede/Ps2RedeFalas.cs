using Ps1Engine.Core.Producao;

namespace Ps1Engine.Core.Ps2.Rede;

/// <summary>
/// As falas gravadas da roda de frases do lobby do PS2 (DT-163). A roda tem 8 frases fixas (as mesmas do
/// <c>g_LobbyFrases</c> do <c>lobby.c</c>, na mesma ordem); quando a frase n chega de outro jogador, o jogo toca a voz
/// <c>VOZ/RODA&lt;n&gt;.VAG</c> do disco pelo <c>voz.c</c> (o fluxo das falas longas), se o arquivo existe. O Studio grava
/// as 8 com a voz da IA local (o Kokoro, a mesma da Produção IA) em <c>disco/VOZ</c> do projeto, que vai para o disco
/// como está. O jogo pode trocar o prefixo ou desligar: <c>ps2.online_falas</c>.
/// </summary>
public static class Ps2RedeFalas
{
    /// <summary>O texto que aparece na tela (o do <c>lobby.c</c>) e o que a voz fala, na ordem da roda.</summary>
    public static readonly (string Tela, string Fala)[] Frases =
    [
        ("OLA!", "Olá!"), ("VAMOS!", "Vamos!"), ("ESPERA!", "Espera!"), ("PRONTO!", "Pronto!"),
        ("OBRIGADO!", "Obrigado!"), ("CUIDADO!", "Cuidado!"), ("BOA!", "Boa!"), ("TCHAU!", "Tchau!"),
    ];

    /// <summary>A pasta das falas no projeto (o que está em <c>disco/</c> vai para o disco como está).</summary>
    public static string Pasta(string projectDir) => Path.Combine(projectDir, "disco", "VOZ");

    /// <summary>O arquivo da frase n (1 a 8) no projeto: <c>disco/VOZ/RODA&lt;n&gt;.VAG</c>.</summary>
    public static string Arquivo(string projectDir, int n) => Path.Combine(Pasta(projectDir), $"RODA{n}.VAG");

    /// <summary>Quantas das 8 falas o projeto já tem.</summary>
    public static int Quantas(string projectDir) => Enumerable.Range(1, Frases.Length).Count(n => File.Exists(Arquivo(projectDir, n)));

    /// <summary>
    /// Grava as 8 falas pela voz da IA (o Kokoro, pelo orquestrador da Produção IA do projeto): cada uma em VAG mono na
    /// taxa do PS2 (24000 Hz, a do mixer da voz), com o nome RODA&lt;n&gt; no cabeçalho. Os WAV ficam em
    /// <c>cache/falas_roda</c> (fora do disco). Devolve os arquivos gravados.
    /// </summary>
    public static async Task<List<string>> GerarAsync(IaOrquestrador ia, string voz, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ia);
        if (!ia.Perfil.EhPs2) throw new IaException("As falas da roda do lobby são do jogo online do PS2.");
        string trabalho = Path.Combine(ia.ProjectDir, "cache", "falas_roda");
        Directory.CreateDirectory(trabalho);
        var pedidos = Frases.Select((f, i) => ($"roda{i + 1}", f.Fala)).ToList();
        var vozes = await ia.FalasSoltasAsync(pedidos, string.IsNullOrWhiteSpace(voz) ? "pf_dora" : voz, trabalho, ct).ConfigureAwait(false);
        Directory.CreateDirectory(Pasta(ia.ProjectDir));
        var gravados = new List<string>();
        for (int i = 0; i < vozes.Count; i++)
        {
            string arq = Arquivo(ia.ProjectDir, i + 1);
            File.WriteAllBytes(arq, vozes[i].Vag);
            File.WriteAllBytes(Path.Combine(trabalho, $"roda{i + 1}.wav"), IaPosProcesso.ToWav(vozes[i].Pcm, ia.Perfil.TaxaAudio));
            gravados.Add(arq);
        }
        return gravados;
    }
}
