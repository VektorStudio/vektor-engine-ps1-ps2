using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Scene;
using SkiaSharp;

namespace Ps1Engine.Core.World;

/// <summary>Recorte de primeiro plano compilado para uma câmera pré-renderizada no C do PS1 (<see cref="Ps1FundoMask"/>).</summary>
public sealed record RoomBgMaskExport(
    short X,
    short Y,
    ushort W,
    ushort H,
    ushort Otz,
    byte U,
    byte V,
    ushort Tpage,
    ushort Clut,
    byte SemiTransparente = 0,
    bool RecortePoligono = false,
    short[]? PolyX = null,
    short[]? PolyY = null,
    byte[]? PolyU = null,
    byte[]? PolyV = null);

/// <summary>Fundo pré-renderizado 320×240 compilado em duas tiras TIM (256 + 64 px) e opcionalmente até 16 máscaras de profundidade.</summary>
public sealed record RoomPreBgExport(
    string TimLeftCdPath,
    string TimRightCdPath,
    ushort TpageLeft,
    ushort TpageRight,
    ushort Clut,
    byte Is15Bit,
    IReadOnlyList<RoomBgMaskExport> Masks);

/// <summary>
/// Compilador de cenários pré-renderizados 320×240 para o PS1:
/// decodifica PNG/JPG/BMP, redimensiona para 320×240, gera o par de TIMs em 8-bit CLUT ou 15-bit direto em área segura
/// da VRAM (y = 256 fora do framebuffer e das texturas da sala) e converte máscaras em slots da Ordering Table.
/// </summary>
public static class Ps1FundoPreBuilder
{
    public const int LarguraTela = 320;
    public const int AlturaTela = 240;
    public const int LarguraTiraEsq = 256;
    public const int LarguraTiraDir = 64;
    public const string PastaImagens = "assets/fundos";
    public const string PastaTims = "assets/fundos_tim";

    // Coordenadas seguras da VRAM (fora do framebuffer 0..319x0..479 e fora da faixa principal de texturas y=0..255)
    public const ushort VramLeftX8 = 832;
    public const ushort VramRightX8 = 960;
    public const ushort VramLeftX15 = 640;
    public const ushort VramRightX15 = 896;
    public const ushort VramBgY = 256;
    public const ushort VramClutX = 0;
    public const ushort VramClutY = 496;

    public static ushort GetTPage(int tp, int abr, int x, int y) =>
        (ushort)(((x & 0x3C0) >> 6) | ((y & 0x100) >> 4) | ((y & 0x200) << 2) | ((abr & 3) << 5) | ((tp & 3) << 7));

    public static ushort GetClut(int x, int y) => (ushort)((y << 6) | ((x >> 4) & 0x3F));

    /// <summary>Converte profundidade em metros para o índice da Ordering Table de 4096 slots do PS1 (`sz >> 2`).</summary>
    public static ushort OtSlotDeMetros(float metros) =>
        (ushort)Math.Clamp((int)MathF.Round(MathF.Max(0.1f, metros) * 256f), 1, 4094);

    /// <summary>Salva pixels RGBA8888 (largura × altura × 4) em um PNG (ex.: captura direta de câmera do Viewport).</summary>
    public static void SalvarPng320x240(byte[] rgba, int w, int h, string destinoPng)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        if (rgba.Length < w * h * 4) throw new ArgumentException("Buffer RGBA menor que largura × altura × 4.", nameof(rgba));
        string? dir = Path.GetDirectoryName(Path.GetFullPath(destinoPng));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        System.Runtime.InteropServices.Marshal.Copy(rgba, 0, bmp.GetPixels(), w * h * 4);
        using SKImage img = SKImage.FromBitmap(bmp);
        using SKData data = img.Encode(SKEncodedImageFormat.Png, 100);
        using FileStream fs = File.Create(destinoPng);
        data.SaveTo(fs);
    }

    /// <summary>Lê PNG/JPG/BMP em pixels <c>0xAARRGGBB</c> redimensionados para prévia rápida ou compilação.</summary>
    public static (int[] Pixels, int W, int H)? LerImagemArgb(string caminho, int largura = LarguraTela, int altura = AlturaTela)
    {
        if (string.IsNullOrWhiteSpace(caminho) || !File.Exists(caminho)) return null;
        using SKBitmap? orig = SKBitmap.Decode(caminho);
        if (orig == null) return null;
        using SKBitmap scaled = orig.Width == largura && orig.Height == altura
            ? orig.Copy()
            : orig.Resize(new SKImageInfo(largura, altura), SKFilterQuality.Medium);
        if (scaled == null) return null;
        var px = new int[largura * altura];
        for (int y = 0; y < altura; y++)
        {
            for (int x = 0; x < largura; x++)
            {
                SKColor c = scaled.GetPixel(x, y);
                px[y * largura + x] = unchecked((int)0xFF000000) | (c.Red << 16) | (c.Green << 8) | c.Blue;
            }
        }
        return (px, largura, altura);
    }

    /// <summary>
    /// Compila uma imagem de câmera fixa em duas TIMs (<c>assets/fundos_tim/</c>) e monta os metadados de exibição
    /// no runtime do PS1. Retorna null se a imagem não existir ou não puder ser lida.
    /// </summary>
    public static RoomPreBgExport? CompilarFundo(
        string projectDir,
        uint roomId,
        int camIndex,
        string imagemRelOuAbs,
        byte bpp,
        IReadOnlyList<FundoMascaraDef>? mascaras,
        List<string>? problems = null)
    {
        if (string.IsNullOrWhiteSpace(imagemRelOuAbs)) return null;
        string fullImg = Path.IsPathRooted(imagemRelOuAbs)
            ? imagemRelOuAbs
            : Path.Combine(projectDir, imagemRelOuAbs.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(fullImg))
        {
            problems?.Add($"Sala {roomId} câmera {camIndex}: fundo pré-renderizado '{imagemRelOuAbs}' não encontrado.");
            return null;
        }
        if (LerImagemArgb(fullImg, LarguraTela, AlturaTela) is not { } loaded)
        {
            problems?.Add($"Sala {roomId} câmera {camIndex}: imagem '{imagemRelOuAbs}' inválida ou ilegível.");
            return null;
        }

        var leftPx = new RgbaColor[LarguraTiraEsq * AlturaTela];
        var rightPx = new RgbaColor[LarguraTiraDir * AlturaTela];
        for (int y = 0; y < AlturaTela; y++)
        {
            for (int x = 0; x < LarguraTiraEsq; x++)
            {
                int c = loaded.Pixels[y * LarguraTela + x];
                leftPx[y * LarguraTiraEsq + x] = new RgbaColor((byte)((c >> 16) & 255), (byte)((c >> 8) & 255), (byte)(c & 255), 255);
            }
            for (int x = 0; x < LarguraTiraDir; x++)
            {
                int c = loaded.Pixels[y * LarguraTela + LarguraTiraEsq + x];
                rightPx[y * LarguraTiraDir + x] = new RgbaColor((byte)((c >> 16) & 255), (byte)((c >> 8) & 255), (byte)(c & 255), 255);
            }
        }

        bool is15 = bpp != 0;
        byte[] timLeft;
        byte[] timRight;
        ushort tpageLeft;
        ushort tpageRight;
        ushort clut;

        if (!is15)
        {
            List<ushort> palette = TimTextureCompiler.BuildSharedPalette([leftPx, rightPx], 256);
            timLeft = RelocateTim(TimTextureCompiler.CompileWithPalette(LarguraTiraEsq, AlturaTela, leftPx, palette, TimBppMode.Bpp8, TimDither.Ordenado),
                VramLeftX8, VramBgY, VramClutX, VramClutY);
            timRight = RelocateTim(TimTextureCompiler.CompileWithPalette(LarguraTiraDir, AlturaTela, rightPx, palette, TimBppMode.Bpp8, TimDither.Ordenado),
                VramRightX8, VramBgY, VramClutX, VramClutY);
            tpageLeft = GetTPage(1, 0, VramLeftX8, VramBgY);
            tpageRight = GetTPage(1, 0, VramRightX8, VramBgY);
            clut = GetClut(VramClutX, VramClutY);
        }
        else
        {
            timLeft = RelocateTim(TimTextureCompiler.CompileDirect(LarguraTiraEsq, AlturaTela, leftPx, bits24: false),
                VramLeftX15, VramBgY, 0, 0);
            timRight = RelocateTim(TimTextureCompiler.CompileDirect(LarguraTiraDir, AlturaTela, rightPx, bits24: false),
                VramRightX15, VramBgY, 0, 0);
            tpageLeft = GetTPage(2, 0, VramLeftX15, VramBgY);
            tpageRight = GetTPage(2, 0, VramRightX15, VramBgY);
            clut = 0;
        }

        // Nome 8.3 determinístico (ex.: B1C0L.TIM, B1C0R.TIM -> até 8 caracteres antes da extensão)
        string timDir = Path.Combine(projectDir, "assets", "fundos_tim");
        Directory.CreateDirectory(timDir);
        string tag = string.Create(CultureInfo.InvariantCulture, $"B{roomId}C{camIndex}");
        if (tag.Length > 7) tag = tag[^7..];
        string leftName = tag + "L";
        string rightName = tag + "R";
        File.WriteAllBytes(Path.Combine(timDir, leftName + ".tim"), timLeft);
        File.WriteAllBytes(Path.Combine(timDir, rightName + ".tim"), timRight);

        var maskExports = new List<RoomBgMaskExport>();
        if (mascaras != null)
        {
            foreach (FundoMascaraDef m in mascaras.Take(16))
            {
                if (m.W <= 0 || m.H <= 0) continue;
                int x = Math.Clamp(m.X, 0, LarguraTela - 1);
                int y = Math.Clamp(m.Y, 0, AlturaTela - 1);
                int h = Math.Min(m.H, AlturaTela - y);
                if (h <= 0) continue;
                ushort otz = OtSlotDeMetros(m.ProfundidadeMetros);
                byte semi = (byte)(m.SemiTransparente ? 1 : 0);
                bool poly = m.Poligono is { Count: >= 3 };
                // Quad de 4 pontos na mesma tira: emite vertices exatos para POLY_FT4 (FundoPre_AddPolyMask)
                if (m.Poligono is { Count: 4 } q &&
                    q.All(pt => pt.Length >= 2) &&
                    q.All(pt => pt[0] < LarguraTiraEsq) &&
                    maskExports.Count < 16)
                {
                    short[] pxs = [.. q.Select(pt => (short)Math.Clamp((int)MathF.Round(pt[0]), 0, LarguraTiraEsq - 1))];
                    short[] pys = [.. q.Select(pt => (short)Math.Clamp((int)MathF.Round(pt[1]), 0, AlturaTela - 1))];
                    // Ordem Z de POLY_FT4 do PS1 (0=TL, 1=TR, 2=BL, 3=BR)
                    byte[] pus = [.. pxs.Select(v => (byte)Math.Clamp((int)v, 0, 255))];
                    byte[] pvs = [.. pys.Select(v => (byte)Math.Clamp((int)v, 0, 255))];
                    maskExports.Add(new((short)x, (short)y, (ushort)Math.Min(m.W, LarguraTiraEsq - x), (ushort)h, otz,
                        (byte)Math.Clamp(x, 0, 255), (byte)y, tpageLeft, clut, semi, true, pxs, pys, pus, pvs));
                    if (maskExports.Count >= 16) break;
                    continue;
                }
                if (x < LarguraTiraEsq)
                {
                    int w1 = Math.Min(m.W, LarguraTiraEsq - x);
                    if (w1 > 0) maskExports.Add(new((short)x, (short)y, (ushort)w1, (ushort)h, otz, (byte)x, (byte)y, tpageLeft, clut, semi, poly));
                    int w2 = m.W - w1;
                    if (w2 > 0 && maskExports.Count < 16)
                        maskExports.Add(new(LarguraTiraEsq, (short)y, (ushort)Math.Min(w2, LarguraTiraDir), (ushort)h, otz, 0, (byte)y, tpageRight, clut, semi, poly));
                }
                else
                {
                    int u = x - LarguraTiraEsq;
                    int w2 = Math.Min(m.W, LarguraTiraDir - u);
                    if (w2 > 0) maskExports.Add(new((short)x, (short)y, (ushort)w2, (ushort)h, otz, (byte)u, (byte)y, tpageRight, clut, semi, poly));
                }
                if (maskExports.Count >= 16) break;
            }
        }

        string cdLeft = $@"\ASSETS\FUNDOS\{leftName.ToUpperInvariant()}.TIM;1";
        string cdRight = $@"\ASSETS\FUNDOS\{rightName.ToUpperInvariant()}.TIM;1";
        return new RoomPreBgExport(cdLeft, cdRight, tpageLeft, tpageRight, clut, (byte)(is15 ? 1 : 0), maskExports);
    }

    /// <summary>Teste ponto-dentro-de-polígono (ray casting 2D) para recorte de máscara poligonal sobre a imagem 320×240.</summary>
    public static bool PontoDentroPoligono(IReadOnlyList<float[]> poly, float px, float py)
    {
        if (poly.Count < 3) return false;
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            if (poly[i].Length < 2 || poly[j].Length < 2) continue;
            float xi = poly[i][0], yi = poly[i][1];
            float xj = poly[j][0], yj = poly[j][1];
            bool intersect = ((yi > py) != (yj > py)) && (px < (xj - xi) * (py - yi) / ((yj - yi) == 0f ? 1e-6f : (yj - yi)) + xi);
            if (intersect) inside = !inside;
        }
        return inside;
    }

    /// <summary>
    /// Rasteriza um recorte poligonal sobre pixels ARGB 320×240: pixels fora do polígono viram <c>0x00000000</c>
    /// (cor-chave transparente na GPU do PS1 — RGB 0,0,0, STP=0).
    /// </summary>
    public static int[] AplicarRecortePoligono(int[] pixels320x240, IReadOnlyList<float[]> poly)
    {
        ArgumentNullException.ThrowIfNull(pixels320x240);
        var outPx = new int[pixels320x240.Length];
        if (poly.Count < 3) { Array.Copy(pixels320x240, outPx, outPx.Length); return outPx; }
        for (int y = 0; y < AlturaTela; y++)
        {
            for (int x = 0; x < LarguraTela; x++)
            {
                int idx = y * LarguraTela + x;
                if (idx >= outPx.Length) break;
                outPx[idx] = PontoDentroPoligono(poly, x + 0.5f, y + 0.5f) ? pixels320x240[idx] : 0;
            }
        }
        return outPx;
    }

    /// <summary>
    /// Projeta os blocos 3D com colisão <see cref="CollisionMode.OclusorPreRender"/> (Scenery depth mask, estilo
    /// Mercado da Cidade do Castelo de OoT) pela câmera fixa <paramref name="cam"/> para gerar automaticamente as
    /// máscaras de profundidade 2D (x, y, w, h, Z_m) na Ordering Table do PS1.
    /// </summary>
    public static List<FundoMascaraDef> ProjetarOclusores3DEmMascaras(SceneDocument doc, SceneObject cam,
        float defaultFovDeg = 50.2f, int maxMascaras = 16)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(cam);
        var masks = new List<FundoMascaraDef>();
        Matrix4x4 view = WorldBuilder.ViewFromCamera(doc.WorldMatrix(cam));
        float fov = cam.CameraFov is { } cf ? Math.Clamp(cf, CameraFixaOps.MinFovGraus, CameraFixaOps.MaxFovGraus) : defaultFovDeg;
        float focal = AlturaTela / (2f * MathF.Tan(fov * MathF.PI / 360f));

        foreach (SceneObject o in doc.Objects)
        {
            if (o.Hidden || o.Collision != CollisionMode.OclusorPreRender || o.Mesh.Positions.Count == 0) continue;
            Matrix4x4 wm = doc.WorldMatrix(o);
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            int vis = 0;

            var camVerts = new List<Vector3>(o.Mesh.Positions.Count);
            foreach (Vector3 lp in o.Mesh.Positions)
            {
                Vector3 wp = Vector3.Transform(lp, wm);
                Vector3 cp = Vector3.Transform(wp, view);
                camVerts.Add(cp);
                if (cp.Z < 0.25f) continue;
                float sx = LarguraTela * 0.5f + focal * (cp.X / cp.Z);
                float sy = AlturaTela * 0.5f + focal * (cp.Y / cp.Z);
                minX = MathF.Min(minX, sx);
                minY = MathF.Min(minY, sy);
                maxX = MathF.Max(maxX, sx);
                maxY = MathF.Max(maxY, sy);
                minZ = MathF.Min(minZ, cp.Z);
                maxZ = MathF.Max(maxZ, cp.Z);
                vis++;
            }

            if (vis == 0) continue;
            int rx0 = Math.Clamp((int)MathF.Floor(minX), 0, LarguraTela - 1);
            int ry0 = Math.Clamp((int)MathF.Floor(minY), 0, AlturaTela - 1);
            int rx1 = Math.Clamp((int)MathF.Ceiling(maxX), 0, LarguraTela);
            int ry1 = Math.Clamp((int)MathF.Ceiling(maxY), 0, AlturaTela);
            int rw = rx1 - rx0, rh = ry1 - ry0;
            if (rw < 2 || rh < 2) continue;

            // Se o oclusor tem grande profundidade em perspectiva (> 1.2m), divide em 2 fatias X com profundidades médias distintas
            if (maxZ - minZ > 1.2f && rw >= 16 && masks.Count + 2 <= maxMascaras)
            {
                float midZLeftSum = 0f, midZRightSum = 0f;
                int leftCnt = 0, rightCnt = 0;
                float midX = (rx0 + rx1) * 0.5f;
                foreach (Vector3 cp in camVerts)
                {
                    if (cp.Z < 0.25f) continue;
                    float sx = LarguraTela * 0.5f + focal * (cp.X / cp.Z);
                    if (sx <= midX) { midZLeftSum += cp.Z; leftCnt++; }
                    else { midZRightSum += cp.Z; rightCnt++; }
                }
                int w1 = rw / 2;
                int w2 = rw - w1;
                float zL = leftCnt > 0 ? midZLeftSum / leftCnt : (minZ + maxZ) * 0.5f;
                float zR = rightCnt > 0 ? midZRightSum / rightCnt : (minZ + maxZ) * 0.5f;
                masks.Add(new FundoMascaraDef(rx0, ry0, w1, rh, MathF.Round(zL, 2), o.Name + "#E"));
                masks.Add(new FundoMascaraDef(rx0 + w1, ry0, w2, rh, MathF.Round(zR, 2), o.Name + "#D"));
            }
            else
            {
                float depth = MathF.Round(minZ + (maxZ - minZ) * 0.35f, 2);
                masks.Add(new FundoMascaraDef(rx0, ry0, rw, rh, Math.Clamp(depth, 0.25f, 40f), o.Name));
            }
            if (masks.Count >= maxMascaras) break;
        }
        return masks;
    }

    /// <summary>Mescla máscaras manuais e máscaras projetadas automaticamente a partir de OclusorPreRender (até 16).</summary>
    public static List<FundoMascaraDef> MesclarMascaras(SceneDocument doc, SceneObject cam, float defaultFovDeg = 50.2f)
    {
        var merged = cam.FundoMascaras != null ? [.. cam.FundoMascaras] : new List<FundoMascaraDef>();
        int remaining = Math.Max(0, 16 - merged.Count);
        if (remaining > 0)
            merged.AddRange(ProjetarOclusores3DEmMascaras(doc, cam, defaultFovDeg, remaining));
        return merged;
    }

    private static byte[] RelocateTim(byte[] tim, ushort px, ushort py, ushort cx, ushort cy)
    {
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(tim.AsSpan(4, 4));
        if ((flags & 8) != 0)
        {
            int clutLen = (int)BinaryPrimitives.ReadUInt32LittleEndian(tim.AsSpan(8, 4));
            BinaryPrimitives.WriteUInt16LittleEndian(tim.AsSpan(12, 2), cx);
            BinaryPrimitives.WriteUInt16LittleEndian(tim.AsSpan(14, 2), cy);
            int pixOff = 8 + clutLen;
            BinaryPrimitives.WriteUInt16LittleEndian(tim.AsSpan(pixOff + 4, 2), px);
            BinaryPrimitives.WriteUInt16LittleEndian(tim.AsSpan(pixOff + 6, 2), py);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(tim.AsSpan(12, 2), px);
            BinaryPrimitives.WriteUInt16LittleEndian(tim.AsSpan(14, 2), py);
        }
        return tim;
    }
}
