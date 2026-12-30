using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ps1Engine.Core.Gameplay;

[JsonConverter(typeof(JsonStringEnumConverter<WeaponKindDef>))]
public enum WeaponKindDef : byte
{
    Fogo = 0,
    Melee = 1,
    Projetil = 2,
}

[JsonConverter(typeof(JsonStringEnumConverter<ItemKindDef>))]
public enum ItemKindDef : byte
{
    Chave = 0,
    Cura = 1,
    Municao = 2,
    Arma = 3,
    Material = 4,
}

public sealed class WeaponDefItem
{
    public string Id { get; set; } = "pistola";
    public string Name { get; set; } = "PISTOLA 9MM";
    public WeaponKindDef Kind { get; set; } = WeaponKindDef.Fogo;
    public int ItemId { get; set; }
    public int AmmoItem { get; set; }
    public int MagSize { get; set; } = 12;
    public int Damage { get; set; } = 28;
    public int RangeUnits { get; set; } = 20480;
    public int CooldownMs { get; set; } = 320;
    public int ReloadMs { get; set; } = 900;
    public int ArcDeg { get; set; } = 70;
    public int AoeRadius { get; set; }
    public string SoundFire { get; set; } = "TIRO";
    public string SoundReload { get; set; } = "ENGAT";
}

public sealed class ItemMetaItem
{
    public int Id { get; set; } = 1;
    public string Name { get; set; } = "ITEM";
    public string Desc { get; set; } = "Item do inventario.";
    public ItemKindDef Kind { get; set; } = ItemKindDef.Chave;
    public int HealHp { get; set; }
    public int PriceGold { get; set; } = 40;
    public byte R { get; set; } = 200;
    public byte G { get; set; } = 200;
    public byte B { get; set; } = 210;
}

public sealed class RecipeDefItem
{
    public int ItemA { get; set; } = 2;
    public int QtyA { get; set; } = 1;
    public int ItemB { get; set; } = 2;
    public int QtyB { get; set; } = 1;
    public int ResultItem { get; set; } = 3;
    public int ResultQty { get; set; } = 1;
}

public sealed class ShopDefItem
{
    public string Title { get; set; } = "MERCADOR CENTRAL";
    public List<int> ItemIds { get; set; } = [2, 3, 4, 7];
    public List<int> Prices { get; set; } = [40, 120, 35, 50];
}

public sealed class SpellDefItem
{
    public string Name { get; set; } = "IGNIS";
    public int MpCost { get; set; } = 6;
    public int Power { get; set; } = 32;
    public bool Aoe { get; set; }
    public byte R { get; set; } = 245;
    public byte G { get; set; } = 110;
    public byte B { get; set; } = 40;
}

public sealed class RpgConfigDef
{
    public int InitialGold { get; set; } = 120;
    public int InitialLevel { get; set; } = 1;
    public int InitialMp { get; set; } = 24;
    public int InitialAtk { get; set; } = 14;
    public int InitialDef { get; set; } = 6;
    public int InitialSpd { get; set; } = 12;
}

/// <summary>
/// Dados universais de jogo em <c>arsenal.json</c>: multiplas armas, metadados de itens, receitas de combinacao,
/// lojas de NPC, magias e atributos de RPG. Compilado para <c>src/arsenal_data.c</c> sobrescrevendo as tabelas fracas.
/// </summary>
public sealed class ArsenalFile
{
    public const string FileName = "arsenal.json";
    public int Version { get; set; } = 1;
    public RpgConfigDef RpgInitial { get; set; } = new();
    public List<WeaponDefItem> Weapons { get; set; } = [];
    public List<ItemMetaItem> Items { get; set; } = [];
    public List<RecipeDefItem> Recipes { get; set; } = [];
    public List<ShopDefItem> Shops { get; set; } = [];
    public List<SpellDefItem> Spells { get; set; } = [];

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string PathIn(string projectDir) => Path.Combine(projectDir, FileName);

    public static ArsenalFile Defaults() => new()
    {
        RpgInitial = new RpgConfigDef(),
        Weapons =
        [
            new() { Id = "pistola", Name = "PISTOLA 9MM", Kind = WeaponKindDef.Fogo, ItemId = 0, AmmoItem = 0, MagSize = 12, Damage = 28, RangeUnits = 20480, CooldownMs = 320, ReloadMs = 900, SoundFire = "TIRO", SoundReload = "ENGAT" },
            new() { Id = "faca", Name = "FACA TATICA", Kind = WeaponKindDef.Melee, ItemId = 0, AmmoItem = 0, MagSize = 0, Damage = 34, RangeUnits = 1536, CooldownMs = 280, ReloadMs = 0, ArcDeg = 70, SoundFire = "", SoundReload = "" },
            new() { Id = "esping", Name = "ESPINGARDA", Kind = WeaponKindDef.Fogo, ItemId = 0, AmmoItem = 0, MagSize = 6, Damage = 65, RangeUnits = 10240, CooldownMs = 750, ReloadMs = 1200, SoundFire = "TIRO", SoundReload = "ENGAT" },
            new() { Id = "granada", Name = "LANCA-GRANADAS", Kind = WeaponKindDef.Projetil, ItemId = 0, AmmoItem = 0, MagSize = 4, Damage = 85, RangeUnits = 14336, CooldownMs = 900, ReloadMs = 1300, ArcDeg = 350, AoeRadius = 2048, SoundFire = "TIRO", SoundReload = "ENGAT" },
        ],
        Items =
        [
            new() { Id = 1, Name = "CHAVE MESTRA", Desc = "Abre portas trancadas do setor.", Kind = ItemKindDef.Chave, HealHp = 0, PriceGold = 0, R = 235, G = 200, B = 60 },
            new() { Id = 2, Name = "ERVA VERDE", Desc = "Restaura 45 pontos de vitalidade.", Kind = ItemKindDef.Cura, HealHp = 45, PriceGold = 40, R = 70, G = 210, B = 95 },
            new() { Id = 3, Name = "KIT MEDICO", Desc = "Restaura completamente a vitalidade.", Kind = ItemKindDef.Cura, HealHp = 100, PriceGold = 120, R = 220, G = 70, B = 70 },
            new() { Id = 4, Name = "MUNICAO 9MM", Desc = "Caixa de cartuchos padrao 9mm.", Kind = ItemKindDef.Municao, HealHp = 0, PriceGold = 35, R = 220, G = 175, B = 55 },
            new() { Id = 7, Name = "ANTIDOTO", Desc = "Neutraliza veneno e restaura 25 HP.", Kind = ItemKindDef.Cura, HealHp = 25, PriceGold = 50, R = 80, G = 160, B = 235 },
            new() { Id = 8, Name = "POLVORA", Desc = "Material combinavel para criar balas.", Kind = ItemKindDef.Material, HealHp = 0, PriceGold = 25, R = 140, G = 140, B = 155 },
        ],
        Recipes =
        [
            new() { ItemA = 2, QtyA = 1, ItemB = 2, QtyB = 1, ResultItem = 3, ResultQty = 1 },
            new() { ItemA = 8, QtyA = 1, ItemB = 8, QtyB = 1, ResultItem = 4, ResultQty = 5 },
        ],
        Shops = [new ShopDefItem()],
        Spells =
        [
            new() { Name = "IGNIS", MpCost = 6, Power = 32, Aoe = false, R = 245, G = 110, B = 40 },
            new() { Name = "CURA", MpCost = 5, Power = -40, Aoe = false, R = 75, G = 235, B = 125 },
            new() { Name = "TROVAO", MpCost = 10, Power = 52, Aoe = true, R = 130, G = 200, B = 255 },
        ],
    };

    public static ArsenalFile LoadOrDefaults(string projectDir)
    {
        string p = PathIn(projectDir);
        if (!File.Exists(p)) return Defaults();
        ArsenalFile f = JsonSerializer.Deserialize<ArsenalFile>(File.ReadAllText(p), JsonOpts) ?? throw new InvalidDataException("arsenal.json vazio.");
        f.Weapons ??= [];
        f.Items ??= [];
        f.Recipes ??= [];
        f.Shops ??= [];
        f.Spells ??= [];
        f.RpgInitial ??= new RpgConfigDef();
        return f;
    }

    public void Save(string projectDir)
    {
        string p = PathIn(projectDir);
        File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(this, JsonOpts));
        File.Move(p + ".tmp", p, overwrite: true);
    }
}

public sealed record ArsenalBuildResult(List<string> Problems, List<string> Log)
{
    public bool Ok => Problems.Count == 0;
}

public static class ArsenalCodegen
{
    public const string GeneratorMarker = "AUTO-GERADO PELO PS1 ENGINE (ArsenalCodegen)";

    private static string Esc(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (c == '\\') sb.Append("\\\\");
            else if (c == '"') sb.Append("\\\"");
            else if (c == '\r' || c == '\n') sb.Append(' ');
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static string StrOrNull(string? s) => string.IsNullOrWhiteSpace(s) ? "NULL" : $"\"{Esc(s)}\"";

    public static string Generate(ArsenalFile f)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine(ci, $"/* {GeneratorMarker} a partir de arsenal.json: nao edite a mao. */");
        sb.AppendLine("#include \"arsenal.h\"");
        sb.AppendLine("#include \"rpg_loja.h\"");
        sb.AppendLine("#include <stddef.h>");
        sb.AppendLine();

        int wc = Math.Clamp(f.Weapons.Count, 0, 8);
        sb.AppendLine("const WeaponDef g_ArsenalWeapons[ARSENAL_MAX_WEAPONS] = {");
        for (int i = 0; i < 8; i++)
        {
            if (i < wc)
            {
                WeaponDefItem w = f.Weapons[i];
                sb.AppendLine(string.Create(ci,
                    $"    {{ \"{Esc(w.Id)}\", \"{Esc(w.Name)}\", ARMA_{w.Kind.ToString().ToUpperInvariant()}, {(int)Math.Clamp(w.ItemId, 0, 32)}, {(int)Math.Clamp(w.AmmoItem, 0, 32)}, {(int)Math.Clamp(w.MagSize, 0, 255)}, {(int)Math.Clamp(w.Damage, 0, 65000)}, {(int)Math.Clamp(w.RangeUnits, 128, 65000)}, {(int)Math.Clamp(w.CooldownMs, 0, 65000)}, {(int)Math.Clamp(w.ReloadMs, 0, 65000)}, {(int)Math.Clamp(w.ArcDeg, -32000, 32000)}, {(int)Math.Clamp(w.AoeRadius, 0, 32000)}, {StrOrNull(w.SoundFire)}, {StrOrNull(w.SoundReload)} }},"));
            }
            else
            {
                sb.AppendLine("    { NULL, NULL, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, NULL, NULL },");
            }
        }
        sb.AppendLine("};");
        sb.AppendLine(ci, $"const uint8_t g_ArsenalWeaponCount = {wc};");
        sb.AppendLine();

        var itemById = f.Items.Where(x => x.Id is >= 1 and <= 32).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First());
        sb.AppendLine("const ItemMetaDef g_ArsenalItems[INVENTORY_ITEMS] = {");
        for (int id = 1; id <= 32; id++)
        {
            if (itemById.TryGetValue(id, out ItemMetaItem? it))
            {
                sb.AppendLine(string.Create(ci,
                    $"    {{ \"{Esc(it.Name)}\", \"{Esc(it.Desc)}\", ITEM_KIND_{it.Kind.ToString().ToUpperInvariant()}, {(int)Math.Clamp(it.HealHp, 0, 255)}, {(int)Math.Clamp(it.PriceGold, 0, 65000)}, {it.R}, {it.G}, {it.B}, 0 }},"));
            }
            else
            {
                sb.AppendLine("    { NULL, NULL, 0, 0, 0, 120, 130, 150, 0 },");
            }
        }
        sb.AppendLine("};");
        sb.AppendLine();

        int rc = Math.Clamp(f.Recipes.Count, 0, 16);
        sb.AppendLine("const InventoryRecipe g_ArsenalRecipes[16] = {");
        for (int i = 0; i < 16; i++)
        {
            if (i < rc)
            {
                RecipeDefItem r = f.Recipes[i];
                sb.AppendLine(string.Create(ci, $"    {{ {Math.Clamp(r.ItemA, 1, 32)}, {Math.Clamp(r.QtyA, 1, 99)}, {Math.Clamp(r.ItemB, 1, 32)}, {Math.Clamp(r.QtyB, 1, 99)}, {Math.Clamp(r.ResultItem, 1, 32)}, {Math.Clamp(r.ResultQty, 1, 99)} }},"));
            }
            else sb.AppendLine("    { 0, 0, 0, 0, 0, 0 },");
        }
        sb.AppendLine("};");
        sb.AppendLine(ci, $"const uint8_t g_ArsenalRecipeCount = {rc};");
        sb.AppendLine();

        RpgConfigDef rpg = f.RpgInitial;
        sb.AppendLine(string.Create(ci,
            $"const RpgStats g_RpgInitialStats = {{ {Math.Max(0, rpg.InitialGold)}, 0, {(ushort)Math.Clamp(rpg.InitialLevel, 1, 99)}, {(short)Math.Max(0, rpg.InitialMp)}, {(short)Math.Max(1, rpg.InitialMp)}, {(short)Math.Max(1, rpg.InitialAtk)}, {(short)Math.Max(0, rpg.InitialDef)}, {(short)Math.Max(1, rpg.InitialSpd)}, 0 }};"));

        int sc = Math.Clamp(f.Spells.Count, 0, 8);
        sb.AppendLine("const RpgSpellDef g_RpgSpells[RPG_MAX_SPELLS] = {");
        for (int i = 0; i < 8; i++)
        {
            if (i < sc)
            {
                SpellDefItem sp = f.Spells[i];
                sb.AppendLine(string.Create(ci, $"    {{ \"{Esc(sp.Name)}\", {(ushort)Math.Clamp(sp.MpCost, 0, 999)}, {(short)Math.Clamp(sp.Power, -9999, 9999)}, {(sp.Aoe ? 1 : 0)}, {sp.R}, {sp.G}, {sp.B} }},"));
            }
            else sb.AppendLine("    { NULL, 0, 0, 0, 0, 0, 0 },");
        }
        sb.AppendLine("};");
        sb.AppendLine(ci, $"const uint8_t g_RpgSpellCount = {sc};");

        int shc = Math.Clamp(f.Shops.Count, 0, 4);
        sb.AppendLine("const RpgShopDef g_RpgShops[RPG_MAX_SHOPS] = {");
        for (int i = 0; i < 4; i++)
        {
            if (i < shc)
            {
                ShopDefItem sh = f.Shops[i];
                int n = Math.Min(6, Math.Min(sh.ItemIds.Count, sh.Prices.Count));
                string ids = string.Join(", ", Enumerable.Range(0, 6).Select(k => k < n ? Math.Clamp(sh.ItemIds[k], 1, 32) : 0));
                string prs = string.Join(", ", Enumerable.Range(0, 6).Select(k => k < n ? Math.Clamp(sh.Prices[k], 0, 65000) : 0));
                sb.AppendLine(string.Create(ci, $"    {{ \"{Esc(sh.Title)}\", {n}, {{ {ids} }}, {{ {prs} }} }},"));
            }
            else sb.AppendLine("    { NULL, 0, { 0, 0, 0, 0, 0, 0 }, { 0, 0, 0, 0, 0, 0 } },");
        }
        sb.AppendLine("};");
        sb.AppendLine(ci, $"const uint8_t g_RpgShopCount = {shc};");
        return sb.ToString();
    }

    public static ArsenalBuildResult BuildIfPresent(string projectDir)
    {
        var problems = new List<string>();
        var log = new List<string>();
        string json = ArsenalFile.PathIn(projectDir);
        if (!File.Exists(json)) return new ArsenalBuildResult(problems, log);

        ArsenalFile f;
        try { f = ArsenalFile.LoadOrDefaults(projectDir); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
            problems.Add("arsenal.json inválido: " + ex.Message);
            return new ArsenalBuildResult(problems, log);
        }

        string outPath = Path.Combine(projectDir, "src", "arsenal_data.c");
        string code = Generate(f);
        if (!File.Exists(outPath) || File.ReadAllText(outPath) != code)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            File.WriteAllText(outPath, code);
            log.Add($"Arsenal & RPG: src/arsenal_data.c gerado ({f.Weapons.Count} armas, {f.Shops.Count} lojas, {f.Spells.Count} magias).");
        }
        return new ArsenalBuildResult(problems, log);
    }
}
