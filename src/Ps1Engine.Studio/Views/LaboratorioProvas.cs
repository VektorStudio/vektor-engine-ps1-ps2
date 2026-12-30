namespace Ps1Engine.Studio.Views;

/// <summary>
/// A lista das provas do Laboratório (decisão D4, 2026-10-16): cada painel, os números que ele mostra, a fonte
/// independente contra a qual eles são conferidos e o teste que confere (em tests/Ps1Engine.Tests). Sem teste = sem
/// fonte, e a tela diz isso. O LaboratorioTests confere que cada teste citado existe; a aba 📜 Provas mostra esta lista e
/// o docs/LABORATORIO.md a repete para quem lê fora do Studio.
/// </summary>
public static class LaboratorioProvas
{
    /// <param name="Painel">A sub-aba do Laboratório.</param>
    /// <param name="Numeros">O que a tela mostra.</param>
    /// <param name="Fonte">A referência independente (a conta refeita de outro jeito, o psx-spx ou a nota técnica).</param>
    /// <param name="Testes">Os testes que conferem ("Classe.Metodo"); vazio = não provado.</param>
    public sealed record Prova(string Painel, string Numeros, string Fonte, string[] Testes);

    public static readonly Prova[] Todas =
    [
        new("🔴 Esfera vs Esfera", "colisão, distância, penetração, normal e os pontos de contato",
            "a geometria em ponto flutuante (double)",
            ["LaboratorioTests.EsferaContraEsferaNaTelaBateComAGeometria", "ReferenceMathTests.SphereContactMatchesDoubleGeometryOnRandomPairs"]),
        new("📦 AABB vs AABB", "colisão, eixo mínimo, penetração, normal e o vetor de resolução",
            "a força bruta: empurrar a caixa de 1 em 1 unidade até separar",
            ["LaboratorioTests.AabbNaTelaBateComAForcaBruta", "ReferenceMathTests.BoxContactMatchesBruteForcePushOut"]),
        new("📦🔴 Caixa vs Esfera", "o ponto mais próximo, a distância, a penetração e a normal",
            "a geometria em double (o ponto limitado à caixa em cada eixo)",
            ["LaboratorioTests.CaixaContraEsferaNaTelaBateComAGeometria"]),
        new("⚡ CCD Swept Sphere", "o tempo t do impacto, o ponto e a caixa de Minkowski",
            "a solução analítica do primeiro contato",
            ["LaboratorioTests.CcdNaTelaBateComASolucaoAnalitica", "ReferenceMathTests.SweptSphereHitTimeMatchesAnalyticSolution"]),
        new("🔄 Quatérnios Q12 & GTE 3x3", "W, X, Y, Z, |q|, o vetor girado e a matriz 3x3",
            "a rotação de Rodrigues em double",
            ["LaboratorioTests.QuaternioNaTelaBateComRodrigues", "ReferenceMathTests.QuaternionMatrixMatchesRodriguesRotation"]),
        new("📟 Registradores de Silício PS1", "os endereços, os bits das interrupções, os canais de DMA e o DPCR no reset",
            "o psx-spx (I/O Map, Interrupts, DMA Channels, Memory Map); nenhum estado é mostrado (o Studio não lê o console)",
            ["LaboratorioTests.RegistradoresBatemComOPsxSpx"]),
        new("🌫️ GTE Fog & Depth Queuing", "DQA, DQB, o fator IR0 e a cor misturada",
            "o modelo 1/z da GTE (psx-spx: IR0 = DQB + DQA × H/SZ) e a mistura linear da cor; no jogo, o ATMOTEST",
            ["LaboratorioTests.NeblinaNaTelaBateComOModelo1SobreZ", "ReferenceMathTests.GteDepthCueMatchesTheInverseZModel"]),
        new("🎵 Banco VAB & SPU RAM", "o endereço base, a área de reverb e a Sound RAM livre",
            "o mapa da Sound RAM do psx-spx (amostras a partir de 1000h, reverb no topo) e a tabela de reverb da Sony",
            ["LaboratorioTests.SoundRamNaTelaBateComOMapaDoPsxSpx", "SpuReverbPresetsTests.SizesMatchTheOfficialSonyTable"]),
        new("💾 Memory Card Save ('SC')", "o 'SC', o tipo, os blocos e o checksum do diretório",
            "o psx-spx (cartão de memória) e o XOR dos 127 bytes refeito no teste",
            ["LaboratorioTests.CartaoNaTelaBateComOFormato"]),
        new("💿 CD-XA & CdlFILTER", "a intercalação, os canais, o subcabeçalho (submode e codinginfo) e o volume",
            "o psx-spx (CD-ROM: intercalação 1/8 a 1/32, os bits do submode e do codinginfo)",
            ["LaboratorioTests.XaNaTelaBateComOPsxSpx", "ReferenceMathTests.XaInterleaveFollowsFromSectorCapacity"]),
        new("🎬 Cinema STR & MDEC", "os quadros, os setores e o cabeçalho de um quadro do .str de verdade do projeto",
            "o formato STR (Filefrmt) e o arquivo real",
            ["StudioHeadlessTests.StrPanelReadsTheRealStrOfTheProject", "Block3SiliconTests.StrSectorHeaderFollowsTheSonyFileFormatsManual"]),
        new("⚡ I-Cache & Scratchpad", "a linha, a etiqueta e o conflito de duas funções",
            "o psx-spx (i-Cache: 256 linhas de 16 bytes, a linha pelos bits 11..4)",
            ["LaboratorioTests.ICacheNaTelaSegueOPsxSpx"]),
        new("🕹️ DualShock & NeGcon", "os valores dos motores e a calibração do NeGcon",
            "o psx-spx (os 2 motores) e a nota técnica NeGcon (64..192, centro com folga de 8, botões 16..192)",
            ["LaboratorioTests.ControlesNaTelaSeguemAsFontes"]),
        new("💿 CD Speed Switch Guard", "a espera depois de trocar a velocidade e as taxas do leitor",
            "a nota técnica CDSWITCH (mais de 3 vsyncs) e o psx-spx (75 ou 150 setores por segundo)",
            ["LaboratorioTests.LeitorDeCdSegueACdswitch"]),
        new("📺 PAL vs NTSC & Delta", "a resolução, as linhas, o fator de tempo e a área segura",
            "o guia PAL da Sony (240 x 256 linhas, 525 x 625, 60/50 Hz, margem de 8 a 16 px)",
            ["LaboratorioTests.PalNtscSegueOGuiaPal", "ReferenceMathTests.PalDeltaScaleIsTheRatioOfRefreshRates"]),
        new("🎵 SPU RAM & Reverb", "a área de reverb, o endereço inicial, a RAM livre e a economia dos blocos de limpeza",
            "a tabela de reverb da Sony e a nota técnica SPURAM (16 bytes por VAG sem laço)",
            ["LaboratorioTests.ReverbESpuRamSeguemAsTabelas"]),
    ];
}
