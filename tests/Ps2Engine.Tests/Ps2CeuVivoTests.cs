using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// N3 (29/11/2026): o céu próprio do PS2 na cena do Studio: a sala com o céu vivo vira o <c>ps2.ceu{...}</c> ao entrar, com
/// os campos que o script.c lê; sem ele, nada. As camadas conferem com o CEU_VIVO_CAMADAS do ceu.h.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2CeuVivoTests
{
    [Fact]
    public void TheRoomSkyBecomesTheLuaCallWithTheFieldsTheEngineReads()
    {
        var com = new SalaCena { Nome = "rua", CeuVivo = new CeuVivoCena { Zenite = [10, 20, 300], Nuvens = 5, Cobertura = 0.8f, Vento = [3, -1.5f], Noite = true } };
        var sem = new SalaCena { Nome = "casa" };
        string lua = Ps2Cena.Lua([com, sem], []);
        Assert.Contains("ps2.ceu{ zenite = { 10, 20, 255 }, horizonte = { 190, 205, 215 }, nuvens = 3, cobertura = 0.8, vento = { 3, -1.5 }, noite = true }", lua, StringComparison.Ordinal);
        Assert.Single(lua.Split("ps2.ceu{").Skip(1)); // só a sala que tem
        string script = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "script.c"));
        foreach (string campo in new[] { "\"zenite\"", "\"horizonte\"", "\"nuvens\"", "\"cobertura\"", "\"vento\"", "\"noite\"" })
            Assert.Contains("CeuCampo(L, " + campo, script, StringComparison.Ordinal);
        string h = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "ceu.h"));
        Assert.Contains("#define CEU_VIVO_CAMADAS 3", h, StringComparison.Ordinal);
    }
}
