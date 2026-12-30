using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Cli;

/// <summary><c>ps1cli ps2 cartao &lt;imagem.ps2&gt; &lt;ação&gt;</c>: o cartão de memória do PS2 (ver <see cref="Ps2Cartao"/>).</summary>
public static partial class Program
{
    private static int ExecuteCartaoPs2(string[] rest)
    {
        const string uso = "Uso: ps1cli ps2 cartao <imagem.ps2|pcsx2> formatar | listar [pasta] | ler <caminho> <saida> | gravar <caminho> <arquivo> | salvar <nome> <dados> | carregar <nome> <saida> | pasta <caminho> | apagar <caminho> | exportar <pasta> <saida.psu> | importar <save.psu> [--substituir] | icone-teste | icone-personagem <personagem.glb>";
        var a = rest.Where(x => !x.StartsWith("--", StringComparison.Ordinal)).ToList();
        if (a.Count < 2)
        {
            Console.Error.WriteLine(uso);
            return 2;
        }
        string img = a[0];
        if (img.Equals("pcsx2", StringComparison.OrdinalIgnoreCase))
        {
            string? root = RepoRoot();
            if (root == null)
            {
                Console.Error.WriteLine("Rode dentro do repositório para usar o cartão do PCSX2 da engine.");
                return 2;
            }
            img = Ps2Pcsx2.Cartao1(new Ps2Ferramentas(root));
        }
        string acao = a[1].ToLowerInvariant();
        string Arg(int i) => i < a.Count ? a[i] : throw new ArgumentException(uso);
        try
        {
            if (acao == "formatar")
            {
                if (File.Exists(img) && !rest.Contains("--forcar"))
                {
                    Console.Error.WriteLine($"ERRO: {img} já existe; formatar apaga tudo nele. Use --forcar para formatar mesmo assim.");
                    return 1;
                }
                Ps2Cartao novo = Ps2Cartao.Formatar();
                novo.Salvar(img);
                Console.WriteLine($"[PS2 CARTAO OK] formatado: {img} ({novo.Livre / 1024} KB livres)");
                return 0;
            }
            Ps2Cartao c = Ps2Cartao.Abrir(img);
            switch (acao)
            {
                case "listar":
                {
                    string pasta = a.Count > 2 ? a[2] : "/";
                    foreach (Ps2CartaoEntrada e in c.Listar(pasta))
                        Console.WriteLine(e.Pasta ? $"  {e.Nome}/  ({e.Tamanho - 2} item(ns))" : $"  {e.Nome}  {e.Tamanho} bytes  {e.Modificado.ToLocalTime():yyyy-MM-dd HH:mm}");
                    Console.WriteLine($"[PS2 CARTAO] {pasta}: {c.Livre / 1024} KB livres");
                    return 0;
                }
                case "ler":
                    File.WriteAllBytes(Arg(3), c.Ler(Arg(2)));
                    Console.WriteLine($"[PS2 CARTAO OK] {Arg(2)} -> {Arg(3)}");
                    return 0;
                case "gravar":
                    c.Gravar(Arg(2), File.ReadAllBytes(Arg(3)));
                    break;
                case "salvar": // um save no formato da engine (cabeçalho PS2S e soma), na pasta /PS2ENGINE
                    if (!c.Existe(Ps2Cartao.PastaDaEngine)) c.CriarPasta(Ps2Cartao.PastaDaEngine);
                    c.Gravar(Ps2Cartao.PastaDaEngine + "/" + Arg(2), Ps2Cartao.SaveDaEngine(File.ReadAllBytes(Arg(3))));
                    break;
                case "carregar":
                    File.WriteAllBytes(Arg(3), Ps2Cartao.DadosDoSave(c.Ler(Ps2Cartao.PastaDaEngine + "/" + Arg(2))));
                    Console.WriteLine($"[PS2 CARTAO OK] save {Arg(2)} conferido (soma certa) -> {Arg(3)}");
                    return 0;
                case "pasta":
                    c.CriarPasta(Arg(2));
                    break;
                case "apagar":
                    c.Apagar(Arg(2));
                    break;
                case "exportar":
                    File.WriteAllBytes(Arg(3), c.ExportarPsu(Arg(2)));
                    Console.WriteLine($"[PS2 CARTAO OK] {Arg(2)} -> {Arg(3)}");
                    return 0;
                case "importar":
                    Console.WriteLine($"  pasta: {c.ImportarPsu(File.ReadAllBytes(Arg(2)), rest.Contains("--substituir"))}");
                    break;
                case "icone-teste": // DT-108: o ícone animado (2 formas) e o parado (1 forma), para o navegador da BIOS
                    foreach (var (pasta, titulo, icn) in IconesDeTeste())
                    {
                        if (c.Existe(pasta)) foreach (Ps2CartaoEntrada e in c.Listar(pasta).Where(x => !x.Pasta)) c.Apagar(pasta + "/" + e.Nome);
                        else c.CriarPasta(pasta);
                        var (t, quebra) = Ps2Icone.Titulo(titulo);
                        c.Gravar(pasta + "/icon.sys", Ps2Icone.IconSys(t, quebra, "ICONE.ICN", "ICONE.ICN", "ICONE.ICN"));
                        c.Gravar(pasta + "/ICONE.ICN", icn);
                        Console.WriteLine($"  {pasta}: {titulo}, {icn.Length} bytes");
                    }
                    break;
                case "icone-personagem": // DT-128: o ícone de um personagem (reduzido só para o ícone), para o navegador da BIOS
                {
                    var avisos = new List<string>();
                    Ps2PersonagemDados d = Ps2Personagem.Ler(Arg(2), avisos) ?? throw new InvalidDataException("o personagem não abriu: " + string.Join("; ", avisos));
                    Ps2Icone.Modelo m = Ps2Icone.DoPersonagemAnimado(d, avisos) ?? throw new InvalidDataException("o personagem não cabe no ícone: " + string.Join("; ", avisos));
                    const string pasta = "/PS2E-ICONE-JOGADOR";
                    if (c.Existe(pasta)) foreach (Ps2CartaoEntrada e in c.Listar(pasta).Where(x => !x.Pasta)) c.Apagar(pasta + "/" + e.Nome);
                    else c.CriarPasta(pasta);
                    var (t, quebra) = Ps2Icone.Titulo("JOGADOR");
                    byte[] icn = Ps2Icone.Icn(m);
                    c.Gravar(pasta + "/icon.sys", Ps2Icone.IconSys(t, quebra, "ICONE.ICN", "ICONE.ICN", "ICONE.ICN"));
                    c.Gravar(pasta + "/ICONE.ICN", icn);
                    foreach (string av in avisos) Console.WriteLine("  " + av);
                    Console.WriteLine($"  {pasta}: {d.Pos.Count / 3} triângulos no personagem, {m.Pos.Count / 3} no ícone ({m.Formas?.Count ?? 1} forma(s)), {icn.Length} bytes");
                    break;
                }
                default:
                    Console.Error.WriteLine(uso);
                    return 2;
            }
            c.Salvar(img);
            Console.WriteLine($"[PS2 CARTAO OK] {acao}: {img} ({c.Livre / 1024} KB livres)");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }

    /// <summary>
    /// Os ícones da prova do ícone animado (DT-108, o gate ps2 abre o navegador da BIOS no PCSX2): o cubo que vira uma
    /// placa larga e baixa (2 formas; a forma 0 com as chaves (0, 1) e (60, 0), a 1 com (0, 0) e (60, 1), em 120 quadros) e
    /// o mesmo cubo parado (1 forma). Se a BIOS ignorasse a 1ª chave de cada forma (a leitura do mymc+, que chama esses 8
    /// bytes de desconhecidos), o animado ficaria parado na placa.
    /// </summary>
    internal static List<(string Pasta, string Titulo, byte[] Icn)> IconesDeTeste()
    {
        Ps2Icone.Modelo cubo = Ps2Icone.Cubo();
        var placa = cubo.Pos.Select(p => new System.Numerics.Vector3(p.X * 1.6f, p.Y * 0.25f, p.Z * 1.6f)).ToList();
        Ps2Icone.Modelo animado = cubo with { Formas = [cubo.Pos, placa], Quadros = 120, Chaves = [[(0f, 1f), (60f, 0f)], [(0f, 0f), (60f, 1f)]] };
        return [("/PS2E-ICONE-ANIMADO", "ANIMADO", Ps2Icone.Icn(animado)), ("/PS2E-ICONE-PARADO", "PARADO", Ps2Icone.Icn(cubo))];
    }
}
