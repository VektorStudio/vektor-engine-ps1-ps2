using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// PLY (Stanford): cabeçalho em texto e dados em <c>ascii</c>, <c>binary_little_endian</c> ou
/// <c>binary_big_endian</c>. Lê o elemento <c>vertex</c> (x, y, z e cor red/green/blue opcional) e <c>face</c>
/// (lista <c>vertex_indices</c> ou <c>vertex_index</c>, triangulada em leque). Outros elementos são pulados.
/// </summary>
public static class PlyReader
{
    private sealed record Prop(string Name, string Type, bool IsList, string CountType);

    private sealed record Element(string Name, int Count, List<Prop> Props);

    public static LoadedModel Read(string path)
    {
        byte[] file = File.ReadAllBytes(path);
        int headerEnd = FindHeaderEnd(file);
        string[] header = Encoding.ASCII.GetString(file, 0, headerEnd).Replace("\r", "", StringComparison.Ordinal).Split('\n');
        if (header.Length == 0 || header[0].Trim() != "ply") throw new InvalidDataException("Não é um arquivo PLY (falta 'ply' no início).");
        string format = "";
        var elements = new List<Element>();
        foreach (string raw in header.Skip(1))
        {
            string[] t = raw.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (t.Length == 0) continue;
            switch (t[0])
            {
                case "format": format = t.Length > 1 ? t[1] : ""; break;
                case "element": elements.Add(new Element(t[1], int.Parse(t[2], CultureInfo.InvariantCulture), [])); break;
                case "property" when elements.Count > 0:
                    elements[^1].Props.Add(t[1] == "list"
                        ? new Prop(t[4], t[3], true, t[2])
                        : new Prop(t[2], t[1], false, ""));
                    break;
            }
        }
        if (format is not ("ascii" or "binary_little_endian" or "binary_big_endian")) throw new NotSupportedException($"Formato PLY '{format}' não suportado.");

        var mesh = new SceneMesh { Name = Path.GetFileNameWithoutExtension(path) };
        var colors = new List<(byte, byte, byte)?>();
        var reader = new ValueReader(file, headerEnd, format);
        foreach (Element el in elements)
        {
            for (int i = 0; i < el.Count; i++)
            {
                if (el.Name == "vertex")
                {
                    double x = 0, y = 0, z = 0;
                    int r = -1, g = -1, b = -1;
                    foreach (Prop p in el.Props)
                    {
                        if (p.IsList) { reader.SkipList(p); continue; }
                        double v = reader.Read(p.Type);
                        switch (p.Name)
                        {
                            case "x": x = v; break;
                            case "y": y = v; break;
                            case "z": z = v; break;
                            case "red": r = ColorByte(v, p.Type); break;
                            case "green": g = ColorByte(v, p.Type); break;
                            case "blue": b = ColorByte(v, p.Type); break;
                        }
                    }
                    mesh.Positions.Add(new Vector3((float)x, (float)y, (float)z));
                    colors.Add(r >= 0 && g >= 0 && b >= 0 ? ((byte)r, (byte)g, (byte)b) : null);
                }
                else if (el.Name == "face")
                {
                    foreach (Prop p in el.Props)
                    {
                        if (p.IsList && p.Name is "vertex_indices" or "vertex_index")
                        {
                            int n = (int)reader.Read(p.CountType);
                            int[] idx = new int[n];
                            for (int k = 0; k < n; k++) idx[k] = (int)reader.Read(p.Type);
                            for (int k = 1; k + 1 < n; k++)
                            {
                                if (idx[0] >= mesh.Positions.Count || idx[k] >= mesh.Positions.Count || idx[k + 1] >= mesh.Positions.Count || idx.Min() < 0)
                                {
                                    throw new InvalidDataException("PLY: índice de face fora do intervalo.");
                                }
                                (byte R, byte G, byte B) c = colors[idx[0]] ?? (200, 200, 200);
                                mesh.Triangles.Add(new MeshTriangle(idx[0], idx[k], idx[k + 1], c.R, c.G, c.B));
                            }
                        }
                        else if (p.IsList) reader.SkipList(p);
                        else reader.Read(p.Type);
                    }
                }
                else
                {
                    foreach (Prop p in el.Props)
                    {
                        if (p.IsList) reader.SkipList(p);
                        else reader.Read(p.Type);
                    }
                }
            }
        }
        var model = new LoadedModel { SourcePath = path, Format = "PLY" };
        model.Meshes.Add(mesh);
        return model;
    }

    private static int ColorByte(double v, string type) =>
        type is "float" or "float32" or "double" or "float64" ? Math.Clamp((int)Math.Round(v * 255), 0, 255) : Math.Clamp((int)v, 0, 255);

    private static int FindHeaderEnd(byte[] f)
    {
        byte[] marker = "end_header"u8.ToArray();
        for (int i = 0; i + marker.Length < f.Length && i < 1 << 16; i++)
        {
            if (f.AsSpan(i, marker.Length).SequenceEqual(marker))
            {
                int j = i + marker.Length;
                if (j < f.Length && f[j] == '\r') j++;
                if (j < f.Length && f[j] == '\n') j++;
                return j;
            }
        }
        throw new InvalidDataException("PLY sem 'end_header'.");
    }

    private sealed class ValueReader(byte[] data, int start, string format)
    {
        private int _pos = start;
        private readonly bool _ascii = format == "ascii";
        private readonly bool _big = format == "binary_big_endian";

        public double Read(string type)
        {
            if (_ascii) return NextToken();
            int size = type switch
            {
                "char" or "uchar" or "int8" or "uint8" => 1,
                "short" or "ushort" or "int16" or "uint16" => 2,
                "int" or "uint" or "float" or "int32" or "uint32" or "float32" => 4,
                "double" or "float64" => 8,
                _ => throw new NotSupportedException($"Tipo PLY '{type}' desconhecido."),
            };
            if (_pos + size > data.Length) throw new InvalidDataException("PLY truncado.");
            ReadOnlySpan<byte> s = data.AsSpan(_pos, size);
            _pos += size;
            return type switch
            {
                "char" or "int8" => (sbyte)s[0],
                "uchar" or "uint8" => s[0],
                "short" or "int16" => _big ? BinaryPrimitives.ReadInt16BigEndian(s) : BinaryPrimitives.ReadInt16LittleEndian(s),
                "ushort" or "uint16" => _big ? BinaryPrimitives.ReadUInt16BigEndian(s) : BinaryPrimitives.ReadUInt16LittleEndian(s),
                "int" or "int32" => _big ? BinaryPrimitives.ReadInt32BigEndian(s) : BinaryPrimitives.ReadInt32LittleEndian(s),
                "uint" or "uint32" => _big ? BinaryPrimitives.ReadUInt32BigEndian(s) : BinaryPrimitives.ReadUInt32LittleEndian(s),
                "float" or "float32" => _big ? BinaryPrimitives.ReadSingleBigEndian(s) : BinaryPrimitives.ReadSingleLittleEndian(s),
                _ => _big ? BinaryPrimitives.ReadDoubleBigEndian(s) : BinaryPrimitives.ReadDoubleLittleEndian(s),
            };
        }

        public void SkipList(Prop p)
        {
            int n = (int)Read(p.CountType);
            for (int i = 0; i < n; i++) Read(p.Type);
        }

        private double NextToken()
        {
            while (_pos < data.Length && data[_pos] is (byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t') _pos++;
            int begin = _pos;
            while (_pos < data.Length && data[_pos] is not ((byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t')) _pos++;
            if (begin == _pos) throw new InvalidDataException("PLY ASCII truncado.");
            string tok = Encoding.ASCII.GetString(data, begin, _pos - begin);
            return double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                ? v
                : throw new InvalidDataException($"PLY: número inválido '{tok}'.");
        }
    }
}
