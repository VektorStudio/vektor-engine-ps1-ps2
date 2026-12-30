using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um objeto do projeto posto numa sala (no espaço do jogo: metros, Y para cima; o giro em radianos em volta de Y).</summary>
public sealed class ObjetoCena
{
    /// <summary>O nome do objeto da Produção IA (o <c>objeto.json</c> de <c>assets/ia/&lt;pasta&gt;</c>).</summary>
    public string Modelo { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Giro { get; set; }
    public float Escala { get; set; } = 1f;
    /// <summary>false = o jogador passa (um tapete, uma luminária no teto).</summary>
    public bool Colide { get; set; } = true;
    /// <summary>GP9 (20/11/2026): posto pelo 🌱 Espalhar (true), para tirar ou refazer só os espalhados. Opcional: o
    /// cena.json antigo continua valendo e o campo só é gravado quando é true.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Espalhado { get; set; }
    /// <summary>Se true (padrão), o objeto recebe iluminação indireta GI/PRT das sondas manuais da sala no runtime PS2.</summary>
    public bool RecebeGi { get; set; } = true;
    /// <summary>Se true (padrão), a caixa deste objeto bloqueia raios de sombra/rebote no bake PRT e no raycast esparso.</summary>
    public bool BloqueiaRaio { get; set; } = true;
    /// <summary>Se true, marca o objeto como oclusor acústico real ponderado para abafamento/filtro na SPU2.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool AbafaSom { get; set; }
    /// <summary>Absorção acústica do objeto quando <see cref="AbafaSom"/> é true (0.05..0.95; padrão 0.60 = concreto/parede).</summary>
    public float AbafaPeso { get; set; } = 0.60f;
    /// <summary>Sobrescrita opcional do material declarativo de "falsa física" do GS (ex.: parede_umida_noir, metal_matcap).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string MaterialGs { get; set; } = "";
    /// <summary>Intensidade especular Blinn-Phong (0 = desligado, até 2.0).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public float BlinnForca { get; set; }
    /// <summary>Expoente de brilho Blinn-Phong (2..128; padrão 32).</summary>
    public float BlinnBrilho { get; set; } = 32f;
    /// <summary>Intensidade de Bump Mapping no espaço tangente (0 = desligado, até 2.0).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public float BumpForca { get; set; }
}

/// <summary>
/// Sonda manual de iluminação indireta GI/PRT (Harmônicos Esféricos SH1) posicionada pelo desenvolvedor numa sala.
/// No bake offline (<see cref="Ps2RealismoEngine.AssarIluminacaoPrtRaytracing"/>), cada sonda traça raios de sombra,
/// oclusão de ambiente (AO) e 1 rebote difuso colorido; no console PS2, o runtime interpola as sondas via VU1/EE sem custo de raio.
/// </summary>
public sealed class SondaPrtCena
{
    public string Nome { get; set; } = "sonda";
    public float X { get; set; }
    public float Y { get; set; } = 1.4f;
    public float Z { get; set; }
    public float Raio { get; set; } = 6.0f;
    public bool UsaRebote { get; set; } = true;
    public bool UsaAo { get; set; } = true;
}

/// <summary>Uma porta: a caixa no mundo que leva para outra sala, no ponto de chegada; trancada pela marca (0 = não).</summary>
public sealed class PortaCena
{
    public float[] Min { get; set; } = [0, 0, 0];
    public float[] Max { get; set; } = [1, 2, 1];
    public string Destino { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Giro { get; set; }
    public int Marca { get; set; }
    /// <summary>O item do inventário que abre a porta trancada (0 = só a marca abre): entrar na porta com ele liga a marca.</summary>
    public int Chave { get; set; }
    /// <summary>true = a chave some do inventário ao abrir.</summary>
    public bool GastaChave { get; set; }
    /// <summary>A legenda ao bater na porta trancada sem a chave (vazio = nada).</summary>
    public string MensagemTrancada { get; set; } = "";
    /// <summary>A legenda ao abrir com a chave (vazio = nada).</summary>
    public string MensagemAbriu { get; set; } = "";
    /// <summary>
    /// M7 (o porte do PS1, 08/11/2026): a folha da porta, o objeto da Produção IA que gira 90 graus em volta da dobradiça
    /// enquanto a tela escurece na troca por esta porta (vazio = sem folha). Não colide: quem barra é a parede.
    /// </summary>
    public string Folha { get; set; } = "";
    /// <summary>Onde a folha fica: x, y, z e o giro (radianos).</summary>
    public float[] FolhaLugar { get; set; } = [0, 0, 0, 0];
    public float FolhaEscala { get; set; } = 1f;
    /// <summary>A dobradiça: -1 na ponta do começo do lado mais comprido da malha, 1 na do fim (a regra do PS1).</summary>
    public int Dobradica { get; set; } = -1;
    /// <summary>Para que lado a folha abre: 1 ou -1.</summary>
    public int Abre { get; set; } = 1;
}

/// <summary>
/// Um item no chão (07/11/2026, a lógica sem código no PS2): o jogador chega perto (o raio, em metros) e aperta o botão; o
/// item vai para o inventário, a marca liga (o item não volta ao reentrar na sala nem depois de carregar o save) e o objeto
/// some. O objeto é opcional (vazio = um item sem desenho, como um papel sobre a mesa que a sala já mostra).
/// </summary>
public sealed class ItemCena
{
    public string Modelo { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Giro { get; set; }
    public float Escala { get; set; } = 1f;
    /// <summary>O número do item no inventário (o do ps2.inventario_adicionar).</summary>
    public int Item { get; set; } = 1;
    public int Quantidade { get; set; } = 1;
    /// <summary>A marca que guarda que o item foi pego (1..32767, obrigatória).</summary>
    public int Marca { get; set; }
    public float Raio { get; set; } = 1.2f;
    /// <summary>O botão que pega ("x", "circulo", "quadrado", "triangulo").</summary>
    public string Botao { get; set; } = "x";
    public string Mensagem { get; set; } = "";
}

/// <summary>
/// Um gatilho de área (07/11/2026): a caixa com o centro em X/Z, o chão em Y e o tamanho L/A/P. Ao entrar nela, faz a ação:
/// "mensagem" (a legenda do Valor), "som" (o som do jogo de nome Valor), "marca" (liga a marca do número Valor), "video"
/// (toca o vídeo Valor, o mesmo do ps2.video) ou "ir_para" (leva para a sala Valor, no ponto de chegada). Com a Marca,
/// acontece uma vez só (a marca liga); sem ela, a cada entrada. Com o Requer, só se o jogador tiver esse item.
/// M7 (08/11/2026): com o Botao, acontece ao apertar dentro da área (o aviso aparece); o "cadeado" confere as Chaves e,
/// com todas, liga a Marca (a da porta que ele destranca).
/// </summary>
public sealed class GatilhoCena
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float L { get; set; } = 2;
    public float A { get; set; } = 2;
    public float P { get; set; } = 2;
    public string Acao { get; set; } = "mensagem";
    public string Valor { get; set; } = "";
    public int Marca { get; set; }
    public int Requer { get; set; }
    /// <summary>O ponto de chegada do "ir_para": x, y, z e o giro.</summary>
    public float[] Chegada { get; set; } = [0, 0, 0, 0];
    /// <summary>
    /// M7 (o porte do PS1, 08/11/2026): o botão que faz a ação ("" = ao entrar na área). Com o botão, o aviso aparece
    /// dentro da área ("X  EXAMINAR") e a ação acontece a cada aperto (uma vez só com a marca).
    /// </summary>
    public string Botao { get; set; } = "";
    /// <summary>A palavra do aviso (vazio = EXAMINAR na mensagem, USAR no resto).</summary>
    public string Aviso { get; set; } = "";
    /// <summary>Cadeado: os itens que abrem (de 1 a <see cref="Ps2Cena.ChavesPorCadeado"/>); o Valor é a legenda de faltar chave.</summary>
    public List<int> Chaves { get; set; } = [];
    /// <summary>Cadeado: abrir gasta as chaves.</summary>
    public bool GastaChaves { get; set; }
    /// <summary>Cadeado: a legenda ao abrir (vazio = nada).</summary>
    public string Abriu { get; set; } = "";
    /// <summary>P34, o evento: o "ficar" a cada tantos quadros dentro da área (30 = meio segundo a 60 quadros).</summary>
    public int Cada { get; set; } = 30;

    /// <summary>A palavra que o aviso mostra.</summary>
    public string AvisoNaTela() => Aviso.Trim().Length > 0 ? Aviso.Trim().ToUpperInvariant() : Acao == "mensagem" ? "EXAMINAR" : "USAR";
}

/// <summary>Uma lâmpada da luz pré-calculada da sala (item 49c): a posição no jogo, a cor (1 = a do objeto), o alcance e se faz sombra.</summary>
public sealed class LuzCena
{
    public float X { get; set; }
    public float Y { get; set; } = 2.5f;
    public float Z { get; set; }
    public float R { get; set; } = 1f;
    public float G { get; set; } = 0.9f;
    public float B { get; set; } = 0.75f;
    public float Alcance { get; set; } = 6f;
    public bool Sombra { get; set; } = true;
}

/// <summary>
/// Um som de ambiente da sala (item 49j): a zona (a caixa com o centro em X/Z, o chão em Y e o tamanho L/A/P; o volume
/// cai até zero na borda, em metros; o reverb vale dentro) ou o ponto (em X/Y/Z, com o alcance). O som é o nome do jogo
/// ("sons/amb_vento"), o mesmo do ps2.som_id.
/// </summary>
public sealed class AmbienteCena
{
    public string Tipo { get; set; } = "zona";
    public string Som { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float L { get; set; } = 6;
    public float A { get; set; } = 3;
    public float P { get; set; } = 6;
    public int Volume { get; set; } = 80;
    public float Borda { get; set; } = 3;
    public float Alcance { get; set; } = 12;
    public string Reverb { get; set; } = "";
}

/// <summary>
/// MJ8 (28/11/2026): uma zona de câmera da sala (o camera.c, item 26c): com o jogador dentro da caixa Min/Max, a câmera
/// "fixa" fica no ponto (Pontos = x, y, z) olhando para ele; a "trilho" corre pelos pontos (de 2 a
/// <see cref="Ps2Cena.CameraPontos"/>, x, y, z de cada) no ponto mais perto dele.
/// </summary>
public sealed class CameraCena
{
    public string Tipo { get; set; } = "fixa";
    public float[] Min { get; set; } = [-2, 0, -2];
    public float[] Max { get; set; } = [2, 3, 2];
    public float[] Pontos { get; set; } = [0, 2.5f, -3];
}

/// <summary>Uma sala: o nome (o que o ps2.ir_para e as portas usam), os objetos, as portas, as lâmpadas e os sons de ambiente.</summary>
/// <summary>N3 (29/11/2026): o céu próprio do PS2 de uma sala (as cores de 0 a 255; o ceu.h explica cada parte).</summary>
public sealed class CeuVivoCena
{
    public int[] Zenite { get; set; } = [40, 80, 190];
    public int[] Horizonte { get; set; } = [190, 205, 215];
    /// <summary>As camadas de nuvens (0 a 3: o CEU_VIVO_CAMADAS do ceu.h).</summary>
    public int Nuvens { get; set; } = 2;
    public float Cobertura { get; set; } = 0.6f;
    public float[] Vento { get; set; } = [0, 0];
    public bool Noite { get; set; }

    /// <summary>A chamada do Lua.</summary>
    public string Lua()
    {
        static string C(int[] c) => c.Length == 3 ? string.Join(", ", c.Select(v => Math.Clamp(v, 0, 255).ToString(CultureInfo.InvariantCulture))) : "0, 0, 0";
        string vento = Vento.Length == 2 ? string.Join(", ", Vento.Select(v => v.ToString("0.###", CultureInfo.InvariantCulture))) : "0, 0";
        return string.Create(CultureInfo.InvariantCulture,
            $"ps2.ceu{{ zenite = {{ {C(Zenite)} }}, horizonte = {{ {C(Horizonte)} }}, nuvens = {Math.Clamp(Nuvens, 0, 3)}, cobertura = {Math.Clamp(Cobertura, 0, 1).ToString("0.###", CultureInfo.InvariantCulture)}, vento = {{ {vento} }}, noite = {(Noite ? "true" : "false")} }}");
    }
}

public sealed class SalaCena
{
    public string Nome { get; set; } = "";
    public List<ObjetoCena> Objetos { get; set; } = [];
    public List<PortaCena> Portas { get; set; } = [];
    public List<LuzCena> Luzes { get; set; } = [];
    public List<AmbienteCena> Ambientes { get; set; } = [];
    public List<ItemCena> Itens { get; set; } = [];
    public List<GatilhoCena> Gatilhos { get; set; } = [];
    /// <summary>MJ8: as zonas de câmera (opcional: o cena.json antigo continua valendo).</summary>
    public List<CameraCena> Cameras { get; set; } = [];
    /// <summary>Sondas manuais GI/PRT (SH1) posicionadas pelo desenvolvedor na sala (opcional).</summary>
    public List<SondaPrtCena> Sondas { get; set; } = [];
    /// <summary>A penumbra do resto da sala quando há lâmpadas (r, g, b).</summary>
    public float[] Ambiente { get; set; } = [Ps2LuzAssada.AmbientePadrao, Ps2LuzAssada.AmbientePadrao, Ps2LuzAssada.AmbientePadrao];
    /// <summary>
    /// A neblina da sala (o porte da neblina por sala do PS1, 07/11): <see cref="NeblinaLonge"/> &gt; 0 liga ao entrar
    /// (começa em <see cref="NeblinaPerto"/> m e cobre tudo em <see cref="NeblinaLonge"/> m, na cor <see cref="NeblinaCor"/>,
    /// de 0 a 1); &lt; 0 desliga; 0 não mexe (fica a da sala anterior ou a do script).
    /// </summary>
    public float NeblinaPerto { get; set; }
    public float NeblinaLonge { get; set; }
    public float[] NeblinaCor { get; set; } = [0.6f, 0.65f, 0.7f];
    /// <summary>A lanterna do jogador ao entrar (07/11): 1 liga, -1 desliga, 0 não mexe.</summary>
    public int Lanterna { get; set; }
    /// <summary>N3 (29/11/2026): o céu próprio do PS2 ao entrar (o <c>ps2.ceu{...}</c>); null = sem céu vivo.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CeuVivoCena? CeuVivo { get; set; }
    /// <summary>A música ao entrar (07/11, as músicas por sala do PS1): o nome da faixa (de assets/musica), "-" para, ""
    /// não mexe. A mesma que já toca não recomeça.</summary>
    public string Musica { get; set; } = "";
}

/// <summary>
/// A cena do jogo de PS2 (item 49b): as salas montadas no editor do Studio (a aba 🏠 Cena), gravadas no <c>cena.json</c>
/// do projeto. Na compilação viram a <c>function cena_sala(nome)</c> no fim do script, que a engine chama na troca de sala
/// antes do <c>entrar_sala</c> do jogo: ela põe os objetos (<c>ps2.objeto</c>, item 49a), as lâmpadas da luz pré-calculada
/// (<c>ps2.luz_assada</c>, item 49c) e as portas (<c>ps2.porta</c>).
/// </summary>
public static class Ps2Cena
{
    public const string Arquivo = "cena.json";
    /// <summary>Os limites da engine: os objetos posicionados (MUNDO_COLOCADOS) e as portas por sala (SALA_PORTAS).</summary>
    public const int ObjetosPorSala = 64, PortasPorSala = 16, NomeMax = 31, AmbientesPorSala = 16, ItensPorSala = 32, GatilhosPorSala = 32;
    /// <summary>MJ8: as zonas de câmera e os pontos de um trilho (CAMERA_ZONAS e CAMERA_PONTOS do camera.h).</summary>
    public const int CamerasPorSala = 16, CameraPontos = 16;
    /// <summary>Máximo de sondas PRT/SH1 manuais por sala (o runtime PS2 reserva até 32 sondas ativas por vez).</summary>
    public const int SondasPorSala = 16;
    /// <summary>As ações do gatilho de área.</summary>
    /// <summary>As ações do gatilho de área. 07/11 (V6, o porte do PS1): "perigo" (a área vira uma zona de perigo: o valor é
    /// o dano por segundo e o tipo, "20 fogo"; o jogo lê pelo ps2.dano_pendente) e "esconder" (dentro dela o jogador fica
    /// escondido: o inimigo só vê a 1 m).</summary>
    /// P34 (14/11/2026): "evento" (o volume genérico do roteiro: o valor é o nome do evento; o script recebe ao entrar,
    /// a cada <see cref="GatilhoCena.Cada"/> quadros dentro e ao sair, pelo ps2.ao_entrar / ps2.ao_ficar / ps2.ao_sair).
    public static IReadOnlyList<string> AcoesGatilho { get; } = ["mensagem", "som", "marca", "video", "ir_para", "perigo", "esconder", "cadeado", "evento"];
    /// <summary>P34: o ritmo do "ficar" do evento (quadros), para não inundar o script.</summary>
    public const int CadaMin = 1, CadaMax = 600;
    /// <summary>M7: as chaves de um cadeado (as do PS1) e as letras do aviso.</summary>
    public const int ChavesPorCadeado = 4, AvisoMax = 16;
    /// <summary>Os botões que pegam um item.</summary>
    public static IReadOnlyList<string> BotoesItem { get; } = ["x", "circulo", "quadrado", "triangulo"];
    /// <summary>Os reverbs que a zona de ambiente aceita (os do reverb.h da engine); vazio = o da sala.</summary>
    public static IReadOnlyList<string> Reverbs { get; } = ["", "sala", "estudio1", "estudio2", "estudio3", "salao", "espaco", "eco", "atraso", "cano"];

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static List<SalaCena> Ler(string projectDir)
    {
        string p = Path.Combine(projectDir, Arquivo);
        if (!File.Exists(p)) return [];
        return JsonSerializer.Deserialize<List<SalaCena>>(File.ReadAllText(p), Json) ?? [];
    }

    public static void Salvar(string projectDir, IEnumerable<SalaCena> salas) =>
        File.WriteAllText(Path.Combine(projectDir, Arquivo), JsonSerializer.Serialize(salas.ToList(), Json));

    /// <summary>Os erros (a sala não entraria no jogo) e os avisos. <paramref name="modelos"/>: os nomes dos objetos do projeto.</summary>
    public static (List<string> Erros, List<string> Avisos) Validar(IReadOnlyList<SalaCena> salas, IReadOnlyCollection<string> modelos)
    {
        var erros = new List<string>();
        var avisos = new List<string>();
        var nomes = new HashSet<string>(StringComparer.Ordinal);
        foreach (SalaCena s in salas)
        {
            string q = $"a sala \"{s.Nome}\"";
            if (string.IsNullOrWhiteSpace(s.Nome)) erros.Add("uma sala está sem nome.");
            else if (s.Nome.Length > NomeMax) erros.Add($"{q}: o nome passa de {NomeMax} letras.");
            else if (!nomes.Add(s.Nome)) erros.Add($"{q} aparece duas vezes.");
            if (s.Objetos.Count > ObjetosPorSala) erros.Add($"{q} tem {s.Objetos.Count} objetos; o máximo é {ObjetosPorSala}.");
            if (s.Portas.Count > PortasPorSala) erros.Add($"{q} tem {s.Portas.Count} portas; o máximo é {PortasPorSala}.");
            if (s.NeblinaLonge > 0 && (s.NeblinaPerto < 0 || s.NeblinaPerto >= s.NeblinaLonge))
                erros.Add($"{q}: a neblina começa em {s.NeblinaPerto} m e cobre tudo em {s.NeblinaLonge} m; o começo tem de ser de 0 até antes do fim.");
            if (s.NeblinaLonge > 0 && (s.NeblinaCor.Length != 3 || s.NeblinaCor.Any(c => c < 0 || c > 1)))
                erros.Add($"{q}: a cor da neblina são 3 números de 0 a 1.");
            if (s.Lanterna is < -1 or > 1) erros.Add($"{q}: a lanterna é 1 (liga), -1 (desliga) ou 0 (não mexe).");
            if (s.Luzes.Count > Ps2LuzAssada.Max) erros.Add($"{q} tem {s.Luzes.Count} lâmpadas; o máximo é {Ps2LuzAssada.Max}.");
            if (s.Luzes.Any(l => !(l.Alcance > 0))) erros.Add($"{q}: uma lâmpada com o alcance 0 (não ilumina nada).");
            if (s.Sondas.Count > SondasPorSala) erros.Add($"{q} tem {s.Sondas.Count} sondas PRT; o máximo é {SondasPorSala}.");
            foreach (SondaPrtCena sp in s.Sondas)
            {
                if (!(sp.Raio > 0) || sp.Raio > 64)
                    erros.Add($"{q}: a sonda PRT \"{sp.Nome}\" precisa de raio entre 0 e 64 m (veio {sp.Raio}).");
            }
            if (s.Ambiente.Length != 3) erros.Add($"{q}: a ambiente precisa de 3 números (r, g, b).");
            if (s.Ambientes.Count > AmbientesPorSala) erros.Add($"{q} tem {s.Ambientes.Count} sons de ambiente; o máximo é {AmbientesPorSala}.");
            if (s.Cameras.Count > CamerasPorSala) erros.Add($"{q} tem {s.Cameras.Count} zonas de câmera; o máximo é {CamerasPorSala}.");
            foreach (CameraCena c in s.Cameras)
            {
                if (c.Tipo is not ("fixa" or "trilho")) erros.Add($"{q}: a zona de câmera é fixa ou trilho.");
                if (c.Min.Length != 3 || c.Max.Length != 3 || Enumerable.Range(0, 3).Any(e => !(c.Min[e] < c.Max[e])))
                    erros.Add($"{q}: a zona de câmera precisa da caixa (de x, y, z até x, y, z, o começo antes do fim).");
                int n = c.Pontos.Length / 3;
                if (c.Pontos.Length % 3 != 0 || (c.Tipo == "fixa" ? n != 1 : n < 2 || n > CameraPontos))
                    erros.Add(c.Tipo == "fixa" ? $"{q}: a câmera fixa tem 1 ponto (x, y, z)." : $"{q}: o trilho da câmera tem de 2 a {CameraPontos} pontos (x, y, z de cada).");
            }
            foreach (AmbienteCena a in s.Ambientes)
            {
                string qa = $"{q}, o ambiente \"{a.Som}\"";
                if (string.IsNullOrWhiteSpace(a.Som)) erros.Add($"{q}: um som de ambiente sem o som.");
                if (a.Tipo is not ("zona" or "ponto")) erros.Add($"{qa}: o tipo é zona ou ponto.");
                if (a.Volume is < 0 or > 100) erros.Add($"{qa}: o volume vai de 0 a 100.");
                if (a.Tipo == "zona" && (!(a.L > 0) || !(a.A > 0) || !(a.P > 0))) erros.Add($"{qa}: a zona precisa de um tamanho maior que 0 nos 3 lados.");
                if (a.Tipo == "zona" && a.Borda < 0) erros.Add($"{qa}: a borda não é negativa.");
                if (a.Tipo == "ponto" && !(a.Alcance > 0)) erros.Add($"{qa}: o ponto precisa de um alcance maior que 0.");
                if (!Reverbs.Contains(a.Reverb)) erros.Add($"{qa}: o reverb \"{a.Reverb}\" não existe (vale {string.Join(", ", Reverbs.Skip(1))} ou vazio).");
                if (a.Tipo == "ponto" && a.Reverb.Length > 0) avisos.Add($"{qa}: o reverb só vale na zona (o ponto não tem dentro).");
            }
            foreach (ObjetoCena o in s.Objetos)
            {
                if (!modelos.Contains(o.Modelo)) erros.Add($"{q}: o objeto \"{o.Modelo}\" não existe em assets/ia (ou ainda não tem malha).");
                if (!(o.Escala > 0) || o.Escala > 100) erros.Add($"{q}: a escala de \"{o.Modelo}\" vai de 0 a 100 (veio {o.Escala}).");
            }
            if (s.Itens.Count > ItensPorSala) erros.Add($"{q} tem {s.Itens.Count} itens no chão; o máximo é {ItensPorSala}.");
            if (s.Objetos.Count + s.Itens.Count(i => i.Modelo.Length > 0) > ObjetosPorSala)
                erros.Add($"{q}: os objetos e os itens com desenho passam de {ObjetosPorSala} (o limite da engine).");
            foreach (ItemCena i in s.Itens)
            {
                string qi = $"{q}, o item {i.Item}";
                if (i.Modelo.Length > 0 && !modelos.Contains(i.Modelo)) erros.Add($"{qi}: o objeto \"{i.Modelo}\" não existe em assets/ia.");
                if (i.Item is < 1 or > 32767) erros.Add($"{qi}: o número do item vai de 1 a 32767.");
                if (i.Quantidade is < 1 or > 999) erros.Add($"{qi}: a quantidade vai de 1 a 999.");
                if (i.Marca is < 1 or > 32767) erros.Add($"{qi}: precisa de uma marca de 1 a 32767 (é ela que guarda que o item foi pego).");
                if (!(i.Raio > 0) || i.Raio > 20) erros.Add($"{qi}: o raio vai de 0 a 20 metros.");
                if (!BotoesItem.Contains(i.Botao)) erros.Add($"{qi}: o botão \"{i.Botao}\" não vale (use {string.Join(", ", BotoesItem)}).");
                if (!(i.Escala > 0) || i.Escala > 100) erros.Add($"{qi}: a escala vai de 0 a 100.");
            }
            if (s.Gatilhos.Count > GatilhosPorSala) erros.Add($"{q} tem {s.Gatilhos.Count} gatilhos; o máximo é {GatilhosPorSala}.");
            foreach (GatilhoCena g in s.Gatilhos)
            {
                string qg = $"{q}, o gatilho \"{g.Acao}\"";
                if (!AcoesGatilho.Contains(g.Acao)) erros.Add($"{qg}: a ação não existe (vale {string.Join(", ", AcoesGatilho)}).");
                if (!(g.L > 0) || !(g.A > 0) || !(g.P > 0)) erros.Add($"{qg}: a caixa precisa de um tamanho maior que 0 nos 3 lados.");
                if (g.Marca is < 0 or > 32767) erros.Add($"{qg}: a marca vai de 0 a 32767.");
                if (g.Requer is < 0 or > 32767) erros.Add($"{qg}: o item exigido vai de 0 a 32767.");
                if (g.Acao is not ("marca" or "esconder") && string.IsNullOrWhiteSpace(g.Valor)) erros.Add($"{qg}: falta o valor (o texto, o som, o vídeo ou a sala).");
                if (g.Acao == "perigo" && PerigoDoValor(g.Valor) is null)
                    erros.Add($"{qg}: o valor do perigo é o dano por segundo e o tipo (fogo, acido ou eletrico), como \"20 fogo\".");
                if (g.Acao == "marca" && !(int.TryParse(g.Valor, NumberStyles.None, CultureInfo.InvariantCulture, out int mv) && mv is >= 1 and <= 32767))
                    erros.Add($"{qg}: o valor é o número da marca (1 a 32767).");
                if (g.Acao == "video" && Ps2Videos.NomeNoDisco(g.Valor.Trim() + ".mp4") == null)
                    erros.Add($"{qg}: o vídeo \"{g.Valor}\" tem de ter até 8 letras, números ou _ (o nome em assets/videos).");
                if (g.Acao == "ir_para" && g.Chegada.Length != 4) erros.Add($"{qg}: a chegada precisa de 4 números (x, y, z, giro).");
                // P34: o evento: o nome que o script usa e o ritmo do "ficar"
                if (g.Acao == "evento" && g.Valor.Trim().Length > 0 && !g.Valor.Trim().All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
                    erros.Add($"{qg}: o nome do evento tem só letras, números e _ (o script usa: ps2.ao_entrar(\"{g.Valor.Trim()}\", função)).");
                if (g.Acao == "evento" && g.Cada is < CadaMin or > CadaMax) erros.Add($"{qg}: o \"ficar\" vai a cada {CadaMin} a {CadaMax} quadros.");
                if (g.Acao == "evento" && g.Botao.Length > 0) erros.Add($"{qg}: o evento vale ao entrar, ficar e sair; não tem botão.");
                if (g.Acao == "ir_para" && g.Valor.Length > 0 && !nomes.Contains(g.Valor)) avisos.Add($"{qg}: leva para \"{g.Valor}\", que não está no editor (pode ser do script).");
                // M7: o botão, o aviso e o cadeado
                if (g.Botao.Length > 0 && !BotoesItem.Contains(g.Botao)) erros.Add($"{qg}: o botão \"{g.Botao}\" não vale (use {string.Join(", ", BotoesItem)} ou vazio, ao entrar).");
                if (g.Botao.Length > 0 && g.Acao is "perigo" or "esconder") erros.Add($"{qg}: o {g.Acao} vale dentro da área; não tem botão.");
                if (g.Aviso.Trim().Length > AvisoMax) erros.Add($"{qg}: o aviso tem até {AvisoMax} letras.");
                if (g.Acao == "cadeado")
                {
                    if (g.Botao.Length == 0) erros.Add($"{qg}: o cadeado abre no botão (escolha o botão).");
                    if (g.Marca is < 1) erros.Add($"{qg}: o cadeado precisa da marca que ele liga ao abrir (a mesma da porta que ele destranca).");
                    if (g.Chaves.Count is 0 or > ChavesPorCadeado) erros.Add($"{qg}: de 1 a {ChavesPorCadeado} chaves.");
                    if (g.Chaves.Any(k => k is < 1 or > 32767)) erros.Add($"{qg}: chave com número de 1 a 32767.");
                    if (g.Chaves.Distinct().Count() != g.Chaves.Count) erros.Add($"{qg}: chave repetida.");
                    if (g.Requer > 0) avisos.Add($"{qg}: no cadeado quem conta são as chaves; o item exigido não vale.");
                }
                else if (g.Chaves.Count > 0) avisos.Add($"{qg}: as chaves só valem no cadeado.");
            }
        }
        foreach (SalaCena s in salas)
            foreach (PortaCena p in s.Portas)
            {
                string q = $"a sala \"{s.Nome}\"";
                if (p.Min.Length != 3 || p.Max.Length != 3) erros.Add($"{q}: uma porta sem a caixa (3 números no mínimo e no máximo).");
                else if (p.Min[0] >= p.Max[0] || p.Min[1] >= p.Max[1] || p.Min[2] >= p.Max[2]) erros.Add($"{q}: a caixa da porta para \"{p.Destino}\" está virada (o mínimo tem de ser menor).");
                if (string.IsNullOrWhiteSpace(p.Destino)) erros.Add($"{q}: uma porta sem destino.");
                else if (!nomes.Contains(p.Destino)) avisos.Add($"{q}: a porta leva para \"{p.Destino}\", que não está no editor (pode ser do script).");
                if (p.Marca is < 0 or > 32767) erros.Add($"{q}: a marca da porta vai de 0 a 32767.");
                if (p.Chave is < 0 or > 32767) erros.Add($"{q}: a chave da porta vai de 0 a 32767.");
                if (p.Chave > 0 && p.Marca == 0) erros.Add($"{q}: a porta para \"{p.Destino}\" tem chave mas não tem marca (a chave liga a marca que a destranca).");
                if (p.Marca == 0 && p.MensagemTrancada.Length > 0) avisos.Add($"{q}: a porta para \"{p.Destino}\" não é trancada; a mensagem de trancada não aparece.");
                // M7: a folha que gira
                if (p.Folha.Length > 0)
                {
                    string qf = $"{q}, a folha da porta para \"{p.Destino}\"";
                    if (!modelos.Contains(p.Folha)) erros.Add($"{qf}: o objeto \"{p.Folha}\" não existe em assets/ia.");
                    if (p.FolhaLugar.Length != 4) erros.Add($"{qf}: o lugar precisa de 4 números (x, y, z, giro).");
                    if (!(p.FolhaEscala > 0) || p.FolhaEscala > 100) erros.Add($"{qf}: a escala vai de 0 a 100.");
                    if (p.Dobradica is not (-1 or 1)) erros.Add($"{qf}: a dobradiça é -1 (a ponta do começo) ou 1 (a do fim).");
                    if (p.Abre is not (-1 or 1)) erros.Add($"{qf}: abre para 1 ou -1.");
                }
            }
        foreach (SalaCena s in salas)
            if (s.Objetos.Count + s.Itens.Count(i => i.Modelo.Length > 0) + s.Portas.Count(p => p.Folha.Length > 0) > ObjetosPorSala &&
                s.Objetos.Count + s.Itens.Count(i => i.Modelo.Length > 0) <= ObjetosPorSala)
                erros.Add($"a sala \"{s.Nome}\": os objetos, os itens com desenho e as folhas das portas passam de {ObjetosPorSala} (o limite da engine).");
        return (erros, avisos);
    }

    private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Texto(string s) => "\"" + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    /// <summary>
    /// O Lua da <c>function cena_sala(sala)</c> (vazio sem salas). Com erro de validação nada entra (os problemas vão para
    /// a lista), para o jogo não sair com uma sala pela metade.
    /// </summary>
    public static string Lua(IReadOnlyList<SalaCena> salas, IReadOnlyCollection<string> modelos, List<string>? problemas = null,
        IReadOnlyList<SondaPrtAssada>? sondasAssadas = null)
    {
        if (salas.Count == 0) return "";
        var (erros, _) = Validar(salas, modelos);
        if (erros.Count > 0)
        {
            problemas?.AddRange(erros.Select(e => $"{Arquivo}: {e} A cena não entra no jogo."));
            return "";
        }
        var sb = new StringBuilder();
        sb.Append("\n-- AUTO-GERADO pelo PS1 Engine Studio (Ps2Cena.Lua): as salas do cena.json; a engine chama antes do entrar_sala.\n");
        sb.Append("function cena_sala(sala)\n");
        // 07/11 (V6): as zonas de perigo e o esconder são da sala: saem na troca
        if (salas.Any(s => s.Gatilhos.Any(g => g.Acao == "perigo"))) sb.Append("  ps2.zonas_perigo_limpar()\n");
        if (salas.Any(s => s.Gatilhos.Any(g => g.Acao == "esconder"))) sb.Append("  ps2.esconder(false)\n");
        bool logica = salas.Any(TemLogica);
        if (logica) sb.Append("  cena_vivos = {}\n");
        bool primeira = true;
        foreach (SalaCena s in salas)
        {
            sb.Append(primeira ? "  if" : "  elseif").Append(" sala == ").Append(Texto(s.Nome)).Append(" then\n");
            primeira = false;
            foreach (ObjetoCena o in s.Objetos)
            {
                bool temBlinn = o.BlinnForca > 0f || o.BumpForca > 0f;
                bool precisaId = (!o.RecebeGi && sondasAssadas is { Count: > 0 }) || temBlinn || o.AbafaSom;
                if (precisaId) sb.Append("    do local oid = ");
                else sb.Append("    ");
                sb.Append("ps2.objeto(").Append(Texto(o.Modelo)).Append(", ").Append(F(o.X)).Append(", ").Append(F(o.Y)).Append(", ").Append(F(o.Z));
                if (o.Giro != 0 || o.Escala != 1 || !o.Colide) sb.Append(", ").Append(F(o.Giro)).Append(", ").Append(F(o.Escala));
                if (!o.Colide) sb.Append(", false");
                sb.Append(')');
                if (precisaId)
                {
                    if (!o.RecebeGi && sondasAssadas is { Count: > 0 }) sb.Append(" if oid then ps2.objeto_gi(oid, false) end");
                    if (o.AbafaSom) sb.Append(CultureInfo.InvariantCulture, $" if oid then ps2.objeto_abafa_som(oid, true, {F(Math.Clamp(o.AbafaPeso <= 0f ? 0.60f : o.AbafaPeso, 0.05f, 0.95f))}) end");
                    if (temBlinn) sb.Append(CultureInfo.InvariantCulture, $" if oid then ps2.blinn_material(oid, {F(o.BlinnForca)}, {F(Math.Clamp(o.BlinnBrilho, 2f, 128f))}, {F(o.BumpForca)}) end");
                    sb.Append(" end");
                }
                if (!o.RecebeGi || !string.IsNullOrWhiteSpace(o.MaterialGs))
                {
                    sb.Append(" --");
                    if (!o.RecebeGi) sb.Append(" sem_gi");
                    if (!string.IsNullOrWhiteSpace(o.MaterialGs)) sb.Append(" mat_gs=").Append(o.MaterialGs.Trim());
                }
                sb.Append('\n');
            }
            if (s.NeblinaLonge > 0 && s.NeblinaCor.Length == 3)
                sb.Append(CultureInfo.InvariantCulture, $"    ps2.neblina({F(s.NeblinaPerto)}, {F(s.NeblinaLonge)}, {F(s.NeblinaCor[0])}, {F(s.NeblinaCor[1])}, {F(s.NeblinaCor[2])})\n");
            else if (s.NeblinaLonge < 0)
                sb.Append("    ps2.neblina_desligar()\n");
            if (s.Lanterna != 0) sb.Append(s.Lanterna > 0 ? "    ps2.lanterna(true)\n" : "    ps2.lanterna(false)\n");
            if (s.CeuVivo is { } cv) sb.Append("    ").Append(cv.Lua()).Append('\n');
            if (s.Musica.Trim() == "-") sb.Append("    ps2.musica_parar()\n");
            else if (s.Musica.Trim().Length > 0)
                sb.Append("    if ps2.musica_atual() ~= ").Append(Texto(s.Musica.Trim())).Append(" then ps2.musica(").Append(Texto(s.Musica.Trim())).Append(") end\n");
            if (s.Luzes.Count > 0)
            {
                sb.Append("    ps2.luz_assada_ambiente(").Append(F(s.Ambiente[0])).Append(", ").Append(F(s.Ambiente[1])).Append(", ").Append(F(s.Ambiente[2])).Append(")\n");
                foreach (LuzCena l in s.Luzes)
                    sb.Append(CultureInfo.InvariantCulture, $"    ps2.luz_assada({F(l.X)}, {F(l.Y)}, {F(l.Z)}, {F(l.R)}, {F(l.G)}, {F(l.B)}, {F(l.Alcance)}{(l.Sombra ? ", true" : "")})\n");
            }
            if (sondasAssadas is { Count: > 0 })
            {
                var sondasSala = sondasAssadas.Where(p => string.Equals(p.Sala, s.Nome, StringComparison.Ordinal)).Take(32).ToList();
                if (sondasSala.Count > 0)
                {
                    sb.Append("    ps2.prt_limpar()\n");
                    foreach (SondaPrtAssada sp in sondasSala)
                    {
                        if (sp.C0.Length < 3 || sp.C1.Length < 3 || sp.C2.Length < 3 || sp.C3.Length < 3) continue;
                        sb.Append(CultureInfo.InvariantCulture,
                            $"    ps2.prt_sonda({F(sp.X)}, {F(sp.Y)}, {F(sp.Z)}, {F(sp.Raio)}, {F(sp.C0[0])}, {F(sp.C0[1])}, {F(sp.C0[2])}, {F(sp.C1[0])}, {F(sp.C1[1])}, {F(sp.C1[2])}, {F(sp.C2[0])}, {F(sp.C2[1])}, {F(sp.C2[2])}, {F(sp.C3[0])}, {F(sp.C3[1])}, {F(sp.C3[2])})\n");
                    }
                }
            }
            foreach (AmbienteCena a in s.Ambientes)
            {
                // o som pelo nome (o número muda com os sons do projeto); sem o som, nada (o jogo não quebra)
                sb.Append("    do local s = ps2.som_id(").Append(Texto(a.Som.Trim())).Append(") if s then ");
                if (a.Tipo == "ponto")
                    sb.Append(CultureInfo.InvariantCulture, $"ps2.ambiente_ponto(s, {F(a.X)}, {F(a.Y)}, {F(a.Z)}, {a.Volume}, {F(a.Alcance)})");
                else
                    sb.Append(CultureInfo.InvariantCulture,
                        $"ps2.ambiente(s, {F(a.X - a.L / 2)}, {F(a.Y)}, {F(a.Z - a.P / 2)}, {F(a.X + a.L / 2)}, {F(a.Y + a.A)}, {F(a.Z + a.P / 2)}, {a.Volume}, {F(a.Borda)}{(a.Reverb.Length > 0 ? ", " + Texto(a.Reverb) : "")})");
                sb.Append(" end end\n");
            }
            foreach (PortaCena p in s.Portas)
            {
                string porta = string.Create(CultureInfo.InvariantCulture,
                    $"ps2.porta({F(p.Min[0])}, {F(p.Min[1])}, {F(p.Min[2])}, {F(p.Max[0])}, {F(p.Max[1])}, {F(p.Max[2])}, {Texto(p.Destino)}, {F(p.X)}, {F(p.Y)}, {F(p.Z)}, {F(p.Giro)}{(p.Marca > 0 ? $", {p.Marca}" : "")})");
                if (p.Folha.Length == 0)
                {
                    sb.Append("    ").Append(porta).Append('\n');
                    continue;
                }
                // M7: a folha antes da porta (o ps2.porta_modelo vale para a última porta dada), sem colisão
                float[] f = p.FolhaLugar;
                sb.Append(CultureInfo.InvariantCulture, $"    do local folha = ps2.objeto({Texto(p.Folha)}, {F(f[0])}, {F(f[1])}, {F(f[2])}, {F(f[3])}, {F(p.FolhaEscala)}, false)\n");
                sb.Append("      ").Append(porta).Append('\n');
                sb.Append(CultureInfo.InvariantCulture, $"      if folha then ps2.porta_modelo(folha, {p.Dobradica}, {p.Abre}) end\n    end\n");
            }
            // MJ8: as zonas de câmera (a troca de sala já limpou as da sala de antes)
            foreach (CameraCena c in s.Cameras)
            {
                string caixa = string.Join(", ", c.Min.Concat(c.Max).Select(F));
                sb.Append(c.Tipo == "fixa"
                    ? $"    ps2.camera_fixa({caixa}, {string.Join(", ", c.Pontos.Select(F))})\n"
                    : $"    ps2.camera_trilho({caixa}, {{ {string.Join(", ", c.Pontos.Select(F))} }})\n");
            }
            LuaLogicaDaSala(sb, s);
            // HE2 etapa 3 (28/11): os objetos das salas das portas, lidos em segundo plano (só no modo sala do disco)
            var vizinhos = Vizinhos(s, salas);
            // as portas para uma sala só: o nome dela, e a troca para lá sai sem o fade quando o buffer fica pronto
            var destinos = s.Portas.Select(p => p.Destino).Where(d => d != s.Nome).Distinct().ToList();
            if (vizinhos.Count > 0)
                sb.Append("    ps2.sala_vizinha({ ").Append(string.Join(", ", vizinhos.Select(Texto))).Append(" }")
                  .Append(destinos.Count == 1 ? ", " + Texto(destinos[0]) : "").Append(")\n");
        }
        sb.Append("  end\nend\n");
        if (logica) sb.Append(LuaQuadroDaCena);
        return sb.ToString();
    }

    /// <summary>HE2 etapa 3: os modelos das salas a que as portas de <paramref name="s"/> levam, sem repetir, na ordem da
    /// prioridade da leitura: o que colide (a geometria e a colisão) primeiro, depois a decoração (o que não colide) e por
    /// último os itens e as folhas das portas; dentro de cada parte, na ordem das portas.</summary>
    public static List<string> Vizinhos(SalaCena s, IReadOnlyList<SalaCena> salas)
    {
        var destinos = s.Portas.Select(p => p.Destino).Where(d => d != s.Nome).Distinct()
            .Select(d => salas.FirstOrDefault(x => x.Nome == d)).OfType<SalaCena>().ToList();
        var nomes = new List<string>();
        void Por(IEnumerable<string> ms)
        {
            foreach (string m in ms)
                if (m.Length > 0 && !nomes.Contains(m)) nomes.Add(m);
        }
        foreach (SalaCena d in destinos) Por(d.Objetos.Where(o => o.Colide).Select(o => o.Modelo));
        foreach (SalaCena d in destinos) Por(d.Objetos.Where(o => !o.Colide).Select(o => o.Modelo));
        foreach (SalaCena d in destinos) Por(d.Itens.Select(i => i.Modelo).Concat(d.Portas.Select(p => p.Folha)));
        return nomes;
    }

    /// <summary>O "perigo" do gatilho: (o dano por segundo, o tipo), ou null se o valor não vale.</summary>
    public static (float Dps, string Tipo)? PerigoDoValor(string valor)
    {
        string[] p = valor.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (p.Length is < 1 or > 2 || !float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float dps) || dps <= 0 || dps > 10000) return null;
        string tipo = p.Length == 2 ? p[1] : "fogo";
        return tipo is "fogo" or "acido" or "eletrico" ? (dps, tipo) : null;
    }

    /// <summary>A sala tem itens, gatilhos ou portas com chave ou mensagem (a parte que roda a cada quadro).</summary>
    public static bool TemLogica(SalaCena s) =>
        s.Itens.Count > 0 || s.Gatilhos.Count > 0 || s.Portas.Any(p => p.Marca > 0 && (p.Chave > 0 || p.MensagemTrancada.Length > 0));

    private static string Caixa(float x0, float y0, float z0, float x1, float y1, float z1) => $"{{{F(x0)}, {F(y0)}, {F(z0)}, {F(x1)}, {F(y1)}, {F(z1)}}}";

    private static void LuaLogicaDaSala(StringBuilder sb, SalaCena s)
    {
        foreach (ItemCena i in s.Itens)
        {
            // pego antes (a marca ligada, até depois de carregar o save): nem aparece
            sb.Append(CultureInfo.InvariantCulture, $"    if not ps2.marca({i.Marca}) then\n");
            sb.Append("      local obj = nil\n");
            if (i.Modelo.Length > 0)
                sb.Append(CultureInfo.InvariantCulture, $"      obj = ps2.objeto({Texto(i.Modelo)}, {F(i.X)}, {F(i.Y)}, {F(i.Z)}, {F(i.Giro)}, {F(i.Escala)}, false)\n");
            sb.Append(CultureInfo.InvariantCulture,
                $"      cena_vivos[#cena_vivos + 1] = {{ t = \"item\", x = {F(i.X)}, y = {F(i.Y)}, z = {F(i.Z)}, r2 = {F(i.Raio * i.Raio)}, item = {i.Item}, q = {i.Quantidade}, m = {i.Marca}, b = {Texto(i.Botao)}, msg = {Texto(i.Mensagem)}, obj = obj }}\n");
            sb.Append("    end\n");
        }
        foreach (GatilhoCena g in s.Gatilhos.Where(g => g.Acao == "perigo"))
            if (PerigoDoValor(g.Valor) is { } pg)
                sb.Append(CultureInfo.InvariantCulture, $"    ps2.zona_perigo({F(g.X - g.L / 2)}, {F(g.Z - g.P / 2)}, {F(g.X + g.L / 2)}, {F(g.Z + g.P / 2)}, {F(pg.Dps)}, {Texto(pg.Tipo)})\n");
        foreach (GatilhoCena g in s.Gatilhos.Where(g => g.Acao != "perigo"))
        {
            string chegada = g.Acao == "ir_para" && g.Chegada.Length == 4 ? $", c = {{{F(g.Chegada[0])}, {F(g.Chegada[1])}, {F(g.Chegada[2])}, {F(g.Chegada[3])}}}" : "";
            // M7: o botão e o aviso; o cadeado com as chaves, se gasta e a legenda de abrir
            string botao = g.Botao.Length > 0 ? $", b = {Texto(g.Botao)}, av = {Texto(g.AvisoNaTela())}" : "";
            string cadeado = g.Acao == "cadeado"
                ? $", ch = {{{string.Join(", ", g.Chaves.Select(k => k.ToString(CultureInfo.InvariantCulture)))}}}, gasta = {(g.GastaChaves ? "true" : "false")}, ab = {Texto(g.Abriu.Trim())}"
                : "";
            string cada = g.Acao == "evento" ? $", cada = {g.Cada}" : ""; // P34: o ritmo do "ficar"
            sb.Append(CultureInfo.InvariantCulture,
                $"    cena_vivos[#cena_vivos + 1] = {{ t = \"gat\", a = {Caixa(g.X - g.L / 2, g.Y, g.Z - g.P / 2, g.X + g.L / 2, g.Y + g.A, g.Z + g.P / 2)}, acao = {Texto(g.Acao)}, v = {Texto(g.Valor.Trim())}, m = {g.Marca}, req = {g.Requer}{chegada}{botao}{cadeado}{cada} }}\n");
        }
        foreach (PortaCena p in s.Portas.Where(p => p.Marca > 0 && (p.Chave > 0 || p.MensagemTrancada.Length > 0)))
            sb.Append(CultureInfo.InvariantCulture,
                $"    cena_vivos[#cena_vivos + 1] = {{ t = \"porta\", a = {Caixa(p.Min[0], p.Min[1], p.Min[2], p.Max[0], p.Max[1], p.Max[2])}, m = {p.Marca}, chave = {p.Chave}, gasta = {(p.GastaChave ? "true" : "false")}, msg = {Texto(p.MensagemTrancada)}, abriu = {Texto(p.MensagemAbriu)} }}\n");
    }

    /// <summary>
    /// A parte que roda a cada quadro: confere a posição do jogador contra os itens, os gatilhos e as portas com chave da
    /// sala (só contas de distância e de caixa, poucas por sala) e embrulha a function quadro do jogo, que continua a ser
    /// chamada depois. A porta com chave liga a marca dela quando o jogador entra com a chave: no quadro seguinte a engine
    /// vê a marca e abre (sala.c).
    /// </summary>
    public const string LuaQuadroDaCena = """

        -- AUTO-GERADO pelo Studio (Ps2Cena): os itens no chão, os gatilhos de área e as portas com chave do cena.json.
        cena_vivos = cena_vivos or {}

        -- P34 (14/11/2026): o volume genérico do roteiro (a ação "evento"): o jogo registra as funções pelo nome do evento
        -- e recebe a entrada, o "ficar" no ritmo da área (cada tantos quadros dentro, com os quadros desde a entrada) e a
        -- saída. Com a marca, acontece uma vez só (a 2ª entrada não chama nada).
        cena_eventos = cena_eventos or { entrar = {}, ficar = {}, sair = {} }
        function ps2.ao_entrar(nome, f) cena_eventos.entrar[nome] = f end
        function ps2.ao_ficar(nome, f) cena_eventos.ficar[nome] = f end
        function ps2.ao_sair(nome, f) cena_eventos.sair[nome] = f end
        local function cena_evento(tipo, v, n)
          local f = cena_eventos[tipo][v.v]
          if f then f(v.v, n) end
        end

        local function cena_entrou(v)
          if v.t == "porta" then
            if ps2.marca(v.m) then return end
            if v.chave > 0 and ps2.inventario_qtd(v.chave) > 0 then
              if v.gasta then ps2.inventario_remover(v.chave, 1) end
              ps2.marca(v.m, true)
              if v.abriu ~= "" then ps2.legenda(v.abriu, 3) end
            elseif v.msg ~= "" then
              ps2.legenda(v.msg, 3)
            end
            return
          end
          if v.m > 0 and ps2.marca(v.m) then return end
          if v.acao == "cadeado" then
            -- (M7, o cadeado do PS1) todas as chaves: abre (a marca liga e a porta dela destranca); faltou uma: a legenda
            for _, k in ipairs(v.ch) do
              if ps2.inventario_qtd(k) == 0 then
                if v.v ~= "" then ps2.legenda(v.v, 3) end
                return
              end
            end
            if v.gasta then for _, k in ipairs(v.ch) do ps2.inventario_remover(k, 1) end end
            ps2.marca(v.m, true)
            if v.ab ~= "" then ps2.legenda(v.ab, 3) end
            return
          end
          if v.req > 0 and ps2.inventario_qtd(v.req) == 0 then return end
          if v.acao == "evento" then
            v.ativo, v.fq = true, 0
            cena_evento("entrar", v, 0)
          elseif v.acao == "mensagem" then ps2.legenda(v.v, 4)
          elseif v.acao == "som" then local s = ps2.som_id(v.v) if s then ps2.som(s) end
          elseif v.acao == "marca" then ps2.marca(tonumber(v.v), true)
          elseif v.acao == "video" then ps2.video(v.v)
          elseif v.acao == "ir_para" then local c = v.c or {0, 0, 0, 0} ps2.ir_para(v.v, c[1], c[2], c[3], c[4])
          elseif v.acao == "esconder" then ps2.esconder(true)
          end
          if v.m > 0 then ps2.marca(v.m, true) end
        end

        -- o aviso na tela perto do item (07/11, o prompt do PS1): a linha 6 do HUD, só enquanto a cena escreveu nela
        local cena_aviso = nil

        function cena_quadro()
          if #cena_vivos == 0 then return end
          local px, py, pz = ps2.jogador()
          if not px then return end
          local aviso = nil
          for _, v in ipairs(cena_vivos) do
            if v.t == "item" then
              if not v.pego then
                local dx, dy, dz = px - v.x, py - v.y, pz - v.z
                local perto = dx * dx + dy * dy + dz * dz <= v.r2
                if perto then aviso = string.upper(v.b) .. "  PEGAR" end
                if perto and ps2.botao(v.b) then
                  v.pego = true
                  ps2.inventario_adicionar(v.item, v.q)
                  ps2.marca(v.m, true)
                  if v.obj then ps2.objeto_esconder(v.obj) end
                  if v.msg ~= "" then ps2.legenda(v.msg, 3) end
                end
              end
            else
              local a = v.a
              local d = px >= a[1] and px <= a[4] and py >= a[2] and py <= a[5] and pz >= a[3] and pz <= a[6]
              if v.b then
                -- (M7) com botão: o aviso dentro da área enquanto há o que fazer, e a ação a cada aperto (não a cada
                -- quadro com o botão seguro: o ps2.botao diz se está apertado agora)
                local livre = d and not (v.m > 0 and ps2.marca(v.m))
                local bt = livre and ps2.botao(v.b)
                if livre then aviso = string.upper(v.b) .. "  " .. v.av end
                if bt and not v.ap then cena_entrou(v) end
                v.ap = bt
              else
                if d and not v.dentro then cena_entrou(v)
                elseif d and v.ativo then
                  -- P34: o "ficar" a cada v.cada quadros dentro (n = os quadros desde a entrada)
                  v.fq = v.fq + 1
                  if v.fq % v.cada == 0 then cena_evento("ficar", v, v.fq) end
                end
                if not d and v.dentro and v.acao == "esconder" then ps2.esconder(false) end
                if not d and v.dentro and v.ativo then
                  v.ativo = false
                  cena_evento("sair", v, v.fq)
                end
              end
              v.dentro = d
            end
          end
          if aviso ~= cena_aviso then
            ps2.texto(6, 260, 380, aviso or "")
            cena_aviso = aviso
          end
        end

        do
          local quadro_do_jogo = quadro
          function quadro(n)
            cena_quadro()
            if quadro_do_jogo then quadro_do_jogo(n) end
          end
        end

        """;
}
