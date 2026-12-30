namespace Ps1Engine.Core.Ps2;

/// <summary>
/// As combinações das opções de compilação do ps2projeto.json que a engine não aceita (08/11/2026, reescrito na DT-452).
/// O <see cref="Ps2Projeto"/> recusa o build com os <see cref="Erros"/>; a janela do PS2 mostra os mesmos textos assim que
/// a escolha muda, sem esperar o 🔨 Compilar. Os <see cref="Avisos"/> não param o build: dizem o que não terá efeito.
/// Os valores chegam como no arquivo ("vu1", "16", "vu1recorte"...); valor que não existe é outro erro, do próprio build.
/// </summary>
public static class Ps2Opcoes
{
    public static List<string> Erros(string desenho, string tela, string recorte, string skinNaBorda, int pacoteKb)
    {
        var erros = new List<string>();
        if (tela == "16" && desenho == "ps2gl")
            erros.Add("ps2projeto.json: a tela de 16 bits não vale com o desenho ps2gl (ele cuida da tela dele); use vu1 ou ee.");
        if (recorte == "vu1" && desenho != "vu1")
            erros.Add("ps2projeto.json: o recorte \"vu1\" é do desenho vu1.");
        if (skinNaBorda != "ee" && desenho != "vu1")
            erros.Add($"ps2projeto.json: o \"skinNaBorda\": \"{skinNaBorda}\" é do desenho vu1.");
        if (pacoteKb != 0 && pacoteKb < Ps2ProjetoInfo.PacoteKbMinimo)
            erros.Add($"ps2projeto.json: \"pacoteKb\": {pacoteKb} é pouco: fica abaixo do mínimo da engine ({Ps2ProjetoInfo.PacoteKbMinimo} KB); use 0 (o pior caso da engine) ou {Ps2ProjetoInfo.PacoteKbMinimo} ou mais (o PACOTEPICO do registro mostra o pico do jogo).");
        return erros;
    }

    /// <summary>O que não terá efeito (o build segue). <paramref name="lembrarDisco"/>: inclui o aviso de que o ps2gl não vai para a ISO.</summary>
    public static List<string> Avisos(string desenho, string modoVideo, bool lembrarDisco)
    {
        var avisos = new List<string>();
        if (desenho != "ps2gl") return avisos;
        if (modoVideo != "480i")
            avisos.Add($"O modo de vídeo \"{modoVideo}\" não vale no desenho ps2gl (ele cuida do GS); a escolha fica sem efeito.");
        if (lembrarDisco) avisos.Add(Ps2glForaDoDisco);
        return avisos;
    }

    /// <summary>Também a mensagem com que o build da ISO recusa o desenho ps2gl.</summary>
    public const string Ps2glForaDoDisco = "O desenho ps2gl (LGPL-2.1) não vai para o disco do jogo: no ELF do disco ele fica junto do jogo num arquivo só, e a licença pede que quem tem o jogo possa trocar a biblioteca. Para a ISO, use o desenho vu1 ou ee (a aba ⚙ Projeto).";
}
