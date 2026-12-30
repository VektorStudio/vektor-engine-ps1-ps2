using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A música do PS2 (item 49i): o compositor do Studio (cada estilo dá um MIDI que o leitor da engine aceita, no tempo
/// exato do laço, nas notas da escala, igual pela mesma semente) e as faixas (cada .mid de assets/musica uma faixa, juntas
/// no musica_ia.c com o nome de cada uma, com os instrumentos do SoundFont livre).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2CompositorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2comp_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2CompositorTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static readonly Dictionary<string, int[]> Escalas = new()
    {
        ["terror"] = [0, 1, 3, 5, 7, 8, 10], ["suspense"] = [0, 2, 3, 5, 7, 8, 10], ["acao"] = [0, 2, 3, 5, 7, 9, 10], ["calmo"] = [0, 2, 4, 5, 7, 9, 11],
        ["menu"] = [0, 2, 3, 5, 7, 8, 10], ["chefe"] = [0, 2, 3, 5, 7, 8, 11], ["vitoria"] = [0, 2, 4, 5, 7, 9, 11],
    };

    [Fact]
    public void EveryStyleGivesALoopThatTheEngineReaderTakesInTheScale()
    {
        foreach (string estilo in Ps2Compositor.Estilos)
        {
            var p = new PedidoMusica { Estilo = estilo, Tom = 2, Compassos = 8, Semente = 7 };
            MusicaComposta m = Ps2Compositor.Compor(p);
            var (ev, seg) = Ps2Musica.LerMidi(m.Midi);
            // o laço: o fim exato no fim do 8º compasso (o leitor termina no último evento)
            double esperado = 8 * 4 * 60.0 / m.Bpm;
            Assert.True(Math.Abs(seg - esperado) < 1e-3, $"{estilo}: {seg} s, esperava {esperado}");
            Assert.Equal(Ps2Musica.EvFim, ev[^1].Tipo);
            var ligas = ev.Where(e => e.Tipo == Ps2Musica.EvNotaLiga).ToList();
            Assert.Equal(m.Notas, ligas.Count);
            // cada nota ligada é desligada (nenhuma presa no laço)
            Assert.Equal(ligas.Count, ev.Count(e => e.Tipo == Ps2Musica.EvNotaDesliga));
            // a melodia, a harmonia e o baixo na escala do estilo, em ré
            int[] esc = Escalas[estilo];
            foreach (var n in ligas.Where(e => e.Canal != 9))
                Assert.True(esc.Contains(((n.D1 - 2) % 12 + 12) % 12), $"{estilo}: a nota {n.D1} no canal {n.Canal} fora da escala");
            Assert.Contains(ligas, e => e.Canal == 0);
            Assert.Contains(ligas, e => e.Canal == 2);
            Assert.Equal(estilo != "menu", ligas.Any(e => e.Canal == 9)); // o menu é sem bateria
            // os instrumentos: o programa de cada canal no começo
            Assert.Contains(ev, e => e.Tipo == Ps2Musica.EvPrograma && e.Canal == 0);
            // a mesma semente, a mesma música; outra semente, outra
            Assert.Equal(m.Midi, Ps2Compositor.Compor(p).Midi);
            Assert.NotEqual(m.Midi, Ps2Compositor.Compor(new PedidoMusica { Estilo = estilo, Tom = 2, Compassos = 8, Semente = 8 }).Midi);
        }
        Assert.Throws<ArgumentException>(() => Ps2Compositor.Compor(new PedidoMusica { Estilo = "jazz" }));
        Assert.Throws<ArgumentException>(() => Ps2Compositor.Compor(new PedidoMusica { Compassos = 2 }));
        Assert.Throws<ArgumentException>(() => Ps2Compositor.Compor(new PedidoMusica { Bpm = 400 }));
        Assert.False(Ps2Compositor.NomeDeFaixaValido("Chefe Final"));
        Assert.True(Ps2Compositor.NomeDeFaixaValido("chefe_2"));
    }

    [Fact]
    public void SamplesThatDoNotFitGoTo24000HzKeepingTheLoopInTune()
    {
        // o SoundFont de teste: um seno de 64 amostras em laço a 28160 Hz (o lá 440 na nota 69)
        byte[] sf2 = File.ReadAllBytes(Path.Combine(_f.Modelos, "modelo3d", "teste", "musica_teste.sf2"));
        var tocadas = new Dictionary<int, HashSet<(int Nota, int Vel)>> { [0] = [(69, 100)] };
        var (zonas, amostras, _) = Ps2Musica.LerSf2(sf2, new HashSet<int> { 0 }, [], tocadas, reduzir: true);
        Ps2MusicaAmostra a = Assert.Single(amostras);
        Ps2MusicaZona z = Assert.Single(zonas);
        Assert.True(a.Taxa <= 24500 && a.Taxa < 28160, $"a taxa ficou {a.Taxa}");
        // o laço dura o mesmo tempo (o mesmo tom): 64 / 28160 s
        Assert.Equal(64.0 / 28160, (double)(z.LacoFim - z.LacoIni) / a.Taxa, 9);
        Assert.Equal(a.Pcm.Length, z.LacoFim);
        // e continua um seno de um período: uma subida e uma descida pelo zero, o pico perto do de antes
        int cruzou = Enumerable.Range(0, a.Pcm.Length).Count(i => (a.Pcm[i] >= 0) != (a.Pcm[(i + 1) % a.Pcm.Length] >= 0));
        Assert.Equal(2, cruzou);
        Assert.InRange((int)a.Pcm.Max(v => (int)v), 14000, 17000);
    }

    [Fact]
    public void ComposedTracksBecomeNamedTracksWithTheFreeSoundFont()
    {
        Assert.True(Ps2Musica.SoundFontPadrao(Raiz.Repo()) != null, "falta o FluidR3_GM (python tools/ps2_setup/soundfont.py)");
        string proj = Ps2Projeto.Criar(_f, _dir, "JogoMusica2");
        // pela aba 📦 Conteúdo: o calmo como "calma" e o do chefe como "chefe"
        var vm = new Ps2ProjetoViewModel(proj, _f) { EstiloMusica = "calmo", NomeMusica = "calma", CompassosMusica = 8 };
        vm.ComporMusica();
        Assert.StartsWith("✔", vm.Status, StringComparison.Ordinal);
        vm.EstiloMusica = "chefe";
        vm.NomeMusica = "chefe";
        vm.ComporMusica();
        vm.NomeMusica = "Nome Ruim";
        vm.ComporMusica();
        Assert.StartsWith("✖", vm.Status, StringComparison.Ordinal);
        Assert.Contains("2 faixa(s)", vm.MusicaInfo, StringComparison.Ordinal);
        Assert.Contains("calma, chefe", vm.MusicaInfo, StringComparison.Ordinal);
        var problemas = new List<string>();
        Ps2MusicaBanco b = Ps2Musica.Ler(proj, problemas)!;
        Assert.True(problemas.Count == 0, string.Join(" | ", problemas));
        Assert.NotNull(b.Faixas);
        Assert.Equal(["calma", "chefe"], b.Faixas!.Select(x => x.Nome));
        Ps2MusicaFaixa c = b.Faixas[0], h = b.Faixas[1];
        Assert.Equal((0, c.N), (c.Ini, h.Ini));
        Assert.Equal(b.Eventos.Count, c.N + h.N);
        Assert.Equal(Ps2Musica.EvFim, b.Eventos[c.N - 1].Tipo); // cada faixa termina no fim dela, o tempo de cada uma do zero
        Assert.Equal(0u, b.Eventos[h.Ini].Amostra);
        // os instrumentos das duas (a flauta do calmo, o coro do chefe, a bateria) dentro do limite da RAM
        Assert.True(b.Amostras.Sum(a => a.Pcm.Length * 2) <= Ps2Musica.MaxBytesAmostras);
        Assert.Contains(b.Zonas, z => z.Programa == 73);
        Assert.Contains(b.Zonas, z => z.Programa == 91);
        Assert.Contains(b.Zonas, z => z.Programa == 128);
        Ps2Musica.Gerar(proj, problemas);
        string mc = File.ReadAllText(Path.Combine(proj, "src", "musica_ia.c"));
        Assert.Contains($"const MusicaFaixa g_MusicaFaixas[2] = {{{{\"calma\",0,{c.N},0,0,{c.Compasso}u}},{{\"chefe\",{c.N},{h.N},0,0,{h.Compasso}u}}}};", mc, StringComparison.Ordinal);
        Assert.Contains("const int g_MusicaFaixasCount = 2;", mc, StringComparison.Ordinal);
        // e a marca de música da cinemática troca de faixa
        string lua = Ps2Cinematicas.Lua([new Cinematica { Nome = "chefe_chega", Marcas = [new() { Tipo = "musica", Faixa = "chefe", Volume = 80 }, new() { T = 1, Tipo = "fim" }] }]);
        Assert.Contains("{t = 0, musica = {\"chefe\", 80}}", lua, StringComparison.Ordinal);
        Assert.NotEmpty(Ps2Cinematicas.Validar([new Cinematica { Nome = "x", Marcas = [new() { Tipo = "musica", Faixa = "Chefe!" }] }]).Erros);
    }
}
