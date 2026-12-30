using Ps1Engine.Core.Filme3d;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>O que o Studio fez com o pacote recebido: o tipo, as mensagens para o registro e os filmes criados.</summary>
public sealed record RotaResultado(string Tipo, List<string> Mensagens, List<string> Filmes, List<string> Problemas);

/// <summary>
/// O roteamento do pacote do celular pelo tipo do manifesto (item 57; o app escolhe na abertura): o <b>Filme 3D</b> vai
/// sozinho para a aba 🎬 Filme 3D (cada tomada .PSMOV3D vira um filme do <c>filme3d.json</c>, pela mesma importação da
/// aba); o <b>Modelo 3D</b> fica na lista de capturas para gerar o personagem (o jeito 1 pede a fotogrametria,
/// <see cref="ModeloExato"/>; o jeito 2 serve aos dois caminhos: o 📐 exato e o 🧍 pela silhueta).
/// </summary>
public static class RotaCaptura
{
    public static RotaResultado Rotear(string projectDir, string pastaSessao, ManifestoCaptura m)
    {
        var msgs = new List<string>();
        var filmes = new List<string>();
        var problemas = new List<string>();
        // (05/11/2026) as fotos e os vídeos livres do app (a traseira ou a selfie, na qualidade máxima)
        int videos = m.Arquivos.Count(a => a.Caminho.StartsWith("videos/", StringComparison.Ordinal) && a.Caminho.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase));
        int fotosLivres = m.Arquivos.Count(a => a.Caminho.StartsWith("fotogrametria/fotos/", StringComparison.Ordinal));
        if (videos > 0)
            msgs.Add(m.Tipo == ManifestoCaptura.TipoFilme3d
                ? $"🎥 {videos} vídeo(s) livre(s) em videos/: o movimento sai pela 📷 Captura (vídeo → clipe pelo MediaPipe), e o vídeo do ator serve à montagem."
                : $"🎥 {videos} vídeo(s) livre(s) em videos/: vira(m) uma sessão de fotos pelo \"python tools/captura_pc/webcam_modelo.py --video <vídeo> --saida <pasta>\" ou pelo ps1cli ps2 modelo-exato --video.");
        if (m.Tipo == ManifestoCaptura.TipoFilme3d)
        {
            var tomadas = m.Arquivos.Select(a => a.Caminho).Where(c => c.EndsWith(".psmov3d", StringComparison.OrdinalIgnoreCase))
                .Select(c => Path.Combine(pastaSessao, c.Replace('/', Path.DirectorySeparatorChar))).Where(File.Exists).ToList();
            if (tomadas.Count == 0 && (videos > 0 || fotosLivres > 0))
                return new RotaResultado(m.Tipo, msgs, filmes, problemas); // só a captura livre: nada para a aba 🎬 Filme 3D
            if (tomadas.Count == 0)
            {
                problemas.Add("o pacote do Filme 3D não trouxe nenhuma tomada .psmov3d");
                return new RotaResultado(m.Tipo, msgs, filmes, problemas);
            }
            Filme3dArquivo arq = Filme3dArquivo.Ler(projectDir);
            foreach (string t in tomadas)
            {
                try
                {
                    Filme3dDef f = arq.Importar(projectDir, t);
                    filmes.Add(f.Nome);
                }
                catch (Exception e) when (e is InvalidDataException or IOException or EndOfStreamException)
                {
                    problemas.Add($"{Path.GetFileName(t)}: {e.Message}");
                }
            }
            if (filmes.Count > 0) arq.Salvar(projectDir);
            msgs.Add($"🎬 Filme 3D: {filmes.Count} tomada(s) foram para a aba 🎬 Filme 3D ({string.Join(", ", filmes)}). Lá, escolha o personagem, a posição na sala, o flash e exporte.");
            return new RotaResultado(m.Tipo, msgs, filmes, problemas);
        }
        if (fotosLivres > 0 && File.Exists(Path.Combine(pastaSessao, "fotogrametria", "poses.json")) && m.Arquivos.All(a => !a.Caminho.EndsWith(".d16", StringComparison.Ordinal)))
            msgs.Add($"📷 {fotosLivres} foto(s) livre(s) (a traseira ou a selfie, sem o ARCore): escolha a sessão e clique em 📐 Modelo 3D exato (a fotogrametria recorta a pessoa e acerta a escala pela altura dela).");
        else if (m.Jeito == "volta")
            msgs.Add("🧍 Modelo 3D (jeito 1, em volta): escolha a sessão na lista e clique em 📐 Modelo 3D exato (a fotogrametria pelo COLMAP e pelo OpenMVS).");
        else
            msgs.Add("🧍 Modelo 3D (jeito 2, tripé): escolha a sessão na lista e clique em 📐 Modelo 3D exato (a fotogrametria) ou em 🧍 Gerar personagem (pela silhueta).");
        return new RotaResultado(m.Tipo, msgs, filmes, problemas);
    }
}
