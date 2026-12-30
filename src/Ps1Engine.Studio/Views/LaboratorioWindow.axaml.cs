using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Physics;
using Ps1Engine.Core.MathFix;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.Assets.Save;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Director;

using Ps1Engine.Core.Video;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O Laboratório do PS1 (decisão D4 do docs/ANALISE_FUNCIONALIDADES.md, 2026-10-16): as calculadoras de física, GTE,
/// Sound RAM, CD-XA, cache, controles e PAL/NTSC que ficavam nas abas F7 a F10 da janela principal. Tudo roda no PC
/// (o Core em C#); os números que a tela mostra são conferidos pelos testes do LaboratorioTests contra fontes
/// independentes (a lista está na aba 📜 Provas e em docs/LABORATORIO.md).
/// </summary>
public partial class LaboratorioWindow : Window
{
    private readonly Func<string?> _pasta;
    private readonly Func<VideosFile> _videos;
    private readonly Action<string> _log;

    public LaboratorioWindow() : this(() => null, () => new VideosFile(), _ => { })
    {
    }

    public LaboratorioWindow(Func<string?> pasta, Func<VideosFile> videos, Action<string> log)
    {
        _pasta = pasta;
        _videos = videos;
        _log = log;
        InitializeComponent();
        MontarProvas();
    }

    /// <summary>A aba 📜 Provas: para cada painel, o que ele mostra, a fonte e os testes que conferem.</summary>
    private void MontarProvas()
    {
        if (ProvasPanel == null) return;
        ProvasPanel.Children.Add(new TextBlock
        {
            Text = "Cada número do Laboratório e o teste que o confere contra uma fonte independente (rode: python tools/verify/verify.py dotnet). Sem teste = sem fonte.",
            TextWrapping = TextWrapping.Wrap, Foreground = Tema.Pincel("#A6ADC8"), FontSize = 12,
        });
        foreach (LaboratorioProvas.Prova p in LaboratorioProvas.Todas)
        {
            bool provado = p.Testes.Length > 0;
            var bloco = new StackPanel { Spacing = 2 };
            bloco.Children.Add(new TextBlock
            {
                Text = (provado ? "✔ " : "⚠ ") + p.Painel, FontWeight = FontWeight.Bold, FontSize = 13,
                Foreground = Tema.Pincel(provado ? "#A6E3A1" : "#F9E2AF"),
            });
            bloco.Children.Add(new TextBlock { Text = "Mostra: " + p.Numeros, TextWrapping = TextWrapping.Wrap, Foreground = Tema.Pincel("#CDD6F4"), FontSize = 11 });
            bloco.Children.Add(new TextBlock { Text = "Fonte: " + p.Fonte, TextWrapping = TextWrapping.Wrap, Foreground = Tema.Pincel("#CDD6F4"), FontSize = 11 });
            bloco.Children.Add(new TextBlock
            {
                Text = provado ? "Testes: " + string.Join(", ", p.Testes) : "Não provado: fica como modelo de estudo.",
                TextWrapping = TextWrapping.Wrap, Foreground = Tema.Pincel(Tema.Texto3), FontSize = 10,
            });
            ProvasPanel.Children.Add(new Border { Background = Tema.Pincel("#1E1E2E"), CornerRadius = new CornerRadius(6), Padding = new Thickness(10), Child = bloco });
        }
    }

    /// <summary>Mostra o bloco (0 = física e registradores, 1 = neblina/Sound RAM/DMA/cartão, 2 = CD-XA/STR/cache,
    /// 3 = controles/leitor/PAL) e refaz as contas dele.</summary>
    public void MostrarBloco(int bloco)
    {
        switch (bloco)
        {
            case 0: Bloco1(); break;
            case 1: Bloco2(); break;
            case 2: Bloco3(); break;
            default: Bloco4(); break;
        }
    }

    private void AppendLog(string msg) => _log(msg);

    private void UpdateStatus(string msg)
    {
        if (LabStatus != null) LabStatus.Text = msg;
    }

    #region Physics Manifolds & Silicon Registers Inspector (Bloco 1/4)

    private void Bloco1()
    {
        if (TabPhysicsManifolds != null && LabTabs != null)
        {
            LabTabs.SelectedItem = TabPhysicsManifolds;
            AppendLog("⚛️ [FÍSICA & SILÍCIO PS1]: Aba de Manifolds, CCD, Quatérnios e Registradores aberta (F7).");
            UpdateStatus("⚛️ Inspetor de Física e Silício PS1 Ativo");
            RunAllManifoldCalculations();
        }
    }

    private void OnRecalculateAllManifoldsClick(object? sender, RoutedEventArgs? e)
    {
        RunAllManifoldCalculations();
        AppendLog("🔄 [FÍSICA & MANIFOLDS]: Todos os manifolds, CCD e quatérnios recalculados com sucesso.");
    }

    private void RunAllManifoldCalculations()
    {
        OnCalcSphereSphereClick(null, null);
        OnCalcAabbAabbClick(null, null);
        OnCalcBoxSphereClick(null, null);
        OnCalcCcdSweptSphereClick(null, null);
        OnCalcQuaternionClick(null, null);
        OnSimulateHardwareRegistersClick(null, null);
    }

    private void OnCalcSphereSphereClick(object? sender, RoutedEventArgs? e)
    {
        int p1x = int.TryParse(Sp1XBox?.Text, out var v1) ? v1 : 0;
        int p1y = int.TryParse(Sp1YBox?.Text, out var v2) ? v2 : 0;
        int p1z = int.TryParse(Sp1ZBox?.Text, out var v3) ? v3 : 0;
        int r1 = int.TryParse(Sp1RBox?.Text, out var v4) ? v4 : 2000;

        int p2x = int.TryParse(Sp2XBox?.Text, out var v5) ? v5 : 3000;
        int p2y = int.TryParse(Sp2YBox?.Text, out var v6) ? v6 : 0;
        int p2z = int.TryParse(Sp2ZBox?.Text, out var v7) ? v7 : 0;
        int r2 = int.TryParse(Sp2RBox?.Text, out var v8) ? v8 : 2000;

        var contact = Ps1CollisionManifold.CollideSphereSphere(p1x, p1y, p1z, r1, p2x, p2y, p2z, r2);

        if (TxtSphereSphereStatus != null)
        {
            TxtSphereSphereStatus.Text = contact.HasCollision
                ? $"💥 COLISÃO DETECTADA (Sobreposição de {contact.PenetrationQ12} unidades Q12)"
                : "🟢 SEM COLISÃO (Esferas separadas)";
            TxtSphereSphereStatus.Foreground = contact.HasCollision
                ? Tema.Pincel("#F38BA8")
                : Tema.Pincel("#A6E3A1");
        }

        long dx = p2x - p1x;
        long dy = p2y - p1y;
        long dz = p2z - p1z;
        int dist = (int)Math.Round(Math.Sqrt((double)((dx * dx) + (dy * dy) + (dz * dz))));

        if (TxtSphereSphereDistance != null) TxtSphereSphereDistance.Text = $"Distância entre Centros: {dist} unidades Q12";
        if (TxtSphereSpherePenetration != null) TxtSphereSpherePenetration.Text = $"Profundidade de Penetração: {contact.PenetrationQ12} unidades Q12";
        if (TxtSphereSphereNormal != null) TxtSphereSphereNormal.Text = $"Vetor Normal de Separação: ({contact.NormalX}, {contact.NormalY}, {contact.NormalZ}) [Q12]";
        if (TxtSphereSphereContactA != null) TxtSphereSphereContactA.Text = $"Ponto Tangencial na Esfera 1: ({contact.ContactAx}, {contact.ContactAy}, {contact.ContactAz})";
        if (TxtSphereSphereContactB != null) TxtSphereSphereContactB.Text = $"Ponto Tangencial na Esfera 2: ({contact.ContactBx}, {contact.ContactBy}, {contact.ContactBz})";

    }

    private void OnCalcAabbAabbClick(object? sender, RoutedEventArgs? e)
    {
        int aMinX = int.TryParse(AabbAMinX?.Text, out var v1) ? v1 : 0;
        int aMinY = int.TryParse(AabbAMinY?.Text, out var v2) ? v2 : 0;
        int aMinZ = int.TryParse(AabbAMinZ?.Text, out var v3) ? v3 : 0;
        int aMaxX = int.TryParse(AabbAMaxX?.Text, out var v4) ? v4 : 100;
        int aMaxY = int.TryParse(AabbAMaxY?.Text, out var v5) ? v5 : 100;
        int aMaxZ = int.TryParse(AabbAMaxZ?.Text, out var v6) ? v6 : 100;

        int bMinX = int.TryParse(AabbBMinX?.Text, out var v7) ? v7 : 90;
        int bMinY = int.TryParse(AabbBMinY?.Text, out var v8) ? v8 : 10;
        int bMinZ = int.TryParse(AabbBMinZ?.Text, out var v9) ? v9 : 10;
        int bMaxX = int.TryParse(AabbBMaxX?.Text, out var v10) ? v10 : 190;
        int bMaxY = int.TryParse(AabbBMaxY?.Text, out var v11) ? v11 : 90;
        int bMaxZ = int.TryParse(AabbBMaxZ?.Text, out var v12) ? v12 : 90;

        var contact = Ps1CollisionManifold.CollideAabbAabb(
            aMinX, aMinY, aMinZ, aMaxX, aMaxY, aMaxZ,
            bMinX, bMinY, bMinZ, bMaxX, bMaxY, bMaxZ);

        if (TxtAabbStatus != null)
        {
            TxtAabbStatus.Text = contact.HasCollision
                ? $"💥 COLISÃO DETECTADA (Sobreposição em min_axis)"
                : "🟢 SEM COLISÃO (Caixas separadas)";
            TxtAabbStatus.Foreground = contact.HasCollision
                ? Tema.Pincel("#F38BA8")
                : Tema.Pincel("#A6E3A1");
        }

        string axisName = contact.MinAxis == 0 ? "Eixo X (Menor Penetração)" : (contact.MinAxis == 1 ? "Eixo Y (Menor Penetração)" : "Eixo Z (Menor Penetração)");
        if (TxtAabbMinAxis != null) TxtAabbMinAxis.Text = $"Eixo Mínimo Isolado (min_axis): {axisName}";
        if (TxtAabbPenetration != null) TxtAabbPenetration.Text = $"Penetração no Eixo Mínimo: {contact.PenetrationQ12} unidades";
        if (TxtAabbNormal != null) TxtAabbNormal.Text = $"Normal de separação (empurra A para fora de B): ({contact.NormalX}, {contact.NormalY}, {contact.NormalZ})";
        if (TxtAabbResolution != null)
        {
            int resX = (contact.NormalX != 0) ? (contact.NormalX > 0 ? contact.PenetrationQ12 : -contact.PenetrationQ12) : 0;
            int resY = (contact.NormalY != 0) ? (contact.NormalY > 0 ? contact.PenetrationQ12 : -contact.PenetrationQ12) : 0;
            int resZ = (contact.NormalZ != 0) ? (contact.NormalZ > 0 ? contact.PenetrationQ12 : -contact.PenetrationQ12) : 0;
            TxtAabbResolution.Text = $"Para separar, mova A por ({resX}, {resY}, {resZ}) ou B pelo contrário";
        }
    }

    private void OnCalcBoxSphereClick(object? sender, RoutedEventArgs? e)
    {
        int bMinX = int.TryParse(BoxSpMinX?.Text, out var v1) ? v1 : -50;
        int bMinY = int.TryParse(BoxSpMinY?.Text, out var v2) ? v2 : -50;
        int bMinZ = int.TryParse(BoxSpMinZ?.Text, out var v3) ? v3 : -50;
        int bMaxX = int.TryParse(BoxSpMaxX?.Text, out var v4) ? v4 : 50;
        int bMaxY = int.TryParse(BoxSpMaxY?.Text, out var v5) ? v5 : 50;
        int bMaxZ = int.TryParse(BoxSpMaxZ?.Text, out var v6) ? v6 : 50;

        int spX = int.TryParse(BoxSpPosX?.Text, out var v7) ? v7 : 60;
        int spY = int.TryParse(BoxSpPosY?.Text, out var v8) ? v8 : 0;
        int spZ = int.TryParse(BoxSpPosZ?.Text, out var v9) ? v9 : 0;
        int rad = int.TryParse(BoxSpRad?.Text, out var v10) ? v10 : 25;

        var contact = Ps1CollisionManifold.CollideBoxSphere(
            bMinX, bMinY, bMinZ, bMaxX, bMaxY, bMaxZ,
            spX, spY, spZ, rad);

        if (TxtBoxSphereStatus != null)
        {
            TxtBoxSphereStatus.Text = contact.HasCollision
                ? $"💥 COLISÃO DETECTADA (Penetração: {contact.PenetrationQ12} un)"
                : "🟢 SEM COLISÃO (Esfera fora da caixa)";
            TxtBoxSphereStatus.Foreground = contact.HasCollision
                ? Tema.Pincel("#F38BA8")
                : Tema.Pincel("#A6E3A1");
        }

        // o ponto da caixa mais perto do centro (cada eixo limitado à caixa) e a distância até ele: contados aqui, com ou sem
        // colisão (o contato do Core só traz o ponto quando há colisão)
        int cx = Math.Clamp(spX, bMinX, bMaxX), cy = Math.Clamp(spY, bMinY, bMaxY), cz = Math.Clamp(spZ, bMinZ, bMaxZ);
        if (TxtBoxSphereClamp != null) TxtBoxSphereClamp.Text = $"Ponto Mais Próximo da Caixa (Clamp): ({cx}, {cy}, {cz})";
        long ddx = spX - cx, ddy = spY - cy, ddz = spZ - cz;
        int dist = (int)Math.Round(Math.Sqrt((double)((ddx * ddx) + (ddy * ddy) + (ddz * ddz))));
        if (TxtBoxSphereDist != null) TxtBoxSphereDist.Text = $"Distância Centro-Clamp: {dist} unidades";
        if (TxtBoxSpherePen != null) TxtBoxSpherePen.Text = $"Penetração da Esfera: {contact.PenetrationQ12} unidades";
        if (TxtBoxSphereNormal != null) TxtBoxSphereNormal.Text = $"Normal de Impacto: ({contact.NormalX}, {contact.NormalY}, {contact.NormalZ})";
    }

    private void OnCalcCcdSweptSphereClick(object? sender, RoutedEventArgs? e)
    {
        int pX = int.TryParse(CcdPosX?.Text, out var v1) ? v1 : -200;
        int pY = int.TryParse(CcdPosY?.Text, out var v2) ? v2 : 0;
        int pZ = int.TryParse(CcdPosZ?.Text, out var v3) ? v3 : 0;
        int vX = int.TryParse(CcdVelX?.Text, out var v4) ? v4 : 500;
        int vY = int.TryParse(CcdVelY?.Text, out var v5) ? v5 : 0;
        int vZ = int.TryParse(CcdVelZ?.Text, out var v6) ? v6 : 0;
        int rad = int.TryParse(CcdRadius?.Text, out var v7) ? v7 : 20;

        int wMinX = int.TryParse(CcdWallMinX?.Text, out var v8) ? v8 : 100;
        int wMinY = int.TryParse(CcdWallMinY?.Text, out var v9) ? v9 : -50;
        int wMinZ = int.TryParse(CcdWallMinZ?.Text, out var v10) ? v10 : -50;
        int wMaxX = int.TryParse(CcdWallMaxX?.Text, out var v11) ? v11 : 110;
        int wMaxY = int.TryParse(CcdWallMaxY?.Text, out var v12) ? v12 : 50;
        int wMaxZ = int.TryParse(CcdWallMaxZ?.Text, out var v13) ? v13 : 50;

        bool hit = Ps1CollisionManifold.DetectTunnelingSweptSphere(
            pX, pY, pZ,
            vX, vY, vZ,
            rad,
            wMinX, wMinY, wMinZ,
            wMaxX, wMaxY, wMaxZ,
            out int hitTime, out int hitX, out int hitY, out int hitZ);

        if (TxtCcdStatus != null)
        {
            TxtCcdStatus.Text = hit
                ? "🛡️ IMPACTO CONTÍNUO DETECTADO! TUNELAMENTO MITIGADO COM SUCESSO."
                : "🟢 TRAJETÓRIA LIVRE (Sem impacto na parede fina)";
            TxtCcdStatus.Foreground = hit
                ? Tema.Pincel("#A6E3A1")
                : Tema.Pincel("#89B4FA");
        }

        double timeFraction = (double)hitTime / 4096.0;
        if (TxtCcdHitTime != null) TxtCcdHitTime.Text = $"Tempo do Impacto (t contínuo): {timeFraction:F3} ({hitTime} / 4096 Q12)";
        if (TxtCcdHitPoint != null) TxtCcdHitPoint.Text = $"Ponto Exato do Impacto: ({hitX}, {hitY}, {hitZ}) [Antes de perfurar a parede]";
        if (TxtCcdMinkowski != null) TxtCcdMinkowski.Text = $"Caixa Expandida de Minkowski: [{wMinX - rad}, {wMinY - rad}, {wMinZ - rad}] até [{wMaxX + rad}, {wMaxY + rad}, {wMaxZ + rad}]";
        if (TxtCcdComparison != null)
        {
            int discretNextX = pX + vX;
            TxtCcdComparison.Text = $"Diagnóstico: Sem CCD, o projétil pularia de X={pX} para X={discretNextX} atravessando a parede [{wMinX}, {wMaxX}] sem acusar colisão. O Swept-Sphere interceptou o objeto precisamente em t={timeFraction:F3}.";
        }
    }

    private void OnCalcQuaternionClick(object? sender, RoutedEventArgs? e)
    {
        int angleDeg = int.TryParse(QuatAngleDegBox?.Text, out var v1) ? v1 : 45;
        int axX = int.TryParse(QuatAxisXBox?.Text, out var v2) ? v2 : 0;
        int axY = int.TryParse(QuatAxisYBox?.Text, out var v3) ? v3 : 4096;
        int axZ = int.TryParse(QuatAxisZBox?.Text, out var v4) ? v4 : 0;

        int vx = int.TryParse(QuatVecXBox?.Text, out var v5) ? v5 : 1000;
        int vy = int.TryParse(QuatVecYBox?.Text, out var v6) ? v6 : 0;
        int vz = int.TryParse(QuatVecZBox?.Text, out var v7) ? v7 : 0;

        int angle4096 = (int)(((long)angleDeg * 4096) / 360) & 4095;
        var q = Ps1QuatQ12.FromAxisAngle(angle4096, axX, axY, axZ).Normalize();

        q.RotateVector(vx, vy, vz, out int rx, out int ry, out int rz);

        int[,] mat = new int[3, 3];
        q.ToGteMatrix3x3(mat);

        int norma = (int)Math.Round(Math.Sqrt((double)q.W * q.W + (double)q.X * q.X + (double)q.Y * q.Y + (double)q.Z * q.Z));
        if (TxtQuatValues != null) TxtQuatValues.Text = $"Quatérnio Q12: W={q.W}, X={q.X}, Y={q.Y}, Z={q.Z}  (|q| = {norma})";
        if (TxtQuatRotatedVec != null) TxtQuatRotatedVec.Text = $"Vetor [{vx}, {vy}, {vz}] Rotacionado: ({rx}, {ry}, {rz}) [Q12]";
        if (TxtQuatGteMatrix != null)
        {
            TxtQuatGteMatrix.Text =
                $"[ {mat[0, 0],5}, {mat[0, 1],5}, {mat[0, 2],5} ]\n" +
                $"[ {mat[1, 0],5}, {mat[1, 1],5}, {mat[1, 2],5} ]\n" +
                $"[ {mat[2, 0],5}, {mat[2, 1],5}, {mat[2, 2],5} ]";
        }
    }

    private void OnQuatRotY15Click(object? sender, RoutedEventArgs? e)
    {
        int curAngle = int.TryParse(QuatAngleDegBox?.Text, out var v) ? v : 0;
        curAngle = (curAngle + 15) % 360;
        if (QuatAngleDegBox != null) QuatAngleDegBox.Text = curAngle.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (QuatAxisXBox != null) QuatAxisXBox.Text = "0";
        if (QuatAxisYBox != null) QuatAxisYBox.Text = "4096";
        if (QuatAxisZBox != null) QuatAxisZBox.Text = "0";
        OnCalcQuaternionClick(null, null);
    }

    private void OnQuatRotX15Click(object? sender, RoutedEventArgs? e)
    {
        int curAngle = int.TryParse(QuatAngleDegBox?.Text, out var v) ? v : 0;
        curAngle = (curAngle + 15) % 360;
        if (QuatAngleDegBox != null) QuatAngleDegBox.Text = curAngle.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (QuatAxisXBox != null) QuatAxisXBox.Text = "4096";
        if (QuatAxisYBox != null) QuatAxisYBox.Text = "0";
        if (QuatAxisZBox != null) QuatAxisZBox.Text = "0";
        OnCalcQuaternionClick(null, null);
    }

    private void OnQuatResetClick(object? sender, RoutedEventArgs? e)
    {
        if (QuatAngleDegBox != null) QuatAngleDegBox.Text = "0";
        if (QuatAxisXBox != null) QuatAxisXBox.Text = "0";
        if (QuatAxisYBox != null) QuatAxisYBox.Text = "4096";
        if (QuatAxisZBox != null) QuatAxisZBox.Text = "0";
        OnCalcQuaternionClick(null, null);
    }

    /// <summary>
    /// A tabela de referência dos endereços e dos bits do hardware (Ps1HardwareRegisters), com o nome do psx-spx ("I/O Map",
    /// "Interrupts", "DMA Channels", "Memory Map"). Nada é lido do console: os estados de cada registrador não aparecem,
    /// porque dependem do jogo e o Studio não os mede.
    /// </summary>
    private void OnSimulateHardwareRegistersClick(object? sender, RoutedEventArgs? e)
    {
        if (TxtRegistersLog == null) return;
        var c = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("TABELA DE REFERÊNCIA (psx-spx): endereços e bits do hardware. Nada aqui é lido do console ou do emulador.");
        sb.AppendLine("------------------------------------------------------------------------------------------------");
        sb.AppendLine(c, $"RAM principal      {Ps1HardwareRegisters.RamBase:X8}h  {Ps1HardwareRegisters.RamSize / 1024} KB");
        sb.AppendLine(c, $"Scratchpad         {Ps1HardwareRegisters.ScratchpadBase:X8}h  {Ps1HardwareRegisters.ScratchpadSize} bytes (o cache de dados como RAM)");
        sb.AppendLine(c, $"BIOS (ROM)         {Ps1HardwareRegisters.BiosBase:X8}h  {Ps1HardwareRegisters.BiosSize / 1024} KB (o ponto de entrada no reset)");
        sb.AppendLine(c, $"Início da E/S      {Ps1HardwareRegisters.IoBase:X8}h");
        sb.AppendLine(c, $"I_STAT             {Ps1HardwareRegisters.RegIStat:X8}h  (o estado das interrupções)");
        sb.AppendLine(c, $"I_MASK             {Ps1HardwareRegisters.RegIMask:X8}h  (a máscara das interrupções)");
        sb.AppendLine(c, $"DPCR               {Ps1HardwareRegisters.RegDpcr:X8}h  (a prioridade do DMA; no reset vale 07654321h)");
        sb.AppendLine(c, $"DICR               {Ps1HardwareRegisters.RegDicr:X8}h  (as interrupções do DMA)");
        sb.AppendLine(c, $"Timers 0, 1 e 2    {Ps1HardwareRegisters.RegTimer0Current:X8}h, {Ps1HardwareRegisters.RegTimer1Current:X8}h, {Ps1HardwareRegisters.RegTimer2Current:X8}h  (o valor atual de cada um)");
        sb.AppendLine(c, $"GP0 e GP1 (GPU)    {Ps1HardwareRegisters.RegGp0:X8}h e {Ps1HardwareRegisters.RegGp1:X8}h");
        sb.AppendLine(c, $"SPU                {Ps1HardwareRegisters.RegSpuBase:X8}h  (a voz 0; cada voz ocupa 10h)");
        sb.AppendLine("------------------------------------------------------------------------------------------------");
        sb.AppendLine("Bits do I_STAT / I_MASK:");
        foreach (var (bit, nome) in Interrupcoes)
            sb.AppendLine(c, $"  bit {bit,2}  {nome}");
        sb.AppendLine("Canais de DMA:");
        foreach (var (canal, nome) in CanaisDma)
            sb.AppendLine(c, $"  {canal}  {nome}");
        TxtRegistersLog.Text = sb.ToString();
        AppendLog("📟 [LABORATÓRIO]: tabela dos registradores (endereços e bits do psx-spx; nada lido do console).");
    }

    /// <summary>Os bits do I_STAT na ordem do psx-spx ("Interrupts"), com a máscara do Core.</summary>
    internal static readonly (int Bit, string Nome)[] Interrupcoes =
    [
        (BitDe(Ps1HardwareRegisters.IrqVBlank), "IRQ0 VBLANK"), (BitDe(Ps1HardwareRegisters.IrqGpu), "IRQ1 GPU"),
        (BitDe(Ps1HardwareRegisters.IrqCdRom), "IRQ2 CDROM"), (BitDe(Ps1HardwareRegisters.IrqDma), "IRQ3 DMA"),
        (BitDe(Ps1HardwareRegisters.IrqTimer0), "IRQ4 TMR0"), (BitDe(Ps1HardwareRegisters.IrqTimer1), "IRQ5 TMR1"),
        (BitDe(Ps1HardwareRegisters.IrqTimer2), "IRQ6 TMR2"), (BitDe(Ps1HardwareRegisters.IrqPad), "IRQ7 controle e cartão"),
        (BitDe(Ps1HardwareRegisters.IrqSio), "IRQ8 SIO"), (BitDe(Ps1HardwareRegisters.IrqSpu), "IRQ9 SPU"),
        (BitDe(Ps1HardwareRegisters.IrqPio), "IRQ10 lightpen e PIO"),
    ];

    /// <summary>Os canais de DMA na ordem do psx-spx ("DMA Channels"), com o número do Core.</summary>
    internal static readonly (int Canal, string Nome)[] CanaisDma =
    [
        (Ps1HardwareRegisters.DmaChannelMdecIn, "MDECin"), (Ps1HardwareRegisters.DmaChannelMdecOut, "MDECout"),
        (Ps1HardwareRegisters.DmaChannelGpu, "GPU"), (Ps1HardwareRegisters.DmaChannelCdRom, "CDROM"),
        (Ps1HardwareRegisters.DmaChannelSpu, "SPU"), (Ps1HardwareRegisters.DmaChannelPio, "PIO"),
        (Ps1HardwareRegisters.DmaChannelOtc, "OTC"),
    ];

    private static int BitDe(uint mascara) => System.Numerics.BitOperations.TrailingZeroCount(mascara);

    #endregion

    #region GTE Fog, VAB SPU Bank, DMA Arbiter & Memory Card (Bloco 2/4)

    private void Bloco2()
    {
        if (TabBlock2Silicon != null && LabTabs != null)
        {
            LabTabs.SelectedItem = TabBlock2Silicon;
            AppendLog("🌫️ [SILÍCIO PS1]: Aba de GTE Fog, VAB Sound Bank, Árbitro DMA e Memory Card aberta (F8).");
            UpdateStatus("🌫️ Inspetor de Silício (Bloco 2/4) Ativo");
            OnCalcFogClick(null, null);
            OnCalcVabMemoryClick(null, null);
        }
    }

    private void OnCalcFogClick(object? sender, RoutedEventArgs? e)
    {
        int nearZ = int.TryParse(FogNearZ?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var nz) ? nz : 200;
        int farZ = int.TryParse(FogFarZ?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var fz) ? fz : 500;
        int h = int.TryParse(FogScreenH?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var sh) ? sh : 240;
        int sz = int.TryParse(FogVertexSz?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var vsz) ? vsz : 250;

        byte vr = byte.TryParse(FogVertR?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var r1) ? r1 : (byte)255;
        byte vg = byte.TryParse(FogVertG?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var g1) ? g1 : (byte)200;
        byte vb = byte.TryParse(FogVertB?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var b1) ? b1 : (byte)50;

        byte fr = byte.TryParse(FogFarR?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var r2) ? r2 : (byte)20;
        byte fg = byte.TryParse(FogFarG?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var g2) ? g2 : (byte)20;
        byte fb = byte.TryParse(FogFarB?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var b2) ? b2 : (byte)35;

        Ps1GteDepthQueuing.ComputeFogCoefficients(nearZ, farZ, h, out short dqa, out int dqb);
        int p = Ps1GteDepthQueuing.EvaluateDepthCueFactor(dqa, dqb, h, sz);
        Ps1GteDepthQueuing.ApplyDepthCueColor(p, vr, vg, vb, fr, fg, fb, out byte outR, out byte outG, out byte outB);

        if (TxtFogCoefficients != null)
        {
            TxtFogCoefficients.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Registradores GTE (formato do hardware): DQA = {0} (0x{1:X4}, 1.7.8) | DQB = 0x{2:X8} (24 bits de fração)",
                dqa, (ushort)dqa, dqb);
            if (!Ps1GteDepthQueuing.IsValidRange(nearZ, farZ))
            {
                TxtFogCoefficients.Text += "\nFaixa inválida para SetFogNearFar (0 < near, far < 65536, far - near >= 100): neblina desligada.";
            }
            else if (nearZ * 2 < h)
            {
                TxtFogCoefficients.Text += "\nAviso: near < H/2. A divisão da GTE (H/SZ) satura em 1FFFFh abaixo de SZ = H/2 e a neblina fica errada perto da câmera.";
            }
        }

        if (TxtFogFactorP != null)
        {
            double pct = (p / 4096.0) * 100.0;
            TxtFogFactorP.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Fator IR0 da GTE: {0} / 4096 ({1:F1}% névoa aplicada)", p, pct);
        }

        if (TxtFogColorResult != null)
        {
            TxtFogColorResult.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Cor Final Interpolar: R={0} G={1} B={2}", outR, outG, outB);
        }

        if (BorderFogColorPreview != null)
        {
            BorderFogColorPreview.Background = new SolidColorBrush(Color.FromRgb(outR, outG, outB));
        }

        if (TxtFogColorHex != null)
        {
            TxtFogColorHex.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", outR, outG, outB);
            TxtFogColorHex.Foreground = (outR + outG + outB > 380) ? new SolidColorBrush(Colors.Black) : new SolidColorBrush(Colors.White);
        }
    }

    private void OnCalcVabMemoryClick(object? sender, RoutedEventArgs? e)
    {
        uint waveSize = uint.TryParse(VabWaveformSizeBox?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var ws) ? ws : 245760;
        int reverbMode = VabReverbModeCombo?.SelectedIndex ?? 5;

        bool fits = Ps1VabSoundBank.ComputeMemoryLayout(waveSize, reverbMode, out uint baseAddr, out uint freeRam, out uint reverbBytes);

        if (TxtVabSpuStatus != null)
        {
            TxtVabSpuStatus.Text = fits ? "Status: ✔ Orçamento Aprovado (Cabe na Sound RAM de 512 KB)" : "Status: ✖ ERRO: Transbordo de Sound RAM (Excede 512 KB)";
            TxtVabSpuStatus.Foreground = new SolidColorBrush(fits ? Color.Parse("#A6E3A1") : Color.Parse("#F38BA8"));
        }

        if (TxtVabBaseAddr != null)
        {
            TxtVabBaseAddr.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Endereço Base .VB: 0x{0:X6} (após 4.096 Bytes reservados do sistema)", baseAddr);
        }

        if (TxtVabReverbSize != null)
        {
            TxtVabReverbSize.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Work Area de Reverb (Modo {0}): {1} Bytes ({2:F1} KB alocados no topo da SPU)",
                reverbMode, reverbBytes, reverbBytes / 1024.0);
        }

        if (TxtVabFreeRam != null)
        {
            TxtVabFreeRam.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Sound RAM Livre Restante: {0} Bytes ({1:F1} KB úteis)", freeRam, freeRam / 1024.0);
        }
    }

    private void OnGenerateSaveBlockClick(object? sender, RoutedEventArgs? e)
    {
        string title = TxtSaveGameTitle?.Text ?? "PS1 SAVE";
        byte[] block = new byte[MemoryCardFormat.BlockSize];
        MemoryCardFormat.BuildSaveHeader(new SaveHeaderInfo(title, new ushort[16], [new byte[128]])).CopyTo(block, 0);
        byte[] card = MemoryCardFormat.BuildCardImage([new MemoryCardFile("BASLUS-00000DEMO", block)]);
        var (problems, _) = MemoryCardFormat.Validate(card);

        if (TxtSaveStatus != null)
        {
            TxtSaveStatus.Text = problems.Count == 0
                ? "Status: ✔ Bloco 'SC' montado e validado numa imagem de cartão (formato psx-spx)"
                : "Status: ✖ " + string.Join("; ", problems);
            TxtSaveStatus.Foreground = Tema.Pincel(problems.Count == 0 ? "#A6E3A1" : "#F38BA8");
        }
        if (TxtSaveMagic != null)
        {
            TxtSaveMagic.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Magic: '{0}{1}' | Tipo: 0x{2:X2} (1 quadro) | Blocos: {3}", (char)block[0], (char)block[1], block[2], block[3]);
        }
        if (TxtSaveChecksum != null)
        {
            TxtSaveChecksum.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Checksum XOR do quadro de diretório (bloco 1): 0x{0:X2}", card[MemoryCardFormat.FrameSize + 127]);
        }
    }


    private void Bloco3()
    {
        if (TabBlock3Silicon != null && LabTabs != null)
        {
            LabTabs.SelectedItem = TabBlock3Silicon;
            AppendLog("💿 [SILÍCIO PS1]: Aba de CD-XA Streaming, CdlFILTER, Cinema STR e I-Cache aberta (F9).");
            UpdateStatus("💿 Inspetor de Silício (Bloco 3/4) Ativo");
            OnCalcCdXaInterleaveClick(null, null);
            AnalyzeStr();
            OnCheckICacheConflictClick(null, null);
        }
    }

    private void OnCalcCdXaInterleaveClick(object? sender, RoutedEventArgs? e)
    {
        bool is2x = (CdXaSpeedCombo?.SelectedIndex ?? 0) == 0;
        bool is18k = (CdXaSampleRateCombo?.SelectedIndex ?? 0) == 1;
        bool isStereo = (CdXaStereoCombo?.SelectedIndex ?? 0) == 0;
        byte chan = byte.TryParse(CdXaActiveChannelBox?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var ch) ? ch : (byte)0;

        int leftVol = int.TryParse(CdMixVolLeft?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var vl) ? vl : 32767;
        int rightVol = int.TryParse(CdMixVolRight?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var vr) ? vr : 32767;
        var (clampedLeft, clampedRight) = Ps1Engine.Core.CdRom.Ps1CdXaStreamer.ClampSpuCdVolume(leftVol, rightVol);

        int gap = Ps1Engine.Core.CdRom.Ps1CdXaStreamer.GetInterleaveGap(is2x, is18k, isStereo);
        int totalChannels = gap;

        if (TxtCdXaGapRatio != null)
        {
            TxtCdXaGapRatio.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Razão de Setores: 1 setor de áudio a cada {0} de gap (Proporção 1:{1})", gap - 1, gap);
        }

        if (TxtCdXaChannelsMax != null)
        {
            TxtCdXaChannelsMax.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Capacidade do Disco: {0} Canais de Áudio Intercalados Simultâneos", totalChannels);
        }

        if (TxtCdXaFilterConfig != null)
        {
            TxtCdXaFilterConfig.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Filtro de Hardware: CdlFILTER(file=1, chan={0}) | Modo: CdlModeSpeed|RT|SF|Size1", chan);
        }

        if (TxtCdXaVolumeStatus != null)
        {
            TxtCdXaVolumeStatus.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Volume SPU CD-Mixer: Left={0} | Right={1} (Escala 0..0x7FFF)", clampedLeft, clampedRight);
        }

        if (TxtCdXaSubheaderDump != null)
        {
            byte submode = (byte)(Ps1Engine.Core.CdRom.Ps1CdXaSubmode.Audio | Ps1Engine.Core.CdRom.Ps1CdXaSubmode.RealTime | Ps1Engine.Core.CdRom.Ps1CdXaSubmode.Form2);
            TxtCdXaSubheaderDump.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Subheader Validado: File=0x01 | Chan=0x{0:X2} | Submode=0x{1:X2} (Audio|RT|Form2) | Coding=0x{2:X2}",
                chan, submode, XaCodingInfo(isStereo, is18k));
        }
    }

    /// <summary>O 4º byte do subcabeçalho XA (psx-spx, "Codinginfo"): bit 0 = estéreo, bit 2 = 18900 Hz, 4 bits por amostra.</summary>
    internal static int XaCodingInfo(bool stereo, bool is18k) => (stereo ? 0x01 : 0x00) | (is18k ? 0x04 : 0x00);

    /// <summary>
    /// Analisador de .STR real (DT-47): lê o .str convertido de um vídeo do projeto, conta setores de vídeo e de som,
    /// pedaços por quadro e mostra a intercalação dos primeiros setores e o cabeçalho de 32 bytes do quadro escolhido,
    /// pelo mesmo leitor de cabeçalho do Core (Ps1CdXaStreamer.TryParseStrHeader).
    /// </summary>
    private void OnAnalyzeStrClick(object? sender, RoutedEventArgs? e) => AnalyzeStr();

    internal bool AnalyzeStr()
    {
        if (StrVideoCombo != null)
        {
            var ids = _videos().Videos.Select(v => v.Id).ToList();
            if (StrVideoCombo.ItemsSource is not List<string> old || !old.SequenceEqual(ids))
            {
                StrVideoCombo.ItemsSource = ids;
                if (ids.Count > 0) StrVideoCombo.SelectedIndex = 0;
            }
        }
        string? id = StrVideoCombo?.SelectedItem as string;
        string? path = id != null && _pasta() is { } dir ? Ps1Engine.Core.Video.VideosFile.StrPath(dir, id) : null;
        if (path == null || !File.Exists(path))
        {
            if (TxtStrStatus != null) TxtStrStatus.Text = id == null ? "O projeto não tem vídeos (aba Vídeos)." : $"O vídeo {id} ainda não foi convertido.";
            return false;
        }
        byte[] data = File.ReadAllBytes(path);
        Ps1Engine.Core.Video.StrInfo info = Ps1Engine.Core.Video.StrFile.Read(data);
        uint want = uint.TryParse(StrFrameNumberBox?.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out uint fn) ? fn : 1;
        var sb = new System.Text.StringBuilder();
        Ps1Engine.Core.CdRom.Ps1StrSectorHeader? found = null;
        int foundChunks = 0;
        const int S = Ps1Engine.Core.Video.StrFile.SectorSize;
        for (int i = 0; i < data.Length / S; i++)
        {
            byte submode = data[i * S + 2];
            bool audio = (submode & 0x24) == 0x24;
            if (i < 48) sb.Append(audio ? 'A' : 'V');
            if (audio) continue;
            if (Ps1Engine.Core.CdRom.Ps1CdXaStreamer.TryParseStrHeader(data.AsSpan(i * S + 8, 2048), out var h) && h.FrameNumber == want)
            {
                found ??= h;
                foundChunks++;
            }
        }
        if (TxtStrLayout != null) TxtStrLayout.Text = "Primeiros 48 setores (V = vídeo, A = som XA):\n" + sb;
        if (TxtStrStatus != null)
        {
            TxtStrStatus.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0}: {1} quadros {2}x{3}, {4} setores ({5} de vídeo, {6} de som), {7:0.0} s em velocidade dupla{8}",
                id, info.Frames, info.Width, info.Height, info.Sectors, info.VideoSectors, info.AudioSectors, info.Seconds, info.Ok ? string.Empty : " — " + string.Join("; ", info.Problems));
            TxtStrStatus.Foreground = Tema.Pincel(info.Ok ? "#A6E3A1" : "#F38BA8");
        }
        if (TxtStrMagic != null)
        {
            TxtStrMagic.Text = found is { } hh
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Quadro {0}: StSTATUS 0x{1:X4} | StTYPE 0x{2:X4} | {3} pedaços (lidos {4}) | {5} bytes comprimidos | {6}x{7} | cabeçalho válido (Filefrmt)",
                    hh.FrameNumber, hh.Status, hh.Type, hh.SectorCount, foundChunks, hh.FrameSizeBytes, hh.Width, hh.Height)
                : $"O quadro {want} não existe neste vídeo (1 a {info.Frames}).";
        }
        if (TxtStrDecodedChannel != null && found is { } h2) TxtStrDecodedChannel.Text = $"Canal do stream (StTYPE bits 10..14): {h2.Channel}";
        if (TxtStrRingBufferState != null)
        {
            TxtStrRingBufferState.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "No jogo (fmv.c): 2 buffers de quadro (160 KB cada) nas arenas das salas; até 16 pedaços (32 KB) por quadro comprimido.");
        }
        if (TxtStrSetoresPorQuadro != null && info.Frames > 0 && info.Seconds > 0)
        {
            double fps = info.Frames / info.Seconds;
            TxtStrSetoresPorQuadro.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Em velocidade dupla o leitor entrega 150 setores por segundo (psx-spx): a {0:0.#} quadros/s são {1:0.#} setores por quadro (o guia PAL da Sony: 30 fps = 5, 15 fps = 10).",
                fps, 150.0 / fps);
        }
        return found != null;
    }

    private void OnCheckICacheConflictClick(object? sender, RoutedEventArgs? e)
    {
        string addrStrA = (TxtICacheFuncA?.Text ?? "0x80010040").Replace("0x", "", StringComparison.OrdinalIgnoreCase).Trim();
        string addrStrB = (TxtICacheFuncB?.Text ?? "0x80021040").Replace("0x", "", StringComparison.OrdinalIgnoreCase).Trim();

        uint addrA = uint.TryParse(addrStrA, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var a1) ? a1 : 0x80010040;
        uint addrB = uint.TryParse(addrStrB, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var b1) ? b1 : 0x80021040;

        int lineA = Ps1Engine.Core.CdRom.Ps1CdXaStreamer.ICacheLine(addrA), lineB = Ps1Engine.Core.CdRom.Ps1CdXaStreamer.ICacheLine(addrB);
        uint tagA = Ps1Engine.Core.CdRom.Ps1CdXaStreamer.ICacheTag(addrA), tagB = Ps1Engine.Core.CdRom.Ps1CdXaStreamer.ICacheTag(addrB);

        bool conflict = Ps1Engine.Core.CdRom.Ps1CdXaStreamer.CheckICacheThrashing(addrA, addrB);

        if (TxtICacheSlotA != null)
        {
            TxtICacheSlotA.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Função A: 0x{0:X8} -> linha {1:X2}h do i-Cache (bits 11..4), etiqueta {2:X5}h (bits 31..12)", addrA, lineA, tagA);
        }

        if (TxtICacheSlotB != null)
        {
            TxtICacheSlotB.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Função B: 0x{0:X8} -> linha {1:X2}h do i-Cache (bits 11..4), etiqueta {2:X5}h (bits 31..12)", addrB, lineB, tagB);
        }

        if (TxtICacheResult != null)
        {
            if (conflict)
            {
                TxtICacheResult.Text = "⚠️ Conflito: a mesma linha com etiquetas diferentes. Chamadas alternadas num laço tiram uma à outra do cache a cada vez.";
                TxtICacheResult.Foreground = Tema.Pincel("#F38BA8");
            }
            else
            {
                TxtICacheResult.Text = lineA == lineB
                    ? "✔ Sem conflito: o mesmo bloco de 16 bytes (a mesma linha e a mesma etiqueta)."
                    : "✔ Sem conflito: as funções caem em linhas diferentes do i-Cache.";
                TxtICacheResult.Foreground = Tema.Pincel("#A6E3A1");
            }
        }
    }

    #endregion

    #region Bloco 4/4 - Controles Especializados, CD Speed Guard, PAL/NTSC e Reverb SPU

    private int _cdCurrentSpeed = 2;
    private int _cdGuardCountdown;
    private bool _cdHeadMovementLocked;
    private bool _isPalMode;

    private void Bloco4()
    {
        if (TabBlock4Silicon != null && LabTabs != null)
        {
            LabTabs.SelectedItem = TabBlock4Silicon;
            AppendLog("🎮 [BLOCO 4/4]: Inspetor de Controles (DualShock/NeGcon), CD Guard, PAL/NTSC e Reverb SPU ativado.");
            UpdateStatus("🎮 Inspetor de Controles, CD Guard, PAL/NTSC e Reverb SPU Ativo (F10)");
        }
    }

    private void OnToggleDualShockMotorsClick(object? sender, RoutedEventArgs? e)
    {
        if (ChkSmallMotor != null && SliderLargeMotor != null)
        {
            bool currentSmall = ChkSmallMotor.IsChecked == true;
            ChkSmallMotor.IsChecked = !currentSmall;
            SliderLargeMotor.Value = currentSmall ? 0 : 180;
            UpdateDualShockActuatorState();
        }
    }

    private void OnDualshockMotorChanged(object? sender, RoutedEventArgs? e)
    {
        UpdateDualShockActuatorState();
    }

    private void OnDualshockMotorChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        UpdateDualShockActuatorState();
    }

    private void UpdateDualShockActuatorState()
    {
        bool smallOn = ChkSmallMotor?.IsChecked == true;
        int largeVal = SliderLargeMotor != null ? (int)SliderLargeMotor.Value : 0;

        if (TxtLargeMotorVal != null)
        {
            TxtLargeMotorVal.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Intensidade: {0} / 255 ({1:F0}%)", largeVal, (largeVal * 100.0) / 255.0);
        }

        if (TxtDualShockWatchdogStatus != null)
        {
            if (smallOn || largeVal > 0)
            {
                TxtDualShockWatchdogStatus.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Motores: pequeno (M2, xx bit 0) = {0} | grande (M1, yy) = {1:X2}h{2}", smallOn ? "1" : "0", largeVal,
                    largeVal > 0 && largeVal < 0x50 ? " (abaixo de ~50h o motor grande pode não começar a girar)" : "");
                TxtDualShockWatchdogStatus.Foreground = Tema.Pincel("#A6E3A1");
            }
            else
            {
                TxtDualShockWatchdogStatus.Text = "Motores parados (xx = 0, yy = 00h)";
                TxtDualShockWatchdogStatus.Foreground = Tema.Pincel(Tema.Texto3);
            }
        }
    }

    private void OnSimulateWatchdogTimeoutClick(object? sender, RoutedEventArgs? e)
    {
        if (ChkSmallMotor != null) ChkSmallMotor.IsChecked = false;
        if (SliderLargeMotor != null) SliderLargeMotor.Value = 0;

        if (TxtDualShockWatchdogStatus != null)
        {
            TxtDualShockWatchdogStatus.Text = "Motores parados (xx = 0, yy = 00h)";
            TxtDualShockWatchdogStatus.Foreground = Tema.Pincel(Tema.Texto3);
        }
    }

    private void OnNegconTwistChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (SliderNegconTwist == null || TxtNegconTwistOut == null) return;
        byte raw = (byte)SliderNegconTwist.Value;
        short q12 = Ps1Engine.Core.Controllers.Ps1ControllerPalSubsystem.CalibrateNegconTwist(raw);

        string label = q12 == 0 ? " (Centro/Deadzone)" : (q12 > 0 ? " (Direita)" : " (Esquerda)");
        TxtNegconTwistOut.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "Twist Raw: {0} | Q12 Calibrado: {1}{2}", raw, q12, label);
    }

    private void OnNegconBtnChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (SliderNegconBtnI != null && TxtNegconBtnIOut != null)
        {
            byte rawI = (byte)SliderNegconBtnI.Value;
            short q12I = Ps1Engine.Core.Controllers.Ps1ControllerPalSubsystem.CalibrateNegconButton(rawI);
            TxtNegconBtnIOut.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Botão I Raw: {0} | Q12: {1} ({2:F0}%)", rawI, q12I, (q12I * 100.0) / 4096.0);
        }

        if (SliderNegconBtnII != null && TxtNegconBtnIIOut != null)
        {
            byte rawII = (byte)SliderNegconBtnII.Value;
            short q12II = Ps1Engine.Core.Controllers.Ps1ControllerPalSubsystem.CalibrateNegconButton(rawII);
            TxtNegconBtnIIOut.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Botão II Raw: {0} | Q12: {1} ({2:F0}%)", rawII, q12II, (q12II * 100.0) / 4096.0);
        }
    }

    private void OnTestCdSpeedGuardClick(object? sender, RoutedEventArgs? e)
    {
        OnSwitchCdTo1xClick(null, null);
    }

    private void OnSwitchCdTo1xClick(object? sender, RoutedEventArgs? e)
    {
        _cdCurrentSpeed = 1;
        _cdGuardCountdown = Ps1Engine.Core.Controllers.Ps1ControllerPalSubsystem.CdSpeedSwitchGuardFrames;
        _cdHeadMovementLocked = true;
        UpdateCdGuardUI();
        AppendLog("💿 [LABORATÓRIO]: leitor em 1x (75 setores/s). Espera de 4 vsyncs antes de mover a cabeça (CDSWITCH: mais de 3).");
    }

    private void OnSwitchCdTo2xClick(object? sender, RoutedEventArgs? e)
    {
        _cdCurrentSpeed = 2;
        _cdGuardCountdown = Ps1Engine.Core.Controllers.Ps1ControllerPalSubsystem.CdSpeedSwitchGuardFrames;
        _cdHeadMovementLocked = true;
        UpdateCdGuardUI();
        AppendLog("💿 [LABORATÓRIO]: leitor em 2x (150 setores/s). Espera de 4 vsyncs antes de mover a cabeça (CDSWITCH: mais de 3).");
    }

    private void OnAdvanceVsyncCdGuardClick(object? sender, RoutedEventArgs? e)
    {
        if (_cdGuardCountdown > 0)
        {
            _cdGuardCountdown--;
            if (_cdGuardCountdown == 0)
            {
                _cdHeadMovementLocked = false;
            }
        }
        UpdateCdGuardUI();
    }

    private void UpdateCdGuardUI()
    {
        if (TxtCdCurrentSpeed != null)
        {
            TxtCdCurrentSpeed.Text = _cdCurrentSpeed == 2
                ? "Velocidade: 2x (150 setores/s de 2048 bytes = 300 KB/s)"
                : "Velocidade: 1x (75 setores/s de 2048 bytes = 150 KB/s)";
        }

        if (TxtCdGuardCountdown != null)
        {
            TxtCdGuardCountdown.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Contador de Segurança: {0} V-Syncs restantes", _cdGuardCountdown);
        }

        if (TxtCdGuardStatus != null)
        {
            if (_cdHeadMovementLocked)
            {
                TxtCdGuardStatus.Text = "⏳ Esperando: a velocidade acabou de trocar (CDSWITCH: mais de 3 vsyncs antes de mover a cabeça)";
                TxtCdGuardStatus.Foreground = Tema.Pincel("#F38BA8");
            }
            else
            {
                TxtCdGuardStatus.Text = "✔ Já pode mover a cabeça (Seek/Read)";
                TxtCdGuardStatus.Foreground = Tema.Pincel("#A6E3A1");
            }
        }
    }

    private void OnTryCdHeadMoveClick(object? sender, RoutedEventArgs? e)
    {
        if (TxtCdHeadMoveResult == null) return;

        if (_cdHeadMovementLocked)
        {
            TxtCdHeadMoveResult.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "❌ Ainda não: faltam {0} vsync(s) (o risco da nota CDSWITCH: a cabeça descontrolar e bater no batente).", _cdGuardCountdown);
            TxtCdHeadMoveResult.Foreground = Tema.Pincel("#F38BA8");
            AppendLog("⚠️ [LABORATÓRIO]: Seek/Read pedido antes da espera da troca de velocidade.");
        }
        else
        {
            TxtCdHeadMoveResult.Text = "✔ Depois da espera: o Seek/Read pode ir para o leitor.";
            TxtCdHeadMoveResult.Foreground = Tema.Pincel("#A6E3A1");
            AppendLog("✔ [LABORATÓRIO]: Seek/Read depois da espera.");
        }
    }

    private void OnSelectNtscClick(object? sender, RoutedEventArgs? e)
    {
        _isPalMode = false;
        UpdateVideoRegionUI();
    }

    private void OnSelectPalClick(object? sender, RoutedEventArgs? e)
    {
        _isPalMode = true;
        UpdateVideoRegionUI();
    }

    private void UpdateVideoRegionUI()
    {
        if (BtnSelectNtsc != null && BtnSelectPal != null)
        {
            BtnSelectNtsc.Background = Tema.Pincel(_isPalMode ? "#1E1E2E" : "#45475A");
            BtnSelectPal.Background = Tema.Pincel(_isPalMode ? "#45475A" : "#1E1E2E");
        }

        if (TxtVideoRegionInfo != null)
        {
            TxtVideoRegionInfo.Text = _isPalMode
                ? "Região Ativa: PAL (50 Hz) | 320x256 | 625 Linhas Raster"
                : "Região Ativa: NTSC (60 Hz) | 320x240 | 525 Linhas Raster";
            TxtVideoRegionInfo.Foreground = Tema.Pincel(_isPalMode ? "#FAB387" : "#A6E3A1");
        }

        if (TxtDeltaTimeScaleInfo != null)
        {
            int scale = Ps1Engine.Core.Controllers.Ps1ControllerPalSubsystem.GetDeltaTimeScaleQ16(_isPalMode);
            TxtDeltaTimeScaleInfo.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Fator de Escala Física Q16.16: 0x{0:X8} ({1:F3}x)", scale, scale / 65536.0);
        }

        var (sx, sy, sw, sh) = Ps1Engine.Core.Controllers.Ps1ControllerPalSubsystem.GetActionSafeArea(_isPalMode);
        if (TxtActionSafeArea != null)
        {
            TxtActionSafeArea.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Área segura (o guia PAL: nada importante a menos de 8 a 16 px das bordas; aqui 16): X={0}, Y={1}, W={2}, H={3}", sx, sy, sw, sh);
        }

        if (TxtVramOffsetInfo != null)
        {
            TxtVramOffsetInfo.Text = _isPalMode
                ? "VRAM Display Offset: SetDefDispEnv(&disp, 0, 0, 320, 256)"
                : "VRAM Display Offset: SetDefDispEnv(&disp, 0, 0, 320, 240)";
        }
    }

    private void OnReverbModeSelectionChanged(object? sender, SelectionChangedEventArgs? e)
    {
        if (CmbReverbMode == null) return;
        int modeIdx = CmbReverbMode.SelectedIndex;
        var mode = (Ps1Engine.Core.Controllers.Ps1ReverbMode)modeIdx;

        var (size, startAddr, freeRam) = Ps1Engine.Core.Controllers.Ps1ControllerPalSubsystem.CalculateSpuMemoryMap(mode);

        if (TxtReverbAllocSize != null)
        {
            TxtReverbAllocSize.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Tamanho da Área de Trabalho: {0:N0} bytes (0x{1:X})", size, size);
        }

        if (TxtReverbStartAddr != null)
        {
            TxtReverbStartAddr.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Endereço Inicial (Topo da RAM): 0x{0:X5}", startAddr);
        }

        if (TxtSpuFreeRam != null)
        {
            TxtSpuFreeRam.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "SPU RAM Livre para VAGs: {0:N0} bytes / 512 KB", freeRam);
        }
    }

    private void OnVagCountTextChanged(object? sender, TextChangedEventArgs? e)
    {
        if (TxtVagSampleCount == null || TxtVagClearSavings == null) return;
        if (int.TryParse(TxtVagSampleCount.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int count))
        {
            int savings = Ps1Engine.Core.Controllers.Ps1ControllerPalSubsystem.CalculateVagClearBlockSavings(count);
            TxtVagClearSavings.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Economia Estimada de SPU RAM: {0:N0} bytes ({1:F2} KB)", savings, savings / 1024.0);
        }
    }

    #endregion
}
