using System.Globalization;
using System.Numerics;
using System.Text;

namespace Ps1Engine.Core.Scene;

/// <summary>Tipo de objeto físico interativo da engine PS1 (<c>fisica_mundo.h</c>).</summary>
public enum FisicaObjTipo
{
    Caixa = 0,
    Plataforma = 1,
    Escada = 2,
    Agua = 3,
}

/// <summary>
/// Configuração de objeto físico interativo colocado no Viewport 3D (<see cref="SceneObject.FisicaObj"/>) e exportado
/// para <c>src/fisica_mundo_data.c</c> pelo <c>WorldBuilder</c>.
/// </summary>
public sealed class FisicaObjetoConfig
{
    public FisicaObjTipo Tipo { get; set; } = FisicaObjTipo.Caixa;
    public string PresetNome { get; set; } = "Caixa Empurrável";

    /// <summary>Caixa: sinal da VM (0..255) emitido ao alinhar na placa de pressão.</summary>
    public byte SinalPlaca { get; set; } = 1;

    /// <summary>Caixa: posição XZ da placa de pressão relativa ao centro inicial (metros).</summary>
    public float[] PlacaOffsetXZ { get; set; } = [2.0f, 0.0f];

    /// <summary>Plataforma: deslocamento até o ponto B relativo ao ponto inicial (metros).</summary>
    public float[] DeltaDestino { get; set; } = [0.0f, 2.5f, 0.0f];

    /// <summary>Velocidade da plataforma em unidades PS1 por segundo (1024 = 1 m/s).</summary>
    public int Velocidade { get; set; } = 512;

    /// <summary>Meias medidas X/Z e Y em metros (ou raio no caso de escada).</summary>
    public float MeiaLargura { get; set; } = 0.45f;
    public float MeiaAltura { get; set; } = 0.45f;

    /// <summary>Escada/Água: altura vertical total (metros) a partir da base.</summary>
    public float AlturaVertical { get; set; } = 3.0f;

    public FisicaObjetoConfig Clone() => new()
    {
        Tipo = Tipo,
        PresetNome = PresetNome,
        SinalPlaca = SinalPlaca,
        PlacaOffsetXZ = PlacaOffsetXZ.Length >= 2 ? [PlacaOffsetXZ[0], PlacaOffsetXZ[1]] : [2.0f, 0.0f],
        DeltaDestino = DeltaDestino.Length >= 3 ? [DeltaDestino[0], DeltaDestino[1], DeltaDestino[2]] : [0.0f, 2.5f, 0.0f],
        Velocidade = Velocidade,
        MeiaLargura = MeiaLargura,
        MeiaAltura = MeiaAltura,
        AlturaVertical = AlturaVertical,
    };

    public static FisicaObjetoConfig PresetCaixa() => new()
    {
        Tipo = FisicaObjTipo.Caixa,
        PresetNome = "Caixa Empurravel",
        SinalPlaca = 1,
        PlacaOffsetXZ = [2.0f, 0.0f],
        MeiaLargura = 0.45f,
        MeiaAltura = 0.45f,
    };

    public static FisicaObjetoConfig PresetPlataforma() => new()
    {
        Tipo = FisicaObjTipo.Plataforma,
        PresetNome = "Plataforma Movel",
        DeltaDestino = [0.0f, 2.5f, 0.0f],
        Velocidade = 512,
        MeiaLargura = 1.0f,
        MeiaAltura = 0.25f,
    };

    public static FisicaObjetoConfig PresetEscada() => new()
    {
        Tipo = FisicaObjTipo.Escada,
        PresetNome = "Escada Vertical",
        MeiaLargura = 0.65f,
        AlturaVertical = 3.0f,
    };

    public static FisicaObjetoConfig PresetAgua() => new()
    {
        Tipo = FisicaObjTipo.Agua,
        PresetNome = "Volume de Agua",
        MeiaLargura = 3.0f,
        AlturaVertical = 1.6f,
    };
}

/// <summary>Registro exportável para <c>RoomFisicaObj</c> (<c>fisica_mundo_data.c</c>).</summary>
public sealed record RoomFisicaExport(
    ushort RoomId,
    byte Tipo,
    byte Sinal,
    short X0, short Y0, short Z0,
    short X1, short Y1, short Z1,
    short Hw, short Hh,
    short Speed);

public static class FisicaMundoCodegen
{
    public const string RelPath = "src/fisica_mundo_data.c";

    private static short Clamp16(int v) => (short)Math.Clamp(v, short.MinValue, short.MaxValue);

    public static RoomFisicaExport FromSceneObject(ushort roomId, Vector3 worldPos, Vector3 scale, FisicaObjetoConfig cfg)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        static int Units(float m) => (int)MathF.Round(m * 1024f);
        float sx = MathF.Max(0.1f, MathF.Abs(scale.X));
        float sy = MathF.Max(0.1f, MathF.Abs(scale.Y));
        float sz = MathF.Max(0.1f, MathF.Abs(scale.Z));
        float rx = MathF.Max(sx, sz);

        return cfg.Tipo switch
        {
            FisicaObjTipo.Caixa => new RoomFisicaExport(
                roomId, 0, cfg.SinalPlaca,
                Clamp16(Units(worldPos.X)),
                Clamp16(Units(worldPos.Y)),
                Clamp16(Units(worldPos.Z)),
                Clamp16(Units(worldPos.X + (cfg.PlacaOffsetXZ.Length >= 1 ? cfg.PlacaOffsetXZ[0] : 2.0f))),
                0,
                Clamp16(Units(worldPos.Z + (cfg.PlacaOffsetXZ.Length >= 2 ? cfg.PlacaOffsetXZ[1] : 0.0f))),
                Clamp16(Math.Max(128, Units(cfg.MeiaLargura * rx))),
                Clamp16(Math.Max(128, Units(cfg.MeiaAltura * sy))),
                0),
            FisicaObjTipo.Plataforma => new RoomFisicaExport(
                roomId, 1, 0,
                Clamp16(Units(worldPos.X)),
                Clamp16(Units(worldPos.Y)),
                Clamp16(Units(worldPos.Z)),
                Clamp16(Units(worldPos.X + (cfg.DeltaDestino.Length >= 1 ? cfg.DeltaDestino[0] : 0f))),
                Clamp16(Units(worldPos.Y + (cfg.DeltaDestino.Length >= 2 ? cfg.DeltaDestino[1] : 2.5f))),
                Clamp16(Units(worldPos.Z + (cfg.DeltaDestino.Length >= 3 ? cfg.DeltaDestino[2] : 0f))),
                Clamp16(Math.Max(256, Units(cfg.MeiaLargura * sx))),
                Clamp16(Math.Max(64, Units(cfg.MeiaAltura * sy))),
                Clamp16(Math.Max(64, cfg.Velocidade))),
            FisicaObjTipo.Escada => new RoomFisicaExport(
                roomId, 2, 0,
                Clamp16(Units(worldPos.X)),
                Clamp16(Units(worldPos.Y)),
                Clamp16(Units(worldPos.Z)),
                0,
                Clamp16(Units(worldPos.Y + MathF.Max(0.5f, cfg.AlturaVertical * sy))),
                0,
                Clamp16(Math.Max(200, Units(cfg.MeiaLargura * rx))),
                0, 0),
            FisicaObjTipo.Agua => new RoomFisicaExport(
                roomId, 3, 0,
                Clamp16(Units(worldPos.X - cfg.MeiaLargura * sx)),
                Clamp16(Units(worldPos.Y)),
                Clamp16(Units(worldPos.Z - cfg.MeiaLargura * sz)),
                Clamp16(Units(worldPos.X + cfg.MeiaLargura * sx)),
                Clamp16(Units(worldPos.Y + MathF.Max(0.4f, cfg.AlturaVertical * sy))),
                Clamp16(Units(worldPos.Z + cfg.MeiaLargura * sz)),
                0, 0, 0),
            _ => new RoomFisicaExport(roomId, 0, 0, 0, 0, 0, 0, 0, 0, 400, 400, 0),
        };
    }

    public static void WriteToProject(string projectDir, IReadOnlyList<RoomFisicaExport> objs)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        string path = Path.Combine(projectDir, RelPath.Replace('/', Path.DirectorySeparatorChar));
        if (objs.Count == 0)
        {
            if (File.Exists(path)) File.Delete(path);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var sb = new StringBuilder();
        sb.AppendLine("/* Gerado pelo Studio (FisicaObjetoConfig) - nao editar manualmente */");
        sb.AppendLine("#include \"fisica_mundo.h\"");
        sb.AppendLine();
        sb.AppendLine("const RoomFisicaObj g_RoomFisicaObjs[] = {");
        foreach (RoomFisicaExport o in objs)
        {
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"    {{ {o.RoomId}u, {o.Tipo}u, {o.Sinal}u, {o.X0}, {o.Y0}, {o.Z0}, {o.X1}, {o.Y1}, {o.Z1}, {o.Hw}, {o.Hh}, {o.Speed} }},");
        }
        sb.AppendLine("};");
        sb.AppendLine(CultureInfo.InvariantCulture, $"const uint32_t g_RoomFisicaCount = {objs.Count}u;");
        File.WriteAllText(path, sb.ToString());
    }
}
