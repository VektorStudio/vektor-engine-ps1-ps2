using System.Buffers.Binary;
using System.Text;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Cutscenes;
using Ps1Engine.Core.Producao;

namespace Ps1Engine.Core.Audio;

public sealed record ResultadoDublagemCutscene(
    string SoundId,
    string VagPath,
    string WavPath,
    byte[] LipSyncTabela,
    TextClip Legenda,
    SoundCue CueSom,
    double DuracaoSegundos);

/// <summary>
/// Pipeline de 1 clique: aplica efeito de voz (<see cref="EfeitosVoz"/>), grava WAV + VAG PS1, calcula
/// lip-sync (<see cref="LipSync"/>), registra a fala em <c>assets/ia/&lt;falante&gt;/objeto.json</c> (lida pelo
/// <see cref="GameSounds.FalasIa"/>) e devolve a legenda e o disparo de som prontos para a cutscene.
/// </summary>
public static class DublagemCutscene
{
    public const int TaxaPs1Fala = 11025;

    public static byte[] EscreverWavMono(short[] pcm, int taxa)
    {
        int dataBytes = pcm.Length * 2;
        var buf = new byte[44 + dataBytes];
        "RIFF"u8.CopyTo(buf);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(4), 36 + dataBytes);
        "WAVEfmt "u8.CopyTo(buf.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(24), taxa);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(28), taxa * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(32), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(34), 16);
        "data"u8.CopyTo(buf.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(40), dataBytes);
        for (int i = 0; i < pcm.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(buf.AsSpan(44 + i * 2), pcm[i]);
        return buf;
    }

    private static string PastaSegura(string falante)
    {
        var sb = new StringBuilder();
        foreach (char c in falante.Trim())
        {
            if (char.IsLetterOrDigit(c) || c == '_') sb.Append(char.ToLowerInvariant(c));
        }
        return sb.Length > 0 ? "dub_" + sb : "dub_ator";
    }

    public static ResultadoDublagemCutscene Processar(
        string projectDir,
        short[] pcmEntrada,
        int taxaEntrada,
        string presetVozId,
        string falante,
        string textoLegenda,
        float tempoInicioSegundos = 0f,
        CutsceneDef? cutscene = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        ArgumentNullException.ThrowIfNull(pcmEntrada);
        if (taxaEntrada <= 0) taxaEntrada = 22050;
        if (string.IsNullOrWhiteSpace(falante)) falante = "Personagem";
        if (string.IsNullOrWhiteSpace(textoLegenda)) textoLegenda = "...";

        PresetVoz preset = EfeitosVoz.BuscarPreset(presetVozId) ?? EfeitosVoz.Presets[0];
        short[] processado = EfeitosVoz.Aplicar(pcmEntrada, taxaEntrada, preset.Config);
        short[] ps1Pcm = taxaEntrada == TaxaPs1Fala
            ? processado
            : GameSounds.Resample(processado, (uint)taxaEntrada, TaxaPs1Fala);

        double dur = Math.Max(0.5, ps1Pcm.Length / (double)TaxaPs1Fala);
        byte[] lips = LipSync.Tabela(ps1Pcm, TaxaPs1Fala);

        string pastaObj = Path.Combine(projectDir, "assets", "ia", PastaSegura(falante));
        Directory.CreateDirectory(pastaObj);
        string objJson = Path.Combine(pastaObj, IaObjeto.FileName);
        IaObjeto obj = File.Exists(objJson)
            ? IaObjeto.Load(pastaObj)
            : new IaObjeto { Nome = falante.Trim(), Pasta = Path.GetFileName(pastaObj), Voz = preset.Id };

        int idx = obj.Falas.Count + 1;
        string falaTag = $"cut_{idx:00}";
        string wavFile = $"{falaTag}.wav";
        string vagFile = $"{falaTag}.vag";
        string wavPath = Path.Combine(pastaObj, wavFile);
        string vagPath = Path.Combine(pastaObj, vagFile);

        File.WriteAllBytes(wavPath, EscreverWavMono(ps1Pcm, TaxaPs1Fala));
        byte[] vagBytes = VagAdpcmEncoder.Encode(ps1Pcm, TaxaPs1Fala, falaTag.ToUpperInvariant());
        File.WriteAllBytes(vagPath, vagBytes);

        obj.Falas.Add(new IaFala
        {
            Id = falaTag,
            Texto = textoLegenda.Trim(),
            Wav = wavFile,
            Vag = vagFile,
            Segundos = Math.Round(dur, 2),
        });
        obj.Save(pastaObj);

        // Descobre o ID FALnn atribuido pelo GameSounds.FalasIa
        var falas = GameSounds.FalasIa(projectDir);
        string soundId = falas.LastOrDefault().Id ?? "FAL01";

        var cue = new SoundCue { Time = Math.Max(0f, tempoInicioSegundos), Sound = soundId };
        var linhas = textoLegenda.Split(['\n', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(CutsceneDef.MaxLines).ToList();
        if (linhas.Count == 0) linhas.Add(textoLegenda.Trim());
        var leg = new TextClip
        {
            Start = Math.Max(0f, tempoInicioSegundos),
            End = (float)Math.Round(Math.Max(0f, tempoInicioSegundos) + dur, 2),
            Speaker = falante.Trim(),
            Lines = linhas,
        };

        if (cutscene != null)
        {
            if (cutscene.Sounds.Count < CutsceneDef.MaxSounds) cutscene.Sounds.Add(cue);
            if (cutscene.Texts.Count < CutsceneDef.MaxTexts) cutscene.Texts.Add(leg);
            if (cutscene.Duration < leg.End) cutscene.Duration = (float)Math.Ceiling(leg.End);
        }

        return new ResultadoDublagemCutscene(soundId, vagPath, wavPath, lips, leg, cue, dur);
    }
}
