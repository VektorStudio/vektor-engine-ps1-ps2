namespace Ps1Engine.Core.Scene;

/// <summary>Papel do personagem no jogo.</summary>
public enum CharacterRole : byte
{
    /// <summary>Só enfeite (não age).</summary>
    Neutro = 0,

    /// <summary>O personagem do jogador (o jogo usa o chamado "Jogador", ou o primeiro com este papel).</summary>
    Jogador = 1,

    /// <summary>Inimigo: colocado numa sala, persegue e ataca o jogador.</summary>
    Inimigo = 2,
}

/// <summary>Como o personagem se move.</summary>
public enum CharacterMovement : byte
{
    /// <summary>Anda pelo chão (Y = 0).</summary>
    Chao = 0,

    /// <summary>Voa na altura de voo e mergulha para atacar (pássaros).</summary>
    Voo = 1,
}

/// <summary>
/// Perfil de jogo do personagem (guardado na raiz, junto com os clipes, e exportado para o C). Distâncias em metros,
/// tempos em segundos, velocidades em metros por segundo; vida cheia do jogador = 100.
/// </summary>
public sealed record CharacterProfile
{
    public CharacterRole Role { get; init; } = CharacterRole.Neutro;
    public CharacterMovement Movement { get; init; } = CharacterMovement.Chao;

    /// <summary>Vida (o jogador começa com 100; um tiro tira <see cref="ShotDamage"/>).</summary>
    public int Health { get; init; } = 100;

    /// <summary>Vida que o ataque deste personagem tira do jogador.</summary>
    public int AttackDamage { get; init; } = 10;

    public float WalkSpeed { get; init; } = 1.4f;
    public float RunSpeed { get; init; } = 4f;

    /// <summary>A partir desta distância o inimigo vê o jogador e vai atrás dele.</summary>
    public float SightRange { get; init; } = 8f;

    /// <summary>Distância em que o ataque acerta.</summary>
    public float AttackRange { get; init; } = 1.2f;

    /// <summary>Tempo entre dois ataques.</summary>
    public float AttackCooldown { get; init; } = 1.2f;

    /// <summary>Quadro do clipe "atacar" em que o golpe acerta (antes disso o jogador ainda pode fugir).</summary>
    public int AttackHitFrame { get; init; } = 6;

    /// <summary>Altura de voo (metros acima do chão) para quem voa.</summary>
    public float FlyHeight { get; init; }

    /// <summary>Raio do corpo para o tiro acertar (metros).</summary>
    public float HitRadius { get; init; } = 0.4f;

    /// <summary>Altura do centro do corpo acima dos pés (onde o tiro mira).</summary>
    public float BodyHeight { get; init; } = 0.9f;

    /// <summary>Segundos de veneno que o golpe deste personagem deixa no jogador (0 = não envenena).</summary>
    public float PoisonSeconds { get; init; }

    // os spawns do inimigo posto numa sala (item 48d); o padrão (1 ao mesmo tempo, 1 no total, ao entrar) é o de sempre

    /// <summary>Quantos deste inimigo ao mesmo tempo na sala (1 a 8).</summary>
    public int SpawnMax { get; init; } = 1;

    /// <summary>Quantos nascem no total enquanto o jogador está na sala (0 = sem fim, até 99).</summary>
    public int SpawnTotal { get; init; } = 1;

    /// <summary>true: nasce quando o jogador chega a <see cref="SpawnDistance"/>; false: ao entrar na sala.</summary>
    public bool SpawnNear { get; init; }

    /// <summary>A distância da proximidade (metros).</summary>
    public float SpawnDistance { get; init; } = 5f;

    /// <summary>Segundos entre um nascer e o próximo.</summary>
    public float SpawnCooldown { get; init; } = 2f;

    /// <summary>Vencidos todos os do total, não voltam mais (fica no save do cartão).</summary>
    public bool SpawnOnce { get; init; }

    /// <summary>
    /// A variação de cor por faixa deste inimigo posto na sala (DT-232, as do editor de personagem): -1 = em roda (cada um
    /// que nasce pega a próxima: a base e depois as variações), 0 = a base, 1 a <see cref="MaxPaletas"/> = a variação.
    /// </summary>
    public int SpawnPalette { get; init; } = -1;

    /// <summary>
    /// A condição dos scripts para nascer (eventos.ps1s): 0 = sempre; N (1 a 32) = só com a flag N ligada; -N = só com ela
    /// desligada. Na sala, quem espera a flag nasce no quadro em que ela liga (um script faz o inimigo chegar).
    /// </summary>
    public int SpawnFlag { get; init; }

    /// <summary>
    /// As variações de cor por faixa (item 53f, o editor de personagem): cada uma com a cor (0xRRGGBB; -1 = a faixa fica)
    /// das 5 faixas, na ordem pele, olhos, cabelo, roupa 1, roupa 2. No PS1 os inimigos do mesmo modelo nascem com uma
    /// variação cada (a base e depois estas, em roda). null = nenhuma.
    /// </summary>
    public IReadOnlyList<int[]>? Paletas { get; init; }

    /// <summary>
    /// O rosto do PS1 com textura (DT-233, o editor de personagem): o nome da textura na biblioteca do projeto
    /// (<c>assets/textures/tex_&lt;nome&gt;.tim</c>, as células lado a lado), o nome de cada expressão (a 0 é o rosto
    /// neutro) e a largura de cada célula em texels. Os triângulos com UV da peça "Cabeça" são o rosto. null = sem rosto.
    /// </summary>
    public string? RostoTextura { get; init; }

    /// <summary>
    /// O corpo do PS1 com textura (27/10): o nome da textura na biblioteca do projeto (<c>assets/textures/tex_&lt;nome&gt;.tim</c>,
    /// 4 ou 8 bits, numa página só). Cada peça com UV em todos os triângulos sai com ela (na cabeça com rosto, os triângulos
    /// antes do rosto); as peças sem UV continuam lisas. null = o corpo liso de sempre.
    /// </summary>
    public string? CorpoTextura { get; init; }

    /// <summary>
    /// As variações da pele (29/10): nome → imagem PNG do projeto, do tamanho da <see cref="CorpoTextura"/> (a máscara
    /// arrancada, o corpo queimado). O build guarda só o retângulo que muda, nas cores da paleta da pele, e o comando
    /// <c>pele "Personagem" "nome"</c> do roteiro o copia para a VRAM (<c>pele "Personagem" ""</c> volta a original).
    /// </summary>
    public IReadOnlyDictionary<string, string>? CorpoVariantes { get; init; }

    /// <summary>As expressões do rosto do PS1 (a ordem das células).</summary>
    public IReadOnlyList<string>? RostoExpressoes { get; init; }

    /// <summary>A largura de cada célula do rosto do PS1 (texels).</summary>
    public int RostoCelula { get; init; } = 32;

    /// <summary>
    /// Quantos triângulos do fim da peça "Cabeça" são o rosto (27/10: com o corpo com textura, a cabeça tem UV também no
    /// começo); 0 = o rosto começa no 1º triângulo com UV da cabeça (os personagens de antes).
    /// </summary>
    public int RostoTriangulos { get; init; }

    /// <summary>
    /// Bloco 3 (29/10): o NPC. O personagem Neutro marcado como NPC entra na sala (os outros neutros continuam fora): fica
    /// no lugar onde está na cena (a caixa 0 x 0) ou anda devagar dentro da caixa de <see cref="NpcZonaLargura"/> x
    /// <see cref="NpcZonaFundo"/> m em volta dali; vira a cabeça para o jogador a menos de 2,5 m e, com "Interagir" perto
    /// e de frente, fala <see cref="NpcFala"/> (até 3 linhas) com a voz por fonema no <see cref="NpcTimbre"/> (0 homem,
    /// 1 mulher, 2 idoso, 3 monstro, 4 rádio).
    /// </summary>
    public bool Npc { get; init; }

    public float NpcZonaLargura { get; init; }

    public float NpcZonaFundo { get; init; }

    public int NpcTimbre { get; init; }

    public IReadOnlyList<string>? NpcFala { get; init; }

    /// <summary>
    /// F7 (29/11): os sons nos quadros da animação, além dos passos que o Studio acha sozinho: em cada clipe, até
    /// <see cref="ClipSoundsPorClipe"/> marcadores (o quadro, o som do banco e o tom em centésimos de semitom, somado à
    /// variação do próprio som). O PS1 e o PS2 tocam o som quando a animação passa pelo quadro (com a volta do laço).
    /// </summary>
    public IReadOnlyList<ClipSound>? ClipSounds { get; init; }

    public const int ClipSoundsPorClipe = 4;
    public const int ClipSoundMaxCents = 200;

    /// <summary>
    /// 02/11 (o Arthur do Hollow Creek): o NPC acompanha o jogador. Anda até ficar a 1,6 m dele quando ele se afasta mais
    /// de 2,4 m (pela grade de navegação da sala, batendo nas caixas como os inimigos), aperta o passo longe e, ao trocar de
    /// sala, aparece perto do jogador. Com a caixa da zona, a zona fica sem uso.
    /// </summary>
    public bool NpcSeguir { get; init; }

    /// <summary>02/11: a flag do roteiro (1 a 255) que tem de estar ligada para o NPC aparecer; 0 = sempre.</summary>
    public int NpcFlag { get; init; }

    /// <summary>02/11: a flag do roteiro (1 a 255) que, ligada, tira o NPC (o Arthur levado na emboscada); 0 = nunca.</summary>
    public int NpcAteFlag { get; init; }

    /// <summary>Os timbres da voz por fonema (voz.h).</summary>
    public static readonly string[] NpcTimbres = ["Homem (grave)", "Mulher (aguda)", "Idoso (trêmulo)", "Monstro (gutural)", "Rádio"];

    /// <summary>Até quantas linhas e bytes por linha a fala do NPC tem (a caixa de mensagem do jogo).</summary>
    public const int NpcLinhas = 3, NpcBytesLinha = 95;

    /// <summary>O máximo de variações de cor por faixa (o uint8 do jogo).</summary>
    public const int MaxPaletas = 15;

    /// <summary>Dano de um tiro do jogador (o mesmo para todos os inimigos).</summary>
    public const int ShotDamage = 25;

    /// <summary>Confere os valores; devolve os problemas (lista vazia = ok).</summary>
    public List<string> Validate()
    {
        var p = new List<string>();
        if (Health is < 1 or > 9999) p.Add("vida de 1 a 9999");
        if (AttackDamage is < 0 or > 1000) p.Add("dano de 0 a 1000");
        if (WalkSpeed is < 0 or > 30 || RunSpeed is < 0 or > 30) p.Add("velocidade de 0 a 30 m/s");
        if (SightRange is < 0 or > 64 || AttackRange is < 0 or > 16) p.Add("visão até 64 m e ataque até 16 m");
        if (AttackCooldown is < 0.1f or > 30) p.Add("intervalo de ataque de 0,1 a 30 s");
        if (AttackHitFrame is < 0 or > 600) p.Add("quadro do golpe de 0 a 600");
        if (FlyHeight is < 0 or > 16) p.Add("altura de voo de 0 a 16 m");
        if (HitRadius is <= 0 or > 8 || BodyHeight is < 0 or > 8) p.Add("raio do corpo e altura do corpo até 8 m");
        if (PoisonSeconds is < 0 or > 30) p.Add("veneno de 0 a 30 s");
        if (SpawnMax is < 1 or > 8) p.Add("de 1 a 8 ao mesmo tempo");
        if (Npc)
        {
            if (NpcZonaLargura is < 0 or > 30 || NpcZonaFundo is < 0 or > 30) p.Add("a zona do NPC de 0 a 30 m");
            if (NpcTimbre < 0 || NpcTimbre >= NpcTimbres.Length) p.Add($"o timbre do NPC de 0 a {NpcTimbres.Length - 1}");
            if (NpcFlag is < 0 or > 255 || NpcAteFlag is < 0 or > 255) p.Add("as flags do NPC de 0 a 255");
            if (NpcFala is { } fala && (fala.Count > NpcLinhas || fala.Any(l => System.Text.Encoding.UTF8.GetByteCount(l ?? "") > NpcBytesLinha)))
                p.Add($"a fala do NPC: até {NpcLinhas} linhas de {NpcBytesLinha} bytes");
        }
        if (ClipSounds is { } sons)
        {
            foreach (ClipSound s in sons)
            {
                if (s.Frame is < 0 or > 600 || s.Cents is < -ClipSoundMaxCents or > ClipSoundMaxCents || !ClipSound.IdValido(s.Sound) || string.IsNullOrWhiteSpace(s.Clip))
                    p.Add($"o som do clipe \"{s.Clip} {s.Frame} {s.Sound} {s.Cents}\": quadro de 0 a 600, som de 1 a 16 letras A-Z, 0-9 e _, tom de -{ClipSoundMaxCents} a {ClipSoundMaxCents}");
            }
            if (sons.GroupBy(s => s.Clip).Any(g => g.Count() > ClipSoundsPorClipe)) p.Add($"até {ClipSoundsPorClipe} sons por clipe");
        }
        if (SpawnTotal is < 0 or > 99) p.Add("total de 0 (sem fim) a 99");
        if (SpawnDistance is < 0 or > 64) p.Add("proximidade até 64 m");
        if (SpawnCooldown is < 0 or > 60) p.Add("espera de 0 a 60 s");
        if (SpawnOnce && SpawnTotal == 0) p.Add("\"uma vez só\" precisa de um total (o sem fim nunca acaba)");
        if (SpawnPalette is < -1 or > MaxPaletas) p.Add($"variação de cor de -1 (em roda), 0 (a base) a {MaxPaletas}");
        if (SpawnFlag is < -32 or > 32) p.Add("flag para nascer de -32 a 32 (0 = sempre)");
        if (Paletas != null && (Paletas.Count > MaxPaletas || Paletas.Any(x => x.Length != 5 || x.Any(c => c is < -1 or > 0xFFFFFF))))
            p.Add($"até {MaxPaletas} variações de cor, cada uma com 5 faixas (0xRRGGBB ou -1)");
        return p;
    }
}

/// <summary>F7: um som num quadro do clipe (o quadro da animação de 30 por segundo, o som do banco e o tom extra).</summary>
public sealed record ClipSound(string Clip, int Frame, string Sound, int Cents = 0)
{
    /// <summary>O nome do som como o banco guarda (1 a 16 de A-Z, 0-9 e _).</summary>
    public static bool IdValido(string? id) =>
        !string.IsNullOrEmpty(id) && id.Length <= 16 && id.All(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_');

    /// <summary>O texto do Studio: uma linha por som, "clipe quadro SOM [tom]" (ex.: "atacar 9 GOLPE -100").</summary>
    public static string Texto(IReadOnlyList<ClipSound>? sons) =>
        sons is null ? "" : string.Join("\n", sons.Select(s => s.Cents == 0
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{s.Clip} {s.Frame} {s.Sound}")
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{s.Clip} {s.Frame} {s.Sound} {s.Cents}")));

    /// <summary>Lê o texto do Studio; null = alguma linha fora do formato (o motivo em <paramref name="erro"/>).</summary>
    public static List<ClipSound>? Ler(string? texto, out string erro)
    {
        erro = "";
        var l = new List<ClipSound>();
        foreach (string linha in (texto ?? "").Split('\n'))
        {
            string[] p = linha.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 0) continue;
            /* o clipe pode ter espaço ("ser atingido"): lido de trás para a frente, com o tom só quando o último é número
             * e o penúltimo não */
            int n = p.Length, cents = 0;
            bool comTom = n >= 4 && Num(p[n - 1], out cents) && !Num(p[n - 2], out _);
            int iSom = comTom ? n - 2 : n - 1;
            if (!comTom) cents = 0;
            if (iSom < 2 || !Num(p[iSom - 1], out int q))
            {
                erro = $"\"{linha.Trim()}\": use \"clipe quadro SOM [tom]\"";
                return null;
            }
            l.Add(new ClipSound(string.Join(' ', p[..(iSom - 1)]), q, p[iSom].ToUpperInvariant(), cents));
        }
        return l;
    }

    private static bool Num(string s, out int v) =>
        int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out v);
}
